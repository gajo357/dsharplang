using System.Diagnostics;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresPoolReturnEvidenceTests
{
    [Theory]
    [InlineData("constraint")]
    [InlineData("cancellation")]
    public async Task RolledBackBorrowReturnsToOneSlotPool(string scenario)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        var table = "pool_return_" + Guid.NewGuid().ToString("N");
        await using (var setup = await source.OpenConnectionAsync())
        await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", setup))
            await create.ExecuteNonQueryAsync();

        try
        {
            Task<NpgsqlConnection> waiting;
            int originalBackend;
            bool wasBlocked;
            await using (var borrowed = await source.OpenConnectionAsync())
            {
                await using (var pid = new NpgsqlCommand("SELECT pg_backend_pid()", borrowed))
                    originalBackend = (int)(await pid.ExecuteScalarAsync())!;
                await using (var transaction = await borrowed.BeginTransactionAsync())
                {
                    await using (var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", borrowed, transaction))
                    {
                        Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                        if (scenario == "constraint")
                        {
                            var error = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync());
                            Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
                        }
                    }
                    if (scenario == "cancellation")
                    {
                        await using var observer = await observerSource.OpenConnectionAsync();
                        await using var observe = new NpgsqlCommand("SELECT state = 'active' AND wait_event = 'PgSleep' FROM pg_stat_activity WHERE pid = @pid", observer);
                        observe.Parameters.AddWithValue("pid", originalBackend);
                        using var cancellation = new CancellationTokenSource();
                        await using var slow = new NpgsqlCommand("SELECT pg_sleep(30)", borrowed, transaction) { CommandTimeout = 60 };
                        var pending = slow.ExecuteNonQueryAsync(cancellation.Token);
                        try
                        {
                            var elapsed = Stopwatch.StartNew();
                            while (await observe.ExecuteScalarAsync() is not true)
                            {
                                Assert.False(pending.IsCompleted, "Command finished before its active wait was observed.");
                                Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(15), "Timed out waiting for the active database command.");
                                await Task.Delay(25);
                            }
                        }
                        finally
                        {
                            cancellation.Cancel();
                            try { await pending.WaitAsync(TimeSpan.FromSeconds(15)); }
                            catch (OperationCanceledException) { }
                        }
                        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
                    }
                    await transaction.RollbackAsync();
                }
                waiting = source.OpenConnectionAsync().AsTask();
                wasBlocked = await Task.WhenAny(waiting, Task.Delay(150)) != waiting;
            }
            await using (var returned = await waiting.WaitAsync(TimeSpan.FromSeconds(15)))
            {
                Assert.True(wasBlocked, "A one-slot pool should wait while its connection is borrowed.");
                await using var verify = new NpgsqlCommand($"SELECT pg_backend_pid(), count(*) FROM {table}", returned);
                await using var reader = await verify.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(originalBackend, reader.GetInt32(0));
                Assert.Equal(0L, reader.GetInt64(1));
                Assert.False(await reader.ReadAsync());
            }
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

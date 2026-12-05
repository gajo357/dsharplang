using System.Data;
using System.Diagnostics;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresBrokenPoolEvidenceTests
{
    [Fact]
    public async Task TerminatedUncommittedBackendIsReplacedBeforeNextBorrow()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        var table = "pool_broken_" + Guid.NewGuid().ToString("N");
        await using (var setup = await source.OpenConnectionAsync())
        await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", setup))
            await create.ExecuteNonQueryAsync();

        try
        {
            int terminatedBackend;
            await using (var borrowed = await source.OpenConnectionAsync())
            {
                await using (var pid = new NpgsqlCommand("SELECT pg_backend_pid()", borrowed))
                    terminatedBackend = (int)(await pid.ExecuteScalarAsync())!;
                await using (var transaction = await borrowed.BeginTransactionAsync())
                {
                    await using (var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", borrowed, transaction))
                        Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                    await using var observer = await observerSource.OpenConnectionAsync();
                    await using (var terminate = new NpgsqlCommand("SELECT pg_terminate_backend(@pid)", observer))
                    {
                        terminate.Parameters.AddWithValue("pid", terminatedBackend);
                        Assert.True((bool)(await terminate.ExecuteScalarAsync())!);
                    }
                    await using var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid = @pid)", observer);
                    exists.Parameters.AddWithValue("pid", terminatedBackend);
                    var elapsed = Stopwatch.StartNew();
                    while ((bool)(await exists.ExecuteScalarAsync())!)
                    {
                        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(15), "Timed out waiting for the owned backend to terminate.");
                        await Task.Delay(25);
                    }
                    await using var query = new NpgsqlCommand("SELECT 1", borrowed, transaction);
                    await Assert.ThrowsAnyAsync<NpgsqlException>(async () => await query.ExecuteScalarAsync().WaitAsync(TimeSpan.FromSeconds(15)));
                    Assert.NotEqual(ConnectionState.Open, borrowed.State);
                    // No commit was sent on this transaction.
                }
            }
            await using (var returned = await source.OpenConnectionAsync())
            {
                await using var verify = new NpgsqlCommand($"SELECT pg_backend_pid(), count(*) FROM {table}", returned);
                await using var reader = await verify.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.NotEqual(terminatedBackend, reader.GetInt32(0));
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

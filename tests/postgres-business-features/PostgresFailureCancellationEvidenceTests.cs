using System.Diagnostics;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresFailureCancellationEvidenceTests
{
    private static string ConnectionString() =>
        Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
        ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");

    [Fact]
    public async Task ConstraintFaultIsRolledBackBeforeConnectionIsUsedAgain()
    {
        await using var source = PostgresSetupProbe.Create(ConnectionString());
        var table = "tx_fault_" + Guid.NewGuid().ToString("N");
        await using var connection = await source.OpenConnectionAsync();
        try
        {
            await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", connection))
                await create.ExecuteNonQueryAsync();
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await using var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", connection, transaction);
                Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                var duplicate = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync());
                Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
                await using var rejected = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection, transaction);
                var aborted = await Assert.ThrowsAsync<PostgresException>(() => rejected.ExecuteScalarAsync());
                Assert.Equal("25P02", aborted.SqlState);
                await transaction.RollbackAsync();
            }
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
            Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task CancelledActiveCommandTerminatesBeforeRollbackAndReuse()
    {
        var options = new NpgsqlConnectionStringBuilder(ConnectionString()) { MaxPoolSize = 2 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        var table = "tx_cancel_" + Guid.NewGuid().ToString("N");
        await using var connection = await source.OpenConnectionAsync();
        try
        {
            await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", connection))
                await create.ExecuteNonQueryAsync();
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await using (var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", connection, transaction))
                    Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                await using var backendQuery = new NpgsqlCommand("SELECT pg_backend_pid()", connection, transaction);
                var backend = (int)(await backendQuery.ExecuteScalarAsync())!;
                await using var observer = await source.OpenConnectionAsync();
                await using var observe = new NpgsqlCommand("SELECT state = 'active' AND wait_event = 'PgSleep' FROM pg_stat_activity WHERE pid = @pid", observer);
                observe.Parameters.AddWithValue("pid", backend);
                using var cancellation = new CancellationTokenSource();
                await using var slow = new NpgsqlCommand("SELECT pg_sleep(30)", connection, transaction) { CommandTimeout = 60 };
                var pending = slow.ExecuteNonQueryAsync(cancellation.Token);
                try
                {
                    var elapsed = Stopwatch.StartNew();
                    while (await observe.ExecuteScalarAsync() is not true)
                    {
                        Assert.False(pending.IsCompleted, "Command completed before its active wait was observed.");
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
                await transaction.RollbackAsync();
            }
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
            Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

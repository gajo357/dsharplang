using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresTransactionEvidenceTests
{
    private static string ConnectionString() =>
        Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
        ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");

    [Fact]
    public async Task MultipleAwaitedCommandsCommitAndRollbackTogether()
    {
        await using var source = PostgresSetupProbe.Create(ConnectionString());
        var table = "tx_evidence_" + Guid.NewGuid().ToString("N");
        await using var connection = await source.OpenConnectionAsync();
        try
        {
            await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY, value text NOT NULL)", connection))
                await create.ExecuteNonQueryAsync();
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await using (var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1, 'first')", connection, transaction))
                    Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                await using (var update = new NpgsqlCommand($"UPDATE {table} SET value = 'committed' WHERE id = 1", connection, transaction))
                    Assert.Equal(1, await update.ExecuteNonQueryAsync());
                await transaction.CommitAsync();
            }
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                await using (var update = new NpgsqlCommand($"UPDATE {table} SET value = 'discarded' WHERE id = 1", connection, transaction))
                    Assert.Equal(1, await update.ExecuteNonQueryAsync());
                await using (var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (2, 'discarded')", connection, transaction))
                    Assert.Equal(1, await insert.ExecuteNonQueryAsync());
                await transaction.RollbackAsync();
            }
            await using var verify = new NpgsqlCommand($"SELECT id, value FROM {table} ORDER BY id", connection);
            await using var reader = await verify.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.Equal("committed", reader.GetString(1));
            Assert.False(await reader.ReadAsync());
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task ConcurrentBorrowedTransactionsKeepIndependentState()
    {
        var options = new NpgsqlConnectionStringBuilder(ConnectionString()) { MaxPoolSize = 3 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        var table = "tx_overlap_" + Guid.NewGuid().ToString("N");
        await using (var setup = await source.OpenConnectionAsync())
        await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", setup))
            await create.ExecuteNonQueryAsync();

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrived = 0;
        async Task<int> Execute(int id)
        {
            await using var connection = await source.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await using var pid = new NpgsqlCommand("SELECT pg_backend_pid()", connection, transaction);
            var backend = (int)(await pid.ExecuteScalarAsync())!;
            await using var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (@id)", connection, transaction);
            insert.Parameters.AddWithValue("id", id);
            Assert.Equal(1, await insert.ExecuteNonQueryAsync());
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection, transaction);
            Assert.Equal(1L, (long)(await count.ExecuteScalarAsync())!);
            if (Interlocked.Increment(ref arrived) == 2) ready.TrySetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await transaction.CommitAsync();
            return backend;
        }

        try
        {
            var backends = await Task.WhenAll(Execute(1), Execute(2)).WaitAsync(TimeSpan.FromSeconds(45));
            Assert.NotEqual(backends[0], backends[1]);
            await using var verify = await source.OpenConnectionAsync();
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", verify);
            Assert.Equal(2L, (long)(await count.ExecuteScalarAsync())!);
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

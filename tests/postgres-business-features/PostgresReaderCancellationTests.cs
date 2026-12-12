using System.Data;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresReaderCancellationTests
{
    [Fact]
    public async Task CancelledSubsequentReadReleasesTheReaderBeforePoolReuse()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15, CommandTimeout = 20 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        options.MaxPoolSize = 2;
        await using var observers = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var token = deadline.Token;
        var table = "reader_cancel_" + Guid.NewGuid().ToString("N");

        try
        {
            await using (var setup = await source.OpenConnectionAsync(token))
            await using (var batch = new NpgsqlBatch(setup))
            {
                batch.BatchCommands.Add(new($"CREATE TABLE {table} (id integer PRIMARY KEY, value integer NOT NULL)"));
                batch.BatchCommands.Add(new($"INSERT INTO {table} VALUES (1, 17), (2, 23)"));
                await batch.ExecuteNonQueryAsync(token);
            }

            await using var blocker = await observers.OpenConnectionAsync(token);
            await using var observer = await observers.OpenConnectionAsync(token);
            var blockerBackend = await BackendAsync(blocker, token);
            await using var blockerTransaction = await blocker.BeginTransactionAsync(token);
            await using var lockRow = new NpgsqlCommand($"SELECT id FROM {table} WHERE id = 2 FOR UPDATE", blocker, blockerTransaction);
            Assert.Equal(2, Assert.IsType<int>(await lockRow.ExecuteScalarAsync(token)));

            int ownerBackend;
            await using (var owner = await source.OpenConnectionAsync(token))
            {
                ownerBackend = await BackendAsync(owner, token);
                Assert.NotEqual(blockerBackend, ownerBackend);
                await using var transaction = await owner.BeginTransactionAsync(token);
                await using var update = new NpgsqlCommand($"UPDATE {table} SET value = 29 WHERE id = 1", owner, transaction);
                Assert.Equal(1, await update.ExecuteNonQueryAsync(token));

                await using (var batch = new NpgsqlBatch(owner, transaction))
                {
                    // The padding makes the first result's prefix available before the server waits on the next query.
                    batch.BatchCommands.Add(new("SELECT 17, repeat('x', 32768)"));
                    batch.BatchCommands.Add(new($"SELECT id FROM {table} WHERE id = 2 FOR UPDATE"));
                    await using var reader = await batch.ExecuteReaderAsync(CommandBehavior.SequentialAccess, token);
                    Assert.True(await reader.ReadAsync(token));
                    Assert.Equal(17, reader.GetInt32(0));

                    using var cancelRead = CancellationTokenSource.CreateLinkedTokenSource(token);
                    var pending = ReadNextAsync(reader, cancelRead.Token);
                    try
                    {
                        await using var observe = new NpgsqlCommand("SELECT @blocker = ANY(pg_blocking_pids(@owner))", observer);
                        observe.Parameters.AddWithValue("blocker", blockerBackend);
                        observe.Parameters.AddWithValue("owner", ownerBackend);
                        while (await observe.ExecuteScalarAsync(token) is not true)
                        {
                            Assert.False(pending.IsCompleted);
                            await Task.Delay(25, token);
                        }
                        Assert.False(pending.IsCompleted);
                        await cancelRead.CancelAsync();
                        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
                        Assert.True(pending.IsCanceled);
                    }
                    finally
                    {
                        await cancelRead.CancelAsync();
                        try { await pending.WaitAsync(TimeSpan.FromSeconds(10)); }
                        catch (OperationCanceledException) { }
                    }
                }

                await transaction.RollbackAsync(token);
            }

            await blockerTransaction.RollbackAsync(token);
            await using var next = await source.OpenConnectionAsync(token);
            Assert.Equal(ownerBackend, await BackendAsync(next, token));
            await using var verify = new NpgsqlCommand($"SELECT value FROM {table} WHERE id = 1", next);
            Assert.Equal(17, Assert.IsType<int>(await verify.ExecuteScalarAsync(token)));
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task ReadNextAsync(NpgsqlDataReader reader, CancellationToken token)
    {
        Assert.True(await reader.NextResultAsync(token));
        Assert.True(await reader.ReadAsync(token));
    }

    private static async Task<int> BackendAsync(NpgsqlConnection connection, CancellationToken token)
    {
        await using var identify = new NpgsqlCommand("SELECT pg_backend_pid()", connection);
        return Assert.IsType<int>(await identify.ExecuteScalarAsync(token));
    }
}

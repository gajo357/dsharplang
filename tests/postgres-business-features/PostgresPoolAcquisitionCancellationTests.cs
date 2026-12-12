using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresPoolAcquisitionCancellationTests
{
    [Fact]
    public async Task CancelledWaitLeavesOwnerAndOtherWaiterIntact()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15, CommandTimeout = 15 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var cancelOne = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        var token = deadline.Token;
        var table = "pool_acquire_" + Guid.NewGuid().ToString("N");
        Task<NpgsqlConnection>? cancelled = null;
        Task<NpgsqlConnection>? waiting = null;

        try
        {
            await using (var setup = await source.OpenConnectionAsync(token))
            await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", setup))
                await create.ExecuteNonQueryAsync(token);

            int backend;
            await using (var owner = await source.OpenConnectionAsync(token))
            {
                await using var identify = new NpgsqlCommand("SELECT pg_backend_pid()", owner);
                backend = Assert.IsType<int>(await identify.ExecuteScalarAsync(token));
                await using var transaction = await owner.BeginTransactionAsync(token);
                await using var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (17)", owner, transaction);
                Assert.Equal(1, await insert.ExecuteNonQueryAsync(token));

                var first = source.OpenConnectionAsync(cancelOne.Token).AsTask();
                cancelled = first;
                waiting = source.OpenConnectionAsync(token).AsTask();
                Assert.False(first.IsCompleted);
                Assert.False(waiting.IsCompleted);

                await cancelOne.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                {
                    await using var unexpected = await first.WaitAsync(TimeSpan.FromSeconds(10));
                });
                Assert.True(first.IsCanceled);
                cancelled = null;
                Assert.False(waiting.IsCompleted);

                await using var read = new NpgsqlCommand($"SELECT id FROM {table}", owner, transaction);
                Assert.Equal(17, Assert.IsType<int>(await read.ExecuteScalarAsync(token)));
                await transaction.CommitAsync(token);
                Assert.False(waiting.IsCompleted);
            }

            await using var next = await waiting.WaitAsync(token);
            waiting = null;
            await using var verify = new NpgsqlCommand($"SELECT pg_backend_pid(), id FROM {table}", next);
            await using var result = await verify.ExecuteReaderAsync(token);
            Assert.True(await result.ReadAsync(token));
            Assert.Equal(backend, result.GetInt32(0));
            Assert.Equal(17, result.GetInt32(1));
            Assert.False(await result.ReadAsync(token));
        }
        finally
        {
            try
            {
                await deadline.CancelAsync();
                try { await DisposePendingAsync(cancelled); }
                finally { await DisposePendingAsync(waiting); }
            }
            finally
            {
                await using var cleanup = await source.OpenConnectionAsync();
                await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
                await drop.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task DisposePendingAsync(Task<NpgsqlConnection>? pending)
    {
        if (pending is null) return;
        try { await using var connection = await pending; }
        catch (OperationCanceledException) { }
    }
}

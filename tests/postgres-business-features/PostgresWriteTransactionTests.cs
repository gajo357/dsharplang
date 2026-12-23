using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresWriteTransactionTests
{
    [Fact]
    public Task CommitsOrderedWritesAndReturnsTheBorrow() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            int backend;
            await using (var initial = await source.OpenConnectionAsync(token))
                backend = Assert.IsType<int>(await ReadAsync(initial, "SELECT pg_backend_pid()", token));

            await PostgresWriteTransaction.ExecuteAsync(source,
            [
                new($"INSERT INTO {table} (id, amount) VALUES (@id, @amount)", ("id", 1), ("amount", 20)),
                new($"UPDATE {table} SET amount = amount + @increment WHERE id = @id", ("increment", 9), ("id", 1))
            ], token);

            Assert.Equal(29, Assert.IsType<int>(await ReadAsync(observer, $"SELECT amount FROM {table} WHERE id = 1", token)));
            await using var returned = await source.OpenConnectionAsync(token);
            Assert.Equal(backend, Assert.IsType<int>(await ReadAsync(returned, "SELECT pg_backend_pid()", token)));
        });

    [Fact]
    public Task AFailedWriteRollsBackEarlierWorkAndReturnsTheBorrow() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            var failure = await Assert.ThrowsAsync<PostgresException>(() => PostgresWriteTransaction.ExecuteAsync(source,
            [
                new($"INSERT INTO {table} (id, amount) VALUES (1, 20)"),
                new($"INSERT INTO {table} (id, amount) VALUES (1, 29)")
            ], token));

            Assert.Equal(PostgresErrorCodes.UniqueViolation, failure.SqlState);
            Assert.Equal(0L, Assert.IsType<long>(await ReadAsync(observer, $"SELECT count(*) FROM {table}", token)));
            await using var returned = await source.OpenConnectionAsync(token);
            Assert.Equal(1, Assert.IsType<int>(await ReadAsync(returned, "SELECT 1", token)));
        });

    [Fact]
    public Task CancelingABlockedWriteRollsBackEarlierWorkAndReleasesTheBorrow() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            await ExecuteAsync(observer, $"INSERT INTO {table} (id, amount) VALUES (1, 17)", token);
            await using var blocker = await observer.BeginTransactionAsync(token);
            var blockerId = Assert.IsType<int>(await ReadAsync(observer, "SELECT pg_backend_pid()", token, blocker));
            Assert.Equal(17, Assert.IsType<int>(await ReadAsync(observer,
                $"SELECT amount FROM {table} WHERE id = 1 FOR UPDATE", token, blocker)));

            using var application = CancellationTokenSource.CreateLinkedTokenSource(token);
            var pending = PostgresWriteTransaction.ExecuteAsync(source,
            [
                new($"INSERT INTO {table} (id, amount) VALUES (2, 23)"),
                new($"UPDATE {table} SET amount = 29 WHERE id = 1")
            ], application.Token);

            try
            {
                await WaitForBlockedBackendAsync(observer, blocker, blockerId, token);
                Assert.False(pending.IsCompleted);
                application.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            }
            finally
            {
                application.Cancel();
                await blocker.RollbackAsync(CancellationToken.None);
                try { await pending; }
                catch (OperationCanceledException) when (application.IsCancellationRequested) { }
            }

            await using var returned = await source.OpenConnectionAsync(token);
            Assert.Equal(17, Assert.IsType<int>(await ReadAsync(returned,
                $"SELECT amount FROM {table} WHERE id = 1 FOR UPDATE NOWAIT", token)));
            Assert.Equal(0L, Assert.IsType<long>(await ReadAsync(observer,
                $"SELECT count(*) FROM {table} WHERE id = 2", token)));
        });

    [Fact]
    public Task ACommitRejectionRetainsTheDriverCauseAndDoesNotReplayWork() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            var attempts = table + "_attempts";
            await ExecuteAsync(observer, $"CREATE SEQUENCE {attempts}", token);
            try
            {
                var failure = await Assert.ThrowsAsync<PostgresCommitException>(() => PostgresWriteTransaction.ExecuteAsync(source,
                [
                    new($"INSERT INTO {table} (id, amount) VALUES (1, nextval('{attempts}'))"),
                    new($"INSERT INTO {table} (id, amount) VALUES (1, 29)")
                ], token));

                Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
                Assert.Equal(0L, Assert.IsType<long>(await ReadAsync(observer, $"SELECT count(*) FROM {table}", token)));
                // Sequence advances survive rollback, so the count observes every execution.
                Assert.Equal(1L, Assert.IsType<long>(await ReadAsync(observer, $"SELECT last_value FROM {attempts}", token)));
                Assert.True(Assert.IsType<bool>(await ReadAsync(observer, $"SELECT is_called FROM {attempts}", token)));
                await using var returned = await source.OpenConnectionAsync(token);
                Assert.Equal(1, Assert.IsType<int>(await ReadAsync(returned, "SELECT 1", token)));
            }
            finally
            {
                await ExecuteAsync(observer, $"DROP SEQUENCE {attempts}", CancellationToken.None);
            }
        }, deferUnique: true);

    private static async Task WithTableAsync(Func<NpgsqlDataSource, NpgsqlConnection, string, CancellationToken, Task> test,
        bool deferUnique = false)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 10, CommandTimeout = 10 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var token = deadline.Token;
        var table = "owned_write_" + Guid.NewGuid().ToString("N");

        await using var observer = await observerSource.OpenConnectionAsync(token);
        var constraint = deferUnique ? "UNIQUE (id) DEFERRABLE INITIALLY DEFERRED" : "PRIMARY KEY (id)";
        await ExecuteAsync(observer, $"CREATE TABLE {table} (id integer NOT NULL, amount integer NOT NULL, {constraint})", token);
        try
        {
            await test(source, observer, table, token);
        }
        finally
        {
            await ExecuteAsync(observer, $"DROP TABLE {table}", CancellationToken.None);
        }
    }

    private static async Task WaitForBlockedBackendAsync(NpgsqlConnection observer, NpgsqlTransaction blocker,
        int blockerId, CancellationToken token)
    {
        await using var query = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND @blocker = ANY(pg_blocking_pids(pid)))",
            observer, blocker);
        query.Parameters.AddWithValue("blocker", blockerId);
        while (!Assert.IsType<bool>(await query.ExecuteScalarAsync(token)))
            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task<object?> ReadAsync(NpgsqlConnection connection, string sql, CancellationToken token,
        NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        return await command.ExecuteScalarAsync(token);
    }
}

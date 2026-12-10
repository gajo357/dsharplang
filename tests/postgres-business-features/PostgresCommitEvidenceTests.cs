using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresCommitEvidenceTests
{
    [Fact]
    public Task DeferredConstraintRejectsCommitAndRollsBackBothWrites()
        => WithTablesAsync(async (source, tables) =>
        {
            await using (var borrowed = await source.OpenConnectionAsync())
            await using (var transaction = await borrowed.BeginTransactionAsync())
            {
                await InsertPendingRowsAsync(borrowed, transaction, tables, secondParentId: 2);

                var rejected = await Assert.ThrowsAsync<PostgresException>(async () => await transaction.CommitAsync());
                Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, rejected.SqlState);
            }

            await using var next = await source.OpenConnectionAsync();
            Assert.Equal(0L, await CountRowsAsync(next, tables.Child));
            await using (var retried = await next.BeginTransactionAsync())
            {
                await InsertPendingRowsAsync(next, retried, tables, secondParentId: 1);
                await retried.CommitAsync();
            }

            Assert.Equal(2L, await CountRowsAsync(next, tables.Child));
        });

    [Fact]
    public Task BackendLostWhileWaitingDuringCommitCannotAcknowledgeWrites()
        => WithTablesAsync(async (source, tables) =>
        {
            await using var observerSource = CreateSource();
            int committingBackend;
            await using (var borrowed = await source.OpenConnectionAsync())
            await using (var observer = await observerSource.OpenConnectionAsync())
            await using (var transaction = await borrowed.BeginTransactionAsync())
            {
                committingBackend = await GetBackendIdAsync(borrowed, transaction);
                await InsertPendingRowsAsync(borrowed, transaction, tables, secondParentId: 1);

                await using var blocker = await observer.BeginTransactionAsync();
                var blockingBackend = await GetBackendIdAsync(observer, blocker);
                await using (var lockParent = new NpgsqlCommand(
                    $"SELECT id FROM {tables.Parent} WHERE id = 1 FOR UPDATE", observer, blocker))
                    Assert.Equal(1, Assert.IsType<int>(await lockParent.ExecuteScalarAsync()));

                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var commit = transaction.CommitAsync(deadline.Token);
                try
                {
                    await WaitForBlockedCommitAsync(observer, blocker, committingBackend, blockingBackend, commit, deadline.Token);
                    await using var terminate = new NpgsqlCommand(
                        "SELECT pg_terminate_backend(@target, 5000)", observer, blocker);
                    terminate.Parameters.AddWithValue("target", committingBackend);
                    Assert.True(Assert.IsType<bool>(await terminate.ExecuteScalarAsync(deadline.Token)));
                    await Assert.ThrowsAnyAsync<NpgsqlException>(() => commit);
                }
                finally
                {
                    await blocker.RollbackAsync();
                    // On an assertion failure, let the pending command finish before disposing its connection.
                    try { await commit; }
                    catch (NpgsqlException) { }
                    catch (OperationCanceledException) { }
                }
            }

            await using var next = await source.OpenConnectionAsync();
            Assert.NotEqual(committingBackend, await GetBackendIdAsync(next));
            Assert.Equal(0L, await CountRowsAsync(next, tables.Child));
        });

    private static async Task WaitForBlockedCommitAsync(
        NpgsqlConnection observer,
        NpgsqlTransaction blocker,
        int committingBackend,
        int blockingBackend,
        Task commit,
        CancellationToken cancellationToken)
    {
        await using var refresh = new NpgsqlCommand("SELECT pg_stat_clear_snapshot()", observer, blocker);
        await using var waiting = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM pg_stat_activity
                WHERE pid = @target AND query = 'COMMIT'
                  AND @blocker = ANY(pg_blocking_pids(pid))
            )
            """, observer, blocker);
        waiting.Parameters.AddWithValue("target", committingBackend);
        waiting.Parameters.AddWithValue("blocker", blockingBackend);
        while (true)
        {
            await refresh.ExecuteNonQueryAsync(cancellationToken);
            if (Assert.IsType<bool>(await waiting.ExecuteScalarAsync(cancellationToken)))
                return;
            Assert.False(commit.IsCompleted, "Commit completed before the server reported the owned row lock.");
            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
        }
    }

    private static async Task InsertPendingRowsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Tables tables, int secondParentId)
    {
        await using var insert = new NpgsqlCommand(
            $"INSERT INTO {tables.Child} (id, parent_id) VALUES (1, 1), (2, @second)", connection, transaction);
        insert.Parameters.AddWithValue("second", secondParentId);
        Assert.Equal(2, await insert.ExecuteNonQueryAsync());
    }

    private static async Task<int> GetBackendIdAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand("SELECT pg_backend_pid()", connection, transaction);
        return Assert.IsType<int>(await command.ExecuteScalarAsync());
    }

    private static async Task<long> CountRowsAsync(NpgsqlConnection connection, string table)
    {
        await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return Assert.IsType<long>(await count.ExecuteScalarAsync());
    }

    private static NpgsqlDataSource CreateSource()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15 };
        return PostgresSetupProbe.Create(options.ConnectionString);
    }

    private static async Task WithTablesAsync(Func<NpgsqlDataSource, Tables, Task> test)
    {
        await using var source = CreateSource();
        var nonce = Guid.NewGuid().ToString("N");
        var tables = new Tables("commit_parent_" + nonce, "commit_child_" + nonce);
        try
        {
            await using (var setup = await source.OpenConnectionAsync())
            await using (var create = new NpgsqlCommand($"""
                CREATE TABLE {tables.Parent} (id integer PRIMARY KEY);
                CREATE TABLE {tables.Child} (
                    id integer PRIMARY KEY,
                    parent_id integer NOT NULL REFERENCES {tables.Parent} DEFERRABLE INITIALLY DEFERRED
                );
                INSERT INTO {tables.Parent} (id) VALUES (1);
                """, setup))
                await create.ExecuteNonQueryAsync();

            await test(source, tables);
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand(
                $"DROP TABLE IF EXISTS {tables.Child}, {tables.Parent}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed record Tables(string Parent, string Child);
}

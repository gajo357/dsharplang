using System.Data;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresTransactionDisposalTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplicationExitDisposesUncommittedTransactionBeforeReturningConnection(bool cancel)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15, CommandTimeout = 15 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var application = new CancellationTokenSource();
        var token = deadline.Token;
        var table = "tx_disposal_" + Guid.NewGuid().ToString("N");

        await using (var setup = await source.OpenConnectionAsync(token))
        {
            await using var batch = new NpgsqlBatch(setup);
            batch.BatchCommands.Add(new($"CREATE TABLE {table} (id integer PRIMARY KEY, value integer NOT NULL)"));
            batch.BatchCommands.Add(new($"INSERT INTO {table} VALUES (1, 17)"));
            await batch.ExecuteNonQueryAsync(token);
        }

        try
        {
            await using var observer = await observerSource.OpenConnectionAsync(token);
            await using var observeRow = new NpgsqlCommand($"SELECT value FROM {table} WHERE id = 1 FOR UPDATE NOWAIT", observer);
            var fault = new InvalidOperationException("Injected application failure after the database commands completed.");
            int originalBackend;

            await using (var owner = await source.OpenConnectionAsync(token))
            {
                originalBackend = await BackendAsync(owner, token);
                Assert.NotEqual(originalBackend, await BackendAsync(observer, token));

                async Task ExitTransactionAsync()
                {
                    await using var transaction = await owner.BeginTransactionAsync(token);
                    await using var update = new NpgsqlCommand($"UPDATE {table} SET value = 29 WHERE id = 1", owner, transaction);
                    Assert.Equal(1, await update.ExecuteNonQueryAsync(token));
                    await using var read = new NpgsqlCommand($"SELECT value FROM {table} WHERE id = 1", owner, transaction);
                    Assert.Equal(29, Assert.IsType<int>(await read.ExecuteScalarAsync(token)));
                    var locked = await Assert.ThrowsAsync<PostgresException>(() => observeRow.ExecuteScalarAsync(token));
                    Assert.Equal(PostgresErrorCodes.LockNotAvailable, locked.SqlState);

                    if (!cancel) throw fault;
                    application.Cancel();
                    application.Token.ThrowIfCancellationRequested();
                }

                if (cancel)
                {
                    var error = await Assert.ThrowsAsync<OperationCanceledException>(ExitTransactionAsync);
                    Assert.Equal(application.Token, error.CancellationToken);
                }
                else
                {
                    Assert.Same(fault, await Assert.ThrowsAsync<InvalidOperationException>(ExitTransactionAsync));
                }

                // Observe rollback before the owner connection can trigger pool reset.
                Assert.Equal(ConnectionState.Open, owner.State);
                Assert.Equal(17, Assert.IsType<int>(await observeRow.ExecuteScalarAsync(token)));
            }

            await using var returned = await source.OpenConnectionAsync(token);
            Assert.Equal(originalBackend, await BackendAsync(returned, token));
            await using var verify = new NpgsqlCommand($"SELECT value FROM {table} WHERE id = 1", returned);
            Assert.Equal(17, Assert.IsType<int>(await verify.ExecuteScalarAsync(token)));
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task<int> BackendAsync(NpgsqlConnection connection, CancellationToken token)
    {
        await using var identify = new NpgsqlCommand("SELECT pg_backend_pid()", connection);
        return Assert.IsType<int>(await identify.ExecuteScalarAsync(token));
    }
}

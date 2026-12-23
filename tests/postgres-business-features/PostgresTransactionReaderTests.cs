using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresTransactionReaderTests
{
    [Fact]
    public Task MaterializesTheTransactionsOwnWritesBeforeReturningTheBorrow() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            var backend = await BorrowBackendAsync(source, token);
            var result = await PostgresWriteTransaction.ExecuteAndReadAsync(source,
            [
                new($"INSERT INTO {table} (id, amount) VALUES (1, 20), (2, 40)"),
                new($"UPDATE {table} SET amount = amount + @increment WHERE id = @id", ("increment", 9), ("id", 1))
            ], new PostgresScalarQuery<int>($"SELECT amount FROM {table} WHERE id >= @first ORDER BY id",
                2, ("first", 1)), token);

            Assert.Equal(new[] { 29, 40 }, result.ToArray());
            Assert.Equal(2L, await ScalarAsync<long>(observer, $"SELECT count(*) FROM {table}", token));
            Assert.Equal(backend, await BorrowBackendAsync(source, token));

            await CommandAsync(observer, $"UPDATE {table} SET amount = 7", token);
            Assert.Equal(new[] { 29, 40 }, result.ToArray());
        });

    [Fact]
    public Task APartiallyConsumedReaderIsReleasedAndEarlierWritesRollBack() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            var backend = await BorrowBackendAsync(source, token);
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                PostgresWriteTransaction.ExecuteAndReadAsync(source,
                    [new($"INSERT INTO {table} (id, amount) VALUES (1, 20), (2, 30), (3, 40)")],
                    new PostgresScalarQuery<int>($"SELECT amount FROM {table} ORDER BY id", 1), token));

            Assert.Equal("The PostgreSQL query exceeded its row limit.", failure.Message);
            Assert.Equal(0L, await ScalarAsync<long>(observer, $"SELECT count(*) FROM {table}", token));
            Assert.Equal(backend, await BorrowBackendAsync(source, token));
        });

    [Fact]
    public Task ACompletedReadCannotPublishAnUnacknowledgedTransactionResult() =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            var sequence = table + "_reads";
            await CommandAsync(observer, $"CREATE SEQUENCE {sequence}", token);
            try
            {
                var failure = await Assert.ThrowsAsync<PostgresCommitException>(() =>
                    PostgresWriteTransaction.ExecuteAndReadAsync(source,
                        [new($"INSERT INTO {table} (id, amount) VALUES (1, 30), (1, 40)")],
                        new PostgresScalarQuery<long>($"SELECT nextval('{sequence}')", 1), token));

                Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
                Assert.True(await ScalarAsync<bool>(observer, $"SELECT is_called FROM {sequence}", token));
                Assert.Equal(1L, await ScalarAsync<long>(observer, $"SELECT last_value FROM {sequence}", token));
                Assert.Equal(0L, await ScalarAsync<long>(observer, $"SELECT count(*) FROM {table}", token));
                Assert.True(await BorrowBackendAsync(source, token) > 0);
            }
            finally
            {
                await CommandAsync(observer, $"DROP SEQUENCE {sequence}", CancellationToken.None);
            }
        }, deferredConstraint: true);

    [Theory]
    [InlineData("SELECT 1, 2", "The PostgreSQL query must return one column.")]
    [InlineData("SELECT 1; SELECT 2", "The PostgreSQL query must return one result set.")]
    public Task RejectsUnexpectedQueryShapeAndLeavesNoCommittedWrite(string sql, string expectedError) =>
        WithTableAsync(async (source, observer, table, token) =>
        {
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                PostgresWriteTransaction.ExecuteAndReadAsync(source,
                    [new($"INSERT INTO {table} (id, amount) VALUES (1, 20)")],
                    new PostgresScalarQuery<int>(sql, 2), token));

            Assert.Equal(expectedError, failure.Message);
            Assert.Equal(0L, await ScalarAsync<long>(observer, $"SELECT count(*) FROM {table}", token));
            Assert.True(await BorrowBackendAsync(source, token) > 0);
        });

    private static async Task WithTableAsync(Func<NpgsqlDataSource, NpgsqlConnection, string, CancellationToken, Task> test,
        bool deferredConstraint = false)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 10, CommandTimeout = 10 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var token = deadline.Token;
        var table = "owned_read_" + Guid.NewGuid().ToString("N");
        var constraint = deferredConstraint ? "UNIQUE (id) DEFERRABLE INITIALLY DEFERRED" : "PRIMARY KEY (id)";

        await using var observer = await observerSource.OpenConnectionAsync(token);
        await CommandAsync(observer, $"CREATE TABLE {table} (id integer NOT NULL, amount integer NOT NULL, {constraint})", token);
        try
        {
            await test(source, observer, table, token);
        }
        finally
        {
            await CommandAsync(observer, $"DROP TABLE {table}", CancellationToken.None);
        }
    }

    private static async Task<int> BorrowBackendAsync(NpgsqlDataSource source, CancellationToken token)
    {
        await using var connection = await source.OpenConnectionAsync(token);
        return await ScalarAsync<int>(connection, "SELECT pg_backend_pid()", token);
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return Assert.IsType<T>(await command.ExecuteScalarAsync(token));
    }

    private static async Task CommandAsync(NpgsqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(token);
    }
}

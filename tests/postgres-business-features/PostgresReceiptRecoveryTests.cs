using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresReceiptRecoveryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingApplicationReplyIsRecoveredByStableIdentity(bool firstCommitted)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString)
        {
            MaxPoolSize = 1,
            Timeout = 15,
            CommandTimeout = 15
        };
        await using var initialSource = PostgresSetupProbe.Create(options.ConnectionString);
        await using var recoverySource = PostgresSetupProbe.Create(options.ConnectionString);
        var suffix = Guid.NewGuid().ToString("N");
        var tables = new Tables("recovery_account_" + suffix, "recovery_receipt_" + suffix);
        var pendingId = Guid.NewGuid();
        var independentId = Guid.NewGuid();

        try
        {
            int initialBackend;
            await using (var initial = await initialSource.OpenConnectionAsync())
            {
                await using var setup = new NpgsqlCommand($"""
                    CREATE TABLE {tables.Account} (id integer PRIMARY KEY, balance integer NOT NULL);
                    CREATE TABLE {tables.Receipts} (
                        id uuid PRIMARY KEY, amount integer NOT NULL, balance_after integer NOT NULL
                    );
                    INSERT INTO {tables.Account} VALUES (1, 10);
                    """, initial);
                await setup.ExecuteNonQueryAsync();
                initialBackend = await ScalarAsync<int>(initial, "SELECT pg_backend_pid()");
                await Assert.ThrowsAsync<ApplicationReplyLostException>(() =>
                    ApplyWithInterruptedReplyAsync(initial, tables, pendingId, firstCommitted));
            }

            await using var recovery = await recoverySource.OpenConnectionAsync();
            Assert.NotEqual(initialBackend, await ScalarAsync<int>(recovery, "SELECT pg_backend_pid()"));
            Assert.Equal(firstCommitted ? 13 : 10, await BalanceAsync(recovery, tables));
            (int Amount, int Balance)? original = firstCommitted ? (3, 13) : null;
            Assert.Equal(original, await ReadReceiptAsync(recovery, null, tables, pendingId));

            await using (var independent = await recovery.BeginTransactionAsync())
            {
                var result = await RecordAndApplyAsync(recovery, independent, tables, independentId, 5);
                Assert.Equal(firstCommitted ? 18 : 15, result);
                await independent.CommitAsync();
            }

            var expectedReply = firstCommitted ? 13 : 18;
            Assert.Equal(expectedReply, await RecoverOrApplyAsync(recovery, tables, pendingId, 3));
            Assert.Equal(expectedReply, await RecoverOrApplyAsync(recovery, tables, pendingId, 3));
            Assert.Equal(18, await BalanceAsync(recovery, tables));
            Assert.Equal<(int Amount, int Balance)?>((3, expectedReply),
                await ReadReceiptAsync(recovery, null, tables, pendingId));
            Assert.Equal<(int Amount, int Balance)?>((5, firstCommitted ? 18 : 15),
                await ReadReceiptAsync(recovery, null, tables, independentId));
            Assert.Equal(2L, await ScalarAsync<long>(recovery, $"SELECT count(*) FROM {tables.Receipts}"));
        }
        finally
        {
            await using var cleanup = await initialSource.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand(
                $"DROP TABLE IF EXISTS {tables.Receipts}, {tables.Account}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task<int> ApplyWithInterruptedReplyAsync(
        NpgsqlConnection connection, Tables tables, Guid id, bool commit)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        await RecordAndApplyAsync(connection, transaction, tables, id, 3);
        if (commit) await transaction.CommitAsync();
        else await transaction.RollbackAsync();

        // Simulate loss of the application reply after the database call finishes.
        throw new ApplicationReplyLostException();
    }

    private static async Task<int> RecoverOrApplyAsync(
        NpgsqlConnection connection, Tables tables, Guid id, int amount)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        var recorded = await ReadReceiptAsync(connection, transaction, tables, id);
        int result;
        if (recorded is { } receipt)
        {
            Assert.Equal(amount, receipt.Amount);
            result = receipt.Balance;
        }
        else
        {
            result = await RecordAndApplyAsync(connection, transaction, tables, id, amount);
        }
        await transaction.CommitAsync();
        return result;
    }

    private static async Task<int> RecordAndApplyAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Tables tables, Guid id, int amount)
    {
        await using var command = new NpgsqlCommand($"""
            WITH changed AS (
                UPDATE {tables.Account}
                SET balance = balance + @amount WHERE id = 1
                RETURNING balance
            )
            INSERT INTO {tables.Receipts} (id, amount, balance_after)
            SELECT @id, @amount, balance FROM changed
            RETURNING balance_after
            """, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("amount", amount);
        return Assert.IsType<int>(await command.ExecuteScalarAsync());
    }

    private static async Task<(int Amount, int Balance)?> ReadReceiptAsync(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, Tables tables, Guid id)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT amount, balance_after FROM {tables.Receipts} WHERE id = @id", connection, transaction);
        command.Parameters.AddWithValue("id", id);
        await using var rows = await command.ExecuteReaderAsync();
        if (!await rows.ReadAsync()) return null;
        var receipt = (rows.GetInt32(0), rows.GetInt32(1));
        Assert.False(await rows.ReadAsync());
        return receipt;
    }

    private static Task<int> BalanceAsync(NpgsqlConnection connection, Tables tables) =>
        ScalarAsync<int>(connection, $"SELECT balance FROM {tables.Account} WHERE id = 1");

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return Assert.IsType<T>(await command.ExecuteScalarAsync());
    }

    private sealed record Tables(string Account, string Receipts);
    private sealed class ApplicationReplyLostException : Exception { }
}

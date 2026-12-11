using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresOutboxAtomicityTests
{
    [Fact]
    public Task BusinessChangeAndOutboxIntentBecomeVisibleTogether()
        => WithTablesAsync(async (source, observer, tables) =>
        {
            var invoice = new Invoice(Guid.NewGuid(), Guid.NewGuid(), 13, "invoice-recorded:13");
            await using (var writer = await source.OpenConnectionAsync())
            {
                Assert.NotEqual(await BackendIdAsync(writer), await BackendIdAsync(observer));
                await using var transaction = await writer.BeginTransactionAsync();
                await InsertInvoiceAsync(writer, transaction, tables, invoice);
                await InsertIntentAsync(writer, transaction, tables, invoice);
                Assert.Equal((0L, 0L), await ReadCountsAsync(observer, tables));
                await transaction.CommitAsync();
            }

            Assert.Equal((1L, 1L), await ReadCountsAsync(observer, tables));
            await AssertStoredPairAsync(observer, tables, invoice);
        });

    [Fact]
    public Task ConflictingOutboxIdentityRollsBackTheNewBusinessChange()
        => WithTablesAsync(async (source, observer, tables) =>
        {
            var original = new Invoice(Guid.NewGuid(), Guid.NewGuid(), 13, "invoice-recorded:13");
            var conflicting = new Invoice(Guid.NewGuid(), original.SubmissionId, 25, "invoice-recorded:25");
            await using (var writer = await source.OpenConnectionAsync())
            {
                await using (var accepted = await writer.BeginTransactionAsync())
                {
                    await InsertInvoiceAsync(writer, accepted, tables, original);
                    await InsertIntentAsync(writer, accepted, tables, original);
                    await accepted.CommitAsync();
                }

                await using var rejected = await writer.BeginTransactionAsync();
                await InsertInvoiceAsync(writer, rejected, tables, conflicting);
                var error = await Assert.ThrowsAsync<PostgresException>(
                    () => InsertIntentAsync(writer, rejected, tables, conflicting));
                Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
                await rejected.RollbackAsync();
            }

            Assert.Equal((1L, 1L), await ReadCountsAsync(observer, tables));
            await AssertStoredPairAsync(observer, tables, original);
        });

    private static async Task InsertInvoiceAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Tables tables, Invoice invoice)
    {
        await using var command = new NpgsqlCommand(
            $"INSERT INTO {tables.Invoices} (operation_id, amount) VALUES (@operation, @amount)",
            connection, transaction);
        command.Parameters.AddWithValue("operation", invoice.OperationId);
        command.Parameters.AddWithValue("amount", invoice.Amount);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private static async Task InsertIntentAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Tables tables, Invoice invoice)
    {
        await using var command = new NpgsqlCommand($"""
            INSERT INTO {tables.Intents} (submission_id, operation_id, request)
            VALUES (@submission, @operation, @request)
            """, connection, transaction);
        command.Parameters.AddWithValue("submission", invoice.SubmissionId);
        command.Parameters.AddWithValue("operation", invoice.OperationId);
        command.Parameters.AddWithValue("request", invoice.Request);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private static async Task<(long Invoices, long Intents)> ReadCountsAsync(NpgsqlConnection connection, Tables tables)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT (SELECT count(*) FROM {tables.Invoices}), (SELECT count(*) FROM {tables.Intents})
            """, connection);
        await using var rows = await command.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        return (rows.GetInt64(0), rows.GetInt64(1));
    }

    private static async Task AssertStoredPairAsync(NpgsqlConnection connection, Tables tables, Invoice expected)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT invoice.operation_id, intent.submission_id, invoice.amount, intent.request
            FROM {tables.Invoices} AS invoice
            JOIN {tables.Intents} AS intent ON intent.operation_id = invoice.operation_id
            """, connection);
        await using var rows = await command.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        Assert.Equal(expected, new Invoice(rows.GetGuid(0), rows.GetGuid(1), rows.GetInt32(2), rows.GetString(3)));
        Assert.False(await rows.ReadAsync());
    }

    private static async Task<int> BackendIdAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT pg_backend_pid()", connection);
        return Assert.IsType<int>(await command.ExecuteScalarAsync());
    }

    private static async Task WithTablesAsync(Func<NpgsqlDataSource, NpgsqlConnection, Tables, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString)
        {
            MaxPoolSize = 1,
            Timeout = 15,
            CommandTimeout = 15
        };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        var suffix = Guid.NewGuid().ToString("N");
        var tables = new Tables("outbox_invoices_" + suffix, "outbox_intents_" + suffix);
        try
        {
            await using (var setup = await source.OpenConnectionAsync())
            await using (var create = new NpgsqlCommand($"""
                CREATE TABLE {tables.Invoices} (operation_id uuid PRIMARY KEY, amount integer NOT NULL);
                CREATE TABLE {tables.Intents} (
                    submission_id uuid PRIMARY KEY,
                    operation_id uuid NOT NULL REFERENCES {tables.Invoices},
                    request text NOT NULL
                );
                """, setup))
                await create.ExecuteNonQueryAsync();

            await using var observer = await observerSource.OpenConnectionAsync();
            await test(source, observer, tables);
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {tables.Intents}, {tables.Invoices}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed record Tables(string Invoices, string Intents);
    private sealed record Invoice(Guid OperationId, Guid SubmissionId, int Amount, string Request);
}

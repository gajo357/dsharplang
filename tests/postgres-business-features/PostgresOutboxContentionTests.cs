using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresOutboxContentionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompetingSubmissionLeavesOneCompletePair(bool ownerCommits)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString)
        {
            MaxPoolSize = 2,
            Timeout = 15,
            CommandTimeout = 20
        };
        await using var writers = PostgresSetupProbe.Create(options.ConnectionString);
        await using var observerSource = PostgresSetupProbe.Create(options.ConnectionString);
        var suffix = Guid.NewGuid().ToString("N");
        var tables = new Tables("contention_invoices_" + suffix, "contention_intents_" + suffix);
        var submission = Guid.NewGuid();
        var ownerInvoice = new Invoice(Guid.NewGuid(), submission, 13, "invoice-recorded:13");
        var waitingInvoice = new Invoice(Guid.NewGuid(), submission, 25, "invoice-recorded:25");

        try
        {
            await using (var setup = await writers.OpenConnectionAsync())
            await using (var create = new NpgsqlCommand($"""
                CREATE TABLE {tables.Invoices} (operation_id uuid PRIMARY KEY, amount integer NOT NULL);
                CREATE TABLE {tables.Intents} (
                    submission_id uuid PRIMARY KEY,
                    operation_id uuid NOT NULL REFERENCES {tables.Invoices},
                    request text NOT NULL
                );
                """, setup))
                await create.ExecuteNonQueryAsync();

            await using var owner = await writers.OpenConnectionAsync();
            await using var waiter = await writers.OpenConnectionAsync();
            await using var observer = await observerSource.OpenConnectionAsync();
            var ownerBackend = await BackendIdAsync(owner);
            var waitingBackend = await BackendIdAsync(waiter);
            Assert.Equal(3, new[] { ownerBackend, waitingBackend, await BackendIdAsync(observer) }.Distinct().Count());

            await using var ownerTransaction = await owner.BeginTransactionAsync();
            await using var waitingTransaction = await waiter.BeginTransactionAsync();
            await InsertInvoiceAsync(owner, ownerTransaction, tables, ownerInvoice);
            await InsertIntentAsync(owner, ownerTransaction, tables, ownerInvoice);
            await InsertInvoiceAsync(waiter, waitingTransaction, tables, waitingInvoice);

            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(18));
            var pending = InsertIntentAsync(waiter, waitingTransaction, tables, waitingInvoice, deadline.Token);
            var ownerFinished = false;
            try
            {
                await WaitForSubmissionLockAsync(observer, ownerBackend, waitingBackend, pending, deadline.Token);
                Assert.Equal((0L, 0L), await ReadCountsAsync(observer, tables));

                if (ownerCommits)
                {
                    await ownerTransaction.CommitAsync(deadline.Token);
                    ownerFinished = true;
                    var conflict = await Assert.ThrowsAsync<PostgresException>(() => pending);
                    Assert.Equal(PostgresErrorCodes.UniqueViolation, conflict.SqlState);
                    await waitingTransaction.RollbackAsync();
                }
                else
                {
                    await ownerTransaction.RollbackAsync(deadline.Token);
                    ownerFinished = true;
                    await pending;
                    Assert.Equal((0L, 0L), await ReadCountsAsync(observer, tables));
                    await waitingTransaction.CommitAsync(deadline.Token);
                }
            }
            finally
            {
                try
                {
                    if (!ownerFinished) await ownerTransaction.RollbackAsync();
                }
                finally
                {
                    // Drain the waiter before its transaction and connection are disposed.
                    try { await pending; }
                    catch (NpgsqlException) { }
                    catch (OperationCanceledException) { }
                }
            }

            Assert.Equal((1L, 1L), await ReadCountsAsync(observer, tables));
            await AssertStoredPairAsync(observer, tables, ownerCommits ? ownerInvoice : waitingInvoice);
        }
        finally
        {
            await using var cleanup = await writers.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand(
                $"DROP TABLE IF EXISTS {tables.Intents}, {tables.Invoices}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task WaitForSubmissionLockAsync(NpgsqlConnection observer, int owner, int waiter,
        Task pending, CancellationToken cancellationToken)
    {
        await using var query = new NpgsqlCommand(
            "SELECT @owner = ANY(pg_blocking_pids(@waiter))", observer);
        query.Parameters.AddWithValue("owner", owner);
        query.Parameters.AddWithValue("waiter", waiter);
        while (true)
        {
            var blocked = Assert.IsType<bool>(await query.ExecuteScalarAsync(cancellationToken));
            Assert.False(pending.IsCompleted, "The waiter completed while the owner still held the submission key.");
            if (blocked) return;
            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
        }
    }

    private static async Task InsertInvoiceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Tables tables, Invoice invoice)
    {
        await using var insert = new NpgsqlCommand(
            $"INSERT INTO {tables.Invoices} (operation_id, amount) VALUES (@operation, @amount)", connection, transaction);
        insert.Parameters.AddWithValue("operation", invoice.OperationId);
        insert.Parameters.AddWithValue("amount", invoice.Amount);
        Assert.Equal(1, await insert.ExecuteNonQueryAsync());
    }

    private static async Task InsertIntentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Tables tables, Invoice invoice, CancellationToken cancellationToken = default)
    {
        await using var insert = new NpgsqlCommand($"""
            INSERT INTO {tables.Intents} (submission_id, operation_id, request)
            VALUES (@submission, @operation, @request)
            """, connection, transaction);
        insert.Parameters.AddWithValue("submission", invoice.SubmissionId);
        insert.Parameters.AddWithValue("operation", invoice.OperationId);
        insert.Parameters.AddWithValue("request", invoice.Request);
        Assert.Equal(1, await insert.ExecuteNonQueryAsync(cancellationToken));
    }

    private static async Task<(long Invoices, long Intents)> ReadCountsAsync(NpgsqlConnection connection, Tables tables)
    {
        await using var query = new NpgsqlCommand($"""
            SELECT (SELECT count(*) FROM {tables.Invoices}), (SELECT count(*) FROM {tables.Intents})
            """, connection);
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        return (rows.GetInt64(0), rows.GetInt64(1));
    }

    private static async Task AssertStoredPairAsync(NpgsqlConnection observer, Tables tables, Invoice expected)
    {
        await using var query = new NpgsqlCommand($"""
            SELECT invoice.operation_id, intent.submission_id, invoice.amount, intent.request
            FROM {tables.Invoices} AS invoice
            JOIN {tables.Intents} AS intent ON intent.operation_id = invoice.operation_id
            """, observer);
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        Assert.Equal(expected, new Invoice(rows.GetGuid(0), rows.GetGuid(1), rows.GetInt32(2), rows.GetString(3)));
        Assert.False(await rows.ReadAsync());
    }

    private static async Task<int> BackendIdAsync(NpgsqlConnection connection)
    {
        await using var query = new NpgsqlCommand("SELECT pg_backend_pid()", connection);
        return Assert.IsType<int>(await query.ExecuteScalarAsync());
    }

    private sealed record Tables(string Invoices, string Intents);
    private sealed record Invoice(Guid OperationId, Guid SubmissionId, int Amount, string Request);
}

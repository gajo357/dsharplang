using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresRepeatSafeEvidenceTests
{
    [Fact]
    public async Task MatchingConcurrentOperationsApplyOnceAndConflictingReuseIsRejected()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 3 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        var suffix = Guid.NewGuid().ToString("N");
        var operations = "ops_" + suffix;
        var account = "account_" + suffix;
        var operationId = Guid.NewGuid().ToString("N");
        await using (var setup = await source.OpenConnectionAsync())
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {operations} (id text PRIMARY KEY, amount integer NOT NULL); CREATE TABLE {account} (id integer PRIMARY KEY, balance integer NOT NULL); INSERT INTO {account} VALUES (1, 10)", setup);
            await create.ExecuteNonQueryAsync();
        }

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrived = 0;
        async Task<string> Attempt(int amount, bool synchronize)
        {
            await using var connection = await source.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            if (synchronize)
            {
                if (Interlocked.Increment(ref arrived) == 2) ready.TrySetResult();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            await using var insert = new NpgsqlCommand($"INSERT INTO {operations} (id, amount) VALUES (@id, @amount) ON CONFLICT (id) DO NOTHING RETURNING amount", connection, transaction);
            insert.Parameters.AddWithValue("id", operationId);
            insert.Parameters.AddWithValue("amount", amount);
            var inserted = await insert.ExecuteScalarAsync();
            if (inserted is not null)
            {
                await using var update = new NpgsqlCommand($"UPDATE {account} SET balance = balance + @amount WHERE id = 1", connection, transaction);
                update.Parameters.AddWithValue("amount", amount);
                Assert.Equal(1, await update.ExecuteNonQueryAsync());
                await transaction.CommitAsync();
                return "applied";
            }
            await using var read = new NpgsqlCommand($"SELECT amount FROM {operations} WHERE id = @id", connection, transaction);
            read.Parameters.AddWithValue("id", operationId);
            var existing = await read.ExecuteScalarAsync();
            Assert.NotNull(existing);
            if ((int)existing != amount)
            {
                await transaction.RollbackAsync();
                return "conflict";
            }
            await transaction.CommitAsync();
            return "duplicate";
        }

        try
        {
            var outcomes = await Task.WhenAll(Attempt(1, true), Attempt(1, true)).WaitAsync(TimeSpan.FromSeconds(45));
            Assert.Equal(new[] { "applied", "duplicate" }, outcomes.OrderBy(x => x, StringComparer.Ordinal).ToArray());
            Assert.Equal("conflict", await Attempt(2, false));
            await using var verify = await source.OpenConnectionAsync();
            await using var verifyOperation = new NpgsqlCommand($"SELECT count(*), min(amount) FROM {operations}", verify);
            await using (var reader = await verifyOperation.ExecuteReaderAsync())
            {
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1L, reader.GetInt64(0));
                Assert.Equal(1, reader.GetInt32(1));
                Assert.False(await reader.ReadAsync());
            }
            await using var verifyBalance = new NpgsqlCommand($"SELECT balance FROM {account} WHERE id = 1", verify);
            Assert.Equal(11, (int)(await verifyBalance.ExecuteScalarAsync())!);
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {operations}; DROP TABLE IF EXISTS {account}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

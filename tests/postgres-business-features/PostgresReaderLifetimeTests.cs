using System.Data;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresReaderLifetimeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PartiallyConsumedReaderIsReleasedBeforeTransactionAndPoolReuse(bool commit)
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 15, CommandTimeout = 15 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        var table = "reader_lifetime_" + Guid.NewGuid().ToString("N");
        await using (var setup = await source.OpenConnectionAsync())
        await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", setup))
            await create.ExecuteNonQueryAsync();

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Task<NpgsqlConnection>? waiting = null;
        try
        {
            int backend;
            await using (var owner = await source.OpenConnectionAsync(deadline.Token))
            {
                await using var identify = new NpgsqlCommand("SELECT pg_backend_pid()", owner);
                backend = Assert.IsType<int>(await identify.ExecuteScalarAsync(deadline.Token));
                await using var transaction = await owner.BeginTransactionAsync(deadline.Token);
                await using var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", owner, transaction);
                Assert.Equal(1, await insert.ExecuteNonQueryAsync(deadline.Token));

                await using (var batch = new NpgsqlBatch(owner, transaction))
                {
                    batch.BatchCommands.Add(new("SELECT number FROM generate_series(1,3) AS series(number) ORDER BY number"));
                    batch.BatchCommands.Add(new("SELECT 99"));
                    await using var reader = await batch.ExecuteReaderAsync(CommandBehavior.SequentialAccess, deadline.Token);
                    Assert.True(await reader.ReadAsync(deadline.Token));
                    Assert.Equal(1, reader.GetInt32(0));

                    waiting = source.OpenConnectionAsync(deadline.Token).AsTask();
                    Assert.False(waiting.IsCompleted);
                }

                await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", owner, transaction);
                Assert.Equal(1L, Assert.IsType<long>(await count.ExecuteScalarAsync(deadline.Token)));
                if (commit) await transaction.CommitAsync(deadline.Token);
                else await transaction.RollbackAsync(deadline.Token);
                Assert.False(waiting.IsCompleted);
            }

            await using var returned = await waiting;
            waiting = null;
            await using var verify = new NpgsqlCommand($"SELECT pg_backend_pid(), count(*) FROM {table}", returned);
            await using var result = await verify.ExecuteReaderAsync(deadline.Token);
            Assert.True(await result.ReadAsync(deadline.Token));
            Assert.Equal(backend, result.GetInt32(0));
            Assert.Equal(commit ? 1L : 0L, result.GetInt64(1));
            Assert.False(await result.ReadAsync(deadline.Token));
            Assert.False(await result.NextResultAsync(deadline.Token));
        }
        finally
        {
            // A failing assertion can unwind the owner before it awaits the borrower.
            try
            {
                if (waiting is not null)
                {
                    await deadline.CancelAsync();
                    try { await using var abandoned = await waiting; }
                    catch (OperationCanceledException) { }
                }
            }
            finally
            {
                await using var cleanup = await source.OpenConnectionAsync();
                await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
                await drop.ExecuteNonQueryAsync();
            }
        }
    }
}

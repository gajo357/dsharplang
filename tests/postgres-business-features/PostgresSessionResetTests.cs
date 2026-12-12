using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresSessionResetTests
{
    [Fact]
    public async Task ReturnedBackendClearsSessionSettingAndTemporaryTable()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString)
        {
            ApplicationName = "dsharp-pool-fixture",
            MaxPoolSize = 1,
            Timeout = 15,
            CommandTimeout = 15
        };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var cancellation = deadline.Token;

        int backend;
        await using (var first = await source.OpenConnectionAsync(cancellation))
        {
            await using (var setup = new NpgsqlBatch(first))
            {
                setup.BatchCommands.Add(new("SET application_name TO 'dsharp-borrow-fixture'"));
                setup.BatchCommands.Add(new("CREATE TEMPORARY TABLE dsharp_scope_fixture (value integer) ON COMMIT PRESERVE ROWS"));
                setup.BatchCommands.Add(new("INSERT INTO pg_temp.dsharp_scope_fixture VALUES (17)"));
                await setup.ExecuteNonQueryAsync(cancellation);
            }

            await using var verify = new NpgsqlCommand("""
                SELECT pg_backend_pid(), current_setting('application_name'), value
                FROM pg_temp.dsharp_scope_fixture
                """, first);
            await using var reader = await verify.ExecuteReaderAsync(cancellation);
            Assert.True(await reader.ReadAsync(cancellation));
            backend = reader.GetInt32(0);
            Assert.Equal("dsharp-borrow-fixture", reader.GetString(1));
            Assert.Equal(17, reader.GetInt32(2));
            Assert.False(await reader.ReadAsync(cancellation));
        }

        await using var next = await source.OpenConnectionAsync(cancellation);
        await using var check = new NpgsqlCommand("""
            SELECT pg_backend_pid(), current_setting('application_name'),
                to_regclass('pg_temp.dsharp_scope_fixture') IS NULL
            """, next);
        await using var result = await check.ExecuteReaderAsync(cancellation);
        Assert.True(await result.ReadAsync(cancellation));
        Assert.Equal(backend, result.GetInt32(0));
        Assert.Equal(options.ApplicationName, result.GetString(1));
        Assert.True(result.GetBoolean(2));
        Assert.False(await result.ReadAsync(cancellation));
    }
}

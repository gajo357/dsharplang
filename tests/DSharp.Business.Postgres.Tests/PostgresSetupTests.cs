using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresSetupTests
{
    [Fact]
    public async Task PooledConnectionsRollbackCommitAndReopen()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        var table = "setup_" + Guid.NewGuid().ToString("N");
        try
        {
            int backend;
            await using (var connection = await source.OpenConnectionAsync())
            {
                await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY, value text NOT NULL)", connection))
                    await create.ExecuteNonQueryAsync();
                await using (var pid = new NpgsqlCommand("SELECT pg_backend_pid()", connection))
                    backend = (int)(await pid.ExecuteScalarAsync())!;
                await using (var role = new NpgsqlCommand("SELECT rolsuper FROM pg_roles WHERE rolname = current_user", connection))
                    Assert.False((bool)(await role.ExecuteScalarAsync())!);
                await using (var rollback = await connection.BeginTransactionAsync())
                {
                    await using var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1, 'rollback')", connection, rollback);
                    await insert.ExecuteNonQueryAsync();
                    await rollback.RollbackAsync();
                }
                await using (var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection))
                    Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
                await using (var commit = await connection.BeginTransactionAsync())
                {
                    await using var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1, 'committed')", connection, commit);
                    await insert.ExecuteNonQueryAsync();
                    await commit.CommitAsync();
                }
            }
            await using var reopened = await source.OpenConnectionAsync();
            await using var read = new NpgsqlCommand($"SELECT pg_backend_pid(), value FROM {table} WHERE id = 1", reopened);
            await using var reader = await read.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(backend, reader.GetInt32(0));
            Assert.Equal("committed", reader.GetString(1));
            Assert.False(await reader.ReadAsync());
        }
        finally
        {
            await using var cleanup = await source.OpenConnectionAsync();
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", cleanup);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

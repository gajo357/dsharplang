using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresConstraintTests
{
    [Fact]
    public async Task InvalidCredentialIsRejected()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString);
        var invalid = Guid.NewGuid().ToString("N");
        if (invalid == options.Password) invalid += "x";
        options.Password = invalid;
        await using var connection = new NpgsqlConnection(options.ConnectionString);
        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.OpenAsync());
        Assert.Equal(PostgresErrorCodes.InvalidPassword, error.SqlState);
    }

    [Fact]
    public async Task UniqueViolationIsObservedAndConnectionRemainsUsable()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        await using var source = PostgresSetupProbe.Create(connectionString);
        var table = "feature_" + Guid.NewGuid().ToString("N");
        await using var connection = await source.OpenConnectionAsync();
        try
        {
            await using (var create = new NpgsqlCommand($"CREATE TABLE {table} (id integer PRIMARY KEY)", connection))
                await create.ExecuteNonQueryAsync();
            await using (var insert = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", connection))
                await insert.ExecuteNonQueryAsync();
            await using (var duplicate = new NpgsqlCommand($"INSERT INTO {table} VALUES (1)", connection))
            {
                var error = await Assert.ThrowsAsync<PostgresException>(() => duplicate.ExecuteNonQueryAsync());
                Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
            }
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
            Assert.Equal(1L, (long)(await count.ExecuteScalarAsync())!);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

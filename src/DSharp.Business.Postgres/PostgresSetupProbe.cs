using System.Runtime.CompilerServices;
using Npgsql;

[assembly: InternalsVisibleTo("DBP")]

namespace DSharp.Business.Postgres;

// Setup-only probe; this does not bind a database resource to an actor or host.
internal static class PostgresSetupProbe
{
    internal static NpgsqlDataSource Create(string connectionString)
        => new NpgsqlDataSourceBuilder(connectionString).Build();
}

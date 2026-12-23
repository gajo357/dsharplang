using System.Runtime.ExceptionServices;
using Npgsql;

namespace DSharp.Business.Postgres;

internal sealed class PostgresWriteStatement(string sql, params (string Name, object? Value)[] parameters)
{
    internal string Sql { get; } = sql;
    internal IReadOnlyList<(string Name, object? Value)> Parameters { get; } =
        Array.AsReadOnly(parameters.ToArray());
}

// A failed commit call supplies no success result. The driver cause is needed
// to distinguish a server rejection from an uncertain outcome.
internal sealed class PostgresCommitException(Exception cause)
    : Exception("The PostgreSQL commit did not return success.", cause);

internal static class PostgresWriteTransaction
{
    // Statements are provider-owned SQL and must leave transaction control to this owner.
    internal static async Task ExecuteAsync(NpgsqlDataSource source, IReadOnlyList<PostgresWriteStatement> statements,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(statements);
        var writes = statements.ToArray();
        if (writes.Length == 0)
            throw new ArgumentException("At least one write statement is required.", nameof(statements));

        NpgsqlConnection? connection = null;
        NpgsqlTransaction? transaction = null;
        Exception? failure = null;
        try
        {
            connection = await source.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            foreach (var write in writes)
            {
                await using var command = new NpgsqlCommand(write.Sql, connection, transaction);
                foreach (var (name, value) in write.Parameters)
                    command.Parameters.AddWithValue(name, value ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // Observe the outcome once commit starts, even if the caller cancels.
                await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                throw new PostgresCommitException(error);
            }
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            // Npgsql disposes an uncommitted transaction and decides whether the borrow
            // can return to the pool. Cleanup never classifies or retries a failed commit.
            failure = await DisposeAsync(transaction, failure).ConfigureAwait(false);
            failure = await DisposeAsync(connection, failure).ConfigureAwait(false);
        }

        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
    }

    private static async ValueTask<Exception?> DisposeAsync(IAsyncDisposable? resource, Exception? failure)
    {
        if (resource is null)
            return failure;

        try
        {
            await resource.DisposeAsync().ConfigureAwait(false);
            return failure;
        }
        catch (Exception cleanup)
        {
            return failure is null ? cleanup : new AggregateException(failure, cleanup);
        }
    }
}

using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using Npgsql;

namespace DSharp.Business.Postgres;

internal sealed class PostgresWriteStatement(string sql, params (string Name, object? Value)[] parameters)
{
    internal string Sql { get; } = sql;
    internal IReadOnlyList<(string Name, object? Value)> Parameters { get; } =
        Array.AsReadOnly(parameters.ToArray());
}

internal sealed class PostgresScalarQuery<T>(string sql, int maximumRows,
    params (string Name, object? Value)[] parameters) where T : unmanaged
{
    internal string Sql { get; } = sql;
    internal int MaximumRows { get; } = maximumRows;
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
    internal static Task ExecuteAsync(NpgsqlDataSource source, IReadOnlyList<PostgresWriteStatement> statements,
        CancellationToken cancellationToken) =>
        ExecuteCoreAsync<bool>(source, statements, static (_, _, _) => ValueTask.FromResult(true), cancellationToken);

    internal static Task<ImmutableArray<T>> ExecuteAndReadAsync<T>(NpgsqlDataSource source,
        IReadOnlyList<PostgresWriteStatement> statements, PostgresScalarQuery<T> query,
        CancellationToken cancellationToken) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.MaximumRows);
        return ExecuteCoreAsync(source, statements,
            (connection, transaction, token) => ReadAsync(connection, transaction, query, token), cancellationToken);
    }

    private static async Task<TResult> ExecuteCoreAsync<TResult>(NpgsqlDataSource source,
        IReadOnlyList<PostgresWriteStatement> statements,
        Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, ValueTask<TResult>> read,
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
        TResult result = default!;
        try
        {
            connection = await source.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            foreach (var write in writes)
            {
                await using var command = new NpgsqlCommand(write.Sql, connection, transaction);
                BindParameters(command, write.Parameters);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            result = await read(connection, transaction, cancellationToken).ConfigureAwait(false);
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
        return result;
    }

    private static async ValueTask<ImmutableArray<T>> ReadAsync<T>(NpgsqlConnection connection,
        NpgsqlTransaction transaction, PostgresScalarQuery<T> query, CancellationToken cancellationToken)
        where T : unmanaged
    {
        var values = ImmutableArray.CreateBuilder<T>();
        var command = new NpgsqlCommand(query.Sql, connection, transaction);
        NpgsqlDataReader? reader = null;
        Exception? failure = null;
        try
        {
            BindParameters(command, query.Parameters);
            reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (reader.FieldCount != 1)
                throw new InvalidOperationException("The PostgreSQL query must return one column.");

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (values.Count == query.MaximumRows)
                    throw new InvalidOperationException("The PostgreSQL query exceeded its row limit.");
                values.Add(await reader.GetFieldValueAsync<T>(0, cancellationToken).ConfigureAwait(false));
            }
            if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("The PostgreSQL query must return one result set.");
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            failure = await DisposeAsync(reader, failure).ConfigureAwait(false);
            failure = await DisposeAsync(command, failure).ConfigureAwait(false);
        }

        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
        return values.ToImmutable();
    }

    private static void BindParameters(NpgsqlCommand command, IReadOnlyList<(string Name, object? Value)> parameters)
    {
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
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

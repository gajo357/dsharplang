using System.Net;
using System.Net.Sockets;
using DSharp.Business.Postgres;
using Npgsql;
using Xunit;

public sealed class PostgresCommitAcknowledgementTests
{
    [Fact]
    public async Task RecoverCommittedWriteWhenDriverLosesAcknowledgement()
    {
        var connectionString = Environment.GetEnvironmentVariable("DSHARP_POSTGRES_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Controlled PostgreSQL test connection is required.");
        var options = new NpgsqlConnectionStringBuilder(connectionString) { Timeout = 10, CommandTimeout = 10 };
        await using var source = PostgresSetupProbe.Create(options.ConnectionString);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = deadline.Token;
        var table = "commit_ack_" + Guid.NewGuid().ToString("N");
        var operationId = Guid.NewGuid();
        const int amount = 23;

        await using var observer = await source.OpenConnectionAsync(token);
        try
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} (id uuid PRIMARY KEY, amount integer NOT NULL)", observer);
            await create.ExecuteNonQueryAsync(token);

            var directory = Directory.CreateTempSubdirectory("dsharp-commit-");
            try
            {
                var socketName = $".s.PGSQL.{options.Port}";
                await using var gate = new CommitReplyGate(Path.Combine(directory.FullName, socketName), Upstream(options, socketName));
                var clientOptions = new NpgsqlConnectionStringBuilder(options.ConnectionString)
                {
                    Host = directory.FullName,
                    MaxPoolSize = 1
                };
                await using var clientSource = PostgresSetupProbe.Create(clientOptions.ConnectionString);
                await using var client = await clientSource.OpenConnectionAsync(token);
                await using var transaction = await client.BeginTransactionAsync(token);
                Assert.Equal(amount, await InsertAsync(client, transaction, table, operationId, amount, token));
                Assert.Null(await ReadReceiptAsync(observer, table, operationId, token));

                // There is just one outstanding request after this point. Keep
                // its server reply off the test connection without inspecting it.
                gate.WithholdReply();
                var commit = transaction.CommitAsync(token);
                try
                {
                    await gate.ReplyWithheld.WaitAsync(token);
                    Assert.Equal(amount, await ReadReceiptAsync(observer, table, operationId, token));
                    Assert.False(commit.IsCompleted);

                    await gate.DisconnectAsync();
                    var failure = await Assert.ThrowsAnyAsync<NpgsqlException>(() => commit.WaitAsync(token));
                    Assert.IsNotType<PostgresException>(failure);
                }
                finally
                {
                    await gate.DisconnectAsync();
                    // Observe the pending operation before disposing the failed borrow.
                    try { await commit; }
                    catch (NpgsqlException) { }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                }
            }
            finally { directory.Delete(recursive: true); }

            await using var recovery = await source.OpenConnectionAsync(token);
            Assert.Null(await InsertAsync(recovery, null, table, operationId, amount, token));
            Assert.Equal(amount, await ReadReceiptAsync(recovery, table, operationId, token));
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table}", recovery);
            Assert.Equal(1L, await count.ExecuteScalarAsync(token));
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP TABLE IF EXISTS {table}", observer);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task<int?> InsertAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string table,
        Guid id, int amount, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(
            $"INSERT INTO {table} (id, amount) VALUES (@id, @amount) ON CONFLICT (id) DO NOTHING RETURNING amount",
            connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("amount", amount);
        var result = await command.ExecuteScalarAsync(token);
        return result is null ? null : Assert.IsType<int>(result);
    }

    private static async Task<int?> ReadReceiptAsync(NpgsqlConnection connection, string table, Guid id, CancellationToken token)
    {
        await using var command = new NpgsqlCommand($"SELECT amount FROM {table} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        var result = await command.ExecuteScalarAsync(token);
        return result is null ? null : Assert.IsType<int>(result);
    }

    private static EndPoint Upstream(NpgsqlConnectionStringBuilder options, string socketName)
    {
        if (options.Host is { } host)
        {
            if (Path.IsPathFullyQualified(host)) return new UnixDomainSocketEndPoint(Path.Combine(host, socketName));
            if (host == "localhost") return new IPEndPoint(IPAddress.Loopback, options.Port);
            if (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address))
                return new IPEndPoint(address, options.Port);
        }
        throw new InvalidOperationException("Use a private PostgreSQL socket or a loopback test server.");
    }

    private sealed class CommitReplyGate : IAsyncDisposable
    {
        private readonly CancellationTokenSource stopping = new();
        private readonly TaskCompletionSource replyWithheld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Task relay;
        private int withhold;

        internal CommitReplyGate(string socketPath, EndPoint upstream) => relay = RelayAsync(socketPath, upstream);

        internal Task ReplyWithheld => replyWithheld.Task;

        internal void WithholdReply() => Volatile.Write(ref withhold, 1);

        internal async Task DisconnectAsync()
        {
            await stopping.CancelAsync();
            await relay;
        }

        public async ValueTask DisposeAsync()
        {
            try { await DisconnectAsync(); }
            finally { stopping.Dispose(); }
        }

        private async Task RelayAsync(string socketPath, EndPoint upstream)
        {
            using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            listener.Listen(1);
            var token = stopping.Token;
            try
            {
                using var client = await listener.AcceptAsync(token);
                using var server = new Socket(upstream.AddressFamily, SocketType.Stream, ProtocolType.Unspecified);
                await server.ConnectAsync(upstream, token);
                using var clientStream = new NetworkStream(client);
                using var serverStream = new NetworkStream(server);
                var request = clientStream.CopyToAsync(serverStream, token);
                var reply = ForwardRepliesAsync(serverStream, clientStream, token);
                await Task.WhenAny(request, reply);
                await stopping.CancelAsync();
                await Task.WhenAll(request, reply);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        private async Task ForwardRepliesAsync(Stream incoming, Stream outgoing, CancellationToken token)
        {
            var buffer = new byte[4096];
            while (true)
            {
                var count = await incoming.ReadAsync(buffer, token);
                if (count == 0) return;
                if (Volatile.Read(ref withhold) != 0)
                {
                    replyWithheld.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return;
                }
                await outgoing.WriteAsync(buffer.AsMemory(0, count), token);
            }
        }
    }
}

using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class FrozenHostSubscriptionsTests
{
    private static readonly ConfigurationRegistration Settings = new(
        new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]),
        [new("test", null)], [new("NUMBER", "number", ConfigurationEnvironmentFormat.Json)]);
    private static readonly JsonScalarRecordSchema NoticeSchema = new([new("value", JsonRecordFieldKind.Integer)]);

    [Theory]
    [InlineData("duplicate")]
    [InlineData("wrong target")]
    [InlineData("wrong message")]
    [InlineData("blank id")]
    [InlineData("invalid utf16")]
    [InlineData("nul")]
    [InlineData("missing codec")]
    [InlineData("encode only")]
    [InlineData("different codec id")]
    [InlineData("different codec schema")]
    [InlineData("codec id aliases another type")]
    public async Task RejectsInvalidSubscriptionsBeforeReadingSettingsOrOpening(string problem)
    {
        var calls = new Calls();
        var host = new CheckedApplicationHost<IReader>();
        var provider = new Reader();
        var first = Route("Audit", provider, calls, "audit");
        var second = Route("Index", provider, calls, "index");
        var subscription = Assert.Single(second.Subscriptions);
        var secondRoute = problem switch
        {
            "duplicate" => second with { Subscriptions = [subscription with { Id = "audit" }] },
            "wrong target" => second with { Subscriptions = [subscription with { Target = "Audit" }] },
            "wrong message" => second with { Subscriptions = [subscription with { MessageType = typeof(OtherNotice) }] },
            "blank id" => second with { Subscriptions = [subscription with { Id = " " }] },
            "invalid utf16" => second with { Subscriptions = [subscription with { Id = "\uD800" }] },
            "nul" => second with { Subscriptions = [subscription with { Id = "index\0name" }] },
            "missing codec" => second with { SubscriptionInput = null },
            "encode only" => second with
            {
                SubscriptionInput = TargetedJsonContract<Notice>.Record("notice", NoticeSchema, _ => throw new InvalidOperationException())
            },
            "different codec id" => second with { SubscriptionInput = Codec(calls, "another") },
            "different codec schema" => second with
            {
                SubscriptionInput = Codec(calls, "notice", new([new("different", JsonRecordFieldKind.Integer)]))
            },
            "codec id aliases another type" => (CheckedHostRegistration<IReader>)new CheckedHostDeclaration<IReader, OtherNotice, int>(
                "Index", "Reader", provider, false, static (reader, _) => reader, static (_, _) => Task.FromResult(0))
            {
                Subscriptions = [subscription with { MessageType = typeof(OtherNotice) }],
                SubscriptionInput = TargetedJsonContract<OtherNotice>.InputRecord("notice", NoticeSchema,
                    notice => [notice.Value], fields => new((int)fields.ValueAt(0)!))
            },
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        };

        var failure = await host.StartRoutesAsync(provider, _ => [first, secondRoute], Settings, "test", ReadSettings(calls),
            (_, _, _) =>
            {
                calls.Opens++;
                throw new InvalidOperationException("Invalid registration must stop before provider acquisition.");
            });
        Assert.Equal(new HostStartupFailure(HostStartupFailureKind.Registration), failure);
        Assert.Equal((0, 0, 0, 0), (calls.SettingsReads, calls.Opens, calls.CodecCalls, calls.ActorCalls));
        Assert.Null(host.GetSubscription("audit"));
        Assert.False(host.IsReady);
    }

    [Fact]
    public async Task FreezesOrdinalSubscriptionsAndKeepsSnapshotsHostLocal()
    {
        var host = new CheckedApplicationHost<IReader>();
        var other = new CheckedApplicationHost<IReader>();
        var provider = new Reader();
        var otherProvider = new Reader();
        var calls = new Calls();
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deadline = TimeSpan.FromSeconds(15);
        CheckedHostSubscription[] subscriptions = [new(" audit ", "Audit", typeof(Notice))];
        var source = Route("Audit", provider, calls, " audit ") with { Subscriptions = subscriptions };
        var signal = new CheckedHostDeclaration<IReader, Unit, int>("Signal", "Reader", provider, false,
            static (reader, _) => reader, static (_, _) => Task.FromResult(0))
        {
            Subscriptions = [new("unit.signal", "Signal", typeof(Unit))],
            SubscriptionInput = TargetedJsonContract<Unit>.Unit("unit")
        };
        var starting = host.StartRoutesAsync(provider, _ => [source, Route("Index", provider, calls, " Audit "), signal],
            Settings, "test", ReadSettings(calls), async (_, _, token) =>
            {
                calls.Opens++;
                opening.SetResult();
                await finishOpen.Task.WaitAsync(deadline, token);
                return new(provider, () =>
                {
                    calls.Releases++;
                    return ValueTask.CompletedTask;
                });
            });
        await opening.Task.WaitAsync(deadline);
        Assert.Null(host.GetSubscription(" audit "));
        subscriptions[0] = new("changed", "Audit", typeof(Notice));

        Assert.Null(await other.StartRoutesAsync(otherProvider, _ => [Route("Index", otherProvider, calls, " audit ")],
            Settings, "test", ReadSettings(calls), (_, _, _) => ValueTask.FromResult(
                new OpenedHostProvider<IReader>(otherProvider, static () => ValueTask.CompletedTask))));
        Assert.Equal("Index", other.GetSubscription(" audit ")!.Declaration.Target);
        Assert.Null(host.GetSubscription(" audit "));
        finishOpen.SetResult();
        Assert.Null(await starting.WaitAsync(deadline));

        var snapshot = Assert.IsType<FrozenHostSubscription>(host.GetSubscription(" audit "));
        Assert.Equal(new CheckedHostSubscription(" audit ", "Audit", typeof(Notice)), snapshot.Declaration);
        Assert.Equal("notice", snapshot.ContractId);
        Assert.True(snapshot.Contract.Matches(Codec(calls, "notice").Metadata.Bytes));
        Assert.Equal("Index", host.GetSubscription(" Audit ")!.Declaration.Target);
        Assert.Equal(typeof(Unit), host.GetSubscription("unit.signal")!.Declaration.MessageType);
        Assert.Null(host.GetSubscription("audit"));
        Assert.Null(host.GetSubscription("changed"));
        Assert.Null(other.GetSubscription(" Audit "));
        Assert.Equal((0, 0), (calls.CodecCalls, calls.ActorCalls));
        Assert.Equal(new HostShutdownResult(false, false), await host.StopAsync());
        Assert.Equal(1, calls.Releases);
        Assert.Null(host.GetSubscription(" audit "));
        Assert.Equal("Index", other.GetSubscription(" audit ")!.Declaration.Target);
        await other.StopAsync();
    }

    private static CheckedHostDeclaration<IReader, Notice, int> Route(string target, Reader provider, Calls calls, string id) =>
        new(target, "Reader", provider, false, (reader, _) => { calls.ActorCalls++; return reader; },
            (_, _) => { calls.ActorCalls++; return Task.FromResult(0); })
        {
            Subscriptions = [new(id, target, typeof(Notice))],
            SubscriptionInput = Codec(calls, "notice")
        };

    private static TargetedJsonContract<Notice> Codec(Calls calls, string id, JsonScalarRecordSchema? schema = null) =>
        TargetedJsonContract<Notice>.InputRecord(id, schema ?? NoticeSchema, notice =>
        {
            calls.CodecCalls++;
            return [notice.Value];
        }, fields =>
        {
            calls.CodecCalls++;
            return new((int)fields.ValueAt(0)!);
        });

    private static IEnumerable<KeyValuePair<string, string>> ReadSettings(Calls calls)
    {
        calls.SettingsReads++;
        yield return new("NUMBER", "42");
    }

    private interface IReader;
    private sealed class Reader : IReader;
    private readonly record struct Unit;
    private sealed record Notice(int Value);
    private sealed record OtherNotice(int Value);

    private sealed class Calls
    {
        internal int SettingsReads;
        internal int Opens;
        internal int Releases;
        internal int CodecCalls;
        internal int ActorCalls;
    }
}

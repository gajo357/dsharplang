using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class MultipleHostRoutesTests
{
    private static readonly ConfigurationRegistration Settings = new(
        new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]),
        [new("test", null)], [new("NUMBER", "number", ConfigurationEnvironmentFormat.Json)]);

    [Theory]
    [InlineData("empty")]
    [InlineData("duplicate target")]
    [InlineData("different provider")]
    [InlineData("different interface")]
    [InlineData("invalid candidate")]
    public async Task RejectsInvalidRouteSetBeforeSettingsOrProviderWork(string problem)
    {
        var host = new CheckedApplicationHost<IReader>();
        var provider = new object();
        var first = new CheckedHostDeclaration<IReader, int, int>("Read", "Reader", provider, false,
            static (reader, _) => new Actor(reader), static (actor, input) => Task.FromResult(((Actor)actor).Reader.Number + input));
        var second = Describe(provider);
        CheckedHostRegistration<IReader>[] routes = problem switch
        {
            "empty" => [],
            "duplicate target" => [first, second with { Target = first.Target }],
            "different provider" => [first, second with { Provider = new object() }],
            "different interface" => [first, second with { ResourceInterface = "Other.Reader" }],
            "invalid candidate" => [first, second with
            {
                DefaultActorType = typeof(Actor),
                Specializations = [new("Candidate", typeof(OtherActor), [typeof(IDisposable)])]
            }],
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        };
        var settingsReads = 0;
        var opens = 0;

        var failure = await host.StartRoutesAsync(provider, _ => routes, Settings, "test", Captured(), (_, _, _) =>
        {
            opens++;
            throw new InvalidOperationException("Registration must finish before opening a provider.");
        });

        Assert.Equal(new HostStartupFailure(HostStartupFailureKind.Registration), failure);
        Assert.Equal(0, settingsReads);
        Assert.Equal(0, opens);
        Assert.False(host.IsReady);
        Assert.Null(await host.TryRunRouteAsync<int, int>("Read", 5));
        Assert.Null(await host.TryRunRouteAsync<string, string>("Describe", "work"));
        Assert.Equal(new HostShutdownResult(false, false), await host.StopAsync());

        IEnumerable<KeyValuePair<string, string>> Captured()
        {
            settingsReads++;
            yield return new("NUMBER", "42");
        }
    }

    [Fact]
    public async Task FrozenRoutesProgressIndependentlyAndDrainBeforeTheirSharedProviderIsReleased()
    {
        var host = new CheckedApplicationHost<IReader>();
        var provider = new object();
        var openEntered = Barrier();
        var finishOpen = Barrier();
        var handleEntered = Barrier();
        var finishHandle = Barrier();
        var deadline = TimeSpan.FromSeconds(15);
        var releases = 0;
        var reads = new CheckedHostDeclaration<IReader, int, int>("Read", "Reader", provider, false,
            static (reader, _) => new Actor(reader), async (actor, input) =>
            {
                handleEntered.SetResult();
                await finishHandle.Task.WaitAsync(deadline);
                return ((Actor)actor).Reader.Number + input;
            });
        CheckedHostRegistration<IReader>[] routes = [reads, Describe(provider)];

        var starting = host.StartRoutesAsync(provider, _ => routes, Settings, "test", [new("NUMBER", "42")],
            async (_, snapshot, cancellationToken) =>
            {
                openEntered.SetResult();
                await finishOpen.Task.WaitAsync(deadline, cancellationToken);
                return new(new Reader(Assert.IsType<int>(snapshot.ValueAt(0))), () =>
                {
                    Interlocked.Increment(ref releases);
                    return ValueTask.CompletedTask;
                });
            });

        await openEntered.Task.WaitAsync(deadline);
        Assert.False(host.IsReady);
        Assert.Null(host.GetSpecializations("Describe"));
        Assert.Null(await host.TryRunRouteAsync<int, int>("Read", 5));
        routes[1] = Describe(provider) with { Target = "Changed" };
        finishOpen.SetResult();
        Assert.Null(await starting.WaitAsync(deadline));
        Assert.Empty(host.GetSpecializations("Describe")!);
        Assert.Null(host.GetSpecializations("Changed"));
        Assert.Null(await host.TryRunRouteAsync<string, string>("Read", "wrong input"));
        Assert.Null(await host.TryRunRouteAsync<int, string>("Read", 5));

        var pending = host.TryRunRouteAsync<int, int>("Read", 5);
        await handleEntered.Task.WaitAsync(deadline);
        Assert.Equal("number:42", (await host.TryRunRouteAsync<string, string>("Describe", "number").WaitAsync(deadline))!.Result);

        var stopping = host.StopAsync();
        Assert.False(host.IsReady);
        Assert.False(stopping.IsCompleted);
        Assert.Equal(0, releases);
        Assert.Null(await host.TryRunRouteAsync<string, string>("Describe", "number"));
        finishHandle.SetResult();
        Assert.Equal(47, (await pending.WaitAsync(deadline))!.Result);
        Assert.Equal(new HostShutdownResult(false, false), await stopping.WaitAsync(deadline));
        Assert.Equal(1, releases);
    }

    private static CheckedHostDeclaration<IReader, string, string> Describe(object provider) =>
        new("Describe", "Reader", provider, false, static (reader, _) => new Actor(reader),
            static (actor, input) => Task.FromResult($"{input}:{((Actor)actor).Reader.Number}"));

    private static TaskCompletionSource Barrier() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private interface IReader { int Number { get; } }
    private sealed record Reader(int Number) : IReader;
    private sealed record Actor(IReader Reader);
    private sealed class OtherActor;
}

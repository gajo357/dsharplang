using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedSpecializedExecutionTests
{
    [Fact]
    public async Task StartupRejectsInvalidCandidateDelegatesBeforeOpeningTheProvider()
    {
        Func<IRenderer, object?, object> create = (_, _) => new Candidate();
        Func<object, Unit, Task<int>> handle = (_, _) => Task.FromResult(12);
        (Delegate? Factory, Delegate? Handle, bool RequiresDispatcher)[] invalid =
        [
            (create, null, false),
            ((Func<object>)(() => new Candidate()), handle, false),
            (create, handle + handle, false),
            (create, handle, true)
        ];
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        foreach (var (factory, invoke, requiresDispatcher) in invalid)
        {
            var host = new CheckedApplicationHost<IRenderer, Unit, int>();
            var opened = false;
            var failure = await host.StartAsync(new Provider(), provider => new("App.Fallback", "Renderer", provider, false, null, null)
            {
                DefaultActorType = typeof(Fallback),
                Specializations =
                [new("App.Candidate", typeof(Candidate), [])
                {
                    CanHandle = (Func<Unit, bool>)(_ => true), CreateActor = factory, InvokeHandle = invoke,
                    RequiresDispatcher = requiresDispatcher
                }]
            }, settings, "default", [], (provider, _, _) =>
            {
                opened = true;
                return ValueTask.FromResult(new OpenedHostProvider<IRenderer>(provider, () => ValueTask.CompletedTask));
            });
            Assert.Equal(HostStartupFailureKind.Registration, failure?.Kind);
            Assert.False(host.IsReady);
            Assert.False(opened);
            await host.StopAsync();
        }
    }

    private readonly record struct Unit;
    private interface IRenderer;
    private sealed class Provider : IRenderer;
    private sealed class Fallback;
    private sealed class Candidate;
}

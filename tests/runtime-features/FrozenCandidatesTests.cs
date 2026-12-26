using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class FrozenCandidatesTests
{
    [Fact]
    public async Task ValidatesBeforeOpening()
    {
        var first = new CheckedHostSpecialization("First", typeof(First), [typeof(IReader)]);
        var second = new CheckedHostSpecialization("Second", typeof(Second), []);
        var malformed = new CheckedHostSpecialization[][]
        {
            [first, second with { Actor = first.Actor }],
            [first, second with { ActorType = first.ActorType }],
            [first with { Actor = "Default" }],
            [first with { ActorType = typeof(Fallback) }],
            [first with { ResourceTypes = [typeof(IDisposable)] }]
        };
        var supplied = new object();
        var settings = new ConfigurationRegistration(new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]),
            [new("test", null)], [], defaults: "{\"number\":42}"u8.ToArray());

        foreach (var candidates in malformed)
        {
            var host = new CheckedApplicationHost<IReader, int, int>();
            Assert.Equal(new(HostStartupFailureKind.Registration), await host.StartAsync(supplied,
                provider => new("Default", "Reader", provider, false, null, null)
                {
                    DefaultActorType = typeof(Fallback),
                    Specializations = candidates
                }, settings, "test", Capture(), (_, _, _) => throw new Xunit.Sdk.XunitException("Invalid candidate opened a provider.")));
            Assert.False(host.IsReady);
            Assert.Null(host.GetSpecializations("Default"));
            Assert.False(((ICheckedHostAdmission)host).TryRun(() => throw new InvalidOperationException()));
            await host.StopAsync();
        }

        static IEnumerable<KeyValuePair<string, string>> Capture()
        {
            yield return UnexpectedRead();
        }

        static KeyValuePair<string, string> UnexpectedRead() => throw new Xunit.Sdk.XunitException("Invalid candidate read settings.");
    }

    [Fact]
    public async Task CopiesBindingsBeforeOpening()
    {
        var host = new CheckedApplicationHost<IReader, int, int>();
        var supplied = new object();
        Type[] resources = [typeof(IReader)];
        CheckedHostSpecialization[] input = [new("First", typeof(First), resources), new("Second", typeof(Second), [])];
        var settings = new ConfigurationRegistration(new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]),
            [new("test", null)], [], defaults: "{\"number\":42}"u8.ToArray());
        var released = 0;
        var failure = await host.StartAsync(supplied, provider => new("Default", "Reader", provider, false,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException())
        {
            DefaultActorType = typeof(Fallback), Specializations = input
        }, settings, "test", [], (_, _, _) =>
        {
            Array.Reverse(input);
            resources[0] = typeof(IDisposable);
            return ValueTask.FromResult(new OpenedHostProvider<IReader>(new Reader(), () =>
            {
                released++;
                return ValueTask.CompletedTask;
            }));
        });

        Assert.Null(failure);
        Assert.True(host.IsReady);
        var frozen = host.GetSpecializations("Default");
        Assert.NotNull(frozen);
        Assert.Equal(["First", "Second"], frozen.Select(item => item.Actor));
        Assert.Equal(typeof(IReader), Assert.Single(frozen[0].ResourceTypes));
        Assert.Empty(frozen[1].ResourceTypes);
        Assert.Null(host.GetSpecializations("First"));
        Assert.Null(await host.TryRunAsync("First", 0));
        Assert.Null(await host.TryRunAsync("Default", 0));
        Assert.False(((ICheckedHostAdmission)host).TryRun(() => throw new InvalidOperationException()));
        await host.StopAsync();
        await host.StopAsync();
        Assert.Equal(1, released);
        Assert.Null(host.GetSpecializations("Default"));
    }

    private interface IReader { }
    private sealed class Reader : IReader { }
    private sealed class Fallback { }
    private sealed class First { }
    private sealed class Second { }
}

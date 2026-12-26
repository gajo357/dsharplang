using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedSpecializationTests
{
    private static readonly ConfigurationRegistration Settings = new(
        new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]),
        [new("test", null)], [], defaults: "{\"number\":42}"u8.ToArray());

    [Fact]
    public async Task RunsOnlyTheVisitedFrozenPredicatesAndRefusesAnyFault()
    {
        var calls = new List<string>();
        var first = Candidate<First>("First", message =>
        {
            calls.Add("First");
            if (message == -1) throw new InvalidOperationException("private error details");
            return message == 1;
        });
        var second = Candidate<Second>("Second", message =>
        {
            calls.Add("Second");
            return message != 0;
        });
        CheckedHostSpecialization[] input = [first, second];
        var host = new CheckedApplicationHost<IReader, int, string>();
        Assert.Equal(new(CheckedSelectionStatus.Unavailable, "Fallback"), host.Select("Fallback", 1));

        Assert.Null(await Start(host, input, () => Array.Reverse(input)));
        Assert.Empty(calls);
        Assert.Equal(new(CheckedSelectionStatus.Unavailable, "Second"), host.Select("Second", 1));
        Assert.Empty(calls);

        Assert.Equal(new(CheckedSelectionStatus.Selected, "Fallback", "First", typeof(First), typeof(int), typeof(string)),
            host.Select("Fallback", 1));
        Assert.Equal(["First"], calls);
        calls.Clear();

        Assert.Equal(new(CheckedSelectionStatus.Selected, "Fallback", "Second", typeof(Second), typeof(int), typeof(string)),
            host.Select("Fallback", 2));
        Assert.Equal(["First", "Second"], calls);
        calls.Clear();

        Assert.Equal(new(CheckedSelectionStatus.Selected, "Fallback", "Fallback", typeof(Fallback), typeof(int), typeof(string)),
            host.Select("Fallback", 0));
        Assert.Equal(["First", "Second"], calls);
        calls.Clear();

        Assert.Equal(new(CheckedSelectionStatus.PredicateFault, "Fallback"), host.Select("Fallback", -1));
        Assert.Equal(["First"], calls);
        calls.Clear();

        await host.StopAsync();
        Assert.Equal(new(CheckedSelectionStatus.Unavailable, "Fallback"), host.Select("Fallback", 1));
        Assert.Empty(calls);
    }

    [Fact]
    public async Task RejectsIncompleteOrMismatchedPredicateBindingsBeforeOpening()
    {
        var checkedFirst = Candidate<First>("First", _ => true);
        var checkedSecond = Candidate<Second>("Second", _ => true);
        Func<int, bool> multicast = _ => false;
        multicast += _ => true;
        CheckedHostSpecialization[][] invalid =
        [
            [checkedFirst, checkedSecond with { CanHandle = null }],
            [checkedFirst with { CanHandle = (Func<string, bool>)(_ => true) }],
            [checkedFirst with { CanHandle = (Func<int, int>)(_ => 1) }],
            [checkedFirst with { CanHandle = multicast }]
        ];
        foreach (var candidates in invalid)
        {
            var host = new CheckedApplicationHost<IReader, int, string>();
            var opens = 0;
            Assert.Equal(new(HostStartupFailureKind.Registration), await Start(host, candidates, () => opens++));
            Assert.Equal(0, opens);
            Assert.Equal(new(CheckedSelectionStatus.Unavailable, "Fallback"), host.Select("Fallback", 1));
            await host.StopAsync();
        }
    }

    private static CheckedHostSpecialization Candidate<T>(string actor, Func<int, bool> predicate) =>
        new(actor, typeof(T), []) { CanHandle = predicate };

    private static Task<HostStartupFailure?> Start(CheckedApplicationHost<IReader, int, string> host,
        IReadOnlyList<CheckedHostSpecialization> candidates, Action onOpen) => host.StartAsync(new object(),
        provider => new("Fallback", "Reader", provider, false, null, null)
        {
            DefaultActorType = typeof(Fallback),
            Specializations = candidates
        }, Settings, "test", [], (_, _, _) =>
        {
            onOpen();
            return ValueTask.FromResult(new OpenedHostProvider<IReader>(new Reader(), () => ValueTask.CompletedTask));
        });

    private interface IReader { }
    private sealed class Reader : IReader { }
    private sealed class Fallback { }
    private sealed class First { }
    private sealed class Second { }
}

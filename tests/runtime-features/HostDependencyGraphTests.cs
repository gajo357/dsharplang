using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class HostDependencyGraphTests
{
    [Fact]
    public void ValidatesAndSnapshotsTopology()
    {
        static bool Build(IReadOnlyList<IReadOnlyList<int>> input,
            out HostDependencyGraph? graph, out HostDependencyGraphError? error) =>
            HostDependencyGraph.TryCreate(input, out graph, out error);

        Assert.True(Build([], out var empty, out var emptyError));
        Assert.Equal(0, empty!.Count);
        Assert.Null(emptyError);

        var leaf = new List<int>();
        var left = new List<int> { 0 };
        var right = new List<int> { 0 };
        var root = new List<int> { 1, 2 };
        var candidate = new List<IReadOnlyList<int>> { leaf, left, right, root };
        Assert.True(Build(candidate, out var diamond, out var diamondError));
        Assert.Null(diamondError);
        root.Clear();
        candidate.Clear();
        Assert.Equal(4, diamond!.Count);
        Assert.Equal(new[] { 1, 2 }, diamond.Dependencies(3).ToArray());

        Assert.False(Build([[], [2]], out var missing, out var missingError));
        Assert.Null(missing);
        Assert.Equal(HostDependencyGraphErrorKind.MissingDependency, missingError!.Kind);
        Assert.Equal(1, missingError.Node);
        Assert.Equal(2, missingError.Dependency);
        Assert.Empty(missingError.CycleNodes);
        Assert.False(Build([[-1]], out _, out var negative));
        Assert.Equal(HostDependencyGraphErrorKind.MissingDependency, negative!.Kind);

        Assert.False(Build([[0]], out var self, out var selfError));
        Assert.Null(self);
        Assert.Equal(HostDependencyGraphErrorKind.Cycle, selfError!.Kind);
        Assert.Equal(new[] { 0, 0 }, selfError.CycleNodes);
        Assert.False(Build([[1], [2], [1], []], out var cyclic, out var cycleError));
        Assert.Null(cyclic);
        Assert.Equal(HostDependencyGraphErrorKind.Cycle, cycleError!.Kind);
        Assert.Equal(new[] { 1, 2, 1 }, cycleError.CycleNodes);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)cycleError.CycleNodes)[0] = 3);

        const int count = 20_000;
        var deep = new IReadOnlyList<int>[count];
        deep[0] = [];
        for (var i = 1; i < count; i++) deep[i] = [i - 1];
        Assert.True(Build(deep, out var longGraph, out var longError));
        Assert.Null(longError);
        Assert.Equal(count, longGraph!.Count);
        Assert.Equal(count - 2, longGraph.Dependencies(count - 1)[0]);
        // Traverse from zero into the whole chain, not merely already-visited nodes.
        for (var i = 0; i < count - 1; i++) deep[i] = [i + 1];
        deep[count - 1] = [];
        Assert.True(Build(deep, out _, out var reverseError));
        Assert.Null(reverseError);
        deep[count - 1] = [0];
        Assert.False(Build(deep, out _, out var longCycle));
        Assert.Equal(HostDependencyGraphErrorKind.Cycle, longCycle!.Kind);
        Assert.Equal(count + 1, longCycle.CycleNodes.Count);
        Assert.Equal(0, longCycle.CycleNodes[0]);
        Assert.Equal(0, longCycle.CycleNodes[^1]);
    }
}

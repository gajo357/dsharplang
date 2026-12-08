namespace DSharp.Runtime;

// Local node indices describe one candidate graph; they are not identities or
// registration metadata. This validates topology only and starts no work.
internal sealed class HostDependencyGraph
{
    private readonly int[][] dependencies;

    private HostDependencyGraph(int[][] dependencies) => this.dependencies = dependencies;

    internal int Count => dependencies.Length;

    internal ReadOnlySpan<int> Dependencies(int node) => dependencies[node];

    internal static bool TryCreate(
        IReadOnlyList<IReadOnlyList<int>> input,
        out HostDependencyGraph? graph,
        out HostDependencyGraphError? error)
    {
        ArgumentNullException.ThrowIfNull(input);
        graph = null;
        error = null;

        // Copy the complete candidate before validation. A successful graph is
        // independent of later changes to the caller's lists.
        var edges = new int[input.Count][];
        for (var node = 0; node < edges.Length; node++)
        {
            var source = input[node] ?? throw new ArgumentException("A node must have a dependency list.", nameof(input));
            edges[node] = source.ToArray();
        }

        for (var node = 0; node < edges.Length; node++)
            foreach (var dependency in edges[node])
                if ((uint)dependency >= (uint)edges.Length)
                {
                    error = HostDependencyGraphError.Missing(node, dependency);
                    return false;
                }

        // Iterative depth-first traversal avoids exhausting the call stack on a
        // deep graph. A gray edge identifies the exact active cycle witness.
        var state = new byte[edges.Length];
        var position = new int[edges.Length];
        var path = new List<int>();
        var next = new List<int>();
        for (var root = 0; root < edges.Length; root++)
        {
            if (state[root] != 0) continue;
            state[root] = 1;
            position[root] = 0;
            path.Add(root);
            next.Add(0);
            while (path.Count != 0)
            {
                var top = path.Count - 1;
                var node = path[top];
                if (next[top] == edges[node].Length)
                {
                    state[node] = 2;
                    path.RemoveAt(top);
                    next.RemoveAt(top);
                    continue;
                }

                var dependency = edges[node][next[top]];
                next[top]++;
                if (state[dependency] == 1)
                {
                    var cycle = path.GetRange(position[dependency], path.Count - position[dependency]);
                    cycle.Add(dependency);
                    error = HostDependencyGraphError.Cycle(cycle.ToArray());
                    return false;
                }
                if (state[dependency] == 2) continue;
                state[dependency] = 1;
                position[dependency] = path.Count;
                path.Add(dependency);
                next.Add(0);
            }
        }

        graph = new HostDependencyGraph(edges);
        return true;
    }
}

internal enum HostDependencyGraphErrorKind { MissingDependency, Cycle }

internal sealed class HostDependencyGraphError
{
    private HostDependencyGraphError(HostDependencyGraphErrorKind kind, int node, int dependency, int[] cycle)
    {
        Kind = kind;
        Node = node;
        Dependency = dependency;
        CycleNodes = Array.AsReadOnly(cycle);
    }

    internal HostDependencyGraphErrorKind Kind { get; }
    internal int Node { get; }
    internal int Dependency { get; }
    internal IReadOnlyList<int> CycleNodes { get; }

    internal static HostDependencyGraphError Missing(int node, int dependency) =>
        new(HostDependencyGraphErrorKind.MissingDependency, node, dependency, []);

    internal static HostDependencyGraphError Cycle(int[] nodes) =>
        new(HostDependencyGraphErrorKind.Cycle, -1, -1, nodes);
}

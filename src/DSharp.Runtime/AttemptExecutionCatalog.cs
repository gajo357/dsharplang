using System.Runtime.CompilerServices;

namespace DSharp.Runtime;

// An immutable, caller-supplied association for the internal attempt seam.
// It is not application registration and cannot validate a recipe's identity,
// establish factory freshness, or prove current claim ownership.
internal sealed class AttemptExecutionRecipe<TResult>
{
    private readonly Func<ClaimedAttempt, Action<object>, CancellationToken, Task<AttemptObservation<TResult>>> execute;

    private AttemptExecutionRecipe(string implementation,
        Func<ClaimedAttempt, Action<object>, CancellationToken, Task<AttemptObservation<TResult>>> execute)
    {
        Implementation = implementation;
        this.execute = execute;
    }

    internal string Implementation { get; }

    internal static AttemptExecutionRecipe<TResult> Create<TActor, TMessage>(
        string implementation,
        Func<TargetedRecord, TMessage> decode,
        Func<AttemptInvocationContext, AttemptResourceScope, CancellationToken, ValueTask> configure,
        Func<AttemptInvocationContext, AttemptResourceScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle)
        where TActor : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(implementation);
        ArgumentNullException.ThrowIfNull(decode);
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);
        return new AttemptExecutionRecipe<TResult>(implementation,
            (claim, reserve, token) => claim.ObserveOwnedWithContext(implementation, decode, configure,
                (context, scope) =>
                {
                    var actor = createActor(context, scope);
                    if (actor is not null) reserve(actor);
                    return actor!;
                }, handle, token));
    }

    internal Task<AttemptObservation<TResult>> Execute(ClaimedAttempt claim, Action<object> reserve, CancellationToken token) => execute(claim, reserve, token);
}

// Shared by all catalog result types in this loaded runtime. Keys do not keep
// actor objects alive; this does not track executions outside these catalogs.
internal static class AttemptCatalogActors
{
    private static readonly ConditionalWeakTable<object, object> StartedActors = new();
    private static readonly object Marker = new();

    internal static void Reserve(object actor)
    {
        if (!StartedActors.TryAdd(actor, Marker))
            throw new InvalidOperationException("The actor instance has already been used by an execution catalog.");
    }
}

internal sealed class AttemptExecutionCatalog<TResult>
{
    private readonly Dictionary<string, AttemptExecutionRecipe<TResult>> recipes = new(StringComparer.Ordinal);

    internal AttemptExecutionCatalog(IEnumerable<AttemptExecutionRecipe<TResult>> recipes)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        foreach (var recipe in recipes)
        {
            ArgumentNullException.ThrowIfNull(recipe);
            if (!this.recipes.TryAdd(recipe.Implementation, recipe))
                throw new ArgumentException("An implementation can have only one execution recipe.", nameof(recipes));
        }
    }

    internal Task<AttemptObservation<TResult>> Observe(ClaimedAttempt claim, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claim);
        if (!recipes.TryGetValue(claim.SelectedImplementation, out var recipe))
            throw new InvalidOperationException("The recorded implementation has no execution recipe.");
        return recipe.Execute(claim, AttemptCatalogActors.Reserve, cancellationToken);
    }
}

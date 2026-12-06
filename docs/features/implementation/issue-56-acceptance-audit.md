# Selected actor attempt: acceptance evidence

> **Later scoped seam:** The [selected-recipe plan](issue-56-plan.md) adds an
> opt-in caller-supplied catalog that looks up the claim's recorded identity
> without fallback. It does not validate the supplied identity-to-factory mapping,
> guarantee factory freshness, freeze callback captures, implement #58
> registration, or fence a live claim.
> The observations below describe the earlier audit base.

This audit maps [#56](https://github.com/gajo357/dsharplang/issues/56) to the
internal seams and tests on base `6f2cb09acdfb942b6c1202c7671b3ef1d0db6fc8`.
[#9](https://github.com/gajo357/dsharplang/issues/9) and
[#51](https://github.com/gajo357/dsharplang/issues/51), its listed
prerequisites, are closed. This is an evidence audit; it does not close #56 or
add an application host. The older entries in the [plan](issue-56-plan.md)
are chronological slices, so a limitation stated for an earlier slice should
not be mistaken for a description of every later one.

## What the current seam does

[`ClaimedAttempt`](../../../src/DSharp.Runtime/ClaimedAttempt.cs) accepts a
complete successful volatile claim snapshot, checks the caller-supplied
implementation string against the recorded selection, and permits that wrapper
to start once. It invokes caller-supplied decoding and execution callbacks.
It does **not** prove that the supplied actor factory corresponds to that
string, revalidate the live lease, or prevent another wrapper around a copied
snapshot. The wrapper alone is not a production selection or fencing mechanism.

[`ScopedAttemptExecutor`](../../../src/DSharp.Runtime/ScopedAttemptExecutor.cs)
awaits a supplied scope factory, actor factory and Handle callback, then awaits
scope cleanup. The caller is responsible for fresh actor creation.
[`AttemptResourceScope`](../../../src/DSharp.Runtime/AttemptResourceScope.cs)
tracks resources acquired by caller-provided functions and releases them in
reverse order, including after partial setup failure. It does not look up
providers or automatically bind declared resources. The observed path keeps
setup, Handle and cleanup exceptions separately; the original throwing path
retains its existing cleanup precedence.

## Criterion-to-test map

| #56 criterion | Current evidence | Boundary still requiring care |
| --- | --- | --- |
| Fresh actor, scoped resources, one Handle, cleanup | [`ClaimedActorLocalIsolationTests`](../../../tests/features/ClaimedActorLocalIsolationTests.cs) creates two real generated actor and resource instances from separate volatile claims, starts one Handle each, observes distinct instances and messages, and awaits each release exactly once. Its partial-setup case releases the acquired resource without constructing an actor. [`AttemptResourceScopeTests`](../../../tests/runtime-features/AttemptResourceScopeTests.cs) exercises owned acquisition and cleanup. | The generated-host factories, adapters and bindings are test code; the internal seam does not itself enforce factory freshness or bind providers. Registry-based production binding belongs to [#58](https://github.com/gajo357/dsharplang/issues/58). |
| Declared results and distinct execution faults; consume the recorded selection | [`GeneratedAttemptOutcomeTests`](../../../tests/features/GeneratedAttemptOutcomeTests.cs) runs generated Unit and business `Result.Error` results plus distinct Handle/cleanup exception objects through claims. [`ClaimedAttemptTests`](../../../tests/runtime-features/ClaimedAttemptTests.cs) checks exact supplied selection, mismatches, single-use and competing starts. | String equality and a supplied factory do not establish that production routing can never pass a different implementation. Durable terminal outcomes and stale-attempt rejection belong to [#64](https://github.com/gajo357/dsharplang/issues/64) and its store prerequisites. |
| Concurrent generated actors, distinct inputs, suspension and cleanup | `ClaimedActorLocalIsolationTests` starts both calls before completing their separate gates, resumes the second first, checks distinct input-derived locals after suspension, and observes both awaited cleanups and call counts. [`ClaimedContextDispatcherTests`](../../../tests/features/ClaimedContextDispatcherTests.cs) uses distinct test dispatchers and contexts. | The controlled test demonstrates that both start calls return pending and one can progress while the other is suspended; it is not a scheduler benchmark or proof about every production worker thread. Dispatchers and provider bindings in the host are substitutes. |

The internal path is meaningful execution evidence, but the test-host assembly
and caller-supplied factories are not an integrated production host. Resolve how
the #56 acceptance wording applies to the remaining binding/freshness boundary
before a closing PR; do not relabel #58 registration or #64 durability as
already implemented. See the [plan](issue-56-plan.md) for this audit's current
verification and isolation limits.

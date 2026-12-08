# Selected actor attempt: acceptance evidence

This audit maps [#56](https://github.com/gajo357/dsharplang/issues/56) to the
internal seams and tests on base `4ea0853772df1667c2e809e2b5901482f6590479`.
Its listed prerequisites [#9](https://github.com/gajo357/dsharplang/issues/9)
and [#51](https://github.com/gajo357/dsharplang/issues/51) are closed. This
is an evidence review, not an application host or issue closure. The
[implementation plan](issue-56-plan.md) records earlier slices chronologically;
limitations stated there describe their respective bases.

## Current internal path

[`ClaimedAttempt`](../../../src/DSharp.Runtime/ClaimedAttempt.cs) accepts a
complete successful volatile claim snapshot, checks the requested implementation
against its recorded selection and permits one start per wrapper. The supplied
callbacks decode and execute the message. A copied snapshot can be wrapped
again: the wrapper does not revalidate a live lease or establish production
selection and fencing.

[`AttemptExecutionCatalog`](../../../src/DSharp.Runtime/AttemptExecutionCatalog.cs)
looks up the recorded implementation in a caller-supplied identity-to-recipe
map without fallback. It does not validate that mapping, freeze mutable callback
captures or implement the production registry. The common
[`ScopedAttemptExecutor`](../../../src/DSharp.Runtime/ScopedAttemptExecutor.cs)
awaits scope acquisition, actor creation, Handle and cleanup. Its shared weak
reference-identity guards reject previously reserved scopes and actors across
its direct and catalog paths within this loaded runtime. A duplicate scope is
rejected without disposing the original owner's scope; a duplicate actor does
not run Handle, while its acquired scope is cleaned up. These guards do not
prove a first returned object is fresh, prevent use outside these paths, or
coordinate separately loaded runtime assemblies.

[`AttemptResourceScope`](../../../src/DSharp.Runtime/AttemptResourceScope.cs)
tracks explicitly acquired resources and awaits release in reverse order,
including after partial setup failure. Its shared weak identity reservation
rejects overlapping ownership of the same object until the owning release
callback terminates. That reservation is removed even when release fails: it is
not a post-failure quarantine or proof that reuse is safe. It cannot detect
separate wrappers around the same underlying resource, prevent external use or
disposal, or look up and bind declared providers. The observed execution path
retains setup, Handle and cleanup exceptions separately; the throwing path
retains its cleanup exception precedence.

## Criterion-to-evidence map

| #56 criterion | Current evidence | Remaining boundary |
| --- | --- | --- |
| Selected implementation and one Handle | [`ClaimedAttemptTests`](../../../tests/runtime-features/ClaimedAttemptTests.cs) covers exact selection, mismatches, single use and competing starts. [`AttemptExecutionCatalogTests`](../../../tests/runtime-features/AttemptExecutionCatalogTests.cs) covers supplied recipe lookup, including an unknown identity. | Caller-supplied mappings and copied snapshots do not provide registry validation or live-lease fencing. Production registration belongs to [#58](https://github.com/gajo357/dsharplang/issues/58); stale-attempt rejection and durable outcomes remain with [#64](https://github.com/gajo357/dsharplang/issues/64) and its prerequisites. |
| Fresh actor, resources and awaited cleanup | [`ClaimedActorLocalIsolationTests`](../../../tests/features/ClaimedActorLocalIsolationTests.cs) uses two generated actors and separate volatile claims, observes distinct messages and instances, and awaits each owned release; partial setup also releases an acquired resource. [`AttemptExecutorIsolationTests`](../../../tests/runtime-features/AttemptExecutorIsolationTests.cs), [`AttemptScopeReuseTests`](../../../tests/runtime-features/AttemptScopeReuseTests.cs) and [`OwnedResourceIdentityTests`](../../../tests/runtime-features/OwnedResourceIdentityTests.cs) exercise the distinct reference-identity guards, races and cleanup. Generated-host controls include [`AttemptScopeReuseActorTests`](../../../tests/features/AttemptScopeReuseActorTests.cs) and [`OwnedResourceIdentityActorTests`](../../../tests/features/OwnedResourceIdentityActorTests.cs). | These guards prevent observed reuse within their stated paths, not first-use freshness, aliasing, external use, safe reuse after a failed release, provider binding or a production host. The generated-host factories and bindings are test substitutes. |
| Declared results versus execution faults | [`GeneratedAttemptOutcomeTests`](../../../tests/features/GeneratedAttemptOutcomeTests.cs) runs generated Unit and business `Result.Error` values, plus distinct Handle and cleanup exception objects, through claims. [`AttemptObservationTests`](../../../tests/runtime-features/AttemptObservationTests.cs) covers the separate observation phases. | An internal observation is not a persisted terminal outcome or evidence that a stale worker cannot commit. |
| Concurrent generated actors, distinct inputs and suspension | `ClaimedActorLocalIsolationTests` starts both calls before releasing their separate gates, resumes one while the other is suspended, checks input-derived locals and observes both cleanups. [`ClaimedContextDispatcherTests`](../../../tests/features/ClaimedContextDispatcherTests.cs) exercises distinct test dispatchers and contexts. | These controlled tests show independent progress at the tested gates, not a scheduler benchmark or proof for every production worker. Dispatcher and provider bindings are substitutes. |

The internal path supplies useful execution evidence, while registration,
provider binding, live fencing and first-use freshness remain distinct from
it. Assess those actual boundaries against #56 before closure; do not infer
that #58 or #64 is implemented. The [reconciliation plan](issue-56-acceptance-reconciliation-plan.md)
records the scope of this update.

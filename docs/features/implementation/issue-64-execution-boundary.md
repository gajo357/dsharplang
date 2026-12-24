# Pinned durable execution boundary for #64

This document records the original integration plan. See the [first generated
SQLite execution slice](issue-64-plan.md#first-generated-sqlite-execution-slice)
for current implementation scope and evidence. [#64](https://github.com/gajo357/dsharplang/issues/64)
joins committed work, selected actor execution and owned outcome persistence.
The [plan](issue-64-plan.md) records scope, dependencies and evidence.

## Existing evidence and missing integration

The SQLite [`ActorSqlitePinnedWorkReader`](../../../src/DSharp.Runtime.Sqlite/ActorSqlitePinnedWorkReader.cs)
reads a snapshot of stored identities and encoded input. It neither claims work
nor decides whether the pinned implementation is compatible. The internal
[`ClaimedAttempt`](../../../src/DSharp.Runtime/ClaimedAttempt.cs) wraps a
successful volatile claim snapshot; it does not prove a live lease, and copies
of a snapshot can be wrapped again. The caller-supplied
[`AttemptExecutionCatalog`](../../../src/DSharp.Runtime/AttemptExecutionCatalog.cs)
uses the stored identity without fallback, but does not validate recipe identity,
freeze captured callback state or implement production registration.

The [#56 acceptance audit](issue-56-acceptance-audit.md) records generated-host
and scoped execution tests, their cleanup and identity-guard boundaries, and
the missing first-use freshness, provider binding and fencing guarantees. Its
observation is not a committed outcome. Owner-closed #53 and #63 supplied
planning rather than checked policy metadata or durable completion; #61/#62
also supplied plans, not durable acceptance or claims. An end-to-end assertion
requires those actual capabilities and supported codec/registry contracts.

## Required join and failure boundaries

After an approved durable claim, use the recorded selected identity rather
than re-running routing or selecting a different candidate. Resolve it against
the actual frozen host registration, verify the Handle and stored input/result
contracts under an approved compatibility rule, and decode only through the
supported codec. A changed registration order cannot change the pinned actor.
Missing or incompatible code needs an explicit blocked or failed operational
state, according to its owning contract; a compatible update may run. An
untrusted or malformed payload must not be treated as a different route.
This planning note selects no registry, versioning, schema or status protocol.

Open one invocation scope for the owned attempt, execute its selected Handle
and await cleanup for each acquired resource on every exit. Resource binding,
first-use freshness and provider safety must be proven by their actual
owners, not by a test factory. Preserve normal values, `Unit` and declared
business `Result` errors as results; record runtime faults separately under the
approved normalization and redaction contract. Never fall back to another
implementation after timeout, missing code, a fault or a business rejection.

Persist the observed result only through the actual ownership-fenced completion
boundary. A copied claim or a successful prior check does not prove the lease
still holds when execution finishes. Stale work must not overwrite a newer
attempt; rejecting its commit does not undo external effects or stop the old
handler. Retry scheduling is #65, public waiting is #57 and admission has
already acknowledged targeted Dispatch only after its own durable boundary.
The executor is not an application-call entry point and execution is at least
once, not exactly once.

## Integrated evidence handoff

- Submit through the eventual approved durable admission path, restart with a
  reordered registry, claim and execute. Assert the committed selected identity,
  input and result schemas, one Handle for that attempt and its fenced outcome.
- Test missing and incompatible selected code, then a compatible replacement
  under the same stored contract. Observe the approved operational state and
  ensure no other candidate executes. Do not infer compatibility merely from
  a matching name or a test-side mapping.
- Supply malformed input and an independently failing handler alongside
  healthy work. Verify no alternate route, healthy progress, outcome categories
  and bounded cleanup, including partial scope acquisition and cleanup failure.
- Hold an old Handle across expiry and takeover, allow the new owner to finish,
  and release the old one. Check real persisted outcomes and cleanup while
  asserting only the current attempt can finalize. Do not claim the stale
  attempt's external effects are rolled back.
- Exercise value, `Unit`, business error and execution fault through approved
  codec and completion contracts. A Dispatch receipt is not a Handle result;
  any Invoke result observation is tested through #57 when available.

Use real SQLite transactions and restart plus deterministic barriers for
integration; test-owned rows and callbacks can exercise local seams but cannot
substitute for admission, live ownership, registered binding or durable
completion. This slice completes neither #64 nor its actual prerequisites.

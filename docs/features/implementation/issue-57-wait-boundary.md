# Typed Invoke waiting boundary for #57

**Status: implementation planning only.** [#57](https://github.com/gajo357/dsharplang/issues/57)
owns a single caller-facing await of an invoked actor's declared result. The
[plan](issue-57-plan.md) records dependencies and future evidence.

## Existing seams and missing integration

The internal [`ActorDispatcher`](../../../src/DSharp.Runtime/ActorDispatcher.cs)
expresses a typed `Invoke` task and targeted `Dispatch` receipt shape. The
provisional [`AcceptOwnedInvoke`](../../../src/DSharp.Runtime/VolatileOwnedInvoke.cs)
checks a volatile parent attempt and records a child under an in-process lock.
Neither seam establishes production registration, durable admission, a live
scheduler, persisted terminal outcomes or a wait over those outcomes.

The owner-closed [#61 admission](issue-61-admission-boundary.md),
[#64 execution](issue-64-execution-boundary.md), [#66 ordering](issue-66-ordering-boundary.md)
and [#67 cancellation](issue-67-admission-boundary.md) documents are plans,
not those implementations. The bounded #241 dispatcher work and #13 contract
also do not supply the missing host, codec, retry, permit or provider integration.
A test-side task or copied claim snapshot cannot prove a durable public wait.

## Result, wait and identity

Invoke submits to the same registered public target, routing, pinned selection,
queue and policies as targeted Dispatch, then awaits the terminal outcome once.
A value, `Unit` and a declared business `Result.Error` are normal typed answers;
an execution fault follows the approved runtime fault channel, not a fabricated
business value. Dispatch's receipt acknowledges its separate admission boundary
and does not await the Handle result. This plan chooses no public status,
serialization or fault representation and does not reintroduce direct actor
calls, a second handle await or the legacy call-error wrapper.

The wait must suspend asynchronously rather than occupy a worker thread. While
waiting, an ancestor retains exclusive target/key ownership promised by its
route. Before a descendant needing that same exclusive permit can hang, the
actual #66 ancestry/permit check must reject re-entry under the approved fault
contract. Other cycles require bounded waits, not a claim of complete deadlock
detection. Independent keys and routes must continue to make progress.

A caller wait timeout, an explicit authorized cancellation and a terminal
execution outcome are separate observations. Timeout alone must not cancel or
prove the actor stopped; the caller can inspect by stable invocation identity
through the actual authorized/retained status boundary. Cancellation is
cooperative, and late or stale completion remains governed by ownership
fencing. A lost acknowledgement or unavailable/expired history is not proof
that no work or effect occurred. No precedence, retention, authorization or
clock policy is selected here. External effects remain with their owners.

## Integrated evidence handoff

- Submit generated actors through the actual registered dispatcher and real
  store. Hold Handle at a barrier, verify targeted Dispatch acknowledges only
  committed responsibility while Invoke remains asynchronously pending, then
  exercise a value, `Unit`, business error and normalized terminal fault.
- Suspend a caller with an exclusive target/key permit, exercise a descendant
  using a different selected implementation of that same target/key, and assert
  the approved explicit re-entry result. Show an independent key and route
  progress without weakening the ancestor's ordering guarantee.
- With controlled time, race completion, timeout and explicit cancellation.
  Verify that timeout alone sends no cancellation, that a late result remains
  attributable by the stable identity, and that stale attempts cannot overwrite
  the actual winner. Observe cleanup and preserve already completed effects.
- Exercise a retrying child while its ancestor waits, and terminal exhaustion
  through the real fault contract. Do not infer restored continuations after
  restart; #243 owns end-to-end origin-chain assertions.
- Restart at supported store boundaries and distinguish an actual retained
  outcome from unavailable or expired status under the approved authorization
  and retention contracts. Test doubles alone are not end-to-end evidence.

Use real SQLite transactions, generated actors and deterministic barriers for
durable integration. This planning slice completes neither #57 nor its actual
prerequisites.

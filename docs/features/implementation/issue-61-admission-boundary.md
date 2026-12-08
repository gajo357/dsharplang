# Targeted durable admission: planning boundary for #61

**Status: reviewable implementation planning, not a durable acceptance
implementation or new public protocol.** [#61](https://github.com/gajo357/dsharplang/issues/61)
owns the shared targeted Dispatch/Invoke admission path described by the
[actor handoff](../DSharp_Actor_Runtime_Instructions.md#acceptance-and-outcomes).
The [plan](issue-61-plan.md) records the base, dependencies and verification.

## Present evidence and missing integration

[`VolatileTargetedStore`](../../../src/DSharp.Runtime/VolatileTargetedStore.cs)
is a single-process reference model. Its request-aware probe can distinguish an
existing matching request, a conflict and an absent submission before caller
selection; its `Accept` records a caller-supplied implementation. It clones
and compares bytes, not canonical semantic values. It provides no durable
receipt, production selection, authorization, retention expiry or host
orchestration. Discarding the object loses its records.

The merged SQLite schema, migration and pinned-work reader demonstrate stored
shapes and snapshots. As [#60's plan](issue-60-plan.md) records, test-owned
writers and reads do not implement SQLite admission or prove power-loss
recovery. Owner-closed #52, #58, #78 and #242 do not by themselves supply the
checked recipe bridge, frozen production registry, complete codec or actual
specialization selector. #61 cannot claim an end-to-end path until those actual
interfaces and supported contracts exist.

## Submission boundary

A future host must validate the request and public target against its own
frozen registration and supported codec before scheduling work. A new request
selects exactly one implementation; a predicate failure rejects routing rather
than selecting another. The receipt for targeted Dispatch acknowledges durable
responsibility after the atomic acceptance commit, not execution or a business
result. Invoke uses the same admission path and its completion wait belongs to
#57. No Handle should start merely because metadata was inspected or a
pre-commit candidate was considered.

An accepted record needs a stable submission and invocation identity, requested
target and selected implementation, payload and contract/schema metadata,
routing options and eligibility. An awaited Invoke also records its parent
invocation and owning attempt at that boundary; targeted Dispatch is an
independent root. These fields are an acceptance obligation, not a selected
wire schema or an invitation to store arbitrary sensitive payloads in logs.
The owner and retention policy for stored data, exact codec/canonical equality,
identity namespace and public error/receipt representation remain separate
decisions.

## Retry, conflicts and uncertain outcomes

An acknowledgement can be lost after commit. A retry with the same authorized
stable identity and equivalent acceptance-affecting input must recover the
committed outcome and pinned selection rather than silently create another
logical invocation or re-route it using a later registry. A conflicting reuse
must not overwrite the existing record. The comparison must include the actual
operation, requested contract and other acceptance-affecting context under an
explicitly approved representation; raw byte equality is evidence only for the
volatile model's supplied byte representation.

A lookup before selection is useful for recovering an already committed retry,
but a prior absence is not an atomic reservation: competing submitters can
both observe absence. The store's acceptance transaction and uniqueness rules
must resolve that race; the losing path must compare against and return or
reject the committed result under the same rules, never overwrite its pinned
selection. Registration may change while a request is in flight, so a real
integration must define the host snapshot/acceptance interaction and prove it
without treating a test-side callback as a frozen registry.

If commit acknowledgement is uncertain, do not report rollback or success
without evidence. Reconcile by the stable identity under an explicitly bounded
retention contract; expiry, unavailable status or inconsistent evidence cannot
magically prove that no prior effect occurred. Authorization and host scoping
must be enforced for submission and reconciliation, rather than exposing a
different tenant's record through a probe. This note does not select the
authorization mechanism, retention duration or an exactly-once execution
guarantee.

## Test handoff

| Scenario | Future evidence required |
| --- | --- |
| Invalid target, input or predicate | Reject before durable acceptance or Handle execution; a predicate fault is a routing failure, not implicit false. |
| Successful targeted Dispatch | With Handle held behind a barrier, a receipt follows the committed acceptance and does not wait for the Handle result. Invoke waits separately through #57. |
| Failure or crash before commit | After reopening the real store, no accepted invocation or successful receipt is invented. |
| Commit before lost acknowledgement | Retry/lookup recovers the original stable identity and pinned implementation after reopening and a registry change. |
| Competing same identity | Matching attempts establish one logical record and preserve its selection; conflicting input or operation is rejected without overwriting the winner. |
| Parent relationship | Invoke records the correct parent attempt at acceptance under the owning fence; targeted Dispatch remains an independent root. |
| Unsupported or expired reconciliation | No unproved success, rollback or safe replay is reported; permission checks and redaction follow their actual owning contracts. |

Use real SQLite transactions, crash/reopen boundaries and deterministic
barriers for the durable claims. Controlled volatile tests can exercise local
logic but cannot substitute for registry/codec integration, real transaction
failure, restart or power-loss evidence. #62/#63 own later claim and completion
fencing, #64 execution, and #69 publication fan-out. This plan does not complete
those issues or #61.

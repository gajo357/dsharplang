# Pinned retry boundary for #65

[#65](https://github.com/gajo357/dsharplang/issues/65) applies the public
target's execution-fault policy to accepted work. The initial sections preserve
the planning baseline. The [December 24 implementation](#december-24-fixed-delay-sqlite-implementation)
records the supported fixed-delay slice.

## Existing evidence and missing integration

[`VolatileTargetedStore`](../../../src/DSharp.Runtime/VolatileTargetedOwnership.cs)
has an in-process `RescheduleAfterFault` that receives a delay and a fault from
its caller, checks the volatile attempt/token/lease, records a new eligibility
and releases its current ownership. Its history distinguishes reported faults
from lease expiry. It does not select a policy, normalize a fault, establish a
real provider clock or persist recovery. The SQLite schema stores lifecycle,
attempt and recovery shapes, not a runtime retry policy or scheduler.

The owner-closed #64 delivered an [execution handoff plan](issue-64-execution-boundary.md),
not durable execution or fenced completion. The [#53 policy proposal](issue-53-policy-proposal.md)
likewise is not checked production metadata. Durable acceptance, claims,
completion, registered selection and codec/provider integration remain actual
gates. A caller-supplied delay or test fixture cannot prove them.

## Classification and accounting

Only eligible execution faults follow the approved policy. A normal declared
`Result.Error`, `Unit` or value is a completed business answer, not a fault,
retry request or permission to choose another actor. Missing or incompatible
pinned code stays in its approved operational state. The target policy must be
validated at its actual metadata/host boundary before use; this note does not
adopt a grammar, classification, attempt limit, default, backoff or jitter
algorithm. The issue's applicable approved contract counts the first attempt
in the maximum; tests should check the boundary rather than assume a number.

Each later attempt retains the accepted logical invocation, requested and
selected actors, route and ordering key. It gets a fresh attempt identity and
stored eligibility; registry changes do not trigger reselection. Policy choice,
recording fault history and scheduling must interact with the actual fenced
outcome boundary so a stale owner cannot overwrite a newer attempt. A lost
commit acknowledgement is not proof a reschedule did or did not commit;
reconcile through the approved store contract before repeating a transition.

The failing child may be retried while its caller remains pending, but an
intermediate fault does not restart awaiting ancestors. Exhaustion retains the
approved normalized fault for #57/#243/#71 propagation and inspection. This
is not a claim that a process restart restores lost continuations. #66 owns
ordering and permits; a released active execution slot is not itself proof
that a target/key ordering guarantee has been released.

An expired or cancelled attempt does not establish that its external effects
were undone or even that its handler stopped. Use an actual effect owner's
stable operation identity or reconciliation where applicable. Do not multiply
actor-level and adapter-level retries or infer exactly-once behavior. Clock,
randomness, shutdown, cancellation and retention semantics remain with their
approved owners; this plan defines no new guarantee.

## Evidence handoff

- With an approved policy and deterministic clock/randomness, check the first
  attempt, allowed retries, bounded delays and exhaustion; restart the real
  store between attempts and verify persisted eligibility and fault history.
- Return a declared business error and verify normal completion, no retry and no
  fallback. Contrast a qualifying execution fault with an unavailable or
  incompatible pinned implementation under its approved operational contract.
- Change registry order between attempts and assert identical requested and
  selected identities, route and key with a new attempt identity; do not run
  the selection predicate again.
- Hold a child and awaiting ancestor across an intermediate fault. Verify the
  child retries without restarting the ancestor; exhaustion reaches actual
  wait/inspection contracts when implemented, without claiming restored
  continuations after restart.
- Race a late stale completion or reschedule against takeover, and inspect the
  committed winner. Hold unrelated work at barriers to demonstrate actual
  active-capacity release while respecting #66's distinct ordering boundary.
- Test an external effect with a stable operation identity or explicit
  reconciliation and a lost acknowledgement. Assert only guarantees supplied
  by that effect owner, not a general exactly-once or cross-store transaction.

Use approved real-store transactions and restart tests for durable assertions.
Volatile tests and planned scenarios are not evidence that #65 or its missing
prerequisites are implemented.

## December 24 fixed-delay SQLite implementation

The [first implementation slice](issue-65-plan.md#first-fixed-delay-sqlite-retry-slice)
uses the generated SQLite executor from #64 and the fenced reschedule from #63.
The embedding supplies fixed-delay settings by public target at startup. The
opt-in bound schema stores a separate policy snapshot per accepted invocation.
Duplicate submissions use the original identity comparison, and pre-existing
work keeps its unconfigured policy. The authoritative clock computes eligibility
inside the exit transaction.
An unrepresentable future deadline ends retry and retains the normalized fault.

A trusted runtime adapter can mark a setup or Handle fault transient. Retry
requires explicit effect opt-in and an available attempt in the persisted budget.
Faults accompanied by unsuccessful cleanup, cancelled execution and ordinary
exceptions are terminal. Expiry shares the budget and retains a redacted
`lease_expired` fault. The generated tests demonstrate the default unkeyed route
through replacement settings and a subprocess restart. Keyed admission and its
ordering guarantees retain their existing issue boundaries.

# Awaited failure-chain boundary for #243

**Status: implementation planning only.** [#243](https://github.com/gajo357/dsharplang/issues/243)
owns durable awaited ancestry and preservation of the original failing
invocation. The [plan](issue-243-plan.md) records scope and future evidence.

## Existing evidence and missing integration

The volatile [`AcceptOwnedInvoke`](../../../src/DSharp.Runtime/VolatileOwnedInvoke.cs)
checks a parent invocation, attempt, token and lease under an in-process lock
before recording a child. It is not durable admission, authorization, codec or
follow-up commit. [`NormalizedFaultReport`](../../../src/DSharp.Runtime/NormalizedFaultReport.cs)
retains caller-supplied normalized observations and an optional origin; it does
not normalize exceptions, redact, authenticate origins or propagate chains.
The SQLite schema contains parent and attempt identities and optional fault
origin shapes; fixture-written rows do not establish the integrated protocol.

Owner-closed [#57](issue-57-wait-boundary.md), [#61](issue-61-admission-boundary.md),
[#63](issue-63-outcome-boundary.md), [#64](issue-64-execution-boundary.md)
and [#65](issue-65-retry-boundary.md) supplied plans or bounded seams, not a
durable dispatcher, wait, fenced completion, retry or registered executor.
A copied context, supplied origin or pretty-printed test fixture is not proof
of a validated, authorized and restart-safe chain.

## Ancestry and origin boundaries

Durable child Invoke acceptance must record its nullable parent invocation and
owning parent attempt before child execution, alongside logical invocation,
requested public target, pinned selected implementation and contract metadata.
The parent ownership check must be atomic with acceptance under its approved
store boundary; a late or superseded attempt cannot claim to be the current
parent. A root outside an actor has no parent actor frame. Targeted Dispatch and
each untargeted publication delivery are independent roots even when the
publisher awaits admission. Correlation may support separate searching but
must not invent an awaited edge or propagate later detached failure.

An execution fault that becomes terminal retains the true origin invocation
through unhandled Invoke waits; propagation or rethrow must not replace it with
each immediate caller or add duplicate frames. A caught child fault can remain
inspectable while the caller completes successfully. A declared `Result.Error`
is a business result. A resource fault inside Handle originates in that actor,
not a fabricated resource actor. A validation/selection failure before Handle
is attributed to submission stage and requested target without inventing an
executed actor frame. Retries preserve the logical invocation and selection;
intermediate child faults do not restart waiting ancestors.

Parallel supported Invoke calls form siblings: show only the failed branch's
ancestry, linked through the recorded parent attempt, not a linearized sibling
history. Reconstruct from durable records and retain the needed ancestors
under approved authorization, redaction and retention contracts. Do not copy
payloads, local variables, resources, CLR frames or continuations merely to
render a chain. A record surviving restart does not restore a suspended Handle
or prove external effects were not repeated. This note selects no encoding,
public inspection protocol, trust rule, retention duration or normalization
algorithm; #71/#92 own their respective protected views.

## Integrated evidence handoff

- Through actual durable admission and generated actors, persist a child before
  execution, distinguish children from different parent attempts, and reject a
  stale parent's attempted child creation without inventing a relationship.
- Exercise the specified `OrderActor → InvoiceActor [ForeignInvoiceActor] →
  StoreInvoiceActor` chain, retry the leaf, propagate an unhandled terminal
  fault and reopen SQLite. Check the original StoreInvoiceActor invocation
  appears once with the correct requested/selected identities and attempt links.
- Cover catch and successful caller, explicit rethrow, business error, resource
  fault, and invalid admission/selection. Verify origin and stage truthfully,
  including no executed frame for pre-execution rejection.
- Produce targeted Dispatch and publication deliveries as detached roots; later
  failure must not mark the publisher's awaited chain failed. Correlation does
  not become an awaited edge. For supported parallel Invoke, inspect one failed
  sibling's ancestry without adding the other sibling as a frame.
- Exercise retention and missing/expired ancestor behavior with actual access
  checks and redaction. Assert no payload/local/resource/continuation leakage;
  inspect only what the approved contract retains, with no restart-resumption
  or exactly-once external-effect claim.

Real-store restart, generated actors, controlled failures and actual host
integration are needed for these claims. This planning slice completes neither
#243 nor its actual prerequisites.

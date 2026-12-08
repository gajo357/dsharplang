# Capacity and cooperative cancellation boundary for #67

**Status: implementation planning only.** [#67](https://github.com/gajo357/dsharplang/issues/67)
owns public-target capacity and explicit invocation cancellation. The
[plan](issue-67-plan.md) records scope, dependencies and future evidence.

## Existing evidence and missing integration

The volatile [`RequestCancellation`](../../../src/DSharp.Runtime/VolatileTargetedOwnership.cs)
records cancellation under an in-process lock; its comment leaves authorization
and signalling to the host. Its subsequent transitions distinguish a request
that wins before completion from an already terminal outcome. This reference
model neither enforces production capacity nor proves durable cancellation,
resource bounds, host signalling or stopped external work.

The owner-closed [#66 plan](issue-66-ordering-boundary.md) does not implement
ordering; the [#53 proposal](issue-53-policy-proposal.md) does not provide
checked production capacity metadata. Durable admission, claims, execution,
fenced outcomes, registration and provider integration also remain absent.
A stored counter, test-side cancellation token or caller-owned fixture alone
cannot establish target-wide admission or durable cancellation.

## Capacity and acknowledgement

The approved capacity applies atomically to the public target across its
registered default and specialized implementations. Under contention, the
actual provider/host boundary must prevent simultaneous admissions from
exceeding the supported limit; implementation-specific constraints may only
further restrict it. Count and release semantics for pending, active, delayed
or terminal work must follow approved policy and store contracts. This note
selects no capacity number, fairness rule, priority, key encoding or provider
protocol, and does not infer deployment-wide enforcement from single-host
SQLite.

When admission cannot proceed, wait, rejection and admission timeout are
distinct outcomes under the approved contract. Bound both waiting producers
and their retained resources, including on cancellation or shutdown. A
successful targeted Dispatch receipt means the separate durable admission
boundary committed responsibility; capacity checks or a timed-out producer
alone cannot establish that outcome. A lost acknowledgement may require
stable-identity reconciliation under #61, rather than blind resubmission.

## Explicit cancellation and ownership

An authorized explicit operation identifies the invocation to cancel. Pending
work must not start after cancellation wins the relevant atomic boundary;
running work receives cooperative signalling through the actual host. A wait
timeout by itself is not that operation and does not prove the actor stopped.
A signal, shutdown request or lease expiry cannot undo an external effect or
prove that a handler has terminated. Preserve cleanup and provider-specific
safety through their actual owners.

Cancellation, completion, claim and recovery must serialize under approved
store ownership rules. A stale or late attempt must not overwrite a newer
committed outcome, and a request arriving after a terminal outcome cannot
retroactively erase it. The exact race result, authorization, public status,
time source and retention policy remain with their approved contracts; this
note chooses no new precedence rule. #57 consumes the wait/timeout contract;
#66 owns ordering and permits and #65 retry policy.

## Integrated evidence handoff

- Hold the target at its approved capacity with multiple default/specialized
  implementations and race producers. Measure committed pending/active work,
  waiting producer count and resource cleanup; verify the target-wide bound and
  independent route progress with separate real-store connections.
- Exercise approved wait, reject and admission-timeout outcomes with controlled
  time, including timeout racing a committed admission and lost acknowledgement.
  Verify receipt/status reconciliation and bounded waiter cleanup without
  inventing either success or rollback.
- Cancel a pending invocation before it can start, and cancel a running one
  while held at a barrier. Observe the actual cooperative signal and awaited
  cleanup; independently verify that a mere caller wait timeout sends no
  cancellation and that unrelated work preserves its state.
- Race explicit cancellation, completion and ownership takeover, including a
  late stale exit. Reopen the store and inspect the one permitted durable result;
  previously completed external effects remain subject to their own contract.
- Shut down with bounded waiting producers and active attempts; verify actual
  host cleanup and persisted recovery using controlled barriers. Reject any
  capacity guarantee the selected provider cannot enforce rather than claiming
  deployment-wide behavior from single-host evidence.

Real-store integration and controlled barriers are needed for these claims.
This planning slice completes neither #67 nor its actual prerequisites.

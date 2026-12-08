# Fenced outcome boundary for #63

**Status: implementation planning only.** [#63](https://github.com/gajo357/dsharplang/issues/63)
owns the stored outcome or execution transition of an already owned attempt.
The [plan](issue-63-plan.md) records dependencies and the evidence map.

## Existing evidence and gaps

The provisional [`IRuntimeStore`](../../../src/DSharp.Runtime/RuntimeStoreContract.cs)
vocabulary and volatile reference serialize `Complete`, `FailAfterFault` and
`RescheduleAfterFault` under an in-process lock and simulated clock. They check
running state, attempt identity, token and unexpired lease before mutation;
the cancellation branch retains the observed exit rather than treating it as
an ordinary completion. The reference stores supplied encoded bytes and
metadata; it does not provide a production codec, normalize a fault or prove a
durable commit. Its behavior is evidence for a model, not for a real provider.

The SQLite schema includes attempt exits, optional fault observations and a
lifecycle row. Those shapes and test-owned writes do not implement a fenced
outcome transaction. The owner-closed #61 and #62 produced admission and claim
plans, not durable acceptance or ownership. An integrated outcome path cannot
be claimed until real accepted work, durable current claims and the required
codec/executor boundaries exist.

## Atomic result and ownership

A future store must check the current attempt/token and unexpired ownership in
the same atomic boundary that writes an outcome or approved transition. A
check followed by an unfenced write can race a takeover. A late attempt must
not overwrite the result, selected actor, origin or state of a newer owner;
expiry does not prove its handler or external effects stopped. The durable
provider must define and test its actual time authority and transaction
semantics rather than infer them from the volatile lock.

A successful Handle value, `Unit` and a declared business `Result` error are
normal typed results with their declared schema, not runtime faults. A
normalized execution fault is a separate outcome, preserving the supplied
origin when applicable and following the approved fault and redaction contract.
This note does not choose a wire encoding, fault normalization algorithm,
retention horizon or public status API.

An approved reschedule records the transition and releases active ownership
atomically without changing the logical invocation or its pinned selection.
#65 computes retry policy; #68 owns same-store follow-up enqueue and #69 owns
publication fan-out. Cancellation, resource cleanup and terminal retention
must follow their actual owning contracts; a cancellation request, cleanup
failure or uncertain acknowledgement must not silently create a different
committed result. The plan selects no precedence rule beyond adopted contracts.

## Real-store evidence handoff

- Exercise a value, `Unit`, business error and normalized fault through the
  approved codec and store, then reopen and verify result/schema, pinned
  requested and selected identities and any supplied fault origin. Fixture-only
  rows may test storage but are not an integrated admission/execution claim.
- Hold attempt A at completion while its ownership expires and attempt B takes
  over; release A and assert that its stale write changes neither B's state nor
  any eventual committed outcome. Race current completion against recovery with
  controlled time and barriers, checking the one persisted winner.
- Fail or crash immediately before and after the commit, reopen, and reconcile
  the persisted state; a lost acknowledgement is not proof of either rollback
  or success. Repeated or conflicting completion must obey the approved contract
  without replacing the first committed terminal outcome.
- Verify terminal work cannot be claimed as eligible. An approved reschedule
  releases its active slot, retains logical identity and selected actor, and
  remains distinct from a business rejection or an automatic fallback.
- Exercise cancellation/completion and cleanup boundaries using their actual
  owners; check bounded cleanup and retained effects without asserting that
  stale external code was stopped or rolled back.

Use real SQLite transactions and deterministic barriers for durable claims;
separate volatile tests cannot substitute for concurrency, restart, codec or
provider integration. This planning slice completes neither #63 nor its
prerequisites.

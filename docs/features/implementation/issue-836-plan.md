# Issue 836 — Verify generated Dispatch through SQLite recovery

[Issue #836](https://github.com/gajo357/dsharplang/issues/836) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). The verified base is
`bf92a98b912820a9bb67170c95dd63e2a4e0dae0`. It includes the checked
publication submission scope (#816), generated subscriber execution (#824),
the bounded processing and ownership steps (#830 and #832), and restart
composition (#834). [DEC-04](DEC-04.md#publication-and-detached-delivery)
defines the durable publication boundary.

## Scope and steps

1. Compile an untargeted Dispatch caller using the nominal message from the
   existing generated specialization fixture. Keep the extracted emitted entry
   alongside the new SQLite test, with the generation input documented here.
2. Use the checked host and SQLite dispatcher to accept the two-subscription
   publication. Close the first host after materializing one pair. Reopen on
   two hosts with reversed specialization order. Hold one handler at a barrier,
   complete its peer in a competing recovery pass, and fault the held handler.
3. Verify the stored receipt, detached roots, frozen selections and separate
   outcomes. Record precisely what the existing fixtures and this case cover.

The new SQLite feature test and generated entry, this plan and implementation
status are the affected files. There are no new runtime or compiler interfaces.
Existing fixtures, runtime code, schemas and test guards stay intact. The test
uses the existing internal scope and explicit pass. Public hosting, background
polling, provider expansion and awaited-chain integration (#243) are separate.

## Acceptance evidence

| Criterion | Verification |
| --- | --- |
| Commit typed Dispatch before executing a subscriber | Read the durable receipt and both pins before any resource access. Materialize one pair and confirm the other remains pending. |
| Recover across a changed host and competing workers | Reopen after partial materialization, reverse specialization order, and verify the original selection executes without repeating predicates. Complete the peer while the first worker remains in its handler. |
| Keep subscriber outcomes and the receipt independent | Retain one runtime fault and one typed success for distinct invocation and subscription IDs with no parent link. After reopening, retry the same generated input and confirm the original receipt with no additional work. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
the focused SQLite feature, documentation validation and `git diff --check`.
Record exact evidence on the draft and keep #69 open for its own reconciliation.

## Generated input and coverage map

Append `async fn publish(message: Request) { await Dispatch(message) }` to the
`Source` in `tests/features/PinnedSpecializedExecutionFixtureTests.cs`.
Compile with the pinned Release CLI and set `DSHARP_RUNTIME_ASSEMBLY` to the
matching Release runtime assembly. Extract the generated publisher wrapper,
its message contract field, and the emitted method into
`tests/sqlite-features/GeneratedPublicationEntry.cs`. The wrapper calls the
extracted method in the same class. That file uses the test fixture's existing
CLR namespace and nominal Request type.

| Parent evidence | Merged coverage used alongside this test |
| --- | --- |
| Explicit checked subscriptions and independent selections | #802, #804 and #806 exercise registration, host freeze and ordered selection. |
| Atomic freeze, rejection and empty receipt | #810 and #814 cover committed intents and rejection. #816 proves generated empty acceptance and retained identity after lost acknowledgement and a registry change. |
| One logical delivery per pair across process death | #812, #818 and #820 cover rollback, partial reopen, competing materialization and takeover. |
| Detached execution, business outcomes and retries | #822, #824, #826 and #834 cover detached pins, independent results and faults, retry budget and expiry. #243 owns integration with the publisher's awaited failure chain. |

## Verification results

- Pinned bootstrap and CLI fixture generation passed. Locked SQLite restore
  completed. All six focused Release cases covering generated admission,
  publication passes and this new integration passed with no skips. The TRX
  discovery check accepted the report.
- Broader verification results are recorded in the draft PR.

# Issue 63: fenced outcome planning

Base: `afcd43d76d3b501d9b6a9c63ae8a8f0a44bd4474`.
Issue: [#63](https://github.com/gajo357/dsharplang/issues/63).

## Scope and dependencies

Plan persistence of typed outcomes and execution transitions only while an
attempt owns its invocation, as required by the [actor handoff](../DSharp_Actor_Runtime_Instructions.md).
The owner closed #62 after planning, not implementation; durable admission,
claim/lease transactions, codec and execution integration remain absent. This
slice supplies neither those prerequisites nor a public completion API, schema
migration or provider guarantee.

## Steps and affected paths

1. Compare provisional volatile completion, fault and reschedule transitions
   with existing SQLite attempt-exit and lifecycle shapes. Record what these
   can and cannot establish about durable fencing and normalized outcomes.
2. Map atomic outcome persistence, stale-owner races and crash/reopen cases to
   future real-store evidence, preserving the boundary between business values,
   execution faults and retry policy.
3. Change only this file and `issue-63-outcome-boundary.md`. Future code needs
   actual accepted records and durable claims, approved codec/fault contracts,
   source/test paths and trusted checks. This plan grants no manifest, workflow,
   verifier or public-protocol change.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Persist the declared outcome or transition | Real-store reopen tests cover a value, `Unit`, a business `Result` error, normalized execution fault and approved reschedule, preserving contract, selection and supplied origin. |
| Reject stale or late owners | Barrier-controlled contention races completion and takeover; only a current unexpired attempt/token can mutate the committed outcome, and a stale attempt cannot overwrite it. |
| Recover across commit boundaries | Crash before and after outcome commit, reopen, and reconcile persisted state without inventing a result or applying an unproved replay. |
| Retain terminal state and release a rescheduled slot | Terminal work cannot be reclaimed as ordinary eligible work; an approved reschedule releases active ownership and preserves identity and pinned selection. Bounded cleanup is tested at its actual owner. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`, plus documentation
and `git diff --check`; record actual results. These checks do not establish
durability. Future implementation needs approved real-store contention,
crash/reopen and stale-owner tests and exact-head trusted failure/clean pilots,
without weakening existing tests or guards.

The verified external snapshot passed bootstrap, documentation (243 files,
590 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. The full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.

## First fenced SQLite outcome implementation

Base `2f62cf6bd452f51a90a1bb239dbf4cd708373779` on `main`. Start from
[#777](https://github.com/gajo357/dsharplang/pull/777) and the checked targeted
intake in [#776](https://github.com/gajo357/dsharplang/pull/776). The December
24 [#63 decision](https://github.com/gajo357/dsharplang/issues/63) defines this
first slice under [DEC-04](DEC-04.md) and the [current order](https://github.com/gajo357/dsharplang/issues/101).

1. Extend the checked contract adapter with bounded scalar and tagged record
   `Result` encoders from #78. Keep existing Unit and flat record encoding and
   identity bytes compatible. Compare normal exits with the exact result
   contract carried in the admitted #61 record. Encode before the transaction.
2. Add internal outcome operations to the targeted SQLite ownership adapter.
   Use the bound file, current attempt/token, persisted lease and shared UTC
   guard in one immediate transaction. Record one exit and terminal lifecycle
   state, or retain the old attempt and release ownership atomically to an
   explicitly authorized eligibility time. Retain a fenced exit separately
   when cancellation has already won. When the same owner reaches expiry,
   record only the clock observation and reject the exit.
3. Persist normalized execution and cleanup stages and the optional supplied
   origin. Keep the primary stage and omit raw exception messages, data and
   stacks. Keep handler execution, cleanup and projection outside the write
   transaction. Use the existing attempt exit, observation and recovery tables.
4. Read the committed exit for an exact attempt after an uncertain reply. A
   stale or replayed exit cannot overwrite existing evidence. Readback is
   internal and retains the pinned requested and selected identities.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Typed answers and exact schema | Runtime codec regression for Unit, scalar and tagged Success/Error. SQLite intake-to-outcome tests verify scalar, record, Unit and both business Result cases across reopen, and reject mismatched schema without an exit. |
| Fenced outcome and retained failure | Use real SQLite with controlled clocks and competing connections to cover wrong and superseded owners, expiry equality, renewal, terminal claims and a single winning exit. Verify normalized primary/cleanup stages and origin with secret-bearing exceptions. |
| Authorized reschedule and cancellation winner | Commit a fault and release ownership together, retain the old attempt, preserve the original selection and claim the same invocation only at its next eligibility. Exercise the stored request marker through a schema fixture until #67 wires cancellation. |
| Crash and uncertain acknowledgement | Kill a worker process before and after outcome commit, reopen and distinguish absence from a retained winner. Inject an in-process lost reply and verify replays cannot replace the readback. |

Affected source is `src/DSharp.Runtime` (typed contract and normalized fault
adapters) and `src/DSharp.Runtime.Sqlite` (outcome, existing ownership/clock and
readback). Use new tests in `tests/runtime-features`, `tests/sqlite-features`
and `tests/features` for checked generated actor result shapes. Keep all
existing tests and project, automation and dependency definitions intact.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh` and `git diff --check`. Record results alongside
exact hosted checks. The generated executor and real resource teardown remain
with #64, automatic policy with #65 and cancellation delivery with #67. This
first internal store slice uses `Refs #63`.

### First-slice verification

- `bash .github/ai/bootstrap.sh` passed on pinned SDK 11.0.100.
- `bash scripts/verify-sqlite.sh` passed locked restore and a Release build with
  zero warnings. The guarded reports found one baseline and 74 feature tests.
  The eight new tests exercised typed answers, pinned contract rejection,
  expired and stale owners, completion/recovery contention, terminal and
  rescheduled faults, cancellation bookkeeping and committed-exit recovery.
  Separate writer processes were killed immediately before and after commit.
- `bash scripts/verify-runtime.sh` passed locked restore and a Release build
  with zero warnings. The guarded reports found two baseline and 536 feature
  tests across both partitions.
- The focused compiler feature passed. It checks the generated Unit and
  record Result Handle signatures and verifies the type diagnostic for a
  Unit answer returned from the Result Handle.
- Documentation validation passed for 260 files and 701 local links.
- The local pinned MCR image pull returned `Forbidden`. Local direct checks use
  SDK 11.0.100. Hosted checks use the unchanged base-owned verifier and image.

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

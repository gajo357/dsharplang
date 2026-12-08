# Issue 67: bounded admission and cancellation plan

Base: `60e0cb2e4df86fa0b5d5437c96e2eb53675715e8`.
Issue: [#67](https://github.com/gajo357/dsharplang/issues/67).

## Scope and dependencies

Plan target-wide capacity and explicit cooperative cancellation under the
[actor handoff](../DSharp_Actor_Runtime_Instructions.md). The owner closed #66
after an ordering plan, not ordering implementation. Checked policy, durable
admission, claims, completion, retry, codec, registration and host integration
remain absent. This slice implements none of them and selects no capacity
limit, waiting policy, cancellation API or provider-wide guarantee.

## Steps and affected paths

1. Distinguish volatile cancellation bookkeeping from authorized host signalling,
   durable ownership, target-wide capacity and real cancellation/completion races.
2. Map bounded producer waiting, atomic capacity, explicit cancellation,
   late/stale completion and shutdown to future deterministic real-store tests.
   Keep wait timeout, target ordering, retry and external effects with their owners.
3. Change only this plan and `issue-67-admission-boundary.md`. Future code needs
   actual prerequisite integration and approved source/test paths; no manifest,
   workflow, verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Bound public-target capacity | Overloaded producers and competing specializations respect the same approved target capacity; pending waiters and retained resources remain bounded. |
| Distinguish wait, rejection and timeout | Controlled time proves the approved admission decisions and no unproved receipt; a caller wait timeout alone does not cancel accepted work. |
| Cancel pending and running work | Authorized explicit cancellation prevents pending execution or signals a running attempt cooperatively while preserving ownership fences and unrelated invocations. |
| Resolve races and shutdown | Barrier-controlled cancellation/completion/takeover and shutdown tests inspect one durable outcome, cleanup and retained external effects, including late exits. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
and `git diff --check`; record actual results. Planning checks do not prove
capacity or cancellation. Later integration needs approved runtime/SQLite checks,
real-store contention and controlled-time/race tests, plus exact-head trusted
failure/clean pilots without weakening tests or guards.

The verified external snapshot passed bootstrap, documentation (251 files,
611 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.

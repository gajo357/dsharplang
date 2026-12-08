# Issue 65: retry and retained-failure plan

Base: `96eba439f09315901873841adda6768901e24d43`.
Issue: [#65](https://github.com/gajo357/dsharplang/issues/65).

## Scope and dependencies

Plan application of the public target's approved execution-fault policy to an
already accepted and owned attempt, under the [actor handoff](../DSharp_Actor_Runtime_Instructions.md).
The owner closed #64 after planning, not durable execution. Checked policy
metadata, durable admission, claims, completion, codec and host integration
also remain absent. This slice implements none of them and adopts no attempt
limit, backoff, jitter, clock, retry classification or public API.

## Steps and affected paths

1. Distinguish the volatile store's caller-supplied reschedule delay and fault
   from a checked, persisted policy decision, real clock and restart-safe queue.
2. Map attempt accounting, eligibility, no-fallback, business-result and
   exhausted-fault behavior to future deterministic and real-store evidence.
   Keep waiter ancestry, effects, cancellation and ordering with their owners.
3. Change only this plan and `issue-65-retry-boundary.md`. Future implementation
   needs the actual prerequisite integration and approved runtime/test paths;
   this plan grants no manifest, workflow, verifier or protocol change.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Retry eligible execution faults | Controlled time/randomness tests exercise the approved finite attempt count, backoff and jitter; business `Result.Error` completes normally and never initiates retry or fallback. |
| Preserve identity and selection | Real-store restart and changed-registration tests retain logical invocation, requested and selected actors, route and key; each retry has a fresh attempt and stored eligibility. |
| Keep waiters and retain exhaustion | An intermediate child fault does not restart awaiting ancestors; exhaustion retains normalized failure for actual propagation/inspection through their owning boundaries. |
| Bound capacity and stale ownership | Barriers demonstrate active-slot release between attempts and stale-owner rejection; separately controlled effects use stable operation IDs or reconciliation, without an exactly-once claim. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
and `git diff --check`; record actual results. These checks do not prove retry.
Later integration requires approved runtime and SQLite verification, real-store
restart and stale-owner cases, and exact-head trusted failure/clean pilots
without weakening tests or guards.

The verified external snapshot passed bootstrap, documentation (247 files,
601 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.

# Issue 65: retry and retained-failure plan

Base: `96eba439f09315901873841adda6768901e24d43`.
Issue: [#65](https://github.com/gajo357/dsharplang/issues/65).

The initial sections record the planning baseline. See the
[fixed-delay implementation below](#first-fixed-delay-sqlite-retry-slice).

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

## First fixed-delay SQLite retry slice

Base `8aaa8b45a545a417b43142f15ef9fb412a94d948` on `main`.
Follow the December 24 [#65 decision](https://github.com/gajo357/dsharplang/issues/65),
[queue](https://github.com/gajo357/dsharplang/issues/101) and [DEC-04](DEC-04.md).
[#779](https://github.com/gajo357/dsharplang/pull/779) supplies the generated
SQLite executor. [#778](https://github.com/gajo357/dsharplang/pull/778) supplies
the fenced outcome and reschedule transaction. The generated host and its durable
intake and claims are already on main.

1. Accept validated immutable fixed-delay settings keyed by public target in
   the trusted SQLite embedding. Snapshot the accepted policy in the admission
   transaction without changing a submission's idempotency comparison. Use an
   additive bound-schema migration. Treat existing work without a snapshot as
   unconfigured even when the reopened host configures retries.
2. Normalize a trusted adapter's explicit transient classification in the
   existing scoped executor path. At the ownership fence, look up the pinned
   policy and count persisted attempts. Persist a fixed next eligibility and
   release ownership atomically after an eligible fault or expiry. Use the same
   attempt budget for both. Preserve business values, retained blocks, cleanup
   diagnostics, cancellation and the exact owner readback boundary.
3. Use the generated fixture with a deterministic clock, a separate process
   reopening SQLite, fault/expiry races and business rejection. Keep output
   encoding, trusted verification, existing assertions and assembly boundaries.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Validate explicit finite policy and pin it | Reject invalid attempts/delay and unsupported forms. Retry admission after replacing host settings and recover the original invocation and policy. |
| One stored fixed delay and shared budget | A generated attempt reports a transient fault, a separate process reopens and observes unchanged eligibility, and a later expired lease spends the same fixed budget. Read the final normalized fault and verify new attempt IDs. |
| Ownership and selection | Observe no owner during the delay, process unrelated ready work, reject the stale token and run only the accepted implementation after reopening. |
| Exact fault policy | Business `Result.Error` completes; unclassified exceptions, cancellation, and disabled effect retries do not reschedule; missing or incompatible selections stay blocked. |

Change SQLite intake, ownership, executor and the narrowly required bound-schema
migration, core fault normalization, feature tests and implementation evidence.
Broader checked policy forms and jitter stay with #53. Public waits, ordered
permits, explicit cancellation delivery and provider effect proofs follow their
own issues. Keep #65 open with `Refs #65`.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh` and `git diff --check`. Record exact-head hosted
verification and actual local results.

### First-slice verification

- The pinned .NET 11.0.100 bootstrap and locked SQLite Release build passed.
  All four focused SQLite tests passed, including the separate process that
  reopened the accepted invocation under changed settings and committed the
  next claim. The tests cover persistence of the fixed deadline and budget,
  primary and expiry fault readback, stale-token rejection, effects opt-out,
  terminal business errors and invalid startup settings.
- Documentation validation passed for 260 files and 705 local links, and
  `git diff --check` passed.
- The pinned MCR SDK image pull returned `Forbidden` in the local environment.
  The draft PR records the direct SDK results and links the hosted isolated
  verification for the exact head.

## Restart a retry of a pinned specialization

Base `e8622904d1b53a1564856a3756c191638b6c818a` on `main`.
[#780](https://github.com/gajo357/dsharplang/pull/780) provides accepted
fixed-delay policies and the shared fenced retry budget. The ordered recipe,
frozen binding, selection and intake slices in
[#781](https://github.com/gajo357/dsharplang/pull/781) through
[#784](https://github.com/gajo357/dsharplang/pull/784) precede
[#785](https://github.com/gajo357/dsharplang/pull/785), which executes the
stored specialization from the ready host. The existing suites verify these
paths separately. This slice exercises their combination in real SQLite.

1. Use the existing generated fallback and two overlapping specialization
   recipes. Accept a message under the public target's explicit three-attempt
   fixed-delay policy. Let its selected actor report a classified transient
   Handle fault after acquiring an attempt resource.
2. Reopen the same store in a separate process with reversed specialization
   order and different host retry settings. Replay the submission, exercise
   the exact persisted eligibility with a controlled UTC clock and run the
   stored implementation to exhaustion. Check ownership tokens, retained
   fault history, and resource release at each attempt boundary.
3. While the first invocation is delayed, run a separate message that matches
   only the resource-free actor. Verify a business error completes once and
   releases no attempt resource. Check the predicate count and exact bodies
   reached on both sides of restart.

Add `tests/sqlite-features/ActorSqliteSpecializedRetryTests.cs` and update the
implementation status. Keep the generated recipes, other tests, production
interfaces and trusted runners unchanged if the test confirms the existing
integration. Use the existing SQLite assembly's access boundary for core
bindings. Keyed ordering, public waits and external effect reconciliation
retain their owning issues. This scope needs no additional contract decision.

| Slice acceptance | Planned evidence |
| --- | --- |
| Persist target policy and selection | A fresh process honors the original policy and actor even though its current settings disable retries and a different actor would match first. Replay recovers the original ID without a predicate visit. |
| Enforce elapsed delay and attempt ownership | One tick early is ineligible. At eligibility a new attempt gets a distinct ID and token, runs only the stored body, and reads back a normalized fault. Earlier leases cannot renew or replace the current owner. |
| Bound work and preserve business outcomes | Each acquired resource is released before exit. A resource-free typed rejection completes while the other invocation has no active owner. The third transient fault is terminal and the original fault history remains visible. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, focused strict SQLite TRX validation, and
`git diff --check`. Record exact-head hosted trusted verification and the
SQLite failure-rejection pilot. Keep #65 open for the wider retry criteria.

### Specialized retry verification

- The focused real SQLite test passed on SDK 11.0.100 and its TRX discovered
  one passing case. A child process recovered the original receipt, consumed
  the two stored retry deadlines and exhausted the original budget. Both
  processes observed the same selected implementation and distinct leases.
  The retained first and second fault exits kept their original eligibility.
- The source-clock test initially attempted a parent renewal at its pre-restart
  time. The fixture now advances that observer to the child's last committed
  deadline before it verifies stale ownership.
- The draft records the full local and exact-head hosted verification results.

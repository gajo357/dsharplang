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

## Validate retry settings against the bound public targets

Base `e1614d39410284c6db19fd46ba2390941d441ea1` on `main`.
[#795](https://github.com/gajo357/dsharplang/pull/795) executes several checked
targets in one SQLite host. [#780](https://github.com/gajo357/dsharplang/pull/780)
persists a retry policy under the stable public target ID, but startup currently
validates the policy values without checking that the configured target exists.
A valid-looking typo or a stale policy key silently leaves the intended work
without a policy.

1. In `src/DSharp.Runtime/CheckedTargetedDispatcher.cs`, pass the immutable
   set of stable public target IDs to store readiness after all typed route
   bindings match and before publishing admission.
2. In `src/DSharp.Runtime.Sqlite/ActorSqliteTargetedIntake.cs`, require each
   configured policy key to match a bound public target before upgrading the
   store. Policies remain optional per target. Preserve the standalone intake
   validation entry point and previously accepted policies.
3. Add runtime coverage under `tests/runtime-features/` and real SQLite
   coverage under `tests/sqlite-features/`, then update implementation status.

| Slice acceptance | Planned evidence |
| --- | --- |
| Validate exact public identities before readiness | A checked two-route host supplies both immutable stable IDs and rejects a store validation failure before opening the provider or acknowledging a submission. Local route keys and implementation IDs are distinct. |
| Reject misconfiguration without changing the database | A real SQLite store rejects a misspelled or differently cased ID and a local route or implementation name without upgrading its schema. |
| Allow optional policies and keep accepted policy snapshots | A valid subset of policies applies to just its public target. A reopened SQLite store keeps previously accepted settings when current policy settings change and applies the new settings only to new work. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, focused guarded test runs, and
`git diff --check`. Record actual results and exact-head hosted verification.

The adopted explicit fixed-delay contract covers this slice. Jitter, public
waits and ordering remain under their existing issue scopes. Keep #65 open.

### Target policy verification

- The pinned .NET SDK 11.0.100 passed bootstrap, locked solution and SQLite
  restores, and the Release solution build with zero warnings or errors.
- The guarded focused runtime run passed eight cases, including readiness
  validation and the existing multi-target admission regressions. The guarded
  real SQLite run passed ten cases, including refusal before migration, exact
  accepted-policy readback after reopening, and the existing execution and
  specialization retry regressions. Both reports recorded zero skips.
- Full verifier results and exact-head hosted evidence are recorded in the PR.

## Retain an expired attempt without an accepted retry policy

Base `06962e93f02988e1f6b6468937345bbc61d645c8` on `main`.
[#777](https://github.com/gajo357/dsharplang/pull/777) supplies SQLite ownership,
[#779](https://github.com/gajo357/dsharplang/pull/779) joins it to generated
execution, and [#780](https://github.com/gajo357/dsharplang/pull/780) pins the
accepted fixed-delay policy. [#796](https://github.com/gajo357/dsharplang/pull/796)
preserves optional policies and accepted snapshots. The executor currently
leaves an expired claim running when its invocation has no policy snapshot.

1. Add a SQLite feature test through the generated actor executor and a real
   store. Admit and claim a submission without a policy, reopen it with and
   without current retry settings, and exercise the exact lease deadline.
2. In `ActorSqliteTargetedOwnership.cs` and `ActorSqliteTargetedExecutor.cs`,
   let normal executor recovery commit a normalized terminal expiry when the
   accepted snapshot has no retry policy. Use the existing ownership fence
   and fixed-delay settings accepted with each invocation.
3. Record the verified behavior in implementation status. Broader backoff,
   jitter and waiter integration follow their existing issue scopes.

| Slice acceptance | Planned evidence |
| --- | --- |
| Keep a live owner and fence its expiry | One tick before the deadline, SQLite still holds the owner with no recorded exit. At the deadline, the ordinary executor retains the normalized `lease_expired` fault under that attempt. |
| Respect the accepted policy snapshot | A replacement host with current retry settings retains a single attempt under the original invocation and selected actor. A competing claim and stale recovery both fail. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`, a focused
guarded test run, and `git diff --check`. Record exact-head hosted evidence
and use `Refs #65` while the broader criteria remain open.

### Unconfigured expiry verification

- Both new cases built and failed on the merged base at the lease deadline
  with `NotClaimed`. One case reopened with new
  retry settings and the other kept the target unconfigured.
- Bootstrap and locked SQLite restore passed under SDK `11.0.100`. The focused
  guarded run passed all 12 cases with zero skips, including the existing
  configured retry, stale owner and generated execution cases.
- The standalone SQLite verifier passed 1 baseline and 101 feature tests
  with zero skips.
- The standalone compiler command passed locked solution restore, the Release
  build with zero warnings or errors, and all 18 baseline tests. Its local
  360-second budget expired in the first feature partition.
- Documentation validation passed for 260 files and 728 local links.
  Full-verifier results and hosted evidence are recorded in the draft.

## Recover a retry after process death at the expiry commit

Base `51abde1d6dfa6890700f83bfa33cd7a0d9169ef1` on `main`.
[#777](https://github.com/gajo357/dsharplang/pull/777) supplies fenced claims,
[#779](https://github.com/gajo357/dsharplang/pull/779) supplies the generated
executor, [#780](https://github.com/gajo357/dsharplang/pull/780) supplies the
accepted fixed-delay policy, and [#797](https://github.com/gajo357/dsharplang/pull/797)
retains expiry faults. Existing process-death proof at the SQLite outcome fence
covers ordinary completion. The configured expiry recovery commits a fault,
retry history and new eligibility together. Verify that boundary under process
loss before relying on the retry after restart.

1. Add `tests/sqlite-features/ActorSqliteExpiryCrashRecoveryTests.cs`. Use the
   generated startup fixture to admit an invocation, claim it, and expire it
   using a controlled clock. Start a separate process with the existing SQLite
   outcome commit hooks and terminate it when it reaches the selected hook.
2. Reopen the database with different current policy settings. Check which
   writes survived and use the normal generated executor to recover or claim
   at the exact persisted deadlines. Verify the final typed result and attempt
   history. Keep the existing assembly and trusted verification boundaries.
3. Record the observed behavior in implementation status. The accepted fixed
   delay and existing ownership protocol are sufficient for these checks.

| Slice acceptance | Planned evidence |
| --- | --- |
| Incomplete expiry transition rolls back | Process death before commit leaves the prior owner and no fault or retry history. A fresh executor recovers the same lease and commits one delayed retry with the accepted policy. |
| Committed retry survives a lost response | Process death after commit preserves the fault and eligibility. A later observer leaves that deadline in place and does not repeat the recovery, even with different current settings. |
| The retry owns one new attempt | Before eligibility nothing runs. At eligibility only the pinned actor runs and completes under a fresh attempt, while earlier tokens cannot update ownership. The first attempt still retains its fault. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`, a guarded
focused SQLite run, and `git diff --check`. Record actual local and exact-head
hosted results. Keep #65 open for its wider policy and waiting criteria.

### Expiry crash verification

- Bootstrap and locked SQLite restore passed under SDK `11.0.100`.
- Both process-death cases and six neighboring retry cases passed the focused
  SQLite run. The report guard found eight tests and zero skips.
- The draft records complete local and exact-head hosted verification.

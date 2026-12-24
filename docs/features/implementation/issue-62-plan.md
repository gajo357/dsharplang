# Issue 62: claim and lease planning

Base: `3ee5582ae3cc0a050160abae15a92799cece5850`.
Issue: [#62](https://github.com/gajo357/dsharplang/issues/62).

## Scope and dependencies

Plan the atomic ownership of already accepted targeted work in the
[actor handoff](../DSharp_Actor_Runtime_Instructions.md). The owner closed
#61 after an admission plan, not an implementation: the durable acceptance and
checked registry/codec/selection integrations remain absent. This planning
slice neither claims that prerequisite is operational nor introduces a claim
API, schema migration, handler execution or provider guarantee. Publication
delivery must meet its own #69 admission boundary before it can be exercised.

## Steps and affected paths

1. Compare the provisional single-process claim/renew/recovery model with the
   existing SQLite lifecycle and attempt schema. Distinguish recorded shapes
   and simulated time from a durable claim transaction and real restart.
2. Record the atomicity, expiry and pinning requirements and the outcomes of
   relevant races, with an acceptance-to-evidence map. Leave claim selection,
   token generation, time authority, retention and public interfaces unresolved.
3. This slice changes only this plan and `issue-62-claim-boundary.md`. Future
   implementation requires a real eligible durable record, approved store and
   time contracts, and approved source/test paths; no manifest, workflow,
   verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Issue requirement | Evidence to build when prerequisites exist |
| --- | --- |
| One fresh owned attempt under contention | Concurrent claimers against the real single-host store and one committed eligible invocation yield at most one current owner; fresh attempt/token identities and their persisted link are checked after reopen. |
| Preserve the accepted selection | Claim, expiry and recovery keep the same logical invocation, requested and selected identities and ordering key; no routing callback is evaluated again, including after registry change and restart. |
| Renew only current ownership | Controlled time and barriers cover current renewal, exact deadline, stale token, supersession and renewal/recovery races; stale mutations cannot extend a newer owner. |
| Bounded transaction and at-least-once attempts | A held handler must not hold a claim transaction open; crash/reopen and expiry can create a new attempt without inventing exactly-once external effects. |

## Verification commands

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh` from a verified external source-matching
snapshot; run documentation and `git diff --check`, recording actual results.
Planning checks do not prove storage behavior. Later implementation needs
approved real-store contention, crash/reopen, clock and stale-owner tests and
exact-head trusted failure/clean pilots, retaining all existing guards.

The external snapshot passed bootstrap, documentation (241 files, 587 local
links), all 127 automation checks and the unchanged compiler verifier (18
baseline and 517 feature tests, partitions 292/225), retaining all previous
feature identities. An initial sandbox automation run encountered subprocess
`EPERM`; a managed retry passed automation but its restore could not write the
NuGet HTTP cache. With scoped cache access the full retry restored and reached
isolated compiler execution, where the known MCR image pull returned
`Forbidden`. No local isolated success is claimed. Exact-head hosted trusted
checks and real failure/clean pilots remain necessary before merge.

## First SQLite targeted ownership implementation

Base `c2241187f29f05abcc1cd19c376d0f2b8e5962ff` on `main`.
[#776](https://github.com/gajo357/dsharplang/pull/776) merged the default-target
intake that gates this slice in [#101](https://github.com/gajo357/dsharplang/issues/101).
Use that intake, the existing #59 transition contract and the #60 application-bound
SQLite file. The December 24 decision in [#62](https://github.com/gajo357/dsharplang/issues/62)
sets the clock, fencing and retry boundaries.

1. Add an opt-in version-five migration for the singleton durable UTC clock floor.
   Leave existing version-four initialization available and preserve admitted rows
   across the upgrade. Bind operations to one application on persistent local
   storage and a single host using one provider UTC time source. Clock sampling
   occurs inside the immediate transaction. A read earlier than a committed
   observation fails closed. A forward jump may expire leases, and recovery still
   compares the complete observed owner.
2. Claim a known eligible targeted invocation by its committed ID in one short
   transaction. Persist the new attempt ID, ownership token and configured lease
   before returning pinned work. A single positive configured lease period bounds
   claims and renewals. New leases use `now + period`. Renewals extend only the
   exact live owner and only if that advances the deadline. Missing, ineligible
   or stale work exposes no actionable claim. Handlers execute after the commit.
3. Recover only the exact expired observation, including its lease. Without an
   explicit retry decision, retain terminal lease expiry. For authorized retry,
   record the old attempt and eligibility before clearing current ownership.
   Recovery requires an uncancelled row. An uncertain claim supplies an internal identity
   for a transactional recheck before anyone can act on the ownership.
4. Extend only `src/DSharp.Runtime.Sqlite` and the SQLite and compiler feature
   directories. Reuse the pinned-row reader and the existing parent fence. On
   ownership-enabled files, new intake observes the same durable clock floor
   for initial eligibility and the awaited parent fence.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Atomic claim and committed pin | Use #61 intake and independent SQLite connections to race claimers. Verify one owner, the same pinned input and IDs, and progress for another invocation while the first attempt is held. |
| Exact renewal, expiry and stale fencing | Drive a controlled provider clock at and around the deadline. Race renewal against old expiry observations. Verify stale tokens cannot renew or release current ownership and no-policy expiry stays terminal. |
| Safe retry and restart | Verify real process lifecycle and SQLite reopen, lost acknowledgement and exact reconciliation, delayed authorized retry with a fresh attempt and token, and the same logical work and stored selection. |
| Provider clock and scope | Verify persisted UTC rollback rejection across connections/restart, deadline bounds, wrong application, and preservation of existing records on opt-in migration. Keep compiled submission distinct from internal ownership. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
and `git diff --check`. Record exact hosted verifier results. Delivery claims,
handler execution, completion, automatic retry and ordering remain with
#69, #64, #63, #65 and #66 respectively. Use `Refs #62` for this first slice.

### First-slice verification

- `bash .github/ai/bootstrap.sh` passed with the pinned .NET 11.0.100 SDK.
- `bash scripts/verify-sqlite.sh` passed locked restore, Release build with zero
  warnings, one baseline test and 66 feature tests with guarded TRX validation.
  The six new tests use the actual intake path and separate SQLite connections.
  The restart case kills a writer after the committed claim while its response
  is held, then recovers the original pinned work and establishes fresh ownership.
  The test uses a schema fixture to set the opaque key on the admitted row and
  verifies that the ownership transitions preserve it.
- The local exact-image pull returned `Forbidden` for the pinned MCR SDK image.
  Direct local checks use SDK 11.0.100. The GitHub checks supply containerized
  verification against the exact draft head.

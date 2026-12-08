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

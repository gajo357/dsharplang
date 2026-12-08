# Issue 61: targeted durable admission plan

Base: `e5fb24b3a929b85bde365635987c4ee66bc88cf7`.
Issue: [#61](https://github.com/gajo357/dsharplang/issues/61).

## Scope and dependencies

Plan the common targeted Dispatch/Invoke acceptance boundary in the adopted
[#239 actor handoff](../DSharp_Actor_Runtime_Instructions.md). #9 supplies
trusted runtime paths and #60 supplies SQLite setup. Owner-closed #52, #58,
#78 and #242 supplied bounded slices or plans, not all of the checked metadata,
host registry, codec and selection behavior this issue needs. #241 supplies a
bounded dispatcher entry. This planning slice does not infer those missing
integrations, define a new receipt API or implement durable acceptance.

## Steps and affected paths

1. Trace the current volatile targeted-request/probe model, available SQLite
   seams and #239 acceptance requirements. Record a bounded handoff for new
   submissions, matching retries, conflicting identities and uncertain commit.
   Keep volatile byte equality distinct from canonical semantic equality and
   retain authorization, retention and actor-parent ownership boundaries.
2. Map admission, atomic persistence, acknowledgement and restart/failure
   cases to specific future tests. Do not assign new identity encodings,
   schemas, authorization rules or public runtime methods.
3. Planning changes are limited to this file and
   `issue-61-admission-boundary.md`. Future runtime and SQLite implementation
   must use their approved source/test paths and exact-base trusted harnesses;
   this plan grants no change to manifests, tests, workflows or verifiers.

## Acceptance-to-evidence plan

| Requirement | Future evidence |
| --- | --- |
| Validate and select one route | Invalid target, payload and failed predicate reject before scheduling; only a real frozen host registry and supported codec/selection can establish production routing. |
| Atomically commit acceptance | Real-store transactions persist identity, complete request, pinned selection, contracts and eligibility; Invoke parent ownership and Dispatch root behavior are tested at their actual boundary. |
| Acknowledge responsibility, not completion | A controlled barrier holds Handle before execution while a committed targeted Dispatch receipt returns; Invoke waiting remains #57. |
| Recover uncertain acknowledgement | Crash before commit, commit-before-ack, conflicting replay, competing submissions and a registry change show stable-ID recovery without duplicate logical acceptance or rerouting. |

Canonical comparison, identity namespaces, retention horizon, exact host/codec
interfaces and diagnostic representation remain unresolved. Keep #61 open and
do not treat a test-only volatile reference as durable or as authorization.

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`; check docs and
`git diff --check` and record actual results. These planning checks prove no
durability. Future implementation also needs approved runtime/SQLite checks,
real-store crash/reopen and contention cases, and exact-head trusted failure/clean
pilots without weakening existing tests or guards.

The verified external snapshot passed bootstrap, documentation (239 files,
584 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225). Both
feature partitions retained all prior test identities. The full verification
reached its isolated compiler stage after those documentation and automation
checks, but the local image pull returned the known MCR `Forbidden` response;
no isolated local success is claimed. Exact-head hosted trusted checks and
real failure/clean pilots remain necessary before merge.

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

## First SQLite targeted intake

Base `803a2187d3c1f1023fdb36bb6cc5bca6ca51dff8` on `main`.
The [approved first slice](https://github.com/gajo357/dsharplang/issues/61)
and [queue gate](https://github.com/gajo357/dsharplang/issues/101) use the
checked registration [#774](https://github.com/gajo357/dsharplang/pull/774),
the ready-host binding [#775](https://github.com/gajo357/dsharplang/pull/775),
the package-free runtime and approved SQLite paths from [#9](https://github.com/gajo357/dsharplang/issues/9)
and [#10](https://github.com/gajo357/dsharplang/issues/10), the
[#59](https://github.com/gajo357/dsharplang/issues/59) store contract,
[#60](https://github.com/gajo357/dsharplang/issues/60) application-bound schema,
[#241](https://github.com/gajo357/dsharplang/issues/241) typed dispatch, and the
[#78](https://github.com/gajo357/dsharplang/issues/78) JSON building blocks.

1. Bind one typed default route and explicit stable target, implementation,
   input-contract and result-contract identities to the checked host before
   readiness. Admit only through that host and drain admitted submissions at
   shutdown. Keep submission IDs and the original stable request descriptor in
   trusted per-submission embedding context. No D# call changes.
2. Use the existing JSON encoder for `Unit` and required flat exact scalar
   fields in checked order. Compare the full canonical request, including both
   contract descriptors, the requested identity, operation, supported options,
   payload and any awaited parent and attempt. Use the application and stable
   submission ID to probe retained work before consulting current registration.
3. Use the existing bound SQLite connection and an immediate transaction to
   persist submission, pinned invocation, contracts, ancestry and initial
   eligibility together. Return the existing opaque receipt only after the
   commit. Under the same transaction, check the exact live parent fence for
   the internal awaited-intake exercise. Distinguish rejection from uncertain
   acknowledgement. Require and report a finite positive retention horizon;
   retain every accepted row in this slice.
4. Add feature coverage in the compiler, runtime and SQLite test directories.
   Source paths are `src/DSharp.Runtime` and `src/DSharp.Runtime.Sqlite`.
   Keep the optional provider outside the core build. Use `Refs #61`.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Checked route, immutable request, ready-host admission | Run a generated targeted `Dispatch` on the typed seam. Exercise invalid bindings, bad payload, unsupported operations and unreadiness. Hold execution and verify an accepted submission runs no Handle. |
| Commit before receipt | Read the SQLite submission, pinned target/implementation, contract metadata and eligible state immediately after receipt from another connection. Verify detached ancestry and check live versus stale parent ownership inside awaited acceptance. |
| Full semantic comparison and uncertain response | Exercise exact versus conflicting repeat requests, concurrent submissions, failed writes before commit, and lost acknowledgement after commit. Reopen and recover the same invocation and pinned implementation after removing or replacing the current registration. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh` and `git diff --check`. Record exact hosted trusted
results separately. Specialization, public Invoke waiting, publication, claims,
execution, retention purging and provider expansion remain with the current
owners. This slice selects no new public configuration or runtime API.

### First-slice verification

- The source-matching private snapshot passed `bash .github/ai/bootstrap.sh`,
  the .NET 11.0.100 locked solution restore and Release build with zero warnings,
  the three `CheckedTargetedDispatcherTests` and the generated
  `TargetedIntakeGeneratedTests` feature test.
- `bash scripts/verify-sqlite.sh` passed one baseline and 60 feature tests with
  guarded TRX validation. The new tests verify separate SQLite connections,
  exact versus conflicting retries, all-row rollback, lost acknowledgement
  after a visible commit, application scope, and parent fencing at lease expiry.
- The generated test checks the real #241 call through the checked startup and
  production dispatcher with a recording store. The SQLite tests verify the
  actual app-bound store and real transaction boundaries. The PR records the
  combined local result and the exact-head hosted checks separately.

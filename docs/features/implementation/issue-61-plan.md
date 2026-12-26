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

## SQLite intake for checked specializations

Base `3af0534ea8d763e753f923201053b5b16b054ade` on `main`.
The [delivery order](https://github.com/gajo357/dsharplang/issues/101) joins
[ordered recipe generation](https://github.com/gajo357/dsharplang/pull/781),
[frozen candidate bindings](https://github.com/gajo357/dsharplang/pull/782) and
[checked predicate selection](https://github.com/gajo357/dsharplang/pull/783)
to the [existing SQLite admission](https://github.com/gajo357/dsharplang/pull/776).
This slice admits the existing typed targeted `Dispatch` on a specialized
route. It reuses the app-bound SQLite schema, opaque receipt and supported
canonical message and result contracts from the first slice.

1. Bind explicit stable implementation identities supplied by the trusted
   embedding to the exact nominal candidate types in the frozen recipe.
   Reject missing, extra and duplicate implementation bindings before provider
   acquisition. Preserve default-only registration and host readiness checks.
2. Keep selection inside the existing store's new-submission callback, after
   exact retained request lookup. Evaluate the captured frozen predicates in
   order and resolve the selected type to its bound identity. A predicate fault
   is a targeted submission failure for the requested public identity. Capture
   the selection boundary so an admitted commit can drain during host shutdown.
3. Verify the generated typed dispatch through the checked runtime dispatcher,
   plus real SQLite commits, rejected submissions, and replay across changed
   registration. Update the implementation status. Affected code is
   `src/DSharp.Runtime/CheckedApplicationHost.cs`,
   `src/DSharp.Runtime/CheckedTargetedDispatcher.cs` and the selection callback
   in `src/DSharp.Runtime.Sqlite/ActorSqliteTargetedIntake.cs`. Add feature tests
   in `tests/features`, `tests/runtime-features` and `tests/sqlite-features`.

| Slice acceptance | Planned evidence |
| --- | --- |
| Use checked host order and explicit identities | Generated `Dispatch` covers overlapping predicates and fallback with exact checked types. Runtime features reject incomplete or ambiguous bindings before store/provider acquisition. |
| Commit a detached, pinned submission | A real SQLite read on another connection sees the requested and selected identities, canonical payload and contract, detached ancestry and eligible work before the receipt is delivered. |
| Refuse before acceptance | A failing predicate skips later candidates and leaves no submission, invocation or eligibility row. Invalid payloads and targets keep their existing failure boundaries. |
| Recover or reject retained requests | Reopen SQLite after deliberately suppressing the first acknowledgement. A changed recipe cannot reroute exact replay, and conflicting replay cannot evaluate a predicate or create extra work. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, focused tests, documentation validation and
`git diff --check`. Record exact-head hosted trusted checks on the draft.
Use `Refs #61` and `Refs #242`. Selected execution on specialized routes,
public Invoke waiting and subscription delivery remain outside this slice.
No new public syntax, APIs, dependencies or persistence format are required.

### Specialized intake verification

- The pinned .NET SDK 11.0.100 passed bootstrap, locked solution and SQLite
  restore, and the Release solution build with zero warnings or errors.
  Strict TRX validation confirmed nine focused compiler, seven runtime and two
  real SQLite tests. The SQLite restart test uses a separate .NET test process
  and opens the same committed application-bound file there.
- Documentation validation passed across 260 files and 711 local links.
  The local pinned MCR image pull returned `Forbidden`. The draft PR records
  the full checks and separately links the exact-head hosted trusted results.

## SQLite admission for multiple checked targets

Base `fd060cfb8affeea07f04758505c74ce14dc1976c` on `main`. The
[#101 delivery order](https://github.com/gajo357/dsharplang/issues/101),
[#792 declarations](https://github.com/gajo357/dsharplang/pull/792) and
[#793 host registry](https://github.com/gajo357/dsharplang/pull/793) let
[#61](https://github.com/gajo357/dsharplang/issues/61) use several public
routes around one shared provider. Reuse [#776](https://github.com/gajo357/dsharplang/pull/776)
and [#784](https://github.com/gajo357/dsharplang/pull/784) for the real
SQLite transaction and pinned specialization choice.

1. Bind one application-local dispatcher to the complete frozen route set.
   Require one exact typed descriptor per registered target. Reject missing,
   extra, mistyped or ambiguous route bindings before settings, provider or
   store work. Accept distinct input and result contracts and allow repeated
   contract identities only when their canonical definitions agree.
2. Handle one trusted operation ID and one typed request descriptor per
   contextual dispatch. Find retained SQLite requests by stable application
   and submission identity before consulting the current route. For a new
   request, use only the exact bound route and evaluate its frozen predicates
   inside the existing commitment boundary. Retain both contract descriptors,
   detached ancestry and the pinned implementation under the existing schema.
3. Reuse the existing single-route dispatcher and its execution handoff.
   Change internal runtime wiring in `CheckedApplicationHost.cs` and
   `CheckedTargetedDispatcher.cs`. Add generated compiler, runtime and SQLite
   feature files and record tested behavior in implementation status. A
   multi-target worker, public Invoke waits, subscriptions, new syntax and
   changes to persistence format remain outside this admission slice.

| Slice acceptance | Planned evidence |
| --- | --- |
| Require a complete, exact binding before startup work | Runtime tests keep store validation and provider acquisition closed on malformed routes and prove host-local admission before and after readiness. |
| Commit the correct typed route, including a specialization | Generated D# invokes independently typed public routes through one dispatcher. Real SQLite verifies both payloads and requested and selected identities with detached, queued work visible when receipts return. |
| Keep retained retries independent of current routing | Real SQLite tests reopen with a removed route, reconcile a lost acknowledgement without choosing a new actor, and reject a conflicting submission ID across routes. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, focused guarded test runs and `git diff --check`.
Record pinned SDK equivalents and exact-head hosted checks separately. Use
`Refs #61` and keep its broader acceptance open.

### Multiple-target verification

- SDK 11.0.100 passed `bash .github/ai/bootstrap.sh`, locked restore of
  `DSharp.slnx` and `tests/DSharp.Runtime.Sqlite.Tests/DSharp.Runtime.Sqlite.Tests.csproj`,
  and `dotnet build DSharp.slnx --no-restore -c Release -m:1` with zero warnings
  and errors. Local verification used a private source snapshot with
  `UseAppHost=false`.
- The guarded focused runs passed four compiler tests, 16 runtime tests and
  seven SQLite tests with zero skips. The generated fixture checks distinct
  receipts and target-specific specialization. The SQLite test checks three
  committed requests, an uncertain acknowledgement, and a reopen after
  removing one route. A matching replay retains the original invocation,
  while a cross-route submission ID conflict and a new request for the removed
  route are rejected. The initial fixture runs caught a nullable receipt ID
  mismatch and reflected span construction. Both fixes are in the new tests.
- Documentation validation checked 260 files and 725 local links.
  `git diff --check` passed. The draft records the full local and hosted
  checks for the submitted head.

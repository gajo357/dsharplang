# Issue 56: selected-attempt acceptance audit

## Guard observed per-attempt scope reuse, before implementation

Base `86cad38d96d2354d01f23e7cfbfc57a17dc79546`. #56 requires isolated
invocations and release of each attempt's acquired resources. #9 and #51 are
closed. The common scoped executor rejects a reused actor reference, but two
caller-supplied scope acquisitions can currently return the same object. The
second execution can then run and dispose the scope while the first Handle is
still suspended. This is a distinct in-flight isolation gap, not registry or
provider implementation.

Reserve each returned scope by weak reference identity at the common throwing
and observed execution boundaries, before constructing an actor. Reject a
scope already reserved by either path without disposing it on the rejected
path: its original attempt retains cleanup ownership. An accepted attempt still
awaits exactly one scope disposal on success, setup failure, fault or
cancellation. The guard must be thread-safe and must not keep a scope alive.
Distinct objects that compare equal remain distinct. It detects reuse observed
by this loaded runtime; it cannot establish that the first returned scope is
fresh, prevent caller-owned external use or disposal, validate registration,
bind providers, fence a live claim, or cover a separately loaded runtime. It
cannot undo effects that an acquisition callback performs before returning or
detect distinct scope wrappers around the same underlying resource.

Change the common executor in `src/DSharp.Runtime/ScopedAttemptExecutor.cs`;
add runtime feature coverage for both direct paths, concurrent and sequential
duplicate acquisitions, independent equal-valued scopes, setup/fault paths,
and awaited owner cleanup. Add a generated actor host test under
`tests/features/` that proves a duplicate cannot construct or run a second
actor while the original attempt is suspended. Preserve prior tests, verifier,
report guards and exception channels. Update this plan and implementation
status. Run focused and full runtime and compiler checks, bootstrap and the full
repository verifier; attempt trusted exact-base runtime verification. Record
actual results and limitations, publish one draft and leave #56 open.

### Verification for the scope reuse guard

- Before the change, the new controlled runtime test failed because a second
  observed attempt entered disposal on the scope while its first owner was
  suspended. After the change, four focused runtime tests and the separate
  generated-actor host test passed. They exercise duplicate detection across
  throwing and observed paths, pending owner cleanup, an observed setup fault,
  independently equal-valued scopes, and simultaneous reservation. The race
  case passed three additional runs. A rejected duplicate does not dispose the
  original owner's scope; accepted cleanup remains awaited once.
- Bootstrap passed. The full verifier passed documentation (195 files, 475
  links), all 127 automation tests and locked restore. The pinned MCR image
  pull returned `Forbidden` before isolated compiler execution. The base-anchored
  runtime verifier staged the changed runtime and test and restored, but the
  same image pull failed before its baseline container ran; its subsequent
  missing-results error is a consequence of that failed pull. Neither attempt
  is an isolated proof; exact-head hosted trusted checks and pilots are required.
- The unchanged runtime verifier ran 2 baseline and 398 feature tests in an
  exact-source snapshot. The first report was 512,812 bytes and its unchanged
  512,000-byte guard rejected it. Repeating from a shorter fresh source-matched
  archive passed the unchanged guard at 511,220 bytes; all 397 earlier test-name
  occurrences were retained plus the new test. No check or guard was relaxed.
- The unchanged compiler verifier passed 18 baseline and 500 feature tests in
  276/224 partitions (348,536 and 274,373 byte reports), retaining all 499 prior
  test-name occurrences plus the new generated-actor test.

## Bind recorded selection to one internal execution recipe, before implementation

Base `246cf6c1aef3babc95bf618020cc161a1cfb5424`. #56 requires an executor
to consume the recorded selection and never run another candidate. The existing
`ClaimedAttempt` checks a caller-supplied string, but accepts its factory and
handler separately; the [acceptance audit](issue-56-acceptance-audit.md) records
that this does not bind the selected identity to those callbacks. #9 and #51
are closed. Add an opt-in internal immutable recipe lookup that selects from the
claim's recorded identity, with no fallback and without exposing ownership tokens.

1. In `src/DSharp.Runtime/`, bind each identity to its typed decode, scoped
   configuration, fresh-actor factory and Handle callbacks as one immutable
   recipe; snapshot the caller-supplied recipe set and reject duplicate IDs.
   Lookup uses only the claim's recorded selection. Unknown identities fail
   before decoding, scope acquisition or consuming the claim. Preserve existing
   direct seams and their tests.
2. Add runtime feature tests for exact case-sensitive lookup, duplicate and
   unknown identities, mutation after snapshot, concurrent distinct selections,
   one start per claim, cleanup and independent success/fault outcomes. Add a
   generated D# actor host test under `tests/features/` that exercises the
   selected recipe path and checks that the unselected actor does not execute.
3. This is an internal caller-supplied lookup, not #58 application registration,
   validation of the factory-to-identity mapping, proof of factory freshness,
   durable execution, lease fencing or a new public API. Those remain separately
   owned; #56 remains open. Run focused tests, runtime and compiler verification,
   bootstrap and the full repository verifier. Record actual evidence and
   exact-head hosted requirements; preserve existing checks and coverage.

Verification on this slice:

- The focused runtime test passed for case-sensitive selection, duplicate and
  unknown identities, snapshot isolation, independent attempts, decoder/setup/
  cleanup faults, no fallback and awaited release. The focused generated-host
  test executed only the recorded one of two distinct generated actors.
- `bash .github/ai/bootstrap.sh` passed. The repository verifier passed
  documentation (190 files, 470 links) and all 121 automation checks, then the
  pinned MCR image pull returned `Forbidden`; its local isolated stages did not
  run. A separate exact-base runtime verifier staged the candidate but hit the
  same image failure before producing baseline evidence. Exact-head hosted
  trusted verification and failure/clean pilots remain required.
- The full runtime run in the checkout executed 2 baseline and 394 feature
  tests successfully, but its unchanged 512,000-byte report guard rejected the
  517,202-byte feature report. A fresh shorter source snapshot with matching
  candidate runtime and test files passed the unchanged runtime verifier at 2
  baseline and 394 feature tests (506,170 bytes), retaining all 393 prior
  runtime feature identities and adding one. No report guard was changed.
- `bash scripts/verify-compiler.sh` passed 18 compiler and 493 feature tests
  (271/222 partitions; 350,002/278,046 bytes), preserving all 492 prior
  feature test identities and adding one.

## Plan before implementation

Base `6f2cb09acdfb942b6c1202c7671b3ef1d0db6fc8`. #56 asks for a
selected-attempt executor and generated-actor integration. Its #9 and #51
prerequisites are closed, and the existing plan records a sequence of merged
partial slices rather than one current acceptance map. Audit those actual
runtime/compiler tests and internal seams against each issue criterion. This is
an independently scoped evidence review: it does not implement production
registration (#58), durable outcomes (#64), live lease fencing, or close #56.

1. Trace claim, scope, actor construction, Handle, result and cleanup through
   the current internal APIs and generated-host tests. Identify exactly which
   callbacks and adapters are provided by the test host rather than production.
2. Map the three issue criteria to real discovered tests and controlled cases,
   identifying what they demonstrate and what remains unproven. Inspect the
   relevant sources and TRX results rather than treating old status summaries or
   a source file alone as acceptance. Retain all tests and behavior.
3. Add `issue-56-acceptance-audit.md` and update this plan with actual checks;
   no compiler, runtime, API, dependency, workflow or implementation status
   change is in scope. Keep #56 open unless every criterion and boundary is
   independently established; this audit has no closing keyword.
4. Run bootstrap and full verification in the actual Git checkout, guarded
   runtime/SQLite/compiler checks in a fresh short snapshot, and attempt
   exact-base isolated runtime verification. Record results and limitations in
   one unmerged draft.

### Verification

- `bash .github/ai/bootstrap.sh` passed. Full `bash .github/ai/verify.sh` in
  the Git checkout passed documentation (165 files, 382 local links) and all
  77 automation tests. Locked restore passed; the pinned MCR image pull
  returned `Forbidden` before the isolated compiler container started. This is
  not an isolation pass.
- In fresh short snapshot `/tmp/tPB`, `bash scripts/verify-runtime.sh` passed
  2 baseline and 393 feature tests (505,722-byte feature report), including
  the named claim and resource-scope tests. `bash scripts/verify-sqlite.sh`
  passed 1 baseline and 56 feature tests. `bash scripts/verify-compiler.sh`
  passed 18 baseline and 433 feature tests in identity-checked 247/186
  partitions (313,381 and 228,857-byte reports). The guarded compiler TRX
  records all three generated local-isolation, outcome and context-dispatcher
  tests named in the audit as passed. Existing tests, report guards and
  verification were unchanged.
- Base-anchored `node .github/ai/verify-runtime.mjs /tmp/tPB
  /tmp/dsharp442b-isolated-reports`, using the verifier from
  `6f2cb09acdfb942b6c1202c7671b3ef1d0db6fc8`, restored but the pinned MCR
  pull returned `Forbidden` before container start. Hosted exact-head isolated
  verification remains required. #56 remains open.

# Issue #56 — selected actor attempt

## Same-PR runtime pilot repair, before changes

Hosted CI for `c6718dbdd092c5d35d051541d16dfdf2d299b1e4` passed the
clean 393-test runtime run, but the real deliberate-failure pilot failed when
its expected feature TRX was absent. The pilot's detailed archived log could
not be retrieved through the managed file-service network. A local reproduction
ran all 393 real features plus the named intentional failure and produced a
517,525-byte TRX, above the unchanged 512,000-byte guard; this supports a size
diagnosis but does not prove the hosted report size.

First test whether shortening only the runtime test assembly output path
provides enough headroom for the full clean and intentional-failure reports.
Preserve the assembly identity, every existing test, both pilot cases, the
unchanged strict report guard and container isolation. Since the hosted base
verifier uses its own trusted project, any needed path change must be carried by
an exact-base and exact-file-hash anchored migration that fails closed on
unexpected content or symlinks; exercise both accepted and rejected migration
cases. If the shorter path does not provide sufficient headroom, use a
complementary validated partition with unchanged per-report limits instead.
Record local evidence without equating it to hosted proof. Push the repair on
this branch and require exact-head hosted trusted base and proposed checks and
the real failure/clean pilots before readiness.

### Same-PR runtime pilot repair evidence

- The final change shortens only the Release output to `../../r/`; Debug and
  other configurations retain their previous configuration-specific output
  paths. The assembly name, test sources, verifier, strict parser, per-report
  512,000-byte guard and real pilot are unchanged.
- In a fresh short host snapshot, all 393 runtime features passed in a
  505,722-byte report. Adding the pilot's exact deliberate-failure fixture
  yielded 393 passing tests and that one named failure in a 508,069-byte report;
  the unchanged parser accepted it and identified the named failure. The clean
  report's 393 test identities exactly matched the pre-change report. These are
  local results, not the unavailable hosted pilot log or isolated proof.
- The migration applied to a fresh archive of exact base
  `a54fad79136f2a19efcd4952bb77d4ed3d6aa803` and its output matched the
  proposed project byte-for-byte. Ten focused migration, staging and pilot
  tests passed, including modified bytes, symlinks and wrong-base cases. The
  workflow pins the migration code and base; the script pins both project
  hashes and the exact replacement before writing. The historical project
  fixture is frozen separately so future project edits do not rewrite the
  migration test's baseline.
- Bootstrap, documentation (139 files, 318 links), all 77 automation tests and
  SQLite 1 + 56 passed. Compiler passed 18 baseline and 422 features in guarded
  303,535/225,173-byte reports using the same Release output path before the
  non-Release condition was added; MSBuild confirmed the final Release path is
  identical and Debug retains its old path. Full and exact-base isolated
  runtime verification restored, but the pinned MCR pull returned `Forbidden`
  before container start. Exact-head hosted checks remain required.

## Observed decoder faults, before implementation

Base: `a54fad79136f2a19efcd4952bb77d4ed3d6aa803`. The selected-claim
observation entry points retain scope, factory, Handle and cleanup faults, but
their decoder runs before observation and throws directly. Capture a decoder
exception as the existing internal setup observation so an executor consumer can
distinguish it from a declared result and Handle fault. No scope, actor or Handle
may run after decode fails. Preserve the selected-identity check before decode,
single-use consumption even after a decoder fault, synchronous rejection of a
wrong selection or reused claim, and the existing throwing `Run` behavior. This
does not define a public fault, codec or malformed-payload policy; #64 owns
durable outcome handling and #58 owns registration and binding.

Change only `src/DSharp.Runtime/ClaimedAttempt.cs`, add a separate
`tests/runtime-features/` test, and update this plan and implementation status.
Use actual volatile claims to cover all three observation entry points, exact
exception identity, no work after failure, mismatch not consuming the claim,
and retry after failure being rejected. Preserve existing tests. Run focused,
runtime, SQLite, compiler, bootstrap and full checks, plus exact-base isolated
runtime verification, and record actual results before opening one draft.

### Verification for observed decoder faults

- The focused decoder, claim, context and observation regressions passed (four
  discovered tests). The new test covers each observed entry point, exact fault
  identity, rejection of a wrong selection without consumption, single use after
  decoder failure, and absence of acquisition, actor construction or Handle.
- Bootstrap and documentation passed (139 files, 318 links). Full verification
  passed all 74 automation tests, then its pinned compiler image pull returned
  `Forbidden` before container start. SQLite passed 1 baseline and 56 features.
- Runtime ran 2 baseline and 393 feature tests successfully, but the unchanged
  512,000-byte guard rejected the 515,154-byte local feature report in a fresh
  short snapshot. Compiler passed 18 baseline and 422 features in two guarded
  reports of 303,535 and 225,173 bytes. No guard or existing test was changed.
- The exact-base isolated runtime verifier initially encountered a transient
  NuGet restore failure; retry restored successfully. Two attempts to pull the
  pinned SDK image then returned HTTP 503 before container start. No local
  isolated success or failure/clean pilot is claimed; exact-head hosted proof is
  required.

## Selected-claim locals across suspension

Base: `e4b2a7b912da03ed68469d56031777c60ac57208`. Issue #56 asks
for concurrent generated Handles with isolated locals. Existing owned-resource
coverage suspends before assigning its local; test a value derived from each
input *before* an awaited dependency and used after resumption instead.
Use two real volatile claims, distinct generated actors and owned resources,
controlled out-of-order completion, and awaited cleanup. Keep the dependency
and resource binding in the test host; this does not claim production hosting,
lease fencing, or durable completion. Add a separate feature test without
changing existing tests. Run focused, bootstrap, documentation, automation,
runtime, SQLite and guarded compiler checks, and attempt exact-base isolated
compiler verification; record actual limitations before opening one draft.

### Verification for suspended locals

- The focused generated-host test passed. Two selected volatile claims retain
  distinct input-derived locals across independently suspended dependency calls,
  resume in reverse order, and await exactly-once cleanup; a partial setup
  failure also awaits release without constructing another actor.
- Bootstrap and documentation passed (139 files, 318 links); automation passed
  all 74 tests. SQLite passed 1 baseline and 56 feature tests. Compiler passed
  18 baseline and 422 features in complementary guarded reports of 303,535
  and 225,173 bytes.
- Runtime executed 2 baseline and 392 features successfully, but the unchanged
  512,000-byte report guard rejected the local 513,876-byte feature report even
  in a short snapshot. This slice changes no runtime files; the preceding #415
  exact-head hosted runtime verifier and failure/clean pilot passed for the same
  suite. New exact-head hosted verification is required.
- Full and exact-base isolated compiler verification restored, but the pinned
  MCR image pull returned `Forbidden` before a container started. No local
  isolated success is claimed.

## Next slice: generated actors with context-bound dispatchers, before implementation

Base: `6c6960391ad2dfc8286c02f7bdc1b8974924a428`. #56 requires generated
actors in isolated attempts and an invocation context. Prior slices separately
tested generated actor dispatch and forwarding selected-claim context. Add a
host-only compiler feature test joining those paths: compile D# caller/target
actors; execute two generated caller instances through separate real volatile
claims and owned scopes; construct one controlled dispatcher substitute per
attempt from that claim's context. Suspend both dispatcher calls and releases,
then prove exact identities, messages, results, distinct instances and awaited
cleanup without cross-attempt interference. Check one fault path independently.

Add one new `tests/features/` test and update this plan and implementation
status. No runtime or compiler behavior, existing tests, verifiers, guards or
dependencies change. This is integration evidence for #56 AC1–3, not production
registration, durable dispatch, waiting, lease fencing or completion. Run the
focused test, runtime and SQLite regressions, bootstrap/full and compiler
checks, plus exact-base isolated compiler verification. Record actual results
and leave one partial draft unmerged.

### Verification for generated context-bound dispatch

- The focused generated-D# host test passed. It executes separate selected
  claims and generated actors with distinct test dispatchers, independently
  suspended results, a controlled fault and awaited cleanup.
- Runtime executed 2 baseline and 392 feature tests successfully, but its
  unchanged report guard rejected the 513,092-byte local feature report.
  This slice changes no runtime files; the prior exact-head hosted runtime
  verifier and failure/clean pilot passed for the same runtime suite. New
  exact-head hosted checks are still required.
- SQLite passed 1 baseline and 56 features. Compiler passed 18 baseline and
  421 features in guarded reports of 301,814 and 224,807 bytes. Bootstrap,
  documentation checks (139 files, 318 links) and all 74 automation tests
  passed. Full and exact-base isolated compiler attempts restored but the
  pinned MCR image pull returned `Forbidden` before container start. No local
  isolated success is claimed.

## Next slice: forward selected attempt identity, before implementation

Base: `7be9bbb90fc86a60279bec7e843dfdb9e3bff2e4`. #56's executor input
includes the invocation context. The current selected-claim wrapper validates
the attempt identity but discards it before scope and actor construction, so a
host cannot bind per-attempt context to a scoped dispatcher from this seam.
Capture an internal immutable snapshot of the already-validated application,
invocation, attempt, selected implementation and existing parent identifiers.
Add an opt-in observed owned-scope path that forwards the same snapshot to the
scope configuration and actor factory, retaining exact-selection and single-use
checks. Do not expose the ownership token, claim validity/fencing, persist
anything, select a provider, define a public protocol or implement a host.
Existing execution paths remain unchanged.

Update the claimed-attempt seam and add an internal identity type and a new
runtime feature test, plus this plan and implementation status. Map #56's
invocation-context input and isolation requirements to two actual volatile
claims with distinct identities and parent relationships: use barriers to show
both configured scopes/actors receive their own immutable context during
overlapping attempts, cleanup is awaited, selection mismatch does not run a
callback, and reuse is rejected. Preserve all existing tests and trusted
guards; run focused, runtime/SQLite, bootstrap/full and compiler checks, plus
an exact-base isolated runtime attempt. Record results and leave one partial
draft unmerged.

### Verification for selected attempt identity

- The new context test and four existing claim/observation tests passed. The
  runtime verifier executed 2 baseline and 392 feature tests successfully,
  but the unchanged 512,000-byte guard rejected the 513,092-byte local feature
  report. A hosted-root substitution gives a 509,172-byte size estimate, not
  an isolated or hosted result.
- A host-only intentional-failure run executed 392 passing tests and the named
  failure; its 515,459-byte report also exceeded the guard. The same root-only
  substitution gives 511,519 bytes. This is not a real failure/clean proof;
  exact-head hosted trusted checks are required before readiness.
- SQLite passed 1 baseline and 56 features. Compiler passed 18 baseline and
  420 features in guarded reports of 300,589 and 224,807 bytes. Bootstrap,
  documentation checks (139 files, 318 links) and all 74 automation tests
  passed. Full and exact-base isolated runtime verification restored, but the
  pinned MCR image pull returned `Forbidden` before container start. No local
  isolated proof is claimed.

## Next slice: retain owned-scope setup and cleanup faults, before implementation

Base: `7245b548dca26d6f67da29dd5b703f62b7ba555d`. The merged observed
executor retains separate setup and cleanup exceptions after it acquires a
scope, but `AttemptResourceScope.CreateAsync` disposes internally when a later
resource acquisition fails. If that cleanup also fails, the existing throwing
factory surfaces only cleanup. Add an internal opt-in observed owned-scope
creation/execution path that retains both original exception objects, awaits
all acquired-resource cleanup, and never constructs an actor or runs Handle
after setup failure. Keep all existing throwing paths and public contracts
unchanged; this does not add provider selection, durable completion, lease
fencing or production hosting.

Update the internal resource scope, observed executor and selected-claim seam;
add a runtime feature test and update this plan and implementation status.
AC1 maps to real selected claims, partial resource acquisition, reverse-order
awaited cleanup and no actor/Handle on setup failure. AC2 maps to preserved
setup and cleanup faults, cancellation and ordinary typed results. Include
successful setup and Handle failure with cleanup failure so this path composes
with existing observation. Preserve all existing tests, guards and trusted
verification; run focused, runtime and SQLite checks, bootstrap/full and
compiler verification plus exact-base isolated runtime attempt. Record actual
results and leave one partial draft unmerged.

### Verification for observed owned-scope setup

- The focused new test and four existing claim/scope regressions passed.
  Runtime verification passed 2 baseline and 391 features; its unchanged
  guard accepted a 511,870-byte feature report in the short host snapshot.
  SQLite passed 1 baseline and 56 features.
- A host-only deliberate-failure run had 391 passes and the named failure,
  but its 514,237-byte report exceeded the unchanged 512,000-byte guard.
  Substituting the hosted `/w` root for the local root in a size-only
  calculation yields 510,307 bytes; that estimate is not isolated or hosted
  proof, and the actual exact-head failure/clean pilot is required.
- Compiler verification passed 18 baseline and 420 features in two guarded
  reports of 300,589 and 224,807 bytes. Bootstrap, documentation checks for
  139 files and 318 links, and all 74 automation tests passed. Full and
  exact-base isolated runtime attempts restored but the pinned MCR pull
  returned `Forbidden` before container start. No local isolated proof is
  claimed.

## Next slice: observe actual generated result shapes, before implementation

Base: `f1b26f3ddb2ca67b217357405fa5b540676cce3b`. The merged observed
execution seam has only host-defined Unit-like and business-error values. Test
the real generated D# Unit and Result error shapes through separate selected
volatile claims, generated actor instances and observed scoped execution. Use
controlled asynchronous cleanup and an actual generated actor whose dependency
throws to show a thrown Handle fault and cleanup fault remain separate. The
fixture is an integration host, not production registration, durable completion,
live fencing or a public outcome contract. #56 remains open.

Add a new compiler feature test and update this plan and implementation status;
preserve existing tests, dependencies, guard limits and trusted verification.
Map AC2 to executed generated values and phase faults, and AC1 to selected
claims, one actor and Handle per attempt and awaited test-scope cleanup. Run
the focused test, runtime and SQLite regressions, bootstrap/full verification,
compiler regression and exact-base isolated compiler attempt. Record actual
results and leave one partial draft unmerged.

### Verification for generated observed outcomes

- The focused generated-actor test passed. It executes actual generated Unit,
  business Result.Error and faulting Handle paths through separate selected
  volatile claims and observes independent asynchronous cleanup and faults.
- Runtime verification passed 2 baseline and 390 feature tests, with the
  unchanged report guard accepting 510,720 bytes. SQLite passed 1 baseline and
  56 features. Compiler verification passed 18 baseline and 420 features across
  two guarded reports of 300,589 and 224,807 bytes.
- Bootstrap, documentation checks (139 files, 318 links) and all 70 automation
  tests passed. An archive-only first full-verifier run failed five automation
  checks because the archive had no Git metadata; the real checkout rerun
  passed. A first checkout restore hit a read-only NuGet cache; a narrow cache
  write grant allowed the unchanged verifier to restore. Full and exact-base
  isolated compiler verification then encountered the pinned MCR image pull
  `Forbidden` before container start. No local isolated proof is claimed;
  hosted exact-head checks remain necessary.

### Same-PR report-size repair, before changes

Hosted CI #559 ran all 420 compiler features with the trusted base verifier,
but the single raw feature report exceeded the unchanged 512,000-byte guard.
Shorten the identifier of the new test only, preserving its entire body and
assertions, to reduce repeated test metadata in the report. Keep all existing
tests, output depth, checks, guards and trusted harness unchanged. Run the
renamed feature test and require the exact updated head's hosted base, failure
and clean proofs before readiness; if still oversized, a guarded complementary
partition repair remains necessary.

The renamed feature test passed locally. The hosted exact-head report is the
authoritative size and trusted-verification result; no local projection is
claimed as proof.

Hosted CI #560 again rejected the single report after 420 tests passed, so
restore the descriptive test identifiers. Split only the isolated compiler
feature run into the existing complementary A–M and remaining-name filters.
Each raw report retains the same 512,000-byte guard and strict parser; require
both, validate partition membership and disjoint IDs with the existing trusted
checker, and preserve all container restrictions, baseline and pilot scenarios.
The pilot supplies a passing anchor in the first partition; its pre-existing
isolation test expects the resulting two features while retaining its failure,
build-failure, zero-test and source-isolation assertions. The exact base and
both verifier versions are hash-pinned for a one-time migration. Historical
verifier/fixture snapshots are pinned to their original base hashes so existing
migration checks still exercise their original bytes. Reject unexpected files,
altered snapshots and symlinks before writing. No existing feature tests change.

An independent unpartitioned run passed all 420 features; its 523,922-byte
report was oversized and used only for local identity comparison. Its 420 IDs
exactly matched the 420 distinct IDs in both passing, guarded reports of
300,589 and 224,807 bytes. The exact-base migration applied to a fresh archive;
13 historical migration and partition-check tests passed there. Focused
candidate migration, pilot and evidence-rejection tests passed, and the full
candidate automation suite passed all 74 checks with documentation validation
(139 files, 318 links). Bootstrap passed. Local isolated verification restored
but the pinned MCR image pull returned `Forbidden` before container start.
Require actual exact-head hosted trusted-base and proposed checks, compiler
failure/clean pilots and runtime failure/clean pilot before readiness.

Issue: https://github.com/gajo357/dsharplang/issues/56
Base: `87fe5468b70d2020b4fab86be08aa217ead50782`.

## Scoped first slice

#9 runtime setup and #51 checked actor declarations are closed. No open #56
branch or PR exists. Add an internal, host-facing execution primitive that
accepts exactly one already-selected actor factory and a caller-supplied async
resource-scope acquisition. Once acquired, construct one actor and await one
typed Handle callback, then await scope disposal on every exit. Return the
handler's value unchanged; propagate its fault/cancellation, except that a
cleanup fault supersedes it. Failed acquisition has no acquired scope to
dispose. This is a provisional internal seam, not a public protocol, durable
claim, selection, registry, dispatcher, restart or production-host contract.
The caller owns selection and must provide a factory that creates a fresh actor
per attempt; the primitive neither chooses a fallback nor certifies a factory.

Add `src/DSharp.Runtime/ScopedAttemptExecutor.cs` and a new runtime feature test
under `tests/runtime-features/`. Update implementation status and this plan.
No dependencies, existing tests, verifier, codec or compiler changes. The
runtime test project output path was subsequently shortened for the CI repair
recorded below; its assembly identity and test selection remain unchanged.

## Acceptance mapping and verification

- AC1: two interleaved attempts each call their own selected factory and Handle
  once, keep actor/scope/message state independent, and release each acquired
  scope once. An incomplete Handle and incomplete async cleanup remain pending.
- AC2: preserve typed values, Unit-like and business-error values; preserve a
  thrown fault or cancellation, with cleanup faults taking precedence. A failed
  acquisition releases nothing; a factory or Handle failure releases its scope.
- AC3: deterministic barriers prove concurrent independent attempts and no
  synchronous blocking. Generated D# actor integration, actual registry/resource
  binding, claimed invocation and production execution remain unimplemented;
  #56 stays open until those are demonstrated.

Run focused runtime tests, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-runtime.sh` and
`bash scripts/verify-compiler.sh`; record exact results and hosted proof. Preserve
all existing tests, 512,000-byte report guards, pinned images and trusted
failure/clean verification. Use fresh short snapshots if report paths need it.

## Evidence for this slice

- The focused executor test passed. The complete runtime verifier passed 2
  baseline and 387 feature tests in a fresh short snapshot; its unchanged
  report guard accepted the 497,625-byte feature report.
- The SQLite regression verifier passed 1 baseline and 56 feature tests. The
  compiler verifier passed 18 baseline and 416 feature tests in two disjoint
  partitions; the unchanged report guard accepted 293,192 and 220,695 bytes.
- Bootstrap passed, followed by documentation checks for 139 files and 318
  links and all 66 automation tests. Full isolated verification restored but
  could not start its compiler container because the pinned MCR image pull
  returned `Forbidden`. An independent run of the exact-base trusted runtime
  verifier likewise restored and staged the candidate but could not start its
  container for the same reason. These attempts do not establish an isolated
  clean or rejection proof; exact-head hosted trusted checks remain necessary.

## CI report-path repair

Hosted CI #542 passed the clean runtime run but its intentional-failure pilot
could not retrieve the feature report. A host reproduction using the same
assembly-path length produced a 513,160-byte report with 387 passing tests and
the one intentional failure, exceeding the existing 512,000-byte limit. Shorten
only the runtime test assembly output path; keep the assembly name, every test,
the report-size guard, and the verifier and pilot unchanged. The base verifier
continues to use its own trusted project. Re-run both clean and deliberate-fail
cases and require the exact-head hosted failure and clean pilot before readiness.
In a fresh short host snapshot, the shortened project output passed the runtime
verifier (2 baseline and 387 features). With the pilot fixture added, all 387
regular tests passed and the named intentional test failed; its 509,280-byte
report was accepted by the unchanged parser. Removing the fixture restored 387
passing tests with a 506,913-byte report. This host simulation does not replace
the hosted isolated pilot.

## Next slice: an exact selected claim, before implementation

Base: `c7d5d1d0a873b3525fd08e4bf5ac7c903858a96b`. The first scoped
executor is merged. Extend #56 with an internal, single-use wrapper over an
already-successful volatile claim snapshot: reject failed or incomplete claims,
require the caller-supplied implementation identity to match the recorded one
ordinally before decoding or acquiring a scope, and pass the claimed record to
one caller-supplied decoder and the existing scoped executor. Do not search for
or fall back to another implementation. The wrapper is single-use in one
process, including after decode or execution failure; a mismatch does not
consume it. It does not revalidate a lease, prevent a copied claim from being
used elsewhere, select or authorize an implementation, encode/decode a public
wire format, run a queue, or persist completion. Those remain host/durability
work. The caller still provides the fresh factory, binding and decoder.

Affected files: a new internal runtime source file, a new runtime feature test,
this plan, and implementation status. Preserve existing tests and all guards.
Use real `VolatileTargetedStore` accept/claim operations to prove an applied
claim carries the exact selected implementation and payload, two distinct
attempt wrappers isolate pending results and scopes, mismatched selection fails
before callbacks and permits a correct retry, and failed claims, reuse and
concurrent calls do not invoke another factory or handler. Exercise decoder
failure and confirm the single-use/cleanup boundary. This advances the selected
claim portion of AC1/AC2; actual generated D# actors, resource binding, durable
ownership/fencing and integration host evidence remain open under #56.

Run focused tests, runtime and SQLite verifiers, bootstrap/full verification and
compiler regression; use the unchanged guards and exact-base trusted runtime
failure/clean pilot. Record real results and leave one draft unmerged.

### Verification for the claimed-attempt slice

- The focused claim test passed. In a fresh short snapshot, the runtime verifier
  passed 2 baseline and 388 feature tests; its unchanged guard accepted a
  508,153-byte feature report. An additional host simulation with the named
  deliberate failure produced a 510,520-byte report and 388 passing tests; the
  unchanged parser identified the expected failure. This is not isolated proof.
- The SQLite verifier passed 1 baseline and 56 feature tests. The compiler
  verifier passed 18 baseline and 416 features in two disjoint partitions;
  unchanged report guards accepted 296,944 and 223,615 bytes.
- Bootstrap, documentation checks (139 files, 318 links), and all 66 automation
  tests passed. Full isolated verification restored but its pinned MCR image
  pull returned `Forbidden` before the compiler container started. An attempt
  with the exact-base trusted runtime verifier also restored and staged the
  candidate but hit the same image-pull denial. Hosted exact-head base and
  failure/clean verification is required; no isolated success is claimed here.

## Next slice: generated actor-body integration, before implementation

Base: `a3c51f7cd70aff06ef9ee227879f9e6de2fafa1f`. The scoped
executor and single-use claim-snapshot seam are merged. Add a new compiler
feature test that compiles a D# actor with a declared asynchronous resource,
then runs the generated internal Handle body through the merged runtime seams
in a host-only test process. Bind two distinct generated resources to controlled
substitute dependencies, claim two distinct volatile invocations, suspend both
handles, and prove independent messages, completion and awaited cleanup. The
failure case must preserve the thrown fault while still releasing its resource.

The compiler currently lowers Handle to an internal static body; a test-only
per-attempt holder supplies the resource. This is not a generated actor instance
or a production host, registry, live-lease fence, public API, completion commit
or proof of durable execution. Do not expose direct actor construction to D#.
Use the existing `DSR` test-friend assembly solely for this host fixture; change
no existing tests, compiler/runtime source, project/dependency or verifier files.
Update this plan and implementation status with exact tested behavior.

Acceptance evidence: compile the actual D# source; construct separate generated
resources and messages from real claims; invoke the generated Handle once per
attempt; hold the handles and releases independently; check result, fault and
cleanup. #56 remains open for real actor instances, scoped binding/selection,
ownership fencing and production host integration. Run the focused feature,
bootstrap/full and compiler checks, plus the applicable runtime checks. Retain
the report guards and record any local isolation limitation and hosted evidence.

### Verification for generated actor-body integration

- The focused generated-body test passed. The runtime verifier passed 2
  baseline and 388 feature tests; its unchanged feature-report guard accepted
  508,153 bytes.
- Bootstrap, documentation checks (139 files, 318 links) and 66 automation
  tests passed. The compiler verifier passed 18 baseline and 417 features in
  two disjoint partitions; unchanged report guards accepted 298,148 and 223,615
  bytes.
- An unpartitioned host run passed all 417 compiler features but its 513,609-byte
  report exceeded the unchanged 512,000-byte guard. Substituting both host
  assembly-path spellings with the shorter hosted-path spellings gives a
  size-only estimate of 511,107 bytes, not a hosted run or isolated proof;
  timestamp and environment differences may change the actual report. Hosted
  exact-head verification is necessary to resolve this tight margin.
- Full and exact-base isolated compiler attempts restored, but the pinned MCR
  image pull returned `Forbidden` before either container started. No isolated
  clean or failure proof is claimed locally.

## Next slice: internal generated actor instances, before implementation

Base: `77835086a216aee22fc42c6aeab0061db7cccb5e`. The previous
integration proves static generated Handle bodies with test-only holders, but
#56 explicitly requires a fresh actor instance per attempt. Emit a private-to-
generated-code instance wrapper for each already-checked actor. Its constructor
stores the declared borrowed dependencies and, where required, the scoped
dispatcher. Its internal Handle method forwards one message and those exact
dependencies to the existing internal generated Handle body. The executor's
caller constructs a new instance per attempt; this change does not expose D#
actor construction, change route selection or public runtime APIs, register
actors, acquire/release resources, fence claims, or implement a production host.

Edit the compiler emitter and add a new compiler feature test, plus this plan
and implementation status. Preserve the old static bodies and all existing
tests and behavior. The test must compile real D# actors, instantiate two
distinct generated wrappers using separate async resource dependencies in a
host-only test, and execute them through the merged claim/scope seams. Prove
independent suspended calls, exact values/faults and awaited scope cleanup;
also cover a no-dependency actor and a dispatcher-bearing actor without exposing
application-level direct calls. Exercise real generated code, not text alone.
Actual host registration, lifecycle/fencing and full #56 acceptance remain open.

Run focused tests, bootstrap/full verifier, runtime and compiler regression;
retain all guards, trusted verification and existing tests. Record exact results
and leave one partial draft unmerged.

### Verification for generated actor instances

- The new generated-instance host test and seven existing actor regressions
  passed. The test exercises distinct actual generated wrappers and resources
  through volatile claims, plus no-dependency and scoped-dispatcher actors.
- The runtime verifier passed 2 baseline and 388 feature tests; the unchanged
  feature-report guard accepted 508,153 bytes. The compiler verifier passed 18
  baseline and 418 features in two disjoint guarded partitions (299,364 and
  223,615 bytes). Bootstrap, documentation checks for 139 files and 318 links,
  and all 66 automation tests passed.
- Full and exact-base isolated compiler attempts restored but could not start
  their pinned containers because the MCR pull returned `Forbidden`. Hosted
  exact-head verification is required; no local isolated proof is claimed.
  The single-report compiler verifier was close to its unchanged size limit in
  the previous slice, so its actual hosted result needs particular attention.

### Same-PR compiler report repair plan

Hosted CI #550 ran all 418 compiler features successfully, but the exact-base
isolated verifier rejected the single feature report as unsafe/oversized under
the unchanged 512,000-byte cap. Keep the five-level isolated output layout and
shorten only that test assembly's name, preserving test contents, discovery,
image, container restrictions, raw-report validation and rejection pilots.
Apply the same one-line verifier change to the temporary trusted checkout only
for base `77835086a216aee22fc42c6aeab0061db7cccb5e`, after checking exact
trusted and candidate hashes and rejecting symlinks. Test the migration's exact
projection, no-op for other bases and fail-closed behavior; retain historical
migration fixtures, all checks and existing tests. Rerun host tests and require
the exact updated head's hosted base, proposed and failure/clean proof.

## Next slice: owned attempt resource scope, before implementation

Base: `3f87831aa922883abc8f752eb59d90a84748e21c`. The executor accepts a
caller-supplied scope, but it does not yet provide a way to acquire several
resources and clean up the ones already acquired if a later acquisition fails.
Add an internal attempt-owned asynchronous scope: an explicit setup callback
acquires resources with caller-supplied acquisition and release functions;
successful acquisitions are released in reverse order on setup failure,
cancellation, or disposal. Attempt all releases even if one faults, and make
concurrent disposal await one shared cleanup. A scope cannot acquire after setup
completes or disposal begins. Integrate it through the existing executor's scope
callback; do not change public APIs, infer resource registration, instantiate a
production host, or claim live ownership fencing or durability.

Change only new internal runtime source, a new runtime feature test, this plan,
and implementation status. Preserve existing tests and guards. Test real
asynchronous suspension, two independently acquired resources, LIFO cleanup
after normal/faulted Handle, partial acquisition failure and cancellation,
duplicate ownership rejection, release failures, and repeated/concurrent
disposal. Verify that the executor waits for scope cleanup and does not create
an actor when setup fails. Generated-resource binding and production host
integration remain open; #56 is partial. Run focused, runtime and SQLite checks,
bootstrap/full and compiler regression, and the exact-base trusted runtime
verifier; record actual evidence and leave one draft unmerged.

### Verification for owned attempt resources

- The focused scope test passed. The runtime verifier passed 2 baseline and
  389 feature tests; the unchanged guard accepted a 509,438-byte feature report.
  A host-only deliberate-failure simulation preserved the named failure and
  389 passing tests in a 511,805-byte report accepted by the unchanged parser;
  this does not establish isolated failure/clean proof.
- The SQLite verifier passed 1 baseline and 56 feature tests. The compiler
  verifier passed 18 baseline and 418 features in two disjoint partitions;
  unchanged report guards accepted 299,364 and 223,615 bytes. Bootstrap,
  documentation checks (139 files, 318 links) and 70 automation tests passed.
- Full and exact-base isolated runtime attempts restored but the pinned MCR pull
  returned `Forbidden` before containers started. Hosted exact-head base and
  failure/clean verification remains required; no isolated success is claimed.

## Next slice: generated resources in the owned scope, before implementation

Base: `a183595cd0fb81517b6e51e9fd1adc5fd43cc3c6`. The generated actor
instance, claimed-attempt and owned-resource scopes are merged separately.
Add a new compiler feature test that compiles an actual D# actor and resource,
and connects them to the merged owned scope through host-supplied adapters.
Use two real volatile claims and separate generated actor/resource instances;
suspend their Handles and asynchronous releases independently. Prove exact
messages, results and faults and one cleanup each. Also make a later binding
fail after one generated resource was acquired, prove its release is awaited,
and prove no actor was constructed. Do not modify existing tests, runtime or
compiler code, project files, dependencies or trusted verification.

This closes a concrete integration-evidence gap, not #56: the adapters remain
test-host code. Registry-based binding, live fencing, production hosting and
durable execution remain separate and unimplemented. Run focused integration,
runtime and compiler regressions, bootstrap/full verification and an exact-base
isolated compiler attempt; retain guards and record actual results. Leave one
partial draft unmerged.

### Verification for generated resources in the owned scope

- The focused generated-resource integration passed. The runtime verifier
  passed 2 baseline and 389 features, with the unchanged guard accepting a
  509,438-byte feature report.
- The compiler verifier passed 18 baseline and 419 features in two disjoint
  guarded partitions (299,364 and 224,807 bytes). Bootstrap, documentation
  checks for 139 files and 318 links, and all 70 automation tests passed.
- Full and exact-base isolated compiler attempts restored but the pinned MCR
  image pull returned `Forbidden` before container start. No local isolated
  proof is claimed; exact-head hosted base and failure/clean checks are required.

## Next slice: retain attempt result and phase failures, before implementation

Base: `e73a0fe6992f436b536e6f128416cc2cafb2b349`. The existing scoped
executor forwards the typed result or throws, and cleanup failure can replace a
Handle exception. Add an internal observed execution path that retains a
completed typed value independently from setup, Handle and cleanup exceptions.
It must await cleanup, invoke Handle at most once, and preserve exception
objects including cancellation rather than infer retry, business outcome,
durability or public error spelling. A completed business-error value remains a
value. Keep the existing throwing path unchanged and allow a selected claim to
use the observed path with the same exact-selection and single-use checks.
Selection and decoding remain pre-execution operations and may throw directly;
the observation covers scope/actor setup, Handle and cleanup only.

Change the internal scoped executor/claim seam, add one internal observation
type and a new runtime feature test, plus this plan and implementation status.
Preserve all existing tests, public APIs, verifiers and report limits. Test
Unit-like and business-error values, setup/Handle/cancellation/cleanup failures,
combined Handle and cleanup failures, exact exception identity and no result
erasure, single Handle execution and awaited cleanup. Live-lease fencing,
provider registration, public outcome encoding and production hosting remain
open under #56 and its dependent issues. Run focused, runtime/SQLite, bootstrap,
full and compiler checks plus exact-base trusted runtime verification; record
actual results and leave one partial draft unmerged.

### Verification for observed attempt outcomes

- The new observation test and three existing claim/scope tests passed. The
  runtime verifier passed 2 baseline and 390 feature tests; its unchanged guard
  accepted the 510,720-byte feature report.
- A host-only deliberate-failure run had 390 passes and the named failure but
  produced a 513,087-byte report, which the unchanged 512,000-byte guard
  rejected. Substituting the shorter hosted root in a size-only calculation
  gives 509,167 bytes. This estimate is not an isolated run or hosted proof;
  exact-head hosted failure/clean evidence is necessary.
- The SQLite verifier passed 1 baseline and 56 features. The compiler verifier
  passed 18 baseline and 419 features in two guarded partitions (299,364 and
  224,807 bytes). Bootstrap, documentation checks for 139 files and 318 links,
  and all 70 automation tests passed.
- Full and exact-base isolated runtime attempts restored but the pinned MCR
  pull returned `Forbidden` before container start. No local isolated success
  is claimed.

The migration validates the full verifier and historical output-migration test
fixture on both sides before writing either; the fixture change only projects
away this later assembly-name line when exercising the older pinned migration.
Against a fresh archive of the exact base, both migrated files matched their
reviewed counterparts and both historical migration suites passed. New tests
reject changed trusted or candidate files and symlinked paths without partial
writes, and confirm no change on other bases. Eight focused actor tests passed
with the shortened assembly layout. Bootstrap, documentation checks (139 files,
318 links), and 70 automation tests passed. The migrated exact-base harness also
passed all 66 original automation tests in a disposable committed snapshot.
Full isolated verification restored
but the local pinned MCR pull again returned `Forbidden` before container start;
the exact-head hosted checks remain required.

## Next slice: reject actor instance reuse in a catalog, before implementation

Base: `739fa84c681ad077631c1005636304fc49847c38`. #56 requires a fresh actor
per attempt; the new catalog still accepts the same caller-supplied instance
for multiple claims. Give each catalog a weak, reference-identity set of actors
it has started. Atomically reject a repeated instance before Handle and report
it as setup failure while still awaiting acquired-resource cleanup. The set must
not extend actor lifetime, and one catalog must reject reuse across recipes,
including concurrent starts and after a prior attempt completes. Preserve all
existing entry points and tests.

This is a bounded misuse guard: it cannot prove that an object was newly
constructed before its first use, prevent use outside this catalog, coordinate
other catalogs, validate the identity-to-factory mapping, freeze callbacks or
fence a claim. Production registry, binding and durable ownership remain with
#58 and #64. No public API or policy is adopted.

Affected files: `src/DSharp.Runtime/AttemptExecutionCatalog.cs`, a new
`tests/runtime-features/AttemptCatalogFreshnessTests.cs`,
`tests/features/AttemptCatalogFreshnessActorTests.cs`, this plan and the
implementation status. Verify separate and concurrent repeated identities,
independent actors, cross-recipe behavior, cleanup and exception attribution;
keep checks, verifier, existing coverage and the report-size guard unchanged.
Run focused and full runtime tests, bootstrap, `.github/ai/verify.sh`,
`scripts/verify-compiler.sh` and the trusted exact-base runtime verifier;
record command results and any isolation limits before opening one draft.

### Verification for the catalog reuse guard

- Focused runtime tests passed (2) and the generated-actor integration passed (1).
  They exercise cross-recipe reuse while an attempt is suspended, reuse after
  completion, distinct actors, setup-failure attribution and awaited cleanup.
- Bootstrap passed; documentation checks passed (190 files, 470 links) and all
  121 automation checks passed. The full local isolated verifier and an
  exact-base runtime verification attempt staged and restored successfully but
  the pinned MCR image pull returned `Forbidden` before container startup.
- The compiler verifier passed 18 baseline and 494 feature tests (272/222);
  all 493 prior feature identities were retained plus one new test.
- In the checkout all 2 baseline and 395 runtime feature tests passed, but the
  unchanged 512,000-byte guard rejected the 518,512-byte feature report. The
  unchanged verifier passed 2+395 from a shorter source snapshot with matching
  changed runtime/test inputs; its feature report was 507,452 bytes and retained
  all 394 prior feature identities plus one. This does not replace the exact-head
  hosted trusted base and real failure/clean verification.

## Next slice: guard catalog executions across result types, before implementation

Base: `94b81ee28888556996b2b6a3c9352d2b08a3eea4`. #56 requires one fresh
actor per attempt. The existing weak identity guard is owned by each catalog;
two catalogs, including catalogs with different result types, can therefore
run the same actor concurrently. Share one thread-safe weak reference-identity
set among catalogs in this loaded runtime. Reserve the actor before Handle;
reject an already reserved reference as setup failure and await scope cleanup.
Do not retain actors through the set. Distinct objects must remain independent,
even if their value equality says otherwise.

This narrows a real cross-catalog isolation gap. It does not prove that the
first object returned by a factory was newly constructed, track calls outside
these catalogs or across separately loaded runtime assemblies, validate recipe
mapping, freeze callbacks, implement #58 registry binding or fence live claims.
No public contract changes. Preserve existing tests and direct executor seams.

Change `src/DSharp.Runtime/AttemptExecutionCatalog.cs`; add feature tests under
`tests/runtime-features/` and `tests/features/` for simultaneous reservations
through catalogs of different result types, independent equal-valued objects,
rejection after completion, awaited cleanup and generated actor execution.
Update implementation status and this plan. Run focused tests, bootstrap,
full verifier, compiler and runtime suites, and exact-base isolated runtime
verification, retaining the existing checks, report guard and trusted pilots.
Record actual results and publish one unmerged draft without closing #56.

### Verification for cross-catalog actor isolation

- Three focused runtime tests and two generated-actor integration tests passed,
  including simultaneous cross-result-type reservations, rejection after
  completion, equal-but-distinct references and awaited cleanup. Bootstrap
  passed. The full verifier passed documentation (190 files, 470 links) and
  all 121 automation tests, then the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution.
- `bash scripts/verify-compiler.sh` passed 18 baseline and 495 feature tests
  in 273/222 partitions (352,487 and 278,046 bytes). The reports retained all
  493 identities from the earlier recorded baseline, plus the previous
  catalog-freshness test and the new cross-catalog test.
- The checkout runtime run executed all 2 baseline and 396 feature tests
  successfully, but its unchanged 512,000-byte report guard rejected the
  519,825-byte feature report. A shorter source snapshot with matching changed
  runtime and test inputs passed the unchanged verifier at 2+396, with a
  508,737-byte report retaining all 395 prior identities plus one.
- Exact-base runtime staging and locked restore passed locally, but the pinned
  MCR image pull returned `Forbidden` before the isolated baseline ran. Hosted
  exact-head trusted baseline and real failure/clean pilots remain required.
- The concurrent cross-catalog reservation case also passed three additional
  managed-network runs. A first restricted-network run was aborted because the
  test runner could not create its localhost socket; the normal retry passed.

## Next slice: enforce observed actor reuse at the executor boundary

Base: `a16ff5b79eda649fb249cc8383991dc443f71cab`. #56 requires one fresh actor
per attempt. Catalogs now share a weak reference-identity guard, but direct
`ClaimedAttempt` and scoped executor entry points bypass it. Move the same
reservation to the common throwing and observed scoped execution paths, after
actor construction and before Handle, so a reference already used by any of
those paths cannot run again in this loaded runtime. Reserve only once when a
catalog uses the observed path. A rejected observed attempt reports a setup
failure and awaits cleanup; the existing throwing path keeps its established
cleanup exception precedence. Never retain actors through the guard.

This enforces a detectable reuse boundary, not proof the first factory result
is new. It cannot track external execution or separately loaded runtimes,
validate identity-to-factory mapping, freeze callbacks, bind #58 registry
resources or fence live claims. No public contract or issue closure is implied.

Change `src/DSharp.Runtime/ScopedAttemptExecutor.cs` and
`src/DSharp.Runtime/AttemptExecutionCatalog.cs`, add runtime and generated
actor tests covering both directions across catalog and direct paths, results,
rejection, awaited cleanup and existing exception precedence. Preserve prior
tests and direct APIs, update implementation status and this plan. Run focused,
bootstrap, full verifier, compiler and runtime checks and exact-base trusted
runtime verification, preserving all report limits and verification. Record
actual results and leave one draft unmerged.

### Verification for the scoped executor reuse guard

- Six focused runtime tests and three generated-actor tests passed. They cover
  direct-then-catalog and catalog-then-direct rejection, awaited cleanup,
  unchanged throwing-path cleanup precedence and the prior catalog races.
  Bootstrap passed. Documentation passed (190 files, 470 links) and all 121
  automation tests passed. The full verifier reached the pinned MCR image pull,
  which returned `Forbidden` before isolated compiler execution.
- `bash scripts/verify-compiler.sh` passed 18 baseline and 496 feature tests
  (274/222 partitions; 353,752/278,046 bytes). Reports retained all 493 older
  identities and both earlier catalog-guard tests, plus the new executor test.
- The checkout runtime run executed all 2 baseline and 397 feature tests
  successfully, but its unchanged 512,000-byte guard rejected the 521,111-byte
  feature report. A shorter source snapshot with matching changed runtime and
  test inputs passed the unchanged verifier at 2+397 (509,995-byte report),
  retaining all 396 prior feature identities plus one.
- Exact-base runtime staging and locked restore succeeded, but the pinned MCR
  image pull returned `Forbidden` before the isolated baseline ran. Exact-head
  hosted trusted baseline and real failure/clean pilots remain required.

## Live owned-resource identity guard

The separately scoped [plan](issue-56-resource-ownership-plan.md) records an
internal guard against simultaneous ownership of the same explicitly acquired
resource object by distinct attempt scopes. This is not provider registration,
proof of first-use freshness, protection from external disposal, detection of
different wrappers around one resource, post-failure quarantine, or a completed
#56 claim.

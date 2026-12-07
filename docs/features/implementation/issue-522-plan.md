# Issue 522: Duration prelude setup proposal

## Implementation plan on the reviewed proposal

Base `7ed5b4cbdc69de5ae8cbd984025060ca330806ae` contains the reviewed
setup boundary. First add one inert, executable marker and embed its exact
resource name without binding it into user programs. Add an exact-path staging
helper and negative staging tests, then add packaging and executable-marker
evidence. Anchor the temporary trusted-harness migration to this exact base and
the reviewed project, verifier and helper bytes; preflight every path and hash
before any migration write. Exercise the migration's fail-closed cases without
changing prior checks. Run the documented bootstrap, automation, focused and
compiler checks with reports outside the checkout; use a source-matched archive
for builds so the existing untracked `r/` is not touched. Require the hosted
exact-head trusted checks and real failure/clean pilots before review.

The first full automation run exposed that the existing compiler partition
migration test reconstructs a historical verifier from the current verifier.
The two new Duration staging lines changed that historical fixture's hash. The
implementation therefore changes only that test's fixture reconstruction to
remove those two lines, retains all its assertions, and includes the exact
reviewed test bytes in the same pinned, preflighted trusted migration. Both the
candidate test and a migrated exact-base copy must pass.

Hosted verification of the first draft exposed a second migration gap: the
trusted project gained the resource declaration before trusted automation built
the compiler, but its marker file was absent. Repair the same migration by
preflighting the exact reviewed marker bytes and installing them only into the
temporary trusted checkout. Test the installed bytes and reject missing,
altered, symlinked or already-present marker inputs before any writes. Preserve
the normal staging helper's ability to copy later candidate marker bytes.

This is setup only. It does not implement or bind Duration semantics, change
wire behavior, modify dependencies or close #79.

**Issue:** [#522](https://github.com/gajo357/dsharplang/issues/522), the
separately scoped Duration packaging child of [#10](https://github.com/gajo357/dsharplang/issues/10).
**Base:** `27867bc879f3b6344f24a99138bab78549775ca6`.

## Purpose and current boundary

The original document below was a **proposal for review**, not a public
Duration binding or a closure request. #10 requires one exact-path setup issue
per optional subsystem. #79 explicitly waits for relevant setup and asks for
approved source and test paths before implementation. No Duration setup owner or
open PR was found in the live inventory. #9, #11 and the Result prelude setup
#144 are closed. Although #78 is closed by its owner, that does not establish
an implemented Duration codec; this proposal neither depends on nor claims one.

The approved DEC-01 Duration is signed 64-bit elapsed 100 ns ticks. Its value,
parse/format and overflow rules remain owned by #79. The current compiler has
an embedded `Prelude/Result.ds` only. Its project declares exactly that resource;
the base trusted compiler verifier overlays candidate `.cs` files and separately
calls the existing Result-only staging helper. Therefore a second D# source
cannot simply be added and assumed to be packaged or tested by the base verifier.
#144's narrow Result setup is not blanket permission to stage other resources.

## Proposed setup, for a later implementation PR

1. Use `src/DSharp.Compiler/Prelude/Duration.ds` as the single proposed resource
   path and `DSharp.Compiler.Prelude.Duration.ds` as its logical resource name.
   The setup source should contain only an inert, valid D# marker to prove the
   path; it is not loaded into user programs, is not a public Duration API, and
   must not stand in for #79 operations. The later #79 owner must separately
   decide how the approved standard type and APIs bind to user source.
2. Add exactly one embedded-resource declaration in
   `src/DSharp.Compiler/DSharp.Compiler.csproj`, preserving its Result resource,
   project settings, dependencies and working-directory independence. The pinned
   SDK is `11.0.100`; this proposal requires no new external package. Node 24+
   and the existing locked test dependencies remain unchanged.
3. Add an exact-path candidate staging helper at
   `.github/ai/duration-prelude-resource.mjs`, called by the proposed
   `.github/ai/verify-compiler.mjs`. Copy candidate Duration bytes into the
   isolated stage, permitting later legitimate candidate source changes while
   requiring the input to be present, regular, contained and non-symlinked.
   Preserve the existing Result-only helper and all trusted manifests, baseline
   tests, locked restore, network-disabled container, strict report limits and
   discovery/partition validation. Do not execute candidate project/workflow
   definitions during host preparation.
4. If a reviewed setup change needs the base trusted harness to exercise the
   candidate manifest and helper, use only a one-time exact-base migration:
   `.github/ai/migrate-duration-prelude.mjs` and a narrowly pinned gate in
   `.github/workflows/ci.yml`, with tests at
   `.github/ai/tests/duration-prelude-migration.test.mjs`. Check the actual base
   SHA, both reviewed manifests/verifiers, the new helper and migration hashes,
   safe roots and every non-symlink path component before any writes. Refuse
   unexpected bytes or paths without partial updates. The candidate and trusted
   transition must be examined against the then-current base; this document's
   hashes are observations, not permission to bypass a changed base.
5. Proposed focused verification belongs in
   `.github/ai/tests/duration-prelude-staging.test.mjs` and
   `tests/features/DurationPreludePackagingTests.cs`. Check exact staged candidate
   bytes, missing and symlink rejection, changed legitimate candidate bytes,
   artifact extraction from a different working directory, and actual compile
   and execution of the inert D# marker. Test all approved negative migration
   cases and preserve the complete prior test set. Show a real named deliberate
   failure is rejected, remove it, then run the clean trusted pilot; do not treat
   a staging-only or documentation-only check as that evidence.

Current base observations: `global.json` pins SDK `11.0.100`; the compiler
project SHA-256 is
`93ef596b47a53fb79edc34daef1cd6d744da7df2d6d07e3aa1b05c65b9199062`,
the trusted compiler verifier is
`eb17423950328e8de6b40ac38ffda07370444e2bb711353dd092c189ecf966d8`,
and the workflow is
`7c0abbf5211552f979275585b3330c242b4e84e894469604fbc5cff111aa89fc`.
The pinned compiler image reference is
`mcr.microsoft.com/dotnet/sdk@sha256:65f3c7c6a25a239ab3e6719f2896147e7b68242ff2d8818dd70498bde6ef8bea`.
Recheck every value at implementation and never weaken a check to make the
candidate pass.

## Acceptance map and remaining decisions

| Setup boundary | Required evidence in a later implementation PR |
| --- | --- |
| Exact packaging and independent builds | Resource bytes extracted from compiler and CLI artifacts outside the checkout, marker compiled and executed, existing compiler/background builds still usable. |
| Trusted staging | Exact candidate bytes reach the isolated stage; missing/symlinked paths and changed trusted or pinned migration inputs fail closed; later legitimate candidate source changes remain stageable. |
| Failure propagation and retained coverage | Real named deliberate failure rejected followed by clean success; unchanged prior tests, locked restore, network-disabled container, strict report guards and baseline checks. |
| Scope | No public Duration binding, API implementation, JSON format, package change or #79 closure is claimed. |

Before #79 implementation, review whether this proposed resource location is
the appropriate public binding foundation, settle its integration in a separate
issue/PR, and verify actual codec requirements rather than treating #78 closure
as evidence of Duration serialization. #10/#79 remain open. This planning PR
changes no project, source, tests, dependencies, workflow or public behavior.

## Verification for this planning slice

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, documentation validation and
`git diff --check`. To preserve the pre-existing untracked checkout `r/`, run the standalone
compiler build from a source-matched archive with the plan copied in. Run
bootstrap and the trusted full verifier in the checkout with reports outside it;
their builds run in isolated staging, not the checkout output directory. Record actual results and require
exact-head hosted trusted checks before a later review. Open one draft PR.

### Actual planning checks

- `bash .github/ai/bootstrap.sh` passed in the checkout. With reports directed
  outside it, `bash .github/ai/verify.sh` passed documentation (191 files, 470
  links) and all 121 automation tests; locked restore succeeded, but the pinned
  MCR image pull returned `Forbidden` before isolated compiler execution. This
  is not an isolated pass or a failure/clean pilot for the proposed setup.
- From a fresh archive of the exact base with this plan copied in,
  `bash scripts/verify-compiler.sh` passed 18 baseline and 497 feature tests
  (274/223 partitions; 346,080/273,112 bytes), preserving all 497 prior feature
  identities. The archive contains no implementation or setup changes.
- The existing untracked checkout `r/` was not modified or removed: a read-only
  hash over its regular-file paths and contents matched before and after the
  checks. The checkout has no tracked modifications other than this plan.
- At planning time no proposed staging helper, manifest, migration or
  failure/clean pilot existed. Exact-head hosted trusted checks remain required
  for this implementation; the separate setup acceptance evidence is recorded
  below as it becomes available.

### Implementation evidence

- From a source-matched external snapshot, `bash scripts/verify-compiler.sh`
  passed 18 baseline and 498 feature tests (275/223 partitions; 348,976 and
  274,450 bytes). All 497 earlier test-name occurrences were retained and the
  single added packaging test passed. Separate compiler-only and runtime-only
  Release builds passed. The packaging test extracts both built compiler
  artifacts in a temporary working directory, compares the exact resource bytes,
  then checks, compiles and executes the extracted marker with the CLI.
- A disposable snapshot containing the deliberate failing assertion in
  `DurationPreludePackagingTests.EmbeddedSetupMarkerIsExtractedAndExecutedOutsideCheckout`
  was rejected by the actual test runner; after removing it, the full compiler
  verification above passed. This was not an isolated trusted-verifier pilot.
- The focused staging, migration and historical-fixture tests passed 10/10,
  including missing, changed and symlinked inputs and no-write-on-rejection.
  The migration also passed against an exact-base archive and its migrated
  historical test passed all four existing cases. The original full automation
  failure was repaired by the narrow historical-fixture reconstruction noted
  above, with all existing assertions retained.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh`, with
  reports outside the checkout, passed documentation (191 files, 470 links)
  and all 127 automation tests and restored the locked packages. Its isolated
  compiler stage could not start because the pinned MCR image pull returned
  `Forbidden`; local evidence therefore does not establish an isolated pass or
  the trusted failure/clean pilot. The exact-head hosted checks, including those
  pilots, remain required before review. After that automation run, unused
  imports were removed and two new staging test labels were made distinct; the
  final focused staging and migration tests were rerun successfully.
- The pre-existing untracked checkout `r/` was not removed or overwritten;
  its read-only path/content digest matched the value recorded before this work.
  No public Duration binding, semantic operation or codec is introduced.

### Hosted failure repair evidence

- The original exact-head hosted CI failed two trusted automation tests because
  its migrated project referenced a marker missing from the trusted checkout.
  The repair pins and copies the reviewed marker only after validating every
  migration input and destination. Focused historical/staging/migration tests
  passed 10/10, including missing, changed, symlinked and pre-existing marker
  cases; rejected inputs left all existing trusted files unchanged.
- An archive of the exact reviewed base was initialized as a temporary test
  repository, migrated, and exercised with its original trusted `verify.sh`
  against the candidate. All 121 trusted automation tests passed, including the
  two checks that failed in CI. Locked restore then succeeded; the familiar MCR
  `Forbidden` prevented the isolated stage. This local simulation does not
  replace hosted exact-head trusted verification or its failure/clean pilots.
- Candidate bootstrap and `verify.sh` passed documentation (191/470) and all
  127 automation tests; locked restore succeeded and the same MCR restriction
  prevented local isolation. The compiler, prelude, verifier and feature-test
  sources match the snapshot used for the earlier 18+498 compiler run. No
  compiler source or prior test was changed by this repair. The untracked
  checkout `r/` path/content digest remained unchanged.
- Implementation status records the tested packaging marker and explicitly
  leaves the public Duration type, operations and codec open. After this update,
  the direct documentation check passed 191 files and 471 local links.

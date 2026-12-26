# Issue 527: managed NuGet fixture setup proposal

## Plan before drafting

Base `4552155dd1234779a123e0889cb51fc126e1a1fa`. #527 is an independently
scoped #10 setup child for #87; #9, #16 and #46 are closed. #79 was closed by
its owner and is not reopened or used as implementation evidence. This PR will
only propose the fixture, exact paths, trust boundary and test matrix; it does
not implement a verifier, enable arbitrary packages or select public D# syntax.

1. Verify a benign repository-shaped `net11.0` managed fixture, exact package
   version and local-only locked consumer in disposable directories. Compare
   independently packed copies and document observed byte stability honestly;
   do not infer that package restore establishes package trust.
2. Propose a reproducible or immutable fixture strategy and exact paths, pinned
   dependencies, trusted staging/inspection, isolated verification and a real
   failure/clean pilot in `issue-527-interop-setup-proposal.md`. Inspection must
   run before package-generated hooks are imported and must fail closed. Use
   benign configuration tests only; do not build or reproduce exploits.
3. Map #527 acceptance to executable future evidence and separate all #87
   package declaration, general graph/source policy and adapter implementation.
   Run bootstrap, full verifier, documentation and guarded compiler checks in
   the usual way, with builds in a source-matched external archive to preserve
   the existing untracked `r/`. Record actual outcomes and limitations. Open one
   draft; neither #527 nor its parent issues close from this proposal.

## Actual proposal checks

- In disposable local directories, a no-dependency `net11.0` managed fixture
  packed twice with debug symbols disabled produced equal DLL SHA-256 values
  (`c19e3bab22b81d517c030461d58893750a807616bfd8260c36043209799a3952`)
  but different raw package SHA-256 values. A limited BCL-only fixed-metadata,
  sorted, uncompressed normalization of the five expected benign entries
  produced equal package SHA-256 values
  (`d64f88a25b1a979060736536cfcc5ee95613f1b307e6b9a4035da05a4247aa33`).
  The normalizer was an exploratory tool, not a reviewed security inspector;
  no cross-platform reproducibility or arbitrary-package safety is claimed.
- A local consumer generated a lock for one normalized package, restored it
  twice in locked mode from the local feed using separate package caches, and
  executed the fixture to return `42`. Network capability was available, and
  this does not establish network-disabled isolation or hook rejection.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (195 files, 475 local links) and all 127 automation tests,
  then restored locked packages. The pinned MCR image pull returned
  `Forbidden` before isolated compiler execution; no local isolated pass or
  real failure/clean pilot is claimed.
- `bash scripts/verify-compiler.sh` passed from a source-matched external
  archive: 18 baseline and 498 feature tests (275/223 partitions; 354,476 and
  278,910 bytes), with all 498 prior test-name occurrences retained. The
  proposal's path and overlay language was clarified after this run without
  changing compiler or test source. Exact-head hosted trusted checks remain
  required. The pre-existing untracked checkout `r/` digest stayed unchanged.

## Implement the locked managed fixture and its verification

Base `084e9a15647e28d9deb86e1790bbdd4816fe7471` on `main`.
The merged [#528 proposal](https://github.com/gajo357/dsharplang/pull/528)
and the [#527 setup decision](https://github.com/gajo357/dsharplang/issues/527)
approve the exact fixture, test and verifier paths. The #9 runtime test setup,
#16 interop design and #46 module support are merged. #87 depends on this setup.

1. Add the managed probe, the exact local consumer and the BCL inspector under
   `tests/interop-fixtures/`. Build the inspector from repository source. Pack
   the probe in two independent directories, validate and normalize both
   archives, compare their bytes and check the expected hash. Establish the
   exact dependency-free consumer lock for that inspected package.
2. Add an optional baseline and feature test under `tests/DSharp.Interop.Tests/`
   and `tests/interop-features/`. Restore the locked consumer twice from the
   inspected private feed with distinct caches and execute its addition probe.
   Preserve independent compiler and background runtime builds.
3. Add the scoped shell verifier, trusted staging, pilot and CI job. Stage
   only reviewed baseline inputs and additive C# feature tests. Compare existing
   files, reject symlinks, and keep the one-time bootstrap tied to this base.
   Run package operations within a network-disabled pinned SDK container.
   Require guarded baseline and feature reports and exercise a named failure
   followed by a clean run.

| Acceptance | Evidence |
| --- | --- |
| Exact local fixture | Independent normalized archive bytes match the reviewed SHA-256; the consumer has only the locked direct dependency; two clean cache restores each run the result 42. |
| Pre-restore inspection | Bounded inspector accepts only the reviewed managed fixture layout and metadata; benign validation tests exercise changed input and unexpected ZIP entries without executing package code. |
| Trusted verification | Staging tests exercise additive overlay, preservation of existing tests and trusted inputs, symlink rejection, and exact bootstrap. The isolated verifier rejects a named failing test then passes after its removal. |
| Isolation | The job reports locked compiler-only and background-only builds beside the optional offline setup. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-interop.sh`, focused
automation tests and `git diff --check`. Record exact local and hosted results.
Package syntax, arbitrary graph and source policy, and CLR adapters stay with
#87 and its successors. The hosted run must corroborate the fixture hash.

### Managed fixture verification

- SDK `11.0.100` passed bootstrap. The BCL inspector compiled without
  warnings, checked the exact five-entry layout, and normalized independent
  clean packs to SHA-256
  `b9fde247b3018c83ba08aa3e23684b086575dd6b637ef4364d955971514fbd11`.
- The consumer's lock contains one direct `DSharp.ManagedProbe` dependency,
  requested at `[1.0.0, 1.0.0]` and resolved to `1.0.0`. Two private caches
  each restored from the inspected local feed and executed result `42`.
  The inspector rejected a changed digest and an unexpected ordinary readme.
- The guarded pinned-SDK runs found one baseline and four feature tests,
  with every test passing. Seven focused automation tests passed. Documentation
  validation passed for 260 files and 730 local links.
- The local `bash scripts/verify-interop.sh` completed its trusted locked
  restore. The pinned MCR image download returned `Forbidden` before the
  container ran. The draft records the isolated hosted check and pilot.

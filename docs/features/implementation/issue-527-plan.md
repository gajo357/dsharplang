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

# Issue 77: database and filesystem resource contract

## Plan before drafting

Base: `82adfa6d995d366b6097baf110d99840b325b822`. This is a reviewable,
design-only proposal for [#77](https://github.com/gajo357/dsharplang/issues/77),
not adoption, implementation or issue completion. The issue asks for a shared
contract and separately tracks database #244 and filesystem #245. The merged
actor handoff #239 and lifecycle/interop decisions #17/#16 provide existing
boundaries. The open setup #10, ownership #45, secrets #75 and host binding
#58 supply their implementation boundaries; no provider, package, binding or
secret interface is implemented here. Check their actual issue scope, and do not
make their unimplemented runtime behavior a prerequisite to drafting a proposal.
#95 owns the separate business-store/RuntimeStore outbox design and remains
blocked on its own reviewed #77 contract and other prerequisites.

Draft `docs/features/implementation/issue-77-proposal.md`. Distinguish existing
rules from proposed adapter behavior; identify driver/platform-dependent choices,
D# API names, error representation and policy decisions as unadopted. Cover
shared pool versus scoped borrow, transaction lifecycle and uncertain outcomes,
filesystem root enforcement under symlink/rename races, partial write versus
atomic replacement, repeat-safe effects, isolated host/actor scopes and cleanup.
Map each #77 acceptance criterion to positive and negative evidence owned by
#244 or #245, including real providers, barriers and failure/cancellation.
Preserve the compiler's existing cleanup behavior and do not conflate it with
runtime observation of primary and cleanup faults. Keep #77 open through its
children. Make no source, package, test or verifier changes and do not claim
that a merged proposal adopts a public API or implementation.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` in the Git
checkout, `bash scripts/verify-compiler.sh`, applicable runtime/SQLite checks
and an exact-base isolated compiler attempt. Record actual outcomes and known
isolation limits. No closing keyword.

## Verification

- Bootstrap passed; the documentation checker passed for 144 files and 326 links.
- The full verifier ran in the Git checkout: 77 automation tests passed, but
  the isolated compiler step could not start because the pinned MCR image pull
  returned `Forbidden` after restore. This is not an isolated-test pass.
- In a fresh short snapshot, guarded runtime passed 2 baseline and 393 feature
  tests (feature report 508,866 bytes); SQLite passed 1 baseline and 56 feature
  tests. Guarded compiler passed 18 baseline and all 431 feature tests in
  identity-checked 245/186 partitions (312,869 and 230,345 bytes).
- The exact-base compiler verifier from `82adfa6d995d366b6097baf110d99840b325b822`
  restored successfully, then the pinned MCR pull returned `Forbidden` before
  container execution. Hosted exact-head checks must supply isolated evidence.

This is an unadopted proposal only; #77 remains open and no #95 prerequisite
is claimed to be satisfied by it.

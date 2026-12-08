# Issue 96: HTTP callback diagnostic parity

## Plan before implementation

Base `2bb6f88e1cd38efa35916948010fcc664e706ae2`. Open
[#96](https://github.com/gajo357/dsharplang/issues/96) AC1 requires shared
semantic-model locations and expected signatures. Existing
`HttpPlainContractTests` exercises HTTP callback visibility and nominal input
type mismatches through the compiler API, but does not compare the CLI's
projection of those cross-module callback failures. The merged #52 slices
support the descriptor checks used here; its later owner closure does not imply
HTTP host or Dispatch implementation.

Add focused feature cases for an unimported qualified binder and a binder whose
nominal result has the same short name as a different Handle input. In both
source orders verify the actual category, complete token span, expected Handle
signature and its declaration location through the API; compare the CLI's
`check` and rejected `compile` output, with no generated output, and a valid
imported control. Keep code, existing tests, semantics, SDK/dependencies and
trusted verifiers unchanged. This is source-diagnostic evidence only; it does
not invent HTTP Dispatch/policy syntax, run an HTTP host or close #96.

Run focused checks, bootstrap, full and compiler verification from a verified
external source-matching archive with external reports. Record actual results
and local isolation limits and leave one unmerged draft.

## Verification

- All four focused cases passed, checking the exact diagnostic code, full
  callback span and message including the expected Handle and its location,
  CLI `check`/`compile` parity, absent rejected output and valid controls in
  both source orders. No HTTP execution or host claim is made.
- Bootstrap and documentation passed (226 files, 542 links); the full
  verifier passed 127 automation tests and locked restore. Its pinned MCR image
  pull returned `Forbidden` before isolated compiler verification. Hosted
  exact-head trusted checks and failure/clean pilots remain required.
- The unchanged compiler verifier exited 0: 18 baseline and 516 feature tests
  (291/225), with all 512 prior feature identities retained and these four new
  cases. Feature reports were 368054 and 275619 bytes. All builds and checks
  ran from a verified external source snapshot with external reports; no
  compiler, existing test or trusted verifier changed.

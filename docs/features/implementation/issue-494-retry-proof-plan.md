# Issue 494: conservative retry proof proposal

## Plan before drafting

Base `d126d4e1aa483a2468c402f777154b77aaa9299d`. Open
[#494](https://github.com/gajo357/dsharplang/issues/494) expressly permits
planning independent of its still-open provider and runtime prerequisites.
The merged [OPS-05 design](OPS-05.md) requires a proven conservative retry
deadline when acknowledgement is unknown, but leaves clocks and proof to the
eventual owners. Draft a reviewable proposal explaining what facts must be
established before a matching same-identity retry, an illustrative conservative
time-bound derivation and the cases that must instead stop for reconciliation.

Distinguish an authoritative current status from a timeout or absent record,
protect frozen semantic request and publication deliveries, and separate a
still-running operation from a confirmed outcome. Include boundary, crash,
clock uncertainty, retention change, concurrent and stale-worker examples plus
an acceptance-to-evidence handoff. Do not select a clock model, retention value,
public API, schema, fencing or retry algorithm; do not assert unavailable #244,
#58, #61, #69 or #78 implementation. This proposal remains unadopted even if
merged and cannot satisfy #494's explicit prerequisites or close the issue.

Only this plan and a new proposal change. No source, dependencies, existing
tests, status or trusted verifier changes. Run bootstrap, full and compiler
verification in a verified external source-matching archive with external
reports. Record actual results and isolation limitations; publish one draft.

## Verification

- Reviewed #494, the merged OPS-05 and DEC-04 boundaries, and the stated
  acceptance/retention and late-sender assumptions. The proposal records a
  conditional conservative bound and cases that require reconciliation; it
  does not establish a current runtime guarantee or choose its interfaces.
- Bootstrap and documentation passed (228 files, 545 local links). The full
  verifier passed 127 automation tests and locked restore, then the pinned MCR
  image pull returned `Forbidden` before isolated compiler execution. Hosted
  exact-head trusted checks and failure/clean pilots remain required.
- The unchanged compiler verifier exited 0: 18 baseline and 516 feature cases
  (291/225), with all previous feature identities retained. Feature reports
  were 368054 and 275619 bytes. All builds and checks ran in a verified
  external source snapshot with external reports; no source, existing test or
  trusted verifier changed.

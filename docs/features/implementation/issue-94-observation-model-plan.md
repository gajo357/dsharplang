# Issue 94: test observation model proposal

## Plan before drafting

Base `8e6e72e31b2f88436cd83bad1888628d49776ecd`. Open
[#94](https://github.com/gajo357/dsharplang/issues/94) requires deterministic
controls and captured outcomes without bypassing production routing. Its
existing [test API proposal](issue-94-test-api-proposal.md) distinguishes fake,
application-host and provider-conformance evidence, but explicitly leaves the
representation of observations, faults and pending outcomes undecided.

Draft a separately reviewable, non-adopted proposal for an evidence-tagged
observation model that keeps submission acknowledgement, execution outcome and
an individual wait result separate. Include explicit unknown acknowledgement,
pending observation, business result versus execution fault, cancellation and
wait timeout, without inventing a durable receipt or fake production path.
Relate semantic examples to #57/#61 and the existing internal volatile store,
while stating those issues and #58/#64/#83 remain unimplemented prerequisites.
The issue explicitly requires applicable setup paths and pinned dependencies
before API approval; this document does not waive that gate or claim approval,
even if the proposal is merged. It does not select public names/signatures,
packages, persistent identities, a scheduler, HTTP adapter or implementation,
and does not close #94.

Map #94 AC1/AC2 to future positive, negative and race evidence at each named
boundary; keep the application example and provider/restart proof open. Only
this proposal and the per-issue plans change; preserve source, tests, SDK,
dependencies, implementation status and trusted checks. Run bootstrap, full
verifier and compiler verifier in a verified external source-matching archive
with external reports. Record actual results and require exact-head hosted
trusted checks where local isolation is unavailable. Leave one unmerged draft.

## Verification

- Reviewed the existing #94 test API proposal, the #57 wait and #61 admission
  issues, and the internal volatile reference model. The proposal distinguishes
  evidence levels and acknowledgement, execution and wait observations without
  claiming any host, persistent provider, public API or API approval exists.
- From a verified source-matching external archive, bootstrap passed and
  documentation validation passed for 221 files and 535 local links. The full
  verifier passed 127 automation tests and locked restore; the pinned MCR SDK
  image pull then returned `Forbidden` before isolated compiler verification.
  Exact-head hosted checks and trusted pilots remain required.
- The unchanged standalone compiler verifier exited 0 from that archive: 18
  baseline and 509 feature tests (284/225), no failures or skips. Both feature
  partitions retained all corresponding previous test identities; reports were
  358834 and 275619 bytes. No implementation, existing test or verifier changed.

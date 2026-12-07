# Issue 80: outbound HTTP operation-result proposal

## Plan before drafting

Base `65591d7dc3b7df6db5f30bf38b01f8826c72059c`. Open
[#80](https://github.com/gajo357/dsharplang/issues/80) requires timeout,
cancellation and failure mapping. Its merged
[scoped decision](issue-80-decision.md) accepts factory ownership, bounded
immutable response copying, signal distinctions, non-success status as a
response, and no implicit retries; it explicitly defers the response and error
representation. The issue allows contract review independently of its setup and
implementation children. #246 is closed with setup on main; #247 is open and
its internal status/reader seams are not a public adapter. #45 and #58 own
compiler lifetime enforcement and production host binding and remain open;
this proposal does not waive them.

Write one reviewable proposal describing a bounded operation-specific result,
response versus adapter failure, owning cancellation, established deadline,
unclassified cancellation and write uncertainty. Distinguish an adapter's
declared failure value from an actor's business error and preserve the adopted
outcome/fault and cleanup boundaries. Account explicitly for the observed
private-token provenance limitation without changing or rerunning unsafe
experiments. Do not claim that a signal alone proves causation, promise rollback,
select a public D# spelling, implement body handling, registration, retry or
close #80. The proposal is not effective until reviewed and merged.

Map #80 AC1/AC2 to its existing accepted decision and #247's outstanding
implementation evidence; map AC3/AC4 to the result proposal and concrete future
positive/negative host tests. Update this plan and implementation status; no
runtime/compiler source, tests, project files, dependencies, trusted checks or
existing assertions change. Run bootstrap, full verifier and compiler verifier
only from a verified external source-matching archive with external reports;
record exact outcomes and require hosted trusted checks where local isolation is
unavailable. Leave one unmerged draft and preserve all prior issue boundaries.

## Verification

- Reviewed the accepted #80 decision and proposal, the #247 internal seams and
  recorded provenance/body limits, and the separate #45/#58 boundaries. The
  resulting document proposes an operation-specific result without claiming a
  public implementation, exception-mapping list, cancellation mechanism or
  solution to the known response-body integration limitation.
- From a verified source-matching external archive, bootstrap passed and
  documentation validation passed for 213 files and 513 local links. The full
  verifier passed 127 automation tests and locked restore; the pinned MCR SDK
  image pull then returned `Forbidden` before isolated compiler verification.
  Exact-head hosted checks and trusted pilots remain required.
- The unchanged standalone compiler verifier exited 0 from that archive: 18
  baseline and 504 feature tests (280/224), no failures or skips. Both feature
  partitions retained all corresponding previous test identities; reports were
  353558 and 274373 bytes. No implementation, existing test or verifier changed.

# Issue 77: transaction-outcome representation proposal

## Plan before drafting

Base `0179edec87f8e238e196e9d3798ff2a340a30ab3`. Open
[#77](https://github.com/gajo357/dsharplang/issues/77) requires explicit
commit, known rollback, uncertain commit and release. Its accepted
[shared-resource decision](issue-77-decision.md) defers exact error
representation and provider-specific choices. The existing #244 PostgreSQL
setup and driver evidence do not implement an actor-bound provider; #45, #58
and #75 retain their own lifetime, binding and secret-initialization gates.
The adopted #95 design separately owns business-outbox and runtime
acknowledgement uncertainty.

Draft a bounded, reviewable proposal for representing transaction completion:
confirmed commit, confirmed rollback and unknown outcome, with separate primary
and cleanup failure observations, no inference of rollback from an interrupted
commit, safe connection disposition and a caller's explicit reconciliation.
Distinguish no transaction begun from a rollback, and business results from
provider outcomes. Do not select D# spelling, a database API, a driver guarantee,
a retry/relay protocol or filesystem security primitive, or claim provider or
host implementation. The proposal is effective only after review and merge;
keep #77 and #244 open.

Map #77 database outcome requirements to future real-driver positive and
negative evidence; reference existing filesystem and actor boundaries without
changing them. Update the parent plan and implementation status. Preserve
source, tests, projects, dependencies and trusted verification. Run bootstrap,
full verifier and compiler verifier only from a verified external
source-matching archive with external reports; record actual outcomes and
require exact-head hosted trusted checks when local isolation is unavailable.
Leave one unmerged draft with acceptance evidence.

## Verification

- Reviewed the accepted #77 resource decision, the #244 provider boundary and
  the adopted #95 outbox distinction. The proposal adds no driver guarantee,
  runtime behavior, public API or claim that an unknown commit has been tested.
- From a verified source-matching external archive, bootstrap passed and
  documentation validation passed for 215 files and 520 local links. The full
  verifier passed 127 automation tests and locked restore; the pinned MCR SDK
  image pull then returned `Forbidden` before isolated compiler verification.
  Exact-head hosted checks and trusted pilots remain required.
- The unchanged standalone compiler verifier exited 0 from that archive: 18
  baseline and 504 feature tests (280/224), no failures or skips. Both feature
  partitions retained all corresponding previous test identities; reports were
  353558 and 274373 bytes. No implementation, existing test or verifier changed.

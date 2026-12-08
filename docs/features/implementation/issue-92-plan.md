# Issue 92: Observer page and API proposal

## Plan before drafting

Base: `a81b2eeeb78dba3b802aa10884ca7c03187da2d6`. [#92](https://github.com/gajo357/dsharplang/issues/92)
explicitly requires a small page/API contract before separately scoped read-only
views and operator controls. Draft a reviewable, unadopted contract; do not
implement the dashboard, select public endpoints or close #92. #71 owns typed
inspection and authorized transitions, #243 owns persisted failure ancestry,
#85 owns authentication/authorization, #91 owns instrumentation and #10 owns
optional project setup. Those remain open implementation prerequisites; a
proposal may be reviewed independently and must not claim they exist. #134 owns
later log search and must not be made a dependency of the core view.

Draft `issue-92-observer-proposal.md` using #239's failure model and the actual
#71/#85/#243/#92 issue acceptance criteria. Define a narrow read-only page and
conceptual inspection data needs without naming a public endpoint, schema,
framework or access-control provider. Give an example of the retained failure
chain, retries and caught child, distinguish detached/publication roots and
submission errors, and show honest empty, incomplete, stale, unavailable and
expired states. Distinguish read from control authority and require enforcement
at the owning backend, not a UI-only check or tenant filter. Limit and redact
sensitive data, use bounded pagination with a consistency contract left for #71,
and require explicit state/concurrency checks and audit for later controls. Map
acceptance to negative and restart evidence, including real SQLite and operation
without optional logs, while recording unadopted decisions and later owners.

Only this plan and the proposal change. Do not modify source, tests, dependencies,
trusted verification, implementation status or public contracts; #92 remains
open. Run bootstrap and the full verifier in the Git checkout, guarded compiler,
runtime and SQLite checks in a fresh short snapshot, and an exact-base isolated
compiler attempt. Record actual outcomes and limitations.

## Verification

- Bootstrap and documentation checks passed (148 files, 330 local links).
  The full verifier ran in the Git checkout and all 77 automation tests passed;
  its isolated compiler restored but the pinned MCR pull returned `Forbidden`
  before container execution. This is not an isolated-test pass.
- Guarded runtime passed 2 baseline and 393 features (508,866-byte feature
  report); SQLite passed 1 baseline and 56 features. Guarded compiler passed
  18 baseline and all 432 features in identity-checked 246/186 partitions
  (314,125 and 230,345 bytes). No existing test or guard was changed.
- The exact-base compiler verifier from `a81b2eeeb78dba3b802aa10884ca7c03187da2d6`
  restored, then the pinned MCR image pull returned `Forbidden` before container
  execution. Hosted exact-head isolation remains required.

This proposal does not adopt an API, implement inspection or authorization,
close #92, or satisfy its implementation prerequisites.

## Pagination consistency proposal

The separate [plan](issue-92-pagination-plan.md) and
[proposal](issue-92-pagination-proposal.md) examine stable snapshots, changing
high-water traversals, incomplete views and per-read authorization. They are
not page/API approval or implementation and do not waive #92's setup or actual
inspection/authorization dependencies even if merged.

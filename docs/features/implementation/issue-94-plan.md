# Issue 94: application testing API proposal

## Plan before drafting

Base: `57bb9c0f6bca99b047a4f41dabfdd50cb536c76c`.
[#94](https://github.com/gajo357/dsharplang/issues/94) explicitly calls for a
small public test API design before separately scoped actor/queue and HTTP
helpers. This slice drafts a reviewable, unadopted proposal; it does not open
implementation children, implement a test framework, select package versions,
change D# syntax or close #94. The host, durable execution and HTTP integration
remain blocked on their actual #10, #64 and #83 prerequisites and adopted API.
The design can be considered before those implementations; no implementation-only
prerequisite is asserted complete by this proposal. Follow #239's actor terminology
and #101's ordered route and ownership rules, not the historical worker/service
phrasing in #94.

Read the existing #9 test-only manual clock and scripted randomness harness and
runtime conformance scenarios. Draft `issue-94-test-api-proposal.md` to distinguish
component-level recording fakes, application-host tests and real-provider
conformance, their construction and cleanup, and what each can and cannot prove.
Describe explicit scoped replacement before startup, isolation between test hosts,
controlled time/randomness and barriers, typed result/business error versus
execution/acceptance failure, cancellation and retry observation, queued versus
HTTP boundaries, and no production dispatcher bypass. Specify a non-normative
example and negative controls without inventing an available D# API. List precise
public decisions for later review, and hand off the acceptance evidence and
prerequisites to separately scoped actor/queue and HTTP implementation work.
Avoid claiming persistence, production scheduling, authorization or crash proof
from in-memory fakes.

Only this plan and the proposal change; no source, tests, setup, trusted verifier,
existing public API or implementation status changes. #94 remains open. Run
bootstrap, documentation checker, full verifier in the actual Git checkout,
guarded compiler/runtime/SQLite checks in a fresh short snapshot and an exact-base
isolated compiler attempt. Record actual checks and local isolation limitations.

## Verification

- Bootstrap and documentation checks passed (146 files, 328 local links).
  The full verifier ran in the Git checkout and all 77 automation tests passed;
  its isolated compiler restored but the pinned MCR pull returned `Forbidden`
  before container execution. This is not an isolated-test pass.
- Guarded runtime passed 2 baseline and 393 features (508,866-byte feature
  report); SQLite passed 1 baseline and 56 features. Guarded compiler passed
  18 baseline and all 432 features in identity-checked 246/186 partitions
  (314,125 and 230,345 bytes). No existing test or guard was changed.
- The exact-base compiler verifier from `57bb9c0f6bca99b047a4f41dabfdd50cb536c76c`
  restored, then the pinned MCR image pull returned `Forbidden` before container
  execution. Hosted exact-head isolation remains required.

This documentation proposes a review boundary only. It neither adopts a public
API nor satisfies #94's implementation or the #10/#64/#83 prerequisites.

## Test observation model proposal

The separately scoped [plan](issue-94-observation-model-plan.md) and
[proposal](issue-94-observation-model-proposal.md) refine acknowledgement,
execution and wait observations in the existing test API proposal. They do not
approve an API, satisfy its explicit setup gate, implement a host or complete
#94, even if the proposal is merged.

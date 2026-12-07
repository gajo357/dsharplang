# Issue 54: explicit actor registration recipes

## Verification of this proposal

- The current CLI accepted a typed actor with an empty `main`; an illustrative
  `Register<Worker>()` call failed with DS2009 (`Unknown function`). This probe
  establishes no public registration spelling or implementation.
- Bootstrap and documentation checks passed (200 files, 484 local links); all
  127 automation tests passed. Full local verification restored packages but
  could not pull the pinned MCR SDK image (`Forbidden`), before isolation.
- The unchanged compiler verifier passed from an exact-source short archive:
  18 baseline and 500 feature tests (276 and 224), with all 500 previous
  feature identities retained. Feature reports were 348536 and 274373 bytes.
  Hosted exact-head checks and trusted pilots remain necessary evidence.

## Plan before drafting

Base `8fe4b6e2a20e8ac0c901eeb332cfb5d7c97ebb8b` (`origin/main`).
[#54](https://github.com/gajo357/dsharplang/issues/54) owns the checked
registration boundary for public/default actors, ordered specializations,
explicit subscriptions and resource recipes. Its listed #239, #46, #51–#53
and #17 prerequisites are closed. Those issue states do not establish all
planned implementations: #52's HTTP Dispatch/codec work and #53's policy
metadata remain unimplemented, and the owner-closed #240 provider cutover is
not inferred from a proposal. This independently scoped design does not require
or claim those missing implementations.

Add `issue-54-registration-proposal.md` as an explicitly unadopted comparison
of code-based registration representations and an acceptance-to-evidence
handoff. Separate statically checked identities, ordered candidate and
subscription relationships from dynamic startup validation (#58), selection
(#242), delivery (#69), resource binding and lifecycle. Preserve the handoff's
no-implicit-registration, no-handler-execution and host-isolation boundaries.
Do not select public syntax, a stable identity algorithm, provider forms, policy
fields, a codec or runtime API; do not change compiler behavior or close #54.

Check a small actor and an illustrative registration-shaped source against the
exact compiler, stating only observed results. Run bootstrap, full verifier,
compiler verification, documentation validation and `git diff --check`;
preserve existing tests and trusted checks, record actual results and isolation
limits, and leave one draft for independent review.

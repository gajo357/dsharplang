# Issue 92: read-only pagination consistency proposal

## Plan before drafting

Base `3e12bae5a6f9d647851428098cbad1f644d0a576`. Open
[#92](https://github.com/gajo357/dsharplang/issues/92) AC1/AC3 requires bounded
paginated views and honest stale or unavailable states. Its existing
[Observer proposal](issue-92-observer-proposal.md) leaves the consistency of
paging and token expiry unresolved. Draft a separately reviewable proposal for
distinguishing a stable snapshot from a high-water traversal of changing data,
including updates, deletions, retention, authorization changes and refresh.

Give concrete examples and an acceptance-to-evidence handoff, preserving
read-only inspection, per-request authorization, bounded output, redaction and
explicit incomplete/unknown states. Do not select an endpoint, token encoding,
database query, UI, identity provider, retention period or implementation.
This is independent design work, not approval of a page/API contract even if
merged; the explicit setup/pins gate and actual #71/#243/#85/#91 implementation
prerequisites remain. Do not infer telemetry exists because #91 was owner-closed.
Do not implement controls or close #92. Keep all source, tests, dependencies,
status and trusted verifiers unchanged.

Change only this plan, a new proposal and the existing #92 plan. Run bootstrap,
full and compiler verification in a verified external source-matching archive
with external reports. Record actual results and local isolation limits; leave
one unmerged draft.

## Verification

- Reviewed #92, #71 and #85 and the existing Observer proposal. The proposal
  distinguishes supported consistency models, unavailable/incomplete states
  and per-read authorization without claiming a current inspection API.
- Bootstrap and documentation passed (230 files, 550 local links). The full
  verifier passed 127 automation tests and locked restore, then the pinned MCR
  image pull returned `Forbidden` before isolated compiler execution. Exact-head
  hosted trusted checks and failure/clean pilots remain required.
- The unchanged compiler verifier exited 0: 18 baseline and 516 feature cases
  (291/225), all previous feature identities retained. Feature reports were
  368054 and 275619 bytes. All builds and checks ran in a verified external
  source snapshot with external reports; no source, existing test or trusted
  verifier changed.

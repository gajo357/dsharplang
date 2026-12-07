# Issue 96: unsupported draft syntax diagnostic boundary

## Plan before drafting

Base `712e0c816d2b6bf004d18703c727e21965f3ae4e`. The open
[#96](https://github.com/gajo357/dsharplang/issues/96) AC2 asks to distinguish
unsupported draft syntax from malformed implemented syntax. The existing
[measured audit](issue-96-actor-diagnostic-audit.md) and
[CLI/API parity work](issue-96-plan.md) are prior in-flight evidence. #52 and
#53 are now owner-closed, but their proposal-only work did not implement HTTP
Dispatch, codec or policy syntax. Do not treat issue state as proof of those
features or dispatch their dependent implementation.

Prepare a bounded reviewable diagnostic contract for a *recognized, approved*
but unimplemented source form, effective only after review and merge. Preserve
ordinary user code and existing diagnostics; do not infer draft syntax from an
ambiguous identifier or invent policy grammar. Specify provenance, source
location, CLI/API agreement, failure and compatibility boundaries, plus
positive and negative evidence for a later implementation. Do not change code,
assign implementation completion or close #96.

Reproduce the exact existing malformed and policy-shaped audit examples at the
current compiler base and record only the observed result. Run bootstrap, full
verification, unchanged compiler verifier, docs and diff checks; record local
isolation limitations and leave one draft for independent review. Preserve all
trusted checks, existing tests and untracked user files.

## Verification

- At the exact base compiler, the valid queue/Handle control exited 0. The
  malformed queue and policy-shaped samples each exited 1 with the documented
  DS1002 messages and start locations; neither sample is a draft recognizer.
- Bootstrap and docs passed (204 files, 491 local links), as did all 127
  automation tests. Full verification restored packages but the pinned MCR SDK
  image pull returned `Forbidden` before isolation.
- The unchanged compiler verifier passed from an exact-source short archive:
  18 baseline and 500 feature tests (276 and 224), with all 500 prior feature
  identities retained. Reports were 348536 and 274373 bytes. Hosted exact-head
  checks and trusted pilots remain required evidence.

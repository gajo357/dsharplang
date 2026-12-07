# Issue 96: generated-backend failure boundary

## Plan before drafting

Base `18d086002961026300533d82fdc5bd80c0a6bbe7`.
[#96](https://github.com/gajo357/dsharplang/issues/96) AC2 also asks to avoid
misleading raw generated-C# errors. The merged
[draft-syntax decision](issue-96-draft-diagnostic-decision.md) explicitly left
backend failure handling for a separate contract. This independently scoped
decision must not change compiler behavior or claim the absent #52/#53 runtime
and policy implementations, or complete #96.

Inspect the current CLI process boundary and use a valid, resource-free D# input
with a controlled unavailable SDK path, entirely outside the checkout. Record
the actual exit, output and generated-file state without presenting the induced
toolchain failure as a C# compiler defect. Draft a bounded proposal distinguishing
source errors, backend build failure and startup/IO failure, without fabricated
D# locations, silent failure, deletion of user files or unbounded sensitive
output. Specify API/CLI limits, exit behavior, explicitly available developer
evidence and acceptance tests. Do not change code, existing diagnostic wording,
dependencies or trusted verification.

Run bootstrap, full verification, unchanged compiler verification and docs in
a verified external source snapshot, with external reports. Record actual
results and the local isolation limit. Keep the issue open and leave one draft.
Preserve untracked checkout data and do not write build output there.

## Verification

- The exact-base compiler accepted the valid D# control. A normal external
  compile passed; with `MSBuildSDKsPath=/dev/null`, compile exited 1 after
  writing the three documented generated files and showed raw SDK-resolution
  output. The induced configuration failure is not a C# compiler defect.
- Bootstrap and documentation passed (208 files, 497 local links), as did all
  127 automation tests in a byte-matched external snapshot. The full verifier
  restored packages but the pinned MCR SDK pull returned `Forbidden` before
  isolation. Exact-head hosted checks and trusted pilots remain required.
- The unchanged compiler verifier passed in that external snapshot: 18
  baseline and 502 feature cases (278/224), all 502 prior feature identities
  retained. Feature reports were 351114 and 274373 bytes. No compiler or
  trusted check changed.

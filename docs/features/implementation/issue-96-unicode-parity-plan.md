# Issue 96: multi-file Unicode actor diagnostic parity

## Plan before implementation

Base `aa324514f825d404d5ef79b12032ae3801c6935f`. Open
[#96](https://github.com/gajo357/dsharplang/issues/96) AC1 requires consistent
source ranges, codes and expected signatures in the compiler API and CLI. The
existing [actor parity test](../../../tests/features/ActorDiagnosticParityTests.cs)
covers a multi-file queue/Handle mismatch with ASCII/LF, while
[interpolation coverage](../../../tests/features/InterpolationUtf16Tests.cs)
checks Unicode source spans through the API. Independently combine those
boundaries for already implemented #51/#256 behavior: a cross-module actor
queue mismatch on a CRLF line containing supplementary Unicode, in both input
orders, with distinct paths including spaces.

Add one new feature test that asserts the actual DS2043 token span and one-based
UTF-16 start location, original file and expected Handle declaration location;
compare compiler API with actual CLI `check` and rejected `compile`, asserting
no output directory. Include a valid queue/Handle control. Preserve compiler,
existing tests and trusted checks. This is evidence for current supported
behavior, not a new diagnostic contract, DS1005 recognizer, policy or HTTP
Dispatch implementation, or completion of #96. #52/#53 closed after proposals
without supplying those implementations.

Run focused tests, bootstrap, full verifier, unchanged compiler verifier, docs
and diff checks. Record actual evidence and local isolation limits; keep #96
open and leave one draft for independent review.

## Verification

- Both focused source orders passed from a byte-matched external source
  snapshot, comparing the located API mismatch to actual CLI `check` and
  rejected `compile` output and checking a valid control.
- Bootstrap and documentation passed (206 files, 494 local links), as did all
  127 automation tests in the external snapshot. Full verification restored
  packages but the pinned MCR SDK image pull returned `Forbidden` before
  isolation. Exact-head hosted checks and trusted pilots remain required.
- The unchanged compiler verifier passed from the external source snapshot:
  18 baseline and 502 feature cases (278 and 224), with all 500 prior feature
  identities retained and exactly the two new source-order cases. Feature
  reports were 351114 and 274373 bytes. No compiler or trusted check changed.

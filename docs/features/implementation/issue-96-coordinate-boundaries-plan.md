# Issue 96: diagnostic coordinate boundaries

## Plan before implementation

Base `8b21c98d00fec24c102f954eb8ff20cb3a1cb938`. The adopted
[#96 coordinate decision](issue-96-diagnostic-compatibility-decision.md)
specifies UTF-16 ranges, LF, CRLF and standalone CR line breaks, and permits
zero-length end positions. Existing actor parity coverage exercises a CRLF
span containing supplementary Unicode, but does not establish the EOF
zero-length boundary or standalone CR through both API and CLI.

Add a focused feature theory over all three line endings using an incomplete
declaration after a supplementary Unicode comment, independently calculating
the EOF UTF-16 offset and expected line/column. Verify the zero-length parser
diagnostic, identical CLI `check` and rejected `compile` projection, and absence
of generated output, plus a valid control for each line ending. This tests the
existing contract; it does not freeze all diagnostics' token choices, invent
unsupported grammar, change implementation, or close #96. Preserve all existing
tests and trusted verifiers. Run focused checks, bootstrap, full and compiler
verification from a verified external source-matching archive with external
reports. Record actual results and local isolation limits before opening one
draft.

## Verification

- The focused theory passed all three cases in a byte-matched external snapshot.
  It checks the `DS1002` EOF code, path and full zero-length UTF-16 span, both
  CLI projections and rejected-output absence, and a valid control per line
  ending. No compiler or existing test changed.
- Bootstrap and documentation passed (222 files, 536 local links); the full
  verifier passed 127 automation tests and locked restore. Its pinned MCR image
  pull returned `Forbidden` before isolated compiler verification. Hosted
  exact-head trusted checks and their failure/clean pilots remain required.
- The unchanged compiler verifier exited 0: 18 baseline and 512 feature tests
  (287/225), with all 509 prior feature identities retained and three new
  cases. Feature reports were 362762 and 275619 bytes. All builds and checks
  ran from a verified external source snapshot with external reports.

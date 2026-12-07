# Issue 96: diagnostic compatibility boundary

## Plan before implementation

Base `1c9e863086e9eb8da40d0fc2024e149479029f3e`. The open
[#96](https://github.com/gajo357/dsharplang/issues/96) AC1 asks for stable
codes and source ranges. The prior actor audit explicitly left a reviewed
compatibility policy unresolved; parity tests provide concrete evidence for
supported actors, queues and CLI/API projection. #52 and #53 were closed after
proposal-only work and did not implement HTTP Dispatch or policy syntax.

Write a reviewable, bounded decision for the existing supported diagnostic API:
code identity and evolution, UTF-16 source offsets, one-based displayed start,
input path, and locationless tooling errors. Ground it in current implementation
and named tests. Explicitly distinguish a diagnostic category from a unique
cause, avoid promising message text or immutable whole ranges, and preserve
existing codes and APIs. Define how future intentionally incompatible changes
must be reviewed without inventing future syntax, a location protocol, an LSP
adapter, or implementing or closing #96. This decision is effective on review
and merge, not merely publication.

Map AC1 to code inspection and existing parity/Unicode tests; AC2 and AC3 remain
open except for already merged evidence. Add the decision and update status;
no compiler, test, SDK, workflow or verifier modifications. Execute all checks
from a verified external source-matching archive, with external reports:
`bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, and
`bash scripts/verify-compiler.sh`, plus documentation and diff checks. Record
actual outcomes including any local isolation limitation and require exact-head
hosted checks; leave a draft for independent review without issue closure.

## Verification

- Inspected the public compiler records, lexer, interpolation origin tracking,
  CLI projection and the existing actor, Unicode and backend-reporting tests;
  the decision states a proposed compatibility policy, not new execution
  evidence or an assertion that every diagnostic has a fixed token range.
- In an external source-matching archive, bootstrap passed and documentation
  validation passed for 211 files and 506 local links. The full verifier's 127
  automation tests passed and locked restore completed; the pinned MCR SDK
  image pull then returned `Forbidden` before isolated compiler verification.
  Exact-head hosted checks and trusted pilots remain required.
- The unchanged standalone compiler verifier exited 0 in that archive: 18
  baseline and 504 feature tests (280/224), no skips or failures. The two
  feature partitions retained all corresponding prior test identities;
  reports measured 353558 and 274373 bytes. No compiler or verifier changed.

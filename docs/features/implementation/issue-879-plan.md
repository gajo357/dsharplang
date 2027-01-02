# Implementation plan for issue #879

[Issue #879](https://github.com/gajo357/dsharplang/issues/879) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`81b2bff12efeb80f0851be348fc9a5c967afdb75`. It includes the
[observation contract](issue-875-schedule-driver.md), the
[checked revision transaction](issue-863-plan.md) and the
[internal observation driver](issue-877-plan.md).

## Scope and steps

1. Extend the observed driver with a caller-requested handoff. Sample its
   injected clock once and defer readings behind accepted or committed
   progress. Keep the boundary while finishing already accepted work and
   draining any remaining live prefixes. Keep returning control between
   bounded steps. Explicit observation loss drops the handoff.
2. Resolve the replacement through a ready host in the same intake. Reuse the
   checked replacement transaction with an empty batch and require persisted
   old progress at the handoff boundary. Retain existing definition, binding,
   identity and transaction fences. End observation on the old driver after
   successful activation. The checked replacement starts from its stored
   boundary and uses its own explicit observation.
3. Add feature cases to the approved SQLite driver test group and record
   exactly what the tests cover in implementation status.

Files include the driver, owning intake and bound transaction under
`src/DSharp.Runtime.Sqlite/`, the new observed handoff test suite and implementation
status. No public contract decision is required. Production continuity signals,
automatic wakes, schema changes and closure of #70 remain outside scope.

| Acceptance | SQLite evidence |
| --- | --- |
| Fixed clock boundary and bounded live drain | Change the fake clock between steps, defer a backward reading, and inspect progress and queue count after each prefix. |
| Checked handoff and exact ownership | Reject early or incompatible activation, preserve the old payload at the boundary, and prove that the new revision creates only later occurrences after reopening SQLite. |
| Failure and loss | Roll back a failed replacement binding insert, retry a lost response using persisted state, and end observation before activation to use the existing missed-policy path. Verify queue identity and stale-write fences. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite driver cases,
`bash scripts/verify-sqlite.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record actual results and hosted evidence.

Pinned bootstrap, locked SQLite restore and all ten focused Release driver
cases passed. The three new cases exercise the bounded handoff, wrong intake
and wrong boundary, rollback, an unacknowledged activation, stale progress
and explicit loss followed by missed-policy replacement. The draft records
the full local and hosted results.

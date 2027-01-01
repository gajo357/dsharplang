# Issue #824 · Run pinned generated handlers for SQLite publication deliveries

[Issue #824](https://github.com/gajo357/dsharplang/issues/824) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). The verified base is
`be0a1d1e1af603506661d99aac973001d2507612` on `origin/main`.

## Scope and implementation

1. Expose the checked route's input codec identity alongside the existing
   targeted input/result pair in the host's frozen execution binding.
2. Add an internal SQLite publication executor that shares the checked host
   drain, pinned route lookup, generated actor scope, and owned exit path with
   the targeted executor. Select the source-specific claim and metadata check
   before running any Handle. Explicit ownership recovery remains separate.
3. Use the existing exact block ID and pinned compatibility check for releases.
   Keep the read and release source gates in the SQLite ownership transition.
4. Add core binding and real SQLite execution coverage. Record the tested
   prototype boundary in the implementation status.

The affected components are `CheckedApplicationHost`, the SQLite executor,
intake and blocked-state transition, and the base-owned runtime and SQLite
feature tests. #64 supplies checked generated execution. #812 and #820
supply materialized deliveries and fenced claims, and #822 supplies detached
outcomes. DEC-04 owns the durable publication semantics. No policy,
public API, schema or dependency decisions are needed. Background scheduling,
publication retries and public outcome inspection are separate.

| Acceptance | Evidence |
| --- | --- |
| Execute only the frozen implementation after reopen | Reorder generated specializations, verify the stored stable actor ID, and assert routing predicates did not run again. |
| Preserve independent outcomes and source gates | Execute sibling deliveries, including a generated handler fault and a typed result. Verify receipt, cleanup, and refusal by the other executor. |
| Block missing or incompatible code and release only the exact block | Change the checked pin or input codec across hosts; prove neither default nor peer executes. Restore compatibility and release by the retained ID. |
| Stale execution cannot commit after takeover | Hold a generated handler across explicit lease recovery, complete the successor attempt, then release the old handler and inspect the retained exit. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, `node .github/ai/check-docs.mjs .` and
`git diff --check`. Record exact outcomes in the draft, including any local
limits and hosted results.

## Results

Pinned bootstrap, documentation, locked restore and whitespace checks
passed. Eight focused SQLite cases passed across publication execution,
specialized targeted execution and unconfigured expiry, along with two
core runtime cases for the frozen execution binding and publication
admission. The draft tracks broader local and hosted verification.

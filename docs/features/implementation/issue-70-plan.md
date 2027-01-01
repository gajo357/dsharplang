# Issue #70 — Plan the durable scheduling boundary

[Issue #70](https://github.com/gajo357/dsharplang/issues/70) remains the
implementation parent. The verified base is
`185eff62f5488312cd70f1272a8d822e84a165dd` on `origin/main`.

## Scope, prerequisites and steps

1. Compare the provisional [DEC-08 scheduling section](DEC-08.md#1-proposed-scheduling-contract)
   with the [compiler descriptor](issue-260-plan.md), the
   [durable foreground intake](https://github.com/gajo357/dsharplang/pull/794), and the
   [same-store follow-up transaction](issue-808-plan.md).
2. Prepare a bounded proposal for numeric cron parsing and UTC calendar
   matching. Keep IANA rules and durable queue integration in separate slices.
3. Map #70's criteria to future implementation and verification. No compiler,
   runtime, workflow, dependency, public API or accepted-decision text changes
   belong to this draft.

#260's [merged compiler work](https://github.com/gajo357/dsharplang/pull/261)
checks the raw declaration and message type. It deliberately does not validate
cron syntax. The [merged SQLite follow-up slice](https://github.com/gajo357/dsharplang/pull/809)
provides real before- and after-commit evidence for same-store atomic writes.
It does not own schedules, revision fencing or timed intake. The [merged
Duration boundary decision](issue-79-duration-core-decision.md) and DEC-08 remain
separate inputs to a future application-facing policy surface. The Duration
decision does not implement that surface.

The new [scheduling proposal](issue-70-scheduling-boundary.md) and this plan
are the two affected files. The first implementation child would use
`src/DSharp.Runtime/` and `tests/runtime-features/` under the existing harness.
A later durable child would use `src/DSharp.Runtime.Sqlite/` and
`tests/sqlite-features/` under the existing provider harness.

| #70 requirement | Planned evidence |
| --- | --- |
| AC1: dialect, DST and stable identity | Test exact numeric bounds, field grammar and Gregorian matching first. Test pinned IANA data, gap/overlap behavior, and durable revision-scoped identities in their owning slices. |
| AC2: atomically advance and enqueue | Run real SQLite tests under competing writers with failure injection before committing progress and after committing before acknowledgement. Verify typed queue work and progress together. |
| AC3: recovery policies and normal queue retry | Reopen a real store with a controlled clock and exercise the interval boundaries, clock rollback, each missed-occurrence policy and handler retry without creating another occurrence. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `node .github/ai/check-docs.mjs .`
and `git diff --check`. Future runtime and provider changes additionally use
`bash scripts/verify-runtime.sh` and `bash scripts/verify-sqlite.sh`
respectively. This planning draft provides no executable scheduling evidence.

## Remaining design and implementation work

Review the numeric dialect and UTC calendar slice before implementing it.
IANA rule data selection and version agreement, checked application
registration, the exact same-store revision transaction and occurrence
mapping, and policy execution stay with separate scoped work. Keep #70 open.

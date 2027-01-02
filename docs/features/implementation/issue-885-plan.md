# Implementation plan for issue #885

[Issue #885](https://github.com/gajo357/dsharplang/issues/885) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The base is
`05804b8cfe98e04ddb97e316a7934eb9f67bb4f2` on `origin/main`, including
the [merged wake contract](issue-883-schedule-wake-delivery.md) and
[checked SQLite driver](issue-877-plan.md).

## Scope and steps

1. Create an internal wake integration through the owning SQLite intake.
   The embedding supplies wake registration and explicitly begins one
   observation. The registration's callback requests a turn for that lifetime.
2. Expose an awaitable turn signal. Coalesce callbacks and continuation into
   one pending turn. The embedding admits one bounded driver step at a time
   and may rearm after a returned retry or exception.
3. Close turn admission and invalidate callbacks before settling an admitted
   step on loss. End observation and release its wake registration before the
   next begin. Keep the existing checked driver disk and clock behavior.
4. Add focused SQLite feature tests and record the tested status.

Files are the SQLite intake, the internal driver and new wake integration,
a new SQLite feature test file, and this plan and implementation status.
No other in-flight PR uses these files. Lifecycle integration for replacement,
deactivation and host shutdown, and production continuity, timers, retry
cadence and public registration remain separate contracts or work items.

| Acceptance | Evidence |
| --- | --- |
| Explicit begin and coalesced bounded work | Use a manual wake registration, controlled UTC clock and SQLite progress. Verify silent initial recovery, one signal despite repeated wakes, bounded continuation and a wake during the final step. |
| Observation loss and stale deliveries | Hold an admitted batch at the commit callback during revocation. Verify admission closes before that batch settles, and retained callbacks and turn handles cannot affect a fresh observation. Reopen SQLite to check preserved identities and missed work. |
| Owner controls retry | Create a stale scan and an unacknowledged commit. Verify callbacks cannot retry a failed step until rearmed and retry uses persisted progress and the fixed cutoff. |
| Invalid admission | Reject invalid budgets. Verify registration failure leaves no observation and an ended host binding invalidates pending work. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh` and `bash scripts/verify-sqlite.sh`.
Run focused `dotnet test` with SQLite feature selection and
`--filter FullyQualifiedName~ActorSqliteScheduleWakeTests`.
Verify staged whitespace and record command outcomes and draft PR evidence.

Pinned bootstrap and documentation validation passed. All five focused
SQLite feature cases passed, including a real committed prefix during
revocation and a retry of a lost acknowledgement. Full checks and any
environment limitations are recorded on the draft.

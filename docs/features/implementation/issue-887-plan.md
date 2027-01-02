# Implementation plan for issue #887

[Issue #887](https://github.com/gajo357/dsharplang/issues/887) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`cd78110dbe9fb0acddf45aa203b2750701bf8b81` on `origin/main`. It includes
the [wake contract](issue-883-schedule-wake-delivery.md), the
[wake adapter](issue-885-plan.md) and the
[observed deactivation transaction](issue-881-plan.md).

## Scope and steps

1. Add an internal deactivation operation to the existing wake adapter. Fence
   it by observation identity and suspend turn admission before waiting for
   an admitted step. Recheck ownership after taking the operations lock.
2. Reuse the driver's checked SQLite deactivation. On success, complete the
   observation and release its registration. On a failed or deferred write,
   require explicit rearm while the driver still observes, then use its
   existing reconciliation path. Respect concurrent observation loss.
3. Add a new SQLite feature file with manual wakes and controlled clocks and
   barriers. Record verified behavior in implementation status.

Changes are limited to `ActorSqliteScheduleWake.cs`, a new SQLite feature
file, this plan and implementation status. Replacement wiring, host shutdown,
production timers and public APIs remain separate. No unresolved decision
affects this slice.

| Acceptance | SQLite verification |
| --- | --- |
| Ordered retirement | Hold an admitted live commit, queue a wake and request removal. Check that the wake is withdrawn before the commit settles, only the admitted batch is retained, and stale turns are rejected after the registration is released. Reopen SQLite and check durable retirement and queued identities. |
| Deferred and failed retirement | Use a backward clock reading and a failing retirement write. Check that the binding survives and wakes cannot advance it until explicitly rearmed. |
| Lost acknowledgement | Lose the removal acknowledgement, confirm automatic wakes stay paused, and rearm to detect retirement without generating queued work. |
| Stale lifecycle requests | Revoke an old observation and start another, then verify that the old identity cannot retire the new observation's binding. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, the focused Release SQLite feature cases,
`bash scripts/verify-sqlite.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record local and hosted results.

Pinned bootstrap, documentation validation and locked SQLite restore passed.
The focused Release run passed all nine wake cases, including the four new
deactivation cases. Full verification results are recorded on the draft.

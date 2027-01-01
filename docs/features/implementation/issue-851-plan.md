# Issue #851 — Atomically activate SQLite schedule revisions at a UTC boundary

[Issue #851](https://github.com/gajo357/dsharplang/issues/851) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). Verified main is
`234867c227f271368c45897cd55ee4b80f5c7765`. The
[calendar agreement and recovery contract](issue-841-schedule-calendar-policy.md),
[bounded selector](issue-845-plan.md),
[initial SQLite schedule state](issue-847-plan.md) and
[atomic SQLite enqueue](issue-849-plan.md) are merged.

## Scope and steps

1. Use the existing bounded scan to capture a complete selection under the old
   revision through the activation cutoff. Check the replacement definition and
   bind its supplied rules at that cutoff before opening a write transaction.
2. Within the existing bound SQLite provider, compare the active definition,
   progress and discards against the old snapshot. Reuse the ordinary targeted
   occurrence writer to finalize the old interval through the cutoff. Keep its
   queued work and exact keys, record the retired revision's final boundary and
   discard total, and replace the active definition in the same commit. Start new
   progress at the cutoff and new discards at zero. Refuse reused revisions.
3. Keep the internal source changes under `src/DSharp.Runtime.Sqlite/` and add
   real SQLite cases under `tests/sqlite-features/`. Preserve version 8 and 9
   files and their ordinary recovery path. Update implementation status.
4. Keep removal, stored queue binding, checked startup registration, rule data
   loading and polling separate. No new public API or scheduler is selected.

| Acceptance | SQLite evidence |
| --- | --- |
| Exact ownership boundary | Reopen after activation on a due instant. Verify the old occurrence at the cutoff, the first new occurrence strictly later, and retention of previously queued rows. |
| Pinned revisions and coordination | Use different immutable rule snapshots, refuse incompatible rules, a backwards cutoff, an incomplete scan, stale progress and reuse of a retired revision. Race two replacements from one snapshot. |
| Atomic handoff | Inject a failure during the transition and cancel at the commit barrier. In separate-process tests, stop the writer before and after commit and verify the active revision, old queue work, progress, history and retry behavior through reopening. |

## Verification

Run `bash .github/ai/bootstrap.sh`, documentation and whitespace validation,
focused Release SQLite cases, `bash scripts/verify-sqlite.sh`,
`bash scripts/verify-compiler.sh` and `bash .github/ai/verify.sh`.
Record results and verify the hosted suite on the draft commit.

## Initial results

Pinned bootstrap and locked SQLite restore passed. Documentation validation
passed (290 files and 804 local links), and the diff passed the whitespace
check. A clean Release feature rebuild passed all 16 focused SQLite cases,
including the seven handoff cases and both separate-process commit boundaries.
The first run found a fixture using a subsecond rule coverage bound. The revised
fixture supplies a valid whole-second bound outside the activation range.

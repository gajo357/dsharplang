# Issue #843 — Bind cron calendars to immutable rule snapshots

[Issue #843](https://github.com/gajo357/dsharplang/issues/843) is a child
of [#70](https://github.com/gajo357/dsharplang/issues/70).
Base: `f2cbd4943b6c7f141f3974b63bde89fb6ab8f095` on verified `origin/main`.

## Scope and steps

1. Use the [reviewed calendar policy](issue-841-schedule-calendar-policy.md)
   from [PR #842](https://github.com/gajo357/dsharplang/pull/842) and the
   [numeric parser and UTC predicate](issue-839-plan.md) from
   [PR #840](https://github.com/gajo357/dsharplang/pull/840). Extract the
   shared Gregorian field comparison from `NumericCronSchedule`.
2. Add an internal `ScheduleRuleSnapshot` for a finite projection of UTC
   transition rows, canonical zones and aliases from an explicit source
   release. Copy and validate the input. Identify the exact normalized
   projection using its release and a deterministic SHA-256 fingerprint of
   the coverage, rules and aliases. Use ordinal names and whole-second
   offsets in the recommended TZif range. Keep an explicit coverage margin
   for ambiguous wall minutes near the edges.
3. Bind a cron definition to `ScheduleCalendar` with intrinsic UTC or a
   resolved canonical zone and snapshot identity. Rebinding to a persisted
   identity requires the same canonical zone and actual snapshot. Match a
   supplied UTC instant to its projected Gregorian wall minute and suppress
   any later mapping of a repeated minute, even when the caller starts its
   scan inside the fold.
4. Use `tests/runtime-features/ScheduleCalendarTests.cs` and update
   implementation status for the tested internal boundary. The Berlin
   fixture is a pinned projection of the 2026c `Europe/Berlin` TZif file
   (SHA-256
   `5ee475f71a0fc1a32faeb849f8c39c6e7aa66d6d41ec742b97b3a7436b3b0701`)
   from 2026-01-01 through the end of that year. The test supplies the
   projected rows directly so it is independent of platform timezone data.

| Acceptance | Test evidence |
| --- | --- |
| Intrinsic UTC and exact identity | Existing numeric UTC matching, ordinal aliases, equivalent snapshots in different input order, and unknown, missing or changed snapshot refusal |
| Snapshot stability and coverage | Mutate caller's arrays after construction, reject malformed rule tables and fail outside guaranteed coverage |
| Gregorian civil matching | Match Berlin spring and autumn transitions, an exact fall transition, a non-hour backward transition and a historical sub-minute offset |
| Later mapping within a requested window | Verify neither a Berlin scan starting inside the overlap nor a synthetic half-hour fold emits the later mapping |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-compiler.sh` and `bash .github/ai/verify.sh`.
Record exact-commit CI and any local limitations on the draft.

## Remaining decisions

A production loader, portable data packaging and its supported range
have separate setup and review. Recovery step budgets and selection,
same-store occurrence writes, checked host registration and activation
remain with their own slices. Keep #70 open.

## Results

Pinned bootstrap and documentation validation passed (286 files, 788 local
links). Locked solution restore and all 56 focused Release tests passed,
including all seven snapshot cases and the existing numeric cron cases.
The draft records the full verifier results.

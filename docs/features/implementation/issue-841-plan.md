# Issue #841 — Specify versioned schedule calendars and missed occurrences

[Issue #841](https://github.com/gajo357/dsharplang/issues/841) is a design
child of [#70](https://github.com/gajo357/dsharplang/issues/70). The verified
base is `b0d62abbc6bfc0a75fff198c249248982000c5c7` on `origin/main`.

## Scope and steps

1. Start from the [reviewed scheduling boundary](issue-70-scheduling-boundary.md)
   in [#838](https://github.com/gajo357/dsharplang/pull/838) and the
   [implemented numeric UTC predicate](issue-839-plan.md) in
   [#840](https://github.com/gajo357/dsharplang/pull/840).
2. Specify the proposed rule-data agreement, civil-to-UTC mapping, and bounded
   evaluation of a fixed UTC interval. Use the
   [DEC-08 planning examples](DEC-08.md#1-proposed-scheduling-contract) as
   fixtures, separating behavior that belongs to the next design review
   from the already implemented UTC predicate.
3. Document acceptance evidence and the ordering of follow-on slices. The
   affected files are this plan and the
   [calendar policy proposal](issue-841-schedule-calendar-policy.md).
   The review precedes changes to runtime, dependencies, compiler, store, or
   hosted verification.

| Acceptance | Proposed evidence |
| --- | --- |
| Bind one revision to its exact data | Host-independent UTC, missing zone and mismatched snapshot refusal, defined historical coverage, and upgrade with both revisions available |
| Resolve valid instants with explicit gap and overlap behavior | Pinned Berlin gap and fold, scan beginning inside a fold, test fixture with a non-hour offset change |
| Bound selection for a fixed recovery interval | Exact endpoints, backdating, three policies, inclusive age boundary, strict count, cancellation, and continuation equivalence with exact discard counts |
| Leave durable state consistent | Separate SQLite child verifies atomic enqueue, revision handoff, concurrent replay and restart from persisted progress |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Verify exact-commit hosted checks on the draft.
The examples are design acceptance fixtures for later implementation.

## Remaining decisions

A subsequent implementation child must identify the portable rule-data source,
exact artifact revision and supported range, and obtain a separately scoped
setup review if a new package is needed. Checked host registration, persisted
schedule progress, occurrence-to-queue mapping, and activation remain with
their owners. Keep #70 open.

Pinned bootstrap and documentation validation passed, including 285 files
and 786 local links. The draft PR records the full verifier results.

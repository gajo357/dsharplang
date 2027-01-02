# Implementation plan for issue #883

[Issue #883](https://github.com/gajo357/dsharplang/issues/883) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`0aaf4b47f367a3a507faf2fa8126ac13713302e0` on `origin/main`. It includes
the [observation contract](issue-875-schedule-driver.md), [driver](issue-877-plan.md),
[observed replacement](issue-879-plan.md) and
[observed deactivation](issue-881-plan.md).

## Scope and steps

1. Specify ownership and revocation of one observation in its ready host.
2. Define how a wake requests a bounded serialized step, when continuation
   can be posted, and how late callbacks and lifecycle changes are fenced.
3. Record deterministic acceptance cases for the later implementation in the
   [proposal](issue-883-schedule-wake-delivery.md).

Only this plan and the proposal are in scope. The proposal describes the
embedding boundary around the existing internal driver. It leaves public
registration, platform continuity signals, wake cadence, transient error
delay, and distributed ownership to their own reviews.

| Acceptance | Later implementation evidence |
| --- | --- |
| Explicit begin and loss | Use distinct manual observation lifetimes and compare delayed versus interrupted wake behavior against the same UTC readings in SQLite. |
| Bounded serial execution | Drive coalesced callbacks and continuations manually; verify at most one driver step per turn and no lost outstanding wake. |
| Lifecycle and stale callbacks | Control dispatch and commit barriers, revoke observation before a queued turn, and run stop or replacement on either side of an admitted step. Verify persisted progress and occurrence identities after reopening. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record the results in the draft. These
checks verify documentation and guard regressions. The deterministic
wake cases belong to the later implementation.

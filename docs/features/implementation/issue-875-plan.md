# Issue #875 — Specify observation for a checked SQLite schedule driver

[Issue #875](https://github.com/gajo357/dsharplang/issues/875) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`a5100cc9d3ddb601bdb0b854a20edb7e8e11eea3` on `origin/main`.
The [recovery-to-live contract](issue-869-schedule-due-and-missed.md),
[live selector](issue-871-plan.md), and [live commit](issue-873-plan.md)
are merged prerequisites.

## Scope and steps

1. Describe how one trusted embedding grants and ends observation of an
   already active revision in its owning ready host. Specify the boundaries
   between that embedding, its injected UTC clock, and the driver.
2. Define how bounded caller-driven steps retain a fixed cutoff, resume on
   contention and reconnect recovery with live work. Describe interaction with
   the existing activation and deactivation transactions.
3. Map each boundary to deterministic tests for the implementation.
   Keep the plan and the [proposed contract](issue-875-schedule-driver.md)
   together in one draft.

Only these two documentation files are in scope. The later implementation
would use internal checked intake operations and the existing bounded scans.
The public registration API, automatic ticking, production continuity signals,
and distributed ownership are deferred. This proposal would not close #70.

| Acceptance | Proposed verification for a later implementation |
| --- | --- |
| Explicit observation and trusted UTC cutoffs | Startup, delayed wake and explicit loss at the same fake clock reading produce the expected recovery and live intervals. Repeat with a backward clock. |
| Bounded continuation and retry | Manually drive small evaluation steps and bounded prefixes with changing clock readings. Inject stale progress, cancellation and a failure on each side of commit. |
| Lifecycle and durable queue behavior | Serialize controlled replacement and deactivation against pending steps. Reopen SQLite and compare committed progress, discard count, occurrences and queue identity. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record actual local and hosted results
in the draft. These checks validate the documentation and regressions.
The driver tests described here belong to the later implementation.

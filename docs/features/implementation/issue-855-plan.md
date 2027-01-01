# Issue #855 — Specify checked host binding for durable schedules

[Issue #855](https://github.com/gajo357/dsharplang/issues/855) is a design
child of [#70](https://github.com/gajo357/dsharplang/issues/70). The verified
base is `08a09cb6f4c276a48e13a7deb8cc7d324db5052f` on `origin/main`.

## Scope and prerequisites

1. Trace the [checked Cron descriptor](issue-260-plan.md), the
   [frozen host's target selection](issue-806-plan.md), and the
   [checked codec interface](issue-814-plan.md). Identify which facts the source
   already proves and which require a host or store check.
2. Inspect the merged SQLite
   [initialization](issue-847-plan.md), [occurrence commit](issue-849-plan.md),
   [revision handoff](issue-851-plan.md), and [deactivation](issue-853-plan.md).
   Specify how later code would pin a checked target and payload alongside the
   calendar and preserve that binding through the existing transactions.
3. Write the [checked binding proposal](issue-855-schedule-binding.md) for
   review. It and this plan are the only affected files. The proposal uses the
   existing host and targeted intake interfaces as inputs.

| Acceptance | Design evidence |
| --- | --- |
| Explicit checked registration and inert metadata | Trace the descriptor, explicit target declaration, frozen registry and existing codec. Distinguish source errors from host and store validation. |
| Stable durable definition | Specify the definition's identity and comparison across restarts, the lifecycle boundaries for a changed definition and the treatment of legacy unbound rows. |
| Preserve atomicity and queue behavior | Map rejection, concurrency, restart and isolated outcomes to concrete future runtime and real SQLite cases. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record the actual results and the exact-commit
hosted checks on the draft. This child adds design evidence only.

Source spelling, the public API, production rule data and normal polling
remain separate decisions. This child does not close #70.

Pinned bootstrap, documentation validation (293 files and 819 local links)
and whitespace validation passed. The draft PR records the complete local
and hosted evidence for the published commit.

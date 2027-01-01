# Issue #857 — Freeze checked cron bindings during host startup

[Issue #857](https://github.com/gajo357/dsharplang/issues/857) implements the
first startup slice of [#70](https://github.com/gajo357/dsharplang/issues/70)
from verified main `224e7c9fdfe5c028e034691ba49e572b3f87efae`.

## Scope and dependencies

The [reviewed binding boundary](issue-855-schedule-binding.md) connects the
compiler's [checked descriptor](issue-260-plan.md) to the default executable
target of a frozen host. The trusted embedding projects the already checked
descriptor into the internal startup model. Use the existing targeted input
codec and stable target/implementation IDs. The numeric parser, immutable
calendar and recovery policy are already merged in #839, #843 and #845.

1. Snapshot inert, actor-local descriptor metadata with checked host routes.
2. Accept explicit schedule declarations for the same application and targeted
   store through a separate internal startup entry. Preserve the signatures
   that existing embeddings use. Resolve the descriptor and the exact typed
   executable route, reject incompatible declarations, and prepare the calendar.
3. Encode once with the bound input codec and freeze an owned payload snapshot
   before publishing host readiness. Keep the schedule registry host-local.

Affected files are the internal runtime host and its schedule types, one
runtime feature test file, this plan, and implementation status. Compiler
emission, public source spelling, durable definition writes, retry policy
persistence, occurrence execution, IANA loading and polling stay in later
scopes. No existing test or verifier needs modification.

| Acceptance criterion | Runtime evidence |
| --- | --- |
| Explicit opt-in and exact actor, target, input and store scope | Inert descriptor, missing descriptor and incompatible startup cases, no host readiness, provider acquisition or enqueue after refusal. |
| Supported calendar and codecs | Valid UTC and pinned fixtures, malformed cron, missing or mismatched rule data, encode-only codec, specializations and encoding failure. |
| Immutable host-local definition | Observe copied registration metadata, stable identities and contract/payload bytes only after readiness. Verify one encoding, no handler calls, host isolation and shutdown. |

## Verification

Run pinned `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release runtime tests, the full
`bash scripts/verify-runtime.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record observed outcomes on the plan and draft.

Pinned bootstrap, locked solution restore, documentation validation (294
files, 822 local links) and all 46 focused Release runtime tests passed.
The focused run included inert descriptors, incompatible application/store
and target declarations, UTC and pinned calendar bindings, Unit encoding
and immutable payload readback across two hosts. The draft records complete
exact-commit verification as it finishes.

The first hosted SQLite run exposed a parameter count mismatch in the
existing startup calls made by reflection. The repair keeps both original
signatures and adds a separately named entry for schedules. All 46 focused
runtime cases and the four unchanged SQLite publication cases passed after
this repair. The complete SQLite rerun uses the original verifier.

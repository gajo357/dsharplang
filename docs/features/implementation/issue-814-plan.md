# Issue #814 · Accept checked host publications into SQLite

[Issue #814](https://github.com/gajo357/dsharplang/issues/814) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Base
`c77f9b0125028b7baa1f8915904b3a6f3877deea` on verified `origin/main`.

Build on the [DEC-04 contract](DEC-04.md#publication-and-detached-delivery),
checked selection in #806, durable SQLite acceptance in #810, and independent
expansion in #812. The host already binds stable target and implementation IDs
for targeted work and freezes separate subscription declarations.

## Implementation

1. Add a typed internal publication admission operation to
   `CheckedApplicationHost`. Hold the existing host admission count through
   commit. Require its own bound store and encode the message through a supported
   typed input codec. Pass the immutable request and deferred selection callback
   to the store.
2. Reuse checked subscription selection. Validate the subscription and bound
   route input contracts, then resolve each selected route to the existing
   durable public target and implementation IDs. Fail the complete set if any
   binding or predicate fails.
3. Implement the internal store operation on `ActorSqliteTargetedIntake` through
   the existing publication intake for the same file and application. This
   preserves matching retry, conflict, rollback and uncertain commit semantics.
4. Add tests against the real SQLite provider and update the implementation
   status. The stored contract is the message input, independent of any
   recipient's result type.

| Acceptance | Evidence |
| --- | --- |
| Freeze all explicitly registered compatible recipients | Use several checked routes with distinct result types, a specialized recipient, and a direct-only route. Verify stored stable IDs and encoded input. |
| Commit before returning, including an empty set | Read the durable publication and its frozen recipients when admission returns. Verify zero invocations and no actor construction. |
| Reject invalid admission without writes | Exercise a predicate fault, incompatible route input, wrong store and host shutdown. |
| Reuse after uncertain acknowledgement and registry change | Lose the acknowledgement after commit, reopen through a changed host, verify the same publication identity and old pins without selection. Changed payload conflicts. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
`node .github/ai/check-docs.mjs .` and `git diff --check`.
Run the focused provider cases and record actual local and hosted results.

## Boundaries

The trusted embedding supplies a stable submission ID and typed codec to this
internal operation. Public Dispatch wiring and its context source, automatic
expansion, claims, subscriber execution and retry policy activation remain
separate. No schema, dependency, public API or language change.

## Results

Pinned bootstrap, locked SQLite restore and Release build, documentation
validation, and whitespace checks passed. All six focused SQLite cases
passed, including checked selection against independent routes, durable
retry through a replacement host, and shutdown while waiting for the commit
acknowledgement. The draft PR records the broader verification and any
environment limits.

The first hosted base-harness run passed compiler coverage and refused the
core runtime change because new cases were only in the SQLite suite.
`CheckedPublicationAdmissionTests` now proves exact Unit encoding, stable
host selection, and deferred selection on retry in the core runtime harness.
The focused case passed and trusted runtime staging found the new feature with
all existing features preserved.

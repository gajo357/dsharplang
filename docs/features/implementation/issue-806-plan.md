# Issue 806 · Select one checked implementation per frozen subscription

Base `6b6862ffc92e347408479b83e15a827afb77cd5d` on `origin/main`.
[#806](https://github.com/gajo357/dsharplang/issues/806) is a child of
[#242](https://github.com/gajo357/dsharplang/issues/242).
[#783](https://github.com/gajo357/dsharplang/pull/783) supplies ordered checked
selection and [#805](https://github.com/gajo357/dsharplang/pull/805) supplies
validated subscription metadata. The adopted actor handoff defines independent
selection for every matching subscription.

## Steps and affected files

1. In `src/DSharp.Runtime/CheckedApplicationHost.cs`, take the ready registry
   under the existing admission gate and keep that admission until selection
   finishes. Reuse the immutable subscription and route snapshots.
2. Match the exact checked CLR message type. Run the existing typed selector
   for every matching subscription, keeping its ID, input contract, requested
   target and selected Handle metadata. Carry each route's own result type.
3. Return an immutable complete snapshot on success, including an empty set
   when nothing subscribes. If a select fails, report the refusing subscription
   and return no partial results. Keep actor execution, encoding and dispatch
   outside this path.
4. Add checks under `tests/features` for generated predicates and under
   `tests/runtime-features` for selection and admission. Update the
   implementation status with tested behavior.

| Acceptance | Evidence |
| --- | --- |
| Select independently using the existing order | Two hosts with different orders exercise first-match and all-false fallback through compiled recipes. Several subscriptions can name one target. |
| Keep each exact message contract and route result | Runtime assertions cover differing result types, another message type, and direct-only routes. |
| Fail closed | A throwing predicate returns no partial selection or fallback. No actors or codecs run during preflight. |
| Honor the host lifetime | Before readiness and after shutdown selection is unavailable. An admitted selection drains before provider release. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused
compiler and runtime tests, documentation validation and `git diff --check`.
Record actual local and hosted checks separately.

Pinned bootstrap, locked restore and Release solution build passed. All 18
focused runtime cases and nine focused compiler cases passed with guarded
TRX, including the generated subscription host and selector regressions.
Documentation validation and `git diff --check` passed. The draft PR records
the broader local verifiers and hosted checks once those results are known.

## Decisions and boundaries

This is internal selection metadata. [#69](https://github.com/gajo357/dsharplang/issues/69)
owns payload validation, public dispatch, durable identities, atomic acceptance
and fan-out. The order between subscriptions does not define delivery order.
No new language syntax, persisted metadata, dependencies or public API.

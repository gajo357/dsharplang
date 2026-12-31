# Issue 804 · Validate and freeze checked host subscriptions

Base `4e12e30a24d610cec8e6dafd1b873dd8a228043b` from `origin/main`.
[#804](https://github.com/gajo357/dsharplang/issues/804) is a scoped child of
[#58](https://github.com/gajo357/dsharplang/issues/58).
[#803](https://github.com/gajo357/dsharplang/pull/803) supplies the checked
subscription recipes. [#793](https://github.com/gajo357/dsharplang/pull/793)
supplies multiple typed routes and a host-local readiness gate. Reuse the
existing checked input codec bindings and the DEC-07 startup order.

## Work

1. Carry subscription ID, public target and checked CLR message type from the
   generated recipe into the internal host declaration. Resolve one explicit,
   decodable existing input codec for each subscribed message type.
2. Snapshot declarations and validate identities, targets, exact message
   types and codec bindings while validating routes. Reject duplicate ordinal
   IDs application-wide and conflicting codec identity or schema before
   reading settings or opening the provider. Keep the original strings.
3. Freeze immutable subscription metadata alongside the existing ready
   registry. Lookup uses the host's readiness gate and stops with admission.
   Preserve targeted routes, candidate order, provider ownership and teardown.
4. Add tests under `tests/runtime-features/` for assembled runtime errors and
   snapshot isolation, and one under `tests/features/` for generated startup.
   Keep the implementation in `CheckedApplicationHost.cs` and update the
   implementation status with tested behavior.

| Acceptance | Evidence |
| --- | --- |
| Bind generated subscriptions to the exact public targets and messages | Two generated hosts register explicit subscriptions to one message and an unsubscribed route. Inspect preserved IDs and types only after readiness, with no provider reads or actor execution. |
| Reject invalid declarations before external work | Runtime tests supply duplicate, malformed, wrong-target and wrong-type entries, or missing, encode-only and conflicting codecs. Settings enumeration and provider acquisition remain unused. |
| Freeze and isolate | Runtime tests mutate the embedding list after validation, then confirm the frozen entries remain unchanged. Independent hosts can reuse an ID. Stopping one invalidates only its own lookups. |
| Keep delivery outside the registry | Never invoke the codec, candidate predicate, actor or dispatcher during registration. Retain existing startup and targeted-route regression tests. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh`.
Run focused new runtime and compiler feature tests, documentation validation
and `git diff --check`. Record local and hosted evidence separately.

The pinned bootstrap, locked restore, and Release solution build passed.
The focused runtime run passed 20 cases, including the assembled-registry
negative tests and Unit and flat-record subscriptions. The compiler feature
run passed 21 cases, including generated startup on two real checked hosts
and the existing registration tests. Both focused runs passed TRX validation.
The short-checkout runtime verifier passed both baseline tests and all 575
runtime feature cases. The new compiler fixture sits with the other
subscription tests in the N–Z report partition so the larger A–M report
keeps its existing size guard. Documentation validation and `git diff --check`
passed. The PR records the broader verifier results.

## Boundaries

This internal registry admits the existing checked Unit and flat-record input
codecs. Broader codec support, public host activation, selection, migration
and durable intent delivery remain with #58, #78, #242 and #69. No new source
syntax, dependencies or persisted contract names are required by this slice.

# Issue 131: LogEvent and structured-field proposal

## Plan before drafting

Base: `b7d072ea3f397fdaf6f043a3bdc14b415de0bef0`.
[#131](https://github.com/gajo357/dsharplang/issues/131) requires a minimal
LogEvent/LogOutputError schema and named-field lowering before implementation.
Draft an independently reviewable proposal grounded in the existing pipes and
logging target, not a new logger or an adopted public API. #131 stays open.
Implementation still requires applicable #10 setup, #78 codec/Option decision,
#79 standard values, #45 resource safety and other issue dependencies. #132 owns
Logger delivery and #91 owns runtime instrumentation. Do not imply those gates are
satisfied or redefine their behavior.

Draft `issue-131-logevent-proposal.md`. Distinguish requirements already in the
imported target from proposed representations and unresolved decisions. Describe
an explicit immutable recursive value/field model, null versus missing, numeric
precision and size/depth handling, the event envelope, LogOutputError categories,
compile-time template checking and once-only named-field evaluation, scope
snapshot/cleanup and host isolation. Provide illustrative non-normative examples,
error and boundary cases, and a criterion-to-evidence handoff to compiler/runtime
and real provider owners. Specify a concrete reviewable candidate but do not
select syntax, public signatures, codec representation, package or dependencies.

Only this plan and proposal change; preserve source, tests, dependencies, trusted
verification and implementation status. Run bootstrap and full verifier in the
actual Git checkout, guarded compiler/runtime/SQLite checks in a fresh short
snapshot, and an exact-base isolated compiler attempt. Record actual outcomes
and limitations.

## Verification

- Bootstrap and documentation checks passed (154 files, 338 local links).
  The full verifier ran in the Git checkout and all 77 automation tests passed;
  its isolated compiler restored but the pinned MCR pull returned `Forbidden`
  before container execution. This is not an isolated-test pass.
- Guarded runtime passed 2 baseline and 393 features (509,652-byte feature
  report); SQLite passed 1 baseline and 56 features. Guarded compiler passed
  18 baseline and all 432 features in identity-checked 246/186 partitions
  (314,617 and 230,717 bytes). No existing test or guard was changed.
- The exact-base compiler verifier from `b7d072ea3f397fdaf6f043a3bdc14b415de0bef0`
  restored, then the pinned MCR image pull returned `Forbidden` before container
  execution. Hosted exact-head isolation remains required.

This proposal does not adopt a public schema, implement Logger or its codec,
close #131, or satisfy its implementation prerequisites.

## Structured-template field matching proposal

The separately scoped [plan](issue-131-template-matching-plan.md) and
[proposal](issue-131-template-matching-proposal.md) address the previously open
structured-field comparison and matching rule. The proposal is not effective
until reviewed and merged, changes no compiler/runtime behavior, and does not
complete #131 or its setup, codec, resource-scope or delivery prerequisites.

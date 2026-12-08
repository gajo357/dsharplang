# Host startup graph: planning boundary for #58

**Status: reviewable implementation planning, not a host implementation or a
new public contract.** [#58](https://github.com/gajo357/dsharplang/issues/58)
owns startup validation, host-local registry freezing and lifecycle. This note
maps its acceptance criteria to the adopted [DEC-07](DEC-07.md) startup
requirements and the [actor handoff](../DSharp_Actor_Runtime_Instructions.md).
The [plan](issue-58-plan.md) records the base, paths and verification.

## Inputs and boundaries

The future host needs checked target/contract references, ordered candidate
recipes, explicit subscriptions, declared dependencies and separately approved
policy capabilities. Target registration alone is not a subscription; an
ordered specialization is not an independent public target unless explicitly
registered. Source locations can support diagnostics, but display names alone
are not proof of nominal compatibility or durable identity. Metadata
inspection must not execute Handle or acquire a resource.

The owner closed #54 after registration proposal work; its checked receiver and
recipe emission are not implemented at this base. Subscription and provider
binding representations, stable identity encoding and host API are also not
settled by this note. The existing internal
[`AttemptExecutionCatalog`](../../../src/DSharp.Runtime/AttemptExecutionCatalog.cs)
is a caller-supplied selected-attempt lookup, not a host registry, source
metadata bridge or live ownership check. Treating its dictionary as #58's
completed registry would skip validation and lifecycle requirements.

## Validation before acquisition

A host-local startup candidate must be validated as a whole before admitting
work or starting resource factories. Required checks include duplicate target,
candidate and subscription identities; contract and predicate signatures;
subscription-to-message and public-target compatibility; missing or ambiguous
typed bindings; dependency cycles; and requested policy guarantees unsupported
by the selected provider. Static source checks and dynamic host checks may
overlap, but neither may assume the other has run for unchecked dynamic input.
Do not execute selection predicates as a substitute for signature and purity
validation. Predicate rules and actual selection remain #242.

Graph validation should report a safe dependency path for a cycle, without
printing resolved secrets or resource contents. A lazy marker cannot conceal a
cycle or authorize undeclared dynamic resolution. An invalid candidate must not
leave a partially published registry. Exact error representation, identity
comparison and supported provider capabilities remain to be selected with their
owning contracts; tests must not turn illustrative strings into a durable ABI.

## Startup, rollback and publication

After validation, initialize only ready eager nodes: a node may start after all
its declared prerequisites completed successfully, while independent ready
nodes can overlap. Explicit barriers should demonstrate overlap rather than
relying on elapsed time. Registration declares recipes; it does not itself run
handlers. Admission and publication of the usable registry wait until every
required eager dependency and startup step succeeds.

On a startup fault or cancellation, stop launching dependents, signal and await
all already-started work, then release every successfully acquired resource
exactly once in reverse dependency order. A factory that acquires only a partial
resource before failing must clean that partial acquisition itself. A dependency
cannot be released while an initializing consumer still uses it. Startup's
primary failure and cleanup failures must remain distinguishable with sensitive
contents redacted. This startup aggregation requirement does not change #45's
separate C#-style scoped `using` exception precedence. Cancellation is a signal,
not evidence that foreign work stopped; a nonterminating initializer cannot be
reported as safely cleaned merely because a deadline expired.

Only a fully validated, successfully started host can expose its frozen,
application-local registry. A failed attempt must not be usable; an explicit
subsequent host start owns a fresh attempt and must not inherit outstanding work
or resources. Shutdown stops admission before releasing dependencies, awaits
owned work, and releases consumers before the dependencies they still need.
The exact host states and public operations are not selected here. #132 owns the
Logger's bounded delivery and output lifecycle; #93 owns health and bounded
draining. Neither a host test nor this plan establishes durable fencing or
restart safety, which remain with #64 and the store owners.

## Test handoff

Use test-owned inert descriptors, factories and barriers in the enabled runtime
harness. Preserve all trusted baseline tests and require new runtime-feature
coverage; do not turn test-only descriptors into a public registration surface.

| Scenario | Observable requirement |
| --- | --- |
| Duplicate or invalid target, candidate, subscription, binding, cycle or unsupported policy | Validation fails before any acquisition, Handle or accepted work; no partial registry is exposed. |
| Two independent prerequisites, then a dependent | Both independent starts enter before either gate is released; the dependent enters only after both succeed. |
| One start fails while an independent start is suspended | No dependent starts; cancellation is signalled and suspended work is awaited before any dependency it uses is released. Every successful acquisition releases once. |
| Cleanup failure during rollback | Primary startup failure and cleanup failure are separately observable without leaking secret values; every other eligible cleanup is attempted. |
| Two hosts and a late registration attempt | Distinct host-local inputs and resources remain isolated, and an attempted mutation after freeze cannot affect either registry. |
| Target, specialization and explicit subscription | No implicit target or subscription appears; independent routes progress subject only to implemented policy. Competing replicas of one named subscription represent one logical subscription, not duplicate registrations. |

Future integration tests must consume the actual checked recipes and provider
contracts once those exist. They must cover partial acquisition, cancellation,
shutdown and generated host binding, as well as the trusted runtime and
compiler checks. No result in this planning document claims those tests or the
production host already exist.

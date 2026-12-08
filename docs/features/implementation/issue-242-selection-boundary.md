# Specialization selection: planning boundary for #242

**Status: reviewable implementation planning, not a new syntax or a selection
implementation.** [#242](https://github.com/gajo357/dsharplang/issues/242)
consumes checked, frozen route metadata and selects one implementation for a
public target. This note maps its acceptance criteria to the adopted
[actor handoff](../DSharp_Actor_Runtime_Instructions.md#3-default-actors-and-specializations).
The [plan](issue-242-plan.md) records scope and verification.

## Inputs and validation

A future host-local route needs a public/default actor, its nominal Handle
input and declared result contracts, and one flat ordered list of candidate
implementations. Each candidate needs the same Handle contracts and its own
`canHandle(input): bool`. The default is the final fallback and does not require
a predicate. A specialization does not inherit private state or become a
standalone route merely because it appears in a list. A separate registration
is required for an independently callable target.

The owner closed #54 and #58 after bounded slices; their checked recipe emission
and production frozen registry are not implemented on this base. The
[#54 registration decision](issue-54-target-registration-decision.md) describes
a source shape but does not supply the receiver or host metadata bridge. The
internal [dependency graph](../../../src/DSharp.Runtime/HostDependencyGraph.cs)
validates topology only; the internal
[`AttemptExecutionCatalog`](../../../src/DSharp.Runtime/AttemptExecutionCatalog.cs)
looks up a caller-supplied recorded implementation, not a registered public
route. Neither chooses a specialization or proves a live claim.

Static checks should resolve actor and contract identities using existing
imports, reject wrong or missing predicate signatures and incompatible Handle
input/result types, and reject statically visible duplicate or nested entries.
Dynamic startup validation must reject remaining conflicts and unsupported
cases before admission. The actual checked metadata, identity encoding and
static/runtime split remain open; source names alone are not proof of nominal
compatibility or stable persisted identity.

## Predicate boundary

The handoff requires a cheap, deterministic, side-effect-free predicate over
immutable input. Resource access, actor dispatch, ambient time/randomness and
mutation cannot be treated as pure merely because the result type is `bool`.
A helper's signature alone is not proof of purity: permitted calls need their
own verified effect closure, including transitive calls and cycles. An
unsupported or unresolved effect must not be silently accepted as pure.

The existing compiler's bounded pure actor-message check is evidence for that
specific message-construction subset, not a general `canHandle` verifier. A
future implementation must select and document which pure expression forms and
helpers are supported, how recursion and unresolved/foreign calls are handled,
and where diagnostics point. This note does not adopt a helper subset, promise
that termination can be proven generally, or authorize arbitrary code to run
while inspecting metadata.

## Selection and downstream ownership

For one public-target submission before acceptance, evaluate candidate predicates
in registration order; stop at the first `true`. If every predicate returns
`false`, select the default. A predicate fault rejects routing instead of being
treated as `false`; it must not select a later candidate or invoke a Handle.
Exactly one selected body runs after the owning admission/execution path has
accepted and pinned the selection. A later fault, timeout or business rejection
does not cause fallback or re-evaluation of predicates.

Each explicitly registered subscription performs selection independently
within its own public target. Selecting an implementation for one subscription
does not suppress another subscription's delivery, and registering a target
alone does not subscribe it. #61 owns durable targeted acceptance and pinning;
#69 owns publication fan-out; #64/#65 own execution and retry; #66 owns shared
public-target ordering and concurrency. A local selector test cannot establish
their storage, restart, retry or scheduling guarantees.

## Test handoff

| Scenario | Future observable evidence |
| --- | --- |
| Two matches in one route | Predicate counters show registration order and short-circuit after the first match; only the selected Handle executes. |
| All false or a predicate throws | All-false selects the default once; a thrown predicate rejects routing without evaluating later predicates or invoking any Handle. |
| Invalid declarations and metadata | Reject missing/wrong predicates, nominal Handle mismatches, duplicates, nested entries and unauthorized standalone targets at the applicable static or startup boundary. |
| Direct and transitive effects | Reject prohibited resource, dispatch, ambient and mutation paths through permitted helpers, plus unsupported or unresolved effects; accept only explicitly supported immutable-data controls. |
| Two hosts and multiple subscriptions | Distinct frozen host inputs remain isolated; each explicit subscription selects independently and no implicit target or subscription appears. |
| Fault after selection and later retry | Integration owned by #61/#64/#65/#69 proves the stored selection survives retry or registry change without fallback or an implicit re-route. |

Use controlled test descriptors and counters before the real registry exists,
but label them as local algorithm evidence only. Future implementation must
consume actual checked recipes and host validation, preserve existing compiler
and runtime tests, and run the trusted checks. No evidence in this document
claims that metadata, predicate purity, a production selector or durability is
already implemented.

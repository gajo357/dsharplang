# Explicit actor registration boundary for #54

**Status: unadopted proposal; no registration syntax, recipe or runtime
behavior is implemented here.** [#54](https://github.com/gajo357/dsharplang/issues/54)
owns checked registration recipes for public actors, ordered specializations,
explicit subscriptions and resource bindings. The [plan](issue-54-plan.md)
records the scope and verification. This document does not close #54 or choose
source spelling, a stable identity algorithm, provider forms or a public host
API.

## Existing evidence and boundaries

The [actor handoff](../DSharp_Actor_Runtime_Instructions.md#3-default-actors-and-specializations)
requires an explicit public/default target, one flat ordered specialization
list and a default fallback. Each specialization has the same Handle input and
result, an applicable `canHandle`, and its own resource declarations. A
specialization is not a separate public target unless explicitly registered.
The handoff's `Register`, `SpecializeWith` and `SubscribeTo` examples are
illustrative, not implemented syntax.

[#51](https://github.com/gajo357/dsharplang/issues/51) supplies checked actor
Handle, dependency and source metadata. Checked Queue/Event/Cron/HTTP candidates
do not register routes or subscriptions. The owner closed
[#52](https://github.com/gajo357/dsharplang/issues/52) and
[#53](https://github.com/gajo357/dsharplang/issues/53), but HTTP Dispatch and
codec behavior and checked policy metadata are not implemented by those
closures. The owner-closed [#240](https://github.com/gajo357/dsharplang/issues/240)
provider cutover likewise cannot be treated as implemented solely because a
proposal landed. This document depends on none of those missing implementations.

At compiler source matching base `8fe4b6e2a20e8ac0c901eeb332cfb5d7c97ebb8b`,
an actor with one typed Handle and an otherwise empty `main` passed `dsharp
check`. Replacing the empty body with the illustrative bare call below was
rejected at `Register` with DS2009 (`Unknown function`):

```text
module Demo
type Message { value: int }
actor Worker { Handle(message: Message): int { message.value } }
fn main(): Unit { Register<Worker>()
 () }
```

This is a bounded observation about that input, not an approved spelling, a
registration implementation, or proof about every possible source form.

## Candidate representations

| Form for review | Potential benefit | Questions still open |
| --- | --- | --- |
| Compiler-recognized application wiring calls | Keeps configuration in code and can retain ordered source references. | Exact receiver, lifetime and call grammar; how ordinary application effects remain separate from inert recipe construction. |
| A constrained code declaration lowered to recipes | Can expose a finite static set for earlier diagnostics. | Exact declaration grammar, module visibility, composition and metadata compatibility. |
| A host-facing generated recipe assembled from checked source | Makes the host consume typed target, subscription and resource references. | Exact public/internal API and how unresolved dynamic values are validated without executing handlers or acquiring resources during inspection. |

These are alternatives for discussion, not an adopted choice. Imports and
installed packages must not register actors by themselves. Registration of a
target alone must not imply any subscription. A descriptor or generated recipe
must not be represented as an activated host, accepted work or a running actor.
Ordinary application wiring remains code; this proposal introduces no external
configuration language or discovery convention.

## Candidate checked information

- **Public target and candidates.** Preserve a resolved public/default actor
  reference, its checked Handle contract and source locations, plus ordered,
  flat specialization references. The default remains the fallback, and no
  candidate becomes a standalone route without its own explicit registration.
  Do not use display-name equality as proof of nominal type or durable identity.
- **Static checks and deferred checks.** Where declarations are statically
  known, reject duplicate targets/candidates, nested lists, non-actors,
  incompatible Handle input/result identities and missing or incompatible
  `canHandle` signatures. A signature alone does not prove predicate purity;
  the accepted predicate subset and its checks must be defined and tested with
  [#242](https://github.com/gajo357/dsharplang/issues/242). Dynamic values,
  unresolved dependencies and host-local conflicts remain for
  [#58](https://github.com/gajo357/dsharplang/issues/58) to validate before
  admission, rather than being silently accepted as valid by a source-only test.
- **Subscriptions.** Preserve each explicit subscription identity, message
  contract and associated public target independently of replica count.
  Distinct subscriptions are not alternative implementations of one another;
  selection applies within each target. The identity's exact representation,
  namespace and migration rules remain open. [#69](https://github.com/gajo357/dsharplang/issues/69)
  owns publication, frozen fan-out and recovery.
- **Resource recipes.** Preserve checked dependency and explicit binding
  references without invoking a handler or acquiring a resource while inspecting
  metadata. Exact provider construction, ownership transfer and binding syntax
  remain open under #45, #58 and the provider owners. A recipe does not prove
  that a resource is available, fresh or safe to retain across an actor wait.
- **Policy, HTTP and codec.** Keep a place for independently approved policy
  and transport information without inventing its current representation.
  Unsupported provider guarantees must be rejected by the host before admission.
  An HTTP candidate is not a route, and an Event candidate is not a subscription.
  Do not claim codec compatibility or select a Dispatch response mapping here.

## Acceptance-to-evidence handoff

| #54 concern | Evidence needed before an implementation claim |
| --- | --- |
| Explicit, flat target recipes | Compile valid default/ordered specialization examples and reject duplicates, nested lists, wrong actor kinds, incompatible Handle signatures and unimported or ambiguous references with source locations. Preserve existing actor tests. |
| Predicate and selection boundary | Check the adopted `canHandle` signature and approved purity subset; show that a specialization has no implicit standalone target. #242 separately proves first-match selection, default fallback and fault behavior. |
| Explicit subscriptions | Check message identity and public target compatibility, duplicate identities and no implicit subscription from a target or trigger. Later #69 tests independent subscribers and competing replicas against real publication semantics. |
| Resources and host isolation | Verify recipe emission does not run a Handle or acquire a resource. Later #58/provider tests cover missing and ambiguous bindings, initialization/cleanup and independent concurrent hosts. |
| Identity and dependent metadata | Test exact resolved cross-module identities, source spans and the finally adopted policy/transport metadata without claiming unimplemented codec, HTTP Dispatch or provider-cutover behavior. |

Before implementation, select the exact code form, enabled paths, checked
identity and metadata representation, static versus startup validation split,
and resource/policy interfaces. Verify actual dependent implementations rather
than using closed issue state as their substitute. Preserve existing tests and
trusted checks. This proposal alone satisfies no implementation acceptance
criterion and adopts no new rule.

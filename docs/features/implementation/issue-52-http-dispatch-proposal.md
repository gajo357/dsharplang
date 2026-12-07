# HTTP Dispatch contract boundary for #52

**Status: unadopted proposal; no new descriptor or runtime behavior.**
[#52](https://github.com/gajo357/dsharplang/issues/52) owns checked trigger
contracts. The [parent plan](issue-52-plan.md) and [#264 plan](issue-264-plan.md)
leave an HTTP Dispatch form open. This proposal isolates the choice needed for
that form; it does not close #52, change syntax, implement a receipt type, or
claim an HTTP endpoint can run.

## Existing evidence and the gap

- [#262](https://github.com/gajo357/dsharplang/issues/262) and
  [#264](https://github.com/gajo357/dsharplang/issues/264) check inert direct
  HTTP **Invoke** candidates. A named binder has a logical intrinsic
  `Result<HandleInput, BindingError>` and explicit mappers target a selected
  response type. Plain/Unit Handle results use three function references;
  intrinsic Result-valued Handle results use four. These are compiler metadata,
  not registered routes or callback execution.
- [#277](https://github.com/gajo357/dsharplang/issues/277) exercises explicit
  targeted Invoke and Dispatch of Queue/Event-triggered actors against a fake
  dispatcher. [#241](https://github.com/gajo357/dsharplang/issues/241) is
  closed, but the implemented Dispatch receipt remains opaque: source-level
  receipt annotations, construction and storage are not supported. A runtime
  test object is not itself proof of durable acceptance.
- [DEC-05](DEC-05.md#responses-and-failure-boundaries) says an Invoke endpoint
  maps its Handle value and business error, while a Dispatch endpoint maps the
  durable acceptance receipt and admission failures. It does not freeze the
  descriptor spelling, receipt-facing source API or admission error type.
  The existing three-/four-reference arity therefore cannot safely select
  Dispatch by itself, and the Handle result cannot stand in for a receipt.

At base `708853b62d6e8ca46682880cf91c029a8401e46b`, the existing
[`http-plain-contract.ds`](../../../examples/http-plain-contract.ds) passed
`dsharp check`. Replacing only `trigger Http<Response>` with the illustrative
`trigger HttpDispatch<Response>` was rejected at that token with DS1002. A
separate `fn map(receipt: InvocationReceipt): int { 1 }` was rejected at the
parameter type with DS2011. These checks demonstrate current limitations, not
recommended syntax or a stable diagnostic policy.

## Choices to resolve

| Choice | What it makes explicit | What remains to decide |
| --- | --- | --- |
| Separate Dispatch descriptor | The source descriptor identifies acceptance rather than Handle completion before mapper checking. | Exact spelling, metadata variant and a source-safe receipt/admission mapping contract. The illustrative spelling above is not implemented or adopted. |
| Explicit mode on one HTTP descriptor | Invoke and Dispatch share binder checking but have distinct checked mapper requirements. | An unambiguous mode representation that cannot be confused with existing function references or their three-/four-argument forms. |
| Select the operation in registration | Keep a transport candidate independent of operation until an explicit application recipe selects it. | How #54 represents and validates the choice without making imports or a descriptor register a route; the compiler must still reject incompatible mappings. |

Any selected form needs an explicit operation in checked metadata. It must not
infer the operation from Handle's return type, mapper count, declaration order,
or a function name. The reviewed Invoke forms and their metadata remain intact.
No option above selects an endpoint path, a response status, a serialization
format, a universal error union or a public callback signature.

## Invariants for a future implementation

1. The declared binder must provide the exact checked Handle input or a typed
   binding failure, as in the existing direct-binder slice. Preserve nominal
   identities, imports, shadowing, duplicate diagnostics and source spans.
   Preprocessing composition belongs to [#83](https://github.com/gajo357/dsharplang/issues/83).
2. A successful Dispatch response may be produced only after the actual
   dispatcher has established acceptance. It must not wait for, interpret or
   fabricate the actor's later value or business error. A fake test receipt is
   evidence of the test boundary only; it is not evidence of durability.
3. Binding, admission, runtime fault and cancellation outcomes remain distinct.
   An uncertain acknowledgement must not be represented as a known rejection or
   silently retried as a fresh operation. The exact admission failure contract
   belongs to [#61](https://github.com/gajo357/dsharplang/issues/61), and any
   receipt-facing source type or projection requires its own reviewed boundary;
   a same-named user declaration must not be mistaken for that intrinsic type.
4. Authentication and authorization remain explicit, including any check at
   admission. A mapping must not expose a receipt, identity or protected status
   solely because a caller supplies an untrusted identifier. Request-scoped
   proof must not be serialized as message data. DEC-05 owns these boundaries;
   this proposal introduces no new authorization mechanism.
5. No descriptor implicitly registers an actor, subscription or route. #54 owns
   registration; [#81](https://github.com/gajo357/dsharplang/issues/81) and
   [#82](https://github.com/gajo357/dsharplang/issues/82) own host/binding
   behavior. [#78](https://github.com/gajo357/dsharplang/issues/78) was closed
   by the owner, but its codec is not implemented by that closure; no accepted
   payload is claimed serializable here.

## Acceptance-to-evidence handoff

| Concern | Evidence needed before an implementation claim |
| --- | --- |
| Distinct checked operation | Valid Invoke and Dispatch descriptors for the same actor retain distinct metadata and exact source locations; malformed, duplicate, shadowed, unimported, ambiguous and incompatible mapper references fail with located diagnostics. Existing Invoke tests remain intact. |
| Correct value boundary | A Dispatch mapping accepts only the separately approved receipt representation; a Handle value or business error cannot substitute. Invoke keeps its existing plain, Unit and intrinsic Result mapping rules. |
| Acceptance and faults | In a controlled host, hold fake acceptance pending and show no success response before it completes; distinguish rejection, uncertain outcome, cancellation and fault. A production durability claim additionally requires #61's real acceptance evidence. |
| Explicit activation and privacy | Descriptor-only compilation creates no route or subscription. Later host tests check explicit registration, authorization, and one response without leaking protected receipt/status data. |
| Codec and transport | Do not claim encoding, HTTP status/body behavior, wire compatibility or runtime delivery without their actual owner implementations and trusted tests. |

The next implementation slice must first resolve the operation selector and
receipt/admission mapping boundary. Its plan should specify exact paths,
accepted and rejected signatures, metadata and trusted tests without relaxing
the existing compiler, runtime or verification guards. This proposal alone
does not satisfy #52's remaining acceptance or its codec gate.

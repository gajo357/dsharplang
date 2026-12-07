# Checked actor policy metadata for #53

**Status: unadopted proposal; no policy syntax, metadata or enforcement is
implemented here.** [#53](https://github.com/gajo357/dsharplang/issues/53)
owns the compiler boundary for target-wide execution policies and optional
tighter implementation constraints. The [plan](issue-53-plan.md) records this
scope and verification. This document does not close #53 or choose field
names, limits, defaults, provider behavior or a public runtime API.

## Existing boundary

[#51](https://github.com/gajo357/dsharplang/issues/51) supplies checked actor
input, result and source identity. The owner closed
[#52](https://github.com/gajo357/dsharplang/issues/52), whose checked trigger
candidates are compiler metadata; that closure did not implement the HTTP
Dispatch descriptor or the codec. Policy checking can be designed against the
checked public target without assuming those missing behaviors exist.

[DEC-04](DEC-04.md#ordering-policies-waits-and-cancellation) applies ordering,
FIFO, per-key exclusion and admission constraints to the public target across
selected implementations. It requires finite configured retry attempts and
bounded delay arithmetic, persisted next eligibility, and startup rejection
when a provider cannot enforce a requested guarantee. It deliberately sets no
universal attempt count, capacity, timeout, delay or retention default. A
business `Result.Error` is a completed answer, not an execution-fault retry.
[#53](https://github.com/gajo357/dsharplang/issues/53) further specifies that a
maximum attempt count includes the initial attempt.

At compiler source matching base `27431a48cfd3faa8564905b44197ea0d94c42cb0`,
the following illustrative input was rejected at the opening policy brace
with DS1002 (`Expected '(', found '{'`). This is a current parser observation,
not approved policy grammar or a stable diagnostic contract.

```text
module Demo
type Request { value: int }
actor Worker { policy { timeout: 1 } Handle(message: Request): int { message.value } }
```

## Candidate checked model

For discussion, keep three separately identifiable layers in compiler output:

1. **Public target policy.** An explicit checked description of requested
   ordering/concurrency, admission and execution-fault retry constraints,
   attached to the resolved public target and the source locations of the
   relevant declarations. The same public policy identity follows each
   selected implementation and each targeted operation or delivery to that
   target. This is not a route registration or runtime permit.
2. **Implementation constraints.** Optional additional bounds, attached to
   the selected implementation without replacing the public guarantee. An
   omitted override must remain distinguishable from a separately specified
   value until inheritance/default rules are adopted. A tighter implementation
   constraint may restrict execution, but cannot weaken or bypass a public
   ordering, concurrency or admission guarantee.
3. **Required store capabilities.** A checked description sufficient for a
   later host to validate whether the configured provider can enforce the
   chosen deployment-wide guarantee. The compiler cannot infer actual provider
   capability from a source declaration. [#54](https://github.com/gajo357/dsharplang/issues/54)
   and [#58](https://github.com/gajo357/dsharplang/issues/58) own registration
   and startup validation; a missing capability is not silently degraded to a
   per-host guarantee.

Possible representations include a discriminated policy record per target,
separate checked constraint records linked by target identity, or a validated
declaration transformed into equivalent internal metadata. The choice, public
spelling and metadata compatibility rules remain open. None is an instruction
to create a mailbox, execute a handler or start a retry timer.

## Questions for a bounded implementation

| Question | Required boundary before implementation |
| --- | --- |
| Ordering and keys | Define the accepted target-wide and per-key forms, exact key eligibility and how a key is derived from immutable input. Do not assume that global FIFO and an arbitrary keyed constraint can be compared as simple numbers. Later execution uses committed acceptance order, not wall-clock arrival. |
| Limits and overrides | Freeze supported fields, types and positive/finite bounds. Specify what omission means and how duplicate, unknown and incompatible declarations are diagnosed. Reject or defer any override whose preservation of the public guarantee cannot be proved; do not pick an overload by declaration order. |
| Retry | Specify the accepted finite attempt count, bounded delay/backoff/jitter forms and configuration identity without introducing a universal default. The first attempt counts. Preserve the selected implementation and persist next eligibility in the runtime owner; do not retry a business error as a fault. |
| Metadata and identity | Define the resolved target/implementation references, source spans, absence versus explicit values, and stable policy identity/version requirements. Do not equate a display name or unvalidated source text with a durable identity. |
| Capability and startup | Map each supported guarantee to explicit provider requirements and fail startup when the actual selected provider cannot meet them. Do not claim that a compiler descriptor proves deployment-wide coordination or external-effect fencing. |

These are proposed questions, not adopted answers. In particular, no key
function syntax, policy precedence, cross-provider capability schema or precise
upper bound is selected. [#61](https://github.com/gajo357/dsharplang/issues/61)
owns durable admission; [#64](https://github.com/gajo357/dsharplang/issues/64)
through [#67](https://github.com/gajo357/dsharplang/issues/67) own execution,
retry, ordering/concurrency and cancellation behavior. A wait timeout is not
proof that accepted work stopped, and a store lease does not fence external
side effects.

## Acceptance-to-evidence handoff

| #53 concern | Evidence needed for an implementation |
| --- | --- |
| Typed fields and bounds | Positive and negative compiler/CLI tests for every adopted field, exact type and boundary, duplicate/unknown member, omission and invalid combination, with located diagnostics and checked metadata. |
| Public versus implementation policy | Tests for multiple implementations under one target, preserved public identity and accepted tighter bounds; reject weakening and unprovable comparisons. Test cross-file identity and ambiguity without claiming actual scheduling. |
| Retry classification | Checked retry metadata distinguishes execution faults from normal business `Result.Error`. Runtime tests in the owning issues separately prove attempts, persisted eligibility, no fallback and restart behavior. |
| Provider capability | Host tests reject unsupported provider guarantees before admission; compiler-only tests do not establish provider conformance, durable acceptance or deployment-wide ordering. |

A future implementation must first select the exact supported subset, paths,
spelling, comparison rules and testable metadata; preserve current actor and
trigger tests and all trusted verification. Closing an upstream planning issue
does not establish its unimplemented behavior. This proposal alone satisfies no
implementation acceptance criterion and adopts no new rule.

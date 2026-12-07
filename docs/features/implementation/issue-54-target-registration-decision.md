# Public target registration spelling for #54

**Status: proposed decision, effective only after review and merge.** This
bounded decision selects a source shape for explicit public targets and their
ordered specializations. It does not implement that shape or complete
[#54](https://github.com/gajo357/dsharplang/issues/54). The earlier
[comparison](issue-54-registration-proposal.md) remains useful context; the
[plan](issue-54-target-registration-plan.md) records this slice.

## Decision

On a checked application-configuration receiver supplied to application
startup, use a `Register` member with one explicit actor type argument and no
value arguments. Zero or more `SpecializeWith` members on that registration
add one explicit actor type argument each, in source order:

```text
config.Register<InvoiceActor>()
    .SpecializeWith<CreditInvoiceActor>()
    .SpecializeWith<ForeignInvoiceActor>()
```

`config` is an illustrative local name, not a keyword or a process-global
registry. This spelling adapts the [adopted actor handoff](../DSharp_Actor_Runtime_Instructions.md)
to the existing generic-call shape. The configuration receiver's exact nominal
type, import, acquisition and host startup API are not selected here. Those
must be decided and implemented before this example can execute. The receiver
must be the checked configuration capability for the current application, not
an arbitrary value merely named `config`.

The initial supported form is a complete registration expression used as a
startup statement. `Register` establishes the target and final fallback;
`SpecializeWith` adds alternatives, not new targets. Its intermediate
registration value is a compiler-controlled construction handle: it may be
used only to complete this chain, and cannot be saved, returned, captured,
published or passed to ordinary functions. A future decision may expand this
surface. Executing ordinary configuration code remains ordinary code; the
checked registration metadata and recipe emission themselves must not invoke a
handler or acquire an actor resource. This decision does not require all
application startup effects to be statically evaluated.

## Name resolution and validation

- Resolve each type argument using existing imports and nominal actor identity;
  reject unknown, ambiguous, inaccessible or non-actor types. The compiler must
  recognize these members only on the dedicated checked configuration or
  registration receiver. A local variable or user type named `config`, and an
  unrelated user member with the same name, retain ordinary resolution; spelling
  alone must not activate a built-in. Type argument count and value argument
  count are exact. There is no inference from a later message or route.
- The registered actor supplies the public target and checked Handle input and
  result. Each specialization must have the same resolved input and result,
  and a compatible `canHandle(message): bool` as required by the handoff.
  An ordinary signature is not proof of purity: the approved predicate subset
  and execution behavior remain under [#242](https://github.com/gajo357/dsharplang/issues/242).
- Reject duplicate statically known public registrations, repeated candidates,
  the default repeated as a specialization, incompatible signatures and nested
  specialization chains with source locations. A candidate has no independent
  public target unless explicitly registered in a separate statement. A bare
  `Register` is valid, with an empty candidate list and the default fallback.
- Emit a typed, inert recipe with resolved target, checked Handle contract,
  ordered candidate references and source locations. Resolved compiler symbols
  are not a proposed durable identity encoding. Runtime selection, dynamic
  conflicts and unsupported host capabilities are validated by their owning
  issues before admission; never silently treat an unvalidated dynamic value as
  statically valid. No handler runs or actor resource is acquired by emitting or
  inspecting this recipe.

[#58](https://github.com/gajo357/dsharplang/issues/58) owns the frozen host
registry and startup validation. This decision neither supplies that registry
nor asserts that every composition of runtime configuration can be checked at
compile time. If a required static identity is unavailable in this bounded
form, reject that form rather than guess an identity.

## Explicitly separate work

This decision does not choose `SubscribeTo` spelling, subscription identity,
resource or provider binding syntax, HTTP routes, policy fields, codec behavior,
or how startup obtains a configuration receiver. Registering a target alone
does not subscribe it or expose an HTTP route. The owner-closed #52, #53 and
#240 proposal work did not implement those independent facilities; #58, #69 and
#242 remain separate owners. No old worker or service surface is removed by this
document.

## Evidence required for implementation

Add new feature tests and preserve existing tests and trusted verification:

1. Compile a bare default and an ordered chain with imported cross-module actor
   types; inspect emitted target, contract, ordered candidate identities and
   source locations. Test a separately registered specialization and show that
   the first registration did not create that public target or a subscription.
2. Reject wrong argument counts, unknown/non-actor types, duplicate target and
   candidates, nested chains, incompatible Handle contracts and missing or
   mismatched `canHandle`. Check ambiguity and user-defined receiver/member
   precedence. Reject an escaped or captured construction handle.
3. Demonstrate that metadata inspection and recipe emission do not call a
   handler or acquire actor resources; later host tests must separately verify
   startup validation and host isolation. #242 owns selection execution and
   predicate purity evidence, and #69 owns delivery behavior.

At base `048ef70cb432b333c32432e33006471c4d95b054`, a user record receiver
calling `config.Register<Worker>()` is rejected with DS2018; it is not an
application configuration capability. A local identifier spelled `app` is
currently rejected by the parser as reserved. Neither probe demonstrates
implementation of the proposed form, and the chosen receiver variable name is
not part of the language contract.

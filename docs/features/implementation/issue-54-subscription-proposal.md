# Explicit subscription registration for #54

This proposal defines the first compiler slice for explicit event subscriptions.
Its source spelling and recipe contract take effect after review and merge.
The [issue plan](issue-54-plan.md#propose-explicit-subscription-registration)
records the reviewed base and verification.

## Declaration and identity

Extend the existing checked `Register` chain in the startup entry. Each
`SubscribeTo` clause supplies one explicit message type and one string
literal containing the application-owned subscription ID. Place subscription
clauses after the optional ordered `SpecializeWith` clauses. For example,
given two public actors with an exact `InvoiceCreated` Handle input, use the
following two startup statements:

```text
config.Register<SendInvoiceEmailActor>().SubscribeTo<InvoiceCreated>("billing.email")
config.Register<UpdateInvoiceIndexActor>().SubscribeTo<InvoiceCreated>("billing.index")
```

Keep the existing checked receiver, top-level statement placement and
non-escaping construction handle. Ordinary methods named `SubscribeTo` on
other receivers keep their current lookup. A bare `Register` may still have
specializations and supplies an empty subscription list.

An explicit ID lets an application retain delivery identity through an actor
or module rename. Deriving it from the target and message would give the
compiler less syntax to check, but would couple persisted delivery identity
to implementation names and leave no way to distinguish two registrations
for the same target and message. Declaration order is also unstable across
source edits. Use the decoded literal as an opaque, ordinal identifier across
the application. Require a well-formed, non-whitespace value without NUL,
consistent with existing targeted identity validation. Apply no trimming,
normalization or case folding. A duplicate ID is an error even across
different targets or messages. Distinct IDs on one target denote distinct
subscriptions. Reusing an ID to redirect an existing logical subscription
needs an explicit host migration decision. Already accepted publications
retain their frozen recipients.

## Compiler checks and recipe

- Resolve the message with the existing module and type rules. Require exact
  type identity with the registered default actor's checked Handle input,
  including the applicable closed type arguments. Use the existing message
  root and immutability checks. CLR type similarity and display names carry
  no authority. Codec and contract schema eligibility remain host checks.
- Diagnose the offending identifier, type argument or literal for a missing
  or malformed ID, duplicate ID, unknown or incompatible message, unsupported
  argument shape, or misplaced clause. Show the expected Handle input on a
  mismatch. A subscription belongs to the public target at the root of its
  chain. Candidate-only actors remain without standalone registrations.
- Associate each checked subscription with its literal ID, resolved message
  and public target, and source locations. Emit the same typed references
  alongside the existing ordered candidate recipes. Keep the business result
  type on the target. Inspection and emission perform zero provider opens,
  predicate or Handle calls, and dispatches. Source order may aid diagnostics
  and inspection. Delivery ordering stays with runtime policy.

The first implementation can be confined to the startup resolver and typed
recipe in `src/DSharp.Compiler/StartupRecipes.cs`, startup type resolution in
`src/DSharp.Compiler/MultiFileResolver.cs` as needed, and startup recipe
emission in `src/DSharp.Compiler/Compiler.cs`. Add
`tests/features/SubscriptionStartupRecipeTests.cs` and
`examples/explicit-startup-subscriptions.ds`, then update the issue plan
and [implementation status](../DSharp_Implementation_Status.md) with actual
evidence. Preserve the current provider count, dependencies and trusted
verification.

## Verification and downstream ownership

| Boundary | Evidence |
| --- | --- |
| Valid declaration | Compile two subscriptions to one message, a separate unsubscribed target, and two distinct IDs under one target. Inspect exact ID, resolved message, public target and locations. Execute the inert configuration with counters for provider, predicate and Handle calls. |
| Invalid declaration | Check duplicates across targets, blank and NUL IDs, a computed ID, wrong argument counts and clause order, incompatible nominal messages, and an ordinary receiver control. Reject a bare subscription and any attempt to escape the registration handle. |
| Host startup · [#58](https://github.com/gajo357/dsharplang/issues/58) | Validate the complete assembled subscription set, exact message codec and stable target mappings before acquisition. Freeze a host-local snapshot. Check duplicate declarations and independently configured hosts. |
| Selection · [#242](https://github.com/gajo357/dsharplang/issues/242) | Select independently for each subscription against its frozen target chain. Keep the independently checked candidate order and predicate fault behavior. |
| Durable publication · [#69](https://github.com/gajo357/dsharplang/issues/69) | Exercise zero, one and multiple recipients and competing replicas. Verify atomic or recoverable acceptance, detached delivery identity by the publication and subscription ID pair, and restart with a changed registry. |

This proposal leaves HTTP routes, new policy fields, host migration,
codec registration and delivery behavior to their existing owners. It is a
planning slice of [#54](https://github.com/gajo357/dsharplang/issues/54).

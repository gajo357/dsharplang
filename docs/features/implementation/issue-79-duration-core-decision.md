# Duration construction and tick access: bounded decision for #79

This is a proposed decision for the first `Duration` value slice of
[#79](https://github.com/gajo357/dsharplang/issues/79). It takes effect only
when this decision is reviewed and merged under the standing workflow. It does
not implement the type, claim #79 is complete, or require an extra human
sign-off after that workflow. [DEC-01](DEC-01.md#standard-values-and-minimum-apis)
already adopts signed 64-bit elapsed 100 ns ticks and the `fromTicks` and
`ticks` operations. [#522](https://github.com/gajo357/dsharplang/issues/522)
provides the exact embedded-resource staging setup, and the reviewed
[binding proposal](issue-79-duration-binding-proposal.md) records the remaining
lookup and representation choices.

## Decision on merge

- `import Duration` makes a compiler-owned nominal `Duration` type and its
  standard construction/accessor surface available in that file. The type is
  an immutable value containing exactly one signed `long` tick count. Internal
  CLR and generated names, fields and storage are not public API. It is not a
  user record, a foreign mutable object, a clock or a resource capability.
- `Duration.fromTicks(value)` accepts one non-nullable `long` and yields a
  standard `Duration`; after the same explicit import, ordinary unqualified
  `fromTicks(value)` follows the existing imported-function lookup rules.
  Existing numeric rules apply: do not add implicit integer widening, generic
  overloads or conversion from text. Every signed 64-bit value, including both
  endpoints, constructs without overflow or normalization. The argument is
  evaluated once; its fault propagates before construction.
- For a standard `Duration` receiver, `value.ticks()` is the standard accessor
  and returns the exact original `long`. Treat it as a real member for the
  existing member-before-extension rule; an unrelated extension cannot
  silently replace it. Evaluate the receiver once and propagate its fault.
  No static accessor, first-class method-value, pipe or partial-application
  extension is selected by this slice merely because a spelling is imaginable.
- `==` and `!=` between two standard `Duration` values compare their complete
  tick counts. No implicit comparison or conversion with `long`, a user record,
  a calendar value or a foreign value is added. Existing numeric rules and
  generated evaluation order remain unchanged. This slice does not select
  ordering, arithmetic, parsing, formatting or nullable/transport semantics.

## Lookup and compatibility

The standard type/module participates only when explicitly imported; without
that import, existing source including a user-declared type called `Duration`
continues to mean what it meant before. Apply the existing separate type and
module lookup rules: a local user `Duration` type remains that user type, not
the standard nominal type, and a user module named `Duration` retains ordinary
user-module precedence. A declaration in a different module does not alter
an unrelated file's type resolution; an explicitly imported same-named user
module still follows its ordinary precedence. A value returned by the standard
factory stays distinct from a same-named user type; mixing them must be rejected
without displaying private generated identities. Existing direct
members retain their normal priority over extensions, and ambiguous
unqualified imported functions must be diagnosed rather than guessed.

This policy is grounded in current behavior rather than an assumed new module
system. On base `3ec393b0ccdc3708a733a7cac11104b7708a9b7b`, a disposable
ordinary `Meter` module containing a same-named record, `fromTicks` and a
`ticks` extension checked and compiled with an importing caller, and an
independent host observed result `1`. Its unqualified imported call also
checked. Without the import, the qualified call failed with `DS2032`. A local
same-named user type coexisted with the qualified imported factory; assigning
the imported nominal result to that local type failed. These probes concern
ordinary user declarations, not an existing standard `Duration` implementation.

## Bounded implementation and acceptance after adoption

The implementation is a distinct, individually scoped #79 child. Before
starting it, record its issue link, these exact files and existing pinned
requirements in that child's scope. The allowed code paths are
`src/DSharp.Compiler/Prelude/Duration.ds` and the necessary binding/lowering in
`src/DSharp.Compiler/Compiler.cs`; add focused tests at
`tests/features/DurationValueTests.cs` and
`tests/features/DurationDiagnosticsTests.cs`, an issue-specific plan, and the
implementation status. Keep .NET SDK `11.0.100`, the existing locked test
packages, `Result.ds`, the #522 resource staging and all trusted verifier and
workflow inputs unchanged. A need for another source path, dependency, language
primitive or automation change requires its own scoped decision before editing.

| Acceptance | Required evidence |
| --- | --- |
| Signed identity | Execute factory/accessor for zero, positive and negative values and both `long` endpoints; compare to independent host `long` values and verify two separate constructed values compare by ticks. |
| Evaluation and faults | Generated execution proves factory argument and accessor receiver run once, in order, with faults propagated and no conversion to a business `Error`. |
| Lookup and nominal safety | Test explicit and unqualified imports, no-import failure, user type and user module collisions, imported-function ambiguity, normal member/extension precedence, cross-module type identity and readable rejection of mixed user/standard types. Preserve the previously successful user record. |
| Boundaries | Test unsupported argument types, arity and implicit numeric conversions and ensure compiler/CLI diagnostics agree without output artifacts. Preserve all prior tests and behavior. |

Run the existing bootstrap, full verifier and guarded compiler suite; run the
focused generated-execution and CLI diagnostics tests, compare prior test
identities, and require the exact-head hosted trusted checks and their real
failure/clean pilots. Establish an actual named failing test followed by a clean
run. Preserve the untracked checkout `r/` by running builds in a source-matched
external archive. This decision neither changes setup nor counts a proposal as
implementation evidence.

Parse/format, checked addition/subtraction/negation, nullable and collection
integration, all other #79 value families and every codec, durability or host
binding remain outside this decision. #79 remains open until its own full
acceptance is met. After this decision is merged, no further decision is needed
for the bounded construction/accessor scope, but the child issue must still
record its exact files, existing pins and actual prerequisites before dispatch.

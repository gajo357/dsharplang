# Current actor and trigger diagnostic baseline for #96

**Status: historical measured baseline, not a new diagnostic contract.** This
audit records the CLI at the exact base below; its observations and remaining
work describe that time, not every later change. For the current acceptance
map and owner-closed proposal boundaries, see the
[evidence reconciliation](issue-96-acceptance-evidence.md).
[#96](https://github.com/gajo357/dsharplang/issues/96) seeks consistent CLI and programmatic diagnostics, including a distinction between malformed implemented syntax and unsupported draft syntax. At this audit's base its explicit implementation dependency [#52](https://github.com/gajo357/dsharplang/issues/52) remained open. The audit samples the already-merged [actor contract #51](https://github.com/gajo357/dsharplang/issues/51) and [queue-binding #256](https://github.com/gajo357/dsharplang/issues/256) slices. It changes no diagnostic code, message, syntax, compiler, test or API and does not close #96 or satisfy #52.

At base `4c420ef543c9e6cfc3d2de751b863abec9d08224`, build with `dotnet build src/DSharp.Cli/DSharp.Cli.csproj --no-restore --configuration Release --nologo` using the pinned .NET SDK. Save each block below under its indicated filename in one directory, then run `dotnet <checkout>/src/DSharp.Cli/bin/Release/net11.0/dsharp.dll check <filename>` from that directory. The displayed filenames in the results assume those relative paths; line and column are the CLI's displayed start location, not a claim about the full programmatic range.

## Inputs

`missing.ds`:

```text
module Demo
type Request { value: int }
actor Worker { helper(value: int): int { value } }
```

`mismatch.ds`:

```text
module Demo
type Request { value: int }
type Other { value: int }
actor Worker { trigger Queue<Request>("q") Handle(message: Other): int { 1 } }
```

`unknown.ds`:

```text
module Demo
type Request { value: int }
actor Worker { Handle(message: Request): int { message.value } }
async fn use() { await Dispatch<Missing>(Request { value = 1 }) }
```

`malformed.ds`:

```text
module Demo
type Request { value: int }
actor Worker { trigger Queue<Request>() Handle(message: Request): int { 1 } }
```

`policy.ds` is deliberately only policy-shaped text; it is not a claim that this spelling is approved policy grammar:

```text
module Demo
type Request { value: int }
actor Worker { policy { timeout: 1 } Handle(message: Request): int { 1 } }
```

`valid.ds` is a positive check-only control:

```text
module Demo
type Request { value: int }
actor Worker { trigger Queue<Request>("q") Handle(message: Request): int { message.value } }
```

## Observed CLI output

The five invalid inputs exited 1 and printed one diagnostic each to standard error; the positive control exited 0 with no output. These are observations for the exact inputs and base, not a promise that a code is exclusive to one error or stable across future changes.

```text
missing.ds(3,7): DS2042: An actor requires exactly one Handle with one typed message parameter.
mismatch.ds(4,30): DS2043: Queue input must match Handle. Expected Handle(Other): int declared at mismatch.ds(4,44).
unknown.ds(4,33): DS2048: Actor Dispatch requires a visible actor target.
malformed.ds(3,39): DS1002: A queue binding requires a string-literal queue name.
policy.ds(3,23): DS1002: Expected '(', found '{'. Only supported expressions and local let bindings are accepted.
```

For this sample, malformed queue syntax and policy-shaped input both use `DS1002`; the latter message does not say whether policy syntax is unsupported. This is a concrete #96 AC2 review gap, not proof that every unsupported draft form is indistinguishable. [#53](https://github.com/gajo357/dsharplang/issues/53) separately owns execution-policy support and spelling. This audit must not invent the correct policy spelling, assign a new public code, or classify other inputs by analogy.

## Evidence and remaining work

- The existing [actor contract tests](../../../tests/features/ActorContractTests.cs) exercise invalid Handle shapes; [queue contract tests](../../../tests/features/QueueContractTests.cs) cover mismatched payload diagnostics, expected Handle text and source locations; [targeted dispatch tests](../../../tests/features/TargetedDispatchEntryTests.cs) cover invalid targets and messages. The manual CLI observations above supplement those tests; they do not claim every scenario, exact range, or programmatic API was newly tested here.
- #96 AC1 still needs a reviewed stable-code/range policy and programmatic/CLI parity across the supported shared semantic model. AC2 needs an explicit distinction for applicable unsupported forms and generated-C# failure handling. AC3 still needs the complete required invalid-contract and policy-member coverage. Existing tests and codes must be preserved unless the owning change has an explicitly reviewed compatibility decision.
- The valid sample proves only `check` accepts that descriptor at this base. It does not execute an actor, admit a queue item, validate production registration, implement policy or demonstrate runtime durability. #52's remaining work, #53's policy decisions, and any editor or language-server setup remain separate gates.

The [plan](issue-96-plan.md) records commands, checked scope and limitations. A later implementation must use a reviewed contract, add focused new tests and run the trusted checks; this baseline does not itself select new diagnostic wording or codes.

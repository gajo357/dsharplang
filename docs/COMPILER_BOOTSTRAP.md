# Executable compiler bootstrap

This document records the original compiler bootstrap and its evidence. Later
merged slices implement more than the original grammar; use the current
[implementation status](features/DSharp_Implementation_Status.md) and
[implementation sequence](features/implementation/DSharp_Implementation_Sequence.md)
to determine what is tested and what remains provisional.

## Original approved boundary

The setup task authorizes a C# compiler, hand-written lexer/recursive-descent
parser, syntax tree, binder with a typed model, readable C# generation and SDK
compilation. It does not authorize the full language or a runtime framework.
The syntax handoff's selected requirements supersede older conflicting baseline
examples; provisional syntax outside this slice is not silently finalized.

The original bootstrap grammar was:

```text
file     = "module" identifier function+ EOF
function = "fn" identifier "(" ")" ":" "int" "{" decimal-integer "}"
```

Identifiers use ASCII letters/underscore followed by ASCII letters/digits/underscore;
language keywords cannot be identifiers. Decimal literals in this slice are
nonnegative digits in 0..2147483647. Negative/suffixed/hex literals, parameters,
imports, expressions, block comments and multiple modules were outside that slice,
not decisions rejecting those features for the eventual language. Whitespace and
`//` comments are accepted. Every source token must be consumed. Multiple uniquely
named functions are supported within the single module. Public generated methods
are accessible through `DSharp.Generated.Module.function()`. A generated base
container avoids C# type/member collisions without restricting D# names; CLR
layout and development CLI names are provisional implementation details.

## Pins and reproducibility

`global.json` pins .NET SDK 11.0.100 with roll-forward disabled and net11.0 targets.
The compiler and core runtime projects have no NuGet package references. The
optional SQLite runtime project pins `Microsoft.Data.Sqlite` as recorded in the
[SQLite setup plan](features/implementation/issue-10-plan.md). Tests use xUnit 2.9.3,
xunit.runner.visualstudio 3.1.5 and Microsoft.NET.Test.Sdk 17.14.1, with exact direct
version ranges and checked-in `packages.lock.json` transitive versions/content hashes.
These provide ordinary VSTest discovery and TRX rather than a custom test runner.
Dependency changes require separate human review. The Unlicense is preserved.

Run `bash scripts/verify-compiler.sh` for locked restore, Release build, actual
VSTest execution, and strict nonzero/all-passed TRX validation. Reports are in
`artifacts/compiler/`; `COMPILER_REPORT_DIR` selects another output directory.
The script fails on missing/zero/skipped/failed or inconsistent results.
Run the existing `.github/ai/bootstrap.sh` and `.github/ai/verify.sh` separately
for documentation and automation regressions.

## Original bootstrap acceptance evidence mapping

| Criterion | Executable evidence |
| --- | --- |
| Restore/build | verify-compiler.sh, locked package restore and Release solution build |
| Parse/type resolution | ParserPreservesFunctionAndLiteral, SemanticBindingResolvesIntBeforeEmission |
| Generated execution = 42 | GeneratedCodeBuildsAndReturns42 builds an SDK project, loads its assembly and invokes the public method; includes Demo.answer |
| CLI | documented check/compile commands, smoke-tested with examples/answer.ds and invalid input |
| Diagnostics | InvalidSourceHasDSharpDiagnostic and DiagnosticPointsAtOriginalToken; missing brace DS1002, unknown character DS1001, duplicate DS2001, non-int DS2002, return type DS2003, overflow DS2004 |
| Layered tests | lexer, parser, binder, deterministic emitter and generated execution tests in CompilerTests.cs |
| Regression/discovery | strict TRX parser plus unchanged docs/automation suite |
| Decisions/status | this file, AGENTS.md and baseline precedence notes |

The original bootstrap diagnostics contain a code, source path and UTF-16 offset/length plus 1-based
line/column. The initial compiler reports the first source error. Unsupported
constructs fail explicitly rather than being ignored or handed to C# diagnostics.
CLI usage errors exit 2, source/I/O failures exit 1, SDK build failures propagate.

## Validation tooling and deployment

Repository validation uses JavaScript on Node 24+, with saxes 6.0.0 pinned in
package.json and its transitive graph/integrity hashes pinned in package-lock.json.
Use npm ci with lifecycle scripts disabled; no Python runtime is required.
Compiler implementation and generated code remain C# on the pinned .NET 11 SDK;
projects targeting net11.0 use C# 15 by default.
Generated applications use normal managed .NET execution. Native AOT is deferred
because future imported packages may require runtime features it does not support;
AOT compatibility is not a requirement of the language or package contract.

## Original bootstrap deferrals

At bootstrap, runtime, actors, queues, imports, general inference, nullable/result
types, lambdas, records, interfaces, interop and language-server support were not
implemented. Later merged slices cover portions of these areas; the current
[implementation status](features/DSharp_Implementation_Status.md) records the
tested boundaries. No production dispatcher or application host is implemented.
Preserve the handoff's established behaviour when adding later slices. At that
time, numeric extensions, formal newline grammar, async/function-type spelling,
generic disambiguation, worker fault wrapper, queue lifecycle, serialization,
middleware, authorization capabilities and safe .NET interop required their
own contracts and tests. Check the current status before assuming any of those
areas is complete or still wholly deferred.
Compiler-code automation is now present as an optional API-backed workflow;
see [AI workflows](AI_WORKFLOWS.md) for its trusted verification boundary. For
Codex web tasks, follow the [implementation sequence](features/implementation/DSharp_Implementation_Sequence.md).
Neither route alone establishes implementation of the remaining language/runtime features.

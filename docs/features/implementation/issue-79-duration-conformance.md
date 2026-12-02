# Duration: a bounded #79 conformance slice

This is a test and setup proposal for [#79](https://github.com/gajo357/dsharplang/issues/79),
not an implementation or a new public contract. The maintainer-adopted
[DEC-01 standard-value rules](DEC-01.md#standard-values-and-minimum-apis)
already specify Duration. #79 lists SET-02, DEC-01 and LIB-01; #9/SET-02 and
#11/DEC-01 are closed, while [#78/LIB-01](https://github.com/gajo357/dsharplang/issues/78)
remains open. #79 also explicitly blocks implementation until relevant SET-02/03
setup is enabled; [#10/SET-03](https://github.com/gajo357/dsharplang/issues/10)
remains open. A planning document does not satisfy those gates or close #79.

## Adopted behavior to test

Duration is an immutable signed 64-bit count of elapsed 100 ns ticks; it is
not a calendar month, date or timezone. `fromTicks(long)` accepts every long,
`ticks()` returns that count, and addition, subtraction and negation fault on
overflow. `format()` produces an invariant signed decimal count followed by
`tick`. `parse(text)` returns `Result<Duration, ValueError>`: noncanonical
text is `InvalidFormat`, and a syntactically valid out-of-range count is
`OutOfRange`. There is no surrounding whitespace, plus sign, leading zero or
negative zero. This table applies those adopted rules; it does not choose a
new spelling, wire encoding, clock API or error representation.

| Future case | Expected observation |
| --- | --- |
| `0tick`, `1tick`, `-1tick` | Parse and round-trip to the same exact text; ticks are 0, 1 and -1. |
| `9223372036854775807tick`, `-9223372036854775808tick` | Parse/format exactly and preserve the corresponding `long` endpoints. |
| `9223372036854775808tick`, `-9223372036854775809tick` | Canonical-shaped but outside the signed range: `OutOfRange`. |
| `+1tick`, `01tick`, `-0tick`, ` 1tick`, `1tick `, `1Tick`, `1` | `InvalidFormat`; do not silently trim or normalize. |
| `fromTicks(long.MinValue)` and `fromTicks(long.MaxValue)` | Both construct and report the original count; construction itself does not fault. |
| max + 1, min - 1, negating min | Execution faults; no wrapped count or business `Error` is substituted. |
| ordinary positive/negative addition and subtraction; negating 0 and -1 | Produce exact signed tick counts, with no calendar/timezone conversion. |

Future execution tests should run parse/format under at least two explicitly
selected cultures, restore the prior culture even after failure, and verify
that formatting and rejection do not depend on the host's locale. Include
non-ASCII digit/sign input as invalid rather than accepting a locale-specific
canonical spelling. Test both construction and parsed values for equality by
value; test no implicit clock or host timezone dependency. DEC-01 also defers
JSON, HTTP and durable encoding; these examples are not evidence of any of
those formats.

## Proposed verification and ownership boundary

The current checked-in runtime setup from #9 includes `src/DSharp.Runtime/`,
`tests/DSharp.Runtime.Tests/` and `tests/runtime-features/`; the compiler uses
`tests/DSharp.Compiler.Tests/` and `tests/features/`. The pinned SDK is
`11.0.100` in `global.json`; existing runtime tests pin
`Microsoft.NET.Test.Sdk` 17.14.1, xUnit 2.9.3 and runner 3.1.5. These are
observations of the current harness, **not** an authorization to put the
public standard library in that runtime project or edit project files. Before
implementation, the owner must identify the approved source and public binding
location, exact feature/test paths, any needed pinned dependencies and trusted
commands under the relevant #10 setup. If existing setup is sufficient, record
why in the implementation plan; do not infer that from this proposal.

A bounded future Duration child should exercise the table through the actual
approved D# surface and generated execution, include direct negative diagnostics
for unsupported conversions, preserve existing tests and verification, and run
bootstrap, the full verifier, guarded compiler and the subsystem's approved
checks. A controlled deliberate failure must fail any new trusted subsystem
verifier before the clean case passes. Avoid claiming a runtime or wire-format
result from documentation-only validation.

#79 AC1 is only partially planned here; other value families are not addressed.
AC2's immutable Bytes copying remains entirely open. AC3's date/time and zone
distinctions, UUID/Bytes invalid inputs and the rest of the family remain open.
#78 still owns typed JSON integration; #79's explicit dependency is not waived.

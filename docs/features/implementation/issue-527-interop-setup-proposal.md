# Managed NuGet fixture setup: proposal for #527

This is a setup proposal for [#527](https://github.com/gajo357/dsharplang/issues/527),
a separately scoped [#10](https://github.com/gajo357/dsharplang/issues/10)
child. It does not implement [#87](https://github.com/gajo357/dsharplang/issues/87),
select a public package declaration, authorize arbitrary packages or implement a
CLR adapter. [#9](https://github.com/gajo357/dsharplang/issues/9),
[#46](https://github.com/gajo357/dsharplang/issues/46) and
[#16](https://github.com/gajo357/dsharplang/issues/16) are closed. The adopted
[DEC-06](DEC-06.md#proposed-nuget-resolution-and-build-boundary) still requires
non-executing inspection before package-generated build inputs can run; a clean
fixture or a successful restore cannot prove that arbitrary packages are safe.
No setup, new verifier or failure/clean pilot is implemented by this document.

## Fixture and reproducibility

Propose one repository-owned managed-only fixture, `DSharp.ManagedProbe` at exact
version `[1.0.0]`, targeting `net11.0` with no package dependencies. Its sole
operation is an ordinary checked two-integer addition used by an isolated host
probe; it is not a D# adapter or a public API. Keep the fixture and consumer
outside the core solution. SDK `11.0.100`, Node 24+, and the existing locked
`Microsoft.NET.Test.Sdk` 17.14.1, xUnit 2.9.3 and runner 3.1.5 are the only
proposed tool/test pins. No external product package or new test dependency is
required.

An exploratory run built two copies in different temporary directories. Ordinary
`dotnet pack` produced different package hashes. Disabling debug symbols produced
identical managed DLL hashes, but the raw package hashes still differed. Thus a
lock generated from one raw pack cannot be assumed reproducible on another run.
A disposable BCL-only experiment took the five expected benign fixture entries,
sorted them, wrote uncompressed entries with a fixed UTC timestamp and attributes,
and obtained identical canonical package hashes from the two copies. A separate
local-only consumer generated a lock for one canonical package, restored it twice
in locked mode using separate package caches and a local-only source, then ran and
returned `42`. This was a local experiment with network capability available: it
is not a production inspector, an offline-container proof, a cross-platform
reproducibility guarantee, or evidence about malicious packages.

Recommend a trusted fixture normalizer/inspector built from fixed repository-owned
BCL-only source with the pinned SDK, not from a candidate package. The future
setup must establish byte-identical normalized output across independent paths,
repeated builds and the hosted platform before recording a reviewed expected
hash and lock. Use exact package identity/version/target and no transitive graph;
validate the expected asset bytes and lock content rather than relying on package
name alone. Reject an unexpected graph or content instead of regenerating the
lock during verification. If the pinned SDK cannot give stable bytes across the
required environments, stop and review an immutable checked fixture strategy rather
than silently accepting a new hash. The probe's temporary hash is an observation,
not the future trusted pin.

## Trust and isolation boundary

Before restore imports any package-generated inputs, an independently trusted,
non-executing inspector must validate the single approved fixture's identity,
manifest, target and complete entry set. It must enforce bounded archive and
expanded sizes, reject duplicates, unsafe or non-regular paths, unexpected
assets and changed bytes, and fail closed without extracting outside its private
directory. XML metadata must not resolve external entities. Package hooks,
build/buildTransitive assets, analyzers, generators, native/runtime-specific
assets, tools, transitive packages and arbitrary external feeds are not part of
this fixture. Inspection must not load fixture assemblies or execute package code.
These checks constrain this one approved fixture; they do not establish a general
NuGet security scanner or make foreign CLR code safe.

Recommend that the later trusted verifier take project files, SDK configuration,
locks, fixture sources, inspector, baseline tests and verification scripts from
the trusted base. For this setup, candidate input may overlay only additive
`tests/interop-features/` C# tests. A later #87 compiler-code overlay, if needed,
must be explicitly scoped and reviewed with that work; no product source overlay
is approved here. Candidate input must not replace manifests, inspector, fixture
sources, existing tests, locks, workflow or bootstrap. Reject missing, modified or
symlinked trusted inputs and any deletion/change of existing feature tests. Pack,
inspect, normalize, locked-restore, build and execute only inside a private,
network-disabled, nonprivileged pinned SDK container with bounded outputs and
strict nonzero passing test-result validation. Build the inspector from its fixed
trusted project and source before it reads the fixture; do not execute candidate
project files or package hooks on the host. An isolated test container limits
execution for verification; it is not a general sandbox for untrusted foreign code.

A first setup PR has no merged base-owned interop verifier. If bootstrap is
needed, the workflow may run the reviewed proposed verifier and a real
failure/clean pilot only on the exact then-reviewed base, after validating the
expected trusted and candidate inputs. A later base missing the merged verifier
must fail closed. Existing compiler, runtime, HTTP, SQLite and PostgreSQL
verification, package locks, image pins, report guards and real pilots remain
unchanged; no allow-failure path is proposed.

## Proposed exact implementation paths

Subject to the setup review, limit fixture sources and manifests to
`tests/interop-fixtures/ManagedProbe/ManagedProbe.csproj`,
`tests/interop-fixtures/ManagedProbe/Operations.cs`,
`tests/interop-fixtures/ManagedProbe/packages.lock.json`,
`tests/interop-fixtures/ManagedProbe/expected.sha256`,
`tests/interop-fixtures/Consumer/Consumer.csproj`,
`tests/interop-fixtures/Consumer/Program.cs`,
`tests/interop-fixtures/Consumer/packages.lock.json`,
`tests/interop-fixtures/Inspector/Inspector.csproj`,
`tests/interop-fixtures/Inspector/Program.cs` and
`tests/interop-fixtures/Inspector/packages.lock.json`. The expected fixture
digest is an explicit text input, not a binary silently produced by a candidate
PR. The optional test project is confined to
`tests/DSharp.Interop.Tests/DSharp.Interop.Tests.csproj`,
`tests/DSharp.Interop.Tests/SetupTests.cs` and
`tests/DSharp.Interop.Tests/packages.lock.json`; its additive feature test is
`tests/interop-features/FixtureSetupTests.cs`. Core/compiler-only and
background-only projects do not reference this optional fixture.

If adopted, setup automation is confined to `scripts/verify-interop.sh`,
`.github/ai/verify-interop.mjs`, `.github/ai/interop-pilot.mjs`,
`.github/ai/tests/interop-staging.test.mjs`,
`.github/ai/tests/interop-inspection.test.mjs`,
`.github/ai/tests/interop-pilot.test.mjs`,
`.github/ai/tests/interop-bootstrap.test.mjs` and the necessary separate
job/pilot in `.github/workflows/ci.yml`, plus the per-issue plan and accurately
scoped implementation status. These are candidate paths for #527, not blanket
permission for #87 or a change to its public syntax. Every dependency or path
outside this set needs separate scope and review.

| #527 boundary | Future evidence required |
| --- | --- |
| Pinned fixture and lock | Repeat independent normalized builds; compare reviewed package hash, exact target and lock graph; perform two isolated locked restores from only the private local feed; run the known host result. |
| Inspection before restore | Benign in-memory metadata and configuration tests cover exact accepted entries, changed bytes, absent inputs, duplicates, size/path/symlink rejection and forbidden asset categories without constructing an exploit or executing rejected package content. |
| Trusted verification | Exercise trusted-base staging and candidate-overlay restrictions, existing-test preservation, nonzero bounded reports, the exact first-base bootstrap and later fail-closed path. Show a named real feature failure, remove it, then pass the clean isolated run. |
| Isolation and scope | Verify actual network-disabled least-privilege execution and independent compiler/background builds. No arbitrary-package, adapter, source-syntax, vulnerability or #87 completion claim. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, the reviewed optional verifier and focused
tests, and exact-head hosted pilots. The implementation must record actual
commands, package hashes, resolved graph, test identities, container evidence and
any local image limitation. Only verified setup acceptance can close #527; #10
and #87 remain open for their distinct requirements.

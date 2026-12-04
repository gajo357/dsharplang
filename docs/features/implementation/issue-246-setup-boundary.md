# Proposed outbound HTTP setup boundary for #246

**Status: planning proposal for review; not enabled or implemented.** This
boundary makes the exact-path, pin and verifier choices requested by
[#10](https://github.com/gajo357/dsharplang/issues/10) reviewable before
[#246](https://github.com/gajo357/dsharplang/issues/246) implements optional
HTTP setup. The [issue plan](issue-246-plan.md) records the base and evidence.
The reviewed [#80 contract](issue-80-decision.md) and #9 runtime setup are
merged. #246 remains open; #247 owns the actual outbound adapter and #58 owns
host binding. This proposal changes no projects, packages or trusted harness.

## Proposed exact setup surface

Keep the optional subsystem out of `DSharp.slnx`, the core compiler and the
package-free core runtime. Its first setup PR may add only these paths, plus
this boundary, the #246 plan and precisely tested implementation status:

- `src/DSharp.Runtime.Http/DSharp.Runtime.Http.csproj`,
  `src/DSharp.Runtime.Http/packages.lock.json` and
  `src/DSharp.Runtime.Http/HttpSetupProbe.cs`: a separate internal setup probe,
  not a production adapter or public D# API. Pin
  `Microsoft.Extensions.Http` exactly to `[11.0.0]`; the optional project must
  not add an HTTP package or framework reference to the core projects.
- `tests/DSharp.Runtime.Http.Tests/DSharp.Runtime.Http.Tests.csproj`, its
  `packages.lock.json` and `HttpSetupTests.cs`: trusted baseline tests using
  the existing exact `Microsoft.NET.Test.Sdk` `[17.14.1]`, `xunit` `[2.9.3]`
  and `xunit.runner.visualstudio` `[3.1.5]` pins. Add new feature coverage only
  under `tests/http-features/**/*.cs`, with separate nonzero baseline/feature
  discovery and reports. Existing baseline and feature tests are immutable.
- `tests/http-hosts/Shared/FactoryProbeRegistration.cs` and separate
  `tests/http-hosts/Generic/` and `tests/http-hosts/Web/` probe projects, each
  with its own `.csproj`, `packages.lock.json` and `Program.cs`. Both use the
  same trusted registration fixture and a substitute in-memory handler. The
  generic host pins `Microsoft.Extensions.Hosting` and
  `Microsoft.Extensions.Http` to `[11.0.0]`; the web host uses the pinned SDK's
  `Microsoft.AspNetCore.App` 11.0.0 shared framework and the same exact HTTP
  package. Verify the generic host does not gain an ASP.NET framework reference.
  The implementation PR must commit and review all resolved lock graphs and
  content hashes; the temporary probe's graph is evidence for these direct pins,
  not a substitute for those final lockfiles.
- `scripts/verify-http.sh`, `.github/ai/verify-http.mjs`,
  `.github/ai/http-pilot.mjs` and new targeted tests under
  `.github/ai/tests/`: locked restore/build, trusted staging, strict test-report
  validation and a real intentional-failure/clean pilot. Add only the narrowly
  necessary HTTP job to `.github/workflows/ci.yml`; do not change existing jobs,
  image pins, report guards, `verify.sh`, policy allowlists or old tests. The
  HTTP setup job is separate from core verification and cannot make an existing
  check optional.

No generic package-management facility, production request/response adapter,
actor registration, public resource spelling or runtime delivery is included.
The `11.0.100` SDK and `net11.0` target remain unchanged. The web host's shared
framework is optional-host test infrastructure, not a core dependency. Exact
status/response/error types, selected headers, cookies implementation and
numeric settings stay with #247 and other reviewed owners.

## Trusted verification and first-setup transition

The setup PR's plan must record its **actual fetched base SHA**. The first PR
cannot have a pre-existing base HTTP verifier: allow the proposed verifier only
when that exact base is pinned in the new CI job and the new HTTP subsystem
paths are genuinely absent and non-symlinked. A different base, partial setup,
unsafe path or missing trusted verifier after bootstrap fails closed. The job
still runs the pre-existing compiler/runtime/SQLite checks. Exercise the proposed
HTTP verifier and real failure/clean pilot on that exact head; after merge, later
PRs must run the reviewed base HTTP verifier against the candidate as well.

Following the existing SQLite precedent, host restore uses the reviewed locked
manifests into a bounded package cache. Stage trusted SDK/configuration,
project and lock files, host probe fixtures, baseline tests and verifier code
from the base; overlay only the permitted optional HTTP source and newly added
HTTP feature tests. Reject symlinks, changed/deleted trusted tests, missing
baseline, unsafe output paths and unexpected candidate manifest changes. Source
changes require newly discovered relevant feature coverage. Never let candidate
manifests or scripts replace trusted evidence. The exact first-base bootstrap is
a narrowly reviewed transition, not a general fallback for missing checks.
Any later change that couples HTTP to core runtime source needs its own reviewed
staging and base-harness migration; this setup proposal does not authorize one.

Run isolated test containers from the existing digest-pinned SDK image with
network disabled, non-root user, read-only root, dropped capabilities and the
existing bounded mounts/resources; verify the image has the required ASP.NET
shared runtime. Fake handler tests make no external request. Where a later #247
local fake server is required, permit only controlled in-container loopback and
verify that no external network is enabled. Strictly validate nonempty baseline
and feature TRX files and retain separate reports under the existing 512,000-byte
per-report limit. Reject missing, skipped, failed, zero, duplicate, malformed,
symlinked or oversized evidence. The pilot must add a genuinely failing new
feature, prove the real isolated verifier rejects that named failure, remove it,
and prove a clean run; infrastructure failure is not a successful negative test.

## Acceptance-to-evidence map

| #246 criterion | Required setup evidence |
| --- | --- |
| Exact project, paths, versions and isolation | Review the paths above and committed lockfiles; locked restore and build optional projects and both hosts. Verify the compiler/core-only graph and build contain no new HTTP package or ASP.NET framework dependency. |
| Same registration in both host kinds | Start separate generic and ASP.NET test hosts using the same trusted finite named-client registration and controlled handler; resolve `IHttpClientFactory`, acquire a named client, verify request routing and independent hosts, then stop/dispose both hosts. This fixture does not implement or prove production unknown-name rejection or discovery policy; #247/#58 own those boundaries. |
| Substitute handler and safe diagnostics | Capture factory/handler invocation without external network; prove isolation between concurrent test hosts and that synthetic credentials, headers, body and query values do not appear in captured logs. Default logging policy is not a general redaction guarantee. #247 separately verifies real adapter outcomes and the local fake-server matrix. |
| Trusted checks | Locked offline restore/build, nonzero baseline/feature discovery, exact report guards, immutable trusted staging, tamper/symlink/missing/zero/skipped/failed controls, real named-failure rejection and clean rerun. Retain both candidate and base evidence where applicable. |

Future commands: `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-http.sh`, the new focused
Node verifier tests, `node .github/ai/verify-http.mjs <candidate> <reports>`,
`node .github/ai/http-pilot.mjs <reports>`, and `git diff --check`. These HTTP
commands are proposed paths; they do not exist or pass yet. #247 must use the
reviewed setup commands and add its own provider, fake-server and cancellation
coverage. No issue closes on this planning draft.

## Disposable host probe (not implementation evidence)

On the pinned `11.0.100` SDK, NuGet exposed exact `Microsoft.Extensions.Http`
and `Microsoft.Extensions.Hosting` 11.0.0. Separate temporary `net11.0`
generic and web projects restored those direct pins, then restored again in
locked mode. The generic probe's resolved `Microsoft.Extensions.*` and
`System.Diagnostics.EventLog` entries were 11.0.0; the web probe used the SDK's
11.0.0 ASP.NET shared framework. Both constructed a host, resolved the same
named factory registration and returned a controlled in-memory-handler response;
no network request was made. They did **not** start hosted lifecycles or run an
isolated verifier. An initial read-only default NuGet cache was replaced by a
writable temporary cache for the successful restore.

In that synthetic probe the default HTTP logger emitted the request path and
redacted a fake query value; removing the HTTP loggers also suppressed those
HTTP log entries in both host types. Neither observation proves general
redaction or chooses the production logging design. The setup and adapter
issues must capture and test all relevant secret-bearing inputs explicitly.

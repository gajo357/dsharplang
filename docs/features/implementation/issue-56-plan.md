# Issue #56 — selected actor attempt

Issue: https://github.com/gajo357/dsharplang/issues/56
Base: `87fe5468b70d2020b4fab86be08aa217ead50782`.

## Scoped first slice

#9 runtime setup and #51 checked actor declarations are closed. No open #56
branch or PR exists. Add an internal, host-facing execution primitive that
accepts exactly one already-selected actor factory and a caller-supplied async
resource-scope acquisition. Once acquired, construct one actor and await one
typed Handle callback, then await scope disposal on every exit. Return the
handler's value unchanged; propagate its fault/cancellation, except that a
cleanup fault supersedes it. Failed acquisition has no acquired scope to
dispose. This is a provisional internal seam, not a public protocol, durable
claim, selection, registry, dispatcher, restart or production-host contract.
The caller owns selection and must provide a factory that creates a fresh actor
per attempt; the primitive neither chooses a fallback nor certifies a factory.

Add `src/DSharp.Runtime/ScopedAttemptExecutor.cs` and a new runtime feature test
under `tests/runtime-features/`. Update implementation status and this plan.
No dependencies, existing tests, verifier, codec or compiler changes. The
runtime test project output path was subsequently shortened for the CI repair
recorded below; its assembly identity and test selection remain unchanged.

## Acceptance mapping and verification

- AC1: two interleaved attempts each call their own selected factory and Handle
  once, keep actor/scope/message state independent, and release each acquired
  scope once. An incomplete Handle and incomplete async cleanup remain pending.
- AC2: preserve typed values, Unit-like and business-error values; preserve a
  thrown fault or cancellation, with cleanup faults taking precedence. A failed
  acquisition releases nothing; a factory or Handle failure releases its scope.
- AC3: deterministic barriers prove concurrent independent attempts and no
  synchronous blocking. Generated D# actor integration, actual registry/resource
  binding, claimed invocation and production execution remain unimplemented;
  #56 stays open until those are demonstrated.

Run focused runtime tests, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-runtime.sh` and
`bash scripts/verify-compiler.sh`; record exact results and hosted proof. Preserve
all existing tests, 512,000-byte report guards, pinned images and trusted
failure/clean verification. Use fresh short snapshots if report paths need it.

## Evidence for this slice

- The focused executor test passed. The complete runtime verifier passed 2
  baseline and 387 feature tests in a fresh short snapshot; its unchanged
  report guard accepted the 497,625-byte feature report.
- The SQLite regression verifier passed 1 baseline and 56 feature tests. The
  compiler verifier passed 18 baseline and 416 feature tests in two disjoint
  partitions; the unchanged report guard accepted 293,192 and 220,695 bytes.
- Bootstrap passed, followed by documentation checks for 139 files and 318
  links and all 66 automation tests. Full isolated verification restored but
  could not start its compiler container because the pinned MCR image pull
  returned `Forbidden`. An independent run of the exact-base trusted runtime
  verifier likewise restored and staged the candidate but could not start its
  container for the same reason. These attempts do not establish an isolated
  clean or rejection proof; exact-head hosted trusted checks remain necessary.

## CI report-path repair

Hosted CI #542 passed the clean runtime run but its intentional-failure pilot
could not retrieve the feature report. A host reproduction using the same
assembly-path length produced a 513,160-byte report with 387 passing tests and
the one intentional failure, exceeding the existing 512,000-byte limit. Shorten
only the runtime test assembly output path; keep the assembly name, every test,
the report-size guard, and the verifier and pilot unchanged. The base verifier
continues to use its own trusted project. Re-run both clean and deliberate-fail
cases and require the exact-head hosted failure and clean pilot before readiness.
In a fresh short host snapshot, the shortened project output passed the runtime
verifier (2 baseline and 387 features). With the pilot fixture added, all 387
regular tests passed and the named intentional test failed; its 509,280-byte
report was accepted by the unchanged parser. Removing the fixture restored 387
passing tests with a 506,913-byte report. This host simulation does not replace
the hosted isolated pilot.

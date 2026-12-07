# Backend build failure reporting for #96

**Status: proposed decision, effective only after review and merge.** This
bounded decision addresses the generated-backend failure portion of
[#96](https://github.com/gajo357/dsharplang/issues/96) AC2. It does not change
the CLI, reserve a source diagnostic location, implement a draft recognizer or
complete #96. The [plan](issue-96-backend-failure-plan.md) records its scope.

## Proposed distinction

After D# compilation succeeds, if the CLI cannot start the generated project's
backend build or that build exits nonzero, report a locationless CLI error
`DS0002: Backend build failed; generated output may be incomplete.` on stderr
and exit 1. Do not call this a D# syntax error, infer a source location from a
generated-C# path, claim a particular source line is wrong, or assert whether
the failure was a compiler defect, dependency problem or host configuration.
`DS0002` is unused at the reviewed base; this document alone does not cause it
to be emitted. Source errors remain the shared compiler diagnostics with their
existing codes, paths and spans, and still stop compilation before generated
output is created. Existing `DS0001` input/output failures retain their own
boundary. An explicit external interruption is not a successful build and must
not be silently translated into a claim about source correctness.

`check` continues to stop at D# validation and must not start a backend build.
The compiler API currently returns generated C# and source diagnostics, not a
backend process result. A CLI-only backend failure must not be fabricated as a
`Diagnostic` from that API. If an API for building is later introduced, its
process-result contract and source-map rules need separate review.

## Backend output and files

By default, a failed backend build reports the concise `DS0002` rather than
forwarding raw generated-C# or toolchain output as if it were a D# diagnostic.
Offer `--show-backend-output` on `compile` as an explicit developer opt-in for
the captured child output, clearly labeled as backend output rather than D#
source diagnostics. The option does not change success/failure or source error
behavior. Child output can contain local paths and toolchain details; it is
shown only when requested on failure. Successful-build output remains as today.
The implementation must drain stdout and stderr concurrently and cap retained
failure output to 256 KiB per stream, marking any truncation, so a noisy child
cannot deadlock or consume unbounded memory. Exact cross-stream interleaving is
not promised. Process-start failures may have no child output to show.

The current CLI writes generated files before starting the backend. A failed
backend therefore may leave generated or partial output. This decision does not
authorize deleting an output directory, overwriting unrelated files, or
claiming atomic publication. A separate output-ownership decision is needed
before changing those behaviors. Source diagnostics still occur before that
generation step. Explicit debug output and generated artifacts are not evidence
that a build succeeded.

## Observed current behavior

At base `18d086002961026300533d82fdc5bd80c0a6bbe7`, a resource-free valid D#
file passed `check` and compiled with the normal toolchain. In a separate
external output directory, setting `MSBuildSDKsPath=/dev/null` deliberately made
the generated project's SDK unavailable: `compile` exited 1, emitted raw
MSBuild SDK-resolution output and had already written `Generated.cs`,
`Generated.csproj` and `global.json`. This controlled infrastructure failure
does not establish a generated-C# compiler defect. Current behavior is not yet
the proposed `DS0002` contract. A PATH-based stub attempt did not intercept the
child in this environment and is not relied upon as evidence.

## Required implementation evidence

1. Use a valid D# program with a controlled failing backend to assert one
   locationless `DS0002`, exit 1, no raw child output by default and no claim
   that the failure is a source error. Separately cover process-start failure.
2. Verify `--show-backend-output` on failure, concurrent draining and bounded
   truncation with controlled output on both streams, and a successful build
   control. Verify `check` never invokes the backend.
3. Preserve existing source error codes, API diagnostics and source spans;
   assert source failure does not create its output directory. For backend
   failure, test pre-existing unrelated files are not deleted and do not assert
   empty or atomic generated output. Do not modify existing tests or trusted
   verification to make the behavior pass.

The adopted [unsupported-draft boundary](issue-96-draft-diagnostic-decision.md)
remains separate: `DS1005` requires an independently approved unambiguous draft
form, not an arbitrary parser or backend error. Policy syntax, HTTP Dispatch and
other unfinished owners are not implemented by this decision.

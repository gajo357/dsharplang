# Compiler diagnostic acceptance evidence for #96

This map reviews the open [#96](https://github.com/gajo357/dsharplang/issues/96)
against source and tests at `ef1c90cb1491e9878384ffe0f7159ef45f05bf6b`.
It reconciles the [earlier measured baseline](issue-96-actor-diagnostic-audit.md)
with subsequent merged slices; it does not change diagnostics or close the issue.
The owner closed [#52](https://github.com/gajo357/dsharplang/issues/52) and
[#53](https://github.com/gajo357/dsharplang/issues/53) after proposal-only
work. Those closures do not implement HTTP Dispatch, the codec or policy
grammar, and an illustrative spelling does not authorize a recognizer.

| Criterion | Evidence on this base | Remaining boundary |
| --- | --- | --- |
| AC1: source categories, ranges and expected signatures | The merged [compatibility decision](issue-96-diagnostic-compatibility-decision.md) specifies category evolution and UTF-16 source coordinates. [`ActorDiagnosticParityTests`](../../../tests/features/ActorDiagnosticParityTests.cs) compares API and CLI for missing Handle, queue mismatch and unknown target. [`ActorUnicodeDiagnosticParityTests`](../../../tests/features/ActorUnicodeDiagnosticParityTests.cs) covers cross-file CRLF and supplementary Unicode in both source orders; [`DiagnosticCoordinateBoundaryTests`](../../../tests/features/DiagnosticCoordinateBoundaryTests.cs) covers zero-length EOF with LF, CRLF and standalone CR. | These are selected cases, not proof of every diagnostic range or complete semantic-model coverage. CLI displays the start; the API retains the full span. No message-parsing protocol or language-server transport follows from these tests. |
| AC2: distinguish supported-source and backend failure | [`BackendBuildReportingTests`](../../../tests/features/BackendBuildReportingTests.cs) exercises locationless `DS0002`, bounded opt-in output and source-error separation. The [implementation plan](issue-96-backend-reporting-plan.md) records successful-output replay and temporary disk use that follows child output. | Backend failure may leave generated output incomplete; atomic output is not claimed. The separately adopted [draft boundary](issue-96-draft-diagnostic-decision.md) reserves `DS1005` only for a separately approved unambiguous form. It selects no such recognizer, so the old policy-shaped example cannot be reclassified by guessing. |
| AC3: invalid contract coverage | [`EventCronDiagnosticParityTests`](../../../tests/features/EventCronDiagnosticParityTests.cs) covers cross-file Event/Cron mismatch and duplicates; [`HttpCallbackDiagnosticParityTests`](../../../tests/features/HttpCallbackDiagnosticParityTests.cs) covers missing imports and nominal callback mismatch. Both check API/CLI source provenance in both orders with valid controls. [`ActorDispatcherCliDiagnosticsTests`](../../../tests/features/ActorDispatcherCliDiagnosticsTests.cs) covers supported Invoke and targeted Dispatch rejections. | These tests do not implement event delivery, scheduling, HTTP hosting or policy declarations. Misspelled policy-member and recognized unsupported-form cases remain dependent on actual approved and implemented forms; the acceptance set is not complete. |

The [reconciliation plan](issue-96-evidence-reconciliation-plan.md) records
the scope and checks for this evidence-only change. Historical plans state what
was known at their own bases, including then-open issue states; they do not
override this current map or establish that an owner-closed proposal was
implemented.

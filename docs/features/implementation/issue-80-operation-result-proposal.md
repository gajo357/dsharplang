# Outbound HTTP operation-result proposal for #80

**Status: proposal, not adopted or implemented.** This scoped proposal advances
[#80](https://github.com/gajo357/dsharplang/issues/80)'s deferred response and
failure representation. It is effective only if reviewed and merged. It builds
on the accepted [factory and ownership decision](issue-80-decision.md) and
[contract proposal](issue-80-proposal.md); it does not replace them, complete
#80 or #247, or select public D# names or syntax. The
[plan](issue-80-operation-result-plan.md) records prerequisites and verification.

## Proposed operation result

A completed bounded operation returns an explicitly declared result whose
success case contains an immutable response and whose failure case contains an
HTTP-operation failure, distinct from the actor's own business error. The actor
may inspect and deliberately translate either case into its business result;
the adapter must not choose that translation. The response contains the actual
HTTP status, reviewed selected headers and copied immutable body data. Any
status, including non-2xx, is a response if the bounded read and cleanup
complete successfully; status alone is not a transport failure or an implicit
retry. An implementation may not expose a partially copied or truncated body
as a successful response.

For review, the operation failure has four distinct, payload-free categories:
transport failure before a usable response, response-body read failure,
response exceeding its configured body limit, and an established operation
deadline. These are adapter operation outcomes, not status codes, exception
strings, or a claim about the application's business result. If a body cannot
be completely read within its limit, return the appropriate failure rather than
a success carrying a partial response. A response received before a read
failure does not by itself establish a completed operation. Header selection,
byte API, case names and concrete D# spelling remain separate decisions; the
semantic distinction above is the proposed scope.

Invalid host configuration and unknown configured client names remain
configuration/startup failures. Do not coerce unrelated exceptions or an
unclassified cancellation into one of the four cases. A future implementation
must explicitly review the foreign exception types and the operation phases it
maps, leave unmapped exceptions as faults, and test synchronous and
asynchronous paths; a blanket catch-all would falsely classify unrelated
failures. Public failure values and diagnostics must not contain raw exception
messages, credentials, authorization headers, cookies, bodies or secret query
values. An internal diagnostic may retain only reviewed safe context; do not
expose a foreign exception object or stack trace as actor data.

## Cancellation, termination and uncertain writes

Owning-invocation cancellation remains cancellation, not an HTTP failure value
or business `Result.Error`. An operation deadline maps to the deadline case
only when its provenance is established. When both the owner and deadline are
signalled before classification, apply the accepted owner precedence to an
operation whose cancellation provenance is established. Signal state alone is
not proof that either signal caused the observed exception. If provenance is
not established, retain a fault instead of guessing; in particular, do not
attribute an opaque private client token to an owner merely because the owner
later signalled. This constraint may conservatively leave an actual deadline or
owner cancellation unclassified. A future implementation needs evidence that
its chosen mechanism distinguishes the claimed cases; this proposal does not
supply such a mechanism or change the existing internal seam.

Request cancellation and await the underlying send/read's actual termination
before releasing owned resources or reporting cleanup complete. A timeout or
cancellation after send does not establish that a remote write was rolled back;
reconciliation or an explicit repeat-safe contract remains necessary. These
outcomes do not start an HTTP retry. Cleanup-fault precedence and host shutdown
handling remain subject to their respective lifecycle contracts; this proposal
does not suppress or reinterpret a cleanup fault.

## Acceptance and implementation evidence

| #80 requirement | Boundary and evidence still required |
| --- | --- |
| Finite names and factory ownership | Existing decision applies. #247 must exercise the same configured registration and per-operation factory acquisition in both host kinds, including unknown names and invalid setup. |
| Request, response and stream ownership | Existing decision applies. #247 must prove termination and cleanup on every acquired path, including body-limit and read failures; controlled direct-stream evidence is not HttpContent integration. |
| Status, failures and cancellation | If this proposal is adopted, controlled host tests must cover non-2xx completed responses, each operation-failure category, exceptions outside the declared mapping, owner and deadline signals, both signals, and genuinely unclassified cancellation including a later owner signal. No test may infer proven causation from signal state alone. |
| Retry and external write uncertainty | Count actual sends for explicit separate operations; show no automatic retry and retain uncertainty after send. A later retry policy needs separately reviewed repeat-safe or reconciliation evidence. |
| Safety and verification | Test safe failure data without secrets, preserve actor/business error separation and all existing tests. Run the setup-provided HTTP verifier in both hosts and the exact-base trusted failure/clean pilot, plus compiler regressions. |

The existing #247 status-only and borrowed-stream seams, including their
conservative private-token and body-integration limitations, are not evidence
that this proposal is implemented. No production registration, public API,
codec, durable execution or proof of external-write rollback follows from a
proposal. #80 stays open through its remaining contract and implementation
work; #45, #58 and #247 retain their own scope.

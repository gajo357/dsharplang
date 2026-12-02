# Proposed protected Observer contract for #92

**Status: proposal for review, not adopted or implemented.**
[#92](https://github.com/gajo357/dsharplang/issues/92) requires a small page/API
contract before separately scoped read-only and operator-control views. This
proposal describes the information and trust boundaries for those views; it
selects no endpoint, URL, schema, UI framework, identity provider or public
signature. The [plan](issue-92-plan.md) records the review and verification
scope. #92 remains open. The [actor handoff](../DSharp_Actor_Runtime_Instructions.md#4-runtime-failure-chain-propagation)
is the target, not proof that the inspection service or durable chain exists.

## Ownership and scope

#243 owns the durable invocation/attempt and failure-origin records. #71 owns
typed inspection, access-checked state transitions and concurrency checks. #85
owns verified identity and runtime authorization; #91 owns instrumentation; #10
or its scoped child owns optional project setup and trusted commands. The core
Observer consumes those boundaries rather than reading or modifying RuntimeStore
tables directly. Its implementation must wait for applicable reviewed contracts
and implementations. #134 is a later optional LogReader/search extension; the
core failure view cannot require database logging, a LogReader or a query-capable
log output.

This is a proposal for protected operational views, not a public administrative
site or business-data dashboard. It does not decide a production diagnostic schema,
retention duration, pagination token format, retry policy or authorization model.
The same-store atomicity and at-least-once recovery boundaries remain with their
existing owners; rendering a record does not resume a suspended actor body.

## Read-only investigation

An authenticated, authorized reader can locate retained failures or invocations
through bounded, typed #71 queries and navigate pages of queue, attempt and
failure summaries. Exact filtering and sort fields require review with #71.
A page identifies which data was observed and presents an explicit next page or
end rather than treating a truncated result as a complete history. The backend
must document whether paging is a stable snapshot, a high-water view or another
bounded consistency model; if data changes or a token expires between pages, the
UI must not silently imply a complete, consistent snapshot. Refresh and stale
indicators are distinct from current server state.

Opening a retained failure shows the failed branch's ordered awaited ancestry.
For each logical invocation, show its requested public target, selected
implementation when actually selected, and the attempt identity relevant to the
child. Show retries as attempts of the same logical invocation. Identify the
origin invocation and normalized error once; propagated frames must not replace
that origin or multiply it. A caught child failure remains inspectable even if
its caller succeeded, with the caller's actual successful outcome distinguished
from the child's failure. Business `Result.Error` is a normal completed result,
not automatically an execution fault or retry.

For the illustrative #92 restart case, a retained view would identify
`OrderActor → InvoiceActor [ForeignInvoiceActor] → StoreInvoiceActor`, with
`StoreInvoiceActor` as origin even after a retry. The reader follows persisted
identities and parent-attempt relationships; it must not infer an awaited edge
from correlation alone. A targeted Dispatch and each publication delivery are
separate execution roots. A rejected intake or selection failure is labeled as a
submission-stage error with the requested target and no invented executed actor.
A missing or incompatible previously selected implementation is displayed as its
recorded operational state, not silently substituted with a different actor.
If sibling calls are supported, show only the selected failed branch's ancestry;
do not invent a linear order between siblings.

Distinguish a genuinely empty result from inaccessible data, unavailable or
unresponsive store, expired history, incomplete ancestry and a stale view. If an
ancestor is missing or redacted, say so; never fabricate a complete chain. An
implementation should bound displayed values and avoid loading arbitrary payloads,
secrets, resources, local variables, CLR stack frames or continuations. Render
untrusted diagnostic text as data, not markup or executable content. Redaction and
retention behavior must be established with #71/#243, including what a reader
is allowed to see. A filter such as tenant ID is not an authorization decision.

## Authorization and controls

Read permission is separate from permission to retry, pause, resume, cancel or
abandon. The backing service must authenticate and authorize every read and every
mutation for the requested resource; a hidden button, public `Authorized`-shaped
value or caller-supplied filter is not proof. Opening, navigating or refreshing a
failure is read-only and cannot trigger retry or another operation.

Later controls may present explicit actions and confirmation of the selected
operation, but #71 owns the authorized transition, stale-version/concurrency
check and auditable outcome. The view must distinguish denied, stale/conflicting,
unavailable and completed actions; it must not modify store rows or claim an
action succeeded merely because it was requested. Manual retry remains subject
to the runtime's at-least-once effects. The exact action vocabulary, permission
model, concurrency token and audit fields remain unadopted. No UI or API in this
proposal grants any authority.

## Acceptance-to-evidence handoff

| #92 criterion | Required evidence in the owning implementation |
| --- | --- |
| Page/API and pagination | Review a typed #71 contract and test bounded pages, stable ordering/consistency, changing data, token expiry, empty, stale and unavailable results without falsely claiming complete history. |
| Separate read/control access | Test missing/invalid identity, denied reader and denied operator independently; test fabricated authorization-shaped data and resource-scoped enforcement at the backend. A read must cause no mutation. |
| Correct failure ancestry | With controlled attempts, verify requested and selected identities, correct parent attempt, original fault once, caught failure with successful caller, retry grouping, detached roots, submission failure and missing/redacted ancestors. Assert diagnostic text is safely rendered and bounded. |
| Restart and optional logs | Reopen a real SQLite-backed host and inspect the specified three-actor chain, including denied read and retained ancestry. Repeat with no optional database log output or LogReader; unavailable logs must not make core inspection unavailable. |
| Safe controls | In the separate controls slice, exercise stale views, permission checks, transition races, audit results and no direct table writes with the #71 API. Preserve existing retry, lease, stale-owner and idempotency evidence. |

The table is a test plan, not evidence that a view, restart, control or auth path
already exists. #71/#243/#85/#91 and applicable #10 setup remain implementation
prerequisites. Exact API fields, representation of incomplete data, snapshot and
pagination guarantees, redaction, retention, action confirmation and permission
names need owner review. Neither this proposal nor its merge adopts those choices
or closes #92; the read-only and operator-control implementations remain separate.

# Compiler implementation status

> **Actor cutover:** [#240](https://github.com/gajo357/dsharplang/issues/240) removes the prototype D# application service declaration and migrates the five affected examples and their compiler regressions. Checked named-field interface implementations cover ordinary provider substitution. Resources can implement interfaces while ownership remains in the acquiring scope. The [actor handoff](DSharp_Actor_Runtime_Instructions.md) specifies the separate target for production host registration and durable execution.

The [#240 example migration map](implementation/issue-240-example-migration-map.md) records proposed preservation cases for those examples. The complete inline test inventory and replacement forms remain open; the map does not change compiler behavior or authorize removal.

The [#54 checked startup slice](implementation/issue-54-plan.md) recognizes a
single synchronous `Unit` entry with `ApplicationConfig` and one
`ResourceProvider<T>` parameter imported from `DSharp.Hosting`. The entry
declares one default actor and one exact interface binding through top-level
`Bind` and `Register` statements. The compiler exposes the resolved actor,
Handle contract, interface and source locations. The emitted callable stores a
typed host-supplied provider description on its supplied receiver. The generated
test host observes zero provider opens or Handle calls during inspection and
declaration. The compiler rejects escaped capabilities, invalid signatures and
missing, mismatched or duplicate bindings. It retains normal lookup for
user-defined types and members with the same names. Host startup and readiness
remain with #58.

The [#54 ordered recipe slice](implementation/issue-54-plan.md#checked-ordered-specialization-recipes)
checks a flat `SpecializeWith` chain for the single startup target. Candidates
must share the default's exact Handle input and result, declare a synchronous
`canHandle` for that input returning `bool`, and use only the available
interface binding. The [example](../../examples/ordered-startup-recipe.ds)
declares two candidates. Generated tests inspect their nominal identities,
resource types and source locations in order and execute the inert declaration.
Candidate recipes omit the default-only execution callbacks. Subscription
registration remains in #54.

The [multiple-target startup slice](implementation/issue-54-plan.md#declare-separate-public-targets-in-one-startup-entry)
allows separate `Register` statements to share the entry's one interface
binding. Compiler inspection returns the typed recipes in source order. A
specialization can also be an independent public target when it has its own
registration. The generated startup entry publishes the whole declaration set
together, and the embedding host looks up each declaration by its exact target
and CLR types. The [example](../../examples/multiple-startup-targets.ds) shows
both registrations.

The [checked subscription slice](implementation/issue-802-plan.md) adds
`SubscribeTo<Message>("stable.id")` to the checked startup registration chain
after any specializations. The compiler requires the target's exact Handle
input and a supported data message, and rejects duplicate decoded IDs across
the startup entry. Generated execution tests inspect each typed recipe and its
locations, verify startup performs zero provider reads, and exercise the
existing Handle path separately. The
[example](../../examples/explicit-startup-subscriptions.ds) registers two
subscribed targets for one message and a target with no subscription.

The [#58 checked host slice](implementation/issue-58-plan.md#start-one-checked-application)
starts one default target with one eager interface provider. The internal host
validates the generated declaration and dependency graph, resolves immutable
settings, acquires the provider and freezes its registry before admitting an
attempt. Generated tests demonstrate separate settings and providers across two
hosts, rejection before readiness, redacted startup and cleanup outcomes, and
one provider release after each host drains its active attempts. Broader host
registration and public dispatch remain with their owning issues.

The [#58 specialization binding slice](implementation/issue-58-plan.md#freeze-checked-specialization-bindings)
validates and freezes the generated candidate order and interface requirements
with the host's typed provider. Generated tests start two hosts with distinct
settings and provider acquisitions and check that each publishes and releases
its registry independently. Runtime tests reject duplicate candidate identities
and actor types, fallback reuse and unbound interfaces before startup work.
Candidate-only actors have no standalone route.

The [#58 multiple-target host slice](implementation/issue-58-plan.md#freeze-multiple-explicit-actor-targets)
freezes separately typed actor routes together after validating their shared
interface binding and opening one provider per host. Generated tests resolve
routes by exact target and Handle types, select an explicitly registered
specialization, and exercise distinct Handle contracts against each host's
own settings. Runtime tests exercise invalid route sets, snapshot isolation
and provider release after admitted attempts drain. Subscriptions and multiple
provider bindings were outside that slice.

The [#804 host subscription slice](implementation/issue-804-plan.md) validates
explicit generated subscriptions before settings or provider work. The
embedding supplies an existing decodable Unit or flat-record input codec.
Startup checks ordinal IDs, exact message types, public targets, and consistent
codec identities and schemas. It exposes an immutable snapshot only while
each host is ready. Generated and runtime tests verify independent host
lifetimes, rejection of invalid declarations and no codec, predicate or actor
execution during startup. Broader codec support and durable fan-out remain
with #58, #78 and #69.

The [#242 targeted selection slice](implementation/issue-242-plan.md#check-and-select-the-first-targeted-specialization)
checks registered `canHandle` bodies for Boolean expressions, immutable message
field reads and supported scalar comparisons. The compiler rejects resource
reads, helper calls and other unchecked operations in the predicate; it emits
a typed callback that receives only the message. A ready host evaluates its
frozen chain in order and returns the requested target, the first matching
implementation or fallback, and the exact CLR Handle contract. A predicate
fault refuses selection immediately. Tests execute generated callbacks on two
hosts and count visits and faults in the runtime selector.

The [#806 selection slice](implementation/issue-806-plan.md) applies this
selector to every explicit subscription matching the exact checked message
type on a ready host. It returns each distinct subscription with its frozen
input contract and selected route metadata, or an empty set when there are no
matches. A fault or unavailable route returns no partial selections. Generated
tests exercise first-match and fallback in separate hosts. Runtime tests
cover mixed result types, refusal and shutdown while selection is active.
Validation of publication payloads, durable identities, acceptance and fan-out
remain with #69.

The [#61 first SQLite intake slice](implementation/issue-61-plan.md#first-sqlite-targeted-intake)
binds targeted `Dispatch` to one checked, ready default target. The trusted
embedding supplies explicit stable identities, typed `Unit` or flat exact
scalar record contracts, and a stable submission ID. The application-bound
SQLite transaction writes canonical input, both contract descriptors, the
pinned invocation and initial eligibility before a receipt. Retained requests
are compared in full before new selection. The SQLite tests exercise conflicting
and concurrent repeats, rollback, a lost acknowledgement and recovery with the
original selection. The internal awaited path checks the live parent attempt
and token in the acceptance transaction. Public `Invoke` and execution remain
with their owning issues.

The [#61 specialized SQLite intake slice](implementation/issue-61-plan.md#sqlite-intake-for-checked-specializations)
binds explicit stable implementation identities to the checked candidate types.
Targeted `Dispatch` admits one implementation from the host's frozen list and
commits its pin with the same canonical request, detached ancestry and eligible
state before returning the receipt. A predicate fault rejects the submission
before any acceptance row is written. SQLite tests reopen the store in a new
process after an uncertain acknowledgement and recover the same receipt and
pin despite a changed recipe. A conflicting replay evaluates no predicate.

The [#61 multiple-target SQLite slice](implementation/issue-61-plan.md#sqlite-admission-for-multiple-checked-targets)
binds a complete set of exact typed public routes to one ready host and
application-bound store. Generated D# dispatches a Unit message to one route
and a record to a distinct specialized route. SQLite tests verify the committed
request, selected identity, contract and detached eligibility before a receipt,
and recover an exact retained request after its route is removed. A conflicting
submission ID across routes is rejected. The #64 executor described below
consumes those pinned routes.

The [#62 targeted SQLite ownership slice](implementation/issue-62-plan.md#first-sqlite-targeted-ownership-implementation)
claims one eligible targeted invocation by its stored ID and commits a fresh
attempt, ownership token and lease before returning its pinned work. An opt-in
schema upgrade adds a durable UTC clock floor shared by ownership and intake.
Renewal requires the current live attempt and exact observed lease. Expiry
retains terminal lease loss or records an explicitly authorized retry that keeps
the invocation and selected implementation. Real SQLite tests cover independent
claimers, stale observations, expiry equality, clock rollback, uncertain replies
and reclaim after a writer process is killed following commit. Delivery claims,
handler execution and retry policy remain with their owning issues.

The [#63 targeted SQLite outcome slice](implementation/issue-63-plan.md#first-fenced-sqlite-outcome-implementation)
checks the running attempt, token and persisted lease with the same UTC clock
inside the transaction that records the exit. It saves exact scalar, flat
record, Unit and tagged record Result answers using the admitted result
contract. Execution faults retain their normalized primary and cleanup stages
and optional origin. An explicitly authorized reschedule saves the failed
attempt and releases active ownership in the same commit. The SQLite tests
exercise stale completion, expiry, contention, cancellation winner bookkeeping
and exit readback after process death around commit.

The [#64 first generated SQLite execution slice](implementation/issue-64-plan.md#first-generated-sqlite-execution-slice)
joins an exact stored invocation to the ready host's checked default recipe and
its bound store. It checks the pinned implementation and admitted contract
bytes, decodes the input, executes one Handle and releases scoped resources
before the fenced outcome transaction. Missing or incompatible code leaves a
retained block. A host with the same implementation identity and schemas can
release that exact block. Real SQLite tests execute generated work across a
process restart, retain business answers and normalized faults, and show that a
stale Handle cleans up without replacing the winning outcome. The embedding
host supplies the lease period and invocation ID.

The [#64 specialized SQLite executor](implementation/issue-64-plan.md#execute-a-pinned-specialization-in-sqlite)
matches the stored stable implementation ID to a generated factory and Handle
in the ready host. A process restart with reversed recipe order runs the
original actor without evaluating any predicate. Real SQLite tests also
verify a retained block for removed or incompatible code, explicit release
with the compatible recipe, a typed business error, a terminal handler fault,
and scoped resource cleanup. Each execution consumes its recorded selection.
Public wait integration remains separate work.

The [#64 multiple-target executor](implementation/issue-64-plan.md#execute-multiple-pinned-targets-through-one-sqlite-host)
uses the stored public target and implementation together to resolve one typed
Handle in the ready host. The SQLite tests reopen one application store and
execute a generated Unit-to-integer route and a generated record-to-string
specialization through the same worker. Changed specialization order does not
affect execution, and a removed route remains blocked even when a healthy
route uses the same implementation ID. The compatible host can release that
block explicitly. The host keeps its resources available while an active
attempt drains, and the existing store and outcome fences apply to every route.

The [#65 fixed-delay SQLite retry slice](implementation/issue-65-plan.md#first-fixed-delay-sqlite-retry-slice)
snapshots explicit target-wide settings with each accepted invocation. The same
fenced attempt budget counts normalized transient execution faults and expired
leases. A reschedule retains one next eligibility, releases ownership and keeps
the original invocation and selected implementation. An exhausted attempt keeps
its redacted fault. The generated SQLite tests reopen the store in a separate
process with changed host settings, preserve the originally accepted policy,
and verify terminal business errors and effect opt-out. The embedding supplies
the policy and the targeted invocation; checked policy syntax, other backoff
forms, public waits and target/key ordering remain planned.

The [#65 specialization retry test](implementation/issue-65-plan.md#restart-a-retry-of-a-pinned-specialization)
reopens SQLite in a separate process with reversed candidate order and changed
host retry settings. The original actor runs at each stored deadline under
the originally accepted policy, with a fresh lease and scoped resource. The
test checks zero predicate visits after restart, retained fault history and
terminal exhaustion. A resource-free specialization completes a typed business
rejection while the other invocation awaits its retry deadline.

The [#65 retry settings validation](implementation/issue-65-plan.md#validate-retry-settings-against-the-bound-public-targets)
checks each SQLite retry policy against the startup registry's stable public
target IDs before opening the host's resource provider or admitting work. The
tests reject misspelled and case-mismatched IDs, local route names, and
implementation IDs. A configured subset applies only to those targets. Real
SQLite readback after reopening preserves the settings already accepted with
each invocation and applies updated settings to new work.

The [#65 expiry recovery slice](implementation/issue-65-plan.md#retain-an-expired-attempt-without-an-accepted-retry-policy)
retains a terminal `lease_expired` fault when a checked SQLite executor observes
an expired claim whose invocation has no accepted retry policy. Tests reopen
the store with and without current retry settings, verify the exact lease
deadline, and confirm one attempt under the original invocation and selection.

The [#65 retry crash proof](implementation/issue-65-plan.md#recover-a-retry-after-process-death-at-the-expiry-commit)
terminates a SQLite recovery process on each side of its expiry commit. The
replacement executor observes rollback or the committed retry deadline, honors
the accepted delay after settings change, and completes one fresh attempt under
the pinned actor. The expired attempt retains its fault.

The optional [#527 managed setup](implementation/issue-527-plan.md#implement-the-locked-managed-fixture-and-its-verification)
builds two copies of the repository-owned `DSharp.ManagedProbe` fixture for
`net11.0`. Its BCL inspector checks the exact managed file and metadata
before either consumer restore. Separate local locked restores from the
inspected package each execute the addition result `42`. Its dedicated
verifier stages the reviewed fixture and additive tests for the pinned offline
SDK container. The merged fixture supplies the first #87 package build.

The [#87 explicit package build](implementation/issue-87-plan.md) accepts
`DSharp.ManagedProbe@1.0.0`, an existing NuGet lock and one local feed directory
through `dsharp compile`. The CLI pins the complete archive reviewed in #527,
checks the `net11.0` lock and content hash, and runs locked restore from a private
copy of the inspected bytes. It requires the SDK to select the reviewed managed
asset before building the generated C# project. Compiler feature tests execute
the generated D# result and separately exercise the copied managed assembly.
The first slice covers the single approved package and its empty transitive graph.

An internal #58 dependency-graph validator snapshots local integer-indexed
edges and rejects missing nodes or cycles with an index-only witness; the
runtime test covers deep graphs without recursive traversal and input mutation
after validation. It does not read checked registration metadata, initialize a
host, run factories, bind resources, freeze a registry or admit work. Local
indices are not durable identities or a public diagnostic contract.

The [#74 configuration resolver](implementation/issue-74-plan.md) combines caller-supplied
JSON layers in the adopted precedence order and decodes one immutable typed
record. It validates each layer before acquiring the next and checks required
fields on the complete layered record. Tests cover nested fields, whole-array
replacement, optional and explicit null values, and redacted rejection of
invalid inputs. A caller can also supply
explicit base and environment-specific JSON paths. Tests read real files, skip
missing optional sources and return redacted errors for missing required files,
unreadable sources and invalid contents without yielding a snapshot. A trailing
separator or terminal directory navigation reports a redacted invalid path
before source reads. An existing file in the parent directory chain also
reports an invalid path when the source cannot open. An explicit environment
binding maps captured keys to declared fields with literal text or JSON
conversion. Approved keys must contain well-formed UTF-16. Malformed key
declarations report the redacted target field before acquisition. Literal
text bindings require a field that accepts a JSON string.
Incompatible declarations report the redacted field path before source
acquisition. Tests cover precedence, absent keys, and redacted validation of
ambiguous bindings and invalid values. Capture enumeration and disposal failures
withhold the snapshot. A disposal failure preserves any earlier typed input
error or reports a redacted acquisition error when capture succeeded. Caller
cancellation takes precedence. A valid partial override can merge with required
lower-layer fields.
An optional cross-field validator receives
the completed typed record before the resolver returns it. Tests cover successful
validation, rejection with a schema-owned path through nested records, and
redacted validator failures. An invalid selector reports only the generic root
failure.
The process-source resolver reads only approved keys after checking the whole
binding set. Tests cover real process values, absent and empty keys, and redacted
read failures. It decodes each present value before looking up the next key.
Malformed JSON, invalid literal text, or a typed override error stops further
reads. Partial record overrides can receive required fields from lower layers.
Approved keys can also target declared nested record fields.
Sibling overrides merge with settings from lower layers. Invalid and overlapping
bindings fail before process reads, and nested value diagnostics show only the
declared path. An internal profile resolver selects a caller-declared environment
JSON file by explicit name before acquiring configuration sources. Invalid or
duplicate declarations and unknown profiles return redacted diagnostics.
Unpaired UTF-16 code units in a selected or declared name fail this preflight.
Well-formed names select their declared sources by exact ordinal identity.
Internal configuration registrations copy profile and key declarations and
default bytes before source resolution. Tests cover caller mutation, independent
registrations and preserved file and default errors. Caller cancellation is
observed between configuration source reads and around validation. Tests cover
early cancellation, stopping later process reads and withholding a snapshot
after cancellation during validation. A registered profile can also resolve a
caller-supplied environment capture without consulting process values. A caller
cancellation during capture disposes the enumerator and withholds the snapshot.
Callers can set a byte limit on a selected
configuration file. Tests cover the exact UTF-8 boundary, redacted rejection of
oversized files before parsing, and fallback when an optional file is absent.
Capped and uncapped file acquisition observe cancellation around each
synchronous read when the caller's token can cancel. Capped reads also check
cancellation around the final EOF probe. Tests cover stopping further reads and
withholding bytes when cancellation arrives during a read.
Explicit JSON files accept one leading UTF-8 byte order mark. The raw byte
limit includes it. Defaults and supplied environment JSON retain strict decoding.
Base and selected profile file declarations are checked before environment or
file acquisition. Rejected declarations report only their layer and problem.
Unpaired UTF-16 units in a declared path are rejected before file or environment
access. Well-formed Unicode filenames can be read through the selected profile.
A test host uses resolved settings in a generated D# actor after a volatile
claim. An invalid profile and a domain rejection leave their submissions absent
and start no actor. Validated settings determine the generated handler's result.
The [checked-host configuration test](implementation/issue-74-plan.md#gate-generated-targeted-dispatch-on-checked-host-configuration)
starts the embedded host with a generated registration. The generated Handle
reads the typed defaults, base file, selected profile and approved capture
through its provider, and a later file edit leaves that snapshot intact.
Malformed or missing values, domain rejection and an unapproved capture
produce redacted configuration errors before the host opens a provider or
accepts generated Dispatch. Dispatch also stays closed during the provider's
startup and opens after readiness. The fixture records intake in memory.

The #9 setup adds a managed runtime project and test-only manual clock and
scripted randomness harness. #267 adds a typed dispatcher interface, route and
message-contract descriptors, and distinct opaque receipt types. Runtime feature
tests exercise the interface using recording fakes. #59 adds a provisional,
single-process, volatile reference for targeted and publication identity and
lookup: tests cover byte-exact retries and conflicts, pinned selections and frozen
publication intents, and concurrent admission in the shared submission namespace.
Targeted requests also retain an optional copied opaque public-target key; this
does not define its encoding or implement ordering policy.
The reference also exercises a simulated-clock targeted claim, lease renewal and
explicit terminal lease-expiry failure with fenced owners, and stores copied
opaque normal-completion bytes only for a current unexpired owner. An explicitly
reported fault can be rescheduled with a caller-chosen delay; the reference keeps
prior attempt data and requires fresh ownership after simulated eligibility. A
caller can also select retry after an exactly observed expired lease; a tagged
ordered history distinguishes lease loss from a reported fault. A current
unexpired owner can explicitly record an opaque terminal reported fault and an
optional caller-supplied, unverified origin invocation ID. The volatile reference
can retain an optional caller-normalized structured fault report, separating a
primary observation from ordered cleanup observations and preserving a supplied
origin through fault retry, terminal and cancellation-inspection paths. It does not
normalize or redact diagnostics, verify origins or propagate actor fault chains.
The volatile reference
also records cancellation winner ordering and separately retains a still-fenced
attempt's observed normal or fault exit; it does not signal or stop execution.
Test-side reusable scenarios exercise this in-process subset and detect a
deliberately unfenced stale-owner commit. They are not provider certification or
evidence of canonical equality, persistence, restart or durable delivery.
Additional controlled-clock scenarios cover lease renewal, stale observations,
delayed retry eligibility and bounded ownership races. A negative control detects
an actual stale-deadline recovery in the reference store; it does not establish
real-clock or multi-host behavior.
Test-side outcome scenarios also cover cancellation ordering against normal and
reported-fault exits and controlled lease expiry, including a misrouted-request
negative control. They exercise bookkeeping rather than signalling execution.
An opt-in reference operation fences an owned parent attempt while recording an
awaited Invoke child. The existing raw acceptance path still does not validate
parent ownership; neither path implements host authorization or durable admission.
An internal provisional RuntimeStore interface exposes the tested admission,
ownership and outcome operations with explicit capability validation. Reusable
interface-driven scenarios exercise the volatile reference and detect a real
stale-deadline recovery; they do not certify a durable provider or finalize its API.
The [#68 reference operation](implementation/issue-68-plan.md) atomically records
an unexpired owner's normal completion with targeted Dispatch follow-ups in the
same application and in-memory store. Tests cover claimable follow-ups, exact
retained identities, rollback on a later admission conflict, competing commits,
and lease and cancellation precedence. Reusing the completing invocation as a
follow-up rejects the whole batch. A corrected batch can admit follow-ups to the
same target with distinct submission and invocation identities.
Its capability is scoped to the targeted in-process operation.
The [#808 SQLite follow-up slice](implementation/issue-808-plan.md) commits a
fenced normal completion and a batch of prevalidated targeted Dispatch requests
in one application store. It compares retained requests, invocation IDs and
selected implementation IDs before reuse, and snapshots the configured retry
policy for each new invocation. Real SQLite tests cover staged insert failure,
identity conflicts, expired and stale owners, and cancellation without enqueue.
Killing the writer immediately before commit leaves both effects absent.
Killing it immediately after commit retains the exit and follow-ups without
duplicate admission on replay. Host collection of follow-up intents and
publication fan-out remain separate work.
The volatile reference can retain eligible work as explicitly blocked when a
host reports its pinned implementation unavailable or incompatible. Versioned
observations and block IDs fence stale transitions; cancellation remains terminal.
The reference does not itself assess compatibility or select a replacement.
An explicit reference-only failure point and reusable scenarios exercise rollback
after publication ID reservation, and simulate a lost response after committing
the full frozen set; these are not crash or durable-transaction evidence.
This is not a canonical codec, production store or durable acceptance; execution,
result schema validation, retry policy, durable recovery and provider conformance
remain open.
No production dispatcher or application host is implemented. #269 adds the
bounded generated Invoke entry described below. See the
[runtime seam plan](implementation/issue-267-plan.md).

An internal selected-attempt primitive can acquire one caller-supplied async
scope, construct one caller-supplied actor and await one typed Handle callback,
then await scope cleanup on each exit. Controlled tests cover independent
pending attempts, exact values and faults, cancellation, acquisition/factory
failure and cleanup precedence. The caller must supply a fresh factory; this
does not implement selection, claimed invocation, generated-D# host integration,
durable execution or a public runtime protocol. See [#56's plan](implementation/issue-56-plan.md).

An internal single-use wrapper now accepts a complete successful volatile claim
snapshot and checks its recorded implementation against one caller-supplied
identity before decoding or entering that seam. Tests use real volatile claims
to cover exact selection, concurrent independent attempts, mismatch, failed
claims, decode failure and competing starts. This does not revalidate leases,
prevent copied claims, implement binding or selection, run generated actors,
or establish durable execution.

A host-only integration test compiles a D# actor body with an asynchronous
declared resource and runs two volatile claimed attempts through the internal
seams. Distinct substitute dependencies suspend independently; the test checks
message isolation, result and fault propagation, and awaited cleanup. Generated
Handle bodies are static, and that test's per-attempt holder is test code: it
does not establish a generated actor instance or a production host.

The compiler now also emits internal per-attempt actor instance wrappers around
the existing checked Handle bodies. A host-only test creates distinct generated
instances with separate resource dependencies, executes them through the
claim/scope seams, and checks an actor without dependencies and one with a scoped
dispatcher. This does not register actors, acquire resources, fence claims,
or make actor construction available to D# application code.

An internal attempt-owned resource scope supports caller-supplied asynchronous
acquisition and release, including partial setup failure, cancellation,
reverse-order cleanup and shared concurrent disposal. Tests connect it to the
scoped executor and check that all releases are attempted even after failures.
This does not register providers or bind generated resources automatically.

A host-only integration test now acquires generated D# resources through that
owned scope for two claimed generated actor instances. It checks independent
suspended Handles, awaited releases on success and fault, and release of an
already acquired generated resource when a later binding fails. The adapters are
test code; registry-based binding and production hosting remain unimplemented.

An internal observed attempt path retains a typed Handle result separately from
setup, Handle and cleanup exceptions, including a Handle exception alongside a
cleanup exception. Tests cover business-error and Unit-like values, cancellation
objects, claimed single-use selection and awaited cleanup. Its three
claimed-attempt observation paths also retain decoder exceptions as setup
faults before scope acquisition; wrong selections and reused claims still
throw without invoking the decoder. The throwing path remains unchanged. No
retry policy, durable outcome or public error contract is implied.

An opt-in observed owned-scope path retains both setup and cleanup exception
objects when a later resource acquisition fails after earlier acquisitions.
Tests verify reverse-order awaited cleanup and that no actor or Handle runs on
that failure; existing throwing paths retain their prior behavior.

An opt-in claimed-attempt path forwards a per-attempt identity snapshot to
host-provided scope and actor factories. Tests cover two overlapping volatile
claims and their distinct parent/selection identities; this does not expose an
ownership token or establish live lease ownership or production hosting.

An internal caller-supplied recipe catalog now snapshots each selected identity
with its decoder, scope setup, actor factory and Handle callback. Its opt-in
execution path looks up only the claim's recorded identity and has no fallback;
an unknown identity fails before decoding or consuming the claim. Runtime and
generated-actor tests cover distinct selections, one-start and cleanup. The
catalog does not validate the supplied mapping or ensure factory freshness, and
does not freeze callback captures or implement #58 registration, live fencing
or durable execution.
The scoped executor shares a weak reference-identity set across direct and
catalog paths in the same loaded runtime. A previously observed actor object is
rejected before another Handle, including across different result types, and
cleanup is awaited on rejection. The set does not retain actors. This cannot
prove first-use freshness or cover external execution or separately loaded runtimes.
The same executor also reserves each returned scope by weak reference identity
before actor construction. A duplicate observed by either execution path is
rejected without disposing the scope owned by the first attempt. Controlled
runtime and generated-actor tests cover concurrent reuse, a suspended owner,
awaited cleanup and distinct equal-valued scopes. This cannot establish the
freshness of the first returned scope, undo acquisition side effects, detect
distinct wrappers over the same resource, or prevent external use or disposal.

An executed generated-actor host test connects two selected volatile claims to
distinct context-bound dispatcher substitutes. It verifies independent
suspended calls, exact messages and identities, results/faults and awaited
cleanup. The substitutes are test code, not durable dispatch or host routing.
A separate generated-host test captures each claimed message's value in a local
before suspending on its own resource, resumes two attempts out of order, and
checks distinct results and awaited cleanup. The bindings remain test-only.

The generated-actor integration host also exercises actual generated `Unit`
and business `Result.Error` values through selected volatile claims and the
observed path, alongside independent thrown Handle and cleanup faults. Its
host-provided scopes and dependencies are test fixtures, not a production host.

The optional #246 HTTP setup exercises a shared named-client test registration in
separate started generic and ASP.NET hosts using isolated in-memory substitute
handlers. Tests check factory resolution, host isolation and suppression of
synthetic request secrets in captured test logs. This setup does not implement
a production adapter, public resource spelling, host binding or general redaction.
An additional internal, status-only test seam validates a finite configured client
name before acquisition, uses one factory client per GET, and disposes the acquired
request, client and any unread response on success, send fault and cancellation. Tests cover
both host kinds and ensure cancellation does not complete before a controlled
uncooperative send terminates. It reads no body and is not an actor resource,
production binding, response/error contract, retry policy or deadline implementation.
A separate internal reader copies a caller-owned stream to immutable bytes under
a caller-supplied positive limit. Controlled tests cover exact-limit and overflow,
faults and cancellation, including waiting for a read that ignores cancellation
to terminate before the single test owner disposes the stream. This does not
integrate `HttpContent`, resolve its ownership behavior, or expose a D# resource.
An internal handler factory disables automatic cookies. Controlled loopback
tests use it through the existing generic and ASP.NET factory fixtures, verify
that server-set cookies are not replayed and that explicit request-local cookie,
authorization and context headers remain separate. Production host registration
and cookie-using integrations remain open.
A separate internal request builder copies explicit headers into an owned
request without modifying client defaults. Controlled overlapping test requests
retain distinct cookie, authorization and context values after their input lists
change; invalid header-pair diagnostics omit the rejected values and inner
exceptions. This is not a production binding, public request API or general
logging-redaction guarantee.
The internal status attempt also accepts those explicit request-local headers.
Controlled overlapping operations through both test host factories retain their
own cookie, authorization and context, acquire one client each and dispose the
client, request and unread response. Invalid headers are rejected before client
acquisition; tests also cover send faults and awaiting cancelled sends. This
does not add production registration, body handling or a public resource API.
An internal timed status attempt combines an owning cancellation token with a
caller-supplied finite deadline, classifies cancellations only when a known token
establishes provenance, and gives the owner precedence when both signals are set.
Unknown token provenance remains a fault, including cancellation wrapped by
`HttpClient` around its private handler token. Controlled tests cover both signals,
unrelated cancellation and waiting for actual termination. This is not a public
error or deadline configuration contract and cannot force a send to stop.
Controlled generic and ASP.NET factory-host tests also cover an earlier
client-internal cancellation followed by owner cancellation before classification;
the private-token cancellation remains an unclassified fault. This does not
establish provenance for private handler tokens or production host binding.
In both factory-host fixtures a controlled loopback write records one effect
before a test handler holds the reply until the caller's deadline. Explicitly
repeating the same fixture identity/value returns the recorded result without
a second effect; a conflicting value is rejected. The server and the deadline
handler are test fixtures, not a durable remote service, production write API,
or proof of cancellation provenance in the outbound adapter.

The #487 HTTP and SQLite verification preparation uses the trusted SDK and
bootstrap with matching candidate lock inputs and script-disabled dependency
installation. Local configuration tests cover successful preparation and
fail-closed input checks; exact-head hosted verification and pilots remain
required before adoption. Existing verifier and pilot steps are retained.

Additional #244 real-driver tests use one shared data source to run several
awaited commands in each transaction, verify commit and rollback, and overlap
two independently borrowed connections with synchronized transaction state.
This is driver evidence, not a database adapter, actor integration, host
binding, cancellation/quarantine guarantee or cross-store durability.

Additional real-driver tests roll back a transaction after a constraint fault
and cancel a database command after observing its active server wait, await its
termination, then roll back and query on the same connection. These controlled
observations do not establish a general cancellation, quarantine or unknown-commit
contract and do not implement an actor resource.

A real-driver test also uses a unique operation identity and a transaction to
apply one illustrative business update under concurrent matching attempts; it
detects reuse with a different integer input without applying another update.
This is evidence for one application-level pattern, not actor retry, a provider
adapter, unknown-commit reconciliation, an outbox or an exactly-once guarantee.

Controlled real-driver tests also observe a one-slot pool waiting while a
connection is owned, then returning the same backend after a constraint fault or
an active-command cancellation has terminated and its transaction is rolled
back. These cases do not establish safety after an unknown commit or broken
connection, nor implement actor resource binding or quarantine.

A controlled real-driver test also terminates its own database backend before
any commit, observes the failed borrow and verifies a new usable backend sees no
uncommitted row. This is a bounded broken-connection observation, not evidence
for unknown-commit reconciliation, general quarantine or actor resource binding.

Two PostgreSQL tests exercise failures during commit. A deferred foreign key
rejects commit and both writes roll back before a new transaction succeeds. In
the second case, the test observes commit waiting on a test-owned row lock,
terminates that backend, and verifies that a replacement connection sees neither
write. The observed rollback applies to the controlled interruption. Production
commit reconciliation and actor resource binding remain open.

A real PostgreSQL test also drops the application reply after a known commit or
rollback. A different connection checks the stable operation ID and recovers the
stored result or applies the rolled-back operation once. A separate committed
write makes the stored result distinguishable from the current balance. The
injection occurs after the driver returns at the application reply boundary.

Real PostgreSQL tests exercise the business-store outbox boundary. A separate
backend sees neither an invoice nor its outbox intent before commit and reads
both original identifiers and request data after the writer releases its
connection. A conflicting submission ID rejects a second intent and the rollback
removes the second invoice while preserving the original pair. These tests cover
the provider transaction evidence described in OPS-05. Relay delivery and actor
resource binding remain open.

An independent PostgreSQL backend also observes a waiter blocked on a submission
ID. The owner's commit rejects the waiter with a uniqueness error. The owner's
rollback lets the waiter commit its own pair. Both paths leave one complete
invoice and intent with the winning request.

The PostgreSQL reader fixture disposes a sequential reader with rows and another
result set still unread. A following command succeeds within the original
transaction. In commit and rollback cases, a waiting borrower receives the same
backend only after the first borrow closes and sees the corresponding row count.
Another pinned PostgreSQL fixture verifies session cleanup across normal pool
return. On the same backend, the next borrower sees the configured application
name and no temporary table from the previous borrow.

On application fault or cancellation after completed SQL, disposing an
uncommitted PostgreSQL transaction releases its row lock and restores the
original value while the owning connection is still open. A fresh borrow of
the same backend also sees the restored value.

Canceling a queued PostgreSQL pool acquisition leaves the active transaction
usable and the other borrower waiting. After the owner commits and returns the
connection, the other borrower receives that backend and reads the committed row.
A separate PostgreSQL fixture cancels a partially consumed reader while its
backend waits on a test-owned row lock. After reader disposal and transaction
rollback, the same pooled backend reads the original committed value.

A PostgreSQL fixture also withholds a commit reply on a private test socket.
An independent connection sees the committed receipt while the committing
driver is still waiting. Closing that socket makes the driver report a
connection failure. Retrying with the same operation ID returns the recorded
amount and leaves one row. This checks reconciliation of an ambiguous driver
outcome against the selected provider. Production actor binding and retry
remain outstanding under #244.

The optional PostgreSQL provider also has an internal transaction adapter. It
runs ordered parameterized writes through one borrowed connection and can
materialize one bounded single-column query in the same transaction. It closes
the reader and command before committing and returns immutable scalar values
after commit and cleanup succeed. Real PostgreSQL tests exercise reads of the
transaction's own writes, rollback when the row limit or query shape is
rejected, and withholding the read result when PostgreSQL rejects commit.
The adapter retains driver and cleanup errors. Reconciliation remains with the
caller. Generated D# actor resource binding and durable retries remain open
under #244.

The optional #484 PostgreSQL business setup has a separate, locked Npgsql test
project. Controlled local tests use a disposable PostgreSQL server and an
unprivileged role to check rollback, commit, pooled reopen, unique-constraint
failure and invalid-password rejection. This is setup evidence; it does not
implement actor resource binding, a business outbox, a PostgreSQL RuntimeStore,
crash durability or a production database configuration. The network-disabled
verifier and real failure/clean pilot require exact-head hosted verification
with the pinned SDK image; local image-pull limitations are recorded in the plan.

An internal Linux x64 filesystem reader opens a configured directory once and
constrains each later path lookup to that directory handle. It reads regular
file entries without following symbolic links and returns bounded immutable
bytes after closing each read. Real private-directory tests cover nested names,
denied paths, cancellation, concurrent calls and disposal. Production actor
resource binding and durable retries remain #245 work.

A separate internal replacement capability uses the same opened directory
authority on Linux x64. It accepts one file name and immutable payload, writes
and closes an exclusive same-directory stage and publishes it with one atomic
rename. The destination is left intact if publication fails. Tests exercise
repeat replacement, independent destinations, old and new readers, input
rejection, cancellation before acquisition and cleanup after a real rename
failure. This verifies atomic visibility for the destination entry. Platform
support beyond Linux x64 and restart durability remain open.

The [checked filesystem binding test](implementation/issue-245-plan.md#bind-an-atomic-replacement-capability-to-a-checked-actor)
uses a generated D# actor with a host-owned replacement capability configured
for one Linux x64 directory. Overlapping calls get separate attempt bindings
and return UTF-8 byte counts. A cancelled call creates no file, a non-leaf name
is refused, and a failed publication preserves the existing directory and
removes its stage. Each attempt binding releases, and the host releases the
shared capability at shutdown. Repeating the same replacement leaves one
complete file at its destination. The compiler rejects placing the filesystem
interface in actor messages or results and aliasing the dependency in Handle.
This proof uses the checked host's internal executor.

The [SQLite filesystem retry test](implementation/issue-245-plan.md#repeat-a-confined-replacement-after-a-sqlite-restart)
uses a generated D# actor to replace a file and then reports a retryable fault.
SQLite retains the reschedule with empty diagnostic data. A fresh process
honors the original retry time and actor selection, repeats the same replacement,
and commits the typed byte count. Each attempt releases its binding and the
configured directory capability closes with its host. The final directory
contains one complete destination and no staging file. This verifies repeat-safe
contents for the tested operation across process restart. Filesystem power-loss
durability and atomic coordination with SQLite remain open.

An internal Linux x64 writer creates one new direct file within the opened
directory and writes bounded immutable chunks. Existing entries are refused.
The operation closes its file on completion, failure or cancellation. Tests
verify that a later fault, cancellation or byte-limit refusal leaves the bytes
already written and releases the descriptor. Independent writes retain their
own files and counts. This create-only operation is separate from atomic
replacement and production actor binding.

The [generated direct-write test](implementation/issue-245-plan.md#observe-partial-direct-writes-in-a-generated-actor-attempt)
binds this writer through the checked host on Linux x64. A peer finishes and
returns its UTF-8 byte count while the first write holds its file open.
Cancellation after a completed chunk and an independent byte-limit failure
each leave the completed prefix and close the acquired descriptor. A repeat
create at the partial destination preserves its bytes. The attempt bindings
release individually, and shutdown closes the configured directory.

The [configured filesystem capability](implementation/issue-245-plan.md#share-one-configured-filesystem-capability-across-actor-attempts)
shares one opened Linux x64 directory, a byte limit and an explicit operation
set across checked actor attempts. A generated actor reads and replaces files
in the opened directory after its configured path is renamed. Concurrent reads
return separate immutable strings. A create-only host permits creation and
refuses reads and replacement. Invalid operation settings fail startup, and
host shutdown closes the directory descriptor. This capability is internal to
the runtime and checked host.

Filesystem tests use an owned temporary directory to compare direct writes with
staged replacement. A cancelled second write leaves the flushed prefix of a
direct overwrite. Cancelling before the staged file is moved preserves the old
destination and removes the stage. Repeating the replacement with identical bytes
leaves one destination with the expected content. In-place writes through a
confined capability remain open.

With two overlapping staged replacements in a test-owned directory, cancelling
one removes its stage and preserves the other stage and the old destination.
A second attempt to acquire the same stage name also leaves the owner's bytes
intact. The owner can then publish, leaving one destination and no staging file.

Two further filesystem tests observe move failures after a stage is fully
written and closed. A no-overwrite move preserves the already published file.
An overwrite move targeting a directory leaves that directory and its child
intact. Both failures remove the owned stage, and retrying after correcting the
directory destination publishes the original replacement bytes.

On the tested filesystem, a reader opened with read and delete sharing can
finish reading the original file after a same-directory replacement. A new
reader sees the complete replacement while the original handle is still open.
Both handles are disposed and the test directory is emptied.

Two filesystem fixtures test immutable read results and cleanup after a short
read. A completed result keeps its bytes after the file and scratch buffer are
reused. In-place truncation between two reads causes premature EOF and returns
no partial value. An exclusive writer can then restore the file, and a retry
reads its complete contents.

The internal owned-attempt executor also scopes a real exclusive reader in a
test-owned directory. The active attempt blocks a conflicting open. A handler
fault or cancellation between reads leaves no result and releases the handle.
A later attempt reads the complete immutable bytes, then releases its reader.

The volatile claimed-attempt fixture also checks cleanup before actor
construction. A sharing error or cancellation during acquisition of a second
reader releases the first owned handle and leaves an external reader usable.
Neither case runs the actor or handler. A fresh claim acquires both readers,
reads their values and releases them in reverse acquisition order.

In a test-owned directory, a volatile claimed attempt publishes a staged
replacement and then faults before recording completion. Explicit rescheduling
reclaims the same invocation with a fresh attempt. It repeats the replacement
with the admitted bytes, leaves one complete file and records the result under
the new attempt identity.

#60 first added an internal schema-version migration coordinator over a
caller-supplied connection, tested with a deterministic fake provider. That
coordinator alone does not establish physical rollback, persistence or restart.
The optional #10 SQLite setup exercises that coordinator against a real file,
including transaction rollback and reopening. It does not implement an actor
schema or establish crash durability.
The next #60 slice adds an internal version-one SQLite identity schema for
submissions, invocations, attempts, publications and delivery identities. Its
real-provider tests cover relational constraints and reopening. The tables alone
do not provide atomic admission, immutable acceptance or crash recovery.
An internal file opener now checks DELETE journal mode and configures foreign
keys, FULL synchronous mode and an initial busy timeout before applying that
schema. Tests check these settings and preserved records across reopen. The host
still owns local file selection and process ownership; callers control the
returned connection.
An opt-in version-two migration adds raw per-attempt normal/fault exit and
ordered fault-observation tables. Real SQLite tests exercise upgrades, rollback
and reopen while the default version-one path continues to reject newer files.
These tables do not implement a writer, ownership fencing, normalization or
typed validation of fault origins.
An opt-in version-three migration adds raw lifecycle and ordered recovery
records, including separate lease-expiry and reported-fault tags. It preserves
prior schema targets; it does not implement state transitions, fencing or host
availability checks.
An internal SQLite write-batch helper snapshots trusted statements and parameters
before executing them in one transaction. Real-provider tests cover commit,
rollback and a deferred-constraint commit failure; this is not an admission
protocol, ownership fence or durable acknowledgement.
An opt-in v3-to-v4 binding validates stored application IDs and installs ordinary
row guards in one SQLite transaction. Tests cover reopen and competing binders;
the host still owns path selection and existing-file provenance. The bound path
currently rejects IDs containing NUL or unpaired UTF-16 and does not defend
against deliberate changes to the trusted schema.
An explicit path now initializes a fresh file or upgrades a supported v1/v2
file and binds it in the same SQLite transaction. Tests cover preserved records,
mismatch rejection, competing binders and rollback of an intermediate upgrade.
An internal bound-file reader retrieves one invocation's stored requested and
selected IDs, opaque input, target and unverified ancestry after reopen, including
publication-derived work. It does not select implementations, decide availability,
claim work or execute actors.
An additional real SQLite test commits model-shaped records in one process and
reads them from a second process after the writer exits, including pinned
selection, encoded inputs, fault/lifecycle rows and separate application files.
This demonstrates normal committed-file persistence, not SQLite admission,
power-loss recovery or host availability reporting.
An internal bound-file reader can also retrieve a saved publication, including
one with no deliveries, and an individual delivery's frozen requested/selected
IDs after reopen. Separate reads are separate snapshots; this does not perform
publication admission, fanout or execution.
Another real SQLite test accepts targeted and publication records in the #59
volatile reference, maps them to the schema in a test-owned transaction, and
reads the saved input and pinned identities after that writer process exits.
That test mapping is not SQLite admission or provider conformance.
The [#60 completion audit](implementation/issue-60-plan.md) maps its schema,
transaction, migration and normal process-reopen criteria to the real-provider
tests. Actual durable admission remains #61; implementation availability and
execution remain #64. Neither is implied by the schema evidence.

The first [#69](https://github.com/gajo357/dsharplang/issues/69) SQLite
publication slice atomically accepts a prevalidated set of frozen subscription
intents, including an empty set. A matching retry after reopen returns the
retained publication and pinned selections before running the caller's selector.
Real SQLite tests exercise concurrent retries, shared submission conflicts,
rollback during intent writes and separate-process death just before and after
commit. The acceptance operation records prospective deliveries only.

The [next SQLite slice](implementation/issue-812-plan.md) discovers pending
subscription IDs for a retained publication and materializes each frozen
pair as one detached invocation with an eligible lifecycle row. It uses the
stored public and selected actor IDs and reads the original encoded input
through the pinned-work reader. Provider tests cover partial expansion after
reopen, competing writers, staged-write rollback and process death on both
sides of commit. Host dispatch, publication claims and subscriber execution
remain separate.

An [internal host admission operation](implementation/issue-814-plan.md)
binds checked subscription selection to the active host's SQLite store. It
encodes one typed message, freezes independent durable route pins, and returns
the retained publication identity after commit, including for an empty set.
Real-file tests cover rejection before writes, a lost acknowledgement retried
with a changed registry, and shutdown draining admitted publication. Public
Dispatch wiring is exercised by the [scoped SQLite dispatch fixture](implementation/issue-816-plan.md).
The embedding binds the existing generated one-argument `Dispatch` to a stable
submission ID, a local message contract and a durable typed codec. A scoped
call acknowledges with the stored publication ID after commit. The fixture
retries a committed empty publication on a new host after losing its
acknowledgement and verifies that the new subscriptions affect only fresh
publications. Automatic expansion, claims and execution remain separate.

An [explicit SQLite recovery pass](implementation/issue-818-plan.md) discovers
a bounded snapshot of pending frozen deliveries across retained publications
in the bound file. It expands each pair independently and resumes unfinished
work on a later pass without requiring a publication receipt. Real SQLite
tests cover reopening, bounded progress, competing passes and interruption
between commits. The pass does not start a background worker or claim attempts.

The [explicit SQLite delivery ownership entry](implementation/issue-820-plan.md)
claims a materialized delivery by invocation ID. Competing workers can acquire
only one active lease for that delivery, while a second subscription from the
same publication can progress independently. Real SQLite tests cover the
separate targeted and publication gates, a lost claim acknowledgement, and
lease replacement after killing a writer. The replacement retains the frozen
payload and route.

The [delivery outcome slice](implementation/issue-822-plan.md) adds fenced
terminal results and normalized faults to that explicit SQLite entry. Real
SQLite tests retain a typed business error beside a failed peer, preserve the
receipt and detached ancestry, and reconcile a lost outcome acknowledgement
after reopen. Targeted and publication exits remain separately gated.

The [bound SQLite publication executor](implementation/issue-824-plan.md)
uses the frozen target, implementation and input contract to run one generated
subscriber Handle with an owned attempt scope. It retains the fenced result or
fault independently from peers and the receipt. Missing or incompatible code
blocks only that delivery until a compatible host releases the exact block.
The worker separates targeted and publication sources and leaves lease
recovery explicit.

The [fixed-delay publication retry slice](implementation/issue-826-plan.md)
freezes configured public-target settings per accepted SQLite intent, then
copies the snapshot into the invocation in the expansion transaction. A
transient execution fault and explicit lease recovery use the existing
attempt budget and persisted delay. Generated tests reopen with changed
settings and verify that only the affected delivery retries, even as the
receipt and peer result stay stable. Tests also cover previously unconfigured
intents and rollback of a failed policy-bearing acceptance. Background
scheduling and broader retry policies remain separate.

The [SQLite delivery discovery slice](implementation/issue-828-plan.md) lets a
bound embedding find a bounded set of already-materialized publication deliveries
from the store after reopening. The snapshot shares the fenced claim eligibility
rules and issues no leases. Real SQLite tests exercise competing observations,
independent generated handlers, and eligibility at a persisted retry deadline.
Expansion of pending intents and recovery of expired leases remain explicit.

The [bound SQLite publication pass](implementation/issue-830-plan.md) combines
explicit expansion with a bounded candidate snapshot and fenced execution of
its pinned handlers. Real SQLite tests resume partial fan-out after reopening,
retain independent outcomes, and allow a competing host to process a peer
while an attempt is held. The caller supplies both limits and controls when
to call the pass. Cancellation leaves unstarted deliveries available.

The [SQLite publication expiry batch](implementation/issue-832-plan.md) lets a
bound caller recover expired delivery leases after reopening without saved
invocation IDs. It snapshots a limited set of observations using the persisted
clock and applies the existing owner fence and accepted retry policy to each.
Real SQLite tests verify that live and targeted owners stay untouched, competing
callers retain one exit per attempt, and cancellation leaves untouched leases
available after a commit whose acknowledgement was lost.

The [bound SQLite restart pass](implementation/issue-834-plan.md) recovers a
bounded set of expired publication leases before the existing expansion and
execution steps in one ready-host admission. The result reports recovered
deliveries separately from new expansions and execution attempts. A real
SQLite test reopens a file with one expired delivery and a pending peer,
completes the peer, and verifies the recovered delivery runs its original
implementation when its stored retry delay expires. Stopped and mismatched
hosts leave the stored work available for a later pass.

The [SQLite publication integration case](implementation/issue-836-plan.md)
calls generated one-argument `Dispatch` and reads the committed receipt and
both frozen selections before any handler runs. It partially materializes the
fan-out, reopens with reversed specialization order, and lets a competing
host finish one delivery while the other handler is held. The held delivery
then faults. Both outcomes belong to separate detached invocations with their
original selections, and retrying the generated call returns the original
receipt without creating work.

The first #78 slice adds internal JSON scalar primitives for bool, int32 and
string, including explicit nullable variants and redacted root-path decode
errors. Tests cover type, range, Unicode and malformed-input rejection. This is
not an adopted public API, composite/Option encoding, canonical durable codec
or actor admission support; #78 remains open.
A [public encoding proposal](implementation/issue-78-contract-proposal.md) is
explicitly unadopted and identifies the remaining decisions and required evidence.
A separate [scoped Unit representation decision](implementation/issue-78-unit-json-decision.md)
selects a representation if reviewed and merged; it does not implement a codec
or adopt the broader proposal.
Internal signed and unsigned 64-bit scalar codecs and record fields, including
nullable and optional fields, also round-trip through nested union/tree bridges
without floating-point conversion; typed integer decoding rejects out-of-range
or fractional numbers and reports redacted paths.
Internal signed and unsigned 64-bit arrays and string-keyed maps also support
nullable elements and independently nullable or optional collections, with
full-width boundary values, copied snapshots and indexed redacted errors.
Internal decimal scalars and record fields decode only exactly representable
.NET decimal values, including exponent forms, and reject overflow or precision
loss with redacted errors. Typed decimal encoding follows decimal value/scale;
the separate exact-number token retains original JSON spelling when needed.
Decimal conversion scans long mantissas without making another full mantissa
copy; JSON parsing and the raw token still allocate with input size.
Decimal arrays and string-keyed maps now compose through internal record and
union fields, including nullable elements and optional or nullable collections,
with copied snapshots, redacted indexed errors and bounded nesting.
Test-owned integration also validates a nested typed union, transfers its copied
bytes through the volatile reference and real SQLite, and decodes them after the
writer exits. It checks null versus missing fields and rejects corrupt input with
redacted errors. SQLite remains opaque; this does not implement durable admission,
an adopted message format, or a schema-version negotiation policy.
The next internal slice handles arrays of these scalar and nullable element
types, including two-level int32 arrays, with generated indexed error paths and
read-only decoded collections. This array slice does not establish a D#
collection codec or define union or Option encodings.
An additional internal descriptor handles records of the supported scalar
kinds, preserving missing versus explicit-null optional fields and returning
redacted schema-field error paths. Its case, unknown-field and duplicate-field
policies are provisional; it does not construct application records or establish
a public record, Option or durable schema-evolution format.
The same internal descriptor now supports nested record snapshots up to depth
64, including nullable nested fields and escaped nested error paths. Internal
fields can also contain arrays of explicitly described records, with nullable
array presence and redacted indexed child paths. Elements must be non-null
snapshots of the exact child descriptor. This does not construct D# records or
define union/Option or durable encoding contracts.
Internal record fields also support non-null bool, int32 and string arrays,
including nullable array presence, with copied snapshots and redacted indexed
errors. Separate internal descriptors support nullable scalar elements as well,
independently of array nullability; public collection mappings remain future work.
An internal experimental tagged-union codec composes explicit case descriptors
with optional record payload snapshots and redacted path-aware failures. Its
object shape is provisional and does not adopt a public D# union, Option or
durable message format.
Internal record fields can compose that union descriptor in either direction,
including through record arrays, with exact descriptor identity, nullable
presence and redacted nested paths under the combined depth limit.
Nested tagged unions and record payloads now write to their containing JSON
writer directly, avoiding intermediate encoded byte arrays at each union layer;
feature tests preserve existing bytes, null entries and typed round trips.
Union and record composition now reads parsed JSON elements directly, so invalid
UTF-8 in nested union payload strings and keys returns a redacted indexed or
schema-field error rather than escaping as a transcoding exception.
An internal exact-number token codec and record field preserve large JSON
integers and decimal/exponent spellings without binary floating-point conversion.
This does not establish numeric comparison or a canonical durable format.
Internal record scalar arrays also support exact-number tokens, including nullable
elements and nullable or optional array fields, with indexed redacted errors.
Internal record fields can also contain arrays of one exact tagged-union
descriptor, with nullable or optional array presence and redacted indexed errors.
Separate internal union-array descriptors also support nullable elements while
preserving null-array, missing-field and union-case distinctions.
An independent internal JSON value tree supports heterogeneous nested scalar
lists and string-keyed maps, exact number spellings, owned snapshots, a bounded
depth and redacted indexed errors. It is not yet a public D# or logging API.
Record fields now stream these trees to their containing writer without an
intermediate encoded byte array or child-array clones during traversal, while
external snapshots remain owned and existing provisional bytes are preserved.
The tree reader constructs indexed error paths on failure rather than allocating
them for every successful element, retaining first-error ordering and redaction.
It also snapshots parsed list and map buffers once instead of cloning the same
new array twice; validation and owned snapshots remain unchanged.
Internal record descriptors also support required and nullable nested int32
arrays, with owned rows, optional nullable presence, typed tree/union round trips
and redacted indexed errors. This does not adopt a public JSON encoding contract.
The internal record codec also supports maps of integer arrays, preserving owned
snapshots, nullable presence, key validation and redacted indexed failures.
An independent internal decoder composes bounded nullable, list and string-keyed
map descriptors around bool, int32 or string leaves. It produces immutable JSON
trees and preserves first-error ordering and redacted indexed paths. It does not
define a public D# codec, an Option encoding or a durable-message format.
Those composable descriptors also admit explicit existing record and union
descriptors as leaves, with checked nesting, typed recovery and redacted errors.
They also validate int64, uint64, exact decimal, finite float and raw JSON number
leaves using existing scalar rules while preserving accepted numeric tokens.
An internal checked encode path validates a collection tree against the supplied
shape before returning owned bytes, preserving token spellings and redacted errors.
An internal adapter encodes finite binary32/binary64 values as JSON number
nodes and converts number nodes back using invariant nearest-representable
rounding, retaining signed zero and rejecting overflow. It rejects non-number
nodes and non-finite inputs with structured errors. It also encodes arrays of
these values, including nullable elements, with owned snapshots and redacted
first-invalid indexed errors. It decodes required and nullable float arrays with
invariant rounding, returning fresh arrays or a redacted first-invalid indexed
error. Explicit internal record descriptors also support required and nullable
finite float fields, including optional presence and redacted field-path errors.
Typed record arrays likewise support finite floats, nullable arrays and elements,
owned snapshots, and redacted indexed errors, with a scalar-array tree bridge.
Typed record maps support finite floats and nullable maps and values with the
same snapshot and redacted indexed-error behavior and a scalar-map tree bridge.
An opt-in internal binding associates a caller-assigned opaque identity with
one record or union descriptor, requiring exact metadata equality before decode.
It owns identity and payload snapshots; a SQLite fixture verifies matching,
wrong-identity and corrupt-data behavior after a writer process exits. Callers
own identity uniqueness and versioning; this does not infer compatibility or
implement durable admission.
An opt-in codec-local catalog rejects duplicate identities across record and
union bindings and resolves exact identities to the requested kind before
encoding or decoding. Encoding also requires the bound descriptor and returns
an owned identity/payload pair. Unknown, wrong-kind or wrong-descriptor inputs
return a redacted mismatch; the catalog does not register actor routes or assign
versions.
An opt-in v1 fingerprint describes the exact ordered record/union descriptor
shape and is reproducible across independent processes. Callers must combine it
with a logical namespace: unrelated contracts with the same shape have the same
fingerprint. It does not establish semantic compatibility, authenticity, schema
evolution or durable admission.
An opt-in internal builder combines caller-supplied namespace bytes and that
shape fingerprint into a framed, owned identity for the existing codec catalog.
Callers remain responsible for namespace uniqueness and versioning.
A separate-process SQLite fixture stores identities from two logical namespaces
with the same record shape, then reconstructs catalogs after writer exit and
checks namespace and changed-shape rejection and redacted corrupt-data errors.
The fixture uses direct SQL and does not implement durable admission.
An opt-in internal contract decoder rejects metadata or payloads exceeding
caller-supplied byte limits before reading or copying either input. Within its
limits it delegates to the existing catalog. This does not bound all parser
allocations or implement transport or durable admission limits.
This does not define a public wire contract.
Explicit internal record fields can hold those value trees through nested records
and unions, with a combined 64-container bound and redacted nested errors.
Nullable tree fields can also be optional, retaining missing, explicit null and
present non-null values as distinct internal states.
Explicit internal adapters map typed record and union snapshots to JSON value
trees and back using a supplied descriptor and the existing provisional codecs.
Those adapters also map standalone record and union arrays, including nullable
union elements, with indexed redacted failures and bounded nesting. Nullable
record-array elements also round-trip as fields and standalone tree mappings.
Internal record fields can contain string-keyed maps of one record descriptor,
including nullable or optional map presence, with indexed redacted errors.
Standalone typed record maps also map to and from JSON value trees using an
explicit descriptor, retaining snapshots, exact values and indexed errors.
Nullable record-map values are supported in fields and standalone tree mappings,
independently of nullable or optional map presence.
Internal record fields also support boolean, integer, string and exact-number
string-keyed maps, including nullable or optional map presence, non-null typed
values, immutable snapshots and redacted indexed errors. Explicit variants also
support nullable scalar values, independently of nullable or optional maps.
Standalone typed scalar maps now also round-trip through JSON value trees using
an explicit scalar kind, with nullable entries, exact number spellings,
immutable snapshots and redacted indexed failures.
Standalone typed scalar arrays also map to and from JSON value trees using an
explicit scalar kind, retaining nullable entries, exact numbers, copied values,
depth limits and redacted first-error indexes.
Record fields can also hold string-keyed maps of one tagged-union descriptor,
with nullable or optional map presence and indexed redacted errors. Explicit
variants also allow null union values, and standalone union maps map to and
from value trees using a supplied descriptor. Runtime tests also exercise rejection
of delegate, Task, disposable and mutable foreign values at the internal record
and scalar-map boundaries without invoking sentinel callbacks or exposing contents.
Test-owned composition also round-trips nested JSON bytes through the volatile
targeted-submission reference, including copied metadata and byte-sensitive retry
conflicts. That reference accepts opaque bytes without JSON validation; this
evidence does not implement durable admission or an adopted message contract.
An internal validated union payload now snapshots bytes before decoding against
an explicit descriptor and returns redacted errors or a decoded immutable value
with defensive byte copies. A test-owned caller demonstrates validation before a
volatile-reference handoff; no store admission policy is implied.
The same internal payload can be created from an already descriptor-checked
union, encoded and recovered through that test-owned reference handoff while
preserving exact numbers, null/missing distinctions and immutable snapshots.
An equivalent internal record-root payload validates a copied byte snapshot or
encodes a descriptor-checked record; its tests cover nested record arrays and
the same test-owned handoff without changing store admission.

The original executable baseline is recorded in [bootstrap scope](../COMPILER_BOOTSTRAP.md).
The matrix below includes subsequent implemented feature slices.

The inventory application example uses the current multi-file compiler subset;
its verifier checks and compiles the actual sources and executes the generated
pure calculation, immutable stock copy update and multiple inventory inputs;
the application module also constructs and updates the imported stock record
and verifies the resulting balance across multiple inputs. It independently
inspects original and returned generated stock values for a separate sale, with
a clean-source negative control for that direct observation. Clean-source negative
controls reject constant implementations that would still return 42 for the
summary.
It does not demonstrate an actor runtime or an SDK scaffold.
An automation test also runs its documented command from a clean committed source
export after checking the application instructions and their local links.
The command builds a copy of the checkout compiler in a private temporary
directory; a read-only-source test verifies it does not write compiler outputs
back into the checkout.
Its quick reference reproduces those source files and is checked for drift and
unmarked D# examples.
The example and scaffold relative Claude imports were checked with Claude Code
2.1.332 against a local mock, including controls without imports.
This status describes tested implementation, not the full syntax draft.

The [pipes, partial application and logging specification](DSharp_Pipes_and_Logging.md)
is a target addition tracked in #129–#136. Issue #135 implements the ordinary
function partial-application slice below. Issue #136 adds synchronous Result
helpers; #219 adds task-input `map`, #221 adds the asynchronous `andThen`
combinations, and #223 adds task-input `mapError`, `tap` and `tapError`.
The #130 contract remains open: task-valued `map` payloads are not supported
in stored Result values. The [task-valued Result proposal](implementation/issue-130-task-result-proposal.md)
compares a narrowly classified execution value with the current rejection; it
does not change the compiler or the separate task-collection boundary. Callable HTTP preprocessing, Logger and the remaining
#129 integrations remain future work.
The #35 plain-pipe and #36 tuple milestones retain their tested scope.

Actor declarations now expose checked Handle input/result, dependency and source
metadata, with internal generated bodies. Tests execute those bodies through a
host-side harness for values, `Unit`, business `Result.Error`, await, helpers and
borrowed resources; D# code cannot construct or directly call an actor. Host-owned
dependencies cannot be released, aliased or forwarded as ordinary values, and
async borrowed operations must be immediately awaited. Registration, a production
dispatcher and durable execution remain unimplemented.

An explicit async top-level host entry can directly await a targeted
`Invoke<Actor>(message)`. The compiler checks the actor's Handle input and emits
the exact Handle result through a host-supplied `IActorDispatcher`; recording
tests execute generated value, Unit and business-error results and isolated
host contexts. A directly awaited targeted `Dispatch<Actor>(message)` can be
the final result of an unannotated async host entry; it yields an opaque runtime
invocation receipt and shares the target route with Invoke. Recording tests
exercise pending fake acceptance, exact receipt identity and isolated hosts.
Receipt construction, source annotations and storage are not supported. An
explicitly typed ordinary async function may directly await a fully applied
Invoke entry or another such function; generated calls forward its host-supplied
dispatcher, including across tested qualified and recursive chains. Recording
tests exercise interleaved hosts, pending calls and faults. An otherwise empty
inferred async module function can directly await and return either opaque
Dispatch receipt through a fully applied nongeneric relay, forwarding only data
parameters or Unit. Recording tests cover separate receipt kinds, interleaved
host scopes and faults. Generated direct entries and qualified relays also preserve
cancelled task state and token provenance, synchronous and asynchronous fault identity,
and independent pending hosts for all three dispatcher operations with recording fakes.
This does not implement host cancellation policy or prove durable acceptance. Receipt
storage, captures, partials, unawaited calls and
dispatcher operations inside lambdas remain unsupported. A resource-free actor Handle whose sole
result directly invokes a target can also use an explicit host-supplied
dispatcher. Its message may use the input, sequential proven pure immutable
locals (including destructured pure tuples), record fields (including pure conditional access),
record construction and pure copy updates, declared union cases with pure payloads,
immutable list and tuple literals of data types with recursively pure elements,
immutable Map/Set empty factories and Set.from with a pure input list,
scalar interpolation with recursively pure holes,
pattern matches with data bindings and recursively pure guards and arms,
primitive literals and pure boolean `!`,
`&&` and `||` expressions, immutable-data equality, nullable-record and nullable-union fallback with recursively pure operands, built-in `int` ordered comparisons and nonnullable
fallbacks from `int?`, `bool?` or `string?` whose operands are proven pure,
explicit typed nulls and pure non-null lifts for those nullable types, plus
conditionals with pure conditions and
statement-free pure branches. Arithmetic and arbitrary calls remain outside the
message proof. Before that Invoke, a local can also receive immutable data
from a completed owned-resource scope acquired by direct construction or a
direct checked owned function factory, or an inline-constructed interface implementation
method including an interface default, with immutable arguments. Sequential
direct resource calls and immutable local results are supported. Owned Result
factories may be propagated directly into that scope; a factory Error returns
before dispatch. Async factories are directly awaited.
An immutable condition or exhaustive match can select which completed owned
scope supplies a Handle local before Invoke. Each branch proves its own
acquisition and operations. An immutable match payload can supply arguments
to its arm's acquisition, operations and guard. The selected scope releases
before Invoke, and unselected factories stay uncalled.
A checked Result from an operation on the owned receiver may also propagate
inside the scope. Generated tests verify synchronous and immediately awaited
calls, a later operation using the successful value, early typed error return
after release, and release failure taking precedence before Invoke.
A checked conditional statement inside an owned scope can return immutable
handler data from one branch. Its continuing branch still needs a direct owned
operation before Invoke. Generated tests verify that early return releases the
resource and skips the later operation and actor wait, and that release failure
takes precedence.
Direct Unit-valued resource calls can also be statements within that scope;
async calls and async release are awaited.
A sequential loop over a proven immutable list can await multiple direct
operations on that receiver for each item. An immutable result can feed a
later operation in the same iteration. The Unit body still ends in a direct
operation, and the continuing scope needs separate owned work because the list
can be empty.
A braced Unit scope can also stand on its own before a directly awaited Invoke.
Its operations use the same owned receiver and proven immutable inputs. The
generated host exercises two consecutive scopes and verifies that operation or
release failure stops Invoke.
A Unit loop before a directly awaited Invoke or its checked relay can acquire a
separate braced Unit resource scope for each item of a proven immutable list.
The item is lexical to its iteration. Each scope releases before the next
acquisition, and an empty list skips all acquisitions. Generated tests verify
that acquisition, operation and release faults prevent the actor wait.
Each iteration can bind immutable data from a completed scope before acquiring
its final Unit scope. Generated execution checks that a read result feeds the
separate writer's acquisition and operation, and that each release finishes
before the next acquisition. The result binding is lexical to its iteration.
An iteration can name the immutable `Result<Unit, E>` from its completed writer
scope and propagate it as the final expression. A typed refusal returns after
the writer releases and skips later items and Invoke. This works before direct
Invoke, an ordinary Invoke relay, or Invoke inside a directly awaited actor helper.
An immutable conditional or exhaustive match can select the writer that
supplies that result. Generated tests check that the unselected writer stays
unacquired and that the chosen writer releases before propagation.
A checked item can propagate that named result before acquiring a second owned
scope in the same iteration. A refusal skips the second scope, later items and
Invoke. The second scope releases before the next iteration or actor wait.
An item can propagate a typed Result immediately after its checked reader
releases. A refusal skips the item's writer, the remaining items, and direct or
relayed Invoke. A release fault takes precedence over the pending refusal.
A batch item can also name the immutable Result from its first completed reader
scope and propagate its successful value into a local for the separate writer.
Generated direct and relay tests cover typed refusals and release faults before
writer acquisition, and retain the original Invoke request and result.
A completed reader can also supply the whole batch. A direct or relayed Handle
can name the reader's immutable `Result<List<T>, E>`, propagate it after release,
and iterate the returned list for checked writer scopes. Generated tests cover
empty lists, reader refusal before any writer acquisition, release faults that
take precedence over refusal, and forwarding of the original request and reply.
Source checks reject aliases of the result or list, unrelated batch sources,
and actor waits within either owned scope.
A checked conditional or exhaustive match can select that reader before
propagation. Direct and ordinarily relayed Invoke tests exercise both readers,
including a faulting unselected acquisition and the selected reader's distinct
typed refusal. The compiler still requires the original Result and list,
an immutable selector, and owned work in every arm.
A directly awaited same-actor helper can use this batch proof with a named
result from a single reader, a conditional selection, or an exhaustive match.
Generated tests check both selected readers, typed outcomes after release, and
writer and Invoke ordering. The helper receives the original Handle request
with eligible literal arguments and can forward that request to Invoke.
The immediate batch can also iterate a list field of the immutable record
returned by the named reader Result. Direct, relay and same-actor helper tests
cover nested fields, refusal before writer acquisition, and release precedence.
The source must still trace to the original propagated value.
After propagating that named result, a pure guard can use the released reader's
immutable metadata to return a typed refusal before any writer or Invoke.
Continuing paths use the original list field for the checked writer batch.
Generated direct, relay, and same-actor helper tests verify reader release
fault precedence and forwarding of the original request and reply.
The guard input and list can also come from destructuring a tuple field of the
immutable record returned by that same result. Direct, relay and same-actor
helper tests verify that the original tuple supplies both values, a refusal
skips writers and Invoke, and aliases or reconstructed tuples are rejected.
A two-batch same-actor helper can also propagate the named result of its second
reader after release. The first reader and writer batch finish before the
second acquisition. The second result supplies its own guard and writer list.
Generated tests cover an empty second list, typed refusals before the second
writer, and first-batch cleanup faults that prevent the second acquisition.
The helper can choose or skip this second batch using an immutable condition.
Both continuing paths forward the original request. Tests verify that the
skip avoids the second acquisition and writes and that the selected arm
still propagates its own named result after release.
A directly awaited same-actor helper can also propagate its first reader's
named result after release before the first writer batch. A typed reader or
writer refusal stops before the second acquisition. Each continuing batch
uses its own reader's list, whether the second batch is required or optional.
A Handle can also await an ordinary Invoke relay after two checked batches
that each propagate the named result of their released reader. Each writer
loop uses its own reader's list. Generated tests verify that first-batch
refusals and cleanup faults stop the second acquisition, both batches finish
before the relay, and aliased results and cross-sourced writer lists are rejected.
A direct Invoke can follow the same two checked batches. Both named results
are propagated after release. A typed guard can stop its batch before writer
acquisition, and a refusal in the first batch prevents the second acquisition.
The generated direct example forwards the original request and exact reply.
Either of those two batches can propagate its reader result inline while the
other propagates its own named result. Generated direct and ordinary-relay
tests cover both orders, preserve refusal and cleanup precedence, and verify
that each writer loop uses only the list from its own completed reader.
Before an ordinary Invoke relay, one or two inline reader batches can use
pure typed guards after reader release. A continuing guard preserves the
source of its own writer loop. Generated tests cover each guard position,
skipped acquisitions, cleanup precedence and exact request and reply forwarding.
A direct Invoke can use proven immutable values and tuple projections from
one or two completed reader batches in its request. Generated tests cover
one named reader, both mixed orders and two named readers. The target receives
the computed field after the checked writer batches finish, and a reader
refusal or a cleanup fault prevents dispatch.
In a named or mixed pair of checked reader batches, immutable data from the
first released reader can select the second acquisition. The second writer
loop still uses the second reader's own list. Generated tests verify the
selected acquisition, first-batch refusal and cleanup ordering, and original
request forwarding through direct Invoke and ordinary relay.
A directly awaited same-actor helper can likewise use its first named reader's
released immutable data to select the second acquisition or skip the optional
second batch. Generated tests cover inline and named propagation of the second
result, separate writer lists, cleanup order and forwarding the original request.
An ordinary Invoke relay can follow the same optional second reader batch.
The empty arm skips the second acquisition. The selected arm proves its own
reader release and writer list. Generated tests cover both arm positions and
forward the original request and exact reply on continuing paths.
A direct Invoke can follow this optional second batch as well. Generated
tests cover both arm positions and inline or named reader propagation. The
request proof can use the first reader's released data, and the second
reader's bindings remain lexical to the selected arm.
For a direct Invoke or ordinary relay, an optional first batch may be skipped
before a required second reader and its own writer loop. Generated tests cover
both arm positions, a skipped acquisition that would fail, and release and
refusal ordering. Bindings from the optional first reader stay in its arm.
A directly awaited helper can also check pure per-item guards in either
optional first arm when its fixed inline reader has released and supplied
the writer loop's own list. Every continuing path still completes the
independent second batch before Invoke uses the original request.
A pure typed return guard can follow the completed or skipped first batch
before either direct or relayed Invoke. Generated tests cover first-scope
cleanup and refusal precedence. Continuing paths still prove the second
reader's release and its own writer list.
Between two required batches, a pure typed guard can return using immutable
data from the first released reader after its writers finish. Generated
direct and ordinary-relay tests cover the skipped second acquisition,
first-stage failure precedence and the second writer's separate list on
continuation.
The same guard can run before an optional second batch. Generated direct
and ordinary-relay tests cover both arm positions and verify that a typed
return skips the second acquisition. A selected second reader still releases
and supplies its own writer list.
Once the required first batch finishes, its released immutable data can
define local values for the typed guard, the next acquisition and an
optional second-batch choice. Generated direct and ordinary-relay tests
check acquisition overrides and skipped scopes while retaining the second
writer's own reader provenance.
After an optional first batch, pure locals on the common path can supply the
typed guard and the required second reader's settings. Generated direct and
ordinary-relay tests cover both branch orders, a skipped first acquisition
and adjusted second settings while keeping first-arm bindings lexical.
A released reader can supply immutable writer settings and a typed refusal
before the checked writer loop. Generated direct and ordinary-relay tests
cover required and selected batches, reader cleanup precedence and the
current reader's own list as the source of the loop.
The same guard can run before binding the writer settings on continuation.
Generated direct and ordinary-relay tests cover adjusted settings in required
and selected batches while retaining the reader's own writer list.
A checked iteration can bind immutable values from the current item before
it acquires its writer. Generated direct and ordinary-relay tests cover
different acquisition inputs across items, the precedence of typed refusals
and cleanup faults, and an optional batch that skips its reader and writers.
An item in that checked batch can return a typed refusal from a pure guard
before acquiring its writer. Direct and ordinary-relay tests keep the reader
release and earlier writer outcomes ahead of the refusal, and require a
checked writer on the continuing path.
In that released-reader loop, an immutable condition or exhaustive match
can select a writer whose result is propagated inline after its scope
releases. Direct and ordinary-relay tests exercise both writer alternatives,
typed refusal before later items, cleanup fault precedence and optional
batch skip behavior.
Inline propagation can also finish the selected scope before a separate
writer opens for that item. Generated direct and ordinary-relay tests cover
first release and refusal precedence, second acquisition and refusal, and
the checked continuation through both writers.
The first writer can also be a single scoped operation whose inline result
propagates before the next writer opens. Required and optional batch tests
cover release and fault precedence for both writers and preserve the
original request and result through direct and ordinary-relayed Invoke.
An inline conditional or exhaustive match can also propagate its released
validator Result into an immutable binding on that proven reader list.
Generated direct and ordinary-relay tests show that the separate writer
uses the validated value, with refusal and cleanup checked before acquisition.
An inline conditional or exhaustive match can also supply the complete
Result of the selected reader for a required or optional second batch.
The reader releases before its own materialized list feeds the writer loop.
Generated direct and ordinary-relay tests cover acquisition, typed refusal,
release precedence and the skipped batch.
A single inline selected reader can also supply the checked batch before
direct Invoke. Generated tests retain the original reader list, release
and refusal precedence, and the exact request and reply.
A directly awaited same-actor helper can also complete one inline
conditional or match-selected reader batch. Generated tests cover
both reader branches, empty data, acquisition and release precedence,
and the original request through the writer loop and Invoke.
A directly awaited helper can also prepare items after a single fixed
inline reader releases. Generated tests cover pure typed guards,
immutable writer settings and their combined use on the reader’s own
list, with failure precedence and the original Invoke request and reply.
A directly awaited helper can bind pure settings before an optional
first reader and use them in that arm and the required second batch.
Generated execution covers either arm and both plain and inline Result
reader bindings. The optional reader releases before its own writers,
and skipping it still runs the second independently checked batch.
A directly awaited helper can share immutable settings before a named
first reader and continue through a separately checked second batch.
Each writer loop uses the list from its own released reader. Generated
execution verifies the original first Result, resource fault ordering
and the exact awaited Invoke request and reply.
A directly awaited helper can share immutable settings before an inline selected
first reader and continue through a separately checked second batch.
Each writer loop uses the list from its own released reader. Generated
execution verifies the selected Result, resource fault ordering
and the exact awaited Invoke request and reply.
A directly awaited helper can prepare immutable acquisition settings after
the common return guard between two checked batches. Generated tests verify
that a guard returns before the second acquisition, earlier faults retain
precedence, and continuation uses the second reader’s own released list
before the exact awaited Invoke request and reply.
After the required plain second reader releases and its typed guard
continues, a directly awaited helper can prepare immutable writer settings.
Each writer loop still uses the list from its own released reader. Generated
execution verifies typed refusal, reader cleanup precedence
and the exact awaited Invoke request and reply.
After a plain reader releases inside an optional batch, the continuing
arm can prepare immutable writer settings after its typed return guard.
Generated tests verify the skipped arm, reader cleanup precedence,
the branch’s own released list and the exact awaited Invoke.
After a fixed first reader releases and its typed guard continues, a
directly awaited helper can prepare immutable first-writer settings.
Generated tests verify first-reader cleanup, refusal before writer
acquisition, independent second-reader ownership and the exact awaited Invoke.
A Handle can prepare immutable first-reader acquisition settings before
checked batches and direct or relayed Invoke. Generated tests preserve
release precedence, optional acquisition and the independently proved
reader list used by each writer loop.
An optional Handle batch can write the immutable list returned by its
plain reader after release. Generated tests exercise each optional
stage, skip and fault precedence before direct or relayed Invoke.
A pure conditional or exhaustive match can select that plain reader
inside either optional batch. The selected reader releases before its
own writer loop. Generated tests cover both selection outcomes, skipping
optional work and failure before direct or relayed Invoke.
After optional first work, a Handle can also use the required reader's
plain immutable result for its own writer loop. Generated tests exercise
both optional arm positions, the required batch on the skip path, and
cleanup and refusal before direct or relayed Invoke.
That required plain reader can be selected by a pure conditional or
exhaustive match. Generated tests cover both selections, the required
reader after an optional skip, and release before its own writer loop.
A Handle can use a required plain reader before an optional second batch.
Generated tests verify the first reader releases before optional work,
each writer uses its own list, and the skip path still completes the
required batch before direct or relayed Invoke.
A Handle can bind pure acquisition settings inside a selected optional
reader arm before direct or relayed Invoke. Generated tests verify
the skipped arm, acquisition and release precedence, the arm’s own
released list and the exact awaited Invoke.
Direct and relayed Invoke can follow a checked batch guard and immutable
settings that prepare the subsequent reader. Generated tests verify that
early refusal prevents acquisition and Invoke, earlier cleanup retains
precedence and each writer loop uses its own released reader list.
A directly awaited helper can prepare immutable writer settings from its
fixed first reader before acquiring a second reader. The plain and
inline Result forms use the first reader’s released list, and a separate
ownership check ties the next writer loop to the second reader’s list.
Generated execution verifies second-item refusal and resource fault precedence.
A directly awaited helper can also prepare writer items from the second
of two required plain readers. Each checked writer loop consumes the
immutable list from its own released reader. Generated execution checks
that first-stage faults stop the second reader, metadata can configure
the second acquisition, and the final Invoke forwards the exact reply.
A directly awaited helper can also prepare a second plain reader’s
writer items after propagating a fixed first reader’s Result inline.
Generated execution verifies first-reader refusal and cleanup, each
loop’s released list, and preservation of the final request and reply.
After the directly awaited helper selects or skips its optional first
batch, the required plain reader can release its list for guarded
per-item preparation and checked writer acquisition. Generated tests
verify the continuing paths, typed refusals, resource fault precedence,
and exact request and reply at the actor boundary.
An inline conditional or exhaustive match can select the first reader
before a directly awaited helper prepares writer items from a required
second plain reader. Each loop uses its own released reader’s list.
Generated execution verifies either conditional choice and the second
acquisition’s use of immutable data from the first reader.
After a first batch propagates its original named Result, a helper can
also prepare writer items from a separately released required plain
reader. Generated execution verifies first-batch failures stop the
second acquisition, the second reader releases before item refusal,
and the final Invoke keeps its request and reply.
A directly awaited helper can also prepare writer items from a single
reader that returns immutable data directly. The reader releases before
its own list feeds the writer loop. Generated tests cover item guards,
writer settings, failure order and the original Invoke request and reply.
A plain reader in an optional helper arm also supports per-item guards
and immutable writer settings on its own released list. Generated tests
cover both batch positions, the required work when the arm is skipped,
and the cleanup and refusal order before the original Invoke.
A helper can bind pure acquisition settings inside that arm before
opening the plain reader. Generated execution checks both arm and batch
positions, skipped acquisition, cleanup precedence, and the original Invoke.
A directly awaited helper can also bind pure acquisition settings before
one fixed, named or selected reader batch. Generated tests verify that
settings are evaluated before acquisition, the reader releases before
its writers and the prepared helper forwards the original Invoke.
A single reader that returns its immutable list directly can use those
same leading acquisition settings. Generated execution checks reader
release before the list feeds the guards and writers, and verifies the
original Invoke request and reply.
An optional helper batch can bind its own immutable acquisition settings
inside either arm before its checked reader and writer loop. Generated
tests verify lexical scope, mandatory work when skipping the optional
batch, and the release and refusal order before the original Invoke.
After a first batch completes through its original named Result, the
helper can also prepare items from a separately released fixed second
reader. Generated tests cover the required second batch, both optional
arm positions, and first-stage failure before second-stage acquisition.
A directly awaited same-actor helper can also use inline propagation
from an independently selected second reader after the first batch finishes.
Required and optional cases cover both reader choices, release before the
second writer batch and failure ordering. The original request and reply
still cross the Invoke boundary.
The helper can also start with an inline selected reader before a
required or optional second batch. Generated tests verify that the first
reader and its writers finish before the second reader acquires, and that
the second writer uses its own list while Invoke retains the original request.
Direct Invoke can also follow two inline selected reader batches.
Each conditional or match selects a scoped reader that releases before
its own materialized list feeds the writer loop. Generated tests cover
failure ordering across both batches and the original request and reply.
The selected first reader can also precede a fixed inline second reader.
Generated tests check the released first reader metadata used by the fixed
acquisition, separate writer lists and failure ordering before direct Invoke.
A directly awaited helper can guard each item after its fixed inline
second reader releases, following a checked inline first selection.
Generated tests verify that typed refusals prevent later acquisition
and both batches preserve failure precedence and the original Invoke.
That guarded second reader and its writers can also run in either arm
of an optional batch. Generated tests check the empty arm, mandatory first
work, typed refusal and release precedence before the original Invoke.
After optional first work, a directly awaited helper can guard each
item from a required fixed reader’s inline Result after that reader releases.
Generated tests cover both optional arm positions, mandatory second work
after a skip, typed refusals and failure precedence before Invoke.
A directly awaited same-actor helper can also skip its first batch before
propagating the required second reader's named result. The second writer
uses its own reader's list. Generated tests cover both arm positions, the
mandatory acquisition after a skip, and forwarding the original request and reply.
An iteration can bind successive immutable results from separately checked
scopes before its final owned work. A completed reader can supply a validator,
whose released result feeds a writer. A typed validation refusal returns after
its release and skips the writer and remaining items.
A checked Unit validation scope can also finish between the item's completed
reader and writer. On success the writer still uses the original reader value.
A typed refusal releases the validator and skips the writer and subsequent items.
An immutable condition or exhaustive match can select whether to run that
validator. A skipped validator never acquires a resource and the separate
writer still uses the completed reader value. The same guarantees apply before
direct and relayed Invoke.
After a completed per-item reader binding, a batch can derive a checked immutable
input for the rest of that item. Generated direct and ordinary relay handlers
pass this input to separate validator and writer scopes, and keep the original
request at the Invoke boundary. A validation refusal or cleanup fault prevents
the writer, remaining items and Invoke.
Each item can select a value-producing reader using an immutable condition or
exhaustive match, then pass the selected reader's released value to its separate
writer. Generated direct and relayed handlers check mixed batches, a faulting
unselected reader and typed refusal after cleanup. A selected reader's release
fault takes precedence and prevents writer acquisition and the actor wait.
An item can also bind and inspect the selected reader's immutable Result after
release, then propagate its typed error in a subsequent binding. Success feeds
the separately owned writer. A refusal skips that writer, later items and both
direct and relayed Invoke. This post-release binding proof applies to a
directly checked conditional or exhaustive match that selects the reader.
An immutable condition or exhaustive match can select whether each item needs a
scope. Only the selected scope acquires and releases a resource. Guards and
payload bindings use the same checked lexical rules as other scope selections.
Generated tests exercise skipped items with faulting inputs and release before
the next selected item or actor wait.
After an item's read scope releases, a checked condition can return immutable
handler data instead of opening the second scope. Generated tests carry the
item's business error through a direct Handle or a Handle with an ordinary
Invoke relay, before any later item or Invoke runs.
A standalone guard after the reader can also return the item's business error
before a shared validator and writer. Continuing items run both checked scopes.
Generated direct and relayed handlers verify that reader cleanup takes
precedence over the guard and that a rejected item skips the shared scopes.
A direct Handle can use standalone return guards after a completed reader value
binding. Generated handlers check typed refusal and immutable completion before
shared validation and writing, with a reader's release fault taking precedence.
A Handle can also materialize a list in one completed reader scope, then use the
immutable binding as the source of a checked per-item loop before its ordinary
Invoke relay. Generated execution checks release before later acquisitions and
keeps the original request at the relay boundary.
An ordinary Invoke relay can follow successive checked batches. Each batch
gets its own immutable list from a completed reader, and its per-item writers
finish before the next reader starts. The relay forwards the original request
after the final batch succeeds.
A checked per-item loop can also take its list from a nested immutable field of
the immediately completed reader's record. Generated direct and relayed handlers
check that the reader releases before any writer acquires and that the original
request reaches Invoke after successful processing.
An ordinary Invoke relay can also follow a checked per-item loop over a list
unpacked from the immediately completed reader's tuple. Generated execution
passes the list and sibling immutable metadata to separate writers after
release, and keeps the original request at the relay boundary.
These checked projections can also unpack an immutable tuple nested inside a
released reader's page record. Generated direct and relayed handlers use the
nested list and its write limit with the outer tuple's reader metadata.
A Handle can pass a completed read's immutable value into a separate braced
Unit write scope before its ordinary Invoke relay. The writer can propagate a
typed error after release. A release fault takes precedence, and either outcome
prevents the relay from running.
The completed read can also feed a checked condition or exhaustive Unit match
that selects whether to open the writer before the relay. A no-change arm skips
the writer entirely. The reader releases before either arm can proceed.
The Handle can also bind immutable results from multiple completed scopes in
order before its final checked work and ordinary Invoke relay. A generated
read, validation and write sequence checks release between acquisitions and
returns a typed validation error before opening the writer.
A separate braced Unit validation scope can follow an immutable scoped binding
and finish before later work in an ordinary Invoke relay. Its typed refusal
returns after cleanup and skips the writer and Invoke.
A conditional or exhaustive match can select a completed owned reader for an
immutable binding in an ordinary Invoke relay. Each selected arm finishes its
scope before a later writer can consume the result, and the relay still
forwards the original request.
An ordinary Invoke relay prefix can destructure the immutable tuple returned
by a completed reader, including a reader chosen by an immutable condition.
The writer receives the nested tuple elements after reader release. A typed
writer refusal or a release fault prevents the relay.
After an owned value binding completes, the final checked conditional in an
ordinary Invoke relay prefix can return immutable handler data. The return arm
skips the writer and Invoke. The continuing arm completes its owned work before
forwarding the original request.
Separate early return guards can also follow the completed reader before a
common checked writer in an ordinary Invoke relay. Each guard returns immutable
handler data or continues through an empty Unit arm. The writer and relay run
only when the guards continue.
After a checked reader releases, an ordinary Invoke relay prefix can derive
immutable locals from its result. A conditional or exhaustive match can shape a
separate writer input record, and the relay still forwards the original request.
A Handle can apply postfix Result propagation to a completed checked reader
scope before direct or ordinary relay Invoke. Release finishes before a typed
refusal is returned. A successful value can feed a separate writer after the
reader releases.
A Unit statement can select a completed scope with an immutable condition or
an exhaustive match. An empty Unit arm skips acquisition, and the selection
must include checked owned work. Generated tests cover both selectors, unselected
faulting work and release precedence before the next statement and Invoke.
A conditional Unit branch can complete several braced Unit scopes in order.
Each scope proves its own acquisition, awaited operations and receiver. A release
fault in the first scope prevents the next acquisition and the later Invoke.
The branch can bind the immutable result of a completed scope and use it to
acquire and operate a later scope. The binding is lexical to that branch.
Generated tests exercise two returned values, release before the dependent
acquisition, and failure before Invoke.
A conditional local initializer can also run dependent scopes and return the
final scope's immutable result. Each arm ends with a checked owned scope.
The caller can send the selected result to Invoke after the scopes release.
An outer scope can bind the immutable result of a completed inner scope before
its own later operation. Each scope proves its own receiver and operations.
Generated execution verifies that the inner release finishes before the later
outer operation and that both scopes finish before Invoke.
The scope result can conditionally choose between two direct operations on the
owned receiver. The condition uses proven immutable data, and each branch is a
single operation. A generated host test verifies both choices, skips the
unselected operation, and checks that operation and cleanup faults stop Invoke.
The scope can also select a direct operation with an exhaustive match. The
scrutinee, arm bindings, guards and operation arguments use proven immutable
data. Generated tests cover literal, guarded and fallback arms, preserving the
same receiver, immediate-await rule and cleanup-fault precedence.
Conditional and exhaustive match selections can also nest in a completed scope.
Generated tests cover all leaves of a conditional containing a match and its
nested conditional. The compiler retains the pure selector, lexical arm binding,
same receiver and immediate-await checks at each level.
A local inside that scope can bind the immutable result of a checked selection
and pass it to a later owned operation. Generated tests exercise three selections
followed by a dependent read, along with selected-read, later-read and cleanup
faults before dispatch.
A Unit statement can also select an operation on that handle before a later
read. Generated tests cover the conditional and match choices, skip unselected
operations, and check that operation and cleanup faults prevent Invoke.
A checked Unit statement may skip its operation through an omitted else branch
or an explicit Unit match arm when another owned operation is guaranteed in the
same scope. Generated tests exercise the skipped and active branches, a
required later read, and cleanup-fault precedence before Invoke.
A conditional branch can perform direct Unit operations on that same handle
before returning its selected value. For Unit selections, an operation in each
branch satisfies the requirement for an owned operation on every completing path.
Generated tests cover ordering, missing-operation branches and failure before
Invoke.
An immutable branch-local binding can hold the result of a direct operation on
the same owned receiver. Generated tests use the value to select and feed later
reads in that branch, exercise sibling lexical scopes, and verify that read and
cleanup faults prevent Invoke. Other branch-local initializers retain their
existing restrictions.
A cleanup failure prevents the Invoke. Resource capture, a live scope across an
actor wait, and arbitrary effectful locals remain rejected. Checked actor
metadata identifies this body signature.
Recording tests cover isolated host contexts, exact results and faults. A
Handle can also directly await a value-returning ordinary async Invoke chain
with its input forwarded once alongside primitive literals. One checked Unit
statement can complete its owned work before that relay. Generated tests cover
release ordering, skipped acquisition and dispatcher isolation across qualified
calls. A resource-free Handle can also directly await
a same-actor async helper that directly invokes a target. The Handle forwards
its input unchanged; the helper can forward it or adapt it using proven pure data
into a distinct target message type. The helper can also take primitive literal
configuration around that unchanged input and use it in the checked message;
the input appears exactly once in any argument position.
Generated-host tests also verify Unit and
business Result.Error values on this helper path, with independent host contexts.
A directly awaited actor helper can bind one immutable result from a completed
owned scope before its final Invoke. Generated tests exercise the awaited factory,
read and release, exact scoped dispatcher forwarding, and failure before Invoke.
The Handle forwards the unchanged input and any primitive literal arguments.
A checked guard in that helper can return a typed outcome after the reader
releases. Its continuing branch still awaits Invoke under the existing
immutable message and input forwarding rules.
The helper can apply postfix `?` to the completed reader scope. Generated tests
verify that a typed refusal returns after release and skips Invoke, release
failure takes precedence, and a successful value can supply a pure guard or a
distinct target message.
A directly awaited helper can use the released immutable value to acquire
and operate a separate braced Unit writer before Invoke. The existing pure
guard or a typed read refusal skips that acquisition. Generated tests cover
both releases, fault precedence and original request identity at Invoke.
The separate writer can return an immutable receipt that the helper binds after
release. Generated tests cover typed propagation inside and after that scope,
use of the receipt in a distinct target message, and resource failures before
the actor wait.
The helper can use a checked conditional or exhaustive match after the read
to select one separate Unit writer or skip its acquisition. Generated tests
verify that both paths can reach Invoke with the original request, and a
selected writer finishes release before that wait.
The helper can iterate a released reader's immutable list or record field and
complete a separate writer scope per item. Generated tests verify empty batches,
checked early returns, writer refusal and cleanup ordering before Invoke.
The helper can destructure a completed reader's immutable tuple and a tuple
stored in a record field before that batch. Generated tests verify that the
projected list and writer metadata stay linked to the released reader and
that an ordinary alias or unrelated input fails the ownership check.
After finishing a first batch, the helper can acquire another reader and use
its released list or record field for a second batch. Generated tests check
independent empty batches, early returns and failure ordering before Invoke.
The second batch can also destructure its own released reader's tuple and a
nested record field for the immutable list and writer input. Generated tests
cover projections in both batches and reject reusing the first batch's list
or projections as the second batch source.
The helper can use the second reader's released values in a pure return guard
before its writer loop. Generated tests verify that a typed outcome skips the
second batch and Invoke, and that release faults take precedence.
The helper can also return a typed outcome after the first writer batch
finishes and before the second reader opens. Generated tests check that the
first batch's failures take precedence and that a continuing path retains
the independently checked second batch.
After the first batch, the helper can use an immutable condition to select
the second reader and its writer loop or skip both. Either continuing path
can await Invoke with the original request.
The selected arm can destructure the released reader's tuple and a nested
record field into the immutable list and writer inputs. Generated tests
cover selected and skipped acquisition in both arm positions and verify
that the projected data stays within the selected arm.
A pure guard in that arm can use the released reader's immutable data to
return before opening the second writers. Generated tests exercise both
arm positions, including continuing Invoke, skipped acquisition and faults
that take precedence over the guarded return.
The first reader and its writer loop can also be conditional when the second
batch has its own checked reader and writer loop on continuation. Generated
tests cover both arm positions, unused first acquisitions, the second
reader's typed return guard, and scope faults before Invoke.
A pure guard can return after the optional first batch completes or is skipped,
before acquiring the required second reader. Generated tests check that
first-batch cleanup failures take precedence and that continuing paths still
complete the checked second batch before Invoke.
The common path may compute immutable locals for that guard and the required
reader's inputs. Generated tests use a derived acquisition input in both
arm positions and retain the second reader as the source of the writer loop.
After a required first batch releases, the helper can also derive immutable
inputs from that reader for a common guard or its separately checked second
batch. Generated tests cover both required and selected second work, including
skipping acquisition and retaining the original request on continuation.
After the second reader releases, its immutable outputs can also supply
derived inputs to the return guard and writers. Generated tests cover required
and selected second work, including a required batch after an optional first
batch. The second reader still supplies the writer loop's list.
The helper can derive immutable settings after the required first reader
releases and before its guard and per-item writers. Generated tests cover
first-reader cleanup precedence and subsequent required or selected work
with its own checked reader and writer loop.
A per-item loop can propagate a checked Unit writer outcome after the writer
releases. Generated direct and same-actor helper tests verify that refusal
skips later items and Invoke, and that release faults take precedence.
A Handle can complete one braced Unit scope before its final directly awaited
same-actor helper call. Generated tests verify release before the helper's
separate scope and failure before the target Invoke.
The Handle can also select that work with an immutable condition or exhaustive
match. An empty Unit arm skips acquisition before the same checked helper call.
The selected arm completes its scopes before the helper starts.
The helper can choose that scope with an immutable condition or exhaustive
match. Each arm checks its own acquisition and operation. A match arm can use
its lexical payload in those checks, and the selected scope releases before Invoke.
Other actor-body shapes remain unimplemented.
Direct or transitive actor operations
are rejected while a locally owned `using` scope is live; without transaction
classification this conservatively includes ordinary owned resources. Ordinary
resource awaits and actor operations after cleanup remain supported. This is not
a complete transaction or provider policy. A directly awaited targetless Dispatch host
entry accepts a conservative checked message subset and yields an opaque
publication receipt; recording tests exercise fake acceptance and host isolation.
Actual publication, subscriptions and delivery remain unimplemented. For affected CLI
compilations, `DSHARP_RUNTIME_ASSEMBLY` supplies the runtime DLL copied into the
generated project. This compiler seam does not implement dispatch or durability.

Actor queue bindings can be checked as source metadata against the resolved
Handle input. The compiler accepts a nonnullable declared record/union or Unit
root and checks a conservative nested data subset after generic substitution;
it rejects mismatched contracts, unsupported shapes and duplicate queue names.
The checked binding does not register a target, encode a message or deliver work.
The queue codec and general HTTP trigger surface remain unimplemented.
For missing Handle, mismatched queue input and unknown targeted Dispatch, a
feature test compares compiler API diagnostics with CLI `check` and rejected
`compile` output, including a multi-file mismatch and expected Handle location.
Rejected compilation creates no output directory in those cases. This bounded
parity evidence does not establish stable diagnostic codes, policy diagnostics
or complete [#96](https://github.com/gajo357/dsharplang/issues/96).
After successful D# compilation, a backend build that cannot start or exits
nonzero now reports the locationless `DS0002` on stderr. The
`compile --show-backend-output` option explicitly includes bounded, labeled excerpts;
`check` and source diagnostics remain separate. Successful backend output is
preserved. Generated files may remain after a backend failure; this is not an
atomic-output guarantee.
For a cross-module queue/Handle mismatch on a CRLF line with supplementary
Unicode, a separate test checks the original file, UTF-16 token span and expected
Handle location in both source orders against API and CLI output; rejected CLI
compilation produces no output directory. This does not implement draft syntax.
Separate dispatcher coverage compares API and CLI rejection for an unknown
Invoke target, mismatched input, targetless Invoke and an unawaited targeted
Dispatch; a valid Invoke also passes CLI check and compile.
Actor construction, injection and direct cross-actor or self-Handle attempts
also have API/CLI diagnostic and rejected-output parity coverage.

Actor event declarations now expose checked candidate message metadata using
the same structural data and Handle-input rules. They do not create a
subscription or activate delivery; explicit application registration and event
publication remain future work. An executed compiler integration test targets
the same Queue/Event-bound actor through both Invoke and targeted Dispatch,
preserving its business Error and separate fake acceptance receipt through the
shared typed route. It does not demonstrate actual admission or delivery.

Actor Cron declarations expose checked message and raw expression metadata
using those same structural rules. The compiler retains the expression without
parsing it. The internal runtime parser checks the
[five-field numeric grammar](implementation/issue-70-scheduling-boundary.md)
and matches supplied whole UTC minutes against Gregorian fields. The runtime
feature tests cover numeric bounds, steps and lists, the literal day wildcard
rule, invalid syntax and leap dates. An internal calendar binds supplied
schedule rules to an immutable, fingerprinted snapshot. Tests cover intrinsic
UTC, exact zone names and aliases, snapshot and coverage refusal, and Gregorian
wall-minute matching through gaps, folds and second-precision offsets. The
Berlin test uses a finite projection of 2026c data. A pure recovery scan now
selects missed occurrences over a fixed UTC interval with explicit Skip,
RunOnce or bounded CatchUp policy. The runtime tests cover exact progress and
discard counts, age and count limits, pinned gap and fold behavior, coverage
refusal and cancellation of a bounded continuation. The internal SQLite
[initial schedule store](implementation/issue-847-plan.md) persists the checked
calendar identity, recovery policy and exact UTC activation. Real SQLite tests
cover restart readback, initial progress and zero discards, conflicting first
writes, rollback of the first schema upgrade, and publication retry preservation
across that upgrade. The [SQLite occurrence transaction](implementation/issue-849-plan.md)
compares a completed recovery scan with the stored revision and progress,
then commits eligible targeted invocations, unique scheduled instants, the
new boundary and discard totals together. Real SQLite tests verify competing
scans, cancellation, second-insert rollback, restart on both sides of commit
and retry through the ordinary queue. The [SQLite revision handoff](implementation/issue-851-plan.md)
finalizes the old revision's recovery through the activation instant, preserves
queued work and retired revision accounting, and installs the checked replacement
at that instant in one transaction. Real SQLite cases cover a due activation
boundary, pinned rule changes, retired identity refusal, racing replacements,
transaction failure, cancellation and process death on either side of commit.
The [SQLite deactivation transaction](implementation/issue-853-plan.md)
retires the expected active revision at a supplied UTC boundary and preserves
already queued occurrences and committed discard totals. Real SQLite cases
cover unmaterialized work abandonment, stale writers, fresh revision identity
on name reuse, a race with activation, rollback and process death. A reused name
starts at or after the stored final boundary.
The internal [checked host startup binding](implementation/issue-857-plan.md)
accepts explicit schedule declarations from the trusted embedding, resolves
their checked Cron metadata to executable default-only targeted routes in the
same application and store, and freezes validated calendars, identities and
encoded payloads before readiness. Runtime tests cover refused bindings,
inert metadata, host isolation and startup with no occurrence or handler call.
The [SQLite initial schedule binding](implementation/issue-859-plan.md) stores
that calendar together with the target and implementation IDs, exact encoded
input and codec metadata, and the owner store's fixed retry settings. Identical
ready hosts retain progress. Changed inputs and implicit adoption of older
calendar-only rows are refused. Calendar-only commits cannot create occurrences
for a checked binding, while explicit removal still preserves existing queued
work. The [bound SQLite occurrence transaction](implementation/issue-861-plan.md)
starts from a ready host's persisted definition and queue binding. A completed
scan commits ordinary targeted Dispatch rows with the stored payload, codec,
implementation and retry settings together with occurrence keys, progress and
discards. Real SQLite tests cover missed policies on reopen, competing scans,
changed bindings, removal, queue retries, cancellation, a failed batch and
process death on both sides of commit. The
[bound SQLite revision handoff](implementation/issue-863-plan.md) finalizes
the old selection with its stored route, payload, codec and retry settings
through the activation instant. It records the retired revision and installs
the replacement ready host's definition and binding, starting at the same
instant with zero discards. Real SQLite tests cover old and new queue work
after reopening, normal retries, stale and competing handoffs, invalid
replacement scope, failed insertion, cancellation and process death at commit.
The [checked SQLite removal operation](implementation/issue-865-plan.md)
requires the owning ready host's exact stored definition and queue binding.
It retires the active revision and removes its binding in the same commit
without materializing the abandoned interval. Real SQLite tests cover refusals
for incompatible hosts and persisted state, stale producers, name reuse,
ordinary queue retry, replacement races, rollback and process death.
The [generated Cron integration test](implementation/issue-867-plan.md)
projects checked descriptor metadata onto an existing generated startup recipe
in the internal test embedding. It verifies explicit binding, a RunOnce
occurrence across SQLite reopen, and the same invocation completing through
the generated handler after ordinary lease recovery and retry.
The [pure live occurrence selector](implementation/issue-871-plan.md) uses
the same bounded calendar traversal as recovery. For a supplied live interval,
it returns the earliest matches and advances a full batch through its last
match, or an exhausted scan through its cutoff. Runtime feature cases cover
live selection after each missed policy, fixed-cutoff batching, clock rollback,
gap and fold handling and cancellation. The [checked SQLite live transaction](implementation/issue-873-plan.md)
lets a trusted caller commit a completed prefix through the owning ready host's
intake. It atomically preserves the frozen queue inputs, inserts occurrences,
and advances progress without changing the missed discard total. Real SQLite
tests cover bounded continuation and ordinary queue retry after reopen,
competing and stale scans, rollback and process death on both sides of commit.
The [internal SQLite schedule driver](implementation/issue-877-plan.md) lets
one trusted embedding explicitly begin and end observation for a checked
revision in its owning ready host. It uses the intake's UTC clock for fixed
recovery and live cutoffs and returns control between bounded steps. SQLite
feature cases cover each missed policy, delayed wakes, explicit loss and
reopen, clock rollback, stale scans, cancellation, failed inserts and
recovery from an unacknowledged commit without changing queued identities.
The [observed replacement handoff](implementation/issue-879-plan.md) drains
the old binding through one fixed clock boundary in bounded live steps and
requires that exact committed boundary for checked activation. SQLite cases
verify old and new invocation ownership across the boundary, stale and failed
activation, recovery from a lost acknowledgement and the missed-policy path
after explicit observation loss. [Observed deactivation](implementation/issue-881-plan.md)
uses the intake clock and the checked removal transaction to retire the active
binding and end observation. SQLite cases cover backward readings, cancellation,
rollback, lost acknowledgement, stale scans and retained queue work after
reopening. The [internal wake integration](implementation/issue-885-plan.md)
lets the owning embedding register a wake source for one observation, await
a coalesced signal, and admit one bounded driver step at a time. SQLite
cases cover initial recovery with a silent source, a wake during a step,
revocation while a commit settles, stale callbacks, and explicit rearming
after a stale scan or loss of a commit acknowledgement.
[Deactivation through the wake adapter](implementation/issue-887-plan.md)
suspends admission before an active turn settles and reuses the checked
removal transaction. SQLite cases cover a queued wake during removal,
revocation before removal is admitted, explicit rearming after a deferred
or rolled-back removal, and reconciliation after a lost acknowledgement.
[Revision handoff through the wake adapter](implementation/issue-889-plan.md)
serializes the owner's request and checked activation with driver turns.
SQLite cases cover draining the old binding through one sampled boundary,
deferring activation until the drain finishes, preserving queued invocation
identities across activation, and invalidating retained callbacks after the
registration is released. A failed activation requires explicit rearm.
Reconciliation detects a replacement whose commit acknowledgement was lost.
The embedding still supplies continuity, wake timing and retry decisions.
Host shutdown wiring, compiler-emitted registration and
production IANA loading remain future work.

The bounded HTTP candidates check a named direct binder and explicit response
mapper signatures against a plain, Unit or Result-valued actor Handle. They retain
inert compiler metadata only; Dispatch receipts, general callable preprocessing,
transport response validation and registration remain future work. The selected
response type is application data, not an HTTP API.

The Result helper bodies are authored as D# in
[`Result.ds`](../../src/DSharp.Compiler/Prelude/Result.ds), packaged with the
compiler and parsed and bound as the active implementation by #142.

The compiler also embeds an inert
[`Duration.ds`](../../src/DSharp.Compiler/Prelude/Duration.ds) setup marker.
Packaging tests extract and execute that marker independently of the checkout;
the trusted compiler staging path copies the exact candidate resource. This
does not bind a public `Duration` type or implement its operations or codec;
those remain future work under #79 and its actual prerequisites.

The compiler targets the pinned .NET 11 SDK and C# 15. C# 15 provides
[union types](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/tutorials/unions).
The backend uses a private native union with a distinct typed wrapper for each
D# case. This retains case identity for equal payload types, keeps `None`,
`Some(null)` and nested options distinct, and continues using D# structural
equality. Factories construct valid cases; an invalid native default is rejected.
The generated CLR layout remains an implementation detail. No performance or
external interoperability guarantee follows from this lowering. See the
[D# example](../../examples/native_union_cases.ds) and
[implementation plan](implementation/issue-152-plan.md).

| Feature | Parse/type-check | Generated execution |
| --- | --- | --- |
| Checked actor declarations | One typed Handle, helpers, resource dependencies, source metadata and direct-call/escape rejection across supported source layouts | Internal body harness covers value, `Unit`, business error, await and host-owned resource use; no production dispatcher |
| Checked queue bindings | Explicit actor-local Queue metadata, matching Handle input, source locations, conservative recursive data checks and mismatch/duplicate diagnostics | Compiler and CLI checks only; no registration, serialization or queue delivery |
| Checked event candidates | Explicit actor-local Event metadata, matching Handle input, source locations and shared conservative data checks | Compiler and CLI checks only; no subscription registration or publication |
| Checked Cron candidates | Explicit actor-local name, opaque expression, matching Handle input and source locations | Compiler and CLI check the declaration. The internal runtime separately validates numeric cron and matches UTC minutes. |
| Checked HTTP candidates | Named direct binder and typed response mappers for plain, Unit and Result-valued Handle; source locations and nominal identities | Compiler and CLI checks only; no HTTP host, registration or mapper execution |
| One module, parameterless int literal functions | Implemented and tested | Demo.answer returns 42 |
| Multiple source files and modules | Dotted module names, file-scoped imports, qualified lookup and duplicate/ambiguity diagnostics | Split modules and cross-module D# calls execute from multiple files |
| Immutable function-local int `let` bindings | Inferred/explicit int, earlier-local initializers and literal/local final expressions tested | Chained bindings return 42; independent functions retain distinct values |
| Typed int parameters and same-module calls | Explicit int parameter/return types, positional argument lists, forward and nested call binding | Generated functions accept int arguments and execute calls |
| UTF-16 string and char literals | Literals, basic escapes, parameters/locals/returns and ordinal equality | Unicode and exact UTF-16 code-unit round trips tested |
| Scalar string interpolation | `$"...{expression}..."`, ordinary escapes and `{{` / `}}`; non-nullable string, char, bool, Unit, integer, decimal and binary floating values | Expressions evaluate once from left to right; scalar formatting is invariant, including across async and early-exit paths |
| Unit and explicit return | Unit values, empty blocks, Unit statements and reachable-result checks | Nested early returns leave the nearest function without evaluating remaining expressions |
| Immutable records | Named construction, public fields, nested records, copy updates, structural equality and source diagnostics | Copies preserve the original; field expressions evaluate in source order |
| Discriminated unions and wrappers | Named cases with zero or more positional immutable payloads; qualified or unambiguous construction | Nominal values and nested record/union payloads compare structurally |
| Exhaustive match and guards | Nested union, bool, Unit and primitive patterns, lexical bindings, wildcard and bool guards; checked coverage | Scrutinee evaluates once; first matching arm and its guard execute in source order |
| Nullable values and direct matching | `T?` and `null` in supported signatures, locals, record fields and union payloads; present-value match narrows to `T` | Present and null values remain distinct for scalar, Unit and reference types |
| Nullable fallback and conditional access | Lazy, right-associative `??` and null-preserving `?.` for record fields and supported immutable-value calls; nullable results flatten | Receiver evaluates once; fallback and conditional call arguments evaluate only as needed |
| Generic data and functions | Type parameters, explicit calls, structural inference and idempotent nullable substitution | Generic nullable calls, returns, record and union fields, lists and maps preserve null and present values for value and reference types |
| Explicit Option values | Standard `Option<T>` with `None` and `Some(T)`; nullable and nested payloads remain distinct | Matching and structural equality preserve cases and payloads; no implicit conversion to or from nullable values |
| Result values | Standard `Result<T,E>`, typed `Success`/`Error`, Unit shorthand and exhaustive matching | Present and null successes remain distinct from errors; discarded Result statements are rejected |
| Synchronous Result composition | `andThen`, `map`, `mapError`, `tap` and `tapError` as ordinary generic functions | Applicable callbacks execute once; typed errors and nullable/Option payloads remain distinct |
| Asynchronous Result map | `map` with a synchronous callback and `Task<Result<A, E>>` input in direct calls, pipes and supported typed callable contexts | Awaits the source once; invokes the callback only on success; faults and cancellation propagate |
| Asynchronous Result andThen | `andThen` supports Result or Task<Result> inputs with synchronous Result-returning or async Task<Result>-returning callbacks | Awaits each task once, invokes the callback only on success, and preserves typed errors, evaluation order, faults and cancellation |
| Asynchronous Result error mapping and taps | `mapError`, `tap` and `tapError` accept Task<Result> input with synchronous callbacks | Await input once; invoke the applicable callback at most once and preserve values, errors, faults, cancellation and evaluation order |
| Result propagation | Postfix `?` requires a standard Result operand and an enclosing Result with the same error type | Success yields its payload; Error exits the nearest function without evaluating later expressions |
| Function types and immutable closures | Function-valued parameters, locals and returns; typed or contextually inferred lambda parameters; immutable data captures | Returned closures retain independent captured values; lambda `return` and Result `?` remain within the lambda |
| Value pipes and return inference | `value |> function`, plus inferred returns for ordinary acyclic functions and provably static partial calls | Pipes evaluate their left value once before the target and use normal call semantics |
| Ordinary partial application | Positional prefixes, grouped and empty-prefix calls, function values, generic inference and pipes | Bound values are captured once; the body executes only for completed calls |
| Extension partial application and values | Unique visible immutable-data extensions accept positional prefixes, including uniquely resolved uncontextualized empty prefixes and bare values | Receiver and supplied values are captured once; the body runs only on invocation |
| Immutable Map.set partial application | `map.set(key)` produces a function taking the remaining value | The receiver and key are captured once in order; each invocation creates an independent updated map |
| Immutable List.fold partial application | `items.fold(initial)` produces a function taking the fold callback | Receiver and initial are captured once in order; each completed call folds the captured list left to right |
| Empty-prefix immutable collection methods | `List.append/get/filter`, `Map.get/contains/set` and `Set.add/contains` accept `()` as a partial call | Receiver is captured once; the intrinsic operation runs when its arguments are supplied |
| Generic List empty-prefix methods | `map<U>()` and `fold<A>()` accept explicit or contextually inferred types | Receiver is captured once; callbacks and iteration run only on completed calls |
| Immutable collection method values | An expected callable type selects supported bare List, Map and Set methods, including `length`, `count`, `map` and `fold` | Receiver is captured once; the operation and any callbacks run only when invoked |
| Tuples and destructuring | Tuple expressions and types with at least two elements; immutable nested `let` destructuring, including multiline parenthesized local binding headers | Checked arity, single evaluation, nested tuple values and the distinction between one tuple argument and multiple arguments |
| Immutable lists | Typed and inferred literals; `length`, `append`, `get`, `map`, `filter` and `fold` | Ordered transformations, structural equality, immutable updates and `Option` lookup preserve nullable and nested values |
| Immutable maps and sets | `Map.empty`, `set`, `get`, `contains`, `count`; `Set.empty`, `from`, `add`, `contains`, `count` | Structural keys, immutable updates, nullable/Option distinctions and insertion-order-independent equality |
| Sequential list iteration | `for item in list { ... }` requires a non-nullable `List<T>` and a Unit body; the loop yields Unit and async contexts can await inside it | Source evaluates once, iteration captures are independent, each iteration completes before the next, and return/Result propagation leave the enclosing function or lambda |
| Method-local mutable builders | `MutableList<T>()` and `MutableMap<K,V>()` with local aliases, Unit-valued `add`/`set`, and `freeze`; escape and lambda capture rejected | Frozen lists and structurally keyed maps remain unchanged by subsequent mutations; builders created inside a lambda belong to its invocation |
| Async functions and await | Explicit `async fn` with logical return annotation; `Task<T>` calls and `await` in async functions | Tasks suspend and resume without blocking; nested expressions, early return, Result propagation and same-invocation builders preserve their behavior |
| Async lambdas | Explicit `async` lambdas with typed or contextually inferred parameters, immutable captures and `Task<T>` results | Awaited closures suspend and resume; return and Result propagation remain local to the lambda |
| Interfaces and providers | Explicit interfaces, checked named-field implementations and scoped resources implementing interfaces | Interface-typed calls dispatch to the selected implementation. Owned receivers and cleanup stay in scope. |
| Default interface methods | Checked method bodies alongside required signatures; explicit implementation methods resolve conflicts and take precedence | Default bodies call methods on the selected implementation, including async dispatch |
| Statically resolved extensions | `extend Target` methods require `self` first and an explicit result type; exact static receiver and argument types select visible candidates | Calls evaluate the receiver once before arguments; applicable real members take precedence, with async and directly imported extension calls supported |
| Directly constructed scoped resources | Fresh `resource` declarations, enclosing-block and braced `using`, receiver-only scoped handles | Sync/async release runs on tested exits with C#-style cleanup failure behavior |
| Owned resource function factories | Explicit non-generic functions return a fresh resource directly to `using`; async factories must be immediately awaited | Factory forwarding, async acquisition and cleanup execute without exposing an owned value as ordinary data |
| Owned interface and resource factories | Interface and resource methods, including supported defaults, return fresh resources directly to `using` | Checked polymorphic dispatch, forwarding and immediate async acquisition preserve scoped ownership |
| Owned resources through Result | Checked factories return `Result<Resource,E>` only for direct forwarding or immediate `?` into `using` | Success transfers one scoped resource; Error propagates without acquiring it |
| Typed if/else and lexical scopes | Bool conditions, matching int/bool branches and block-local bindings | Both branches and nested conditionals execute lazily |
| Bool values and logic | Bool literals, types, int comparisons, int/bool equality, !, &&, || with type checks | Checked calls, precedence and short-circuit evaluation tested |
| Checked integer arithmetic | Eight integer widths, context-typed literals, decimal/hex/binary forms, separators and `L`; matching operand types required | Checked arithmetic, unsigned negation and zero/overflow faults execute at invocation |
| Decimal arithmetic | `decimal` values and exact `m`-suffixed literals; same-type unary, arithmetic and comparison operations | Decimal operations follow pinned .NET behavior; equality and collection keys ignore trailing scale |
| Binary32 arithmetic | `float32` values and `f`-suffixed literals; same-type unary, arithmetic and comparison operations | IEEE NaN, infinity and signed-zero behavior extends through supported structural equality; float-containing map/set keys are rejected |
| Binary64 arithmetic | `float` values and unsuffixed fractional or exponent literals; same-type unary, arithmetic and comparison operations | IEEE NaN, infinity and signed-zero behavior extends through supported structural equality; float-containing map/set keys are rejected |
| Comments and documentation | Single-line and non-nested block comments; contiguous `///` groups attach to module, function, record and union declarations | Comments preserve source locations and do not change execution |
| Source diagnostics and duplicate functions | Implemented and tested | Rejected before emission |
| CLI check/compile | Implemented, smoke-tested | SDK builds generated library |
| Remaining language syntax | Unsupported, explicit diagnostics | Not implemented |
| Production worker/queue execution, end-to-end durability, interop and LSP | Not implemented | The tested runtime interface and bounded store seams described above do not establish production delivery |

Preserve the syntax reference's selected behaviour and the adopted
[DEC-02 grammar contract](implementation/DEC-02.md); freeze other provisional
contracts before implementing them. Worker-call failure representation,
queue lifecycle, durable serialization, middleware, authorization capability
validity, remaining numeric library APIs and safe .NET interop remain decisions for
later small milestones. No agent isolation or durability follows from this bootstrap.

## Planned work

Follow the [Codex web implementation sequence](implementation/DSharp_Implementation_Sequence.md)
and [task queue](implementation/DSharp_Task_Queue.md). [Issue #7](https://github.com/gajo357/dsharplang/issues/7)
is implemented: immutable function-local bindings with optional type annotations,
no reassignment or shadowing. A binding begins a statement; its expression can
continue inside delimiters or after an operator.
[Issue #19](https://github.com/gajo357/dsharplang/issues/19) extends initializers and
final expressions with checked int arithmetic and parentheses. In that baseline,
unsuffixed literals default to int; unary minus is an operator, and
`-2147483648` is still rejected. Binary operators are left-associative with
multiplicative precedence. Operands evaluate left to right. Division truncates
toward zero; remainder follows the dividend sign. Overflow (including the CLR
minimum-int divided/remainder by -1 cases) and division/remainder by zero are
execution faults, even for constant-looking expressions. No arithmetic is folded
at binding time. A completed binding ends at the newline unless its expression
requires continuation inside delimiters or after an operator.
Bindings become visible after their initializer and never cross function boundaries.
Reassignment (DS2005), duplicate locals (DS2006), unknown/self/forward/cross-function
references (DS2007), unsupported local annotations (DS2008) and out-of-range int literals
(DS2004) are rejected with D# source spans. Malformed declarations and unsupported
expressions continue to produce source diagnostics.

See [the example](../../examples/let-bindings.ds) and
[implementation plan and evidence](implementation/issue-7-plan.md).
Also see [the arithmetic example](../../examples/int-arithmetic.ds) and
[arithmetic plan/evidence](implementation/issue-19-plan.md).
[Issue #48](https://github.com/gajo357/dsharplang/issues/48) adds `sbyte`, `byte`,
`short`, `ushort`, `uint`, `long` and `ulong` alongside `int`. Unsuffixed integer
literals use an expected integer type when available and otherwise default to
`int`; `L` selects `long`. Decimal, hexadecimal and binary magnitudes support
separators between digits. Magnitudes must fit before unary negation, including
for signed minimum values. Arithmetic and comparisons require matching types;
checked overflow and division faults occur at execution. Generated-code tests
verify signed quotient and remainder signs and the division identity across
`sbyte`, `short`, `int` and `long`, including boundary operands. A separate
generated-code test checks unsigned quotient and remainder at zero, adjacent
values and maximum operands for `byte`, `ushort`, `uint` and `ulong` against
BigInteger, including zero-divisor faults. A generated-code boundary matrix
compares addition, subtraction and multiplication across all eight widths with
BigInteger, checking in-range results and overflow in both directions where
representable. Numeric values work in
the tested nullable, generic, collection, match and multi-file contexts. Explicit
integer-destination conversion names are recorded in the reviewed #48 decision.
With an explicit `import Numeric`, direct `Numeric.toByte` and imported `toByte`
accept the eleven specified numeric source types and return `Result<byte, ValueError>`;
finite fractional inputs truncate before range checks, and nonfinite inputs return
`NonFinite`. The tested operation evaluates its argument once and retains ordinary
lookup, shadowing and diagnostic rules. Other conversion operations remain open.
The standard immutable
`ValueError` cases `InvalidFormat`, `OutOfRange` and `NonFinite` can be constructed,
matched and propagated through `Result`; user declarations retain their tested
lookup precedence. Existing value identifiers such as `short` remain accepted for compatibility, despite DEC-02
reserving numeric names globally; that conflict is unresolved. #48 is closed in
the issue tracker; its other integer-destination conversions are not implemented.
See the [D# example](../../examples/integer_widths.ds) and
[implementation plan](implementation/issue-48-plan.md).
[Issue #215](https://github.com/gajo357/dsharplang/issues/215) implements the
`decimal` type and exact `m`-suffixed literals, including the adopted exponent
and digit-separator syntax. Unrepresentable or overprecision literals are
rejected rather than silently rounded. Same-type unary, arithmetic and comparison
operations use the pinned .NET decimal semantics; overflow and division by zero
fault at runtime, and equality ignores trailing scale. Generated-code tests
check positive and negative ties at the smallest decimal quantum against an
integer quotient/remainder oracle, along with symmetric range faults. A separate
integer-rational oracle checks signed multiplication and division rounding when
the 96-bit coefficient limit reduces available fractional precision. Decimal
values work in supported nullable, generic and immutable data contexts, including map and set
keys. `decimal` remains allowed as a value or field identifier for backward
compatibility; DEC-02’s numeric name reservation remains unresolved, as in #48.
General text-formatting APIs and currency semantics remain separate from this
slice; decimal interpolation is covered by #217 and binary64 by #227. See the
[D# example](../../examples/decimal_arithmetic.ds) and
[implementation plan](implementation/issue-215-plan.md).
[Issue #225](https://github.com/gajo357/dsharplang/issues/225) adds the `float32`
type and `f`-suffixed literals with invariant parsing, finite-range checks before
rounding and IEEE round-to-nearest-even behavior. Same-type arithmetic,
comparisons and remainder follow IEEE binary32 behavior, including infinity,
NaN and signed zero. NaN remains unequal to itself through supported nullable,
generic and nested immutable values, even when comparing a value with itself.
Map and set keys containing `float32` are rejected recursively; float values
remain supported in safe data positions. As with other numeric type names,
`float32` remains available as a value or field identifier for compatibility;
DEC-02's global numeric-name reservation remains unresolved. Binary64 `float` is
covered by #227; the fractional `Numeric` conversions are described below.
General floating formatting APIs remain separate work. See the
[D# example](../../examples/float32_arithmetic.ds) and
[implementation plan](implementation/issue-225-plan.md).
[Issue #227](https://github.com/gajo357/dsharplang/issues/227) adds the D#
`float` type as IEEE binary64, generated as C# `double`, and unsuffixed
fractional or exponent literals with invariant parsing, finite-range checks
before rounding and round-to-nearest-even behavior. Same-type arithmetic,
comparisons and remainder preserve IEEE NaN, infinity and signed-zero behavior.
NaN remains unequal to itself through supported nullable, generic and nested
immutable values, even when comparing a value with itself. Map and set keys
containing `float` are rejected recursively; binary64 values remain supported
in safe data positions. Float32, decimal and integer types remain distinct; no
implicit mixed numeric conversions are added. The fractional `Numeric`
conversions are described below; general floating formatting APIs remain
separate work. See the
[D# example](../../examples/float_arithmetic.ds) and
[implementation plan](implementation/issue-227-plan.md).

For #49, an explicit `import Numeric` makes `Numeric.toFloat` (or imported
`toFloat`) available for all eight integer types, `float32`, `float` and
`decimal` operands. It returns `Result<float, ValueError>`: integers and exact
decimal values round to nearest binary64 with ties to even, finite binary32
values widen exactly and finite binary64 values retain their value; infinities
and NaN retain their classification. Generated-code tests cover integer and
decimal rounding against independent exact oracles, binary boundaries, argument
evaluation, faults, async calls and lookup. `Numeric.toFloat32` accepts all eight
integer types, `decimal`, `float32` identity and `float` narrowing: integers and
exact decimal values round directly to binary32 nearest-even; finite binary64
values outside binary32's range return `Error(OutOfRange)` before rounding, and
in-range values round nearest-even. Binary infinities and NaN retain their
classification. `Numeric.toDecimal`
accepts the eight integer types exactly and decimal identity by numeric value.
Binary inputs are interpreted as exact values and rounded to the nearest decimal
with ties to even; nonfinite inputs return `NonFinite` and finite values beyond
the decimal range return `OutOfRange` before rounding. Generated-code tests
cover rational nearest-value comparisons, midpoint ties, finite boundaries,
nonfinite values, decimal extrema and integer boundaries. No signed-zero or
underflow-to-zero representation guarantee is claimed. The CLI checks, compiles
and executes all 33 supported fractional source/destination pairs, and its
invalid-call diagnostics are checked against the compiler API. The owner closed
#49; that closure does not establish additional representation guarantees. See
the [plan](implementation/issue-49-plan.md).
[Issue #20](https://github.com/gajo357/dsharplang/issues/20) adds explicit int
parameters and positional calls in the same module, resolved regardless of
declaration order. Parameter names cannot be duplicated, reassigned or redeclared
as locals; unknown functions, wrong arity and unsupported types are rejected.
Calls and arguments evaluate in source order. See [the example](../../examples/function-calls.ds)
and [plan](implementation/issue-20-plan.md).
[Issue #21](https://github.com/gajo357/dsharplang/issues/21) adds `bool` values
and annotations in functions, parameters and locals, int comparisons, int/bool
equality, and `!`, `&&`, `||` with short-circuit evaluation. Operands and call/
return types must match; unparenthesized chained comparisons are rejected. There
is no truthiness. See [the example](../../examples/bool-logic.ds) and
[implementation plan](implementation/issue-21-plan.md).
[Issue #22](https://github.com/gajo357/dsharplang/issues/22) adds value-producing
`if`/`else` expressions with bool conditions, matching branch types, and nested
block-local bindings. Branch names do not escape; redeclaring a visible local
or parameter is rejected, while sibling branches may reuse a name. Only the
selected branch executes. Value-producing conditionals require `else`; Unit-valued conditionals may omit it.
See [the example](../../examples/if-scopes.ds) and
[implementation plan](implementation/issue-22-plan.md).
[Issue #23](https://github.com/gajo357/dsharplang/issues/23) adds immutable
UTF-16 `string` and `char` values, quoted literals and basic escapes. A `char`
is exactly one UTF-16 code unit; malformed literals and unsupported escapes are
rejected. String equality is ordinal. See [the example](../../examples/text-literals.ds)
and [implementation plan](implementation/issue-23-plan.md). Raw/multiline strings
and general concatenation remain unsupported.
[Issue #50](https://github.com/gajo357/dsharplang/issues/50) adds a scalar
interpolation slice. Embedded expressions in `$"...{expression}..."` are checked
and evaluated once, left to right; `{{` and `}}` insert literal braces, and
ordinary string escapes apply. Strings and characters insert their text, booleans
render as `true` or `false`, Unit as `()`, and `sbyte`, `byte`, `short`, `ushort`,
`int`, `uint`, `long` and `ulong` use invariant decimal formatting. A generated
scalar interpolation test preserves supplementary Unicode text and checks UTF-16
diagnostic spans after it in single- and multi-file CRLF sources. Nullable and
composite values cannot yet be interpolated. The owner closed #50; that closure
does not implement these forms. A separate
[concrete nullable scalar decision](implementation/issue-50-nullable-interpolation-decision.md)
describes a reviewable rule; it does not implement that behavior. See the
[D# example](../../examples/interpolation.ds) and
[implementation plan](implementation/issue-50-plan.md).
[Issue #217](https://github.com/gajo357/dsharplang/issues/217) adds interpolation
of non-nullable `decimal` expressions. It renders the full supported decimal range
as plain invariant digits, removes fractional trailing zeros and writes all zero
values as `0`, including negative zero. It retains the existing interpolation
evaluation order and async and fault behavior. General formatting APIs and
nullable and composite interpolation remain separate work. See
the [D# example](../../examples/decimal_interpolation.ds) and
[implementation plan](implementation/issue-217-plan.md).
[Issue #229](https://github.com/gajo357/dsharplang/issues/229) adds non-nullable
`float32` and `float` interpolation. It formats shortest round-trip digits
invariantly, selects the shorter fixed or normalized scientific spelling, and
preserves signed zero, NaN and infinities. Evaluation order and async, early
return and fault behavior follow existing interpolation. General formatting
APIs and nullable and composite interpolation remain separate work. See the
[D# example](../../examples/float_interpolation.ds) and
[implementation plan](implementation/issue-229-plan.md).
[Issue #24](https://github.com/gajo357/dsharplang/issues/24) adds the distinct
`Unit` value `()`, empty Unit blocks, Unit-valued statements and explicit
`return`. An `if` without `else` is permitted only when its completing branch
is Unit. Returns target the nearest function, including from nested conditionals;
reachable non-Unit paths still require a matching value. Unit never becomes an
implicit `Success()`. See [the example](../../examples/unit-return.ds) and
[implementation plan](implementation/issue-24-plan.md).
[Issue #25](https://github.com/gajo357/dsharplang/issues/25) adds immutable
record declarations, named construction and field access, including nested record
and supported scalar fields. Copy updates preserve unspecified fields and leave
the original unchanged. Equality compares fields structurally, including nested
records and ordinal strings. Missing, duplicate, unknown or incompatible fields
and attempted field reassignment produce source diagnostics. Record documentation
attaches to type declarations. The generated CLR layout and its external equality
API are implementation details; the tested equality contract is D# `==`/`!=`.
See [the example](../../examples/records.ds) and
[implementation plan](implementation/issue-25-plan.md).
[Issue #26](https://github.com/gajo357/dsharplang/issues/26) adds immutable
union cases, positional scalar, Unit, record and union payloads, and distinct
single-case wrapper types. Construction checks payload types and arity; equality
compares the active case and its payloads structurally. Bare case names must be
unambiguous even when an expected type is known; `Union.Case` qualifies a case.
If a case and record constructor share a name, both are ambiguous unqualified;
the current subset has no module-qualified record construction, so that record
constructor needs a different name until module qualification is implemented.
See [the example](../../examples/unions.ds)
and [implementation plan](implementation/issue-26-plan.md).
[Issue #27](https://github.com/gajo357/dsharplang/issues/27) adds match
expressions with nested case patterns, literal patterns, bindings, `_` and bool
guards. Exhaustiveness covers union and bool combinations, including nested
payloads; open primitive domains need an unguarded catch-all. Guarded arms do
not establish coverage, and `_` intentionally covers future cases. The matched
value is evaluated once and the first pattern with a successful guard selects
the result. Result-specific semantics remain later work.
See [the example](../../examples/match.ds) and
[implementation plan](implementation/issue-27-plan.md).
[Issue #28](https://github.com/gajo357/dsharplang/issues/28) adds nullable
values and direct `null`/present matching. A named pattern for `T?` matches only
a present value and binds it as `T`; `_` also covers null. Coverage handles
nested nullable union and record payloads. Direct nullable field access remains
invalid, and comparing with `null` does not narrow. Nullable defaults and Result
remain separate work. See [the example](../../examples/nullable.ds)
and [implementation plan](implementation/issue-28-plan.md).
[Issue #29](https://github.com/gajo357/dsharplang/issues/29) adds lazy,
right-associative `??` and conditional record-field access via `?.`. A conditional
field read returns a nullable value, flattening an already-nullable field; chained
reads preserve absence. See [the example](../../examples/nullable-operators.ds) and
[implementation plan](implementation/issue-29-plan.md).
[Issue #193](https://github.com/gajo357/dsharplang/issues/193) adds conditional
calls to fully supplied synchronous immutable-value methods, including supported
collection operations and visible extensions. The receiver evaluates once; when
it is null, the arguments and method body are skipped. Results are nullable, with
already-nullable results flattened; `Option` values retain their own cases. The
normal member and extension resolution and lifetime restrictions apply. Conditional
partials, Task results, and interface, resource or builder dispatch remain
unsupported. Checked, acyclic calls with statically proven targets can infer an
omitted enclosing return as described in #195; unproven targets still require an
annotation. See the
[D# example](../../examples/conditional_calls.ds) and
[implementation plan](implementation/issue-193-plan.md).
[Issue #30](https://github.com/gajo357/dsharplang/issues/30) implements generic
records, unions and functions, including explicit type arguments and
unambiguous inference through supported argument and result types. Generic call
disambiguation follows DEC-02. Closed nullable type arguments such as
`Box<int?>` are supported. Nullable substitution is idempotent, including when
an unconstrained `T?` is instantiated with an already-nullable type. Generated
calls and data preserve null for value, reference and Unit arguments. The C#
backend supplies an associated nullable CLR type argument for an unconstrained
parameter when needed, propagating that requirement through generic calls and
data. These extra arguments are an implementation detail and external C# callers
must not assume the compiler enforces a relationship between arbitrary CLR type
arguments. Generated execution tests cover null and present values for `int`,
`int?`, `string` and `string?` through generic parameters and returns, record
fields, union payloads, lists and maps, including closed `Box<int?>`. Option cases
remain distinct from null. Generic type parameters have distinct lexical identities
even when their source names overlap other types. Generic constraints, variance
and type aliases remain unsupported; alias normalization applies if aliases are
added later. See the [D# matrix example](../../examples/generic-nullability-matrix.ds)
and [implementation plan](implementation/issue-30-plan.md).
[Issue #121](https://github.com/gajo357/dsharplang/issues/121) implemented standard
`Option<T>`, a distinct tagged choice with `None` and `Some(T)`. `Some(null)`
requires a nullable payload type; nested options retain each case. JSON and
HTTP mappings remain undecided. The nullable and Option changes are documented
in the [implementation plan](implementation/nullable-option-plan.md). The
[record example](../../examples/option_records.ds) exercises optional update
fields, nested options and generic records with nullable payloads. Its cases
are also covered by generated-code execution and diagnostic tests.

[Issue #37](https://github.com/gajo357/dsharplang/issues/37) adds immutable
`List<T>` values with contextual empty literals, ordered operations and structural
equality. `get` returns `Option<T>`, distinguishing an absent index from a
stored null. The [D# example](../../examples/list.ds) and
[implementation plan](implementation/issue-37-plan.md) show the supported
operations and test coverage.
[Issue #183](https://github.com/gajo357/dsharplang/issues/183) adds the
nonempty-prefix form `items.fold(initial)`, which returns a function taking the
fold callback. The receiver and initial accumulator are evaluated once in order
when the function is formed; each completed invocation folds the captured list
from left to right, and an empty list returns the captured initial. Existing
fully supplied `fold(initial, callback)` calls retain their behavior. Accumulator
types can be inferred or supplied explicitly or by a compatible expected function
type, including tested nullable, Option and generic values. Builder, resource
and interface capability captures remain rejected, including through
generic substitution. Omitted returns can be inferred for tested immediate calls
and pipes when the receiver and callback are statically known. Unknown callbacks
and unproven targets remain conservative. Other collection partials and
unsupported empty-prefix forms remain separate work under #129. See the
[D# example](../../examples/list_fold_partial.ds) and
[implementation plan](implementation/issue-183-plan.md).
`Map` and `Set` are implemented separately in
[#38](https://github.com/gajo357/dsharplang/issues/38); builders and
serialization remain separate work.

Maps and sets use private immutable snapshots and D# structural hashing plus
equality for collision resolution. The initial representation scans entries
linearly; repeated insertion, including `Set.from`, can take quadratic time.
Key eligibility is checked recursively. Because generic key constraints are not
yet supported, an unconstrained key type parameter is rejected; generic value
types remain supported. See the [D# example](../../examples/map_set.ds) and
[implementation plan](implementation/issue-38-plan.md).
[Issue #181](https://github.com/gajo357/dsharplang/issues/181) adds the
nonempty-prefix form `map.set(key)`, producing a function from a value to an
updated map. It evaluates the immutable receiver and key once in order when the
function is formed; each completed call independently updates the captured map,
leaving the original unchanged. Grouped calls and value pipes are supported,
including nullable and Option data and generic value types. Omitted returns can
be inferred for tested immediate calls and pipes when the receiver is statically
known; unproven targets remain conservative. Unconstrained generic map keys
remain unsupported. Other collection method partials remain separate work
under #129. See the
[D# example](../../examples/map_partial.ds) and
[implementation plan](implementation/issue-181-plan.md).
[Issue #187](https://github.com/gajo357/dsharplang/issues/187) adds empty-prefix
partial calls for immutable List `append`, `get`, `filter`; Map `get`, `contains`,
`set`; and Set `add`, `contains`. The receiver is evaluated once when forming
the function; the operation and any callback run only when supplied their
remaining arguments. Grouped calls and pipes retain immutable updates and
nullable/Option lookup distinctions. Zero-argument `length()` and `count()`
remain full calls. Existing applicable full zero-argument extension calls keep
their behavior; a compatible expected callable or pipe can select the intrinsic
partial when that full result is incompatible. Omitted returns can be inferred
through the statically proven immediate and staged calls described in #191;
unproven targets still require an annotation. Contextual empty extension calls
are described in #197; contextual bare extension values are described in #199.
Contextual bare collection method values are described in #201; other bare
method values and service or interface method partials remain separate work under
#129. See the
[D# example](../../examples/collection_empty_partials.ds) and
[implementation plan](implementation/issue-187-plan.md).
[Issue #189](https://github.com/gajo357/dsharplang/issues/189) adds empty-prefix
`List<T>.map<U>()` and `List<T>.fold<A>()`. Their result or accumulator type can
be supplied explicitly or established from a compatible expected callable or pipe
context. The list is captured once; callbacks and iteration run only when all
arguments are supplied. `map<U>` retains immutable-data requirements, and staged
`fold<A>` calls retain capability and ownership checks, including through generic
substitution. A call without sufficient type evidence is rejected unless an
existing applicable full extension supplies the call. Previously valid full
extension calls retain their behavior; compatible callable or pipe context can
select the intrinsic when the extension result is incompatible, and ambiguous
applicable extensions remain errors. Omitted returns can be inferred through
the statically proven immediate and staged calls described in #191; unproven
targets still require an annotation. Contextual empty extension calls are
described in #197; contextual bare extension values are described in #199.
Contextual bare collection method values are described in #201; other bare
method values and interface method partials remain separate work under
#129. See the
[D# example](../../examples/generic_list_empty_partials.ds) and
[implementation plan](implementation/issue-189-plan.md).
[Issue #43](https://github.com/gajo357/dsharplang/issues/43) introduced ordinary
interfaces. The #240 cutover retains signature conformance, multiple interfaces,
polymorphic dispatch, async results and explicit receiver evaluation. A named
implementation stores immutable data fields initialized in source order.
Interface references remain execution capabilities and cannot enter immutable
data, closures or partially applied operations. A checked resource can implement
the same interface with the handle restricted to receiver use within its scope.
See the [D# example](../../examples/interfaces-services.ds) and
[cutover plan](implementation/issue-240-plan.md).
[Issue #44](https://github.com/gajo357/dsharplang/issues/44) adds default
interface method bodies. A default can call another method on the same interface
and dispatches through the selected implementation. A matching method overrides
it. Conflicting defaults require an explicit implementation method. A bodyless signature
also requires an explicit method, including when another implemented interface
provides a same-named default. See the [D# example](../../examples/default-interface-methods.ds)
and [implementation plan](implementation/issue-44-plan.md).
The first slice of [#45](https://github.com/gajo357/dsharplang/issues/45) adds
fresh, directly constructed D# resources with `using` declarations and braced
scopes. Cleanup runs once on tested exits, including async suspension, typed
errors, faults and cancellation. Following C#, a cleanup exception replaces any
in-flight outcome. Generated-code coverage also checks nested asynchronous
cleanup after cancellation and competing body/cleanup faults: the inner release
finishes before outer release starts, each is awaited, and the outermost fault
wins. When inner acquisition fails, only the already acquired outer resource is
released. A separate generated-code test confirms that asynchronous release is
awaited before an early typed error or a propagated `Result` is observed; a
propagated error skips later effects, successful propagation continues once,
and a release fault replaces either typed error. Handles cannot escape; async
operations are immediately awaited.
Resources can accept immutable data and ordinary interface dependencies. The existing
conservative return-inference rules apply. Provider-returned resources require
the factory rules described below; owned results have the restricted transfer
rules described below. See the [D# example](../../examples/scoped-resources.ds)
and [contract](implementation/issue-45-contract.md).
[Issue #170](https://github.com/gajo357/dsharplang/issues/170) adds directly
consumed owned-resource function factories, including async factories awaited
immediately by `using`. Factories and fresh resources cannot become ordinary
values, and factories containing `using` are rejected to avoid losing a resource
if cleanup interrupts transfer. See the
[D# example](../../examples/owned-resource-factories.ds) and
[implementation plan](implementation/issue-170-plan.md).
[Issue #172](https://github.com/gajo357/dsharplang/issues/172) extends owned
resource factories to interface and resource methods, including supported default
methods. Immediate calls and awaited async calls retain checked dispatch and
receiver/argument evaluation order. Method values, ownership escapes and `using`
inside an owned-return body remain rejected. A scoped provider factory can only transfer to a nested scope, which releases the child first. See the
[D# example](../../examples/owned-service-factories.ds) and
[implementation plan](implementation/issue-172-plan.md).
[Issue #174](https://github.com/gajo357/dsharplang/issues/174) supports immediate
transfer through the standard `Result<Resource,E>` from checked sync and async
function or interface factories. `Success` transfers ownership to `using` through
`?`; `Error` propagates without acquiring a resource. These results cannot be
stored, copied, matched or passed as ordinary data. See the
[D# example](../../examples/owned-result-resources.ds) and
[implementation plan](implementation/issue-174-plan.md).
[Issue #42](https://github.com/gajo357/dsharplang/issues/42) adds async lambda
expressions and blocks. Their explicit `async` marker permits `await` in the
lambda itself, and the resulting function value returns a Task. Immutable
captures, contextual and body result inference, lambda-local returns and Result
propagation are checked. Builder captures remain rejected; builders created by
the lambda may survive its own await. A generated-code test rejects direct and
nested scoped-resource captures by async lambdas, while allowing an immutable
value read before cleanup to survive an async closure's later suspension.
Another generated-code test completes three concurrent suspended invocations
out of order: lambda-local `?` and `return` suppress their own later effects
while the caller resumes, and fault and cancellation prevent later effects.
Ordinary `List.map` does not implicitly
await callbacks, and task-valued lists remain unsupported by the existing
immutable-data rule, so map-of-tasks execution is not yet available. See the
[D# example](../../examples/async-lambdas.ds) and
[plan](implementation/issue-42-plan.md).
[Issue #41](https://github.com/gajo357/dsharplang/issues/41) adds explicitly
annotated async functions, task-valued calls and `await`. Async return inference
for ordinary functions and task storage in immutable data remain separate work;
awaits inside synchronous functions or lambdas are rejected. See the
[D# example](../../examples/async-functions.ds) and
[plan](implementation/issue-41-plan.md).
[Issue #40](https://github.com/gajo357/dsharplang/issues/40) adds local mutable
list and map builders. Only recognized operations and local aliases can use a
builder; returns, ordinary calls, data storage and lambda capture are rejected.
`freeze()` copies an independent immutable snapshot. Map keys follow the
existing structural-key rules. Builders may survive an await in their creating
invocation; borrowing remains separate work. See the [D# example](../../examples/local-builders.ds) and
[plan](implementation/issue-40-plan.md).
[Issue #39](https://github.com/gajo357/dsharplang/issues/39) adds sequential
`for/in` over immutable lists, including generic lists and nested loops. The
iteration binding follows the existing no-shadowing rule and is scoped to the
body. Empty lists do not execute it; a return exits the nearest function or
lambda. Map/Set iteration order remains separate work. See the
[D# example](../../examples/for-in.ds) and [plan](implementation/issue-39-plan.md).
[Issue #205](https://github.com/gajo357/dsharplang/issues/205) verifies `await`
inside the Unit body of an ordinary List `for` in an async context. Incomplete
operations suspend the current iteration before the next starts; failures and
cancellation stop later iterations. Tested paths include early return, Result
propagation, async lambdas and invocation-local builders across suspension.
This is sequential List iteration, not an async enumerable, `await foreach`,
or parallel iteration. See the
[D# example](../../examples/async_for.ds) and
[implementation plan](implementation/issue-205-plan.md).
[Issue #31](https://github.com/gajo357/dsharplang/issues/31) adds the standard
`Result<T,E>` union, `Success(value)`, `Error(error)` and `Success()` for Unit.
Nullable success values match directly as `Success(value)` or `Success(null)`;
both outcomes must be handled and a Result expression statement cannot be
discarded. Standard names are implicitly available after current-module names,
which retain precedence.
See [the example](../../examples/result.ds) and
[implementation plan](implementation/issue-31-plan.md).
[Issue #32](https://github.com/gajo357/dsharplang/issues/32) adds postfix `?`
for the standard Result. It evaluates the operand once, yields the Success
payload, or returns the same Error payload from the nearest enclosing function.
The enclosing function must return a non-nullable Result with the identical error
type; there is no automatic error conversion. Nullable, generic, Unit and Option
success payloads retain their types. Nullable values and user-defined types named
`Result` are not implicitly unwrapped. Lambda and async forms are implemented
in later slices described above.
See [the example](../../examples/result-propagation.ds) and
[implementation plan](implementation/issue-32-plan.md).
[Issue #33](https://github.com/gajo357/dsharplang/issues/33) adds function
types and capture-free lambdas with zero or more parameters, expression or block
bodies, and function-valued parameters, locals and returns. Arguments and results
are checked, including generic and nullable function types. Explicit return and
Result propagation leave the nearest lambda rather than its caller. Function
values cannot be stored in records or union payloads, including through generic
data constructors or helpers. Function-value equality is unsupported; nullable
functions may be compared with `null`. Async lambdas are described above. See
[the example](../../examples/capture-free-lambdas.ds) and
[implementation plan](implementation/issue-33-plan.md).
[Issue #34](https://github.com/gajo357/dsharplang/issues/34) adds capture of
immutable lexical data in returned and nested closures. Each creation retains
its invocation's values, including supported generic and nullable data; generated
capture fields are private and readonly. Function values are not data and cannot
be captured, including through generic calls. Mutable builders, resources and
capabilities remain outside this slice. See [the example](../../examples/immutable-closures.ds)
and [implementation plan](implementation/issue-34-plan.md).
[Issue #35](https://github.com/gajo357/dsharplang/issues/35) adds ordinary
value pipes and omitted return annotations for functions whose dependencies and
reachable exits satisfy the adopted inference rules. Pipes pass a value as one
argument; they do not implicitly unwrap Result values, await tasks or destructure
tuples. Recursive, indirect or unresolved inference and cyclic checked-type
dependencies require an annotation. Explicitly typed recursive functions remain
supported. See [the example](../../examples/pipes-inference.ds) and
[implementation plan](implementation/issue-35-plan.md).
[Issue #185](https://github.com/gajo357/dsharplang/issues/185) extends inference
for checked, acyclic immediate calls and pipes through statically resolved
`Map.set`, `List.fold` and supported extension partials. For fold, a callback
must be statically known as a function or lambda; unknown callable values remain
indirect. Inferred returns also require an annotation for reachable indirect
scoped-resource method dispatch, even when it resembles a collection method.
Recursive, ambiguous and unproven dependencies continue to be rejected. See the
[D# example](../../examples/partial_inference.ds) and
[implementation plan](implementation/issue-185-plan.md).
[Issue #191](https://github.com/gajo357/dsharplang/issues/191) extends omitted
return inference to checked, acyclic grouped calls and pipes through provably
intrinsic empty-prefix immutable List, Map and Set partials, including supported
generic `List.map` and `List.fold` and staged application. A callback supplied
to a completed operation must be a statically known function or lambda; unknown
callbacks, recursive or unresolved dependencies, and indirect interface
or resource dispatch still require an annotation. A possible full zero-argument
extension can also prevent inference, preserving normal extension precedence.
This does not make insufficiently typed generic empty prefixes valid or expand
other partial-application families. See the
[D# example](../../examples/empty_collection_inference.ds) and
[implementation plan](implementation/issue-191-plan.md).
[Issue #195](https://github.com/gajo357/dsharplang/issues/195) extends omitted
return inference through checked, acyclic conditional calls to provably intrinsic
immutable List, Map and Set methods and uniquely resolved visible extensions.
Supported conditional chains, generic and nullable values, Option results and
`??` retain their existing behavior. Inference follows possible receiver, argument,
callback and extension dependencies; unknown callbacks, indirect or unproven
dispatch, ambiguous targets and recursive dependencies still require annotations.
The conditional-call restrictions in #193 remain unchanged. See the
[D# example](../../examples/conditional_inference.ds) and
[implementation plan](implementation/issue-195-plan.md).
[Issue #207](https://github.com/gajo357/dsharplang/issues/207) extends omitted
return inference to checked, acyclic pipes through provably intrinsic bare List,
Map and Set methods, including supported staged calls. Invoked callbacks must be
statically known where their dependencies are needed. Unknown callbacks or method
values, ambiguous or unproven targets, interface or resource dispatch,
and recursive dependencies remain conservative. The existing collection method
and lifetime restrictions remain unchanged. See the
[D# example](../../examples/bare_collection_pipe_inference.ds) and
[implementation plan](implementation/issue-207-plan.md).
[Issue #135](https://github.com/gajo357/dsharplang/issues/135) adds positional
partial application of ordinary functions and function values. Supplied values
and dynamic receivers are evaluated once when a partial is formed; calls run
only when saturated. Pipes can supply the first remaining parameter. A generated-code
test observes one captured argument evaluation and independent suspended calls for
an ordinary async partial, including fault propagation. Further async
and interface/extension integrations remain tracked by #129. See the
[implementation plan](implementation/issue-135-plan.md).
[Issue #136](https://github.com/gajo357/dsharplang/issues/136) adds synchronous
callback-first Result helpers through the standard prelude. They use ordinary
calls and pipes, evaluate callback expressions eagerly, and invoke callbacks only
for the applicable outcome. `map` wraps rather than flattening nested results;
`tap` observers return Unit. See the
[implementation plan](implementation/issue-136-plan.md).
[Issue #219](https://github.com/gajo357/dsharplang/issues/219) adds the
task-input `map` form: a synchronous callback and `Task<Result<A, E>>` produce
`Task<Result<B, E>>`. Direct calls, pipes and typed callable contexts select the
task form when supported. The D# prelude helper awaits its input once and invokes
the callback only for success; errors, task faults and cancellation propagate.
Callback expressions retain ordinary eager evaluation, and the pipe does not
implicitly await or unwrap values. See the
[D# example](../../examples/async_result_map.ds) and
[implementation plan](implementation/issue-219-plan.md).
[Issue #221](https://github.com/gajo357/dsharplang/issues/221) adds the remaining
`andThen` combinations: the input may be `Result<A, E>` or `Task<Result<A, E>>`,
and the callback may return `Result<B, E>` or `Task<Result<B, E>>`. Async forms
return `Task<Result<B, E>>`. D# prelude helpers await the input and callback as
needed, invoke the callback only on success, and preserve typed errors, eager
callback expression evaluation, source order, faults and cancellation. Pipes do
not implicitly await or unwrap. See the
[D# example](../../examples/async_result_andthen.ds) and
[implementation plan](implementation/issue-221-plan.md).
[Issue #223](https://github.com/gajo357/dsharplang/issues/223) adds task-input
`mapError`, `tap` and `tapError` with synchronous callbacks. The D# prelude
awaits the source once and invokes only the callback applicable to the Result
case. `mapError` transforms the error; `tap` and `tapError` observe and
preserve the original outcome. Callback expressions evaluate eagerly in source
order, and exceptions and cancellation propagate without becoming errors. The
pipe does not implicitly await or unwrap, and nullable and Option payloads retain
their distinctions. Task-valued payloads inside Result remain unsupported, so
#130 stays open. See the
[D# example](../../examples/async_result_observers.ds) and
[implementation plan](implementation/issue-223-plan.md).
[Issue #36](https://github.com/gajo357/dsharplang/issues/36) adds immutable
tuple values and types, with checked, nested `let` destructuring. Tuple elements
are evaluated in order and a destructuring initializer is evaluated once. A
single tuple parameter stays distinct from multiple parameters; `()` remains
Unit. Tuple values can contain supported nullable and generic data and retain
structural equality. Function values remain excluded from stored data. See the
[example](../../examples/tuples.ds) and [implementation plan](implementation/issue-36-plan.md).
[Issue #213](https://github.com/gajo357/dsharplang/issues/213) supports local
`let` binding headers continued across lines inside matching parentheses,
including nested tuple patterns and tuple or function type annotations. A newline
after `let`, before `:` or `=`, or immediately after a completed closing
parenthesis remains invalid when it falls outside parentheses; comments preserve
these line boundaries. Initializer continuation and the end of a binding are
checked from the end of its header. The initializer is still evaluated once.
Other declaration headers are not included in this slice. See the
[D# example](../../examples/multiline_binding_headers.ds) and
[implementation plan](implementation/issue-213-plan.md).
[Issue #231](https://github.com/gajo357/dsharplang/issues/231) checks record
field and bodyless interface method boundaries against the end of a multiline
type. A following declaration must start on a later line; newlines inside
supported tuple, function and generic types remain valid. Comments preserve
the boundary. See the [D# example](../../examples/multiline_declarations.ds)
and [implementation plan](implementation/issue-231-plan.md).
[Issue #46](https://github.com/gajo357/dsharplang/issues/46) adds multi-file
module contributions and explicit, file-scoped imports. The compiler API and
CLI accept multiple sources while retaining single-file use. The
[D# example](../../examples/multifile/) demonstrates cross-file calls and
qualified names. Generated C# module-wrapper names are not a .NET interop
contract. General-purpose D# standard-library packaging remains separate work;
the synchronous and asynchronous Result helper slices use the embedded D# prelude.
[Issue #47](https://github.com/gajo357/dsharplang/issues/47) adds synchronous
and async extensions as statically resolved methods. The compiler searches the
current module and each file's direct imports; duplicate imports do not create
extra candidates, and transitive imports do not expose extensions. An applicable
real member wins; otherwise a unique extension with an exact receiver and
argument match is required, and ambiguity reports the candidate origins. The
receiver is evaluated once before the arguments. Extension targets cannot be
builders or resources, and existing capability and ownership restrictions apply.
Extensions cannot introduce fields or inheritance; generic extension methods
remain separate work. Contextual bare extension values are described in #199. See the
[D# example](../../examples/extensions.ds) and
[implementation plan](implementation/issue-47-plan.md).
[Issue #179](https://github.com/gajo357/dsharplang/issues/179) adds partial
application of a unique visible extension on an immutable-data receiver when at
least one positional argument is supplied and others remain. The receiver and
prefix are evaluated once, in order, at construction; the body runs on each
completed call. Expected callable types and pipes can resolve supported
overloads, direct-import visibility and applicable real-member precedence are
preserved, and async calls return tasks without starting the body early.
Capabilities, resources and builders cannot be captured. Contextual empty-prefix
extension calls are described in #197, and contextual bare extension values in
#199, and contextual bare collection method values in #201. Other method
values and interface method partials remain separate work. Tested pipes into statically resolved
extension partials can infer their enclosing return type, including names
overlapping built-in members;
unproven targets still require an annotation. See the
[D# example](../../examples/extension_partials.ds) and
[implementation plan](implementation/issue-179-plan.md).
[Issue #197](https://github.com/gajo357/dsharplang/issues/197) supports empty
argument prefixes for immutable-value extensions when an expected callable type,
pipe or immediate grouped invocation uniquely selects a compatible target. The
receiver is captured once; the extension body, including async work, runs only
when its remaining arguments are supplied. Applicable real members and previously
valid full zero-argument extension calls retain their precedence, including full
calls returning callable values. Direct-import visibility, ambiguity diagnostics,
and capability, resource and builder restrictions continue to apply. Untyped
empty extension partials with a single visible exact immutable receiver target
are supported by the later #129 slice; unresolved overloads remain rejected.
Contextual bare extension values are described in #199. Enclosing omitted-return
functions may still require an annotation. See the
[D# example](../../examples/extension_empty_partial.ds) and
[implementation plan](implementation/issue-197-plan.md).
[Issue #199](https://github.com/gajo357/dsharplang/issues/199) supports bare
immutable-value extension method values such as `let add: (int)->int = value.add`
when a non-nullable expected function type uniquely identifies a visible extension.
The receiver is captured once; the method body, including async work, runs only
when the value is invoked. Zero-argument methods are supported as `()->R` values.
Record fields and qualified union cases keep precedence. A compatible built-in
collection method value takes precedence as described in #201; an incompatible
same-name extension collision remains rejected conservatively. Direct-import visibility,
ambiguity diagnostics and capability, resource and builder restrictions remain
in force. An extension explicitly targeting a nullable immutable receiver
captures that receiver as-is; it does not unwrap null. Nullable field access and
selecting an extension on the non-nullable type still require explicit matching.
Bare extension-method pipes are described in #211. A later #129 slice also permits
an uncontextualized bare value when exactly one visible extension matches the
immutable receiver; overloads remain ambiguous and intrinsic collection methods
retain precedence. Other uncontextualized bare methods and interface
method values remain unsupported; omitted enclosing returns may still require an
annotation. See the
[D# example](../../examples/extension_method_values.ds) and
[implementation plan](implementation/issue-199-plan.md).
[Issue #201](https://github.com/gajo357/dsharplang/issues/201) supports bare
immutable List, Map and Set method values when an expected non-nullable function
type exactly matches the operation. Supported List methods are `length`,
`append`, `get`, `filter`, `map` and `fold`; Map methods are `count`,
`get`, `contains` and `set`; Set methods are `count`, `contains` and
`add`. The expected function type supplies the generic `map` result or `fold`
accumulator type where supported. A receiver is captured once when the value is
formed; the operation and its callbacks run only on invocation. Nullable elements
and nested `Option` results retain their existing distinctions, and immutable
updates do not change the captured collection. Existing field/union precedence and
capability, resource and builder restrictions continue to apply. Uncontextualized
bare collection methods remain unsupported; supported collection-method pipes are described
in #203. An incompatible same-name extension does not replace a collection
method value. See the
[D# example](../../examples/collection_method_values.ds) and
[implementation plan](implementation/issue-201-plan.md).
[Issue #209](https://github.com/gajo357/dsharplang/issues/209) supports
immediately invoking a bare immutable collection or visible extension method,
for example `(items.get)(0)` or `(invoice.add)(2)`, when grouped argument types
and the expected result select a unique applicable target. Supported zero-argument
and staged calls use the existing method-value and partial-call rules. The receiver
is evaluated once before the grouped arguments, and the method body, including
async work, runs only when its remaining arguments are supplied. Record-field and
qualified-union precedence, built-in/extension resolution, import visibility,
ambiguity diagnostics, and capability, resource and builder restrictions remain
in force. Unique uncontextualized immutable extension values are supported as
described above; bare extension-method pipes are described in #211. Omitted returns may still require
an annotation. See the
[D# example](../../examples/grouped_method_values.ds) and
[implementation plan](implementation/issue-209-plan.md).
[Issue #203](https://github.com/gajo357/dsharplang/issues/203) permits a pipe to
supply the first argument to bare immutable List `get`, `append`, `filter`, `map`
and `fold`; Map `get`, `contains` and `set`; and Set `contains` and `add`. The
left value is evaluated once before the collection receiver; methods with
remaining arguments produce a partial function, and completed calls preserve the
existing immutable and nullable/Option behavior. List `map` needs a typed callback
or an expected result list type, while `fold` needs an accumulator type from the
input or the expected remaining callable. Zero-argument `length` and `count` are
not pipe targets. Ordinary field and union resolution,
existing capability, resource and builder restrictions, and conservative checks
for dynamic callbacks and recursive dependencies continue to apply. Bare
extension-method pipes are described in #211; uncontextualized bare collection
methods remain unsupported. Checked, acyclic omitted returns can be inferred in the proven cases described
in #207, while unproven targets still require an annotation. See the
[D# example](../../examples/collection_method_pipes.ds) and
[implementation plan](implementation/issue-203-plan.md).
[Issue #211](https://github.com/gajo357/dsharplang/issues/211) permits a pipe to
supply the first argument to a uniquely selected visible immutable extension
method, for example `fee |> invoice.add`. The flowing value is evaluated once
before the receiver; a method with remaining arguments produces a partial
function, and the body runs only when its arguments are supplied. Resolution
uses the pipe input and available output context while preserving field and
built-in precedence, import visibility, ambiguity diagnostics, and existing
capability, resource and builder restrictions. Async extension calls return tasks
without implicitly awaiting them. Unique untyped standalone immutable extension
values are supported as described above; other untyped method values remain
unsupported. See the
[D# example](../../examples/bare_extension_pipes.ds) and
[implementation plan](implementation/issue-211-plan.md).
[Issue #233](https://github.com/gajo357/dsharplang/issues/233) infers omitted
function returns through bare pipes to the only visible same-name extension on a
known immutable non-collection receiver, when it is synchronous and unary with
a known exact data input and data result. The analysis tracks the input,
receiver and selected extension;
recursive, ambiguous and indirect dependencies remain conservative. Collections,
overloaded extension families, nullable input conversions, staged applications,
callbacks and async extensions are outside this inference slice. See the
[D# example](../../examples/bare_extension_pipe_inference.ds) and
[implementation plan](implementation/issue-233-plan.md).
[Issue #235](https://github.com/gajo357/dsharplang/issues/235) extends that
inference to statically known non-nullable immutable List, Map and Set receivers
when the method name does not collide with a built-in collection operation.
The existing exact-input, unique-target, dependency and lifetime checks remain
in force. See the [D# example](../../examples/collection_extension_pipe_inference.ds)
and [implementation plan](implementation/issue-235-plan.md).
[Issue #237](https://github.com/gajo357/dsharplang/issues/237) extends that
inference to a proven unary async extension with an explicitly declared
immutable data result. An ordinary function can infer and return its `Task`
without implicitly awaiting it. Existing dependency, collection precedence and
task-storage restrictions remain in force. See the
[D# example](../../examples/async_extension_pipe_inference.ds) and
[implementation plan](implementation/issue-237-plan.md).
[Issue #55](https://github.com/gajo357/dsharplang/issues/55) adds non-nested
block comments and contiguous `///` documentation attached to module and function
declarations. Unterminated or nested block comments and unattached documentation
are diagnosed with source spans. Comments do not change execution; comment markers
inside literals remain text. See [the example](../../examples/comments.ds) and
[implementation plan](implementation/issue-55-plan.md). Newline support is
incremental: declaration-header handling is not yet fully checked against DEC-02;
supported record field access accepts a leading dot.
Additional primitives and runtime features remain unsupported.
Instruction reconciliation in #8 does not add language behavior. Issue creation,
approval labels and planning PRs are not implementation evidence; update the matrix
only when the behavior and relevant generated execution/rejection tests pass.

A [bounded diagnostic compatibility proposal](implementation/issue-96-diagnostic-compatibility-decision.md)
records a reviewable AC1 code/category and UTF-16 source-coordinate boundary
for existing diagnostics. It is not effective until reviewed and merged; it
changes no compiler or CLI behavior and does not complete #96 or implement
unsupported policy or HTTP grammar.

A scoped [outbound HTTP operation-result proposal](implementation/issue-80-operation-result-proposal.md)
separates completed responses from adapter failures and owning cancellation.
It remains unadopted until reviewed and merged and changes no runtime or public
resource behavior; the body integration and cancellation provenance limits of
[#247](https://github.com/gajo357/dsharplang/issues/247) remain open.

A scoped [database transaction-outcome proposal](implementation/issue-77-transaction-outcome-proposal.md)
distinguishes confirmed commit, confirmed rollback and unknown outcome from
business results and cleanup. It is unadopted until reviewed and merged, changes
no runtime or public API, and does not complete #77 or #244.

For existing Event and Cron descriptors, cross-file feature coverage checks
mismatched Handle inputs and duplicate event contracts or cron names through
the compiler API and CLI in both source orders, including expected Handle
locations and no output on source rejection. A valid combined descriptor passes
source checking. This evidence does not execute a subscription or schedule,
implement HTTP/policy grammar, or complete #96.

For an incomplete function ending after a supplementary Unicode comment,
feature coverage checks the parser's zero-length EOF span and API/CLI
projection with LF, CRLF and standalone CR, plus valid controls. These examples
do not establish every diagnostic's token choice or complete #96.
Cross-module HTTP descriptor checks also have API/CLI parity coverage for an
unimported qualified binder and a binder whose success type is a different
nominal `Request` from the actor input. Both source orders retain the callback
span and expected Handle declaration; a valid descriptor passes checking.
This is compiler evidence, not HTTP host or Dispatch implementation.

The internal attempt resource scope now rejects simultaneous ownership of the
same explicitly acquired object across distinct scopes in this loaded runtime,
including while its release callback is still running. Focused runtime and
generated-actor tests cover the owning attempt, partial setup and later reuse
after successful release. A failed release still surfaces as a fault; ending
its active reservation does not establish safe provider reuse or quarantine.
This is not production host binding, first-use freshness, protection against
outside disposal, or completion of #56.

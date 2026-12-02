# Proposed application testing boundary for #94

**Status: proposal for review; not adopted or implemented.**
[#94](https://github.com/gajo357/dsharplang/issues/94) asks for a public test
API decision before separate actor/queue and HTTP helpers. This document proposes
what tests should be able to express and what their results mean; it defines no
D# spelling, package, public signature or compatibility promise. The
[plan](issue-94-plan.md) records the scope. #94 remains open. The old issue's
worker/service wording must be read through the [actor handoff](../DSharp_Actor_Runtime_Instructions.md):
business work uses public actor targets and explicit resources.

## Evidence levels

A future API should make its execution boundary visible in setup and results:

1. **Component test.** Run a generated actor attempt with explicitly supplied
   resource substitutes and a recording scoped dispatcher. This can establish
   message handling, local result/fault distinction and calls made to the fake.
   A fake's receipt is a test token, not durable acceptance, and a fake call is
   not evidence that a selected actor or subscriber executed.
2. **Application-host test.** Build a fresh application from explicit recipes,
   replace only named resources at the test composition root, freeze its own
   registry, then drive public actor routes. Use the same startup, ownership,
   dispatcher and execution boundaries as the selected host under test; observe
   acceptance separately from completion. A volatile in-memory store is useful
   for deterministic orchestration, but cannot certify process-restart durability.
3. **Provider conformance.** For persistence, crash recovery, stale-owner or
   retry claims, run the applicable existing scenarios against a real selected
   provider with process boundaries and failure points. Passing the first two
   levels must not imply provider conformance, HTTP authorization or production
   readiness. The child implementation must say which level each helper uses.

These levels are labels for evidence, not proposed overload names or an exemption
from any production rule. #9's internal `ManualClock` and `DeterministicRandom`
are test primitives: the former advances a stored instant and the latter consumes
scripted bounded draws, failing on exhaustion. Neither currently drives a runtime
scheduler or constitutes a public API. Reuse their principles or approved shared
primitives without making the test assembly a production dependency.

## Proposed host and observation contract

A test creates a new isolated host from explicit registration recipes and
replacements before startup. Replacement is explicit and scoped to that host;
unknown, duplicate, wrong-type, late or ambiguous replacement fails before
admission. It must not mutate process-global resources or silently replace
another host's binding. Tests can supply a deterministic clock, scripted
randomness and controllable resource fakes. Clock advancement alone must not be
represented as proof that queued work executed: the selected scheduler must
provide an explicit, bounded way to observe or drive ready work. Barriers signal
specific milestones and permit work to proceed without relying on sleeps.

The host freezes registrations and validates startup through the same boundary
as its selected implementation. Its dispatcher addresses public targets and
explicit subscriptions, including ordered selection and policy constraints;
it must not invoke a private `Handle`, construct a specialization as a public
route, create implicit subscriptions, or install a production bypass. A component
fake may record attempted calls, but must label itself as such and not present a
fabricated receipt as a store commit. Test-only replacement facilities must not
be exposed as a way to bypass authorization, routing, policies or durable
admission in production.

Observations should keep distinct: rejected submission before a body ran;
accepted targeted or publication receipt; normal `Handle` value, `Unit` or
business `Result.Error`; execution fault; explicit cancellation; wait timeout;
and a late result or unknown acceptance outcome when the selected runtime can
report one. The API must not classify business errors as retryable execution
faults or claim cancellation stopped an uncooperative effect. An external
caller, awaited child, detached targeted submission and publication delivery
have different ancestry. Any exposed records must preserve these distinctions
and redact secret values, live resources and unrestricted diagnostic payloads.
Exact types, fault encoding, correlation fields and inspection APIs remain
unadopted and depend on their owners' contracts.

Disposal must finish tracked test work and release host-owned resources; startup
failure must clean up acquired resources. Tests should be able to observe a
cleanup failure without silently losing the primary failure. A bounded shutdown
that expires must report incomplete work rather than pretend tasks or external
effects have stopped. Specific timeout defaults remain undecided.

## Illustrative scenario, not D# syntax

A test configures two application hosts with the same public actor recipe and
different explicit resource substitutes. A controllable barrier holds the first
host's attempt after it reads its own input. The test submits a second input to
the other host and observes its own result independently. It then releases the
first barrier and observes that host's result. Counters on the substitutes show
which resource and invocation each call used; shutdown verifies each acquired
resource was released. A separate scenario uses a scripted failure and clock to
observe a selected runtime's retry and cancellation outcomes. The test must
state whether its clock drives that scheduler and whether its store is volatile.
No example should assert durable retry or restart recovery from the component
fake alone. HTTP helpers later drive the selected public host/binder and explicit
authorization path; they do not substitute a direct actor call for an HTTP test.

## Acceptance and implementation handoff

| #94 criterion | Evidence required in the owning implementation |
| --- | --- |
| Explicit host helpers and replacements | Actor/queue child tests fresh hosts, startup validation, accepted versus completed outcomes and invalid/late/ambiguous replacements. HTTP child separately tests public routing, binding and authorization, including failures. Neither child changes production routing to permit a test shortcut. |
| Deterministic controls and outcomes | Test controlled clock/draw exhaustion and barriers, two isolated hosts, success, business error, execution fault, cancellation, late completion, retry and failed cleanup. Show which work a clock advance drives and bound every wait. |
| Application example | Run a D# application scenario through the selected host with success, failure, retry and cancellation. State its store and fake boundary. Use provider/restart tests for durable claims rather than relabeling a fake as durable. |
| Trusted setup | #10 or its scoped child must first review exact enabled test projects, dependencies, paths and trusted commands, including deliberate failure rejection and a clean run. Preserve compiler-only and background-only builds and existing tests. |

#64 supplies durable claim-to-execution integration and #83 supplies callable
HTTP preprocessing; #58 supplies the application registry. Their implementation
is not implied here. #94's implementation children may be planned separately,
but must check their applicable setup, host, queue and HTTP dependencies and use
reviewed APIs before claiming those acceptance criteria. No child issue is opened
by this proposal, and no runtime behavior or public API is adopted by its merge.

## Decisions to review

Before implementation, decide the public language and package surface, whether
component and application tests share a facade, representation of typed
observations/faults and pending outcomes, the scheduler/clock control interface,
replacement identity and disposal semantics, and which operations are available
only in test builds. Review these against the eventual #58/#64/#83 contracts and
selected providers. Names, signatures, persisted identities, default timeouts,
HTTP adapter shape and packages here are intentionally not fixed. Changes to
existing production contracts or new dependencies require their own owners and
review; a merged proposal does not settle them.

# DSharp

A strongly typed, actor-first language for APIs, events, and background jobs on
.NET.

**Status:** a minimal executable compiler prototype plus language/runtime design.
Implemented compiler features are listed in the [implementation status](docs/features/DSharp_Implementation_Status.md).
Runtime contracts, test seams and bounded store components exist; no production
actor dispatcher or application host is implemented. See the [implementation
status](docs/features/DSharp_Implementation_Status.md) for tested boundaries.
The [actor handoff](docs/features/DSharp_Actor_Runtime_Instructions.md) defines the planned cutover. The [pipes and logging specification](docs/features/DSharp_Pipes_and_Logging.md)
adds future targets, not implemented runtime behavior. DSharp is the working
name; final language naming remains open.

## Why this language exists

Backend applications combine request handling, background work, external APIs,
storage, authentication, and recovery. The difficult questions often sit between
those parts: who owns state, when work is durable, how failures reach callers,
and what happens when a process stops halfway through an operation.

DSharp aims to make those boundaries explicit. Immutable typed data describes
what crosses them. Isolated actor invocations own their state. Typed pipelines
connect operations, while application code declares dependencies and enables
handlers. Durable execution provides retries and recovery with explicit limits.

The purpose is to make backend behavior easier to understand and check before
deployment while retaining access to the .NET ecosystem. Types do not eliminate
runtime failures, and retries do not undo external effects.

## Inspirations

- **Actor-style isolation:** actors communicate through the dispatcher and typed messages instead of accessing one another's private state. The default is a
  fresh invocation per trigger; persistent actors remain an open design.
- **Immutable data and typed functional composition:** records, unions,
  exhaustive matching, and typed results make data flow and alternatives
  explicit. Composition and interfaces replace implementation inheritance.
- **Oban-inspired durable jobs:** queues provide bounded concurrency, retries,
  scheduling, and retained failures. Events and cron reuse this machinery.
- **The .NET ecosystem:** managed execution and garbage collection provide the
  platform foundation. Compatible C# and F# NuGet libraries are an interop goal,
  requiring explicit compiler/build support and safe boundaries.

The design does not promise BEAM-style per-actor garbage collection or execution
preemption on .NET. The compiler generates C# using the pinned .NET SDK.
Akka.NET remains a possible runtime direction, not an adopted dependency.

## Purpose and scope

DSharp targets backend APIs, integrations, event consumers, and reliable
background processing. An application may run HTTP endpoints, workers, or both.
Optional first-party packages provide HTTP, WebSockets, queues, events,
scheduling, configuration, secrets, and runtime storage.

Application wiring is strongly typed code. Handlers declare triggers and the
application explicitly registers the handlers it enables. Installing a package
does not discover handlers or start services. Configuration values may still
come from JSON and environment variables; YAML is not the selected application
wiring model. Infrastructure provisioning is a separate possible capability.

## A request and its follow-up work

This is a conceptual flow, **not DSharp syntax**:

```text
application explicitly registers CreateOrder and SendReceipt

POST /orders
  -> authenticate request
  -> check permission
  -> decode body while preserving identity context
  -> invoke CreateOrder with typed input and explicit dependencies
  -> return a typed response or map a typed failure to HTTP

durable receipt submission
  -> store a typed immutable payload
  -> run SendReceipt in a fresh invocation when eligible
  -> complete, retry, reject, or reschedule
```

Request/reply waits for an invocation outcome. Durable submission records work
for later execution. Event publication fans out to independent subscription
deliveries. These operations have different completion guarantees. Durable work
is at least once: handlers must make external effects idempotent. Coordinating a
business change and publication across separate databases requires an explicit
outbox or equivalent mechanism.

## Documentation

| Document | Contents |
| --- | --- |
| [Architecture and implementation](docs/ARCHITECTURE.md) | Components, interactions, ownership, persistence, and implementation stages. |
| [Type system and syntax](docs/LANGUAGE.md) | Established type semantics, syntax boundaries, and unresolved rules. |
| [Feature specification v0.2](docs/design/FEATURES.md) | Preserved source specification dated 10 November 2026. |
| [Documentation tasks](docs/TASKS.md) | Task breakdown, review evidence, and follow-up decisions. |
| [Implementation sequence](docs/features/implementation/DSharp_Implementation_Sequence.md) | Codex web task order, dependency gates, per-issue plans and PRs. |
| [Prepared task queue](docs/features/implementation/DSharp_Task_Queue.md) | Prompts for the 94 existing implementation/design/setup issues. |
| [AI development workflows](docs/AI_WORKFLOWS.md) | Codex web entry point and optional API-backed GitHub coordinator. |

The feature specification is the baseline. Provisional choices and open decisions
are labeled; examples do not finalize grammar.

## Implementation status

Install the exact SDK in `global.json` (.NET 11.0.100), plus Node 24+,
Git and unzip. Run:

```bash
bash .github/ai/bootstrap.sh
bash .github/ai/verify.sh
bash scripts/verify-compiler.sh
dotnet run --project src/DSharp.Cli -- check examples/answer.ds
dotnet run --project src/DSharp.Cli -- compile examples/answer.ds artifacts/demo
```

`compile` emits readable C#, pins the child SDK and builds a .NET library with
`dotnet build`. Its accessible `DSharp.Generated.Demo.answer()` returns 42.
`check` performs D# checks without invoking the C# compiler. Both commands exit
nonzero on failure. CLI spellings, `.ds` and generated CLR names are provisional.
See [bootstrap scope and evidence](docs/COMPILER_BOOTSTRAP.md) for the original
baseline and [implementation status](docs/features/DSharp_Implementation_Status.md)
for the current tested subset. Compiler verification requires nonzero passing
test discovery and preserves TRX reports.

For Codex web, follow the [implementation sequence](docs/features/implementation/DSharp_Implementation_Sequence.md):
one issue, dedicated branch, implementation plan and draft PR. The sequence's
original starting order included the instruction reconciliation in
[#8](https://github.com/gajo357/dsharplang/issues/8) and immutable locals in
[#7](https://github.com/gajo357/dsharplang/issues/7); #7 is implemented. Check
current issue/PR state and merged prerequisites before choosing work; do not
restart completed work. The user reviews and merges before dependent work advances.

The optional API-backed GitHub coordinator is already present and requires its
own repository App/API settings; see [AI workflows](docs/AI_WORKFLOWS.md). Those
settings are not prerequisites for a Codex web task. Compiler tests do not
demonstrate agent isolation or queue durability.

## License

See [LICENSE](LICENSE).

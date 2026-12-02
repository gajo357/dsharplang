# Proposed LogEvent and structured-field boundary for #131

**Status: proposal for review, not adopted or implemented.**
[#131](https://github.com/gajo357/dsharplang/issues/131) asks for a minimal
LogEvent/LogOutputError schema and named-field lowering. This document offers a
concrete semantic candidate and evidence map, not D# syntax, public type names,
wire encoding, signatures or an implementation. The [plan](issue-131-plan.md)
records this slice; #131 remains open. The [pipes and logging target](../DSharp_Pipes_and_Logging.md#7-caller-api-and-templates)
is the requested behavior, not evidence that Logger exists in the current runtime.

## Existing target and ownership

The target specifies a host-scoped Logger, synchronous eager capture, a
nonwaiting submission attempt and no durable receipt. Its template is a literal
or constant; the two required level/template arguments form a complete call,
with a checked named-field tail rather than general variadic partial application.
Placeholder/escape rules, scope precedence, immutable event snapshots, finite
number and size/depth limits, and distinct runtime metadata are already described
in that target. This proposal does not change those rules.

#131 owns the event, checked lowering and caller scope. #132 owns Logger's bounded
mailbox, output and retry lifecycle; #91 owns instrumentation, #133/#134 optional
database retention/search, and #10 the applicable setup. #78 owns codec and
Option wire decisions; #79 owns standard time/identity/binary values; #45 owns
resource lifetime enforcement. Their unmerged implementations and decisions are
not supplied by this proposal. In particular, a logging field model cannot
silently adopt an `Option` encoding or promise a production JSON codec.

## Candidate immutable field model

For review, model each event field as a name plus one immutable value. The
candidate recursive value alternatives are: explicit null, boolean, string,
finite integer, finite decimal or binary floating-point number, ordered list of
values, and string-keyed map of values. A field absent from the collection is
not the same as a present field whose value is null. Exact numeric type tags,
string/key comparison, map ordering and public representation require a decision;
the implementation must not silently coerce large integers or decimal values
through a binary floating-point intermediate. JSON output must retain numbers as
numbers and preserve the target's precision; a narrower provider must validate
and document its limits. This proposal does not define canonical durable message
identity or schema equality.

The value graph is an owned immutable snapshot: copy mutable foreign buffers or
containers at a supported boundary, and do not retain a live builder, resource,
service, closure, task, exception object or mutable foreign reference. Records,
unions and `Option` need explicit field selection/mapping; `None` must not be
silently converted to null. Standard UUID/time text encoding depends on #79. The
candidate does not choose an automatic Bytes representation. Cycles or unsupported
values must not be smuggled through a generic object/`ToString` fallback. The
precise conversion and rejection interface remains unadopted.

A candidate event contains a version, stable event ID, UTC capture time, level,
originating source category, original template, rendered message, immutable user
fields and separately typed runtime context. Runtime metadata cannot be overridden
by a user field of the same spelling. Missing context is omitted; explicitly
present null user data remains present. Event identity and field values stay the
same across output retries. A provider's eventual storage envelope and #91's
instrumentation mapping must preserve these distinctions without making Logger a
business queue or a durable audit facility.

## Capture, checking and scope

The compiler must validate a constant template and named fields against each
other: `{name}` refers to an explicitly supplied event field, `{{` and `}}` are
literal braces, repeated placeholders are allowed, duplicate named fields are
errors and extra fields are allowed. A hidden scope field cannot satisfy a
placeholder. Interpolated strings must be diagnosed as structured templates
with guidance, not parsed as if their original expression structure survived.
Format specifiers and arbitrary placeholder expressions remain out of scope.
Exact diagnostic codes, spans and a concrete lowering type are proposed by the
implementation, with new tests and no general named-variadic syntax change.

Evaluate the level, template and supplied expressions exactly once in source
order even if filtering disables the event. Do not reevaluate a repeated
placeholder while rendering. An expression that throws is an ordinary expression
fault. After successful expression evaluation, non-finite floats, excessive
size/depth or an invalid event must produce a drop and independent diagnostic,
not a Logger-thrown business exception. The target's initial limits are 64 KiB
encoded and depth 16; the owning implementation must specify exactly where and
how it measures these without pretending an unselected codec is already frozen.
`isEnabled` remains an explicit caller guard for expensive evaluation.

A scope is a host/invocation-local immutable context chain owned by `using`;
dispose on normal return, early return, `?`, fault and cancellation. Snapshot
outer fields, then inner fields, then event fields so the most specific wins.
Snapshot at submission: later scope disposal cannot change buffered events.
Context transfer across queue/HTTP boundaries is explicit and limited to
configured fields under #91; a live scope or secret is not persisted. Concurrent
hosts/invocations must not see one another's context. No scope may escape its
owning lifetime or become authorization evidence.

## Output error candidate and example

For review, distinguish a retryable delivery failure from a permanent rejection,
with safe diagnostic code/message information; #132 owns attempts, deadlines,
late writes, per-output isolation and independent failure reporting. A foreign
exception caught at an output boundary is an output fault, not a business
`Result.Error` and not a reason to recursively log through the failed output.
Exact representation, redaction, provider-specific error details and interface
spelling remain unadopted. Whole-batch acceptance and no implicit partial
acknowledgement follow the target, not a new exactly-once promise.

Illustratively, a template `Invoice {id} total {total}` with fields `id` and
`total`, plus `note` explicitly null, produces one captured event retaining the
original template, one rendered message and typed field values; no `missing`
field appears. Repeating `{id}` in the template still evaluates its expression
once. This example is not executable D# or a selected wire format.

## Acceptance-to-evidence handoff

| #131 criterion | Evidence required before implementation is claimed |
| --- | --- |
| Named templates and eager capture | Compile positive/negative literals, constants, escapes, missing/duplicate/extra fields, repeated placeholders and interpolated-template guidance. Execute side-effect counters in source order with filtering enabled and disabled, including zero fields and expression faults. |
| Typed immutable values | Round-trip supported scalar/list/string-map values through the adopted #78 codec, including large integer/decimal precision, explicit null versus absence, size/depth and non-finite rejection. Verify mutation after capture cannot change the snapshot; reject unsupported capabilities, cycles and implicit record/union/Option mapping. |
| Scoped isolation and cleanup | Use two controlled hosts/invocations and nested scopes; check outer/inner/event precedence, immutable snapshot after disposal, awaited flow, no queue scope leak and cleanup on normal/early/`?`/fault/cancellation. Preserve all existing resource tests. |
| Versioned envelope and output boundary | Verify stable event ID across fake output retries, UTC capture/category and distinct metadata/user fields, safe output error classification and nonrecursive diagnostics. #132 separately proves delivery, backpressure and shutdown; provider tests own storage claims. |
| Trusted setup | #10 or its scoped child must approve exact paths, pinned dependencies and commands, including deliberate failure rejection and clean verification. Do not weaken compiler-only or existing trusted tests. |

Before implementation, review the concrete value and error representations,
field/key comparison, numeric fidelity, standard value mapping, limit measurement,
diagnostic shape and public API spelling with #78/#79/#132 owners. The table is a
future test plan, not current evidence. Merging this proposal adopts none of those
choices, implements no Logger or codec, satisfies no implementation gate and does
not close #131.

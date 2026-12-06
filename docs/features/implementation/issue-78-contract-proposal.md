# Proposed typed JSON contract for issue #78

**Status: proposal for review; not adopted or implemented.**
This document does not change language syntax, the public API, logging fields,
actor admission, persisted data, or [DEC-04](DEC-04.md). The current code has
internal provisional codecs and tests; it is not a public D# serializer. Merge
of this proposal alone would not accept a protocol or complete [#78](https://github.com/gajo357/dsharplang/issues/78).
The examples below are proposed logical JSON values, not claims about the exact
bytes emitted today.

## Decision requested

Review the following coherent candidate together, rather than adopting an Option
example in isolation. The main choices are strict versus tolerant readers,
whether absence is distinct from null, and how a durable message identifies an
exact contract and compares a retried request. Those choices affect each other.
The existing internal union, record and collection shapes are evidence for some
building blocks, not a frozen public specification.

## Candidate mapping

The caller supplies an explicit immutable type descriptor. There is no arbitrary
CLR type discovery, polymorphic deserialization, constructor callback, or
serialization of functions, tasks, resources, streams or mutable foreign objects.
The same descriptor governs encoding and decoding; an unsupported type or value
fails explicitly. A collection may recursively contain another eligible value.

| Value | Candidate JSON mapping |
| --- | --- |
| bool, string | JSON boolean or string; require valid Unicode. |
| signed/unsigned integer | JSON number whose integral value fits the declared type; no intermediate binary float. |
| decimal | JSON number accepted only when exactly representable in the declared decimal type. |
| finite binary float | JSON number that the declared float type can represent as finite; reject NaN and infinity. |
| nullable `T?` | JSON `null` or the mapping for a non-null `T`. |
| list and string-keyed map | JSON array and object; preserve values and reject duplicate map keys. |
| record | JSON object whose declared field names map to their values. |
| tagged union | JSON object with a `case` string and, for a payload case, a `value` member described by that case. |
| `Option<T>` | The tagged union mapping below, explicitly preserving `None`, `Some(null)` and nested options. |

`Unit` needs an explicit decision before it is included. The candidate does not
silently use `null` for it. A separate [scoped Unit decision](issue-78-unit-json-decision.md)
addresses that choice if reviewed and merged, and does not adopt the rest of
this document. Numeric type names, source syntax and the public codec entry point
are outside this proposal.

### Option examples

For `Option<string?>`, the proposed values are:

```json
{"case":"None"}
{"case":"Some","value":null}
{"case":"Some","value":"Ada"}
```

They represent three distinct values. `Some(null)` is rejected when `T` is not
nullable. For `Option<Option<int>>`, `{"case":"None"}`,
`{"case":"Some","value":{"case":"None"}}`, and
`{"case":"Some","value":{"case":"Some","value":42}}` remain distinct.
Unknown tags, duplicate envelope members, an absent required `value`, or a
`value` on a payload-free case fail. The descriptor—not a guessed runtime CLR
type—selects a case and its payload. The internal tagged-union prototype currently
uses record payloads; it does not yet implement this generic Option mapping.

### Record presence and errors

Candidate default: every declared field is required, including a nullable field.
Thus `{"name":null}` is accepted for a required nullable `name`, while `{}`
fails for missing `name`. A separately declared optional-presence field, if a
future public descriptor supports it, may be absent; absence and a present null
remain distinct. This does not invent D# field syntax or equate `Option.None`
with omission. Required non-null fields reject explicit null.

Candidate readers reject unknown fields and duplicate names, rather than dropping
data. An unknown union case also fails. A schema-owned field name may appear in a
structured path; an input-controlled map key, tag or value must not appear in a
diagnostic. Failures report a stable category and path and do not echo payload
text or invoke application constructors. Container errors use a stable index in
input order. The exact public error type and ordering when several members are
invalid need review; parser-invalid JSON may fail before typed validation.

## Contract identity and evolution

For durable use, the candidate requires a stable caller-owned logical contract ID
and explicit version alongside the payload. Neither a CLR assembly-qualified name
nor a shape hash alone identifies a logical contract. A reader must know the exact
ID/version and descriptor before decoding; unknown or incompatible metadata fails
closed. Keep old readers or perform an explicitly selected migration before
retiring an old version. Never silently reinterpret a stored payload as a new
shape. This is a proposal for metadata semantics, not an envelope layout or a
claim that current SQLite admission persists or negotiates those values.

An exact-shape fingerprint may assist mismatch detection, but a hash is not
authentication or proof of semantic equivalence. The existing opt-in internal
fingerprint and caller namespace do not establish an adopted durable identity or
compatibility policy.

DEC-04 requires comparing the **full semantic request** for a reused submission
identity. This candidate does not yet specify canonical equality for map order,
numeric spelling/scale, signed zero, Unicode normalization, omitted fields or
version migrations. Byte equality or a digest alone must not silently accept a
conflict. Until a separately reviewed canonical comparison is defined and tested,
durable retry configurations that require it must fail closed or explicitly
reject unsupported cases. Exact admission, migrations and fencing remain with
their owning runtime issues.

## Alternatives and unresolved choices

1. **Unknown fields:** strict rejection makes descriptor drift visible but limits
   forward compatibility. A tolerant mode would need an explicit extension-data
   policy, retention rules and version-specific tests; silently dropping fields
   cannot be assumed safe for durable retries.
2. **Missing nullable fields:** reject by default as above, or explicitly adopt
   omission-as-null. The latter loses a presence distinction unless the descriptor
   separately preserves it. Decide this before a public API is frozen.
3. **Option representation:** the proposed tagged envelope composes with nested
   options and `Some(null)`. Encoding `None` as JSON null is shorter but cannot
   distinguish it from `Some(null)` without another explicit escape mechanism.
4. **Numeric and canonical policy:** approve the precise D# numeric domains,
   float rounding and signed-zero semantics, decimal scale meaning, and canonical
   comparison separately. Token preservation is not semantic equality.
5. **Identity and limits:** select the public contract-ID namespace, version
   assignment/retention and migration rules, input byte/depth budgets, and the
   supported `Unit` representation. No universal limit or API is chosen here.
6. **Public integration:** choose how compiler-generated descriptors and immutable
   values are constructed without application side effects, then define the
   public error surface. Internal tree snapshots alone do not implement this.

## Acceptance evidence required after a contract is adopted

| Issue acceptance | Required evidence |
| --- | --- |
| AC1 | Execute generated-code round trips for every approved scalar, nullable, record, union and nested collection; prove stable ID/version mismatch and restart behavior where durable messaging uses it. |
| AC2 | Exercise missing versus present null, required fields, duplicate and unknown fields, invalid tags and numeric limits under the adopted policy. |
| AC3 | Round-trip nested immutable data and reject delegates, tasks, resources and mutable foreign objects without invoking user callbacks. |
| AC4 | Assert structured, correctly nested errors do not expose input-controlled secrets or run application constructors. |
| AC5 | Distinguish `None`, `Some(null)`, `Some(value)` and nested options, including malformed envelopes and non-nullable payload rejection. |

Durable admission additionally needs real-provider restart, stale-owner and
atomicity tests in the owning runtime issues. Documentation checks and internal
codec tests alone do not prove public behavior or close #78.

# Scoped Unit JSON representation for #78

**Status: decision for review; effective only if reviewed and merged.** This decision is limited to the logical JSON value used for D# `Unit` and its nullable form. It does not implement a codec or close [#78](https://github.com/gajo357/dsharplang/issues/78), approve the rest of the [typed JSON proposal](issue-78-contract-proposal.md), or complete [#52](https://github.com/gajo357/dsharplang/issues/52). The [plan](issue-78-plan.md) records the scope and verification. No existing API, encoding or persisted data is claimed to change with this document alone.

## Why this decision is needed

[DEC-04](DEC-04.md) permits an immutable declared message or `Unit` as a message root and separately requires durable outcomes and compatible schemas. #52 likewise accepts `Unit` queue roots. The current #78 proposal leaves the Unit representation open. The compiler also supports distinct present and absent `Unit?` values, as exercised by [`NullableTests`](../../../tests/features/NullableTests.cs) and [`GenericNullableAcceptanceTests`](../../../tests/features/GenericNullableAcceptanceTests.cs). A codec that maps both a present Unit and an absent nullable Unit to JSON `null` would erase that distinction.

The existing codec proposal calls for an explicit type descriptor, not guessed CLR types or arbitrary constructors. A descriptor and version identify how a value is interpreted; an empty JSON object by itself cannot identify whether it denotes Unit or an empty record. A consumer must not infer a type from that shape alone. This decision does not adopt the proposed descriptor API, contract-ID scheme, surrounding durable envelope or an empty-record encoding.

## Decision and alternatives

Subject to review and merge, the logical JSON representation of **present `Unit` is the empty JSON object `{}`**. A Unit decoder accepts an object with zero members; it rejects `null`, arrays, scalars and any non-empty object for a non-nullable Unit. Duplicate properties are not an empty object and are rejected. A JSON parser may accept insignificant whitespace around or within the object; this decision does not require byte-for-byte equality with the two characters `{}`.

For a `Unit?` descriptor, JSON `null` denotes the absent value and `{}` denotes present Unit. Both decode to their respective typed values and round-trip distinctly. A non-nullable Unit must not accept `null` as an alternate spelling. The nullable rule here does not define whether a *record field* may be omitted: field presence, missing-versus-null policy and record encoding remain separate #78 decisions.

| Alternative | Consequence |
| --- | --- |
| Use JSON `null` for Unit | Compact, but conflates present Unit with absent `Unit?` under a direct nullable mapping. An extra nullable envelope would be needed to preserve the existing distinction. |
| Use the empty object for Unit | Distinguishes `Unit?` using JSON null without an added Unit-specific tag. It requires a trusted explicit descriptor, and Unit decoding must reject members instead of treating arbitrary objects as Unit. |
| Use a dedicated tagged wrapper | Can distinguish Unit and absence, but adds another wire convention and tag/unknown-member policy before the general union envelope is settled. |

The empty object is chosen only for Unit's own logical value. It is not an implicit default, an omitted payload, an encoding for an empty collection, or permission to deserialize arbitrary CLR objects. Decode according to the supplied expected type and its separately approved schema/version; unsupported or ambiguous descriptor selection fails closed. A transport may place the logical value inside a separately specified envelope, but must not replace or omit it by assumption.

## Boundaries with other decisions

- The existing proposal's tagged Option examples are **not adopted here**. If a later Option contract uses such an envelope, its treatment of `None`, `Some(null)` and `Some(())` must preserve all three distinctions; an implementation must not infer Option encoding merely from this Unit decision.
- Unknown-field handling for records, missing nullable fields, union tags, numeric and Unicode semantics, public error types, size/depth limits and schema evolution remain with #78's broader contract. A strict empty Unit object does not settle those policies for other types.
- This chooses a JSON value, not canonical bytes, semantic retry equality, a hash or authentication. DEC-04's full semantic-request comparison and the ownership of durable admission remain separate. A codec and store must not claim repeat-safety from object spelling or a digest alone.
- No wire implementation, public D# symbol, package, driver, host binding or stored-data migration is selected. Existing internal JSON test components are not evidence of this Unit representation. The exact enabled implementation paths and trusted setup are still required under #78 before implementation.

## Evidence required before implementation or completion

| Concern | Required evidence |
| --- | --- |
| Unit and nullability | Generated-code/codec round trips for `Unit` and `Unit?` prove present Unit `{}` and absent nullable Unit `null` remain distinct. Reject `null` for non-null Unit, non-empty objects, duplicate members, arrays and scalars; accept permitted JSON whitespace without treating it as a new value. |
| Type identity | Check that Unit and an empty record are interpreted through their explicit descriptors, never guessed from `{}`. Reject unknown/incompatible descriptor or version metadata using the eventually adopted contract. |
| Composition | Once the owning contracts exist, test Unit in supported records, unions, collections and Option with nullable and missing cases, without silently selecting any of those representations now. |
| Error and safety behavior | Check structured path-aware failures without echoing untrusted field values, tags or map keys; reject functions, tasks, resources and mutable foreign objects according to #78. Do not execute user constructors. |
| Durable use | Where a store or transport actually supports the contract, prove exact schema/version behavior, semantic-request comparison and applicable restart/stale-owner properties in its owning issue. This decision alone is not such proof. |
| Trusted verification | Use the setup-approved paths and pinned dependencies, preserve existing tests and trusted verifiers, and run the applicable focused, compiler, runtime and exact-head hosted failure/clean checks. |

This scoped choice resolves only which logical JSON value represents Unit if approved. The rest of #78, its setup and actual implementation remain open; no dependent issue becomes complete by merging this decision alone.

# Issue #822 · Retain fenced outcomes for detached SQLite publication deliveries

[Issue #822](https://github.com/gajo357/dsharplang/issues/822) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). The verified base is
`18890c56125c400ba8fdb9e5226b5b5cf14f6f7a` on `origin/main`.

The [DEC-04 publication contract](DEC-04.md#publication-and-detached-delivery)
keeps delivery attempts, values and faults independent of the receipt and of
peer deliveries. #812 materializes each detached pair. #820 supplies a
separate fenced ownership entry, reusing the SQLite lease transitions. This
slice adds the storage operation needed for subsequent actor execution.

## Implementation

1. Add typed completion, normalized fault reporting and exact-owner exit
   reads to the bound publication ownership entry.
2. Reuse the immediate SQLite transaction for the exit and lifecycle update.
   Publication acceptance pins the input contract. The typed codec supplied
   by the trusted caller encodes the detached result and its metadata.
   Continue checking the accepted result contract for targeted completions.
3. Apply the same source gate to the attempt-exit reader that the writer uses.
   Keep execution faults terminal here. Configured delivery retry policy,
   generated actor execution, outcome routing, public APIs, schema changes
   and scheduling stay outside the slice.
4. Add SQLite feature coverage and record the tested behavior.

| Acceptance | Evidence |
| --- | --- |
| One delivery faults and a peer can complete a typed business error | Commit both exits in one real database, reopen and compare the independent dispositions, retained contract, detached ancestry and original publication receipt. |
| Stale or replaced owners and other sources cannot write or read exits | Exercise expired and reclaimed leases and both ownership entry points against actual invocations. |
| An uncertain acknowledgement reconciles the original outcome | Throw after the commit, reopen and read only the original fenced exit. Verify a second finalization cannot overwrite it. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
`node .github/ai/check-docs.mjs .` and `git diff --check`. Record actual
local and hosted results on the draft.

No new language, public result contract or store schema decision is needed.
The executor that selects the typed outcome codec remains a follow-up.

## Results

Pinned bootstrap, documentation validation, locked SQLite restore and
whitespace checks passed. All 11 focused publication and targeted outcome
tests passed, including all three new real SQLite cases. The draft records
the broader verification results.

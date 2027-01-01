# Issue #816 · Connect generated targetless Dispatch to checked SQLite admission

[Issue #816](https://github.com/gajo357/dsharplang/issues/816) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Verified base
`78cacf5b9c8e06bd425935c343a22c5082da4540` on `origin/main`.

Build on the [DEC-03](DEC-03.md#acceptance-attempts-and-isolation) and
[DEC-04](DEC-04.md#publication-and-detached-delivery) decisions. #273 and
#241 supply the existing typed compiler hook and opaque receipt. #810 persists
a publication and its frozen intents, #812 expands retained intents, and #814
admits a typed message through the ready host and its bound store.

## Implementation

1. Add a publication-specific scope to the checked dispatcher. The trusted
   embedding supplies the stable submission ID, local message descriptor,
   and durable typed input codec. The generated dispatcher call must match
   the nominal CLR type and local key. Route the call to the existing checked
   host operation on the runtime's own bound store.
2. Give the existing receipt a host-owned internal publication identity.
   Create it only from a committed or retained record. Surface conflicting
   reuse and uncertain acknowledgement as distinct faults. Keep the
   parameterless receipt constructor for existing embeddings and test doubles.
3. Add core behavior tests and execute a generated D# entry against SQLite.
   Update the implementation status with the exercised boundary.

| Acceptance | Verification |
| --- | --- |
| One scoped publication with a checked type and key | Core tests exercise descriptor mismatch, missing or closed host, and separation from targeted operations. |
| Durable acknowledgement with its own identity | A generated entry admits a flat record. The SQLite test reads back the committed message and frozen recipients, including empty acceptance, with no work executed. |
| Retained identity after acknowledgement loss | A new host on the same file retries the retained input, confirms the same identity, and rejects changed content. |
| Preserve existing ABI and selection | Existing compiler and runtime suites exercise all three dispatcher operations. No new D# callable or CLR interface member is required. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, documentation validation and
`git diff --check`. Record local and hosted evidence on the draft.

The SQLite fixture compiles this input with the pinned CLI. Its emitted C#
uses a fixture-specific CLR namespace to avoid collisions with other tests.

```text
module PublicationDispatch
type Notice { amount: int }
async fn submit(message: Notice) { await Dispatch(message) }
```

## Boundaries

The compiler's existing `Publish` method is the CLR hook for the one-argument
D# `Dispatch`; this does not add a D# `Publish` operation. The embedding
binds the explicit scope without adding a public identity-source or codec
discovery API. Automatic expansion, subscriber claims and execution, retry
policies, and completion of #69 remain separate.

## Results

Pinned bootstrap and CLI compilation of the fixture passed. The two core
publication tests and the real SQLite generated fixture passed with zero
failures or skips. Both focused TRX reports passed discovery checks. The
generated entry preserved the recorded empty publication ID after reopen,
rejected conflicting content, and used the new frozen recipient only for a
fresh publication. No invocation or attempt rows were created. The draft PR
records results from the broader verifiers.

# Issue #240: service fixture cutover

## Scope and plan

Base: `12d4eae1e6f0980646274e20a4243871120362f4`. Issue [#240](https://github.com/gajo357/dsharplang/issues/240) requires an inventory and reviewed case-level replacement map before removing the service model. Prepare an evidence-based first slice for the service-bearing examples and their feature-test entry points. Identify the behavior each case must retain and the replacement category or an unresolved replacement dependency, without modifying existing tests or choosing unadopted provider syntax. The remaining individual inline test cases and their precise replacement designs require follow-up; this slice does not authorize removal or claim the prerequisite replacement forms exist.

1. Inventory the named examples and other service-bearing examples on this base, and identify related inline feature-test evidence without claiming that it executes the example files.
2. Map each example case to retained behavior and a provisional actor, ordinary function, resource, or explicit provider replacement, noting cases whose exact replacement is not available.
3. Record the search and review boundaries and validate file and case references. Run the required bootstrap, documentation and automation checks and record all required compiler/runtime and isolated verification results.

Affected files: this plan, `issue-240-example-migration-map.md` and the implementation status link. No source, examples, tests, dependencies or verifier changes. The issue's inventory criterion maps to the source-case table and feature-test discovery list; its syntax rejection, executed replacements and full test-case map remain future work. Dependencies are the actor handoff and #240's replacement declaration/provider forms; this work does not adopt any form or settle their remaining choices.

Verification commands: `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `node .github/ai/check-docs.mjs .`, and fresh short-snapshot runtime and SQLite checks where available. The full verifier runs in the actual Git checkout. Record container isolation separately from local checks.

## Verification

- `bash .github/ai/bootstrap.sh` passed with the pinned .NET SDK.
- `bash .github/ai/verify.sh` in the actual Git checkout passed documentation (169 files, 394 local links at that point) and all 77 automation tests. It restored dependencies but the isolated compiler container did not start: the pinned MCR image pull returned `Forbidden`. This is not an isolated compiler pass.
- `bash scripts/verify-compiler.sh` in a fresh short snapshot of the unchanged base source passed 18 core tests and all 435 feature tests (248/187 identity-checked complementary partitions); raw guarded reports were 315,594 and 230,814 bytes.
- `bash scripts/verify-runtime.sh` and `bash scripts/verify-sqlite.sh` in that snapshot passed 2 + 393 and 1 + 56 tests respectively; the guarded runtime feature report was 507,294 bytes.
- The built CLI's `dsharp check` succeeded independently on each of the five inventoried examples. The row-to-source/test references and the explicit search limitation were manually checked. Final documentation validation passed 169 files and 395 local links.

These results check the current base and this documentation slice; they do not exercise a replacement provider or prove the remaining cutover acceptance criteria.

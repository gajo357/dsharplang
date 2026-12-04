# Issue #95: business-store outbox coordination

## Plan before design

Base `189e96817f0d9ebbceea91068648a9c666117746`. [#95](https://github.com/gajo357/dsharplang/issues/95) asks for a design-only `OPS-05.md` covering a business database transaction and independently relayed actor submission; it does not authorize a driver, relay implementation, distributed transaction or ORM. The design deliverable is limited to `docs/features/implementation/OPS-05.md`; this required plan records scope and evidence. Keep #95 open. Open bounded driver/relay implementation issues only after a design is adopted, as #95 directs.

The named decisions #14, #16 and #17 and actor handoff #239 are merged. The shared resource boundary required from #77 is reviewed and merged in [#470](https://github.com/gajo357/dsharplang/pull/470); #77 remains open for its provider children. The runtime acceptance and fan-out implementations #61/#69 and the codec/schema work #78 remain open: this design states their required contracts without claiming those capabilities exist today. No owner branch or open PR for #95 was found when dispatched.

Map acceptance to design: (1) one atomic business update plus outbox-intent example, with commit/release before dispatch and distinct rollback/unknown commit/unknown acknowledgement; (2) ownership, immutable semantic submission, stable identity, full-request conflict handling and retention-aware status checks for targeted and publication operations; (3) an explicit crash/recovery matrix and duplicate-attempt/reconciliation test handoff, preserving frozen subscribers and at-least-once effects; (4) application schema ownership, deferred driver/relay and separately scoped implementation handoff. Explain the narrower same-RuntimeStore atomicity separately. Do not select a submission API, wire encoding, retention duration, database driver, lock scheme or exactly-once external-effect guarantee.

Review against #95, DEC-04, DEC-06, DEC-07, #239 and the merged #77 decision. Run `bash .github/ai/bootstrap.sh`, full `bash .github/ai/verify.sh` in the Git checkout, guarded `scripts/verify-compiler.sh`, `scripts/verify-runtime.sh`, `scripts/verify-sqlite.sh` in a fresh short snapshot, the documentation validator and `git diff --check`. Record actual results and isolation limitations. No source, package, existing test or verifier changes.

## Actual verification and design evidence

- Reviewed the outbox example and crash matrix against #95, the merged #77 decision, DEC-04/06/07 and #239. The proposal distinguishes business rollback and unknown commit from unknown runtime acknowledgement, keeps stable semantic identity and deduplication-horizon limits explicit, and separates frozen publication deliveries from subscriber execution. It makes no provider, codec, public API or current runtime implementation claim.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (175 files / 416 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching both design files passed `scripts/verify-compiler.sh` with exit 0: 18 baseline and 454 feature tests (267/187 identity-checked partitions; 340252/231562-byte reports). The test ID set exactly matched the prior 454-test snapshot.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). No source, dependency, existing test or verifier guard changed.

# Issue 96: backend build failure reporting

## Plan before implementation

Base `13e3ca4f1a7e1091a3a666865a40e20fa9969c1a`. Implement the reviewed
[#96](https://github.com/gajo357/dsharplang/issues/96) AC2
[backend-failure decision](issue-96-backend-failure-decision.md): a locationless
`DS0002` and exit 1 when the generated backend cannot start or fails, with
bounded explicit `--show-backend-output` detail. Keep source diagnostics,
`check`, successful build output, existing APIs, generated-file ownership and
unrelated `DS0001` handling. Do not claim atomic outputs, draft recognizers,
policy/HTTP behavior or #96 completion.

Change only the CLI process handling, add new feature coverage, this plan and a
precise status entry. Drain both child streams concurrently; retain at most the
approved 256 KiB per stream when exposing a failure, report truncation and avoid
unbounded in-memory capture. Do not delete unrelated output files. Exercise a
normal valid build, a controlled failed backend and unavailable child, both
stream bounds, explicit output, source error parity/no output and `check` without
backend execution. Preserve every existing feature test and trusted verifier.

The runner concurrently drains both pipes to uniquely created, private,
delete-on-close temporary files. This keeps managed-memory use bounded while
preserving complete successful output; temporary disk use follows child output
until exit. On failure only an explicitly requested 256 KiB excerpt per stream
is replayed, with a truncation marker. The files belong to this operation and
are not created in the output directory.

Run all focused builds, bootstrap, full and compiler verifiers and docs only
from a verified external source-matching archive with external reports. Record
actual evidence and local isolation limitations. Preserve checkout `r/` and the
historical branches; leave one draft for independent review.

## Verification

- Two new focused feature tests passed in a byte-matched external snapshot.
  They cover actual CLI source/backend separation, default and explicit failure
  output, successful output, no backend during `check`, an unrelated output
  file, process-start failure, concurrent stream draining and per-stream 256 KiB
  truncation. Six existing actor/numeric CLI regression cases also passed.
- Bootstrap and docs passed (209 files, 498 local links); all 127 automation
  tests passed in the external snapshot. Full verification and the exact-base
  trusted compiler attempt restored packages but the pinned MCR SDK image pull
  returned `Forbidden` before isolation. Hosted exact-head checks and trusted
  pilots remain required.
- The unchanged compiler verifier passed in the source-matching snapshot:
  18 baseline and 504 feature cases (280/224), all 502 previous identities plus
  the two new tests. Feature reports were 353558 and 274373 bytes. No existing
  test, compiler source or trusted verification input changed.

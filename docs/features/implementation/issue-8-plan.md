# Implementation plan: #8 — Reconcile planning documents

## Syntax-reference status and acceptance audit

Base `fafe57129daf1e70c4f5b2aac97886b38f98cd3c`. The syntax reference's
introduction still says the #51 declaration and #13/#14 contract work awaits
review, although those scoped issues have closed; its companion status points
to revision 0.3 while the reference and handoff are revision 0.4. Correct
only those entry-point status statements, preserving illustrative examples,
open #54 registration, unsettled public fault spelling and all provisional
syntax/contract decisions. Do not change language semantics or adopt a public
runtime API.

Audit #8's three criteria against the current handoff: distinguish historical
bootstrap from current evidence and genuinely provisional APIs (AC1/AC3),
verify links to the bootstrap and implemented #7 and compare the coordinator
allowlist and verification commands to actual policy/scripts (AC2). Record
the results without claiming issue completion if a material criterion remains
unmet. Run documentation validation, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`, and record
actual results. No source, existing test, dependency, policy or verifier edit.

### Acceptance audit and verification

- AC1: #102 and merged #400–#402 reconcile the handoff, bootstrap, README and
  introductory architecture/language status. This change corrects the last
  matching stale review note in the syntax-reference introduction. The former
  documentation-only state is explicitly historical; provisional syntax,
  #54 registration and public fault spelling remain open.
- AC2: README links the historical bootstrap and implemented #7; the handoff
  links the actual policy and lists all six current compiler-code allowlist
  globs and the three required commands. The audit compared them directly to
  `.github/ai/policy.json`, AGENTS and the existing scripts.
- AC3: current implementation status distinguishes tested compiler/runtime
  seams from unimplemented production delivery and links the current syntax
  reference without treating draft examples as implemented. No code or public
  contract is changed. These checks complete #8's scoped criteria; the issue
  remains open until this PR is merged and GitHub confirms closure.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (138 files, 317 links) and 66 automation tests; the pinned MCR
  image pull returned `Forbidden` before the offline compiler container ran.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/20`, using the existing hosted
  short-output layout, passed 18 baseline and 416 feature tests across 234- and
  182-case partitions. The unchanged guards accepted the 293,192- and
  220,695-byte feature reports. Hosted exact-head checks remain required.

## Reviewed handoff status notes

Base `40caa974aa35ce2d013e604df8ad0a75bda78916`. README and bootstrap
now distinguish the historical baseline, but the first paragraphs of
`docs/ARCHITECTURE.md` and `docs/LANGUAGE.md` still say the actor declaration
and runtime contract reviews in #51, #13 and #14 are outstanding and call the
entire actor runtime unimplemented. All three issues are closed; #54 registration
remains open. The language introduction also presents the original bootstrap
and revision 0.3 as the current grammar limit. This conflicts with #8 AC1 and
the tested status, and may misdirect new contributors.

Update only those introductory status notes and the matching handoff sentence
in `docs/features/DSharp_Implementation_Instructions.md`. Link the actual
closed contracts, open registration and current implementation status; retain
the conceptual nature of old examples and distinguish tested runtime seams
from unimplemented production delivery. Do not change architecture decisions,
adopt new syntax, alter policy or claim that a closed design issue implements
its runtime. Verify issue states and current sources, run documentation
validation plus `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`, then record actual results. Preserve the
existing #7 and compiler-code allowlist/command links required by AC2. Keep #8
open until its full acceptance is independently assessed.

### Verification

- GitHub confirms #13, #14 and #51 are closed and #54 remains open. The
  merged #13 plan keeps exact public fault spelling subject to review; the
  implementation status describes the tested dispatcher interface and bounded
  store seams without claiming production delivery. Only the introductory
  status notes changed; the conceptual architecture and language details did
  not adopt new contracts. Existing #7 and coordinator policy/command links
  remain in the handoff.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (138 files, 317 links) and all 66 automation tests; its pinned
  MCR image pull returned `Forbidden` before the offline compiler container ran.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/19`, using the existing hosted
  short-output layout, passed 18 baseline and 416 feature tests across 234- and
  182-case partitions. The unchanged guards accepted the 293,192- and
  220,695-byte feature reports. Hosted exact-head checks remain required.

## Current startup order and status table

Base `0718ffaaccd81abd7db83971aaa02ba1608ed72a`. The previous handoff
correction distinguished the original bootstrap from later work, but README
still directs new Codex web tasks to start #7 even though #7 is closed and its
immutable locals are implemented. It also points to the historical bootstrap
as the current exact subset. The current status table says all runtime work is
unimplemented and calls the checked dispatcher interface absent, conflicting
with its own tested seam descriptions. These contradictions affect the #8
onboarding acceptance directly.

Update README to retain the historical #8/#7 links without suggesting completed
work be restarted, and point to the current status for the tested subset. Clarify
the status table's dispatcher and runtime rows without claiming production
dispatch, durability, interop or host behavior. Preserve plans, policy, source,
tests and provisional decisions. Verify #7 is closed, compare wording to the
existing runtime and compiler evidence, run documentation validation,
`bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`, and record results. This is a bounded #8
documentation follow-on; leave #8 open until its full acceptance is assessed.

### Verification

- GitHub confirms #7 is closed, and the current implementation status records
  immutable locals, a typed dispatcher interface and bounded runtime store
  seams. README retains the historical #8/#7 links but no longer asks a new
  contributor to restart #7. The status table does not claim production
  dispatcher, durable worker/queue delivery, interop or language-server support.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (138 files, 316 links) and all 66 automation tests; its pinned
  MCR image pull returned `Forbidden` before the offline compiler container ran.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/18`, using the existing
  hosted short-output layout, passed 18 baseline and 416 feature tests across
  234- and 182-case partitions. The unchanged guards accepted the 293,192- and
  220,695-byte feature reports. Hosted exact-head checks remain required.

## Current bootstrap handoff correction

Base `93599a0c155be07c12e763126829d9c00761c7b0`. The original #8 handoff
landed in #102, but `docs/COMPILER_BOOTSTRAP.md` still describes its historical
literal-only grammar and deferred features as current behavior and says no
runtime project has a NuGet dependency. `README.md` similarly says no actor
runtime exists, without distinguishing the tested runtime seam from the absent
production dispatcher and host. This can misdirect a new contributor. The
checked implementation status and current project files are the evidence.

Update only those two handoff documents and this plan: mark original bootstrap
grammar, diagnostics and deferred list as historical; link current status and
approved runtime/SQLite setup; distinguish the dependency-free compiler/core
runtime from the pinned optional SQLite package; and distinguish tested runtime
seams from production actor delivery. Preserve all historical acceptance evidence,
commands, provisional choices and policy. AC1/AC3 map to inspection against
current source and status; AC2 retains the implemented bootstrap, #7 and current
optional coordinator policy/commands already linked by the handoff. No code,
dependency, verifier, policy or architecture decision changes. Run bootstrap,
full verifier, compiler verification, documentation validation and diff checks;
record actual results. #8 remains open unless all of its current acceptance is
independently verified.

### Verification

- Compared the handoff to the implementation status, core project package
  references and optional SQLite setup: the literal-only grammar is historical,
  the compiler/core runtime have no package references, and the optional
  SQLite project pins `Microsoft.Data.Sqlite` 11.0.0. The typed dispatcher
  interface and bounded stores are tested, while production dispatcher and
  application hosting remain unimplemented. #7 and #9 are closed; #10 remains
  open for other optional setup. The existing handoff retains #7, coordinator
  allowlist and command links. No implementation or policy changed.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (138 files, 315 links) and 66 automation tests; the pinned MCR
  image pull returned `Forbidden` before the offline compiler container ran.
  A final standalone documentation validation also passed after wording edits.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/17`, using the existing
  hosted short-output layout, passed 18 baseline and 416 feature tests across
  234- and 182-case partitions. The unchanged per-report size guard accepted
  the 293,192- and 220,695-byte feature reports. Hosted exact-head checks remain
  required.

## Scope and baseline

Issue: https://github.com/gajo357/dsharplang/issues/8

Base: `567fbf1c88d8a329339f1e11a92e4ee71bf90e03` on main.
No open PRs were returned by the repository search at task start. The executable
bootstrap and compiler-code automation are present; immutable locals (#7) are not
reported implemented. This task is documentation and instruction reconciliation,
not compiler implementation or a workflow-permission change.

Follow [the implementation sequence](DSharp_Implementation_Sequence.md), phase P00.

## Expected behavior

A contributor can start a scoped Codex web task without configuring the earlier
API-backed coordinator, find the existing compiler commands and actual scope,
and produce one plan and draft PR. Provisional APIs remain provisional.

## Implementation steps

1. Record this plan before changing repository guidance.
2. Reconcile AGENTS.md and the old handoff with the implemented bootstrap and
   Codex web lifecycle; retain the selected language requirements.
3. Link the sequence/task queue from README and distinguish the optional
   coordinator in AI_WORKFLOWS.md without changing its policy or executable files.
4. Correct stale bootstrap/hand-off status text; keep #7 and runtime work pending.
5. Run existing checks, record actual results, inspect the final diff and publish
   one draft PR. Do not merge or start #7.

## Files and interfaces

Allowed documentation changes for this task:

- `AGENTS.md`
- `README.md`
- `docs/AI_WORKFLOWS.md`
- `docs/COMPILER_BOOTSTRAP.md`
- `docs/features/DSharp_Implementation_Instructions.md`
- `docs/features/DSharp_Syntax_Reference.md` (status introduction only)
- `docs/features/DSharp_Implementation_Status.md`
- `docs/features/implementation/issue-8-plan.md`

No dependencies, compiler/runtime code, tests, workflow sources/locks, policy,
trusted verifiers, architecture or language baseline changes.

## Acceptance evidence

| Criterion | Evidence |
| --- | --- |
| AC1 | AGENTS, README, handoff and bootstrap distinguish existing C#/.NET implementation from provisional future APIs; optional coordinator has its own documented scope. |
| AC2 | Handoff links bootstrap and #7, lists current policy globs and exact verification commands. |
| AC3 | Status preserves literal-function-only implementation; #7 remains pending and sequence completion requires tested behavior. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Run `git diff --check` and inspect changed paths.
This task does not modify infrastructure, so no deliberate verifier failure is
introduced; existing automation regression tests exercise rejection behavior.

## Decisions and blockers

C# compiler, generated C#, .NET SDK 10.0.100, managed execution and JavaScript
validation are existing choices. Runtime contracts and remaining draft grammar
are not adopted by this PR. Explicit setup issues may propose narrowly scoped
infrastructure/dependency changes through reviewed PRs; ordinary feature tasks
cannot assume that authority. Coordinator policy continues to apply unchanged
when that workflow is selected.

## Progress and deviations

- Baseline inspected; plan written before edits.
- Reconciled all seven guidance/status files; preserved the selected language
  requirements and linked the historical handoff in Git history.
- Installed the existing pinned .NET SDK 10.0.100 into a local workspace directory
  because it was absent from the execution environment; no repository dependency
  or pin changed. Used workspace-local npm, NuGet and CLI caches.
- Bootstrap passed with the pinned SDK on PATH.
- Documentation validator passed: 14 documents, 47 local links.
- Automation regression tests passed: 18/18, no skips. These include build-failure,
  zero-test, stale-verification and forbidden-edit rejection coverage.
- Compiler script passed: locked restore, Release build with zero warnings/errors,
  18/18 real compiler/generated-code tests and strict TRX validation, no skips.
- Full verifier reached its offline container stage but could not pull the pinned
  mcr.microsoft.com/dotnet/sdk image: Docker reported download failed after six
  attempts, Forbidden. Full verifier is blocked, not passed; no image override,
  harness edit or weaker replacement was used.
- git diff --check passed. All changed paths are the eight planned Markdown files;
  no source, test, dependency, workflow or policy files changed.

Commands used with local tooling/cache selectors:

```bash
export PATH="/workspace/work/dotnet:$PATH"
export DOTNET_ROOT=/workspace/work/dotnet
export DOTNET_CLI_HOME=/workspace/work/dotnet-cli
export npm_config_cache=/workspace/work/npm-cache
bash .github/ai/bootstrap.sh
NUGET_PACKAGES=/workspace/work/nuget-packages bash scripts/verify-compiler.sh
AI_REPORT_DIR=/workspace/work/issue8-verification bash .github/ai/verify.sh
node .github/ai/check-docs.mjs .
git diff --check
```

The full verifier must pass in CI or an environment that can pull its pinned
image before this PR is treated as fully verified.

## PR

Draft PR: https://github.com/gajo357/dsharplang/pull/102

The full verifier is blocked locally as recorded above. The user reviews and
merges after required checks pass, before the next dependent task.

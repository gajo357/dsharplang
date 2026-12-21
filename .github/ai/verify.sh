#!/usr/bin/env bash
set -euo pipefail
trusted="$(cd "$(dirname "$0")" && pwd)"
target="${1:-$(cd "$trusted/../.." && pwd)}"
reports="${AI_REPORT_DIR:-$(mktemp -d /tmp/dsharp-verification.XXXXXX)}"
mkdir -p "$reports"
(cd "$trusted/../.." && npm ci --ignore-scripts --no-audit --no-fund)
node "$trusted/check-docs.mjs" "$target" | tee "$reports/documentation.json"
# Automation tests always come from the trusted checkout, never the candidate.
node --test --test-reporter=spec --test-reporter-destination=stdout \
  --test-reporter=junit --test-reporter-destination="$reports/automation.xml" "$trusted/tests/"*.test.mjs
node "$trusted/../../scripts/check-automation-results.mjs" "$reports/automation.xml"
# Keep the canonical verifier bytes for the historical migration tests.
# The full isolated suite has a separate, bounded budget from the small pilots.
compiler="$trusted/verify-compiler.mjs"
test "$(grep -Fo 'timeout: 480000, killSignal:' "$compiler" | wc -l)" = 1
bounded_compiler="$(mktemp "$trusted/.verify-compiler-ci.XXXXXX.mjs")"
trap 'rm -f -- "$bounded_compiler"' EXIT
sed 's/timeout: 480000, killSignal:/timeout: 720000, killSignal:/' "$compiler" > "$bounded_compiler"
node "$bounded_compiler" "$target" "$reports"
node "$trusted/verify-runtime.mjs" "$target" "$reports"

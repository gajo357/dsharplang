#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
reports="${COMPILER_REPORT_DIR:-$PWD/artifacts/compiler}"
mkdir -p "$reports"
node -e 'if (Number(process.versions.node.split(".")[0]) < 24) throw Error("Node 24+ required")'
npm ci --ignore-scripts --no-audit --no-fund
rm -f "$reports/compiler.trx" "$reports/features.trx" "$reports/features-first.trx"
test "$(dotnet --version)" = 11.0.100
dotnet restore DSharp.slnx --locked-mode
dotnet build DSharp.slnx --no-restore --configuration Release
dotnet test tests/DSharp.Compiler.Tests --no-build --no-restore --configuration Release --logger 'trx;LogFileName=compiler.trx' --results-directory "$reports"
node scripts/check-test-results.mjs "$reports/compiler.trx"

if node --input-type=module -e 'import { files } from "./scripts/validation.mjs"; process.exit(files("tests/features").some(p => p.endsWith(".cs")) ? 0 : 1)'; then
  # Complementary filters cover the entire discovered feature suite while
  # keeping each raw TRX inside the unchanged report size guard.
  first_filter='' other_filter=''
  for prefix in {A..M}; do
    first_filter="${first_filter:+$first_filter|}FullyQualifiedName~DSharp.Tests.$prefix"
    other_filter="${other_filter:+$other_filter&}FullyQualifiedName!~DSharp.Tests.$prefix"
  done
  dotnet test tests/DSharp.Compiler.Tests --no-restore --configuration Release -p:DSharpTestGroup=Features --filter "$first_filter" --logger 'trx;LogFileName=features-first.trx' --results-directory "$reports"
  dotnet test tests/DSharp.Compiler.Tests --no-build --no-restore --configuration Release -p:DSharpTestGroup=Features --filter "$other_filter" --logger 'trx;LogFileName=features.trx' --results-directory "$reports"
  node scripts/check-test-partitions.mjs "$reports/features-first.trx" "$reports/features.trx"
fi

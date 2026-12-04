#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
reports="${HTTP_REPORT_DIR:-$PWD/artifacts/http}"
mkdir -p "$reports"
node -e 'if (Number(process.versions.node.split(".")[0]) < 24) throw Error("Node 24+ required")'
npm ci --ignore-scripts --no-audit --no-fund
rm -f "$reports/http-baseline.trx" "$reports/http-features.trx"
test "$(dotnet --version)" = 11.0.100
project="tests/DSharp.Runtime.Http.Tests/DSharp.Runtime.Http.Tests.csproj"
dotnet restore "$project" --locked-mode
if grep -q '"Microsoft.AspNetCore.App"' tests/http-hosts/Generic/obj/project.assets.json; then
  echo 'Generic host unexpectedly references ASP.NET' >&2
  exit 1
fi
dotnet build "$project" --no-restore --configuration Release
dotnet test "$project" --no-build --no-restore --configuration Release --logger 'trx;LogFileName=http-baseline.trx' --results-directory "$reports"
for report in http-baseline; do
  test -f "$reports/$report.trx" && test ! -L "$reports/$report.trx" && test "$(stat -c %s "$reports/$report.trx")" -le 512000
  node --input-type=module -e 'import { compilerResults } from "./scripts/validation.mjs"; console.log(JSON.stringify({ ...compilerResults(process.argv[1]), suite: process.argv[2] }))' "$reports/$report.trx" "$report"
done
dotnet test "$project" --no-restore --configuration Release -p:DSharpTestGroup=HttpFeatures --logger 'trx;LogFileName=http-features.trx' --results-directory "$reports"
test -f "$reports/http-features.trx" && test ! -L "$reports/http-features.trx" && test "$(stat -c %s "$reports/http-features.trx")" -le 512000
node --input-type=module -e 'import { compilerResults } from "./scripts/validation.mjs"; console.log(JSON.stringify({ ...compilerResults(process.argv[1]), suite: "http-features" }))' "$reports/http-features.trx"

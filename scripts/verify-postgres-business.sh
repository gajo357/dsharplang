#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
reports="${POSTGRES_BUSINESS_REPORT_DIR:-$PWD/artifacts/postgres-business}"
mkdir -p "$reports"
test -n "${DSHARP_POSTGRES_TEST_CONNECTION:-}" || { echo 'Controlled PostgreSQL test connection required.' >&2; exit 1; }
node -e 'if (Number(process.versions.node.split(".")[0]) < 24) throw Error("Node 24+ required")'
npm ci --ignore-scripts --no-audit --no-fund
rm -f "$reports/postgres-business-baseline.trx" "$reports/postgres-business-features.trx"
test "$(dotnet --version)" = 11.0.100
project="tests/DSharp.Business.Postgres.Tests/DSharp.Business.Postgres.Tests.csproj"
dotnet restore "$project" --locked-mode
dotnet build "$project" --no-restore --configuration Release
dotnet test "$project" --no-build --no-restore --configuration Release --logger 'trx;LogFileName=postgres-business-baseline.trx' --results-directory "$reports"
test -f "$reports/postgres-business-baseline.trx" && test ! -L "$reports/postgres-business-baseline.trx" && test "$(stat -c %s "$reports/postgres-business-baseline.trx")" -le 512000
node --input-type=module -e 'import { compilerResults } from "./scripts/validation.mjs"; console.log(JSON.stringify({ ...compilerResults(process.argv[1]), suite: "postgres-business-baseline" }))' "$reports/postgres-business-baseline.trx"
dotnet test "$project" --no-restore --configuration Release -p:DSharpTestGroup=PostgresBusinessFeatures --logger 'trx;LogFileName=postgres-business-features.trx' --results-directory "$reports"
test -f "$reports/postgres-business-features.trx" && test ! -L "$reports/postgres-business-features.trx" && test "$(stat -c %s "$reports/postgres-business-features.trx")" -le 512000
node --input-type=module -e 'import { compilerResults } from "./scripts/validation.mjs"; console.log(JSON.stringify({ ...compilerResults(process.argv[1]), suite: "postgres-business-features" }))' "$reports/postgres-business-features.trx"

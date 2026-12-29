#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
candidate="${1:-$root}"
reports="${2:-$root/artifacts/interop}"
cache="${AI_NUGET_CACHE:-${NUGET_PACKAGES:-$(dirname "$reports")/interop-test-packages}}"

[[ "$candidate" = /* ]] || candidate="$PWD/$candidate"
[[ "$reports" = /* ]] || reports="$PWD/$reports"
[[ "$cache" = /* ]] || cache="$PWD/$cache"

cd "$root"
test "$(dotnet --version)" = 11.0.100
npm ci --ignore-scripts --no-audit --no-fund
# Only warm the existing trusted test pins. The managed fixture and its
# consumer are restored from private local sources inside the offline verifier.
dotnet restore tests/DSharp.Compiler.Tests/DSharp.Compiler.Tests.csproj --locked-mode --packages "$cache"
node .github/ai/verify-interop.mjs "$root" "$candidate" "$reports" "$cache"

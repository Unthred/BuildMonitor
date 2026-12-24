#!/usr/bin/env bash
# Checks one commit before it reaches main: the whole solution builds without warnings, and every test that can run without
# Windows passes. Tests marked [Trait("Needs", "Windows")] are left out: run them on a Windows PC with `dotnet test`.
# Run on Tower (needs git and Docker only):  bash scripts/ci/run-checks.sh [commit]     Default: HEAD.
# Works on a temporary copy, so the checkout is not touched.
set -euo pipefail

readonly SDK_IMAGE='mcr.microsoft.com/dotnet/sdk:10.0'
readonly TIME_LIMIT_SECONDS=900 # a stuck build or test fails instead of running on

cd "$(git rev-parse --show-toplevel)"
commit="$(git rev-parse --verify "${1:-HEAD}^{commit}")"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
git archive "$commit" | tar -x -C "$work"

in_container() {
  docker run --rm --init --cpus 4 --memory 6g -v "$work:/repo" -w /repo \
    --entrypoint timeout "$SDK_IMAGE" "$TIME_LIMIT_SECONDS" "$@"
}

echo "Checking $commit"
in_container bash -euc '
  dotnet build BuildMonitor.slnx --configuration Release -p:EnableWindowsTargeting=true

  # The desktop runtime does not exist for Linux. The tests that are left do not use it, so they may start without it.
  output=src/BuildMonitor.Tests/bin/Release/net10.0-windows
  perl -0pi -e "s/,\s*\{\s*\"name\": \"Microsoft\.WindowsDesktop\.App\",[^}]*\}//" "$output/BuildMonitor.Tests.runtimeconfig.json"
  dotnet vstest "$output/BuildMonitor.Tests.dll" --TestCaseFilter:"Needs!=Windows" \
    -- RunConfiguration.TreatNoTestsAsError=true
'
echo "PASS: all checks for $commit. Not run: the tests that need Windows."

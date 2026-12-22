#!/usr/bin/env bash
# Builds the client and runs every test that does not need KSP. The test projects run at the same time.
# Usage: Scripts/check.sh [--fast]   --fast skips HeadlessTest (a real server with bot clients).
set -uo pipefail
cd "$(dirname "$0")/.."
export PATH="$HOME/.dotnet:$PATH"

projects=(LmpCommonTest ServerTest LmpMasterServerTest)
[ "${1:-}" = "--fast" ] || projects+=(HeadlessTest)
logs="$PWD/TestResults/check"
mkdir -p "$logs"
frameworks="$PWD/External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"

run() {
    local name=$1; shift
    if "$@" > "$logs/$name.log" 2>&1; then
        echo "ok    $name  $(grep -ohE 'Passed: +[0-9]+' "$logs/$name.log" | head -1)"
    else
        echo "FAIL  $name  ($logs/$name.log)"
        grep -E 'error |Failed ' "$logs/$name.log" | sort -u | head -20 || true
        tail -5 "$logs/$name.log"
        return 1
    fi
}

failed=0
run LmpClient dotnet build LmpClient/LmpClient.csproj -c Release -v q -nologo \
    -p:SkipKspRuntime=true "-p:TargetFrameworkRootPath=$frameworks" || failed=1
for project in "${projects[@]}"; do
    run "$project.build" dotnet build "$project/$project.csproj" -c Release -v q -nologo || failed=1
done
[ $failed -eq 0 ] || exit 1

pids=()
for project in "${projects[@]}"; do
    run "$project" dotnet test "$project/$project.csproj" -c Release --no-build -v q -nologo & pids+=($!)
done
for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
exit $failed

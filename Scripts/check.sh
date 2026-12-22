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
        echo "ok    $name  $(grep -aoiE '(Passed|Skipped): +[0-9]+' "$logs/$name.log" | xargs)"
    else
        echo "FAIL  $name  ($logs/$name.log)"
        grep -aE 'error |^ +Failed ' -A 8 "$logs/$name.log" | head -40 || true
        tail -5 "$logs/$name.log"
        return 1
    fi
}

skip_runtime=true
[ -f External/KSPRuntime/System.Data.dll ] && skip_runtime=false

failed=0
run LmpClient dotnet build LmpClient/LmpClient.csproj -c Release -v q -nologo \
    -p:SkipKspRuntime=$skip_runtime "-p:TargetFrameworkRootPath=$frameworks" || failed=1
for project in "${projects[@]}"; do
    run "$project.build" dotnet build "$project/$project.csproj" -c Release -v q -nologo || failed=1
done
[ $failed -eq 0 ] || exit 1

pids=()
for project in "${projects[@]}"; do
    run "$project" dotnet test "$project/$project.csproj" -c Release --no-build -v q -nologo \
        --logger "console;verbosity=normal" & pids+=($!)
done
for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
exit $failed

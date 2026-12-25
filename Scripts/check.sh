#!/usr/bin/env bash
# Builds the client and runs every test that does not need KSP. The test projects run at the same time.
# Usage: Scripts/check.sh [--fast]   --fast skips HeadlessTest (a real server with bot clients).
set -uo pipefail
cd "$(dirname "$0")/.."
export PATH="$HOME/.dotnet:$PATH"

# Checkouts on the same machine wait for each other: the tests with a real server run into their time limits on a busy one.
exec 9> "${TMPDIR:-/tmp}/lmp-agencies-check.lock"
command -v flock > /dev/null && flock 9

projects=(LmpCommonTest ServerTest LmpMasterServerTest)
[ "${1:-}" = "--fast" ] || projects+=(HeadlessTest)
logs="$PWD/TestResults/check"
mkdir -p "$logs"
frameworks="$PWD/External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"

run() {
    local name=$1; shift
    if "$@" > "$logs/$name.log" 2>&1 9>&-; then # what dotnet leaves running must not keep the lock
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
files=$(for project in "${projects[@]}"; do printf '%s;' "$PWD/$project/$project.csproj"; done)
run tools python3 tools/test_report.py || failed=1
run Tests.build dotnet build Scripts/tests.proj -v q -nologo "-p:TestProjects=\"$files\"" || failed=1
[ $failed -eq 0 ] || exit 1

pids=()
start() {
    local name=$1 project=$2; shift 2
    # MSTest names the folder for the logs of the servers after the second, and removes it at the end. Two parts must not have the same one.
    run "$name" dotnet test "$project/$project.csproj" -c Release --no-build -v q -nologo --logger "console;verbosity=normal" \
        --results-directory "$logs/$name" "$@" & pids+=($!)
}
for project in "${projects[@]}"; do
    [ "$project" = HeadlessTest ] || start "$project" "$project"
done
if [ "${projects[-1]}" = HeadlessTest ]; then
    # These mostly wait, so three parts run at the same time. The last one is everything that is not in the first two.
    parts=("" "") rest=""
    i=0
    while read -r class; do
        case $((i++ % 6)) in 0|5) part=0 ;; 1|4) part=1 ;; *) continue ;; esac
        parts[part]+="|ClassName=HeadlessTest.$class"
        rest+="&ClassName!=HeadlessTest.$class"
    done < <(ls -S HeadlessTest/*Test.cs | xargs -n 1 basename -s .cs)
    start HeadlessTest.1 HeadlessTest --filter "${parts[0]:1}"
    start HeadlessTest.2 HeadlessTest --filter "${parts[1]:1}"
    start HeadlessTest.3 HeadlessTest --filter "${rest:1}"
fi
for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
exit $failed

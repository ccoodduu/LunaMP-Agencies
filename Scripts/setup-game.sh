#!/usr/bin/env bash
# Prepares KSP on Linux without a graphics card, for tools/gametest. Needs root and a clone of the private ksp-test-files
# repository: Scripts/setup-game.sh [clone], by default the folder next to this repository. Safe to run again.
set -euo pipefail
cd "$(dirname "$0")/.."

files=${1:-../ksp-test-files}
root=${KSP_TEST_ROOT:-$HOME/KSP-TestInstalls}
[ -f "$files/unpack.sh" ] || { echo "No clone of ksp-test-files at $files" >&2; exit 1; }

if ! command -v wine > /dev/null; then
    export DEBIAN_FRONTEND=noninteractive
    apt-get update -qq
    apt-get install -y -qq --no-install-recommends wine wine64 zstd \
        xvfb libgl1 libgl1-mesa-dri libglx-mesa0 > /dev/null
fi

[ -f "$root/ksp/KSP_x64.exe" ] || bash "$files/unpack.sh" "$root"
mkdir -p External/KSPRuntime
cp "$root"/KSPRuntime/*.dll External/KSPRuntime/
# Wine 9.0 crashes when TMPDIR is set, as in Claude Code's cloud.
[ -f "$HOME/.wine/system.reg" ] || env -i HOME="$HOME" PATH="$PATH" WINEDEBUG=-all wineboot -i > /dev/null 2>&1
python3 tools/gametest/gametest.py setup

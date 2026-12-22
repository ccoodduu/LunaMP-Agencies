#!/usr/bin/env bash
# Prepares a machine without KSP (Linux, CI, cloud session) to build everything and run the tests.
# Safe to run again: finished steps are skipped.
set -euo pipefail
cd "$(dirname "$0")/.."

KSPLIBS_COMMIT=529db6956a70a9e4fc0591382ff0fe4f55d96010
KSPLIBS_SHA256=144a73888645e4ec62af9cc0354d96a3b175bd694f2f463e5699ca391259b033
NUGET_PACKAGES=(
    CachedQuickLz/1.3.1
    System.Buffers/4.5.1
    System.Memory/4.5.4
    System.Numerics.Vectors/4.5.0
    System.Runtime.CompilerServices.Unsafe/4.5.3
    Microsoft.NETFramework.ReferenceAssemblies.net472/1.0.3
)

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

fetch() { curl -fsSL --retry 4 --retry-delay 2 -o "$2" "$1"; }
extract() { python3 -c 'import sys, zipfile; zipfile.ZipFile(sys.argv[1]).extractall(sys.argv[2])' "$1" "$2"; }

export PATH="$HOME/.dotnet:$PATH"
if ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
    # Claude Code's cloud allows the Ubuntu archive but not the host that dotnet-install.sh downloads from.
    if [ "$(id -u)" = 0 ] && command -v apt-get > /dev/null; then
        apt-get update -qq
        apt-get install -y -qq dotnet-sdk-10.0 > /dev/null
    else
        fetch https://dot.net/v1/dotnet-install.sh "$tmp/dotnet-install.sh"
        bash "$tmp/dotnet-install.sh" --channel 10.0 --install-dir "$HOME/.dotnet"
    fi
fi

if [ ! -f External/KSPLibraries/Assembly-CSharp.dll ]; then
    fetch "https://raw.githubusercontent.com/KSPModdingLibs/KSPLibs/$KSPLIBS_COMMIT/KSP-1.12.5.zip" "$tmp/ksp.zip"
    echo "$KSPLIBS_SHA256  $tmp/ksp.zip" | sha256sum -c --quiet
    extract "$tmp/ksp.zip" "$tmp/ksp"
    cp "$tmp"/ksp/KSP_x64_Data/Managed/*.dll External/KSPLibraries/
fi

for package in "${NUGET_PACKAGES[@]}"; do
    id=${package%/*} version=${package#*/}
    target="External/Nuget/$id.$version"
    [ -d "$target" ] && continue
    lower=$(echo "$id" | tr '[:upper:]' '[:lower:]')
    fetch "https://api.nuget.org/v3-flatcontainer/$lower/$version/$lower.$version.nupkg" "$tmp/package.zip"
    mkdir -p External/Nuget
    extract "$tmp/package.zip" "$tmp/$id"
    mv "$tmp/$id" "$target"
done

echo "Ready. SDK $(dotnet --version)."

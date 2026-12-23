#!/usr/bin/env bash
# Builds the client, server and host zips on Linux, without a release: Artifacts/<tag>/. Needs Scripts/setup-dev.sh and the KSP
# runtime libraries (Scripts/setup-game.sh). The Windows installer and auto-updater are only in Package-AgenciesRelease.ps1.
set -euo pipefail
cd "$(dirname "$0")/.."
export PATH="$HOME/.dotnet:$PATH"

value() { sed -nE "s/.*const (int|string) $1 = \"?([^\";]+)\"?;.*/\2/p" LmpCommon/Agency/AgenciesBuild.cs; }
tag="v$(value UpstreamVersion)-agencies.$(value Number)"
out="Artifacts/$tag"
frameworks="$PWD/External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"
rm -rf "$out" LmpClient/bin/Release # the latter may hold a DLL of another branch
mkdir -p "$out"

dotnet build LmpClient/LmpClient.csproj -c Release -v q -nologo "-p:TargetFrameworkRootPath=$frameworks" > /dev/null
# Every host has another system, so the server needs the .NET 10 runtime there.
dotnet publish Server/Server.csproj -c Release -v q -nologo -o "$out/server/LMPServer" > /dev/null

# The server for a host who starts it from the game: for Windows, with .NET in it. The launcher only looks for .NET.
dotnet publish Server/Server.csproj -c Release -r win-x64 --self-contained -v q -nologo -o "$out/host/LunaMultiplayerServer" > /dev/null
rm "$out/host/LunaMultiplayerServer/StartLunaServer.bat"

mod="$out/client/GameData/LunaMultiplayer"
mkdir -p "$mod"/{Plugins,Button,PartSync}
cp -r External/Dependencies/Harmony/. "$out/client/GameData/"
find LmpClient/bin/Release -maxdepth 1 -type f ! -name '*.pdb' -exec cp {} "$mod/Plugins/" \;
cp LmpClient/Resources/*.png "$mod/Button/"
cp -r LmpClient/Localization/XML "$mod/Localization"
cp -r LmpClient/ModuleStore/XML/. "$mod/PartSync/"
cp -r LmpClient/Resources/Icons LmpClient/Resources/Flags "$mod/"
cp LunaMultiplayer.version "$mod/"
cp LICENSE "$mod/"
cp docs/INSTALL.md "$out/client/"
cp docs/INSTALL.md docs/WEBSITE.md Documentation/Presets.md "$out/server/LMPServer/"
cp docs/INSTALL.md docs/WEBSITE.md Documentation/Presets.md "$out/host/LunaMultiplayerServer/"
cp docs/ALWAYS-ON.md docker-compose.yml "$out/server/"
# In the zip the server is built already, so its image is only the last stage.
sed -n '/^FROM .*runtime/,$p' Dockerfile_Server | sed 's|--from=build /LMPServer|LMPServer|' > "$out/server/Dockerfile_Server"
grep -q '^COPY LMPServer /LMPServer$' "$out/server/Dockerfile_Server"
# Whoever ran the server without Docker before has passwords and a universe in there.
printf 'LMPServer/%s\n' Config Universe RestorePoints Running logs Plugins 'LMP*.txt' > "$out/server/.dockerignore"

# KSP refuses to start with a second Harmony.
[ "$(find "$out/client" -name 0Harmony.dll | wc -l)" = 1 ] && [ -f "$out/client/GameData/000_Harmony/0Harmony.dll" ] ||
    { echo "0Harmony.dll must be in GameData/000_Harmony and nowhere else" >&2; exit 1; }

python3 - "$out" "$tag" <<'PYTHON'
import hashlib, pathlib, shutil, sys
out, tag = pathlib.Path(sys.argv[1]), sys.argv[2]
zips = [pathlib.Path(shutil.make_archive(str(out / f"LunaMultiplayer-Agencies-{name}-{tag}"), "zip", out / name.lower()))
        for name in ("Client", "Server", "Host")]
(out / "SHA256SUMS.txt").write_text("".join(f"{hashlib.sha256(z.read_bytes()).hexdigest()}  {z.name}\n" for z in zips))
for z in zips:
    print(f"{z}  {z.stat().st_size // 1024} KB")
PYTHON

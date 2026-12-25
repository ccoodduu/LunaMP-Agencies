#!/usr/bin/env bash
# Builds everything that a release needs on Linux: the client, server and host zips and their checksums, in Artifacts/<tag>/. Makes no
# release (docs/RELEASE.md). Needs Scripts/setup-dev.sh and the KSP runtime libraries (Scripts/setup-game.sh).
set -euo pipefail
cd "$(dirname "$0")/.."
export PATH="$HOME/.dotnet:$PATH"

value() { sed -nE "s/.*const (int|string) $1 = \"?([^\";]+)\"?;.*/\2/p" LmpCommon/Agency/AgenciesBuild.cs; }
number=$(value Number)
tag="v$(value UpstreamVersion)-agencies.$number"
out="Artifacts/$tag"
frameworks="$PWD/External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"
rm -rf "$out" LmpClient/bin/Release # the latter may hold a DLL of another branch
mkdir -p "$out"

helper=Updater/LmpAgenciesUpdater
dotnet build $helper/LmpAgenciesUpdater.csproj -c Release -v q -nologo > /dev/null
# The game and the server read their build there, and start the helper of the new zip to replace their own files.
add_updater() {
    mkdir "$1/Updater"
    cp $helper/bin/Release/net48/LmpAgenciesUpdater.exe{,.config} "$1/Updater/"
    printf %s "$number" > "$1/Updater/build.txt"
}

dotnet build LmpClient/LmpClient.csproj -c Release -v q -nologo "-p:TargetFrameworkRootPath=$frameworks" > /dev/null
# Every host has another system, so the server needs the .NET 10 runtime there.
dotnet publish Server/Server.csproj -c Release -v q -nologo -o "$out/server" > /dev/null

# The server for a host who starts it from the game: for Windows, with .NET in it. The launcher only looks for .NET.
dotnet publish Server/Server.csproj -c Release -r win-x64 --self-contained -v q -nologo -o "$out/host/LunaMultiplayerServer" > /dev/null
rm "$out/host/LunaMultiplayerServer/StartLunaServer.bat"
add_updater "$out/host/LunaMultiplayerServer"
# The same program starts both, but only a build for Windows makes it.
cp "$out/host/LunaMultiplayerServer/Server.exe" "$out/server/"
add_updater "$out/server"

mod="$out/client/GameData/LunaMultiplayer"
mkdir -p "$mod"/{Plugins,Button,PartSync}
cp -r External/Dependencies/Harmony/. "$out/client/GameData/"
find LmpClient/bin/Release -maxdepth 1 -type f ! -name '*.pdb' -exec cp {} "$mod/Plugins/" \;
cp LmpClient/Resources/*.png "$mod/Button/"
cp -r LmpClient/Localization/XML "$mod/Localization"
cp -r LmpClient/ModuleStore/XML/. "$mod/PartSync/"
cp -r LmpClient/Resources/Icons LmpClient/Resources/Flags LmpClient/Resources/Bases LmpClient/Resources/ReadyShips "$mod/"
cp LunaMultiplayer.version "$mod/"
cp LICENSE "$mod/"
add_updater "$mod"
cp docs/INSTALL.md Documentation/Bases.md "$out/client/"
cp docs/INSTALL.md docs/WEBSITE.md Documentation/{Presets,Bases}.md docs/ALWAYS-ON.md docker-compose.yml "$out/server/"
cp docs/INSTALL.md docs/WEBSITE.md Documentation/{Presets,Bases}.md "$out/host/LunaMultiplayerServer/"
# In the zip the server is built already, so its image is only the last stage.
sed -n '/^FROM .*runtime/,$p' Dockerfile_Server | sed 's|--from=build /LMPServer|.|' > "$out/server/Dockerfile_Server"
grep -q '^COPY . /LMPServer$' "$out/server/Dockerfile_Server"
# The passwords and the universe of the host: in data and its copies, or here after running the server without Docker. Older zips had LMPServer.
printf '%s\n' 'data*' LMPServer Config Universe RestorePoints Running logs Plugins 'LMP*.txt' update-staging 'universe-*.tar.gz' \
    > "$out/server/.dockerignore"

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

"""Fetches mods of the players for the test installs, from where their authors publish them. Nothing of a mod is in this repository.

The other mods of the set come with the private test files. VaporCones is only on SpaceDock, which the cloud does not reach.
"""
import hashlib
import shutil
import subprocess
import sys
import zipfile

GITHUB = "https://github.com"
# For each mod its downloads: address, SHA-256 (as CKAN has it), and the folders in the zip that belong into GameData
DOWNLOADS = {
    "AstronomersVisualPack": [
        ("themaster402/AstronomersVisualPack/releases/download/v4.13/AVP.v.4.13.zip",
         "ed8b36270807969bbfbc932a0151c1a17d1c3d1d39656c0c3c5e10e959de8f54", ["GameData/AstronomersVisualPack"]),
        ("themaster402/AstronomersVisualPack/releases/download/v1.13/AVP_2kTextures.zip",
         "a53f0f51a634b86684de3464e5ef532055b67ef66fccb7a4dffde16ba5156557", ["GameData/AstronomersVisualPack"])],
    "EnvironmentalVisualEnhancements": [
        ("LGhassen/EnvironmentalVisualEnhancements/releases/download/1.11.7.2/Environmental_Visual_Enhancements_Redux-1.11.7.2.zip",
         "fe1ad45337f65976ae27001d629408b653ee75f7a88274a1621f6cedc3506ecc", ["GameData/EnvironmentalVisualEnhancements"])],
    "HUDReplacer": [
        ("KSPModStewards/HUDReplacer/releases/download/v1.4.2/HUDReplacer.zip",
         "5521fa75187bba3e8686710b4a65ccfbecca8b82318b2f8f179efb2e3d680ede", ["GameData/HUDReplacer"])],
    "KerbalEngineer": [
        ("jrbudda/KerbalEngineer/releases/download/1.1.9.5/KerbalEngineer-1.1.9.5.zip",
         "821e5b8a4af1c4af87b1e6aadd02ee9662be78ab3343844f9711c324aa3c2a3a", ["KerbalEngineer"])],
    "PlanetShine": [
        ("PapaJoesSoup/ksp-planetshine/releases/download/0.2.6.6/PlanetShine.0.2.6.6_02222022.zip",
         "7a4db70261100b5509372bf5efa66343ba113d82918273d50be8747d0335e42b", ["GameData/PlanetShine"])],
    "ReStock": [
        ("PorktoberRevolution/ReStocked/releases/download/1.5.1/ReStock_1_5_1.zip",
         "f9059cce43348781d15074a16f31337adf371781b6be479c8947b3ecde6f4f51", ["GameData/ReStock"])],
    "Scatterer": [
        ("LGhassen/Scatterer/releases/download/0.0878/Scatterer-0.0878.zip",
         "750ded8ac546f852a1fe2abdb1be9837531cd149117bff86b433eb3462bc5ab8", ["GameData/Scatterer", "GameData/StockScattererConfigs"])],
    "TextureReplacer": [
        ("ducakar/TextureReplacer/releases/download/v4.5.3/TextureReplacer-4.5.3.zip",
         "3bc3f0e69dcc2586ad251ca74d42088dd849a9c38ccaba06b3a6e8f801f97097", ["GameData/TextureReplacer"])],
    "ZTheme": [
        ("zapSNH/ZTheme/releases/download/v1.2.2/ZTheme_v122.zip",
         "f2cb64f61aff7fc4757aae0c73bb7073edee441ff92393797b654d1e1e82edb9", ["ZTheme"])],
}
# What the players use together, as far as it can be had here. `--mods all` means these.
ALL = ("AstronomersVisualPack", "B9PartSwitch", "EnvironmentalVisualEnhancements", "Firefly", "FireflyAPI", "FreeIva", "HUDReplacer", "KerbalEngineer",
       "ModuleManager", "PlanetShine", "ReStock", "StockWaterfallEffects", "Waterfall", "ZTheme")


def chosen(names):
    return list(dict.fromkeys(mod for name in names for mod in (ALL if name == "all" else [name])))


def fetch_missing(names, folder):
    for name in names:
        if name in DOWNLOADS and not (folder / name).exists():
            fetch(name, folder)


def fetch(name, folder):
    work = folder.parent / "download" / name
    shutil.rmtree(work, ignore_errors=True)
    (work / "GameData").mkdir(parents=True)
    for address, sha256, wanted in DOWNLOADS[name]:
        package = work / "package.zip"
        subprocess.run(["curl", "-fsSL", "--retry", "4", "-o", str(package), f"{GITHUB}/{address}"], check=True)
        if hashlib.sha256(package.read_bytes()).hexdigest() != sha256:
            sys.exit(f"{address} is not the file that was expected")
        with zipfile.ZipFile(package) as archive:
            for entry in archive.infolist():
                path = entry.filename.replace("\\", "/")
                source = next((s for s in wanted if path.startswith(s + "/")), None)
                if not source or path.endswith("/") or ".." in path.split("/"):
                    continue
                target = work / "GameData" / source.split("/")[-1] / path[len(source) + 1:]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(archive.read(entry))
        package.unlink()
    (work / "GameData").rename(folder / name)
    shutil.rmtree(work.parent)
    print(f"{name}: {folder / name}", flush=True)

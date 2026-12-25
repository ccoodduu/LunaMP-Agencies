"""Runs scenarios in real KSP instances against a local LMP server (test levels 3 and 4 in docs/WORKFLOW.md).

    python tools/gametest/gametest.py setup            create the test installs A and B
    python tools/gametest/gametest.py run connect eva  build, start server and games once, run the scenarios in that order

A third player C comes along when a scenario needs one (@players(3)). Scenarios for two then leave C in the space center.
Windows: the installs are hard links to the Steam install plus real copies of everything KSP writes, so the Steam install
and its saves stay untouched. The games start only when the PC has been idle for ten minutes (--no-idle-check to override).
Linux: Scripts/setup-game.sh prepares everything. The Windows game runs in Wine without graphics. With --screenshots B
the CPU draws the screenshots of B.
"""
import argparse
import concurrent.futures
import contextlib
import ctypes
import functools
import hashlib
import http.server
import json
import math
import os
import re
import shutil
import signal
import socket
import subprocess
import sys
import threading
import time
import uuid
import zipfile
from datetime import datetime
from pathlib import Path

import mods as mod_set

REPO = Path(__file__).resolve().parents[2]
WINDOWS = os.name == "nt"
ROOT = Path(os.environ.get("KSP_TEST_ROOT", Path.home() / "KSP-TestInstalls"))
STEAM = Path(os.environ.get("KSP_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program" if WINDOWS
                            else ROOT / "ksp"))
WINE = [] if WINDOWS else ["wine"]
PORT, SERVER_PORT = 8931, 8932  # the first is that of internet.py, or also the server
IDLE_SECONDS = 600
SPARE_SPACE = 3 << 30  # for the logs, and for what else runs on this machine

# KSP rewrites these, and writing through a hard link would change the Steam install.
COPIED = {"PartDatabase.cfg", "Physics.cfg", "settings.cfg", "buildID64.txt", "Ships"}
SKIPPED = {"saves", "Logs", "Screenshots", "KSP.log", "Launcher.exe", "Launcher_Data", "harness"}

SETTINGS = """SCREEN_RESOLUTION_WIDTH = 1280
SCREEN_RESOLUTION_HEIGHT = 720
FULLSCREEN = False
FRAMERATE_LIMIT = 60
SYNC_VBL = 0
MASTER_VOLUME = 0
CHECK_FOR_UPDATES = False
SIMULATE_IN_BACKGROUND = True
SHOW_WHATSNEW_DIALOG = False
SHOW_WHATSNEW_DIALOG_VersionsShown = 1.12.5
"""


def game_environment():
    """Wine 9.0 crashes when TMPDIR is set, and a cloud session's tokens do not belong in the game's logs."""
    if WINDOWS:
        return dict(os.environ)
    return {name: value for name, value in os.environ.items()
            if name in ("HOME", "PATH", "DISPLAY", "LANG", "PULSE_SERVER") or name.startswith("HARNESS_")}


def link_tree(source, target, link):
    for path in source.rglob("*"):
        if path.is_file():
            dest = target / path.relative_to(source)
            if not dest.exists():
                dest.parent.mkdir(parents=True, exist_ok=True)
                link(path, dest)


def setup(names):
    for name in names:
        # In Wine two games that read the same file at the same moment get a sharing violation, and parts go missing.
        create(name, os.link if WINDOWS or name == names[0] else shutil.copy2)


def create(name, link):
    install = ROOT / name
    install.mkdir(parents=True, exist_ok=True)
    for entry in STEAM.iterdir():
        if entry.name in SKIPPED:
            continue
        if entry.is_dir() and entry.name in COPIED:
            shutil.copytree(entry, install / entry.name, dirs_exist_ok=True)
        elif entry.is_dir():
            link_tree(entry, install / entry.name, link)
        elif not (install / entry.name).exists():
            (shutil.copy2 if entry.name in COPIED else link)(entry, install / entry.name)
    (install / "saves").mkdir(exist_ok=True)
    (install / "settings.cfg").write_text(SETTINGS)
    print(f"{name}: {install}", flush=True)


def add_missing(instances):
    """Creates the test install of a third player, which Scripts/setup-game.sh does not make. In Wine it takes 5 GB."""
    for name in instances:
        if (ROOT / name).exists():
            continue
        needed = 0 if WINDOWS else sum(f.stat().st_size for f in STEAM.rglob("*") if f.is_file())
        free = shutil.disk_usage(ROOT).free
        if free < needed + SPARE_SPACE:
            sys.exit(f"No room for {name}: it takes {needed >> 20} MB and {free >> 20} MB are free")
        unfinished = f"{name}.new"
        shutil.rmtree(ROOT / unfinished, ignore_errors=True)
        create(unfinished, os.link if WINDOWS else shutil.copy2)
        (ROOT / unfinished).rename(ROOT / name)


def build(source):
    shutil.rmtree(source / "LmpClient/bin/Release", ignore_errors=True)  # may hold a DLL of another branch
    frameworks = source / "External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"
    for project, options in {source / "Server/Server.csproj": [],
                             source / "LmpClient/LmpClient.csproj": [f"-p:TargetFrameworkRootPath={frameworks}"],
                             REPO / "tools/gametest/Harness/Harness.csproj": [f"-p:Client={source / 'LmpClient/bin/Release'}"],
                             REPO / "tools/gametest/BrokenMod/BrokenMod.csproj": [f"-p:TargetFrameworkRootPath={frameworks}"]}.items():
        result = subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-v", "q", "-nologo", "-nodeReuse:false", *options], cwd=source,
                                capture_output=True, text=True)
        if result.returncode:
            errors = {line.strip() for line in result.stdout.splitlines() if " error " in line}
            sys.exit(f"{project} does not build:\n" + "\n".join(sorted(errors)[:20]))


def copy_client(source, data):
    luna = data / "LunaMultiplayer"
    shutil.copytree(source / "External/Dependencies/Harmony/000_Harmony", data / "000_Harmony", dirs_exist_ok=True)
    shutil.copytree(source / "LmpClient/bin/Release", luna / "Plugins", ignore=shutil.ignore_patterns("Harmony"))
    for folder, target in {"Resources/Icons": "Icons", "Resources/Flags": "Flags", "Resources/Bases": "Bases", "Resources/ReadyShips": "ReadyShips", "Localization/XML": "Localization",
                           "ModuleStore/XML": "PartSync"}.items():
        if (source / "LmpClient" / folder).exists():  # plain LunaMultiplayer has no bases
            shutil.copytree(source / "LmpClient" / folder, luna / target)
    (luna / "Button").mkdir()
    for png in (source / "LmpClient/Resources").glob("*.png"):
        shutil.copy2(png, luna / "Button")


HOST_FOLDER = "LunaMultiplayerServer"  # HostSystem.FolderName


def build_number(source):
    return int(re.search(r"const int Number = (\d+);", (source / "LmpCommon/Agency/AgenciesBuild.cs").read_text())[1])


def build_host(source):
    """The server for Windows with .NET in it, as in the zip for hosts."""
    target = source / "Server/bin/Host"
    shutil.rmtree(target, ignore_errors=True)
    result = subprocess.run(["dotnet", "publish", str(source / "Server/Server.csproj"), "-c", "Release", "-r", "win-x64", "--self-contained",
                             "-v", "q", "-nologo", "-nodeReuse:false", "-o", str(target)], cwd=source, capture_output=True, text=True)
    if result.returncode:
        sys.exit(f"the server for Windows does not build:\n{result.stdout[-2000:]}")
    (target / "Updater").mkdir()
    (target / "Updater/build.txt").write_text(str(build_number(source)))


def build_release(source, target):
    """The zips of the next build, made like real ones, in folders like those of the addresses on GitHub."""
    copy = target / "source"
    tracked = subprocess.run(["git", "ls-files", ":!External/DebugLMP"], cwd=source, check=True, capture_output=True, text=True).stdout.splitlines()
    for path in tracked:
        (copy / path).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source / path, copy / path)
    for libraries in ("KSPLibraries", "KSPRuntime", "Nuget"):
        shutil.copytree(source / "External" / libraries, copy / "External" / libraries, dirs_exist_ok=True)
    code, number = copy / "LmpCommon/Agency/AgenciesBuild.cs", build_number(source)
    code.write_text(code.read_text().replace(f"const int Number = {number};", f"const int Number = {number + 1};"))
    result = subprocess.run(["bash", str(copy / "Scripts/package.sh")], capture_output=True, text=True)
    if result.returncode:
        sys.exit(f"the next release does not build:\n{result.stdout[-2000:]}{result.stderr[-2000:]}")

    made = next((copy / "Artifacts").iterdir())
    repository = "/".join(re.search(rf'const string {name} = "(.+?)";', code.read_text())[1] for name in ("Owner", "Repo"))
    place = f"github.com/{repository}/releases/download/{made.name}"
    (target / place).mkdir(parents=True)
    for file in [*made.glob("*.zip"), made / "SHA256SUMS.txt"]:
        shutil.move(file, target / place)
    latest = target / f"api.github.com/repos/{repository}/releases/latest"
    latest.parent.mkdir(parents=True)
    latest.write_text(json.dumps({"tag_name": made.name, "draft": False, "prerelease": False, "body": "What is new", "assets": [
        {"name": file.name, "browser_download_url": f"https://{place}/{file.name}",
         "digest": f"sha256:{hashlib.sha256(file.read_bytes()).hexdigest()}"} for file in (target / place).iterdir()]}))
    shutil.rmtree(copy)


WINE_MONO = "wine-mono-8.1.0"  # the version that Wine 9.0 asks for
WINE_MONO_SHA256 = "4e3e8a40729e4c9e3e9e651cebe4f1aed8f9a4d22e991e6cd24608687f0eedd4"


def add_dotnet_framework():
    """The installer in a release is a program for the .NET Framework, which is part of Windows but not of Wine."""
    if not (ROOT / WINE_MONO).exists():
        package = ROOT / "wine-mono.tar.xz"
        subprocess.run(["curl", "-fsSL", "--retry", "4", "-o", str(package),
                        f"https://github.com/wine-mono/wine-mono/releases/download/{WINE_MONO}/{WINE_MONO}-x86.tar.xz"], check=True)
        if hashlib.sha256(package.read_bytes()).hexdigest() != WINE_MONO_SHA256:
            sys.exit(f"{package} is not the file that was expected")
        unfinished = ROOT / "wine-mono.new"
        shutil.rmtree(unfinished, ignore_errors=True)
        shutil.unpack_archive(package, unfinished)
        (unfinished / WINE_MONO).rename(ROOT / WINE_MONO)
        unfinished.rmdir()
        package.unlink()
    subprocess.run(["wine", "reg", "add", r"HKCU\Software\Wine\Mono", "/v", "RuntimePath", "/d", "Z:" + str(ROOT / WINE_MONO).replace("/", "\\"), "/f"],
                   env=game_environment(), check=True, capture_output=True)


def deploy_host(name, source, zips):
    target = ROOT / name / HOST_FOLDER
    shutil.rmtree(target, ignore_errors=True)
    if zips:
        shutil.unpack_archive(next(zips.glob("*-Host-*.zip")), ROOT / name)
    else:
        shutil.copytree(source / "Server/bin/Host", target)


UPDATES = "LunaMultiplayer-update"  # where the client keeps what it downloads


def deploy(name, mods, source, zips):
    data = ROOT / name / "GameData"
    shutil.rmtree(ROOT / name / UPDATES, ignore_errors=True)
    shutil.rmtree(ROOT / name / "Logs/LMP", ignore_errors=True)  # the last run ended the game by force, and LMP would offer a report of that
    for old in data.iterdir():
        if old.name not in ("Squad", "SquadExpansion"):
            shutil.rmtree(old) if old.is_dir() else old.unlink()
    for mod in mods:
        shutil.copytree(ROOT / "mods" / mod, data, dirs_exist_ok=True)
    # KSP measures the drag of a part it does not find here with a camera. Without graphics that gives several times too much, and KSP keeps it for ever.
    # With ModuleManager it stays wrong, because that deletes the file.
    shutil.copy2(STEAM / "PartDatabase.cfg", ROOT / name)
    luna = data / "LunaMultiplayer"
    if zips:
        shutil.unpack_archive(next(zips.glob("*-Client-*.zip")), ROOT / name)
    else:
        copy_client(source, data)
    (data / "LmpTestHarness").mkdir(exist_ok=True)
    harness = REPO / "tools/gametest/Harness/bin/Release/net472"
    (data / "LunaMultiplayerTest").mkdir(exist_ok=True)
    shutil.copy2(harness / "LmpTestHarness.dll", data / "LunaMultiplayerTest")  # KSP loads in this order, and it uses types of LMP
    shutil.copy2(REPO / "tools/gametest/BrokenMod/bin/Release/net472/LmpBrokenMod.dll", data / "LmpTestHarness")
    if not (luna / "Plugins/Newtonsoft.Json.dll").exists():  # plain LunaMultiplayer
        shutil.copy2(harness / "Newtonsoft.Json.dll", data / "LmpTestHarness")
        for library in (REPO / "External/KSPRuntime").glob("*.dll"):
            shutil.copy2(library, data / "LmpTestHarness")
    if name == "A":
        add_dlc_part(ROOT / name)
        add_mod_part(ROOT / name)
    else:
        with (data / "LmpTestHarness/LmpBrokenMod.dll").open("ab") as plugin:  # another file with the same version
            plugin.write(b"\0")
    (luna / "Data").mkdir()
    (luna / "Data/settings.xml").write_text(
        f"<SettingStructure><PlayerName>Player{name}</PlayerName><DisclaimerAccepted>true</DisclaimerAccepted>"
        "<WelcomeShown>true</WelcomeShown></SettingStructure>")


DLC_PART, MOD_PART = "lmpTestDlcPart", "lmpTestModPart"


def add_part(install, name, folder, craft_name):
    """Gives an install a fin that the other one does not have, and a craft with that fin. Returns the text of the craft without it."""
    original = install / "GameData/Squad/Parts/Aero/basicFin"
    url, folder = folder, install / "GameData" / folder
    folder.mkdir(parents=True, exist_ok=True)
    for file in ("basicFin.mu", "BasicFin.dds"):  # a model of its own, because ReStock takes the one of KSP away
        shutil.copy2(original / file, folder)
    (folder / f"{name}.cfg").write_text((original / "basicFin.cfg").read_text(encoding="utf-8-sig").replace("name = basicFin", f"name = {name}")
                                        .replace("mesh = basicFin.mu", f"MODEL {{ model = {url}/basicFin }}"))
    ships = install / "Ships/VAB"
    craft = (ships / "Jumping Flea.craft").read_text(encoding="utf-8-sig")
    (ships / f"{craft_name}.craft").write_text(craft.replace("basicFin_", f"{name}_"))
    return craft


def add_mod_part(install):
    add_part(install, MOD_PART, "LmpTestMod/Parts", "LmpModPart")


def add_dlc_part(install):
    """The test installs have no DLC. LMP recognizes the part of one by its folder, so A gets a part in the folder of Breaking Ground,
    also in a craft that carries it as cargo."""
    craft = add_part(install, DLC_PART, "SquadExpansion/Serenity/Parts", "LmpDlcPart")
    ships = install / "Ships/VAB"
    cargo = f"MODULE\n{{\nname = ModuleInventoryPart\nSTOREDPARTS\n{{\nSTOREDPART\n{{\npartName = {DLC_PART}\n}}\n}}\n}}\n"
    (ships / "LmpDlcCargo.craft").write_text(craft.replace("\tMODULE\n", cargo + "\tMODULE\n", 1))


class Server:
    def __init__(self, run_dir, source, zips, game_mode, preset, port):
        self.data, self.log = run_dir / "server", run_dir / "server.log"
        self.folder = source / "Server/bin/Release/net10.0"
        if zips:
            shutil.unpack_archive(next(zips.glob("*-Server-*.zip")), run_dir / "unpacked")
            self.folder = run_dir / "unpacked"
        (self.data / "Config").mkdir(parents=True)
        for kind, body in {
            "Connection": f"<ListenAddress>127.0.0.1</ListenAddress><Port>{port}</Port><Upnp>false</Upnp>",
            "MasterServer": "<RegisterWithMasterServer>false</RegisterWithMasterServer>",
            "Website": "<EnableWebsite>false</EnableWebsite>",
            # Vessels inside the safety bubble around a launch site are not sent to the other players.
            "General": f"<ServerName>gametest</ServerName><GameMode>{game_mode}</GameMode>"
                       "<SafetyBubbleDistance>0</SafetyBubbleDistance><TerrainQuality>Default</TerrainQuality><NumberOfAsteroids>0</NumberOfAsteroids>"
                       "<NumberOfComets>0</NumberOfComets>",
        }.items():
            (self.data / "Config" / f"{kind}Settings.xml").write_text(
                f"<{kind}SettingsDefinition>{body}</{kind}SettingsDefinition>")
        self.start(*(["--preset", preset] if preset else []))

    def start(self, *options):
        ready = "All systems up and running"
        before = self.log.read_text(errors="replace").count(ready) if self.log.exists() else 0
        self.process = subprocess.Popen(
            ["dotnet", str(self.folder / "Server.dll"), "--data-directory", str(self.data), *options],
            cwd=self.folder, stdin=subprocess.PIPE, stdout=self.log.open("a"), stderr=subprocess.STDOUT)
        wait("server start", 60, lambda: self.log.read_text(errors="replace").count(ready) > before)

    def command(self, text, answer=None):
        """Types a command, and waits until the server writes something new with the answer in it."""
        before = self.log.read_text(errors="replace").count(answer) if answer else 0
        self.process.stdin.write(f"{text}\n".encode())
        self.process.stdin.flush()
        if answer:
            wait(f"the server answers {text}", 60, lambda: self.log.read_text(errors="replace").count(answer) > before)

    def clear(self):
        """Removes every vessel, so the next scenario starts with empty launch sites and an empty sky."""
        self.command("/clearvessels * * * *")
        time.sleep(2)

    def printed(self, text):
        return text in self.log.read_text(errors="replace")

    def config(self):
        return {file.name: file.read_bytes() for file in (self.data / "Config").iterdir()}

    def restart(self, new_universe=False, config=None, **settings):
        self.quit()
        if new_universe:
            shutil.rmtree(self.data / "Universe")
        if config:
            shutil.rmtree(self.data / "Config")
            (self.data / "Config").mkdir()
            for name, content in config.items():
                (self.data / "Config" / name).write_bytes(content)
        for name, value in settings.items():
            self.set(name, value)
        self.start()

    def quit(self):
        """Stops like an admin does. Plain LunaMultiplayer does not know the command. On Windows a signal ends the process at once."""
        self.command("/backup now")
        time.sleep(1)
        self.command("/stopserver")
        try:
            self.process.wait(15)
        except subprocess.TimeoutExpired:
            self.process.send_signal(signal.SIGTERM)
            self.process.wait(30)

    def set(self, name, value):
        """Changes a general setting. Only while the server is stopped."""
        path = self.data / "Config/GeneralSettings.xml"
        text, changed = re.subn(f"<{name}>.*?</{name}>", f"<{name}>{value}</{name}>", path.read_text())
        if changed != 1:
            raise RuntimeError(f"no setting {name}")
        path.write_text(text)

    def allow(self, part):
        """Adds a part to the ones that the server allows. Only while the server is stopped."""
        path = self.data / "Config/LMPModControl.xml"
        text = path.read_text(encoding="utf-8-sig")
        path.write_text(text.replace("<AllowedParts>", f"<AllowedParts><string>{part}</string>"))

    def kerbals(self, agency=""):
        """The state of every kerbal in the files of the server. An agency can have kerbals of its own."""
        universe = self.data / "Universe"
        own = [f for f in universe.glob("Agencies/*/Kerbals") if f.parent.name.replace("-", "") == agency.replace("-", "")]
        return {f.stem: re.search(r"^\s*state = (\w+)", f.read_text(errors="replace"), re.M)[1]
                for f in (own or [universe / "Kerbals"])[0].glob("*.txt")}

    def stop(self):
        self.process.kill()


class Game:
    def __init__(self, name, run_dir, headless=False, only_screenshots=False):
        self.name, self.run_dir, self.seq, self.headless = name, run_dir, 0, headless
        self.install = ROOT / name
        self.harness = self.install / "harness"
        self.log = self.install / "KSP.log"
        self.command = [*WINE, str(self.install / "KSP_x64.exe"), "-popupwindow", "-screen-fullscreen", "0", "-screen-width", "1280",
                        "-screen-height", "720", "-logFile", str(run_dir / f"{name}.player.log"),
                        *(["-batchmode", "-nographics"] if headless else []), *(["-force-glcore"] if only_screenshots else [])]
        self.environment = {**game_environment(), "WINEDEBUG": "-all", "HARNESS_ONLY_SCREENSHOTS": str(int(only_screenshots))}
        self.start()

    def start(self):
        shutil.rmtree(self.harness, ignore_errors=True)
        self.harness.mkdir()
        self.process = subprocess.Popen(self.command, cwd=self.install, env=self.environment, stdout=subprocess.DEVNULL,
                                        stderr=subprocess.DEVNULL)

    def start_again_if_stuck(self):
        """In one of about 100 starts under Wine a garbage collection suspends all threads just when a new one begins, and none of them
        goes on. It happens at any point, also before the first mod runs. The log is silent from then on."""
        try:
            self.send("status")
        except TimeoutError:
            if WINDOWS or time.time() - self.log.stat().st_mtime < 30:
                raise
            print(f"     {self.name} got stuck while it started, started again", flush=True)
            self.stop()
            (self.run_dir / f"{self.name}.KSP.log").rename(self.run_dir / f"{self.name}.stuck.KSP.log")
            self.start()

    def send(self, verb, *args, timeout=60):
        self.seq += 1
        reply = self.harness / f"reply_{self.seq}.json"
        command = self.harness / "command.txt"
        temp = self.harness / "command.tmp"
        temp.write_text("\t".join([str(self.seq), verb, *map(str, args)]))
        temp.replace(command)
        wait(f"{self.name} answers {verb}", timeout, reply.exists, self)
        answer = json.loads(reply.read_text())
        if not answer["ok"]:
            raise RuntimeError(f"{self.name} {verb}: {answer['error']}")
        return answer["result"]

    def until(self, what, timeout, condition):
        wait(f"{self.name}: {what}", timeout, lambda: condition(self.send("status")), self)

    def shot(self, label, whole_screen=False):
        """Takes a picture of the scene, or also of the windows and labels over it."""
        if self.headless:
            return
        name = f"{self.name}_{label}"
        self.send("screen" if whole_screen else "shot", name, timeout=180)
        source = self.harness / f"{name}.jpg"  # small enough for remote.py
        wait(f"{self.name} screenshot", 180, lambda: source.exists() and source.stat().st_size > 0, self)
        time.sleep(0.5)
        shutil.copy2(source, self.run_dir)

    def stop(self):
        if self.process.poll() is None:
            self.process.kill()
            self.process.wait()
        elif self.process.returncode:
            # Unity writes the native stack of a crash only to this log. The whole file is too big to send.
            lines = (self.run_dir / f"{self.name}.player.log").read_text(errors="replace").splitlines()
            (self.run_dir / f"{self.name}.crash.log").write_text("\n".join(lines[-400:]))
        if self.log.exists():
            shutil.copy2(self.log, self.run_dir / f"{self.name}.KSP.log")


def one_run_at_a_time():
    """Several checkouts share the test installs. The lock ends with this process."""
    if WINDOWS:
        return None
    import fcntl
    lock = (ROOT / "run.lock").open("w")
    fcntl.flock(lock, fcntl.LOCK_EX)
    return lock


def nobody_listens_on(port):
    """What is left of another run would answer the games of this one. The server of the run before is allowed to end: it notices only after some seconds that
    its parent was killed."""
    deadline = time.time() + 30
    while True:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as test:
            try:
                test.bind(("127.0.0.1", port))
                return
            except OSError as error:
                if time.time() > deadline:
                    sys.exit(f"Something already uses UDP port {port}, maybe the server of a run that was killed: {error}")
        time.sleep(1)


def wait(what, timeout, condition, game=None):
    deadline = time.time() + timeout
    while time.time() < deadline:
        if condition():
            return
        if game and game.process.poll() is not None:
            raise RuntimeError(f"{what}: the game exited with code {game.process.returncode}")
        time.sleep(0.25)
    raise TimeoutError(f"{what}: not within {timeout} s")


def idle_seconds():
    if not WINDOWS:
        return float("inf")

    class Info(ctypes.Structure):
        _fields_ = [("size", ctypes.c_uint), ("time", ctypes.c_uint)]
    info = Info(ctypes.sizeof(Info), 0)
    ctypes.windll.user32.GetLastInputInfo(ctypes.byref(info))
    return ((ctypes.windll.kernel32.GetTickCount() - info.time) & 0xFFFFFFFF) / 1000


# --- scenarios: each gets the running games and leaves them connected ---

def players(count):
    """How many games a scenario gets. Without this mark two, and connect gets all."""
    def mark(scenario):
        scenario.players = count
        return scenario
    return mark


def in_new_universe(scenario):
    """Agencies, their milestones and their launch sites last longer than a scenario. This mark is for one that counts on having none:
    it gets an empty universe when another one ran before it."""
    scenario.in_new_universe = True
    return scenario



def main_menu(game):
    game.until("notices that the server is gone", 60, lambda s: s["lmp"] == "Disconnected")
    if game.send("status")["scene"] != "MAINMENU":
        game.send("scene", "MAINMENU")
    game.until("main menu", 60, lambda s: s["scene"] == "MAINMENU")
    time.sleep(3)


def in_space_center(status):
    if status["lmp"] == "Disconnected":
        raise RuntimeError("the connection ended, see server.log for the reason")
    # KSP needs some frames to set up the camera. A scene change during these destroys its place for ever; nobody clicks that fast.
    return status["scene"] == "SPACECENTER" and status["lmp"] == "Running" and status["sceneAge"] > 1


def join(game):
    game.until("main menu", 300, lambda s: s["scene"] == "MAINMENU" and s["lmp"] == "Disconnected")
    time.sleep(3)
    game.send("connect", "127.0.0.1", PORT)
    time.sleep(3)
    game.until("space center", 120, in_space_center)


def connect(games):
    """Every game joins the server and sees the other players."""
    for game in games:
        game.start_again_if_stuck()
    for game in games:
        join(game)
    everyone = {f"Player{g.name}" for g in games}
    for game in games:
        game.until("sees the others", 30, lambda s: everyone - {f"Player{game.name}"} <= set(s["players"]))
        time.sleep(3)
        game.shot("connected")


def meters(a, b):
    """Distance along the ground of Kerbin (radius 600 km) between two vessels of a dump."""
    degree = 600_000 * math.pi / 180
    return math.hypot((a["lat"] - b["lat"]) * degree, (a["lon"] - b["lon"]) * degree * math.cos(math.radians(a["lat"])))


def to_space_center(game):
    if game.send("status")["scene"] != "SPACECENTER":
        game.send("scene", "SPACECENTER")
        game.until("space center", 60, in_space_center)
        time.sleep(2)


def launch(game, craft, site, *crew):
    """Launches from the space center. One player at a time, or both get the same kerbal. Optional: how many kerbals."""
    to_space_center(game)
    crew = game.send("launch", craft, site, *crew)
    game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    # On a busy machine KSP needs a while to put the vessel down. Moving it before that destroys its orbit.
    wait(f"{game.name} has the vessel on the ground", 60, lambda: not active(game)["packed"], game)
    time.sleep(2)
    return crew


def see(game, vessel):
    """How this game shows the vessel, or None."""
    return next((v for v in game.send("dump")["vessels"] if v["id"] == vessel), None)


def stand_up(game, kerbal, north, east=0):
    """Puts the active kerbal on the ground, the given meters to the north and east."""
    wait("physics starts for the kerbal", 60, lambda: not see(game, kerbal)["packed"], game)
    states = []

    def on_the_ground():
        if len(states) % 12 == 0:
            game.send("stand", *((0, 0) if states else (north, east)))
            time.sleep(0.5)
        states.append(see(game, kerbal)["eva"]["state"] or "")
        return states[-1].startswith("Idle (Grounded)")

    try:
        wait("the kerbal stands on the ground", 30, on_the_ground, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}, states: {list(dict.fromkeys(states))}") from None


def eva(games):
    """A's kerbal walks on the ground; B must see it at the same place with the same animation."""
    walker, watcher = games
    crews = [launch(watcher, "VAB/Jumping Flea.craft", "Runway"), launch(walker, "VAB/Jumping Flea.craft", "LaunchPad")]
    print(f"     crews: {crews}")
    kerbal = walker.send("eva")
    time.sleep(3)
    stand_up(walker, kerbal, 6)
    time.sleep(1)
    wait(f"{watcher.name} sees the kerbal", 15, lambda: see(watcher, kerbal) and see(watcher, kerbal)["loaded"], watcher)
    samples = []

    def sample(times):
        for _ in range(times):
            time.sleep(0.4)
            samples.append((see(walker, kerbal), see(watcher, kerbal)))

    with holding(walker, "EVA_back"):  # away from the rocket it just climbed down
        sample(8)
        for game in games:
            game.shot("eva")
    sample(6)
    time.sleep(2)
    sample(1)
    (walker.run_dir / "eva.json").write_text(json.dumps(samples, indent=1))

    walked = meters(samples[0][0], samples[-1][0])
    apart = meters(*samples[-1])
    clips = [[sample["eva"]["clip"] for sample in pair] for pair in samples]
    # B is asked after A, so only what A plays before and after counts.
    steady = [clip for before, clip, after in zip(clips, clips[1:], clips[2:]) if before[0] == clip[0] == after[0]]
    print(f"     walked {walked:.1f} m, {apart:.2f} m apart after stopping, animations {steady}")
    if walked < 2:
        raise AssertionError(f"the kerbal only walked {walked:.1f} m")
    if apart > 0.5:
        raise AssertionError(f"the two games disagree by {apart:.1f} m")
    if {"wkC_forward", "idle"} - {clip[1] for clip in steady} or any(mine != theirs for mine, theirs in steady):
        raise AssertionError(f"{watcher.name} shows other animations than {walker.name}")


@contextlib.contextmanager
def holding(game, *keys):
    """Holds the keys as long as the block runs. A command takes half a second on a busy machine, so no time is set."""
    for key in keys:
        game.send("hold", key, 60)
    try:
        yield
    finally:
        for key in keys:
            game.send("hold", key, 0)


def picture_of(game, vessel, label):
    """The whole screen, with the camera close to a vessel. KSP hangs the camera on what it looks at, and it would be gone with
    a vessel that LMP loads again, so it goes back at once."""
    if game.headless:
        return
    own = next(v["id"] for v in game.send("dump")["vessels"] if v["active"])
    game.send("look", vessel, 4)
    game.shot(label, whole_screen=True)
    game.send("look", own, 10)


LOOKS = ("clip", "jetpack", "thrusters", "lamp", "helmet", "neckRing", "visor", "chute")


def looks_the_same(owner, watcher, kerbal, what, **expected):
    """Waits until the kerbal does the expected thing for its owner and the watcher shows it the same way."""
    seen = {}

    def same():
        for game in (owner, watcher):
            shown = see(game, kerbal)
            if not shown or "eva" not in shown:  # a vessel that LMP builds again is gone for a moment
                return False
            seen[game.name] = {look: shown["eva"][look] for look in LOOKS}
            if (seen[game.name]["clip"] or "").startswith("idle_"):  # KSP plays one now and then; the list of movements compares them
                seen[game.name]["clip"] = "idle"
        mine, theirs = seen[owner.name], seen[watcher.name]
        return mine == theirs and all(mine[look] == value for look, value in expected.items())

    try:
        wait(what, 15, same, watcher)
    except TimeoutError as error:
        places = {game.name: [[v[key] for key in ("name", "active", "loaded", "packed", "lat", "lon", "alt", "situation", "control", "update")]
                              for v in game.send("dump")["vessels"]] for game in (owner, watcher)}
        raise TimeoutError(f"{error}: expected {expected}, seen {json.dumps(seen)}, vessels {json.dumps(places)}") from None
    print(f"     {what}: {seen[watcher.name]['clip']}", flush=True)


def same_place(owner, watcher, kerbal):
    """Taking a picture stops the game of the watcher for seconds, and then it goes through all positions it missed. The ground itself is not
    equally high in two games, because KSP rounds the place of the planet, and what counts is that the kerbal stands on it in both."""
    started = time.time()

    def grounds():
        return [game.send("ground", kerbal) for game in (owner, watcher)]

    def same():
        mine, theirs = see(owner, kerbal), see(watcher, kerbal)
        if meters(mine, theirs) >= 0.1:
            return False
        if abs(mine["alt"] - theirs["alt"]) < 0.1:
            return True
        mine, theirs = grounds()
        return mine["ground"] is not None and mine["ground"] == theirs["ground"] and abs(mine["above"] - theirs["above"]) < 0.1

    try:
        wait("both see the kerbal at the same place", 60, same, watcher)
    except TimeoutError as error:
        seen = {game.name: [see(game, kerbal)["lat"], see(game, kerbal)["lon"], game.send("ground", kerbal)] for game in (owner, watcher)}
        raise TimeoutError(f"{error}: {seen}") from None
    if time.time() - started > 5:
        print(f"     {watcher.name} saw the kerbal at the right place after {time.time() - started:.0f} s")
    mine, theirs = grounds()
    if mine["ground"] is not None and mine["ground"] == theirs["ground"]:
        height = theirs["drawn"] - theirs["above"] - (mine["drawn"] - mine["above"])
        print(f"     the ground is {height:+.2f} m higher in {watcher.name}'s game, and the kerbal is {theirs['above'] - mine['above']:+.2f} m higher above it")


def movements(game, kerbal):
    """The animations in the order they were played: when, which and for how long."""
    changes = game.send("recorded").get(kerbal, [])
    ends = [at for at, _ in changes[1:]] + [float("inf")]
    return [(at, clip, end - at) for (at, clip), end in zip(changes, ends)]


def follow(mine, theirs):
    """Finds everything that took half a second in mine again in theirs, in the same order. Returns the delays, or None.
    Between two animations KSP may pass a third one for a moment, which not everybody sees."""
    delays, rest, before = [], iter(theirs), None
    for at, clip, seconds in mine:
        if seconds < 0.5 or clip == before:
            continue
        before = clip
        found = next((other for other in rest if other[1] == clip), None)
        if found is None:
            return None
        delays.append(found[0] - at)
    return delays


def outdated(mine, theirs, seconds):
    """What theirs still shows although it ended in mine more than the given seconds ago."""
    return [(clip, at) for at, clip, took in theirs if took > seconds and took != float("inf") and not any(
        clip == same and start <= at + took - seconds <= start + length for start, same, length in mine)]


def evamoves(games):
    """A's kerbal does what a kerbal can do at a launch pad. B's kerbal stands on the road to the pad and sees the same.
    Then B takes over the kerbal, and A sees it walk."""
    owner, watcher = games
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    walk_from_space_center([watcher])
    rocket = next(v["id"] for v in owner.send("dump")["vessels"] if v["active"])
    wait(f"{watcher.name} loads the rocket", 30, lambda: see(watcher, rocket) and see(watcher, rocket)["loaded"], watcher)
    kerbal = owner.send("eva")
    wait(f"{watcher.name} sees the kerbal", 15, lambda: see(watcher, kerbal) and see(watcher, kerbal)["loaded"], watcher)
    wait("physics starts for the rocket", 30, lambda: not see(watcher, rocket)["packed"], watcher)
    if see(watcher, rocket)["breakableJoints"]:
        raise AssertionError(f"{watcher.name}'s copy of the rocket can break: {see(watcher, rocket)['breakableJoints']} joints")
    same = functools.partial(looks_the_same, owner, watcher, kerbal)

    try:
        same("holds on to the ladder", clip="ladder_idle")
        picture_of(watcher, kerbal, "evaladder")
        for key in ("EVA_back", "EVA_forward"):
            owner.send("hold", key, 0.5)
            time.sleep(1.5)
        same("holds on after climbing", clip="ladder_idle")

        stand_up(owner, kerbal, 6)
        same("stands", clip="idle", jetpack=False)
        with holding(owner, "EVA_back"):
            same("walks", clip="wkC_forward")
            with holding(owner, "EVA_Run"):
                same("runs", clip="wkC_run")
        same("stops", clip="idle")
        owner.send("hold", "EVA_Jump", 0.1)  # in the air for less than a second; the list of movements shows it
        time.sleep(3)
        same("landed", clip="idle")
        owner.send("steep", 60)
        owner.send("hold", "EVA_Jump", 0.1)
        time.sleep(3)
        same("landed against a wall", clip="idle")
        owner.send("steep", 0)

        owner.send("hold", "EVA_Lights", 0.1)
        same("lamp on", lamp=True)
        owner.send("hold", "EVA_Helmet", 0.1)
        same("helmet off", helmet=False)
        picture_of(watcher, kerbal, "evahelmet")
        owner.send("hold", "EVA_Helmet", 0.1)
        same("helmet on", helmet=True)
        owner.send("hold", "EVA_Lights", 0.1)
        same("lamp off", lamp=False)

        owner.send("hold", "EVA_TogglePack", 0.1)
        same("jetpack out", clip="jp_idle", jetpack=True)
        picture_of(watcher, kerbal, "evajetpack")
        with holding(owner, "EVA_back"):
            same("walks back with the jetpack", clip="jp_wkC_backwards")
        same("stops", clip="jp_idle")
        with holding(owner, "EVA_right"):
            same("side step with the jetpack", clip="jp_wkC_sideRight")
        same("stops", clip="jp_idle")
        # Where it walked depends on how fast the machine is. Under a fin of the rocket it cannot rise.
        ship, foot = see(owner, rocket), see(owner, kerbal)
        degree = 600_000 * math.pi / 180
        stand_up(owner, kerbal, 15 - (foot["lat"] - ship["lat"]) * degree, -(foot["lon"] - ship["lon"]) * degree)
        for game in games:  # the jetpack is too weak for Kerbin
            game.send("gravity", 0.16)
        with holding(owner, "EVA_Pack_up"):
            same("rises with the jetpack", clip="jp_suspended", thrusters=["Y+"])
        stand_up(owner, kerbal, 0)
        owner.send("hold", "EVA_TogglePack", 0.1)
        same("jetpack in", clip="idle", jetpack=False)
        with holding(owner, "EVA_forward"):
            same("walks in low gravity", clip="wkC_loG_forward")
        for game in games:
            game.send("gravity", 1)
        same("stands in normal gravity", clip="idle")
    finally:
        for game in games:  # a failure would leave it to the next scenario
            game.send("gravity", 1)
        played, poses = ([movements(game, which) for game in games] for which in (kerbal, f"{kerbal} pose"))
        (owner.run_dir / "evamoves.json").write_text(json.dumps({"clips": played, "poses": poses}, indent=1))

    if not all(poses):
        raise AssertionError("nobody recorded the poses, so this proves nothing")
    if outdated(*poses, 1):
        raise AssertionError(f"shown for more than a second after it was over: {outdated(*poses, 1)} in\n{poses[0]}\n{poses[1]}")
    missing = {"ladder_down", "ladder_up", "jumpStill_start"} - {clip for _, clip, _ in played[1]}
    if missing:
        raise AssertionError(f"{watcher.name} did not see {missing}, see evamoves.json")
    mine, theirs = poses  # not the clips: a short one does not fade in at 10 frames per second
    mine = [move for move in mine if move[0] + move[2] > theirs[0][0]]  # over before the watcher had loaded the kerbal
    if not watcher.headless:  # its game stands still for a picture, and then it misses what KSP plays while the kerbal waits
        mine, theirs = ([m for m in moves if not re.fullmatch("Idle.", m[1])] for moves in (mine, theirs))
    delays = follow(mine, theirs)
    if delays is None or follow(theirs, mine) is None:
        raise AssertionError(f"other movements or another order, see evamoves.json:\n{mine}\n{theirs}")
    arms = [[clip for _, clip, _ in movements(game, f"{kerbal} arms")] for game in games]
    if arms != [["openJetpack", "closeJetpack"]] * 2:
        raise AssertionError(f"the arms of the jetpack moved differently: {arms}")
    if mine[0][0] < theirs[0][0] and mine[0][2] >= 0.5:  # the watcher loaded the kerbal during the first one
        delays = delays[1:]
    delays.sort()
    print(f"     {len(delays)} movements in the same order, seen {delays[len(delays) // 2]:.2f} s later, {delays[-1]:.2f} s at most")
    if delays[-1] > 2:
        raise AssertionError("a movement was seen too late")

    for game in games:
        game.send("record")
    owner.send("stumble")
    wait(f"{watcher.name} sees the kerbal fall", 15, lambda: see(watcher, kerbal)["eva"]["clip"] == "suspended", watcher)
    if see(owner, kerbal)["eva"]["state"] != "Ragdoll" or see(watcher, kerbal)["eva"]["ragdoll"]:
        raise AssertionError("only the owner's kerbal may have loose limbs")
    with holding(owner, "EVA_forward"):
        same("gets up and walks", clip="wkC_forward")
    up = [[clip for _, clip, _ in movements(game, kerbal) if clip.startswith("stUp_")] for game in games]
    if len(up[0]) != 1 or up[1] != up[0]:
        raise AssertionError(f"gets up differently: {up}")
    same("stands again", clip="idle")

    for game in games:
        game.send("skydiver", kerbal)
    for which in ("parachute", "parachute that was packed again"):
        owner.send("parachute", 500)
        same(f"hangs on the {which}", clip="chute_idle", chute="DEPLOYED")
        picture_of(watcher, kerbal, "evaparachute")
        stand_up(owner, kerbal, 0)
        same(f"landed with the {which}", clip="idle", chute="CUT")

    same_place(owner, watcher, kerbal)
    owner.send("switch", rocket)
    wait("the watcher may leave the own kerbal", 30, lambda: watcher.send("switch", kerbal), watcher)
    watcher.until("in control", 15, lambda s: not s["spectating"] and see(watcher, kerbal)["control"] == f"Player{watcher.name}")
    same = functools.partial(looks_the_same, watcher, owner, kerbal)
    same("stands after the takeover", clip="idle")
    start = see(watcher, kerbal)
    with holding(watcher, "EVA_forward"):
        same("walks for the new owner", clip="wkC_forward")
        wait("the kerbal walks a meter for the new owner", 15, lambda: meters(start, see(watcher, kerbal)) > 1, watcher)  # a slow game takes longer
    same("stops for the new owner", clip="idle")
    ends = [see(game, kerbal) for game in games]
    print(f"     walked {meters(start, ends[1]):.1f} m for {watcher.name}, {meters(*ends):.2f} m apart")
    if meters(start, ends[1]) < 1 or meters(*ends) > 0.5:
        raise AssertionError("the kerbal did not walk for the new owner, or the games disagree")

    print(f"     swims {watcher.send('sea')} m away")
    same("swims on the spot", clip="swim_idle")
    with holding(watcher, "EVA_forward"):
        same("swims", clip="swim_forward")


def freeiva(games):
    """B boards A's vessel as a spectator, leaves the seat and walks. Needs --mods FreeIva,ModuleManager."""
    pilot, passenger = games
    launch(pilot, "VAB/Dynawing.craft", "Runway")
    launch(passenger, "VAB/Jumping Flea.craft", "LaunchPad")
    target = next(v["id"] for v in pilot.send("dump")["vessels"] if v["active"])
    wait("the passenger loads the pilot's vessel", 60,
         lambda: any(v["id"] == target and v["loaded"] for v in passenger.send("dump")["vessels"]), passenger)
    # KSP refuses to leave a vessel that still settles on its landing gear.
    wait("the passenger may leave the own vessel", 30, lambda: passenger.send("switch", target), passenger)
    passenger.until("spectating", 30, lambda s: s["spectating"])
    states = {}
    for game in games:
        game.send("iva")
        time.sleep(2)
        states[game.name] = [game.send("freeiva", "unbuckle")]
        game.send("freeiva", "walk", 3)
        for _ in range(4):
            time.sleep(1)
            states[game.name].append(game.send("freeiva", "state"))
        game.shot("freeiva")
    (pilot.run_dir / "freeiva.json").write_text(json.dumps({"states": states, "status": [g.send("status") for g in games]}, indent=1))
    for game in games:
        path = [s["position"] for s in states[game.name] if not s["buckled"]]
        if len(path) < 2 or max(abs(a - b) for a, b in zip(path[0], path[-1])) < 0.1:
            raise AssertionError(f"{game.name} did not walk: {states[game.name]}")


def plume(games):
    """B watches A's booster burn. The screenshots show whether effects also appear on another player's vessel."""
    pilot, watcher = games
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    launch(watcher, "VAB/Jumping Flea.craft", "Runway")
    target = next(v["id"] for v in pilot.send("dump")["vessels"] if v["active"])

    def engines(game):
        return next((v["engines"] for v in game.send("dump")["vessels"] if v["id"] == target), None)

    wait("the watcher loads the vessel", 60, lambda: engines(watcher), watcher)
    wait("the watcher may leave the own vessel", 30, lambda: watcher.send("switch", target), watcher)
    time.sleep(2)
    pilot.send("ignite")
    wait("the engine burns", 10, lambda: any(e["ignited"] for e in engines(pilot)), pilot)
    wait("the watcher sees the engine burn", 10, lambda: any(e["ignited"] for e in engines(watcher)), watcher)
    time.sleep(1)
    for game in games:
        game.shot("plume")
    print(f"     {watcher.name} sees: {engines(watcher)}")


def walk_from_space_center(games):
    """Both players go on foot at the same moment, as if they press the button in LMP's status window."""
    for game in games:
        to_space_center(game)
    for game in games:
        game.send("walk")
    kerbals = {}
    for game in games:
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        kerbals[game.name] = next(v for v in game.send("dump")["vessels"] if v["active"])
    if len({kerbal["name"] for kerbal in kerbals.values()}) < len(kerbals):
        raise AssertionError(f"two players walk with the same kerbal: {[(name, kerbal['name'], kerbal['id']) for name, kerbal in kerbals.items()]}")
    return kerbals


@contextlib.contextmanager
def safety_bubble(games, meters):
    """LMP does not load vessels this close to a launch site, unless they were loaded already. The tests run without it."""
    for game in games:
        game.send("bubble", meters)
    try:
        yield
    finally:
        for game in games:
            game.send("bubble", 0)


def walkaround(games):
    """Both players walk at the space center without a rocket. Each has an own kerbal and sees the other walk, with the
    name of the player above it. B goes back and out again, gets the same kerbal and sees what A did meanwhile."""
    with safety_bubble(games, 100):  # the default of the server
        for game in games:
            to_space_center(game)
            game.send("window", "true")
            time.sleep(1)
            game.shot("status", whole_screen=True)
        first = walk_from_space_center(games)
        print(f"     on foot: { {name: kerbal['name'] for name, kerbal in first.items()} }")
        if len({kerbal["id"] for kerbal in first.values()}) != len(games) or any(k["type"] != "EVA" for k in first.values()):
            raise AssertionError(f"not a kerbal for each player: {first}")
        for name in [kerbal["name"] for kerbal in first.values()]:
            files = list((games[0].run_dir / "server").rglob(f"{name}.txt"))
            wait(f"the server knows that {name} is outside", 15, lambda: any("state = Assigned" in f.read_text(errors="replace") for f in files))

        for game, other in zip(games, reversed(games)):
            kerbal = first[other.name]["id"]
            wait(f"{game.name} sees {other.name}'s kerbal", 60, lambda: see(game, kerbal) and see(game, kerbal)["loaded"], game)
        for game in games:
            stand_up(game, first[game.name]["id"], 0)
        start = [see(game, first[game.name]["id"]) for game in games]
        print(f"     {meters(*start):.1f} m from each other, {[round(k['alt'], 1) for k in start]} m high")
        for walker, watcher in (games, reversed(games)):
            kerbal = first[walker.name]["id"]
            with holding(walker, "EVA_forward"):
                looks_the_same(walker, watcher, kerbal, f"{watcher.name} sees {walker.name} walk", clip="wkC_forward")
                picture_of(watcher, kerbal, "walkaround")
            looks_the_same(walker, watcher, kerbal, f"{watcher.name} sees {walker.name} stand", clip="idle")
            same_place(walker, watcher, kerbal)
            ends = [see(game, kerbal) for game in (walker, watcher)]
            print(f"     {meters(*ends):.2f} m apart, name tag {ends[1]['tag']}")
            if not ends[1]["tag"] or ends[1]["tag"]["player"] != f"Player{walker.name}":
                raise AssertionError(f"no name above the kerbal of {walker.name}")

        stays, leaves = games
        to_space_center(leaves)
        stand_up(stays, first[stays.name]["id"], 0, 60)
        to_pad = meters(see(stays, first[stays.name]["id"]), {"lat": -0.0972, "lon": -74.5577})
        print(f"     {stays.name} stands {to_pad:.0f} m from the launch pad")
        if to_pad > 95:
            raise AssertionError("outside of the safety bubble, so this proves nothing")
        for key in ("EVA_Lights", "EVA_TogglePack"):
            stays.send("hold", key, 0.1)
        again = walk_from_space_center([leaves])[leaves.name]
        if again["id"] != first[leaves.name]["id"]:
            raise AssertionError(f"another kerbal the second time: {again}")
        kerbal = first[stays.name]["id"]
        wait(f"{leaves.name} sees the kerbal again", 60, lambda: see(leaves, kerbal) and see(leaves, kerbal)["loaded"], leaves)
        looks_the_same(stays, leaves, kerbal, f"what changed while {leaves.name} was away", lamp=True, jetpack=True, clip="jp_idle")


STATION = "VAB/Space Station Core.craft"


def vessels(game):
    return {v["id"]: v for v in game.send("dump")["vessels"]}


def active(game):
    return next(v for v in vessels(game).values() if v["active"])


def agree(games, what, timeout, view):
    """Waits until view(vessels of a game) is the same and not empty in every game."""
    seen = []

    def same():
        seen[:] = [view(vessels(game)) for game in games]
        return seen[0] and all(other == seen[0] for other in seen)

    try:
        wait(what, timeout, same)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {({game.name: crew_and_parts(vessels(game)) for game in games})}") from None
    return seen[0]


def to_orbit(game, kilometers, craft=STATION):
    launch(game, craft, "LaunchPad")
    game.send("orbit", kilometers)
    wait(f"{game.name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING" and not active(game)["packed"], game)


def rendezvous(host, guest):
    """Both players are 60 m apart and see each other's vessel."""
    target, own = active(host)["id"], active(guest)["id"]
    wait("the guest knows the host's vessel", 30, lambda: target in vessels(guest), guest)
    guest.send("rendezvous", target, 60)

    def loaded(game, other):
        there = vessels(game)
        return all(v in there and there[v]["loaded"] and not there[v]["packed"] for v in (target, own))

    for game, other in ((host, own), (guest, target)):
        wait(f"{game.name} loads the other vessel", 40, lambda: loaded(game, other), game)


def set_type(games, vessel, name):
    """KSP lets the vessel with the higher type remain after a docking. Either game can notice the docking first, so both must know it."""
    owner = next(game for game in games if active(game)["id"] == vessel)
    owner.send("type", vessel, name)
    wait(f"both see that the vessel is a {name}", 20, lambda: all(vessels(game).get(vessel, {}).get("type") == name for game in games))


def crew_and_parts(all_vessels):
    return {name: (v["parts"], sorted(v["seats"].items())) for name, v in all_vessels.items() if v["type"] != "Debris"}


def one_vessel(all_vessels):
    view = crew_and_parts(all_vessels)
    return len(view) == 1 and view


def two_vessels(all_vessels):
    view = crew_and_parts(all_vessels)
    return len(view) == 2 and view


def total(view):
    """All parts and kerbals of a crew_and_parts together."""
    return sum(parts for parts, _ in view.values()), sorted(kerbal for _, seats in view.values() for kerbal, _ in seats)


def line_up(game, target, command="lineup", *place):
    """Goes to a place in front of the target, and waits until the other games have seen that."""
    there = False
    while not there:
        there = game.send(command, target, *place)
        time.sleep(2)


def dock(guest, target, owner=None, docked=None):
    """With owned vessels the other agency has to accept, so give its player as the owner. The vessels can bounce off each other
    before that. Then the player approaches again, as the game says. Anything else that went wrong is not tried again."""
    def in_docked_state():
        return any(state.startswith("Docked (dock") for state in guest.send("ports"))

    docked = docked or in_docked_state

    def accepted_and_docked():
        if owner:
            owner.send("acceptdocking")
        return docked()

    for attempt in (1, 2, 3):
        line_up(guest, target)
        print(f"     ports: {guest.send('approach', target, 0.4, 0.15)}")
        try:
            wait("KSP docks the vessels", 10 if owner else 30, accepted_and_docked, guest)
            print(f"     docked at attempt {attempt}")
            return
        except TimeoutError:
            if not owner or attempt == 3 or in_docked_state() or guest.send("wasrefused"):
                raise


def transfer(pilot, games, seats):
    """The pilot moves a kerbal into the other craft, one that is no player. Answers who it is, and the new part."""
    players = {game.send("aboard")["own"] for game in games}
    kerbal = next(name for name, _ in seats if name not in players)
    part = pilot.send("transfer", kerbal)
    if not part:
        raise AssertionError(f"{pilot.name} may not move {kerbal}, players are {players}")
    return kerbal, part


def stages_out_of_sight(games):
    """B stands on foot at the launch pad and sees A's rocket there. Out of B's sight it starts its engines, whose nozzles turn, drops the boosters, starts the
    upper stage, drops that one too and opens the parachute. KSP has destroyed the parts of a vessel out of sight, but its saved state still leads to them. B
    stays on the server without an exception, and sees everything as it is whenever the rocket is back."""
    pilot, watcher = games
    launch(pilot, "VAB/Kerbal X.craft", "LaunchPad", 1)
    rocket = active(pilot)["id"]
    to_space_center(watcher)
    watcher.send("walk")
    watcher.until("walks around", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    logged = watcher.log.stat().st_size

    def errors():
        with open(watcher.log, errors="replace") as log:
            log.seek(logged)
            return [line.strip() for line in log if re.search(r"^\[EXC|^\[ERR [^]]*\] \[LMP\]|NullReferenceException|Unhandled|could not be applied", line)]

    def seen_by(game):
        vessel = see(game, rocket)
        return vessel and vessel["loaded"] and {"parts": vessel["parts"], "engines": sorted(e["ignited"] for e in vessel["engines"]), "lights": vessel["lights"],
                                                "parachutes": [p != "STOWED" for p in vessel["parachutes"]]}

    def sees_it_as_it_is(what, above=None):
        """In the air it falls for 20 seconds before it is on the ground."""
        for _ in range(4 if above else 1):
            if above:
                pilot.send("abovepad", above)
            try:
                wait(f"{watcher.name} sees the rocket as it is", 13, lambda: (own := seen_by(pilot)) and seen_by(watcher) == own, watcher)
                print(f"     {what}: {seen_by(watcher)}", flush=True)
                return
            except TimeoutError as error:
                last = f"{error}: {pilot.name} has {seen_by(pilot)}, {watcher.name} sees {seen_by(watcher)}"
        raise AssertionError(f"{what}: {last}")

    def flies_away():
        pilot.send("orbit", 120)
        wait("the rocket is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
        wait(f"{watcher.name} does not see it any more", 30, lambda: not see(watcher, rocket)["loaded"], watcher)

    def stages(count):
        for _ in range(count):
            print(f"     stage {pilot.send('stage')}", flush=True)
            time.sleep(3)
            if (now := watcher.send("status"))["lmp"] != "Running" or now["scene"] != "FLIGHT":
                raise AssertionError(f"{watcher.name} was thrown out: {now}, {errors()}")

    pilot.send("throttle", 0)
    sees_it_as_it_is("on the launch pad")
    flies_away()
    stages(6)
    for group in ("Light", "Gear", "RCS"):
        pilot.send("toggle", rocket, group)
    time.sleep(3)
    sees_it_as_it_is("only the upper stage, and its engine runs", 2000)
    flies_away()
    stages(2)
    sees_it_as_it_is("the pod with its parachute", 2000)
    if errors():
        raise AssertionError(f"{watcher.name} logged {errors()}")


def docking(games):
    """B docks to A's vessel in orbit, a kerbal moves over, and they undock. In the first round A's vessel is the one that
    remains, in the second round B's, with the same ports. Both must see the same parts and seats each time."""
    host, guest = games
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    for vessel_type, pilot, passenger in (("Lander", host, guest), ("Station", guest, host)):
        set_type(games, active(guest)["id"], vessel_type)
        own = active(pilot)["id"]
        before = agree(games, "both see two vessels", 20, two_vessels)
        dock(guest, active(host)["id"])
        after = agree(games, "both see one vessel", 20, one_vessel)
        (parts, seats), = after.values()
        print(f"     docked: {parts} parts, {seats}")
        if total(after) != total(before) or list(after) != [own]:
            raise AssertionError(f"{before} became {after}")
        for game in games:
            wait(f"{game.name} knows who controls it", 10, lambda: active(game)["control"] == f"Player{pilot.name}", game)

        player = passenger.send("aboard")["own"]
        if pilot.send("transfer", player):
            raise AssertionError(f"{pilot.name} moved {player}, who is the other player")
        kerbal, seat = transfer(pilot, games, seats)
        agree(games, "both see the kerbal in the new seat", 20,
              lambda v: any(x["seats"].get(kerbal, "").endswith(str(seat)) for x in v.values()))
        pilot.send("undock")
        apart = agree(games, "both see two vessels", 30, two_vessels)
        print(f"     undocked: {apart}")
        if total(apart) != total(before) or {parts for parts, _ in apart.values()} != {parts for parts, _ in before.values()}:
            raise AssertionError(f"{before} became {apart}")
        ports_are(pilot, {"Ready", "Disengage"})  # KSP does not dock them again before they are a meter apart
        other, = set(apart) - {active(pilot)["id"]}
        pilot.send("retreat", other, 30)
        for game in games:
            ports_are(game, {"Ready"})
        time.sleep(3)
        seen = [pilot.send("distance", other), passenger.send("distance", active(pilot)["id"] if active(passenger)["id"] == other else other)]
        print(f"     before the change of control: {seen[0]:.1f} m apart for {pilot.name}, {seen[1]:.1f} m for {passenger.name}")
        if abs(seen[0] - seen[1]) > 1:
            raise AssertionError("the players do not see the vessels in the same places")
        wait(f"{passenger.name} follows the own kerbal into the other vessel", 30, lambda: active(passenger)["id"] == other, passenger)
        wait(f"{passenger.name} controls it", 20, lambda: active(passenger)["control"] == f"Player{passenger.name}", passenger)
        time.sleep(3)
        apart = [game.send("distance", vessel) for game, vessel in ((pilot, other), (passenger, active(pilot)["id"]))]
        print(f"     {apart[0]:.1f} m apart for {pilot.name}, {apart[1]:.1f} m for {passenger.name}")
        if abs(apart[0] - apart[1]) > 1 or any(abs(meters - 37) > 6 for meters in apart):  # 30 m and 7 m between the middles of docked vessels
            raise AssertionError("the vessels did not stay where they were")


def ports_are(game, states):
    try:
        wait(f"the ports are {states} for {game.name}", 10, lambda: set(game.send("ports")) == states, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {game.send('ports')}") from None


def docked_vessel_removed(games):
    """Two docked vessels are one: when that one is removed, the player who only watches it returns to a universe without either."""
    host, guest = games
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    set_type(games, active(guest)["id"], "Station")
    dock(guest, active(host)["id"])
    agree(games, "both see one vessel", 20, one_vessel)
    watcher = host
    watcher.until("spectating", 10, lambda s: s["spectating"])
    server.clear()
    watcher.until("space center", 60, in_space_center)
    watcher.send("scene", "TRACKSTATION")
    watcher.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    time.sleep(2)
    left = crew_and_parts(vessels(watcher))
    if left:
        raise AssertionError(f"{watcher.name} still has vessels: {left}")


def dock_to_unmanned(games):
    """A leaves the seat of a station for a walk, so nobody controls it, and B docks. B leaves, and finds everything again.
    A's clock is behind, so B has the station before A's game knows that B docked."""
    host, guest = games
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    station = active(host)["id"]
    host.send("eva")

    def unmanned():
        seen = vessels(guest)[station]
        return seen["control"] is None and seen["update"] == f"Player{host.name}"

    wait("nobody controls the station, and A's game updates it", 20, unmanned, guest)
    before = agree(games, "both see both vessels and the walking kerbal", 20, lambda v: len(crew_and_parts(v)) == 3 and crew_and_parts(v))
    set_type(games, active(guest)["id"], "Lander")
    fall_behind(host, guest, 0.3)
    dock(guest, station)
    after = agree(games, "both see the station and the walking kerbal", 20, two_vessels)
    host.send("behind", 0)
    if total(after) != total(before) or station not in after:
        raise AssertionError(f"{before} became {after}")
    time.sleep(3)
    guest.send("disconnect")
    join(guest)
    guest.send("scene", "TRACKSTATION")
    guest.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait(f"{guest.name} finds the station", 30, lambda: len(vessels(guest)) == 2, guest)
    found = crew_and_parts(vessels(guest))
    print(f"     {guest.name} finds {found}")
    if found != after:
        raise AssertionError(f"{after} became {found}")


def rejoin_docked(games):
    """B docks, leaves without doing anything else, and comes back. The vessels can still be undocked."""
    host, guest = games
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    set_type(games, active(guest)["id"], "Station")
    own = active(guest)["id"]
    before = agree(games, "both see two vessels", 20, two_vessels)
    dock(guest, active(host)["id"])
    agree(games, "both see one vessel", 20, one_vessel)
    time.sleep(2)
    to_space_center(host)
    host.send("scene", "TRACKSTATION")
    guest.send("disconnect")
    join(guest)
    fly(guest, own)
    wait(f"{guest.name} is back on the vessel", 30, lambda: not active(guest)["packed"], guest)
    time.sleep(2)
    guest.send("undock")
    apart = agree(games, "both see two vessels", 30, two_vessels)
    if total(apart) != total(before):
        raise AssertionError(f"{before} became {apart}")


def undock_at_once(games):
    """The pilot undocks right after a kerbal changed seats, and then right after an experiment, when the passenger's game builds the
    vessel again. The passenger follows the own vessel, and both drift side by side. Once, that vessel hung in space without gravity."""
    host, guest = games
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    station = active(host)["id"]
    for busy_with in ("transfer", "resend"):
        set_type(games, active(guest)["id"], "Lander")
        before = agree(games, "both see two vessels", 20, two_vessels)
        dock(guest, station)
        (parts, seats), = agree(games, "both see one vessel", 20, one_vessel).values()
        wait("A controls both", 10, lambda: active(guest)["control"] == f"Player{host.name}", guest)
        time.sleep(2)
        protected = [game.send("forces", station) for game in games]
        if f", 0 of {parts} " not in protected[0] or f", {parts} of {parts} " not in protected[1]:
            raise AssertionError(f"only the pilot's game may break parts: {protected}")

        if busy_with == "transfer":
            transfer(host, games, seats)
        else:
            host.send(busy_with)
        guest.send("latesplits", 0.3)  # the new vessel must wait for the undocking, or it is there twice
        host.send("undock")
        apart = agree(games, "both see two vessels", 30, two_vessels)
        if total(apart) != total(before):
            raise AssertionError(f"{before} became {apart}")
        own, = set(apart) - {station}
        host.send("retreat", own, 30)
        time.sleep(1.5)
        guest.send("latesplits", 0)
        for game in games:
            loaded = [v["id"] for v in game.send("dump")["vessels"]]
            if len(loaded) != 2:
                raise AssertionError(f"{game.name} has {len(loaded)} vessels: {loaded}")
        wait("the passenger follows the own vessel and controls it", 30,
             lambda: active(guest)["id"] == own and active(guest)["control"] == f"Player{guest.name}", guest)
        time.sleep(1)
        track = []
        for _ in range(6):
            track.append((round(host.send("distance", own), 1), round(guest.send("distance", station), 1)))
            time.sleep(1)
        print(f"     {busy_with}: distances for A and B: {track}, B's vessel: {guest.send('forces', own)}")
        for game, distances in zip(games, zip(*track)):
            if max(distances) - min(distances) > 3:
                raise AssertionError(f"the vessels do not drift side by side in the game of {game.name}: {distances}")


def undock_and_take_over(games):
    """The passenger takes the own vessel over right after the undocking, while the ports still touch. KSP does not dock ports again
    before they were a meter apart, and that holds for both players. Then B docks once more."""
    host, guest = games
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    set_type(games, active(guest)["id"], "Lander")
    station = active(host)["id"]
    before = agree(games, "both see two vessels", 20, two_vessels)
    dock(guest, station)
    agree(games, "both see one vessel", 20, one_vessel)
    time.sleep(2)
    host.send("undock")
    apart = agree(games, "both see two vessels", 30, two_vessels)
    own, = set(apart) - {station}
    # KSP refuses as long as the station still feels the push of the undocking.
    wait("the passenger may leave the station", 10, lambda: guest.send("switch", own), guest)
    wait("the passenger controls the own vessel", 20, lambda: active(host)["id"] == station and active(guest)["id"] == own
         and active(guest)["control"] == f"Player{guest.name}", guest)
    seen = []
    until = time.time() + 8
    while time.time() < until:
        seen.append((round(host.send("distance", own), 1), round(guest.send("distance", station), 1)))
        if [two_vessels(vessels(game)) for game in games] != [apart, apart]:
            raise AssertionError(f"docked again: {[crew_and_parts(vessels(game)) for game in games]}, distances {seen}")
        time.sleep(0.5)
    print(f"     distances for A and B: {seen}, ports {[game.send('ports') for game in games]}")

    guest.send("retreat", station, 30)
    time.sleep(3)
    dock(guest, station)
    after = agree(games, "both see one vessel again", 20, one_vessel)
    if total(after) != total(before):
        raise AssertionError(f"{before} became {after}")


def craft_with_claw(game):
    """The stock station with a claw instead of the port at its top."""
    parts = re.split(r"(?m)^(?=PART$)", (game.install / "Ships" / STATION).read_text("latin-1").replace("dockingPort2_4292925538", "GrapplingDevice_4292925538"))
    for i, part in enumerate(parts):
        if "part = GrapplingDevice_" in part:
            part = re.sub(r"(?ms)^\t(MODULE|EVENTS|ACTIONS|PARTDATA)\n\t\{.*?^\t\}\n", "", part)
            part = re.sub(r"(?m)^\tsrfN = .*\n", "", part).replace("attN = bottom,", "attN = top,")
            parts[i] = part.rstrip()[:-1] + "\tMODULE\n\t{\n\t\tname = ModuleGrappleNode\n\t\tisEnabled = True\n\t}\n}\n"
    craft = "VAB/Claw.craft"
    (game.install / "Ships" / craft).write_text("".join(parts), "latin-1")
    return craft


def claw_agencies(games):
    """As claw, but the vessels belong to agencies: B has to allow it, and nobody else may fly B's vessel."""
    restart_server(games, AgencyVesselOwnership="true")
    claw(games, owned=True)


def dock_slow_line(games):
    """The message that two vessels are one is large and comes a second late, but the next positions of the one that remains do not. The
    player whose vessel became a part of it must not see it inside the own one: both would break."""
    host, guest = games
    restart_server(games, AgencyVesselOwnership="true")
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    ship, target = active(guest)["id"], active(host)["id"]
    set_type(games, ship, "Station")
    set_type(games, target, "Lander")
    before = agree(games, "both see two vessels", 20, two_vessels)
    host.send("latecouplings", 1.5)
    far = []
    try:
        dock(guest, target, host)
        while active(host)["id"] == target and isinstance(away := host.send("distance", ship), float) and away:
            far.append(round(away, 1))
        print(f"     until A hears of the docking, B's ship is {far} m away for A")
        after = agree(games, "both see one vessel", 20, one_vessel)
    finally:
        host.send("latecouplings", 0)
    time.sleep(3)
    debris = [game.send("debris") for game in games]
    print(f"     {before} became {after}, debris: {debris}")
    if list(after) != [ship] or total(after) != total(before) or any(debris):
        raise AssertionError("the vessels did not dock in one piece")
    if not far:
        raise AssertionError("A heard of the docking at once, so this did not test anything")
    # The middles of two docked stations are 6.5 m apart. A's ship still has its part of the speed of the approach, so it comes up to half a
    # meter closer in that time. With the wrong center of mass, B's ship would be 3 m closer
    if min(far) < 5.5 or max(far) > 12:
        raise AssertionError("A saw B's ship in other places than where it docked")


def claw_slow_line(games):
    """As claw, and the message that both are one comes a second late to B."""
    games[1].send("latecouplings", 1)
    try:
        claw(games)
    finally:
        games[1].send("latecouplings", 0)


def claw_and_hang(games):
    """As claw_agencies, and the game of the pilot hangs for some seconds right after the claw lets go. Then LMP sets its clock forward."""
    restart_server(games, AgencyVesselOwnership="true")
    claw(games, owned=True, hang=[4.5])


def hang_beside(games):
    """The games of two players whose stations are close to each other in orbit hang for some seconds, so LMP sets their clocks forward. Both
    stations stay whole and where they are. They are owned, so that the ports do not dock."""
    host, guest = games
    restart_server(games, AgencyVesselOwnership="true")
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    target, own = active(host)["id"], active(guest)["id"]
    before = agree(games, "both see two vessels", 20, two_vessels)

    def hang(game, case):
        meters = guest.send("distance", target)
        game.send("hang", 4.5)
        started = time.time()
        wait("the clocks agree", 20, lambda: abs(games[0].send("clock")["difference"] - games[1].send("clock")["difference"]) < 0.1)
        print(f"     {game.name} hangs {case}: the clocks agree after {time.time() - started:.1f} s, ", end="")
        time.sleep(3)
        apart = [host.send("distance", own), guest.send("distance", target)]
        debris = [g.send("debris") for g in games]
        print(f"{meters:.1f} m apart before, {[round(m, 1) for m in apart]} after, debris: {debris}", flush=True)
        after = agree(games, "both see two vessels", 20, two_vessels)
        if after != before or any(debris) or max(abs(m - meters) for m in apart) > 3:
            raise AssertionError(f"{before} became {after}")

    for meters in (50, 25, -25):
        guest.send("ahead", target, meters)
        time.sleep(3)
        for game in games:
            hang(game, f"{meters} m in front")
    for case, gap, speed in (("during an approach", 0.4, 0.15), ("while the ports touch", 0, 0.02)):
        for game in games:
            line_up(guest, target)
            guest.send("approach", target, gap, speed)
            time.sleep(1)
            hang(game, case)


def watch_beside(games):
    """B's station is 30 m behind A's in orbit, and the clock of B is a bit off. B switches to A's station to watch it. B's own station stays
    whole and where it is for both."""
    pilot, watcher = games
    to_orbit(pilot, 120)
    to_orbit(watcher, 120)
    rendezvous(pilot, watcher)
    target, own = active(pilot)["id"], active(watcher)["id"]
    before = agree(games, "both see two vessels", 20, two_vessels)
    for off in (-0.02, 0.02, -0.3, 0.3):
        watcher.send("ahead", target, -30)
        time.sleep(4)
        watcher.send("behind", off)
        wait("B watches", 10, lambda: watcher.send("switch", target), watcher)
        seen = {game.name: [] for game in games}
        until = time.time() + 4
        while time.time() < until:
            for game in games:
                seen[game.name] += [round(meters, 1) for meters in game.send("distances")["pairs"].values()]
        debris = [game.send("debris") for game in games]
        for name, meters in seen.items():
            print(f"     the clock of B is {off * 1000:.0f} ms off: for {name} {min(meters)} to {max(meters)} m apart, debris: {debris}", flush=True)
        after = agree(games, "both see two vessels", 20, two_vessels)
        if after != before or any(debris) or any(abs(m - 30) > 3 for meters in seen.values() for m in meters):
            raise AssertionError(f"{before} became {after}")
        watcher.send("behind", 0)
        wait("B may leave", 10, lambda: watcher.send("switch", own), watcher)
        wait("B flies the own station", 20, lambda: all(vessels(game)[own]["control"] == f"Player{watcher.name}" for game in games))


def claw(games, owned=False, hang=()):
    """A grabs B's vessel with a claw and lets it go again. A's vessel is the one that remains, then B's, and at last nobody controls
    B's vessel. The claw holds the cabin or a docking port."""
    grabber, other = games
    to_orbit(other, 120)
    to_orbit(grabber, 120, craft_with_claw(grabber))
    rendezvous(other, grabber)
    mine, theirs = active(grabber)["id"], active(other)["id"]

    def claw_is(state, seen_by=games):
        try:
            wait(f"the claw is {state}", 15, lambda: all(game.send("claws") == [state] for game in seen_by))
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {[game.send('claws') for game in games]}") from None

    grabber.send("arm")
    claw_is("Ready", [grabber])  # without graphics it does not open in the other game
    def grabs():
        if owned:
            other.send("acceptdocking")
        return grabber.send("claws") == ["Grappled"]

    rounds = [("Lander", grabber, other), ("Lander", grabber, other, "port"), ("Station", other, grabber, "port")]
    for vessel_type, pilot, passenger, *place in rounds + ([] if owned else [("Station", None, None)]):
        set_type(games, theirs, vessel_type)
        if pilot is None:
            other.send("eva")
            wait("nobody controls B's vessel", 20, lambda: vessels(grabber)[theirs]["control"] is None, grabber)
        before = agree(games, "both see the same vessels", 20, lambda v: len(crew_and_parts(v)) == (2 if pilot else 3) and crew_and_parts(v))
        for attempt in (1, 2, 3):  # as in dock()
            line_up(grabber, theirs, "lineupclaw", *place)
            print(f"     grabs a {vessel_type}: {grabber.send('grab', theirs, 0.4, 0.15, *place)}")
            try:
                wait("the claw grabs", 10 if owned else 30, grabs, grabber)
                print(f"     grabbed at attempt {attempt}")
                break
            except TimeoutError:
                if not owned or attempt == 3 or len(vessels(grabber)) < len(before) or grabber.send("wasrefused"):
                    raise
        grabbed = agree(games, "both see that they are one", 30, lambda v: len(crew_and_parts(v)) == len(before) - 1 and crew_and_parts(v))
        remains = mine if vessel_type == "Lander" else theirs
        if total(grabbed) != total(before) or remains not in grabbed:
            raise AssertionError(f"{before} became {grabbed}")
        claw_is("Grappled")
        flies = pilot or grabber
        wait(f"{flies.name} flies it", 15, lambda: all(vessels(game)[remains]["control"] == f"Player{flies.name}" for game in games))
        time.sleep(3)

        flies.send("release", *hang)
        # KSP does not know the port of a grabbed part as docked, and the others must not either.
        for game in games:
            ports_are(game, {"Ready"})
        apart = agree(games, "both see them apart", 30, lambda v: len(crew_and_parts(v)) == len(before) and crew_and_parts(v))
        if total(apart) != total(before) or sorted(p for p, _ in apart.values()) != sorted(p for p, _ in before.values()):
            raise AssertionError(f"{before} became {apart}")
        new, = set(apart) - set(before)
        flies.send("retreat", new, 30)
        claw_is("Ready")
        if vessel_type == "Lander":
            theirs = new
        else:
            mine = new
        if pilot:
            wait(f"{passenger.name} controls the own vessel again", 30, lambda: active(passenger)["id"] == new
                 and active(passenger)["control"] == f"Player{passenger.name}", passenger)
        print(f"     released: {apart}")


def fall_behind(slow, other, seconds):
    """Holds the clock of one game behind, as after a hitch."""
    slow.send("behind", seconds)
    seen = []

    def behind():
        seen[:] = [game.send("clock")["difference"] for game in (slow, other)]
        return abs(seen[1] - seen[0] - seconds) < 0.04

    try:
        wait(f"the clock of {slow.name} is {seconds} s behind", 45, behind)  # LMP slows the game down to 85 % at most
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {seen}") from None


def fall_far_behind(slow, other, seconds):
    """Holds the clock of one game more than so many seconds behind. How far exactly does not matter for what is shown at the moment of the
    positions, and a slow machine cannot hold it: its game falls back further, until LMP sets the clock at 3.5 s."""
    slow.send("behind", seconds + 1)
    wait(f"the clock of {slow.name} is {seconds} s behind", 60, lambda: other.send("clock")["ut"] - slow.send("clock")["ut"] > seconds, slow)


def dock_behind(games):
    """B docks to A, whose clock is behind. First without vessels that belong to an agency, then with them."""
    host, guest = games
    try:
        for owned in (False, True):
            if owned:
                for game in games:
                    to_space_center(game)
                server.clear()
                restart_server(games, AgencyVesselOwnership="true")
            to_orbit(host, 120)
            to_orbit(guest, 120)
            rendezvous(host, guest)
            station = active(host)["id"]
            set_type(games, active(guest)["id"], "Lander")
            # The server takes more than a second to approve the docking of owned vessels.
            fall_behind(host, guest, 2.5 if owned else 0.3)
            before = agree(games, "both see two vessels", 20, two_vessels)
            dock(guest, station, host if owned else None)
            time.sleep(3)
            after = agree(games, "both see one vessel", 20, one_vessel)
            print(f"     owned vessels {owned}: {after}")
            if total(after) != total(before) or list(after) != [station]:
                raise AssertionError(f"{before} became {after}")
            for game in games:
                in_flight = game.send("status")
                if in_flight["lmp"] != "Running" or in_flight["scene"] != "FLIGHT":
                    raise AssertionError(f"{game.name} was thrown out: {in_flight}")
            host.send("undock")
            apart = agree(games, "both see two vessels", 30, two_vessels)
            if total(apart) != total(before):
                raise AssertionError(f"{before} became {apart}")
            host.send("behind", 0)
            other, = set(apart) - {station}
            host.send("retreat", other, 30)
            wait("the guest flies the own vessel again", 30, lambda: active(guest)["id"] == other
                 and active(guest)["control"] == f"Player{guest.name}", guest)
    finally:
        host.send("behind", 0)


def dock_refused(games):
    """Vessels that belong to agencies, and the server sees a docking differently than the player who docked. First it refuses it:
    both players get two vessels again, stay connected and can dock afterwards. Then a version of the station from before the docking
    comes late, a part breaks off before the server answered, and at last the player leaves the flight before that."""
    host, guest = games

    def in_flight():
        for game in games:
            status = game.send("status")
            if status["lmp"] != "Running" or status["scene"] != "FLIGHT":
                raise AssertionError(f"{game.name} was thrown out: {status}")

    restart_server(games, AgencyVesselOwnership="true")
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    station, ship = active(host)["id"], active(guest)["id"]
    set_type(games, ship, "Lander")
    before = agree(games, "both see two vessels", 20, two_vessels)

    guest.send("losepermission")
    dock(guest, station, host, lambda: not guest.send("dockingfault"))
    wait("the guest has the own vessel again", 20, lambda: active(guest)["id"] == ship and active(guest)["control"] == "PlayerB", guest)
    again = agree(games, "both see two vessels again", 20, two_vessels)
    print(f"     refused: {again}, ports {guest.send('ports')}")
    in_flight()
    if again != before:
        raise AssertionError(f"{before} became {again}")

    time.sleep(10)
    guest.send("retreat", station, 30)
    time.sleep(3)
    guest.send("oldcopy", station)
    dock(guest, station, host)
    if guest.send("dockingfault"):
        raise AssertionError("the old copy did not come")
    time.sleep(3)
    after = agree(games, "both see one vessel", 20, one_vessel)
    in_flight()
    if total(after) != total(before) or list(after) != [station]:
        raise AssertionError(f"{before} became {after}")
    host.send("undock")
    apart = agree(games, "both see two vessels", 30, two_vessels)

    guest.send("retreat", station, 30)
    time.sleep(3)
    launched = host.send("agency")["launched"]
    host.send("breakoff")
    other, = set(apart) - {station}
    dock(host, other, guest)
    if host.send("dockingfault"):
        raise AssertionError("nothing broke off")
    parts = sum(p for p, _ in before.values())

    def seen(game):
        return {vessel: v["parts"] for vessel, v in vessels(game).items()}, game.send("debris")

    try:
        wait("both see that a part broke off", 30, lambda: seen(host) == seen(guest)
             and [list(v.values()) for v in seen(host)] == [[parts - 1], [1]])
    finally:
        print(f"     broke off: {seen(host)}, {seen(guest)}")
    in_flight()
    if host.send("agency")["launched"] != launched:
        raise AssertionError(f"the debris counts as a launch: {launched} became {host.send('agency')['launched']}")

    host.send("undock")
    apart = agree(games, "both see two vessels", 30, two_vessels)
    other, = set(apart) - {station}
    host.send("retreat", other, 30)
    time.sleep(3)
    host.send("lateanswer", 10)
    dock(host, other, guest, lambda: not host.send("dockingfault"))
    to_space_center(host)
    print(f"     A left before the answer: {host.send('pilot', station)} flies the station")
    time.sleep(10)
    wait("A gives the station up", 10, lambda: all(game.send("pilot", station) != f"Player{host.name}" for game in games))


def stand_beside_rover(driver, walker):
    """Answers the ids of the rover and the kerbal, and the names of the crew that walks."""
    launch(driver, "SPH/Prospector Rover.craft", "Runway")
    crew = launch(walker, "VAB/Jumping Flea.craft", "LaunchPad")
    rover = active(driver)["id"]
    wait("the walker loads the rover", 30, lambda: vessels(walker).get(rover, {}).get("loaded"), walker)
    own = walker.send("eva")
    time.sleep(3)
    walker.send("stand", 4, 0, rover)

    def standing():
        time.sleep(0.5)
        return (vessels(walker)[own]["eva"]["state"] or "").startswith("Idle")

    wait("the kerbal stands beside the rover", 30, standing, walker)
    return rover, own, crew


def seat_and_gone(games):
    """B's connection ends right after the kerbal sat down, before the rover with the kerbal was sent. Nobody is lost."""
    driver, walker = games
    rover, own, _ = stand_beside_rover(driver, walker)
    before = agree(games, "both see the rover, the rocket and the kerbal", 20, lambda v: len(crew_and_parts(v)) == 3 and crew_and_parts(v))
    walker.send("sitdown", rover, 0.2)
    time.sleep(1)
    print(f"     A sees meanwhile: {list(crew_and_parts(vessels(driver)).values())}")
    wait("the server gives the kerbal back", 20, lambda: crew_and_parts(vessels(driver)) == before, driver)
    main_menu(walker)
    join(walker)
    walker.send("scene", "TRACKSTATION")
    walker.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait("B finds the kerbal again", 30, lambda: crew_and_parts(vessels(walker)) == before, walker)
    print(f"     afterwards: {list(before.values())}")


def seat(games):
    """B's kerbal sits down on A's rover and leaves the seat again. Both games must know that the seat is taken."""
    driver, walker = games
    rover, own, crew = stand_beside_rover(driver, walker)
    parts = vessels(walker)[rover]["parts"]
    taken = [game.send("seated") for game in games]
    walker.send("sitdown", rover)

    def everybody(kerbals, rover_parts):
        return all(sorted(game.send("seated")) == sorted(taken[0] + kerbals) and vessels(game)[rover]["parts"] == rover_parts for game in games)

    def expect(what, kerbals, rover_parts):
        try:
            wait(what, 20, lambda: everybody(kerbals, rover_parts))
        except TimeoutError as error:
            seen = {game.name: (game.send("seated"), crew_and_parts(vessels(game)), game.send("status")) for game in games}
            raise TimeoutError(f"{error}: {seen}") from None

    expect("both see the kerbal in the seat", crew, parts + 1)
    time.sleep(3)
    expect("the kerbal is still in the seat", crew, parts + 1)
    print(f"     seated: {[game.send('seated') for game in games]}, control: {active(driver)['control']}")
    driver.send("leaveseat", crew[0])  # the one who controls the rover
    expect("both see the empty seat", [], parts)
    agree(games, "both see the kerbal beside the rover", 20, lambda v: sorted(k for x in v.values() if x["type"] == "EVA" for k in x["crew"]))


def rejoin(games):
    """A leaves in flight and comes back; the vessel and its crew are still there for both, and A can fly it again."""
    leaver, stayer = games
    launch(stayer, "VAB/Jumping Flea.craft", "Runway")
    crew = launch(leaver, "VAB/Jumping Flea.craft", "LaunchPad")
    own = active(leaver)["id"]
    agree(games, "both see both vessels", 30, two_vessels)
    leaver.send("disconnect")
    stayer.until("sees the player leave", 30, lambda s: f"Player{leaver.name}" not in s["players"])
    if vessels(stayer).get(own, {}).get("crew") != crew:
        raise AssertionError(f"the vessel lost its crew when the player left: {vessels(stayer).get(own)}")
    join(leaver)
    fly(leaver, own)
    agree(games, "both see both vessels again", 30, two_vessels)
    if active(leaver)["crew"] != crew or active(leaver)["control"] != f"Player{leaver.name}":
        raise AssertionError(f"the player does not control the vessel: {active(leaver)}")


def fly(game, vessel):
    game.send("scene", "TRACKSTATION")
    game.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait(f"{game.name} finds the vessel", 30, lambda: vessel in vessels(game), game)
    time.sleep(2)
    game.send("fly", vessel)
    game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    time.sleep(3)


def restart_server(games, new_universe=False, config=None, **settings):
    server.restart(new_universe, config, **settings)
    for game in games:
        main_menu(game)
        join(game)
        threads = re.findall(r"Receive thread (started|exited)", game.log.read_text(errors="replace"))
        if threads.count("started") != threads.count("exited") + 1:
            raise AssertionError(f"{game.name} reads the messages of the server with several threads, so their order can change: {threads}")


def begin_like_the_first(games, config, new_universe):
    """The settings of the run, everybody at the space center, no vessels and every kerbal at home. So a scenario may change the settings of
    the server, and leave the games as they are."""
    if new_universe or server.config() != config:
        restart_server(games, new_universe, config)
    for game in games:
        if game.send("status")["lmp"] != "Running":
            main_menu(game)
            join(game)
        to_space_center(game)
    server.clear()
    for game in games:
        game.send("crewhome")


def restart(games):
    """The server restarts during a flight. Everybody can join again; vessels, crew and time go on."""
    launch(games[1], "VAB/Jumping Flea.craft", "Runway")
    launch(games[0], "VAB/Jumping Flea.craft", "LaunchPad")
    before = agree(games, "both see both vessels", 30, two_vessels)
    own = [active(game)["id"] for game in games]
    clock = games[0].send("status")["ut"]
    time.sleep(3)
    restart_server(games)
    for game, vessel in zip(games, own):
        fly(game, vessel)
    after = agree(games, "both see both vessels again", 30, two_vessels)
    times = []

    def same_time():
        times[:] = [game.send("status")["ut"] for game in games]
        return max(times) - min(times) <= 2

    try:
        wait("the clocks meet after loading", 20, same_time)
    except TimeoutError as error:
        raise AssertionError(f"{error}: {times}") from None
    print(f"     clock: {clock:.0f} s before, {[round(t) for t in times]} s after")
    if after != before:
        raise AssertionError(f"{before} became {after}")
    if min(times) < clock:
        raise AssertionError("the clock went back")
    pilots = [active(game)["control"] for game in games]
    if pilots != [f"Player{game.name}" for game in games]:
        raise AssertionError(f"the players do not control their vessels: {pilots}")


def goback(games):
    """The host saves a restore point. Then A's rocket is destroyed with its crew and A launches another one. The host goes back:
    the first rocket and its kerbal are there again for both, the second one never was, and the clock is that of the point. The games
    join again by themselves."""
    pilot, other = games
    launch(other, "VAB/Jumping Flea.craft", "Runway")
    crew = launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    own = [active(game)["id"] for game in games]
    before = agree(games, "both see both vessels", 30, two_vessels)
    time.sleep(3)
    server.command("/savepoint before the crash", "Restore point before the crash saved")
    saved, saved_at = pilot.send("status")["ut"], time.time()

    pilot.send("crash")
    wait(f"{other.name} sees that the rocket is gone", 30, lambda: own[0] not in vessels(other), other)
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    second = active(pilot)["id"]
    wait(f"{other.name} sees the second rocket", 30, lambda: second in vessels(other), other)
    time.sleep(3)

    went_back = time.time()
    server.command("/goback before the crash", "All systems up and running")
    expect_clock_stood_still(come_back(games, late=other), saved, 3)
    for game, vessel in zip(games, own):
        fly(game, vessel)
    after = agree(games, "both see both vessels again", 30, two_vessels)
    times, now = [game.send("status")["ut"] for game in games], time.time()
    print(f"     {went_back - saved_at:.0f} s after the point the server went back, {now - went_back:.0f} s later the clocks are "
          f"{[round(t - saved) for t in times]} s after the point, crew {active(pilot)['crew']}")
    if after != before or active(pilot)["crew"] != crew:
        raise AssertionError(f"{before} became {after}")
    if not 0 < min(times) - saved < now - went_back or max(times) - min(times) > 2:
        raise AssertionError("the time is not that of the point")


def quicksave_point():
    """The universal time of the newest quicksave and the places of the players, as the server wrote them."""
    zips = sorted((server.data / "RestorePoints").glob("*(quicksave by *).zip"))
    lines = zipfile.ZipFile(zips[-1]).read("Universe/RestorePoint.txt").decode().splitlines()
    info = dict(line.split(" = ", 1) for line in lines if " = " in line)
    return float(info["UniversalTime"]), {name[6:]: place for name, place in info.items() if name.startswith("Place.")}


def save_together(player, games, watch=lambda: None):
    """F5. Everybody hears it, and KSP does not save anything itself."""
    before = server.log.read_text(errors="replace").count("(quicksave by")
    player.send("hold", "QUICKSAVE", 0.1)
    wait("the server saves", 15, lambda: watch() or server.log.read_text(errors="replace").count("(quicksave by") > before)
    if any((game.install / "saves/LunaMultiplayer/quicksave.sfs").exists() for game in games):
        raise AssertionError("KSP made a quicksave of its own")
    return quicksave_point()


def ask_to_go_back(asker, games, answer):
    """Holds F9, and the others answer in the window, or the asker who is alone."""
    asker.send("hold", "QUICKLOAD", 1.5)
    for game in games:
        if game is not asker or len(games) == 1:
            wait(f"{game.name} is asked", 10, lambda: game.send("goback")["missing"] == [f"Player{game.name}"], game)
            game.send("goback", answer)


def go_back(asker, games, answer, late=None, meanwhile=None):
    """Asks, and waits until everybody is back or the asker has heard no."""
    ask_to_go_back(asker, games, answer)
    if answer == "Decline":
        wait(f"{asker.name} hears no", 10, lambda: asker.send("goback")["state"] == "Idle", asker)
        return None
    return come_back(games, late, meanwhile)


def come_back(games, late=None, meanwhile=None):
    """Waits until everybody is back in an earlier universe and the clock runs. Returns what each game showed while it stood still.
    The late one hangs for ten seconds on the way, so the others have to wait, or longer when somebody does something meanwhile."""
    for game in games:
        wait(f"{game.name} leaves", 20, lambda: game.send("goback")["underway"], game)
    started, seen, back, hangs_until = time.time(), {game.name: [] for game in games}, {}, None

    def everybody_is_back():
        nonlocal hangs_until, meanwhile
        if hangs_until and meanwhile and len(back) == len(games) - 1:
            meanwhile()
            meanwhile = None
        if hangs_until and time.time() < hangs_until:
            asked = [game for game in games if game is not late]
        else:
            asked = games
        for game in asked:
            state, status = game.send("goback"), game.send("status")
            if game is late and not hangs_until and status["scene"] == "SPACECENTER":
                seconds = 60 if meanwhile else 10
                game.send("hang", seconds)
                hangs_until = time.time() + seconds
                continue
            if not state["underway"] and status["lmp"] == "Running":
                back.setdefault(game.name, time.time() - started)
            # Until LMP runs in the first scene, KSP counts from zero.
            if state["holding"] and status["lmp"] == "Running" and status["scene"] in ("SPACECENTER", "FLIGHT") and \
                    status["sceneAge"] > 1 and (dump := game.send("dump")) and game.send("goback")["holding"]:
                seen[game.name].append({**dump, "at": time.time(), "paused": state["paused"]})
        return len(back) == len(games) and not any(game.send("goback")["holding"] for game in games)

    wait("everybody is back and the clock runs", 180, everybody_is_back)
    print(f"     back after {({name: round(seconds) for name, seconds in back.items()})} s")
    return seen


def flying(dump, vessel):
    return next(v for v in dump["vessels"] if v["id"] == vessel)


def expect_clock_stood_still(seen, saved, tolerance=0.05):
    """The clock shows the time of the point for as long as the games could be asked."""
    for name, dumps in seen.items():
        times = [d["ut"] for d in dumps]
        if times:
            print(f"     {name} saw the clock stand still for {dumps[-1]['at'] - dumps[0]['at']:.1f} s, {min(times) - saved:.2f} to {max(times) - saved:.2f} s after the save")
        if any(abs(t - saved) > tolerance for t in times) or times and max(times) - min(times) > 0.05:
            raise AssertionError(f"the clock of {name} did not stand still at {saved}: {times}")
    if not any(len(dumps) > 1 for dumps in seen.values()):
        raise AssertionError("nobody saw the clock stand still, so this proves nothing")


def quicksave(games):
    """A's rocket is on its way up and B is in orbit when A saves with F5. A crashes and B flies elsewhere. B refuses to go back once,
    then accepts: both are in their vessels again, at the time and place of the save, and the clock runs when both are there. Then the
    same with B at the space center and slow, so that A leaves the flight that waits and enters it again."""
    pilot, other = games
    to_orbit(other, 120)
    crew = launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    own = [active(game)["id"] for game in games]
    before = agree(games, "both see both vessels", 30, two_vessels)
    pilot.send("ignite")
    wait("the rocket is high enough to fall for a while", 30, lambda: active(pilot)["alt"] > 1500, pilot)
    samples = [pilot.send("dump")]
    saved, places = save_together(pilot, games, lambda: samples.append(pilot.send("dump")))
    while samples[-1]["ut"] < saved + 0.2:
        samples.append(pilot.send("dump"))
    print(f"     saved: {places}")
    if len(places) != 2 or not all(vessel in place and "pilot" in place for vessel, place in zip(own, (places["PlayerA"], places["PlayerB"]))):
        raise AssertionError(f"the save does not know where the players are: {places}")

    pilot.send("crash")
    wait(f"{other.name} sees that the rocket is gone", 30, lambda: own[0] not in vessels(other), other)
    other.send("orbit", 400)
    go_back(pilot, games, "Decline")
    seen = go_back(pilot, games, "Accept", late=other)
    expect_clock_stood_still(seen, saved)
    after = agree(games, "both see both vessels again", 30, two_vessels)
    if after != before:
        raise AssertionError(f"{before} became {after}")
    for game, vessel in zip(games, own):
        wait(f"{game.name} flies the own vessel", 20, lambda: active(game)["id"] == vessel and active(game)["control"] == f"Player{game.name}"
             and not active(game)["packed"], game)
    if active(pilot)["crew"] != crew:
        raise AssertionError(f"the crew {crew} is not alive again: {active(pilot)['crew']}")
    earlier, later = next(pair for pair in zip(samples, samples[1:]) if pair[0]["ut"] <= saved <= pair[1]["ut"])
    seconds, part = later["ut"] - earlier["ut"], (saved - earlier["ut"]) / (later["ut"] - earlier["ut"])
    was = {what: flying(earlier, own[0])[what] * (1 - part) + flying(later, own[0])[what] * part for what in ("lat", "lon", "alt", "srfSpeed")}
    # It climbs straight up and its speed grows evenly, so between two samples it is lower than on a straight line.
    was["alt"] -= (flying(later, own[0])["srfSpeed"] - flying(earlier, own[0])["srfSpeed"]) * seconds * part * (1 - part) / 2
    held = [flying(dump, own[0]) for dump in seen[pilot.name] if dump["scene"] == "FLIGHT" and dump["paused"]]
    now = held[-1]
    print(f"     the rocket was at {was['alt']:.0f} m with {was['srfSpeed']:.0f} m/s, and is {now['alt'] - was['alt']:.1f} m higher, {meters(now, was):.1f} m away "
          f"and {now['srfSpeed'] - was['srfSpeed']:.1f} m/s faster")
    if abs(now["alt"] - was["alt"]) > 15 or meters(now, was) > 15 or abs(now["srfSpeed"] - was["srfSpeed"]) > 15:
        raise AssertionError(f"another place or speed than at the save: {was}, {now}")
    if abs(active(other)["alt"] - 120_000) > 2_000:
        raise AssertionError(f"{other.name} is not in the orbit of the save: {active(other)['alt']:.0f} m")
    time.sleep(2)
    if active(pilot)["srfSpeed"] < 20:
        raise AssertionError(f"the rocket does not fly on: {active(pilot)}")

    to_space_center(other)
    stay = active(pilot)["id"]
    saved, places = save_together(other, games)
    print(f"     saved: {places}")
    time.sleep(3)

    def leaves_and_flies_again():
        fly(pilot, stay)
        state = pilot.send("goback")
        if not state["holding"] or not state["paused"]:
            raise AssertionError(f"the second flight does not wait: {state}")
        print("     A left the flight while the clock stood still, and the next one waits too")
    expect_clock_stood_still(go_back(other, games, "Accept", late=other, meanwhile=leaves_and_flies_again), saved)
    if other.send("status")["scene"] != "SPACECENTER" or pilot.send("status")["scene"] != "FLIGHT" or active(pilot)["id"] != stay:
        raise AssertionError(f"not where they were: {[game.send('status') for game in games]}")


def action_groups(games):
    """A switches the lights of a nearby vessel that A does not sit in. B must see it on that vessel, not on A's own."""
    pilot, watcher = games
    launch(pilot, "VAB/Jumping Flea.craft", "Runway")
    other = active(pilot)["id"]
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    own = active(pilot)["id"]
    watcher.send("scene", "TRACKSTATION")
    lights = {}

    def seen(all_vessels):
        lights.update({name: all_vessels[vessel]["lights"] for name, vessel in (("own", own), ("other", other)) if vessel in all_vessels})
        return lights

    wait("the pilot may change the other vessel", 30,
         lambda: other in vessels(pilot) and vessels(pilot)[other]["update"] == f"Player{pilot.name}", pilot)
    agree(games, "both see both vessels", 30, lambda v: {own, other} <= set(v))
    pilot.send("toggle", other, "Light")
    try:
        wait("the watcher sees the lights", 10, lambda: seen(vessels(watcher)).get("other"), watcher)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {lights}") from None
    print(f"     {watcher.name} sees the lights: {lights}")
    if lights["own"]:
        raise AssertionError("the lights changed on the wrong vessel")


def fairings(games):
    """The fairing of a nearby rocket opens while A flies another craft. B must see it on the rocket, and also when B joins again."""
    pilot, watcher = games
    launch(pilot, "VAB/ComSat Lx.craft", "LaunchPad")
    rocket = active(pilot)["id"]
    launch(pilot, "VAB/Jumping Flea.craft", "Runway")
    wait("the pilot may change the rocket", 30, lambda: vessels(pilot).get(rocket, {}).get("update") == f"Player{pilot.name}"
         and vessels(pilot)[rocket]["loaded"], pilot)
    walk_from_space_center([watcher])
    wait("the watcher loads the rocket", 30, lambda: vessels(watcher).get(rocket, {}).get("loaded"), watcher)
    closed = [vessels(game)[rocket]["fairings"] for game in games]
    pilot.send("openfairings", rocket)

    def is_open(game):
        return vessels(game).get(rocket, {}).get("fairings") == ["st_flight_deployed"]

    for game in games:
        wait(f"{game.name} sees the open fairing", 10, lambda: is_open(game), game)
    if closed != [["st_idle"]] * 2:
        raise AssertionError(f"the fairing was open before: {closed}")
    watcher.send("disconnect")
    join(watcher)
    watcher.send("scene", "TRACKSTATION")
    watcher.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait("the fairing is open for who joins later", 30, lambda: is_open(watcher), watcher)

    def sent(game):
        return game.log.read_text(errors="replace").count("Detected fairings deployed!")

    wait("KSP writes its log", 60, lambda: sent(pilot), pilot)
    print(f"     the fairing is open for both, also after {watcher.name} joined again, messages sent: {[sent(game) for game in games]}")
    if sent(watcher):
        raise AssertionError("the player who only watches told the others")


def same_mods(games):
    """The host makes the mods of A the ones that everybody needs, and everybody has to join again. A fits, and B reads what is wrong. With
    --mods it also shows that graphics stay optional."""
    owner, other = games

    def take_over(changes):
        before = server.log.read_text(errors="replace").count("To change that:")
        server.command(f"/requiremods Player{owner.name} {changes}")
        wait("the server writes the mods", 20, lambda: server.log.read_text(errors="replace").count("To change that:") > before)
        log = server.log.read_text(errors="replace")
        needed, free = (re.findall(rf"{line}: (.*)", log)[-1].strip().split(", ") for line in ("in the same version", "Up to each player"))
        print(f"     needed: {needed}, optional: {free}")
        for game in games:
            game.until("reads why the connection ended", 30, lambda s: s["lmp"] == "Disconnected" and "which mods everybody needs" in s["lmpStatus"])
            main_menu(game)
        return needed, free

    needed, free = take_over("+LmpTestHarness")
    if not {"LmpTestMod", "LmpTestHarness"} <= set(needed) or {"Waterfall", "Firefly", "FireflyAPI", "FreeIva"} & set(needed) \
            or {"B9PartSwitch", "ModuleManager"} & set(free):
        raise AssertionError("the wrong mods are required")
    join(owner)
    other.send("connect", "127.0.0.1", PORT)
    other.until("an answer", 120, lambda s: s["lmp"] == "Running" or s["lmp"] == "Disconnected" and "do not fit" in s["lmpStatus"])
    refused = other.send("status")
    print(f"     {other.name} reads: {refused['lmpStatus']}")
    if refused["lmp"] != "Disconnected" or "LmpTestMod is missing" not in refused["lmpStatus"] \
            or "LmpTestHarness: you have another file LmpTestHarness/LmpBrokenMod.dll" not in refused["lmpStatus"]:
        raise AssertionError(f"{other.name} was not told what is wrong: {refused}")
    launch(owner, "VAB/LmpModPart.craft", "LaunchPad")

    server.command(f"/requiremods Player{owner.name} -LmpTestMod -LmpTestHarness")
    owner.until("reads why the connection ended", 30, lambda s: s["lmp"] == "Disconnected" and "which mods everybody needs" in s["lmpStatus"])
    for game in games:
        main_menu(game)
        join(game)
    other.until("sees the other player", 30, lambda s: f"Player{owner.name}" in s["players"])


def assemblies(games):
    """LMP looks through all assemblies, also after another thread made one while they were listed, as the XML serializers do. KSP ended at
    once when it asked such an assembly for its types (exit code 9)."""
    for game in games:
        made, disguised = game.send("assemblies", 3000)
        print(f"     {game.name}: {disguised} of {made} new assemblies look like files")
        if not disguised:
            raise AssertionError("the fault did not come up, so this proves nothing")


def stolen_thread(games):
    """KSP's maneuver tool stops its calculation by ending a thread, long after somebody else works there: a connection attempt or a message
    of the other player."""
    for game in games:
        others_ended, stopped = game.send("stopcalculations")
        print(f"     {game.name}: ended the work of {others_ended} others, a calculation that runs {'stops' if stopped else 'goes on'}")
        if others_ended or not stopped:
            raise AssertionError("the maneuver tool ends the wrong thread")


def dlc(games):
    """A has a part of a DLC. The server plays without DLCs, so A cannot use it. When the server plays with that DLC, nobody
    without it can join."""
    owner = games[0]
    for craft, pocket in (("LmpDlcPart", False), ("LmpDlcCargo", False), ("Jumping Flea", True)):
        to_space_center(owner)
        owner.send("launch", f"VAB/{craft}.craft", "LaunchPad", *([DLC_PART] if pocket else []))
        time.sleep(3)
        owner.until("back at the space center", 60, in_space_center)
        refused = owner.send("refusedparts")
        print(f"     {craft}: {refused}")
        if len(refused or []) != 1 or "(DLC)" not in refused[0]:
            raise AssertionError("the part was not refused")
    owner.send("editor")
    owner.until("editor", 60, lambda s: s["scene"] == "EDITOR")
    time.sleep(3)
    hidden = owner.send("hiddenparts")
    print(f"     hidden in the editor: {hidden}")
    if set(hidden) != {DLC_PART, "PotatoRoid", "PotatoComet"}:  # KSP hides the asteroid and the comet
        raise AssertionError("the editor hides other parts")
    to_space_center(owner)
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")

    for setting, title in (("DlcBreakingGround", "Breaking Ground"), ("DlcMakingHistory", "Making History")):
        server.restart(**{"DlcBreakingGround": "false", "DlcMakingHistory": "false", setting: "true"})
        for game in games:
            main_menu(game)
            game.send("connect", "127.0.0.1", PORT)
            game.until(f"is refused without {title}", 60, lambda s: s["lmp"] == "Disconnected" and title in s["lmpStatus"])
            print(f"     {game.name}: {game.send('status')['lmpStatus']}")


def warp(games):
    """A proposes a warp, B accepts, the slowest decides, "warp here" ends at its target, and both always have the same time."""
    first, second = games
    for game in games:
        to_orbit(game, 3000)

    def clocks():
        return [game.send("clock") for game in games]

    def until_clocks(what, timeout, condition):
        seen = []

        def met():
            seen[:] = clocks()
            return condition(seen)
        try:
            wait(what, timeout, met)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {seen}") from None
        return seen

    def same_time(label):
        """After a loading screen or a hitch a game is up to 3.5 s behind. LMP makes up for 0.2 s of that per second."""
        time.sleep(1.5)
        started = time.time()

        def apart(seen):
            return abs(seen[0]["difference"] - seen[1]["difference"])

        seen = until_clocks(f"both have the same time after {label}", 20,
                            lambda c: apart(c) < 0.1 and all(x["rate"] == 1 and x["subspace"] != -1 for x in c))
        print(f"     {label}: {apart(seen) * 1000:.0f} ms apart after {time.time() - started:.0f} s")
        return seen[0]["ut"]

    same_time("before")
    first.send("rate", 4)
    until_clocks("B is asked", 5, lambda c: c[1]["state"] == "Proposed" and c[1]["missing"] == [f"Player{second.name}"])
    if any(c["rate"] != 1 for c in clocks()):
        raise AssertionError(f"the time runs before B has accepted: {clocks()}")
    second.send("rate", 1)
    until_clocks("both warp at 100x", 5, lambda c: all(x["state"] == "Warping" and x["rate"] == 100 for x in c))
    behind = max(abs(x["planned"]) for _ in range(10) for x in clocks())
    print(f"     at 100x: at most {behind:.1f} s behind the plan")
    if behind > 100 * 0.2:
        raise AssertionError("a game does not follow the plan")

    second.send("rate", 2)
    until_clocks("both at 10x, because B slowed down", 5, lambda c: all(x["rate"] == 10 and x["slowest"] == f"Player{second.name}" for x in c))
    second.send("rate", 0)
    until_clocks("B stopped it for both", 5, lambda c: all(x["state"] == "Idle" and x["index"] == 0 for x in c))
    same_time("a stop")

    first.send("escape")
    time.sleep(3)
    days = 100 * 6 * 3600
    target = clocks()[0]["ut"] + days
    first.send("warpto", target)
    until_clocks("B is asked again", 5, lambda c: c[1]["state"] == "Proposed")
    second.send("rate", 1)
    until_clocks("the warp of 100 days ends", 90, lambda c: all(x["notice"] == "Arrived" and x["index"] == 0 for x in c))
    past = same_time("100 days") - target
    print(f"     {past:.1f} s after the target")
    if not 0 < past < 10:
        raise AssertionError(f"the warp ended {past} s after its target")

    ship = active(first)["id"]
    if vessels(first)[ship]["body"] != "Sun":
        raise AssertionError(f"A's vessel did not leave Kerbin: {vessels(first)[ship]}")
    wait("B sees A's vessel around the Sun", 20, lambda: vessels(second)[ship]["body"] == "Sun", second)

    second.send("rate", 3)
    until_clocks("A is asked", 5, lambda c: c[0]["state"] == "Proposed")
    first.send("hold", "TIME_WARP_STOP", 0.2)
    until_clocks("A declines", 5, lambda c: all(x["state"] == "Idle" and x["notice"] == "Declined" for x in c))

    second.send("disconnect")
    first.until("B is gone", 30, lambda s: f"Player{second.name}" not in s["players"])
    first.send("rate", 3)
    wait("A alone warps at once", 5, lambda: first.send("clock")["rate"] == 50, first)
    join(second)
    until_clocks("the newcomer warps along", 10, lambda c: all(x["rate"] == 50 for x in c))
    first.send("rate", 0)
    until_clocks("the warp ends for both", 5, lambda c: all(x["state"] == "Idle" for x in c))
    same_time("joining during a warp")


def fasttime(games):
    """Two rockets sink on their parachutes, where a warp on rails is not possible. A asks for 3x and B accepts: for 20 s both games
    simulate three times as fast. Afterwards the clocks agree, and both see both rockets in the same places. Then B's computer is too
    slow, and time runs normally for both instead of leaving B behind."""
    first, second = games
    for game, site in zip(games, ("LaunchPad", "Runway")):
        launch(game, "VAB/Jumping Flea.craft", site)
    own = [active(game)["id"] for game in games]
    before = agree(games, "both see two vessels", 20, two_vessels)
    for game in games:
        game.send("sink", 3000)
    for game in games:
        wait(f"{game.name} sinks slowly", 60, lambda: active(game)["alt"] > 1000 and 1 < active(game)["srfSpeed"] < 15, game)

    def clocks():
        return [game.send("clock") for game in games]

    def places():
        """How far each rocket is from where its own game has it, for the other player."""
        return [math.dist((0, mine["alt"]), (meters(mine, theirs), theirs["alt"])) for mine, theirs in
                ((see(owner, vessel), see(watcher, vessel)) for owner, watcher, vessel in ((first, second, own[0]), (second, first, own[1])))]

    def same_time_and_place(label):
        wait(f"both have the same time after {label}", 20, lambda: (c := clocks()) and abs(c[0]["difference"] - c[1]["difference"]) < 0.1
             and all(x["rate"] == 1 and x["index"] == 0 and x["subspace"] != -1 for x in c))
        time.sleep(1)
        seen, far, heights = clocks(), places(), [active(game)["alt"] for game in games]
        print(f"     {label}: clocks {abs(seen[0]['difference'] - seen[1]['difference']) * 1000:.0f} ms apart, the rockets are {heights[0]:.0f} and "
              f"{heights[1]:.0f} m high, and {far[0]:.1f} and {far[1]:.1f} m from there for the other player")
        # They sink with 7 m/s, are asked one after the other, and LMP shows the other one a quarter of a second later.
        if max(far) > 10:
            raise AssertionError(f"not the same places after {label}: {far}")
        if agree(games, "both still see both rockets", 10, two_vessels) != before:
            raise AssertionError(f"{before} became {crew_and_parts(vessels(first))}")
        return heights

    def ask_for(index):
        wait("KSP has no other warp in the air", 10, lambda: first.send("clock")["mode"] == "LOW", first)
        first.send("rate", index)
        wait("B is asked", 5, lambda: second.send("clock")["missing"] == [f"Player{second.name}"], second)
        if any(c["rate"] != 1 for c in clocks()):
            raise AssertionError(f"time runs faster before B has accepted: {clocks()}")
        second.send("rate", 1)

    same_time_and_place("before")
    ask_for(2)
    wait("both run at 3x", 10, lambda: all(c["rate"] == 3 and c["mode"] == "LOW" for c in clocks()))
    started = [(time.time(), game.send("dump")) for game in games]
    worst, off = 0, []
    while time.time() - started[0][0] < 20:
        worst = max(worst, *(abs(c["planned"]) for c in clocks()))
        off.append([round(meters, 1) for meters in places()])
        for game in games:
            if any(not v["loaded"] or v["packed"] for v in vessels(game).values() if v["id"] in own):
                raise AssertionError(f"{game.name} has a rocket on rails: {vessels(game)}")
    ended = [(time.time(), game.send("dump")) for game in games]
    speeds = [(late["ut"] - early["ut"]) / (then - at) for (at, early), (then, late) in zip(started, ended)]
    sinks = [(flying(early, v)["alt"] - flying(late, v)["alt"]) / (late["ut"] - early["ut"]) for (_, early), (_, late), v in zip(started, ended, own)]
    print(f"     for 20 s time ran {speeds[0]:.2f}x and {speeds[1]:.2f}x as fast, at most {worst:.2f} s from the plan. The rockets sank with {sinks[0]:.1f} "
          f"and {sinks[1]:.1f} m/s of game time, and were up to {max(map(max, off)):.1f} m from their place for the other player")
    if any(abs(speed - 3) > 0.15 for speed in speeds) or worst > 1:
        raise AssertionError("the games did not follow the plan")
    if any(not 3 < sink < 15 for sink in sinks) or max(map(max, off)) > 25:
        raise AssertionError(f"the rockets did not move as they should, off by {off}")
    second.send("rate", 0)
    wait("B stopped it for both", 5, lambda: all(c["state"] == "Idle" for c in clocks()))
    same_time_and_place("20 s at 3x")

    ask_for(3)
    wait("both run at 4x", 10, lambda: all(c["rate"] == 4 for c in clocks()))
    time.sleep(1)
    second.send("track", own[0])
    time.sleep(6)
    seen = second.send("tracked")
    second.send("track")
    sunk = [a[3] - b[3] for a, b in zip(seen, seen[1:])]
    usual = sorted(sunk)[len(sunk) // 2]
    jumps = sum(step > 4 * usual or step < -usual for step in sunk)
    print(f"     at 4x B sees A's rocket sink {usual:.2f} m in a frame, and jump in {jumps} of {len(sunk)} frames")
    if jumps > len(sunk) * 0.02:
        raise AssertionError("A's rocket jumps while the time runs faster")
    second.send("slow", 60)
    try:
        wait("B's computer slows down both", 40, lambda: all(c["state"] == "Warping" and c["rate"] == 1 and c["slowest"] == f"Player{second.name}" for c in clocks()))
    finally:
        second.send("slow", 0)
    first.send("rate", 0)
    wait("A stopped it for both", 5, lambda: all(c["state"] == "Idle" for c in clocks()))
    if min(same_time_and_place("a slow computer")) < 200:
        raise AssertionError("the rockets have landed, so this proves nothing")


def same_funds(game, other, agency_id):
    """The money in the game of a player is what the server says, and the other player's game knows it."""
    mine = game.send("agency")["funds"]
    return all(abs(mine - g.send("agency")["fundsOnServer"][agency_id]) < 1 for g in (game, other))


@in_new_universe
def bases(games):
    """Two agencies: each launches, and pays for itself. Needs --preset bases (or rivals)."""
    flea = "VAB/Jumping Flea.craft"
    start = {game.name: game.send("agency") for game in games}
    agency = {name: state["id"] for name, state in start.items()}
    if len(set(agency.values())) != len(games):
        raise AssertionError(f"the players are not in agencies of their own: {agency}")
    for game, other, site in ((*games, "LaunchPad"), (*reversed(games), "Runway")):
        others_funds = other.send("agency")["funds"]
        refused = game.send("clicksite", flea, site)
        if refused:
            raise AssertionError(f"{game.name} may not launch from the {site}: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait(f"{game.name}'s agency pays for the launch", 15, lambda: game.send("agency")["funds"] < start[game.name]["funds"], game)
        wait("the server knows the funds after the launch", 15, lambda: same_funds(game, other, agency[game.name]), game)
        funds = game.send("agency")["funds"]
        print(f"     {game.name} launched from the {site}: {start[game.name]['funds']:.0f} -> {funds:.0f} funds")
        if other.send("agency")["funds"] != others_funds:
            raise AssertionError(f"{other.name}'s funds changed from {others_funds} to {other.send('agency')['funds']}")
    crews = {game.name: {v["id"]: v["crew"] for v in game.send("dump")["vessels"]} for game in games}
    print(f"     crews: {list(crews[games[0].name].values())}")
    if crews[games[0].name] != crews[games[1].name] or not all(crews[games[0].name].values()):
        raise AssertionError(f"both must see who flies the craft of the other agency: {crews}")
    offered = [set(game.send("agency")["contracts"]) for game in games]
    print(f"     offered contracts: {[len(o) for o in offered]}, kerbals: {[game.send('agency')['kerbals'] for game in games]}")
    if not all(offered) or offered[0] & offered[1]:
        raise AssertionError("each agency needs contracts of its own")


@in_new_universe
def own_sites(games):
    """A server where the first to launch owns the site: each agency launches from its own one, and is refused on the other's. Needs
    --preset bases."""
    flea = "VAB/Jumping Flea.craft"
    restart_server(games, AgencyLaunchSitesPerAgency="true", AgencyClaimLaunchSites="true")
    sites = {}
    for game, other, site in ((*games, "LaunchPad"), (*reversed(games), "Runway")):
        refused = game.send("clicksite", flea, site)
        if refused:
            raise AssertionError(f"{game.name} may not launch from the free {site}: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        sites[site] = game.send("agency")["id"]
        same_sites(games, sites)
        to_space_center(other)
        refused_everywhere(other, flea, site)


@in_new_universe
def pad_in_use(games):
    """A craft of A's agency stands on the launch pad when B launches from it, and again when B's craft stands there, too. Nobody loses a
    craft or its crew, and nobody gets money for the other one's. Needs --preset bases (or rivals)."""
    a, b = games
    flea = "VAB/Jumping Flea.craft"
    start = {game.name: game.send("agency")["funds"] for game in games}

    def launch_beside(game):
        to_space_center(game)
        refused = game.send("clicksite", flea, "LaunchPad")
        if refused:
            raise AssertionError(f"{game.name} may not launch: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait(f"{game.name} has the vessel on the ground", 60, lambda: not active(game)["packed"], game)
        time.sleep(5)
        return active(game)

    def nothing_lost(what):
        funds = {game.name: game.send("agency")["funds"] for game in games}
        crews = {game.name: {i: v["crew"] for i, v in vessels(game).items()} for game in games}
        print(f"     {what}: funds {funds}, crews {crews}")
        if funds != paid:
            raise AssertionError(f"{what} the funds are {funds} instead of {paid}")
        if any(crews[game.name].get(ship["id"]) != ship["crew"] for game in games for ship in ships):
            raise AssertionError(f"{what} a craft or its crew is gone, there were {[(s['id'], s['crew']) for s in ships]}")

    with safety_bubble(games, 100):  # the default of the server
        ships = [launch_beside(a)]
        paid = {a.name: a.send("agency")["funds"], b.name: start[b.name]}
        cost = start[a.name] - paid[a.name]
        for game in (a, b):
            to_tracking_station(game)
        wait("B knows A's craft", 30, lambda: ships[0]["id"] in vessels(b), b)
        ships.append(launch_beside(b))
        paid[b.name] = start[b.name] - cost
        nothing_lost("after B's launch")
        if [v["id"] for v in vessels(b).values() if v["loaded"]] != [ships[1]["id"]]:
            raise AssertionError(f"another craft than the own one is loaded on the launch pad: {crew_and_parts(vessels(b))}")

        fly(a, ships[0]["id"])
        time.sleep(5)
        if active(a)["id"] != ships[0]["id"] or active(a)["control"] != f"Player{a.name}":
            raise AssertionError(f"A did not get back into the craft: {active(a)}")
        nothing_lost("with A back in the craft")
        a.send("situation", ships[1]["id"], "ORBITING")  # B's news to be in space can arrive before the craft leaves the pad for A
        time.sleep(1)
        if see(a, ships[1]["id"])["loaded"]:
            raise AssertionError("A loaded B's craft, which stands inside A's")
        b.send("orbit", 120)
        wait("B is in orbit", 30, lambda: active(b)["situation"] == "ORBITING" and not active(b)["packed"], b)
        paid[b.name] = b.send("agency")["funds"]
        for game in (b, a):
            to_tracking_station(game)
        wait("the server knows the funds", 15, lambda: same_funds(b, a, b.send("agency")["id"]), b)
        nothing_lost("after B left the launch pad")
        parts = [{ship["id"]: vessels(game)[ship["id"]]["parts"] for ship in ships} for game in games]
        if parts[0] != parts[1] or parts[0] != {ship["id"]: ship["parts"] for ship in ships}:
            raise AssertionError(f"a craft lost parts: {parts}")


def share_craft(owner, agency, shares):
    """After every new craft the game waits for the settings from the server, and the button says so. A player presses it again."""
    def pressed():
        try:
            owner.send("share", agency, shares)
        except RuntimeError as error:
            if "did not arrive yet" not in str(error):
                raise
            return False
        return True

    wait("the settings of who sees which craft", 10, pressed, owner)


def hidden_craft(games):
    """B watches a craft of A's agency. Meanwhile an admin removes another craft, and then A stops sharing its craft. B goes to the space
    center, and does not get the removed craft back from the save of before the flight. Needs --preset rivals."""
    owner, watcher = games
    agency = watcher.send("agency")["id"]
    if agency == owner.send("agency")["id"]:
        raise AssertionError("the players are in the same agency")
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    owner.send("orbit", 120)
    wait("the first craft is in orbit", 30, lambda: active(owner)["situation"] == "ORBITING" and not active(owner)["packed"], owner)
    removed = active(owner)["id"]
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    watched = active(owner)["id"]
    watcher.send("scene", "TRACKSTATION")
    watcher.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait(f"{watcher.name} has both craft", 30, lambda: {removed, watched} <= set(vessels(watcher)), watcher)
    hidden = [vessels(watcher)[craft]["visible"] for craft in (removed, watched)]
    share_craft(owner, agency, "true")
    wait(f"{watcher.name} sees both craft", 15, lambda: all(vessels(watcher)[craft]["visible"] for craft in (removed, watched)), watcher)
    fly(watcher, watched)
    watcher.until("spectating", 15, lambda s: s["spectating"])
    server.command("/clearvessels * orbiting * *")
    for game in games:
        wait(f"{game.name} loses the removed craft", 15, lambda: removed not in vessels(game), game)
    share_craft(owner, agency, "false")
    watcher.until("space center", 60, in_space_center)
    watcher.send("scene", "TRACKSTATION")
    watcher.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    time.sleep(3)
    left = vessels(watcher)
    print(f"     seen before sharing {hidden}, afterwards {watcher.name} has {[(v['situation'], v['visible']) for v in left.values()]}")
    if any(hidden) or set(left) != {watched} or left[watched]["visible"]:
        raise AssertionError(f"{watcher.name} has other craft than the server, or sees a hidden one: {left}")


NEW_AGENCY_FUNDS = 25000


def launch_like_a_player(game, site, kilometers):
    """A launch that costs funds. Puts the craft into orbit, which leaves the site empty and earns funds, and leaves the flight.
    Returns the craft and its crew."""
    to_space_center(game)
    refused = game.send("clicksite", "VAB/Jumping Flea.craft", site)
    if refused:
        raise AssertionError(f"{game.name} may not launch from the {site}: {refused}")
    game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    wait(f"{game.name} has the vessel on the ground", 60, lambda: not active(game)["packed"], game)
    game.send("orbit", kilometers)
    wait(f"{game.name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING" and not active(game)["packed"], game)
    craft = active(game)
    to_space_center(game)
    return craft["id"], craft["crew"]


def career(game):
    """What the agency of a player owns, in the player's game. The agency of a craft is only known when agencies own their craft."""
    state = game.send("agency")
    return {"id": state["id"], "funds": round(state["funds"]), "accepted": sorted(state["accepted"]), "kerbals": state["kerbals"],
            "craft": sorted(craft for craft, owner in state["craft"].items() if owner == state["id"])}


def careers_are(games, what, **expected):
    """Waits until every given game shows the expected career, and all the same one."""
    seen = {}

    def as_expected():
        seen.update({game.name: career(game) for game in games})
        return all(state == seen[games[0].name] and all(state[key] == value for key, value in expected.items()) for state in seen.values())

    try:
        wait(what, 20, as_expected)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: expected {expected}, seen {json.dumps(seen)}") from None
    print(f"     {what}: {seen[games[0].name]}", flush=True)
    return seen[games[0].name]


def changes_agency(game, change):
    """The server ends the connection of a player who changes the agency, and the player joins again."""
    change()
    main_menu(game)
    join(game)
    return game.send("agency")["id"]


def regroup(games):
    """Everybody starts alone. A founds a group, B joins it and leaves it again, and an admin dissolves it. Needs --preset bases."""
    founder, joiner = games
    start = {game.name: career(game) for game in games}
    first, first_crew = launch_like_a_player(founder, "LaunchPad", 120)
    second, second_crew = launch_like_a_player(joiner, "Runway", 140)
    careers_are([joiner], f"{joiner.name} alone", craft=[second])

    red = changes_agency(founder, lambda: founder.send("agencysend", "SendCreate", "Red Base"))
    own = {name: "Assigned" if name in first_crew else "Available" for name in start[founder.name]["kerbals"]}
    careers_are([founder], "the group of one", id=red, funds=NEW_AGENCY_FUNDS, craft=[first], kerbals=own)
    contract = founder.send("acceptcontract")
    paid = careers_are([founder], "the group has a contract", accepted=[contract])["funds"]

    joiner.send("agencysend", "SendJoinRequest", red)
    wait("the request arrives", 10, lambda: server.printed("JoinRequestPosted agency='Red Base'"))
    changes_agency(joiner, lambda: founder.send("agencysend", "SendApproveJoin", red, f"gametest-Player{joiner.name}"))
    both = {**own, **{name: "Assigned" for name in second_crew}}
    careers_are(games, "the group of two", id=red, funds=paid, craft=sorted((first, second)), kerbals=both, accepted=[contract])
    launch_like_a_player(joiner, "Runway", 160)
    third = career(joiner)
    careers_are(games, "after a launch by who joined", id=red, accepted=[contract], craft=third["craft"], kerbals=third["kerbals"])
    if len(third["craft"]) != 3 or third["funds"] == paid:
        raise AssertionError(f"the launch did not count for the group: {third}")
    fly(joiner, first)
    if active(joiner)["control"] != f"Player{joiner.name}":
        raise AssertionError(f"{joiner.name} may not fly the craft of the group: {active(joiner)}")
    to_space_center(joiner)

    solo = changes_agency(joiner, lambda: joiner.send("agencysend", "SendLeave"))
    alone = careers_are([joiner], f"{joiner.name} alone again", id=solo, funds=NEW_AGENCY_FUNDS, craft=[], accepted=[])
    if len(alone["kerbals"]) != 4 or set(alone["kerbals"]) & set(third["kerbals"]) or solo == start[joiner.name]["id"]:
        raise AssertionError(f"not a new agency: {alone}")
    careers_are([founder], "the group without the one who left", **third)

    dissolved = changes_agency(founder, lambda: server.command("/deleteagency \"Red Base\" --force"))
    left = careers_are([founder], "after the group was dissolved", id=dissolved, funds=NEW_AGENCY_FUNDS, accepted=[])
    crews = {game.name: {v["id"]: v["crew"] for v in vessels_from_station(game).values()} for game in games}
    print(f"     crews: {crews}")
    if any(sorted(crews[game.name]) != third["craft"] or not all(crews[game.name].values()) for game in games):
        raise AssertionError(f"craft or crews are gone: {crews}, {left}")
    for game, site, kilometers in ((founder, "LaunchPad", 180), (joiner, "Runway", 200)):
        craft, _ = launch_like_a_player(game, site, kilometers)
        careers_are([game], f"{game.name} launches again", craft=[craft])


def to_tracking_station(game):
    game.send("scene", "TRACKSTATION")
    game.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")


def vessels_from_station(game):
    to_tracking_station(game)
    time.sleep(12)  # the server sends missing vessels when a client asks, every 10 s
    return vessels(game)


def presets(games):
    """The host goes from one shared base to separate bases, back, and to separate bases again. Needs --preset sharedbase."""
    keeper, other = games

    def switch(preset):
        server.command(f"/preset {preset}")
        time.sleep(1)
        restart_server(games)

    first, first_crew = launch_like_a_player(keeper, "LaunchPad", 120)
    contract = keeper.send("acceptcontract")
    shared = careers_are(games, "the shared base", accepted=[contract])
    if shared["kerbals"][first_crew[0]] != "Assigned":
        raise AssertionError(f"{first_crew} is not aboard: {shared}")

    switch("bases")
    same = {key: shared[key] for key in ("id", "funds", "accepted", "kerbals")}
    careers_are(games, "together in separate bases", craft=[first], **same)
    solo = changes_agency(other, lambda: other.send("agencysend", "SendLeave"))
    own = career(other)
    second, second_crew = launch_like_a_player(other, "Runway", 140)
    careers_are([other], f"{other.name}'s own base", id=solo, craft=[second], accepted=[])
    careers_are([keeper], "the shared base without it", craft=[first], **same)
    if own["funds"] != NEW_AGENCY_FUNDS or set(own["kerbals"]) & set(shared["kerbals"]):
        raise AssertionError(f"not a new agency: {own}")

    switch("sharedbase")
    careers_are([keeper], "the shared base is back", id=shared["id"], funds=shared["funds"], accepted=[contract])
    log = server.log.read_text(errors="replace")
    command = re.findall(r"in '.*?': (/moveplayeragency .+)", log)[-1].strip()
    print(f"     the server says how to bring {other.name} back: {command}")
    changes_agency(other, lambda: server.command(command))
    everybody = {name: "Assigned" if name in first_crew + second_crew else "Available" for name in {**shared["kerbals"], **own["kerbals"]}}
    careers_are(games, "together again", id=shared["id"], funds=shared["funds"], accepted=[contract], kerbals=everybody)

    switch("bases")
    careers_are(games, "together in separate bases again", id=shared["id"], funds=shared["funds"], accepted=[contract], kerbals=everybody,
                craft=sorted((first, second)))
    fly(other, second)
    if active(other)["control"] != f"Player{other.name}" or active(other)["crew"] != second_crew:
        raise AssertionError(f"{other.name} lost the craft or its crew: {active(other)}")


def refused_everywhere(game, craft, site):
    """The click in the space center is refused, and so is the last step, which every way to launch ends in."""
    print(f"     {game.name} is told: {game.send('clicksite', craft, site)}")
    try:
        game.send("launch", craft, site)
    except RuntimeError as error:
        if "The launch was refused" not in str(error):
            raise
    else:
        raise AssertionError(f"{game.name} launched from the {site} of the other agency")


def sharedbase(games):
    """One agency: whoever launches, both have the same funds afterwards. Needs --preset sharedbase."""
    agency = {game.name: game.send("agency") for game in games}
    if len({state["id"] for state in agency.values()}) != 1:
        raise AssertionError(f"the players are in different agencies: {[state['id'] for state in agency.values()]}")
    funds = agency[games[0].name]["funds"]
    for game, site in zip(games, ("LaunchPad", "Runway")):
        refused = game.send("clicksite", "VAB/Jumping Flea.craft", site)
        if refused:
            raise AssertionError(f"{game.name} may not launch from the {site}: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        for g in games:
            wait(f"{g.name} sees the launch of {game.name} in the funds", 15, lambda: g.send("agency")["funds"] < funds - 1, g)
        after = [g.send("agency")["funds"] for g in games]
        print(f"     {game.name} launched from the {site}: {funds:.0f} -> {after} funds")
        if abs(after[0] - after[1]) > 1:
            raise AssertionError(f"the funds differ: {after}")
        funds = after[0]


def comes_aboard(game, station):
    """Flies to a station that another player flies, from the tracking station."""
    game.send("scene", "TRACKSTATION")
    game.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait(f"{game.name} finds the station", 30, lambda: station in vessels(game), game)
    time.sleep(2)
    game.send("fly", station)
    game.until("aboard", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"] and s["spectating"])


def station_with_both(games, craft=STATION, crew=4, site="LaunchPad"):
    """A brings a station with four kerbals to orbit, B flies to it from the tracking station. Waits until each has a kerbal."""
    pilot, passenger = games
    launch(pilot, craft, site, crew)
    pilot.send("orbit", 120)
    wait("the station is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
    station = active(pilot)["id"]
    comes_aboard(passenger, station)

    def each_has_a_kerbal():
        kerbals = {f"Player{g.name}": g.send("aboard")["own"] for g in games}
        others = [{k: v for k, v in kerbals.items() if k != f"Player{g.name}"} for g in games]
        return len(set(kerbals.values()) - {None}) == len(games) and all(g.send("aboard")["others"] == o for g, o in zip(games, others))

    wait("each player has a kerbal and knows the other's", 20, each_has_a_kerbal)
    wait("every kerbal sits in a seat in both games", 10, lambda: all(
        [c["inSeat"] for c in g.send("aboard")["crew"].values()] == [True] * crew for g in games))
    return station


def quicksave_alone(games):
    """A saves, then B launches a rocket and leaves. A alone cannot throw that away. After another save A goes back alone, but has to
    confirm it. The next time A stops on the way, and the clock runs."""
    pilot, other = games
    to_orbit(pilot, 120)
    stay = active(pilot)["id"]
    save_together(pilot, games)
    launch(other, "VAB/Jumping Flea.craft", "LaunchPad")
    other.send("disconnect")
    pilot.until("is alone", 30, lambda s: f"Player{other.name}" not in s["players"])
    pilot.send("hold", "QUICKLOAD", 1.5)
    wait("A hears that only the host can go back", 10, lambda: pilot.send("goback")["notice"] == "SomebodyAway", pilot)
    if pilot.send("goback")["state"] != "Idle":
        raise AssertionError(f"{pilot.name} goes back without {other.name}")

    saved, _ = save_together(pilot, [pilot])
    pilot.send("orbit", 400)
    go_back(pilot, [pilot], "Accept")
    if active(pilot)["id"] != stay or abs(active(pilot)["alt"] - 120_000) > 2_000 or len(vessels(pilot)) != 2:
        raise AssertionError(f"not the state of the second save: {vessels(pilot)}")

    ask_to_go_back(pilot, [pilot], "Accept")
    wait("A is on the server again, but not in the station", 60, lambda: (c := pilot.send("goback"))["holding"] and c["status"] == "Returning to your place", pilot)
    pilot.send("goback", "GiveUp")
    wait("the clock does not wait for somebody who does not come", 10, lambda: not (c := pilot.send("goback"))["holding"] and not c["underway"], pilot)
    join(other)


def press_revert(game, games, button, answer="Accept", late=None, meanwhile=None):
    """The player of the game presses KSP's button, and the others answer."""
    where = game.send("revert", button)
    for other in games:
        if other is not game or len(games) == 1:
            wait(f"{other.name} is asked", 10, lambda: other.send("goback")["missing"] == [f"Player{other.name}"], other)
            print(f"     {game.name} pressed '{button}' {where}, {other.name} is asked about {other.send('goback')['point']}")
            other.send("goback", answer)
    if answer == "Decline":
        wait(f"{game.name} hears no", 10, lambda: game.send("goback")["state"] == "Idle", game)
        return None
    return come_back(games, late, meanwhile)


def point_of(launch_it):
    """Launches, and returns the point that the server made before it and the universal time of that."""
    points = server.data / "RestorePoints"
    before = set(points.glob("*(launch of *).zip"))
    launch_it()
    new = [p for p in points.glob("*(launch of *).zip") if p not in before]
    if len(new) != 1:
        raise AssertionError(f"not one point for the launch: {new}")
    print(f"     {new[0].name}, {new[0].stat().st_size / 1000:.0f} KB")
    info = zipfile.ZipFile(new[0]).read("Universe/RestorePoint.txt").decode()
    return new[0], float(re.search(r"UniversalTime = (\S+)", info)[1])


def offers_to_revert(game):
    """KSP's buttons are there, and say how long ago the launch was."""
    offered = game.send("reverts")
    if not offered["launch"] or offered["editor"] != "VAB" or not 0 <= offered["secondsAgo"] < 200:
        raise AssertionError(f"KSP does not offer to revert: {offered}")


def back_in_orbit(game, vessel, kilometers):
    if active(game)["id"] != vessel or abs(active(game)["alt"] - kilometers * 1000) > 2_000:
        raise AssertionError(f"{game.name} is not in the orbit of that moment: {active(game)}")


def revert_to_editor(games):
    """In a career with one agency, B orbits when A launches from the VAB and crashes with the kerbal. A presses KSP's button in the window
    after the crash. B refuses once and then accepts: A is in the VAB with the craft, B in the orbit of that moment, and the launch
    never happened. A launches again and pays the same. Needs --preset sharedbase."""
    pilot, other = games
    to_orbit(other, 120)
    orbiter = active(other)["id"]
    pilot.send("craftload", "VAB/Jumping Flea.craft")
    pilot.until("the editor", 60, lambda s: s["scene"] == "EDITOR" and s["sceneAge"] > 3)
    wait("the craft is in the editor", 30, lambda: pilot.send("craft")["parts"], pilot)
    craft = pilot.send("craft")
    before, reputation, known = career(other), other.send("agency")["reputation"], other.send("milestones")

    def launch_from_editor():
        pilot.send("craftlaunch")
        pilot.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait("the rocket is on the pad", 60, lambda: not active(pilot)["packed"], pilot)

    _, saved = point_of(launch_from_editor)
    wait("the rocket is paid", 15, lambda: career(other)["funds"] < before["funds"], pilot)
    launched, crew = career(other), active(pilot)["crew"]
    print(f"     the launch cost {before['funds'] - launched['funds']} funds, crew {crew}")
    pilot.send("ignite")
    wait("the rocket is in the air", 30, lambda: active(pilot)["alt"] > 1000, pilot)
    other.send("orbit", 400)
    pilot.send("crash", "ground")
    wait("the kerbal is dead for both", 30, lambda: all(career(game)["kerbals"].get(crew[0]) not in ("Assigned", "Available") for game in games))
    wait("KSP shows its window after the crash", 30, lambda: pilot.send("reverts")["results"], pilot)
    offers_to_revert(pilot)
    press_revert(pilot, games, "editor", "Decline")
    if pilot.send("status")["scene"] != "FLIGHT" or crew[0] not in career(other)["kerbals"] or career(other)["kerbals"][crew[0]] == "Available":
        raise AssertionError("A reverted although B refused")

    pressed = time.time()
    press_revert(pilot, games, "editor", late=other)
    later = other.send("status")["ut"] - saved
    print(f"     {time.time() - pressed:.0f} s later B's clock is {later:.1f} s after the launch")
    if not 0 <= later < 10:
        raise AssertionError("the clock did not wait until B was back")
    after, scene = pilot.send("craft"), pilot.send("status")["scene"]
    if scene != "EDITOR" or len(after["parts"]) != len(craft["parts"]) or after["name"] != craft["name"]:
        raise AssertionError(f"in {scene}, and {craft['name']} with {len(craft['parts'])} parts became {after['name']} with {len(after['parts'])}")
    careers_are([other], "the launch never happened", **before)
    if abs(other.send("agency")["reputation"] - reputation) > 0.1 or other.send("milestones") != known:
        raise AssertionError(f"reputation {reputation} became {other.send('agency')['reputation']}, or the milestones are not as before")
    back_in_orbit(other, orbiter, 120)
    if len(vessels(other)) != 1:
        raise AssertionError(f"there is more than B's vessel: {vessels(other)}")

    launch_from_editor()
    careers_are(games, "after the second launch", funds=launched["funds"], kerbals=launched["kerbals"])


def revert_to_launch(games):
    """In a career with one agency, B orbits when A launches. A flies away and reverts to the launch, and B accepts. A is on the pad again
    with the same craft and crew, paid once, and B is where it was at the launch. A does it a second time, and at last goes to the
    VAB from the pad. Nobody has been in the editor before. Needs --preset sharedbase."""
    pilot, other = games
    for game in games:
        game.send("forgeteditor")
    to_orbit(other, 120)
    orbiter, start = active(other)["id"], career(other)
    _, saved = point_of(lambda: launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad"))
    points = set(server.data.glob("RestorePoints/*(launch of *).zip"))
    wait("the rocket is paid", 15, lambda: career(other)["funds"] < start["funds"], pilot)
    launched, crew, parts = career(other), active(pilot)["crew"], active(pilot)["parts"]

    for attempt in ("the first time", "the second time"):
        pilot.send("ignite")
        other.send("orbit", 400)
        wait("the rocket is in the air", 30, lambda: active(pilot)["alt"] > 1000, pilot)
        offers_to_revert(pilot)
        expect_clock_stood_still(press_revert(pilot, games, "launch", late=other), saved)
        wait(f"A is on the pad {attempt}", 30, lambda: active(pilot)["situation"] in ("PRELAUNCH", "LANDED") and not active(pilot)["packed"], pilot)
        if (active(pilot)["crew"], active(pilot)["parts"]) != (crew, parts) or active(pilot)["alt"] > 200:
            raise AssertionError(f"not as after the launch: {active(pilot)}")
        offers_to_revert(other)  # the own launch, although KSP did not begin this flight with it
        careers_are(games, f"on the pad {attempt}", funds=launched["funds"], kerbals=launched["kerbals"])
        back_in_orbit(other, orbiter, 120)
        wait("both see both vessels", 20, lambda: all(len(vessels(game)) == 2 for game in games))
    if set(server.data.glob("RestorePoints/*(launch of *).zip")) != points:
        raise AssertionError("a launch that repeats an old one made a point of its own")

    press_revert(pilot, games, "editor")
    if pilot.send("status")["scene"] != "EDITOR" or len(pilot.send("craft")["parts"]) != parts:
        raise AssertionError(f"A is not in the editor with the craft: {pilot.send('status')}")
    careers_are([other], "the launch never happened", funds=start["funds"], kerbals=start["kerbals"])


def revert_beside(games):
    """In a career with one agency, B sits in a rocket on the launch pad when A launches from it, too. A reverts to the launch and is
    on the pad again while B's game still hangs. Nobody recovers B's rocket. Then B builds in the editor when A reverts once more: B is
    in the rocket again, and the craft from the editor has a file of its own. Needs --preset sharedbase."""
    pilot, other = games
    flea = "VAB/Jumping Flea.craft"
    folder = other.install / "saves/LunaMultiplayer/Ships/VAB"
    last_launched, unfinished = folder / "Auto-Saved Ship.craft", folder / "Unfinished Half a rocket.craft"
    unfinished.unlink(missing_ok=True)

    def as_at_the_launch(what):
        careers_are(games, what, funds=launched["funds"], kerbals=launched["kerbals"])
        for game in games:
            there = vessels(game)
            if len(there) != 2 or there.get(rocket["id"], {}).get("crew") != rocket["crew"] or there[rocket["id"]]["parts"] != rocket["parts"]:
                raise AssertionError(f"{what} B's rocket {rocket['id']} with {rocket['crew']} is not as before for {game.name}: {crew_and_parts(there)}")
        if active(other)["id"] != rocket["id"] or active(other)["control"] != f"Player{other.name}":
            raise AssertionError(f"{what} B does not sit in the rocket: {active(other)}")
        if active(pilot)["id"] == rocket["id"] or active(pilot)["control"] != f"Player{pilot.name}":
            raise AssertionError(f"{what} A does not sit in the own rocket: {active(pilot)}")

    restart_server(games, SafetyBubbleDistance="100")  # the default, or one rocket would stand in the other
    launch(other, flea, "LaunchPad")
    rocket = active(other)
    paid = career(pilot)["funds"]
    point_of(lambda: launch(pilot, flea, "LaunchPad"))
    wait("the second rocket is paid", 15, lambda: career(other)["funds"] < paid, pilot)
    launched = career(other)
    as_at_the_launch("after the launch")

    def launched_before_the_other_is_back():
        if (state := active(pilot))["situation"] not in ("PRELAUNCH", "LANDED"):
            raise AssertionError(f"A is not on the pad: {state}")
        if (beside := vessels(pilot).get(rocket["id"])) is None or beside["control"]:
            raise AssertionError(f"B's rocket is gone, or B is in it already: {beside}")
        print("     A is on the pad again, and B is still on the way")

    press_revert(pilot, games, "launch", late=other, meanwhile=launched_before_the_other_is_back)
    as_at_the_launch("on the pad again")

    to_space_center(other)
    other.send("craftload", flea)
    other.until("the editor", 60, lambda s: s["scene"] == "EDITOR" and s["sceneAge"] > 3)
    wait("the craft is in the editor", 30, lambda: other.send("craft")["parts"], other)
    other.send("craftname", "Half a rocket")
    before = last_launched.read_bytes() if last_launched.exists() else None
    press_revert(pilot, games, "launch")
    as_at_the_launch("after B was in the editor")
    offers_to_revert(other)
    if not unfinished.exists():
        raise AssertionError(f"B's unfinished craft is not saved: {[file.name for file in folder.glob('*.craft')]}")
    if len(re.findall(r"(?m)^PART", text := unfinished.read_text("utf-8-sig"))) != rocket["parts"] or "ship = Half a rocket" not in text:
        raise AssertionError(f"B's unfinished craft is another one: {text[:200]}")
    if (last_launched.read_bytes() if last_launched.exists() else None) != before:
        raise AssertionError("the last launched craft of B's editor is another one now")


def revert_with_tooling(games):
    """The same with the optional economy of an agency, where the server confirms the price before KSP launches. Needs --preset sharedbase."""
    restart_server(games, AgencyTooling="true", UntooledLaunchMultiplier="1")
    revert_to_launch(games)


def quicksave_aboard(games):
    """Both are aboard one station and B, who does not fly, saves. After going back B's game is faster and has the controls for a moment.
    When A is there too, A flies again, and each player is the same kerbal as before."""
    pilot, passenger = games
    station = station_with_both(games)
    before = {game.name: game.send("aboard")["own"] for game in games}
    saved, places = save_together(passenger, games)
    print(f"     saved: {places}")
    expect_clock_stood_still(go_back(passenger, games, "Accept", late=pilot), saved)

    def as_before():
        return {game.name: game.send("aboard")["own"] for game in games} == before and \
            [(game.send("aboard")["pilot"], game.send("status")["spectating"]) for game in games] == [(f"Player{pilot.name}", game is passenger) for game in games]

    try:
        wait("A flies, and both are the same kerbals", 20, as_before)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {before} became {[(game.send('aboard'), game.send('status')) for game in games]}") from None
    if any(active(game)["id"] != station for game in games):
        raise AssertionError(f"not in the station: {[active(game) for game in games]}")


def apart(one, other):
    """Meters and degrees between two places relative to the interior of the same part."""
    if one is None or other is None or one["part"] != other["part"]:
        return float("inf"), 180.0
    cosine = min(1.0, abs(sum(a * b for a, b in zip(one["rotation"], other["rotation"]))))
    return math.dist(one["position"], other["position"]), math.degrees(2 * math.acos(cosine))


def sits_down(game):
    state = game.send("aboard")
    seat = state["crew"][state["own"]]
    game.send("freeiva", "sit", seat["part"], seat["seat"])


def walk(game, seconds):
    """Leaves the seat, walks and waits until the kerbal stands still. Returns the first and the last place."""
    if game.send("aboard")["camera"] is None:
        game.send("iva")
        time.sleep(1)
    if game.send("freeiva", "state")["buckled"]:
        game.send("freeiva", "unbuckle")
    game.send("freeiva", "turn", 150)  # away from the instruments
    start = game.send("aboard")["feet"]
    game.send("freeiva", "walk", seconds)
    time.sleep(seconds)
    end = stands_still(game)
    if apart(start, end)[0] < 0.1:
        raise AssertionError(f"{game.name} did not get far: from {start} to {end}")
    return start, end


def stands_still(game):
    path = [game.send("aboard")["feet"]]
    try:
        wait(f"{game.name} stands still", 15,
             lambda: path.append(game.send("aboard")["feet"]) or len(path) > 3 and apart(path[-1], path[-2])[0] < 0.001, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {[p and p['position'] for p in path]}") from None
    return path[-1]


def stands_again(game, place):
    try:
        wait(f"{game.name} stands where it stood", 20, lambda: apart(game.send("aboard")["feet"], place)[0] < 0.3, game)
    except TimeoutError as error:
        now = {k: v for k, v in game.send("aboard").items() if k not in ("crew", "free")}
        raise TimeoutError(f"{error}: {place} became {now}, {game.send('freeiva', 'state')}") from None


def stays_there(game, place):
    """The kerbal is where it was, and still is a few seconds later."""
    stands_again(game, place)
    time.sleep(3)
    distance, speed = apart(game.send("aboard")["feet"], place)[0], game.send("freeiva", "state")["speed"]
    print(f"     {game.name} is {distance * 100:.0f} cm from the old place 3 s after it was back, at {speed * 100:.0f} cm/s")
    if distance > 0.3:
        raise AssertionError(f"{game.name} floated away from {place}")


def sees_the_other(states, owner, watcher):
    mine, seen = states[owner.name], states[watcher.name]
    body = seen["crew"][mine["own"]]
    feet, eyes = apart(mine["feet"], body["body"]), apart(mine["eyes"], body["eyes"])
    print(f"     {owner.name} is {mine['own']} ({mine['posture']}); {watcher.name} sees the body {feet[0] * 100:.1f} cm and "
          f"{feet[1]:.0f} degrees off, the eyes {eyes[0] * 100:.1f} cm")
    if mine["camera"] != mine["own"] or feet[0] > 0.03 or feet[1] > 5:
        raise AssertionError(f"{watcher.name} does not see {owner.name} where it is: {mine} / {body}")


def aboard(games):
    """Both players walk around in one station, each with a kerbal of its own, and see each other. Needs --mods FreeIva,ModuleManager."""
    pilot, passenger = games
    station = station_with_both(games)
    log = {"start": {g.name: g.send("aboard") for g in games}}
    try:
        for game in games:
            log[f"path {game.name}"] = walk(game, 1.5)
        time.sleep(1)
        log["stands"] = {g.name: g.send("aboard") for g in games}
        for owner, watcher in (games, games[::-1]):
            sees_the_other(log["stands"], owner, watcher)
        for game, other in (games, games[::-1]):
            if not game.headless:
                game.send("freeiva", "look", log["stands"][other.name]["own"])
                game.shot("aboard")

        log["hatches"] = {g.name: g.send("freeiva", "hatches") for g in games}
        closed = [i for i, h in enumerate(log["hatches"][pilot.name]) if h["connected"] and not h["open"]]
        pilot.send("freeiva", "open", closed[0])
        wait("the hatch that the pilot opens is open for the passenger", 10,
             lambda: all(g.send("freeiva", "hatches")[closed[0]]["open"] for g in games))

        own, before = log["stands"][passenger.name]["own"], log["stands"][passenger.name]
        part, seat = max(before["free"], key=lambda s: s[0] != before["crew"][own]["part"])
        passenger.send("freeiva", "sit", part, seat)
        wait("everybody sees the passenger in the new seat", 10, lambda: all(
            (c["part"], c["seat"], c["inSeat"]) == (part, seat, True) for c in (g.send("aboard")["crew"][own] for g in games)))
        log["sits"] = {g.name: g.send("aboard") for g in games}
        # KSP does not save the seat number in a vessel, so two kerbals without a player can have changed places in the same part.
        seats = [{k: (c["part"], c["player"] and c["seat"], c["player"]) for k, c in log["sits"][g.name]["crew"].items()} for g in games]
        print(f"     {passenger.name} sat down in {log['sits'][passenger.name]['crew'][own]['partName']}, {pilot.name} still walks: "
              f"{log['sits'][pilot.name]['feet'] is not None}")
        if seats[0] != seats[1] or log["sits"][pilot.name]["feet"] is None:
            raise AssertionError(f"the players see other seats: {seats}")

        # A kerbal without a player fills the pilot's part. Then a report comes that the passenger sits there.
        cabin, old_seat = before["crew"][own]["part"], before["crew"][own]["seat"]
        other = next(k for k, c in before["crew"].items() if c["player"] is None and c["part"] != cabin)
        pilot.send("seat", other, cabin, old_seat)
        parts = pilot.send("seat", own, cabin, old_seat)
        print(f"     in a full part {own} and {other} change places: {parts[own] == cabin and parts[other] == part}, {len(parts)} kerbals aboard")
        if (len(parts), parts[own], parts[other]) != (4, cabin, part):
            raise AssertionError(f"{own} moved to the full part {cabin}: {parts}")
        wait("everybody sees the passenger where it says", 10, lambda: all(
            len(crew) == 4 and crew[own]["part"] == part and crew[other]["part"] == part for crew in (g.send("aboard")["crew"] for g in games)))

        # Back to the part where the pilot is, without the seat there: the body leaves the part that it has a seat in.
        passenger.send("freeiva", "unbuckle")
        passenger.send("freeiva", "go", before["crew"][own]["part"], before["crew"][own]["seat"])
        stands_still(passenger)
        time.sleep(1)
        log["visits"] = {g.name: g.send("aboard") for g in games}
        sees_the_other(log["visits"], passenger, pilot)

        rebuilt = f"[LMP]: Vessel {station} reloaded"
        count = passenger.log.read_text(errors="replace").count(rebuilt)
        place = passenger.send("aboard")["feet"]
        pilot.send("rebuild")
        wait("the passenger's game builds the station again", 20, lambda: passenger.log.read_text(errors="replace").count(rebuilt) > count, passenger)
        stands_again(passenger, place)
        time.sleep(3)
        log["rebuilt"] = {g.name: g.send("aboard") for g in games}
        print(f"     after a rebuild {passenger.name} stands {apart(log['rebuilt'][passenger.name]['feet'], place)[0] * 100:.0f} cm from the old place")
        for owner, watcher in (games, games[::-1]):
            sees_the_other(log["rebuilt"], owner, watcher)
    finally:
        (pilot.run_dir / "aboard.json").write_text(json.dumps(log, indent=1))


def copilot(games):
    """B asks A for the controls and gets them, the station turns on B's keys and not on A's, and A gets them back. When A does not
    answer, B gets them only after A touched nothing for a minute."""
    pilot, passenger = games
    station = station_with_both(games)

    def rotation(game):
        return vessels(game)[station]["rotation"]

    def turned(one, other):
        return math.degrees(2 * math.acos(min(1.0, abs(sum(a * b for a, b in zip(one, other))))))

    def flies(player):
        states = [(g.send("aboard")["pilot"], g.send("status")["spectating"]) for g in games]
        return states == [(f"Player{player.name}", g is not player) for g in games]

    keys = []

    def try_the_keys(player):
        """How far the station turns in both games when the player holds a key, and how far the games differ after it stopped."""
        still()
        before = [rotation(g) for g in games]
        # Short, so it turns less than half around until it is stopped: the angle between two directions is the same after a full turn.
        player.send("hold", "PITCH_DOWN", 0.3)
        time.sleep(1)
        next(g for g in games if flies(g)).send("control", "halt")
        keys.append((player.name, player.send("lasthold")))
        still()
        after = [rotation(g) for g in games]
        return [round(turned(one, other)) for one, other in zip(before, after)], round(turned(*after))

    def still():
        """What the other player sees can be a few seconds late."""
        seen = []
        try:
            wait("the station stops turning in both games", 40, lambda: seen.append([rotation(g) for g in games]) or time.sleep(1) or
                 len(seen) > 1 and all(turned(*pair) < 0.5 for pair in zip(seen[-1], seen[-2])) and turned(*seen[-1]) < 5)
        except TimeoutError as error:
            path = [[round(turned(a, b), 1) for a, b in zip(seen[0], s)] + [round(turned(*s), 1)] for s in seen]
            raise TimeoutError(f"{error}: turned since the start and difference {path}") from None

    def ask():
        passenger.send("control", "ask")
        wait("the pilot is asked", 10, lambda: pilot.send("control", "state")["question"], pilot)

    def no_answer():
        """What both see 10 seconds after the request, and how long it takes until the passenger has an answer or the controls."""
        ask()
        start = time.time()
        time.sleep(10)
        seen = pilot.send("control", "state")["question"], passenger.send("control", "state")["waits"]
        wait("the time is over", 30, lambda: passenger.send("control", "state")["waits"] is None, passenger)
        if pilot.send("control", "state")["question"]:
            raise AssertionError("the question is still on the screen")
        return *seen, round(time.time() - start)

    log = {"A flies, A": try_the_keys(pilot), "A flies, B": try_the_keys(passenger)}
    ask()
    pilot.send("control", "sas")
    pilot.send("control", "press", "Keep")
    wait("the passenger hears the answer", 10, lambda: passenger.send("control", "state")["waits"] is None, passenger)
    if not flies(pilot):
        raise AssertionError("the pilot refused and lost the controls")
    ask()
    pilot.send("control", "press", "Give")
    wait("the passenger flies", 10, lambda: flies(passenger))
    if not vessels(passenger)[station]["sas"]:
        raise AssertionError("SAS went off when the passenger got the controls")
    passenger.send("control", "sas")
    time.sleep(2)
    log |= {"B flies, B": try_the_keys(passenger), "B flies, A": try_the_keys(pilot)}
    passenger.send("control", "give", f"Player{pilot.name}")
    wait("the pilot flies again", 10, lambda: flies(pilot))
    time.sleep(2)
    log["A flies again, A"] = try_the_keys(pilot)

    # The pilot touches a key while the time runs, so the first request fails. A minute after the key the second one succeeds.
    pilot.send("hold", "PITCH_DOWN", 0.2)
    keeps = no_answer()
    if not flies(pilot):
        raise AssertionError(f"the pilot touched the controls and lost them: {keeps}")
    gives = no_answer()
    print(f"     the pilot does not answer: {keeps}, {gives}")
    wait("the passenger flies without an answer", 10, lambda: flies(passenger))
    if not all(28 <= seconds <= 36 and 15 <= waits <= 22 for _, waits, seconds in (keeps, gives)) or "nothing changes" not in keeps[0] or "flies" not in gives[0]:
        raise AssertionError(f"the players see something else: {keeps}, {gives}")
    for name, (turns, differ) in log.items():
        print(f"     {name} holds the key: turned {turns[0]} degrees for A, {turns[1]} for B, {differ} apart")
    for name, did in keys:
        print(f"     key of {name}: pitch {did['pitch']:.2f}, turned {did['angle']:.0f} degrees until it was stopped, locks '{did['locks']}'")
    for name, (turns, differ) in log.items():
        obeys = name.split()[0] == name[-1]
        if obeys and (min(turns) < 10 or differ > 10) or not obeys and max(turns) > 3:
            raise AssertionError(f"{name}: {turns}, {differ} degrees apart. What the keys did: {keys}")


def board(games):
    """B's kerbal climbs from its own craft into A's while A walks in there. B stays that kerbal, and A is not thrown out."""
    pilot, passenger = games
    launch(pilot, STATION, "LaunchPad")
    launch(passenger, "VAB/Jumping Flea.craft", "Runway")
    target = active(pilot)["id"]
    wait("the passenger loads the pilot's vessel", 60, lambda: vessels(passenger).get(target, {}).get("loaded"), passenger)
    walk(pilot, 1)
    outside = passenger.send("eva")
    wait("the passenger is on EVA", 30, lambda: passenger.send("aboard")["own"] is not None
         and active(passenger)["id"] == outside and not active(passenger)["packed"], passenger)
    kerbal = passenger.send("aboard")["own"]
    time.sleep(3)
    # The pilot changes seats while the other player is near, but not aboard. Whoever boards sends the whole vessel to everybody.
    before = pilot.send("aboard")
    part, seat = max(before["free"], key=lambda s: s[0] != before["crew"][before["own"]]["part"])
    pilot.send("freeiva", "sit", part, seat)
    wait("the player outside sees the pilot's new seat", 10,
         lambda: vessels(passenger)[target]["seats"][before["own"]].endswith(str(part)), passenger)
    walk(pilot, 1)
    place = pilot.send("aboard")["feet"]
    passenger.send("tohatch", target)
    time.sleep(1)
    passenger.send("board", target)

    def is_aboard():
        states = [g.send("aboard") for g in games]
        return passenger.send("status")["spectating"] and all(s["crew"].get(kerbal, {}).get("player") == f"Player{passenger.name}" for s in states)

    wait("both see the passenger aboard with the same kerbal", 30, is_aboard)
    stands_again(pilot, place)
    walk(passenger, 1)
    time.sleep(1)
    states = {g.name: g.send("aboard") for g in games}
    (pilot.run_dir / "board.json").write_text(json.dumps(states, indent=1))
    if any(s["crew"][before["own"]]["part"] != part for s in states.values()):
        raise AssertionError(f"boarding moved the pilot from part {part}: {states}")
    print(f"     {passenger.name} boarded as {kerbal}, the pilot stands {apart(states[pilot.name]['feet'], place)[0] * 100:.0f} cm from the old place")
    for owner, watcher in (games, games[::-1]):
        sees_the_other(states, owner, watcher)


def split(games):
    """The part where B is leaves the station. B follows when there is room, still in the cabin at the same place, and flies it."""
    pilot, passenger = games
    station = station_with_both(games)
    before = passenger.send("aboard")
    own = before["own"]
    part, seat = max(before["free"], key=lambda s: s[0] != before["crew"][own]["part"])
    walk(passenger, 0.5)
    passenger.send("freeiva", "sit", part, seat)
    wait("the pilot sees the passenger in the other part", 10, lambda: pilot.send("aboard")["crew"][own]["part"] == part, pilot)
    walk(passenger, 1)
    place = passenger.send("aboard")["feet"]
    pilot.send("decouple", part)
    time.sleep(3)
    mine = passenger.send("aboard")
    if active(passenger)["id"] != station or mine["own"] != own:
        raise AssertionError(f"the passenger does not wait for room between the vessels: {active(passenger)}, {mine['own']}")
    other = next(k for k, v in vessels(pilot).items() if own in v["crew"])
    pilot.send("retreat", other, 30)

    def went_along():
        status = active(passenger)
        return status["id"] == other and status["control"] == f"Player{passenger.name}" and not passenger.send("status")["spectating"]

    wait("the passenger flies the part that left", 15, went_along, passenger)
    stands_again(passenger, place)
    time.sleep(2)
    mine, theirs = passenger.send("aboard"), pilot.send("aboard")
    crews = agree(games, "both see the same crews", 15, lambda v: {k: sorted(v[k]["crew"]) for k in (station, other)})
    print(f"     {passenger.name} is {mine['own']} and flies {active(passenger)['parts']} parts, {pilot.name} is {theirs['own']} "
          f"with {active(pilot)['parts']} parts: {list(crews.values())}")
    if mine["own"] != own or active(pilot)["id"] != station or sum(map(len, crews.values())) != 4 or own not in crews[other]:
        raise AssertionError(f"{before} became {mine} and {theirs}")


def seen_late(walker, watcher, kerbal, seconds):
    """Lets the kerbal walk and measures how late the watcher sees it: the median and nearly the worst, in seconds, and in how
    many percent of the physics frames it stands still on the watcher's screen."""
    for game in (walker, watcher):
        game.send("track", kerbal)
    with holding(walker, "EVA_forward"):
        time.sleep(seconds)
    time.sleep(1)
    done, seen = (game.send("tracked") for game in (walker, watcher))
    for game in (walker, watcher):
        game.send("track")

    def path(places):
        first = dict(lat=done[0][1], lon=done[0][2])
        return [(at, meters(first, dict(lat=lat, lon=lon))) for at, lat, lon, _ in places]

    done, seen = path(done), path(seen)
    walks = [(at, far) for (at, far), (_, before) in zip(done[5:], done) if far - before > 0.02]
    middle = [(at, far) for at, far in seen if walks[0][1] + 0.5 < far < walks[-1][1] - 0.5]
    late, place = [], 0
    for at, far in middle:
        while walks[place][1] < far:
            place += 1
        late.append(at - walks[place][0])
    steps = [b[1] - a[1] for a, b in zip(middle, middle[1:])]
    still = sum(step < 0.002 for step in steps) / len(steps) * 100
    late.sort()
    return round(late[len(late) // 2], 2), round(late[len(late) * 95 // 100], 2), round(still)


def delay(games):
    """How late and how smoothly B sees A's kerbal walk, also when one of the two games does not keep up."""
    walker, watcher = games
    kerbal = walk_from_space_center(games)[walker.name]["id"]
    wait(f"{watcher.name} sees the kerbal", 60, lambda: see(watcher, kerbal) and not see(watcher, kerbal)["packed"], watcher)
    stand_up(walker, kerbal, 0)
    # While both load, messages come up to a second late, again and again. B keeps that distance for a while and gives it back slowly.
    after_loading = seen_late(walker, watcher, kerbal, 4)
    print(f"     right after loading: seen {after_loading[0]:.2f} s later, {after_loading[1]:.2f} s at most", flush=True)
    time.sleep(12)
    result = {"both in time": seen_late(walker, watcher, kerbal, 10)}
    for slow, other in (games, reversed(games)):
        fall_far_behind(slow, other, 2)
        result[f"{slow.name}'s clock 2 s behind"] = seen_late(walker, watcher, kerbal, 10)
        slow.send("behind", 0)
        time.sleep(12)
    watcher.send("freeze", 8)
    result[f"{watcher.name} stood still for 8 s"] = seen_late(walker, watcher, kerbal, 10)
    for case, (median, worst, still) in result.items():
        print(f"     {case}: seen {median:.2f} s later, {worst:.2f} s at most, stands still in {still} % of the frames", flush=True)
    late = {case: numbers for case, numbers in result.items() if numbers[1] > 0.7 or numbers[2] > 20}
    if after_loading[1] > 1.4:
        late["right after loading"] = after_loading
    if late:
        raise AssertionError(f"seen too late or not smoothly: {late}")


def repack(games):
    """A opens the parachute of a rocket at the top of its flight, cuts it, packs it again and opens it a second time. B sees all
    of it without an engineer."""
    owner, watcher = games
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    launch(watcher, "VAB/Jumping Flea.craft", "Runway")
    rocket = next(v["id"] for v in owner.send("dump")["vessels"] if v["active"])
    wait(f"{watcher.name} loads the rocket", 60, lambda: see(watcher, rocket) and see(watcher, rocket)["loaded"], watcher)
    owner.send("skills", False)
    watcher.send("skills", True)

    def both(*states):
        def seen():
            return [see(game, rocket)["parachutes"][0] for game in games]
        try:
            wait(f"the parachute is {states[0]} for both", 60, lambda: all(state in states for state in seen()))
        except TimeoutError as error:
            place = {what: see(owner, rocket)[what] for what in ("alt", "srfSpeed", "situation")}
            raise TimeoutError(f"{error}: {seen()}, {place}") from None

    owner.send("ignite")
    heights = [0]

    def falls():
        heights.append(see(owner, rocket)["alt"])
        return 1500 < heights[-1] < heights[-2]

    wait("the rocket is at the top", 180, falls, owner)
    for what in ("the first time", "a second time"):
        owner.send("chute", "Deploy")
        both("SEMIDEPLOYED", "DEPLOYED")
        print(f"     open for both {what}, {see(owner, rocket)['alt']:.0f} m high", flush=True)
        owner.send("chute", "CutParachute")
        both("CUT")
        if watcher.send("packforeign", rocket) != "CUT":
            raise AssertionError(f"{watcher.name} packed the parachute of {owner.name}'s rocket, and nobody else knows")
        owner.send("chute", "Repack")
        both("STOWED")


def walk_unpaid(games):
    """Agencies pay for their designs, and still everybody can walk around and recover the kerbal. Needs --preset bases."""
    restart_server(games, AgencyTooling="true")
    try:
        before = [game.send("agency")["funds"] for game in games]
        walkaround(games)
        kerbals = [active(game)["id"] for game in games]
        for game, kerbal in zip(games, kerbals):
            game.send("recover")
            game.until("space center", 60, in_space_center)
            wait(f"the recovered kerbal of {game.name} is gone on the server", 30, lambda: not list(server.data.rglob(f"{kerbal}.txt")), game)
        wait("the server still talks to both", 5, lambda: all(in_space_center(game.send("status")) for game in games))
        after = [game.send("agency")["funds"] for game in games]
        print(f"     funds: {before} before, {after} after")
        if any(late < early for early, late in zip(before, after)):  # KSP pays for its first records, which a walk sets too
            raise AssertionError("a walk must not cost anything")
        refused = [line for line in server.log.read_text(errors="replace").splitlines() if "registration rejected" in line]
        if refused:
            raise AssertionError(f"the server refused: {refused}")

        # A kerbal that the server refuses can still be recovered, and nobody gets money for what it carries.
        walker = games[0]
        walker.send("wrongwalker", True)
        walker.send("walk")
        walker.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait("the server refuses the kerbal", 30, lambda: "registration rejected" in server.log.read_text(errors="replace"), walker)
        time.sleep(2)
        walker.send("wrongwalker", False)
        walker.send("recover")
        walker.until("space center", 60, in_space_center)
        time.sleep(5)
        status, funds = walker.send("status"), walker.send("agency")["funds"]
        print(f"     refused and recovered: {status['lmp']}, funds {funds}")
        if not in_space_center(status) or status["lmp"] != "Running" or funds != after[0]:
            raise AssertionError(f"recovering a refused kerbal went wrong: {status}, {after[0]} became {funds}")
    finally:
        restart_server(games, AgencyTooling="false")


def paid_seat(games):
    """Agencies pay for their designs. A's kerbal, in a suit that KSP counts twice, sits down on a rover that A has paid. The server takes
    every version of the rover, and A gets the price back when A recovers it with the kerbal. Needs --preset bases."""
    driver, _ = games
    restart_server(games, AgencyTooling="true")
    try:
        driver.send("researchall")
        time.sleep(3)
        before = driver.send("agency")["funds"]
        launch(driver, "SPH/Prospector Rover.craft", "LaunchPad")
        rover = active(driver)["id"]
        paid = driver.send("agency")["funds"]
        to_space_center(driver)
        driver.send("walkas", "Valentina Kerman")
        driver.send("walk")
        driver.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        kerbal = active(driver)["id"]
        wait("the kerbal can see the rover", 60, lambda: vessels(driver).get(rover, {}).get("loaded") and not vessels(driver)[kerbal]["packed"], driver)
        driver.send("stand", 4, 0, rover)
        time.sleep(4)
        driver.send("sitdown", rover)
        driver.until("sits on the rover", 20, lambda s: active(driver)["id"] == rover)
        time.sleep(15)  # LMP sends the rover again now and then
        dropped = [line for line in server.log.read_text(errors="replace").splitlines() if rover in line or kerbal in line]
        dropped = [line for line in dropped if "Dropped vessel" in line or "registration rejected" in line]
        driver.send("recover")
        driver.until("space center", 60, in_space_center)
        wait("the recovered rover is gone on the server", 30, lambda: not list(server.data.rglob(f"{rover}.txt")), driver)
        time.sleep(3)
        status, after = driver.send("status"), driver.send("agency")["funds"]
        print(f"     funds: {before:.0f} before, {paid:.0f} with the rover, {after:.0f} after its recovery")
        if status["lmp"] != "Running" or dropped or not paid < after:
            raise AssertionError(f"{status}, the server dropped {dropped}")
    finally:
        restart_server(games, AgencyTooling="false")


def lost_part(games):
    """Three times a fin of A's rocket explodes right before KSP saves the game. The save renews the state with which A's game compares its parts. B sees each
    loss within a few seconds, and A sends the rocket once for it."""
    pilot, watcher = games
    launch(watcher, "VAB/Jumping Flea.craft", "Runway")
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(pilot)["id"]
    parts = active(pilot)["parts"]
    wait(f"{watcher.name} sees the rocket", 60, lambda: (v := see(watcher, rocket)) and v["loaded"] and v["parts"] == parts, watcher)

    def versions():
        """KSP writes its log a little later."""
        time.sleep(5)
        return watcher.log.read_text(errors="replace").count(f"Reloading vessel {rocket}")

    before = versions()
    for left in (parts - 1, parts - 2, parts - 3):
        pilot.send("explodeandsave", "basicFin")
        started = time.time()
        wait(f"{pilot.name} has lost a fin", 5, lambda: active(pilot)["parts"] == left, pilot)
        try:
            wait(f"{watcher.name} sees that a fin is gone", 10, lambda: see(watcher, rocket)["parts"] == left, watcher)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {pilot.name} has {active(pilot)['parts']} parts, {watcher.name} sees {see(watcher, rocket)['parts']}") from None
        print(f"     {left} parts for both after {time.time() - started:.1f} s", flush=True)
    time.sleep(10)
    if (sent := versions() - before) != 3:
        raise AssertionError(f"{watcher.name} got the rocket {sent} times for three losses")


def at_once(games):
    """A loses a booster that is destroyed at once, and A's kerbal gets up from a seat and sits down again at once. B's clock is behind. B
    must not keep the booster, or have the kerbal twice."""
    pilot, watcher = games
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    walk_from_space_center([watcher])
    rocket = active(pilot)["id"]
    parts = see(pilot, rocket)["parts"]
    wait(f"{watcher.name} sees the rocket", 60, lambda: see(watcher, rocket) and not see(watcher, rocket)["packed"], watcher)
    fall_far_behind(watcher, pilot, 2)
    try:
        for _ in range(3):  # the debris needs a moment to be gone for A, too
            pilot.send("losepart", "basicFin")
            time.sleep(3)
        time.sleep(5)
        debris = [game.send("debris") for game in games]
        left = [see(game, rocket)["parts"] for game in games]
        print(f"     {parts} parts became {left[0]} for {pilot.name} and {left[1]} for {watcher.name}, debris: {debris}")
        if left != [parts - 3] * 2 or any(debris):
            raise AssertionError("the players do not see the same")

        to_space_center(pilot)
        pilot.send("walk")
        pilot.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        kerbal = active(pilot)["crew"][0]
        stand_up(pilot, active(pilot)["id"], 0)
        pilot.send("rover")  # KSP takes a jump of a kerbal over a long way for a crash, so the rover has to come here
        for game in games:
            wait(f"{game.name} sees the rover", 60, lambda: [v for v in vessels(game).values() if v["type"] == "Rover" and v["loaded"] and not v["packed"]], game)
        rover = next(v["id"] for v in vessels(pilot).values() if v["type"] == "Rover")
        time.sleep(5)
        pilot.send("sitdown", rover)
        for more in (3, 2, 1, 0):
            for game in games:  # the new version of the rover waits for B's clock
                wait(f"{game.name} sees the kerbal in the seat", 20, lambda: game.send("seated") == [kerbal], game)
            time.sleep(1)
            if more:
                pilot.send("standupandsitdown", kerbal)
                nobody_twice(games)
    finally:
        watcher.send("behind", 0)


def mun(games):
    """Both kerbals stand on the Mun, where every step of a walk is a small flight. B sees A walk as smoothly as at home, also when B's clock
    is behind."""
    walker, watcher = games
    kerbals = {name: v["id"] for name, v in walk_from_space_center(games).items()}
    for game, longitude in zip(games, (0, 0.002)):  # 7 m
        wait("physics starts for the kerbal", 60, lambda: not see(game, kerbals[game.name])["packed"], game)
        game.send("mun", longitude)
        wait(f"{game.name} is at the Mun", 30, lambda: (v := see(game, kerbals[game.name])) and v["body"] == "Mun" and not v["packed"], game)
        time.sleep(4)  # it falls for 15 s, and KSP needs a moment to build the ground
        stand_up(game, kerbals[game.name], 0)
    kerbal = kerbals[walker.name]
    wait(f"{watcher.name} sees the kerbal", 60, lambda: see(watcher, kerbal) and see(watcher, kerbal)["loaded"] and see(watcher, kerbal)["body"] == "Mun", watcher)
    fall_far_behind(watcher, walker, 2)
    try:
        for game in games:
            game.send("track", kerbal)
        with holding(walker, "EVA_forward"):
            time.sleep(12)
        done, seen = (game.send("tracked") for game in games)
        for game in games:
            game.send("track")
    finally:
        watcher.send("behind", 0)
    scale = 200_000 / 600_000  # the Mun is smaller than Kerbin

    def steps(rows):
        spots = [(dict(lat=lat, lon=lon), alt) for _, lat, lon, alt in rows]
        return [math.hypot(meters(a, b) * scale, high - low) for (a, low), (b, high) in zip(spots, spots[1:])]

    walked, largest = [sum(steps(rows)) for rows in (done, seen)], [max(steps(rows)) for rows in (done, seen)]
    print(f"     walked {walked[0]:.1f} m for {walker.name} and {walked[1]:.1f} m for {watcher.name}, at most {largest[0]:.2f} and {largest[1]:.2f} m in a frame")
    if walked[0] < 5 or not 0.7 < walked[1] / walked[0] < 1.4 or largest[1] > 1:
        raise AssertionError("the kerbal jumps between two places")

    def b_sees_it(longitude, landed):
        """KSP loads a vessel within 2.2 km. One that stands is unloaded 2.5 km away, one that flies only much later."""
        wait(f"{watcher.name} sees it {'on the ground' if landed else 'in the air'} at {longitude}", 10, lambda: (v := see(watcher, kerbal))
             and abs(v["lon"] - longitude) < 0.05 and (v["situation"] == "LANDED") == landed and v["loaded"] == (longitude < 0.5), watcher)

    def jump(longitude):
        walker.send("mun", longitude)
        time.sleep(4)
        if longitude < 0.5:
            b_sees_it(longitude, landed=False)
        stand_up(walker, kerbal, 0)
        b_sees_it(longitude, landed=True)
        time.sleep(3)

    for longitude in (1, 0):  # 3.5 km away, where KSP takes the body of the kerbal away for B, and back, where it makes a new one
        jump(longitude)
    with holding(walker, "EVA_forward"):
        looks_the_same(walker, watcher, kerbal, "walks after it was far away", clip="wkC_loG_forward")

    # It flies in from there again and lands 700 m from B, where KSP keeps it on rails. Then A leaves, and it must not go on through the ground.
    jump(1)
    walker.send("mun", 1)
    wait(f"{watcher.name} knows that it flies", 10, lambda: (v := see(watcher, kerbal))["orbitMode"] == "UPDATE" and not v["loaded"], watcher)
    jump(0.2)
    before = see(watcher, kerbal), watcher.send("ground", kerbal)
    walker.send("disconnect")
    watcher.until("sees the player leave", 30, lambda s: f"Player{walker.name}" not in s["players"])
    heights = []
    for _ in range(20):
        time.sleep(0.5)
        heights.append(watcher.send("ground", kerbal)["drawn"])
    after = see(watcher, kerbal)
    moved = after and (round(meters(before[0], after) * scale, 2), *(round(height - before[1]["drawn"], 2) for height in (min(heights), max(heights))))
    print(f"     on rails: {before[0]['packed']}, orbit {before[0]['orbitMode']}, then {after and after['orbitMode']}, moved {moved} m after its player left")
    if not before[0]["packed"] or not after or max(map(abs, moved)) > 1:
        raise AssertionError("the kerbal does not stay where it was")
    join(walker)


def gestures(games):
    """A's kerbal makes every gesture of the menu and B sees the same. A kerbal that walks away ends its gesture."""
    owner, watcher = games
    kerbal = walk_from_space_center(games)[owner.name]["id"]
    wait(f"{watcher.name} sees the kerbal", 60, lambda: see(watcher, kerbal) and see(watcher, kerbal)["loaded"], watcher)
    stand_up(owner, kerbal, 0)

    def both_show(clip):
        for game in games:
            wait(f"{game.name} sees {clip}", 5, lambda: see(game, kerbal)["eva"]["clip"] == clip, game)

    owner.send("window", "true")
    time.sleep(1)
    owner.shot("onfoot", whole_screen=True)
    all_of_them = owner.send("gestures")
    for clip in [*all_of_them, all_of_them[0]]:
        wait("the kerbal stands still", 20, lambda: see(owner, kerbal)["eva"]["state"] == "Idle (Grounded)", owner)
        for game in games:
            game.send("record")
        owner.send("gesture", clip)
        both_show(clip)
        if clip is not all_of_them[0]:
            picture_of(watcher, kerbal, clip)
        wait("the gesture ends", 20, lambda: see(owner, kerbal)["eva"]["state"] == "Idle (Grounded)", owner)
        time.sleep(1)
        pose = f"Idle{clip[-1].upper()}"  # the clip fades out at the speed of the game
        took = [next(seconds for _, name, seconds in movements(game, f"{kerbal} pose") if name == pose) for game in games]
        print(f"     {clip}: {took[0]:.1f} s for {owner.name}, {took[1]:.1f} s for {watcher.name}", flush=True)
        if watcher.headless and abs(took[0] - took[1]) > 0.7:
            raise AssertionError("the gesture did not end at the same time")

    owner.send("gesture", all_of_them[0])
    both_show(all_of_them[0])
    with holding(owner, "EVA_forward"):
        both_show("wkC_forward")


def nobody_twice(games):
    """A kerbal who left a seat or a cabin must not be there still for a player who takes over the vessel in that moment."""
    time.sleep(2)
    for game in games:
        crews = [name for vessel in vessels(game).values() for name in vessel["crew"]]
        if len(crews) != len(set(crews)):
            raise AssertionError(f"{game.name} has a kerbal twice: {[(v['name'], v['crew']) for v in vessels(game).values()]}")


def sit_down(game, vessel, owner):
    """In a seat of a vessel of the other player. Another agency has to become a co-owner first."""
    try:
        game.send("sitdown", vessel)
    except RuntimeError:
        owner.send("coowner", vessel, game.send("agency")["id"])
        time.sleep(3)
        game.send("sitdown", vessel)


def rover(games):
    """A gets a rover at the space center, but not so close to the launch pad that B would not see it. A drives it, and B rides along.
    While B sits in it A gets no other one, and it stays when A goes away. When B has left it, it is gone. With --preset sharedbase or
    bases it has a price, and the agency gets that back."""
    with safety_bubble(games, 100):
        ride_in_a_rover(*games)


def rover_goes_back(games):
    """A's empty rover stands beside A at the space center when the game is saved. All go back to that three times, and it still stands
    there. A comes back by way of the space center, where LMP otherwise takes an empty rover away."""
    owner, other = games
    walk_from_space_center([owner])
    owner.send("rover")

    def rovers():
        return [[i for i, v in game.send("world")["vessels"].items() if v["type"] == "Rover"] for game in games]

    wait("both see the rover", 30, lambda: all(rovers()))
    time.sleep(5)
    rover = rovers()
    save_together(owner, games)
    kept = []
    for _ in range(3):
        go_back(other, games, "Accept")
        time.sleep(5)
        kept.append(rovers() == rover)
    print(f"     the rover was still there after going back: {kept}")
    if not all(kept):
        raise AssertionError("the rover was taken away on the way back")


def ride_in_a_rover(owner, friend):
    games = owner, friend
    walkers = walk_from_space_center(games)
    kerbals, names = ({name: kerbal[what] for name, kerbal in walkers.items()} for what in ("id", "name"))
    for game in games:
        for kerbal in kerbals.values():
            wait(f"{game.name} sees both kerbals", 60, lambda: see(game, kerbal) and not see(game, kerbal)["packed"], game)
    stand_up(owner, kerbals[owner.name], 0)

    def rovers(game):
        return [v for v in game.send("dump")["vessels"] if v["type"] == "Rover"]

    def only_rover(what, but=None):
        for game in games:
            wait(f"{game.name} sees {what}", 30, lambda: [v for v in rovers(game) if v["loaded"] and not v["packed"] and v["id"] != but], game)
        time.sleep(5)  # it may fall over or break while it settles
        seen = [rovers(game) for game in games]
        if any(len(s) != 1 for s in seen) or seen[0][0]["parts"] != seen[1][0]["parts"] or meters(seen[0][0], seen[1][0]) > 0.5:
            raise AssertionError(f"not the same rover: {seen}")
        return seen[0][0]

    stand_up(owner, kerbals[owner.name], 0, 60)  # it came to the space center 120 m away from the launch pad
    owner.send("rover")
    time.sleep(3)
    if rovers(owner):
        raise AssertionError(f"a rover in the safety bubble: {rovers(owner)}, {rovers(friend)}")
    stand_up(owner, kerbals[owner.name], 0, -60)

    funds = [owner.send("agency")["funds"]]
    owner.send("rover")
    first = only_rover("a rover")
    away = meters(first, see(owner, kerbals[owner.name]))
    print(f"     {first['name']}: {first['parts']} parts, {first['situation']}, {away:.1f} m from the kerbal")
    if away > 12 or len(owner.send("dump")["vessels"]) != 3:
        raise AssertionError("the rover is somewhere else, or it lost parts")

    owner.send("rover")
    second = only_rover("another rover", but=first["id"])
    funds.append(owner.send("agency")["funds"])
    owner.send("sitdown", second["id"])
    owner.until("sits in the rover", 20, lambda s: active(owner)["id"] == second["id"])
    friend.send("stand", 3, 0, second["id"])
    time.sleep(3)
    sit_down(friend, second["id"], owner)
    for game in games:
        wait(f"{game.name} sees two kerbals in the rover", 30, lambda: len(game.send("seated")) == 2, game)
    owner.send("standstill", 100)  # B's game would hang
    time.sleep(10)
    start = see(owner, second["id"])
    if meters(start, see(friend, second["id"])) > 1 or f"Vessel {second['id']} has no place" in friend.log.read_text(errors="replace"):
        raise AssertionError("B sits in a rover that is nowhere")
    with holding(owner, "WHEEL_THROTTLE_UP"):
        time.sleep(4)
    owner.send("park")  # it would roll down the slope while the games are compared
    time.sleep(3)
    ends = [see(game, second["id"]) for game in games]
    print(f"     drove {meters(start, ends[0]):.1f} m, {meters(*ends):.2f} m apart")
    if meters(start, ends[0]) < 3 or meters(*ends) > 1:
        raise AssertionError("the rover did not drive, or the games disagree")

    owner.send("leaveseat", names[owner.name])
    for game in games:
        wait(f"{game.name} sees one kerbal in the rover", 30, lambda: game.send("seated") == [names[friend.name]], game)
    nobody_twice(games)
    stand_up(owner, active(owner)["id"], 0)
    owner.send("rover")
    time.sleep(3)
    if only_rover("the rover in use")["id"] != second["id"]:
        raise AssertionError("A got another rover while B used the first")

    to_space_center(owner)
    time.sleep(6)  # A's game looks every 2 s
    if [v["id"] for v in rovers(friend)] != [second["id"]] or friend.send("seated") != [names[friend.name]]:
        raise AssertionError(f"B does not sit in the rover any more: {rovers(friend)}, {friend.send('seated')}")
    friend.send("leaveseat", names[friend.name])
    wait(f"{friend.name} sees the empty rover, or none", 30, lambda: not friend.send("seated"), friend)
    wait("the rover is gone", 30, lambda: not rovers(friend), friend)
    funds.append(owner.send("agency")["funds"])
    print(f"     funds: {funds}")
    if funds[0] and not (funds[1] < funds[0] - 1000 and funds[0] * 1.0001 > funds[2] > funds[0] - (funds[0] - funds[1]) * 0.2):
        raise AssertionError("a rover has a price, and the agency gets nearly all of it back")


def goals(games):
    """A list of goals that both change, and the log that the server writes: launches, records, a docking, a death. All of it is
    there after a restart of the server. Needs --preset sharedbase, because separate agencies have separate lists."""
    host, guest = games

    def both_have(what, view, expected):
        seen = {}

        def same():
            seen.update({game.name: view(game.send("logbook")) for game in games})
            return all(value == expected for value in seen.values())

        try:
            wait(what, 15, same)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {seen}") from None
        print(f"     {what}: {expected}")

    def the_goals(book):
        return [(g["text"], g["doneBy"]) for g in book["goals"]]

    def news(book, before):
        """The sentences that are new, oldest first, without their date."""
        return [line.split(": ", 1)[1] for line in reversed(book["log"][:len(book["log"]) - before])]

    for goal in guest.send("logbook")["goals"]:  # of an earlier round
        guest.send("goal", "Delete", goal["text"])
    both_have("no goals", the_goals, [])
    host.send("goal", "Add", "Land on the Mun")
    both_have("A adds a goal", the_goals, [("Land on the Mun", "")])
    guest.send("goal", "Edit", "Land on the Mun", "Dock in orbit")
    guest.send("goal", "Add", "Build a base")
    both_have("B changes it and adds one", the_goals, [("Dock in orbit", ""), ("Build a base", "")])

    before = len(host.send("logbook")["log"])
    crew = launch(host, "VAB/Jumping Flea.craft", "LaunchPad")  # before the stations take all kerbals
    if not crew:
        raise AssertionError("nobody is aboard who could die")
    host.send("explode")
    try:
        wait("the death is in the log", 20, lambda: any("lost" in line for line in news(guest.send("logbook"), before)), guest)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {host.send('agency')['kerbals']}, crew {crew}") from None
    lines = news(guest.send("logbook"), before)
    print(f"     {lines}")
    if [line for line in lines if "lost" in line] != [f"Player{host.name} lost {kerbal}" for kerbal in crew]:
        raise AssertionError(f"exactly the crew {crew} should be lost")

    before = len(host.send("logbook")["log"])
    to_orbit(host, 120)
    to_orbit(guest, 120)
    rendezvous(host, guest)
    names = {game.name: see(other, active(game)["id"])["name"] for game, other in ((host, guest), (guest, host))}
    if any(name.startswith("#") for name in names.values()):
        raise AssertionError(f"these names need a translation that the server does not have: {names}")
    set_type(games, active(guest)["id"], "Lander")
    agree(games, "both see two vessels", 20, two_vessels)
    dock(guest, active(host)["id"])
    agree(games, "both see one vessel", 20, one_vessel)
    host.send("goal", "Tick", "Dock in orbit", "true")
    both_have("A ticks it off", the_goals, [("Dock in orbit", f"Player{host.name}"), ("Build a base", "")])
    wait("the docking is in the log", 15, lambda: any("docked" in line for line in news(guest.send("logbook"), before)), guest)
    lines = news(guest.send("logbook"), before)
    print("     " + "\n     ".join(lines))
    for game in games:
        if lines.count(f"Player{game.name} launched {names[game.name]}") != 1:
            raise AssertionError(f"the launch of {game.name} is not in the log once")
    dockings = [line for line in lines if "docked" in line]
    if len(dockings) != 1 or not all(f"Player{game.name}" in dockings[0] for game in games):
        raise AssertionError(f"one docking of both players expected: {dockings}")
    if any("lost" in line for line in lines):
        raise AssertionError("somebody died without a reason")

    for game in games:
        game.send("logbookwindow", "true")
        game.shot("logbook", whole_screen=True)
        game.send("logbookwindow", "false")

    book = host.send("logbook")
    restart_server(games)
    both_have("the goals after a restart", the_goals, the_goals(book))
    both_have("the length of the log after a restart", lambda b: len(b["log"]), len(book["log"]))
    if guest.send("logbook")["log"] != book["log"]:
        raise AssertionError("the log changed")


def spacewalk(games):
    """B goes outside and comes back while A flies: first through a hatch of FreeIva, then with the EVA button. A stands still all the time, its
    game never builds the station again, and B's kerbal is never in two places. A keeps the maneuver and the target, and gets the experiment
    that B brings. B cannot send A's kerbal outside, and a kerbal with the same name from another vessel takes nobody out."""
    pilot, passenger = games
    station = station_with_both(games)
    kerbal, other = (g.send("aboard")["own"] for g in (passenger, pilot))
    walk(pilot, 1)
    place = pilot.send("aboard")["feet"]
    try:
        passenger.send("eva", other)
        raise AssertionError(f"{passenger.name} sent {other} outside")
    except RuntimeError as refused:
        print(f"     {passenger.name} tries to send {other} outside: {refused}")

    def rebuilds():
        return pilot.log.read_text(errors="replace").count(f"Reloading vessel {station}")

    def through_a_hatch():
        walk(passenger, 0.5)
        for number, hatch in enumerate(passenger.send("freeiva", "hatches")):
            if hatch["outside"]:
                passenger.send("freeiva", "open", number)
                time.sleep(4)
                if active(passenger)["type"] == "EVA":
                    print(f"     {kerbal} leaves through {hatch['name']}")
                    return
        raise AssertionError("no hatch leads outside")

    def no_namesake():
        crew = sorted(pilot.send("aboard")["crew"])
        free = next(k for k, c in pilot.send("aboard")["crew"].items() if c["player"] is None)
        left = sorted(pilot.send("namesake", active(passenger)["id"], free, 1))
        if left != crew:
            raise AssertionError(f"another kerbal named {free} went outside, and {crew} became {left}")

    def distance(game, outside):
        now = vessels(game)  # both from one moment: the station flies 40 m between two physics steps
        a, b = now[station], now[outside]
        return math.hypot(meters(a, b) * (1 + a["alt"] / 600_000), a["alt"] - b["alt"])

    def goes_outside(how):
        before = rebuilds()
        how()
        wait("the passenger is outside", 30, lambda: active(passenger)["type"] == "EVA" and not active(passenger)["packed"], passenger)
        outside = active(passenger)["id"]
        crews = agree(games, "both see the kerbal outside", 20, lambda v: outside in v and {k: sorted(x["crew"]) for k, x in v.items()})
        if crews[outside] != [kerbal] or len(crews[station]) != 3 or kerbal in crews[station]:
            raise AssertionError(f"{kerbal} went outside: {crews}")
        meanwhile = [distance(g, outside) for g in games]
        for _ in range(10):
            time.sleep(1)
            for game in games:
                places = [k for k, v in vessels(game).items() if kerbal in v["crew"]]
                if places != [outside]:
                    raise AssertionError(f"{game.name} sees {kerbal} in {places}, not only in {outside}")
        meters_away = [distance(g, outside) for g in games]
        flies = [{v["control"] for k, v in vessels(g).items() if k == vessel} for g in games for vessel in (station, outside)]
        stands = apart(pilot.send("aboard")["feet"], place)[0]
        print(f"     {kerbal} is {[round(m, 1) for m in meanwhile]} m from the station, 10 s later {[round(m, 1) for m in meters_away]} m, "
              f"the pilot stands {stands * 100:.0f} cm from the old place, {rebuilds() - before} rebuilds")
        if stands > 0.05 or rebuilds() != before:
            raise AssertionError("the pilot did not stay in the cabin")
        if max(meters_away) > 50 or abs(meters_away[0] - meters_away[1]) > 3:
            raise AssertionError(f"the kerbal does not stay near the station: {meters_away}")
        if flies != [{f"Player{pilot.name}"}, {f"Player{passenger.name}"}] * 2 or passenger.send("aboard")["own"] != kerbal:
            raise AssertionError(f"wrong pilots: {flies}")

    def comes_back(brings=0):
        before, plan = rebuilds(), pilot.send("plan")
        for _ in range(brings):
            passenger.send("experiment")
        passenger.send("tohatch", station)
        time.sleep(1)
        passenger.send("board", station)
        wait("both see the passenger aboard with the same kerbal", 30, lambda: passenger.send("status")["spectating"] and all(
            g.send("aboard")["crew"].get(kerbal, {}).get("player") == f"Player{passenger.name}" for g in games))
        time.sleep(3)
        stands, now = apart(pilot.send("aboard")["feet"], place)[0], pilot.send("plan")
        owners = [g.send("aboard")["crew"][kerbal]["owner"] for g in games]
        print(f"     {kerbal} is back with {brings} experiments, {rebuilds() - before} rebuilds, the pilot stands {stands * 100:.0f} cm from the old place, "
              f"plan {plan} became {now}, the kerbal belongs to {owners}")
        if stands > 0.05 or rebuilds() != before:
            raise AssertionError("the pilot did not stay in the cabin")
        if now != {**plan, "experiments": plan["experiments"] + brings} or not now["maneuvers"] or not now["target"]:
            raise AssertionError(f"the pilot lost something: {plan} became {now}")
        if owners != [f"Player{pilot.name}"] * 2:
            raise AssertionError(f"{kerbal} belongs to {owners}")

    pilot.send("plan", "Mun")
    goes_outside(through_a_hatch)
    no_namesake()
    comes_back(brings=1)
    goes_outside(lambda: passenger.send("eva", kerbal))
    comes_back()
    walk(passenger, 0.5)
    time.sleep(1)
    states = {g.name: g.send("aboard") for g in games}
    (pilot.run_dir / "spacewalk.json").write_text(json.dumps(states, indent=1))
    sees_the_other(states, passenger, pilot)
    cargo = pilot.send("cargo", station)
    if not any("crewReport" in c for c in cargo):
        raise AssertionError(f"the experiment is gone: {cargo}")
    pilot.send("control", "give", f"Player{passenger.name}")
    wait("the passenger flies", 15, lambda: not passenger.send("status")["spectating"], passenger)
    keeps_the_cargo(games, station, passenger, cargo)


def keeps_the_cargo(games, station, sender, expected):
    """All games have the same experiments and stored parts in the station, and the server too after another player sent it."""
    def everywhere(when):
        try:
            wait(f"all have the cargo {when}", 15, lambda: all(g.send("cargo", station) == expected for g in games))
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {expected}, {[g.send('cargo', station) for g in games]}") from None

    everywhere("at once")
    sender.send("resend")
    time.sleep(5)
    everywhere(f"after {sender.name} sent the station")
    server.command("/backup now")
    time.sleep(3)
    stored = (server.data / f"Universe/Vessels/{station}.txt").read_text(errors="replace")
    missing = [c for c in expected if not re.search(rf"= {re.escape(c.split(' ', 1)[1])}$", stored, re.M)]
    print(f"     cargo of the station in {len(games)} games and on the server: {expected}")
    if missing:
        raise AssertionError(f"the server lost {missing}")


def experiments(games):
    """A goes outside from a station while B's craft is near, puts a repair kit into the station and brings an experiment in. Then A leaves, and
    B flies the station. Neither is lost, in no game and not on the server."""
    owner, near = games
    for game in games:
        to_orbit(game, 120)
    rendezvous(owner, near)
    station = active(owner)["id"]
    wait("A has a kerbal", 20, lambda: owner.send("aboard")["own"], owner)
    kerbal, before = owner.send("aboard")["own"], owner.send("cargo", station)
    owner.send("eva", kerbal)
    wait("A is outside", 30, lambda: active(owner)["type"] == "EVA" and not active(owner)["packed"], owner)
    wait("B sees the kerbal outside", 20, lambda: kerbal not in vessels(near)[station]["crew"], near)
    owner.send("experiment")
    owner.send("stow", station)
    owner.send("tohatch", station)
    time.sleep(1)
    owner.send("board", station)
    wait("both see the kerbal aboard", 30, lambda: all(kerbal in vessels(g)[station]["crew"] for g in games))
    cargo = owner.send("cargo", station)
    if len(cargo) != len(before) + 2:
        raise AssertionError(f"A brought nothing: {before} became {cargo}")
    wait("B has the cargo", 15, lambda: near.send("cargo", station) == cargo, near)
    to_space_center(owner)
    near.send("switch", station)
    wait("B flies the station", 20, lambda: active(near)["id"] == station and active(near)["control"] == f"Player{near.name}", near)
    keeps_the_cargo([near], station, near, cargo)


def unheard(games):
    """B goes outside while A's game shows a loading screen. After that B's kerbal is in one place, also for a player who joins later."""
    pilot, passenger = games
    station = station_with_both(games)
    kerbal = passenger.send("aboard")["own"]
    pilot.send("scene", "TRACKSTATION")
    passenger.send("eva", kerbal)
    print(f"     {kerbal} goes outside, the pilot's game is in {pilot.send('status')['scene']}")
    wait("the passenger is outside", 30, lambda: active(passenger)["type"] == "EVA" and not active(passenger)["packed"], passenger)
    outside = active(passenger)["id"]

    def in_one_place(what):
        pilot.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
        wait(f"{pilot.name} sees the kerbal outside", 30, lambda: outside in vessels(pilot), pilot)
        time.sleep(3)
        for game in games:
            crews = {k: sorted(v["crew"]) for k, v in vessels(game).items()}
            print(f"     {what}, {game.name} sees {list(crews.values())}")
            if crews[outside] != [kerbal] or len(crews[station]) != 3 or kerbal in crews[station]:
                raise AssertionError(f"{kerbal} is not in one place only: {crews}")

    in_one_place("after the loading screen")
    to_space_center(pilot)
    pilot.send("disconnect")
    join(pilot)
    pilot.send("scene", "TRACKSTATION")
    in_one_place("after a new connection")


def in_order(frames, column):
    """What a column of recorded frames shows, one entry for each change: what, in how many frames, and how long."""
    runs = []
    for number, frame in enumerate(frames):
        if not runs or runs[-1][0] != frame[column]:
            runs.append((frame[column], number))
    ends = [first for _, first in runs[1:]] + [len(frames) - 1]
    return [(what, end - first, round((frames[end][0] - frames[first][0]) * 1000)) for (what, first), end in zip(runs, ends)]


def degrees(one, other):
    return math.degrees(math.acos(max(-1, min(1, sum(a * b for a, b in zip(one, other))))))


def cuts(frames):
    """Where the view was somewhere else in the next frame, not on the way there: how far, how many degrees, after how many ms, and the cameras."""
    found = []
    earlier = 0
    for i, ((start, camera, place, direction, _, _), (end, next_camera, next_place, next_direction, _, _)) in enumerate(zip(frames, frames[1:])):
        # A frame moves the camera by the length of the frame before it.
        step, turn, seconds, earlier = math.dist(place, next_place), degrees(direction, next_direction), max(end - start, earlier), end - start
        # KSP's camera has no speed. It goes 10 % of the way that is left in every 10 ms, so in a long frame it can go a meter or two, but it does
        # not arrive at once.
        way = math.dist(place, next((frame[2] for frame in frames[i + 1:] if frame[0] > end + 0.5), frames[-1][2]))
        if step > max(0.6, 15 * seconds, min(2, min(0.95, 13 * seconds) * way)) or turn > max(15, 500 * seconds):
            found.append((round(step, 2), round(turn), round(seconds * 1000), camera, next_camera))
    return found


def goes_out_and_in(goer, watchers, station, through_hatch=True, brings=0):
    """Goes outside through a hatch of FreeIva and comes back through it, or from a seat to a seat as in KSP alone, and records every frame of
    all games. Returns what is wrong."""
    kerbal, places = goer.send("aboard")["own"], [w.send("aboard")["feet"] for w in watchers]
    games, mistakes = [goer, *watchers], []

    def builds():
        return [g.log.read_text(errors="replace").count(f"Reloading vessel {station}") for g in games]

    def recorded(what, how, seconds):
        for game in games:
            game.send("follow", kerbal, station)
        time.sleep(0.5)
        how()
        time.sleep(seconds)
        frames = {g.name: g.send("followed") for g in games}
        (goer.run_dir / f"hatch {goer.name} {what}.json").write_text(json.dumps(frames))
        if short := [name for name, seen in frames.items() if not seen or seen[-1][0] - seen[0][0] < seconds]:
            raise AssertionError(f"{short} did not record the way {what}")
        jumps = cuts(frames[goer.name]) if through_hatch else []
        print(f"     {goer.name} goes {what} and looks from {in_order(frames[goer.name], 1)}, the view jumps {len(jumps)} times {jumps}")
        if jumps:
            mistakes.append(f"the view of {goer.name} jumps on the way {what}: {jumps}")
        for watcher in watchers:
            seen = in_order(frames[watcher.name], 4)
            inside = [frame[5] for frame in frames[watcher.name] if frame[4] == "inside"]
            away = max((math.dist(place, inside[0 if what == "out" else -1]) for place in inside), default=0)
            print(f"     {watcher.name} sees {kerbal} {seen}, inside at most {away:.2f} m from the hatch")
            if [where for where, _, _ in seen] != (["inside", "outside"] if what == "out" else ["outside", "inside"]) or away > 0.8:
                mistakes.append(f"{watcher.name} sees {goer.name} go {what}: {seen}, {away:.2f} m from the hatch")

    before = builds()
    if through_hatch:
        exits = [i for i, h in enumerate(goer.send("freeiva", "hatches")) if h["outside"]]
        goer.send("freeiva", "gohatch", exits[0])
        time.sleep(2)
    recorded("out", lambda: goer.send("freeiva", "open", exits[0]) if through_hatch else goer.send("eva", kerbal), 5)
    if active(goer)["type"] != "EVA":
        raise AssertionError(f"{goer.name} is not outside: {active(goer)}")
    for _ in range(brings):
        goer.send("experiment")
    recorded("in", lambda: goer.send("hold", "EVA_Board", 0.1) if through_hatch else goer.send("board", station), 5)
    if active(goer)["id"] != station or through_hatch and goer.send("freeiva", "state")["buckled"]:
        raise AssertionError(f"{goer.name} does not stand inside: {active(goer)}, {goer.send('freeiva', 'state')}")
    states = {g.name: g.send("aboard") for g in games}
    for watcher, place in zip(watchers, places):
        if through_hatch:
            sees_the_other(states, goer, watcher)
        stays_there(watcher, place)
    if builds() != before:
        mistakes.append(f"the station was built again when {goer.name} went out and in: {before} became {builds()}")
    return mistakes


def roles(games):
    """B asks to be the engineer: the stages, the action groups and the menus of the parts work for B, once for every press and with the same
    result in both games, and the stages not for A any more until A takes them back. Nothing drops while B sees other stages than A, and A's
    SAS stays on when B's game builds the vessel again. Then B is the navigator: the maneuvers are B's, and both have the same target. A role
    ends when B gets the controls or leaves."""
    pilot, passenger = games
    pilot.send("upgradeall", "now")
    wait("both have the upgraded buildings", 30, lambda: all(g.send("upgradeall") == 1 for g in games))
    ship = station_with_both(games, "VAB/Kerbal X.craft", 3)
    us = {g.name: f"Player{g.name}" for g in games}

    def have(what, **expected):
        wait(what, 15, lambda: all({k: g.send("aboard")[k] for k in expected} == expected for g in games))

    def craft():
        return [g.send("ship") for g in games]

    def both(what, view):
        """Waits until both games show the same, which fulfils the condition."""
        seen = []
        try:
            wait(what, 15, lambda: seen.append([view(c) for c in craft()]) or seen[-1][0] is not None and seen[-1][0] == seen[-1][1])
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {seen[-1]}") from None
        print(f"     {what}: {str(seen[-1][0])[:200]}", flush=True)
        return seen[-1][0]

    def presses(game, key):
        """What a key changed in the game of the pilot, and in the other one."""
        before = craft()
        game.send("hold", key, 0.1)
        time.sleep(4)
        after = craft()
        return [{k: (b[k], a[k]) for k in ("stage", "parts", "groups") if b[k] != a[k]} for b, a in zip(before, after)]

    def group(changes, name):
        return [{k: v for k, v in (c.get("groups") or ({}, {}))[1].items() if v != c["groups"][0][k]} if c.get("groups") else {} for c in changes]

    def rebuilds():
        """A sends the vessel as after every experiment that is kept, and B's game builds it again."""
        count = lambda: passenger.log.read_text(errors="replace").count(f"Reloading vessel {ship}")
        before = count()
        pilot.send("rebuild")
        wait("B's game builds the vessel again", 30, lambda: count() > before, passenger)
        time.sleep(6)

    if any(presses(passenger, "CustomActionGroup1")):
        raise AssertionError("a passenger without a role has the action groups")
    passenger.send("control", "ask", "Engineer")
    wait("the pilot is asked", 10, lambda: pilot.send("control", "questions") == [f"{us[passenger.name]} asks to be the engineer."], pilot)
    pilot.send("control", "press", "Give")
    have("B is the engineer", pilot=us[pilot.name], engineer=us[passenger.name], navigator=None)

    if not pilot.send("ship")["sas"]:
        pilot.send("control", "sas")
    rebuilds()
    if not pilot.send("ship")["sas"]:
        raise AssertionError("SAS went off in A's game because B's game built the vessel again")
    pilot.send("control", "sas")

    for key, name in (("CustomActionGroup1", "Custom01"), ("LANDING_GEAR", "Gear"), ("HEADLIGHT_TOGGLE", "Light")):
        mine, theirs = presses(pilot, key), presses(passenger, key)
        print(f"     {key}: A changes {mine}, B changes {group(theirs, name)}", flush=True)
        if any(mine) or [list(c) for c in group(theirs, name)] != [[name]] * 2:
            raise AssertionError(f"{key} works for the wrong player: {mine}, {theirs}")

    both("the stages", lambda c: c["stages"])
    moved = next(part for part, stage in craft()[1]["stages"].items() if stage == craft()[1]["stage"] - 1)
    passenger.send("restage", moved, 0)
    if any(changes := presses(passenger, "LAUNCH_STAGES")):
        raise AssertionError(f"a stage dropped that B did not see: {changes}")
    both("B sees the stages of A again", lambda c: c["stages"])

    for _ in range(2):
        mine, theirs = presses(pilot, "LAUNCH_STAGES"), presses(passenger, "LAUNCH_STAGES")
        print(f"     stages: A changes {mine}, B changes {[{k: c[k] for k in c if k != 'groups'} for c in theirs]}", flush=True)
        if any(mine) or theirs[0]["stage"][0] - theirs[0]["stage"][1] != 1:
            raise AssertionError("not one stage for each press of the engineer")
    both("both have the same vessel", lambda c: (c["stage"], c["parts"]))

    engine, twins = next((name, e["twins"]) for name, e in craft()[0]["engines"].items() if e["twins"])
    was = both("one engine of several", lambda c: c["engines"][engine]["on"])
    passenger.send("menu", "press", engine, "Shutdown" if was else "Activate")
    both("B switches the engine", lambda c: {c["engines"][engine]["on"]} == {not was} or None)
    if {pilot.send("ship")["engines"][twin]["on"] for twin in twins} != {was}:
        raise AssertionError("the button of one engine switched the others too")
    passenger.send("menu", "set", engine, "thrustPercentage", 40)
    both("B limits the engine", lambda c: c["engines"][engine]["limit"] == 40 or None)

    tank, giver = [t for t, _ in sorted(craft()[0]["tanks"].items(), key=lambda t: t[1]["stage"])][:2]
    passenger.send("menu", "flow", tank, "LiquidFuel")
    wait("B closes a tank", 15, lambda: not pilot.send("ship")["tanks"][tank]["open"], pilot)
    passenger.send("menu", "flow", tank, "LiquidFuel")
    wait("B opens it again", 15, lambda: pilot.send("ship")["tanks"][tank]["open"], pilot)
    passenger.send("menu", "priority", tank, 1)
    both("B changes which tank is emptied first", lambda c: c["tanks"][tank]["priority"] or None)
    pilot.send("settank", tank, "LiquidFuel", 0)
    wait("both see the empty tank", 15, lambda: all(c["tanks"][tank]["amount"] < 1 for c in craft()))
    total = sum(t["amount"] for t in pilot.send("ship")["tanks"].values())
    passenger.send("menu", "open", tank, giver)
    time.sleep(2)
    if passenger.send("menu", "pump", tank, "LiquidFuel") != 1:
        raise AssertionError("KSP does not pump from the other tank")
    wait("B pumps fuel", 20, lambda: pilot.send("ship")["tanks"][tank]["amount"] > 20, pilot)
    passenger.send("menu", "stop", tank, "LiquidFuel")
    time.sleep(5)
    amounts = [{t: round(c["tanks"][t]["amount"]) for t in (tank, giver)} for c in craft()]
    left = sum(t["amount"] for t in pilot.send("ship")["tanks"].values())
    print(f"     pumped: {amounts}, {total:.1f} in all became {left:.1f}", flush=True)
    if abs(total - left) > 0.5 or any(abs(amounts[0][t] - amounts[1][t]) > 1 for t in amounts[0]):
        raise AssertionError("the games do not agree about the fuel, or some is lost")

    pilot.send("control", "takeback", "Engineer")
    have("A takes the role back", engineer=None)
    mine, theirs = presses(pilot, "CustomActionGroup1"), presses(passenger, "CustomActionGroup1")
    if not all(mine) or any(theirs):
        raise AssertionError(f"the action groups are not A's again: {mine}, {theirs}")

    pilot.send("maneuver", "add", 600, 0, 0, 50)
    pilot.send("control", "give", us[passenger.name], "Navigator")
    have("B is the navigator", engineer=None, navigator=us[passenger.name])

    def plans():
        return [[round(n[3], 1) for n in g.send("plans")["nodes"]] for g in games]

    def same_plans(what, expected):
        wait(what, 15, lambda: plans() == [expected] * 2)
        may = [g.send("plans")["mayEdit"] for g in games]
        print(f"     {what}: {plans()}, may change them: {may}", flush=True)
        return may

    if same_plans("B has the plan of A", [50]) != [False, True]:
        raise AssertionError("not only the navigator plans")
    passenger.send("maneuver", "change", 0, 120)
    passenger.send("maneuver", "add", 1200, 0, 0, 30)
    same_plans("A gets the plan of B", [120, 30])

    def target(game):
        return game.send("aboard")["target"]

    pilot.send("target", "Mun")
    wait("B has the target of A", 10, lambda: target(passenger) == "Mun", passenger)
    passenger.send("target", "Minmus")
    wait("A has the target of B", 10, lambda: target(pilot) == "Minmus", pilot)
    rebuilds()
    if [target(g) for g in games] != ["Minmus"] * 2:
        raise AssertionError(f"the targets after B's game built the vessel again: {[target(g) for g in games]}")
    passenger.send("target", "none")
    wait("neither has a target", 10, lambda: [target(g) for g in games] == [None, None])

    pilot.send("control", "give", us[passenger.name])
    have("B gets the controls and needs no role", pilot=us[passenger.name], navigator=None)
    if same_plans("the plan stays", [120, 30]) != [False, True]:
        raise AssertionError("not only the pilot plans")
    for role in ("Engineer", "Navigator"):
        passenger.send("control", "give", us[pilot.name], role)
    have("A has both roles", engineer=us[pilot.name], navigator=us[pilot.name])
    to_space_center(pilot)
    wait("the roles end when A leaves", 20, lambda: (lambda s: (s["engineer"], s["navigator"]))(passenger.send("aboard")) == (None, None), passenger)
    if not passenger.send("plans")["mayEdit"] or not any(presses_alone(passenger, "CustomActionGroup1")):
        raise AssertionError("B does not have everything again")


def presses_alone(game, key):
    before = game.send("ship")["groups"]
    game.send("hold", key, 0.1)
    time.sleep(2)
    return [k for k, v in game.send("ship")["groups"].items() if v != before[k]]


def hatch(games):
    """B goes outside through a hatch of FreeIva and comes back through it, then A, who flies the station until then. The view of the one who
    goes never jumps. The other sees the kerbal in one place in every frame: at the hatch, never in its seat, never twice and never nowhere.
    B does the same once more from a seat, as without FreeIva. Needs --mods FreeIva,ModuleManager."""
    pilot, passenger = games
    station = station_with_both(games)
    for game in games:
        walk(game, 0.5)
    mistakes = goes_out_and_in(passenger, [pilot], station) + goes_out_and_in(pilot, [passenger], station)
    sits_down(passenger)
    if mistakes := mistakes + goes_out_and_in(passenger, [pilot], station, through_hatch=False):
        raise AssertionError("; ".join(mistakes))


def ladder_end(games):
    """A kerbal can board where its ladder ends, too. KSP only offers it in the middle of a ladder, and with ReStock a kerbal that comes out of the
    hatch of the Mk2 lander can is often at the end at once: then the key to board did nothing. KSP alone, without a server, still does nothing."""
    walker = games[0]

    def boards():
        rocket = active(walker)["id"]
        kerbal = walker.send("eva")
        wait("the kerbal holds on to the ladder", 30, lambda: "Ladder" in (see(walker, kerbal)["eva"]["state"] or ""), walker)
        time.sleep(1)
        end = walker.send("ladderend")
        if "End Reached" not in end["state"] or not end["hatch"]:
            raise AssertionError(f"the kerbal is not at the end of a ladder with the hatch in reach: {end}")
        walker.send("hold", "EVA_Board", 0.1)
        try:
            wait("the kerbal is aboard", 5, lambda: active(walker)["id"] == rocket and kerbal not in vessels(walker), walker)
        except TimeoutError:
            return False
        return True

    launch(walker, "VAB/Jumping Flea.craft", "LaunchPad")
    connected = boards()
    walker.send("disconnect")
    main_menu(walker)
    walker.send("boardatend", False)
    try:
        walker.send("localgame")
        walker.until("the space center of KSP itself", 60, lambda s: s["scene"] == "SPACECENTER" and s["sceneAge"] > 3)
        walker.send("launch", "VAB/Jumping Flea.craft", "LaunchPad")
        walker.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait("the vessel is on the ground", 60, lambda: not active(walker)["packed"], walker)
        time.sleep(2)
        alone = boards()
    finally:
        walker.send("boardatend", True)
        walker.send("scene", "MAINMENU")
    walker.until("main menu", 60, lambda s: s["scene"] == "MAINMENU")
    time.sleep(3)
    join(walker)
    print(f"     the kerbal boards at the end of the ladder: {connected}, in KSP alone: {alone}")
    if not connected:
        raise AssertionError("the key to board does nothing at the end of a ladder")
    if alone:
        raise AssertionError("KSP alone does it, too, so LMP need not")


@players(3)
def three_hatch(games):
    """As hatch, and a third player aboard, who does not fly either, sees the same. The experiment that B brings is still there when the third
    one flies. Needs --mods FreeIva,ModuleManager."""
    a, b, c = games
    station = station_with_both([a, b])
    comes_aboard(c, station)
    wait("C has a kerbal", 20, lambda: c.send("aboard")["own"], c)
    for game in games:
        walk(game, 0.5)
    if mistakes := goes_out_and_in(b, [a, c], station, brings=1):
        raise AssertionError("; ".join(mistakes))
    cargo = b.send("cargo", station)
    wait("all have the experiment", 15, lambda: any("crewReport" in c for c in cargo) and all(g.send("cargo", station) == cargo for g in games))
    a.send("control", "give", "PlayerC")
    wait("C flies", 15, lambda: not c.send("status")["spectating"], c)
    keeps_the_cargo(games, station, c, cargo)


def onekerbal(games):
    """A station with one kerbal: A is the kerbal, B has none and looks through its eyes. A goes outside and comes back, and B can look again."""
    pilot, guest = games
    launch(pilot, STATION, "LaunchPad", 1)
    pilot.send("orbit", 120)
    wait("the station is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
    station = active(pilot)["id"]
    guest.send("scene", "TRACKSTATION")
    guest.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait("the guest finds the station", 30, lambda: station in vessels(guest), guest)
    time.sleep(2)
    guest.send("fly", station)
    guest.until("aboard", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"] and s["spectating"])
    wait("the pilot has the kerbal", 20, lambda: pilot.send("aboard")["own"] is not None, pilot)
    kerbal = pilot.send("aboard")["own"]

    def looks_through_its_eyes(when):
        # KSP refuses as long as the portrait of the kerbal shows no signal. A second key press when it works would leave the cabin again.
        wait("the guest looks inside", 20, lambda: guest.send("aboard")["camera"] or guest.send("iva") and time.sleep(1), guest)
        time.sleep(2)
        state = guest.send("aboard")
        print(f"     {when} {guest.name} is {state['own']} and looks through the eyes of {state['camera']}")
        if state["own"] is not None or state["camera"] != kerbal:
            raise AssertionError(f"{guest.name} does not look through the eyes of {kerbal}: {state}")

    looks_through_its_eyes("at first")
    pilot.send("eva", kerbal)
    wait("the guest sees that nobody is aboard", 30, lambda: guest.send("aboard")["crew"] == {}, guest)
    time.sleep(2)
    if guest.send("aboard")["camera"] is not None:
        raise AssertionError(f"{guest.name} still looks through the eyes of somebody who left")
    wait("the pilot is outside", 30, lambda: active(pilot)["type"] == "EVA" and not active(pilot)["packed"], pilot)
    pilot.send("tohatch", station)
    time.sleep(1)
    pilot.send("board", station)
    wait("both see the kerbal aboard", 30, lambda: all(kerbal in g.send("aboard")["crew"] for g in games))
    time.sleep(3)
    looks_through_its_eyes("after the kerbal came back")


def outside_the_station(games):
    """B is outside the common station. Returns the station, its parts and crew before, and the crew cabin."""
    pilot, passenger = games
    station = station_with_both(games)
    before = agree(games, "both see the same station", 20, one_vessel)
    kerbal = passenger.send("aboard")["own"]
    part = next(int(seat.split()[-1]) for v in vessels(pilot).values() for seat in v["seats"].values() if seat.startswith("crewCabin"))
    passenger.send("eva", kerbal)
    wait("the passenger is outside", 30, lambda: active(passenger)["type"] == "EVA" and not active(passenger)["packed"], passenger)
    agree(games, "both see the kerbal outside", 20, two_vessels)
    return station, before, part


def board_dropped(games):
    """A drops the crew cabin just before B climbs into it, and B's game hears of that while the kerbal is on the way in. The kerbal goes with
    the cabin for both, and on the server too."""
    pilot, passenger = games
    station, before, part = outside_the_station(games)
    passenger.send("tohatch", station, part)
    time.sleep(1)
    kerbal = active(passenger)["name"]
    passenger.send("deaf", "boarding")
    pilot.send("decouple", part)
    time.sleep(3)
    if len([v for v in vessels(passenger).values() if v["type"] != "EVA"]) != 1:
        raise AssertionError("B's game heard of the split too early")
    passenger.send("board", station, part)
    after = agree(games, "both see the same two vessels with everybody", 30, lambda v: two_vessels(v) if total(crew_and_parts(v)) == total(before) else None)
    print(f"     {total(before)} became {list(after.values())}")
    cabin, = set(after) - {station}
    if kerbal not in [k for k, _ in after[cabin][1]]:
        raise AssertionError(f"{kerbal} is not in the cabin: {after}")
    server.command("/backup now")
    time.sleep(3)
    stored = {f.stem: f.read_text(errors="replace") for f in (server.data / "Universe/Vessels").glob("*.txt")}
    if set(stored) != {station, cabin} or f"crew = {kerbal}" not in stored[cabin]:
        raise AssertionError(f"the server has {[(k, kerbal in v) for k, v in stored.items()]}, not {station} and {cabin} with {kerbal}")


def board_and_split(games):
    """B climbs in at the same moment as A drops the part with the crew cabin, which can also be the part that B climbs into. Nothing comes
    back, nothing breaks, and every kerbal is in one place."""
    pilot, passenger = games
    station, before, part = outside_the_station(games)
    hatch = passenger.send("tohatch", station)
    time.sleep(1)
    with concurrent.futures.ThreadPoolExecutor() as both:
        for done in [both.submit(passenger.send, "board", station, hatch), both.submit(pilot.send, "decouple", part)]:
            done.result()
    time.sleep(5)
    after = agree(games, "both see the same two vessels", 30, two_vessels)
    print(f"     {total(before)} became {list(after.values())}")
    if total(after) != total(before):
        raise AssertionError(f"{before} became {after}")


def board_refused(games):
    """Agencies pay for their designs, and nobody else boards their craft. B's kerbal tries to climb into A's craft and stays outside for both.
    Then it climbs back into the own one. Needs --preset bases."""
    restart_server(games, AgencyTooling="true")
    crafts, kerbals = [], []
    for game, site in zip(games, ("LaunchPad", "Runway")):
        if refused := game.send("clicksite", "VAB/Jumping Flea.craft", site):
            raise AssertionError(f"{game.name} may not launch from the {site}: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait(f"{game.name} has the vessel on the ground", 60, lambda: not active(game)["packed"], game)
        time.sleep(3)
        crafts.append(active(game)["id"])
    for game in games:  # the only seat of each craft is free after that
        outside = game.send("eva")
        wait(f"{game.name} is outside", 30, lambda: active(game)["id"] == outside and not active(game)["packed"], game)
        kerbals.append(active(game)["name"])
    walker, kerbal = games[1], kerbals[1]
    outside = active(walker)["id"]

    def places():
        return [[k for k, v in vessels(g).items() if kerbal in v["crew"]] for g in games]

    wait("both see the kerbal outside", 30, lambda: places() == [[outside]] * 2)
    wait("B loads A's craft", 60, lambda: vessels(walker)[crafts[0]]["loaded"], walker)
    for craft, expected in zip(crafts, (outside, crafts[1])):
        walker.send("tohatch", craft)
        time.sleep(1)
        walker.send("board", craft)
        time.sleep(8)
        print(f"     {kerbal} climbs into the craft of {'A' if craft == crafts[0] else 'B'} and is {'outside' if places() == [[outside]] * 2 else 'aboard'}")
        if places() != [[expected]] * 2 or active(walker)["id"] != expected:
            raise AssertionError(f"{kerbal} is in {places()}, not in {expected}, and B in {active(walker)}")


def boards_while_docking(games, ship_type):
    """B climbs back into the own ship after A's station docked to it, but before B's game hears of that. Then both have one vessel with
    everybody aboard, and the server too."""
    pilot, walker = games
    for game in games:
        to_orbit(game, 120)
    rendezvous(pilot, walker)
    ship, kerbal = active(walker)["id"], walker.send("aboard")["own"]
    set_type(games, active(pilot)["id"], "Rover")
    set_type(games, ship, ship_type)
    before = agree(games, "both see two vessels", 20, two_vessels)
    walker.send("eva", kerbal)
    wait("the walker is outside", 30, lambda: active(walker)["type"] == "EVA" and not active(walker)["packed"], walker)
    wait("the pilot sees the kerbal outside", 20, lambda: kerbal not in vessels(pilot)[ship]["crew"], pilot)
    walker.send("deaf", 120)
    try:
        dock(pilot, ship)
        if ship not in vessels(walker) or kerbal in vessels(walker)[ship]["crew"]:
            raise AssertionError("B's game heard of the docking too early")
        walker.send("tohatch", ship)
        time.sleep(1)
        walker.send("board", ship)
        time.sleep(1)
    finally:
        walker.send("deaf", 0)
    after = agree(games, "both see one vessel with everybody aboard", 30, lambda v: one_vessel(v) if total(crew_and_parts(v)) == total(before) else None)
    print(f"     {before} became {after}")
    merged, = [k for k, v in vessels(pilot).items() if v["type"] != "Debris"]
    server.command("/backup now")
    time.sleep(3)
    stored = {f.stem: f.read_text(errors="replace") for f in (server.data / "Universe/Vessels").glob("*.txt")}
    if set(stored) != {merged} or f"crew = {kerbal}" not in stored[merged]:
        raise AssertionError(f"the server has {[(k, kerbal in v) for k, v in stored.items()]}, not {merged} with {kerbal}")


def board_docked(games):
    """B climbs into the own ship, which is part of A's station since a moment."""
    boards_while_docking(games, "Probe")


def board_docked_to(games):
    """B climbs into the own ship, to which A's craft docked a moment ago."""
    boards_while_docking(games, "Station")


def behind(path, place, now):
    """How far a place is beside a path of places and times, and how long ago the path was there."""
    found = []
    for (one, start), (other, end) in zip(path, path[1:]):
        step = [b - a for a, b in zip(one, other)]
        length = sum(s * s for s in step)
        part = min(1, max(0, sum(s * (p - a) for s, p, a in zip(step, place, one)) / length)) if length > 1e-8 else 1
        found.append((round(math.dist(place, [a + part * s for a, s in zip(one, step)]), 3), now - start - part * (end - start)))
    return min(found)


def props(games):
    """B takes a thing in the cabin, walks with it and throws it; A sees it at the same place. It stays there when the vessel is built again
    and for a player who comes aboard later, and then A takes it."""
    pilot, passenger = games
    station = station_with_both(games)
    for game in games:
        walk(game, 0.5)
    # The big cabin, where nothing holds a kerbal that floats away.
    passenger.send("freeiva", "go", next(int(seat.split()[-1]) for seat in active(passenger)["seats"].values() if seat.startswith("crewCabin")), 0)
    stands_still(passenger)
    things = passenger.send("freeiva", "props")
    print(f"     {len(things)} things in the station, both games agree: {things == pilot.send('freeiva', 'props')}")
    part, number, name = things[0]
    log = {}

    def places():
        return [g.send("freeiva", "prop", part, number) for g in games]

    def same(what, centimeters=5, degrees=6):
        seen = []
        try:
            wait(f"both see the {name} at the same place: {what}", 15, lambda: seen.append(places()) or
                 (apart(*seen[-1])[0] < centimeters / 100 and apart(*seen[-1])[1] < degrees))
        finally:
            log[what] = seen
            distance, turn = apart(*seen[-1])
            print(f"     {what}: {distance * 100:.1f} cm and {turn:.0f} degrees apart, held by {[g.name for g, p in zip(games, seen[-1]) if p['held']]}")
        return seen[-1]

    def built_again():
        rebuilt = f"[LMP]: Vessel {station} reloaded"
        count = passenger.log.read_text(errors="replace").count(rebuilt)
        feet = passenger.send("aboard")["feet"]
        pilot.send("rebuild")
        wait("the passenger's game builds the station again", 20, lambda: passenger.log.read_text(errors="replace").count(rebuilt) > count, passenger)
        stays_there(passenger, feet)

    def takes(game, what):
        game.send("freeiva", "grab", part, number)
        time.sleep(1)
        before, stood = same(what), game.send("aboard")["feet"]
        game.send("freeiva", "turn", 180)  # it may stand at a wall
        game.send("freeiva", "walk", 1)
        time.sleep(1)
        walked = apart(stood, stands_still(game))[0]
        after = same(f"{what} and walks {walked * 100:.0f} cm")
        if walked < 0.1 or apart(before[1], after[1])[0] < 0.1:
            raise AssertionError(f"{game.name} walked {walked:.2f} m and the {name} came along: {before} {after}")
        return after

    try:
        held = takes(passenger, f"{passenger.name} takes it")
        built_again()
        dropped = same(f"built again while {passenger.name} holds it")
        if dropped[1]["held"] or dropped[1]["ghosts"] or apart(held[1], dropped[1])[0] > 0.5:
            raise AssertionError(f"it did not stay where it was: {held} {dropped}")
        held = takes(passenger, f"{passenger.name} takes it again")
        passenger.send("freeiva", "throw")
        time.sleep(5)
        flight = []
        for _ in range(12):
            flight.append([(g.send("freeiva", "prop", part, number)["position"], time.time()) for g in games])
        log["flight"] = flight
        path = [seen[1] for seen in flight]
        # Moves of less than 5 mm are not sent, so a thing that hardly moves has no delay that means anything.
        off, late = zip(*(behind(path, *seen[0]) if math.dist(seen[0][0], seen[1][0]) > 0.01 else (0, 0) for seen in flight[4:]))
        print(f"     thrown: it flies {math.dist(path[0][0], path[-1][0]):.1f} m in {path[-1][1] - path[0][1]:.0f} s, {pilot.name} sees it "
              f"{max(off) * 100:.1f} cm beside the path and up to {max(late):.1f} s late")
        if apart(held[1], places()[1])[0] < 0.1 or max(off) > 0.05 or max(late) > 1.5:
            raise AssertionError(f"it does not fly the same: {flight}")

        # A new interior has everything in its first place. The game that throws it does not move it any more then, so it lies still.
        built_again()
        lies = same("after a rebuild")

        to_space_center(pilot)
        fly(pilot, station)
        wait("the pilot is back aboard", 20, lambda: pilot.send("aboard")["others"], pilot)
        walk(pilot, 0.5)
        if apart(same(f"{pilot.name} comes back")[0], lies[1])[0] > 0.05:
            raise AssertionError(f"it moved while {pilot.name} was away")
        takes(pilot, f"{pilot.name} takes it")
    finally:
        (pilot.run_dir / "props.json").write_text(json.dumps(log, indent=1))


def samekerbal(games):
    """B is the same kerbal again after the space center, a new connection and a restart of the server, unless A was it since then."""
    pilot, passenger = games
    station = station_with_both(games)
    first = passenger.send("aboard")["own"]

    def next_kerbal(game):
        if game.send("aboard")["camera"] is None:
            game.send("iva")
            time.sleep(1)
        before = game.send("aboard")["own"]
        game.send("nextkerbal")
        wait(f"{game.name} is the next kerbal", 10, lambda: game.send("aboard")["own"] not in (None, before), game)
        return game.send("aboard")["own"]

    def comes_back(game, what):
        fly(game, station)
        wait(f"{game.name} has a kerbal", 20, lambda: game.send("aboard")["own"] is not None, game)
        game.send("iva")
        time.sleep(2)
        state = game.send("aboard")
        print(f"     {game.name} after {what}: {state['own']}, looks through the eyes of {state['camera']}")
        return state["own"] if state["own"] == state["camera"] else state

    def expect(what, is_now, was):
        if is_now != was:
            raise AssertionError(f"{what}: {is_now}, not {was}")

    own = next_kerbal(passenger)
    print(f"     {pilot.name} is {pilot.send('aboard')['own']}, {passenger.name} was {first} and is {own}")
    to_space_center(passenger)
    expect("after the space center", comes_back(passenger, "the space center"), own)
    passenger.send("disconnect")
    join(passenger)
    expect("after a new connection", comes_back(passenger, "a new connection"), own)

    to_space_center(passenger)
    wait("the pilot sees that nobody is the kerbal", 10, lambda: pilot.send("aboard")["crew"][own]["player"] is None, pilot)
    before = pilot.send("aboard")["own"]
    tried = [next_kerbal(pilot) for _ in range(4)]
    print(f"     {pilot.name} looks through the eyes of {tried}")
    expect("the pilot tried everybody", tried[-1], before)
    expect("after the pilot tried the kerbal", comes_back(passenger, f"{pilot.name} tried {own}"), own)

    to_space_center(passenger)
    wait("the pilot sees that nobody is the kerbal", 10, lambda: pilot.send("aboard")["crew"][own]["player"] is None, pilot)
    while next_kerbal(pilot) != own:
        pass
    other = comes_back(passenger, f"{pilot.name} took {own}")
    if other == own:
        raise AssertionError(f"both are {own}")
    if other == next(iter(passenger.send("aboard")["crew"])):
        other = next_kerbal(passenger)

    # Whoever comes first may not take the kerbal of the other one.
    restart_server(games)
    expect("the first one after the restart", comes_back(passenger, "the restart"), other)
    expect("the second one after the restart", comes_back(pilot, "the restart"), own)


def kerbals_are(games, assigned, seconds=20):
    """Waits until only the given kerbals are assigned and the others available, in every game and on the server."""
    seen = {}

    def agree_on_it():
        seen.update({"server": server.kerbals(), **{game.name: game.send("agency")["kerbals"] for game in games}})
        return all(states == {name: "Assigned" if name in assigned else "Available" for name in seen["server"]} for states in seen.values())

    try:
        wait(f"only {assigned} are assigned", seconds, agree_on_it)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {seen}") from None


def missing_part(games):
    """A flies a craft with a part of a mod that B does not have. B does not get the craft, but its crew must stay aboard for everybody.
    When an admin removes the craft, the crew comes home."""
    owner, other = games
    server.quit()
    server.allow(MOD_PART)
    server.start()
    for game in games:
        main_menu(game)
        join(game)
    crew = launch(owner, "VAB/LmpModPart.craft", "LaunchPad")
    craft = active(owner)["id"]
    to_space_center(owner)
    other.send("scene", "TRACKSTATION")
    other.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    crew += launch(owner, "VAB/Jumping Flea.craft", "Runway")
    second = active(owner)["id"]
    wait(f"{other.name} sees the second craft", 30, lambda: second in vessels(other), other)
    if craft in vessels(other):
        raise AssertionError(f"{other.name} has the part, so this proves nothing")
    time.sleep(5)  # LMP lets KSP look for lost kerbals a second after a vessel was loaded
    kerbals_are(games, crew, 1)
    other.send("disconnect")
    join(other)
    time.sleep(5)
    kerbals_are(games, crew, 1)
    print(f"     {crew} stay aboard, also after {other.name} joins again")
    other.send("lose", crew[-1])  # like KSP does when a part with a kerbal breaks in this game only
    kerbals_are(games, crew, 5)

    # Who is near a craft that nobody flies has the locks of its crew.
    on_foot = walk_from_space_center([other])[other.name]["name"]
    to_space_center(owner)
    wait(f"{other.name} looks after the second craft", 30, lambda: vessels(other).get(second, {}).get("update") == f"Player{other.name}", other)
    server.clear()
    kerbals_are(games, [on_foot])
    print(f"     they are home after an admin removed the craft, only {on_foot} is outside")


def burns_up(games):
    """A craft with crew falls into the atmosphere while A flies another one. Nobody sees it burn, and its crew stays dead for everybody,
    also after the server started again."""
    pilot = games[0]
    dead = launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    craft = active(pilot)["id"]
    pilot.send("fall")
    to_space_center(pilot)
    flying = launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    started = time.time()
    wait("KSP destroys the falling craft", 240, lambda: craft not in vessels(pilot), pilot)
    print(f"     it burned up {time.time() - started:.0f} s after the next launch")

    agency = pilot.send("agency")["id"]
    members = [game for game in games if game.send("agency")["id"] == agency]  # the others do not list its kerbals

    def states():
        return [{name: known.get(name) for name in dead + flying} for known in (server.kerbals(agency), *(game.send("agency")["kerbals"] for game in members))]

    expected = [{**dict.fromkeys(dead, "Dead"), **dict.fromkeys(flying, "Assigned")}] * (1 + len(members))
    try:
        wait("everybody knows that the crew is dead", 15, lambda: states() == expected)
        restart_server(games)
        time.sleep(5)
        if states() != expected:
            raise AssertionError("the crew changed when the server started again")
    except (TimeoutError, AssertionError) as error:
        raise AssertionError(f"{error}: {states()}") from None
    print(f"     {dead} are dead, {flying} still fly")


def guests(games):
    """B is docked to the station of A's agency, with crew aboard. A terminates the station. Only A's game knows it, and B's agency must hear
    that its kerbals are missing."""
    host, guest = games
    # With trade nobody may launch parts that are not researched.
    restart_server(games, AgencyKerbalsPerAgency="true", AgencyVesselOwnership="true", AgencyTrade="false")
    to_orbit(host, 120)
    to_orbit(guest, 120)
    station, crew = active(host)["id"], active(guest)["crew"]
    agency = guest.send("agency")["id"]
    rendezvous(host, guest)
    set_type(games, active(guest)["id"], "Lander")
    dock(guest, station, host)
    agree(games, "both see one vessel", 20, one_vessel)
    time.sleep(3)
    for game in (guest, host):
        to_space_center(game)
    host.send("scene", "TRACKSTATION")
    host.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait(f"{host.name} finds the station", 30, lambda: station in vessels(host), host)
    time.sleep(2)
    host.send("terminate", station)
    seen = {}

    def missing():
        seen.update({"server": server.kerbals(agency), guest.name: guest.send("agency")["kerbals"]})
        return all(states.get(name) == "Missing" for states in seen.values() for name in crew)

    try:
        wait(f"{guest.name}'s agency hears of its crew", 30, missing)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {crew} in {seen}") from None
    print(f"     {crew} were aboard: {seen[guest.name]}")


def the_others(games, one):
    return [game for game in games if game is not one]


def three_in_orbit(games):
    """Everybody has a station of its own. B and C are 60 m from A on both sides. Returns the ids of the vessels by player."""
    host = games[0]
    for game in games:
        to_orbit(game, 120)
    ships = {game.name: active(game)["id"] for game in games}
    for guest, meters_away in zip(games[1:], (60, -60)):
        wait(f"{guest.name} knows A's vessel", 30, lambda: ships[host.name] in vessels(guest), guest)
        guest.send("rendezvous", ships[host.name], meters_away)

    def all_loaded(game):
        there = vessels(game)
        return all(v in there and there[v]["loaded"] and not there[v]["packed"] for v in ships.values())

    for game in games:
        wait(f"{game.name} loads all three vessels", 60, lambda: all_loaded(game), game)
    return ships


def differences(measured, truth):
    """How much the distances that a player measured differ from the ones of another player, at the same game time."""
    def at(ut, pair):
        before, after = next(((a, b) for a, b in zip(truth, truth[1:]) if a["ut"] <= ut <= b["ut"]), (None, None))
        if before is None:
            return None
        part = (ut - before["ut"]) / ((after["ut"] - before["ut"]) or 1)
        return before["pairs"][pair] + part * (after["pairs"][pair] - before["pairs"][pair])

    return [(abs(m["pairs"][pair] - at(m["ut"], pair)), pair) for m in measured for pair in m["pairs"] if at(m["ut"], pair) is not None]


@players(3)
def three_meet(games):
    """Three vessels close together in orbit: everybody sees them in the same places, also while one moves."""
    ships = three_in_orbit(games)
    time.sleep(3)
    compare_places(games, "at rest")
    line_up(games[1], ships["A"])
    games[1].send("approach", ships["A"], 50, 1.5)
    time.sleep(2)
    moving = compare_places(games, "while B moves", 6)
    pair = next(pair for pair in moving["A"][0]["pairs"] if ships["C"] not in pair)
    path = [m["pairs"][pair] for m in moving["B"]]
    print(f"     B comes from {path[0]:.1f} to {path[-1]:.1f} m")
    if path[0] - path[-1] < 1:
        raise AssertionError(f"B did not move: {path}")


@players(3)
def three_on_foot(games):
    """Three players walk at the space center, one after the other and all at once. Everybody sees the same places and movements."""
    kerbals = {name: kerbal["id"] for name, kerbal in walk_from_space_center(games).items()}
    if len(set(kerbals.values())) != len(games):
        raise AssertionError(f"not a kerbal for each player: {kerbals}")
    for game in games:
        for other in the_others(games, game):
            kerbal = kerbals[other.name]
            wait(f"{game.name} sees {other.name}'s kerbal", 60, lambda: see(game, kerbal) and see(game, kerbal)["loaded"], game)
    for game in games:
        stand_up(game, kerbals[game.name], 0)
    for walker in games:
        kerbal = kerbals[walker.name]
        with holding(walker, "EVA_forward"):
            for watcher in the_others(games, walker):
                looks_the_same(walker, watcher, kerbal, f"{watcher.name} sees {walker.name} walk", clip="wkC_forward")
        for watcher in the_others(games, walker):
            looks_the_same(walker, watcher, kerbal, f"{watcher.name} sees {walker.name} stand", clip="idle")
            same_place(walker, watcher, kerbal)
            tag = see(watcher, kerbal)["tag"]
            if not tag or tag["player"] != f"Player{walker.name}":
                raise AssertionError(f"{watcher.name} sees {tag} above the kerbal of {walker.name}")

    for game in games:
        game.send("record")
    with contextlib.ExitStack() as keys:
        for game in games:
            keys.enter_context(holding(game, "EVA_forward"))
        time.sleep(3)
    time.sleep(3)
    # Now and then KSP lets a kerbal that waits look around, also between two of these requests.
    seen = {game.name: {name: [m for m in movements(game, kerbal) if not m[1].startswith("idle_")] for name, kerbal in kerbals.items()}
            for game in games}
    (games[0].run_dir / "three_on_foot.json").write_text(json.dumps(seen, indent=1))
    for walker in games:
        kerbal, mine = kerbals[walker.name], seen[walker.name][walker.name]
        for watcher in the_others(games, walker):
            theirs = seen[watcher.name][walker.name]
            starts = [next((i for i, m in enumerate(moves) if m[1] == "wkC_forward"), None) for moves in (mine, theirs)]
            delays = None if None in starts else follow(mine[starts[0]:], theirs[starts[1]:])
            if delays is None or follow(theirs[starts[1]:], mine[starts[0]:]) is None:
                raise AssertionError(f"{watcher.name} sees other movements of {walker.name}:\n{mine}\n{theirs}")
            same_place(walker, watcher, kerbal)
            print(f"     all walk: {watcher.name} sees {walker.name} start and stop {', '.join(f'{delay:.2f}' for delay in delays)} s later, "
                  f"{meters(see(walker, kerbal), see(watcher, kerbal)):.2f} m apart in the end")


def clocks_until(games, what, timeout, condition):
    seen = []

    def met():
        seen[:] = [game.send("clock") for game in games]
        return condition(seen)

    try:
        wait(what, timeout, met)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {seen}") from None
    return seen


def one_time(games, label):
    """All players come to normal speed and the same time. A game that was held up for a moment needs some seconds for that."""
    time.sleep(1.5)
    started = time.time()

    def apart(seen):
        return max(clock["difference"] for clock in seen) - min(clock["difference"] for clock in seen)

    seen = clocks_until(games, f"the same time for all after {label}", 20,
                        lambda s: apart(s) < 0.1 and all(x["rate"] == 1 and x["subspace"] != -1 for x in s))
    print(f"     {label}: {apart(seen) * 1000:.0f} ms apart after {time.time() - started:.0f} s")


@players(3)
def three_warp(games):
    """Nobody warps before all three have accepted, one of them can decline, the slowest of the three decides, and players may leave
    and join during the proposal and during the warp."""
    a, b, c = games
    for game, kilometers in zip(games, (3000, 3000, 130)):  # so close to Kerbin KSP allows 100x
        to_orbit(game, kilometers)
    until = functools.partial(clocks_until, games)

    def asks(asker, index, *missing):
        asker.send("rate", index)
        until(f"{asker.name} asks", 5, lambda s: all(x["state"] == "Proposed" and x["missing"] == [f"Player{g.name}" for g in missing] for x in s))

    def nobody_warps():
        time.sleep(1)
        seen = [game.send("clock") for game in games]
        if any(x["rate"] != 1 or x["state"] != "Proposed" for x in seen):
            raise AssertionError(f"the time runs before everybody has accepted: {seen}")

    def ended(what, notice, player, among=games):
        clocks_until(among, what, 5, lambda s: all((x["state"], x["notice"], x["about"]) == ("Idle", notice, [f"Player{player.name}"]) for x in s))
        one_time(among, what)

    def warps(what, rate, slowest, among=games, timeout=5):
        clocks_until(among, f"{what}: {rate}x", timeout, lambda s: all(
            x["state"] == "Warping" and x["rate"] == rate and x["slowest"] in [f"Player{g.name}" for g in slowest] for x in s))
        behind = max(abs(x["planned"]) for _ in range(5) for x in (g.send("clock") for g in among))
        print(f"     {what}: {rate}x, at most {behind:.1f} s behind the plan")
        if behind > rate * 0.2:
            raise AssertionError(f"a game does not follow the plan: {behind} s behind")

    one_time(games, "before")
    asks(a, 5, b, c)
    b.send("rate", 1)
    until("B has accepted, C has not", 5, lambda s: all(x["missing"] == ["PlayerC"] for x in s))
    nobody_warps()
    c.send("hold", "TIME_WARP_STOP", 0.2)
    ended("C declines", "Declined", c)

    asks(a, 5, b, c)
    b.send("rate", 1)
    c.send("rate", 1)
    warps("all have accepted, C is low above Kerbin", 100, [c])
    b.send("rate", 2)
    warps("B wants less", 10, [b])
    b.send("rate", 5)
    warps("B wants more again, C cannot", 100, [c])
    b.send("rate", 0)
    ended("B stops", "Stopped", b)

    asks(a, 5, b, c)
    b.send("rate", 1)
    c.send("rate", 1)
    warps("again", 100, [c])
    c.send("disconnect")
    warps("C, the slowest, has left", 1000, [a, b], [a, b], 15)
    warp_id = a.send("clock")["id"]
    join(c)
    warps("C joins during the warp", 1000, games, timeout=20)
    if {g.send("clock")["id"] for g in games} != {warp_id}:
        raise AssertionError("the warp was interrupted when C joined")
    c.send("rate", 0)
    ended("C stops", "Stopped", c)

    asks(a, 3, b, c)
    b.send("rate", 1)
    c.send("disconnect")
    warps("C left without an answer", 50, [a, b], [a, b], 15)
    a.send("rate", 0)
    ended("A stops", "Stopped", a, [a, b])

    main_menu(c)
    a.send("rate", 3)
    join(c)
    until("C joins during the proposal and is asked too", 5, lambda s: all(x["state"] == "Proposed" and x["missing"] == ["PlayerB", "PlayerC"] for x in s))
    b.send("rate", 1)
    nobody_warps()
    c.send("rate", 1)
    warps("C has accepted too", 50, games)
    a.send("rate", 0)
    ended("A stops again", "Stopped", a)

    asks(a, 3, b, c)
    b.send("rate", 1)
    a.send("disconnect")
    ended("A leaves before C has answered", "Withdrawn", a, [b, c])
    join(a)
    one_time(games, "the end")


def everything(count):
    """A view for agree: the parts, seats and docking ports of all vessels, once there are so many."""
    def view(all_vessels):
        seen = {name: (v["parts"], sorted(v["seats"].items()), v["ports"]) for name, v in all_vessels.items() if v["type"] != "Debris"}
        return len(seen) == count and all(ports for *_, ports in seen.values()) and seen
    return view


@players(3)
def three_docking(games):
    """B docks to A, a kerbal moves over, and they undock, while C flies nearby and sees the same. Then C docks to A's vessel, and B
    to both of them."""
    host, guest, watcher = games
    ships = three_in_orbit(games)
    a, b, c = ships.values()
    for vessel, vessel_type in ((a, "Station"), (b, "Lander"), (c, "Ship")):
        set_type(games, vessel, vessel_type)

    def all_see(what, count):
        try:
            seen = agree(games, what, 30, everything(count))
        except TimeoutError as error:
            ports = {game.name: {name: v["ports"] for name, v in vessels(game).items()} for game in games}
            raise TimeoutError(f"{error}, ports {ports}") from None
        now = sum(parts for parts, _, _ in seen.values()), sorted(kerbal for _, seats, _ in seen.values() for kerbal, _ in seats)
        docked = {name: sorted(state for state in ports.values() if state != "Ready") for name, (_, _, ports) in seen.items()}
        print(f"     {what}: { {next((n for n, s in ships.items() if s == name), name): (seen[name][0], [k for k, _ in seen[name][1]], docked[name]) for name in seen} }")
        if not before.setdefault("all", now) == now:
            raise AssertionError(f"parts or kerbals changed from {before['all']} to {now}")
        for game in games:
            status = game.send("status")
            if status["lmp"] != "Running" or status["scene"] != "FLIGHT":
                raise AssertionError(f"{game.name} was thrown out: {status}")
        return seen

    before = {}
    all_see("three vessels", 3)
    dock(guest, a)
    seen = all_see("B docked to A", 2)
    if set(seen) != {a, c}:
        raise AssertionError(f"another vessel remained: {seen}")
    kerbal, seat = transfer(host, games, seen[a][1])
    agree(games, "all see the kerbal in the new seat", 20, lambda v: v[a]["seats"].get(kerbal, "").endswith(str(seat)))
    all_see(f"{kerbal} moved over", 2)
    time.sleep(3)  # see docking

    host.send("undock")
    apart = agree(games, "three vessels again", 30, three_vessels)
    other, = set(apart) - {active(host)["id"], c}
    host.send("retreat", other, 60)
    wait("B follows the own kerbal", 30, lambda: active(guest)["id"] == other and active(guest)["control"] == "PlayerB", guest)
    for game in games:
        ports_are(game, {"Ready"})
    time.sleep(3)
    all_see("undocked", 3)
    compare_places(games, "after undocking")

    main = active(host)["id"]
    dock(watcher, main)
    all_see("C docked to A", 2)
    time.sleep(3)
    dock(guest, main)
    all_see("B docked to both", 1)
    for game in games:
        game.send("pullports")
    time.sleep(3)
    all_see("all ports stay docked", 1)
    for game in games:
        print(f"     {game.name}: {active(game)['control']} controls, spectating {game.send('status')['spectating']}")
    pilot = next(game for game in games if not game.send("status")["spectating"])
    pilot.send("undock")
    apart = agree(games, "two vessels after the second undocking", 30, two_vessels)
    # KSP keeps both ports closed until they are a meter apart. The others may see them open earlier.
    busy = [sorted(state for state in game.send("ports") if state not in ("Ready", "Docked (docker)", "Docked (dockee)")) for game in games]
    print(f"     ports that wait for more room: {busy}")
    if any(set(states) - {"Disengage"} for states in busy):
        raise AssertionError(f"the ports are in a wrong state: {busy}")
    other, = set(apart) - {active(pilot)["id"]}
    pilot.send("retreat", other, 60)
    all_see("undocked for the second time", 2)


def three_vessels(all_vessels):
    view = crew_and_parts(all_vessels)
    return len(view) == 3 and view


def compare_places(games, what, times=4, limit=1):
    """Compares how far all vessels are from each other. Returns what each player measured. The clock of a slow game is behind the others for a
    while, so it goes on until the games have measured at the same game time."""
    seen = {game.name: [] for game in games}
    first = games[0].name
    for tries in range(times, times + 20):
        while len(seen[first]) < tries:
            for game in games:
                seen[game.name].append(game.send("distances"))
        differ = {game.name: differences(seen[game.name], seen[first]) for game in games[1:]}
        if all(differ.values()):
            break
    else:
        raise AssertionError(f"the clocks of the games are too far apart: { {name: (m[0]['ut'], m[-1]['ut']) for name, m in seen.items()} }")
    worst = {name: max(found)[0] for name, found in differ.items()}
    print(f"     {what}: the distances differ from {first}'s by at most {', '.join(f'{off:.2f} m for {name}' for name, off in worst.items())}")
    if max(worst.values()) > limit:
        raise AssertionError(f"the players do not see the vessels in the same places: {seen}")
    return seen


@players(3)
def three_aboard(games):
    """Three players walk around in one station and see each other. The controls go from A to B to C, and two ask for them at the same
    time. Needs --mods FreeIva,ModuleManager."""
    a, b, c = games
    station = station_with_both([a, b])
    comes_aboard(c, station)
    kerbals = {}

    def each_has_a_kerbal():
        kerbals.update({f"Player{g.name}": g.send("aboard")["own"] for g in games})
        return len(set(kerbals.values()) - {None}) == 3 and all(
            g.send("aboard")["others"] == {k: v for k, v in kerbals.items() if k != f"Player{g.name}"} for g in games)

    wait("each player has a kerbal and knows the others'", 20, each_has_a_kerbal)
    print(f"     {kerbals}")

    def everybody_sees(what):
        time.sleep(1)
        states = {g.name: g.send("aboard") for g in games}
        print(f"     {what}")
        for owner in games:
            for watcher in the_others(games, owner):
                sees_the_other(states, owner, watcher)

    for game in games:
        walk(game, 1.5)
    everybody_sees("one after the other")
    for game in games:
        game.send("freeiva", "turn", 120)
    for game in games:
        game.send("freeiva", "walk", 1.5)
    time.sleep(1.5)
    for game in games:
        stands_still(game)
    everybody_sees("all at the same time")

    def flies(player):
        return all((g.send("aboard")["pilot"], g.send("status")["spectating"]) == (f"Player{player.name}", g is not player) for g in games)

    def questions(game):
        return game.send("control", "questions")

    def turns(player):
        """The station obeys the player, and all three see it turn the same."""
        before = [vessels(g)[station]["rotation"] for g in games]
        player.send("hold", "PITCH_DOWN", 0.3)  # less than half around, as in copilot
        time.sleep(1)
        player.send("control", "halt")
        time.sleep(5)
        after = [vessels(g)[station]["rotation"] for g in games]
        turned = [round(angle(*pair)) for pair in zip(before, after)]
        differ = [round(angle(after[0], other)) for other in after[1:]]
        print(f"     {player.name} holds the key: turned {turned} degrees, {differ} apart")
        if min(turned) < 10 or max(differ) > 10:
            raise AssertionError(f"the station does not turn the same: {turned}, {differ}")

    for game in games:  # FreeIva does not pass on the keys of a kerbal that walks
        sits_down(game)
    wait("everybody sees all three in their seats", 10, lambda: all(
        [c["inSeat"] for c in g.send("aboard")["crew"].values()] == [True] * 4 for g in games))
    for pilot, asker in ((a, b), (b, c)):
        asker.send("control", "ask")
        wait(f"{pilot.name} is asked", 10, lambda: questions(pilot) == [f"Player{asker.name} asks for the controls."], pilot)
        pilot.send("control", "press", "Give")
        wait(f"{asker.name} flies", 10, lambda: flies(asker))
        turns(asker)
    c.send("control", "give", "PlayerA")
    wait("A flies again", 10, lambda: flies(a))

    b.send("control", "ask")
    c.send("control", "ask")
    wait("A sees both questions", 10, lambda: questions(a) == [f"Player{name} asks for the controls." for name in "BC"], a)
    time.sleep(0.5)
    of_b, of_c = a.send("control", "buttons")
    print(f"     A has the buttons {of_b} for B, and {of_c} for C, who asked last and is on top")
    if of_b != ["Give", "Keep"] or of_c[1] != "Keep (hold N)":
        raise AssertionError("the keys do not belong to the question on top")
    a.send("control", "press", "Give", "PlayerC")
    wait("C flies", 10, lambda: flies(c))
    wait("A is not asked any more", 10, lambda: not questions(a), a)
    turns(c)
    for game in games:
        walk(game, 1)
    everybody_sees("after the controls went around")

    to_space_center(c)
    left = [a, b]

    def one_flies():
        pilots = {g.send("aboard")["pilot"] for g in left}
        return pilots in ({"PlayerA"}, {"PlayerB"}) and all(g.send("status")["spectating"] == (f"Player{g.name}" not in pilots) for g in left)

    wait("either A or B flies after the pilot left", 20, one_flies)
    crews = agree(left, "both see the whole crew", 10, lambda v: sorted(v[station]["crew"]))
    print(f"     C left, {a.send('aboard')['pilot']} flies with {crews}")
    if len(crews) != 4 or a.send("aboard")["others"] != {"PlayerB": kerbals["PlayerB"]}:
        raise AssertionError(f"C is still aboard: {crews}, {a.send('aboard')['others']}")


def angle(one, other):
    return math.degrees(2 * math.acos(min(1.0, abs(sum(a * b for a, b in zip(one, other))))))


def launch_for_money(games, payers, game, site, first_orbit=True, craft="VAB/Jumping Flea.craft"):
    """Launches like a player and puts the craft into orbit, so the site is free again. Only the agency of the payers has less funds after
    the launch, and only its first orbit pays."""
    before = {g.name: g.send("agency")["funds"] for g in games}
    refused = game.send("clicksite", craft, site)
    if refused:
        raise AssertionError(f"{game.name} may not launch from the {site}: {refused}")
    game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    wait(f"{game.name} has the vessel on the ground", 60, lambda: not active(game)["packed"], game)
    for payer in payers:
        wait(f"{payer.name} sees the launch of {game.name} in the funds", 15, lambda: payer.send("agency")["funds"] < before[payer.name] - 1, payer)
    after = {g.name: g.send("agency")["funds"] for g in games}
    print(f"     {game.name} launched from the {site}: {before} -> {after}")
    if any(after[g.name] != before[g.name] for g in games if g not in payers):
        raise AssertionError("somebody else paid too")
    if len({round(after[p.name]) for p in payers}) != 1:
        raise AssertionError(f"the funds of one agency differ: {after}")
    time.sleep(2)
    vessel = active(game)["id"]
    game.send("orbit", 120 + 20 * games.index(game))
    wait(f"{game.name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING", game)
    time.sleep(3)
    now = {g.name: g.send("agency")["funds"] for g in games}
    print(f"     {game.name} is in orbit: {now}")
    if any(now[g.name] != before[g.name] for g in games if g not in payers):
        raise AssertionError(f"another agency was paid for what {game.name} did")
    if len({round(now[p.name]) for p in payers}) != 1 or (now[game.name] > after[game.name]) != first_orbit:
        raise AssertionError(f"the agency of {game.name} {'was not paid for its first orbit' if first_orbit else 'was paid again for an orbit'}: {now}")
    return vessel


def comes_back(game):
    main_menu(game)
    join(game)


def same_sites(games, sites):
    for game in games:
        try:
            wait(f"{game.name} knows who owns the launch sites", 15, lambda: game.send("agency")["sites"] == sites, game)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {game.send('agency')['sites']} instead of {sites}") from None


@in_new_universe
@players(3)
def three_agencies(games):
    """Each player has an agency, and pays for the own launches only. Needs --preset bases."""
    agency = {game.name: game.send("agency")["id"] for game in games}
    if len(set(agency.values())) != 3:
        raise AssertionError(f"the players are not in agencies of their own: {agency}")
    ships = {launch_for_money(games, [game], game, "LaunchPad"): game for game in games}
    crews = agree(games, "all see the three craft with their crews", 30, lambda v: set(ships) <= set(v) and {i: sorted(v[i]["crew"]) for i in ships})
    print(f"     crews: { {game.name: crews[ship] for ship, game in ships.items()} }")
    if not all(crews.values()):
        raise AssertionError(f"a craft without crew: {crews}")
    offered = [set(game.send("agency")["contracts"] or []) for game in games]
    print(f"     offered contracts: {[len(o) for o in offered]}")
    if not all(offered) or len(set().union(*offered)) != sum(map(len, offered)):
        raise AssertionError("each agency needs contracts of its own")


@in_new_universe
@players(3)
def two_against_one(games):
    """A creates an agency and takes B in. The two share funds, contracts and craft, and C has nothing to do with it. Needs --preset
    bases."""
    a, b, c = games
    a.send("createagency", "Together")
    comes_back(a)  # whoever changes the agency is sent out and loads the other career when joining again
    together = a.send("agency")["id"]
    wait("B knows the agency", 15, lambda: together in b.send("agency")["fundsOnServer"], b)
    b.send("joinagency", together)
    wait("A is asked and accepts", 15, lambda: a.send("acceptjoin"), a)
    comes_back(b)
    agency = {game.name: game.send("agency")["id"] for game in games}
    print(f"     agencies: {agency}")
    if agency["A"] != together or agency["B"] != together or agency["C"] == together:
        raise AssertionError("the players are in the wrong agencies")

    ship = launch_for_money(games, [a, b], a, "LaunchPad")
    launch_for_money(games, [c], c, "LaunchPad")
    launch_for_money(games, [a, b], b, "Runway", first_orbit=False)
    contracts = [set(game.send("agency")["contracts"] or []) for game in games]
    print(f"     offered contracts: {[len(o) for o in contracts]}, in common {len(contracts[0] & contracts[1])} and {len(contracts[0] & contracts[2])}")
    if not contracts[0] or contracts[0] != contracts[1] or contracts[0] & contracts[2]:
        raise AssertionError("A and B need the same contracts, and C others")

    crew = active(a)["crew"]
    to_space_center(a)
    for game in (c, b):
        to_space_center(game)
        fly(game, ship)
        time.sleep(3)
        state = active(game)["id"], active(game)["control"], game.send("status")["spectating"], active(game)["crew"]
        print(f"     {game.name} goes to A's craft: controlled by {state[1]}, spectating {state[2]}, crew {state[3]}")
        if state != ((ship, "PlayerB", False, crew) if game is b else (ship, None, True, crew)):
            raise AssertionError(f"wrong for {game.name}")


@in_new_universe
def late_meeting(games):
    """A is in orbit, and B still climbs when the two meet. KSP does not count that in A's game, although A is the one who counts the
    meetings of the two. B must, and only once. Needs --preset sharedbase."""
    a, b = games
    for game, site in zip(games, ("LaunchPad", "Runway")):
        launch(game, "VAB/Jumping Flea.craft", site)
        game.send("orbit", 120 + 80 * games.index(game))
        wait(f"{game.name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING", game)
    time.sleep(3)
    old = [len(game.send("paid")) for game in games]
    target = active(a)["id"]
    wait("B knows A's vessel", 30, lambda: target in vessels(b), b)
    b.send("rendezvous", target, 60, 45)  # KSP counts a meeting below 50 m/s; 39 m/s less end the orbit in the atmosphere
    time.sleep(8)
    situations = [active(game)["situation"] for game in games]
    paid = [[name for name, _ in game.send("paid")[count:]] for game, count in zip(games, old)]
    known = [game.send("milestones").get("Kerbin/Rendezvous") for game in games]
    print(f"     {situations}, paid {paid}, known {known}")
    if situations != ["ORBITING", "SUB_ORBITAL"]:
        raise AssertionError(f"B does not climb, so this proves nothing: {situations}")
    if [sum("rendezvous" in name for name in names) for names in paid] != [0, 1] or None in known:
        raise AssertionError("the meeting was not counted once, by B, and known to both")


@in_new_universe
def shared_milestones(games):
    """Two members of one agency climb side by side and meet in orbit. Every milestone is paid once, and both know the same ones. Then both
    go back to the launch of the first one: neither has a milestone from after it. Needs --preset sharedbase."""
    a, b = games
    flea = "VAB/Jumping Flea.craft"
    old = {game.name: len(game.send("paid")) for game in games}
    faults, earlier = [], []

    def payments():
        return {game.name: game.send("paid")[old[game.name]:] for game in games}

    def everything_once(what):
        """The other one hears of a milestone a moment later."""
        def same():
            known = [game.send("milestones") for game in games]
            funds = [game.send("agency")["funds"] for game in games]
            return known[0] == known[1] and abs(funds[0] - funds[1]) < 1

        try:
            wait(f"both know the same milestones and funds {what}", 15, same)
        except TimeoutError as error:
            known = [game.send("milestones") for game in games]
            differ = {path: [k.get(path) for k in known] for path in {*known[0], *known[1]} if known[0].get(path) != known[1].get(path)}
            faults.append(f"{error}: {differ}, funds {[game.send('agency')['funds'] for game in games]}")
        paid = payments()
        print(f"     {what}: {a.send('agency')['funds']:.0f} funds, paid {({name: len(p) for name, p in paid.items()})}")
        names = [name for p in paid.values() for name, _ in p]
        twice = {name for name in names if (earlier + names).count(name) > 1}
        earlier.extend(names)
        if twice:
            faults.append(f"paid twice {what}: {twice}")
        old.update({game.name: len(game.send("paid")) for game in games})
        return a.send("milestones"), a.send("agency")["funds"]

    at_launch = None
    for game, site in zip(games, ("LaunchPad", "Runway")):
        if game is b:
            at_launch = a.send("milestones"), a.send("agency")["funds"]
        refused = game.send("clicksite", flea, site)
        if refused:
            raise AssertionError(f"{game.name} may not launch from the {site}: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait(f"{game.name} has the vessel on the ground", 60, lambda: not active(game)["packed"], game)
    everything_once("after the launches")
    for game in games:
        game.send("ignite")  # a record of speed begins small, and then grows
        time.sleep(1)  # what two members reach within one ping is paid to both
    time.sleep(10)  # a booster that still burns would push the vessel out of its orbit
    for game, kilometers in zip(games, (120, 200)):  # too far apart to meet
        game.send("orbit", kilometers)
        time.sleep(1)
    time.sleep(3)
    if "Kerbin/Rendezvous" in everything_once("after the climb side by side")[0]:
        raise AssertionError("the two met too early, so the next step proves nothing")

    situations = [active(game)["situation"] for game in games]
    if situations != ["ORBITING"] * 2:
        raise AssertionError(f"KSP counts no meeting outside of an orbit, so the next step proves nothing: {situations}")
    rendezvous(a, b)
    time.sleep(5)
    print(f"     the meeting is paid: {payments()}")
    known, _ = everything_once("after the meeting in orbit")
    if "Kerbin/Rendezvous" not in known:
        faults.append(f"nobody counted the rendezvous: {known}")

    press_revert(a, games, "launch")
    earlier.clear()  # what is undone may be paid again
    after = everything_once("after a revert")
    if after != at_launch:
        gained = {path: state for path, state in after[0].items() if at_launch[0].get(path) != state}
        faults.append(f"after the revert the funds are {after[1]} instead of {at_launch[1]}, and these milestones are new: {gained}")
    if faults:
        raise AssertionError("\n       ".join(["", *faults]))


def turn_the_planet(games):
    """Turns the planet by 90 to 270 degrees in the world of each game. Near the ground KSP turns the sky instead, so that only happens in
    space, and the angle is what the scenarios before left."""
    def off(angle):
        return abs(angle % 360 - 180)

    planets = {game: game.send("planet") for game in games}
    wrong = {game: angle for game, (angle, _) in planets.items() if off(angle) > 80}
    if not wrong:
        return
    for game in wrong:
        to_orbit(game, 3000)
    wrong = {game: game.send("planet")[0] for game in wrong}
    turn = min(range(360), key=lambda more: max(off(angle + more) for angle in wrong.values()))
    asker, *others = sorted(games, key=lambda game: game not in wrong)
    asker.send("warpto", asker.send("clock")["ut"] + turn / 360 * planets[asker][1])
    for other in others:
        wait(f"{other.name} is asked for the warp", 5, lambda: other.send("clock")["state"] == "Proposed", other)
        other.send("rate", 1)
    wait("the planet has turned", 120, lambda: all(g.send("clock")["notice"] == "Arrived" and g.send("clock")["index"] == 0 for g in games))
    for game in wrong:
        to_space_center(game)
    server.clear()
    for game in games:
        game.send("crewhome")
    now = {game.name: round(game.send("planet")[0] % 360) for game in games}
    print(f"     the planet was turned by {({game.name: round(angle % 360) for game, (angle, _) in planets.items()})} degrees, now {now}")


def parts_as_fast_as_ksp_says(game, vessel, tolerance=0.05):
    """LMP calculates the speed of all parts of another player's vessel at once, KSP does it for each part."""
    wrong, speed = game.send("partspeed", vessel)
    print(f"     {game.name}: the parts of the other vessel move with {speed:.2f} m/s, at most {wrong:.4f} m/s from what KSP says", flush=True)
    if wrong > tolerance:
        raise AssertionError("the parts of another player's vessel have a wrong speed")


def fast(games):
    """A's rocket flies level at 300 m/s, drops its booster on the way back, and then flies at 100 m/s with A's kerbal on the ladder. B is
    on foot at the space center, with a clock that is more than 2 s behind. B sees everything move as far in every frame as it should, and
    what belongs together stay together."""
    pilot, watcher = games
    turn_the_planet(games)
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    walk_from_space_center([watcher])
    rocket = active(pilot)["id"]
    wait(f"{watcher.name} sees the rocket", 60, lambda: see(watcher, rocket) and see(watcher, rocket)["loaded"], watcher)
    fall_far_behind(watcher, pilot, 2)
    pilot.send("ignite")
    wait("the rocket is high enough", 60, lambda: see(pilot, rocket)["alt"] > 1000, pilot)
    parts_as_fast_as_ksp_says(watcher, rocket, 1)
    faults = []

    def measure(what, speed, *vessel_ids):
        """How evenly the watcher sees the first vessel move, and how far the others are from where they are for the pilot."""
        angle = pilot.send("cruise", speed, *vessel_ids)
        time.sleep(4)
        for game in games:
            game.send("track", *vessel_ids)
        time.sleep(8)
        done, seen = (game.send("tracked") for game in games)
        for game in games:
            game.send("track")
        (pilot.run_dir / f"{what}.json").write_text(json.dumps([done, seen]))

        def place(row, vessel):
            return dict(zip(("lat", "lon", "alt"), row[1 + 3 * vessel:]))

        def apart(row, vessel):
            return math.hypot(meters(place(row, 0), place(row, vessel)), place(row, 0)["alt"] - place(row, vessel)["alt"])

        def steps(rows):
            return [meters(place(a, 0), place(b, 0)) for a, b in zip(rows, rows[1:])]

        def pace(rows):  # a game that does not keep up flies slower
            return sum(steps(rows)) / (rows[-1][0] - rows[0][0])

        if min(len(done), len(seen)) < 100:
            raise AssertionError(f"{what} was not there all the time: {len(done)} and {len(seen)} frames")
        usual = sorted(steps(seen))[len(seen) // 2]
        still, jumps = (100 * sum(map(test, steps(seen))) / len(seen) for test in (lambda s: s < 0.3 * usual, lambda s: s > 2.5 * usual))
        print(f"     {what} at {abs(speed)} m/s, planet turned by {angle % 360:.0f} degrees: {pace(done):.0f} m/s for {pilot.name}, "
              f"{pace(seen):.0f} m/s for {watcher.name}, stands still in {still:.0f} % and jumps in {jumps:.0f} % of {len(seen)} frames", flush=True)
        if still > 5 or jumps > 5 or abs(pace(seen) / pace(done) - 1) > 0.1:
            faults.append(f"{what}: {still:.0f} % still, {jumps:.0f} % jumps, {pace(seen):.0f} m/s")
        if not 90 <= angle % 360 <= 270:
            faults.append(f"at {angle:.0f} degrees a mixture of the planet's directions and the world's does not show")
        for vessel in range(1, len(vessel_ids)):
            own = [(row[0], apart(row, vessel)) for row in done]  # the air moves them apart, so it matters when
            off = sorted(min(abs(apart(row, vessel) - far) for at, far in own if row[0] - 2 < at <= row[0]) for row in seen if row[0] > own[0][0] + 1)
            print(f"     they are {own[0][1]:.1f} to {own[-1][1]:.1f} m from each other, seen up to {off[len(off) * 95 // 100]:.1f} m off", flush=True)
            if off[len(off) * 95 // 100] > 1:
                faults.append(f"{what}: {off[len(off) * 95 // 100]:.1f} m off")

    try:
        measure("the rocket", 300, rocket)
        parts = see(pilot, rocket)["parts"]
        pilot.send("cruise", 20, rocket)  # a new vessel is loaded within 2 km only, so it must not get far
        fall_far_behind(watcher, pilot, 2)
        pilot.send("cruise", -300, rocket)
        time.sleep(1)
        dropped = time.time()
        booster = pilot.send("decouple", "solidBooster")
        watcher.send("track", booster)  # begins with the first frame that has it
        pilot.send("cruise", -300, rocket, booster)
        wait(f"{watcher.name} sees the booster leave", 15, lambda: see(watcher, rocket)["parts"] < parts and watcher.send("tracked"), watcher)
        late = watcher.send("tracked")[0][0] - dropped
        print(f"     {watcher.name} sees the booster leave after {late:.1f} s", flush=True)
        if late > 1.5:
            faults.append(f"the booster left {late:.1f} s late")
        measure("the rocket beside its booster", -300, rocket, booster)
        pilot.send("cruise", 20, rocket)
        time.sleep(3)
        kerbal = pilot.send("eva")
        wait("the kerbal holds on to the ladder", 15, lambda: "Ladder" in (see(pilot, kerbal)["eva"]["state"] or ""), pilot)
        wait(f"{watcher.name} sees the kerbal", 15, lambda: see(watcher, kerbal) and see(watcher, kerbal)["loaded"], watcher)
        measure("the rocket with a kerbal on the ladder", 100, rocket, kerbal)
    finally:
        pilot.send("cruise")
        watcher.send("behind", 0)
    if faults:
        raise AssertionError("; ".join(faults))


def same_plan(one, other):
    """KSP rounds the time of a maneuver when it saves it."""
    return one is not None and other is not None and len(one) == len(other) and all(
        abs(a - b) < 0.02 for x, y in zip(one, other) for a, b in zip(x, y))


def same_paths(one, other):
    return len(one) == len(other) and all(a["body"] == b["body"] and abs(a["inclination"] - b["inclination"]) < 0.1 and all(
        abs(a[height] - b[height]) < 1000 for height in ("periapsis", "apoapsis")) for a, b in zip(one, other))


def maneuvers(games):
    """A plans maneuvers. B sees them on the map in A's color, and aboard A's vessel as nodes of the vessel, also after taking the
    controls. The plan is still there when both have left."""
    pilot, other = games
    launch(other, "VAB/Jumping Flea.craft", "Runway")
    to_orbit(pilot, 300)
    ship = active(pilot)["id"]
    seen = {}

    def until(what, condition):
        def met():
            seen.update({game.name: {k: v for k, v in game.send("plans").items() if k != "saved"} | {"saved": plan_of(game)} for game in games})
            return condition(seen[pilot.name], seen[other.name])

        def plan_of(game):
            return game.send("plans")["saved"].get(ship)

        try:
            wait(what, 15, met)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {json.dumps(seen)}") from None
        print(f"     {what}: {[[round(v, 1) for v in node[1:]] for node in seen[other.name]['saved'] or []]}", flush=True)

    def on_map(mine, theirs):
        drawn = theirs["map"].get(ship)
        return (drawn and same_plan(mine["nodes"], theirs["saved"]) and same_paths(mine["paths"], drawn["paths"])
                and all(abs(a - b) < 0.01 for a, b in zip(mine["color"], drawn["color"])))

    def real_nodes(mine, theirs):
        return mine["nodes"] and same_plan(mine["nodes"], theirs["nodes"]) and same_paths(mine["paths"], theirs["paths"])

    wait(f"{other.name} knows the vessel", 30, lambda: ship in vessels(other), other)
    other.send("map", "true", 900)
    pilot.send("maneuver", "add", 600, 0, 0, 200)
    until("B sees the plan on the map", on_map)
    # KSP makes the icon of the node a few frames after the line.
    until("the node says what it is", lambda mine, theirs: any(
        caption.startswith(f"True <b>Player{pilot.name} plans a maneuver</b>\n200.0 m/s\n") for caption in theirs["map"][ship]["captions"]))
    print(f"     {seen[other.name]['map'][ship]}")
    pilot.send("maneuver", "add", 2400, 0, 30, 100)
    other.shot("maneuvers", whole_screen=True)
    pilot.send("maneuver", "drag", 5)
    time.sleep(6)
    until("B sees the end of dragging a node for 5 s", lambda mine, theirs: len(mine["nodes"]) == 2 and on_map(mine, theirs))
    counts = seen[pilot.name]["plansSent"], seen[pilot.name]["vesselsSent"]
    print(f"     messages during the 5 s: {counts[0]} plans, {counts[1]} whole vessels")
    if not 3 <= counts[0] <= 12 or counts[1]:
        raise AssertionError("too many or too few messages")

    to_space_center(other)  # with the open map
    time.sleep(3)
    fly(other, ship)
    other.until("aboard", 30, lambda s: s["spectating"])
    until("aboard, B has the nodes", real_nodes)
    if seen[other.name]["mayEdit"] or not seen[pilot.name]["mayEdit"]:
        raise AssertionError("only the pilot may change the nodes")
    pilot.send("maneuver", "change", 0, 321)
    until("B sees A change a node", lambda mine, theirs: real_nodes(mine, theirs) and mine["nodes"][0][3] == 321)
    pilot.send("control", "give", f"Player{other.name}")
    wait("B flies", 15, lambda: not other.send("status")["spectating"] and pilot.send("status")["spectating"])
    time.sleep(3)
    until("B still has the nodes", lambda mine, theirs: real_nodes(mine, theirs) and mine["nodes"][0][3] == 321)
    other.send("maneuver", "change", 1, -55)
    until("A sees B change a node", lambda mine, theirs: real_nodes(mine, theirs) and theirs["nodes"][1][3] == -55)
    plan = seen[other.name]["nodes"]

    to_space_center(other)
    pilot.until("flies again", 15, lambda s: not s["spectating"])
    until("A still has the nodes", lambda mine, theirs: same_plan(mine["nodes"], plan) and same_plan(theirs["saved"], plan))
    to_space_center(pilot)
    time.sleep(2)
    other.send("disconnect")
    join(other)
    fly(other, ship)
    until("B finds the plan after joining again", lambda mine, theirs: same_plan(theirs["nodes"], plan) and same_plan(mine["saved"], plan))
    other.send("maneuver", "clear")
    until("A sees that the plan is gone", lambda mine, theirs: mine["saved"] == [] == theirs["nodes"])

    # KSP removes a node of the past at once from a craft that stands on the ground on rails.
    launch(other, "VAB/Jumping Flea.craft", "Runway")
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    ship = active(pilot)["id"]
    pilot.send("maneuver", "add", -60, 0, 0, 100)
    until("B knows the old plan of a landed craft", lambda mine, theirs: mine["nodes"] and same_plan(mine["nodes"], theirs["saved"]))
    plan = seen[pilot.name]["nodes"]
    other.send("target", ship)
    time.sleep(3)
    target = other.send("plans")["target"]
    print(f"     B has it as a target: {target}")
    if target != "solver, IDLE":
        raise AssertionError("this is not the craft on rails that the test is about")
    other.send("target", "none")
    until("B still knows the plan afterwards", lambda mine, theirs: same_plan(theirs["saved"], plan))


def hidden_plan(games):
    """A rival's craft is hidden, and so is the maneuver that its pilot plans, until the agency shares its craft. Needs --preset rivals."""
    pilot, rival = games
    agency = rival.send("agency")["id"]
    if agency == pilot.send("agency")["id"]:
        raise AssertionError("the players are in the same agency")
    launch(rival, "VAB/Jumping Flea.craft", "Runway")
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    pilot.send("orbit", 300)
    wait("the craft is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
    ship = active(pilot)["id"]
    share_craft(pilot, agency, "false")
    rival.send("map", "true")
    rival.send("openwindow", "MissionControl.MissionControlWindow", "true")
    pilot.send("maneuver", "save", 600, 200)
    wait("the rival's game has the plan", 15, lambda: rival.send("plans")["saved"].get(ship), rival)

    def drawn():
        return list(rival.send("plans")["map"])

    for shared in (False, True, False):
        pilot.send("share", agency, str(shared).lower())
        wait(f"the rival {'sees' if shared else 'does not see'} the craft", 15, lambda: vessels(rival)[ship]["visible"] == shared, rival)
        time.sleep(2)
        followed = [flight for flight, _ in rival.send("flights")]
        print(f"     shared {shared}: the map shows the plans of {len(drawn())} craft, mission control lists {len(followed)} flights", flush=True)
        if drawn() != [ship] * shared or (ship in followed) != shared:
            raise AssertionError(f"the map of the rival shows the plans of {drawn()}, and mission control the flights {followed}")
    rival.send("openwindow", "MissionControl.MissionControlWindow", "false")


def markers(games):
    """Both players mark places on the ground, on the map and in space, change and remove them, and see the same. One is only for the own
    agency. All of them survive a restart of the server."""
    first, second = games
    for game, site in ((second, "Runway"), (first, "LaunchPad")):
        launch(game, "VAB/Jumping Flea.craft", site)
    away = meters(active(first), active(second))

    def book(game):
        return game.send("markers")

    def until(what, condition):
        seen = {}

        def met():
            seen.update({game.name: book(game) for game in games})
            return condition(seen[first.name], seen[second.name])
        try:
            wait(what, 15, met)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {json.dumps(seen)}") from None
        print(f"     {what}: {sorted(seen[first.name])} and {sorted(seen[second.name])}", flush=True)
        return seen

    first.send("marker", "own", "Launch pad", "false")
    first.send("marker", "own", "Secret", "true")
    seen = until("B sees the marker for all, and not that of A's agency", lambda a, b: set(a) == {"Launch pad", "Secret"} and set(b) == {"Launch pad"})
    pad = seen[second.name]["Launch pad"]
    print(f"     for B it is {pad['distance']:.0f} m away, the vessels are {away:.0f} m apart")
    if pad["player"] != f"Player{first.name}" or abs(pad["distance"] - away) > 20:
        raise AssertionError(f"the marker is not where A is: {pad}")
    second.send("marker", "look", "Launch pad")
    time.sleep(1)
    label = book(second)["Launch pad"]
    print(f"     in flight: {label['label']!r} at {label['labelAt']}")
    if not (label["label"] or "").startswith("Launch pad\n") or not all(0 < at < 1 for at in label["labelAt"]):
        raise AssertionError("the marker is not on the screen of B")
    second.send("marker", "navigate", "Launch pad")
    if not book(second)["Launch pad"]["navigating"]:
        raise AssertionError("the navball does not show the way")
    second.send("openwindow", "Markers.MarkersWindow", "true")
    second.shot("markers", whole_screen=True)

    second.send("marker", "change", "Launch pad", "Start here", "false")
    seen = until("A sees the new text", lambda a, b: "Start here" in a and "Start here" in b and "Launch pad" not in a)
    if (seen[first.name]["Start here"]["player"], seen[first.name]["Start here"]["changedBy"]) != (f"Player{first.name}", f"Player{second.name}") or not seen[second.name]["Start here"]["navigating"]:
        raise AssertionError(f"the change took the player or the navigation from the marker: {seen}")

    second.send("map", "true", 900)
    time.sleep(1)
    place = second.send("marker", "ground", "Land here", 10)
    seen = until("A sees where B clicked on the map", lambda a, b: "Land here" in a)
    found = seen[first.name]["Land here"]
    print(f"     clicked at {place}, marked at {[found['lat'], found['lon']]}, {found['alt']:.0f} m high")
    if abs(found["lat"] - place[0]) > 0.5 or abs(found["lon"] - place[1]) > 0.5 or found["inSpace"]:
        raise AssertionError("not the place of the click")
    time.sleep(1)
    on_map = book(second)
    print(f"     on the map: {on_map['Land here']['caption']!r}, waypoints {[round(m['waypointOffBy']) for m in on_map.values()]} m from their places")
    if not all(part in on_map["Land here"]["caption"] for part in ("Land here", f"set by Player{second.name}", " away")):
        raise AssertionError("the map does not say what the marker is")
    if max(m["waypointOffBy"] for m in on_map.values()) > 100:  # the map is drawn with single precision
        raise AssertionError("a waypoint is not where the marker is")

    second.send("orbit", 400)
    wait("B is in orbit", 30, lambda: active(second)["situation"] == "ORBITING", second)
    time.sleep(3)
    altitude = second.send("marker", "orbit", "Meet here", 700)
    seen = until("A sees the marker on B's orbit", lambda a, b: "Meet here" in a)
    before = seen[second.name]["Meet here"]
    second.shot("markermap", whole_screen=True)
    time.sleep(20)
    after = book(second)["Meet here"]
    print(f"     {before['alt']:.0f} m high, {before['orbitOffBy']:.0f} m from the orbit, {after['orbitOffBy']:.0f} m after 20 s, "
          f"{after['lon'] - before['lon']:.2f} degrees over the ground")
    if not before["inSpace"] or abs(before["alt"] - altitude) > 5000 or before["orbitOffBy"] > 30000 or abs(after["orbitOffBy"] - before["orbitOffBy"]) > 500:
        raise AssertionError(f"the marker does not stay on the orbit: {before}, {after}")

    first.send("marker", "remove", "Land here")
    until("the removed marker is gone for both", lambda a, b: "Land here" not in a and "Land here" not in b)
    second.send("openwindow", "Markers.MarkersWindow", "false")
    restart_server(games)
    first.send("scene", "TRACKSTATION")
    first.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    until("both have them after a restart", lambda a, b: set(a) == {"Start here", "Secret", "Meet here"} and set(b) == {"Start here", "Meet here"})
    # KSP fades a waypoint in, and an invisible one has no caption.
    until("they are on the map of the tracking station", lambda a, b: a["Meet here"]["caption"])
    for text in ("Start here", "Secret", "Meet here"):
        first.send("marker", "remove", text)
    until("all markers are gone", lambda a, b: not a and not b)


def pad_is_free_again(games):
    """B's craft goes away from the launch pad while A is in the overview. Then A opens a bought design there and launches it. The craft that
    is gone must not come back with the editor: KSP would recover it for A and launch only after somebody has closed the report."""
    builder, other = games
    flea = "VAB/Jumping Flea.craft"
    launch(other, flea, "LaunchPad")
    old = active(other)["id"]
    builder.send("scene", "TRACKSTATION")
    builder.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION" and s["sceneAge"] > 2)
    wait(f"{builder.name} knows the craft", 30, lambda: old in vessels(builder), builder)
    to_space_center(builder)
    other.send("scene", "TRACKSTATION")
    other.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION" and s["sceneAge"] > 2)
    other.send("terminate", old)
    time.sleep(3)  # the news reaches A in the overview, after the last save
    builder.send("craftload", flea)
    builder.until("the editor", 60, lambda s: s["scene"] == "EDITOR" and s["sceneAge"] > 3)
    wait("the craft is in the editor", 30, lambda: builder.send("craft")["parts"], builder)
    builder.send("craftlaunch")
    builder.until("flight", 60, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    if old in vessels(builder):
        raise AssertionError(f"{builder.name} has a craft that is gone")


def mission_control(games):
    """B stays on the ground and follows A's flight, first from the space center, then from the tracking station: the numbers in B's window are
    those of A's own vessel, which is not loaded in B's game."""
    pilot, ground = games
    ground.send("openwindow", "MissionControl.MissionControlWindow", "true")
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(pilot)["id"]
    wait("the rocket is in the list", 30, lambda: ground.send("flights") == [[rocket, f"Player{pilot.name}"]], ground)
    on_pad = ground.send("flight_report", rocket)["report"]
    pilot.send("ignite")
    path = []
    for _ in range(12):
        time.sleep(1)
        report = ground.send("flight_report", rocket)["report"]
        path.append((round(report["Altitude"]), round(report["Speed"]), report["Throttle"], report["Situation"]))
        if len(path) == 5:
            ground.shot("missionlaunch", whole_screen=True)
    print(f"     {on_pad['Situation']}, then {path}")
    if max(p[0] for p in path) < on_pad["Altitude"] + 300 or max(p[1] for p in path) < 50 or path[2][2] != 1:
        raise AssertionError("mission control does not see the launch")

    to_orbit(pilot, 300)
    ship = active(pilot)["id"]
    wait("the station is in the list", 30, lambda: ground.send("flights") == [[ship, f"Player{pilot.name}"]], ground)
    pilot.send("maneuver", "add", 900, 0, 0, 200)
    pilot.send("throttle", 0.5)
    pilot.send("drain", "MonoPropellant", 0.25)
    exact = ("Name", "Pilot", "Situation", "Stage", "Crew", "Throttle")
    close = {"Altitude": 200, "Speed": 1, "Apoapsis": 500, "Periapsis": 500, "MissionTime": 3}

    def same():
        seen.update({game.name: game.send("flight_report", ship) for game in games})
        mine, theirs = (seen[game.name]["report"] for game in games)
        differ = [name for name in exact if mine[name] != theirs[name]]
        differ += [name for name, limit in close.items() if None in (mine[name], theirs[name]) or abs(mine[name] - theirs[name]) > limit]
        nodes = [report["NextManeuver"] or {} for report in (mine, theirs)]
        if not nodes[0] or any(abs(nodes[0][part] - nodes[1].get(part, 0)) > 0.02 for part in ("Time", "Prograde")):
            differ.append("NextManeuver")
        amounts = [{r["Name"]: (r["Amount"], r["Capacity"]) for r in report["Resources"]} for report in (mine, theirs)]
        if set(amounts[0]) != set(amounts[1]) or any(abs(amounts[0][n][i] - amounts[1][n][i]) > 0.02 * amounts[0][n][1] for n in amounts[0] for i in (0, 1)):
            differ.append("Resources")
        seen["differ"] = differ
        return not differ

    for scene in ("SPACECENTER", "TRACKSTATION"):
        seen = {}
        if scene == "TRACKSTATION":
            pilot.send("throttle", 0.25)
            pilot.send("maneuver", "change", 0, 250)
            ground.send("scene", scene)
            ground.until("tracking station", 60, lambda s: s["scene"] == scene)
        try:
            wait(f"both see the same numbers, {scene}", 20, same)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {json.dumps(seen)}") from None
        there = seen[ground.name]
        report = there["report"]
        print(f"     {there['scene']}, loaded {there['loaded']}: { {k: v for k, v in report.items() if k != 'Resources'} }, "
              f"{[(r['Name'], round(r['Amount']), round(r['Capacity'])) for r in report['Resources']]}")
        if there["loaded"] or there["scene"] != scene or not report["Resources"] or not report["Crew"]:
            raise AssertionError("this proves nothing")
        ground.shot(f"mission{scene.lower()}", whole_screen=True)

    to_space_center(pilot)
    wait("nobody flies, so the list is empty", 20, lambda: ground.send("flights") == [], ground)
    ground.send("openwindow", "MissionControl.MissionControlWindow", "false")


def in_the_vab(game):
    to_space_center(game)
    game.send("editor")
    game.until("editor", 90, lambda s: s["scene"] == "EDITOR")
    wait("the editor is ready", 30, lambda: game.send("craft")["state"] == "st_podSelect", game)
    time.sleep(2)


def same_craft(games, what, expected=None, timeout=20):
    """Waits until all have the same craft, with the expected number of parts, and nobody has a change that the others do not know."""
    seen = []

    def differences():
        seen[:] = [game.send("craft") for game in games]
        first, *others = seen
        yield from (f"{len(first['parts'])} parts" for _ in range(1) if expected not in (None, len(first["parts"])))
        for other in others:
            yield from (f"{key}: {first[key]} / {other[key]}" for key in ("number", "name", "root") if first[key] != other[key])
            yield from (f"only one has {part}" for part in first["parts"].keys() ^ other["parts"].keys())
            for part in first["parts"].keys() & other["parts"].keys():
                one, two = first["parts"][part], other["parts"][part]
                yield from (f"{part} {key}: {one[key]} / {two[key]}" for key in ("parent", "nodes", "strut", "stage", "fuel") if one[key] != two[key])
                if max(abs(a - b) for a, b in zip(one["position"], two["position"])) > 0.01:
                    yield f"{part} is at {one['position']} / {two['position']}"

    started = time.time()
    try:
        wait(what, timeout, lambda: not list(differences()))
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {list(differences())[:8]}") from None
    print(f"     {what}: {len(seen[0]['parts'])} parts, number {seen[0]['number']}, after {time.time() - started:.1f} s")
    return seen[0]


def click(game, button, verb, *args):
    """Clicks on a button in the status window of LMP with the mouse. A game without graphics has no window and uses the verb."""
    game.send("window", True)
    game.send("click", button)
    states = []

    def clicked():
        states.append(game.send("clicked"))
        return any(end in states[-1] for end in ("clicked at", "not drawn", "no window"))
    wait(f"{game.name} clicks on {button}", 180, clicked, game)
    print(f"     {game.name} clicks on {button}: {states[-1]}")
    if states[-1] == "no window":
        game.send(verb, *args)
    elif "clicked at" not in states[-1]:
        raise AssertionError(f"{game.name} cannot click on {button}")


def research_for(player, others, *parts):
    """The player researches what the parts need, in the window of the overview. The others of the agency can use the parts, too."""
    if "<GameMode>Sandbox<" in server.config()["GeneralSettings.xml"].decode(errors="replace"):
        return
    player.send("openresearch")
    buildings_until(player, "R&D opens", 15, lambda s: s["here"] == "Research" and s["screens"])
    time.sleep(1)
    done = player.send("studyfor", *parts)
    player.send("leavebuilding")
    buildings_until(player, "R&D is closed", 15, lambda s: s["here"] == "None" and not s["screens"])
    for game in (player, *others):
        wait(f"{game.name} can use the parts", 20, lambda: not game.send("partslocked", *parts), game)
    print(f"     {player.name} researched {done}, and all can use {', '.join(parts)}", flush=True)


def build_together(games):
    """A and B build one craft in the VAB. Each sees the parts of the other, also when both place one at the same moment. Parts in the hand
    of a player who goes come back, undo takes back own changes only, and the craft that B had before is still there. When A adds a part
    that B's game does not have, B keeps the craft without it. In a career B first researches the parts, while A is in the VAB. A can take
    and launch them. Agencies of their own do not build together, so a career needs one agency, as with --preset sharedbase."""
    first, second = games
    names = [f"Player{game.name}" for game in games]
    in_the_vab(first)
    research_for(second, [first], "mk1pod.v2", "fuelTankSmall", "liquidEngine2.v2", "basicFin", "batteryPack", "fuelTankSmallFlat")
    in_the_vab(second)

    pod = first.send("partnew", "mk1pod.v2")
    first.send("craftname", "Common")
    tank = first.send("partnew", "fuelTankSmall")
    first.send("partput", pod, "bottom", "top")
    without_crew = second.send("partnew", "fuelTankSmall")
    second.send("partnew", "liquidEngine2.v2")
    second.send("partput", without_crew, "bottom", "top")
    own = f"Own {time.time():.0f}"
    second.send("craftname", own)
    time.sleep(1)
    click(first, "Build together", "shareopen")
    wait("B hears of it", 10, lambda: [c["players"] for c in second.send("craft")["shared"]] == [[names[0]]], second)
    second.send("window", True)
    second.shot("a craft to join", whole_screen=True)

    blocked = second.install / "saves/LunaMultiplayer/Ships/VAB" / f"{own} (own).craft"
    blocked.mkdir(parents=True)
    click(second, "Join", "sharejoin", names[0])
    wait("B stays out, because the own craft cannot be saved", 10, lambda: not second.send("craft")["building"], second)
    kept = second.send("craft")
    if len(kept["parts"]) != 2 or kept["name"] != own:
        raise AssertionError(f"B lost the own craft: {kept}")
    blocked.rmdir()
    click(second, "Join", "sharejoin", names[0])
    same_craft(games, "B has joined", 2)
    joined = second.send("craft")
    print(f"     B: crew {joined['crew']}, files {joined['files']}")
    if not joined["crew"] or f"{own} (own)" not in joined["files"]:
        raise AssertionError("the pod has no crew, or the craft that B had before is lost")

    engine = second.send("partnew", "liquidEngine2.v2")
    second.send("partput", tank, "bottom", "top")
    same_craft(games, "B added an engine", 3)
    first.send("partnew", "basicFin")
    first.send("partput", tank, 0, 0)
    before = same_craft(games, "A added a fin", 4)
    time.sleep(12)
    if same_craft(games, "nothing happens", 4)["number"] != before["number"]:
        raise AssertionError("the games send each other changes that nobody made")

    for game, angle in zip(games, (90, 180)):
        game.send("partnew", "batteryPack")
        game.send("partput", tank, angle, 0.2)
    same_craft(games, "both added a battery at the same moment", 6)

    for game in games:
        game.send("partnew", "fuelTankSmallFlat")
        game.send("partput", engine, "bottom", "top")
    same_craft(games, "both put a tank on the same node", 7)
    hands = [game.send("craft")["hand"] for game in games]
    print(f"     in the hand: {hands}")
    if sum(hand is not None for hand in hands) != 1:
        raise AssertionError("the slower player has not got the part back")
    slower, faster = sorted(games, key=lambda game: game.send("craft")["hand"] is None)
    slower.send("partdelete")
    time.sleep(2)

    first.send("partmove", tank, 0, -0.5, 0)
    second.send("partstrut", engine)
    second.send("partfuel", tank, 0.25)
    moved = same_craft(games, "A moved the tank while B changed two parts", 7)
    if moved["parts"][engine]["strut"] == "Off" or moved["parts"][tank]["fuel"][0] > 90:
        raise AssertionError("a setting of a part got lost")

    slower.send("craftundo")
    time.sleep(1)
    same_craft(games, "one player took back the last own change")
    print(f"     {slower.name} took it back, {faster.name} has the state "
          f"{[(p, v['strut'], v['fuel'], v['position']) for p, v in faster.send('craft')['parts'].items() if p in (tank, engine)]}")

    whole = same_craft(games, "before B picks up the engine", 7)
    second.send("partpick", engine)
    same_craft(games, "B has the engine in the hand", 5)
    held = first.send("craft")["shared"][0]
    print(f"     A reads: {held}")
    if held["held"][held["players"].index(names[1])] != 2:
        raise AssertionError("A does not know that B holds two parts")
    second.send("disconnect")
    wait("the parts of B are back", 15, lambda: first.send("craft")["parts"].keys() == whole["parts"].keys(), first)
    main_menu(second)
    join(second)
    in_the_vab(second)
    second.send("sharejoin", names[0])
    back = same_craft(games, "B is there again", 7)
    if back["parts"][engine]["position"] != whole["parts"][engine]["position"]:
        raise AssertionError("the engine came back at another place")

    second.send("partpick", engine)
    same_craft(games, "B took the engine off", 5)
    second.send("partput", tank, "bottom", "top")
    same_craft(games, "B put the engine back", 7)

    first.send("partroot", tank)
    if same_craft(games, "A chose the tank as the root", 7)["root"] != tank:
        raise AssertionError("the root is still the pod")
    second.send("partroot", pod)
    same_craft(games, "B chose the pod again", 7)

    second.send("craftfails")
    fin = first.send("partnew", "basicFin")
    first.send("partput", tank, 300, 0)
    wait("B does not take part any longer", 10, lambda: not second.send("craft")["building"], second)
    alone = second.send("craft")
    print(f"     B could not load the craft and has {len(alone['parts'])} parts, {alone['beside']} beside it")
    if len(alone["parts"]) != 7 or alone["beside"] or alone["root"] != pod:
        raise AssertionError("B has not got the own craft back")
    second.send("sharejoin", names[0])
    same_craft(games, "B is there again, after the failed load", 8)
    first.send("partpick", fin)
    first.send("partdelete")
    same_craft(games, "A took the fin away", 7)

    foreign = first.send("partnew", DLC_PART)
    first.send("partput", tank, 45, 0)
    wait("B does not take part any longer", 10, lambda: not second.send("craft")["building"], second)
    alone = second.send("craft")
    print(f"     a part that B does not have: B builds alone with {len(alone['parts'])} parts, together are {alone['shared'][0]['players']}")
    if len(alone["parts"]) != 7:
        raise AssertionError("B lost the craft")
    first.send("partpick", foreign)
    first.send("partdelete")
    time.sleep(2)
    second.send("sharejoin", names[0])
    same_craft(games, "B is there again, after A took that part away", 7)
    second.shot("same craft", whole_screen=True)

    first.send("craftlaunch")
    first.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    crew = {k for v in first.send("dump")["vessels"] for k in v["crew"]}
    alone = second.send("craft")
    print(f"     A flies with {crew}; B has {len(alone['parts'])} parts and {alone['crew']}")
    if len(alone["parts"]) != 7 or not alone["building"] or crew & set(alone["crew"]):
        raise AssertionError("B lost the craft, or would launch the same kerbal")
    second.send("craftnew")
    wait("nobody builds together any longer", 10, lambda: not second.send("craft")["building"] and not second.send("craft")["shared"], second)


def build_large(games):
    """How long it takes until a change of a craft with 126 parts is there."""
    first, second = games
    in_the_vab(second)
    to_space_center(first)
    first.send("craftload", "VAB/Dynawing.craft")
    first.until("editor", 90, lambda s: s["scene"] == "EDITOR")
    wait("the craft is there", 60, lambda: len(first.send("craft")["parts"] or ()) == 126, first)
    time.sleep(3)
    first.send("shareopen")
    wait("B hears of it", 20, lambda: second.send("craft")["shared"], second)
    second.send("sharejoin", f"Player{first.name}")
    large = same_craft(games, "B has joined", 126, 60)
    for round in range(5):
        for number, game in enumerate(games):
            game.send("partnew", "batteryPack")
            game.send("partput", large["root"], 40 * round + 20 * number, 0.1 * round)
            same_craft(games, f"{game.name} added a part", 127 + 2 * round + number, 60)
            print(f"     {game.name} looked for changes in {game.send('craft')['look']} ms")
    number = first.send("craft")["number"]
    time.sleep(15)
    if same_craft(games, "nothing happens")["number"] != number:
        raise AssertionError("the games send each other changes that nobody made")
    for game in games:
        print(f"     {game.name}: " + ", ".join(re.findall(r"common craft in (\d+ ms)", (game.log).read_text(errors="replace"))))


STEAM_ID = {"A": 76561198000000001, "B": 76561198000000002}


def fake_steam(game, other):
    ports = {"A": PORT + 2, "B": PORT + 3}
    return STEAM_ID[game.name], ports[game.name], STEAM_ID[other.name], f"Player{other.name}", ports[other.name], 40


def steam_friends(games):
    """Both games get a Steam that is not the real one. Each is the other's friend, and packets need 40 ms."""
    for game, other in (games, games[::-1]):
        calls = game.send("steam", "state")["steamCalls"]
        if calls:
            raise AssertionError(f"{game.name} called the real Steam {calls} times, which is not there")
        game.send("steam", "start", *fake_steam(game, other))


def steam_state(game, what, timeout, condition):
    wait(f"{game.name}: {what}", timeout, lambda: condition(game.send("steam", "state")), game)
    return game.send("steam", "state")


def arrives(game, timeout=120):
    """The game may be on another server or in the main menu before."""
    game.until("space center through Steam", timeout, lambda s: s["scene"] == "SPACECENTER" and s["lmp"] == "Running" and s["sceneAge"] > 1)


def steam(games):
    """B is invited and joins through A's game, where nobody answers directly. B stays when A's game freezes, and hears it when A leaves.
    Then B joins from the list of friends, directly, and stays when A leaves."""
    friend, guest = games
    steam_friends(games)
    friend.send("steam", "setting", "Invited")
    steam_state(friend, "shows no Join game when only invited friends may", 10, lambda s: s["presence"] is None and s["friends"])
    guest.send("steam", "public", 9)  # a port where nobody answers
    friend.send("steam", "invite")
    question = steam_state(guest, "is asked", 10, lambda s: s["question"])["question"]
    guest.send("steam", "windows")
    time.sleep(1)
    guest.shot("question", whole_screen=True)
    guest.send("steam", "answer", "Join")
    arrives(guest)
    state = steam_state(guest, "is connected through the friend", 5, lambda s: s["through"] == f"Player{friend.name}")
    print(f"     asked: {question} Then connected to {state['server']}, Join game: {state['presence']}")
    if state["server"].endswith(f":{PORT}") or state["presence"] or friend.send("steam", "state")["guests"] != 1:
        raise AssertionError(f"B is not a guest of A: {state}, {friend.send('steam', 'state')}")

    launch(guest, "VAB/Jumping Flea.craft", "Runway")
    launch(friend, "VAB/Jumping Flea.craft", "LaunchPad")
    seen = agree(games, "both see both vessels", 40, two_vessels)
    carried = friend.send("steam", "freeze", 20, timeout=90)
    to_space_center(friend)
    status = guest.send("status")
    print(f"     {carried} packets went through A's game while it was frozen for 20 s, then {guest.name} was {status['lmp']} with {status['players']}")
    if carried < 100 or status["lmp"] != "Running":
        raise AssertionError(f"B did not stay: {status}, {seen}")

    friend.send("disconnect")
    guest.until("hears that the friend left", 10, lambda s: s["lmp"] == "Disconnected" and f"Player{friend.name} left the server" in s["lmpStatus"])
    for game in games:
        main_menu(game)
    friend.send("steam", "setting", "Friends")
    join(friend)
    guest.send("steam", "public", PORT)
    steam_state(guest, "sees that the friend can be joined", 15, lambda s: s["friends"][f"Player{friend.name}"])
    guest.shot("friends", whole_screen=True)
    guest.send("steam", "join")
    arrives(guest)
    state = steam_state(guest, "is connected directly", 5, lambda s: not s["joining"])
    friend.send("disconnect")
    main_menu(friend)
    status = guest.send("status")
    print(f"     connected to {state['server']}, and {status['lmp']} after {friend.name} left")
    if state["through"] or status["lmp"] != "Running":
        raise AssertionError(f"B did not stay on the server: {state}, {status}")
    join(friend)


def steam_password(games):
    """The server wants a password. The friend's game does not pass it on, so the guest is asked for it, and only once. Then the guest
    plays alone and joins in flight. That game is saved before."""
    friend, guest = games
    steam_friends(games)
    guest.send("steam", "public", 0)
    server.restart(Password="secret")
    for game in games:
        main_menu(game)
    friend.send("connect", "127.0.0.1", PORT, "secret")
    arrives(friend)
    for password in (None, "wrong", "secret"):
        if password is None:
            steam_state(guest, "sees that the friend can be joined", 15, lambda s: s["friends"][f"Player{friend.name}"])
            guest.send("steam", "join")
        else:
            guest.send("steam", "password", password)
        if password != "secret":
            steam_state(guest, f"is asked for the password after {password}", 60, lambda s: s["needsPassword"] and not s["joining"])
    arrives(guest)
    guest.send("disconnect")
    main_menu(guest)
    guest.send("steam", "owngame", "gametest-alone")
    guest.until("space center of its own game", 60, lambda s: s["scene"] == "SPACECENTER" and s["sceneAge"] > 1)
    launch(guest, "VAB/Jumping Flea.craft", "LaunchPad")
    steam_state(guest, "sees that the friend can be joined", 15, lambda s: s["friends"][f"Player{friend.name}"])
    guest.send("steam", "join")
    steam_state(guest, "is asked", 10, lambda s: s["question"])
    guest.send("steam", "answer", "Join")
    arrives(guest)
    saved = (guest.install / "saves/gametest-alone/persistent.sfs").read_text(errors="replace").count("sit = PRELAUNCH")
    print(f"     vessels in the game that {guest.name} left: {saved}")
    if saved != 1:
        raise AssertionError("the flight of the guest's own game was not saved")


def steam_cold(games):
    """Steam starts B's game because the player clicked Join game while it was closed. Then the same with an invitation that comes while the
    game loads. B joins as soon as it can."""
    friend, guest = games
    steam_friends(games)
    command, guest.environment["HARNESS_STEAM"] = guest.command, " ".join(map(str, fake_steam(guest, friend)))
    try:
        for joined_by in ("the command line", "an invitation"):
            guest.stop()
            guest.command = [*command, "+connect", f"LmpAgencies:steam:{STEAM_ID[friend.name]}"] if joined_by == "the command line" else command
            guest.start()
            guest.start_again_if_stuck()
            if joined_by == "an invitation":
                steam_state(guest, "has its Steam while it loads", 60, lambda s: s["friends"])
                scene = guest.send("status")["scene"]
                friend.send("steam", "invite")
                steam_state(guest, "heard the invitation", 10, lambda s: s["joining"])
                print(f"     invited in the scene {scene}")
                if scene != "LOADING":
                    raise AssertionError(f"too late to test it: {scene}")
            arrives(guest, 300)
            steam_state(guest, "is connected through the friend", 5, lambda s: s["through"] == f"Player{friend.name}")
    finally:
        guest.command = command
        del guest.environment["HARNESS_STEAM"]
    guest.send("disconnect")
    main_menu(guest)
    join(guest)


def host_state(game, what, timeout, condition):
    wait(f"{game.name}: {what}", timeout, lambda: condition(game.send("host", "state")), game)
    return game.send("host", "state")


def hosted_servers():
    """The numbers of the processes of the server that a game started."""
    if WINDOWS:
        listed = subprocess.run(["tasklist", "/FI", "IMAGENAME eq Server.exe", "/NH", "/FO", "CSV"], capture_output=True, text=True).stdout
        return [int(line.split('","')[1]) for line in listed.splitlines() if line.startswith('"Server.exe"')]
    return processes(rb"[\\/]Server\.exe")


def processes(program):
    """Those in Wine that nobody told us about."""
    found = []
    for path in Path("/proc").glob("[0-9]*"):
        try:
            if re.search(program, (path / "cmdline").read_bytes().split(b"\0")[0]):
                found.append(int(path.name))
        except OSError:
            pass  # ended meanwhile
    return found


def without_universe(owner):
    """A server's folder as from the zip."""
    folder = owner.install / HOST_FOLDER
    for old in ("Universe", "Config", "RestorePoints", "logs"):
        shutil.rmtree(folder / old, ignore_errors=True)
    host_state(owner, "finds a new server", 10, lambda s: s["hasProgram"] and s["isNew"] and s["state"] == "NoServer")
    return folder


class HostedServer:
    """The server that a game started, for what else works with the one of the test."""
    def __init__(self, folder):
        self.data = folder

    @property
    def log(self):
        return max((self.data / "logs").glob("lmpserver_*.log"), key=lambda log: log.stat().st_mtime)


def host_goes_back(games):
    """A hosts and B comes in through A's game over Steam. They save together, A crashes, and they go back. The server starts again for that.
    A's window shows it as starting, not as a failure, both come back by themselves, B through A's game again, and A can still stop it."""
    global server
    owner, friend = games
    steam_friends(games)
    friend.send("steam", "public", 0)
    for game in games:
        game.send("disconnect")
        main_menu(game)
    folder = without_universe(owner)
    owner.send("host", "start", "sharedbase")
    arrives(owner)
    steam_state(friend, "sees that the friend can be joined", 15, lambda s: s["friends"][f"Player{owner.name}"])
    friend.send("steam", "join")
    arrives(friend)

    launch(friend, "VAB/Jumping Flea.craft", "Runway")
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    before = agree(games, "both see both vessels", 30, two_vessels)
    own = [active(game)["id"] for game in games]
    test_server, server = server, HostedServer(folder)
    try:
        saved, places = save_together(owner, games)
        print(f"     saved: {places}")
        owner.send("crash")
        wait(f"{friend.name} sees that the rocket is gone", 30, lambda: own[0] not in vessels(friend), friend)
        go_back(owner, games, "Accept")
    finally:
        server = test_server
    after = agree(games, "both see both vessels again", 30, two_vessels)
    shown = host_state(owner, "runs the server again", 10, lambda s: s["state"] == "Running" and s["canStop"])["shown"]
    through = steam_state(friend, "is connected", 5, lambda s: not s["joining"])["through"]
    print(f"     the host's window: {shown}, {friend.name} came back through {through}, {len(hosted_servers())} processes")
    if after != before or through != f"Player{owner.name}":
        raise AssertionError(f"{before} became {after}, through {through}")
    if shown[-3:] != ["Running", "Starting", "Running"]:
        raise AssertionError("the window does not show that the server starts again")
    if [active(game)["id"] for game in games] != own:
        raise AssertionError("not in the vessels of the save")

    owner.send("host", "stop")
    friend.until("hears that the server ends", 20, lambda s: s["lmp"] == "Disconnected")
    print(f"     {friend.name} reads: {friend.send('status')['lmpStatus']}")
    host_state(owner, "sees the server end", 30, lambda s: s["state"] == "NoServer" and not s["failure"])
    if hosted_servers():
        raise AssertionError(f"processes are left: {hosted_servers()}")
    for game in games:
        main_menu(game)
        join(game)


def host_without_lock(games):
    """A server that cannot write into its folder, or one from before it had a lock, says nothing. The game stops waiting and leaves it alone."""
    owner = games[0]
    owner.send("disconnect")
    main_menu(owner)
    folder = without_universe(owner)
    (folder / "Running").write_text("a file in place of the folder")
    owner.send("host", "start", "bases")
    failure = host_state(owner, "stops waiting", 90, lambda s: s["state"] == "NoServer")["failure"]
    servers = hosted_servers()
    print(f"     {len(servers)} processes, the game says: {failure}")
    for server_process in servers:
        os.kill(server_process, signal.SIGTERM if WINDOWS else signal.SIGKILL)
    (folder / "Running").unlink()
    join(owner)
    if not servers or "does not say" not in failure[0]:
        raise AssertionError("the game did not leave the server alone")


def start_again(game):
    """After the game ended, by itself or not."""
    game.stop()
    game.start()
    game.start_again_if_stuck()
    game.until("main menu", 300, lambda s: s["scene"] == "MAINMENU")


def host(games):
    """A starts a server from the game, at first in vain, and joins it by itself. B joins too and stays when A goes to the main menu. A stops it, everything is
    saved, and it goes on later. It outlives a crash of A's game, which then finds it, and it ends with the game when A quits."""
    owner, friend = games
    for game in games:
        game.send("disconnect")
        main_menu(game)
    folder = without_universe(owner)
    owner.send("host", "window")
    time.sleep(1)
    owner.shot("host", whole_screen=True)
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as other_program:
        other_program.bind(("0.0.0.0", 8800))
        owner.send("host", "start", "sharedbase", "secret")
        failure = host_state(owner, "says why the server does not start", 60, lambda s: s["state"] == "NoServer" and s["failure"])["failure"]
        owner.shot("failure", whole_screen=True)
    print(f"     when the port is taken: {next((line for line in failure if 'Fatal' in line), failure)[:150]}")
    owner.send("host", "start", "bases")
    arrives(owner)
    port = host_state(owner, "runs the server", 5, lambda s: s["state"] == "Running" and s["canStop"])["port"]
    settings = (folder / "Config/GeneralSettings.xml").read_text()
    print(f"     {len(hosted_servers())} processes, port {port}, {re.findall('<(?:ServerName|Password|AgencyForNewPlayers|GameMode)>.*?<', settings)}")
    if "<Password>secret<" not in settings or "<AgencyForNewPlayers>Shared Base<" not in settings \
            or "<RegisterWithMasterServer>false<" not in (folder / "Config/MasterServerSettings.xml").read_text():
        raise AssertionError("the new server does not have the settings that the host chose")

    friend.send("connect", "127.0.0.1", port, "secret")
    arrives(friend)
    crew = launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(owner)["id"]
    owner.send("disconnect")
    main_menu(owner)
    time.sleep(5)
    if friend.send("status")["lmp"] != "Running":
        raise AssertionError("B did not stay when A went to the main menu")
    owner.send("host", "join")
    arrives(owner)
    owner.send("disconnect")
    main_menu(owner)
    owner.send("host", "stop")
    friend.until("hears that the server ends", 20, lambda s: s["lmp"] == "Disconnected")
    print(f"     {friend.name} reads: {friend.send('status')['lmpStatus']}")
    host_state(owner, "sees the server end", 30, lambda s: s["state"] == "NoServer")
    main_menu(friend)
    if hosted_servers() or not (folder / f"Universe/Vessels/{rocket}.txt").exists():
        raise AssertionError(f"the server did not save and end: {hosted_servers()}, {list((folder / 'Universe/Vessels').glob('*'))}")

    if host_state(owner, "knows the server's folder", 5, lambda s: s["hasProgram"])["isNew"]:
        raise AssertionError("the game would begin a new universe")
    owner.send("host", "start", "rivals", "another")
    arrives(owner)
    if (folder / "Config/GeneralSettings.xml").read_text() != settings:
        raise AssertionError("the game wrote over the settings")
    fly(owner, rocket)
    print(f"     goes on with the crew {active(owner)['crew']}")
    if active(owner)["crew"] != crew:
        raise AssertionError(f"the rocket lost its crew {crew}: {active(owner)}")

    owner.process.kill()
    owner.process.wait()
    start_again(owner)
    host_state(owner, "finds the server that it started before", 15, lambda s: s["state"] == "Running" and s["canStop"])
    owner.send("host", "join")
    arrives(owner)
    owner.send("quit")
    wait("the game ends", 60, lambda: owner.process.poll() is not None)
    wait("the server ends with the game", 30, lambda: not hosted_servers())
    start_again(owner)
    if owner.send("host", "state")["state"] != "NoServer":
        raise AssertionError(f"a server still runs: {owner.send('host', 'state')}")
    for game in games:
        join(game)


def hear(speaker, listener, seconds=3):
    """The speaker holds the key to talk. Returns how loud that was for the listener, 1 is as loud as it was said."""
    listener.send("voice", "listen")
    speaker.send("voice", "talk", True)
    time.sleep(seconds)
    began = speaker.send("voice", "state")["began"]
    speakers = listener.send("voice", "state")["speakers"]
    speaker.send("voice", "talk", False)
    time.sleep(1)
    heard = listener.send("voice", "heard")
    heard["loud"] = math.hypot(heard["left"], heard["right"]) / math.sqrt(2)
    heard["thin"] = heard["low"] < 0.4 * heard["left"]
    heard["delay"] = heard["first"] and heard["first"] - began
    heard["speakers"] = speakers
    return heard


def expect_voice(what, heard, speaker, loud, thin, tolerance=0.05):
    """Compares with the rules in docs/design/voice.md, and that nearly all of it arrives. The codec makes the tone 9 to 20 % louder,
    depending on what it heard before."""
    lost = heard["gaps"] / max(1, heard["gaps"] + heard["sound"])
    print(f"     {what}: loudness {heard['loud']:.2f} (left {heard['left']:.2f}, right {heard['right']:.2f}), {'radio' if heard['thin'] else 'natural'}, "
          f"{heard['sound'] / 50:.1f} s, {lost:.0%} gaps, first sound after {heard['delay']} ms", flush=True)
    if not loud - tolerance < heard["loud"] < loud * 1.2 + tolerance or heard["thin"] != thin:
        raise AssertionError(f"{what}: expected loudness {loud:.2f}, {'radio' if thin else 'natural'}: {heard}")
    if heard["sound"] < 2.5 * 50 or lost > 0.15:
        raise AssertionError(f"{what}: much is missing: {heard}")
    if heard["secret"]:
        raise AssertionError(f"{what}: {heard['secret'] / 50:.1f} s of what nobody may hear: {heard}")
    if heard["speakers"] != [f"Player{speaker.name}"]:
        raise AssertionError(f"{what}: the game says that {heard['speakers']} speak")


def expect_side(what, heard, place, tolerance=1.15):
    """The voice comes from where the other kerbal is on the screen. Returns the side when it is clearly at one."""
    pan = 0.8 * place["right"] / max(place["distance"], 1)
    expected = math.sqrt((1 - pan) / (1 + pan))
    if not expected / tolerance < heard["left"] / heard["right"] < expected * tolerance:
        raise AssertionError(f"{what}: from the wrong side, left must be {expected:.2f} of right: {heard}")
    return "right" if pan > 0.4 else "left" if pan < -0.4 else "middle"


def loudness_at(meters):
    """VoiceRules.Together"""
    closeness = 1 - min(max((meters - 2) / 28, 0), 1)
    return 0.4 + 0.6 * closeness ** 2


def voice_on(games, *options):
    for game in games:
        game.send("voice", "on", *options)
    for game in games:
        wait(f"{game.name} opens the microphone", 10, lambda: game.send("voice", "state")["microphone"], game)
    time.sleep(1)


def voice_off(games):
    for game in games:
        game.send("voice", "talk", False)
        game.send("voice", "off")
    for game in games:
        wait(f"{game.name} closes the microphone", 10, lambda: not any(game.send("voice", "state")[k] for k in ("on", "microphone", "speakersOpen")), game)


def silence_between(speaker, listener, what):
    """Nothing is heard and no sound arrives. Returns how many messages the speaker sent meanwhile."""
    before = [game.send("voice", "state") for game in (speaker, listener)]
    heard = hear(speaker, listener)
    after = [game.send("voice", "state") for game in (speaker, listener)]
    sent, received = after[0]["sent"] - before[0]["sent"], after[1]["received"] - before[1]["received"]
    print(f"     {what}: {sent} messages sent, {received} received, {heard['sound']} pieces of sound", flush=True)
    if received or heard["sound"] or heard["speakers"]:
        raise AssertionError(f"{what}: {listener.name} hears {speaker.name}: {heard}")
    return sent


def voice(games):
    """A tone goes from one player to the other as a voice: over the radio, on foot nearby and far away, muted, with an open microphone, and
    not at all while voice is off for one of them or for the whole server."""
    speaker, listener = games
    states = [[game.send("voice", "state")[key] for game in games for key in ("on", "microphone", "speakersOpen", "sent", "received", "states")]
              for _ in range(2) if not time.sleep(2)]
    if any(states[0][i] for i in (0, 1, 2, 6, 7, 8)) or states[0] != states[1]:
        raise AssertionError(f"voice does something although nobody turned it on: {states}")
    if silence_between(speaker, listener, "voice is off"):
        raise AssertionError("sent while voice is off")
    try:
        voice_on(games)
        expect_voice("in the space center", hear(speaker, listener), speaker, 0.4, True)
        speaker.send("voice", "talk", True)
        listener.send("voice", "focus", False)
        for language, options, microphone in (("English", (), ()), ("Danish", ("open",), ("Headset",))):
            listener.send("voice", "on", *options)
            listener.send("voice", "microphone", *microphone)
            listener.send("voice", "window", True, language)
            time.sleep(1)
            listener.shot(f"voice_{language}", whole_screen=True)
        speaker.send("voice", "talk", False)
        if listener.send("voice", "state")["problem"] != "Missing":
            raise AssertionError(f"another microphone took the place of the chosen one: {listener.send('voice', 'state')}")
        listener.send("voice", "microphone")
        listener.send("voice", "focus", True)
        listener.send("voice", "window", False, "English")
        listener.send("voice", "on")
        time.sleep(1)
        states = {game.name: game.send("voice", "state") for game in games}
        print(f"     encoding a frame takes {states[speaker.name]['encoding']:.2f} ms, decoding {states[listener.name]['decoding']:.2f} ms")
        listener.send("voice", "volume", f"Player{speaker.name}", 2, False)
        expect_voice("twice as loud", hear(speaker, listener), speaker, 0.8, True)
        listener.send("voice", "volume", f"Player{speaker.name}", 1, True)
        muted = hear(speaker, listener)
        print(f"     muted: {muted['sound']} pieces of sound")
        if muted["sound"] or muted["speakers"]:
            raise AssertionError(f"a muted player is heard: {muted}")
        listener.send("voice", "volume", f"Player{speaker.name}", 1, False)

        speaker.send("voice", "secret", True)
        secret = hear(speaker, listener)
        speaker.send("voice", "secret", False)
        listener.send("voice", "listen")
        speaker.send("voice", "freeze")
        time.sleep(2)
        speaker.send("voice", "talk", False)
        time.sleep(1)
        frozen = listener.send("voice", "heard")
        print(f"     the test notices a secret: {secret['secret'] / 50:.1f} s; {frozen['secret'] / 50:.1f} s of it after a game stood still, {frozen['sound'] / 50:.1f} s with the key")
        if secret["secret"] < 100 or frozen["secret"] or frozen["sound"] < 75:
            raise AssertionError(f"what was said before the key: {secret}, {frozen}")
        speaker.send("voice", "focus", False)
        if silence_between(speaker, listener, f"{speaker.name} holds the key in the background"):
            raise AssertionError("sent while the game is in the background")
        speaker.send("voice", "focus", True)

        in_the_vab(speaker)
        speaker.send("voice", "key", "V")
        speaker.send("voice", "type", True)
        wait("the player can write", 10, lambda: speaker.send("voice", "state")["typing"], speaker)
        if silence_between(speaker, listener, f"{speaker.name} writes the letter of the key into the name of a craft"):
            raise AssertionError("a letter in a text counts as the key to talk")
        speaker.send("voice", "type", False)
        time.sleep(1)
        expect_voice("the same letter when the name is finished", hear(speaker, listener), speaker, 0.4, True)
        speaker.send("voice", "key", "RightControl")

        kerbals = {name: v["id"] for name, v in walk_from_space_center(games).items()}
        for game, other in (games, games[::-1]):
            wait(f"{game.name} sees {other.name}'s kerbal", 60, lambda: see(game, kerbals[other.name]) and see(game, kerbals[other.name])["loaded"], game)
            stand_up(game, kerbals[game.name], 0)
        sides = set()
        for north, east in ((1.5, 0), (0, 4), (0, -4), (4, 0), (-4, 0), (12, 0), (24, 0), (60, 0), (31, 0), (28, 0), (32, 0)):
            speaker.send("stand", north, east, kerbals[listener.name])
            time.sleep(4)
            place = listener.send("voice", "where", f"Player{speaker.name}")
            radio = place["distance"] > (33 if (north, east) == (32, 0) else 30)
            what = f"on foot, {place['distance']:.1f} m away, {place['right']:.1f} m to the right"
            heard = hear(speaker, listener)
            expect_voice(what, heard, speaker, 0.4 if radio else loudness_at(place["distance"]), radio)
            sides.add(expect_side(what, heard, {"distance": 1, "right": 0} if radio else place))
        if not {"left", "right"} <= sides:
            raise AssertionError("the speaker was never at the side, so this does not show the direction")

        voice_on(games, "open")
        speaker.send("voice", "loudness", 0.01)
        time.sleep(1)
        if silence_between(speaker, listener, "a quiet room with an open microphone"):
            raise AssertionError("an open microphone sends the noise of the room")
        speaker.send("voice", "loudness", 1)
        time.sleep(3)
        state = [game.send("voice", "state") for game in games]
        speaker.send("voice", "loudness", 0.01)
        time.sleep(1.5)
        quiet = [game.send("voice", "state") for game in games]
        print(f"     open microphone: speaks {state[0]['sends']}, the other sees {state[1]['speakers']}; afterwards {quiet[0]['sends']}, {quiet[1]['speakers']}")
        if not state[0]["sends"] or state[1]["speakers"] != [f"Player{speaker.name}"] or quiet[0]["sends"] or quiet[1]["speakers"]:
            raise AssertionError(f"the open microphone: {state}, {quiet}")
        speaker.send("voice", "focus", False)
        speaker.send("voice", "loudness", 1)
        if silence_between(speaker, listener, f"{speaker.name} speaks into the open microphone in the background"):
            raise AssertionError("an open microphone sends in the background")
        listener.send("voice", "listen")
        speaker.send("voice", "focus", True)
        time.sleep(2)
        back = listener.send("voice", "heard")
        print(f"     back in the game: {back['sound'] / 50:.1f} s of sound, {back['secret'] / 50:.1f} s of what was said in the background")
        if back["sound"] < 50 or back["secret"]:
            raise AssertionError(f"after the background: {back}")

        voice_on(games)
        voice_off([listener])
        silence_between(speaker, listener, f"{listener.name} turned voice off")
        voice_off([speaker])
        voice_on([listener])
        if silence_between(speaker, listener, f"{speaker.name} turned voice off"):
            raise AssertionError("sent while voice is off")
        speaker.send("stand", 5, 0, kerbals[listener.name])
        voice_on(games)
        expect_voice("both turned it on again, 5 m away", hear(listener, speaker), listener, loudness_at(5), False)

        restart_server(games, Voice="false")
        time.sleep(2)
        states = [game.send("voice", "state") for game in games]
        if any(state["allowed"] or state["on"] or state["microphone"] or state["speakersOpen"] for state in states):
            raise AssertionError(f"voice goes on although the server does not allow it: {states}")
        if silence_between(speaker, listener, "the host turned voice off"):
            raise AssertionError("sent although the server does not allow it")
    finally:
        for game, other in (games, games[::-1]):
            game.send("voice", "secret", False)
            game.send("voice", "focus", True)
            game.send("voice", "microphone")
            game.send("voice", "key", "RightControl")
            game.send("voice", "loudness", 1)
            game.send("voice", "volume", f"Player{other.name}", 1, False)
        voice_off(games)


def look_inside(game):
    """Looks through the eyes of the own kerbal."""
    game.send("iva")

    def through_own_eyes():
        aboard = game.send("aboard")
        return aboard["camera"] is not None and aboard["camera"] == aboard["own"]

    wait(f"{game.name} looks inside", 15, through_own_eyes, game)
    time.sleep(1)


def frame_times(games, speaker, seconds=8):
    """How long the frames take while nobody talks and while one does, in turns, because everything else changes too."""
    seen = {}
    for talks in (False, True) * 3:
        speaker.send("voice", "talk", talks)
        time.sleep(1)
        for game in games:
            game.send("voice", "frames")
        time.sleep(seconds)
        for game in games:
            seen.setdefault((game.name, talks), []).append(game.send("voice", "frames"))
    speaker.send("voice", "talk", False)
    for (name, talks), parts in sorted(seen.items()):
        print(f"     {name}, {'the one who talks' if name == speaker.name else 'the one who hears'}, {speaker.name} {'talks ' if talks else 'silent'}: "
              f"{sum(p['mean'] for p in parts) / len(parts):.1f} ms per frame, 1 % above {', '.join(format(p['slowest'], '.0f') for p in parts)} ms, "
              f"longest {', '.join(format(p['longest'], '.0f') for p in parts)} ms, {sum(p['collections'] for p in parts)} garbage collections in "
              f"{seconds * len(parts)} s", flush=True)


def voice_aboard(games):
    """Two players in two parts of a plane, 5 m apart, hear each other from where the other one is on the screen, outside and in IVA. Also through
    what Unity plays, when this machine can play sound. With a sound server (PULSE_SERVER) whose microphone hears the tone of Tone.cs, the
    last lines show the way through Unity's microphone. Prints what a talk costs in frame time."""
    pilot, passenger = games
    # From the launch pad it would stand upright, and then a camera that turns around has one above the other all the time.
    station_with_both(games, "SPH/Velociteze.craft", 3, "Runway")
    try:
        voice_on(games)
        for speaker, listener in (games, games[::-1]):
            for inside in (False, True):
                if inside:
                    look_inside(listener)
                sides = set()
                for degrees in (-60, 0, 60) if inside else (0, 90, 180, 270):
                    listener.send("voice", "turn", degrees)
                    time.sleep(1)
                    place = listener.send("voice", "where", f"Player{speaker.name}")
                    what = f"{listener.name} {'inside' if inside else 'outside'}, {speaker.name} {place['distance']:.1f} m away, {place['right']:.1f} m to the right"
                    heard = hear(speaker, listener)
                    # The kerbals are not in the middle of their parts.
                    expect_voice(what, heard, speaker, loudness_at(place["distance"]), False, tolerance=0.1)
                    sides.add(expect_side(what, heard, place, tolerance=1.4))
                if not {"left", "right"} <= sides:
                    raise AssertionError(f"{speaker.name} was never at both sides, so this does not show the direction: {sides}")
        frame_times(games, pilot)

        voice_off(games)
        voice_on(games, "unity")
        place = passenger.send("voice", "where", f"Player{pilot.name}")
        heard = hear(pilot, passenger)
        if passenger.send("voice", "state")["unityCalls"]:
            expect_voice(f"through Unity, {place['distance']:.1f} m away", heard, pilot, loudness_at(place["distance"]), False, tolerance=0.1)
        else:
            print("     Unity plays no sound on this machine")
        voice_off([pilot])
        print(f"     microphones that Unity finds here: {pilot.send('voice', 'real')}")
        time.sleep(3)
        heard, state = hear(pilot, passenger), pilot.send("voice", "state")
        print(f"     through Unity's microphone: {state}, {heard}")
        pilot.send("voice", "microphone", "Headset")
        time.sleep(1)
        chosen = pilot.send("voice", "state")
        print(f"     another microphone is chosen, which is not there: open {chosen['microphone']}, {chosen['problem']}")
        if not state["on"] or not chosen["on"] or chosen["microphone"] or chosen["problem"] != "Missing":
            raise AssertionError(f"voice without the chosen microphone: {state}, {chosen}")
    finally:
        pilot.send("voice", "microphone")
        voice_off(games)


def voice_agencies(games):
    """Two agencies hear each other, until one of them wants to talk only with its own. Needs --preset bases."""
    speaker, listener = games
    if len({game.send("agency")["id"] for game in games}) != 2:
        raise AssertionError("the players are in one agency")
    try:
        voice_on(games)
        expect_voice("another agency", hear(speaker, listener), speaker, 0.4, True)
        for game in games:
            game.send("voice", "onlymine", True)
            time.sleep(1)
            silence_between(speaker, listener, f"only {game.name}'s agency, A speaks")
            silence_between(listener, speaker, f"only {game.name}'s agency, B speaks")
            game.send("voice", "onlymine", False)
            time.sleep(1)
        expect_voice("another agency again", hear(speaker, listener), speaker, 0.4, True)
    finally:
        voice_off(games)


@contextlib.contextmanager
def stand_in_for_github(folder):
    class Files(http.server.SimpleHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def copyfile(self, source, outputfile):
            if self.server.falls_silent and self.path.endswith(".zip"):
                outputfile.write(source.read(1 << 20))
                time.sleep(90)
            else:
                super().copyfile(source, outputfile)

    web = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Files, directory=str(folder)))
    web.falls_silent = False
    threading.Thread(target=web.serve_forever, daemon=True).start()
    try:
        yield web
    finally:
        web.shutdown()


def update_state(game, what, timeout, condition):
    wait(f"{game.name}: {what}", timeout, lambda: condition(game.send("update", "state")), game)
    return game.send("update", "state")


def what_the_host_has(folder):
    return {str(path.relative_to(folder)): path.read_bytes() for part in ("Config", "Universe", "RestorePoints", "logs")
            for path in (folder / part).rglob("*") if path.is_file()}


def quit_game(game):
    game.send("quit")
    wait("the game ends", 60, lambda: game.process.poll() is not None)


class RelaunchedGame:
    """What Game needs of a process that was started by the installer and not by us."""
    returncode = 0

    def __init__(self, game):
        program = rf"[\\/]{game.install.name}[\\/]KSP_x64\.exe".encode()
        wait("the installer starts the game again", 60, lambda: processes(program))
        self.pid = processes(program)[0]

    def poll(self):
        return None if Path(f"/proc/{self.pid}").exists() else self.returncode

    def kill(self):
        os.kill(self.pid, signal.SIGKILL)

    def wait(self):
        wait("the game is gone", 30, lambda: self.poll() is not None)


def host_updates(games):
    """The next build is released while A hosts. A's game updates itself, starts again and keeps A's settings. Then the server beside it is too
    old: the game fetches the new one, also when there is none, and the universe goes on. B still has the old build and plays as if on Linux. B
    reads which build A's server wants and is offered it, but nothing is downloaded. The zips are made by Scripts/package.sh and the installer in
    them is the real one. Only GitHub is played by a web server on this computer."""
    owner, friend = games
    for game in games:
        game.send("disconnect")
        main_menu(game)
    folder = without_universe(owner)
    mod = owner.install / "GameData/LunaMultiplayer"
    owner.send("host", "start", "sharedbase", "secret")
    arrives(owner)
    port = host_state(owner, "runs the server", 5, lambda s: s["state"] == "Running")["port"]
    crew = launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(owner)["id"]
    owner.send("disconnect")
    main_menu(owner)
    owner.send("host", "stop")
    host_state(owner, "sees the server end", 30, lambda s: s["state"] == "NoServer")
    before, old_server = what_the_host_has(folder), owner.run_dir / "old-server"
    shutil.copytree(folder, old_server)
    (mod / "Flags/own.png").write_bytes((mod / "Flags" / os.listdir(mod / "Flags")[0]).read_bytes())

    with stand_in_for_github(release) as github:
        owner.send("update", "from", github.server_port)
        owner.send("update", "check")
        offer = update_state(owner, "is offered the new build", 20, lambda s: s["offered"] and s["shown"])
        old, new = offer["build"], offer["offered"]
        owner.shot("offer", whole_screen=True)
        package = next(release.rglob("*-Client-*.zip"))
        good = package.read_bytes()
        package.write_bytes(good + b"\0")
        owner.send("update", "game")
        update_state(owner, "refuses a zip with another checksum", 30, lambda s: "failed verification" in s["status"])
        package.write_bytes(good)
        owner.send("update", "game")
        update_state(owner, "waits for the end of the game", 60, lambda s: "when KSP closes" in s["status"])
        quit_game(owner)
        result = owner.install / UPDATES / "last-result.txt"
        wait("the installer has a result", 120, result.exists)
        print(f"     {result.read_text().split()}")
        owner.process = RelaunchedGame(owner)
        owner.start_again_if_stuck()
        owner.until("main menu", 300, lambda s: s["scene"] == "MAINMENU")
        state = update_state(owner, "says that it was updated", 60, lambda s: s["status"])
        print(f"     agencies.{old} became agencies.{state['build']}: {state['status']}")
        if state["build"] != new or state["status"] != f"Updated to agencies.{new}" or not (mod / "Flags/own.png").exists():
            raise AssertionError(f"the game was not updated: {state}")

        owner.send("connect", "127.0.0.1", PORT)
        state = update_state(owner, "is refused by the older server", 60, lambda s: "mismatch" in s["status"])
        print(f"     at the server of agencies.{old}: {state['status']}")
        if state["offered"] or f"agencies.{old}" not in state["status"]:
            raise AssertionError("A is offered an update that does not help")
        main_menu(owner)

        owner.send("host", "window")
        time.sleep(1)
        owner.shot("old-server", whole_screen=True)
        owner.send("host", "start", "sharedbase")
        if owner.send("host", "state")["state"] != "NoServer":
            raise AssertionError("the game started a server that refuses it")
        owner.send("update", "from", 9)  # a port where nobody answers
        owner.send("update", "server")
        failure = update_state(owner, "says what to do without a download", 60, lambda s: s["serverFailure"])["serverFailure"]
        owner.shot("no-download", whole_screen=True)
        print(f"     without a download: {failure}")
        owner.send("update", "from", github.server_port)
        github.falls_silent = True
        owner.send("update", "server")
        failure = update_state(owner, "gives up a download that stands still", 90, lambda s: s["serverFailure"])["serverFailure"]
        github.falls_silent = False
        print(f"     when it stands still: {failure[1]}")

        folder.rename(folder.with_name("aside"))
        host_state(owner, "misses the server", 10, lambda s: not s["hasProgram"])
        owner.shot("no-server", whole_screen=True)
        owner.send("update", "server")
        state = update_state(owner, "has a server again", 180, lambda s: s["serverBuild"] == new or s["serverFailure"])
        if state["serverFailure"] or not owner.send("host", "state")["isNew"]:
            raise AssertionError(f"the game did not get a server: {state}")
        shutil.rmtree(folder)
        folder.with_name("aside").rename(folder)
        host_state(owner, "finds the old server", 10, lambda s: s["hasProgram"] and not s["isNew"])

        owner.send("update", "server")
        state = update_state(owner, "is ready with the server", 180, lambda s: s["serverBuild"] == new or s["serverFailure"])
        print(f"     the server was agencies.{old} and is agencies.{state['serverBuild']} now, {len(before)} files of the host")
        if state["serverFailure"] or (folder / "Server.dll").read_bytes() == (old_server / "Server.dll").read_bytes():
            raise AssertionError(f"the server was not updated: {state}")
        if what_the_host_has(folder) != before:
            raise AssertionError("the update changed what belongs to the host")

        owner.send("host", "start", "sharedbase")
        arrives(owner)
        fly(owner, rocket)
        print(f"     the new server goes on with the crew {active(owner)['crew']}")
        if active(owner)["crew"] != crew:
            raise AssertionError(f"the rocket lost its crew {crew}")

        friend.send("update", "from", github.server_port)
        friend.send("update", "linux")
        friend.send("connect", "127.0.0.1", port, "secret")
        state = update_state(friend, "is offered the build of the server", 60, lambda s: s["offered"] == new and s["shown"])
        friend.shot("refused", whole_screen=True)
        print(f"     {friend.name} reads: {state['status']}")
        if f"server is on agencies.{new}" not in state["status"]:
            raise AssertionError("B does not read which build the server wants")
        if (friend.install / UPDATES).exists():
            raise AssertionError("B downloads an update that cannot be installed there")
        main_menu(friend)

    owner.send("disconnect")
    main_menu(owner)
    owner.send("host", "stop")
    host_state(owner, "sees the server end", 30, lambda s: s["state"] == "NoServer")
    quit_game(owner)
    for installed, original in ((mod, owner.install / UPDATES / "backup/LunaMultiplayer"), (folder, old_server)):
        shutil.rmtree(installed)
        shutil.move(original, installed)
    start_again(owner)
    for game in games:
        join(game)


def doors(games):
    """A kerbal gets near enough to every door that LMP knows, at every level of the buildings."""
    game = games[0]
    walk_from_space_center([game])
    far = []
    for building in ("VehicleAssembly", "SpaceplaneHangar", "TrackingStation", "MissionControl", "AstronautComplex", "Administration", "Research"):
        before = game.send("doors", building)["level"]
        for level in (0, 1, 2):
            game.send("buildinglevel", building, level)
            time.sleep(1)
            seen = game.send("doors", building)
            if seen["level"] != level:
                raise AssertionError(f"{building} has the level {seen['level']} and not {level}")
            print(f"     {building} {level + 1}: {', '.join(str(door['meters']) for door in seen['doors'])} m", flush=True)
            far += [(building, level, door) for door in seen["doors"] if door["meters"] > 4 or abs(door["height"]) > 4]
        game.send("buildinglevel", building, before)
    if far:
        raise AssertionError(f"a kerbal cannot reach {json.dumps(far)}")


def buildings_until(game, what, timeout, condition):
    """Waits until the game shows the expected state of the buildings, and says what it shows when that does not happen."""
    seen = {}

    def as_expected():
        seen.update(game.send("buildings"))
        return condition(seen)

    try:
        wait(f"{game.name}: {what}", timeout, as_expected, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {json.dumps(seen)}") from None
    return seen


def go_to_door(game, building, door=0, meters=2):
    """Like stand_up: after the drop to the ground some kerbals fall over, and then they try again."""
    wait(f"physics starts for {game.name}", 60, lambda: not active(game)["packed"], game)
    states = []

    def stands():
        if len(states) % 12 == 0:
            game.send("godoor", building, door, meters)
            time.sleep(0.5)
        states.append(active(game)["eva"]["state"] or "")
        return states[-1].startswith("Idle (Grounded)")

    try:
        wait(f"{game.name} stands at the door of {building}", 40, stands, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}, states: {list(dict.fromkeys(states))}") from None


def go_in(game, building, door=0):
    """Stands before a door, reads the prompt and presses the key. Answers where the kerbal was and how much EVA fuel it had."""
    go_to_door(game, building, door)
    # KSP may still show one of its own from the moment before. It must not stay, because it is for the same key.
    buildings_until(game, f"the prompt at the door of {building}", 20, lambda s: len(s["prompts"]) == 1 and "Enter" in s["prompts"][0])
    before = active(game), game.send("buildings")["fuel"]
    game.send("hold", "EVA_Use", 0.1)
    return before


def no_entry(game, building):
    """What a door says that does not open. KSP may offer to climb the steps there."""
    refusals = lambda s: [prompt for prompt in s["prompts"] if prompt.startswith("No entry")]
    return refusals(buildings_until(game, f"the prompt at {building}", 30, refusals))[0]


SCENES = {"VehicleAssembly": "EDITOR", "SpaceplaneHangar": "EDITOR", "TrackingStation": "TRACKSTATION"}
OPENS_WINDOW = ("MissionControl", "AstronautComplex", "Administration", "Research")


def is_inside(game, building):
    if building in SCENES:
        game.until(f"is in {building}", 60, lambda s: s["scene"] == SCENES[building] and s["sceneAge"] > 1)
        buildings_until(game, f"can use {building}", 15, lambda s: s["here"] == building and "LMP_KscBuilding" not in s["locks"])
    else:
        buildings_until(game, f"{building} opens", 15, lambda s: s["screens"] and s["here"] == building)


def waits_at_door(watcher, visitor, kerbal, building):
    """The watcher sees the kerbal of the visitor standing at the door, and reads where the player is."""
    name = f"Player{visitor.name}"
    buildings_until(watcher, f"knows where {visitor.name} is", 15, lambda s: s["others"].get(name) == building)
    seen = []
    own = active(watcher)["id"]
    watcher.send("look", kerbal, 6)  # a name behind the camera is not drawn

    def waits():
        seen[:] = [see(watcher, kerbal)]
        return seen[0] and seen[0]["loaded"] and seen[0]["control"] == seen[0]["update"] == name and seen[0]["eva"]["clip"].startswith("idle") \
            and (seen[0]["tag"] or {}).get("text", "").startswith(f"{name}\nIn ")

    try:
        wait(f"{watcher.name} sees the kerbal wait at the door", 20, waits, watcher)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {json.dumps(seen)}") from None
    watcher.shot(f"before_{building}", whole_screen=True)
    watcher.send("look", own, 10)
    return seen[0]


def came_out(visitor, watcher, kerbal, place, fuel):
    """The visitor has the kerbal back where it went in, can walk with it, and the watcher sees that. All that the watcher has is there at once,
    before the client asks the server for vessels it misses."""
    visitor.until("is on foot again", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    if (state := watcher.send("status"))["scene"] == "FLIGHT" and state["flightReady"]:
        there = vessels(visitor)
        if missing := [v["name"] for key, v in vessels(watcher).items() if key not in there]:
            raise AssertionError(f"{visitor.name} came out, and these are not there: {missing}")
    buildings_until(visitor, "nothing of the building is left", 15, lambda s: s["here"] == "None" and not s["screens"] and "LMP_KscBuilding" not in s["locks"])
    back = active(visitor)
    if back["id"] != kerbal or meters(back, place) > 0.5:
        raise AssertionError(f"{visitor.name} was {place} and is {back}")
    left = visitor.send("buildings")["fuel"]
    if abs(left - fuel) > 0.001:
        raise AssertionError(f"the kerbal has {left} EVA fuel left of {fuel}")
    buildings_until(watcher, f"knows that {visitor.name} came out", 15, lambda s: s["others"][f"Player{visitor.name}"] == "None")
    wait("the kerbal obeys again", 30, lambda: active(visitor)["control"] == f"Player{visitor.name}" and not active(visitor)["packed"], visitor)
    with holding(visitor, "EVA_forward"):
        looks_the_same(visitor, watcher, kerbal, f"{watcher.name} sees {visitor.name} walk away", clip="wkC_forward")


def works_in(visitor, watcher, building):
    """What a player does in one of the windows over the flight counts for the whole agency. The money and the science for it come first."""
    before = visitor.send("careerofall")
    if building == "AstronautComplex":
        done = visitor.send("hire")
        expected = {**before, "crew": sorted(before["crew"] + [done])}
    else:
        done, _ = visitor.send("study")
        expected = {**before, "science": before["science"] + 1, "techs": sorted(before["techs"] + [done])}
    together = visitor.send("agency")["id"] == watcher.send("agency")["id"]  # otherwise each has an own career
    seen = {}

    def as_expected():
        seen.update({game.name: game.send("careerofall") for game in ((visitor, watcher) if together else (visitor,))})
        return all(state == expected for state in seen.values())

    try:
        wait(f"the career after {done}", 20, as_expected)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: expected {expected}, seen {json.dumps(seen)}") from None
    print(f"     {done}: {' and '.join(seen)} have {expected['funds']} funds, {expected['science']} science, {len(expected['crew'])} kerbals, "
          f"{len(expected['techs'])} technologies", flush=True)


def buildings(games, works=True):
    """A kerbal on foot enters every building at the space center and comes out at the same door. The other player sees it wait there and
    reads who is in which building, also after joining later. In a career all buildings are open, in a sandbox game only four."""
    visitor, watcher = games
    career = "<GameMode>Career<" in server.config()["GeneralSettings.xml"].decode(errors="replace")
    kerbals = {name: kerbal["id"] for name, kerbal in walk_from_space_center(games).items()}
    mine, theirs = kerbals[visitor.name], kerbals[watcher.name]
    for game, other in ((visitor, theirs), (watcher, mine)):
        wait(f"{game.name} sees the other kerbal", 60, lambda: see(game, other) and see(game, other)["loaded"], game)

    for building in OPENS_WINDOW:
        go_to_door(watcher, building, meters=7)
        if not career and building != "AstronautComplex":
            go_to_door(visitor, building)
            closed = no_entry(visitor, building)
            visitor.send("hold", "EVA_Use", 0.1)
            time.sleep(2)
            if "closed" not in closed or visitor.send("buildings")["here"] != "None":
                raise AssertionError(f"{building} is not closed: {closed}, {visitor.send('buildings')}")
            print(f"     {closed}")
            continue
        place, fuel = go_in(visitor, building)
        is_inside(visitor, building)
        print(f"     {watcher.name} sees {waits_at_door(watcher, visitor, mine, building)['tag']['text']!r}", flush=True)
        visitor.shot(f"in_{building}", whole_screen=True)
        if works and career and building in ("AstronautComplex", "Research"):
            works_in(visitor, watcher, building)
        visitor.send("leavebuilding")
        came_out(visitor, watcher, mine, place, fuel)

    for building in SCENES:
        go_to_door(watcher, building, meters=7)
        place, fuel = go_in(visitor, building)
        is_inside(visitor, building)
        print(f"     {watcher.name} sees {waits_at_door(watcher, visitor, mine, building)['tag']['text']!r}", flush=True)
        if building == "VehicleAssembly":
            far = []  # nothing comes from the VAB, and the kerbal must not go anywhere. Its speed says nothing: LMP sets the place again and again
            for _ in range(40):
                time.sleep(1)
                waiting = see(watcher, mine)
                far.append(meters(waiting, place) if waiting["loaded"] else 9999)
            print(f"     for 40 s at most {max(far):.2f} m from its place")
            if max(far) > 0.1:
                raise AssertionError(f"the kerbal does not wait at the door: {far}")
        watcher.send("switch", mine)
        time.sleep(2)
        if not watcher.send("status")["spectating"] or see(watcher, mine)["control"] != f"Player{visitor.name}":
            raise AssertionError(f"{watcher.name} took the kerbal of {visitor.name}: {see(watcher, mine)}")
        watcher.send("switch", theirs, "force")  # KSP often refuses to leave the kerbal of another player: it counts as moving
        wait(f"{watcher.name} has its own kerbal again", 10, lambda: active(watcher)["id"] == theirs and active(watcher)["control"] == f"Player{watcher.name}", watcher)
        stood = active(watcher)
        left = time.time()
        visitor.send("leavebuilding")
        came_out(visitor, watcher, mine, place, fuel)
        print(f"     back at the door of {building} after {time.time() - left:.0f} s")
        if meters(active(watcher), stood) > 0.5:
            raise AssertionError(f"{watcher.name} was moved {meters(active(watcher), stood):.0f} m when {visitor.name} came out")


def buildings_unpaid(games):
    """The same where agencies pay for their designs. Going in and coming out costs nothing, and the server refuses no kerbal. Needs --preset bases."""
    restart_server(games, AgencyTooling="true")
    earlier = len(server.log.read_text(errors="replace").splitlines())  # walk_unpaid sends a kerbal that has to be refused
    try:
        before = [game.send("agency")["funds"] for game in games]
        buildings(games, works=False)
        after = [game.send("agency")["funds"] for game in games]
        print(f"     funds: {before} before, {after} after")
        if any(late < early for early, late in zip(before, after)):  # KSP pays for its first records, which a walk sets too
            raise AssertionError("going into a building must not cost anything")
        if refused := [line for line in server.log.read_text(errors="replace").splitlines()[earlier:] if "registration rejected" in line]:
            raise AssertionError(f"the server refused: {refused}")
    finally:
        restart_server(games, AgencyTooling="false")


def goes_on_with(game, kerbal):
    """The next walk is with the kerbal that still stands outside."""
    again = walk_from_space_center([game])[game.name]
    if again["id"] != kerbal:
        raise AssertionError(f"{game.name} walks with another kerbal than {kerbal}: {again}")


def leave_buildings(games):
    """The other ways out of a building: with a craft, by losing the connection, and with both players in the same one. A player who joins
    meanwhile sees the kerbal at the door. Nobody gets into a building that is destroyed."""
    visitor, watcher = games
    name = f"Player{visitor.name}"
    kerbals = {game: kerbal["id"] for game, kerbal in walk_from_space_center(games).items()}
    mine, theirs = kerbals[visitor.name], kerbals[watcher.name]

    def both_go_in(building):
        places = {game.name: go_in(game, building, door) for door, game in enumerate(games)}
        for game in games:
            is_inside(game, building)
        for game, other in (games, reversed(games)):
            buildings_until(game, "knows where the other is", 15, lambda s: s["others"][f"Player{other.name}"] == building)
        for game in games:
            game.send("leavebuilding")
        for game, other in (games, reversed(games)):
            came_out(game, other, kerbals[game.name], *places[game.name])

    both_go_in("AstronautComplex")
    both_go_in("VehicleAssembly")
    print("     both were in the same building, and each has its own kerbal again", flush=True)

    places = {game.name: go_in(game, "VehicleAssembly", door) for door, game in enumerate(games)}
    for game in games:
        is_inside(game, "VehicleAssembly")
    built = visitor.send("build", "VAB/Jumping Flea.craft")
    if "<GameMode>Sandbox<" in server.config()["GeneralSettings.xml"].decode(errors="replace") or visitor.send("agency")["id"] == watcher.send("agency")["id"]:
        time.sleep(1)
        visitor.send("shareopen")
        wait("the craft can be joined", 10, lambda: watcher.send("craft")["shared"], watcher)
        watcher.send("sharejoin", name)
        same_craft(games, f"{watcher.name} builds along", built)
        visitor.send("leavebuilding")
        said = buildings_until(watcher, f"hears that {visitor.name} goes", 15, lambda s: any(name in text for text in s["said"]))["said"]
        print(f"     {watcher.name} reads: {said}", flush=True)
        if not any("no longer builds" in text for text in said):
            raise AssertionError("who walks out of the VAB does not launch")
        watcher.send("craftnew")
    else:
        visitor.send("leavebuilding")
    watcher.send("leavebuilding")
    for game, other in (games, reversed(games)):
        came_out(game, other, kerbals[game.name], *places[game.name])
    saved = visitor.send("saveunfinished")
    if not saved or saved["parts"] != built or watcher.send("saveunfinished"):
        raise AssertionError(f"when all go back, the craft of {visitor.name} is saved as {saved}")
    go_in(visitor, "VehicleAssembly")
    is_inside(visitor, "VehicleAssembly")
    wait("the craft on the drawing board is still there", 20, lambda: visitor.send("built") == built, visitor)
    print(f"     a craft of {built} parts stayed in the VAB while its builder was outside", flush=True)

    watcher.send("disconnect")
    join(watcher)
    goes_on_with(watcher, theirs)
    go_to_door(watcher, "VehicleAssembly", meters=9)
    waits_at_door(watcher, visitor, mine, "VehicleAssembly")
    print(f"     {watcher.name} joined later and sees the kerbal at the door", flush=True)

    visitor.send("launch", "VAB/Jumping Flea.craft", "LaunchPad")
    visitor.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    rocket = active(visitor)["id"]
    if rocket == mine:
        raise AssertionError("the launch brought the player back to the kerbal")
    if saved := visitor.send("saveunfinished"):
        raise AssertionError(f"a craft that was launched is saved as {saved}")
    buildings_until(watcher, "knows that the rocket stands on the pad", 20, lambda s: s["others"][name] == "None")
    wait("the kerbal stands at the door without a player", 20, lambda: see(watcher, mine) and not see(watcher, mine)["control"] and see(watcher, mine)["update"], watcher)
    visitor.send("scene", "SPACECENTER")
    visitor.until("the overview", 60, in_space_center)
    time.sleep(3)
    if visitor.send("status")["scene"] != "SPACECENTER":
        raise AssertionError(f"after a flight the player does not stay in the overview: {visitor.send('status')}")
    goes_on_with(visitor, mine)
    print("     after a launch the kerbal stood at the door until the next walk", flush=True)

    for building in ("SpaceplaneHangar", "AstronautComplex"):
        go_in(visitor, building)
        is_inside(visitor, building)
        visitor.send("disconnect")
        main_menu(visitor)
        left = visitor.send("buildings")
        if left["screens"] or left["here"] != "None" or "LMP_KscBuilding" in left["locks"]:
            raise AssertionError(f"something of {building} is left in the main menu: {left}")
        buildings_until(watcher, "knows that the other player is gone", 30, lambda s: name not in s["others"])
        wait("the kerbal still stands there", 20, lambda: see(watcher, mine) and not see(watcher, mine)["control"], watcher)
        join(visitor)
        goes_on_with(visitor, mine)
        wait(f"{visitor.name} has the kerbal", 30, lambda: active(visitor)["control"] == name and not active(visitor)["packed"], visitor)
    print("     who loses the connection inside goes on with the same kerbal", flush=True)

    def becomes(state):
        for game in games:
            wait(f"{game.name} sees the building as {state}", 60, lambda: game.send("demolish", "AstronautComplex", "look") == state, game)

    visitor.send("demolish", "AstronautComplex", "destroy")
    becomes("ruin")  # nobody can stand on rubble that still falls, and KSP does not repair it
    try:
        for game in games:
            go_to_door(game, "AstronautComplex", meters=3)
            text = no_entry(game, "AstronautComplex")
            game.send("hold", "EVA_Use", 0.1)
            time.sleep(2)
            if "destroyed" not in text or game.send("buildings")["here"] != "None":
                raise AssertionError(f"{game.name} enters a ruin: {text}, {game.send('buildings')}")
            print(f"     {game.name}: {text}", flush=True)
            go_to_door(game, "VehicleAssembly", meters=7)  # the next one comes to the same place, and would be pushed aside
    finally:
        visitor.send("demolish", "AstronautComplex", "repair")
    becomes("whole")


def while_in_vab(games):
    """What the others do while a player is in the VAB is there when that player comes out: a craft that is gone, a new one, and a kerbal
    that walked on. The first change comes at once, before the client asks the server for vessels it misses."""
    visitor, watcher = games
    launch(watcher, "VAB/Jumping Flea.craft", "LaunchPad")
    old = active(watcher)["id"]
    kerbal = walk_from_space_center([visitor])[visitor.name]["id"]
    wait(f"{visitor.name} knows the craft", 30, lambda: old in vessels(visitor), visitor)
    watcher.send("scene", "TRACKSTATION")
    watcher.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION" and s["sceneAge"] > 2)

    place = go_in(visitor, "VehicleAssembly")
    visitor.until("the VAB opens", 60, lambda s: s["scene"] == "EDITOR")
    watcher.send("terminate", old)
    is_inside(visitor, "VehicleAssembly")
    launch(watcher, "VAB/Jumping Flea.craft", "Runway")
    new = active(watcher)["id"]
    time.sleep(6)
    watcher.send("rebuild")  # as after a docking
    time.sleep(6)
    visitor.send("leavebuilding")
    came_out(visitor, watcher, kerbal, *place)

    def there(game):
        return sorted(key for key, v in vessels(game).items() if v["type"] != "Debris")

    if there(visitor) != sorted([kerbal, new]):
        raise AssertionError(f"{visitor.name} has {there(visitor)}, not {old}, but {new} and {kerbal}")
    print("     the craft that went away is gone, and the new one is there", flush=True)

    go_in(visitor, "VehicleAssembly")
    is_inside(visitor, "VehicleAssembly")
    visitor.send("leavebuilding", new)  # and the news that it is gone comes in the same moment
    visitor.until("is on foot again", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    time.sleep(1)
    if there(visitor) != [kerbal]:
        raise AssertionError(f"{visitor.name} has {there(visitor)}, but {new} went away while the flight was loading")
    print("     what goes away while the flight is loading does not come back", flush=True)


SHIP = "VAB/Kerbal X.craft"  # it has three seats


def rides_until(game, what, timeout, condition):
    """Waits until the game shows the expected state of coming aboard, and says what it shows when that does not happen."""
    seen = {}

    def as_expected():
        seen.update(game.send("rides"))
        return condition(seen)

    try:
        wait(f"{game.name}: {what}", timeout, as_expected, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {json.dumps(seen)}, {game.send('status')}") from None
    return seen


def reads(game, text, timeout=15):
    rides_until(game, f"reads {text!r}", timeout, lambda s: any(text in said for said in s["said"]))
    print(f"     {game.name} reads: {next(said for said in game.send('rides')['said'] if text in said)}", flush=True)


def joins(friend, pilot, ship):
    """The button beside the pilot."""
    rides_until(friend, f"can fly along with {pilot.name}", 30, lambda s: s["flights"].get(f"Player{pilot.name}") == ship)
    friend.send("flyalong", "join", f"Player{pilot.name}")


def arrives_aboard(friend, ship):
    friend.until("is aboard", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"] and s["spectating"])
    if (there := active(friend))["id"] != ship:
        raise AssertionError(f"{friend.name} is aboard {there}, not {ship}")


def everybody_aboard(games, ship, crew, elsewhere=()):
    """Every game shows the same crew with the same players, each player is one of them, and no other kerbal is away from home, except the given ones."""
    seen = {}

    def as_expected():
        seen.update({game.name: game.send("aboard") for game in games})
        own = {f"Player{name}": state["own"] for name, state in seen.items()}
        return None not in own.values() and len(set(own.values())) == len(games) and \
            all({c["player"]: k for k, c in state["crew"].items() if c["player"]} == own and len(state["crew"]) == crew and
                all(c["inSeat"] for c in state["crew"].values()) for state in seen.values())

    try:
        wait("each player is a kerbal of the crew", 30, as_expected)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {json.dumps(seen)}") from None
    aboard = {game.name: {k: (c["player"], c["part"]) for k, c in seen[game.name]["crew"].items()} for game in games}
    if any(state != aboard[games[0].name] for state in aboard.values()):
        raise AssertionError(f"the games show other seats: {aboard}")
    kerbals_are(games, [*aboard[games[0].name], *elsewhere])
    print(f"     aboard: { {k: player for k, (player, _) in aboard[games[0].name].items()} }", flush=True)
    return {game.name: seen[game.name]["own"] for game in games}


def leaves_ship(friend):
    friend.send("flyalong", "leave")
    friend.until("space center", 90, in_space_center)
    time.sleep(2)


def fly_along(games):
    """B presses the button beside A, whose rocket stands on the pad with one kerbal: a second one gets in and is B. They launch together. B leaves in
    orbit and comes back as the same kerbal. When every kerbal aboard is a player, B only watches."""
    pilot, friend = games
    with safety_bubble(games, 100):
        launch(pilot, SHIP, "LaunchPad", 1)
        ship = active(pilot)["id"]
        to_space_center(friend)
        for game in games:
            game.send("window", True)
        rides_until(friend, "can fly along", 30, lambda s: s["flights"])
        in_both_languages(friend, "status_beside_pilot", "Status.StatusWindow", close=False)
        friend.send("language", "load", "English")
        joins(friend, pilot, ship)
        arrives_aboard(friend, ship)
        reads(friend, "You are aboard as")
        who = everybody_aboard(games, ship, 2)
        in_both_languages(friend, "status_passenger", "Status.StatusWindow", close=False)
        friend.send("language", "load", "English")

        pilot.send("control", "sas")
        pilot.send("throttle", 1)
        pilot.send("hold", "LAUNCH_STAGES", 0.1)
        for game in games:
            wait(f"{game.name} sees the launch", 60, lambda: see(game, ship)["alt"] > 1000, game)
        heights = [round(see(game, ship)["alt"]) for game in games]
        if (own := friend.send("aboard"))["own"] != who[friend.name] or not own["crew"][own["own"]]["inSeat"]:
            raise AssertionError(f"{friend.name} did not stay {who[friend.name]}: {own}")
        print(f"     {heights} m high, and both are aboard", flush=True)

        pilot.send("throttle", 0)
        pilot.send("orbit", 120)
        wait("the ship is in orbit", 30, lambda: all(see(game, ship)["situation"] == "ORBITING" for game in games))
        leaves_ship(friend)
        kerbals_are(games, list(who.values()))
        friend.send("scene", "TRACKSTATION")
        friend.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION" and s["sceneAge"] > 2)
        joins(friend, pilot, ship)
        arrives_aboard(friend, ship)
        if everybody_aboard(games, ship, 2) != who:
            raise AssertionError(f"not the same kerbals as before: {who}")
        leaves_ship(friend)

        launch(pilot, SHIP, "LaunchPad", 1)
        alone = active(pilot)["id"]
        pilot.send("orbit", 200)
        wait("the second ship is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
        wait("B sees that it left", 20, lambda: friend.send("rides")["flights"].get(f"Player{pilot.name}") == alone, friend)
        joins(friend, pilot, alone)
        arrives_aboard(friend, alone)
        reads(friend, "You only watch")
        time.sleep(7)
        for game in games:
            if len((state := game.send("aboard"))["crew"]) != 1 or state["own"] and game is friend:
                raise AssertionError(f"{friend.name} came aboard a ship in orbit: {state}")
        leaves_ship(friend)


def fly_along_home(games):
    """B leaves an unfinished craft in the VAB, or the own kerbal on foot, for A's rocket on the pad, and gets out again before the launch. The craft and the
    kerbals are where they were, and nobody is there twice."""
    pilot, friend = games
    with safety_bubble(games, 100):
        launch(pilot, SHIP, "LaunchPad", 1)
        ship, captain = active(pilot)["id"], active(pilot)["crew"]
        in_the_vab(friend)
        built = friend.send("build", "VAB/Jumping Flea.craft")
        time.sleep(1)
        joins(friend, pilot, ship)
        asked = rides_until(friend, "is asked about the craft", 10, lambda s: s["questions"])["questions"]
        print(f"     {friend.name} is asked: {asked}", flush=True)
        friend.send("flyalong", "press", "Stay here")
        time.sleep(3)
        if friend.send("status")["scene"] != "EDITOR" or friend.send("rides")["with"]:
            raise AssertionError(f"{friend.name} did not stay: {friend.send('rides')}")
        joins(friend, pilot, ship)
        friend.send("flyalong", "press", "Go")
        arrives_aboard(friend, ship)
        everybody_aboard(games, ship, 2)
        leaves_ship(friend)
        kerbals_are(games, captain)
        if active(pilot)["crew"] != captain:
            raise AssertionError(f"somebody is still aboard: {active(pilot)['crew']}")
        friend.send("editor", "cached")
        friend.until("editor", 90, lambda s: s["scene"] == "EDITOR")
        wait("the craft is on the drawing board again", 20, lambda: friend.send("built") == built, friend)

        walk = walk_from_space_center([friend])[friend.name]
        rides_until(friend, "can fly along", 30, lambda s: s["flights"])
        friend.send("flyalong", "join", f"Player{pilot.name}")  # at once: a click counts also while the scene settles
        arrives_aboard(friend, ship)
        who = everybody_aboard(games, ship, 2)
        if who[friend.name] not in walk["crew"] or any(see(game, walk["id"]) for game in games):
            raise AssertionError(f"{walk['crew']} walked, and {who} are aboard; outside: {[bool(see(g, walk['id'])) for g in games]}")
        print(f"     {who[friend.name]} came from the ground, and is no longer outside", flush=True)
        leaves_ship(friend)
        kerbals_are(games, captain)


def come_aboard(games):
    """B builds a rocket and invites A, who says no, and then yes: A is aboard as soon as the rocket stands on the pad. B decides who comes along when B
    wants to be asked. When B leaves meanwhile, A stays, or flies if A was already on the way."""
    friend, pilot = games
    name = {game: f"Player{game.name}" for game in games}
    with safety_bubble(games, 100):
        to_space_center(friend)
        in_the_vab(pilot)
        pilot.send("window", True)
        in_both_languages(pilot, "status_builder", "Status.StatusWindow", close=False)
        pilot.send("language", "load", "English")
        pilot.send("build", "VAB/Jumping Flea.craft")
        pilot.send("flyalong", "invite")
        reads(pilot, "needs seats for two")
        pilot.send("build", SHIP)
        pilot.send("flyalong", "invite")
        asked = rides_until(friend, "is invited", 10, lambda s: s["questions"])["questions"]
        print(f"     {friend.name} is asked: {asked}", flush=True)
        friend.send("flyalong", "press", "Not now")
        reads(pilot, "does not come along")
        rides_until(pilot, "can invite again", 10, lambda s: s["canInvite"])
        pilot.send("flyalong", "invite")
        rides_until(friend, "is invited again", 10, lambda s: s["questions"])
        friend.send("flyalong", "press", "Come aboard")
        reads(pilot, "comes along at the launch")
        crew = pilot.send("launch", SHIP, "LaunchPad", 1)
        pilot.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        ship = active(pilot)["id"]
        arrives_aboard(friend, ship)
        everybody_aboard(games, ship, 2)
        leaves_ship(friend)
        kerbals_are(games, crew)

        pilot.send("flyalong", "askme", "true")
        try:
            joins(friend, pilot, ship)
            asked = rides_until(pilot, "is asked", 10, lambda s: s["questions"])["questions"]
            print(f"     {pilot.name} is asked: {asked}", flush=True)
            time.sleep(6)
            pilot.send("flyalong", "press", "Not now")
            reads(friend, "takes nobody along")
            joins(friend, pilot, ship)
            rides_until(pilot, "is asked again", 10, lambda s: s["questions"])
            pilot.send("flyalong", "press", "Take along")
            arrives_aboard(friend, ship)
            everybody_aboard(games, ship, 2)
            leaves_ship(friend)
            kerbals_are(games, crew)

            joins(friend, pilot, ship)
            rides_until(pilot, "is asked a third time", 10, lambda s: s["questions"])
            to_space_center(pilot)
            reads(friend, "does not fly any more")
            if pilot.send("rides")["questions"] or friend.send("status")["scene"] != "SPACECENTER":
                raise AssertionError(f"{pilot.send('rides')}, {friend.send('status')}")
        finally:
            pilot.send("flyalong", "askme", "false")

        launch(pilot, SHIP, "LaunchPad", 1)
        ship = active(pilot)["id"]
        joins(friend, pilot, ship)
        friend.until("loads the flight", 30, lambda s: s["scene"] != "SPACECENTER")
        pilot.send("scene", "SPACECENTER")
        friend.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait(f"{friend.name} flies the ship that {pilot.name} left", 20, lambda: active(friend)["id"] == ship and active(friend)["control"] == name[friend], friend)
        reads(friend, "You fly now")


def build_and_fly(games):
    """Both build one rocket together, and B wants to come along: B is aboard when A launches it, and the rocket is still on B's drawing board afterwards."""
    pilot, friend = games
    with safety_bubble(games, 100):
        for game in games:
            in_the_vab(game)
        built = pilot.send("build", SHIP)
        time.sleep(1)
        pilot.send("shareopen")
        wait("the craft can be joined", 10, lambda: friend.send("craft")["shared"], friend)
        friend.send("sharejoin", f"Player{pilot.name}")
        same_craft(games, f"{friend.name} builds along", built)
        rides_until(friend, "can come along at the launch", 10, lambda s: f"Player{pilot.name}" in s["flights"])
        friend.send("flyalong", "join", f"Player{pilot.name}")
        reads(friend, "You come aboard as soon as")
        reads(pilot, "comes along at the launch")
        pilot.send("launch", SHIP, "LaunchPad", 1)
        pilot.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        is_asked(friend, "stands ready", "Come aboard")
        arrives_aboard(friend, active(pilot)["id"])
        everybody_aboard(games, active(pilot)["id"], 2)
        leaves_ship(friend)
        friend.send("editor", "cached")
        friend.until("editor", 90, lambda s: s["scene"] == "EDITOR")
        wait("the rocket is on the drawing board", 20, lambda: friend.send("built") == built, friend)


def is_asked(game, text, answer):
    asked = rides_until(game, f"is asked {text!r}", 30, lambda s: any(text in question for question in s["questions"]))["questions"]
    print(f"     {game.name} is asked: {asked}", flush=True)
    game.send("flyalong", "press", answer)


def fly_along_waits(games):
    """B wants to come along with A, who builds, and then does something else. Nobody is pulled out of an own flight: B is asked first, and does not wait any
    longer after an own launch, or when A flies something that is in space already. From an own ship on the runway B comes aboard with one click."""
    pilot, friend = games
    name = f"Player{pilot.name}"
    with safety_bubble(games, 100):
        launch(pilot, SHIP, "LaunchPad", 1)
        old = active(pilot)["id"]
        pilot.send("orbit", 150)
        wait("the old ship is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
        to_space_center(friend)

        def waits():
            in_the_vab(pilot)
            rides_until(friend, "sees that A builds", 20, lambda s: s["flights"].get(name) == "00000000-0000-0000-0000-000000000000")
            friend.send("flyalong", "join", name)
            reads(pilot, "comes along at the launch")

        waits()
        to_tracking_station(pilot)
        time.sleep(2)
        pilot.send("fly", old)
        pilot.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        reads(friend, "is in flight already", 30)
        time.sleep(5)
        if friend.send("status")["scene"] != "SPACECENTER" or friend.send("rides")["with"]:
            raise AssertionError(f"{friend.name} was pulled into the old ship: {friend.send('rides')}")

        waits()
        friend.send("launch", "VAB/Jumping Flea.craft", "Runway")
        reads(pilot, "does not come along")  # only for five seconds, and the flight takes longer to load
        friend.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait(f"{friend.name} has the vessel on the ground", 60, lambda: not active(friend)["packed"], friend)
        own = active(friend)["id"]
        launch(pilot, SHIP, "LaunchPad", 1)
        ship = active(pilot)["id"]
        time.sleep(8)
        if active(friend)["id"] != own or friend.send("rides")["questions"]:
            raise AssertionError(f"{friend.name} did not stay in the own ship: {friend.send('rides')}")
        joins(friend, pilot, ship)
        arrives_aboard(friend, ship)
        everybody = [k for v in (own, ship) for k in see(pilot, v)["crew"]] + see(pilot, old)["crew"]
        wait("each player is a kerbal of the ship", 20, lambda: len(active(pilot)["crew"]) == 2 and friend.send("aboard")["own"] in active(pilot)["crew"], friend)
        kerbals_are(games, set(everybody) | set(active(pilot)["crew"]))
        print(f"     {friend.name} came from the own ship on the runway", flush=True)
        leaves_ship(friend)

        launch(friend, "VAB/Jumping Flea.craft", "Runway")
        own = active(friend)["id"]
        waits()
        launch(pilot, SHIP, "LaunchPad", 1)
        is_asked(friend, "stands ready", "Not now")
        reads(pilot, "does not come along")
        time.sleep(3)
        if active(friend)["id"] != own or friend.send("rides")["with"]:
            raise AssertionError(f"{friend.name} did not stay in the own ship: {friend.send('rides')}")


def fly_along_left(games):
    """A's ship leaves the pad after B was promised a seat, and before the kerbal sits: B only watches, and the kerbal is at home. A plane that rolled and
    stands at the space center again has left: when B gets out, the kerbal stays aboard with what it has done."""
    pilot, friend = games
    with safety_bubble(games, 100):
        launch(pilot, SHIP, "LaunchPad", 1)
        ship, captain = active(pilot)["id"], active(pilot)["crew"]
        to_space_center(friend)
        pilot.send("flyalong", "leavepad")
        joins(friend, pilot, ship)
        arrives_aboard(friend, ship)
        reads(friend, "left before your kerbal had a seat", 30)
        if active(pilot)["situation"] != "ORBITING" or active(pilot)["crew"] != captain or friend.send("aboard")["own"]:
            raise AssertionError(f"{active(pilot)}, {friend.send('aboard')}")
        kerbals_are(games, captain)
        leaves_ship(friend)

        launch(pilot, "SPH/Velociteze.craft", "Runway", 1)
        plane = active(pilot)["id"]
        joins(friend, pilot, plane)
        arrives_aboard(friend, plane)
        who = everybody_aboard(games, plane, 2, captain)
        pilot.send("ignite")
        wait("the plane rolls", 60, lambda: active(pilot)["srfSpeed"] > 4, pilot)
        pilot.send("throttle", 0)
        pilot.send("park")
        wait("the plane stands", 90, lambda: active(pilot)["srfSpeed"] < 0.3, pilot)
        time.sleep(2)
        print(f"     the plane stands again: {active(pilot)['situation']}", flush=True)
        leaves_ship(friend)
        time.sleep(3)
        kerbals_are(games, [*who.values(), *captain])
        if sorted(active(pilot)["crew"]) != sorted(who.values()):
            raise AssertionError(f"{who} were aboard, and now {active(pilot)['crew']}")
        print(f"     {who[friend.name]} stays aboard", flush=True)


@players(3)
def three_watch(games):
    """In orbit one kerbal is free, and C is promised it, but C's game loads slowly. B, who may only watch, is there first and does not take it."""
    pilot, watcher, friend = games
    launch(pilot, SHIP, "LaunchPad", 2)
    ship = active(pilot)["id"]
    pilot.send("orbit", 150)
    wait("the ship is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
    for game in (watcher, friend):
        to_space_center(game)
        rides_until(game, "can fly along", 30, lambda s: s["flights"].get(f"Player{pilot.name}") == ship)
    promised = next(k for k in active(pilot)["crew"] if k != pilot.send("aboard")["own"])
    friend.send("flyalong", "late", 10)
    friend.send("flyalong", "join", f"Player{pilot.name}")
    reads(pilot, f"Player{friend.name} comes aboard as {promised}")
    watcher.send("flyalong", "join", f"Player{pilot.name}")
    arrives_aboard(watcher, ship)
    reads(watcher, "You only watch")
    first = watcher.send("aboard")["own"], friend.send("status", timeout=120)["scene"]
    arrives_aboard(friend, ship)
    wait("C is the promised kerbal", 20, lambda: friend.send("aboard")["own"] == promised, friend)
    time.sleep(8)
    if first[0] or watcher.send("aboard")["own"]:
        raise AssertionError(f"{watcher.name} is {first}, then {watcher.send('aboard')['own']}")
    print(f"     {friend.name} is {promised}, and {watcher.name} watches", flush=True)


# The ready ships of the first missions: seats, and the m/s in a vacuum that a flight takes which is flown well (tools/craft/ships.py)
# The Swift has the least to spare, 27 %, because the first launch pad carries no more than 18 t.
READY_SHIPS = {"Grasshopper": (2, 0), "Skylark": (2, 1750), "Swift": (2, 3450), "Gannet": (2, 3800), "Nest": (5, 3450), "Stork": (2, 4900), "Crane": (3, 6060)}
SOFT = 8  # m/s
TO_ORBIT = 1200  # a flat way up reaches its top only after 750 seconds


def ready(ship):
    return f"../GameData/LunaMultiplayer/ReadyShips/{ship}.craft"


def forget_missions(games):
    """Of every agency. Players of the same one have the same list."""
    for game in games:
        state = game.send("missions")
        for mission, steps in state["done"].items():
            for deed in steps:
                game.send("mission", "set", mission, state["steps"][mission].index(deed), "false")
        time.sleep(1)
    for game in games:
        wait(f"{game.name} has done nothing yet", 10, lambda: not any(game.send("missions")["done"].values()), game)


def agency_of(games, player):
    """Who has the same list of missions. What one player does alone counts for the own agency only."""
    own = player.send("agency")["id"]
    return [game for game in games if game.send("agency")["id"] == own]


def ticked(games, mission, *deeds, timeout=20):
    """These players read that the steps are done."""
    for game in games:
        try:
            wait(f"{game.name}: {mission} {deeds}", timeout, lambda: all(deed in game.send("missions")["done"][mission] for deed in deeds), game)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {game.send('missions')['done']}, {game.send('flown')}") from None
    print(f"     done in {mission}: { {deed: game.send('missions')['done'][mission][deed] for deed in deeds} }", flush=True)


def boards(games, ship):
    """A takes a ready ship to the pad, and B comes aboard with the button."""
    pilot, friend = games
    launch(pilot, ready(ship), "LaunchPad", 1)
    vessel = active(pilot)["id"]
    to_space_center(friend)
    joins(friend, pilot, vessel)
    arrives_aboard(friend, vessel)
    everybody_aboard(games, vessel, 2)
    return vessel


def flies(game, *plan, seconds):
    """The autopilot of the harness flies like a beginner who does what the mission says. Nothing may break off."""
    game.send("autopilot", *plan)
    return flown(game, plan, seconds)


def flown(game, plan, seconds):
    shown = []

    def ended():
        state = game.send("flown")
        for line in state["log"][len(shown):]:
            shown.append(line)
            print(f"     {game.name} {plan[0]}: {line}", flush=True)
        return state["task"] == "None"

    try:
        wait(f"{game.name} flies {plan}", seconds, ended, game)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {game.send('flown')}") from None
    state = game.send("flown")
    if not state["parts"]:
        raise AssertionError(f"the ship is destroyed: {state['log'][-4:]}")
    if not state["sas"]:
        raise AssertionError("nobody aboard can turn on SAS")
    print(f"     {game.name} {plan[0]}: at most {state['maxG']} g and {state['maxHeat']:.0%} of the heat that {state['hottest']} can take" +
          (f", {state['maxOff']:.0f} degrees off course" if plan[0] == "orbit" else ""), flush=True)
    if any("LOST" in line for line in state["log"]):
        raise AssertionError(f"parts broke off: {state['log']}")
    if plan[0] == "orbit" and state["maxOff"] > 25:
        raise AssertionError(f"the ship cannot be steered, it was {state['maxOff']} degrees off its course")
    return state


def lands(game, *plan, seconds=600):
    """Down to the ground, and soft enough for everybody."""
    crew = active(game)["crew"]
    state = flies(game, *plan, seconds=seconds)
    if state["touchedAt"] > SOFT or sorted(state["crew"]) != sorted(crew):
        raise AssertionError(f"touched down with {state['touchedAt']} m/s, {crew} became {state['crew']}")
    return state


def drops_to(game, stage):
    """The stages below are used up."""
    game.send("autopilot", "dropto", stage)
    time.sleep(3)
    game.send("autopilot", "still")


def recovers(games):
    """KSP's button on the ground. Everybody is at the space center after that, and all kerbals are at home."""
    pilot, *others = games
    pilot.send("recover")
    pilot.until("space center", 90, in_space_center)
    time.sleep(2)
    for other in others:
        to_space_center(other)
    kerbals_are(games, [], 40)


def warps_to(games, when):
    """Everybody aboard agrees to warp until half a minute before that time."""
    pilot, *others = games
    if when is None or when - pilot.send("clock")["ut"] < 60:
        return
    pilot.send("warpto", when - 30)
    for other in others:
        wait(f"{other.name} is asked", 10, lambda: other.send("clock")["state"] == "Proposed", other)
        other.send("rate", 1)
    wait("the warp is over", 180, lambda: pilot.send("clock")["ut"] > when - 45 and pilot.send("clock")["rate"] == 1, pilot)
    time.sleep(3)


def warps_to_the_air(games):
    """Until the ship comes back into the air."""
    warps_to(games, games[0].send("flown")["airAt"])


def ready_numbers(games):
    """A takes each ready ship from the page into the VAB. KSP's own numbers say that it has the seats, the delta-v with a margin, something to steer with
    and its stages in order, and its file has the same modules as the one that KSP would save. In sandbox nothing is missing for it. The craft that was in the VAB is saved before."""
    player, _ = games
    wrong = []
    logged = player.log.stat().st_size

    def numbers():
        try:
            return player.send("shipnumbers")
        except RuntimeError:
            return {}  # the editor still builds

    before = None
    for ship, (seats, needs) in READY_SHIPS.items():
        missing = player.send("missions")["missing"][ship]
        player.send("mission", "take", ship)
        try:
            wait(f"KSP knows what {ship} can do", 120, lambda: (n := numbers()).get("name") == ship and n["ready"] and n["speed"] > 0, player)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {numbers()}") from None
        time.sleep(2)
        now = numbers()
        file = (player.install / "GameData/LunaMultiplayer/ReadyShips" / f"{ship}.craft").read_text()
        print(f"     {ship}: {now['parts']} parts, {now['tons']} t, {now['seats']} seats, {now['speed']:.0f} m/s" + (f" ({now['speed'] / needs - 1:+.0%})" if needs else "") +
              f", torque {now['torque']}, {now['fins']} fins, {now['gimbals']} engines that turn, {now['chutes']} chutes, {now['electricity']:.0f} electricity; {now['description']}")
        for stage in now["stages"]:
            if stage["speed"]:
                print(f"       stage {stage['stage']}: {stage['speed']:.0f} m/s, {stage['weightAtSea']} g at the sea, {stage['weightInSpace']} g in space, {stage['seconds']:.0f} s")
        print("       " + " | ".join(now["order"]) + (f"\n       {missing}" if missing else ""), flush=True)
        if now["parts"] != file.count("\nPART") or now["unattached"] or now["seats"] != seats or now["speed"] < needs * 1.2 or not now["torque"] or \
                not now["description"] or (now["chutes"] == 0) != (ship == "Nest"):
            wrong.append((ship, now))
        ours = {part.split("\n", 1)[0]: re.findall(r"MODULE\n\t\{\n\t\tname = (\w+)", part) for part in file.split("\tpart = ")[1:]}
        theirs = {part["part"]: part["modules"] for part in player.send("shipmodules")}
        other = {part.rsplit("_", 1)[0]: (sorted(set(modules) - set(ours.get(part, []))), sorted(set(ours.get(part, [])) - set(modules)))
                 for part, modules in theirs.items() if ours.get(part) != modules}
        if other:
            wrong.append((ship, f"KSP writes other modules (missing here, only here): {other}"))
        if before and not (saved := player.install / "saves/LunaMultiplayer/Ships/VAB" / f"Unfinished {before}.craft").exists():
            wrong.append((ship, f"{saved.name} is not there"))
        before = ship
    time.sleep(3)
    with open(player.log, errors="replace") as log:
        log.seek(logged)
        if errors := [line.strip() for line in log if re.search(r"^\[EXC|Exception", line)]:
            wrong.append(errors[:5])
    if wrong:
        raise AssertionError(f"{wrong}")


def first_missions(games):
    """The first hop and the way to space with the ready ships, both aboard and flown as the page says: the steps tick themselves off in both games, and a step
    can be ticked by hand."""
    pilot, friend = games
    forget_missions(games)
    friend.send("mission", "set", "Walk", 0, "true")
    ticked(agency_of(games, friend), "Walk", "BothOnFoot")
    reads(agency_of(games, friend)[0], "Done, 1 of 2")
    friend.send("mission", "set", "Walk", 0, "false")
    wait("the step is not done any more", 10, lambda: not any(game.send("missions")["done"]["Walk"] for game in games), pilot)
    with safety_bubble(games, 100):
        boards(games, "Grasshopper")
        top = flies(pilot, "up", 5, seconds=120)["height"]
        ticked(games, "Hop", "LaunchTogether", "High")
        lands(pilot, "fall")
        ticked(games, "Hop", "ComeHome")
        print(f"     Grasshopper was {top / 1000:.1f} km high", flush=True)
        if top < 6000:
            raise AssertionError(f"only {top} m high")

        recovers(games)
        boards(games, "Skylark")
        flies(pilot, "up", 80, seconds=300)
        ticked(games, "Space", "VeryHigh", "SpaceTogether")
        lands(pilot, "fall")
        ticked(games, "Space", "ComeHome")
        recovers(games)
    if (then := friend.send("missions")["next"]) != "Walk":
        raise AssertionError(f"the next mission is {then}")


def first_mistakes(games):
    """What a beginner does wrong with the first ships: in the Skylark the engine burns until the tank is empty, and nobody turns the heat shield down."""
    pilot, _ = games
    launch(pilot, ready("Grasshopper"), "LaunchPad", 2)
    flies(pilot, "up", 5, seconds=120)
    lands(pilot, "fall", "handsoff")
    launch(pilot, ready("Skylark"), "LaunchPad", 2)
    state = flies(pilot, "up", 80, "burnsall", seconds=900)
    print(f"     {state['height'] / 1000:.0f} km high", flush=True)
    pilot.send("autopilot", "fall", "handsoff")
    time.sleep(5)
    warps_to_the_air([pilot])
    state = flown(pilot, ["fall"], 900)
    if state["touchedAt"] > SOFT or len(state["crew"]) != 2:
        raise AssertionError(f"touched down with {state['touchedAt']} m/s, aboard are {state['crew']}")


def first_orbit(games):
    """With both aboard the Swift reaches an orbit, one goes outside and in again, and they come home with the fuel that is left."""
    pilot, friend = games
    forget_missions(games)
    with safety_bubble(games, 100):
        ship = boards(games, "Swift")
        left = flies(pilot, "orbit", 80, seconds=TO_ORBIT)["left"]
        ticked(games, "Orbit", "OrbitTogether")
        own = friend.send("aboard")["own"]
        friend.send("eva", own)
        wait("B is outside", 30, lambda: active(friend)["type"] == "EVA" and not active(friend)["packed"], friend)
        ticked(agency_of(games, friend), "SpaceWalk", "GoOutside")
        friend.send("tohatch", ship)
        friend.send("board", ship)
        wait("B is aboard again", 30, lambda: active(friend)["id"] == ship and friend.send("aboard")["own"] == own, friend)
        ticked(agency_of(games, friend), "SpaceWalk", "GetIn")
        pilot.send("autopilot", "home", 30)
        wait("the ship falls", 300, lambda: pilot.send("flown")["task"] != "Slow", pilot)
        time.sleep(5)
        warps_to_the_air(games)
        state = flown(pilot, ["home"], 900)
        if state["touchedAt"] > SOFT or len(state["crew"]) != 2:
            raise AssertionError(f"touched down with {state['touchedAt']} m/s, aboard are {state['crew']}")
        ticked(games, "Orbit", "ComeHome")
        ticked(agency_of(games, friend), "SpaceWalk", "ComeHome")
        if left < 200:
            raise AssertionError(f"only {left} m/s are left in the orbit")


def ready_cubes(games):
    """What KSP thinks is in the wind, for two ready ships and one of its own with the same booster."""
    pilot, _ = games
    for craft in (ready("Stork"), ready("Swift"), "VAB/Science Jr.craft"):
        launch(pilot, craft, "LaunchPad", 1)
        time.sleep(3)
        print(f"     {craft}")
        for line in dict.fromkeys(f"       {c['part']} ({c['model']}, {c['cubes']}): {c['area']} in the wind {c['inWind']} {c['nodes']}" for c in pilot.send("cubes")):
            print(line, flush=True)


def ready_fall(games, ship="Skylark"):
    """What comes home of a ready ship falls from 12 km, with the button for the parachute pressed late and then early. Its name carries the ship: ready_fall-Crane."""
    pilot, _ = games
    for press in (3, 10):
        launch(pilot, ready(ship), "LaunchPad", 2)
        parts = active(pilot)["parts"]
        pilot.send("raise", 12000)
        pilot.send("autopilot", "dropto", 1)
        wait("only the last stage is left", 5, lambda: active(pilot)["parts"] < parts, pilot)
        parts = active(pilot)["parts"]
        pilot.send("autopilot", "fall", press)
        wait("the parachute slows the ship down", 300, lambda: pilot.send("flown")["slowAt"] or not pilot.send("flown")["parts"], pilot)
        state = pilot.send("flown") if press == 3 else flown(pilot, ["fall"], 900)
        print(f"     {ship}, pressed at {press} km: slow {state['slowAt']} m above the ground, touched down with {state['touchedAt']} m/s, at most {state['maxG']} g", flush=True)
        for line in state["log"] if press == 3 else []:
            print(f"       {line}", flush=True)
        if state["parts"] < parts or not state["slowAt"] or state["slowAt"] < 200 or press == 10 and state["touchedAt"] > SOFT:
            raise AssertionError(f"not a safe landing: {state}")


def ready_hop(games):
    """The Grasshopper flies up, and the parachute is pressed late, at 3 km."""
    pilot, _ = games
    launch(pilot, ready("Grasshopper"), "LaunchPad", 2)
    print(f"     {flies(pilot, 'up', 5, seconds=120)['height'] / 1000:.1f} km high", flush=True)
    state = lands(pilot, "fall", 3)
    print(f"     slow {state['slowAt']} m above the ground, touched down with {state['touchedAt']} m/s", flush=True)
    if state["slowAt"] < 200:
        raise AssertionError("too low for a beginner")


def ready_try(games, ship="Swift"):
    """One ready ship flies to an orbit and, when it has a parachute, home again. Its name carries the ship: ready_try-Stork."""
    pilot, _ = games
    launch(pilot, ready(ship), "LaunchPad", 1 if ship == "Nest" else 2)
    state = flies(pilot, "orbit", 100 if ship == "Nest" else 80, seconds=TO_ORBIT)
    print(f"     {ship} is {state['situation']}: Ap {state['ap'] / 1000:.0f} km, Pe {state['pe'] / 1000:.0f} km, {state['left']:.0f} m/s left", flush=True)
    if state["pe"] < 70000:
        raise AssertionError(f"no orbit: {state}")
    if ship == "Nest":
        return
    pilot.send("autopilot", "home", 30)
    wait("the ship falls", 300, lambda: pilot.send("flown")["task"] != "Slow", pilot)
    time.sleep(5)
    warps_to_the_air([pilot])
    state = flown(pilot, ["home"], 900)
    if state["touchedAt"] > SOFT or len(state["crew"]) != 2:
        raise AssertionError(f"touched down with {state['touchedAt']} m/s, aboard are {state['crew']}")


def lifts(games, ships):
    """A flies the ships to an orbit, one after the other, and each keeps the fuel for the rest of its mission: to meet another ship, to the Mun, to land there.
    B stands on the runway, sees each start and fly out of sight, and stays on the server when the engines of the upper stages start."""
    pilot, watcher = games
    needs = {"Gannet": 350, "Nest": 0, "Stork": 1450, "Crane": 2610}
    launch(watcher, "VAB/Jumping Flea.craft", "Runway")
    wrong = []
    for ship in ships:
        launch(pilot, ready(ship), "LaunchPad", 1)
        try:
            state = flies(pilot, "orbit", 100 if ship == "Nest" else 80, seconds=TO_ORBIT)
            print(f"     {ship} is {state['situation']}: Ap {state['ap'] / 1000:.0f} km, Pe {state['pe'] / 1000:.0f} km, {state['left']:.0f} m/s left, needs {needs[ship]}", flush=True)
            if state["pe"] < 70000 or state["left"] < max(100, needs[ship] * 1.2):
                wrong.append(f"{ship}: {state}")
        except (AssertionError, TimeoutError) as error:
            wrong.append(f"{ship}: {error}")
        if (there := watcher.send("status"))["lmp"] != "Running" or there["scene"] != "FLIGHT":
            raise AssertionError(f"{watcher.name} was thrown out: {there}; {wrong}")
    if wrong:
        raise AssertionError("; ".join(wrong))


def ready_lift(games):
    """The ships for an orbit around Kerbin, see lifts."""
    lifts(games, ("Gannet", "Nest"))


def ready_lift_far(games):
    """The ships for the Mun, see lifts."""
    lifts(games, ("Stork", "Crane"))


def first_station(games):
    """Two Gannets dock, a kerbal changes over, and both come home. Then one docks to the Nest. The last stages, because the ships are put into the orbit."""
    pilot, friend = games
    forget_missions(games)

    def into_orbit(ship, stage, crew):
        for game, name, lowest in zip(games, (ship, "Gannet"), (stage, 2)):
            launch(game, ready(name), "LaunchPad", crew if game is pilot else 1)
            game.send("orbit", 120)
            wait(f"{name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING" and not active(game)["packed"], game)
            drops_to(game, lowest)
        rendezvous(*games)

    def docks(target):
        print(f"     before: {friend.send('portgap', target)}", flush=True)
        try:
            dock(friend, target)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {friend.send('portgap', target)}") from None

    into_orbit("Gannet", 2, 1)
    ships = {game.name: active(game)["id"] for game in games}
    ticked(games, "Docking", "TwoShips")
    docks(active(pilot)["id"])
    ticked(games, "Docking", "Dock")
    flier = next(game for game in games if not game.send("status")["spectating"])
    own = flier.send("aboard")["own"]
    flier.send("transfer", own)
    ticked(games, "Docking", "ChangeShip")
    flier.send("transfer", own)
    time.sleep(3)

    def who_is_where():
        return {game.name: (game.send("aboard")["own"], active(game)["id"], {v["id"]: v["crew"] for v in vessels(game).values() if v["type"] != "Debris"}) for game in games}

    print(f"     before undocking: {who_is_where()}", flush=True)
    known, docked = set(vessels(flier)), active(flier)["id"]
    flier.send("undock")
    wait("both see the ship that undocked", 30, lambda: all(len(set(vessels(game)) - known) == 1 for game in games))
    here = active(flier)["id"]
    other, = ({docked} | set(vessels(flier)) - known) - {here}
    # The friend follows the own kerbal only when the ships are 20 m apart.
    flier.send("retreat", other, 60)
    try:
        wait("everybody is in the own ship", 30, lambda: {active(game)["id"] for game in games} == {here, other})
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {who_is_where()}, ships were {ships}") from None
    time.sleep(3)
    flier.send("fall")
    lands(flier, "fall")
    ticked(agency_of(games, flier), "Docking", "ComeHome")

    into_orbit("Nest", 1, 1)
    ticked(agency_of(games, pilot), "Station", "StationInOrbit")
    docks(active(pilot)["id"])
    ticked(games, "Station", "DockToStation", "StationTogether")
    station = active(pilot)
    print(f"     the station is a {station['type']} with {station['parts']} parts, aboard are {station['crew']}", flush=True)


def first_mun(games):
    """Both fly around the Mun in the Stork and come home as fast as a ship from there. Put into the orbits by the harness; ready_lift shows the fuel."""
    pilot, _ = games
    forget_missions(games)
    with safety_bubble(games, 100):
        boards(games, "Stork")
        pilot.send("orbitmun", 30)
        wait("the ship is at the Mun", 60, lambda: pilot.send("flown")["body"] == "Mun" and not active(pilot)["packed"], pilot)
        ticked(games, "Mun", "MunTogether", "OrbitMun")
        drops_to(pilot, 2)
        pilot.send("frommun", 35)
        wait("the ship is back", 60, lambda: pilot.send("flown")["body"] == "Kerbin" and not active(pilot)["packed"], pilot)
        lands(pilot, "fall", seconds=900)
        ticked(games, "Mun", "ComeHome")


def first_mun_by_map(games):
    """The whole way of the mission "Around the Mun" as its page says, in one flight of the Stork: the launch, an orbit, a maneuver to the Mun, braking there,
    a maneuver home, and the landing. Nothing is put anywhere by the harness."""
    pilot, friend = games
    forget_missions(games)

    def maneuver(body, pe, least, most):
        plan = pilot.send("planway", body, pe, least, most)
        print(f"     planned: {plan}", flush=True)
        if abs(plan["pe"] - pe) > 5:
            raise AssertionError(f"no maneuver leads {pe} km past {body}")
        warps_to(games, plan["at"] - 90)
        flies(pilot, "maneuver", seconds=600)

    def comes_to(body):
        leaves = pilot.send("flown")["leavesAt"]
        if leaves is None:
            raise AssertionError(f"the way does not lead to {body}: {pilot.send('flown')}")
        warps_to(games, leaves)
        wait(f"the ship is near {body}", 120, lambda: pilot.send("flown")["body"] == body and not active(pilot)["packed"], pilot)

    with safety_bubble(games, 100):
        boards(games, "Stork")
        flies(pilot, "orbit", 80, seconds=TO_ORBIT)
        maneuver("Mun", 30, 780, 940)
        comes_to("Mun")
        ticked(games, "Mun", "MunTogether")
        makes_experiments(pilot, 1)
        print(f"     Pe at the Mun is {pilot.send('flown')['pe'] / 1000:.0f} km", flush=True)
        warps_to(games, pilot.send("flown")["lowAt"] - 120)
        flies(pilot, "capture", 100, seconds=900)
        ticked(games, "Mun", "OrbitMun")
        makes_experiments(pilot, 2)
        maneuver("Kerbin", 35, 180, 420)
        comes_to("Kerbin")
        left = pilot.send("flown")
        print(f"     Pe at Kerbin is {left['pe'] / 1000:.0f} km, and {left['left']:.0f} m/s are left", flush=True)
        warps_to_the_air(games)
        lands(pilot, "fall", seconds=1200)
        ticked(games, "Mun", "ComeHome")


def first_mun_landing(games):
    """The Crane lands on the Mun from a low orbit with the engine, one walks and plants a flag, it starts again with what is left in the tank, and the pod
    comes home as fast as from there."""
    pilot, friend = games
    forget_missions(games)
    with safety_bubble(games, 100):
        ship = boards(games, "Crane")
        pilot.send("orbitmun", 12)
        wait("the ship is at the Mun", 60, lambda: pilot.send("flown")["body"] == "Mun" and not active(pilot)["packed"], pilot)
        drops_to(pilot, 2)
        time.sleep(3)
        before = pilot.send("flown")["left"]
        state = flies(pilot, "land", seconds=900)
        time.sleep(5)
        now = pilot.send("flown")
        if state["touchedAt"] > 5 or now["upright"] < 0.95 or now["situation"] != "LANDED":
            raise AssertionError(f"the lander does not stand: {now}, touched with {state['touchedAt']} m/s")
        ticked(games, "MunLanding", "LandOnMunTogether")
        own = friend.send("aboard")["own"]
        friend.send("eva", own)
        wait("B is outside", 30, lambda: active(friend)["type"] == "EVA" and not active(friend)["packed"], friend)
        walker = active(friend)["id"]
        stand_up(friend, walker, 8)
        ticked(agency_of(games, friend), "MunLanding", "WalkOnMun")
        if any("GoOutside" in game.send("missions")["done"]["SpaceWalk"] for game in games):
            raise AssertionError("a walk on the Mun counts as one in space")
        friend.send("mission", "plantflag")
        wait("B gives the flag its name", 60, lambda: friend.send("mission", "nameflag"), friend)
        ticked(agency_of(games, friend), "MunLanding", "FlagOnMun")
        friend.send("tohatch", ship)
        friend.send("board", ship)
        wait("B is aboard again", 30, lambda: active(friend)["id"] == ship and friend.send("aboard")["own"] == own, friend)
        left = flies(pilot, "orbit", 15, seconds=TO_ORBIT)["left"]
        print(f"     the lander had {before:.0f} m/s in the low orbit, and has {left:.0f} after landing and starting. The way home takes 310", flush=True)
        if left < 400:
            raise AssertionError(f"only {left} m/s are left for the way home")
        pilot.send("frommun", 35)
        wait("the ship is back", 60, lambda: pilot.send("flown")["body"] == "Kerbin" and not active(pilot)["packed"], pilot)
        lands(pilot, "fall", seconds=900)
        ticked(games, "MunLanding", "ComeHome")


def first_walk(games):
    """Both walk around at the space center and drive a rover together, and the first mission is done."""
    forget_missions(games)
    with safety_bubble(games, 100):
        ride_in_a_rover(*games)
        ticked(games, "Walk", "BothOnFoot", "DriveTogether")


def reports_from_foot(game):
    """The kerbal makes an EVA report where it stands, and the player keeps it. Answers the place and the science that it brought."""
    had = game.send("reports")
    game.send("evareport")
    wait("the report is there", 10, lambda: game.send("reports")["asks"], game)
    time.sleep(2)
    if game.send("reports")["science"] != had["science"]:
        raise AssertionError("the report counts before the player has kept it")
    game.send("keepreport")
    time.sleep(3)
    now = game.send("reports")
    if now["carries"] or not now["canReport"]:
        raise AssertionError(f"{game.name} cannot go on: {now}")
    return had["place"], round(now["science"] - had["science"], 2)


def first_science(games):
    """In a career both walk from building to building and report what they see. Each report counts at once and for both, until there is enough science for the
    first ready ship. A place where one of them was brings the other one nothing, also after a change of the scene. Needs --preset sharedbase."""
    walker, friend = games
    forget_missions(games)
    walk_from_space_center(games)

    def reports_at(game, building):
        if building:
            go_to_door(game, building)
            time.sleep(1)
        else:
            stand_up(game, active(game)["id"], 0)
        place, brought = reports_from_foot(game)
        wait("both have the science", 10, lambda: len({other.send("reports")["science"] for other in games}) == 1)
        time.sleep(3)
        counts = {other.send("missions")["science"]["Walk"] for other in games}
        print(f"     {game.name} at {place}: +{brought}, {' and '.join(counts)}", flush=True)
        if len(counts) != 1:
            raise AssertionError("the page does not show the same to both")
        return brought

    *buildings, last = [None, *OPENS_WINDOW, *SCENES]
    for number, building in enumerate(buildings):
        if not reports_at(games[number % 2], building):
            raise AssertionError(f"{building} brings nothing")
    # KSP makes a new list of the experiments in every scene, and the news of the other player has to get into that one.
    to_space_center(friend)
    friend.send("walk")
    friend.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    if not reports_at(walker, last):
        raise AssertionError(f"{last} brings nothing")
    ticked(games, "Walk", "Science")
    go_to_door(friend, last)
    time.sleep(1)
    place, brought = reports_from_foot(friend)
    if brought:
        raise AssertionError(f"{place} brings {brought} for {friend.name} once more")
    # It is really enough: one of them researches what the first ship needs, and then nothing is missing for either of them.
    print(f"     {walker.send('missions')['missing']['Grasshopper']}", flush=True)
    go_in(walker, "Research")
    is_inside(walker, "Research")
    print(f"     {walker.name} researches {walker.send('studyfor', 'earned', 'Decoupler.1', 'parachuteRadial')}, and {walker.send('careerofall')['science']} science is left", flush=True)
    walker.send("leavebuilding")
    for player in games:
        wait(f"{player.name} can take the first ship", 20, lambda: player.send("missions")["missing"]["Grasshopper"] is None, player)
        wait("what was spent counts for the next ship too", 10, lambda: player.send("missions")["science"]["Hop"] == "21.2 of 45", player)


def makes_experiments(game, key):
    """The player presses one of the number keys and keeps every report."""
    game.send("presskey", key)
    wait(f"the reports of the key {key}", 15, lambda: game.send("reports")["pages"], game)
    time.sleep(2)
    now = game.send("reports")
    game.send("keepreport")
    print(f"     key {key} at {now['where']}: {now['pages']} reports", flush=True)


def first_career(games, mission="Hop"):
    """What a flight of a first mission brings in a young career when both do as the page says, and nothing else. Its name carries the mission: first_career-Space.
    Needs --preset sharedbase."""
    pilot, friend = games
    ship, *_ = {"Hop": ("Grasshopper", 25), "Space": ("Skylark", 63), "Orbit": ("Swift", 45)}[mission]
    before = pilot.send("reports")["science"]
    with safety_bubble(games, 100):
        boards(games, ship)
        if mission == "Hop":
            flies(pilot, "up", 5, seconds=120)
            makes_experiments(pilot, 1)
        elif mission == "Space":
            pilot.send("autopilot", "up", 80)
            wait("the ship is 25 km high", 300, lambda: pilot.send("flown")["height"] > 25000, pilot)
            makes_experiments(pilot, 1)
            flown(pilot, ["up"], 300)
            makes_experiments(pilot, 2)
        else:
            flies(pilot, "orbit", 80, seconds=TO_ORBIT)
            flies(pilot, "raise", 260, seconds=300)
            warps_to(games, pilot.send("flown")["topAt"])
            wait("the ship is 250 km high", 120, lambda: pilot.send("flown")["height"] > 251000, pilot)
            makes_experiments(pilot, 1)
        aloft = pilot.send("reports")["science"]
        if mission == "Orbit":
            pilot.send("autopilot", "home", 30)
            wait("the ship falls", 300, lambda: pilot.send("flown")["task"] != "Slow", pilot)
            time.sleep(5)
            warps_to_the_air(games)
            state = flown(pilot, ["home"], 900)
            if state["touchedAt"] > SOFT:
                raise AssertionError(f"touched down with {state['touchedAt']} m/s")
        else:
            lands(pilot, "fall")
        if mission != "Space":
            makes_experiments(pilot, 2)
        time.sleep(3)
        pilot.send("recover")
        pilot.until("space center", 90, in_space_center)
        to_space_center(friend)
        time.sleep(10)
        after = pilot.send("reports")
        print(f"     {before} science before, {aloft - before:.1f} from milestones on the way up, {after['science'] - before:.1f} in all", flush=True)
        for subject in after["subjects"]:
            print(f"       {subject}", flush=True)


def mission_pages(games):
    """The page of the missions in both languages, each mission opened, in a young career. Needs --screenshots B --preset sharedbase."""
    first, second = games
    forget_missions(games)
    first.send("mission", "set", "Hop", 0, "true")
    ticked(games, "Hop", "LaunchTogether")
    for ship, missing in second.send("missions")["missing"].items():
        print(f"     {ship}: {missing}")
    for mission in second.send("missions")["steps"]:
        print(f"     {mission}: {' | '.join(second.send('mission', 'how', mission))}", flush=True)
        second.send("mission", "open", mission)
        in_both_languages(second, f"mission_{mission.lower()}", "Logbook.LogbookWindow", close=False)
    second.send("openwindow", "Logbook.LogbookWindow", "false")
    second.send("language", "load", "English")
    forget_missions(games)


def fly_along_apart(games):
    """Two agencies: B can watch the flight of A as from the tracking station, but is no kerbal, gets no invitation, and changes nothing aboard. Needs
    --preset bases."""
    pilot, friend = games
    with safety_bubble(games, 100):
        to_space_center(friend)
        in_the_vab(pilot)
        time.sleep(3)
        if friend.send("rides")["flights"] or pilot.send("rides")["canInvite"]:
            raise AssertionError(f"rivals can invite each other: {friend.send('rides')}, {pilot.send('rides')}")
        launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")  # a new agency has not researched more
        ship, crew = active(pilot)["id"], active(pilot)["crew"]
        joins(friend, pilot, ship)
        arrives_aboard(friend, ship)
        reads(friend, "You only watch")
        time.sleep(7)
        for game in games:
            if active(game)["crew"] != crew:
                raise AssertionError(f"the crew was {crew} and is {active(game)['crew']} for {game.name}")
        if (own := friend.send("aboard")["own"]) or pilot.send("rides")["questions"]:
            raise AssertionError(f"{friend.name} is {own}, and {pilot.name} is asked {pilot.send('rides')['questions']}")
        leaves_ship(friend)

        restart_server(games, AgencyHideCraft="true")
        try:
            launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
            seen = []
            for place in ("overview", "VAB"):
                if place == "VAB":
                    in_the_vab(friend)
                for _ in range(5):
                    time.sleep(1)
                    seen.append((place, friend.send("rides")["flights"]))
            if any(flights for _, flights in seen):
                raise AssertionError(f"{friend.name} sees a hidden flight: {seen}")
            print("     a hidden flight has no button, in the overview and in the VAB", flush=True)
        finally:
            restart_server(games, AgencyHideCraft="false")


@players(3)
def three_fly_along(games):
    """Two friends press the button at the same moment. One kerbal without a player is aboard, and one more seat is free: each gets one of them. Then
    there is no seat for a third one, who only watches while the others launch."""
    pilot, *friends = games
    with safety_bubble(games, 100):
        launch(pilot, SHIP, "LaunchPad", 2)
        ship = active(pilot)["id"]
        for friend in friends:
            to_space_center(friend)
        for friend in friends:
            rides_until(friend, "can fly along", 30, lambda s: s["flights"].get(f"Player{pilot.name}") == ship)
        for friend in friends:
            friend.send("flyalong", "join", f"Player{pilot.name}")
        for friend in friends:
            arrives_aboard(friend, ship)
        everybody_aboard(games, ship, 3)
        for friend in friends:
            leaves_ship(friend)
        kerbals_are(games, active(pilot)["crew"])
        if len(active(pilot)["crew"]) != 2:
            raise AssertionError(f"one of three came for the flight only: {active(pilot)['crew']}")


def picture(game, label, window, close=True, keep=True, **choices):
    """One window of LMP by itself in the language that is loaded, with the static fields of its class set before. Returns the texts that
    have no room."""
    for field, value in choices.items():
        game.send("language", "choose", window, field, value)
    if close:
        game.send("openwindow", window, "true")
    time.sleep(1)
    source = game.harness / f"{game.name}_{label}.jpg"
    game.send("language", "picture", source.stem, window, timeout=180)
    wait(f"{game.name} picture", 180, lambda: source.exists() and source.stat().st_size > 0, game)
    time.sleep(0.5)
    if keep:
        shutil.copy2(source, game.run_dir)
    if close:
        game.send("openwindow", window, "false")
    looked = game.send("language", "cutoff")
    if looked["texts"] < 3:
        raise AssertionError(f"looked only at {looked['texts']} texts of {window}")
    return looked["cutOff"]


def in_both_languages(game, label, window, hurry=False, **choices):
    """Only what English has no room for either may be cut off in Danish. A question that ends after 30 s is only looked at in Danish."""
    if game.headless:
        return
    game.send("language", "load", "English")
    english = [] if hurry else picture(game, f"{label}_english", window, keep=False, **choices)
    game.send("language", "load", "Danish")
    danish = picture(game, label, window, **choices)
    print(f"     {label}: no room for {danish} (English: {english})", flush=True)
    if len(danish) > len(english):
        raise AssertionError(f"{label} has no room for {danish}")


def languages(games):
    """A language without the texts of this fork shows them in English, and so does one whose file is broken. LMP writes no file for them."""
    game = games[0]
    folder = game.install / "GameData/LunaMultiplayer/Localization"

    def text(kind, name):
        return game.send("language", "text", kind, name)

    seen = {}
    before = sorted(folder.rglob("*"))
    broken = folder / "German/ServerListWindowText.xml"
    kept = broken.read_bytes()
    try:
        for language in ("Danish", "German", "Danish", "broken German", "English"):
            if language.startswith("broken"):
                broken.write_text("<ServerListWindowText><Players>Spieler")
            game.send("language", "load", language.split()[-1])
            seen[language] = [text("StatusWindowText", "BuildTogether"), text("OptionsWindowText", "VerboseDiagnostics"), text("ServerListWindowText", "Players")]
    finally:
        broken.write_bytes(kept)
        game.send("language", "load", "English")
    print(f"     {json.dumps(seen, ensure_ascii=False)}")
    ours = ["Build together", "Verbose diagnostics"]
    if seen != {"Danish": ["Byg sammen", "Udførlig log til fejlsøgning", "Spillere"], "German": [*ours, "Spieleranzahl"], "broken German": [*ours, "Players"],
                "English": [*ours, "Players"]}:
        raise AssertionError("not the expected language")
    if sorted(folder.rglob("*")) != before:
        raise AssertionError(f"LMP wrote files: {set(folder.rglob('*')) ^ set(before)}")


# The buttons and labels of a fixed width: class, name, whether it is a label, pixels
NARROW = [("AgencyWindowText", name, 0, width) for name, width in (("Kick", 60), ("TransferOwnership", 80), ("Approve", 80), ("Reject", 80), ("Rename", 80),
                                                                    ("RequestToJoin", 140), ("Remove", 68))] + \
         [("AgencyWindowText", name, 1, width) for name, width in (("Amount", 60), ("Red", 50), ("Green", 50), ("Blue", 50), ("Search", 48), ("FindAgency", 88))] + \
         [("AdminWindowText", name, 0, width) for name, width in (("MoveHere", 100), ("SetOwner", 100), ("Refresh", 70), ("Unassign", 80))] + \
         [("AdminWindowText", name, 1, 60) for name in ("Funds", "Science", "Reputation", "TechId", "Contract")] + \
         [("ToolingText", "Quantity", 1, 62), ("TradeText", "Units", 1, 48), ("TradeText", "Funds", 1, 48), ("TradeText", "Science", 1, 58), ("VoiceText", "Mute", 0, 70)]


def danish(games):
    """The windows of LMP at the space center in Danish and English, with a picture of each. Needs --screenshots B --preset sharedbase."""
    first, second = games
    languages(games)
    restart_server(games, AdminPassword="test", AgencyTooling="true")
    first.send("goal", "Add", "Land on the Mun")
    second.send("voice", "on")
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    first.send("marker", "own", "Launch pad", "false")
    time.sleep(2)
    if not second.headless:
        second.send("language", "load", "Danish")
        widths = {(kind, name): (round(second.send("language", "width", kind, name)[style]), room) for kind, name, style, room in NARROW}
        print(f"     wider than their place: { {name: w for name, w in widths.items() if w[0] > w[1]} }")
        if any(width > room for width, room in widths.values()):
            raise AssertionError(f"no room: {widths}")
    second.send("window", True)
    in_both_languages(second, "status", "Status.StatusWindow", close=False)
    for label, window, choices in (
            ("markers", "Markers.MarkersWindow", {}), ("mission", "MissionControl.MissionControlWindow", {}), ("logbook", "Logbook.LogbookWindow", {}),
            ("voice", "Voice.VoiceWindow", {}), ("chat", "Chat.ChatWindow", {}), ("welcome", "Welcome.WelcomeWindow", {}),
            ("options", "Options.OptionsWindow", {"_showGeneralSettings": "true"}),
            ("options_agency", "Options.OptionsWindow", {"_showGeneralSettings": "false", "_showAgencyDisplaySettings": "true"}),
            ("options_host", "Options.OptionsWindow", {"_showAgencyDisplaySettings": "false", "_showHostSettings": "true"}),
            ("admin_agencies", "Admin.AdminWindow", {"_adminTab": 1}), ("admin_sites", "Admin.AdminWindow", {"_adminTab": 2}),
            *((f"agency_{name}", "Agency.AgencyWindow", {"_tab": tab}) for tab, name in enumerate(("mine", "browse", "create", "leaderboard"))),
            ("agency_designs", "Agency.AgencyWindow", {"_tab": 8})):
        in_both_languages(second, label, window, **choices)
    second.send("language", "load", "English")


def danish_together(games):
    """The same for what the players do together: on foot, warp, going back, in the VAB and aboard, and for the main menu. Needs
    --screenshots B --preset sharedbase."""
    first, second = games
    restart_server(games, AgencyTooling="true")
    if not second.headless:
        second.send("language", "font")
    second.send("window", True)
    second.send("walk")
    second.until("walks around", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    in_both_languages(second, "status_on_foot", "Status.StatusWindow", close=False)
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
    second.send("language", "load", "Danish")
    second.send("language", "say", "AboardText", "YouAreNavigator")
    second.send("look", active(second)["id"], 30)
    second.shot("message", whole_screen=True)

    def ask_to_warp():
        first.send("rate", 4)
        wait("B is asked to warp", 10, lambda: second.send("clock")["state"] == "Proposed", second)

    ask_to_warp()
    in_both_languages(second, "warp_question", "WarpTogether.WarpTogetherWindow", hurry=True, close=False)
    if second.send("clock")["state"] != "Proposed":  # the picture took too long
        ask_to_warp()
    second.send("rate", 1)
    wait("both warp", 10, lambda: second.send("clock")["state"] == "Warping", second)
    in_both_languages(second, "warp", "WarpTogether.WarpTogetherWindow", close=False)
    second.send("rate", 0)
    wait("the warp ends", 20, lambda: second.send("clock")["rate"] == 1, second)
    save_together(first, games)
    time.sleep(3)
    first.send("hold", "QUICKLOAD", 1.5)
    wait("B is asked to go back", 10, lambda: second.send("goback")["missing"] == [f"Player{second.name}"], second)
    in_both_languages(second, "go_back", "GoBack.GoBackWindow", hurry=True, close=False)
    if second.send("goback")["missing"]:
        second.send("goback", "Decline")

    for game in games:
        in_the_vab(game)
    first.send("partnew", "mk1pod.v2")
    second.send("partnew", "mk1pod.v2")
    time.sleep(2)
    click(first, "Build together", "shareopen")
    wait("B hears of it", 10, lambda: second.send("craft")["shared"], second)
    in_both_languages(second, "status_editor", "Status.StatusWindow", close=False)
    in_both_languages(second, "tooling", "Agency.ToolingEditorWindow", close=False)

    restart_server(games, AgencyTooling="false")  # the station would have to be paid
    station_with_both((second, first), crew=2)
    in_both_languages(second, "status_pilot", "Status.StatusWindow", close=False)
    first.send("control", "ask")
    wait("B is asked for the controls", 10, lambda: second.send("control", "questions"), second)
    second.shot("controls", whole_screen=True)
    second.send("disconnect")
    main_menu(second)
    in_both_languages(second, "connection", "Connection.ConnectionWindow", close=False)
    second.send("language", "choose", "Hosting.HostDrawer", "_open", "true")
    in_both_languages(second, "host", "Connection.ConnectionWindow", close=False)
    second.send("language", "choose", "Hosting.HostDrawer", "_open", "false")
    second.send("update", "offer")
    in_both_languages(second, "update", "Update.UpdateWindow")
    second.send("language", "load", "English")


def danish_agencies(games):
    """The same for the windows that only matter with several agencies. Needs --screenshots B --preset bases."""
    first, second = games
    restart_server(games, AgencyTooling="true", AgencyCommNetPerAgency="true", AgencyCommNetOptIn="true", AgencyHideCraft="true",
                   AgencyLaunchSitesPerAgency="true", AgencyClaimLaunchSites="true")
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
    window, own = "Agency.AgencyWindow", active(second)["id"]
    to_space_center(second)
    second.send("window", True)
    for label, choices in (("mine", {"_tab": 0}), ("browse", {"_tab": 1}), ("vessels", {"_tab": 4, "_selectedVessel": own}), ("commnet", {"_tab": 5}),
                           ("offers", {"_tab": 6}), ("offer", {"tradeTab": 1}), ("received", {"tradeTab": 2}),
                           ("visibility", {"_tab": 7}), ("visibility_craft", {"visibilityMode": 1, "visibilityCraft": own})):
        in_both_languages(second, f"agency_{label}", window, **choices)
    second.send("language", "load", "English")


SECRETS = {"[LMP]: Connecting to 84.23.7.11 port 8800": "84.23.7.11", r"Load C:\Users\Anna Hansen\KSP\x.png": "Anna Hansen",
           "Login with password=hunter22": "hunter22", "POST https://discord.com/api/webhooks/1/abcDEF": "abcDEF",
           "Joining 76561198012345678": "76561198012345678"}


def reports_of(folder):
    return set(folder.glob("report *.zip"))


def session_log(game):
    """LMP's own copy of the log. KSP keeps the last 20 lines for itself."""
    return "".join(f.read_text(errors="replace") for f in (game.install / "Logs/LMP").glob("session*.log"))


def report_state(game, what, timeout, condition):
    wait(f"{game.name}: {what}", timeout, lambda: condition(game.send("report", "state")), game)
    return game.send("report", "state")


def read_report(path, run_dir, label):
    """The cover of a report, its parts by name and what tools/report.py says about it"""
    sys.path.insert(0, str(REPO / "tools"))
    import report
    (run_dir / "reports").mkdir(exist_ok=True)  # too large for remote.py
    shutil.copy2(path, run_dir / "reports" / f"{label}.zip")
    cover, parts, timeline = report.open_report(path)
    overview = "\n".join(report.overview(cover, parts, timeline))
    (run_dir / f"{label}.txt").write_text(overview)
    print(f"     {label}: {path.stat().st_size >> 10} KB, " + ", ".join(f"{p.name} {len(p.files)} files" for p in parts), flush=True)
    return cover, {p.name: p for p in parts}, timeline, overview


def expect_no_secrets(games, parts):
    """Also not the names by which the server knows the players"""
    for part in parts.values():
        for name in part.files:
            found = [secret for secret in [*SECRETS.values(), *(f"gametest-Player{g.name}" for g in games)] if secret in part.text(name)]
            if found and not name.endswith(".jpg"):
                raise AssertionError(f"{name} of {part.name} contains {found}")


def make_report(asker, text, seconds_to_draw=10, meanwhile=lambda: None):
    before = reports_of(asker.install / "LunaMultiplayer-reports")
    asker.send("report", "press")
    report_state(asker, "the window asks what went wrong", seconds_to_draw, lambda s: s["window"] and s["step"] == "Asking")
    asker.send("report", "make", text)
    meanwhile()
    state = report_state(asker, "the report is ready or refused", 120, lambda s: s["step"] != "Collecting")
    new = reports_of(asker.install / "LunaMultiplayer-reports") - before
    return state, new.pop() if new else None


def report(games):
    """A presses F8 and gets one file with the logs of both games and of the server from this moment, without secrets, in the right order, and neither game
    stands still. A second report at once is refused. Who switches the sharing off adds nothing, also while the log is being sent. With hidden craft the
    logs of the others stay on the server. Who joins and does not want chat in reports keeps it out for all. The player is told of a report also when a
    scene loads. No picture shows KSP's console."""
    asker, other = games
    in_both_languages(other, "report_question", "Report.ReportWindow")
    other.send("language", "load", "English")
    launch(asker, "VAB/Jumping Flea.craft", "LaunchPad")
    for game in games:
        game.send("report", "fill", 7)
    for game in games:
        wait(f"the log of {game.name} is full", 60, lambda: "[Filled]: done" in session_log(game), game)
        for text in SECRETS:
            game.send("report", "say", text)
    marks = [(asker, "first mark"), (other, "second mark"), (asker, "third mark")]
    for game, mark in marks:
        game.send("report", "say", mark)
        time.sleep(1)
    server.command("/say fourth mark", "Broadcasting fourth mark")
    other.send("report", "fail", "the planted fault")

    def other_is_told():
        report_state(other, "the player is told what the game adds", 10, lambda s: any(
            said.startswith(f"Player{asker.name} makes a report of a problem. Your game adds") for said in s["said"]))

    asker.send("report", "state")
    started = time.time()
    state, path = make_report(asker, "The rocket is gone", meanwhile=other_is_told)
    frames = state["longestFrame"], other.send("report", "state")["longestFrame"]
    print(f"     ready after {time.time() - started:.1f} s, longest frame {frames[0]:.2f} s and {frames[1]:.2f} s", flush=True)
    if state["step"] != "Ready" or state["missing"] or max(frames) > 0.5:
        raise AssertionError(state)
    cover, parts, timeline, overview = read_report(path, asker.run_dir, "report")
    names = {g: f"game Player{g.name}" for g in games}
    if set(parts) != {"server", *names.values()} or "what went wrong: The rocket is gone" not in cover:
        raise AssertionError(cover)
    expect_no_secrets(games, parts)
    for game in games:
        part = parts[names[game]]
        for hidden in ("password=<hidden>", "Joining <Steam id 1>", r"C:\Users\<user>\KSP", "<secret address>", "Connecting to <address 1> port"):
            if hidden not in part.text("KSP.log"):
                raise AssertionError(f"no {hidden} in {part.name}")
        if not 5 << 20 < len(part.files["KSP.log"]) < 7 << 20 or "Log Initiated" not in part.text("KSP.log")[:500]:
            raise AssertionError(f"the log of {part.name} has {len(part.files['KSP.log'])} bytes")
        if not {"about.txt", "mods.txt", "settings.txt", "vessels.log"} <= set(part.files):
            raise AssertionError(f"{part.name} has {sorted(part.files)}")
    expected = {"scene": "FLIGHT", "vessel": "Jumping Flea", "connection": "Running"}
    if any(text not in parts[names[asker]].value(name) for name, text in expected.items()) or "SPACECENTER" not in parts[names[other]].value("scene"):
        raise AssertionError(f"the state is wrong: {parts[names[asker]].about}")
    order = [next((i for i, e in enumerate(timeline) if mark in e.text), None) for mark in ("first mark", "second mark", "third mark", "Broadcasting fourth mark", "the planted fault")]
    if None in order or order != sorted(order):
        raise AssertionError(f"the marks are at {order} on the time line")
    if "InvalidOperationException: the planted fault" not in overview:
        raise AssertionError("the overview does not show the exception")

    asker.send("report", "close")
    state, path = make_report(asker, "again")
    if state["step"] != "Asking" or path or not (seconds := re.search(r"in (\d+) s", state["notice"])):
        raise AssertionError(f"a second report at once: {state}")
    refused = time.time()
    asker.send("report", "close")

    other.send("report", "share", "false")
    server.command("/report the host looks", " is ready: ")
    found = max((server.data / "Reports").glob("report *.zip"), key=lambda f: f.name)
    cover, parts, _, _ = read_report(found, asker.run_dir, "report_of_host")
    if set(parts) != {"server", names[asker]} or f"the game of Player{other.name}: missing, the player does not share the log" not in cover:
        raise AssertionError(cover)
    if "This game adds nothing" not in session_log(other):
        raise AssertionError("the player who shares nothing was asked for the log")
    other.send("report", "share", "true")

    def told_after(what, text, timeout=60):
        told = report_state(other, what, timeout, lambda s: text in s["said"])
        if sum(text in line for line in told["chat"]) != 1:
            raise AssertionError(f"no line in the chat stays: {told['chat']}")

    time.sleep(20)  # until the notice of the host's report is gone
    other.send("report", "loadandtell", "told while a scene loads")
    told_after("is told when the scene is there", "told while a scene loads")
    other.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    time.sleep(20)
    other.send("report", "tell", "told just before a scene loads")
    told_after("is told", "told just before a scene loads", 10)
    other.send("scene", "SPACECENTER")
    other.until("space center", 60, in_space_center)
    told_after("is told again", "told just before a scene loads", 10)

    other.send("report", "console", "true")
    other.send("report", "press")
    if report_state(other, "the window opens at once", 60, lambda s: s["window"])["picture"]:
        raise AssertionError("the picture shows the console")
    other.send("report", "console", "false")
    other.send("report", "close")

    def turns_it_off():
        wait(f"{asker.name} sends its log", 60, lambda: session_log(asker).count("KB for the report") > sent, asker)
        asker.send("report", "share", "false")

    time.sleep(max(0, refused + int(seconds[1]) + 1 - time.time()))
    sent = session_log(asker).count("KB for the report")
    if not other.headless:
        other.send("report", "draw", "true")
    state, path = make_report(other, "without the other", 180, meanwhile=turns_it_off)
    if not other.headless:
        other.send("report", "draw", "false")
    asker.send("report", "share", "true")
    _, parts, _, _ = read_report(path, asker.run_dir, "report_declined")
    in_both_languages(other, "report_ready", "Report.ReportWindow", close=False)
    other.send("language", "load", "English")
    if set(parts) != {"server", names[other]} or state["missing"] != [f"Player{asker.name} does not share the log."]:
        raise AssertionError(state)
    if not other.headless and len(parts[names[other]].files.get("picture.jpg", b"")) < 20_000:
        raise AssertionError("no picture of the screen")
    other.send("report", "close")
    asker.send("report", "withoutchat", "true")
    restart_server(games, AgencyHideCraft="true")
    asker.send("report", "chat", "nobody else reads this")
    report_state(other, "reads the chat", 10, lambda s: any("nobody else reads this" in line for line in s["chat"]))
    state, path = make_report(asker, "Where is it?")
    _, parts, _, _ = read_report(path, asker.run_dir, "report_hidden_own")
    if set(parts) != {names[asker]} or not state["fileOnServer"]:
        raise AssertionError(f"the parts of the others are hidden: {sorted(parts)}, {state}")
    cover, parts, _, _ = read_report(server.data / "Reports" / state["fileOnServer"], asker.run_dir, "report_hidden_server")
    if set(parts) != {"server", *names.values()} or "what went wrong: Where is it?" not in cover:
        raise AssertionError(cover)
    expect_no_secrets(games, parts)
    if "[Chat]: <left out>" not in parts["server"].text("server.log"):
        raise AssertionError("the server does not know that somebody does not want chat in reports")
    # The harness writes down what it is told to say.
    if said := [f"{part.name} {f}: {line}" for part in parts.values() for f in part.files for line in part.text(f).splitlines()
                if "nobody else reads this" in line and "[Harness]" not in line]:
        raise AssertionError(f"the chat is in the report: {said}")
    asker.send("report", "withoutchat", "false")
    asker.send("report", "close")


def report_while_typing(games):
    """B writes in the chat in a flight while A makes a report, and then while a picture is taken in every frame: every letter is in the text and none reaches
    the vessel. The pictures show nothing of LMP's windows. Needs --screenshots B."""
    asker, player = games
    if player.headless:
        raise AssertionError("without graphics there is no window that gets a mouse and keys")
    chat, written = "Chat.ChatWindow", ""
    if server.printed("Report 1 of a problem"):
        time.sleep(60)  # the server does not take the next one before
    launch(player, "VAB/Jumping Flea.craft", "LaunchPad")
    player.send("window", True)
    player.send("draw", True)
    before = what_keys_change(player)
    write_in_chat(player, "", "")

    def typed(keys, meanwhile):
        nonlocal written
        player.send("report", "state")
        player.send("type_keys", keys)
        result = meanwhile()
        frames = player.send("report", "state")["pictureFramesWhileTyping"]
        wait("the keys are pressed", 300, lambda: player.send("clicked") == "done", player)
        written += keys.lower()
        text, locks = player.send("tour", "field", chat, "_chatInputText"), player.send("tour", "locks")
        print(f"     {frames} frames with a picture while B typed {len(keys)} letters", flush=True)
        if not frames:
            raise AssertionError("no picture was taken while B typed")
        if text != written or "LMP_TypingLock" not in locks or what_keys_change(player) != before:
            raise AssertionError(f"the chat has {text!r}, not {written!r}, KSP's controls have the locks {locks}, and the vessel is {what_keys_change(player)}, not {before}")
        return result

    state, path = typed("Z U " * 40, lambda: make_report(asker, "B types"))
    if state["step"] != "Ready" or state["missing"]:
        raise AssertionError(state)
    _, parts, _, _ = read_report(path, asker.run_dir, "report_typing")
    (asker.run_dir / "report_typing.jpg").write_bytes(parts[f"game Player{player.name}"].files["picture.jpg"])
    asker.send("report", "close")

    def many_pictures():
        player.send("report", "pictures", "80")
        time.sleep(1)

    typed("Z U " * 5, many_pictures)
    if not report_state(player, "all pictures are there", 60, lambda s: not s["picturesToCome"])["showsChatLines"]:
        raise AssertionError("KSP does not show the lines of the chat any more")
    player.shot("typing", whole_screen=True)
    shown = []
    for window in (chat, "Options.OptionsWindow", "MissionControl.MissionControlWindow", "Markers.MarkersWindow", "Agency.AgencyWindow"):
        player.send("openwindow", window, "true")
        player.send("tour", "move", window.split(".")[1], 200, 100)
        time.sleep(1)
        if window.split(".")[1] not in player.send("tour", "windows"):
            raise AssertionError(f"{window} is not open")
        player.send("report", "compare", window)
        on_screen, in_picture = report_state(player, "compares the pictures", 60, lambda s: s["difference"])["difference"]
        print(f"     {window}: it changes the screen by {on_screen:.4f} and the picture by {in_picture:.4f}", flush=True)
        if on_screen < 0.02 or in_picture > 0.005:
            shown.append(window)
    player.send("draw", False)
    if shown:
        raise AssertionError(f"the picture for the report shows {', '.join(shown)}")


def report_without_the_other(games):
    """The other game hangs: it still sends its log, and the report says that it hangs. Then it is killed: the report is there without it and says so. When
    KSP starts again it says that the other report has its log, and it offers a report of that session, which is made as soon as the player is back, with what the log had until the end. After a
    proper end there is no such offer. The player who asks only holds F8 down, without any window."""
    asker, other = games
    folder = asker.install / "LunaMultiplayer-reports"
    asker_part, other_part = (f"game Player{g.name}" for g in games)
    if not other.headless:
        other.send("report", "draw", "false")
    if server.printed("Report 1 of a problem"):
        time.sleep(60)  # the server does not take the next one before
    other.send("report", "say", "just before it hangs")
    other.send("hang", 40)
    time.sleep(6)
    before = reports_of(folder)
    asker.send("report", "hold")
    wait("the report is ready", 60, lambda: reports_of(folder) - before, asker)
    time.sleep(1)
    state = asker.send("report", "state")
    if state["window"] or not any("The report is ready" in said for said in state["said"]):
        raise AssertionError(f"without the window: {state}")
    _, parts, _, _ = read_report((reports_of(folder) - before).pop(), asker.run_dir, "report_hangs")
    untold = other.install / "Logs/LMP/untold.txt"
    shared = untold.read_text()
    part = parts[other_part]
    if "THE GAME STANDS STILL" not in "\n".join(part.about) or float(part.value("last frame").split()[0]) < 6 or "just before it hangs" not in part.text("KSP.log"):
        raise AssertionError(f"the part of a game that hangs: {part.about}")
    other.until("goes on", 60, lambda s: s["lmp"] in ("Running", "Disconnected"))
    if other.send("status")["lmp"] == "Disconnected":
        main_menu(other)
        join(other)

    time.sleep(60)
    if untold.exists():
        raise AssertionError("the player was told of the report, and the next start says it again")
    untold.write_text(shared)  # as if the game had been killed while it hung
    other.send("report", "say", "the last words")
    time.sleep(1)
    asker.send("report", "press")
    report_state(asker, "the window is open", 10, lambda s: s["window"])
    other.process.kill()
    other.process.wait()
    before = reports_of(folder)
    asker.send("report", "make", "It is gone")
    state = report_state(asker, "the report is ready", 120, lambda s: s["step"] == "Ready")
    _, parts, _, _ = read_report((reports_of(folder) - before).pop(), asker.run_dir, "report_gone")
    if set(parts) != {"server", asker_part} or not state["missing"][0].startswith(f"Player{other.name}"):
        raise AssertionError(state)
    print(f"     {state['missing'][0]}", flush=True)
    asker.send("report", "close")

    start_again(other)
    report_state(other, "offers a report of the session before", 30, lambda s: s["window"] and s["step"] == "AfterCrash")
    report_state(other, "says that its log is in the report of the other", 30, lambda s: any(
        said.startswith(f"Before your game ended the last time, Player{asker.name} made a report") for said in s["said"]))
    in_both_languages(other, "report_offer", "Report.ReportWindow", close=False)
    other.send("language", "load", "English")
    before = reports_of(other.install / "LunaMultiplayer-reports")
    other.send("report", "whenback", "It crashed")
    join(other)
    state = report_state(other, "makes the report when it is back", 120, lambda s: s["step"] == "Ready" and s["window"])
    _, parts, _, overview = read_report((reports_of(other.install / "LunaMultiplayer-reports") - before).pop(), asker.run_dir, "report_after_crash")
    if set(parts) != {"server", asker_part, other_part} or "the last words" not in parts[other_part].text("last-KSP.log"):
        raise AssertionError("the end of the crashed session is missing")
    if "did not end properly" not in overview:
        raise AssertionError("the overview does not say that the game crashed")
    quit_game(other)
    start_again(other)
    time.sleep(3)
    if (state := other.send("report", "state"))["window"]:
        raise AssertionError(f"takes a proper end for a crash: {state}")
    join(other)


def other_mods(games):
    """Which methods of KSP other mods patch as well as LMP, for a look at the list, with --mods all. And with --screenshots B, whether the
    window of a flight comes up without a fault: a library that LMP brings along stopped KSP's search for masks."""
    game, painter = games
    shared = game.send("patches")
    print(f"     patches: {game.send('patchowners')}")
    for method, patches in shared.items():
        print(f"     {method}: {json.dumps(patches)}")
    launch(painter, "VAB/Jumping Flea.craft", "LaunchPad")
    painter.shot("flight", whole_screen=True)
    faults = re.findall(r"\[EXC [^\n]*\n(?:\t[^\n]*\n)*?\tSoftMasking[^\n]*", painter.log.read_text(errors="replace"))
    if faults:
        raise AssertionError(f"{len(faults)} faults in KSP's masks: {faults[0]}")


def programs_of(process):
    """A program and the ones that it started: the server runs below one that watches it."""
    found = [process.pid]
    for pid in found:
        found += [int(child) for task in Path(f"/proc/{pid}/task").iterdir() for child in (task / "children").read_text().split()]
    return found


def cpu_times(process):
    """Nanoseconds that each thread of a program has worked. Linux only."""
    return {task.name: int((task / "schedstat").read_text().split()[0])
            for pid in programs_of(process) for task in Path(f"/proc/{pid}/task").iterdir()}


def speed_of(games, what, seconds=20, detail=False):
    """What a frame costs each of the players, all measured at the same time. Everything also goes to speed.json."""
    for game in games:
        game.send("speed", "detail", detail)
    time.sleep(3)
    for game in games:
        game.send("speed", "start")
    programs = {**{game.name: game.process for game in games}, "server": server.process}
    before, started = {name: cpu_times(process) for name, process in programs.items()}, time.time()
    time.sleep(seconds)
    after, took = {name: cpu_times(process) for name, process in programs.items()}, time.time() - started
    busy = {name: sorted((after[name][task] - before[name].get(task, 0) for task in after[name]), reverse=True) for name in programs}
    seen = {game.name: game.send("speed", "stop") for game in games}
    for name, cost in seen.items():
        burst = "".join(f", {kilobytes:.0f} KB at once after {at:.0f} s" for at, kilobytes in cost["bursts"][:5])
        print(f"     {what}, {name}: {cost['mean']:.2f} ms per frame (median {cost['median']:.2f}, 1 % above {cost['slowest']:.1f}, longest {cost['longest']:.0f}), "
              f"{cost['frames'] / cost['seconds']:.0f} frames and {cost['steps'] / cost['seconds']:.0f} steps per second, main thread {busy[name][0] / took / 1e7:.0f} %, "
              f"garbage {cost['garbage'] / 1024:.1f} KB per frame ({cost['collections']} collections{burst}), sends {cost['sent'] / 1024:.1f} and receives "
              f"{cost['received'] / 1024:.1f} KB/s", flush=True)
        if detail:
            print("       " + "\n       ".join(f"{us:8.1f} us {calls:6.2f} calls {bytes:8.0f} B, longest {longest:7.0f} us  {method}"
                                               for method, (calls, us, longest, bytes) in list(cost["costs"].items())[:25]), flush=True)
    server_memory = sum(int(re.search(r"VmRSS:\s+(\d+)", Path(f"/proc/{pid}/status").read_text())[1]) for pid in programs_of(server.process))
    print(f"     {what}, server: {sum(busy['server']) / took / 1e7:.1f} % of a processor, {server_memory // 1024} MB", flush=True)
    with (games[0].run_dir / "speed.json").open("a") as file:
        file.write(json.dumps({"what": what, "detail": detail, "server": sum(busy["server"]) / took, "games": seen,
                               "main": {game.name: busy[game.name][0] / took for game in games}}) + "\n")
    for game in games:
        if detail:
            game.send("speed", "detail", False)
    return seen


SPEED_CRAFT = "VAB/Kerbal X.craft"  # 73 parts


def speed_alone(games):
    """What LMP costs somebody who flies alone, while B is at the space center: connected and in a game of KSP itself, in turns."""
    game = games[0]
    for _ in range(2):
        to_orbit(game, 120, SPEED_CRAFT)
        speed_of([game], "alone, connected")
        game.send("disconnect")
        main_menu(game)
        game.send("localgame")
        game.until("the space center of KSP itself", 60, lambda s: s["scene"] == "SPACECENTER" and s["sceneAge"] > 3)
        game.send("launch", SPEED_CRAFT, "LaunchPad")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait("the vessel is on the ground", 60, lambda: not active(game)["packed"], game)
        time.sleep(2)
        game.send("orbit", 120)
        wait("in orbit", 30, lambda: active(game)["situation"] == "ORBITING" and not active(game)["packed"], game)
        speed_of([game], "alone, not connected")
        game.send("scene", "MAINMENU")
        game.until("main menu", 60, lambda s: s["scene"] == "MAINMENU")
        time.sleep(3)
        join(game)
    to_orbit(game, 120, SPEED_CRAFT)
    speed_of([game], "alone, connected", detail=True)


def speed_station(games):
    """A large vessel and a second player with a rocket beside it, 200 parts together."""
    to_orbit(games[0], 120, "VAB/Dynawing.craft")
    to_orbit(games[1], 120, SPEED_CRAFT)
    speed_of(games, "each alone")
    rendezvous(*games)
    print(f"     parts: { {v['name']: v['parts'] for v in vessels(games[0]).values()} }")
    for game, other in (games, games[::-1]):
        parts_as_fast_as_ksp_says(game, active(other)["id"])
    speed_of(games, "together")
    speed_of(games, "together again")
    speed_of(games, "together", detail=True)


def speed_ground(games):
    """The same at the launch site, where the ground and the wheels work, too."""
    launch(games[0], "VAB/Dynawing.craft", "LaunchPad")
    launch(games[1], SPEED_CRAFT, "Runway")
    speed_of(games, "on the ground")
    speed_of(games, "on the ground", detail=True)


@players(3)
def speed_three(games):
    """Three rockets close together in orbit."""
    host = games[0]
    for game in games:
        to_orbit(game, 120, SPEED_CRAFT)
    ships = {game.name: active(game)["id"] for game in games}
    for guest, away in zip(games[1:], (60, -60)):
        wait(f"{guest.name} knows A's vessel", 30, lambda: ships[host.name] in vessels(guest), guest)
        guest.send("rendezvous", ships[host.name], away)
    for game in games:
        wait(f"{game.name} loads all three", 60, lambda: all(see(game, v) and see(game, v)["loaded"] and not see(game, v)["packed"] for v in ships.values()), game)
    speed_of(games, "three together")
    speed_of(games, "three together", detail=True)


def many_vessels(count):
    """Copies a vessel in the files of the server to other orbits. Only while the server is stopped."""
    folder = server.data / "Universe/Vessels"
    text = next(folder.glob("*.txt")).read_text()
    for number in range(1, count):
        name = str(uuid.uuid4())
        copy = re.sub(r"(?m)^(\s*)pid = .*$", rf"\1pid = {name.replace('-', '')}", text, count=1)
        copy = re.sub(r"(?m)^(\s*)persistentId = (\d+)$", lambda m: f"{m[1]}persistentId = {(int(m[2]) + number * 7919) % (1 << 32)}", copy)
        copy = re.sub(r"(?m)^(\s*)SMA = .*$", rf"\1SMA = {750_000 + 10_000 * number}", copy, count=1)
        copy = re.sub(r"(?m)^(\s*)crew = .*\n", "", copy)
        (folder / f"{name}.txt").write_text(copy)


def garbage(games):
    """What makes the garbage with a hundred vessels, by the methods of KSP and the mods that run in every frame. For a look at the list."""
    to_orbit(games[0], 120, SPEED_CRAFT)
    server.quit()
    many_vessels(100)
    server.start()
    for game in games:
        main_menu(game)
        join(game)
    to_orbit(games[0], 120, SPEED_CRAFT)
    wait("A knows them all", 60, lambda: len(vessels(games[0])) > 100, games[0])
    for game in games:
        print(f"     {game.name}: {game.send('speed', 'detail', 'ksp', timeout=600)} clocks", flush=True)
        time.sleep(5)
        game.send("speed", "start")
        time.sleep(20)
        cost = game.send("speed", "stop")
        game.send("speed", "detail", False, timeout=600)
        print(f"     {game.name}: {cost['mean']:.1f} ms and {cost['garbage'] / 1024:.0f} KB per frame\n       " + "\n       ".join(
            f"{bytes / 1024:8.2f} KB {us:8.1f} us {calls:7.1f} calls  {method}"
            for method, (calls, us, longest, bytes) in sorted(cost["costs"].items(), key=lambda c: -c[1][3])[:30]), flush=True)


def speed_windows(games):
    """What it costs to draw LMP's windows in a flight, which only a game that draws can tell. Needs --screenshots B."""
    first, second = games
    to_orbit(first, 120, SPEED_CRAFT)
    to_orbit(second, 120, SPEED_CRAFT)
    rendezvous(first, second)
    second.send("window", True)
    windows = ("MissionControl.MissionControlWindow", "Markers.MarkersWindow", "Logbook.LogbookWindow", "Chat.ChatWindow", "Agency.AgencyWindow", "Voice.VoiceWindow")
    for opened in ((), windows):
        for window in opened:
            second.send("openwindow", window, True)
        second.send("speed", "detail", True)
        time.sleep(2)
        second.send("speed", "start")
        second.send("speed", "draw", 8)
        time.sleep(1)
        wait("eight frames are drawn", 300, lambda: not second.send("speed", "draws", timeout=120), second)
        cost = second.send("speed", "stop", timeout=600)
        second.send("speed", "detail", False)
        print(f"     {len(opened) + 1} windows are open:\n       " + "\n       ".join(
            f"{us / calls:8.1f} us a call, {calls * cost['frames']:5.0f} calls, {bytes / calls:7.0f} B  {method}"
            for method, (calls, us, longest, bytes) in sorted(cost["costs"].items(), key=lambda c: -c[1][1] / c[1][0]) if re.search("Draw|OnGU?I|OnGui", method)), flush=True)


def speed_hundred(games):
    """A hundred vessels in the universe that nobody flies, and a player who flies alone."""
    to_orbit(games[0], 120, SPEED_CRAFT)
    speed_of(games, "one vessel")
    server.quit()
    many_vessels(100)
    server.start()
    for game in games:
        main_menu(game)
        join(game)
    to_orbit(games[0], 120, SPEED_CRAFT)
    wait("A knows them all", 60, lambda: len(vessels(games[0])) > 100, games[0])
    speed_of(games, "a hundred vessels")
    speed_of(games, "a hundred vessels", detail=True)


def speed_voice(games):
    """Two rockets close together, silent and while A talks."""
    for game in games:
        to_orbit(game, 120, SPEED_CRAFT)
    rendezvous(*games)
    speed_of(games, "voice off")
    try:
        voice_on(games)
        speed_of(games, "voice on, silent")
        games[0].send("voice", "talk", True)
        speed_of(games, "A talks")
        speed_of(games, "A talks", detail=True)
    finally:
        games[0].send("voice", "talk", False)
        voice_off(games)


# The scenarios kk_* only run on the machine itself: the models of Kerbal Konstructs may not be passed on, so the test machines do not have it.
KK_BASE = "Sunrise"  # one of the bases in LmpClient/Resources/Bases


def kk_sites(games):
    """The launch sites of Kerbal Konstructs, which must be the same for everybody and at the same place."""
    sites = [game.send("kksites") for game in games]
    names = [sorted(name for name in s if name not in ("LaunchPad", "Runway")) for s in sites]
    if names[0] != names[1] or not {f"{KK_BASE} LaunchPad", f"{KK_BASE} Runway"} <= set(names[0]):
        raise AssertionError(f"other launch sites: {names}")
    places = [{name: game.send("spawnpoint", name) for name in names[0]} for game in games]
    for name in names[0]:
        mine, theirs = (p[name] for p in places)
        far = [abs(mine[key] - theirs[key]) * 600_000 * math.pi / 180 for key in ("knownLat", "knownLon")] + [abs(mine["knownAlt"] - theirs["knownAlt"])]
        if max(far) > 0.1 or meters(mine, theirs) > 1:  # far from the player the places of Unity are only this exact
            raise AssertionError(f"{name} is at {mine} for {games[0].name} and at {theirs} for {games[1].name}")
    print(f"     bases: {({name: (round(p['lat'], 2), round(p['lon'], 2), round(p['alt'])) for name, p in places[0].items()})}")
    return places[0]


def kk_ground(games):
    """A craft on each launch pad and each runway of our bases stands on the building, not on the ground that sticks out of it or in the air
    beside it. Needs --mods KerbalKonstructs."""
    places = kk_sites(games)
    names = sorted(folder.name for folder in (REPO / "LmpClient/Resources/Bases").iterdir())
    sites = [site for site in places if site.rsplit(" ", 1)[0].replace(" ", "") in names]
    if len(sites) != 2 * len(names):
        raise AssertionError(f"not a launch pad and a runway for each of {names}: {sites}")

    def stand(game, mine):
        for site in mine:
            launch(game, "VAB/Jumping Flea.craft", site, 0)
            ground = game.send("ground", active(game)["id"])
            print(f"     {site}: {ground['above']:.2f} m above {ground['ground']}, {ground['altitude'] - ground['above'] - places[site]['alt']:+.2f} m from its launch point", flush=True)
            if not re.search("Launch Pad|runway", ground["ground"] or "") or abs(ground["altitude"] - ground["above"] - places[site]["alt"]) > 0.5:
                raise AssertionError(f"the craft on {site} stands on {ground}")

    with concurrent.futures.ThreadPoolExecutor() as both:
        for one in [both.submit(stand, game, sites[i::2]) for i, game in enumerate(games)]:
            one.result()


def stands_the_same(games, vessel, what, on="", timeout=30):
    """Every game shows the vessel at the same place, standing on the same thing. Returns its height."""
    seen = []

    def same():
        seen[:] = [(see(game, vessel), game.send("ground", vessel)) for game in games]
        (mine, my_ground), *others = seen
        return on in (my_ground["ground"] or "") and all(
            meters(mine, v) < 0.2 and abs(mine["alt"] - v["alt"]) < 0.2 and v["loaded"] and ground["ground"] == my_ground["ground"] and
            abs(ground["above"] - my_ground["above"]) < 0.2 and abs(ground["drawn"] - my_ground["drawn"]) < 0.2 for v, ground in others)

    try:
        wait(f"both see {what} at the same place", timeout, same)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {[(v and (v['lat'], v['lon'], v['alt'], v['loaded'], v['situation'], v['update']), g) for v, g in seen]}") from None
    vessel, ground = seen[0]
    print(f"     {what}: {vessel['situation']}, {vessel['alt']:.1f} m high, {ground['above']:.2f} m above {ground['ground']}", flush=True)
    return vessel["alt"]


def kk_base(games):
    """Both players live at a base of Kerbal Konstructs, away from the space center. A launches a rocket from its launch pad and B a rover
    from its runway. They see each other as soon as they leave the safety bubble: A flies and lands beside the launch pad, B drives, and A walks.
    Then both leave and come back. Needs --mods KerbalKonstructs."""
    with safety_bubble(games, 100):  # the default of the server
        live_at_base(games)


def live_at_base(games):
    pilot, driver = games
    pad = kk_sites(games)[f"{KK_BASE} LaunchPad"]
    launch(pilot, "VAB/Jumping Flea.craft", f"{KK_BASE} LaunchPad")
    rocket = active(pilot)["id"]
    launch(driver, "SPH/Crater Crawler.craft", f"{KK_BASE} Runway")
    rover = active(driver)["id"]
    agree(games, "both know both crews", 20, two_vessels)
    if see(driver, rocket)["loaded"] or see(pilot, rover)["loaded"]:
        raise AssertionError("the players see each other in the safety bubble")

    pilot.send("sink", 60)
    wait("the rocket flies", 20, lambda: see(driver, rocket)["situation"] == "FLYING", driver)
    wait("the rocket landed", 60, lambda: see(pilot, rocket)["situation"] == "LANDED" and see(pilot, rocket)["srfSpeed"] < 0.1, pilot)
    goes_near(pilot, pad, north=150)
    driver.send("hold", "BRAKES", 0.1)
    with holding(driver, "WHEEL_THROTTLE_UP"):
        wait(f"{pilot.name} sees the rover outside the safety bubble", 60, lambda: see(pilot, rover)["loaded"], pilot)
        start = see(pilot, rover)
        time.sleep(4)
        driven = meters(start, see(pilot, rover))
    driver.send("hold", "BRAKES", 60)
    wait("the rover stops", 60, lambda: see(driver, rover)["srfSpeed"] < 0.1, driver)
    landed = stands_the_same(games, rocket, "the rocket beside the launch pad")
    stands_the_same(games, rover, f"the rover after {driven:.0f} m")
    before = agree(games, "both see what is left of the rocket", 20, two_vessels)  # the booster under the capsule seldom survives
    if active(pilot)["crew"] != see(driver, rocket)["crew"] or not active(pilot)["crew"]:
        raise AssertionError(f"the crew is gone after the landing: {before}")
    if driven < 5:
        raise AssertionError(f"{pilot.name} saw the rover drive only {driven:.1f} m")

    kerbal = pilot.send("eva")
    time.sleep(3)
    stand_up(pilot, kerbal, 8)
    walked_from = see(pilot, kerbal)
    with holding(pilot, "EVA_forward"):
        looks_the_same(pilot, driver, kerbal, "walks at the base", clip="wkC_forward")
        time.sleep(2)
    looks_the_same(pilot, driver, kerbal, "stands at the base", clip="idle")
    stands_the_same(games, kerbal, f"the kerbal after {meters(walked_from, see(pilot, kerbal)):.1f} m")
    pilot.send("board", rocket)
    agree(games, "the kerbal is back in the rocket", 20, lambda v: two_vessels(v) == before and before)

    def as_before(what, height):
        now = agree(games, f"both see both vessels {what}", 30, two_vessels)
        if now != before or abs(stands_the_same(games, rocket, f"the rocket {what}") - height) > 0.3:
            raise AssertionError(f"{what} there is {now} instead of {before}, or the rocket is not {height:.1f} m high")

    to_space_center(pilot)
    time.sleep(5)
    fly(pilot, rocket)
    as_before("after A came back to B", landed)
    for game in games:
        to_space_center(game)
    time.sleep(5)
    fly(driver, rover)
    fly(pilot, rocket)
    as_before("after both came back", landed)
    if active(pilot)["control"] != f"Player{pilot.name}" or active(driver)["control"] != f"Player{driver.name}":
        raise AssertionError(f"not in control of the own vessel: {active(pilot)}, {active(driver)}")


@in_new_universe
def kk_pad_in_use(games):
    """A left a craft on the launch pad of a base when B launches from it, and another one from the space center.
    Needs --preset bases (or rivals) and --mods KerbalKonstructs."""
    a, b = games
    pad = f"{KK_BASE} LaunchPad"
    kk_sites(games)
    with safety_bubble(games, 100):  # the default of the server
        launch(a, "VAB/Jumping Flea.craft", pad)
        ships = [active(a)]
        for game in (a, b):
            to_tracking_station(game)
        wait("B knows A's craft", 30, lambda: ships[0]["id"] in vessels(b), b)
        launch(b, "VAB/Jumping Flea.craft", pad)
        time.sleep(5)
        ships.append(active(b))

        def nothing_lost(what):
            crews = {game.name: {i: (v["crew"], v["parts"]) for i, v in vessels(game).items()} for game in games}
            print(f"     {what}: {crews}")
            if any(crews[game.name].get(ship["id"]) != (ship["crew"], ship["parts"]) for game in games for ship in ships):
                raise AssertionError(f"{what} a craft or its crew is gone, there were {[(s['id'], s['crew'], s['parts']) for s in ships]}")

        nothing_lost("after B's launch")
        if [v["id"] for v in vessels(b).values() if v["loaded"]] != [ships[1]["id"]]:
            raise AssertionError(f"another craft than the own one is loaded on the launch pad: {crew_and_parts(vessels(b))}")
        for game in games:
            to_space_center(game)
        for game in games:  # KSP compares names only, and "Sunrise LaunchPad" contains the name of the launch pad of the space center
            launch(game, "VAB/Jumping Flea.craft", "LaunchPad" if game == a else "Runway")
            ships.append(active(game))
        time.sleep(5)
        nothing_lost("after launches from the space center")


def kk_parked(games):
    """A launch only takes away what is in its way. A leaves a rover with its crew beside a launch pad and a rocket that landed on it, and
    launches again, at a base and at the space center. Needs --mods KerbalKonstructs."""
    player, neighbour = games
    to_tracking_station(neighbour)
    places = {**kk_sites(games), "LaunchPad": player.send("spawnpoint", "LaunchPad")}
    for site, away in ((f"{KK_BASE} LaunchPad", 60), ("LaunchPad", 80)):
        launch(player, "SPH/Crater Crawler.craft", site)
        player.send("hold", "BRAKES", 60)
        goes_near(player, places[site], north=away)
        rover = active(player)
        named = player.send("ground", rover["id"])["landedAt"]
        launch(player, "VAB/Jumping Flea.craft", site)
        rocket = active(player)["id"]
        goes_near(player, places[site])
        landed = player.send("ground", rocket)
        print(f"     {site}: a rover {meters(rover, places[site]):.0f} m away, landed at '{named}', and a rocket {meters(see(player, rocket), places[site]):.1f} m "
              f"away on {landed['ground']}, landed at '{landed['landedAt']}'", flush=True)
        if site != "LaunchPad" and landed["landedAt"]:
            raise AssertionError(f"KSP thinks that the rocket landed at {landed['landedAt']}, in the space center")
        launch(player, "VAB/Jumping Flea.craft", site)
        time.sleep(5)
        for game in games:
            there = vessels(game)
            if rover["id"] not in there or (there[rover["id"]]["crew"], there[rover["id"]]["parts"]) != (rover["crew"], rover["parts"]) or not rover["crew"]:
                raise AssertionError(f"the launch from {site} took the rover beside it away, {game.name} has {crew_and_parts(there)}")
            if rocket in there:
                raise AssertionError(f"the rocket still stands where the new one was launched, {game.name} has {crew_and_parts(there)}")
        if active(player)["situation"] != "PRELAUNCH":
            raise AssertionError(f"the new rocket does not stand on the launch pad: {active(player)}")


def goes_near(game, place, north=0, east=0):
    """Lets the vessel of a player sink to the ground beside a place that kk_sites answered."""
    degree = 600_000 * math.pi / 180
    game.send("goto", place["lat"] + north / degree, place["lon"] + east / degree / math.cos(math.radians(place["lat"])), 15)
    wait(f"{game.name} stands on the ground", 90, lambda: active(game)["situation"] == "LANDED" and active(game)["srfSpeed"] < 0.05, game)
    time.sleep(2)


def kk_missing(games):
    """B plays without Kerbal Konstructs. B sees A's rocket at a base, and leaves it alone when A is gone. A finds it as before, and also the
    rockets that B left there on the bare ground, one while A was there and one while A was not. B can still recover them.
    Needs --mods KerbalKonstructs@A."""
    resident, visitor = games
    if visitor.send("kksites") is not None:
        raise AssertionError("B has Kerbal Konstructs too")
    place = resident.send("spawnpoint", f"{KK_BASE} LaunchPad")
    launch(resident, "VAB/Jumping Flea.craft", f"{KK_BASE} LaunchPad")
    rocket = active(resident)
    launch(visitor, "VAB/Jumping Flea.craft", "LaunchPad")
    goes_near(visitor, place, north=150)
    guest = active(visitor)
    wait("B loads A's rocket", 30, lambda: see(visitor, rocket["id"])["loaded"] and see(resident, guest["id"])["loaded"], visitor)
    grounds = {game.name: [game.send("ground", v["id"]) for v in (rocket, guest)] for game in games}
    print(f"     A's rocket and B's, on what each game has there: {json.dumps(grounds)}")

    def untouched(what):
        now = {game.name: see(game, rocket["id"]) for game in games if game.send("status")["scene"] == "FLIGHT"}
        print(f"     {what}: {({name: (v['situation'], round(v['alt'], 2), v['parts'], v['packed'], v['update']) for name, v in now.items()})}", flush=True)
        for v in now.values():
            if v["parts"] != rocket["parts"] or v["crew"] != rocket["crew"]:
                raise AssertionError(f"{what} A's rocket has {v['parts']} parts and {v['crew']}")
        return now

    untouched("with A in the rocket")
    to_space_center(resident)
    time.sleep(15)
    alone = untouched("with B alone")[visitor.name]
    if not alone["packed"]:
        raise AssertionError(f"B's game moves the rocket: {alone}")
    visitor.send("switch", rocket["id"])
    time.sleep(3)
    if active(visitor)["id"] != guest["id"]:
        raise AssertionError("B could switch to the rocket")
    fly(resident, rocket["id"])
    again = untouched("after A came back")
    if any(abs(v["alt"] - rocket["alt"]) > 0.5 for v in (again[resident.name], stands(resident, rocket["id"]))):
        raise AssertionError(f"the rocket stood {rocket['alt']:.1f} m high, now {again}")

    def put_on_base(found, what):
        ground = found and resident.send("ground", found["id"])
        print(f"     {what}: {found and (found['situation'], round(found['alt'], 1), ground)}, it stood {guest['alt']:.1f} m high for B", flush=True)
        if not found or found["parts"] != guest["parts"] or found["crew"] != guest["crew"] or not 0 < (ground["above"] or 0) < 5:
            raise AssertionError(f"B's rocket had {guest['parts']} parts and {guest['crew']} and stood on the ground, now {found}")

    wait("A sees B's rocket and does not move it", 30, lambda: not see(resident, guest["id"])["packed"] and
         see(resident, guest["id"])["update"] == f"Player{visitor.name}", resident)
    to_space_center(visitor)
    wait("A has B's rocket", 60, lambda: (v := see(resident, guest["id"])) is None or v["update"] == f"Player{resident.name}", resident)
    time.sleep(10)
    left = see(resident, guest["id"])
    if not left or not left["packed"] or left["parts"] != guest["parts"] or abs(left["alt"] - guest["alt"]) > 0.5:
        raise AssertionError(f"B left the rocket {guest['alt']:.1f} m high beside A, and now {left}")
    resident.send("switch", guest["id"])
    time.sleep(3)
    if active(resident)["id"] != rocket["id"]:
        raise AssertionError("A could switch to a rocket that stands in the ground")
    to_space_center(resident)
    fly(resident, guest["id"])
    time.sleep(5)
    put_on_base(active(resident), "B's rocket after B left it beside A, when A loads it again")

    launch(visitor, "VAB/Jumping Flea.craft", "LaunchPad")
    goes_near(visitor, place, east=150)
    guest = active(visitor)
    for game in games:
        to_space_center(game)
    fly(resident, guest["id"])
    time.sleep(5)
    put_on_base(active(resident), "B's rocket when A came later")
    for game in games:
        to_tracking_station(game)
    wait("B finds it in the tracking station", 30, lambda: guest["id"] in vessels(visitor), visitor)
    visitor.send("recover", guest["id"])
    wait("B recovered it", 30, lambda: all(guest["id"] not in vessels(game) for game in games))


def kk_edited(games):
    """A changes a base in the editor of Kerbal Konstructs, and B does not get that. Needs --mods KerbalKonstructs."""
    to_space_center(games[0])
    height = games[0].send("kkraise", f"{KK_BASE} Base", 8)
    try:
        base_is_higher(games, height)
    finally:  # it is saved, and the next scenario would find two different bases
        to_space_center(games[0])
        games[0].send("kkraise", f"{KK_BASE} Base", -8)


def base_is_higher(games, height):
    """A has lifted a base by 8 m in the editor of Kerbal Konstructs. It is saved in the files of A, and B does not get it. A craft that A leaves
    there comes down on the launch pad of B in one piece, as soon as B loads it again."""
    editor, neighbour = games
    pad = f"{KK_BASE} LaunchPad"
    launch(neighbour, "VAB/Jumping Flea.craft", f"{KK_BASE} Runway")
    saved = (editor.install / f"GameData/LunaMultiplayer/Bases/{KK_BASE}/Center.cfg").read_text()
    if abs(float(re.search(r"RadiusOffset = (\S+)", saved)[1]) - height) > 0.1:
        raise AssertionError(f"the editor did not save {height} m: {saved}")
    launch(editor, "VAB/Jumping Flea.craft", pad)
    rocket = active(editor)
    goes_near(neighbour, neighbour.send("spawnpoint", pad), north=60)
    wait("B loads the rocket", 30, lambda: see(neighbour, rocket["id"])["loaded"], neighbour)
    print(f"     A's rocket for A and for B: {[game.send('ground', rocket['id']) for game in games]}")
    to_space_center(editor)
    time.sleep(10)
    left = see(neighbour, rocket["id"])
    if not left["packed"] or left["parts"] != rocket["parts"]:
        raise AssertionError(f"B moves the rocket that stands in the air: {left}")
    to_space_center(neighbour)
    fly(neighbour, rocket["id"])
    down = stands(neighbour, rocket["id"])
    print(f"     after A left: {rocket['alt']:.1f} -> {down['alt']:.1f} m high, {neighbour.send('ground', rocket['id'])}")
    if down["parts"] != rocket["parts"] or not 6 < rocket["alt"] - down["alt"] < 9:
        raise AssertionError(f"the rocket did not come down on B's launch pad in one piece: {down}")


def stands(game, vessel):
    wait(f"{game.name} moves the vessel itself", 60, lambda: not see(game, vessel)["packed"], game)
    time.sleep(3)
    return see(game, vessel)


def launch_from_editor(game, craft, site):
    """Loads a craft in the VAB, chooses the site in the window of Kerbal Konstructs and presses the launch button."""
    game.send("craftload", craft)
    game.until("the craft is in the VAB", 60, lambda s: s["scene"] == "EDITOR" and s["sceneAge"] > 5)
    if site not in game.send("validsites"):
        raise AssertionError(f"{site} is not in the list of the editor: {game.send('validsites')}")
    game.send("kkchoose", site)
    game.send("craftlaunch")


@in_new_universe
def kk_career(games):
    """A new career at a base: it carries as much as the launch pad of the space center, a launch is paid and a recovery there pays all back,
    but not one some kilometers away. The buildings of the space center stay as they are. Needs --preset bases and --mods KerbalKonstructs."""
    player, other = games
    pad = f"{KK_BASE} LaunchPad"
    place = kk_sites(games)[pad]
    closed = [name for name, site in player.send("kksites").items() if not site["open"]]
    if closed:
        raise AssertionError(f"closed bases: {closed}")
    start = {game.name: game.send("agency")["funds"] for game in games}
    try:
        launch_from_editor(player, "VAB/Kerbal X.craft", pad)
    except RuntimeError as refused:
        if "KSP does not launch" not in str(refused):
            raise
    checks = [player.send("preflight", site) for site in (pad, "LaunchPad")]
    limits = [(c.get("CraftWithinSizeLimits"), c.get("CraftWithinMassLimits")) for c in checks]
    if limits != [(False, False)] * 2 or "KKPrelaunchMassCheck" not in checks[0] or player.send("status")["scene"] != "EDITOR":
        raise AssertionError(f"a rocket of 130 t may start with the first launch pad of a career: {checks}")
    to_space_center(player)

    def launched_and_recovered(away, milestones=False):
        before = player.send("agency")["funds"]
        launch_from_editor(player, "VAB/Jumping Flea.craft", pad)
        player.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        wait("A has the vessel on the ground", 60, lambda: not active(player)["packed"], player)
        if meters(active(player), place) > 5:
            raise AssertionError(f"the rocket is at {active(player)} instead of {place}")
        paid = player.send("agency")["funds"]
        time.sleep(3)
        whole = active(player)["parts"]
        if away:
            goes_near(player, place, north=away)
        broken = whole - active(player)["parts"]
        player.send("recover")
        player.until("space center", 60, in_space_center)
        time.sleep(5)
        after = {game.name: game.send("agency")["funds"] for game in games}
        print(f"     funds: {before:.0f} at first, {paid:.0f} after the launch, {after[player.name]:.0f} after the recovery {away} m away, "
              f"{broken} fins of 25 broke{', with milestones' * milestones}")
        share = (after[player.name] - paid + 25 * broken) / (before - paid)
        expected = share < 0.3 if away > 2500 else share > 0.999
        if paid >= before or not milestones and (not expected or share > 1.001 + 25 * broken / (before - paid)) or after[other.name] != start[other.name]:
            raise AssertionError(f"wrong funds, {share:.1%} were paid back: {before}, {paid}, {after}")

    launched_and_recovered(0)
    launched_and_recovered(5000, milestones=True)
    launched_and_recovered(300)
    launched_and_recovered(5000)
    level = player.send("upgradeall", "all")
    time.sleep(5)
    player.send("disconnect")
    join(player)
    time.sleep(5)
    if player.send("upgradeall") != level or level < 1:
        raise AssertionError(f"the buildings had level {level}, and after joining again {player.send('upgradeall')}")


@in_new_universe
def kk_own_base(games):
    """The first to launch from a base owns it, its launch pad and its runway, and the space center stays open to everybody.
    Needs --preset bases (or rivals) and --mods KerbalKonstructs."""
    flea = "VAB/Jumping Flea.craft"
    restart_server(games, AgencyOwnBases="true")
    a, b = games
    kk_sites(games)
    launch(a, flea, f"{KK_BASE} LaunchPad")
    agency = [game.send("agency")["id"] for game in games]
    same_sites(games, {f"{KK_BASE} LaunchPad": agency[0]})
    to_space_center(b)
    try:
        b.send("launch", flea, f"{KK_BASE} Runway")
        raise AssertionError("B launched from A's base")
    except RuntimeError as refused:
        reason = re.search(rf"{KK_BASE} is the base of [^/\n]*", str(refused))
        if not reason:
            raise
        print(f"     B reads: {reason[0]}")
    for site in ("LaunchPad", "Highland LaunchPad"):
        launch(b, flea, site)
        to_space_center(b)
    launch(a, flea, f"{KK_BASE} Runway")
    launch(a, flea, "Runway")
    same_sites(games, {f"{KK_BASE} LaunchPad": agency[0], "Highland LaunchPad": agency[1]})
    offered = {}
    for game in games:
        to_space_center(game)
        game.send("craftload", flea)
        game.until("editor", 60, lambda s: s["scene"] == "EDITOR" and s["sceneAge"] > 5)
        offered[game.name] = game.send("validsites")
        to_space_center(game)
    print(f"     the editor offers {offered}")
    for game, mine, theirs in ((a, KK_BASE, "Highland"), (b, "Highland", KK_BASE)):
        if not {"LaunchPad", f"{mine} LaunchPad", "Redstone LaunchPad"} <= set(offered[game.name]) or f"{theirs} LaunchPad" in offered[game.name]:
            raise AssertionError(f"wrong launch sites for {game.name}: {offered[game.name]}")


def by_hand(game, verb, *args):
    """Moves the mouse or presses keys in the window of the game, and waits until it is done."""
    game.send(verb, *args)
    wait(f"{game.name} is done with {verb}", 180, lambda: game.send("clicked") in ("done", "no window"), game)
    if game.send("clicked") != "done":
        raise AssertionError("the game has no window for the mouse and the keys")


def hold_key(game, keys, seconds=1.5, types=False):
    """Holds a key or two, for example Ctrl+Y. The game must have seen them, or it would be no wonder that nothing happens. A text field keeps them to itself."""
    by_hand(game, "hold_keys", keys, seconds)
    seen = game.send("held")
    if not types and seen != keys.replace("Ctrl", "LeftControl").replace("+", " "):
        raise AssertionError(f"{game.name} was to hold {keys}, and Unity saw {seen!r}")


def asked_to_warp(first, second):
    first.send("rate", 4)
    wait(f"{second.name} is asked to warp", 10, lambda: second.send("clock")["state"] == "Proposed", second)
    time.sleep(1)


def is_no_answer(game, keys, seconds, letters, why, types=False):
    """The question to warp is still there after these keys. The letters: whether the buttons name Y and N."""
    shown = game.send("tour", "answers")
    hold_key(game, keys, seconds, types)
    time.sleep(0.5)
    if game.send("clock")["state"] != "Proposed" or shown != letters:
        raise AssertionError(f"{why}: the question is {game.send('clock')['state']}, and the buttons name Y and N: {shown}, not {letters}")
    print(f"     {why}: no answer", flush=True)


def what_keys_change(player):
    """The lights with U, the throttle with Z and the engine with the space bar"""
    vessel = active(player)
    return {"lights": vessel["lights"], "throttle": player.send("tour", "throttle"), "ignited": any(e["ignited"] for e in vessel["engines"])}


def write_in_chat(player, keys, expected):
    """Clicks into the text field of the chat and presses keys."""
    chat = "Chat.ChatWindow"
    player.send("openwindow", chat, "true")
    time.sleep(1)
    x, y, width, height = player.send("tour", "windows")["ChatWindow"]
    by_hand(player, "drag", x + width * 2 // 3, y + height - 25)
    if keys:
        by_hand(player, "type_keys", keys)
    text, locks = player.send("tour", "field", chat, "_chatInputText"), player.send("tour", "locks")
    if text != expected or "LMP_TypingLock" not in locks:
        raise AssertionError(f"the chat has {text!r}, not {expected!r}, and KSP's controls have the locks {locks}. The vessel: {what_keys_change(player)}")


def typing_and_clicks(games):
    """B writes in the chat in a flight: no letter reaches the vessel. However the text field goes away, the keys fly the vessel again. A click
    on a window does not press KSP's button behind it, and does when the window is gone. Needs --screenshots B --preset sharedbase."""
    player = games[1]
    if player.headless:
        raise AssertionError("without graphics there is no window that gets a mouse and keys")
    chat, wrong = "Chat.ChatWindow", []

    def note(text):
        """Goes on after a mistake, so that one run shows them all."""
        wrong.append(text)
        print(f"     WRONG: {text}", flush=True)

    def fly():
        player.send("forgeteditor")
        launch(player, "VAB/Jumping Flea.craft", "LaunchPad")

    def ship():
        return what_keys_change(player)

    def write(keys, expected):
        write_in_chat(player, keys, expected)

    def is_free(how):
        """The lock is gone, and the keys fly the vessel."""
        try:
            wait("the lock goes away", 5, lambda: "LMP_TypingLock" not in player.send("tour", "locks"), player)
        except TimeoutError as error:
            note(f"{how}: {error}, {player.send('tour', 'locks')}")
            return
        if player.send("status")["scene"] == "FLIGHT":
            before = ship()
            by_hand(player, "type_keys", "UZ")
            after = ship()
            by_hand(player, "type_keys", "X")
            if after["lights"] == before["lights"] or after["throttle"] < 0.99 or ship()["throttle"] > 0.01:
                note(f"{how}: the keys do not fly the vessel: {before}, {after}, {ship()}")
                return
        print(f"     {how}: the keys belong to KSP again", flush=True)

    def close():
        player.send("openwindow", chat, "false")
        time.sleep(1)

    player.send("window", True)
    player.send("tour", "field", chat, "_chatInputText", "clear")
    fly()
    player.send("draw", True)
    is_free("before")
    before = ship()
    write("Z U ", "z u ")
    if ship() != before:
        raise AssertionError(f"the letters reached the vessel: {before}, {ship()}")
    print(f"     z, space and u are in the chat, and the vessel is as before: {before}", flush=True)
    by_hand(player, "type_keys", "\r")
    if player.send("tour", "field", chat, "_chatInputText"):
        note("enter did not send the line")
    is_free("the line was sent")

    write("A", "a")
    close()
    is_free("the window was closed")
    player.send("openwindow", chat, "true")
    time.sleep(1)
    is_free("the window is open again")
    write("B", "ab")
    by_hand(player, "type_keys", "\x1b")
    if player.send("tour", "paused"):
        note("the escape that leaves the text also opened KSP's menu")
        by_hand(player, "type_keys", "\x1b")
    is_free("escape")
    write("C", "abc")
    by_hand(player, "drag", 700, 300)
    is_free("a click beside the window")
    write("", "abc")
    by_hand(player, "drag", 330, 300)
    is_free("a click on another part of the window")
    write("D", "abcd")
    by_hand(player, "type_keys", "F2")
    by_hand(player, "drag", 700, 300)
    is_free("F2 and a click")
    if not player.send("tour", "ui"):
        print("     KSP's UI is hidden and comes back", flush=True)
        by_hand(player, "type_keys", "F2")
        if not player.send("tour", "ui"):
            note("KSP's UI stays hidden")
    write("E", "abcde")
    press_revert(player, games, "launch")
    player.send("draw", True)
    wait("B is on the launch pad again", 30, lambda: not active(player)["packed"], player)
    is_free("a revert to the launch")

    write("F", "abcdef")
    player.send("scene", "SPACECENTER")
    player.until("space center", 60, in_space_center)
    is_free("the space center")
    fly()
    is_free("the next flight")
    write("G", "abcdefg")
    player.send("disconnect")
    main_menu(player)
    is_free("disconnected")
    join(player)
    fly()
    is_free("joined again and in a flight")
    close()

    def shows():
        return player.send("tour", "button")[2] == 1

    def click(x, y, expected, what):
        by_hand(player, "drag", x, y)
        if shows() != expected:
            note(f"{what}: LMP's window is {'open' if shows() else 'closed'}")
            player.send("window", expected)
        else:
            print(f"     {what}", flush=True)

    player.send("tour", "move", "StatusWindow", 300, 150)
    time.sleep(1)
    x, y, _ = player.send("tour", "button")
    click(x, y, False, "a click on KSP's button closes the window")
    click(x, y, True, "and opens it")
    player.send("tour", "move", "StatusWindow", 975, y - 150)
    time.sleep(1)
    click(x, y, True, "a click on the window in front of the button does not")
    if not player.send("tour", "shield"):
        note("something else than the shield kept the click from KSP")
    player.send("window", False)
    time.sleep(1)
    click(x, y, True, "it does when the window is gone and the mouse has not moved")
    to_space_center(player)
    player.send("window", False)
    time.sleep(1)
    if player.send("tour", "shield"):
        note("the shield stays without a window")
    x, y, _ = player.send("tour", "button")
    click(x, y, True, "and in the next scene")
    player.send("tour", "places")
    player.send("draw", False)
    if wrong:
        raise AssertionError("; ".join(wrong))


def says(game, what):
    """The messages on the screen since the last time, for reading."""
    for text in game.send("tour", "messages"):
        print(f"     {game.name}, {what}: {text!r}", flush=True)


def hears(game, what, text, timeout=20):
    """Waits until the game shows a message with this text. KSP drops messages while a scene loads; those do not count."""
    said = []

    def shown():
        said.extend(game.send("tour", "messages"))
        return any(text in message and not message.startswith("LOST") for message in said)

    try:
        wait(f"{game.name} hears {text!r}", timeout, shown, game)
    finally:
        print(f"     {game.name}, {what}: {said}", flush=True)


def tour_menu(games):
    """What a new player sees before joining, and what the game says when joining fails. Needs --screenshots B."""
    owner, player = games
    player.send("disconnect")
    main_menu(player)
    player.send("window", True)
    player.send("tour", "server")
    player.shot("menu", whole_screen=True)
    player.send("tour", "disclaimer")
    time.sleep(1)
    player.shot("first_start", whole_screen=True)
    player.send("tour", "disclaimer", "close")

    def refused(what, address="127.0.0.1", port=PORT, password="", timeout=120):
        player.send("connect", address, port, *([password] if password else []))
        time.sleep(1)
        player.until(f"fails: {what}", timeout, lambda s: s["lmp"] == "Disconnected")
        print(f"     {what}: {player.send('status')['lmpStatus']!r}", flush=True)
        time.sleep(1)

    refused("nobody there", port=9)
    refused("no such address", address="no.such.server.invalid")
    for name in ("Two Words", "NameThatIsMuchTooLong", f"Player{owner.name}", "Server"):
        player.send("tour", "name", name)
        refused(name)
    player.send("tour", "name", f"Player{player.name}")
    server.restart(MaxPlayers=1)
    main_menu(owner)
    join(owner)
    refused("server full")
    server.restart(MaxPlayers=20, Password="secret")
    main_menu(owner)
    refused("no password")
    refused("wrong password", password="scret")
    player.send("tour", "server", "Our game", "127.0.0.1", PORT)
    player.shot("password", whole_screen=True)
    server.restart(Password="")
    for game in games:
        join(game)


def tour_ground(games):
    """What B sees at the space center, on foot, in the editor and on the launch pad. Needs --screenshots B --preset sharedbase."""
    first, second = games
    second.send("window", True)
    says(second, "before")
    second.send("disconnect")
    main_menu(second)
    second.send("tour", "welcome")
    join(second)
    hears(second, "joined", f"Hi Player{second.name}", 30)
    time.sleep(1)
    second.shot("joined", whole_screen=True)
    second.send("openwindow", "Welcome.WelcomeWindow", "false")
    first.send("disconnect")
    main_menu(first)
    join(first)
    time.sleep(1)
    says(second, "A left and came back")
    walk_from_space_center(games)
    go_to_door(first, "VehicleAssembly", meters=6)
    go_to_door(second, "VehicleAssembly")
    second.shot("walk", whole_screen=True)
    says(second, "on foot")
    for game in games:
        in_the_vab(game)
    first.send("partnew", "mk1pod.v2")
    second.send("partnew", "mk1pod.v2")
    second.send("tour", "messages")
    click(first, "Build together", "shareopen")
    time.sleep(1.5)
    second.shot("editor", whole_screen=True)
    says(second, "A builds together")
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
    says(second, "launched")
    first.send("rate", 4)
    wait("B is asked to warp", 10, lambda: second.send("clock")["state"] == "Proposed", second)
    second.shot("asked_to_warp", whole_screen=True)
    if second.send("clock")["state"] == "Proposed":
        second.send("rate", 0)
    says(second, "asked to warp")
    says(first, "asked to warp")
    save_together(first, games)
    time.sleep(3)
    says(second, "quicksave")
    first.send("hold", "QUICKLOAD", 1.5)
    wait("B is asked to go back", 10, lambda: second.send("goback")["missing"] == [f"Player{second.name}"], second)
    second.shot("asked_to_go_back", whole_screen=True)
    if second.send("goback")["missing"]:
        second.send("goback", "Decline")
    says(second, "asked to go back")
    says(first, "asked to go back")
    first.send("crash")
    hears(second, "A crashed", f"Player{first.name} lost")  # the server waits a while whether the kerbal comes back


def tour_flight(games):
    """What B sees aboard, on the map, and when the connection ends. Needs --screenshots B --preset sharedbase."""
    first, second = games
    second.send("window", True)
    second.send("tour", "messages")
    station_with_both(games, crew=2)
    says(second, "came aboard")
    second.shot("aboard", whole_screen=True)
    second.send("map", "true", 900)
    time.sleep(2)
    second.shot("map", whole_screen=True)
    second.send("map", "false")
    second.send("control", "ask")
    wait("A is asked for the controls", 10, lambda: first.send("control", "questions"), first)
    time.sleep(1)
    says(second, "asks for the controls")
    first.send("control", "give", f"Player{second.name}")
    wait("B flies", 10, lambda: active(second)["control"] == f"Player{second.name}", second)
    time.sleep(1)
    says(second, "has the controls")
    says(first, "gave the controls")
    first.send("disconnect")
    time.sleep(3)
    says(second, "A left")
    server.process.kill()
    time.sleep(35)
    second.shot("server_gone", whole_screen=True)
    says(second, "the server is gone")
    print(f"     status: {second.send('status')['lmpStatus']!r}")
    server.start()
    for game in games:
        main_menu(game)
    second.shot("menu_after", whole_screen=True)
    for game in games:
        join(game)


def mouse_and_keys(games):
    """Holding Y or N answers a question of another player. Nothing else does: no tap, no letter in a text field, no Ctrl+Y in the editor, and no N while it
    moves the vessel. A window is where the player put it the last time, also on a larger screen, and with KSP's scale of the UI at 125 percent a click still
    hits what is drawn there. Needs --screenshots B."""
    first, second = games
    if second.headless:
        raise AssertionError("without graphics there is no window that gets a mouse and keys")
    chat = "Chat.ChatWindow"

    def place(window="StatusWindow"):
        return second.send("tour", "windows")[window]

    def question():
        asked_to_warp(first, second)

    def declined(what):
        """Without an answer a question ends, too, but then A hears something else."""
        hears(first, "B held N", f"Player{second.name} does not want to {what}", 5)

    def into_the_chat(scale=1):
        second.send("openwindow", chat, "true")
        time.sleep(1)
        x, y, width, height = place("ChatWindow")
        by_hand(second, "drag", round((x + width * 2 / 3) * scale), round((y + height - 25) * scale))

    second.send("window", True)
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
    second.send("draw", True)
    question()
    into_the_chat()
    by_hand(second, "type_keys", "YN")
    state, text = second.send("clock")["state"], second.send("tour", "field", chat, "_chatInputText")
    if state != "Proposed" or text != "yn":
        raise AssertionError(f"the chat has {text!r}, and the question is {state}")
    is_no_answer(second, "N", 1.5, [False, False], "holding N while B types", types=True)
    by_hand(second, "type_keys", "\x1b")
    first.send("rate", 0)  # nobody waits longer than 30 seconds for an answer
    wait("A takes the question back", 5, lambda: second.send("clock")["state"] == "Idle", second)
    question()
    is_no_answer(second, "Y", 0, [True, True], "a tap of Y")
    is_no_answer(second, "N", 0, [True, True], "a tap of N")
    is_no_answer(second, "Ctrl+Y", 1.5, [True, True], "Ctrl+Y")
    hold_key(second, "Y")
    wait("both warp", 10, lambda: all(game.send("clock")["state"] == "Warping" for game in games), second)
    print("     Y accepts", flush=True)
    first.send("rate", 0)
    wait("the warp ends", 20, lambda: second.send("clock")["rate"] == 1, second)
    question()
    ship = active(second)["id"]
    second.send("toggle", ship, "RCS")
    time.sleep(0.5)
    is_no_answer(second, "N", 0, [True, False], "a tap of N with RCS")
    is_no_answer(second, "N", 1.5, [True, False], "holding N with RCS")
    second.send("toggle", ship, "RCS")
    time.sleep(0.5)
    hold_key(second, "N")
    declined("warp now")
    print("     N declines", flush=True)

    save_together(first, games)
    question()
    first.send("hold", "QUICKLOAD", 1.5)
    wait("B is also asked to go back", 10, lambda: second.send("goback")["missing"] == [f"Player{second.name}"], second)
    time.sleep(1)
    hold_key(second, "N", 3)
    declined("go back")
    if second.send("clock")["state"] != "Proposed":
        raise AssertionError("one N answered both questions")
    hold_key(second, "N")
    declined("warp now")
    print("     with two questions N answers the one that came last, and then the other", flush=True)
    question()
    second.send("hold", "TIME_WARP_INCREASE", 0.1)
    wait("KSP's key for warp accepts too", 10, lambda: second.send("clock")["state"] == "Warping", second)
    first.send("rate", 0)
    wait("the warp ends", 20, lambda: second.send("clock")["rate"] == 1, second)

    x, y, *_ = place()
    by_hand(second, "drag", x + 60, y + 12, 700, 300, 460, 72)
    dragged = place()
    second.send("tour", "places")
    time.sleep(1)
    print(f"     dragged from {[x, y]} to {dragged}, and at the next start at {place()}", flush=True)
    if abs(dragged[0] - 400) > 10 or abs(dragged[1] - 60) > 10 or any(abs(a - b) > 1 for a, b in zip(dragged[:2], place()[:2])):
        raise AssertionError("the window is not where it was put")
    second.send("tour", "size", 1920, 1080)
    time.sleep(3)
    larger = place()
    second.send("tour", "size", 1280, 720)
    time.sleep(3)
    print(f"     on a larger screen at {larger}, and on the small one again at {place()}", flush=True)
    if abs(larger[0] - dragged[0] * (1920 - 320) / (1280 - 320)) > 2 or any(abs(a - b) > 1 for a, b in zip(dragged[:2], place()[:2])):
        raise AssertionError("the window is somewhere else on another screen")

    scale = second.send("tour", "scale", 1.25)
    time.sleep(1)
    into_the_chat(scale)
    by_hand(second, "type_keys", "Q")
    text = second.send("tour", "field", chat, "_chatInputText")
    second.send("tour", "scale", 1)
    second.send("tour", "forget")
    second.send("openwindow", chat, "false")
    if text != "ynnq":
        raise AssertionError(f"with larger windows the chat has {text!r}")
    print(f"     with KSP's UI at 125 percent, and LMP's at {scale}, the mouse and the keys reach the chat", flush=True)

    in_the_vab(first)
    first.send("build", SHIP)
    first.send("flyalong", "invite")
    rides_until(second, "is invited aboard", 10, lambda s: s["questions"])
    time.sleep(1)
    hold_key(second, "N")
    hears(first, "B held N", "does not come along", 5)
    rides_until(first, "can invite again", 10, lambda s: s["canInvite"])
    first.send("flyalong", "invite")
    rides_until(second, "is invited again", 10, lambda s: s["questions"])
    time.sleep(1)
    second.shot("invited", whole_screen=True)

    in_the_vab(second)
    second.send("partnew", "mk1pod.v2")
    to_space_center(first)  # nobody asks for a warp from the editor
    question()
    is_no_answer(second, "Ctrl+Y", 1.5, [True, True], "Ctrl+Y in the editor")
    hold_key(second, "Y")
    wait("both warp", 10, lambda: all(game.send("clock")["state"] == "Warping" for game in games), second)
    print("     Y accepts in the editor", flush=True)
    first.send("rate", 0)
    wait("the warp ends", 20, lambda: second.send("clock")["rate"] == 1, second)
    second.send("draw", False)


def keys_in_cabin(games):
    """In the cabin Y leaves the seat with FreeIva, and answers no question. N does, and outside the cabin Y does, too. Needs --screenshots B --mods
    FreeIva,ModuleManager."""
    first, second = games
    if second.headless:
        raise AssertionError("without graphics there is no window that gets keys")
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
    second.send("draw", True)
    second.send("iva")
    time.sleep(2)
    asked_to_warp(first, second)
    if not second.send("freeiva", "state")["buckled"]:
        raise AssertionError("B does not sit")
    is_no_answer(second, "Y", 1.5, [False, True], "Y in the cabin with FreeIva")
    if second.send("freeiva", "state")["buckled"]:
        raise AssertionError("Y did not reach FreeIva")
    hold_key(second, "N")
    hears(first, "B held N", f"Player{second.name} does not want to warp now", 5)
    hold_key(second, "Y", 0)
    second.send("flightview")
    time.sleep(2)
    asked_to_warp(first, second)
    hold_key(second, "Y")
    wait("both warp", 10, lambda: all(game.send("clock")["state"] == "Warping" for game in games), second)
    print("     outside the cabin Y accepts", flush=True)
    first.send("rate", 0)
    wait("the warp ends", 20, lambda: second.send("clock")["rate"] == 1, second)
    second.send("draw", False)


def agency_questions(games):
    """A asks B's agency whether it may dock, and then whether it may join. B sees each question in a small window and answers with a key.
    Needs --screenshots B --preset bases."""
    first, second = games
    if second.headless:
        raise AssertionError("without graphics nobody sees a question")
    restart_server(games, AgencyVesselOwnership="true", AgencyTrade="false")  # with trade nobody may launch parts that are not researched
    for game in games:
        to_orbit(game, 120)
    target, own = active(second)["id"], active(first)["id"]
    rendezvous(second, first)

    def is_asked():
        return "AgencyQuestionWindow" in second.send("tour", "windows")

    def answer(key):
        hold_key(second, key)
        wait("the question is gone", 5, lambda: not is_asked(), second)

    first.send("tour", "messages")
    for key, status in (("N", "Denied"), ("Y", "Granted")):
        first.send("agencysend", "RequestDock", own, target)
        second.send("draw", True)
        wait("B is asked whether A may dock", 15, is_asked, second)
        time.sleep(1)
        if key == "N":
            second.shot("dock_question", whole_screen=True)
        answer(key)
        wait(f"A's request is {status}", 10, lambda: first.send("dockanswers")[-1:] == [status], first)
        print(f"     B answers {key}, and A's request is {status}", flush=True)
    says(first, "asks to dock")

    second.send("draw", False)
    second.send("createagency", "Together")  # nobody can join the agency that a player has alone
    comes_back(second)
    second.send("draw", True)
    agency = second.send("agency")["id"]
    wait("A knows the agency", 15, lambda: agency in first.send("agency")["fundsOnServer"], first)
    first.send("joinagency", agency)
    wait("B is asked whether A may join", 15, is_asked, second)
    time.sleep(1)
    answer("Y")
    second.send("draw", False)
    comes_back(first)
    if first.send("agency")["id"] != agency:
        raise AssertionError("A is not in B's agency")
    print("     A is in B's agency", flush=True)


def tour_windows(games):
    """The windows that a player opens one after the other are inside the screen, on a small and on a large one. On the large one none lies on
    another, and the main window never moves. Needs --screenshots B --preset sharedbase."""
    first, second = games
    chat, markers, mission, goals, voice, agency, options = windows = [
        "Chat.ChatWindow", "Markers.MarkersWindow", "MissionControl.MissionControlWindow", "Logbook.LogbookWindow", "Voice.VoiceWindow",
        "Agency.AgencyWindow", "Options.OptionsWindow"]

    def overlap(a, b):
        return max(0, min(a[0] + a[2], b[0] + b[2]) - max(a[0], b[0])) * max(0, min(a[1] + a[3], b[1] + b[3]) - max(a[1], b[1]))

    def opened(where, *names):
        """Opens these windows and closes them after a picture."""
        for name in names:
            second.send("openwindow", name, "true")
            time.sleep(1)
        places = second.send("tour", "windows")
        print(f"     {where} {width}x{height}: {places}", flush=True)
        if where in ("space_center", "flight") or height == 720 and where != "again":  # more is too much to send
            second.shot(f"{where}_{height}", whole_screen=True)
        for name in names:
            second.send("openwindow", name, "false")
        time.sleep(0.5)
        if outside := {n: p for n, p in places.items() if p[0] < 0 or p[1] < 0 or p[0] + p[2] > width or p[1] + p[3] > height}:
            raise AssertionError(f"not inside the screen: {outside}")
        if places["StatusWindow"][:2] != [round(width * 0.9 - 320), round(height / 2 - 200)]:
            raise AssertionError(f"the main window has moved: {places['StatusWindow']}")
        on_each_other = [(a, b) for a in places for b in places if a < b and overlap(places[a], places[b])]
        if on_each_other and (width > 1280 or len(names) == 1):
            raise AssertionError(f"these lie on each other: {on_each_other}")

    second.send("window", True)
    second.send("draw", True)
    launch(first, "VAB/Jumping Flea.craft", "Runway")
    for width, height in ((1920, 1080), (1280, 720)):
        second.send("tour", "size", width, height)
        time.sleep(3)
        second.send("tour", "places")
        time.sleep(1)
        opened("space_center", chat, mission)
        for name in windows:
            opened(f"only_{name.split('.')[0]}", name) if name in (agency, options) else opened("again", name)
        in_the_vab(second)
        opened("editor", chat)
        launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
        opened("flight", chat, goals, voice)
        to_space_center(second)
    second.send("draw", False)


def upgrade_under_rocket(games):
    """A upgrades buildings in the space center while B's rocket or kerbal is there. KSP refuses that while it knows of the rocket, and LMP while
    B's launch loads: the new launch pad came up through the rocket. B's rocket stands there in one piece, also after a warp and when B left and
    came back. When it is gone the upgrade works, and the next rocket stands on the new launch pad. A flight in orbit hears of an upgrade too.
    Needs --preset sharedbase."""
    upgrader, pilot = games
    faults = []
    server.command(f"/setagencyfunds {upgrader.send('agency')['id']} 5000000")
    to_space_center(upgrader)
    time.sleep(2)

    def levels(building):
        return {game.name: game.send("levelof", building) for game in games}

    def upgrade(building, what):
        refused = upgrader.send("upgrade", building)
        time.sleep(3)
        print(f"     {what}: {'refused: ' + ' '.join(refused.split()) if refused else 'upgraded'}, {building} {levels(building)}", flush=True)
        return refused

    def rocket_stands(rocket, parts, what, seconds):
        """Watches the rocket in the games that are in a flight. The middle of the rocket is 2.1 m above the launch pad."""
        seen, flying = {}, [game for game in games if game.send("status")["scene"] == "FLIGHT"]
        until = time.time() + seconds
        while time.time() < until:
            for game in flying:
                there = vessels(game).get(rocket)
                place = (round(there["alt"], 1), there["parts"], there["situation"]) if there else "gone"
                if (places := seen.setdefault(game.name, []))[-1:] != [place]:
                    places.append(place)
        ground = {game.name: {what: at for what, at in game.send("ground", rocket).items() if what in ("above", "ground", "landedAt")} for game in flying
                  if rocket in vessels(game)}
        print(f"     {what}: {seen}, the ground {ground}", flush=True)
        for name, places in seen.items():
            heights = [place[0] for place in places if place != "gone"]
            if places[-1] == "gone" or places[-1][1] != parts or max(heights) - min(heights) > 6:
                faults.append(f"{what}, for {name}: {places}")

    def fresh():
        """Without the rocket, and both in the space center"""
        for game in games:
            to_space_center(game)
        server.clear()
        time.sleep(4)

    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    if not upgrade("LaunchPad", "B's rocket is on the launch pad"):
        faults.append("the launch pad was upgraded under the rocket")
    if not upgrade("LaunchPad", "the same again"):
        faults.append("the launch pad was upgraded under the rocket")
    fresh()
    launch(pilot, "VAB/Jumping Flea.craft", "Runway")
    upgrade("Runway", "B's rocket is on the runway")
    fresh()

    walk_from_space_center([pilot])
    go_to_door(pilot, "VehicleAssembly")
    kerbal = active(pilot)
    upgrade("VehicleAssemblyBuilding", "B's kerbal is at the door of the VAB")
    time.sleep(3)
    now = active(pilot)
    print(f"     B's kerbal was at {kerbal['alt']:.2f} m, {kerbal['eva']['state']}, and is at {now['alt']:.2f} m, {now['eva']['state']}, {now['situation']}", flush=True)
    if abs(now["alt"] - kerbal["alt"]) > 2:
        faults.append(f"the kerbal was moved from {kerbal['alt']:.1f} to {now['alt']:.1f} m")
    fresh()

    to_orbit(pilot, 120)
    upgrade("TrackingStation", "B is in orbit")
    to_space_center(pilot)
    time.sleep(2)
    print(f"     B is back in the space center: {(station := levels('TrackingStation'))}", flush=True)
    if station[upgrader.name] != station[pilot.name]:
        faults.append(f"B did not get the tracking station: {station}")
    fresh()

    pilot.send("launch", "VAB/Jumping Flea.craft", "LaunchPad")
    time.sleep(1)
    refused = upgrade("LaunchPad", "B's launch loads")
    if f"Player{pilot.name}" not in (refused or ""):
        faults.append(f"the launch pad could be upgraded while B's launch loads, or A does not read why not: {refused}")
    pilot.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    wait("the rocket is on the ground", 60, lambda: not active(pilot)["packed"], pilot)
    rocket, parts = active(pilot)["id"], active(pilot)["parts"]
    rocket_stands(rocket, parts, "after the launch", 10)
    print(f"     levels {levels('LaunchPad')}", flush=True)
    walk_from_space_center([upgrader])
    time.sleep(8)
    rocket_stands(rocket, parts, "A comes to look", 5)
    upgrader.send("rate", 4)
    wait("B is asked to warp", 10, lambda: pilot.send("clock")["state"] == "Proposed", pilot)
    pilot.send("rate", 1)
    wait("both warp", 10, lambda: all(game.send("clock")["state"] == "Warping" for game in games), pilot)
    time.sleep(1)
    upgrader.send("rate", 0)
    rocket_stands(rocket, parts, "after a warp", 12)
    to_space_center(pilot)
    time.sleep(3)
    print(f"     levels {levels('LaunchPad')}", flush=True)
    fly(pilot, rocket)
    rocket_stands(rocket, parts, "B left and came back", 10)
    fresh()
    if upgrade("LaunchPad", "the rocket is gone"):
        faults.append("the launch pad cannot be upgraded without a rocket on it")
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket_stands(active(pilot)["id"], active(pilot)["parts"], "the next launch", 5)
    if faults:
        raise AssertionError("; ".join(faults))


def goback_before_upgrade(games):
    """B's rocket stands on the launch pad at a restore point. When it is gone, A upgrades the launch pad and B launches another rocket. The host
    goes back: the launch pad has its old level for both, and the first rocket stands on it in one piece. Needs --preset
    sharedbase."""
    upgrader, pilot = games
    server.command(f"/setagencyfunds {upgrader.send('agency')['id']} 5000000")
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(pilot)
    time.sleep(3)
    server.command("/savepoint before the upgrade", "Restore point before the upgrade saved")
    for game in games:
        to_space_center(game)
    server.clear()
    time.sleep(4)
    if refused := upgrader.send("upgrade", "LaunchPad"):
        raise AssertionError(f"no upgrade: {refused}")
    time.sleep(2)
    launch(pilot, "VAB/Jumping Flea.craft", "LaunchPad")
    higher = active(pilot)["alt"]
    server.command("/goback before the upgrade", "All systems up and running")
    come_back(games)
    levels = [game.send("levelof", "LaunchPad") for game in games]
    fly(pilot, rocket["id"])
    time.sleep(5)
    walk_from_space_center([upgrader])
    time.sleep(8)
    now = [vessels(game).get(rocket["id"]) for game in games]
    print(f"     the rocket stood at {rocket['alt']:.1f} m, the one on the upgraded launch pad at {higher:.1f} m. Back again: levels {levels}, "
          f"{[(round(v['alt'], 1), v['parts'], v['situation']) if v else 'gone' for v in now]}", flush=True)
    if any(level["shown"] or level["stored"] for level in levels) or any(not v or v["parts"] != rocket["parts"] or abs(v["alt"] - rocket["alt"]) > 0.5 for v in now):
        raise AssertionError("the rocket does not stand on the launch pad of the restore point")


def warp_on_the_ground(games):
    """Two rockets stand on the launch pad and the runway while their players warp for a short time, with fast and with slow pictures, and one of the
    games hangs for some seconds at the beginning, in the middle or at the end. Both rockets stay where they stand, for both players."""
    first, second = games
    meters = math.pi / 180 * 600000

    def on_the_ground():
        launch(first, "VAB/Jumping Flea.craft", "Runway")
        launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
        time.sleep(5)
        second.shot("ground", whole_screen=True)  # the first whole frame, and the launch pad must not sink in it
        return [active(game)["id"] for game in games], [vessels(game) for game in games]

    def moved(now, start):
        """Meters along the ground and upwards"""
        return round(math.hypot(now["lat"] - start["lat"], now["lon"] - start["lon"]) * meters), round(now["alt"] - start["alt"])

    rockets, before = on_the_ground()
    wrong = []
    cases = [("fast pictures", 0, None), ("slow pictures", 40, None)] + [(when, 0, game) for when in ("beginning", "middle", "end") for game in games]
    for case, milliseconds, hangs in cases:
        other = first if hangs is second else second
        for game in games:
            game.send("slow", milliseconds)
        first.send("rate", 4)
        wait("B is asked to warp", 10, lambda: second.send("clock")["state"] == "Proposed", second)
        second.send("rate", 1)
        if case == "beginning":
            hangs.send("hang", 6)
        wait("the warp begins", 10, lambda: other.send("clock")["state"] == "Warping", other)
        time.sleep(0.75)
        if case == "middle":
            hangs.send("hang", 6)
        time.sleep(0.75)
        other.send("rate", 0)
        if case == "end":
            hangs.send("hang", 6)
        far = {}
        until = time.time() + 12
        while time.time() < until:
            for game, start in zip(games, before):
                for rocket, name in zip(rockets, ("A's rocket", "B's rocket")):
                    if rocket in (there := vessels(game)):
                        far.setdefault(f"{name} for {game.name}", set()).add(moved(there[rocket], start[rocket]))
        for game in games:
            game.send("slow", 0)
        worst = {who: max(places, key=lambda place: max(map(abs, place))) for who, places in far.items()}
        print(f"     {case}{f', {hangs.name} hangs' if hangs else ''}: meters along the ground and upwards {worst}, rate {[game.send('clock')['rate'] for game in games]}", flush=True)
        if len(worst) < 4 or any(abs(place) > 2 for pair in worst.values() for place in pair):
            wrong.append((case, hangs and hangs.name, worst))
            rockets, before = on_the_ground()
    if wrong:
        raise AssertionError(f"rockets moved while they warped on the ground: {wrong}")


@in_new_universe
def launch_together(games):
    """A and B click on launch at the same moment, and KSP gives both the same kerbal. One of them gets another kerbal. When only one is left at
    home, one of the two launches does not happen, and costs nothing. In a career with one agency everybody pays for the own rocket, the
    games and the server have the same funds, and B also launches while A's flight still loads. At last a kerbal dies, and then nobody has its
    lock. With agencies of their own they do not share kerbals or funds, so they only launch."""
    flea, a = "VAB/Jumping Flea.craft", games[0]
    agency = a.send("agency")["id"]
    shared = agency == games[1].send("agency")["id"] or a.send("agency")["funds"] is None
    career = a.send("agency")["funds"] is not None

    def rollouts():
        """What each launch has cost so far, as the server counts it."""
        return [float(after) - float(before) for before, after in
                re.findall(r"FundsUpdate .* before=(\S+) after=(\S+) reason=VesselRollout", server.log.read_text(errors="replace"))]

    def everybody_agrees():
        """All who are on the way, once each, and the funds."""
        in_flight = [game for game in games if game.send("status")["scene"] == "FLIGHT"]  # the overview does not list the craft
        crews = agree(in_flight, "all see the same craft", 30, lambda v: {i: sorted(x["crew"]) for i, x in v.items()})
        everybody = [kerbal for crew in crews.values() for kerbal in crew]
        states = [game.send("agency")["kerbals"] for game in games] if shared else []
        if len(everybody) != len(set(everybody)) or any(state[kerbal] != "Assigned" for state in states for kerbal in everybody):
            raise AssertionError(f"a kerbal is in two craft or not on the way: {crews}, {states}")
        if not (career and shared):
            print("     the funds are not compared, because the players do not share them")
            return
        server.command("/backup now", "Manual backup completed")
        stored = float(re.search(r"funds = (\S+)", (server.data / f"Universe/Agencies/{agency.replace('-', '')}/Scenarios/Funding.txt").read_text())[1])
        funds = [game.send("agency")["funds"] for game in games]
        print(f"     the games show {funds} funds, and the server has {stored}")
        if max(funds + [stored]) - min(funds + [stored]) > 1:
            raise AssertionError("the funds differ")

    def both_click(pause=0):
        for game in games:
            to_space_center(game)
        paid = len(rollouts())
        with concurrent.futures.ThreadPoolExecutor(2) as pool:
            wanted = list(pool.map(lambda job: time.sleep(job[0]) or job[1].send("launch", flea, job[2]), zip((0, pause), games, ("LaunchPad", "Runway"))))
        time.sleep(15 + pause)  # who does not fly comes back from the loading screen
        for game in games:
            game.until("a flight or the space center", 60, lambda s: s["scene"] == "FLIGHT" and s["flightReady"] or in_space_center(s))
        time.sleep(5)
        flying = {game.name: active(game)["crew"] for game in games if game.send("status")["scene"] == "FLIGHT"}
        prices = rollouts()[paid:]
        print(f"     both wanted {wanted}, {flying} fly, and the launches cost {prices}", flush=True)
        if shared and wanted[0] != wanted[1] and not pause:
            raise AssertionError("KSP did not give both the same kerbal, so this proves nothing")
        if not all(flying.values()) or career and shared and (len(prices) != len(flying) or max(prices) - min(prices) > 1):
            raise AssertionError(f"a craft without a crew, or a launch that was not paid or paid without a flight: {flying}, {prices}")
        everybody_agrees()
        for game in games:
            if game.name in flying:
                game.send("orbit", 120 + 30 * len(vessels(game)) + 15 * games.index(game))
                wait(f"{game.name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING", game)
        return flying

    for game in games:
        game.send("keepcrew", True)
    try:
        if career and shared:
            server.command(f"/setagencyfunds {agency} 200000")
            a.send("upgradeall", "now")  # or the astronaut complex has room for one more
            time.sleep(3)
            for _ in range(2):  # besides the four of a new universe
                kerbals = len(a.send("agency")["kerbals"])
                a.send("openastronauts")
                buildings_until(a, "the astronaut complex opens", 15, lambda s: s["screens"])
                time.sleep(1)
                a.send("hire")
                a.send("leavebuilding")
                wait("both have the new kerbal", 20, lambda: all(len(game.send("agency")["kerbals"]) == kerbals + 1 for game in games))
        both_click()
        if not shared:
            return
        if career:
            both_click(pause=1.5)
        to_orbit(a, 95, flea)
        if len(flying := both_click()) != 1:
            raise AssertionError(f"one kerbal was at home, and {flying} fly")
        alone = next(game for game in games if game.name in flying)
        lost = flying[alone.name][0]
        alone.send("crash")
        to_space_center(alone)

        def nobody_has_the_lock():
            locks = [lock for game in games for lock in game.send("world")["locks"] if lock.startswith(f"Kerbal - {lost} -")]
            return not locks and all(game.send("agency")["kerbals"][lost] in ("Dead", "Missing") for game in games)

        wait(f"{lost} is dead for both, and nobody has the lock", 20, nobody_has_the_lock)
    finally:
        for game in games:
            game.send("keepcrew", False)


def news_of_crew(games):
    """A launches. The news about A's crew reaches B's game right after B left a flight, when the game is saved and the old scene still runs.
    B knows it afterwards, too, and also that they are back after A recovered them. KSP reads all kerbals from the save at the end of loading,
    so B's game showed them at home."""
    a, b = games
    launch(b, "VAB/Jumping Flea.craft", "Runway")
    to_space_center(a)
    time.sleep(5)
    b.send("leavewithnews")
    a.send("launch", "VAB/Jumping Flea.craft", "LaunchPad")
    a.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    b.until("space center", 60, in_space_center)
    time.sleep(8)
    kerbal, = active(a)["crew"]

    def states():
        return [server.kerbals(a.send("agency")["id"])[kerbal]] + [game.send("agency")["kerbals"][kerbal] for game in games]

    seen = states()
    print(f"     {kerbal} is {seen} for the server, A and B")
    if set(seen) != {"Assigned"}:
        raise AssertionError(f"B's game does not know where {kerbal} is: {seen}")
    a.send("recover")
    a.until("space center", 60, in_space_center)
    wait(f"{kerbal} is at home for all", 20, lambda: set(states()) == {"Available"})


@in_new_universe
def outside_alone(games):
    """A climbs out on the launch pad while B is in the space center. B's game does not know yet who has the kerbal, and thinks for a moment
    that it is below the ground. Only A's game knows where it really is, but B's destroyed the kerbal and reported it as dead to everybody.
    Then B says so on purpose, and the kerbal is alive for all as soon as it is aboard again. At last nobody flies, and B's game thinks the same of
    the craft, which nobody has any more. Then it is gone, as in KSP alone."""
    a, b = games
    crew = launch(a, "VAB/Space Station Core.craft", "LaunchPad")
    station, kerbal, agency = active(a)["id"], crew[0], a.send("agency")["id"]
    to_space_center(b)
    time.sleep(3)

    def states(name=kerbal):
        return [server.kerbals(agency)[name]] + [game.send("agency")["kerbals"].get(name) for game in games]

    def there(vessel):
        return [vessel in game.send("world")["vessels"] for game in games]

    b.send("latelocks", 10)
    try:
        outside = a.send("eva", kerbal)
        wait("B has the kerbal", 10, lambda: outside in b.send("world")["vessels"], b)
        locks = b.send("belowground", outside)
    finally:
        time.sleep(12)
        b.send("latelocks", 0)
    print(f"     B knew these locks: {locks}. {kerbal} is {states()} for the server, A and B, and {there(outside)} there for A and B")
    if locks:
        raise AssertionError("B knew who has the kerbal, so this proves nothing")
    if set(states()) != {"Assigned"} or not all(there(outside)):
        raise AssertionError(f"{kerbal} stands outside and is {states()} for the server, A and B, there for A and B: {there(outside)}")

    b.send("saydead", kerbal)
    wait("the server believes it", 10, lambda: states()[0] == "Dead")
    a.send("stand", 6, 0, station)
    time.sleep(1)
    a.send("board", station)
    wait("the kerbal is aboard", 30, lambda: active(a)["id"] == station, a)
    try:
        wait("the kerbal is alive for all", 20, lambda: set(states()) == {"Assigned"})
    except TimeoutError as error:
        raise TimeoutError(f"{error}: {states()}") from None

    to_space_center(a)
    time.sleep(3)
    locks = b.send("belowground", station)
    if locks:
        raise AssertionError(f"somebody still has the craft: {locks}")
    wait("the craft that nobody has is gone for all, and its crew dead", 20,
         lambda: not any(there(station)) and {state for name in crew for state in states(name)} == {"Dead"})
    print(f"     the craft that nobody had is gone for all, and {crew} are dead")


@in_new_universe
def falls_alone(games):
    """Both leave a craft of A that falls into the atmosphere, and wait in the space center. Nobody has its locks there. As in KSP alone the craft
    burns up and its crew is dead, once, and for everybody, also after the server started again."""
    a, b = games
    crew = launch(a, "VAB/Jumping Flea.craft", "LaunchPad")
    craft, agency = active(a)["id"], a.send("agency")["id"]
    wait("B has the craft", 30, lambda: craft in b.send("world")["vessels"], b)
    a.send("fall")
    to_space_center(a)
    left = time.time()
    time.sleep(3)
    locks = [lock for game in games for lock in game.send("world")["locks"] if craft in lock]
    if locks:
        raise AssertionError(f"somebody still has the craft: {locks}")
    wait("the falling craft is gone for all", 300, lambda: not any(craft in game.send("world")["vessels"] for game in games))
    print(f"     nobody had it, and it burned up {time.time() - left:.0f} s later")

    def states():
        return [server.kerbals(agency)[crew[0]]] + [game.send("agency")["kerbals"].get(crew[0]) for game in games]

    lost = lambda: len(re.findall(rf"Mission log: .* lost {crew[0]}", server.log.read_text(errors="replace")))
    try:
        wait("the crew is dead for all", 20, lambda: set(states()) == {"Dead"} and lost())
        restart_server(games)
        time.sleep(5)
        if set(states()) != {"Dead"} or lost() != 1 or any(craft in game.send("world")["vessels"] for game in games):
            raise AssertionError("the craft or its crew is back, or it was lost twice")
    except (TimeoutError, AssertionError) as error:
        raise AssertionError(f"{error}: {crew[0]} is {states()} for the server, A and B, and was lost {lost()} times") from None


def news_in_order(games):
    """A tells a lot of news about one kerbal at once, and B and the server hear it in the same order. Then A sends 100
    versions of a craft at once. They leave in that order, and B and the server have the last one. When a kerbal leaves a craft, KSP makes it available and then
    assigned again. Sometimes B heard that the other way round, and the kerbal outside was at home in B's game."""
    a, b = games
    kerbal, count = "Bill Kerman", 500
    agency = a.send("agency")["id"]
    folder = next((f for f in (server.data / "Universe/Agencies").glob("*/Kerbals") if f.parent.name.replace("-", "") == agency.replace("-", "")),
                  server.data / "Universe/Kerbals")
    b.send("hearnews", kerbal)
    courage = a.send("tellnews", kerbal, count)
    try:
        wait("B hears everything", 30, lambda: len(b.send("hearnews")) >= count, b)
        heard = [int(number) for number in b.send("hearnews")]
        late = sum(number < before for before, number in zip(heard, heard[1:]))
        stored = int(float(re.search(r"^\s*brave = (\S+)", (folder / f"{kerbal}.txt").read_text(), re.M)[1]))
    finally:
        a.send("tellnews", kerbal, 1, courage)
    print(f"     B heard {len(heard)} news, {late} of them after a newer one. The last one is {heard[-1]} for B and {stored} for the server")

    launch(a, "VAB/Jumping Flea.craft", "LaunchPad")
    craft, versions = active(a)["id"], 100
    wait("B has the craft", 30, lambda: craft in b.send("world")["vessels"], b)
    a.send("rename", versions)
    wait("all versions are sent", 60, lambda: f"Number {versions}" in a.send("rename") and sum(n.startswith("Number") for n in a.send("rename")) >= versions, a)
    time.sleep(5)
    numbers = [int(name.split()[1]) for name in a.send("rename") if name.startswith("Number")]
    server.command("/backup now", "Manual backup completed")
    stored_craft = re.search(r"^name = (.*?)\s*$", (server.data / f"Universe/Vessels/{craft}.txt").read_text(errors="replace"), re.M)[1]
    older = sum(number < before for before, number in zip(numbers, numbers[1:]))
    names = [b.send("storedname", craft), stored_craft]
    print(f"     A sent {len(numbers)} versions of a craft, {older} of them after a newer one. The last one is {names[0]} for B and {names[1]} for the server")
    if late or heard[-1] != count or stored != count or older or set(names) != {f"Number {versions}"}:
        raise AssertionError(f"{late} news and {older} versions of a craft came after a newer one. The last ones are {heard[-1]} and {stored} instead of {count}, and {names}")


@in_new_universe


@in_new_universe
def breaks_up(games):
    """The booster of A's rocket and its fins explode in one moment, and the fins are gone before the server has heard what they were. The
    rest flies on into a higher orbit. Then the server starts again, and the rocket is still in that orbit with its crew. The server had waited
    for them, and stored nothing more about the rocket. Needs --preset bases."""
    a, b = games
    crew = launch(a, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(a)["id"]
    a.send("orbit", 200)
    wait("the rocket is in orbit", 30, lambda: active(a)["situation"] == "ORBITING" and not active(a)["packed"], a)
    time.sleep(5)
    print(f"     {a.send('breakup', 'solidBooster')} parts explode")
    time.sleep(3)
    a.send("orbit", 340)
    time.sleep(10)
    restart_server(games)

    def rockets():
        return {game.name: game.send("world")["vessels"].get(rocket) for game in games}

    wait("both know the rocket", 30, lambda: all(rockets().values()))
    time.sleep(3)
    seen = {name: (v["situation"], round(v["alt"] / 1000), sorted(v["crew"])) for name, v in rockets().items()}
    print(f"     after the restart: {seen}")
    if any(state != ("ORBITING", 340, sorted(crew)) for state in seen.values()):
        raise AssertionError(f"the rocket was in an orbit of 340 km with {crew}, and is {seen}")


@in_new_universe
def start_parts(games):
    """An agency still has the parts that every agency begins with after its first own technology: that of a new player, one that is founded
    later, after joining again, after a restart of the server, and where parts cost money. For --game-mode Science, --preset bases and
    --preset sharedbase."""
    parts, faults = ("mk1pod.v2", "solidBooster.sm.v2", "parachuteSingle", "evaJetpack"), []

    def check(what, *players):
        for game in players:
            known, locked = game.send("world")["career"]["technologies"], game.send("partslocked", *parts)
            print(f"     {what}: {game.name} has {known}, locked parts {locked}", flush=True)
            if "start" not in known or locked:
                faults.append(f"{what} {game.name} lacks {locked or 'nothing'} and has {known}")

    def research(game):
        server.command(f"/setagencyscience {game.send('agency')['id']} 100")
        time.sleep(2)
        game.send("openresearch")
        buildings_until(game, "R&D opens", 15, lambda s: s["here"] == "Research" and s["screens"])
        time.sleep(1)
        print(f"     {game.name} researches {game.send('study')[0]}")
        game.send("leavebuilding")
        buildings_until(game, "R&D is closed", 15, lambda s: s["here"] == "None" and not s["screens"])
        time.sleep(1)
        game.send("disconnect")
        join(game)

    a, b = games
    check("at first", a, b)
    research(b)
    check("after the first technology", b)
    try:
        launch(b, "VAB/Jumping Flea.craft", "LaunchPad")
    except RuntimeError as error:
        faults.append(f"{b.name} cannot launch a craft of these parts: {error}")
    a.send("createagency", "Founded later")
    comes_back(a)
    research(a)
    check("in an agency that was founded later", a)
    restart_server(games)
    check("after a restart of the server", a, b)
    if a.send("agency")["funds"] is not None:
        config = server.config()
        config["GameplaySettings.xml"] = config["GameplaySettings.xml"].replace(b"<BypassEntryPurchaseAfterResearch>true<", b"<BypassEntryPurchaseAfterResearch>false<")
        restart_server(games, new_universe=True, config=config)
        check("where parts cost money", a, b)
        research(b)
        check("where parts cost money, after the first technology", b)
    if faults:
        raise AssertionError("; ".join(faults))


def career_lasts(games):
    """In one shared career A upgrades all buildings and begins a strategy, B researches something and gives back the part of a contract, and B's
    rocket stands on the upgraded launch pad. A joins again, B gets another part, and then the server starts again. Both games still have the
    same career each time, and the rocket stands there in one piece. The pad was lower after joining, and the rocket fell. Needs --preset
    sharedbase."""
    first, second = games
    for what, amount in (("funds", 1000000), ("science", 100), ("rep", 500)):
        server.command(f"/setagency{what} {first.send('agency')['id']} {amount}")
    first.send("upgradeall", "now")
    time.sleep(3)
    first.send("openadministration")
    buildings_until(first, "the administration opens", 15, lambda s: s["here"] == "Administration" and s["screens"])
    time.sleep(1)
    print(f"     A begins {first.send('beginstrategy')}")
    first.send("leavebuilding")
    buildings_until(first, "the administration is closed", 15, lambda s: s["here"] == "None" and not s["screens"])
    second.send("openresearch")
    buildings_until(second, "R&D opens", 15, lambda s: s["here"] == "Research" and s["screens"])
    time.sleep(1)
    second.send("study")
    second.send("leavebuilding")
    buildings_until(second, "R&D is closed", 15, lambda s: s["here"] == "None" and not s["screens"])
    for lent in (True, False):
        second.send("experimentalpart", "solidBooster.v2", lent)
        time.sleep(1)
    launch(second, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = active(second)
    walker = walk_from_space_center([first])[first.name]["id"]
    time.sleep(5)

    def same_career(what, expected=None):
        seen = []

        def same():
            seen[:] = [game.send("world")["career"] for game in games]
            for career in seen:
                career["funds"], career["science"], career["reputation"] = (round(career[key], 1) for key in ("funds", "science", "reputation"))
                career["milestones"] = {path: state.split(",")[0] for path, state in career["milestones"].items()}
            return seen[0] == seen[1] and seen[0] == (expected or seen[0])

        try:
            wait(f"the same career {what}", 20, same)
        except TimeoutError as error:
            raise TimeoutError(f"{error}: {[{key: value for key, value in career.items() if value != (expected or seen[1])[key]} for career in seen]}") from None
        print(f"     {what}: {seen[0]['funds']} funds, {seen[0]['science']} science, {len(seen[0]['technologies'])} technologies, buildings "
              f"{sorted(set(seen[0]['buildings'].values()))}, strategies {seen[0]['strategies']}, parts of contracts {seen[0]['experimentalParts']}", flush=True)
        return seen[0]

    def rocket_stands(what):
        for game in games:
            wait(f"{game.name} has the rocket", 30, lambda: rocket["id"] in vessels(game), game)
        now = [vessels(game)[rocket["id"]] for game in games]
        if any(v["parts"] != rocket["parts"] or v["crew"] != rocket["crew"] or abs(v["alt"] - rocket["alt"]) > 1 for v in now):
            raise AssertionError(f"{what} the rocket is {now} and was {rocket}")

    before = same_career("at first")
    if set(before["buildings"].values()) != {1} or len(before["technologies"]) < 2 or not before["strategies"] or before["experimentalParts"]:
        raise AssertionError(f"nothing was upgraded or researched, so this proves nothing: {before}")
    first.send("disconnect")
    join(first)
    same_career("after A joined again", before)
    fly(first, walker)
    time.sleep(8)  # A's game puts the rocket on its own launch pad
    rocket_stands("after A joined again")
    same_career("with A on foot again", before)
    second.send("experimentalpart", "solidBooster.v2", True)
    before["experimentalParts"] = {"solidBooster.v2": 1}
    same_career("with a part of a contract", before)
    restart_server(games)
    same_career("after a restart of the server", before)
    fly(first, walker)
    fly(second, rocket["id"])
    time.sleep(8)
    rocket_stands("after a restart of the server")


@in_new_universe
def random_play(games, what="1-25"):
    """The games do ordinary things in a random order, and after every step all of them and the server must know the same world. Its name can
    carry the seed and the number of steps, or the steps themselves: random_play-7-40. See play.py."""
    import play
    play.run(sys.modules[__name__], games, what)


@in_new_universe
@players(3)
def random_three(games, what="1-25"):
    """The same with three players."""
    random_play(games, what)


@in_new_universe
def random_career(games, what="1-160"):
    """A long career, about an hour. The server starts again after every 20 steps. Needs --preset sharedbase (or bases)."""
    import play
    play.run(sys.modules[__name__], games, what, server_every=20)


SCENARIOS = {f.__name__: f for f in (
    stages_out_of_sight, lost_part,
    connect, eva, freeiva, plume, docking, undock_at_once, undock_and_take_over, claw, claw_agencies, claw_slow_line, claw_and_hang, dock_slow_line,
    hang_beside, watch_beside, rejoin, restart, warp, bases, sharedbase, evamoves, walkaround, dlc, docked_vessel_removed, dock_to_unmanned, rejoin_docked, dock_behind, dock_refused, seat,
    seat_and_gone, action_groups, aboard, copilot, board, split, delay, repack, walk_unpaid, gestures, rover, rover_goes_back, paid_seat, at_once,
    mun, missing_part, fairings, hidden_craft, regroup, presets, same_mods, guests, burns_up, three_meet, three_on_foot, three_warp,
    three_docking, three_aboard, three_agencies, two_against_one, shared_milestones, late_meeting, assemblies, fast, goback,
    quicksave, quicksave_aboard, quicksave_alone, fasttime, goals, samekerbal, spacewalk, props, unheard, onekerbal,
    board_and_split, steam, steam_password, steam_cold, host_without_lock, host, host_goes_back, maneuvers, hidden_plan, markers,
    mission_control, build_together, build_large, own_sites, pad_in_use, pad_is_free_again, host_updates, voice, voice_aboard, voice_agencies, hatch,
    three_hatch, experiments, board_docked, board_docked_to, board_refused, board_dropped, roles, revert_to_editor,
    revert_to_launch, revert_beside, revert_with_tooling, doors, buildings, buildings_unpaid, leave_buildings, while_in_vab,
    stolen_thread, languages, danish, danish_together, danish_agencies, launch_together, news_of_crew, outside_alone, falls_alone, news_in_order, career_lasts, random_play,


    stolen_thread, languages, danish, danish_together, danish_agencies, launch_together, news_of_crew, start_parts, breaks_up, career_lasts, random_play,
    random_three, random_career, kk_ground, kk_base, kk_parked, kk_pad_in_use, kk_missing, kk_career, kk_own_base, kk_edited,
    typing_and_clicks, other_mods, speed_alone, speed_station, speed_ground, speed_three, speed_hundred, speed_voice, speed_windows, garbage,
    ladder_end, tour_menu, tour_ground, tour_flight, tour_windows, mouse_and_keys, keys_in_cabin, agency_questions,
    report, report_without_the_other, report_while_typing,
    fly_along, fly_along_home, come_aboard, three_fly_along, fly_along_apart, build_and_fly, fly_along_waits, fly_along_left, three_watch,
    warp_on_the_ground, upgrade_under_rocket, goback_before_upgrade,
    ready_numbers, ready_cubes, ready_fall, ready_hop, ready_try, ready_lift, ready_lift_far, first_walk, first_science, first_career, first_missions, first_mistakes,
    first_orbit, first_station, first_mun, first_mun_by_map, first_mun_landing, mission_pages)}


def scenario(name):
    """A name can carry an argument: random_play-7-40."""
    return SCENARIOS[name.split("-", 1)[0]]


def needed_players(name):
    return getattr(scenario(name), "players", 2)


def preset_mistakes(names, preset):
    """The scenarios among these that say they need another preset."""
    needs = {name: re.search(r"Needs\s+--preset (\w+)(?: \(or (\w+)\))?", scenario(name).__doc__ or "") for name in names}
    return [f"{name} needs --preset {need[1]}" for name, need in needs.items() if need and preset not in filter(None, need.groups())]


def health(games):
    """Memory and the number of exceptions so far, to see whether they grow during a soak run."""
    report = ""
    for game in games:
        status = Path(f"/proc/{game.process.pid}/status")
        memory = next((int(line.split()[1]) // 1024 for line in status.read_text().splitlines() if line.startswith("VmRSS")), 0) \
            if status.exists() else 0
        exceptions = (game.install / "KSP.log").read_text(errors="replace").count("\n[EXC ")
        report += f"  {game.name}: {memory} MB, {exceptions} exceptions"
    return report


def run(names, instances, mods, headless, screenshots_of, source, zips, game_mode, preset, rounds, ping):
    run_dir = REPO / "tools/gametest/runs" / datetime.now().strftime("%Y%m%d-%H%M%S")
    run_dir.mkdir(parents=True)
    print("run", run_dir, flush=True)
    build(source)
    if any(name.startswith("host") for name in names) and not zips:
        build_host(source)
    global server, release
    release = run_dir / "release"
    if "host_updates" in names:
        build_release(source, release)
    lock = one_run_at_a_time()
    for port in (PORT, SERVER_PORT):
        nobody_listens_on(port)
    print("started", datetime.now().strftime("%H:%M:%S"), flush=True)
    add_missing(instances)
    mod_set.fetch_missing([mod.split("@")[0] for mod in mods], ROOT / "mods")
    for name in instances:
        deploy(name, [mod.split("@")[0] for mod in mods if "@" not in mod or mod.endswith(f"@{name}")], source, zips)
    if any(name.startswith("host") for name in names):
        deploy_host(instances[0], source, zips)
    if "host_updates" in names and not WINDOWS:
        add_dotnet_framework()
    if not WINDOWS and os.geteuid() == 0:  # builds in other checkouts slow the games down until the connection times out
        os.nice(-10)
        if os.path.exists("/proc/self/autogroup"):  # otherwise the kernel gives every shell session the same share
            Path("/proc/self/autogroup").write_text("-10")
    display = None
    if not WINDOWS:  # KSP wants a window even in batch mode
        os.environ["DISPLAY"] = ":99"
        display = subprocess.Popen(["Xvfb", ":99", "-screen", "0", "1920x1200x24"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        wait("the display starts", 10, Path("/tmp/.X11-unix/X99").exists)
    server, games, failed = Server(run_dir, source, zips, game_mode, preset, SERVER_PORT if ping else PORT), [], False
    internet = ping and subprocess.Popen([sys.executable, str(REPO / "tools/gametest/internet.py"), str(PORT), str(SERVER_PORT), str(ping), "1"], stdout=subprocess.PIPE)
    try:
        if internet and internet.stdout.readline().strip() != b"listens":
            raise RuntimeError("internet.py cannot pass on the packets, see above")
        for name in instances:
            games.append(Game(name, run_dir, headless and name != screenshots_of, name == screenshots_of))
            # Two instances that read the same hard-linked DLL at the same moment get a sharing violation.
            time.sleep(4)
        config = None
        for number, name in enumerate([*names, *names[1:] * (rounds - 1)]):
            started = time.time()
            try:
                if name != names[0]:
                    config = config or server.config()
                    begin_like_the_first(games, config, number > 1 and getattr(scenario(name), "in_new_universe", False))
                scenario(name)(games if name == "connect" else games[:needed_players(name)], *name.split("-", 1)[1:])
                print(f"PASS {name} {time.time() - started:.0f} s{health(games) if rounds > 1 else ''}", flush=True)
            except Exception as error:
                failed = True
                print(f"FAIL {name} {time.time() - started:.0f} s: {str(error) or repr(error)}", flush=True)
                if name == "connect" or any(game.process.poll() is not None for game in games):
                    break
    finally:
        for game in games:
            game.stop()
        server.stop()
        if internet:
            internet.kill()
        if not WINDOWS:
            # The next run starts as soon as the lock is free, so nothing of this one may be left.
            subprocess.run(["wineserver", "-k"], env=game_environment())
            subprocess.run(["wineserver", "-w"], env=game_environment(), timeout=30)
        if display:
            display.terminate()
            display.wait(10)
        if lock:
            lock.close()
        shutil.rmtree(release, ignore_errors=True)
    return failed


def main():
    # Whoever ends a run ends its games as well: they would be in the installs of the next one. A shell lets a run in the background ignore Ctrl+C.
    signal.signal(signal.SIGTERM, lambda *_: sys.exit("ended from outside"))
    signal.signal(signal.SIGINT, signal.default_int_handler)
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["setup", "run"])
    parser.add_argument("scenarios", nargs="*")
    parser.add_argument("--instances", help="the test installs to use, by default A,B and as many more as the scenarios need")
    parser.add_argument("--mods", default="", help="folders in the test root's mods folder, comma-separated, or all: "
                        "the mods of the players, see mods.py. FreeIva@A is only for A")
    parser.add_argument("--preset", help="start the server with this preset, see Documentation/Presets.md")
    parser.add_argument("--zips", type=Path, metavar="DIR", help="install the client and the server from the zips in this folder, "
                        "which Scripts/package.sh made of the same commit")
    parser.add_argument("--source", type=Path, default=REPO, metavar="DIR",
                        help="take the client and server from this checkout, for example plain LunaMultiplayer")
    parser.add_argument("--game-mode", choices=["Sandbox", "Science", "Career"], default="Sandbox")
    parser.add_argument("--headless", action="store_true", help="no window and no graphics device; skips screenshots")
    parser.add_argument("--screenshots", metavar="NAME", help="for a machine without a graphics card: this instance draws, "
                                                              "but only its screenshots. Choose the one that watches (B)")
    parser.add_argument("--rounds", type=int, default=1, help="soak run: repeat all scenarios after the first so many times, and "
                                                              "print memory and exceptions")
    parser.add_argument("--ping", type=int, default=0, metavar="MS", help="play as over the internet, with this ping and 1 percent lost packets")
    parser.add_argument("--no-idle-check", action="store_true")
    parser.add_argument("--check", action="store_true", help="only say whether the scenarios exist and fit the preset")
    parser.add_argument("--wait-idle", type=float, default=0, metavar="HOURS", help="wait this long for the PC to be idle")
    args = parser.parse_args()
    if unknown := {name.split("-", 1)[0] for name in args.scenarios} - set(SCENARIOS):
        sys.exit(f"There is no scenario {', '.join(sorted(unknown))}")
    instances = args.instances.split(",") if args.instances else list("ABC"[:max([2, *map(needed_players, args.scenarios)])])
    if args.command == "setup":
        setup(instances)
        return
    if mistakes := preset_mistakes(args.scenarios, args.preset):
        sys.exit("\n".join(mistakes))
    if args.check:
        return
    deadline = time.time() + args.wait_idle * 3600
    while not args.no_idle_check and idle_seconds() < IDLE_SECONDS and time.time() < deadline:
        time.sleep(10)
    if not args.no_idle_check and idle_seconds() < IDLE_SECONDS:
        sys.exit(f"The PC was used {idle_seconds():.0f} s ago; not starting the game.")
    sys.exit(run(args.scenarios, instances, mod_set.chosen(m for m in args.mods.split(",") if m),
                 args.headless or not WINDOWS, args.screenshots, args.source.resolve(), args.zips and args.zips.resolve(), args.game_mode, args.preset, args.rounds, args.ping))


if __name__ == "__main__":
    main()

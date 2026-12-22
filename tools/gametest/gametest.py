"""Runs scenarios in real KSP instances against a local LMP server (test levels 3 and 4 in docs/WORKFLOW.md).

    python tools/gametest/gametest.py setup            create the test installs A and B
    python tools/gametest/gametest.py run connect eva  build, start server and games once, run the scenarios in that order

Windows: the installs are hard links to the Steam install plus real copies of everything KSP writes, so the Steam install
and its saves stay untouched. The games start only when the PC has been idle for ten minutes (--no-idle-check to override).
Linux: Scripts/setup-game.sh prepares everything. The Windows game runs in Wine without graphics. With --screenshots B
the CPU draws the screenshots of B.
"""
import argparse
import contextlib
import ctypes
import functools
import json
import math
import os
import shutil
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
WINDOWS = os.name == "nt"
ROOT = Path(os.environ.get("KSP_TEST_ROOT", Path.home() / "KSP-TestInstalls"))
STEAM = Path(os.environ.get("KSP_DIR", r"C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program" if WINDOWS
                            else ROOT / "ksp"))
WINE = [] if WINDOWS else ["wine"]
PORT = 8931
IDLE_SECONDS = 600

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
            if name in ("HOME", "PATH", "DISPLAY", "LANG") or name.startswith("HARNESS_")}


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
        link = os.link if WINDOWS or name == names[0] else shutil.copy2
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
        print(f"{name}: {install}")


def build(source):
    frameworks = source / "External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"
    for project, options in {source / "Server/Server.csproj": [],
                             source / "LmpClient/LmpClient.csproj": [f"-p:TargetFrameworkRootPath={frameworks}"],
                             REPO / "tools/gametest/Harness/Harness.csproj": [f"-p:Client={source / 'LmpClient/bin/Release'}"]}.items():
        result = subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-v", "q", "-nologo", *options], cwd=source,
                                capture_output=True, text=True)
        if result.returncode:
            errors = {line.strip() for line in result.stdout.splitlines() if " error " in line}
            sys.exit(f"{project} does not build:\n" + "\n".join(sorted(errors)[:20]))


def deploy(name, mods, source):
    data = ROOT / name / "GameData"
    for old in data.iterdir():
        if old.name not in ("Squad", "SquadExpansion"):
            shutil.rmtree(old) if old.is_dir() else old.unlink()
    for mod in mods:
        shutil.copytree(ROOT / "mods" / mod, data, dirs_exist_ok=True)
    luna = data / "LunaMultiplayer"
    shutil.copytree(source / "External/Dependencies/Harmony/000_Harmony", data / "000_Harmony", dirs_exist_ok=True)
    shutil.copytree(source / "LmpClient/bin/Release", luna / "Plugins", ignore=shutil.ignore_patterns("Harmony"))
    for folder, target in {"Resources/Icons": "Icons", "Resources/Flags": "Flags", "Localization/XML": "Localization",
                           "ModuleStore/XML": "PartSync"}.items():
        shutil.copytree(source / "LmpClient" / folder, luna / target)
    (luna / "Button").mkdir()
    for png in (source / "LmpClient/Resources").glob("*.png"):
        shutil.copy2(png, luna / "Button")
    (data / "LmpTestHarness").mkdir(exist_ok=True)
    harness = REPO / "tools/gametest/Harness/bin/Release/net472"
    shutil.copy2(harness / "LmpTestHarness.dll", data / "LmpTestHarness")
    if not (luna / "Plugins/Newtonsoft.Json.dll").exists():  # plain LunaMultiplayer
        shutil.copy2(harness / "Newtonsoft.Json.dll", data / "LmpTestHarness")
        for library in (REPO / "External/KSPRuntime").glob("*.dll"):
            shutil.copy2(library, data / "LmpTestHarness")
    (luna / "Data").mkdir()
    (luna / "Data/settings.xml").write_text(
        f"<SettingStructure><PlayerName>Player{name}</PlayerName><DisclaimerAccepted>true</DisclaimerAccepted>"
        "</SettingStructure>")


class Server:
    def __init__(self, run_dir, source):
        data = run_dir / "server"
        (data / "Config").mkdir(parents=True)
        for kind, body in {
            "Connection": f"<ListenAddress>127.0.0.1</ListenAddress><Port>{PORT}</Port><Upnp>false</Upnp>",
            "MasterServer": "<RegisterWithMasterServer>false</RegisterWithMasterServer>",
            "Website": "<EnableWebsite>false</EnableWebsite>",
            # Vessels inside the safety bubble around a launch site are not sent to the other players.
            "General": "<ServerName>gametest</ServerName><ModControl>false</ModControl>"
                       "<SafetyBubbleDistance>0</SafetyBubbleDistance><TerrainQuality>Default</TerrainQuality><NumberOfAsteroids>0</NumberOfAsteroids>"
                       "<NumberOfComets>0</NumberOfComets>",
        }.items():
            (data / "Config" / f"{kind}Settings.xml").write_text(
                f"<{kind}SettingsDefinition>{body}</{kind}SettingsDefinition>")
        self.log = run_dir / "server.log"
        self.process = subprocess.Popen(
            ["dotnet", str(source / "Server/bin/Release/net10.0/Server.dll"), "--data-directory", str(data)],
            cwd=source / "Server/bin/Release/net10.0", stdin=subprocess.PIPE,
            stdout=self.log.open("w"), stderr=subprocess.STDOUT)
        wait("server start", 60, lambda: "All systems up and running" in self.log.read_text(errors="replace"))

    def clear(self):
        """Removes every vessel around the space center, so the next scenario finds the launch sites empty."""
        self.process.stdin.write(b"/nukeksc\n")
        self.process.stdin.flush()
        time.sleep(2)

    def stop(self):
        self.process.kill()


class Game:
    def __init__(self, name, run_dir, headless=False, only_screenshots=False):
        self.name, self.run_dir, self.seq, self.headless = name, run_dir, 0, headless
        self.install = ROOT / name
        self.harness = self.install / "harness"
        shutil.rmtree(self.harness, ignore_errors=True)
        self.harness.mkdir()
        self.process = subprocess.Popen(
            [*WINE, str(self.install / "KSP_x64.exe"), "-popupwindow", "-screen-fullscreen", "0", "-screen-width", "1280",
             "-screen-height", "720", "-logFile", str(run_dir / f"{name}.player.log"),
             *(["-batchmode", "-nographics"] if headless else []), *(["-force-glcore"] if only_screenshots else [])],
            cwd=self.install, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            env={**game_environment(), "WINEDEBUG": "-all", "HARNESS_ONLY_SCREENSHOTS": str(int(only_screenshots))})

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
        source = self.harness / f"{name}.png"
        wait(f"{self.name} screenshot", 180, lambda: source.exists() and source.stat().st_size > 0, self)
        time.sleep(0.5)
        shutil.copy2(source, self.run_dir)

    def stop(self):
        if self.process.poll() is None:
            self.process.kill()
            self.process.wait()
        log = self.install / "KSP.log"
        if log.exists():
            shutil.copy2(log, self.run_dir / f"{self.name}.KSP.log")


def one_run_at_a_time():
    """Several checkouts share the test installs. The lock ends with this process."""
    if WINDOWS:
        return None
    import fcntl
    lock = (ROOT / "run.lock").open("w")
    fcntl.flock(lock, fcntl.LOCK_EX)
    return lock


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

def in_space_center(status):
    if status["lmp"] == "Disconnected":
        raise RuntimeError("the connection ended, see server.log for the reason")
    return status["scene"] == "SPACECENTER" and status["lmp"] == "Running"


def connect(games):
    """Every game joins the server and sees the other players."""
    for game in games:
        game.until("main menu", 300, lambda s: s["scene"] == "MAINMENU")
        time.sleep(3)
        game.send("connect", "127.0.0.1", PORT)
        time.sleep(3)
        game.until("space center", 120, in_space_center)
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


def launch(game, craft, site):
    """Launches from the space center. One player at a time, or both get the same kerbal."""
    to_space_center(game)
    crew = game.send("launch", craft, site)
    game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    time.sleep(2)
    return crew


def see(game, vessel):
    """How this game shows the vessel, or None."""
    return next((v for v in game.send("dump")["vessels"] if v["id"] == vessel), None)


def stand_up(game, kerbal, north, east=0, beside=None):
    """Puts the active kerbal on the ground, beside itself or another vessel."""
    wait("physics starts for the kerbal", 60, lambda: not see(game, kerbal)["packed"], game)
    states = []

    def on_the_ground():
        if len(states) % 12 == 0:
            game.send("stand", *((north, east, beside or kerbal) if not states else (0, 0)))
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
    walker.send("hold", "EVA_back", 6)  # away from the rocket it just climbed down
    samples = []
    for _ in range(12):
        time.sleep(0.4)
        samples.append((see(walker, kerbal), see(watcher, kerbal)))
    for game in games:
        game.shot("eva")
    time.sleep(3)
    samples.append((see(walker, kerbal), see(watcher, kerbal)))
    (walker.run_dir / "eva.json").write_text(json.dumps(samples, indent=1))

    walked = meters(samples[0][0], samples[-1][0])
    apart = meters(*samples[-1])
    clips = [[sample["eva"]["clip"] for sample in pair] for pair in samples]
    steady = [clip for before, clip in zip(clips, clips[1:]) if clip[0] == before[0]]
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


LOOKS = ("clip", "jetpack", "thrusters", "lamp", "helmet", "neckRing", "visor")


def looks_the_same(owner, watcher, kerbal, what, **expected):
    """Waits until the kerbal does the expected thing for its owner and the watcher shows it the same way."""
    seen = {}

    def same():
        for game in (owner, watcher):
            seen[game.name] = {look: see(game, kerbal)["eva"][look] for look in LOOKS}
            if (seen[game.name]["clip"] or "").startswith("idle_"):  # KSP plays one now and then; the list of movements compares them
                seen[game.name]["clip"] = "idle"
        mine, theirs = seen[owner.name], seen[watcher.name]
        return mine == theirs and all(mine[look] in (value if isinstance(value, tuple) else (value,)) for look, value in expected.items())

    try:
        wait(what, 15, same, watcher)
    except TimeoutError as error:
        raise TimeoutError(f"{error}: expected {expected}, seen {json.dumps(seen)}") from None
    print(f"     {what}: {seen[watcher.name]['clip']}", flush=True)


def movements(game, kerbal, shortest):
    """The animations in the order they were played, without those that were only passed through."""
    changes = game.send("recorded").get(kerbal, [])
    ends = [at for at, _ in changes[1:]] + [float("inf")]
    return [(at, clip) for (at, clip), end in zip(changes, ends) if end - at >= shortest]


def evamoves(games):
    """A's kerbal does what a kerbal can do at a launch pad, and B's kerbal stands beside it and sees the same.
    Then B takes over the kerbal, and A sees it walk."""
    owner, watcher = games
    launch(watcher, "VAB/Jumping Flea.craft", "Runway")
    launch(owner, "VAB/Jumping Flea.craft", "LaunchPad")
    rocket = next(v["id"] for v in owner.send("dump")["vessels"] if v["active"])
    spectator = watcher.send("eva")
    time.sleep(2)
    stand_up(watcher, spectator, 6)
    wait(f"{watcher.name} loads the rocket", 30, lambda: see(watcher, rocket) and see(watcher, rocket)["loaded"], watcher)
    stand_up(watcher, spectator, 4, 6, rocket)
    beside = meters(see(watcher, spectator), see(watcher, rocket))
    if beside > 20:
        raise AssertionError(f"the kerbal that watches is {beside:.0f} m away")
    kerbal = owner.send("eva")
    wait(f"{watcher.name} sees the kerbal", 15, lambda: see(watcher, kerbal) and see(watcher, kerbal)["loaded"], watcher)
    same = functools.partial(looks_the_same, owner, watcher, kerbal)

    try:
        same("holds on to the ladder", clip="ladder_idle")
        watcher.send("look", kerbal, 4)
        watcher.shot("evaladder", whole_screen=True)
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

        owner.send("hold", "EVA_Lights", 0.1)
        same("lamp on", lamp=True)
        owner.send("hold", "EVA_Helmet", 0.1)
        same("helmet off", helmet=False)
        watcher.shot("evahelmet")
        owner.send("hold", "EVA_Helmet", 0.1)
        same("helmet on", helmet=True)
        owner.send("hold", "EVA_Lights", 0.1)
        same("lamp off", lamp=False)

        owner.send("hold", "EVA_TogglePack", 0.1)
        same("jetpack out", clip="jp_idle", jetpack=True)
        watcher.shot("evajetpack")
        with holding(owner, "EVA_back"):
            same("walks back with the jetpack", clip="jp_wkC_backwards")
        same("stops", clip="jp_idle")
        with holding(owner, "EVA_right"):
            same("side step with the jetpack", clip="jp_wkC_sideRight")
        same("stops", clip="jp_idle")
        with holding(owner, "EVA_Pack_up"):
            same("rises with the jetpack", clip="jp_suspended", thrusters=["Y+"])
        wait("the kerbal is down again", 30, lambda: see(owner, kerbal)["eva"]["state"].startswith("Idle (Grounded)"), owner)
        owner.send("hold", "EVA_TogglePack", 0.1)
        same("jetpack in", clip="idle", jetpack=False)

        for game in games:
            game.send("gravity", 0.16)
        with holding(owner, "EVA_forward"):
            same("walks in low gravity", clip="wkC_loG_forward")
        for game in games:
            game.send("gravity", 1)
        same("stands in normal gravity", clip="idle")
    finally:
        played = [movements(game, kerbal, 0) for game in games]
        (owner.run_dir / "evamoves.json").write_text(json.dumps(dict(zip([g.name for g in games], played)), indent=1))

    mine, theirs = (movements(game, kerbal, 0.3) for game in games)
    missing = {"ladder_down", "ladder_up", "jumpStill_start"} - {clip for _, clip in theirs}
    if missing:
        raise AssertionError(f"{watcher.name} did not see {missing}, see evamoves.json")
    if [clip for _, clip in mine] != [clip for _, clip in theirs]:
        raise AssertionError(f"other movements or another order, see evamoves.json:\n{mine}\n{theirs}")
    arms = [[clip for _, clip in movements(game, f"{kerbal} arms", 0)] for game in games]
    if arms != [["openJetpack", "closeJetpack"]] * 2:
        raise AssertionError(f"the arms of the jetpack moved differently: {arms}")
    delays = [seen - done for (done, _), (seen, _) in zip(mine[1:], theirs[1:])]
    print(f"     {len(mine)} movements in the same order, seen {min(delays):.2f} to {max(delays):.2f} s later")

    owner.send("stumble")
    wait(f"{watcher.name} sees the kerbal fall", 15, lambda: see(watcher, kerbal)["eva"]["clip"] == "suspended", watcher)
    if see(owner, kerbal)["eva"]["state"] != "Ragdoll" or see(watcher, kerbal)["eva"]["ragdoll"]:
        raise AssertionError("only the owner's kerbal may have loose limbs")
    with holding(owner, "EVA_forward"):
        same("gets up", clip=("stUp_front", "stUp_back"))
    same("stands again", clip="idle")

    owner.send("switch", rocket)
    wait("the watcher may leave the own kerbal", 30, lambda: watcher.send("switch", kerbal), watcher)
    watcher.until("in control", 15, lambda s: not s["spectating"] and see(watcher, kerbal)["control"] == f"Player{watcher.name}")
    same = functools.partial(looks_the_same, watcher, owner, kerbal)
    same("stands after the takeover", clip="idle")
    start = see(watcher, kerbal)
    with holding(watcher, "EVA_forward"):
        same("walks for the new owner", clip="wkC_forward")
        time.sleep(1)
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
    return kerbals


def walkaround(games):
    """Both players walk at the space center without a rocket. Each has an own kerbal and sees the other walk, with the
    name of the player above it. B goes back and out again, gets the same kerbal and sees what A did meanwhile."""
    for game in games:
        to_space_center(game)
        game.send("window", "true")
        time.sleep(1)
        game.shot("status", whole_screen=True)
    first = walk_from_space_center(games)
    print(f"     on foot: { {name: kerbal['name'] for name, kerbal in first.items()} }")
    if len({kerbal["id"] for kerbal in first.values()}) != len(games) or any(k["type"] != "EVA" for k in first.values()):
        raise AssertionError(f"not a kerbal for each player: {first}")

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
            watcher.send("look", kerbal, 5)
            watcher.shot("walkaround", whole_screen=True)
        looks_the_same(walker, watcher, kerbal, f"{watcher.name} sees {walker.name} stand", clip="idle")
        # Taking a picture stops the game of the watcher for seconds, and then it catches up.
        wait("both see the kerbal at the same place", 10, lambda: meters(see(walker, kerbal), see(watcher, kerbal)) < 0.1, watcher)
        ends = [see(game, kerbal) for game in (walker, watcher)]
        print(f"     {meters(*ends):.2f} m apart, name tag {ends[1]['tag']}")
        if not ends[1]["tag"] or ends[1]["tag"]["player"] != f"Player{walker.name}":
            raise AssertionError(f"no name above the kerbal of {walker.name}")

    stays, leaves = games
    to_space_center(leaves)
    for key in ("EVA_Lights", "EVA_TogglePack"):
        stays.send("hold", key, 0.1)
    again = walk_from_space_center([leaves])[leaves.name]
    if again["id"] != first[leaves.name]["id"]:
        raise AssertionError(f"another kerbal the second time: {again}")
    kerbal = first[stays.name]["id"]
    wait(f"{leaves.name} sees the kerbal again", 60, lambda: see(leaves, kerbal) and see(leaves, kerbal)["loaded"], leaves)
    looks_the_same(stays, leaves, kerbal, f"what changed while {leaves.name} was away", lamp=True, jetpack=True, clip="jp_idle")


SCENARIOS = {f.__name__: f for f in (connect, eva, freeiva, plume, evamoves, walkaround)}


def run(names, instances, mods, headless, screenshots_of, source):
    run_dir = REPO / "tools/gametest/runs" / datetime.now().strftime("%Y%m%d-%H%M%S")
    run_dir.mkdir(parents=True)
    print("run", run_dir, flush=True)
    build(source)
    lock = one_run_at_a_time()
    print("started", datetime.now().strftime("%H:%M:%S"), flush=True)
    for name in instances:
        deploy(name, mods, source)
    display = None
    if not WINDOWS:  # KSP wants a window even in batch mode
        os.environ["DISPLAY"] = ":99"
        display = subprocess.Popen(["Xvfb", ":99", "-screen", "0", "1280x1024x24"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        wait("the display starts", 10, Path("/tmp/.X11-unix/X99").exists)
    server, games, failed = Server(run_dir, source), [], False
    try:
        for name in instances:
            games.append(Game(name, run_dir, headless and name != screenshots_of, name == screenshots_of))
            # Two instances that read the same hard-linked DLL at the same moment get a sharing violation.
            time.sleep(4)
        for name in names:
            started = time.time()
            try:
                if name != names[0]:
                    for game in games:
                        to_space_center(game)
                    server.clear()
                SCENARIOS[name](games)
                print(f"PASS {name} {time.time() - started:.0f} s", flush=True)
            except Exception as error:
                failed = True
                print(f"FAIL {name} {time.time() - started:.0f} s: {error}", flush=True)
                if name == "connect" or any(game.process.poll() is not None for game in games):
                    break
    finally:
        for game in games:
            game.stop()
        server.stop()
        if not WINDOWS:
            # The next run starts as soon as the lock is free, so nothing of this one may be left.
            subprocess.run(["wineserver", "-k"], env=game_environment())
            subprocess.run(["wineserver", "-w"], env=game_environment(), timeout=30)
        if display:
            display.terminate()
            display.wait(10)
        if lock:
            lock.close()
    return failed


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["setup", "run"])
    parser.add_argument("scenarios", nargs="*")
    parser.add_argument("--instances", default="A,B")
    parser.add_argument("--mods", default="", help="folders in the test root's mods folder, comma-separated")
    parser.add_argument("--source", type=Path, default=REPO, metavar="DIR",
                        help="take the client and server from this checkout, for example plain LunaMultiplayer")
    parser.add_argument("--headless", action="store_true", help="no window and no graphics device; skips screenshots")
    parser.add_argument("--screenshots", metavar="NAME", help="for a machine without a graphics card: this instance draws, "
                                                              "but only its screenshots. Choose the one that watches (B)")
    parser.add_argument("--no-idle-check", action="store_true")
    parser.add_argument("--wait-idle", type=float, default=0, metavar="HOURS", help="wait this long for the PC to be idle")
    args = parser.parse_args()
    instances = args.instances.split(",")
    if args.command == "setup":
        setup(instances)
        return
    deadline = time.time() + args.wait_idle * 3600
    while not args.no_idle_check and idle_seconds() < IDLE_SECONDS and time.time() < deadline:
        time.sleep(10)
    if not args.no_idle_check and idle_seconds() < IDLE_SECONDS:
        sys.exit(f"The PC was used {idle_seconds():.0f} s ago; not starting the game.")
    sys.exit(run(args.scenarios, instances, [m for m in args.mods.split(",") if m],
                 args.headless or not WINDOWS, args.screenshots, args.source.resolve()))


if __name__ == "__main__":
    main()

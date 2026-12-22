"""Runs scenarios in real KSP instances against a local LMP server (test levels 3 and 4 in docs/WORKFLOW.md).

    python tools/gametest/gametest.py setup            create the test installs A and B
    python tools/gametest/gametest.py run connect eva  build, start server and games once, run the scenarios in that order

Windows: the installs are hard links to the Steam install plus real copies of everything KSP writes, so the Steam install
and its saves stay untouched. The games start only when the PC has been idle for ten minutes (--no-idle-check to override).
Linux: Scripts/setup-game.sh prepares everything. The Windows game runs in Wine without graphics. With --screenshots B
the CPU draws the screenshots of B.
"""
import argparse
import ctypes
import json
import math
import os
import shutil
import signal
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
    shutil.rmtree(source / "LmpClient/bin/Release", ignore_errors=True)  # may hold a DLL of another branch
    frameworks = source / "External/Nuget/Microsoft.NETFramework.ReferenceAssemblies.net472.1.0.3/build"
    for project, options in {source / "Server/Server.csproj": [],
                             source / "LmpClient/LmpClient.csproj": [f"-p:TargetFrameworkRootPath={frameworks}"],
                             REPO / "tools/gametest/Harness/Harness.csproj": [f"-p:Client={source / 'LmpClient/bin/Release'}"],
                             REPO / "tools/gametest/BrokenMod/BrokenMod.csproj": [f"-p:TargetFrameworkRootPath={frameworks}"]}.items():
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
    shutil.copy2(REPO / "tools/gametest/BrokenMod/bin/Release/net472/LmpBrokenMod.dll", data / "LmpTestHarness")
    if not (luna / "Plugins/Newtonsoft.Json.dll").exists():  # plain LunaMultiplayer
        shutil.copy2(harness / "Newtonsoft.Json.dll", data / "LmpTestHarness")
        for library in (REPO / "External/KSPRuntime").glob("*.dll"):
            shutil.copy2(library, data / "LmpTestHarness")
    (luna / "Data").mkdir()
    (luna / "Data/settings.xml").write_text(
        f"<SettingStructure><PlayerName>Player{name}</PlayerName><DisclaimerAccepted>true</DisclaimerAccepted>"
        "</SettingStructure>")


class Server:
    def __init__(self, run_dir, source, preset):
        self.data, self.log = run_dir / "server", run_dir / "server.log"
        self.folder = source / "Server/bin/Release/net10.0"
        (self.data / "Config").mkdir(parents=True)
        for kind, body in {
            "Connection": f"<ListenAddress>127.0.0.1</ListenAddress><Port>{PORT}</Port><Upnp>false</Upnp>",
            "MasterServer": "<RegisterWithMasterServer>false</RegisterWithMasterServer>",
            "Website": "<EnableWebsite>false</EnableWebsite>",
            # Vessels inside the safety bubble around a launch site are not sent to the other players.
            "General": "<ServerName>gametest</ServerName>"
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

    def clear(self):
        """Removes every vessel, so the next scenario starts with empty launch sites and an empty sky."""
        self.process.stdin.write(b"/clearvessels * * * *\n")
        self.process.stdin.flush()
        time.sleep(2)

    def quit(self):
        """Stops like an admin does. The backup is for Windows, where the signal ends the process at once."""
        self.process.stdin.write(b"/backup now\n")
        self.process.stdin.flush()
        time.sleep(1)
        self.process.send_signal(signal.SIGTERM)
        self.process.wait(30)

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

    def log(self):
        return (self.install / "KSP.log").read_text(errors="replace")

    def shot(self, label):
        if self.headless:
            return
        name = f"{self.name}_{label}"
        self.send("shot", name, timeout=180)
        source = self.harness / f"{name}.png"
        wait(f"{self.name} screenshot", 20, lambda: source.exists() and source.stat().st_size > 0, self)
        time.sleep(0.5)
        shutil.copy2(source, self.run_dir)

    def stop(self):
        if self.process.poll() is None:
            self.process.kill()
            self.process.wait()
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


def eva(games):
    """A's kerbal walks on the ground; B must see it at the same place. Prints whether it also animates on B's screen."""
    walker, watcher = games
    crews = [launch(watcher, "VAB/Jumping Flea.craft", "Runway"), launch(walker, "VAB/Jumping Flea.craft", "LaunchPad")]
    print(f"     crews: {crews}")
    kerbal = walker.send("eva")

    def see(game):
        return next((v for v in game.send("dump")["vessels"] if v["id"] == kerbal), None)

    time.sleep(3)
    states = []

    def on_the_ground():
        if len(states) % 12 == 0:
            walker.send("stand", 6 if not states else 0)
            time.sleep(0.5)
        states.append(see(walker)["eva"]["state"] or "")
        return states[-1].startswith("Idle")

    try:
        wait("the kerbal stands on the ground", 30, on_the_ground, walker)
    except TimeoutError as error:
        raise TimeoutError(f"{error}, states: {list(dict.fromkeys(states))}") from None
    time.sleep(1)
    wait(f"{watcher.name} sees the kerbal", 15, lambda: see(watcher) and see(watcher)["loaded"], watcher)
    walker.send("hold", "EVA_back", 6)  # away from the rocket it just climbed down
    samples = []
    for _ in range(12):
        time.sleep(0.4)
        samples.append((see(walker), see(watcher)))
    for game in games:
        game.shot("eva")
    time.sleep(3)
    samples.append((see(walker), see(watcher)))
    (walker.run_dir / "eva.json").write_text(json.dumps(samples, indent=1))

    walked = meters(samples[0][0], samples[-1][0])
    apart = meters(*samples[-1])
    print(f"     walked {walked:.1f} m, {apart:.2f} m apart after stopping")
    for index, name in enumerate((walker.name, watcher.name)):
        print(f"     {name} plays: {sorted({clip for pair in samples for clip in pair[index]['eva']['playing'] or {}})}")
    if walked < 2:
        raise AssertionError(f"the kerbal only walked {walked:.1f} m")
    if apart > 0.5:
        raise AssertionError(f"the two games disagree by {apart:.1f} m")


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
        raise TimeoutError(f"{error}: {dict(zip((g.name for g in games), seen))}") from None
    return seen[0]


def to_orbit(game, kilometers):
    launch(game, STATION, "LaunchPad")
    game.send("orbit", kilometers)
    wait(f"{game.name} is in orbit", 30, lambda: active(game)["situation"] == "ORBITING" and not active(game)["packed"], game)


def meet(host, guest):
    """Both players are in orbit, 60 m apart, and see each other's vessel."""
    to_orbit(host, 120)
    to_orbit(guest, 120)
    target, own = active(host)["id"], active(guest)["id"]
    wait("the guest knows the host's vessel", 30, lambda: target in vessels(guest), guest)
    guest.send("rendezvous", target, 60)

    def loaded(game, other):
        there = vessels(game)
        return all(v in there and there[v]["loaded"] and not there[v]["packed"] for v in (target, own))

    for game, other in ((host, own), (guest, target)):
        wait(f"{game.name} loads the other vessel", 40, lambda: loaded(game, other), game)
    return target, own


def crew_and_parts(all_vessels):
    return {name: (v["parts"], sorted(v["seats"].items())) for name, v in all_vessels.items() if v["type"] != "Debris"}


def dock(host, guest):
    target, own = meet(host, guest)
    print(f"     ports: {guest.send('approach', target, 0.4, 0.15)}")

    def docked():
        return any(state.startswith("Docked (dock") for state in guest.send("ports"))

    wait("KSP docks the vessels", 30, docked, guest)
    return target, own


def docking(games):
    """B docks to A's vessel in orbit, moves a kerbal over, and undocks. Both must see the same parts and seats each time."""
    host, guest = games
    before = dock(host, guest)
    after = agree(games, "both see one vessel", 20, lambda v: len(crew_and_parts(v)) == 1 and crew_and_parts(v))
    (parts, seats), = after.values()
    print(f"     docked: {parts} parts, {seats}")
    if parts != 50 or len(seats) != 2:
        raise AssertionError(f"{before} became {after}")

    kerbal = seats[0][0]
    seat = guest.send("transfer", kerbal, "crewCabin")
    agree(games, "both see the kerbal in the new seat", 20,
          lambda v: any(x["seats"].get(kerbal, "").endswith(str(seat)) for x in v.values()))

    mover = guest if active(guest)["control"] == f"Player{guest.name}" else host
    mover.send("undock")
    apart = agree(games, "both see two vessels", 30, lambda v: len(crew_and_parts(v)) == 2 and crew_and_parts(v))
    print(f"     undocked: {apart}")
    if sum(parts for parts, _ in apart.values()) != 50 or sum(len(seats) for _, seats in apart.values()) != 2:
        raise AssertionError(f"parts or kerbals were lost: {apart}")


def rejoin(games):
    """A leaves in flight and comes back; the vessel and its crew are still there for both, and A can fly it again."""
    leaver, stayer = games
    launch(stayer, "VAB/Jumping Flea.craft", "Runway")
    crew = launch(leaver, "VAB/Jumping Flea.craft", "LaunchPad")
    own = active(leaver)["id"]
    agree(games, "both see both vessels", 30, lambda v: len(crew_and_parts(v)) == 2 and crew_and_parts(v))
    leaver.send("disconnect")
    stayer.until("sees the player leave", 30, lambda s: f"Player{leaver.name}" not in s["players"])
    if vessels(stayer).get(own, {}).get("crew") != crew:
        raise AssertionError(f"the vessel lost its crew when the player left: {vessels(stayer).get(own)}")
    join(leaver)
    fly(leaver, own)
    agree(games, "both see both vessels again", 30, lambda v: len(crew_and_parts(v)) == 2 and crew_and_parts(v))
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


def restart(games):
    """The server restarts during a flight. Everybody can join again; vessels, crew and time go on."""
    launch(games[1], "VAB/Jumping Flea.craft", "Runway")
    launch(games[0], "VAB/Jumping Flea.craft", "LaunchPad")
    before = agree(games, "both see both vessels", 30, lambda v: len(crew_and_parts(v)) == 2 and crew_and_parts(v))
    own = [active(game)["id"] for game in games]
    clock = games[0].send("status")["ut"]
    time.sleep(3)
    server.quit()
    server.start()
    for game in games:
        game.until("notices that the server is gone", 60, lambda s: s["lmp"] == "Disconnected")
        if game.send("status")["scene"] != "MAINMENU":
            game.send("scene", "MAINMENU")
        join(game)
    for game, vessel in zip(games, own):
        fly(game, vessel)
    after = agree(games, "both see both vessels again", 30, lambda v: len(crew_and_parts(v)) == 2 and crew_and_parts(v))
    times = [game.send("status")["ut"] for game in games]
    print(f"     clock: {clock:.0f} s before, {[round(t) for t in times]} s after")
    if after != before:
        raise AssertionError(f"{before} became {after}")
    if min(times) < clock or max(times) - min(times) > 2:
        raise AssertionError("the clock went back or differs")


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
        time.sleep(1.5)
        seen = clocks()
        apart = abs(seen[0]["difference"] - seen[1]["difference"])
        print(f"     {label}: {apart * 1000:.0f} ms apart")
        if apart > 0.1 or any(c["rate"] != 1 or c["subspace"] == -1 for c in seen):
            raise AssertionError(f"not the same time after {label}: {seen}")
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


def same_funds(game, other, agency_id):
    """The money in the game of a player is what the server says, and the other player's game knows it."""
    mine = game.send("agency")["funds"]
    return all(abs(mine - g.send("agency")["fundsOnServer"][agency_id]) < 1 for g in (game, other))


def bases(games):
    """Two agencies: each launches from an own site, is refused on the other's and pays for itself. Needs --preset bases (or rivals)."""
    flea = "VAB/Jumping Flea.craft"
    start = {game.name: game.send("agency") for game in games}
    agency = {name: state["id"] for name, state in start.items()}
    if len(set(agency.values())) != len(games):
        raise AssertionError(f"the players are not in agencies of their own: {agency}")
    for game, other, site in ((*games, "LaunchPad"), (*reversed(games), "Runway")):
        others_funds = other.send("agency")["funds"]
        refused = game.send("clicksite", flea, site)
        if refused:
            raise AssertionError(f"{game.name} may not launch from the free {site}: {refused}")
        game.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
        for g in games:
            wait(f"{g.name} sees that {game.name}'s agency owns the {site}", 15,
                 lambda: g.send("agency")["sites"].get(site) == agency[game.name], g)
        wait("the server knows the funds after the launch", 15, lambda: same_funds(game, other, agency[game.name]), game)
        funds = game.send("agency")["funds"]
        print(f"     {game.name} launched from the {site}: {start[game.name]['funds']:.0f} -> {funds:.0f} funds")
        if funds >= start[game.name]["funds"]:
            raise AssertionError(f"{game.name}'s agency did not pay for the launch")
        if other.send("agency")["funds"] != others_funds:
            raise AssertionError(f"{other.name}'s funds changed from {others_funds} to {other.send('agency')['funds']}")
        if game is games[0]:
            refused_everywhere(other, flea, site)
    crews = {game.name: {v["id"]: v["crew"] for v in game.send("dump")["vessels"]} for game in games}
    print(f"     crews: {list(crews[games[0].name].values())}")
    if crews[games[0].name] != crews[games[1].name] or not all(crews[games[0].name].values()):
        raise AssertionError(f"both must see who flies the craft of the other agency: {crews}")
    to_space_center(games[0])
    refused_everywhere(games[0], flea, "Runway")
    offered = [set(game.send("agency")["contracts"]) for game in games]
    print(f"     offered contracts: {[len(o) for o in offered]}, kerbals: {[game.send('agency')['kerbals'] for game in games]}")
    if not all(offered) or offered[0] & offered[1]:
        raise AssertionError("each agency needs contracts of its own")


def refused_everywhere(game, craft, site):
    """The click in the space center is refused, and so is the last step, which every way to launch ends in."""
    print(f"     {game.name} is told: {game.send('clicksite', craft, site)}")
    game.send("launch", craft, site)
    time.sleep(5)
    if game.send("status")["scene"] != "SPACECENTER":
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


def station_with_both(games):
    """A brings a station with four kerbals to orbit, B flies to it from the tracking station. Waits until each has a kerbal."""
    pilot, passenger = games
    launch(pilot, STATION, "LaunchPad", 4)
    pilot.send("orbit", 120)
    wait("the station is in orbit", 30, lambda: active(pilot)["situation"] == "ORBITING" and not active(pilot)["packed"], pilot)
    station = active(pilot)["id"]
    passenger.send("scene", "TRACKSTATION")
    passenger.until("tracking station", 60, lambda s: s["scene"] == "TRACKSTATION")
    wait("the passenger finds the station", 30, lambda: station in vessels(passenger), passenger)
    time.sleep(2)
    passenger.send("fly", station)
    passenger.until("aboard", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"] and s["spectating"])

    def each_has_a_kerbal():
        kerbals = {f"Player{g.name}": g.send("aboard")["own"] for g in games}
        others = [{k: v for k, v in kerbals.items() if k != f"Player{g.name}"} for g in games]
        return len(set(kerbals.values()) - {None}) == len(games) and all(g.send("aboard")["others"] == o for g, o in zip(games, others))

    wait("each player has a kerbal and knows the other's", 20, each_has_a_kerbal)
    wait("every kerbal sits in a seat in both games", 10, lambda: all(
        [c["inSeat"] for c in g.send("aboard")["crew"].values()] == [True] * 4 for g in games))
    return station


def apart(one, other):
    """Meters and degrees between two places relative to the interior of the same part."""
    if one is None or other is None or one["part"] != other["part"]:
        return float("inf"), 180.0
    cosine = min(1.0, abs(sum(a * b for a, b in zip(one["rotation"], other["rotation"]))))
    return math.dist(one["position"], other["position"]), math.degrees(2 * math.acos(cosine))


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
        seats = [{k: (c["part"], c["seat"], c["player"]) for k, c in log["sits"][g.name]["crew"].items()} for g in games]
        print(f"     {passenger.name} sat down in {log['sits'][passenger.name]['crew'][own]['partName']}, {pilot.name} still walks: "
              f"{log['sits'][pilot.name]['feet'] is not None}")
        if seats[0] != seats[1] or log["sits"][pilot.name]["feet"] is None:
            raise AssertionError(f"the players see other seats: {seats}")

        # A kerbal without a player fills the pilot's part. Then a report comes that the passenger sits there.
        other = next(k for k, c in before["crew"].items() if c["player"] is None)
        cabin, old_seat = before["crew"][own]["part"], before["crew"][own]["seat"]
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
        count = passenger.log().count(rebuilt)
        place = passenger.send("aboard")["feet"]
        pilot.send("rebuild")
        wait("the passenger's game builds the station again", 20, lambda: passenger.log().count(rebuilt) > count, passenger)
        stands_again(passenger, place)
        time.sleep(3)
        log["rebuilt"] = {g.name: g.send("aboard") for g in games}
        print(f"     after a rebuild {passenger.name} stands {apart(log['rebuilt'][passenger.name]['feet'], place)[0] * 100:.0f} cm from the old place")
        for owner, watcher in (games, games[::-1]):
            sees_the_other(log["rebuilt"], owner, watcher)
    finally:
        (pilot.run_dir / "aboard.json").write_text(json.dumps(log, indent=1))


def copilot(games):
    """B asks A for the controls and gets them, the station turns on B's keys and not on A's, and A gets them back."""
    pilot, passenger = games
    station = station_with_both(games)

    def rotation(game):
        return vessels(game)[station]["rotation"]

    def turned(one, other):
        return math.degrees(2 * math.acos(min(1.0, abs(sum(a * b for a, b in zip(one, other))))))

    def flies(player):
        states = [(g.send("aboard")["pilot"], g.send("status")["spectating"]) for g in games]
        return states == [(f"Player{player.name}", g is not player) for g in games]

    def try_the_keys(player):
        """How far the station turns in both games when the player holds a key, and how far the games differ after it stopped."""
        still()
        before = [rotation(g) for g in games]
        player.send("hold", "PITCH_DOWN", 1.5)
        time.sleep(2)
        next(g for g in games if flies(g)).send("control", "halt")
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

    log = {"A flies, A": try_the_keys(pilot), "A flies, B": try_the_keys(passenger)}
    passenger.send("control", "ask")
    wait("the pilot is asked", 10, lambda: pilot.send("control", "state"), pilot)
    pilot.send("control", "sas")
    pilot.send("control", "press", "Keep")
    time.sleep(2)
    if not flies(pilot):
        raise AssertionError("the pilot refused and lost the controls")
    passenger.send("control", "ask")
    wait("the pilot is asked again", 10, lambda: pilot.send("control", "state"), pilot)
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
    for name, (turns, differ) in log.items():
        print(f"     {name} holds the key: turned {turns[0]} degrees for A, {turns[1]} for B, {differ} apart")
    for name, (turns, differ) in log.items():
        obeys = name.split()[0] == name[-1]
        if obeys and (min(turns) < 10 or differ > 10) or not obeys and max(turns) > 3:
            raise AssertionError(f"{name}: {turns}, {differ} degrees apart")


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


SCENARIOS = {f.__name__: f for f in (connect, eva, freeiva, plume, docking, rejoin, restart, warp, bases, sharedbase, aboard, copilot, board, split)}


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


def run(names, instances, mods, headless, screenshots_of, source, preset, rounds):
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
    global server
    server, games, failed = Server(run_dir, source, preset), [], False
    try:
        for name in instances:
            games.append(Game(name, run_dir, headless and name != screenshots_of, name == screenshots_of))
            # Two instances that read the same hard-linked DLL at the same moment get a sharing violation.
            time.sleep(4)
        for name in [*names, *names[1:] * (rounds - 1)]:
            started = time.time()
            try:
                if name != names[0]:
                    for game in games:
                        to_space_center(game)
                    server.clear()
                SCENARIOS[name](games)
                print(f"PASS {name} {time.time() - started:.0f} s{health(games) if rounds > 1 else ''}", flush=True)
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
    parser.add_argument("--preset", help="start the server with this preset, see Documentation/Presets.md")
    parser.add_argument("--source", type=Path, default=REPO, metavar="DIR",
                        help="take the client and server from this checkout, for example plain LunaMultiplayer")
    parser.add_argument("--headless", action="store_true", help="no window and no graphics device; skips screenshots")
    parser.add_argument("--screenshots", metavar="NAME", help="for a machine without a graphics card: this instance draws, "
                                                              "but only its screenshots. Choose the one that watches (B)")
    parser.add_argument("--rounds", type=int, default=1, help="soak run: repeat all scenarios after the first so many times, and "
                                                              "print memory and exceptions")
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
                 args.headless or not WINDOWS, args.screenshots, args.source.resolve(), args.preset, args.rounds))


if __name__ == "__main__":
    main()

"""Random play: the games do ordinary things in a random order, and after every step all of them and the server must know the same world.

A scenario of gametest.py, `random_play-<seed>-<steps>`. The seed decides everything, and each step is printed as text. The same text plays it
again, also with steps left out: `random_play-A.launch.station.LaunchPad.a1,A.orbit.120-B.walk`. A comma ends a step, and what a hyphen joins
happens at the same time. The name after a launch or an undocking is the one that later steps use for the vessel.

Even seeds begin with the step `bubble`: the server has its default safety bubble of 100 m around the launch sites, as for most players, and both
may launch from the same launch pad. Odd seeds play without it like the other scenarios, and see more of each other near the launch pad.
In every third seed the first player then flies out of the sight of the other, so that more happens there.
"""
import concurrent.futures
import itertools
import json
import random
import re
import time
import traceback
from collections import Counter

CRAFTS = {"flea": "VAB/Jumping Flea.craft", "station": "VAB/Space Station Core.craft", "kx": "VAB/Kerbal X.craft", "rover": "SPH/Prospector Rover.craft",
          "orbiter": "VAB/Orbiter One.craft", "lander": "VAB/Two-Stage Lander.craft", "junior": "VAB/Science Jr.craft"}
SITES = {"LaunchPad": [(-0.0972, -74.5577)], "Runway": [(-0.0486, -74.7245), (-0.0489, -74.7102)]}  # the runway begins elsewhere at each level
STANDS = {"PRELAUNCH", "LANDED", "SPLASHED"}
KILOMETERS_PER_DEGREE = 10.47  # on Kerbin
SAFE_TO_LEAVE = STANDS | {"ORBITING", "ESCAPING"}
FAULTS_UNTIL_THE_END = 4
# In every game, in the mod that is broken on purpose, and when a game still sends to a server that just started again
# And KSP's list of the crew, when the kerbal that a player watches is loaded again
EXPECTED_EXCEPTIONS = ("XmlTypeConvertorAttribute", "LmpBrokenMod", "Dropping incoming UnconnectedData", "KbApp_VesselCrew.CreateVesselCrewList")
TOO_MANY_EXCEPTIONS = 20  # KSP throws some of its own. In every frame they are a fault, and those from LMP always

kit = None  # the module gametest
MOVES = {}


class Refused(Exception):
    """The game says no, as it can to a player. Nothing has changed."""


class Effect:
    """What a move may change. Everything else must be as before."""

    def __init__(self, new=None, gone=(), changed=(), lost=(), world=None, keeps_parts=False, same_career=False):
        self.new, self.gone, self.changed, self.lost, self.world, self.keeps_parts = new or {}, set(gone), set(changed), set(lost), world, keeps_parts
        self.same_career = same_career  # as in the world to which everybody went back


def move(weight, joint=False, upsets=lambda view, args: set(), needs=lambda view, args: set()):
    """A thing to do. Its options are asked for the arguments, or None when it makes no sense now. A joint move needs all players. Two players
    do something at once when neither upsets a vessel that the other one needs."""
    def register(do):
        MOVES[do.__name__.rstrip("_")] = do
        do.weight, do.joint, do.upsets, do.needs = weight, joint, upsets, needs
        do.options = lambda view, dice: ()
        return do
    return register


def options(do):
    def register(choose):
        do.options = choose
        return choose
    return register


class View:
    """What one player sees, with the names of the vessels instead of their numbers."""

    def __init__(self, play, game, seen):
        self.play, self.game, self.player = play, game, f"Player{game.name}"
        self.dead, self.offline = game.name in play.dead, not seen
        if not seen:
            return
        self.scene, self.career = seen["scene"], seen["world"]["career"] and seen["world"]["career"]["funds"] is not None
        self.vessels = {label: {**v, "id": i} for i, v in seen["world"]["vessels"].items() if (label := play.labels.get(i)) and v["type"] != "Debris"}
        self.crews = {k for v in self.vessels.values() for k in v["crew"]}
        self.kerbals = seen["world"]["kerbals"]
        self.ours = {label for label in self.vessels if play.seen.get(label[0].upper(), seen) in (None, seen) or play.seen[label[0].upper()]["agency"] == seen["agency"]}
        own = next((label for label, v in self.vessels.items() if v["active"]), None) if self.scene == "FLIGHT" else None
        self.own, self.ship = own, self.vessels.get(own)
        self.flies = bool(own) and not seen["spectating"]
        self.on_foot = self.flies and self.ship["type"] == "EVA"
        self.pilot = self.flies and not self.on_foot
        self.passenger = bool(own) and seen["spectating"]
        self.sits_outside = bool(own) and "kerbalEVA" in " ".join((self.ship["seats"] or {}).values())  # and survives when the craft breaks
        aboard = seen["aboard"] or {}
        self.kerbal, self.others = aboard.get("own"), aboard.get("others", {})
        self.stands = bool(own) and self.ship["situation"] in STANDS
        self.orbits = bool(own) and self.ship["situation"] == "ORBITING"
        self.at_home = bool(own) and self.ship["body"] == "Kerbin" and abs(self.ship["lat"]) < 0.5 and -75.2 < self.ship["lon"] < -74.2

    def free_sites(self):
        if self.play.bubble:  # nobody loads the craft of the others there
            return list(SITES)
        return [name for name, places in SITES.items() if name not in self.play.taken_sites and not any(
            v["situation"] in STANDS and kit.meters(v, {"lat": lat, "lon": lon}) < 90 for v in self.play.world["vessels"].values() for lat, lon in places)]

    def at_leisure(self):
        """Kerbals at home, without a whole crew for each player who leaves in the same step."""
        return max(0, sum(state == "Available" for state in self.kerbals.values()) - 3 * self.play.leaving)

    def near(self, meters, condition=lambda v: True):
        """The vessels on the ground this close to the own one."""
        return sorted(label for label, v in self.vessels.items() if label != self.own and label in self.ours and v["loaded"] and v["body"] == self.ship["body"]
                      and v["situation"] in STANDS and kit.meters(v, self.ship) < meters and condition(v))


# --- in the space center, the tracking station and the editor ---

@move(10, upsets=lambda view, args: view.play.stand_at(args[1]))
def launch(play, me, craft, site, name):
    kit.launch(me, CRAFTS[craft], site)
    return Effect(new={name: kit.active(me)["id"]}, gone=play.left_at(site))


@options(launch)
def _(view, dice):
    sites = view.scene == "SPACECENTER" and view.at_leisure() and view.free_sites()
    if not sites:
        return None
    site = dice.choice(sites)
    view.play.taken_sites.append(site)
    crafts = ["station"] * 4 + ["flea"] * 2 + ["kx"] * 3 + ["orbiter", "orbiter", "lander", "lander", "junior"] if site == "LaunchPad" else ["rover"] * 2 + ["flea", "station"]
    return dice.choice(crafts), site, view.play.next_name(view.game)


@move(6)
def walk(play, me, name):
    before = me.send("world")["vessels"]
    me.send("walk")
    me.until("is on foot", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    kerbal = kit.active(me)
    kit.wait("physics starts for the kerbal", 60, lambda: not kit.active(me)["packed"], me)
    return Effect(new={} if kerbal["id"] in before else {name: kerbal["id"]})


@options(walk)
def _(view, dice):
    return (view.play.next_name(view.game),) if view.scene == "SPACECENTER" and view.at_leisure() else None


@move(8)
def station(play, me):
    kit.to_tracking_station(me)
    return Effect()


@options(station)
def _(view, dice):
    return () if view.scene == "SPACECENTER" and view.vessels else None


@move(14, needs=lambda view, args: {args[0]})
def fly(play, me, name):
    vessel = play.find(name)
    kit.wait(f"{me.name} finds {name}", 30, lambda: vessel in kit.vessels(me), me)
    time.sleep(1)
    me.send("fly", vessel)
    me.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    time.sleep(2)
    return Effect()


@options(fly)
def _(view, dice):
    ships = view.scene == "TRACKSTATION" and sorted(label for label, v in view.vessels.items() if v["situation"] in SAFE_TO_LEAVE and label in view.ours)
    return (dice.choice(ships),) if ships else None


@move(4, upsets=lambda view, args: {args[0]})
def terminate(play, me, name):
    vessel = play.find(name)
    me.send("terminate", vessel)
    return Effect(gone=[vessel])


@options(terminate)
def _(view, dice):
    empty = view.scene == "TRACKSTATION" and sorted(label for label, v in view.vessels.items() if not v["crew"] and label in view.ours)
    return (dice.choice(empty),) if empty else None


@move(1)
def hire(play, me):
    me.send("openastronauts")
    kit.buildings_until(me, "the astronaut complex opens", 15, lambda s: s["screens"])
    time.sleep(1)
    try:
        me.send("hire")
    finally:
        me.send("leavebuilding")
    kit.buildings_until(me, "the astronaut complex is closed", 15, lambda s: not s["screens"])
    return Effect()


@options(hire)
def _(view, dice):
    return () if view.scene == "SPACECENTER" and view.career and view.at_leisure() < 3 and len(view.kerbals) < 10 else None


@move(1)
def research(play, me):
    me.send("openresearch")
    kit.buildings_until(me, "R&D opens", 15, lambda s: s["here"] == "Research" and s["screens"])
    time.sleep(1)
    try:
        me.send("study")
    finally:
        me.send("leavebuilding")
    kit.buildings_until(me, "R&D is closed", 15, lambda s: s["here"] == "None" and not s["screens"])
    return Effect()


@options(research)
def _(view, dice):
    return () if view.scene == "SPACECENTER" and view.career else None


@move(1)
def contract(play, me):
    me.send("acceptcontract")
    return Effect()


@options(contract)
def _(view, dice):
    return () if view.scene == "SPACECENTER" and view.career else None


@move(5)
def editor(play, me, craft):
    """The VAB with a craft in it."""
    me.send("craftload", CRAFTS[craft])
    me.until("the editor", 60, lambda s: s["scene"] == "EDITOR" and s["sceneAge"] > 3)
    kit.wait("the craft is in the editor", 30, lambda: me.send("craft")["parts"], me)
    return Effect()


@options(editor)
def _(view, dice):
    return (dice.choice(("flea", "flea", "station")),) if view.scene == "SPACECENTER" else None


@move(12, upsets=lambda view, args: view.play.stand_at("LaunchPad"))
def rollout(play, me, name):
    """The launch button of the editor."""
    left = play.left_at("LaunchPad")
    me.send("craftlaunch")
    if left:
        kit.wait(f"KSP tells {me.name} what the craft on the launch pad was worth, or launches", 20,
                 lambda: me.send("closerecovery") or me.send("status")["scene"] != "EDITOR", me)
    me.until("flight", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    kit.wait(f"{me.name} has the vessel on the ground", 60, lambda: not kit.active(me)["packed"], me)
    time.sleep(2)
    return Effect(new={name: kit.active(me)["id"]}, gone=left)


@options(rollout)
def _(view, dice):
    if view.scene != "EDITOR" or "LaunchPad" not in view.free_sites() or not view.at_leisure():
        return None
    view.play.taken_sites.append("LaunchPad")
    return (view.play.next_name(view.game),)


@move(12, joint=True)
def build(play, me, player):
    """Another player joins the craft and adds a part. Both keep it."""
    friend = play.games[player]
    if not me.send("craft")["building"]:
        me.send("shareopen")
    kit.wait(f"{player} hears of the craft", 15, lambda: any(f"Player{me.name}" in c["players"] for c in friend.send("craft")["shared"]), friend)
    friend.send("sharejoin", f"Player{me.name}")
    craft = kit.same_craft([me, friend], "both have the craft")
    friend.send("partnew", "basicFin")
    friend.send("partput", craft["root"], play.dice.randrange(360), 0)
    kit.same_craft([me, friend], "both have the new fin", len(craft["parts"]) + 1)
    return Effect()


@options(build)
def _(view, dice):
    friends = [name for name, v in view.play.views.items() if v is not view and not v.offline and v.scene == "EDITOR"] if view.scene == "EDITOR" else []
    return (dice.choice(friends),) if friends else None


@move(4)
def close(play, me):
    """The exit button of the editor."""
    me.send("leavebuilding")
    me.until("space center", 60, kit.in_space_center)
    return Effect()


@options(close)
def _(view, dice):
    return () if view.scene == "EDITOR" else None


# --- in a ship ---

@move(30, upsets=lambda view, args: {view.own})
def orbit(play, me, kilometers):
    own = kit.active(me)["id"]
    me.send("orbit", kilometers)
    kit.wait(f"{me.name} is in orbit", 30, lambda: (v := kit.active(me))["situation"] == "ORBITING" and not v["packed"], me)
    time.sleep(2)
    return Effect(changed=[own])


@options(orbit)
def _(view, dice):
    return (dice.randrange(90, 600, 10),) if view.pilot and view.stands and view.ship["type"] != "Rover" else None


@move(3, upsets=lambda view, args: {view.own})
def sink(play, me, meters):
    """Up into the air and down on the parachutes. Some craft are too heavy for them."""
    own, crew = kit.active(me)["id"], kit.active(me)["crew"]
    me.send("sink", meters)
    return landing(play, me, own, crew)


def landing(play, me, own, crew):
    time.sleep(3)

    def broken(seen):
        return own not in seen or seen[own]["dead"]

    kit.wait("the craft has landed", 120, lambda: broken(seen := kit.vessels(me)) or seen[own]["situation"] in STANDS and seen[own]["srfSpeed"] < 1, me)
    if not broken(kit.vessels(me)):
        return Effect(changed=[own])
    kit.to_space_center(me)
    return Effect(gone=[own, *own_rover(play, me)], lost=crew)


@move(15, upsets=lambda view, args: {view.own})
def hop(play, me, kilometers):
    """To a place so far west of the launch pad, also out of the other player's sight, or from orbit back to the space center."""
    own, crew = kit.active(me)["id"], kit.active(me)["crew"]
    me.send("above", SITES["LaunchPad"][0][0], SITES["LaunchPad"][0][1] - float(kilometers) / KILOMETERS_PER_DEGREE, 60)
    kit.wait("physics starts at the new place", 60, lambda: kit.active(me)["situation"] == "FLYING" and not kit.active(me)["packed"], me)
    me.send("sink", 100)
    return landing(play, me, own, crew)


@options(hop)
def _(view, dice):
    able = view.pilot and (view.stands or view.orbits) and "STOWED" in view.ship["parachutes"] and not view.sits_outside
    return (dice.choice((2, 3, 8, 15, 25, 60)),) if able else None


@options(sink)
def _(view, dice):
    return (dice.choice((50, 150)),) if view.pilot and view.stands and "STOWED" in view.ship["parachutes"] and not view.sits_outside else None


@move(2, upsets=lambda view, args: {view.own})
def crash(play, me):
    own, crew = kit.active(me)["id"], kit.active(me)["crew"]
    me.send("crash", *play.dice.choice(((), ("hits the ground",))))
    time.sleep(2)
    kit.to_space_center(me)
    return Effect(gone=[own, *own_rover(play, me)], lost=crew)


@options(crash)
def _(view, dice):
    return () if view.pilot and not view.others and not view.sits_outside else None


@move(3)
def leave(play, me):
    kit.to_space_center(me)
    return Effect(gone=own_rover(play, me))


def own_rover(play, me):
    """LMP takes the rover of a player who is in the space center away."""
    return [i for i, v in play.world["vessels"].items() if v["name"] == f"Rover of Player{me.name}"]


@options(leave)
def _(view, dice):
    return () if view.scene == "TRACKSTATION" or view.own and view.ship["situation"] in SAFE_TO_LEAVE else None


@move(2, upsets=lambda view, args: {view.own})
def recover(play, me):
    own = kit.active(me)["id"]
    me.send("recover")
    me.until("space center", 60, kit.in_space_center)
    return Effect(gone=[own, *own_rover(play, me)])


@options(recover)
def _(view, dice):
    return () if view.flies and view.stands and view.ship["body"] == "Kerbin" and not view.others else None


@move(12, needs=lambda view, args: {args[0]}, upsets=lambda view, args: {view.own})
def meet(play, me, name):
    """Comes close to another vessel in orbit, and does not dock. So the games load what was out of sight and has changed meanwhile."""
    target, own = play.find(name), kit.active(me)["id"]
    me.send("rendezvous", target, 60)

    def loaded():
        there = kit.vessels(me)
        return all(v in there and there[v]["loaded"] and not there[v]["packed"] for v in (own, target))

    kit.wait(f"{me.name} loads the other vessel", 40, loaded, me)
    time.sleep(3)
    return Effect()


@options(meet)
def _(view, dice):
    others = view.pilot and view.orbits and sorted(label for label, v in view.vessels.items()
                                                   if label != view.own and v["situation"] == "ORBITING" and v["body"] == view.ship["body"])
    return (dice.choice(others),) if others else None


@move(60, joint=True)
def dock(play, me, name):
    target, own = play.find(name), kit.active(me)["id"]
    me.send("rendezvous", target, 60)

    def loaded():
        there = kit.vessels(me)
        return all(v in there and there[v]["loaded"] and not there[v]["packed"] for v in (own, target))

    kit.wait(f"{me.name} loads the other vessel", 40, loaded, me)
    time.sleep(3)
    owner = play.games.get(name[0].upper())
    foreign = owner and owner.name not in play.away and play.seen[owner.name]["agency"] != play.seen[me.name]["agency"]
    kit.dock(me, target, owner if foreign else None)
    return Effect(gone=[own, target], changed=[own, target], keeps_parts=True)


@options(dock)
def _(view, dice):
    if not view.pilot or not view.orbits or "Ready" not in view.ship["ports"].values():
        return None
    targets = sorted(label for label, v in view.vessels.items() if label != view.own and v["situation"] == "ORBITING" and v["hasPort"] and v["body"] == view.ship["body"])
    targets = [label for label in targets if label in view.ours or label[0].upper() not in view.play.away]  # somebody has to accept
    return (dice.choice(targets),) if targets else None


@move(15, upsets=lambda view, args: {view.own})
def undock(play, me, name):
    own = kit.active(me)["id"]
    before = me.send("world")["vessels"]

    def split_off():
        """Not what the other player makes in the same moment."""
        return [i for i, v in me.send("world")["vessels"].items() if i not in before and set(v["parts"]) & set(before[own]["parts"])]

    me.send("undock")
    kit.wait("the vessels are apart", 15, split_off, me)
    other = split_off()[0]
    me.send("retreat", other, 40)
    return Effect(new={name: other}, changed=[own], keeps_parts=True)


@options(undock)
def _(view, dice):
    return (view.play.next_name(view.game),) if view.pilot and any((state or "").startswith("Docked") for state in view.ship["ports"].values()) else None


@move(10, upsets=lambda view, args: {view.own})
def transfer(play, me, first_name):
    kerbal = full_name(first_name)
    own = kit.active(me)["id"]
    if not me.send("transfer", kerbal):
        raise Refused(f"{kerbal} may not move")
    return Effect(changed=[own], keeps_parts=True)


def full_name(first_name):
    return first_name.replace("_", " ")


@options(transfer)
def _(view, dice):
    if not view.pilot or not any((state or "").startswith("Docked") for state in view.ship["ports"].values()):
        return None
    crew = [k for k in view.ship["crew"] if k not in view.others.values()]
    return (dice.choice(crew).replace(" ", "_"),) if crew else None


@move(8, upsets=lambda view, args: {view.own})
def outside(play, me, first_name, name):
    ship, kerbal = kit.active(me), full_name(first_name)
    outside = me.send("eva", kerbal)
    kit.wait("the kerbal is outside", 30, lambda: (v := kit.active(me))["id"] == outside and not v["packed"], me)
    if ship["situation"] in STANDS:
        time.sleep(1)
        kit.stand_up(me, outside, 8)
    return Effect(new={name: outside}, changed=[ship["id"]], keeps_parts=True)


@options(outside)
def _(view, dice):
    if not (view.pilot or view.passenger) or not (view.stands or view.orbits) or view.ship["type"] == "Rover":
        return None
    crew = [k for k in view.ship["crew"] if k not in view.others.values()] if view.pilot else [view.kerbal] if view.kerbal else []
    return (dice.choice(crew).replace(" ", "_"), view.play.next_name(view.game)) if crew else None


@move(15, upsets=lambda view, args: {view.own})
def stage(play, me):
    own = kit.active(me)["id"]
    me.send("throttle", 0)
    me.send("hold", "LAUNCH_STAGES", 0.1)
    time.sleep(3)
    return Effect(changed=[own])


@options(stage)
def _(view, dice):
    return () if view.pilot and view.orbits and len(view.ship["parts"]) > 12 else None


@move(3)
def plan(play, me, prograde):
    me.send("maneuver", "add", 600, 0, 0, prograde)
    return Effect()


@options(plan)
def _(view, dice):
    return (dice.randrange(20, 200, 20),) if view.pilot and view.orbits else None


@move(2)
def unplan(play, me):
    me.send("maneuver", "clear")
    return Effect()


@options(unplan)
def _(view, dice):
    return () if view.pilot and view.orbits else None


@move(5)
def switch(play, me, group):
    me.send("toggle", kit.active(me)["id"], group)
    return Effect()


@options(switch)
def _(view, dice):
    return (dice.choice(("Light", "Gear", "SAS", "Custom01")),) if view.pilot else None


@move(1)
def marker(play, me, text):
    me.send("marker", "own", text, "false")
    return Effect()


@options(marker)
def _(view, dice):
    return (f"M{view.play.number}",) if view.flies else None


# --- several players aboard ---

@move(20, joint=True)
def give(play, me, player, role):
    me.send("control", "give", f"Player{player}", role)
    lock = {"Pilot": "pilot", "Engineer": "engineer", "Navigator": "navigator"}[role]
    kit.wait(f"{player} is the {role}", 15, lambda: me.send("aboard")[lock] == f"Player{player}", me)
    return Effect()


@options(give)
def _(view, dice):
    aboard = sorted(player for player in view.others if player != view.player) if view.pilot else []
    return (dice.choice(aboard)[6:], dice.choice(("Pilot", "Pilot", "Engineer", "Navigator"))) if aboard else None


@move(20, joint=True)
def ask(play, me, answer):
    pilot = play.games[me.send("aboard")["pilot"][6:]]
    me.send("control", "ask")
    kit.wait("the pilot is asked", 10, lambda: pilot.send("control", "state")["question"], pilot)
    pilot.send("control", "press", answer)
    kit.wait("the answer arrives", 10, lambda: me.send("control", "state")["waits"] is None, me)
    if answer == "Give":
        kit.wait("the passenger flies", 15, lambda: not me.send("status")["spectating"] and pilot.send("status")["spectating"])
    return Effect()


@options(ask)
def _(view, dice):
    pilots = view.passenger and [g for g, v in view.play.views.items() if not v.offline and v.pilot and v.own == view.own]
    return (dice.choice(("Give", "Give", "Keep")),) if pilots else None


# --- on foot ---

@move(3)
def stroll(play, me, seconds):
    with kit.holding(me, "EVA_forward"):
        time.sleep(int(seconds))
    me.send("hold", play.dice.choice(("EVA_Jump", "EVA_Lights", "EVA_Helmet", "EVA_TogglePack")), 0.1)
    time.sleep(1)
    return Effect()


@options(stroll)
def _(view, dice):
    return (dice.randint(2, 6),) if view.on_foot and view.stands else None


@move(1)
def gesture(play, me, number):
    clips = me.send("gestures")
    me.send("gesture", clips[int(number) % len(clips)])
    return Effect()


@options(gesture)
def _(view, dice):
    return (dice.randrange(4),) if view.on_foot and view.stands else None


@move(15, needs=lambda view, args: {args[0]}, upsets=lambda view, args: {view.own})
def board(play, me, name):
    ship, own = play.find(name), kit.active(me)["id"]
    if kit.vessels(me)[ship]["situation"] in STANDS:
        me.send("stand", 6, 0, ship)
    else:
        me.send("tohatch", ship)
    time.sleep(1)
    me.send("board", ship)
    kit.wait(f"{me.name} is aboard", 30, lambda: kit.active(me)["id"] == ship, me)
    return Effect(gone=[own], changed=[ship])


@options(board)
def _(view, dice):
    if not view.on_foot:
        return None
    ships = [label for label, v in sorted(view.vessels.items()) if label != view.own and label in view.ours and v["loaded"] and not v["packed"] and v["freeSeats"] > v["openSeats"] and v["type"] != "EVA"
             and (view.orbits and v["situation"] == "ORBITING" or view.stands and v["situation"] in STANDS)]
    return (dice.choice(ships),) if ships else None


@move(4, upsets=lambda view, args: {view.own})
def bring(play, me, name):
    """The rover that LMP puts beside a kerbal at the space center."""
    before = me.send("world")["vessels"]
    old = own_rover(play, me)
    me.send("rover")
    time.sleep(5)
    after = me.send("world")["vessels"]
    new = [i for i in after if i not in before and after[i]["type"] == "Rover"]
    if not new:
        raise Refused("no rover")
    return Effect(new={name: new[0]}, gone=old)


@options(bring)
def _(view, dice):
    return (view.play.next_name(view.game),) if view.on_foot and view.stands and view.at_home else None


@move(15, needs=lambda view, args: {args[0]}, upsets=lambda view, args: {view.own})
def sit(play, me, name):
    rover, own = play.find(name), kit.active(me)["id"]
    me.send("stand", 4, 0, rover)
    time.sleep(3)
    me.send("sitdown", rover)
    me.until("sits in the rover", 20, lambda s: kit.active(me)["id"] == rover)
    return Effect(gone=[own], changed=[rover])


@options(sit)
def _(view, dice):
    rovers = view.on_foot and view.stands and view.near(300, lambda v: v["openSeats"] and not v["packed"])
    return (dice.choice(rovers),) if rovers else None


@move(12, upsets=lambda view, args: {view.own})
def drive(play, me, seconds):
    with kit.holding(me, "WHEEL_THROTTLE_UP"):
        time.sleep(int(seconds))
    me.send("park")
    time.sleep(3)
    return Effect(changed=[kit.active(me)["id"]])


@options(drive)
def _(view, dice):
    return (dice.randint(2, 6),) if view.pilot and view.stands and view.ship["type"] == "Rover" and view.ship["crew"] else None


@move(6, upsets=lambda view, args: {view.own})
def stand(play, me, name):
    """Gets up from the seat of a rover."""
    rover, seated = kit.active(me), me.send("aboard")["own"]
    kerbal = seated or rover["crew"][0]
    me.send("leaveseat", kerbal)

    def outside():
        return [i for i, v in kit.vessels(me).items() if v["type"] == "EVA" and v["crew"] == [kerbal]]

    kit.wait("the kerbal stands beside the rover", 20, outside, me)
    return Effect(new={name: outside()[0]}, changed=[rover["id"]])


@options(stand)
def _(view, dice):
    return (view.play.next_name(view.game),) if view.pilot and view.stands and view.sits_outside else None


@move(3)
def visit(play, me, building):
    """Into a building through its door, and out again."""
    kit.go_in(me, building)
    kit.is_inside(me, building)
    time.sleep(2)
    me.send("leavebuilding")
    me.until("is on foot again", 120, lambda s: s["scene"] == "FLIGHT" and s["flightReady"])
    kit.wait("physics starts for the kerbal", 60, lambda: not kit.active(me)["packed"], me)
    return Effect()


@options(visit)
def _(view, dice):
    if not view.on_foot or not view.stands or not view.at_home:
        return None
    return (dice.choice([*kit.SCENES, "AstronautComplex", *(("MissionControl", "Administration", "Research") if view.career else ())]),)


# --- everybody together ---

@move(2, joint=True)
def warp(play, me, index, seconds):
    online = play.online()
    me.send("rate", index)
    time.sleep(0.5)
    if me.send("clock")["state"] == "Idle":
        raise Refused(f"KSP does not warp here: {me.send('clock')['notice']}")
    for game in online:
        if game is not me:
            kit.wait(f"{game.name} is asked", 10, lambda: game.send("clock")["missing"] and f"Player{game.name}" in game.send("clock")["missing"], game)
            game.send("rate", 1)
    kit.wait("time runs faster for all", 10, lambda: all(game.send("clock")["state"] == "Warping" for game in online))
    time.sleep(int(seconds))
    play.dice.choice(online).send("rate", 0)
    kit.wait("time runs normally for all", 15, lambda: all(game.send("clock")["state"] == "Idle" and game.send("clock")["index"] == 0 for game in online))
    return Effect()


@options(warp)
def _(view, dice):
    calm = all(v.offline or v.scene in ("SPACECENTER", "TRACKSTATION") or v.own and v.ship["situation"] in SAFE_TO_LEAVE for v in view.play.views.values())
    return (dice.randint(2, 4), dice.randint(4, 12)) if calm else None


@move(3, joint=True)
def save(play, me):
    time.sleep(max(0, play.saved_at + 11 - time.time()))  # the server refuses one sooner
    kit.save_together(me, play.online())
    play.saved_at = time.time()
    play.saved = play.world, [game.name for game in play.online()]
    return Effect()


@options(save)
def _(view, dice):
    return () if view.own else None


@move(5, joint=True)
def back(play, me):
    world, _ = play.saved
    kit.go_back(me, play.online(), "Accept")
    return Effect(world=world, same_career=True)


@options(back)
def _(view, dice):
    return () if view.own and view.play.saved and view.play.saved[1] == [game.name for game in view.play.online()] == list(view.play.games) else None


@move(8, joint=True)
def revert(play, me, button, name):
    """KSP's button. To the launch means that the same craft is launched again, with a new number."""
    own, offered = kit.active(me)["id"], me.send("reverts")
    if not (offered["launch"] if button == "launch" else offered["editor"]):
        raise Refused(f"KSP does not offer it: {offered}")
    kit.press_revert(me, play.online(), button)
    return Effect(world=play.launched.get(own, play.world), new={name: kit.active(me)["id"]} if button == "launch" else {}, same_career=button == "editor")


@options(revert)
def _(view, dice):
    ours = view.pilot and view.ship["id"] in view.play.launched and list(view.play.games) == [game.name for game in view.play.online()]
    return (dice.choice(("launch", "editor")), view.play.next_name(view.game)) if ours else None


# --- leaving and coming back ---

@move(1)
def rejoin(play, me):
    me.send("disconnect")
    kit.join(me)
    return Effect(gone=own_rover(play, me))


@options(rejoin)
def _(view, dice):
    return ()


@move(1)
def quit_(play, me):
    me.send("disconnect")
    kit.main_menu(me)
    play.away.add(me.name)
    return Effect()


@options(quit_)
def _(view, dice):
    return () if len(view.play.online()) > 1 else None


@move(1)
def kill(play, me):
    me.stop()
    log = me.run_dir / f"{me.name}.KSP.log"
    log.rename(me.run_dir / f"{me.name}.killed{play.number}.KSP.log")
    play.away.add(me.name)
    play.dead[me.name] = play.number
    play.logs.pop(me.name, None)
    me.start()
    return Effect()


@options(kill)
def _(view, dice):
    return () if len(view.play.online()) > 1 and not view.play.dead and view.play.number > 5 else None


@move(20)
def come(play, me):
    """Joins again, after leaving or after the game was killed. That one starts in the background for some steps."""
    if play.dead.pop(me.name, None) is not None:
        me.start_again_if_stuck()
        me.until("main menu", 300, lambda s: s["scene"] == "MAINMENU")
        me.send("keepcrew", "true")
    kit.join(me)
    play.away.discard(me.name)
    return Effect(gone=own_rover(play, me))


@move(1, joint=True)
def server(play, me):
    kit.restart_server(play.online())
    return Effect()


@options(server)
def _(view, dice):
    return ()


@move(0, joint=True)
def bubble(play, me, meters):
    """Only the first step of some plays."""
    kit.restart_server(play.online(), SafetyBubbleDistance=meters)
    play.bubble = float(meters) > 0
    return Effect()


# --- the play ---

class Play:
    def __init__(self, games, run_dir):
        self.games = {game.name: game for game in games}
        self.run_dir = run_dir
        self.labels, self.made = {}, Counter()
        self.away, self.dead = set(), {}
        self.saved, self.launched = None, {}  # the world at the last quicksave, and before the launch of a vessel
        self.logs, self.exceptions, self.known, self.known_exceptions = {}, {}, set(), set()
        self.world, self.seen, self.views = {"vessels": {}, "locks": []}, {}, {}
        self.saved_at, self.bubble, self.leaving = 0, False, 0
        self.careers = {}  # of each agency, as a game of it knew it last
        self.taken_sites, self.number, self.dice = [], 0, random.Random(0)
        self.memory, self.trace, self.slowest = {}, [], []

    def online(self):
        return [game for name, game in self.games.items() if name not in self.away]

    def next_name(self, game):
        return f"{game.name.lower()}{self.made[game.name] + 1}"

    def find(self, name):
        found = [i for i, label in self.labels.items() if label == name]
        if not found:
            raise Refused(f"there is no {name}")
        return found[-1]

    def stand_at(self, site):
        """The names of all vessels there. The next launch takes away what nobody flies in that moment."""
        return {self.labels.get(i) for i, v in self.world["vessels"].items() if v["situation"] in STANDS
                and any(kit.meters(v, {"lat": lat, "lon": lon}) < 90 for lat, lon in SITES[site])}

    def left_at(self, site):
        """KSP recovers a craft that stands there and that nobody flies. Without the safety bubble nobody launches from such a site."""
        flown = " ".join(lock for lock in self.world["locks"] if lock.startswith("Control"))
        return [i for i, v in self.world["vessels"].items() if v["situation"] in STANDS and i not in flown
                and any(kit.meters(v, {"lat": lat, "lon": lon}) < 90 for lat, lon in SITES[site])]

    # What everybody knows

    def server_world(self):
        kit.server.command("/backup now", "Manual backup completed")
        universe = kit.server.data / "Universe"
        world = {"vessels": {}, "kerbals": {}, "careers": {}}
        for file in (universe / "Vessels").glob("*.txt"):
            text = file.read_text(errors="replace")
            head = dict(re.findall(r"^(name|type|sit|lat|lon) = (.*?)\s*$", text, re.M))
            world["vessels"][file.stem] = {"name": head.get("name"), "type": head.get("type"), "situation": head.get("sit"),
                                           "lat": float(head.get("lat", 0)), "lon": float(head.get("lon", 0)),
                                           "parts": sorted(int(uid) for uid in re.findall(r"^\tuid = (\d+)", text, re.M)),
                                           "crew": sorted(re.findall(r"^\tcrew = (.+?)\s*$", text, re.M))}
        for folder in [universe / "Kerbals", *universe.glob("Agencies/*/Kerbals")]:
            agency = "" if folder.parent == universe else folder.parent.name
            world["kerbals"][agency] = {f.stem: re.search(r"^\s*state = (\w+)", f.read_text(errors="replace"), re.M)[1] for f in folder.glob("*.txt")}
        for folder in universe.glob("Agencies/*/Scenarios"):
            values = {}
            for name, key in (("Funding", "funds"), ("ResearchAndDevelopment", "sci"), ("Reputation", "rep")):
                file = folder / f"{name}.txt"
                found = file.exists() and re.search(rf"^{key} = (\S+)", file.read_text(errors="replace"), re.M)
                values[key] = float(found[1]) if found else None
            world["careers"][folder.parent.name] = values
        started = kit.server.log.stat().st_size
        kit.server.command("/listlocks")
        kit.server.command("/countclients", "Online Players:")
        with kit.server.log.open("rb") as log:
            log.seek(started)
            lines = log.read().decode(errors="replace").splitlines()
        kinds = "AsteroidComet|Kerbal|Spectator|Avatar|Control|Update|UnloadedUpdate|Engineer|Navigator"
        world["locks"] = sorted(found[1] for line in lines if (found := re.search(rf"\]: ((?:{kinds}) - (?:.+ - )?Player\w+)\s*$", line)))
        return world

    def observe(self):
        """What the server and every game know at this moment."""
        world, seen = self.server_world(), {}
        for name, game in self.games.items():
            if name in self.away:
                seen[name] = None
                continue
            status = game.send("status")
            if status["lmp"] != "Running":
                raise AssertionError(f"{name} lost the connection: {status}")
            seen[name] = {**status, "world": game.send("world"), "aboard": game.send("aboard") if status["flightReady"] else None,
                          "agency": str(game.send("agency")["id"]).replace("-", "")}
        return world, seen

    def differences(self, world, seen):
        """Where the games and the server do not agree, and what cannot be."""
        found = []
        ships = {i: v for i, v in world["vessels"].items() if v["type"] != "Debris"}
        players = {f"Player{game.name}" for game in self.online()}

        def name(vessel):
            return f"{self.labels.get(vessel, '?')} {vessel[:8]}"

        for player, view in seen.items():
            if not view:
                continue
            mine = view["world"]
            if view["scene"] in ("FLIGHT", "SPACECENTER", "TRACKSTATION"):
                theirs = {i: v for i, v in mine["vessels"].items() if v["type"] != "Debris"}
                found += [f"{player} does not have {name(i)} ({ships[i]['name']})" for i in ships.keys() - theirs.keys()]
                found += [f"the server does not have {name(i)} ({theirs[i]['name']}), which {player} has" for i in theirs.keys() - ships.keys()]
                for i in ships.keys() & theirs.keys():
                    if sorted(theirs[i]["parts"]) != ships[i]["parts"]:
                        found.append(f"{name(i)} has {len(theirs[i]['parts'])} parts for {player} and {len(ships[i]['parts'])} on the server"
                                     + (", other ones" if len(theirs[i]["parts"]) == len(ships[i]["parts"]) else ""))
                    if theirs[i]["crew"] != ships[i]["crew"]:
                        found.append(f"the crew of {name(i)} is {theirs[i]['crew']} for {player} and {ships[i]['crew']} on the server")
                    if theirs[i]["situation"] != ships[i]["situation"] and {theirs[i]["situation"], ships[i]["situation"]} - STANDS:
                        found.append(f"{name(i)} is {theirs[i]['situation']} for {player} and {ships[i]['situation']} on the server")
                parts = Counter(part for v in mine["vessels"].values() for part in v["parts"])
                if twice := [part for part, count in parts.items() if count > 1]:
                    owners = sorted({name(i) for i, v in mine["vessels"].items() if set(v["parts"]) & set(twice)})
                    found.append(f"{player} has {len(twice)} parts in two vessels: {owners}")
                places = Counter(k for v in mine["vessels"].values() for k in v["crew"])
                found += [f"{k} is in {count} places for {player}" for k, count in places.items() if count > 1]
                found += [f"{k} is outside or aboard for {player}, but {state}" for k, state in mine["kerbals"].items() if k in places and state != "Assigned"]
                found += [f"{k} is nowhere for {player}, but {state}" for k, state in mine["kerbals"].items() if k not in places and state == "Assigned"]
            if mine["unloadable"]:
                found.append(f"{player} cannot load {mine['unloadable']}")
            roster = world["kerbals"].get(view["agency"]) or world["kerbals"].get("", {})
            for k in roster.keys() | mine["kerbals"].keys():
                if roster.get(k) != mine["kerbals"].get(k):
                    found.append(f"{k} is {mine['kerbals'].get(k)} for {player} and {roster.get(k)} on the server")
            # An agency can have an own lock for its contracts, which the server does not list.
            existing = [lock for lock in mine["locks"] if not lock.startswith("Contract") and (
                not (i := re.search(r" - ([0-9a-f-]{36}) - ", lock)) or i[1] in world["vessels"])]
            if missing := set(world["locks"]) - set(existing):
                found.append(f"{player} does not know the locks {sorted(missing)}")
            if more := set(existing) - set(world["locks"]):
                found.append(f"only {player} knows the locks {sorted(more)}")
            if view["scene"] == "FLIGHT":
                own = next((i for i, v in mine["vessels"].items() if v["active"]), None)
                holds = f"Control - {own} - Player{player}" in world["locks"]
                if holds == view["spectating"]:
                    found.append(f"{player} is {'only a passenger' if view['spectating'] else 'the pilot'} in {name(own or '?')}, "
                                 f"but has {'the' if holds else 'no'} lock to control it")
            elif controls := [lock for lock in world["locks"] if lock.startswith("Control") and lock.endswith(f"Player{player}")]:
                found.append(f"{player} is in {view['scene']} and still controls {controls}")
            if abs(mine["behind"]) > 1 and mine["rate"] == 1:
                found.append(f"the clock of {player} is {mine['behind']:.1f} s behind")
            found += self.career_differences(player, view, world["careers"].get(view["agency"]))
        found += self.different_careers(seen)
        found += self.other_places([(player, view["world"]["vessels"]) for player, view in seen.items() if view and view["scene"] != "EDITOR"])
        found += [f"a lock of somebody who is not there: {lock}" for lock in world["locks"] if lock.rsplit(" - ", 1)[1] not in players]
        states = {}  # agencies with their own kerbals can have the same names
        for roster in world["kerbals"].values():
            for k, state in roster.items():
                states.setdefault(k, set()).add(state)
        found += [f"a lock for a kerbal who is {' or '.join(sorted(states[k]))}: {lock}" for lock in world["locks"]
                  if lock.startswith("Kerbal") and "Assigned" not in states.get(k := lock.split(" - ")[1], {"Assigned"})]
        places = Counter(k for v in world["vessels"].values() for k in v["crew"])
        found += [f"{k} is in {count} places on the server" for k, count in places.items() if count > 1]
        teams = {}
        for player, view in seen.items():
            if view and (career := view["world"]["career"]):
                # KSP says who reached a milestone, with or without a crew, only after the next loading screen.
                career = {**career, "milestones": career["milestones"] and {path: state.split(",")[0] for path, state in career["milestones"].items()}}
                teams.setdefault(view["agency"], []).append((player, career))
        for (one, mine), *others in teams.values():
            for other, theirs in others:
                for key in ("technologies", "milestones", "contracts", "buildings", "strategies", "experimentalParts"):
                    if mine[key] is not None and theirs[key] is not None and mine[key] != theirs[key]:
                        found.append(f"{one} and {other} have other {key}: {compare(mine[key], theirs[key])}")
        return sorted(found)

    def other_places(self, games):
        """Vessels that two games show at different places."""
        found = []
        for (one, mine), (other, theirs) in itertools.combinations(games, 2):
            for i in mine.keys() & theirs.keys():
                a, b = mine[i], theirs[i]
                if a["body"] != b["body"]:
                    found.append(f"{self.labels.get(i, i[:8])} is at {a['body']} for {one} and at {b['body']} for {other}")
                elif {a["situation"], b["situation"]} <= STANDS:
                    away, higher = kit.meters(a, b), a["alt"] - b["alt"]
                    if away > 5 or abs(higher) > 2:
                        found.append(f"{self.labels.get(i, i[:8])} stands {away:.0f} m away and {higher:.0f} m higher for {one} than for {other}")
                elif a["situation"] == b["situation"] == "ORBITING" and abs(a["axis"] - b["axis"]) > 3000:
                    found.append(f"{self.labels.get(i, i[:8])} is in an orbit of {a['axis'] / 1000:.0f} km for {one} and {b['axis'] / 1000:.0f} km for {other}")
        return found

    def lost_progress(self, seen, effects, moves):
        """What a career has no longer although nobody gave it up, also when all agree about it."""
        found, now = [], {}
        for view in seen.values():
            if view and view["world"]["career"] and view["world"]["career"]["funds"] is not None:
                now.setdefault(view["agency"], view["world"]["career"])
        whats = {text.split(".")[1] for text in moves}
        for agency, career in now.items():
            before = self.careers.get(agency)
            if any(effect.world for effect in effects):
                before = None
            career.update({what: before[what] for what in career if before and career[what] is None})  # the editor does not know all of it
            if not before:
                continue
            found += [f"{what} is not researched any more" for what in set(before["technologies"]) - set(career["technologies"])]
            found += [f"the milestone {path} is not {state.split(',')[0]} any more" for path, state in (before["milestones"] or {}).items()
                      if state.startswith("complete") and not (career["milestones"] or {}).get(path, "").startswith("complete")]
            found += [f"the {what} went from level {level} to {career['buildings'][what]}" for what, level in before["buildings"].items() if career["buildings"][what] < level]
            found += [f"the strategy {what} ended" for what in set(before["strategies"] or ()) - set(career["strategies"] or ())]
            if career["funds"] < before["funds"] - 1 and not whats & PAYS:
                found.append(f"nobody bought anything, but the funds went from {before['funds']:.0f} to {career['funds']:.0f}")
            if career["science"] < before["science"] - 0.1 and "research" not in whats:
                found.append(f"nobody researched anything, but the science went from {before['science']:.1f} to {career['science']:.1f}")
        self.careers.update(now)
        return found

    @staticmethod
    def different_careers(seen):
        """Members of one agency have the same of everything."""
        found, first = [], {}
        for player, view in seen.items():
            if not view or not view["world"]["career"]:
                continue
            career = {what: view["world"]["career"][what] for what in ("technologies", "milestones", "strategies", "experimentalParts", "contracts", "buildings")}
            if view["scene"] == "EDITOR":
                continue
            career["milestones"] = {path: state.split(",")[0] for path, state in (career["milestones"] or {}).items()}
            other, theirs = first.setdefault(view["agency"], (player, career))
            found += [f"{player} and {other} have other {what}: {compare(career[what], theirs[what])}" for what in career if career[what] != theirs[what]]
        return found

    @staticmethod
    def career_differences(player, view, career):
        mine = view["world"]["career"]
        if not mine or not career:
            return []
        return [f"{player} has {mine[key]:.1f} {key} and the server {career[there] or 0:.1f}"
                for key, there, tolerance in (("funds", "funds", 1), ("science", "sci", 0.1), ("reputation", "rep", 0.5))
                if mine[key] is not None and abs(mine[key] - (career[there] or 0)) > tolerance]

    def unexplained(self, before, after, effects, seen):
        """What changed on the server although nobody did that."""
        before = next((e.world for e in effects if e.world), before)
        old, new = ({i: v for i, v in world["vessels"].items() if v["type"] != "Debris"} for world in (before, after))
        gone, changed, lost = (set().union(*(getattr(e, what) for e in effects)) for what in ("gone", "changed", "lost"))
        at_home = {f"Rover of Player{name}" for name, view in seen.items() if view and view["scene"] == "SPACECENTER"}
        gone |= {i for i, v in old.items() if v["name"] in at_home}  # LMP takes an empty rover away when its player is there
        made = {i: label for e in effects for label, i in e.new.items()}
        if any(effect.same_career for effect in effects):
            found = [f"the career had {brief(career)} and has {brief(now)} after going back" for agency, career in before["careers"].items()
                     if any(abs((career[what] or 0) - ((now := after["careers"].get(agency, {})).get(what) or 0)) > 1 for what in career)]
        else:
            found = []
        found += [f"{self.labels.get(i, '?')} {i[:8]} ({old[i]['name']}, {old[i]['crew']}) is gone" for i in old.keys() - new.keys() - gone - changed]
        pieces = {part for i in gone | changed if i in old for part in old[i]["parts"]}  # a stage can go on as a vessel of its own
        found += [f"{i[:8]} ({new[i]['name']}, {new[i]['crew']}) came from nowhere" for i in new.keys() - old.keys() - made.keys()
                  if not new[i]["parts"] or not set(new[i]["parts"]) <= pieces]
        found += [f"the new {label} {i[:8]} is not there" for i, label in made.items() if i not in new]
        for i in old.keys() & new.keys() - changed:
            for what in ("parts", "crew"):
                if old[i][what] != new[i][what]:
                    found.append(f"nobody touched {self.labels.get(i, '?')} {i[:8]}, but its {what} went from {brief(old[i][what])} to {brief(new[i][what])}")
        for effect in effects:
            were = {part for i in effect.gone | effect.changed if i in old for part in old[i]["parts"]}
            if effect.keeps_parts and (missing := were - {part for v in after["vessels"].values() for part in v["parts"]}):
                found.append(f"{len(missing)} parts of {[self.labels.get(i, i[:8]) for i in effect.gone | effect.changed]} are gone")
        for agency, roster in before.get("kerbals", {}).items():
            now = after["kerbals"].get(agency, {})
            for kerbal, state in roster.items():
                if kerbal not in now:
                    found.append(f"{kerbal} is not in the crew any more")
                elif now[kerbal] in ("Dead", "Missing") and state not in ("Dead", "Missing") and kerbal not in lost:
                    found.append(f"{kerbal} is {now[kerbal]}")
        return found

    def new_exceptions(self):
        """Exceptions in the log of a game that LMP has a part in or that do not end, and errors of the server. Each kind once."""
        found = []
        for name, log in [*((game.name, game.log) for game in self.games.values()), ("server", kit.server.log)]:
            if name in self.dead or not log.exists():
                continue
            start = self.logs.get(name, 0)
            with log.open("rb") as file:
                file.seek(start)
                text = file.read()
            text = text[:text.rfind(b"\n") + 1]
            self.logs[name] = start + len(text)
            text = text.decode(errors="replace")
            blocks = re.findall(r"^\[EXC [^\]]*\] (.*\n(?:(?!\[\w{3} \d).*\n)*)", text, re.M) if name != "server" else \
                re.findall(r"^(\[[\d:]+\]\[(?:Error|Fatal|Exception).*)$", text, re.M)
            counts = Counter()
            for block in blocks:
                kind = re.sub(r"[0-9a-f]{8}-[0-9a-f-]{27}|0x[0-9a-f]+|(?<=<)[0-9a-f]{32}(?=>)|\d+", "#", block)
                kind = f"{'server' if name == 'server' else 'game'}: " + " | ".join(line.strip() for line in kind.splitlines()[:5] if line.strip())[:500]
                if any(re.search(known, block) for known in EXPECTED_EXCEPTIONS):
                    continue
                counts[kind] += 1
                self.exceptions.setdefault(kind, []).append((self.number, name))
                if kind not in self.known_exceptions and (name == "server" or "Lmp" in block or counts[kind] == TOO_MANY_EXCEPTIONS):
                    self.known_exceptions.add(kind)
                    found.append(f"an exception, {name}: {kind}")
        return found

    # Steps

    def begin(self):
        for game in self.games.values():
            game.send("keepcrew", "true")
            self.logs[game.name] = game.log.stat().st_size
        self.logs["server"] = kit.server.log.stat().st_size
        first = next(iter(self.games.values()))
        if first.send("world")["career"]:  # a new agency cannot pay for most of the crafts, or build them, or plan a maneuver
            parts = {part for craft in CRAFTS.values() for part in re.findall(r"^\s*part = (\S+)_\d+\s*$", (first.install / "Ships" / craft).read_text(errors="replace"), re.M)}
            members = {game.send("agency")["id"]: game for game in self.games.values()}
            for agency in members:
                kit.server.command(f"/setagencyfunds {agency} 5000000")
                kit.server.command(f"/setagencyscience {agency} 10000")
            time.sleep(2)
            for game in self.games.values():
                game.send("upgradeall", "now")
                time.sleep(3)
            for game in members.values():
                if locked := game.send("partslocked", *sorted(parts)):
                    kit.research_for(game, [], *locked)
        faults = self.settle([], 30)
        if faults:
            raise AssertionError("the games do not agree before the first step:\n       " + "\n       ".join(faults))

    def settle(self, effects, seconds):
        """Waits until all agree again. Answers what is still wrong after that."""
        started, before, faults = time.time(), self.world, []
        while True:
            world, seen = self.observe()
            faults = [f for f in self.differences(world, seen) + (self.unexplained(before, world, effects, seen) if effects else []) if f not in self.known]
            if not faults or time.time() - started > seconds:
                break
            time.sleep(1)
        self.settled = time.time() - started
        self.world, self.seen = world, seen
        if any(effect.world for effect in effects):
            self.saved, self.launched = None, {}
        self.known = set(self.differences(world, seen))
        self.views = {name: View(self, game, seen[name]) for name, game in self.games.items()}
        return faults

    def choose(self, dice):
        """The moves of the next step: one of a player, or one of each at the same time."""
        self.taken_sites, self.leaving = [], 0
        chosen, needed, upset = [], set(), set()
        together = dice.random() < 0.5
        for name in dice.sample(sorted(self.games), len(self.games)):
            view, possible = self.views[name], []
            for what, do in MOVES.items():
                if name in self.away:
                    waited = self.number - self.dead.get(name, -99)
                    args = () if what == "come" and waited > 4 else None
                elif what == "come" or do.joint and chosen:
                    args = None
                else:
                    sites = list(self.taken_sites)
                    args = do.options(view, dice)
                    sites, self.taken_sites = self.taken_sites, sites
                if args is None:
                    continue
                needs, upsets = (rule(view, args) if name not in self.away else set() for rule in (do.needs, do.upsets))
                if (needs | upsets) & upset or upsets & needed:
                    continue
                possible.append((what, args, needs, upsets))
            if not possible:
                continue
            what, args, needs, upsets = dice.choices(possible, [MOVES[p[0]].weight for p in possible])[0]
            needed, upset = needed | needs, upset | upsets
            if what in ("launch", "rollout"):
                self.taken_sites.append(args[1] if what == "launch" else "LaunchPad")
            self.leaving += what in ("launch", "rollout", "walk")
            chosen.append(".".join([name, what, *map(str, args)]))
            if MOVES[what].joint or not together:
                break
        return chosen

    def do(self, text):
        name, what, *args = text.split(".")
        game = self.games[name]
        try:
            effect = MOVES[what](self, game, *args)
        except Refused as error:
            print(f"       {text}: refused, {error}", flush=True)
            return Effect()
        except RuntimeError as error:
            if "InvalidOperationException" not in str(error):
                raise
            print(f"       {text}: refused, {str(error).splitlines()[0][:300]}", flush=True)
            return Effect()
        for label, vessel in effect.new.items():
            self.labels[vessel] = label
            self.made[label[0].upper()] = max(self.made[label[0].upper()], int(label[1:]))
        return effect

    def step(self, moves):
        started = time.time()
        with concurrent.futures.ThreadPoolExecutor(len(moves)) as pool:
            effects = list(pool.map(self.do, moves))
        took = time.time() - started
        if len(moves) == 1 and re.search(r"\.(launch|rollout)\b", moves[0]):
            self.launched.update({vessel: self.world for vessel in effects[0].new.values()})
        killed = any(".kill" in text for text in moves)
        faults = self.settle(effects, 75 if killed else 40)
        faults += self.lost_progress(self.seen, effects, moves) + self.new_exceptions()
        rates = self.frame_rates()
        print(f"  {self.number:3} {'-'.join(moves)}   {took:.0f} s, all agree after {self.settled:.0f} s{rates}", flush=True)
        self.trace.append({"step": self.number, "moves": moves, "server": self.world, "seen": self.seen, "faults": faults})
        return faults

    def frame_rates(self):
        """Memory in MB and frames per second of every game since the last step."""
        text = ""
        for name, view in self.seen.items():
            if not view:
                self.memory.pop(name, None)
                continue
            frame, seconds = view["world"]["frame"], view["world"]["seconds"]
            before = self.memory.get(name)
            status = kit.Path(f"/proc/{self.games[name].process.pid}/status")
            used = next((int(line.split()[1]) // 1024 for line in status.read_text().splitlines() if line.startswith("VmRSS")), 0) if status.exists() else 0
            if before and seconds > before[1]:
                text += f", {name} {used} MB {(frame - before[0]) / (seconds - before[1]):.0f}/s"
            self.memory[name] = frame, seconds
        return text

    def everybody_back(self):
        for name, game in self.games.items():
            if name in self.away:
                come(self, game)
            game.send("keepcrew", "false")


PAYS = {"launch", "rollout", "bring", "hire", "revert", "back", "crash", "sink"}  # KSP also takes a fine for a contract that failed


def compare(one, other):
    if isinstance(one, dict):
        return {key: (one.get(key), other.get(key)) for key in sorted({*one, *other}) if one.get(key) != other.get(key)}
    return sorted(set(one) ^ set(other))


def brief(things):
    return things if len(things) < 6 else f"{len(things)}"


def run(gametest, games, what, server_every=None):
    """With server_every the server also starts again after so many steps each time."""
    global kit
    kit = gametest
    if script := re.search(r"[A-Z]\.", what):
        steps, seed, script = None, 0, [step.split("-") for step in what.split(",")]
    else:
        seed, steps = (int(number) for number in what.split("-"))
        script = [None] * steps
    play, played, faults = Play(games, games[0].run_dir), [], []
    try:
        play.begin()
        for play.number, moves in enumerate(script, 1):
            play.dice = random.Random(f"{seed} {play.number}")
            if play.number == 1 and not moves and (server_every or seed % 2 == 0):
                moves = [f"{games[0].name}.bubble.100"]
            if not server_every and not moves and seed % 3 == 0:
                pilot, flight = games[0].name, play.number - (seed % 2 == 0)
                if flight == 1:
                    moves = [f"{pilot}.launch.{play.dice.choice(('kx', 'orbiter', 'lander', 'flea'))}.LaunchPad.{pilot.lower()}{play.number}"]
                elif flight == 2:
                    moves = [f"{pilot}.{play.dice.choice(('orbit.250', 'hop.3', 'hop.25', 'hop.60'))}"]
            if server_every and play.number % server_every == 0:
                moves = [f"{play.online()[0].name}.server"]
            moves = moves or play.choose(play.dice)
            if not moves:
                raise AssertionError(f"nobody can do anything: {play.seen}")
            played.append("-".join(moves))
            try:
                found = play.step(moves)
            except Exception as error:
                where = "" if isinstance(error, TimeoutError) else traceback.format_exc()[-800:]
                found = [f"{'-'.join(moves)}: {type(error).__name__}: {error}", *([where] if where else [])]
                print(f"  {play.number:3} {played[-1]}", flush=True)
                ends = True
            else:
                ends = False
            if found:
                faults.append((play.number, found))
                print(f"       FAULT in step {play.number} of seed {seed}:\n         " + "\n         ".join(found), flush=True)
                print(f"       again with: random_play-{','.join(played)}", flush=True)
            if ends or len(faults) == FAULTS_UNTIL_THE_END:
                break
    finally:
        with (play.run_dir / f"random_play-{seed}-{int(time.time())}.jsonl").open("w") as file:
            for line in play.trace:
                file.write(json.dumps(line) + "\n")
        for kind, when in sorted(play.exceptions.items(), key=lambda e: -len(e[1])):
            print(f"       {len(when)} x since step {when[0][0]}: {kind[:250]}", flush=True)
    play.everybody_back()
    if faults:
        raise AssertionError(f"seed {seed}: " + "; ".join(f"step {number}: {found[0][:200]}" for number, found in faults))

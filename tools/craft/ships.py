"""Writes the ready ships for the first missions (docs/design/first-missions.md) and prints what they can do.

    python3 tools/craft/ships.py <folder of KSP 1.12.5> [--check]

With --check it only compares the files with what it would write. Where the nodes of a part are comes from the player's KSP, so nothing of KSP is in here."""
import sys
from pathlib import Path

import parts
from craft import Craft, Group

FOLDER = Path(__file__).parents[2] / "LmpClient/Resources/ReadyShips"
POD_LEANS = 16.6  # degrees, the side of the Mk1 pod
# What a flight takes that is flown well, in m/s in a vacuum
SPACE, ORBIT, MEET, MUN = 1750, 3450, 350, 1450
LAND_ON_MUN = 1160


def pods(craft):
    """Two pods above each other, a seat for each player. The parachute that sits on top is too weak for both, and with it they fall with 289 m/s. KSP opens no
    parachute at that speed. With two at the sides they are slower and land with 5 m/s."""
    upper = craft.root("mk1pod.v2")
    lower = upper.under("mk1pod.v2")
    lower.around("parachuteRadial", 2, 0.0, 0.504, 0, 0, POD_LEANS)
    return upper, lower


def instruments(upper, lower):
    """An instrument keeps what it measured until it is at home, so there are two of each. The key 1 makes all experiments of the upper pod, its crew report
    too, and the key 2 those of the lower one. They need no technology that the pods and their parachutes do not need."""
    upper.key, lower.key = 1, 2
    side = lambda height: 0.625 - 0.2985 * (height + 0.405)
    for name, height, angle, key in (("GooExperiment", 0.0, 0, 1), ("sensorThermometer", 0.1, 170, 1), ("sensorBarometer", 0.1, 190, 1),
                                     ("sensorThermometer", -0.15, 170, 2), ("sensorBarometer", -0.15, 190, 2)):
        for placed in upper.around(name, 1, height, side(height), angle, None, POD_LEANS):
            placed.key = key


def row(part, name, count):
    for _ in range(count):
        part = part.under(name)
    return part


def without_monopropellant(*pods):
    """They have no thrusters for it."""
    for pod in pods:
        pod.fuel = {"ElectricCharge": 50.0, "MonoPropellant": 0.0}


def boosters(tank, name, count, height, hangs, ignite, drop, decoupler="radialDecoupler", radius=0.625, first=0.0, cone="noseCone"):
    """Solid boosters beside a tank, each on a decoupler. They cannot steer, so the engine between them has to. The decoupler has to push near their middle,
    `hangs` below it, or they turn and hit the rocket."""
    held = tank.around(decoupler, count, height, radius, first, drop)
    group = Group(d.beside(name, hangs, ignite) for d in held)
    for b in group:
        b.twins = [other for other in group if other is not b]
    group.on("top", cone, "bottom01")


def grasshopper(craft):
    upper, lower = pods(craft)
    without_monopropellant(upper, lower)
    instruments(upper, lower)
    # It has to leave: with a rocket below them the pods fall with the nose first and 480 m/s.
    booster = lower.under("Decoupler.1", 1).under("solidBooster.sm.v2", 2)
    booster.around("basicFin", 4, -0.4, 0.625, 45)
    return 0


def skylark(craft):
    upper, lower = pods(craft)
    instruments(upper, lower)
    tank = row(lower.under("HeatShield1").under("Decoupler.1", 1), "fuelTankSmall", 5)
    tank.under("liquidEngine2.v2", 2)
    tank.around("basicFin", 4, -0.3, 0.625, 45)
    return SPACE


def swift(craft):
    both = pods(craft)
    without_monopropellant(*both)
    instruments(*both)
    shield = both[1].under("HeatShield1")
    shield.fuel = {"Ablator": 80.0}
    tank = shield.under("Decoupler.1", 1).under("fuelTank").under("fuelTankSmall")
    tank = row(tank.under("liquidEngine3.v2", 2).under("Decoupler.1", 2), "fuelTank", 3)
    # The LV-T30 would be stronger, but its nozzle does not turn, and the pods alone cannot turn the ship.
    tank.under("liquidEngine2.v2", 4)
    tank.around("winglet", 4, -0.2, 0.625, 45)
    boosters(tank.parent, "solidBooster.sm.v2", 2, -0.3, 0.0, 4, 3)
    return ORBIT


def gannet(craft):
    upper, lower = pods(craft)
    upper.on("top", "dockingPort3", "bottom")
    tank = lower.under("HeatShield1").under("Decoupler.1", 1).under("fuelTank")
    tank.around("RCSBlock.v2", 4, -0.4, 0.625, 45)
    tank.around("radialRCSTank", 2, 0.3, 0.625, 0)
    tank.around("batteryPack", 2, 0.3, 0.625, 90)
    tank = row(tank.under("fuelTank").under("liquidEngine3.v2", 2).under("Decoupler.1", 2), "fuelTank", 5)
    tank.under("liquidEngine2.v2", 4)
    tank.around("winglet", 4, -0.2, 0.625, 45)
    boosters(tank.parent, "solidBooster1-1", 2, 0.2, 0.2, 4, 3)
    return ORBIT + MEET


def nest(craft):
    upper = craft.root("mk1pod.v2")
    upper.on("top", "dockingPort3", "bottom")
    cabin = row(upper, "MK1CrewCabin", 2)
    cabin.names = "Station"
    tank = cabin.under("sasModule").under("fuelTank")
    tank.around("solarPanels5", 4, 0.3, 0.625, 45)
    tank.around("batteryPack", 4, -0.3, 0.625, 45)
    tank = row(tank.under("liquidEngine3.v2", 1).under("Decoupler.1", 1), "fuelTank", 5)
    tank.under("liquidEngine2.v2", 3)
    tank.around("winglet", 4, -0.2, 0.625, 45)
    boosters(tank.parent, "solidBooster1-1", 2, -0.6, 0.2, 3, 2)
    return ORBIT


def stork(craft):
    upper, lower = pods(craft)
    without_monopropellant(upper, lower)
    instruments(upper, lower)
    tank = lower.under("HeatShield1").under("Decoupler.1", 1).under("fuelTank")
    tank.around("batteryPack", 4, 0.5, 0.625, 45)  # solar panels would cost 90 science more
    tank = row(tank.under("fuelTank").under("liquidEngine3.v2", 2).under("Decoupler.1", 2), "fuelTank", 2)
    tank = row(tank.under("liquidEngine2.v2", 3).under("Decoupler.1", 3), "fuelTank", 5)
    tank.under("liquidEngine2.v2", 5)
    tank.around("winglet", 4, -0.2, 0.625, 45)
    boosters(tank.parent.parent, "solidBooster1-1", 4, -0.7, 0.2, 5, 4)
    return ORBIT + MUN


def crane(craft):
    pod = craft.root("mk1-3pod")
    pod.on("top", "parachuteLarge", "bottom", 0)
    pod.around("parachuteRadial", 2, 0.4, 0.92, 0, 0, 20.5)  # with the one on top alone it lands with 9 m/s
    shield = pod.under("HeatShield2")
    shield.fuel = {"Ablator": 200.0}
    decoupler = shield.under("Decoupler.2", 1)
    tank = decoupler.under("Rockomax16.BW")
    # The legs and the way down from the hatch are where KSP's own Kerbal X has them.
    tank.like("landingLeg1-2", 3, [0.0, -1.08896637, 1.44912994], (-0.30070594, 0.0, 0.0, 0.953716934))
    to_the_hatch = (0.0, 0.70710678, 0.0, -0.70710678)
    decoupler.like("ladder1", 1, [0.0, -0.0589561462, -1.24310911], to_the_hatch)
    tank.like("ladder1", 1, [0.0, 0.489112854, -1.20750248], to_the_hatch)
    tank.like("telescopicLadderBay", 1, [0.0, -0.063375473, -1.21139777], to_the_hatch)
    tank.around("solarPanels5", 4, 0.3, 1.25, 45)
    tank.around("batteryPack", 4, 0.6, 1.25, 45)
    tank = tank.under("liquidEngine3.v2", 2).under("Decoupler.1", 2).under("largeAdapter2").under("Rockomax32.BW")
    tank = row(tank.under("liquidEngine2-2.v2", 3).under("Decoupler.2", 3), "Rockomax32.BW", 2).under("Rockomax16.BW")
    tank.under("engineLargeSkipper.v2", 5)
    tank.around("R8winglet", 4, -1.2, 1.25, 45)
    boosters(tank.parent, "MassiveBooster", 2, -1.5, 0.2, 5, 4, "radialDecoupler1-2", 1.25, cone="pointyNoseConeA")
    return ORBIT + MUN + LAND_ON_MUN


def main():
    known = parts.load(sys.argv[1])
    wrong = []
    for build in (grasshopper, skylark, swift, gannet, nest, stork, crane):
        craft = Craft(known, build.__name__.capitalize())
        needs = build(craft)
        text = craft.text()
        file = FOLDER / f"{craft.name}.craft"
        if "--check" in sys.argv:
            wrong += [file.name] if not file.exists() or file.read_text() != text else []
        else:
            FOLDER.mkdir(exist_ok=True)
            file.write_text(text, newline="\n")
        report(craft, needs)
    if wrong:
        sys.exit(f"not as this script writes them: {', '.join(wrong)}")


def report(craft, needs):
    stages = [row for row in craft.flights() if row[3]]
    speed = sum(row[3] for row in stages)
    print(f"{craft.name}: {len(craft.parts)} parts, {craft.mass():.2f} t, {craft.size():.1f} m, {sum(p.part.seats for p in craft.parts)} seats, "
          f"{speed:.0f} m/s{f', {speed / needs - 1:+.0%} of {needs}' if needs else ''}; {', '.join(craft.technologies())}")
    for stage, before, after, speed, weight, seconds in stages:
        print(f"    stage {stage}: {before:.2f} t to {after:.2f} t, {speed:.0f} m/s, {weight:.2f} g at the sea, {seconds:.0f} s")


if __name__ == "__main__":
    main()

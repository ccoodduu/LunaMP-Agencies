"""Reads what the ready ships need to know of KSP's parts from a copy of the game: nodes, masses, engines, seats, technologies."""
import re
from pathlib import Path

DENSITY = {"LiquidFuel": 0.005, "Oxidizer": 0.005, "SolidFuel": 0.0075, "MonoPropellant": 0.004, "Ablator": 0.001, "XenonGas": 0.0001, "Ore": 0.01, "IntakeAir": 0.005}


def read(path):
    """A config file as nested lists of (key, value or list)."""
    text = re.sub(r"//.*", "", path.read_text(encoding="utf-8-sig", errors="replace"))
    stack, name = [[]], ""
    for token in re.findall(r"[{}]|[^\n{}]+", text):
        token = token.strip()
        if token == "{":
            stack.append([])
            stack[-2].append((name, stack[-1]))
        elif token == "}":
            stack.pop()
        elif "=" in token:
            key, value = token.split("=", 1)
            stack[-1].append((key.strip(), value.strip()))
        elif token:
            name = token
    return stack[0]


def nodes(config, name):
    return [value for key, value in config if key == name and isinstance(value, list)]


def value(config, name, default=None):
    return next((v for key, v in config if key == name and not isinstance(v, list)), default)


def numbers(text):
    return [float(n) for n in re.split(r"[,\s]+", text.strip()) if n]


class Part:
    def __init__(self, config):
        self.config = config
        self.name = value(config, "name").replace("_", ".")
        self.tech = value(config, "TechRequired")
        self.mass = float(value(config, "mass", 0))
        self.cost = float(value(config, "cost", 0))
        self.seats = int(value(config, "CrewCapacity", 0))
        scale = float(value(config, "rescaleFactor", 1.25)) * float(value(config, "scale", 1))
        self.stack = {key[len("node_stack_"):]: [n * scale for n in numbers(v)[:3]] for key, v in config if key.startswith("node_stack_")}
        attach = value(config, "node_attach")
        self.attach = attach and [n * scale for n in numbers(attach)[:3]] + numbers(attach)[3:6]
        self.resources = {value(r, "name"): float(value(r, "amount", 0)) for r in nodes(config, "RESOURCE")}
        self.modules = nodes(config, "MODULE")

    def module(self, *names):
        return next((m for m in self.modules if value(m, "name") in names), None)

    @property
    def wet(self):
        return self.mass + sum(DENSITY.get(name, 0) * amount for name, amount in self.resources.items())

    @property
    def engine(self):
        """Thrust in kN in a vacuum, the specific impulse in a vacuum and at the sea, and what it burns."""
        module = self.module("ModuleEngines", "ModuleEnginesFX")
        if module is None:
            return None
        curve = sorted(numbers(v)[:2] for key, v in nodes(module, "atmosphereCurve")[0] if key == "key")
        return float(value(module, "maxThrust")), curve[0][1], curve[1][1], [value(p, "name") for p in nodes(module, "PROPELLANT")]


def load(ksp):
    return {part.name: part for path in (Path(ksp) / "GameData/Squad/Parts").rglob("*.cfg") for part in map(Part, nodes(read(path), "PART"))}


def known_nodes(ksp):
    """Where the nodes of the parts are in KSP's own craft, to compare with: {(part, node): [x, y, z]}."""
    known = {}
    for path in Path(ksp).glob("Ships/*/*.craft"):
        for config in nodes(read(path), "PART"):
            name = value(config, "part").rsplit("_", 1)[0]
            for key, text in config:
                if key == "attN" and "|" in str(text):
                    node, rest = text.split(",", 1)
                    place = rest.split("_")[-1].split("|")
                    if len(place) >= 3:
                        known[name, node] = [float(n) for n in place[:3]]
    return known

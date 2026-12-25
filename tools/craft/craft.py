"""Puts parts together to a craft: where each part is, how it is staged, what each stage can do, and the file that KSP reads."""
import math

from parts import DENSITY

G0 = 9.80665


def turn(q, v):
    """Turns a vector by a quaternion (x, y, z, w)."""
    x, y, z, w = q
    tx, ty, tz = 2 * (y * v[2] - z * v[1]), 2 * (z * v[0] - x * v[2]), 2 * (x * v[1] - y * v[0])
    return [v[0] + w * tx + y * tz - z * ty, v[1] + w * ty + z * tx - x * tz, v[2] + w * tz + x * ty - y * tx]


def about_y(degrees):
    half = math.radians(degrees) / 2
    return 0.0, math.sin(half), 0.0, math.cos(half)


def times(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz)


class Placed:
    """A part in a craft. Its place and turn are relative to the parent, as in the file, and `at` and `faces` in the craft."""

    def __init__(self, craft, part, parent, offset, rotation=(0.0, 0.0, 0.0, 1.0), stage=None, radial=False):
        self.craft, self.part, self.parent, self.offset, self.rotation, self.stage, self.radial = craft, part, parent, offset, rotation, stage, radial
        self.children, self.nodes, self.twins, self.fuel, self.names = [], {}, [], None, None
        self.key = None  # the number key (KSP's custom action group) that makes the experiment of this part
        if parent:
            parent.children.append(self)
            self.at = [a + b for a, b in zip(parent.at, turn(parent.faces, offset))]
            self.faces = times(parent.faces, rotation)
        else:
            self.at, self.faces = list(offset), rotation
        craft.parts.append(self)
        self.id = 4_290_000_000 + 64 * len(craft.parts)

    def on(self, node, name, own, stage=None):
        """Attaches a part with its node `own` to the node of this one."""
        part = self.craft.known[name]
        child = Placed(self.craft, part, self, [a - b for a, b in zip(self.part.stack[node], part.stack[own])], stage=stage)
        self.nodes[node], child.nodes[own] = child, self
        return child

    def under(self, name, stage=None):
        return self.on("bottom", name, "top", stage)

    def around(self, name, count, height, radius, first=0.0, stage=None, lean=0.0):
        """Attaches parts to the side, evenly around it. `first` is the angle of the first one, from +X towards -Z, and `lean` how many degrees the side
        looks upwards, as on a pod."""
        part = self.craft.known[name]
        *node, dx, dy, dz = part.attach
        if abs(dy) > 0.01:
            raise ValueError(f"{name} does not sit upright on a side")
        placed = []
        for i in range(count):
            angle = first + 360.0 * i / count
            outwards = [math.cos(math.radians(angle)), 0.0, -math.sin(math.radians(angle))]
            # The node of the part has to look into the side.
            half = math.radians(lean) / 2
            leaning = (outwards[2] * -math.sin(half), 0.0, outwards[0] * math.sin(half), math.cos(half))
            rotation = times(leaning, about_y(180 + angle - math.degrees(math.atan2(-dz, dx))))
            back = turn(rotation, node)
            placed.append(Placed(self.craft, part, self, [radius * outwards[0] - back[0], height - back[1], radius * outwards[2] - back[2]], rotation, stage, True))
        for p in placed:
            p.twins = [q for q in placed if q is not p]
        return Group(placed)

    def like(self, name, count, offset, rotation, first=0.0, stage=None):
        """Attaches parts as KSP's own craft do: the place and the turn of one, and the others evenly around."""
        placed = []
        for i in range(count):
            about = about_y(first + 360.0 * i / count)
            placed.append(Placed(self.craft, self.craft.known[name], self, turn(about, offset), times(about, rotation), stage, True))
        for p in placed:
            p.twins = [q for q in placed if q is not p]
        return Group(placed)

    def beside(self, name, height, stage):
        """Hangs a solid booster on a radial decoupler as KSP's own craft do. Its middle is `height` below the decoupler."""
        booster = self.craft.known[name]
        return Placed(self.craft, booster, self, [booster.attach[2] - 0.161, -height, 0.0], (0.0, -0.70710678, 0.0, 0.70710678), stage, True)


class Group(list):
    """Parts that are symmetric. What is attached to one is attached to all."""

    def on(self, node, name, own, stage=None):
        children = Group([p.on(node, name, own, stage) for p in self])
        for c in children:
            c.twins = [q for q in children if q is not c]
        return children

    def under(self, name, stage=None):
        return self.on("bottom", name, "top", stage)


class Craft:
    def __init__(self, known, name):
        self.known, self.name, self.parts = known, name, []

    def root(self, name, height=15.0):
        return Placed(self, self.known[name], None, [0.0, height, 0.0])

    # --- what it can do ---

    def mass(self, parts=None):
        return sum(self.wet(p) for p in (self.parts if parts is None else parts))

    def wet(self, p):
        amounts = p.fuel or p.part.resources
        return p.part.mass + sum(DENSITY.get(name, 0) * amount for name, amount in amounts.items())

    @property
    def last_stage(self):
        return max(p.stage for p in self.parts if p.stage is not None)

    def below(self, p):
        found = [p]
        for child in p.children:
            found += self.below(child)
        return found

    def flights(self):
        """What happens stage by stage: (stage, tons before and after, m/s in a vacuum, thrust to weight at the sea at the start, seconds)."""
        there = set(self.parts)
        fuel = {p: dict(p.fuel or p.part.resources) for p in self.parts}
        weigh = lambda: sum(p.part.mass + sum(DENSITY.get(n, 0) * a for n, a in fuel[p].items()) for p in there)
        burning, rows = [], []
        for stage in range(self.last_stage, -1, -1):
            for p in [p for p in there if p.stage == stage and p.part.module("ModuleDecouple", "ModuleAnchoredDecoupler")]:
                # A decoupler in the stack separates at its top. One at the side stays with what it carries.
                there -= set(self.below(p))
            burning = [e for e in burning if e in there] + [p for p in there if p.stage == stage and p.part.engine]
            next_drop = set()
            for p in there:
                if p.stage == stage - 1 and p.part.module("ModuleDecouple", "ModuleAnchoredDecoupler"):
                    next_drop |= set(self.below(p))
            before, speed, seconds, first = weigh(), 0.0, 0.0, None
            while True:
                running = [e for e in burning if self.has_fuel(e, fuel, there)]
                waits_for = [e for e in running if e in next_drop] if next_drop else running
                if not waits_for or seconds > 3000:
                    break
                mass = weigh()
                thrust = sum(e.part.engine[0] for e in running)
                flow = sum(e.part.engine[0] / (e.part.engine[1] * G0) for e in running)
                if first is None:
                    first = sum(e.part.engine[0] * e.part.engine[2] / e.part.engine[1] for e in running) / (mass * G0)
                step = 0.1
                for e in running:
                    self.burn(e, fuel, there, e.part.engine[0] / (e.part.engine[1] * G0) * step)
                speed += thrust / flow * math.log(mass / max(weigh(), 1e-6))
                seconds += step
            rows.append((stage, before, weigh(), speed, first or 0.0, seconds))
        return rows

    def tanks(self, engine, there):
        """The tanks that feed an engine: what is connected without a decoupler in between."""
        if "SolidFuel" in engine.part.engine[3]:
            return [engine]
        found, look = [], [engine]
        while look:
            p = look.pop()
            if p in found or p not in there:
                continue
            found.append(p)
            for q in ([p.parent] if p.parent else []) + p.children:
                if not q.part.module("ModuleDecouple", "ModuleAnchoredDecoupler") and not q.part.module("ModuleAblator"):
                    look.append(q)
        return [p for p in found if "LiquidFuel" in p.part.resources]

    def has_fuel(self, engine, fuel, there):
        name = "SolidFuel" if "SolidFuel" in engine.part.engine[3] else "LiquidFuel"
        return any(fuel[t].get(name, 0) > 1e-6 for t in self.tanks(engine, there))

    def burn(self, engine, fuel, there, tons):
        solid = "SolidFuel" in engine.part.engine[3]
        tanks = [t for t in self.tanks(engine, there) if fuel[t].get("SolidFuel" if solid else "LiquidFuel", 0) > 0]
        for t in tanks:
            for name, share in (("SolidFuel", 1.0),) if solid else (("LiquidFuel", 0.45), ("Oxidizer", 0.55)):
                fuel[t][name] = max(0.0, fuel[t][name] - tons * share / DENSITY[name] / len(tanks))

    def technologies(self):
        return sorted({p.part.tech for p in self.parts})

    def size(self):
        ys = [p.at[1] + y for p in self.parts for y in ([n[1] for n in p.part.stack.values()] or [0])]
        return max(ys) - min(ys)

    # --- the file ---

    def separated_by(self, p):
        """The stage of the decoupler that takes the part off, or -1."""
        while p:
            # A heat shield has a decoupler too, but no stage.
            if p.stage is not None and p.part.module("ModuleDecouple", "ModuleAnchoredDecoupler"):
                return p.stage
            p = p.parent
        return -1

    def text(self):
        number = lambda values: ",".join(f"{v + 0.0:.7g}" for v in values)
        name = lambda p: f"{p.part.name}_{p.id}"
        xs, ys, zs = zip(*(p.at for p in self.parts))
        lines = [f"ship = {self.name}", "version = 1.12.5", "description = ", "type = VAB",
                 f"size = {number((max(xs) - min(xs) + 1.25, self.size(), max(zs) - min(zs) + 1.25))}", "steamPublishedFileId = 0", "persistentId = 0", "rot = 0,0,0,1",
                 "missionFlag = Squad/Flags/default", "vesselType = Ship"]
        # The joints of KSP are soft, and a high and thin rocket sways so much that nobody can hold its direction. A strut to the part before the last one keeps it stiff.
        for p in self.parts:
            staged = p.stage is not None
            apart = self.separated_by(p)
            stage = p.stage if staged else apart
            order = [q for q in self.parts if q.stage == p.stage].index(p) if staged else -1
            twins = len(p.twins) + 1
            lines += ["PART", "{", f"\tpart = {name(p)}", "\tpartName = Part", "\tpersistentId = 0", f"\tpos = {number(p.at)}", "\tattPos = 0,0,0", f"\tattPos0 = {number(p.offset if p.parent else p.at)}",
                      f"\trot = {number(p.faces)}", "\tattRot = 0,0,0,1", f"\tattRot0 = {number(p.rotation)}", "\tmir = 1,1,1", "\tsymMethod = Radial", f"\tautostrutMode = {'Grandparent' if p.parent else 'Off'}", "\trigidAttachment = False",
                      f"\tistg = {stage}", "\tresPri = 0", f"\tdstg = {max(apart, 0)}", f"\tsidx = {order // twins if staged else -1}", f"\tsqor = {p.stage if staged else -1}", f"\tsepI = {apart}",
                      f"\tattm = {int(p.radial)}", "\tmodCost = 0", "\tmodMass = 0", "\tmodSize = 0,0,0"]
            lines += [f"\tlink = {name(c)}" for c in p.children]
            lines += [f"\tsym = {name(t)}" for t in p.twins]
            if p.radial:
                lines.append(f"\tsrfN = srfAttach,{name(p.parent)}")
            for node, other in p.nodes.items():
                x, y, z = p.part.stack[node]
                lines.append(f"\tattN = {node},{name(other)}_{number((x,))}|{number((y,))}|{number((z,))}")
            lines += ["\tEVENTS", "\t{", "\t}", "\tACTIONS", "\t{", "\t}", "\tPARTDATA", "\t{", "\t}"]
            # KSP prepares a module only when it has a node here. Without one a docking port never finds another. The scenario ready_numbers compares them with
            # what the editor of KSP writes for the same ship.
            for module in p.part.saved_modules:
                # The log of trips is read without a look whether it is there.
                settings = ["\t\tLog", "\t\t{", "\t\t\tflight = 0", "\t\t}"] if module == "ModuleTripLogger" else []
                if module == "ModuleScienceExperiment" and p.key:
                    settings = ["\t\tACTIONS", "\t\t{", "\t\t\tDeployAction", "\t\t\t{", f"\t\t\t\tactionGroup = Custom0{p.key}", "\t\t\t\twasActiveBeforePartWasAdjusted = False", "\t\t\t}", "\t\t}"]
                lines += ["\tMODULE", "\t{", f"\t\tname = {module}", "\t\tisEnabled = True", *settings, "\t}"]
            if p.names:  # KSP takes the type of a vessel from here, and not from the head of the file
                lines += ["\tVESSELNAMING", "\t{", f"\t\tname = {self.name}", f"\t\ttype = {p.names}", "\t\tpriority = 10", "\t}"]
            for resource, amount in (p.fuel or {}).items():
                lines += ["\tRESOURCE", "\t{", f"\t\tname = {resource}", f"\t\tamount = {amount:g}", f"\t\tmaxAmount = {p.part.resources[resource]:g}", "\t\tflowState = True", "\t\tisTweakable = True",
                          "\t\thideFlow = False", "\t\tisVisible = True", "\t\tflowMode = Both", "\t}"]
            lines.append("}")
        return "\n".join(lines) + "\n"

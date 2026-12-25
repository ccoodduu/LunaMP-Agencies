"""Reads a report of a problem that a player or the host made (F8 in the game, /report on the server, docs/design/report.md).

    python3 tools/report.py "report 2026-12-27 20.15.30.zip"              unpack it, print an overview and write the time line
    python3 tools/report.py "report 2026-12-27 20.15.30.zip" --minutes 5  also print the last five minutes of the time line

The time line has the logs of all games and of the server in the order in which things happened, in the time of the server (UTC). The clocks of the
computers differ; each game wrote into its part by how much. Everything ends up in a folder with the name of the zip, beside it.
"""
import argparse
import collections
import io
import itertools
import re
import sys
import zipfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

MOST = 256 << 20  # of everything together: a part comes from another computer, and a small zip can be made to fill the disk
PAUSE = 5  # a game writes a line every second, so it stood still when there is none for longer
HALF_DAY = timedelta(hours=12)
BEFORE = ", session before"
LINE = re.compile(r"\[(?:(LOG|WRN|ERR|EXC|ASR) )?(\d\d)[:.](\d\d)[:.](\d\d)(?:\.(\d{3}))?\](?:\[(\w+)\]:)? ?(.*)")
TIME = re.compile(r"(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}) ([+-])(\d\d):(\d\d)")
CONNECTION = re.compile(r"New client Connection|handshake|[Dd]isconnect|Connection end|Connected to|Connecting to|connection timeout|Connection lost|"
                        r"timed? ?out|Server is shutting down|All systems up|did not end properly", re.I)
NOISE = re.compile(r"\[HEARTBEAT\]|\[LMP-DIAG\]|^Load\(|CommNet_|^\[Harness\]")

Entry = collections.namedtuple("Entry", "time source kind text")


class TooLarge(Exception):
    pass


def read(archive, room):
    """The files of a zip, by name. A name cannot lead out of the folder. `room` is a list with the bytes that are left for the whole report."""
    files = {}
    for info in archive.infolist():
        name = Path(info.filename.replace("\\", "/")).name
        if not name or info.is_dir():
            continue
        with archive.open(info) as file:
            files[name] = file.read(room[0] + 1)
        room[0] -= len(files[name])
        if room[0] < 0:
            raise TooLarge(f"This report has more than {MOST >> 20} MB. No game makes one like that, so it was not unpacked.")
    return files


def parse_time(text):
    """'2026-12-27 20:15:30.123 +01:00' as UTC, and how far that zone is ahead of UTC"""
    match = TIME.search(text)
    zone = timedelta(hours=int(match[3]), minutes=int(match[4])) * (-1 if match[2] == "-" else 1)
    return (datetime.strptime(match[1], "%Y-%m-%d %H:%M:%S.%f") - zone).replace(tzinfo=timezone.utc), zone


class Part:
    """What one game or the server added"""

    def __init__(self, name, files):
        self.name, self.files = name, files
        self.about = self.text("about.txt").splitlines()
        self.made, self.zone = parse_time(self.value("time")) if self.value("time") else (None, timedelta())
        self.ahead = float((self.value("clock of the server is ahead by") or "0 s").split()[0])
        self.is_server = self.value("part of") == "the server"

    def text(self, file):
        return self.files.get(file, b"").decode("utf-8", "replace")

    def value(self, name):
        return next((line[len(name) + 2:] for line in self.about if line.startswith(name + ": ")), "")

    def entries(self, file):
        """The lines of a log in the time of the server. A line without a time belongs to the one before. They have no dates. The copy of KSP's log says
        in its first line when it began, and the one of the server ended when the report was made. From there each line is near the next."""
        began = re.match(r"LMP's copy of KSP.log\. ([\d-]+ [\d:]+) ([+-]\d\d:\d\d)", self.text(file))
        near = (parse_time(f"{began[1]}.000 {began[2]}")[0] if began else self.made) + self.zone
        found = []
        for line in self.text(file).splitlines():
            match = LINE.match(line)
            if match:
                clock = timedelta(hours=int(match[2]), minutes=int(match[3]), seconds=int(match[4]), milliseconds=int(match[5] or 0))
                found.append([clock, match[1] or match[6] or "", match[7]])
            elif found:
                found[-1][2] += "\n" + line
        source = self.name + (BEFORE if file.startswith("last-") else "")
        entries = []
        for clock, kind, text in found if began else reversed(found):
            time = near.replace(hour=0, minute=0, second=0, microsecond=0) + clock
            time += timedelta(days=(near - time > HALF_DAY) - (time - near > HALF_DAY))
            near = time
            entries.append(Entry(time - self.zone + timedelta(seconds=self.ahead), source, kind, text))
        return entries if began else entries[::-1]


def pauses(entries):
    """Where a game wrote nothing, not even its heartbeat"""
    started = next((e.time for e in entries if "[HEARTBEAT]" in e.text), None)
    for before, after in itertools.pairwise(entries):
        seconds = (after.time - before.time).total_seconds()
        if started and before.time >= started and seconds > PAUSE:
            yield before.time, seconds


def faults(entries):
    """Exceptions and errors, the same ones together: first time, last time, how often, the first one"""
    kinds = {}
    for entry in entries:
        if entry.kind not in ("EXC", "ERR", "Error", "Fatal"):
            continue
        key = re.sub(r"\d+", "#", "\n".join(entry.text.splitlines()[:3]))
        first, _, count = kinds.get(key, (entry, None, 0))
        kinds[key] = first, entry.time, count + 1
    return sorted(kinds.values(), key=lambda k: k[0].time)


def different_mods(parts):
    """Plugins that are not the same for all games: name, and what each has"""
    have = {p.name: dict(line.split(", ", 1) for line in p.text("mods.txt").splitlines() if ".dll, " in line) for p in parts if not p.is_server and "mods.txt" in p.files}
    for plugin in sorted({plugin for mods in have.values() for plugin in mods}):
        found = {name: mods.get(plugin, "missing") for name, mods in have.items()}
        if len(set(found.values())) > 1:
            yield plugin, found


def clock(time):
    return f"{time:%H:%M:%S}.{time.microsecond // 1000:03}"


def shorten(text, lines=1, width=170):
    return "\n           ".join(line.strip()[:width] for line in text.splitlines()[:lines] if line.strip())


def overview(cover, parts, timeline):
    yield cover.strip()
    for part in parts:
        yield f"\n--- {part.name}"
        for name in ("build", "system", "last frame", "scene", "vessel", "connection", "session before", "clock of the server is ahead by", "running for", "memory"):
            if part.value(name):
                yield f"  {name}: {part.value(name)}"
        yield from (f"  {line}" for line in part.about if line.startswith("THE GAME STANDS STILL"))
        yield f"  files: {', '.join(sorted(part.files))}"
    if len({p.value('build').split(',')[0] for p in parts}) > 1:
        yield "\nTHE BUILDS DIFFER"
    if mods := list(different_mods(parts)):
        yield "\n--- plugins that differ"
        for plugin, found in mods:
            yield f"  {plugin}: " + "; ".join(f"{name} {what[:40]}" for name, what in found.items())
    for source in sorted({e.source for e in timeline}):
        entries = [e for e in timeline if e.source == source]
        if found := faults(entries):
            yield f"\n--- exceptions and errors of {source}, the same ones together"
            for first, last, count in found:
                yield f"  {clock(first.time)}{f' to {clock(last)}, {count} times' if count > 1 else ''}  {shorten(first.text, 4)}"
        if found := list(pauses(entries)):
            yield f"\n--- {source} stood still"
            yield from (f"  {clock(time)}  for {seconds:.0f} s" for time, seconds in found)
    yield "\n--- connections"
    for entry in timeline:
        if CONNECTION.search(entry.text.split("\n")[0]) and not NOISE.search(entry.text) and entry.kind not in ("EXC", "ERR"):
            yield f"  {clock(entry.time)}  {entry.source}: {shorten(entry.text)}"


def write_line(entry):
    text = entry.text.replace("\n", "\n" + " " * 26)
    return f"{entry.time:%Y-%m-%d} {clock(entry.time)}  {entry.source}: {f'[{entry.kind}] ' if entry.kind not in ('', 'LOG') else ''}{text}"


def open_report(path):
    """The cover, the parts and their common time line"""
    room = [MOST]
    with zipfile.ZipFile(path) as archive:
        files = read(archive, room)
    parts = []
    for name, content in sorted(files.items()):
        if name.endswith(".zip"):
            with zipfile.ZipFile(io.BytesIO(content)) as archive:
                parts.append(Part(name[:-4], read(archive, room)))
    timeline = []
    for part in parts:
        if not part.made:
            continue
        for log in ("server.log", "KSP.log", "last-KSP.log"):
            timeline += part.entries(log)
    return files.get("report.txt", b"").decode("utf-8", "replace"), parts, sorted(timeline, key=lambda e: e.time)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("report", type=Path)
    parser.add_argument("--minutes", type=float, default=0, help="also print so much of the end of the time line")
    parser.add_argument("--out", type=Path, help="the folder to unpack into")
    args = parser.parse_args()
    try:
        cover, parts, timeline = open_report(args.report)
    except TooLarge as error:
        sys.exit(str(error))
    folder = args.out or args.report.with_suffix("")
    for part in parts:
        (folder / part.name).mkdir(parents=True, exist_ok=True)
        for name, content in part.files.items():
            (folder / part.name / name).write_bytes(content)
    lines = list(overview(cover, parts, timeline))
    folder.mkdir(exist_ok=True)
    (folder / "timeline.txt").write_text("\n".join(map(write_line, timeline)) + "\n", encoding="utf-8")
    (folder / "overview.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    if args.minutes and timeline:
        print(f"\n--- the last {args.minutes:g} minutes")
        since = timeline[-1].time - timedelta(minutes=args.minutes)
        print("\n".join(write_line(e) for e in timeline if e.time >= since and not NOISE.search(e.text)))
    print(f"\nEverything is in {folder}, all logs together in {folder / 'timeline.txt'}")


if __name__ == "__main__":
    main()

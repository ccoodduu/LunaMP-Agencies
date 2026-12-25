# Missions to begin with (backlog 50)

Nine missions for two players, from a walk to the Mun. One of them hardly knows KSP, so each says in plain words what to do and who does it, and the steps tick themselves off.

## What the player sees

The window *Goals* has a page *Missions*. It opens the first mission that is not finished: what it is good for, who does what, one box with the keys for flying, *Take the ready ship*, and
for each open step what to do, in KSP's words and with the player's own keys. When a step is done, the whole agency reads so.

| Mission | Steps (S: science for the next ship) | Ready ship | t, parts | m/s, more than needed |
|---|---|---|---|---|
| A walk at the space center | both on foot; drive a rover together; S | | | |
| First hop | launch with both aboard; 5 km; home; S | Grasshopper | 3.4, 15 | 590, 6 km high |
| To space and home | 20 km; in space with both aboard; home; S | Skylark | 9.5, 21 | 2360, 35 % |
| Once around Kerbin | an orbit with both aboard; home; S | Swift | 17.5, 29 | 4250, 23 % |
| A walk in space | outside; in again; home | Swift | | |
| Around the Mun | at the Mun with both aboard; an orbit there; home; S | Stork | 57, 45 | 6420, 31 % |
| Two ships dock | two ships in orbit; dock; a kerbal changes over; home | Gannet | 36, 35 | 5380, 42 % |
| A small station | a station in orbit; a ship docks; both aboard; home | Nest | 34, 28 | 4700, 36 % |
| Landing on the Mun | land with both aboard; walk; flag; home | Crane | 131, 41 | 7850, 29 % |

A flight counts for every mission that it fits. A step can be ticked and unticked by hand. The first three ships fit the first launch pad and VAB (18 t, 30 parts). `tools/craft/ships.py` makes
all of them from stock parts without a DLC. A taken ship gets a free name, so it never overwrites a craft, and the one on the drawing board is saved first.

## The science from one ship to the next

| Mission | Science it brings | The next ship needs |
|---|---|---|
| Walk | 21.2 measured: 8 EVA reports with 2.4 each, and 2 for the first walk | Grasshopper 20 |
| Hop | 42.0 measured: key 1 in the air 24.5, key 2 on the ground 7.5, the recovery 5, milestones 5 | Skylark 25 |
| Space | 77.5 measured: key 1 above 20 km 31.5, key 2 in space 25, the recovery 8, milestones 12 | Swift 63 |
| Orbit | 62.5 calculated: key 1 above 250 km 52.5, the recovery 10 | Stork 45 |
| Mun | 161 calculated: key 1 far from the Mun 70, key 2 near it 75, the recovery 16 | Gannet 225 |

An instrument keeps its result until it is at home, so the pods carry two sets, and the number keys (KSP's action groups) make all experiments of one pod. They need no technology that the pods
do not need. An EVA report is handed in when a player keeps it at the space center: KSP lets a kerbal carry only one, and KSP 1.12 forgets it when it recovers a man in the ordinary suit.
That also holds for surface samples and the EVA kit. The count is what is researched for the ship plus what the agency can still spend.

## Who decides

The server ticks off, from what passes through it anyway, and only for who holds the control of a vessel. The rules are in `LmpCommon/Missions` without KSP. "Home safely" means that a kerbal who
did the step before in this flight stands or swims on Kerbin, in whatever is left of the ship; who died has done nothing. A step counts for the agencies of all who are aboard. The science is
told by a game, because the server does not know what technologies cost.

## Messages, saved data, joining later

Two messages in the group `Logbook`: `Missions` from the server with all ticks of the agency, after a request and every change (less than 1 KB), and `MissionTick` from the client for one step by hand.
`Universe/Missions.json` is written with the vessels, so it belongs to a restore point: the ticks by name, and what the kerbals who are away have done. A file that cannot be read is renamed to
`.broken`. Who joins later asks for the ticks. Another version with other missions needs another build. No optional mod is involved; one that changes stock parts can make a ship weaker.

# Missions to begin with (backlog 50)

Nine missions for two players, from a walk to the Mun. One of the two has hardly played KSP, so each says in plain words what to do and who does it, and
the steps tick themselves off.

## What the player sees

The window *Goals* has a page *Missions* beside the page with the own goals and the log. It lists the nine with "2 of 4", and opens the first one that is not finished.
An open one says what it is good for and who does what. Then comes *Take the ready ship*, and for each step that is not done what to do in KSP's own words, with the
keys that the player has set. When a step is done, everybody of the agency reads so at once.

| Mission | Steps |
|---|---|
| A walk at the space center | both on foot; drive the rover of the space center together; in a career or science game the science for the first ship, "12 of 20" |
| First hop | launch with both aboard; 5 km high; home safely |
| To space and home | launch with both aboard; 70 km high; home safely |
| Orbit | launch with both aboard; an orbit around Kerbin; home safely |
| A walk in space | an orbit with both aboard; one goes outside; and gets in again; home safely |
| Two ships dock | two ships in orbit, one for each; dock; a kerbal changes over; home safely |
| A small station | a station in orbit; a ship docks to it; both are aboard; home safely |
| Around the Mun | launch with both aboard; the Mun; an orbit there; home safely |
| Landing on the Mun | land with both aboard; walk; plant a flag; home safely |

- The order is a proposal. A flight counts for every mission that it fits, and a player who is alone does all steps that need nobody else.
- Whoever has no such ship takes the ready one: it opens in the VAB like a saved craft, where the crew is chosen and *Launch* is pressed. The craft that was there is saved first, as for
  *Fly along*. In a career the page says before that what is missing: technologies, parts to buy, a better launch pad or VAB, or money.
- The science comes from EVA reports: each place of the space center brings 2.4 once. KSP lets a kerbal carry only one report, and KSP 1.12 forgets it when it recovers a man in the
  ordinary suit (it skips the part `kerbalEVA`). So a kerbal on foot at the space center hands in a report as soon as the player keeps it, for as much as a recovery would bring.
- A step can be ticked and unticked by hand, for a flight that the server missed or that somebody wants to do again.

## The ready ships

Seven craft, made by us from stock parts without a DLC, with seats for two. KSP's own craft do not fit: those of a young career have one seat.

| Ship | For | Tons, parts | m/s, and more than needed | Science for the technologies |
|---|---|---|---|---|
| Grasshopper | hop | 3.5, 10 | 590, 6 km high | 20 |
| Skylark | space | 9.4, 16 | 2390, 36 % | 45 |
| Swift | orbit, walk in space | 17.4, 24 | 4300, 25 % | 108 |
| Gannet | docking, visits to the station | 36.2, 35 | 5340, 41 % | 468 |
| Nest | station | 34.3, 32 | 4630, 34 % | 423 |
| Stork | around the Mun | 57.2, 42 | 6450, 32 % | 288 |
| Crane | Mun landing | 131.3, 41 | 7850, 29 % | 1263 |

The first three stay below the limits of the first launch pad and VAB (18 t, 30 parts, 20 m), and the others need the second ones (140 t, 255 parts).
That limit is why the Swift has less to spare than the others. Except for the small Grasshopper each has an engine at the bottom whose nozzle turns: the pods alone cannot turn a ship of this size. Two pods
have two parachutes at their sides: with the one that sits on top they fall with 289 m/s, and KSP opens none above about 280. So it does not matter much when the
player presses the key, and the text only says "about 10 km above the ground". A strut of KSP (autostrut) between the parts keeps the high ships from swaying.
`tools/craft/ships.py` puts them together from a list of parts. It reads the places of the nodes from the player's KSP and writes the files in `LmpClient/Resources/ReadyShips`. They lie in
`GameData/LunaMultiplayer/ReadyShips`, and nothing gets into a save before somebody saves or launches one. KSP takes the type of a vessel from a part with a name, so a cabin of the Nest has one.

## Who decides

The server ticks off, from the messages that pass through it anyway: situation, body and height of a vessel, dockings, flags, crews, and who is aboard. So nobody can miss a step
because of a slow game, and no client has to be asked. The rules are in `LmpCommon/Missions` without KSP. "Home safely" means that a kerbal who did the step before in this flight stands or swims on Kerbin again, in whatever is left
of the ship. For that the server remembers what each kerbal has done since it left home. If a flight fails, the ticks stay, and only what is missing has to be flown again.

A step counts for the agency of everybody who is aboard. So on a server without a common agency both get it, except for what one of them does alone, such as the walk on the Mun.
Only the science is told by a game, with the message for a tick by hand, because the server does not know what the technologies cost: what is researched for the first ship, and what the
agency can still spend.

## Messages

Two more in the group `Logbook`: `Missions` from the server, always all ticks of the agency (who, when), after a request and after every change, less than 1 KB; and
`MissionTick` from the client, one step ticked or unticked by hand. The list of missions is not sent. Both sides have it, and a version with other ones needs another build.

## Saved data

`Universe/Missions.json`, written with the vessels by the same save, so it belongs to a restore point and comes back with it: the ticks of each agency, and what the kerbals who are away have done.
A file that cannot be read is renamed to `.broken`, as for the goals. Missions and steps are saved by name, so that a later version can add some.

## A player who joins later

Asks for it together with the goals, and gets all ticks. A new agency begins with none.

## A player without an optional mod

None is involved. A mod that changes stock parts can make a ready ship weaker, and one that removes a part makes KSP refuse it with its own message.

## Not in this step

No rewards: KSP's contracts and records pay already. No arrows or videos: the experienced player explains. No missions of the players' own; the common goals are there for that.

# Goals, the mission log, and messages to Discord

Players want to write down what they are going to do, and read afterwards what happened. Two lists, both saved with the universe:

- **Goals:** short lines that any player adds, changes, ticks off and deletes. Each agency has its own list, so in one shared base there is one.
- **Mission log:** written by the server: who launched what, dockings, landings on other bodies, records, deaths, with the universal time.

## What the player sees

A button *Goals* in LMP's window opens one with the goals on top and the log below, newest first. The website shows the same: all lists of goals
and the log. If the host gives a webhook address, Discord gets a line when somebody comes or leaves, when two players dock, for the first landing
on a body and for a record.

## What the server writes down

It reads the messages that pass through it anyway, so no client has to report anything, and it does not matter in which game mode one plays.

| Entry | When |
|---|---|
| Launch | A vessel leaves the situation "prelaunch" |
| Docking | Two vessels are joined by docking ports. Both players are named when the second vessel had another pilot |
| Landing | A craft (no debris, no kerbal on foot) touches a body other than Kerbin. Less than 30 seconds after it stood there is a bounce |
| Record | A piloted craft is the first to pass a step of height above Kerbin (10, 70, 250, 1000, 10000 km) or of speed near it (340, 1000, 2200, 3200, 5000 m/s) |
| Death | The state of a kerbal becomes dead or missing and stays so for 5 seconds. A game that joins reports its crews as missing for a moment |

Steps, because a climbing rocket breaks the last record twenty times a second.

## The five questions

- **What the player sees:** above.
- **Who decides:** the server. It keeps both lists, checks the text (one line, 200 characters, 100 goals per agency) and that the sender belongs to the
  agency. If two players change the same goal, the last one counts. If one deletes it, the other's change is dropped.
- **Messages:** a group of its own, `Logbook`. From the client: *I am here* and *change this goal*. From the server: *the goals of your agency*, always the whole
  list (at most 25 KB, usually far below 1), and *entries of the log*. The entries are data, not text, so that every client shows them in its language.
- **A player who joins later** asks once the game runs, and gets the goals and the last 200 entries.
- **A player without a mod:** nothing changes.

## Saved data

`Universe/Goals.json` and `Universe/MissionLog.json`, written together with the vessels by the same save, so a restored universe has the log of that time. The log
keeps the last 1000 entries. The highest steps and the bodies that somebody has landed on are stored beside them, so "first" stays right.
A file that cannot be read is renamed to `.broken` and the server starts with an empty list: a note is not worth a server that does not start.

## Hidden craft

With `AgencyHideCraft` a log would tell what the game hides. Then a player gets only the entries of the own agency, the website shows the log and the
goals only to the logged-in host, and Discord only hears who comes and leaves. The goals of another agency never reach a game.

## Discord

One worker with a queue of 50 lines sends them. When Discord is slow or does not answer, lines wait; when the queue is full, the oldest is dropped.
Nothing in the game waits for it. Several waiting lines go in one message, at most one message in 3 seconds, and "429 too many requests" is obeyed.
The address is a secret, because whoever has it can write in the channel: it stands only in `Config/DiscordSettings.xml`, and errors
name the kind of error, never the address. Player names cannot ring anybody: mentions are switched off in every message.

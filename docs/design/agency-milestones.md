# Milestones of an agency

KSP pays funds for milestones (first orbit, first docking, a record of altitude) and remembers them in a tree: for each planet a node
with sub-nodes such as `Kerbin/Orbit`. It also asks this tree which contracts are possible.

## What was wrong

- A client that heard of `Kerbin` from another player only looked at the planet, not at the sub-nodes. In one shared career every
  player got the 62,400 funds for the first orbit again. Contracts that need an orbit disappeared for everybody but the player who had
  been there: KSP removes a contract whose conditions are not met.
- A record of altitude, depth, speed or distance pays in steps. The others heard when it began and when it was complete, not how far it is.
- The server kept one tree for all agencies, while funds and contracts belong to an agency. After reconnecting, an agency had
  milestones of its rivals. KSP then no longer pays for them, and offers contracts for places where the agency has never been.

## The five questions

- **What the player sees.** Each milestone is paid once per agency, whoever of its members reaches it. Contracts stay the same for all members.
  The leaderboard still shows which agency was the first of all.
- **Who decides.** The game that moves the vessel reports the milestone, see `DeedPolicy`. When two members
  meet in orbit both games notice it, and the first of the two names counts;
  the other one only when that did not happen within three seconds, for example because the vessel that arrives still climbs. The server stores it for that player's agency.
- **Messages.** No new one. The server passes `AchievementsUpdate` on to the members of the agency instead of to everybody. A record is
  sent when KSP pays for a step of it. The server merges a report with what it has: completed stays completed, sub-milestones stay, the
  higher record counts. So two reports that cross take nothing away. What two members reach within the time of a ping is still paid to both.
- **A player who joins later** gets `ProgressTracking` of the agency with the other scenarios of the agency.
- **Optional mods.** Not involved. A sub-node that a client does not know is skipped, like a whole node before.

## Saved data

`Universe/Agencies/<id>/Scenarios/ProgressTracking.txt`, next to the agency's funds and contracts. An agency from before this change
has no such file. It gets the common `Universe/Scenarios/ProgressTracking.txt`, and starts with a copy of it at its next milestone: nobody
loses a milestone or is paid twice. A new agency starts with an empty file, also in an older universe. The common file is no longer written.

Going back to an older build: it reads the common file again, so what was reached in the meantime is missing there and is paid once more.
The files of the agencies stay, and count again after the next update.

A player who changes to another agency has the milestones of that one, as with funds and contracts.

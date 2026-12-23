# Going back to an earlier state

The server's "backup" only saves the memory to the same files again. Nobody can undo a crash into the station, a wrong command or a
damaged universe, and KSP's quickload is off in multiplayer. Restore points solve both. Step 1 is for the host, step 2 for players.

A **restore point** is a zip of the folder `Universe` in `RestorePoints/`, named by its time and its reason, with a small file inside: the
universal time, who made it, how many vessels. Settings, logs and mods are not in it.

## What the host sees (step 1)

- The server makes a point by itself every 15 minutes while somebody plays, at its start, and before it goes back or updates. It keeps all
  of the last 2 hours, then one per hour for a day, and one per day for a month. Points with a name stay until they are deleted.
- `/savepoint [name]`, `/listpoints`, `/goback <number or name>`. `docs/INSTALL.md` explains how to do it, also by hand.
- Going back: the server makes a point of the present first, so it can be undone. It tells all players, ends their connections and
  restarts itself with the old universe. The universal time is that of the point.

## What the players see (step 2)

- F5 makes a point "quicksave by A" (at most one per 10 s, the last five are kept). Everybody reads that A saved.
- Holding F9 proposes to go back to the last quicksave. The others get a window: who asks, how many minutes back, Accept and Decline. As
  with a warp everybody must accept, a decline or 30 seconds without an answer ends it. A player who is alone goes back at once.
- All games leave to the main menu, join again by themselves and return to the vessel or scene in which the player was at the time of
  the point. **The clock stands still** until everybody is back, at most 60 seconds: a lander 10 seconds before the ground is still there.

## Who decides

The server: it makes the points, counts the votes and restores. The rules of the vote are in `LmpCommon` and have unit tests. The clock
standing still is a time plan with rate 0 in `SharedClock`; vessels stay on rails as in a warp. In the other warp modes the clock runs on.

## How the server restarts

All stores are static, so resetting them one by one would forget some. A new process is safer. The first process ends its network and
its threads, stays as a supervisor, starts the server again as a child in the same console with the same arguments, passes on what is
typed, and ends when the child does. So a terminal, a service or a container sees one process all the time. `/restartserver`, which works only
on Windows today, uses the same way. The restore itself happens in the new process before it loads anything: the order is in a small
file, the present folder is renamed first and comes back if the zip cannot be unpacked.

## Messages

A group of its own: save, propose, answer (client); state of the vote with the point, "going back, come again" (server). A player who
joins later gets the state of a running vote and has a say in it once in the game.

## A player without a mod

Nothing changes.

# Going back to an earlier state

The server's "backup" only saves the memory to the same files again. Nobody can undo a crash into the station, a wrong command or a
damaged universe, and KSP's quickload is off in multiplayer. Restore points solve both. Step 1 is for the host, step 2 for players.

A **restore point** is a zip of the folder `Universe` in `RestorePoints/`, named by its time and its reason. A small file inside,
`RestorePoint.txt`, says the exact universal time, who made it and how many vessels it has. Settings, logs, mods and the players'
screenshots are not in it. An empty folder is, because an agency with an empty folder `Kerbals` has none, and one without gets new ones.

## What the host sees (step 1)

- The server makes a point by itself every 15 minutes while somebody plays, when the last player has left, at its start if something
  has changed since the last point, and before it goes back or updates. It keeps all of the last 2 hours, then the last one of each
  hour for a day, and the last one of each day for a month. Points made by hand stay until somebody deletes the file.
- `/savepoint [name]`, `/listpoints`, `/goback <number or name>`. For a server that does not start any more: `--list-points` and
  `--goback <number or name>` on its command line. `docs/INSTALL.md` explains it, also by hand with the zip.
- Going back: the server first reads the whole zip, and refuses a damaged one before anybody notices. It makes a point of the present,
  so it can be undone. It tells all players, ends their connections and restarts itself with the old universe.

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

All stores are static, so resetting them one by one would forget some. A new process is safer. `/restartserver` never worked, not even on
Windows: it waited for a loop that does not end.

- The process that the host starts is only a supervisor. It runs the server as a child in the same console, passes on what is typed,
  starts the child again when it ends with a special exit code, and ends when the child does. So a terminal, a service or a
  container sees one process all the time. It does so from the first start, because a server that became the supervisor later could
  still write a late file into the restored universe, and would keep its memory.
- Ctrl+C, a closed window and a signal of a service all make the child save everything and tell the players. When the supervisor
  is killed, the child notices the closed pipe and ends in the same way. A preset or a restore point on the command line counts for the
  first start only.
- The updater waits until the supervisor is gone, because that one also keeps the files of the server open.

## How the files are saved and put back

- Vessels, their owners, the economy and the files of the agencies change under `AgencyVesselMap.TransactionGate`. The zip is written
  while the server holds it, right after the vessels were saved. Kerbals, flags and craft are only on the disk; each is read
  with the lock of `FileHandler`. If a file vanishes meanwhile, the zip is written again.
- The new process puts the universe back before it loads anything. The order is in `RestorePoints/GoBackTo.txt`. It unpacks into
  `Universe/.going-back`, then moves the present content out and the new one in. The folder itself stays, since it can be a
  volume of a container. The names of the folders inside say how far it came, so a server that is killed in the middle finishes at
  its next start. If the zip cannot be unpacked, nothing has changed.
- The clock runs with the real one, also while the server is off, so the old files alone would come back at the present time. The server
  takes the time from `RestorePoint.txt`, writes a new `StartTime.txt`, which knows only whole seconds, puts the rest into
  `Subspace.txt`, and deletes the file. This works the same when a host copies the folder back by hand.

## Messages

A group of its own: save, propose, answer (client); state of the vote with the point, "going back, come again" (server). A player who
joins later gets the state of a running vote and has a say in it once in the game.

## A player without a mod

Nothing changes.

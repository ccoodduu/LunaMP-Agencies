# Going back to an earlier state

The server's "backup" only saves the memory to the same files again. Nobody can undo a crash into the station, a wrong command or a
damaged universe, and KSP's quickload is off in multiplayer. Restore points solve both. Step 1 is for the host, step 2 for players.

A **restore point** is a zip of the folder `Universe` in `RestorePoints/`, named by its time and its reason. A small file inside,
`RestorePoint.txt`, says the exact universal time, who made it and how many vessels it has. Settings, logs, mods and the players'
screenshots are not in it. An empty folder is, because an agency with an empty folder `Kerbals` has none, and one without gets new ones.

## What the host sees (step 1)

- The server makes a point by itself every 15 minutes while somebody plays, when the last player has left, at its start if something
  has changed since the last point, and before it goes back or updates. It keeps all of the last 2 hours, then the last one of each
  hour for a day, and the last one of each day for a month. The points made before going back stay for a week, because a player who
  was not there may miss something only then. Points made by hand stay until somebody deletes the file.
- `/savepoint [name]`, `/listpoints`, `/goback <number or name>`. For a server that does not start any more: `--list-points` and
  `--goback <number or name>` on its command line. `docs/INSTALL.md` explains it, also by hand with the zip.
- Going back: the server first reads the whole zip, and refuses a damaged one before anybody notices. It makes a point of the present,
  so it can be undone. It tells all players, ends their connections and restarts itself with the old universe.

## What the players see (step 2)

- F5 makes a point "quicksave by A" (at most one per 10 s, the last five are kept). Everybody reads that A saved.
- Holding F9 for a second proposes to go back to the last quicksave. The others get a window: who asks, how many minutes back, Accept
  and Decline. After going back the minutes count from there, not from when the file was written. As with a warp everybody must accept;
  a decline or 30 seconds without an answer ends it. A player who is alone gets the window too, and confirms. KSP's own quicksave and quickload stay off, also in its menus.
- **Nobody loses work without being asked.** When somebody has played since the quicksave and is not in the game now, F9 says who, and only
  the host can go back. Somebody who leaves before answering ends the question.
- All games leave to the main menu, join again by themselves and return to the vessel or scene in which the player was at the time of the
  point. Who flew a vessel flies it again, and everybody is the same kerbal. An open craft in the editor is saved as
  "Unfinished" with its name, and its builder comes back to the space center. The same happens to players when the host types `/goback`.
- **The clock stands still** until everybody is back: a lander 10 seconds before the ground is still there. A window says who is
  missing. It ends after 2 minutes at the latest, because a game with many mods needs one to join and load a flight, or
  when somebody who is back presses "Go on without them".

## Reverting a launch

KSP's *Revert to launch* and *Revert to VAB/SPH*, in the pause menu and in the window after a crash, are a question to go back to the moment
before that launch. Everything about F9 holds: the window says who asks, for which launch and how long ago it was, everybody must accept, a player who is alone
confirms, and only the host can go back when somebody has played since and is not there.

- **To launch**: whoever reverts launches the same craft with the same crew again, and sits on the pad. The launch is paid once, because going
  back returned the money. **To VAB/SPH**: that player is in the editor with the craft and its crew, and the launch never happened: funds,
  crew, contracts and milestones are as before. The others return to where they were at that moment. The clock waits for all.
- The buttons are there in every flight with the vessel of one of the player's last three launches, also after going back or after a visit to
  the space center. Three, because after a revert somebody can sit in an older flight again.
- `CanRevert` in `GameplaySettings.xml` decides, on every difficulty. It is on by default, also for Hard, and does not make a difficulty `Custom`.
- When only the reverting player has done anything since the launch, the others are asked nevertheless. They have to load the game again too.

**The point.** The game tells the server right before it starts to load the flight. KSP pays for the rocket, takes the crew and creates the vessel only
after loading. The server asks all games for their vessels and places as for F5, but waits only one second, and not for the one that is
launching. A launch costs the server about as much as the backup that it makes every 30 seconds anyway. It keeps the last three launches of each player
for a day. The present before a vote to revert stays for two hours as "(before reverting)", because people revert often. When the host types
`/goback` to such a point, the present stays for a week like before.

**Half a launch.** The crew, the vessel and the price reach the server one after the other, within some seconds. A point from between them would have the
crew and the funds gone for nothing. `LaunchesUnderWay` knows from the message above who is launching. Every save, also F5 and the one every 15 minutes,
waits up to 10 seconds until such a launch is complete. For the player's own launch there is no waiting: when a piece of it arrives before the point is
written, or another launch is still half done then, there is no point, and who presses the button reads that.

**A craft on the launch pad.** KSP recovers what stands where a rocket is launched. LMP leaves out the vessels that somebody controls, but after going
back nobody controls anything until the games are back. So the server tells which vessels its players are coming back to, and a launch
leaves those alone while anybody is on the way.

**The launch is known by a number** that the game chooses and the server writes into `RestorePoint.txt`, so nobody goes back to the wrong one when
a point is missing. The game itself remembers the craft, the crew, the launch site and the flag. So a revert needs the same run of KSP, as without multiplayer. A launch
that repeats an old one makes no new point: the old one is still right, and players who still load would have no place in a new one.

LMP's own way to revert, which took one vessel out of a universe that went on, is gone, and with it what waited for its end: the reports
of milestones, funds and science.

## Who decides

The server: it makes the points, counts the votes and restores. The rules of the vote are in `LmpCommon/Quicksave/GoBackVote.cs` and have
unit tests.

**A quicksave.** What the server knows of a vessel in flight can be 2.5 seconds old. So it asks every game first. Each one sends the
vessels it updates and then its *place*: scene, vessel, kerbal, and whether it flies. The server makes the point when all have answered,
or after 3 seconds. Its universal time is the one at which the vessels were taken, not the one at which the zip is written. When somebody
flies in the air, it is exactly the time of that vessel, for every point: games answer at different moments, and the clock of a busy
computer can be seconds late. A vessel in orbit goes on from there to any time, but one in the air would fall without its engine. The
places are in `RestorePoint.txt`.

**Who has played since a point.** `Universe/LastPlayed.txt` says for each player until when. It is part of the universe, so each zip has
its own copy, and a player whose time is another one now would lose something. This is also right after going back, when the times are
those of the point again.

**The clock** is a state `Holding` of `SharedClock`, with a time plan of rate 0. The new server process starts with it. `Missing` are the
players it waits for; those are the names that were in the game when it went back, from `GoBackTo.txt`. A client says `Back` when it is in
its place. Then the clock runs again for all at the same moment, like after a warp. In the other warp modes the clock runs on.

**In the game** the time comes from the plan, so it stands still in every scene. As soon as a flight is ready, KSP's own pause does the
rest: no physics, no fuel or electricity used, and the vessels stay on rails until the clock runs. KSP destroys a vessel on rails in dense
air; while the clock stands still that check is off, because all vessels in flight are on rails until their player is back.

**What a client keeps** of the old universe when it joins again: nothing. All systems of LMP forget their vessels, locks and lists when
the connection ends, and `persistent.sfs` is written new from the server's data.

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
- The updater waits until the supervisor is gone, because that one also keeps the files of the server open. It only runs when the host
  starts the server: after a restart or going back the players join again with the build that they have.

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

A new group `Quicksave`, in the channel of the vessels, so a place arrives after the vessels that belong to it:

- Client: `Request` (ready, save, propose, accept, decline; launch and revert with the number of the launch and the name of the craft) and `Place`.
- Server: `Capture` ("send your vessels and your place"), `State` (always the whole vote, with a revision that only rises, the point, and
  a notice such as "A saved" or "B declined"; also "going back, join again"), and `Place` ("this is where you were").

`SharedClockRequest` gets `Back` and `GoOn`. The server sends the state of the clock together with the subspaces, since a player who
joins must know from the first moment that the clock stands still.

A player who joins later gets the state of a running vote and has a say in it once in the game.

## A player without a mod

Nothing changes.

## Limits

A game joins again at the address it was connected to. A server that is only reachable through the master server's help
(no open port) has to be joined by hand. Only the last quicksave can be proposed; the host can go to any point.

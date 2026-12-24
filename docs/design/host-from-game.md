# Starting the server from the game

The host presses *Start* in our connection window, and the server starts in its own minimized window with everything it needs. The game joins it
as soon as it is ready. Steam friends join through the host's game ([steam.md](steam.md)), others by address as before.

## How

- **A third zip** has the server for Windows with .NET in it (38 MB). It is unpacked into the KSP folder as `LunaMultiplayerServer/`. Not into
  `GameData`, because KSP loads every DLL there. Another folder can be chosen in the window. The small server zip stays for everybody else.
- **It stays an ordinary server** in its own process. `cmd /c start` starts it and ends at once, so it is no child of KSP: Steam should not take KSP
  for still running after a crash, nor end the server together with it. It goes on when the host's game loads, freezes or crashes, and the host can type
  commands in its window. Started by hand in the same folder it has the same universe.
- **A new universe** gets the preset and the password that the host chose, the player's name in the name of the server and the host's terrain
  quality, without which the host could not join, and does not appear in LMP's public list. An existing one goes on as it is: the game never
  writes over a setting or a part of the universe and never deletes one.
- **A server of another build** would refuse the host. So the game reads the build in `Updater/build.txt` and does not start such a server. If it
  is older, the host presses *Update the server*: the game downloads the host zip of its own release, checks it, and starts the update helper
  in it. That one holds the server's lock, replaces the program files, leaves everything else, and puts the old files back if something fails. An older
  server never replaces a newer one, because it might not understand the universe. Without a download the window names the zip and the folder.
  When there is no server yet, the same way puts it beside `GameData`. An update that was killed halfway leaves a server without a build, so it
  counts as older and can run again.
- **How the two know of each other.** Every server has the folder `Running` beside its universe. It keeps the file `lock` open, which the system
  lets go when the process ends in whatever way. So a second server in the same folder refuses to start, and the game knows for sure whether one
  runs. `server.txt` says which game started it, its port and when it is ready.
- **How it stops.** The game writes `stop-<number of this start>`. The server looks for that file twice a second and then ends like with Ctrl+C:
  it saves, tells the players and closes. If saving fails, for example on a full disk, it ends too; the regular saves and the restore points
  limit what is lost. A file works with a supervisor that starts the server again, after the game itself was started
  again, and on every system. A closed console or a signal does not reach a process of another console on Windows. The game never kills it.

## The five questions

- **What the player sees.** *Host a game* in the connection window: preset and password, or "goes on"; *Start*; what it is doing; *Join* and *Stop*;
  the last lines of the log when it fails.
- **Who decides.** The host. A server that was started by hand or by another KSP folder can be joined, but only its own window stops it.
- **Messages.** None between games and server.
- **A player who joins later** notices nothing. When the host quits KSP, the server saves and ends, and everybody reads that it shuts down.
  When the host only goes to the main menu, the others play on.
- **A player without the zip** can download it in the window, or reads there where to put it.

- **When it starts again** by `/restartserver` or to go back to a restore point ([restore-points.md](restore-points.md)), its supervisor goes on. The
  next server takes the lock and has the same number, so the window shows that the server starts, and *Stop* still works. The host joins again
  like everybody. A guest who came through the host's game over Steam asks the host every few seconds until the host is back.
- **When it does not work.** The window shows the last fatal error of the log, or the code with which the server ended. When a server says nothing for
  a minute (one from before this change, or in a folder that cannot be written to), the game gives up waiting, does not touch it, and points to
  its window. If it ended before it made a universe, the host can choose preset and password again.

## Limits

Windows only, like the zip. If KSP crashes, the server goes on; the next start of the game finds it and offers to join or stop it. Windows may ask
whether the server may use the network: only friends who join by address need that. When somebody logs off or shuts Windows down
while the server runs, Windows may end it before it has saved; it loses what happened since the last backup, at most half a minute.

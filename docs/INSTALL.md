# Install and play

Everybody needs Kerbal Space Program 1.12.5 and the same client zip. One person also runs the server.

## Everybody

1. Install the mods that the group agreed on. Mods with parts must be the same for all; mods that only change graphics may
   differ. FreeIva is only needed for those who want to leave their seat inside a vessel, and Kerbal Konstructs for those who want to live
   at a [base](https://github.com/ccoodduu/LunaMP-Agencies/blob/main/Documentation/Bases.md) away from the space center.
2. Unpack the client zip into the KSP folder, so that `GameData/LunaMultiplayer` and `GameData/000_Harmony` exist there. If
   another mod brought `000_Harmony` already, keep one copy: KSP refuses to start with two.
3. Start KSP, wait for the main menu, and write your name in LMP's window. Press *Add a server*, write the address and port that
   the host gave you, and press *Connect*. The first connection after each start takes a little longer. The first time, a window tells you
   what you can do together; the button *Help* shows it again.

If you have KSP on Steam, you can join a Steam friend who plays, without an address and without open ports: *Join game* in Steam's friend
list, or *Join* beside the name in LMP's window. While playing, *Invite friends* is in LMP's window. The friend has to stay on the
server, because your connection may go through their game. *Settings* > *General* says who may join through yours: friends,
only those you invited, or nobody. Whoever joins through you can find out your internet address, and you theirs.

To talk with each other in the game, press *Voice* in LMP's window and tick *Talk with the others*. From then on the microphone is open, and
a line at the left edge of the screen says so. The others only hear you while you hold the key, right Ctrl unless you choose another. While
another program is in front, for example a browser, nobody hears you, also with the open microphone. Kerbals close to each other hear each
other from where they stand, everybody else is on the radio. What you say goes through the server of the host, and nobody records it.

Your own savegames are not touched. The shared game is in `saves/LunaMultiplayer`.

When there is a new version, a window in the main menu offers it. *Update on exit* downloads it, and it is installed when you close KSP.
Everybody in the group needs the same version. If the server has another one, it does not let you in, and you read which one it wants.

## When something goes wrong

Press **F8**, write what happened, and press *Make the report*. You can play on meanwhile. You get one file, in the folder `LunaMultiplayer-reports` in your
KSP folder, with the logs of all games and of the server. Send that file to whoever looks for the fault; nothing is sent by itself. When no window opens any
more, hold F8 for two seconds instead. *Report a problem* in LMP's window and in the options does the same as F8.

If KSP crashed, start it again. It offers to make a report of what happened: best when you are back on the server, so that the logs of the others are in it.

The reports stay in that folder until you delete them.

**What your game adds when somebody else makes a report:** the end of its log and of the log of the session before, also when you played alone then, your mods,
LMP's settings, what you were doing, and a picture of KSP's screen without LMP's windows. A message tells you every time, and a line in the chat stays. Your
game looks for passwords, internet addresses, Steam ids, e-mail addresses and user names in paths, and takes them out before anything leaves your computer. Nobody
can promise that it finds everything, so look into the zip before you give it to somebody you do not know. This is on unless you turn it off: untick *Add my log
and a picture of my screen to the reports of others* in the options. With *Leave the chat out of reports, for everybody until the server restarts* no report contains what was written in
the chat. What you write only to your agency is never in one.

The host can also type `/report what went wrong` in the window of the server. That file is in the folder `Reports` of the server.

## The host, from the game

The easy way, on Windows. The server starts and ends with your game.

1. In the main menu choose *Host a game* in LMP's window and press *Download the server*. Or unpack the host zip into the KSP folder, so that
   `LunaMultiplayerServer/Server.exe` exists beside `GameData`. Never into `GameData`.
2. Choose there how you play (see the presets below) and a password, and press *Start*. The server opens in its own minimized window, and you
   are in the game as soon as it is ready. Windows may ask whether it may use the network: say yes if friends join by address.
3. Friends join you through Steam, or at your address as below.
4. The others can play on while you are in the main menu. When you quit KSP, the server saves and ends for everybody. *Host a game* goes on
   with it the next time. Preset and password are only asked for a new game. Later you type `/preset <name>` in the server's window and
   stop and start it, and change the password in `LunaMultiplayerServer/Config/GeneralSettings.xml` while it does not run.

It is the same server as below, so everything about `Config`, `Universe` and commands holds for it too. It does not appear in the public
server list; `RegisterWithMasterServer` in `Config/MasterServerSettings.xml` changes that.

Update the game first. If the server does not fit it any more, *Host a game* says so, and *Update the server* gets the new one. Your
game and your settings stay. By hand, unpack the new host zip over the old one while the server does not run.

## The host, with a server of its own

1. Install the .NET 10 runtime from Microsoft and unpack the server zip into a new folder of its own.
2. Choose how you play and run the server there once with that preset, for example `dotnet Server.dll --preset sharedbase`
   (more in `Presets.md` in the server zip). It writes its settings to `Config` and starts an empty universe. Stop it with Ctrl+C.
   - `sharedbase`: one career that everybody shares.
   - `bases`: friendly neighbours, each group with its own funds, contracts and kerbals.
   - `rivals`: as `bases`, but craft are hidden until detected and relays need an agreement.
3. In `Config/GeneralSettings.xml` set a server name and a password, and in `Config/WarpSettings.xml` the warp mode:
   `Shared` (one time for everybody, a warp needs everybody's consent) or `Subspace` (everybody warps alone).
   `DlcMakingHistory` and `DlcBreakingGround` in `GeneralSettings.xml` say which DLCs belong to the game. With `true` nobody can
   join without that DLC. With `false`, the default, those who own it cannot use its parts, suits and launch sites.
   With `SteamOnlyThroughHost` set to `true` players cannot bring their Steam friends. Only you can, when you play on this
   computer and connect to `127.0.0.1` or its address in your home network, not to the public address of your router.
   With `Voice` set to `false` nobody can talk in the game.
4. Start it again with `dotnet Server.dll`. Steam friends join through your game. Others on the internet need UDP port 8800 forwarded to
   this computer, or a common VPN.
5. To make sure that everybody has the same mods, join with yours and type `/requiremods YourPlayerName` in the window of the server.
   It lists which mods everybody needs in the same version from then on, and which are up to each player, for example graphics.
   `/requiremods YourPlayerName +SomeMod -OtherMod` changes that. Everybody has to join again then, and who misses a mod reads which.
6. The universe is in the folder `Universe`. The server saves it regularly as a restore point, see below. Before an update, stop the
   server and copy the whole server folder anyway.
7. To stop the server, type `/stopserver` or press Ctrl+C in its window. It saves everything first.

Client and server must have the same build. The server refuses others and says which one it wants. To update the server, stop it and unpack
the new zip over the old one. If your server is in a folder `LMPServer`, unpack the zip into that folder. On Windows the server updates by
itself when it starts, if you set `AgencyAutoUpdate` in `Config/GeneralSettings.xml` to `true`.

A server that runs all the time, on a rented machine or a home server: `ALWAYS-ON.md` in the server zip.
## Going back

Somebody crashed into the station, or something else went wrong? Everybody can go back to an earlier moment together. Everything returns
to how it was then, for everybody: vessels, kerbals, funds and the clock.

**Players** use KSP's keys. F5 saves the game for everybody. Holding F9 for a second asks the others to go back to the last such save, and
when all have accepted, each game returns to the vessel in which its player was. Only the last save can be chosen, and only the host can
go back when somebody has played since then and is not in the game now.

*Revert to launch* and *Revert to VAB* in KSP's menu ask in the same way. Everybody goes back to the moment before that launch.
`<CanRevert>false</CanRevert>` in `Config/GameplaySettings.xml` turns this off.

**The host** can go back further.

The server keeps **restore points** in the folder `RestorePoints`. It makes one every 15 minutes while somebody plays, when the last
player leaves, and when it starts. Older ones become fewer: one per hour for a day, then one per day for a month. It also saves the
present before every time it goes back, and keeps that for a week.

**While the server runs**, type into its window:

- `/listpoints` shows all points, the newest first, with a number.
- `/goback 3` goes back to number 3 of that list. All players leave to the main menu and join again by themselves. The clock stands
  still until they are back.
- `/savepoint before the landing` makes a point with a name. It stays until you delete its file. `/goback before the landing` returns to it.

The server always saves the present before it goes back. If you chose the wrong point, type `/listpoints` again, choose
*(before going back)*, and everything is as before.

**When the server does not start any more**, the universe is perhaps damaged. Take the newest point from a time when all was well:

1. Close the window of the server.
2. Open a terminal in the folder of the server. On Windows, right-click an empty place in the folder and choose *Open in Terminal*.
3. Type `dotnet Server.dll --list-points` to see the points.
4. Type `dotnet Server.dll --goback 3`, with the number of the point. The server starts with it. From then on start it as always.

**By hand**, without the server:

1. Close the window of the server.
2. Rename the folder `Universe` to `Universe-old`. Do not delete it.
3. Open the folder `RestorePoints` and there the zip that you want. Their names begin with date and time.
4. Copy the folder `Universe` out of the zip to where the old one was, next to `Server.dll`. Start the server.

Settings are not part of a point. A point is no protection against a broken disk: copy the folder `RestorePoints` to another
computer now and then. `RestorePointMinutesInterval` in `Config/IntervalSettings.xml` changes the 15 minutes; `0` turns the
automatic points off.

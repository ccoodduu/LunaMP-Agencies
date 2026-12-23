# Install and play

Everybody needs Kerbal Space Program 1.12.5 and the same client zip. One person also runs the server.

## Everybody

1. Install the mods that the group agreed on. Mods with parts must be the same for all; mods that only change graphics may
   differ. FreeIva is only needed for those who want to leave their seat inside a vessel.
2. Unpack the client zip into the KSP folder, so that `GameData/LunaMultiplayer` and `GameData/000_Harmony` exist there. If
   another mod brought `000_Harmony` already, keep one copy: KSP refuses to start with two.
3. Start KSP, wait for the main menu, and enter a player name in LMP's window. Choose *Servers*, add the address and port that
   the host gave you, and connect. The first connection after each start takes a little longer.

If you have KSP on Steam, you can join a Steam friend who plays, without an address and without open ports: *Join game* in Steam's friend
list, or *Join* beside the name in LMP's window. While playing, *Invite friends* is in LMP's window. The friend has to stay on the
server, because your connection may go through their game. *Settings* > *General settings* says who may join through yours: friends,
only those you invited, or nobody. Whoever joins through you can find out your internet address, and you theirs.

Your own savegames are not touched. The shared game is in `saves/LunaMultiplayer`.

## The host, from the game

The easy way, on Windows. The server starts and ends with your game.

1. Unpack the host zip into the KSP folder, so that `LunaMultiplayerServer/Server.exe` exists beside `GameData`. Never into `GameData`.
2. In the main menu choose *Host a game* in LMP's window, then how you play (see the presets below) and a password, and press *Start*. The
   server opens in its own minimized window, and you are in the game as soon as it is ready. Windows may ask whether it may use the
   network: say yes if friends join by address.
3. Friends join you through Steam, or at your address as below.
4. The others can play on while you are in the main menu. When you quit KSP, the server saves and ends for everybody. *Host a game* goes on
   with it the next time. Preset and password are only asked for a new game. Later you type `/preset <name>` in the server's window and
   stop and start it, and change the password in `LunaMultiplayerServer/Config/GeneralSettings.xml` while it does not run.

It is the same server as below, so everything about `Config`, `Universe` and commands holds for it too. It does not appear in the public
server list; `RegisterWithMasterServer` in `Config/MasterServerSettings.xml` changes that. To update it, unpack the new zip over the old one.

## The host, with a server of its own

1. Install the .NET 10 runtime from Microsoft and unpack the server zip into a folder of its own.
2. Choose how you play and run the server there once with that preset, for example `dotnet Server.dll --preset sharedbase`
   (more in `Presets.md` in the server zip). It writes its settings to `Config` and starts an empty universe. Stop it with Ctrl+C.
   - `sharedbase`: one career that everybody shares.
   - `bases`: friendly neighbours, each group with its own funds, kerbals and launch site.
   - `rivals`: as `bases`, but craft are hidden until detected and relays need an agreement.
3. In `Config/GeneralSettings.xml` set a server name and a password, and in `Config/WarpSettings.xml` the warp mode:
   `Shared` (one time for everybody, a warp needs everybody's consent) or `Subspace` (everybody warps alone).
   `DlcMakingHistory` and `DlcBreakingGround` in `GeneralSettings.xml` say which DLCs belong to the game. With `true` nobody can
   join without that DLC. With `false`, the default, those who own it cannot use its parts, suits and launch sites.
   With `SteamOnlyThroughHost` set to `true` players cannot bring their Steam friends. Only you can, when you play on this
   computer and connect to `127.0.0.1` or its address in your home network, not to the public address of your router.
4. Start it again with `dotnet Server.dll`. Steam friends join through your game. Others on the internet need UDP port 8800 forwarded to
   this computer, or a common VPN.
5. To make sure that everybody has the same mods, join with yours and type `/requiremods YourPlayerName` in the window of the server.
   It lists which mods everybody needs in the same version from then on, and which are up to each player, for example graphics.
   `/requiremods YourPlayerName +SomeMod -OtherMod` changes that. Everybody has to join again then, and who misses a mod reads which.
6. The universe is in the folder `Universe`. Stop the server and copy it before every update.

Client and server must have the same build. The server refuses others and says which one it wants.

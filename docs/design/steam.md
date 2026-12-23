# Joining a friend through Steam

A player opens Steam's friend list, clicks *Join game* on a friend who plays, and is on the same server. Nobody types an address or opens a
port in a router. The same works from a list of friends in our connection window, and by invitation.

## How

KSP already contains Steamworks.NET 11 (SDK 1.41) with rich presence, invitations and `SteamNetworking` (packets to a friend, through
Valve's relay when there is no direct way). We use that and ship no Steam library of our own.

- **What friends see.** While a player is on a server, their Steam presence has `connect = LmpAgencies:steam:<their own Steam id>`. It never
  contains an address.
- **The way in is the friend, not the server.** The guest's game opens a UDP socket on its own computer, and LMP connects to that as if it were
  the server. Each packet goes to the friend's game over Steam, which passes it to the server that it is connected to itself, and back. The
  server needs no Steam and no account. It may run on the friend's PC or anywhere else. The friend's game has one socket for each guest, which
  is connected to the server, so it takes packets from nobody else.
- **Directly when possible.** If the friend reached the server at a public address, `Welcome` has it. The guest tries that first, and goes through
  Steam only when nobody answered there. Then the guest stays online when the friend leaves.
- **Size.** Steam carries at most 1200 bytes in an unreliable packet, and LMP sends up to about 8200, so a packet is sent in parts (8 at most) and
  put together again. A lost part loses the packet; Lidgren sends again what must arrive. Its question for larger packets is not passed on.
- **Own threads.** Both ends run beside the game's main loop, so a loading screen at the friend does not cut off a guest. Steam reports a new
  guest on the main thread, so the guest asks for a minute before it gives up.
- **Goodbyes.** After `Bye` packets still pass for a second, also when a game quits. Otherwise the server keeps the player's name taken.

## The five questions

- **What the player sees.** *Join game* and invitations in Steam; friends who can be joined in our connection window; a list of friends to invite
  while playing. Outside the main menu the game asks first, then saves and leaves like KSP's own menu; from the editor
  the player goes to the main menu first, because of an unsaved craft. If joining fails, one sentence says why.
- **Who decides.** The player: a setting says whether friends, only those whom they invited, or nobody may join through their game. Others get
  no answer. The server's host: with `SteamOnlyThroughHost` in `GeneralSettings.xml` only a player on the server's own computer can bring
  friends, connected to an address of that computer; off by default. The server still decides who may play. Its password is asked of the
  guest once for each server of a friend, and the friend does not pass it on.
- **Messages.** The server's setting is one bit at the end of LMP's settings, written only when it is on, so other versions still understand each
  other. Between the two games over Steam: `Hello` (version; repeated, so that a guest whose LMP is silent does not count as gone), `Welcome`
  (a random number for the server, and its public address or none), `Refused` (reason), `Data` (packet, part, parts) and `Bye`, each with a random number that the guest chose for this connection. Nothing is saved on the server.
- **A player who joins later** is not affected. When the friend leaves, `Bye` tells the guest. Without it, LMP's own timeout ends the connection,
  and the friend's game forgets a guest that was silent for as long. A guest cannot bring guests; Steam then shows no *Join game*.
- **A player without Steam** plays with everybody else as before, and joins by address.

## What the players must know

- Steam connects two friends directly when it can, so each can find out the other's internet address. The setting says so.
- The friend's game passes on everything the guest sends, and a changed one could read it. LMP does not encrypt. So a guest cannot use the
  admin window, whose password would pass there.

## Limits

- Both need KSP on Steam. A copy of the game outside the Steam folder, which many use for mods, does not start Steam by itself; we then start it
  with KSP's app id. Without Steam the window says so.
- With KSP closed, *Join game* starts the copy in the Steam folder, through KSP's launcher. If LMP is in another copy, or the launcher drops
  what Steam passes on, the player starts the game and joins from the list in our window.
- If Steam is closed while KSP runs, joining through Steam only works again after a new start of KSP.
- A friend who came from LMP's server list may have reached the server only by a hole in its router (NAT punching), which our new socket does not have.
  Then the guest gets "the server does not answer" and uses the server list too.

## Proof

There is no Steam in the cloud. The Steam part sits behind one small interface; the tests replace it with one that carries the packets between
two games. That proves the tunnel, the windows and the rules. Presence, invitations and the relay need two PCs with Steam (GAME-TESTS.md).

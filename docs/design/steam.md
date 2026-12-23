# Joining a friend through Steam

A player opens Steam's friend list, clicks *Join game* on a friend who plays, and is on the same server. Nobody types an address or opens a
port in a router. The same works from a list of friends in our connection window, and by invitation.

## How

KSP already contains Steamworks.NET 11 (SDK 1.41) with rich presence, invitations and `SteamNetworking` (packets to a friend, through
Valve's relay when there is no direct way). We use that and ship no Steam library of our own.

- **What friends see.** While a player is on a server, their Steam presence has `connect = LmpAgencies:steam:<their own Steam id>`. It never
  contains an address.
- **The way in is the friend, not the server.** The guest's game opens a UDP socket on its own machine, and LMP connects to that as if it were
  the server. Each packet goes to the friend's game over Steam, which passes it to the server that it is connected to itself, and back. The
  server needs no Steam, no account and no change. It may run on the friend's PC or anywhere else.
- **Directly when possible.** If the friend reached the server at a public address, their game tells it to the guest after accepting them. The
  guest tries that first and Steam second. Then the guest stays online when the friend leaves.
- **Size.** Steam carries at most 1200 bytes in an unreliable packet and LMP sends up to its MTU, so a packet is sent in parts and put
  together again. A lost part loses the packet, as on any network; Lidgren sends again what must arrive.
- **Own thread.** Both ends run beside the game's main loop, so a loading screen at the friend does not cut off the guest.

## The five questions

- **What the player sees.** *Join game* and invitations in Steam; friends who can be joined in our connection window; a list of friends to invite
  while playing. Joining from another server asks first. If it fails, one sentence says why: no Steam, the friend is not on a server, does not
  let friends in, or has another version.
- **Who decides.** The friend's game. It answers only Steam friends, only while it is on a server and its player allows it (a client setting,
  on by default). It passes packets to that one server and nowhere else, and limits guests, parts and memory. Both sockets listen on the own
  machine only. The server still decides who may play: a password is asked of the guest and not passed on, bans and versions work as before.
- **Messages.** None of LMP's change. Between the two games over Steam: `Hello` (protocol number), `Welcome` (the server's public address or
  none), `Refused` (reason), `Data` (packet, part, parts) and `Bye`. Nothing is saved on the server.
- **A player who joins later** is not affected. When the friend leaves, `Bye` tells the guest, who can join through somebody else. Without `Bye`,
  LMP's own timeout ends it, and the friend's game closes the socket of a guest that has been silent for as long.
- **A player without Steam** plays with everybody else as before, and joins by address.

## Limits

- Both need KSP on Steam. A copy of the game outside the Steam folder, which many use for mods, does not start Steam by itself; we then start it
  with KSP's app id. Without Steam the window says so, and joining by address works as before.
- KSP starts through a launcher. If that drops what Steam passes on, *Join game* only starts the game when it is closed; the list in our window then
  joins with one click.

## Proof

There is no Steam in the cloud. The Steam part sits behind one small interface; the tests replace it with one that carries the packets between
two games. That proves the tunnel, the windows and the rules. Presence, invitations and the relay need two PCs with Steam (GAME-TESTS.md).

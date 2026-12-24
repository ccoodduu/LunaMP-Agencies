# Docking over a slow line

## Both games see the ports touch

Over the internet that is normal: both games join the vessels before they hear of each other, and both tell the server and send the
merged vessel. So:
- Both must choose the same vessel as the one that remains. KSP takes the heavier one of two vessels of the same type, but the fuel differs
  a bit between the games. Now it is the one with more parts, or else the greater id.
- Who controls a vessel decides about it. If nobody controls it, that is the player whose game updates it. The server and that player's
  game ignore a copy from somebody else that has the same parts and nobody new aboard, because it can only be older. The other player
  does not send the second copy, half a second after the docking, at all.
- A coupling that already happened here is not done again.

## The owner has not answered yet

The game asks the owner as soon as two ports are half a meter apart, and KSP's magnets only pull after the yes. Until then both vessels just
drift. The magnets would pull both together, each in its own game, and press them against each other for as long as the owner needs. In space a
game shows the other vessel where its orbit has it at the own time, and with clocks that differ by seconds that can be inside the own vessel.
Then both break.

## The server answers late or with no

Vessels that belong to agencies dock in two steps: the game of the player who docks joins them at once, and the server confirms.
Until its answer comes, that game publishes nothing about its vessels. Before, every answer but a yes ended the connection, also when
only the line or the computer was slow.

**What does the player see?** Normally nothing. A docking that began while the permission was valid counts, even if the server hears of
it up to 30 s after the permission ended. When both games dock the same two vessels, the faster one counts and the other one gets a yes
too. When the server says no, both vessels are separate again within a moment, each player has the own vessel, and a message tells the
reason. The next try is possible after 10 s. Nobody is disconnected.

**Who decides?** The server, as before. It has both vessels until it accepted the merged one, so after a no its state is the state
before the docking.

**Which messages?** No new ones.
- `VesselCouple` without a merged vessel means that the docking failed in the game of that player. The server says no.
- Before a no the server sends its versions of both vessels to that player (`VesselProto` with a forced reload).
- `AgencyDockStatus` now goes over the channel of the vessel messages, so it arrives after them. In a no, an empty vessel id means that the
  server does not have that vessel any more.

The client does not load other versions of the two vessels until the answer is there, and then loads what it received in that order.
Parts that broke off in the meantime are sent as new vessels after a yes, and removed after a no.

**What does a player who joins later receive?** The vessels of the server. The other players never hear of a refused docking.

**And when another player lacks an optional mod?** That changes nothing here.

The connection still ends when the server could not write an accepted docking to its disk, or gives no answer for 60 s.

## The others hear of it later

The message with the merged vessel is large, over 100 KB for two stations. The positions after it are small and overtake it on a slow
line. In space a position is that of the center of mass, and a docking moves that by meters. So each position also says where the center
of mass is, as seen from the root part. Until the large message arrives, the other player sees the ship exactly where it docked. A
version that does not know this value ignores it, and without it the receiver uses its own center of mass, as before.

In that moment the other player's own ship has no locks any more, so that player watches. The game does not set its clock at once then, as
it does for somebody who watches the ship of another player: nobody would move the own ship to the new time.

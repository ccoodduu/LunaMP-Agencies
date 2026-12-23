# Kerbals without a vessel

KSP looks through all crews when it saves the game, and LMP also a second after a vessel was loaded. A kerbal that is assigned but in no
vessel is reported as missing, and it can be hired for the next flight 2000 s later. That is right for a game that knows all vessels. A
client does not: a vessel may have a part of a mod that is not installed, or may not have arrived yet. The second one happens at every
join. Such a report went to everybody, and the same kerbal could then sit in two vessels.

So a client that is connected no longer reports a kerbal as missing for this reason. It still reports what really happened to a kerbal: dead,
recovered, terminated, reverted.

What the KSP check was good for is now done by the server, which has every vessel. A kerbal is lost when it is assigned, in no vessel
of the server, and nobody holds its lock. Then it is available again at once. It did not die: its vessel was taken away, or never
reached the server. The server looks for lost kerbals

- when it starts: all kerbals,
- when an admin removes vessels (`/clearvessels`, `/dekessler`, `/nukeksc`): their crew,
- when a player leaves: the kerbals whose lock the player held.

## The five questions

- **What the player sees.** A kerbal in a vessel that this game could not load stays "assigned" in the astronaut complex. The crew of a
  removed vessel can fly again at once.
- **Who decides.** The server, for kerbals without a vessel. For everything else the player with the kerbal's lock, as before.
- **Messages.** No new one. The server sends the kerbal like it passes on a change by a player, also to the other agencies.
- **A player who joins later** gets the kerbals as the server has them.
- **A player without a mod** does not see the vessel, but its crew is taken.

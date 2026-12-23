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
- when an admin removes vessels (`/clearvessels`, `/dekessler`, `/nukeksc`): their crew. A player near such a vessel has the locks of its
  crew, so the server releases them. The crew of a vessel that somebody flies stays with that player,
- when a player leaves: the kerbals whose lock the player held. The last vessel of that player may still wait to be stored, so the server
  stores what it received first.

It does not look for them all the time. That would bring back a kerbal who died, and quarrel with a player whose vessel the server refused.

Two cases need a report, because "available" would be wrong:

- A vessel that is not loaded burns up. KSP kills its crew, but LMP forbids that to a player without the kerbals' locks, and nobody has them.
  The client that removes the vessel now reports the crew as dead.
- With a roster for each agency, a kerbal can sit in a vessel of another agency that recovers, terminates or loses it. The server used
  to drop that report. Now it saves the reported state for the owner of the kerbal and tells that agency, if the kerbal was assigned
  and is in no vessel any more. The two messages can arrive in either order, so it waits up to 10 s for the vessel to go.

## The five questions

- **What the player sees.** A kerbal in a vessel that this game could not load stays "assigned" in the astronaut complex. The crew of a
  removed vessel can fly again at once.
- **Who decides.** The server, for kerbals without a vessel. For everything else the player with the kerbal's lock, as before.
- **Messages.** No new one. The server sends the kerbal like it passes on a change by a player, also to the other agencies.
- **A player who joins later** gets the kerbals as the server has them.
- **A player without a mod** does not see the vessel, but its crew is taken.

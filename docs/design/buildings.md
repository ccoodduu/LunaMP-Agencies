# Entering the buildings at the space center

KSP has no interiors for its buildings, only screens. A kerbal on foot now opens them at the door, and is back at the door afterwards.

**What the player sees.** At a door of the VAB, the SPH, the tracking station, mission control, the astronaut complex, the administration
building or R&D, KSP's prompt for kerbals says *[F]: Enter the VAB*. The kerbal stops and turns to the door, and the building's own screen
opens. Leaving the screen shows the kerbal again, in the same place. A destroyed building, or one that this kind of game does not have, says so
instead. The others see the kerbal wait at the door, turned to it, with *in the VAB* under the name of the player. The status window
says for every player in which building they are, also when they entered it from the overview.

**How.** Mission control, R&D, administration and the astronaut complex are windows. KSP opens them in the overview only, but they work over
the flight, so the player stays there: no loading, the kerbal is never unloaded, and nothing changes for its vessel or its locks. The VAB, the
SPH and the tracking station are scenes. There the game leaves the flight as KSP does, and when the player leaves the building LMP
loads the flight with the kerbal instead of the overview. The craft on the drawing board stays there for the next visit, as in KSP.

**Where the doors are.** Every level of a building is another model, so `LmpCommon/Ksc/KscDoors.cs` has the doors for each level, measured
from the models. The level is the one that the own agency has. Close to a door the key does not climb the steps, as it would in KSP.

**Who decides.** Each client for its own kerbal. While the player is in a scene, the client keeps the locks (control, update, kerbal) of the
waiting kerbal. So nobody else can take it, push it or see it fall, and its name stays above it. A launch or flying another vessel gives them
back, and the kerbal stands at the door until the next *Walk around*. The server frees them when the connection ends.

**Which messages.** `PlayerStatus` gets one byte more: the building the player is in, or none. The text of the status stays, for the website
and Discord. Each client shows the building in its own language.

**A player who joins later** gets the status of everybody, as before, so also the building. The kerbal is an ordinary vessel.

**Optional mods.** None are involved. A mod that replaces the models of the space center moves the doors, and the prompt stays where they
were.

Not chosen: removing the kerbal while its player is inside. It would lose what it carries and its flight log, needs a payment-free start on servers
where agencies pay, and is gone when the game crashes. KSP has no life support, so waiting costs the kerbal nothing, and no EVA fuel.

**Upgrades.** KSP refuses to upgrade or downgrade a building where a craft stands. It knows the craft of the other players, but not a rocket whose
launch is still loading, and the new launch pad would come up through that. So the status of a player says "launch pad" or "runway" from the click on
the launch until the rocket has left, and the game of the others refuses the change meanwhile and says who launches there.

# Walk around where agencies pay for their designs

With `AgencyTooling` the server refuses every new vessel that was not paid for in the editor. So "Walk around" was grey there.

**What the player sees.** The button works like on any other server. The walk is free. A recovered kerbal brings no funds. KSP's
rewards for the first records count, once for every agency, as on any other server.

**Who decides.** The server. It accepts a kerbal without a craft it came from only when all of this is true:

- The vessel is one part of KSP's kerbal (`kerbalEVA...`), of type EVA, and it stands on the ground.
- The kerbal is in the roster of the agency, is alive, and sits in no craft of the agency.
- It carries nothing but the parachute and the jetpack that KSP gives to every kerbal, one of each.

The kerbal is saved as a paid vessel with the price 0, its parachute and jetpack too. So there is nothing to gain from recovering
it, from boarding a craft with it, or from putting its jetpack into a container and recovering that.

**Messages.** No new ones. The first message with the vessel already names the kerbal and the craft it left
(`EconomyEvaCrew`, `EconomyParentVesselId`). Without a craft the second stays empty. If the server refuses, the player reads why.

**A player who joins later** receives the kerbal like every vessel.

**Optional mods.** A mod that gives every kerbal more than the parachute and the jetpack makes no difference: before the walk the
client sets what the kerbal carries back to KSP's default. If the mod changes that default, the server refuses the walk and says so.

**Limit.** The server does not check that the kerbal stands near the space center. A changed client could put one elsewhere.

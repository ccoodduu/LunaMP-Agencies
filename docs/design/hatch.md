# Through a hatch without a cut (backlog 27)

A player with FreeIva goes outside through a hatch and comes back, and nothing jumps: not for this player, and not for the others.

## What FreeIva does alone

It puts the kerbal outside at the hatch that was opened, and inside at the hatch that was boarded through. Two things break the
passage: the camera is in the cabin in one frame and 27 m away in the next, and the kerbal inside begins without speed.
Another player saw the kerbal back in its seat for 0.2 s, then nowhere for 0.16 s, then outside, because the news of the two
vessels arrive one after the other.

## What the player sees

- Out: open the hatch as before. The camera goes back from the eyes of the kerbal, out of the hatch, to a place beside the kerbal.
- In: KSP's key to board, at the hatch. The camera goes to the hatch and through it, and the kerbal floats on into the cabin.
  When KSP refuses (no free seat, experiments that do not fit), the camera goes back.
- Another player sees the kerbal at the hatch the whole time: inside, then outside, and the other way round.
- Going out from a seat with the EVA button, and a game without FreeIva, stay as they are. With the mod Through The Eyes the player already
  can be in the eyes of the kerbal on both sides, so the camera is left to it.

## Who decides

The game of the player who goes. It changes the two vessels as today, but tells the others in one step: first where the kerbal stands,
then that the kerbal outside is gone and which vessel it boarded. The game of the pilot still decides about the vessel.

## Messages

- `VesselRemove` gets a field: the vessel that the kerbal boarded, or nothing. A game that has loaded both keeps the kerbal
  outside until the vessel with its new crew is there, at most 2 seconds, and then changes both in the same frame.
- The vessel after boarding no longer asks the others to build it again. Its crew changes in place, as on an EVA.
- A player who is on the way outside sends no place until the kerbal outside is ready. The others leave the body where it is until
  they have the kerbal outside, at most 2 seconds. The pilot who goes sends the vessel without the kerbal after the kerbal, and a game that
  gets both together shows both in the same frame.
- A player who comes aboard on foot appears at that place, not on the way there from a seat.

## A player who joins later

Gets the vessels from the server as today. The server takes who is outside out of every other vessel, so the kerbal is never in two.

## A player without FreeIva

Sees the same. When that player goes through a hatch, KSP does it, but the others still see one kerbal.

## What is missing, and why

- Outside there is no view through the eyes of the kerbal: KSP has none, its keys on EVA are made for a camera behind the kerbal.
  Through The Eyes adds it, and FreeIva uses it when it is there.
- The hatch does not open outside, and boarding needs a key. The hull of a KSP part has no opening and no moving door, and a kerbal
  that climbs past a hatch on a ladder does not always want to go in.
- With paid designs the server sends every boarded vessel to everybody and the games build it again, as before.

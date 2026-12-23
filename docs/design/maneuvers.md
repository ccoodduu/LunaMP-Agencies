# The maneuvers of others

A player who plans a maneuver shows the others where the vessel will go, while it is still a plan.

## What the player sees

- On the map, in flight and in the tracking station: the maneuver of every vessel that another player flies, as a node on its orbit and
  a dotted line for the planned path, in the color of that player. The node says who plans it, how big the burn is and when.
- Aboard the same vessel: the pilot's nodes are the vessel's own nodes, with KSP's lines, the burn on the navball and the time to it. They stay
  after taking over the controls. A passenger can look at a node, but not move it: that belongs to the pilot.
- A vessel that is a target, or selected in the tracking station, shows its nodes with KSP's own lines, as KSP does alone.
- A plan is saved with the vessel, also when its pilot leaves. It is drawn again when somebody flies the vessel.

## Who decides

The pilot. KSP keeps the nodes only in the game that has the vessel open, so the pilot's game is right and the others copy. The server
keeps the last plan in the stored vessel (`FLIGHTPLAN`, as KSP saves it).

## Messages

One new message about a vessel, `FlightPlan`: the vessel and for each node the time and the three parts of the burn, 32 bytes a node. The pilot's game
looks twice a second. It sends the plan when it differs from the last one it sent, and once when it takes over a vessel. While somebody drags a
node that is two small messages a second. It is reliable and ordered, and the comparison goes on until nothing differs, so the last state
arrives. Empty means that there is no plan any more. The server drops a plan with more than 50 nodes or a number that is not finite.

Until now every change sent the whole vessel, up to some hundred kilobytes every 2.5 seconds, and the receiver threw it away because the
parts were the same. That is gone. The whole vessel still has a plan in it, but the server takes it only from a vessel it does not know yet:
KSP empties the plan when the scene ends and fills it again node by node when a vessel opens, and a vessel sent at that moment
deleted it for everybody. For the same reason the station keeps its plan in a docking.

The receiver compares its vessel with the last plan twice a second and corrects it. So a vessel that was loaded again, or arrives after its
plan, gets it as well. The path comes from KSP's own solver on an object of ours, from the received orbit, so it also shows
an encounter with a moon. Nothing is drawn while the map is closed.

## What a later joiner gets

The plan in the stored vessel.

## A player who may not see the vessel

Hidden craft (`AgencyHideCraft`) hide their plan as well. As with everything about a hidden craft, the game knows it and does not show it.

## Not in this step

A co-pilot who plans while the pilot flies. That belongs to the roles aboard.

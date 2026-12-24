# Common markers

A place that everybody finds again: "land here", "wreck with science", "meet at this point of the orbit".

## What the player sees

- LMP's window has a button *Markers*. Its window lists all markers with their place, the player who set each, and in flight the distance.
  A marker has one line of text and belongs to a body.
- Set one: write the text, then *Where I am* in flight, or *Choose on the map* and click on a planet or on an orbit. Anybody who sees a marker can
  change its text or remove it. Then it also says who wrote the new text. Only the agency of the player who set it decides who sees it.
- On the map a marker is one of KSP's waypoints in the color of its player, with the text and the distance. A click offers KSP's
  navigation, which shows the way on the navball; the window has a button for it as well.
- In flight the text and the distance stand at the place itself, when the body is not in between. A switch in the window turns all of it off for oneself.
- On a server with several agencies a marker can be for the own agency only. Where craft are hidden from rivals, that is the first choice.

## Who decides

The server keeps the list. It checks the text (one line, 60 characters), the numbers, the count (30 markers per player, 500 in all), and that the sender sees the marker to be
changed. The player whose marker it refuses is told why. If two players change one, the last counts. A change of one that was removed is dropped.

## Messages

A group of its own, `Marker`. From the client: *I am here* (asks for the list), *set* (new or changed) and *remove*. From the server: always the whole list that
this player may see, after every change. That is usually a few hundred bytes, for something that happens a few times
an hour, and nothing can get out of step. The list goes out at most once a second, and a player can make ten changes at once and then one
per second, so that a flood of them holds up nobody. Who joins another agency connects again and gets its list.

## The place

Latitude, longitude and height, for everything. On the ground and in the air the longitude turns with the planet. In space a place that
turns with the planet would leave the orbit it was set on, so there the longitude is counted against the stars. The height is the one above the
sea, so a marker on a roof stays there.

KSP's waypoints fit for the map and the navball. They do not fit for saving, because KSP keeps them in each player's own game, nor in flight, where KSP shows
only the direction on the navball. So the waypoints are made from the list again in every scene and are never saved by KSP.

## What a later joiner gets

The list, when the game asks for it. It is saved in `Universe/Markers.json` at most a second after a change and with every backup, so it belongs to a backup of the universe. A file that
cannot be read is renamed to `.broken`, and the server starts with an empty list.

## A player without a mod

A body of a planet pack that the player does not have: the marker is in the list, but not on the map.

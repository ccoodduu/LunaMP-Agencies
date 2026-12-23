# Mission control

Somebody on the ground follows a flight of another player: a launch from the space center, a docking from the tracking station.

## What the player sees

LMP's window has a button *Mission control*, in every scene. Its window has the flights on top: name, who flies it in the color of that player, and where it is.
A switch adds the vessels that nobody flies. Below are the data of the chosen flight: situation, mission time, stage, altitude and height above ground,
speed, apoapsis and periapsis with the time to them, the next maneuver, the crew, and bars for the throttle and each resource. The window can stay open, also
from one scene to the next, and keeps its choice. If the chosen vessel is gone, it goes on with the first flight. With the map open, a button moves the camera there.

## Who decides

Nobody, it only shows. Whoever may see a vessel may also see its data: with hidden craft (`AgencyHideCraft`) the list only has those that the game
shows on the map as well.

## Messages

None. The server passes on everything about a vessel to every player, whether the vessel is loaded there or not, so all numbers are in every game already:

| Data | From | How often |
|---|---|---|
| Altitude, speed, orbit, height above ground | Position | Every 0.15 s, more often when somebody is near |
| Throttle | Flight state | When it changes, and every 0.5 s |
| Stage, situation, time of the launch | Vessel update | Every 1.5 s |
| Resources | Resources | Every 2.5 s |
| Crew | The vessel itself | When it changes |
| Next maneuver | Flight plan (see `maneuvers.md`) | When it changes |

Only the throttle was thrown away for a vessel far away. Now its last value is kept. The window reads the numbers twice a second, and
nothing is read while it is closed.

## What a later joiner gets

The same, as all of it is repeated. The throttle is known after half a second.

## Not in this step

A graph of the ascent, science and the signal strength. In the editor KSP has no vessels, so the list is empty there.

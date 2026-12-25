# Bases away from the space center

With the mod Kerbal Konstructs groups can live in different places on Kerbin. The launch pad and the runway of the space center stay open to everybody,
and you still meet in space. Without the mod nothing changes.

There are five bases, each with a launch pad, a runway and a hangar:

| Base | Where |
|---|---|
| Dry Lake | In the desert, west of the space center |
| Highland | In the hills across the sea, to the east |
| Redstone | In the badlands, south of the equator |
| Sunrise | Close to the equator, nearly on the other side of Kerbin |
| Tundra | In the far north, good for polar orbits |

## Install

Every player who wants to live at a base installs two mods. They are not in our download, because the models of Kerbal Konstructs may not be passed on.

- With CKAN: install *Kerbal Konstructs*. It brings *Custom PreLaunch Checks* along.
- By hand: `KerbalKonstructs-v1.12.3.0.zip` from <https://github.com/KSP-RO/Kerbal-Konstructs/releases> and *CustomPreLaunchChecks* 1.8.1.1 from
  <https://github.com/KSP-RO/CustomPreLaunchChecks/releases>. Unpack both into the KSP folder, so that `GameData/KerbalKonstructs` and
  `GameData/CustomPreLaunchChecks` exist. The first does nothing without the second.

Version 1.12.3.0 is the one we tested. The bases themselves come with LunaMultiplayer.

## Launch from a base

Open the VAB or the SPH and point at the launch button. A list of launch sites opens, for example *Sunrise LaunchPad*: choose one, or press the arrow beside
it to launch from there. The window of Kerbal Konstructs shows them, too. In a career a base carries as much as the launch pad and the runway of the space
center do, so upgrade those. A craft that you recover within 2.5 km of a base pays back everything, and elsewhere as much as without the mod. On a server all
bases are open and cost nothing, also those of other packs. Kerbal Konstructs can store craft in its hangars: do not use that on a server, the craft would be
lost.

A launch recovers what stands within 30 m of the starting point, as KSP does on its own launch pad. Park farther away.

In your own career without a server the bases are closed. The window of Kerbal Konstructs opens a launch pad or a runway for 60,000 funds.

## A base of your own

By default everybody uses every base. The host can give each group its own: set `<AgencyOwnBases>true</AgencyOwnBases>` in `Config/GeneralSettings.xml`
while the server is stopped, best together with the [preset](Presets.md) `bases` or `rivals`.

Then the first free base that somebody of your agency launches from is yours, with its launch pad and its runway. The agency window shows under *Mine* which
bases are free and who owns the others. The launch sites that come with KSP and Making History, like the island airfield, stay open to everybody and are
nobody's base. Who plays alone and then founds an agency takes the base along. To give a base back, the host types
`/unassignlaunchsite "Your Agency" "Sunrise LaunchPad"`, with the site that `/listlaunchsites` shows. The next base you launch from is yours then. When the
last member leaves a group, its base is free.

## Players without the mod

They can join and play. At a base they see the craft of the others, but not the buildings, so a craft may stand a little above the ground or in it. They
cannot fly a craft that stands at a base, and the game says why. That also holds for a craft of their own, so they should park more than 2.5 km from the
middle of a base. Closer than that they can only recover it afterwards, or let a player with the mod fly it away. For a player with the mod who is there
when they leave, the craft stands in the ground until that player has been at the space center once. To make the mod a rule for everybody, join
with it and type `/requiremods YourPlayerName` in the window of the server.

## Other bases

Packs for Kerbal Konstructs work too, when every player has the same pack in the same version. The same holds for a base that you change or build with the
editor of Kerbal Konstructs: the others do not get it by themselves. Send them the files, from `GameData/KerbalKonstructs/NewInstances` or from the folder
of the base in `GameData/LunaMultiplayer/Bases`, and restart KSP. An update of LunaMultiplayer writes its own bases again, so keep a copy of what you changed.

Two sites are one base when their names only differ in the end, like *Mesa LaunchPad* and *Mesa Runway*.

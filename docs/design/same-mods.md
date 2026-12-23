# The same mods for everybody

`Config/LMPModControl.xml` can already say which plugins and parts a player needs. To fill it, a host had to press a button in the
client, copy the file to the server and sort hundreds of lines by hand. Now one command takes over the mods of a player who is connected:

    /requiremods Anna

The server asks Anna's game for its mods, writes them into the file (as it was before the first time, it is kept as
`LMPModControl.xml.bak`), switches `ModControl` on and prints what is required now and what is not. `/requiremods Anna +SomeMod -OtherMod`
decides about single mods by the name of their folder in `GameData`. If anything changed, everybody has to join again.

## Which mods are required

A mod is a folder in `GameData`. It is required when it changes what a vessel is or where things are:

- the file demands it already, by the host's hand or from an earlier command,
- it adds parts,
- one of its plugins adds a module to a part (B9PartSwitch),
- it is `Kopernicus` or `KerbalKonstructs`, which change planets and buildings,
- it is `ModuleManager`, when another mod is required, because its patches change the parts.

Everything else stays optional, so players may differ in it. Mods for graphics also add modules to engines, so the ones we know are in a
list and stay optional (`ModRequirements.UpToEachPlayer`): Waterfall, Firefly, EVE, scatterer, ReStock and the like. FreeIva is in it
too, as the others can play without it. A wrong guess is corrected with `-` or `+`.

Of a required mod every plugin must be the same file (SHA), and every part must exist. Parts of other mods cannot be launched, as before.

What the host wrote stays: links, plugins without a hash (any version will do), entries of mods that Anna does not have, stock parts that
are not allowed, and parts of a mod that the host has forbidden since. For the mods that Anna has, the entries follow her files, so
running the command again after an update is enough. Only `-` drops a mod that nobody uses any more; the server names those.

Which DLCs belong to the game is a setting of its own (`dlc.md`).

## The five questions

- **What the player sees.** A player with other mods is back in the main menu, and reads for each mod what is wrong: "B9PartSwitch is
  missing", "NearFutureElectrical: this server has 1.2.3, you have 1.2.2", "SomeParts: 3 parts are missing (a, b, c)". The window with
  all files opens too.
- **Who decides.** The host, by the command. Each client checks itself when it joins, as before; this is no protection against cheating.
- **Messages.** Two new ones in the handshake group: the server asks for the mods, and the client answers with the text of an
  `LMPModControl.xml` that describes its own mods. An answer that the server did not ask for is ignored.
- **A player who joins later** is checked. Who is connected is disconnected with the reason and checked when joining again, as the server
  refuses vessels by the new list at once.
- **A player without a mod** cannot join when it is required, and is not affected when it is optional.

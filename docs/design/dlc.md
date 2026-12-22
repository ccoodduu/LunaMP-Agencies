# DLCs on the server

A player who misses a DLC does not see a vessel with its parts at all, and could not dock with it or board it. So the host says in
`GeneralSettings.xml` which DLCs belong to the game: `DlcMakingHistory` and `DlcBreakingGround`, both `false` by default.

- **`true`:** a player without the DLC cannot join and is told which one is missing.
- **`false`:** a player who owns it cannot use it here. The editor hides its parts, a craft that contains one (also as cargo or in a
  kerbal's pocket) does not launch, kerbals wear the normal suit, and the launch sites of Making History are closed.

Choose before the first launch. Parts that are already in the universe when a DLC is switched off stay there: owners see and use
them, others do not see those vessels.

This does not depend on mod control. A DLC listed under `RequiredExpansions` in `LMPModControl.xml` counts as `true`.

## The five questions

- **What the player sees.** Without a needed DLC: back in the main menu with "This server plays with Breaking Ground, which is not
  installed here". With a DLC that is off: a message in the editor, and LMP's window about banned parts at a launch.
- **Who decides.** The server says which DLCs it plays with, each client applies it. KSP names the DLC of a part by its folder
  (`SquadExpansion/Serenity` is Breaking Ground), so no list of parts is needed. As before, this is no protection against cheating.
- **Messages.** One byte at the end of the handshake reply. It is only written when a DLC is on.
- **A player who joins later** gets the same reply.
- **A player without a mod** is not affected.

## Not covered

- Breaking Ground puts stones and craters on the planets. Owners see them, others do not.
- A contract can ask to test a part of a DLC when an owner's game made the contract. Decline it.
- Kerbal Konstructs has its own window for launch sites. Whether it offers those of Making History is not known.

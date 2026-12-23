# Questions for the user

Each open question has the default we work with until it is answered. Answered ones move to the bottom.

## Open (2026-12-22)

4. **Game mode?** **Default:** career. Science and sandbox must work too.
5. **Who hosts?** **Default:** the server runs on the user's PC.
6. **Quickload and revert?** **Default:** disabled while others are online.
7. **Where do updates come from?** LMP offers the latest release of duzos/LunaMP-Agencies in the game, which would not fit our
   server any more. **Default:** it looks at this repository instead, and our builds count from 100, so a server can tell
   the two apart. There is no release here until one is requested.
8. **Faster time in the atmosphere?** KSP can run at 2x to 4x while flying (physics warp). With one shared clock everybody would
   have to. **Default:** not possible with the shared clock.
9. **More launch sites for separate bases?** Without DLC there are only the launch pad and the runway, both at the space center.
   Kerbal Konstructs (free, everybody needs it) adds others; the fork has code for it that nobody has tried in the game.
   **Default:** two bases share the space center, one with the pad and one with the runway.
10. **Whose friends may join through Steam?** Every player on the server can be joined by their own Steam friends, also by some whom the host does
    not know. **Default:** yes, and each player can turn it off for themselves. A password on the server keeps strangers out.
11. **Does a friend who joins through Steam need the server's password?** **Default:** yes, it is asked for once.

## Answered

- 2026-12-22: the server has a setting for each DLC. A player without a DLC that the server plays with cannot join, and nobody can use
  the parts of the others (`docs/design/dlc.md`). One player owns both DLCs, another most likely none, so both settings stay `false`.
- 2026-12-22: `Sigma` is Sigma Replacements (`SigmaReplacements {}` in its settings): sky, suits and menu, visual only. Left out of
  the test installs.
- 2026-12-22: `StockScattererConfigs` holds only `Planets`, `Sunflares` and `planetsList.cfg`. `scatterer` itself is not installed, so
  the folder does nothing. No effect on multiplayer. The tests on the PC may use scatterer and TextureReplacer, as the visual pack
  is meant to work with them.
- 2026-12-22: KSP is 1.12.5.3190 for Windows, x64, the same build as in the test installs.
- 2026-12-22: base project LunaMP-Agencies; shared base first; one shared clock.
- 2026-12-22: allowed without asking: push to this fork, start KSP when the PC is idle, download the listed mods for
  the test installs, subagents, and large workflows. Releases still need a request.

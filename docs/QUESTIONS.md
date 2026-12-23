# Questions for the user

Each open question has the default we work with until it is answered. Answered ones move to the bottom.

## Open (2026-12-22)

4. **Game mode?** **Default:** career. Science and sandbox must work too.
5. **Who hosts?** **Default:** the server runs on the user's PC.
6. **Revert?** The common quicksave (F5, and F9 when everybody accepts) replaces KSP's own. KSP's *revert* is a different thing. **Default:**
   disabled while others are online. Today nobody can revert on Easy, Normal or Moderate, whatever `CanRevert` says: the server only
   sends that setting with the difficulty Custom.
7. **Where do updates come from?** LMP offers the latest release of duzos/LunaMP-Agencies in the game, which would not fit our
   server any more. **Default:** it looks at this repository instead, and our builds count from 100, so a server can tell
   the two apart. There is no release here until one is requested.
9. **More launch sites for separate bases?** Without DLC there are only the launch pad and the runway, both at the space center.
   Kerbal Konstructs (free, everybody needs it) adds others; the fork has code for it that nobody has tried in the game.
   **Default:** two bases share the space center, one with the pad and one with the runway.
12. **F9 after somebody else has played?** When a player has played since the quicksave and is not in the game now, only the host can go back.
    **Default:** that also counts for a player who left right after the quicksave.
13. **How long does the server keep the state from before going back?** **Default:** 7 days, so that a player who was away can still ask for it.
14. **Discord says "is online" again** for everybody after the server restarts or goes back. **Default:** stays so.
15. **Building together closes an open part menu** and takes the offset or rotate tool off the part whenever a change of the other player
    arrives. Does that get in the way? **Default:** stays so.

## Answered

- 2026-12-23: faster time in the atmosphere (2x to 4x) is on the list the user agreed to. It works like a warp: everybody must accept
  (`docs/design/shared-clock.md`).
- 2026-12-23: who may join through Steam is a setting. We make it two: each player chooses friends (default), only those they invite, or nobody,
  and the host chooses whether other players may let their friends in at all (default: yes). A friend who joins through Steam needs the
  server's password too (`docs/design/steam.md`).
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

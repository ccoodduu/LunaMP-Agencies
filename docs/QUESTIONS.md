# Questions for the user

Each open question has the default we work with until it is answered. Answered ones move to the bottom.

## Open (2026-12-22)

5. **Who hosts?** **Default:** the server runs on the user's PC.
7. **Where do updates come from?** LMP offers the latest release of duzos/LunaMP-Agencies in the game, which would not fit our
   server any more. **Default:** it looks at this repository instead, and our builds count from 100, so a server can tell
   the two apart. There is no release here until one is requested; everything for it is ready (`RELEASE.md`). **May we make
   the first release** (public, build 101), so that the game updates itself from then on?
12. **F9 after somebody else has played?** When a player has played since the quicksave and is not in the game now, only the host can go back.
    **Default:** that also counts for a player who left right after the quicksave.
13. **How long does the server keep the state from before going back?** **Default:** 7 days, so that a player who was away can still ask for it.
14. **Discord says "is online" again** for everybody after the server restarts or goes back. **Default:** stays so.
15. **Building together closes an open part menu** and takes the offset or rotate tool off the part whenever a change of the other player
    arrives. Does that get in the way? **Default:** stays so.
16. **Markers and plans.** Everybody who sees a marker may change its text or remove it, and only the pilot plans the maneuvers of a vessel.
    A plan is drawn for the others only while somebody flies the vessel. **Default:** stays so.
17. **Voice in the background.** While KSP is not the window in front, nothing is sent, also with the open microphone. So nobody can talk and look
    something up in the browser at the same time. **Default:** stays so, because the others would also hear a private call.
18. **Revert.** The state from before a revert is kept for 2 hours (after F9 it is 7 days), because people revert often. A revert is offered until KSP is
    closed, also after a visit to the space center. **Default:** stays so.
20. **Gestures.** KSP has no waving animation for a kerbal outside, so the greeting is a salute. A real wave needs an animation of our own.
    **Default:** the salute.
21. **The rover beside the kerbal** costs what it costs in the editor (about 6,900 funds), but its parts need not be researched. **Default:** stays so, so that
    everybody can drive around from the first minute.
22. **Inside a building** the kerbal waits visibly at the door. After a launch from the VAB it stays there until the next *Walk around*, and cannot be crew.
    **Default:** stays so.
23. **Danish words.** An agency is an "agentur"; funds, science, throttle, warp, quicksave and voice stay English, as KSP has no Danish. The Danish that
    came with LMP is poor in places and was left alone. **Default:** stays so.
24. **Upgraded buildings with separate bases.** There is one space center, so an upgrade by one group is there for all. With levels of their own, the
    craft of others would fall through the launch pad. **Default:** common to all.
25. **Own bases.** (a) Who gets which base? The group that launches from a free base first. (b) KK can ask for money to open a base; with our server every
    base is open and costs nothing. (c) A base that somebody changes in KK's editor is changed only in that game, unless the files are copied. (d) A player
    without KK can play, but not move what stands on a base. **Default:** all four stay so, and own bases are off until the host turns them on.
26. **Fly along.** (a) The pilot is not asked before a friend of the same agency comes aboard; there is an option for it. (b) Nobody gets into a ship that already
    flies, except as a kerbal who is aboard without a player. (c) Where agencies pay for their designs a friend does not take a free seat, because the crew
    is part of the paid launch. (d) After *Revert to launch* the passenger presses the button once more. **Default:** all four stay so.
27. **Reports.** (a) Everybody shares the own log unless it is switched off, and is told each time. (b) The chat is in a report unless somebody leaves it out for all; what is
    said in an agency never is. (c) A password that is an ordinary word is only hidden after "password=". **Default:** all three stay so.
28. **Keys and windows.** (a) Y and N held for 0.7 s answer a question. (b) Windows are always completely on the screen. (c) Enter in the chat sends and gives the keys back
    to the flight. (d) *Leave* asks again within 4 s. (e) Hints for a launch come once per start of KSP. **Default:** all stay so.

## Answered

- 2026-12-24: **a base of its own for each group, away from the space center**, with Kerbal Konstructs: yes (entry 20). The normal launch pad and runway stay
  open to all.
- 2026-12-23: **career** is the mode that matters most. Science and sandbox keep working.
- 2026-12-23: **no mods with new parts** for now, so entry 40 of the backlog is dropped until somebody asks for one.
- 2026-12-23: **robotic parts** will most likely not be used at the start. Entry 23 waits, and both DLC settings stay `false`.
- 2026-12-23: **launch pad and runway are not divided** between groups: everybody uses both. What matters is flying the same mission together, aboard
  one vessel with FreeIva. So the presets no longer give each group one of the two (entry 44). We first read this as a no to bases elsewhere with
  Kerbal Konstructs, too, but it was not meant that way.
- 2026-12-23: **revert** is wanted when everybody agrees (entry 43).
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

# Roadmap

Goal: a small group plays KSP 1.12.5 together, first in one shared base, then as separate bases, with a set of
visual mods and FreeIva installed.

## Decisions (2026-12-22)

- Base project: LunaMP-Agencies. M0 also runs plain LMP through the same scenario; if the fork fails in the basics,
  we switch to plain LMP.
- Order: the shared base comes before the separate bases.
- Time: one shared clock. Warp needs the other players' consent.

## Milestones

| # | Milestone | Done when |
|---|-----------|-----------|
| M0 | Foundation: builds from source, one test install, harness plugin, `connect` on this fork and plain LMP | The game and a bot are on the same server, and the base project is confirmed by the results |
| M1 | Existing features are stable: launch, EVA, docking, crew transfer, rejoin, server restart; without mods and with the mod set | All scenarios pass; first playtest |
| M2 | Shared clock: one player proposes warp, the others accept, the slowest decides | Two players warp to another planet with no time difference |
| M3 | Shared base on foot: EVA animation, jetpack, helmet, lamp, name labels, easy way to walk around the space center | Both clients show the other kerbal at the same place with the same animation |
| M4 | Shared vessel: several players aboard, FreeIva positions, co-pilot | Two players walk around in the same station and see each other |
| M5 | Separate bases: one agency and launch site each, presets for co-op and competition | Two groups with their own economy and site in one universe |
| M6 | Release: soak run with the full mod set, client and server zips, install guide | A friend can install and join without help |

M4's largest risk is settled: a spectator of a vessel can leave the seat and walk with FreeIva (scenario `freeiva`).
Missing: a kerbal of one's own for each player (today both use the same one), and seeing each other.

## Mod set

| Mods | Expected work |
|---|---|
| AstronomersVisualPack, EnvironmentalVisualEnhancements, StockScattererConfigs, PlanetShine | Local graphics: test only |
| Waterfall, StockWaterfallEffects, VaporCones, Firefly, FireflyAPI | Effects depend on engine state and speed: test on the other player's vessel |
| ReStock | New models for the same parts: test only |
| HUDReplacer, ZTheme, KerbalEngineer | Local UI: check that LMP's windows still work |
| 000_Harmony, ModuleManager | Libraries: check the Harmony version LMP ships |
| FreeIva | New code in M4 |
| SquadExpansion | DLC: the server settings `DlcMakingHistory` and `DlcBreakingGround` say which ones belong to the game |
| Sigma | Sigma Replacements, local graphics: test only |

## Out of scope for the first version

Building one craft together in the VAB, combat, and mods outside the list.

## Working rules

See [WORKFLOW.md](WORKFLOW.md). The game starts only after 10 minutes without mouse or keyboard input.

## Order for cloud work

1. ~~Settle the open point in STATUS.md (`plume`).~~ Done.
2. ~~Finish M0: run `connect` and `eva` on plain LunaMultiplayer too, and note the comparison in STATUS.md.~~ Done.
3. ~~Merge LunaMultiplayer's newer commits (`lmp/master`) into `main`.~~ Done, up to 71519447.
4. ~~M1: scenarios for docking, crew transfer, rejoin and server restart; fix what fails.~~ Done.
5. ~~M2 shared clock: rules in `LmpCommon`, server, bots, client, scenario.~~ Done.
6. ~~M3 kerbal on EVA: today the other player sees a stale pose, see STATUS.md.~~ Done, up to what only graphics can show.
7. ~~M4 shared vessel: one kerbal per player aboard, FreeIva positions, co-pilot. Code against FreeIva in its own DLL.~~ Done, up to what
   only graphics can show.
8. M5 and M6 as far as they go without the PC.

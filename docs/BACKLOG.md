# Backlog

What is missing, in the order in which it is worked on. The user agreed to this list on 2026-12-23. Tests with graphics, over the real
internet and with the full mod set wait for the PCs (after Christmas); they are in [GAME-TESTS.md](GAME-TESTS.md). Design questions go to
[QUESTIONS.md](QUESTIONS.md) with a default, and work goes on. Rules as in [WORKFLOW.md](WORKFLOW.md). Tick an entry when it is on `main`.

## Must

1. [ ] Internet: every scenario with 80 ms ping, jitter and lost packets (`--ping 80`), then 200 ms. Fix what fails. So far 12 of 16 pass at
   80 ms and 8 of 9 at 200 ms; the others are being fixed (docking, poses on foot, `copilot`).
2. [x] Three and more players in the game: seeing each other, warp, docking watched by a third, three aboard.
3. [x] A guide and a test for getting an old state back from the server's backup.

## Should: known faults

4. [x] The crew of a vessel that one player cannot load (missing mod) goes missing for everybody.
5. [x] `VesselFairingEvents` sends the fairing of the active vessel instead of the one it happened on.
6. [x] A connection that ends within 0.5 s of using a claw or seat can lose the smaller vessel.
7. [x] Undocking within 0.1 s of a crew transfer leaves the passenger a vessel that accelerates by itself.
8. [x] Ports dock again when the passenger flies on before the two are 1 m apart.
9. [x] A parachute on another player's rocket that was packed again does not open a second time there.
10. [x] The claw: grabbing and releasing another player's vessel.
11. [x] `AgencyVisibility.ClearHiddenSelection` goes to the space center without saving and may show vessels that are gone.
12. [x] A crash (exit code 9) while a flight loads, seen twice.

## Should: features

13. [x] A passenger can go on EVA without asking for the controls.
14. [x] A player gets the same kerbal again after reconnecting.
15. [x] A request for the controls ends or succeeds by itself when the pilot does not answer.
16. [x] Faster time in the atmosphere (2x to 4x) with the shared clock, with everybody's consent.
17. [x] A common quicksave: the server remembers a moment, and everybody goes back to it together.
18. [x] The host can require the same mods and versions with one command.
19. [x] Updating in the game from releases of this repository. Ready; the first release is up to the user ([RELEASE.md](RELEASE.md)).
20. [ ] A base of its own for each group, away from the space center, with Kerbal Konstructs. Optional: without the mod everybody uses the launch
    pad and the runway. Asked for by the user on 2026-12-24.
21. [x] Switching groups and presets in a universe with progress, in the game.
22. [x] "Walk around" on servers where agencies pay for their designs.
23. [ ] Later: robotic parts move the same for everybody. They will not be used at the start, and it needs a PC with Breaking Ground.
24. [x] The new windows and messages in Danish, through LMP's localization.
41. [x] Joining a friend through Steam: *Join game* in the friend list, invitations, a list of friends in the connection window, and a
    connection without open ports ([design](design/steam.md)). Asked for by the user on 2026-12-23, so it goes before 26 to 40.
42. [x] Starting and stopping the server from the game, so that the host needs no second program. Goes with 41.
43. [x] Revert with everybody's consent: *Revert to launch* and *Revert to VAB* ask the others, like F9, and bring all back to the moment before
    the launch.
44. [x] The presets `bases` and `rivals` no longer give each group a launch site of its own; the setting stays for who wants it.

## Could

25. [x] Props that somebody holds in FreeIva are visible to the others.
26. [x] Roles aboard: pilot, engineer and navigator, each with a part of the controls.
27. [x] From EVA through a hatch into the vessel without a cut.
28. [x] Two players build one craft in the VAB or SPH. Left out for now: seeing the part that somebody holds, redo, undoing the other's work.
29. [x] Buildings at the space center that a kerbal can enter.
30. [x] Vehicles that stand ready at the space center.
31. [x] Waving and other gestures.
32. [x] The maneuver nodes of others on the map.
33. [x] Common markers and notes on the map and on planets.
34. [x] Mission control: the data of a flight without being aboard.
35. [x] A common list of goals and a log of the missions.
36. [x] Voice in the game, louder when close.
37. [x] A server that always runs: container and guide.
38. [x] A website to run the server.
39. [x] Discord messages when somebody is online.
40. Dropped for now: mods with new parts. Nobody uses any.

## Second round

Agreed on 2026-12-24, in this order. They go to `main` after the first version that the players get.

45. [ ] Random play: two and three games do ordinary things in a random order for hours, over a slow connection. Every fault can be repeated from its number.
46. [ ] A report with one button: the logs and settings of all players and the server in one file, without passwords, for whoever looks for a fault.
47. [ ] The mods of the players all at once: every one that can be downloaded, with all scenarios and pictures.
48. [ ] Speed: what the mod costs with large vessels and several players, measured and made cheaper.
49. [ ] *Fly along*: from the player list straight aboard the vessel of another player.
50. [ ] Missions to begin with, for two: from the first launch to the Mun, with craft that are ready, roles, and goals that tick themselves off.
51. [ ] Polish: a tour through the whole game as a new player, and what is clumsy, unclear or ugly on the way.

Ideas, not agreed yet: tips when somebody does a thing for the first time, contracts for two, pointing at something for the others, more
gestures with animations of our own, a recording of a flight to look at afterwards.

Not planned: combat.

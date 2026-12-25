# Status

Newest first. One entry per work session.

## 2026-12-25 — build 103

Paused after this build, which the players have. How to go on:
- Entry 50 (starter missions), `feat/first-missions`: texts and ships are there and reviewed once. All nine missions were flown once, with the ships as they were before the
  instruments. Left: a full check (three headless tests failed), the Swift, Gannet, Nest and Crane once more, the way to the Mun by the text, and science for the Crane (930) and the
  Nest (45). The branch also mends an old fault that main still has: after a change of scene the same place can bring science once more, to the other player
  (`ShareScienceSubjectSystem` keeps KSP's old list).
- Entry 45 (random play), `feat/random-play`: 14 of 15 seeds with far flights passed, the count of 20 in a row was not reached; the career for 80 steps has not been read.
- `fix/gone-follow-up`: two rare gaps of the rule for vessels that are gone, with a fix and probes that have to become tests. Known and older: when the two games disagree which of
  two docked craft is the main one, both come back as separate craft after 60 s; when both are destroyed before the merged one was sent, the smaller one comes back.

Tested: 142 runs of the sweep at 80 ms, most of them before the polish was merged and none at 200 ms on this build. 138 passed; three of the four faults were in the tests or how they were grouped, the fourth
is the kerbal below. The scenarios about questions, keys, the report and flying along passed again on or after the merge.
The zips passed `connect`, `host`, `stages_out_of_sight`, `sharedbase`, `fly_along`, `come_aboard`, `at_once`, `report` and `host_updates`.

- A kerbal who stood up from a seat and sat down again at once could be there twice, in 102 too: the server stored the kerbal after the coupling that had already taken it away. What
  is gone or part of another vessel is not stored, passed on or locked any more (`CoupledAtOnceTest`, red before). The race is rare and was not forced in the game.
- *Fly along* ([design](design/fly-along.md)): a button beside each player who flies takes one aboard with one click, from the overview, the tracking station, the editor or on
  foot. Before the launch a kerbal of one's own gets a free seat; after it only a kerbal aboard whom no player has, or one watches. Who still builds takes a waiting friend
  along at the launch, the pilot can invite the others, and can choose to be asked. The game asks before it leaves an own flight or a craft in the editor.
  `fly_along`, `fly_along_home`, `fly_along_left`, `fly_along_waits`, `fly_along_apart`, `come_aboard`, `three_fly_along`, `three_watch` and `build_and_fly` pass, the first ones also
  at 80 and 200 ms. A review found one fault that could cost a crew, and eight smaller ones, all fixed. Not proven: the buttons with a mouse on a real screen.
- A tour through the game as a new player, and what it showed is mended: a welcome at the first join and *Help*; a status window with words and tooltips, where *Leave* asks
  twice; windows find room, stay on the screen, remember their place and follow KSP's scale; clear reasons when a connection fails; messages wait while a scene loads; about
  130 Danish texts. A question is answered with the mouse or by holding Y or N for 0.7 s: a tap does nothing, because KSP and FreeIva use both keys (`mouse_and_keys`,
  `keys_in_cabin`). `tour_menu`, `tour_ground`, `tour_flight`, `tour_windows` and `agency_questions` pass. Not proven: real Windows, a scale of 200 %, the reasons for a lost
  connection in the game (only unit tests).
- A report with one button ([design](design/report.md)): F8 collects the logs, settings, mods and a picture of every game and the log of the server in one zip. After a crash the next
  start offers it. Each computer cleans its own part before it leaves, everybody is told, and can share nothing or leave the chat out. `tools/report.py` puts all logs on one
  clock. `report`, `report_without_the_other` and `report_while_typing` pass. Two reviews: three promises about privacy did not hold at first, all fixed. Nobody can promise
  that nothing private is left, so the guide says to look into the zip. Not proven: real Windows and its crash files.
- An empty rover stays when everybody goes back to a save in which it stood there (`rover_goes_back`, fails on 102).
- After a craft of an agency broke up, the server stored nothing more about the rest of it, so after a restart it was back at the crash (`breaks_up`, fails on 102 with
  `--preset bases`; `sharedbase` was not affected).
- Nobody upgrades the launch pad or the runway while another player's launch from there is loading ([design](design/buildings.md)). KSP refuses it where a craft stands, but did not know of
  that rocket, and the new pad came up through it and destroyed it (`upgrade_under_rocket`, fails on 102). Going back to before an upgrade is fine
  (`goback_before_upgrade`). Rest: two clicks within the same fraction of a second.
- The test games flew with several times too much drag: KSP measures the parts with a camera when its `PartDatabase.cfg` lacks them, and without graphics every picture is
  full. 304 of 352 parts were wrong, in the test installs only. Now each run begins with KSP's own file. Ten scenarios that fly through the air pass with the right
  drag as well (`fast`, `fasttime`, `burns_up`, `falls_alone`, `delay`, `at_once`, `stages_out_of_sight`, `evamoves`, `repack`, `plume`). Runs with ModuleManager still measure wrong.
- In runs with pictures the launch pad sank by 5 m in a flight, and rockets flew up. That was the picture mode, not the game; a game that hangs in a warp keeps its craft where they
  stand (`warp_on_the_ground`).

## 2026-12-25 — build 102

Build 102 replaces 101 a few hours later, because the players could have met the first of these faults on their first evening.

- When a rocket flew out of another player's sight and started its next engine, that player was thrown off the server. KSP destroys the parts of a vessel out of
  sight, but its saved state still leads to them. Found while the ready ships of the first missions flew (`stages_out_of_sight`, fails on 101). Also, one change of another
  player's vessel that fails is logged and skipped now, and does not end the connection.
- After its first technology and joining again an agency of its own had lost the parts that every career begins with (`start_parts`, fails on 101). Only the common
  agency of `sharedbase` kept them. Careers that were stored without them are repaired. Where parts cost money, the start parts of a mod that comes later are free.
- Messages are sent, handled and stored in the order in which they were made. Each was a task of its own before, and two that came right after each
  other could change places, in both games and on the server; probably as old as LunaMultiplayer. `news_in_order`: 134 of 500 came late before, none now.
- Another player's walking kerbal could be reported dead, once in about 25 long random plays. One rule says now which game decides about a vessel
  (`outside_alone`, `falls_alone`). Why KSP saw the kerbal below the ground is not known; the harness writes it down the next time.
- The others did not hear of a lost part when KSP saved the game right after it (`lost_part`, fails on 101).
- All scenarios ran at 80 ms ping, a part of them on commits of this branch before the last fixes. The zips passed `connect host stages_out_of_sight sharedbase host_updates`.

## 2026-12-25 — after the first version

- Build 101 was given to the players as zips, without a release. What comes from here on is for the next build. All scenarios ran once more on its code at 80 ms
  ping, and those that host without one: 127 of 128 passed. The one, `hidden_craft`, pressed a button in the moment in which a game waits for the settings of the
  server; the scenario presses again now, like a player, and passed three times. The zips themselves passed `connect host eva sharedbase host_updates`.
- Speed, measured before and after on one machine: moving a ship of 191 parts of another player costs 160 to 180 instead of 190 to 220 µs per step, and all of LMP with 100
  vessels 18 instead of 25 ms per second in a flight, 24 to 27 instead of 44 ms at the space center. Plain LunaMultiplayer needs 16 and 34 ms. LMP is 2 to 5 % of
  a frame, so nobody will see it in the frame rate. A server with 8 bots and 200 vessels takes 11 to 15 % of a processor and does not grow. How to measure
  again is in [WORKFLOW.md](WORKFLOW.md). Not measured: three players, a graphics card.

## 2026-12-25 — the first version, and what random play finds

- Random play: the games do ordinary things in a random order and must agree after every step. Its first hour found three faults that players would have
  met in a shared career ([design](design/shared-funds.md)). Who joined again had all buildings at level 1, and a craft on the launch pad fell and
  exploded. Two members who spent at the same time paid once. Two who launched together got the same kerbal. All are fixed (`launch_together`,
  `career_lasts`, `news_of_crew`). A review found two more in the fixes, also fixed. Not proven in the game: paying once for a part that another member
  bought, the luggage of a replaced kerbal, and the end of a strategy. Two members who buy the same node or building within a ping both pay.
- A base for each group, away from the space center ([design](design/own-bases.md), [guide](../Documentation/Bases.md)). Five ready bases for Kerbal Konstructs,
  which every player may install or not. With `AgencyOwnBases` a base belongs to the agency that launches from it first; launch pad and runway of the space
  center stay open to all. `kk_base`, `kk_ground`, `kk_edited`, `kk_parked`, `kk_pad_in_use`, `kk_own_base`, `kk_career` and `kk_missing` pass. They run only on
  the machine that has KK, as its models may not be passed on. A review found ten faults, all fixed; the worst let the rocket of a player without the mod fall
  through the ground of a base. Rest: a craft that such a player leaves beside somebody stands in the ground for the other one until the scene is loaded
  again. Not proven: KK's released DLL, colours and frame rate, three players at a base.
- A position says where the center of mass is ([design](design/docking-answers.md)). On a slow line it overtook the news of a docking, the ship was drawn inside
  the other one, and parts broke. After joining again without a restart of KSP two threads received, and messages were handled in the wrong order; this
  may explain rare faults that we saw before. `claw_slow_line` and `dock_slow_line` fail on the old code.
- A game that stood still for some seconds sets its clock. Right after a claw let go that broke both ships, and who switched to a friend's ship in orbit left the own
  one up to 182 m behind. Both are fixed ([design](design/playback-clock.md), `claw_and_hang`, `watch_beside`).
- With all mods of the players that can be downloaded, 14 of them, both games start and nearly all scenarios pass. Fixed: with ReStock the key to board often did
  nothing (KSP does not offer it where a ladder ends), talking made up to 4 MB of garbage per second (a changed Concentus.dll, see `tools/concentus`),
  and a library of LMP broke KSP's masks for a moment at the first flight.
- Every scenario ran at 80 and at 200 ms ping with jitter and lost packets: 232 of 236 runs passed. Three of the four failures were faults of the scenarios, the
  fourth is the next point. Not in there: the scenarios that host from the game, and those that only take pictures.
- A kerbal that lands and touches something steep, like the fin of its rocket, could not walk any more. KSP lets it fall again and again; now it has landed
  after a second (`evamoves` forces the touch).
- When the server ends a connection, the reason arrives also when a packet is lost (`GoodbyeTest`). Before, the player waited 15 s and read "Connection timed out".

## 2026-12-24 — backlog

- The first run of all scenarios after each other at 80 and 200 ms found, besides the maneuver tool below, two faults that players can hit: after an undocking
  the new vessel could be there twice for the other player, and while an agency had not yet answered a docking request, the magnets already pulled the
  ships together, so that they could end up inside each other and break. Both are fixed (`undock_at_once`, `guests`: 5 of 16 runs failed before, 12 of 12
  pass now).
- Two players who pressed *Walk around* at the same moment could get the same kerbal, because the server never refused a second player's lock on one. And
  opening a bought or paid design from the space center brought back craft that were gone already, and a career would have been paid for them. Both are
  fixed (server test, `pad_is_free_again`).
- KSP's maneuver tool stops a calculation by ending its thread, also when the calculation is over long ago and somebody else works in that thread. In all
  runs it ended three connection attempts, and it could hit the message of another player as well. LMP mends the tool now (`stolen_thread`, which forces
  the fault and fails without the fix).
- Everything that this fork added is in Danish as well, through LMP's localization: LMP's options have the language. A test fails when a text has no
  Danish. English remain the words that the server sends (refusals, names of restore points), KSP's own words, and what plain LMP never translated.
  Other languages show our texts in English. Pictures of all windows were looked at once; on real Windows check that the windows for warping and
  going back have text, which Wine cannot show.
- A kerbal on foot enters the buildings of the space center ([design](design/buildings.md)): F at the door of any of the seven, KSP's own screen opens, and
  the kerbal waits at the door where the others see it, with "In the VAB" under the name. `buildings`, `leave_buildings`, `while_in_vab`, `doors` and
  `buildings_unpaid` pass, also in career and at 80 ms. A review found seven faults, all fixed. Three of them were older and general: a standing kerbal
  could be thrown far away when KSP moved its origin, craft of others were missing or outdated after leaving the editor, and a craft removed while a
  scene loads came back as a ghost.
- On foot at the space center: gestures that everybody sees, a rover beside the kerbal with one button ([design](design/ready-rover.md)), and *Walk around*
  also where agencies pay for their designs ([design](design/walk-where-agencies-pay.md)). `gestures`, `rover`, `walk_unpaid` and `paid_seat` pass. A
  parachute that was packed again opens a second time for the others (`repack`).
- Everything of one player is shown at the same moment now ([design](design/playback-clock.md)): fast rockets, their debris and who sits on them no longer
  jump or drift apart. `fast`, `mun`, `at_once`, `fasttime` and `evamoves` pass, also at 80 and 200 ms; another player's kerbal moves 0.23 s later without
  delay, 0.34 s at 80 ms and 0.47 s at 200 ms. Two reviews found nineteen faults, all fixed. Two causes for a kerbal that stands frozen for the others are
  gone; the one case we saw could not be repeated, so watch for it. Rest: in 1 of 8 boardings the other game takes the locks of the kerbal for 0.1 s.
- *Revert to launch* and *Revert to VAB/SPH* work for everybody together ([design](design/restore-points.md)): KSP's own buttons ask the others like
  F9, and the server brings all back to a save from just before the launch, with funds, contracts, milestones and kerbals. `revert_to_launch`,
  `revert_to_editor`, `revert_beside` and `shared_milestones` pass, also at 80 ms. A review found seven faults, all fixed; the worst recovered the rocket
  of another player who stood on the same launch pad. LMP's old way to revert is gone. Not proven: real Windows, three players, the SPH.
- Roles aboard ([design](design/roles.md)): the pilot can make another player the engineer (stages, action groups, gear, lights, part menus, tanks) or the
  navigator (maneuvers, target, faster time). KSP's own keys and menus work for them, and without roles everything is as before. `roles` passes, also at
  80 ms with FreeIva. A review found ten faults, all fixed; the worst switched the pilot's SAS off, or left the pilot without stages when the engineer's
  game hung. Not proven: the buttons with a mouse, three players with both roles, roles across a docking.
- With FreeIva a player walks from a spacewalk through a hatch into the vessel without a cut, also when another player flies it (`hatch`, `three_hatch`,
  `board_*`, also at 80 ms, [design](design/shared-vessel.md)). Experiments that a kerbal carries stay, and a refused boarding loses nobody. Fixed on the
  way: a vessel that was just loaded ran ahead in orbit, another game could take over a kerbal and then ignore its player, and a part that splits off
  while somebody boards it or flies it at once is stored. Two reviews. Not proven: how it looks, and the setting `BoardingMode` other than `Always`.
- Players talk to each other in the game ([design](design/voice.md)): kerbals on foot within 30 m or aboard one vessel hear each other from where they
  stand, everybody else is on the radio. Off until the player turns it on, with a key (right Ctrl) or an open microphone. `voice`, `voice_aboard` and
  `voice_agencies` pass with a pretended microphone, also at 80 ms: 0.1 to 0.3 s from the key to the sound, 4 KB/s per speaker. A review looked at the
  privacy: nothing said before the key, without focus or into another microphone than the chosen one is sent. Not proven: real voices and devices.
- Updates from releases of this repository are ready ([RELEASE.md](RELEASE.md)): the game, a server on Windows, and the server that a host starts
  from the game, which *Host a game* can also fetch when it is missing. `host_updates` plays GitHub with a local web server: a changed zip is
  refused, settings, flags and universe stay, and a player with another build is told which one the server has. A review found nine faults,
  mostly about a power cut in the middle; the installer was killed at each point and finishes on the second run. Not proven: real Windows with
  a virus scanner, and GitHub itself. There is no release yet.
- With separate bases everybody uses the same launch pad and runway now; a site for each agency is only a setting (`own_sites`). Whoever launches
  from a pad where a craft of another agency stands no longer recovers it: that craft vanished for the one who launched (`pad_in_use`, also at 80 ms).
- Planning together: the maneuver of another player is on the map and aboard the same vessel ([design](design/maneuvers.md)), common markers with a
  text for places on the ground and in orbit ([design](design/markers.md)), and a window *Mission control* with the data of any flight
  ([design](design/mission-control.md)). `maneuvers`, `markers` and `mission_control` pass, also at 80 ms, and `hidden_plan` shows that rivals do not
  see each other's. A review found nine faults; the worst stopped KSP for good when a landed craft had an old node. Not proven: the mouse on the
  map, and how the windows look.

## 2026-12-23 — backlog

- Two players build one craft in the VAB (`build_together`, `build_large`, also at 80 ms, [design](design/shared-editor.md)). Changes are merged part by
  part, a change arrives after about 2 s, also with 126 parts, and nobody's saved craft is overwritten. 5500 random sessions ended with one
  whole craft for everybody. Two reviews. Not proven: the SPH, three real builders, a launch from there in a career.
- A player whose goodbye was lost, or whose game crashed, comes back after a few seconds instead of 30 (HeadlessTest, `rejoin*` at 80 ms).
- Joining a friend through Steam ([design](design/steam.md)): *Join game*, invitations, a list of friends in our window, and a connection through the
  friend's game, so nobody opens a port. Who may join is a setting. The cloud has no Steam; with a stand-in the tunnel, the questions and the
  password work in the game (`steam*`, also at 80 ms, and while the friend's game stands still for 20 s). Two reviews. Not proven: everything
  that real Steam does.
- Hosting from the game ([design](design/host-from-game.md)): start, join, stop and go on, with the Windows server in Wine (`host*`). It needs a
  third zip of 38 MB in the KSP folder of the host, and no .NET. Not proven: the firewall question, virus scanners, logging off.
- Aboard ([design](design/shared-vessel.md)): a passenger goes outside without the controls (`spacewalk`), a player is the same kerbal again after
  reconnecting (`samekerbal`), a question for the controls ends by itself, and what somebody holds is visible to the others (`props`). Boarding no
  longer rebuilds the pilot's vessel. KSP's Transfer button refuses the kerbal of another player.
- Going back in time works in the game (`goback`, `quicksave*`, also with 80 ms ping, [design](design/restore-points.md)). The server keeps
  restore points of the universe, and the host goes back with `/goback`. Players press F5, and F9 brings everybody back together: same
  vessels, seats, clock and speed. A kill in the middle of it loses nothing (HeadlessTest). Not proven: file locks on real Windows, a full
  disk, three players.
- Faster time in the atmosphere with everybody's consent (`fasttime`): 20 s at 3x, the clocks 0 to 21 ms apart afterwards, and a computer that
  cannot keep up brings both down to 1x.
- For the host ([WEBSITE.md](WEBSITE.md), [ALWAYS-ON.md](ALWAYS-ON.md)): a website to run the server, messages to Discord, a container for a server
  that always runs, common goals and a log of the missions (`goals`, [design](design/goals-and-log.md)). Two reviews looked at the security.
  Not proven: a real Discord, a reverse proxy and a rented machine.
- Docking at 80 ms ping no longer ends the connection or undoes what the pilot did, ports stay apart after undocking, the server keeps both
  vessels until the merged one is there, and a claw can grab another player's vessel (`dock_refused`, `undock_at_once`, `claw*`,
  `seat_and_gone`, [design](design/docking-answers.md), [design](design/coupling-loss.md)). Not proven: a claw on an asteroid.
- KSP ended without a message while a flight loaded, seen twice (exit code 9). LMP made assemblies in one thread, for its
  XML files, while another thread listed all assemblies. KSP's Mono then lists a new one wrongly for the rest of the game, and stops when
  anybody asks it for its types. LMP does the two one after the other now, and never asks such an assembly (`assemblies`, which causes the
  fault on purpose and fails without the fix). Another mod that does the same can still cause it.
- Three players work in the game: they see each other in orbit and on foot, warp together, one docks while the third watches, and three are
  aboard one station (`three_*`, also with 80 ms ping). Three agencies side by side, and a group of two against one, too.
- Milestones of a group are paid once and known to every member, also when both reach orbit together, after a revert and for a new
  agency (`shared_milestones`, `late_meeting`, [design](design/agency-milestones.md)). What two members reach within one ping is paid to both.
- Crews: a craft that one player cannot load keeps its crew (`missing_part`). A crew that burns up unloaded stays dead, one in another
  agency's craft is lost with it, and one of a removed craft comes home (`burns_up`, `guests`, [design](design/lost-crew.md)).
- `/requiremods` makes the mods of one player the rule for all, and says to others in plain words what they miss (`same_mods`,
  [design](design/same-mods.md)). Joining and leaving a group and changing presets work in the game with progress (`regroup`, `presets`).

## 2026-12-22 — first cloud session

- M2 shared clock works in the game (scenario `warp`): nobody warps before all have accepted, the slowest decides, anyone can
  stop, "Warp here" ends 2.6 s after a target 100 days away, and the two games are 1 to 13 ms apart afterwards. A vessel left
  Kerbin on the way. A player who joins during a warp gets the same time. New servers use this mode (`WarpMode` `Shared`),
  see `docs/design/shared-clock.md`. Not proven: the window itself (graphics), three players, arriving at another planet.

- The game tests run in Claude Code's cloud. It needed: Wine without `TMPDIR`, an X server also in batch mode, and two
  fixes in the client for a machine without IPv6 or without a readable network adapter. `connect`, `eva`, `freeiva` and
  `plume` pass there (about 4 minutes together).
- `plume` settled: LMP does send that an engine starts, but the receiver only stored it in the saved vessel. The engine on
  the other screen stayed off until the vessel was loaded again. Same for parachutes. Both now start there at once;
  only the engine is proven in the game.
- M0 is finished. Plain LunaMultiplayer (71519447) went through the same scenarios with `--source`: `connect` and `eva` pass
  with the same numbers and the same stale pose, `plume` fails for the reason above. So the fork does not lose anything in
  the basics, and stays the base project. Plain LunaMultiplayer needed the two network fixes to run here at all.
- `main` contains LunaMultiplayer's commits up to 71519447; `connect`, `eva` and `plume` pass on it.
- The second test install has its own files now. With shared files, parts went missing at random in Wine.
- `Scripts/package.sh` builds the client and server zips on Linux; `docs/INSTALL.md` is the guide that goes into both. The zips
  have not been installed on another computer yet.
- The update check looked at duzos' releases and would have replaced our build. It looks at this repository now (question 7).
- (Launch sites changed on 2026-12-24.) M5 works in the game for two agencies of one player each (scenarios `bases` and `sharedbase`). A server preset sets everything:
  `sharedbase` puts new players into one agency with one career; in `bases` each agency has its own funds, kerbals, contracts and
  launch site, and is refused at the other's site. A fresh review found seven faults around switching presets and joining a group
  on a universe with progress (old balances came back, crews vanished); all are fixed. See `Documentation/Presets.md` and
  `docs/design/launch-site-claims.md`. Only tested with bots: `rivals`, switching presets, joining a group, a second player in an
  agency, launch sites of mods and DLC.
- M1's scenarios pass, also in career: docking, undocking and docking again with the same ports, crew transfer, docking to a station
  that nobody controls, rejoining while docked, a docked vessel that is removed, sitting down on another player's rover, rejoin and
  server restart. More than ten faults are fixed. The worst: the owner of the larger vessel lost the connection when another player docked
  to it, vessels could be doubled or lost when one clock is behind, and in orbit each player saw the other's vessel up to 3.6 m
  from its place (now 0.1 m). Open: undocking within 0.1 s of a crew transfer can leave the passenger a vessel that accelerates
  by itself; and if the passenger flies on before the two are 1 m apart, the ports dock again.
- M4 works in the game (`aboard`, `board`, `split`, `copilot`): two players walk around in one station with FreeIva, each with a
  kerbal of its own and visible to the other (0.0 cm off when standing), boarding from EVA, controls that are asked for and given, and
  a passenger that keeps its kerbal when its part undocks. See `docs/design/shared-vessel.md`. Not proven: a player without
  FreeIva, three players, walking through a hatch on foot, agencies with vessel ownership.
- The server has a setting for each DLC (`dlc`, `docs/design/dlc.md`). Tested with a stock part in the folder of a DLC, as the test
  installs have none.
- M3 works in the game (`eva`, `evamoves`, `walkaround`): another player's kerbal moves like its own. 27 movements come in the same order,
  about 0.25 s later: ladder, walking, running, jumping, helmet and lamp, jetpack, falling, getting up, swimming, and an EVA
  parachute. "Walk around" in the status window puts a kerbal on foot at the space center, and players see each other's names there.
  Fixed on the way: a vessel that loads far away counted as our own, its joints could break on the other screen, and parachutes
  did not open there. See `docs/design/eva-animation.md`. Not proven: smooth motion on a screen, a kerbal in a claw, "Walk around"
  in one shared agency. A parachute of another player's rocket that was packed again does not open a second time there.
- One broken mod switched off the synchronization of all parts, without a message: LMP looks through every mod for parts, and a
  single type that does not load (a mod that misses another one) ended the search. Engines, parachutes and the like then only
  changed for the player who used them. Also in plain LunaMultiplayer. Fixed; every test install now has such a mod, and `plume`
  fails without the fix.
- The game tests use the server's normal mod control now. `connect`, `eva` and `plume` pass with it and with Waterfall, Stock Waterfall
  Effects, ModuleManager, B9PartSwitch, Firefly and FreeIva installed.
- In 1 of 162 starts, and four times on the test machines, a game got stuck while it started. In the case we could look at, all threads
  were suspended by a garbage collection while a new thread began, before LMP was loaded. So it is Wine with KSP's Mono, not
  the mod. The test starts such a game again and says so.
- Dress rehearsal: client and server unpacked from the zips (`--zips`), with Waterfall, Stock Waterfall Effects, ModuleManager,
  B9PartSwitch, Firefly and FreeIva, 18 scenarios twice in the same two games, about 70 minutes: 32 of 35 passed, and the
  three failures were faults of the scenarios. After correcting them the same scenarios passed on three test machines, except two
  that now have an entry in the backlog: a docking of owned vessels that takes too long ends the connection. Memory went from 2.85 to 3.45 GB per game, and no exception came from LMP.
- First soak run (`--rounds 5` with `eva plume warp`, 21 minutes in the same two games): everything passed in every round, and no
  new exceptions after the first scenario. Memory grew by 35 to 55 MB per round, from 2.6 to 2.7 and 2.8 GB. That is not our
  part: ten rounds of `eva` grow by 14 MB per round here and by 14 MB in plain LunaMultiplayer.
- The random failure of `HeadlessTest` is explained: the test bot reused a message from an earlier test with an old trade number
  in it, and the server refused that craft. It failed 8 of 8 times when the two tests ran together, and 0 of 12 after the
  fix. The real client clears those fields.
- `LmpMasterServerTest` needs ipapi.co or iplocate.io and is skipped where the network blocks both.

## 2026-12-22 — KSP on Linux and the first tests in the game (`test/game-harness`)

- `tools/gametest` runs two isolated KSP installs with a harness plugin. `connect`, `eva` and `freeiva` pass on Windows
  and on a clean Ubuntu 24.04 in Wine without graphics (4 cores, 8 GB, about 3 minutes together, 2.3 to 2.6 GB per game).
- Fixed: nobody could join a sandbox or science server (`GameModeProgressTest`); `-lmp lmp://host:port` threw.
- M3 baseline: position is exact (0.00 m apart), but the other player's kerbal keeps an old pose. While A plays
  `wkC_forward`, B shows `idle` or even `ladder_idle` after A left the ladder.
- M4 baseline: a spectator aboard can enter IVA, unbuckle and walk with FreeIva 0.2.20.2. Pilot and passenger both used
  the same kerbal.
- In Wine `eva.playing` is empty for the player's own kerbal; compare `eva.state` there.
- Screenshots work without a graphics card (`--screenshots B`), also with Waterfall, Stock Waterfall Effects, B9PartSwitch
  and Firefly installed. No effect has been seen in one yet.
- Open: scenario `plume` fails. A's booster is ignited, but B's copy of the vessel does not show `EngineIgnited` within
  10 s. Not known yet whether LMP does not send it or the scenario starts the engine in a way LMP does not notice.
- KSP crashed without graphics when a kerbal went on EVA: the crew portrait camera. The harness turns portraits off.
- `HeadlessTest` failed again in the first run on a fresh machine (1 of 18) and passed in the three runs after that.
  Unexplained; `check.sh` now prints the failing test.

## 2026-12-22 — project setup (`chore/project-setup`)

- Forked duzos/LunaMP-Agencies at `a1ed6de5`. Remotes: `upstream` (duzos), `lmp` (LunaMultiplayer, 16 commits ahead of
  the fork point; not merged yet).
- Server and all test projects build. Baseline on the unchanged code: ServerTest 455, LmpCommonTest 444,
  LmpMasterServerTest 1, HeadlessTest 15, all passed.
- `Scripts/setup-dev.sh` prepares a Linux machine without KSP, `Scripts/check.sh` builds the client and runs all tests
  (about 45 s). Tried on Ubuntu 24.04 in WSL. The `apt` path for the SDK, used when the script runs as root, is not
  tried yet.
- `HeadlessTest` failed once, in the first parallel run on Linux; the log was lost. It passed in the six runs after
  that, five of them parallel. `check.sh` now keeps its logs in `TestResults/check`.
- OpenSpec is dropped, see WORKFLOW.md.

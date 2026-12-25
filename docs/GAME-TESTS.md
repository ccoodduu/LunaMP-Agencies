# Tests that need the PC

Work waiting for a machine with a graphics card. Each entry says what to do and what must be seen. Delete an entry when
it has passed, and note the result in STATUS.md.

1. **The mod set together, in motion.** The game starts with every mod from ROADMAP.md, LMP's windows still work, and the
   frame rate is playable. Screenshots of single mods can be taken in the cloud first.
2. **Effects on the other player's vessel in motion.** Waterfall plumes, Firefly reentry and VaporCones follow a vessel
   that another player flies.
3. **The window "Warp together".** One player presses the warp key. The other sees who asks, at which rate, and can accept or
   decline with the mouse and with the keys. Both see who sets the rate, and can stop.
4. **Two kerbals on foot.** Both press *Walk around* and walk, run, jump and use the jetpack beside each other. The other one moves
   smoothly, without sliding feet or jerks between animations, and shows thruster puffs.
5. **Names above kerbals.** Readable, above the head, not over the plate of a rival agency, and gone with F4 and F2. At 150 m KSP's
   own label takes over.
6. **What a kerbal seldom does.** Parachute, flag, climbing onto a ledge and walking on the Mun, while the other player watches.
7. **Real DLCs.** On the PC of somebody who owns both: with the settings at `false` the editor hides their parts and says so. With
   `true` a player without them cannot join, and robotic parts move the same on both screens.
8. **Two players in one station with FreeIva**, on the ground and in orbit. The other's kerbal walks with moving legs and its feet on the
   floor, goes smoothly through an open hatch, and sits normally again afterwards.
9. **A shuttle with a passenger undocks** and moves away. At 20 m the passenger is back in the cabin and can fly it, without a jump
   or damage.
10. **Joining through Steam**, with two PCs and two Steam accounts that are friends. One hosts and plays. The other joins (a) with *Join game* in Steam's
    friend list while KSP runs, (b) the same with KSP closed, where Steam may start its own copy without the mods, (c) from the list in our window, (d) by invitation. No port is open in the router. Then
    the host leaves, and the guest is told so.
11. **Quicksave on two PCs.** F5, fly on, hold F9: the other sees who asks and how many minutes back, and accepts with the mouse. Both are back
    in the same place. Then close the server's window with the X and start it again: nothing is lost.
12. **The website and Discord.** The host opens the website of the server on the own PC, logs in, reads the log and kicks a player. With a webhook, a
    message arrives in Discord when somebody joins.
13. **Hosting from the game on Windows with Steam.** *Host a game*, Start: the firewall may ask once, and the game joins. End KSP in the Task
    Manager: Steam shows KSP as closed, the server runs on, and the next start of KSP finds it. Press *Stop* in Steam while hosting: the server
    saves and ends. Log off while the server runs: afterwards at most half a minute is missing.
14. **Things in the hand with FreeIva.** One player holds something, the other sees it move with the hand and where it is put down.
15. **Building one craft together.** Two players in the VAB, one also in the SPH later: both place, move and remove parts, with symmetry, and one
    undoes. Nothing vanishes, and the frame rate stays playable with a large rocket.
16. **Planning on the map.** One player drags a maneuver with the mouse; the other sees the dotted line move in that player's color, and the node says how
    big the burn is. Set a marker with *Choose on the map* on Kerbin, on the Mun and on an orbit; the other finds it with *Navigate*. While the text of
    a marker is typed, no key reaches the vessel. The window *Mission control* is readable, and the frame rate stays with the map open.
17. **An update on real Windows.** After the first release: the game offers it, *Update on exit* installs it, and the virus scanner is content. *Host a
    game* offers to update the server beside the game, and the universe is still there.
18. **Voice on two PCs with headsets.** Turn it on in the window *Voice*, hold right Ctrl and talk: clear, no crackling, no annoying delay. On foot the
    voice gets louder when close and comes from the right side, without a jump at 30 m; the same inside a station with FreeIva. With the open
    microphone the threshold catches speech but not the keyboard, and no first syllable is missing.
19. **Voice and Windows.** Unplug the headset and plug it in again while playing: voice comes back within 5 s, and no other microphone is used meanwhile. Alt-tab
    while talking: the others hear nothing, and the sign says so. Forbid the microphone in Windows' privacy settings: the window says it. Talk for some
    minutes in a large game with mods: no jerks every few seconds.
20. **From a spacewalk through a hatch with FreeIva.** Climb to a hatch, open it and go in, while the other player flies the vessel. No black screen, no
    jump, the other one sees the kerbal come in; and out again. The same with ReStock and a Mk2 lander can: the key to board works at the top of the ladder.
21. **Roles aboard.** Two players in one ship. The pilot makes the other one the engineer in the status window: the other one presses Space, gear, lights and an
    action group, opens a part menu from outside and pumps fuel; the pilot sees all of it. Then the other one is the navigator and plans a maneuver. The
    pilot takes the role back.
22. **Revert together.** One player crashes and presses *Revert to launch* in KSP's menu: the other sees who asks and how many minutes back, and accepts. Both are
    back, the rocket stands on the pad again, and funds and kerbals are as before. Then the same with *Revert to VAB*: the craft is open in the editor.
23. **Gestures and the rover.** On foot, press the gesture buttons in the status window: the other sees the same movement. Press *Rover*: it stands beside the kerbal;
    both sit down and drive around the space center. The other one's rover moves smoothly, and its wheels touch the ground.
24. **Fast flight side by side.** Two rockets climb together, one drops its boosters: nothing jumps, and the boosters fall where they do for the pilot. Then one stands at the
    launch pad while the other flies to orbit with several stages: nobody loses the connection. Watch for a
    kerbal that stands frozen while its player walks, and note what happened just before.
25. **Into the buildings.** On foot, walk to the door of the VAB, mission control and the tracking station and press F: the kerbal turns to the door, the screen
    opens, and the way back leads to the same kerbal. The other one sees it wait there. Accept a contract and research something from inside.
26. **A base of its own.** Two PCs with Kerbal Konstructs from CKAN and `AgencyOwnBases` on. Each group launches from another base: launch pad, runway and hangar look
    right, nothing floats or flickers, the frame rate stays, and the ground has the colour of its surroundings. The other group reads whose base it is. Then
    one PC without KK: it parks beside a base and leaves while the other one is near; the craft stands in the ground there until the other one has been at
    the space center, and is whole afterwards.
27. **Fly along.** One player builds a rocket with two seats and presses *Invite aboard*. The other one comes from the tracking station, then from an own flight, then on foot. Is it
    always clear what happens and why, also when the answer is no? Are the buttons where one looks for them?
28. **A report.** On two PCs press F8 in a flight, and look at the opened folder, both pictures and one of the logs: is anything private left? End KSP in the Task Manager and
    start it again: it offers a report, and the one made on the server has both logs.
29. **Polish.** On Windows with a Danish keyboard and KSP's UI at 125 %: join for the first time and read the welcome; drag a window, end KSP and start it again; write in the
    chat in a flight; answer a question with the mouse, by holding Y, and in the cabin with FreeIva. Is a text cut off anywhere?

# Roles aboard (backlog 26)

The pilot can give parts of the controls to others aboard: an engineer and a navigator. Without roles everything is as before.

## What the player sees

| Role | Keys and buttons | Alone, or together with the pilot |
|---|---|---|
| Pilot | Steering, throttle, SAS, RCS, brakes, abort, and everything that nobody else has | |
| Engineer | Staging, action groups 1 to 10, gear, lights | Alone. Pressed twice, the vessel would drop two stages |
| | Abort, part menus, opening and closing tanks, their priority, pumping | Together. Docking needs *Control from here* |
| Navigator | Maneuver nodes | Alone. There is one plan |
| | Target, asking for faster time (with the common clock) | Together. When both choose a target at once, the pilot's counts |

- The status window shows the roles. The pilot has a button for each player aboard to give a role or take it back, at any time.
- A passenger asks for a role as for the controls: the same question, 30 seconds, and the same rule when the pilot does not answer.
- KSP's own keys, buttons and menus work for the engineer and the navigator, with the limits that they have for a pilot: KSP shows part menus
  only from outside, and who walks around with FreeIva has to sit down first.
- Who gets the controls has no role any more. The same goes for who leaves the vessel, also on an EVA, and for who was aboard a vessel that
  becomes part of another one when it docks. When the pilot leaves, the next one flies and the roles stay. Going back to a quicksave and a
  restart of the server end all roles.
- When the game of the engineer or the navigator says nothing for 10 seconds, the pilot has everything again and can take the role back.

## Who decides

The server: who has a role. The pilot's game: what happens. It simulates the vessel, so the engineer's game does nothing itself. It sends
what was pressed, the pilot's game does it and everybody hears of the result as today.

## Messages

- `ControlRequest` and `ControlAnswer` get a field: pilot, engineer or navigator. The server checks an answer as today. A no to a player who has the role takes it back.
- Two lock types per vessel, `Engineer` and `Navigator`. They reach everybody like the other locks and are free when the player leaves the
  vessel or the server, or when the player's game reports again after 10 seconds of silence. The server refuses a player who takes one
  without the word of the pilot, and lets the pilot take one back at any time.
- `Order`: from the engineer or navigator to the pilot, reliable and in order. A stage, an action group, a button or a switch in a part menu, a tank,
  an amount to pump, or a target. The server passes it on only from the player with that role, and the pilot's game checks again.
  The target also goes from the pilot to the navigator, so both see the same.
  LMP's own changes, such as SAS after a vessel was built again, are never orders.
- Dragging stages is not told to the others. So the pilot's game tells the engineer all stages when the role begins and after each order, and an
  order says which parts the engineer expects to go. When they are others, nothing drops, the engineer sees the right stages and presses again.
- `FlightPlan` (see `maneuvers.md`) comes from the navigator instead of the pilot. The pilot's nodes follow it as those of a passenger did.
  Plans go out twice a second, so whoever hands over the planning sends the newest one first.
- The pilot's game tells every 2.5 seconds which tanks are open. The engineer's game ignores what was sent before its own switch.

## A player who joins later

Gets the locks, as today, so also the roles.

## A player without an optional mod

Roles need none. A command for a part module that the pilot's game does not have does nothing.

## Not in this step

- The switches of the drain valve in a part menu change nothing for the engineer.
- Nobody has the custom axis groups while there is an engineer: KSP has one lock for them and the action groups 1 to 10, and they are not ordered.
- A window that a button opens, for example the result of an experiment, opens for the pilot, because the experiment happens there.
- The others see a switch of a part change only where LMP sends it already. That is the same when the pilot changes it.

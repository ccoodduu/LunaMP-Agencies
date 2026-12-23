# Kerbals on EVA: the same animation on every screen

Today the position is exact, but the other player's kerbal keeps an old pose. On that screen KSP's own state machine
for the kerbal still runs: it waits for keys, falls and lands by itself, and never learns what the owner does.

**What the player sees.** Another player's kerbal walks, runs, turns, jumps, climbs, swims, floats and gets up with
the same KSP animation as on the owner's screen, and shows the jetpack arms, thruster puffs, lamp, helmet, neck ring
and visor. The animation belongs to the same moment as the position, so a jump starts when the kerbal rises. That moment
follows the messages of the owner and not the clocks of the games (`LmpCommon/Time/PlaybackClock.cs`): a game that does
not keep up has a clock that is up to 3.5 s behind. Kerbals have one
speed per gait, so the animation speed is fixed; only the long steps in low gravity send theirs. A ragdoll shows as a
limp, floating kerbal at the right place, because its limbs are physics and not an animation. Leaning sideways on a
ladder shows as holding on.

**Who decides.** The player who has the update lock of the kerbal, the same player who sends its position. KSP's state
machine runs only there. On the other computers `Update`, `FixedUpdate`, `LateUpdate` and `OnCollisionEnter` of
`KerbalEVA` are skipped, the state machine waits in a state without events, and `RemoteKerbal` plays what was sent.
When the lock comes to us, or nobody has it, KSP's state machine starts again in the state that fits: in a claw, on a
parachute or ladder, standing, swimming or floating. The parachute itself opens by its own synchronized state.

**Which messages.** One new vessel message, `Eva`: pose, gear, thruster directions, side step and speed, 5 bytes and
the usual vessel header. The owner sends it when something changes, at most every 50 ms, repeats it after 0.1, 0.3 and 1
second, and then every 3 seconds. A repeat carries the time of the change. It is unreliable, on a channel of its own: a
reliable message that got lost comes 1.2 s late on a connection with 200 ms ping, and so do those after it, while the
others see a pose that is over. The server relays it and stores nothing. The mapping from KSP's states to poses
is in `LmpCommon/Eva`, without KSP types.

**Who joins later.** Gets the kerbal's vessel from the server as before, with jetpack and lamp, and the pose with the
next repeat, after 3 seconds at most. If the owner is gone, nobody repeats; the kerbal then belongs to the one who
sees it, and KSP lets it stand, swim or float.

**Optional mods.** None are involved. A pose number that a client does not know shows as standing. A state that a mod
adds shows as standing, swimming or floating.

Not chosen: sending KSP's events and running the state machine on both sides. Its conditions read the keyboard,
contacts and ladders in reach, which differ on the other computer, and some states create flags or lock the controls.

## Walking around the space center

The button *Walk around* in LMP's status window at the space center puts a kerbal on foot on the road to the launch
pad and starts the flight. The server's kerbal lock makes sure that nobody else uses the kerbal. The client remembers
it and its vessel, so the next walk goes on with the same one, also when it still stands outside. The others hear that
the kerbal is outside together with the vessel. The safety bubble around the launch sites does not hide kerbals. It is
an ordinary EVA vessel: the other players get it like any launched vessel, no new message or saved data. What happens
where agencies pay for their designs is in [walk-where-agencies-pay.md](walk-where-agencies-pay.md).

## Gestures

On foot LMP's status window has buttons for four movements: *Salute*, *Hop*, *Look around* and *Fix helmet*. They are the ones that
KSP plays now and then for a kerbal that stands around, so there is nothing new to send: the pose goes to the others like any
other. KSP decides when a gesture ends, also when the kerbal walks away. With the jetpack in use KSP does not play them, and the
buttons are grey.

KSP has no waving among its 62 animations for kerbals on EVA. The salute is the closest to a greeting. A real wave would need an
animation of our own.

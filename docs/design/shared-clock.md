# Shared clock (M2)

A third warp mode, `Shared`, next to `None` and `Subspace`. Everybody is always at the same universal time. New servers use
it; a server with a saved `WarpSettings.xml` keeps its mode.

**What the player sees.** Player A presses the warp keys, clicks a rate, or uses "Warp here". Nothing happens yet: the
others get a window "A wants to warp at 1000x" with Accept and Decline, and A sees who is missing. When all have accepted,
everybody warps. The rate is the lowest that anyone can or wants to go, and the window names that player. If somebody's
vessel does not allow a warp (atmosphere, engine on, ladder), the clock runs at 1x until it does. Anyone can slow down, and
anyone can stop it for all. A decline, or 30 seconds without an answer, ends the proposal. A player who is alone warps at
once.

**Who decides.** The server. It keeps a time plan: from this moment of the server clock the universal time is X and runs at
rate R, at most until target T. Clients do not count time themselves during a warp; they set it from the plan in every
physics frame. So nobody ends at another time, a slow PC keeps up, "Warp here" stops exactly at its target, and the server
always knows the time and can save it. A change starts 0.3 s after it is decided, so that everybody has it before it counts.

The rules are in `LmpCommon/Time/SharedClock.cs`, without KSP or network types: states `Idle`, `Proposed`, `Warping`. One
proposal at a time. Each player has a limit from KSP (sent when it changes, looking two real seconds ahead) and may have a
wish; the rate is the lowest of all. A player who leaves no longer counts; if the proposer leaves before the start, the
proposal ends. A player counts from the first scene after loading. During later loading screens the player keeps the
consent and has no limit; the time is right again when the scene is ready.

**Messages.** Client to server: `SharedClockRequest` (ready, propose, accept, decline, stop, wish, limit). Server to client:
`SharedClockState`, always the whole state with the time plan and a revision that only rises, so an older one that arrives
late is dropped. Answers carry the id of the proposal. There is one subspace, and only its time difference changes. The
server ignores requests for new subspaces in this mode, and the client does not run the routines that make them. While the
rate is above 1x the client counts itself as warping, like today, so positions of other vessels need no change.

**A player who joins later** receives the subspace and the current `SharedClockState`, also in the middle of a warp.

**Optional mods.** Nothing changes. For mods with other warp rates the rate is sent as a number, and each client sets KSP
to its highest step that is not faster; the time itself comes from the plan.

**Faster time in the atmosphere.** KSP's physics warp, 2x to 4x, with the same consent, window and keys: in the air the warp keys ask
for it by themselves, elsewhere together with the modifier key. It is a second kind of warp in the same plan, a flag of the segment.

- In flight the time does *not* come from the plan here. KSP makes each physics step longer and so moves the vessels itself; a time that is
  set would run away from them. So the plan only says where the clock has to be, and LMP's correction of small time errors, which makes the
  game up to 20 % faster or slower, holds the game on it, around the faster rate instead of around 1x. KSP limits how much
  time one frame may simulate; that limit rises with the rate, or 3x would be 2.4x at 60 frames per second. All start and stop at the same
  moment of the server clock, so they agree afterwards as well as before. In scenes without physics the time comes from the plan as usual.
- Another player's loaded vessel moves as always: its game sends where it is, and this game shows it between two of these places, a moment
  later. Nobody counts as warping, or LMP would stop doing that. Both games run at the same rate, and that moment is longer by the
  same factor, because a message still needs as much real time on its way. The places are sent as often as before in real time.
- A PC that is too slow falls behind the plan. When it is more than one second behind for two seconds and does not catch up, its game
  (which counts the seconds by which LMP sets its clock forward meanwhile)
  lowers its limit by one step, and so the rate for all, down to 1x if needed. The window names the player. The limit is gone with the end of
  the warp. A vessel sets no limit, since KSP allows this warp always.
- A warp on rails that waits at 1x because of somebody in the air makes room for a proposal of the other kind.

**Limits of the first version.** Stopping at 1000x still passes about 300 s, less than KSP's own slow-down. A plan can only be followed as well as the computers' clocks agree, which LMP
corrects already; after the warp the difference is gone.

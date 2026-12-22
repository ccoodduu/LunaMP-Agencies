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

**Limits of the first version.** No physics warp (2x to 4x in the atmosphere) in this mode. Stopping at 1000x still passes
about 300 s, less than KSP's own slow-down. A plan can only be followed as well as the computers' clocks agree, which LMP
corrects already; after the warp the difference is gone.

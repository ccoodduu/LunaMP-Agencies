# Which moment of another player's game we show

A game that does not keep up has a clock that falls up to 3.5 s behind, until LMP sets it. So the clocks of the games cannot say when
to show a message. `LmpCommon/Time/PlaybackClock.cs` follows the messages instead.

- **One clock for each player.** A craft follows the clock of its pilot, or of the player with the update lock when nobody flies it. All
  craft of a player are shown at the same moment; otherwise a kerbal stands beside the ladder of a moving rover.
- **How late.** We stay behind the newest message for as long as the next ones may need: the interval of the craft that is sent most
  rarely, one step of the other game, and the delays of the last seconds. A craft that stands still does not count. The wait changes
  slowly, and the speed of the playback follows the speed of the other game, so nobody sees the changes.
- **Skipped time.** When LMP sets the clock of a player nothing moves in the time it skips. Positions are therefore shown by a
  *progress* without these times. The clock turns it into the game time for everything else.
- **When the clock is set.** In space our own loaded ships move to where their orbits have them then, and all loaded ships are on rails for
  ten steps of the physics. For ten steps after a split, a docking or a lost part the clock is not set, because KSP does not have the new
  orbits yet and would put both halves into the same place.
- **What follows it.** Positions in the air and on the ground, control inputs, poses, and what happens to a craft: decoupling,
  undocking, fairings, action groups, parts, resources and names (`VesselPositionSystem.IsDue`). What happens to a craft that just split
  off waits for that split. A new version of a craft still waits for our own clock, and for the splits that come before it.
- **What takes effect at once.** A coupling, the removal of a craft, and a craft that goes from one player to another. Everything that
  still waits for the craft happens right before that, also the split that makes it (`VesselCommon.CatchUpWith`). Otherwise debris that is
  gone already would appear later and stay, or a kerbal who left a seat would be there twice. A coupling comes before the positions of the
  same frame: the first one of two docked craft is that of both together, and one alone would be pushed into the other.
- **What does not.** In space a craft is where its orbit has it at *our* time, because docking needs both craft at one time. When a
  rocket leaves the atmosphere it goes over within a second. Where there is no air, space begins 500 m above the ground: a kerbal on the
  Mun is off the ground at every step. During a warp on rails and for a player in the future nothing changes: our time decides.
- **Faster time in the atmosphere.** The clock runs as usual, up to 4x. It hears of the new rate from the common plan, because learning it
  from the messages takes too long.
- **Lost messages.** A craft goes on as before for up to half a second when its next position does not come.

The delay is about 0.2 s on a local network, and 0.4 s with a ping of 200 ms. Computers with ten pictures a second add as much again.

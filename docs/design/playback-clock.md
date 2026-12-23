# Which moment of another player's game we show

A game that does not keep up has a clock that falls up to 3.5 s behind, until LMP sets it. So the clocks of the games cannot say when
to show a message. `LmpCommon/Time/PlaybackClock.cs` follows the messages instead.

- **One clock for each player.** It belongs to the player with the update lock. All craft of a player are shown at the same moment;
  otherwise a kerbal stands beside the ladder of a moving rover.
- **How late.** We stay behind the newest message for as long as the next ones may need: the interval of the craft that is sent most
  rarely, one step of the other game, and the delays of the last seconds. A craft that stands still does not count. The wait changes
  slowly, and the speed of the playback follows the speed of the other game, so nobody sees the changes.
- **Skipped time.** When LMP sets the clock of a player nothing moves in the time it skips. Positions are therefore shown by a
  *progress* without these times. The clock turns it into the game time for everything else.
- **What follows it.** Positions in the air and on the ground, control inputs, poses, and what happens to a craft: decoupling,
  undocking, fairings, action groups, parts, resources and names (`VesselPositionSystem.IsDue`). A new version of a craft and a coupling
  still wait for our own clock, and for the splits that come before them.
- **What does not.** In space a craft is where its orbit has it at *our* time, because docking needs both craft at one time. When a
  rocket leaves the atmosphere it goes over within a second. During a warp and for a player in the future nothing changes: our time
  decides.
- **Lost messages.** A craft goes on as before for up to half a second when its next position does not come.

The delay is about 0.2 s on a local network, and 0.4 s with a ping of 200 ms. Computers with ten pictures a second add as much again.

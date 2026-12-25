# Fly along (backlog 49)

One click in the player list takes a player aboard the vessel of a friend, with a kerbal of their own. Two friends start together that way.

## What the player sees

- The status window has a button *Fly along* beside each player who flies a vessel, or who builds one. It works in the overview, the tracking station,
  the editor, on foot, and aboard another vessel. A kerbal on foot takes nobody along.
- **The vessel is at the space center** (it stands on the pad or the runway, or landed near them): I get a seat. When I am on foot, my kerbal goes aboard and is
  no longer outside. Else I am a kerbal of the crew that no player is, else one from the astronaut complex takes a free seat, the one that I was last if possible.
- **It is in flight or in space**: nobody gets in by magic. I am a kerbal of the crew that no player is. When there is none, I only watch, and read why.
- **The other one is in the VAB or SPH**: I come along when that vessel stands on the pad or the runway. The button says *Cancel* until then, and the builder reads that I
  come, and when I do not after all. From the overview I go by myself. In a flight, with a craft on the drawing board, or after ten minutes the game asks first. It ends when I
  launch something myself, or when the other one flies what has left already.
- *Invite aboard*, for whoever builds or flies: the friends read "Ann asks you to come aboard Mun Lander" for a minute, with *Come aboard* and *Not now*, and Ann reads what
  they chose. A craft with one seat says so to Ann at once.
- A craft on my drawing board is saved as "Unfinished" with its name first, and the game asks before it leaves the editor. In the next visit it is there again. Whoever
  walked into the VAB leaves the kerbal at the door, as with a launch from there.
- *Leave the ship* takes a passenger to the overview. A kerbal from the astronaut complex goes back there when the vessel has not left. Else it stays aboard, and I am
  it again when I come back. When the pilot leaves, a passenger flies, as before. Whose connection ends on the pad is treated like somebody who leaves.

## Who decides

- The game of the pilot: whether there is a seat, and which kerbal. It has the vessel, so two players who ask at once get two kerbals. It promises a kerbal from the astronaut
  complex only when it has the lock, so nobody else walks around or launches with it, and the usual news of a changed crew tell the others.
- A promised kerbal is kept for two minutes. So whoever only watches takes no kerbal for that time, also when one is free.
- The pilot is not asked by default. In LMP's options each player can switch on "Ask me before somebody comes aboard". Then a question waits 30 seconds, and
  no answer means no. It does not protect against watching from the tracking station, which was always possible.
- The server passes on only what players tell each other who share their kerbals and vessels: one agency, or a server without separate ones. A vessel of
  another agency can be watched as from the tracking station, when it is not hidden, and nobody is asked.
- In a career nothing is hired and nothing is paid. The kerbal from the astronaut complex is a kerbal of the agency like the others: it gets the
  experience, and it can die.

## Messages

One new message in the group `Aboard`, `Ride`, reliable, with a kind, the vessel, the sender, the other player, a kerbal, the name of the craft and a reason:

| Kind | From, to | Meaning |
|---|---|---|
| `Invite` | pilot or builder, all friends | Come aboard. At most one in 3 s |
| `Coming`, `NotNow` | friend, who builds or invited | I come as soon as it stands on the pad; or no, also later |
| `Ask` | player, pilot | May I come aboard? Names the kerbal when it is on foot |
| `PilotDecides` | pilot, player | My player is asked first, so wait up to 30 seconds |
| `Welcome` | pilot, player | You are this kerbal, and whether it comes only for you |
| `Refuse` | pilot, player | The pilot says no, or there is no kerbal or seat for you, with the reason. The server says it when nobody flies the vessel any more |
| `GetOut` | player, pilot | I left, and this kerbal came only for me. It goes home if the vessel has not moved since |

The player's game loads the flight as soon as it has the answer. The kerbal takes the seat meanwhile, and when it is late the player waits for it aboard. A pilot's game that does not answer
in 8 seconds counts as "only watch". A player can send 20 of these at once, and then one per second.

## A player who joins later

Nothing is kept on the server. The later player sees the crew of the vessel and the locks, as always. An invitation is not repeated.

## A player without an optional mod

None is involved. When a player's game cannot load the vessel, for example because a part is missing, it says so and stays where it is.

## Not in this step

- After *Revert to launch* the passenger is where it was before the launch, and comes aboard again with one click.
- With `AgencyTooling` nobody takes a free seat: what a kerbal carries is paid before the launch, and the server refuses a vessel with more. There a friend is a
  kerbal of the crew, or watches. A kerbal on foot stays outside.
- Command seats outside, as on a rover, are for kerbals on foot.

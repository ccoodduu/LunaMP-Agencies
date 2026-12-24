# Shared vessel (M4)

Several players aboard one vessel, each with a kerbal of their own. They see each other, and the controls can change hands.

## What the player sees

- You come aboard as today: switch to the vessel, fly to it from the tracking station, or board it with your kerbal.
  You get a kerbal there: the one you boarded with, else the one you were last, else the first one that nobody has.
  The camera key takes you to another free kerbal, never to one that another player has.
- You can go outside with your own kerbal while another player flies, and board again. KSP's rules for the hatch, the
  atmosphere and time warp stay. The pilot can also send the kerbals outside that are no player, a passenger cannot.
- With FreeIva you leave the seat and walk. The others see your kerbal walk, in the same place of the same part. When you
  sit down somewhere else, your kerbal has that seat for everybody.
- A hatch that one player opens is open for everybody aboard.
- What a player takes into the hands with FreeIva, the others with FreeIva see in front of the kerbal's face, where the holder sees
  it. A thing that is thrown flies and stays at the same place for everybody. Whoever wants takes it next. Its light, sound and
  particles are only there for the holder.
- The status window has a button next to each player aboard: "Ask for the controls" next to the pilot, "Give the
  controls" for the pilot. The pilot gets a question and says yes or no. When the pilot leaves, the next one aboard flies.
- A pilot has 30 seconds to answer, and both see them count down. Without an answer the other player flies if the pilot touched
  nothing for the last 60 seconds: no key, no mouse button, no stick. Else the pilot keeps the controls and the other player
  is told. A pilot who says "Keep" keeps them, and the other player can ask again.
- When the part with your seat undocks or decouples, you stay that kerbal and follow when the vessels are 20 m apart. Nobody
  flies the part yet, so you do. Earlier the vessels could be inside each other, because two games never have them at exactly
  the same distance. With KSP's key for the next vessel you can go there at once.
- In a vessel of another agency you get no kerbal and look through the eyes of its crew. If you docked to it, you stay your own kerbal,
  and follow it when the vessels part.
- More players than kerbals: you look through the eyes of somebody else and cannot leave the seat. You get the first
  kerbal that becomes free.

## Who decides

| What | Who | How |
|---|---|---|
| Which player is which kerbal | Server, first come | New lock type `Avatar`: one player per kerbal, one kerbal per player |
| Life and roster state of a kerbal | The pilot, as today | Kerbal lock, unchanged |
| Position and seat of a player's kerbal | That player | Nobody else moves it, also not a received vessel or the pilot with KSP's Transfer button |
| Seat of a kerbal without a player | The pilot | Crew in the vessel, as today. In a full part it changes places with a player |
| Place of a thing from the cabin | Who touched it last | Only that game moves it, also after it was thrown |
| Whether a pilot who does not answer is there | The pilot's game | Only it knows. A game that hangs loses the connection and with it the lock |
| Who flies | The pilot; the server checks | Control lock. SAS stays on, the throttle goes to zero |

When only the crew of a received vessel changed, the kerbals change seats in place. Until now the vessel was destroyed and
built again, which throws everybody aboard out of their seat. A player who is near but not aboard hears no reports from the
players inside, so there the received vessel also decides about the players' kerbals. If a rebuild is needed, you are put
back where you were.

## A passenger goes outside and comes back

- The passenger's game does what KSP does on every EVA: it takes the kerbal out of the vessel and sends it as a vessel of its own.
- Each other game, and the server in its stored vessels, takes the kerbal out of the vessel in place when that news arrives. Nothing
  is built again, so everybody else stays where they are. The pilot's game then sends the vessel with its new crew.
- The pilot's game can send the vessel just before it hears of the EVA, or not hear of it while it loads another scene. So a kerbal
  that is outside is left out of every other vessel, also by the server. The names of kerbals are not enough for that, because two
  agencies can have the same ones: KSP gives a kerbal on EVA the mission number of the part it left.
- The passenger who boards sends the whole vessel, but only the pilot decides about it. The pilot's game takes the kerbal and the
  experiments it brought out of that copy, keeps its own parts, fuel, maneuvers and target, and sends its own vessel. If the
  part that was boarded has left the vessel since then, the kerbal is in that part.
- Every other game takes the kerbal and those experiments in place as well. When the kerbal also moved experiments or cargo on the hull before,
  it loads the whole copy. Otherwise these would be gone as soon as that player flies.
- The vessel can have docked to another one a moment before, and the passenger's game does not know yet. The server refuses that copy, and the
  passenger's game sends the merged vessel when it hears of the docking.
- The kerbal lock goes to the player who updates the vessel.
- With FreeIva, a hatch is a way without a cut, for this player and for those who watch: [hatch.md](hatch.md).
- With tooling, the server accepts the EVA and the boarding of a player's own kerbal also while a player of the same agency flies.

## The same kerbal again

The server remembers for each kerbal the last player who left as it, also after a restart (`Universe/Avatars.json`, written with
the other backups, with the kerbals that somebody is just then). It knows players by name, as the locks do, so another computer
does not matter.

- You come back after a scene change, a lost connection or a restart of the server: you are the kerbal aboard that you were last.
- Another player left as that kerbal after you: it is theirs. Trying it with the camera key takes it from nobody.
- Another player is that kerbal now: that player keeps it.
- Somebody who was never aboard gets a kerbal that no absent player comes back to, if there is one.

## Messages

A new message group `Aboard`:

- `State`: vessel, player, kerbal, part, seat or walking, position and rotation of the kerbal's feet relative to the interior
  of the part. Ten times a second while walking, once a second in a seat, unreliable and sequenced: the next one repairs a
  lost one. Only that a player left is sent reliably, and the server forgets a player who does not report for ten seconds.
  The server ignores a kerbal that is not the player's. It sends the state only to players who reported to be aboard the same
  vessel. The receiver moves the body to the newest place within one send interval, with the walking animation of a kerbal on
  EVA.
- `Hatch`: a hatch between two parts was opened or closed. Sent to the others aboard; each game keeps a list and sets its hatches
  after it, also when the interiors are created later. The pilot sends the list to a player who comes aboard.
- `Prop`: a player holds a thing, let it go or used it up. It is named by the part and its number in the interior. After it was let go,
  its place is repeated ten times a second as long as it moves. Sent to the others aboard, reliably. Each game keeps a list and shows
  it also in interiors that are created later. Everybody sends the own things to a player who comes aboard, the pilot also those
  of players who left. When the holder leaves or the vessel is built again, the thing stays where it is. One that flew 100 m away, through a wall that does not hold it, is gone. The server saves nothing: when nobody is aboard, all
  things are back in their first place, as in FreeIva.
- `Memory`: which player left as which kerbal. The server sends all to a player who joins, and each change to everybody. The
  client chooses a kerbal with it, and the lock decides if two choose the same.
- `ControlRequest`: from a player aboard, passed on to the pilot.
- `ControlAnswer`: from the pilot, yes or no; yes also without a request. The server checks that the sender has the control lock,
  that the other player is aboard and may control the vessel (agency rules), moves the lock and tells everybody as with any
  lock. A no goes to the one who asked. It says whether the pilot answered or the time was over.

## What a later joiner gets

The list of all locks, as today, so also who is which kerbal, and who was. Places arrive within a second after coming aboard, because
everybody repeats them. The seats are saved with the vessel, a place on foot is not: who leaves while walking is in the seat again.

## A player without FreeIva

Has their own kerbal and stays in the seat. The bodies are drawn by LmpClient with KSP's own kerbals, so this player sees
the others walk, but not what they hold, in every part whose interior the game has loaded, and otherwise in their seat. The code that reads FreeIva is in
`LmpFreeIva.dll`. KSP loads it only when FreeIva is there. It finds FreeIva's members by name, so it builds without FreeIva.

## Not in this step

KSP saves no seat numbers in a vessel, so two kerbals without a player can sit in each other's seat on the other screen, in the same part.

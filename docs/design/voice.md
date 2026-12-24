# Voice in the game

Players talk to each other in the game. Kerbals who stand together hear each other from where they stand, louder when close. Everybody else is on the
radio.

## How

- **Sound.** Unity records the microphone. [Concentus](https://github.com/lostromb/concentus), the Opus codec in plain C#, makes 16 kbit/s of it in
  frames of 20 ms. Its license (BSD, 3 clauses) allows shipping it and goes into the zip. The codec runs beside the game's main loop.
- **Bandwidth.** Two frames in a message, 25 messages per second: about 3.8 KB/s per speaker with all headers, and nothing while nobody speaks.
- **On the way.** Voice is the only user of Lidgren's plain unreliable delivery, so it never waits for other messages, nor they for it. The server passes it on
  without looking into it. That also works through a friend's game over Steam.
- **The microphone.** Only what is said from the moment on in which the player begins to talk is used, also when the game stood still just then. While another
  program is in front, nothing is sent, neither with the key nor with the open microphone. A chosen microphone that is not plugged in is never replaced by
  another one; it is used again within 5 s after it is back. One that Windows refuses is tried again after 5 s, then more and more seldom, up to 5 minutes.
- **Arriving.** Each speaker has a buffer that waits 60 ms, longer (up to 240 ms) when messages come late, and shorter again after a while. A lost
  frame is silence with soft edges; nothing is repeated.

## Where a voice comes from

- **Together**: both on foot within 30 m of each other, or both aboard the same vessel. Full loudness up to 2 m, then falling to 40 % at 30 m. Farther apart in
  the same vessel it stays at 40 %. Left or right as the camera shows the other kerbal. The distance is from kerbal to kerbal, not from the camera.
- **Radio**: everybody else, for example in the space center, in another vessel, or one on foot and one inside. Always 40 %, and thin (300 to 3000 Hz).
- A kerbal that the game hides from the player (`AgencyHideCraft`) is always on the radio. Vacuum does not matter. On foot the change back to radio happens at 33 m, and both sounds fade into each other.

## The five questions

- **What the player sees.** A window *Voice*, opened from the status window and the options: on or off, hold a key (default, right Ctrl) or open microphone
  with a threshold, which microphone, only my agency, and for each player a volume and a mute. While voice is on, a sign on the screen says that the
  microphone is open, whether it sends, and who talks. Voice is off until the player turns it on, and only then the microphone opens.
- **Who decides.** Each player whether to take part, whom to hear and how loud. The host whether there is voice at all (`Voice` in
  `GeneralSettings.xml`, on by default). *Only my agency* works both ways: the server does not give the voice to others, nor theirs to the player.
- **Messages.** `VoiceState` (reliable): takes part, hears only the own agency. Sent when voice is turned on or off or that choice changes. `VoiceSound`
  (unreliable): number of the first frame, the frames, whether they are only for the own agency, and the speaker, whom the server fills in. That bit is in every
  message, because the first words can overtake `VoiceState`. The server passes sound on only from and to players who take part. It takes at
  most 4.5 KB/s from each player, with one second in advance, and drops the rest. When the host turned voice off, that is one bit at the end of LMP's settings.
- **A player who joins later** tells the server that voice is on and hears whoever speaks next. The server keeps the states in memory only.
- **A player without a microphone** only listens. No other mod is needed. Without FreeIva a kerbal aboard is where it sits.

## Privacy

Nothing that is said is stored or logged. While voice is off, no code of it runs and no message is sent. LMP does not encrypt, so the host, and the friend whose
game a guest came through, could listen with a changed program.

## Cost

Encoding a frame takes about 1 ms beside the main loop. Concentus makes 66 to 84 KB of garbage for each frame that a player says, up to 4 MB per second, and 11 KB
for each frame that a player hears. In the game (two players in a small plane, no graphics, five runs, 24 s with and 24 s without) the one who talks had 1 to 4
garbage collections instead of 0 or 1. The average frame took up to 0.1 ms longer, in one run on a busy machine 1.2 ms; the longest frames did not differ
clearly. Not fixed, because it would mean changing Concentus. A collection takes longer in a large game, so look there first when the game jerks while
somebody talks.

## Proof

The cloud has neither microphone nor speakers. Both sit behind small interfaces, and the tests use a generated tone. With a sound server that only pretends to have
devices (`PULSE_SERVER`) the tone also goes through Unity's microphone and output. Whether it sounds good only two people can say (GAME-TESTS.md).

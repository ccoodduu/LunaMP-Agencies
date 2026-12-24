# A report with one button

Something goes wrong while friends play. Whoever looks for the fault needs the logs of all games and of the server from that moment. One player presses
*Report a problem*, and a single zip with all of it lies on that player's computer.

## What the player sees

- **F8**, or *Report a problem* in the status window and the options. The game takes a picture first, then a window opens for a sentence about what went
  wrong. Holding F8 for two seconds makes the report without the window. KSP and the mods we know leave F8 free.
- *Make the report* shows whose part has arrived. Then the window says where the zip is (`LunaMultiplayer-reports` in the KSP folder) and opens the folder.
- The others read on the screen that a report is made, by whom, what their game adds, and that the options turn it off.
- When KSP did not end properly, its next start offers a report of that session: now, or as soon as the player is on a server again, with the others.

## What is in it

Every game and the server make a part of their own, a small zip: the end of the log (5 MB, and its beginning), the session before, versions, mods, settings and
state (scene, vessel, locks, clock, ping, agencies), games also a picture. After a crash also what Unity wrote about it. Text files are cleaned where they
are made, **before** they leave the computer: no passwords, tokens, webhooks, Steam ids, internet addresses, identifiers of players, e-mail addresses, and no user
names in paths. Settings that are text are only named, unless they are on a list of harmless ones. Nothing goes to the internet.

LMP writes a copy of KSP's log to `Logs/LMP/session*.log`, beside the main loop, since KSP empties its own at every start and holds back the last 20 lines.

## Who decides

- **Each player** whether the game adds its part (*Add my log to the reports of others*, on by default) and whether chat may be in reports (on). If one player says
  no to chat, no report contains any from this run of the server, since it is in the server's log. Chat inside an agency is never in one, nor in the picture.
- **The server** allows one report at a time, the next one a minute later, ten in an hour, at most 4 MB from each game, and only passes the parts on. It keeps none.
- **Where craft are hidden** (`AgencyHideCraft`) the logs would tell rivals about them. There the parts of the others stay on the server, in `Reports`, which
  keeps the last ten. The same for `/report` and the button on the website.

## Messages (own channel, reliable)

| Message | From | What |
|---|---|---|
| Begin | Asker | What went wrong |
| Refused | Server | One is being made, or one was made a moment ago: seconds to wait |
| Request | Server, to all | Number of the report, who asks, the server's clock, whether chat is left out, whose parts will come |
| Part | Game to server, server to asker | Whose, number, count and up to 4 KB of the zip; or: does not share, is gone |
| Stored | Server, to the asker | The file on the server, where craft are hidden |
| Chat | Game, when it connects and when the choice changes | Whether chat may be in reports |

A game sends 80 KB/s from a thread of its own, so 1 MB takes 13 s. It answers without the main loop: a game that hangs still sends its log after 10 s, and
says for how long it has been standing still. The receiver waits until all parts are there, at most 30 s for the next piece of a player and 3 minutes in all.
Then the zip is written with what came, and says whose part is missing and why. It holds the parts as they came: no game or server unpacks what another one
sent.

## Clocks

Logs have the time of each computer. The request carries the server's clock; a game subtracts its own and half the ping, and writes the difference into its part.
`tools/report.py` puts all logs on the server's time with it.

## A player who joins later, or has no such mod

Who joins while a report is made is not asked. All have the same build, so everybody knows the messages. Without a server the report has only the own part.

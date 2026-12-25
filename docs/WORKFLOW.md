# Workflow

How we work on this fork. It replaces OpenSpec and is based on what cost time in CMS21-Together.

## What CMS21-Together showed

- The kept runs hold 752 scenario runs of 90 scenarios, with a game open for at least 16 hours. 87 runs failed: some
  on purpose, to prove a test against the old code, but flaky tests come up on 26 lines of its status log.
- 267 of about 850 commits were documentation, against 166 features. The OpenSpec folder reached 21,600 lines, and no
  spec was ever archived into the living specs: they were written once, then the code moved on.
- What paid off: planning before code, one roadmap, open questions with a default, a review by a fresh agent, and a
  test that fails on the old code.

## Planning

| Keep | Drop |
|---|---|
| `docs/ROADMAP.md`: goal, milestones, done criteria | Proposal, spec, design and task files for every change |
| `docs/QUESTIONS.md`: open questions, each with a default | Requirement and scenario wording, `openspec validate` |
| `docs/STATUS.md`: a few lines per session: what changed, what is unproven | Long run logs in STATUS |
| A design note, at most one page, in `docs/design/` | Separate review files: review findings go into the note or a fix |

A design note is needed only when a change adds or changes a network message, saved server data, or who owns something
(vessel, kerbal, clock). It answers five questions: what the player sees, who decides, which messages, what a player who
joins later receives, and what happens when the other player lacks an optional mod. A fresh agent reviews the note
before the code. Everything else goes straight to a test and code.

## Tests: cheapest level first

| Level | What runs | Time | When |
|---|---|---|---|
| 1 | `Scripts/check.sh --fast`: client build and unit tests | under a minute | After every change |
| 2 | `Scripts/check.sh`: also a real server with bot clients | about 45 s | Before every commit |
| 3 | `gametest.py run ...`: two KSP instances without graphics, on Linux or Windows | about 1.5 min to connect, then under a minute per scenario | After a change in the client, only the scenarios that cover it |
| 4 | The same on the PC with graphics and the mod set | minutes | Anything that must be seen, before a playtest or release |

Level 3 is `python3 tools/gametest/gametest.py run connect eva` (see the top of that file), after `Scripts/setup-game.sh`
on Linux. Add `--mods FreeIva,ModuleManager` for scenarios that need mods, or `--mods all` for those of the players (`mods.py` fetches what is missing).

Speed: the scenarios `speed_*` print what a frame costs each player, how much garbage it makes, the traffic and the work of the server, then the same for each
part of LMP. Only compare numbers from one run on one machine. `garbage` lists what KSP and the mods make. `tools/serverload` lets bots play on a server
with many vessels for as long as you like.

Rules that keep it fast:

- Logic goes into `LmpCommon` or `Server` without KSP types, so levels 1 and 2 can prove it. Code in `LmpClient` only
  reads from and writes to the game.
- A scenario never restarts the game. It resets the state and goes on with the next one.
- The other player can be a bot when the test only needs its messages. That halves the memory and load time.
- A bug found at level 3 or 4 gets a test at level 1 or 2 when the cause can be shown there.
- Only scenarios that cover the changed code run. There is no full regression after every merge.
- A flaky test is a bug: find the cause or delete the test. Never rerun until green.
- One long soak run before a release, none in between.

## Where work runs

| Cloud session | The PC |
|---|---|
| Everything on levels 1 to 3, and screenshots | Level 4: how it looks in motion, frame rate |

KSP runs in the cloud in Wine without graphics, with files from a private repository. The harness reads positions,
animation states, crew and locks from the game.

With `--screenshots B` the CPU draws the screenshots that a scenario takes of player B, and nothing in between, so the game
keeps its speed. Look at the pictures: they end up in the run folder. Let only one instance draw: two of them need more
than 8 GB. Drawing every frame gives one image every seven seconds in flight, so smooth motion can only be judged on
the PC.

## Git

- `main` is our branch. `master` follows duzos/LunaMP-Agencies and is left alone.
- One branch per change, merged into `main` when level 2 passes, and level 3 for client changes. Push after every commit, since a cloud machine can
  disappear.
- Conventional commits (`feat`, `fix`, `test`, `docs`, `chore`). No links to Claude sessions in commits or pull requests.
- What a player reads is in `LmpClient/Localization/Structures`, in English, and in `XML/Danish`. `LocalizationTest` fails when a text has no Danish.
- No comments in code unless a specific token makes a reader ask why. Tests say what they test and why.
- Nothing is released without a request.

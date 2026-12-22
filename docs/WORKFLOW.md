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
| 3 | One KSP that stays open; the other players are bots | minutes | A batch from `docs/GAME-TESTS.md` |
| 4 | Two KSP instances | slow | Before a playtest or release, and for what a bot cannot show |

Rules that keep it fast:

- Logic goes into `LmpCommon` or `Server` without KSP types, so levels 1 and 2 can prove it. Code in `LmpClient` only
  reads from and writes to the game.
- A scenario never restarts the game. It resets the state and goes on with the next one.
- The other player is a bot with a script or a recorded message stream, not a second game.
- A bug found at level 3 or 4 gets a test at level 1 or 2 when the cause can be shown there.
- Only scenarios that cover the changed code run. There is no full regression after every merge.
- A flaky test is a bug: find the cause or delete the test. Never rerun until green.
- One long soak run before a release, none in between.

Level 3 and 4 are not built yet.

## Where work runs

| Cloud session (the PC is off) | The PC |
|---|---|
| Server, shared logic, client code, levels 1 and 2, design notes, reviews | Levels 3 and 4, anything visible in the game |

KSP itself does not run in the cloud. The client compiles there against KSPModdingLibs' stripped DLLs, which hold no
game code. Client behavior that only the game can show is never reported as working: it goes on the list in
`docs/GAME-TESTS.md`.

To keep that list short, prefer work that levels 1 and 2 can prove, and do not build a second client feature on top of
one that has not been seen in the game.

## Git

- `main` is our branch. `master` follows duzos/LunaMP-Agencies and is left alone.
- One branch per change, merged into `main` when level 2 passes. Push after every commit, since a cloud machine can
  disappear.
- Conventional commits (`feat`, `fix`, `test`, `docs`, `chore`). No links to Claude sessions in commits or pull requests.
- No comments in code unless a specific token makes a reader ask why. Tests say what they test and why.
- Nothing is released without a request.

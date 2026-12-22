# Instructions for a cloud session

Continue the development of this repository on your own. Our work lives on `main`; `master` follows
duzos/LunaMP-Agencies and stays untouched.

## Start

1. Read `WORKFLOW.md`, `ROADMAP.md`, `QUESTIONS.md`, `STATUS.md` and `GAME-TESTS.md` in this folder. Follow
   WORKFLOW.md.
2. Run `bash Scripts/setup-dev.sh`, then `bash Scripts/check.sh`. As root the setup installs the .NET SDK with apt; that
   path has only been simulated, so fix the script if it fails. Expected on a fresh start: the client builds, and all
   four test projects pass.

## Work

Take the points under "Order for cloud work" in ROADMAP.md from the top, skipping what STATUS.md says is done:

1. Merge `lmp/master` (add https://github.com/LunaMultiplayer/LunaMultiplayer.git as remote `lmp`) into a branch, resolve
   conflicts, and merge into `main` when `Scripts/check.sh` passes.
2. Shared clock: a design note reviewed by a fresh subagent, then the rules in `LmpCommon` with unit tests, the server
   with bot tests in `HeadlessTest`, and the client code last. The existing subspace mode keeps working as a server
   setting.
3. Kerbal on EVA, then who is where inside a vessel: message, state, server relay, late join, bot tests. No FreeIva code
   yet.
4. Bots that can play the other player for test level 3.

## Rules

- KSP cannot run here. Never report client behavior as working in the game. Put what only the game can show in
  GAME-TESTS.md, and do not build a second client feature on top of an unseen one.
- One branch per change, merged into `main` when `Scripts/check.sh` passes. Push after every commit, to these branches
  and not only to a `claude/` branch.
- When something is unclear, add it to QUESTIONS.md with a default and go on with the default. Do not wait.
- No pull requests or messages to other repositories, no releases, no changes to repository settings. This repository
  is public: no personal names or private details in it.
- Subagents are fine for reviews and independent parts. Prefer the cheapest way that works.
- Update STATUS.md with a few lines before stopping: what is proven, what is not, and what comes next.
- Write to the user in Danish: short main clauses, plain words, technical terms in English. Code and docs are in English.

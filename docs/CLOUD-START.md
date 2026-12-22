# Instructions for a cloud session

Continue the development of this repository on your own. Our work lives on `main`; `master` follows
duzos/LunaMP-Agencies and stays untouched.

## Start

1. Read `WORKFLOW.md`, `ROADMAP.md`, `QUESTIONS.md`, `STATUS.md` and `GAME-TESTS.md` in this folder. Follow
   WORKFLOW.md.
2. Run `bash Scripts/setup-dev.sh`, then `bash Scripts/check.sh`. All test projects should pass.
3. Run `bash Scripts/setup-game.sh <clone of ksp-test-files>`, then
   `python3 tools/gametest/gametest.py run connect eva freeiva --mods FreeIva,ModuleManager`. The private repository
   `ksp-test-files` holds the game. It should be attached to the session; look for its clone next to this one.
   If it is not there or cannot be cloned, tell the user in one line, go on with test levels 1 and 2, and add what the
   game must prove to STATUS.md.

   ModuleManager, FreeIva, Waterfall, StockWaterfallEffects, B9PartSwitch, Firefly and FireflyAPI are in its `mods` folder.

The setup was tried on a clean Ubuntu 24.04, not yet in a real cloud session. Fix the scripts if they fail here.

## Work

Take the points under "Order for cloud work" in ROADMAP.md from the top, skipping what STATUS.md says is done. The remote
`lmp` is https://github.com/LunaMultiplayer/LunaMultiplayer.git. The existing subspace warp mode keeps working as a server
setting.

## Rules

- Never report something as working in the game unless a scenario in `tools/gametest` showed it. What only graphics can
  show goes on the list in GAME-TESTS.md.
- The game files stay in the private repository. Never commit them, screenshots with paths, or run logs to this one.
- One branch per change, merged into `main` when `Scripts/check.sh` and the scenarios for the change pass. Push after every commit, to these branches
  and not only to a `claude/` branch.
- When something is unclear, add it to QUESTIONS.md with a default and go on with the default. Do not wait.
- No pull requests or messages to other repositories, no releases, no changes to repository settings. This repository
  is public: no personal names or private details in it.
- Subagents are fine for reviews and independent parts. Prefer the cheapest way that works.
- Update STATUS.md with a few lines before stopping: what is proven, what is not, and what comes next.
- Write to the user in Danish: short main clauses, plain words, technical terms in English. Code and docs are in English.

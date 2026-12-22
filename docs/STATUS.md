# Status

Newest first. One entry per work session.

## 2026-12-22 — project setup (`chore/project-setup`)

- Forked duzos/LunaMP-Agencies at `a1ed6de5`. Remotes: `upstream` (duzos), `lmp` (LunaMultiplayer, 16 commits ahead of
  the fork point; not merged yet).
- Server and all test projects build. Baseline on the unchanged code: ServerTest 455, LmpCommonTest 444,
  LmpMasterServerTest 1, HeadlessTest 15, all passed.
- `Scripts/setup-dev.sh` prepares a Linux machine without KSP, `Scripts/check.sh` builds the client and runs all tests
  (about 45 s). Tried on Ubuntu 24.04 in WSL. The `apt` path for the SDK, used when the script runs as root, is not
  tried yet.
- `HeadlessTest` failed once, in the first parallel run on Linux; the log was lost. It passed in the six runs after
  that, five of them parallel. Unexplained. `check.sh` now keeps its logs in `TestResults/check`.
- OpenSpec is dropped, see WORKFLOW.md.
- KSP is not installed on the PC yet, so nothing has been tried in the game.

# Status

Newest first. One entry per work session.

## 2026-12-22 — project setup (`chore/project-setup`)

- Forked duzos/LunaMP-Agencies at `a1ed6de5`. Remotes: `upstream` (duzos), `lmp` (LunaMultiplayer, 16 commits ahead of
  the fork point; not merged yet).
- Server and all test projects build. Baseline on the unchanged code: ServerTest 455, LmpCommonTest 444,
  LmpMasterServerTest 1, HeadlessTest 15, all passed.
- OpenSpec 1.14, roadmap and questions added.
- Blocked: KSP is not installed yet. Steam runs as administrator, so its install dialog needs a click from the user.
- Next: copy KSP's DLLs to `External/KSPLibraries`, build the client, test installs, harness, `connect`.

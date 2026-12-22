# Tests that need the game

Work waiting for a machine with KSP. Each entry says what to do and what must be seen. Delete an entry when it has
passed, and note the result in STATUS.md.

1. **Client build with KSP's own DLLs.** `Scripts/Prepare-KspRuntime.ps1`, then a normal build. The plugin loads and the
   LMP window appears in the main menu.
2. **Connect.** The game joins a local server. A second player joins, and both see each other in the player list.
3. **Remote kerbal on EVA.** Does another player's walking kerbal slide, or does it animate? Decides the size of M3.
4. **FreeIva as spectator.** With FreeIva installed, can the second player aboard a vessel leave the seat while LMP
   treats that player as a spectator? Decides the design of M4.

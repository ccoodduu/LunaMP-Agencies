# Two players build one craft

Several players in the VAB, or in the SPH, work on the same craft. Each one adds, moves and removes parts, and everybody sees the result.

## How

KSP saves the whole craft after every change, and its undo swaps the whole craft, also while the player holds a part. We use exactly that. Our game
saves the craft half a second after a change and sends it when it differs. A received craft is loaded like a redo, at most every 2 seconds and only
the newest. KSP destroys the old craft first, so we check the new one before: all parts known, one root, nothing missing, every value readable. If
KSP fails all the same, the player gets the own craft back and builds alone.

Each accepted craft has a number, and a change names the number it was made on. If somebody else was faster, the server does not take it. The
player's game merges and sends again. The merge works on the text of the craft in `LmpCommon`, without KSP:

- Parts that both placed stay. A part that one of them removed is gone, with what hangs on it.
- Parent, node and place of a part are one value; the later player's counts. A part goes along when somebody moves what it hangs on.
- A part and its symmetry counterparts are one unit: KSP deletes the others when a player picks up one, and makes new ones.
- A node takes one part. The later one goes back into its owner's hand, and so does a new part whose parent is gone.
- If both changed the stages, all stages come from the later player. New parts keep their own.
- What our game saves goes into the text of the others as a difference. So a mod's settings stay when a player without that mod builds along.

## The five questions

- **What the player sees.** In the editor the status window has the button *Build together*. The others read "Ann builds Mun Lander in the VAB" and
  can join from the same kind of editor. Their own craft is first saved under a new name. Everybody reads who takes part and who holds how many
  parts. Undo takes back only one's own last change, never a part that is in the hand; there is no redo meanwhile. *New*, *Load*, the other editor,
  throwing the root away and launching end the own participation and nobody else's: the others keep the craft. Whoever launches chooses
  the crew and pays.
- **Who decides.** The server gives the numbers, so there is one order, and refuses a damaged craft. In career and science only members of one agency
  build together, because they share the unlocked parts; in sandbox everybody may join. The craft stays as long as one player is there.
- **Messages.** A new group `Editor`, all reliable and in order. To the server: `Open`, `Join`, `Leave`, `Craft` (the number it is based on, the
  compressed craft, the parts in the hand) and `Hand` (only the parts in the hand). To the clients: `List` (all crafts one may join, when it changes),
  `Craft` (number, author, craft; the author gets it too, as the receipt) and `Leave`. The craft goes only to those who take part.
- **A player who joins later** gets the list with the settings, and the current craft when joining. Nothing is saved on the server: when the
  last one leaves, the craft is what each saved in KSP. When a player goes with parts of the craft in the hand, also by a crash, the server
  puts them back where they were. The others read which of them have no place any longer.
- **A player who lacks a mod** with a part of the craft cannot load it, does not take part any longer, and reads which part it is.

## Limits

- Every load stands the game still like KSP's undo, half a second with 126 parts. It closes an open part menu and takes a tool off the part. It
  waits while the player drags, launches or is in another tab of the editor.
- When two players choose a new root at the same moment, the later choice counts for nothing. New parts come back into the hand.
- When players move the same pair again and again at the same moment, and one of them misses several versions, a copy of the pair can stay.
- KSP numbers a new part by its place in memory, which two games can share. While building together new parts get a random number.
- Subassemblies, loose parts, the open tab and the camera stay with each player.
- If a launch is broken off, for example because the pad is not clear, the player still takes part.

Later: the ghost of a held part, redo, and taking back the work of others.

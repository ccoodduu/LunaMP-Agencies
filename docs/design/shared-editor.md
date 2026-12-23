# Two players build one craft

Several players in the VAB, or in the SPH, work on the same craft. Each one adds, moves and removes parts, and everybody sees the result.

## How

KSP saves the whole craft after every change, for its undo, and undo swaps the whole craft, also while the player holds a part. We use
exactly that: a change sends the saved craft, and a received one goes into KSP's undo list and is loaded from there. A part that somebody
picked up is no longer in the craft until it is placed, so it belongs to its holder and is never in two hands.

Each accepted craft has a number. A player sends the change together with the number it was made on. If somebody else was faster, the server does
not take it. The player's game then merges by part: what I changed since the last common craft goes on top of the new one, and is sent again.
So two parts placed at the same moment both stay. Only when both changed the same value of the same part, the later one wins; a part that one
of them removed is gone. The merge works on the text of the craft, in `LmpCommon` and without KSP.

At most one change is under way per player, so a slow connection skips states in between and always ends with the last one.

## The five questions

- **What the player sees.** In the editor the status window has the button *Build together*. The others see "Ann builds *Mun Lander* in the
  VAB" and can join while they are in the same kind of editor. Their own craft is saved first. Everybody sees who is there; the part that
  somebody holds is a ghost with that player's name. Undo takes back the last change of the common craft, whoever made it. *New*, *Load*, the
  other editor, leaving and launching end the own participation and nobody else's: the others keep the craft and read who launched it. Two who
  both launch have two craft, as if each had saved the file. The crew is chosen by whoever launches, who also pays.
- **Who decides.** The server gives the numbers, so there is one order. In career and science only members of one agency build together, because
  they share the unlocked parts; in sandbox everybody may join. The craft stays as long as one player is there, also when the first one leaves.
- **Messages.** A new group `Editor`. To the server: `Open`, `Join`, `Leave`, `Craft` (number it is based on, compressed craft) and `Hand` (part and
  place, a few times a second, unreliable). To the clients: `Sessions` (the whole list when it changes), `Craft` (number, author, craft; the author
  gets it too, as the receipt) and `Hand`. The craft goes only to those who take part. The server checks the size, and that the sender takes part.
- **A player who joins later** gets the list with the settings, and the current craft when joining. Nothing is saved on the server: when the
  last one leaves, the craft is what each saved in KSP.
- **A player who lacks a mod** cannot load a craft with its parts. The game checks before it loads: it does not join, or leaves, and names the
  part. The others go on.

## Limits

- Every change loads the whole craft for the others, which takes about as long as KSP's undo. It closes an open part menu, and waits while the
  player drags with the mouse.
- Part ids: KSP numbers a new part by its place in memory, which two games can share. While building together new parts get a random number.
- Subassemblies, the action group and crew tabs and the camera stay with each player. Changed action groups travel with the craft.

## Order of work

1. Adding, moving and removing parts, with the merge. 2. Joining from the window, leaving and launching. 3. The ghost of a held part.

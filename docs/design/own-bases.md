# Bases away from the space center

Groups that play side by side can live in different places on Kerbin. The buildings come from the mod Kerbal Konstructs (KK), which every player
may install or not. How to use it: [Bases.md](../../Documentation/Bases.md).

## Where the bases come from

Five ready bases are config files in `GameData/LunaMultiplayer/Bases`. They only name KSP's own models (launch pad, runway, hangar, tanks) and do
nothing without KK. Nothing of KK is in our packages: its models may not be passed on in a pack. A base from another pack works the same when
everybody has the pack. The server knows no list of bases, as with the [launch sites](launch-site-claims.md).

## Who owns a base

`AgencyOwnBases`, off by default and in no preset. The sites of KSP and Making History belong to everybody. An agency without a base owns the
first free one it launches from, with all its sites: `Sunrise LaunchPad` and `Sunrise Runway` are one base because their names only differ in the
kind of site. A free base is open to everybody. The server stores the claim in `AgencyLaunchSites.json`, as before. A solo player takes it along
into a new agency, and it ends with the last member.

## The five questions

- **What the player sees.** The bases are in KSP's list of launch sites in the editor. The agency window lists them with their owners. Who picks the
  base of another agency reads whose it is.
- **Who decides.** The server gives the base to the agency whose craft arrives first in the state `PRELAUNCH`. The client decides whether a launch may
  start. No protection against cheating.
- **Messages.** No new one. One flag at the end of the settings message, written only when it is on.
- **A player who joins later** gets the owners with the handshake, as before. KK's own scenario is no longer sent: it holds which site a player used
  last and which bases were paid for, and the last writer won. On a server every base is open and costs nothing.
- **A player without the mod** joins and plays. The ground of a base is missing in that game, so a craft on it would fall as soon as the game moves it,
  and everybody would see that. So that game leaves alone what stands on a base it does not have: no control, no update lock, and
  the craft stays on rails. The player reads why. A craft that this player left there on the bare ground is put on the base when a game with the
  base loads it. Where such a game is near already, the craft stays on rails until it is loaded again: moving it at once threw it into the
  air in some of the runs. `/requiremods` makes KK a rule.

## What KK changes in KSP, and we change back

- It writes its own search for craft on a launch site over KSP's, and over our patch. A launch then recovered the craft of other players on the
  pad, and everything of the own agency within 100 m. The same patch is on KK's search now. At a base only what stands within 30 m of the
  starting point is in the way. At the space center the name counts, as in KSP, but not for a craft far away (KSP only compares names).
- A recovery paid back everything at any distance, as soon as a base was nearer than the space center. Now only within 2.5 km of one.
- Its launch sites were not in the safety bubble. Without both fixes a launch from a base where another player's craft stands fails: the player ends up
  without a craft of their own (`kk_pad_in_use` on `main` before this).
- A base has no limits for size and mass. In a career it carries as much as the launch pad and runway of the space center.
- Its buildings do not break, as nobody could repair them there.
- KSP took a craft on the runway of a base for one at the space center. The next launch from there would have recovered it, and `/nukeksc` removed it.

## Not covered

- A base that somebody changes in KK's editor is saved in the files of that player only. Passing files on between the games is more than this needs; the
  guide says to copy them. A craft that stood on the changed base comes down in one piece on the base of the others when their game loads it again (`kk_edited`).
- KK's hangars, shops and staff. Their state is in KK's scenario, which is not shared.

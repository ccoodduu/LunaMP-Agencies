# Funds, science and reputation of an agency

Everybody in an agency spends from one account. Random play found in its first step that two players who launch at the same time pay for one
rocket only.

## What was wrong

A game that spent something sent its new total, and the server and all others took that total. When two games spend at the same time, each
starts from a total without the price of the other one, and the last message wins: one price is lost. A flight loads for seconds, and until then
a game does not apply what it hears. So "at the same time" is easily ten seconds: A paid 20,878 funds and B 6,894, the server kept only
the first one, and A's game showed a third number until the next change. A reward was lost in the same way.

Agencies that trade or pay for designs have another account (`AgencyEconomyStore`), which counts changes already. They were not affected.

## The five questions

- **What the player sees.** Every price and every reward counts, and all members see the same number. The own purchase shows at once, as before.
- **Who decides.** The server. It adds each change to the total of the agency. Without `AllowNegativeCurrency` it stops at zero.
- **Messages.** No new one, but `FundsUpdate`, `ScienceUpdate` and `ReputationUpdate` have two more fields. A game sends its *change*. The server answers
  every member, also the one who sent it, with the total and with how many changes of this member are in it. A game shows the total of the server plus its
  own changes that are not in it yet (`SharedTotal` in `LmpCommon`). So nothing depends on the order in which messages cross, and a wrong number cannot stay.
- **A player who joins later** gets the total as now, with zero own changes in it.
- **Optional mods.** Not involved. A mod that adds funds in KSP's way is counted like KSP itself.

KSP reads its three values from the saved game in every scene, and that save can be older than the last message. LMP puts the
right value there when KSP has read it. Otherwise the price of a rocket would be taken from an old total.

## Saved data

Nothing new. `/setfunds` and `/setscience` change every agency now, because a game no longer accepts a total that its agency does not have.

## What stays

What two members do within the time of a ping counts twice, because each game is right when it does it: a milestone is paid to both
([milestones](agency-milestones.md)), and two members who research the same technology or upgrade the same building both pay. Before, one of the two
changes was often lost again by accident.

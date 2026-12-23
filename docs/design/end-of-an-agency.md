# When an agency ends

An agency ends when its only player goes to another one, or when an admin deletes it (`/deleteagency`, admin window). Tests in the game
showed three gaps.

- The players of a deleted agency stayed connected. Their game went on with the old career, while the server had already given them a
  new one.
- The kerbals of a deleted agency were deleted too, also those in its craft. A game empties the seat of a kerbal it does not know, so
  the crews vanished.
- When a player joined a group, the others did not learn that the crew of the player's craft belongs to them now, and could not use
  these kerbals until they connected again.

## What goes where

| | Player joins a group | Admin deletes the agency |
|---|---|---|
| Craft | to the group | without an owner; any agency can claim them, as before |
| Kerbals in any craft, also in one of another agency | to the group, and its players learn it at once | to the new own agency of the former owner |
| Other kerbals, funds, science, contracts | gone | gone |
| Launch sites | free | free |

Why the former owner gets the crew: craft without an owner need a crew that is in some roster, and one player who can use the
kerbals after a recovery is better than nobody. If nobody was left in the agency, the crew is lost as before.

## The five questions

- **What the player sees.** "'Red' was dissolved. Reconnecting to your own agency", like every other change of the agency.
- **Who decides.** The server. Names of new kerbals now also avoid everybody who sits in a craft.
- **Messages.** No new ones. The server sends the kerbals and ends the connection as it does for other changes.
- **A player who joins later** gets the rosters as they are on the server.
- **A player without a mod** is not affected.

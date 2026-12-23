# No vessel is lost when a connection ends during a coupling

Without vessels that belong to agencies, a player who docks, grabs something with a claw or sits down in a seat first tells that two
vessels are one, and sends the merged vessel after that. The server deleted the smaller vessel at once. When the connection ended in
between, that vessel or kerbal was gone.

**What does the player see?** Nothing new, unless the connection ends at that moment. Then both vessels are separate again for everybody.

**Who decides?** The server. It keeps the smaller vessel until some vessel with the coupled part arrives. When the player is gone for 3 s
without it (or has not sent it for a minute), the coupling did not happen.

**Which messages?** No new ones. Everybody hears of the coupling at once, as before, and of the removal when the merged vessel is there.
If it never comes, everybody gets both vessels (`VesselProto` with a forced reload).

**What does a player who joins later receive?** The vessels of the server: both until the merged one is there. Nothing else is saved, so after
a crash of the server they are also both there.

**And when another player lacks an optional mod?** That changes nothing here.

## A version without the docked vessel

For a second or so after a docking the other games do not know of it, and send the vessel without the new part. A second player may even
dock to it at that moment. Stored as it is, that version would remove the first docked vessel with its crew. So for 10 s after a merged
vessel came, with and without agencies, the server refuses a version that has none of the docked parts, unless something undocked or broke
off since. That player gets the server's version, and the own vessel if it docked too. The pilot's game docks both and sends the result. If
it does not within 3 s, the second docking did not happen.

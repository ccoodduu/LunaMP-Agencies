# A rover that stands ready at the space center

**What the player sees.** On foot at the space center (the launch pad is less than 5 km away) LMP's status window has a button
*Rover*. It puts KSP's own *Prospector Rover* on the ground 8 m in front of the kerbal. It has two seats, so a friend can come along
(an agency that owns its craft alone has to add the agency of the friend as a co-owner first, as always).
Every player has at most one: the button brings a new one and then takes the old one away. While somebody uses the old one, the button
only says so. When the player is back at the space center and nobody uses the rover, it goes away by itself. Who goes to another agency
leaves the rover behind and can get a new one. When all go back to an earlier universe, the rovers of that moment
stay, although the games pass through the space center on the way.

It never appears inside the safety bubble of the server around the launch pad and the runway. The other games do not load a craft there,
so nobody else would see it, or who sits in it. The button then says that this is too close.

*Uses* means: a kerbal sits on it, or another player controls it.

**Who decides.** The client of the player who pressed the button, as for *Walk around*. The rover is an ordinary vessel of the
agency of this player, with the usual locks. The client remembers its id in the settings file, so the limit also holds after a crash.

**What it costs.** What it costs in the editor. The price is taken when the rover comes, and it is refused when the agency cannot pay.
It goes away by KSP's own recovery, which gives the money back (KSP keeps some percent when it stands far from the pad). So the button
is no source of money, also when a player recovers the rover by hand. Where agencies pay for their designs (`AgencyTooling`) the
button is off: there a craft has to go through the editor, and a free one would be a way around it.

**What has to be researched.** Nothing, although its parts are not from the start of the tech tree. It is there to drive around from the
first minute. An engineer can take parts off it in KSP's construction mode. That is accepted, because the agency has paid for them.

**Which messages.** None are new. The rover is sent like a launched vessel and removed like a recovered one.

**What a player who joins later receives.** The rover, like every vessel.

**Optional mods.** The craft file belongs to KSP. If it is missing, or a mod removed one of its parts, the button says so.

Not chosen: rovers that the server puts out and takes back. The server would need a craft file, positions for every planet pack, and
rules about whose they are. Also not chosen: a choice of craft. The editor is the place for that.

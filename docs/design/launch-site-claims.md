# Launch sites without an admin (M5)

The presets do not use this rule any more. Rockets need the launch pad and planes the runway, so dividing the two among the groups
made no sense. In `bases` and `rivals` everybody uses all sites (scenario `pad_in_use`). The rule stays for who wants it.

With `AgencyLaunchSitesPerAgency` an agency without a site could not launch, and an admin had to assign each site. To
be playable from the first start, `AgencyClaimLaunchSites` adds a rule.

## The rule

A site that nobody owns is open to everybody. An agency without a site owns the first free one it launches from.

Why this one: the server does not know which sites the players have. That depends on the DLC and mods: without DLC there are only
`LaunchPad` and `Runway`, Making History adds three. A list in the settings would hand out sites that a player does not have,
or run out. The site a player launches from exists for certain, and the player chose it. It also works for Kerbal Konstructs,
and an agency that nobody plays (each new player starts with one) does not block a site.

When `LaunchPad` and `Runway` both have an owner, an agency without a site may use both as a guest. Without this a third
group without DLC could not play at all. As soon as the guest launches from a free site, that is its own and the visit is over.

## The five questions

- **What the player sees.** The launch pad works. After the launch the *Mine* tab of the agency window lists the site. A click on
  another agency's site says who owns it and from where the own agency launches.
- **Who decides.** The server gives the site to the first agency whose craft arrives in the state `PRELAUNCH` with that
  `launchedFrom`. The client decides whether a launch may start, as before; this is no protection against cheating.
- **Messages.** One new flag at the end of the settings message. The assignments travel as before (`AgencySyncAll`).
- **A player who joins later** gets the assignments with the handshake, as before.
- **A player without a mod** cannot use that mod's sites, and the server never gives them one.

Two agencies that launch from the same free site at the same moment: the craft that arrives first gets it, the other one
flies on and its agency still has the first claim open.

An admin can still assign, move and unassign every site. When an agency is dissolved, its sites are free again.

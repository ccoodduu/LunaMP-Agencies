# Presets for the host

A preset sets everything about agencies at once. An agency is a group of players with one career: funds, science, contracts,
kerbals and craft.

| Preset | For |
|---|---|
| `sharedbase` | Everybody plays one career together. Each new player joins the same agency. |
| `bases` | Friendly neighbours. Each agency has its own funds, science, contracts, milestones and kerbals. They can trade, use the same launch sites, see each other's craft and use each other's relays. Only the owner flies a craft. |
| `rivals` | As `bases`, but every agency can do each experiment itself, relays need an agreement of both sides, and foreign craft are hidden until your antennas detect them. |

## Use

Start the server once with `--preset bases`, or type `/preset bases` in its window and restart it. `/preset` alone lists the
presets. The server prints every setting it changed in `Config/GeneralSettings.xml`. That file stays the truth: change what you
like afterwards, but do not start with `--preset` again, or it is overwritten. Name, passwords, ports, difficulty,
tooling and everything else stay as they are. All presets use the career mode.

## One shared base

The agency is called *Shared Base*. The first player is its owner and can rename it in the agency window; new players still end up
in it. To choose the name yourself, set `AgencyForNewPlayers` before the first start.

Players who already have an agency keep it. `/preset sharedbase` prints the commands that move them. A player's own agency
then ends: its craft go to the new agency, its funds and science are gone.

## Separate bases

- **Groups.** Every new player starts with an agency of their own. For a group, one player creates an agency in the agency
  window, the others ask to join, and the owner accepts. Everybody reconnects once and brings the craft already launched, with
  their crews. The funds, science and contracts of a player's own agency are gone. Who leaves the group starts from
  scratch; the craft stay with the group.
- **The end of a group.** `/deleteagency "Name" --force` or the admin window. Everybody reconnects with an agency of their own. The
  craft have no owner until somebody claims them in the agency window; their crews belong to the former owner of the group.
- **Buildings.** There is one space center. A building that one agency upgrades is upgraded for everybody, and that agency pays.
- **Launch sites.** Everybody uses the launch pad and the runway. A craft of another agency that stands there is in nobody's way and
  stays there. Whoever wants a site for each agency sets `AgencyLaunchSitesPerAgency` and `AgencyClaimLaunchSites` to `true`
  after the preset; see [launch sites](https://github.com/ccoodduu/LunaMP-Agencies/blob/main/Documentation/AgencyLaunchSites.md).
- **A place of its own.** With the mod Kerbal Konstructs a group can live at a base away from the space center, and the launch pad and the runway stay open to
  everybody. See [bases](https://github.com/ccoodduu/LunaMP-Agencies/blob/main/Documentation/Bases.md).
- **From the shared base to separate bases.** Apply `bases` and restart. The players stay in the shared agency until they create
  or join another one; the shared agency keeps its funds, craft and kerbals, a new one starts from scratch with four kerbals.

You can go from one preset to another and back. Funds, craft and kerbals stay.

More about launch sites, craft ownership, trade, relays and hidden craft:
<https://github.com/ccoodduu/LunaMP-Agencies/tree/main/Documentation>

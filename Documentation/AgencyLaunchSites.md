# Agency launch sites

Enable this setting inside the server data directory's `Config/GeneralSettings.xml`, then restart:

```xml
<AgencyLaunchSitesPerAgency>true</AgencyLaunchSitesPerAgency>
```

It defaults to `false`. Add the key to an existing configuration without replacing the other settings. Assignments are retained while enforcement is off, so admins can prepare them first.

Each site belongs to one agency. Assigning it elsewhere moves ownership immediately. **An agency with no sites cannot launch.** `LaunchPad` and `Runway` require assignments too; there is no KSC fallback. Existing stock difficulty, discovery and DLC requirements still apply.

## Without an admin

With `<AgencyClaimLaunchSites>true</AgencyClaimLaunchSites>` as well, a site that nobody owns is open to everybody, and an agency without a site owns the first free one it launches from. When `LaunchPad` and `Runway` both have an owner, an agency without a site may use them as a guest. No [preset](Presets.md) uses this: they leave all sites open to everybody. Reasons: [design note](../docs/design/launch-site-claims.md).

## Admin controls

Open the admin window's **Launch sites** tab and enter the admin password. Select an agency, search the site list, then assign a site. Moving or unassigning a site asks for confirmation and warns when its former owner would have no sites left. The list shows authoritative server ownership; a button click does not change ownership locally.

The catalog contains the stock, Making History and Kerbal Konstructs sites loaded in the admin's client. Refresh it after the space centre loads. Saved assignments for sites that are not installed locally remain visible and can be unassigned. Use the exact site identifier displayed by the client. The server does not have a catalog of installed mod sites.

Console equivalents:

```text
assignlaunchsite "Kerbin Dynamics" "LaunchPad"
assignlaunchsite "Kerbin Dynamics" "A Modded Site With Spaces"
unassignlaunchsite "Kerbin Dynamics" "LaunchPad"
listlaunchsites
listlaunchsites "Kerbin Dynamics"
```

Agencies can be identified by name, full ID, or an unambiguous ID prefix. Quote names and site IDs containing spaces. Unassigning requires the specified agency to remain the owner, protecting against stale commands. Remote admin actions require the configured server admin password.

Assignments are stored in `Universe/AgencyLaunchSites.json`. Changes are saved before being announced as successful. Startup and assignment changes warn about agencies without launch access. The agency window's **Mine** tab shows that agency's allowed sites.

## Bases of Kerbal Konstructs

`<AgencyOwnBases>true</AgencyOwnBases>` is for groups that live away from the space center. It takes the place of the two settings above: `LaunchPad`, `Runway`
and the other sites of KSP and Making History are open to everybody, and an agency without a base owns the first free one it launches from, with all its
sites. The commands above still assign and unassign single sites. The guide for players is [Bases.md](Bases.md), the reasons are in the [design note](../docs/design/own-bases.md).

On a server every KK site is open and free, whatever these settings say, because KK keeps its paid opening in the save of each player. Its buttons for that are
replaced by a notice. A site that an assignment forbids counts as closed. The other facilities of KK are unchanged, but their state is not
shared or kept: do not store craft in its hangars.

With this setting or with claims a solo player who founds an agency, or joins one that owns no site, brings the own sites along. An agency without members owns none.

KK support is attached when KK is there. With a version whose methods differ, a line in `KSP.log` says so, and launches from its sites are blocked while
assignments are on.

## Verification and diagnostics

Use updated clients with the updated server. Enforcement is client-side, as intended; this is not an anti-cheat boundary. Older clients may ignore the new settings and assignments.

Automated tests cover assignment policy, persistence, command parsing, admin authentication, network sync, protocol compatibility and the KK purchase-pattern matcher. Installed KSP/KK assemblies and pinned KK source were inspected to verify hook targets. These checks do not prove rendered UI.

The game test `own_sites` shows in two real games that the first launch claims `LaunchPad` and `Runway`, and that the other agency is refused there. The tests `kk_*` run with KK 1.12.3.0. Making History remains **NOT RUN** in the game. For a future playtest, enable client and server verbose diagnostics as described in [PlaytestDiagnostics.md](PlaytestDiagnostics.md), then check assignment, reassignment, no-site denial, reconnect, and feature-off restoration. Send the client and server logs together, including the attempted site and agency.

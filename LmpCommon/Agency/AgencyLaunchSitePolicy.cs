using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LmpCommon.Agency
{
    public static class AgencyLaunchSitePolicy
    {
        public const int MaxSiteIdLength = 256;
        public const int MaxAssignments = 2048;
        private static readonly string[] SpaceCenterSites = { "LaunchPad", "Runway" };
        private static readonly string[] OtherSitesOfKsp =
        {
            "Cove_Launch_Site", "Crater_Launch_Site", "Desert_Airfield", "Desert_Launch_Site", "GlacierLake_Launch_Site", "Island_Airfield",
            "MahiMahi_Launch_Site", "Woomerang_Launch_Site"
        };
        private static readonly Regex KindOfSite = new Regex(@"[\s_-]*(launch[\s_-]?(pad|site)|(rocket|landing)[\s_-]?pad|helipad|pad|runway|airstrip|airfield)[\s_-]*\d*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool IsValidSiteId(string siteId)
        {
            if (string.IsNullOrWhiteSpace(siteId) || siteId.Length > MaxSiteIdLength) return false;
            foreach (var character in siteId) if (char.IsControl(character)) return false;
            return true;
        }

        /// <summary>Whether an agency can have it for itself with own bases. The sites that come with KSP belong to everybody.</summary>
        public static bool IsBase(string siteId) => !SpaceCenterSites.Contains(siteId) && !OtherSitesOfKsp.Contains(siteId);

        /// <summary>The launch pad and the runway of a base are two sites. They belong together when their names only differ in that.</summary>
        public static string BaseOf(string siteId)
        {
            var name = KindOfSite.Replace(siteId ?? string.Empty, string.Empty);
            return name.Length == 0 ? siteId : name;
        }

        /// <summary>Who owns the base with this site. The owner of the site itself counts first, as an admin can split a base.</summary>
        public static Guid OwnerOfBase(string siteId, IEnumerable<KeyValuePair<string, Guid>> assignments)
        {
            var sameBase = assignments.Where(site => string.Equals(BaseOf(site.Key), BaseOf(siteId), StringComparison.Ordinal)).ToArray();
            return sameBase.OrderBy(site => site.Key == siteId ? 0 : 1).ThenBy(site => site.Key, StringComparer.Ordinal).Select(site => site.Value).FirstOrDefault();
        }

        /// <param name="ownBases">
        /// The sites of KSP belong to everybody, and all others belong to bases: one that nobody owns is open to everybody.
        /// </param>
        /// <param name="firstLaunchClaims">
        /// A site without an owner is open to everybody. Once the LaunchPad and the Runway, the only sites every game has, are
        /// owned by others, an agency without a site launches there as a guest, so no agency is ever stuck.
        /// </param>
        public static bool CanLaunch(bool enabled, bool snapshotReady, Guid myAgency, string siteId, IReadOnlyDictionary<string, Guid> assignments, bool firstLaunchClaims = false, bool ownBases = false)
        {
            if (!enabled || ownBases && !IsBase(siteId)) return true;
            if (!snapshotReady || myAgency == Guid.Empty || !IsValidSiteId(siteId) || assignments == null) return false;
            if (ownBases)
            {
                var ownerOfBase = OwnerOfBase(siteId, assignments);
                return ownerOfBase == Guid.Empty || ownerOfBase == myAgency;
            }

            if (assignments.TryGetValue(siteId, out var owner) && owner == myAgency) return true;
            if (!firstLaunchClaims) return false;
            return owner == Guid.Empty || SpaceCenterSites.Contains(siteId) && SpaceCenterSites.All(assignments.ContainsKey) && !assignments.Values.Contains(myAgency);
        }
    }
}

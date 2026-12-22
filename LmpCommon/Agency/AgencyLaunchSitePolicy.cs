using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Agency
{
    public static class AgencyLaunchSitePolicy
    {
        public const int MaxSiteIdLength = 256;
        public const int MaxAssignments = 2048;
        private static readonly string[] SpaceCenterSites = { "LaunchPad", "Runway" };
        public static bool IsValidSiteId(string siteId)
        {
            if (string.IsNullOrWhiteSpace(siteId) || siteId.Length > MaxSiteIdLength) return false;
            foreach (var character in siteId) if (char.IsControl(character)) return false;
            return true;
        }
        /// <param name="firstLaunchClaims">
        /// A site without an owner is open to everybody. Once the LaunchPad and the Runway, the only sites every game has, are
        /// owned by others, an agency without a site launches there as a guest, so no agency is ever stuck.
        /// </param>
        public static bool CanLaunch(bool enabled, bool snapshotReady, Guid myAgency, string siteId, IReadOnlyDictionary<string, Guid> assignments, bool firstLaunchClaims = false)
        {
            if (!enabled) return true;
            if (!snapshotReady || myAgency == Guid.Empty || !IsValidSiteId(siteId) || assignments == null) return false;
            if (assignments.TryGetValue(siteId, out var owner) && owner == myAgency) return true;
            if (!firstLaunchClaims) return false;
            return owner == Guid.Empty || SpaceCenterSites.Contains(siteId) && SpaceCenterSites.All(assignments.ContainsKey) && !assignments.Values.Contains(myAgency);
        }
    }
}

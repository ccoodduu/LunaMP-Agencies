using System;

namespace LmpCommon.Agency
{
    /// <summary>
    /// Every game sees every vessel, but only the player who moves a vessel has done what it does.
    /// </summary>
    public static class DeedPolicy
    {
        /// <param name="mover">The player whose game moves the vessel, or null</param>
        /// <param name="vesselAgency">Empty when it is not known</param>
        public static bool IsDeedOfAnother(string mover, string me, Guid vesselAgency, Guid myAgency) =>
            !string.IsNullOrEmpty(mover) && mover != me || IsForeign(vesselAgency, myAgency);

        /// <summary>
        /// When two players meet, both games notice it at the same time. In one agency only one of them counts it.
        /// </summary>
        /// <param name="otherPilot">The player who flies the vessel that ours meets, or null</param>
        public static bool IsMeetingOfAnother(string otherPilot, string me, Guid otherAgency, Guid myAgency) =>
            !string.IsNullOrEmpty(otherPilot) && !IsForeign(otherAgency, myAgency) && string.CompareOrdinal(otherPilot, me) < 0;

        private static bool IsForeign(Guid vesselAgency, Guid myAgency) =>
            vesselAgency != Guid.Empty && myAgency != Guid.Empty && vesselAgency != myAgency;
    }
}

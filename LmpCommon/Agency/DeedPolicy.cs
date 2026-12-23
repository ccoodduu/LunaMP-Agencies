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
            !string.IsNullOrEmpty(mover) && mover != me || vesselAgency != Guid.Empty && myAgency != Guid.Empty && vesselAgency != myAgency;
    }
}

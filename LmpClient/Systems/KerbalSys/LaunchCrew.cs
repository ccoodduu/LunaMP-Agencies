using LmpClient.Localization;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using System.Linq;

namespace LmpClient.Systems.KerbalSys
{
    /// <summary>
    /// KSP gives everybody the same crew for the next craft until the first one stands on the launch pad. Who launches first gets it, and the
    /// other craft takes kerbals who are still at home.
    /// </summary>
    public static class LaunchCrew
    {
        /// <summary>
        /// Call it when the player launches. The flight loads for seconds, and until then the server has answered who has which kerbal
        /// </summary>
        public static void Claim(VesselCrewManifest crew)
        {
            if (crew == null) return;

            ReplaceTaken(crew);
            foreach (var kerbal in crew.GetAllCrew(false)) LockSystem.Singleton.AcquireKerbalLock(kerbal.name);
        }

        /// <summary>
        /// Puts others in the seats of kerbals who are on the way with another player, of the same profession if there are any
        /// </summary>
        public static void ReplaceTaken(VesselCrewManifest crew)
        {
            LockSystem.Singleton.HandleReceivedLocks();
            foreach (var part in crew.PartManifests)
            {
                var kerbals = part.GetPartCrew();
                for (var seat = 0; seat < kerbals.Length; seat++)
                {
                    var taken = kerbals[seat];
                    if (taken == null || !IsTaken(taken.name)) continue;

                    var other = HighLogic.CurrentGame.CrewRoster.Crew
                        .Where(k => k.rosterStatus == ProtoCrewMember.RosterStatus.Available && !k.inactive && !IsTaken(k.name) && !crew.Contains(k))
                        .OrderByDescending(k => k.trait == taken.trait).FirstOrDefault();
                    part.RemoveCrewFromSeat(seat);
                    if (other != null) part.AddCrewToSeat(other, seat);

                    LunaLog.Log($"[LMP]: {taken.name} is on the way with another player, {other?.name ?? "nobody"} comes instead");
                    LunaScreenMsg.PostScreenMessage(other == null ? string.Format(LocalizationContainer.ScreenText.KerbalIsAway, taken.displayName)
                        : string.Format(LocalizationContainer.ScreenText.OtherKerbalComes, taken.displayName, other.displayName), 10, ScreenMessageStyle.UPPER_CENTER);
                }
            }
        }

        private static bool IsTaken(string kerbal) => LockSystem.LockQuery.KerbalLockExists(kerbal) &&
            !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal, SettingsSystem.CurrentSettings.PlayerName);
    }
}

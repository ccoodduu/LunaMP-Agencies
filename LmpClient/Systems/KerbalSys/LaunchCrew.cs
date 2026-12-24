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
            foreach (var kerbal in crew.GetAllCrew(false))
            {
                LunaLog.Log($"[LMP]: {kerbal.name} is to launch");
                LockSystem.Singleton.AcquireKerbalLock(kerbal.name);
            }
        }

        /// <summary>
        /// Puts others in the seats of kerbals who are on the way with another player, of the same profession if there are any. Tells the player,
        /// and answers false when nobody at all is left for a craft that needs somebody. Then the crew is as before
        /// </summary>
        public static bool ReplaceTaken(VesselCrewManifest crew, string craftFile)
        {
            if (crew == null) return true;
            LockSystem.Singleton.HandleReceivedLocks();

            var wanted = crew.GetAllCrew(false);
            if (!wanted.Any(IsTaken)) return true;
            if (wanted.All(IsTaken) && (wanted.All(IsTourist) || FindOther(crew, null) == null) && !FliesAlone(craftFile))
            {
                LunaLog.Log($"[LMP]: No launch, all of {string.Join(", ", wanted.Select(k => k.name).ToArray())} are on the way with others");
                LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.NobodyLeftToFly, 10, ScreenMessageStyle.UPPER_CENTER);
                return false;
            }

            foreach (var part in crew.PartManifests)
            {
                var kerbals = part.GetPartCrew();
                for (var seat = 0; seat < kerbals.Length; seat++)
                    if (kerbals[seat] != null && IsTaken(kerbals[seat])) Replace(crew, part, seat, kerbals[seat]);
            }

            return true;
        }

        private static void Replace(VesselCrewManifest crew, PartCrewManifest part, int seat, ProtoCrewMember taken)
        {
            // Nobody else pays for the seat of a tourist.
            var other = IsTourist(taken) ? null : FindOther(crew, taken.trait);
            var luggage = taken.InventoryNode;
            part.RemoveCrewFromSeat(seat);
            if (other != null)
            {
                part.AddCrewToSeat(other, seat);
                other.InventoryNode = luggage.CreateCopy();
            }

            LunaLog.Log($"[LMP]: {taken.name} is on the way with another player, {other?.name ?? "nobody"} comes instead");
            LunaScreenMsg.PostScreenMessage(other == null ? string.Format(LocalizationContainer.ScreenText.KerbalIsAway, taken.displayName)
                : string.Format(LocalizationContainer.ScreenText.OtherKerbalComes, taken.displayName, other.displayName), 10, ScreenMessageStyle.UPPER_CENTER);
        }

        private static ProtoCrewMember FindOther(VesselCrewManifest crew, string trait) => HighLogic.CurrentGame.CrewRoster.Crew
            .Where(k => !k.inactive && !IsTaken(k) && !crew.Contains(k)).OrderByDescending(k => k.trait == trait).FirstOrDefault();

        /// <summary>
        /// Another player has the lock from the click on, and the kerbal is not at home as soon as the other craft stands on the launch pad
        /// </summary>
        public static bool IsTaken(ProtoCrewMember kerbal) => kerbal.rosterStatus != ProtoCrewMember.RosterStatus.Available ||
            LockSystem.LockQuery.KerbalLockExists(kerbal.name) &&
            !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName);

        private static bool IsTourist(ProtoCrewMember kerbal) => kerbal.type == ProtoCrewMember.KerbalType.Tourist;

        private static bool FliesAlone(string craftFile) => ConfigNode.Load(craftFile)?.GetNodes("PART")
            .Select(p => PartLoader.getPartInfoByName(KSPUtil.GetPartName(p.GetValue("part")))?.partPrefab)
            .Any(part => part && part.FindModulesImplementing<ModuleCommand>().Any(command => command.minimumCrew == 0)) == true;
    }
}

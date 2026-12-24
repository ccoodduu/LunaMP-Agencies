using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselFlightPlanSys;
using LmpClient.Systems.VesselLockSys;
using LmpClient.Systems.Warp;
using LmpClient.VesselUtilities;
using LmpCommon.Aboard;
using LmpCommon.Locks;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// Who is the engineer and who the navigator aboard, and which controls of KSP work for whom. See docs/design/roles.md
    /// </summary>
    public class RoleControls : SubSystem<AboardSystem>
    {
        private const string GivenAwayLock = "LMP_GivenAway";

        private readonly HashSet<AboardRole> _own = new HashSet<AboardRole>();

        /// <summary>
        /// The engineer who knows the stages of the own vessel
        /// </summary>
        private string _knowsStages;

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public static string NameOf(AboardRole role) => role.ToString().ToLower();

        /// <summary>
        /// What a player asks the pilot
        /// </summary>
        public static string WishFor(AboardRole role) => role == AboardRole.Pilot ? "for the controls" : $"to be the {NameOf(role)}";

        /// <summary>
        /// The player who has the role in the vessel we are aboard, or null when the pilot does it too
        /// </summary>
        public string PlayerWith(AboardRole role) => role == AboardRole.Pilot ? System.Pilot
            : FlightGlobals.ActiveVessel == null ? null : LockSystem.LockQuery.GetRolePlayer(AboardRoles.LockOf(role), FlightGlobals.ActiveVessel.id);

        public bool IsOwn(AboardRole role) => PlayerWith(role) == Me;

        /// <summary>
        /// Who plans the maneuvers of a vessel
        /// </summary>
        public static bool IsPlanner(Guid vesselId)
        {
            var navigator = LockSystem.LockQuery.GetRolePlayer(LockType.Navigator, vesselId);
            return navigator == Me || !Answers(navigator) && LockSystem.LockQuery.GetControlLockOwner(vesselId) == Me;
        }

        /// <summary>
        /// The server ends a role when the player leaves or the connection ends. Until then the pilot does it for a game that hangs.
        /// </summary>
        private static bool Answers(string player) => player != null && System.Others.ContainsKey(player);

        /// <summary>
        /// The pilot takes a role back, or a player gives the own one back
        /// </summary>
        public void TakeBack(AboardRole role)
        {
            if (IsOwn(role))
            {
                VesselFlightPlanSystem.Singleton.SendOwnPlans();
                LockSystem.Singleton.ReleaseRoleLock(AboardRoles.LockOf(role), FlightGlobals.ActiveVessel.id);
            }
            else if (System.IsPilot && PlayerWith(role) is string player) System.MessageSender.SendControlAnswer(FlightGlobals.ActiveVessel.id, player, role, false, false);
        }

        public void Update()
        {
            var engineer = HighLogic.LoadedSceneIsFlight && System.IsPilot ? PlayerWith(AboardRole.Engineer) : null;
            if (engineer != _knowsStages && Answers(engineer)) System.Orders.TellStages();
            _knowsStages = Answers(engineer) ? engineer : null;

            var given = ControlTypes.None;
            var own = ControlTypes.None;
            foreach (var role in AboardRoles.ToGive)
            {
                var player = HighLogic.LoadedSceneIsFlight ? PlayerWith(role) : null;
                if (player != null && player == Me) own |= Alone(role) | Together(role);
                else if (Answers(player) && System.IsPilot) given |= Alone(role);
                TellIfChanged(role, player != null && player == Me);
            }

            Block(GivenAwayLock, given);
            if (VesselCommon.IsSpectating) Block(VesselLockSystem.SpectateLock, VesselLockSystem.BlockAllControls & ~own);
            if (_knowsStages != null && GameSettings.LAUNCH_STAGES.GetKeyDown(true) && IsOnlyGivenAway(ControlTypes.STAGING))
                LunaScreenMsg.PostScreenMessage($"{engineer} is the engineer. Take the role back to drop the stages yourself.", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void Clear()
        {
            _own.Clear();
            _knowsStages = null;
            Block(GivenAwayLock, ControlTypes.None);
        }

        /// <summary>
        /// The pilot and the player with the role never have these at the same time: two would drop two stages, and there is one plan.
        /// </summary>
        private static ControlTypes Alone(AboardRole role) => role == AboardRole.Engineer
            ? ControlTypes.STAGING | ControlTypes.CUSTOM_ACTION_GROUPS | ControlTypes.GROUP_GEARS | ControlTypes.GROUP_LIGHTS
            : ControlTypes.MANNODE_ADDEDIT | ControlTypes.MANNODE_DELETE;

        private static ControlTypes Together(AboardRole role) => role == AboardRole.Engineer
            ? ControlTypes.GROUP_ABORT | ControlTypes.ACTIONS_SHIP | ControlTypes.TWEAKABLES_ANYCONTROL | ControlTypes.TWEAKABLES_FULLONLY
            : SharedWarp.Enabled ? ControlTypes.TIMEWARP : ControlTypes.None;

        /// <summary>
        /// Not while something else blocks the controls, such as a window in which the player types
        /// </summary>
        private static bool IsOnlyGivenAway(ControlTypes control) =>
            InputLockManager.lockStack.All(l => l.Key == GivenAwayLock || ((ControlTypes)l.Value & control) == 0);

        private static void Block(string name, ControlTypes controls)
        {
            if (InputLockManager.GetControlLock(name) == controls) return;
            if (controls == ControlTypes.None) InputLockManager.RemoveControlLock(name);
            else InputLockManager.SetControlLock(controls, name);
        }

        private void TellIfChanged(AboardRole role, bool isOwn)
        {
            if (isOwn == _own.Contains(role)) return;
            if (isOwn) _own.Add(role);
            else _own.Remove(role);
            LunaScreenMsg.PostScreenMessage(!isOwn ? $"You are not the {NameOf(role)} any more."
                : role == AboardRole.Engineer ? "You are the engineer: stages, action groups, gear, lights and the menus of the parts work for you."
                : "You are the navigator: maneuvers, the target and faster time work for you.", 6f, ScreenMessageStyle.UPPER_CENTER);
        }
    }
}

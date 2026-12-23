using LmpClient.VesselUtilities;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.VesselEvaSys
{
    /// <summary>
    /// Movements that a player picks for the own kerbal. They are those that KSP lets a kerbal do now and then while it stands
    /// around, so KSP plays them, stops them when the kerbal walks away, and the others see them like any other movement.
    /// </summary>
    public static class Gestures
    {
        /// <summary>
        /// The text of the button and the field in KSP's KerbalAnimationManager. KSP has no waving for kerbals on EVA.
        /// </summary>
        public static readonly KeyValuePair<string, string>[] All =
        {
            new KeyValuePair<string, string>("Salute", "idle_g"),
            new KeyValuePair<string, string>("Hop", "idle_i"),
            new KeyValuePair<string, string>("Look around", "idle_a"),
            new KeyValuePair<string, string>("Fix helmet", "idle_c"),
        };

        /// <summary>KSP does not play them with the jetpack in use, because its arms are in the way.</summary>
        public static bool Available
        {
            get
            {
                var kerbal = Kerbal;
                return kerbal && kerbal.Ready && !kerbal.JetpackDeployed && !VesselCommon.IsSpectating
                       && (kerbal.fsm.CurrentState == kerbal.st_idle_gr || kerbal.fsm.CurrentState == kerbal.st_idle_b_gr);
            }
        }

        private static KerbalEVA Kerbal => HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel ? FlightGlobals.ActiveVessel.evaController : null;

        public static void Play(string field)
        {
            if (!Available) return;

            var kerbal = Kerbal;
            var animations = kerbal.Animations;
            var all = animations.RandomIdleAnims;
            var wanted = (KerbalAnimationState)typeof(KerbalAnimationManager).GetField(field).GetValue(animations);
            var index = all.IndexOf(wanted);
            if (index < 0 || kerbal.fsm.CurrentState == kerbal.st_idle_b_gr && KerbalInternals.RandomIdle(kerbal) == index) return;

            // KSP picks one at random, sometimes the one after it.
            animations.RandomIdleAnims = Enumerable.Repeat(wanted, all.Count + 1).ToList();
            try
            {
                kerbal.fsm.RunEvent(kerbal.On_idle_b_gr);
            }
            finally
            {
                animations.RandomIdleAnims = all;
            }
            KerbalInternals.RandomIdle(kerbal) = index;
        }
    }
}

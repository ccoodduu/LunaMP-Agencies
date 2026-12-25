using System.IO;
using System.Linq;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.Mod;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using UnityEngine;

namespace LmpClient.Systems.SafetyBubble
{
    public class SafetyBubbleEvents : SubSystem<SafetyBubbleSystem>
    {
        private bool _told;

        public void FlightReady()
        {
            //Only show safety bubble text if safety bubble is active and player is spawning a new vessel
            if (VesselCommon.IsSpectating || FlightGlobals.ActiveVessel == null || !FlightGlobals.ActiveVessel.vesselSpawning || SettingsSystem.ServerSettings.SafetyBubbleDistance <= 0) return;

            if (System.IsInSafetyBubble(FlightGlobals.ActiveVessel) && FlightGlobals.ActiveVessel.situation == Vessel.Situations.PRELAUNCH)
            {
                System.DrawSafetyBubble();
            }

            if (_told) return;
            _told = true;
            LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.SafetyBubble, 8f, ScreenMessageStyle.UPPER_CENTER);
            if (!ModSystem.Singleton.ModControl) LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.CheckParts, 12f, ScreenMessageStyle.UPPER_CENTER);
        }
    }
}

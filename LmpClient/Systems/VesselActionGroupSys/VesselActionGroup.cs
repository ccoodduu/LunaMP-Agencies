using System;
using System.Globalization;
using LmpClient.Extensions;
using LmpClient.VesselUtilities;

namespace LmpClient.Systems.VesselActionGroupSys
{
    /// <summary>
    /// Class that maps a message class to a system class. This way we avoid the message caching issues
    /// </summary>
    public class VesselActionGroup
    {
        #region Fields and Properties

        public double GameTime;
        public Guid VesselId;
        public KSPActionGroup ActionGroup;
        public bool Value;

        /// <summary>
        /// Another game changed the group, so nobody here pressed it
        /// </summary>
        public static bool IsReceived { get; private set; }

        #endregion

        public void ProcessActionGroup()
        {
            var vessel = FlightGlobals.FindVessel(VesselId);
            if (vessel == null) return;

            if (!VesselCommon.DoVesselChecks(VesselId))
                return;

            //Ignore SAS if we are spectating as it will fight with the FI. The proto vessel remembers it for when we get the controls
            var isSpectatedSas = ActionGroup == KSPActionGroup.SAS && VesselCommon.IsSpectating && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == vessel.id;
            if (vessel.ActionGroups != null && !isSpectatedSas)
            {
                var currentValue = vessel.ActionGroups[ActionGroup];
                if (currentValue != Value)
                {
                    IsReceived = true;
                    try
                    {
                        vessel.ActionGroups.ToggleGroup(ActionGroup);
                    }
                    finally
                    {
                        IsReceived = false;
                    }
                }
            }

            vessel.protoVessel?.actionGroups.SetValue(ActionGroup.ToString(), $"{Value.ToString(CultureInfo.InvariantCulture)}, 0");
        }
    }
}

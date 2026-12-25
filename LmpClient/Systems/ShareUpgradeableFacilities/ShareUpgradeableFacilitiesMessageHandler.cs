using HarmonyLib;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Systems.ShareCareer;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System.Collections.Concurrent;
using System.Linq;
using Upgradeables;

namespace LmpClient.Systems.ShareUpgradeableFacilities
{
    public class ShareUpgradeableFacilitiesMessageHandler : SubSystem<ShareUpgradeableFacilitiesSystem>, IMessageHandler
    {
        private static readonly AccessTools.FieldRef<UpgradeableObject, int> Level = AccessTools.FieldRefAccess<UpgradeableObject, int>("facilityLevel");

        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.FacilityUpgrade) return;

            if (msgData is ShareProgressFacilityUpgradeMsgData data)
            {
                var facilityId = data.FacilityId;
                var level = data.Level;
                LunaLog.Log("Queue FacilityLevelUpdate.");
                ShareCareerSystem.Singleton.QueueAction(() =>
                {
                    FacilityLevelUpdate(facilityId, level);
                });
            }
        }

        /// <summary>
        /// KSP refuses to upgrade a building where a craft stands, but does not know of one whose launch another player is just loading. So in a
        /// flight only the level counts from now on, and the building stays as it is: a new launch pad is 5 m higher and would come up through
        /// the rocket. KSP builds what fits the level when the scene changes. A building is not active when it is far away.
        /// </summary>
        private static void FacilityLevelUpdate(string facilityId, int newLevel)
        {
            System.StartIgnoringEvents();

            if (ScenarioUpgradeableFacilities.protoUpgradeables.TryGetValue(facilityId, out var stored))
            {
                foreach (var facility in stored.facilityRefs.Where(f => f))
                {
                    if (HighLogic.LoadedSceneIsFlight) Level(facility) = newLevel;
                    else facility.SetLevel(newLevel);
                }
            }

            //Listen to the events again.
            System.StopIgnoringEvents();
        }
    }
}

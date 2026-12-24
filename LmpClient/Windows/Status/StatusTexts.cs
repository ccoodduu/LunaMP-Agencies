using LmpClient.Systems.SharedEditor;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.Warp;
using LmpCommon.Message.Data.Editor;
using System.Runtime.CompilerServices;
using System.Text;

namespace LmpClient.Windows.Status
{
    /// <summary>
    /// This class is intended to store all the texts in the status window in the hope to reduce the GC allocations as otherwise the strings would be 
    /// created on every gui call
    /// </summary>
    public class StatusTexts
    {
        public const string DebugBtnTxt = "Debug";
        public const string SystemsBtnTxt = "Systems";
        public const string VesselsBtnTxt = "Vessels";
        public const string WalkBtnTxt = "Walk around";
        public const string RoverBtnTxt = "Rover";

        public const string GiveControlsBtnTxt = "Give the controls";
        public const string AskForControlsBtnTxt = "Ask for the controls";
        public const string EngineerBtnTxt = "Engineer";
        public const string EngineerTooltip = "Has the stages, the action groups, gear and lights, and the menus of the parts";
        public const string NavigatorBtnTxt = "Navigator";
        public const string NavigatorTooltip = "Has the maneuvers, and can choose the target and ask for faster time";

        public const string BuildTogetherBtnTxt = "Build together";
        public const string BuildAloneBtnTxt = "Build alone";
        public const string JoinCraftBtnTxt = "Join";
        public const string JoiningCraftTxt = "Joining...";
        public const string InSphTxt = "in the SPH";
        public const string InVabTxt = "in the VAB";

        public const string WarpingLabelTxt = "WARPING";
        public const string Debug1BtnTxt = "D1";
        public const string Debug2BtnTxt = "D2";
        public const string Debug3BtnTxt = "D3";
        public const string Debug4BtnTxt = "D4";
        public const string Debug5BtnTxt = "D5";
        public const string Debug6BtnTxt = "D6";
        public const string Debug7BtnTxt = "D7";
        public const string Debug8BtnTxt = "D8";
        public const string Debug9BtnTxt = "D9";

        private const string NegativeDeltaTimePrefix = " (-";
        private const string PositiveDeltaTimePrefix = " (+";
        private const string CloseDeltaTime = ")";

        private static readonly StringBuilder StringBuilder = new StringBuilder();

        public static string GetTimeLabel(SubspaceDisplayEntry currentEntry)
        {
            StringBuilder.Length = 0;

            var subspaceTime = WarpSystem.Singleton.GetSubspaceTime(currentEntry.SubspaceId);

            if (subspaceTime <= 0d)
                return "----";

            StringBuilder.Append(KSPUtil.PrintDateCompact(subspaceTime, true, true));

            if (WarpSystem.Singleton.CurrentSubspace != currentEntry.SubspaceId)
                AppendDeltaTime(subspaceTime);

            return StringBuilder.ToString();
        }

        /// <summary>The server sends new objects when something changes.</summary>
        private static readonly ConditionalWeakTable<SharedCraftInfo, string> Builders = new ConditionalWeakTable<SharedCraftInfo, string>();

        /// <summary>
        /// For example "Mun Lander: Ann (holds 43 parts), Bob"
        /// </summary>
        public static string GetBuilders(SharedCraftInfo craft) => Builders.GetValue(craft, c =>
        {
            var text = new StringBuilder(SharedEditorSystem.CraftName(c)).Append(": ");
            for (var i = 0; i < c.Players.Length; i++)
            {
                if (i > 0) text.Append(", ");
                text.Append(c.Players[i]);
                if (c.Held[i] > 0) text.Append(" (holds ").Append(c.Held[i]).Append(c.Held[i] == 1 ? " part)" : " parts)");
            }
            return text.ToString();
        });

        private static void AppendDeltaTime(double subspaceTime)
        {
            var currentTime = TimeSyncSystem.UniversalTime;
            if (subspaceTime < currentTime)
            {
                StringBuilder.Append(NegativeDeltaTimePrefix).Append(KSPUtil.PrintTimeCompact(currentTime - subspaceTime, false));
            }
            else
            {
                StringBuilder.Append(PositiveDeltaTimePrefix).Append(KSPUtil.PrintTimeCompact(subspaceTime - currentTime, false));
            }

            StringBuilder.Append(CloseDeltaTime);
        }
    }
}

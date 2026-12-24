using KSP.UI.Screens;
using LmpClient.Base;
using LmpClient.Harmony;
using LmpClient.Localization;
using LmpClient.Systems.TimeSync;
using LmpClient.VesselUtilities;
using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// What the engineer presses happens in the game of the pilot, which simulates the vessel. The others hear of it as always.
    /// </summary>
    public class Orders : SubSystem<AboardSystem>
    {
        /// <summary>
        /// The newest values of the sliders that move, and what was pumped since the last time
        /// </summary>
        private readonly Dictionary<string, AboardOrderMsgData> _fields = new Dictionary<string, AboardOrderMsgData>();
        private readonly Dictionary<string, KeyValuePair<AboardOrderMsgData, double>> _pumped = new Dictionary<string, KeyValuePair<AboardOrderMsgData, double>>();

        private const KSPActionGroup GroupsOfTheEngineer = KSPActionGroup.Custom01 | KSPActionGroup.Custom02 | KSPActionGroup.Custom03 |
            KSPActionGroup.Custom04 | KSPActionGroup.Custom05 | KSPActionGroup.Custom06 | KSPActionGroup.Custom07 | KSPActionGroup.Custom08 |
            KSPActionGroup.Custom09 | KSPActionGroup.Custom10 | KSPActionGroup.Gear | KSPActionGroup.Light | KSPActionGroup.Abort;

        private const string OtherStages = "other stages";

        /// <summary>
        /// The valves that this player switched, and when
        /// </summary>
        private readonly Dictionary<string, KeyValuePair<double, bool>> _valves = new Dictionary<string, KeyValuePair<double, bool>>();

        #region Engineer

        /// <summary>
        /// Whether this player is the engineer of the vessel and another one flies it. Then nothing happens here, it is ordered
        /// </summary>
        public static bool AreNeededFor(Vessel vessel) => VesselCommon.IsSpectating && vessel != null && vessel == FlightGlobals.ActiveVessel &&
                                                          System.Roles.IsOwn(AboardRole.Engineer);

        public static bool IsOfTheEngineer(KSPActionGroup group) => (GroupsOfTheEngineer & group) != 0;

        /// <summary>
        /// The pilot's game only drops the stage that the engineer sees
        /// </summary>
        public void Stage()
        {
            var order = Create(OrderKind.Stage);
            order.Index = FlightGlobals.ActiveVessel.currentStage;
            order.Value = NextStage(FlightGlobals.ActiveVessel);
            System.MessageSender.SendMessage(order);
        }

        private static string NextStage(Vessel vessel) =>
            string.Join(" ", vessel.parts.Where(p => p.stagingOn && p.inverseStage == vessel.currentStage - 1).Select(p => p.flightID).OrderBy(id => id).ToArray());

        /// <summary>
        /// The pilot tells the stages. The own ones can be different, because dragging them is not told to the others.
        /// </summary>
        public void ShowStages(AboardOrderMsgData order)
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (vessel == null || vessel.id != order.VesselId || !System.Roles.IsOwn(AboardRole.Engineer)) return;

            foreach (var stage in order.Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split(':')))
                if (CrewSeats.FindPart(vessel, uint.Parse(stage[0])) is Part part) part.inverseStage = int.Parse(stage[1]);
            // As KSP does it for a vessel that the player switches to
            vessel.ClearStaging();
            vessel.currentStage = order.Index;
            vessel.ResumeStaging();
            if (order.Name == OtherStages)
                LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.AboardText.YouSawOtherStages, order.PlayerName), 5f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void ChangePriority(Part part, int offset)
        {
            var order = Create(OrderKind.Priority, part);
            order.Value = offset.ToString(CultureInfo.InvariantCulture);
            System.MessageSender.SendMessage(order);
        }

        public void Toggle(KSPActionGroup group)
        {
            var order = Create(OrderKind.ActionGroup);
            order.Index = (int)group;
            System.MessageSender.SendMessage(order);
        }

        public void Press(Part part, PartModule module, BaseEvent button) => System.MessageSender.SendMessage(Create(OrderKind.Button, part, module, button.name));

        /// <summary>
        /// A slider that is moved changes in every frame
        /// </summary>
        public void Change(Part part, PartModule module, BaseField field, object value)
        {
            var order = Create(OrderKind.Field, part, module, field.name);
            order.Value = Convert.ToString(value, CultureInfo.InvariantCulture);
            _fields[$"{order.PartFlightId} {order.Index} {order.Name}"] = order;
        }

        public void Open(PartResource tank, bool open)
        {
            var order = Create(OrderKind.Flow, tank.part, null, tank.resourceName);
            order.Value = open.ToString();
            System.MessageSender.SendMessage(order);
            _valves[$"{order.PartFlightId} {order.Name}"] = new KeyValuePair<double, bool>(TimeSyncSystem.UniversalTime, open);
        }

        /// <summary>
        /// The pilot tells everybody from time to time which valves are open. What was sent before the order came is old.
        /// </summary>
        public bool IsOpen(uint partFlightId, string resource, bool told, double toldAt) =>
            _valves.TryGetValue($"{partFlightId} {resource}", out var switched) && toldAt < switched.Key + 1 ? switched.Value : told;

        public void Pump(PartResource tank, double amount, Part from)
        {
            var key = $"{tank.part.flightID} {from.flightID} {tank.resourceName}";
            var before = _pumped.TryGetValue(key, out var pumped) ? pumped.Value : 0;
            var order = Create(OrderKind.Pump, tank.part, null, tank.resourceName);
            order.FromPartFlightId = from.flightID;
            _pumped[key] = new KeyValuePair<AboardOrderMsgData, double>(order, before + amount);
        }

        public void SendCollected()
        {
            foreach (var order in _fields.Values) System.MessageSender.SendMessage(order);
            _fields.Clear();
            foreach (var pumped in _pumped.Values)
            {
                pumped.Key.Value = pumped.Value.ToString(CultureInfo.InvariantCulture);
                System.MessageSender.SendMessage(pumped.Key);
            }

            _pumped.Clear();
        }

        public void Clear()
        {
            _fields.Clear();
            _pumped.Clear();
            _valves.Clear();
        }

        private static AboardOrderMsgData Create(OrderKind kind, Part part = null, PartModule module = null, string name = null)
        {
            var order = System.MessageSender.CreateOrder(FlightGlobals.ActiveVessel.id, kind);
            order.PartFlightId = part == null ? 0 : part.flightID;
            order.Index = module == null ? -1 : part.Modules.IndexOf(module);
            order.Name = name;
            return order;
        }

        #endregion

        #region Pilot

        /// <summary>
        /// All stages, for the engineer, who sees and presses the same ones then
        /// </summary>
        public void TellStages(string whyNothing = null)
        {
            var vessel = FlightGlobals.ActiveVessel;
            var order = Create(OrderKind.Stage);
            order.Index = vessel.currentStage;
            order.Name = whyNothing;
            order.Value = string.Join(" ", vessel.parts.Where(p => p.stagingOn).Select(p => $"{p.flightID}:{p.inverseStage}").ToArray());
            System.MessageSender.SendMessage(order);
        }

        public void Obey(AboardOrderMsgData order)
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (!System.IsPilot || vessel.id != order.VesselId || System.Roles.PlayerWith(AboardRole.Engineer) != order.PlayerName) return;

            LunaLog.Log($"[LMP]: {order.PlayerName}, the engineer, orders {order.Kind} {order.Index} {order.Name} {order.Value} of part {order.PartFlightId}");
            try
            {
                Obey(vessel, CrewSeats.FindPart(vessel, order.PartFlightId), order);
            }
            catch (Exception e)
            {
                // A module of another mod can throw, and that would end the connection.
                LunaLog.LogError($"[LMP]: The order {order.Kind} {order.Name} failed: {e}");
            }
        }

        private static void Obey(Vessel vessel, Part part, AboardOrderMsgData order)
        {
            if (order.Kind == OrderKind.Stage)
            {
                if (order.Index != vessel.currentStage || order.Value != NextStage(vessel))
                {
                    LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.AboardText.EngineerSeesOtherStages, order.PlayerName), 5f, ScreenMessageStyle.UPPER_CENTER);
                    System.Orders.TellStages(OtherStages);
                    return;
                }

                // As FlightInputHandler does with the key
                if (!vessel.ActionControlBlocked(KSPActionGroup.Stage)) StageManager.ActivateNextStage();
                vessel.ActionGroups.ToggleGroup(KSPActionGroup.Stage);
                LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.AboardText.NextStage, order.PlayerName), 3f, ScreenMessageStyle.UPPER_CENTER);
                System.Orders.TellStages();
                return;
            }

            if (order.Kind == OrderKind.ActionGroup)
            {
                if (IsOfTheEngineer((KSPActionGroup)order.Index)) vessel.ActionGroups.ToggleGroup((KSPActionGroup)order.Index);
                return;
            }

            if (part == null) return;
            var module = order.Index >= 0 && order.Index < part.Modules.Count ? part.Modules[order.Index] : null;
            if (order.Index >= 0 && module == null) return;

            switch (order.Kind)
            {
                case OrderKind.Button:
                    var button = (module == null ? part.Events : module.Events)[order.Name];
                    if (button == null || !button.active) return;
                    if (module != null) UIPartActionButton_OnClick.TellOthers(module, button);
                    button.Invoke();
                    break;
                case OrderKind.Field:
                    var field = (module == null ? part.Fields : module.Fields)[order.Name];
                    if (field == null) return;
                    var before = field.GetValue(field.host);
                    var value = Convert.ChangeType(order.Value, field.FieldInfo.FieldType, CultureInfo.InvariantCulture);
                    if (Equals(before, value)) return;
                    field.SetValue(value, field.host);
                    field.uiControlFlight?.onFieldChanged?.Invoke(field, before);
                    break;
                case OrderKind.Flow:
                    if (part.Resources.Get(order.Name) is PartResource tank) tank.flowState = bool.Parse(order.Value);
                    break;
                case OrderKind.Priority:
                    var offset = int.Parse(order.Value, CultureInfo.InvariantCulture);
                    if (offset == 0) part.ResetPri();
                    else part.ChangeResourcePriority(offset);
                    break;
                case OrderKind.Pump:
                    var other = CrewSeats.FindPart(vessel, order.FromPartFlightId);
                    var to = part.Resources.Get(order.Name);
                    var from = other == null ? null : other.Resources.Get(order.Name);
                    if (to == null || from == null) return;
                    var amount = new[] { double.Parse(order.Value, CultureInfo.InvariantCulture), from.amount, to.maxAmount - to.amount }.Min();
                    if (!(amount > 0)) return;
                    part.TransferResource(to, amount, other);
                    other.TransferResource(from, -amount, part);
                    break;
            }
        }

        #endregion
    }
}

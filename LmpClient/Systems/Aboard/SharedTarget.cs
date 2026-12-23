using LmpClient.Base;
using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using System;
using System.Linq;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The pilot and the navigator have the same target. Either can choose it.
    /// </summary>
    public class SharedTarget : SubSystem<AboardSystem>
    {
        /// <summary>
        /// The target that both know, null before they do
        /// </summary>
        private string _known;

        private static bool IsNavigator => System.Roles.IsOwn(AboardRole.Navigator);

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !IsNavigator && !(System.IsPilot && System.Roles.PlayerWith(AboardRole.Navigator) != null))
            {
                _known = null;
                return;
            }

            var order = Describe();
            var now = Text(order);
            if (now == _known) return;

            // At first only the pilot tells, so a new navigator does not take the target away.
            if (_known != null || System.IsPilot) System.MessageSender.SendMessage(order);
            _known = now;
        }

        public void Set(AboardOrderMsgData order)
        {
            if (FlightGlobals.ActiveVessel == null || order.VesselId != FlightGlobals.ActiveVessel.id || !IsNavigator && !System.IsPilot) return;

            FlightGlobals.fetch.SetVesselTarget(Find(order), true);
            // Also when this game does not know the target. Otherwise it would tell the other player to forget it.
            _known = Text(Describe());
        }

        public void Clear() => _known = null;

        private static AboardOrderMsgData Describe()
        {
            var order = System.MessageSender.CreateOrder(FlightGlobals.ActiveVessel.id, OrderKind.Target);
            order.PartFlightId = 0;
            order.TargetVesselId = Guid.Empty;
            order.Name = null;
            switch (FlightGlobals.fetch.VesselTarget)
            {
                case CelestialBody body:
                    order.Name = body.name;
                    break;
                case PartModule module:
                    order.TargetVesselId = module.vessel.id;
                    order.PartFlightId = module.part.flightID;
                    break;
                case ITargetable other when other.GetVessel() != null:
                    order.TargetVesselId = other.GetVessel().id;
                    break;
            }

            return order;
        }

        private static ITargetable Find(AboardOrderMsgData order)
        {
            if (order.TargetVesselId == Guid.Empty) return FlightGlobals.Bodies.FirstOrDefault(b => b.name == order.Name);

            var vessel = FlightGlobals.FindVessel(order.TargetVesselId);
            var part = vessel == null || order.PartFlightId == 0 ? null : CrewSeats.FindPart(vessel, order.PartFlightId);
            return part == null ? vessel : part.Modules.OfType<ITargetable>().FirstOrDefault() ?? vessel;
        }

        private static string Text(AboardOrderMsgData order) => $"{order.Name} {order.TargetVesselId} {order.PartFlightId}";
    }
}

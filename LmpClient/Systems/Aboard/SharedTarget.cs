using LmpClient.Base;
using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The pilot and the navigator have the same target. Either can choose it. When both do at the same time, the pilot's counts.
    /// </summary>
    public class SharedTarget : SubSystem<AboardSystem>
    {
        /// <summary>
        /// KSP gives a vessel that was just loaded its target back after some seconds, or not at all
        /// </summary>
        private const float LongestWait = 10f;

        /// <summary>
        /// The target that this game had when both agreed, null before they did
        /// </summary>
        private AboardOrderMsgData _known;

        /// <summary>
        /// What they agreed on. This game may not know that vessel, and has no target then.
        /// </summary>
        private string _agreed = string.Empty;

        private Vessel _vessel;
        private float _loadedAt;
        private bool _waitsForKsp;

        private static bool IsNavigator => System.Roles.IsOwn(AboardRole.Navigator);

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !IsNavigator && !(System.IsPilot && System.Roles.PlayerWith(AboardRole.Navigator) != null))
            {
                Clear();
                return;
            }

            var vessel = FlightGlobals.ActiveVessel;
            if (vessel != _vessel)
            {
                _vessel = vessel;
                _loadedAt = Time.realtimeSinceStartup;
                if (_known != null && _known.VesselId != vessel.id) _known = null;
                _waitsForKsp = _known != null && Find(_known) != null;
            }

            if (_waitsForKsp)
            {
                if (FlightGlobals.fetch.VesselTarget == null && Time.realtimeSinceStartup < _loadedAt + LongestWait) return;
                // The same vessel was built again, perhaps from an older version.
                _waitsForKsp = false;
                FlightGlobals.fetch.SetVesselTarget(Find(_known), true);
            }

            var now = Describe();
            if (AreSame(now, _known)) return;

            // At first only the pilot tells, so a new navigator does not take the target away.
            if (_known != null || System.IsPilot)
            {
                now.Value = _agreed;
                _agreed = Text(now);
                System.MessageSender.SendMessage(now);
            }

            _known = Describe();
        }

        public void Set(AboardOrderMsgData order)
        {
            if (FlightGlobals.ActiveVessel == null || order.VesselId != FlightGlobals.ActiveVessel.id || !IsNavigator && !System.IsPilot) return;

            if (System.IsPilot && !(AreSame(Describe(), _known) && order.Value == _agreed))
            {
                // The pilot chose another one, which the navigator did not know yet. It is told again.
                _known = null;
                return;
            }

            _agreed = Text(order);
            if (_waitsForKsp)
            {
                // KSP would replace it by the older one.
                _known = Describe();
                _known.Name = order.Name;
                _known.TargetVesselId = order.TargetVesselId;
                _known.PartFlightId = order.PartFlightId;
                return;
            }

            FlightGlobals.fetch.SetVesselTarget(Find(order), true);
            _known = Describe();
        }

        public void Clear()
        {
            _known = null;
            _agreed = string.Empty;
            _vessel = null;
            _waitsForKsp = false;
        }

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

        private static bool AreSame(AboardOrderMsgData one, AboardOrderMsgData other) => one != null && other != null && Text(one) == Text(other);

        private static string Text(AboardOrderMsgData order) => $"{order.Name} {order.TargetVesselId} {order.PartFlightId}";
    }
}

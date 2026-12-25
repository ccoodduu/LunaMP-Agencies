using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Localization;
using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Aboard
{
    public class AboardMessageHandler : SubSystem<AboardSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            switch (msg.Data)
            {
                case AboardStateMsgData state:
                    System.PlayerMoved(state);
                    break;
                case AboardHatchMsgData hatch:
                    System.HatchWasMoved(hatch);
                    break;
                case AboardPropMsgData prop:
                    System.Props.WasMoved(prop);
                    break;
                case AboardMemoryMsgData memory:
                    System.Remember(memory);
                    break;
                case AboardControlRequestMsgData request:
                    if (System.IsPilot && FlightGlobals.ActiveVessel.id == request.VesselId) System.Requests.WasAsked(request.PlayerName, request.Role);
                    break;
                case AboardControlAnswerMsgData answer:
                    System.Requests.WasRefused(answer.TimeIsOver);
                    break;
                case AboardRideMsgData ride:
                    HandleRide(ride);
                    break;
                case AboardOrderMsgData order when order.Kind == OrderKind.Target:
                    System.Target.Set(order);
                    break;
                case AboardOrderMsgData order when order.Kind == OrderKind.Stage && !System.IsPilot:
                    System.Orders.ShowStages(order);
                    break;
                case AboardOrderMsgData order:
                    System.Orders.Obey(order);
                    break;
            }
        }

        private static void HandleRide(AboardRideMsgData ride)
        {
            switch (ride.Kind)
            {
                case RideKind.Invite:
                    System.FlyAlong.WasInvited(ride.PlayerName, ride.VesselId, ride.CraftName);
                    break;
                case RideKind.NotNow:
                    LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.FlyAlongText.StaysHere, ride.PlayerName), 5f, ScreenMessageStyle.UPPER_CENTER);
                    break;
                case RideKind.Coming:
                    LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.FlyAlongText.ComesLater, ride.PlayerName), 5f, ScreenMessageStyle.UPPER_CENTER);
                    break;
                case RideKind.Ask:
                    System.Boarding.WasAsked(ride.PlayerName, ride.VesselId, ride.KerbalName);
                    break;
                case RideKind.GetOut:
                    System.Boarding.GotOut(ride.PlayerName, ride.VesselId, ride.FromHome ? ride.KerbalName : null);
                    break;
                default:
                    System.FlyAlong.WasAnswered(ride.PlayerName, ride.VesselId, ride.Kind, ride.KerbalName, ride.FromHome, ride.Refusal);
                    break;
            }
        }
    }
}

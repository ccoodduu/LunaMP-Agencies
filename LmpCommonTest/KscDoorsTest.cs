using Lidgren.Network;
using LmpCommon.Ksc;
using LmpCommon.Message;
using LmpCommon.Message.Data.PlayerStatus;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class KscDoorsTest
    {
        [TestMethod]
        public void EveryBuildingHasDoorsAtItsThreeLevels()
        {
            var withoutDoors = new[] { KscBuilding.None, KscBuilding.LaunchPad, KscBuilding.Runway };
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(KscBuilding)).Cast<KscBuilding>().Except(withoutDoors).ToList(), KscDoors.Buildings.ToList());
            foreach (var building in KscDoors.Buildings)
                for (var level = 0; level < 3; level++)
                {
                    var doors = KscDoors.Of(building, level);
                    Assert.AreEqual(4, doors.GetLength(1), $"{building} {level}");
                    for (var i = 0; i < doors.GetLength(0); i++)
                    {
                        var width = Math.Sqrt(Math.Pow(doors[i, 2] - doors[i, 0], 2) + Math.Pow(doors[i, 3] - doors[i, 1], 2));
                        Assert.IsTrue(width > 0.5 && width < 70, $"door {i} of {building} at level {level} is {width} m wide");
                    }
                }
        }

        /// <summary>The gate of the VAB at the first level goes from -12.5 to 12 in the wall at -12.8.</summary>
        [TestMethod]
        [DataRow(-10.8, 0.0, -2.0, 0.0, DisplayName = "in front of the gate")]
        [DataRow(-10.8, 14.0, -2.0, -2.0, DisplayName = "beside the gate")]
        public void TheWayGoesToTheNearestPointOfTheDoor(double x, double z, double wayX, double wayZ)
        {
            var way = KscDoors.Nearest(KscBuilding.VehicleAssembly, 0, x, z);
            Assert.AreEqual(wayX, way.X, 1e-9);
            Assert.AreEqual(wayZ, way.Z, 1e-9);
            Assert.AreEqual(Math.Sqrt(wayX * wayX + wayZ * wayZ), way.Meters, 1e-9);
        }

        [TestMethod]
        public void AnotherLevelHasItsDoorsElsewhere()
        {
            Assert.IsTrue(KscDoors.Nearest(KscBuilding.VehicleAssembly, 0, -10.8, 0).Meters < KscDoors.Reach);
            Assert.IsTrue(KscDoors.Nearest(KscBuilding.VehicleAssembly, 2, -10.8, 0).Meters > KscDoors.Reach);
        }

        /// <summary>A mod can add levels.</summary>
        [TestMethod]
        public void ALevelThatKspDoesNotHaveUsesTheDoorsOfTheLast() =>
            Assert.AreSame(KscDoors.Of(KscBuilding.Research, 2), KscDoors.Of(KscBuilding.Research, 5));

        [TestMethod]
        public void TheOthersGetTheBuildingWithTheStatus()
        {
            var peer = new NetClient(new NetPeerConfiguration("buildings-wire"));
            var factory = new ClientMessageFactory();
            var sent = factory.CreateNewMessageData<PlayerStatusSetMsgData>();
            (sent.PlayerStatus.PlayerName, sent.PlayerStatus.VesselText, sent.PlayerStatus.StatusText) = ("Alice", "Jebediah Kerman", "In Mission Control");
            sent.PlayerStatus.Building = KscBuilding.MissionControl;

            var output = peer.CreateMessage();
            sent.Serialize(output);
            Assert.IsTrue(sent.GetMessageSize() >= output.LengthBytes, "the size is calculated too small");
            output.Position = 0;
            var input = peer.CreateIncomingMessage(NetIncomingMessageType.Data, output.ReadBytes(output.LengthBytes));
            input.LengthBits = output.LengthBits;
            var received = factory.CreateNewMessageData<PlayerStatusSetMsgData>();
            received.Deserialize(input);

            Assert.AreEqual(KscBuilding.MissionControl, received.PlayerStatus.Building);
            Assert.AreEqual("In Mission Control", received.PlayerStatus.StatusText);
        }
    }
}

using Lidgren.Network;
using LmpCommon.Eva;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Chat;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using LmpCommon.Xml;
using LmpCommonTest.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Text;
using System.Threading.Tasks;

namespace LmpCommonTest
{
    [TestClass]
    public class SerializationTests
    {
        private static readonly ServerMessageFactory Factory = new ServerMessageFactory();
        private static readonly Random Rnd = new Random();
        private static readonly NetClient Client = new NetClient(new NetPeerConfiguration("TESTS"));

        [TestMethod]
        public void TestSerializeDeserializeVesselUpdateMsg()
        {
            var msgData = Factory.CreateNewMessageData<VesselUpdateMsgData>();
            msgData.VesselId = Guid.NewGuid();
            msgData.Name = "Name";
            msgData.Type = "Type";
            msgData.DistanceTraveled = 222;
            msgData.Situation = "Situation";
            msgData.Landed = true;
            msgData.LandedAt = "LandedAt";
            msgData.DisplayLandedAt = "DisplayLandedAt";
            msgData.Splashed = false;
            msgData.MissionTime = Rnd.NextDouble();
            msgData.LaunchTime = Rnd.NextDouble();
            msgData.LastUt = Rnd.NextDouble();
            msgData.Persistent = false;
            msgData.RefTransformId = (uint)Rnd.Next();
            msgData.AutoClean = false;
            msgData.AutoCleanReason = string.Empty;
            msgData.WasControllable = true;
            msgData.Stage = 0;
            msgData.Com[0] = 0;
            msgData.Com[1] = 0;
            msgData.Com[2] = 0;
            msgData.BodyName = "Kerbin";

            var msg = Factory.CreateNew<VesselCliMsg>(msgData);

            //Serialize
            var expectedDataSize = msg.GetMessageSize();
            var lidgrenMsgSend = Client.CreateMessage(expectedDataSize);
            msg.Serialize(lidgrenMsgSend);
            var realSize = lidgrenMsgSend.LengthBytes;

            //Usually the expected size will be a bit more as Lidgren writes the size of the strings in a base128 int (so it uses less bytes)
            Assert.IsTrue(expectedDataSize >= realSize);

            //Simulate sending
            var data = lidgrenMsgSend.ReadBytes(lidgrenMsgSend.LengthBytes);
            var lidgrenMsgRecv = Client.CreateIncomingMessage(NetIncomingMessageType.Data, data);
            lidgrenMsgRecv.LengthBytes = lidgrenMsgSend.LengthBytes;

            msg.Recycle();

            //Deserialize
            var msgDes = Factory.Deserialize(lidgrenMsgRecv, Environment.TickCount);

        }

        /// <summary>
        /// The center of mass comes last, so a message from a version without it can still be read. The data comes from a pool, so nothing may
        /// be left of the message before.
        /// </summary>
        [TestMethod]
        public void PositionKeepsTheCenterOfMassAndWorksWithoutIt()
        {
            var sent = Factory.CreateNewMessageData<VesselPositionMsgData>();
            sent.VesselId = Guid.NewGuid();
            sent.BodyName = "Kerbin";
            sent.Orbit[7] = 42;
            sent.CenterOfMass[0] = 1.5f;
            sent.CenterOfMass[2] = -4.25f;
            var msg = Factory.CreateNew<VesselSrvMsg>(sent);
            var buffer = Client.CreateMessage(msg.GetMessageSize());
            msg.Serialize(buffer);
            Assert.IsTrue(msg.GetMessageSize() >= buffer.LengthBytes);
            var data = buffer.ReadBytes(buffer.LengthBytes);

            VesselPositionMsgData Read(int bytes)
            {
                var received = Client.CreateIncomingMessage(NetIncomingMessageType.Data, data);
                received.LengthBytes = bytes;
                return (VesselPositionMsgData)Factory.Deserialize(received, Environment.TickCount).Data;
            }

            var read = Read(data.Length);
            Assert.AreEqual("Kerbin", read.BodyName);
            Assert.AreEqual(42, read.Orbit[7]);
            CollectionAssert.AreEqual(new[] { 1.5f, 0, -4.25f }, read.CenterOfMass);

            read = Read(data.Length - 3 * sizeof(float));
            Assert.AreEqual("Kerbin", read.BodyName);
            Assert.IsTrue(Array.TrueForAll(read.CenterOfMass, float.IsNaN));
        }

        /// <summary>
        /// Every value of the look of a kerbal on EVA arrives as it was sent, also the largest ones.
        /// </summary>
        [TestMethod]
        public void VesselEvaMsgKeepsTheLook()
        {
            var data = Factory.CreateNewMessageData<VesselEvaMsgData>();
            data.VesselId = Guid.NewGuid();
            data.GameTime = 1234.5;
            data.Look = new EvaLook
            {
                Pose = EvaPose.Wingnut, Gear = EvaGear.Jetpack | EvaGear.VisorDown, Thrust = EvaThrust.Right | EvaThrust.Back,
                SideStep = -100, Speed = 35
            };
            var expected = data.Look;
            var id = data.VesselId;

            var msg = new ClientMessageFactory().CreateNew<VesselCliMsg>(data);
            var sent = Client.CreateMessage(msg.GetMessageSize());
            msg.Serialize(sent);
            Assert.IsTrue(msg.GetMessageSize() >= sent.LengthBytes);
            var received = Client.CreateIncomingMessage(NetIncomingMessageType.Data, sent.ReadBytes(sent.LengthBytes));
            received.LengthBytes = sent.LengthBytes;

            var read = (VesselEvaMsgData)new ClientMessageFactory().Deserialize(received, Environment.TickCount).Data;
            Assert.AreEqual(id, read.VesselId);
            Assert.AreEqual(1234.5, read.GameTime);
            Assert.AreEqual(expected, read.Look);
        }

        [TestMethod]
        public void TestSerializeDeserializeChatChannelMsg()
        {
            var msgData = Factory.CreateNewMessageData<ChatMsgData>();
            msgData.Text = "T";

            var msg = Factory.CreateNew<ChatCliMsg>(msgData);

            //Serialize
            var expectedDataSize = msg.GetMessageSize();
            var lidgrenMsgSend = Client.CreateMessage(expectedDataSize);
            msg.Serialize(lidgrenMsgSend);
            var realSize = lidgrenMsgSend.LengthBytes;

            //Usually the expected size will be a bit more as Lidgren writes the size of the strings in a base128 int (so it uses less bytes)
            Assert.IsTrue(expectedDataSize >= realSize);

            //Simulate sending
            var data = lidgrenMsgSend.ReadBytes(lidgrenMsgSend.LengthBytes);
            var lidgrenMsgRecv = Client.CreateIncomingMessage(NetIncomingMessageType.Data, data);
            lidgrenMsgRecv.LengthBytes = lidgrenMsgSend.LengthBytes;

            msg.Recycle();

            //Deserialize
            var msgDes = Factory.Deserialize(lidgrenMsgRecv, Environment.TickCount);
        }

        [TestMethod]
        public void TestSerializeCompressThreadSafety()
        {
            const int iterations = 2000;

            var msgData = Factory.CreateNewMessageData<KerbalProtoMsgData>();
            msgData.Kerbal.KerbalName = "TEST";
            msgData.Kerbal.KerbalData = Encoding.UTF8.GetBytes(Resources.Jebediah_Kerman);
            msgData.Kerbal.NumBytes = msgData.Kerbal.KerbalData.Length;

            var msg = Factory.CreateNew<KerbalCliMsg>(msgData);

            Parallel.For(0, iterations, _ =>
            {
                try
                {
                    msg.Serialize(Client.CreateMessage());
                }
                catch (Exception ex)
                {
                    throw new AggregateException("Serialize failed under parallel load", ex);
                }
            });
        }

        [TestMethod]
        public void TestXmlSerializationUsesUtf8Declaration()
        {
            var serialized = LunaXmlSerializer.SerializeToXml(new XmlSerializationTestData { Value = "Test" });

            StringAssert.StartsWith(serialized, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        }

        public class XmlSerializationTestData
        {
            public string Value { get; set; }
        }
    }
}

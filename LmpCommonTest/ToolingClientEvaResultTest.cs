using System;
using LmpClient;
using LmpClient.Network;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass, DoNotParallelize]
    public class ToolingClientEvaResultTest
    {
        [TestInitialize] public void Setup()
        {
            ToolingClient.Clear(); NetworkSender.Sent.Clear();
            SettingsSystem.ServerSettings = new TestSettings { AgencyTooling = true };
            MainSystem.NetworkState = ClientState.Running;
            MainSystem.Singleton.ForceQuit = false;
            Funding.Instance = null; ResearchAndDevelopment.Instance = null;
           
        }
        [TestCleanup] public void Cleanup()
        {
            ToolingClient.Clear(); NetworkSender.Sent.Clear();
            SettingsSystem.ServerSettings = new TestSettings(); MainSystem.NetworkState = ClientState.Disconnected;
        }

        private static EconomyResult EvaRegistered(Guid requestId) => new EconomyResult { Operation = EconomyOperation.RegisterLaunch, Success = true, RequestId = requestId, VesselId = Guid.NewGuid() };

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void EvaRegistrationSuccessWhileIdleDoesNotDisconnect(bool withRequestId)
        {
            // An older server sends an empty request id; the current one sends the EVA vessel id. Neither is a launch.
            ToolingClient.Receive(EvaRegistered(withRequestId ? Guid.NewGuid() : Guid.Empty));
            ToolingClient.Tick();
            Assert.IsFalse(MainSystem.Singleton.ForceQuit);
        }
    }
}

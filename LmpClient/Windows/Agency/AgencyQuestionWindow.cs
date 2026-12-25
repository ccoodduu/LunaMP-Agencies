using LmpClient.Base;
using LmpClient.Extensions;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using LmpCommon.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    /// <summary>
    /// Another agency wants to dock with a vessel of ours, or a player wants to join our agency. The window of the agencies has the same questions, but nobody
    /// has it open at that moment.
    /// </summary>
    public class AgencyQuestionWindow : Window<AgencyQuestionWindow>
    {
        private const float WindowWidth = 340;
        private const float WindowHeight = 90;

        private class Question
        {
            public string Id;
            public Func<string> Text;
            public string Yes, No;
            public Action<bool> Answer;
        }

        private readonly HashSet<string> _answered = new HashSet<string>();
        private readonly AnswerKeys _keys = new AnswerKeys();
        private Question _question;

        private static AgencyWindowText Text => LocalizationContainer.AgencyWindowText;
        private static AgencySystem System => AgencySystem.Singleton;

        public override bool Display
        {
            get => _question != null;
            set { }
        }

        public override void Update()
        {
            base.Update();
            if (MainSystem.NetworkState < ClientState.Running)
            {
                _question = null;
                _answered.Clear();
                return;
            }

            var next = Docking() ?? Joining();
            if (next?.Id != _question?.Id) _question = next;
            var answer = _keys.Read(_question?.Id);
            if (answer != null) Answer(answer.Value);
        }

        private Question Docking()
        {
            if (!AgencySystem.OwnershipEnabled) return null;
            var requests = System.PendingDockRequests.Where(r => r.ExpiresUtcTicks > DateTime.UtcNow.Ticks && !_answered.Contains(r.RequestId.ToString())).ToArray();
            if (requests.Length == 0) return null;
            var vessels = System.GetOwnershipSnapshot();
            var request = requests.FirstOrDefault(r => vessels.TryGetValue(r.TargetVesselId, out var target) && target.OwnerAgencyId == System.MyAgencyId);
            if (request == null) return null;
            var ship = FlightGlobals.FindVessel(request.TargetVesselId);
            return new Question
            {
                Id = request.RequestId.ToString(),
                Text = () => string.Format(Text.AsksToDock, request.RequesterName, ship ? ship.ReadableName() : Text.YourVessel, SecondsUntil(request.ExpiresUtcTicks)),
                Yes = Text.AllowOnce,
                No = Text.Decline,
                Answer = yes => System.MessageSender.RespondDock(request.RequestId, yes)
            };
        }

        private Question Joining()
        {
            if (!System.AmIOwnerOfMine()) return null;
            JoinRequestInfo request;
            lock (System.RequestsLock)
                request = System.PendingIncomingRequests.FirstOrDefault(r => r.AgencyId == System.MyAgencyId && !_answered.Contains(r.PlayerUniqueId + r.RequestedUtcTicks));
            if (request == null) return null;
            return new Question
            {
                Id = request.PlayerUniqueId + request.RequestedUtcTicks,
                Text = () => string.Format(Text.AsksToJoin, request.PlayerDisplayName),
                Yes = Text.Approve,
                No = Text.Reject,
                Answer = yes =>
                {
                    if (yes) System.MessageSender.SendApproveJoin(request.AgencyId, request.PlayerUniqueId);
                    else System.MessageSender.SendRejectJoin(request.AgencyId, request.PlayerUniqueId);
                }
            };
        }

        private static int SecondsUntil(long ticks) => Math.Max(0, (int)Math.Ceiling(TimeSpan.FromTicks(ticks - DateTime.UtcNow.Ticks).TotalSeconds));

        private void Answer(bool yes)
        {
            _question.Answer(yes);
            _answered.Add(_question.Id);
            _question = null;
        }

        /// <summary>The window of the agencies still has it</summary>
        protected override void OnCloseButton()
        {
            if (_question != null) _answered.Add(_question.Id);
            _question = null;
        }

        protected override void DrawGui() =>
            WindowRect = FixWindowPos(GUILayout.Window(6746 + MainSystem.WindowOffset, WindowRect, DrawContent, Text.Question, LayoutOptions));

        public override void SetStyles()
        {
            WindowRect = PlaceOfQuestion(WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
            LayoutOptions = new[] { GUILayout.Width(WindowWidth), GUILayout.MinHeight(WindowHeight) };
        }

        protected override void DrawWindowContent(int windowId)
        {
            var question = _question;
            if (question == null) return;
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);
            GUILayout.Label(question.Text());
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_keys.WithYes(question.Yes))) Answer(true);
            else if (GUILayout.Button(_keys.WithNo(question.No))) Answer(false);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }
    }
}

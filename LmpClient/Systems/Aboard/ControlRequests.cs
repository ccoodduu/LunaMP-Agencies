using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.VesselFlightPlanSys;
using LmpCommon.Aboard;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// A player aboard asks the pilot for the controls or for a role. Only the pilot's game knows whether the pilot is there, so it decides when the time is over.
    /// </summary>
    public class ControlRequests : SubSystem<AboardSystem>
    {
        /// <summary>
        /// The answer of the pilot's game may take this long
        /// </summary>
        private const float Patience = 5;

        private const float StickNoise = 0.01f;

        private static AboardText Text => LocalizationContainer.AboardText;

        private class Question
        {
            public AboardRole Role;
            public float AskedAt;
            public PopupDialog Dialog;
        }

        private readonly AnswerKeys _keys = new AnswerKeys(true);
        private readonly Dictionary<string, Question> _questions = new Dictionary<string, Question>();
        private readonly FlightCtrlState _sticks = new FlightCtrlState();
        private float _touchedAt;

        private string _askedPilot;
        private AboardRole _askedRole;
        private Guid _askedVessel;
        private float _askedAt;
        private ScreenMessage _countdown;

        /// <summary>
        /// How long the pilot has to answer us, or null when we did not ask
        /// </summary>
        public int? SecondsLeft => _askedPilot == null ? (int?)null : ControlRequest.SecondsLeft(_askedAt, Time.realtimeSinceStartup);

        public void Ask(AboardRole role)
        {
            if (System.Pilot == null || System.IsPilot || _askedPilot != null) return;

            _askedPilot = System.Pilot;
            _askedRole = role;
            _askedVessel = FlightGlobals.ActiveVessel.id;
            _askedAt = Time.realtimeSinceStartup;
            System.MessageSender.SendControlRequest(_askedVessel, role);
        }

        public void WasAsked(string playerName, AboardRole role)
        {
            Close(playerName);
            var question = new Question { Role = role, AskedAt = Time.realtimeSinceStartup };
            string Countdown()
            {
                var left = ControlRequest.SecondsLeft(question.AskedAt, Time.realtimeSinceStartup);
                return ControlRequest.SucceedsWithoutAnswer(question.AskedAt, _touchedAt)
                    ? string.Format(role == AboardRole.Pilot ? Text.WillFly : Text.WillHaveRole, playerName, left, RoleControls.NameOf(role))
                    : string.Format(Text.NothingChanges, left);
            }

            question.Dialog = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpControlRequest" + playerName, string.Format(role == AboardRole.Pilot ? Text.AsksForControls : Text.AsksForRole, playerName, RoleControls.NameOf(role)), Text.CoPilot, HighLogic.UISkin,
                    new DialogGUILabel(Countdown, true),
                    new DialogGUIButton($"{Text.Give} ({AnswerKeys.Yes})", () => Answer(playerName, role, true, false)),
                    new DialogGUIButton($"{Text.Keep} ({AnswerKeys.No})", () => Answer(playerName, role, false, false))),
                true, HighLogic.UISkin, false);
            _questions[playerName] = question;
        }

        public void Answer(string playerName, AboardRole role, bool give, bool timeIsOver)
        {
            Close(playerName);
            if (!System.IsPilot) return;
            if (give) VesselFlightPlanSystem.Singleton.SendOwnPlans();
            System.MessageSender.SendControlAnswer(FlightGlobals.ActiveVessel.id, playerName, role, give, timeIsOver);
        }

        public void WasRefused(bool timeIsOver)
        {
            // Without a question the pilot took a role back, and that is told where the role ends.
            if (_askedPilot != null)
                End(timeIsOver ? string.Format(Text.IsFlying, _askedPilot)
                    : _askedRole == AboardRole.Pilot ? Text.ControlsRefused : string.Format(Text.RoleRefused, RoleControls.NameOf(_askedRole)));
        }

        public void Update()
        {
            if (!System.IsPilot || Input.anyKey || SticksMoved()) _touchedAt = Time.realtimeSinceStartup;

            var oldest = _questions.OrderBy(q => q.Value.AskedAt).FirstOrDefault();
            var answer = _keys.Read(oldest.Value != null);
            if (answer != null) Answer(oldest.Key, oldest.Value.Role, answer.Value, false);

            foreach (var question in _questions.ToList())
            {
                if (!System.IsPilot || !System.Others.ContainsKey(question.Key))
                {
                    Close(question.Key);
                }
                else if (ControlRequest.SecondsLeft(question.Value.AskedAt, Time.realtimeSinceStartup) == 0)
                {
                    var give = ControlRequest.SucceedsWithoutAnswer(question.Value.AskedAt, _touchedAt);
                    LunaLog.Log($"[LMP]: No answer to {question.Key}, who asked for {question.Value.Role}. Given: {give}");
                    Answer(question.Key, question.Value.Role, give, true);
                    if (give) LunaScreenMsg.PostScreenMessage(string.Format(question.Value.Role == AboardRole.Pilot ? Text.ControlsWereGiven : Text.RoleWasGiven,
                        question.Key, RoleControls.NameOf(question.Value.Role)), 20f, ScreenMessageStyle.UPPER_CENTER);
                }
            }

            if (_askedPilot != null) WaitForAnswer();
        }

        private void WaitForAnswer()
        {
            if (FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.id != _askedVessel) End(null);
            else if (System.IsPilot) End(Text.YouHaveControls);
            else if (_askedRole != AboardRole.Pilot && System.Roles.IsOwn(_askedRole)) End(null);
            else if (System.Pilot != null && System.Pilot != _askedPilot) End(string.Format(Text.OtherHasControls, System.Pilot));
            else if (SecondsLeft > 0)
                ShowCountdown(_askedRole == AboardRole.Pilot ? string.Format(Text.YouAskedForControls, _askedPilot, SecondsLeft)
                    : string.Format(Text.YouAskedForRole, _askedPilot, RoleControls.NameOf(_askedRole), SecondsLeft));
            else if (Time.realtimeSinceStartup > _askedAt + ControlRequest.AnswerTime + Patience) End(string.Format(Text.NoAnswer, _askedPilot));
        }

        private void ShowCountdown(string text)
        {
            if (_countdown != null && _countdown.message != text) _countdown.duration = 0f;
            _countdown = LunaScreenMsg.PostScreenMessage(text, 1f, ScreenMessageStyle.UPPER_CENTER);
        }

        private void End(string message)
        {
            _askedPilot = null;
            if (_countdown != null) _countdown.duration = 0f;
            _countdown = null;
            if (message != null) LunaScreenMsg.PostScreenMessage(message, 5f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void Clear()
        {
            End(null);
            foreach (var player in _questions.Keys.ToList()) Close(player);
        }

        private void Close(string playerName)
        {
            if (!_questions.TryGetValue(playerName, out var question)) return;

            _questions.Remove(playerName);
            if (question.Dialog != null) question.Dialog.Dismiss();
        }

        private bool SticksMoved()
        {
            var now = FlightInputHandler.state;
            if (now == null) return false;

            bool Moved(float one, float other) => Mathf.Abs(one - other) > StickNoise;
            var moved = Moved(now.pitch, _sticks.pitch) || Moved(now.yaw, _sticks.yaw) || Moved(now.roll, _sticks.roll) ||
                        Moved(now.X, _sticks.X) || Moved(now.Y, _sticks.Y) || Moved(now.Z, _sticks.Z) || Moved(now.mainThrottle, _sticks.mainThrottle) ||
                        Moved(now.wheelSteer, _sticks.wheelSteer) || Moved(now.wheelThrottle, _sticks.wheelThrottle);
            if (moved) _sticks.CopyFrom(now);
            return moved;
        }
    }
}

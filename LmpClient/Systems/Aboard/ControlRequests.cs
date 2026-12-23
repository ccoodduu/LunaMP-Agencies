using LmpClient.Base;
using LmpCommon.Aboard;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// A player aboard asks the pilot for the controls. Only the pilot's game knows whether the pilot is there, so it decides when the time is over.
    /// </summary>
    public class ControlRequests : SubSystem<AboardSystem>
    {
        /// <summary>
        /// The answer of the pilot's game may take this long
        /// </summary>
        private const float Patience = 5;

        private const float StickNoise = 0.01f;

        private class Question
        {
            public float AskedAt;
            public PopupDialog Dialog;
        }

        private readonly Dictionary<string, Question> _questions = new Dictionary<string, Question>();
        private readonly FlightCtrlState _sticks = new FlightCtrlState();
        private float _touchedAt;

        private string _askedPilot;
        private Guid _askedVessel;
        private float _askedAt;
        private ScreenMessage _countdown;

        /// <summary>
        /// How long the pilot has to answer us, or null when we did not ask
        /// </summary>
        public int? SecondsLeft => _askedPilot == null ? (int?)null : ControlRequest.SecondsLeft(_askedAt, Time.realtimeSinceStartup);

        public void Ask()
        {
            if (System.Pilot == null || System.IsPilot || _askedPilot != null) return;

            _askedPilot = System.Pilot;
            _askedVessel = FlightGlobals.ActiveVessel.id;
            _askedAt = Time.realtimeSinceStartup;
            System.MessageSender.SendControlRequest(_askedVessel);
        }

        public void WasAsked(string playerName)
        {
            Close(playerName);
            var question = new Question { AskedAt = Time.realtimeSinceStartup };
            string Countdown() => $"{ControlRequest.SecondsLeft(question.AskedAt, Time.realtimeSinceStartup)} s to answer. Without an answer " +
                                  (ControlRequest.SucceedsWithoutAnswer(question.AskedAt, _touchedAt)
                                      ? $"{playerName} flies. Touch any key and you keep them."
                                      : "you keep them, because you are flying.");

            question.Dialog = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.7f), new Vector2(0.5f, 0.7f),
                new MultiOptionDialog("LmpControlRequest" + playerName, $"{playerName} asks for the controls.", "Co-pilot", HighLogic.UISkin,
                    new DialogGUILabel(Countdown, true),
                    new DialogGUIButton("Give", () => Answer(playerName, true, false)),
                    new DialogGUIButton("Keep", () => Answer(playerName, false, false))),
                true, HighLogic.UISkin, false);
            _questions[playerName] = question;
        }

        public void Answer(string playerName, bool give, bool timeIsOver)
        {
            Close(playerName);
            if (System.IsPilot) System.MessageSender.SendControlAnswer(FlightGlobals.ActiveVessel.id, playerName, give, timeIsOver);
        }

        public void WasRefused(bool timeIsOver) => End(timeIsOver ? $"{_askedPilot} did not answer, but is flying." : "The pilot does not give you the controls.");

        public void Update()
        {
            if (!System.IsPilot || Input.anyKey || SticksMoved()) _touchedAt = Time.realtimeSinceStartup;

            foreach (var question in _questions.ToList())
            {
                if (!System.IsPilot || !System.Others.ContainsKey(question.Key))
                {
                    Close(question.Key);
                }
                else if (ControlRequest.SecondsLeft(question.Value.AskedAt, Time.realtimeSinceStartup) == 0)
                {
                    var give = ControlRequest.SucceedsWithoutAnswer(question.Value.AskedAt, _touchedAt);
                    LunaLog.Log($"[LMP]: No answer to {question.Key}, who asked for the controls. Given: {give}");
                    Answer(question.Key, give, true);
                    if (give) LunaScreenMsg.PostScreenMessage($"{question.Key} asked for the controls and got them.", 20f, ScreenMessageStyle.UPPER_CENTER);
                }
            }

            if (_askedPilot != null) WaitForAnswer();
        }

        private void WaitForAnswer()
        {
            if (FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.id != _askedVessel) End(null);
            else if (System.IsPilot) End("You have the controls.");
            else if (System.Pilot != null && System.Pilot != _askedPilot) End($"{System.Pilot} has the controls now.");
            else if (SecondsLeft > 0) ShowCountdown($"You asked {_askedPilot} for the controls: {SecondsLeft} s to answer.");
            else if (Time.realtimeSinceStartup > _askedAt + ControlRequest.AnswerTime + Patience) End($"The game of {_askedPilot} does not answer.");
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

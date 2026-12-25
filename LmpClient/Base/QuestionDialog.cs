using System;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// A question in one of KSP's own windows, which the keys answer too
    /// </summary>
    public class QuestionDialog
    {
        private static readonly Vector2 Place = new Vector2(0.5f, 0.7f);

        private readonly AnswerKeys _keys = new AnswerKeys(true);
        private PopupDialog _dialog;
        private int _asked;
        private Callback _doIt, _leaveIt;

        public bool IsOpen => _dialog;

        /// <param name="countdown">Is read all the time, or null</param>
        public void Ask(string name, string title, string text, string yes, Callback doIt, string no, Callback leaveIt, Func<string> countdown = null)
        {
            Close();
            _doIt = doIt;
            _leaveIt = leaveIt;
            _asked++;
            var content = new List<DialogGUIBase>();
            if (countdown != null) content.Add(new DialogGUILabel(countdown, true));
            content.Add(new DialogGUIButton(() => _keys.WithYes(yes), doIt, -1, -1, true));
            content.Add(new DialogGUIButton(() => _keys.WithNo(no), leaveIt, -1, -1, true));
            _dialog = PopupDialog.SpawnPopupDialog(Place, Place, new MultiOptionDialog(name, text, title, HighLogic.UISkin, content.ToArray()), true, HighLogic.UISkin, false);
        }

        public void Close()
        {
            if (_dialog) _dialog.Dismiss();
            _dialog = null;
        }

        /// <summary>
        /// Called in every frame
        /// </summary>
        public void ReadKeys()
        {
            var answer = _keys.Read(IsOpen ? _asked.ToString() : null);
            if (answer == null) return;

            Close();
            if (answer.Value) _doIt();
            else _leaveIt();
        }
    }
}

using System;

namespace LmpCommon.Voice
{
    /// <summary>
    /// What the player wants in this moment
    /// </summary>
    public struct VoiceWishes
    {
        /// <summary>Empty for the one that Windows prefers</summary>
        public string Microphone;
        public bool OpenMicrophone;
        /// <summary>In decibels, for the open microphone</summary>
        public float Threshold;
        public bool HoldsKey;
        /// <summary>The player looks at the game and not at another program</summary>
        public bool HasFocus;
        public bool OnlyMyAgency;
    }

    public enum MicrophoneProblem
    {
        None,
        /// <summary>The chosen one is not plugged in, or there is none at all</summary>
        Missing,
        /// <summary>It does not open, or nothing comes from it</summary>
        Silent,
    }

    /// <summary>
    /// Keeps the microphone open, and gives on only what the others may hear: from the moment on in which the player begins to talk.
    /// </summary>
    public class VoiceInput
    {
        /// <summary>
        /// Players let go of the key while they say the last word
        /// </summary>
        public const double SecondsAfterKey = 0.2;

        public const double SecondsUntilNextTry = 5;

        /// <summary>
        /// Who refuses once refuses again. Each try can make the game stand still for a moment.
        /// </summary>
        public const double MostSecondsUntilNextTry = 300;

        /// <summary>
        /// A headset without wires needs a while until it begins
        /// </summary>
        public const double SecondsToBegin = 5;

        public const double SecondsStandingStill = 1;

        private const double SecondsBetweenPieces = 0.3;

        private readonly IMicrophone _microphone;
        private readonly Func<int, IRecorder> _startRecorder;
        private readonly Action<string> _log;

        private IRecorder _recorder;
        private string _name;
        private double _nextTry;
        private double _wait = SecondsUntilNextTry;

        private int _position;
        private double _movedAt;
        private bool _works;

        private double _keyHeldAt = double.MinValue;
        private bool _listens;
        private bool _onlyMyAgency;
        private double _readAt;

        /// <param name="startRecorder">For a microphone with the given samples per second</param>
        public VoiceInput(IMicrophone microphone, Func<int, IRecorder> startRecorder, Action<string> log)
        {
            _microphone = microphone;
            _startRecorder = startRecorder;
            _log = log;
        }

        public bool IsOpen => _recorder != null;

        /// <summary>
        /// The others hear the player right now
        /// </summary>
        public bool IsSending { get; private set; }

        public MicrophoneProblem Problem { get; private set; }

        public float Decibels => _recorder?.Decibels ?? VoiceRecorder.Silence;

        /// <param name="now">Seconds of a clock that also runs while the game stands still</param>
        public void Update(double now, VoiceWishes wishes)
        {
            KeepOpen(now, wishes.Microphone ?? string.Empty);
            if (IsOpen) Listen(now, wishes);
        }

        public void Close()
        {
            if (!IsOpen) return;
            EndSpeech();
            _recorder.Stop();
            _recorder = null;
            _microphone.Close();
        }

        private void KeepOpen(double now, string name)
        {
            if (_name != name)
            {
                Close();
                _name = name;
                _nextTry = now;
                _wait = SecondsUntilNextTry;
                Problem = MicrophoneProblem.None;
            }

            if (IsOpen && Works(now)) return;
            Close();
            if (now < _nextTry) return;

            switch (_microphone.Open(_name))
            {
                case MicrophoneAnswer.Opened:
                    StartRecorder();
                    _position = _microphone.Position;
                    _movedAt = now;
                    _works = false;
                    WaitLonger(now);
                    break;
                case MicrophoneAnswer.Missing:
                    // Looking whether it is back costs little, and the player waits for it.
                    Problem = MicrophoneProblem.Missing;
                    _nextTry = now + SecondsUntilNextTry;
                    break;
                default:
                    IsSilent();
                    WaitLonger(now);
                    break;
            }
        }

        private void StartRecorder()
        {
            try
            {
                _recorder = _startRecorder(_microphone.Rate);
            }
            finally
            {
                // Otherwise the computer would go on recording although voice is off.
                if (_recorder == null) _microphone.Close();
            }
        }

        private bool Works(double now)
        {
            if (!_microphone.IsOpen || _recorder.HasFailed) return false;

            var position = _microphone.Position;
            if (position != _position)
            {
                _position = position;
                _movedAt = now;
                if (_works) return true;

                _works = true;
                _wait = SecondsUntilNextTry;
                _nextTry = now + SecondsUntilNextTry;
                Problem = MicrophoneProblem.None;
                return true;
            }

            if (now <= _movedAt + (_works ? SecondsStandingStill : SecondsToBegin)) return true;
            if (!_works) IsSilent();
            return false;
        }

        private void IsSilent()
        {
            if (Problem != MicrophoneProblem.Silent) _log("The microphone gives no sound. Windows may not allow it to the game");
            Problem = MicrophoneProblem.Silent;
        }

        private void WaitLonger(double now)
        {
            _nextTry = now + _wait;
            _wait = Math.Min(_wait * 2, MostSecondsUntilNextTry);
        }

        private void Listen(double now, VoiceWishes wishes)
        {
            if (wishes.HoldsKey) _keyHeldAt = now;
            var may = wishes.HasFocus && (wishes.OpenMicrophone || now <= _keyHeldAt + SecondsAfterKey);
            if (!may || _onlyMyAgency != wishes.OnlyMyAgency) EndSpeech();
            if (!may)
            {
                _microphone.Skip();
                return;
            }

            if (!_listens)
            {
                // Not even the last frame: the game may have stood still for a second, and what was said meanwhile was not for the others.
                _microphone.Skip();
                _listens = true;
                _onlyMyAgency = wishes.OnlyMyAgency;
                _readAt = double.MinValue;
            }

            var piece = _recorder.NewPiece();
            for (; _microphone.Read(piece); piece = _recorder.NewPiece())
            {
                _recorder.Add(piece, wishes.OpenMicrophone ? wishes.Threshold : (float?)null, _onlyMyAgency);
                _readAt = now;
            }

            _recorder.Discard(piece);
            IsSending = now <= _readAt + SecondsBetweenPieces && (!wishes.OpenMicrophone || _recorder.Sends);
        }

        private void EndSpeech()
        {
            IsSending = false;
            if (!_listens) return;
            _listens = false;
            _recorder.EndSpeech();
        }
    }
}

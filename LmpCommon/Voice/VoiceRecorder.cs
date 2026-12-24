using System;
using System.Collections.Generic;

namespace LmpCommon.Voice
{
    /// <summary>
    /// Makes messages out of what the microphone hears. With an open microphone only while somebody speaks.
    /// </summary>
    public class VoiceRecorder
    {
        /// <param name="number">Of the first frame</param>
        /// <param name="speechBegins">Nothing was sent just before</param>
        public delegate void Send(ushort number, bool speechBegins, byte[][] frames);

        /// <summary>
        /// The microphone stays open for this many frames after the last loud one, so that the end of a word is not cut off
        /// </summary>
        public const int Tail = 20;

        /// <summary>
        /// The frames before the first loud one, for the beginning of a word
        /// </summary>
        public const int Head = 3;

        private readonly IVoiceEncoder _encoder;
        private readonly Send _send;
        private readonly float[] _frame = new float[VoiceFormat.FrameSamples];
        private readonly Queue<float[]> _before = new Queue<float[]>();
        private readonly List<byte[]> _message = new List<byte[]>();

        private int _filled;
        private double _position;
        private float _last;
        private int _tail;
        private ushort _number;
        private bool _speechBegins = true;

        public VoiceRecorder(IVoiceEncoder encoder, Send send, ushort firstNumber)
        {
            _encoder = encoder;
            _send = send;
            _number = firstNumber;
        }

        /// <summary>
        /// How loud the last frame was, in decibels: 0 is the loudest that there is
        /// </summary>
        public float Decibels { get; private set; } = Silence;

        public const float Silence = -90;

        public bool Sends => !_speechBegins;

        /// <param name="threshold">In decibels, or null to send everything</param>
        public void Add(float[] samples, int count, int rate, float? threshold)
        {
            var step = (double)rate / VoiceFormat.SampleRate;
            for (var i = 0; i < count; i++)
            {
                for (; _position < 1; _position += step)
                {
                    _frame[_filled++] = _last + (samples[i] - _last) * (float)_position;
                    if (_filled < _frame.Length) continue;
                    _filled = 0;
                    EndFrame(threshold);
                }

                _position -= 1;
                _last = samples[i];
            }
        }

        /// <summary>
        /// The player let go of the key
        /// </summary>
        public void End()
        {
            EndSpeech();
            _filled = 0;
            _tail = 0;
            _before.Clear();
            Decibels = Silence;
        }

        private void EndSpeech()
        {
            Flush();
            _speechBegins = true;
        }

        private void EndFrame(float? threshold)
        {
            Decibels = Loudness(_frame);
            if (threshold is float least)
            {
                if (Decibels >= least) _tail = Tail + 1;
                if (_tail == 0)
                {
                    EndSpeech();
                    var old = _before.Count < Head ? new float[_frame.Length] : _before.Dequeue();
                    _frame.CopyTo(old, 0);
                    _before.Enqueue(old);
                    return;
                }

                _tail--;
                while (_before.Count > 0) Encode(_before.Dequeue());
            }

            Encode(_frame);
        }

        private void Encode(float[] frame)
        {
            _message.Add(_encoder.Encode(frame));
            if (_message.Count == VoiceFormat.MaxFrames) Flush();
        }

        private void Flush()
        {
            if (_message.Count == 0) return;
            _send(_number, _speechBegins, _message.ToArray());
            _number += (ushort)_message.Count;
            _speechBegins = false;
            _message.Clear();
        }

        private static float Loudness(float[] frame)
        {
            double sum = 0;
            foreach (var sample in frame) sum += sample * sample;
            return (float)Math.Max(Silence, 10 * Math.Log10(sum / frame.Length + 1e-12));
        }
    }
}

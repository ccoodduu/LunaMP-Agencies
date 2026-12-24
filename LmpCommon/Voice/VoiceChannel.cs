using System;

namespace LmpCommon.Voice
{
    /// <summary>
    /// One speaker: decodes the frames, and gives them the loudness, the direction and the sound of the place.
    /// </summary>
    internal class VoiceChannel
    {
        private const int FadeSamples = VoiceFormat.SampleRate / 1000 * 3;
        private const float SecondsToFollow = 0.05f;

        /// <summary>
        /// Silent frames in a row after which the player no longer counts as speaking. The first ones wait in the buffer.
        /// </summary>
        private const int LongestGap = JitterBuffer.LongestDelay + 3;

        private readonly JitterBuffer _buffer = new JitterBuffer();
        private readonly IVoiceDecoder _decoder;
        private readonly float[] _frame = new float[VoiceFormat.FrameSamples];
        private readonly RadioSound _radioSound = new RadioSound();

        private int _used = VoiceFormat.FrameSamples;
        private bool _sounds;
        private double _position;
        private float _before, _after;

        private float _left, _right, _radio;
        private bool _knowsPlace;
        private int _silent = LongestGap;

        public VoiceChannel(IVoiceDecoder decoder) => _decoder = decoder;

        public float Volume = 1;
        public VoicePlace Place = VoicePlace.OnRadio;

        public bool IsSpeaking => _silent < LongestGap;

        public void Receive(ushort number, bool speechBegins, byte[] frame)
        {
            _buffer.Push(number, speechBegins, frame);
            _silent = 0;
        }

        public void AddTo(float[] data, int channels, int rate)
        {
            if (!IsSpeaking)
            {
                _knowsPlace = false;
                return;
            }

            var level = Place.Level * Volume;
            var left = level * (float)Math.Sqrt(1 - Place.Pan);
            var right = level * (float)Math.Sqrt(1 + Place.Pan);
            var radio = Place.Radio ? 1f : 0f;
            var follow = _knowsPlace ? 1 - (float)Math.Exp(-1 / (SecondsToFollow * rate)) : 1;
            _knowsPlace = true;

            var step = (double)VoiceFormat.SampleRate / rate;
            for (var i = 0; i + channels <= data.Length; i += channels)
            {
                for (_position += step; _position >= 1; _position -= 1)
                {
                    _before = _after;
                    _after = Next();
                }

                _left += (left - _left) * follow;
                _right += (right - _right) * follow;
                _radio += (radio - _radio) * follow;

                var sample = _before + (_after - _before) * (float)_position;
                if (_radio > 0.001f) sample += (_radioSound.Filter(sample, rate) - sample) * _radio;

                if (channels == 1)
                {
                    data[i] += sample * (_left + _right) / 2;
                    continue;
                }

                data[i] += sample * _left;
                data[i + 1] += sample * _right;
            }
        }

        private float Next()
        {
            if (_used == _frame.Length)
            {
                _used = 0;
                Fill();
            }

            return _frame[_used++];
        }

        private void Fill()
        {
            var frame = _buffer.Pop();
            if (frame != null && _decoder.Decode(frame, _frame))
            {
                for (var i = 0; i < FadeSamples && !_sounds; i++) _frame[i] *= (float)i / FadeSamples;
                _sounds = true;
                _silent = 0;
                return;
            }

            // Before a silence the last sample fades out. A sudden step would click.
            var last = _sounds ? _after : 0;
            for (var i = 0; i < _frame.Length; i++) _frame[i] = i < FadeSamples ? last * (1 - (float)i / FadeSamples) : 0;
            _sounds = false;
            _silent++;
        }
    }

    /// <summary>
    /// Lets only 300 to 3000 Hz through, as a radio does
    /// </summary>
    internal class RadioSound
    {
        private const double LowestHz = 300;
        private const double HighestHz = 3000;

        private readonly SecondOrderFilter _low = new SecondOrderFilter(), _high = new SecondOrderFilter();
        private int _rate;

        public float Filter(float sample, int rate)
        {
            if (rate != _rate)
            {
                _rate = rate;
                _low.Set(LowestHz, rate, true);
                _high.Set(HighestHz, rate, false);
            }

            return _high.Filter(_low.Filter(sample));
        }
    }

    /// <summary>
    /// A Butterworth filter, 12 dB per octave
    /// </summary>
    internal class SecondOrderFilter
    {
        private double _b0, _b1, _b2, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        public void Set(double hertz, int rate, bool highPass)
        {
            var angle = 2 * Math.PI * hertz / rate;
            var cos = Math.Cos(angle);
            var alpha = Math.Sin(angle) / Math.Sqrt(2);
            var a0 = 1 + alpha;
            _b0 = (highPass ? 1 + cos : 1 - cos) / 2 / a0;
            _b1 = (highPass ? -(1 + cos) : 1 - cos) / a0;
            _b2 = _b0;
            _a1 = -2 * cos / a0;
            _a2 = (1 - alpha) / a0;
        }

        public float Filter(float sample)
        {
            var result = _b0 * sample + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1;
            _x1 = sample;
            _y2 = _y1;
            _y1 = result;
            return (float)result;
        }
    }
}

namespace LmpCommon.Voice
{
    /// <summary>
    /// Puts the frames of one speaker in order and evens out their arrival. Who plays them asks once per <see cref="VoiceFormat.FrameMs"/>.
    /// </summary>
    public class JitterBuffer
    {
        public const int ShortestDelay = 3;
        public const int LongestDelay = 12;

        /// <summary>
        /// Everything older than this is skipped at once, for example after the speaker's game stood still
        /// </summary>
        public const int MostAhead = 10;

        private const int Capacity = 64;
        private const int FramesUntilShorter = 250;
        private const int FramesUntilSkip = 100;

        /// <summary>
        /// A longer gap is not worth waiting for next time
        /// </summary>
        private const int LongestGap = 25;

        private readonly byte[][] _frames = new byte[Capacity][];
        private readonly bool[] _missed = new bool[Capacity];

        private bool _begun;
        private bool _playing;
        private ushort _next;

        /// <summary>
        /// In frames, from the next one to the newest
        /// </summary>
        private int _span;

        private int _waited;
        private int _silent;
        private int _holds;
        private int _sinceLate;
        private int _sinceSkip;
        private int _smallestSpan;

        /// <summary>
        /// How many frames gather before the first one is played
        /// </summary>
        public int Delay { get; private set; } = ShortestDelay;

        /// <param name="speechBegins">The speaker was silent before this frame. Without it, a frame after a gap was late.</param>
        public void Push(ushort number, bool speechBegins, byte[] frame)
        {
            var ahead = _begun ? (short)(number - _next) : Capacity;
            if (ahead <= -Capacity || ahead >= Capacity)
            {
                Clear();
                _begun = true;
                _next = number;
                ahead = 0;
            }
            else if (ahead < 0)
            {
                if (_playing || _span == 0 || _span - ahead > Capacity)
                {
                    if (!_missed[number % Capacity]) return;
                    _missed[number % Capacity] = false;
                    BeLater();
                    if (_playing) _holds++;
                    return;
                }

                _next = number;
                _span -= ahead;
                ahead = 0;
            }

            if (!_playing && _span == 0)
            {
                // What was lost would have been silent anyway.
                if (!speechBegins && _silent <= LongestGap && _silent > ahead) BeLater();
                _waited = 0;
                _next = number;
                ahead = 0;
            }

            _frames[number % Capacity] = frame;
            if (ahead >= _span) _span = ahead + 1;
        }

        /// <summary>
        /// The next frame, or null for silence
        /// </summary>
        public byte[] Pop()
        {
            if (!_playing)
            {
                _silent++;
                if (_span == 0 || _span < Delay && _waited++ < Delay) return null;
                _playing = true;
                _holds = 0;
                WatchAnew();
            }

            if (_span == 0)
            {
                _playing = false;
                _silent = 1;
                return null;
            }

            if (_holds > 0)
            {
                _holds--;
                if (_span < Delay) return null;
            }

            while (_span > Delay + MostAhead) Take();
            if (++_sinceLate > FramesUntilShorter)
            {
                _sinceLate = 0;
                if (Delay > ShortestDelay) Delay--;
            }

            if (_span < _smallestSpan) _smallestSpan = _span;
            if (++_sinceSkip > FramesUntilSkip)
            {
                for (var tooMany = _smallestSpan - Delay; tooMany > 0; tooMany--) Take();
                WatchAnew();
            }

            return Take();
        }

        private byte[] Take()
        {
            var place = _next % Capacity;
            var frame = _frames[place];
            _frames[place] = null;
            _missed[place] = frame == null;
            _next++;
            _span--;
            return frame;
        }

        private void WatchAnew()
        {
            _smallestSpan = int.MaxValue;
            _sinceSkip = 0;
        }

        /// <summary>
        /// Only by one frame, however late it was. A slow connection does it again and again, but the speaker's game may have stood still just once.
        /// </summary>
        private void BeLater()
        {
            _sinceLate = 0;
            if (Delay < LongestDelay) Delay++;
        }

        private void Clear()
        {
            for (var i = 0; i < Capacity; i++)
            {
                _frames[i] = null;
                _missed[i] = false;
            }

            _span = 0;
            _playing = false;
        }
    }
}

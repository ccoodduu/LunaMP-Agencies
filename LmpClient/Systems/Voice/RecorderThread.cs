using LmpCommon.Voice;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// Encodes beside the game's main loop, where it would cost a millisecond or two of a frame.
    /// </summary>
    internal class RecorderThread
    {
        private readonly BlockingCollection<Piece> _pieces = new BlockingCollection<Piece>();
        private readonly ConcurrentQueue<float[]> _free = new ConcurrentQueue<float[]>();
        private readonly VoiceRecorder _recorder;
        private readonly int _rate;

        private struct Piece
        {
            /// <summary>Null when the player let go of the key</summary>
            public float[] Samples;
            public float? Threshold;
        }

        public RecorderThread(VoiceRecorder.Send send, int rate)
        {
            _rate = rate;
            _recorder = new VoiceRecorder(new OpusVoiceEncoder(), send, (ushort)new Random().Next(ushort.MaxValue));
            new Thread(Run) { IsBackground = true, Name = "LMP voice" }.Start();
        }

        public float Decibels => _recorder.Decibels;

        public bool Sends => _recorder.Sends;

        public bool HasFailed { get; private set; }

        /// <summary>
        /// 10 ms, to fill and give to <see cref="Add"/>
        /// </summary>
        public float[] NewPiece() => _free.TryDequeue(out var samples) ? samples : new float[_rate / 100];

        public void Discard(float[] samples) => _free.Enqueue(samples);

        public void Add(float[] samples, float? threshold) => _pieces.Add(new Piece { Samples = samples, Threshold = threshold });

        public void EndSpeech() => _pieces.Add(new Piece());

        public void Stop() => _pieces.CompleteAdding();

        private void Run()
        {
            try
            {
                foreach (var piece in _pieces.GetConsumingEnumerable())
                {
                    if (piece.Samples == null)
                    {
                        _recorder.End();
                        continue;
                    }

                    _recorder.Add(piece.Samples, piece.Samples.Length, _rate, piece.Threshold);
                    _free.Enqueue(piece.Samples);
                }
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Voice begins anew after an error: {e}");
                HasFailed = true;
            }
        }
    }
}

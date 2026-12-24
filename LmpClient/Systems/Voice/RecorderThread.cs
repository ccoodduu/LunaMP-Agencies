using LmpCommon.Voice;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// Encodes beside the game's main loop, where it would cost a millisecond or two of a frame.
    /// </summary>
    internal class RecorderThread : IRecorder
    {
        private readonly BlockingCollection<Piece> _pieces = new BlockingCollection<Piece>();
        private readonly ConcurrentQueue<float[]> _free = new ConcurrentQueue<float[]>();
        private readonly VoiceRecorder _recorder;
        private readonly int _rate;
        private bool _onlyMyAgency;

        private struct Piece
        {
            /// <summary>Null when the player let go of the key</summary>
            public float[] Samples;
            public float? Threshold;
            public bool OnlyMyAgency;
        }

        public delegate void Send(ushort number, bool speechBegins, bool onlyMyAgency, byte[][] frames);

        public RecorderThread(Send send, int rate)
        {
            _rate = rate;
            _recorder = new VoiceRecorder(new OpusVoiceEncoder(), (number, begins, frames) => send(number, begins, _onlyMyAgency, frames),
                (ushort)new Random().Next(ushort.MaxValue));
            new Thread(Run) { IsBackground = true, Name = "LMP voice" }.Start();
        }

        public float Decibels => _recorder.Decibels;

        public bool Sends => _recorder.Sends;

        public bool HasFailed { get; private set; }

        public float[] NewPiece() => _free.TryDequeue(out var samples) ? samples : new float[_rate / 100];

        public void Discard(float[] samples) => _free.Enqueue(samples);

        public void Add(float[] samples, float? threshold, bool onlyMyAgency) =>
            _pieces.Add(new Piece { Samples = samples, Threshold = threshold, OnlyMyAgency = onlyMyAgency });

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

                    _onlyMyAgency = piece.OnlyMyAgency;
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

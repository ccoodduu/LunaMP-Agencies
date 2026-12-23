using Concentus;
using Concentus.Enums;
using Concentus.Structs;
using LmpCommon.Voice;
using System;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// The Opus codec for one speaker. The classes are made directly, because the factory of Concentus looks for a native library first.
    /// </summary>
#pragma warning disable CS0618
    public class OpusVoiceEncoder : IVoiceEncoder
    {
        /// <summary>
        /// From 0 to 10. More sounds hardly better at this rate, but takes longer
        /// </summary>
        private const int Effort = 5;

        private readonly OpusEncoder _encoder = new OpusEncoder(VoiceFormat.SampleRate, 1, OpusApplication.OPUS_APPLICATION_VOIP)
        {
            Bitrate = VoiceFormat.BitRate,
            Complexity = Effort,
            SignalType = OpusSignal.OPUS_SIGNAL_VOICE,
            UseVBR = true,
            UseConstrainedVBR = true
        };

        private readonly byte[] _bytes = new byte[VoiceFormat.MaxFrameBytes];

        public byte[] Encode(float[] samples)
        {
            var length = _encoder.Encode(new ReadOnlySpan<float>(samples), samples.Length, new Span<byte>(_bytes), _bytes.Length);
            var frame = new byte[length];
            Array.Copy(_bytes, frame, length);
            return frame;
        }
    }

    public class OpusVoiceDecoder : IVoiceDecoder
    {
        private readonly OpusDecoder _decoder = new OpusDecoder(VoiceFormat.SampleRate, 1);

        public bool Decode(byte[] frame, float[] samples)
        {
            try
            {
                return _decoder.Decode(new ReadOnlySpan<byte>(frame), new Span<float>(samples), samples.Length, false) == samples.Length;
            }
            catch (Exception e) when (e is OpusException || e is ArgumentException || e is IndexOutOfRangeException)
            {
                // Another player sent something that is not from this codec.
                return false;
            }
        }
    }
#pragma warning restore CS0618
}

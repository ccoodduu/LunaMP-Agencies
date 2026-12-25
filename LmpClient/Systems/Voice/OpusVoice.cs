using Concentus;
using Concentus.Enums;
using Concentus.Structs;
using LmpCommon.Voice;
using System;
using System.Runtime.CompilerServices;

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

        static OpusVoiceEncoder() => OpusArrays.Lend();

        public byte[] Encode(float[] samples)
        {
            int length;
            ScratchArrays.Begin();
            try
            {
                length = _encoder.Encode(new ReadOnlySpan<float>(samples), samples.Length, new Span<byte>(_bytes), _bytes.Length);
            }
            finally
            {
                ScratchArrays.End();
            }

            var frame = new byte[length];
            Array.Copy(_bytes, frame, length);
            return frame;
        }
    }

    public class OpusVoiceDecoder : IVoiceDecoder
    {
        private readonly OpusDecoder _decoder = new OpusDecoder(VoiceFormat.SampleRate, 1);

        static OpusVoiceDecoder() => OpusArrays.Lend();

        public bool Decode(byte[] frame, float[] samples)
        {
            ScratchArrays.Begin();
            try
            {
                return _decoder.Decode(new ReadOnlySpan<byte>(frame), new Span<float>(samples), samples.Length, false) == samples.Length;
            }
            catch (Exception)
            {
                // Another player sent something that is not from this codec, and it can fail anywhere in there.
                return false;
            }
            finally
            {
                ScratchArrays.End();
            }
        }
    }

    /// <summary>
    /// Concentus needs 70 KB of arrays to encode a frame, 50 times a second. The changed one that we have asks here for them, see tools/concentus.
    /// KSP loads only one library of each name. When another mod brings the original one, voice works all the same and makes its arrays itself.
    /// </summary>
    internal static class OpusArrays
    {
        public static void Lend()
        {
            try
            {
                LendToScratch();
            }
            catch (TypeLoadException)
            {
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)] // a missing type is found when the method that names it is compiled
        private static void LendToScratch()
        {
            Scratch.Byte = ScratchArrays.New<byte>;
            Scratch.SByte = ScratchArrays.New<sbyte>;
            Scratch.Int16 = ScratchArrays.New<short>;
            Scratch.Int32 = ScratchArrays.New<int>;
            Scratch.Int64 = ScratchArrays.New<long>;
            Scratch.Single = ScratchArrays.New<float>;
        }
    }
#pragma warning restore CS0618
}

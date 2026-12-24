namespace LmpCommon.Voice
{
    public interface IVoiceEncoder
    {
        /// <summary>
        /// Turns <see cref="VoiceFormat.FrameSamples"/> samples into at most <see cref="VoiceFormat.MaxFrameBytes"/> bytes
        /// </summary>
        byte[] Encode(float[] samples);
    }

    public interface IVoiceDecoder
    {
        /// <summary>
        /// Fills all <see cref="VoiceFormat.FrameSamples"/> samples. False when the frame is broken.
        /// </summary>
        bool Decode(byte[] frame, float[] samples);
    }
}

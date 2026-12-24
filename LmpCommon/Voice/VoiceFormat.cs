namespace LmpCommon.Voice
{
    /// <summary>
    /// How voice travels, see docs/design/voice.md
    /// </summary>
    public static class VoiceFormat
    {
        public const int SampleRate = 48000;
        public const int FrameMs = 20;
        public const int FrameSamples = SampleRate / 1000 * FrameMs;
        public const int BitRate = 16000;

        /// <summary>
        /// In one message, because the headers of a message are as large as the two frames in it
        /// </summary>
        public const int MaxFrames = 2;

        public const int MaxFrameBytes = 100;
    }
}

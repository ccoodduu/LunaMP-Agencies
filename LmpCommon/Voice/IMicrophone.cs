namespace LmpCommon.Voice
{
    public enum MicrophoneAnswer
    {
        Opened,

        /// <summary>Not plugged in</summary>
        Missing,

        /// <summary>It is there, but Windows does not give it to the game</summary>
        Refused,
    }

    /// <summary>
    /// What voice needs from Unity to record. The tests have others.
    /// </summary>
    public interface IMicrophone
    {
        string[] Names { get; }

        bool IsOpen { get; }

        /// <summary>
        /// Samples per second, known while it is open
        /// </summary>
        int Rate { get; }

        /// <summary>
        /// Changes all the time while it works
        /// </summary>
        int Position { get; }

        /// <param name="name">Empty for the one that Windows prefers. Another one never takes the place of a chosen one.</param>
        MicrophoneAnswer Open(string name);

        void Close();

        /// <summary>
        /// Fills the whole buffer with the oldest samples that were not read. False while there are not enough.
        /// </summary>
        bool Read(float[] buffer);

        /// <summary>
        /// Forgets what was heard until now
        /// </summary>
        void Skip();
    }

    /// <summary>
    /// Makes messages of what is read, in a thread of its own
    /// </summary>
    public interface IRecorder
    {
        float Decibels { get; }
        bool Sends { get; }
        bool HasFailed { get; }

        /// <summary>
        /// 10 ms, to fill and give to <see cref="Add"/>, or back to <see cref="Discard"/>
        /// </summary>
        float[] NewPiece();

        void Discard(float[] samples);

        /// <param name="threshold">In decibels, or null to send everything</param>
        void Add(float[] samples, float? threshold, bool onlyMyAgency);

        void EndSpeech();

        void Stop();
    }
}

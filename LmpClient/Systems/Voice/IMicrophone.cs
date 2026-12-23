namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// What voice needs from Unity to record. The tests have another one, that hears a tone.
    /// </summary>
    public interface IMicrophone
    {
        string[] Names { get; }

        bool IsOpen { get; }

        /// <summary>
        /// Samples per second, known while it is open
        /// </summary>
        int Rate { get; }

        /// <param name="name">Empty for the one that Windows prefers</param>
        bool Open(string name);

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
    /// What voice needs from Unity to play
    /// </summary>
    public interface ISpeakers
    {
        void Open(Play play);

        void Close();
    }

    /// <summary>
    /// Fills the buffer, called from a thread of the sound card
    /// </summary>
    public delegate void Play(float[] buffer, int channels, int rate);
}

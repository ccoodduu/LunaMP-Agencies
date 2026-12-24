namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// What voice needs from Unity to play. The tests have others.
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

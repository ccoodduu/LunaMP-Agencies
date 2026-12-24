using UnityEngine;

namespace LmpClient.Systems.Voice
{
    /// <summary>
    /// Plays at the volume of the sound card, whatever the game's own volume is, and also while the game is paused. Where a voice comes from
    /// is in the samples already.
    /// </summary>
    public class UnitySpeakers : ISpeakers
    {
        private GameObject _object;

        public void Open(Play play)
        {
            _object = new GameObject("LMP voice");
            Object.DontDestroyOnLoad(_object);
            _object.AddComponent<AudioSource>();
            _object.AddComponent<VoiceOutput>().Play = play;
        }

        public void Close()
        {
            if (_object != null) Object.Destroy(_object);
            _object = null;
        }
    }

    public class VoiceOutput : MonoBehaviour
    {
        public Play Play;

        private AudioSource _source;
        private volatile int _rate;

        public void Start()
        {
            // Unity calls OnAudioFilterRead only for a source that plays something, so it plays silence.
            _source = GetComponent<AudioSource>();
            _source.clip = AudioClip.Create("LMP silence", AudioSettings.outputSampleRate, 1, AudioSettings.outputSampleRate, false);
            _source.loop = true;
            _source.spatialBlend = 0;
            _source.priority = 0; // Of all the sounds in the game only the 32 most important ones are played.
            _source.bypassEffects = _source.bypassListenerEffects = _source.bypassReverbZones = true;
            _source.ignoreListenerVolume = true;
            _source.ignoreListenerPause = true;
        }

        public void Update()
        {
            _rate = AudioSettings.outputSampleRate;
            // Unity stops every sound when somebody plugs in other headphones.
            if (!_source.isPlaying) _source.Play();
        }

        public void OnAudioFilterRead(float[] data, int channels)
        {
            if (_rate > 0) Play?.Invoke(data, channels, _rate);
        }

        public void OnDestroy()
        {
            Play = null;
            if (_source != null && _source.clip != null) Destroy(_source.clip);
        }
    }
}

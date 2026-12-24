using LmpCommon.Voice;
using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LmpClient.Systems.Voice
{
    public class UnityMicrophone : IMicrophone
    {
        private const int WantedRate = 48000;
        private const int SecondsInClip = 1;

        private AudioClip _clip;
        private string _name;
        private int _read;

        public string[] Names => Microphone.devices;

        public bool IsOpen => _clip != null && Microphone.IsRecording(_name);

        public int Rate => _clip.frequency;

        public int Position => Microphone.GetPosition(_name);

        public MicrophoneAnswer Open(string name)
        {
            Close();
            var names = Names;
            if (names.Length == 0 || name != "" && !names.Contains(name)) return MicrophoneAnswer.Missing;

            _name = name == "" ? null : name;
            Microphone.GetDeviceCaps(_name, out var lowest, out var highest);
            var anyRate = lowest == 0 && highest == 0;
            _clip = Microphone.Start(_name, true, SecondsInClip, anyRate ? WantedRate : Math.Max(lowest, Math.Min(highest, WantedRate)));
            _read = 0;
            return _clip != null ? MicrophoneAnswer.Opened : MicrophoneAnswer.Refused;
        }

        public void Close()
        {
            if (_clip == null) return;
            Microphone.End(_name);
            Object.Destroy(_clip);
            _clip = null;
        }

        public bool Read(float[] buffer)
        {
            // The clip is a ring. After more than a second without reading the oldest samples are gone, and nobody misses them.
            var ready = (Position - _read + _clip.samples) % _clip.samples;
            if (ready < buffer.Length) return false;
            _clip.GetData(buffer, _read);
            _read = (_read + buffer.Length) % _clip.samples;
            return true;
        }

        public void Skip() => _read = Position;
    }
}

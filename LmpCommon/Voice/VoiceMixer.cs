using System;
using System.Collections.Generic;

namespace LmpCommon.Voice
{
    /// <summary>
    /// Everybody who speaks, on the way from the network to the ears. The messages, the game and the sound card use it in threads of their own.
    /// </summary>
    public class VoiceMixer
    {
        /// <summary>
        /// Above this the sum of the voices is compressed instead of cut off
        /// </summary>
        private const float LoudEnough = 0.8f;

        private readonly object _lock = new object();
        private readonly Dictionary<string, VoiceChannel> _channels = new Dictionary<string, VoiceChannel>();
        private readonly Func<IVoiceDecoder> _createDecoder;
        private readonly Func<string, float> _volumeOf;

        /// <param name="volumeOf">The volume that the listener chose for a player; 0 is mute</param>
        public VoiceMixer(Func<IVoiceDecoder> createDecoder, Func<string, float> volumeOf)
        {
            _createDecoder = createDecoder;
            _volumeOf = volumeOf;
        }

        public void Receive(string player, ushort number, bool speechBegins, byte[][] frames)
        {
            var volume = _volumeOf(player);
            lock (_lock)
            {
                if (!_channels.TryGetValue(player, out var channel))
                {
                    if (volume <= 0) return;
                    _channels[player] = channel = new VoiceChannel(_createDecoder());
                }

                channel.Volume = volume;
                if (volume <= 0) return;
                for (var i = 0; i < frames.Length; i++)
                    channel.Receive((ushort)(number + i), speechBegins && i == 0, frames[i]);
            }
        }

        /// <summary>
        /// Everybody whose voice came in the last moment. Tells where each one is now.
        /// </summary>
        public void Update(Func<string, VoicePlace> placeOf, ICollection<string> speakers)
        {
            speakers.Clear();
            lock (_lock)
            {
                foreach (var channel in _channels)
                {
                    channel.Value.Volume = _volumeOf(channel.Key);
                    if (!channel.Value.IsSpeaking || channel.Value.Volume <= 0) continue;
                    channel.Value.Place = placeOf(channel.Key);
                    speakers.Add(channel.Key);
                }
            }
        }

        public void Forget(string player)
        {
            lock (_lock) _channels.Remove(player);
        }

        /// <summary>
        /// Fills the buffer of the sound card
        /// </summary>
        /// <param name="data">The samples of all channels, one after the other</param>
        public void Read(float[] data, int channels, int rate)
        {
            Array.Clear(data, 0, data.Length);
            lock (_lock)
            {
                foreach (var channel in _channels.Values) channel.AddTo(data, channels, rate);
            }

            for (var i = 0; i < data.Length; i++)
            {
                var loud = Math.Abs(data[i]);
                if (loud > LoudEnough)
                    data[i] = Math.Sign(data[i]) * (LoudEnough + (1 - LoudEnough) * (float)Math.Tanh((loud - LoudEnough) / (1 - LoudEnough)));
            }
        }
    }
}

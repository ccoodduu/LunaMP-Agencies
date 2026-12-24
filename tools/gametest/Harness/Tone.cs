using System;

namespace LmpTestHarness
{
    /// <summary>
    /// Stands in for a voice: a low and a high tone, equally loud. A radio lets only the high one through.
    /// </summary>
    public class Tone
    {
        public const double LowHz = 150;
        public const double HighHz = 1000;

        /// <summary>
        /// What nobody may hear. In 20 ms all three have whole waves, so they do not disturb each other.
        /// </summary>
        public const double SecretHz = 500;

        private readonly int _rate;
        private readonly double _amplitude;
        private long _count;

        public Tone(int rate, double amplitude)
        {
            _rate = rate;
            _amplitude = amplitude;
        }

        public void Fill(float[] samples, bool secret = false)
        {
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (double)_count++ / _rate;
                samples[i] = (float)(_amplitude * (secret ? Math.Sin(2 * Math.PI * SecretHz * time)
                    : Math.Sin(2 * Math.PI * LowHz * time) + Math.Sin(2 * Math.PI * HighHz * time)));
            }
        }

        /// <summary>
        /// The amplitude of one frequency in every second or third sample and so on, as the channels of a sound card lie
        /// </summary>
        public static double AmplitudeOf(double hertz, float[] samples, int channel, int channels, int rate)
        {
            double sine = 0, cosine = 0;
            var count = samples.Length / channels;
            for (var i = 0; i < count; i++)
            {
                var angle = 2 * Math.PI * hertz * i / rate;
                sine += samples[i * channels + channel] * Math.Sin(angle);
                cosine += samples[i * channels + channel] * Math.Cos(angle);
            }

            return 2 * Math.Sqrt(sine * sine + cosine * cosine) / count;
        }
    }
}

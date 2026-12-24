using System;

namespace LmpCommon.Voice
{
    /// <summary>
    /// How a voice sounds for a listener
    /// </summary>
    public struct VoicePlace
    {
        /// <summary>1 is as loud as it was spoken</summary>
        public float Level;

        /// <summary>From -1, left, to 1, right</summary>
        public float Pan;

        public bool Radio;

        public static readonly VoicePlace OnRadio = new VoicePlace { Level = VoiceRules.FarLevel, Radio = true };
    }

    public static class VoiceRules
    {
        /// <summary>
        /// Meters up to which a voice has its full loudness
        /// </summary>
        public const float FullRange = 2;

        /// <summary>
        /// Meters up to which two kerbals on foot hear each other without radio
        /// </summary>
        public const float Range = 30;

        /// <summary>
        /// Who is together stays so a little longer. Otherwise the sound changes with every step at the border.
        /// </summary>
        public const float RangeToLeave = 33;

        /// <summary>
        /// Of the radio, and of a voice from far away, so that the loudness does not jump when one becomes the other
        /// </summary>
        public const float FarLevel = 0.4f;

        /// <summary>
        /// The ear on the other side hears it too
        /// </summary>
        private const float WidestPan = 0.8f;

        public static bool AreTogether(bool sameVessel, float distance, bool wereTogether) =>
            sameVessel || distance <= (wereTogether ? RangeToLeave : Range);

        /// <param name="toTheRight">Of these meters, how many are to the right of the screen</param>
        public static VoicePlace Together(float distance, float toTheRight)
        {
            var closeness = 1 - Clamp((distance - FullRange) / (Range - FullRange), 0, 1);
            return new VoicePlace
            {
                Level = FarLevel + (1 - FarLevel) * closeness * closeness,
                // Two who stand in the same place have no direction.
                Pan = Clamp(toTheRight / Math.Max(distance, 1), -1, 1) * WidestPan
            };
        }

        internal static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    }
}

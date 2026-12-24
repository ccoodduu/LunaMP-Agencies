namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the name of the key or of the microphone, or a number of decibels.
    /// </summary>
    public class VoiceText
    {
        public string Title { get; set; } = "Voice";
        public string Button { get; set; } = "Voice";
        public string TakePart { get; set; } = "Talk with the others";
        public string NotAllowed { get; set; } = "The host turned voice off for this server.";
        public string NoMicrophone { get; set; } = "There is no microphone. You can only listen.";
        public string NotPluggedIn { get; set; } = "{0} is not plugged in. Until it is back nobody hears you, or choose another one.";
        public string SilentMicrophone { get; set; } = "The microphone gives no sound. Look in the settings of Windows, under privacy, whether apps may use it.";
        public string HoldKey { get; set; } = "Hold a key";
        public string OpenMicrophone { get; set; } = "Open microphone";
        public string Key { get; set; } = "Key to hold: {0}";
        public string PressKey { get; set; } = "Press the new key, or Esc";
        public string Threshold { get; set; } = "Sends what is louder than {0} dB. Now it is {1} dB.";
        public string Headphones { get; set; } = "Use headphones, or the others hear themselves.";
        public string Microphone { get; set; } = "Microphone:";
        public string PreferredMicrophone { get; set; } = "The standard one";
        public string OnlyMyAgency { get; set; } = "Only with my agency";
        public string OnlyMyAgencyMeans { get; set; } = "Nobody else hears you, and you hear nobody else.";
        public string Players { get; set; } = "Loudness of the others:";
        public string NobodyElse { get; set; } = "Nobody else is here.";
        public string Mute { get; set; } = "Mute";

        public string MicrophoneOpen { get; set; } = "Microphone open";
        public string HoldToTalk { get; set; } = "Microphone open, hold {0} to talk";
        public string YouSpeak { get; set; } = "The others hear you";
        public string InBackground { get; set; } = "Microphone open, but nobody hears you while the game is in the background";
    }
}

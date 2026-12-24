using LmpClient.Localization;
using LmpClient.Localization.Structures;
using System;

namespace LmpClient.Windows.MissionControl
{
    /// <summary>
    /// Everything that the window says
    /// </summary>
    public static class MissionControlTexts
    {
        public const string Unknown = "-";

        private static MissionControlWindowText Text => LocalizationContainer.MissionControlWindowText;

        public static string Pilot(string name) => string.Format(Text.Pilot, name);
        public static string Time(double seconds) => KSPUtil.PrintTime(Math.Abs(seconds), 2, false);
        public static string In(double seconds) => string.Format(seconds >= 0 ? Text.In : Text.Ago, Time(seconds));
        public static string Speed(double metersPerSecond) => $"{metersPerSecond:N1} m/s";
        public static string Percent(double fraction) => $"{fraction * 100:0} %";
        public static string Amount(double amount, double capacity) => $"{amount:N0} / {capacity:N0}";

        public static string Length(double meters) => Math.Abs(meters) < 100000 ? $"{meters:N0} m" : Math.Abs(meters) < 1e9 ? $"{meters / 1000:N1} km" : string.Format(Text.MillionKm, meters / 1e9);
    }
}

using LmpCommon.Enums;
using Server.Log;
using Server.Settings.Definition;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;

namespace Server.Settings
{
    /// <summary>
    /// Named sets of agency settings. A preset only writes GeneralSettings.xml; nothing remembers which one was used.
    /// Documentation/Presets.md describes them for the host.
    /// </summary>
    public static class ServerPresets
    {
        public const string SharedBaseAgency = "Shared Base";

        private static readonly Dictionary<string, (string Summary, Action<GeneralSettingsDefinition> Write)> Presets =
            new Dictionary<string, (string, Action<GeneralSettingsDefinition>)>(StringComparer.OrdinalIgnoreCase)
            {
                ["sharedbase"] = ("Career. Every new player joins one agency and shares its funds, science, contracts and kerbals", SharedBase),
                ["bases"] = ("Career. Every agency has its own economy, contracts and kerbals; trade; launch sites open to all; craft and relays visible to all", s => Bases(s, rivals: false)),
                ["rivals"] = ("As bases, but experiments count per agency, relays need an agreement and craft are hidden until detected", s => Bases(s, rivals: true)),
            };

        public static IEnumerable<string> Names => Presets.Keys;

        public static string Summary(string name) => Presets[name].Summary;

        /// <summary>
        /// Writes the preset to the settings file, logs every changed setting and returns how many there were. The server reads the
        /// file only when it starts.
        /// </summary>
        public static int Apply(string name)
        {
            var settings = new GeneralSettings();
            var changes = settings.Edit(Presets[name].Write);
            LunaLog.Normal(changes.Count == 0
                ? $"{settings.SettingsPath} already has the settings of preset '{name}'."
                : $"Preset '{name}' changed {settings.SettingsPath}:");
            foreach (var change in changes) LunaLog.Normal($"  {change}");
            return changes.Count;
        }

        private static void SharedBase(GeneralSettingsDefinition settings)
        {
            WriteAgencySettings(settings, separate: false, rivals: false);
            if (string.IsNullOrWhiteSpace(settings.AgencyForNewPlayers)) settings.AgencyForNewPlayers = SharedBaseAgency;
        }

        private static void Bases(GeneralSettingsDefinition settings, bool rivals)
        {
            WriteAgencySettings(settings, separate: true, rivals: rivals);
            settings.AgencyForNewPlayers = "";
        }

        private static void WriteAgencySettings(GeneralSettingsDefinition settings, bool separate, bool rivals)
        {
            settings.GameMode = GameMode.Career;
            // With one pool only the agency whose player generates the contracts keeps them; the others find none when they join.
            settings.AgencyContractsPoolPerAgency = true;

            settings.AgencyKerbalsPerAgency = separate;
            settings.AgencyLaunchSitesPerAgency = false;
            settings.AgencyClaimLaunchSites = false;
            settings.AgencyVesselOwnership = separate;
            settings.AgencyTrade = separate;

            // Each group with science of its own finds all places still unused, also the space center.
            settings.AgencyExperimentsPerAgency = separate;
            settings.AgencyCommNetPerAgency = rivals;
            settings.AgencyCommNetOptIn = rivals;
            settings.AgencyHideCraft = rivals;
        }
    }
}

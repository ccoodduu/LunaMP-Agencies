using LmpCommon.Agency;
using Server.Diagnostics;
using Server.Settings.Structures;
using Server.Log;
using Server.Properties;
using Server.System;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Server.Agency
{
    /// <summary>
    /// Per-agency kerbal roster. Each agency gets its own subfolder under
    /// <c>Universe/Agencies/&lt;id&gt;/Kerbals/</c> with kerbal ConfigNode files
    /// (one per kerbal, filename = kerbal name). Active only when
    /// <c>GeneralSettings.AgencyKerbalsPerAgency</c> is true.
    /// </summary>
    public static class AgencyKerbalStore
    {
        public const string KerbalFileFormat = ".txt";

        public static string KerbalsPath(Guid agencyId) =>
            Path.Combine(AgencyStore.AgencyDirectory(agencyId), "Kerbals");

        public static string KerbalPath(Guid agencyId, string kerbalName) =>
            Path.Combine(KerbalsPath(agencyId), kerbalName + KerbalFileFormat);

        private static readonly object RosterInitializationLock = new object();

        /// <summary>
        /// Two pilots around an engineer and a scientist for each agency. KSP knows a kerbal by the name alone, so with the same
        /// four in every agency a flight of one agency would take the crew of all others. No name may contain another
        /// one, KSP refuses that too.
        /// </summary>
        private static readonly string[][] StarterNames =
        {
            new[] { "Jebediah", "Bill", "Bob", "Valentina" },
            new[] { "Merfrey", "Gildan", "Hadrick", "Philna" },
            new[] { "Tembert", "Lanzor", "Corvis", "Samgerta" },
            new[] { "Obrick", "Fergan", "Desdin", "Marbella" },
            new[] { "Aldfen", "Kurtlan", "Haldos", "Trisvera" },
            new[] { "Dilford", "Ronbo", "Jorgus", "Katmy" },
            new[] { "Elmund", "Sidwig", "Pervis", "Olgana" },
            new[] { "Thomdo", "Berzer", "Ludgan", "Ritsa" },
        };

        private static void CreateStarters(Guid agencyId)
        {
            var names = StarterNames.FirstOrDefault(group => !group.Any(name => IsInAnotherAgency(agencyId, name + " Kerman"))) ?? StarterNames[0];
            var kerbals = new[] { Resources.Jebediah_Kerman, Resources.Bill_Kerman, Resources.Bob_Kerman, Resources.Valentina_Kerman };
            for (var i = 0; i < kerbals.Length; i++)
                FileHandler.CreateFile(KerbalPath(agencyId, names[i] + " Kerman"), kerbals[i].Replace(StarterNames[0][i], names[i]));
        }

        /// <summary>An agency that nobody is in, like the Default Agency of a new universe, never flies.</summary>
        private static IEnumerable<Guid> OtherAgencies(Guid agencyId)
            => AgencyStore.Agencies.Values.Where(a => a.Id != agencyId && a.Members.Count > 0).Select(a => a.Id);

        private static bool IsInAnotherAgency(Guid agencyId, string kerbalName)
            => OtherAgencies(agencyId).Any(other => FileHandler.FileExists(KerbalPath(other, kerbalName)));

        /// <summary>
        /// The kerbals of the other agencies, for their craft: a client leaves a seat empty when it does not know who sits there.
        /// </summary>
        public static IEnumerable<(string Name, string Text)> KerbalsOfOthers(Guid agencyId)
            => OtherAgencies(agencyId).Where(other => FileHandler.FolderExists(KerbalsPath(other)))
                .SelectMany(other => FileHandler.GetFilesInPath(KerbalsPath(other)))
                .Select(file => (Name: Path.GetFileNameWithoutExtension(file), Text: FileHandler.ReadFileText(file)))
                .Where(kerbal => CanSee(agencyId, kerbal.Name))
                .Select(kerbal => (kerbal.Name, AsForeign(kerbal.Text)));

        /// <summary>A foreign kerbal would overwrite an own one with the same name.</summary>
        public static bool CanSee(Guid agencyId, string foreignKerbal) => !FileHandler.FileExists(KerbalPath(agencyId, foreignKerbal));

        /// <summary>KSP keeps a kerbal of this type, but offers it nowhere as crew.</summary>
        public static string AsForeign(string kerbalText) => KerbalType.Replace(kerbalText, "$1Unowned", 1);

        private static readonly Regex KerbalType = new Regex(@"^(\s*type = )\w+", RegexOptions.Multiline);

        /// <summary>A client also reports changes of kerbals that it only sees.</summary>
        public static bool IsForeign(Guid agencyId, string kerbalName, string kerbalText)
            => CanSee(agencyId, kerbalName) && kerbalText == AsForeign(kerbalText) && IsInAnotherAgency(agencyId, kerbalName);

        /// <summary>Initialize a newly created agency according to the configured starting-crew policy.</summary>
        public static void InitializeNewAgency(Guid agencyId) => InitializeRoster(agencyId, isNewAgency: true);

        /// <summary>
        /// Legacy fallback for an absent roster. Existing directories, even empty, are authoritative.
        /// Once the one-time global migration has completed, an absent roster is no longer legacy:
        /// it is initialized exactly like a newly created agency.
        /// </summary>
        public static void EnsureDefaultRoster(Guid agencyId) => InitializeRoster(agencyId, isNewAgency: false);

        private static void InitializeRoster(Guid agencyId, bool isNewAgency)
        {
            var perAgency = GeneralSettings.SettingsStore.AgencyKerbalsPerAgency;
            var zeroStarting = GeneralSettings.SettingsStore.AgencyZeroStartingKerbals;
            if (!perAgency) return;
            var dir = KerbalsPath(agencyId);
            string reason;
            var count = 0;
            lock (RosterInitializationLock)
            {
                var exists = FileHandler.FolderExists(dir);
                if (!exists && !isNewAgency && GlobalMigrationCompleted) isNewAgency = true;
                var seedDefaults = AgencyKerbalPolicy.ShouldSeedDefaults(exists, isNewAgency, perAgency, zeroStarting);
                if (!exists) FileHandler.FolderCreate(dir);
                if (seedDefaults)
                {
                    CreateStarters(agencyId);
                }
                reason = exists ? "existing-roster" : !isNewAgency ? "legacy-defaults" : seedDefaults ? "new-defaults" : "new-empty";
                if (PlaytestDiagnostics.Enabled) count = Directory.GetFiles(dir).Length;
            }
            PlaytestDiagnostics.Write("kerbal.initialize", () => $"agency={agencyId} reason={reason} count={count} perAgency={perAgency} zeroStarting={zeroStarting}");
        }

        /// <summary>
        /// Marker written under <c>Universe/Agencies/</c> once the global-to-agency kerbal
        /// migration has run, so it only ever happens once per universe.
        /// </summary>
        public const string MigrationMarkerFileName = ".kerbals-migrated";

        public static string MigrationMarkerPath => Path.Combine(AgencyStore.AgenciesPath, MigrationMarkerFileName);

        /// <summary>True once the one-time global-to-agency kerbal migration has completed for this universe.</summary>
        public static bool GlobalMigrationCompleted => FileHandler.FileExists(MigrationMarkerPath);

        /// <summary>
        /// First-time migration: seed every existing agency with the current
        /// contents of the global <c>Universe/Kerbals/</c> folder. Runs once
        /// per universe, when <c>AgencyKerbalsPerAgency</c> is first on for a
        /// server that was previously running with global kerbals; the
        /// <see cref="MigrationMarkerFileName"/> marker records that it has
        /// run, including when there was nothing to copy. An agency that
        /// already has a Kerbals folder is left alone.
        /// After the marker exists, an agency without a Kerbals folder (for
        /// example one created while per-agency kerbals were off) is
        /// initialized as a new agency, honouring
        /// <c>AgencyZeroStartingKerbals</c>, instead of inheriting the global roster.
        /// </summary>
        public static void MigrateGlobalKerbalsIfNeeded()
        {
            if (GlobalMigrationCompleted)
            {
                foreach (var agency in AgencyStore.Agencies.Values)
                {
                    if (!FileHandler.FolderExists(KerbalsPath(agency.Id)))
                        InitializeNewAgency(agency.Id);
                }
                return;
            }

            CopyGlobalRosterToAgencies();
            WriteMigrationMarker();
        }

        private static void WriteMigrationMarker()
        {
            try
            {
                var path = MigrationMarkerPath;
                var dir = Path.GetDirectoryName(path);
                if (!FileHandler.FolderExists(dir)) FileHandler.FolderCreate(dir);
                FileHandler.WriteToFile(path, $"migrated-utc-ticks={DateTime.UtcNow.Ticks}\n");
            }
            catch (Exception e)
            {
                LunaLog.Warning($"[Agency] Could not write the kerbal migration marker; the migration will be re-checked on the next start: {e.Message}");
            }
        }

        private static void CopyGlobalRosterToAgencies()
        {
            if (!FileHandler.FolderExists(KerbalSystem.KerbalsPath))
            {
                LunaLog.Debug("[Agency] Kerbal migration skipped: no global Kerbals folder.");
                return;
            }

            var globalFiles = FileHandler.GetFilesInPath(KerbalSystem.KerbalsPath);
            if (globalFiles.Length == 0) return;

            foreach (var agency in AgencyStore.Agencies.Values)
            {
                var target = KerbalsPath(agency.Id);
                if (FileHandler.FolderExists(target))
                {
                    // Agency already has a roster; leave it alone.
                    continue;
                }

                FileHandler.FolderCreate(target);
                foreach (var src in globalFiles)
                {
                    var dest = Path.Combine(target, Path.GetFileName(src));
                    try { FileHandler.FileCopy(src, dest); }
                    catch (Exception e) { LunaLog.Warning($"[Agency] Failed to seed kerbal {Path.GetFileName(src)} into '{agency.Name}': {e.Message}"); }
                }
                PlaytestDiagnostics.Write("kerbal.migration", () => $"agency={agency.Id} reason=global-copy count={Directory.GetFiles(target).Length} zeroStarting={GeneralSettings.SettingsStore.AgencyZeroStartingKerbals}");
                LunaLog.Info($"[Agency] Seeded '{agency.Name}' with {globalFiles.Length} kerbals from the global roster.");
            }
        }
    }
}

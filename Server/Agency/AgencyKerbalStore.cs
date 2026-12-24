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

        private static readonly string[] StarterNames = { "Jebediah", "Bill", "Bob", "Valentina" };
        private static readonly string[] NameStarts = "Al Bar Cor Dun Er Fer Gar Hal Jor Kel Lud Mil Ned Or Per Rod Sig Tam Ul Wil".Split(' ');
        private static readonly string[] NameEnds = "bart dan fen gus ker lin mon nard phy rick sby ton vin wig zor bro".Split(' ');

        /// <summary>
        /// KSP knows a kerbal by the name alone. With the same four in every agency, a flight of one agency would take the crew of
        /// all others, so only the first agency gets the famous ones.
        /// </summary>
        private static void CreateStarters(Guid agencyId)
        {
            var taken = AgencyStore.Agencies.Values.SelectMany(KerbalsInUse).Select(kerbal => kerbal.Name)
                .Concat(VesselStoreSystem.CurrentVessels.Values.SelectMany(vessel => vessel.GetCrew())).Select(name => name.Replace(" Kerman", "")).ToList();
            var names = StarterNames.Any(name => Clashes(name, taken)) ? FreeNames(taken).Take(StarterNames.Length).ToArray() : StarterNames;
            if (names.Length < StarterNames.Length) names = StarterNames;
            var kerbals = new[] { Resources.Jebediah_Kerman, Resources.Bill_Kerman, Resources.Bob_Kerman, Resources.Valentina_Kerman };
            if (!FileHandler.FolderExists(KerbalsPath(agencyId))) FileHandler.FolderCreate(KerbalsPath(agencyId));
            for (var i = 0; i < kerbals.Length; i++)
                FileHandler.CreateFile(KerbalPath(agencyId, names[i] + " Kerman"), kerbals[i].Replace(StarterNames[i], names[i]));
        }

        private static IEnumerable<string> FreeNames(List<string> taken)
        {
            var count = NameStarts.Length * NameEnds.Length;
            for (var i = 0; i < count; i++)
            {
                var pick = i * 37 % count;
                var name = NameStarts[pick % NameStarts.Length] + NameEnds[pick / NameStarts.Length];
                if (Clashes(name, taken)) continue;
                taken.Add(name);
                yield return name;
            }
        }

        /// <summary>KSP refuses a kerbal whose first name is a part of a name it knows.</summary>
        private static bool Clashes(string name, IEnumerable<string> taken) => taken.Any(other => other.Contains(name) || name.Contains(other));

        /// <summary>The Default Agency of a universe from before agencies existed may still have crew in old craft.</summary>
        private static IEnumerable<(string Name, string Text)> KerbalsInUse(Agency agency)
            => Roster(agency.Id).Where(kerbal => !IsUnusedDefault(agency) || State(kerbal.Text) != "Available");

        /// <summary>A career universe starts with an agency that nobody is in. Its four kerbals never fly.</summary>
        private static bool IsUnusedDefault(Agency agency) => agency.Members.Count == 0 && agency.OwnerUniqueId == AgencyMigration.ServerOwnerId;

        private static IEnumerable<(string Name, string Text)> Roster(Guid agencyId) => FileHandler.FolderExists(KerbalsPath(agencyId))
            ? FileHandler.GetFilesInPath(KerbalsPath(agencyId)).Select(file => (Path.GetFileNameWithoutExtension(file), FileHandler.ReadFileText(file)))
            : Enumerable.Empty<(string, string)>();

        private static IEnumerable<Agency> OtherAgencies(Guid agencyId)
            => AgencyStore.Agencies.Values.Where(a => a.Id != agencyId).OrderByDescending(a => a.Members.Count);

        /// <summary>
        /// The kerbals of the other agencies, for their craft: a client leaves a seat empty when it does not know who sits there.
        /// </summary>
        public static IEnumerable<(string Name, string Text)> KerbalsOfOthers(Guid agencyId)
            => OtherAgencies(agencyId).SelectMany(KerbalsInUse).GroupBy(kerbal => kerbal.Name).Select(sameName => sameName.First())
                .Where(kerbal => CanSee(agencyId, kerbal.Name))
                .Select(kerbal => (kerbal.Name, AsForeign(kerbal.Text)));

        /// <summary>A foreign kerbal would overwrite an own one with the same name.</summary>
        public static bool CanSee(Guid agencyId, string foreignKerbal) => !FileHandler.FileExists(KerbalPath(agencyId, foreignKerbal));

        /// <summary>KSP keeps a kerbal of this type, but offers it nowhere as crew.</summary>
        public static string AsForeign(string kerbalText) => KerbalType.Replace(kerbalText, "$1Unowned", 1);

        private static readonly Regex KerbalType = new Regex(@"^(\s*type = )\w+", RegexOptions.Multiline);

        /// <summary>A client also reports changes of kerbals that it only sees.</summary>
        public static bool IsForeign(Guid agencyId, string kerbalName, string kerbalText)
            => CanSee(agencyId, kerbalName) && kerbalText == AsForeign(kerbalText) && OtherAgencies(agencyId).Any(other => !CanSee(other.Id, kerbalName));

        /// <summary>
        /// A client that saw a kerbal before it came to the agency still takes it for a foreign one, and would make it unusable.
        /// </summary>
        public static bool IsOwnTakenForForeign(Guid agencyId, string kerbalName, string kerbalText)
        {
            if (CanSee(agencyId, kerbalName) || kerbalText != AsForeign(kerbalText)) return false;
            var saved = FileHandler.ReadFileText(KerbalPath(agencyId, kerbalName));
            return saved != AsForeign(saved);
        }

        public static bool Employs(Guid agencyId, string kerbalName)
        {
            var path = GeneralSettings.SettingsStore.AgencyKerbalsPerAgency ? KerbalPath(agencyId, kerbalName) : Path.Combine(KerbalSystem.KerbalsPath, kerbalName + KerbalFileFormat);
            if (!FileHandler.FileExists(path)) return false;
            var text = FileHandler.ReadFileText(path);
            return text != AsForeign(text) && State(text) != "Dead";
        }

        public static string AsCrew(string kerbalText) => KerbalType.Replace(kerbalText, "$1Crew", 1);

        internal static string State(string kerbalText) => KerbalState.Match(kerbalText).Groups[1].Value;

        private static readonly Regex KerbalState = new Regex(@"^\s*state = (\w+)", RegexOptions.Multiline);

        /// <summary>The solo agency of a player who founds a group becomes that group.</summary>
        public static void MoveRoster(Guid from, Guid to)
        {
            if (!FileHandler.FolderExists(KerbalsPath(from))) return;
            Directory.CreateDirectory(AgencyStore.AgencyDirectory(to));
            Directory.Move(KerbalsPath(from), KerbalsPath(to));
        }

        /// <summary>The kerbals of an agency that sit in any craft, also in one of another agency. They stay in the game when the agency ends.</summary>
        public static (string Name, string Text)[] CrewInAnyCraft(Guid agencyId)
        {
            var aboard = VesselStoreSystem.CurrentVessels.Values.SelectMany(vessel => vessel.GetCrew()).ToHashSet();
            return Roster(agencyId).Where(kerbal => aboard.Contains(kerbal.Name)).ToArray();
        }

        /// <summary>
        /// Saves what another agency reports about a kerbal that was in its craft: recovered, dead or missing. For the other agency it is a
        /// foreign kerbal, and it keeps the type that its owner knows.
        /// </summary>
        public static bool TakeReport(string kerbalName, string report, out Guid owner, out string text)
        {
            text = null;
            owner = AgencyStore.Agencies.Keys.FirstOrDefault(id => !CanSee(id, kerbalName) && State(FileHandler.ReadFileText(KerbalPath(id, kerbalName))) == "Assigned");
            if (owner == Guid.Empty) return false;

            var path = KerbalPath(owner, kerbalName);
            text = KerbalType.Replace(report, KerbalType.Match(FileHandler.ReadFileText(path)).Value, 1);
            FileHandler.WriteToFile(path, text);
            return true;
        }

        /// <summary>Whoever plays in the agency saw them as kerbals of another one until now, so they get them again.</summary>
        public static void TakeIn(Guid agencyId, IEnumerable<(string Name, string Text)> kerbals)
        {
            foreach (var (name, text) in kerbals.Where(kerbal => CanSee(agencyId, kerbal.Name)))
            {
                FileHandler.CreateFile(KerbalPath(agencyId, name), text);
                KerbalSystem.SendKerbal(agencyId, name, text);
            }
        }

        /// <summary>Who sits in a craft, and the agency that owns the craft.</summary>
        private static Dictionary<string, Guid> CrewAboard()
        {
            var aboard = new Dictionary<string, Guid>();
            foreach (var vessel in VesselStoreSystem.CurrentVessels)
            {
                if (!AgencyVesselMap.TryGetAgency(vessel.Key, out var owner)) continue;
                foreach (var name in vessel.Value.GetCrew())
                    aboard[name] = owner;
            }
            return aboard;
        }

        /// <summary>
        /// When the server goes from a roster per agency to one for everybody, all kerbals must be in it: a client empties the
        /// seat of a kerbal it does not know, and saves the craft like that.
        /// </summary>
        public static void ReturnToGlobalRosterIfNeeded()
        {
            if (!GlobalMigrationCompleted) return;
            if (!FileHandler.FolderExists(KerbalSystem.KerbalsPath)) FileHandler.FolderCreate(KerbalSystem.KerbalsPath);

            var kerbals = AgencyStore.Agencies.Values.OrderByDescending(a => a.Members.Count).SelectMany(a => Roster(a.Id))
                .GroupBy(kerbal => kerbal.Name).Select(sameName => sameName.OrderByDescending(kerbal => State(kerbal.Text) == "Assigned").First()).ToArray();
            foreach (var kerbal in kerbals) FileHandler.WriteToFile(Path.Combine(KerbalSystem.KerbalsPath, kerbal.Name + KerbalFileFormat), kerbal.Text);

            foreach (var agency in AgencyStore.Agencies.Values.Where(a => FileHandler.FolderExists(KerbalsPath(a.Id))))
            {
                var aside = KerbalsPath(agency.Id) + ".before-shared";
                if (Directory.Exists(aside)) Directory.Delete(aside, recursive: true);
                Directory.Move(KerbalsPath(agency.Id), aside);
            }
            FileHandler.FileDelete(MigrationMarkerPath);
            LunaLog.Normal($"[Agency] The {kerbals.Length} kerbals of all agencies are now in one roster.");
        }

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
        /// First-time migration: the largest existing agency gets the global
        /// <c>Universe/Kerbals/</c> folder, except the crew of craft that other
        /// agencies own, which goes to them. Runs once per universe, when <c>AgencyKerbalsPerAgency</c> is first on for a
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
            var waiting = AgencyStore.Agencies.Values.Where(a => !FileHandler.FolderExists(KerbalsPath(a.Id)))
                .OrderByDescending(a => a.Members.Count).ThenBy(a => a.CreatedUtcTicks).ToArray();
            if (globalFiles.Length == 0 || waiting.Length == 0) return;

            // Copies of one kerbal in several agencies would block each other.
            var heir = waiting[0];
            var aboard = CrewAboard();
            foreach (var src in globalFiles)
            {
                var name = Path.GetFileNameWithoutExtension(src);
                var agency = aboard.TryGetValue(name, out var owner) ? waiting.FirstOrDefault(a => a.Id == owner) ?? heir : heir;
                Directory.CreateDirectory(KerbalsPath(agency.Id));
                try { FileHandler.FileCopy(src, KerbalPath(agency.Id, name)); }
                catch (Exception e) { LunaLog.Warning($"[Agency] Failed to seed kerbal {name} into '{agency.Name}': {e.Message}"); }
            }
            if (!GeneralSettings.SettingsStore.AgencyZeroStartingKerbals)
                foreach (var agency in waiting.Skip(1).Where(a => !IsUnusedDefault(a))) CreateStarters(agency.Id);

            PlaytestDiagnostics.Write("kerbal.migration", () => $"agency={heir.Id} reason=global-roster count={Roster(heir.Id).Count()} zeroStarting={GeneralSettings.SettingsStore.AgencyZeroStartingKerbals}");
            LunaLog.Info($"[Agency] '{heir.Name}' got the global roster of {globalFiles.Length} kerbals, except the crew of craft that other agencies own.");
        }
    }
}

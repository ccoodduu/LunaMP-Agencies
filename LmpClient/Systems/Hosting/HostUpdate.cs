using LmpAgenciesUpdater;
using LmpClient.Systems.AgenciesUpdate;
using LmpCommon.Agency;
using LmpCommon.Hosting;
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace LmpClient.Systems.Hosting
{
    /// <summary>
    /// Brings the server in a folder to the build of this game, with the host zip of the game's own release. The helper unpacks it, keeps what
    /// belongs to the host, and puts the old files back when something fails.
    /// </summary>
    internal static class HostUpdate
    {
        private const string HelperEntry = HostSystem.FolderName + "/Updater/LmpAgenciesUpdater.exe";

        private static string Root => Path.Combine(AgenciesUpdateClient.Root, "server");

        /// <param name="done">Gets what went wrong, or null, and whether the zip was downloaded.</param>
        public static IEnumerator Run(ServerFolder folder, Action<string, bool> done)
        {
            var name = AgenciesBuild.AssetName(AgenciesBuild.HostAssetPrefix, AgenciesBuild.Tag);
            var package = new ReleasePackage(AgenciesUpdatePaths.StagingDir(Root, AgenciesBuild.Number), name);
            yield return package.Download(AgenciesBuild.OwnAssetUrl(name), AgenciesBuild.OwnAssetUrl(AgenciesBuild.SumsAsset),
                sums => AgenciesRelease.ParseSums(sums).TryGetValue(name, out var hash) ? hash : null);
            if (package.Error != null)
            {
                done(package.Error, false);
                yield break;
            }

            var result = AgenciesUpdatePaths.ResultPath(Root);
            ReleasePackage.TryDelete(result);
            using (var helper = package.StartHelper(HelperEntry, () => new HelperOptions
            {
                Mode = HelperMode.Server,
                Folder = HostSystem.FolderName,
                Target = folder.Location,
                Extract = AgenciesUpdatePaths.ExtractDir(Root, AgenciesBuild.Number),
                Backup = AgenciesUpdatePaths.BackupDir(Root),
                Result = result,
                Build = AgenciesBuild.Number
            }))
            {
                if (helper == null)
                {
                    done(package.Error, true);
                    yield break;
                }

                while (!helper.HasExited) yield return new WaitForSecondsRealtime(0.5f);
            }

            if (!HelperCommandLine.TryReadResult(result, out var success, out _, out _, out var message)) message = "The installer ended without a result.";
            if (success) RemoveLeftovers();
            done(success ? null : message, true);
        }

        /// <summary>The zip and the files of the old server, together over 100 MB.</summary>
        private static void RemoveLeftovers()
        {
            try { Directory.Delete(Root, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { LunaLog.LogWarning($"[LMP]: Could not clean {Root}: {e.Message}"); }
        }
    }
}

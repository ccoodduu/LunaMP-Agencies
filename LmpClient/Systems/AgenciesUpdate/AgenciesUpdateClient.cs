using LmpAgenciesUpdater;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.SettingsSys;
using LmpClient.Windows.Update;
using LmpCommon.Agency;
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.AgenciesUpdate
{
    /// <summary>
    /// Finds new agencies releases, verifies them and stages the installer helper.
    /// </summary>
    public static class AgenciesUpdateClient
    {
        private const string HelperEntry = "GameData/LunaMultiplayer/Updater/LmpAgenciesUpdater.exe";

        private static UpdateWindowText Text => LocalizationContainer.UpdateWindowText;

        private static int _staged;
        private static bool _busy;

        internal static string Root => Path.Combine(MainSystem.KspPath, "LunaMultiplayer-update");

        /// <summary>The installer is a program for Windows. Everybody else gets the page with the releases.</summary>
        public static bool CanInstall => Application.platform == RuntimePlatform.WindowsPlayer;

        public static IEnumerator CheckOnBoot()
        {
            AgenciesLastResult last = null;
            try
            {
                CleanStaging();
                last = ReadAndClearLastResult();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Agencies update housekeeping failed: {e.Message}");
            }

            AgenciesReleaseInfo info = null;
            yield return FetchLatest(latest => info = latest);
            if (info == null)
            {
                if (last != null) UpdateWindow.ShowStatusOnly(ResultText(last));
                yield break;
            }

            yield return Offer(info, last, false);
        }

        /// <summary>The server refuses this build because it has a newer one.</summary>
        private static IEnumerator OfferBuildOfServer(int serverBuild, string reason)
        {
            AgenciesReleaseInfo info = null;
            yield return FetchLatest(latest => info = latest);

            var whyNot = AgenciesUpdateDecision.WhyNotLatest(info?.Build ?? 0, serverBuild, Text);
            if (whyNot != null)
            {
                ShowServerReason($"{reason} {whyNot}");
                yield break;
            }

            UpdateWindow.Status = reason;
            yield return Offer(info, null, true);
        }

        private static IEnumerator FetchLatest(Action<AgenciesReleaseInfo> found)
        {
            using (var www = ReleasePackage.NewSmallGet(AgenciesBuild.LatestReleaseApi))
            {
                yield return www.SendWebRequest();
                if (www.isNetworkError || www.isHttpError)
                {
                    LunaLog.Log($"[LMP]: Could not check for agencies updates: {www.error}");
                    yield break;
                }

                try { found(AgenciesRelease.Parse(www.downloadHandler.text)); }
                catch (Exception e) { LunaLog.LogError($"[LMP]: Could not parse agencies release: {e.Message}"); }
            }
        }

        private static IEnumerator Offer(AgenciesReleaseInfo info, AgenciesLastResult last, bool forced)
        {
            var settings = SettingsSystem.CurrentSettings;
            var action = AgenciesUpdateDecision.Decide(AgenciesBuild.Number, info.Build, settings.AgenciesSkippedBuild,
                settings.AgenciesAutoUpdate && CanInstall, last, settings.AgenciesFailedBuild, forced);
            LunaLog.Log($"[LMP]: Agencies latest build {info.Build}, current {AgenciesBuild.Number}, action {action}");

            // set before the switch so the AutoDownload status ("will install when KSP closes") is not overwritten
            if (last != null)
                UpdateWindow.Status = ResultText(last);

            switch (action)
            {
                case AgenciesUpdateAction.Prompt:
                    UpdateWindow.Show(info, null);
                    break;
                case AgenciesUpdateAction.AutoDownload:
                    UpdateWindow.Show(info, null);
                    yield return DownloadAndStage(info);
                    break;
                case AgenciesUpdateAction.ShowFailure:
                    var failure = last != null && !string.IsNullOrEmpty(last.Message) && last.Build == info.Build
                        ? last.Message
                        : string.Format(Text.LastHadNoEffect, info.Build);
                    UpdateWindow.Show(info, failure);
                    break;
            }

            if (last != null && action == AgenciesUpdateAction.None)
                UpdateWindow.ShowStatusOnly(ResultText(last));
        }

        private static readonly MainThreadQueue Pending = new MainThreadQueue();

        /// <summary>
        /// Safe from any thread (the handshake handler runs on a network worker). Only enqueues; <see cref="DrainQueued"/>
        /// does the Unity work on the main thread.
        /// </summary>
        public static void QueueServerMismatch(int serverBuild, string reason)
        {
            Pending.Enqueue(() =>
            {
                if (serverBuild > AgenciesBuild.Number)
                    MainSystem.Singleton.StartCoroutine(OfferBuildOfServer(serverBuild, reason));
                else
                    ShowServerReason(reason);
            });
        }

        /// <summary>Runs the queued work. Call from the Unity main thread (MainSystem.Update).</summary>
        public static void DrainQueued() => Pending.Drain();

        /// <summary>Called on the main thread when the server says its agencies build differs from ours, and updating does not help.</summary>
        private static void ShowServerReason(string reason)
        {
            UpdateWindow.Info = null;
            UpdateWindow.ShowStatusOnly(reason);
        }

        public static void StartDownload(AgenciesReleaseInfo info)
        {
            if (_busy || info == null) return;
            MainSystem.Singleton.StartCoroutine(DownloadAndStage(info));
        }

        public static void Retry(AgenciesReleaseInfo info)
        {
            SettingsSystem.CurrentSettings.AgenciesFailedBuild = 0;
            SettingsSystem.SaveSettings();
            UpdateWindow.ClearFailure();
            StartDownload(info);
        }

        private static IEnumerator DownloadAndStage(AgenciesReleaseInfo info)
        {
            if (_staged == info.Build)
            {
                UpdateWindow.Status = string.Format(Text.WillInstall, info.Build);
                yield break;
            }
            if (_busy) yield break;
            _busy = true;
            UpdateWindow.Status = string.Format(Text.Downloading, info.Build);

            try
            {
                var package = new ReleasePackage(AgenciesUpdatePaths.StagingDir(Root, info.Build), info.ClientZipName);
                yield return package.Download(info.ClientZipUrl, info.SumsUrl, sums => AgenciesRelease.ExpectedSha256(info, info.ClientZipName, sums));
                if (package.Error == null) package.StartHelper(HelperEntry, () => InstallOnExit(info.Build));
                if (package.Error != null)
                {
                    Fail(package.Error);
                    yield break;
                }

                _staged = info.Build;
                UpdateWindow.Status = string.Format(Text.WillInstall, info.Build);
            }
            finally
            {
                _busy = false;
            }
        }

        private static HelperOptions InstallOnExit(int build)
        {
            var current = Process.GetCurrentProcess();
            var options = new HelperOptions
            {
                Mode = HelperMode.Client,
                Target = Path.Combine(MainSystem.KspPath, "GameData"),
                Extract = AgenciesUpdatePaths.ExtractDir(Root, build),
                Backup = AgenciesUpdatePaths.BackupDir(Root),
                Result = AgenciesUpdatePaths.ResultPath(Root),
                Pid = current.Id,
                Build = build,
                WaitTimeoutSeconds = 0,
                RelaunchArgs = HelperCommandLine.JoinArgs(Environment.GetCommandLineArgs().Skip(1)),
                RelaunchDir = MainSystem.KspPath
            };
            if (SettingsSystem.CurrentSettings.AgenciesRelaunchAfterUpdate)
                options.Relaunch = current.MainModule.FileName;
            return options;
        }

        private static void Fail(string message)
        {
            LunaLog.LogError($"[LMP]: {message}");
            UpdateWindow.Status = message;
        }

        /// <summary>Deletes only numbered build directories; never last-result.txt or backup/.</summary>
        private static void CleanStaging()
        {
            if (!Directory.Exists(Root)) return;
            foreach (var dir in Directory.GetDirectories(Root))
            {
                var name = Path.GetFileName(dir);
                if (name.Length == 0 || !name.All(c => c >= '0' && c <= '9')) continue;
                if (_staged > 0 && name == _staged.ToString()) continue;
                try { Directory.Delete(dir, true); }
                catch (Exception e) { LunaLog.LogWarning($"[LMP]: Could not clean {dir}: {e.Message}"); }
            }
        }

        private static AgenciesLastResult ReadAndClearLastResult()
        {
            var path = AgenciesUpdatePaths.ResultPath(Root);
            if (!File.Exists(path)) return null;

            AgenciesLastResult last = null;
            if (HelperCommandLine.TryReadResult(path, out var success, out var build, out var previous, out var message))
            {
                last = new AgenciesLastResult { Success = success, Build = build, PreviousBuild = previous, Message = message };
                LunaLog.Log($"[LMP]: Last agencies update result: {ResultText(last)}");
                if (!success || build != AgenciesBuild.Number)
                {
                    SettingsSystem.CurrentSettings.AgenciesFailedBuild = build;
                    SettingsSystem.SaveSettings();
                }
            }
            ReleasePackage.TryDelete(path);
            return last;
        }

        private static string ResultText(AgenciesLastResult last)
        {
            if (last.Success && last.Build == AgenciesBuild.Number) return string.Format(Text.Updated, last.Build);
            if (last.Success) return string.Format(Text.NoEffect, last.Build);
            return string.IsNullOrEmpty(last.Message) ? string.Format(Text.Failed, last.Build) : last.Message;
        }
    }
}

using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpAgenciesUpdater;
using LmpCommon.Agency;
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace LmpClient.Systems.AgenciesUpdate
{
    /// <summary>
    /// A zip of a release: downloads and verifies it, and starts the installer helper that is in it.
    /// KSP's Mono has no System.IO.Compression, so the zip is read with KSP's own Ionic.Zip and only the helper exe is extracted here.
    /// </summary>
    internal sealed class ReleasePackage
    {
        private const string UserAgent = "LunaMP-Agencies";
        private const int SecondsForSmallFiles = 30;
        private const float SecondsWithoutProgress = 60;

        private static UpdateWindowText Text => LocalizationContainer.UpdateWindowText;

        private readonly string _folder, _zip;
        private string _sha256;

        public ReleasePackage(string folder, string zipName)
        {
            _folder = folder;
            _zip = Path.Combine(folder, zipName);
        }

        /// <summary>What went wrong, or null.</summary>
        public string Error { get; private set; }

        /// <param name="expectedSha256">Finds the hash that the zip must have in the text of the sums file.</param>
        public IEnumerator Download(string zipUrl, string sumsUrl, Func<string, string> expectedSha256)
        {
            try
            {
                Directory.CreateDirectory(_folder);
            }
            catch (Exception e)
            {
                Error = string.Format(Text.FailedBecause, e.Message);
                yield break;
            }

            string sums;
            using (var www = NewSmallGet(sumsUrl))
            {
                yield return www.SendWebRequest();
                if (www.isNetworkError || www.isHttpError)
                {
                    Error = string.Format(Text.NotDownloaded, www.error);
                    yield break;
                }
                sums = www.downloadHandler.text;
            }

            TryDelete(_zip);
            using (var www = NewGet(zipUrl))
            {
                try
                {
                    www.downloadHandler = new DownloadHandlerFile(_zip) { removeFileOnAbort = true };
                }
                catch (Exception e)
                {
                    Error = string.Format(Text.FailedBecause, e.Message);
                    yield break;
                }

                www.SendWebRequest();
                var idle = 0f;
                for (var bytes = 0UL; !www.isDone && idle < SecondsWithoutProgress; bytes = www.downloadedBytes)
                {
                    yield return null;
                    // A frame that takes long, or a game that stood still in the background, says nothing about the connection.
                    idle = www.downloadedBytes == bytes ? idle + Math.Min(Time.unscaledDeltaTime, 1) : 0;
                }

                if (!www.isDone)
                {
                    www.Abort();
                    Error = Text.ConnectionSilent;
                }
                else if (www.isNetworkError || www.isHttpError)
                {
                    Error = string.Format(Text.NotDownloaded, www.error);
                }
            }

            if (Error != null)
            {
                TryDelete(_zip);
                yield break;
            }

            // a yield cannot sit inside a try with a catch, so everything after the download is one helper
            Error = Verify(expectedSha256(sums));
        }

        private string Verify(string expected)
        {
            try
            {
                using (var fs = new FileStream(_zip, FileMode.Open, FileAccess.Read, FileShare.Read))
                    _sha256 = AgenciesRelease.Sha256Hex(fs);
                if (string.Equals(expected, _sha256, StringComparison.OrdinalIgnoreCase)) return null;

                TryDelete(_zip);
                return Text.NotVerified;
            }
            catch (Exception e)
            {
                TryDelete(_zip);
                return string.Format(Text.FailedBecause, e.Message);
            }
        }

        /// <param name="helperEntry">Where the helper is in the zip.</param>
        /// <param name="optionsWithoutZip">All but the zip and its hash.</param>
        /// <returns>Null when it did not start, see <see cref="Error"/>.</returns>
        public Process StartHelper(string helperEntry, Func<HelperOptions> optionsWithoutZip)
        {
            var helperExe = Path.Combine(_folder, "LmpAgenciesUpdater.exe");
            try
            {
                if (!ExtractHelper(helperEntry, helperExe))
                {
                    Error = Text.InvalidPackage;
                    return null;
                }

                var options = optionsWithoutZip();
                options.Zip = _zip;
                options.Sha256 = _sha256;
                return Process.Start(new ProcessStartInfo(helperExe, HelperCommandLine.Build(options))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            catch (Exception e)
            {
                TryDelete(_zip);
                TryDelete(helperExe);
                Error = string.Format(Text.FailedBecause, e.Message);
                return null;
            }
        }

        private bool ExtractHelper(string helperEntry, string destination)
        {
            using (var zip = Ionic.Zip.ZipFile.Read(_zip))
            {
                var entry = zip[helperEntry];
                if (entry == null) return false;
                using (var fs = File.Create(destination))
                    entry.Extract(fs);
            }
            return true;
        }

        internal static UnityWebRequest NewSmallGet(string url)
        {
            var www = NewGet(url);
            www.timeout = SecondsForSmallFiles;
            return www;
        }

        private static UnityWebRequest NewGet(string url)
        {
            var www = UnityWebRequest.Get(url);
            www.SetRequestHeader("User-Agent", UserAgent);
            www.redirectLimit = 5;
            return www;
        }

        internal static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
        }
    }
}

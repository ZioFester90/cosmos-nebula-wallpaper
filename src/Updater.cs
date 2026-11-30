// Updates from the project's GitHub Releases: asks for the latest release, and if it is
// newer, downloads its zip, checks it against the SHA-256 published beside it, puts the
// new files in place and starts the new version. All it sends GitHub is that request.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace CosmosWallpaper
{
    public sealed class Release
    {
        public Version Version;
        public string ZipUrl;
        public string HashUrl;
        public string Page;
    }

    public static class Updater
    {
        public const string Repository = "ZioFester90/cosmos-nebula-wallpaper";

        public static Version Current
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version; }
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var web = new WebClient();
            web.Headers[HttpRequestHeader.UserAgent] = "CosmosWallpaper-Updater";
            return web;
        }

        // The latest release if it is newer than this one, else null.
        public static Release Check()
        {
            string json;
            // COSMOS_WALLPAPER_RELEASES_URL: for testing, a release description elsewhere
            // (a local file:/// URL with file:/// assets works too).
            string source = Environment.GetEnvironmentVariable("COSMOS_WALLPAPER_RELEASES_URL");
            if (string.IsNullOrEmpty(source)) source = "https://api.github.com/repos/" + Repository + "/releases/latest";
            using (var web = Client())
            {
                web.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = web.DownloadString(source);
            }
            var release = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            string tag = (release["tag_name"] as string ?? "").TrimStart('v', 'V');
            Version version;
            if (!Version.TryParse(tag, out version)) return null;
            if (Normalize(version) <= Normalize(Current)) return null;
            var found = new Release { Version = version, Page = release["html_url"] as string };
            foreach (var item in (IEnumerable)release["assets"])
            {
                var asset = (Dictionary<string, object>)item;
                string name = asset["name"] as string ?? "";
                string url = asset["browser_download_url"] as string;
                if (name.EndsWith(".zip.sha256", StringComparison.OrdinalIgnoreCase)) found.HashUrl = url;
                else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) found.ZipUrl = url;
            }
            return found.ZipUrl != null && found.HashUrl != null ? found : null;
        }

        static Version Normalize(Version v)
        {
            return new Version(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));
        }

        // Downloads the release, checks it against its SHA-256 and unpacks it; returns the
        // folder holding the new CosmosWallpaper.exe. Nothing of the app changes yet.
        public static string Prepare(Release release)
        {
            string work = Path.Combine(Path.GetTempPath(), "CosmosWallpaper-update");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            string zip = Path.Combine(work, "update.zip");
            string expected;
            using (var web = Client())
            {
                web.DownloadFile(release.ZipUrl, zip);
                expected = web.DownloadString(release.HashUrl).Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
            }
            string actual;
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(zip))
            {
                actual = string.Concat(sha.ComputeHash(file).Select(b => b.ToString("x2")));
            }
            if (actual != expected) throw new Exception("the download does not match its SHA-256; nothing was changed");

            string unpacked = Path.Combine(work, "files");
            ZipFile.ExtractToDirectory(zip, unpacked);
            string newExe = Directory.GetFiles(unpacked, "CosmosWallpaper.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (newExe == null) throw new Exception("the release has no CosmosWallpaper.exe");
            return Path.GetDirectoryName(newExe);
        }

        // Puts the prepared files in place and starts the new version, which finishes the
        // swap. The caller then quits.
        public static void Apply(Release release, string from)
        {
            // A running exe can be renamed but not overwritten: it steps aside first.
            string app = Paths.AppDir;
            string self = Path.Combine(app, "CosmosWallpaper.exe");
            string old = self + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(self, old);
            try
            {
                foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    string target = Path.Combine(app, file.Substring(from.Length).TrimStart('\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(file, target, true);
                }
            }
            catch (Exception)
            {
                if (!File.Exists(self)) File.Move(old, self);
                throw;
            }
            Log.Write("updated from " + Current.ToString(3) + " to " + release.Version);
            Process.Start(new ProcessStartInfo(self, "--updated") { UseShellExecute = false });
        }

        // After an update: the old exe and the download go. The old version may still be
        // closing (its exe can't be deleted while it runs), so it is tried every second for
        // half a minute, off the interface thread. At any other start it finds nothing.
        public static void CleanUp()
        {
            string old = Path.Combine(Paths.AppDir, "CosmosWallpaper.exe.old");
            string download = Path.Combine(Path.GetTempPath(), "CosmosWallpaper-update");
            new System.Threading.Thread(() =>
            {
                for (int i = 0; i < 30 && (File.Exists(old) || Directory.Exists(download)); i++)
                {
                    if (i > 0) System.Threading.Thread.Sleep(1000);
                    try { if (File.Exists(old)) File.Delete(old); } catch (Exception) { }
                    try { if (Directory.Exists(download)) Directory.Delete(download, true); } catch (Exception) { }
                }
            }) { IsBackground = true }.Start();
        }
    }
}

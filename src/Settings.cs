// Where Cosmos Wallpaper keeps things, what can be set, and the short log.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CosmosWallpaper
{
    public static class Paths
    {
        // The app itself: a folder of the user's own, so it can update itself without an admin.
        public static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Cosmos Wallpaper");
        public static string InstalledExe { get { return Path.Combine(InstallDir, "CosmosWallpaper.exe"); } }

        // Its data: settings, the live state the page reads, Edge's profile, the log.
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CosmosWallpaper");
        public static string SettingsFile { get { return Path.Combine(DataDir, "settings.json"); } }
        public static string LiveFile { get { return Path.Combine(DataDir, "live.json"); } }
        public static string LogFile { get { return Path.Combine(DataDir, "log.txt"); } }
        public static string EdgeProfile { get { return Path.Combine(DataDir, "edge"); } }

        // The still wallpaper's pictures: Windows won't set a monitor's wallpaper from AppData.
        public static readonly string StillDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Cosmos Wallpaper");

        // The sky's page, next to the app.
        public static string SkyPage { get { return Path.Combine(AppDir, "sky", "index.html"); } }
        public static string AppDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
    }

    // Everything the settings window can change. Saved as JSON; the page gets the look.
    public sealed class Settings
    {
        // Look
        public double Brightness { get; set; }      // the nebula's light, 0.3 to 1.6
        public int ColorCycle { get; set; }         // seconds for a full turn of the color wheel
        public double Motion { get; set; }          // how fast the gas and stars drift, 0 to 2
        public double StarDensity { get; set; }     // 0.4 to 1.6 times the theme's stars
        public string ShootingStars { get; set; }   // off, rare, normal
        public bool Dust { get; set; }
        public bool Planet { get; set; }

        // Performance
        public int Fps { get; set; }                // 24, 30 or 60
        public bool HalfResolutionNebula { get; set; }
        public bool PauseOnFullscreen { get; set; }
        public bool PauseOnBattery { get; set; }
        public List<string> ExcludedMonitors { get; set; }

        // The app
        public bool Paused { get; set; }
        public bool StartWithWindows { get; set; }
        public bool DesktopIcon { get; set; }
        public bool AutoUpdate { get; set; }
        public DateTime LastUpdateCheck { get; set; }

        public Settings()
        {
            Brightness = 1;
            ColorCycle = 70;
            Motion = 1;
            StarDensity = 1;
            ShootingStars = "normal";
            Dust = true;
            Planet = false;
            Fps = 30;
            HalfResolutionNebula = false;
            PauseOnFullscreen = true;
            PauseOnBattery = true;
            ExcludedMonitors = new List<string>();
            Paused = false;
            StartWithWindows = true;
            DesktopIcon = true;
            AutoUpdate = true;
            LastUpdateCheck = DateTime.MinValue;
        }

        public static Settings Load()
        {
            try
            {
                if (File.Exists(Paths.SettingsFile))
                {
                    var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile));
                    if (s != null)
                    {
                        if (s.ExcludedMonitors == null) s.ExcludedMonitors = new List<string>();
                        if (s.ShootingStars == null) s.ShootingStars = "normal";
                        return s;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Write("settings could not be read, using the defaults: " + e.Message);
            }
            return new Settings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Paths.DataDir);
            Files.WriteAtomic(Paths.SettingsFile, new JavaScriptSerializer().Serialize(this));
        }

        // The part the page uses, as it reads it.
        public Dictionary<string, object> ForPage()
        {
            var d = new Dictionary<string, object>();
            d["brightness"] = Brightness;
            d["colorCycle"] = ColorCycle;
            d["motion"] = Motion;
            d["starDensity"] = StarDensity;
            d["shootingStars"] = ShootingStars;
            d["dust"] = Dust;
            d["planet"] = Planet;
            d["fps"] = Fps;
            d["halfNebula"] = HalfResolutionNebula;
            return d;
        }
    }

    public static class Files
    {
        // Written whole and then swapped in, so a reader never sees half of it.
        public static void WriteAtomic(string path, string text)
        {
            string part = path + ".part";
            File.WriteAllText(part, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(part, path);
        }
    }

    // Only what is worth knowing: errors, the sky closing on its own, monitor changes,
    // updates. One small file, started over past 200 KB.
    public static class Log
    {
        static readonly object Gate = new object();

        public static void Write(string text)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Paths.DataDir);
                    var file = new FileInfo(Paths.LogFile);
                    if (file.Exists && file.Length > 200 * 1024) file.Delete();
                    File.AppendAllText(Paths.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + Environment.NewLine);
                }
                catch (Exception) { }
            }
        }
    }
}

// The live sky: Microsoft Edge plays the page (sky\index.html) in one kiosk window over
// every monitor, and this moves the window into the desktop's wallpaper layer, under the
// icons. It reopens the sky if Edge closes or crashes, puts it back after Explorer
// restarts or the monitors change, pauses a monitor while a game or any window fills
// it, and hides the sky while the screen is locked, on battery, or when paused.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace CosmosWallpaper
{
    public sealed class Sky
    {
        public const string Prefix = "Cosmos Wallpaper ";

        Settings settings;
        DateTime? launched;
        string layoutOf;
        List<Monitor> monitorsOf;
        bool skyOpen;
        string liveNow = "";
        IntPtr tabless = IntPtr.Zero;

        public string Status { get; private set; }

        public Sky(Settings settings)
        {
            this.settings = settings;
            Status = "starting";
            // nothing paused until this run says so
            try { File.Delete(Paths.LiveFile); } catch (Exception) { }
            // what the earlier PowerShell version left in this folder
            try { File.Delete(Path.Combine(Paths.DataDir, "state.json")); } catch (Exception) { }
            try
            {
                string oldProfile = Path.Combine(Paths.DataDir, "edge-1");
                if (Directory.Exists(oldProfile)) Directory.Delete(oldProfile, true);
            }
            catch (Exception) { }
        }

        public void Use(Settings next)
        {
            settings = next;
        }

        // How soon to look again: quickly while Edge is opening, then every second.
        public int NextInterval
        {
            get { return launched.HasValue && (DateTime.Now - launched.Value).TotalSeconds < 20 ? 100 : 1000; }
        }

        public static string FindEdge()
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
                {
                    var path = key == null ? null : key.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                }
            }
            foreach (var dir in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles") })
            {
                if (string.IsNullOrEmpty(dir)) continue;
                var path = Path.Combine(dir, @"Microsoft\Edge\Application\msedge.exe");
                if (File.Exists(path)) return path;
            }
            return null;
        }

        // The monitors the sky covers: all but the ones turned off in the settings.
        public List<Monitor> Included(List<Monitor> all)
        {
            return all.Where(m => !settings.ExcludedMonitors.Contains(m.Device)).ToList();
        }

        public static int[] Bounds(List<Monitor> set)
        {
            int left = set.Min(m => m.X), top = set.Min(m => m.Y);
            int right = set.Max(m => m.X + m.Width), bottom = set.Max(m => m.Y + m.Height);
            return new[] { left, top, right - left, bottom - top };
        }

        // The monitors and the whole desktop's bounds, in real pixels, for the page.
        public static string Layout(List<Monitor> set)
        {
            var b = Bounds(set);
            return "mons=" + string.Join(";", set.Select(m => m.ToString())) +
                "&vx=" + b[0] + "&vy=" + b[1] + "&vw=" + b[2] + "&vh=" + b[3];
        }

        void Start(List<Monitor> set)
        {
            string edge = FindEdge();
            if (edge == null)
            {
                Status = "Microsoft Edge not found";
                return;
            }
            var b = Bounds(set);
            string layout = Layout(set);
            string url = new Uri(Paths.SkyPage).AbsoluteUri + "?n=1&" + layout +
                "&state=" + Uri.EscapeDataString(new Uri(Paths.LiveFile).AbsoluteUri);
            var args = string.Join(" ", new[]
            {
                // Edge's kiosk mode, made for signage: full screen with no bar, no notice on
                // how to leave full screen, and InPrivate, so no sign-in or sync prompts.
                "--kiosk \"" + url + "\"",
                "--edge-kiosk-type=fullscreen",
                "--user-data-dir=\"" + Paths.EdgeProfile + "\"",
                "--no-first-run",
                "--no-default-browser-check",
                "--hide-crash-restore-bubble",
                // less memory: no spare page process, no built-in extension pages
                "--disable-features=CalculateNativeWinOcclusion,SpareRendererForSitePerProcess",
                "--disable-component-extensions-with-background-pages",
                // the page is a local file and reads the local live state
                "--allow-file-access-from-files",
                "--disable-backgrounding-occluded-windows",
                "--disable-renderer-backgrounding",
                "--disable-background-timer-throttling",
                "--mute-audio",
                "--window-position=" + b[0] + "," + b[1],
                "--window-size=" + b[2] + "," + b[3],
            });
            // hidden from the start: Edge never shows the window on its own
            var start = new ProcessStartInfo(edge, args) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            Process.Start(start);
            launched = DateTime.Now;
            layoutOf = layout;
            monitorsOf = set;
            Status = "opening";
        }

        // What the page reads twice a second: which monitors are paused, and the look.
        void WriteLive(bool[] paused)
        {
            var live = new Dictionary<string, object>();
            live["paused"] = paused;
            live["settings"] = settings.ForPage();
            string json = new JavaScriptSerializer().Serialize(live);
            if (json == liveNow) return;
            Directory.CreateDirectory(Paths.DataDir);
            Files.WriteAtomic(Paths.LiveFile, json);
            liveNow = json;
        }

        public void Tick()
        {
            IntPtr worker = Native.FindWorker();
            if (worker == IntPtr.Zero) return;
            var all = Native.Monitors();
            var set = Included(all);
            if (set.Count == 0)
            {
                Stop();
                Status = "no monitor chosen";
                return;
            }
            IntPtr h = IntPtr.Zero;
            string title = "";
            foreach (var w in Native.FindWindows(Prefix, worker))
            {
                string t = Native.TitleOf(w);
                if (t.StartsWith(Prefix + "1"))
                {
                    h = w;
                    title = t;
                }
                else Native.Close(w);
            }
            if (h == IntPtr.Zero)
            {
                if (skyOpen)
                {
                    Log.Write("the sky closed (Edge closed or crashed), opening it again");
                    skyOpen = false;
                }
                if (!launched.HasValue || (DateTime.Now - launched.Value).TotalSeconds > 20) Start(set);
                return;
            }
            skyOpen = true;

            // Each monitor pauses while something fills it; all of them while the screen is
            // locked, on battery (if so set) or when paused from the tray icon.
            bool everyone = settings.Paused || Native.IsAway() || (settings.PauseOnBattery && Native.OnBattery());
            var covering = settings.PauseOnFullscreen ? Native.Covering(set, Prefix.Trim()) : new int[set.Count];
            var paused = new bool[set.Count];
            int free = 0;
            for (int i = 0; i < set.Count; i++)
            {
                paused[i] = everyone || covering[i] != 0;
                if (!paused[i]) free++;
            }

            // The monitors moved: open the sky again for the new layout. Not while a game
            // fills a monitor, though: it may switch its resolution for a while.
            string layout = Layout(set);
            if (free == set.Count && layoutOf != null && layoutOf != layout)
            {
                Log.Write("the monitors changed, opening the sky again");
                Native.Close(h);
                launched = null;
                skyOpen = false;
                return;
            }
            WriteLive(paused);

            // Until the page has drawn its first frame, the window waits just left of the
            // desktop, shown (so Edge draws) but out of sight: Edge's own first look is white.
            var b = Bounds(monitorsOf ?? set);
            int x = title.Contains("drawn") ? b[0] : b[0] - b[2] - 200;
            if (Native.GetParent(h) != worker) Native.Attach(h, worker, x, b[1], b[2], b[3]);
            else
            {
                Native.Place(h, worker, x, b[1], b[2], b[3], false);
                if (tabless != h)
                {
                    Native.DropTab(h);
                    tabless = h;
                }
            }
            Native.SetShown(h, free > 0);
            Status = settings.Paused ? "paused" : free == 0 ? "resting (nothing shows the desktop)" : "playing";
        }

        // Closes the sky and anything of its Edge profile still running.
        public void Stop()
        {
            StopAll();
            launched = null;
            layoutOf = null;
            monitorsOf = null;
            skyOpen = false;
            Status = "stopped";
        }

        // The same for any copy of the app, this one or not (setup uses it to take over).
        public static void StopAll()
        {
            var windows = Native.FindWindows(Prefix.Trim(), Native.FindWorker());
            foreach (var w in windows) Native.Close(w);
            if (windows.Count > 0) Thread.Sleep(2500);
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'msedge.exe'"))
                {
                    foreach (ManagementObject p in search.Get())
                    {
                        var line = p["CommandLine"] as string;
                        if (line != null && line.IndexOf(Paths.EdgeProfile, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            try { Process.GetProcessById(Convert.ToInt32(p["ProcessId"])).Kill(); } catch (Exception) { }
                        }
                    }
                }
            }
            catch (Exception) { }
            Native.Repaint();
        }

        // Whether a sky has drawn its first frame (its window says so in its title).
        public static bool Drawn()
        {
            foreach (var w in Native.FindWindows(Prefix.Trim(), Native.FindWorker()))
            {
                if (Native.TitleOf(w).Contains("drawn")) return true;
            }
            return false;
        }
    }
}

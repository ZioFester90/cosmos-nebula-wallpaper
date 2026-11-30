// The still wallpaper: a plain Windows wallpaper of the same stars, so from sign-in
// until the live sky starts, and whenever it is off, the stars are already there and only
// the nebula comes in. Each monitor gets its own picture, exactly its size, cut from one
// picture of the whole desktop that the sky's own page draws in Edge with no window: the
// stars sit exactly where the live sky starts them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace CosmosWallpaper
{
    public static class Still
    {
        // Makes the pictures and sets them; returns what it did. Slow (a few seconds): call
        // it off the interface thread. Throws with a reason when it can't.
        public static string Make(List<Monitor> monitors, double starDensity)
        {
            string edge = Sky.FindEdge();
            if (edge == null) throw new Exception("Microsoft Edge not found");
            Directory.CreateDirectory(Paths.DataDir);
            string profile = Path.Combine(Paths.DataDir, "edge-still");
            string url = new Uri(Paths.SkyPage).AbsoluteUri + "?n=1&still=1&" + Sky.Layout(monitors) +
                "&density=" + starDensity.ToString(CultureInfo.InvariantCulture);
            var start = new ProcessStartInfo(edge, string.Join(" ", new[]
            {
                "--headless=new", "--use-angle=d3d11", "--enable-gpu",
                "--user-data-dir=\"" + profile + "\"",
                "--force-device-scale-factor=1", "--window-size=800,600",
                "--virtual-time-budget=4000", "--dump-dom", "\"" + url + "\"",
            }))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            string page;
            using (var p = Process.Start(start))
            {
                var read = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(60000))
                {
                    try { p.Kill(); } catch (Exception) { }
                    throw new Exception("Edge took too long to draw the still picture");
                }
                page = read.Result;
            }
            try { Directory.Delete(profile, true); } catch (Exception) { }
            var found = Regex.Match(page, "data:image/png;base64,([A-Za-z0-9+/=]+)");
            if (!found.Success) throw new Exception("no still picture came back from Edge");

            var bounds = Sky.Bounds(monitors);
            Directory.CreateDirectory(Paths.StillDir);
            var paths = new List<string>();
            using (var whole = new Bitmap(new MemoryStream(Convert.FromBase64String(found.Groups[1].Value))))
            {
                for (int i = 0; i < monitors.Count; i++)
                {
                    var m = monitors[i];
                    string path = Path.Combine(Paths.StillDir, "stars-monitor-" + (i + 1) + ".png");
                    using (var piece = new Bitmap(m.Width, m.Height))
                    {
                        using (var g = Graphics.FromImage(piece))
                        {
                            g.DrawImage(whole, new Rectangle(0, 0, m.Width, m.Height),
                                new Rectangle(m.X - bounds[0], m.Y - bounds[1], m.Width, m.Height), GraphicsUnit.Pixel);
                        }
                        piece.Save(path, ImageFormat.Png);
                    }
                    paths.Add(path);
                }
            }

            // IDesktopWallpaper wants a single-threaded apartment.
            int done = 0;
            Exception failed = null;
            var sta = new Thread(() =>
            {
                try { done = Native.SetMonitorWallpapers(monitors, paths); }
                catch (Exception e) { failed = e; }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.Start();
            sta.Join();
            if (failed != null) throw failed;

            // pictures for monitors no longer there go
            foreach (var file in Directory.GetFiles(Paths.StillDir, "stars-monitor-*.png"))
            {
                if (!paths.Contains(file)) { try { File.Delete(file); } catch (Exception) { } }
            }
            return done + " of " + monitors.Count + " monitors";
        }
    }
}

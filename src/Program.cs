// Cosmos Wallpaper: a living deep-space desktop wallpaper for Windows. This is the app:
// it installs itself for the current user (Setup, with Lemì), sits in the notification
// area next to the clock, keeps the live sky running (Sky), makes the still wallpaper
// (Still), takes the settings (SettingsWindow) and updates itself from GitHub (Updater).
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Cosmos Wallpaper")]
[assembly: AssemblyProduct("Cosmos Wallpaper")]
[assembly: AssemblyDescription("A living deep-space desktop wallpaper")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.1.0")]
[assembly: AssemblyFileVersion("1.1.0")]

namespace CosmosWallpaper
{
    static class Program
    {
        const string MutexName = "Local\\CosmosWallpaperApp";
        // set by a second start, to show the settings of the one running
        public const string ShowName = "Local\\CosmosWallpaperShowSettings";
        // set by setup, to have the running one quit before it's replaced
        public const string QuitName = "Local\\CosmosWallpaperQuit";

        [STAThread]
        static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool updated = args.Contains("--updated");
            bool firstRun = args.Contains("--first-run");
            bool fromSetup = args.Contains("--from-setup");

            // Started from anywhere but its own folder (a download): setup, with Lemì; or,
            // with --silent, straight in with no window, as before.
            if (!updated && !Installer.RunningInstalled())
            {
                try
                {
                    if (args.Contains("--silent"))
                    {
                        Installer.Install();
                        System.Diagnostics.Process.Start(Paths.InstalledExe, "--first-run");
                    }
                    else
                    {
                        Setup.Run();
                    }
                }
                catch (Exception e)
                {
                    Log.Write("setup: " + e.Message);
                    MessageBox.Show("Cosmos Wallpaper could not install itself:\n" + e.Message, "Cosmos Wallpaper",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return;
            }

            // One at a time: a second start (the desktop icon, the Start menu) opens the
            // settings of the one running. After an update or setup, wait for the old one to go.
            bool mine;
            using (var mutex = new Mutex(false, MutexName))
            {
                try { mine = mutex.WaitOne(updated || firstRun || fromSetup ? 15000 : 0); }
                catch (AbandonedMutexException) { mine = true; }
                if (!mine)
                {
                    EventWaitHandle show;
                    if (EventWaitHandle.TryOpenExisting(ShowName, out show)) { show.Set(); show.Dispose(); }
                    return;
                }
                Updater.CleanUp();
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName))
                {
                    Application.Run(new TrayApp(showEvent, firstRun, updated));
                }
                mutex.ReleaseMutex();
            }
        }
    }

    // Puts the app in its own folder, adds it to the Start menu, the desktop and sign-in,
    // and takes over from the earlier PowerShell version if it finds it.
    static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Cosmos Wallpaper";

        public static string StartMenuLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Cosmos Wallpaper.lnk"); }
        }

        public static string DesktopLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Cosmos Wallpaper.lnk"); }
        }

        public static bool RunningInstalled()
        {
            return string.Equals(Path.GetFullPath(Paths.AppDir).TrimEnd('\\'), Path.GetFullPath(Paths.InstallDir).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }

        public static void Install()
        {
            TakeOverFromScript();
            Directory.CreateDirectory(Paths.InstallDir);
            string self = Assembly.GetExecutingAssembly().Location;
            CopyInto(self, Paths.InstalledExe);
            string sky = Path.Combine(Paths.AppDir, "sky");
            foreach (var file in Directory.GetFiles(sky, "*", SearchOption.AllDirectories))
            {
                CopyInto(file, Path.Combine(Paths.InstallDir, "sky", file.Substring(sky.Length).TrimStart('\\')));
            }
            var settings = Settings.Load();
            Apply(settings);
        }

        static void CopyInto(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to, true);
        }

        // Shortcuts and sign-in, as the settings say.
        public static void Apply(Settings settings)
        {
            MakeShortcut(StartMenuLink);
            if (settings.DesktopIcon) MakeShortcut(DesktopLink);
            else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (settings.StartWithWindows) key.SetValue(RunName, "\"" + Paths.InstalledExe + "\"");
                else key.DeleteValue(RunName, false);
            }
        }

        static void MakeShortcut(string path)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(path);
            link.TargetPath = Paths.InstalledExe;
            link.WorkingDirectory = Paths.InstallDir;
            link.Description = "Cosmos Wallpaper: a living deep-space desktop wallpaper";
            link.IconLocation = Paths.InstalledExe + ",0";
            link.Save();
        }

        // The earlier PowerShell version: stop it and take its shortcuts away.
        static void TakeOverFromScript()
        {
            EventWaitHandle stop;
            if (EventWaitHandle.TryOpenExisting("Local\\CosmosWallpaperStop", out stop)) { stop.Set(); stop.Dispose(); Thread.Sleep(5000); }
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            foreach (var old in new[] { Path.Combine(startup, "Cosmos Wallpaper.lnk"), Path.Combine(programs, "Cosmos Wallpaper - Stop.lnk") })
            {
                try { if (File.Exists(old)) File.Delete(old); } catch (Exception) { }
            }
            // and what it kept in the data folder this app now uses
            foreach (var file in new[] { "CosmosWallpaper.exe", "state.json", "cosmos.ico" })
            {
                try { File.Delete(Path.Combine(Paths.DataDir, file)); } catch (Exception) { }
            }
            try { if (Directory.Exists(Path.Combine(Paths.DataDir, "edge-1"))) Directory.Delete(Path.Combine(Paths.DataDir, "edge-1"), true); } catch (Exception) { }
        }

        // Everything but the still wallpaper's pictures, which stay as the wallpaper.
        public static void Uninstall()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey)) key.DeleteValue(RunName, false);
            foreach (var link in new[] { StartMenuLink, DesktopLink }) { try { if (File.Exists(link)) File.Delete(link); } catch (Exception) { } }
            // The app's own folders go once it has quit and Edge has let go of its profile:
            // tried every second for half a minute, until both are gone. (Not "timeout",
            // which doesn't wait at all in a cmd with no window; and not from inside the
            // app's folder, which a cmd standing in it couldn't remove.)
            string a = "\"" + Paths.InstallDir + "\"", b = "\"" + Paths.DataDir + "\"";
            string script = "/c for /l %i in (1,1,30) do (ping -n 2 127.0.0.1 >nul & rmdir /s /q " + a + " 2>nul & rmdir /s /q " + b +
                " 2>nul & if not exist " + a + " if not exist " + b + " exit)";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", script)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Path.GetTempPath(),
            });
        }
    }

    // The icon next to the clock, its menu, and the timer that keeps the sky going.
    sealed class TrayApp : ApplicationContext
    {
        readonly NotifyIcon icon;
        readonly System.Windows.Forms.Timer timer;
        readonly Sky sky;
        readonly ToolStripMenuItem statusItem, pauseItem, startupItem;
        // a window-less control on the interface thread, for work coming back from others
        readonly Control ui = new Control();
        Settings settings;
        SettingsWindow form;
        DateTime nextUpdateCheck;
        EventWaitHandle quitEvent;

        public TrayApp(EventWaitHandle showEvent, bool firstRun, bool updated)
        {
            settings = Settings.Load();
            sky = new Sky(settings);
            ui.CreateControl();
            IntPtr handle = ui.Handle;

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Cosmos Wallpaper") { Enabled = false };
            pauseItem = new ToolStripMenuItem("Pause", null, (s, e) => TogglePause());
            var restartItem = new ToolStripMenuItem("Restart the sky", null, (s, e) => sky.Stop());
            var settingsItem = new ToolStripMenuItem("Settings...", null, (s, e) => ShowSettings());
            startupItem = new ToolStripMenuItem("Start with Windows", null, (s, e) => ToggleStartup());
            var quitItem = new ToolStripMenuItem("Quit", null, (s, e) => Quit());
            menu.Items.AddRange(new ToolStripItem[] { statusItem, new ToolStripSeparator(), pauseItem, restartItem, settingsItem, startupItem, new ToolStripSeparator(), quitItem });
            menu.Opening += (s, e) => RefreshMenu();
            menu.Renderer = new DarkMenu();
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;
            menu.Font = new Font("Segoe UI", 9.5F);
            menu.Padding = new Padding(4);
            foreach (ToolStripItem item in menu.Items) { item.ForeColor = Color.FromArgb(230, 233, 245); item.Padding = new Padding(4, 4, 4, 4); }
            statusItem.ForeColor = Color.FromArgb(140, 148, 184);

            icon = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Cosmos Wallpaper",
                ContextMenuStrip = menu,
                Visible = true,
            };
            icon.DoubleClick += (s, e) => ShowSettings();

            timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (s, e) => Tick();
            timer.Start();

            // A second start of the app asks this one to show its settings.
            var waiter = new Thread(() =>
            {
                while (true)
                {
                    showEvent.WaitOne();
                    try { ui.BeginInvoke(new Action(ShowSettings)); } catch (Exception) { return; }
                }
            }) { IsBackground = true };
            waiter.Start();
            // Setup, installing a new copy over this one, asks it to quit.
            quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitName);
            new Thread(() =>
            {
                quitEvent.WaitOne();
                try { ui.BeginInvoke(new Action(Quit)); } catch (Exception) { }
            }) { IsBackground = true }.Start();

            nextUpdateCheck = DateTime.Now.AddMinutes(1);

            if (updated)
            {
                icon.ShowBalloonTip(5000, "Cosmos Wallpaper", "Updated to " + Updater.Current.ToString(3) + ".", ToolTipIcon.Info);
            }
            if (firstRun)
            {
                icon.ShowBalloonTip(8000, "Cosmos Wallpaper is running",
                    "Find it here, next to the clock (under the ^ arrow if Windows hides it), or from the desktop icon.",
                    ToolTipIcon.Info);
                MakeStill(false);
            }
        }

        void Tick()
        {
            timer.Stop();
            try { sky.Tick(); }
            catch (Exception e) { Log.Write("error: " + e.Message); }
            string tip = "Cosmos Wallpaper: " + sky.Status;
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (form != null && form.IsVisible) form.SetStatus(sky.Status);
            if (settings.AutoUpdate && DateTime.Now >= nextUpdateCheck)
            {
                nextUpdateCheck = DateTime.Now.AddHours(6);
                if ((DateTime.Now - settings.LastUpdateCheck).TotalHours >= 24) CheckForUpdate(false);
            }
            timer.Interval = sky.NextInterval;
            timer.Start();
        }

        void RefreshMenu()
        {
            statusItem.Text = "Cosmos Wallpaper " + Updater.Current.ToString(3) + ": " + sky.Status;
            pauseItem.Text = settings.Paused ? "Resume" : "Pause";
            startupItem.Checked = settings.StartWithWindows;
        }

        void TogglePause()
        {
            settings.Paused = !settings.Paused;
            Changed(settings);
        }

        void ToggleStartup()
        {
            settings.StartWithWindows = !settings.StartWithWindows;
            Changed(settings);
        }

        // From the menu or the settings window: save, apply, pass the look to the page.
        public void Changed(Settings next)
        {
            settings = next;
            settings.Save();
            sky.Use(settings);
            try { Installer.Apply(settings); } catch (Exception e) { Log.Write("shortcuts: " + e.Message); }
        }

        void ShowSettings()
        {
            try
            {
                if (form == null) form = new SettingsWindow(settings, this);
                form.Show(sky.Status);
            }
            catch (Exception e)
            {
                Log.Write("settings window: " + e.Message);
                MessageBox.Show("The settings window could not open:\n" + e.Message, "Cosmos Wallpaper");
            }
        }

        // The still wallpaper, made off the interface thread; says how it went.
        public void MakeStill(bool tell)
        {
            var monitors = sky.Included(Native.Monitors());
            double density = settings.StarDensity;
            var work = new Thread(() =>
            {
                string said;
                bool ok;
                try { said = "Still wallpaper set on " + Still.Make(monitors, density) + "."; ok = true; }
                catch (Exception e) { said = "The still wallpaper could not be made: " + e.Message; ok = false; Log.Write("still wallpaper: " + e.Message); }
                if (tell || !ok)
                {
                    ui.BeginInvoke(new Action(() =>
                        icon.ShowBalloonTip(5000, "Cosmos Wallpaper", said, ok ? ToolTipIcon.Info : ToolTipIcon.Warning)));
                }
            }) { IsBackground = true };
            work.Start();
        }

        // Asks GitHub for a newer release; installs it on its own, or asks when asked.
        public void CheckForUpdate(bool askFirst)
        {
            var work = new Thread(() =>
            {
                Release release = null;
                string failed = null;
                try { release = Updater.Check(); }
                catch (Exception e) { failed = e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    settings.LastUpdateCheck = DateTime.Now;
                    settings.Save();
                    if (failed != null)
                    {
                        if (askFirst) MessageBox.Show("Could not check for updates:\n" + failed, "Cosmos Wallpaper");
                        return;
                    }
                    if (release == null)
                    {
                        if (askFirst) MessageBox.Show("Cosmos Wallpaper " + Updater.Current.ToString(3) + " is the latest version.", "Cosmos Wallpaper");
                        return;
                    }
                    if (askFirst && MessageBox.Show("Cosmos Wallpaper " + release.Version + " is out. Install it now?", "Cosmos Wallpaper",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    InstallUpdate(release);
                }));
            }) { IsBackground = true };
            work.Start();
        }

        // Downloads and checks the release in the background; only once it is sound does
        // the sky stop and the new version take over.
        void InstallUpdate(Release release)
        {
            var work = new Thread(() =>
            {
                string ready = null;
                string failed = null;
                try { ready = Updater.Prepare(release); }
                catch (Exception e) { failed = e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    if (failed == null)
                    {
                        try
                        {
                            sky.Stop();
                            Updater.Apply(release, ready);
                            Exit(false);
                            return;
                        }
                        catch (Exception e) { failed = e.Message; }
                    }
                    Log.Write("update to " + release.Version + " failed: " + failed);
                    icon.ShowBalloonTip(5000, "Cosmos Wallpaper", "The update failed: " + failed, ToolTipIcon.Warning);
                }));
            }) { IsBackground = true };
            work.Start();
        }

        // The sky stops and everything goes, off the interface thread so Lemì keeps moving
        // meanwhile; then afterRemoving is called (from that thread) with what quits the app.
        public void UninstallAndQuit(Action<Action> afterRemoving)
        {
            timer.Stop();
            new Thread(() =>
            {
                try { sky.Stop(); } catch (Exception) { }
                try { Installer.Uninstall(); } catch (Exception e) { Log.Write("uninstall: " + e.Message); }
                afterRemoving(() => Exit(false));
            }) { IsBackground = true }.Start();
        }

        void Quit()
        {
            sky.Stop();
            Exit(false);
        }

        void Exit(bool stopSky)
        {
            if (stopSky) sky.Stop();
            timer.Stop();
            icon.Visible = false;
            icon.Dispose();
            ExitThread();
        }
    }

    // The tray menu in the settings window's colors: dark, a soft highlight.
    sealed class DarkMenu : ToolStripProfessionalRenderer
    {
        public DarkMenu() : base(new DarkColors()) { RoundedEdges = true; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Color.FromArgb(230, 233, 245) : Color.FromArgb(140, 148, 184);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = new Rectangle(e.ImageRectangle.X + 2, e.ImageRectangle.Y + 2, e.ImageRectangle.Width - 4, e.ImageRectangle.Height - 4);
            using (var pen = new Pen(Color.FromArgb(124, 140, 255), 2F))
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(pen, new[]
                {
                    new Point(r.Left + 2, r.Top + r.Height / 2),
                    new Point(r.Left + r.Width / 2 - 1, r.Bottom - 3),
                    new Point(r.Right - 2, r.Top + 3),
                });
            }
        }
    }

    sealed class DarkColors : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(18, 23, 49);
        static readonly Color Hover = Color.FromArgb(39, 47, 88);
        static readonly Color Edge = Color.FromArgb(44, 52, 96);
        public override Color ToolStripDropDownBackground { get { return Back; } }
        public override Color ImageMarginGradientBegin { get { return Back; } }
        public override Color ImageMarginGradientMiddle { get { return Back; } }
        public override Color ImageMarginGradientEnd { get { return Back; } }
        public override Color MenuBorder { get { return Edge; } }
        public override Color MenuItemBorder { get { return Hover; } }
        public override Color MenuItemSelected { get { return Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
        public override Color SeparatorDark { get { return Edge; } }
        public override Color SeparatorLight { get { return Back; } }
        public override Color CheckBackground { get { return Back; } }
        public override Color CheckSelectedBackground { get { return Hover; } }
        public override Color CheckPressedBackground { get { return Hover; } }
    }
}

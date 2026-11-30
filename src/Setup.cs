// Setup, with Lemì: the window you get when you run the app from where you downloaded
// it. Three steps: what will happen (with the two choices that matter), the work as it is
// done, and where to find the app afterwards. Installing over a copy already there (an
// update, or the same version again) keeps its settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace CosmosWallpaper
{
    static class Setup
    {
        public static void Run()
        {
            var w = new LemiWindow();
            w.Lemi.Shell = LemiShell.Stellar;
            var settings = Settings.Load();
            string installed = InstalledVersion();
            string mine = Updater.Current.ToString(3);
            bool busy = false;
            w.OnClose = () => { if (!busy) w.Window.Close(); };

            Action finish = null;
            Action<string> fail = null;

            // 1. What will happen.
            string hello = installed == null
                ? "Hi, I'm Lemì. I'll put a living sky behind your desktop icons, on all your monitors. It takes a few seconds."
                : installed == mine
                    ? "Hi, I'm Lemì. Cosmos Wallpaper " + mine + " is already on this PC. I can install it again; your settings stay as they are."
                    : "Hi, I'm Lemì. Cosmos Wallpaper " + installed + " is on this PC: I'll put " + mine + " in its place. Your settings stay as they are.";
            w.Page(LemiFace.Idle, hello, "Step 1 of 3");
            var desktop = w.Switch("Icon on the desktop", settings.DesktopIcon);
            var startup = w.Switch("Start with Windows", settings.StartWithWindows);
            w.Note("Just for you, with no admin rights. You can change these later in the settings.");
            w.Button("Cancel", "Action", () => w.Window.Close());
            w.Button(installed == null ? "Install" : installed == mine ? "Install again" : "Update", "Primary", () =>
            {
                settings.DesktopIcon = desktop.IsChecked == true;
                settings.StartWithWindows = startup.IsChecked == true;
                busy = true;

                // 2. The work, a line each.
                w.Page(LemiFace.Working, "Setting things up…", "Step 2 of 3");
                bool running = RunningCopies().Count > 0;
                var closing = running ? w.AddLine("Closing the Cosmos Wallpaper that's running") : null;
                var copying = w.AddLine("Copying the app");
                var stars = w.AddLine("Drawing the stars for your monitors");
                var starting = w.AddLine("Starting the sky");
                Action<Action> ui = a => w.Window.Dispatcher.BeginInvoke(a);

                new Thread(() =>
                {
                    try
                    {
                        if (closing != null)
                        {
                            ui(closing.Working);
                            CloseRunning();
                            ui(closing.Done);
                        }

                        ui(copying.Working);
                        settings.Save();
                        Installer.Install();
                        ui(copying.Done);
                    }
                    catch (Exception e)
                    {
                        Log.Write("setup: " + e.Message);
                        ui(() => fail(e.Message));
                        return;
                    }

                    // The rest can go wrong without spoiling the install: said, and on.
                    ui(stars.Working);
                    try
                    {
                        var monitors = Native.Monitors().Where(m => !settings.ExcludedMonitors.Contains(m.Device)).ToList();
                        Still.Make(monitors, settings.StarDensity);
                        ui(stars.Done);
                    }
                    catch (Exception e)
                    {
                        Log.Write("setup, still wallpaper: " + e.Message);
                        ui(() => stars.Failed("skipped, " + e.Message));
                    }

                    ui(starting.Working);
                    Process.Start(Paths.InstalledExe, "--from-setup");
                    var until = DateTime.Now.AddSeconds(25);
                    bool drawn = false;
                    while (!drawn && DateTime.Now < until)
                    {
                        Thread.Sleep(400);
                        drawn = Sky.Drawn();
                    }
                    ui(() => { if (drawn) starting.Done(); else starting.Failed("it's taking a while, it should show soon"); });
                    Thread.Sleep(700);
                    ui(finish);
                }) { IsBackground = true }.Start();
            });

            // 3. Where to find it.
            finish = () =>
            {
                busy = false;
                w.Page(LemiFace.Done,
                    "Done. Have a look at your desktop. Cosmos Wallpaper lives next to the clock (under the ^ arrow if Windows hides it): double-click it for the settings.",
                    "Step 3 of 3");
                w.Note("Click me to change my shell.");
                w.Button("Open settings", "Action", () =>
                {
                    EventWaitHandle show;
                    if (EventWaitHandle.TryOpenExisting(Program.ShowName, out show)) { show.Set(); show.Dispose(); }
                    w.Window.Close();
                });
                w.Button("Close", "Primary", () => w.Window.Close());
                // a moment of the tick, then the usual face
                var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                back.Tick += (s, e) => { back.Stop(); if (w.Lemi.Face == LemiFace.Done) w.Lemi.Face = LemiFace.Idle; };
                back.Start();
            };

            fail = message =>
            {
                busy = false;
                w.Page(LemiFace.Attention,
                    "I couldn't finish: " + message + "\nTry again in a moment; if it keeps happening, an issue on GitHub helps.",
                    "Something went wrong");
                w.Button("Close", "Primary", () => w.Window.Close());
            };

            w.Window.ShowDialog();
        }

        // The version in the install folder, if there is one.
        static string InstalledVersion()
        {
            if (!File.Exists(Paths.InstalledExe)) return null;
            try
            {
                var info = FileVersionInfo.GetVersionInfo(Paths.InstalledExe);
                return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart).ToString(3);
            }
            catch (Exception) { return "an earlier version"; }
        }

        // The installed app, running.
        static List<Process> RunningCopies()
        {
            var list = new List<Process>();
            int self = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName("CosmosWallpaper"))
            {
                if (p.Id == self) continue;
                try
                {
                    if (string.Equals(Path.GetFullPath(p.MainModule.FileName), Path.GetFullPath(Paths.InstalledExe), StringComparison.OrdinalIgnoreCase)) list.Add(p);
                }
                catch (Exception) { }
            }
            return list;
        }

        // Asks the running app to quit (1.1 and later listen); an earlier one, or one that
        // doesn't answer, is ended. Then its sky goes too.
        static void CloseRunning()
        {
            EventWaitHandle quit;
            if (EventWaitHandle.TryOpenExisting(Program.QuitName, out quit)) { quit.Set(); quit.Dispose(); }
            foreach (var p in RunningCopies())
            {
                if (!p.WaitForExit(8000))
                {
                    try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
                }
            }
            Sky.StopAll();
        }
    }
}

// The settings window (its look is SettingsWindow.xaml, built into the exe). Every change
// is saved and reaches the sky at once. Closing it only hides it.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace CosmosWallpaper
{
    sealed class SettingsWindow
    {
        readonly Settings settings;
        readonly TrayApp app;
        readonly Window window;
        bool loading = true;

        public SettingsWindow(Settings settings, TrayApp app)
        {
            this.settings = settings;
            this.app = app;
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("CosmosWallpaper.SettingsWindow.xaml"))
            {
                window = (Window)XamlReader.Load(xaml);
            }
            // keys typed in a WPF window shown from a WinForms app
            ElementHost.EnableModelessKeyboardInterop(window);
            window.Closing += Hide;

            using (var icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location))
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                window.Icon = source;
            }
            var big = Path.Combine(Paths.AppDir, "sky", "app-icon.png");
            Find<System.Windows.Controls.Image>("AppIcon").Source = Picture(big) ?? window.Icon;
            Find<System.Windows.Controls.Image>("BannerImage").Source = Picture(Path.Combine(Paths.AppDir, "sky", "banner.png"));
            var banner = Find<Border>("Banner");
            banner.MouseLeftButtonDown += (s, e) => window.DragMove();
            // the picture rounded at the top like the window (a border's own corners don't
            // clip what is inside it)
            banner.SizeChanged += (s, e) => banner.Clip = new System.Windows.Media.RectangleGeometry(
                new Rect(0, 0, banner.ActualWidth, banner.ActualHeight + 20), 17, 17);
            Find<Button>("CloseButton").Click += (s, e) => window.Hide();
            Find<TextBlock>("VersionText").Text = "Version " + Updater.Current.ToString(3) + "  ·  github.com/" + Updater.Repository;

            // Look
            AddSlider("Brightness", (int)Math.Round(settings.Brightness * 100), v => settings.Brightness = v / 100.0, v => v + "%");
            AddSlider("ColorCycle", settings.ColorCycle, v => settings.ColorCycle = v, v => v + " s");
            AddSlider("Motion", (int)Math.Round(settings.Motion * 100), v => settings.Motion = v / 100.0, v => v + "%");
            AddSlider("Stars", (int)Math.Round(settings.StarDensity * 100), v => settings.StarDensity = v / 100.0, v => v + "%");
            AddPills(new[] { "ShootingOff", "ShootingRare", "ShootingNormal" }, new[] { "off", "rare", "normal" }, settings.ShootingStars, v => settings.ShootingStars = v);
            AddSwitch("Dust", settings.Dust, v => settings.Dust = v);
            AddSwitch("Planet", settings.Planet, v => settings.Planet = v);

            // Performance
            AddPills(new[] { "Fps24", "Fps30", "Fps60" }, new[] { "24", "30", "60" }, settings.Fps.ToString(), v => settings.Fps = int.Parse(v));
            AddSwitch("HalfNebula", settings.HalfResolutionNebula, v => settings.HalfResolutionNebula = v);
            AddSwitch("PauseFullscreen", settings.PauseOnFullscreen, v => settings.PauseOnFullscreen = v);
            AddSwitch("PauseBattery", settings.PauseOnBattery, v => settings.PauseOnBattery = v);

            // Monitors: one switch each.
            var list = Find<StackPanel>("MonitorList");
            var style = (Style)window.FindResource("Switch");
            foreach (var m in Native.Monitors())
            {
                string device = m.Device;
                var box = new CheckBox
                {
                    Style = style,
                    Content = device.TrimStart('\\', '.') + "   " + m.Width + " × " + m.Height + "   at " + m.X + ", " + m.Y,
                    IsChecked = !settings.ExcludedMonitors.Contains(device),
                };
                box.Checked += (s, e) => { settings.ExcludedMonitors.Remove(device); Changed(); };
                box.Unchecked += (s, e) => { settings.ExcludedMonitors.Remove(device); settings.ExcludedMonitors.Add(device); Changed(); };
                list.Children.Add(box);
            }
            Find<Button>("RebuildStill").Click += (s, e) => app.MakeStill(true);

            // App
            AddSwitch("StartWithWindows", settings.StartWithWindows, v => settings.StartWithWindows = v);
            AddSwitch("DesktopIcon", settings.DesktopIcon, v => settings.DesktopIcon = v);
            AddSwitch("AutoUpdate", settings.AutoUpdate, v => settings.AutoUpdate = v);
            Find<Button>("CheckUpdates").Click += (s, e) => app.CheckForUpdate(true);
            Find<Button>("OpenLog").Click += (s, e) =>
            {
                Directory.CreateDirectory(Paths.DataDir);
                Process.Start("explorer.exe", "\"" + Paths.DataDir + "\"");
            };
            Find<Button>("Uninstall").Click += (s, e) => Uninstall();

            loading = false;
        }

        public void Show(string status)
        {
            SetStatus(status);
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        public void SetStatus(string status)
        {
            Find<TextBlock>("StatusText").Text = char.ToUpper(status[0]) + status.Substring(1);
        }

        public bool IsVisible { get { return window.IsVisible; } }

        void Hide(object sender, CancelEventArgs e)
        {
            e.Cancel = true;
            window.Hide();
        }

        T Find<T>(string name) where T : class
        {
            return window.FindName(name) as T;
        }

        static BitmapImage Picture(string path)
        {
            if (!File.Exists(path)) return null;
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.UriSource = new Uri(path);
            picture.EndInit();
            return picture;
        }

        void Changed()
        {
            if (!loading) app.Changed(settings);
        }

        void AddSlider(string name, int value, Action<int> set, Func<int, string> show)
        {
            var slider = Find<Slider>(name);
            var label = Find<TextBlock>(name + "Value");
            slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, value));
            label.Text = show((int)slider.Value);
            slider.ValueChanged += (s, e) =>
            {
                int v = (int)Math.Round(slider.Value);
                label.Text = show(v);
                set(v);
                Changed();
            };
        }

        void AddSwitch(string name, bool value, Action<bool> set)
        {
            var box = Find<CheckBox>(name);
            box.IsChecked = value;
            box.Checked += (s, e) => { set(true); Changed(); };
            box.Unchecked += (s, e) => { set(false); Changed(); };
        }

        void AddPills(string[] names, string[] values, string current, Action<string> set)
        {
            for (int i = 0; i < names.Length; i++)
            {
                var pill = Find<RadioButton>(names[i]);
                string value = values[i];
                pill.IsChecked = value == current;
                pill.Checked += (s, e) => { set(value); Changed(); };
            }
            bool any = false;
            foreach (var n in names) any |= Find<RadioButton>(n).IsChecked == true;
            if (!any) Find<RadioButton>(names[names.Length - 1]).IsChecked = true;
        }

        // Lemì asks first; then it works while everything goes, and says goodbye.
        void Uninstall()
        {
            var w = new LemiWindow();
            w.Lemi.Shell = LemiShell.Stellar;
            bool busy = false;
            w.OnClose = () => { if (!busy) w.Window.Close(); };
            w.Page(LemiFace.Attention,
                "Remove Cosmos Wallpaper from this PC? The app, its settings and its shortcuts go. The still wallpaper stays as your wallpaper; you can change it in Windows' settings.",
                "Uninstall");
            w.Button("Keep it", "Action", () => w.Window.Close());
            w.Button("Uninstall", "Danger", () =>
            {
                busy = true;
                window.Hide();
                w.Page(LemiFace.Working, "Removing everything…", "Uninstall");
                app.UninstallAndQuit(exit => w.Window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    w.Page(LemiFace.Idle, "Done. Thanks for having me on your desktop. Bye!", "Uninstall");
                    var bye = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
                    bye.Tick += (s, e) => { bye.Stop(); w.Window.Close(); exit(); };
                    bye.Start();
                })));
            });
            w.Window.ShowDialog();
        }
    }
}

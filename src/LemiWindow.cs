// The window Lemì talks to you from (its look is LemiWindow.xaml, built into the exe):
// Lemì on the left with a face, a speech bubble, and whatever the step needs below it
// (switches, a list of what's being done, a note), with buttons at the bottom. Click Lemì
// to change its shell.
using System;
using System.Drawing;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CosmosWallpaper
{
    sealed class LemiWindow
    {
        public readonly Window Window;
        public readonly Lemi Lemi;
        readonly TextBlock say, step;
        readonly StackPanel body, actions;

        // What the close button does; by default it closes the window.
        public Action OnClose;

        public LemiWindow()
        {
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("CosmosWallpaper.LemiWindow.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }
            using (var icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location))
            {
                Window.Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            Find<System.Windows.Controls.Image>("AppIcon").Source = Window.Icon;
            say = Find<TextBlock>("Say");
            step = Find<TextBlock>("StepText");
            body = Find<StackPanel>("Body");
            actions = Find<StackPanel>("Actions");

            Lemi = new Lemi(150);
            var host = Find<Border>("LemiHost");
            host.Child = Lemi.View;
            host.ToolTip = "Lemì. Click to change its shell.";
            host.MouseLeftButtonUp += (s, e) => Lemi.Shell = Lemi.Shell == LemiShell.Stellar ? LemiShell.Classic : LemiShell.Stellar;

            Find<Border>("Header").MouseLeftButtonDown += (s, e) => { try { Window.DragMove(); } catch (InvalidOperationException) { } };
            Find<Button>("CloseButton").Click += (s, e) => { if (OnClose != null) OnClose(); else Window.Close(); };
            Window.Closed += (s, e) => Lemi.Stop();
        }

        T Find<T>(string name) where T : class
        {
            return (T)Window.FindName(name);
        }

        // A new step: Lemì's face, what it says, the step's name in the title bar; the
        // step's contents and buttons start empty.
        public void Page(LemiFace face, string text, string stepName)
        {
            Lemi.Face = face;
            say.Text = text;
            step.Text = stepName ?? "";
            body.Children.Clear();
            actions.Children.Clear();
        }

        public void Say(string text) { say.Text = text; }

        public CheckBox Switch(string label, bool on)
        {
            var box = new CheckBox { Style = (Style)Window.FindResource("Switch"), Content = label, IsChecked = on };
            body.Children.Add(box);
            return box;
        }

        public void Note(string text)
        {
            body.Children.Add(new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 8, 0, 0),
                Foreground = (System.Windows.Media.Brush)Window.FindResource("Muted"),
            });
        }

        public Line AddLine(string text)
        {
            var line = new Line(text);
            body.Children.Add(line.View);
            return line;
        }

        // style: "Action", "Primary" or "Danger"
        public Button Button(string label, string style, Action click)
        {
            var button = new Button { Content = label, Style = (Style)Window.FindResource(style) };
            button.Click += (s, e) => click();
            actions.Children.Add(button);
            return button;
        }

        // One thing being done: a mark, then its name. Waiting, under way, done or failed.
        public sealed class Line
        {
            public readonly FrameworkElement View;
            readonly TextBlock mark, text;

            public Line(string name)
            {
                mark = new TextBlock { FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), FontSize = 12, Width = 22, VerticalAlignment = VerticalAlignment.Center };
                text = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                row.Children.Add(mark);
                row.Children.Add(text);
                View = row;
                Waiting();
            }

            static SolidColorBrush Hex(string hex) { return new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)); }

            public void Waiting() { mark.Text = ""; mark.FontSize = 6; mark.Foreground = Hex("#4A5280"); text.Foreground = Hex("#7F87AD"); }
            public void Working() { mark.Text = ""; mark.FontSize = 11; mark.Foreground = Hex("#9AA6FF"); text.Foreground = Hex("#E6E9F5"); }
            public void Done() { mark.Text = ""; mark.FontSize = 12; mark.Foreground = Hex("#7FE0A8"); text.Foreground = Hex("#C3CBE6"); }
            public void Failed(string why)
            {
                mark.Text = ""; mark.FontSize = 12; mark.Foreground = Hex("#FFB070"); text.Foreground = Hex("#FFD2A8");
                if (!string.IsNullOrEmpty(why)) text.Text += ": " + why;
            }
        }
    }
}

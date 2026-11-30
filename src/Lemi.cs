// NOT UNDER THE MIT LICENSE that covers the rest of this repository. The Lemì character
// (its name, its look and its animations, as drawn here) is © 2026 ZioFester90, all
// rights reserved: see LEMI.md.
//
// Lemì, the little companion who signs our releases: a small square device with a leaf,
// drawn in vectors after its original front view (in that drawing's 512-unit coordinates)
// and moving as it always does: the pixel eyes blink every five seconds, six dots go
// round while it works, a pixel tick pulses when it's done, a "!" when it needs you, and
// the leaf sways. Two shells: the classic yellow one and a starry night one.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CosmosWallpaper
{
    public enum LemiFace { Idle, Working, Done, Attention }
    public enum LemiShell { Classic, Stellar }

    sealed class Lemi
    {
        // the drawing's part of the 512-unit canvas: the leaf's tip to the bumper's bottom
        const double Left = 40, Top = 20, Width = 432, Height = 470;
        static readonly Color Led = Color.FromRgb(0xFF, 0xC5, 0x15);
        static readonly Color LedGlow = Color.FromRgb(0xFF, 0x84, 0x00);

        public readonly FrameworkElement View;
        readonly Canvas eyes = new Canvas();
        readonly Canvas led = new Canvas();
        readonly Canvas stars = new Canvas();
        readonly ScaleTransform blink = new ScaleTransform(1, 1, 256, 290);
        readonly RotateTransform sway = new RotateTransform(0, 256, 96);
        readonly Rectangle bumper, bumperShade, bumperShine;
        readonly List<Tuple<Path, double>> sparkles = new List<Tuple<Path, double>>();
        readonly DispatcherTimer timer;
        readonly DateTime born = DateTime.Now;
        LemiFace face = LemiFace.Idle;
        DateTime faceSince = DateTime.Now;
        int shownFrame = -1;

        public Lemi(double width)
        {
            var art = new Canvas { Width = 512, Height = 512 };

            // the body
            bumper = Box(art, 63, 96, 386, 386, 43, null, null, 0);
            bumperShade = Box(art, 64, 97, 384, 384, 42, null, null, 2);
            bumperShine = Box(art, 68, 101, 376, 376, 39, null, null, 1.7);
            Box(art, 75, 108, 362, 362, 33, Gradient(.8, 1, "#86878A", 0, "#5D5F63", .5, "#4E5054", 1), null, 0);
            Box(art, 82, 115, 348, 348, 28, Solid("#111315"), null, 0);
            Box(art, 83.1, 116.1, 345.8, 345.8, 27, null, Solid("#090A0B"), 2.2);
            Box(art, 116, 185, 280, 211, 1.8, Solid("#202326"), Solid("#292C2F"), 1.2);
            Dot(art, 256, 430, 12.4, Solid("#111315"), Solid("#727478"), 2.4);
            Dot(art, 256, 430, 7.6, Solid("#363A3C"), null, 0);
            Dot(art, 256, 430, 4.6, Solid("#0C0F11"), null, 0);
            Dot(art, 254.5, 428.2, 1.2, Solid("#85878A", .66), null, 0);
            Dot(art, 162.1, 425.8, 3.3, Solid("#1A1D20"), Solid("#5E6164"), 1);
            Dot(art, 300.1, 430, 2.9, Solid("#55585B"), null, 0);
            Dot(art, 316.2, 430, 2.9, Solid("#414548"), null, 0);
            Dot(art, 349.9, 425.8, 3.3, Solid("#1A1D20"), Solid("#5E6164"), 1);

            // the stellar shell's stars, on the dark frame above the screen where there's
            // room for them to read even when Lemì is small
            art.Children.Add(stars);
            Sparkle(134, 149, 19, 0);
            Sparkle(379, 141, 15, 1.7);
            Sparkle(331, 168, 9, 3.1);
            Sparkle(184, 131, 7.5, 4.4);
            Sparkle(236, 160, 6, 2.3);
            Sparkle(287, 133, 7, 5.2);
            Sparkle(110, 444, 8, 0.8);
            Sparkle(402, 444, 8, 3.9);

            // the leaf, swaying from its stem
            var leaf = new Canvas { RenderTransform = sway };
            leaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M256 96 C256 84 258 73 271 63"),
                Stroke = Solid("#64833A"), StrokeThickness = 9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });
            leaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M269 66 C276 37 311 22 356 30 C341 57 314 78 270 69 Z"),
                Fill = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Hex("#9BAE4C"), 0), new GradientStop(Hex("#769537"), .57), new GradientStop(Hex("#55732E"), 1),
                }, new Point(.3, 0), new Point(.65, 1)),
                Stroke = Solid("#55752E"), StrokeThickness = 1,
            });
            leaf.Children.Add(new Path { Data = Geometry.Parse("M271 68 C303 55 333 47 356 30 C341 57 314 78 270 69 Z"), Fill = Solid("#526D2E", .25) });
            leaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M270 67 C301 55 331 46 353 32"),
                Stroke = Solid("#B0C16A"), StrokeThickness = 1.55, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });
            art.Children.Add(leaf);

            // the eyes: 3 x 7 amber pixels each, on a darker amber back
            foreach (double cx in new[] { 200.0, 312.0 })
            {
                Box(eyes, cx - 12.1, 260.7, 24.2, 59.2, 2.4, Solid("#B68120"), null, 0);
                foreach (double row in new[] { -29.3, -20.7, -12.1, -3.5, 5.1, 13.7, 22.3 })
                {
                    foreach (double col in new[] { -12.1, -3.7, 4.7 })
                    {
                        Box(eyes, cx + col, 290 + row, 7.4, 7.6, 1.35, Solid("#FFD04A"), null, 0);
                    }
                }
            }
            eyes.RenderTransform = blink;
            art.Children.Add(eyes);
            art.Children.Add(led);

            // only the drawing's own part shows, scaled to the width asked
            art.RenderTransform = new TranslateTransform(-Left, -Top);
            var frame = new Canvas { Width = Width, Height = Height, ClipToBounds = true };
            frame.Children.Add(art);
            View = new Viewbox { Child = frame, Width = width, Height = width * Height / Width, Stretch = Stretch.Uniform };
            RenderOptions.SetEdgeMode(frame, EdgeMode.Unspecified);

            Shell = LemiShell.Classic;
            timer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, (s, e) => Animate(), Dispatcher.CurrentDispatcher);
            timer.Start();
            Animate();
        }

        public LemiFace Face
        {
            get { return face; }
            set { face = value; faceSince = DateTime.Now; shownFrame = -1; Animate(); }
        }

        LemiShell shell;
        public LemiShell Shell
        {
            get { return shell; }
            set
            {
                shell = value;
                if (value == LemiShell.Stellar)
                {
                    bumper.Fill = Gradient(.75, 1, "#3B4BA6", 0, "#27317E", .58, "#151B4C", 1);
                    bumperShade.Stroke = Solid("#0B0F2E", .5);
                    bumperShine.Stroke = Solid("#8E9CFF", .5);
                    stars.Visibility = Visibility.Visible;
                }
                else
                {
                    bumper.Fill = Gradient(.75, 1, "#F6CE53", 0, "#E9B932", .58, "#CB971F", 1);
                    bumperShade.Stroke = Solid("#B9871F", .34);
                    bumperShine.Stroke = Solid("#FFE481", .52);
                    stars.Visibility = Visibility.Collapsed;
                }
            }
        }

        public void Stop() { timer.Stop(); }

        void Animate()
        {
            double t = (DateTime.Now - born).TotalSeconds;
            double since = (DateTime.Now - faceSince).TotalSeconds;
            bool working = face == LemiFace.Working;

            // the leaf: a slow sway, quicker while working
            sway.Angle = Math.Sin(t * (working ? 2.4 : 1.25)) * (working ? 2.3 : 1.4);

            // the eyes: shown at rest, a blink at the end of every five seconds
            eyes.Visibility = face == LemiFace.Idle ? Visibility.Visible : Visibility.Collapsed;
            double p = t % 5, open = 1;
            if (p >= 4.6 && p < 4.7) open = 1 - .83 * Ease((p - 4.6) / .1);
            else if (p >= 4.7 && p < 4.75) open = .17;
            else if (p >= 4.75 && p < 4.85) open = .17 + .83 * Ease((p - 4.75) / .1);
            blink.ScaleY = open;

            // the stars twinkle, each in its own time
            if (shell == LemiShell.Stellar)
            {
                foreach (var s in sparkles)
                {
                    double k = Math.Sin(t * 1.3 + s.Item2);
                    s.Item1.Opacity = .78 + .22 * k;
                    var scale = (ScaleTransform)s.Item1.RenderTransform;
                    scale.ScaleX = scale.ScaleY = .88 + .12 * k;
                }
            }

            // the LED pictures, redrawn only when their frame changes
            int frame = face == LemiFace.Idle ? 0 : working ? (int)(since / .16) % 6 : (int)(since / .55) % 2;
            if (frame == shownFrame) return;
            shownFrame = frame;
            led.Children.Clear();
            double glow = frame == 0 ? 1 : .7;
            switch (face)
            {
                case LemiFace.Working:
                    var points = new[] { new[] { 7, 1 }, new[] { 11, 3 }, new[] { 11, 7 }, new[] { 7, 9 }, new[] { 3, 7 }, new[] { 3, 3 } };
                    for (int d = 0; d < points.Length; d++)
                    {
                        double a = d == frame ? 1 : .2;
                        int x = points[d][0], y = points[d][1];
                        Pixel(x, y, a); Pixel(x + 1, y, a); Pixel(x, y + 1, a); Pixel(x + 1, y + 1, a);
                    }
                    break;
                case LemiFace.Done:
                    foreach (var q in new[] { new[] { 3, 6 }, new[] { 4, 7 }, new[] { 5, 8 }, new[] { 6, 9 }, new[] { 7, 8 }, new[] { 8, 7 }, new[] { 9, 6 }, new[] { 10, 5 }, new[] { 11, 4 }, new[] { 12, 3 } })
                    {
                        Pixel(q[0], q[1], glow); Pixel(q[0], q[1] - 1, glow);
                    }
                    break;
                case LemiFace.Attention:
                    for (int y = 1; y < 7; y++) { Pixel(7, y, glow); Pixel(8, y, glow); }
                    Pixel(7, 9, glow); Pixel(8, 9, glow);
                    break;
            }
        }

        static double Ease(double x) { return x < .5 ? 2 * x * x : 1 - 2 * (1 - x) * (1 - x); }

        // One LED of Lemì's 560 x 400 pixel grid, fitted to this display, with its glow.
        void Pixel(int x, int y, double intensity)
        {
            double left = 116 + (110 + 20 * x) * .5, top = 185 + (72 + 20 * y) * (211.0 / 400);
            Box(led, left - 2.5, top - 2.5, 13.5, 14, 3, Solid(LedGlow, .16 * intensity), null, 0);
            Box(led, left, top, 8.5, 9, 1.3, Solid(Led, intensity), null, 0);
        }

        void Sparkle(double cx, double cy, double r, double phase)
        {
            double c = r * .24;
            var path = new Path
            {
                Data = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "M0,{0} C{1},{2} {1},{2} {3},0 C{1},{1} {1},{1} 0,{3} C{2},{1} {2},{1} {0},0 C{2},{2} {2},{2} 0,{0} Z", -r, c, -c, r)),
                Fill = Solid("#FFD04A"),
                RenderTransform = new ScaleTransform(1, 1),
            };
            Canvas.SetLeft(path, cx);
            Canvas.SetTop(path, cy);
            stars.Children.Add(path);
            sparkles.Add(Tuple.Create(path, phase));
        }

        static Rectangle Box(Panel parent, double x, double y, double w, double h, double r, Brush fill, Brush stroke, double thickness)
        {
            var box = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill, Stroke = stroke, StrokeThickness = thickness };
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            parent.Children.Add(box);
            return box;
        }

        static void Dot(Panel parent, double cx, double cy, double r, Brush fill, Brush stroke, double thickness)
        {
            var dot = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = fill, Stroke = stroke, StrokeThickness = thickness };
            Canvas.SetLeft(dot, cx - r);
            Canvas.SetTop(dot, cy - r);
            parent.Children.Add(dot);
        }

        static Color Hex(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        static Brush Solid(string hex, double opacity = 1) { return Solid(Hex(hex), opacity); }
        static Brush Solid(Color color, double opacity) { return new SolidColorBrush(color) { Opacity = opacity }; }

        static Brush Gradient(double x2, double y2, string c0, double o0, string c1, double o1, string c2, double o2)
        {
            return new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Hex(c0), o0), new GradientStop(Hex(c1), o1), new GradientStop(Hex(c2), o2),
            }, new Point(0, 0), new Point(x2, y2));
        }
    }
}

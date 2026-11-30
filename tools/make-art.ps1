<#
Makes the project's pictures from the sky itself, with Microsoft Edge (no window):
  assets\app-icon.png, assets\app-icon-small.png   the icon (tools\icon.html)
  assets\banner.png                                the settings window's banner
  assets\preview.png                               an animated PNG of one 16:9 screen, the
                                                   colors going round, for the README
  assets\<name>.jpg (only with -Only hero)         the sky on the green screens of a desk photo

  powershell -ExecutionPolicy Bypass -File tools\make-art.ps1 [-Only icon|banner|preview] [-Reuse] [-Tolerance 3]
  powershell -ExecutionPolicy Bypass -File tools\make-art.ps1 -Only hero -Photo desk.png -Desk "0,0,1920,1080;1920,0,1920,1080" [-Name hero] [-At 4300]
#>
param([string]$Only = '', [switch]$Reuse, [int]$Tolerance = 3,
    [string]$Photo = '', [string]$Desk = '', [string]$Name = 'hero', [double]$At = 4300)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$assets = Join-Path $root 'assets'
$work = Join-Path ([System.IO.Path]::GetTempPath()) 'cosmos-art'
New-Item -ItemType Directory -Force $work | Out-Null
$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge not found' }
Add-Type -AssemblyName System.Drawing

# Edge with no window, a fresh profile of its own, nothing signed in and nothing going
# out to the network.
function Get-EdgeArguments([string]$profileDir) {
    return @('--headless=new', '--use-angle=d3d11', '--enable-gpu', '--allow-file-access-from-files',
        "--user-data-dir=`"$profileDir`"", '--no-first-run', '--no-default-browser-check', '--disable-sync',
        '--disable-background-networking', '--disable-component-update', '--disable-extensions',
        '--disable-features=msImplicitSignin,msEdgeSync', '--force-device-scale-factor=1')
}

# Runs Edge on a page; returns the page as it ends up. The page draws everything before
# it has loaded, so there is nothing to wait for (Edge's --virtual-time-budget even hangs
# on frames this big). Now and then headless Edge hangs all the same: then again.
function Get-Page([string]$url) {
    for ($try = 1; ; $try++) {
        $profileDir = Join-Path $work ('edge-' + [guid]::NewGuid().ToString('N'))
        $out = Join-Path $work 'page.html'
        $arguments = (Get-EdgeArguments $profileDir) + @('--window-size=800,600', '--dump-dom', "`"$url`"")
        $p = Start-Process -FilePath $edge -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput $out
        $done = $p.WaitForExit(30000)
        if (-not $done) {
            Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" | Where-Object { $_.CommandLine -like "*$profileDir*" } |
                ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
            Start-Sleep -Milliseconds 500
        }
        Remove-Item -LiteralPath $profileDir -Recurse -Force -ErrorAction SilentlyContinue
        if ($done) { return Get-Content -LiteralPath $out -Raw }
        if ($try -ge 4) { throw 'Edge hung four times' }
    }
}

# Frames of the live sky as PNG bytes: the monitors given as "x,y,w,h;..." (real pixels),
# drawn over the part of the desktop given by $window ("x,y,w,h"; all of it by default),
# from $at seconds on, $step seconds apart. A few frames an Edge at a time: headless Edge
# hangs when a page grows too big.
function Get-Frames([string]$monitors, [string]$window, [double]$at, [int]$frames = 1, [double]$step = 1) {
    $left = [double]::MaxValue; $top = [double]::MaxValue; $right = [double]::MinValue; $bottom = [double]::MinValue
    foreach ($box in $monitors.Split(';')) {
        $b = [double[]]$box.Split(',')
        $left = [Math]::Min($left, $b[0]); $top = [Math]::Min($top, $b[1])
        $right = [Math]::Max($right, $b[0] + $b[2]); $bottom = [Math]::Max($bottom, $b[1] + $b[3])
    }
    if (-not $window) { $window = "$left,$top,$($right - $left),$($bottom - $top)" }
    $win = [double[]]$window.Split(',')
    if ($win[2] * $win[3] -gt 2700000) { throw "a window of $($win[2])x$($win[3]) is too big for headless Edge" }
    $page = ([Uri](Join-Path $root 'sky\index.html')).AbsoluteUri
    $mons = [Uri]::EscapeDataString($monitors)
    $all = New-Object 'System.Collections.Generic.List[byte[]]'
    $batch = [Math]::Max(1, [Math]::Floor(4000000 / ($win[2] * $win[3])))
    for ($i = 0; $i -lt $frames; $i += $batch) {
        $count = [Math]::Min($batch, $frames - $i)
        $url = "$page`?n=1&demo=1&mons=$mons&vx=$left&vy=$top&vw=$($right - $left)&vh=$($bottom - $top)" +
            "&wx=$($win[0])&wy=$($win[1])&ww=$($win[2])&wh=$($win[3])&at=$($at + $i * $step)&t0=$at&frames=$count&step=$step"
        $html = Get-Page $url
        $found = [regex]::Matches($html, 'data:image/png;base64,([A-Za-z0-9+/=]+)')
        if ($found.Count -ne $count) { throw "Edge gave $($found.Count) of $count frames" }
        foreach ($m in $found) { $all.Add([Convert]::FromBase64String($m.Groups[1].Value)) }
    }
    return , $all
}

function Get-Image([byte[]]$png) {
    return [System.Drawing.Image]::FromStream((New-Object System.IO.MemoryStream (, $png)))
}

function Save-Png([System.Drawing.Image]$image, [string]$path) {
    $ms = New-Object System.IO.MemoryStream
    $image.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [System.IO.File]::WriteAllBytes($path, $ms.ToArray())
}

# A smaller copy, smoothly scaled.
function Get-Scaled([System.Drawing.Image]$image, [int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($image, 0, 0, $w, $h)
    $g.Dispose()
    return $bmp
}

# An animated PNG from same-size pictures. After the first frame, each frame keeps only
# the pixels that changed by more than $tolerance (out of 255) from what is on screen
# and leaves the rest clear, drawn over the one before: the dark sky costs next to nothing.
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
public static class Apng {
    static uint[] table;
    static uint Crc(byte[] data, int offset, int count, uint crc) {
        if (table == null) {
            table = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; table[n] = c; }
        }
        for (int i = 0; i < count; i++) crc = table[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
        return crc;
    }
    static void Big(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    static void Chunk(Stream s, string type, byte[] data) {
        var t = Encoding.ASCII.GetBytes(type);
        Big(s, (uint)data.Length);
        s.Write(t, 0, 4);
        s.Write(data, 0, data.Length);
        uint crc = Crc(t, 0, 4, 0xFFFFFFFFu);
        crc = Crc(data, 0, data.Length, crc);
        Big(s, crc ^ 0xFFFFFFFFu);
    }
    static byte[] U32(uint v) { return new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }
    static byte[] U16(ushort v) { return new[] { (byte)(v >> 8), (byte)v }; }

    // A picture's pixels as RGBA rows.
    static byte[] Rgba(Bitmap b) {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bgra = new byte[b.Width * b.Height * 4];
        for (int y = 0; y < b.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bgra, y * b.Width * 4, b.Width * 4);
        b.UnlockBits(data);
        for (int i = 0; i < bgra.Length; i += 4) { byte t = bgra[i]; bgra[i] = bgra[i + 2]; bgra[i + 2] = t; }
        return bgra;
    }

    static int Paeth(int a, int b, int c) {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    // The image data: each row filtered the way that leaves the smallest numbers, then
    // deflated in a zlib wrapper.
    static byte[] Compress(byte[] rgba, int w, int h) {
        int row = w * 4;
        var raw = new MemoryStream();
        var prev = new byte[row];
        var cur = new byte[row];
        var best = new byte[row];
        var trial = new byte[row];
        for (int y = 0; y < h; y++) {
            Array.Copy(rgba, y * row, cur, 0, row);
            long bestSum = long.MaxValue; int bestType = 0;
            for (int type = 0; type < 5; type++) {
                long sum = 0;
                for (int i = 0; i < row; i++) {
                    int a = i >= 4 ? cur[i - 4] : 0, b = prev[i], c = i >= 4 ? prev[i - 4] : 0;
                    int pred = type == 0 ? 0 : type == 1 ? a : type == 2 ? b : type == 3 ? (a + b) >> 1 : Paeth(a, b, c);
                    byte v = (byte)(cur[i] - pred);
                    trial[i] = v;
                    sum += v < 128 ? v : 256 - v;
                }
                if (sum < bestSum) { bestSum = sum; bestType = type; Array.Copy(trial, best, row); }
            }
            raw.WriteByte((byte)bestType);
            raw.Write(best, 0, row);
            var t = prev; prev = cur; cur = t;
        }
        var bytes = raw.ToArray();
        var z = new MemoryStream();
        z.WriteByte(0x78); z.WriteByte(0xDA);
        using (var d = new DeflateStream(z, CompressionLevel.Optimal, true)) d.Write(bytes, 0, bytes.Length);
        uint s1 = 1, s2 = 0;
        foreach (byte x in bytes) { s1 = (s1 + x) % 65521; s2 = (s2 + s1) % 65521; }
        Big(z, (s2 << 16) | s1);
        return z.ToArray();
    }

    // delay: numerator/denominator seconds a frame
    public static byte[] Make(List<Bitmap> frames, int tolerance, ushort delayNum, ushort delayDen) {
        int w = frames[0].Width, h = frames[0].Height;
        var s = new MemoryStream();
        s.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        var ihdr = new MemoryStream();
        ihdr.Write(U32((uint)w), 0, 4); ihdr.Write(U32((uint)h), 0, 4);
        ihdr.WriteByte(8); ihdr.WriteByte(6); ihdr.WriteByte(0); ihdr.WriteByte(0); ihdr.WriteByte(0);
        Chunk(s, "IHDR", ihdr.ToArray());
        var actl = new MemoryStream(); actl.Write(U32((uint)frames.Count), 0, 4); actl.Write(U32(0), 0, 4);
        Chunk(s, "acTL", actl.ToArray());
        byte[] shown = null;
        uint seq = 0;
        for (int f = 0; f < frames.Count; f++) {
            var px = Rgba(frames[f]);
            byte[] data;
            if (shown == null) {
                for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                data = px;
                shown = (byte[])px.Clone();
            } else {
                data = new byte[px.Length];
                for (int i = 0; i < px.Length; i += 4) {
                    int d = Math.Max(Math.Abs(px[i] - shown[i]), Math.Max(Math.Abs(px[i + 1] - shown[i + 1]), Math.Abs(px[i + 2] - shown[i + 2])));
                    if (d <= tolerance) continue;
                    data[i] = shown[i] = px[i];
                    data[i + 1] = shown[i + 1] = px[i + 1];
                    data[i + 2] = shown[i + 2] = px[i + 2];
                    data[i + 3] = 255;
                }
            }
            var fc = new MemoryStream();
            fc.Write(U32(seq++), 0, 4); fc.Write(U32((uint)w), 0, 4); fc.Write(U32((uint)h), 0, 4);
            fc.Write(U32(0), 0, 4); fc.Write(U32(0), 0, 4);
            fc.Write(U16(delayNum), 0, 2); fc.Write(U16(delayDen), 0, 2);
            fc.WriteByte(0);                      // dispose: leave it
            fc.WriteByte((byte)(f == 0 ? 0 : 1)); // blend: the first as is, the rest over it
            Chunk(s, "fcTL", fc.ToArray());
            var z = Compress(data, w, h);
            if (f == 0) Chunk(s, "IDAT", z);
            else {
                var fd = new byte[z.Length + 4];
                Array.Copy(U32(seq++), 0, fd, 0, 4);
                Array.Copy(z, 0, fd, 4, z.Length);
                Chunk(s, "fdAT", fd);
            }
        }
        Chunk(s, "IEND", new byte[0]);
        return s.ToArray();
    }
}
'@

if (-not $Only -or $Only -eq 'icon') {
    $html = ([Uri](Join-Path $root 'tools\icon.html')).AbsoluteUri
    foreach ($v in 'large', 'small') {
        $shot = Join-Path $work "icon-$v.png"
        $profileDir = Join-Path $work ('edge-' + [guid]::NewGuid().ToString('N'))
        $p = Start-Process -FilePath $edge -WindowStyle Hidden -PassThru -ArgumentList ((Get-EdgeArguments $profileDir) + @('--hide-scrollbars',
            '--default-background-color=00000000', '--window-size=1024,1024', '--virtual-time-budget=1500', "--screenshot=`"$shot`"", "`"$html`?v=$v`""))
        [void]$p.WaitForExit(60000)
        Remove-Item -LiteralPath $profileDir -Recurse -Force -ErrorAction SilentlyContinue
        $name = if ($v -eq 'large') { 'app-icon.png' } else { 'app-icon-small.png' }
        Copy-Item $shot (Join-Path $assets $name) -Force
    }
    'icon: assets\app-icon.png, assets\app-icon-small.png'
}

# Draws $top over $image, $amount of it (0 to 1).
function Add-Over([System.Drawing.Image]$image, [System.Drawing.Image]$top, [double]$amount) {
    $matrix = New-Object System.Drawing.Imaging.ColorMatrix
    $matrix.Matrix33 = [single]$amount
    $attributes = New-Object System.Drawing.Imaging.ImageAttributes
    $attributes.SetColorMatrix($matrix)
    $g = [System.Drawing.Graphics]::FromImage($image)
    $g.DrawImage($top, (New-Object System.Drawing.Rectangle 0, 0, $image.Width, $image.Height), 0, 0, $top.Width, $top.Height,
        [System.Drawing.GraphicsUnit]::Pixel, $attributes)
    $g.Dispose()
}

if (-not $Only -or $Only -eq 'banner') {
    # a blue moment of the sky, a little bigger than the banner and scaled down to it
    $frame = Get-Image (Get-Frames '0,0,1600,475' '' 4300)[0]
    $small = Get-Scaled $frame 1280 380
    Save-Png $small (Join-Path $assets 'banner.png')
    $frame.Dispose(); $small.Dispose()
    'banner: assets\banner.png'
}

if (-not $Only -or $Only -eq 'preview') {
    # One 16:9 screen, the colors' whole round (70 s) in 30 frames each shown a fifth of
    # a second: about twelve times as fast as on the desktop. The gas and the stars don't come
    # back to where they started, so the last frames fade into the ones just before the
    # first, and the loop has no jump. The frames stay in the work folder: -Reuse makes
    # the animation again from them, without drawing them again.
    $cycle = 70; $count = 30; $fade = 7; $at = 2000; $w = 576; $h = 324
    $step = $cycle / $count
    $keep = Join-Path $work 'preview'
    if (-not $Reuse -or -not (Test-Path (Join-Path $keep "$($count - 1).png"))) {
        New-Item -ItemType Directory -Force $keep | Out-Null
        $before = Get-Frames '0,0,1920,1080' '' ($at - $fade * $step) $fade $step
        $frames = Get-Frames '0,0,1920,1080' '' $at $count $step
        for ($i = 0; $i -lt $count; $i++) {
            $image = Get-Image $frames[$i]
            $small = Get-Scaled $image $w $h
            $j = $i - ($count - $fade)
            if ($j -ge 0) {
                $other = Get-Image $before[$j]
                $otherSmall = Get-Scaled $other $w $h
                Add-Over $small $otherSmall (($j + 1) / ($fade + 1))
                $other.Dispose(); $otherSmall.Dispose()
            }
            Save-Png $small (Join-Path $keep "$i.png")
            $image.Dispose(); $small.Dispose()
        }
    }
    $bitmaps = New-Object 'System.Collections.Generic.List[System.Drawing.Bitmap]'
    for ($i = 0; $i -lt $count; $i++) { $bitmaps.Add((New-Object System.Drawing.Bitmap (Join-Path $keep "$i.png"))) }
    [System.IO.File]::WriteAllBytes((Join-Path $assets 'preview.png'), [Apng]::Make($bitmaps, $Tolerance, 1, 5))
    foreach ($b in $bitmaps) { $b.Dispose() }
    "preview: assets\preview.png ($([Math]::Round((Get-Item (Join-Path $assets 'preview.png')).Length / 1MB, 1)) MB, $count frames)"
}

# The sky on a photo of a desk: every screen in the photo painted pure chroma-key green
# (#00FF00) gets the live sky of the monitor it stands for. -Desk gives the monitors as
# "x,y,w,h;..." (real pixels, as Windows places them); each green screen is matched to the
# monitor in the same place. The sky follows each screen column by column, so a curved
# or turned screen gets it too; its edges blend into the bezel.
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class Hero {
    static int[] Pixels(Bitmap b) {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height];
        for (int y = 0; y < b.Height; y++) Marshal.Copy(d.Scan0 + y * d.Stride, px, y * b.Width, b.Width);
        b.UnlockBits(d);
        return px;
    }
    static Bitmap FromPixels(int[] px, int w, int h) {
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, d.Scan0 + y * d.Stride, w);
        b.UnlockBits(d);
        return b;
    }
    // how green a pixel is beyond its red and blue
    static int Green(int c) { int r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255; return g - Math.Max(r, b); }

    class Screen { public int Left, Right, Top, Bottom, Area; public int[] Tops, Bottoms; public double Cx, Cy; }

    public static string Report = "";

    public static Bitmap Composite(Bitmap photo, List<Bitmap> skies, List<RectangleF> monitors) {
        int w = photo.Width, h = photo.Height;
        var px = Pixels(photo);
        var label = new int[w * h];
        for (int i = 0; i < label.Length; i++) label[i] = -1;
        // the screens: pieces of solid green, the small ones left out
        var screens = new List<Screen>();
        var stack = new Stack<int>();
        for (int start = 0; start < px.Length; start++) {
            if (label[start] != -1 || Green(px[start]) < 110) continue;
            var s = new Screen { Left = w, Right = -1, Top = h, Bottom = -1 };
            int id = screens.Count;
            label[start] = id; stack.Push(start);
            long sx = 0, sy = 0;
            while (stack.Count > 0) {
                int p = stack.Pop(), x = p % w, y = p / w;
                s.Area++; sx += x; sy += y;
                s.Left = Math.Min(s.Left, x); s.Right = Math.Max(s.Right, x); s.Top = Math.Min(s.Top, y); s.Bottom = Math.Max(s.Bottom, y);
                if (x > 0 && label[p - 1] == -1 && Green(px[p - 1]) >= 110) { label[p - 1] = id; stack.Push(p - 1); }
                if (x < w - 1 && label[p + 1] == -1 && Green(px[p + 1]) >= 110) { label[p + 1] = id; stack.Push(p + 1); }
                if (y > 0 && label[p - w] == -1 && Green(px[p - w]) >= 110) { label[p - w] = id; stack.Push(p - w); }
                if (y < h - 1 && label[p + w] == -1 && Green(px[p + w]) >= 110) { label[p + w] = id; stack.Push(p + w); }
            }
            s.Cx = (double)sx / s.Area; s.Cy = (double)sy / s.Area;
            screens.Add(s);
        }
        var kept = new List<int>();
        for (int i = 0; i < screens.Count; i++) if (screens[i].Area > w * h / 200) kept.Add(i);
        if (kept.Count != monitors.Count) throw new Exception("found " + kept.Count + " green screens in the photo, for " + monitors.Count + " monitors");
        // each screen's top and bottom, column by column
        foreach (int k in kept) {
            var s = screens[k];
            int n = s.Right - s.Left + 1;
            s.Tops = new int[n]; s.Bottoms = new int[n];
            for (int i = 0; i < n; i++) {
                int x = s.Left + i, top = -1, bottom = -1;
                for (int y = s.Top; y <= s.Bottom; y++) if (label[y * w + x] == k) { if (top < 0) top = y; bottom = y; }
                s.Tops[i] = top; s.Bottoms[i] = bottom;
            }
            // columns with too little green (at the ends) borrow from their neighbours
            for (int i = 0; i < n; i++) if (s.Tops[i] < 0 || s.Bottoms[i] - s.Tops[i] < (s.Bottom - s.Top) / 2) s.Tops[i] = -1;
            int firstGood = Array.FindIndex(s.Tops, t => t >= 0);
            if (firstGood < 0) throw new Exception("a green screen with no clear columns");
            for (int i = 0; i < firstGood; i++) { s.Tops[i] = s.Tops[firstGood]; s.Bottoms[i] = s.Bottoms[firstGood]; }
            for (int i = 1; i < n; i++) if (s.Tops[i] < 0) { s.Tops[i] = s.Tops[i - 1]; s.Bottoms[i] = s.Bottoms[i - 1]; }
        }
        // which monitor each screen is: the one in the same place across the desk
        double mx0 = double.MaxValue, my0 = double.MaxValue, mx1 = double.MinValue, my1 = double.MinValue;
        foreach (var m in monitors) { mx0 = Math.Min(mx0, m.X + m.Width / 2); mx1 = Math.Max(mx1, m.X + m.Width / 2); my0 = Math.Min(my0, m.Y + m.Height / 2); my1 = Math.Max(my1, m.Y + m.Height / 2); }
        double sx0 = double.MaxValue, sy0 = double.MaxValue, sx1 = double.MinValue, sy1 = double.MinValue;
        foreach (int k in kept) { sx0 = Math.Min(sx0, screens[k].Cx); sx1 = Math.Max(sx1, screens[k].Cx); sy0 = Math.Min(sy0, screens[k].Cy); sy1 = Math.Max(sy1, screens[k].Cy); }
        var monitorOf = new Dictionary<int, int>();
        var taken = new HashSet<int>();
        foreach (int k in kept) {
            double u = sx1 > sx0 ? (screens[k].Cx - sx0) / (sx1 - sx0) : .5, v = sy1 > sy0 ? (screens[k].Cy - sy0) / (sy1 - sy0) : .5;
            int best = -1; double bestD = double.MaxValue;
            for (int m = 0; m < monitors.Count; m++) {
                if (taken.Contains(m)) continue;
                var r = monitors[m];
                double mu = mx1 > mx0 ? (r.X + r.Width / 2 - mx0) / (mx1 - mx0) : .5, mv = my1 > my0 ? (r.Y + r.Height / 2 - my0) / (my1 - my0) : .5;
                double d = (mu - u) * (mu - u) + (mv - v) * (mv - v);
                if (d < bestD) { bestD = d; best = m; }
            }
            taken.Add(best); monitorOf[k] = best;
        }
        // the edges: pixels near a screen take its label, so the green fringe is covered too
        for (int pass = 0; pass < 3; pass++) {
            var next = (int[])label.Clone();
            for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++) {
                int p = y * w + x;
                if (label[p] >= 0 && monitorOf.ContainsKey(label[p])) continue;
                int[] around = { p - 1, p + 1, p - w, p + w };
                foreach (int q in around) if (label[q] >= 0 && monitorOf.ContainsKey(label[q])) { next[p] = label[q]; break; }
            }
            label = next;
        }
        // each monitor's sky at the size its screen has in the photo
        var sized = new Dictionary<int, int[]>();
        var sizes = new Dictionary<int, Size>();
        foreach (int k in kept) {
            var s = screens[k];
            int sw = s.Right - s.Left + 1, sh = s.Bottom - s.Top + 1;
            using (var b = new Bitmap(sw, sh, PixelFormat.Format32bppArgb)) {
                using (var g = Graphics.FromImage(b)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(skies[monitorOf[k]], 0, 0, sw, sh);
                }
                sized[k] = Pixels(b);
                sizes[k] = new Size(sw, sh);
            }
            Report += "screen at " + s.Left + "," + s.Top + " " + sw + "x" + sh + " = monitor " + (monitorOf[k] + 1) + "\n";
        }
        var output = (int[])px.Clone();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
            int p = y * w + x, k = label[p];
            if (k < 0 || !monitorOf.ContainsKey(k)) continue;
            int c = px[p];
            double a = Math.Max(0, Math.Min(1, (Green(c) - 25) / 120.0));
            if (a <= 0) continue;
            var s = screens[k];
            int col = Math.Max(0, Math.Min(s.Right - s.Left, x - s.Left));
            double top = s.Tops[col], bottom = s.Bottoms[col];
            double u = (double)(x - s.Left) / Math.Max(1, s.Right - s.Left);
            double v = (y - top) / Math.Max(1, bottom - top);
            var size = sizes[k];
            double fx = Math.Max(0, Math.Min(size.Width - 1.001, u * (size.Width - 1)));
            double fy = Math.Max(0, Math.Min(size.Height - 1.001, v * (size.Height - 1)));
            int ix = (int)fx, iy = (int)fy; double tx = fx - ix, ty = fy - iy;
            var sky = sized[k];
            int c00 = sky[iy * size.Width + ix], c10 = sky[iy * size.Width + ix + 1], c01 = sky[(iy + 1) * size.Width + ix], c11 = sky[(iy + 1) * size.Width + ix + 1];
            // the photo without its green: green no higher than red or blue
            int pr = (c >> 16) & 255, pg = (c >> 8) & 255, pb = c & 255;
            pg = Math.Min(pg, Math.Max(pr, pb));
            int rgb = 0;
            for (int shift = 0; shift <= 16; shift += 8) {
                double upper = ((c00 >> shift) & 255) * (1 - tx) + ((c10 >> shift) & 255) * tx;
                double lower = ((c01 >> shift) & 255) * (1 - tx) + ((c11 >> shift) & 255) * tx;
                double skyV = upper * (1 - ty) + lower * ty;
                double photoV = shift == 16 ? pr : shift == 8 ? pg : pb;
                int value = (int)Math.Round(skyV * a + photoV * (1 - a));
                rgb |= Math.Max(0, Math.Min(255, value)) << shift;
            }
            output[p] = unchecked((int)0xFF000000) | rgb;
        }
        return FromPixels(output, w, h);
    }
}
'@

# The whole sky of each monitor, drawn a piece at a time (headless Edge only draws so much
# at once).
function Get-MonitorSkies([string]$monitors, [double]$at) {
    $skies = New-Object 'System.Collections.Generic.List[System.Drawing.Bitmap]'
    foreach ($box in $monitors.Split(';')) {
        $b = [int[]]$box.Split(',')
        $strips = [Math]::Ceiling($b[2] * $b[3] / 2500000)
        $sky = New-Object System.Drawing.Bitmap $b[2], $b[3]
        $g = [System.Drawing.Graphics]::FromImage($sky)
        for ($i = 0; $i -lt $strips; $i++) {
            $x0 = [int][Math]::Floor($b[2] * $i / $strips); $x1 = [int][Math]::Floor($b[2] * ($i + 1) / $strips)
            $piece = Get-Image (Get-Frames $monitors "$($b[0] + $x0),$($b[1]),$($x1 - $x0),$($b[3])" $at)[0]
            $g.DrawImageUnscaled($piece, $x0, 0)
            $piece.Dispose()
        }
        $g.Dispose()
        $skies.Add($sky)
    }
    return , $skies
}

if ($Only -eq 'hero') {
    if (-not $Photo -or -not $Desk) { throw 'hero needs -Photo <desk photo> and -Desk "x,y,w,h;..."' }
    $skies = Get-MonitorSkies $Desk $At
    $rects = New-Object 'System.Collections.Generic.List[System.Drawing.RectangleF]'
    foreach ($box in $Desk.Split(';')) { $b = [float[]]$box.Split(','); $rects.Add((New-Object System.Drawing.RectangleF $b[0], $b[1], $b[2], $b[3])) }
    $photoImage = New-Object System.Drawing.Bitmap (Resolve-Path $Photo).Path
    $result = [Hero]::Composite($photoImage, $skies, $rects)
    [Hero]::Report.TrimEnd()
    # a JPEG: it is a photo, and a fraction of a PNG's size
    $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
    $quality = New-Object System.Drawing.Imaging.EncoderParameters 1
    $quality.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), ([long]92)
    $target = Join-Path $assets "$Name.jpg"
    $result.Save($target, $codec, $quality)
    $photoImage.Dispose(); $result.Dispose(); foreach ($s in $skies) { $s.Dispose() }
    "hero: assets\$Name.jpg ($([int]((Get-Item $target).Length / 1KB)) KB)"
}

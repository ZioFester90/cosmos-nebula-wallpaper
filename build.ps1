<#
Builds Cosmos Wallpaper with nothing but Windows: the C# compiler that comes with the
.NET Framework 4.8. Makes out\CosmosWallpaper\ (the app and its sky) and, for a release,
out\CosmosWallpaper-<version>.zip with its .sha256 beside it.

  powershell -ExecutionPolicy Bypass -File build.ps1
#>
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'out'
$app = Join-Path $out 'CosmosWallpaper'

$version = [regex]::Match((Get-Content (Join-Path $root 'src\Program.cs') -Raw), 'AssemblyVersion\("([\d.]+)"\)').Groups[1].Value
if (-not $version) { throw 'no AssemblyVersion in src\Program.cs' }

# The icon: several sizes in one .ico, each a PNG. Small sizes from the tighter drawing
# with the stronger star (assets\app-icon-small.png), large ones from the one with a
# shadow (assets\app-icon.png); both made by tools\make-art.ps1.
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $root 'assets\cosmos.ico'
$large = [System.Drawing.Image]::FromFile((Join-Path $root 'assets\app-icon.png'))
$small = [System.Drawing.Image]::FromFile((Join-Path $root 'assets\app-icon-small.png'))
$images = foreach ($size in 16, 20, 24, 32, 40, 48, 64, 128, 256) {
    $src = if ($size -le 48) { $small } else { $large }
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , @($size, $ms.ToArray())
}
$large.Dispose()
$small.Dispose()
$stream = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $stream
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $s = if ($img[0] -ge 256) { 0 } else { $img[0] }
    $w.Write([byte]$s); $w.Write([byte]$s); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$img[1].Length); $w.Write([uint32]$offset)
    $offset += $img[1].Length
}
foreach ($img in $images) { $w.Write([byte[]]$img[1]) }
$w.Flush()
[System.IO.File]::WriteAllBytes($ico, $stream.ToArray())

# The app.
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw ".NET Framework 4.8's compiler not found at $csc" }
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
New-Item -ItemType Directory -Force $app | Out-Null
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$references = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll',
    'System.Management.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'Microsoft.CSharp.dll',
    'System.Xaml.dll', 'WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll', 'WindowsFormsIntegration.dll'
$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
# the windows' looks go inside the exe, each as CosmosWallpaper.<name>.xaml
$xaml = Get-ChildItem (Join-Path $root 'src') -Filter *.xaml | ForEach-Object { "/resource:$($_.FullName),CosmosWallpaper.$($_.Name)" }
& $csc /nologo /target:winexe /optimize+ /platform:anycpu "/out:$(Join-Path $app 'CosmosWallpaper.exe')" "/win32icon:$ico" `
    "/lib:$wpf" ($references | ForEach-Object { "/reference:$_" }) $xaml $sources
if ($LASTEXITCODE -ne 0) { throw 'the app did not compile' }

# The sky, beside it, with the pictures the settings window shows.
Copy-Item (Join-Path $root 'sky') (Join-Path $app 'sky') -Recurse
Copy-Item (Join-Path $root 'assets\app-icon.png') (Join-Path $app 'sky\app-icon.png')
$banner = Join-Path $root 'assets\banner.png'
if (Test-Path $banner) { Copy-Item $banner (Join-Path $app 'sky\banner.png') }

# The release: a zip and its SHA-256, the pair the app's updater looks for.
$zip = Join-Path $out "CosmosWallpaper-$version.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
Set-Content -Path "$zip.sha256" -Value "$hash  $(Split-Path $zip -Leaf)" -Encoding ASCII
"Built Cosmos Wallpaper $version"
"  app:     $app"
"  release: $zip"
"  sha256:  $hash"

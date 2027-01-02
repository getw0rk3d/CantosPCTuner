# Builds bin\CantosPCTuner.exe with the C# compiler that ships with Windows (.NET Framework 4.8). Nothing to install.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
# One program for Intel, AMD and Snapdragon (ARM64): 'anycpu' runs in the PC's own way on each (app.manifest says so to Windows 11 on ARM).
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\FrameworkArm64\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }
$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icon)) { & (Join-Path $root 'tools\make-icon.ps1') -Path $icon }
$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$csArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/warn:3',
    "/out:$out\CantosPCTuner.exe", "/win32manifest:$root\app.manifest", "/win32icon:$icon", "/resource:$root\assets\makers.bin,makers", "/resource:$root\assets\parts.json,parts", "/resource:$root\assets\games.json,games",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Management.dll',
    "/lib:$(Join-Path (Split-Path $csc) 'WPF')", '/r:PresentationCore.dll', '/r:WindowsBase.dll', '/r:System.Xaml.dll',   # Windows' own picture reader (Similar photos)
    '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:System.Web.Extensions.dll') + $src
& $csc $csArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out\CantosPCTuner.exe"

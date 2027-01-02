# Writes the three files that list a released version on winget (https://github.com/microsoft/winget-pkgs), and checks them.
#   .\tools\make-winget.ps1                 for the version in src\Program.cs and the zip in dist (the one that was published)
#   .\tools\make-winget.ps1 -Zip <file>     for another zip
# They land in dist\winget\manifests\g\getw0rk3d\CantosPCTuner\<version>. Nothing is sent: listing it is a pull request that a person makes.
param([string]$Zip = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$ver = [regex]::Match((Get-Content (Join-Path $root 'src\Program.cs') -Raw), 'AssemblyVersion\("(\d+\.\d+\.\d+)').Groups[1].Value
if (-not $ver) { throw 'Version not found in src\Program.cs' }
if (-not $Zip) { $Zip = Join-Path $root 'dist\CantosPCTuner.zip' }
$hash = (Get-FileHash $Zip -Algorithm SHA256).Hash

$id = 'getw0rk3d.CantosPCTuner'; $repo = 'https://github.com/getw0rk3d/CantosPCTuner'; $schema = '1.28.0'
$dir = Join-Path $root "dist\winget\manifests\g\getw0rk3d\CantosPCTuner\$ver"
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
New-Item -ItemType Directory -Force $dir | Out-Null
function Save-Manifest($name, $kind, $text) {
    $t = "# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$kind.$schema.schema.json`n`nPackageIdentifier: $id`nPackageVersion: $ver`n$text`nManifestType: $kind`nManifestVersion: $schema`n"
    [IO.File]::WriteAllText((Join-Path $dir $name), ($t -replace "`r", ''))
}

Save-Manifest "$id.yaml" 'version' 'DefaultLocale: en-US'

Save-Manifest "$id.installer.yaml" 'installer' @"
MinimumOSVersion: 10.0.17763.0
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: Cantos PC Tuner\CantosPCTuner.exe
  PortableCommandAlias: cantospctuner
UpgradeBehavior: install
ReleaseDate: $(Get-Date -Format yyyy-MM-dd)
Installers:
- Architecture: x64
  InstallerUrl: $repo/releases/download/v$ver/CantosPCTuner.zip
  InstallerSha256: $hash
- Architecture: arm64
  InstallerUrl: $repo/releases/download/v$ver/CantosPCTuner.zip
  InstallerSha256: $hash
"@

Save-Manifest "$id.locale.en-US.yaml" 'defaultLocale' @"
PackageLocale: en-US
Publisher: getw0rk3d
PublisherUrl: https://github.com/getw0rk3d
PublisherSupportUrl: $repo/issues
PrivacyUrl: $repo#privacy
PackageName: Cantos PC Tuner
PackageUrl: $repo
License: MIT
LicenseUrl: $repo/blob/main/LICENSE
Copyright: Copyright (c) 2026 getw0rk3d
ShortDescription: Cleaner, uninstaller, driver checker, Windows tidy-up and repair kit in one small program.
Description: |-
  Cleans junk, uninstalls programs with what they leave behind, checks drivers and updates, turns off start-up apps and Windows' ads,
  repairs Windows, and tests the internet, the screen, the sound, a controller, the graphics card and more. It asks before it changes
  anything, and History undoes it. English and Spanish. No account, no ads, no telemetry.
Tags:
- cleaner
- drivers
- maintenance
- pc-health
- repair
- startup
- uninstaller
- windows
ReleaseNotesUrl: $repo/releases/tag/v$ver
"@

"Wrote $dir"
if (Get-Command winget -ErrorAction SilentlyContinue) { winget validate --manifest $dir --disable-interactivity }

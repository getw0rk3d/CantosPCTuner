# Builds Cantos PC Tuner and packs dist\CantosPCTuner.zip: the program, the README, the LICENSE and an empty Offline folder.
#   .\release.ps1            build + zip only
#   .\release.ps1 -Publish   also publish the zip as a GitHub release (tag v<version>) on $Repo.
#                            The token comes from the git credential manager and is never printed or stored.
param([switch]$Publish, [string]$Repo = 'getw0rk3d/CantosPCTuner', [string]$Notes = '')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
& (Join-Path $root 'build.ps1')

$ver = [regex]::Match((Get-Content (Join-Path $root 'src\Program.cs') -Raw), 'AssemblyVersion\("(\d+\.\d+\.\d+)').Groups[1].Value
if (-not $ver) { throw 'Version not found in src\Program.cs' }

$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'Cantos PC Tuner'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'Offline\Runtimes'), (Join-Path $stage 'Offline\Drivers'), (Join-Path $stage 'Offline\NetFx3') | Out-Null
Copy-Item (Join-Path $root 'bin\CantosPCTuner.exe') $stage
Copy-Item (Join-Path $root 'README.md') $stage
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $stage 'LICENSE.txt')
Copy-Item (Join-Path $root 'assets\Offline-README.txt') (Join-Path $stage 'Offline\README.txt')

$zip = Join-Path $dist 'CantosPCTuner.zip'
Compress-Archive -Path $stage -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"Packed $zip  (v$ver, $([math]::Round((Get-Item $zip).Length / 1KB)) KB)"
"SHA256 $hash"

if (-not $Publish) { return }

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$env:GCM_INTERACTIVE = 'never'
# The query goes through a file: Windows PowerShell can add a byte-order mark when piping to git, and git then refuses it.
$q = [IO.Path]::GetTempFileName()
[IO.File]::WriteAllText($q, "protocol=https`nhost=github.com`n`n")
$cred = cmd /c "git credential fill < `"$q`" 2>nul"
Remove-Item $q
$token = (($cred | Where-Object { $_ -like 'password=*' }) -replace '^password=', '')
if (-not $token) { throw 'No GitHub token from the git credential manager. Sign in to GitHub with git once (for example git push), then try again.' }
$h = @{ Authorization = "token $token"; Accept = 'application/vnd.github+json'; 'User-Agent' = 'CantosPCTuner-release' }

if (-not $Notes) {
    $Notes = @"
**What's new in $ver**
- Fixed: in the dark theme, the text on switched-off buttons, in search boxes, tick boxes and drop-downs was black on dark. All of it can be read now, in every window
- New in Settings, Look: black, midnight, forest and plum shades for the dark theme, paper and mist for the light one, and seven colors for the buttons
- New "Game boost" on the Gaming page: closes the apps you choose while you play and opens them again after, with a button or by itself when a game starts. Off until you turn it on
- Mini view shows the FPS of the game in front when the program runs as administrator. Nothing is put into the game
- New "Internet speed" on the Repair page: how fast your internet is, down and up, and whether it stays quick when the line is busy
- New "Wi-Fi around me": every Wi-Fi network in range, how strong yours is, and which channel is the quietest for your router
- New "Ping to game servers": which region of a game answers fastest, from 18 places
- New "Controller test", with a check for stick drift
- New "Webcam test": what your camera sees, before a call, and what's wrong when it doesn't work
- New "Graphics card test": how fast the card is, and whether it stays cool and makes no mistakes when it works hard
- New "Monitor motion test": shadows behind moving things, stutter, and whether the screen runs at its full speed
- New "Similar photos": finds photos that look alike, also in another size or format, and keeps the best of each group
- New "Sort my Downloads": puts loose files into folders by type, and one click puts them back
- New "Older versions of a file": gets an earlier copy from your backup when you saved over something
- New "Delete for good": writes over files so nobody can bring them back, and over what was deleted earlier from a drive
- New "Get this PC ready to sell": the steps in the right order, from the backup to the reset
- New in Settings: an icon by the clock with a small menu, and notifications for a new device in your home network and for a drive that's almost full. All off until you turn them on
- New "Before and after" on the History page: compares two scans, so you see what cleaning and tidying did
- "Who's on my network" says who made each device
- The Repair page is sorted into groups, and its results open in a panel of their own
- Everything new is in Spanish too

**Download CantosPCTuner.zip below**, unzip it anywhere (or onto a flash drive) and run ``CantosPCTuner.exe``. There's nothing to install. Needs Windows 10/11, 64-bit. If you have 1.1.0 or newer, the Update button at the bottom left installs this one.

- Full automatic scan: junk, app updates, Windows Update, drivers, start-up apps, missing runtimes, disk health
- Cleaner, uninstaller with leftover removal, force remove, built-in Windows app removal
- Drivers: missing/outdated check, makers' download pages, old driver cleanup, backup and install from a folder
- Disk space map and one-click Windows repair tools

**On PCs without internet**, everything works except app updates, Windows Update and the internet tests. On a PC with internet, run it from the flash drive and use Drivers -> Missing components -> *Save installers for offline use*. Then it can install Visual C++, DirectX, .NET and WebView2 offline.

If Windows shows *"Windows protected your PC"*, click **More info -> Run anyway**. It does that for every new unsigned program. If your antivirus removed it, restore it from the antivirus's quarantine and allow it (only if you downloaded it from this page).

Code signing policy and privacy: https://github.com/$Repo#code-signing-policy

SHA256 of the zip: ``$hash``
"@
}
$body = @{ tag_name = "v$ver"; name = "Cantos PC Tuner $ver"; body = $Notes; draft = $false; prerelease = $false } | ConvertTo-Json
$rel = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$Repo/releases" -Headers $h -Body $body -ContentType 'application/json'
$upload = ($rel.upload_url -replace '\{.*\}$', '') + '?name=CantosPCTuner.zip'
$asset = Invoke-RestMethod -Method Post -Uri $upload -Headers $h -InFile $zip -ContentType 'application/zip'
"Published $($rel.html_url)"
"Download: $($asset.browser_download_url)"
"Always the newest: https://github.com/$Repo/releases/latest/download/CantosPCTuner.zip"

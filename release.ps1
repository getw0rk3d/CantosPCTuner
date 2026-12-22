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
- New "Move a folder to another drive" on the Repair page and in the Drive map: makes room on a full drive. It copies a game or a folder with videos, checks every byte, and leaves a link so programs and shortcuts still find it. The old copy stays until you've seen that it works, and Move back undoes it
- New "Who's on my network": the phones, TVs, consoles and other devices in your home network. New ones are marked, and you can give each a name
- New "Turn off later": turns the PC off, restarts it or puts it to sleep after some time, when a download is done or when a program closes
- New in Live graphs: "Mini view", the numbers in one small strip above your game
- New "Back up my files" on the Repair page: copies your documents, pictures and other folders to a USB or second drive as normal files. Later copies only take what's new or changed, earlier versions are kept, nothing in the backup is ever deleted, and weekly maintenance can do it for you
- New "Keyboard and mouse test": every key and button lights up. Finds dead keys, and keys or mouse buttons that press themselves twice
- New "Speed and stress test": how fast the processor, the memory and the drive are, next to your earlier results, and whether the PC keeps its speed and makes no mistakes when everything is busy
- New in Settings: a notification when a program adds itself to start-up, or when one you turned off is back on. Nothing keeps running for it
- New "Something not working?" on the Repair page: one-click fixes for no sound, stuck printing, Windows Update, the Microsoft Store, search, the taskbar, Bluetooth and a wrong clock
- New on Programs, Leftover folders: "Broken shortcuts" finds shortcuts on the desktop and in Start whose program is gone. What you remove can be put back for 30 days
- New "Internet use": which programs use your internet and how much, from the last 5 minutes to 30 days
- New "Test screen, sound and mic": dead pixels, left and right speaker, and whether the microphone hears you
- New in Settings: "Copy my setup" takes your settings and your Windows tidy-up and Gaming switches to another PC
- Live graphs: the processor's speed and power, the SSD's temperature, up to 2 hours, and "Save the numbers" for a spreadsheet
- Internet check: a button that opens Cloudflare's speed test in your browser
- Drive health: many drives now show their temperature without administrator
- Every window now fits small laptop screens, with its buttons in sight
- Fixed: closing "Crashes and freezes", "Sleep and wake" or a few other windows while they were still reading could show an error
- Everything new is in Spanish too

**Download CantosPCTuner.zip below**, unzip it anywhere (or onto a flash drive) and run ``CantosPCTuner.exe``. There's nothing to install. Needs Windows 10/11, 64-bit. If you have 1.1.0 or newer, the Update button at the bottom left installs this one.

- Full automatic scan: junk, app updates, Windows Update, drivers, start-up apps, missing runtimes, disk health
- Cleaner, uninstaller with leftover removal, force remove, built-in Windows app removal
- Drivers: missing/outdated check, makers' download pages, old driver cleanup, backup and install from a folder
- Disk space map and one-click Windows repair tools

**On PCs without internet**, everything works except app updates and Windows Update. On a PC with internet, run it from the flash drive and use Drivers -> Missing components -> *Save installers for offline use*. Then it can install Visual C++, DirectX, .NET and WebView2 offline.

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

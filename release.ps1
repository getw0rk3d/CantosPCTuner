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
- New Security page: a read-only check-up of Windows' protections (security updates and until when, antivirus, firewall, SmartScreen, UAC, drive encryption, Secure Boot, TPM, memory integrity, Remote Desktop, SMB 1.0, saved sign-in password) and old programs with known security holes. Each Action opens the Windows page to change it
- Browser extensions: every extension in Chrome, Edge, Brave, Vivaldi and Firefox, where it came from and whether it can read every website, with a button that opens it in the browser to remove it
- Uninstall several programs at once: tick them and press Uninstall ticked. Quiet where the uninstaller allows it, then one leftover check for all of them
- Moving to a new PC: Programs -> Set up a PC -> Save this PC's apps, then Load a saved list on the new PC to tick what's missing
- Start-up apps has three new tabs: Background services, Scheduled tasks and the Right-click menu from other programs. Turn them off or on, remove right-click entries left behind by removed programs, and undo any of it in History
- Disk space -> Drive health: wear, temperature, hours and errors for each drive, saved over time, with an estimate of the years left
- Fixed: Turn off Widgets failed with "Attempted to perform an unauthorized operation". Windows now blocks that setting for every app, so it's set through the local Group Policy (Windows Home: it says where to turn Widgets off in Settings)
- An error window with Copy details instead of a bare message, screen reader names for the side menu, tiles and health score, and keyboard use of the side menu
- The start-up impact column says once why it's empty instead of on every row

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

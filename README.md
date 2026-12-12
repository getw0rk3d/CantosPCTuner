# Cantos PC Tuner

A cleaner, uninstaller, driver checker, Windows tidy-up and repair kit for Windows 10/11 (64-bit), all in one small program. There's nothing to install and it needs no internet: it runs on the .NET Framework 4.8 that comes with Windows. It follows Windows' light or dark mode.

## Download

**[Download CantosPCTuner.zip](https://github.com/getw0rk3d/CantosPCTuner/releases/latest/download/CantosPCTuner.zip)** (newest version). Every version is on the [Releases](https://github.com/getw0rk3d/CantosPCTuner/releases) page.

1. Unzip it anywhere: Desktop, Downloads, or a **flash drive**.
2. Double-click `CantosPCTuner.exe` and say **Yes** when it asks for administrator rights.

> **"Windows protected your PC"?** That shows for any new program that isn't from a big publisher. Click **More info → Run anyway**. To skip it, right-click the zip before unzipping, choose **Properties**, tick **Unblock**, then **OK**.

**Updates:** from version 1.1.0 on, the program checks GitHub when it opens. When there's a newer version, an **Update to …** button appears at the bottom left. It downloads the new version, checks it against the checksum in the release notes, replaces the program file and opens again. **Check for updates** under it checks by hand. (Version 1.0.0 has no updater: download 1.1.0 once by hand.)

## Use it from a flash drive or on PCs without internet

Copy the whole `Cantos PC Tuner` folder to a flash drive. It runs straight from the drive on any Windows 10/11 64-bit PC. Nothing is installed.

**What works without internet:** the scan, Tune up (without app updates), Cleaner, uninstall and force remove, Windows apps, start-up apps, Windows tidy-up, History and Undo, the driver checks, old driver packages, Disk space, Save report and every Repair tool except DISM RestoreHealth.

**What needs internet:** app updates (winget), Windows Update, update checks for this program, maker websites and DISM RestoreHealth. Without internet, the scan says these weren't checked; it doesn't fail.

**Get ready on a PC with internet, then use the drive offline.** Run Cantos PC Tuner from the flash drive:

- **Drivers → Missing components → Save installers for offline use** saves the official Microsoft installers to `Offline\Runtimes` on the drive (Visual C++ 2005–2022, DirectX, .NET Desktop Runtime 10, WebView2; about 500 MB). On a PC without internet, **Install ticked** uses those files. Only installers signed by Microsoft are run.
- **Drivers → Driver tools → Back up drivers** saves a PC's drivers to the drive. **Install drivers from a folder** puts drivers on a PC from any folder of `.inf` files. Use it for a backup, or for a network driver you downloaded from the maker's site and unzipped. This is the fix for a PC that has no internet because its network driver is missing.
- **.NET 3.5** can't be downloaded this way. Copy `sources\sxs` from a Windows ISO into `Offline\NetFx3` if you need it.

`Offline\README.txt` on the drive explains the folders.

## Pages

| Page | What it does |
|---|---|
| **Overview** | Runs a full scan automatically: junk, app updates, Windows Update, drivers, start-up apps and start-up time, missing runtimes, disk health, free space, antivirus, restore points, Game Mode, Windows tidy-ups and more. A **health score** (0–100) sums it up. Many findings have a one-click **Action** (Restart, Turn on, Clean now, Update all, Remove, Apply); the rest open the page where they're fixed. |
| **Overview → Tune up** | One click for the usual maintenance. You tick the steps first: restore point, clean junk, recommended tidy-ups, remove old driver versions, update apps. It then rescans and shows the health score before and after. |
| **Overview → Save report** | Writes a one-page HTML report of the PC (hardware, findings, drivers, updates, start-up apps, recent changes) to a `Reports` folder next to the program, to keep, print or send to whoever helps you with the PC. |
| **Cleaner** | Cleans temp files, the Windows Update cache, crash dumps, error reports, old logs and the Recycle Bin. It also clears browser caches (Chrome, Edge, Brave, Vivaldi, Opera, Firefox), app caches (Discord, Slack, Teams, VS Code, OBS), game launchers (Steam, Epic, Riot), shader caches and developer caches. **Analyze** shows sizes first, and only ticked items are cleaned. **Clean automatically every week** (optional) adds a Windows scheduled task that cleans the recommended items every Sunday, or at the next start if the PC was off. It never empties the Recycle Bin. |
| **Programs → Installed** | Lists every installed program. **Uninstall** runs the program's own uninstaller, then offers to remove what it left behind. **Force remove** is for programs whose uninstaller is broken or missing: it closes the program and removes its folders, registry keys, services, scheduled tasks, start-up entries and shortcuts. |
| **Programs → App updates** | Updates the ticked apps, or all of them, through winget. |
| **Programs → Windows apps** | Removes built-in Store apps (Solitaire, Clipchamp, News, Bing apps and so on). **Tick recommended** only ticks apps that are safe to remove. |
| **Start-up apps** | Turns start-up apps off and on the same way Task Manager does. It also covers start-up scheduled tasks. |
| **Windows tidy-up** | Switches for things Windows adds that most people don't want: ads and suggested apps in Start, tips, apps installed without asking, lock-screen promotions, web results in search, Widgets, the advertising ID. Speed settings too: Game Mode, game recording, Edge in the background, start-up delay, transparency, animations, GPU scheduling, hibernation and the power plan. Recommended ones are marked ★. |
| **Drivers** | Lists graphics, motherboard/BIOS, chipset, network and audio, with links to each maker's driver page. It shows devices with a missing or broken driver, every driver with its age, and Windows Update. Old driver packages and Missing components each have their own tab. **Driver tools** backs up drivers, installs drivers from a folder, scans for hardware changes and opens optional driver updates. |
| **Disk space** | Scans a whole drive and shows the biggest folders as a **map** (bigger box = more space; double-click to go in) and a list, plus the 200 biggest files. It took 74 s on a 1.3 TB C: drive. Delete sends the selected item to the Recycle Bin. |
| **Repair** | Runs a Windows repair tool with one click each: restore point, SFC, DISM, component store cleanup, chkdsk scan, TRIM, **fix network problems** (resets DNS, IP, Winsock and TCP/IP), flush DNS, memory test, reliability history or Disk Cleanup. Output shows on the page. |
| **History** | Every change Cantos PC Tuner made on this PC, newest first. **Undo selected** reverses tidy-up settings, the power plan, start-up apps turned off or deleted, and removed leftovers (registry keys and start-up entries come back from their backup). Files point you to the Recycle Bin. Things that can't be undone (an uninstall, an app update) say how to get them back. |

## Safety rules

- **Nothing is deleted without you seeing it first.** Cleaner shows sizes, uninstall leftovers are a tick list, and every Action and Tune up step asks first.
- **Temp files** younger than 24 hours are left alone, so running installers don't break.
- **Never touched:** Windows system folders, Prefetch, saved passwords, cookies, browser history and logins.
- **Leftovers that might be shared** with another program or another version (Python, Visual Studio, Java and so on) are listed but **not ticked**.
- **Registry keys and start-up entries** are exported to `%LOCALAPPDATA%\CantosPCTuner\Backups\<date-time>\` before they're deleted. **History → Undo** puts them back (or double-click a `.reg` file there).
- **Settings changes** save the exact earlier values first, so Undo returns them as they were, not to a guess.
- **Files go to the Recycle Bin** when they can. Locked ones are removed at the next restart.
- **Force remove** and **Tune up** create a restore point first, ticked by default.
- **Every action** is written to `%LOCALAPPDATA%\CantosPCTuner\actions.log` and listed in History (**History → Full action log**). The log, history and backups stay on the PC that was changed, not on the flash drive.

## What it doesn't do (on purpose)

- **No registry "cleaning".** It doesn't make anything faster, and it's a common way to break Windows.
- **No "RAM booster".** Windows manages memory better on its own.
- **No "game booster" that closes your apps.** Game Mode does this properly, and the tidy-up page turns it on.
- **No third-party driver downloads.** Drivers come from Windows Update, the maker's own site, or a folder you choose.

## Build it

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1      # makes bin\CantosPCTuner.exe
powershell -ExecutionPolicy Bypass -File release.ps1    # also packs dist\CantosPCTuner.zip
```

The build uses the C# compiler that ships with Windows, so there's nothing to install. `release.ps1 -Publish` also uploads the zip as a GitHub release, using the GitHub sign-in that git already has. The release notes carry the zip's SHA256, which the in-app updater checks.

## Test switches

These are used for testing:

- `CantosPCTuner.exe --report <file>` runs the full scan and writes it to a text file (read-only).
- `CantosPCTuner.exe --leftovers <file> <name>` is a dry run of the leftover finder for programs matching *name*.
- `CantosPCTuner.exe --snapshot <folder> [--size 1280x700] [--scan-disk]` saves a picture of every page, optionally at a window size. With `--scan-disk` it scans the first drive instead.
- `CantosPCTuner.exe --offline-test <folder> [files…]` saves a few runtime installers into *folder* and checks their signatures and quiet-install switches. It installs nothing.
- `CantosPCTuner.exe --selftest <file>` checks History and every kind of Undo on a throwaway registry key (`HKCU\Software\CantosPCTuner-SelfTest`, deleted afterwards), plus the report and the update check. It needs `CANTOSPCTUNER_DATA` set to an empty folder so the real history isn't touched.
- `--no-elevate` skips the administrator prompt. `--auto-clean` is what the weekly task runs.
- Environment variables: `CANTOSPCTUNER_OFFLINE=1` acts as if there's no internet; `CANTOSPCTUNER_THEME=light` or `dark` overrides Windows' mode; `CANTOSPCTUNER_DATA=<folder>` keeps history, backups and the log there.

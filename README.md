# Cantos PC Tuner

[![Build](https://github.com/getw0rk3d/CantosPCTuner/actions/workflows/build.yml/badge.svg)](https://github.com/getw0rk3d/CantosPCTuner/actions/workflows/build.yml)

A cleaner, uninstaller, driver checker, Windows tidy-up and repair kit for Windows 10/11 (64-bit), all in one small program. There's nothing to install and it needs no internet: it runs on the .NET Framework 4.8 that comes with Windows. It follows Windows' light or dark mode, or the one you pick in Settings.

**English and Spanish.** It speaks Spanish when Windows does, or when you pick it in **Settings → Look → Language**. *La app también está en español: si Windows no está en español, elígelo en Configuración → Apariencia → Idioma.*

## Download

**[Download CantosPCTuner.zip](https://github.com/getw0rk3d/CantosPCTuner/releases/latest/download/CantosPCTuner.zip)** (newest version). Every version is on the [Releases](https://github.com/getw0rk3d/CantosPCTuner/releases) page.

1. Unzip it anywhere: Desktop, Downloads, or a **flash drive**.
2. Double-click `CantosPCTuner.exe` and say **Yes** when it asks for administrator rights.

> **"Windows protected your PC"?** That shows for any new program that isn't from a big publisher. Click **More info → Run anyway**. To skip it, right-click the zip before unzipping, choose **Properties**, tick **Unblock**, then **OK**. From 1.2.0 on, the welcome note that shows the first time it opens has a **Stop the warning for this copy** button that does the same.

> **Your antivirus removed it, or it doesn't open?** Some antivirus programs are wary of any PC cleaner they haven't seen before, and some remove it without a message, so double-clicking seems to do nothing. Open your antivirus, find Cantos PC Tuner under **quarantine** (or **protection history**), restore it and allow it. Only do that if you downloaded it from this page.

**Code signing:** releases will be signed through SignPath Foundation's free program for open-source projects, which takes that warning away. See the [Code signing policy](#code-signing-policy).

**Updates:** from version 1.1.0 on, the program checks GitHub when it opens (**Settings → Updates** turns that off). When there's a newer version, an **Update to …** button appears at the bottom left. It downloads the new version, checks it against the checksum in the release notes, replaces the program file and opens again. **Check for updates** under it checks by hand. (Version 1.0.0 has no updater: download 1.1.0 once by hand.)

## Use it from a flash drive or on PCs without internet

Copy the whole `Cantos PC Tuner` folder to a flash drive. It runs straight from the drive on any Windows 10/11 64-bit PC. Nothing is installed.

**What works without internet:** the scan, Tune up (without app updates), Cleaner, uninstall and force remove, Windows apps, start-up apps and their start-up impact, background services, scheduled tasks and the right-click menu, Windows tidy-up, History and Undo, the driver checks, old driver packages, Disk space (with the duplicate finder, Unlock & delete and drive health), the security check-up and browser extensions, Save report, the health score history, battery health and every Repair tool except DISM RestoreHealth.

**What needs internet:** app updates, **Set up a PC** and loading a saved app list (all winget), Windows Update, update checks for this program, maker websites and DISM RestoreHealth. Without internet, the scan says these weren't checked; it doesn't fail.

**Get ready on a PC with internet, then use the drive offline.** Run Cantos PC Tuner from the flash drive:

- **Drivers → Missing components → Save installers for offline use** saves the official Microsoft installers to `Offline\Runtimes` on the drive (Visual C++ 2005–2022, DirectX, .NET Desktop Runtime 10, WebView2; about 500 MB). On a PC without internet, **Install ticked** uses those files. Only installers signed by Microsoft are run.
- **Drivers → Driver tools → Back up drivers** saves a PC's drivers to the drive. **Install drivers from a folder** puts drivers on a PC from any folder of `.inf` files. Use it for a backup, or for a network driver you downloaded from the maker's site and unzipped. This is the fix for a PC that has no internet because its network driver is missing.
- **.NET 3.5** can't be downloaded this way. Copy `sources\sxs` from a Windows ISO into `Offline\NetFx3` if you need it.

`Offline\README.txt` on the drive explains the folders.

## Pages

| Page | What it does |
|---|---|
| **Overview** | Runs a full scan automatically: junk, app updates, Windows Update, drivers, start-up apps and start-up time, missing runtimes, disk health, free space, battery wear on laptops, the security check-up, restore points, Game Mode, Windows tidy-ups and more. A **health score** (0–100) sums it up, with how it changed over the last week under it (▲ 6 since 6 Dec). Click the score for its history: a chart and every scan and weekly check. Many findings have a one-click **Action** (Restart, Turn on, Clean now, Update all, Remove, Apply); the rest open the page where they're fixed. **Open** (or double-click) on a finding goes to the exact item it's about: the program, device, drive, setting or check is selected and scrolled into view. |
| **Overview → Tune up** | One click for the usual maintenance. You tick the steps first: restore point, clean junk, recommended tidy-ups, remove old driver versions, update apps. It remembers your ticks for next time, then rescans and shows the health score before and after. |
| **Overview → Why is it slow?** | One quick look, about 2 seconds, at what slows the PC down right now: how busy the processor, memory and disk are and which program uses the most, room on drive C:, a waiting restart or days without one, Power saver, Windows' power mode or battery saver, how many apps start with Windows, and programs that crashed this week or a blue screen. Each answer opens where it's fixed (Running now, the Cleaner, Start-up apps, Crashes and freezes) or has its one-click fix (Restart, Use Balanced). |
| **Overview → Save report** | Writes a one-page HTML report of the PC (hardware, findings, drivers, updates, start-up apps, recent changes) to a `Reports` folder next to the program, to keep, print or send to whoever helps you with the PC. |
| **Cleaner** | Cleans temp files, the Windows Update cache, crash dumps, error reports, old logs and the Recycle Bin. It also clears browser caches (Chrome, Edge, Brave, Vivaldi, Opera, Firefox), app caches (Discord, Slack, Teams, VS Code, OBS), game launchers (Steam, Epic, Riot), shader caches and developer caches. **Analyze** shows sizes first, and only ticked items are cleaned. The Recycle Bin isn't ticked for you, because folders removed by **Leftover folders** or an uninstall wait there in case you need them back. If you tick it and it still holds program folders deleted in the last 30 days, it lists them and asks before emptying it. Your ticks are remembered, and Tune up, **Clean now** and weekly maintenance clean what's ticked here (never the Recycle Bin). The **Weekly maintenance** box turns on the weekly clean (see Settings). |
| **Programs → Installed** | Lists every installed program. **Uninstall** runs the program's own uninstaller, then offers to remove what it left behind. Tick several and **Uninstall ticked** removes them one after another: quietly, with no windows, when the uninstaller allows it (Windows Installer and Inno Setup programs, and ones that list a quiet command), otherwise each one's own uninstaller opens for you. Then it looks for the leftovers of all of them at once. **Force remove** is for programs whose uninstaller is broken or missing: it closes the program and removes its folders, registry keys, services, scheduled tasks, start-up entries and shortcuts. **Installed in the last 30 days** lists what's new, newest first, and picking a program says when it was installed and which other programs came at the same time (installers sometimes add extras). The **Last opened** column and the **Not opened in 6 months** filter come from Windows' own record of what you open from Start, the taskbar or the desktop. Steam and Battle.net games use the launcher's own record of when you last played them. When it runs as administrator, it also reads Windows' Prefetch record of every program that ran, however it was started, so games from Epic, Ubisoft, EA and other launchers get a date too (installers, updaters and crash reporters in a game's folder don't count). Games with no date at all, programs that start by themselves, runtimes and anything installed in the last 6 months are never listed as unused. |
| **Programs → App updates** | Updates the ticked apps, or all of them, through winget. Apps that update themselves (Epic Games Launcher and others) aren't counted as out of date, and **Skip this version** hides an update you don't want until a newer one comes out. |
| **Programs → Set up a PC** | For a new or reset PC: a list of popular free apps (browsers, chat, media, game launchers, 7-Zip, Notepad++, LibreOffice, PDF readers, cloud drives, remote help). It shows which are already installed; tick the ones you want and **Install ticked** installs them all in one go, each from its maker through winget. **Moving to a new PC?** **Save this PC's apps…** writes every app winget knows on this PC to a file (it lists the ones it can't include). On the new PC, **Load a saved list…** shows those apps at the top and ticks the ones it doesn't have yet. |
| **Programs → Windows apps** | Removes built-in Store apps (Solitaire, Clipchamp, News, Bing apps and so on). **Tick recommended** only ticks apps that are safe to remove, and skips the ones you chose to keep last time. |
| **Programs → Leftover folders** | Folders in Program Files, ProgramData and AppData that no installed program or Store app matches (by name, publisher or folder), that nothing points into and that nothing has changed in 3 months: usually left by programs you removed. "Points into" means the whole command, not only the program file: start-up entries (Run, RunOnce, the Startup folders, with a shortcut's target, arguments and working folder, and scripts in the Startup folder), shortcuts in Start and on the desktop, every scheduled task's program, arguments and working folder, services and the DLLs they load, add-ins Windows loads, and every running program's command line, so a Python or PowerShell script run from a folder counts. Folders that hold only scripts, or whose name doesn't say what they are (Backup, Data, Scripts…), are listed but can't be ticked. Nothing is ticked, and there's no tick-all: double-click a row to look inside, then tick folders one by one. What you tick goes to the Recycle Bin. |
| **Start-up apps** | Turns start-up apps off and on the same way Task Manager does. It also covers start-up scheduled tasks. The **Start-up impact** column (High, Medium, Low) is Windows' own measurement of the processor time and disk each app used at the last few sign-ins, the same figure Task Manager shows; it needs administrator. Apps with a high impact are also listed in the Overview. Three more tabs cover what other programs add: **Background services** (set one to start only when needed, turn it off or back on; Windows' own services aren't listed, and audio, graphics, VPN and antivirus services are marked), **Scheduled tasks** (updaters, helpers and reminders; turn them off or on) and the **Right-click menu** in File Explorer (turn entries off or on, and remove the ones left behind by programs that are gone). Each change can be undone in History. **Start later** keeps an app but starts it 30 seconds, 1 minute or 2 minutes after you sign in, through a scheduled task of your own, so the desktop is ready sooner (an "All users" entry needs administrator); History undoes it. **Start-up times** charts how long Windows took to start at each of the last 60 starts (needs administrator). |
| **Start-up apps → Running now** | What's using the processor, memory and disk this minute, read the way Task Manager does, every program with its copies together, and whether it's safe to close (an open app, a background helper, part of Windows, a service, security software, a hardware tool). **Close app** asks it to close like its X; **End task** stops it at once. Windows' own processes and services can't be ended here. It updates every 2 seconds while it's open. The **Disk** column counts what each program reads and writes per second: files on the drives, and for some apps network transfers too (like Process Explorer's I/O column). |
| **Windows tidy-up** | Switches for things Windows adds that most people don't want: ads and suggested apps in Start, tips, apps installed without asking, lock-screen promotions, web results in search, Widgets, the advertising ID. Speed settings too: Game Mode, game recording, Edge in the background, start-up delay, transparency, animations, GPU scheduling, hibernation, the power plan and **Storage Sense every month** (Windows deletes temporary files apps aren't using once a month, not only when the drive runs low; your Recycle Bin and Downloads settings stay as they are). Recommended ones are marked ★. Windows protects the Widgets settings from every app, even with administrator rights, so on Pro, Enterprise and Education they're set through the local Group Policy, the same as the Group Policy editor does. Windows Home has no Group Policy, so there it tells you where to turn Widgets off in Settings. |
| **Drivers** | Lists graphics, motherboard/BIOS, chipset, network and audio, with links to each maker's driver page. It shows devices with a missing or broken driver, every driver with its age, and Windows Update. Old driver packages and Missing components each have their own tab. **Update history** lists every Windows update with its result: **Uninstall selected update** removes a recent one that caused a problem, and **Pause updates** holds Windows Update for 1, 2 or 5 weeks (undo in History). **Driver tools** backs up drivers, installs drivers from a folder, scans for hardware changes and opens optional driver updates. |
| **Security** | **Check-up:** reads Windows' protections and says what to do about each: whether this Windows version still gets security updates (and until when), antivirus, firewall, SmartScreen, User Account Control, drive encryption (BitLocker or device encryption), Secure Boot and its new certificates, the TPM, memory integrity, Remote Desktop, old SMB 1.0 file sharing, a saved automatic sign-in password, and old programs with known security holes (Flash, Java 7 and older, QuickTime, old Office, old WinRAR and 7-Zip and more). It also looks for signs of adware and hijacking: the hosts file, a proxy, each browser's search engine and start pages, browser policies, Windows Defender exclusions (needs administrator), and start-up programs that run a hidden script or are unsigned in your user folders. It changes nothing: each **Action** opens the Windows page where you change that setting. **Browser extensions:** every extension in Chrome, Edge, Brave, Vivaldi and Firefox, where it came from (the browser's store, the PC maker, another program, a policy or a folder) and whether it can read every website. **Open in browser** opens it on the browser's extensions page to remove it. **Camera & microphone:** every app that used the camera, microphone or location, when it last did, whether it's using one right now and whether it's allowed. |
| **Disk space → Drive map** | Scans a whole drive and shows the biggest folders as a **map** (bigger box = more space; double-click to go in) and a list, plus the 200 biggest files. It took 74 s on a 1.3 TB C: drive. Delete sends the selected item to the Recycle Bin. |
| **Disk space → Duplicates & old downloads** | Finds files that are exact copies of each other (same size and same contents) in your own folders, and downloads that are over 30 days old. One copy of every file always stays: it's shown but can't be ticked. Only files of 1 MB or more are compared, never Windows or program folders. Deleted files go to the Recycle Bin. |
| **Disk space → Unlock & delete** | For "the file is open in another program". Pick or drag a file or folder, and it lists the programs using it (the same check Windows' own Restart Manager makes). **Close them and delete** closes those programs and sends the item to the Recycle Bin; **Delete at next restart** is for files Windows itself holds. Closing a program loses anything unsaved in it, so it asks first. |
| **Disk space → Drive health** | Each drive's health as Windows reports it, plus wear (how much of an SSD's writing life is used), temperature, hours powered on and errors. Those four need administrator. Every check is saved once a day, so **Change over time** shows how much the wear grew and, after two months, roughly how many years are left at that rate. A worn, hot or failing drive also shows in the Overview. |
| **Repair** | Runs a Windows repair tool with one click each: restore point, SFC, DISM, component store cleanup, chkdsk scan, TRIM, **fix network problems** (resets DNS, IP, Winsock and TCP/IP), flush DNS, memory test, reliability history or Disk Cleanup. Output shows on the page. **Restore points** lists Windows' restore points and deletes old ones. **DNS server** switches every connected adapter between automatic, Cloudflare, Google and Quad9 (undo in History). If your DNS is a server on your own network, such as Pi-hole, it says so first. **DNS server → Test which is fastest** times your current server, Cloudflare, Google and Quad9 from this PC (it only sends a few look-ups; nothing changes). **Sleep and wake** shows what woke the PC the last times it slept (from Windows' own record), which devices may wake it and whether wake timers are on. Stopping a device from waking it, or turning wake timers off, needs administrator and can be undone in History. The Overview mentions it when the PC woke up by itself twice or more in a week. **Crashes and freezes** lists, from Windows' own records for the last 30 days, the programs that crashed or stopped responding (versions of one program together, with what to do: update it, reinstall it, or nothing when it only froze while Windows was closing it), and when Windows itself stopped: blue screens with their stop code and its usual cause, sudden power-offs (the power button held, a power cut, or power lost while asleep) and graphics driver resets. The Overview mentions a blue screen in the last 2 weeks, a program that crashed 3 times this week, and repeated power-offs or graphics driver resets. |
| **This PC** | What's inside the PC, read from Windows: processor (cores, threads, speed), graphics card with its own memory and driver, memory (how many slots are used, stick sizes, DDR type and speed), motherboard and BIOS, drives (size, SSD or hard disk, NVMe/SATA/USB), the Windows version and build, every screen (resolution, refresh rate, scale), connected network adapters and their speed, and battery wear on laptops. **Copy as text** puts it on the clipboard for a forum post or whoever helps you; Ctrl+C copies the selected rows. Serial numbers, network (MAC) addresses and the PC's name are never shown or copied. |
| **Settings** | **Weekly maintenance:** a Windows scheduled task on the day and hour you pick (Sunday at noon to start with, or at the next start if the PC was off). Tick what it does: clean junk, update apps, check the PC's health. It shows a Windows notification only when something needs you (a new serious problem, the antivirus or firewall switched off, a drive's health or wear changing, this Windows version's support ending soon, or the health score dropping by 10 or more), and says it again the next time you open the program. **Look:** follow Windows, light or dark, the **language** (follow Windows, English or Español), **Simple mode** and the **details panel**. **Safety:** a restore point before big changes. **Your choices:** remember the Cleaner ticks, Tune up steps and the Windows apps you kept, or forget them. **Search online:** Google, Bing or DuckDuckGo. **Updates:** check when it opens, or check now. Settings are kept on each PC. |
| **History** | Every change Cantos PC Tuner made on this PC, newest first. **Undo selected** reverses tidy-up settings, the power plan, the DNS server, a pause of Windows updates, start-up apps turned off or deleted, background services and scheduled tasks changed, right-click entries turned off or removed, and removed leftovers (registry keys and start-up entries come back from their backup). Files point you to the Recycle Bin. Things that can't be undone (an uninstall, an app update) say how to get them back. |

**Right-click any list** (programs, start-up apps, services, scheduled tasks, files and folders, drivers, extensions) for **Search online: what is this?**, **Open file location**, **Properties**, **Copy name** and **Copy path**. The search opens in your browser with only the name (a program file's own name, such as `SuperF4.exe`), never the folder it's in.

**Find a tool:** the box at the top of the sidebar (or **Ctrl+F**) finds any page, tab, button, repair tool or setting by its name or a related word, in English or Spanish ("dns", "servicios", "restore point"), and takes you there. It points the tool out and never clicks it.

**Keyboard:** **Ctrl+1** to **Ctrl+9** open the pages in the sidebar's order (Overview, Cleaner, Programs, …), **Ctrl+0** opens Settings, **Ctrl+F** finds a tool.

**Details panel:** beside every list with the right-click menu, the selected row in full: every column without "…", what the column means, what a program file says about itself (description, product, company, version, size) and buttons for **Search online**, **Open file location**, **Properties** and **Copy path**. It steps aside when the window is too narrow for both, and **Settings → Look** turns it off. Resting the mouse on a column header also says what the column means.

**Simple mode** (**Settings → Look**, or the welcome window the first time) hides the tools that change Windows deeply: **Force remove**, background services, scheduled tasks, the right-click menu editor, uninstalling or pausing Windows updates, **Driver tools**, **Unlock & delete**, and the network, DNS and update clean-up repairs. Everything else stays, and it's off unless you turn it on.

**Look:** status icons (tick, warning, error, info) say how each finding is, not colour alone; empty lists say why they're empty; buttons whose name doesn't say it all have a tooltip; on Windows 11 the title bar takes the window's colour.

The window stays sharp on every monitor: moved to a monitor with a different display scale, it redraws itself at that scale.

## Safety rules

- **Nothing is deleted without you seeing it first.** Cleaner shows sizes, uninstall leftovers are a tick list, and every Action and Tune up step asks first.
- **Temp files** younger than 24 hours are left alone, so running installers don't break.
- **Never touched:** Windows system folders, Prefetch, saved passwords, cookies, browser history and logins.
- **Leftovers that might be shared** with another program or another version (Python, Visual Studio, Java and so on) are listed but **not ticked**.
- **Registry keys and start-up entries** are exported to `%LOCALAPPDATA%\CantosPCTuner\Backups\<date-time>\` before they're deleted. **History → Undo** puts them back (or double-click a `.reg` file there).
- **Settings changes** save the exact earlier values first, so Undo returns them as they were, not to a guess.
- **Files go to the Recycle Bin** when they can. Locked ones are removed at the next restart.
- **The security check-up and browser extensions only read.** They never change a setting or an extension themselves.
- **Background services** are only changed when you pick them, never all at once, and it warns before changing one that looks like a security or hardware service. **Start only when needed** is the safe choice: the service still starts when its program asks for it.
- **Restore points, Windows updates and DNS:** deleting restore points asks first, and warns again before deleting all of them. Removing a Windows update asks first. Pausing updates and changing the DNS server can be undone in History.
- **A restore point comes first** before uninstalling programs, removing Windows apps or old driver versions, installing drivers from a folder, applying tidy-ups, resetting the network, Tune up and weekly app updates. It's on by default (**Settings → Safety**) and needs administrator. Changes in a row share one made in the last 30 minutes. Windows normally allows one restore point a day and quietly skips the rest, so Cantos PC Tuner lifts that limit for its own call and puts it back right after. It only says a restore point was created when one really was; otherwise it asks whether to carry on.
- **Every action** is written to `%LOCALAPPDATA%\CantosPCTuner\actions.log` and listed in History (**History → Full action log**). The log, history and backups stay on the PC that was changed, not on the flash drive.

## What it doesn't do (on purpose)

- **No registry "cleaning".** It doesn't make anything faster, and it's a common way to break Windows.
- **No "RAM booster".** Windows manages memory better on its own.
- **No "game booster" that closes your apps.** Game Mode does this properly, and the tidy-up page turns it on.
- **No third-party driver downloads.** Drivers come from Windows Update, the maker's own site, or a folder you choose.

## Privacy

Cantos PC Tuner has no account, no ads, no tracking and no telemetry. It doesn't collect or send personal data. Reports, History, backups and the action log stay on your PC.

It goes online only for these:

- **When it opens:** it asks GitHub whether there's a newer version of Cantos PC Tuner (**Settings → Updates** turns this off), and checks whether the PC is online with Microsoft's connectivity test (the same one Windows uses).
- **During the scan** (and the weekly health check, if you turned it on): Windows Update and winget (both part of Windows) check which updates exist.
- **When you click:** app updates and loading a saved app list (winget), saving installers for offline use, DISM RestoreHealth, and maker pages and **Search online** from a right-click (a search with only the item's name, on Google unless you picked Bing or DuckDuckGo in **Settings → Search online**), which open in your browser. If the program ever runs into an error it didn't expect, its error window has **Report the problem**, which only opens GitHub's issue page in your browser; nothing is sent unless you paste the details yourself. Weekly maintenance updates apps only if you ticked **Update apps**.

Those services have their own privacy statements: [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement), [Microsoft](https://privacy.microsoft.com/privacystatement) (also for Bing), [Google](https://policies.google.com/privacy) and [DuckDuckGo](https://duckduckgo.com/privacy).

## Removing it

There's no installer, so there's nothing to uninstall.

1. If you turned on **weekly maintenance**, turn it off first: untick **Run weekly maintenance** in **Settings** (or the box on the Cleaner page). That removes the scheduled task and the copy of the program it runs.
2. Delete the `Cantos PC Tuner` folder, together with its `Reports` folder if you saved reports.
3. To remove everything, also delete `%LOCALAPPDATA%\CantosPCTuner`. It holds your settings, History, the backups that Undo uses and the action log, so undo anything you want back (**History → Undo selected**) **before** you delete it. Windows keeps its restore points either way.

Settings it changed (tidy-ups, start-up apps, the power plan) stay as they are until you undo them.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

> **Status:** applied for. Until it's approved, releases aren't signed, so Windows may still show "Windows protected your PC" (see [Download](#download)).

- **Committers and reviewers:** [getw0rk3d](https://github.com/getw0rk3d). Changes from anyone else come in as pull requests and are reviewed before they're merged.
- **Approvers:** [getw0rk3d](https://github.com/getw0rk3d). Every release is approved by hand before it's signed.
- **Builds:** signed releases are built by [GitHub Actions](.github/workflows/build.yml) from the source in this repository, so a signed program always matches the code you can read here.
- **Privacy:** see [Privacy](#privacy). The program doesn't send personal data anywhere.

## Build it

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1      # makes bin\CantosPCTuner.exe
powershell -ExecutionPolicy Bypass -File release.ps1    # also packs dist\CantosPCTuner.zip
```

The build uses the C# compiler that ships with Windows, so there's nothing to install. `release.ps1 -Publish` also uploads the zip as a GitHub release, using the GitHub sign-in that git already has. The release notes carry the zip's SHA256, which the in-app updater checks.

**Automatic builds:** GitHub Actions builds every change pushed to `main` and every pull request with the same `release.ps1`, runs `--selftest`, prints the SHA256 checksums and keeps the program as a download on the run's page ([Actions](https://github.com/getw0rk3d/CantosPCTuner/actions)).

## Testing

The test switches and environment variables are in [TESTING.md](TESTING.md).

## License

[MIT](LICENSE): free to use, copy, change and share, as long as the copyright notice stays with it.

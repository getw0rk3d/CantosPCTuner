# Testing Cantos PC Tuner

Everything here is read-only or works on throwaway data, so it's safe to run on your own PC. Build first with `build.ps1` (see the README).

## Test switches

- `CantosPCTuner.exe --selftest <file>` runs the self-test and writes PASS/FAIL lines to *file*; the exit code is 0 when everything passed. It needs `CANTOSPCTUNER_DATA` set to an empty folder so the real history and settings aren't touched. It checks:
  1. a tidy-up setting switched on, then undone back to the exact earlier values (absent, text and number values);
  2. a deleted start-up entry coming back;
  3. leftover removal (a registry key and a start-up value), both put back by one Undo;
  4. History keeping odd text (tabs, new lines, %, accents);
  5. the real tidy-up list reading without errors;
  6. the health score;
  7. the HTML report building and escaping text;
  8. the update check against the newest GitHub release (skipped offline);
  9. settings saved and read back;
  10. remembered choices deciding what the automatic cleans clean;
  11. the restore-point wrapper, with stand-ins for the real restore point;
  12. the "downloaded from the internet" mark found and removed;
  13. when weekly maintenance notifies (new serious problems, then again after four weeks; the antivirus or firewall off every week; drive health and wear changes; a score drop);
  14. duplicates (same contents found once, same size with other contents not) and old downloads;
  15. Unlock & delete finding this program holding a file, and not after it's closed;
  16. start-up impact levels from a sample of Windows' measurements;
  17. battery health from a sample battery report;
  18. the health score history and its trend;
  19. the Spanish table (no text twice, same `{0}` values and line breaks as the English) and the language in use;
  20. the error window's details (version, Windows, language, the error);
  21. the names screen readers hear for the side menu, the tiles and the health score;
  22. the end of security updates for each Windows version, from the dates Microsoft publishes;
  23. old programs with security holes found by name and version (and newer versions left alone);
  24. browser extensions read from made-up Chrome and Firefox profiles;
  25. the quiet uninstall command for each kind of uninstaller, and a real quiet uninstall of a made-up program in the test key (once failing, once working);
  26. a saved app list read back, and a file that isn't one refused;
  27. right-click menu entries in the test key: read, turned off and on, undone, removed with a backup and put back;
  28. the background services list (none by Microsoft) and scheduled task triggers in words;
  29. drive health read from a sample, saved once a day, and its change over time;
  30. Widgets-style policy values that Windows protects even from administrators are recognised, and whether this Windows has a local Group Policy to set them through. It doesn't set a real policy;
  31. app updates winget can't do (apps that update themselves, like the Epic Games Launcher) recognised from winget's answer, and a skipped version;
  32. the hosts file (blocked security sites, sites sent elsewhere, ad-blocker entries), Defender exclusions and unsigned or hidden-script start-up programs, from samples;
  33. Windows Update history read from a sample, each update's kind, and what each uninstall result means;
  34. Store app names and "last used" times for the camera and microphone list;
  35. start-up times read from sample Windows events, and their summary;
  36. programs installed together found (and not when too many were installed at once);
  37. the restore point list from a sample, the DNS choice in use, a Pi-hole-style home server, and the DNS change script refusing bad input. Nothing is changed;
  38. the right-click online search: a program file's name from a command line, never its folder, no search for things that aren't files, and the search engine setting (Google, Bing, DuckDuckGo; anything else falls back to Google);
  39. Find a tool's matching ignores case and accents, and Simple mode hides an advanced tool and everything on it only while it's on.
  40. Overview → Open picking the right row for a finding's item: the exact name first, then the start of a name, then a name inside a cell, and no row when nothing matches;
  41. Running now: Windows' process list includes this program (with its memory) and the System process, copies are grouped by file, and neither this program nor Windows' own processes can be ended;
  42. Last opened: Windows' ROT13 names and known-folder ids read back to a real path, and which made-up programs count as "not opened in 6 months" (not a launcher's game, not one that starts by itself, not a runtime, not one installed days ago);
  43. Leftover folders: Windows' own folders, a game company's folder (Activision for Call of Duty) and a program's own folder aren't listed, an unknown one is, and one a service runs from is "in use". Nothing is moved;
  44. the DNS speed test's question for a name, byte by byte. No network is used.
  45. End task: a copy of ping started by the test is left alone when its start time doesn't match the list (a reused process number), then ended when it does.
  46. Running now's disk figures: what Windows' process list says this program read and wrote, against the documented per-process counter before and after writing and reading 4 MB;
  47. Sleep and wake from sample events (power button, network card, a wake timer with its task, unknown, which isn't counted as waking by itself, a keyboard), device kinds in English and Spanish, and the wake timer setting from powercfg's answer. Nothing is changed.
  48. Launcher play dates from sample files: Steam's account file (a game entry with another block inside it), its install record (0 = never played), library folders, Battle.net's per-game date (an account name next to it is never read), which program is which game, and "not opened in 6 months" only for games with a launcher's own record (an Epic game and the Battle.net app itself stay out);
  49. Start later: the scheduled task built for a registry entry (its own arguments, with & and quotes escaped), an all-users entry (every user's sign-in) and a Start-up folder shortcut. Task Scheduler checks each one in validate-only mode, which never registers it, and the test confirms no such task exists afterwards;
  50. Crashes and freezes from sample events in Windows' own format: a program's crash and freeze grouped together, a freeze while closing, a blue screen recorded twice (kept once), 0x1000007E read as 0x7E, a sudden power-off, the power button held, a graphics driver reset, and the summary line;
  51. Why is it slow?: a made-up busy PC (processor, memory, disk, a nearly full drive C:, a waiting restart, Power saver, many start-up apps, a program that keeps crashing) gives each answer with the page or fix it opens; a calm PC gives only good news; the Windows 11 power mode and a long time since the last restart are noticed; freezes while closing don't count;
  52. Prefetch: a made-up Windows 10/11 Prefetch file, packed the way Windows packs it, unpacks; the program's path comes from the volume serial (a drive that isn't here gives nothing), the newest run time wins, and a cut-off 29-letter name still finds its file; a launcher's game takes its date however old it is ("from Windows"), any other program only when it's newer; an installer, updater or crash reporter running isn't a use; damaged files give nothing;
  53. Storage Sense: "on" means on with a schedule (every day, week or month), not only when the drive runs low; History's undo puts back each value exactly, including one that wasn't there (on the test key);
  54. This PC from a made-up PC: memory (slots used, stick sizes, DDR type, speed, maker), processor, graphics memory, Windows, drives and screens in their words; a self-built PC has no "Computer" row (its model is the motherboard's), a laptop has; the copied text has no network address and not the PC's name. Then the real read, which only reads, finds this PC's processor, memory, Windows and a screen;
  55. Status icons: good, warning, problem and info each have their own shape;
  56. An empty list shows why it's empty, the words go when a row comes, and can be taken away;
  57. Buttons that need a word of explanation have a tooltip (Tune up, End task); plain ones (Close) don't;
  58. Leftover folders never offers a folder something still points into. Stand-in folders in the test's data folder, unchanged for 200 days: one a shortcut in a stand-in Startup folder points to (a .pyw script, like a real sleep listener), one only a shortcut's working folder names, one a .cmd in the Startup folder names: all three are left out. A scheduled task's arguments (with / instead of \) and a start-up entry with %APPDATA% count too; part of a longer folder name doesn't. A folder of scripts only is listed but can't be ticked, and so is a vague name (Backup). A Store app (Claude) owns Claude-Data and Claude Nest-3p. Then, read-only, this PC's scheduled tasks, services and running programs are all read;
  59. The Recycle Bin is never ticked for you; a tick saved before 1.9.1 is dropped once, and one made later is kept. Program folders deleted in the last 30 days are found in a made-up bin (Windows 7/8 and 10/11 notes), and older, temporary, personal, restored and broken ones aren't counted. This PC's bin is only read;
  60. Clicking ✓ ticks every row that may be ticked, except in Leftover folders, where it ticks none;
  61. Put back: made-up folders are moved aside and put back exactly (contents and read-only files), one that exists again isn't overwritten, a changed note can't send a folder somewhere else, links are never followed, and only what has waited 30 days is deleted. A holding folder that somebody else could have made isn't trusted; as administrator (GitHub's build) the shared one is made, and only administrators can change it;
  62. What changed: two made-up days give what's new, removed, updated and switched, Microsoft's own services and tasks and version-numbered names don't show as changes, and this PC's real lists are read;
  63. Ignore this: an ignored finding stops counting in the score, comes back when it gets worse, and the ones that matter most can't be ignored;
  64. What's new shows once after an update, and not on a first run;
  65. Gaming: a badly set made-up PC gives each finding with its fix, a well-set one gives none, memory speed from the makers' part numbers, and this PC is read. No setting is changed;
  66. My games from made-up Steam and Epic records (an unfinished install, an add-on and an engine are left out), and this PC's real list;
  67. The classic right-click menu switched on, off and undone in the test key, also when somebody already had half of it; the Recall and Copilot switches only show on the Windows versions they work on;
  68. Internet check: 13 made-up connections (weak Wi-Fi, an outage, a router that ignores pings, slow DNS, a hotel sign-in page and more) each blame the right step, then the real connection is measured (skipped offline).
  69. Watch my internet: 16 made-up watches, a letter per second (the provider, the router, the cable, a slow line, two lost seconds that aren't a drop, a PC that slept, a router that ignores test signals and more), each give the right drops with their length and cause; the sentence on top; the saved list has no address of yours; 3 hours with 108 drops add up quickly; then 5 real seconds, and Stop stops it (skipped offline);
  70. Backup check: 16 made-up PCs (OneDrive working, removed, signed out or not running, File History on, old, unplugged or full, Dropbox, a backup program, nothing, an empty PC) give the right line for the Overview; paths, program names and Windows' dates; then this PC's own settings are read;
  71. The search box: every word must match, in any column, whatever its accents or capitals; a hidden row keeps its tick but never counts as selected; a list that fills again stays searched; no match says so; the details panel never shows a hidden row; 600 rows are searched quickly. A tab opened while its page is still busy loads as soon as it can.
  72. Live graphs: a graphics card's use from made-up engine counters (its busiest engine, all programs together), the busiest drive, the scale and the speeds; rows only for what the PC has; then two real looks a second apart, which only read.
  73. Quick virus scan: the newest copy of Defender by number, where a find was, what a scan's result comes down to, the check-up's line and when a scan can start, all on made-up answers; then Defender's real status. A real scan is never started.
  74. The three switches new in 2.2: the documented values, each switched on and undone on the test key, from nothing and from an earlier value.
  75. Save this list: columns, order, hidden rows, sizes as numbers, the separator and decimal sign of two regions, and names that start like a formula stay text.
  76. Something not working?: the real fix scripts with stand-ins for the service commands and scratch folders. Services stop and start in the right order and what they took down comes back, also when a step in between fails; one that doesn't come back is never called fixed; sound stays on the device it was on, also when that one comes back last (made-up devices); printing removes only waiting documents; Windows Update's reset leaves everything else alone and keeps a file that's in use. No real service is touched.
  77. Broken shortcuts: what counts as gone on made-up paths (USB, network, Windows' own, a program in the other Program Files folder and a bare program name don't), then real shortcuts in a scratch folder: one found, removed and put back by Undo. The PC's own shortcuts are only read.
  78. Drive temperature from made-up answers, then the real NVMe drives (reading only); a temperature read without administrator isn't saved as a check; Live graphs' numbers as a file in two number styles, and the SSD's row.
  79. Internet use: made-up entries like Windows gives them become programs (an old version counts with today's, a drive's number isn't mixed up with a longer one), a count that's too low is said, the window keeps the order you picked; then Windows' real numbers (reading only), or a plain "no numbers here".
  80. Test screen, sound and mic: the left sound is only left, the WAV is valid, and silence, hardly anything, good and too loud are told apart on made-up samples; every screen picture draws. Nothing is played or recorded.
  81. Copy my setup: what a file holds (never the Recycle Bin's tick or anything private), what someone else's file can't change, what isn't ticked for you, which ticks differ, and Undo. The switches are stand-ins and no Windows setting changes.
  82. Speed test: the work gives its known answer, a small test file (24 MB) is written, read and gone again, also when it's stopped half-way; saved results, comparing only like with like, each kind of drive's own measure, and the window with made-up results. How fast the PC is isn't judged.
  83. Stress test: the verdicts with made-up readings (steady, a sprint first, too hot, unknown speed, too short, wrong answers), a real run of under a second without mistakes, a planted mistake that's found, the sign of a PC that switched off, and the window with a 2-second test.
  84. Start-up watch, with made-up lists: the first look only remembers; updates, our own tasks and what the user did here aren't news; new ones and ones that turned themselves back on are told once. Windows checks the scheduled task without registering it, and no notification is shown.
  85. Back up my files, with real files in a scratch folder: the first backup copies everything with the same bytes and dates (paths over 260 characters, other alphabets, empty and read-only files), the second one nothing; a changed file's earlier copy is kept, a deleted one stays in the backup; a file in use is reported and copied the next time; too little room, a drive that isn't there or gets pulled out, and stopping in the middle of a big file leave nothing half; Put files back only adds what's missing; a drive with another letter is found; a strange note in a backup can't write anywhere else;
  86. The weekly backup (not set up, not connected, one reminder every four weeks, connected), what the Backup check makes of your own backup, and the window: backing up, asking before putting back, folders and places it refuses. The person's own folders and drives aren't touched;
  87. Keyboard and mouse test, with made-up presses: quick presses and held keys are fine, a key or button that presses itself twice is caught, keys that share a code aren't mixed up, AltGr doesn't light up Ctrl, and holding Esc closes it;
  88. Small screens: all windows open on a screen of 1024 x 540 with every button in sight and room for their list, and closing one while it still reads gives no error.
  89. Move a folder, with real files and links in a scratch folder: every file with the same bytes and dates in its new place, the link leading there, the old copy kept; back at once with the old copy, or with everything changed since once it's gone; a backup of the folder around it still has the moved files; a file in use, Stop, a link inside and a power cut at each step leave the folder whole and no half copy; Free the space is refused when the folder isn't where the list says; the folders it never moves; the window from pick to freed space.
  90. Who's on my network, from made-up answers: which addresses are asked and which name servers never are, names from Cast, UPnP, address books and Windows PCs, 40,000 broken answers, what's new and what's gone, own names, two homes. Nothing is asked in the real network.
  91. Mini view: the numbers, no focus and no taskbar button, a steady width, back from a screen that's gone, and the big window returning.
  92. Turn off later, with stand-ins for the clock, the internet and the last step: when it's due, Cancel in the last minute, a time the PC slept through, and once only. Nothing is ever turned off: `Power.cs` is locked until the normal window opens, and no test calls it, not even to see that it's locked.
  93. Text that can be read: every window in the current theme, and buttons, tick boxes, lists and the search box switched on and off. What's drawn is measured, not only the colors asked for.
  94. Controller test, with made-up controllers: a stick that rests in the middle, a bit off or far off, one that was moved during the check, one plugged in later, and a controller that isn't from Xbox. It never leaves one shaking.
  95. Webcam test, with a made-up webcam: a good, dark, black, stuck and slow picture, why it can't be used, and that it's let go when the window closes. The PC's own webcam is never started.
  96. Graphics card test, drawn by Windows' own software so it also runs where there's no card: the sums are right, slowed by heat, too hot, wrong sums, a card that's lost, and closing the window halfway.
  97. Motion test: pictures per second from made-up times, and the screen's own rate.
  98. Who made a device (made-up and unknown addresses have none), and the hourly alerts, with stand-ins for the task: a new device is told once and only in a network that's known, which drives are almost full, and once a week at most.
  99. Internet speed, with made-up answers: the slow start doesn't count, what a speed is enough for, earlier results, an error and Stop. Nothing is downloaded.
  100. Ping to game servers, with made-up times: near, fair, far, lossy, and a place without an address.
  101. Wi-Fi around me, with made-up networks: channels and widths, 20,000 broken announcements, a crowded channel, a good one, a weak signal, and no Wi-Fi.
  102. Game boost, with made-up apps: what may be chosen, one that asks to save, one that only hides, one that updated itself, opening them again after the game, by hand, in another copy and after the PC restarted. Nothing real is closed or opened.
  103. Pictures per second in the Mini view, from made-up events: each program's own ones, once.
  104. Similar photos, made here: a smaller, a brighter and a PNG copy are found and a different picture isn't; shots of a moment only when asked for; one of each group always stays. Nothing goes to the real Recycle Bin.
  105. Older versions, from a made-up backup: a changed and a deleted file, never saved over anything, and no backup.
  106. Sort my Downloads, in a scratch folder: what stays, never over another file, and everything back.
  107. Delete for good, on files made here: what's refused, files in use or with a second name stay whole, what's written over is random. The free space part fills only a few megabytes.
  108. Get this PC ready to sell: the ticks are remembered.
  109. Before and after, from made-up scans: better, worse, the same and not measured, damaged lines, and the page it saves.
  110. The icon by the clock: every line of its menu, and what turning it on and off writes, under a test key. The icon itself isn't shown.
  111. Every look: all combinations of shade and color have enough contrast.
  112. A copy installed with winget: the real file behind a link is found, and its own copies are known;
  113. What can I upgrade, the parts list in the program: every line of `assets/parts.json` is used, and every part fits something;
  114. a parts list that's rubbish, cut off or of a later kind is refused, and a name with a web address or a new line is left out;
  115. the newest of three parts lists (in the program, kept from last time, online), with a stand-in for the download: no internet, a sign-in page instead of the list, a wrong date, a damaged file;
  116. processors, boards and graphics cards known by the names Windows gives them;
  117. the advice for ten kinds of PCs, from 2011 to 2025, laptops, a small office PC and one nothing is known about;
  118. what's free comes first: memory, a screen and a network cable below what they can do;
  119. a thousand PCs put together by chance: never a part that doesn't fit, never two best ones, no broken text;
  120. the page: each part's explanation, the use you choose, a search with only the product's name (no browser opens) and the text to copy;
  121. Check a part I found: about 60 ads as people write them, in English and Spanish, and things that aren't a PC part;
  122. everything the advice offers can go on the shopping list and is judged the same there, for ten kinds of PCs and three uses, and the number of cores worked out from a processor's name;
  123. does it fit: a part on a PC, from "fits" to "too big for this PC";
  124. several parts together: a weak power supply, a board and a processor or memory that don't belong together, two cards;
  125. 1,500 ads put together by chance, odd characters and very long text: no error, no broken text, and quick;
  126. the shopping list that's kept: ticks, the most it holds, and an odd line in it;
  127. the page to print: every part and answer is in it, and nothing from an ad can run in it;
  128. both windows, pressed and ticked: what they say, adding, taking off and an empty list. No browser opens;
  129. the buttons for the list on the upgrade tab, also when the list is full;
  130. "Why is it slow?" and the Gaming check-up lead to the part that helps, and stay quiet when no part would;
  131. Fill in my parts: watts read from a number or a power supply's name;
  132. with the watts filled in, the power supply gets a real answer and a card that needs more says so; a corrected part counts until Windows sees another one; the advice still holds for ten kinds of PCs;
  133. its window: what it understood, parts that don't go together, and what's kept;
  134. the buttons that lead to it;
  135. prices: every price in the file is read, and nothing is shown without prices or when they're a year old;
  136. what a list costs together, and the amount read from an ad (not pounds, euros or pesos);
  137. a fair, a suspicious and a too high price;
  138. Will my games run: every game in `assets/games.json` is read and names parts that are known, and other spellings find it;
  139. a better part never makes a verdict worse; ray tracing, a sharp screen and an unknown card count;
  140. what makers write on Steam, read by the program, and a damaged list;
  141. its window, with stand-ins for this PC's games and for Steam: it asks only when told to, and says so when there's no answer;
  142. the heads-up for a better part: told once, not for a PC that's better already, and a price that falls;
  143. it's off until turned on, once a day, and later again when there's no internet. No notification is shown and no task is made;
  144. All tools: every tool has a name, a picture and an id of its own that never changes;
  145. the stars: on, off, moved, a full row, Simple mode, and a tool of a later version that isn't known here;
  146. the All tools window and the row on the Overview, also in a low window;
  147. every tool on the Repair page has its card in one of the tabs;
  148. parts by name: every power supply in the list is known by its name, with its watts;
  149. two power supplies with the same watts aren't the same one, and a number alone asks for the brand and the model;
  150. coolers, cases and the part numbers of memory;
  151. Fill in my parts asks only for what the list doesn't know;
  152. how much faster: a better part never makes a PC slower, and the slowest part decides;
  153. every offer for the made-up PCs has a number that makes sense, and one that doesn't fit has none;
  154. Try parts together: several at once, and what's still missing is added;
  155. with what's added, every new processor works in the made-up PCs;
  156. Compare parts, for every made-up PC;
  157. Plan a new PC: every plan fits together, stays within the money, and more money never gives a slower PC;
  158. its window, what it prints, and what it says when the money isn't enough;
  159. Download drivers: a device without a driver comes first, NVIDIA's answer is read right and only NVIDIA's own addresses are taken (made-up answers, nothing is asked), and the tab opens the maker's page;
  160. Is my PC as fast as it should be: right numbers pass, half the speed is told with what helps, and unknown parts aren't judged;
  161. a used PC from an ad: a fair price, too much, too little, too old, a laptop; memory without the word memory; no part is worth more used than new;
  162. laptops: every kind is complete and within the money, and a good offer, a slow one and a dear one are told apart;
  163. prices in another currency: dollars stay in front, the rate is read once a day, and the last one is kept without internet;
  164. price history: each price once, broken lines skipped, cheaper or dearer, and what's on the shopping list is in the monthly summary;
  165. several plans for a new PC: kept, replaced, compared;
  166. a new part and the case on the shopping list;
  167. record a game: what held it back, heat, memory, stutter, and the file it's kept in;
  168. it starts with a game and not with a browser, waits on the desktop and ends with the game (a made-up game);
  169. suggested settings for every game, and a faster PC never gets lower ones;
  170. saved games: found, copied and put back in throwaway folders, and a harmful file can't put anything elsewhere;
  171. the shader cache of one game only;
  172. bookmarks and app settings, never passwords or cookies (a made-up browser);
  173. the jobs in steps, for every made-up PC;
  174. the USB check, from made-up answers of a hub;
  175. the backup test: same, changed, deleted, damaged and unreadable files;
  176. the Wi-Fi code, read back by a small reader in the test; the password is made up and never in the log;
  177. websites that may send notifications (made-up settings of a browser);
  178. good and bad links;
  179. good and bad files;
  180. the monthly summary, and that it's told once a month at most;
  181. whether the PC gets warmer;
  182. renaming, names that can't be, a swap, and undoing it, in a throwaway folder;
  183. smaller photos: size, date and the original;
  184. somebody else's report, also one made to do harm;
  185. the guides and their drawings;
  186. bigger text on small and big screens;
  187. all the new windows in a low window of 1024 × 540, with readable colors and names for screen readers;
  188. the new tools are found by the words people type;
  189. what's wrong: every answer has steps, every button opens something, and nothing is a dead end;
  190. what people type is understood, in both languages;
  191. typing, picking an answer and going back;
  192. the simple mode, with the worst three first;
  193. installing, and a second time as an update, in a throwaway folder and key;
  194. removing only what it put there, and keeping somebody's own file and the settings; with the settings, only its own folder goes and no link is followed;
  195. which folders it may be installed into;
  196. the help file: names, folders, addresses, accounts and serial numbers are taken out;
  197. the help file goes out and comes back whole; other pages, halves and endless texts are refused;
  198. upgrade or buy new: a sensible answer for a good, an old and an empty PC, and for every amount;
  199. its window, with one clear answer;
  200. old parts are never dearer than new ones;
  201. the BIOS guide: whole steps for every PC, and the warning only for the Intel processors that wear out;
  202. games that need Secure Boot, TPM and the like, on PCs with and without them;
  203. the steps to turn those on, in an order that keeps Windows starting;
  204. screens: too slow, not sharp, on the wrong chip or cable;
  205. the counter in the corner: the mouse goes through it, and it stops for good;
  206. repairing Windows and keeping everything: when the short way is there, and what to do first;
  207. a scam: programs for remote control are found, and the most urgent step comes first;
  208. a lost file: words, endings, times and accents, and the notes of the Recycle Bin;
  209. finding by name, kind, size and age, and stopping when told to;
  210. which program opens what, also one that's gone;
  211. empty folders: the topmost ones, hidden and special ones left alone, and “Put them back”;
  212. the lists of parts, prices and games are complete, and the tools of 3.2 are found by the words people type;
  213. record a game: loading screens don't count, a game's own limits are recognised (also one for the menu and one for the match), and a game whose speed wanders isn't mistaken for one;
  214. record a game: loading and the time behind another window stay out of the slowest pictures, and the file says so;
  215. best settings: too much, too little, too hot, memory full, a slow processor, a crash and a limit are told apart, and the menu doesn't count;
  216. best settings: a game's own file is found (a made-up one), only the right lines change in it, undoing brings it back letter by letter, and with an upscaler that comes first;
  217. best settings: on 72 made-up PCs, playing and changing ends where it's just right, whatever each setting really costs;
  218. best settings: the window says what to change, sets it, puts it back, has words for games it can't read, and nothing to set when it's right;
  219. my games: with Epic's newer launcher (installed for one user) the games are found in Windows' own list of programs, once each;
  220. best settings: Fortnite (a made-up file) keeps what's set also after its start, gets all settings with DirectX 12 when it should be beautiful, is noticed when it changes something back, and ends just right on made-up PCs;
  221. best settings: after “Set it for me” the next match is measured by itself (with a stand-in), again when it wasn't enough (also with the window closed), not after Stop, and the first ten minutes in a new mode don't count;
  222. faster pc: on a made-up PC the right things are ticked, unknown ones aren't, protection, sound, VPN and anti-cheat are never offered, and all of it is in both languages;
  223. faster pc: what's ticked is done (by stand-ins) and all of it undone, one refusal doesn't stop the rest, and in a test the real switches do nothing;
  224. faster pc: the tab ticks, does, undoes and explains, also without administrator and in a small window, and “Best settings” works as a tab;
  225. faster pc: the switch for windowed games changes only its own part of the text (in a test key), and start-up times before and after are compared;
  226. best settings: picking another goal shows right away what to set, also when the last match was too short to count; it sets it (made-up files), leads back exactly to what was just right for that goal, leaves the two settings Fortnite sets itself alone, and “Put the old settings back” goes back one step only;
  227. best settings: while the game is open, “Set it for me” waits and sets it when the game is closed, starting from what the game wrote then; another goal calls it off;
  228. recordings: dips are found and explained: another program, the card, heat, the memory, the game itself or waiting; marks too, and older versions can still read them;
  229. while a game is recorded, what else is busy is noted every second, with the driver, Windows and the settings;
  230. slower or faster since an update of the driver, Windows or the game is told, and two recordings can be compared;
  231. one key while playing starts a recording and marks bad moments; it's off until one is picked;
  232. why does this game crash: the reason in plain words, from Windows' notes and the game's own, with steps that fit;
  233. ready when a game starts: headset, microphone, HDR and silence come on with a game and go back after it, also after a crash;
  234. on my phone: off at first, only for the home network and with the secret address, shows the numbers, and can only start, stop and mark;
  235. set it for me also in Call of Duty, League of Legends, Halo Infinite and Rocket League: only the lines their menus have, and back again;
  236. ready for the worst: backup, key, repair menu and a second way in are looked at, and the page to print has room for what's written by hand;
  237. Windows changed it back: only what was set here and isn't any more, set again or left with one click;
  238. block a program from the internet: only in Windows' firewall, never Windows' own programs, and only our own rules are deleted;
  239. what does this error mean: codes in any form, small numbers, devices, blue screens and Windows' own sentence;
  240. remember my desktop icons: put back for each arrangement of screens, also by itself after a game, and never moved in a test;
  241. keep the PC awake: until a time, a download or a program is done, and Windows is let go afterwards;
  242. exact screens and laptops: read in ads, priced, and the right ones for the money, the use and the graphics card;
  243. where to buy: only the shop's own search, by country, and nothing in the address that pays anybody;
  244. make my PC quieter: what's busy, how the fans are set and the steps for a desktop or a laptop;
  245. find a tool: the new ones of 3.3;
  246. all new windows of 3.3 fit a small screen, with every button in sight and every text readable;
  247. lists: every column gets the room its words need, and what doesn't fit goes on in the next line;
  248. picking by dragging, with the mouse messages Windows sends: rows, tick boxes, up from the empty space, and one click for all the picked rows;
  249. tidy pages: the settings on four tabs, nothing cut off or covered, all lists allow several rows, and "More" menus are searched too;
  250. a screen set to its best: what would be better, a try that goes back without an answer, and undo in History (no real screen is switched);
  251. hints: whether HDR is worth it on each screen, and a network that Windows treats as public;
  252. several picked changes are undone after one question, the newest first;
  253. the windows for parts, games, tools and screens: every word in sight;
  254. Windows' own tools read right when they answer in German, Spanish, French, Japanese, Korean and more;
  255. dates, numbers and letters in every region Windows knows (about 600);
  256. scripts, the country and the letter of the Windows drive don't depend on the region;
  257. more than thirty kinds of PC, from a Core 2 Duo to ARM, a handheld, a Mac, a virtual PC and one Windows says nothing about: every advice is right and nothing fails;
  258. shortcuts named in any language, in a folder named in any language, are read and made, and the real ones read the same as Windows' older way reads them;
  259. which games have DLSS, FSR or XeSS, read from made-up game folders, and the advice for each kind of card;
  260. which games gain from another drive, and why others don't (nothing is moved);
  261. shared game settings: readable, whole again after a chat has torn them, only the game's own steps taken, undone in History;
  262. what empties the battery, from a made-up list of Windows;
  263. how worn a battery is, its years, and each maker's way to stop at 80%;
  264. USB sticks in memory: real, both kinds of fakes, damaged, full, locked and unplugged ones (no drive is written to);
  265. text read from a drawn picture, if Windows has a reader on this PC;
  266. the cable for a screen, by size, rate and graphics card;
  267. undo everything: newest first, files only when ticked (with stand-ins);
  268. reports: nobody's name in them, and exactly what was shown is sent (to a stand-in);
  269. all my PCs: a shared folder with two PCs, without anybody's name;
  270. every tool is explained in both languages, with the buttons' own names;
  271. find a tool: the new ones of 3.4;
  272. it runs as the PC's own kind of program (ARM64 on a Snapdragon);
  273. all new windows of 3.4 fit a small screen;
  274. changes made right after each other each have their own number, and all can be undone;
  275. a registry key is only deleted once its copy is there, and a copy that fails is tried again.

  The registry parts use `HKCU\Software\CantosPCTuner-SelfTest`, which is deleted afterwards. GitHub Actions runs the self-test on every build.
- `CantosPCTuner.exe --report <file>` runs the full scan and writes it to a text file.
- `CantosPCTuner.exe --leftovers <file> <name>` is a dry run of the leftover finder for programs matching *name*.
- `CantosPCTuner.exe --leftover-folders <file> [--root <folder>] [--startup <folder>]` is a dry run of **Programs → Leftover folders**: what it would offer, what it lists but won't let you tick, and each folder it leaves out because something still points into it, with what that is (a start-up entry, a Startup-folder shortcut or script, a shortcut, a scheduled task, a service, a running program) and the path it names. `--root` scans one more folder, `--startup` reads one more folder the way it reads the Startup folders, so a stand-in can be tested without changing the PC's start-up.
- `CantosPCTuner.exe --help-data <file>` writes what “How it works” says about every tool, in the program's language, for the web page (`tools\web\make-help.py`)
- `CantosPCTuner.exe --snapshot <folder> [--size 1280x700] [--scan-disk]` saves a picture of every page, the extra tabs (Disk space, Set up a PC, Security, Start-up apps), the right-click menu on Programs and Start-up apps, Find a tool (its matches for a word, and where a match leads), Settings → Look, three pages in Simple mode, the details panel beside five lists (at 1440x800, since it steps aside at 1280), the welcome note, the score history, Overview → Open on up to three findings (each opens its page with the item selected), Running now, Programs' "Not opened in 6 months" filter and Leftover folders, Repair's Restore points and DNS server windows (restore points list only as administrator) and the DNS speed test (it sends a few look-ups; nothing changes), and the error window (with a test error), then runs the `--dpi-test` steps into the same folder, optionally at a window size. With `--scan-disk` it scans the first drive instead.
- `CantosPCTuner.exe --offline-test <folder> [files…]` saves a few runtime installers into *folder* and checks their signatures and quiet-install switches. It installs nothing.
- `CantosPCTuner.exe --startup-watch` is what the sign-in task of **Settings → Alerts** (new start-up apps) runs: it compares the start-up apps with the list in the data folder, shows a notification if there's something new, and closes. It changes no start-up app.
- `CantosPCTuner.exe --watch` is what the hourly task of the network and drive alerts in **Settings → Alerts** runs: it looks, shows a notification if there's something new, and closes.
- `CantosPCTuner.exe --tray` is the icon by the clock. It isn't a test: its menu does the real things.
- `CantosPCTuner.exe --notify-test` shows the weekly maintenance notification with test text. It changes nothing.
- `CantosPCTuner.exe --dpi-test <folder>` opens the window off-screen and sends it the message Windows sends when it moves to a 150% monitor and back, saving pictures and a list of every control's size at each step. Both lists at 100% should match.
- `--no-elevate` skips the administrator prompt. `--auto-clean` is what the weekly maintenance task runs.

## Environment variables

| Variable | What it does |
|---|---|
| `CANTOSPCTUNER_DATA=<folder>` | Keeps settings, History, backups, the score history and the action log in *folder* instead of `%LOCALAPPDATA%\CantosPCTuner`. |
| `CANTOSPCTUNER_OFFLINE=1` | Acts as if there's no internet. |
| `CANTOSPCTUNER_THEME=light` or `dark` | Overrides Windows' mode and Settings. |
| `CANTOSPCTUNER_LANG=en` or `es` | Overrides Windows' language and Settings. |
| `CANTOSPCTUNER_KIND=Arm64` or `X64` | Check 272 fails when the program runs as another kind. GitHub's test PCs set it. |
| `CANTOSPCTUNER_LANGLOG=<file>` | Writes every English text that was shown without a Spanish translation to *file*, one per line. Use it with `CANTOSPCTUNER_LANG=es` and `--snapshot`. |

## Spanish

Text is written in English in the code. `L.T("…")` looks up the Spanish in `src/LangEs.cs` and falls back to the English; `L.F("Removed {0} items", n)` does the same for text with values in it, so the Spanish can put the values where its grammar needs them. The shared helpers (buttons, labels, check boxes, column headers, tabs, the status line, questions and messages) translate their text themselves. Grid columns marked with `Ui.Tr(...)` translate the text in their cells.

To add or change a text:

1. Write the English through one of those helpers, or `L.T` / `L.F`. Don't build sentences by joining pieces: use one `L.F` format so the Spanish can reorder it.
2. Add the pair to `src/LangEs.cs`: the English exactly as written in the code, then the Spanish (Latin American, informal "tú"). Keep the same `{0}` values and `\n` line breaks.
3. Run the self-test with `CANTOSPCTUNER_LANG=es` (check 19 catches mismatched values and line breaks; the checks that judge the upgrade advice by its English words are left to the English run), then `--snapshot` with `CANTOSPCTUNER_LANG=es` and `CANTOSPCTUNER_LANGLOG` set, and read the log for anything still in English.

Spanish runs about a quarter longer than English, so check the pictures for text that's cut off. Notes under lists (`Ui.Hint`) and tool cards grow to fit; buttons and column headers don't.

## Example

```powershell
$env:CANTOSPCTUNER_DATA = "$env:TEMP\pctuner-test"; New-Item -ItemType Directory -Force $env:CANTOSPCTUNER_DATA | Out-Null
Start-Process bin\CantosPCTuner.exe -ArgumentList "--selftest `"$env:TEMP\selftest.txt`"" -Wait
Get-Content "$env:TEMP\selftest.txt"
```

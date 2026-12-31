using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCTuner
{
    // One place in the conversation of "What's wrong?": a question with answers to pick, or an answer with what to do.
    class AskNode
    {
        public string Id, Title, Words = "", Look;                  // Title: the topic or the answer. Words: how people say it, in English and Spanish without accents. Look: which of the check's findings belong here
        public string Ask; public List<KeyValuePair<string, string>> Options = new List<KeyValuePair<string, string>>();   // answer → next place
        public string[] Steps = new string[0], Go = new string[0];  // Go: "tool:id", "page:key:tab|Button", "url:address|Button"
        public bool Topic; public bool End { get { return Ask == null; } }
    }

    // What to ask and what to answer. Everything is in here; nothing is looked up online.
    static class AskBook
    {
        static List<AskNode> all;
        public static List<AskNode> All { get { return all ?? (all = Build()); } }
        public static AskNode Get(string id) { return All.FirstOrDefault(n => n.Id == id); }

        static List<AskNode> Build()
        {
            var l = new List<AskNode>();
            Action<string, string, string, string, string[]> q = (id, title, words, ask, options) => l.Add(new AskNode { Id = id, Topic = title != null, Title = title, Words = words ?? "", Ask = ask, Options = options.Select(o => { int i = o.LastIndexOf('>'); return new KeyValuePair<string, string>(o.Substring(0, i), o.Substring(i + 1)); }).ToList() });
            Action<string, string, string, string, string[], string[]> a = (id, title, words, look, steps, go) => l.Add(new AskNode { Id = id, Title = title, Words = words ?? "", Look = look, Steps = steps, Go = go });
            Func<string[], string[]> s = x => x;

            // ---- Slow ----
            q("slow", "My PC is slow", "slow sluggish laggy takes forever performance speed lento lenta tarda demora despacio rendimiento", "When is it slow?", new[] { "All the time>slow-since", "When it starts>slow-start", "Only on websites>slow-web", "Only in games>games", "After it has been on for a while>slow-heat" });
            q("slow-since", null, null, "Since when?", new[] { "It got slow in the last days or weeks>slow-new", "It has always been like this, or it got worse over the years>slow-old" });
            a("slow-new", "Something changed lately", "suddenly update became slower de repente actualizacion", "startup overview", s(new[] { "Open “What changed?” and look at what was added since it was still fast. A new program that starts by itself is the usual reason.", "Then open “Why is it slow?”: it shows what holds the PC back right now.", "Windows works in the background for an hour or two after a big update. Leave the PC on and see whether it gets better." }), new[] { "page:changes|What changed?", "page:slow|Why is it slow?", "tool:running" });
            a("slow-old", "The PC itself is the limit", "old computer years antigua vieja anos", "thispc overview", s(new[] { "Start with a tune-up: it cleans, stops what you don't need and costs nothing.", "Is Windows on a hard disk? Then an SSD makes the biggest difference of all. Next comes memory, when there's less than 16 GB.", "“What can I upgrade?” says which part is worth it in this PC, and what it costs about." }), new[] { "page:tuneup|Tune up", "tool:upgrade", "tool:as-fast" });
            a("slow-start", "Fewer programs at the start", "boot startup starting logon long arranque inicio encender arranca", "startup", s(new[] { "Turn off the programs that don't have to start with Windows. They still open when you click them.", "A full Windows drive also slows the start down. Keep at least 15% of it free.", "Is Windows on a hard disk? An SSD brings the start from minutes to seconds." }), new[] { "page:startup:0|See start-up apps", "tool:cleaner", "tool:upgrade" });
            a("slow-web", "The browser or the internet", "browser chrome edge firefox tabs page loading navegador pestanas pagina carga", "security", s(new[] { "Close tabs you don't need: each one takes memory.", "Look at the browser's extensions and remove those you don't know or don't use.", "Is it slow in another browser too? Then it's the internet, not the browser." }), new[] { "page:security:1|See the browser extensions", "tool:net-check", "tool:net-speed" });
            a("slow-heat", "Heat, or memory that fills up", "gets slower after hours heats con el tiempo despues de horas", "thispc disk", s(new[] { "Restart the PC. If it's fast again and gets slow later, a program is filling the memory: “Running now” shows which one.", "Listen to the fans. When they get loud as the PC gets slow, it's too warm. Clean the dust out, and don't put a laptop on a blanket.", "The stress test shows within minutes whether the processor slows down from heat." }), new[] { "tool:running", "tool:warmth", "tool:speed" });

            // ---- Internet ----
            q("internet", "The internet doesn't work well", "internet wifi wi-fi network connection web online router offline red conexion linea sin", "What do you notice?", new[] { "Nothing opens at all>net-others", "It's slow>net-slow", "It drops and comes back>net-drops", "Only one website doesn't open>net-site", "The Wi-Fi isn't in the list, or there's no Wi-Fi at all>net-nowifi", "I don't know the Wi-Fi password>net-password" });
            q("net-others", null, "no internet nothing opens sin internet no abre nada", "Do a phone or TV in the same Wi-Fi have internet right now?", new[] { "Yes, only this PC doesn't>net-pc", "No, nothing does>net-router", "I don't know>net-check" });
            a("net-check", "Let the PC find out", null, "repair", s(new[] { "The internet check needs 5 seconds. It says whether it's this PC, the Wi-Fi, the router or your provider." }), new[] { "tool:net-check" });
            a("net-pc", "It's this PC", null, "drivers repair", s(new[] { "Look at the bottom right: is airplane mode on, or is it in another Wi-Fi?", "Restart the PC. That fixes most of these.", "Do you use a VPN or a second antivirus? Turn it off for a try.", "Still nothing? Run the internet check, and then “Fix network problems” under Repair." }), new[] { "tool:net-check", "tool:net-reset", "tool:dns-flush" });
            a("net-router", "It's the router or the provider", null, null, s(new[] { "Pull the router's power plug, wait 30 seconds and plug it in again. Give it 5 minutes.", "Still nothing? Look on your phone, with its own internet, whether your provider has an outage, or call them.", "The internet check shows how far it gets, which helps the person on the phone." }), new[] { "tool:net-check" });
            a("net-slow", "Slow internet", "slow internet speed download buffering internet lento velocidad descarga", null, s(new[] { "Measure it first, and compare with what you pay for.", "Is it fast near the router and slow in your room? Then it's the Wi-Fi: try the 5 GHz network, another channel, or a cable.", "Look whether a program is downloading at the same time." }), new[] { "tool:net-speed", "tool:wifi", "tool:net-use" });
            a("net-drops", "Internet that comes and goes", "drops disconnects cuts out intermittent se corta desconecta se cae", "drivers", s(new[] { "Let “Watch my internet” run while you use the PC. It writes down every drop and where it came from: that tells you whom to call.", "Only on Wi-Fi? Look for a quieter channel, and get the newest Wi-Fi driver from the PC maker's page.", "With a cable? Try another one. A loose clip is enough." }), new[] { "tool:net-watch", "tool:wifi", "tool:part-drivers" });
            a("net-site", "One website that doesn't open", "website page site error certificate pagina sitio web no abre", null, s(new[] { "Does it open on your phone without Wi-Fi? If not, the website itself is down. Wait.", "Try another browser. If it opens there, clear the first browser's cache or turn its extensions off.", "Flush the DNS cache: it forgets an old address.", "Does it warn about a certificate? Look at the date and time at the bottom right. A wrong clock does that." }), new[] { "tool:dns-flush", "page:security:1|See the browser extensions", "tool:trouble" });
            a("net-nowifi", "Windows doesn't see the Wi-Fi", "no wifi missing not showing adapter no aparece wifi no hay", "drivers", s(new[] { "Is airplane mode on? Look at the bottom right. Some laptops also have a key or a switch for it.", "Turn the PC off all the way, wait a minute and turn it on again. A Wi-Fi card can hang.", "Get the Wi-Fi driver from the maker's page. Without internet on this PC, use a phone: a USB cable and “USB tethering” gives the PC internet for that." }), new[] { "tool:part-drivers", "tool:devmgmt", "tool:net-check" });
            a("net-password", "Your own Wi-Fi password", "forgot wifi password contrasena clave del wifi olvide", null, s(new[] { "This PC knows it when it was in that Wi-Fi before. It can also show a code that guests scan with their phone.", "Never been in it? It's on the sticker under the router." }), new[] { "tool:wifi-code" });

            // ---- Sound ----
            q("sound", "No sound, or bad sound", "sound audio speakers headphones headset volume quiet mute sonido parlantes bocinas altavoces audifonos auriculares volumen no se oye", "What happens?", new[] { "I hear nothing at all>sound-none", "It crackles or stutters>sound-crackle", "It comes out of the wrong speaker or headset>sound-wrong", "The others can't hear me>sound-mic" });
            a("sound-none", "Nothing to hear", "no sound silent sin sonido", "drivers", s(new[] { "Click the speaker at the bottom right. Is it muted, and is the right device picked? Windows often switches to a screen or a headset that has no sound.", "Play something in another program, to see whether it's only one of them.", "Press the one-click fix for sound: it restarts that part of Windows.", "Headphones: try another socket. On a desktop PC the green one at the back is the right one." }), new[] { "tool:trouble", "tool:try-out", "url:ms-settings:sound|Open sound settings" });
            a("sound-crackle", "Crackling sound", "crackling popping stutter distorted cruje chasquidos entrecortado", "drivers", s(new[] { "Bluetooth headphones? Charge them, and stay closer to the PC. In a call they always sound worse, because they also send your voice.", "Plug a USB headset into another port, straight into the PC and not into a hub.", "Get the sound driver from the maker's page." }), new[] { "tool:part-drivers", "tool:usb-check" });
            a("sound-wrong", "Pick where the sound goes", "wrong speaker output hdmi monitor salida equivocada", null, s(new[] { "Click the speaker at the bottom right, then the arrow next to the volume, and pick your device.", "For one program only: Sound settings, Volume mixer. There every program can have its own." }), new[] { "url:ms-settings:sound|Open sound settings", "url:ms-settings:apps-volume|Open the volume mixer" });
            a("sound-mic", "The microphone", "microphone mic can't hear me voice microfono no me oyen no me escuchan", "drivers", s(new[] { "Many headsets have a mute button on the cable or the ear cup. Look there first.", "Windows can forbid the microphone to programs. See that it's on, also for the program you use.", "Pick the right microphone in the program itself, like Discord, Teams or Zoom.", "The test shows whether Windows hears you at all." }), new[] { "url:ms-settings:privacy-microphone|Open microphone permissions", "tool:try-out" });

            // ---- Picture ----
            q("screen", "Something's wrong with the picture", "screen monitor display picture black flicker resolution blurry colors dots pantalla imagen negra parpadea borrosa colores resolucion", "What do you see?", new[] { "The screen is black, but the PC runs>screen-black", "It flickers, or goes black for a moment>screen-flicker", "Everything is too big, too small or blurry>screen-size", "Stripes, dots or wrong colors>screen-dots", "The second screen isn't found>screen-second", "Movement doesn't look smooth>screen-smooth" });
            a("screen-black", "A black screen", "black screen nothing on screen no signal pantalla negra sin senal", "drivers", s(new[] { "Press Windows + Ctrl + Shift + B. The PC beeps and starts the graphics driver again.", "Press Windows + P and Enter twice: the picture may be on another screen.", "Look at the cable, at both ends. It goes into the graphics card, not into the motherboard, when the PC has a card.", "Does it stay black after waking up? Hold the power button for 10 seconds, start again, and get a new graphics driver." }), new[] { "tool:gpu-clean", "tool:part-drivers", "tool:screens" });
            a("screen-flicker", "Flicker", "flicker flashing blinks parpadeo titila parpadea", "drivers", s(new[] { "Try another cable. For 144 Hz and more, old HDMI cables are too slow.", "Does everything flicker, also Task Manager? Then it's the driver: clean it out and put a new one in.", "Does only one program flicker? Update that program." }), new[] { "tool:gpu-clean", "tool:screens", "tool:motion" });
            a("screen-size", "Size and sharpness", "text too small zoom scale letra pequena grande tamano escala", null, s(new[] { "In the display settings, pick the resolution that says “Recommended”.", "Set “Scale” to make everything bigger without making it blurry.", "Only this program too small? Its own text size is in Settings, Look." }), new[] { "url:ms-settings:display|Open display settings", "tool:screens" });
            a("screen-dots", "Dots, stripes or wrong colors", "stripes lines dead pixel colour artifacts rayas lineas puntos pixel colores raros", "drivers", s(new[] { "Try another cable and another socket first.", "Take a screenshot (Windows + Shift + S) and look at it on a phone. Are the stripes in it? Then it's the graphics card or its driver. Not in it? Then it's the screen or the cable.", "Stripes already before Windows starts mean that a part is broken." }), new[] { "tool:try-out", "tool:gpu-test", "tool:gpu-clean" });
            a("screen-second", "The second screen", "second monitor not detected extend hdmi projector tv segundo monitor no detecta proyector", "drivers", s(new[] { "Press Windows + P and pick “Extend”.", "Is the screen set to the right input? Its own buttons do that.", "USB-C to HDMI: not every USB-C port can send a picture. Try the one with a lightning or a DP sign.", "Both screens go into the graphics card, not one of them into the motherboard." }), new[] { "url:ms-settings:display|Open display settings", "tool:screens" });
            a("screen-smooth", "A screen below its speed", "hz refresh rate 144 60 smooth fluida fluido frecuencia", null, s(new[] { "Windows often leaves a fast screen at 60 Hz. “Check my screens” shows what each one could do, and why it doesn't." }), new[] { "tool:screens", "tool:motion" });

            // ---- Games ----
            q("games", "A game doesn't run well", "game games fps lag stutter steam fortnite minecraft gaming juego juegos tirones cuadros traba", "What happens?", new[] { "It stutters, or has too few pictures a second>game-slow", "It closes or freezes>game-crash", "It doesn't start at all>game-start", "The others jump around, or I get kicked out>game-online", "The controller doesn't work>game-pad" });
            a("game-slow", "Too slow for this game", "low fps frames stuttering pocos fps", "gaming thispc", s(new[] { "Lower shadows and ray tracing first. They cost the most and show the least.", "Record the game for ten minutes: it says what held it back, the graphics card, the processor or the memory.", "“Make my PC faster” finds what runs in the background without games needing it, and turns off what you tick." }), new[] { "tool:record-game", "tool:game-settings", "tool:faster", "tool:corner" });
            a("game-crash", "A game that closes by itself", "game crashes closes freezes juego se cierra se congela", "drivers repair", s(new[] { "Let the launcher check the game's files. In Steam: right-click the game, Properties, Installed files, Verify.", "“Crashes and freezes” shows whether it was the graphics driver.", "Turn off overclocking and overlays for a try.", "Does it happen in every game? Then test the graphics card and the memory." }), new[] { "tool:crashes", "tool:part-drivers", "tool:gpu-test" });
            a("game-start", "A game that doesn't start", "game won't start launch anti-cheat secure boot vanguard no abre el juego no inicia", "gaming security", s(new[] { "Some online games want Secure Boot and other settings of the PC. “Will this game start here?” knows which ones and looks at this PC.", "Restart the PC. An anti-cheat program often needs that once.", "Look whether your antivirus put a file of the game aside.", "Let the launcher check the game's files." }), new[] { "tool:game-start", "tool:games" });
            a("game-online", "Lag in online games", "ping lag online rubber banding kicked retraso internet juego", null, s(new[] { "Use a cable instead of Wi-Fi. Nothing helps more.", "Look which server region answers fastest, and pick that one in the game.", "Is somebody in the house uploading or watching in 4K at the same time?" }), new[] { "tool:ping", "tool:net-check", "tool:net-use" });
            a("game-pad", "The controller", "controller gamepad joystick xbox playstation drift control mando palanca", "drivers", s(new[] { "Charge it, or put new batteries in. Try it with a cable.", "The controller test shows whether Windows sees it, and whether a stick drifts.", "A PlayStation controller needs Steam or another helper in many games." }), new[] { "tool:pad", "tool:usb-check" });

            // ---- Crashes ----
            q("crash", "It crashes, freezes or turns itself off", "crash freeze hang blue screen bsod shuts down restarts off stuck se apaga se reinicia se congela se traba pantalla azul se cierra", "What happens?", new[] { "A blue or black screen with a message, then it restarts>crash-blue", "It turns itself off without a word>crash-off", "Everything stops, and only the power button helps>crash-freeze", "One program closes or hangs>crash-program" });
            a("crash-blue", "A blue screen", "blue screen bsod stop code pantalla azul codigo", "drivers repair disk", s(new[] { "“Crashes and freezes” reads what Windows wrote down, and says what usually causes that code.", "Did you put something in or install a driver just before? Take it out again, or go back to the restore point.", "Test the memory. Bad memory gives a different blue screen each time.", "Then let Windows check its own files." }), new[] { "tool:crashes", "tool:ram", "tool:sfc", "tool:bios" });
            q("crash-off", null, "turns off by itself shuts off suddenly se apaga solo de golpe", "When does it turn itself off?", new[] { "While I play or work hard>off-load", "At any time, also when I do nothing>off-random" });
            a("off-load", "Too hot, or too little power", null, "thispc drivers", s(new[] { "Open the case and blow the dust out of the fans and the power supply, with the PC off and unplugged.", "Look at the temperatures while the stress test runs. Stop it when the PC gets very loud.", "Did you put in a stronger graphics card? The power supply may be too small. “What can I upgrade?” counts it.", "Plug the PC straight into the wall, not into a full power strip." }), new[] { "tool:warmth", "tool:speed", "tool:upgrade" });
            a("off-random", "It loses power", null, "repair", s(new[] { "Look at the power cable at both ends, and try another outlet.", "On a laptop: does it only happen on battery? Then the battery is worn. “This PC” shows how much is left of it.", "“Crashes and freezes” tells a power cut from a crash.", "A desktop PC that does this again and again needs a new power supply. Back up your files before anything else." }), new[] { "tool:crashes", "page:thispc:0|Look at the battery", "tool:backup" });
            a("crash-freeze", "Everything stops", "freezes hangs not responding se congela no responde se queda pegada", "disk drivers", s(new[] { "Look at the drive's health first. A drive that fails makes Windows stop for seconds or for good.", "Is your backup fresh? Make one now.", "Then look at “Crashes and freezes”, and test the memory." }), new[] { "tool:drive-health", "tool:backup", "tool:crashes", "tool:ram" });
            a("crash-program", "One program that crashes", "program app closes not responding programa aplicacion se cierra no responde", "programs repair", s(new[] { "Update it. That fixes most of these.", "Remove it completely, together with its leftovers, and install it again.", "“Crashes and freezes” shows how often it happened and which file was to blame." }), new[] { "tool:app-updates", "tool:crashes", "tool:uninstall" });

            // ---- Doesn't start ----
            q("nostart", "The PC doesn't start", "won't start turn on boot dead no power bitlocker no enciende no prende no arranca no inicia", "This one is running, so it's another PC, or it happens now and then. How far does it get?", new[] { "No light, no sound, nothing>start-dead", "Lights and fans, but no picture>start-nopic", "The maker's logo, but Windows doesn't come>start-boot", "It asks for a BitLocker key>start-key" });
            a("start-dead", "No power", "no lights dead sin luz muerto", null, s(new[] { "Try another outlet and another cable. On a desktop PC, look at the switch on the back of the power supply.", "Laptop: unplug everything, hold the power button for 30 seconds, plug in only the charger, wait 10 minutes and try again.", "Did you just build it or put a part in? The two thick power cables have to click in: the wide one on the board, and the one at the processor." }), new[] { "tool:part-guide" });
            a("start-nopic", "It runs, but shows nothing", "fans spin no display ventiladores giran sin imagen", null, s(new[] { "The screen's cable goes into the graphics card, not into the motherboard.", "Take the memory sticks out and push them in again until both clips click. Then try with one stick only.", "After new memory the first start can take 5 to 10 minutes. Leave it alone.", "Many boards have small lights called CPU, DRAM, VGA and BOOT. The one that stays on names the part." }), new[] { "tool:part-guide" });
            a("start-boot", "Windows doesn't load", "stuck logo automatic repair loop reparacion automatica logo", null, s(new[] { "Unplug every USB stick and drive, then try again.", "Turn the PC off while Windows is loading, three times in a row. The next time it opens a repair menu: Troubleshoot, Advanced options, Startup Repair.", "In the same menu you can go back to a restore point or remove the last update.", "No menu? A rescue USB stick starts the PC. You can make one here for the same Windows version." }), new[] { "tool:rescue-stick", "tool:repair-install" });
            a("start-key", "The BitLocker key", "bitlocker recovery key locked drive clave de recuperacion", null, s(new[] { "Open aka.ms/myrecoverykey on a phone and sign in with the Microsoft account of that PC. The key has 48 numbers.", "A PC from work or school: ask their IT department.", "It asks after a change in the BIOS or a new part. After the key is typed once, it starts as before." }), new[] { "url:https://aka.ms/myrecoverykey|Open the page with the keys" });

            // ---- Full, files ----
            a("full", "The drive is full", "full disk space storage low no space left disco lleno espacio poco sin espacio", "disk cleaner", s(new[] { "Clean the junk first. It's safe, and often frees several GB.", "The drive map shows what takes the room. Games and videos are usually on top.", "Remove programs you haven't opened for a year.", "Still too little? Move a whole folder to another drive. Everything still finds it." }), new[] { "tool:cleaner", "tool:map", "tool:uninstall", "tool:move" });
            q("files", "A file is lost, or doesn't open", "file photo document lost find deleted missing open archivo foto documento perdido perdi borre borrado encontrar no aparece no encuentro", "What happened?", new[] { "I can't find it>file-find", "I deleted it>file-deleted", "I saved something else over it>file-over", "It opens in the wrong program, or not at all>file-open", "It can't be deleted or moved>file-stuck" });
            a("file-find", "Find it again", "can't find file where is it donde esta mi archivo", null, s(new[] { "“Find a lost file” looks on every drive, also where the Windows search doesn't. A part of the name, the kind of file or the week you made it is enough." }), new[] { "tool:lost-file" });
            a("file-deleted", "Deleted files", "deleted recover restore undelete recycle bin recuperar papelera borre", null, s(new[] { "Look in the Recycle Bin first. Right-click the file there and choose Restore.", "Was it in OneDrive? Its website has a bin of its own that keeps files for 30 days.", "Do you have a backup? It's still in there.", "None of these? Stop using that drive now. What was deleted is only gone when something new is written over it, and a repair shop can often bring it back from a hard disk. On an SSD that's rarely possible." }), new[] { "url:shell:RecycleBinFolder|Open the Recycle Bin", "tool:versions", "tool:lost-file" });
            a("file-over", "The version from before", "overwritten older version previous sobrescribi version anterior", null, s(new[] { "Your backup may have the older version. It's put next to the new one, so nothing gets lost.", "Word, Excel and OneDrive keep versions too: right-click the file in OneDrive, Version history." }), new[] { "tool:versions" });
            a("file-open", "The right program for it", "open with wrong program default app association abrir con programa equivocado predeterminado", null, s(new[] { "“Which program opens what” shows every kind of file, and leads to the page where you change it.", "Does no program open it? Look at the last letters of its name: they say what it is. “Search online” in that list tells you more." }), new[] { "tool:opens" });
            a("file-stuck", "A file that's held", "can't delete in use locked access denied no se puede borrar en uso acceso denegado", null, s(new[] { "A program still has it open. Under Disk space, “Unlock & delete” shows which one.", "Or restart the PC and delete it before you open anything else." }), new[] { "page:disk:2|Unlock & delete" });

            // ---- Bad things ----
            q("danger", "Pop-ups, a virus or a scam", "virus malware popup pop-up ads scam hacked infected phishing ransomware spam anuncios publicidad estafa hackeado infectado ventanas", "What happened?", new[] { "Messages in the corner that say my PC is infected>bad-notes", "Ads everywhere, or another search page>bad-ads", "I opened a file or a link I don't trust>bad-file", "Somebody called me, or was in my PC>bad-scam", "My files don't open, and a note asks for money>bad-ransom" });
            a("bad-notes", "They come from a website", "notifications corner infected warning avisos esquina infectada", "security", s(new[] { "A website shows them, because somebody once pressed “Allow”. They aren't true, and there's nothing to pay or to call.", "Turn that website off, and they're gone." }), new[] { "tool:web-notes" });
            a("bad-ads", "Something in the browser", "ads search page changed homepage redirect anuncios pagina de inicio cambiada", "security", s(new[] { "Remove the extensions you didn't choose yourself.", "Look at the programs you installed last, and remove the ones you don't know.", "Then let Windows' antivirus look through the PC." }), new[] { "page:security:1|See the browser extensions", "tool:uninstall", "url:windowsdefender://threat|Open the virus scan" });
            a("bad-file", "A file or link you don't trust", "suspicious link email clicked download sospechoso enlace correo", "security", s(new[] { "Check the file or link here first. It says what speaks against it.", "Did you type a password on that page? Change it now, from another device, everywhere you use it.", "Then run a full virus scan. It takes an hour or more, and you can keep working." }), new[] { "tool:suspect", "url:windowsdefender://threat|Open the virus scan" });
            a("bad-scam", "First things first", "scam call microsoft support remote anydesk teamviewer gift card estafa llamada soporte remoto me llamaron", "security", s(new[] { "Pull the network cable or turn the Wi-Fi off, so nobody is in the PC any more.", "The guide says what to do next, in the right order, and shows which remote-control programs are on this PC." }), new[] { "tool:scam" });
            a("bad-ransom", "Ransomware", "ransomware encrypted files locked bitcoin cifrados secuestrados rescate", null, s(new[] { "Pull the network cable or turn the Wi-Fi off now. Unplug USB drives, so they stay clean.", "Don't pay: many people get nothing back. Don't delete the locked files either.", "On another PC, open nomoreransom.org. It's run by the police of many countries and has free keys for some of these.", "Then set Windows up from scratch, and put your files back from a backup that wasn't connected." }), new[] { "url:https://www.nomoreransom.org/|Open nomoreransom.org", "tool:rescue-stick" });

            // ---- Devices ----
            q("device", "Something I plugged in doesn't work", "usb device bluetooth keyboard mouse webcam camera stick drive plugged dispositivo teclado raton camara memoria conectar no reconoce", "What is it?", new[] { "A USB stick or an external drive>dev-drive", "Bluetooth headphones, a mouse or a phone>dev-blue", "The keyboard or the mouse>dev-keys", "The webcam>dev-cam", "The printer>printer", "Something else>dev-other" });
            a("dev-drive", "A drive that doesn't show up", "usb stick external drive not showing flash no aparece memoria disco externo", "drivers disk", s(new[] { "Try another port, straight on the PC, and another cable.", "A new drive has to be set up first: right-click Start, Disk Management. If it's there as a black bar, it's empty. If there may be files on it, don't format it.", "“USB check” shows whether Windows sees it, and how fast it runs." }), new[] { "tool:usb-check", "tool:drive-health" });
            a("dev-blue", "Bluetooth", "bluetooth pair connect emparejar conectar audifonos", "drivers", s(new[] { "Turn the device off and on, and hold its Bluetooth button until it blinks. Only then it can be found.", "Is it still connected to your phone? Turn the phone's Bluetooth off for a try.", "Remove it in Windows and connect it again.", "Not even a Bluetooth switch in Windows? Use the one-click fix, or get the Bluetooth driver." }), new[] { "tool:trouble", "url:ms-settings:bluetooth|Open Bluetooth settings", "tool:part-drivers" });
            a("dev-keys", "Keyboard or mouse", "keyboard mouse keys typing double click teclado raton tecla escribe doble clic", "drivers", s(new[] { "Wireless: new batteries, and the small USB stick near the keyboard, not behind the PC.", "Try another USB port.", "The test shows every key you press. It finds keys that are dead or press themselves twice.", "Wrong letters? Look at the language at the bottom right: Windows + Space changes it." }), new[] { "tool:keys", "url:ms-settings:regionlanguage|Open language settings" });
            a("dev-cam", "The webcam", "webcam camera video call black camara videollamada", "drivers", s(new[] { "Is there a slide in front of the lens, or a key with a camera on it? Many laptops have one.", "Only one program can use the camera. Close the others.", "See that Windows allows it.", "The test shows what the camera sees." }), new[] { "tool:webcam", "url:ms-settings:privacy-webcam|Open camera permissions" });
            a("dev-other", "Any other device", null, "drivers", s(new[] { "Try another port and another cable. Many cables only charge.", "“Drivers” shows whether Windows has a problem with it.", "Most devices need nothing from the CD in the box. The maker's website has the newer driver." }), new[] { "page:drivers:0|See devices and problems", "tool:usb-check" });
            q("printer", "The printer doesn't print", "printer print printing paper ink impresora imprimir imprime tinta papel", "What happens?", new[] { "Documents wait in the list and nothing comes out>print-stuck", "Windows doesn't find the printer>print-gone", "It prints stripes, or very pale>print-pale" });
            a("print-stuck", "A stuck document", "stuck queue spooler cola atascado", null, s(new[] { "The one-click fix empties the list and starts printing again.", "Then turn the printer off and on.", "Is another printer the standard one, like “Microsoft Print to PDF”? Pick yours when you print." }), new[] { "tool:trouble", "url:ms-settings:printers|Open printer settings" });
            a("print-gone", "Find the printer again", "printer offline not found impresora desconectada no encuentra", null, s(new[] { "Is it in the same Wi-Fi? Print its network page from its own menu: it shows the name.", "After a new router or a new Wi-Fi password, the printer has to be told too.", "Remove it in Windows, then add it again." }), new[] { "url:ms-settings:printers|Open printer settings", "tool:net-devices" });
            a("print-pale", "Bad print", "pale stripes ink nozzle palido rayas tinta", null, s(new[] { "Ink printers dry out when they aren't used. Start the cleaning in the printer's own menu, once or twice, not more: it uses a lot of ink.", "Laser printers: take the toner out, shake it gently from side to side and put it back.", "A page with color once a week keeps an ink printer alive." }), new[] { "url:ms-settings:printers|Open printer settings" });

            // ---- Windows ----
            q("windows", "Something in Windows doesn't work", "windows update start menu taskbar search store clock error failed actualizacion menu inicio barra de tareas busqueda tienda reloj hora", "What is it?", new[] { "An update fails or never ends>win-update", "The Start menu, taskbar or search don't react>win-shell", "The Microsoft Store or its apps>win-store", "The clock is wrong>win-clock", "Many things at once, or strange errors>win-broken" });
            a("win-update", "Windows Update", "update failed error stuck actualizacion falla error atascada", "repair disk", s(new[] { "Updates need room: 20 GB free on the Windows drive for a big one.", "The one-click fix starts Windows Update afresh.", "Still the same error? Repair Windows and keep everything. That also installs the newest version." }), new[] { "tool:trouble", "tool:cleaner", "tool:repair-install" });
            a("win-shell", "Start menu, taskbar, search", "start menu taskbar search not working menu inicio barra no responde", "repair", s(new[] { "The one-click fix restarts that part of Windows. Your windows stay open.", "Restart the PC when it comes back.", "Then let Windows check its own files." }), new[] { "tool:trouble", "tool:sfc", "tool:dism" });
            a("win-store", "The Store", "store apps download tienda aplicaciones", null, s(new[] { "The one-click fix clears what the Store remembers. Your apps stay.", "Is the clock right? The Store refuses to work when it isn't." }), new[] { "tool:trouble" });
            a("win-clock", "A wrong clock", "time date wrong hora fecha mal reloj atrasado", null, s(new[] { "The one-click fix sets it from the internet.", "Is it wrong each time the PC was unplugged? Then the small battery on the board is empty. It's a CR2032, costs very little, and you can change it yourself." }), new[] { "tool:trouble" });
            a("win-broken", "Windows is damaged", "corrupt broken errors everything danado errores todo", "repair disk", s(new[] { "Look at the drive's health first. A drive that fails damages Windows again and again.", "Let Windows check its files, then repair its store.", "Still strange? Repair Windows over itself: your files, programs and settings stay." }), new[] { "tool:drive-health", "tool:sfc", "tool:dism", "tool:repair-install" });

            // ---- Warm, battery, sleep ----
            a("hot", "It's hot or loud", "hot loud noise fan temperature overheating caliente ruido ventilador temperatura calienta ruidosa", "thispc", s(new[] { "Look at “Running now” when it's loud. Something may be busy without you.", "Clean the dust out: turn it off, unplug it, hold the fan still and blow air through. Once or twice a year.", "A laptop needs air from below. Put it on something hard.", "A clicking or grinding noise can be a dying hard disk. Back up first, then look at the drive's health." }), new[] { "tool:quiet", "tool:running", "tool:warmth", "tool:drive-health" });
            a("battery", "The battery doesn't last", "battery charge laptop unplugged bateria carga dura poco cargador", "thispc startup", s(new[] { "“This PC” shows how much is left of the battery. Below about 60% a new one is worth it.", "The screen takes the most. Turn it down, and pick 60 Hz on battery.", "Look at “Running now” for something that works all the time." }), new[] { "page:thispc:0|Look at the battery", "tool:running", "url:ms-settings:powersleep|Open power settings" });
            a("sleep", "It wakes up, or doesn't sleep", "sleep wake wakes up by itself hibernate suspender dormir despierta se enciende sola", null, s(new[] { "“Sleep and wake” shows what woke the PC the last times, and can stop it.", "Usually it's the mouse, the network or a planned task of Windows." }), new[] { "tool:sleep" });
            q("password", "I forgot a password", "password forgot login sign in account locked pin contrasena clave olvide iniciar sesion cuenta", "Which one?", new[] { "For the Wi-Fi>net-password", "To sign in to Windows>pass-windows", "For a website or a program>pass-web" });
            a("pass-windows", "The Windows password", "windows password locked out contrasena de windows", null, s(new[] { "With a Microsoft account (you sign in with an e-mail address): set a new one at account.live.com/password/reset from any phone.", "With a local account: type a wrong one once, then click “Reset password” and answer your three questions.", "Only the PIN? Click “I forgot my PIN” under it." }), new[] { "url:https://account.live.com/password/reset|Open the reset page" });
            a("pass-web", "A password you saved", "saved passwords browser contrasenas guardadas", null, s(new[] { "Your browser may know it. In Chrome and Edge: the menu, Settings, Passwords. It asks for your Windows PIN first.", "Otherwise use “Forgot password” on the website. The mail can land in the spam folder.", "Never let anyone on the phone help you with a password." }), new string[0]);

            // ---- Better, new, old ----
            q("newpc", "I want a faster PC, or a new one", "upgrade faster new buy better part memory ssd gpu sell move mejorar rapida nueva comprar pieza vender cambiar", "What do you want to do?", new[] { "Make this one faster>new-part", "Know whether to upgrade or buy new>new-or", "Plan or pick a new one>new-plan", "Move to the new one>new-move", "Sell this one>new-sell" });
            a("new-part", "A better part", null, "thispc", s(new[] { "“What can I upgrade?” goes through this PC part by part: what's worth it, what fits, about what it costs.", "When you have the part, the guide shows how it goes in." }), new[] { "tool:upgrade", "tool:part-guide" });
            a("new-or", "Upgrade or new?", null, null, s(new[] { "You get one answer, with the cost of both and how much faster each would be." }), new[] { "tool:or-new" });
            a("new-plan", "A new PC", "build buy laptop armar comprar laptop portatil", null, s(new[] { "Say what it may cost, and get parts that fit each other. Or see what should be in a laptop for your money.", "Found a used one? Paste the ad." }), new[] { "tool:plan-pc", "tool:laptop", "tool:used-pc" });
            a("new-move", "Moving to another PC", "transfer migrate files programs new computer pasar archivos programas mudar", null, s(new[] { "Copy your files to a USB drive with “Back up my files”.", "Save your bookmarks and the settings of your programs in one file.", "On the new PC, “Set up a PC” installs your programs one after another.", "Only a new SSD in the same PC? Then everything can move as it is." }), new[] { "tool:backup", "tool:keep-sets", "tool:kit", "tool:new-ssd" });
            a("new-sell", "Selling this PC", "sell worth old price vender valor precio", null, s(new[] { "See what its parts are worth used, and take the text for the ad with you.", "Then do the steps for selling: they end with a PC that has nothing of yours on it." }), new[] { "tool:old-worth", "tool:sell" });
            foreach (var n in l) if (n.Id == "full" || n.Id == "hot" || n.Id == "battery" || n.Id == "sleep" || n.Id == "printer") n.Topic = true;
            return l;
        }

        // The topic a place belongs to: the first question that leads there.
        internal static AskNode Parent(AskNode n) { return n.Topic ? null : All.FirstOrDefault(x => x.Options.Any(o => o.Value == n.Id)); }
        internal static AskNode TopicOf(AskNode n) { for (int i = 0; i < 6 && n != null && !n.Topic; i++) n = Parent(n); return n; }

        // ---------- Understanding what somebody typed ----------

        static readonly HashSet<string> small = new HashSet<string>(("the and is it its my in on of to for a an at i me not no with when that this be do does doesnt dont cant wont isnt have has was are or as so by from get gets just very pc computer computador computadora laptop work works working " +
            "el la los las un una de del en con mi mis que se es no al y o por para lo le me cuando esta este muy hace tiene funciona ordenador compu").Split(' '));

        // "The wi-fi doesn't work!" → wifi
        internal static List<string> Split(string text) { return Finder.Fold(text).Replace("wi fi", "wifi").Replace("'", "").Replace("’", "").Split(" .,;:!?¿¡()/\"“”\r\n\t".ToCharArray(), StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1 && !small.Contains(w)).Distinct().Take(40).ToList(); }

        // 1: the same word or one that grew from it ("prints", "printing"), 0.7: one letter off, 0: another word.
        internal static double Alike(string typed, string known)
        {
            if (typed == known) return 1; int n = Math.Min(typed.Length, known.Length);
            if (n >= 4 && (typed.StartsWith(known, StringComparison.Ordinal) && typed.Length - known.Length <= 4 || known.StartsWith(typed, StringComparison.Ordinal) && known.Length - typed.Length <= 4)) return 0.95;
            if (n >= 5 && string.CompareOrdinal(typed, 0, known, 0, n - 1) == 0 && Math.Abs(typed.Length - known.Length) <= 3) return 0.9;   // lento, lenta; congela, congelo
            return n >= 5 && Off(typed, known) <= 1 ? 0.7 : 0;
        }

        // How many letters differ, two swapped ones counted once. More than one is all the same here.
        static int Off(string a, string b)
        {
            if (Math.Abs(a.Length - b.Length) > 1) return 9; int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            if (a.Length == b.Length) { if (i == a.Length) return 0; if (string.CompareOrdinal(a, i + 1, b, i + 1, a.Length) == 0) return 1; return i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i] && string.CompareOrdinal(a, i + 2, b, i + 2, a.Length) == 0 ? 1 : 9; }
            var l = a.Length > b.Length ? a : b; var s = a.Length > b.Length ? b : a; return string.CompareOrdinal(l, i + 1, s, i, l.Length) == 0 ? 1 : 9;
        }

        static Dictionary<AskNode, HashSet<string>> words;
        static HashSet<string> WordsOf(AskNode n) { string way = Way(n); return new HashSet<string>(Split((n.Title == null ? "" : n.Title + " " + L.T(n.Title)) + " " + (way == null ? "" : way + " " + L.T(way)) + " " + n.Words)); }
        // The answer somebody picks to get there: "When it starts".
        internal static string Way(AskNode n) { var p = Parent(n); return p == null ? null : p.Options.First(o => o.Value == n.Id).Key; }

        // The places that fit best, best first. A word that few places have says more than one that many have.
        public static List<AskNode> Search(string text, int most = 5)
        {
            var typed = Split(text); if (typed.Count == 0) return new List<AskNode>(); if (words == null) words = All.Where(n => n.Topic || n.Words.Length > 0).ToDictionary(n => n, WordsOf);
            var score = new Dictionary<AskNode, double>();
            foreach (var t in typed)
            {
                var hits = new List<KeyValuePair<AskNode, double>>(); foreach (var w in words) { double best = 0; foreach (var k in w.Value) best = Math.Max(best, Alike(t, k)); if (best > 0) hits.Add(new KeyValuePair<AskNode, double>(w.Key, best)); }
                foreach (var h in hits) { double v; score.TryGetValue(h.Key, out v); score[h.Key] = v + h.Value * (1 + Math.Log(words.Count / (double)hits.Count)) * (h.Key.Topic ? 1.12 : 1); }
            }
            if (score.Count == 0) return new List<AskNode>(); double top = score.Values.Max(); return score.Where(x => x.Value >= top * 0.55).OrderByDescending(x => x.Value).ThenBy(x => All.IndexOf(x.Key)).Take(most).Select(x => x.Key).ToList();
        }

        // What the last check of this PC found that belongs to an answer: the serious things only.
        internal static List<Finding> Known(AskNode n, IEnumerable<Finding> found)
        {
            if (n.Look == null || found == null) return new List<Finding>(); var where = n.Look.Split(' ');
            return found.Where(f => f.Sev >= Sev.Warn && !Ignored.Is(f) && f.Page != null && where.Contains(f.Page.Split(':')[0])).OrderByDescending(f => (int)f.Sev).Take(3).ToList();
        }
    }

    // Repair → What's wrong?: the problem in your own words, one or two questions, and then what helps with a button for each.
    class AskDialog : CardDialog
    {
        readonly TextBox box; readonly FlowLayoutPanel talk, results; readonly Label found; readonly List<Finding> known; readonly Stack<AskNode> path = new Stack<AskNode>(); readonly Button back, again;
        internal Action<MainForm> Chosen; internal AskNode At { get { return path.Count == 0 ? null : path.Peek(); } }

        // The window closes first, then what was picked opens.
        public static void Open(IWin32Window w) { Open(w, null); }
        public static void Open(IWin32Window w, string first)
        {
            var m = w as MainForm ?? Application.OpenForms.OfType<MainForm>().FirstOrDefault(); Action<MainForm> then; var f = m == null ? null : m.Get<OverviewPage>("overview").Findings.ToList();
            using (var d = new AskDialog(f)) { if (first != null) d.box.Text = first; d.ShowDialog(w); then = d.Chosen; } if (then != null && m != null && !m.IsDisposed) then(m);
        }

        internal AskDialog(List<Finding> known) : base("What's wrong?", 720)
        {
            this.known = known ?? new List<Finding>();
            var p = Part("Say it in your own words", "Like “my laptop is slow since last week” or “the printer does nothing”. It's only looked up in this program; nothing is sent."); box = new TextBox { Width = Inside, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.Nav, MaxLength = 300, Margin = new Padding(0, Ui.S(10), 0, 0), AccessibleName = L.T("Say it in your own words") }; p.Controls.Add(box);
            found = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Base, ForeColor = Theme.Muted, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(12), 0, Ui.S(2)) }; p.Controls.Add(found);
            results = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(Inside + Ui.S(8), 0), BackColor = Theme.Panel, Margin = Padding.Empty }; p.Controls.Add(results);
            talk = Part(null, null); talk.Visible = false; back = Ui.Btn("‹ Back", (s, e) => Back()); again = Ui.Btn("Start over", (s, e) => { path.Clear(); box.Text = ""; Show_(); box.Focus(); }); foot.Controls.Add(again); foot.Controls.Add(back);
            box.TextChanged += (s, e) => { path.Clear(); Show_(); }; box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var l = AskBook.Search(box.Text); if (l.Count > 0) To(l[0]); } };
            Show_(); Ready(); Shown += (s, e) => box.Focus();
        }

        static void Clear(Control c) { var old = c.Controls.Cast<Control>().ToList(); c.Controls.Clear(); foreach (var x in old) x.Dispose(); }

        // "My PC is slow", or for an answer further on "My PC is slow › When it starts".
        internal static string NameOf(AskNode n) { var t = AskBook.TopicOf(n); return n.Topic || t == null ? L.T(n.Title) : L.T(t.Title) + " › " + L.T(AskBook.Way(n)); }

        ToolChip Chip(string text, Action click) { var c = new ToolChip("\uE76C", text, null, Theme.Accent, click); c.BackColor = Theme.Panel2; return c; }

        void Show_()
        {
            var at = At; SuspendLayout(); table.SuspendLayout(); Clear(results); Clear(talk); back.Visible = again.Visible = at != null; results.Visible = found.Visible = at == null; talk.Visible = at != null;
            if (at == null)
            {
                var hits = AskBook.Search(box.Text); bool typed = AskBook.Split(box.Text).Count > 0, only = false; found.Text = L.T(hits.Count > 0 ? "Is it one of these?" : typed ? "That wasn't understood. Try other words, or pick what comes closest:" : "Or pick what comes closest:");
                string code = ErrorCode.Find(box.Text); if (code != null && ErrorCode.Look(code) != null) { if (hits.Count == 0) found.Text = L.T("Is it one of these?"); results.Controls.Add(Chip(L.F("What does {0} mean?", code), () => Then(() => ErrorCodeDialog.Open(this, code)))); if (hits.Count == 0) only = true; }
                if (!only) foreach (var n in hits.Count > 0 ? hits : AskBook.All.Where(x => x.Topic).ToList()) { var node = n; results.Controls.Add(Chip(NameOf(n), () => Then(() => To(node)))); }
            }
            else if (at.Ask != null)
            {
                var top = AskBook.TopicOf(at); if (top != null) talk.Controls.Add(Line(L.T(top.Title), Theme.Base, Theme.Muted, 0)); talk.Controls.Add(Line(L.T(at.Ask), Theme.Head, Theme.Text, 2)); int w = Inside;
                foreach (var o in at.Options) { var next = o.Value; var b = new AnswerRow(L.T(o.Key), w, () => Then(() => To(AskBook.Get(next)))); talk.Controls.Add(b); }
            }
            else Say(at);
            table.ResumeLayout(true); ResumeLayout(true);
        }

        // A click changes the very row that was clicked: wait until the click is over.
        void Then(Action a) { if (IsHandleCreated) BeginInvoke((Action)(() => { if (!closing) a(); })); else a(); }

        Label Line(string s, Font f, Color c, int top, int left = 0) { return new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside - Ui.S(left), 0), Font = f, ForeColor = c, BackColor = Theme.Panel, Text = s, Margin = new Padding(Ui.S(left), Ui.S(top), 0, 0) }; }

        void Say(AskNode n)
        {
            var top = AskBook.TopicOf(n); if (top != null && top != n) talk.Controls.Add(Line(L.T(top.Title), Theme.Base, Theme.Muted, 0)); talk.Controls.Add(Line(L.T(n.Title), Theme.Head, Theme.Text, 2));
            var seen = AskBook.Known(n, known); if (seen.Count > 0) { talk.Controls.Add(Line(L.T("The check of this PC found this, and it may be the reason:"), Theme.Bold, Theme.Text, 10)); foreach (var f in seen) { var it = f; talk.Controls.Add(Line("●  " + L.T(f.Title), Theme.Base, Theme.For(f.Sev), 4, 4)); var b = Ui.Btn("Show me", (s, e) => Pick(m => m.Open(it))); b.Margin = new Padding(Ui.S(20), Ui.S(4), 0, Ui.S(2)); talk.Controls.Add(b); } }
            int i = 0; foreach (var s in n.Steps) talk.Controls.Add(Line((n.Steps.Length > 1 ? ++i + ".  " : "") + L.T(s), Theme.Base, Theme.Text, i <= 1 ? 10 : 6));
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new Size(Inside, 0), BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(12), 0, 0) };
            foreach (var g in Links(n)) { var link = g; row.Controls.Add(Ui.Btn(link.Item1, (s, e) => { if (link.Item3 != null) Util.Open(link.Item3); else Pick(link.Item2); }, row.Controls.Count == 0)); } if (row.Controls.Count > 0) talk.Controls.Add(row);
        }

        // What an answer leads to: the button's text, and what opens (in the app, or an address in Windows or the browser).
        internal static List<Tuple<string, Action<MainForm>, string>> Links(AskNode n)
        {
            var l = new List<Tuple<string, Action<MainForm>, string>>();
            foreach (var g in n.Go)
            {
                int bar = g.IndexOf('|'); string to = bar < 0 ? g : g.Substring(0, bar), text = bar < 0 ? null : g.Substring(bar + 1);
                if (to.StartsWith("tool:")) { var h = MyTools.Get(to.Substring(5)); if (h == null || h.Advanced && Settings.Simple) continue; l.Add(Tuple.Create(h.Name, h.Open, (string)null)); }
                else if (to.StartsWith("url:")) l.Add(Tuple.Create(text, (Action<MainForm>)null, to.Substring(4)));
                else { string p = to.Substring(5); if (p == "disk:2" && Settings.Simple) continue; l.Add(Tuple.Create(text, (Action<MainForm>)(m => { if (p == "changes" || p == "slow" || p == "tuneup") m.Get<OverviewPage>("overview").Press(p); else m.Go(p); }), (string)null)); }
            }
            return l;
        }

        void Pick(Action<MainForm> a) { Chosen = a; Close(); }
        internal void To(AskNode n) { if (n == null) return; path.Push(n); Show_(); var b = talk.Controls.OfType<AnswerRow>().FirstOrDefault(); if (b != null) b.Focus(); else foot.Controls[0].Focus(); }
        internal void Back() { if (path.Count > 0) path.Pop(); Show_(); if (path.Count == 0) box.Focus(); }
        internal TextBox Box { get { return box; } } internal FlowLayoutPanel Talk { get { return talk; } } internal FlowLayoutPanel Hits { get { return results; } } internal string Head { get { return found.Text; } }
    }

    // One answer to pick: a wide row with an arrow at its end.
    class AnswerRow : ClickPanel
    {
        readonly string text;
        public AnswerRow(string text, int width, Action click)
        {
            this.text = text; Spoken = () => text; BackColor = Theme.Panel2; Hoverable = true; Cursor = Cursors.Hand; DoubleBuffered = true; Margin = new Padding(0, Ui.S(8), 0, 0);
            int h = TextRenderer.MeasureText(text, Theme.Sub, new Size(width - Ui.S(56), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height; Size = new Size(width, Math.Max(Ui.S(40), h + Ui.S(18))); Click += (s, e) => { var m = e as MouseEventArgs; if (m == null || m.Button == MouseButtons.Left) click(); };
        }
        internal string Words { get { return text; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, text, Theme.Sub, new Rectangle(Ui.S(14), 0, Width - Ui.S(56), Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, "\uE76C", Theme.IconSmall, new Rectangle(Width - Ui.S(38), 0, Ui.S(30), Height), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix); base.OnPaint(e);
        }
    }
}

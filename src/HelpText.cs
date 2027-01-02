using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PCTuner
{
    // How each tool works: the steps, and whether it changes anything. The same texts stand in the program (F1, and "How it works" in
    // All tools) and on cantospctuner.com/help, which tools\web\make-help.py writes from --help-data.
    // Each: id, signs, steps in English, steps in Spanish. [Name] is a button, tab or tool: it's shown by its name in the language.
    // Signs: L only looks, U History undoes it, B puts it back by itself, N can't be undone, F only makes new files, G a guide, W Windows' own tool; A administrator, a partly, I internet.
    static partial class HelpText
    {
        public const string Site = Feedback.Site + "/help";
        static readonly string[][] signs =
        {
            new[] { "L", "It only looks. Nothing is changed." }, new[] { "U", "What it changes is listed in History, and Undo there puts it back." }, new[] { "B", "It puts everything back as it was." }, new[] { "N", "This can't be undone. It asks you first." }, new[] { "F", "It only makes new files. The originals stay as they are." },
            new[] { "G", "It explains, and each button only opens the right place. You do the rest." }, new[] { "W", "This is Windows' own tool." }, new[] { "A", "Needs administrator." }, new[] { "a", "Some of it needs administrator." }, new[] { "I", "Needs the internet." }
        };
        internal static readonly string[][] All =
        {
            // ---- Fix Windows ----
            new[] { "whats-wrong", "L", "Write what's wrong the way you'd tell a friend, or pick a topic.|Answer the one or two questions that follow.|You get the steps, each with a button that opens the right tool.",
                    "Escribe qué pasa como se lo dirías a un amigo, o elige un tema.|Contesta la pregunta o las dos que siguen.|Recibes los pasos, cada uno con un botón que abre la herramienta correcta." },
            new[] { "trouble", "Ua", "Pick what doesn't work, such as the sound or the printer.|Press its button. It restarts the part of Windows that hangs and then checks that it runs again.|If it didn't help, it says what to try next.",
                    "Elige lo que no funciona, como el sonido o la impresora.|Pulsa su botón. Reinicia la parte de Windows que está trabada y luego comprueba que vuelva a funcionar.|Si no ayudó, te dice qué intentar después." },
            new[] { "error-code", "L", "Type or paste the code or the words of the message.|Read what it means, and try what's listed first.|A button opens the tool that helps, when there is one.",
                    "Escribe o pega el código o las palabras del mensaje.|Lee qué significa y prueba primero lo que está arriba.|Un botón abre la herramienta que ayuda, si la hay." },
            new[] { "restore-point", "FA", "Press the button and wait about a minute.|If something goes wrong later, [Restore points] takes Windows back to this moment. Your own files aren't touched by that.",
                    "Pulsa el botón y espera más o menos un minuto.|Si después algo sale mal, [Restore points] regresa Windows a este momento. Tus archivos no se tocan." },
            new[] { "restore-on", "A", "Only needed if the Overview says that System Restore is off.|Press the button once. From then on Windows makes restore points by itself too.|To turn it off again, use Windows' own page System protection.",
                    "Solo hace falta si la vista general dice que Restaurar sistema está desactivado.|Pulsa el botón una vez. Desde entonces Windows también crea puntos de restauración solo.|Para desactivarlo, usa la página Protección del sistema de Windows." },
            new[] { "restore-points", "NA", "See which restore points there are and from when.|To go back to one, open System Restore from here and follow its steps.|Old ones can be deleted to make room. Deleted ones don't come back.",
                    "Mira qué puntos de restauración hay y de cuándo son.|Para volver a uno, abre Restaurar sistema desde aquí y sigue los pasos.|Puedes borrar los viejos para hacer espacio. Los borrados no vuelven." },
            new[] { "changed-back", "U", "The list shows each setting you made here that is different now.|Set it again with one click, or leave it as it is, and it won't ask again.",
                    "La lista muestra cada ajuste que hiciste aquí y que ahora es distinto.|Vuelve a ponerlo con un clic o déjalo como está, y no preguntará más." },
            new[] { "sfc", "WA", "Press the button and let it run for 5 to 15 minutes.|At the end it says whether it found damaged files and repaired them.|If some couldn't be repaired, run [Repair the Windows image (DISM)], then this one again.",
                    "Pulsa el botón y déjalo trabajar de 5 a 15 minutos.|Al final dice si encontró archivos dañados y los reparó.|Si algunos no se pudieron reparar, ejecuta [Repair the Windows image (DISM)] y después este otra vez." },
            new[] { "dism", "WAI", "Press the button and let it run for 10 to 20 minutes. It may seem to stand still for a while.|Then run [Check Windows files (SFC)] again.",
                    "Pulsa el botón y déjalo trabajar de 10 a 20 minutos. A veces parece detenido un rato.|Después ejecuta otra vez [Check Windows files (SFC)]." },
            new[] { "wmi", "WA", "Use it when parts or drives are missing in lists here and in other programs.|It checks Windows' list and only builds it again when it's damaged.|Restart the PC and look again.",
                    "Úsala cuando faltan piezas o unidades en las listas de aquí y de otros programas.|Revisa la lista de Windows y solo la reconstruye si está dañada.|Reinicia la PC y vuelve a mirar." },
            new[] { "repair-install", "GI", "It first looks at your Windows version, the free room, and BitLocker.|Follow the steps: get Windows from Microsoft, open it, and choose to keep files and apps.|Plan an hour or two, and make a backup first.",
                    "Primero revisa tu versión de Windows, el espacio libre y BitLocker.|Sigue los pasos: descarga Windows de Microsoft, ábrelo y elige conservar archivos y apps.|Calcula una o dos horas, y antes haz una copia de seguridad." },
            new[] { "winsxs", "NWA", "Press the button and wait 5 to 20 minutes.|Old versions of updates are removed. After that, older updates can't be uninstalled any more.",
                    "Pulsa el botón y espera de 5 a 20 minutos.|Se quitan las versiones viejas de las actualizaciones. Después ya no se pueden desinstalar las anteriores." },
            new[] { "chkdsk", "LWA", "Press the button. Windows keeps running while it looks.|If it finds errors, it says how to repair them at the next start.|Errors that come back often mean a failing drive: make a backup and look at [Drive health].",
                    "Pulsa el botón. Windows sigue funcionando mientras revisa.|Si encuentra errores, dice cómo repararlos en el próximo inicio.|Si los errores vuelven, la unidad puede estar fallando: haz una copia de seguridad y mira [Drive health]." },
            new[] { "defrag", "WA", "Windows does this once a week by itself. Press the button if you don't want to wait for it.|SSDs get TRIM, and only hard drives are put in order.",
                    "Windows lo hace solo una vez por semana. Pulsa el botón si no quieres esperar.|Los SSD reciben TRIM, y solo los discos duros se ordenan." },
            new[] { "trim", "WA", "Only needed if the Overview says that TRIM is off.|Press the button once. SSDs then stay fast for longer.",
                    "Solo hace falta si la vista general dice que TRIM está desactivado.|Pulsa el botón una vez. Así los SSD siguen rápidos por más tiempo." },
            new[] { "crashes", "L", "See which programs crashed or froze, when, and how often.|Pick one: it says what was behind it, if Windows wrote it down, and what to do.|Blue screens and sudden power-offs have their own lines.",
                    "Mira qué programas se cerraron o se congelaron, cuándo y cuántas veces.|Elige uno: dice qué lo causó, si Windows lo anotó, y qué hacer.|Las pantallas azules y los apagones tienen sus propias líneas." },
            new[] { "reliability", "LW", "Each column is a day. Red crosses are crashes and failed updates.|Click a day to see what happened. Look for what was installed just before the crosses began.",
                    "Cada columna es un día. Las cruces rojas son fallas y actualizaciones que no se instalaron.|Haz clic en un día para ver qué pasó. Busca qué se instaló justo antes de que empezaran las cruces." },
            new[] { "cleanmgr", "NW", "Pick the drive, tick what may go, and press OK.|Look at the line Downloads before you tick it: those are your own files.",
                    "Elige la unidad, marca lo que se puede ir y pulsa Aceptar.|Fíjate en la línea Descargas antes de marcarla: son tus propios archivos." },
            new[] { "wu", "WI", "Press Check for updates.|Drivers are under Advanced options → Optional updates.",
                    "Pulsa Buscar actualizaciones.|Los controladores están en Opciones avanzadas → Actualizaciones opcionales." },
            new[] { "devmgmt", "W", "A yellow sign marks a device with a problem.|Right-click a device for its driver. [Download drivers] shows which one is newer.",
                    "Una señal amarilla marca un dispositivo con problemas.|Haz clic derecho en un dispositivo para ver su controlador. [Download drivers] muestra cuál es más nuevo." },
            new[] { "gpu-clean", "GI", "First get the new driver from the maker's page, so it's ready.|Follow the steps to take the old one out completely and put the new one in.|The screen goes black for some seconds while that happens. That's normal.",
                    "Primero descarga el controlador nuevo de la página del fabricante, para tenerlo listo.|Sigue los pasos para quitar el viejo por completo e instalar el nuevo.|La pantalla se pone negra unos segundos. Es normal." },
            new[] { "usb-check", "L", "Plug everything in the way you always do, and open it.|Orange lines are things that run slower than they could, or that have a problem.|Try the port or cable it names, and look again.",
                    "Conecta todo como siempre y ábrelo.|Las líneas naranjas son cosas que van más lentas de lo que podrían o que tienen un problema.|Prueba el puerto o el cable que indica y vuelve a mirar." },
            new[] { "bios", "GI", "Read first whether it's worth it on this PC. Often it isn't.|Get the file from your board maker's page, for exactly this board.|Follow the steps for your maker, and don't turn the PC off while it writes.",
                    "Lee primero si vale la pena en esta PC. Muchas veces no.|Descarga el archivo de la página del fabricante de tu placa, exactamente para esa placa.|Sigue los pasos de tu marca y no apagues la PC mientras escribe." },
            new[] { "rescue-stick", "GA", "Take a USB stick with at least 16 GB that has nothing important on it: it gets erased.|Follow the steps in Windows' own helper.|Write down the key that starts from the stick. It's the one shown for your PC.",
                    "Usa una memoria USB de al menos 16 GB sin nada importante: se borra.|Sigue los pasos del asistente de Windows.|Anota la tecla para iniciar desde la memoria. Es la que se muestra para tu PC." },

            // ---- Internet and home network ----
            new[] { "net-check", "LI", "Press the button and wait 5 seconds.|The first red line is where it gets stuck: this PC, the Wi-Fi, the router or the provider.|Do what stands next to it, then check again.",
                    "Pulsa el botón y espera 5 segundos.|La primera línea roja es donde se atora: esta PC, el Wi-Fi, el router o el proveedor.|Haz lo que dice al lado y revisa otra vez." },
            new[] { "net-speed", "LI", "Stop downloads and films first.|Press Start and wait about 20 seconds.|Compare with what you pay for, and with your earlier results. Over Wi-Fi it's often half. A fast line can use 2 GB for one test.",
                    "Primero detén descargas y películas.|Pulsa el botón de inicio y espera unos 20 segundos.|Compara con lo que pagas y con tus resultados anteriores. Por Wi-Fi suele ser la mitad. Una línea rápida puede usar 2 GB en una prueba." },
            new[] { "net-watch", "LI", "Start it and use the PC as always. It runs for up to 3 hours.|Each drop is written down with its time, its length and where it came from.|Show the list to your provider if it came from them.",
                    "Inícialo y usa la PC como siempre. Dura hasta 3 horas.|Cada corte queda anotado con su hora, su duración y de dónde vino.|Enséñale la lista a tu proveedor si vino de él." },
            new[] { "net-devices", "L", "Wait 10 to 20 seconds until everything has answered.|Give the devices you know a name.|The next time, new ones are marked. If you don't know one, turn your things off one by one and look again.",
                    "Espera de 10 a 20 segundos hasta que todo haya respondido.|Ponles nombre a los dispositivos que conoces.|La próxima vez, los nuevos aparecen marcados. Si no conoces uno, apaga tus cosas una por una y vuelve a mirar." },
            new[] { "wifi", "L", "Windows 11 only shows Wi-Fi networks while Location is on. The window opens that setting for you.|Look for your network, how strong it is and how many others are on its channel.|Change the channel on your router's page, if a quieter one is named.",
                    "Windows 11 solo muestra redes Wi-Fi con la Ubicación activada. La ventana te abre ese ajuste.|Busca tu red, qué tan fuerte es y cuántas más hay en su canal.|Cambia el canal en la página de tu router si se indica uno más tranquilo." },
            new[] { "wifi-code", "LA", "Pick the network. Its password is shown.|Guests point their phone's camera at the code and are online, without typing anything.",
                    "Elige la red. Se muestra su contraseña.|Tus visitas apuntan la cámara del teléfono al código y ya tienen internet, sin escribir nada." },
            new[] { "ping", "LI", "Wait until all places have answered.|In the game, pick the region with the lowest number.|A number that jumps a lot is worse than one that's a little higher.",
                    "Espera a que respondan todos los lugares.|En el juego, elige la región con el número más bajo.|Un número que salta mucho es peor que uno un poco más alto." },
            new[] { "net-use", "L", "Pick how far back to look.|The list shows each program with what it loaded down and up.|[Block a program from the internet] keeps one offline.",
                    "Elige desde cuándo mirar.|La lista muestra cada programa con lo que bajó y subió.|[Block a program from the internet] deja uno sin internet." },
            new[] { "block", "UA", "Pick the program and block it. Windows' own firewall does it, so nothing has to keep running.|The same list lets it online again.",
                    "Elige el programa y bloquéalo. Lo hace el firewall de Windows, así que nada tiene que seguir abierto.|La misma lista le devuelve el internet." },
            new[] { "net-reset", "NWA", "Try [Internet check] first.|If this PC has a fixed address or DNS servers of its own, write them down.|Press the button, then restart the PC. Wi-Fi passwords stay.",
                    "Prueba primero [Internet check].|Si esta PC tiene una dirección fija o servidores DNS propios, anótalos.|Pulsa el botón y reinicia la PC. Las contraseñas del Wi-Fi se conservan." },
            new[] { "dns", "UA", "Pick a server, for example Cloudflare or Quad9, and set it.|Open a few websites. If it isn't better, go back to automatic.",
                    "Elige un servidor, por ejemplo Cloudflare o Quad9, y ponlo.|Abre algunas páginas. Si no mejora, vuelve a automático." },
            new[] { "dns-flush", "W", "Press the button when a website doesn't open here but does on your phone.|Close the browser and open it again.",
                    "Pulsa el botón cuando una página no abre aquí, pero sí en tu teléfono.|Cierra el navegador y ábrelo de nuevo." },

            // ---- Test this PC ----
            new[] { "screens", "U", "Each screen has its own part. Orange means it could look sharper or run faster.|[Set it to its best] changes that. If you can't see the new picture, wait 15 seconds and the old one is back.|The list below says what to pick with the buttons on the screen itself.",
                    "Cada pantalla tiene su parte. Naranja quiere decir que podría verse más nítida o ir más rápido.|[Set it to its best] lo cambia. Si no ves la imagen nueva, espera 15 segundos y vuelve la anterior.|La lista de abajo dice qué elegir con los botones de la propia pantalla." },
            new[] { "try-out", "L", "Screen: look for dots that don't change with the colors. Esc closes it.|Speakers: left must come from the left.|Microphone: talk for 5 seconds and hear yourself. The recording is never saved.",
                    "Pantalla: busca puntos que no cambian con los colores. Esc la cierra.|Altavoces: el izquierdo debe sonar a la izquierda.|Micrófono: habla 5 segundos y escúchate. La grabación nunca se guarda." },
            new[] { "keys", "L", "Press every key once. What works turns green.|Orange is a key or button that pressed itself twice.|What stays gray didn't reach Windows. Some keys with Fn never do.",
                    "Pulsa cada tecla una vez. Lo que funciona se pone verde.|Naranja es una tecla o un botón que se pulsó dos veces solo.|Lo que queda gris no le llegó a Windows. Algunas teclas con Fn nunca llegan." },
            new[] { "pad", "L", "Connect the controller and press every button.|Move both sticks slowly around their edge.|Let go of it and press [Check for drift]: it says whether a stick moves by itself.",
                    "Conecta el control y pulsa todos los botones.|Mueve las dos palancas despacio por todo el borde.|Suéltalo y pulsa [Check for drift]: dice si una palanca se mueve sola." },
            new[] { "webcam", "L", "Pick the camera and start it.|If the picture is black or dark, it says why.|Nothing is recorded, and the camera is off when you close the window.",
                    "Elige la cámara e iníciala.|Si la imagen sale negra u oscura, dice por qué.|No se graba nada, y la cámara se apaga al cerrar la ventana." },
            new[] { "motion", "L", "Follow the moving shapes with your eyes.|Shadows behind them come from the screen: try its response-time setting.|Jumps mean that something else is using the PC.",
                    "Sigue con los ojos las figuras que se mueven.|Las sombras detrás son de la pantalla: prueba su ajuste de tiempo de respuesta.|Los saltos quieren decir que otra cosa está ocupando la PC." },
            new[] { "gpu-test", "L", "Close your games. Start with [Test the speed].|Then run the stress test for 5 to 15 minutes. It stops by itself when the card gets too hot.|Mistakes point to overclocking or a failing card.",
                    "Cierra tus juegos. Empieza con [Test the speed].|Después haz la prueba de esfuerzo de 5 a 15 minutos. Se detiene sola si la tarjeta se calienta demasiado.|Los errores apuntan a un overclock o a una tarjeta que falla." },
            new[] { "speed", "L", "Close other programs and pick the drive.|The speed test takes about 20 seconds. Compare it with your best earlier result.|The stress test shows whether the PC stays fast when it's busy for long.",
                    "Cierra otros programas y elige la unidad.|La prueba de velocidad dura unos 20 segundos. Compárala con tu mejor resultado anterior.|La prueba de esfuerzo muestra si la PC sigue rápida cuando trabaja mucho rato." },
            new[] { "ram", "WA", "Save your work. Windows asks when to restart.|The test runs before Windows starts and takes 10 to 30 minutes.|The result shows up after you sign in. Any error at all means a bad stick or too high a speed.",
                    "Guarda tu trabajo. Windows pregunta cuándo reiniciar.|La prueba corre antes de que inicie Windows y dura de 10 a 30 minutos.|El resultado aparece al iniciar sesión. Un solo error ya indica un módulo malo o una velocidad demasiado alta." },
            new[] { "quiet", "G", "Start at the top: what's busy right now.|Then dust, then the fan settings, and buy something last.",
                    "Empieza por arriba: qué está trabajando ahora.|Después el polvo, luego los ajustes de los ventiladores, y comprar algo al final." },
            new[] { "stick", "B", "Copy what's on the stick to the PC first, to be safe.|Pick the stick. It fills the free room with test files, reads all of them back and deletes them again. Your own files on it aren't touched.|That takes a while: about 10 minutes for 32 GB on a fast stick. You can stop any time.|If it's a fake, don't use it, and ask for your money back.",
                    "Por seguridad, copia primero a la PC lo que tiene la memoria.|Elige la memoria. Llena el espacio libre con archivos de prueba, los lee todos y los borra. Tus archivos no se tocan.|Toma un rato: unos 10 minutos por 32 GB en una memoria rápida. Puedes parar cuando quieras.|Si es falsa, no la uses y pide que te devuelvan tu dinero." },
            new[] { "cable", "L", "Pick a screen that's plugged in, or type in the one you want to buy.|It says which cable carries it with your graphics card, and whether today's cable is good enough already.|Copy the words for the shop's search, and look for the sticker it names on the box.",
                    "Elige una pantalla conectada o escribe la que quieres comprar.|Dice qué cable sirve con tu tarjeta gráfica, y si el de hoy ya es suficiente.|Copia las palabras para buscar en la tienda y busca en la caja la etiqueta que indica." },

            // ---- Your files ----
            new[] { "lost-file", "L", "Type a part of the name, or pick a type and about when you used it last.|It goes through the folders itself, so let it finish.|A double-click opens the file, and the Recycle Bin is searched too.",
                    "Escribe una parte del nombre, o elige un tipo y más o menos cuándo lo usaste.|Recorre las carpetas por sí misma, así que déjala terminar.|Un doble clic abre el archivo, y también busca en la Papelera de reciclaje." },
            new[] { "backup", "F", "Plug in a USB drive and pick it.|Tick the folders. The first copy takes longest; after that only what's new is copied.|Take the drive out when it's done, so nothing can happen to both at once.",
                    "Conecta una unidad USB y elígela.|Marca las carpetas. La primera copia es la que más tarda; después solo se copia lo nuevo.|Quita la unidad al terminar, para que no les pase nada a las dos a la vez." },
            new[] { "versions", "F", "Connect the drive with your backup and pick the file.|Pick the day. The older version is saved next to the file, with the date in its name.",
                    "Conecta la unidad con tu copia de seguridad y elige el archivo.|Elige el día. La versión anterior se guarda junto al archivo, con la fecha en el nombre." },
            new[] { "backup-check", "L", "It looks for OneDrive, File History, backup programs and your own copies.|Red means your files are only on this PC.|The button next to it starts [Back up my files].",
                    "Busca OneDrive, Historial de archivos, programas de respaldo y tus propias copias.|Rojo quiere decir que tus archivos solo están en esta PC.|El botón de al lado abre [Back up my files]." },
            new[] { "backup-test", "L", "Connect the drive with your backup and start the test.|200 files are read and compared with the originals.|Do it every few months. A backup nobody tested is only a hope.",
                    "Conecta la unidad con tu copia de seguridad e inicia la prueba.|Lee 200 archivos y los compara con los originales.|Hazlo cada pocos meses. Una copia que nadie probó es solo una esperanza." },
            new[] { "worst", "La", "Go through the lines. Each one that's missing has its steps.|Print the page, write the key on it by hand, and put it away, not next to the PC.",
                    "Repasa las líneas. Cada cosa que falta tiene sus pasos.|Imprime la página, escribe la clave a mano y guárdala, pero no junto a la PC." },
            new[] { "keep-sets", "F", "Tick the browsers and programs, and save them into one file on another drive.|To put them back, open the same window and pick the file.|Passwords are never in it.",
                    "Marca los navegadores y programas, y guárdalos en un archivo en otra unidad.|Para recuperarlos, abre la misma ventana y elige el archivo.|Nunca incluye contraseñas." },
            new[] { "move", "B", "Pick a big folder and another built-in drive.|Everything is copied and compared. Then a link stands in the old place, so programs still find it.|The old copy stays until you press [Free the space]. Move back brings it home.",
                    "Elige una carpeta grande y otra unidad interna.|Todo se copia y se compara. Luego queda un enlace en el lugar anterior, así los programas la siguen encontrando.|La copia vieja se queda hasta que pulses [Free the space]. También puedes traerla de vuelta." },
            new[] { "photos", "B", "Pick the folder with your photos.|Each group shows the best one in bold. Tick what may go; one of each always stays.|They go to the Recycle Bin, where you can restore them.",
                    "Elige la carpeta con tus fotos.|En cada grupo, la mejor está en negrita. Marca las que se pueden ir; siempre queda una.|Van a la Papelera de reciclaje, donde puedes restaurarlas." },
            new[] { "sort", "U", "Look at the list: where each file would go.|Untick what should stay, then sort. Nothing is deleted.",
                    "Mira la lista: a dónde iría cada archivo.|Desmarca lo que debe quedarse y ordena. No se borra nada." },
            new[] { "empty", "U", "Pick where to look. Only folders without any file in them, not even further down, are listed.|Untick what you want to keep, then remove the rest.",
                    "Elige dónde buscar. Solo aparecen carpetas sin ningún archivo, ni siquiera más adentro.|Desmarca lo que quieres conservar y quita el resto." },
            new[] { "icons", "B", "Put your icons where you want them and save that.|When something mixed them up, put them back with one click, or let it happen by itself after a game.",
                    "Pon tus iconos donde los quieres y guárdalo.|Si algo los revolvió, devuélvelos con un clic o deja que pase solo después de un juego." },
            new[] { "opens", "L", "Look for the kind of file, such as PDF.|The button opens Windows' own page for it. Pick the program there.",
                    "Busca el tipo de archivo, como PDF.|El botón abre la página de Windows para eso. Ahí eliges el programa." },
            new[] { "rename", "U", "Drop the files in, or pick a folder.|Choose numbers, the day a photo was taken, or a word to change. Every new name is shown first.|Rename. One click puts the old names back.",
                    "Suelta los archivos o elige una carpeta.|Elige números, el día en que se tomó la foto o una palabra para cambiar. Primero ves cada nombre nuevo.|Cambia los nombres. Un clic devuelve los anteriores." },
            new[] { "shrink", "F", "Drop in photos or videos and pick how small.|The smaller copies are in a folder next to the originals.",
                    "Suelta fotos o videos y elige qué tan pequeños.|Las copias más pequeñas quedan en una carpeta junto a los originales." },
            new[] { "pic-text", "L", "Drop a picture in, paste one, or mark a part of the screen.|The text appears next to it. Correct it if needed, then copy it.|It reads the languages that are installed in Windows.",
                    "Suelta una imagen, pégala o marca una parte de la pantalla.|El texto aparece al lado. Corrígelo si hace falta y cópialo.|Lee los idiomas que están instalados en Windows." },

            // ---- Stay safe ----
            new[] { "scam", "G", "Tick what happened. Nothing of it leaves the PC.|Do the steps in their order. The bank comes first when money or card numbers are involved.|It also shows programs for remote control that are on this PC.",
                    "Marca lo que pasó. Nada de eso sale de la PC.|Haz los pasos en orden. El banco va primero si hay dinero o números de tarjeta de por medio.|También muestra los programas de control remoto que hay en esta PC." },
            new[] { "suspect", "L", "Drop the file in, or paste the link. It's never opened.|Read what speaks against it. No sign found doesn't prove it's safe.|When in doubt, press [Look it up at VirusTotal] or don't open it.",
                    "Suelta el archivo o pega el enlace. Nunca se abre.|Lee lo que habla en su contra. Que no haya señales no prueba que sea seguro.|Si dudas, pulsa [Look it up at VirusTotal] o no lo abras." },
            new[] { "web-notes", "G", "The list shows which websites may send you messages, in every browser.|Pick the one that bothers you. The browser's page opens, where you take the permission away.",
                    "La lista muestra qué sitios pueden mandarte mensajes, en cada navegador.|Elige el que te molesta. Se abre la página del navegador donde le quitas el permiso." },

            // ---- On, off and moving on ----
            new[] { "new-ssd", "G", "Read how big the new drive has to be and which kind fits.|Make a backup, and write down the BitLocker key if there is one.|Follow the steps for copying everything, or for starting fresh.",
                    "Lee de qué tamaño debe ser la unidad nueva y qué tipo cabe.|Haz una copia de seguridad y anota la clave de BitLocker si la hay.|Sigue los pasos para copiar todo o para empezar de cero." },
            new[] { "sell", "G", "Do the steps from top to bottom. The backup comes first.|The last one resets Windows and removes your files for good.",
                    "Haz los pasos de arriba hacia abajo. Primero la copia de seguridad.|El último restablece Windows y borra tus archivos para siempre." },
            new[] { "wipe", "N", "Pick the files that nobody may ever bring back, and check the list twice.|Wiping the free space makes files you deleted earlier unreadable too. That takes hours on a big drive.|On an SSD no program can promise it completely.",
                    "Elige los archivos que nadie debe recuperar nunca, y revisa la lista dos veces.|Borrar el espacio libre también hace ilegible lo que eliminaste antes. En una unidad grande toma horas.|En un SSD ningún programa puede prometerlo por completo." },
            new[] { "off-later", "B", "Pick what should happen and when: after some time, when a download is done, or when a program closes.|A minute before, a window asks, and you can cancel.|Programs with unsaved work aren't forced to close.",
                    "Elige qué debe pasar y cuándo: después de un tiempo, al terminar una descarga o al cerrarse un programa.|Un minuto antes, una ventana pregunta y puedes cancelar.|No obliga a cerrar programas con trabajo sin guardar." },
            new[] { "awake", "B", "Pick for how long, and start it.|Nothing in Windows is changed. It ends when you stop it or close this program.",
                    "Elige por cuánto tiempo e inícialo.|No se cambia nada en Windows. Termina cuando lo paras o cierras este programa." },
            new[] { "battery-use", "LA", "Use the laptop on battery for a day or two first, so Windows has something to count.|The list shows which programs took the most of the battery.|Pick one: it says what to do about it, for example to let it rest in the background.",
                    "Primero usa la laptop con batería uno o dos días, para que Windows tenga qué contar.|La lista muestra qué programas gastaron más batería.|Elige uno: dice qué hacer, por ejemplo dejarlo descansar en segundo plano." },
            new[] { "battery-years", "G", "Read how much the battery still holds, and how fast that goes down.|If the laptop is mostly plugged in, stop charging at 80%. The steps are for your maker.|Heat is the other enemy: don't leave it in the car or on a blanket.",
                    "Lee cuánto guarda todavía la batería y qué tan rápido baja.|Si la laptop está casi siempre conectada, deja de cargar al 80%. Los pasos son para tu marca.|El otro enemigo es el calor: no la dejes en el auto ni sobre una cobija." },
            new[] { "sleep", "Ua", "See what woke the PC last.|Stop a device from waking it, such as the mouse, or turn off wake timers.|The keyboard or the power button still wakes it.",
                    "Mira qué despertó la PC la última vez.|Evita que un dispositivo la despierte, como el mouse, o apaga los temporizadores.|El teclado o el botón de encendido la siguen despertando." },

            // ---- Clean, programs, start-up, disk ----
            new[] { "cleaner", "Na", "Press [Analyze]. It shows what each thing takes.|What's ticked is safe to clean. Look at the Recycle Bin before you tick it.|Press [Clean selected].",
                    "Pulsa [Analyze]. Muestra cuánto ocupa cada cosa.|Lo marcado se puede limpiar sin riesgo. Mira la Papelera de reciclaje antes de marcarla.|Pulsa [Clean selected]." },
            new[] { "uninstall", "Na", "Look for the program, or sort by size or last use.|Uninstall runs its own uninstaller. Then you're asked about what it left behind.|Leftovers are kept for 30 days, and History puts them back. The program itself has to be installed again.",
                    "Busca el programa, u ordena por tamaño o último uso.|Al desinstalar se abre su propio desinstalador. Luego se te pregunta por lo que dejó.|Los restos se guardan 30 días y el Historial los devuelve. El programa en sí habría que instalarlo otra vez." },
            new[] { "app-updates", "NI", "Tick what you want to update. Close those programs first.|They're updated one after another through winget, Windows' own tool for that.|An update you don't want can be skipped.",
                    "Marca lo que quieres actualizar. Cierra esos programas antes.|Se actualizan uno tras otro con winget, la herramienta de Windows para eso.|Puedes omitir una actualización que no quieras." },
            new[] { "kit", "NI", "Tick the programs you want. Those already here are marked.|They install one after another, each from its own maker.|On your old PC you can save its list of programs and load it here.",
                    "Marca los programas que quieres. Los que ya están aparecen señalados.|Se instalan uno tras otro, cada uno desde su propio fabricante.|En tu PC vieja puedes guardar la lista de programas y cargarla aquí." },
            new[] { "running", "N", "Sort by processor, memory or disk to see what's busy.|The last column says whether it's safe to close.|[Close app] asks it nicely, so you can save. [End task] stops it at once, and unsaved work is lost.",
                    "Ordena por procesador, memoria o disco para ver qué trabaja.|La última columna dice si se puede cerrar sin problema.|[Close app] se lo pide con calma, para que guardes. [End task] lo corta al instante y se pierde lo no guardado." },
            new[] { "live", "La", "Leave it open while you play or work.|Look at the highest values afterwards. Temperatures over about 85 °C for long are too warm.",
                    "Déjalo abierto mientras juegas o trabajas.|Mira después los valores más altos. Más de unos 85 °C por mucho rato es demasiado." },
            new[] { "map", "B", "Pick a drive and scan it. That takes a minute or two.|A bigger box is a bigger folder. Double-click to go in.|What you delete goes to the Recycle Bin. Leave Windows' own folders alone.",
                    "Elige una unidad y analízala. Toma uno o dos minutos.|Un cuadro más grande es una carpeta más grande. Haz doble clic para entrar.|Lo que borras va a la Papelera de reciclaje. No toques las carpetas de Windows." },
            new[] { "dupes", "B", "Scan, then tick the copies that may go. One of each always stays.|Old downloads are listed below them.|Everything goes to the Recycle Bin.",
                    "Analiza y marca las copias que se pueden ir. Siempre queda una de cada archivo.|Las descargas viejas están en la lista también.|Todo va a la Papelera de reciclaje." },
            new[] { "drive-health", "La", "Green is fine. With orange or red, make a backup today.|Come back every few months: the wear over time says more than one number.",
                    "Verde está bien. Con naranja o rojo, haz hoy una copia de seguridad.|Vuelve cada pocos meses: el desgaste con el tiempo dice más que un solo número." },

            // ---- This PC ----
            new[] { "upgrade", "LI", "Say what you use the PC for.|Start with the free ones, such as memory that runs below its speed.|Pick a part to see what fits, what you'd notice, and what it costs about.",
                    "Di para qué usas la PC.|Empieza con lo gratis, como memoria que va por debajo de su velocidad.|Elige una pieza para ver qué cabe, qué notarías y cuánto cuesta más o menos." },
            new[] { "found-part", "L", "Paste the ad or the part's name, with the price if there is one.|It says whether it fits, what you'd notice, and whether the price is fair.|Put it on your shopping list to check it together with others.",
                    "Pega el anuncio o el nombre de la pieza, con el precio si lo hay.|Dice si cabe, qué notarías y si el precio es justo.|Ponla en tu lista de compras para revisarla junto con otras." },
            new[] { "try-parts", "L", "Pick a new part in one or more of the boxes.|The percent shows how much faster the whole PC gets.|[Add what's still missing] adds what the new parts need, such as a stronger power supply.",
                    "Elige una pieza nueva en una o más casillas.|El porcentaje muestra cuánto más rápida queda toda la PC.|[Add what's still missing] agrega lo que necesitan, como una fuente más potente." },
            new[] { "compare-parts", "L", "Pick the kind of part, then two or three of them.|The better value in each line is green.",
                    "Elige el tipo de pieza y luego dos o tres.|El mejor valor de cada línea está en verde." },
            new[] { "plan-pc", "L", "Say what it may cost and what it's for.|Tick what you take over from this PC.|Change single parts if you like, then print the list or keep it under [My plans].",
                    "Di cuánto puede costar y para qué es.|Marca lo que aprovechas de esta PC.|Cambia piezas si quieres, e imprime la lista o guárdala en [My plans]." },
            new[] { "shopping", "L", "Put parts on it from the other windows.|Tick the ones you want to buy together. It says when they don't go with each other.|Print it, with what to check for each part.",
                    "Agrega piezas desde las otras ventanas.|Marca las que quieres comprar juntas. Avisa si no van bien entre sí.|Imprímela, con lo que hay que revisar en cada pieza." },
            new[] { "as-fast", "L", "Run the speed tests first, if it asks for them.|Orange lines are slower than the same part usually is. What helps stands next to them.",
                    "Haz primero las pruebas de velocidad, si las pide.|Las líneas naranjas van más lento de lo normal en esa pieza. Al lado dice qué ayuda." },
            new[] { "part-guide", "G", "Pick the part. Read all of it once before you open the PC.|Turn the PC off, pull the plug, and touch bare metal on the case first.",
                    "Elige la pieza. Lee todo una vez antes de abrir la PC.|Apaga la PC, desconéctala y toca primero el metal del gabinete." },
            new[] { "or-new", "L", "Say what you'd spend at most and what the PC is for.|You get one answer, with what each way costs and brings.",
                    "Di cuánto gastarías como máximo y para qué es la PC.|Recibes una respuesta clara, con lo que cuesta y aporta cada camino." },
            new[] { "old-worth", "L", "Tick the whole PC or single parts.|Copy the text for the ad and add photos.|Before you hand it over, use [Get this PC ready to sell].",
                    "Marca la PC completa o piezas sueltas.|Copia el texto del anuncio y agrega fotos.|Antes de entregarla, usa [Get this PC ready to sell]." },
            new[] { "used-pc", "L", "Paste the whole ad with its price.|It says what the parts are worth, what's weak, and what the same money buys new.|Try the PC before you pay.",
                    "Pega el anuncio completo con su precio.|Dice cuánto valen las piezas, qué es débil y qué compra el mismo dinero nuevo.|Prueba la PC antes de pagar." },
            new[] { "pick-screen", "L", "Say what it may cost, how big it may be and what it's for.|The list has exact models your graphics card can drive.|[Which cable does my screen need?] tells you the cable for it.",
                    "Di cuánto puede costar, de qué tamaño y para qué es.|La lista tiene modelos exactos que tu tarjeta gráfica puede mover.|[Which cable does my screen need?] te dice el cable." },
            new[] { "laptop", "L", "Say what it may cost and what it's for.|Take the list of what should be in it to the shop.|Found one? Paste its ad and see what's good and bad about it.",
                    "Di cuánto puede costar y para qué es.|Lleva a la tienda la lista de lo que debe traer.|¿Encontraste una? Pega el anuncio y ve qué tiene de bueno y de malo." },
            new[] { "my-plans", "L", "Plans you kept in [Plan a new PC] stand side by side here.|Open one to change it.",
                    "Aquí están lado a lado los planes que guardaste en [Plan a new PC].|Abre uno para cambiarlo." },
            new[] { "currency", "I", "Pick your currency. Prices then show both.|The exchange rate is fetched once a day. Taxes and shipping aren't in it.",
                    "Elige tu moneda. Los precios se muestran en las dos.|El tipo de cambio se consulta una vez al día. No incluye impuestos ni envío." },
            new[] { "price-history", "L", "The parts on your shopping list come first.|Green means cheaper than before. Each new parts list adds another point.",
                    "Primero aparecen las piezas de tu lista de compras.|Verde es más barato que antes. Cada lista nueva de piezas agrega otro punto." },
            new[] { "part-missing", "I", "Write the brand and full name from the box or the label.|The window shows every word that gets sent. Press [Send].|New parts come into the list for everybody, without an update.",
                    "Escribe la marca y el nombre completo de la caja o la etiqueta.|La ventana muestra cada palabra que se envía. Pulsa [Send].|Las piezas nuevas entran en la lista para todos, sin actualizar el programa." },
            new[] { "part-drivers", "GI", "Look for lines marked as newer.|The button opens the maker's own page for exactly that part.|Download it there and run it. Make a restore point first.",
                    "Busca las líneas marcadas como más nuevas.|El botón abre la página del fabricante para esa pieza exacta.|Descárgalo ahí y ejecútalo. Antes crea un punto de restauración." },

            // ---- Gaming ----
            new[] { "games", "LI", "The games on this PC come first. Type a name to look for another.|Green runs well, orange runs with lower settings, red is below what the maker asks for.|It also says which part holds it back.",
                    "Primero están los juegos de esta PC. Escribe un nombre para buscar otro.|Verde va bien, naranja va con ajustes más bajos, rojo está por debajo de lo que pide el fabricante.|También dice qué pieza lo frena." },
            new[] { "game-start", "LI", "Look for your game. It shows what it asks for: Secure Boot, the TPM and more.|If something is off on this PC, [How do I turn them on?] has the steps.",
                    "Busca tu juego. Muestra lo que pide: arranque seguro, TPM y más.|Si algo está apagado en esta PC, [How do I turn them on?] tiene los pasos." },
            new[] { "game-settings", "UA", "Pick the game and play a real match while it measures, about 10 minutes.|Read what it would change, and why.|[Set it for me] does it once the game is closed. Play once more and it checks itself.",
                    "Elige el juego y juega una partida real mientras mide, unos 10 minutos.|Lee qué cambiaría y por qué.|[Set it for me] lo hace cuando el juego está cerrado. Juega otra vez y se comprueba solo." },
            new[] { "faster", "Ua", "Safe things are ticked. Read what you'd miss with the others.|[Do what's ticked] turns them off. Restart twice, and it says how much faster Windows starts.|[Undo it all] puts everything back.",
                    "Lo seguro ya está marcado. Lee qué perderías con lo demás.|[Do what's ticked] lo desactiva. Reinicia dos veces y dice cuánto más rápido inicia Windows.|[Undo it all] deja todo como estaba." },
            new[] { "boost", "B", "Tick the apps that may close while you play, such as chat or cloud programs.|Start it by hand, or let it happen when a game starts.|After the game they open again. Apps with unsaved work stay open.",
                    "Marca las apps que se pueden cerrar mientras juegas, como chat o nube.|Inícialo a mano o deja que pase al abrir un juego.|Después del juego se abren de nuevo. Las apps con trabajo sin guardar se quedan abiertas." },
            new[] { "record-game", "LA", "Press start, then play for at least a few minutes.|Afterwards it says what held the game back: the graphics card, the processor, a limit, the memory or heat.|Compare two recordings to see what a change brought.",
                    "Pulsa el botón de inicio y juega al menos unos minutos.|Después dice qué frenó el juego: la tarjeta gráfica, el procesador, un límite, la memoria o el calor.|Compara dos grabaciones para ver qué logró un cambio." },
            new[] { "ready", "B", "Tick what should happen: headset, HDR, no notifications.|[Try it for ten seconds] shows it.|It works while this program or its icon by the clock is running.",
                    "Marca qué debe pasar: auriculares, HDR, sin notificaciones.|[Try it for ten seconds] lo muestra.|Funciona mientras este programa o su icono junto al reloj esté abierto." },
            new[] { "corner", "Ba", "Pick what to show and in which corner.|Set the game to borderless or to a window, or you won't see it.",
                    "Elige qué mostrar y en qué esquina.|Pon el juego en modo sin bordes o en ventana; si no, no lo verás." },
            new[] { "phone", "B", "Turn it on and scan the code with your phone. Both have to be in the same home network.|If Windows asks about the network, allow it for private networks.|[New address] locks out everybody who had the old one.",
                    "Enciéndelo y escanea el código con tu teléfono. Los dos deben estar en la misma red de casa.|Si Windows pregunta por la red, permítelo en redes privadas.|[New address] deja fuera a quien tenía la anterior." },
            new[] { "game-crash", "L", "Pick the game. Each crash is listed with what was behind it, in plain words.|Try the steps from the top: the most likely one comes first.",
                    "Elige el juego. Cada cierre aparece con su causa, en palabras sencillas.|Prueba los pasos desde arriba: primero va lo más probable." },
            new[] { "game-saves", "F", "Tick the games. Those without a cloud are ticked already.|Keep the file on another drive.|To put them back, open the window again and pick the file. What's there now is kept first.",
                    "Marca los juegos. Los que no tienen nube ya están marcados.|Guarda el archivo en otra unidad.|Para recuperarlos, abre la ventana otra vez y elige el archivo. Primero se guarda lo que hay ahora." },
            new[] { "game-tech", "L", "The list shows which games have DLSS, FSR or XeSS, and which version.|What your graphics card can do with them stands at the top.|In the game, pick Quality first. It looks almost the same and runs faster.",
                    "La lista muestra qué juegos tienen DLSS, FSR o XeSS, y qué versión.|Arriba dice qué puede hacer tu tarjeta gráfica con eso.|En el juego, elige primero Calidad. Se ve casi igual y va más rápido." },
            new[] { "game-move", "B", "Orange lines are games on a slow or nearly full drive.|Pick one and move it. It's copied and compared, and a link stays in the old place, so the launcher still finds it.|Start the game once, then free the old space.",
                    "Las líneas naranjas son juegos en una unidad lenta o casi llena.|Elige uno y muévelo. Se copia y se compara, y queda un enlace en el lugar anterior, así el lanzador lo encuentra.|Abre el juego una vez y luego libera el espacio viejo." },
            new[] { "game-share", "U", "Pick your game and copy the text, or save it as a file. It holds only graphics settings.|Your friend opens the same window, pastes it and sees each setting next to their own.|Tick what you want to take over. The game has to be closed.",
                    "Elige tu juego y copia el texto o guárdalo como archivo. Solo lleva ajustes gráficos.|Tu amigo abre la misma ventana, lo pega y ve cada ajuste junto al suyo.|Marca lo que quieres usar. El juego tiene que estar cerrado." },

            // ---- Overview, History, Settings ----
            new[] { "monthly", "L", "See what changed in the last 30 days.|Tick the box at the bottom if you want a small note once a month.",
                    "Mira qué cambió en los últimos 30 días.|Marca la casilla de abajo si quieres un aviso pequeño una vez al mes." },
            new[] { "warmth", "L", "It needs a few weeks of checks before it can tell.|A line that goes up means dust: clean the fans with the PC off and unplugged.",
                    "Necesita algunas semanas de revisiones para poder decirlo.|Una línea que sube significa polvo: limpia los ventiladores con la PC apagada y desconectada." },
            new[] { "help-file", "F", "Write what's wrong, save the file and send it to somebody you trust.|They open it in this same window and get the list of what to do first.|They untick what they don't want to tell you, and copy the answer.",
                    "Escribe qué pasa, guarda el archivo y mándaselo a alguien de confianza.|Esa persona lo abre en esta misma ventana y ve qué hacer primero.|Desmarca lo que no quiera decirte y copia la respuesta." },
            new[] { "peer", "L", "On the other PC, press [Save report] on the Overview.|Open that file here. What's better stands in green.",
                    "En la otra PC, pulsa [Save report] en la vista general.|Abre ese archivo aquí. Lo mejor está en verde." },
            new[] { "my-pcs", "F", "Open this on each PC and choose the same folder: OneDrive, Dropbox or a shared folder at home.|Each PC writes its last check there by itself.|Pick one to see what to do on it first.",
                    "Abre esto en cada PC y elige la misma carpeta: OneDrive, Dropbox o una carpeta compartida en casa.|Cada PC escribe ahí su última revisión por sí sola.|Elige una para ver qué hacer primero en ella." },
            new[] { "undo-all", "Na", "Everything this program changed is listed, the newest first. Settings are ticked.|Tick files and leftovers only if you want them back.|Press [Undo the ticked ones], then restart the PC.",
                    "Aparece todo lo que cambió este programa, lo más nuevo primero. Los ajustes están marcados.|Marca archivos y restos solo si los quieres de vuelta.|Pulsa [Undo the ticked ones] y reinicia la PC." },
            new[] { "report", "I", "Write what you did and what happened.|Look at the box below: that's every word that gets sent. Untick what you don't want in it.|Press [Send]. You get a number for it.",
                    "Escribe qué hiciste y qué pasó.|Mira el cuadro de abajo: es cada palabra que se envía. Desmarca lo que no quieras incluir.|Pulsa [Send]. Recibes un número." },
        };

        static Dictionary<string, string[]> byId; static string[] Row(string id) { if (byId == null) byId = All.ToDictionary(r => r[0]); string[] r_; return byId.TryGetValue(id ?? "", out r_) ? r_ : null; }
        public static bool Has(string id) { return Row(id) != null; }
        // The steps in the language of the program, with the names of buttons and tools in quotation marks.
        public static List<string> Steps(string id) { var r = Row(id); return r == null ? new List<string>() : r[L.Es ? 3 : 2].Split('|').Select(s => Regex.Replace(s, @"\[([^\]]+)\]", m => "“" + L.T(m.Groups[1].Value) + "”")).ToList(); }
        public static List<string> Signs(string id) { var r = Row(id); return r == null ? new List<string>() : signs.Where(s => r[1].Contains(s[0])).Select(s => L.T(s[1])).ToList(); }
        internal static IEnumerable<string> Names(string id) { var r = Row(id); return r == null ? new string[0] : r.Skip(2).SelectMany(t => Regex.Matches(t, @"\[([^\]]+)\]").Cast<Match>()).Select(m => m.Groups[1].Value).Distinct(); }

        // The tool a window belongs to, by its title.
        public static Handy For(string title) { return string.IsNullOrEmpty(title) ? null : MyTools.All.FirstOrDefault(h => L.T(h.Name) == title && Has(h.Id)); }
        // F1 in a window of a tool.
        internal static bool Key(Form f, Keys k) { if (k != Keys.F1) return false; var h = For(f.Text); if (h == null) return false; HowDialog.Open(f, h); return true; }

        // A "?" beside the buttons of a tool's window.
        internal static void Mark(Form f, Control foot) { if (!f.TopLevel) return; var h = For(f.Text); if (h == null) return; var b = Ui.Btn("?", (s, e) => HowDialog.Open(f, h)); b.AutoSizeMode = AutoSizeMode.GrowAndShrink; b.Padding = new Padding(Ui.S(4), Ui.S(3), Ui.S(4), Ui.S(3)); b.MinimumSize = new Size(Ui.S(36), Ui.S(34)); b.AccessibleName = L.T("How it works"); Ui.TipOn(b, L.T("How it works") + " (F1)"); foot.Controls.Add(b); }
        // F1 in every window of the program, also the ones with a layout of their own.
        internal class Watch : IMessageFilter { public bool PreFilterMessage(ref Message m) { return m.Msg == 0x100 && (Keys)(int)m.WParam == Keys.F1 && Control.ModifierKeys == Keys.None && Form.ActiveForm != null && Key(Form.ActiveForm, Keys.F1); } }

        // For the help page on the web: every tool in the language of the program, by where it is. --help-data writes it.
        internal static string Data() { return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new { version = Updater.CurrentText, es = L.Es, tools = MyTools.All.Select(h => new { id = h.Id, name = L.T(h.Name), desc = L.T(h.Desc), where = h.Where.Split('|').Select(L.T).ToArray(), steps = Steps(h.Id), signs = Signs(h.Id) }).ToArray() }); }
    }

    // "How it works": one tool explained, with a button that opens it.
    class HowDialog : CardDialog
    {
        internal bool Go; public static void Open(IWin32Window owner, Handy h) { using (var d = new HowDialog(h, false)) d.ShowDialog(owner); }
        // True: the tool should open now.
        public static bool Ask(IWin32Window owner, Handy h) { using (var d = new HowDialog(h, true)) { d.ShowDialog(owner); return d.Go; } }

        internal HowDialog(Handy h, bool open) : base("How it works", 620)
        {
            var p = Part(h.Name, h.Desc); int n = 0; foreach (var s in HelpText.Steps(h.Id)) Line(p, ++n + ".", s, Theme.Text); var q = Part("Good to know", null); foreach (var s in HelpText.Signs(h.Id)) Line(q, "•", s, Theme.Muted); Line(q, "•", L.F("Where it is: {0}", MyTools.WhereText(h)), Theme.Muted);
            if (open) { var b = Ui.Btn("Open it", (s, e) => { Go = true; Close(); }, true); foot.Controls.Add(b); AcceptButton = b; } foot.Controls.Add(Ui.Btn("All of them on the web", (s, e) => Util.Open((L.Es ? Feedback.Site + "/es/help" : HelpText.Site) + "#" + h.Id))); Ready();
        }
        void Line(Control to, string sign, string text, Color c)
        {
            var r = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Panel, Margin = new Padding(0, Ui.S(8), 0, 0) }; r.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(24))); r.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Inside - Ui.S(24)));
            var a = Ui.Lbl("", Theme.Bold, Theme.Accent); a.Text = sign; a.Margin = Padding.Empty; var b = Ui.Lbl("", Theme.Base, c); b.Text = text; b.MaximumSize = new Size(Inside - Ui.S(28), 0); b.Margin = Padding.Empty; r.Controls.Add(a, 0, 0); r.Controls.Add(b, 1, 0); to.Controls.Add(r);
        }
    }
}

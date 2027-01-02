using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PCTuner
{
    // Sidebar → "Find a tool": every page, tab, button, tick box, tool card and setting, by its name or a related word.
    // The list is read from the window itself the first time it's needed, so new buttons show up without extra work.
    class Finder
    {
        public class Spot
        {
            public string Text, Where = "", Words = "", Key, Tool;   // Tool: opens this tool's own window (it has no button to point at)
            public int Tab = -1;
            public Control Target;
            public bool Page;
            internal string fText, fOwn, fAll;
        }

        // Tool cards and settings sections: their title (and description, for matching).
        static readonly Dictionary<Control, string[]> named = new Dictionary<Control, string[]>();
        static readonly Dictionary<Control, string[]> menus = new Dictionary<Control, string[]>();   // what's in the menu of a "More" button
        public static void InMenu(Button b, IEnumerable<string> names) { menus[b] = names.Select(L.T).ToArray(); b.Disposed += (s, e) => menus.Remove(b); }
        public static void Name(Control c, string title, string desc) { named[c] = new[] { L.T(title), L.T(desc ?? "") }; }

        // Words people may type for each page, in both languages (matching ignores case and accents).
        static readonly Dictionary<string, string> PageWords = new Dictionary<string, string>
        {
            { "overview", "scan health score check tune up summary problems escanear salud puntuacion revisar problemas" },
            { "cleaner", "junk temp temporary cache clean space recycle limpiar basura temporales cache espacio" },
            { "programs", "broken shortcuts accesos directos rotos uninstall remove apps software winget update install store copilot desinstalar quitar programas aplicaciones instalar actualizar" },
            { "startup", "new added alert nuevo aviso boot start login slow services tasks scheduled right-click context menu arranque inicio lento servicios tareas menu" },
            { "tidy", "privacy ads telemetry tweaks settings bing widgets copilot recall ai classic menu file extensions taskbar left delivery optimization extensiones barra de tareas izquierda privacidad anuncios ajustes" },
            { "drivers", "driver windows update updates bios hardware device runtime redistributable controladores actualizaciones dispositivo" },
            { "security", "antivirus defender firewall malware virus scan analisis extensions camera microphone hosts proxy seguridad extensiones camara microfono" },
            { "disk", "storage space files folders big large duplicates drive ssd health locked almacenamiento espacio archivos carpetas duplicados disco" },
            { "repair", "suspicious file link safe scam phishing wi-fi password qr rename shrink compress photos videos bookmarks clone new ssd rescue stick usb port sospechoso enlace estafa contrasena renombrar achicar comprimir fotos marcadores clonar memoria de rescate puerto move folder other drive link junction mover carpeta otra unidad enlace full lleno espacio wifi intruder intruso devices dispositivos network red router quien neighbor vecino shutdown shut down timer sleep apagar temporizador suspender reiniciar descarga download done keyboard teclado teclas keys mouse raton double click doble clic usb external drive copy copiar disco externo recuperar benchmark bench overheating overheat hot slow performance score rendimiento calienta sobrecalentamiento prueba esfuerzo velocidad fix audio bandwidth data usage consumption consumo datos stuck printing time hora sfc dism network internet wifi ping connection slow drops outage router dns restore point chkdsk memory backup onedrive file history reparar red internet cortes respaldo copia de seguridad historial de archivos punto de restauracion" },
            { "gaming", "games game mode will my games run requirements requisitos recording gpu temperature temperatura scheduling fps hz refresh rate xmp expo memory speed mouse acceleration vrr gsync freesync steam epic battle.net xbox play juegos hercios refresco raton memoria jugar" },
            { "thispc:1", "upgrade upgrades part parts buy new faster better memory ram ssd hard drive disk graphics card gpu video card processor cpu motherboard board power supply psu wifi screen monitor battery specs compatible compatibility fit price prices cost used my parts watts will my games run requirements shopping list try parts together percent how much faster compare side by side versus vs plan a new pc build budget brand model 80 plus gold bronze case cooler probar juntas porcentaje comparar lado a lado planear armar pc nueva presupuesto marca modelo gabinete disipador fuente mejorar actualizar piezas partes comprar mas rapido memoria disco duro tarjeta grafica de video procesador placa madre fuente de poder pantalla monitor bateria compatible especificaciones componentes precio precios costo usado mis piezas vatios correran mis juegos requisitos lista de compras" },
            { "thispc:2", "driver drivers download nvidia amd intel realtek audio network chipset bios update newest controlador controladores descargar bajar red sonido actualizar mas nuevo" },
            { "settings", "text size bigger font letters tamano texto letra grande options notify notification alert new startup aviso avisar notificacion inicio transfer move new pc pasar otra nueva theme dark light language spanish english weekly maintenance search engine opciones tema idioma configuracion" },
            { "history", "undo log changes backup removed folders put back deshacer historial cambios" },
        };

        // More words for single tools (see MyTools), in both languages.
        static readonly Dictionary<string, string> ToolWords = new Dictionary<string, string>
        {
            { "as-fast", "slow slower benchmark normal expected lento mas lenta comparar normal" }, { "part-guide", "install how to put in ram ssd gpu instructions guide instalar poner instrucciones guia manual" }, { "used-pc", "second hand ad price worth seller segunda mano anuncio precio vale vendedor" },
            { "laptop", "notebook macbook buy budget computadora portatil comprar presupuesto" }, { "my-plans", "saved plans compare guardados comparar" }, { "price-history", "cheaper drop trend bajo subio tendencia" }, { "currency", "money dollar euro peso exchange dinero dolar cambio moneda" },
            { "record-game", "fps frames bottleneck benchmark cuadros cuello de botella" }, { "faster", "speed up boost optimize debloat lag delay stutter disable unnecessary turn off bloat slow start acelerar rapido lenta optimizar desactivar innecesario retraso tirones" }, { "game-settings", "suggested perfect optimal optimize graphics quality low high dlss fsr recomendados perfectos optimizar graficos calidad bajo alto" }, { "game-saves", "savegame progress partida progreso copia" }, { "monthly", "summary report month resumen informe mes" },
            { "warmth", "temperature hot dust fan clean temperatura caliente polvo ventilador limpiar" }, { "peer", "friend compare amigo comparar" }, { "part-drivers", "nvidia amd intel realtek download descargar bajar" },
            { "new-ssd", "clone migrate copy drive nvme clonar migrar copiar disco" }, { "rescue-stick", "boot recovery usb stick flash drive windows won't start arranque recuperacion no inicia no arranca" }, { "gpu-clean", "ddu uninstall driver nvidia amd black screen desinstalar controlador pantalla negra" },
            { "usb-check", "port hub cable slow speed puerto lento velocidad" }, { "backup-test", "verify restore verificar comprobar" }, { "keep-sets", "favorites bookmarks chrome edge firefox export favoritos marcadores exportar" }, { "wifi-code", "qr guest key phone visita invitado clave telefono" },
            { "web-notes", "spam pop-up popup virus warning browser push ventana emergente aviso navegador" }, { "suspect", "scam phishing virus email link url fake estafa correo enlace falso" }, { "rename", "batch bulk photos names lote fotos nombres" }, { "shrink", "compress resize smaller whatsapp email comprimir reducir tamano correo" },
            { "whats-wrong", "help problem trouble broken question not working ayuda problema falla no funciona pregunta" }, { "help-file", "helper support friend family remote report send apoyo soporte amigo familia enviar informe" }, { "bios", "uefi firmware flash board motherboard placa base firmware" }, { "or-new", "worth it budget replace buy vale la pena presupuesto cambiar comprar" },
            { "old-worth", "sell used price second hand ad vender usado precio segunda mano anuncio" }, { "corner", "fps overlay counter frames temperature osd superposicion cuadros temperatura" }, { "game-start", "secure boot tpm anti-cheat anticheat vanguard ricochet valorant fortnite battlefield arranque seguro antitrampas" },
            { "stick", "fake usb flash drive memory card sd capacity test 2tb counterfeit falsa falso memoria tarjeta capacidad prueba" }, { "cable", "hdmi displayport usb-c monitor cord 4k 144hz dsc cable pantalla" }, { "pic-text", "ocr read screenshot photo scan image extract leer captura foto imagen extraer texto" }, { "battery-use", "drain laptop power notebook consumption gasta consumo bateria portatil" }, { "battery-years", "charge limit 80 health wear laptop notebook limite de carga desgaste bateria portatil" },
            { "game-tech", "upscaling frame generation xess nvidia amd quality escalado generacion de cuadros" }, { "game-move", "ssd hard drive slow loading steam library install folder faster space disco lento rapido espacio biblioteca" }, { "game-share", "export import preset config friend exportar importar amigo configuracion" }, { "my-pcs", "family home computers fleet several parents familia casa computadoras varias papas" },
            { "undo-all", "reset restore revert back to normal default restablecer revertir volver todo" }, { "report", "bug feedback contact developer error suggestion idea contacto sugerencia fallo" }, { "part-missing", "add unknown missing power supply cooler case not found agregar desconocida fuente gabinete" },
            { "screens", "monitor refresh rate hz hertz hercios hdr resolution hdmi displayport blurry best sharp worth set frecuencia resolucion borroso pantalla mejor nitida" }, { "repair-install", "reinstall in-place upgrade iso reset keep files reinstalar restablecer conservar archivos" }, { "scam", "fraud estafa estafado hacked teamviewer anydesk remote access gift card phone call support fraude hackeado acceso remoto llamada tarjeta de regalo" },
            { "lost-file", "find file search missing document photo find deleted recycle bin buscar perdido documento foto borrado papelera" }, { "opens", "default app association file type extension pdf browser predeterminada asociacion extension navegador" }, { "empty", "empty blank folders clean up directories vacias limpiar" },
            { "game-crash", "crash closes itself stops desktop freeze exit cierra solo se congela falla" }, { "ready", "headset audio device hdr notifications focus assist do not disturb auriculares notificaciones no molestar" }, { "phone", "fps temperature second screen remote mobile qr celular movil telefono segunda pantalla temperatura" }, { "worst", "backup recovery key bitlocker emergency disaster prepared stolen dead respaldo clave recuperacion emergencia robo preparado" },
            { "changed-back", "reset settings undone after update restored default privacy telemetry restablecidos despues de actualizar cambio configuracion" }, { "block", "firewall offline no internet program stop phone home cortafuegos sin conexion bloquear programa" }, { "error-code", "0x code number message hresult stop code blue screen codigo numero mensaje pantalla azul" }, { "icons", "desktop layout position arrange mixed up moved shortcuts escritorio posicion ordenar mezclados accesos directos" },
            { "awake", "caffeine sleep insomnia stay on no sleep presentation download cafeina no dormir despierta encendida presentacion descarga" }, { "pick-screen", "monitor display buy 4k oled 144hz ultrawide comprar pantalla" }, { "quiet", "noise loud fan silent hum whine ruido ruidosa ventilador silenciosa silencio zumbido" }
        };

        // Buttons that say what they do only next to their card or list: "Run", "Open", "Refresh"…
        static readonly string[] GenericEn = { "Run", "Open", "Refresh", "Close", "OK", "Cancel", "Stop", "Check again", "Close the output", "Scan again", "Analyze" };
        static HashSet<string> generic;

        readonly MainForm main;
        List<Spot> spots;

        public Finder(MainForm m) { main = m; }

        public static string Fold(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in (s ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString().Replace('-', ' ').Replace('…', ' ');
        }

        public void Reset() { spots = null; }

        void Build()
        {
            if (generic == null) generic = new HashSet<string>(GenericEn.Select(L.T).Concat(GenericEn), StringComparer.OrdinalIgnoreCase);
            var list = new List<Spot>();
            foreach (var key in main.Keys)
            {
                var page = main.PageOf(key);
                string title = L.T(page.Title);
                string words;
                PageWords.TryGetValue(key, out words);
                list.Add(new Spot { Text = title, Key = key, Words = words ?? "", Page = true });
                // Which tab each part of the page belongs to.
                var tabOf = new Dictionary<Control, Tuple<int, string>>();
                foreach (var ts in All(page).OfType<TabStrip>())
                    for (int i = 0; i < ts.Pages.Count; i++)
                    {
                        tabOf[ts.Pages[i]] = Tuple.Create(i, ts.Buttons[i].Text);
                        string own; PageWords.TryGetValue(key + ":" + i, out own);
                        list.Add(new Spot { Text = ts.Buttons[i].Text, Where = title, Words = own ?? "", Key = key, Tab = i, Target = ts.Buttons[i] });
                    }
                Crawl(page, key, title, -1, tabOf, list);
            }
            // Tools that only open from a menu or the list of all tools: found too, and picking one opens it. The others get their extra words.
            foreach (var h in MyTools.All.Where(h => !(h.Advanced && Settings.Simple)))
            {
                string name = L.T(h.Name), more; ToolWords.TryGetValue(h.Id, out more); var there = list.Where(s => !s.Page && string.Equals(s.Text.TrimEnd('…'), name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (there.Count == 0) list.Add(new Spot { Text = name, Where = string.Join(" › ", h.Where.Split('|').Select(L.T)), Words = L.T(h.Desc) + " " + more, Key = "tool", Tool = h.Id }); else foreach (var s in there) s.Words += " " + more;
            }
            // The same name in the same place once.
            spots = list.GroupBy(s => s.Text + "|" + s.Where).Select(g => g.First()).ToList();
            foreach (var s in spots) { s.fText = Fold(s.Text); s.fOwn = Fold(s.Text + " " + s.Words); s.fAll = Fold(s.Text + " " + s.Where + " " + s.Words); }
        }

        static IEnumerable<Control> All(Control c)
        {
            foreach (Control ch in c.Controls)
            {
                yield return ch;
                foreach (var d in All(ch)) yield return d;
            }
        }

        void Crawl(Control c, string key, string where, int tab, Dictionary<Control, Tuple<int, string>> tabOf, List<Spot> list)
        {
            foreach (Control ch in c.Controls)
            {
                if (ch is TabStrip || ch is DataGridView || ch is DetailsPane || ch is UpgradePane) continue;   // the panel's buttons change with each row
                string w = where; int t = tab;
                Tuple<int, string> tb;
                if (tabOf.TryGetValue(ch, out tb)) { t = tb.Item1; w = where + " › " + tb.Item2; }
                string[] nm;
                if (named.TryGetValue(ch, out nm))
                {
                    list.Add(new Spot { Text = nm[0], Where = w, Words = nm[1], Key = key, Tab = t, Target = ch });
                    w = w + " › " + nm[0];
                }
                else if (menus.ContainsKey(ch)) foreach (string one in menus[ch]) list.Add(new Spot { Text = one, Where = w, Key = key, Tab = t, Target = ch });
                else if ((ch is ButtonBase) && ch.Text.Length > 1 && ch.Text.Length < 70 && !generic.Contains(ch.Text.Trim()))
                    list.Add(new Spot { Text = ch.Text, Where = w, Key = key, Tab = t, Target = ch });
                Crawl(ch, key, w, t, tabOf, list);
            }
        }

        // Every word typed must be in its name, its keywords or where it is, and at least one in its own name or keywords
        // ("services" finds the Background services tab, not each button on it; "services turn off" finds that button).
        // Best first: the name starts with what was typed, then a word in the name does, then anywhere.
        public List<Spot> Search(string q, int max = 8)
        {
            q = Fold(q).Trim();
            if (q.Length == 0) return new List<Spot>();
            if (spots == null) Build();
            var words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return spots.Where(s => words.All(x => s.fAll.Contains(x)) && words.Any(x => s.fOwn.Contains(x)) && !Ui.HiddenBySimple(s.Target) && !Hidden(s.Target))
                        .Select(s => new { s, r = Rank(s, q, words) })
                        .OrderBy(x => x.r).ThenBy(x => x.s.Page ? 0 : 1).ThenBy(x => x.s.Text.Length)
                        .Take(max).Select(x => x.s).ToList();
        }

        // A button that is switched off right now (Stop while nothing runs, Restart now before a language change).
        // Only its own setting counts: tabs that aren't open hide everything on them, and those are still found.
        static readonly System.Reflection.MethodInfo getState = typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
        static bool Hidden(Control c)
        {
            if (c == null || getState == null) return false;
            try { return !(bool)getState.Invoke(c, new object[] { 0x2 /* STATE_VISIBLE */ }); } catch { return false; }
        }

        static int Rank(Spot s, string q, string[] words)
        {
            if (s.fText.StartsWith(q)) return 0;
            if (words.All(x => (" " + s.fText).Contains(" " + x))) return 1;
            if (words.All(x => s.fText.Contains(x))) return 2;
            return 3;
        }

        public void Open(Spot s)
        {
            if (s == null || s.Key == null) return;
            if (s.Tool != null) { var h = MyTools.Get(s.Tool); if (h != null) main.BeginInvoke(new Action(() => h.Open(main))); return; }
            main.Go(s.Tab >= 0 ? s.Key + ":" + s.Tab : s.Key);
            var t = s.Target;
            if (t == null || t is Button && ((Button)t).Parent is TabStrip) return;
            main.BeginInvoke(new Action(() =>
            {
                // The section it's in comes into view first (its title too), then the tool itself.
                Control section = null;
                for (var p = t.Parent; p != null && section == null; p = p.Parent) if (named.ContainsKey(p)) section = p;
                for (var p = t.Parent; p != null; p = p.Parent)
                {
                    var sc = p as ScrollableControl;
                    if (sc == null || !sc.AutoScroll) continue;
                    if (section != null && section != sc && sc.Contains(section)) sc.ScrollControlIntoView(section);
                    sc.ScrollControlIntoView(t);
                    break;
                }
                Flash(t);   // pointed out, never focused: a second Enter mustn't press a Run button
            }));
        }

        static readonly HashSet<Control> flashing = new HashSet<Control>();

        // Points it out for a moment: an outline on a button, a highlight on a card or a setting.
        static void Flash(Control c)
        {
            if (!flashing.Add(c)) return;   // already lit: a second one would keep the highlight colour as its "before"
            var timer = new Timer { Interval = 1600 };
            var b = c as Button;
            if (b != null && b.FlatStyle == FlatStyle.Flat)
            {
                b.FlatAppearance.BorderColor = Theme.Accent; b.FlatAppearance.BorderSize = Ui.S(2);
                timer.Tick += (s, e) => { timer.Dispose(); b.FlatAppearance.BorderSize = 0; flashing.Remove(c); };
            }
            else
            {
                var old = c.BackColor;
                c.BackColor = Theme.Select;
                var gray = c.Controls.OfType<Label>().Where(l => l.ForeColor == Theme.Muted).ToList(); foreach (var l in gray) l.ForeColor = Theme.Text;   // gray is hard to read on the highlight
                timer.Tick += (s, e) => { timer.Dispose(); c.BackColor = old; foreach (var l in gray) l.ForeColor = Theme.Muted; flashing.Remove(c); };
            }
            timer.Start();
        }
    }

    // The search box in the sidebar and its list of matches.
    class FinderBox : Panel
    {
        public readonly TextBox Box;
        readonly ListBox list;
        public Control List { get { return list; } }
        readonly Finder finder;
        readonly Form form;
        List<Finder.Spot> found = new List<Finder.Spot>();

        public FinderBox(Form host, Finder f)
        {
            form = host; finder = f;
            Dock = DockStyle.Top; Height = Ui.S(46); BackColor = Theme.Side; Padding = new Padding(Ui.S(6), Ui.S(4), Ui.S(4), Ui.S(10));
            // The shortcut is part of the hint when it fits (the Spanish words are longer).
            string cue = L.T("Find a tool"), withKey = cue + " (Ctrl+F)";
            Box = Ui.SearchBox(TextRenderer.MeasureText(withKey, Theme.Sub).Width <= Ui.S(180) ? withKey : cue, 190);
            Box.Dock = DockStyle.Top; Box.Margin = new Padding(0);
            Box.AccessibleName = L.T("Find a tool");
            Controls.Add(Box);
            list = new ListBox
            {
                Visible = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Ui.S(46), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel, ForeColor = Theme.Text,
                IntegralHeight = false, AccessibleName = L.T("Tools found"), TabStop = false
            };
            list.DrawItem += DrawItem;
            host.Controls.Add(list);

            Box.TextChanged += (s, e) => Refill();
            Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && list.Visible && found.Count > 0) { list.Focus(); list.SelectedIndex = Math.Min(found.Count - 1, list.SelectedIndex + 1); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { Pick(list.SelectedIndex >= 0 ? list.SelectedIndex : 0); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { Box.Text = ""; Hide2(); e.Handled = e.SuppressKeyPress = true; }
            };
            list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { Pick(list.SelectedIndex); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape || (e.KeyCode == Keys.Up && list.SelectedIndex <= 0)) { Box.Focus(); Box.SelectionStart = Box.TextLength; e.Handled = e.SuppressKeyPress = true; }
            };
            list.MouseClick += (s, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0) Pick(i); };
            list.MouseMove += (s, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0 && i != list.SelectedIndex) list.SelectedIndex = i; };
            Box.LostFocus += (s, e) => form.BeginInvoke(new Action(() => { if (!list.Focused && !Box.Focused) Hide2(); }));
            list.LostFocus += (s, e) => form.BeginInvoke(new Action(() => { if (!list.Focused && !Box.Focused) Hide2(); }));
        }

        public void Start() { Box.Focus(); Box.SelectAll(); if (Box.TextLength > 0) Refill(); }

        void Refill()
        {
            found = finder.Search(Box.Text);
            list.BeginUpdate();
            list.Items.Clear();
            if (Box.Text.Trim().Length > 0 && found.Count == 0) list.Items.Add(L.T("No tool matches that. Try another word."));
            foreach (var s in found) list.Items.Add(s.Text);
            list.EndUpdate();
            if (list.Items.Count == 0) { Hide2(); return; }
            list.ItemHeight = Ui.S(46);   // follows the display scale if the window moved to another monitor
            var at = form.PointToClient(Box.PointToScreen(new Point(0, Box.Height + Ui.S(2))));
            list.Bounds = new Rectangle(at.X, at.Y, Ui.S(460), list.Items.Count * list.ItemHeight + Ui.S(2));
            list.SelectedIndex = found.Count > 0 ? 0 : -1;
            list.Visible = true;
            list.BringToFront();
        }

        void Hide2() { list.Visible = false; }

        public void PickFirst() { Pick(0); }

        void Pick(int i)
        {
            if (i < 0 || i >= found.Count) return;
            var s = found[i];
            form.ActiveControl = null;   // the window keeps the keyboard, not a hidden list or a button
            Hide2();
            Box.Text = "";
            Util.Log("Find a tool: " + s.Text + (s.Where.Length > 0 ? " (" + s.Where + ")" : ""));
            finder.Open(s);
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0 && found.Count > 0;
            using (var b = new SolidBrush(sel ? Theme.Select : Theme.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
            var r = new Rectangle(e.Bounds.X + Ui.S(12), e.Bounds.Y, e.Bounds.Width - Ui.S(20), e.Bounds.Height);
            if (found.Count == 0)
            {
                TextRenderer.DrawText(e.Graphics, list.Items[e.Index].ToString(), Theme.Base, r, Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                return;
            }
            var s = found[e.Index];
            if (s.Where.Length == 0)
                TextRenderer.DrawText(e.Graphics, s.Text, Theme.Bold, r, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            else
            {
                TextRenderer.DrawText(e.Graphics, s.Text, Theme.Bold, new Rectangle(r.X, r.Y + Ui.S(4), r.Width, Ui.S(20)), Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(e.Graphics, s.Where, Theme.Base, new Rectangle(r.X, r.Y + Ui.S(23), r.Width, Ui.S(20)), sel ? Theme.Text : Theme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }
        }
    }
}

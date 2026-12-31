using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCTuner
{
    // "On my phone": the live numbers as a small page for a phone in the same home network. Off until somebody turns it on. The address
    // has a long random part, only devices of a home network get an answer, and all the page can do is show numbers, start or stop a
    // recording and mark a moment. Nothing goes to the internet.
    static class Phone
    {
        const int Port = 47890, Most = 8; static TcpListener server; static Thread thread; static int open, port; static readonly object gate = new object(); static LiveMeter meter; static DateTime askedAt = DateTime.MinValue, lastSeen = DateTime.MinValue; static System.Threading.Timer rest; static LiveNow last; static DateTime lastAt = DateTime.MinValue; static bool holds;
        // The self-test puts stand-ins here: it only listens on this PC itself, with made-up numbers.
        internal static Func<IPAddress> Address = () => { var n = NetDevices.HomeAdapter(); return n == null ? null : n.GetIPProperties().UnicastAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && Home(a)); };
        // How Windows treats the network with this address: 0 public, 1 private, 2 a company's; and whether it's Wi-Fi.
        internal static Func<string, int[]> Kind = host =>
        {
            var n = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x => x.GetIPProperties().UnicastAddresses.Any(a => a.Address.ToString() == host)); if (n == null) return null;
            int at = n.GetIPProperties().GetIPv4Properties().Index; var o = Util.Wmi("SELECT NetworkCategory FROM MSFT_NetConnectionProfile WHERE InterfaceIndex = " + at, @"root\StandardCimv2").FirstOrDefault();
            return o == null ? null : new[] { Convert.ToInt32(o["NetworkCategory"]), n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 1 : 0 };
        };
        internal static Func<LiveNow> Read = Real; internal static Func<bool> May = () => Power.Armed; internal static int Wanted = Port; internal static Action Go = () => GameTuneDialog.Go();

        public static bool On { get { return Settings.Bool("phoneOn", false); } }
        public static bool Running { get { return server != null; } }
        public static DateTime Seen { get { return lastSeen; } }
        public static string Problem { get; private set; }
        internal static bool Home(IPAddress a) { if (a.AddressFamily == AddressFamily.InterNetworkV6 && a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); if (IPAddress.IsLoopback(a)) return true; if (a.AddressFamily != AddressFamily.InterNetwork) return false; uint n = NetDevices.Num(a); return n >> 24 == 10 || n >> 20 == 0xAC1 || n >> 16 == 0xC0A8; }

        // The part of the address nobody can guess. Kept, so that a bookmark on the phone goes on working.
        internal static string Token { get { string t = Settings.Get("phoneKey"); if (t == null || !Regex.IsMatch(t, "^[a-z2-7]{20}$")) Settings.Set("phoneKey", t = Fresh()); return t; } }
        static string Fresh() { var b = new byte[20]; using (var r = new RNGCryptoServiceProvider()) r.GetBytes(b); return new string(b.Select(x => "abcdefghijklmnopqrstuvwxyz234567"[x & 31]).ToArray()); }
        internal static void NewToken() { Settings.Set("phoneKey", Fresh()); }
        internal static string Link { get { var a = bound; return a == null ? null : "http://" + a + ":" + port + "/" + Token + "/"; } }
        static IPAddress bound;

        // null, or why not.
        public static string Start()
        {
            lock (gate)
            {
                if (server != null) return null; if (!May()) return Problem = "test"; var a = Address(); if (a == null) return Problem = L.T("This PC isn't connected to a home network right now.");
                for (int i = 0; ; i++) try { var s = new TcpListener(a, Wanted == 0 ? 0 : Wanted + i); s.ExclusiveAddressUse = true; s.Start(16); server = s; port = ((IPEndPoint)s.LocalEndpoint).Port; bound = a; break; } catch (SocketException ex) { if (i >= 5) return Problem = L.F("It couldn't start: {0}", ex.Message); }
                Problem = null; var mine = server; thread = new Thread(() => Listen(mine)) { IsBackground = true, Name = "Phone" }; thread.Start(); rest = new System.Threading.Timer(x => Rest(), null, 5000, 5000); return null;
            }
        }
        public static void Stop() { lock (gate) { if (server == null) return; try { server.Stop(); } catch (SocketException) { } server = null; bound = null; if (rest != null) rest.Dispose(); rest = null; } askedAt = DateTime.MinValue; Rest(); }
        internal static string Set(bool on) { Settings.SetBool("phoneOn", on); if (on) return Start(); Stop(); Problem = null; return null; }

        static void Listen(TcpListener s)
        {
            while (true)
            {
                TcpClient c; try { c = s.AcceptTcpClient(); } catch (SocketException) { if (server != s) return; Thread.Sleep(200); continue; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; }
                if (Volatile.Read(ref open) >= Most) { c.Close(); continue; } Interlocked.Increment(ref open); Task.Run(() => { try { using (c) Serve(c); } catch (IOException) { } catch (SocketException) { } catch (ObjectDisposedException) { } catch (Exception ex) { Util.Log("Phone: " + ex.Message); } finally { Interlocked.Decrement(ref open); } });
            }
        }

        // One question, one answer. More than 4 KB, or longer than three seconds, isn't a phone that asks for this page.
        static void Serve(TcpClient c)
        {
            c.ReceiveTimeout = c.SendTimeout = 3000; if (!Home(((IPEndPoint)c.Client.RemoteEndPoint).Address)) return; var s = c.GetStream(); var b = new byte[4096]; int n = 0; string head = null; var till = DateTime.UtcNow.AddSeconds(3); while (n < b.Length && DateTime.UtcNow < till) { int r = s.Read(b, n, b.Length - n); if (r <= 0) return; n += r; string t = Encoding.ASCII.GetString(b, 0, n); int e = t.IndexOf("\r\n\r\n", StringComparison.Ordinal); if (e >= 0) { head = t.Substring(0, e); break; } } if (head == null) return;
            string type, body = Answer(head, port, out type); int code = body == null ? 404 : 200; var o = Encoding.UTF8.GetBytes(body ?? ""); var h = Encoding.ASCII.GetBytes("HTTP/1.1 " + (code == 200 ? "200 OK" : "404 Not Found") + "\r\nContent-Type: " + type + "; charset=utf-8\r\nContent-Length: " + o.Length + "\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data:\r\nConnection: close\r\n\r\n"); s.Write(h, 0, h.Length); s.Write(o, 0, o.Length); s.Flush();
        }

        // null: not for you. The host has to be this address: a page on the internet can't be made to ask through the phone's browser.
        internal static string Answer(string head, int at, out string type)
        {
            type = "text/plain"; var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None); var q = lines[0].Split(' '); if (q.Length != 3) return null; string host = lines.Skip(1).Where(x => x.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)).Select(x => x.Substring(5).Trim()).FirstOrDefault(); if (host == null || bound != null && host != bound + ":" + at) return null;
            string want = "/" + Token + "/"; if (!Same(q[1].Length >= want.Length ? q[1].Substring(0, want.Length) : "", want)) return null; string rest_ = q[1].Substring(want.Length); lastSeen = DateTime.Now;
            if (q[0] == "GET" && rest_ == "") { type = "text/html"; return Page(); } if (q[0] == "GET" && rest_ == "now") { type = "application/json"; return Now(); } if (q[0] == "POST" && Regex.IsMatch(rest_, "^(start|stop|mark)$")) { type = "application/json"; return Do(rest_); } return null;
        }
        static bool Same(string a, string b) { int d = a.Length ^ b.Length; for (int i = 0; i < Math.Min(a.Length, b.Length); i++) d |= a[i] ^ b[i]; return d == 0; }   // as long for a wrong one as for the right one

        static string Do(string what) { string did = "no"; if (what == "mark") did = Recorder.Mark() ? "yes" : "no"; else if (what == "stop" && Recorder.On) { Recorder.Finish(); did = "yes"; } else if (what == "start" && !Recorder.On) { Go(); did = "yes"; } return "{\"done\":\"" + did + "\"}"; }

        // ---- The numbers ----

        static LiveNow Real()
        {
            lock (gate) { askedAt = DateTime.UtcNow; if (meter == null) { meter = new LiveMeter(); if (Power.Armed) { holds = Fps.Hold("phone") == null; } meter.Read(); Thread.Sleep(300); } var n = meter.Read(); if (Fps.On) n.Fps = Fps.Front(); return n; }
        }
        // Nobody looked for a while: nothing is measured then.
        static void Rest() { lock (gate) { if (meter == null || (DateTime.UtcNow - askedAt).TotalSeconds < 15) return; meter.Dispose(); meter = null; if (holds) Fps.Free("phone"); holds = false; } }

        static string V(double? v) { return v.HasValue ? Math.Round(v.Value).ToString("0", CultureInfo.InvariantCulture) : "null"; }
        internal static string J(string s) { var o = new StringBuilder("\""); foreach (char c in s ?? "") if (c == '"' || c == '\\') o.Append('\\').Append(c); else if (c < ' ' || c == '<' || c == '>' || c == '&' || c > '~') o.Append("\\u" + ((int)c).ToString("x4")); else o.Append(c); return o.Append('"').ToString(); }
        static readonly object one = new object();
        internal static string Now()
        {
            LiveNow n; lock (one) { if (last == null || (DateTime.UtcNow - lastAt).TotalMilliseconds > 700) { last = Read(); lastAt = DateTime.UtcNow; } n = last; } var r = Recorder.Now; string game = r != null && Recorder.Playing ? r.Game : ""; int secs = r != null && Recorder.Playing ? r.Ticks.Count : 0;
            return "{\"fps\":" + V(n.Fps) + ",\"cpu\":" + V(n.Cpu) + ",\"gpu\":" + V(n.Gpu) + ",\"temp\":" + V(n.Temp) + ",\"mem\":" + V(n.Mem) + ",\"vram\":" + V(n.GpuTotal > 0 ? 100.0 * n.GpuUsed / n.GpuTotal : (double?)null) + ",\"rec\":" + (Recorder.On ? "true" : "false") + ",\"game\":" + J(game) + ",\"time\":" + J(secs == 0 ? "" : Dips.Clock(secs)) + ",\"marks\":" + (r == null ? 0 : r.Marks.Count) + "}";
        }

        internal static string Page()
        {
            Func<string, string> h = s => WebUtility.HtmlEncode(L.T(s)); return @"<!DOCTYPE html><html lang=""" + (L.Es ? "es" : "en") + @"""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><meta name=""robots"" content=""noindex""><title>Cantos PC Tuner</title><style>
*{box-sizing:border-box}body{margin:0;background:#0f1420;color:#eef2fb;font:16px/1.4 system-ui,sans-serif;padding:16px;min-height:100vh}main{max-width:560px;margin:auto}h1{font-size:15px;font-weight:600;color:#9fb0cf;margin:0 0 12px;display:flex;justify-content:space-between;gap:12px}
.big{background:#182032;border-radius:16px;padding:16px;text-align:center}.big b{font-size:88px;line-height:1;font-variant-numeric:tabular-nums}.big span{display:block;color:#9fb0cf}canvas{width:100%;height:90px;margin-top:12px;display:block}
.grid{display:grid;grid-template-columns:1fr 1fr;gap:12px;margin:12px 0}.grid div{background:#182032;border-radius:16px;padding:12px 16px}.grid b{font-size:34px;font-variant-numeric:tabular-nums}.grid span{display:block;color:#9fb0cf;font-size:14px}.hot{color:#ffb454}
button{width:100%;border:0;border-radius:14px;padding:18px;font:600 18px system-ui,sans-serif;color:#fff;background:#1e6fe0;margin-top:12px}button.bad{background:#a63a4a}button.off{background:#33405c}button:active{filter:brightness(1.2)}#say{color:#9fb0cf;min-height:24px;margin-top:12px;text-align:center}@media(orientation:landscape){main{max-width:900px}.grid{grid-template-columns:repeat(5,1fr)}.big b{font-size:64px}}
</style></head><body><main><h1><span id=""game""></span><span id=""time""></span></h1><div class=""big""><b id=""fps"">–</b><span>" + h("Pictures a second") + @"</span><canvas id=""c""></canvas></div><div class=""grid""><div><b id=""temp"">–</b><span>" + h("Graphics card, warmth") + @"</span></div><div><b id=""gpu"">–</b><span>" + h("Graphics card") + @"</span></div><div><b id=""cpu"">–</b><span>" + h("Processor") + @"</span></div><div><b id=""mem"">–</b><span>" + h("Memory") + @"</span></div><div><b id=""vram"">–</b><span>" + h("The card's memory") + @"</span></div></div>
<button id=""rec"" type=""button""></button><button id=""mark"" class=""bad"" type=""button"" hidden>" + h("That felt bad") + @"</button><div id=""say"" role=""status""></div></main><script>
var T={start:" + J(L.T("Record the game")) + ",stop:" + J(L.T("Stop recording")) + ",wait:" + J(L.T("Waiting for a game…")) + ",gone:" + J(L.T("The PC doesn't answer. Is Cantos PC Tuner still open?")) + ",marked:" + J(L.T("Marked.")) + ",nofps:" + J(L.T("Pictures a second need administrator rights on the PC.")) + @"};
var $=function(i){return document.getElementById(i)},v=[],rec=false,miss=0;function put(i,x,u){$(i).textContent=x===null?'–':x+u}
function draw(){var c=$('c'),d=window.devicePixelRatio||1,w=c.clientWidth*d,h=c.clientHeight*d;c.width=w;c.height=h;var g=c.getContext('2d'),m=Math.max.apply(0,v.map(function(x){return x||0}).concat([60]))*1.1;g.strokeStyle='#5aa2ff';g.lineWidth=2*d;g.beginPath();var on=false;v.forEach(function(x,i){if(x===null){on=false;return}var X=w*(i+120-v.length)/119,Y=h-h*x/m;if(on)g.lineTo(X,Y);else g.moveTo(X,Y);on=true});g.stroke()}
function tick(){fetch('now',{cache:'no-store'}).then(function(r){return r.json()}).then(function(n){miss=0;rec=n.rec;put('fps',n.fps,'');put('temp',n.temp,' °C');$('temp').className=n.temp>=85?'hot':'';put('gpu',n.gpu,'%');put('cpu',n.cpu,'%');put('mem',n.mem,'%');$('mem').className=n.mem>=95?'hot':'';put('vram',n.vram,'%');v.push(n.fps);if(v.length>120)v.shift();draw();$('rec').textContent=rec?T.stop:T.start;$('rec').className=rec?'off':'';$('mark').hidden=!n.game;$('game').textContent=n.game||(rec?T.wait:'Cantos PC Tuner');$('time').textContent=n.time;if($('say').textContent===T.gone)$('say').textContent=''}).catch(function(){if(++miss>2){$('say').textContent=T.gone;put('fps',null,'')}}).then(function(){setTimeout(tick,1000)})}
function send(w,s){fetch(w,{method:'POST'}).then(function(r){return r.json()}).then(function(a){if(s&&a.done==='yes'){$('say').textContent=s;setTimeout(function(){if($('say').textContent===s)$('say').textContent=''},2500)}})}
$('rec').onclick=function(){send(rec?'stop':'start')};$('mark').onclick=function(){send('mark',T.marked)};tick();</script></body></html>";
        }
    }

    class PhoneDialog : CardDialog
    {
        internal readonly CheckBox Show_; readonly Label says, link, seen, net; readonly Button netGo; bool wifi; readonly PictureBox pic; readonly Button copy, fresh; readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1500 };
        public static void Open(IWin32Window owner) { using (var d = new PhoneDialog()) d.ShowDialog(owner); }

        internal PhoneDialog() : base("On my phone", 620)
        {
            var p = Part("The live numbers on your phone while you play", "Pictures a second, temperatures and how busy the parts are, on a page your phone opens. Nothing to install. The phone has to be in the same home network (Wi-Fi), and Cantos PC Tuner has to be open here. Nothing goes to the internet.");
            Show_ = Tick("Show them on my phone", Phone.On); p.Controls.Add(Show_); says = Says(p); pic = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, Visible = false, Margin = new Padding(0, Ui.S(12), 0, 0), BackColor = Color.White, AccessibleName = L.T("A code to scan with the phone's camera") }; p.Controls.Add(pic);
            link = new Label { UseMnemonic = false, AutoSize = true, MaximumSize = new Size(Inside, 0), Font = Theme.Mono, ForeColor = Theme.Text, BackColor = Theme.Panel, Visible = false, Margin = new Padding(0, Ui.S(10), 0, 0) }; p.Controls.Add(link); seen = Says(p); net = Says(p); netGo = Ui.Btn("Network settings", (s, e) => Util.Open(wifi ? "ms-settings:network-wifi" : "ms-settings:network-ethernet")); netGo.Visible = false; netGo.Margin = new Padding(0, Ui.S(8), 0, 0); p.Controls.Add(netGo); Activated += async (s, e) => await Net(); var help = Part("If the phone can't open it", "Windows may ask once whether Cantos PC Tuner may be reached in private networks: press Allow. Guest Wi-Fi often keeps devices apart, so use the normal one. Whoever has the address can see these numbers and start or stop a recording, and nothing else; “New address” locks everybody out.");
            copy = Ui.Btn("Copy the address", (s, e) => { if (Phone.Link != null) Lookup.Copy(Phone.Link); }); fresh = Ui.Btn("New address", (s, e) => { Phone.NewToken(); Fill(); }); foot.Controls.Add(copy); foot.Controls.Add(fresh); Show_.CheckedChanged += async (s, e) => await Switch(); tick.Tick += (s, e) => Seen(); FormClosed += (s, e) => tick.Dispose(); Fill(); tick.Start(); Ready();
        }
        internal string Answer { get { return says.Text; } }
        internal string Address { get { return link.Text; } }

        internal async Task Switch() { bool on = Show_.Checked; Show_.Enabled = false; await Task.Run(() => Phone.Set(on)); if (closing || IsDisposed) return; Show_.Enabled = true; Fill(); await Net(); }
        // Back from Windows' settings it looks again, so the hint goes away by itself.
        internal async Task Net() { int[] k = null; string at = Phone.Running ? Phone.Link : null; if (at != null) await Task.Run(() => { try { k = Phone.Kind(new Uri(at).Host); } catch (Exception ex) { Util.Log("Phone: " + ex.Message); } }); if (closing || IsDisposed) return; bool open = k != null && k[0] == 0; wifi = k != null && k[1] == 1; netGo.Visible = open; Tell(net, Sev.Warn, !open ? "" : L.T("Windows treats this network as a public one, like in a café, so your phone may not get through. If it's your own at home: open the network settings, click your network, and choose “Private network”.")); }
        internal string Hint { get { return net.Text; } }
        void Fill()
        {
            string at = Phone.Running ? Phone.Link : null; var old = pic.Image; pic.Image = at == null ? null : Qr.Picture(at, Ui.S(230)); if (old != null) old.Dispose(); pic.Visible = pic.Image != null; link.Text = at ?? ""; link.Visible = copy.Enabled = fresh.Enabled = at != null; Tell(says, at != null ? Sev.Good : Phone.Problem != null ? Sev.Warn : Sev.Info, at != null ? L.T("Point the phone's camera at the code, or type the address into its browser.") : Phone.On ? Phone.Problem ?? L.T("It starts with Cantos PC Tuner.") : ""); Seen();
        }
        void Seen() { bool now = Phone.Running && (DateTime.Now - Phone.Seen).TotalSeconds < 6; Tell(seen, Sev.Good, now ? L.T("A phone is looking right now.") : ""); }
    }
}

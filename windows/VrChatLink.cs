using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using MeaMod.DNS.Model;
using MeaMod.DNS.Multicast;

namespace SizeSwitch
{
    public static class Osc
    {
        static int Pad(int n) => (n + 4) & ~3;
        public static byte[] Float(string address, float value)
        {
            var a = Encoding.ASCII.GetBytes(address);
            var b = new byte[Pad(a.Length) + 8];
            a.CopyTo(b, 0);
            var i = Pad(a.Length);
            b[i] = (byte)','; b[i + 1] = (byte)'f';
            var f = BitConverter.GetBytes(value); if (BitConverter.IsLittleEndian) Array.Reverse(f);
            f.CopyTo(b, i + 4);
            return b;
        }
        public static byte[] Bool(string address, bool value)
        {
            var a = Encoding.ASCII.GetBytes(address); var i = Pad(a.Length);
            var b = new byte[i + 4]; a.CopyTo(b, 0); b[i] = (byte)','; b[i + 1] = (byte)(value ? 'T' : 'F');
            return b;
        }
        static string Str(byte[] b, ref int i, int end)
        {
            var s = i; while (i < end && b[i] != 0) i++;
            if (i >= end) throw new FormatException();
            var r = Encoding.UTF8.GetString(b, s, i - s);
            i = s + Pad(i - s);
            return r;
        }
        static int Int(byte[] b, int i) => (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];

        /// <summary>Reads a message or bundle. Only the first argument matters to this app.</summary>
        public static void Read(byte[] b, int start, int len, Action<string, object> got)
        {
            int i = start, end = start + len;
            var addr = Str(b, ref i, end);
            if (addr == "#bundle")
            {
                i += 8;
                while (i + 4 <= end) { var n = Int(b, i); i += 4; if (n <= 0 || i + n > end) return; Read(b, i, n, got); i += n; }
                return;
            }
            var tags = Str(b, ref i, end);
            object v = null;
            if (tags.Length > 1)
                switch (tags[1])
                {
                    case 'T': v = true; break;
                    case 'F': v = false; break;
                    case 'i': v = Int(b, i); break;
                    case 'f': v = BitConverter.ToSingle(BitConverter.GetBytes(Int(b, i)), 0); break;
                    case 's': v = Str(b, ref i, end); break;
                }
            got(addr, v);
        }
        public static bool Truthy(object v) => v is bool t ? t : v is int i ? i != 0 : v is float f ? f > 0.5f : v is decimal m && m > 0.5m;
        public static double? Number(object v)
        {
            if (v is bool || v == null || v is string) return null;
            try { var d = Convert.ToDouble(v); return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d; } catch { return null; }
        }
    }

    /// <summary>
    /// Finds VRChat on this PC and announces this app to it. Listing the network adapters can take a
    /// second or more on some PCs, so this is only ever created on a background thread.
    /// </summary>
    class Discovery : IDisposable
    {
        readonly MulticastService mdns; readonly ServiceDiscovery sd;
        readonly List<ServiceProfile> profiles = new List<ServiceProfile>();
        public Discovery(string name, int httpPort, int udpPort, Action<string> found)
        {
            mdns = new MulticastService { UseIpv6 = false, IgnoreDuplicateMessages = true };
            sd = new ServiceDiscovery(mdns);
            mdns.NetworkInterfaceDiscovered += (s, e) => Ask();
            mdns.AnswerReceived += (s, e) =>
            {
                try
                {
                    foreach (var srv in e.Message.Answers.Concat(e.Message.AdditionalRecords).OfType<SRVRecord>())
                        if (srv.Name.Labels[0].StartsWith("VRChat-Client") && srv.Name.Labels.Contains("_oscjson") && srv.TTL > TimeSpan.Zero)
                            found("http://127.0.0.1:" + srv.Port);
                }
                catch { }
            };
            mdns.Start();
            foreach (var p in new[] { new ServiceProfile(name, "_oscjson._tcp", (ushort)httpPort, new[] { IPAddress.Loopback }),
                                      new ServiceProfile(name, "_osc._udp", (ushort)udpPort, new[] { IPAddress.Loopback }) })
            { sd.Advertise(p); profiles.Add(p); }
            Ask();
        }
        /// <summary>
        /// VRChat looks for apps once when it starts and after that only listens. So this app has to speak up:
        /// asking the network for OSC apps makes it answer its own question, and VRChat hears that answer.
        /// VRChat registers the app again each time, so this is only repeated when it clearly wasn't noticed.
        /// </summary>
        public void Ask() { try { mdns.SendQuery("_oscjson._tcp.local"); } catch { } }
        public void Dispose() { foreach (var p in profiles) sd.Unadvertise(p); sd.Dispose(); mdns.Stop(); }
    }

    /// <summary>
    /// Talks to VRChat. Sends to its OSC port, and receives by announcing itself over OSCQuery,
    /// so it can run next to other OSC apps without fighting over port 9001.
    /// Events fire on background threads.
    /// </summary>
    public class VrChatLink : IDisposable
    {
        /// <summary>Raised with the avatar ID each time it's read directly, as opposed to VRChat announcing a change.</summary>
        public const string AvatarIdSeen = "avatar-id";
        public event Action<string, object> Message;
        public event Action<bool> ConnectedChanged;
        public bool Connected { get; private set; }
        bool Hearing => (DateTime.UtcNow - lastMessage).TotalSeconds < 20;
        public string ServiceName { get; } = "SizeSwitch-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        public int UdpPort { get; private set; }
        public int HttpPort { get; private set; }

        readonly UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        UdpClient oldPort;
        TcpListener http;
        Discovery discovery;
        volatile IPEndPoint target = new IPEndPoint(IPAddress.Loopback, 9000);
        volatile string vrcHttp;
        volatile bool stopped, noticed;
        DateTime lastMessage = DateTime.MinValue;

        public void Start()
        {
            UdpPort = ((IPEndPoint)udp.Client.LocalEndPoint).Port;
            IgnoreResets(udp);
            Run(() => Listen(udp));
            http = new TcpListener(IPAddress.Loopback, 0); http.Start();
            HttpPort = ((IPEndPoint)http.LocalEndpoint).Port;
            Run(Serve);
            Run(ReadMenu);
            Run(() => { try { discovery = new Discovery(ServiceName, HttpPort, UdpPort, Found); } catch { } Watch(); });
        }

        static void Run(ThreadStart a) => new Thread(a) { IsBackground = true }.Start();
        // Windows reports "nobody is listening" on a UDP socket as an error on the next read; turn that off.
        static void IgnoreResets(UdpClient c) { try { c.Client.IOControl(-1744830452, new byte[4], null); } catch { } }

        void Ask() => discovery?.Ask();

        void Found(string url)
        {
            if (vrcHttp != null) return;
            var info = Get(url + "/?HOST_INFO");
            if (info == null) return;
            if (info.TryGetValue("OSC_PORT", out var p) && p is int port && port > 0) target = new IPEndPoint(IPAddress.Loopback, port);
            vrcHttp = url;
        }

        void Watch()
        {
            int misses = 0, quiet = 0, tries = 0;
            for (var n = 0; !stopped; n++)
            {
                var url = vrcHttp;
                if (url != null)
                {
                    // Reading these directly gives the right height straight away, even if VRChat was already running.
                    if (Get(url + "/?HOST_INFO") == null) { if (++misses >= 2) { vrcHttp = null; misses = 0; } }
                    else
                    {
                        misses = 0;
                        var id = AvatarNow(url); if (!string.IsNullOrEmpty(id)) Raise(AvatarIdSeen, id);
                        foreach (var a in new[] { "/avatar/eyeheightscalingallowed", "/avatar/eyeheight", "/avatar/parameters/ScaleFactor" })
                        {
                            var node = Get(url + a);
                            if (node != null && node.TryGetValue("VALUE", out var v) && v is IList l && l.Count > 0 && l[0] != null) Raise(a, l[0]);
                        }
                    }
                }
                else if (n % 3 == 0) Ask();
                if (vrcHttp == null) { noticed = false; tries = 0; quiet = 0; }
                else if (Hearing) quiet = 0;
                else if (++quiet >= (noticed ? 25 : 3) && tries < (noticed ? 3 : 5)) { quiet = 0; tries++; Ask(); } // Each step is about 2 seconds.
                var now = vrcHttp != null || Hearing;
                if (now != Connected) { Connected = now; ConnectedChanged?.Invoke(now); }
                Thread.Sleep(2000);
            }
        }

        /// <summary>True while menu presses are being read directly because VRChat isn't sending them.</summary>
        public bool ReadingMenu { get; private set; }
        public event Action MenuReadStarted;

        /// <summary>
        /// Backup for when VRChat never registers this app. Its app detection can get stuck until it's restarted, but it still
        /// answers questions, so this watches the menu's values several times a second. Only changes are passed on.
        /// </summary>
        void ReadMenu()
        {
            const string at = "/avatar/parameters/SizeSwitch";
            Dictionary<string, object> last = null; string worn = null; var checkedAt = DateTime.MinValue;
            while (!stopped)
            {
                var url = vrcHttp;
                if (url == null || (DateTime.UtcNow - lastMessage).TotalSeconds < 5) { last = null; ReadingMenu = false; Thread.Sleep(500); continue; }
                var node = Get(url + at);
                if (node == null || !node.TryGetValue("CONTENTS", out var c) || !(c is Dictionary<string, object> all))
                { last = null; ReadingMenu = false; Thread.Sleep(1500); continue; } // This avatar has no size menu.
                var now = new Dictionary<string, object>();
                foreach (var p in all)
                    if (p.Value is Dictionary<string, object> n && n.TryGetValue("VALUE", out var v) && v is IList l && l.Count > 0) now[p.Key] = l[0];
                if (last == null) { last = now; worn = AvatarNow(url); ReadingMenu = true; try { MenuReadStarted?.Invoke(); } catch { } }
                Func<string, bool> changed = k => now.TryGetValue(k, out var a) && last.TryGetValue(k, out var b) && !Equals(a, b);
                if ((changed("Smooth") || changed("Speed")) && (DateTime.UtcNow - checkedAt).TotalSeconds > 1)
                {
                    // Loading another avatar also changes these values, which mustn't be mistaken for someone changing them.
                    Thread.Sleep(250); checkedAt = DateTime.UtcNow;
                    var id = AvatarNow(url);
                    if (id != worn) { last = null; if (!string.IsNullOrEmpty(id)) Raise("/avatar/change", id); continue; }
                }
                foreach (var p in now) if (changed(p.Key)) Raise(at + "/" + p.Key, p.Value);
                last = now;
                Thread.Sleep(40);
            }
        }

        static string AvatarNow(string url)
        {
            var n = Get(url + "/avatar/change");
            return n != null && n.TryGetValue("VALUE", out var v) && v is IList l && l.Count > 0 ? l[0] as string : null;
        }

        static Dictionary<string, object> Get(string url)
        {
            try
            {
                var r = (HttpWebRequest)WebRequest.Create(url);
                r.Timeout = 1500; r.ReadWriteTimeout = 1500; r.Proxy = null;
                using (var resp = r.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                    return new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(sr.ReadToEnd()) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        void Raise(string a, object v) { try { Message?.Invoke(a, v); } catch { } }

        void Listen(UdpClient c)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            while (!stopped)
            {
                byte[] b;
                try { b = c.Receive(ref from); }
                catch (ObjectDisposedException) { return; }
                catch { if (stopped || c.Client == null) return; Thread.Sleep(20); continue; }
                lastMessage = DateTime.UtcNow;
                try { Osc.Read(b, 0, b.Length, Raise); } catch { }
            }
        }

        /// <summary>Fallback for setups where OSCQuery is blocked. Returns false if another app holds port 9001.</summary>
        public bool UseOldPort(bool on)
        {
            if (!on) { var o = oldPort; oldPort = null; o?.Close(); return true; }
            if (oldPort != null) return true;
            try { var c = new UdpClient(new IPEndPoint(IPAddress.Loopback, 9001)); IgnoreResets(c); oldPort = c; Run(() => Listen(c)); return true; }
            catch { return false; }
        }

        public void SetHeight(double meters) => Send(Osc.Float("/avatar/eyeheight", (float)meters));
        public void SetParameter(string name, bool value) => Send(Osc.Bool("/avatar/parameters/" + name, value));
        public void SetParameter(string name, float value) => Send(Osc.Float("/avatar/parameters/" + name, value));
        void Send(byte[] b)
        {
            try { udp.Send(b, b.Length, target); } catch { }
        }

        void Serve()
        {
            while (!stopped)
            {
                TcpClient c;
                try { c = http.AcceptTcpClient(); } catch { if (stopped) return; continue; }
                ThreadPool.QueueUserWorkItem(_ => { try { Answer(c); } catch { } finally { c.Close(); } });
            }
        }

        void Answer(TcpClient c)
        {
            c.ReceiveTimeout = c.SendTimeout = 2000;
            var s = c.GetStream();
            var sr = new StreamReader(s, Encoding.ASCII);
            var parts = (sr.ReadLine() ?? "").Split(' ');
            string line; while (!string.IsNullOrEmpty(line = sr.ReadLine())) { }
            var url = parts.Length > 1 ? parts[1] : "/";
            var path = url.Split('?')[0];
            object o;
            if (url.Contains("HOST_INFO"))
                o = new Dictionary<string, object> {
                    { "NAME", ServiceName }, { "OSC_IP", "127.0.0.1" }, { "OSC_PORT", UdpPort }, { "OSC_TRANSPORT", "UDP" },
                    { "EXTENSIONS", new Dictionary<string, bool> { { "ACCESS", true }, { "CLIPMODE", false }, { "RANGE", true }, { "TYPE", true }, { "VALUE", true } } } };
            else
            {
                noticed = true; // Someone who found us is reading what we want to receive.
                // Listing /avatar asks VRChat for avatar changes, eye height and every avatar parameter.
                var avatar = Node("/avatar"); avatar["CONTENTS"] = new Dictionary<string, object> { { "change", Leaf("/avatar/change", "s") }, { "eyeheight", Leaf("/avatar/eyeheight", "f") } };
                var root = Node("/"); root["CONTENTS"] = new Dictionary<string, object> { { "avatar", avatar } };
                o = path == "/avatar" ? avatar : path == "/avatar/change" ? Leaf(path, "s") : path == "/avatar/eyeheight" ? Leaf(path, "f") : path == "/" ? root : Node(path);
            }
            var body = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(o));
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nPragma: no-cache\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n");
            s.Write(head, 0, head.Length); s.Write(body, 0, body.Length); s.Flush();
        }
        static Dictionary<string, object> Node(string p) => new Dictionary<string, object> { { "FULL_PATH", p }, { "ACCESS", 0 } };
        static Dictionary<string, object> Leaf(string p, string t) => new Dictionary<string, object> { { "FULL_PATH", p }, { "ACCESS", 2 }, { "TYPE", t } };

        public void Dispose()
        {
            stopped = true;
            try { discovery?.Dispose(); } catch { }
            try { http?.Stop(); } catch { }
            udp.Close(); UseOldPort(false);
        }
    }

    /// <summary>
    /// A setting that exists in two places: here and in the avatar's menu. Whoever changed it last wins, except that an
    /// avatar loading in always takes the app's setting, since its own value is only a default.
    /// </summary>
    public class Mirrored
    {
        readonly string param; readonly bool isBool; readonly VrChatLink link; readonly object gate = new object();
        double value; bool matched = true; int pushes; DateTime nextPush;
        /// <summary>Someone changed it in the avatar's menu.</summary>
        public event Action Changed;
        public Mirrored(VrChatLink link, string param, bool isBool, double value) { this.link = link; this.param = param; this.isBool = isBool; this.value = value; }
        bool Same(double a, double b) => Math.Abs(a - b) < (isBool ? 0.5 : 0.003);

        public double Value
        {
            get { lock (gate) return value; }
            set { lock (gate) { if (Same(this.value, value)) { this.value = value; return; } this.value = value; } Push(0); }
        }
        public void Push(double delay) { lock (gate) { matched = false; pushes = 4; nextPush = DateTime.UtcNow.AddSeconds(delay); } }
        public void Got(object v)
        {
            var n = v is bool b ? (b ? 1 : 0) : Osc.Number(v); if (n == null) return;
            lock (gate)
            {
                if (Same(n.Value, value)) { matched = true; return; }
                if (!matched) return; // Ours hasn't landed yet, so this is the old value.
                value = n.Value;
            }
            Changed?.Invoke();
        }
        public void Tick()
        {
            double v;
            lock (gate)
            {
                if (pushes == 0 || DateTime.UtcNow < nextPush) return;
                // One send always goes out. Repeats cover an avatar that's still loading, then we stop waiting.
                if (matched && pushes < 4) { pushes = 0; return; }
                if (--pushes == 0) { matched = true; return; }
                nextPush = DateTime.UtcNow.AddSeconds(1); v = value;
            }
            Send(v);
        }
        /// <summary>VRChat reports a value as 0 until its first change, so this changes it and back to make it report the truth.</summary>
        public void Nudge() { Push(0.2); var v = Value; Send(isBool ? 1 - v : v > 0.5 ? v - 0.05 : v + 0.05); }
        void Send(double v) { if (isBool) link.SetParameter(param, v > 0.5); else link.SetParameter(param, (float)v); }
    }

    /// <summary>Current height, default height and the smooth/instant change. Call Tick about 60 times a second.</summary>
    public class HeightControl
    {
        readonly VrChatLink link;
        readonly object gate = new object();
        double? current, firstSeen, scale;
        double? learned;
        Glide glide; DateTime started, lastChange = DateTime.UtcNow;
        public bool Allowed { get; private set; } = true;
        public event Action<string> MenuPressed;
        readonly Mirrored smooth, speed;
        /// <summary>Smooth resizing or its time was changed in the avatar's menu.</summary>
        public event Action SmoothFlipped, SecondsTurned;
        public bool Smooth { get => smooth.Value > 0.5; set => smooth.Value = value ? 1 : 0; }
        public double Seconds { get => Math.Round(speed.Value * MenuParam.MaxSeconds, 1); set => speed.Value = value / MenuParam.MaxSeconds; }

        public HeightControl(VrChatLink link, bool smoothOn, double seconds)
        {
            this.link = link;
            smooth = new Mirrored(link, MenuParam.Smooth, true, smoothOn ? 1 : 0); smooth.Changed += () => SmoothFlipped?.Invoke();
            speed = new Mirrored(link, MenuParam.Speed, false, seconds / MenuParam.MaxSeconds); speed.Changed += () => SecondsTurned?.Invoke();
            link.Message += OnMessage;
            link.ConnectedChanged += on => { if (on) { smooth.Push(0); speed.Push(0); } };
            link.MenuReadStarted += () => { smooth.Nudge(); speed.Nudge(); };
        }
        public double? Current { get { lock (gate) return current; } }
        public bool Moving { get { lock (gate) return glide != null; } }
        /// <summary>The avatar's own size: from ScaleFactor when VRChat gives it, otherwise the first height seen on this avatar.</summary>
        public double? AvatarSize { get { lock (gate) return learned ?? firstSeen; } }
        /// <summary>Looks up the person's own reset height for an avatar ID.</summary>
        public Func<string, double?> CustomDefault = id => null;
        public string AvatarId { get { lock (gate) return avatarId; } }
        /// <summary>Where Reset goes: the person's own choice for this avatar, or else the avatar's size.</summary>
        public double? Default { get { var id = AvatarId; return (id == null ? null : CustomDefault(id)) ?? AvatarSize; } }
        string avatarId, otherId;

        void Changed(string id)
        {
            smooth.Push(0.5); speed.Push(0.5);
            lock (gate) { liveUntil = DateTime.MinValue; avatarId = id; otherId = null; glide = null; current = firstSeen = scale = learned = null; lastChange = DateTime.UtcNow; }
        }
        void SawId(string id)
        {
            lock (gate)
            {
                if (avatarId == null) avatarId = id;
                if (avatarId == id) { otherId = null; return; }
                // One odd reading can just be old news. Two in a row means the change message never reached us.
                if (otherId != id) { otherId = id; return; }
            }
            Changed(id);
            if (link.ReadingMenu) { smooth.Nudge(); speed.Nudge(); }
        }

        void OnMessage(string a, object v)
        {
            if (a == "/avatar/eyeheight")
            {
                var h = Osc.Number(v);
                if (h > 0) lock (gate) { if (glide == null) { if (current == null || Math.Abs(current.Value - h.Value) > 1e-4) lastChange = DateTime.UtcNow; current = h; } if (firstSeen == null) firstSeen = h; }
            }
            else if (a == "/avatar/parameters/ScaleFactor") { lock (gate) { var f = Osc.Number(v); if (f != scale) lastChange = DateTime.UtcNow; scale = f; } }
            else if (a == "/avatar/parameters/" + MenuParam.Smooth) smooth.Got(v);
            else if (a == "/avatar/parameters/" + MenuParam.Speed) speed.Got(v);
            else if (a == "/avatar/change") Changed(v as string);
            else if (a == VrChatLink.AvatarIdSeen) SawId((string)v);
            else if (a == "/avatar/eyeheightscalingallowed") Allowed = Osc.Truthy(v);
            else if (a.StartsWith("/avatar/parameters/" + MenuParam.Prefix) && Osc.Truthy(v))
            {
                var p = a.Substring("/avatar/parameters/".Length);
                if (p == MenuParam.Reset) { Reset(); MenuPressed?.Invoke("Reset"); }
                else { var m = MenuParam.ToMeters(p); if (m != null) { Set(m.Value); MenuPressed?.Invoke(Units.FeetShort(m.Value)); } }
            }
        }
        // Learned once per avatar, and only after both values have sat still, so a half-updated pair can't skew it.
        void Learn()
        {
            if (learned != null || glide != null || !(current > 0) || !(scale > 0) || (DateTime.UtcNow - lastChange).TotalSeconds < 1) return;
            var d = current.Value / scale.Value;
            if (Units.InRange(d)) learned = d;
        }

        public void Reset() { var d = Default; if (d != null) Set(d.Value); }
        public void Set(double meters)
        {
            lock (gate)
            {
                if (Allowed && InLiveRange(current) && InLiveRange(meters)) liveUntil = DateTime.UtcNow.AddSeconds((Smooth ? Seconds : 0) + CatchUpSeconds);
                if (Smooth && Seconds > 0 && current > 0 && Math.Abs(current.Value - meters) > 0.0005) { glide = new Glide(current.Value, meters, Seconds); started = DateTime.UtcNow; return; }
                glide = null; current = meters; lastChange = DateTime.UtcNow;
            }
            link.SetHeight(meters);
        }
        // The smooth sync tool on the avatar shows other people this size until VRChat's own size reaches them.
        const double Octaves = 4, CatchUpSeconds = 4; // Octaves must match unity/SizeSwitchSync.cs.
        DateTime liveUntil, nextLive, nextRepeat; double lastLive = double.NaN; bool resizing;
        double LiveOf(double meters) => Math.Log(meters / learned.Value, 2) / Octaves;
        bool InLiveRange(double? meters) => learned != null && meters > 0 && Math.Abs(LiveOf(meters.Value)) <= 1;
        void SendLive()
        {
            double v; bool on, repeat; var now = DateTime.UtcNow;
            lock (gate)
            {
                on = liveUntil > now && learned != null;
                if (on == resizing && now < nextLive) return;
                nextLive = now.AddMilliseconds(50);
                repeat = now > nextRepeat || on != resizing; if (repeat) nextRepeat = now.AddSeconds(2);
                v = learned != null && current > 0 ? Math.Max(-1, Math.Min(1, LiveOf(current.Value))) : double.NaN;
                if (Math.Abs(v - lastLive) < 1e-5 && !repeat) return;
                lastLive = v; resizing = on;
            }
            if (!double.IsNaN(v)) link.SetParameter("SizeSwitch/Live", (float)v);
            if (repeat) link.SetParameter("SizeSwitch/Resizing", on);
        }
        public void Stop() { link.SetParameter("SizeSwitch/Resizing", false); }

        public void Tick()
        {
            smooth.Tick(); speed.Tick(); SendLive();
            double h;
            lock (gate)
            {
                if (glide == null) { Learn(); return; }
                h = glide.At((DateTime.UtcNow - started).TotalSeconds, out var done);
                current = h; if (done) { glide = null; lastChange = DateTime.UtcNow; }
            }
            link.SetHeight(h);
        }
    }
}

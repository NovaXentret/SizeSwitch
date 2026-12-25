package app.sizeswitch;

import java.io.BufferedReader;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.HttpURLConnection;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.MulticastSocket;
import java.net.NetworkInterface;
import java.net.Inet4Address;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/**
 * Finds VRChat on the network and talks to it.
 *
 * A headset running VRChat answers questions over the network, so its height and menu can be read directly.
 * VRChat on a PC only answers programs on that same PC, so there this app depends on VRChat noticing it
 * and sending changes. Both routes run side by side and whichever works is used.
 */
final class Link {
    static final class Host {
        String name = "", ip; int oscPort = 9000, httpPort; boolean manual; long seen;
        boolean answers; // Its OSCQuery server can be read from here.
        String id() { return ip + "/" + name; }
    }
    interface Listener { void message(String address, Object value); void changed(); void menuReadStarted(); }

    static final String MENU = "/avatar/parameters/SizeSwitch";
    final String serviceName;
    private final Listener listener;
    private final Map<String, Host> hosts = new HashMap<>();
    private volatile Host target;
    private volatile boolean stopped, noticed;
    private volatile long heard = -100000;
    volatile boolean readingMenu;
    private DatagramSocket osc; private ServerSocket http; private MulticastSocket mdns;
    private volatile InetAddress self;
    private final List<Thread> threads = Collections.synchronizedList(new ArrayList<>());
    private final InetAddress group;
    /** Marks our own questions, since they come back to us and answering them would make VRChat register us twice. */
    private final int tag = 1 + new java.util.Random().nextInt(65000);

    Link(String serviceName, Listener l) throws Exception { this.serviceName = serviceName; listener = l; group = InetAddress.getByName("224.0.0.251"); }
    private static long now() { return System.nanoTime() / 1000000; }

    void start() throws Exception {
        osc = new DatagramSocket();
        http = new ServerSocket(0);
        self = localAddress();
        run(this::listen); run(this::serve); run(this::discover); run(this::watch); run(this::readMenu);
    }
    private void run(Runnable r) { Thread t = new Thread(r); t.setDaemon(true); threads.add(t); t.start(); }
    private void sleep(long ms) { try { Thread.sleep(ms); } catch (InterruptedException e) { /* stopping */ } }

    void stop() {
        stopped = true;
        try { if (self != null) { announce(0); } } catch (Exception e) { /* leaving anyway */ }
        close();
        for (Thread t : new ArrayList<>(threads)) t.interrupt();
    }
    private void close() {
        try { if (osc != null) osc.close(); } catch (Exception e) { }
        try { if (http != null) http.close(); } catch (Exception e) { }
        try { if (mdns != null) mdns.close(); } catch (Exception e) { }
    }

    // ---- What the rest of the app sees

    List<Host> found() {
        synchronized (hosts) {
            List<Host> l = new ArrayList<>(hosts.values());
            Collections.sort(l, (a, b) -> a.id().compareTo(b.id()));
            return l;
        }
    }
    Host target() { return target; }
    boolean hearing() { return now() - heard < 20000; }
    /** Something is really there: it answered, or it's sending. */
    boolean connected() { Host t = target; return t != null && (t.answers || hearing() || noticed && now() - t.seen < 100000); }
    /** Presses in the avatar's menu will reach this app. */
    boolean menuWorks() { return hearing() || readingMenu || noticed; }

    void choose(Host h) {
        if (h == target) return;
        target = h; heard = -100000; noticed = false; readingMenu = false; if (h != null) h.answers = false;
        listener.changed();
        if (h != null) introduceSoon = true;
    }
    Host addManual(String ip) {
        Host h = new Host(); h.ip = ip; h.manual = true;
        synchronized (hosts) {
            for (Host x : hosts.values()) if (x.ip.equals(ip)) { h = x; break; }
            hosts.put(h.id(), h);
        }
        listener.changed(); return h;
    }
    void forget(Host h) { synchronized (hosts) { hosts.remove(h.id()); } if (target == h) choose(null); else listener.changed(); }

    void setHeight(double m) { send("/avatar/eyeheight", m); }
    void setParameter(String name, Object v) { send("/avatar/parameters/" + name, v); }
    private void send(String address, Object v) {
        Host t = target; if (t == null) return;
        byte[] b = Osc.message(address, v);
        try { osc.send(new DatagramPacket(b, b.length, InetAddress.getByName(t.ip), t.oscPort)); } catch (Exception e) { /* Wi-Fi dropped; the next one may work */ }
    }

    // ---- Receiving

    private void listen() {
        byte[] buf = new byte[65536];
        while (!stopped) {
            try {
                DatagramPacket p = new DatagramPacket(buf, buf.length); osc.receive(p);
                Host t = target;
                // Only the chosen VRChat is listened to, so nobody else on the Wi-Fi can steer your height.
                if (t == null || !sameMachine(p.getAddress(), t.ip)) continue;
                heard = now();
                Osc.read(p.getData(), 0, p.getLength(), listener::message);
            } catch (Exception e) { if (stopped) return; }
        }
    }
    /** This VRChat runs on the same device as the app. */
    boolean isHere(Host h) { InetAddress me = self; return h.ip.startsWith("127.") || me != null && me.getHostAddress().equals(h.ip); }
    private boolean sameMachine(InetAddress from, String ip) {
        if (from.getHostAddress().equals(ip)) return true;
        InetAddress me = self; // On the headset itself, its own address and 127.0.0.1 are the same place.
        return from.isLoopbackAddress() && me != null && me.getHostAddress().equals(ip);
    }

    private void serve() {
        while (!stopped) {
            try { Socket s = http.accept(); run(() -> { try (Socket c = s) { answer(c); } catch (Exception e) { } finally { threads.remove(Thread.currentThread()); } }); }
            catch (Exception e) { if (stopped) return; sleep(200); }
        }
    }
    private void answer(Socket c) throws Exception {
        c.setSoTimeout(3000);
        BufferedReader r = new BufferedReader(new InputStreamReader(c.getInputStream(), StandardCharsets.US_ASCII));
        String first = r.readLine(); if (first == null) return;
        String line; while ((line = r.readLine()) != null && !line.isEmpty()) { }
        String[] w = first.split(" "); String url = w.length > 1 ? w[1] : "/", path = url.split("\\?")[0];
        InetAddress me = self; String body;
        String change = "{\"FULL_PATH\":\"/avatar/change\",\"ACCESS\":2,\"TYPE\":\"s\"}", eye = "{\"FULL_PATH\":\"/avatar/eyeheight\",\"ACCESS\":2,\"TYPE\":\"f\"}";
        String avatar = "{\"FULL_PATH\":\"/avatar\",\"ACCESS\":0,\"CONTENTS\":{\"change\":" + change + ",\"eyeheight\":" + eye + "}}";
        if (url.contains("HOST_INFO")) body = "{\"NAME\":\"" + serviceName + "\",\"OSC_IP\":\"" + (me == null ? "127.0.0.1" : me.getHostAddress()) + "\",\"OSC_PORT\":" + osc.getLocalPort()
                + ",\"OSC_TRANSPORT\":\"UDP\",\"EXTENSIONS\":{\"ACCESS\":true,\"CLIPMODE\":false,\"RANGE\":true,\"TYPE\":true,\"VALUE\":true}}";
        else {
            Host t = target; if (t != null && sameMachine(c.getInetAddress(), t.ip)) noticed = true; // VRChat found us and is reading what we want.
            body = path.equals("/avatar") ? avatar : path.equals("/avatar/change") ? change : path.equals("/avatar/eyeheight") ? eye
                    : path.equals("/") ? "{\"FULL_PATH\":\"/\",\"ACCESS\":0,\"CONTENTS\":{\"avatar\":" + avatar + "}}" : "{\"FULL_PATH\":\"/none\",\"ACCESS\":0}";
        }
        byte[] b = body.getBytes(StandardCharsets.UTF_8); OutputStream o = c.getOutputStream();
        o.write(("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + b.length + "\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
        o.write(b); o.flush();
    }

    // ---- Finding each other

    static InetAddress localAddress() {
        InetAddress best = null;
        try {
            for (NetworkInterface n : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!n.isUp() || n.isLoopback() || n.isPointToPoint()) continue;
                for (InetAddress a : Collections.list(n.getInetAddresses()))
                    if (a instanceof Inet4Address && a.isSiteLocalAddress() && (best == null || n.getName().startsWith("wlan"))) best = a;
                    else if (a instanceof Inet4Address && best == null) best = a;
            }
        } catch (Exception e) { /* no network yet */ }
        return best;
    }

    private void multicast(byte[] b) throws Exception { MulticastSocket s = mdns; if (s != null) s.send(new DatagramPacket(b, b.length, group, 5353)); }
    private void announce(int ttl) throws Exception {
        InetAddress me = self; if (me == null) return;
        multicast(Dns.answer(serviceName, Dns.JSON, http.getLocalPort(), me, ttl));
        multicast(Dns.answer(serviceName, Dns.UDP, osc.getLocalPort(), me, ttl));
    }
    private volatile boolean introduceSoon;

    private void discover() {
        while (!stopped) {
            InetAddress me = localAddress(); self = me;
            if (me == null) { sleep(2000); continue; }
            try (MulticastSocket s = new MulticastSocket(5353)) {
                s.setNetworkInterface(NetworkInterface.getByInetAddress(me)); s.setTimeToLive(255);
                s.joinGroup(new InetSocketAddress(group, 5353), NetworkInterface.getByInetAddress(me));
                s.setSoTimeout(1000); mdns = s; introduceSoon = true;
                byte[] buf = new byte[9000]; long asked = -100000; int asks = 0, quietTries = 0; long introduced = -100000;
                while (!stopped && Objects.equals(me, localAddress())) {
                    Host t = target; boolean settled = t != null && (t.answers || hearing());
                    // Ask often at first, then ease off. Never ask while VRChat is plainly there.
                    if (!settled && now() - asked > Math.min(30000, 3000L << Math.min(asks, 4))) { multicast(Dns.query(tag, Dns.JSON, Dns.UDP)); asked = now(); asks++; }
                    // VRChat looks for apps only when it starts and just listens after that, so speak up, then wait for it to respond.
                    if (introduceSoon && target != null) { introduceSoon = false; quietTries = 0; announce(120); introduced = now(); }
                    else if (target != null && !hearing() && now() - introduced > (noticed ? 50000 : 8000) && quietTries < (noticed ? 2 : 5)) { quietTries++; announce(120); introduced = now(); }
                    DatagramPacket p = new DatagramPacket(buf, buf.length);
                    try { s.receive(p); } catch (java.net.SocketTimeoutException e) { continue; }
                    try { packet(p); } catch (Exception e) { /* not something we understand */ }
                }
            } catch (Exception e) { if (!stopped) sleep(2000); }
            mdns = null;
        }
    }

    /** Where each VRChat listens for OSC, from its announcement. A PC can't be asked directly. */
    private final Map<String, Integer> ports = new HashMap<>();

    private void packet(DatagramPacket p) throws Exception {
        Dns.Packet d = Dns.parse(p.getData(), p.getLength());
        if (!d.response) {
            InetAddress me = self; if (d.id == tag) return;
            for (String q : d.questions) for (String t : new String[]{Dns.JSON, Dns.UDP})
                if (q.equalsIgnoreCase(t) || q.equalsIgnoreCase(serviceName + "." + t)) {
                    multicast(Dns.answer(serviceName, t, t.equals(Dns.JSON) ? http.getLocalPort() : osc.getLocalPort(), me, 120));
                }
            return;
        }
        String ip = p.getAddress().getHostAddress();
        for (Dns.Service s : d.services) if (s.type.equals(Dns.UDP) && s.ttl != 0 && s.name.startsWith("VRChat-Client")) {
            ports.put(ip + "/" + s.name, s.port);
            synchronized (hosts) { Host h = hosts.get(ip + "/" + s.name); if (h != null && !h.answers) h.oscPort = s.port; }
        }
        for (Dns.Service s : d.services) {
            if (!s.type.equals(Dns.JSON) || !s.name.startsWith("VRChat-Client")) continue;
            boolean news = false; Host h;
            synchronized (hosts) {
                h = hosts.get(ip + "/" + s.name);
                if (s.ttl == 0) { if (h != null) hosts.remove(h.id()); news = h != null; }
                else {
                    // A restarted VRChat has a new name but the same address: carry on with the new one.
                    if (h == null) {
                        for (Host x : new ArrayList<>(hosts.values())) if (x.ip.equals(ip)) { hosts.remove(x.id()); if (h == null) h = x; }
                        if (h == null) h = new Host();
                        h.ip = ip; h.name = s.name; h.manual = false; hosts.put(h.id(), h); news = true;
                    }
                    if (h.httpPort != s.port) { h.httpPort = s.port; news = true; }
                    h.seen = now();
                }
            }
            Integer port = ports.get(ip + "/" + s.name); if (h != null && port != null && !h.answers) h.oscPort = port;
            if (news) { if (h == target) { introduceSoon = true; noticed = false; } listener.changed(); }
        }
    }

    // ---- Reading VRChat directly

    @SuppressWarnings("unchecked")
    private Map<String, Object> get(Host h, String path) {
        if (h == null || h.httpPort == 0) return null;
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL("http://" + h.ip + ":" + h.httpPort + path).openConnection(java.net.Proxy.NO_PROXY);
            c.setConnectTimeout(1500); c.setReadTimeout(1500);
            try (InputStream in = c.getInputStream()) {
                ByteArrayOutputStream b = new ByteArrayOutputStream(); byte[] buf = new byte[8192]; int n;
                while ((n = in.read(buf)) > 0) b.write(buf, 0, n);
                Object o = Json.parse(new String(b.toByteArray(), StandardCharsets.UTF_8));
                return o instanceof Map ? (Map<String, Object>) o : null;
            }
        } catch (Exception e) {
            try { InputStream es = c == null ? null : c.getErrorStream(); if (es != null) es.close(); } catch (Exception x) { }
            return null;
        }
    }
    private static Object first(Map<String, Object> node) {
        Object v = node == null ? null : node.get("VALUE");
        return v instanceof List && !((List<?>) v).isEmpty() ? ((List<?>) v).get(0) : null;
    }

    private void watch() {
        int misses = 0;
        while (!stopped) {
            Host t = target;
            if (t != null && t.httpPort != 0) {
                Map<String, Object> info = get(t, "/?HOST_INFO");
                if (t != target) continue;
                if (info != null) {
                    misses = 0; Object port = info.get("OSC_PORT"); if (port instanceof Double && (Double) port > 0) t.oscPort = ((Double) port).intValue();
                    boolean was = t.answers; t.answers = true; if (!was) listener.changed();
                    Object id = first(get(t, "/avatar/change")); if (id instanceof String && !((String) id).isEmpty()) listener.message("avatar-id", id);
                    for (String a : new String[]{"/avatar/eyeheightscalingallowed", "/avatar/eyeheight", "/avatar/parameters/ScaleFactor"}) { Object v = first(get(t, a)); if (v != null) listener.message(a, v); }
                } else if (++misses >= 2 && t.answers) { t.answers = false; listener.changed(); }
            }
            sleep(2000);
        }
    }

    /** Backup for when VRChat isn't sending: watches the menu's values several times a second and passes on changes. */
    private void readMenu() {
        Map<String, Object> last = null; Object worn = null; long checked = 0; Host from = null;
        while (!stopped) {
            Host t = target;
            if (t == null || !t.answers || now() - heard < 5000 || t != from) { last = null; readingMenu = false; from = t; sleep(t != null && t.answers && now() - heard >= 5000 ? 10 : 500); continue; }
            Map<String, Object> node = get(t, MENU); Object c = node == null ? null : node.get("CONTENTS");
            if (!(c instanceof Map)) { last = null; readingMenu = false; sleep(1500); continue; } // No size menu on this avatar.
            Map<String, Object> now = new HashMap<>();
            for (Map.Entry<?, ?> e : ((Map<?, ?>) c).entrySet()) { @SuppressWarnings("unchecked") Object v = e.getValue() instanceof Map ? first((Map<String, Object>) e.getValue()) : null; if (v != null) now.put((String) e.getKey(), v); }
            if (last == null) { last = now; worn = first(get(t, "/avatar/change")); readingMenu = true; listener.menuReadStarted(); }
            if ((changed(last, now, "Smooth") || changed(last, now, "Speed")) && now() - checked > 1000) {
                // Loading another avatar changes these too, which mustn't look like someone changing them.
                sleep(250); checked = now(); Object id = first(get(t, "/avatar/change"));
                if (!Objects.equals(id, worn)) { last = null; if (id instanceof String) listener.message("/avatar/change", id); continue; }
            }
            for (String k : now.keySet()) if (changed(last, now, k)) listener.message(MENU + "/" + k, now.get(k));
            last = now; sleep(50);
        }
    }
    private static boolean changed(Map<String, Object> a, Map<String, Object> b, String k) { return a.containsKey(k) && b.containsKey(k) && !Objects.equals(a.get(k), b.get(k)); }
}

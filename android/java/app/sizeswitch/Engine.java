package app.sizeswitch;

import android.content.Context;
import android.content.SharedPreferences;
import android.net.wifi.WifiManager;
import android.os.Handler;
import android.os.Looper;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Random;

/** The one running copy of everything that talks to VRChat, shared by the screen and the background service. */
final class Engine {
    static final class Size { String name; double m; Size(String n, double m) { name = n; this.m = m; } }
    private static Engine instance;
    static synchronized Engine get(Context c) { if (instance == null) instance = new Engine(c.getApplicationContext()); return instance; }

    final SharedPreferences prefs;
    /** Running on the headset itself rather than on a phone next to it. */
    final boolean headset;
    final List<Size> presets = new ArrayList<>();
    private final Context app; private final Handler main = new Handler(Looper.getMainLooper());
    Control control; Link link; final Update update;
    private WifiManager.MulticastLock multicast;
    private Runnable screen; private boolean queued;
    /** The service and the screen each hold it open. */
    private boolean screenOpen, keep;

    private Engine(Context c) {
        app = c; prefs = c.getSharedPreferences("sizeswitch", 0); headset = isHeadset(c); update = new Update(c, prefs, this::changed);
        String saved = prefs.getString("presets", null);
        if (saved == null) for (int ft : new int[]{1, 3, 5, 6, 8, 10, 15, 20}) presets.add(new Size(ft + " ft", ft * Units.M_PER_FT));
        else for (String l : saved.split("\n")) { int t = l.indexOf('\t'); if (t > 0) try { double m = Double.parseDouble(l.substring(0, t)); if (Units.inRange(m)) presets.add(new Size(l.substring(t + 1), m)); } catch (NumberFormatException e) { } }
        control = new Control(prefs.getBoolean("smooth", true), prefs.getFloat("seconds", 2));
        control.defaults = id -> { String v = prefs.getString("default " + id, null); return v == null ? null : Double.valueOf(v); };
        control.changed = this::changed;
        if (!prefs.contains("service")) prefs.edit().putString("service", "SizeSwitch-" + String.format(Locale.ROOT, "%04x", new Random().nextInt(65536))).apply();
    }

    boolean running() { return link != null; }
    boolean keepRunning() { return prefs.getBoolean("keep", true); }

    synchronized void hold(boolean fromScreen, boolean on) {
        if (fromScreen) screenOpen = on; else keep = on;
        if ((screenOpen || keep) && link == null) start(); else if (!screenOpen && !keep && link != null) stop();
    }
    private void start() {
        try {
            WifiManager w = (WifiManager) app.getSystemService(Context.WIFI_SERVICE);
            if (w != null) { multicast = w.createMulticastLock("SizeSwitch"); multicast.setReferenceCounted(false); multicast.acquire(); }
        } catch (Exception e) { multicast = null; }
        try {
            Link l = new Link(prefs.getString("service", "SizeSwitch"), control);
            control.link = l; link = l; l.start();
            String ip = prefs.getString("manual", null); if (ip != null) l.addManual(ip);
            control.start();
        } catch (Exception e) { control.say("Couldn't use the network: " + e.getMessage()); }
        changed();
    }
    private void stop() {
        Link l = link; link = null; control.link = null; control.stop();
        // Says goodbye on the network, which isn't allowed on the main thread.
        if (l != null) new Thread(() -> { l.setParameter("SizeSwitch/Resizing", false); l.stop(); }).start();
        if (multicast != null) { multicast.release(); multicast = null; }
        Control old = control;
        control = new Control(old.isSmooth(), old.seconds()); control.defaults = old.defaults; control.changed = this::changed;
    }

    void show(Runnable r) { screen = r; }
    /** Gathers bursts of changes into at most one screen update per frame or so. */
    private void changed() {
        synchronized (main) { if (queued) return; queued = true; }
        main.postDelayed(() -> { synchronized (main) { queued = false; } pick(); remember(); Runnable s = screen; if (s != null) s.run(); }, 33);
    }

    private static boolean isHeadset(Context c) {
        String maker = android.os.Build.MANUFACTURER.toLowerCase(Locale.ROOT);
        return maker.contains("oculus") || maker.contains("meta") || maker.contains("pico")
                || (c.getResources().getConfiguration().uiMode & android.content.res.Configuration.UI_MODE_TYPE_MASK) == android.content.res.Configuration.UI_MODE_TYPE_VR_HEADSET;
    }
    /** Uses the VRChat picked last time, or the only one there is. */
    private void pick() {
        Link l = link; if (l == null) return;
        if (headset && !prefs.getBoolean("elsewhere", false)) {
            // On a headset it's the VRChat right here, and never someone else's on the same Wi-Fi unless it was picked by hand.
            Link.Host here = null; for (Link.Host h : l.found()) if (l.isHere(h)) here = h;
            if (l.target() != here) use(here, false); return;
        }
        Link.Host t = l.target(); List<Link.Host> found = l.found(); String last = prefs.getString("ip", null);
        if (t != null && found.contains(t)) return;
        for (Link.Host h : found) if (h.ip.equals(last)) { use(h, false); return; }
        if (found.size() == 1 && last == null) use(found.get(0), false);
        else if (t != null) use(null, false);
    }
    void use(Link.Host h, boolean chosen) {
        Link l = link; if (l == null || l.target() == h) return;
        control.forgetAvatar(); l.choose(h);
        if (chosen && headset) prefs.edit().putBoolean("elsewhere", h != null && !l.isHere(h)).apply();
        if (h != null && (chosen || prefs.getString("ip", null) == null)) prefs.edit().putString("ip", h.ip).apply();
    }
    void addManual(String ip) {
        Link l = link; if (l == null) return;
        Link.Host h = l.addManual(ip); prefs.edit().putString("manual", ip).apply(); use(h, true);
    }
    void forget(Link.Host h) {
        SharedPreferences.Editor e = prefs.edit(); if (link != null && link.target() == h) e.remove("elsewhere"); if (h.ip.equals(prefs.getString("manual", null))) e.remove("manual"); if (h.ip.equals(prefs.getString("ip", null))) e.remove("ip"); e.apply();
        Link l = link; if (l != null) l.forget(h);
    }

    private void remember() {
        if (prefs.getBoolean("smooth", true) != control.isSmooth() || prefs.getFloat("seconds", 2) != (float) control.seconds())
            prefs.edit().putBoolean("smooth", control.isSmooth()).putFloat("seconds", (float) control.seconds()).apply();
    }
    void savePresets() {
        StringBuilder b = new StringBuilder(); for (Size s : presets) b.append(s.m).append('\t').append(s.name).append('\n');
        prefs.edit().putString("presets", b.toString()).apply();
    }
    void setDefault(String avatar, Double m) { SharedPreferences.Editor e = prefs.edit(); if (m == null) e.remove("default " + avatar); else e.putString("default " + avatar, String.valueOf(m)); e.apply(); changed(); }
}

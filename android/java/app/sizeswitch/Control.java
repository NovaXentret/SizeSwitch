package app.sizeswitch;

import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;

/** Your height: where it is, where it's going, and where Reset goes. Same behavior as the PC app. */
final class Control implements Link.Listener {
    interface Defaults { Double get(String avatarId); }
    static final String P = "/avatar/parameters/", PRE = "SizeSwitch/";
    static final double MAX_SECONDS = 10;

    Link link;
    final Mirrored smooth, speed;
    Defaults defaults = id -> null;
    /** Something worth showing changed. May run on any thread. */
    volatile Runnable changed = () -> { };
    volatile String note = "";
    volatile boolean allowed = true;
    private Double current, firstSeen, scale, learned; private String avatarId, otherId;
    private double from, to; private long started, lastChange = now(); private boolean moving, unsure;
    /** An instant change waiting to be sent. Android forbids network use from button presses, so the clock thread sends it. */
    private Double jump;
    private final ScheduledExecutorService clock = Executors.newSingleThreadScheduledExecutor(r -> { Thread t = new Thread(r, "glide"); t.setDaemon(true); return t; });

    Control(boolean smoothOn, double seconds) {
        Mirrored.Sender s = (p, v) -> { Link l = link; if (l != null) l.setParameter(p, v); };
        smooth = new Mirrored(s, PRE + "Smooth", true, smoothOn ? 1 : 0);
        speed = new Mirrored(s, PRE + "Speed", false, seconds / MAX_SECONDS);
        smooth.changed = () -> say("Avatar menu: smooth resizing " + (isSmooth() ? "on" : "off"));
        speed.changed = () -> say("Avatar menu: resizing takes " + String.format(java.util.Locale.ROOT, "%.1f", seconds()) + " seconds");
    }
    private static long now() { return System.nanoTime() / 1000000; }
    void start() { clock.scheduleWithFixedDelay(() -> { try { tick(); } catch (Exception e) { } }, 16, 16, TimeUnit.MILLISECONDS); }
    void stop() { clock.shutdownNow(); }
    void say(String s) { note = s; changed.run(); }

    boolean isSmooth() { return smooth.get() > 0.5; }
    void setSmooth(boolean on) { smooth.set(on ? 1 : 0); changed.run(); }
    double seconds() { return Math.round(speed.get() * MAX_SECONDS * 10) / 10.0; }
    void setSeconds(double s) { speed.set(Math.max(0, Math.min(MAX_SECONDS, s)) / MAX_SECONDS); changed.run(); }

    synchronized Double current() { return current; }
    synchronized String avatarId() { return avatarId; }
    synchronized Double avatarSize() { return learned != null ? learned : firstSeen; }
    Double custom() { String id = avatarId(); return id == null ? null : defaults.get(id); }
    Double resetsTo() { Double c = custom(); return c != null ? c : avatarSize(); }

    boolean reset() { Double d = resetsTo(); if (d == null) return false; set(d); return true; }
    void set(double m) {
        synchronized (this) {
            if (isSmooth() && seconds() > 0 && current != null && current > 0 && Math.abs(current - m) > 0.0005) { from = current; to = m; started = System.nanoTime(); moving = true; return; }
            // If we resize before VRChat ever told us the height, its original size can't be known until the avatar changes.
            if (current == null && firstSeen == null) unsure = true;
            moving = false; current = m; jump = m; lastChange = now();
        }
        changed.run();
    }

    void tick() {
        smooth.tick(); speed.tick();
        double h; Double j;
        synchronized (this) { j = jump; jump = null; }
        if (j != null) { Link l = link; if (l != null) l.setHeight(j); }
        synchronized (this) {
            if (!moving) {
                // Learned once per avatar, after both values have sat still, so a half-updated pair can't skew it.
                if (learned == null && current != null && scale != null && current > 0 && scale > 0 && now() - lastChange > 1000) { double d = current / scale; if (Units.inRange(d)) { learned = d; } else return; } else return;
                h = -1;
            } else {
                double t = (System.nanoTime() - started) / 1e9 / seconds();
                if (!(t < 1)) { h = to; moving = false; lastChange = now(); }
                else { t = t * t * (3 - 2 * t); h = from * Math.pow(to / from, t); } // Equal ratios, so growing looks as even as shrinking.
                current = h;
            }
        }
        Link l = link; if (h > 0 && l != null) l.setHeight(h);
        changed.run();
    }

    private void avatar(String id) {
        smooth.push(500); speed.push(500);
        synchronized (this) { avatarId = id; otherId = null; moving = unsure = false; current = firstSeen = scale = learned = null; lastChange = now(); }
        changed.run();
    }

    @Override public void message(String a, Object v) {
        if (a.equals("/avatar/eyeheight") && v instanceof Double) {
            double h = (Double) v; if (!(h > 0) || Double.isInfinite(h)) return;
            synchronized (this) {
                if (!moving) { if (current == null || Math.abs(current - h) > 1e-4) lastChange = now(); current = h; }
                if (firstSeen == null && !unsure) firstSeen = h;
            }
            changed.run();
        } else if (a.equals(P + "ScaleFactor") && v instanceof Double) synchronized (this) { if (!v.equals(scale)) lastChange = now(); scale = (Double) v; }
        else if (a.equals("/avatar/change")) avatar(v instanceof String ? (String) v : null);
        else if (a.equals("avatar-id")) {
            boolean other;
            synchronized (this) {
                if (avatarId == null) avatarId = (String) v;
                other = !v.equals(avatarId);
                // One odd reading can be old news. Two in a row means the change message never reached us.
                if (!other) otherId = null; else if (!v.equals(otherId)) { otherId = (String) v; return; }
            }
            if (other) { avatar((String) v); if (link.readingMenu) menuReadStarted(); }
        } else if (a.equals("/avatar/eyeheightscalingallowed")) { boolean ok = !Boolean.FALSE.equals(v); if (ok != allowed) { allowed = ok; changed.run(); } }
        else if (a.equals(P + PRE + "Smooth")) smooth.got(v);
        else if (a.equals(P + PRE + "Speed")) speed.got(v);
        else if (a.startsWith(P + PRE) && Boolean.TRUE.equals(v)) {
            String n = a.substring((P + PRE).length());
            if (n.equals("Reset")) { say(reset() ? "Avatar menu: Reset" : "Can't reset yet: this avatar's own size isn't known. Switch avatars once and it will be."); return; }
            try { double m = Integer.parseInt(n) / 1000.0; if (Units.inRange(m)) { set(m); say("Avatar menu: " + Units.feetShort(m)); } } catch (NumberFormatException e) { /* not a size */ }
        }
    }
    /** A different VRChat was picked, or its connection changed. */
    void forgetAvatar() { synchronized (this) { avatarId = otherId = null; moving = unsure = false; current = firstSeen = scale = learned = null; } allowed = true; smooth.push(300); speed.push(300); }
    @Override public void changed() { changed.run(); }
    @Override public void menuReadStarted() { smooth.nudge(); speed.nudge(); }
}

package app.sizeswitch;

import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInstaller;
import android.os.Build;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.security.MessageDigest;
import java.util.List;
import java.util.Map;

/** Looks for a newer release on GitHub, and installs it when asked. Android itself refuses anything not signed with the same key as this copy. */
final class Update {
    static String API = "https://api.github.com/repos/NovaXentret/SizeSwitch/releases/latest", FILES = "https://github.com/NovaXentret/SizeSwitch/releases/download/";
    static final String PAGE = "https://github.com/NovaXentret/SizeSwitch/releases/latest";
    private static final long EVERY = 12 * 3600000L; private static final int BIGGEST = 50000000;

    private final Context app; private final SharedPreferences prefs; private final Runnable changed;
    final String mine;
    /** What to tell the person while it works, or why it didn't. */
    volatile String note = ""; volatile boolean busy;
    private volatile boolean looking;

    Update(Context c, SharedPreferences p, Runnable changed) {
        app = c; prefs = p; this.changed = changed; String v = "0";
        try { v = c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionName; } catch (Exception e) { /* always installed */ }
        mine = v;
    }

    /** True if a is a later version than b. 1.10 is later than 1.9. */
    static boolean newer(String a, String b) {
        String[] x = a.split("\\."), y = b.split("\\.");
        for (int i = 0; i < Math.max(x.length, y.length); i++) { int p = part(x, i), q = part(y, i); if (p != q) return p > q; }
        return false;
    }
    private static int part(String[] s, int i) { try { return i < s.length ? Integer.parseInt(s[i]) : 0; } catch (NumberFormatException e) { return 0; } }

    boolean on() { return prefs.getBoolean("updates", true); }
    void setOn(boolean on) { prefs.edit().putBoolean("updates", on).putLong("checked", 0).apply(); if (on) look(); else changed.run(); }
    /** The newer version, or null. */
    String found() { String v = prefs.getString("latest", null); return on() && v != null && newer(v, mine) ? v : null; }

    /** Checks at most twice a day. */
    void look() {
        long ago = System.currentTimeMillis() - prefs.getLong("checked", 0);
        if (!on() || looking || busy || ago >= 0 && ago < EVERY) return;
        looking = true;
        new Thread(() -> {
            try { ask(); } catch (Exception e) { /* offline; it'll try again next time */ }
            looking = false; changed.run();
        }, "update check").start();
    }
    private void ask() throws Exception {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        HttpURLConnection c = open(API);
        try (InputStream in = c.getInputStream()) { byte[] b = new byte[8192]; for (int n; (n = in.read(b)) > 0; ) { o.write(b, 0, n); if (o.size() > 2000000) throw new IOException("too big"); } } finally { c.disconnect(); }
        Map<?, ?> r = (Map<?, ?>) Json.parse(o.toString("UTF-8"));
        String tag = String.valueOf(r.get("tag_name")).replaceFirst("^v", "");
        if (!tag.matches("\\d+(\\.\\d+)*")) throw new IOException("odd version");
        for (Object a : (List<?>) r.get("assets")) {
            Map<?, ?> f = (Map<?, ?>) a; String url = String.valueOf(f.get("browser_download_url")), sum = String.valueOf(f.get("digest"));
            if ("SizeSwitch.apk".equals(f.get("name")) && url.startsWith(FILES) && sum.startsWith("sha256:"))
                prefs.edit().putString("latest", tag).putString("apk", url).putString("sum", sum.substring(7)).putLong("checked", System.currentTimeMillis()).apply();
        }
    }
    private HttpURLConnection open(String url) throws IOException {
        HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
        c.setConnectTimeout(10000); c.setReadTimeout(20000); c.setRequestProperty("User-Agent", "SizeSwitch/" + mine);
        if (c.getResponseCode() != 200) { c.disconnect(); throw new IOException("GitHub answered " + c.getResponseCode()); }
        return c;
    }

    /** Downloads the new version, checks it, and hands it to Android. */
    void install() {
        if (busy) return; busy = true; tell("Downloading...");
        new Thread(() -> {
            PackageInstaller pi = app.getPackageManager().getPackageInstaller(); int id = -1;
            try {
                ask(); // The release may have changed since the last look.
                if (found() == null) { busy = false; tell(""); return; }
                PackageInstaller.SessionParams p = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL); p.setAppPackageName(app.getPackageName());
                // Newer Android versions let an app update itself without a second question once it's been allowed to install.
                if (Build.VERSION.SDK_INT >= 31) p.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED);
                id = pi.createSession(p);
                try (PackageInstaller.Session s = pi.openSession(id)) {
                    download(s); tell("Installing. SizeSwitch will close, then you can open it again.");
                    prefs.edit().putBoolean("restart", Engine.get(app).keepRunning()).commit();
                    Intent done = new Intent(app, Result.class).setAction("app.sizeswitch.INSTALL");
                    s.commit(PendingIntent.getBroadcast(app, 2, done, PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0)).getIntentSender());
                }
            } catch (Exception e) {
                if (id >= 0) try { pi.abandonSession(id); } catch (Exception x) { /* already gone */ }
                failed(e instanceof Damaged ? "The download was damaged, so it wasn't installed. Try again." : "Couldn't download the update. Check your internet connection and try again.");
            }
        }, "update").start();
    }
    static final class Damaged extends IOException { }
    private void download(PackageInstaller.Session s) throws Exception {
        MessageDigest sum = MessageDigest.getInstance("SHA-256"); HttpURLConnection c = open(prefs.getString("apk", ""));
        try (InputStream in = c.getInputStream(); OutputStream out = s.openWrite("SizeSwitch.apk", 0, -1)) {
            byte[] b = new byte[16384]; int all = 0;
            for (int n; (n = in.read(b)) > 0; ) { if ((all += n) > BIGGEST) throw new Damaged(); sum.update(b, 0, n); out.write(b, 0, n); }
            s.fsync(out);
        } finally { c.disconnect(); }
        StringBuilder hex = new StringBuilder(); for (byte b : sum.digest()) hex.append(String.format("%02x", b));
        if (!hex.toString().equalsIgnoreCase(prefs.getString("sum", ""))) throw new Damaged();
    }
    private void tell(String s) { note = s; changed.run(); }
    void failed(String why) { busy = false; prefs.edit().remove("restart").apply(); tell(why); }

    /** Hears back from Android about the install. */
    public static final class Result extends BroadcastReceiver {
        @Override public void onReceive(Context c, Intent i) {
            Update u = Engine.get(c).update;
            if (Intent.ACTION_MY_PACKAGE_REPLACED.equals(i.getAction())) {
                // Picks up where it left off, so the avatar's menu keeps working.
                boolean again = u.prefs.getBoolean("restart", false); u.prefs.edit().remove("restart").apply();
                if (again) try { KeepService.set(c, true); } catch (Exception e) { /* it starts again when the app is opened */ }
                return;
            }
            int st = i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
            if (st == PackageInstaller.STATUS_PENDING_USER_ACTION) {
                Intent ask = i.getParcelableExtra(Intent.EXTRA_INTENT); u.busy = false; // Some headsets never report back if the question is closed.
                u.tell("Say yes when you're asked to update. If nothing pops up, tap Update now again.");
                try { c.startActivity(ask.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); } catch (Exception e) { u.failed("Android couldn't open the installer. You can download the update from GitHub instead."); }
            } else if (st == PackageInstaller.STATUS_FAILURE_ABORTED) u.failed("Update canceled.");
            else if (st != PackageInstaller.STATUS_SUCCESS) u.failed("Android couldn't install the update. You can download it from GitHub instead.");
        }
    }
}

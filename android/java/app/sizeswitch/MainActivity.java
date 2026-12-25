package app.sizeswitch;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.os.Build;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.Switch;
import android.widget.TextView;
import java.util.List;
import java.util.Locale;

public class MainActivity extends Activity {
    private Ui ui; private Engine engine;
    private TextView big, small, status, statusHelp, resets, seconds, note; private View dot; private Button ft, m, clear;
    private EditText feet, inches, meters; private Switch smooth, keep; private SeekBar speed; private LinearLayout presets, hosts, news; private TextView newsText, newsNote; private Button get;
    private Double typed; private boolean typedMeters, filling, showing; private String hostsShown = "", noteShown = "";
    private LinearLayout page; private View[] left, right;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        engine = Engine.get(this); ui = new Ui(this);
        getWindow().setBackgroundDrawable(new Ui.Mesh()); getWindow().setStatusBarColor(Color.TRANSPARENT); getWindow().setNavigationBarColor(0xFF14102A);
        ScrollView scroll = new ScrollView(this); scroll.setFillViewport(true); scroll.setClipToPadding(false);
        left = new View[]{header(), newsCard(), heightCard(), smoothCard()}; right = new View[]{presetCard(), connectionCard(), credits()};
        page = ui.column(); page.setPadding(ui.dp(16), ui.dp(12), ui.dp(16), ui.dp(20));
        page.setFocusableInTouchMode(true); // So the keyboard doesn't open by itself.
        LinearLayout mid = ui.row(page); mid.setGravity(Gravity.CENTER_HORIZONTAL);
        arrange(getResources().getConfiguration().screenWidthDp);
        scroll.addView(mid);
        note = ui.text("", 14, Ui.TEXT, false); note.setPadding(ui.dp(20), ui.dp(12), ui.dp(20), ui.dp(12)); note.setBackgroundColor(0xE014102A); note.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); note.setMinHeight(ui.dp(44)); note.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout all = ui.column(ui.with(scroll, new LinearLayout.LayoutParams(-1, 0, 1)), ui.with(note, new LinearLayout.LayoutParams(-1, -2)));
        all.setFitsSystemWindows(true); setContentView(all);
        showPresets(); say("Heights are eye heights, the same number VRChat's own menu shows.");
    }
    @Override public void onConfigurationChanged(android.content.res.Configuration c) { super.onConfigurationChanged(c); arrange(c.screenWidthDp); }
    /** One column on a phone, two side by side when there's room, such as in a headset. */
    private void arrange(int width) {
        boolean two = width >= 760;
        for (View[] side : new View[][]{left, right}) for (View v : side) if (v.getParent() != null) ((LinearLayout) v.getParent()).removeView(v);
        page.removeAllViews(); page.setOrientation(two ? LinearLayout.HORIZONTAL : LinearLayout.VERTICAL); page.setGravity(Gravity.TOP);
        if (two) { page.addView(ui.with(ui.column(left), ui.share(0))); page.addView(ui.with(ui.column(right), ui.share(16))); }
        else for (View[] side : new View[][]{left, right}) for (View v : side) page.addView(v);
        page.setLayoutParams(new LinearLayout.LayoutParams(ui.dp(Math.min(width, two ? 1120 : 560)), -2));
    }
    @Override protected void onStart() {
        super.onStart(); showing = true;
        engine.show(this::refresh); engine.hold(true, true);
        if (engine.keepRunning()) startKeeping();
        engine.update.look();
        refresh();
    }
    @Override protected void onStop() { showing = false; engine.show(null); engine.hold(true, false); super.onStop(); }

    private void startKeeping() {
        if (!engine.headset && Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED && !engine.prefs.getBoolean("asked", false)) {
            engine.prefs.edit().putBoolean("asked", true).apply(); requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 1);
        }
        try { KeepService.set(this, true); } catch (Exception e) { say("Android didn't allow it to run in the background. It still works while this is open."); }
    }

    // ---- Pieces of the page

    private View header() {
        TextView label = ui.text("Current eye height", 13, Ui.DIM, false);
        dot = new View(this); status = ui.text("", 13, Ui.TEXT, false); status.setPadding(ui.dp(8), 0, 0, 0);
        LinearLayout pill = ui.row(ui.with(dot, new LinearLayout.LayoutParams(ui.dp(9), ui.dp(9))), status); pill.setPadding(ui.dp(12), ui.dp(6), ui.dp(14), ui.dp(6)); pill.setBackground(ui.box(0x1FFFFFFF, 0x2EFFFFFF, 20));
        big = ui.text("--", 38, Ui.TEXT, true); small = ui.text("", 20, Ui.DIM, false); small.setPadding(ui.dp(12), 0, 0, 0);
        LinearLayout sizes = ui.row(big, small); sizes.setGravity(Gravity.BOTTOM); sizes.setBaselineAligned(true);
        ft = ui.button("ft", true); m = ui.button("m", false); ft.setContentDescription("Show feet first"); m.setContentDescription("Show meters first");
        ft.setOnClickListener(v -> { engine.prefs.edit().putBoolean("meters", false).apply(); refresh(); }); m.setOnClickListener(v -> { engine.prefs.edit().putBoolean("meters", true).apply(); refresh(); });
        LinearLayout units = ui.row(ui.with(ft, new LinearLayout.LayoutParams(ui.dp(52), ui.dp(48))), ui.with(m, new LinearLayout.LayoutParams(ui.dp(52), ui.dp(48)))); units.setPadding(ui.dp(3), ui.dp(3), ui.dp(3), ui.dp(3)); units.setBackground(ui.box(0x73120F26, 0x24FFFFFF, 15));
        statusHelp = ui.text("", 13, Ui.DIM, false);
        return ui.column(ui.row(ui.with(label, ui.share(0)), pill), ui.with(ui.row(ui.with(sizes, ui.share(0)), units), ui.wide(0, 4)), ui.with(statusHelp, ui.wide(0, 4)));
    }

    private View newsCard() {
        newsText = ui.title(""); newsNote = ui.text("", 14, Ui.DIM, false); get = ui.button("Update now", true); get.setOnClickListener(v -> update());
        Button about = ui.button("What's new", false); about.setOnClickListener(v -> browse(Update.PAGE));
        news = (LinearLayout) ui.card(newsText, newsNote, ui.with(ui.row(ui.with(get, ui.share(0)), ui.with(about, ui.share(10))), ui.wide(0, 10))); news.setVisibility(View.GONE);
        return news;
    }
    private void update() {
        if (getPackageManager().canRequestPackageInstalls()) { engine.update.install(); return; }
        new AlertDialog.Builder(this).setTitle("Let SizeSwitch update itself?").setMessage("Android needs your permission once. On the next screen, turn on the switch for SizeSwitch, come back here, and tap Update now again.").setNegativeButton("Cancel", null)
                .setPositiveButton("Open settings", (x, w) -> { try { startActivity(new android.content.Intent(android.provider.Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, android.net.Uri.parse("package:" + getPackageName()))); } catch (Exception e) { browse(Update.PAGE); } }).show();
    }
    private void browse(String url) { try { startActivity(new android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse(url))); } catch (Exception e) { say("No browser found. It's at github.com/NovaXentret/SizeSwitch."); } }

    private View heightCard() {
        feet = ui.number("Feet", false); inches = ui.number("Inches", true); meters = ui.number("Meters", true);
        TextView eq = ui.text("=", 18, Ui.DIM, false); eq.setPadding(ui.dp(10), 0, ui.dp(10), ui.dp(13));
        for (EditText e : new EditText[]{feet, inches, meters}) {
            e.setOnFocusChangeListener((v, on) -> { focus(e, on); if (!on) commit(); }); e.addTextChangedListener(new Typing(e == meters));
            if (e != feet) e.setOnEditorActionListener((v, a, k) -> { apply(); return true; });
        }
        LinearLayout boxes = ui.row(ui.with(ui.captioned("Feet", feet), ui.share(0)), ui.with(ui.captioned("Inches", inches), ui.share(8)), eq, ui.with(ui.captioned("Meters", meters), ui.share(0))); boxes.setGravity(Gravity.BOTTOM);
        Button set = ui.button("Set height", true); set.setOnClickListener(v -> apply());
        Button def = ui.button("Set as default", false), reset = ui.button("Reset height", false);
        def.setOnClickListener(v -> makeDefault());
        reset.setOnClickListener(v -> { if (!ready()) return; Double d = engine.control.resetsTo(); if (engine.control.reset()) say("Back to " + both(d) + "."); else say("This avatar's own size isn't known yet. Switch avatars once in VRChat and it will be."); });
        resets = ui.text("", 13, Ui.DIM, false); clear = ui.button("Clear", false); clear.setTextSize(13);
        clear.setOnClickListener(v -> { String id = engine.control.avatarId(); if (id != null) engine.setDefault(id, null); say("Reset goes to the avatar's own size again."); refresh(); });
        return ui.card(ui.title("Height"), ui.with(boxes, ui.wide(0, 8)), ui.with(set, ui.wide(0, 10)),
                ui.with(ui.row(ui.with(def, ui.share(0)), ui.with(reset, ui.share(10))), ui.wide(0, 10)), ui.with(ui.row(ui.with(resets, ui.share(0)), clear), ui.wide(0, 8)));
    }
    private void focus(EditText e, boolean on) { e.setBackground(ui.box(Ui.FIELD, on ? Ui.ACCENT : 0x38FFFFFF, 12)); }

    private View smoothCard() {
        smooth = sw("Smooth resizing"); smooth.setOnCheckedChangeListener((v, on) -> { if (!filling) engine.control.setSmooth(on); });
        seconds = ui.text("", 14, Ui.DIM, false);
        speed = new SeekBar(this); speed.setMax(100); speed.setProgressTintList(ColorStateList.valueOf(Ui.ACCENT)); speed.setThumbTintList(ColorStateList.valueOf(0xFFFFFFFF)); speed.setProgressBackgroundTintList(ColorStateList.valueOf(0xFFB9B4D6)); speed.setMinimumHeight(ui.dp(48)); speed.setContentDescription("Resizing time in seconds");
        speed.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override public void onProgressChanged(SeekBar s, int p, boolean mine) { if (mine) engine.control.setSeconds(p / 10.0); }
            @Override public void onStartTrackingTouch(SeekBar s) { }
            @Override public void onStopTrackingTouch(SeekBar s) { }
        });
        return ui.card(smooth, seconds, ui.with(speed, ui.wide(0, 2)));
    }
    private Switch sw(String s) {
        Switch w = new Switch(this); w.setText(s); w.setTextSize(16); w.setTextColor(Ui.TEXT); w.setMinHeight(ui.dp(48)); w.setLayoutParams(ui.wide(0, 0));
        int[][] st = {{android.R.attr.state_checked}, {}}; w.setThumbTintList(new ColorStateList(st, new int[]{0xFFFFFFFF, 0xFFD5D1E8})); w.setTrackTintList(new ColorStateList(st, new int[]{Ui.ACCENT, 0xFF8A86A8})); return w;
    }

    private View presetCard() {
        presets = ui.column(); Button save = ui.button("Save this height as a preset", false);
        save.setOnClickListener(v -> {
            Double h = wanted(); if (h == null) return;
            for (Engine.Size s : engine.presets) if (Math.round(s.m * 1000) == Math.round(h * 1000)) { say("That size is already a preset."); return; }
            engine.presets.add(new Engine.Size(typed != null && typedMeters ? Units.meters(h) + " m" : Units.feetShort(h), h)); engine.presets.sort((a, b) -> Double.compare(a.m, b.m)); engine.savePresets(); showPresets(); say("Preset saved.");
        });
        TextView hint = ui.text("Hold one to remove it", 13, Ui.DIM, false); hint.setPadding(ui.dp(10), 0, 0, 0);
        return ui.card(ui.row(ui.title("Presets"), hint), ui.with(presets, ui.wide(0, 2)), ui.with(save, ui.wide(0, 10)));
    }
    private void showPresets() {
        presets.removeAllViews(); LinearLayout row = null; int n = 0;
        for (Engine.Size s : engine.presets) {
            if (n % 4 == 0) presets.addView(ui.with(row = ui.row(), ui.wide(0, 8)));
            Button b = ui.button(s.name, false); b.setOnClickListener(v -> { if (!ready()) return; engine.control.set(s.m); say("Set to " + both(s.m) + "."); });
            b.setOnLongClickListener(v -> { ask("Remove " + s.name + "?", "It'll be gone from your presets.", "Remove", () -> { engine.presets.remove(s); engine.savePresets(); showPresets(); }); return true; });
            row.addView(ui.with(b, ui.share(n++ % 4 == 0 ? 0 : 8)));
        }
        for (; n % 4 != 0; n++) row.addView(ui.with(new View(this), ui.share(8)));
    }

    private View connectionCard() {
        hosts = ui.column(); Button add = ui.button("Enter an IP address", false); add.setOnClickListener(v -> enterIp());
        keep = sw("Keep running in the background"); keep.setOnCheckedChangeListener((v, on) -> { if (filling) return; engine.prefs.edit().putBoolean("keep", on).apply(); if (on) startKeeping(); else KeepService.set(this, false); });
        TextView why = ui.text("Your avatar's menu only works while this app is running.", 13, Ui.DIM, false);
        return ui.card(ui.title("VRChat"), hosts, ui.with(add, ui.wide(0, 10)), ui.with(keep, ui.wide(0, 8)), why);
    }
    private View credits() {
        TextView who = ui.text("Idea, design and testing by NovaXentret.\nCode written with Claude.\nVersion " + engine.update.mine, 13, Ui.DIM, false); who.setGravity(Gravity.CENTER);
        TextView site = ui.text("View on GitHub", 14, 0xFFBEA5FF, true); site.setGravity(Gravity.CENTER); site.setMinHeight(ui.dp(48));
        site.setOnClickListener(v -> browse("https://github.com/NovaXentret/SizeSwitch"));
        Switch look = sw("Check for updates"); look.setChecked(engine.update.on()); look.setOnCheckedChangeListener((v, on) -> engine.update.setOn(on));
        return ui.column(ui.with(look, ui.wide(0, 12)), ui.with(who, ui.wide(0, 18)), ui.with(site, ui.wide(0, 0)));
    }
    private void showHosts() {
        Link l = engine.link; if (l == null) return;
        List<Link.Host> found = l.found(); Link.Host t = l.target(); StringBuilder key = new StringBuilder(); for (Link.Host h : found) key.append(h.id()).append(h == t).append(h.answers).append(',');
        if (key.toString().equals(hostsShown) && hosts.getChildCount() > 0) return;
        hostsShown = key.toString(); hosts.removeAllViews();
        if (found.isEmpty()) hosts.addView(ui.with(ui.text(engine.headset ? "Looking for VRChat on this headset. Start VRChat and turn on Action Menu > Options > OSC." : "Looking for VRChat on this Wi-Fi. The phone and the headset or PC need to be on the same network, with OSC turned on in VRChat.", 14, Ui.DIM, false), ui.wide(0, 6)));
        for (Link.Host h : found) {
            boolean on = h == t; Button b = ui.button((on ? "\u2713  " : "") + (engine.headset && l.isHere(h) ? "This headset" : (h.answers ? "Headset at " : "VRChat at ") + h.ip) + (h.manual ? "  (added by you)" : ""), on); b.setContentDescription("VRChat at " + h.ip + (on ? ", selected" : ""));
            b.setOnClickListener(v -> { engine.use(h, true); refresh(); });
            if (h.manual) b.setOnLongClickListener(v -> { ask("Remove " + h.ip + "?", "You can add it again any time.", "Remove", () -> { engine.forget(h); refresh(); }); return true; });
            hosts.addView(ui.with(b, ui.wide(0, 8)));
        }
    }

    // ---- Doing things

    private final class Typing implements android.text.TextWatcher {
        private final boolean metric; Typing(boolean metric) { this.metric = metric; }
        @Override public void beforeTextChanged(CharSequence s, int a, int b, int c) { }
        @Override public void onTextChanged(CharSequence s, int a, int b, int c) { }
        @Override public void afterTextChanged(android.text.Editable e) {
            if (filling) return; typedMeters = metric; dirty = true; limit(); typed = readBoxes();
        }
    }
    private static String str(EditText e) { return e.getText().toString().trim(); }
    /** Nothing typed on the side that was used last. */
    private boolean empty() { return typedMeters ? str(meters).isEmpty() : str(feet).isEmpty() && str(inches).isEmpty(); }
    private Double readBoxes() {
        if (empty()) return null;
        if (typedMeters) return Units.number(str(meters));
        Double f = Units.number(str(feet)), i = Units.number(str(inches)); return f == null || i == null ? null : (f + i / 12) * Units.M_PER_FT;
    }
    /** Keeps what's being typed within what VRChat supports. Too small is only fixed at the end, because 0.5 starts with 0. */
    private void limit() {
        if (typedMeters) { Double v = Units.number(str(meters)); if (v != null && v > Units.MAX) { put(meters, Units.meters(Units.MAX)); say(LIMITS); } return; }
        String[] most = Units.split(Units.MAX); Double f = Units.number(str(feet)), i = Units.number(str(inches));
        if (i != null && i > 12) { put(inches, "12"); i = 12.0; say("Inches go up to 12."); }
        if (f != null && f * Units.M_PER_FT > Units.MAX) { put(feet, most[0]); f = Double.valueOf(most[0]); say(LIMITS); }
        if (f != null && i != null && (f + i / 12) * Units.M_PER_FT > Units.MAX) { put(feet, most[0]); put(inches, most[1]); say(LIMITS); }
    }
    private static final String LIMITS = "Heights go from 0.1 m to 100 m (about 4 inches to 328 ft).";
    private void put(EditText e, String s) { if (str(e).equals(s)) return; filling = true; e.setText(s); e.setSelection(e.length()); filling = false; }
    private boolean dirty;
    /** Fills in the other box once you're done with one. */
    private void commit() {
        if (!dirty) return; dirty = false;
        boolean bad = typed == null && !empty(); filling = true;
        if (typedMeters) { String[] fi = typed == null ? new String[]{"", ""} : Units.split(typed); feet.setText(fi[0]); inches.setText(fi[1]); } else meters.setText(typed == null ? "" : Units.meters(typed));
        filling = false;
        meters.setTextColor(bad && typedMeters ? Ui.BAD : Ui.TEXT); feet.setTextColor(bad && !typedMeters ? Ui.BAD : Ui.TEXT); inches.setTextColor(feet.getCurrentTextColor());
    }
    /** The typed height if there is one, otherwise the current one. Explains the problem and returns null if neither works. */
    private Double wanted() {
        commit(); boolean empty = empty();
        Double h = empty ? engine.control.current() : typed;
        if (h == null) { say(empty ? "Type a height first." : "Couldn't read that height. Check for an extra decimal point."); return null; }
        if (!Units.inRange(h)) {
            if (empty) { say(LIMITS); return null; }
            h = typed = Math.max(Units.MIN, Math.min(Units.MAX, h));
            String[] fi = Units.split(h); put(feet, fi[0]); put(inches, fi[1]); put(meters, Units.meters(h));
        }
        return h;
    }
    private boolean ready() { Link l = engine.link; if (l != null && l.target() != null) return true; say("Not connected to VRChat yet. See the VRChat section below."); return false; }
    private void apply() {
        commit(); if (empty()) { say("Type a height first."); return; }
        Double h = wanted(); if (h == null || !ready()) return;
        View f = getCurrentFocus(); if (f != null) { ((InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE)).hideSoftInputFromWindow(f.getWindowToken(), 0); f.clearFocus(); }
        engine.control.set(h); say("Set to " + both(h) + ".");
    }
    private void makeDefault() {
        String id = engine.control.avatarId(); if (id == null) { say("VRChat hasn't said which avatar you're wearing yet. Switch avatars once, then try again."); return; }
        Double h = wanted(); if (h == null) return;
        engine.setDefault(id, h); say("Reset now goes to " + both(h) + " on this avatar, here and in its menu."); refresh();
    }
    private void enterIp() {
        EditText e = ui.field("192.168.1.20", "IP address"); e.setInputType(InputType.TYPE_CLASS_PHONE);
        LinearLayout box = ui.column(ui.text("Only needed if VRChat isn't found by itself. On a Quest it's under Settings > Wi-Fi, on your network's page.", 14, Ui.DIM, false), ui.with(e, ui.wide(0, 12))); box.setPadding(ui.dp(24), ui.dp(12), ui.dp(24), 0);
        new AlertDialog.Builder(this).setTitle("VRChat's IP address").setView(box).setNegativeButton("Cancel", null).setPositiveButton("Connect", (x, w) -> {
            String ip = e.getText().toString().trim(); boolean ok = ip.matches("\\d{1,3}(\\.\\d{1,3}){3}"); if (ok) for (String p : ip.split("\\.")) ok &= Integer.parseInt(p) < 256;
            if (!ok) { say("That doesn't look like an IP address. It should be like 192.168.1.20."); return; }
            engine.addManual(ip); say("Added " + ip + "."); refresh();
        }).show();
    }
    private void ask(String title, String text, String yes, Runnable r) { new AlertDialog.Builder(this).setTitle(title).setMessage(text).setNegativeButton("Cancel", null).setPositiveButton(yes, (x, w) -> r.run()).show(); }
    private static String both(double h) { return Units.feet(h) + " (" + Units.meters(h) + " m)"; }
    private void say(String s) { note.setText(s); }

    // ---- Keeping the page up to date

    private void refresh() {
        if (!showing) return;
        Control c = engine.control; Link l = engine.link; Double h = c.current(); boolean metric = engine.prefs.getBoolean("meters", false);
        String f = h == null ? "--" : Units.feet(h), mm = h == null ? "--" : Units.meters2(h); set(big, metric ? mm : f); set(small, h == null ? "" : metric ? f : mm);
        if (ft.getTag() == null || (Boolean) ft.getTag() != metric) { ft.setTag(metric); ui.paint(ft, !metric); ui.paint(m, metric); }
        Link.Host t = l == null ? null : l.target(); boolean on = l != null && l.connected();
        String s, help; int color;
        if (t == null && l != null && l.found().size() > 1) { s = "Pick one"; color = Ui.WAIT; help = "Found more than one VRChat. Choose yours in the VRChat section below."; }
        else if (on && !c.allowed) { s = "Scaling is off here"; color = Ui.BAD; help = "This world doesn't allow avatar scaling."; }
        else if (on) { s = "Connected"; color = Ui.GOOD; help = h == null ? "A PC only reports your height when it changes, so it'll show after your next resize or avatar change." : ""; }
        else if (t != null) { s = "Waiting"; color = Ui.WAIT; help = "Height buttons may already work. Still waiting to hear back from VRChat."; }
        else { s = "Looking for VRChat"; color = Ui.WAIT; help = "In VRChat, turn on Action Menu > Options > OSC."; }
        set(status, s); set(statusHelp, help); statusHelp.setVisibility(help.isEmpty() ? View.GONE : View.VISIBLE);
        if (dot.getTag() == null || (Integer) dot.getTag() != color) { dot.setTag(color); dot.setBackground(ui.box(color, 0, 9)); }
        Update u = engine.update; String v = u.found(); news.setVisibility(v == null ? View.GONE : View.VISIBLE);
        if (v != null) { set(newsText, "SizeSwitch " + v + " is available"); set(newsNote, u.note.isEmpty() ? "You have " + u.mine + ". Your settings will stay." : u.note); get.setEnabled(!u.busy); get.setAlpha(u.busy ? .5f : 1); }
        Double custom = c.custom(), to = c.resetsTo();
        set(resets, to == null ? "Reset goes to the avatar's own size" : "Reset goes to " + (custom != null ? "your default, " : "the avatar's own size, ") + Units.feet(to) + " (" + Units.meters2(to) + ")"); clear.setVisibility(custom != null ? View.VISIBLE : View.GONE);
        filling = true; smooth.setChecked(c.isSmooth()); keep.setChecked(engine.keepRunning()); filling = false;
        if (!speed.isPressed()) speed.setProgress((int) Math.round(c.seconds() * 10));
        set(seconds, c.seconds() == 0 ? "Instant" : "Takes " + String.format(Locale.ROOT, "%.1f", c.seconds()) + " seconds");
        if (!c.note.equals(noteShown)) { noteShown = c.note; say(noteShown); }
        showHosts();
    }
    private static void set(TextView v, String s) { if (!s.contentEquals(v.getText())) v.setText(s); }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace SizeSwitch
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                if (!e.Name.StartsWith("MeaMod.DNS,")) return null;
                using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("MeaMod.DNS.dll"))
                { var b = new byte[r.Length]; r.Read(b, 0, b.Length); return Assembly.Load(b); }
            };
            // Only one copy runs. Opening it again brings back the one that's already there, which may be hidden by the clock.
            using (var show = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "SizeSwitch.Show", out var first))
            {
                var bySteamVr = Array.IndexOf(args, SteamVr.Argument) >= 0;
                if (!first) { if (!bySteamVr) show.Set(); return; }
                Run(show, bySteamVr);
            }
        }

        static void Run(System.Threading.EventWaitHandle show, bool hidden)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Dpi = Math.Max(1, g.DpiX / 96f);
            var form = new MainForm { StartHidden = hidden };
            new System.Threading.Thread(() => { try { while (show.WaitOne()) form.ShowFromAnywhere(); } catch { } }) { IsBackground = true }.Start();
            Application.Run(form);
        }
    }

    /// <summary>Linked feet and meters boxes: leaving one box updates the other.</summary>
    class HeightBoxes : Flow
    {
        readonly TextBox feet = Theme.Box(), meters = Theme.Box();
        string feetSeen = "", metersSeen = "";
        double? value; bool bad;
        public bool TypedMeters { get; private set; }
        public event Action Submit;

        public HeightBoxes(int width, bool captions)
        {
            feet.AccessibleName = "Height in feet"; meters.AccessibleName = "Height in meters";
            Controls.AddRange(new[] { Theme.Field(feet, width, "ft", captions ? "Feet" : null), Theme.Field(meters, width, "m", captions ? "Meters" : null) });
            if (!captions) { var eq = Theme.Lbl("=", Theme.Dim); Controls.Add(eq); Controls.SetChildIndex(eq, 1); eq.Anchor = AnchorStyles.Left; }
            foreach (Control c in Controls) c.Anchor = AnchorStyles.Left;
            feet.Leave += (s, e) => Commit(); meters.Leave += (s, e) => Commit();
            foreach (var b in new[] { feet, meters })
                b.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(); Submit?.Invoke(); } };
        }

        void Commit()
        {
            // Only the box that was edited is read, so tabbing through never rounds the value.
            if (feet.Text != feetSeen) { TypedMeters = false; Take(Units.ParseFeet(feet.Text), feet, meters, Units.Meters); }
            else if (meters.Text != metersSeen) { TypedMeters = true; Take(Units.ParseMeters(meters.Text), meters, feet, Units.Feet); }
        }
        void Take(double? v, TextBox from, TextBox other, Func<double, string> show)
        {
            var empty = from.Text.Trim() == "";
            // Out of range goes to the nearest height VRChat supports. Only once typing is done, since 305 might become 305cm.
            if (v != null && !Units.InRange(v.Value)) { v = Math.Max(Units.Min, Math.Min(Units.Max, v.Value)); from.Text = from == feet ? Units.Feet(v.Value) : Units.Meters(v.Value); }
            value = v; bad = v == null && !empty;
            other.Text = v == null ? "" : show(v.Value);
            from.ForeColor = bad ? Theme.Bad : Theme.Text; other.ForeColor = Theme.Text;
            feetSeen = feet.Text; metersSeen = meters.Text;
        }

        public bool Empty { get { Commit(); return value == null && !bad; } }
        /// <summary>The height, or null with a message explaining what to fix.</summary>
        public double? Read(out string problem)
        {
            Commit();
            problem = bad ? "Couldn't read that height. Try 10, 5'11 or 3.05." : value == null ? "Type a height first." :
                !Units.InRange(value.Value) ? "VRChat supports 0.1 m to 100 m (about 4 inches to 328 ft)." : null;
            return problem == null ? value : null;
        }
        public string DefaultName() => TypedMeters ? Units.Meters(value.Value) + " m" : Units.FeetShort(value.Value);
        /// <summary>The name a size gets when the person doesn't type one.</summary>
        public static bool IsAutoName(string name, double m) => name == Units.FeetShort(m) || name == Units.Meters(m) + " m";
        public void Fill(double m, bool metersFirst)
        {
            value = m; bad = false; TypedMeters = metersFirst;
            feet.Text = feetSeen = Units.Feet(m); meters.Text = metersSeen = Units.Meters(m);
            feet.ForeColor = meters.ForeColor = Theme.Text;
            var first = metersFirst ? meters : feet; first.Focus(); first.SelectAll();
        }
        public void Clear() { feet.Text = meters.Text = feetSeen = metersSeen = ""; value = null; bad = false; feet.Focus(); }
    }

    class MainForm : Form
    {
        readonly Settings cfg = Settings.Load();
        readonly VrChatLink link = new VrChatLink();
        readonly HeightControl height;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 15 };
        readonly GlassLabel status = Theme.Lbl("", Theme.Dim, Theme.Small), now = Theme.Lbl("--", null, Theme.Big), nowOther = Theme.Lbl("", Theme.Dim, Theme.Mid), note = Theme.Lbl("");
        readonly GlassLabel resetsTo = Theme.Lbl("", Theme.Dim);
        readonly FlatButton clearDefault = Theme.Btn("Clear");
        readonly StatusPill pill = new StatusPill();
        readonly NotifyIcon tray = new NotifyIcon();
        Switch smoothSwitch; bool quitting;
        DateTime saveSoon = DateTime.MaxValue;
        string shown;
        readonly Flow presets = new Flow { WrapContents = true };
        readonly SizeList list = new SizeList();
        Switch syncSwitch; Flow heightPage, menuPage; FlatButton heightTab, menuTab, showFile;
        string lastExport;
        const string MenuHint = "Pick the sizes for one avatar, then create its menu. Needs VRCFury in the avatar's Unity project.";

        static string MyVersion => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        public MainForm()
        {
            height = new HeightControl(link, cfg.Smooth, cfg.Seconds) { CustomDefault = CustomFor };
            SuspendLayout();
            Text = "SizeSwitch " + MyVersion; BackColor = Color.FromArgb(14, 14, 40); ForeColor = Theme.Text; Font = Theme.Body;
            AutoScaleMode = AutoScaleMode.None; // Everything is sized through Theme.S instead, so the drawn glass always lines up.
            DoubleBuffered = true;
            ClientSize = new System.Drawing.Size(Theme.S(560), Theme.S(682)); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            try { using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) Icon = new Icon(r); } catch { }
            Backdrop.Build(ClientSize);

            status.Location = new Point(Theme.S(20), Theme.S(18));
            now.Location = new Point(Theme.S(16), Theme.S(40)); now.Margin = nowOther.Margin = new Padding(0);
            // Which unit gets the big spot in the top bar.
            var ft = Theme.Btn("ft"); var m = Theme.Btn("m"); ft.AccessibleName = "Show feet first"; m.AccessibleName = "Show meters first";
            ft.Fixed = m.Fixed = 46; ft.Tall = m.Tall = 26; ft.Font = m.Font = Theme.Small;
            Action<bool> unit = metric => { cfg.MetersFirst = m.Primary = metric; ft.Primary = !metric; Refresh2(); };
            ft.Click += (s, e) => { unit(false); Save(); }; m.Click += (s, e) => { unit(true); Save(); };
            var units = new Segments(ft, m); units.Location = new Point(ClientSize.Width - Theme.S(16) - units.GetPreferredSize(System.Drawing.Size.Empty).Width, Theme.S(54));

            heightTab = Theme.Btn("Change my height"); menuTab = Theme.Btn("Make an avatar menu");
            heightTab.Click += (s, e) => Show(true); menuTab.Click += (s, e) => Show(false);
            heightTab.Fixed = menuTab.Fixed = 264; heightTab.Font = menuTab.Font = Theme.Bold;
            var tabs = new Segments(heightTab, menuTab) { Location = new Point(Theme.S(12), Theme.S(Backdrop.Header + 9)) };
            note.AutoSize = false; note.Size = new System.Drawing.Size(Theme.S(530), Theme.S(38)); note.Location = new Point(Theme.S(16), Theme.S(682 - Backdrop.Footer + 9));
            var credit = Theme.Lbl("Idea, design and testing by NovaXentret. Code written with Claude.", Theme.Dim, Theme.Small);
            credit.Margin = new Padding(0); credit.Location = new Point(Theme.S(16), Theme.S(682 - 23));
            site = Theme.Lbl("View on GitHub", Color.FromArgb(190, 165, 255), Theme.Small); site.Cursor = Cursors.Hand;
            site.Location = new Point(ClientSize.Width - Theme.S(16) - site.PreferredWidth, credit.Top);
            site.Click += (s, e) => { try { Process.Start("https://github.com/NovaXentret/SizeSwitch"); } catch { } };
            getUpdate.Font = Theme.Small; getUpdate.Tall = 26; getUpdate.Visible = false; getUpdate.Click += (s, e) => { try { Process.Start(NewVersion.Page); } catch { } };
            heightPage = Column(26, Backdrop.Header + 72); menuPage = Column(26, Backdrop.Header + 70);
            BuildHeight(); BuildMenu();
            Controls.AddRange(new Control[] { pill, units, status, now, nowOther, tabs, heightPage, menuPage, note, credit, site, getUpdate });
            Show(true);
            ResumeLayout(true);
            HandleCreated += (s, e) => Native.DarkTitleBar(this); presets.HandleCreated += (s, e) => Native.DarkScrollbars(presets);

            tick.Tick += (s, e) => { height.Tick(); if (Visible) Refresh2(); if (DateTime.UtcNow > saveSoon) { saveSoon = DateTime.MaxValue; Save(); } };
            BuildTray();
            height.MenuPressed += what => Ui(() => Say(note, "Avatar menu: " + what));
            unit(cfg.MetersFirst);
            // The window comes first. Anything slow (network, port) starts once it's on screen, away from the UI thread.
            Shown += (s, e) => { Begin(); AskAboutSteamVr(); };
            daily.Tick += (s, e) => CheckForUpdate(); daily.Start();
            FormClosing += (s, e) =>
            {
                // Only the X button hides it. Quit, Windows shutting down and so on really close it.
                if (e.CloseReason != CloseReason.UserClosing || quitting || !cfg.Tray || !tray.Visible) return;
                e.Cancel = true; Hide(); Save();
                if (cfg.TrayExplained) return;
                cfg.TrayExplained = true; Save();
                tray.ShowBalloonTip(6000, "SizeSwitch is still running", "Your avatar's menu keeps working. Click this icon to open it again, or right-click to quit.", ToolTipIcon.None);
            };
            FormClosing += (s, e) => { if (e.Cancel) return; tray.Visible = false; Hide(); Save(); tick.Stop(); height.Stop(); link.Dispose(); };
        }

        /// <summary>Start as just the icon by the clock. Used when SteamVR opens it.</summary>
        public bool StartHidden; bool begun;
        protected override void SetVisibleCore(bool value)
        {
            if (value && StartHidden) { StartHidden = false; if (!IsHandleCreated) CreateHandle(); Begin(); value = false; }
            base.SetVisibleCore(value);
        }
        void Begin()
        {
            if (begun) return; begun = true;
            tick.Start();
            new System.Threading.Thread(() =>
            {
                try { link.Start(); } catch (Exception ex) { Ui(() => Say(note, "Couldn't open a network port: " + ex.Message, true)); }
            }) { IsBackground = true }.Start();
            if (cfg.OldPort) TryOldPort(true);
            CheckForUpdate();
            // A new version is often unzipped somewhere else, so SteamVR needs to hear where this one is.
            if (cfg.SteamVr) SteamVr.PointHere(Application.ExecutablePath);
        }

        Switch steamSwitch;
        void AskAboutSteamVr()
        {
            if (cfg.SteamVrAsked || !SteamVr.Installed) return;
            cfg.SteamVrAsked = true; Save();
            if (cfg.SteamVr) return;
            if (Prompt.Ask(this, "Open with SteamVR?", "SizeSwitch can open by itself whenever SteamVR starts, hidden by the clock, so your avatar's menu is ready to go. It won't start with Windows.\n\nYou can change this later on the Change my height tab.", "Open with SteamVR", "No thanks")) steamSwitch.Checked = true;
        }
        /// <summary>Talks to SteamVR, so it runs away from the UI thread.</summary>
        void SetSteamVr(bool on)
        {
            var problem = SteamVr.Set(on, Application.ExecutablePath);
            Ui(() =>
            {
                if (problem != null)
                {
                    settingSteam = true; steamSwitch.Checked = cfg.SteamVr = false; settingSteam = false; Save(); Say(note, "Couldn't set that up (" + problem + "). Open SteamVR, then turn this on again.", true);
                }
                else Say(note, on ? "SizeSwitch will open with SteamVR, hidden by the clock. SteamVR lists it under Settings > Startup / Shutdown too." : "SizeSwitch won't open with SteamVR anymore.");
                steamSwitch.Enabled = true;
            });
        }
        bool settingSteam;

        readonly FlatButton getUpdate = Theme.Btn("", true); GlassLabel site; bool balloonIsUpdate;
        readonly Timer daily = new Timer { Interval = 12 * 3600 * 1000 };
        /// <summary>Shows a button if GitHub has a newer version. Stays quiet if it can't tell.</summary>
        void CheckForUpdate()
        {
            if (!cfg.Updates) return;
            new System.Threading.Thread(() =>
            {
                var v = NewVersion.Newer(); if (v == null) return;
                Ui(() =>
                {
                    if (!cfg.Updates) return;
                    getUpdate.Text = "Get version " + v; getUpdate.Size = getUpdate.GetPreferredSize(System.Drawing.Size.Empty);
                    getUpdate.Location = new Point(ClientSize.Width - Theme.S(14) - getUpdate.Width, Theme.S(682 - 30)); site.Visible = false; getUpdate.Visible = true;
                    if (Visible) Say(note, "SizeSwitch " + v + " is available. Click \"Get version " + v + "\" to download it.");
                    else if (cfg.Announced != v) { balloonIsUpdate = true; tray.ShowBalloonTip(6000, "SizeSwitch " + v + " is available", "Click here to download it.", ToolTipIcon.None); }
                    cfg.Announced = v; Save();
                });
            }) { IsBackground = true }.Start();
        }

        void BuildTray()
        {
            var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenu()), ForeColor = Theme.Text, Font = Theme.Body };
            menu.Items.Add("Open SizeSwitch", null, (s, e) => Reveal()).Font = Theme.Bold;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Reset height", null, (s, e) => height.Reset());
            var smooth = new ToolStripMenuItem("Smooth resizing"); smooth.Click += (s, e) => smoothSwitch.Checked = !smoothSwitch.Checked; menu.Items.Add(smooth);
            menu.Items.Add(new ToolStripSeparator());
            var updates = new ToolStripMenuItem("Check for updates") { Checked = cfg.Updates }; updates.Click += (s, e) => { cfg.Updates = updates.Checked = !cfg.Updates; Save(); if (cfg.Updates) CheckForUpdate(); else { getUpdate.Visible = false; site.Visible = true; } }; menu.Items.Add(updates);
            menu.Items.Add("Quit", null, (s, e) => { quitting = true; Close(); });
            menu.Opening += (s, e) => smooth.Checked = smoothSwitch.Checked;
            tray.Text = Text; tray.Icon = Icon; tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
            tray.BalloonTipClicked += (s, e) => { if (balloonIsUpdate) try { Process.Start(NewVersion.Page); } catch { } else Reveal(); balloonIsUpdate = false; };
        }
        public void ShowFromAnywhere() => Ui(Reveal);
        void Reveal() { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Refresh2(); Activate(); }

        void Ui(Action a) { try { if (IsHandleCreated) BeginInvoke(a); } catch { } }
        static Flow Column(int x, int y) => new Flow { Location = new Point(Theme.S(x), Theme.S(y)), FlowDirection = FlowDirection.TopDown };
        protected override void OnPaintBackground(PaintEventArgs e) => Backdrop.Paint(e.Graphics, this);
        static void Say(Label l, string text, bool bad = false) { l.Text = text; l.ForeColor = bad ? Theme.Bad : Theme.Text; }
        void Show(bool h)
        {
            heightPage.Visible = h; menuPage.Visible = !h;
            heightTab.Primary = h; menuTab.Primary = !h;
            Say(note, h ? "Heights are eye heights, the same number VRChat's own height menu shows." : MenuHint);
        }

        double? CustomFor(string id) { lock (cfg.AvatarDefaults) return cfg.AvatarDefaults.TryGetValue(id, out var m) ? m : (double?)null; }

        void Refresh2()
        {
            var c = height.Current;
            var feet = c == null ? "--" : Units.Feet(c.Value);
            var meters = c == null ? "--" : c.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m";
            var big = cfg.MetersFirst ? meters : feet; var small = c == null ? "" : cfg.MetersFirst ? feet : meters;
            if (now.Text != big) now.Text = big;
            if (nowOther.Text != small) nowOther.Text = small;
            var at = new Point(now.Right + Theme.S(4), now.Bottom - nowOther.Height - Theme.S(5)); if (nowOther.Location != at) nowOther.Location = at;
            var custom = height.AvatarId is string id ? CustomFor(id) : null; var to = custom ?? height.AvatarSize;
            var r = to == null ? "Reset goes to the avatar's own size" : "Reset goes to " + (custom != null ? "your default, " : "the avatar's own size, ") + Units.Feet(to.Value) + " (" + to.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m)";
            if (resetsTo.Text != r) resetsTo.Text = r;
            if (clearDefault.Visible != (custom != null) && heightPage.Visible) clearDefault.Visible = custom != null;
            var state = !link.Connected ? "Looking for VRChat" : !height.Allowed ? "Scaling is off here" : "Connected";
            if (shown == state) return; shown = state;
            pill.Set(state, !link.Connected ? Color.FromArgb(255, 196, 96)  : height.Allowed ? Theme.Good : Theme.Bad, ClientSize.Width - Theme.S(16), Theme.S(14));
            status.Text = !link.Connected ? "In VRChat, turn on Action Menu > Options > OSC"  : height.Allowed ? "Current eye height" : "This world doesn't allow avatar scaling";
        }

        void BuildHeight()
        {
            var boxes = new HeightBoxes(128, false);
            var set = Theme.Btn("Set height", true); var addP = Theme.Btn("Save as preset"); var makeDefault = Theme.Btn("Set as default"); var reset = Theme.Btn("Reset height");
            Action go = () =>
            {
                var m = boxes.Read(out var why); if (m == null) { Say(note, why, true); return; }
                height.Set(m.Value); Say(note, "Set to " + Units.Feet(m.Value) + " (" + Units.Meters(m.Value) + " m).");
            };
            set.Click += (s, e) => go(); boxes.Submit += go;
            addP.Click += (s, e) =>
            {
                var m = boxes.Read(out var why); if (m == null) { Say(note, why, true); return; }
                if (cfg.Presets.Any(p => MenuParam.Millimeters(p.Meters) == MenuParam.Millimeters(m.Value))) { Say(note, "That size is already a preset."); return; }
                cfg.Presets.Add(new Size { Name = boxes.DefaultName(), Meters = m.Value }); cfg.Presets.Sort((a, b) => a.Meters.CompareTo(b.Meters)); Save(); ShowPresets();
                Say(note, "Preset saved.");
            };
            reset.Click += (s, e) => { if (height.Default == null) Say(note, "Waiting for VRChat to report your height.", true); else { var d = height.Default.Value; height.Reset(); Say(note, "Back to " + Units.Feet(d) + " (" + Units.Meters(d) + " m)."); } };

            // Uses the typed height, or the current one if nothing is typed.
            makeDefault.Click += (s, e) =>
            {
                var id = height.AvatarId;
                if (id == null) { Say(note, "VRChat hasn't said which avatar you're wearing yet. Switch avatars once, then try again.", true); return; }
                var m = boxes.Read(out var why);
                if (m == null && !boxes.Empty) { Say(note, why, true); return; }
                m = m ?? height.Current;
                if (m == null || !Units.InRange(m.Value)) { Say(note, "Type a height first.", true); return; }
                lock (cfg.AvatarDefaults) cfg.AvatarDefaults[id] = m.Value; Save();
                Say(note, "Reset now goes to " + Units.Feet(m.Value) + " (" + Units.Meters(m.Value) + " m) on this avatar, here and in its menu.");
            };
            clearDefault.Click += (s, e) => { var id = height.AvatarId; if (id != null) lock (cfg.AvatarDefaults) cfg.AvatarDefaults.Remove(id); Save(); Say(note, "Reset goes to the avatar's own size again."); };
            clearDefault.Tall = 24; clearDefault.Font = resetsTo.Font = Theme.Small; clearDefault.Margin = resetsTo.Margin = new Padding(0, 0, 8, 0); clearDefault.Visible = false;
            var defaultRow = Theme.Row(resetsTo, clearDefault); resetsTo.Anchor = clearDefault.Anchor = AnchorStyles.Top; resetsTo.Margin = new Padding(0, 4, 8, 0); defaultRow.AutoSize = false; defaultRow.Size = new System.Drawing.Size(Theme.S(516), Theme.S(26));

            var smooth = Theme.Check("Smooth resizing", cfg.Smooth);
            var secs = Theme.Box(); secs.TextAlign = HorizontalAlignment.Center; secs.AccessibleName = "Seconds";
            var less = Theme.Btn("\u2212"); var more = Theme.Btn("+"); less.Fixed = more.Fixed = 36; less.AccessibleName = "Less time"; more.AccessibleName = "More time";
            Action<double> time = v =>
            {
                cfg.Seconds = height.Seconds = Math.Max(0, Math.Min(MenuParam.MaxSeconds, Math.Round(v, 1)));
                secs.Text = cfg.Seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); Save();
            };
            Action typed = () => time(double.TryParse(secs.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : cfg.Seconds);
            secs.Leave += (s, e) => typed(); secs.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; typed(); } };
            less.Click += (s, e) => time(cfg.Seconds - 0.5); more.Click += (s, e) => time(cfg.Seconds + 0.5);
            time(cfg.Seconds);
            var fromMenu = false; // Set while copying the avatar's toggle, so it isn't sent straight back.
            smoothSwitch = smooth;
            smooth.CheckedChanged += (s, e) => { cfg.Smooth = smooth.Checked; if (!fromMenu) height.Smooth = smooth.Checked; Save(); };
            height.SecondsTurned += () => Ui(() =>
            {
                cfg.Seconds = height.Seconds; saveSoon = DateTime.UtcNow.AddSeconds(1); // The dial sends many values while it turns.
                if (!secs.Focused) secs.Text = cfg.Seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                Say(note, "Avatar menu: resizing takes " + cfg.Seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds");
            });
            height.SmoothFlipped += () => Ui(() => { fromMenu = true; smooth.Checked = height.Smooth; fromMenu = false; Say(note, "Avatar menu: smooth resizing " + (height.Smooth ? "on" : "off")); });

            var old = Theme.Check("Older OSC port (9001)", cfg.OldPort);
            var stay = Theme.Check("Keep running when closed", cfg.Tray); stay.CheckedChanged += (s, e) => { cfg.Tray = stay.Checked; Save(); Say(note, stay.Checked ? "Closing the window keeps SizeSwitch running by the clock, so your avatar's menu still works." : "Closing the window now quits SizeSwitch."); };
            old.CheckedChanged += (s, e) => { cfg.OldPort = old.Checked; Save(); TryOldPort(old.Checked); };

            steamSwitch = Theme.Check("Open with SteamVR", cfg.SteamVr); steamSwitch.Margin = new Padding(0, 6, 24, 0); steamSwitch.Visible = SteamVr.Installed;
            steamSwitch.CheckedChanged += (s, e) =>
            {
                if (settingSteam) return;
                var on = cfg.SteamVr = steamSwitch.Checked; cfg.SteamVrAsked = true; Save(); steamSwitch.Enabled = false; Say(note, on ? "Asking SteamVR..." : "Telling SteamVR...");
                new System.Threading.Thread(() => SetSteamVr(on)) { IsBackground = true }.Start();
            };
            var hint = Theme.Lbl("Right-click to remove", Theme.Dim, Theme.Small);
            stay.Margin = new Padding(0, 6, 24, 0); old.Margin = new Padding(0, 6, 0, 0); smooth.Margin = new Padding(0, 4, 10, 4);
            heightPage.Controls.AddRange(new Control[] {
                Theme.Lbl("Height", null, Theme.Bold), Theme.Row(boxes, set),
                Theme.Row(addP, makeDefault, reset), defaultRow,
                Theme.Row(smooth, less, Theme.Field(secs, 60), more, Theme.Lbl("seconds", Theme.Dim)),
                Gap(4), Theme.Row(Theme.Lbl("Presets", null, Theme.Bold), hint), presets, Theme.Row(stay, old), steamSwitch });
            presets.Scroll += (s, e) => presets.Invalidate(true); presets.MouseWheel += (s, e) => presets.Invalidate(true);
            ShowPresets();
        }

        static Control Gap(int h) => new Flow { AutoSize = false, Size = new System.Drawing.Size(1, Theme.S(h)) };
        static Control Low(Control c) { c.Tag = "low"; return c; }

        void TryOldPort(bool on)
        {
            if (!link.UseOldPort(on)) Say(note, "Port 9001 is being used by another OSC app, so that option can't work right now.", true);
        }

        void ShowPresets()
        {
            presets.MaximumSize = new System.Drawing.Size(Theme.S(516), 0);
            presets.SuspendLayout();
            presets.AutoScrollPosition = Point.Empty;
            foreach (var c in presets.Controls.Cast<Control>().ToList()) c.Dispose();
            foreach (var p in cfg.Presets)
            {
                var b = Theme.Btn(p.Name); b.Fixed = 115; b.Margin = new Padding(0, 4, 8, 4);
                b.Click += (s, e) => { height.Set(p.Meters); Say(note, "Set to " + Units.Feet(p.Meters) + " (" + Units.Meters(p.Meters) + " m)."); };
                var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenu()), ForeColor = Theme.Text, Font = Theme.Body, ShowImageMargin = false }; menu.Items.Add("Remove " + p.Name, null, (s, e) => Ui(() => { cfg.Presets.Remove(p); Save(); ShowPresets(); }));
                b.ContextMenuStrip = menu; presets.Controls.Add(b);
            }
            presets.ResumeLayout(true);
            // A wrapped row changes the height after the page was measured, so measure it explicitly.
            presets.AutoSize = false; presets.AutoScroll = false;
            var rows = (cfg.Presets.Count + 3) / 4;
            presets.Size = new System.Drawing.Size(Theme.S(516), Theme.S(44) * Math.Min(rows, 3)); presets.AutoScroll = rows > 3; heightPage.PerformLayout();
        }

        void BuildMenu()
        {
            var name = Theme.Box(); name.Text = cfg.AvatarName; name.TextChanged += (s, e) => cfg.AvatarName = name.Text;
            var boxes = new HeightBoxes(104, true) { Anchor = AnchorStyles.Bottom };
            var label = Theme.Box(); label.MaxLength = 32; label.AccessibleName = "Button name, optional";
            var add = Theme.Btn("Add", true); add.Fixed = 88; add.Margin = new Padding(0, 0, 0, 6); var remove = Theme.Btn("Remove"); var edit = Theme.Btn("Edit"); var up = Theme.Btn("Up"); var down = Theme.Btn("Down"); var copy = Theme.Btn("Add my presets");
            Size editing = null;
            Action stop = () => { editing = null; add.Text = "Add"; edit.Text = "Edit"; label.Text = ""; boxes.Clear(); };
            Action start = () =>
            {
                var i = Selected(); if (i < 0) { Say(note, "Select a size in the list first."); return; }
                editing = cfg.MenuSizes[i]; add.Text = "Save"; edit.Text = "Cancel";
                // An automatic name is left blank, so it follows the height when that gets corrected.
                var auto = HeightBoxes.IsAutoName(editing.Name, editing.Meters);
                label.Text = auto ? "" : editing.Name;
                boxes.Fill(editing.Meters, auto && editing.Name.EndsWith(" m"));
                Say(note, "Editing \"" + editing.Name + "\". Change the height or button name, then click Save.");
            };
            Action go = () =>
            {
                var m = boxes.Read(out var why); if (m == null) { Say(note, why, true); return; }
                var n = label.Text.Trim() == "" ? boxes.DefaultName() : label.Text.Trim();
                if (editing != null)
                {
                    if (cfg.MenuSizes.Any(x => x != editing && MenuParam.Millimeters(x.Meters) == MenuParam.Millimeters(m.Value))) { Say(note, "Another button already uses that size.", true); return; }
                    editing.Name = n; editing.Meters = m.Value; Save(); ShowSizes(cfg.MenuSizes.IndexOf(editing)); stop();
                    Say(note, "Changed. Create the Unity package again to update the avatar's menu."); return;
                }
                if (!AddSize(n, m.Value)) { Say(note, "That size is already in the menu.", true); return; }
                label.Text = ""; boxes.Clear(); Say(note, MenuHint);
            };
            edit.Click += (s, e) => { if (editing != null) { stop(); Say(note, MenuHint); } else start(); };
            list.DoubleClick += (s, e) => { if (Selected() >= 0) start(); };
            add.Click += (s, e) => go(); boxes.Submit += go;
            label.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; go(); } };
            copy.Click += (s, e) => { foreach (var p in cfg.Presets) AddSize(p.Name, p.Meters); };
            remove.Click += (s, e) => { var i = Selected(); if (i >= 0) { if (cfg.MenuSizes[i] == editing) stop(); cfg.MenuSizes.RemoveAt(i); Save(); ShowSizes(Math.Min(i, cfg.MenuSizes.Count - 1)); } };
            Action<int> move = d => { int i = Selected(), j = i + d; if (i < 0 || j < 0 || j >= cfg.MenuSizes.Count) return; var x = cfg.MenuSizes[i]; cfg.MenuSizes[i] = cfg.MenuSizes[j]; cfg.MenuSizes[j] = x; Save(); ShowSizes(j); };
            up.Click += (s, e) => move(-1); down.Click += (s, e) => move(1);

            list.AccessibleName = "Sizes in this menu";
            var header = new ListHeader { Size = new System.Drawing.Size(Theme.S(508), Theme.S(22)), Margin = new Padding(0) };

            var reset = Theme.Check("Include \"Reset size\"", cfg.ResetButton);
            var listFile = Theme.Check("Save a backup file too", cfg.ListFile); reset.Margin = new Padding(0, 4, 24, 4);
            listFile.CheckedChanged += (s, e) => { cfg.ListFile = listFile.Checked; Save(); };
            reset.CheckedChanged += (s, e) => { cfg.ResetButton = reset.Checked; Save(); };
            syncSwitch = Theme.Check("Smooth for other players too", cfg.SyncTool); syncSwitch.Margin = new Padding(0, 6, 24, 4);
            syncSwitch.CheckedChanged += (s, e) => { cfg.SyncTool = syncSwitch.Checked; Save(); if (syncSwitch.Checked) Say(note, "The package will include a Unity tool. After importing, run Tools > SizeSwitch > Add smooth sync to avatar. It uses 9 synced bits."); };
            var tool = Theme.Btn("Save only that tool"); tool.Tall = 28; tool.Font = Theme.Small; tool.Click += (s, e) => SaveTool();
            var export = Theme.Btn("Create Unity package", true); var open = Theme.Btn("Open..."); showFile = Theme.Btn("Show file"); showFile.Visible = false;
            export.Click += (s, e) => { if (editing != null) { Say(note, "Save or cancel the size you're editing first.", true); return; } Export(); };
            open.Click += (s, e) => { var c = OpenPackage(); if (c == null) return; stop(); name.Text = c.Avatar; reset.Checked = c.Reset; cfg.MenuSizes = c.Sizes; Save(); ShowSizes(0);
                Say(note, "Opened the " + (c.Avatar == "" ? "" : c.Avatar + " ") + "menu. " + (c.Skipped > 0 ? "Skipped " + c.Skipped + (c.Skipped == 1 ? " line" : " lines") + " it couldn't read." : "Keep the avatar name the same and the new package will update the old menu."), c.Skipped > 0); };
            showFile.Click += (s, e) => { try { Process.Start("explorer.exe", "/select,\"" + lastExport + "\""); } catch { } };

            menuPage.Controls.AddRange(new Control[] {
                Theme.Field(name, 508, null, "Avatar name"),
                Theme.Row(boxes, Low(Theme.Field(label, 180, null, "Button name (optional)")), Low(add)),
                header, new Frame(list, 508, 98, 6) { Margin = new Padding(0, 0, 0, 4) }, Theme.Row(edit, remove, up, down, copy), Theme.Row(reset, listFile), Theme.Row(syncSwitch, tool), Theme.Row(export, open, showFile) });
            ShowSizes(-1);
        }

        int Selected() => list.SelectedIndex;
        bool AddSize(string n, double m)
        {
            if (cfg.MenuSizes.Any(x => MenuParam.Millimeters(x.Meters) == MenuParam.Millimeters(m))) return false;
            cfg.MenuSizes.Add(new Size { Name = n, Meters = m }); Save(); ShowSizes(cfg.MenuSizes.Count - 1); return true;
        }
        void ShowSizes(int select)
        {
            list.BeginUpdate(); list.Items.Clear();
            foreach (var x in cfg.MenuSizes) list.Items.Add(x);
            if (select >= 0 && select < list.Items.Count) list.SelectedIndex = select;
            list.EndUpdate();
        }

        Exporter.Contents OpenPackage()
        {
            var warn = "This only works with files made by SizeSwitch: a Unity package, or the backup file saved next to it. Anything else can't be opened." +
                (cfg.MenuSizes.Count > 0 ? "\n\nOpening one replaces the sizes in your list now." : "");
            if (!Prompt.Ask(this, "Open a SizeSwitch menu", warn, "Choose file")) return null;
            using (var d = new OpenFileDialog { Title = "Open a file made by SizeSwitch", Filter = "SizeSwitch files|*.unitypackage;*.txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                try { return Exporter.Open(d.FileName); }
                catch (InvalidDataException) { Say(note, "That file wasn't made by SizeSwitch, so it can't be opened. Your list hasn't changed.", true); }
                catch (Exception ex) { Say(note, "Couldn't open that file: " + ex.Message, true); }
                return null;
            }
        }

        void Export()
        {
            if (cfg.MenuSizes.Count == 0) { Say(note, "Add at least one size first.", true); return; }
            if (!cfg.SyncTool && !cfg.SyncAsked)
            {
                var add = Prompt.Choose(this, "Smooth for other players?",
                    "Smooth resizing only looks smooth to you. Other players see you sink into the floor or float until your size catches up.\n\n" +
                    "To fix that, include the smooth sync tool. After importing the package, click your avatar in Unity and run Tools > SizeSwitch > Add smooth sync to avatar, once per avatar. It uses 9 synced bits.",
                    "Include it", "Export without it", "Don't ask again", out var never);
                if (add == null) return;
                cfg.SyncAsked = never; if (add.Value) syncSwitch.Checked = true; Save();
            }
            var n = Exporter.SafeName(cfg.AvatarName); Save();
            using (var d = new SaveFileDialog { Filter = "Unity package|*.unitypackage", FileName = n + " Size Menu.unitypackage", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Exporter.Write(d.FileName, n, cfg.MenuSizes, cfg.ResetButton, cfg.SyncTool); }
                catch (Exception ex) { Say(note, "Couldn't save the package: " + ex.Message, true); return; }
                string problem = null;
                if (cfg.ListFile) try { Exporter.WriteList(Path.ChangeExtension(d.FileName, ".txt"), n, cfg.MenuSizes, cfg.ResetButton); } catch (Exception ex) { problem = ex.Message; }
                lastExport = d.FileName; showFile.Visible = true;
                Say(note, "Saved. Import it in Unity, drag \"" + (n.Length > 24 ? "the prefab" : n + " Size Menu") + "\" onto your avatar, then upload. If the buttons do nothing in VRChat, use Options > OSC > Reset Config.");
                if (cfg.SyncTool) Say(note, "Saved. Import it in Unity and drag \"" + (n.Length > 24 ? "the prefab" : n + " Size Menu") + "\" onto your avatar. Then run Tools > SizeSwitch > Add smooth sync to avatar, and upload.");
                if (problem != null) Say(note, "The Unity package was saved, but the backup file wasn't: " + problem, true);
            }
        }

        void SaveTool()
        {
            using (var d = new SaveFileDialog { Filter = "Unity package|*.unitypackage", FileName = "SizeSwitch Smooth Sync.unitypackage", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Exporter.WriteTool(d.FileName); }
                catch (Exception ex) { Say(note, "Couldn't save the tool: " + ex.Message, true); return; }
                lastExport = d.FileName; showFile.Visible = true;
                Say(note, "Saved. Import it in Unity, click your avatar, then run Tools > SizeSwitch > Add smooth sync to avatar and upload. It uses 9 synced bits.");
            }
        }

        void Save() => cfg.Save();
    }
}

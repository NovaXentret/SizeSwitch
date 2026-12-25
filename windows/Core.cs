using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace SizeSwitch
{
    public class Size
    {
        public string Name { get; set; }
        public double Meters { get; set; }
    }

    /// <summary>Parsing, formatting and converting heights. Meters is always the stored value.</summary>
    public static class Units
    {
        public const double MetersPerFoot = 0.3048;
        // The range VRChat officially supports.
        public const double Min = 0.1, Max = 100;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string Num = @"(\d+(?:\.\d*)?|\.\d+)";
        static readonly Regex FeetRx = new Regex(@"^" + Num + @"\s*(?:'|ft\.?|feet|foot)?$");
        static readonly Regex FeetInRx = new Regex(@"^" + Num + @"\s*(?:'|ft\.?|feet|foot|\s)\s*" + Num + "\\s*(?:\"|''|in\\.?|inch|inches)?$");
        static readonly Regex InRx = new Regex(@"^" + Num + "\\s*(?:\"|''|in\\.?|inch|inches)$");
        static readonly Regex MeterRx = new Regex(@"^" + Num + @"\s*(m|cm|meters?|metres?)?$");

        static string Clean(string s) => (s ?? "").Trim().ToLowerInvariant()
            .Replace('\u2019', '\'').Replace('\u2018', '\'').Replace('\u2032', '\'')
            .Replace('\u201d', '"').Replace('\u201c', '"').Replace('\u2033', '"').Replace(',', '.');
        static double D(string s) => double.Parse(s, NumberStyles.Float, Inv);

        /// <summary>Accepts 10, 10.5, 10ft, 5'11, 5'11", 5 11, 5 ft 11 in, 71in.</summary>
        public static double? ParseFeet(string text)
        {
            var s = Clean(text);
            var m = FeetRx.Match(s);
            if (m.Success) return D(m.Groups[1].Value) * MetersPerFoot;
            m = InRx.Match(s);
            if (m.Success) return D(m.Groups[1].Value) / 12 * MetersPerFoot;
            m = FeetInRx.Match(s);
            if (m.Success) return (D(m.Groups[1].Value) + D(m.Groups[2].Value) / 12) * MetersPerFoot;
            return null;
        }

        /// <summary>Accepts 3.05, 3.05m, 305cm.</summary>
        public static double? ParseMeters(string text)
        {
            var m = MeterRx.Match(Clean(text));
            if (!m.Success) return null;
            var v = D(m.Groups[1].Value);
            return m.Groups[2].Value == "cm" ? v / 100 : v;
        }

        public static string Feet(double meters)
        {
            var inches = Math.Round(meters / MetersPerFoot * 12, 1);
            var ft = Math.Floor(inches / 12 + 1e-9);
            var rest = Math.Round(inches - ft * 12, 1);
            return ft.ToString("0", Inv) + "' " + Math.Max(0, rest).ToString("0.#", Inv) + "\"";
        }
        public static string FeetShort(double meters)
        {
            var f = Feet(meters);
            return f.EndsWith("' 0\"") ? f.Substring(0, f.Length - 4) + " ft" : f;
        }
        public static string Meters(double meters) => meters.ToString("0.###", Inv);
        public static bool InRange(double m) => m >= Min - 1e-9 && m <= Max + 1e-9;
    }

    /// <summary>
    /// Each menu button drives a local-only bool whose NAME holds the size in millimeters
    /// (SizeSwitch/3048), so any copy of the app understands any exported menu.
    /// </summary>
    public static class MenuParam
    {
        public const string Prefix = "SizeSwitch/";
        public const string Reset = Prefix + "Reset";
        public const string Smooth = Prefix + "Smooth"; // A toggle that mirrors the app's own switch.
        public const string Speed = Prefix + "Speed";   // A dial from 0 to 1 that stands for 0 to 10 seconds.
        public const double MaxSeconds = 10;
        public static int Millimeters(double meters) => (int)Math.Round(meters * 1000);
        public static string For(double meters) => Prefix + Millimeters(meters).ToString(CultureInfo.InvariantCulture);
        public static double? ToMeters(string param)
        {
            if (!param.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            if (!int.TryParse(param.Substring(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var mm)) return null;
            var v = mm / 1000.0;
            return Units.InRange(v) ? v : (double?)null;
        }
    }

    /// <summary>Moves between two heights by equal ratios, so growing looks as even as shrinking.</summary>
    public class Glide
    {
        readonly double from, to, seconds;
        public Glide(double from, double to, double seconds) { this.from = from; this.to = to; this.seconds = seconds; }
        public double At(double elapsed, out bool done)
        {
            done = elapsed >= seconds;
            if (done) return to;
            var t = elapsed / seconds;
            t = t * t * (3 - 2 * t);
            return from * Math.Pow(to / from, t);
        }
    }

    public class Settings
    {
        public List<Size> Presets { get; set; }
        public List<Size> MenuSizes { get; set; }
        /// <summary>The person's own reset height for each avatar, by VRChat avatar ID.</summary>
        public Dictionary<string, double> AvatarDefaults { get; set; } = new Dictionary<string, double>();
        public string AvatarName { get; set; } = "";
        public bool Smooth { get; set; } = true;
        public double Seconds { get; set; } = 2;
        public bool ResetButton { get; set; } = true;
        public bool ListFile { get; set; } = true;
        public bool MetersFirst { get; set; }
        /// <summary>Closing the window leaves the app running by the clock.</summary>
        public bool Tray { get; set; } = true;
        public bool TrayExplained { get; set; }
        public bool OldPort { get; set; }
        /// <summary>Put the Unity tool that makes resizing smooth for other players in exported packages.</summary>
        public bool SyncTool { get; set; }
        /// <summary>Don't offer that tool again when exporting without it.</summary>
        public bool SyncAsked { get; set; }
        /// <summary>Ask GitHub now and then whether there is a newer version.</summary>
        public bool Updates { get; set; } = true;
        /// <summary>SteamVR opens SizeSwitch when it starts.</summary>
        public bool SteamVr { get; set; }
        public bool SteamVrAsked { get; set; }
        /// <summary>The newer version the tray already announced.</summary>
        public string Announced { get; set; } = "";

        static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SizeSwitch");
        static string FilePath => Path.Combine(Folder, "settings.txt");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static List<Size> Defaults()
        {
            var l = new List<Size>();
            foreach (var ft in new[] { 1, 3, 5, 6, 8, 10, 15, 20 }) l.Add(new Size { Name = ft + " ft", Meters = ft * Units.MetersPerFoot });
            return l;
        }
        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                // Plain text, because loading .NET's JSON library noticeably slows startup.
                if (File.Exists(FilePath)) s.Parse(File.ReadAllLines(FilePath));
                else if (File.Exists(Path.Combine(Folder, "settings.json"))) s = FromFirstVersion() ?? s;
            }
            catch { }
            s.AvatarDefaults = s.AvatarDefaults ?? new Dictionary<string, double>();
            s.Presets = Ok(s.Presets) ?? Defaults();
            s.MenuSizes = Ok(s.MenuSizes) ?? new List<Size>();
            if (!(s.Seconds >= 0)) s.Seconds = 2;
            s.Seconds = Math.Min(s.Seconds, MenuParam.MaxSeconds);
            return s;
        }
        static Settings FromFirstVersion() => new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(Path.Combine(Folder, "settings.json")));
        void Parse(string[] lines)
        {
            Presets = new List<Size>(); MenuSizes = new List<Size>();
            foreach (var line in lines)
            {
                var at = line.IndexOf('='); if (at < 0) continue;
                string k = line.Substring(0, at), v = line.Substring(at + 1);
                if (k == "avatar") AvatarName = v;
                else if (k == "smooth") Smooth = v == "1";
                else if (k == "reset") ResetButton = v == "1";
                else if (k == "listfile") ListFile = v == "1";
                else if (k == "metersfirst") MetersFirst = v == "1";
                else if (k == "synctool") SyncTool = v == "1";
                else if (k == "steamvr") SteamVr = v == "1";
                else if (k == "steamvrasked") SteamVrAsked = v == "1";
                else if (k == "updates") Updates = v == "1";
                else if (k == "announced") Announced = v;
                else if (k == "syncasked") SyncAsked = v == "1";
                else if (k == "tray") Tray = v == "1";
                else if (k == "trayexplained") TrayExplained = v == "1";
                else if (k == "oldport") OldPort = v == "1";
                else if (k == "seconds" && double.TryParse(v, NumberStyles.Float, Inv, out var d)) Seconds = d;
                else if (k == "default")
                {
                    var tab = v.IndexOf('\t');
                    if (tab > 0 && double.TryParse(v.Substring(0, tab), NumberStyles.Float, Inv, out var m) && Units.InRange(m)) AvatarDefaults[v.Substring(tab + 1)] = m;
                }
                else if (k == "preset" || k == "menu")
                {
                    var tab = v.IndexOf('\t');
                    if (tab > 0 && double.TryParse(v.Substring(0, tab), NumberStyles.Float, Inv, out var m)) (k == "menu" ? MenuSizes : Presets).Add(new Size { Meters = m, Name = v.Substring(tab + 1) });
                }
            }
        }
        static List<Size> Ok(List<Size> l) { l?.RemoveAll(x => x == null || !Units.InRange(x.Meters)); return l; }
        public void Save()
        {
            try
            {
                var l = new List<string> { "avatar=" + AvatarName, "smooth=" + (Smooth ? 1 : 0), "seconds=" + Seconds.ToString("R", Inv), "reset=" + (ResetButton ? 1 : 0), "oldport=" + (OldPort ? 1 : 0), "listfile=" + (ListFile ? 1 : 0), "metersfirst=" + (MetersFirst ? 1 : 0), "tray=" + (Tray ? 1 : 0), "trayexplained=" + (TrayExplained ? 1 : 0), "synctool=" + (SyncTool ? 1 : 0), "syncasked=" + (SyncAsked ? 1 : 0), "steamvr=" + (SteamVr ? 1 : 0), "steamvrasked=" + (SteamVrAsked ? 1 : 0), "updates=" + (Updates ? 1 : 0), "announced=" + Announced };
                foreach (var x in Presets) l.Add("preset=" + x.Meters.ToString("R", Inv) + "\t" + x.Name);
                foreach (var x in MenuSizes) l.Add("menu=" + x.Meters.ToString("R", Inv) + "\t" + x.Name);
                foreach (var x in AvatarDefaults) l.Add("default=" + x.Value.ToString("R", Inv) + "\t" + x.Key);
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FilePath, l);
            }
            catch { }
        }
    }
}

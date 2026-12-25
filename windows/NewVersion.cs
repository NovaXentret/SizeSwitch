using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Web.Script.Serialization;

namespace SizeSwitch
{
    /// <summary>Asks GitHub whether there's a newer release. Nothing is downloaded or installed.</summary>
    public static class NewVersion
    {
        public const string Page = "https://github.com/NovaXentret/SizeSwitch/releases/latest";
        const string Api = "https://api.github.com/repos/NovaXentret/SizeSwitch/releases/latest";

        public static bool IsNewer(string tag, Version mine) => Clean(tag) is Version v && v > new Version(mine.Major, mine.Minor, Math.Max(0, mine.Build));
        static Version Clean(string tag)
        {
            var p = (tag ?? "").TrimStart('v').Split('.');
            if (p.Length < 1 || p.Length > 3 || p.Any(x => !int.TryParse(x, out var n) || n < 0)) return null;
            var a = p.Select(int.Parse).Concat(new[] { 0, 0 }).ToArray(); return new Version(a[0], a[1], a[2]);
        }

        /// <summary>The newer version's number, or null if there isn't one or GitHub can't be reached.</summary>
        public static string Newer()
        {
            try
            {
                var mine = Assembly.GetExecutingAssembly().GetName().Version;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var r = (HttpWebRequest)WebRequest.Create(Api); r.UserAgent = "SizeSwitch/" + mine.ToString(3); r.Timeout = r.ReadWriteTimeout = 15000;
                using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream()))
                {
                    var o = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 2000000 }.DeserializeObject(s.ReadToEnd());
                    var tag = o["tag_name"] as string;
                    return IsNewer(tag, mine) ? tag.TrimStart('v') : null;
                }
            }
            catch { return null; }
        }
    }
}

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace SizeSwitch
{
    /// <summary>Puts SizeSwitch on SteamVR's own list of apps that open with it. Nothing here starts with Windows.</summary>
    public static class SteamVr
    {
        public const string Argument = "--steamvr", Key = "novaxentret.sizeswitch";
        static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SizeSwitch");
        public static string Manifest => Path.Combine(Folder, "sizeswitch.vrmanifest");

        public static bool Installed
        {
            get
            {
                try
                {
                    var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "openvr", "openvrpaths.vrpath");
                    var o = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f)) as System.Collections.Generic.Dictionary<string, object>;
                    foreach (var r in (object[])o["runtime"]) if (Directory.Exists((string)r)) return true;
                }
                catch { }
                return false;
            }
        }

        public static string ManifestText(string exe) => new JavaScriptSerializer().Serialize(new
        {
            source = "builtin",
            applications = new[] { new
            {
                app_key = Key, launch_type = "binary", binary_path_windows = exe, arguments = Argument, is_dashboard_overlay = true,
                strings = new { en_us = new { name = "SizeSwitch", description = "Sets your exact avatar height in VRChat." } }
            } }
        });

        /// <summary>SteamVR reads this file each time it starts, so rewriting it is enough if this copy is in a new folder.</summary>
        public static void PointHere(string exe) { try { if (File.ReadAllText(Manifest) != ManifestText(exe)) File.WriteAllText(Manifest, ManifestText(exe), new UTF8Encoding(false)); } catch { } }

        /// <summary>Null if it worked, otherwise what went wrong. Can take a moment, so not for the UI thread.</summary>
        public static string Set(bool on, string exe)
        {
            string problem;
            try
            {
                Directory.CreateDirectory(Folder);
                if (on) File.WriteAllText(Manifest, ManifestText(exe), new UTF8Encoding(false));
                problem = Tell(on);
            }
            catch (Exception e) { problem = e.Message; }
            // Without this file SteamVR can't start it, so turning it off works even if SteamVR didn't answer.
            if (!on || problem != null) try { File.Delete(Manifest); } catch { }
            return on ? problem : null;
        }

        static string Tell(bool on)
        {
            Load();
            var err = 0; VR_InitInternal2(ref err, 4, null); // 4 = utility: no headset needed.
            if (err != 0) return "SteamVR error " + err;
            try
            {
                foreach (var version in new[] { "IVRApplications_008", "IVRApplications_007" })
                {
                    var table = VR_GetGenericInterface("FnTable:" + version, ref err);
                    if (err != 0 || table == IntPtr.Zero) continue;
                    var path = Text(Manifest); var key = Text(Key);
                    try
                    {
                        if (on)
                        {
                            var r = At<AddManifest>(table, 0)(path, false); if (r != 0) return "SteamVR error " + r;
                            r = At<AutoLaunch>(table, 17)(key, true); return r == 0 ? null : "SteamVR error " + r;
                        }
                        At<AutoLaunch>(table, 17)(key, false); At<RemoveManifest>(table, 1)(path); return null;
                    }
                    finally { Marshal.FreeHGlobal(path); Marshal.FreeHGlobal(key); }
                }
                return "this SteamVR version isn't supported";
            }
            finally { VR_ShutdownInternal(); }
        }

        // The numbers used with At are places in Valve's IVRApplications table (openvr_api.cs).
        static T At<T>(IntPtr table, int i) where T : class => (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, i * IntPtr.Size), typeof(T));
        static IntPtr Text(string s) { var b = Encoding.UTF8.GetBytes(s + "\0"); var p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }

        /// <summary>Valve's library travels inside the exe and has to be a real file before Windows can use it.</summary>
        static void Load()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            var file = Path.Combine(Folder, "openvr_api.dll");
            using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("openvr_api.dll"))
            {
                var b = new byte[r.Length]; for (int at = 0, n; at < b.Length && (n = r.Read(b, at, b.Length - at)) > 0; at += n) { }
                var same = false; try { same = Convert.ToBase64String(File.ReadAllBytes(file)) == Convert.ToBase64String(b); } catch { }
                if (!same) File.WriteAllBytes(file, b);
            }
            if (LoadLibrary(file) == IntPtr.Zero) throw new Exception("Windows couldn't load openvr_api.dll");
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int AddManifest(IntPtr path, [MarshalAs(UnmanagedType.I1)] bool temporary);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int RemoveManifest(IntPtr path);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int AutoLaunch(IntPtr key, [MarshalAs(UnmanagedType.I1)] bool on);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string file);
        [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)] static extern uint VR_InitInternal2(ref int error, int type, [MarshalAs(UnmanagedType.LPStr)] string info);
        [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr VR_GetGenericInterface([MarshalAs(UnmanagedType.LPStr)] string version, ref int error);
        [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)] static extern void VR_ShutdownInternal();
    }
}

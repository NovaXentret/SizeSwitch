using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SizeSwitch
{
    /// <summary>Writes a .unitypackage with a VRCFury prefab, its menus, and its parameter list.</summary>
    public static class Exporter
    {
        const string VrcSdkDll = "67cc4cb7839cd3741b63733d5adf0442"; // VRCSDK3A.dll
        const string VrcFury = "d9e94e501a2d4c95bff3d5601013d923";   // VRCFury.cs
        const string Prefix = "Size Menu"; // The submenu VRCFury puts the buttons in. People can change it on the prefab.
        const int Button = 101, Toggle = 102, SubMenu = 103, Radial = 203;

        class Control { public string Name, Param, SubMenuGuid, IconGuid; public bool IsToggle, IsDial; }

        public static string SafeName(string name)
        {
            var s = new string((name ?? "").Trim().Select(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_').ToArray()).Trim();
            return s.Length == 0 ? "Avatar" : s.Length > 60 ? s.Substring(0, 60).Trim() : s;
        }

        public static void Write(string file, string avatarName, IList<Size> sizes, bool resetButton, bool syncTool = false)
        {
            if (sizes.Count == 0) throw new InvalidOperationException("Add at least one size first.");
            var name = SafeName(avatarName);
            var folder = "Assets/SizeSwitch/" + name + "/";
            var files = new List<Tuple<string, string, string>>(); // path, guid, content
            // Same name gives the same GUIDs, so importing a newer export updates the old one in place.
            Func<string, string> guid = f => Guid32("SizeSwitch|" + name + "|" + f);

            var controls = sizes.Select(s => new Control { Name = s.Name, Param = MenuParam.For(s.Meters) }).ToList();
            var main = new List<Control> { new Control { Name = "Sizes", SubMenuGuid = guid("Sizes 1") } };
            if (resetButton) main.Add(new Control { Name = "Reset size", Param = MenuParam.Reset, IconGuid = IconGuid("Reset size") });
            main.Add(new Control { Name = "Smooth resizing", Param = MenuParam.Smooth, IsToggle = true, IconGuid = IconGuid("Smooth resizing") });
            main.Add(new Control { Name = "Resizing speed (0-10s)", Param = MenuParam.Speed, IsDial = true, IconGuid = IconGuid("Resizing speed") });
            files.Add(Tuple.Create(folder + "Size Menu.asset", guid("Size Menu"), MenuYaml("Size Menu", main)));

            // VRChat allows 8 controls per menu page.
            var pages = new List<List<Control>>();
            var left = new Queue<Control>(controls);
            while (left.Count > 0)
            {
                var page = new List<Control>();
                var take = left.Count <= 8 ? 8 : 7;
                while (page.Count < take && left.Count > 0) page.Add(left.Dequeue());
                pages.Add(page);
            }
            for (var i = 0; i < pages.Count; i++)
            {
                var asset = "Sizes " + (i + 1);
                if (i + 1 < pages.Count) pages[i].Add(new Control { Name = "More", SubMenuGuid = guid("Sizes " + (i + 2)) });
                files.Add(Tuple.Create(folder + asset + ".asset", guid(asset), MenuYaml(asset, pages[i])));
            }
            files.Add(Tuple.Create(folder + "Size Parameters.asset", guid("Size Parameters"),
                ParamsYaml(main.Concat(controls).Where(c => c.Param != null).Select(c => c.Param).Distinct())));
            var prefab = name + " Size Menu";
            files.Add(Tuple.Create(folder + prefab + ".prefab", guid("prefab"),
                PrefabYaml(prefab, folder, guid("Size Menu"), guid("Size Parameters"))));

            using (var fs = File.Create(file))
            using (var gz = new GZipStream(fs, CompressionMode.Compress))
            {
                foreach (var f in files)
                {
                    var isPrefab = f.Item1.EndsWith(".prefab");
                    Tar(gz, f.Item2 + "/", null);
                    Tar(gz, f.Item2 + "/asset", f.Item3);
                    Tar(gz, f.Item2 + "/asset.meta", "fileFormatVersion: 2\nguid: " + f.Item2 + "\n" +
                        (isPrefab ? "PrefabImporter:\n  externalObjects: {}\n" : "NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 11400000\n") +
                        "  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
                    Tar(gz, f.Item2 + "/pathname", f.Item1);
                }
                foreach (var icon in new[] { "Reset size", "Smooth resizing", "Resizing speed" })
                {
                    if (icon == "Reset size" && !resetButton) continue;
                    var id = IconGuid(icon);
                    Tar(gz, id + "/", null);
                    using (var r = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(icon + ".png"))
                    { var png = new byte[r.Length]; Fill(r, png, png.Length); TarBytes(gz, id + "/asset", png); }
                    Tar(gz, id + "/asset.meta", IconMeta(id));
                    Tar(gz, id + "/pathname", "Assets/SizeSwitch/Icons/" + icon + ".png");
                }
                if (syncTool) AddTool(gz);
                gz.Write(new byte[1024], 0, 1024);
            }
        }

        /// <summary>A package with only the Unity tool that makes smooth resizing look right to other players.</summary>
        public static void WriteTool(string file)
        {
            using (var fs = File.Create(file))
            using (var gz = new GZipStream(fs, CompressionMode.Compress)) { AddTool(gz); gz.Write(new byte[1024], 0, 1024); }
        }
        static void AddTool(Stream gz)
        {
            foreach (var f in new[] { "SizeSwitchSync.cs", "SizeSwitch.Sync.Editor.asmdef" })
            {
                var id = Guid32("SizeSwitch|sync|" + f);
                Tar(gz, id + "/", null);
                using (var r = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(f))
                { var b = new byte[r.Length]; Fill(r, b, b.Length); TarBytes(gz, id + "/asset", b); }
                Tar(gz, id + "/asset.meta", "fileFormatVersion: 2\nguid: " + id + "\n" + (f.EndsWith(".cs")
                    ? "MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n"
                    : "AssemblyDefinitionImporter:\n  externalObjects: {}\n") + "  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
                Tar(gz, id + "/pathname", "Assets/SizeSwitch/Smooth Sync/Editor/" + f);
            }
        }

        public class Contents { public string Avatar; public List<Size> Sizes = new List<Size>(); public bool Reset; public int Skipped; }

        const string ListHeader = "SizeSwitch menu";

        /// <summary>Saves the list as a small text file that people can also read and edit by hand.</summary>
        public static void WriteList(string file, string avatarName, IEnumerable<Size> sizes, bool resetButton)
        {
            // Never replace someone's own text file that happens to have the same name.
            if (File.Exists(file) && new FileInfo(file).Length > 0 && !IsList(file)) throw new IOException("a different file named \"" + Path.GetFileName(file) + "\" is already there.");
            var l = new List<string> { ListHeader, "avatar = " + SafeName(avatarName), "reset button = " + (resetButton ? "yes" : "no"), "", "# Each size is: meters | button name" };
            l.AddRange(sizes.Select(x => "size = " + x.Meters.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " | " + x.Name));
            File.WriteAllLines(file, l, new UTF8Encoding(true));
        }
        static bool IsList(string file) { using (var r = new StreamReader(file)) { var b = new char[64]; var n = r.Read(b, 0, 64); return new string(b, 0, n).TrimStart().StartsWith(ListHeader, StringComparison.OrdinalIgnoreCase); } }

        static Contents ReadList(string file)
        {
            var c = new Contents { Avatar = "", Reset = true };
            foreach (var raw in File.ReadAllLines(file).Skip(1))
            {
                var line = raw.Trim(); var at = line.IndexOf('=');
                if (line.Length == 0 || line[0] == '#') continue;
                if (at < 0) { c.Skipped++; continue; }
                string k = line.Substring(0, at).Trim().ToLowerInvariant(), v = line.Substring(at + 1).Trim();
                if (k == "avatar") c.Avatar = v;
                else if (k == "reset button") c.Reset = !v.StartsWith("n", StringComparison.OrdinalIgnoreCase);
                else if (k == "size")
                {
                    var bar = v.IndexOf('|');
                    var m = Units.ParseMeters(bar < 0 ? v : v.Substring(0, bar));
                    var name = bar < 0 ? "" : v.Substring(bar + 1).Trim();
                    if (m == null || !Units.InRange(m.Value) || c.Sizes.Any(x => MenuParam.Millimeters(x.Meters) == MenuParam.Millimeters(m.Value))) { c.Skipped++; continue; }
                    c.Sizes.Add(new Size { Meters = m.Value, Name = name.Length == 0 ? Units.FeetShort(m.Value) : name.Length > 32 ? name.Substring(0, 32) : name });
                }
                else c.Skipped++;
            }
            if (c.Sizes.Count == 0) throw new InvalidDataException();
            return c;
        }

        /// <summary>Opens either kind of file this app saves, going by what's inside rather than the file's name.</summary>
        public static Contents Open(string file) => new FileInfo(file).Length < 1000000 && IsList(file) ? ReadList(file) : Read(file);

        /// <summary>Reads back a package made by Write. Throws InvalidDataException for anything else.</summary>
        public static Contents Read(string file)
        {
            var assets = new Dictionary<string, string>(); var paths = new Dictionary<string, string>();
            if (new FileInfo(file).Length > 5000000) throw new InvalidDataException(); // Ours are a few KB.
            var raw = File.ReadAllBytes(file);
            try
            {
                using (var fs = new MemoryStream(raw))
                using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                {
                    var h = new byte[512]; long total = 0;
                    while (Fill(gz, h, 512) && h[0] != 0)
                    {
                        var path = Encoding.ASCII.GetString(h, 0, 100).TrimEnd('\0');
                        var size = Convert.ToInt64(Encoding.ASCII.GetString(h, 124, 12).Trim('\0', ' '), 8);
                        if (size < 0 || (total += size + 512) > 5000000) throw new InvalidDataException();
                        var data = new byte[(size + 511) / 512 * 512];
                        if (!Fill(gz, data, data.Length)) throw new InvalidDataException();
                        var bits = path.Split('/');
                        if (bits.Length != 2) continue;
                        var text = Encoding.UTF8.GetString(data, 0, (int)size);
                        if (bits[1] == "asset") assets[bits[0]] = text; else if (bits[1] == "pathname") paths[bits[0]] = text.Split('\n')[0];
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is ArgumentException || ex is OverflowException) { throw new InvalidDataException(); }

            // Asset IDs are worked out from the avatar name, so a match shows this app made the package.
            var main = paths.FirstOrDefault(p => p.Value.StartsWith("Assets/SizeSwitch/") && p.Value.EndsWith("/Size Menu.asset"));
            var name = main.Value?.Split('/')[2];
            if (name == null || main.Key != Guid32("SizeSwitch|" + name + "|Size Menu")) throw new InvalidDataException();
            var c = new Contents { Avatar = name };
            // Sizes live on the "Sizes" pages. One earlier version put the first page straight on "Size Menu".
            for (var i = 0; ; i++)
            {
                if (!assets.TryGetValue(Guid32("SizeSwitch|" + name + "|" + (i == 0 ? "Size Menu" : "Sizes " + i)), out var yaml)) { if (i <= 1) continue; break; }
                string label = null;
                foreach (var line in yaml.Split('\n'))
                {
                    if (line.StartsWith("  - name: ")) label = Unquote(line.Substring(10).Trim());
                    else if (line.StartsWith("      name: ") && label != null)
                    {
                        var inParam = line.Substring(12).Trim();
                        var m = MenuParam.ToMeters(inParam);
                        if (inParam == MenuParam.Reset) c.Reset = true;
                        else if (m != null) c.Sizes.Add(new Size { Name = label, Meters = m.Value });
                        label = null;
                    }
                }
            }
            if (c.Sizes.Count == 0) throw new InvalidDataException();
            return c;
        }
        static bool Fill(Stream s, byte[] b, int n)
        {
            for (var at = 0; at < n;) { var r = s.Read(b, at, n - at); if (r <= 0) return false; at += r; }
            return true;
        }
        static string Unquote(string s)
        {
            if (s.Length < 2 || s[0] != '"') return s;
            var sb = new StringBuilder();
            for (var i = 1; i < s.Length - 1; i++)
                if (s[i] != '\\') sb.Append(s[i]);
                else if (s[++i] == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                else sb.Append(s[i]);
            return sb.ToString();
        }

        // Every avatar's menu shares one copy of the icons.
        static string IconGuid(string icon) => Guid32("SizeSwitch|icons|" + icon);
        // 256 px and compressed, which is what VRChat requires of menu icons.
        static string IconMeta(string guid)
        {
            Func<string, string> platform = p => "  - serializedVersion: 3\n    buildTarget: " + p + "\n    maxTextureSize: 256\n    resizeAlgorithm: 0\n    textureFormat: -1\n    textureCompression: 1\n    compressionQuality: 50\n    crunchedCompression: 0\n    allowsAlphaSplitting: 0\n    overridden: 0\n";
            return "fileFormatVersion: 2\nguid: " + guid + "\nTextureImporter:\n  externalObjects: {}\n  serializedVersion: 12\n  mipmaps:\n    mipMapMode: 0\n    enableMipMap: 0\n    sRGBTexture: 1\n    linearTexture: 0\n" +
                "  isReadable: 0\n  textureFormat: 1\n  maxTextureSize: 256\n  textureSettings:\n    serializedVersion: 2\n    filterMode: 1\n    aniso: 1\n    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n  nPOTScale: 1\n  compressionQuality: 50\n" +
                "  alphaUsage: 1\n  alphaIsTransparency: 1\n  textureType: 0\n  textureShape: 1\n  platformSettings:\n" + platform("DefaultTexturePlatform") + "  userData: \n  assetBundleName: \n  assetBundleVariant: \n";
        }

        static string Guid32(string s)
        {
            using (var md5 = MD5.Create()) return string.Concat(md5.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b => b.ToString("x2")));
        }

        static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in s ?? "")
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32 || c > 126) sb.Append("\\u").Append(((int)c).ToString("X4"));
                else sb.Append(c);
            return sb.Append('"').ToString();
        }

        const string Head = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n";
        static string Script(long fileId, string assetName) => Head +
            "--- !u!114 &11400000\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n" +
            "  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: 0}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n" +
            "  m_Script: {fileID: " + fileId + ", guid: " + VrcSdkDll + ", type: 3}\n  m_Name: " + Q(assetName) + "\n  m_EditorClassIdentifier: \n";

        static string MenuYaml(string assetName, IEnumerable<Control> controls)
        {
            var sb = new StringBuilder(Script(-340790334, assetName)).Append("  controls:\n");
            foreach (var c in controls)
                sb.Append("  - name: ").Append(Q(c.Name)).Append("\n    icon: ").Append(c.IconGuid == null ? "{fileID: 0}" : "{fileID: 2800000, guid: " + c.IconGuid + ", type: 3}").Append("\n    type: ").Append(c.SubMenuGuid != null ? SubMenu : c.IsDial ? Radial : c.IsToggle ? Toggle : Button)
                  .Append("\n    parameter:\n      name: ").Append(c.IsDial ? "" : c.Param ?? "").Append("\n    value: 1\n    style: 0\n    subMenu: ")
                  .Append(c.SubMenuGuid != null ? "{fileID: 11400000, guid: " + c.SubMenuGuid + ", type: 2}" : "{fileID: 0}")
                  .Append(c.IsDial ? "\n    subParameters:\n    - name: " + c.Param : "\n    subParameters: []").Append("\n    labels: []\n");
            return sb.ToString();
        }

        static string ParamsYaml(IEnumerable<string> names)
        {
            var sb = new StringBuilder(Script(-1506855854, "Size Parameters")).Append("  isEmpty: 0\n  parameters:\n");
            foreach (var n in names) // valueType 1 = Float, 2 = Bool. Not synced, so it costs none of the avatar's 256 bits.
                sb.Append("  - name: ").Append(n).Append("\n    valueType: ").Append(n == MenuParam.Speed ? 1 : 2).Append("\n    saved: 0\n    defaultValue: ").Append(n == MenuParam.Speed ? "0.2" : n == MenuParam.Smooth ? "1" : "0").Append("\n    networkSynced: 0\n");
            return sb.ToString();
        }

        static string PrefabYaml(string name, string folder, string menuGuid, string paramGuid)
        {
            const string none = "  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n";
            const string go = "4100000000000000001", tr = "4100000000000000002", mb = "4100000000000000003", rid = "4100000000000000004";
            Func<string, string, string> wrap = (g, path) =>
                "            version: 1\n            fileID: 11400000\n            guid: " + g + "\n            id: " + Q(g + "|" + path) +
                "\n            objRef: {fileID: 11400000, guid: " + g + ", type: 2}\n";
            return Head +
                "--- !u!1 &" + go + "\nGameObject:\n" + none + "  serializedVersion: 6\n  m_Component:\n  - component: {fileID: " + tr + "}\n  - component: {fileID: " + mb + "}\n" +
                "  m_Layer: 0\n  m_Name: " + Q(name) + "\n  m_TagString: Untagged\n  m_Icon: {fileID: 0}\n  m_NavMeshLayer: 0\n  m_StaticEditorFlags: 0\n  m_IsActive: 1\n" +
                "--- !u!4 &" + tr + "\nTransform:\n" + none + "  m_GameObject: {fileID: " + go + "}\n  serializedVersion: 2\n  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}\n" +
                "  m_LocalPosition: {x: 0, y: 0, z: 0}\n  m_LocalScale: {x: 1, y: 1, z: 1}\n  m_ConstrainProportionsScale: 0\n  m_Children: []\n  m_Father: {fileID: 0}\n  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}\n" +
                "--- !u!114 &" + mb + "\nMonoBehaviour:\n" + none + "  m_GameObject: {fileID: " + go + "}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n" +
                "  m_Script: {fileID: 11500000, guid: " + VrcFury + ", type: 3}\n  m_Name: \n  m_EditorClassIdentifier: \n  version: 3\n  config:\n    features: []\n" +
                "  content:\n    rid: " + rid + "\n  references:\n    version: 2\n    RefIds:\n    - rid: " + rid + "\n      type: {class: FullController, ns: VF.Model.Feature, asm: VRCFury}\n" +
                "      data:\n        version: 4\n        controllers: []\n        menus:\n        - menu:\n" + wrap(menuGuid, folder + "Size Menu.asset") +
                "          prefix: " + Prefix + "\n        prms:\n        - parameters:\n" + wrap(paramGuid, folder + "Size Parameters.asset") +
                "        smoothedPrms: []\n        globalParams:\n        - " + Q(MenuParam.Prefix + "*") +
                "\n        ignoreSaved: 0\n        toggleParam: \n        rootObjOverride: {fileID: 0}\n        rootBindingsApplyToAvatar: 0\n        rewriteBindings: []\n        allowMissingAssets: 0\n        injectParams: []\n";
        }

        static void Tar(Stream o, string path, string content) => TarBytes(o, path, content == null ? null : new UTF8Encoding(false).GetBytes(content));
        static void TarBytes(Stream o, string path, byte[] content)
        {
            var data = content ?? new byte[0];
            var h = new byte[512];
            Action<int, string> put = (at, s) => Encoding.ASCII.GetBytes(s).CopyTo(h, at);
            put(0, path);
            put(100, content == null ? "0000755\0" : "0000644\0"); put(108, "0000000\0"); put(116, "0000000\0");
            put(124, Convert.ToString(data.Length, 8).PadLeft(11, '0') + "\0"); // Unity only notices that a file changed if its date did.
            put(136, Convert.ToString((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds, 8).PadLeft(11, '0') + "\0");
            put(148, "        "); put(156, content == null ? "5" : "0"); put(257, "ustar\0"); put(263, "00");
            put(148, Convert.ToString(h.Sum(b => (int)b), 8).PadLeft(6, '0') + "\0 ");
            o.Write(h, 0, 512); o.Write(data, 0, data.Length);
            var pad = (512 - data.Length % 512) % 512; o.Write(new byte[pad], 0, pad);
        }
    }
}

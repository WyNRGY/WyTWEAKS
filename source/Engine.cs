// WyTWEAKS by wynrgy
// How the app changes things and puts them back: the current user's own settings
// (HKEY_CURRENT_USER), the power plan and Fortnite's settings file. The monitor,
// NVIDIA's driver and everything that needs administrator rights are in
// Machine.cs. The list of tweaks is in Tweaks.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WyTweaks
{
    /// <summary>Where the app reads and writes. The tests point these at throwaway places.</summary>
    public static class Places
    {
        static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string RegistryPrefix = "";
        public static bool LiveSystem = true;
        public static string DataDir = Path.Combine(Local, "WyTWEAKS");
        public static string Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        public static string StartupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        public static string FortniteConfig = Path.Combine(Local, @"FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini");
        public static string FortniteLog = Path.Combine(Local, @"FortniteGame\Saved\Logs\FortniteGame.log");
        // Where drivers keep their shaders.
        public static string LocalData = Local;
        public static string LocalLow = Path.Combine(Path.GetDirectoryName(Local), "LocalLow");
    }

    // ------------------------------------------------------------------ backup

    /// <summary>Remembers the original value of everything the app changes, so Undo can put it back.</summary>
    public sealed class Backup
    {
        readonly string file;
        readonly Dictionary<string, Dictionary<string, string>> map = new Dictionary<string, Dictionary<string, string>>();

        public Backup()
        {
            file = Path.Combine(Places.DataDir, "backup.txt");
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length != 3) continue;
                Slot(Uri.UnescapeDataString(p[0]))[Uri.UnescapeDataString(p[1])] = Uri.UnescapeDataString(p[2]);
            }
        }

        Dictionary<string, string> Slot(string id)
        {
            Dictionary<string, string> d;
            if (!map.TryGetValue(id, out d)) { d = new Dictionary<string, string>(); map[id] = d; }
            return d;
        }

        public bool Has(string id) { return map.ContainsKey(id) && map[id].Count > 0; }

        /// <summary>The first value wins: applying twice must not replace the real original.</summary>
        public void Remember(string id, string item, string value)
        {
            Dictionary<string, string> d = Slot(id);
            if (!d.ContainsKey(item)) d[item] = value;
        }

        /// <summary>For notes about a tweak. Unlike a saved value, the newest one wins.</summary>
        public void Keep(string id, string item, string value) { Slot(id)[item] = value; }
        public void Drop(string id, string item) { if (map.ContainsKey(id)) map[id].Remove(item); }

        public bool TryGet(string id, string item, out string value)
        {
            value = null;
            return map.ContainsKey(id) && map[id].TryGetValue(item, out value);
        }

        public List<KeyValuePair<string, string>> Items(string id)
        {
            return map.ContainsKey(id) ? map[id].ToList() : new List<KeyValuePair<string, string>>();
        }

        public void Forget(string id) { map.Remove(id); Save(); }

        public void Save()
        {
            Directory.CreateDirectory(Places.DataDir);
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, Dictionary<string, string>> t in map)
                foreach (KeyValuePair<string, string> v in t.Value)
                    sb.Append(Uri.EscapeDataString(t.Key)).Append('\t')
                      .Append(Uri.EscapeDataString(v.Key)).Append('\t')
                      .Append(Uri.EscapeDataString(v.Value)).Append("\r\n");
            string temp = file + ".new";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }
    }

    // ------------------------------------------------------------------ tweaks

    /// <summary>One of the values a tweak can set, like a resolution.</summary>
    public sealed class Choice
    {
        public readonly string Label, Value;
        public Choice(string label, string value) { Label = label; Value = value; }
    }

    public abstract class Tweak
    {
        public string Id;
        public string Group;
        public string Title;
        public string Detail;
        public bool Extra;      // useful for some people, so not part of "recommended"
        public bool Retired;    // does nothing for the game. Only shown to people who turned it on, so they can undo it
        public bool Restart;    // only counts after a restart
        public bool NeedsYou;   // someone has to look at the screen, so --apply leaves it out
        public List<Choice> Choices;        // null for a tweak that is only on or off
        public string Chosen;               // the value of the choice that counts now
        public string Guide, GuideLabel;    // help for when it doesn't look right

        /// <summary>Points at the choice this PC already uses, if there is one.</summary>
        public void FindChosen()
        {
            if (Choices == null || WhyNot() != null) return;
            string before = Chosen;
            bool found = false;
            try
            {
                foreach (Choice c in Choices)
                {
                    Chosen = c.Value;
                    if (found = IsOn()) return;
                }
            }
            finally { if (!found) Chosen = before; }
        }

        public virtual bool Recommended { get { return !Extra; } }
        /// <summary>Null when the tweak can be used on this PC, otherwise a short reason.</summary>
        public virtual string WhyNot() { return null; }
        public abstract bool IsOn();
        public abstract void Apply(Backup b);
        public abstract void Undo(Backup b);
    }

    public sealed class RegEdit
    {
        public string Path;
        public string Name;
        public Func<object, object> Next;   // old value (null when missing) -> new value
        public Func<object, bool> Ok;       // is the old value already what we want?
    }

    public class RegistryTweak : Tweak
    {
        public List<RegEdit> Edits = new List<RegEdit>();
        public Func<string> Blocker;
        public Action AfterChange;

        public override string WhyNot() { return Blocker == null ? null : Blocker(); }

        public override bool IsOn() { return Edits.All(e => e.Ok(Read(e))); }

        public override void Apply(Backup b)
        {
            foreach (RegEdit e in Edits) b.Remember(Id, e.Path + "|" + e.Name, Encode(e));
            b.Save();
            foreach (RegEdit e in Edits)
            {
                object next = e.Next(Read(e));
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Places.RegistryPrefix + e.Path))
                    k.SetValue(e.Name, next, KindOf(next));
            }
            if (AfterChange != null && Places.LiveSystem) AfterChange();
        }

        public override void Undo(Backup b)
        {
            foreach (RegEdit e in Edits)
            {
                string saved;
                if (!b.TryGet(Id, e.Path + "|" + e.Name, out saved)) continue;
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Places.RegistryPrefix + e.Path))
                {
                    if (saved == "absent") k.DeleteValue(e.Name, false);
                    else if (saved.StartsWith("dword:", StringComparison.Ordinal)) k.SetValue(e.Name, int.Parse(saved.Substring(6)), RegistryValueKind.DWord);
                    else if (saved.StartsWith("sz:", StringComparison.Ordinal)) k.SetValue(e.Name, saved.Substring(3), RegistryValueKind.String);
                    else if (saved.StartsWith("bin:", StringComparison.Ordinal)) k.SetValue(e.Name, Convert.FromBase64String(saved.Substring(4)), RegistryValueKind.Binary);
                }
            }
            if (AfterChange != null && Places.LiveSystem) AfterChange();
            b.Forget(Id);
        }

        public static object Read(RegEdit e)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Places.RegistryPrefix + e.Path))
                return k == null ? null : k.GetValue(e.Name);
        }

        static RegistryValueKind KindOf(object v)
        {
            return v is int ? RegistryValueKind.DWord : v is byte[] ? RegistryValueKind.Binary : RegistryValueKind.String;
        }

        static string Encode(RegEdit e)
        {
            object v = Read(e);
            if (v == null) return "absent";
            if (v is int) return "dword:" + (int)v;
            if (v is string) return "sz:" + (string)v;
            if (v is byte[]) return "bin:" + Convert.ToBase64String((byte[])v);
            throw new InvalidOperationException("Windows stores this setting in a way WyTWEAKS doesn't know, so it was left alone.");
        }
    }

    public sealed class PowerPlanTweak : Tweak
    {
        static readonly Guid High = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        static readonly Guid Ultimate = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");

        public PowerPlanTweak()
        {
            Id = "power";
            Group = Groups.System;
            Title = "High performance power plan";
            Detail = "Keeps the CPU from slowing down between fights. Uses more power, so skip it on a laptop battery";
        }

        public override bool Recommended { get { return !Native.HasBattery(); } }
        public override string WhyNot()
        {
            if (Checkup.SplitCpu) return Checkup.SplitCpuNote;
            uint size = 0;
            Guid g = High;
            return Native.PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size) == 0
                ? null : "This PC doesn't have that plan";
        }
        public override bool IsOn() { Guid g = Native.ActivePlan(); return g == High || g == Ultimate; }
        public override void Apply(Backup b)
        {
            b.Remember(Id, "plan", Native.ActivePlan().ToString());
            b.Save();
            Native.SetPlan(High);
        }
        public override void Undo(Backup b)
        {
            string saved;
            if (b.TryGet(Id, "plan", out saved)) Native.SetPlan(new Guid(saved));
            b.Forget(Id);
        }
    }

    /// <summary>Changes one value of the power plan that is active, for when the PC is plugged in.</summary>
    public sealed class PlanTweak : Tweak
    {
        public Guid Part, Setting;
        public uint Want;
        public Func<string> Blocker;

        public PlanTweak() { Group = Groups.System; }

        public override string WhyNot()
        {
            uint v;
            if (Blocker != null && Blocker() != null) return Blocker();
            return Native.TryReadPlanValue(Native.ActivePlan(), Part, Setting, out v) ? null : "Not on this PC";
        }
        public override bool IsOn()
        {
            uint v;
            return Native.TryReadPlanValue(Native.ActivePlan(), Part, Setting, out v) && v == Want;
        }
        public override void Apply(Backup b)
        {
            Guid plan = Native.ActivePlan();
            uint v;
            if (!Native.TryReadPlanValue(plan, Part, Setting, out v)) throw new InvalidOperationException("Couldn't read this power setting.");
            b.Remember(Id, plan.ToString(), v.ToString());
            b.Save();
            Native.WritePlanValue(plan, Part, Setting, Want);
        }
        public override void Undo(Backup b)
        {
            foreach (KeyValuePair<string, string> saved in b.Items(Id))
                Native.WritePlanValue(new Guid(saved.Key), Part, Setting, uint.Parse(saved.Value));
            b.Forget(Id);
        }
    }

    // ------------------------------------------------------------------ Fortnite

    public sealed class IniEdit
    {
        public string Section, Key, Value;
        public bool Add;        // write it even when Fortnite never did
        public IniEdit(string s, string k, string v) { Section = s; Key = k; Value = v; }
    }

    /// <summary>Edits single values in an ini file and leaves every other byte as it was.</summary>
    public sealed class Ini
    {
        readonly string path;
        readonly Encoding enc;
        readonly List<string> lines;
        readonly string bom = "";

        public Ini(string path)
        {
            this.path = path;
            byte[] raw = File.ReadAllBytes(path);
            bool utf16 = raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE;
            // Latin-1 maps every byte to one character and back, so nothing gets lost.
            enc = utf16 ? Encoding.Unicode : Encoding.GetEncoding(28591);
            string text = enc.GetString(raw);
            // Compare the character itself: StartsWith ignores this invisible mark and says yes to every file.
            if (text.Length > 0 && text[0] == '\uFEFF') { bom = "\uFEFF"; text = text.Substring(1); }
            lines = text.Split('\n').ToList();
        }

        static string Header(string line)
        {
            string l = line.Trim();
            return l.StartsWith("[", StringComparison.Ordinal) && l.EndsWith("]", StringComparison.Ordinal) ? l.Substring(1, l.Length - 2) : null;
        }

        int Find(string section, string key)
        {
            bool inside = false;
            for (int i = 0; i < lines.Count; i++)
            {
                string head = Header(lines[i]);
                if (head != null) inside = string.Equals(head, section, StringComparison.OrdinalIgnoreCase);
                else if (inside && lines[i].Trim().StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        int FindSection(string section)
        {
            return lines.FindIndex(l => string.Equals(Header(l), section, StringComparison.OrdinalIgnoreCase));
        }

        public bool HasSection(string section) { return FindSection(section) >= 0; }

        void InsertAfter(int i, string text)
        {
            string end = lines[0].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
            if (i == lines.Count - 1) { lines[i] += end; lines.Add(text); }    // the file didn't end with a new line, and still won't
            else lines.Insert(i + 1, text + end);
        }

        /// <summary>
        /// Adds a line that isn't there yet. A missing section goes to the end of the file,
        /// because Unreal's own first line (;METADATA=...) has to stay first.
        /// </summary>
        public void Add(string section, string key, string value)
        {
            if (!HasSection(section)) InsertAfter(lines[lines.Count - 1] == "" ? lines.Count - 2 : lines.Count - 1, "[" + section + "]");
            InsertAfter(FindSection(section), key + "=" + value);
        }

        /// <summary>The opposite of Add. The section only goes when nothing else is in it.</summary>
        public void Remove(string section, string key, bool sectionToo)
        {
            int i = Find(section, key);
            if (i >= 0) lines.RemoveAt(i);
            int at = FindSection(section);
            if (sectionToo && at >= 0)
            {
                int next = at + 1;
                while (next < lines.Count && lines[next].Trim() == "") next++;
                if (next == lines.Count || Header(lines[next]) != null) lines.RemoveAt(at);
            }
            if (lines.Count == 0) lines.Add("");
            lines[lines.Count - 1] = lines[lines.Count - 1].TrimEnd('\r');
        }

        public string Get(string section, string key)
        {
            int i = Find(section, key);
            return i < 0 ? null : lines[i].Substring(lines[i].IndexOf('=') + 1).TrimEnd('\r');
        }

        public void Set(string section, string key, string value)
        {
            int i = Find(section, key);
            if (i < 0) return;
            string end = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
            lines[i] = lines[i].Substring(0, lines[i].IndexOf('=') + 1) + value + end;
        }

        public void Save()
        {
            FileAttributes a = File.GetAttributes(path);
            bool locked = (a & FileAttributes.ReadOnly) != 0;
            if (locked) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
            File.WriteAllBytes(path, enc.GetBytes(bom + string.Join("\n", lines)));
            if (locked) File.SetAttributes(path, a);
        }
    }

    public sealed class FortniteTweak : Tweak
    {
        /// <summary>The values this tweak wants, given the file as it is now.</summary>
        public Func<Ini, List<IniEdit>> Wanted;
        public Func<string> Blocker;

        public FortniteTweak() { Group = Groups.Fortnite; }

        List<IniEdit> Pending(Ini ini)
        {
            // Only values Fortnite already wrote are changed, unless a tweak says otherwise.
            return Wanted(ini).Where(e =>
            {
                string now = ini.Get(e.Section, e.Key);
                return now == null ? e.Add : !string.Equals(now, e.Value, StringComparison.OrdinalIgnoreCase);
            }).ToList();
        }

        public override string WhyNot()
        {
            if (!File.Exists(Places.FortniteConfig)) return Fortnite.NotStartedYet;
            if (Blocker != null && Blocker() != null) return Blocker();
            // Some versions of the game don't write every setting. Nothing to change means nothing to offer.
            Ini ini = new Ini(Places.FortniteConfig);
            return Wanted(ini).Any(e => e.Add || ini.Get(e.Section, e.Key) != null) ? null : "Not in this Fortnite version";
        }

        const string Missing = "<missing>", MissingSection = "<missing section>";

        public override bool IsOn() { return Pending(new Ini(Places.FortniteConfig)).Count == 0; }

        public override void Apply(Backup b)
        {
            Fortnite.MustBeClosed();
            Ini ini = new Ini(Places.FortniteConfig);
            List<IniEdit> edits = Pending(ini);
            foreach (IniEdit e in edits) b.Remember(Id, e.Section + "|" + e.Key, ini.Get(e.Section, e.Key) ?? (ini.HasSection(e.Section) ? Missing : MissingSection));
            if (edits.Count > 0) InGame.Remember(this, b);
            b.Save();
            string copy = Path.Combine(Places.DataDir, "GameUserSettings.original.ini");
            if (!File.Exists(copy)) File.Copy(Places.FortniteConfig, copy);
            foreach (IniEdit e in edits)
                if (ini.Get(e.Section, e.Key) == null) ini.Add(e.Section, e.Key, e.Value);
                else ini.Set(e.Section, e.Key, e.Value);
            ini.Save();
        }

        public override void Undo(Backup b)
        {
            Fortnite.MustBeClosed();
            if (File.Exists(Places.FortniteConfig))
            {
                Ini ini = new Ini(Places.FortniteConfig);
                foreach (string item in Fortnite.AllKeys)
                {
                    string saved;
                    if (!b.TryGet(Id, item, out saved)) continue;
                    int cut = item.IndexOf('|');
                    string section = item.Substring(0, cut), key = item.Substring(cut + 1);
                    if (saved == Missing || saved == MissingSection) ini.Remove(section, key, saved == MissingSection);
                    else if (ini.Get(section, key) == null) ini.Add(section, key, saved);   // the game took the line out in the meantime
                    else ini.Set(section, key, saved);
                }
                ini.Save();
            }
            b.Forget(Id);
        }
    }

    public static class Fortnite
    {
        const string Main = "/Script/FortniteGame.FortGameUserSettings";
        const string Scale = "ScalabilityGroups";
        const string Render = "D3DRHIPreference";
        const string Fast = "PerformanceMode";
        public const string NotStartedYet = "Open Fortnite once first";

        public static readonly string[] AllKeys =
        {
            Render + "|PreferredFeatureLevel", Fast + "|MeshQuality",
            Main + "|FullscreenMode", Main + "|LastConfirmedFullscreenMode", Main + "|PreferredFullscreenMode",
            Main + "|ResolutionSizeX", Main + "|ResolutionSizeY",
            Main + "|LastUserConfirmedResolutionSizeX", Main + "|LastUserConfirmedResolutionSizeY",
            Main + "|bUseVSync", Main + "|LatencyTweak2",
            Main + "|bMotionBlur", Main + "|bShowGrass", Main + "|bUseNanite",
            Main + "|bEnableDLSSFrameGeneration", Main + "|FrameRateLimit", Main + "|bShowFPS",
            Main + "|bUseDynamicResolution", Main + "|bUseHDRDisplayOutput",
            Scale + "|sg.ViewDistanceQuality", Scale + "|sg.TextureQuality",
            Scale + "|sg.ShadowQuality", Scale + "|sg.GlobalIlluminationQuality", Scale + "|sg.ReflectionQuality",
            Scale + "|sg.PostProcessQuality", Scale + "|sg.EffectsQuality", Scale + "|sg.AntiAliasingQuality",
            Scale + "|sg.FoliageQuality", Scale + "|sg.ShadingQuality", Scale + "|sg.LandscapeQuality", Scale + "|sg.ResolutionQuality",
            Main + "|PotentiallyUpscaledResolutionQuality", Main + "|NeverUpscaledResolutionQuality"
        };

        public static List<IniEdit> Fullscreen(Ini ini)
        {
            List<IniEdit> e = new List<IniEdit>();
            e.Add(WindowMode());
            e.Add(new IniEdit(Main, "LastConfirmedFullscreenMode", "0"));
            e.Add(new IniEdit(Main, "PreferredFullscreenMode", "0"));
            // Only fix the resolution when the game was in a window. A stretched
            // fullscreen resolution is a choice, so it stays.
            if (ini.Get(Main, "FullscreenMode") == "2")
            {
                DisplayMode m = Native.CurrentMode();
                if (m.Width > 0 && m.Height > 0)
                {
                    e.Add(new IniEdit(Main, "ResolutionSizeX", m.Width.ToString()));
                    e.Add(new IniEdit(Main, "ResolutionSizeY", m.Height.ToString()));
                    e.Add(new IniEdit(Main, "LastUserConfirmedResolutionSizeX", m.Width.ToString()));
                    e.Add(new IniEdit(Main, "LastUserConfirmedResolutionSizeY", m.Height.ToString()));
                }
            }
            e.Add(new IniEdit(Main, "bUseVSync", "False"));
            return e;
        }

        /// <summary>
        /// 0 = fullscreen, 1 = windowed fullscreen, 2 = windowed. Fortnite takes the whole line out when it is
        /// on windowed fullscreen, so without adding it the game would never go fullscreen again.
        /// </summary>
        static IniEdit WindowMode() { return new IniEdit(Main, "FullscreenMode", "0") { Add = true }; }

        /// <summary>Fullscreen at a size like "1440x1080".</summary>
        public static List<IniEdit> Resolution(string size)
        {
            string[] s = size.Split('x');
            return new List<IniEdit>
            {
                WindowMode(), new IniEdit(Main, "LastConfirmedFullscreenMode", "0"), new IniEdit(Main, "PreferredFullscreenMode", "0"),
                new IniEdit(Main, "ResolutionSizeX", s[0]), new IniEdit(Main, "ResolutionSizeY", s[1]),
                new IniEdit(Main, "LastUserConfirmedResolutionSizeX", s[0]), new IniEdit(Main, "LastUserConfirmedResolutionSizeY", s[1])
            };
        }

        /// <summary>es31 is what the game writes when you pick Performance as Rendering Mode.</summary>
        public static List<IniEdit> Performance(Ini ini)
        {
            return new List<IniEdit> { new IniEdit(Render, "PreferredFeatureLevel", "es31") { Add = true } };
        }

        /// <summary>Meshes on Low gives builds their simple shapes. The game only uses it in Performance mode.</summary>
        public static List<IniEdit> PotatoBuilds(Ini ini)
        {
            List<IniEdit> e = Performance(ini);
            e.Add(new IniEdit(Fast, "MeshQuality", "0") { Add = true });
            return e;
        }

        /// <summary>A tweak that sets fixed values, written as "Key=Value". Keys with a dot are quality levels.</summary>
        public static Func<Ini, List<IniEdit>> Set(params string[] values)
        {
            return ini => values.Select(v => v.Split('=')).Select(v =>
                new IniEdit(v[0].StartsWith("sg.", StringComparison.Ordinal) ? Scale : Main, v[0], v[1])).ToList();
        }

        public static void MustBeClosed()
        {
            if (InGame.Open()) throw new InvalidOperationException("Close Fortnite first, then try again.");
        }

        /// <summary>What the Epic Games Launcher's own install list says about Fortnite, or null.</summary>
        public static string Manifest()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                                      @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "*.item").Select(File.ReadAllText)
                .FirstOrDefault(t => Regex.IsMatch(t, "\"AppName\"\\s*:\\s*\"Fortnite\"") && Exe(t) != null);
        }

        static string Exe(string manifest)
        {
            Match m = Regex.Match(manifest, "\"InstallLocation\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return null;
            string exe = Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\").Replace("/", "\\"),
                                      @"FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe");
            return File.Exists(exe) ? exe : null;
        }

        public static string FindExe()
        {
            string manifest = Manifest();
            return manifest == null ? null : Exe(manifest);
        }

        public static string RenderingMode()
        {
            if (!File.Exists(Places.FortniteConfig)) return null;
            return new Ini(Places.FortniteConfig).Get(Render, "PreferredFeatureLevel");
        }
    }

    // ------------------------------------------------------------------ Windows calls

    public struct DisplayMode { public int Width, Height, Hz; }

    public static class Native
    {
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] public static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr sub, IntPtr setting, IntPtr buffer, ref uint size);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        public static Guid ActivePlan()
        {
            IntPtr p;
            if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) throw new InvalidOperationException("Couldn't read the power plan.");
            Guid g = (Guid)Marshal.PtrToStructure(p, typeof(Guid));
            LocalFree(p);
            return g;
        }

        public static void SetPlan(Guid g)
        {
            if (PowerSetActiveScheme(IntPtr.Zero, ref g) != 0) throw new InvalidOperationException("Windows didn't accept the power plan.");
        }

        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);

        public static bool TryReadPlanValue(Guid plan, Guid sub, Guid setting, out uint value)
        {
            return PowerReadACValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, out value) == 0;
        }

        public static void WritePlanValue(Guid plan, Guid sub, Guid setting, uint value)
        {
            if (PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref sub, ref setting, value) != 0)
                throw new InvalidOperationException("Windows didn't accept the power setting.");
            Guid active = ActivePlan();
            PowerSetActiveScheme(IntPtr.Zero, ref active);      // makes a changed value count right away
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte Ac, BatteryFlag, Percent, Saver; public int Life, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);
        public static bool HasBattery()
        {
            PowerStatus s;
            return GetSystemPowerStatus(out s) && s.BatteryFlag != 255 && (s.BatteryFlag & 128) == 0;
        }

        [StructLayout(LayoutKind.Sequential)] struct Sticky { public int Size, Flags; }
        [StructLayout(LayoutKind.Sequential)] struct FilterKeys { public int Size, Flags, Wait, Delay, Repeat, Bounce; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, int[] data, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref Sticky data, uint flags);

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref FilterKeys data, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr window, uint msg, IntPtr w, string l, uint flags, uint ms, out IntPtr result);

        static int ReadInt(string path, string name, int fallback)
        {
            int n;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(path))
                return k != null && int.TryParse(k.GetValue(name) as string, out n) ? n : fallback;
        }

        // Windows reads these at sign-in; the calls below make the change count right away.
        public static void ReloadMouse()
        {
            const string p = @"Control Panel\Mouse";
            int[] v = { ReadInt(p, "MouseThreshold1", 6), ReadInt(p, "MouseThreshold2", 10), ReadInt(p, "MouseSpeed", 1) };
            SystemParametersInfo(0x0004, 0, v, 2);
        }

        public static void ReloadStickyKeys()
        {
            Sticky s = new Sticky { Size = 8, Flags = ReadInt(@"Control Panel\Accessibility\StickyKeys", "Flags", 510) };
            SystemParametersInfo(0x003B, 8, ref s, 2);
        }

        public static void ReloadFilterKeys()
        {
            FilterKeys f = new FilterKeys { Size = 24 };
            if (SystemParametersInfo(0x0032, 24, ref f, 0))
            {
                f.Flags = ReadInt(@"Control Panel\Accessibility\Keyboard Response", "Flags", 126);
                SystemParametersInfo(0x0033, 24, ref f, 2);
            }
            Sticky t = new Sticky { Size = 8, Flags = ReadInt(@"Control Panel\Accessibility\ToggleKeys", "Flags", 62) };
            SystemParametersInfo(0x0035, 8, ref t, 2);
        }

        public static void ReloadAnimations()
        {
            Sticky a = new Sticky { Size = 8, Flags = ReadInt(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", 1) };
            SystemParametersInfo(0x0049, 8, ref a, 2);
        }

        public static void ReloadMenus()
        {
            SystemParametersInfo(0x006B, (uint)ReadInt(@"Control Panel\Desktop", "MenuShowDelay", 400), null, 2);
        }

        public static void ReloadKeyRepeat()
        {
            SystemParametersInfo(0x0017, (uint)ReadInt(@"Control Panel\Keyboard", "KeyboardDelay", 1), null, 2);
            SystemParametersInfo(0x000B, (uint)ReadInt(@"Control Panel\Keyboard", "KeyboardSpeed", 31), null, 2);
        }

        /// <summary>Tells Windows that a look setting changed, so nobody has to sign out.</summary>
        public static void ReloadColors()
        {
            IntPtr r;
            SendMessageTimeoutW(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 500, out r);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public ushort SpecVersion, DriverVersion, Size, DriverExtra;
            public uint Fields;
            public int PosX, PosY;
            public uint Orientation, FixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
            public ushort LogPixels;
            public uint BitsPerPel, Width, Height, Flags, Frequency;
            public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string device, ref DevMode dm, IntPtr window, uint flags, IntPtr data);

        static bool ReadMode(int index, out DisplayMode m)
        {
            DevMode d = new DevMode();
            d.Size = (ushort)Marshal.SizeOf(typeof(DevMode));
            bool ok = EnumDisplaySettingsW(null, index, ref d);
            m = new DisplayMode { Width = (int)d.Width, Height = (int)d.Height, Hz = (int)d.Frequency };
            return ok;
        }

        public static DisplayMode CurrentMode() { DisplayMode m; ReadMode(-1, out m); return m; }

        /// <summary>Resolutions of the main monitor that Fortnite can stretch.</summary>
        public static List<DisplayMode> StretchedModes()
        {
            List<DisplayMode> all = new List<DisplayMode>();
            DisplayMode m;
            for (int i = 0; ReadMode(i, out m); i++) all.Add(m);
            return Narrow(all, CurrentMode());
        }

        /// <summary>
        /// Up to six sizes that are narrower than the monitor, not much lower, and as fast as it is now.
        /// Only sizes the monitor offers: with any other the game picks its own.
        /// </summary>
        public static List<DisplayMode> Narrow(List<DisplayMode> all, DisplayMode now)
        {
            if (all.Count == 0 || now.Height == 0) return new List<DisplayMode>();
            Func<DisplayMode, double> shape = m => (double)m.Width / m.Height;
            DisplayMode full = all.OrderByDescending(m => (long)m.Width * m.Height).First();
            double wide = shape(full);
            // The biggest size can be a made-up one from the driver (DSR). The desktop's own height counts,
            // unless the desktop is stretched itself.
            int height = Math.Abs(shape(now) - wide) < 0.05 ? now.Height : full.Height;
            List<DisplayMode> fits = all.Where(m => m.Hz >= now.Hz - 2 && m.Width >= 1024 && m.Height <= height && shape(m) >= 1 && shape(m) < wide - 0.1)
                .GroupBy(m => m.Width + "x" + m.Height).Select(g => g.OrderByDescending(m => m.Hz).First()).ToList();
            List<DisplayMode> tall = fits.Where(m => m.Height * 4 >= height * 3).ToList();
            if (tall.Count == 0) tall = fits.Where(m => m.Height >= 1080).ToList();     // 4K monitors
            return tall.OrderByDescending(m => m.Width * m.Height).Take(6).OrderBy(m => m.Width).ThenBy(m => m.Height).ToList();
        }

        /// <summary>The one most people mean: closest to 4:3 and as high as possible, like 1440x1080. Null without any.</summary>
        public static string UsualStretch(List<DisplayMode> modes)
        {
            return modes.OrderBy(m => Math.Round(Math.Abs((double)m.Width / m.Height - 4 / 3.0), 2)).ThenByDescending(m => m.Height).Select(m => m.Width + "x" + m.Height).FirstOrDefault();
        }

        /// <summary>Highest refresh rate the main monitor offers at the resolution it uses now.</summary>
        public static int BestHz()
        {
            DisplayMode now = CurrentMode(), m;
            int best = now.Hz;
            for (int i = 0; ReadMode(i, out m); i++)
                if (m.Width == now.Width && m.Height == now.Height && m.Hz > best) best = m.Hz;
            return best;
        }

        /// <summary>Changes only the refresh rate of the main monitor. Windows checks first if the monitor can do it.</summary>
        public static void SetHz(int hz)
        {
            DevMode d = new DevMode();
            d.Size = (ushort)Marshal.SizeOf(typeof(DevMode));
            const uint testOnly = 2, keep = 1, sizeAndHz = 0x80000 | 0x100000 | 0x400000;
            if (!EnumDisplaySettingsW(null, -1, ref d)) throw new InvalidOperationException("Couldn't read the monitor settings.");
            d.Frequency = (uint)hz;
            d.Fields = sizeAndHz;
            if (ChangeDisplaySettingsExW(null, ref d, IntPtr.Zero, testOnly, IntPtr.Zero) != 0 ||
                ChangeDisplaySettingsExW(null, ref d, IntPtr.Zero, keep, IntPtr.Zero) != 0)
                throw new InvalidOperationException("Your monitor didn't accept " + hz + " Hz.");
        }

        [DllImport("kernel32.dll")] static extern bool GetFirmwareType(out int type);
        /// <summary>Only newer (UEFI) PCs can restart straight into the BIOS.</summary>
        public static bool HasUefi() { int t; return GetFirmwareType(out t) && t == 2; }

        public static int WindowsBuild()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                int n;
                return k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out n) ? n : 0;
            }
        }
    }
}

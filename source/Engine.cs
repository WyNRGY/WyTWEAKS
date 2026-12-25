// WyTWEAKS by wynrgy
// Every change the app can make is in this file. It only touches the current
// user's own settings (HKEY_CURRENT_USER, the active power plan and Fortnite's
// settings file), so it never needs administrator rights. It never goes online.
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
        public static string FortniteConfig = Path.Combine(Local, @"FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini");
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

        public bool TryGet(string id, string item, out string value)
        {
            value = null;
            return map.ContainsKey(id) && map[id].TryGetValue(item, out value);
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

    public abstract class Tweak
    {
        public string Id;
        public string Title;
        public string Detail;

        public virtual bool Recommended { get { return true; } }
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
                    k.SetValue(e.Name, next, next is int ? RegistryValueKind.DWord : RegistryValueKind.String);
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
                    else if (saved.StartsWith("dword:")) k.SetValue(e.Name, int.Parse(saved.Substring(6)), RegistryValueKind.DWord);
                    else if (saved.StartsWith("sz:")) k.SetValue(e.Name, saved.Substring(3), RegistryValueKind.String);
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

        static string Encode(RegEdit e)
        {
            object v = Read(e);
            if (v == null) return "absent";
            if (v is int) return "dword:" + (int)v;
            if (v is string) return "sz:" + (string)v;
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
            Title = "High performance power plan";
            Detail = "Keeps the CPU from slowing down between fights. Uses more power, so skip it on a laptop battery.";
        }

        public override bool Recommended { get { return !Native.HasBattery(); } }
        public override string WhyNot()
        {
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

    // ------------------------------------------------------------------ Fortnite

    public sealed class IniEdit
    {
        public string Section, Key, Value;
        public IniEdit(string s, string k, string v) { Section = s; Key = k; Value = v; }
    }

    /// <summary>Edits single values in an ini file and leaves every other byte as it was.</summary>
    public sealed class Ini
    {
        readonly string path;
        readonly Encoding enc;
        readonly string[] lines;

        public Ini(string path)
        {
            this.path = path;
            byte[] raw = File.ReadAllBytes(path);
            bool utf16 = raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE;
            // Latin-1 maps every byte to one character and back, so nothing gets lost.
            enc = utf16 ? Encoding.Unicode : Encoding.GetEncoding(28591);
            lines = enc.GetString(raw).Split('\n');
        }

        int Find(string section, string key)
        {
            bool inside = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.StartsWith("[") && l.EndsWith("]"))
                    inside = string.Equals(l.Substring(1, l.Length - 2), section, StringComparison.OrdinalIgnoreCase);
                else if (inside && l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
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
            string end = lines[i].EndsWith("\r") ? "\r" : "";
            lines[i] = lines[i].Substring(0, lines[i].IndexOf('=') + 1) + value + end;
        }

        public void Save()
        {
            FileAttributes a = File.GetAttributes(path);
            bool locked = (a & FileAttributes.ReadOnly) != 0;
            if (locked) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
            File.WriteAllBytes(path, enc.GetBytes(string.Join("\n", lines)));
            if (locked) File.SetAttributes(path, a);
        }
    }

    public sealed class FortniteTweak : Tweak
    {
        /// <summary>The values this tweak wants, given the file as it is now.</summary>
        public Func<Ini, List<IniEdit>> Wanted;

        List<IniEdit> Pending(Ini ini)
        {
            // Only values Fortnite already wrote are changed; nothing is added to the file.
            return Wanted(ini).Where(e =>
            {
                string now = ini.Get(e.Section, e.Key);
                return now != null && !string.Equals(now, e.Value, StringComparison.OrdinalIgnoreCase);
            }).ToList();
        }

        public override string WhyNot()
        {
            return File.Exists(Places.FortniteConfig) ? null : "Open Fortnite once first";
        }

        public override bool IsOn() { return Pending(new Ini(Places.FortniteConfig)).Count == 0; }

        public override void Apply(Backup b)
        {
            Fortnite.MustBeClosed();
            Ini ini = new Ini(Places.FortniteConfig);
            List<IniEdit> edits = Pending(ini);
            foreach (IniEdit e in edits) b.Remember(Id, e.Section + "|" + e.Key, ini.Get(e.Section, e.Key));
            b.Save();
            string copy = Path.Combine(Places.DataDir, "GameUserSettings.original.ini");
            if (!File.Exists(copy)) File.Copy(Places.FortniteConfig, copy);
            foreach (IniEdit e in edits) ini.Set(e.Section, e.Key, e.Value);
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
                    ini.Set(item.Substring(0, cut), item.Substring(cut + 1), saved);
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

        public static readonly string[] AllKeys =
        {
            Main + "|FullscreenMode", Main + "|LastConfirmedFullscreenMode", Main + "|PreferredFullscreenMode",
            Main + "|ResolutionSizeX", Main + "|ResolutionSizeY",
            Main + "|LastUserConfirmedResolutionSizeX", Main + "|LastUserConfirmedResolutionSizeY",
            Main + "|bUseVSync", Main + "|LatencyTweak2",
            Main + "|bMotionBlur", Main + "|bShowGrass", Main + "|bUseNanite",
            Scale + "|sg.ShadowQuality", Scale + "|sg.GlobalIlluminationQuality", Scale + "|sg.ReflectionQuality",
            Scale + "|sg.PostProcessQuality", Scale + "|sg.EffectsQuality", Scale + "|sg.AntiAliasingQuality"
        };

        public static List<IniEdit> Fullscreen(Ini ini)
        {
            List<IniEdit> e = new List<IniEdit>();
            // 0 = fullscreen, 1 = windowed fullscreen, 2 = windowed
            e.Add(new IniEdit(Main, "FullscreenMode", "0"));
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
            // NVIDIA Reflex: switch it on if it is off, keep "On + Boost" if that was picked.
            if (ini.Get(Main, "LatencyTweak2") == "0") e.Add(new IniEdit(Main, "LatencyTweak2", "1"));
            return e;
        }

        public static List<IniEdit> LowGraphics(Ini ini)
        {
            List<IniEdit> e = new List<IniEdit>();
            foreach (string k in new[] { "bMotionBlur", "bShowGrass", "bUseNanite" }) e.Add(new IniEdit(Main, k, "False"));
            foreach (string k in new[] { "sg.ShadowQuality", "sg.GlobalIlluminationQuality", "sg.ReflectionQuality",
                                         "sg.PostProcessQuality", "sg.EffectsQuality", "sg.AntiAliasingQuality" })
                e.Add(new IniEdit(Scale, k, "0"));
            return e;
        }

        public static void MustBeClosed()
        {
            if (Process.GetProcesses().Any(p => p.ProcessName.StartsWith("FortniteClient", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Close Fortnite first, then try again.");
        }

        /// <summary>Finds the game through the Epic Games Launcher's own install list.</summary>
        public static string FindExe()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                                      @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return null;
            foreach (string f in Directory.GetFiles(dir, "*.item"))
            {
                string t = File.ReadAllText(f);
                if (!Regex.IsMatch(t, "\"AppName\"\\s*:\\s*\"Fortnite\"")) continue;
                Match m = Regex.Match(t, "\"InstallLocation\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (!m.Success) continue;
                string exe = Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\").Replace("/", "\\"),
                                          @"FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }

        public static string RenderingMode()
        {
            if (!File.Exists(Places.FortniteConfig)) return null;
            return new Ini(Places.FortniteConfig).Get("D3DRHIPreference", "PreferredFeatureLevel");
        }
    }

    // ------------------------------------------------------------------ the list

    public static class Tweaks
    {
        public static List<Tweak> All()
        {
            List<Tweak> all = new List<Tweak>();

            all.Add(new FortniteTweak
            {
                Id = "fn-fullscreen",
                Title = "Fortnite in real fullscreen",
                Detail = "Fullscreen, VSync off, NVIDIA Reflex on. Lowest input delay. A stretched resolution is kept.",
                Wanted = Fortnite.Fullscreen
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-low",
                Title = "Fortnite low graphics",
                Detail = "Shadows, effects, post processing, grass and motion blur off. View distance, textures and 3D resolution stay as you set them.",
                Wanted = Fortnite.LowGraphics
            });
            all.Add(new PowerPlanTweak());

            RegistryTweak mode = new RegistryTweak
            {
                Id = "gamemode",
                Title = "Windows Game Mode",
                Detail = "Holds back Windows Update and background work while a game is open."
            };
            mode.Edits.Add(new RegEdit
            {
                Path = @"Software\Microsoft\GameBar", Name = "AutoGameModeEnabled",
                Next = o => 1,
                Ok = o => o == null || Equals(o, 1)      // Windows has it on unless it was switched off
            });
            all.Add(mode);

            RegistryTweak rec = new RegistryTweak
            {
                Id = "bgrecord",
                Title = "Stop background recording",
                Detail = "Xbox Game Bar stops recording all the time. You can still start a recording yourself."
            };
            rec.Edits.Add(new RegEdit
            {
                Path = @"Software\Microsoft\Windows\CurrentVersion\GameDVR", Name = "HistoricalCaptureEnabled",
                Next = o => 0,
                Ok = o => o == null || Equals(o, 0)      // off unless it was switched on
            });
            all.Add(rec);

            RegistryTweak sticky = new RegistryTweak
            {
                Id = "sticky",
                Title = "No Sticky Keys popup",
                Detail = "Tapping Shift five times no longer throws you out of the game.",
                AfterChange = Native.ReloadStickyKeys
            };
            sticky.Edits.Add(new RegEdit
            {
                Path = @"Control Panel\Accessibility\StickyKeys", Name = "Flags",
                Next = o => (StickyFlags(o) & ~4).ToString(),   // 4 = the Shift x5 shortcut
                Ok = o => (StickyFlags(o) & 4) == 0
            });
            all.Add(sticky);

            RegistryTweak mouse = new RegistryTweak
            {
                Id = "mouse",
                Title = "Mouse acceleration off",
                Detail = "The same hand movement always moves the same distance. Your desktop mouse will feel a bit different.",
                AfterChange = Native.ReloadMouse
            };
            foreach (string n in new[] { "MouseSpeed", "MouseThreshold1", "MouseThreshold2" })
                mouse.Edits.Add(new RegEdit
                {
                    Path = @"Control Panel\Mouse", Name = n,
                    Next = o => "0",
                    Ok = o => Equals(o, "0")
                });
            all.Add(mouse);

            RegistryTweak windowed = new RegistryTweak
            {
                Id = "windowed",
                Title = "Faster windowed games",
                Detail = "Windows 11's own option that cuts delay in older games running in a window or borderless.",
                Blocker = () => Native.WindowsBuild() >= 22000 ? null : "Needs Windows 11"
            };
            windowed.Edits.Add(new RegEdit
            {
                Path = GpuPrefs, Name = "DirectXUserGlobalSettings",
                Next = o => WithPair(o as string, "SwapEffectUpgradeEnable", "1"),
                Ok = o => GetPair(o as string, "SwapEffectUpgradeEnable") == "1"
            });
            all.Add(windowed);

            string exe = Fortnite.FindExe();
            if (exe != null && Checkup.GpuCount() > 1)
            {
                RegistryTweak gpu = new RegistryTweak
                {
                    Id = "gpu",
                    Title = "Fortnite on the fast graphics card",
                    Detail = "This PC has two graphics chips. Makes sure Fortnite gets the strong one."
                };
                gpu.Edits.Add(new RegEdit
                {
                    Path = GpuPrefs, Name = exe,
                    Next = o => WithPair(o as string, "GpuPreference", "2"),
                    Ok = o => GetPair(o as string, "GpuPreference") == "2"
                });
                all.Add(gpu);
            }
            return all;
        }

        const string GpuPrefs = @"Software\Microsoft\DirectX\UserGpuPreferences";

        static int StickyFlags(object o)
        {
            int n;
            return int.TryParse(o as string, out n) ? n : 510;   // 510 is the Windows default
        }

        // These values are lists like "A=1;B=0;". Change one entry and keep the rest.
        public static string GetPair(string list, string key)
        {
            foreach (string p in (list ?? "").Split(';'))
                if (p.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return p.Substring(key.Length + 1);
            return null;
        }

        public static string WithPair(string list, string key, string value)
        {
            List<string> parts = (list ?? "").Split(';').Where(p => p.Length > 0).ToList();
            int i = parts.FindIndex(p => p.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
            if (i >= 0) parts[i] = key + "=" + value; else parts.Add(key + "=" + value);
            return string.Join(";", parts) + ";";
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

        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte Ac, BatteryFlag, Percent, Saver; public int Life, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);
        public static bool HasBattery()
        {
            PowerStatus s;
            return GetSystemPowerStatus(out s) && s.BatteryFlag != 255 && (s.BatteryFlag & 128) == 0;
        }

        [StructLayout(LayoutKind.Sequential)] struct Sticky { public int Size, Flags; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, int[] data, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref Sticky data, uint flags);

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

        static bool ReadMode(int index, out DisplayMode m)
        {
            DevMode d = new DevMode();
            d.Size = (ushort)Marshal.SizeOf(typeof(DevMode));
            bool ok = EnumDisplaySettingsW(null, index, ref d);
            m = new DisplayMode { Width = (int)d.Width, Height = (int)d.Height, Hz = (int)d.Frequency };
            return ok;
        }

        public static DisplayMode CurrentMode() { DisplayMode m; ReadMode(-1, out m); return m; }

        /// <summary>Highest refresh rate the main monitor offers at the resolution it uses now.</summary>
        public static int BestHz()
        {
            DisplayMode now = CurrentMode(), m;
            int best = now.Hz;
            for (int i = 0; ReadMode(i, out m); i++)
                if (m.Width == now.Width && m.Height == now.Height && m.Hz > best) best = m.Hz;
            return best;
        }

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

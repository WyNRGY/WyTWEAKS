// The parts of the PC that are not the user's own settings: the monitor, NVIDIA's driver,
// settings for the whole PC, and the BIOS. This is also the only file with code that runs
// as administrator (class Admin). What it may change is the list in SystemSettings.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WyTweaks
{
    /// <summary>What the tweaks read and write. The tests put a pretend PC here.</summary>
    public static class Machine
    {
        public static Func<DisplayMode> Mode = Native.CurrentMode;
        public static Func<int> BestHz = Native.BestHz;
        public static Action<int> SetHz = Native.SetHz;
        /// <summary>One of NVIDIA's settings for Fortnite. Null without an NVIDIA driver.</summary>
        public static Func<uint, string> ReadNvidia = Nvidia.Read;
        public static Action<Dictionary<uint, string>> WriteNvidia = Nvidia.Write;
        /// <summary>Megabytes on the NVIDIA card, and how many of them the processor can reach at once. Null when unknown.</summary>
        public static Func<int[]> CardMemory = Nvidia.Memory;
        /// <summary>Resolutions of the main monitor that Fortnite can stretch.</summary>
        public static Func<List<DisplayMode>> Stretched = Native.StretchedModes;
        public static Func<GpuScheduling> Scheduling = GpuScheduling.Read;
        public static Func<string, string> ReadSystem = SystemSettings.Read;
        /// <summary>Gets parts like "gpu=2". Windows asks for permission once for all of them.</summary>
        public static Action<string[]> WriteSystem = parts => Admin.Ask(Admin.Set, string.Join(" ", parts));
        public static Func<string[], string[]> CableSettings = SystemSettings.OfCableCard;
        public static Func<bool> HasUefi = Native.HasUefi;
    }

    /// <summary>A setting that is read and written through a pair of functions, as text.</summary>
    public sealed class CallTweak : Tweak
    {
        public Func<string> Blocker, Read, Want;
        public Func<bool> On;
        public Action<string> Write;

        public override string WhyNot() { return Blocker(); }
        public override bool IsOn() { return On(); }
        public override void Apply(Backup b)
        {
            b.Remember(Id, "value", Read());
            b.Save();
            try { Write(Want()); }
            catch
            {
                // Nothing changed, so there is nothing to undo either.
                string saved;
                if (b.TryGet(Id, "value", out saved) && saved == Read()) b.Forget(Id);
                throw;
            }
        }
        public override void Undo(Backup b)
        {
            string saved;
            if (b.TryGet(Id, "value", out saved)) Write(saved);
            b.Forget(Id);
        }
    }

    /// <summary>Changes one or more of NVIDIA's settings, only for Fortnite.</summary>
    public sealed class NvidiaTweak : Tweak
    {
        public Dictionary<uint, string> Wanted;
        public uint ChoiceFor;      // the setting that gets the chosen value, when there are choices

        Dictionary<uint, string> Now()
        {
            if (Choices == null) return Wanted;
            Dictionary<uint, string> now = new Dictionary<uint, string>(Wanted);
            now[ChoiceFor] = Chosen;
            return now;
        }

        // Version 1.2 only knew the power setting and saved it as "value".
        static string Item(uint id) { return id == Nvidia.PowerMode ? "value" : id.ToString("X8"); }

        public override string WhyNot()
        {
            return Checkup.HasNvidia() && Machine.ReadNvidia(Wanted.Keys.First()) != null ? null : "Needs an NVIDIA card";
        }
        public override bool IsOn() { return Now().All(w => Machine.ReadNvidia(w.Key) == w.Value); }
        public override void Apply(Backup b)
        {
            foreach (uint id in Wanted.Keys) b.Remember(Id, Item(id), Machine.ReadNvidia(id));
            b.Save();
            Machine.WriteNvidia(Now());
        }
        public override void Undo(Backup b)
        {
            Dictionary<uint, string> old = new Dictionary<uint, string>();
            string saved;
            foreach (uint id in Wanted.Keys) if (b.TryGet(Id, Item(id), out saved)) old[id] = saved;
            if (old.Count > 0) Machine.WriteNvidia(old);
            b.Forget(Id);
        }
    }

    // ------------------------------------------------------------------ settings for the whole PC

    /// <summary>
    /// Every setting the administrator part can change, and which values it takes.
    /// Nothing outside this list gets written, whatever the command line says.
    /// </summary>
    public static class SystemSettings
    {
        const string Cards = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}\";
        public const string None = "none";

        // Names that network cards use for sleeping and for collecting packets before they tell Windows.
        public static readonly string[] CardSleep = { "*EEE", "AdvancedEEE", "EEELinkAdvertisement", "EnableGreenEthernet", "PowerSavingMode", "*SelectiveSuspend" };
        public static readonly string[] CardWait = { "*InterruptModeration" };

        sealed class Setting
        {
            public string Path, Name, Values;
            public bool OwnKey;     // the key is only there for this setting, so undo removes it when it's empty
            public bool Card;       // a network card's setting: saved as text, and only changed when it exists
            public bool Text;       // saved as text
            public bool Whole;      // a key of its own, with everything Windows wants for a priority rule
        }

        // Windows' own way to mark a program's packets (policy-based QoS). 46 is the mark that voice calls use.
        const string Qos = @"SOFTWARE\Policies\Microsoft\Windows\QoS";
        const string Mark = "DSCP Value";
        static readonly string[] Rule =
        {
            "Version", "1.0", "Application Name", "FortniteClient-Win64-Shipping.exe", "Protocol", "*", "Local Port", "*", "Local IP", "*", "Local IP Prefix Length", "*",
            "Remote Port", "*", "Remote IP", "*", "Remote IP Prefix Length", "*", "Throttle Rate", "-1"
        };

        static Setting Find(string id)
        {
            switch (id)
            {
                case "gpu": return new Setting { Path = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", Name = "HwSchMode", Values = "0|1|2" };
                case "updates": return new Setting { Path = @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", Name = "DODownloadMode", Values = @"\d{1,3}", OwnKey = true };
                case "reserve": return new Setting { Path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", Name = "SystemResponsiveness", Values = @"\d{1,3}" };
                case "throttle": return new Setting { Path = @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", Name = "PowerThrottlingOff", Values = "0|1", OwnKey = true };
                case "widgets": return new Setting { Path = @"SOFTWARE\Policies\Microsoft\Dsh", Name = "AllowNewsAndInterests", Values = "0|1", OwnKey = true };
                case "edge-boost": return new Setting { Path = @"SOFTWARE\Policies\Microsoft\Edge", Name = "StartupBoostEnabled", Values = "0|1", OwnKey = true };
                case "edge-behind": return new Setting { Path = @"SOFTWARE\Policies\Microsoft\Edge", Name = "BackgroundModeEnabled", Values = "0|1", OwnKey = true };
                case "store-behind": return new Setting { Path = @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", Name = "LetAppsRunInBackground", Values = "0|1|2", OwnKey = true };
                case "diagnostics": return new Setting { Path = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", Name = "AllowTelemetry", Values = "0|1|2|3" };
                case "faststart": return new Setting { Path = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", Name = "HiberbootEnabled", Values = "0|1" };
                case "first": return new Setting { Path = Qos + @"\WyTWEAKS Fortnite", Name = Mark, Values = "46", Text = true, Whole = true };
                // Without this, Windows only follows the rule on company networks.
                case "first-anywhere": return new Setting { Path = @"SYSTEM\CurrentControlSet\Services\Tcpip\QoS", Name = "Do not use NLA", Values = "0|1", Text = true, OwnKey = true };
            }
            Match card = Regex.Match(id, @"^card-(\d{4})-([*A-Za-z]+)\z");
            if (!card.Success || !CardSleep.Concat(CardWait).Contains(card.Groups[2].Value)) return null;
            return new Setting { Path = Cards + card.Groups[1].Value, Name = card.Groups[2].Value, Values = @"\d{1,3}", Card = true };
        }

        /// <summary>The value as text, or "none" when Windows has no value there.</summary>
        public static string Read(string id)
        {
            Setting s = Find(id);
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(s.Path))
            {
                object v = k == null ? null : k.GetValue(s.Name);
                if (k != null && s.Whole)
                    for (int i = 0; i < Rule.Length; i += 2) if (k.GetValue(Rule[i]) as string != Rule[i + 1]) return "changed";
                return v == null ? None : v is int ? ((uint)(int)v).ToString() : v.ToString();
            }
        }

        /// <summary>Is this a setting from the list, with a value it takes? Written as "gpu=2".</summary>
        public static bool Known(string part)
        {
            int cut = part.LastIndexOf('=');
            Setting s = cut < 0 ? null : Find(part.Substring(0, cut));
            return s != null && Regex.IsMatch(part.Substring(cut + 1), "^(" + s.Values + (s.Card ? "" : "|" + None) + @")\z", RegexOptions.CultureInvariant);
        }

        /// <summary>Only works in the administrator part.</summary>
        public static void Write(string part)
        {
            int cut = part.LastIndexOf('=');
            string value = part.Substring(cut + 1);
            Setting s = Find(part.Substring(0, cut));
            if (s.Card)
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(s.Path, true))
                    if (k != null && k.GetValue(s.Name) is string) k.SetValue(s.Name, value, RegistryValueKind.String);
                return;
            }
            if (value != None)
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(s.Path))
                {
                    if (s.Whole) for (int i = 0; i < Rule.Length; i += 2) k.SetValue(Rule[i], Rule[i + 1], RegistryValueKind.String);
                    if (s.Text) k.SetValue(s.Name, value, RegistryValueKind.String);
                    else k.SetValue(s.Name, int.Parse(value), RegistryValueKind.DWord);
                }
                return;
            }
            if (s.Whole)
            {
                Registry.LocalMachine.DeleteSubKey(s.Path, false);
                bool last;
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Qos)) last = k != null && k.ValueCount == 0 && k.SubKeyCount == 0;
                if (last) Registry.LocalMachine.DeleteSubKey(Qos, false);
                return;
            }
            bool empty = false;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(s.Path, true))
            {
                if (k == null) return;
                k.DeleteValue(s.Name, false);
                empty = k.ValueCount == 0 && k.SubKeyCount == 0;
            }
            if (empty && s.OwnKey) Registry.LocalMachine.DeleteSubKey(s.Path, false);
        }

        /// <summary>Which of these settings the network card with the cable has.</summary>
        public static string[] OfCableCard(string[] names)
        {
            HashSet<string> cables = new HashSet<string>(NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                .Select(n => n.Id), StringComparer.OrdinalIgnoreCase);
            List<string> found = new List<string>();
            using (RegistryKey all = Registry.LocalMachine.OpenSubKey(Cards.TrimEnd('\\')))
            {
                if (all == null) return new string[0];
                foreach (string card in all.GetSubKeyNames().Where(n => Regex.IsMatch(n, @"^\d{4}$")))
                    using (RegistryKey k = all.OpenSubKey(card))
                    {
                        const int real = 4;     // a card you can touch, not one made by a VPN
                        object kind = k.GetValue("Characteristics");
                        if (!cables.Contains(k.GetValue("NetCfgInstanceId") as string ?? "") || !(kind is int) || ((int)kind & real) == 0) continue;
                        found.AddRange(names.Where(n => k.GetValue(n) is string).Select(n => "card-" + card + "-" + n));
                    }
            }
            return found.ToArray();
        }
    }

    /// <summary>A tweak that needs permission. Several of them share one question from Windows.</summary>
    public sealed class SystemTweak : Tweak
    {
        public Func<string> Blocker;
        public Func<bool> On;
        public string[] Settings;
        public string Value;        // for all of them
        public string[] Values;     // or one for each

        public SystemTweak() { Group = Groups.System; Extra = true; }

        string Want(string setting) { return Values == null ? Value : Values[Array.IndexOf(Settings, setting)]; }

        // Version 1.2 saved GPU scheduling as "value".
        static string Item(string setting) { return setting == "gpu" ? "value" : setting; }

        public override string WhyNot()
        {
            if (Settings.Length == 0) return "Not with this network card";
            // A value that isn't on the list couldn't be put back later, so it stays as it is.
            if (Settings.Any(s => !SystemSettings.Known(s + "=" + Machine.ReadSystem(s)))) return "Another app changed this";
            return Blocker == null ? null : Blocker();
        }
        public override bool IsOn() { return On != null ? On() : Settings.All(s => Machine.ReadSystem(s) == Want(s)); }
        public override void Apply(Backup b) { Must(ApplyAll(new List<SystemTweak> { this }, b)); }
        public override void Undo(Backup b) { Must(UndoAll(new List<SystemTweak> { this }, b)); }

        static void Must(List<Outcome> r) { if (r[0].Error != null) throw new InvalidOperationException(r[0].Error); }

        static string Send(IEnumerable<string> parts)
        {
            try { Machine.WriteSystem(parts.ToArray()); return null; }
            catch (Exception e) { return e.Message; }
        }

        public static List<Outcome> ApplyAll(List<SystemTweak> tweaks, Backup b)
        {
            if (tweaks.Count == 0) return new List<Outcome>();
            foreach (SystemTweak t in tweaks)
                foreach (string s in t.Settings) b.Remember(t.Id, Item(s), Machine.ReadSystem(s));
            b.Save();
            string error = Send(tweaks.SelectMany(t => t.Settings.Select(s => s + "=" + t.Want(s))));
            return tweaks.Select(t =>
            {
                Outcome o = new Outcome { Tweak = t, Error = error };
                if (error == null && !t.IsOn()) o.Error = "Windows didn't keep the change.";
                // Nothing changed, so there is nothing to undo either.
                if (o.Error != null && t.Saved(b).All(p => Machine.ReadSystem(p.Key) == p.Value)) b.Forget(t.Id);
                return o;
            }).ToList();
        }

        public static List<Outcome> UndoAll(List<SystemTweak> tweaks, Backup b)
        {
            if (tweaks.Count == 0) return new List<Outcome>();
            string error = Send(tweaks.SelectMany(t => t.Saved(b).Select(p => p.Key + "=" + p.Value)));
            if (error == null) foreach (SystemTweak t in tweaks) b.Forget(t.Id);
            return tweaks.Select(t => new Outcome { Tweak = t, Error = error }).ToList();
        }

        IEnumerable<KeyValuePair<string, string>> Saved(Backup b)
        {
            return b.Items(Id).Select(p => new KeyValuePair<string, string>(p.Key == "value" ? "gpu" : p.Key, p.Value));
        }
    }

    // ------------------------------------------------------------------ with permission

    /// <summary>
    /// The part with administrator rights. Windows asks the person first, then this
    /// same exe runs once more, does what it was asked and closes.
    /// </summary>
    public static class Admin
    {
        public const string Set = "--admin-set", Bios = "--admin-bios";

        /// <summary>The normal side: ask Windows and wait for the answer.</summary>
        public static void Ask(string verb, string value)
        {
            ProcessStartInfo start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, (verb + " " + value).Trim());
            start.UseShellExecute = true;
            start.Verb = "runas";
            try
            {
                using (Process p = Process.Start(start))
                {
                    p.WaitForExit();
                    if (p.ExitCode == 0) return;
                    throw new InvalidOperationException(verb == Bios
                        ? "This PC can't open the BIOS from Windows. Use the key in the guide instead."
                        : "Windows didn't accept the change.");
                }
            }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode == 1223) throw new InvalidOperationException("Windows didn't get your permission, so nothing changed.");
                throw;
            }
        }

        /// <summary>The administrator side. Anything it doesn't know is refused.</summary>
        public static int Do(string[] args)
        {
            try
            {
                if (args.Length > 1 && args[0] == Set)
                {
                    // One wrong part and nothing at all gets written.
                    if (!args.Skip(1).All(SystemSettings.Known)) return 2;
                    foreach (string part in args.Skip(1)) SystemSettings.Write(part);
                    return 0;
                }
                if (args.Length == 1 && args[0] == Bios)
                {
                    // Windows sometimes refuses this the first time and takes it the second time.
                    return Restart() == 0 || Restart() == 0 ? 0 : 1;
                }
                return 2;
            }
            catch (Exception) { return 1; }
        }

        static int Restart()
        {
            // No /f and no waiting time, so apps with unsaved work can still stop it.
            ProcessStartInfo s = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /fw /t 0");
            s.UseShellExecute = false;
            s.CreateNoWindow = true;
            using (Process p = Process.Start(s)) { p.WaitForExit(); return p.ExitCode; }
        }
    }

    // ------------------------------------------------------------------ restart into the BIOS

    /// <summary>Restarts into the BIOS and opens the app again afterwards, to see if the RAM got faster.</summary>
    public static class BiosTrip
    {
        const string Once = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        public const string Back = "--after-bios";
        static string Note { get { return Path.Combine(Places.DataDir, "ram-before.txt"); } }
        static int before = -1;

        /// <param name="ram">True when the trip is for the RAM, so its speed gets compared afterwards.</param>
        public static void Go(Action restart, bool ram)
        {
            Directory.CreateDirectory(Places.DataDir);
            if (ram) File.WriteAllText(Note, Checkup.RamSpeed().ToString());
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Places.RegistryPrefix + Once))
                k.SetValue("WyTWEAKS", "\"" + Assembly.GetExecutingAssembly().Location + "\" " + Back);
            try { restart(); } catch { Cancel(); throw; }
        }

        static void Cancel()
        {
            File.Delete(Note);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Places.RegistryPrefix + Once)) k.DeleteValue("WyTWEAKS", false);
        }

        /// <summary>RAM speed from before the trip, or 0 when there was none. The note is used once.</summary>
        public static int SpeedBefore()
        {
            if (before >= 0) return before;
            before = 0;
            if (File.Exists(Note))
            {
                int.TryParse(File.ReadAllText(Note), out before);
                File.Delete(Note);
            }
            return before;
        }
    }

    // ------------------------------------------------------------------ GPU scheduling

    public sealed class GpuScheduling
    {
        public string Saved;                // what the registry says, or "none"
        public bool Supported, Running;     // what the driver says right now

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Display
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Card;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Opened { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public uint Adapter, LuidLow; public int LuidHigh; public uint Source; }
        [StructLayout(LayoutKind.Sequential)] struct Question { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint index, ref Display d, uint flags);
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromGdiDisplayName(ref Opened o);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Question q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);

        public static GpuScheduling Read()
        {
            GpuScheduling g = new GpuScheduling { Saved = "none" };
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
            {
                object v = k == null ? null : k.GetValue("HwSchMode");
                if (v is int) g.Saved = ((int)v).ToString();
            }
            Display d = new Display { Size = Marshal.SizeOf(typeof(Display)) };
            const uint main = 4;
            for (uint i = 0; EnumDisplayDevicesW(null, i, ref d, 0); i++)
            {
                if ((d.Flags & main) == 0) continue;
                Opened o = new Opened { Name = d.Name };
                if (D3DKMTOpenAdapterFromGdiDisplayName(ref o) != 0) return g;
                IntPtr answer = Marshal.AllocHGlobal(4);
                try
                {
                    Marshal.WriteInt32(answer, 0);
                    Question q = new Question { Adapter = o.Adapter, Type = 70, Data = answer, Size = 4 };   // WDDM 2.7 abilities
                    if (D3DKMTQueryAdapterInfo(ref q) == 0)
                    {
                        int bits = Marshal.ReadInt32(answer);
                        g.Supported = (bits & 1) != 0;
                        g.Running = (bits & 2) != 0;
                    }
                }
                finally { Marshal.FreeHGlobal(answer); D3DKMTCloseAdapter(ref o.Adapter); }
                return g;
            }
            return g;
        }
    }

    // ------------------------------------------------------------------ NVIDIA

    /// <summary>
    /// Settings in NVIDIA's own Fortnite profile, the same ones the NVIDIA App uses.
    /// Numbers and layouts are from NVIDIA's public headers, github.com/NVIDIA/nvapi.
    /// </summary>
    public static class Nvidia
    {
        public const uint PowerMode = 0x1057EB71, FilterQuality = 0x00CE2691, FilterSamples = 0x00E73211, FilterShortcut = 0x0084CD70,
                          TextureBias = 0x00738E8F, TextureBiasAuto = 0x00638E8F, TextureBiasMode = 0x10D48A85, RefreshRate = 0x0064B541;
        const int NotInProfile = -160, NoProfile = -166;
        const int SettingSize = 12320, AppSize = 12296, Text = 4096;
        public const string None = "none";

        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Plain();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Create(out IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int WithSession(IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int FindApp(IntPtr session, byte[] exe, out IntPtr profile, byte[] app);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetSetting(IntPtr session, IntPtr profile, uint id, byte[] setting);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int PutSetting(IntPtr session, IntPtr profile, byte[] setting);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DropSetting(IntPtr session, IntPtr profile, uint id);

        static T Function<T>(uint id) where T : class
        {
            IntPtr p = Query(id);
            if (p == IntPtr.Zero) throw new InvalidOperationException("This NVIDIA driver is too old for that.");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        static void Must(int result)
        {
            if (result == 0) return;
            throw new InvalidOperationException(result == NoProfile ? "NVIDIA's driver has no Fortnite profile." : "NVIDIA's driver said no (" + result + ").");
        }

        static byte[] Struct(int size)
        {
            byte[] b = new byte[size];
            BitConverter.GetBytes(size | 0x10000).CopyTo(b, 0);     // every struct starts with its size and version
            return b;
        }

        static readonly uint[] Used = { PowerMode, FilterQuality, FilterSamples, FilterShortcut, TextureBias, TextureBiasAuto, TextureBiasMode, RefreshRate };
        static Dictionary<uint, string> known;
        static DateTime asked;

        /// <summary>The value set for Fortnite itself, "none" when Fortnite follows the general setting, null without an NVIDIA driver.</summary>
        public static string Read(uint id)
        {
            // Opening the driver's list takes a moment, and the window asks for every setting at once.
            Dictionary<uint, string> all = known;
            if (all == null || (DateTime.UtcNow - asked).TotalSeconds > 2)
            {
                all = new Dictionary<uint, string>();
                try { InProfile((session, profile) => { foreach (uint u in Used) all[u] = Get(session, profile, u); return false; }); }
                catch (DllNotFoundException) { all.Clear(); }
                catch (EntryPointNotFoundException) { all.Clear(); }
                catch (BadImageFormatException) { all.Clear(); }
                known = all;
                asked = DateTime.UtcNow;
            }
            string value;
            return all.TryGetValue(id, out value) ? value : null;
        }

        static string Get(IntPtr session, IntPtr profile, uint id)
        {
            byte[] s = Struct(SettingSize);
            int r = Function<GetSetting>(0x73BF8338)(session, profile, id, s);
            if (r == NotInProfile) return None;
            Must(r);
            // Location 0 means the value sits in this profile. Anything else is inherited.
            return BitConverter.ToInt32(s, 4 + Text + 8) != 0 ? None : BitConverter.ToUInt32(s, 4 + Text + 20 + 4100).ToString();
        }

        public static void Write(Dictionary<uint, string> values)
        {
            known = null;
            InProfile((session, profile) =>
            {
                foreach (KeyValuePair<uint, string> v in values)
                {
                    if (v.Value == None)
                    {
                        int r = Function<DropSetting>(0x53F0381E)(session, profile, v.Key);
                        if (r != NotInProfile) Must(r);
                        continue;
                    }
                    byte[] s = Struct(SettingSize);
                    BitConverter.GetBytes(v.Key).CopyTo(s, 4 + Text);
                    BitConverter.GetBytes(uint.Parse(v.Value)).CopyTo(s, 4 + Text + 20 + 4100);
                    Must(Function<PutSetting>(0x577DD202)(session, profile, s));
                }
                return true;
            });
            known = null;
        }

        /// <summary>Asks nvidia-smi, the small tool that comes with NVIDIA's driver.</summary>
        public static int[] Memory()
        {
            string tool = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(tool)) return null;
            ProcessStartInfo s = new ProcessStartInfo(tool, "-q -d MEMORY");
            s.UseShellExecute = false;
            s.CreateNoWindow = s.RedirectStandardOutput = true;
            using (Process p = Process.Start(s))
            {
                // Read while it runs: a tool that can't get rid of its text never ends.
                System.Threading.Tasks.Task<string> text = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(8000)) { p.Kill(); return null; }
                return ReadMemory(text.Result);
            }
        }

        public static int[] ReadMemory(string text)
        {
            Match card = Regex.Match(text, @"FB Memory Usage\s+Total\s*:\s*(\d+) MiB"), bar = Regex.Match(text, @"BAR1 Memory Usage\s+Total\s*:\s*(\d+) MiB");
            return card.Success && bar.Success ? new[] { int.Parse(card.Groups[1].Value), int.Parse(bar.Groups[1].Value) } : null;
        }

        /// <summary>Opens Fortnite's profile. The work returns true when its changes should be saved.</summary>
        static void InProfile(Func<IntPtr, IntPtr, bool> work)
        {
            Must(Function<Plain>(0x0150E828)());
            IntPtr session, profile;
            Must(Function<Create>(0x0694D52E)(out session));
            try
            {
                Must(Function<WithSession>(0x375DBD6B)(session));
                byte[] exe = new byte[Text];
                Encoding.Unicode.GetBytes("fortniteclient-win64-shipping.exe").CopyTo(exe, 0);
                Must(Function<FindApp>(0xEEE566B2)(session, exe, out profile, Struct(AppSize)));
                if (work(session, profile)) Must(Function<WithSession>(0xFCBC7E14)(session));
            }
            finally { Function<WithSession>(0xDAD9CFF8)(session); }
        }
    }

    // ------------------------------------------------------------------ saved shaders

    /// <summary>
    /// Shaders that graphics drivers and Windows already built and keep on the disk. Games build
    /// new ones, so deleting them loses nothing but time. Only these folders are touched.
    /// </summary>
    public static class Shaders
    {
        static IEnumerable<DirectoryInfo> Folders()
        {
            string[] local = { @"NVIDIA\DXCache", @"NVIDIA\PerDriverVersion\DXCache", @"AMD\DxCache", @"AMD\DxcCache", "D3DSCache" },
                     low = { @"NVIDIA\PerDriverVersion\DXCache", @"AMD\DxCache", @"AMD\DxcCache", @"Intel\ShaderCache" };
            return local.Select(f => Path.Combine(Places.LocalData, f)).Concat(low.Select(f => Path.Combine(Places.LocalLow, f))).Select(f => new DirectoryInfo(f));
        }

        static bool IsLink(FileSystemInfo i) { return (i.Attributes & FileAttributes.ReparsePoint) != 0; }

        static IEnumerable<FileInfo> Files(DirectoryInfo d)
        {
            // A link can point anywhere, so nothing behind one counts.
            if (!d.Exists || IsLink(d)) yield break;
            FileSystemInfo[] inside;
            try { inside = d.GetFileSystemInfos(); }
            catch (IOException) { inside = new FileSystemInfo[0]; }
            catch (UnauthorizedAccessException) { inside = new FileSystemInfo[0]; }
            foreach (FileSystemInfo i in inside)
            {
                DirectoryInfo deeper = i as DirectoryInfo;
                if (deeper != null) foreach (FileInfo f in Files(deeper)) yield return f;
                else if (!IsLink(i)) yield return (FileInfo)i;
            }
        }

        public static long Size() { return Folders().SelectMany(Files).Sum(f => f.Length); }

        /// <summary>Deletes them and says how it went. Files that are in use stay.</summary>
        public static string Clear()
        {
            Fortnite.MustBeClosed();
            long gone = 0;
            int stayed = 0;
            foreach (FileInfo f in Folders().SelectMany(Files).ToList())
            {
                long size = f.Length;
                try { f.Delete(); gone += size; }
                catch (IOException) { stayed++; }
                catch (UnauthorizedAccessException) { stayed++; }
            }
            return "Cleared " + Words(gone) + " of shaders." + (stayed == 0 ? "" : " Other apps are using " + stayed + (stayed == 1 ? " file, so it" : " files, so they") + " stayed.");
        }

        /// <summary>A size like "9.8 GB" or "120 MB".</summary>
        public static string Words(long bytes)
        {
            double mb = bytes / 1048576.0;
            return mb >= 1000 ? (mb / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB" : Math.Ceiling(mb) + " MB";
        }
    }

    // ------------------------------------------------------------------ closing apps

    /// <summary>Closes apps the polite way, like clicking their X, so they can still ask about unsaved work.</summary>
    public static class Apps
    {
        delegate bool Each(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, uint msg, IntPtr w, IntPtr l);

        static List<IntPtr> Windows(string name)
        {
            HashSet<uint> ids = new HashSet<uint>(Process.GetProcessesByName(name).Select(p => (uint)p.Id));
            List<IntPtr> found = new List<IntPtr>();
            EnumWindows((w, data) =>
            {
                uint id;
                GetWindowThreadProcessId(w, out id);
                const uint owner = 4;
                if (ids.Contains(id) && IsWindowVisible(w) && GetWindow(w, owner) == IntPtr.Zero) found.Add(w);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static bool HasWindow(string name) { return Windows(name).Count > 0; }

        /// <summary>True when the app is gone within a few seconds.</summary>
        public static bool Close(string name)
        {
            foreach (IntPtr w in Windows(name)) PostMessageW(w, 0x0010, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < 20; i++)
            {
                if (Process.GetProcessesByName(name).Length == 0) return true;
                System.Threading.Thread.Sleep(250);
            }
            return false;
        }
    }
}

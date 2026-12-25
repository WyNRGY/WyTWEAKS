// The parts of the PC that are neither the registry nor a file: the monitor, NVIDIA's
// driver, GPU scheduling and the BIOS. This is also the only file with code that
// runs as administrator (class Admin), and it can do exactly two things.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace WyTweaks
{
    /// <summary>What the tweaks read and write. The tests put a pretend PC here.</summary>
    public static class Machine
    {
        public static Func<DisplayMode> Mode = Native.CurrentMode;
        public static Func<int> BestHz = Native.BestHz;
        public static Action<int> SetHz = Native.SetHz;
        public static Func<string> ReadNvidia = Nvidia.ReadPower;
        public static Action<string> WriteNvidia = Nvidia.WritePower;
        public static Func<GpuScheduling> Scheduling = GpuScheduling.Read;
        public static Action<string> WriteScheduling = v => Admin.Ask(Admin.Gpu, v);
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

    // ------------------------------------------------------------------ with permission

    /// <summary>
    /// Two things need administrator rights. Windows asks the person first, then this
    /// same exe runs once more, does that one thing and closes.
    /// </summary>
    public static class Admin
    {
        public const string Gpu = "--admin-gpu", Bios = "--admin-bios";
        const string Graphics = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";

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
                if (args.Length == 2 && args[0] == Gpu && new[] { "none", "0", "1", "2" }.Contains(args[1]))
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Graphics, true))
                    {
                        if (args[1] == "none") k.DeleteValue("HwSchMode", false);
                        else k.SetValue("HwSchMode", int.Parse(args[1]), RegistryValueKind.DWord);
                    }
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

        public static void Go(Action restart)
        {
            Directory.CreateDirectory(Places.DataDir);
            File.WriteAllText(Note, Checkup.RamSpeed().ToString());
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
    /// The power setting in NVIDIA's own Fortnite profile, the same one the NVIDIA App shows.
    /// Numbers and layouts are from NVIDIA's public headers, github.com/NVIDIA/nvapi.
    /// </summary>
    public static class Nvidia
    {
        const uint PowerMode = 0x1057EB71;
        const int NotInProfile = -160, NoProfile = -166;
        const int SettingSize = 12320, AppSize = 12296, Text = 4096;
        public const string Max = "1", None = "none";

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

        /// <summary>The value set for Fortnite itself, "none" when Fortnite follows the general setting, null without an NVIDIA driver.</summary>
        public static string ReadPower()
        {
            string value = null;
            try { InProfile((session, profile) => { value = Get(session, profile); return false; }); }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            catch (BadImageFormatException) { return null; }
            return value;
        }

        static string Get(IntPtr session, IntPtr profile)
        {
            byte[] s = Struct(SettingSize);
            int r = Function<GetSetting>(0x73BF8338)(session, profile, PowerMode, s);
            if (r == NotInProfile) return None;
            Must(r);
            // Location 0 means the value sits in this profile. Anything else is inherited.
            return BitConverter.ToInt32(s, 4 + Text + 8) != 0 ? None : BitConverter.ToUInt32(s, 4 + Text + 20 + 4100).ToString();
        }

        public static void WritePower(string value)
        {
            InProfile((session, profile) =>
            {
                if (value == None)
                {
                    int r = Function<DropSetting>(0x53F0381E)(session, profile, PowerMode);
                    if (r != NotInProfile) Must(r);
                    return true;
                }
                byte[] s = Struct(SettingSize);
                BitConverter.GetBytes(PowerMode).CopyTo(s, 4 + Text);
                BitConverter.GetBytes(uint.Parse(value)).CopyTo(s, 4 + Text + 20 + 4100);
                Must(Function<PutSetting>(0x577DD202)(session, profile, s));
                return true;
            });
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

// Looks at the PC and points out what holds FPS or ping back. Reads only, changes nothing:
// it only names the tweak or the button that fixes it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace WyTweaks
{
    public sealed class Finding
    {
        public string Title, Text;
        public string Guide;    // id of the guide that explains the fix, or "startup" for the Startup page
        public string FixId, FixLabel;      // the tweak that fixes it, "bios" or "bios-bar" to restart into the BIOS, or "shaders"
        public string OpenLabel, OpenWhat;  // a page or program that helps
        public List<string> Close = new List<string>();     // apps that can be closed from here
        public bool Good;
    }

    public static class Checkup
    {
        public static List<Finding> Run()
        {
            List<Finding> list = new List<Finding>();
            foreach (Func<Finding> check in new Func<Finding>[] { Ram, Sticks, Monitor, Network, Rendering, Driver, ResizableBar, SavedShaders, Disk, Background })
            {
                // One check that a PC can't answer must not hide the others.
                try { Finding f = check(); if (f != null) list.Add(f); }
                catch (Exception e) { Debug.WriteLine(e); }
            }
            return list.OrderBy(f => f.Good).ToList();
        }

        static IEnumerable<ManagementObject> Query(string q)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(q))
                return s.Get().Cast<ManagementObject>().ToList();
        }

        static int Int(object o) { return o == null ? 0 : Convert.ToInt32(o); }

        static List<string> gpus;
        /// <summary>Names of the real graphics chips. Set by the tests, read from Windows otherwise.</summary>
        public static List<string> Gpus
        {
            get
            {
                if (gpus != null) return gpus;
                try
                {
                    gpus = Query("SELECT Name FROM Win32_VideoController").Select(m => m["Name"] as string ?? "")
                        .Where(n => Regex.IsMatch(n, "NVIDIA|AMD|Radeon|Intel", RegexOptions.IgnoreCase)).ToList();
                }
                catch (ManagementException) { gpus = new List<string>(); }
                return gpus;
            }
            set { gpus = value; }
        }

        static string cpu;
        /// <summary>Name of the processor. Set by the tests, read from Windows otherwise.</summary>
        public static string Cpu
        {
            get
            {
                if (cpu != null) return cpu;
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    cpu = k == null ? "" : k.GetValue("ProcessorNameString") as string ?? "";
                return cpu;
            }
            set { cpu = value; }
        }

        /// <summary>
        /// Ryzen 9 X3D chips have a fast half for games. Windows has to be able to park the
        /// other half, and the High performance plan stops that.
        /// </summary>
        public static bool SplitCpu { get { return Regex.IsMatch(Cpu, "(7900|7950|9900|9950)X3D|HX3D", RegexOptions.IgnoreCase); } }
        public const string SplitCpuNote = "Makes this processor slower in games";

        public static bool HasNvidia() { return Gpus.Any(n => n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0); }

        /// <summary>One line about the PC, like "Ryzen 7 7700X, GeForce RTX 4070, 32 GB RAM".</summary>
        public static string Specs()
        {
            List<string> parts = new List<string>();
            if (Cpu != "") parts.Add(Regex.Replace(Cpu, @"\((R|TM)\)|^AMD |^Intel |\d+(st|nd|rd|th) Gen |Core\(TM\) | \d+-Core Processor.*| CPU @.*| with Radeon.*| Processor$", "", RegexOptions.IgnoreCase).Trim());
            parts.AddRange(Gpus.Select(n => Regex.Replace(n, @"^NVIDIA |^AMD |\((R|TM)\)", "").Trim()));
            try
            {
                long gb = Query("SELECT Capacity FROM Win32_PhysicalMemory").Sum(m => Convert.ToInt64(m["Capacity"])) >> 30;
                if (gb > 0) parts.Add(gb + " GB RAM");
            }
            catch (ManagementException) { }
            return string.Join(", ", parts);
        }

        static Finding Ram()
        {
            List<ManagementObject> sticks = Query("SELECT * FROM Win32_PhysicalMemory").ToList();
            if (sticks.Count == 0) return null;
            int now = sticks.Min(s => Int(s["ConfiguredClockSpeed"]));
            int type = Int(sticks[0]["SMBIOSMemoryType"]);
            string part = (sticks[0]["PartNumber"] as string ?? "").Trim();
            Finding f = JudgeRam(now, type, part, sticks.Count);
            if (f != null && !Machine.HasUefi()) f.FixId = null;
            return AfterBios(f, BiosTrip.SpeedBefore(), now);
        }

        public static int RamSpeed()
        {
            try { return Query("SELECT ConfiguredClockSpeed FROM Win32_PhysicalMemory").Select(m => Int(m["ConfiguredClockSpeed"])).DefaultIfEmpty(0).Min(); }
            catch (ManagementException) { return 0; }
        }

        /// <summary>Right after a trip to the BIOS: says if it worked.</summary>
        public static Finding AfterBios(Finding f, int before, int now)
        {
            if (f == null || before == 0) return f;
            if (now > before + 50) f.Text = "It worked. " + f.Text.Replace("Runs at " + now, "Runs at " + now + " instead of " + before);
            else if (!f.Good) f.Text = "Still at " + now + ", so the profile isn't on yet. " + f.Text;
            return f;
        }

        public static Finding JudgeRam(int now, int type, string part, int sticks)
        {
            const int Ddr4 = 26, Ddr5 = 34;
            if (now == 0 || (type != Ddr4 && type != Ddr5)) return null;    // soldered laptop memory can't be changed

            int low = type == Ddr5 ? 4800 : 2400, high = type == Ddr5 ? 9000 : 5000;
            int rated = Regex.Matches(part, @"(?<!\d)\d{4}(?!\d)").Cast<Match>().Select(m => int.Parse(m.Value))
                             .Where(n => n >= low && n <= high).DefaultIfEmpty(0).Max();

            Finding f = new Finding { Title = "RAM speed", Guide = "ram", FixId = "bios", FixLabel = "Restart into the BIOS" };
            if (rated > now + 50)
                f.Text = "Runs at " + now + " but looks rated for " + rated + ". Turn on EXPO or XMP in the BIOS.";
            else if (type == Ddr5 && now < 4800)
                f.Text = "Runs at " + now + ", slow for DDR5. Turn on EXPO or XMP in the BIOS.";
            else if (type == Ddr4 && now <= 2666 && rated == 0)
                f.Text = "Runs at " + now + ". If the box says 3000 or more, turn on XMP in the BIOS.";
            else { f.Good = true; f.Guide = f.FixId = null; f.Text = "Runs at " + now + "."; return f; }
            if (type == Ddr5 && sticks >= 4) f.Text += " With 4 sticks, full speed isn't always stable.";
            return f;
        }

        static Finding Sticks()
        {
            List<ManagementObject> sticks = Query("SELECT * FROM Win32_PhysicalMemory").ToList();
            int type = sticks.Count == 1 ? Int(sticks[0]["SMBIOSMemoryType"]) : 0;
            if (type != 26 && type != 34) return null;
            return new Finding { Title = "Only one stick of RAM", Text = "Two matching sticks work side by side and usually give more FPS." };
        }

        static Finding Driver()
        {
            foreach (ManagementObject m in Query("SELECT Name, DriverDate FROM Win32_VideoController"))
            {
                string name = m["Name"] as string ?? "", date = m["DriverDate"] as string;
                if (date == null || !Regex.IsMatch(name, "NVIDIA|Radeon|Arc", RegexOptions.IgnoreCase)) continue;
                return JudgeDriver(ManagementDateTimeConverter.ToDateTime(date), DateTime.Now);
            }
            return null;
        }

        public static Finding JudgeDriver(DateTime made, DateTime today)
        {
            string when = made.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            if ((today - made).TotalDays > 180)
                return new Finding { Title = "Graphics driver", Text = "Yours is from " + when + ". A newer one can fix stutter and add FPS.", Guide = "driver", OpenLabel = Guides.DriverApp()[0], OpenWhat = Guides.DriverApp()[1] };
            return new Finding { Title = "Graphics driver", Good = true, Text = "From " + when + "." };
        }

        static Finding ResizableBar()
        {
            string card = Gpus.FirstOrDefault(n => n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0);
            return card == null || !Machine.HasUefi() ? null : JudgeBar(card, Machine.CardMemory(), Native.HasBattery());
        }

        /// <param name="mb">Memory on the card, and how much of it the processor can reach at once.</param>
        public static Finding JudgeBar(string card, int[] mb, bool laptop)
        {
            // NVIDIA has it from the RTX 30 series on.
            if (mb == null || !Regex.IsMatch(card, @"RTX [3-9]0\d0")) return null;
            if (mb[1] >= mb[0] * 0.9) return new Finding { Title = "Resizable BAR", Good = true, Text = "On. The processor can reach all of the graphics card's memory at once." };
            if (laptop) return null;    // up to the maker, there is no switch
            return new Finding
            {
                Title = "Resizable BAR", Text = "Off. It gives some games a few more FPS. If your board has it, you turn it on in the BIOS.",
                Guide = "bar", FixId = "bios-bar", FixLabel = "Restart into the BIOS"
            };
        }

        static Finding SavedShaders()
        {
            long size = Shaders.Size();
            if (size < 1 << 20) return null;
            return new Finding
            {
                Title = "Saved shaders", Good = true, FixId = "shaders", FixLabel = "Clear them",
                Text = Shaders.Words(size) + ". They help your games load. Only clear them when Fortnite keeps stuttering after an update."
            };
        }

        static Finding Disk()
        {
            System.IO.DriveInfo d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
            long free = d.AvailableFreeSpace >> 30;
            if (free < 20) return new Finding { Title = "Disk space", Text = "Only " + free + " GB left on " + d.Name.TrimEnd('\\') + ". Windows and game updates need room. Aim for 20 GB or more.", OpenLabel = "Open Windows' cleanup", OpenWhat = "ms-settings:storagesense" };
            return new Finding { Title = "Disk space", Good = true, Text = free + " GB free." };
        }

        static Finding Monitor()
        {
            int now = Machine.Mode().Hz, best = Machine.BestHz();
            if (now <= 1) return null;
            if (best > now + 1)
                return new Finding
                {
                    Title = "Monitor", Text = "Set to " + now + " Hz but can do " + best + " Hz.",
                    FixId = "hz", FixLabel = "Set it to " + best + " Hz"
                };
            return new Finding
            {
                Title = "Monitor", Good = true,
                Text = "Set to " + now + " Hz, its highest." + (now <= 75 ? " Bought a faster one? Use DisplayPort or the cable that came with it." : "")
            };
        }

        static Finding Network()
        {
            NetworkInterface n = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(i =>
                i.OperationalStatus == OperationalStatus.Up &&
                (i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || i.NetworkInterfaceType == NetworkInterfaceType.Ethernet) &&
                i.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0"));
            if (n == null) return null;
            long mbps = n.Speed / 1000000;
            if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                return new Finding { Title = "Internet", Good = true, Text = "On a cable, " + mbps + " Mbps link." };
            return new Finding
            {
                Title = "Internet",
                Text = "On Wi-Fi, " + mbps + " Mbps link. A cable gives the steadiest ping." +
                       (mbps < 150 ? " No cable? Join your router's 5 GHz network." : ""),
                Guide = "internet", OpenLabel = "Open the Wi-Fi list", OpenWhat = "ms-availablenetworks:"
            };
        }

        static Finding Rendering()
        {
            string level = Fortnite.RenderingMode();
            if (level == null && !System.IO.File.Exists(Places.FortniteConfig)) return null;
            if ("es31".Equals(level, StringComparison.OrdinalIgnoreCase))
                return new Finding { Title = "Fortnite rendering", Good = true, Text = "Performance mode is on." };
            return new Finding
            {
                Title = "Fortnite rendering",
                Text = "Performance mode is off. It gives the most FPS.", FixId = "fn-perf", FixLabel = "Turn it on"
            };
        }

        static readonly Regex Skip = new Regex(
            "^(svchost|MsMpEng|explorer|dwm|System|Idle|Registry|Memory Compression|vmmem.*|csrss|lsass|WyTWEAKS.*|Fortnite.*|SearchHost|StartMenuExperienceHost)$",
            RegexOptions.IgnoreCase);

        static Finding Background()
        {
            var big = Process.GetProcesses().Where(p => !Skip.IsMatch(p.ProcessName)).GroupBy(p => p.ProcessName)
                .Select(g => new { Name = g.Key, Gb = g.Sum(p => p.WorkingSet64) / 1073741824.0 })
                .Where(x => x.Gb >= 0.7).OrderByDescending(x => x.Gb).Take(4).ToList();
            if (big.Count == 0) return new Finding { Title = "Background apps", Good = true, Text = "Nothing heavy is running." };
            return new Finding
            {
                Title = "Background apps",
                Text = "Close what you don't need: " +
                       string.Join(", ", big.Select(x => x.Name + " (" + x.Gb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB)")) + ".",
                Guide = "startup", Close = big.Select(x => x.Name).Where(Apps.HasWindow).ToList()
            };
        }
    }
}

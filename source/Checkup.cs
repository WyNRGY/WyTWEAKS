// Looks at the PC and points out what holds FPS or ping back. Reads only, changes nothing.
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
        public string Title, Text, ActionLabel, ActionUri;
        public bool Good;
    }

    public static class Checkup
    {
        public static List<Finding> Run()
        {
            List<Finding> list = new List<Finding>();
            foreach (Func<Finding> check in new Func<Finding>[] { Ram, Monitor, Network, Rendering, Background })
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

        public static int GpuCount()
        {
            try
            {
                return Query("SELECT Name FROM Win32_VideoController").Count(m =>
                    Regex.IsMatch(m["Name"] as string ?? "", "NVIDIA|AMD|Radeon|Intel", RegexOptions.IgnoreCase));
            }
            catch (ManagementException) { return 1; }
        }

        static Finding Ram()
        {
            List<ManagementObject> sticks = Query("SELECT * FROM Win32_PhysicalMemory").ToList();
            if (sticks.Count == 0) return null;
            int now = sticks.Min(s => Int(s["ConfiguredClockSpeed"]));
            int type = Int(sticks[0]["SMBIOSMemoryType"]);
            string part = (sticks[0]["PartNumber"] as string ?? "").Trim();
            return JudgeRam(now, type, part, sticks.Count);
        }

        public static Finding JudgeRam(int now, int type, string part, int sticks)
        {
            const int Ddr4 = 26, Ddr5 = 34;
            if (now == 0 || (type != Ddr4 && type != Ddr5)) return null;    // soldered laptop memory can't be changed

            int low = type == Ddr5 ? 4800 : 2400, high = type == Ddr5 ? 9000 : 5000;
            int rated = Regex.Matches(part, @"(?<!\d)\d{4}(?!\d)").Cast<Match>().Select(m => int.Parse(m.Value))
                             .Where(n => n >= low && n <= high).DefaultIfEmpty(0).Max();

            Finding f = new Finding { Title = "RAM speed" };
            if (rated > now + 50)
                f.Text = "Runs at " + now + " but looks rated for " + rated + ". Turn on EXPO or XMP in the BIOS. The README shows how.";
            else if (type == Ddr5 && now < 4800)
                f.Text = "Runs at " + now + ", slow for DDR5. Turn on EXPO or XMP in the BIOS. The README shows how.";
            else if (type == Ddr4 && now <= 2666 && rated == 0)
                f.Text = "Runs at " + now + ". If the box says 3000 or more, turn on XMP in the BIOS. The README shows how.";
            else { f.Good = true; f.Text = "Runs at " + now + "."; return f; }
            if (type == Ddr5 && sticks >= 4) f.Text += " With 4 sticks, full speed isn't always stable.";
            return f;
        }

        static Finding Monitor()
        {
            int now = Native.CurrentMode().Hz, best = Native.BestHz();
            if (now <= 1) return null;
            if (best > now + 1)
                return new Finding
                {
                    Title = "Monitor", Text = "Set to " + now + " Hz but can do " + best + " Hz.",
                    ActionLabel = "Open display settings", ActionUri = "ms-settings:display-advanced"
                };
            return new Finding { Title = "Monitor", Good = true, Text = "Set to " + now + " Hz, its highest." };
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
                ActionLabel = "Open network settings", ActionUri = "ms-settings:network"
            };
        }

        static Finding Rendering()
        {
            string level = Fortnite.RenderingMode();
            if (level == null) return null;
            if (level.Equals("es31", StringComparison.OrdinalIgnoreCase))
                return new Finding { Title = "Fortnite rendering", Good = true, Text = "Performance mode is on." };
            return new Finding
            {
                Title = "Fortnite rendering",
                Text = "For the most FPS, pick Performance as Rendering Mode in Fortnite's video settings, then restart the game."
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
                ActionLabel = "Choose startup apps", ActionUri = "ms-settings:startupapps"
            };
        }
    }
}

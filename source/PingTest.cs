// Where do ping jumps come from? This pings the router at home and Epic's closest servers at
// the same time. Slow answers from the router are Wi-Fi or cable trouble. When only the servers
// are slow, it's the internet connection. Runs only when someone presses the button.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;

namespace WyTweaks
{
    /// <summary>Many pings to one address, summed up.</summary>
    public sealed class PingRun
    {
        public int Count, Slow, Lost, Worst, Usual;

        public double Share { get { return Count == 0 ? 0 : 100.0 * Slow / Count; } }
        /// <summary>A few slow ones happen to everyone.</summary>
        public bool Jumps { get { return Slow >= 3 && Share > 1; } }

        /// <param name="ms">-1 for a ping without an answer.</param>
        public static PingRun Of(List<int> ms)
        {
            List<int> ok = ms.Where(x => x >= 0).OrderBy(x => x).ToList();
            if (ok.Count == 0) return new PingRun();        // some routers never answer, and that means nothing
            // What this connection can do on a good moment. The middle would already be slow on a bad Wi-Fi.
            int usual = ok[ok.Count / 10], lost = ms.Count - ok.Count;
            return new PingRun { Count = ms.Count, Usual = usual, Lost = lost, Worst = ok[ok.Count - 1], Slow = lost + ok.Count(x => x > usual + 30) };
        }
    }

    public sealed class PingResult
    {
        public bool Wifi;
        public string Region, Servers;      // "NA" and "NA West": the closest ones. Null when none answered
        public PingRun Home = new PingRun(), Far = new PingRun();

        public double Share { get { return Math.Max(Home.Share, Far.Share); } }
        public bool Jumps { get { return Home.Jumps || Far.Jumps; } }
        public int Worst { get { return Math.Max(Home.Worst, Far.Worst); } }
    }

    public static class PingTest
    {
        // Epic lists these in its own help page about ping, for exactly this.
        static readonly string[][] Regions =
        {
            new[] { "NA", "NA West", "naw" }, new[] { "NA", "NA Central", "nac" }, new[] { "NA", "NA East", "nae" }, new[] { "EU", "Europe", "eu" },
            new[] { "ASIA", "Asia", "asia" }, new[] { "OCE", "Oceania", "oce" }, new[] { "BR", "Brazil", "br" }, new[] { "ME", "Middle East", "me" }
        };
        static string Host(string[] region) { return "ping-" + region[2] + ".ds.on.epicgames.com"; }

        /// <summary>Milliseconds, or -1 without an answer. Set by the tests, like the next one.</summary>
        public static Func<string, int> Ask = host =>
        {
            try
            {
                using (Ping p = new Ping())
                {
                    PingReply r = p.Send(host, 1000);
                    return r.Status == IPStatus.Success ? (int)r.RoundtripTime : -1;
                }
            }
            catch (PingException) { return -1; }
        };
        public static Func<NetworkInterface> Online = () => NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(i =>
            i.OperationalStatus == OperationalStatus.Up &&
            (i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || i.NetworkInterfaceType == NetworkInterfaceType.Ethernet) && Router(i) != null);

        static string Router(NetworkInterface i)
        {
            return i.GetIPProperties().GatewayAddresses.Select(g => g.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && a.ToString() != "0.0.0.0").Select(a => a.ToString()).FirstOrDefault();
        }

        public static PingResult Run(double seconds)
        {
            NetworkInterface card = Online();
            PingResult r = new PingResult { Wifi = card != null && card.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 };
            string[] close = Closest();
            List<int> home = new List<int>(), far = new List<int>();
            List<Action> work = new List<Action>();
            if (card != null) work.Add(() => Repeat(Router(card), 100, seconds, home));
            if (close != null) { r.Region = close[0]; r.Servers = close[1]; work.Add(() => Repeat(Host(close), 250, seconds, far)); }
            Together(work);
            r.Home = PingRun.Of(home);
            r.Far = PingRun.Of(far);
            return r;
        }

        /// <summary>The region with the fastest answer out of eight, or null when none answers.</summary>
        static string[] Closest()
        {
            int[] best = Regions.Select(x => int.MaxValue).ToArray();
            Together(Enumerable.Range(0, Regions.Length).Select(i => (Action)(() =>
            {
                for (int n = 0, none = 0; n < 8 && none < 2; n++)
                {
                    int ms = Ask(Host(Regions[i]));
                    if (ms >= 0) best[i] = Math.Min(best[i], ms); else none++;
                }
            })));
            int first = Array.IndexOf(best, best.Min());
            return best[first] == int.MaxValue ? null : Regions[first];
        }

        static void Repeat(string host, int every, double seconds, List<int> to)
        {
            Stopwatch clock = Stopwatch.StartNew();
            for (long next = 0; clock.Elapsed.TotalSeconds < seconds; )
            {
                to.Add(Ask(host));
                next = Math.Max(next + every, clock.ElapsedMilliseconds);
                Thread.Sleep((int)(next - clock.ElapsedMilliseconds < 0 ? 0 : next - clock.ElapsedMilliseconds));
            }
        }

        static void Together(IEnumerable<Action> work)
        {
            List<Thread> all = work.Select(w => new Thread(() => w()) { IsBackground = true }).ToList();
            foreach (Thread t in all) t.Start();
            foreach (Thread t in all) t.Join();
        }

        // ---------------------------------------------------------- after a restart

        static string Note { get { return Path.Combine(Places.DataDir, "ping-before.txt"); } }
        /// <summary>When Windows started, in UTC. Set by the tests.</summary>
        public static Func<DateTime> Started = () => DateTime.UtcNow.AddSeconds(-(double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);

        /// <summary>Some tweaks only count after a restart. This keeps the test from before them until then.</summary>
        public static void Keep(PingResult r)
        {
            Directory.CreateDirectory(Places.DataDir);
            File.WriteAllText(Note, string.Join(" ", new[] { r.Home, r.Far }.SelectMany(x => new[] { x.Count, x.Slow, x.Lost, x.Worst, x.Usual })));
        }

        /// <summary>The test from before the tweaks, once the PC has restarted. It's used once.</summary>
        public static PingResult Kept()
        {
            if (!File.Exists(Note) || File.GetLastWriteTimeUtc(Note) > Started()) return null;
            int x;
            int[] n = File.ReadAllText(Note).Split(' ').Select(s => int.TryParse(s, out x) ? x : -1).ToArray();
            File.Delete(Note);
            if (n.Length != 10 || n.Any(v => v < 0)) return null;
            return new PingResult
            {
                Home = new PingRun { Count = n[0], Slow = n[1], Lost = n[2], Worst = n[3], Usual = n[4] },
                Far = new PingRun { Count = n[5], Slow = n[6], Lost = n[7], Worst = n[8], Usual = n[9] }
            };
        }

        // ---------------------------------------------------------- in words

        static string Slow(PingRun r)
        {
            return r.Slow + " of " + r.Count + (r.Lost == r.Slow ? " got no answer" : " were slow, the worst took " + r.Worst + " ms instead of " + r.Usual) + ".";
        }

        static string Close(PingResult r)
        {
            if (r.Servers == null) return "";
            return " Closest Fortnite servers: " + r.Servers + ", " + r.Far.Usual + " ms." + (r.Far.Usual >= 80 ? " That's far away, and no setting can change it." : "");
        }

        public static Finding Judge(PingResult r)
        {
            if (r.Home.Count == 0 && r.Far.Count == 0) return new Finding { Title = "Nothing answered the ping test", Text = "Check that you're online, then try again." };
            if (r.Home.Jumps)
                return new Finding
                {
                    Title = r.Wifi ? "Your Wi-Fi makes your ping jump" : "Your ping jumps before it leaves your home",
                    Text = "Pings to your own router: " + Slow(r.Home) + (r.Wifi ? " A cable to the router always fixes this." : " Restart the router and try another cable.") + Close(r),
                    Guide = "internet"
                };
            if (r.Far.Jumps)
                return new Finding
                {
                    Title = "Your ping jumps on the way to Fortnite",
                    Text = (r.Home.Count > 0 ? "Your router is fast, so it isn't this PC. " : "") + "Pings to the servers: " + Slow(r.Far) + " Often someone at home is downloading or uploading. If not, it's the internet provider." + Close(r),
                    Guide = "internet"
                };
            return new Finding { Good = true, Title = "Your ping is steady", Text = ("No jumps in this test." + Close(r)).Trim() };
        }

        /// <summary>What the ping tweaks did.</summary>
        public static Finding Compare(PingResult before, PingResult now)
        {
            Finding f = Judge(now);
            if (now.Home.Count == 0 && now.Far.Count == 0) return f;
            string numbers = "Before: " + Short(before) + ". Now: " + Short(now) + ".";
            if (!now.Jumps && before.Jumps) f.Title = "Your ping stopped jumping in this test";
            else if (now.Jumps && before.Jumps && now.Share < before.Share / 2) f.Title = "Your ping jumps less now";
            else if (now.Jumps && before.Jumps) f.Title = "Your ping still jumps";
            f.Text = numbers + " " + f.Text;
            return f;
        }

        static string Short(PingResult r)
        {
            return r.Jumps ? Math.Max(1, Math.Round(r.Share)).ToString(CultureInfo.InvariantCulture) + "% slow, the worst " + r.Worst + " ms" : "steady";
        }

        /// <summary>Null when Fortnite plays in the closest region, or when that isn't known.</summary>
        public static Finding Region(PingResult r, string plays)
        {
            string[] its = Regions.FirstOrDefault(x => x[0] == plays);
            if (r == null || r.Region == null || its == null || plays == r.Region) return null;
            return new Finding
            {
                Title = "Fortnite plays in " + its[1] + ", but " + r.Servers + " is closer",
                Text = "The closest servers answer in " + r.Far.Usual + " ms. In the game, open Settings, then Game, and pick that region. Fortnite keeps this in your account, so only the game can change it.",
                Guide = "internet"
            };
        }
    }

    /// <summary>What Fortnite itself measured in the last match.</summary>
    public sealed class LastMatch
    {
        public DateTime When;       // UTC
        public double Jumps, Worst; // ms
        public string Region;       // the one that is picked now

        public static LastMatch Read()
        {
            if (!File.Exists(Places.FortniteLog)) return null;
            LastMatch now = Read(Places.FortniteLog);
            if (now.When != DateTime.MinValue) return now;
            // The game was opened again since then. It keeps the log from before.
            string old = Directory.GetFiles(Path.GetDirectoryName(Places.FortniteLog), "FortniteGame-backup-*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (old == null) return now;
            LastMatch then = Read(old);
            then.Region = now.Region ?? then.Region;
            return then;
        }

        static LastMatch Read(string file)
        {
            LastMatch m = new LastMatch();
            bool fresh = true;
            using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader s = new StreamReader(f))
            {
                string line;
                while ((line = s.ReadLine()) != null)
                {
                    if (line.Contains("SetSelectedRegion]"))
                    {
                        Match r = Regex.Match(line, "New: \"([A-Z]+)\"");
                        if (r.Success) m.Region = r.Groups[1].Value;
                    }
                    else if (line.Contains("LoadMap: ") && Regex.IsMatch(line, @"LoadMap: \d+\.\d+\.\d+\.\d+")) fresh = true;       // the next match
                    else if (line.Contains("PingVariance Stats: "))
                    {
                        Match p = Regex.Match(line, @"^\[(\d{4}\.\d\d\.\d\d-\d\d\.\d\d\.\d\d).*AveragePingVariance: ([\d.]+) MaxPingVariance: ([\d.]+)");
                        DateTime at; double usual, worst;
                        if (!p.Success || !DateTime.TryParseExact(p.Groups[1].Value, "yyyy.MM.dd-HH.mm.ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at) ||
                            !double.TryParse(p.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out usual) || !double.TryParse(p.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out worst)) continue;
                        m.When = at; m.Jumps = usual;
                        m.Worst = fresh ? worst : Math.Max(m.Worst, worst);     // long matches write this more than once
                        fresh = false;
                    }
                }
            }
            return m;
        }

        public string Words(DateTime now)
        {
            if (When == DateTime.MinValue) return "";
            return "Fortnite measured it in your last match, " + InGame.At(When.ToLocalTime(), now) + ": your ping jumped by " + Math.Round(Jumps).ToString(CultureInfo.InvariantCulture) + " ms on average and " + Math.Round(Worst).ToString(CultureInfo.InvariantCulture) + " ms at worst.";
        }
    }
}

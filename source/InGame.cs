// Is it working in the game? Fortnite writes its settings file again and again, and some
// tweaks don't survive that: after a change in its menu, or when it starts with other values.
// This part notices when a tweak that was on is gone, can put it back once the game is
// closed, and reads in the game's own log how it really started. It never touches the game.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace WyTweaks
{
    /// <summary>How Fortnite started the last time, in its own words. Parts it didn't say are null.</summary>
    public sealed class LastRun
    {
        public DateTime Started;    // UTC
        public string Rendering, Screen;
    }

    public static class InGame
    {
        // Kept next to the saved values of a tweak. Undo only reads the values it knows, so these don't matter to it.
        const string Chosen = "chosen", Left = "left", When = "when";
        public const string Fast = "Performance mode", Full = "fullscreen";

        /// <summary>Is the game open? Set by the tests.</summary>
        public static Func<bool> Open = () =>
        {
            bool open = false;
            foreach (Process p in Process.GetProcesses())
                using (p) open |= p.ProcessName.StartsWith("FortniteClient", StringComparison.OrdinalIgnoreCase);
            return open;
        };

        /// <summary>Starts the game the way Epic's own shortcuts do, or null without Fortnite. Set by the tests.</summary>
        public static Func<string> StartLink = () =>
        {
            string item = Fortnite.Manifest();
            if (item == null) return null;
            string[] parts = new[] { "CatalogNamespace", "CatalogItemId", "AppName" }.Select(n => Regex.Match(item, "\"" + n + "\"\\s*:\\s*\"(\\w+)\"").Groups[1].Value).ToArray();
            return parts.Any(p => p == "") ? null : "com.epicgames.launcher://apps/" + string.Join("%3A", parts) + "?action=launch&silent=true";
        };
        public static Action<string> Launch = link => { using (Process p = Process.Start(link)) { } };

        // ---------------------------------------------------------- what is still on

        public static void Remember(FortniteTweak t, Backup b)
        {
            b.Keep(t.Id, When, DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
            if (t.Choices != null) b.Keep(t.Id, Chosen, t.Chosen);
            b.Drop(t.Id, Left);
        }

        /// <summary>Points at the value that was applied, also when the game has another one now.</summary>
        public static void Recall(Tweak t, Backup b)
        {
            string was;
            if (t.Choices != null && b.TryGet(t.Id, Chosen, out was) && t.Choices.Any(c => c.Value == was)) t.Chosen = was;
        }

        /// <summary>The tweaks in the game's settings file that were turned on here.</summary>
        public static List<FortniteTweak> Mine(IEnumerable<Tweak> all, Backup b)
        {
            string left;
            return all.OfType<FortniteTweak>().Where(t => b.Has(t.Id) && !b.TryGet(t.Id, Left, out left) && t.WhyNot() == null).ToList();
        }

        public static List<Tweak> Lost(IEnumerable<Tweak> all, Backup b)
        {
            return Mine(all, b).Where(t => !StillOn(t)).Cast<Tweak>().ToList();
        }

        static bool StillOn(FortniteTweak t)
        {
            if (t.Choices == null) return t.IsOn();
            string before = t.Chosen;
            try { return t.Choices.Any(c => { t.Chosen = c.Value; return t.IsOn(); }); }
            finally { t.Chosen = before; }
        }

        /// <summary>The game's values are fine too. Undo still knows the old ones.</summary>
        public static void Leave(IEnumerable<Tweak> lost, Backup b)
        {
            foreach (Tweak t in lost) b.Keep(t.Id, Left, "1");
            b.Save();
        }

        // ---------------------------------------------------------- the game's log

        /// <summary>Null when there is no log, or nothing in it that helps.</summary>
        public static LastRun ReadLog(string file)
        {
            if (!File.Exists(file)) return null;
            LastRun run = new LastRun();
            // The game keeps this file open while it runs, and it gets big. What matters is at the start.
            using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader s = new StreamReader(f, Encoding.UTF8))
            {
                string line;
                while (f.Position < 24 << 20 && (line = s.ReadLine()) != null)
                {
                    if (run.Started == DateTime.MinValue && line.StartsWith("[20", StringComparison.Ordinal))
                        DateTime.TryParseExact(line.Substring(1, Math.Min(19, line.Length - 1)), "yyyy.MM.dd-HH.mm.ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out run.Started);
                    if (line.Contains("with Feature Level "))
                    {
                        Match m = Regex.Match(line, @"RHI (\w+) with Feature Level (\w+) is supported and will be used");
                        if (m.Success) run.Rendering = Rendering(m.Groups[1].Value, m.Groups[2].Value);
                    }
                    else if (line.Contains("Fullscreen mode: ")) run.Screen = Screen(Regex.Match(line, @"Fullscreen mode: (\w+)").Groups[1].Value);
                }
            }
            return run.Started == DateTime.MinValue || (run.Rendering == null && run.Screen == null) ? null : run;
        }

        static string Rendering(string api, string level)
        {
            if (level.StartsWith("ES3", StringComparison.OrdinalIgnoreCase)) return Fast;
            return api == "D3D12" ? "DirectX 12" : api == "D3D11" ? "DirectX 11" : null;
        }

        static string Screen(string mode)
        {
            return mode == "Fullscreen" ? Full : mode == "WindowedFullscreen" ? "windowed fullscreen" : mode == "Windowed" ? "a window" : null;
        }

        // ---------------------------------------------------------- in words

        /// <summary>Null when no tweak in the game's settings file was turned on here.</summary>
        public static Finding Check(IEnumerable<Tweak> all, Backup b, LastRun run, bool open)
        {
            List<FortniteTweak> mine = Mine(all, b);
            if (mine.Count == 0) return null;
            Ini ini = new Ini(Places.FortniteConfig);
            Func<string, string, bool> want = (key, value) => mine.Any(t => t.Wanted(ini).Any(e => e.Key == key && e.Value == value));
            return Judge(mine.Count, mine.Where(t => !StillOn(t)).Select(t => t.Title).ToList(), run, want("PreferredFeatureLevel", "es31"), want("FullscreenMode", "0"), mine.Max(t => Applied(t, b)), open);
        }

        static DateTime Applied(Tweak t, Backup b)
        {
            string v; long ticks;
            return b.TryGet(t.Id, When, out v) && long.TryParse(v, out ticks) ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue;
        }

        /// <param name="fast">One of the tweaks wants Performance mode.</param>
        /// <param name="full">One of the tweaks wants real fullscreen.</param>
        /// <param name="since">When the newest of them was applied. A start before that says nothing about it.</param>
        public static Finding Judge(int mine, List<string> lost, LastRun run, bool fast, bool full, DateTime since, bool open)
        {
            string your = mine == 1 ? "Your in-game tweak is" : "Your " + mine + " in-game tweaks are";
            string ran = "";
            if (run != null)
                ran = (open ? "Fortnite is open" : "Fortnite last started") + " " + (open ? "since " : "") + At(run.Started.ToLocalTime(), DateTime.Now) + ": " +
                      string.Join(", ", new[] { run.Rendering, run.Screen }.Where(x => x != null)) + ".";

            if (lost.Count > 0)
                return new Finding
                {
                    Title = lost.Count < mine ? lost.Count + " of your " + mine + " in-game tweaks " + (lost.Count == 1 ? "is" : "are") + " off again" : your + " off again",
                    Text = (string.Join(", ", lost) + ". Fortnite changed that, or someone did in its menu. " + ran).Trim()
                };
            if (run == null || run.Started < since)
                return new Finding { Good = true, Title = your + " set", Text = open ? "Restart Fortnite to use " + (mine == 1 ? "it." : "them.") : (mine == 1 ? "It counts" : "They count") + " from the next start of Fortnite." };
            if (fast && run.Rendering != null && run.Rendering != Fast)
                return new Finding { Title = "Fortnite doesn't use Performance mode", Text = "The setting is there, but the game started without it. Pick Performance as Rendering Mode in the game, under Settings, Video. " + ran };
            if (full && run.Screen != null && run.Screen != Full)
                return new Finding { Title = "Fortnite doesn't use real fullscreen", Text = "The setting is there, but the game started without it. Pick Fullscreen as Window Mode in the game, under Settings, Video. " + ran };
            return new Finding { Good = true, Title = your + " working", Text = "Fortnite kept " + (mine == 1 ? "it" : "all of them") + ". " + ran };
        }

        public static string At(DateTime t, DateTime now)
        {
            string time = t.ToString("HH:mm", CultureInfo.InvariantCulture);
            return t.Date == now.Date ? "today at " + time : t.Date == now.Date.AddDays(-1) ? "yesterday at " + time : t.ToString("d MMMM", CultureInfo.InvariantCulture) + " at " + time;
        }
    }
}

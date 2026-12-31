// Starts the window. Also has three command line switches: --status, --apply and --undo.
// They write what happened to %LOCALAPPDATA%\WyTWEAKS\report.txt. The --admin switches
// are for the app itself, see Machine.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;

namespace WyTweaks
{
    public sealed class Outcome
    {
        public Tweak Tweak;
        public string Error;    // null when it worked
    }

    public static class Runner
    {
        public static List<Outcome> Apply(IEnumerable<Tweak> tweaks, Backup b)
        {
            List<Tweak> all = tweaks.ToList();
            List<Outcome> done = Each(all.Where(t => !(t is SystemTweak)), t =>
            {
                t.Apply(b);
                if (!t.IsOn()) throw new InvalidOperationException("Windows didn't keep the change.");
            });
            done.AddRange(SystemTweak.ApplyAll(all.OfType<SystemTweak>().ToList(), b));
            return done;
        }

        public static List<Outcome> Undo(IEnumerable<Tweak> tweaks, Backup b)
        {
            // Last one first: two tweaks can change the same setting, and the oldest saved value has to win.
            List<Tweak> all = tweaks.Where(t => b.Has(t.Id)).Reverse().ToList();
            List<Outcome> done = Each(all.Where(t => !(t is SystemTweak)), t => t.Undo(b));
            done.AddRange(SystemTweak.UndoAll(all.OfType<SystemTweak>().ToList(), b));
            return done;
        }

        static List<Outcome> Each(IEnumerable<Tweak> tweaks, Action<Tweak> work)
        {
            List<Outcome> done = new List<Outcome>();
            foreach (Tweak t in tweaks.ToList())
            {
                Outcome o = new Outcome { Tweak = t };
                try { work(t); } catch (Exception e) { o.Error = e.Message; }
                done.Add(o);
            }
            return done;
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0].StartsWith("--admin-", StringComparison.Ordinal)) return Admin.Do(args);
            bool back = args.Length > 0 && args[0] == BiosTrip.Back;
            if (args.Length > 0 && !back) return CommandLine(args[0]);
            string exe = Assembly.GetExecutingAssembly().Location;
            bool updated = Updater.CleanUp(exe);
            DesktopIcon.Refresh(exe);
            Ui ui = new Ui(updated);
            if (back) ui.Show("Pc");
            new Application().Run(ui.Window);
            return 0;
        }

        static int CommandLine(string verb)
        {
            StringBuilder log = new StringBuilder("WyTWEAKS " + verb + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n");
            Backup b = new Backup();
            List<Tweak> all = Tweaks.All();
            foreach (Tweak t in all) t.FindChosen();
            List<Outcome> did = new List<Outcome>();
            if (verb == "--apply") did = Runner.Apply(all.Where(t => t.WhyNot() == null && t.Recommended && !t.NeedsYou && !t.IsOn()), b);
            else if (verb == "--undo") did = Runner.Undo(all, b);
            else if (verb != "--status") return 2;

            foreach (Outcome o in did) log.AppendLine((o.Error == null ? "DONE    " : "FAILED  ") + o.Tweak.Title + (o.Error == null ? "" : ": " + o.Error));
            log.AppendLine();
            foreach (Tweak t in all.Where(t => !t.Retired || b.Has(t.Id)))
            {
                string no = t.WhyNot();
                log.AppendLine((no != null ? "n/a  " : t.IsOn() ? "on   " : "off  ") + t.Group + ": " + t.Title + (t.Chosen == null || no != null ? "" : ", " + t.Chosen) + (no != null ? " (" + no + ")" : b.Has(t.Id) ? " (set by WyTWEAKS)" : ""));
            }
            Finding game = null;
            try { game = InGame.Check(all, b, InGame.ReadLog(Places.FortniteLog), InGame.Open()); } catch (IOException) { }
            if (game != null) log.AppendLine().AppendLine((game.Good ? "good " : "look ") + game.Title + ": " + game.Text);
            log.AppendLine();
            foreach (Finding f in Checkup.Run()) log.AppendLine((f.Good ? "good " : "look ") + f.Title + ": " + f.Text);
            Directory.CreateDirectory(Places.DataDir);
            File.WriteAllText(Path.Combine(Places.DataDir, "report.txt"), log.ToString());
            return did.Any(o => o.Error != null) ? 1 : 0;
        }
    }
}

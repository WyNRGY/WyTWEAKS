// The Ping page, with pretend answers instead of the internet.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Windows.Controls;
using WyTweaks;

static partial class Tests
{
    static PingRun Pings(int count, int slow, int usual, int worst)
    {
        return PingRun.Of(Enumerable.Range(0, count).Select(i => i < slow ? worst : usual).ToList());
    }
    static PingResult Result(PingRun home, PingRun far)
    {
        return new PingResult { Wifi = true, Region = "NA", Servers = "NA West", Home = home, Far = far };
    }
    static void Say(Finding f) { Console.WriteLine("  " + f.Title + ": " + f.Text); }

    static void PingWords()
    {
        PingRun r = PingRun.Of(new List<int> { 3, 3, 4, 2, -1, 3, 250, 3, 3, 3 });
        Check("ping: slow and lost ones are counted", r.Count == 10 && r.Slow == 2 && r.Lost == 1 && r.Worst == 250 && r.Usual == 2);
        Check("ping: a router that never answers says nothing", PingRun.Of(new List<int> { -1, -1, -1 }).Count == 0 && PingRun.Of(new List<int>()).Count == 0);
        Check("ping: one slow answer isn't a problem", !Pings(300, 2, 3, 300).Jumps && Pings(300, 20, 3, 300).Jumps);

        PingRun good = Pings(300, 0, 3, 0), bad = Pings(300, 60, 3, 280), far = Pings(120, 0, 22, 0), badFar = Pings(120, 12, 22, 400);
        PingResult wifi = Result(bad, badFar), steady = Result(good, far), isp = Result(good, badFar);
        Finding f = PingTest.Judge(wifi); Say(f);
        Check("ping words: the Wi-Fi", !f.Good && f.Title == "Your Wi-Fi makes your ping jump" && f.Text.Contains("60 of 300 were slow, the worst took 280 ms instead of 3."));
        f = PingTest.Judge(isp); Say(f);
        Check("ping words: the internet", !f.Good && f.Title == "Your ping jumps on the way to Fortnite" && f.Text.Contains("it isn't this PC"));
        f = PingTest.Judge(steady); Say(f);
        Check("ping words: steady", f.Good && f.Text == "No jumps in this test. Closest Fortnite servers: NA West, 22 ms.");
        Check("ping words: no answers", !PingTest.Judge(new PingResult()).Good);
        f = PingTest.Compare(wifi, steady); Say(f);
        Check("ping words: it helped", f.Good && f.Title == "Your ping stopped jumping in this test" && f.Text.StartsWith("Before: 20% slow, the worst 400 ms. Now: steady."));
        Check("ping words: it helped a bit", PingTest.Compare(wifi, Result(Pings(300, 10, 3, 90), far)).Title == "Your ping jumps less now");
        f = PingTest.Compare(wifi, Result(Pings(300, 55, 3, 300), far)); Say(f);
        Check("ping words: it didn't help", !f.Good && f.Title == "Your ping still jumps" && f.Text.Contains("A cable"));
        Check("ping words: steady before and after isn't a win", PingTest.Compare(steady, steady).Title == "Your ping is steady");
        Check("ping words: the wrong region", PingTest.Region(steady, "EU").Title == "Fortnite plays in Europe, but NA West is closer" && PingTest.Region(steady, "NA") == null && PingTest.Region(steady, null) == null && PingTest.Region(null, "EU") == null && PingTest.Region(steady, "XX") == null);

        DateTime boot = DateTime.UtcNow.AddHours(-1);
        Func<DateTime> real = PingTest.Started;
        PingTest.Started = () => boot;
        PingTest.Keep(wifi);
        bool early = PingTest.Kept() == null;
        boot = DateTime.UtcNow.AddMinutes(1);
        PingResult kept = PingTest.Kept();
        Check("ping: the test from before comes back after a restart, once", early && kept != null && PingTest.Compare(kept, steady).Text == PingTest.Compare(wifi, steady).Text && PingTest.Kept() == null);
        File.WriteAllText(Path.Combine(Places.DataDir, "ping-before.txt"), "1 2 x");
        Check("ping: a broken note is no answer", PingTest.Kept() == null && !File.Exists(Path.Combine(Places.DataDir, "ping-before.txt")));
        PingTest.Started = real;
        Check("Windows started a while ago, says the clock: " + real().ToString("u"), real() < DateTime.UtcNow && real() > DateTime.UtcNow.AddDays(-90));
    }

    static void LastMatchLog()
    {
        string log = Places.FortniteLog, old = Path.Combine(Path.GetDirectoryName(log), "FortniteGame-backup-2026.12.31-09.51.31.log");
        Check("no log: no last match", LastMatch.Read() == null);
        // Lines from a real log.
        const string match = "[2026.12.31-09.26.51:736][120]LogLoad: LoadMap: 34.94.230.119:9037/VKPlay/Maps/VKPlay_EmptyOcean_VolumeSupport\r\n";
        Func<string, string, string, string> stats = (at, avg, max) => "[2026.12.31-" + at + "][436]LogFortAnalyticsEvent: Display: Core.EndGamePhase_ClientMetrics PingVariance Stats: BaselinePing: 4.75 AveragePingVariance: " + avg + " MaxPingVariance: " + max + "  WorstPeriodOfPingVarianceMS: 130.68\r\n";
        const string region = "[2026.12.31-20.00.10:280][107]LogQos: Verbose: [UQosRegionManager::SetSelectedRegion] Old: \"ASIA\"  New: \"NA\"  (force? false)\r\n";
        File.WriteAllText(old, match + stats("09.10.00:000", "5.00", "900.00") + match + stats("09.36.54:752", "41.63", "744.25") + stats("09.46.54:768", "49.83", "330.25"), Encoding.UTF8);
        File.WriteAllText(log, region);
        LastMatch m = LastMatch.Read();
        Check("the last match is found in the log from before", m.When == new DateTime(2026, 12, 31, 9, 46, 54, DateTimeKind.Utc) && m.Jumps == 49.83 && m.Worst == 744.25 && m.Region == "NA");
        Console.WriteLine("  " + m.Words(new DateTime(2026, 12, 31, 12, 0, 0)));
        Check("words: the last match", m.Words(DateTime.Now).Contains("your ping jumped by 50 ms on average and 744 ms at worst"));
        File.WriteAllText(log, region + match + stats("20.30.00:000", "3.10", "20.00"));
        m = LastMatch.Read();
        Check("a newer match wins", m.Jumps == 3.1 && m.Worst == 20);
        File.WriteAllText(old, "hello\r\n"); File.WriteAllText(log, "PingVariance Stats: \r\n[20");
        m = LastMatch.Read();
        Check("a log without a match says nothing", m != null && m.Words(DateTime.Now) == "" && m.Region == null);
        File.Delete(old); File.Delete(log);
    }

    static void PingPage(string dir, string pcBefore)
    {
        PingWords();
        LastMatchLog();

        Func<string, int> real = PingTest.Ask;
        double seconds = Ui.PingSeconds;
        int asks = 0;
        bool jumpy = true;
        PingTest.Ask = host =>
        {
            int n = Interlocked.Increment(ref asks);
            if (host.StartsWith("ping-naw")) return jumpy && n % 5 == 0 ? 300 : 22;
            if (host.StartsWith("ping-")) return host.StartsWith("ping-me") ? -1 : 90;
            return jumpy && n % 5 == 0 ? 280 : 2;
        };
        Ui.PingSeconds = 1.5;
        PingResult r = PingTest.Run(1.5);
        Console.WriteLine("  this machine: " + (PingTest.Online() == null ? "no router" : PingTest.Online().NetworkInterfaceType.ToString()) + ", " + r.Home.Count + " pings home, " + r.Far.Count + " to " + r.Servers);
        Check("the test finds the closest servers", r.Servers == "NA West" && r.Region == "NA" && r.Far.Count >= 4 && r.Far.Usual == 22);

        List<Tweak> page = Tweaks.All().Where(x => x.Group == Groups.Ping && x.WhyNot() == null && !(x is PlanTweak)).ToList();
        Check("the Ping page has its four tweaks for a cable", string.Join(" ", page.Select(x => x.Id)) == "updates first card-sleep card-wait");
        PingResult before = Result(Pings(300, 60, 3, 280), Pings(120, 12, 22, 400)), after = Result(Pings(300, 0, 3, 0), Pings(120, 0, 22, 0));
        LastMatch match = new LastMatch { When = DateTime.UtcNow.AddMinutes(-20), Jumps = 49.8, Worst = 744, Region = "NA" };
        Shot(Path.Combine(dir, "19-ping.png"), 1080, 780, w => { w.Show("Ping"); w.ShowPing(null, null, match); });
        Shot(Path.Combine(dir, "19b-ping-wifi.png"), 1080, 780, w => { w.Show("Ping"); w.ShowPing(null, before, match); });
        Shot(Path.Combine(dir, "19c-ping-region.png"), 1080, 780, w => { w.Show("Ping"); w.ShowPing(null, after, new LastMatch { Region = "EU" }); });
        Shot(Path.Combine(dir, "19d-ping-small.png"), 880, 600, w => { w.Show("Ping"); w.ShowPing(null, before, match); });

        Ui ui = new Ui();
        ui.Show("Ping");
        asked = 0;
        Press(ui, "Lower my ping");
        Wait(0.3);
        Check("it says that it's testing, and can't be pressed twice", Says(ui, "Testing your ping") && Labelled(ui, "Lower my ping") == null && !((Button)ui.Window.FindName("ApplyButton")).IsEnabled);
        Wait(5);
        Check("one button turns on every ping tweak, with one question", asked == 1 && Tweaks.All().Where(x => x.Group == Groups.Ping && !(x is PlanTweak) && x.WhyNot() == null).All(x => x.IsOn()));
        Check("and nothing else", !Tweaks.All().Any(x => x.Group != Groups.Ping && new Backup().Has(x.Id)));
        Check("then it asks for a restart", Says(ui, "Restart your PC, then test again here") && Says(ui, "Restart your PC to finish.") && Labelled(ui, "Lower my ping") == null);

        // The PC has restarted, and the ping is fine now.
        Func<DateTime> started = PingTest.Started;
        PingTest.Started = () => DateTime.UtcNow.AddMinutes(1);
        jumpy = false;
        ui = new Ui();
        ui.Show("Ping");
        Check("with everything on there is only the test", Labelled(ui, "Lower my ping") == null && Labelled(ui, "Test my ping") != null);
        Press(ui, "Test my ping");
        Wait(4);
        Check("after the restart it shows before and now", Says(ui, "Your ping stopped jumping in this test") && Says(ui, "Now: steady."));
        PingTest.Started = started;
        Runner.Undo(Tweaks.All(), new Backup());
        Check("and all of it can be undone", State() == pcBefore);

        // Without anything that needs a restart, the second test comes right away.
        Func<string[], string[]> cards = Machine.CableSettings;
        Machine.CableSettings = names => new string[0];
        pc["first"] = "46"; pc["first-anywhere"] = "1";
        jumpy = true;
        ui = new Ui();
        ui.Show("Ping");
        Press(ui, "Lower my ping");
        Wait(3);
        jumpy = false;
        Wait(5);
        Check("without a restart it tests again by itself", Says(ui, "Before: ") && Says(ui, "Applied "));
        Runner.Undo(Tweaks.All(), new Backup());
        pc.Remove("first"); pc.Remove("first-anywhere");
        Machine.CableSettings = cards;
        Check("and undone again", State() == pcBefore);

        PingTest.Ask = host => -1;
        ui = new Ui();
        ui.Show("Ping");
        Press(ui, "Test my ping");
        Wait(4);
        Check("offline: it says so and doesn't crash", Says(ui, "Nothing answered the ping test"));
        PingTest.Ask = real;
        Ui.PingSeconds = seconds;
    }

    // Tweaks that do nothing in Fortnite are gone, but whoever has one on can still undo it.
    static void NotForTheGame(string pcBefore)
    {
        string[] ids = { "menus", "keyrepeat", "startupwait", "tracking", "diagnostics" };
        List<Tweak> old = Tweaks.All().Where(x => x.Retired).ToList();
        Func<Ui, int> shown = ui => old.Count(x => Inside<CheckBox>(ui.Window).Any(c => System.Windows.Automation.AutomationProperties.GetName(c) == x.Title));
        Check("tweaks that do nothing for the game are hidden", old.Select(x => x.Id).OrderBy(x => x).SequenceEqual(ids.OrderBy(x => x)) && shown(new Ui()) == 0);
        Runner.Apply(old.Where(x => x.Id == "startupwait" || x.Id == "diagnostics"), new Backup());
        Ui after = new Ui();
        Check("except for people who turned one on", shown(after) == 2);
        Named<Button>(after, "Undo Startup apps open right away").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Wait(1.5);
        Check("undo takes them away for good", shown(after) == 1);
        Runner.Undo(old, new Backup());
        Check("and everything is as before", State() == pcBefore && shown(new Ui()) == 0);
    }
}

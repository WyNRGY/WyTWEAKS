// Fortnite drops settings now and then. These tests do to the settings file what the game does.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using WyTweaks;

static partial class Tests
{
    const string Game = "/Script/FortniteGame.FortGameUserSettings";

    static List<Tweak> OpenedAgain()
    {
        List<Tweak> all = Tweaks.All();
        Backup b = new Backup();
        foreach (Tweak x in all) InGame.Recall(x, b);
        return all;
    }
    static string LostNow() { return string.Join(" ", InGame.Lost(OpenedAgain(), new Backup()).Select(x => x.Id)); }

    // Seen on a real PC: DirectX 12, windowed fullscreen at 1080p, shadows on, and no FullscreenMode line at all.
    static void GameChangesItsMind(string cfg)
    {
        Ini ini = new Ini(cfg);
        ini.Remove(Game, "FullscreenMode", false);
        foreach (string k in new[] { "LastConfirmedFullscreenMode", "PreferredFullscreenMode" }) ini.Set(Game, k, "1");
        foreach (string k in new[] { "ResolutionSizeX", "LastUserConfirmedResolutionSizeX" }) ini.Set(Game, k, "1920");
        foreach (string k in new[] { "ResolutionSizeY", "LastUserConfirmedResolutionSizeY" }) ini.Set(Game, k, "1080");
        ini.Set("D3DRHIPreference", "PreferredFeatureLevel", "sm6");
        ini.Set("ScalabilityGroups", "sg.ShadowQuality", "3");
        ini.Save();
    }

    static Button Labelled(Ui ui, string label) { return Inside<Button>(ui.Window).FirstOrDefault(x => label.Equals(x.Content)); }
    static void Press(Ui ui, string label) { Labelled(ui, label).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
    static bool Says(Ui ui, string text) { return Inside<TextBlock>(ui.Window).Any(x => x.Text.Contains(text)); }

    static void StillInTheGame(string cfg, string dir)
    {
        byte[] start = File.ReadAllBytes(cfg);
        Func<bool> realOpen = InGame.Open; Func<string> realLink = InGame.StartLink; Action<string> realLaunch = InGame.Launch;
        bool open = false;
        string started = "", link = "test:fortnite";
        InGame.Open = () => open;
        InGame.StartLink = () => link;
        InGame.Launch = l => started += l + " with [" + LostNow() + "] missing;";

        // The line for the window mode is missing: it has to be added, and undo has to take it out again.
        foreach (string id in new[] { "fn-fullscreen", "fn-stretch" })
        {
            GameChangesItsMind(cfg);
            byte[] without = File.ReadAllBytes(cfg);
            Tweak x = OpenedAgain().First(y => y.Id == id);
            bool off = x.WhyNot() == null && !x.IsOn();
            bool on = Runner.Apply(new[] { x }, new Backup())[0].Error == null && new Ini(cfg).Get(Game, "FullscreenMode") == "0" && x.IsOn();
            Ini half = new Ini(cfg); half.Remove(Game, "FullscreenMode", false); half.Save();
            bool noticed = !x.IsOn();
            Runner.Apply(new[] { x }, new Backup());
            Runner.Undo(new[] { x }, new Backup());
            Check(id + " also works when Fortnite took the FullscreenMode line out", off && on && noticed && File.ReadAllBytes(cfg).SequenceEqual(without));
            File.WriteAllBytes(cfg, start);
        }

        string[] ids = { "fn-fullscreen", "fn-stretch", "fn-perf", "fn-low" };
        List<Tweak> mine = OpenedAgain().Where(x => ids.Contains(x.Id)).ToList();
        Check("nothing turned on here: no card", InGame.Check(mine, new Backup(), null, false) == null && !Says(new Ui(), "in-game tweak"));
        mine.First(x => x.Id == "fn-stretch").Chosen = "1280x960";
        Runner.Apply(mine, new Backup());
        Check("right after applying nothing is lost", LostNow() == "" && Says(new Ui(), "Your 4 in-game tweaks are set"));
        Shot(Path.Combine(dir, "16-game-set.png"), 1080, 780, w => { });

        GameChangesItsMind(cfg);
        Check("the app notices what Fortnite dropped: " + LostNow(), LostNow() == "fn-fullscreen fn-stretch fn-perf fn-low");
        LastRun dx12 = new LastRun { Started = DateTime.UtcNow.AddMinutes(2), Rendering = "DirectX 12", Screen = "windowed fullscreen" };
        Shot(Path.Combine(dir, "17-game-lost.png"), 1080, 780, w => w.ShowRun(dx12));
        Shot(Path.Combine(dir, "17b-game-lost-small.png"), 880, 600, w => w.ShowRun(dx12));

        Ui ui = new Ui();
        Check("dropped tweaks are ticked again and say so", Says(ui, "Off again") && Named<CheckBox>(ui, "Stretched resolution").IsChecked == true && Named<RadioButton>(ui, "Stretched resolution 1280 x 960").IsChecked == true);
        Press(ui, "Put them back and start Fortnite");
        Wait(2);
        Ini ini = new Ini(cfg);
        Check("one click puts them back, with the size that was picked", LostNow() == "" && ini.Get(Game, "FullscreenMode") == "0" && ini.Get(Game, "ResolutionSizeX") == "1280" && ini.Get("D3DRHIPreference", "PreferredFeatureLevel") == "es31" && ini.Get("ScalabilityGroups", "sg.ShadowQuality") == "0");
        Check("and starts the game after that, not before", started == "test:fortnite with [] missing;");
        Check("then there is only Start Fortnite", Labelled(ui, "Start Fortnite") != null && Labelled(ui, "Put them back") == null && Labelled(ui, "Leave it like this") == null);

        // The game is open: nothing may be written until it's closed.
        open = true;
        GameChangesItsMind(cfg);
        byte[] playing = File.ReadAllBytes(cfg);
        ui = new Ui();
        ui.WatchGame(0.2);
        Wait(0.5);
        Shot(Path.Combine(dir, "18-game-open.png"), 1080, 780, w => { w.WatchGame(60); w.ShowRun(dx12); });
        Check("while it's open there is only one way to put them back", Labelled(ui, "Put them back") == null && Labelled(ui, "Put them back and start Fortnite") == null && Labelled(ui, "Start Fortnite") == null);
        List<Outcome> r = Runner.Apply(mine, new Backup());
        Check("Apply refuses while Fortnite is open", r.All(o => o.Error == "Close Fortnite first, then try again.") && File.ReadAllBytes(cfg).SequenceEqual(playing));
        Press(ui, "Put them back when I close it");
        Wait(1);
        Check("waiting changes nothing yet", File.ReadAllBytes(cfg).SequenceEqual(playing) && Says(ui, "They go back when you close Fortnite"));
        open = false;
        Wait(3);
        Check("closing the game puts them back by itself", LostNow() == "" && Says(ui, "Your 4 in-game tweaks are set"));

        // Someone likes the game's values better.
        GameChangesItsMind(cfg);
        byte[] liked = File.ReadAllBytes(cfg);
        ui = new Ui();
        Press(ui, "Leave it like this");
        Check("leaving it changes nothing and stops asking", File.ReadAllBytes(cfg).SequenceEqual(liked) && LostNow() == "" && !Says(new Ui(), "in-game tweak") && mine.All(x => new Backup().Has(x.Id)));
        Runner.Apply(mine.Where(x => x.Id == "fn-perf"), new Backup());
        Check("a tweak that is applied again counts again", InGame.Mine(OpenedAgain(), new Backup()).Single().Id == "fn-perf");
        Runner.Undo(OpenedAgain(), new Backup());
        ini = new Ini(cfg);
        Check("undo still ends at the values from before the first time", ini.Get(Game, "FullscreenMode") == "2" && ini.Get(Game, "ResolutionSizeX") == "900" && ini.Get("D3DRHIPreference", "PreferredFeatureLevel") == "sm6" && !ids.Any(new Backup().Has));
        File.WriteAllBytes(cfg, start);

        // Version 1.4 didn't write down which size was picked. Then it's the usual one.
        Runner.Apply(OpenedAgain().Where(x => x.Id == "fn-stretch"), new Backup());
        Backup old = new Backup(); foreach (string note in new[] { "chosen", "when" }) old.Drop("fn-stretch", note); old.Save();
        bool kept = LostNow() == "";
        GameChangesItsMind(cfg);
        Check("tweaks from version 1.4 are watched too", kept && LostNow() == "fn-stretch");
        link = null;
        ui = new Ui();
        Check("no start button when Epic's launcher doesn't know the game", Labelled(ui, "Put them back") != null && Labelled(ui, "Put them back and start Fortnite") == null);
        Press(ui, "Put them back");
        Wait(2);
        Check("and they go back as well", LostNow() == "" && new Ini(cfg).Get(Game, "ResolutionSizeX") == "1440" && started.Split(';').Length == 2);
        Runner.Undo(OpenedAgain(), new Backup());
        File.WriteAllBytes(cfg, start);

        InGame.Open = realOpen; InGame.StartLink = realLink; InGame.Launch = realLaunch;
        GameLog();
        InWords();
    }

    static void GameLog()
    {
        string log = Places.FortniteLog;
        // Lines from a real log. The first ones have no time in front of them.
        Func<string, string, string> text = (rhi, mode) =>
            "\uFEFFLog file open, 12/31/26 01:23:55\r\nLogRHI: Using Default RHI: D3D12\r\nLogRHI: Checking if RHI D3D12 with Feature Level SM6 is supported by your system.\r\nLogRHI: RHI " + rhi + " is supported and will be used.\r\n" +
            "[2026.12.31-09.23.56:583][  0]LogConfig: Set CVar [[r.SkyLight.CubemapMaxResolution:128]]\r\n[2026.12.31-09.24.06:032][ 36]LogConsoleResponse: User settings details:\r\n" +
            "- Resolution: 0x0@120.0Hz at 75.0% 3D Resolution\r\n- Fullscreen mode: " + mode + ", VSync: 0\r\n- Motion blur: 0, RHIT: 1\r\n";
        Check("no log: no answer and no crash", InGame.ReadLog(log) == null);
        File.WriteAllText(log, text("D3D12 with Feature Level SM6", "WindowedFullscreen"), Encoding.UTF8);
        LastRun run;
        // The game itself has the file open for writing.
        using (FileStream busy = new FileStream(log, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) run = InGame.ReadLog(log);
        Check("the game's log is understood, also while it's open", run != null && run.Rendering == "DirectX 12" && run.Screen == "windowed fullscreen" && run.Started == new DateTime(2026, 12, 31, 9, 23, 56, DateTimeKind.Utc));
        File.WriteAllText(log, text("D3D11 with Feature Level ES3_1", "Fullscreen"));
        run = InGame.ReadLog(log);
        Check("Performance mode and real fullscreen", run.Rendering == InGame.Fast && run.Screen == InGame.Full);
        File.WriteAllText(log, text("D3D99 with Feature Level XX", "Sideways"));
        Check("a log it doesn't understand is no answer", InGame.ReadLog(log) == null);
        File.WriteAllText(log, "[20\r\n[2026.12.31-\r\nhello");
        Check("a broken log is no answer", InGame.ReadLog(log) == null);
        File.Delete(log);
    }

    static void InWords()
    {
        DateTime early = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc), late = early.AddDays(7);
        Func<string, string, LastRun> ran = (r, s) => new LastRun { Started = late, Rendering = r, Screen = s };
        List<string> none = new List<string>(), two = new List<string> { "Real fullscreen", "Low graphics" };
        Finding f = InGame.Judge(6, two, ran("DirectX 12", "windowed fullscreen"), true, true, early, false);
        Console.WriteLine("  " + f.Title + ": " + f.Text);
        Check("words: dropped", !f.Good && f.Title == "2 of your 6 in-game tweaks are off again" && f.Text.StartsWith("Real fullscreen, Low graphics. ") && f.Text.EndsWith("DirectX 12, windowed fullscreen."));
        f = InGame.Judge(6, none, ran(InGame.Fast, InGame.Full), true, true, early, true);
        Console.WriteLine("  " + f.Title + ": " + f.Text);
        Check("words: working", f.Good && f.Title == "Your 6 in-game tweaks are working" && f.Text.EndsWith("Performance mode, fullscreen."));
        Check("words: applied after the last start says nothing about it yet", InGame.Judge(1, none, ran("DirectX 12", null), true, true, late.AddHours(1), false).Title == "Your in-game tweak is set"
            && InGame.Judge(2, none, null, true, true, early, true).Text == "Restart Fortnite to use them.");
        Check("words: the setting is there but the game does something else", InGame.Judge(2, none, ran("DirectX 12", InGame.Full), true, true, early, false).Title == "Fortnite doesn't use Performance mode"
            && InGame.Judge(2, none, ran(InGame.Fast, "windowed fullscreen"), true, true, early, false).Title == "Fortnite doesn't use real fullscreen");
        Check("words: what nobody asked for isn't wrong", InGame.Judge(2, none, ran("DirectX 12", "a window"), false, false, early, false).Good && InGame.Judge(2, none, ran(null, InGame.Full), true, true, early, false).Good);
        DateTime now = new DateTime(2026, 12, 31, 1, 30, 0);
        Check("words: times", InGame.At(now.AddMinutes(-6), now) == "today at 01:24" && InGame.At(now.AddHours(-2), now) == "yesterday at 23:30" && InGame.At(new DateTime(2026, 12, 29, 0, 12, 0), now) == "29 December at 00:12");
    }
}

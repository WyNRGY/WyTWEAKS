// Runs the real tweak code against a throwaway registry branch and a copy of the Fortnite config.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WyTweaks;

static class Tests
{
    static int bad;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "pass  " : "FAIL  ") + name); if (!ok) bad++; }
    const string Root = @"Software\WyTWEAKS-Test\";

    static void Put(string path, string name, object v)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Root + path)) k.SetValue(name, v);
    }
    static object Get(string path, string name)
    {
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Root + path)) return k == null ? null : k.GetValue(name);
    }

    [STAThread]
    static int Main(string[] a)
    {
        string dir = a[0], real = a[1], cfg = Path.Combine(dir, "GameUserSettings.ini");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        Registry.CurrentUser.DeleteSubKeyTree(Root.TrimEnd('\\'), false);
        File.Copy(real, cfg);
        Places.RegistryPrefix = Root; Places.LiveSystem = false;
        Places.DataDir = Path.Combine(dir, "data"); Places.FortniteConfig = cfg;
        Places.Desktop = dir; Places.StartupFolder = Path.Combine(dir, "startup");
        Checkup.Gpus = new List<string> { "NVIDIA GeForce RTX 4070" };
        byte[] before = File.ReadAllBytes(cfg);

        // A pretend PC: a 240 Hz monitor on 60 Hz, an NVIDIA card and GPU scheduling off.
        int hz = 60; string nvidia = "none", scheduling = "none";
        Machine.Mode = () => { DisplayMode d = Native.CurrentMode(); d.Hz = hz; return d; };
        Machine.BestHz = () => 240; Machine.SetHz = v => hz = v;
        Machine.ReadNvidia = () => nvidia; Machine.WriteNvidia = v => nvidia = v;
        Machine.Scheduling = () => new GpuScheduling { Saved = scheduling, Supported = true }; Machine.WriteScheduling = v => scheduling = v;
        Machine.HasUefi = () => true;

        const string dx = @"Software\Microsoft\DirectX\UserGpuPreferences", mouse = @"Control Panel\Mouse",
                     sticky = @"Control Panel\Accessibility\StickyKeys", bar = @"Software\Microsoft\GameBar", dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
        Put(dx, "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=0;AutoHDREnable=0;");
        Put(mouse, "MouseSpeed", "1"); Put(mouse, "MouseThreshold1", "6");      // Threshold2 is missing on purpose
        Put(sticky, "Flags", "511"); Put(bar, "AutoGameModeEnabled", 0); Put(dvr, "HistoricalCaptureEnabled", 1);

        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Put(run, "Steam", "\"" + notepad + "\" -silent"); Put(run, "SomeAutoLaunch_1361BA3A076FE12E", notepad); Put(run, "Gone", @"C:\nope\gone.exe /x");
        Put(approved + "Run", "Steam", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        Directory.CreateDirectory(Places.StartupFolder); File.WriteAllText(Path.Combine(Places.StartupFolder, "My tool.lnk"), ""); File.WriteAllText(Path.Combine(Places.StartupFolder, "desktop.ini"), "");

        Backup b = new Backup();
        List<Tweak> all = Tweaks.All();
        // These two change the real power plan, so they are tested with the real app instead.
        List<Tweak> t = all.Where(x => x.Id != "power" && x.Id != "usb" && (x.Id.StartsWith("fn-") || x.WhyNot() == null)).ToList();
        foreach (string g in new[] { Groups.Fortnite, Groups.Windows, Groups.Startup }) Console.WriteLine("  " + g + ": " + t.Count(x => x.Group == g) + " usable here");
        Check("every tweak has its own id, a title and a description", all.Select(x => x.Id).Distinct().Count() == all.Count && all.All(x => x.Title.Length > 0 && x.Detail.Length > 0 && x.Group != null));
        Check("all nine Fortnite tweaks work with this file", t.Count(x => x.Id.StartsWith("fn-") && x.WhyNot() == null) == 9);
        Check("monitor, NVIDIA and GPU scheduling can be changed here", new[] { "hz", "nvidia", "scheduling" }.All(id => t.Any(x => x.Id == id)));
        Check("startup apps are found, with readable names", t.Count(x => x.Group == Groups.Startup) == 4 && t.Any(x => x.Title == "Steam") && t.Any(x => x.Title == "My tool") && !t.Any(x => x.Title.Contains("1361BA")));
        Check("startup apps are never picked for you", t.Where(x => x.Group == Groups.Startup).All(x => !x.Recommended));
        foreach (Tweak x in t.Where(x => x.IsOn())) Console.WriteLine("  on: " + x.Id);
        Check("nothing is on at the start", t.All(x => !x.IsOn()));
        Shot(Path.Combine(dir, "1-fortnite.png"), 1080, 780, w => { });
        Shot(Path.Combine(dir, "2-windows.png"), 1080, 780, w => w.Show("Windows"));
        Shot(Path.Combine(dir, "3-startup.png"), 1080, 780, w => w.Show("Startup"));
        Shot(Path.Combine(dir, "4-pc.png"), 1080, 780, w =>
        {
            w.ShowFindings(new List<Finding>
            {
                Checkup.JudgeRam(3600, 34, "UD5-5200", 4),
                Checkup.Run().First(f => f.Title == "Monitor"), Checkup.Run().First(f => f.Title == "Fortnite rendering"),
                new Finding { Title = "Internet", Text = "On Wi-Fi, 72 Mbps link. A cable gives the steadiest ping. No cable? Join your router's 5 GHz network.", Guide = "internet", OpenLabel = "Open the Wi-Fi list", OpenWhat = "ms-availablenetworks:" },
                Checkup.JudgeDriver(new DateTime(2025, 3, 1), new DateTime(2026, 1, 1)),
                new Finding { Title = "Background apps", Text = "Close what you don't need: chrome (2.1 GB), Discord (0.8 GB).", Guide = "startup", Close = new List<string> { "chrome", "Discord" } }
            });
            w.Show("Pc");
        });
        Shot(Path.Combine(dir, "5-guide.png"), 1080, 780, w => w.OpenGuide("ram"));
        Shot(Path.Combine(dir, "6-left-alone.png"), 1080, 780, w => { w.OpenGuide("left-alone"); ((System.Windows.Controls.ScrollViewer)w.Window.FindName("GuidesPage")).ScrollToEnd(); });
        Shot(Path.Combine(dir, "10-ask-bios.png"), 1080, 780, w => { w.Show("Pc"); w.AskBios(); });
        Shot(Path.Combine(dir, "11-ask-hz.png"), 1080, 780, w => { w.Show("Windows"); w.ConfirmPicture(t.First(x => x.Id == "hz"), 15); });
        List<Outcome> r = Runner.Apply(t, b);
        foreach (Outcome o in r.Where(o => o.Error != null)) Console.WriteLine("  " + o.Tweak.Id + ": " + o.Error);
        Check("every tweak applies", r.Count == t.Count && r.All(o => o.Error == null) && t.All(x => x.IsOn()));
        Check("other DirectX options are kept", (string)Get(dx, "DirectXUserGlobalSettings") == "SwapEffectUpgradeEnable=1;AutoHDREnable=0;");
        Check("only the Sticky Keys shortcut bit changes", (string)Get(sticky, "Flags") == "507");

        Ini ini = new Ini(cfg);
        const string m = "/Script/FortniteGame.FortGameUserSettings";
        DisplayMode screen = Native.CurrentMode();
        Check("window became fullscreen at " + screen.Width + "x" + screen.Height, screen.Width > 0 && ini.Get(m, "FullscreenMode") == "0" && ini.Get(m, "ResolutionSizeX") == screen.Width.ToString() && ini.Get(m, "ResolutionSizeY") == screen.Height.ToString());
        Check("Reflex on + Boost, no FPS limit, counter on", ini.Get(m, "LatencyTweak2") == "2" && ini.Get(m, "bEnableDLSSFrameGeneration") == "False" && ini.Get(m, "FrameRateLimit") == "0.000000" && ini.Get(m, "bShowFPS") == "True");
        Check("Performance mode, 240 Hz, card at full speed, GPU scheduling", ini.Get("D3DRHIPreference", "PreferredFeatureLevel") == "es31" && hz == 240 && nvidia == "1" && scheduling == "2");
        Check("low graphics, foliage left alone", ini.Get(m, "bShowGrass") == "False" && ini.Get("ScalabilityGroups", "sg.ShadowQuality") == "0" && ini.Get("ScalabilityGroups", "sg.TextureQuality") == "0" && ini.Get("ScalabilityGroups", "sg.FoliageQuality") == "2");
        byte[] steam = (byte[])Get(approved + "Run", "Steam");
        Check("stopped startup apps look like Task Manager did it", steam.Length == 12 && steam[0] == 3 && Get(approved + "StartupFolder", "My tool.lnk") != null);
        Shot(Path.Combine(dir, "7-after-fortnite.png"), 1080, 780, w => { });
        Shot(Path.Combine(dir, "8-after-windows.png"), 1080, 780, w => w.Show("Windows"));
        string[] x1 = File.ReadAllLines(cfg), x0 = File.ReadAllLines(real);
        int diff = x0.Zip(x1, (p, q) => p == q ? 0 : 1).Sum();
        Check("no lines added or removed; changed lines: " + diff, x0.Length == x1.Length);

        Runner.Apply(t, b);                                     // applying twice must keep the first original
        Backup reopened = new Backup();                         // undo after the app was closed and opened again
        r = Runner.Undo(t, reopened);
        Check("undo reports no errors", r.All(o => o.Error == null));
        Check("Fortnite config is byte for byte the original", File.ReadAllBytes(cfg).SequenceEqual(before));
        Check("registry is back", (string)Get(mouse, "MouseSpeed") == "1" && (string)Get(mouse, "MouseThreshold1") == "6" && Get(mouse, "MouseThreshold2") == null
            && (string)Get(sticky, "Flags") == "511" && (int)Get(bar, "AutoGameModeEnabled") == 0 && (int)Get(dvr, "HistoricalCaptureEnabled") == 1
            && (string)Get(dx, "DirectXUserGlobalSettings") == "SwapEffectUpgradeEnable=0;AutoHDREnable=0;"
            && ((byte[])Get(approved + "Run", "Steam"))[0] == 2 && Get(approved + "Run", "Gone") == null);
        Check("monitor, NVIDIA and GPU scheduling are back", hz == 60 && nvidia == "none" && scheduling == "none");
        Check("backup is empty after undo", t.All(x => !new Backup().Has(x.Id)));

        // Version 1.0 switched Reflex on as part of the fullscreen tweak. Undo has to end at the value from before 1.0.
        ini = new Ini(cfg); ini.Set(m, "LatencyTweak2", "1"); ini.Save();
        Backup old = new Backup(); old.Remember("fn-fullscreen", m + "|LatencyTweak2", "0"); old.Save();
        Runner.Apply(t.Where(x => x.Id == "fn-reflex"), new Backup());
        Runner.Undo(t, new Backup());
        Check("undo reaches past version 1.0", new Ini(cfg).Get(m, "LatencyTweak2") == "0");

        Checkup.Gpus = new List<string> { "AMD Radeon RX 7600" };
        Check("no Reflex tweak without an NVIDIA card", t.First(x => x.Id == "fn-reflex").WhyNot() != null);
        Checkup.Gpus = new List<string> { "NVIDIA GeForce RTX 4070" };

        // Stretched fullscreen resolutions stay; read-only configs work and stay read-only.
        ini = new Ini(cfg);
        ini.Set(m, "FullscreenMode", "1"); ini.Set(m, "ResolutionSizeX", "1440"); ini.Save();
        File.SetAttributes(cfg, File.GetAttributes(cfg) | FileAttributes.ReadOnly);
        r = Runner.Apply(t.Where(x => x.Id == "fn-fullscreen"), new Backup());
        ini = new Ini(cfg);
        Check("stretched resolution is kept", r[0].Error == null && ini.Get(m, "FullscreenMode") == "0" && ini.Get(m, "ResolutionSizeX") == "1440");
        Check("read-only flag is kept", (File.GetAttributes(cfg) & FileAttributes.ReadOnly) != 0);
        File.SetAttributes(cfg, FileAttributes.Normal);

        string utf16 = Path.Combine(dir, "u16.ini");
        File.WriteAllText(utf16, "[A]\r\nk=1\r\n[B]\r\nk=2\r\n", System.Text.Encoding.Unicode);
        Ini u = new Ini(utf16); u.Set("B", "k", "3"); u.Save();
        Check("UTF-16 files and same key in two sections", File.ReadAllText(utf16) == "[A]\r\nk=1\r\n[B]\r\nk=3\r\n");

        MissingLines(cfg, t.First(x => x.Id == "fn-perf"), before);
        SaferThings(t, () => hz, v => hz = v, () => scheduling);

        File.Move(cfg, cfg + ".gone");
        Check("PC without Fortnite: tweaks say why, no crash", t.Where(x => x.Id.StartsWith("fn-")).All(x => x.WhyNot() != null) && Checkup.Run().Count > 0);
        Shot(Path.Combine(dir, "9-no-fortnite-small.png"), 880, 600, w => { });
        File.Move(cfg + ".gone", cfg);

        Check("RAM: 5200 kit at 3600 is flagged", !Checkup.JudgeRam(3600, 34, "UD5-5200", 4).Good);
        Check("RAM: 6000 kit at 6000 is fine", Checkup.JudgeRam(6000, 34, "F5-6000J3038F16G", 2).Good);
        Check("RAM: DDR4 3200 kit at 2133 is flagged", !Checkup.JudgeRam(2133, 26, "CMK16GX4M2B3200C16", 2).Good);
        Check("RAM: soldered laptop memory is skipped", Checkup.JudgeRam(6400, 35, "X", 4) == null);

        Check("driver from last year is flagged, last month's isn't", !Checkup.JudgeDriver(new DateTime(2025, 3, 1), new DateTime(2026, 1, 1)).Good && Checkup.JudgeDriver(new DateTime(2025, 12, 1), new DateTime(2026, 1, 1)).Good);
        List<string> ids = Guides.All().Select(g => g.Id).ToList();
        Check("every Show me how button has its guide", new[] { "ram", "internet", "driver" }.All(ids.Contains));
        Check("RAM: after the BIOS it says if it worked", Checkup.AfterBios(Checkup.JudgeRam(5200, 34, "UD5-5200", 4), 3600, 5200).Text.StartsWith("It worked. Runs at 5200 instead of 3600")
            && Checkup.AfterBios(Checkup.JudgeRam(3600, 34, "UD5-5200", 4), 3600, 3600).Text.StartsWith("Still at 3600"));
        Check("RAM: the BIOS button only shows when the RAM is slow", Checkup.JudgeRam(3600, 34, "UD5-5200", 4).FixId == "bios" && Checkup.JudgeRam(6000, 34, "F5-6000J3038F16G", 2).FixId == null);
        Console.WriteLine("  this PC: " + Checkup.Specs());
        Updates(dir);
        Registry.CurrentUser.DeleteSubKeyTree(Root.TrimEnd('\\'), false);
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED");
        return bad;
    }

    // Fortnite doesn't always write the rendering mode. Adding it and taking it out again must leave no trace.
    static void MissingLines(string cfg, Tweak perf, byte[] original)
    {
        const string section = "D3DRHIPreference", key = "PreferredFeatureLevel";
        Encoding latin = Encoding.GetEncoding(28591);
        string all = latin.GetString(original), line = key + "=sm6";
        string head = "[" + section + "]";
        int at = all.IndexOf(head), end = all.IndexOf("\n", all.IndexOf(line)) + 1;
        if (end == 0) end = all.Length;
        var files = new Dictionary<string, byte[]>
        {
            { "the whole section", latin.GetBytes(all.Remove(at, end - at)) },
            { "only the line", latin.GetBytes(all.Replace(line, "PreferredRHI=dx12")) },
            { "the section, in a UTF-16 file", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("[A]\r\nk=1")).ToArray() },
            { "the section, in a file without a last new line", latin.GetBytes("[A]\nk=1") },
            { "the line, right at the end", latin.GetBytes("[A]\r\nk=1\r\n[" + section + "]") },
            { "everything", new byte[0] }
        };
        foreach (KeyValuePair<string, byte[]> f in files)
        {
            File.WriteAllBytes(cfg, f.Value);
            bool off = perf.WhyNot() == null && !perf.IsOn();
            List<Outcome> r = Runner.Apply(new[] { perf }, new Backup());
            bool on = r[0].Error == null && new Ini(cfg).Get(section, key) == "es31";
            if (f.Value.Length > 0) on &= File.ReadAllLines(cfg)[0].TrimEnd() == FirstLine(f.Value);
            Runner.Undo(new[] { perf }, new Backup());
            Check("missing " + f.Key + ": added, then gone without a trace", off && on && File.ReadAllBytes(cfg).SequenceEqual(f.Value));
        }
        // The game rewrites the file while the tweak is on: only our line may go.
        File.WriteAllText(cfg, "[A]\r\nk=1\r\n");
        Runner.Apply(new[] { perf }, new Backup());
        File.WriteAllText(cfg, "[A]\r\nk=2\r\n\r\n[" + section + "]\r\n" + key + "=es31\r\nPreferredRHI=dx12\r\n");
        Runner.Undo(new[] { perf }, new Backup());
        Check("what Fortnite wrote itself stays", File.ReadAllText(cfg) == "[A]\r\nk=2\r\n\r\n[" + section + "]\r\nPreferredRHI=dx12\r\n");
        File.WriteAllBytes(cfg, original);
    }

    static string FirstLine(byte[] file)
    {
        using (StreamReader s = new StreamReader(new MemoryStream(file))) return s.ReadLine().TrimEnd();
    }

    static void SaferThings(List<Tweak> t, Func<int> hz, Action<int> setHz, Func<string> scheduling)
    {
        Tweak monitor = t.First(x => x.Id == "hz"), gpu = t.First(x => x.Id == "scheduling");

        Ui ui = new Ui();
        Runner.Apply(new[] { monitor }, new Backup());
        ui = new Ui();      // opened after the change, so its undo knows the old value
        ui.ConfirmPicture(monitor, 1);
        bool changed = hz() == 240;
        Wait(3);
        Check("no answer about the picture: the old Hz come back", changed && hz() == 60 && !new Backup().Has("hz"));
        Runner.Apply(new[] { monitor }, new Backup());
        ui = new Ui();
        ui.ConfirmPicture(monitor, 1);
        ((System.Windows.Controls.Button)ui.Window.FindName("AskYes")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Wait(3);
        Check("Keep it: the new Hz stay", hz() == 240 && new Backup().Has("hz"));
        Runner.Undo(new[] { monitor }, new Backup());

        Action<string> normal = Machine.WriteScheduling;
        Machine.WriteScheduling = v => { throw new InvalidOperationException("no permission"); };
        List<Outcome> r = Runner.Apply(new[] { gpu }, new Backup());
        Check("no permission: says so, changes nothing, nothing to undo", r[0].Error == "no permission" && !new Backup().Has("scheduling"));
        Machine.WriteScheduling = normal;
        Runner.Apply(new[] { gpu }, new Backup());
        Machine.WriteScheduling = v => { throw new InvalidOperationException("no permission"); };
        r = Runner.Undo(new[] { gpu }, new Backup());
        Check("no permission for undo: it can be undone later", r[0].Error == "no permission" && new Backup().Has("scheduling"));
        Machine.WriteScheduling = normal;
        Runner.Undo(new[] { gpu }, new Backup());
        Check("and then it is", scheduling() == "none");

        // Never call Do with only --admin-bios here: that restarts this machine.
        Check("the admin part refuses anything it doesn't know", new[] { new[] { "--admin-gpu" }, new[] { "--admin-gpu", "9" }, new[] { "--admin-gpu", "2", "x" }, new[] { "--admin-bios", "x" }, new[] { "--admin-else" } }.All(x => Admin.Do(x) == 2));

        const string once = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        bool failed = false;
        try { BiosTrip.Go(() => { throw new InvalidOperationException(); }); } catch (InvalidOperationException) { failed = true; }
        Check("BIOS restart refused: nothing left behind", failed && Get(once, "WyTWEAKS") == null && !File.Exists(Path.Combine(Places.DataDir, "ram-before.txt")));
        BiosTrip.Go(() => { });
        string start = Get(once, "WyTWEAKS") as string;
        Check("after the BIOS the app opens by itself, once", start != null && start.EndsWith("\" --after-bios") && File.Exists(Path.Combine(Places.DataDir, "ram-before.txt")));
        File.Delete(Path.Combine(Places.DataDir, "ram-before.txt"));

        System.Diagnostics.Process.Start("notepad.exe");
        for (int i = 0; i < 40 && !Apps.HasWindow("notepad"); i++) Thread.Sleep(250);
        bool open = Apps.HasWindow("notepad");
        Check("an app can be closed politely", open && Apps.Close("notepad") && !Apps.HasWindow("notepad"));
    }

    /// <summary>Lets the window work for a few seconds.</summary>
    static void Wait(double seconds)
    {
        DispatcherFrame frame = new DispatcherFrame();
        DispatcherTimer stop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        stop.Tick += delegate { stop.Stop(); frame.Continue = false; };
        stop.Start();
        Dispatcher.PushFrame(frame);
    }

    // A pretend GitHub on this machine, so good and bad downloads can both be tried.
    static void Updates(string dir)
    {
        const string site = "http://localhost:8124/";
        byte[] good = Encoding.ASCII.GetBytes("new version"), bad = Encoding.ASCII.GetBytes("something else");
        string sha; using (SHA256 h = SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(good)).Replace("-", "").ToLowerInvariant();
        byte[] sent = bad;
        HttpListener web = new HttpListener(); web.Prefixes.Add(site); web.Start();
        Thread server = new Thread(() =>
        {
            try
            {
                while (true)
                {
                    HttpListenerContext c = web.GetContext();
                    byte[] a = c.Request.Url.AbsolutePath == "/latest/download/update.txt" ? Encoding.ASCII.GetBytes("2.0.0\n" + sha + "\n")
                             : c.Request.Url.AbsolutePath == "/download/v2.0.0/WyTWEAKS.exe" ? sent : null;
                    if (a == null) c.Response.StatusCode = 404; else c.Response.OutputStream.Write(a, 0, a.Length);
                    c.Response.Close();
                }
            }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
        });
        server.IsBackground = true; server.Start();

        string exe = Path.Combine(dir, "App.exe"); File.WriteAllText(exe, "old version");
        Release r = Updater.Newer(site, new Version(1, 1, 0));
        Check("a newer version is offered", r != null && r.Version == new Version(2, 0, 0) && r.Sha256 == sha);
        Check("the same or an older version is not", Updater.Newer(site, new Version(2, 0, 0)) == null && Updater.Newer(site, new Version(2, 0, 1)) == null);
        string error = null;
        try { Updater.Install(r, site, exe); } catch (Exception e) { error = e.Message; }
        Check("a wrong download is refused and nothing changes", error != null && File.ReadAllText(exe) == "old version" && !File.Exists(exe + ".old") && !File.Exists(exe + ".new"));
        sent = good;
        Updater.Install(r, site, exe);
        Check("a right download replaces the app", File.ReadAllText(exe) == "new version" && File.Exists(exe + ".old"));
        Check("the old version is cleaned up", Updater.CleanUp(exe) && !File.Exists(exe + ".old") && !Updater.CleanUp(exe));
        web.Close();
        foreach (string junk in new[] { "", "hello", "1.2\n" + sha, "1.2.3\n" + sha.Substring(1), "../../x\n" + sha })
        {
            bool refused = false;
            try { Updater.Parse(junk); } catch (InvalidDataException) { refused = true; }
            if (!refused) Check("junk is refused: " + junk, false);
        }
    }

    static void Shot(string file, int w, int h, Action<Ui> prepare)
    {
        Ui ui = new Ui();
        ui.ShowFindings(Checkup.Run());
        prepare(ui);
        Window win = ui.Window;
        FrameworkElement c = (FrameworkElement)win.Content;
        win.Content = null;
        System.Windows.Controls.Border host = new System.Windows.Controls.Border { Background = win.Background, Child = c, Width = w, Height = h, Resources = win.Resources };
        System.Windows.Documents.TextElement.SetFontFamily(host, win.FontFamily);
        System.Windows.Documents.TextElement.SetFontSize(host, win.FontSize);
        System.Windows.Documents.TextElement.SetForeground(host, win.Foreground);
        host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h)); host.UpdateLayout();
        host.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
        host.UpdateLayout();
        RenderTargetBitmap rt = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rt.Render(host);
        PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(rt));
        using (FileStream f = File.Create(file)) e.Save(f);
    }
}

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

static partial class Tests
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

    static readonly Dictionary<uint, string> nvidia = new Dictionary<uint, string>();
    static readonly Dictionary<string, string> pc = new Dictionary<string, string>
    {
        { "reserve", "20" }, { "faststart", "1" }, { "card-0001-*EEE", "1" }, { "card-0001-PowerSavingMode", "2" }, { "card-0001-*InterruptModeration", "1" }
    };
    static int asked;   // how often Windows would have asked for permission
    static void WritePc(string[] parts)
    {
        asked++;
        foreach (string part in parts)
        {
            if (!SystemSettings.Known(part)) throw new InvalidOperationException("not on the list: " + part);
            int cut = part.LastIndexOf('=');
            if (part.Substring(cut + 1) == "none") pc.Remove(part.Substring(0, cut)); else pc[part.Substring(0, cut)] = part.Substring(cut + 1);
        }
    }
    static string State()
    {
        return string.Join(" ", pc.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)) + " | " +
               string.Join(" ", nvidia.OrderBy(x => x.Key).Select(x => x.Key.ToString("X8") + "=" + x.Value));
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

        // A pretend PC: a 240 Hz monitor on 60 Hz, an NVIDIA card, and a network card with two ways to sleep.
        int hz = 60;
        Machine.Mode = () => { DisplayMode d = Native.CurrentMode(); d.Hz = hz; return d; };
        Machine.BestHz = () => 240; Machine.SetHz = v => hz = v;
        Machine.ReadNvidia = id => nvidia.ContainsKey(id) ? nvidia[id] : "none";
        Machine.WriteNvidia = v => { foreach (var x in v) if (x.Value == "none") nvidia.Remove(x.Key); else nvidia[x.Key] = x.Value; };
        Machine.Scheduling = () => new GpuScheduling { Supported = true };
        Machine.ReadSystem = id => pc.ContainsKey(id) ? pc[id] : "none";
        Machine.WriteSystem = WritePc;
        Machine.CableSettings = names => names.Where(n => n == "*EEE" || n == "PowerSavingMode" || n == "*InterruptModeration").Select(n => "card-0001-" + n).ToArray();
        Checkup.Cpu = "AMD Ryzen 7 7700X 8-Core Processor";
        string pcBefore = State();
        Machine.HasUefi = () => true;
        Machine.CardMemory = () => new[] { 12282, 256 };
        Machine.Stretched = () => Native.Narrow(Modes(240, "800x600 1024x768 1280x720 1280x960 1280x1024 1440x1080 1680x1050 1920x1080"), Mode(1920, 1080, 240));
        Places.LocalData = Path.Combine(dir, "local"); Places.LocalLow = Path.Combine(dir, "low"); Places.FortniteLog = Path.Combine(dir, "FortniteGame.log");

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
        // These change the real power plan, so they are tested with the real app instead.
        List<Tweak> t = all.Where(x => !(x is PowerPlanTweak) && !(x is PlanTweak) && x.Group != Groups.Potato && (x.Id.StartsWith("fn-") || x.WhyNot() == null)).ToList();
        List<Tweak> potato = all.Where(x => x.Group == Groups.Potato).ToList(), deep = t.Where(x => x is SystemTweak).ToList();
        foreach (string g in Groups.All) Console.WriteLine("  " + g + ": " + all.Count(x => x.Group == g && x.WhyNot() == null) + " usable here of " + all.Count(x => x.Group == g));
        Check("every tweak has its own id, a title and a description", all.Select(x => x.Id).Distinct().Count() == all.Count && all.All(x => x.Title.Length > 0 && x.Detail.Length > 0 && x.Group != null));
        Check("all ten Fortnite tweaks work with this file", t.Count(x => x.Id.StartsWith("fn-") && x.WhyNot() == null) == 10);
        Check("monitor and NVIDIA can be changed here", new[] { "hz", "nvidia", "nvidia-filter", "nvidia-hz", "startupwait" }.All(id => t.Any(x => x.Id == id)));
        Check("all twelve tweaks that need permission are there, and never picked for you", deep.Count == 12 && deep.All(x => !x.Recommended && (x.Group == Groups.System || x.Group == Groups.Ping)));
        Check("potato mode is there, and never picked for you", potato.Count == 4 && potato.All(x => x.WhyNot() == null && !x.Recommended && !x.IsOn()));
        Check("startup apps are found, with readable names", t.Count(x => x.Group == Groups.Startup) == 4 && t.Any(x => x.Title == "Steam") && t.Any(x => x.Title == "My tool") && !t.Any(x => x.Title.Contains("1361BA")));
        Check("startup apps are never picked for you", t.Where(x => x.Group == Groups.Startup).All(x => !x.Recommended));
        foreach (Tweak x in t.Where(x => x.IsOn())) Console.WriteLine("  on: " + x.Id);
        Check("nothing is on at the start", t.All(x => !x.IsOn()));
        Shot(Path.Combine(dir, "1-fortnite.png"), 1080, 780, w => { });
        Shot(Path.Combine(dir, "1b-fortnite-more.png"), 1080, 780, w => ((System.Windows.Controls.ScrollViewer)w.Window.FindName("FortnitePage")).ScrollToEnd());
        Shot(Path.Combine(dir, "2-windows.png"), 1080, 780, w => w.Show("Windows"));
        Shot(Path.Combine(dir, "2b-potato.png"), 1080, 780, w => w.Show("Potato"));
        Shot(Path.Combine(dir, "2c-system.png"), 1080, 780, w => w.Show("System"));
        Shot(Path.Combine(dir, "2d-system-more.png"), 1080, 780, w => { w.Show("System"); ((System.Windows.Controls.ScrollViewer)w.Window.FindName("SystemPage")).ScrollToEnd(); });
        Shot(Path.Combine(dir, "3-startup.png"), 1080, 780, w => w.Show("Startup"));
        Shot(Path.Combine(dir, "4-pc.png"), 1080, 780, w =>
        {
            w.ShowFindings(new List<Finding>
            {
                Checkup.JudgeRam(3600, 34, "UD5-5200", 4),
                Checkup.Run().First(f => f.Title == "Monitor"), Checkup.Run().First(f => f.Title == "Fortnite rendering"),
                new Finding { Title = "Internet", Text = "On Wi-Fi, 72 Mbps link. A cable gives the steadiest ping. No cable? Join your router's 5 GHz network.", Guide = "internet", OpenLabel = "Open the Wi-Fi list", OpenWhat = "ms-availablenetworks:" },
                Checkup.JudgeDriver(new DateTime(2025, 3, 1), new DateTime(2026, 1, 1)),
                Checkup.JudgeBar("NVIDIA GeForce RTX 4070", new[] { 12282, 256 }, false),
                new Finding { Title = "Background apps", Text = "Close what you don't need: chrome (2.1 GB), Discord (0.8 GB).", Guide = "startup", Close = new List<string> { "chrome", "Discord" } }
            });
            w.Show("Pc");
        });
        Shot(Path.Combine(dir, "5-guide.png"), 1080, 780, w => w.OpenGuide("ram"));
        Shot(Path.Combine(dir, "6-left-alone.png"), 1080, 780, w => { w.OpenGuide("left-alone"); ((System.Windows.Controls.ScrollViewer)w.Window.FindName("GuidesPage")).ScrollToEnd(); });
        Shot(Path.Combine(dir, "10-ask-bios.png"), 1080, 780, w => { w.Show("Pc"); w.AskBios(true); });
        Shot(Path.Combine(dir, "10b-ask-bar.png"), 1080, 780, w => { w.Show("Pc"); w.AskBios(false); });
        Shot(Path.Combine(dir, "12-stretched-guide.png"), 1080, 780, w => w.OpenGuide("stretched"));
        Shot(Path.Combine(dir, "13-stutter-guide.png"), 1080, 780, w => w.OpenGuide("stutter"));
        Shot(Path.Combine(dir, "14-bar-guide.png"), 1080, 780, w => w.OpenGuide("bar"));
        Shot(Path.Combine(dir, "11-ask-hz.png"), 1080, 780, w => { w.Show("Windows"); w.ConfirmPicture(t.First(x => x.Id == "hz"), 15); });
        List<Outcome> r = Runner.Apply(t, b);
        foreach (Outcome o in r.Where(o => o.Error != null)) Console.WriteLine("  " + o.Tweak.Id + ": " + o.Error);
        Check("Windows asks for permission once, not twelve times", asked == 1);
        Check("every tweak applies", r.Count == t.Count && r.All(o => o.Error == null) && t.All(x => x.IsOn()));
        Check("other DirectX options are kept", (string)Get(dx, "DirectXUserGlobalSettings") == "SwapEffectUpgradeEnable=1;AutoHDREnable=0;");
        Check("only the Sticky Keys shortcut bit changes", (string)Get(sticky, "Flags") == "507");

        Ini ini = new Ini(cfg);
        const string m = "/Script/FortniteGame.FortGameUserSettings";
        Check("window became fullscreen at the usual stretched size", ini.Get(m, "FullscreenMode") == "0" && ini.Get(m, "ResolutionSizeX") == "1440" && ini.Get(m, "ResolutionSizeY") == "1080");
        Check("Reflex on + Boost, no FPS limit, counter on", ini.Get(m, "LatencyTweak2") == "2" && ini.Get(m, "bEnableDLSSFrameGeneration") == "False" && ini.Get(m, "FrameRateLimit") == "0.000000" && ini.Get(m, "bShowFPS") == "True");
        Check("Performance mode, 240 Hz", ini.Get("D3DRHIPreference", "PreferredFeatureLevel") == "es31" && hz == 240);
        Console.WriteLine("  " + State());
        Check("NVIDIA and the whole-PC settings have the right values", State() ==
            "card-0001-*EEE=0 card-0001-*InterruptModeration=0 card-0001-PowerSavingMode=0 diagnostics=1 edge-behind=0 edge-boost=0 faststart=0 first=46 first-anywhere=1 gpu=2 reserve=10 store-behind=2 throttle=1 updates=0 widgets=0 | 0064B541=1 0084CD70=1 00CE2691=20 00E73211=1 1057EB71=1");
        Check("low graphics, foliage left alone", ini.Get(m, "bShowGrass") == "False" && ini.Get("ScalabilityGroups", "sg.ShadowQuality") == "0" && ini.Get("ScalabilityGroups", "sg.TextureQuality") == "0" && ini.Get("ScalabilityGroups", "sg.FoliageQuality") == "2");
        byte[] steam = (byte[])Get(approved + "Run", "Steam");
        Check("stopped startup apps look like Task Manager did it", steam.Length == 12 && steam[0] == 3 && Get(approved + "StartupFolder", "My tool.lnk") != null);
        Shot(Path.Combine(dir, "7-after-fortnite.png"), 1080, 780, w => { });
        Shot(Path.Combine(dir, "8-after-windows.png"), 1080, 780, w => w.Show("Windows"));
        Shot(Path.Combine(dir, "8b-after-system.png"), 1080, 780, w => w.Show("System"));
        string[] x1 = File.ReadAllLines(cfg), x0 = File.ReadAllLines(real);
        int diff = x0.Zip(x1, (p, q) => p == q ? 0 : 1).Sum();
        Check("no lines added or removed; changed lines: " + diff, x0.Length == x1.Length);

        Runner.Apply(t, b);                                     // applying twice must keep the first original
        Backup reopened = new Backup();                         // undo after the app was closed and opened again
        asked = 0;
        r = Runner.Undo(t, reopened);
        Check("undo asks for permission once too", asked == 1);
        Check("undo reports no errors", r.All(o => o.Error == null));
        Check("Fortnite config is byte for byte the original", File.ReadAllBytes(cfg).SequenceEqual(before));
        Check("registry is back", (string)Get(mouse, "MouseSpeed") == "1" && (string)Get(mouse, "MouseThreshold1") == "6" && Get(mouse, "MouseThreshold2") == null
            && (string)Get(sticky, "Flags") == "511" && (int)Get(bar, "AutoGameModeEnabled") == 0 && (int)Get(dvr, "HistoricalCaptureEnabled") == 1
            && (string)Get(dx, "DirectXUserGlobalSettings") == "SwapEffectUpgradeEnable=0;AutoHDREnable=0;"
            && ((byte[])Get(approved + "Run", "Steam"))[0] == 2 && Get(approved + "Run", "Gone") == null);
        Check("monitor, NVIDIA and the whole-PC settings are back", hz == 60 && State() == pcBefore);
        Check("backup is empty after undo", t.All(x => !new Backup().Has(x.Id)));

        // Version 1.0 switched Reflex on as part of the fullscreen tweak. Undo has to end at the value from before 1.0.
        ini = new Ini(cfg); ini.Set(m, "LatencyTweak2", "1"); ini.Save();
        Backup old = new Backup(); old.Remember("fn-fullscreen", m + "|LatencyTweak2", "0"); old.Save();
        Runner.Apply(t.Where(x => x.Id == "fn-reflex"), new Backup());
        Runner.Undo(t, new Backup());
        Check("undo reaches past version 1.0", new Ini(cfg).Get(m, "LatencyTweak2") == "0");

        // Version 1.2 saved these two in its own way.
        pc["gpu"] = "2"; nvidia[Nvidia.PowerMode] = "1";
        old = new Backup(); old.Remember("scheduling", "value", "none"); old.Remember("nvidia", "value", "none"); old.Save();
        Runner.Undo(t, new Backup());
        Check("undo understands what version 1.2 saved", State() == pcBefore);

        // A window becomes fullscreen at the size of the screen, when no stretched size is picked.
        Tweak full = t.First(x => x.Id == "fn-fullscreen");
        DisplayMode screen = Native.CurrentMode();
        Runner.Apply(new[] { full }, new Backup());
        ini = new Ini(cfg);
        Check("without a stretched size it's " + screen.Width + "x" + screen.Height, screen.Width > 0 && ini.Get(m, "FullscreenMode") == "0" && ini.Get(m, "ResolutionSizeX") == screen.Width.ToString() && ini.Get(m, "ResolutionSizeY") == screen.Height.ToString());
        Runner.Undo(new[] { full }, new Backup());
        Check("and that can be undone", new Ini(cfg).Get(m, "FullscreenMode") == "2" && new Ini(cfg).Get(m, "ResolutionSizeX") == "900");

        PotatoMode(cfg, t, potato, pcBefore);
        StretchedSizes();
        Choosing(cfg, t.First(x => x.Id == "fn-stretch"), potato.First(x => x.Id == "potato-textures"), pcBefore);
        StillInTheGame(cfg, dir);
        PingPage(dir, pcBefore);
        NotForTheGame(pcBefore);
        SavedShaders(dir);
        ResizableBar();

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
        SaferThings(t, () => hz, v => hz = v);
        PermissionList();

        File.Move(cfg, cfg + ".gone");
        Check("PC without Fortnite: tweaks say why, no crash", t.Where(x => x.Id.StartsWith("fn-")).All(x => x.WhyNot() != null) && Checkup.Run().Count > 0);
        Shot(Path.Combine(dir, "9-no-fortnite-small.png"), 880, 600, w => { });
        File.Move(cfg + ".gone", cfg);

        Check("RAM: 5200 kit at 3600 is flagged", !Checkup.JudgeRam(3600, 34, "UD5-5200", 4).Good);
        Check("RAM: 6000 kit at 6000 is fine", Checkup.JudgeRam(6000, 34, "F5-6000J3038F16G", 2).Good);
        Check("RAM: DDR4 3200 kit at 2133 is flagged", !Checkup.JudgeRam(2133, 26, "CMK16GX4M2B3200C16", 2).Good);
        Check("RAM: soldered laptop memory is skipped", Checkup.JudgeRam(6400, 35, "X", 4) == null);

        foreach (string cpu in new[] { "AMD Ryzen 9 7950X3D 16-Core Processor", "AMD Ryzen 9 9900X3D 12-Core Processor", "AMD Ryzen 9 7945HX3D with Radeon Graphics" })
        {
            Checkup.Cpu = cpu;
            Check("no High performance plan or awake cores on " + cpu, all.Where(x => x.Id == "power" || x.Id == "cores").All(x => x.WhyNot() == Checkup.SplitCpuNote));
        }
        Checkup.Cpu = "AMD Ryzen 7 9800X3D 8-Core Processor";
        Check("a 9800X3D has no slow half, so those stay", !Checkup.SplitCpu);
        Checkup.Cpu = null;

        Check("driver from last year is flagged, last month's isn't", !Checkup.JudgeDriver(new DateTime(2025, 3, 1), new DateTime(2026, 1, 1)).Good && Checkup.JudgeDriver(new DateTime(2025, 12, 1), new DateTime(2026, 1, 1)).Good);
        List<string> ids = Guides.All().Select(g => g.Id).ToList();
        Check("every Show me how button has its guide", new[] { "ram", "internet", "driver", "stutter", "bar", "stretched" }.All(ids.Contains));
        Check("RAM: after the BIOS it says if it worked", Checkup.AfterBios(Checkup.JudgeRam(5200, 34, "UD5-5200", 4), 3600, 5200).Text.StartsWith("It worked. Runs at 5200 instead of 3600")
            && Checkup.AfterBios(Checkup.JudgeRam(3600, 34, "UD5-5200", 4), 3600, 3600).Text.StartsWith("Still at 3600"));
        Check("RAM: the BIOS button only shows when the RAM is slow", Checkup.JudgeRam(3600, 34, "UD5-5200", 4).FixId == "bios" && Checkup.JudgeRam(6000, 34, "F5-6000J3038F16G", 2).FixId == null);
        Console.WriteLine("  this PC: " + Checkup.Specs());
        Updates(dir);
        Registry.CurrentUser.DeleteSubKeyTree(Root.TrimEnd('\\'), false);
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED");
        return bad;
    }

    static void PotatoMode(string cfg, List<Tweak> t, List<Tweak> potato, string pcBefore)
    {
        byte[] start = File.ReadAllBytes(cfg);
        string[] was = File.ReadAllLines(cfg);
        Tweak low = t.First(x => x.Id == "fn-low");
        Runner.Apply(new[] { low }, new Backup());
        byte[] afterLow = File.ReadAllBytes(cfg);
        List<Outcome> r = Runner.Apply(potato, new Backup());
        Ini ini = new Ini(cfg);
        Check("potato builds: Performance mode with Meshes on Low", r.All(o => o.Error == null) && potato.All(x => x.IsOn()) && ini.Get("PerformanceMode", "MeshQuality") == "0" && ini.Get("D3DRHIPreference", "PreferredFeatureLevel") == "es31");
        Check("potato graphics: every quality level is 0, pixels at 75%", File.ReadAllLines(cfg).Where(l => l.StartsWith("sg.")).All(l => l.StartsWith("sg.ResolutionQuality") ? l == "sg.ResolutionQuality=75" : l.EndsWith("=0")));
        Check("only the two lines for the builds were added", File.ReadAllLines(cfg).Length == was.Length + 2 && File.ReadAllLines(cfg)[0] == was[0]);
        Check("melted textures only touch NVIDIA's three settings", State() == pcBefore + "00638E8F=0 00738E8F=24 10D48A85=8");
        Shot(Path.Combine(Path.GetDirectoryName(cfg), "2e-after-potato.png"), 1080, 780, w => w.Show("Potato"));
        Runner.Undo(potato, new Backup());
        Check("undoing potato mode leaves the other tweaks on", File.ReadAllBytes(cfg).SequenceEqual(afterLow) && low.IsOn() && State() == pcBefore);
        Runner.Undo(new[] { low }, new Backup());
        Check("and then the file is the original again", File.ReadAllBytes(cfg).SequenceEqual(start));
    }

    static DisplayMode Mode(int w, int h, int hz) { DisplayMode m = new DisplayMode(); m.Width = w; m.Height = h; m.Hz = hz; return m; }
    static List<DisplayMode> Modes(int hz, string sizes) { return sizes.Split(' ').Select(s => Mode(int.Parse(s.Split('x')[0]), int.Parse(s.Split('x')[1]), hz)).ToList(); }
    static string Sizes(List<DisplayMode> all) { return string.Join(" ", all.Select(m => m.Width + "x" + m.Height)); }

    static void StretchedSizes()
    {
        const string common = "640x480 800x600 1024x768 1152x864 1280x720 1280x800 1280x960 1280x1024 1366x768 1440x1080 1600x900 1600x1024 1680x1050 1920x1080";
        DisplayMode hd = Mode(1920, 1080, 239);
        List<DisplayMode> r = Native.Narrow(Modes(239, common), hd);
        Check("1080p: six sizes, 1440 x 1080 first in mind", Sizes(r) == "1152x864 1280x960 1280x1024 1440x1080 1600x1024 1680x1050" && Native.UsualStretch(r) == "1440x1080");
        r = Native.Narrow(Modes(239, common), Mode(1440, 1080, 239));
        Check("a desktop that is stretched already changes nothing", Sizes(r).Contains("1440x1080") && !Sizes(r).Contains("1920x1080"));
        r = Native.Narrow(Modes(239, common + " 2560x1440 3840x2160 2880x2160"), hd);
        Check("sizes the driver makes up are left out", !Sizes(r).Contains("2880x2160") && Native.UsualStretch(r) == "1440x1080");
        r = Native.Narrow(Modes(60, common).Concat(Modes(239, "1280x960 1920x1080")).ToList(), hd);
        Check("sizes that only work at 60 Hz are left out", Sizes(r) == "1280x960");
        r = Native.Narrow(Modes(239, "1152x864 1280x1024 1440x900 1680x1050 1920x1080"), hd);
        Check("without 1440 x 1080 it's another real 4:3 size", Native.UsualStretch(r) == "1152x864");
        r = Native.Narrow(Modes(144, common + " 1920x1200 1920x1440 2560x1440"), Mode(2560, 1440, 144));
        Check("1440p: 1920 x 1440 is the usual one", Native.UsualStretch(r) == "1920x1440" && Sizes(r).Contains("1440x1080"));
        r = Native.Narrow(Modes(120, common + " 1600x1200 1920x1200 1920x1440 2560x1440 3840x2160"), Mode(3840, 2160, 120));
        Check("4K: there is something to pick", Sizes(r).Contains("1440x1080") && !Sizes(r).Contains("1280x"));
        Check("nothing to stretch: no sizes and no crash", Native.Narrow(new List<DisplayMode>(), hd).Count == 0 && Native.Narrow(Modes(60, "1024x768"), Mode(1024, 768, 60)).Count == 0 && Native.UsualStretch(new List<DisplayMode>()) == null);
        Func<List<DisplayMode>> before = Machine.Stretched;
        Machine.Stretched = () => new List<DisplayMode>();
        Tweak none = Tweaks.All().First(x => x.Id == "fn-stretch");
        none.FindChosen();
        Check("and then the tweak isn't offered", none.WhyNot() == "Your monitor doesn't offer one");
        Machine.Stretched = before;
        Console.WriteLine("  this screen: " + Sizes(Native.StretchedModes()));
    }

    static IEnumerable<T> Inside<T>(DependencyObject o) where T : DependencyObject
    {
        foreach (object c in LogicalTreeHelper.GetChildren(o))
        {
            DependencyObject d = c as DependencyObject;
            if (d == null) continue;
            if (d is T) yield return (T)d;
            foreach (T deeper in Inside<T>(d)) yield return deeper;
        }
    }
    static T Named<T>(Ui ui, string name) where T : DependencyObject
    {
        return Inside<T>(ui.Window).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == name);
    }

    // Tweaks with more than one value: changing your mind must not lose the value from before.
    static void Choosing(string cfg, Tweak stretch, Tweak melted, string pcBefore)
    {
        const string m = "/Script/FortniteGame.FortGameUserSettings";
        byte[] start = File.ReadAllBytes(cfg);
        Func<string, string, bool> size = (x, y) => new Ini(cfg).Get(m, "ResolutionSizeX") == x && new Ini(cfg).Get(m, "ResolutionSizeY") == y && new Ini(cfg).Get(m, "LastUserConfirmedResolutionSizeX") == x;
        stretch.Chosen = "1440x1080";
        bool ok = Runner.Apply(new[] { stretch }, new Backup())[0].Error == null && size("1440", "1080");
        stretch.Chosen = "1280x960";
        ok &= !stretch.IsOn() && Runner.Apply(new[] { stretch }, new Backup())[0].Error == null && size("1280", "960");
        Check("a stretched size can be changed to another", ok && new Ini(cfg).Get(m, "FullscreenMode") == "0");
        Tweak again = Tweaks.All().First(x => x.Id == "fn-stretch");
        again.FindChosen();
        Check("the app finds the size that is used when it opens again", again.Chosen == "1280x960" && again.IsOn());
        Runner.Undo(new[] { again }, new Backup());
        Check("undo goes back to the size from before the first one", File.ReadAllBytes(cfg).SequenceEqual(start));

        foreach (string strength in new[] { "24", "8", "16" }) { melted.Chosen = strength; Runner.Apply(new[] { melted }, new Backup()); }
        Check("melted textures: the strength can be changed", State() == pcBefore + "00638E8F=0 00738E8F=16 10D48A85=8");
        Runner.Undo(new[] { melted }, new Backup());
        Check("and undo goes all the way back", State() == pcBefore);

        // Version 1.3 only had the strongest one.
        nvidia[Nvidia.TextureBias] = "24"; nvidia[Nvidia.TextureBiasAuto] = "0"; nvidia[Nvidia.TextureBiasMode] = "8";
        Backup old = new Backup(); foreach (string id in new[] { "00738E8F", "00638E8F", "10D48A85" }) old.Remember("potato-textures", id, "none"); old.Save();
        melted.Chosen = "8"; melted.FindChosen();
        Check("melted textures from version 1.3 show as Strong", melted.Chosen == "24" && melted.IsOn());
        Runner.Undo(new[] { melted }, new Backup());
        Check("and can be undone", State() == pcBefore);

        // The same with the mouse.
        Ui ui = new Ui();
        System.Windows.Controls.CheckBox box = Named<System.Windows.Controls.CheckBox>(ui, "Melted textures");
        bool ticked = box.IsChecked == true;
        Named<System.Windows.Controls.RadioButton>(ui, "Melted textures Light").IsChecked = true;
        Check("choosing a strength ticks the tweak", !ticked && box.IsChecked == true && box.IsEnabled);
        Check("only one strength is picked", new[] { "Light", "Medium", "Strong" }.Count(s => Named<System.Windows.Controls.RadioButton>(ui, "Melted textures " + s).IsChecked == true) == 1);
        foreach (System.Windows.Controls.CheckBox c in Inside<System.Windows.Controls.CheckBox>(ui.Window).ToList()) if (c != box && c.IsEnabled) c.IsChecked = false;
        ((System.Windows.Controls.Button)ui.Window.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Wait(2);
        Check("and Apply uses it", State() == pcBefore + "00638E8F=0 00738E8F=8 10D48A85=8" && !Named<System.Windows.Controls.CheckBox>(ui, "Melted textures").IsEnabled);
        Named<System.Windows.Controls.RadioButton>(ui, "Melted textures Strong").IsChecked = true;
        Check("another strength can be applied right after", Named<System.Windows.Controls.CheckBox>(ui, "Melted textures").IsEnabled);
        Runner.Undo(Tweaks.All(), new Backup());
        Check("everything is back after choosing", State() == pcBefore && File.ReadAllBytes(cfg).SequenceEqual(start));
    }

    // Deleting is the one thing that can't be undone, so it has to stay inside its folders.
    static void SavedShaders(string dir)
    {
        Func<string, int, string> make = (path, size) => { string f = Path.Combine(dir, path); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, new byte[size]); return f; };
        string[] saved =
        {
            make(@"local\NVIDIA\DXCache\a.nvph", 3 << 20), make(@"low\NVIDIA\PerDriverVersion\DXCache\b.nvph", 1 << 20), make(@"local\D3DSCache\one\two\c.idx", 1 << 20),
            make(@"local\AMD\DxCache\d.parc", 1000), make(@"local\AMD\DxcCache\e.parc", 1000), make(@"low\Intel\ShaderCache\f", 1000)
        };
        string[] others = { make(@"local\NVIDIA\settings.txt", 10), make(@"local\AMD\CN\profile.xml", 10), make(@"local\Other\DXCache\x", 10), make(@"low\NVIDIA\y", 10), make(@"outside\photo.jpg", 10) };
        using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + Path.Combine(dir, @"local\D3DSCache\link") + "\" \"" + Path.Combine(dir, "outside") + "\"") { UseShellExecute = false })) p.WaitForExit();
        bool linked = File.Exists(Path.Combine(dir, @"local\D3DSCache\link\photo.jpg"));
        string busy = make(@"local\NVIDIA\DXCache\busy.nvph", 1000);
        Check("saved shaders are counted, and what's behind a link isn't", linked && Shaders.Size() == (5 << 20) + 4000);
        Finding f1 = Checkup.Run().First(f => f.Title == "Saved shaders");
        Check("Your PC shows them: " + f1.Text, f1.Good && f1.FixId == "shaders" && f1.Text.StartsWith("6 MB."));
        Shot(Path.Combine(dir, "15-ask-shaders.png"), 1080, 780, w => { w.Show("Pc"); w.AskShaders(); });
        string said;
        using (new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.None)) said = Shaders.Clear();
        Check("clearing them: " + said, said == "Cleared 6 MB of shaders. Other apps are using 1 file, so it stayed.");
        Check("only the saved shaders are gone", saved.All(f => !File.Exists(f)) && others.All(File.Exists) && File.Exists(busy));
        Check("nothing is left the second time", Shaders.Clear() == "Cleared 1 MB of shaders." && Shaders.Size() == 0 && !Checkup.Run().Any(f => f.Title == "Saved shaders"));
        Check("sizes are easy to read", Shaders.Words(10L << 30) == "10.0 GB" && Shaders.Words(120L << 20) == "120 MB");
        Directory.Delete(Path.Combine(dir, @"local\D3DSCache\link"));
    }

    static void ResizableBar()
    {
        const string text = "Attached GPUs : 1\r\nGPU 00000000:01:00.0\r\n    FB Memory Usage\r\n        Total                                          : 12282 MiB\r\n        Reserved                                       : 272 MiB\r\n" +
                            "    BAR1 Memory Usage\r\n        Total                                          : 256 MiB\r\n        Used                                           : 25 MiB\r\n";
        int[] mb = Nvidia.ReadMemory(text);
        Check("Resizable BAR: NVIDIA's own tool is understood", mb != null && mb[0] == 12282 && mb[1] == 256 && Nvidia.ReadMemory("N/A") == null);
        Finding off = Checkup.JudgeBar("NVIDIA GeForce RTX 4070", mb, false), on = Checkup.JudgeBar("NVIDIA GeForce RTX 4070", new[] { 12282, 16384 }, false);
        Check("Resizable BAR: off is flagged with a button, on is fine", !off.Good && off.FixId == "bios-bar" && off.Guide == "bar" && on.Good && on.FixId == null);
        Check("Resizable BAR: older cards, laptops and unknown ones are left alone", Checkup.JudgeBar("NVIDIA GeForce GTX 1660 SUPER", mb, false) == null && Checkup.JudgeBar("NVIDIA GeForce RTX 2070", mb, false) == null
            && Checkup.JudgeBar("NVIDIA GeForce RTX 4070 Laptop GPU", mb, true) == null && Checkup.JudgeBar("NVIDIA GeForce RTX 4070", null, false) == null);
        Check("without NVIDIA's tool there is no answer and no crash", File.Exists(Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe")) || Nvidia.Memory() == null);
    }

    // The administrator part must not write anything that isn't on its list.
    static void PermissionList()
    {
        string[] good = { "gpu=2", "gpu=none", "updates=0", "updates=100", "reserve=10", "throttle=1", "faststart=0", "widgets=0", "edge-boost=0", "edge-behind=none", "store-behind=2", "store-behind=none", "diagnostics=1", "diagnostics=none", "card-0001-*EEE=0", "card-0012-EnableGreenEthernet=1", "first=46", "first=none", "first-anywhere=1", "first-anywhere=none" };
        string[] junk = { "", "=", "gpu", "gpu=", "gpu=9", "gpu=2 ", "gpu=2\n", "gpu=-1", "GPU=2", "updates=0x0", "updates=1000", "defender=0", "store-behind=3", "store-behind=", "diagnostics=4", "diagnostics=01", "card-0001-*EEE=none", "card-1-*EEE=0",
                          "first=0", "first=changed", "first=63", "first-anywhere=2", "card-0001-NetworkAddress=0", "card-0001\\..\\0002-*EEE=0", "card-0001-*EEE\n=0", @"SOFTWARE\Microsoft=1" };
        foreach (string g in good.Where(g => !SystemSettings.Known(g))) Check("allowed: " + g, false);
        foreach (string j in junk.Where(SystemSettings.Known)) Check("refused: " + j, false);
        Check("the admin part knows its " + good.Length + " good examples and refuses " + junk.Length + " bad ones", good.All(SystemSettings.Known) && !junk.Any(SystemSettings.Known));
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

    static void SaferThings(List<Tweak> t, Func<int> hz, Action<int> setHz)
    {
        Tweak monitor = t.First(x => x.Id == "hz"), gpu = t.First(x => x.Id == "scheduling"), updates = t.First(x => x.Id == "updates"), mouse = t.First(x => x.Id == "mouse");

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

        string state = State();
        Tweak[] three = { gpu, updates, mouse };
        Machine.WriteSystem = v => { throw new InvalidOperationException("no permission"); };
        List<Outcome> r = Runner.Apply(three, new Backup());
        Check("no permission: says so, changes nothing, nothing to undo", r.Count(o => o.Error == "no permission") == 2 && State() == state && !new Backup().Has("scheduling") && !new Backup().Has("updates"));
        Check("the tweaks that don't need it still work", mouse.IsOn() && new Backup().Has("mouse"));
        Machine.WriteSystem = WritePc;
        Runner.Apply(three, new Backup());
        Machine.WriteSystem = v => { throw new InvalidOperationException("no permission"); };
        r = Runner.Undo(three, new Backup());
        Check("no permission for undo: it can be undone later", r.Count(o => o.Error == "no permission") == 2 && new Backup().Has("scheduling") && new Backup().Has("updates") && !mouse.IsOn());
        Machine.WriteSystem = WritePc;
        Runner.Undo(three, new Backup());
        Check("and then it is", State() == state && !new Backup().Has("scheduling"));

        Tweak less = t.First(x => x.Id == "diagnostics");
        pc["diagnostics"] = "0";
        bool strict = less.IsOn();
        pc["diagnostics"] = "3";
        Check("a PC that already sends less stays that way", strict && !less.IsOn() && less.WhyNot() == null);
        pc.Remove("diagnostics");

        pc["throttle"] = "7";
        Check("a value from another app that can't be put back is left alone", t.First(x => x.Id == "throttle").WhyNot() == "Another app changed this");
        pc.Remove("throttle");

        // Windows says yes but keeps the old value, like a PC managed by a school does.
        Machine.WriteSystem = v => { };
        r = Runner.Apply(new[] { updates }, new Backup());
        Check("a change that doesn't stick isn't called done", r[0].Error != null && !new Backup().Has("updates"));
        Machine.WriteSystem = WritePc;

        // Never call Do with only --admin-bios here: that restarts this machine.
        Check("the admin part refuses anything it doesn't know", new[] { new[] { "--admin-set" }, new[] { "--admin-set", "gpu=9" }, new[] { "--admin-set", "gpu=2", "x" }, new[] { "--admin-bios", "x" }, new[] { "--admin-else" } }.All(x => Admin.Do(x) == 2));

        const string once = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        bool failed = false;
        try { BiosTrip.Go(() => { throw new InvalidOperationException(); }, true); } catch (InvalidOperationException) { failed = true; }
        Check("BIOS restart refused: nothing left behind", failed && Get(once, "WyTWEAKS") == null && !File.Exists(Path.Combine(Places.DataDir, "ram-before.txt")));
        BiosTrip.Go(() => { }, false);
        Check("a trip for Resizable BAR doesn't compare the RAM afterwards", Get(once, "WyTWEAKS") != null && !File.Exists(Path.Combine(Places.DataDir, "ram-before.txt")));
        BiosTrip.Go(() => { }, true);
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

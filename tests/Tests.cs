// Runs the real tweak code against a throwaway registry branch and a copy of the Fortnite config.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        byte[] before = File.ReadAllBytes(cfg);

        const string dx = @"Software\Microsoft\DirectX\UserGpuPreferences", mouse = @"Control Panel\Mouse",
                     sticky = @"Control Panel\Accessibility\StickyKeys", bar = @"Software\Microsoft\GameBar", dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
        Put(dx, "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=0;AutoHDREnable=0;");
        Put(mouse, "MouseSpeed", "1"); Put(mouse, "MouseThreshold1", "6");      // Threshold2 is missing on purpose
        Put(sticky, "Flags", "511"); Put(bar, "AutoGameModeEnabled", 0); Put(dvr, "HistoricalCaptureEnabled", 1);

        Backup b = new Backup();
        List<Tweak> t = Tweaks.All().Where(x => x.Id != "power" && (x.Id.StartsWith("fn-") || x.WhyNot() == null)).ToList();
        Check("all seven tweaks can be used here", t.Count >= 7);
        Check("nothing is on at the start", t.All(x => !x.IsOn()));
        List<Outcome> r = Runner.Apply(t, b);
        foreach (Outcome o in r.Where(o => o.Error != null)) Console.WriteLine("  " + o.Tweak.Id + ": " + o.Error);
        Check("every tweak applies", r.Count == t.Count && r.All(o => o.Error == null) && t.All(x => x.IsOn()));
        Check("other DirectX options are kept", (string)Get(dx, "DirectXUserGlobalSettings") == "SwapEffectUpgradeEnable=1;AutoHDREnable=0;");
        Check("only the Sticky Keys shortcut bit changes", (string)Get(sticky, "Flags") == "507");

        Ini ini = new Ini(cfg);
        const string m = "/Script/FortniteGame.FortGameUserSettings";
        DisplayMode screen = Native.CurrentMode();
        Check("window became fullscreen at " + screen.Width + "x" + screen.Height, screen.Width > 0 && ini.Get(m, "FullscreenMode") == "0" && ini.Get(m, "ResolutionSizeX") == screen.Width.ToString() && ini.Get(m, "ResolutionSizeY") == screen.Height.ToString());
        Check("grass off, view distance and textures kept", ini.Get(m, "bShowGrass") == "False" && ini.Get("ScalabilityGroups", "sg.ViewDistanceQuality") == "2" && ini.Get("ScalabilityGroups", "sg.TextureQuality") == "1");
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
            && (string)Get(dx, "DirectXUserGlobalSettings") == "SwapEffectUpgradeEnable=0;AutoHDREnable=0;");
        Check("backup is empty after undo", t.All(x => !new Backup().Has(x.Id)));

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

        File.Move(cfg, cfg + ".gone");
        Check("PC without Fortnite: tweaks say why, no crash", t.Where(x => x.Id.StartsWith("fn-")).All(x => x.WhyNot() != null) && Checkup.Run().Count > 0);
        Shot(Path.Combine(dir, "no-fortnite.png"), 820, 560);
        File.Move(cfg + ".gone", cfg);

        Check("RAM: 5200 kit at 3600 is flagged", !Checkup.JudgeRam(3600, 34, "UD5-5200", 4).Good);
        Check("RAM: 6000 kit at 6000 is fine", Checkup.JudgeRam(6000, 34, "F5-6000J3038F16G", 2).Good);
        Check("RAM: DDR4 3200 kit at 2133 is flagged", !Checkup.JudgeRam(2133, 26, "CMK16GX4M2B3200C16", 2).Good);
        Check("RAM: soldered laptop memory is skipped", Checkup.JudgeRam(6400, 35, "X", 4) == null);

        Shot(Path.Combine(dir, "before.png"), 1000, 780);
        Runner.Apply(t, new Backup());
        Shot(Path.Combine(dir, "after.png"), 1000, 780);
        Registry.CurrentUser.DeleteSubKeyTree(Root.TrimEnd('\\'), false);
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED");
        return bad;
    }

    static void Shot(string file, int w, int h)
    {
        Ui ui = new Ui();
        ui.ShowFindings(Checkup.Run());
        Window win = ui.Window;
        FrameworkElement c = (FrameworkElement)win.Content;
        win.Content = null;
        System.Windows.Controls.Border host = new System.Windows.Controls.Border { Background = win.Background, Child = c, Width = w, Height = h };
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

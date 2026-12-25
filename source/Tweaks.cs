// The list of tweaks. Each one says what it changes, and Undo puts the old value back.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WyTweaks
{
    public static class Groups
    {
        public const string Fortnite = "Fortnite";
        public const string Windows = "Windows";
        public const string Startup = "Startup";
    }

    public static class Tweaks
    {
        const string GpuPrefs = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string Access = @"Control Panel\Accessibility\";
        const string Ads = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

        public static List<Tweak> All()
        {
            List<Tweak> all = new List<Tweak>();

            // ---------------------------------------------------------- Fortnite
            all.Add(new FortniteTweak
            {
                Id = "fn-fullscreen", Title = "Real fullscreen",
                Detail = "Fullscreen with VSync off, for the least input delay. A stretched resolution is kept",
                Wanted = Fortnite.Fullscreen
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-perf", Title = "Performance mode",
                Detail = "The biggest FPS win in the game. Fortnite looks simpler. For even more, set Meshes to Low in its video settings",
                Wanted = Fortnite.Performance
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-low", Title = "Low graphics",
                Detail = "Shadows, effects, post processing, grass and motion blur off",
                Wanted = Fortnite.Set("bMotionBlur=False", "bShowGrass=False", "bUseNanite=False",
                    "sg.ShadowQuality=0", "sg.GlobalIlluminationQuality=0", "sg.ReflectionQuality=0",
                    "sg.PostProcessQuality=0", "sg.EffectsQuality=0", "sg.AntiAliasingQuality=0")
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-reflex", Title = "NVIDIA Reflex on + Boost",
                Detail = "Less delay between your click and the shot. Also turns off frame generation, which adds delay",
                Wanted = Fortnite.Set("LatencyTweak2=2", "bEnableDLSSFrameGeneration=False"),
                Blocker = () => Checkup.HasNvidia() ? null : "Needs an NVIDIA card"
            });
            all.Add(new CallTweak
            {
                Id = "nvidia", Group = Groups.Fortnite, Title = "Graphics card at full speed",
                Detail = "NVIDIA's Prefer maximum performance, only while Fortnite is open",
                Blocker = () => Checkup.HasNvidia() && Machine.ReadNvidia() != null ? null : "Needs an NVIDIA card",
                Read = () => Machine.ReadNvidia(), Write = v => Machine.WriteNvidia(v),
                Want = () => Nvidia.Max, On = () => Machine.ReadNvidia() == Nvidia.Max
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-fps", Title = "No FPS limit",
                Detail = "Lets the game run as fast as it can. If the picture tears, set the limit to your monitor's Hz in the game",
                Wanted = Fortnite.Set("FrameRateLimit=0.000000")
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-view", Title = "Short view distance", Extra = true,
                Detail = "Draws less of the map far away. Players still show up. Helps weaker PCs the most",
                Wanted = Fortnite.Set("sg.ViewDistanceQuality=0")
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-tex", Title = "Low textures", Extra = true,
                Detail = "Less detail on walls and skins. Good for cards with 4 GB of memory or less",
                Wanted = Fortnite.Set("sg.TextureQuality=0")
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-steady", Title = "HDR and dynamic resolution off", Extra = true,
                Detail = "Keeps the picture sharpness the same all the time",
                Wanted = Fortnite.Set("bUseDynamicResolution=False", "bUseHDRDisplayOutput=False")
            });
            all.Add(new FortniteTweak
            {
                Id = "fn-counter", Title = "Show the FPS counter", Extra = true,
                Detail = "See for yourself what each tweak does",
                Wanted = Fortnite.Set("bShowFPS=True")
            });

            string exe = Fortnite.FindExe();
            if (exe != null && Checkup.Gpus.Count > 1)
                all.Add(Reg("gpu", Groups.Fortnite, "Fortnite on the fast graphics card",
                    "This PC has two graphics chips. Makes sure Fortnite gets the strong one",
                    Pair(exe, "GpuPreference", "2")));
            if (exe != null)
            {
                RegistryTweak fso = Reg("fso", Groups.Fortnite, "Fullscreen optimizations off",
                    "Only try this if real fullscreen feels laggy. On some PCs it helps, on others it does nothing",
                    new RegEdit
                    {
                        Path = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", Name = exe,
                        Next = o => string.IsNullOrEmpty(o as string) ? "~ " + NoFso : (string)o + " " + NoFso,
                        Ok = o => o is string && ((string)o).Contains(NoFso)
                    });
                fso.Extra = true;
                all.Add(fso);
            }

            // ---------------------------------------------------------- Windows
            all.Add(new CallTweak
            {
                Id = "hz", Group = Groups.Windows, Title = "Monitor at its highest Hz", NeedsYou = true,
                Detail = "Windows often leaves a new monitor on 60 Hz. You check the picture before it stays",
                Blocker = () => Machine.Mode().Hz > 1 ? null : "Not on this PC",
                Read = () => Machine.Mode().Hz.ToString(), Write = v => Machine.SetHz(int.Parse(v)),
                Want = () => Machine.BestHz().ToString(), On = () => Machine.BestHz() <= Machine.Mode().Hz + 1
            });
            all.Add(new PowerPlanTweak());
            all.Add(new UsbPowerTweak());
            all.Add(Reg("gamemode", Groups.Windows, "Game Mode",
                "Holds back Windows Update and background work while a game is open",
                Number(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, true)));
            all.Add(Reg("bgrecord", Groups.Windows, "Stop background recording",
                "Xbox Game Bar stops recording all the time. You can still start a recording yourself",
                Number(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0, true)));

            RegistryTweak mouse = Reg("mouse", Groups.Windows, "Mouse acceleration off",
                "The same hand movement always moves the same distance. Your desktop mouse will feel a bit different",
                Word(@"Control Panel\Mouse", "MouseSpeed", "0"),
                Word(@"Control Panel\Mouse", "MouseThreshold1", "0"),
                Word(@"Control Panel\Mouse", "MouseThreshold2", "0"));
            mouse.AfterChange = Native.ReloadMouse;
            all.Add(mouse);

            RegistryTweak sticky = Reg("sticky", Groups.Windows, "No Sticky Keys popup",
                "Tapping Shift five times no longer throws you out of the game", Shortcut("StickyKeys", 510));
            sticky.AfterChange = Native.ReloadStickyKeys;
            all.Add(sticky);

            RegistryTweak filter = Reg("filterkeys", Groups.Windows, "No Filter Keys popup",
                "Same for holding right Shift or Num Lock for a few seconds",
                Shortcut("Keyboard Response", 126), Shortcut("ToggleKeys", 62));
            filter.AfterChange = Native.ReloadFilterKeys;
            all.Add(filter);

            RegistryTweak windowed = Reg("windowed", Groups.Windows, "Faster windowed games",
                "Windows 11's own option that cuts delay in older games running in a window",
                Pair("DirectXUserGlobalSettings", "SwapEffectUpgradeEnable", "1"));
            windowed.Blocker = () => Native.WindowsBuild() >= 22000 ? null : "Needs Windows 11";
            all.Add(windowed);

            RegistryTweak clear = Reg("transparency", Groups.Windows, "Transparency off",
                "See-through menus and taskbar become solid. Frees a little of the graphics card",
                Number(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, false));
            clear.AfterChange = Native.ReloadColors;
            all.Add(clear);

            RegistryTweak anim = Reg("animations", Groups.Windows, "Window animations off",
                "Windows and the taskbar react right away instead of sliding",
                Word(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0"),
                Number(Explorer, "TaskbarAnimations", 0, false));
            anim.AfterChange = Native.ReloadAnimations;
            all.Add(anim);

            RegistryTweak store = Reg("storeapps", Groups.Windows, "Store apps can't run in the background",
                "Stops apps like Weather or Maps from working while you play",
                Number(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, false),
                Number(@"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0, false));
            store.Blocker = () => Native.WindowsBuild() < 22000 ? null : "Windows 10 only";
            all.Add(store);

            all.Add(Reg("ads", Groups.Windows, "No surprise apps or tips",
                "Windows stops installing suggested apps and showing ads in the Start menu",
                Number(Ads, "SilentInstalledAppsEnabled", 0, false), Number(Ads, "SystemPaneSuggestionsEnabled", 0, false),
                Number(Ads, "SoftLandingEnabled", 0, false), Number(Ads, "SubscribedContent-338388Enabled", 0, false),
                Number(Ads, "SubscribedContent-338389Enabled", 0, false)));

            all.Add(Optional(new CallTweak
            {
                Id = "scheduling", Group = Groups.Windows, Title = "GPU scheduling", Restart = true,
                Detail = "Helps some PCs, does nothing on others. Windows asks for permission, and it counts after a restart",
                Blocker = () => Machine.Scheduling().Supported ? null : "Not with this graphics card",
                Read = () => Machine.Scheduling().Saved, Write = v => Machine.WriteScheduling(v), Want = () => "2",
                On = () => { GpuScheduling g = Machine.Scheduling(); return g.Saved == "2" || (g.Saved == "none" && g.Running); }
            }));
            all.Add(Optional(Reg("xboxbutton", Groups.Windows, "Xbox button stays in the game",
                "Pressing it on your controller no longer opens Game Bar",
                Number(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0, false))));
            all.Add(Optional(Reg("toasts", Groups.Windows, "Notifications off",
                "No popups from any app, also not from Discord. Turn it off again to get them back",
                Number(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0, false))));
            all.Add(Optional(Reg("tracking", Groups.Windows, "Ad tracking off",
                "Apps can't use your advertising ID. For privacy, not for FPS",
                Number(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, false),
                Number(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, false))));

            RegistryTweak end = Reg("endtask", Groups.Windows, "End task from the taskbar",
                "Right-click a frozen game on the taskbar to close it",
                Number(Explorer + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1, false));
            end.Blocker = () => Native.WindowsBuild() >= 22631 ? null : "Needs a newer Windows 11";
            all.Add(Optional(end));

            all.AddRange(StartupApps.All());
            return all;
        }

        const string NoFso = "DISABLEDXMAXIMIZEDWINDOWEDMODE";

        static RegistryTweak Reg(string id, string group, string title, string detail, params RegEdit[] edits)
        {
            return new RegistryTweak { Id = id, Group = group, Title = title, Detail = detail, Edits = edits.ToList() };
        }

        static Tweak Optional(Tweak t) { t.Extra = true; return t; }

        /// <param name="missingIsFine">True when Windows already behaves this way without the value.</param>
        static RegEdit Number(string path, string name, int value, bool missingIsFine)
        {
            return new RegEdit { Path = path, Name = name, Next = o => value, Ok = o => o == null ? missingIsFine : Equals(o, value) };
        }

        static RegEdit Word(string path, string name, string value)
        {
            return new RegEdit { Path = path, Name = name, Next = o => value, Ok = o => Equals(o, value) };
        }

        /// <summary>Clears only the bit that allows the keyboard shortcut (4) and keeps the other options.</summary>
        static RegEdit Shortcut(string key, int windowsDefault)
        {
            Func<object, int> flags = o => { int n; return int.TryParse(o as string, out n) ? n : windowsDefault; };
            return new RegEdit { Path = Access + key, Name = "Flags", Next = o => (flags(o) & ~4).ToString(), Ok = o => (flags(o) & 4) == 0 };
        }

        static RegEdit Pair(string name, string key, string value)
        {
            return new RegEdit
            {
                Path = GpuPrefs, Name = name,
                Next = o => WithPair(o as string, key, value),
                Ok = o => GetPair(o as string, key) == value
            };
        }

        // These values are lists like "A=1;B=0;". Change one entry and keep the rest.
        public static string GetPair(string list, string key)
        {
            foreach (string p in (list ?? "").Split(';'))
                if (p.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return p.Substring(key.Length + 1);
            return null;
        }

        public static string WithPair(string list, string key, string value)
        {
            List<string> parts = (list ?? "").Split(';').Where(p => p.Length > 0).ToList();
            int i = parts.FindIndex(p => p.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
            if (i >= 0) parts[i] = key + "=" + value; else parts.Add(key + "=" + value);
            return string.Join(";", parts) + ";";
        }
    }
}

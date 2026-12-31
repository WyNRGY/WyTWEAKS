// The list of tweaks. Each one says what it changes, and Undo puts the old value back.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;

namespace WyTweaks
{
    public static class Groups
    {
        public const string Fortnite = "Fortnite";
        public const string Potato = "Potato";
        public const string Ping = "Ping";
        public const string Windows = "Windows";
        public const string System = "System";
        public const string Startup = "Startup";
        public static readonly string[] All = { Fortnite, Potato, Ping, Windows, System, Startup };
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
            List<DisplayMode> narrow = Machine.Stretched();
            FortniteTweak stretch = new FortniteTweak
            {
                Id = "fn-stretch", Title = "Stretched resolution", Extra = true,
                Detail = "Fewer pixels, so more FPS, and players look wider. You see less to the sides. Only Fortnite changes, not your desktop",
                Choices = narrow.Select(m => new Choice(m.Width + " x " + m.Height, m.Width + "x" + m.Height)).ToList(),
                Chosen = Native.UsualStretch(narrow),
                Blocker = () => narrow.Count > 0 ? null : "Your monitor doesn't offer one",
                Guide = "stretched", GuideLabel = "Black bars?"
            };
            stretch.Wanted = ini => Fortnite.Resolution(stretch.Chosen);
            all.Add(stretch);
            all.Add(new FortniteTweak
            {
                Id = "fn-perf", Title = "Performance mode",
                Detail = "The biggest FPS win in the game. Fortnite looks simpler. For even more, see Potato mode",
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
            all.Add(new NvidiaTweak
            {
                Id = "nvidia", Group = Groups.Fortnite, Title = "Graphics card at full speed",
                Detail = "NVIDIA's Prefer maximum performance, only while Fortnite is open",
                Wanted = new Dictionary<uint, string> { { Nvidia.PowerMode, "1" } }
            });
            all.Add(new NvidiaTweak
            {
                Id = "nvidia-filter", Group = Groups.Fortnite, Title = "Fast texture filtering",
                Detail = "NVIDIA's High performance setting, only for Fortnite. Floors look a bit rougher from the side",
                Wanted = new Dictionary<uint, string> { { Nvidia.FilterQuality, "20" }, { Nvidia.FilterSamples, "1" }, { Nvidia.FilterShortcut, "1" } }
            });
            all.Add(new NvidiaTweak
            {
                Id = "nvidia-hz", Group = Groups.Fortnite, Title = "Always the highest Hz",
                Detail = "Fullscreen games can end up on 60 Hz, mostly with a stretched resolution. NVIDIA's driver then picks the highest instead",
                Wanted = new Dictionary<uint, string> { { Nvidia.RefreshRate, "1" } }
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

            // ---------------------------------------------------------- Potato mode
            all.Add(new FortniteTweak
            {
                Id = "potato-builds", Group = Groups.Potato, Title = "Potato builds", Extra = true,
                Detail = "Performance mode with Meshes on Low. Builds and houses turn into simple blocks, like on a phone",
                Wanted = Fortnite.PotatoBuilds
            });
            all.Add(new FortniteTweak
            {
                Id = "potato-graphics", Group = Groups.Potato, Title = "Potato graphics", Extra = true,
                Detail = "Every graphics setting in the game on its lowest, also textures, view distance and trees",
                Wanted = Fortnite.Set("bMotionBlur=False", "bShowGrass=False", "bUseNanite=False",
                    "sg.ViewDistanceQuality=0", "sg.TextureQuality=0", "sg.ShadowQuality=0", "sg.GlobalIlluminationQuality=0",
                    "sg.ReflectionQuality=0", "sg.PostProcessQuality=0", "sg.EffectsQuality=0", "sg.AntiAliasingQuality=0",
                    "sg.FoliageQuality=0", "sg.ShadingQuality=0", "sg.LandscapeQuality=0")
            });
            all.Add(new FortniteTweak
            {
                Id = "potato-pixels", Group = Groups.Potato, Title = "Fewer pixels", Extra = true,
                Detail = "3D resolution at 75%. Only helps when the graphics card is the slow part, and players far away get blurry",
                Wanted = Fortnite.Set("bUseDynamicResolution=False", "sg.ResolutionQuality=75",
                    "PotentiallyUpscaledResolutionQuality=75.000000", "NeverUpscaledResolutionQuality=75.000000")
            });
            all.Add(new NvidiaTweak
            {
                Id = "potato-textures", Group = Groups.Potato, Title = "Melted textures", Extra = true,
                Detail = "NVIDIA's driver smears walls and floors, up to flat colors. If the ground looks wrong, pick a lighter one. It doesn't work on every PC, and Epic never said if it's okay in tournaments",
                Wanted = new Dictionary<uint, string> { { Nvidia.TextureBias, "24" }, { Nvidia.TextureBiasAuto, "0" }, { Nvidia.TextureBiasMode, "8" } },
                // The driver counts in eighths, so 8 is one step down in detail.
                ChoiceFor = Nvidia.TextureBias, Chosen = "24",
                Choices = new List<Choice> { new Choice("Light", "8"), new Choice("Medium", "16"), new Choice("Strong", "24") }
            });

            // ---------------------------------------------------------- Windows
            all.Add(new CallTweak
            {
                Id = "hz", Group = Groups.Windows, Title = "Monitor at its highest Hz", NeedsYou = true,
                Detail = "Windows often leaves a new monitor on 60 Hz. You check the picture before it stays",
                Blocker = () => Machine.Mode().Hz > 1 ? null : "Not on this PC",
                Read = () => Machine.Mode().Hz.ToString(), Write = v => Machine.SetHz(int.Parse(v)),
                Want = () => Machine.BestHz().ToString(), On = () => Machine.BestHz() <= Machine.Mode().Hz + 1
            });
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

            all.Add(Reg("calls", Groups.Windows, "Calls don't turn the game down",
                "Windows makes everything else quieter as soon as you join a voice call. This stops that",
                Number(@"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference", 3, false)));

            all.Add(Reg("ads", Groups.Windows, "No surprise apps or tips",
                "Windows stops installing suggested apps and showing ads in the Start menu",
                Number(Ads, "SilentInstalledAppsEnabled", 0, false), Number(Ads, "SystemPaneSuggestionsEnabled", 0, false),
                Number(Ads, "SoftLandingEnabled", 0, false), Number(Ads, "SubscribedContent-338388Enabled", 0, false),
                Number(Ads, "SubscribedContent-338389Enabled", 0, false)));

            all.Add(Optional(Reg("recorder", Groups.Windows, "Xbox recording completely off",
                "Game Bar can't record at all anymore, also not when you ask it to. Use this if you clip with something else",
                Number(@"System\GameConfigStore", "GameDVR_Enabled", 0, false),
                Number(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, false))));

            RegistryTweak menus = Reg("menus", Groups.Windows, "Menus open right away",
                "Windows waits almost half a second before it opens a menu inside a menu. For the desktop, not for FPS",
                new RegEdit
                {
                    Path = @"Control Panel\Desktop", Name = "MenuShowDelay", Next = o => "50",
                    Ok = o => { int ms; return int.TryParse(o as string, out ms) && ms <= 50; }
                });
            menus.AfterChange = Native.ReloadMenus;
            all.Add(Retired(menus));

            RegistryTweak keys = Reg("keyrepeat", Groups.Windows, "Fastest key repeat",
                "A key you hold starts repeating sooner. You notice it when typing, not in the game",
                Word(@"Control Panel\Keyboard", "KeyboardDelay", "0"), Word(@"Control Panel\Keyboard", "KeyboardSpeed", "31"));
            keys.AfterChange = Native.ReloadKeyRepeat;
            all.Add(Retired(keys));

            const string wait = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";
            all.Add(Retired(Reg("startupwait", Groups.Windows, "Startup apps open right away",
                "Windows holds them back for a while after you sign in. For starting the PC, not for FPS",
                Number(wait, "StartupDelayInMSec", 0, false), Number(wait, "WaitForIdleState", 0, false))));

            all.Add(Optional(Reg("xboxbutton", Groups.Windows, "Xbox button stays in the game",
                "Pressing it on your controller no longer opens Game Bar",
                Number(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0, false))));
            all.Add(Optional(Reg("toasts", Groups.Windows, "Notifications off",
                "No popups from any app, also not from Discord. Turn it off again to get them back",
                Number(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0, false))));
            all.Add(Retired(Reg("tracking", Groups.Windows, "Ad tracking off",
                "Apps can't use your advertising ID. For privacy, not for FPS",
                Number(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, false),
                Number(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, false))));

            RegistryTweak end = Reg("endtask", Groups.Windows, "End task from the taskbar",
                "Right-click a frozen game on the taskbar to close it",
                Number(Explorer + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1, false));
            end.Blocker = () => Native.WindowsBuild() >= 22631 ? null : "Needs a newer Windows 11";
            all.Add(Optional(end));

            all.AddRange(ForTheWholePc());
            all.AddRange(StartupApps.All());
            return all;
        }

        static IEnumerable<Tweak> ForTheWholePc()
        {
            // The power plan first: the others change the plan that is active by then.
            yield return new PowerPlanTweak();
            yield return new PlanTweak
            {
                Id = "usb", Title = "USB ports stay awake",
                Detail = "Stops Windows from putting your mouse, keyboard or controller to sleep to save power",
                Part = new Guid("2a737441-1930-4402-8d77-b2bebba308a3"), Setting = new Guid("48e6b7a6-50f5-4782-a5d4-53bb8f07e226")
            };
            yield return new PlanTweak
            {
                Id = "pcie", Title = "Graphics card connection stays awake",
                Detail = "Turns off PCIe power saving, so the card doesn't have to wake up first",
                Part = new Guid("501a4d13-42af-4429-9fd1-a8218c268e20"), Setting = new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5")
            };
            yield return new PlanTweak
            {
                Id = "wifi", Group = Groups.Ping, Title = "Wi-Fi at full power",
                Detail = "Stops the Wi-Fi card from saving power, which can cause ping spikes",
                Part = new Guid("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1"), Setting = new Guid("12bbebe6-58d6-4636-95bb-3217ef867c1a"),
                Blocker = () => NetworkInterface.GetAllNetworkInterfaces().Any(n =>
                    n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && n.OperationalStatus == OperationalStatus.Up) ? null : "Not on Wi-Fi"
            };
            yield return Optional(new PlanTweak
            {
                Id = "cores", Title = "All processor cores stay awake", Want = 100,
                Detail = "Windows no longer parks cores it doesn't need. The PC gets a bit warmer. The High performance plan does this already",
                Part = new Guid("54533251-82be-4824-96c1-47b60b740d00"), Setting = new Guid("0cc5b647-c1df-4637-891a-dec35c318583"),
                Blocker = () => Checkup.SplitCpu ? Checkup.SplitCpuNote : null
            });

            yield return new SystemTweak
            {
                Id = "updates", Group = Groups.Ping, Title = "No sharing updates with other PCs",
                Detail = "Windows can use your internet to send updates to strangers. You still get every update yourself",
                Settings = new[] { "updates" }, Value = "0"
            };
            yield return new SystemTweak
            {
                Id = "first", Group = Groups.Ping, Title = "Fortnite goes first on your network", Restart = true,
                Detail = "Marks the game's traffic as urgent, like a voice call. Your Wi-Fi and some routers then send it before downloads and videos. Only helps when your internet is busy",
                Settings = new[] { "first", "first-anywhere" }, Values = new[] { "46", "1" }
            };
            yield return new SystemTweak
            {
                Id = "card-sleep", Group = Groups.Ping, Title = "Network card stays awake", Restart = true,
                Detail = "Turns off the power saving of the card your cable is in. It can cause small ping spikes",
                Settings = Machine.CableSettings(SystemSettings.CardSleep), Value = "0"
            };
            yield return new SystemTweak
            {
                Id = "scheduling", Title = "GPU scheduling", Restart = true,
                Detail = "The graphics card plans its own work. Helps some PCs, does nothing on others",
                Blocker = () => Machine.Scheduling().Supported ? null : "Not with this graphics card",
                Settings = new[] { "gpu" }, Value = "2",
                On = () => { string saved = Machine.ReadSystem("gpu"); return saved == "2" || (saved == SystemSettings.None && Machine.Scheduling().Running); }
            };
            yield return new SystemTweak
            {
                Id = "edge", Title = "Edge only runs when you open it",
                Detail = "It normally starts with Windows and waits in memory. Edge will say it's managed by your organization, and that's this",
                Settings = new[] { "edge-boost", "edge-behind" }, Value = "0"
            };
            yield return new SystemTweak
            {
                Id = "widgets", Title = "Widgets off", Restart = true,
                Detail = "Weather and news on the taskbar keep several programs open. Microsoft only promises this for Windows Pro, so on Home it may do nothing",
                Blocker = () => Native.WindowsBuild() >= 22000 ? null : "Needs Windows 11",
                Settings = new[] { "widgets" }, Value = "0"
            };
            yield return new SystemTweak
            {
                Id = "store-behind", Title = "Store apps can't run in the background", Restart = true,
                Detail = "Stops apps like Weather or WhatsApp from working while you play. Their messages can come late. Microsoft only promises this for Windows Pro, so on Home it may do nothing",
                Blocker = () => Native.WindowsBuild() >= 22000 ? null : "Windows 10 has its own switch for this",
                Settings = new[] { "store-behind" }, Value = "2"
            };
            yield return new SystemTweak
            {
                Id = "faststart", Title = "Real shutdown",
                Detail = "Windows normally only half shuts down, so old problems come back the next day. Starting takes a few seconds longer",
                Settings = new[] { "faststart" }, Value = "0"
            };
            yield return new SystemTweak
            {
                Id = "throttle", Title = "Apps behind the game keep their speed", Restart = true,
                Detail = "For people who stream or record. Windows stops slowing down OBS or Discord to save power",
                Blocker = () => Native.HasBattery() ? "Empties a laptop battery" : null,
                Settings = new[] { "throttle" }, Value = "1"
            };
            yield return new SystemTweak
            {
                Id = "reserve", Title = "Less processor time set aside", Restart = true,
                Detail = "Windows keeps 20% free for background work while sound or video plays. This makes it 10%, the lowest it accepts. A small one",
                Settings = new[] { "reserve" }, Value = "10"
            };
            yield return new SystemTweak
            {
                Id = "card-wait", Group = Groups.Ping, Title = "Network card doesn't collect packets", Restart = true,
                Detail = "Each packet goes to Windows right away. Saves a tiny bit of delay and costs some processor time. Undo it if big downloads make the PC slow",
                Settings = Machine.CableSettings(SystemSettings.CardWait), Value = "0"
            };
            yield return LessData();
        }

        /// <summary>1 is what Windows needs to stay safe and up to date. Company PCs can go down to 0, and that stays.</summary>
        static Tweak LessData()
        {
            return Retired(new SystemTweak
            {
                Id = "diagnostics", Title = "Less data to Microsoft",
                Detail = "Windows only sends what it needs to stay safe and up to date. For privacy, not for FPS. Windows' settings will say your organization manages this, and that's this",
                Settings = new[] { "diagnostics" }, Value = "1",
                On = () => { string now = Machine.ReadSystem("diagnostics"); return now == "0" || now == "1"; }
            });
        }

        const string NoFso = "DISABLEDXMAXIMIZEDWINDOWEDMODE";

        static RegistryTweak Reg(string id, string group, string title, string detail, params RegEdit[] edits)
        {
            return new RegistryTweak { Id = id, Group = group, Title = title, Detail = detail, Edits = edits.ToList() };
        }

        static Tweak Optional(Tweak t) { t.Extra = true; return t; }
        static Tweak Retired(Tweak t) { t.Extra = t.Retired = true; return t; }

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

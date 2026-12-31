// Step-by-step help for the things an app can't or shouldn't finish by itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace WyTweaks
{
    public sealed class Guide
    {
        public string Id, Title, Why, Note, ActionLabel, ActionUri;
        public string[] Steps;
        public bool Numbered = true;
        public bool Bios, Bar;  // has the button that restarts into the BIOS, for the RAM or for Resizable BAR
        public bool Shaders;    // has the button that clears the saved shaders
    }

    public static class Guides
    {
        public static List<Guide> All()
        {
            string maker = BoardMaker();
            List<Guide> g = new List<Guide>();
            List<string> ram = new List<string>();
            if (Machine.HasUefi()) ram.Add("Press the button below. Your PC restarts right away and opens the BIOS");
            else ram.Add("Restart and keep tapping " + BiosKey(maker) + " as soon as the screen goes black" + (maker == null ? "" : ". Your PC or board is from " + maker));
            ram.AddRange(BiosSteps());
            ram.Add("Wait. The first start can stay black for a few minutes while the PC tests the RAM");
            if (Machine.HasUefi()) ram.Add("WyTWEAKS opens by itself and tells you if it worked");
            g.Add(new Guide
            {
                Id = "ram", Title = "Run your RAM at full speed",
                Why = "New RAM often runs slower than the box says until you switch on EXPO or XMP. Only the BIOS can do that",
                Steps = ram.ToArray(), Bios = Machine.HasUefi(),
                Note = "If it won't start or crashes later, go back and switch the profile off. " + BitLocker
            });
            g.Add(new Guide
            {
                Id = "internet", Title = "Get a steadier ping",
                Why = "Lag spikes often come from Wi-Fi or a busy connection",
                Steps = new[]
                {
                    "Connect the PC to the router with a cable if you can",
                    "No cable? Join the router's 5 GHz or 6 GHz network, often the name that ends in 5G",
                    "On Wi-Fi, switch Bluetooth off while you play if you don't need it. Both often share one antenna",
                    "Ping jumps on Wi-Fi with a strong signal? Install the newest Wi-Fi driver from the maker of your PC or mainboard",
                    "In Fortnite, open Settings, then Game, and pick the Matchmaking Region with the lowest ping",
                    "Pause downloads, uploads and streams on the same connection"
                },
                ActionLabel = "Open the Wi-Fi list", ActionUri = "ms-availablenetworks:"
            });
            g.Add(new Guide
            {
                Id = "driver", Title = "Update your graphics driver",
                Why = "New Fortnite seasons often come with a driver made for them",
                Steps = Checkup.HasNvidia()
                    ? new[] { "Open the NVIDIA App with the button below", "Go to Drivers and install the newest Game Ready driver", "Restart the PC" }
                    : new[] { "Open your graphics card's own app with the button below", "Install the newest driver it offers", "Restart the PC" },
                Note = "The first matches after a driver update can stutter while the game rebuilds its shaders. That goes away.",
                ActionLabel = DriverApp()[0], ActionUri = DriverApp()[1]
            });
            g.Add(new Guide
            {
                Id = "stutter", Title = "Fix stutter after an update",
                Why = "Fortnite saves little programs for your graphics card, called shaders. After an update the old ones can cause stutter",
                Steps = new[]
                {
                    "Close Fortnite and press the button below",
                    "Start Fortnite and play a match or two while it builds new ones. They stutter more at first, and that's normal",
                    "Still stuttering after a few matches? Restart the PC and clear them again before you open a game"
                },
                Shaders = true
            });
            g.Add(Stretched());
            if (Machine.HasUefi())
                g.Add(new Guide
                {
                    Id = "bar", Title = "Turn on Resizable BAR",
                    Why = "Lets the processor reach all of the graphics card's memory at once. It gives some games a few more FPS",
                    Steps = new[] { "Press the button below. Your PC restarts right away and opens the BIOS" }.Concat(BarSteps())
                        .Concat(new[] { "WyTWEAKS opens by itself. For NVIDIA cards, Your PC then says if it's on" }).ToArray(),
                    Bar = true,
                    Note = "Works with NVIDIA from the RTX 30 series on, AMD from the RX 6000 series on, and Intel Arc. Can't find it? Your board needs a newer BIOS or doesn't have it. " + BitLocker
                });
            g.Add(new Guide
            {
                Id = "overlays", Title = "Switch off overlays",
                Why = "Every overlay draws on top of the game and costs a little",
                Steps = new[] { "Discord: User Settings, Game Overlay, off", "Steam: Settings, In Game, overlay off", "NVIDIA App: Settings, NVIDIA Overlay, off if you don't record clips" }
            });
            g.Add(new Guide
            {
                Id = "measure", Title = "Check if it really helped",
                Why = "Feeling faster and being faster aren't the same",
                Steps = new[] { "Tick Show the FPS counter on the Fortnite page", "Stand in the same spot on the same Creative map and write down the FPS", "Apply one tweak, restart the game, and look again from the same spot", "No difference? Press Undo next to it" }
            });
            g.Add(new Guide
            {
                Id = "left-alone", Title = "What WyTWEAKS leaves alone", Numbered = false,
                Why = "Things other tweak apps change, and why this one doesn't",
                Steps = new[]
                {
                    "Windows security, like Defender, memory integrity and CPU fixes. They keep your account safe, and that's worth more than a few FPS",
                    "TCP tweaks, like Nagle. Fortnite's matches don't use TCP, so they can't lower your ping",
                    "Another DNS. It changes how fast websites open, not your ping",
                    "Timer and boot tweaks, like HPET. They can make stutter worse",
                    "CPU priority tweaks in the registry. No good proof they do anything on a modern PC",
                    "Switching off lots of Windows services. Most of them only wait and use almost no processor time, and it can break updates, the Store or Bluetooth",
                    "Overclocking. Too risky for one button"
                }
            });
            return g;
        }

        public const string BitLocker = "If Windows asks for a BitLocker key afterwards, it's on account.microsoft.com under Devices.";

        public static string[] BiosSteps()
        {
            return new[] { ProfileHint(BoardMaker()), "Pick Profile 1", "Save and exit, usually with F10" };
        }

        public static string[] BarSteps()
        {
            return new[] { "Look for Resizable BAR, also written Re-Size BAR, often at the top or under PCIe settings. On AMD boards it can be called Smart Access Memory",
                           "Turn it on or set it to Auto. If there is Above 4G Decoding, turn that on first", "Save and exit, usually with F10" };
        }

        static Guide Stretched()
        {
            Guide g = new Guide
            {
                Id = "stretched", Title = "Black bars with a stretched resolution",
                Why = "The graphics card has to be told to fill the whole screen. You only do this once",
                Note = "Want another size? You can make your own in the same app. Then open WyTWEAKS again, and it's in the list."
            };
            const string last = "Start Fortnite again";
            if (Checkup.HasNvidia())
            {
                g.Steps = new[] { "Open the NVIDIA Control Panel with the button below", "Go to Adjust desktop size and position", "Pick Full-screen, and set Perform scaling on to GPU",
                                  "Tick Override the scaling mode set by games and programs, then press Apply", last };
                g.ActionLabel = "Open the NVIDIA Control Panel";
                g.ActionUri = @"shell:AppsFolder\NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj!NVIDIACorp.NVIDIAControlPanel";
            }
            else if (Checkup.Gpus.Any(n => n.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) < 0))
                g.Steps = new[] { "Open AMD Software and go to its display settings", "Turn on GPU Scaling", "Set Scaling Mode to Full panel", last };
            else g.Steps = new[] { "Open Intel's graphics app and go to its display settings", "Set Scaling to Stretched or Full screen", last };
            return g;
        }

        /// <summary>The app that updates the graphics driver: what the button says and what it opens.</summary>
        public static string[] DriverApp()
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string nvidia = Path.Combine(programs, @"NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe"), amd = Path.Combine(programs, @"AMD\CNext\CNext\RadeonSoftware.exe");
            if (Checkup.HasNvidia()) return File.Exists(nvidia) ? new[] { "Open the NVIDIA App", nvidia } : new[] { "Get the NVIDIA App", "https://www.nvidia.com/en-us/software/nvidia-app/" };
            if (Checkup.Gpus.Any(n => n.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) < 0))
                return File.Exists(amd) ? new[] { "Open AMD Software", amd } : new[] { "Get AMD Software", "https://www.amd.com/en/support/download/drivers.html" };
            return new[] { "Get Intel's driver app", "https://www.intel.com/content/www/us/en/support/detect.html" };
        }

        static string BoardMaker()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                if (k == null) return null;
                string all = (k.GetValue("SystemManufacturer") as string) + "|" + (k.GetValue("BaseBoardManufacturer") as string);
                string[,] known =
                {
                    { "Alienware", "Alienware" }, { "Dell", "Dell" }, { "Hewlett", "HP" }, { "HP", "HP" }, { "Lenovo", "Lenovo" }, { "Acer", "Acer" },
                    { "ASUS", "ASUS" }, { "Micro-Star", "MSI" }, { "ASRock", "ASRock" }, { "NZXT", "NZXT" }, { "Gigabyte", "Gigabyte" }
                };
                for (int i = 0; i < known.GetLength(0); i++)
                    if (all.IndexOf(known[i, 0], StringComparison.OrdinalIgnoreCase) >= 0) return known[i, 1];
                return null;
            }
        }

        public static string BiosKey(string maker)
        {
            switch (maker)
            {
                case "Gigabyte": case "MSI": case "NZXT": return "Delete";
                case "ASUS": return "Delete or F2";
                case "Dell": case "Alienware": return "F2";
                case "HP": return "F10";
                case "Lenovo": return "F1 or F2";
                default: return "Delete or F2";
            }
        }

        static string ProfileHint(string maker)
        {
            switch (maker)
            {
                case "Gigabyte": return "Look for XMP/EXPO Profile, often on the Tweaker page";
                case "ASUS": return "Look for EXPO, DOCP or XMP, often on the first page or under AI Tweaker";
                case "MSI": return "Look for the EXPO or XMP button at the top of the first page";
                case "ASRock": return "Look for EXPO or XMP, often under OC Tweaker";
                case "Dell": case "HP": case "Lenovo": case "Acer": case "Alienware":
                    return "Look for EXPO or XMP. Many ready-made PCs don't have it, and then there's nothing to change";
                default: return "Look for EXPO (AMD) or XMP (Intel), often under Memory or Overclocking";
            }
        }
    }
}

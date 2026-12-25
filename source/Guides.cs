// Step-by-step help for the things an app can't or shouldn't change by itself.
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace WyTweaks
{
    public sealed class Guide
    {
        public string Id, Title, Why, Note, ActionLabel, ActionUri;
        public string[] Steps;
        public bool Numbered = true;
    }

    public static class Guides
    {
        public static List<Guide> All()
        {
            string maker = BoardMaker();
            List<Guide> g = new List<Guide>();
            g.Add(new Guide
            {
                Id = "ram", Title = "Run your RAM at full speed",
                Why = "New RAM often runs slower than the box says until you switch on EXPO or XMP",
                Steps = new[]
                {
                    "Restart and keep tapping " + BiosKey(maker) + " as soon as the screen goes black" + (maker == null ? "" : ". Your PC or board is from " + maker),
                    ProfileHint(maker),
                    "Pick Profile 1",
                    "Save and exit, usually with F10",
                    "Wait. The first start can stay black for a few minutes while the PC tests the RAM"
                },
                Note = "If it won't start or crashes later, go back and switch the profile off. If Windows asks for a BitLocker key, " +
                       "it's on account.microsoft.com under Devices. Can't get in with the key? Open recovery settings, then Advanced startup, " +
                       "Troubleshoot, Advanced options, UEFI Firmware Settings.",
                ActionLabel = "Open recovery settings", ActionUri = "ms-settings:recovery"
            });
            g.Add(new Guide
            {
                Id = "monitor", Title = "Set your monitor to its highest Hz",
                Why = "Windows often leaves a new monitor on 60 Hz",
                Steps = new[] { "Open display settings and click Advanced display", "Pick the highest number at Choose a refresh rate", "Not in the list? Use DisplayPort, or the cable that came with the monitor" },
                ActionLabel = "Open display settings", ActionUri = "ms-settings:display-advanced"
            });
            g.Add(new Guide
            {
                Id = "rendering", Title = "Fortnite's Performance mode",
                Why = "Usually the biggest FPS win inside the game",
                Steps = new[] { "In Fortnite, open Settings, then Video", "Set Rendering Mode to Performance", "Set Meshes to Low and 3D Resolution to 100%", "Press Apply and restart the game" },
                Note = "Still low on FPS? Lower 3D Resolution 10% at a time."
            });
            g.Add(new Guide
            {
                Id = "internet", Title = "Get a steadier ping",
                Why = "Lag spikes often come from Wi-Fi or a busy connection",
                Steps = new[]
                {
                    "Connect the PC to the router with a cable if you can",
                    "No cable? Join the router's 5 GHz or 6 GHz network, often the name that ends in 5G",
                    "In Fortnite, open Settings, then Game, and pick the Matchmaking Region with the lowest ping",
                    "Pause downloads and streams on the same connection"
                },
                ActionLabel = "Open network settings", ActionUri = "ms-settings:network"
            });
            g.Add(new Guide
            {
                Id = "driver", Title = "Update your graphics driver",
                Why = "New Fortnite seasons often come with a driver made for them",
                Steps = Checkup.HasNvidia()
                    ? new[] { "Open the NVIDIA App, or get it from nvidia.com", "Go to Drivers and install the newest Game Ready driver", "Restart the PC" }
                    : new[] { "Open your graphics card's own app: AMD Software, or Intel Graphics Software", "Install the newest driver it offers", "Restart the PC" },
                Note = "The first matches after a driver update can stutter while the game rebuilds its shaders. That goes away."
            });
            if (Checkup.HasNvidia())
                g.Add(new Guide
                {
                    Id = "nvidia", Title = "NVIDIA settings for Fortnite",
                    Why = "Keeps the card at full speed only while you play",
                    Steps = new[]
                    {
                        "Open the NVIDIA App, go to Graphics and pick Fortnite",
                        "Set Power management mode to Prefer maximum performance",
                        "Leave Vertical sync on Use the 3D application setting",
                        "Leave Low latency mode alone. Reflex in the game already does that job"
                    }
                });
            g.Add(new Guide
            {
                Id = "gpu-scheduling", Title = "Try GPU scheduling",
                Why = "Helps some PCs, does nothing on others, so compare before and after",
                Steps = new[] { "Open graphics settings", "Look for Hardware-accelerated GPU scheduling, on Windows 11 under Advanced graphics settings", "Switch it on, restart and play a few matches", "Not better? Switch it off again" },
                ActionLabel = "Open graphics settings", ActionUri = "ms-settings:display-advancedgraphics"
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
                    "Network registry tweaks, like Nagle and throttling. No good proof they lower ping in Fortnite",
                    "Timer and boot tweaks, like HPET. They can make stutter worse",
                    "Deleting Windows parts or services. Hard to undo, and it can break updates",
                    "Overclocking. Too risky for one button"
                }
            });
            return g;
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
                    if (all.IndexOf(known[i, 0], System.StringComparison.OrdinalIgnoreCase) >= 0) return known[i, 1];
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

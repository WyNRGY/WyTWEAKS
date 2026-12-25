// Apps that start together with Windows. Stopping one flips the same switch as Task Manager's Startup page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WyTweaks
{
    public static class StartupApps
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        /// <summary>Only apps that were set up for this user. The others need administrator rights.</summary>
        public static List<Tweak> All()
        {
            List<Tweak> list = new List<Tweak>();
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Places.RegistryPrefix + Run))
                if (k != null)
                    foreach (string name in k.GetValueNames().Where(n => n.Length > 0))
                        list.Add(One("Run", name, k.GetValue(name) as string));
            if (Directory.Exists(Places.StartupFolder))
                foreach (string file in Directory.GetFiles(Places.StartupFolder).Where(f => !f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)))
                    list.Add(One("StartupFolder", Path.GetFileName(file), null));
            return list.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static Tweak One(string kind, string name, string command)
        {
            string title = kind == "Run" ? name : Path.GetFileNameWithoutExtension(name), detail = "From your Startup folder";
            Match m = Regex.Match(command ?? "", "^\\s*\"?(.+?\\.exe)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string exe = m.Groups[1].Value;
                detail = Path.GetFileName(exe);
                if (File.Exists(exe))
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                    // Names like "MicrosoftEdgeAutoLaunch_1361BA3A..." mean nothing to people.
                    bool cryptic = Regex.IsMatch(name, @"[0-9A-Fa-f]{12,}|\d+\.\d+\.\d+");
                    if (cryptic && !string.IsNullOrWhiteSpace(v.FileDescription)) title = v.FileDescription.Trim();
                    if (!string.IsNullOrWhiteSpace(v.CompanyName)) detail += ", " + v.CompanyName.Trim();
                }
            }
            return new RegistryTweak
            {
                Id = "start:" + kind + ":" + name, Group = Groups.Startup, Title = title, Detail = detail, Extra = true,
                Edits = new List<RegEdit>
                {
                    new RegEdit
                    {
                        Path = Approved + kind, Name = name,
                        Next = o => new byte[] { 3, 0, 0, 0 }.Concat(BitConverter.GetBytes(DateTime.Now.ToFileTime())).ToArray(),
                        Ok = o => o is byte[] && ((byte[])o).Length > 0 && (((byte[])o)[0] & 1) == 1     // odd = switched off
                    }
                }
            };
        }
    }
}

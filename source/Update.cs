// Getting new versions from GitHub, and the desktop icon.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WyTweaks
{
    public sealed class Release
    {
        public Version Version;
        public string Sha256;
    }

    /// <summary>
    /// Every release has a small update.txt: the version on the first line, the
    /// SHA-256 of WyTWEAKS.exe on the second. This is the only thing the app does online.
    /// </summary>
    public static class Updater
    {
        public static Version Mine { get { return Short(Assembly.GetExecutingAssembly().GetName().Version); } }

        static Version Short(Version v) { return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); }

        /// <summary>The newest release if it is newer than this app, otherwise null.</summary>
        public static Release Newer(string baseUrl, Version mine)
        {
            Release r = Parse(Encoding.UTF8.GetString(Get(baseUrl + "latest/download/update.txt", 10000)));
            return r.Version > mine ? r : null;
        }

        public static Release Parse(string text)
        {
            Match m = Regex.Match(text, @"\A(\d{1,4}\.\d{1,4}\.\d{1,4})\r?\n([0-9a-f]{64})\s*\z");
            if (!m.Success) throw new InvalidDataException("GitHub sent something unexpected.");
            return new Release { Version = new Version(m.Groups[1].Value), Sha256 = m.Groups[2].Value };
        }

        /// <summary>Downloads the release, checks it, and puts it where the running exe is.</summary>
        public static void Install(Release r, string baseUrl, string exe)
        {
            byte[] data = Get(baseUrl + "download/v" + r.Version + "/WyTWEAKS.exe", 60000);
            using (SHA256 sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant() != r.Sha256)
                    throw new InvalidDataException("The download was damaged, so nothing was changed. Try again.");
            string fresh = exe + ".new", old = exe + ".old";
            File.WriteAllBytes(fresh, data);
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);        // Windows lets you rename a program while it runs, but not overwrite it
            try { File.Move(fresh, exe); }
            catch { File.Move(old, exe); throw; }
        }

        /// <summary>Removes the previous version after an update. True when there was one.</summary>
        public static bool CleanUp(string exe)
        {
            string old = exe + ".old";
            if (!File.Exists(old)) return false;
            for (int i = 0; i < 20; i++)
            {
                try { File.Delete(old); break; }
                catch (IOException) { System.Threading.Thread.Sleep(100); }     // still closing
                catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(100); }
            }
            return true;
        }

        static byte[] Get(string url, int timeout)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2, which GitHub needs
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "WyTWEAKS";
            q.Timeout = q.ReadWriteTimeout = timeout;
            using (WebResponse a = q.GetResponse())
            using (Stream s = a.GetResponseStream())
            using (MemoryStream m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }
    }

    /// <summary>Keeps a copy of the app in its own folder and puts an icon for it on the desktop.</summary>
    public static class DesktopIcon
    {
        static string Copy { get { return Path.Combine(Places.DataDir, "WyTWEAKS.exe"); } }
        static string Link { get { return Path.Combine(Places.Desktop, "WyTWEAKS.lnk"); } }

        public static bool Exists { get { return File.Exists(Link) && File.Exists(Copy); } }

        public static void Add(string exe)
        {
            Directory.CreateDirectory(Places.DataDir);
            if (!Same(exe, Copy)) File.Copy(exe, Copy, true);
            IShellLinkW link = (IShellLinkW)new ShellLink();
            link.SetPath(Copy);
            link.SetWorkingDirectory(Places.DataDir);
            link.SetDescription("Fortnite tweaks for Windows");
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(Link, true);
        }

        /// <summary>When a newer download is opened, the copy behind the desktop icon follows.</summary>
        public static void Refresh(string exe)
        {
            if (!File.Exists(Copy) || Same(exe, Copy)) return;
            Version mine = new Version(FileVersionInfo.GetVersionInfo(exe).FileVersion), its;
            if (Version.TryParse(FileVersionInfo.GetVersionInfo(Copy).FileVersion, out its) && its >= mine) return;
            try { File.Copy(exe, Copy, true); } catch (IOException) { }     // in use right now: next time
        }

        static bool Same(string a, string b) { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath(IntPtr s, int n, IntPtr find, uint flags);
            void GetIDList(out IntPtr id);
            void SetIDList(IntPtr id);
            void GetDescription(IntPtr s, int n);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory(IntPtr s, int n);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments(IntPtr s, int n);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation(IntPtr s, int n, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }
    }
}

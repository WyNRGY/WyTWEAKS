using System.Reflection;

// To put out an update: raise both version numbers, write what's new in
// RELEASE_NOTES.md and push to main. GitHub tests it, releases it, and
// everyone's app offers it.
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

[assembly: AssemblyTitle("WyTWEAKS")]
[assembly: AssemblyProduct("WyTWEAKS")]
[assembly: AssemblyDescription("Fortnite tweaks for Windows")]
[assembly: AssemblyCompany("wynrgy")]
[assembly: AssemblyCopyright("Made by wynrgy")]

namespace WyTweaks
{
    public static class Info
    {
        public const string Releases = "https://github.com/WyNRGY/WyTWEAKS/releases/";
    }
}

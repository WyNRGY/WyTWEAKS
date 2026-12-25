// The window, plus three command line switches: --status, --apply and --undo.
// They write what happened to %LOCALAPPDATA%\WyTWEAKS\report.txt.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace WyTweaks
{
    public sealed class Outcome
    {
        public Tweak Tweak;
        public string Error;    // null when it worked
    }

    public static class Runner
    {
        public static List<Outcome> Apply(IEnumerable<Tweak> tweaks, Backup b)
        {
            return Each(tweaks, t =>
            {
                t.Apply(b);
                if (!t.IsOn()) throw new InvalidOperationException("Windows didn't keep the change.");
            });
        }

        public static List<Outcome> Undo(IEnumerable<Tweak> tweaks, Backup b)
        {
            return Each(tweaks.Where(t => b.Has(t.Id)), t => t.Undo(b));
        }

        static List<Outcome> Each(IEnumerable<Tweak> tweaks, Action<Tweak> work)
        {
            List<Outcome> done = new List<Outcome>();
            foreach (Tweak t in tweaks.ToList())
            {
                Outcome o = new Outcome { Tweak = t };
                try { work(t); } catch (Exception e) { o.Error = e.Message; }
                done.Add(o);
            }
            return done;
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0) return CommandLine(args[0]);
            new Application().Run(new Ui().Window);
            return 0;
        }

        static int CommandLine(string verb)
        {
            StringBuilder log = new StringBuilder("WyTWEAKS " + verb + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n");
            Backup b = new Backup();
            List<Tweak> all = Tweaks.All();
            List<Outcome> did = new List<Outcome>();
            if (verb == "--apply") did = Runner.Apply(all.Where(t => t.WhyNot() == null && t.Recommended && !t.IsOn()), b);
            else if (verb == "--undo") did = Runner.Undo(all, b);
            else if (verb != "--status") return 2;

            foreach (Outcome o in did) log.AppendLine((o.Error == null ? "DONE    " : "FAILED  ") + o.Tweak.Title + (o.Error == null ? "" : ": " + o.Error));
            log.AppendLine();
            foreach (Tweak t in all)
            {
                string no = t.WhyNot();
                log.AppendLine((no != null ? "n/a  " : t.IsOn() ? "on   " : "off  ") + t.Title + (no != null ? " (" + no + ")" : b.Has(t.Id) ? " (set by WyTWEAKS)" : ""));
            }
            log.AppendLine();
            foreach (Finding f in Checkup.Run()) log.AppendLine((f.Good ? "good " : "look ") + f.Title + ": " + f.Text);
            Directory.CreateDirectory(Places.DataDir);
            File.WriteAllText(Path.Combine(Places.DataDir, "report.txt"), log.ToString());
            return did.Any(o => o.Error != null) ? 1 : 0;
        }
    }

    public sealed class Ui
    {
        public readonly Window Window;
        readonly StackPanel tweakList, checkList;
        readonly Button apply, undo;
        readonly TextBlock status;
        readonly List<Tweak> tweaks = Tweaks.All();
        readonly Dictionary<Tweak, CheckBox> picks = new Dictionary<Tweak, CheckBox>();
        readonly Dictionary<string, bool> choice = new Dictionary<string, bool>();
        readonly Backup backup = new Backup();

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        public Ui()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
                Window = (Window)XamlReader.Load(s);
            // Small laptop screens: keep the Apply button above the taskbar.
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
            tweakList = (StackPanel)Window.FindName("TweakList");
            checkList = (StackPanel)Window.FindName("CheckList");
            apply = (Button)Window.FindName("ApplyButton");
            undo = (Button)Window.FindName("UndoButton");
            status = (TextBlock)Window.FindName("Status");

            apply.Click += delegate
            {
                List<Outcome> r = Runner.Apply(picks.Where(p => p.Value.IsEnabled && p.Value.IsChecked == true).Select(p => p.Key), backup);
                Refresh();
                Say(r, "Applied");
            };
            undo.Click += delegate { List<Outcome> r = Runner.Undo(tweaks, backup); Refresh(); Say(r, "Undid"); };
            Window.SourceInitialized += delegate
            {
                int on = 1;     // dark title bar
                DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle, 20, ref on, 4);
            };

            Refresh();
            status.Text = "No admin rights needed. Everything here can be undone.";
            Thread t = new Thread(() =>
            {
                List<Finding> f = Checkup.Run();
                Window.Dispatcher.BeginInvoke(new Action(() => ShowFindings(f)));
            });
            t.IsBackground = true;
            t.Start();
        }

        void Say(List<Outcome> r, string verb)
        {
            int ok = r.Count(o => o.Error == null);
            string s = verb + " " + ok + (ok == 1 ? " tweak." : " tweaks.");
            foreach (Outcome o in r.Where(o => o.Error != null)) s += " " + o.Tweak.Title + ": " + o.Error;
            status.Text = s;
            status.Foreground = r.Any(o => o.Error != null) ? Brush("Accent") : Window.Foreground;
        }

        Brush Brush(string key) { return (Brush)Window.FindResource(key); }

        TextBlock Text(string s, double size, bool muted, bool strong)
        {
            TextBlock t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap };
            t.Foreground = muted ? Brush("Muted") : Window.Foreground;
            if (strong) t.FontWeight = FontWeights.SemiBold;
            return t;
        }

        void Refresh()
        {
            tweakList.Children.Clear();
            picks.Clear();
            foreach (Tweak t in tweaks) tweakList.Children.Add(Row(t));
            undo.IsEnabled = tweaks.Any(t => backup.Has(t.Id));
            UpdateApply();
        }

        void UpdateApply() { apply.IsEnabled = picks.Values.Any(c => c.IsEnabled && c.IsChecked == true); }

        UIElement Row(Tweak t)
        {
            string no = t.WhyNot();
            bool on = false;
            if (no == null) { try { on = t.IsOn(); } catch (Exception e) { no = e.Message; } }
            bool ours = backup.Has(t.Id);

            StackPanel words = new StackPanel();
            words.Children.Add(Text(t.Title, 15, no != null, true));
            TextBlock detail = Text(t.Detail, 13, true, false);
            detail.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(detail);

            CheckBox pick = new CheckBox { Style = (Style)Window.FindResource("Pick"), Content = words };
            AutomationProperties.SetName(pick, t.Title);
            pick.IsEnabled = no == null && !on;
            bool wanted;
            pick.IsChecked = on || (no == null && (choice.TryGetValue(t.Id, out wanted) ? wanted : t.Recommended));
            RoutedEventHandler changed = delegate { choice[t.Id] = pick.IsChecked == true; UpdateApply(); };
            pick.Checked += changed;
            pick.Unchecked += changed;
            picks[t] = pick;

            StackPanel side = new StackPanel { Margin = new Thickness(20, 1, 0, 0), MinWidth = 74 };
            side.Children.Add(Text(no ?? (on ? (ours ? "On" : "Already on") : "Off"), 13, !(on && ours), false));
            ((TextBlock)side.Children[0]).MaxWidth = 130;
            if (ours)
            {
                Button u = new Button { Style = (Style)Window.FindResource("Link"), Content = "Undo", Margin = new Thickness(0, 3, 0, 0) };
                AutomationProperties.SetName(u, "Undo " + t.Title);
                u.Click += delegate
                {
                    List<Outcome> r = Runner.Undo(new[] { t }, backup);
                    choice[t.Id] = false;
                    Refresh();
                    Say(r, "Undid");
                };
                side.Children.Add(u);
            }

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(side, 1);
            g.Children.Add(pick);
            g.Children.Add(side);
            return new Border { BorderBrush = Brush("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 11, 0, 11), Child = g };
        }

        public void ShowFindings(List<Finding> found)
        {
            checkList.Children.Clear();
            foreach (Finding f in found)
            {
                StackPanel p = new StackPanel { Margin = new Thickness(0, 9, 0, 9) };
                DockPanel head = new DockPanel();
                TextBlock mark = Text(f.Good ? "Good" : "Look at this", 13, f.Good, false);
                if (!f.Good) mark.Foreground = Brush("Accent");
                DockPanel.SetDock(mark, Dock.Right);
                head.Children.Add(mark);
                head.Children.Add(Text(f.Title, 14, false, true));
                p.Children.Add(head);
                TextBlock body = Text(f.Text, 13, true, false);
                body.Margin = new Thickness(0, 2, 0, 0);
                p.Children.Add(body);
                if (f.ActionUri != null)
                {
                    string uri = f.ActionUri;
                    Button b = new Button { Style = (Style)Window.FindResource("Link"), Content = f.ActionLabel, Margin = new Thickness(0, 5, 0, 0) };
                    b.Click += delegate { Process.Start(uri); };
                    p.Children.Add(b);
                }
                checkList.Children.Add(p);
            }
        }
    }
}

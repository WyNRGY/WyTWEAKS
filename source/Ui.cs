// The window. The layout is in MainWindow.xaml, the logo in Logo.xaml.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace WyTweaks
{
    public sealed partial class Ui
    {
        public readonly Window Window;
        readonly List<Tweak> tweaks = Tweaks.All();
        readonly Dictionary<Tweak, CheckBox> picks = new Dictionary<Tweak, CheckBox>();
        readonly Dictionary<string, bool> choice = new Dictionary<string, bool>();
        readonly Dictionary<string, Expander> guides = new Dictionary<string, Expander>();
        readonly Backup backup = new Backup();
        readonly string exe = Assembly.GetExecutingAssembly().Location;
        readonly Button apply, undo, update, desktop;
        readonly TextBlock status, version;
        string specs = "";
        bool busy;
        Action askedYes, askedNo;
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        int left;

        // name in the XAML, title, line below it, has the Apply bar
        static readonly string[][] Pages =
        {
            new[] { "Fortnite", "Fortnite", "Changes the game's own settings file. Close Fortnite before you apply", "bar" },
            new[] { "Potato", "Potato mode", "Ugly on purpose, for weak PCs or as much FPS as possible. Close Fortnite before you apply", "bar" },
            new[] { "Ping", "Ping", "Stops what makes your ping jump. How far away the servers are is something no app can change", "bar" },
            new[] { "Windows", "Windows", "Settings that get in the way of games", "bar" },
            new[] { "System", "Power", "Settings for the whole PC: power, graphics card and what runs in the background", "bar" },
            new[] { "Startup", "Startup apps", "Tick the apps that shouldn't start together with Windows. You can still open them yourself", "bar" },
            new[] { "Pc", "Your PC", "", "bar" },
            new[] { "Guides", "Guides", "What an app can't finish by itself, step by step", "" }
        };

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        public Ui() : this(false) { }

        public Ui(bool justUpdated)
        {
            Window = (Window)Load("MainWindow.xaml");
            Find<Image>("Logo").Source = (ImageSource)Load("Logo.xaml");
            // Small laptop screens: keep the Apply button above the taskbar.
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
            apply = Find<Button>("ApplyButton");
            undo = Find<Button>("UndoButton");
            update = Find<Button>("UpdateButton");
            desktop = Find<Button>("DesktopButton");
            status = Find<TextBlock>("Status");
            version = Find<TextBlock>("VersionText");

            foreach (string[] page in Pages)
            {
                string name = page[0];
                Find<RadioButton>(name + "Tab").Checked += delegate { Open(name); };
            }
            apply.Click += delegate
            {
                ApplyThese(Picked(null).ToList());
            };
            // Clearing the choices is a fresh start: nothing optional stays ticked.
            undo.Click += delegate
            {
                Change(Doing("Undoing", tweaks.Where(t => backup.Has(t.Id))), "Undid", () => Runner.Undo(tweaks, backup), () => choice.Clear(), null);
            };
            Find<Button>("AskYes").Click += delegate { Answer(askedYes); };
            Find<Button>("AskNo").Click += delegate { Answer(askedNo); };
            Find<Grid>("AskLayer").PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; Answer(askedNo); } };
            clock.Tick += delegate { Tick(); };
            desktop.Click += delegate
            {
                try { DesktopIcon.Add(exe); }
                catch (Exception e) { version.Text = "Couldn't make the icon. " + e.Message; }
                ShowDesktop();
            };
            Window.SourceInitialized += delegate
            {
                int on = 1;     // dark title bar
                DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle, 20, ref on, 4);
            };

            foreach (Tweak t in tweaks) InGame.Recall(t, backup);
            FillGuides();
            Refresh();
            ShowDesktop();
            Show("Fortnite");
            version.Text = "Version " + Updater.Mine;
            status.Text = justUpdated ? "Updated to version " + Updater.Mine + "." : "Nothing changes without you, and you can undo every tweak.";

            InBackground(() => Checkup.Specs(), (s, error) => { if (error == null) { specs = s; if (Current == "Pc") Open("Pc"); } });
            if (!Places.LiveSystem) return;
            CheckAgain();
            WatchGame(5);
            LookForUpdate();
        }

        void CheckAgain()
        {
            InBackground(() => Checkup.Run(), (f, error) => { if (error == null) ShowFindings(f); });
        }

        static object Load(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return XamlReader.Load(s);
        }

        T Find<T>(string name) { return (T)Window.FindName(name); }
        Brush Brush(string key) { return (Brush)Window.FindResource(key); }

        /// <summary>Does slow work on its own thread and hands the result, or the error, back to the window.</summary>
        void InBackground<T>(Func<T> work, Action<T, Exception> then)
        {
            Thread t = new Thread(() =>
            {
                T result = default(T);
                Exception error = null;
                try { result = work(); } catch (Exception e) { error = e; }
                Window.Dispatcher.BeginInvoke(new Action(() => then(result, error)));
            });
            t.IsBackground = true;
            t.Start();
        }

        // -------------------------------------------------------------- pages

        string Current { get { return Pages.Select(p => p[0]).FirstOrDefault(p => Find<RadioButton>(p + "Tab").IsChecked == true); } }

        public void Show(string page) { Find<RadioButton>(page + "Tab").IsChecked = true; }

        void Open(string name)
        {
            foreach (string[] p in Pages) Find<ScrollViewer>(p[0] + "Page").Visibility = p[0] == name ? Visibility.Visible : Visibility.Collapsed;
            string[] page = Pages.First(p => p[0] == name);
            Find<TextBlock>("PageTitle").Text = page[1];
            Find<TextBlock>("PageText").Text = name == "Pc" ? specs : page[2];
            Find<Border>("ActionBar").Visibility = page[3] == "bar" ? Visibility.Visible : Visibility.Collapsed;
        }

        public void OpenGuide(string id)
        {
            if (id == "startup") { Show("Startup"); return; }
            Show("Guides");
            foreach (KeyValuePair<string, Expander> g in guides) g.Value.IsExpanded = g.Key == id;
            Window.UpdateLayout();
            guides[id].BringIntoView();
        }

        // -------------------------------------------------------------- update and desktop icon

        void LookForUpdate()
        {
            InBackground(() => Updater.Newer(Info.Releases, Updater.Mine), (r, error) =>
            {
                if (error != null) { version.Text += ". Couldn't check for updates"; return; }
                if (r == null) { version.Text += ", the newest"; return; }
                Find<Border>("UpdateBar").Visibility = Visibility.Visible;
                TextBlock text = Find<TextBlock>("UpdateText");
                text.Text = "WyTWEAKS " + r.Version + " is out. Your tweaks and undo stay as they are";
                update.Click += delegate
                {
                    if (busy) return;
                    update.IsEnabled = false;
                    update.Content = "Downloading";
                    InBackground(() => { Updater.Install(r, Info.Releases, exe); return true; }, (ok, failed) =>
                    {
                        if (failed == null)
                        {
                            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
                            Application.Current.Shutdown();
                            return;
                        }
                        text.Text = "The update didn't work. " + failed.Message;
                        update.IsEnabled = true;
                        update.Content = "Try again";
                    });
                };
            });
        }

        void ShowDesktop()
        {
            desktop.IsEnabled = !DesktopIcon.Exists;
            desktop.Content = DesktopIcon.Exists ? "On your desktop" : "Put it on my desktop";
        }

        // -------------------------------------------------------------- tweaks

        /// <summary>Applies or undoes without freezing the window. Windows can take a few seconds.</summary>
        void Change(string doing, string done, Func<List<Outcome>> work, Action then, Action<List<Outcome>> after)
        {
            if (busy) return;
            busy = true;
            apply.IsEnabled = undo.IsEnabled = false;
            status.Text = doing;
            status.Foreground = Window.Foreground;
            InBackground(work, (r, error) =>
            {
                busy = false;
                then();
                Refresh();
                if (Places.LiveSystem) CheckAgain();
                if (error != null) { Tell(error.Message, true); return; }
                Say(r, done);
                if (after != null) after(r);
            });
        }

        static string Doing(string what, IEnumerable<Tweak> some)
        {
            return some.Any(t => t is SystemTweak) ? what + ". Press Yes when Windows asks for permission" : what;
        }

        void ApplyThese(List<Tweak> some)
        {
            Change(Doing("Applying", some), "Applied", () => Runner.Apply(some, backup), () => { }, r =>
            {
                Outcome o = r.FirstOrDefault(x => x.Tweak.NeedsYou && x.Error == null);
                if (o != null) ConfirmPicture(o.Tweak, 15);
            });
        }

        void Tell(string text, bool wrong)
        {
            status.Text = text;
            status.Foreground = wrong ? Brush("Accent") : Window.Foreground;
        }

        void Say(List<Outcome> r, string verb)
        {
            int ok = r.Count(o => o.Error == null);
            string s = verb + " " + Count(ok, "tweak") + ".";
            // One No to Windows' question stops several tweaks, and they all have the same reason.
            foreach (IGrouping<string, Outcome> g in r.Where(o => o.Error != null).GroupBy(o => o.Error))
                s += " " + (g.Count() == 1 ? g.First().Tweak.Title : Count(g.Count(), "tweak") + " didn't work") + ": " + g.Key;
            if (r.Any(o => o.Error == null && o.Tweak.Restart)) s += " Restart your PC to finish.";
            Tell(s, r.Any(o => o.Error != null));
        }

        static string Count(int n, string what) { return n + " " + what + (n == 1 ? "" : "s"); }

        TextBlock Text(string s, double size, bool muted, bool strong)
        {
            TextBlock t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap };
            t.Foreground = muted ? Brush("Muted") : Window.Foreground;
            if (strong) t.FontWeight = FontWeights.SemiBold;
            return t;
        }

        IEnumerable<Tweak> Picked(string group)
        {
            return picks.Where(p => p.Value.IsEnabled && p.Value.IsChecked == true && (group == null || p.Key.Group == group)).Select(p => p.Key).ToList();
        }

        void Refresh()
        {
            picks.Clear();
            lost = InGame.Lost(tweaks, backup);
            foreach (string group in Groups.All)
            {
                StackPanel list = Find<StackPanel>(group + "List");
                list.Children.Clear();
                UIElement card = group == Groups.Fortnite || group == Groups.Potato ? GameCard() : null;
                if (card != null) list.Children.Add(card);
                if (group == Groups.Ping) AddPingCards(list);
                List<Tweak> mine = tweaks.Where(t => t.Group == group).ToList();
                if (group == Groups.Startup)
                {
                    if (mine.Count > 0) list.Children.Add(Block(mine));
                    else list.Children.Add(Text("None of your own apps start with Windows.", 14, true, false));
                    TextBlock more = Text("Apps that start for every user of this PC are only in Windows' own list.", 13, true, false);
                    more.Margin = new Thickness(0, 16, 0, 4);
                    list.Children.Add(more);
                    list.Children.Add(LinkTo("Open Windows' list", "ms-settings:startupapps"));
                }
                else
                {
                    Section(list, "Good for almost everyone", mine.Where(t => !t.Extra).ToList());
                    Section(list, group == Groups.Potato ? null : "Only if you want it", mine.Where(t => t.Extra && !(t is SystemTweak)).ToList());
                    Section(list, "Needs permission. Windows asks once for all of them", mine.Where(t => t is SystemTweak).ToList());
                }
            }
            undo.IsEnabled = tweaks.Any(t => backup.Has(t.Id));
            UpdateApply();
        }

        void Section(StackPanel list, string title, List<Tweak> mine)
        {
            Border block = Block(mine);
            if (block == null) return;
            if (title != null)
            {
                TextBlock head = Text(title, 14, true, false);
                head.Margin = new Thickness(0, list.Children.OfType<TextBlock>().Any() ? 24 : 0, 0, 8);
                list.Children.Add(head);
            }
            list.Children.Add(block);
        }

        Border Block(List<Tweak> mine)
        {
            StackPanel rows = new StackPanel();
            foreach (Tweak t in mine)
            {
                UIElement row = Row(t, rows.Children.Count == 0);
                if (row != null) rows.Children.Add(row);
            }
            if (rows.Children.Count == 0) return null;
            return new Border { Background = Brush("Panel"), CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 4, 20, 4), Child = rows };
        }

        void UpdateApply()
        {
            int n = Picked(null).Count();
            apply.IsEnabled = n > 0 && !busy;
            apply.Content = n == 0 ? "Apply" : "Apply " + Count(n, "tweak");
            foreach (string group in Groups.All)
            {
                int mine = Picked(group).Count();
                Find<RadioButton>(group + "Tab").Tag = mine == 0 ? "" : mine.ToString();
            }
        }

        UIElement Row(Tweak t, bool first)
        {
            string no;
            bool on = false, ours = backup.Has(t.Id);
            if (t.Retired && !ours) return null;
            try { no = t.WhyNot(); if (no == null) { t.FindChosen(); on = t.IsOn(); } }
            catch (Exception e) { no = e.Message; }
            // Tweaks for other Windows versions or other graphics cards would only be noise here.
            if (no != null && no != Fortnite.NotStartedYet && !ours) return null;

            StackPanel words = new StackPanel();
            words.Children.Add(Text(t.Title, 15, no != null, true));
            TextBlock detail = Text(t.Detail, 13, true, false);
            detail.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(detail);

            CheckBox pick = new CheckBox { Style = (Style)Window.FindResource("Pick"), Content = words };
            AutomationProperties.SetName(pick, t.Title);
            pick.IsEnabled = no == null && !on;
            bool wanted;
            bool gone = lost.Contains(t);       // it was on, and Fortnite has something else now
            pick.IsChecked = on || (no == null && (choice.TryGetValue(t.Id, out wanted) ? wanted : t.Recommended || gone));
            RoutedEventHandler changed = delegate { choice[t.Id] = pick.IsChecked == true; UpdateApply(); };
            pick.Checked += changed;
            pick.Unchecked += changed;
            picks[t] = pick;

            TextBlock stateText = Text(no ?? (gone ? "Off again" : State(t, on, ours)), 13, !(on && ours), false);
            stateText.TextAlignment = TextAlignment.Right;
            StackPanel side = new StackPanel { Margin = new Thickness(24, 1, 0, 0), MinWidth = 72, MaxWidth = 140 };
            side.Children.Add(stateText);
            if (ours)
            {
                Button u = new Button { Style = (Style)Window.FindResource("Link"), Content = "Undo", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) };
                AutomationProperties.SetName(u, "Undo " + t.Title);
                u.Click += delegate { Change(Doing("Undoing", new[] { t }), "Undid", () => Runner.Undo(new[] { t }, backup), () => choice[t.Id] = false, null); };
                side.Children.Add(u);
            }

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(side, 1);
            g.Children.Add(pick);
            g.Children.Add(side);
            if (t.Choices != null && t.Choices.Count > 0)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                UIElement below = ChoiceRow(t, pick, stateText, no == null, ours);
                Grid.SetRow(below, 1);
                Grid.SetColumnSpan(below, 2);
                g.Children.Add(below);
            }
            return new Border { BorderBrush = Brush("Line"), BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0), Padding = new Thickness(0, 12, 0, 12), Child = g };
        }

        static string State(Tweak t, bool on, bool ours)
        {
            bool app = t.Group == Groups.Startup;
            return on ? (ours ? (app ? "Stopped" : "On") : (app ? "Already off" : "Already on")) : (app ? "Starts" : "Off");
        }

        /// <summary>The values to choose from, below the text of a tweak. Choosing one also ticks the tweak.</summary>
        UIElement ChoiceRow(Tweak t, CheckBox pick, TextBlock state, bool usable, bool ours)
        {
            WrapPanel row = new WrapPanel { Margin = new Thickness(44, 2, 0, 2) };
            foreach (Choice c in t.Choices)
            {
                string value = c.Value;
                RadioButton b = new RadioButton { Style = (Style)Window.FindResource("Choice"), GroupName = "choice-" + t.Id, Content = c.Label, IsEnabled = usable, Margin = new Thickness(0, 8, 10, 0) };
                b.IsChecked = usable && value == t.Chosen;
                AutomationProperties.SetName(b, t.Title + " " + c.Label);
                b.Checked += delegate
                {
                    t.Chosen = value;
                    bool on = false;
                    try { on = t.IsOn(); } catch (Exception e) { Tell(e.Message, true); }
                    pick.IsEnabled = !on;
                    pick.IsChecked = true;
                    state.Text = State(t, on, ours);
                    UpdateApply();
                };
                row.Children.Add(b);
            }
            if (t.Guide != null)
            {
                Button help = new Button { Style = (Style)Window.FindResource("Link"), Content = t.GuideLabel, Margin = new Thickness(6, 8, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                help.Click += delegate { OpenGuide(t.Guide); };
                row.Children.Add(help);
            }
            return row;
        }

        // -------------------------------------------------------------- your PC and guides

        public void ShowFindings(List<Finding> found)
        {
            StackPanel list = Find<StackPanel>("CheckList");
            list.Children.Clear();
            foreach (Finding f in found) list.Children.Add(Card(f, Buttons(f)));
            int look = found.Count(f => !f.Good);
            Find<RadioButton>("PcTab").Tag = look == 0 ? "" : look.ToString();
        }

        Border Card(Finding f, IEnumerable<Button> actions)
        {
            StackPanel p = new StackPanel();
            DockPanel head = new DockPanel();
            TextBlock mark = Text(f.Label ?? (f.Good ? "Good" : "Look at this"), 13, f.Good || f.Label != null, false);
            if (!f.Good && f.Label == null) mark.Foreground = Brush("Accent");
            DockPanel.SetDock(mark, Dock.Right);
            head.Children.Add(mark);
            head.Children.Add(Text(f.Title, 15, false, true));
            p.Children.Add(head);
            TextBlock body = Text(f.Text, 13, true, false);
            body.Margin = new Thickness(0, 2, 0, 0);
            p.Children.Add(body);
            WrapPanel buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (Button b in actions)
            {
                b.Margin = new Thickness(b.Content is string && b.Style == Window.FindResource("Link") ? 4 : 2, 6, 16, 0);
                b.VerticalAlignment = VerticalAlignment.Center;
                buttons.Children.Add(b);
            }
            if (buttons.Children.Count > 0) p.Children.Add(buttons);
            return new Border { Background = Brush("Panel"), CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 14, 20, 14), Margin = new Thickness(0, 0, 0, 8), Child = p };
        }

        IEnumerable<Button> Buttons(Finding f)
        {
            if (f.FixId == "bios") yield return Do(f.FixLabel, () => AskBios(true));
            if (f.FixId == "bios-bar") yield return Do(f.FixLabel, () => AskBios(false));
            if (f.FixId == "shaders") yield return Do(f.FixLabel, AskShaders);
            Tweak fix = tweaks.FirstOrDefault(t => t.Id == f.FixId);
            if (fix != null) yield return Do(f.FixLabel, () => ApplyThese(new List<Tweak> { fix }));
            foreach (string app in f.Close) yield return CloseButton(app);
            if (f.OpenWhat != null) yield return Do(f.OpenLabel, () => Start(f.OpenWhat));
            if (f.Guide == null) yield break;
            Button how = new Button { Style = (Style)Window.FindResource("Link"), Content = f.Guide == "startup" ? "Choose startup apps" : "Show me how" };
            AutomationProperties.SetName(how, how.Content + ": " + f.Title);
            how.Click += delegate { OpenGuide(f.Guide); };
            yield return how;
        }

        Button Do(string label, Action work)
        {
            Button b = new Button { Style = (Style)Window.FindResource("Secondary"), Content = label, Padding = new Thickness(16, 8, 16, 8) };
            b.Click += delegate { work(); };
            return b;
        }

        Button CloseButton(string app)
        {
            Button b = Do("Close " + app, () => { });
            b.Click += delegate
            {
                b.IsEnabled = false;
                Tell("Closing " + app, false);
                InBackground(() => Apps.Close(app), (gone, error) =>
                {
                    Tell(gone ? app + " is closed." : app + " is still running. It may be asking you something, or it keeps going next to the clock.", !gone);
                    CheckAgain();
                });
            };
            return b;
        }

        void Start(string what)
        {
            try { Process.Start(what); }
            catch (Exception e) { Tell(e.Message, true); }
        }

        // -------------------------------------------------------------- questions

        void Ask(string title, string yes, string no, int seconds, Action onYes, Action onNo, params UIElement[] body)
        {
            askedYes = onYes;
            askedNo = onNo;
            left = seconds;
            Find<TextBlock>("AskTitle").Text = title;
            StackPanel p = Find<StackPanel>("AskBody");
            p.Children.Clear();
            foreach (UIElement e in body) p.Children.Add(e);
            Find<Button>("AskYes").Content = yes;
            Button safe = Find<Button>("AskNo");
            safe.Tag = no;
            safe.Content = seconds > 0 ? no + " (" + seconds + ")" : no;
            Find<Grid>("AskLayer").Visibility = Visibility.Visible;
            safe.Focus();       // Enter picks the careful answer
            if (seconds > 0) clock.Start();
        }

        void Answer(Action then)
        {
            clock.Stop();
            Find<Grid>("AskLayer").Visibility = Visibility.Collapsed;
            then();
        }

        void Tick()
        {
            left--;
            Button safe = Find<Button>("AskNo");
            safe.Content = safe.Tag + " (" + left + ")";
            if (left <= 0) Answer(askedNo);
        }

        /// <summary>A black screen can't be clicked away, so without an answer the old Hz come back.</summary>
        public void ConfirmPicture(Tweak t, int seconds)
        {
            Ask("Does the picture look right?", "Keep it", "Go back", seconds, () => { },
                () => Change("Undoing", "Undid", () => Runner.Undo(new[] { t }, backup), () => choice[t.Id] = false, null),
                Text("Your monitor runs at " + Machine.Mode().Hz + " Hz now. If you don't answer, it goes back by itself.", 14, false, false));
        }

        public void AskShaders()
        {
            long size = Shaders.Size();
            if (size == 0) { Show("Pc"); Tell("There are no saved shaders to clear.", false); return; }
            TextBlock what = Text("This deletes " + Shaders.Words(size) + " that Windows and your graphics driver saved, for all your games and not only for Fortnite. Nothing of yours gets lost, but it can't be undone.", 14, false, false);
            what.Margin = new Thickness(0, 0, 0, 12);
            Ask("Clear the saved shaders?", "Clear them", "Not now", 0, () =>
            {
                if (busy) return;
                busy = true;
                Show("Pc");     // the message is next to the Apply button, and the guides don't have that
                UpdateApply();
                undo.IsEnabled = false;
                Tell("Clearing shaders", false);
                InBackground(() => Shaders.Clear(), (said, error) =>
                {
                    busy = false;
                    Refresh();
                    Tell(error == null ? said : error.Message, error != null);
                    CheckAgain();
                });
            }, () => { }, what, Text("Games build new ones, so the first matches stutter more. Do this when Fortnite keeps stuttering after an update.", 13, true, false));
        }

        /// <param name="ram">For the RAM profile, otherwise for Resizable BAR.</param>
        public void AskBios(bool ram)
        {
            List<UIElement> body = new List<UIElement>();
            TextBlock first = Text("Your PC restarts right away, so save your work first. The app isn't there in the BIOS, so take a photo of these steps:", 14, false, false);
            first.Margin = new Thickness(0, 0, 0, 16);
            body.Add(first);
            string[] steps = ram ? Guides.BiosSteps() : Guides.BarSteps();
            for (int i = 0; i < steps.Length; i++) body.Add(Step((i + 1).ToString(), steps[i]));
            body.Add(Text((ram ? "The first start can stay black for a few minutes. " : "") + Guides.BitLocker, 13, true, false));
            Ask("Restart into the BIOS?", "Restart now", "Not now", 0, () =>
            {
                Tell("Asking Windows to restart", false);
                InBackground(() => { BiosTrip.Go(() => Admin.Ask(Admin.Bios, ""), ram); return true; }, (ok, error) =>
                {
                    if (error == null) return;
                    Show("Pc");     // the message is next to the Apply button, and the guides don't have that
                    Tell(error.Message, true);
                });
            }, () => { }, body.ToArray());
        }

        void FillGuides()
        {
            StackPanel list = Find<StackPanel>("GuideList");
            foreach (Guide g in Guides.All())
            {
                StackPanel head = new StackPanel();
                head.Children.Add(Text(g.Title, 15, false, true));
                TextBlock why = Text(g.Why, 13, true, false);
                why.Margin = new Thickness(0, 2, 0, 0);
                head.Children.Add(why);

                StackPanel body = new StackPanel();
                for (int i = 0; i < g.Steps.Length; i++) body.Children.Add(Step(g.Numbered ? (i + 1).ToString() : null, g.Steps[i]));
                if (g.Note != null)
                {
                    TextBlock note = Text(g.Note, 13, true, false);
                    note.Margin = new Thickness(0, 4, 0, 8);
                    body.Children.Add(note);
                }
                if (g.Bios || g.Bar) { bool ram = g.Bios; body.Children.Add(Lone(Do("Restart into the BIOS", () => AskBios(ram)))); }
                if (g.Shaders) body.Children.Add(Lone(Do("Clear the saved shaders", AskShaders)));
                if (g.ActionUri != null) { string open = g.ActionUri; body.Children.Add(Lone(Do(g.ActionLabel, () => Start(open)))); }

                Expander e = new Expander { Style = (Style)Window.FindResource("Guide"), Header = head, Content = body };
                AutomationProperties.SetName(e, g.Title);
                guides[g.Id] = e;
                list.Children.Add(e);
            }
        }

        static Button Lone(Button b)
        {
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(2, 4, 0, 4);
            return b;
        }

        UIElement Step(string number, string text)
        {
            Grid mark = new Grid { Width = 28, Height = 24, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 0, 14, 0) };
            mark.Children.Add(new Border
            {
                Background = Brush(number == null ? "Muted" : "Raised"), CornerRadius = new CornerRadius(number == null ? 2 : 4),
                Height = number == null ? 8 : 24, Width = number == null ? 8 : 28,
                RenderTransform = (Transform)Window.FindResource("Slant"), RenderTransformOrigin = new Point(0.5, 0.5)
            });
            if (number != null)
            {
                TextBlock n = Text(number, 13, false, true);
                n.HorizontalAlignment = HorizontalAlignment.Center;
                n.VerticalAlignment = VerticalAlignment.Center;
                mark.Children.Add(n);
            }
            TextBlock words = Text(text, 14, false, false);
            words.Margin = new Thickness(0, 2, 0, 0);
            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            row.Children.Add(mark);
            row.Children.Add(words);
            return row;
        }

        Button LinkTo(string label, string uri)
        {
            Button b = new Button { Style = (Style)Window.FindResource("Link"), Content = label };
            b.Click += delegate { Start(uri); };
            return b;
        }
    }
}

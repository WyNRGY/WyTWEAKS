// The card on top of the Fortnite and Potato mode pages: are the tweaks working in the game?
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace WyTweaks
{
    public sealed partial class Ui
    {
        readonly DispatcherTimer watch = new DispatcherTimer();
        List<Tweak> lost = new List<Tweak>();
        LastRun lastRun;
        bool gameOpen, whenClosed;
        int closedFor, openFor;
        DateTime openedAt = DateTime.MinValue;

        /// <summary>Notices when Fortnite opens or closes, for as long as this window is open.</summary>
        public void WatchGame(double seconds)
        {
            gameOpen = InGame.Open();
            watch.Interval = TimeSpan.FromSeconds(seconds);
            watch.Tick += delegate { LookAtGame(); };
            watch.Start();
            ReadLog();
        }

        void LookAtGame()
        {
            if (busy) return;
            if (InGame.Open())
            {
                closedFor = 0;
                if (!gameOpen) { gameOpen = true; openFor = 0; openedAt = DateTime.UtcNow; Refresh(); }
                // The log only says how the game started once it has. Then once is enough.
                else if (++openFor % 6 == 0 && openFor <= 60 && (lastRun == null || lastRun.Screen == null || lastRun.Started < openedAt.AddMinutes(-2))) ReadLog();
                return;
            }
            // It still writes its settings while it closes, so wait for the second look.
            if (!gameOpen || ++closedFor < 2) return;
            gameOpen = false;
            closedFor = 0;
            if (whenClosed) { whenClosed = false; PutBack(false); }
            else { Refresh(); ReadLog(); }
        }

        void ReadLog()
        {
            ReadLastMatch();
            InBackground(() => InGame.ReadLog(Places.FortniteLog), (run, error) => { if (error == null) ShowRun(run); });
        }

        public void ShowRun(LastRun run)
        {
            lastRun = run;
            if (!busy) Refresh();
        }

        UIElement GameCard()
        {
            Finding f = InGame.Check(tweaks, backup, lastRun, gameOpen);
            if (f == null) return null;
            if (lost.Count > 0 && whenClosed) f.Text = "They go back when you close Fortnite. Leave this window open until then.";
            Border card = Card(f, GameButtons());
            card.Margin = new Thickness(0, 0, 0, 24);
            return card;
        }

        IEnumerable<Button> GameButtons()
        {
            bool start = !gameOpen && InGame.StartLink() != null;
            if (lost.Count == 0)
            {
                if (start) yield return Do("Start Fortnite", StartGame);
                yield break;
            }
            if (whenClosed) yield break;
            if (gameOpen) yield return Do("Put them back when I close it", () => { whenClosed = true; Refresh(); Tell("Waiting until you close Fortnite.", false); });
            else
            {
                if (start) yield return Do("Put them back and start Fortnite", () => PutBack(true));
                yield return Do("Put them back", () => PutBack(false));
            }
            Button leave = new Button { Style = (Style)Window.FindResource("Link"), Content = "Leave it like this" };
            leave.Click += delegate { InGame.Leave(lost, backup); Refresh(); Tell("Left as Fortnite has it.", false); };
            yield return leave;
        }

        void PutBack(bool start)
        {
            List<Tweak> these = lost = InGame.Lost(tweaks, backup);
            if (these.Count == 0) { Refresh(); return; }
            foreach (Tweak t in these) InGame.Recall(t, backup);
            Change("Putting them back", "Put back", () => Runner.Apply(these, backup), () => { },
                r => { if (start && r.All(o => o.Error == null)) StartGame(); });
        }

        void StartGame()
        {
            try { InGame.Launch(InGame.StartLink()); Tell("Starting Fortnite.", false); }
            catch (Exception e) { Tell("Couldn't start Fortnite. " + e.Message, true); }
        }
    }
}

// The cards on top of the Ping page: one button that turns on every ping tweak and shows what it did.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WyTweaks
{
    public sealed partial class Ui
    {
        /// <summary>Ping jumps come in bursts, so a short test would miss them.</summary>
        public static double PingSeconds = 30;

        PingResult ping, pingBefore;
        LastMatch match;
        bool pinging, restartFirst;

        public void ShowPing(PingResult before, PingResult now, LastMatch last)
        {
            pingBefore = before;
            ping = now;
            match = last;
            Refresh();
        }

        void ReadLastMatch()
        {
            InBackground(() => LastMatch.Read(), (m, error) => { if (error == null) { match = m; if (!busy) Refresh(); } });
        }

        void AddPingCards(StackPanel list)
        {
            List<Tweak> off = PingTweaksOff();
            string last = match == null ? "" : match.Words(DateTime.Now);
            Finding f;
            if (pinging) f = new Finding { Label = "Testing", Title = "Testing your ping", Text = "This takes " + PingSeconds + " seconds. Pause downloads if you can." };
            else if (ping != null) f = pingBefore != null ? PingTest.Compare(pingBefore, ping) : PingTest.Judge(ping);
            else
                f = new Finding
                {
                    Label = "", Title = "Lower your ping",
                    Text = (off.Count > 0 ? "One click turns on everything on this page that fits your PC, and tests your ping before and after."
                                          : "Everything on this page that fits your PC is on. Test your ping to see where jumps come from.")
                };
            if (last != "" && !pinging) f.Text += " " + last;
            if (restartFirst && !pinging) f.Text = "Restart your PC, then test again here to see what changed. " + f.Text;
            List<Finding> cards = new List<Finding> { f };
            Finding region = pinging ? null : PingTest.Region(ping, match == null ? null : match.Region);
            if (region != null) cards.Add(region);
            foreach (Finding c in cards)
            {
                Border card = Card(c, (c == f && !pinging ? PingButtons(off) : new Button[0]).Concat(Buttons(c)));
                if (c == cards.Last()) card.Margin = new Thickness(0, 0, 0, 24);
                list.Children.Add(card);
            }
        }

        IEnumerable<Button> PingButtons(List<Tweak> off)
        {
            if (off.Count > 0) yield return Do("Lower my ping", LowerPing);
            yield return Do(ping == null ? "Test my ping" : "Test again", () => TestPing("Testing your ping.", r =>
            {
                pingBefore = PingTest.Kept();
                ping = r;
                Refresh();
                Tell("Tested your ping.", false);
            }));
        }

        List<Tweak> PingTweaksOff()
        {
            return tweaks.Where(t =>
            {
                try { return t.Group == Groups.Ping && !t.Retired && t.WhyNot() == null && !t.IsOn(); }
                catch (Exception) { return false; }     // its own row says what's wrong
            }).ToList();
        }

        void TestPing(string doing, Action<PingResult> then)
        {
            if (busy) return;
            busy = pinging = true;
            Refresh();
            apply.IsEnabled = undo.IsEnabled = false;
            Tell(doing, false);
            InBackground(() => PingTest.Run(PingSeconds), (r, error) =>
            {
                busy = pinging = false;
                if (error == null) { then(r); return; }
                Refresh();
                Tell("Couldn't test your ping. " + error.Message, true);
            });
        }

        void LowerPing()
        {
            TestPing("Testing how your ping is now.", first =>
            {
                List<Tweak> these = PingTweaksOff();
                Change(Doing("Applying", these), "Applied", () => Runner.Apply(these, backup), () => { }, done =>
                {
                    pingBefore = null;
                    ping = first;
                    if (done.All(o => o.Error != null)) { Refresh(); return; }
                    if (done.Any(o => o.Error == null && o.Tweak.Restart))
                    {
                        restartFirst = true;
                        PingTest.Keep(first);
                        Refresh();
                        return;
                    }
                    string said = status.Text;
                    TestPing(said + " Testing your ping again.", second =>
                    {
                        pingBefore = first;
                        ping = second;
                        Refresh();
                        Tell(said, done.Any(o => o.Error != null));
                    });
                });
            });
        }
    }
}

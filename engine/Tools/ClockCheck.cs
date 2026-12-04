using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The new clock's rules (WindClockLogic, GDD 26.18): open, fetch and fit the key, wind it one way only, put it
// away, set the hands, shut the door; stepping away keeps what is done. At many frame rates.
static class ClockCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return HandsConfig.N("windClock", key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));

        // Whatever the guest book says, no stopped hand is in the key's way, and the hands have far to go.
        bool clear = true, far = true;
        for (int target = 5; target < 720; target += 5)
        {
            var w = new WindClockLogic((k, p) => { }, target);
            if (WindClockLogic.InTheWay(w.Clock.Minutes)) clear = false;
            if (Clue.Gap(w.Clock.Minutes, target) < 240) far = false;
        }
        Expect(clear, "no stopped hand lies over the winding hole");
        Expect(far, "the stopped hands are at least four hours from the time in the book");
        Expect(WindClockLogic.InTheWay(9 * 60 + 15) && WindClockLogic.InTheWay(3 * 60) && !WindClockLogic.InTheWay(9 * 60 + 45), "9:15 and 3:00 are in the key's way, 9:45 is not");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new WindClockLogic((k, p) => heard.Add(k), 200);
            Func<Func<bool>, double, double> until = (stop, most) => { double t = 0; while (!stop() && t < most) { l.Update(dt, false, 0); t += dt; } return t; };

            double open = until(() => l.Now != WindClockLogic.Step.Open, 5);
            Expect(Math.Abs(open - N("doorSec")) < 2 * dt + 1e-9 && l.Door == 1, "the door takes doorSec to open" + at);
            Expect(heard.Count(k => k == "door") == 1, "and creaks once" + at);
            Expect(!l.KeyOut, "the key is still in the bag as the door opens" + at);
            until(() => l.Now != WindClockLogic.Step.FromBag, 5);
            Expect(l.Now == WindClockLogic.Step.Fit && l.KeyOut, "the key comes from the bag" + at);
            until(() => l.Now != WindClockLogic.Step.Fit, 5);
            Expect(l.Now == WindClockLogic.Step.Wind && l.In == 1 && heard.Contains("keyIn"), "and goes in its hole" + at);

            // Back the other way it does not turn: a ratchet holds it.
            for (int i = 0; i < 30; i++) l.Update(dt, true, -40);
            Expect(l.Wound == 0, "it does not wind backwards" + at);
            for (int i = 0; i < 30; i++) l.Update(dt, false, 40);
            Expect(l.Wound == 0, "nor without the button down" + at);

            // A long drag turns it half a turn at most before the fingers let go and take it again.
            double twisted = 0;
            bool slipped = false;
            int regrips = 0;
            for (int i = 0; i < (int)(3 * fps); i++)
            {
                bool letGo = l.Regrip > 0;
                double was = l.Wound;
                l.Update(dt, true, 200);
                if (letGo && l.Wound != was) slipped = true;
                if (!letGo && l.Regrip > 0) regrips++;
                twisted = Math.Max(twisted, l.Twist);
            }
            Expect(twisted <= N("twistDeg") + 1e-6 && regrips >= 2 && l.Wound > 0, "the fingers take half a turn at a time" + at);
            Expect(!slipped, "the key does not turn while the fingers take it again" + at);
            double worst = 0, before = l.Wound;
            for (int i = 0; i < 4000 && l.Now == WindClockLogic.Step.Wind; i++)
            {
                l.Update(dt, true, 200);
                worst = Math.Max(worst, l.Wound - before);
                before = l.Wound;
            }
            Expect(worst <= N("maxKeyDegPerSec") * dt * 1.6 + 1e-6, "it winds no faster than maxKeyDegPerSec" + at);
            Expect(l.Wound == WindClockLogic.Full && l.IsWound, "it winds turns times round, no further" + at);
            Expect(heard.Count(k => k == "ratchet") == (int)(WindClockLogic.Full / 30), "a click for every tooth of the ratchet" + at);
            Expect(heard.Count(k => k == "wound") == 1 && l.Now == WindClockLogic.Step.Unfit, "it is wound, and the key comes out" + at);

            // Stepping away keeps the winding; the key is back in the bag.
            l.Left();
            Expect(l.Now == WindClockLogic.Step.Set && l.In == 0 && !l.KeyOut && l.Door == 1 && l.IsWound, "stepping away keeps the door open and the winding" + at);

            // Set: the hands go round to the time in the book.
            double gap = Clue.Gap(l.Clock.Minutes, 200);
            int dir = ((l.Clock.Minutes - 200) % 720 + 720) % 720 > 360 ? 1 : -1;
            for (int i = 0; i < 20000 && Clue.Gap(l.Clock.Minutes, 200) > 1; i++) l.Update(dt, true, dir * 2);
            Expect(Clue.Gap(l.Clock.Minutes, 200) <= 1 && gap > 200, "the minute hand is pushed round to the time" + at);
            l.Left();
            Expect(l.Now == WindClockLogic.Step.Set && Clue.Gap(l.Clock.Minutes, 200) <= 1, "stepping away keeps the hands" + at);
            until(() => l.Now != WindClockLogic.Step.Set, 5);
            Expect(l.Now == WindClockLogic.Step.Shut, "let go on the time, the clock is set" + at);
            double shut = until(() => l.Done, 5);
            Expect(l.Done && l.Door == 0 && heard.Last() == "shut", "and the door shuts" + at);
            Expect(Math.Abs(shut - N("shutSec")) < 2 * dt + 1e-9, "in shutSec" + at);
            l.Left();
            Expect(l.Done, "left when done, it stays done" + at);

            // Stepping away before it is wound: the key goes back to the bag and is fetched again.
            var m = new WindClockLogic((k, p) => { }, 200);
            for (int i = 0; i < (int)(3 * fps); i++) m.Update(dt, true, 100);
            double wound = m.Wound;
            m.Left();
            Expect(m.Wound == wound && wound > 0 && m.Now == WindClockLogic.Step.FromBag && !m.KeyOut, "half wound, stepping away keeps it and puts the key away" + at);
            // Back at it, the fingers take the key the way they left it: the twist goes on from there to half a turn.
            double twisted0 = m.Twist;
            for (int i = 0; i < (int)(5 * fps) && m.Now != WindClockLogic.Step.Wind; i++) m.Update(dt, false, 0);
            for (int i = 0; i < (int)(5 * fps) && m.Regrip <= 0; i++) m.Update(dt, true, 100);
            Expect(twisted0 > 0 && Math.Abs(m.Wound - wound - (N("twistDeg") - twisted0)) < 1e-6, "back at it, the half-done twist is finished first" + at);
            // Stepping away while the door opens: it is left as it is, and opens on from there.
            var d = new WindClockLogic((k, p) => { }, 200);
            for (int i = 0; i < (int)(0.3 * fps); i++) d.Update(dt, false, 0);
            double half = d.Door;
            d.Left();
            Expect(d.Now == WindClockLogic.Step.Open && d.Door == half && half > 0 && half < 1, "half open, it stays half open" + at);
        }
        Console.WriteLine("ClockCheck: " + passed + " passed, " + failed + " failed");
        return failed > 0 ? 1 : 0;
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The guest who isn't there (GuestLogic, GDD 26.18): the camera comes up; framed, near and held still the lens focuses
// and a click takes the photograph, and the guest goes to another spot; a click out of focus is wasted (a noise); turning
// fast loses the focus; before the last it stands behind you and may come at you; stepping away lowers the camera and
// keeps the photographs; after the last the camera goes down and it is done. At many frame rates.
static class GuestCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return GuestLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        int shots = GuestLogic.ShotsNeeded;
        Expect(shots >= 2, "at least one photograph before the last");
        Expect(N("lungeChance") > 0 && N("lungeChance") < 1, "it does not always come at you, nor never");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new GuestLogic((k, p) => heard.Add(k), 6, 11);
            Func<Func<bool>, double, double, double, double, double> until = (stop, most, off, dist, turn) => { double t = 0; while (!stop() && t < most) { l.Update(dt, false, off, dist, turn); t += dt; } return t; };
            Action click = () => l.Update(dt, true, 0, 2, 0);

            Expect(l.Now == GuestLogic.Step.Raise && l.Spot >= 0, "the camera comes up first; the guest stands at a spot" + at);
            double up = until(() => l.Now != GuestLogic.Step.Raise, 5, 90, 3, 0);
            Expect(Math.Abs(up - N("raiseSec")) < 2 * dt + 1e-9 && l.Lens >= 1, "in raiseSec" + at);

            // Not framed: no focus; a click is wasted.
            until(() => false, 1, 30, 3, 0);
            Expect(l.Focus == 0, "off the middle, the lens does not focus" + at);
            click();
            Expect(l.Shots == 0 && l.Flashes == 1 && heard.Contains("wasted") && heard.Contains("shutter"), "a click out of focus is wasted" + at);
            // Too far, or turning: no focus.
            until(() => false, 1.5, 0, N("nearM") + 1, 0);
            Expect(l.Focus == 0, "too far, it does not focus" + at);
            until(() => false, 1.5, 0, 3, N("steadyRadPerSec") * 2);
            Expect(l.Focus == 0, "turning, it does not focus" + at);
            // Framed, near and still: it focuses in focusSec.
            double focus = until(() => l.Focus >= 1, 5, 2, 3, 0);
            Expect(Math.Abs(focus - N("focusSec")) < 2 * dt + 1e-9 && heard.Contains("focused"), "framed and still, it focuses in focusSec" + at);
            int spot = l.Spot;
            click();
            Expect(l.Shots == 1 && l.Now == GuestLogic.Step.Gone && heard.Contains("taken") && !l.There, "focused, the photograph is taken and the guest is gone" + at);
            until(() => l.Now == GuestLogic.Step.Look, 5, 2, 3, 0);
            Expect(l.Spot >= 0 && l.Spot != spot, "it stands somewhere else" + at);

            // Stepping away: the camera goes down, the photograph is kept.
            l.Left();
            Expect(l.Now == GuestLogic.Step.Raise && l.Lens == 0 && l.Shots == 1, "stepping away lowers the camera and keeps the photograph" + at);
            until(() => l.Now == GuestLogic.Step.Look, 5, 90, 3, 0);
            until(() => l.Focus >= 1, 5, 2, 3, 0);
            click();
            until(() => l.Now == GuestLogic.Step.Look, 5, 90, 3, 0);
            if (shots == 3) Expect(l.Last && l.Spot == -1, "before the last, it stands behind you" + at);
            // Seen behind you: a sting; framed, it may come at you.
            until(() => false, 0.2, 20, 1.4, 0);
            Expect(heard.Contains("behind"), "the first sight of it behind you is a sting" + at);
            bool lunges = l.WillLunge;
            until(() => l.Focus >= 1, 5, 2, 1.4, 0);
            Expect(lunges == (l.Start == 1) && (!lunges || heard.Contains("lunge")), "framed, it comes at you if it will" + at);
            click();
            Expect(l.Shots == shots && l.Now == GuestLogic.Step.Lower && heard.Contains("lastTaken"), "the last photograph" + at);
            double down = until(() => l.Done, 5, 90, 3, 0);
            Expect(l.Done && l.Lens == 0 && down >= N("lowerSec") - 2 * dt, "the camera goes down: done" + at);
        }
        // Over many tries, it comes at you sometimes and sometimes not.
        int came = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var g = new GuestLogic((k, p) => { }, 6, seed);
            for (int s = 0; s < GuestLogic.ShotsNeeded - 1; s++)
            {
                for (int i = 0; i < 200 && g.Now != GuestLogic.Step.Look; i++) g.Update(0.02, false, 90, 3, 0);
                for (int i = 0; i < 200 && g.Focus < 1; i++) g.Update(0.02, false, 0, 3, 0);
                g.Update(0.02, true, 0, 3, 0);
            }
            for (int i = 0; i < 200 && g.Now != GuestLogic.Step.Look; i++) g.Update(0.02, false, 90, 3, 0);
            if (g.Spot == -1 && g.WillLunge) came++;
        }
        Expect(came > 50 && came < 150, "it comes at you about lungeChance of the time (" + came + " of 200)");
        Console.WriteLine("GuestCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

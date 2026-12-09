using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// Restore the power (FusePanelLogic, GDD 26.18): the new fuse is laid in the tray; a fuse drawn with the lever up arcs and
// goes home; the lever down, a whole fuse is turned and put back, the burnt one bagged; the new one taken from the tray and
// pushed home (arcing if the lever is up); lever up with it home, the lights come up. Stepping away keeps what is done.
// The burnt fuse is the same on every screen and differs between nights. At many frame rates.
static class FuseCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return FusePanelLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        int fuses = (int)N("fuses");
        Expect(N("arcAt") > 0 && N("arcAt") < 1, "a fuse arcs partway out, not at once or never");
        Expect(FusePanelLogic.BlownOf("ABCD", "task-fuses", fuses) == FusePanelLogic.BlownOf("ABCD", "task-fuses", fuses), "the burnt fuse is the same on every screen");
        var seen = new HashSet<int>();
        for (int i = 0; i < 200; i++) seen.Add(FusePanelLogic.BlownOf("R" + i, "task-fuses", fuses));
        Expect(seen.Count == fuses && seen.All(b => b >= 0 && b < fuses), "over the nights every fuse is the burnt one some night");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            int blown = 2, whole = 0;
            var l = new FusePanelLogic((k, p) => heard.Add(k), fuses, blown, false);
            Func<Func<bool>, double, string, bool, double, double> until = (stop, most, held, hold, dy) => { double t = 0; while (!stop() && t < most) { l.Update(dt, held, hold, dy * dt); t += dt; } return t; };

            Expect(l.Now == FusePanelLogic.Step.Stow && !l.InTray, "first the new fuse is laid in the tray" + at);
            double stow = until(() => l.Now != FusePanelLogic.Step.Stow, 5, null, false, 0);
            Expect(l.InTray && Math.Abs(stow - N("stowSec")) < 2 * dt + 1e-9 && heard.Contains("tray"), "in stowSec" + at);
            Expect(l.Live && l.CanHold("lever") && l.CanHold("fuse:0") && !l.CanHold("clips"), "the panel is live; the lever and the fuses can be held, not the full clips" + at);

            // Drawn with the lever up: it arcs, and is home again.
            until(() => l.Arcs > 0, 3, "fuse:" + whole, true, 150);
            Expect(l.Arcs == 1 && l.Drawn[whole] == 0 && l.Arc >= 0 && heard.Contains("arc"), "a fuse drawn on a live panel arcs and is home again" + at);
            until(() => l.Arc < 0, 3, null, false, 0);
            Expect(l.Now == FusePanelLogic.Step.Ready, "and the hand starts again" + at);

            // A half pull let go slides home.
            until(() => l.Drawn[whole] > 0.2, 2, "fuse:" + whole, true, 60);
            Expect(l.Arcs == 1 && l.Drawn[whole] > 0.2, "drawn a little, short of arcing" + at);
            until(() => l.Drawn[whole] <= 0, 3, null, false, 0);
            Expect(l.Drawn[whole] == 0, "let go, it slides home" + at);

            // The lever down: let go past half, it springs down.
            until(() => l.Lever < 0.45, 3, "lever", true, 200);
            until(() => l.Lever <= 0, 2, null, false, 0);
            Expect(!l.Live && l.Lever == 0 && heard.Contains("leverOff"), "the lever pulled past half drops down: the panel is dead" + at);
            // Let go before half, it springs back up.
            until(() => l.Lever >= 0.3, 3, "lever", true, -100);
            until(() => l.Lever <= 0 || l.Lever >= 1, 2, null, false, 0);
            Expect(l.Lever == 0, "raised short of half, it falls back down" + at);

            // A whole fuse: out, turned in the light, back in its clips.
            double t0 = until(() => l.Now != FusePanelLogic.Step.Ready, 6, "fuse:" + whole, true, 200);
            Expect(l.Now == FusePanelLogic.Step.Inspect && l.At == whole && l.Arcs == 1, "dead, a fuse comes all the way out" + at);
            Expect(t0 >= 1 / N("pullMaxPerSec") - 2 * dt, "no faster than pullMaxPerSec" + at);
            until(() => l.Now == FusePanelLogic.Step.Ready, 6, null, false, 0);
            Expect(heard.Contains("whole") && l.Drawn[whole] == 0 && !l.Gone[whole], "a whole one is put back" + at);

            // The burnt one: bagged.
            until(() => l.Now != FusePanelLogic.Step.Ready, 6, "fuse:" + blown, true, 200);
            until(() => l.Now == FusePanelLogic.Step.Ready, 6, null, false, 0);
            Expect(heard.Contains("burnt") && heard.Contains("bagged") && l.Gone[blown] && l.Empty && l.CanHold("clips") && !l.CanHold("fuse:" + blown), "the burnt one goes to the bag; its clips are empty" + at);

            // Stepping away and back keeps it.
            l.Left();
            Expect(l.Gone[blown] && l.InTray && l.Lever == 0 && l.Now == FusePanelLogic.Step.Ready, "stepping away keeps the burnt one out, the new one in the tray, the lever down" + at);

            // The new one from the tray; the lever up first this time, so it arcs on the way in.
            until(() => l.Lever >= 0.6, 3, "lever", true, -200);
            until(() => l.Lever >= 1, 2, null, false, 0);
            Expect(l.Live && l.Now == FusePanelLogic.Step.Ready, "the lever back up with the clips empty: no lights" + at);
            until(() => l.Now == FusePanelLogic.Step.Fit, 4, "clips", true, 0);
            Expect(!l.InTray && l.At == blown && heard.Contains("takeNew"), "the hand takes the new fuse from the tray" + at);
            int arcs = l.Arcs;
            until(() => l.Arcs > arcs, 4, "clips", true, -150);
            Expect(l.Arcs == arcs + 1 && l.Push == 0 && l.Now == FusePanelLogic.Step.Fit, "pushed in on a live panel, it arcs" + at);
            until(() => l.Arc < 0, 3, null, false, 0);
            // Wanting the lever, the fuse goes back to the tray.
            l.Update(dt, "lever", true, 50);
            Expect(l.Now == FusePanelLogic.Step.Ready && l.InTray, "holding the lever puts the new fuse back in the tray" + at);
            until(() => l.Lever <= 0, 3, "lever", true, 200);
            until(() => l.Lever <= 0, 2, null, false, 0);
            until(() => l.Now == FusePanelLogic.Step.Fit, 4, "clips", true, 0);
            until(() => l.Now != FusePanelLogic.Step.Fit, 6, "clips", true, -150);
            Expect(l.Seated && l.Now == FusePanelLogic.Step.Ready && heard.Contains("seated"), "dead, it goes home" + at);
            l.Left();
            l.Begin();
            Expect(l.Seated && l.Now == FusePanelLogic.Step.Ready, "stepping away keeps it home" + at);
            until(() => l.Lever >= 0.6, 3, "lever", true, -200);
            until(() => l.Now == FusePanelLogic.Step.Power, 2, null, false, 0);
            double on = until(() => l.Done, 5, null, false, 0);
            Expect(l.Done && heard.Contains("powerUp") && Math.Abs(on - N("onSec")) < 3 * dt + 1e-9, "lever up with it home: the lights come up in onSec, and it is done" + at);

            // Coming back to a panel left with the fuse home and the lever up: the lights come up at once.
            var m = new FusePanelLogic((k, p) => { }, fuses, 0, true);
            for (int i = 0; i < (int)(8 / dt) && m.Lever > 0.4; i++) m.Update(dt, "lever", true, 200 * dt);
            for (int i = 0; i < (int)(1 / dt); i++) m.Update(dt, null, false, 0);
            for (int i = 0; i < (int)(8 / dt) && m.Now != FusePanelLogic.Step.Inspect; i++) m.Update(dt, "fuse:0", true, 200 * dt);
            for (int i = 0; i < (int)(8 / dt) && m.Now != FusePanelLogic.Step.Ready; i++) m.Update(dt, null, false, 0);
            for (int i = 0; i < (int)(8 / dt) && m.Now != FusePanelLogic.Step.Fit; i++) m.Update(dt, "clips", true, 0);
            for (int i = 0; i < (int)(8 / dt) && !m.Seated; i++) m.Update(dt, "clips", true, -150 * dt);
            m.Left();
            m.Lever = 1;
            m.Begin();
            Expect(m.Now == FusePanelLogic.Step.Power, "left with it home and the lever up, coming back the lights come up" + at);
        }
        Console.WriteLine("FuseCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

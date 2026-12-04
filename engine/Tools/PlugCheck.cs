using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The new switchboard's rules (PlugBoardLogic, GDD 26.18): the notes say the lines, the same on every screen; clip the
// notes, take each plug up to its jack and hold it home; a wrong jack sparks and drops it; stepping away keeps what is
// home; the calls go through and the cords are pulled out at the end. At many frame rates.
static class PlugCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return PlugBoardLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        int cables = (int)N("cables"), jackCount = (int)N("jacks");
        var holes = PlugBoardLogic.Holes(cables);
        var jacks = PlugBoardLogic.Jacks(jackCount);

        // The lines: the same for the same night, each cable its own jack, never all in their holes' order, and they change.
        bool same = true, apart = true, inRange = true, crossed = true;
        var seen = new HashSet<string>();
        for (int n = 0; n < 300; n++)
        {
            string seed = "room" + n;
            var a = PlugBoardLogic.Lines(seed, "task-switchboard", cables, jackCount);
            var b = PlugBoardLogic.Lines(seed, "task-switchboard", cables, jackCount);
            if (!a.SequenceEqual(b)) same = false;
            if (a.Distinct().Count() != cables) apart = false;
            if (a.Any(j => j < 0 || j >= jackCount)) inRange = false;
            bool inOrder = true;
            for (int i = 1; i < cables; i++) if (a[i] < a[i - 1]) inOrder = false;
            if (inOrder) crossed = false;
            seen.Add(string.Join(",", a));
        }
        Expect(same, "a night's lines are the same on every screen");
        Expect(apart && inRange, "each cable has a jack of its own on the board");
        Expect(crossed, "the lines are never simply in the holes' order");
        Expect(seen.Count > 200, "the lines change from night to night (" + seen.Count + " of 300 different)");
        Expect(jacks.Select(j => j.U).Max() + PlugBoardLogic.JackGapM / 2 <= N("halfU") + 1e-9 && jacks.All(j => j.V <= N("topV")), "every jack is within the plug's reach on the face");
        Expect(holes.All(h => h.V < jacks.Min(j => j.V) - N("snapM")), "the holes are below every jack");
        double near = double.MaxValue;
        foreach (var a in jacks) foreach (var b in jacks) if (a != b) near = Math.Min(near, FacePoint.Distance(a, b));
        Expect(near > 2 * N("snapM"), "a plug can only be at one jack at a time");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps, mPerPx = N("mPerPx");
            var heard = new List<string>();
            var want = new[] { 5, 0, 7, 2 };
            var l = new PlugBoardLogic((k, p) => heard.Add(k), holes, jacks, want);
            Func<Func<bool>, double, int, double> until = (stop, most, hold) => { double t = 0; while (!stop() && t < most) { l.Update(dt, hold, 0, 0); t += dt; } return t; };
            // Hold plug i and move it toward a point on the face, as a steady hand on the mouse would.
            Func<int, FacePoint, double, double> toward = (i, to, most) =>
            {
                double t = 0;
                l.Update(dt, i, 0, 0);
                t += dt;
                while (l.Held == i && l.AtJack < 0 && t < most)
                {
                    double du = to.U - l.At.U, dv = to.V - l.At.V, d = Math.Sqrt(du * du + dv * dv), step = Math.Min(d, 0.5 * dt);
                    l.Update(dt, i, d > 0 ? du / d * step / mPerPx : 0, d > 0 ? -dv / d * step / mPerPx : 0);
                    t += dt;
                }
                return t;
            };

            Expect(!l.CanTake(0), "no plug is taken before the notes are up" + at);
            double bag = until(() => l.Now != PlugBoardLogic.Step.FromBag, 5, -1);
            Expect(Math.Abs(bag - N("bagSec")) < 2 * dt + 1e-9 && l.Now == PlugBoardLogic.Step.Clip, "the notes come from the bag in bagSec" + at);
            until(() => l.Now != PlugBoardLogic.Step.Clip, 5, -1);
            Expect(l.Now == PlugBoardLogic.Step.Plug && l.NotesUp && heard.Contains("clip"), "and are clipped to the board" + at);

            // The wrong jack sparks, and the plug falls back into the desk.
            toward(0, jacks[1], 5);
            Expect(l.Sparks == 1 && l.SparkJack == 1 && l.Held == -1 && heard.Contains("spark"), "a wrong jack sparks" + at);
            Expect(l.Back[0] > 0 && !l.Home[0] && !l.CanTake(0), "and the cord pulls the plug back into the desk" + at);
            until(() => l.Back[0] <= 0, 5, 0);
            l.Update(dt, 0, 0, 0);
            Expect(l.Held == -1, "the button must be let go before the plug is taken again" + at);

            // Let go on the way: back into the desk.
            l.Update(dt, -1, 0, 0);
            toward(0, new FacePoint(holes[0].U, 0.1), 0.3);
            Expect(l.Held == 0 && l.Lift > 0, "it comes up out of the desk" + at);
            l.Update(dt, -1, 0, 0);
            Expect(l.Held == -1 && l.Back[0] > 0 && heard.Contains("drop"), "let go, it drops back" + at);
            until(() => l.Back[0] <= 0, 5, -1);

            // To its own jack and held there: home after seatSec.
            toward(0, jacks[want[0]], 5);
            Expect(l.AtJack == want[0] && l.Push <= dt / N("seatSec") + 1e-9, "at its own jack it stops there" + at);
            double seat = until(() => l.Home[0], 5, 0);
            Expect(l.Home[0] && Math.Abs(seat - N("seatSec")) < 2 * dt + 1e-9 && heard.Contains("plugIn"), "held there seatSec it is home" + at);
            l.Update(dt, -1, 0, 0);
            Expect(!l.CanTake(0), "a plug home stays home" + at);

            // A hard pull away at the jack takes it off again before it is home.
            toward(1, jacks[want[1]], 5);
            l.Update(dt, 1, 0, 0);
            l.Update(dt, 1, 0, -N("pullAwayM") / mPerPx * 1.5);
            Expect(l.AtJack == -1 && l.Held == 1 && l.Push == 0, "pulled hard, it comes off its jack" + at);
            l.Update(dt, -1, 0, 0);
            until(() => l.Back[1] <= 0, 5, -1);

            // Stepping away keeps what is home; the notes go back to the bag and are clipped again.
            toward(1, jacks[want[1]], 5);
            l.Left();
            Expect(l.Home[0] && !l.Home[1] && l.Held == -1 && l.Now == PlugBoardLogic.Step.FromBag && !l.NotesUp, "stepping away keeps what is home; the notes go back to the bag" + at);
            until(() => l.Now == PlugBoardLogic.Step.Plug, 5, -1);
            for (int i = 1; i < cables; i++)
            {
                l.Update(dt, -1, 0, 0);
                toward(i, jacks[want[i]], 5);
                until(() => l.Home[i], 5, i);
            }
            l.Update(dt, -1, 0, 0);
            Expect(l.AllHome && l.Now == PlugBoardLogic.Step.Calls && heard.Contains("ring"), "with all four home the calls go through" + at);
            double calls = until(() => l.Now != PlugBoardLogic.Step.Calls, 5, -1);
            Expect(Math.Abs(calls - N("callSec")) < 2 * dt + 1e-9, "for callSec" + at);
            until(() => l.Now != PlugBoardLogic.Step.Clear, 10, -1);
            Expect(!l.Home.Any(h => h) && heard.Count(k => k == "unplug") == cables, "then the hand pulls each cord out" + at);
            until(() => l.Done, 5, -1);
            Expect(l.Done && !l.NotesUp, "and the notes go back to the bag: done" + at);
        }

        Console.WriteLine("PlugCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

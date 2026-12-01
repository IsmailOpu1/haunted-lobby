using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The mirror's wiping rules (WipeLogic.cs, GDD 26.18), at many frame rates.
static class WipeCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string k) { return HandsConfig.N("wipe", k); }

    /// <summary>The palm taken to there at this speed, as a careful player would. Returns the seconds it took.</summary>
    static double To(WipeLogic l, double fps, double u, double v, double mPerSec, double most = 30)
    {
        double wantU = l.U, wantV = l.V, t = 0;
        while (t < most && !l.Clear && (Math.Abs(l.U - u) > 0.004 || Math.Abs(l.V - v) > 0.004))
        {
            double du = u - wantU, dv = v - wantV, d = Math.Sqrt(du * du + dv * dv), step = Math.Min(d, mPerSec / fps);
            if (d > 0) { du *= step / d; dv *= step / d; }
            wantU += du;
            wantV += dv;
            l.Update(1 / fps, null, true, du / N("mPerPx"), -dv / N("mPerPx"));
            t += 1 / fps;
        }
        return t;
    }

    static double All(WipeLogic l, double fps, double mPerSec, double most)
    {
        double w = N("reachXM"), h = N("reachYM"), t = 0;
        while (!l.Clear && t < most)
            for (int i = 0; i <= 5 && !l.Clear; i++)
            {
                t += To(l, fps, (i % 2 == 0 ? -1 : 1) * w, h - 2 * h * i / 5, mPerSec);
                t += To(l, fps, (i % 2 == 0 ? 1 : -1) * w, h - 2 * h * i / 5, mPerSec);
            }
        return t;
    }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        var took = new List<double>();
        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            var l = new WipeLogic();
            Expect(l.ClearPct < 0.01 && !l.On && !l.Done, "starts all fogged" + at);
            l.Update(1 / fps, null, false, 500, 500);
            Expect(l.U == 0 && l.V == 0 && l.ClearPct < 0.01, "without the button the hand does nothing" + at);
            l.Update(1 / fps, new FacePoint(9, -9), true, 0, 0);
            Expect(l.On && l.U == N("reachXM") && l.V == -N("reachYM"), "the palm goes to the crosshair, no further than it reaches" + at);
            Expect(l.ClearPct < 0.01, "a palm held still wipes nothing" + at);
            for (int i = 0; i < fps; i++) l.Update(1 / fps, null, true, 9999, -9999);
            Expect(l.U <= N("reachXM") && l.V <= N("reachYM"), "nor does it go further when dragged" + at);

            l = new WipeLogic();
            double sec = All(l, fps, N("maxMPerSec") * 0.8, 60);
            took.Add(sec);
            Expect(l.Clear, "careful wiping clears it" + at + ", " + l.ClearPct);
            Expect(!l.Done, "then it settles" + at);
            double s = 0;
            while (!l.Done && s < 9) { l.Update(1 / fps, null, true, 5, 5); s += 1 / fps; }
            Expect(Math.Abs(s - N("settleSec")) < 0.12, "settled after settleSec, took " + s + at);
            Expect(l.Fog.Max() < 0.1, "and the last wisps are gone" + at + ", " + l.Fog.Max());

            // Rubbed hard it only smears: in the same time, not nearly clear.
            var hard = new WipeLogic();
            for (double t = 0; t < sec; t += 1 / fps) hard.Update(1 / fps, null, true, (Math.Sin(t * 9) > 0 ? 1 : -1) * 1.1 / N("mPerPx") / fps, Math.Cos(t * 1.1) * 0.4 / N("mPerPx") / fps);
            Expect(hard.ClearPct < 60 && hard.ClearPct > 1, "scrubbing only smears, " + hard.ClearPct + at);

            // Stepping away keeps it, to the last patch.
            var kept = new WipeLogic();
            To(kept, fps, 0.15, 0.2, 0.4);
            To(kept, fps, -0.15, 0.2, 0.4);
            var before = (float[])kept.Fog.Clone();
            kept.Left();
            for (int i = 0; i < 100; i++) kept.Update(1 / fps, null, false, 0, 0);
            Expect(!kept.On && kept.Fog.SequenceEqual(before) && kept.ClearPct > 5, "stepping away keeps what is wiped" + at);

            // What friends are sent is what is there.
            string hex = kept.Coarse();
            var fine = new float[kept.Fog.Length];
            Expect(hex.Length == N("cols") * N("rows") * 2 && WipeLogic.Finer(hex, fine, kept.Cols, kept.Rows), "the fog can be sent" + at);
            double off = 0;
            for (int i = 0; i < fine.Length; i++) off += Math.Abs(fine[i] - kept.Fog[i]) / fine.Length;
            Expect(off < 0.08, "and arrives as it was, off by " + off + at);
            Expect(!WipeLogic.Finer("zz" + hex.Substring(2), fine, kept.Cols, kept.Rows) && !WipeLogic.Finer("", fine, kept.Cols, kept.Rows) && !WipeLogic.Finer(null, fine, kept.Cols, kept.Rows), "nonsense is refused" + at);
            // The top left patch comes first.
            var corner = new WipeLogic();
            To(corner, fps, -N("reachXM"), N("reachYM"), 0.4);
            To(corner, fps, -N("reachXM") + 0.03, N("reachYM"), 0.2);
            string c = corner.Coarse();
            Expect(Convert.ToInt32(c.Substring(2 * (int)N("cols") * 2 + 4, 2), 16) < 60 && c.EndsWith("ffff"), "the fog is sent from the top left" + at);
        }
        Expect(took.Max() - took.Min() < 2, "the frame rate makes no difference: " + string.Join(", ", took.Select(t => t.ToString("0.0"))));
        Expect(took.Min() > ServerMinSec(args[0]) && took.Max() < 20, "it takes as long as a task should: " + took.Min().ToString("0.0") + " to " + took.Max().ToString("0.0") + " s");
        Console.WriteLine("WipeCheck: " + passed + " passed, " + failed + " failed; a careful wipe takes " + took.Average().ToString("0.0") + " s");
        return failed > 0 ? 1 : 0;
    }

    /// <summary>The server takes no task faster than this.</summary>
    static double ServerMinSec(string root)
    {
        var all = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(Path.Combine(root, "engine-data/config.json")));
        return Convert.ToDouble(((Dictionary<string, object>)all["tasks"])["serverMinSec"]);
    }
}

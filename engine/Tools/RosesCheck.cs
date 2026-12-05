using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// Water the dead roses (WaterRosesLogic, GDD 26.18): the bucket set under the spout; the first strokes only cough; a full
// bucket from strokes; strokes too quick lose the prime; poured slowly a pot soaks, poured fast it runs over and is lost;
// a bucket emptied goes back under the spout; stepping away keeps the soaked pots and the water. At many frame rates.
static class RosesCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return WaterRosesLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        int pots = (int)N("pots");
        var potU = new[] { -0.25, 0.28, 0.6 };
        Expect(potU.Length == pots, "the bench has a place for every pot");
        Expect(pots * N("soakNeed") < 1, "one full bucket can water every pot, with water to spare");
        Expect(N("primeStrokes") >= 1 && N("perStroke") > 0, "the pump coughs before it gives");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new WaterRosesLogic((k, p) => heard.Add(k), -0.62, potU);
            Func<Func<bool>, double, bool, double> until = (stop, most, hold) => { double t = 0; while (!stop() && t < most) { l.Update(dt, hold, 0, 0); t += dt; } return t; };
            // One stroke of the lever, down then up, taking `sec` for it.
            Action<double> stroke = sec =>
            {
                double pxPerSec = 1 / N("leverPerPx") / (sec / 2);
                double t = 0;
                while (l.Lever < 0.95 && t < 3) { l.Update(dt, true, 0, pxPerSec * dt); t += dt; }
                t = 0;
                while (l.Lever > 0.05 && t < 3) { l.Update(dt, true, 0, -pxPerSec * dt); t += dt; }
            };
            // Carries the bucket over pot k and pours, tipping it at most so far.
            Action<int, double, double> pour = (k, tilt, most) =>
            {
                double t = 0;
                while (Math.Abs(l.U - l.PotU[k]) > 0.01 && t < 5) { double d = l.PotU[k] - l.U; l.Update(dt, true, Math.Sign(d) * Math.Min(Math.Abs(d), 0.25 * dt) / N("uPerPx"), 0); t += dt; }
                t = 0;
                while (t < most && !l.Soaked(k) && l.Water > 0)
                {
                    double want = l.Tilt < tilt ? -Math.Min(tilt - l.Tilt, 0.6 * dt) / N("tiltPerPx") : 0;
                    l.Update(dt, true, 0, want);
                    t += dt;
                }
                until(() => l.Tilt < 0.05, 3, false);
            };

            Expect(l.Bucket == 2 && l.Now == WaterRosesLogic.Step.FromBag, "the bucket starts in your hand" + at);
            until(() => l.Now == WaterRosesLogic.Step.Pump, 5, false);
            Expect(l.Bucket == 1 && heard.Contains("bucketDown") && l.Water == 0, "the hand sets it under the spout" + at);
            stroke(1.0);
            Expect(l.Strokes == 1 && l.Water == 0 && heard.Contains("cough") && !l.Primed, "the first stroke only coughs" + at);
            for (int i = 1; i < N("primeStrokes"); i++) stroke(1.0);
            Expect(l.Primed && heard.Contains("primed"), "after primeStrokes it is primed" + at);
            stroke(1.0);
            Expect(Math.Abs(l.Water - N("perStroke")) < 0.02 && heard.Contains("gush"), "then each stroke gives perStroke" + at);
            // Too quick: the prime is lost and it coughs again.
            stroke(N("minStrokeSec") * 0.5);
            Expect(!l.Primed && heard.Contains("losePrime"), "a stroke too quick loses the prime" + at);
            for (int i = 0; i < 40 && l.Now == WaterRosesLogic.Step.Pump; i++) stroke(1.0);
            Expect(l.Water >= N("fullAt") && (l.Now == WaterRosesLogic.Step.Lift || l.Now == WaterRosesLogic.Step.Pour), "full, it is lifted" + at);
            until(() => l.Now == WaterRosesLogic.Step.Pour, 5, false);
            Expect(l.Bucket == 2 && l.U == l.SpoutU, "and is in the hand at the spout" + at);

            // Tipped hard over a pot: it pools and runs over, lost.
            double w0 = l.Water;
            pour(0, 1, 2.5);
            Expect(l.Spills >= 1 && heard.Contains("spill"), "poured fast it runs over the rim" + at);
            Expect(l.Soak[0] + l.Pool[0] < w0 - l.Water - 1e-6, "and what runs over is lost" + at);
            // Slowly: it soaks.
            int spills = l.Spills;
            pour(0, 0.15 + 0.55 * (1 - l.Water) + 0.3 * N("soakPerSec") / N("flowPerSec"), 30);
            until(() => l.Pool[0] <= 0, 5, false);
            Expect(l.Soaked(0) && heard.Contains("soaked"), "poured slowly it soaks in" + at);
            // Stepping away keeps what is soaked and the water.
            double kept = l.Water;
            l.Left();
            Expect(l.Soaked(0) && Math.Abs(l.Water - kept) < 1e-9 && l.Now == WaterRosesLogic.Step.FromBag && l.Bucket == 2, "stepping away keeps the soaked pot and the water; the bucket stays in your hand" + at);
            until(() => l.Now != WaterRosesLogic.Step.FromBag && l.Now != WaterRosesLogic.Step.Place, 5, false);
            Expect(l.Now == WaterRosesLogic.Step.Pump, "back under the spout, short of full, it is pumped again" + at);
            for (int i = 0; i < 40 && l.Now == WaterRosesLogic.Step.Pump; i++) stroke(1.0);
            until(() => l.Now == WaterRosesLogic.Step.Pour, 5, false);
            for (int k = 1; k < pots; k++)
            {
                for (int tries = 0; tries < 3 && !l.Soaked(k); tries++)
                {
                    if (l.Now != WaterRosesLogic.Step.Pour) { for (int i = 0; i < 40 && l.Now != WaterRosesLogic.Step.Pour; i++) { if (l.Now == WaterRosesLogic.Step.Pump) stroke(1.0); else l.Update(dt, false, 0, 0); } }
                    pour(k, 0.15 + 0.55 * (1 - l.Water) + 0.3 * N("soakPerSec") / N("flowPerSec"), 30);
                    until(() => l.Pool[k] <= 0, 5, false);
                }
            }
            Expect(l.AllSoaked, "every pot soaked" + at);
            until(() => l.Done, 5, false);
            Expect(l.Done && l.Bucket == 2, "and the bucket comes back down to your side: done" + at);

            // A bucket emptied with pots still dry goes back under the spout.
            var e = new WaterRosesLogic((k, p) => { }, -0.62, potU);
            e.Water = 0.05;
            while (e.Now != WaterRosesLogic.Step.Pump) e.Update(dt, false, 0, 0);
            e.Water = 1;
            e.Update(dt, true, 0, 0);
            Expect(e.Now == WaterRosesLogic.Step.Lift || e.Now == WaterRosesLogic.Step.Pump, "a full bucket is lifted" + at);
            while (e.Now != WaterRosesLogic.Step.Pour) e.Update(dt, false, 0, 0);
            e.Water = 0.02;
            for (int i = 0; i < fps * 3 && e.Now == WaterRosesLogic.Step.Pour; i++) e.Update(dt, true, 0, -0.5 / N("tiltPerPx") * dt);
            for (int i = 0; i < fps * 3 && e.Now == WaterRosesLogic.Step.Pour; i++) e.Update(dt, false, 0, 0);
            Expect(e.Now == WaterRosesLogic.Step.Back, "emptied with pots dry, it goes back under the spout" + at);
        }

        Console.WriteLine("RosesCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

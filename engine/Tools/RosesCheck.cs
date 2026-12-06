using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// Water the dead roses (WaterRosesLogic, GDD 26.18): the bucket set under the spout; the first strokes only cough; a full
// bucket from strokes; strokes too quick lose the prime; the right button held tips it to a gentle pour that the soil
// drinks; poured on long after it is soaked, a pot runs over and the water is lost; let go a second late and drifting, one
// bucket still waters all three; a bucket emptied goes back under the spout; stepping away keeps the soaked pots and the
// water. At many frame rates.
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
        Expect(N("pourPerSec") <= N("soakPerSec"), "the gentle pour is no faster than dry soil drinks");
        Expect(N("poolMax") / N("pourPerSec") >= 1.2, "a soaked pot takes the gentle pour more than a second before it runs over");
        Expect(pots * (N("soakNeed") + N("pourPerSec") * 1.0) < N("fullAt"), "one bucket waters every pot though the button is let go a second late each time");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new WaterRosesLogic((k, p) => heard.Add(k), -0.62, potU);
            Func<Func<bool>, double, bool, double> until = (stop, most, hold) => { double t = 0; while (!stop() && t < most) { l.Update(dt, hold, false, 0, 0); t += dt; } return t; };
            // One stroke of the lever, down then up, taking `sec` for it.
            Action<double> stroke = sec =>
            {
                double pxPerSec = 1 / N("leverPerPx") / (sec / 2);
                double t = 0;
                while (l.Lever < 0.95 && t < 3) { l.Update(dt, true, false, 0, pxPerSec * dt); t += dt; }
                t = 0;
                while (l.Lever > 0.05 && t < 3) { l.Update(dt, true, false, 0, -pxPerSec * dt); t += dt; }
            };
            // Carries the bucket over pot k (the left button held), then holds the right button until the soil is soaked
            // and `late` seconds more, the hand drifting to and fro by `drift` meters as it pours; then lets go.
            Action<WaterRosesLogic, int, double, double> pourOn = (w, k, late, drift) =>
            {
                double t = 0, aim = w.PotU[k] + drift;
                while (Math.Abs(w.U - aim) > 0.005 && t < 5) { double d = aim - w.U; w.Update(dt, true, false, Math.Sign(d) * Math.Min(Math.Abs(d), 0.25 * dt) / N("uPerPx"), 0); t += dt; }
                t = 0;
                double over = 0;
                while (t < 30 && w.Now == WaterRosesLogic.Step.Pour && w.Water > 0 && (!w.Soaked(k) || over < late))
                {
                    if (w.Soaked(k)) over += dt;
                    double vx = drift != 0 ? Math.Cos(t * 1.4) * Math.Abs(drift) * 1.4 : 0;
                    w.Update(dt, false, true, vx * dt / N("uPerPx"), 0);
                    t += dt;
                }
                for (double r = 0; r < 3 && w.Tilt >= 0.05; r += dt) w.Update(dt, false, false, 0, 0);
            };
            Action<int, double, double> pour = (k, late, drift) => pourOn(l, k, late, drift);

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

            // The left button alone carries it: dragged up, it does not tip.
            for (double t = 0; t < 1; t += dt) l.Update(dt, true, false, 0, -300 * dt);
            Expect(l.Tilt == 0 && l.Flow == 0, "the left button carries the bucket; it never tips it" + at);
            // The right held over pot 0: it tips to the gentle pour, which the dry soil drinks as it comes.
            double w0 = l.Water;
            { double t = 0; while (Math.Abs(l.U - l.PotU[0]) > 0.005 && t < 5) { double d = l.PotU[0] - l.U; l.Update(dt, true, false, Math.Sign(d) * Math.Min(Math.Abs(d), 0.25 * dt) / N("uPerPx"), 0); t += dt; } }
            for (double t = 0; t < 1.5; t += dt) l.Update(dt, false, true, 0, 0);
            double stood = l.Pool[0];
            for (double t = 0; t < 0.5; t += dt) l.Update(dt, false, true, 0, 0);
            Expect(heard.Contains("pourStart") && Math.Abs(l.Flow - N("pourPerSec")) < 1e-6, "the right button held tips it to the gentle pour" + at);
            // What stands is only this frame's water, not yet drunk (it soaks in the next): it never builds up.
            Expect(l.Pool[0] <= N("pourPerSec") * dt + 1e-9 && l.Pool[0] <= stood + 1e-9 && l.Spills == 0, "dry soil drinks the gentle pour as it comes" + at);
            // Poured on long after it is soaked: the water stands, runs over the rim and is lost.
            pour(0, 3, 0);
            Expect(l.Soaked(0) && heard.Contains("soaked"), "poured on, it soaks in" + at);
            Expect(l.Spills >= 1 && heard.Contains("spill"), "poured on long after it is soaked, it runs over the rim" + at);
            Expect(l.Soak[0] + l.Pool[0] < w0 - l.Water - 1e-6, "and what runs over is lost" + at);
            Expect(heard.Contains("pourStop") && l.Tilt < 0.05 && l.Flow == 0, "let go, the bucket is righted" + at);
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
                    if (l.Now != WaterRosesLogic.Step.Pour) { for (int i = 0; i < 40 && l.Now != WaterRosesLogic.Step.Pour; i++) { if (l.Now == WaterRosesLogic.Step.Pump) stroke(1.0); else l.Update(dt, false, false, 0, 0); } }
                    pour(k, 0, 0);
                }
            }
            Expect(l.AllSoaked, "every pot soaked" + at);
            until(() => l.Done, 5, false);
            Expect(l.Done && l.Bucket == 2, "and the bucket comes back down to your side: done" + at);

            // A bucket emptied with pots still dry goes back under the spout.
            var e = new WaterRosesLogic((k, p) => { }, -0.62, potU);
            e.Water = 0.05;
            while (e.Now != WaterRosesLogic.Step.Pump) e.Update(dt, false, false, 0, 0);
            e.Water = 1;
            e.Update(dt, true, false, 0, 0);
            Expect(e.Now == WaterRosesLogic.Step.Lift || e.Now == WaterRosesLogic.Step.Pump, "a full bucket is lifted" + at);
            while (e.Now != WaterRosesLogic.Step.Pour) e.Update(dt, false, false, 0, 0);
            e.Water = 0.02;
            for (int i = 0; i < fps * 3 && e.Now == WaterRosesLogic.Step.Pour; i++) e.Update(dt, false, true, 0, 0);
            for (int i = 0; i < fps * 3 && e.Now == WaterRosesLogic.Step.Pour; i++) e.Update(dt, false, false, 0, 0);
            Expect(e.Now == WaterRosesLogic.Step.Back, "emptied with pots dry, it goes back under the spout" + at);

            // Clumsy: the hand drifts over each pot and lets go a second late; one full bucket still waters all three.
            var c = new WaterRosesLogic((k, p) => { }, -0.62, potU);
            while (c.Now != WaterRosesLogic.Step.Pump) c.Update(dt, false, false, 0, 0);
            c.Water = N("fullAt");
            while (c.Now != WaterRosesLogic.Step.Pour) c.Update(dt, false, false, 0, 0);
            for (int k = 0; k < pots; k++) pourOn(c, k, 1.0, k % 2 == 0 ? 0.03 : -0.03);
            Expect(c.AllSoaked && c.Spills == 0, "let go a second late and drifting, one bucket waters every pot and none runs over" + at);
        }

        Console.WriteLine("RosesCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

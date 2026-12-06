using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// Feed the furnace, then the valve (FurnaceLogic, GDD 26.18): the door opens by its bar; a scuttle brought is tipped in;
// too fast it chokes; with one only of two, the door waits open for the other; one needed of one, it is the whole fire; all burnt, the door is shut and the valve turned
// until the needle sits in the band long enough; stepping away keeps what is burnt. At many frame rates.
static class FurnaceCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return FurnaceLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        // With the fire full, the opening that settles the pressure in the middle of the band.
        double still = (1 - (N("safeMin") + N("safeMax")) / 2) / N("ventShare") * N("openDeg");
        Expect(still > 0 && still < N("openDeg") && 1 - N("ventShare") < N("safeMin"), "with the fire full, some opening of the valve settles the pressure in the band, and full open is below it");
        Expect((N("safeMax") - N("safeMin")) / N("ventShare") * N("openDeg") > 90, "the band is a quarter turn of the wheel or more wide");
        Expect(N("safeMin") > N("startPressure") && N("safeMax") < N("dangerAt"), "the safe band lies between the start and the red");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new FurnaceLogic((k, p) => heard.Add(k), 3);
            Func<Func<bool>, double, bool, double> until = (stop, most, hold) => { double t = 0; while (!stop() && t < most) { l.Update(dt, hold, 0, 0); t += dt; } return t; };
            Action<double, double> drag = (pxPerSecX, sec) => { for (double t = 0; t < sec; t += dt) l.Update(dt, true, pxPerSecX * dt, 0); };
            // Tips the scuttle to `tilt`, holds it there until empty.
            Action<double> tip = tilt =>
            {
                double t = 0;
                while (l.Now == FurnaceLogic.Step.Feed && t < 30)
                {
                    double want = l.Tilt < tilt ? -Math.Min(tilt - l.Tilt, 0.5 * dt) / N("tiltPerPx") : 0;
                    l.Update(dt, true, 0, want);
                    t += dt;
                    if (l.Coal <= 0) break;
                }
                until(() => l.Now != FurnaceLogic.Step.Feed, 5, false);
            };

            l.Bring(1, 2);
            Expect(l.Now == FurnaceLogic.Step.Open && l.Door == 0 && l.Scuttles == 2, "the door starts shut; two are needed tonight" + at);
            for (double t = 0; t < 3 && l.Door < 1; t += dt) l.Update(dt, true, 200 * dt, 0);
            Expect(l.Door >= 1 && heard.Contains("doorOpen") && l.Now == FurnaceLogic.Step.Take, "moving the mouse right by the bar opens it (its hinge on the right)" + at);
            until(() => l.Now == FurnaceLogic.Step.Feed, 5, false);
            // Tipped right over: the coal rushes in and the fire chokes.
            tip(1);
            Expect(l.Chokes >= 1 && heard.Contains("choke"), "tipped right over, the coal chokes the fire" + at);
            until(() => l.Now != FurnaceLogic.Step.Down, 5, false);
            Expect(l.Fed == 1 && l.Now == FurnaceLogic.Step.More && l.Door >= 1, "one burnt and none left: the door waits open for the other" + at);
            // Stepping away keeps it; the other is brought.
            l.Left();
            Expect(l.Fed == 1 && l.Now == FurnaceLogic.Step.More, "stepping away keeps the one burnt" + at);
            l.Bring(2, 2);
            Expect(l.Now == FurnaceLogic.Step.Take, "the other brought, the hand takes it" + at);
            until(() => l.Now == FurnaceLogic.Step.Feed, 5, false);
            int chokes = l.Chokes;
            tip(N("tiltStart") + (1 - N("tiltStart")) * N("chokeAt") / N("coalPerSec") * 0.8);
            until(() => l.Now != FurnaceLogic.Step.Down, 5, false);
            Expect(l.Chokes == chokes && l.Fed == 2, "tipped steadily it does not choke" + at);
            Expect(l.Now == FurnaceLogic.Step.Shut, "both burnt, the door is shut next" + at);
            drag(-200, 3);
            Expect(l.Door == 0 && l.Now == FurnaceLogic.Step.Valve && heard.Contains("doorShut"), "moving the mouse left shuts it" + at);
            until(() => l.Fire >= 0.99, 20, false);
            // The pressure climbs; the valve opened to just right holds it in the band.
            until(() => l.Needle >= N("safeMin"), 30, false);
            Expect(l.Needle >= N("safeMin") && l.Needle < N("dangerAt"), "the needle climbs with the fire" + at);
            double t0 = 0;
            while (l.Wheel < still && t0 < 30) { l.Update(dt, true, 150 * dt, 0); t0 += dt; }
            Expect(heard.Contains("regrip") && heard.Contains("valve"), "the hand turns the wheel and takes it again" + at);
            until(() => l.Done, 20, false);
            Expect(l.Done && heard.Contains("settled"), "held in the band for holdSec: done" + at);

            // One needed tonight: the one scuttle is the whole fire, and the door is shut next.
            var one = new FurnaceLogic((k, p) => { }, 4);
            one.Bring(1, 1);
            Expect(one.Scuttles == 1, "the server says one is needed tonight" + at);
            for (double t = 0; t < 3 && one.Door < 1; t += dt) one.Update(dt, true, 200 * dt, 0);
            for (double t = 0; t < 5 && one.Now != FurnaceLogic.Step.Feed; t += dt) one.Update(dt, false, 0, 0);
            for (double t = 0; t < 30 && one.Coal > 0; t += dt) one.Update(dt, true, 0, one.Tilt < 0.6 ? -0.4 * dt / N("tiltPerPx") : 0);
            for (double t = 0; t < 5 && (one.Now == FurnaceLogic.Step.Feed || one.Now == FurnaceLogic.Step.Down); t += dt) one.Update(dt, false, 0, 0);
            Expect(one.Fed == 1 && one.Now == FurnaceLogic.Step.Shut && one.FireTo >= 0.99, "one needed and burnt: the fire grows full and the door is shut next" + at);
            var roomy = new FurnaceLogic((k, p) => { }, 4);
            roomy.Bring(1, 9);
            Expect(roomy.Scuttles == (int)N("scuttles"), "never more needed than the furnace has room for" + at);

            // Banked embers: some first openings blow back at you, from Update alone.
            int blew = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var b = new FurnaceLogic((k, p) => { }, seed);
                b.Bring(1);
                for (double t = 0; t < 3 && b.Door < 1; t += dt) b.Update(dt, true, 200 * dt, 0);
                if (b.Blowbacks > 0) blew++;
            }
            Expect(N("startFire") > 0.15 && blew > 0 && blew < 40, "the banked fire blows back at some openings, not all" + at);

            // Stepping away with the scuttle emptied but not yet set down: it counts as burnt, and is not to pour again.
            var e = new FurnaceLogic((k, p) => { }, 2);
            e.Bring(2, 2);
            for (double t = 0; t < 3 && e.Door < 1; t += dt) e.Update(dt, true, 200 * dt, 0);
            for (double t = 0; t < 5 && e.Now != FurnaceLogic.Step.Feed; t += dt) e.Update(dt, false, 0, 0);
            for (double t = 0; t < 30 && e.Coal > 0; t += dt) e.Update(dt, true, 0, e.Tilt < 0.6 ? -0.4 * dt / N("tiltPerPx") : 0);
            e.Left();
            Expect(e.Fed == 1 && e.Coal == 1 && e.Now == FurnaceLogic.Step.Take, "stepping away with a scuttle emptied keeps it burnt; the other is taken next" + at);

            // Left shut, the pressure runs into the red and the boiler bangs.
            var r = new FurnaceLogic((k, p) => heard.Add(k), 1);
            r.Bring(2, 2);
            r.Fed = 2;
            r.FireTo = r.Fire = 1;
            for (int i = 0; i < fps * 2; i++) r.Update(dt, true, 400 * dt, 0);
            r.Left();
            Expect(r.Now == FurnaceLogic.Step.Valve || r.Now == FurnaceLogic.Step.Shut, "stepping away with both burnt goes on to the valve" + at);
            for (int i = 0; i < fps * 20; i++) r.Update(dt, false, 0, 0);
            Expect(r.Bangs >= 1 && heard.Contains("bang"), "left shut, it runs into the red and bangs" + at);
        }

        Console.WriteLine("FurnaceCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// Hold the trunk shut (NailTrunkLogic, GDD 26.18): the nails set, then the hammer; blows drive a nail only with your
// weight on the lid; a scratch warns of each heave; a blow in a heave bends the nail and it is pulled and set again; not
// leant on, a heave bursts the lid and knocks the nail back; stepping away keeps what is driven. At many frame rates.
static class NailCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return NailTrunkLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        int nails = (int)N("nails");
        Expect(N("heaveMinSec") > N("warnSec") + N("blowSec") * 2, "a heave always comes with time to hear it and hold off");
        Expect(N("raiseMin") < 1 && N("pressedMin") <= 1, "the hammer can be raised high enough and the lid pressed shut");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new NailTrunkLogic((k, p) => heard.Add(k), nails, 7);
            Func<Func<bool>, double, bool, double> until = (stop, most, hold) => { double t = 0; while (!stop() && t < most) { l.Update(dt, hold, 0); t += dt; } return t; };
            // Waits, leaning, until no heave is near; then raises the hammer and brings it down, as a careful player would.
            Func<bool> safe = () => l.Heave < 0 && l.NextHeaveIn > 1.0;
            Action blow = () =>
            {
                until(() => l.Press >= 1, 3, true);
                double t = 0;
                while (l.Raise < 0.9 && t < 3) { l.Update(dt, true, -Math.Min(400 * dt, 30)); t += dt; }
                int before = l.Blows;
                l.Update(dt, true, N("flickPxPerSec") * dt * 1.6);
                until(() => l.Blow < 0, 2, true);
                if (l.Blows == before) heard.Add("missed");
            };

            Expect(!l.Hammer && l.Now == NailTrunkLogic.Step.FromBag, "the nails come out of the bag first" + at);
            double bag = until(() => l.Now != NailTrunkLogic.Step.FromBag, 5, false);
            Expect(Math.Abs(bag - N("bagSec")) < 2 * dt + 1e-9, "in bagSec" + at);
            double set = until(() => l.Now != NailTrunkLogic.Step.Set, 10, false);
            Expect(l.Set.All(s => s) && Math.Abs(set - nails * N("setSec")) < (nails + 2) * dt + 1e-9 && heard.Count(k => k == "setNail") == nails, "each nail is set in its mark in setSec" + at);
            until(() => l.Now != NailTrunkLogic.Step.ToHammer, 5, false);
            Expect(l.Now == NailTrunkLogic.Step.Nail && l.Hammer && l.Driven.All(d => d == 0), "then the hand takes the hammer" + at);
            Expect(l.LidM > 0, "the lid stands ajar while nobody leans on it" + at);
            until(() => l.Press >= 1, 3, true);
            Expect(l.LidM < 1e-9 || l.Heave >= 0, "leant on, it shuts flush" + at);

            // Not leant on, no blow lands: the hammer only bounces.
            until(() => l.Press <= 0 && safe(), 10, false);
            l.Update(dt, true, 0);
            double tr = 0;
            while (l.Raise < 0.9 && tr < 3) { l.Update(dt, true, -Math.Min(400 * dt, 30)); tr += dt; }
            Expect(l.Raise >= 0.9 && l.Raise <= 1, "moving the mouse up raises the hammer" + at);
            // A slow move down only lowers it.
            double high = l.Raise;
            l.Update(dt, true, 60 * dt);
            Expect(l.Blow < 0 && l.Raise < high, "a slow move down only lowers it" + at);

            // A careful blow between heaves, leaning: a third in.
            until(safe, 10, true);
            blow();
            Expect(Math.Abs(l.Driven[0] - 1 / N("blows")) < 1e-6 || l.Bent[0] || l.Now == NailTrunkLogic.Step.Pull, "a blow, leant on, drives the nail a third of the way" + at);

            // A blow landing in a heave bends the nail: pulled, then set again.
            until(() => l.Heave < 0 && l.Warn > 0, 10, true);
            while (l.Raise < 0.9) l.Update(dt, true, -Math.Min(400 * dt, 30));
            until(() => l.Heave >= 0, 3, true);
            l.Update(dt, true, N("flickPxPerSec") * dt * 1.6);
            until(() => l.Blow < 0, 2, true);
            Expect(l.Now == NailTrunkLogic.Step.Pull && l.Bends == 1 && heard.Contains("bend"), "a blow in a heave glances off and bends the nail" + at);
            until(() => l.Now != NailTrunkLogic.Step.Pull, 5, true);
            Expect(!l.Set[0] && l.Driven[0] == 0 && l.Now == NailTrunkLogic.Step.FromBag && heard.Contains("pulled"), "the claw pulls it, and a new one is fetched" + at);
            until(() => l.Now == NailTrunkLogic.Step.Nail, 10, false);
            Expect(l.Set.All(s => s), "and set" + at);

            // A heave with nobody leaning: the lid bursts up and the nail under way loses a blow.
            until(safe, 10, true);
            blow();
            int k0 = l.Current;
            double was = l.Driven[k0];
            int bursts = l.Bursts;
            until(() => l.Bursts > bursts || l.Heaves > 50, 20, false);
            Expect(l.Bursts == bursts + 1 && heard.Contains("burst") && l.Driven[k0] < was, "a heave nobody holds down bursts the lid and knocks the nail back" + at);
            Expect(l.Heaves > 0 && heard.Contains("scratch"), "a scratch inside warns of each heave" + at);

            // Stepping away keeps what is driven; a bent nail would be pulled.
            until(() => l.Burst < 0, 3, true);
            until(safe, 10, true);
            blow();
            double kept = l.Driven.Sum();
            l.Left();
            Expect(Math.Abs(l.Driven.Sum() - kept) < 1e-9 && l.Set.All(s => s) && l.Now == NailTrunkLogic.Step.ToHammer && l.Press == 0, "stepping away keeps every nail as it is; the hammer goes back" + at);
            until(() => l.Now == NailTrunkLogic.Step.Nail, 5, false);
            for (int tries = 0; tries < 40 && !l.AllHome; tries++)
            {
                if (l.Now != NailTrunkLogic.Step.Nail) { until(() => l.Now == NailTrunkLogic.Step.Nail, 10, true); continue; }
                until(safe, 10, true);
                blow();
            }
            until(() => l.Now != NailTrunkLogic.Step.Nail, 2, true);
            Expect(l.AllHome && l.Now == NailTrunkLogic.Step.Quiet && heard.Contains("lastThump") && heard.Contains("home"), "all home: one last thump, then quiet" + at);
            until(() => l.Done, 10, false);
            Expect(l.Done && !l.Hammer && l.LidM == 0, "and the hammer goes back to the bag: done" + at);
        }

        Console.WriteLine("NailCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

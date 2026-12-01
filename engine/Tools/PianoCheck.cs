using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The new piano's rules (PianoLogic.Left and the rounds kept, GDD 26.18), at many frame rates.
static class PianoCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<int>();
            int sour = 0, noise = 0;
            var dice = new Random(7);
            var l = new PianoLogic((k, p) => { if (k == "note") heard.Add(p); else sour++; }, () => noise++, dice.NextDouble);
            Action listen = () => { heard.Clear(); for (double t = 0; l.Listening && t < 20; t += dt) l.Update(dt, -1); };
            Action<int> press = key => { for (double t = 0; l.Ring > 0 && t < 2; t += dt) l.Update(dt, -1); l.Update(dt, key); };
            listen();
            Expect(heard.SequenceEqual(l.Tune.Take(4)), "the first tune is the first four notes" + at);
            for (int i = 0; i < 4; i++) press(l.Tune[i]);
            Expect(l.Round == 1 && l.Listening, "the first round is played" + at);
            listen();
            Expect(heard.Count == 5, "the second has a note more" + at);
            press(l.Tune[0]);
            press(l.Tune[1]);
            l.Left();
            Expect(l.Round == 1 && l.Step == 0 && l.Listening && l.Showing == -1 && l.Ring == 0, "stepping away keeps the round and rests the keys" + at);
            Expect(noise == 0 && sour == 0, "and makes no noise" + at);
            listen();
            Expect(heard.SequenceEqual(l.Tune.Take(5)), "back at it the same tune plays again, all of it" + at);
            l.Left();
            l.Update(dt, l.Tune[0]);
            Expect(l.Listening && l.Step == 0, "a key pressed while it plays does nothing" + at);
            listen();
            press(l.Tune[0]);
            press((l.Tune[1] + 1) % HandsConfig.I("piano", "keys"));
            Expect(noise == 1 && sour == 1 && l.Again && l.Listening && l.Round == 1, "a wrong key is one sour note and one noise, and the tune again" + at);
            l.Left();
            Expect(!l.Again && l.Round == 1, "left after a wrong key, the round is still kept" + at);
            listen();
            int before = heard.Count;
            press(l.Tune[0]);
            l.Update(dt, l.Tune[1]);
            Expect(l.Step == 1 && heard.Count == before + 1, "a key while the last still rings does nothing" + at);
            for (int i = 1; i < 5; i++) press(l.Tune[i]);
            listen();
            Expect(heard.Count == 6, "the third has six" + at);
            for (int i = 0; i < 6; i++) press(l.Tune[i]);
            Expect(l.Done, "and it is in tune" + at);
            l.Left();
            Expect(l.Done && !l.Listening, "left when done, it stays done" + at);
        }
        Console.WriteLine("PianoCheck: " + passed + " passed, " + failed + " failed");
        return failed > 0 ? 1 : 0;
    }
}

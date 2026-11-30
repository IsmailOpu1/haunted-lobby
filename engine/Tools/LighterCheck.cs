using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The lighter's rules (LighterLogic.cs, GDD 26.18), at many frame rates.
static class LighterCheck
{
    static int failed, passed;
    static readonly List<string> sounds = new List<string>();

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string k) { return HandsConfig.N("lighter", k); }

    static LighterLogic New()
    {
        sounds.Clear();
        return new LighterLogic((kind, pitch) => sounds.Add(kind), () => 0.3);
    }

    /// <summary>A flick of so many pixels a second for 0.15 s.</summary>
    static void Flick(LighterLogic l, double fps, double pxPerSec)
    {
        for (double t = 0; t < 0.15; t += 1 / fps) l.Update(1 / fps, false, true, pxPerSec / fps, 0);
    }

    static double HoldUnder(LighterLogic l, double fps, double max)
    {
        double t = 0;
        while (!l.Caught && t < max) { l.Update(1 / fps, true, false, 0, 0); t += 1 / fps; }
        return t;
    }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            var l = New();
            Expect(!l.Open && !l.Lit, "starts shut" + at);
            Expect(!l.Settled, "unlit it is not settled" + at);
            l.Update(1 / fps, true, false, 0, 0);
            Expect(l.Heat == 0, "unlit it heats nothing" + at);
            l.Update(1 / fps, false, true, 0, 0);
            Expect(l.Open && !l.Lit && sounds.Contains("lid"), "pressing opens the lid" + at);
            Flick(l, fps, N("sparkPxPerSec") * 1.6);
            Expect(!l.Lit && sounds.Contains("flint"), "a weak flick only sparks" + at);

            l = New();
            Flick(l, fps, N("strikePxPerSec") * 2);
            Expect(l.Lit, "a flick lights it" + at);
            l.Update(1 / fps, false, true, 300, N("outRadPerSec") * 3);
            Expect(l.Lit && !l.Settled, "the rest of the flick does not blow it out" + at);
            double took = HoldUnder(l, fps, 60);
            Expect(Math.Abs(took - N("catchSec")) < 0.15, "catches after catchSec, took " + took + at);
            Expect(!l.Lit && !l.Open && !l.Done, "then the lighter shuts and the letter burns" + at);
            double b = 0;
            while (!l.Done && b < 60) { l.Update(1 / fps, false, false, 0, 0); b += 1 / fps; }
            Expect(Math.Abs(b - N("burnSec")) < 0.15, "burns for burnSec, took " + b + at);
            // Stepping away keeps what you have done.
            l = New();
            Flick(l, fps, N("strikePxPerSec") * 2);
            double before = HoldUnder(l, fps, 4), kept = l.Heat;
            l.Left();
            Expect(!l.Lit && !l.Open && l.Heat == kept, "stepping away keeps the heat" + at);
            for (double t = 0; t < 3; t += 1 / fps) l.Update(1 / fps, false, false, 0, 0);
            Expect(l.Heat == kept, "nothing cools before you strike again" + at);
            Flick(l, fps, N("strikePxPerSec") * 2);
            Expect(l.Lit, "it lights again at once" + at);
            double after = HoldUnder(l, fps, 60);
            Expect(Math.Abs(before + after - N("catchSec")) < 0.5, "the two tries add up, " + before + " and " + after + at);
            for (double t = 0; t < 2; t += 1 / fps) l.Update(1 / fps, false, false, 0, 0);
            double gone = l.Burned;
            l.Left();
            Expect(!l.Caught && l.Burned == gone && gone > 1.8, "left burning it goes out, what burned is gone" + at);
            Flick(l, fps, N("strikePxPerSec") * 2);
            HoldUnder(l, fps, 60);
            double rest = 0;
            while (!l.Done && rest < 60) { l.Update(1 / fps, false, false, 0, 0); rest += 1 / fps; }
            Expect(l.Done && Math.Abs(rest - (N("burnSec") - gone)) < 0.15, "and the rest burns, " + rest + at);
            l.Left();
            Expect(!l.Done && l.Burned <= N("burnSec") * N("leftBurntShare") + 1e-9, "never left so burnt that nothing hangs there" + at);
            Expect(N("catchSec") + N("burnSec") > HandsConfig.Path("tasks", "serverMinSec"), "the shortest try is long enough for the server");

            l = New();
            Flick(l, fps, N("strikePxPerSec") * 2);
            for (double t = 0; t < 20; t += 1 / fps) l.Update(1 / fps, false, false, 0, 0);
            Expect(l.Lit, "it does not burn out" + at);
            l.Update(1 / fps, false, false, 0, N("outRadPerSec") + 0.1);
            Expect(!l.Lit && sounds.Contains("fizz"), "turning too fast blows it out" + at);
            l.Update(1 / fps, false, true, N("strikePxPerSec"), 0);
            Expect(!l.Lit, "not lit again at once" + at);
            for (double t = 0; t < N("relightSec") + 0.2; t += 1 / fps) l.Update(1 / fps, false, false, 0, 0);
            Flick(l, fps, N("strikePxPerSec") * 2);
            Expect(l.Lit, "then it lights again" + at);

            l = New();
            Flick(l, fps, N("strikePxPerSec") * 2);
            for (double t = 0; t < 2; t += 1 / fps) l.Update(1 / fps, true, false, 0, 0);
            double warm = l.Heat;
            for (double t = 0; t < 1; t += 1 / fps) l.Update(1 / fps, false, false, 0, 0);
            Expect(l.Heat < warm && l.Heat > 0, "off the flame it cools slowly" + at);
            l.Update(1 / fps, false, true, -500, 0);
            Expect(l.Lit, "pushing up does nothing to a lit flame" + at);

            l = New();
            for (double t = 0; t < 3; t += 1 / fps) l.Update(1 / fps, false, false, 900, 0);
            Flick(l, fps, 60);
            Expect(!l.Lit, "a slow drag never lights it" + at);
            double widest = 0;
            for (double t = 0; t < 60; t += 1 / fps) { l.Update(1 / fps, false, false, 0, 0); widest = Math.Max(widest, Math.Abs(l.Sway)); }
            Expect(widest <= N("swayM") + 1e-9 && widest > N("swayM") * 0.8, "sways within swayM" + at);
        }
        Console.WriteLine("LighterCheck: " + passed + " passed, " + failed + " failed");
        return failed > 0 ? 1 : 0;
    }
}

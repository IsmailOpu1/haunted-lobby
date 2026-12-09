using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Haunted.Sim;

// The storm and the small frights (ScareLogic.cs; tasks-v2 section 6): the same storm for everyone in a room, thunder
// after its flash, a Photosensitive flash with no sudden change; the bed, the pictures and the shadow change only out of
// your sight (but for the lunge), come at most once a night, and always end, careful player or clumsy, at many frame rates.
static class ScaresCheck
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
        var config = read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json")));
        var storm = Json.Obj(config, "storm");
        var scares = Json.Obj(config, "scares");
        Storm(storm);
        foreach (double fps in new[] { 20.0, 60, 144 })
        {
            Bed(Json.Obj(scares, "bed"), 1 / fps, " at " + fps + " fps");
            Pictures(Json.Obj(scares, "pictures"), 1 / fps, " at " + fps + " fps");
            Shadow(Json.Obj(scares, "shadow"), 1 / fps, " at " + fps + " fps");
        }
        Console.WriteLine("ScaresCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    static void Storm(object c)
    {
        Func<string, double> N = k => Json.Num(c, k);
        var a = new StormLogic(c, "QWERT", 900);
        var b = new StormLogic(c, "QWERT", 900);
        var other = new StormLogic(c, "ZXCVB", 900);
        Expect(a.Strikes.Count == b.Strikes.Count && a.Strikes.Count > 5, "a 15-minute night has a storm (" + a.Strikes.Count + " strikes)");
        bool same = true;
        for (int i = 0; i < a.Strikes.Count; i++) same &= a.Strikes[i].At == b.Strikes[i].At && a.Strikes[i].Km == b.Strikes[i].Km;
        Expect(same, "the same room's code gives every player the same strikes");
        Expect(other.Strikes[0].At != a.Strikes[0].At, "another room has another storm");
        Expect(a.Strikes[0].At >= N("firstSec") * 0.6 && a.Strikes[0].At <= N("firstSec") * 1.4, "the first strike comes about firstSec into the night");
        bool gaps = true, kms = true;
        for (int i = 1; i < a.Strikes.Count; i++)
        {
            double gap = a.Strikes[i].At - a.Strikes[i - 1].At;
            gaps &= gap >= N("minGapSec") - 1e-9 && gap <= N("maxGapSec") + 1e-9;
        }
        foreach (var s in a.Strikes) kms &= s.Km >= N("nearKm") && s.Km <= N("farKm");
        Expect(gaps, "strikes are minGapSec to maxGapSec apart");
        Expect(kms, "strikes are nearKm to farKm away");
        Expect(a.Strikes[a.Strikes.Count - 1].At >= 900, "the storm lasts the whole night");
        foreach (var s in a.Strikes)
        {
            double delay = a.ThunderDelay(s);
            Expect(delay >= N("nearKm") * 1000 / N("soundMps") - 1e-9 && delay > 1.5, "thunder comes after the flash (" + delay.ToString("0.0") + " s)");
            double top = 0, topPhoto = 0, jump = 0, prev = 0;
            for (double t = 0; t < 3; t += 1 / 240.0)
            {
                top = Math.Max(top, a.Flash(s, t, false));
                double p = a.Flash(s, t, true);
                topPhoto = Math.Max(topPhoto, p);
                jump = Math.Max(jump, Math.Abs(p - prev));
                prev = p;
            }
            Expect(top > 0.3 && top <= 1, "a flash is seen, near or far (" + top.ToString("0.00") + ")");
            Expect(a.Flash(s, N("flashSec") + 0.01, false) == 0 && a.Flash(s, -0.01, false) == 0, "a flash is over within flashSec");
            Expect(topPhoto <= N("photoPeak") + 1e-9 && topPhoto > 0, "Photosensitive: the flash keeps under photoPeak");
            Expect(jump < 0.01, "Photosensitive: no sudden change (largest step " + jump.ToString("0.0000") + " in 1/240 s)");
        }
        Expect(a.Last(a.Strikes[2].At + 0.1) == 2 && a.Last(0) == -1, "the strike going now is found");
    }

    // A walk through the bed's room: out of view as you come in, near it, look away and back; nothing changes in sight.
    static void Bed(object c, double dt, string at)
    {
        Func<string, double> N = k => Json.Num(c, k);
        int sat = 0, gone = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var l = new BedScareLogic(c, new Random(seed));
            double now = 0;
            ScareShow before = l.Show;
            bool changedInSight = false, breathedFar = false, breathedNear = false;
            Action<double, double, bool, bool> run = (sec, dist, seen, may) =>
            {
                for (double t = 0; t < sec; t += dt, now += dt)
                {
                    l.Update(now, dt, dist, seen, may, () => true);
                    if (seen && l.Show != before && before != ScareShow.None) changedInSight = true;
                    if (l.Breathing && dist >= N("nearM")) breathedFar = true;
                    if (l.Breathing) breathedNear = true;
                    before = l.Show;
                }
            };
            run(1, N("roomM") - 1, false, true);
            Expect(l.Show == ScareShow.Lying, "the shape is there as you come in" + at);
            run(2, N("roomM") - 1, true, true);
            run(3, N("nearM") - 0.5, true, true);
            run(N("awaySec") + 0.2, N("nearM") - 0.5, false, true);
            if (l.Show == ScareShow.Sitting) sat++; else if (l.Show == ScareShow.None) gone++;
            run(N("sitSeenSec") + 0.5, N("nearM") - 0.5, true, true);
            Expect(l.Show != ScareShow.Sitting || l.SatLongEnough, "sitting, it waits only for you to look away" + at);
            run(1, N("nearM") - 0.5, false, true);
            Expect(l.Show == ScareShow.None, "looking away again, it is gone" + at);
            Expect(!changedInSight, "the bed never changes while you see it" + at);
            Expect(!breathedFar && breathedNear, "it breathes only within nearM" + at);
            // Back again later the same night: never a second time.
            run(1, 20, false, true);
            run(5, N("roomM") - 1, false, true);
            Expect(l.Show == ScareShow.None && l.Used, "a bed never repeats in a night" + at);
        }
        Expect(sat > 5 && gone > 5, "it sits up sometimes and is gone other times (" + sat + " sat, " + gone + " gone)" + at);

        // Not this visit: nothing until you leave the room and come back.
        {
            var l = new BedScareLogic(c, new Random(1));
            int asked = 0;
            double now = 0;
            for (int i = 0; i < 100; i++, now += dt) l.Update(now, dt, N("roomM") - 1, false, true, () => { asked++; return false; });
            Expect(asked == 1 && l.Show == ScareShow.None, "one chance a visit" + at);
            for (int i = 0; i < 10; i++, now += dt) l.Update(now, dt, N("roomM") + 3, false, true, () => false);
            l.Update(now, dt, N("roomM") - 1, false, true, () => { asked++; return true; });
            Expect(asked == 2 && l.Show == ScareShow.Lying, "another chance on coming back" + at);
            // Looking at the bed as you come: it never appears in your sight.
            var w = new BedScareLogic(c, new Random(2));
            w.Update(0, dt, N("roomM") - 1, true, true, () => true);
            Expect(w.Show == ScareShow.None && !w.Used, "it never appears in your sight" + at);
        }
        // Clumsy: runs in and out without ever looking; a hunt's silence starts while it lies there.
        {
            var l = new BedScareLogic(c, new Random(3));
            double now = 0;
            for (int i = 0; i < 30; i++, now += dt) l.Update(now, dt, N("nearM") - 1, false, true, () => true);
            for (int i = 0; i < 30; i++, now += dt) l.Update(now, dt, N("roomM") + 5, false, true, () => true);
            Expect(l.Show == ScareShow.None, "leaving without a look, the shape is gone" + at);
            var h = new BedScareLogic(c, new Random(4));
            h.Update(0, dt, N("nearM") - 1, false, true, () => true);
            h.Update(dt, dt, N("nearM") - 1, true, true, () => true);
            h.Update(2 * dt, dt, N("nearM") - 1, true, false, () => true);
            Expect(h.Show == ScareShow.Lying && !h.Breathing, "the silence before a hunt stops its breath, and it stays while seen" + at);
            h.Update(3 * dt, dt, N("nearM") - 1, false, false, () => true);
            Expect(h.Show == ScareShow.None, "in a hunt it is gone the moment you look away" + at);
        }
    }

    static void Pictures(object c, double dt, string at)
    {
        Func<string, double> N = k => Json.Num(c, k);
        // The watcher: eyes, then the head turned, then as it was.
        {
            var l = new PictureScareLogic(c, new Random(1));
            double now = 0;
            var events = new List<string>();
            bool changedInSight = false;
            ScareShow before = l.Show;
            Action<double, double, bool, bool> run = (sec, dist, seen, may) =>
            {
                for (double t = 0; t < sec; t += dt, now += dt)
                {
                    var e = l.Update(now, dist, seen, may, () => true, false);
                    if (e != null) events.Add(e);
                    if (seen && l.Show != before && before != ScareShow.None) changedInSight = true;
                    before = l.Show;
                }
            };
            run(0.5, N("nearM") - 1, false, true);
            Expect(l.Show == ScareShow.Eyes, "a watcher's eyes are on you" + at);
            run(3, 4, true, true);
            run(N("awaySec") + 0.1, 4, false, true);
            Expect(l.Show == ScareShow.Turned && events.Contains("turn"), "looking away, its head has turned to you" + at);
            run(2, 4, true, true);
            run(N("awaySec") + 0.1, 4, false, true);
            Expect(l.Show == ScareShow.None && events.Contains("done"), "look away again and it is as it was" + at);
            Expect(!changedInSight, "a watcher never moves in your sight" + at);
            run(1, 20, false, true);
            run(1, N("nearM") - 1, false, true);
            Expect(l.Show == ScareShow.None && l.Used, "a picture never repeats in a night" + at);
        }
        // The lunger: still until you are close and looking, then out, then an empty canvas until you look away.
        {
            var l = new PictureScareLogic(c, new Random(2));
            double now = 0;
            l.Update(now, N("nearM") - 1, false, true, () => true, true);
            for (int i = 0; i < 60; i++, now += dt) l.Update(now, N("lungeM") + 1, true, true, () => true);
            Expect(l.Show == ScareShow.Lying, "a lunger waits while you look from afar" + at);
            string e = null;
            for (int i = 0; i < 3 && e == null; i++, now += dt) e = l.Update(now, N("lungeM") - 1, true, true, () => true);
            Expect(e == "lunge" && l.Show == ScareShow.Lunge, "close and looking, the face lunges" + at);
            for (double t = 0; t < N("lungeSec") + 0.2; t += dt, now += dt) l.Update(now, N("lungeM") - 1, true, true, () => true);
            Expect(l.Show == ScareShow.Empty, "after the lunge the canvas is empty" + at);
            for (double t = 0; t < 2; t += dt, now += dt) l.Update(now, N("lungeM") - 1, true, true, () => true);
            Expect(l.Show == ScareShow.Empty, "it stays empty while you look" + at);
            for (double t = 0; t < N("awaySec") + 0.1; t += dt, now += dt) l.Update(now, N("lungeM") - 1, false, true, () => true);
            Expect(l.Show == ScareShow.None, "look away and the sitter is back" + at);
        }
        // Clumsy: sprints past never looking; a meeting is called while the eyes follow.
        {
            var l = new PictureScareLogic(c, new Random(3));
            double now = 0;
            l.Update(now, N("nearM") - 1, false, true, () => true, false);
            for (int i = 0; i < 20; i++, now += dt) l.Update(now, N("nearM") + 5, false, true, () => true);
            Expect(l.Show == ScareShow.None, "passing by without a look, it ends unseen" + at);
            var m = new PictureScareLogic(c, new Random(4));
            m.Update(0, N("nearM") - 1, false, true, () => true, false);
            m.Update(dt, 3, true, false, () => true);
            Expect(m.Show == ScareShow.Eyes, "in a meeting it never moves in your sight" + at);
            m.Update(2 * dt, 3, false, false, () => true);
            Expect(m.Show == ScareShow.None, "and ends as you look away" + at);
            var s = new PictureScareLogic(c, new Random(5));
            s.Update(0, N("nearM") - 1, true, true, () => true);
            Expect(s.Show == ScareShow.None && !s.Used, "it never starts in your sight" + at);
        }
    }

    static void Shadow(object c, double dt, string at)
    {
        Func<string, double> N = k => Json.Num(c, k);
        var l = new ShadowLogic(c);
        Expect(!l.Due(0) && !l.Due(N("checkSec") - 1) && l.Due(N("checkSec") + dt) && !l.Due(N("checkSec") + 1), "a chance every checkSec" + at);
        Func<double, bool, bool, bool, double, string> run = (sec, seen, lit, may, dist) =>
        {
            string why = null;
            for (double t = 0; t < sec && why == null; t += dt) why = l.Update(100 + t, dt, dist, seen, lit, may);
            return why;
        };
        l.Place(100);
        Expect(run(1, true, true, true, 15) == "lit", "your torch on it, it is gone" + at);
        l.Place(100);
        Expect(run(1, true, false, true, N("goneM") - 0.5) == "near", "coming near, it is gone" + at);
        l.Place(100);
        Expect(run(N("seenSec") + 0.5, true, false, true, 15) == "stared", "stared at, it melts into the dark" + at);
        l.Place(100);
        Expect(run(N("unseenSec") + 1, false, false, true, 15) == "unseen", "never seen, it goes" + at);
        l.Place(100);
        run(1, true, false, true, 15);
        Expect(run(1, false, false, true, 15) == "looked away", "seen once, it is gone as you look away" + at);
        l.Place(100);
        Expect(run(1, false, false, false, 15) == "danger", "a hunt or meeting, it is gone" + at);
        Expect(!l.Standing, "nothing is left in the doorway" + at);
    }
}

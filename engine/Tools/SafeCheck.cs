using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Haunted.Sim;

// Open the safe (SafeLogic, GDD 26.18): tonight's code and cards are the same on every screen and new each night; turning
// right to the first number and back catches it, left to the second and back catches it, right to the third and the handle
// draws the bolts; a turn ended anywhere else lets the wheels fall loose; the handle off the code jams; the gates click as
// they pass, the true one among false ones; stepping away keeps the dial and the wheels. At many frame rates.
static class SafeCheck
{
    static int failed, passed;

    static void Expect(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAILED: " + what); }
    }

    static double N(string key) { return SafeLogic.N(key); }

    static int Main(string[] args)
    {
        var read = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        HandsConfig.Load(read.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "engine-data/config.json"))));
        int n = SafeLogic.Numbers, wheels = (int)N("wheels");
        double step = SafeLogic.StepDeg;
        Expect(N("reverseDeg") < step && N("gateDeg") < step / 2, "a turn back of one number ends a turn, and each number has its own gate");
        int[] code, code2, nc; int[][] gates, gates2, ng;
        SafeLogic.Make("ABCD", "task-safe", out code, out gates);
        SafeLogic.Make("ABCD", "task-safe", out code2, out gates2);
        Expect(code.SequenceEqual(code2) && gates.Zip(gates2, (a, b) => a.SequenceEqual(b)).All(x => x), "the code is the same on every screen");
        Expect(code.Length == wheels && code.All(c => c >= 0 && c < n), "a number for each wheel");
        var codes = new HashSet<string>();
        for (int i = 0; i < 100; i++)
        {
            SafeLogic.Make("R" + i, "task-safe", out nc, out ng); var c = nc; var g = ng;
            codes.Add(string.Join(",", c));
            Func<int, int, int> gap = (a, b) => Math.Min(((a - b) % n + n) % n, ((b - a) % n + n) % n);
            bool apart = c.All(a => gap(a, 0) >= N("apart")) && c.All(a => c.All(b => a == b || gap(a, b) >= N("apart")));
            bool gatesOk = g.Length == wheels && Enumerable.Range(0, wheels).All(w => g[w][0] == c[w] && g[w].Length == N("decoys") + 1 && g[w].Distinct().Count() == g[w].Length);
            if (!apart || !gatesOk) { Expect(false, "night " + i + ": numbers apart and gates right"); break; }
        }
        Expect(codes.Count >= 95, "a new code each night");
        var rooms = new[] { "A", "B", "C", "D", "E", "F", "G" };
        var cards = SafeLogic.Cards("ABCD", "task-safe", rooms, wheels);
        Expect(cards.Length == wheels && cards.Select(c => rooms[c]).Distinct().Count() == wheels && cards.SequenceEqual(SafeLogic.Cards("ABCD", "task-safe", rooms, wheels)), "the cards lie in different rooms, the same for everyone");
        var placesSeen = new HashSet<int>();
        for (int i = 0; i < 50; i++) foreach (var c in SafeLogic.Cards("R" + i, "task-safe", rooms, wheels)) placesSeen.Add(c);
        Expect(placesSeen.Count == rooms.Length, "over the nights the cards lie in every place");

        foreach (double fps in new[] { 20.0, 30, 60, 144, 240 })
        {
            string at = " at " + fps + " fps";
            double dt = 1 / fps;
            var heard = new List<string>();
            var l = new SafeLogic((k, p) => heard.Add(k), code, gates);
            // The dial turned to a number the careful way: fast most of the way, slowly near it, stopping on it.
            Action<int, int> to = (num, dir) =>
            {
                double target = num * step;
                double now = l.Angle;
                double d = dir > 0 ? ((target - now) % 360 + 360) % 360 : -(((now - target) % 360 + 360) % 360);
                if (Math.Abs(d) < step) d += dir * 360;
                double goal = now + d;
                for (int i = 0; i < 100000 && Math.Abs(goal - l.Angle) > 0.05; i++)
                {
                    double left = goal - l.Angle;
                    double speed = Math.Abs(left) > 2 * step ? N("maxDegPerSec") * 0.9 : 15;
                    double px = Math.Sign(left) * Math.Min(Math.Abs(left), speed * dt) / N("degPerPx");
                    l.Update(dt, "dial", true, px, 0);
                }
            };
            Action<double> handle = dy => { for (int i = 0; i < (int)(2 / dt); i++) l.Update(dt, "handle", true, 0, dy * dt); };
            Action rest = () => { for (int i = 0; i < (int)(1 / dt); i++) l.Update(dt, null, false, 0, 0); };

            // Off the code the handle jams, a clank.
            handle(200);
            Expect(l.Jams == 1 && heard.Contains("jam") && l.Handle <= N("jamAt") + 1e-9 && l.Now == SafeLogic.Step.Dial, "off the code the handle jams" + at);
            rest();
            Expect(l.Handle == 0, "and springs back" + at);

            // The first number turning right, every gate clicking on the way.
            int contacts = l.Contacts;
            to(code[0], 1);
            Expect(l.Number == code[0] && l.Contacts > contacts && heard.Contains("tick"), "turning right to the first number: ticks and gate clicks" + at);
            to(code[1], -1);
            Expect(l.Wheels == 1 && heard.Contains("clunk"), "turning back from it catches the first wheel" + at);
            // Overshooting the second by a number and coming back lets them fall loose.
            to(Mod(code[1] - 1, n), -1);
            to(code[1], 1);
            Expect(l.Wheels == 0 && l.Spoils == 1 && heard.Contains("loose"), "a turn ended off the number lets the wheels fall loose" + at);

            // The whole code, then the handle and the door.
            to(code[0], 1);
            to(code[1], -1);
            to(code[2], 1);
            Expect(l.Wheels == 2 && l.OnCode, "right, left, right: on the code" + at);
            l.Left();
            Expect(l.Wheels == 2 && l.OnCode && l.Handle == 0, "stepping away keeps the dial and the wheels" + at);
            handle(200);
            Expect(l.Now == SafeLogic.Step.Door && heard.Contains("bolts"), "on the code the handle draws the bolts" + at);
            l.Left();
            Expect(l.Now == SafeLogic.Step.Door && l.Handle == 1, "stepping away with the bolts drawn keeps them" + at);
            for (int i = 0; i < (int)(6 / dt) && !l.Done; i++) l.Update(dt, "handle", true, 0, 150 * dt);
            Expect(l.Done && l.Door >= 1 && heard.Contains("doorSwing"), "pulled, the door swings open: done" + at);

            // A wheel's false gate clicks just as its true one, but stopping there lets them fall loose.
            int decoy = gates[0].Skip(1).First();
            Expect(decoy != code[0], "a false gate is not the number" + at);
            var f2 = new SafeLogic((k, p) => heard.Add("f:" + k), code, gates);
            l = f2;
            to(decoy, 1);
            int clunks = f2.Clunks;
            to(code[1], -1);
            Expect(f2.Clunks == clunks && f2.Wheels == 0, "stopping at a false gate catches nothing" + at);
        }
        Console.WriteLine("SafeCheck: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    static int Mod(int a, int n) { return ((a % n) + n) % n; }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Haunted.Sim
{
    /// <summary>
    /// Open the safe (E4, GDD 26.18): a small iron safe on the floor of Guest Room 1. Its code is `wheels` numbers of a dial of `numbers`,
    /// new each night (from the night's seed), each written on a card in a different upstairs room. Hold the dial and move
    /// the mouse right to turn it right. Every number passes with a tick; at the wheel's number and at a few others the
    /// fence touches a gate, a double click, and the dial gives a little: the cards say which of them is the one. The first
    /// number is set turning right, the second left, the third right. Turn back past a number and the turn ends there: on
    /// the wheel's number the wheel is caught (a clunk), anywhere else the wheels fall loose (a rattle) and it starts again.
    /// On the third, turn the handle down: on the code the bolts draw and the door swings open; else it jams (a clank the
    /// ghost hears) and the wheels fall loose. Its numbers are config.tasks.hands.safe.
    /// </summary>
    public class SafeLogic
    {
        public enum Step { Dial, Door, Done }

        Play play;
        public Step Now { get; private set; }
        public readonly int[] Code;
        /// <summary>For each wheel, the numbers where the fence touches a gate: its own first, then the false ones.</summary>
        public readonly int[][] Gates;
        /// <summary>The dial's turn in degrees, right positive (the number at the mark is Number); how many wheels are caught.</summary>
        public double Angle;
        public int Wheels;
        /// <summary>The handle turned down (0 to 1); the door open (0 to 1); the dial giving at a gate (1 just now, fading).</summary>
        public double Handle, Door, Give;
        /// <summary>A jam under way (0 to 1, -1: none).</summary>
        public double Jam = -1;
        /// <summary>Counts, for friends and the sounds.</summary>
        public int Ticks, Contacts, Clunks, Spoils, Jams;
        /// <summary>The turn under way: its way (+1 right, -1 left, 0 none yet) and the farthest it has gone that way.</summary>
        int way;
        double peak;
        bool swinging;
        /// <summary>It jammed under the hand: it turns again only once let go.</summary>
        bool jammed;

        public SafeLogic(Play play, int[] code, int[][] gates)
        {
            this.play = play;
            Code = code;
            Gates = gates;
            Now = Step.Dial;
        }

        public static double N(string key) { return HandsConfig.N("safe", key); }
        public static int Numbers { get { return (int)N("numbers"); } }
        public static double StepDeg { get { return 360.0 / Numbers; } }

        public void Rehear(Play to) { play = to; }
        public bool Done { get { return Now == Step.Done; } }
        /// <summary>The number at the mark (the nearest).</summary>
        public int Number { get { return Mod((int)Math.Round(Angle / StepDeg), Numbers); } }
        /// <summary>The way the wheel being set is turned to: right for the first and third, left for the second.</summary>
        public int Want { get { return Wheels % 2 == 0 ? 1 : -1; } }
        /// <summary>The dial is on the last wheel's number (the handle will turn).</summary>
        public bool OnCode { get { return Wheels == Code.Length - 1 && Near(Angle, Code[Code.Length - 1]); } }

        static int Mod(int a, int n) { return ((a % n) + n) % n; }

        /// <summary>Within gateDeg of that number.</summary>
        static bool Near(double angle, int number)
        {
            double off = angle - number * StepDeg;
            off -= 360 * Math.Round(off / 360);
            return Math.Abs(off) <= N("gateDeg");
        }

        /// <summary>
        /// Tonight's code and gates, the same for everyone: `wheels` numbers at least `apart` from each other and from 0
        /// (where the dial rests), and for each wheel `decoys` false gates at least `apart` from its own number and each other.
        /// </summary>
        public static void Make(string seed, string stationId, out int[] code, out int[][] gates)
        {
            int n = (int)N("numbers"), wheels = (int)N("wheels"), decoys = (int)N("decoys"), apart = (int)N("apart");
            var next = Seeded.Random(seed, stationId, "safe");
            Func<int, int, int> gap = (a, b) => Math.Min(Mod(a - b, n), Mod(b - a, n));
            var c = new List<int>();
            for (int tries = 0; c.Count < wheels && tries < 1000; tries++)
            {
                int k = (int)Math.Floor(next() * n) % n;
                if (gap(k, 0) >= apart && c.All(o => gap(o, k) >= apart)) c.Add(k);
            }
            code = c.ToArray();
            gates = new int[wheels][];
            for (int w = 0; w < wheels; w++)
            {
                var g = new List<int> { code[w] };
                for (int tries = 0; g.Count < decoys + 1 && tries < 1000; tries++)
                {
                    int k = (int)Math.Floor(next() * n) % n;
                    if (gap(k, 0) >= 2 && g.All(o => gap(o, k) >= apart)) g.Add(k);
                }
                gates[w] = g.ToArray();
            }
        }

        /// <summary>Which of the station's card places tonight's cards lie in, one for each wheel, each in another room, in
        /// the order of the wheels (card i says the i-th number).</summary>
        public static int[] Cards(string seed, string stationId, string[] rooms, int wheels)
        {
            var next = Seeded.Random(seed, stationId, "cards");
            var order = Shuffle.Of(rooms.Length, next);
            var picked = new List<int>();
            foreach (int i in order)
            {
                if (picked.Count >= wheels) break;
                if (picked.Any(p => rooms[p] == rooms[i])) continue;
                picked.Add(i);
            }
            return picked.ToArray();
        }

        /// <summary>You stepped away: the dial and the wheels caught stay where they are; the handle springs back unless the
        /// bolts are drawn; the door stays as it is.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            if (Now == Step.Dial) Handle = 0;
            Give = 0;
            Jam = -1;
            swinging = false;
            jammed = false;
        }

        /// <summary>held: the part held ("dial", "handle" or null); dragX, dragY: pixels moved right and down this frame.</summary>
        public void Update(double dt, string held, bool holding, double dragX, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            Give = Math.Max(0, Give - dt * 6);
            if (Jam >= 0) { Jam += dt / N("jamSec"); if (Jam >= 1) Jam = -1; }
            switch (Now)
            {
                case Step.Dial:
                    if (holding && held == "dial" && Handle <= 0) Turn(HandsMath.Clamp(dragX * N("degPerPx"), -N("maxDegPerSec") * dt, N("maxDegPerSec") * dt));
                    if (!(holding && held == "handle")) jammed = false;
                    TurnHandle(dt, holding && held == "handle" && !jammed, dragY);
                    break;
                case Step.Door:
                    if (swinging)
                    {
                        Door = Math.Min(1, Door + dt * N("doorSwingPerSec") * (0.4 + Door));
                        if (Door >= 1) { Now = Step.Done; play("doorStop"); }
                        break;
                    }
                    if (holding && held == "handle")
                    {
                        double move = HandsMath.Clamp(dragY * N("doorPerPx"), -N("doorMaxPerSec") * dt, N("doorMaxPerSec") * dt);
                        Door = HandsMath.Clamp(Door + move, 0, 1);
                        if (Door >= N("doorFreeAt")) { swinging = true; play("doorSwing"); }
                    }
                    break;
            }
        }

        void Turn(double deg)
        {
            if (deg == 0) return;
            double from = Angle;
            Angle += deg;
            int dir = deg > 0 ? 1 : -1;
            // Each number the mark passes: a tick, and at a gate of the wheel being set a double click.
            double a = from / StepDeg, b = Angle / StepDeg;
            int first = dir > 0 ? (int)Math.Floor(a) + 1 : (int)Math.Ceiling(a) - 1, last = dir > 0 ? (int)Math.Floor(b) : (int)Math.Ceiling(b);
            for (int k = first; dir > 0 ? k <= last : k >= last; k += dir)
            {
                int num = Mod(k, Numbers);
                Ticks++;
                if (Wheels < Code.Length && dir == Want && Gates[Wheels].Contains(num)) { Contacts++; Give = 1; play("contact", num); }
                else play("tick", num);
            }
            // The turn: going on its way, or turned back past where it got to.
            if (way == 0) { way = dir; peak = Angle; return; }
            if (dir == way) { if (way > 0 ? Angle > peak : Angle < peak) peak = Angle; return; }
            if (Math.Abs(Angle - peak) < N("reverseDeg")) return;
            Ended(way, peak);
            way = dir;
            peak = Angle;
        }

        /// <summary>A turn ended at `at`, turning `dir`: on the wheel's number it is caught; anywhere else they fall loose.</summary>
        void Ended(int dir, double at)
        {
            if (Wheels < Code.Length - 1 && dir == Want && Near(at, Code[Wheels])) { Wheels++; Clunks++; play("clunk", Wheels); return; }
            if (Wheels > 0) { Wheels = 0; Spoils++; play("loose"); }
        }

        void TurnHandle(double dt, bool on, double dragY)
        {
            if (!on) { Handle = Math.Max(0, Handle - dt / N("jamSec") * 2); return; }
            double was = Handle;
            double move = HandsMath.Clamp(dragY * N("handlePerPx"), -N("handleMaxPerSec") * dt, N("handleMaxPerSec") * dt);
            double most = OnCode ? 1 : N("jamAt");
            Handle = HandsMath.Clamp(Handle + move, 0, most);
            if (!OnCode && was < most && Handle >= most)
            {
                // Not on the code: the bolt hits the wheels and jams.
                Jam = 0;
                Jams++;
                jammed = true;
                play("jam");
                Wheels = 0;
                way = 0;
                Handle = most;
                return;
            }
            if (Handle >= 1) { play("bolts"); Now = Step.Door; Door = 0; }
        }
    }
}

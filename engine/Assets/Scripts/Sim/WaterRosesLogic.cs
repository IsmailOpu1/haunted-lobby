using System;
using System.Linq;

namespace Haunted.Sim
{
    /// <summary>
    /// Water the dead roses (T5, GDD 26.18): your hand takes the zinc bucket you fetched from your bag and sets it on the
    /// potting bench under the pump's spout. Hold the button on the pump's lever and work it down and up: the first strokes
    /// only cough, then each stroke down gushes water into the bucket; too quick and the pump loses its prime. Full, the
    /// hand lifts it by its bail and carries it along the bench over the three pots of dead roses: move the mouse along
    /// and up to tip it. Dry soil takes water slowly: pour faster and it pools, and over the rim it is lost. Each pot
    /// soaked, the bucket goes back to your bag. Empty with pots still dry, it goes back under the spout. Its numbers are
    /// config.tasks.hands.waterRoses.
    /// </summary>
    public class WaterRosesLogic
    {
        public enum Step { FromBag, Place, Pump, Lift, Pour, Back, ToBag, Done }

        Play play;
        /// <summary>Where along the bench the spout and each pot are (meters, right of the bench's middle).</summary>
        public readonly double SpoutU;
        public readonly double[] PotU;
        public Step Now { get; private set; }
        /// <summary>The bag trip, the bucket set under the spout or taken back to it, lifted (each 0 to 1).</summary>
        public double Bag, Place, Lift;
        /// <summary>The pump's lever (0 up, 1 down); the pump is primed; strokes given; water in the bucket (0 to 1).</summary>
        public double Lever;
        public bool Primed;
        public int Strokes, Coughs;
        public double Water;
        /// <summary>The bucket in your hand: where along the bench (meters), how far tipped (0 to 1), how fast it pours now.</summary>
        public double U, Tilt, Flow;
        /// <summary>Each pot: how much it has soaked up (0 to soakNeed), the water standing on its soil, times it ran over.</summary>
        public readonly double[] Soak, Pool;
        public int Spills;
        readonly Pace leverPace, uPace, tiltPace;
        bool down;
        double sinceStroke = 99, idle;

        public WaterRosesLogic(Play play, double spoutU, double[] potU)
        {
            this.play = play;
            SpoutU = spoutU;
            PotU = potU;
            Soak = new double[potU.Length];
            Pool = new double[potU.Length];
            leverPace = new Pace(N("leverMaxPerSec"));
            uPace = new Pace(N("uMaxPerSec"));
            tiltPace = new Pace(N("tiltMaxPerSec"));
            U = spoutU;
            Now = Step.FromBag;
        }

        public static double N(string key) { return HandsConfig.N("waterRoses", key); }

        /// <summary>Kept from an earlier go (stepping away keeps it): its sounds now go to the new one.</summary>
        public void Rehear(Play to) { play = to; }

        public bool Done { get { return Now == Step.Done; } }
        public bool Soaked(int i) { return Soak[i] >= N("soakNeed") - 1e-9; }
        public bool AllSoaked { get { return Enumerable.Range(0, Soak.Length).All(Soaked); } }
        /// <summary>Where the bucket is: 0 in the bag (or on its way), 1 under the spout, 2 in your hand over the bench.</summary>
        public int Bucket
        {
            get
            {
                switch (Now)
                {
                    case Step.Place: return Place >= 1 ? 1 : 2;
                    case Step.Pump: return 1;
                    case Step.Lift: return Lift > 0.3 ? 2 : 1;
                    case Step.Pour: return 2;
                    case Step.Back: return Place >= 0.7 ? 1 : 2;
                    case Step.FromBag: return Bag >= 0.5 ? 2 : 0;
                    case Step.ToBag: return Bag < 0.5 ? 2 : 0;
                    default: return 0;
                }
            }
        }
        /// <summary>The pot under the bucket's lip, or -1.</summary>
        public int Over { get { return Array.FindIndex(PotU, p => Math.Abs(p - U) <= N("potR")); } }

        /// <summary>You stepped away: soaked pots stay soaked and the water stays in the bucket, which goes back to your bag;
        /// the pump keeps its prime a while. Standing water soaks in.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            for (int i = 0; i < Soak.Length; i++) { Soak[i] = Math.Min(N("soakNeed"), Soak[i] + Pool[i]); Pool[i] = 0; }
            Bag = Place = Lift = 0;
            Lever = Tilt = Flow = 0;
            down = false;
            U = SpoutU;
            Now = AllSoaked ? Step.ToBag : Step.FromBag;
        }

        /// <summary>holding: the button is down (on the lever, or with the bucket). dragX, dragY: pixels moved right and down.</summary>
        public void Update(double dt, bool holding, double dragX, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            Soaking(dt);
            sinceStroke += dt;
            switch (Now)
            {
                case Step.FromBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Bag = 0; Place = 0; Now = Step.Place; }
                    break;
                case Step.Place:
                    Place = Math.Min(1, Place + dt / N("placeSec"));
                    if (Place >= 1) { play("bucketDown"); Now = Water >= N("fullAt") ? Step.Lift : Step.Pump; Lift = 0; }
                    break;
                case Step.Pump:
                    Pump(dt, holding, dragY);
                    if (Water >= N("fullAt") && Lever < 0.3) { Now = Step.Lift; Lift = 0; Lever = 0; }
                    break;
                case Step.Lift:
                    Lever = Math.Max(0, Lever - dt * 2);
                    Lift = Math.Min(1, Lift + dt / N("liftSec"));
                    if (Lift >= 1) { Now = Step.Pour; play("bucketUp"); }
                    break;
                case Step.Pour:
                    Pour(dt, holding, dragX, dragY);
                    if (AllSoaked && Tilt < 0.2) { Now = Step.ToBag; Bag = 0; Flow = 0; }
                    else if (Water <= 1e-6 && Tilt < 0.2) { Now = Step.Back; Place = 0; Flow = 0; }
                    break;
                case Step.Back:
                    // Carried back along the bench and set under the spout again.
                    U += (SpoutU - U) * Math.Min(1, dt * 4);
                    Place = Math.Min(1, Place + dt / N("placeSec"));
                    if (Place >= 1) { U = SpoutU; play("bucketDown"); Now = Step.Pump; }
                    break;
                case Step.ToBag:
                    Tilt = Math.Max(0, Tilt - dt / N("rightSec"));
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) Now = Step.Done;
                    break;
            }
        }

        void Pump(double dt, bool holding, double dragY)
        {
            idle += dt;
            if (idle > N("loseSec") && Primed) Primed = false;
            if (!holding) { Lever = Math.Max(0, Lever - dt * 1.5); return; }
            double want = dragY * N("leverPerPx");
            double move = Math.Sign(want) * Math.Min(Math.Abs(want), leverPace.Room(dt));
            if (Math.Abs(move) > 0) leverPace.Use(Math.Abs(move));
            double before = Lever;
            Lever = Math.Max(0, Math.Min(1, Lever + move));
            if (Lever > before) idle = 0;
            // Water comes as the lever goes down, once primed.
            if (Primed && Lever > before)
            {
                double gave = (Lever - before) * N("perStroke");
                Water = Math.Min(1, Water + gave);
            }
            if (!down && Lever >= 0.88)
            {
                down = true;
                Strokes++;
                if (sinceStroke < N("minStrokeSec") && Primed) { Primed = false; Coughs = 0; play("losePrime"); }
                else if (!Primed)
                {
                    Coughs++;
                    play("cough");
                    if (Coughs >= N("primeStrokes")) { Primed = true; play("primed"); }
                }
                else play("gush");
                sinceStroke = 0;
            }
            if (down && Lever <= 0.15) { down = false; play("leverUp"); }
        }

        void Pour(double dt, bool holding, double dragX, double dragY)
        {
            if (holding)
            {
                double du = dragX * N("uPerPx");
                du = Math.Sign(du) * Math.Min(Math.Abs(du), uPace.Room(dt));
                uPace.Use(Math.Abs(du));
                double lo = PotU.Min() - N("potR") * 1.5, hi = PotU.Max() + N("potR") * 1.5;
                U = Math.Max(Math.Min(lo, SpoutU), Math.Min(hi, U + du));
                double dt2 = -dragY * N("tiltPerPx");
                dt2 = Math.Sign(dt2) * Math.Min(Math.Abs(dt2), tiltPace.Room(dt));
                tiltPace.Use(Math.Abs(dt2));
                Tilt = Math.Max(0, Math.Min(1, Tilt + dt2));
            }
            else Tilt = Math.Max(0, Tilt - dt / N("rightSec"));
            // The less water, the further it must tip before any comes over the lip.
            double start = 0.15 + 0.55 * (1 - Water);
            double was = Flow;
            Flow = Water > 0 ? N("flowPerSec") * Math.Max(0, Math.Min(1, (Tilt - start) / 0.3)) : 0;
            double out1 = Math.Min(Water, Flow * dt);
            Water -= out1;
            if (Flow > 0 && was <= 0) play("pourStart");
            if (Flow <= 0 && was > 0) play("pourStop");
            if (out1 <= 0) return;
            int k = Over;
            if (k < 0) { return; }
            Pool[k] += out1;
            if (Pool[k] > N("poolMax"))
            {
                Pool[k] = N("poolMax");
                if (spilling <= 0) { Spills++; play("spill"); }
                spilling = 0.6;
            }
        }
        double spilling;

        void Soaking(double dt)
        {
            spilling = Math.Max(0, spilling - dt);
            for (int i = 0; i < Soak.Length; i++)
            {
                if (Pool[i] <= 0) continue;
                bool was = Soaked(i);
                double take = Math.Min(Pool[i], N("soakPerSec") * dt);
                Pool[i] -= take;
                Soak[i] = Math.Min(N("soakNeed"), Soak[i] + take);
                if (!was && Soaked(i)) play("soaked", i);
            }
        }
    }
}

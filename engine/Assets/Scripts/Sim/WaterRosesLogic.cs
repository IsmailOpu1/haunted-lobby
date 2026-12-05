using System;
using System.Linq;

namespace Haunted.Sim
{
    /// <summary>
    /// Water the dead roses (T5, GDD 26.18): your left hand swings up the zinc bucket you fetched (too big for the bag, it
    /// hangs from that hand at your side) and sets it on the potting bench under the pump's spout. Hold the button on the pump's lever and work it down and up: the first strokes
    /// only cough, then each stroke down gushes water into the bucket; too quick and the pump loses its prime. Full, the
    /// hand lifts it by its bail and carries it along the bench over the three pots of dead roses: hold a mouse button and
    /// move the mouse along. Hold the right button and the bucket tips to a steady, gentle pour (as far as the water left
    /// needs); let go and it is righted. Dry soil drinks it in; soaked, it drinks no more, and what is still poured stands
    /// on it and then runs over the rim, lost (the ghost hears it). Each pot soaked, the bucket comes back down to your side. Empty with pots still dry, it goes back under the spout. Its numbers are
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
        /// <summary>The bucket swung up from your side (or back down to it), set under the spout or taken back to it, lifted (each 0 to 1).</summary>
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
        readonly Pace leverPace, uPace;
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
            U = spoutU;
            Now = Step.FromBag;
        }

        public static double N(string key) { return HandsConfig.N("waterRoses", key); }

        /// <summary>Kept from an earlier go (stepping away keeps it): its sounds now go to the new one.</summary>
        public void Rehear(Play to) { play = to; }

        public bool Done { get { return Now == Step.Done; } }
        public bool Soaked(int i) { return Soak[i] >= N("soakNeed") - 1e-9; }
        public bool AllSoaked { get { return Enumerable.Range(0, Soak.Length).All(Soaked); } }
        /// <summary>Where the bucket is: 1 under the spout, 2 in your hand (it never leaves it but there).</summary>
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
                    default: return 2;
                }
            }
        }
        /// <summary>The pot under the bucket's lip, or -1.</summary>
        public int Over { get { return Array.FindIndex(PotU, p => Math.Abs(p - U) <= N("potR")); } }

        /// <summary>You stepped away: soaked pots stay soaked and the water stays in the bucket, which you take with you;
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

        /// <summary>holding: the button is down (on the lever, or with the bucket); tipping: the right button is down (pour).
        /// dragX, dragY: pixels moved right and down.</summary>
        public void Update(double dt, bool holding, bool tipping, double dragX, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            Soaking(dt);
            sinceStroke += dt;
            switch (Now)
            {
                case Step.FromBag:
                    Bag = Math.Min(1, Bag + dt / N("sideSec"));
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
                    Pour(dt, holding, tipping, dragX);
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
                    Bag = Math.Min(1, Bag + dt / N("sideSec"));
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

        /// <summary>How far the bucket must tip before any water comes over its lip: the less in it, the further.</summary>
        public double LipTilt { get { return 0.15 + 0.55 * (1 - Water); } }
        /// <summary>The tip that pours pourPerSec now.</summary>
        public double PourTilt { get { return Math.Min(1, LipTilt + 0.3 * N("pourPerSec") / N("flowPerSec")); } }

        void Pour(double dt, bool holding, bool tipping, double dragX)
        {
            if (holding || tipping)
            {
                double du = dragX * N("uPerPx");
                du = Math.Sign(du) * Math.Min(Math.Abs(du), uPace.Room(dt));
                uPace.Use(Math.Abs(du));
                double lo = PotU.Min() - N("potR") * 1.5, hi = PotU.Max() + N("potR") * 1.5;
                U = Math.Max(Math.Min(lo, SpoutU), Math.Min(hi, U + du));
            }
            // The right button held, the wrist rolls the bucket over to a steady, gentle pour, and on as the water goes down.
            if (tipping) Tilt += Math.Sign(PourTilt - Tilt) * Math.Min(Math.Abs(PourTilt - Tilt), N("tiltMaxPerSec") * dt);
            else Tilt = Math.Max(0, Tilt - dt / N("rightSec"));
            double start = LipTilt;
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
                // Soaked soil drinks no more: what is poured on it stands, and then runs over.
                if (Pool[i] <= 0 || Soaked(i)) continue;
                bool was = Soaked(i);
                double take = Math.Min(Pool[i], N("soakPerSec") * dt);
                Pool[i] -= take;
                Soak[i] = Math.Min(N("soakNeed"), Soak[i] + take);
                if (!was && Soaked(i)) play("soaked", i);
            }
        }
    }
}

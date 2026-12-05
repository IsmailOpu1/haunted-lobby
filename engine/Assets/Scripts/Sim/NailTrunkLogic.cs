using System;
using System.Linq;

namespace Haunted.Sim
{
    /// <summary>
    /// Hold the trunk shut (T13, GDD 26.18): something inside the old trunk keeps heaving its lid up. Your hand takes the
    /// nails from your bag and sets one in each mark along the lid's front edge, then takes the hammer. Hold the button to
    /// lean your weight on the lid (it shuts flush); raise the hammer by moving the mouse up and bring it down with a quick
    /// move down: each blow drives the nail a third of the way. A scratch inside warns of each heave. Struck while the lid
    /// heaves, the hammer glances off and bends the nail: the claw pulls it and a new one is set. Caught not leaning, the
    /// lid bursts up and knocks the nail being driven back out by a blow. All nails home, it gives one last thump and goes
    /// quiet; the hammer goes back to your bag. Its numbers are config.tasks.hands.nailTrunk.
    /// </summary>
    public class NailTrunkLogic
    {
        public enum Step { FromBag, Set, ToHammer, Nail, Pull, Quiet, ToBag, Done }

        Play play;
        readonly Random dice;
        public Step Now { get; private set; }
        /// <summary>Each nail: set in its mark, how far it is driven (0 to 1, in blows), bent by a glancing blow.</summary>
        public readonly bool[] Set, Bent;
        public readonly double[] Driven;
        /// <summary>The bag trip (0 to 1), how far the nail being set is (0 to 1), how far the bent nail is pulled.</summary>
        public double Bag, Setting, Pulling;
        public int SetAt = -1, PullAt = -1;
        /// <summary>How much of your weight is on the lid (0 to 1); how far the hammer is raised (0 to 1); a blow coming
        /// down (0 to 1, -1: none).</summary>
        public double Press, Raise, Blow = -1;
        /// <summary>The scratch before a heave (seconds left of it), the heave itself (0 to 1 through it), the lid burst open
        /// (0 to 1 through it), the last thump at the end (0 to 1).</summary>
        public double Warn, Heave = -1, Burst = -1, Quiet;
        /// <summary>Counts, for friends and the sounds: blows struck, heaves, bursts, nails bent.</summary>
        public int Blows, Heaves, Bursts, Bends;
        /// <summary>The twist of nails has been laid on the lid (it stays there).</summary>
        public bool PaperOut;
        double nextHeave;
        bool heaveBent;
        /// <summary>Seconds until the next heave (the robot and the checks listen for it as a player does).</summary>
        public double NextHeaveIn { get { return Heave >= 0 ? 0 : nextHeave; } }

        public NailTrunkLogic(Play play, int nails, int seed)
        {
            this.play = play;
            dice = new Random(seed);
            Set = new bool[nails];
            Bent = new bool[nails];
            Driven = new double[nails];
            Now = Step.FromBag;
            NextHeave();
        }

        public static double N(string key) { return HandsConfig.N("nailTrunk", key); }

        /// <summary>Who hears it now (taken up again after stepping away).</summary>
        public void Rehear(Play to) { play = to; }

        public bool Done { get { return Now == Step.Done; } }
        public bool AllHome { get { return Driven.All(d => d >= 1); } }
        /// <summary>The nail being driven: the first not home.</summary>
        public int Current { get { return Array.FindIndex(Driven, d => d < 1); } }
        /// <summary>The hammer is in your hand (else the nails, or nothing).</summary>
        public bool Hammer
        {
            get
            {
                switch (Now)
                {
                    case Step.Nail: case Step.Pull: case Step.Quiet: return true;
                    case Step.ToHammer: return Bag >= 0.5;
                    case Step.ToBag: return Bag < 0.5;
                    case Step.FromBag: return Bag < 0.5 && hammerOut;
                    default: return false;
                }
            }
        }
        bool hammerOut;

        /// <summary>How far the lid stands up off the trunk now (meters): pushed up from inside unless leant on, more as it
        /// heaves, flung up when it bursts, and once more at the last thump.</summary>
        public double LidM
        {
            get
            {
                if (Now == Step.Quiet) return N("heaveM") * Math.Max(0, Math.Sin(Math.PI * Math.Min(1, Quiet * 3)));
                if (AllHome) return 0;
                double ajar = N("ajarM") * (1 - Press);
                if (Heave >= 0) ajar += N("heaveM") * Math.Sin(Math.PI * Heave) * (1 - 0.8 * Press);
                if (Burst >= 0) ajar += N("burstM") * Math.Sin(Math.PI * Math.Min(1, Burst * 1.4));
                return ajar;
            }
        }

        void NextHeave()
        {
            nextHeave = N("heaveMinSec") + dice.NextDouble() * (N("heaveMaxSec") - N("heaveMinSec"));
        }

        /// <summary>You stepped away: what is set and driven stays; a bent nail is pulled; the hammer or the nails go back to the bag.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            for (int i = 0; i < Bent.Length; i++) if (Bent[i]) { Bent[i] = false; Set[i] = false; Driven[i] = 0; }
            Bag = Setting = Pulling = 0;
            SetAt = PullAt = -1;
            Press = Raise = 0;
            Blow = Heave = Burst = -1;
            Warn = Quiet = 0;
            hammerOut = false;
            Now = AllHome ? Step.ToHammer : Set.All(s => s) ? Step.ToHammer : Step.FromBag;
            NextHeave();
        }

        /// <summary>holding: the button is down (your weight on the lid). dragY: pixels moved down this frame (up is negative).</summary>
        public void Update(double dt, bool holding, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            switch (Now)
            {
                case Step.FromBag:
                    // To the bag for the nails (and the hammer into it, if it was out).
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Bag = 0; hammerOut = false; Now = Step.Set; if (!PaperOut) play("nails"); PaperOut = true; }
                    break;
                case Step.Set:
                    if (SetAt < 0) SetAt = Array.FindIndex(Set, s => !s);
                    if (SetAt < 0) { Now = Step.ToHammer; Bag = 0; break; }
                    Setting = Math.Min(1, Setting + dt / N("setSec"));
                    if (Setting >= 1) { Set[SetAt] = true; play("setNail", SetAt); SetAt = -1; Setting = 0; }
                    break;
                case Step.ToHammer:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Bag = 0; hammerOut = true; Raise = 0; Now = AllHome ? Step.Quiet : Step.Nail; play(AllHome ? "lastThump" : "hammerOut"); }
                    break;
                case Step.Nail:
                    Lean(dt, holding);
                    Inside(dt);
                    if (Now != Step.Nail) break;
                    Swing(dt, holding, dragY);
                    if (Now == Step.Nail && AllHome && Blow < 0) { Now = Step.Quiet; Quiet = 0; play("lastThump"); }
                    break;
                case Step.Pull:
                    Lean(dt, holding);
                    Pulling = Math.Min(1, Pulling + dt / N("pullSec"));
                    if (Pulling >= 1)
                    {
                        play("pulled");
                        Bent[PullAt] = false;
                        Set[PullAt] = false;
                        Driven[PullAt] = 0;
                        Pulling = 0;
                        PullAt = -1;
                        Bag = 0;
                        Now = Step.FromBag;
                    }
                    break;
                case Step.Quiet:
                    Press = Math.Max(0, Press - dt / N("liftSec"));
                    Quiet = Math.Min(1, Quiet + dt / N("quietSec"));
                    if (Quiet >= 1) { Now = Step.ToBag; Bag = 0; }
                    break;
                case Step.ToBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { hammerOut = false; Now = Step.Done; }
                    break;
            }
        }

        void Lean(double dt, bool holding)
        {
            Press = holding ? Math.Min(1, Press + dt / N("pressSec")) : Math.Max(0, Press - dt / N("liftSec"));
        }

        /// <summary>The thing inside: a scratch, then a heave. Leant on, the lid only shudders; not, it bursts up.</summary>
        void Inside(double dt)
        {
            if (Burst >= 0) { Burst += dt / N("burstSec"); if (Burst >= 1) Burst = -1; }
            if (Heave >= 0)
            {
                Heave += dt / N("heaveSec");
                if (Heave >= 1) { Heave = -1; heaveBent = false; NextHeave(); }
                return;
            }
            nextHeave -= dt;
            if (Warn <= 0 && nextHeave <= N("warnSec") && nextHeave > 0) { Warn = nextHeave; play("scratch"); }
            if (Warn > 0) Warn = Math.Max(0, Warn - dt);
            if (nextHeave > 0) return;
            Heave = 0;
            Warn = 0;
            Heaves++;
            if (Press >= N("pressedMin")) { play("heave"); return; }
            // Not held down: it bursts up, and the nail under way is knocked back out a blow.
            Burst = 0;
            Bursts++;
            play("burst");
            int k = Current;
            if (k >= 0 && Set[k] && !Bent[k] && Driven[k] > 0) Driven[k] = Math.Max(0, Driven[k] - 1 / N("blows"));
            Raise = 0;
            Blow = -1;
        }

        void Swing(double dt, bool holding, double dragY)
        {
            int k = Current;
            if (Blow >= 0)
            {
                Blow += dt / N("blowSec");
                if (Blow < 1) return;
                Blow = -1;
                Raise = 0;
                Land(k);
                return;
            }
            if (!holding || k < 0) { Raise = Math.Max(0, Raise - dt / N("lowerSec")); return; }
            // Up raises the hammer (at most so fast); a quick move down from high enough brings it down.
            double up = Math.Min(-dragY * N("raisePerPx"), N("raisePerSec") * dt);
            if (up > 0) Raise = Math.Min(1, Raise + up);
            else if (dragY > 0 && dragY / dt >= N("flickPxPerSec") && Raise >= N("raiseMin")) { Blow = 0; Blows++; play("swing"); }
            else if (dragY > 0) Raise = Math.Max(0, Raise - dragY * N("raisePerPx"));
        }

        void Land(int k)
        {
            if (k < 0) return;
            if (Heave >= 0 && !heaveBent)
            {
                // Struck as the lid jumped: it glances off and the nail folds over.
                heaveBent = true;
                Bent[k] = true;
                Bends++;
                play("bend");
                Now = Step.Pull;
                PullAt = k;
                Pulling = 0;
                return;
            }
            if (Press < N("pressedMin")) { play("bounce"); return; }
            Driven[k] = Math.Min(1, Driven[k] + 1 / N("blows") + 1e-9);
            play(Driven[k] >= 1 ? "home" : "blow", (int)Math.Round(Driven[k] * N("blows")));
        }
    }
}

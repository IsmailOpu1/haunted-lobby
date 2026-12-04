using System;

namespace Haunted.Sim
{
    /// <summary>
    /// The new clock (GDD 26.18): it has run down and stopped. Open the hood's door, fit the key you fetched and wind it
    /// (one way only, half a turn at most before the fingers take it again), take the key out, then push the minute
    /// hand round to the time in the guest book (ClockLogic, the old clock's rules) and shut the door. The key is out
    /// before the hands move, so the minute hand never passes through it. Its numbers are config.tasks.hands.windClock.
    /// </summary>
    public class WindClockLogic
    {
        public enum Step { Open, FromBag, Fit, Wind, Unfit, ToBag, Set, Shut, Done }

        readonly Play play;
        public readonly ClockLogic Clock;
        public Step Now { get; private set; }
        /// <summary>How far the door is open (0 shut, 1 open) and how far the key is in its hole (0 out, 1 in).</summary>
        public double Door, In;
        /// <summary>How far the key is wound (degrees) and how far the fingers have twisted it since they took it.</summary>
        public double Wound, Twist;
        /// <summary>Seconds left of the fingers letting go and taking it again; how far the hand is on its way to or from the bag (0 to 1).</summary>
        public double Regrip, Bag;
        readonly Pace pace;

        public WindClockLogic(Play play, int target)
        {
            this.play = play;
            Clock = new ClockLogic(play, target);
            Clock.Minutes = Stopped(target);
            pace = new Pace(N("maxKeyDegPerSec"));
            Now = Step.Open;
        }

        static double N(string key) { return HandsConfig.N("windClock", key); }

        /// <summary>
        /// Where it stopped: half a day from the time in the book, as the old clock, but no hand over the key's hole:
        /// a little later instead.
        /// </summary>
        public static double Stopped(int target)
        {
            double minutes = (target + 360) % 720;
            for (int i = 0; i < 24 && InTheWay(minutes); i++) minutes = (minutes + N("stopShiftMin")) % 720;
            return minutes;
        }

        /// <summary>A hand at this time lies over the winding hole at three o'clock, in the key's way.</summary>
        public static bool InTheWay(double minutes)
        {
            Func<double, bool> near = deg => Math.Abs(((deg - 90) % 360 + 540) % 360 - 180) < N("keyClearDeg");
            return near(minutes % 60 * 6) || near(minutes / 720 * 360);
        }

        /// <summary>How far round it is wound at most (degrees).</summary>
        public static double Full { get { return N("turns") * 360; } }
        public bool IsWound { get { return Wound >= Full - 1e-9; } }
        public bool Done { get { return Now == Step.Done; } }
        /// <summary>The key's turn, degrees clockwise.</summary>
        public double KeyDeg { get { return Wound % 360; } }
        /// <summary>The fingers are on the key (not letting go to take it again).</summary>
        public bool Gripping { get { return Now == Step.Wind && Regrip <= 0 || Now == Step.Fit || Now == Step.Unfit; } }
        /// <summary>The finger is on the minute hand.</summary>
        public bool Setting { get { return Now == Step.Set; } }
        /// <summary>The key is in the hand or the hole, not in the bag.</summary>
        public bool KeyOut { get { return Now == Step.FromBag && Bag > 0.5 || Now == Step.Fit || Now == Step.Wind || Now == Step.Unfit || Now == Step.ToBag && Bag < 0.5; } }

        /// <summary>You stepped away: the door, the winding and the hands stay as they are, the key goes back to the bag.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            In = 0;
            Regrip = Bag = 0;
            // A twist half done is taken on from there; one done is taken again.
            if (Twist >= N("twistDeg") - 1e-9) Twist = 0;
            if (Clock.Done) Now = Door > 0 ? Step.Shut : Step.Done;
            else if (Door < 1) Now = Step.Open;
            else Now = IsWound ? Step.Set : Step.FromBag;
        }

        /// <summary>held: the button is down. dragX: pixels moved right (clockwise) while it is.</summary>
        public void Update(double dt, bool held, double dragX)
        {
            if (dt <= 0 || Now == Step.Done) return;
            switch (Now)
            {
                case Step.Open:
                    if (Door <= 0) play("door");
                    Door = Math.Min(1, Door + dt / N("doorSec"));
                    if (Door >= 1) Now = IsWound ? Step.Set : Step.FromBag;
                    break;
                case Step.FromBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Now = Step.Fit; Bag = 0; }
                    break;
                case Step.Fit:
                    In = Math.Min(1, In + dt / N("fitSec"));
                    if (In >= 1) { Now = Step.Wind; play("keyIn"); }
                    break;
                case Step.Wind:
                    Wind(dt, held, dragX);
                    break;
                case Step.Unfit:
                    In = Math.Max(0, In - dt / N("fitSec"));
                    if (In <= 0) Now = Step.ToBag;
                    break;
                case Step.ToBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Now = Step.Set; Bag = 0; }
                    break;
                case Step.Set:
                    Clock.Update(dt, held, dragX);
                    if (Clock.Done) Now = Step.Shut;
                    break;
                case Step.Shut:
                    if (Door >= 1) play("door");
                    Door = Math.Max(0, Door - dt / N("shutSec"));
                    if (Door <= 0) { Now = Step.Done; play("shut"); }
                    break;
            }
        }

        void Wind(double dt, bool held, double dragX)
        {
            if (Regrip > 0)
            {
                Regrip -= dt;
                if (Regrip <= 0) { Regrip = 0; Twist = 0; }
                return;
            }
            // Only on, never back: a ratchet holds it.
            double turn = held ? pace.Take(dt, Math.Max(0, dragX) * N("keyDegPerPx")) : 0;
            turn = Math.Min(turn, Math.Min(N("twistDeg") - Twist, Full - Wound));
            if (turn <= 0) return;
            // A click every twelfth of a turn, as the ratchet's teeth go by.
            const double click = 30;
            if (Math.Floor((Wound + turn) / click) != Math.Floor(Wound / click)) play("ratchet");
            Wound += turn;
            Twist += turn;
            if (IsWound) { Wound = Full; Now = Step.Unfit; play("wound"); }
            else if (Twist >= N("twistDeg") - 1e-9) Regrip = N("regripSec");
        }
    }
}

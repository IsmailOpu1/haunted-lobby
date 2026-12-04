using System;
using System.Linq;

namespace Haunted.Sim
{
    /// <summary>
    /// The new switchboard (GDD 26.18): the board's jacks carry only numbers, and the operator's notes you fetched say
    /// which number each cable goes to. Your hand takes the notes from your bag and clips them to the board; then you
    /// take each plug up out of the desk on its cord, carry it to its jack and hold it there while the hand pushes it
    /// home. A wrong jack sparks and the cord pulls the plug back down into the desk; so does letting go before it is
    /// home. With all four home the calls go through; when their lamps go dark the hand pulls the cords out and they
    /// drop back into the desk, and the notes go back to your bag. Its numbers are config.tasks.hands.plugBoard.
    /// </summary>
    public class PlugBoardLogic
    {
        public enum Step { FromBag, Clip, Plug, Calls, Clear, ToBag, Done }

        readonly Play play;
        readonly FacePoint[] holes, jacks;
        /// <summary>The jack each cable belongs in (the notes say so).</summary>
        public readonly int[] Want;
        public Step Now { get; private set; }
        /// <summary>How far the notes are on their way from the bag to the board or back (0 to 1); how far they are clipped on.</summary>
        public double Bag, Clipped;
        /// <summary>Each cable is home in its own jack.</summary>
        public readonly bool[] Home;
        /// <summary>Seconds left of each plug falling back into the desk on its cord.</summary>
        public readonly double[] Back;
        /// <summary>The plug in your hand, or -1; where it is on the board's face; how far it has come up out of the desk
        /// (0 to 1); how far it has been pushed into the jack it is at (0 to 1).</summary>
        public int Held = -1;
        public readonly FacePoint At = new FacePoint(0, 0);
        public double Lift, Push;
        /// <summary>The jack the plug in your hand is at, or -1.</summary>
        public int AtJack = -1;
        /// <summary>Counts every spark, and the jack the last one was at.</summary>
        public int Sparks, SparkJack = -1;
        /// <summary>How long the calls have gone on; the cord being pulled out at the end and how far (0 to 1).</summary>
        public double Calls, Pull;
        public int Pulling = -1;
        readonly Pace pace;
        bool waitForRelease;

        /// <summary>holes: where each plug rests in the desk, as a point on the board's face below its bottom edge (the way
        /// up out of the desk starts there). jacks: each jack's middle. want: the jack each cable goes to.</summary>
        public PlugBoardLogic(Play play, FacePoint[] holes, FacePoint[] jacks, int[] want)
        {
            this.play = play;
            this.holes = holes;
            this.jacks = jacks;
            Want = want;
            Home = new bool[holes.Length];
            Back = new double[holes.Length];
            pace = new Pace(N("maxMPerSec"));
            Now = Step.FromBag;
        }

        public static double N(string key) { return HandsConfig.N("plugBoard", key); }

        /// <summary>The board's layout on its face (u right, v up from the board's middle, in meters): two rows of jacks, 1 to
        /// 4 above and 5 to 8 below, JackGapM apart; the plugs' holes in the desk below, HoleGapM apart, met on the face at HoleV.</summary>
        public const double JackGapM = 0.15, TopRowV = 0.19, LowRowV = 0.01, HoleGapM = 0.17, HoleV = -0.36;
        public static FacePoint[] Jacks(int count)
        {
            int perRow = (count + 1) / 2;
            return Enumerable.Range(0, count).Select(j => new FacePoint((j % perRow - (perRow - 1) / 2.0) * JackGapM, j < perRow ? TopRowV : LowRowV)).ToArray();
        }
        public static FacePoint[] Holes(int count)
        {
            return Enumerable.Range(0, count).Select(i => new FacePoint((i - (count - 1) / 2.0) * HoleGapM, HoleV)).ToArray();
        }

        /// <summary>
        /// Which jack each cable goes to, the same on every screen in a match (the match's seed and the station, as the
        /// clock's time): each cable a different jack, and never all of them in the order of their holes.
        /// </summary>
        public static int[] Lines(string seed, string stationId, int cables, int jacks)
        {
            uint h = 0x811c9dc5;
            foreach (char ch in seed + "/" + stationId + "/lines") h = unchecked((h ^ ch) * 0x01000193u);
            if (h == 0) h = 1;
            Func<double> next = () =>
            {
                h ^= h << 13;
                h ^= h >> 17;
                h ^= h << 5;
                return (h % 1000003) / 1000003.0;
            };
            for (int tries = 0; ; tries++)
            {
                var order = Shuffle.Of(jacks, next).Take(cables).ToArray();
                // All in a row would be no puzzle: at least one cable crosses another's way.
                bool straight = true;
                for (int i = 1; i < cables; i++) if (order[i] < order[i - 1]) straight = false;
                if (!straight || tries > 20) return order;
            }
        }

        public bool Done { get { return Now == Step.Done; } }
        public bool AllHome { get { return Home.All(x => x); } }
        /// <summary>The notes are on the board (readable).</summary>
        public bool NotesUp { get { return Now == Step.Clip && Clipped > 0 || Now == Step.Plug || Now == Step.Calls || Now == Step.Clear || Now == Step.ToBag && Bag < 0.5; } }
        /// <summary>A plug may be taken: it lies in the desk, not on its way back down.</summary>
        public bool CanTake(int i) { return Now == Step.Plug && i >= 0 && i < Home.Length && !Home[i] && Back[i] <= 0; }

        /// <summary>You stepped away: the plugs that are home stay; one in your hand drops back; the notes go back to the bag.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            if (Held >= 0) Drop(Held);
            Held = -1;
            Push = Lift = 0;
            AtJack = -1;
            Bag = Clipped = 0;
            Calls = Pull = 0;
            // A cord being pulled out at the end goes on out; the rest stay home and the calls go through again.
            if (Now == Step.Clear) for (int i = 0; i < Home.Length; i++) Home[i] = true;
            if (Now == Step.ToBag) for (int i = 0; i < Home.Length; i++) Home[i] = true;
            Pulling = -1;
            waitForRelease = false;
            for (int i = 0; i < Back.Length; i++) Back[i] = 0;
            Now = Step.FromBag;
        }

        /// <summary>heldIn: the plug the button took hold of, or -1. dragX/dragY: pixels moved right and down while holding it.</summary>
        public void Update(double dt, int heldIn, double dragX, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            for (int i = 0; i < Back.Length; i++) Back[i] = Math.Max(0, Back[i] - dt);
            switch (Now)
            {
                case Step.FromBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Now = Step.Clip; Bag = 0; }
                    break;
                case Step.Clip:
                    Clipped = Math.Min(1, Clipped + dt / N("clipSec"));
                    if (Clipped >= 1) { play("clip"); Now = AllHome ? Step.Calls : Step.Plug; }
                    break;
                case Step.Plug:
                    Work(dt, heldIn, dragX, dragY);
                    if (AllHome && Held < 0) { Now = Step.Calls; Calls = 0; play("ring"); }
                    break;
                case Step.Calls:
                    Calls += dt;
                    if (Calls >= N("callSec")) { Now = Step.Clear; Pulling = 0; Pull = 0; }
                    break;
                case Step.Clear:
                    Pull = Math.Min(1, Pull + dt / N("pullSec"));
                    if (Pull >= 1)
                    {
                        Home[Pulling] = false;
                        Back[Pulling] = N("dropSec");
                        play("unplug");
                        Pulling++;
                        Pull = 0;
                        if (Pulling >= Home.Length) { Pulling = -1; Now = Step.ToBag; Bag = 0; }
                    }
                    break;
                case Step.ToBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) Now = Step.Done;
                    break;
            }
        }

        void Work(double dt, int heldIn, double dragX, double dragY)
        {
            if (heldIn == -1) waitForRelease = false;
            int want = waitForRelease || heldIn != Held && !CanTake(heldIn) ? -1 : heldIn;
            if (want != Held)
            {
                // Let go before it was home: the cord's weight pulls it back into the desk.
                if (Held >= 0) Drop(Held);
                Held = want;
                Push = Lift = 0;
                AtJack = -1;
                if (Held >= 0) { At.Set(holes[Held]); play("lift"); }
            }
            if (Held < 0) return;
            Lift = Math.Min(1, Lift + dt / N("liftSec"));
            if (AtJack < 0)
            {
                pace.Use(FacePoint.Drag(At, dragX, dragY, N("mPerPx"), pace.Room(dt)));
                // The plug stays on the board's face, between the desk and the top row.
                At.V = Math.Max(holes[Held].V, Math.Min(N("topV"), At.V));
                At.U = Math.Max(-N("halfU"), Math.Min(N("halfU"), At.U));
                int near = Array.FindIndex(jacks, j => FacePoint.Distance(j, At) < N("snapM"));
                if (near < 0) return;
                bool taken = false;
                for (int k = 0; k < Home.Length; k++) if (Home[k] && Want[k] == near) taken = true;
                if (near != Want[Held] || taken)
                {
                    Sparks++;
                    SparkJack = near;
                    play("spark");
                    Drop(Held);
                    Held = -1;
                    Push = Lift = 0;
                    waitForRelease = true;
                    return;
                }
                AtJack = near;
                At.Set(jacks[near]);
                play("touch");
            }
            // At its own jack the hand pushes it home while you hold on; a hard pull away takes it out again.
            double away = Math.Sqrt(dragX * dragX + dragY * dragY) * N("mPerPx");
            if (away > N("pullAwayM")) { AtJack = -1; Push = 0; return; }
            Push = Math.Min(1, Push + dt / N("seatSec"));
            if (Push >= 1)
            {
                Home[Held] = true;
                play("plugIn");
                Held = -1;
                Push = Lift = 0;
                AtJack = -1;
                waitForRelease = true;
            }
        }

        void Drop(int i)
        {
            Back[i] = N("dropSec");
            play("drop");
        }
    }
}

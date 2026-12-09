using System;

namespace Haunted.Sim
{
    /// <summary>
    /// The guest who isn't there (N7, GDD 26.18): in Guest Room 3 your hand takes the camera from your bag and raises it to
    /// your eye. Only through the lens a guest stands in the room, at one of its spots. Turn until it is in the middle of
    /// the frame, near enough, and hold still: the lens comes into focus on it. Click: the flash. Focused, the photograph
    /// is taken and the guest is gone, to stand somewhere else; not, it is wasted, and the flash is a noise the ghost
    /// hears. Before the last photograph it stands behind you, and once framed it may come at you. After the last, the
    /// camera goes back to the bag. The task's plates are its own: none of your shots is spent. Its numbers are
    /// config.tasks.hands.guest. Where the guest is and how far off the frame it is are the view's to measure.
    /// </summary>
    public class GuestLogic
    {
        public enum Step { Raise, Look, Gone, Lower, Done }

        Play play;
        readonly Random dice;
        readonly int spots;
        public Step Now { get; private set; }
        /// <summary>The camera at the eye (0 to 1); photographs taken; clicks of the shutter; the lens focused (0 to 1).</summary>
        public double Lens, Focus;
        public int Shots, Flashes;
        /// <summary>The flash under way (0 to 1, -1: none); the guest away between spots (0 to 1).</summary>
        public double Flash = -1, Away;
        /// <summary>Where the guest stands: a spot of the room's, or -1 behind you (before the last photograph).</summary>
        public int Spot;
        /// <summary>It comes at you (0 to 1, -1: not); it will when framed; you started back (a count); it has been seen behind you.</summary>
        public double Lunge = -1;
        public bool WillLunge, SeenBehind;
        public int Start;

        public GuestLogic(Play play, int spots, int seed)
        {
            this.play = play;
            this.spots = Math.Max(1, spots);
            dice = new Random(seed);
            Spot = dice.Next(this.spots);
            Now = Step.Raise;
        }

        public static double N(string key) { return HandsConfig.N("guest", key); }
        public static int ShotsNeeded { get { return (int)N("shots"); } }

        public void Rehear(Play to) { play = to; }
        public bool Done { get { return Now == Step.Done; } }
        /// <summary>The guest is there to be seen (through the lens).</summary>
        public bool There { get { return (Now == Step.Look || Now == Step.Raise) && Flash < 0; } }
        /// <summary>The last photograph: it stands behind you.</summary>
        public bool Last { get { return Shots == ShotsNeeded - 1; } }

        /// <summary>You stepped away: the camera goes back to the bag; the photographs taken and where it stands are kept.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            Lens = 0;
            Focus = 0;
            Flash = -1;
            Lunge = -1;
            if (Now == Step.Gone || Now == Step.Lower) { Away = 0; NextSpot(); }
            Now = Shots >= ShotsNeeded ? Step.Lower : Step.Raise;
            if (Now == Step.Lower) Lens = 1;
        }

        void NextSpot()
        {
            if (Last) { Spot = -1; WillLunge = dice.NextDouble() < N("lungeChance"); SeenBehind = false; return; }
            int was = Spot;
            Spot = spots > 1 ? (was + 1 + dice.Next(spots - 1)) % spots : 0;
        }

        /// <summary>
        /// click: the button went down this frame. offDeg: how far the guest is from the middle of the frame (degrees);
        /// distM: how far it is; turnRadPerSec: how fast the view turns.
        /// </summary>
        public void Update(double dt, bool click, double offDeg, double distM, double turnRadPerSec)
        {
            if (dt <= 0 || Now == Step.Done) return;
            if (Flash >= 0) { Flash += dt / N("flashSec"); if (Flash >= 1) Flash = -1; }
            if (Lunge >= 0 && Lunge < 1) Lunge = Math.Min(1, Lunge + dt / N("lungeSec"));
            switch (Now)
            {
                case Step.Raise:
                    Lens = Math.Min(1, Lens + dt / N("raiseSec"));
                    if (Lens >= 1) Now = Step.Look;
                    break;
                case Step.Look:
                {
                    bool framed = offDeg <= N("frameDeg") && distM <= N("nearM");
                    bool steady = turnRadPerSec <= N("steadyRadPerSec");
                    // Behind you: the first sight of it is a sting; framed, it may come at you.
                    if (Spot < 0 && !SeenBehind && offDeg <= 35) { SeenBehind = true; play("behind"); }
                    if (Spot < 0 && WillLunge && Lunge < 0 && offDeg <= N("frameDeg") * 2) { Lunge = 0; Start++; play("lunge"); }
                    bool wasFocused = Focus >= 1;
                    Focus = framed && steady ? Math.Min(1, Focus + dt / N("focusSec")) : Math.Max(0, Focus - dt / N("unfocusSec"));
                    if (!wasFocused && Focus >= 1) play("focused");
                    if (!click) break;
                    Flashes++;
                    Flash = 0;
                    play("shutter");
                    if (Focus >= 1 && framed)
                    {
                        Shots++;
                        Focus = 0;
                        Lunge = -1;
                        play(Shots >= ShotsNeeded ? "lastTaken" : "taken", Shots);
                        if (Shots >= ShotsNeeded) Now = Step.Lower;
                        else { Now = Step.Gone; Away = 0; }
                    }
                    else play("wasted");
                    break;
                }
                case Step.Gone:
                    Away = Math.Min(1, Away + dt / N("goneSec"));
                    if (Away >= 1) { NextSpot(); Now = Step.Look; play("there"); }
                    break;
                case Step.Lower:
                    if (Flash >= 0) break;
                    Lens = Math.Max(0, Lens - dt / N("lowerSec"));
                    if (Lens <= 0) Now = Step.Done;
                    break;
            }
        }
    }
}

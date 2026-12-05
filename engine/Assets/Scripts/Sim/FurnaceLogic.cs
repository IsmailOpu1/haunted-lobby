using System;

namespace Haunted.Sim
{
    /// <summary>
    /// Feed the furnace, then the valve (T14, GDD 26.18): one scuttle of coal or two (the server rolls how many) are
    /// fetched and stand by the laundry's boiler once brought. Hold the button on the firebox door's bar and move the mouse right to swing it open (its hinge
    /// is on the right; past doorFreeAt it swings on by itself; on the banked fire it may blow back at you). Your hand takes a scuttle by its bail to the mouth: move the mouse up to tip it, and
    /// the coal slides in; tip it too fast and the fire chokes (smoke, and the fire sinks). Emptied, it is set down. With
    /// one only brought of two, the door is left open: fetch the other. All burnt, shut the door; the pressure climbs with the
    /// fire. Turn the valve wheel, hand over hand, until the needle sits in the safe band for a while: done. Its numbers
    /// are config.tasks.hands.furnace.
    /// </summary>
    public class FurnaceLogic
    {
        public enum Step { Open, Take, Feed, Down, More, Shut, Valve, Done }

        Play play;
        readonly Random dice;
        public Step Now { get; private set; }
        /// <summary>Scuttles brought (they stand by the furnace) and burnt.</summary>
        public int Brought, Fed;
        /// <summary>The door (0 shut, 1 open); a blow-back (0 to 1 through it, -1: none) and how many.</summary>
        public double Door, Blowback = -1;
        public int Blowbacks;
        /// <summary>The scuttle in hand: taken up to the mouth (0 to 1), tipped (0 to 1), coal left in it (1 full), set down (0 to 1).</summary>
        public double Take, Tilt, Coal = 1, Down;
        /// <summary>How fast coal goes in now (scuttles a second); the fire (0 to 1) and what it grows to; choked (0 to 1 through it).</summary>
        public double Flow, Fire, FireTo, Choke = -1;
        public int Chokes;
        /// <summary>The valve wheel (degrees, 0 shut), the hand's hold on it (degrees turned since it took the rim, and
        /// letting go and taking it again, 0 to 1 or -1); the pressure and its needle (0 to 1); held in the band (seconds);
        /// bangs past the red.</summary>
        public double Wheel, HandDeg, Regrip = -1, Pressure, Needle, Held;
        public int Bangs;
        readonly Pace doorPace, tiltPace, wheelPace;
        double choking, banging;
        bool inBandWas;
        bool openedLit;

        public FurnaceLogic(Play play, int seed)
        {
            this.play = play;
            dice = new Random(seed);
            doorPace = new Pace(N("doorMaxPerSec"));
            tiltPace = new Pace(N("tiltMaxPerSec"));
            wheelPace = new Pace(N("wheelMaxDegPerSec"));
            Pressure = Needle = N("startPressure");
            // Banked low overnight: a few embers still glow, enough to blow back when the door lets the air in.
            Fire = FireTo = N("startFire");
            Scuttles = (int)N("scuttles");
            Now = Step.Open;
        }

        /// <summary>Sounds go to another ear (the view, once built).</summary>
        public void Rehear(Play to) { play = to; }

        public static double N(string key) { return HandsConfig.N("furnace", key); }

        public bool Done { get { return Now == Step.Done; } }
        /// <summary>How many scuttles it needs tonight (the server says; at most config's scuttles). Each burnt is that share of the fire.</summary>
        public int Scuttles { get; private set; }
        /// <summary>A scuttle stands by the furnace, brought and not yet burnt.</summary>
        public bool HasCoal { get { return Brought > Fed; } }
        public bool InBand { get { return Needle >= N("safeMin") && Needle <= N("safeMax"); } }

        /// <summary>The server says how many scuttles have been brought (a Wisp: all) and how many it needs (0: not said).</summary>
        public void Bring(int count, int need = 0)
        {
            if (need > 0 && Fed == 0) Scuttles = Math.Max(1, Math.Min((int)N("scuttles"), need));
            Brought = Math.Max(Brought, Math.Min(Scuttles, count));
            if (Now == Step.More && HasCoal) { Now = Step.Take; Take = 0; }
        }

        /// <summary>You stepped away: what is burnt stays and the fire burns on; the door stays as it is; a scuttle in hand
        /// is set down with what is left in it (emptied, it counts as burnt); the valve stays where it is.</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            Take = Tilt = Down = Flow = 0;
            Blowback = Choke = -1;
            Regrip = -1;
            HandDeg = 0;
            Held = 0;
            choking = 0;
            // A scuttle emptied but not yet set down counts as burnt: it is set down as you go.
            if ((Now == Step.Feed || Now == Step.Down) && Coal <= 1e-9) { Fed++; Coal = 1; }
            Now = Fed >= Scuttles ? (Door > 0.02 ? Step.Shut : Step.Valve) : Door >= 1 ? (HasCoal ? Step.Take : Step.More) : Step.Open;
            if (Now == Step.Take) Coal = Coal <= 0 ? 1 : Coal;
        }

        /// <summary>holding: the button is down. dragX, dragY: pixels moved right and down.</summary>
        public void Update(double dt, bool holding, double dragX, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            Burn(dt);
            if (Blowback >= 0) { Blowback += dt / 0.9; if (Blowback >= 1) Blowback = -1; }
            switch (Now)
            {
                case Step.Open:
                    // Pulled past doorFreeAt, the heavy door swings on open by its own weight (the hand lets it go).
                    if (Door >= N("doorFreeAt")) { Door = Math.Min(1, Door + dt * N("doorSwingPerSec")); }
                    else Swing(dt, holding, dragX);
                    if (Door >= 1)
                    {
                        Door = 1;
                        play("doorOpen");
                        if (Fire > 0.15 && !openedLit && dice.NextDouble() < N("blowbackChance")) { Blowback = 0; Blowbacks++; play("blowback"); }
                        openedLit = true;
                        Now = Fed >= Scuttles ? Step.Shut : HasCoal ? Step.Take : Step.More;
                        Take = 0;
                        if (Now == Step.Take && Coal <= 0) Coal = 1;
                    }
                    break;
                case Step.Take:
                    Take = Math.Min(1, Take + dt / N("takeSec"));
                    if (Take >= 1) { Now = Step.Feed; Tilt = 0; play("scuttleUp"); }
                    break;
                case Step.Feed:
                    Feed(dt, holding, dragY);
                    if (Coal <= 0 && Tilt < 0.25) { Now = Step.Down; Down = 0; Flow = 0; }
                    break;
                case Step.Down:
                    Down = Math.Min(1, Down + dt / N("setSec"));
                    if (Down >= 1)
                    {
                        play("scuttleDown");
                        Fed++;
                        Coal = 1;
                        Now = Fed >= Scuttles ? Step.Shut : HasCoal ? Step.Take : Step.More;
                        Take = 0;
                    }
                    break;
                case Step.More:
                    break;
                case Step.Shut:
                    Swing(dt, holding, -dragX);
                    if (Door <= 0) { Door = 0; play("doorShut"); Now = Step.Valve; }
                    break;
                case Step.Valve:
                    Valve(dt, holding, dragX);
                    if (Held >= N("holdSec")) { play("settled"); Now = Step.Done; }
                    break;
            }
        }

        /// <summary>The door follows the mouse (open: amount is rightward pixels; shut: leftward), at most so fast.</summary>
        void Swing(double dt, bool holding, double amount)
        {
            if (!holding) return;
            double want = amount * N("doorPerPx");
            double move = Math.Sign(want) * Math.Min(Math.Abs(want), doorPace.Room(dt));
            doorPace.Use(Math.Abs(move));
            double was = Door;
            Door = Math.Max(0, Math.Min(1, Door + (Now == Step.Shut ? -move : move)));
            if (was <= 0 && Door > 0) play("latch");
        }

        void Feed(double dt, bool holding, double dragY)
        {
            if (holding)
            {
                double want = -dragY * N("tiltPerPx");
                double move = Math.Sign(want) * Math.Min(Math.Abs(want), tiltPace.Room(dt));
                tiltPace.Use(Math.Abs(move));
                Tilt = Math.Max(0, Math.Min(1, Tilt + move));
            }
            else Tilt = Math.Max(0, Tilt - dt / N("rightSec"));
            double was = Flow;
            Flow = Coal > 0 ? N("coalPerSec") * Math.Max(0, Math.Min(1, (Tilt - N("tiltStart")) / (1 - N("tiltStart")))) : 0;
            double gone = Math.Min(Coal, Flow * dt);
            Coal -= gone;
            FireTo = Math.Min(1, FireTo + gone / Scuttles);
            if (Flow > 0 && was <= 0) play("coalPour");
            if (Flow <= 0 && was > 0) play("coalStop");
            // Too much at once smothers it.
            choking = Flow > N("chokeAt") ? choking + dt : Math.Max(0, choking - dt);
            if (choking >= N("chokeSec") && Choke < 0)
            {
                Choke = 0;
                Chokes++;
                choking = 0;
                Fire = Math.Max(0, Fire - N("chokeLoss"));
                play("choke");
            }
        }

        void Burn(double dt)
        {
            if (Choke >= 0) { Choke += dt / 1.6; if (Choke >= 1) Choke = -1; }
            // The fire grows toward what has been fed (more slowly while choked), and the pressure with it.
            double rate = (Choke >= 0 ? 0.25 : 1) / N("fireSec");
            Fire += Math.Sign(FireTo - Fire) * Math.Min(Math.Abs(FireTo - Fire), rate * dt);
            if (Now != Step.Valve && Now != Step.Shut && Fed < Scuttles) return;
            // Each opening of the valve lets the pressure settle at its own height: the fire's, less what the valve lets out.
            double open = Math.Min(1, Wheel / N("openDeg"));
            double settle = Fire * (1 - open * N("ventShare"));
            Pressure += (settle - Pressure) * Math.Min(1, dt / N("pressureSec"));
            Needle += (Pressure - Needle) * Math.Min(1, dt / N("needleSec"));
            banging = Math.Max(0, banging - dt);
            if (Needle > N("dangerAt") && banging <= 0) { Bangs++; banging = 1.4; play("bang"); }
        }

        void Valve(double dt, bool holding, double dragX)
        {
            if (Regrip >= 0)
            {
                Regrip += dt / N("regripSec");
                if (Regrip >= 1) Regrip = -1;
            }
            else if (holding)
            {
                // Right opens it; the hand carries the rim round, then lets go and takes it again further back.
                double want = dragX * N("wheelDegPerPx");
                double move = Math.Sign(want) * Math.Min(Math.Abs(want), wheelPace.Room(dt));
                wheelPace.Use(Math.Abs(move));
                double was = Wheel;
                Wheel = Math.Max(0, Math.Min(N("openDeg"), Wheel + move));
                HandDeg += Wheel - was;
                if (Math.Abs(Wheel - was) > 1e-6 && Math.Floor(was / 30) != Math.Floor(Wheel / 30)) play("valve");
                if (Math.Abs(HandDeg) >= N("regripDeg")) { HandDeg = 0; Regrip = 0; play("regrip"); }
            }
            Held = InBand ? Held + dt : 0;
            if (InBand && !inBandWas) play("band");
            inBandWas = InBand;
        }
    }
}

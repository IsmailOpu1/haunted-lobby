using System;

namespace Haunted.Sim
{
    /// <summary>
    /// Burn the cursed letter with the lighter you fetched (GDD 26.18): hold the button and the lid
    /// opens, flick down to strike it, and keep its flame just under the swaying letter until it
    /// catches. It burns on as long as you like, but turning too fast blows it out. Let the flame
    /// slip away and the letter cools. Its numbers are config.tasks.hands.lighter.
    /// </summary>
    public class LighterLogic
    {
        /// <summary>How long, after a flick starts, its pixels still count toward a strike.</summary>
        const double FlickWindowSec = 0.12;
        /// <summary>A weak flick sparks at most this often.</summary>
        const double SparkEverySec = 0.3;

        readonly Play play;
        double time, flickPx, flickAge, sparkWait, wait;
        /// <summary>The lid is open: from the first press until the letter burns.</summary>
        public bool Open { get; private set; }
        public bool Lit { get; private set; }
        double litFor;
        /// <summary>The wheel has lit it since you took the task up: only then can what was warmed cool again.</summary>
        bool begun;
        /// <summary>Lit, and the flick that lit it is over: the hand may let go and look about.</summary>
        public bool Settled { get { return Lit && litFor >= N("settleSec"); } }
        /// <summary>How many times the wheel has been struck (for its spin), and whether the last one only sparked.</summary>
        public int Strikes { get; private set; }
        public double Heat { get; private set; }
        public double Burned { get; private set; }

        public LighterLogic(Play play, Func<double> random)
        {
            this.play = play;
            time = random() * N("swayPeriodSec") * 3;
        }

        static double N(string key) { return HandsConfig.N("lighter", key); }

        public bool Caught { get { return Heat >= N("catchSec"); } }
        public bool Done { get { return Burned >= N("burnSec"); } }
        public double HeatShare { get { return Math.Min(1, Heat / N("catchSec")); } }
        public double BurnedShare { get { return Burned / N("burnSec"); } }

        /// <summary>How far the letter has swayed sideways now, in meters: an uneven swing, like a draught.</summary>
        public double Sway
        {
            get
            {
                double t = time / N("swayPeriodSec") * Math.PI * 2;
                return N("swayM") * (0.7 * Math.Sin(t) + 0.3 * Math.Sin(t * 2.7 + 1));
            }
        }

        /// <summary>under: the flame is under the letter. dragY: pixels moved down while holding. lookSpeed: rad/s.</summary>
        public void Update(double dt, bool under, bool holding, double dragY, double lookSpeed)
        {
            time += dt;
            if (Caught)
            {
                Burned = Math.Min(N("burnSec"), Burned + dt);
                return;
            }
            wait = Math.Max(0, wait - dt);
            sparkWait = Math.Max(0, sparkWait - dt);
            if (holding && !Open)
            {
                Open = true;
                play("lid");
            }
            litFor = Lit ? litFor + dt : 0;
            if (!Lit) Strike(dt, holding ? dragY : 0);
            else if (Settled && lookSpeed > N("outRadPerSec"))
            {
                Lit = false;
                wait = N("relightSec");
                play("fizz");
            }
            if (Lit) begun = true;
            if (!Lit || !under)
            {
                if (begun) Heat = Math.Max(0, Heat - N("coolPerSec") * dt);
                return;
            }
            Heat = Math.Min(N("catchSec"), Heat + dt);
            if (Caught)
            {
                Lit = false;
                Open = false;
                play("catch");
                play("lidShut");
            }
        }

        /// <summary>
        /// You stepped away. What you have done stays. A letter already burning goes out: what has
        /// burned is gone, and the flame must be held to the rest for a moment to set it alight again.
        /// </summary>
        public void Left()
        {
            if (Caught || Burned > 0)
            {
                Burned = Math.Min(Burned, N("burnSec") * N("leftBurntShare"));
                Heat = Math.Min(Heat, N("catchSec") * N("leftHeatShare"));
            }
            Lit = Open = begun = false;
            litFor = wait = sparkWait = flickPx = flickAge = 0;
        }

        void Strike(double dt, double dragY)
        {
            flickAge += dt;
            // Moving back up, or too slowly, starts the flick over.
            if (dragY < 0 || flickAge > FlickWindowSec) flickPx = 0;
            if (dragY <= 0) return;
            if (flickPx == 0) flickAge = 0;
            flickPx += dragY;
            if (wait > 0) return;
            double speed = flickPx / FlickWindowSec;
            if (speed >= N("strikePxPerSec"))
            {
                flickPx = 0;
                Lit = true;
                Strikes++;
                play("flint");
                play("flare");
            }
            else if (speed >= N("sparkPxPerSec") && sparkWait <= 0)
            {
                sparkWait = SparkEverySec;
                Strikes++;
                play("flint");
            }
        }
    }
}

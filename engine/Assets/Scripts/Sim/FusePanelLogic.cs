using System;
using System.Linq;

namespace Haunted.Sim
{
    /// <summary>
    /// The night's seed made into numbers, the same on every screen in a match (the room's code and the station, as the
    /// switchboard's lines): an FNV hash of them, then xorshift. salt keeps one task's numbers apart from another's.
    /// </summary>
    public static class Seeded
    {
        public static Func<double> Random(string seed, string stationId, string salt)
        {
            uint h = 0x811c9dc5;
            foreach (char ch in seed + "/" + stationId + "/" + salt) h = unchecked((h ^ ch) * 0x01000193u);
            if (h == 0) h = 1;
            return () =>
            {
                h ^= h << 13;
                h ^= h >> 17;
                h ^= h << 5;
                return (h % 1000003) / 1000003.0;
            };
        }
    }

    /// <summary>
    /// Restore the power (E1, GDD 26.18): the lighting panel in the fuse room, a second panel beside the Blackout's fuse
    /// box. One of its porcelain fuses is burnt out (from the night's seed). The fuse you fetched is laid in the panel's
    /// tray the first time. Pull the main switch's lever down (hold it, move the mouse down) so the panel is dead; draw a
    /// fuse out (hold it, move the mouse down) and the hand turns it in the light: a burnt one goes to your bag, a whole
    /// one back into its clips. Drawn with the lever up, it arcs. Click the empty clips: the hand takes the new fuse from
    /// the tray; push it home (move the mouse up). Lever up again: the lights come up. Its numbers are
    /// config.tasks.hands.fusePanel.
    /// </summary>
    public class FusePanelLogic
    {
        public enum Step { Stow, Ready, Inspect, ToBag, Back, Take, Fit, Power, Done }

        Play play;
        public Step Now { get; private set; }
        /// <summary>The burnt-out fuse (0 from the left).</summary>
        public readonly int Blown;
        /// <summary>The main switch's lever: 1 up (live), 0 down (dead).</summary>
        public double Lever = 1;
        /// <summary>How far each fuse is drawn out of its clips (0 home, 1 out in the hand); taken out (the burnt one, bagged).</summary>
        public readonly double[] Drawn;
        public readonly bool[] Gone;
        /// <summary>The fuse in hand or being drawn (-1: none).</summary>
        public int At = -1;
        /// <summary>The trips: the new fuse to the tray, the fuse turned in the light, to the bag, back into its clips, the
        /// new fuse from the tray (each 0 to 1); how far the new fuse is pushed home; the lights coming up.</summary>
        public double Stowing, Inspect, Bag, Back, Take, Push, Power;
        /// <summary>The new fuse lies in the tray; it is home in the burnt one's clips.</summary>
        public bool InTray, Seated;
        /// <summary>An arc under way (0 to 1, -1: none); arcs so far.</summary>
        public double Arc = -1;
        public int Arcs;

        public FusePanelLogic(Play play, int fuses, int blown, bool stowed)
        {
            this.play = play;
            Blown = Math.Max(0, Math.Min(fuses - 1, blown));
            Drawn = new double[fuses];
            Gone = new bool[fuses];
            InTray = stowed;
            Now = stowed ? Step.Ready : Step.Stow;
        }

        public static double N(string key) { return HandsConfig.N("fusePanel", key); }

        /// <summary>The burnt-out fuse tonight: the same for everyone (the room's code and the station).</summary>
        public static int BlownOf(string seed, string stationId, int fuses)
        {
            return (int)Math.Floor(Seeded.Random(seed, stationId, "fuse")() * fuses) % fuses;
        }

        public void Rehear(Play to) { play = to; }

        public bool Done { get { return Now == Step.Done; } }
        public bool Live { get { return Lever >= 0.5; } }
        /// <summary>The empty clips are the burnt one's, once it is out.</summary>
        public bool Empty { get { return Gone[Blown] && !Seated; } }

        /// <summary>What a part does now: "lever", "fuse:i" (one in its clips) or "clips" (the empty ones).</summary>
        public bool CanHold(string part)
        {
            if (Now != Step.Ready && Now != Step.Fit) return false;
            if (part == "lever") return true;
            if (part == "clips") return Now == Step.Fit || Empty && InTray;
            if (Now != Step.Ready || part == null || !part.StartsWith("fuse:")) return false;
            int i = int.Parse(part.Substring(5));
            return i >= 0 && i < Drawn.Length && !Gone[i] && !(i == Blown && Seated);
        }

        /// <summary>You stepped away: a burnt fuse in hand goes to the bag, a whole one back into its clips, the new one back
        /// into the tray; the lever springs to the nearer end. Lever up with the new fuse home, the lights come up when you
        /// come back (Begin).</summary>
        public void Left()
        {
            if (Now == Step.Done) return;
            if (Now == Step.Stow) InTray = true;
            if ((Now == Step.Inspect || Now == Step.ToBag) && At == Blown) Gone[Blown] = true;
            for (int i = 0; i < Drawn.Length; i++) Drawn[i] = Gone[i] ? 1 : 0;
            if (Now == Step.Take || Now == Step.Fit) InTray = true;
            if (!Seated) Push = 0;
            Lever = Live ? 1 : 0;
            Stowing = Inspect = Bag = Back = Take = Power = 0;
            Arc = -1;
            At = -1;
            Now = Step.Ready;
        }

        /// <summary>Coming back: with the new fuse home and the lever up, the lights come up at once.</summary>
        public void Begin()
        {
            if (Now == Step.Ready && Seated && Live) { Now = Step.Power; Power = 0; play("powerUp"); }
        }

        /// <summary>held: the part held (or null); holding: the button is down; dragY: pixels moved down this frame.</summary>
        public void Update(double dt, string held, bool holding, double dragY)
        {
            if (dt <= 0 || Now == Step.Done) return;
            if (Arc >= 0) { Arc += dt / N("arcSec"); if (Arc >= 1) Arc = -1; }
            bool onLever = holding && held == "lever" && (Now == Step.Ready || Now == Step.Fit) && Arc < 0;
            // The lever wanted with the new fuse in hand: it goes back into the tray first.
            if (onLever && Now == Step.Fit) { Now = Step.Ready; InTray = true; Push = 0; At = -1; play("trayDown"); }
            Leverage(dt, onLever, dragY);
            switch (Now)
            {
                case Step.Stow:
                    Stowing = Math.Min(1, Stowing + dt / N("stowSec"));
                    if (Stowing >= 1) { Stowing = 0; InTray = true; play("tray"); Now = Step.Ready; }
                    break;
                case Step.Ready:
                    Ready(dt, held, holding && Arc < 0, dragY);
                    break;
                case Step.Inspect:
                    Inspect = Math.Min(1, Inspect + dt / N("inspectSec"));
                    if (Inspect >= 1)
                    {
                        Inspect = 0;
                        if (At == Blown) { Now = Step.ToBag; Bag = 0; play("burnt"); }
                        else { Now = Step.Back; Back = 0; play("whole"); }
                    }
                    break;
                case Step.ToBag:
                    Bag = Math.Min(1, Bag + dt / N("bagSec"));
                    if (Bag >= 1) { Bag = 0; Gone[Blown] = true; Drawn[Blown] = 1; At = -1; play("bagged"); Now = Step.Ready; }
                    break;
                case Step.Back:
                    Back = Math.Min(1, Back + dt / N("backSec"));
                    Drawn[At] = 1 - Back;
                    if (Back >= 1) { Back = 0; Drawn[At] = 0; play("home"); At = -1; Now = Step.Ready; }
                    break;
                case Step.Take:
                    Take = Math.Min(1, Take + dt / N("takeSec"));
                    if (Take >= 1) { Take = 0; At = Blown; Now = Step.Fit; play("takeNew"); }
                    break;
                case Step.Fit:
                    Fit(dt, held, holding && Arc < 0, dragY);
                    break;
                case Step.Power:
                    Power = Math.Min(1, Power + dt / N("onSec"));
                    if (Power >= 1) Now = Step.Done;
                    break;
            }
        }

        /// <summary>The lever follows the hand on it; let go, it springs to the nearer end. Reaching an end makes its clunk.</summary>
        void Leverage(double dt, bool on, double dragY)
        {
            double was = Lever;
            if (on)
            {
                double move = HandsMath.Clamp(-dragY * N("leverPerPx"), -N("leverMaxPerSec") * dt, N("leverMaxPerSec") * dt);
                Lever = HandsMath.Clamp(Lever + move, 0, 1);
            }
            else if (Lever > 0 && Lever < 1)
            {
                double to = Lever >= 0.5 ? 1 : 0;
                Lever = to > Lever ? Math.Min(1, Lever + dt / N("snapSec")) : Math.Max(0, Lever - dt / N("snapSec"));
            }
            if (was > 0 && Lever <= 0) play("leverOff");
            if (was < 1 && Lever >= 1)
            {
                play("leverOn");
                if (Seated && Now == Step.Ready) { Now = Step.Power; Power = 0; play("powerUp"); }
            }
        }

        void Ready(double dt, string held, bool holding, double dragY)
        {
            // A fuse not held slides home again.
            for (int i = 0; i < Drawn.Length; i++)
            {
                if (Gone[i] || i == Blown && Seated) continue;
                bool mine = holding && held == "fuse:" + i;
                if (!mine && Drawn[i] > 0) { Drawn[i] = Math.Max(0, Drawn[i] - dt / N("snapSec") * 0.5); if (Drawn[i] <= 0 && At == i) At = -1; }
            }
            if (!holding || held == null) return;
            if (held == "clips")
            {
                if (Empty && InTray) { Now = Step.Take; Take = 0; InTray = false; play("reach"); }
                return;
            }
            if (!held.StartsWith("fuse:")) return;
            int k = int.Parse(held.Substring(5));
            if (k < 0 || k >= Drawn.Length || Gone[k] || k == Blown && Seated) return;
            At = k;
            double was = Drawn[k];
            double move = HandsMath.Clamp(dragY * N("pullPerPx"), -N("pullMaxPerSec") * dt, N("pullMaxPerSec") * dt);
            Drawn[k] = HandsMath.Clamp(Drawn[k] + move, 0, 1);
            if (was < N("arcAt") && Drawn[k] >= N("arcAt") && Live) { Arcing(); Drawn[k] = 0; At = -1; return; }
            if (was <= 0 && Drawn[k] > 0) play("grip");
            if (Drawn[k] >= 1) { Now = Step.Inspect; Inspect = 0; play("out"); }
        }

        void Fit(double dt, string held, bool holding, double dragY)
        {
            bool mine = holding && held == "clips";
            if (!mine) { Push = Math.Max(0, Push - dt / N("snapSec") * 0.5); return; }
            double was = Push;
            double move = HandsMath.Clamp(-dragY * N("pushPerPx"), -N("pushMaxPerSec") * dt, N("pushMaxPerSec") * dt);
            Push = HandsMath.Clamp(Push + move, 0, 1);
            if (was < N("arcAt") && Push >= N("arcAt") && Live) { Arcing(); Push = 0; return; }
            if (Push >= 1)
            {
                Seated = true;
                Drawn[Blown] = 0;
                Gone[Blown] = false;
                At = -1;
                play("seated");
                Now = Step.Ready;
                if (Live) { Now = Step.Power; Power = 0; play("powerUp"); }
            }
        }

        /// <summary>Live metal parted or met: a flash and a crack, and the hand starts back.</summary>
        void Arcing()
        {
            Arc = 0;
            Arcs++;
            play("arc");
        }
    }
}

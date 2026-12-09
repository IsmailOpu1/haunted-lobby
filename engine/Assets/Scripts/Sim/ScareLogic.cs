using System;
using System.Collections.Generic;

namespace Haunted.Sim
{
    /// <summary>
    /// The storm's lightning (config storm; tasks-v2 section 6, row 1). Every player works out the same strikes from the
    /// room's code and the night clock the server keeps, so everyone sees a flash at once and hears its thunder after it,
    /// later the farther away it struck. No message is sent for it.
    /// </summary>
    public class StormLogic
    {
        public struct Strike
        {
            /// <summary>Night time of the flash (seconds).</summary>
            public double At;
            /// <summary>How far away it struck (km).</summary>
            public double Km;
            /// <summary>Its own seed: the flickers and the thunder's shape.</summary>
            public uint Seed;
        }

        readonly object c;
        public readonly List<Strike> Strikes = new List<Strike>();

        public StormLogic(object storm, string roomCode, double nightLengthSec)
        {
            c = storm;
            var dice = new Dice(Hash(roomCode ?? ""));
            double t = N("firstSec") * (0.6 + 0.8 * dice.Next());
            while (t < nightLengthSec + N("maxGapSec"))
            {
                Strikes.Add(new Strike { At = t, Km = N("nearKm") + (N("farKm") - N("nearKm")) * dice.Next(), Seed = dice.NextUint() });
                t += N("minGapSec") + (N("maxGapSec") - N("minGapSec")) * dice.Next();
            }
        }

        double N(string key) { return Json.Num(c, key); }

        /// <summary>The strikes' order is only the room's: the same code gives the same storm everywhere (FNV-1a).</summary>
        public static uint Hash(string s)
        {
            uint h = 2166136261;
            foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return h;
        }

        /// <summary>A small random stream that is the same on every machine (xorshift32).</summary>
        public class Dice
        {
            uint s;
            public Dice(uint seed) { s = seed == 0 ? 0x9e3779b9u : seed; }
            public uint NextUint() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
            public double Next() { return NextUint() / 4294967296.0; }
        }

        /// <summary>Seconds from the flash to its thunder.</summary>
        public double ThunderDelay(Strike s) { return s.Km * 1000 / N("soundMps"); }

        /// <summary>How near a strike is, 1 at nearKm to 0 at farKm.</summary>
        public double Nearness(Strike s) { return 1 - (s.Km - N("nearKm")) / (N("farKm") - N("nearKm")); }

        /// <summary>The last strike at or before this night time, or -1.</summary>
        public int Last(double nightTime)
        {
            int found = -1;
            for (int i = 0; i < Strikes.Count && Strikes[i].At <= nightTime; i++) found = i;
            return found;
        }

        /// <summary>
        /// The flash's light, 0 to 1, t seconds after a strike: two to four flickers within flashSec, the first the
        /// brightest, fainter the farther it struck. photo: one soft swell, never above photoPeak, with no sudden change.
        /// </summary>
        public double Flash(Strike s, double t, bool photo)
        {
            if (t < 0) return 0;
            double strength = 0.35 + 0.65 * Nearness(s);
            if (photo)
            {
                double rise = N("photoRiseSec");
                if (t >= rise * 2.5) return 0;
                // Up over rise, down over 1.5 rise: smooth at both ends.
                double u = t < rise ? t / rise : 1 - (t - rise) / (rise * 1.5);
                return N("photoPeak") * strength * u * u * (3 - 2 * u);
            }
            double sec = N("flashSec");
            if (t >= sec) return 0;
            var dice = new Dice(s.Seed);
            int flickers = 2 + (int)(dice.Next() * 3);
            double light = 0;
            for (int i = 0; i < flickers; i++)
            {
                double at = i == 0 ? 0 : sec * (0.15 + 0.6 * dice.Next()), peak = i == 0 ? 1 : 0.35 + 0.5 * dice.Next();
                double d = t - at;
                // Each flicker: on within 15 ms, dying away over about 70 ms.
                if (d >= 0) light = Math.Max(light, peak * (d < 0.015 ? d / 0.015 : Math.Exp(-(d - 0.015) / 0.07)));
            }
            return Math.Min(1, light) * strength;
        }
    }

    /// <summary>
    /// What a small fright shows now: the bed's shape, a picture's sitter. Each changes only while you do not see it,
    /// but for the picture's lunge, which is the point.
    /// </summary>
    public enum ScareShow { None, Lying, Sitting, Eyes, Turned, Lunge, Empty }

    /// <summary>
    /// S1, the bed that breathes (config scares.bed): one guest bed. Walking into its room with the bed out of view gives
    /// it a chance of a shape under the sheet; near, it breathes. Look away and back: it has sat up, or it is gone. It
    /// never comes back the same night, and it goes (unseen) the moment the night turns dangerous or you leave.
    /// </summary>
    public class BedScareLogic
    {
        readonly object c;
        readonly Random dice;
        public ScareShow Show = ScareShow.None;
        /// <summary>It has had its turn tonight.</summary>
        public bool Used;
        /// <summary>The shape breathes now (near, and nothing dangerous going on).</summary>
        public bool Breathing;
        bool rolledThisVisit, noticed, seenSitting;
        double awaySince = -1, seenFor;

        public BedScareLogic(object bed, Random dice) { c = bed; this.dice = dice; }

        double N(string key) { return Json.Num(c, key); }

        /// <summary>
        /// Each frame. dist: from you to the bed; seen: in your view; may: no hunt, silence before one or meeting; comes:
        /// asked once a visit, whether it comes (the chance and the gap since the last fright). Returns "sit" the moment
        /// it sits up, "gone" when the shape goes, else null.
        /// </summary>
        public string Update(double now, double dt, double dist, bool seen, bool may, Func<bool> comes)
        {
            double room = N("roomM");
            if (dist > room + 2) rolledThisVisit = false;
            Breathing = Show == ScareShow.Lying && may && dist < N("nearM");
            if (Show == ScareShow.None)
            {
                if (Used || rolledThisVisit || !may || seen || dist > room) return null;
                rolledThisVisit = true;
                if (!comes()) return null;
                Used = true;
                Show = ScareShow.Lying;
                noticed = false;
                awaySince = -1;
                return null;
            }
            if (seen)
            {
                awaySince = -1;
                if (Breathing) noticed = true;
                if (Show == ScareShow.Sitting) { seenSitting = true; seenFor += dt; }
                return null;
            }
            if (awaySince < 0) awaySince = now;
            // Unseen from here on: it may change.
            if (!may || dist > room + 2) return Gone();
            if (Show == ScareShow.Lying && noticed && now - awaySince >= N("awaySec"))
            {
                if (dice.NextDouble() >= N("sitChance")) return Gone();
                Show = ScareShow.Sitting;
                Breathing = false;
                seenSitting = false;
                seenFor = 0;
                return "sit";
            }
            if (Show == ScareShow.Sitting && seenSitting && now - awaySince >= N("awaySec") * 0.5) return Gone();
            return null;
        }

        /// <summary>Sitting and seen for sitSeenSec: it only waits for you to look away (it never moves in your sight).</summary>
        public bool SatLongEnough { get { return Show == ScareShow.Sitting && seenFor >= N("sitSeenSec"); } }

        string Gone()
        {
            Show = ScareShow.None;
            Breathing = false;
            return "gone";
        }
    }

    /// <summary>
    /// A picture that watches (config scares.pictures): one portrait. Coming near it, out of view, gives it a chance.
    /// Then its eyes follow you while you see it; look away and its head has turned to you; look away again and it is
    /// as it was. Or, rarely, it waits until you stand close and look, and the face lunges out at you; the canvas is
    /// empty until you look away. Once a night per picture.
    /// </summary>
    public class PictureScareLogic
    {
        readonly object c;
        readonly Random dice;
        public ScareShow Show = ScareShow.None;
        public bool Used;
        /// <summary>The lunge, 0 to 1, while it lunges.</summary>
        public double Lunge;
        /// <summary>It will lunge (it looks like any portrait until then).</summary>
        public bool Lunger { get; private set; }
        bool rolledThisVisit, seenSince;
        double awaySince = -1, lungeFrom;

        public PictureScareLogic(object pictures, Random dice) { c = pictures; this.dice = dice; }

        double N(string key) { return Json.Num(c, key); }

        /// <summary>
        /// Each frame. comes: asked once a visit, whether it comes. Returns "lunge" as the face leaps out, "turn" as the
        /// head turns (unseen), "done" when it is as it was, else null. forceLunge: a try-it run's own choice.
        /// </summary>
        public string Update(double now, double dist, bool seen, bool may, Func<bool> comes, bool? forceLunge = null)
        {
            double near = N("nearM");
            if (dist > near + 3) rolledThisVisit = false;
            if (Show == ScareShow.None)
            {
                if (Used || rolledThisVisit || !may || seen || dist > near) return null;
                rolledThisVisit = true;
                if (!comes()) return null;
                Used = true;
                Lunger = forceLunge ?? dice.NextDouble() < N("lungeChance");
                // A lunger looks like any other portrait until it leaps; the watcher's eyes are on you from the start.
                Show = Lunger ? ScareShow.Lying : ScareShow.Eyes;
                seenSince = false;
                awaySince = -1;
                return null;
            }
            if (Show == ScareShow.Lunge)
            {
                Lunge = Math.Min(1, (now - lungeFrom) / N("lungeSec"));
                if (Lunge >= 1) { Show = ScareShow.Empty; seenSince = false; awaySince = -1; }
                return null;
            }
            if (seen)
            {
                awaySince = -1;
                if (Show == ScareShow.Lying && may && dist < N("lungeM")) { Show = ScareShow.Lunge; lungeFrom = now; Lunge = 0; return "lunge"; }
                seenSince = true;
                return null;
            }
            if (awaySince < 0) awaySince = now;
            if (!may || dist > near + 3) return Done();
            if (Show == ScareShow.Lying || now - awaySince < N("awaySec") || !seenSince) return null;
            if (Show == ScareShow.Eyes) { Show = ScareShow.Turned; seenSince = false; return "turn"; }
            return Done();
        }

        string Done()
        {
            Show = ScareShow.None;
            Lunge = 0;
            return "done";
        }
    }

    /// <summary>
    /// A shadow that watches (config scares.shadow): a still dark figure at a far doorway. It is put there only out of
    /// view; it goes when your torch finds it, when you come near, once seen a while and you look away, or if never
    /// seen for long. Where it stands the game chooses (a doorway in plain line of sight).
    /// </summary>
    public class ShadowLogic
    {
        readonly object c;
        public bool Standing;
        double nextCheck = -1, placedAt, seenFor, awaySince = -1;

        public ShadowLogic(object shadow) { c = shadow; }

        double N(string key) { return Json.Num(c, key); }

        /// <summary>Whether to try placing it now (every checkSec); the caller then rolls and finds a doorway.</summary>
        public bool Due(double now)
        {
            if (Standing) return false;
            if (nextCheck < 0) nextCheck = now + N("checkSec");
            if (now < nextCheck) return false;
            nextCheck = now + N("checkSec");
            return true;
        }

        public void Place(double now) { Standing = true; placedAt = now; seenFor = 0; awaySince = -1; }

        /// <summary>Seen for this long so far.</summary>
        public double SeenFor { get { return seenFor; } }

        /// <summary>
        /// Each frame while it stands. lit: your torch is on it. Returns why it went ("lit", "near", "looked away",
        /// "unseen", "danger"), or null while it stays.
        /// </summary>
        public string Update(double now, double dt, double dist, bool seen, bool lit, bool may)
        {
            if (!Standing) return null;
            if (seen && lit) return Go("lit");
            if (dist < N("goneM")) return Go("near");
            if (seen)
            {
                seenFor += dt;
                awaySince = -1;
                // Stared at long enough, it melts back into the dark where it stands.
                return seenFor >= N("seenSec") ? Go("stared") : null;
            }
            if (awaySince < 0) awaySince = now;
            if (!may) return Go("danger");
            // Seen at all, it goes as soon as you look away: it is never there twice.
            if (seenFor > 0 && now - awaySince > 0.3) return Go("looked away");
            if (now - placedAt > N("unseenSec")) return Go("unseen");
            return null;
        }

        string Go(string why) { Standing = false; return why; }
    }
}

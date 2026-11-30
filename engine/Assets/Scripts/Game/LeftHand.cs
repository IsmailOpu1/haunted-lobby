using System;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// What the left hand of a body is doing (docs/plans/tasks-v2.md section 5.1, B1 to B5): takes a thing from where
    /// it lies, puts it in the bag at the hip and takes it out again, gives it, is given it, drops it. The server has
    /// already done it: this only shows it, and ends in what the server says is held.
    /// </summary>
    public class LeftHand
    {
        /// <summary>What happened since it was last told, told once the body has its pose: the bones are then where the hand is seen.</summary>
        readonly System.Collections.Generic.List<Action> told = new System.Collections.Generic.List<Action>();
        public void Tell()
        {
            if (told.Count == 0) return;
            var now = told.ToArray();
            told.Clear();
            foreach (var t in now) t();
        }
        void TookIt(string k) { told.Add(() => Took(k)); }

        enum Does { Nothing, Carry, ToBag, FromBag, Reach, Grab, Offer, Open, Back, Fall }

        /// <summary>How long each movement takes (seconds).</summary>
        const float BagSec = 0.46f, GrabSec = 0.12f, BackSec = 0.4f, FallSec = 0.24f, CarrySec = 0.5f, ShareSec = 0.4f;

        public string InHand { get; private set; }
        /// <summary>Where the hand goes (the world), while it reaches for something.</summary>
        public Vector3 At;
        /// <summary>The thing is in the hand now ("": out of the bag); it has left the hand, not for the bag (true: let fall).</summary>
        public Action<string> Took = k => { };
        public Action<string, bool> Left = (k, fell) => { };

        Does does = Does.Nothing;
        float t, sec = 1, share;
        string kind = "", next = "";
        Does nextDoes = Does.Nothing;
        float nextSec;
        Vector3 nextAt;

        /// <summary>Whose grip the hand takes: what it holds, or is about to.</summary>
        public string Grips { get { return InHand != "" ? InHand : does == Does.Reach || does == Does.Open ? kind : does == Does.FromBag ? next : ""; } }

        public LeftHand() { InHand = ""; }

        public bool Reaching { get { return does == Does.Reach || does == Does.Grab || does == Does.Offer || does == Does.Open; } }
        /// <summary>In the middle of a movement with a thing that changes hands.</summary>
        public bool Busy { get { return Reaching || does == Does.Fall || nextDoes != Does.Nothing; } }
        public float Share { get { return share * share * (3 - 2 * share); } }

        public void Snap(string held)
        {
            InHand = held;
            does = held != "" ? Does.Carry : Does.Nothing;
            share = held != "" ? 1 : 0;
            nextDoes = Does.Nothing;
            where = "";
            told.Clear();
        }

        void Go(Does d, float seconds) { does = d; t = 0; sec = Mathf.Max(0.01f, seconds); }

        /// <summary>Reaches for a thing there and takes it, to have it in this long.</summary>
        public void Take(string what, Vector3 at, float seconds) { Start(Does.Reach, what, at, seconds, false); }
        /// <summary>Holds its thing out to someone; lets go of it at the end.</summary>
        public void Give(string what, Vector3 at, float seconds) { Start(Does.Offer, what, at, seconds, true); }
        /// <summary>Comes out for a thing someone gives, and has it at the end.</summary>
        public void Receive(string what, Vector3 at, float seconds) { Start(Does.Open, what, at, seconds, false); }
        public void Drop(string what) { Start(Does.Fall, what, Vector3.zero, FallSec, true); }

        void Start(Does d, string what, Vector3 at, float seconds, bool needsIt)
        {
            // Two at once: the first is over.
            Hurry();
            kind = what;
            // What the hand is full of goes to the bag first; what it is to give comes out of it.
            if (needsIt ? InHand != what : InHand != "")
            {
                next = needsIt ? what : "";
                nextDoes = d;
                nextSec = seconds;
                nextAt = at;
                Go(InHand != "" ? Does.ToBag : Does.FromBag, BagSec * 0.7f);
                return;
            }
            At = at;
            Go(d, seconds);
        }

        /// <summary>They walk on, or something else comes: whatever was to change hands does so now.</summary>
        public void Hurry()
        {
            var d = nextDoes != Does.Nothing ? nextDoes : does;
            does = d;
            nextDoes = Does.Nothing;
            if (d == Does.Reach || d == Does.Open)
            {
                Release(false);
                InHand = kind;
                TookIt(kind);
                Go(Does.Back, BackSec);
            }
            else if (d == Does.Offer || d == Does.Fall)
            {
                InHand = kind;
                Release(d == Does.Fall);
                Go(Does.Back, BackSec);
            }
        }

        /// <summary>It was put where it goes (a relic in its slot): the hand is simply empty.</summary>
        public void PutDown()
        {
            if (InHand == "") return;
            Release(false);
            Go(Does.Back, BackSec);
        }

        void Release(bool fell)
        {
            if (InHand == "") return;
            var k = InHand;
            InHand = "";
            bool bagged = does == Does.ToBag;
            told.Add(() => { if (!bagged) Left(k, fell); });
        }

        public void Tick(bool up, string want, float dt)
        {
            if (!up)
            {
                if (Busy) Hurry();
                InHand = "";
                does = Does.Nothing;
                share = Mathf.MoveTowards(share, 0, dt / ShareSec);
                return;
            }
            t += dt;
            bool over = t >= sec;
            switch (does)
            {
                case Does.Nothing:
                    if (want != "") { next = want; Go(Does.FromBag, BagSec); }
                    break;
                case Does.Carry:
                    if (want != InHand) Go(Does.ToBag, BagSec);
                    break;
                case Does.ToBag:
                    if (nextDoes == Does.Nothing && want == InHand) { Go(Does.Carry, CarrySec); break; }
                    if (!over) break;
                    Release(false);
                    if (nextDoes != Does.Nothing && next != "") Go(Does.FromBag, BagSec * 0.7f);
                    else if (nextDoes != Does.Nothing) Begin();
                    else Go(Does.Back, BackSec);
                    break;
                case Does.FromBag:
                    if (nextDoes == Does.Nothing && want != next)
                    {
                        if (want == "") { Go(Does.Back, BackSec); break; }
                        next = want;
                    }
                    if (!over) break;
                    InHand = next;
                    TookIt("");
                    if (nextDoes != Does.Nothing) Begin();
                    else Go(Does.Carry, CarrySec);
                    break;
                case Does.Reach:
                case Does.Open:
                    if (!over) break;
                    InHand = kind;
                    TookIt(kind);
                    Go(Does.Grab, GrabSec);
                    break;
                case Does.Grab:
                    if (over) Settle(want);
                    break;
                case Does.Offer:
                case Does.Fall:
                    if (!over) break;
                    Release(does == Does.Fall);
                    Go(Does.Back, BackSec);
                    break;
                case Does.Back:
                    if (InHand != "") Settle(want);
                    else if (over || want != "") Go(Does.Nothing, 1);
                    break;
            }
            bool used = does != Does.Nothing && does != Does.Back;
            share = Mathf.MoveTowards(share, used ? 1 : 0, dt / ShareSec);
        }

        void Settle(string want)
        {
            if (InHand == want) Go(Does.Carry, CarrySec);
            else Go(Does.ToBag, BagSec * 1.4f);
        }

        void Begin()
        {
            At = nextAt;
            var d = nextDoes;
            nextDoes = Does.Nothing;
            Go(d, nextSec);
        }

        // ------------------------------------------------------------ from one place to the next

        string where = "";
        Vector3 fromAt, isAt;
        Quaternion fromTilt = Quaternion.identity, isTilt = Quaternion.identity;
        float fromFixed, isFixed, along = 1, alongSec;

        /// <summary>The place the hand is to be at now.</summary>
        public string Where(BodyPose.Wanted w)
        {
            string now = does == Does.ToBag || does == Does.FromBag ? "bag"
                : Reaching ? "reach"
                : does == Does.Fall ? "fall"
                : does != Does.Carry ? (where == "" ? "bag" : where)
                : w.Aim && InHand == "camera" ? "eye"
                : w.Pour >= 0 && InHand == "salt" ? "pour"
                : w.Place && InHand == "relic" ? "place" : "carry";
            if (now == where) return now;
            // The arm still hangs: there at once, and it is the arm that comes up.
            bool hung = where == "" || share <= 0.05f;
            alongSec = hung ? 0 : now == "bag" ? BagSec : now == "reach" ? Mathf.Max(0.2f, sec) : now == "fall" ? FallSec : CarrySec;
            along = hung ? 1 : 0;
            fromAt = isAt;
            fromTilt = isTilt;
            fromFixed = isFixed;
            where = now;
            return now;
        }

        /// <summary>Eases from where the hand was to where it should be, in the body's own frame.</summary>
        public void Ease(float dt, ref Vector3 point, ref Quaternion tilt, ref float fixedTurn, Vector3 shoulder, Quaternion face)
        {
            var back = Quaternion.Inverse(face);
            if (along < 1) along = Mathf.Min(1, along + dt / alongSec);
            float e = along * along * along * (along * (along * 6 - 15) + 10);
            isAt = Vector3.Lerp(fromAt, back * (point - shoulder), e);
            isTilt = Quaternion.Slerp(fromTilt, tilt, e);
            isFixed = Mathf.Lerp(fromFixed, fixedTurn, e);
            // Not straight across: the hand goes round, clear of the body.
            point = shoulder + face * (isAt + new Vector3(-0.05f, 0, 0.07f) * (4 * e * (1 - e)));
            tilt = isTilt;
            fixedTurn = isFixed;
        }
    }
}

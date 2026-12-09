using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// Open the safe (E4, GDD 26.18): kneeling at the small iron safe in Guest Room 1, finger and thumb on the dial's wing
    /// as on a clock's key. Hold the dial and move the mouse right to turn it right: every number ticks past, and at a gate
    /// the fence touches it with a double click and the dial gives a little under your fingers. The cards in the other rooms
    /// say which gate is the wheel's number. Right to the first, back left to the second, right to the third; then your fist
    /// on the lever handle, mouse down: on the code the bolts draw, else it jams with a clank the ghost hears. Then pull the
    /// door and it swings open by its own weight. The rules are SafeLogic's; this draws your hand and the safe (IronSafe) and
    /// makes the sounds. The wrist rolls with the wing only half a turn: past it your fingers let go and take it again.
    /// </summary>
    public class SafeTask : HandsTask
    {
        /// <summary>Your eyes kneeling at the safe (the station's axes, three's: right, up, toward you from its point; the
        /// safe's front is 0.05 m toward you): sitting back on your heels, leaning in, close enough to read the dial.</summary>
        static readonly Vector3 KneelEye = new Vector3(0.1f, 0.76f, 0.45f);
        const float EyeFollowPerSec = 2.5f, FaceSettleSec = 1.6f;
        /// <summary>Where a hand rests with nothing in it, from your eyes (right, up, forward).</summary>
        static readonly Vector3 RestAt = new Vector3(-0.14f, -0.4f, 0.3f);
        /// <summary>The forearm's way from the pinch (in the wing's frame at rest: the windingKey grip's, as the clock's key)
        /// and from the fist (the Handle grip's, build_thing_grips.py), and from your body (the station's Unity axes: your
        /// right, up, into the safe) for the fist, which reaches down to the handle.</summary>
        static readonly Vector3 PinchArm = new Vector3(-0.33f, -0.33f, -0.88f).normalized, HandleArm = new Vector3(-0.2f, -0.11f, -0.97f).normalized;
        static readonly Vector3 BodyArm = new Vector3(-0.3f, 0.35f, -0.89f).normalized;
        const float ArmM = 0.3f, ForearmLong = 1.5f, FollowPerSec = 14, ArriveSec = 0.5f;
        /// <summary>The fingers let go of the wing and take it again after this long, drawing back this far meanwhile.</summary>
        const float RegripSec = 0.22f, RegripOffM = 0.016f;

        public readonly SafeModel model;
        public readonly SafeLogic logic;
        readonly IronSafe safe;
        readonly HandsEvents events;
        readonly Transform pinchPalm, fistPalm;
        readonly RiggedHand pinchHand, fistHand;
        Vector3 at, eyeAt;
        Quaternion turn = Quaternion.identity;
        bool eyeSet, fist;
        float arrive, facing, regrip, lastHandDeg;
        int beats, lookingAt = -99;
        SafeLogic.Step was;

        public override string Hint
        {
            get
            {
                switch (logic.Now)
                {
                    case SafeLogic.Step.Dial:
                        if (logic.Jam >= 0) return "It jams: the wheels fall loose. Start again from the first number.";
                        if (logic.Wheels == 0) return "The code's numbers are on cards" + Where + ". Hold the dial and move the mouse right to turn it right; at the first number turn back. Listen: a double click is a gate.";
                        if (logic.Wheels == 1) return "One caught. Turn it left to the second number, then back.";
                        return "Two caught. Turn it right to the third number, then hold the handle and move the mouse down.";
                    case SafeLogic.Step.Door: return "The bolts draw. Hold the handle and move the mouse down to pull the door.";
                    default: return "The safe is open.";
                }
            }
        }

        /// <summary>" in the Nursery, Guest Room 4 and the Bridal Suite": tonight's card rooms.</summary>
        string Where
        {
            get
            {
                var r = model.CardRooms;
                if (r == null || r.Length == 0) return "";
                string list = r.Length == 1 ? r[0] : string.Join(", ", r, 0, r.Length - 1) + " and " + r[r.Length - 1];
                return " in " + list;
            }
        }

        public SafeTask(SafeModel m, HandsEvents e)
        {
            model = m;
            events = e;
            safe = m.Fancy();
            if (m.Code == null) { SafeLogic.Make("", m.Id ?? "task-safe", out var code, out var gates); m.Code = code; m.Gates = gates; }
            logic = m.Kept ?? new SafeLogic(Heard, m.Code, m.Gates);
            logic.Rehear(Heard);
            m.Kept = logic;
            Parts.AddRange(m.Parts);
            Tool = new GameObject("Hand").transform;
            pinchPalm = new GameObject("Pinch").transform;
            pinchPalm.SetParent(Tool, false);
            fistPalm = new GameObject("Fist").transform;
            fistPalm.SetParent(Tool, false);
            if (e.Held != null)
            {
                pinchHand = e.Held.Work(Tool, Vector3.zero, BodyPose.WindingKey, pinchPalm);
                fistHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Handle, fistPalm);
                if (pinchHand != null) { pinchHand.ForearmLong = ForearmLong; pinchHand.OwnColours(); }
                if (fistHand != null) { fistHand.ForearmLong = ForearmLong; fistHand.OwnColours(); }
            }
            was = logic.Now;
            at = FromEye(RestAt);
            turn = safe.WingTurn(0);
            Show();
            Look(0);
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return logic.Now == SafeLogic.Step.Dial ? part == "dial" || part == "handle" : logic.Now == SafeLogic.Step.Door && part == "handle"; }
        public override bool Glows(string part) { return false; }
        public override int Beats { get { return beats; } }

        public override Dictionary<string, object> Shown
        {
            get
            {
                return new Dictionary<string, object>
                {
                    { "dial", Mathf.Repeat((float)logic.Angle, 360) }, { "wheels", logic.Wheels }, { "handle", logic.Handle }, { "door", logic.Door },
                    { "step", (int)logic.Now }, { "give", logic.Give }, { "ticks", logic.Ticks }, { "contacts", logic.Contacts },
                    { "clunks", logic.Clunks }, { "spoils", logic.Spoils }, { "jams", logic.Jams },
                };
            }
        }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) model.Kept = null;
            safe.Set(logic.Angle, 0, logic.Done ? 1 : logic.Handle, logic.Door, true);
            if (pinchHand != null) pinchHand.Drop();
            if (fistHand != null) fistHand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "tick": TaskSounds.Play("safeTick", pitch); return;
                case "contact": TaskSounds.Play("safeContact", pitch); return;
                case "clunk": TaskSounds.Play("safeClunk", pitch); return;
                case "loose": TaskSounds.Play("safeLoose"); return;
                // The bolt hits the wheels: a clank the ghost hears.
                case "jam": TaskSounds.Play("safeJam"); if (events.Shake != null) events.Shake(0.25f, 0.01f); if (events.Noise != null) events.Noise(); return;
                case "bolts": TaskSounds.Play("safeBolts"); return;
                case "doorSwing": TaskSounds.Play("safeDoorSwing"); return;
                case "doorStop": TaskSounds.Play("safeDoorStop"); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        string held;

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            held = f.Holding ? f.Held : null;
            logic.Update(f.Dt, held, f.Holding, f.DragX, f.DragY);
            if (logic.Now != was) { beats++; was = logic.Now; }
            Show();
            facing -= dt;
            Look(dt);
            Eye(dt);
            Hand(dt);
        }

        void Show() { safe.Set(logic.Angle, logic.Give, logic.Handle, logic.Door, true); }

        /// <summary>What you look at: the dial while you turn it, the handle and dial together, the door as it opens, inside.</summary>
        void Look(float dt)
        {
            if (events.Face == null) return;
            int on = logic.Now == SafeLogic.Step.Done ? 3 : logic.Now == SafeLogic.Step.Door ? 2 : held == "handle" ? 1 : 0;
            if (on != lookingAt) { lookingAt = on; facing = FaceSettleSec; }
            if (facing <= 0) return;
            switch (on)
            {
                case 0: events.Face(Vector3.Lerp(safe.Between, safe.DialAt, 0.6f)); return;
                case 1: events.Face(safe.Between); return;
                case 2: events.Face(Vector3.Lerp(safe.Between, safe.Front, 0.5f)); return;
                default: events.Face(safe.Front); return;
            }
        }

        Vector3 EyeWant() { return safe.At(KneelEye.x, KneelEye.y, KneelEye.z); }

        /// <summary>You kneel at the safe.</summary>
        void Eye(float dt)
        {
            var want = EyeWant();
            if (!eyeSet) { eyeAt = want; eyeSet = true; }
            eyeAt = Vector3.Lerp(eyeAt, want, 1 - Mathf.Exp(-EyeFollowPerSec * dt));
            if (events.Lean != null) events.Lean(eyeAt);
        }

        Vector3 FromEye(Vector3 v)
        {
            var eye = events.Eye != null ? events.Eye.transform.position : EyeWant();
            // Right, up and forward as you face the safe (its Unity +z is away from you).
            return eye + safe.Root.TransformDirection(v);
        }

        void Hand(float dt)
        {
            Vector3 want;
            Quaternion wantTurn;
            bool onWing = logic.Now == SafeLogic.Step.Dial && held == "dial";
            bool onHandle = held == "handle" && (logic.Now == SafeLogic.Step.Dial || logic.Now == SafeLogic.Step.Door && logic.Door < SafeLogic.N("doorFreeAt"));
            if (onWing)
            {
                // The wing has two ways up: the wrist rolls with it half a turn either side of level, then takes it again.
                float deg = Mathf.Repeat((float)logic.Angle + 90, 180) - 90;
                if (Mathf.Abs(deg - lastHandDeg) > 90) regrip = RegripSec;
                lastHandDeg = deg;
                regrip = Mathf.Max(0, regrip - dt);
                float off = regrip > 0 ? Mathf.Sin(Mathf.PI * (1 - regrip / RegripSec)) * RegripOffM : 0;
                want = safe.WingAt - safe.Into * off;
                wantTurn = safe.WingTurn(deg);
                fist = false;
            }
            else if (onHandle) { want = safe.FistAt; wantTurn = safe.HandleFist; fist = true; }
            else { want = FromEye(RestAt); wantTurn = fist ? safe.HandleFist : safe.WingTurn(0); }
            // On the wing the hand follows it at once (the wing is in the fingers), elsewhere it moves there.
            float k = onWing && regrip <= 0 ? 1 : 1 - Mathf.Exp(-FollowPerSec * dt);
            at = Vector3.Lerp(at, want, k);
            turn = Quaternion.Slerp(turn, wantTurn, k);
            arrive = Mathf.Min(1, arrive + dt / ArriveSec);
            if (arrive < 1) at = Vector3.Lerp(FromEye(RestAt), at, arrive * arrive * (3 - 2 * arrive));
            // The torch lights the door below the dial (its brass flares white in the beam's middle), or the door as it opens.
            if (events.Held != null) events.Held.PointAt = logic.Now == SafeLogic.Step.Dial ? safe.Between : safe.Front;
            pinchPalm.gameObject.SetActive(!fist);
            fistPalm.gameObject.SetActive(fist);
            if (events.Eye == null || Tool.parent == null) return;
            var palm = fist ? fistPalm : pinchPalm;
            var hand = fist ? fistHand : pinchHand;
            var eye = events.Eye.transform;
            // The hands are drawn through a camera of their own angle (HauntedHeld): laid where the world's camera sees that spot.
            float scale = Mathf.Tan(HauntedHeld.HeldFovDeg * Mathf.Deg2Rad / 2) / Mathf.Tan(events.Eye.fieldOfView * Mathf.Deg2Rad / 2);
            Tool.localPosition = Vector3.zero;
            Tool.localRotation = Quaternion.identity;
            Tool.localScale = new Vector3(scale, scale, 1);
            palm.localPosition = eye.InverseTransformPoint(at);
            palm.localRotation = Quaternion.Inverse(eye.rotation) * turn;
            if (hand != null)
            {
                // On the wing the elbow stays put, low on your own side, and turning it rolls the forearm about its length (as
                // the clock's key); the fist on the handle reaches down, the forearm half its grip's way and half from your body.
                var way = fist ? (turn * HandleArm + safe.Root.TransformDirection(BodyArm)).normalized : safe.WingTurn(0) * PinchArm;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(at + way * ArmM)));
            }
        }
    }
}

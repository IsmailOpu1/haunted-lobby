using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// Feed the furnace, then the valve (T14, GDD 26.18): kneeling at the boiler's firebox, the scuttle of coal you brought
    /// is set down by it from your left hand. Hold the button on the door's bar and move the mouse right: the heavy door
    /// swings open on its hinge (on your right) and the banked fire may blow back at you. Your hand takes the scuttle by its
    /// bail to the mouth, leans its lip on the sill and takes the grip low behind: move the mouse up to lift it and the coal
    /// slides in; too fast and the fire chokes and smokes. Emptied, it is set back. With one only brought, fetch the other.
    /// Both burnt, push the door shut (mouse left), stand, and turn the valve's wheel hand over hand (mouse right opens it)
    /// until the needle sits in the green a while. The rules are FurnaceLogic's; this draws your hand and the furnace
    /// (through Furnace) and makes the sounds. One fist grip for all of it.
    /// </summary>
    public class FurnaceTask : HandsTask
    {
        /// <summary>Your eyes (the station's axes, three's): kneeling at the firebox, a little left of its middle; crouched to
        /// push the door shut, a little right; standing at the valve. Leaning in this far while you tip the coal.</summary>
        static readonly Vector3 KneelEye = new Vector3(-0.06f, 1.0f, 1.0f), ShutEye = new Vector3(0.1f, 1.02f, 1.02f), StandEye = new Vector3(0.27f, 1.5f, 1.12f);
        const float LeanInM = 0.06f, EyeFollowPerSec = 2.5f;
        /// <summary>The fist round the bail with the arm hanging at your side, and where a hand rests with nothing in it, from
        /// your eyes (right, up, forward).</summary>
        static readonly Vector3 HangAt = new Vector3(-0.24f, -0.8f, 0.05f), RestAt = new Vector3(-0.15f, -0.38f, 0.3f);
        /// <summary>The forearm's way from the fist grip, in the grip's frame (build_thing_grips.py prints it; Blender x, z, -y).</summary>
        static readonly Vector3 HandleArm = new Vector3(-0.2f, -0.11f, -0.97f).normalized;
        /// <summary>From your body (the station's axes: left, up, toward you): the forearm comes half its grip's way, half this.</summary>
        static readonly Vector3 BodyArm = new Vector3(-0.3f, -0.2f, -0.93f).normalized;
        const float ArmM = 0.3f, ForearmLong = 1f, FollowPerSec = 12;
        /// <summary>Brought in your hand, the scuttle is set down by the firebox in this long before you can take the door.</summary>
        const float SetDownSec = 1.1f;
        /// <summary>The view keeps turning to what you look at this long after it changes, while your eyes settle.</summary>
        const float FaceSettleSec = 1.6f;

        public readonly BoilerModel model;
        public readonly FurnaceLogic logic;
        readonly Furnace furnace;
        readonly HandsEvents events;
        readonly Transform palm;
        readonly RiggedHand hand;
        Vector3 at, eyeAt;
        Quaternion turn = Quaternion.identity;
        bool eyeSet;
        int beats, setting = -1;
        float setDown = 1, facing;
        FurnaceLogic.Step was;
        int lookingAt = -99;
        double time;

        public override string Hint
        {
            get
            {
                if (setDown < 1) return "You set the scuttle down by the furnace.";
                switch (logic.Now)
                {
                    case FurnaceLogic.Step.Open: return "Hold the mouse button on the door's handle and move the mouse right to swing it open.";
                    case FurnaceLogic.Step.Take: case FurnaceLogic.Step.Down: return "You take the scuttle to the fire.";
                    case FurnaceLogic.Step.Feed: return "Hold the mouse button and move the mouse up to tip the coal in. Slowly, or it smothers the fire.";
                    case FurnaceLogic.Step.More: return "The fire needs more coal: fetch another scuttle.";
                    case FurnaceLogic.Step.Shut: return "Hold the mouse button on the door's handle and move the mouse left to shut it.";
                    case FurnaceLogic.Step.Valve: return "Hold the mouse button on the wheel: move the mouse right to open the valve, left to close it. Keep the needle in the green.";
                    default: return "The boiler is settled.";
                }
            }
        }

        public FurnaceTask(BoilerModel m, HandsEvents e)
        {
            model = m;
            events = e;
            furnace = m.Fancy();
            logic = m.Kept ?? new FurnaceLogic(Heard, UnityEngine.Random.Range(0, int.MaxValue));
            logic.Rehear(Heard);
            m.Kept = logic;
            // The scuttle in your hand is set down by the firebox (a Wisp's are there already).
            int before = logic.Brought;
            logic.Bring(e.Brought, e.Need);
            if (logic.Brought == before + 1) { setting = logic.Brought - 1; setDown = 0; }
            Tool = new GameObject("Hand").transform;
            palm = new GameObject("Fist").transform;
            palm.SetParent(Tool, false);
            if (e.Held != null)
            {
                hand = e.Held.Work(Tool, Vector3.zero, BodyPose.Handle, palm);
                if (hand != null) { hand.ForearmLong = ForearmLong; hand.OwnColours(); }
            }
            was = logic.Now;
            at = FromEye(setting >= 0 ? HangAt : RestAt);
            turn = setting >= 0 ? furnace.HangTurn : RestTurn;
            Show(0);
            Look();
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return false; }
        public override bool Glows(string part) { return false; }
        public override int Beats { get { return beats; } }

        public override Dictionary<string, object> Shown
        {
            get
            {
                return new Dictionary<string, object>
                {
                    { "hatch", logic.Door }, { "step", (int)logic.Now }, { "brought", logic.Brought }, { "fed", logic.Fed },
                    { "take", logic.Take }, { "tilt", logic.Tilt }, { "coal", logic.Coal }, { "down", logic.Down }, { "flow", logic.Flow },
                    { "fire", logic.Fire }, { "fireTo", logic.FireTo }, { "choke", logic.Choke }, { "blowback", logic.Blowback },
                    { "wheel", logic.Wheel }, { "handDeg", logic.HandDeg }, { "regrip", logic.Regrip }, { "needle", logic.Needle },
                    { "set", setDown < 1 ? setDown : 1 }, { "chokes", logic.Chokes }, { "blowbacks", logic.Blowbacks }, { "bangs", logic.Bangs },
                };
            }
        }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) model.Kept = null;
            furnace.Rest(logic.Done ? null : logic);
            if (logic.Done) { furnace.Door(0); furnace.Valve(logic.Wheel, logic.Needle); furnace.Fire(logic.Fire, logic.FireTo, -1, -1); furnace.Scuttles(logic.Brought, logic.Fed, new Furnace.Moment { Worked = -1 }, 1); }
            if (hand != null) hand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "latch": TaskSounds.Play("fireLatch"); return;
                case "doorOpen": TaskSounds.Play("fireDoorOpen"); return;
                case "doorShut": TaskSounds.Play("fireDoorShut"); return;
                // The banked fire roaring out at the air: the ghost hears it.
                case "blowback": TaskSounds.Play("fireBlowback"); if (events.Shake != null) events.Shake(0.5f, 0.025f); if (events.Noise != null) events.Noise(); return;
                case "scuttleUp": TaskSounds.Play("scuttleUp"); return;
                case "scuttleDown": TaskSounds.Play("scuttleDown"); return;
                case "coalPour": TaskSounds.Play("coalPour"); return;
                case "coalStop": TaskSounds.Play("coalStop"); return;
                case "choke": TaskSounds.Play("fireChoke"); return;
                case "valve": TaskSounds.Play("valveTurn"); return;
                case "regrip": TaskSounds.Play("valveRegrip"); return;
                case "band": TaskSounds.Play("gaugeBand"); return;
                case "settled": TaskSounds.Play("boilerSettled"); return;
                // Past the red the boiler knocks and bangs: the ghost hears it.
                case "bang": TaskSounds.Play("boilerBang"); if (events.Shake != null) events.Shake(0.35f, 0.015f); if (events.Noise != null) events.Noise(); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            time += dt;
            if (setDown < 1)
            {
                // Setting the scuttle down: the fire burns on, the door waits.
                setDown = Mathf.Min(1, setDown + dt / SetDownSec);
                if (setDown >= 1) { TaskSounds.Play("scuttleDown"); beats++; }
                logic.Update(f.Dt, false, 0, 0);
            }
            else logic.Update(f.Dt, f.Holding, f.DragX, f.DragY);
            if (logic.Now != was) { beats++; was = logic.Now; }
            Show(dt);
            facing -= dt;
            Look();
            Eye(dt);
            Hand(dt);
        }

        void Show(float dt)
        {
            furnace.Door(logic.Door);
            furnace.Valve(logic.Wheel, logic.Needle);
            furnace.Fire(logic.Fire, logic.FireTo, logic.Blowback, logic.Choke);
            furnace.Update(dt, time, events.Eye);
        }

        /// <summary>What you look at: the door's handle, the scuttle, the mouth while you tip, the wheel and gauge.</summary>
        void Look()
        {
            if (events.Face == null) return;
            int on = setDown < 1 ? 0 : logic.Now == FurnaceLogic.Step.Valve || logic.Now == FurnaceLogic.Step.Done ? 3 : logic.Now == FurnaceLogic.Step.Feed ? 2 : logic.Now == FurnaceLogic.Step.Take || logic.Now == FurnaceLogic.Step.Down ? 1 : 4;
            if (on != lookingAt) { lookingAt = on; facing = FaceSettleSec; }
            if (facing <= 0) return;
            switch (on)
            {
                case 0: events.Face(Vector3.Lerp(furnace.Mouth, furnace.At(-0.36, 0.2, 0.8), 0.6f)); return;
                case 1: events.Face(Vector3.Lerp(furnace.Mouth, furnace.At(-0.4, 0.15, 0.75), 0.5f)); return;
                case 2: events.Face(Vector3.Lerp(furnace.Mouth, at, 0.4f)); return; // the mouth, and your hand on the scuttle's back
                case 3: events.Face(furnace.ValveView); return;
                default: events.Face(Vector3.Lerp(furnace.Mouth, furnace.BarAt(0), 0.5f)); return;
            }
        }

        Vector3 EyeWant()
        {
            var s = logic.Now;
            var e = s == FurnaceLogic.Step.Valve || s == FurnaceLogic.Step.Done ? StandEye : s == FurnaceLogic.Step.Shut ? ShutEye : KneelEye;
            float lean = s == FurnaceLogic.Step.Feed ? LeanInM : 0;
            return furnace.At(e.x, e.y, e.z - lean);
        }

        /// <summary>Your eyes kneel at the firebox, shift right to push the door shut, and stand for the valve.</summary>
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
            // Right, up and forward as you face the boiler (its Unity +z is away from you).
            return eye + furnace.Root.TransformDirection(v);
        }

        /// <summary>A hand resting before you: the knuckles forward, the palm in.</summary>
        Quaternion RestTurn { get { return furnace.Fist(furnace.Root.up); } }

        void Hand(float dt)
        {
            var moment = setDown < 1 ? furnace.SetDown(setting, setDown, FromEye(HangAt))
                : furnace.Pose(logic.Now, logic.Door, logic.Fed, logic.Take, logic.Tilt, logic.Down, logic.HandDeg, logic.Regrip, logic.Blowback, FromEye(RestAt), RestTurn);
            float k = 1 - Mathf.Exp(-FollowPerSec * dt);
            at = Vector3.Lerp(at, moment.Hand, k);
            turn = Quaternion.Slerp(turn, moment.Turn, k);
            // A scuttle in the hand hangs from the fist, so the two never part.
            if (moment.Worked >= 0 && Vector3.Distance(moment.Hand, at) < 0.3f) moment.Foot += at - moment.Hand;
            furnace.Scuttles(logic.Brought, logic.Fed, moment, logic.Coal);
            bool pouring = logic.Now == FurnaceLogic.Step.Feed && logic.Flow > 0;
            furnace.Pour(pouring ? logic.Flow / FurnaceLogic.N("coalPerSec") : 0, furnace.LipOf(moment));
            // The torch lights the work: the handle, the scuttle as it is moved, the mouth while you tip, the gauge at the valve.
            if (events.Held != null)
                events.Held.PointAt = logic.Now == FurnaceLogic.Step.Valve || logic.Now == FurnaceLogic.Step.Done ? furnace.ValveView
                    : logic.Now == FurnaceLogic.Step.Feed ? furnace.Mouth
                    : moment.Worked >= 0 ? furnace.ScuttleMiddle(moment)
                    : moment.Busy ? moment.Hand : furnace.Mouth;
            if (events.Eye == null || Tool.parent == null) return;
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
                // The forearm comes half the way the grip was made for and half from your body, so the wrist stays nearly straight.
                var way = (turn * HandleArm + furnace.Root.TransformDirection(BodyArm)).normalized;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(at + way * ArmM)));
            }
        }
    }
}

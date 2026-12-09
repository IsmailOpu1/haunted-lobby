using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// Restore the power (E1, GDD 26.18): standing at the lighting panel, your own left hand lays the fuse you brought in
    /// its tray. Hold the button on the main switch's lever and move the mouse down to pull it down (dead), up to put it up
    /// (live). Hold it on a fuse's knob and move the mouse down to draw it out of its clips: drawn with the lever up it arcs,
    /// a crack the ghost hears, and the hand starts back. Out, the hand turns it before your eyes: a whole one goes back,
    /// the burnt one to your bag. Hold the button on the empty clips (or the spare in the tray): the hand takes the spare
    /// and holds it at the clips; move the mouse up to push it home. Lever up with it home, the panel's lamp comes up. The
    /// rules are FusePanelLogic's; this draws your hand and the panel (through FusePanel) and makes the sounds. Two ways
    /// of holding: a fuse's knob pinched as a plug is (BodyPose.Plug), the lever's bar in a fist (BodyPose.Handle).
    /// </summary>
    public class FusePanelTask : HandsTask
    {
        /// <summary>Where your eyes are as you work (the station's axes, three's): a little right of the panel's middle, this
        /// far out from its face.</summary>
        const float EyeRightM = 0.05f, EyeOutM = 0.88f;
        /// <summary>From your eyes (right, up, forward as you face the panel): the bag at your hip, where the hand rests, and
        /// where a fuse is held to be looked at.</summary>
        static readonly Vector3 BagAt = new Vector3(-0.2f, -0.72f, 0.12f), RestAt = new Vector3(-0.12f, -0.42f, 0.32f), LookAt = new Vector3(-0.02f, -0.12f, 0.38f);
        /// <summary>The forearm's way from each grip, in the grip's frame (build_thing_grips.py prints it), and from your body
        /// the elbow's spot from your eyes (right, up, forward).</summary>
        static readonly Vector3 PlugArm = new Vector3(-0.27f, 0.47f, -0.84f).normalized, HandleArm = new Vector3(-0.2f, -0.11f, -0.97f).normalized;
        static readonly Vector3 ElbowAt = new Vector3(-0.2f, -0.45f, 0.2f);
        const float ArmM = 0.3f, ForearmLong = 1f, FollowPerSec = 12;
        /// <summary>An arc: the hand starts back this far and settles in this long; the view shakes so.</summary>
        const float FlinchM = 0.08f, FlinchSec = 0.4f;

        public readonly FusesModel model;
        public readonly FusePanelLogic logic;
        readonly FusePanel board;
        readonly HandsEvents events;
        readonly Transform plugPalm, fistPalm;
        readonly RiggedHand plugHand, fistHand;
        Vector3 at;
        Quaternion turn = Quaternion.identity;
        float eyeY, flinch, arrive;
        int beats, arcsSeen, flinchAt;
        FusePanelLogic.Step was;
        bool onLever;
        const float ArriveSec = 0.5f;

        public override string Hint
        {
            get
            {
                switch (logic.Now)
                {
                    case FusePanelLogic.Step.Stow: return "You lay the new fuse in the panel's tray.";
                    case FusePanelLogic.Step.Ready:
                        if (logic.Seated) return "Hold the mouse button on the lever and move the mouse up to put the power on.";
                        if (logic.Empty) return logic.Live ? "Pull the lever down first, or the new fuse will arc. Then hold the mouse button on the empty clips."
                            : "Hold the mouse button on the empty clips to take the new fuse from the tray.";
                        return logic.Live ? "Hold the mouse button on the lever and move the mouse down to cut the power. Then find the burnt fuse: hold one and move the mouse down to draw it."
                            : "Hold the mouse button on a fuse and move the mouse down to draw it out and look at it.";
                    case FusePanelLogic.Step.Inspect: return "You look at the fuse.";
                    case FusePanelLogic.Step.ToBag: return "It is burnt out: into your bag with it.";
                    case FusePanelLogic.Step.Back: return "It is whole: back it goes.";
                    case FusePanelLogic.Step.Take: return "You take the new fuse from the tray.";
                    case FusePanelLogic.Step.Fit: return "Keep holding and move the mouse up to push it home.";
                    case FusePanelLogic.Step.Power: return "The power comes up.";
                    default: return "The lighting is on.";
                }
            }
        }

        public FusePanelTask(FusesModel m, HandsEvents e)
        {
            model = m;
            events = e;
            board = m.Fancy();
            board.SetBlown(m.Blown);
            int fuses = (int)FusePanelLogic.N("fuses");
            if (m.Kept != null && m.Kept.Blown != m.Blown) m.Kept = null;
            // The first time, the fuse you brought comes out of your bag into the tray.
            logic = m.Kept ?? new FusePanelLogic(Heard, fuses, m.Blown, false);
            logic.Rehear(Heard);
            m.Kept = logic;
            logic.Begin();
            Parts.AddRange(m.Parts);
            Tool = new GameObject("Hand").transform;
            plugPalm = new GameObject("Plug grip").transform;
            plugPalm.SetParent(Tool, false);
            fistPalm = new GameObject("Fist").transform;
            fistPalm.SetParent(Tool, false);
            if (e.Held != null)
            {
                plugHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Plug, plugPalm);
                fistHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Handle, fistPalm);
                if (plugHand != null) { plugHand.ForearmLong = ForearmLong; plugHand.OwnColours(); }
                if (fistHand != null) { fistHand.ForearmLong = ForearmLong; fistHand.OwnColours(); }
            }
            if (e.Eye != null) eyeY = e.Eye.transform.position.y - board.Root.position.y;
            else eyeY = 1.55f;
            was = logic.Now;
            arcsSeen = logic.Arcs;
            at = FromEye(RestAt);
            turn = board.KnobTurn;
            Look();
            Show(0, new FusePanel.Moment { InHand = -1 });
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return logic.CanHold(part); }
        public override bool Glows(string part) { return false; }
        public override int Beats { get { return beats; } }

        int GoneBits { get { int bits = 0; for (int i = 0; i < logic.Gone.Length; i++) if (logic.Gone[i]) bits |= 1 << i; return bits; } }

        public override Dictionary<string, object> Shown
        {
            get
            {
                var d = new Dictionary<string, object>
                {
                    { "mains", logic.Lever }, { "step", (int)logic.Now }, { "blown", logic.Blown }, { "gone", GoneBits }, { "at", logic.At },
                    { "stow", logic.Stowing }, { "insp", logic.Inspect }, { "bag", logic.Bag }, { "back", logic.Back }, { "take", logic.Take },
                    { "tray", logic.InTray ? 1 : 0 }, { "push", logic.Push }, { "seated", logic.Seated ? 1 : 0 }, { "power", logic.Done ? 1 : logic.Power },
                    { "arcs", logic.Arcs },
                };
                for (int i = 0; i < logic.Drawn.Length; i++) d["f" + i] = logic.Drawn[i];
                return d;
            }
        }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) { model.Kept = null; model.Done = true; board.Lit(); }
            else board.Rest(logic, model.Blown);
            if (plugHand != null) plugHand.Drop();
            if (fistHand != null) fistHand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "tray": TaskSounds.Play("fuseTray"); return;
                case "trayDown": TaskSounds.Play("fuseTray"); return;
                case "grip": TaskSounds.Play("fuseGrip"); return;
                case "out": TaskSounds.Play("fuseOut"); return;
                case "burnt": TaskSounds.Play("fuseBurnt"); return;
                case "whole": TaskSounds.Play("fuseWhole"); return;
                case "bagged": TaskSounds.Play("bagIn"); return;
                case "home": TaskSounds.Play("fuseHome"); return;
                case "reach": TaskSounds.Play("fuseGrip"); return;
                case "takeNew": TaskSounds.Play("fuseGrip"); return;
                case "seated": TaskSounds.Play("fuseHome"); return;
                case "leverOff": TaskSounds.Play("leverOff"); return;
                case "leverOn": TaskSounds.Play("leverOn"); return;
                case "powerUp": TaskSounds.Play("powerUp"); return;
                // Live metal parted or met: a crack and a flash the ghost hears.
                case "arc": TaskSounds.Play("fuseArc"); if (events.Shake != null && !Options.Photosensitive) events.Shake(0.3f, 0.012f); if (events.Noise != null) events.Noise(); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            onLever = f.Holding && f.Held == "lever" && (logic.Now == FusePanelLogic.Step.Ready || logic.Now == FusePanelLogic.Step.Fit) && logic.Arc < 0;
            int at0 = logic.At >= 0 ? logic.At : logic.Blown;
            logic.Update(f.Dt, f.Holding ? f.Held : null, f.Holding, f.DragY);
            if (logic.Now != was) { beats++; was = logic.Now; Look(); }
            if (logic.Arcs != arcsSeen) { arcsSeen = logic.Arcs; flinch = 1; flinchAt = at0; }
            if (events.Lean != null) events.Lean(board.Root.TransformPoint(Shapes.P(EyeRightM, eyeY, -FusePanel.WallZ + EyeOutM)));
            var m = Moment();
            Hand(dt, m, f.Aim);
            Show(dt, m);
            // The torch on the fuse turned before your eyes; else on the panel, so it stays lit as the hand goes to the bag.
            if (events.Held != null) events.Held.PointAt = logic.Now == FusePanelLogic.Step.Inspect ? at : m.Busy ? Vector3.Lerp(board.Middle, at, 0.3f) : board.Middle;
        }

        FusePanel.Moment Moment()
        {
            var look = FromEye(LookAt);
            var lookTurn = Quaternion.LookRotation((board.Root.forward + Vector3.up * 0.8f).normalized, -board.Root.forward);
            int k = logic.At;
            double drawn = k >= 0 ? logic.Drawn[k] : 0;
            return board.Pose(logic.Now, logic.Lever, onLever, k, drawn, logic.Stowing, logic.Inspect, logic.Bag, logic.Back, logic.Take, logic.Push, logic.Power,
                look, lookTurn, FromEye(RestAt), RestTurn, FromEye(BagAt));
        }

        void Show(float dt, FusePanel.Moment m)
        {
            // What the hand holds is drawn where the hand is, so the two never part.
            var held = m;
            held.Hand = at;
            held.Turn = turn;
            board.Set(logic.Lever, logic.Drawn, logic.Gone, logic.Seated, logic.InTray, held, logic.Done ? 1 : logic.Power, logic.Arc, flinchAt);
        }

        /// <summary>Look at the panel; at a fuse before your eyes; at the row as the new one goes in.</summary>
        void Look()
        {
            if (events.Face == null) return;
            switch (logic.Now)
            {
                case FusePanelLogic.Step.Inspect: case FusePanelLogic.Step.ToBag: case FusePanelLogic.Step.Back: events.Face(Vector3.Lerp(board.Row, FromEye(LookAt), 0.7f)); return;
                case FusePanelLogic.Step.Stow: case FusePanelLogic.Step.Take: events.Face(Vector3.Lerp(board.Tray, board.Row, 0.4f)); return;
                default: events.Face(Vector3.Lerp(board.Middle, board.Row, 0.2f)); return;
            }
        }

        Vector3 FromEye(Vector3 v)
        {
            var eye = events.Eye != null ? events.Eye.transform.position : board.Root.TransformPoint(Shapes.P(EyeRightM, eyeY, -FusePanel.WallZ + EyeOutM));
            // Right, up and forward as you face the panel (the station's Unity +z is toward it).
            return eye + board.Root.TransformDirection(v);
        }

        /// <summary>A hand resting before you: pinched fingers toward the panel.</summary>
        Quaternion RestTurn { get { return board.KnobTurn * Quaternion.Euler(20, 0, 0); } }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        void Hand(float dt, FusePanel.Moment m, string aim)
        {
            var to = m.Hand;
            var toTurn = m.Turn;
            // Waiting, the hand comes over what the crosshair is on, ready to take it.
            if (!m.Busy && logic.Now == FusePanelLogic.Step.Ready)
            {
                if (aim == "lever") { to = board.Bar(logic.Lever) + board.Out * 0.04f; toTurn = board.BarFist(logic.Lever); }
                else if (aim != null && aim.StartsWith("fuse:") && logic.CanHold(aim)) { to = board.Knob(int.Parse(aim.Substring(5)), 0) + board.Out * 0.03f; toTurn = board.KnobTurn; }
            }
            bool fist = m.OnLever || !m.Busy && aim == "lever" && logic.Now == FusePanelLogic.Step.Ready;
            float k = m.Busy ? 1 - Mathf.Exp(-FollowPerSec * 2 * dt) : 1 - Mathf.Exp(-FollowPerSec * dt);
            at = Vector3.Lerp(at, to, k);
            turn = Quaternion.Slerp(turn, toTurn, k);
            if (flinch > 0)
            {
                flinch = Mathf.Max(0, flinch - dt / FlinchSec);
                float kick = Mathf.Sin(Mathf.PI * Mathf.Pow(1 - flinch, 0.6f)) * FlinchM;
                at += board.Out * kick + Vector3.down * kick * 0.3f;
            }
            arrive = Mathf.Min(1, arrive + dt / ArriveSec);
            if (arrive < 1) at = Vector3.Lerp(FromEye(RestAt), at, Ease(arrive));
            plugPalm.gameObject.SetActive(!fist);
            fistPalm.gameObject.SetActive(fist);
            if (events.Eye == null || Tool.parent == null) return;
            var palm = fist ? fistPalm : plugPalm;
            var hand = fist ? fistHand : plugHand;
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
                                // The forearm runs back toward your elbow, low on your left (mostly toward the eye, so the hands' wider drawing
                // never flattens it), turned a little the way the grip was made for so the wrist stays straight.
                var way = ((FromEye(ElbowAt) - at).normalized + turn * (fist ? HandleArm : PlugArm) * 0.4f).normalized;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(at + way * ArmM)));
            }
        }
    }
}

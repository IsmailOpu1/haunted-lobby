using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// Water the dead roses (T5, GDD 26.18): standing at the potting bench, your left hand takes the zinc bucket you fetched
    /// out of your bag, sets it on the bench and slides it under the pump's spout, lays its bail down and takes the pump's
    /// lever. Hold the button and work the mouse down and up: the first strokes only cough, then each stroke down gushes
    /// water into the bucket; too quick and the pump loses its prime. Full, the hand lifts it by its bail and carries it
    /// over the pots: move the mouse along, and up to roll your wrist so the bucket tips and pours over its rim. Dry soil
    /// drinks slowly: pour too fast and the water stands and runs over the pot's rim. The rules are WaterRosesLogic's; this
    /// draws your hand, the bucket and the water (through PottingBench) and makes the sounds. One fist grip for all of it.
    /// </summary>
    public class WaterRosesTask : HandsTask
    {
        /// <summary>Your eyes as you stand at the bench (its axes, three's): this high, this far out from its front, and along
        /// it at the work (the pump while pumping, the pot while pouring) less this much; leaning in this far as you work.</summary>
        const float EyeUpM = 1.52f, EyeOutM = 0.36f, EyeLeftOfWorkM = 0.16f, LeanInM = 0.06f, EyeFollowPerSec = 3;
        const float BenchFrontZ = 0.25f;
        /// <summary>The bag, and where the hand waits before it starts, from your eyes (right, up, forward).</summary>
        static readonly Vector3 BagAt = new Vector3(-0.2f, -0.72f, 0.18f), RestAt = new Vector3(-0.15f, -0.42f, 0.32f);
        /// <summary>The forearm's way from the fist grip, in the grip's frame (build_thing_grips.py prints it; Blender x, z, -y).</summary>
        static readonly Vector3 HandleArm = new Vector3(-0.2f, -0.11f, -0.97f).normalized;
        /// <summary>From your body (the bench's axes: left, up, toward you): the forearm comes half its grip's way, half this.</summary>
        static readonly Vector3 BodyArm = new Vector3(-0.3f, -0.2f, -0.93f).normalized;
        const float ArmM = 0.3f, ForearmLong = 1f, ArriveSec = 0.5f, FollowPerSec = 14, LeverFollowPerSec = 14;
        /// <summary>The water from the spout shows this long after the last gush; a pour this thick at the most.</summary>
        const float GushShowSec = 0.35f;

        public readonly RosesModel model;
        public readonly WaterRosesLogic logic;
        readonly PottingBench bench;
        readonly HandsEvents events;
        readonly Transform palm;
        readonly RiggedHand hand;
        Vector3 at;
        Quaternion turn = Quaternion.identity;
        Vector3 eyeAt;
        float arrive, gushLeft, leverShown;
        double waterWas;
        int beats;
        bool eyeSet;
        WaterRosesLogic.Step was;
        int lookingAt = -99;
        float facing;
        /// <summary>The view keeps turning to what you look at this long after it changes, while your eyes settle.</summary>
        const float FaceSettleSec = 1.6f;

        public override string Hint
        {
            get
            {
                switch (logic.Now)
                {
                    case WaterRosesLogic.Step.FromBag: case WaterRosesLogic.Step.Place: return "You set the bucket under the pump's spout.";
                    case WaterRosesLogic.Step.Pump: return logic.Primed ? "Hold the mouse button and move the mouse down and up to pump. Not too quickly, or it loses its prime." : "Hold the mouse button and move the mouse down and up to pump. It coughs until it catches.";
                    case WaterRosesLogic.Step.Lift: case WaterRosesLogic.Step.Back: return "You take the bucket by its bail.";
                    case WaterRosesLogic.Step.Pour: return "Hold the mouse button: move the mouse along to a pot, and up to tip the bucket. Dry soil drinks slowly.";
                    default: return "The roses have had their water. You put the bucket back in your bag.";
                }
            }
        }

        public WaterRosesTask(RosesModel m, HandsEvents e)
        {
            model = m;
            events = e;
            bench = m.Fancy();
            logic = m.Kept ?? new WaterRosesLogic(Heard, PottingBench.PourStartU, PottingBench.PotU);
            logic.Rehear(Heard);
            m.Kept = logic;
            Tool = new GameObject("Hand").transform;
            palm = new GameObject("Fist").transform;
            palm.SetParent(Tool, false);
            if (e.Held != null)
            {
                hand = e.Held.Work(Tool, Vector3.zero, BodyPose.Handle, palm);
                if (hand != null) { hand.ForearmLong = ForearmLong; hand.OwnColours(); }
            }
            was = logic.Now;
            waterWas = logic.Water;
            leverShown = (float)logic.Lever;
            at = FromEye(RestAt);
            turn = bench.Fist(bench.Right);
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
                var d = new Dictionary<string, object>
                {
                    { "pump", logic.Lever }, { "step", (int)logic.Now }, { "bag", logic.Bag }, { "place", logic.Place }, { "lift", logic.Lift },
                    { "water", logic.Water }, { "u", logic.U }, { "tilt", logic.Tilt }, { "flow", logic.Flow }, { "primed", logic.Primed ? 1 : 0 },
                    { "strokes", logic.Strokes }, { "coughs", logic.Coughs }, { "spills", logic.Spills },
                };
                for (int i = 0; i < logic.Soak.Length; i++) { d["s" + i] = logic.Soak[i]; d["p" + i] = logic.Pool[i]; }
                return d;
            }
        }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) model.Kept = null;
            bench.Rest(logic);
            if (hand != null) hand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "bucketDown": TaskSounds.Play("bucketDown"); return;
                case "bucketUp": TaskSounds.Play("bucketUp"); return;
                case "cough": TaskSounds.Play("pumpCough"); return;
                case "primed": TaskSounds.Play("pumpPrimed"); return;
                case "gush": TaskSounds.Play("pumpGush"); return;
                case "losePrime": TaskSounds.Play("pumpLosePrime"); return;
                case "leverUp": TaskSounds.Play("pumpLever"); return;
                case "pourStart": TaskSounds.Play("pourStart"); return;
                case "pourStop": TaskSounds.Play("pourStop"); return;
                // Water over a pot's rim splatters on the flagstones: the ghost hears it.
                case "spill": TaskSounds.Play("waterSpill"); if (events.Noise != null) events.Noise(); return;
                case "soaked": TaskSounds.Play("soilSoaked"); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            logic.Update(f.Dt, f.Holding, f.DragX, f.DragY);
            if (logic.Now != was) { beats++; was = logic.Now; }
            // A gush shows the water falling from the spout a moment.
            if (logic.Water > waterWas + 1e-6 && logic.Now == WaterRosesLogic.Step.Pump) gushLeft = GushShowSec;
            waterWas = logic.Water;
            gushLeft = Mathf.Max(0, gushLeft - dt);
            Show(dt);
            facing -= dt;
            Look();
            Eye(dt);
            Hand(dt);
        }

        /// <summary>The lever, the bucket, the water and the soil as they are now.</summary>
        void Show(float dt)
        {
            leverShown = dt <= 0 ? (float)logic.Lever : Mathf.Lerp(leverShown, (float)logic.Lever, 1 - Mathf.Exp(-LeverFollowPerSec * dt));
            bench.Lever(leverShown);
            double need = WaterRosesLogic.N("soakNeed"), poolMax = WaterRosesLogic.N("poolMax");
            for (int i = 0; i < logic.Soak.Length; i++) bench.Soil(i, logic.Soak[i] / need, logic.Pool[i] / poolMax);
        }

        /// <summary>What you look at: the pump while the bucket is under it, the pot under the bucket's lip while pouring.</summary>
        void Look()
        {
            if (events.Face == null) return;
            int on = logic.Now == WaterRosesLogic.Step.Pour ? Mathf.Clamp(Nearest(logic.U), 0, PottingBench.PotU.Length - 1) : logic.Now == WaterRosesLogic.Step.ToBag || logic.Now == WaterRosesLogic.Step.Done ? -2 : -1;
            if (on != lookingAt) { lookingAt = on; facing = FaceSettleSec; }
            if (facing <= 0) return;
            events.Face(on >= 0 ? Vector3.Lerp(bench.Pot(on), bench.Middle, 0.25f) + bench.Up * 0.12f : on == -1 ? bench.PumpMiddle : bench.Middle);
        }

        static int Nearest(double u)
        {
            int best = 0;
            for (int i = 1; i < PottingBench.PotU.Length; i++) if (System.Math.Abs(PottingBench.PotU[i] - u) < System.Math.Abs(PottingBench.PotU[best] - u)) best = i;
            return best;
        }

        /// <summary>Where along the bench the work is now (the pump, or the bucket's lip as it is carried).</summary>
        double WorkX
        {
            get
            {
                switch (logic.Now)
                {
                    case WaterRosesLogic.Step.Pour: case WaterRosesLogic.Step.ToBag: case WaterRosesLogic.Step.Done: return logic.U;
                    case WaterRosesLogic.Step.Lift: return Mathf.Lerp(PottingBench.PumpX + 0.2f, (float)logic.U, (float)logic.Lift);
                    default: return PottingBench.PumpX + 0.2f;
                }
            }
        }

        /// <summary>Your eyes step along the bench with the work and lean in over it while you hold.</summary>
        void Eye(float dt)
        {
            float lean = logic.Now == WaterRosesLogic.Step.Pump || logic.Now == WaterRosesLogic.Step.Pour ? 1 : 0;
            var want = bench.At(WorkX - EyeLeftOfWorkM, EyeUpM, BenchFrontZ + EyeOutM - lean * LeanInM);
            if (!eyeSet) { eyeAt = want; eyeSet = true; }
            eyeAt = Vector3.Lerp(eyeAt, want, 1 - Mathf.Exp(-EyeFollowPerSec * dt));
            if (events.Lean != null) events.Lean(eyeAt);
        }

        Vector3 FromEye(Vector3 v)
        {
            var eye = events.Eye != null ? events.Eye.transform.position : bench.At(PottingBench.PumpX + 0.2f - EyeLeftOfWorkM, EyeUpM, BenchFrontZ + EyeOutM);
            // Right, up and forward as you face the bench (its Unity +z is away from you).
            return eye + bench.Root.TransformDirection(v);
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        void Hand(float dt)
        {
            var moment = bench.Pose(logic.Now, logic.Bag, logic.Place, logic.Lift, logic.U, logic.Tilt, FromEye(BagAt), FromEye(RestAt));
            float k = 1 - Mathf.Exp(-FollowPerSec * dt);
            at = Vector3.Lerp(at, moment.Hand, k);
            turn = Quaternion.Slerp(turn, moment.Turn, k);
            arrive = Mathf.Min(1, arrive + dt / ArriveSec);
            if (arrive < 1) at = Vector3.Lerp(FromEye(RestAt), at, Ease(arrive));
            // The bucket hangs from the fist when it is in the hand, so the two never part.
            var ears = moment.Ears + (at - moment.Hand) * (moment.Bucket && Vector3.Distance(moment.Ears, moment.Hand) < 0.3f && logic.Bucket == 2 ? 1 : 0);
            bench.SetBucket(moment.Bucket, ears, moment.Tip, moment.BailDeg, logic.Water);
            double flowMax = WaterRosesLogic.N("flowPerSec");
            bench.Streams(gushLeft > 0, gushLeft / GushShowSec, logic.Flow > 0, (float)(logic.Flow / flowMax));
            if (events.Held != null) events.Held.PointAt = logic.Now == WaterRosesLogic.Step.Pour ? bench.Lip : logic.Now == WaterRosesLogic.Step.Pump ? bench.SpoutLip : bench.Middle;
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
                var way = (turn * HandleArm + bench.Root.TransformDirection(BodyArm)).normalized;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(at + way * ArmM)));
            }
        }
    }
}

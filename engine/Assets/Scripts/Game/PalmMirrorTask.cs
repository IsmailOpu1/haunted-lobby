using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new mirror (GDD 26.18): your own bare palm on the fogged glass, your own reflection behind it. Its rules
    /// are WipeLogic's; this draws the hand, the fog and the reflection, and makes the sounds.
    /// </summary>
    public class PalmMirrorTask : HandsTask
    {
        /// <summary>You lean in to it: your eyes come this near the glass, at this height over its middle, and go a little with your hand.</summary>
        const float EyeM = 0.74f, EyeUpM = 0.1f, EyeSide = 0.3f, EyeUpDown = 0.24f, DrawnM = 0.48f, DrawnUpM = 0.12f;
        /// <summary>Off the glass the hand waits this far from it, lower, and tipped back.</summary>
        const float OffM = 0.09f, OffLowM = 0.04f, OffTipDeg = 16, PressPerSec = 9, RaiseSec = 0.5f, RaiseM = 0.34f;
        /// <summary>The fingers lean this far in toward the middle, and trail behind the way the hand goes (degrees).</summary>
        const float FingersIn = 16, FingersOut = 12, TrailDeg = 14, TrailMps = 0.6f;
        /// <summary>Where the elbow is, from your eyes: right, up, forward.</summary>
        static readonly Vector3 Elbow = new Vector3(-0.32f, -0.56f, 0.16f);
        const float RubVolume = 0.5f, SqueakEverySec = 0.28f, SqueakMps = 0.22f;
        public readonly MirrorModel model;
        public readonly WipeLogic logic;
        readonly FoggedGlass fog;
        /// <summary>Where the hand lies, in a space as wide as the world is seen (Hand).</summary>
        readonly Transform palm;
        readonly MirrorSelf self;
        readonly RiggedHand hand;
        readonly HandsEvents events;
        readonly AudioSource rub;
        const float TurnShare = 0.85f, TurnPerSec = 10;
        static float TurnPerFrame(float dt) { return 1 - Mathf.Exp(-TurnPerSec * dt); }
        float turned, pressed, raised, trail, squeakWait;
        int changes = -1;
        double lastDir;
        bool was;

        public override string Hint { get { return "Hold the mouse button and move the mouse to wipe the fog off with your hand. Wipe steadily: rubbing fast only smears it."; } }

        public PalmMirrorTask(MirrorModel m, HandsEvents e)
        {
            model = m;
            events = e;
            fog = m.Fancy();
            logic = m.Kept ?? new WipeLogic();
            Tool = new GameObject("Palm").transform;
            palm = new GameObject("Palm").transform;
            palm.SetParent(Tool, false);
            if (e.Held != null) hand = e.Held.Work(Tool, Vector3.zero, "glass", palm);
            if (hand != null) hand.OwnColours();
            string who = e.Character != null ? e.Character() : null;
            self = string.IsNullOrEmpty(who) ? null : MirrorSelf.Make(fog, who);
            if (self != null) self.Lunged = () => { logic.Starts++; if (events.Shake != null) events.Shake(0.5f, 0.03f); };
            rub = TaskSounds.Loop("rub");
            fog.Show(logic.Fog);
            if (events.Face != null) events.Face(fog.Glass.position);
        }

        public override bool Done { get { return logic.Done && (self == null || !self.Wrong); } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return false; }
        public MirrorSelf Self { get { return self; } }

        public override Dictionary<string, object> Shown
        {
            get { return new Dictionary<string, object> { { "wiping", logic.On }, { "u", logic.ShareU }, { "v", logic.ShareV }, { "starts", logic.Starts }, { "fog", logic.Coarse() } }; }
        }

        public override void Leave()
        {
            logic.Left();
            model.Kept = logic.Done ? null : logic;
            if (logic.Done) fog.Mist();
            if (hand != null) hand.Drop();
            if (self != null) self.Destroy();
            Object.Destroy(rub.gameObject);
            if (events.Lean != null) events.Lean(null);
        }

        FacePoint OnGlass(Ray ray)
        {
            var plane = new UnityEngine.Plane(fog.Glass.forward, fog.Glass.position);
            if (!plane.Raycast(ray, out float enter)) return null;
            var at = fog.Glass.InverseTransformPoint(ray.GetPoint(enter));
            return new FacePoint(at.x, at.y);
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            logic.Update(f.Dt, f.Holding && !logic.On ? OnGlass(f.Ray) : null, f.Holding, f.DragX, f.DragY);
            float moved = Mathf.Sqrt((float)(logic.MovedU * logic.MovedU + logic.MovedV * logic.MovedV));
            if (logic.On) fog.Wiped((float)logic.U, (float)logic.V, moved, (float)HandsConfig.N("wipe", "brushXM"), (float)HandsConfig.N("wipe", "brushYM"));
            if (logic.Changes != changes) { changes = logic.Changes; fog.Show(logic.Fog); }
            Sound(dt, moved);
            Lean();
            Hand(dt);
            Reflect(dt);
        }

        /// <summary>Wet skin on glass: a soft rub as fast as the hand, and a squeak where it turns back.</summary>
        void Sound(float dt, float moved)
        {
            float pace = (float)logic.Pace, most = (float)HandsConfig.N("wipe", "maxMPerSec");
            rub.volume = Mathf.MoveTowards(rub.volume, logic.On ? RubVolume * Mathf.Clamp01(pace / most) * TaskSounds.Out : 0, dt * 4);
            rub.pitch = 0.8f + 0.5f * Mathf.Clamp01(pace / (most * 1.6f));
            squeakWait -= dt;
            if (logic.On && !was) TaskSounds.Play("palmOn");
            was = logic.On;
            if (!logic.On || moved <= 0) return;
            double dir = System.Math.Atan2(logic.MovedV, logic.MovedU), turned = System.Math.Abs(System.Math.Atan2(System.Math.Sin(dir - lastDir), System.Math.Cos(dir - lastDir)));
            if (pace > SqueakMps && squeakWait <= 0 && (turned > 1.1 || logic.Smearing))
            {
                squeakWait = SqueakEverySec * (logic.Smearing ? 1 : 1.6f);
                TaskSounds.PlayPitched("squeak", (logic.Smearing ? 0.7f : 0.4f) * Mathf.Clamp01(pace / most), 0.85f + 0.4f * (float)Random() + (logic.Smearing ? 0.25f : 0));
            }
            lastDir = dir;
        }

        void Lean()
        {
            if (events.Lean == null) return;
            var g = fog.Glass;
            // When it stops copying you, you cannot help but look closer.
            float near = self != null ? self.Draws : 0;
            var at = new Vector3((float)logic.U * EyeSide, EyeUpM + (float)logic.V * EyeUpDown, EyeM);
            at = Vector3.Lerp(at, new Vector3(0, DrawnUpM, DrawnM), near);
            events.Lean(g.position - g.forward * at.z + g.right * at.x + g.up * at.y);
        }

        Vector3 Palm(float off)
        {
            var g = fog.Glass;
            return g.position + g.right * (float)logic.U + g.up * ((float)logic.V - OffLowM * off) - g.forward * (OffM * off + 0.004f);
        }

        /// <summary>The fingers point up and a little in, and trail behind the hand.</summary>
        Quaternion Turn(float off)
        {
            var g = fog.Glass;
            float lean = Mathf.Lerp(FingersIn, -FingersOut, ((float)logic.ShareU + 1) / 2);
            // As the reflection has it: low on the glass a hand lies more on its side.
            if (self != null && !self.Wrong) turned = Mathf.Lerp(turned, self.PalmTurn * TurnShare, TurnPerFrame(Time.deltaTime));
            lean = (self != null ? turned : lean) + trail;
            var up = Quaternion.AngleAxis(lean, -g.forward) * g.up;
            return Quaternion.AngleAxis(OffTipDeg * off, g.right) * Quaternion.LookRotation(up, -g.forward);
        }

        void Hand(float dt)
        {
            pressed = Mathf.MoveTowards(pressed, logic.On ? 1 : 0, dt * PressPerSec);
            raised = Mathf.MoveTowards(raised, 1, dt / RaiseSec);
            float want = logic.On && dt > 0 ? -TrailDeg * Mathf.Clamp((float)(logic.MovedU / dt) / TrailMps, -1, 1) : 0;
            trail = Mathf.Lerp(trail, want, 1 - Mathf.Exp(-9 * dt));
            if (events.Eye == null || Tool.parent == null) return;
            float off = 1 - pressed * pressed * (3 - 2 * pressed), low = 1 - raised * raised * (3 - 2 * raised);
            var eye = events.Eye.transform;
            // The hands are drawn through a camera of their own angle (HauntedHeld): laid where the world's camera sees that spot.
            var at = eye.InverseTransformPoint(Palm(off)) + Vector3.down * (RaiseM * low);
            float k = Mathf.Tan(HauntedHeld.HeldFovDeg * Mathf.Deg2Rad / 2) / Mathf.Tan(events.Eye.fieldOfView * Mathf.Deg2Rad / 2);
            Tool.localPosition = Vector3.zero;
            Tool.localRotation = Quaternion.identity;
            Tool.localScale = new Vector3(k, k, 1);
            palm.localPosition = at;
            palm.localRotation = Quaternion.Inverse(eye.rotation) * Turn(off);
            if (hand != null) hand.Forearm(Tool.TransformPoint(Elbow));
        }

        public override void LateUpdate(float dt) { if (self != null) self.LateUpdate(dt); }

        void Reflect(float dt)
        {
            if (self == null || events.Eye == null) return;
            bool may = events.MayScare == null || events.MayScare();
            if (!may) self.Calm();
            if (!logic.Asked && logic.On && logic.ClearPct >= HandsConfig.N("wipe", "scareAtPct") && may)
            {
                bool comes = events.AlwaysScare || Random() < HandsConfig.N("wipe", "scareChance");
                if (!comes || (events.TakeScare != null && events.TakeScare()))
                {
                    logic.Asked = true;
                    if (comes) self.GoWrong();
                }
                else if (!Scares.On) logic.Asked = true;
            }
            var eye = events.Eye.transform;
            float toward = Vector3.Dot(eye.forward, (fog.Glass.position - eye.position).normalized);
            float lit = events.Beam != null ? events.Beam() * Mathf.Clamp01((toward - 0.6f) / 0.3f) : 0;
            float pitch = Mathf.Asin(Mathf.Clamp(eye.forward.y, -1, 1)) * Mathf.Rad2Deg;
            self.Update(eye.position, events.FloorY != null ? events.FloorY() : eye.position.y - 1.6f, Palm(1 - pressed), logic.On, pitch, lit, dt);
        }
    }
}

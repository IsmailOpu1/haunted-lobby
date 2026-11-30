using System;
using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// What a player's body does over its walking clips (docs/plans/tasks-v2.md section 5.1): the head and
    /// back follow the look, the right hand points the torch, the left holds the lighter and works with it.
    /// Run after the clips have posed the bones (RemotePlayers.LateUpdate): every clip sets every bone, so
    /// nothing is left over from the frame before. Only a look: it decides nothing. Every joint stays inside
    /// what a person's can do, and those limits come before where a hand should be.
    /// </summary>
    public class BodyPose
    {
        /// <summary>What the body should be doing; the pose eases toward it.</summary>
        public struct Wanted
        {
            /// <summary>Standing, crouching or walking: not down, dead or hiding.</summary>
            public bool Up;
            public bool Torch, TorchOn, Lighter;
            /// <summary>Where they look, from the server: the body's facing and the eye's pitch (up is positive).</summary>
            public Quaternion Facing;
            public float PitchDeg;
            /// <summary>Holding the lighter to something: the top of its wick goes here.</summary>
            public bool Work;
            public Vector3 At;
            /// <summary>The lighter's lid: open, the thumb goes to the wheel; on a strike past it; then off it.</summary>
            public bool Open, Settled;
            public int Strikes;
        }

        [Serializable] class Bone { public string name = ""; public float[] r = null; }
        [Serializable] class Grip { public string name = ""; public float perM = 100; public float[] at = null, turn = null; public Bone[] bones = null; }
        [Serializable] class Grips { public Grip[] grips = null; }

        /// <summary>A grip on one hand: each finger's turn, and where the thing lies in the hand bone.</summary>
        class Hold
        {
            public Vector3 At;
            public Quaternion Turn;
            public float PerM;
            public readonly Dictionary<Transform, Quaternion> Fingers = new Dictionary<Transform, Quaternion>();
        }

        /// <summary>A person's limits (degrees). What is wanted of a joint past these is not done.</summary>
        public const float WristFlexMax = 45, WristSideMax = 26, ForearmTwistMax = 75, ElbowMin = 6, ElbowMax = 140;
        /// <summary>Share of a turn of the hand that the forearm takes, as its two bones cross.</summary>
        const float ForearmShare = 0.55f;

        class Arm
        {
            public Transform Upper, Fore, Hand;
            public readonly List<Transform> Fingers = new List<Transform>();
            public float Side;
            public Quaternion UpperRest, ForeRest, HandRest;
            public Vector3 UpperDir, ForeDir, Hinge, Palm;
            public float UpperLen, ForeLen, Reach;
            /// <summary>The free turns, kept from frame to frame so the arm never jumps: round the thing's axis, and the elbow's.</summary>
            public float Roll, Swivel;
            public bool Known;
            /// <summary>What the character's own model carries in this hand (the detective's glass): put away while it holds something.</summary>
            public readonly List<GameObject> Own = new List<GameObject>();
        }

        struct Solved { public Quaternion Upper, Fore, Hand; public float Cost, Flex, SideBend, Twist, Elbow; public Vector3 Wrist; }

        readonly Transform root, spine, spine1, spine2, neck, head;
        readonly Quaternion headRest;
        readonly Arm left, right;
        /// <summary>How much further out the right arm hangs: past a bag on that hip.</summary>
        readonly float aside;
        /// <summary>How much further out the left hand carries: clear of what hangs on the chest (m).</summary>
        readonly float chest;
        readonly List<HandProps> props = new List<HandProps>();
        readonly Dictionary<string, Hold> holds = new Dictionary<string, Hold>();

        float up, aim, carry, work, gripRight, gripLeft, thumb, struck, pitch, lean;
        int strikesSeen = -1;
        float strikeAge = 9;
        Vector3 at;
        bool atKnown, torchKnown;
        float torchPitch, torchTurn;

        /// <summary>The way the torch's light goes: along the look, or at work onto the work.</summary>
        public Quaternion Beam;

        /// <summary>The torch in the right hand and the lighter in the left hang from these.</summary>
        public readonly Transform TorchAt, LighterAt;

        /// <summary>The share of the working pose the body has taken: 0 carrying, 1 at it.</summary>
        public float Working { get { return Ease(work); } }
        public bool HoldsTorch { get { return gripRight > 0.01f; } }
        public bool HoldsLighter { get { return gripLeft > 0.01f; } }
        /// <summary>The arm is out straight and the hand is still short of where it should be.</summary>
        public bool Short;
        /// <summary>A strike was just shown: the lighter's wheel turns.</summary>
        public bool StruckNow;

        public static BodyPose Make(Transform root, string character)
        {
            var text = Resources.Load<TextAsset>("Things/body_" + character);
            if (text == null) { Debug.LogWarning("No body grips for " + character); return null; }
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("mixamorig:")) bones[t.name.Substring(10)] = t;
            return bones.ContainsKey("LeftHandThumb1") && bones.ContainsKey("RightHandThumb1") ? new BodyPose(root, character, bones, JsonUtility.FromJson<Grips>(text.text)) : null;
        }

        /// <summary>Made while the body still stands in its rest pose, arms out, before any clip.</summary>
        BodyPose(Transform root, string character, Dictionary<string, Transform> bones, Grips list)
        {
            // Low's copies have these joined into the body: told by who it is.
            if (character == "journalist") aside = SatchelAside;
            if (character == "photographer") { aside = CameraAside; chest = CameraChestM; }
            this.root = root;
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var p = new HandProps(r);
                if (p.Has != 0) props.Add(p);
            }
            spine = bones["Spine"];
            spine1 = bones["Spine1"];
            spine2 = bones["Spine2"];
            neck = bones["Neck"];
            head = bones["Head"];
            headRest = Quaternion.Inverse(root.rotation) * head.rotation;
            right = MakeArm(bones, "Right", 1);
            left = MakeArm(bones, "Left", -1);
            foreach (var g in list.grips)
            {
                bool mirrored = g.name != "torch";
                // glTF's axes in Unity's (x turned round), and for the left hand mirrored: x turned round again.
                var h = new Hold { PerM = g.perM, At = new Vector3(-g.at[0], g.at[1], g.at[2]), Turn = new Quaternion(g.turn[0], -g.turn[1], -g.turn[2], g.turn[3]) };
                if (mirrored)
                {
                    h.At = Mirror(h.At);
                    h.Turn = Mirror(h.Turn);
                }
                foreach (var b in g.bones)
                {
                    if (b.name == "RightHand") continue;
                    var gripped = new Quaternion(b.r[0], -b.r[1], -b.r[2], b.r[3]);
                    if (!mirrored) { h.Fingers[bones[b.name]] = gripped; continue; }
                    // The left hand's rest is not quite the right's mirrored: what is mirrored is the bend from rest.
                    var mine = bones[b.name.Replace("Right", "Left")];
                    h.Fingers[mine] = mine.localRotation * Mirror(Quaternion.Inverse(bones[b.name].localRotation) * gripped);
                }
                holds[g.name] = h;
            }
            // A left hand's bones are not just its right's: the lighter goes where, on the whole, its fingers are.
            FitLeft(bones, list);
            TorchAt = Place("Torch in hand", right.Hand, holds["torch"]);
            LighterAt = Place("Lighter in hand", left.Hand, holds["hold"]);
        }

        void FitLeft(Dictionary<string, Transform> bones, Grips list)
        {
            var was = new Dictionary<Transform, Quaternion>();
            foreach (var a in new[] { left, right }) foreach (var f in a.Fingers) was[f] = f.localRotation;
            foreach (var g in list.grips)
            {
                if (g.name != "hold") continue;
                foreach (var b in g.bones) if (b.name != "RightHand") bones[b.name].localRotation = new Quaternion(b.r[0], -b.r[1], -b.r[2], b.r[3]);
            }
            foreach (var kv in holds["hold"].Fingers) kv.Key.localRotation = kv.Value;
            var off = Vector3.zero;
            int n = 0;
            foreach (var name in new[] { "Thumb", "Index", "Middle", "Ring" })
                for (int j = 2; j <= 4; j++, n++)
                    off += left.Hand.InverseTransformPoint(bones["LeftHand" + name + j].position) - Mirror(right.Hand.InverseTransformPoint(bones["RightHand" + name + j].position));
            foreach (var kv in was) kv.Key.localRotation = kv.Value;
            foreach (var h in new[] { "hold", "wheel", "struck" }) holds[h].At += off / n;
        }

        static Transform Place(string name, Transform hand, Hold h)
        {
            var t = new GameObject(name).transform;
            t.SetParent(hand, false);
            t.localPosition = h.At;
            t.localRotation = h.Turn;
            t.localScale = Vector3.one * h.PerM;
            return t;
        }

        static Vector3 Mirror(Vector3 v) { return new Vector3(-v.x, v.y, v.z); }
        static Quaternion Mirror(Quaternion q) { return new Quaternion(q.x, -q.y, -q.z, q.w); }

        Arm MakeArm(Dictionary<string, Transform> bones, string side, float sign)
        {
            var a = new Arm { Side = sign, Upper = bones[side + "Arm"], Fore = bones[side + "ForeArm"], Hand = bones[side + "Hand"] };
            foreach (var kv in bones) if (kv.Key.StartsWith(side + "Hand") && kv.Key != side + "Hand" && !kv.Key.EndsWith("4")) a.Fingers.Add(kv.Value);
            var back = Quaternion.Inverse(root.rotation);
            a.UpperRest = back * a.Upper.rotation;
            a.ForeRest = back * a.Fore.rotation;
            a.HandRest = back * a.Hand.rotation;
            a.UpperDir = back * (a.Fore.position - a.Upper.position).normalized;
            a.ForeDir = back * (a.Hand.position - a.Fore.position).normalized;
            a.UpperLen = (a.Fore.position - a.Upper.position).magnitude;
            a.ForeLen = (a.Hand.position - a.Fore.position).magnitude;
            a.Reach = (a.UpperLen + a.ForeLen) * 0.985f;
            // The elbow bends the forearm forward; the palm faces down.
            foreach (var m in a.Hand.GetComponentsInChildren<MeshRenderer>(true)) a.Own.Add(m.gameObject);
            a.Hinge = Vector3.Cross(a.UpperDir, Vector3.forward).normalized;
            a.Palm = Vector3.down;
            return a;
        }

        static float Ease(float t) { return t * t * (3 - 2 * t); }

        static Quaternion Frame(Vector3 dir, Vector3 hinge) { return Quaternion.LookRotation(dir, hinge); }

        /// <summary>How far round `axis` a turn goes (degrees).</summary>
        static float TwistDeg(Quaternion q, Vector3 axis)
        {
            float p = q.x * axis.x + q.y * axis.y + q.z * axis.z;
            float w = q.w;
            if (w < 0) { w = -w; p = -p; }
            return 2 * Mathf.Atan2(p, w) * Mathf.Rad2Deg;
        }

        static Vector3 Vec(Quaternion q)
        {
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            float angle;
            Vector3 axis;
            q.ToAngleAxis(out angle, out axis);
            if (float.IsInfinity(axis.x) || angle < 0.001f) return Vector3.zero;
            if (angle > 180) angle -= 360;
            return axis * angle;
        }

        static float Over(float v, float max) { return Mathf.Max(0, Mathf.Abs(v) - max); }

        /// <summary>The arm's three bones for a wrist at `wrist` with the hand turned `hand`, the elbow swung out by `swivel` degrees.</summary>
        Solved Solve(Arm a, Vector3 wrist, Quaternion hand, float swivel)
        {
            var shoulder = a.Upper.position;
            var to = wrist - shoulder;
            float d = to.magnitude;
            var dir = d > 1e-4f ? to / d : -root.up;
            float nearest = Mathf.Sqrt(Mathf.Max(0, a.UpperLen * a.UpperLen + a.ForeLen * a.ForeLen + 2 * a.UpperLen * a.ForeLen * Mathf.Cos(ElbowMax * Mathf.Deg2Rad)));
            // Near its end the arm straightens ever more slowly, or the elbow would snap.
            float soft = a.Reach * (1 - SoftReach);
            if (d > soft) d = soft + (a.Reach - soft) * (1 - Mathf.Exp(-(d - soft) / (a.Reach - soft)));
            d = Mathf.Max(d, nearest);
            var s = new Solved { Wrist = shoulder + dir * d };
            float along = (a.UpperLen * a.UpperLen - a.ForeLen * a.ForeLen + d * d) / (2 * d);
            float off = Mathf.Sqrt(Mathf.Max(0, a.UpperLen * a.UpperLen - along * along));
            // Down, or back when the arm itself hangs: where an elbow goes by itself.
            var rest = (root.rotation * new Vector3(0, -1, -0.45f)).normalized;
            var e1 = (rest - dir * Vector3.Dot(rest, dir)).normalized;
            var outward = root.right * a.Side;
            var e2 = Vector3.Cross(dir, e1);
            if (Vector3.Dot(e2, outward) < 0) e2 = -e2;
            float r = swivel * Mathf.Deg2Rad;
            var elbow = shoulder + dir * along + (e1 * Mathf.Cos(r) + e2 * Mathf.Sin(r)) * off;
            var u = (elbow - shoulder).normalized;
            var f = (s.Wrist - elbow).normalized;
            s.Elbow = Vector3.Angle(u, f);
            var n = Vector3.Cross(u, f);
            n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.Cross(u, root.forward).normalized;
            s.Upper = Frame(u, n) * Quaternion.Inverse(Frame(a.UpperDir, a.Hinge)) * a.UpperRest;
            var foreTurn = Frame(f, n) * Quaternion.Inverse(Frame(a.ForeDir, a.Hinge));
            // The hand's turn from straight on, as the rest pose has it: round the forearm, then bent.
            var rel = Quaternion.Inverse(foreTurn) * hand * Quaternion.Inverse(a.HandRest);
            float twist = TwistDeg(rel, a.ForeDir);
            s.Twist = Mathf.Clamp(twist, -ForearmTwistMax, ForearmTwistMax);
            var turned = Quaternion.AngleAxis(twist, a.ForeDir);
            var bend = Vec(rel * Quaternion.Inverse(turned));
            // Bent after the turn: told apart in the turned hand's own axes.
            var palm = turned * a.Palm;
            var across = Vector3.Cross(a.ForeDir, palm).normalized;
            s.Flex = Vector3.Dot(bend, across);
            s.SideBend = Vector3.Dot(bend, palm);
            s.Cost = Sq(s.Flex / 20) + Sq(s.SideBend / 13) + Sq(s.Twist / 45) + Sq((swivel - 18) / 30)
                + Sq(Over(s.Flex, WristFlexMax) / 4) + Sq(Over(s.SideBend, WristSideMax) / 4) + Sq(Over(twist, ForearmTwistMax) / 6) + Sq(Over(swivel - 25, 45) / 6);
            float flex = Mathf.Clamp(s.Flex, -WristFlexMax, WristFlexMax), side = Mathf.Clamp(s.SideBend, -WristSideMax, WristSideMax);
            var kept = Quaternion.AngleAxis(s.Twist, a.ForeDir);
            palm = kept * a.Palm;
            across = Vector3.Cross(a.ForeDir, palm).normalized;
            var v = across * flex + palm * side;
            s.Fore = foreTurn * Quaternion.AngleAxis(s.Twist * ForearmShare, a.ForeDir) * a.ForeRest;
            s.Hand = foreTurn * (v.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis(v.magnitude, v.normalized) : Quaternion.identity) * kept * a.HandRest;
            return s;
        }

        const float SatchelAside = 0.5f, CameraAside = 0.16f, CameraChestM = 0.07f;
        const float SoftReach = 0.1f;

        static float Sq(float x) { return x * x; }

        delegate void Aim(float roll, out Vector3 wrist, out Quaternion hand);

        /// <summary>The free turns that leave the wrist straightest: looked for once all round, then followed.</summary>
        Solved Best(Arm a, Aim aim)
        {
            Vector3 w;
            Quaternion h;
            if (!a.Known)
            {
                float least = float.MaxValue;
                for (int i = 0; i < 24; i++)
                    for (int j = 0; j < 6; j++)
                    {
                        float roll = i * 15, swivel = j * 14 - 10;
                        aim(roll, out w, out h);
                        float c = Solve(a, w, h, swivel).Cost;
                        if (c >= least) continue;
                        least = c;
                        a.Roll = roll;
                        a.Swivel = swivel;
                    }
                a.Known = true;
            }
            aim(a.Roll, out w, out h);
            var best = Solve(a, w, h, a.Swivel);
            for (float step = 1.5f; step > 0.2f; step /= 2)
            {
                float r0 = a.Roll, s0 = a.Swivel;
                for (int k = 0; k < 4; k++)
                {
                    float roll = r0 + (k == 0 ? step : k == 1 ? -step : 0), swivel = s0 + (k == 2 ? step : k == 3 ? -step : 0);
                    aim(roll, out w, out h);
                    var s = Solve(a, w, h, swivel);
                    if (s.Cost >= best.Cost) continue;
                    best = s;
                    a.Roll = roll;
                    a.Swivel = swivel;
                }
            }
            return best;
        }

        /// <summary>The hand's turn with the thing in it turned `thing`.</summary>
        static Quaternion HandFor(Hold h, Quaternion thing) { return thing * Quaternion.Inverse(h.Turn); }

        static void Bend(Transform bone, Vector3 axis, float deg)
        {
            if (deg != 0) bone.rotation = Quaternion.AngleAxis(deg, axis) * bone.rotation;
        }

        const float LeanMaxDeg = 24, LookUpMax = 60, LookDownMax = 55, TorchDownMax = 44, TorchWorkUp = 40, TorchTurnMax = 40, NeckNodMax = 58, NeckTurnMax = 40;
        /// <summary>How long each movement takes to start and to stop (seconds).</summary>
        const float UpSec = 0.6f, AimSec = 0.35f, CarrySec = 0.5f, WorkSec = 0.8f, GripSec = 0.2f;
        const float ToWheelSec = 0.2f, StrikePushSec = 0.07f, StrikeSec = 0.16f, StrikeDipM = 0.012f, OffSec = 0.45f;

        /// <summary>Straight to what is wanted, with no easing (a body just come into view).</summary>
        public void Snap(Wanted w)
        {
            up = w.Up ? 1 : 0;
            aim = w.Torch && w.TorchOn ? 1 : 0;
            gripRight = w.Torch && w.Up ? 1 : 0;
            carry = gripLeft = w.Lighter && w.Up ? 1 : 0;
            work = w.Lighter && w.Work && w.Up ? 1 : 0;
            thumb = w.Open && !w.Settled ? work : 0;
            pitch = w.PitchDeg;
            at = w.At;
            atKnown = w.Work;
            strikesSeen = w.Strikes;
        }

        public void Apply(Wanted w, float dt)
        {
            StruckNow = false;
            up = Mathf.MoveTowards(up, w.Up ? 1 : 0, dt / UpSec);
            aim = Mathf.MoveTowards(aim, w.Torch && w.TorchOn ? 1 : 0, dt / AimSec);
            gripRight = Mathf.MoveTowards(gripRight, w.Torch && w.Up ? 1 : 0, dt / GripSec);
            bool lighter = w.Lighter && w.Up;
            gripLeft = Mathf.MoveTowards(gripLeft, lighter ? 1 : 0, dt / GripSec);
            carry = Mathf.MoveTowards(carry, lighter ? 1 : 0, dt / CarrySec);
            work = Mathf.MoveTowards(work, lighter && w.Work ? 1 : 0, dt / WorkSec);
            pitch += (w.PitchDeg - pitch) * (1 - Mathf.Exp(-14 * dt));
            if (w.Work) { at = atKnown ? Vector3.Lerp(at, w.At, 1 - Mathf.Exp(-12 * dt)) : w.At; atKnown = true; }
            else if (work <= 0) atKnown = false;
            if (strikesSeen >= 0 && w.Strikes > strikesSeen && lighter && w.Work) { strikeAge = 0; StruckNow = true; }
            strikesSeen = w.Strikes;
            strikeAge += dt;
            bool ready = w.Open && !w.Settled && lighter && w.Work;
            thumb = Mathf.MoveTowards(thumb, ready ? 1 : 0, dt / (ready ? ToWheelSec : OffSec));
            bool push = ready && strikeAge < StrikeSec;
            struck = Mathf.MoveTowards(struck, push ? 1 : 0, dt / (push ? StrikePushSec : OffSec / 2));

            float all = Ease(up), working = Ease(work) * all;
            if (all <= 0)
            {
                left.Known = right.Known = false;
                ShowOwn();
                Beam = w.Facing * Quaternion.Euler(-w.PitchDeg, 0, 0);
                return;
            }
            // The frame they face in, from the server: the clips turn the hips, never this.
            var face = w.Facing;
            var rightward = face * Vector3.right;

            // The back leans to what the hand works at, when the arm alone does not reach.
            float shortBy = working > 0 ? Mathf.Max(0, (at - left.Upper.position).magnitude - left.Reach * 0.9f) : 0;
            float wantLean = Mathf.Min(LeanMaxDeg, shortBy * 130) * working;
            lean = dt > 0 ? Mathf.Lerp(lean, wantLean, 1 - Mathf.Exp(-8 * dt)) : wantLean;
            Bend(spine, rightward, lean * 0.4f);
            Bend(spine1, rightward, lean * 0.35f);
            Bend(spine2, rightward, lean * 0.25f);
            // The working shoulder comes forward a little.
            Bend(spine1, Vector3.up, 8 * working);
            Bend(spine2, Vector3.up, 6 * working);

            // The head and back follow the look: a little of it the back, the rest the neck and head, from
            // wherever the clip had them.
            float look = Mathf.Clamp(pitch, -LookDownMax, LookUpMax) * all;
            Bend(spine1, rightward, -look * 0.08f);
            Bend(spine2, rightward, -look * 0.1f);
            var seen = Quaternion.Inverse(face) * (head.rotation * Quaternion.Inverse(headRest) * Vector3.forward);
            float turn = Mathf.Clamp(-Mathf.Atan2(seen.x, seen.z) * Mathf.Rad2Deg, -NeckTurnMax, NeckTurnMax) * 0.8f * all;
            float nod = Mathf.Clamp(look - Mathf.Asin(Mathf.Clamp(seen.y, -1, 1)) * Mathf.Rad2Deg, -NeckNodMax, NeckNodMax) * 0.9f * all;
            Bend(neck, Vector3.up, turn * 0.5f);
            Bend(head, Vector3.up, turn * 0.5f);
            Bend(neck, rightward, -nod * 0.5f);
            Bend(head, rightward, -nod * 0.5f);
            // Level: a back bent one way and turned another would tip the head to the side.
            var eyes = Quaternion.Inverse(face) * (head.rotation * Quaternion.Inverse(headRest) * Vector3.right);
            float tip = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(eyes.y, -1, 1)) * Mathf.Rad2Deg, -30, 30) * 0.8f * all;
            Bend(neck, face * Vector3.forward, -tip * 0.5f);
            Bend(head, face * Vector3.forward, -tip * 0.5f);

            // The right hand points the torch where they look; switched off, it hangs lower.
            float pointing = Ease(gripRight) * all;
            ShowOwn();
            if (gripRight > 0) Fingers(right, holds["torch"], Ease(gripRight));
            if (pointing > 0)
            {
                var torch = holds["torch"];
                float lit = Mathf.Lerp(Mathf.Clamp(pitch * 0.3f - 34, -55, -15), Mathf.Clamp(pitch, -TorchDownMax, 75), Ease(aim));
                // At work it is pointed at the work, not along the look: the hand is far below the eyes.
                var to = Quaternion.Inverse(face) * (at - TorchAt.position);
                float flat = new Vector2(to.x, to.z).magnitude, share = Ease(work) * Ease(aim) * (to.z > 0.1f ? 1 : 0);
                float workPitch = Mathf.Clamp(Mathf.Atan2(to.y, flat) * Mathf.Rad2Deg, -TorchDownMax, TorchWorkUp);
                float workTurn = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -TorchTurnMax, TorchTurnMax);
                float follow = dt > 0 ? 1 - Mathf.Exp(-6 * dt) : 1;
                torchPitch = share > 0 ? Mathf.Lerp(torchPitch, workPitch, torchKnown ? follow : 1) : 0;
                torchTurn = share > 0 ? Mathf.Lerp(torchTurn, workTurn, torchKnown ? follow : 1) : 0;
                torchKnown = share > 0;
                lit = Mathf.Lerp(lit, torchPitch, share);
                var beam = face * Quaternion.Euler(-lit, torchTurn * share, 0);
                Beam = Quaternion.Slerp(Quaternion.Euler(-w.PitchDeg, 0, 0), Quaternion.Inverse(face) * Quaternion.LookRotation(at + Vector3.up * 0.06f - TorchAt.TransformPoint(0, 0, BodyTorch.LensM)), share);
                Beam = face * Beam;
                // The upper arm hangs; the forearm slants as the torch lies in the hand. Looking down, the elbow
                // comes forward and out, or the hand would be in the leg. Past TorchDownMax a wrist does not follow.
                float slant = Mathf.Clamp(lit - 46, -90, 30) * Mathf.Deg2Rad;
                float down = Ease(Mathf.InverseLerp(0, -TorchDownMax, lit));
                var upper = new Vector3(Mathf.Lerp(0.22f, 0.5f, down) + aside, -0.95f, Mathf.Lerp(Mathf.Lerp(0, -0.16f, Mathf.InverseLerp(0, 50, lit)), 0.42f, down));
                // At work the elbow goes back: the hand must be well behind what it lights.
                upper = Vector3.Lerp(upper, new Vector3(0.3f + aside * 0.3f, -0.95f, -0.55f), share);
                var wrist = upper.normalized * right.UpperLen + new Vector3(Mathf.Lerp(-0.1f, 0.16f, down) + aside * Mathf.Lerp(0.5f, 0.1f, share), Mathf.Sin(slant), Mathf.Cos(slant)).normalized * right.ForeLen;
                wrist = right.Upper.position + face * wrist;
                var s = Best(right, (float roll, out Vector3 p, out Quaternion h) =>
                {
                    p = wrist;
                    h = HandFor(torch, beam * Quaternion.AngleAxis(roll, Vector3.forward));
                });
                Put(right, s, pointing);
            }
            else { right.Known = false; Beam = face * Quaternion.Euler(-w.PitchDeg, 0, 0); }

            // The left hand carries the lighter in front, and takes it to what it works at.
            float carrying = Ease(carry) * all;
            if (gripLeft > 0) LeftFingers();
            if (carrying > 0)
            {
                var hold = holds["hold"];
                float unit = left.Hand.lossyScale.x;
                var wick = new Vector3(0, WickM * unit * hold.PerM, 0);
                var carryAt = left.Upper.position + face * new Vector3(0.02f - chest, -0.27f, 0.33f) * ((left.UpperLen + left.ForeLen) / 0.5f);
                float dip = strikeAge < StrikeSec ? Mathf.Sin(strikeAge / StrikeSec * Mathf.PI) * StrikeDipM : 0;
                var point = Vector3.Lerp(carryAt, at, atKnown ? working : 0) - Vector3.up * dip;
                var s = Best(left, (float roll, out Vector3 p, out Quaternion h) =>
                {
                    var thing = face * Quaternion.AngleAxis(roll, Vector3.up);
                    h = HandFor(hold, thing);
                    p = point - thing * wick - h * hold.At * unit;
                });
                Short = Vector3.Distance(s.Wrist, left.Upper.position) >= left.Reach * 0.99f;
                Put(left, s, carrying);
            }
            else left.Known = false;
        }

        /// <summary>The wick's top over the lighter's foot, at the size the grip was made for.</summary>
        const float WickM = 0.049f * Lighter.InHandScale;

        static void Put(Arm a, Solved s, float share)
        {
            var u = a.Upper.localRotation;
            var f = a.Fore.localRotation;
            var h = a.Hand.localRotation;
            a.Upper.rotation = s.Upper;
            a.Fore.rotation = s.Fore;
            a.Hand.rotation = s.Hand;
            if (share >= 1) return;
            a.Upper.localRotation = Quaternion.Slerp(u, a.Upper.localRotation, share);
            a.Fore.localRotation = Quaternion.Slerp(f, a.Fore.localRotation, share);
            a.Hand.localRotation = Quaternion.Slerp(h, a.Hand.localRotation, share);
        }

        static void Show(Arm a, float grip)
        {
            foreach (var g in a.Own) if (g.activeSelf != grip < 0.5f) g.SetActive(grip < 0.5f);
        }

        /// <summary>A hand that takes something puts its own thing away.</summary>
        void ShowOwn()
        {
            Show(left, gripLeft);
            Show(right, gripRight);
            foreach (var p in props) p.Hide((gripLeft < 0.5f ? 0 : 1) | (gripRight < 0.5f ? 0 : 2));
        }

        Vector3 eyes;

        /// <summary>Where glowing eyes are on the face, standing at rest (metres, from the feet).</summary>
        public void KeepEyes(Vector3 at) { eyes = Quaternion.Inverse(headRest) * (at - Quaternion.Inverse(root.rotation) * (head.position - root.position)); }

        public void PlaceEyes(Transform t)
        {
            t.position = head.position + head.rotation * eyes;
            t.rotation = head.rotation * Quaternion.Inverse(headRest);
        }

        static void Fingers(Arm a, Hold hold, float share)
        {
            foreach (var f in a.Fingers)
                if (hold.Fingers.TryGetValue(f, out var q)) f.localRotation = Quaternion.Slerp(f.localRotation, q, share);
        }

        /// <summary>Round the lighter: held, the thumb gone to the wheel, and struck past it.</summary>
        void LeftFingers()
        {
            Hold hold = holds["hold"], wheel = holds["wheel"], past = holds["struck"];
            float t = Ease(thumb), p = Ease(struck), share = Ease(gripLeft);
            foreach (var f in left.Fingers)
            {
                if (!hold.Fingers.TryGetValue(f, out var q)) continue;
                q = Quaternion.Slerp(q, wheel.Fingers[f], t);
                q = Quaternion.Slerp(q, past.Fingers[f], p);
                f.localRotation = Quaternion.Slerp(f.localRotation, q, share);
            }
        }
    }
}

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
            public bool Torch, TorchOn;
            /// <summary>What the left hand holds: "lighter", "salt", "camera", "relic" or "" (nothing).</summary>
            public string Thing;
            public bool Lighter { get { return Thing == "lighter"; } }
            /// <summary>The camera is at the eye; a relic goes where PlaceAt is; salt is poured, this far along (below 0: not).</summary>
            public bool Aim, Place;
            public float Pour;
            public Vector3 PlaceAt;
            /// <summary>Where they look, from the server: the body's facing and the eye's pitch (up is positive).</summary>
            public Quaternion Facing;
            public float PitchDeg;
            /// <summary>Holding the lighter to something: the top of its wick goes here.</summary>
            public bool Work;
            public Vector3 At;
            /// <summary>The lighter's lid: open, the thumb goes to the wheel; on a strike past it; then off it.</summary>
            public bool Open, Settled;
            public int Strikes;
            /// <summary>The bare left palm on a pane: on it or just off it, at At; Pane: the way the pane faces. Exact: At is not smoothed.</summary>
            public bool Wipe, Pressed, Exact;
            public Vector3 Pane;
            /// <summary>The bare left hand on a keyboard: its first finger over the key at At (Pane: out of the keyboard, toward them), how
            /// often it has pressed, and how often that was wrong.</summary>
            public bool Play;
            public int Presses, Wrongs;
            /// <summary>With Wipe: not the bare palm but this grip of the left hand (Point, WindingKey) at At, its thing's frame turned so (the world): a friend at the clock.</summary>
            public string Grip;
            public Quaternion GripTurn;
            /// <summary>The back bends forward at least this far at the pane (degrees).</summary>
            public float LeanDeg;
        }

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
            public float UpperLen, ForeLen, Reach, Thick;
            /// <summary>The free turns, kept from frame to frame so the arm never jumps: round the thing's axis, and the elbow's.</summary>
            public float Roll, Swivel;
            public bool Known;
            /// <summary>How the forearm and the hand were bent last frame: they turn over no faster than an arm can.</summary>
            public Quaternion LastFore, LastHand;
            public bool Moved;
            /// <summary>How far it is now turned out of the body's way (degrees), as the clip has it and between that and a thing.</summary>
            public float Out, OutAgain, Up, UpAgain;
            public Transform Thumb;
        }

        struct Solved { public Quaternion Upper, Fore, Hand; public float Cost, Flex, SideBend, Twist, Elbow; public Vector3 Wrist; }

        readonly Transform root, spine, spine1, spine2, neck, head, hips, upLegL, upLegR;
        readonly Quaternion headRest;
        readonly Arm left, right;
        readonly BodyShape shape;
        public string Shape { get { return shape.ToString(); } }
        /// <summary>How much further out the right arm hangs: past a bag on that hip.</summary>
        readonly float aside;
        /// <summary>How much further out the left hand carries: clear of what hangs on the chest (m).</summary>
        readonly float chest;
        /// <summary>The left hand's grip of each thing it can hold.</summary>
        readonly Dictionary<string, Hold> grips = new Dictionary<string, Hold>();
        Vector3 leftOff;
        readonly Dictionary<string, Hold> holds = new Dictionary<string, Hold>();

        float up, aim, work, gripRight, gripLeft, thumb, struck, pitch, lean;
        int strikesSeen = -1;
        float strikeAge = 9;
        Vector3 at;
        bool atKnown, torchKnown;
        float torchPitch, torchTurn;

        /// <summary>The way the torch's light goes: along the look, or at work onto the work.</summary>
        public Quaternion Beam;

        /// <summary>The torch in the right hand and the things in the left hang from these.</summary>
        public readonly Transform TorchAt, LighterAt;
        readonly Dictionary<string, Transform> places = new Dictionary<string, Transform>();
        public Transform PlaceOf(string kind) { return places[kind]; }
        public static readonly string[] Kinds = { "lighter", "salt", "camera", "relic" };

        /// <summary>The grip of nothing: a flat palm on a pane.</summary>
        public const string Glass = "glass";
        /// <summary>And of a key: the first finger on it, the others lifted.</summary>
        public const string Keys = "keys";
        /// <summary>And of a pointing finger: the first finger out, its pad on a face, the others curled in.</summary>
        public const string Point = "point";
        /// <summary>And of the clock's winding key, or the clock door's edge: pinched between finger and thumb.</summary>
        public const string WindingKey = "windingKey";
        /// <summary>The switchboard's cord plug and the operator's notes (GDD 26.18).</summary>
        public const string Plug = "plug", Notes = "notes";
        /// <summary>The batch-one chores' (GDD 26.18): a fist round a handle bar (the bucket's bail, the pump's lever, the
        /// hammer, the scuttle's bail, the firebox door's bar, the valve wheel's rim), and a nail pinched to set it.</summary>
        public const string Handle = "handle", Nail = "nail";
        /// <summary>Where they stand to play: right of the key their hand is at, this far out from where it is pressed, and how much they go along with the hand (metres, metres, share).</summary>
        public const float PlaySideM = 0.13f, PlayOffM = 0.46f, PlayAlong = 0.3f;
        const float PlayHoverM = 0.02f, PlayDownSec = 0.06f, PlayHeldSec = 0.14f, PlayUpSec = 0.2f, SourSec = 0.75f, SourM = 0.055f, SourHeadDeg = 5, PlayInDeg = 8, PlayTurnDeg = 22, PlayLeanDeg = 48, PlayLeanPerSec = 2.5f, PlayLeanNearDeg = 12, PlayTipDeg = 3, PlaySlopeDeg = 22, PlayRollDeg = 10, PlayReach = 1.27f;
        bool keys;
        /// <summary>A friend at the clock: the left hand's grip there (or none: the bare palm of a wipe), and its thing's frame.</summary>
        string handGrip = "";
        Quaternion gripTurn = Quaternion.identity;
        int pressesSeen = -1, wrongsSeen = -1;
        float pressAge = 9, sourAge = 9;
        float playHang;
        Vector3 nudge, lensWas;
        Vector3? torchWas;
        const float NudgeMaxM = 0.05f, NudgePerSec = 34, KeySinkPerSec = 45, PlaySoftReach = 0.03f, OthersUpDeg = 9, PlayAside = 0.9f, HangPlayDeg = 8, HangEndSec = 0.3f;
        /// <summary>How far the finger is down, 0 to 1: with the key, a moment on it, and slower up.</summary>
        float Pressing { get { return pressAge < PlayDownSec ? Ease(pressAge / PlayDownSec) : 1 - Ease(Mathf.Clamp01((pressAge - PlayHeldSec) / PlayUpSec)); } }
        /// <summary>How far the hand has started back from a sour note: quick there, slow again.</summary>
        float Sour { get { return sourAge < SourSec ? Mathf.Sin(Mathf.PI * Mathf.Pow(sourAge / SourSec, 0.45f)) : 0; } }

        /// <summary>The share of the working pose the body has taken: 0 carrying, 1 at it.</summary>
        public float Working { get { return Ease(Mathf.Max(work, wipe)); } }
        /// <summary>How far the palm is on its pane: 0 not up there at all or off it, 1 on it.</summary>
        public float OnPane { get { return wipe >= 1 && !keys ? Ease(press) : 0; } }
        float wipe, press, heel, fresh;
        const float HandM = 0.054f, HeelPerSec = 12, FreshSec = 0.7f;
        Vector3 pane = Vector3.forward;
        const float WipeSec = 0.75f, PressSec = 0.16f, PalmOffM = 0.06f, PressFrom = 0.9f, PaneClearM = 0.1f, AlongPane = 0.66f, WipeElbowEase = 70, WipeElbowOut = 88, WipeLowM = 0.06f, WipeLowLeanDeg = 190, WipeLeanDeg = 36, PalmOnM = 0.012f, WipeInDeg = 30, WipeTurnDeg = 70;
        /// <summary>How far the palm is turned on the pane: 0 fingers up, more than 0 toward the other hand (degrees).</summary>
        public float PalmTurn { get; private set; }
        /// <summary>How near the glass they stand to wipe it, and how far along it from its middle (metres): along with the hand, and
        /// low on it more to the hand's own side, so that the forearm comes along the glass and not straight at it.</summary>
        public static float WipeOff(float v) { return Mathf.Lerp(0.435f, 0.46f, Mathf.InverseLerp(-0.1f, 0.3f, v)); }
        public static float WipeSide(float u, float v) { return u * 0.95f - Mathf.Lerp(0.21f, -0.12f, Mathf.InverseLerp(-0.3f, 0.3f, v)); }
        static float WipeTurn(float roll) { return WipeInDeg + WipeTurnDeg * Mathf.Sin(roll * Mathf.Deg2Rad); }
        public bool HoldsTorch { get { return gripRight > 0.01f; } }
        public bool HoldsLighter { get { return InHand == "lighter"; } }
        /// <summary>The arm is out straight and the hand is still short of where it should be.</summary>
        public bool Short;
        /// <summary>A strike was just shown: the lighter's wheel turns.</summary>
        public bool StruckNow;

        public static BodyPose Make(Transform root, string character)
        {
            var grips = Grasp.Load(character);
            if (grips == null) { Debug.LogWarning("No body grips for " + character); return null; }
            var bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("mixamorig:")) bones[t.name.Substring(10)] = t;
            return bones.ContainsKey("LeftHandThumb1") && bones.ContainsKey("RightHandThumb1") ? new BodyPose(root, character, bones, grips) : null;
        }

        /// <summary>Made while the body still stands in its rest pose, arms out, before any clip.</summary>
        BodyPose(Transform root, string character, Dictionary<string, Transform> bones, Grasp.Grip[] list)
        {
            // Low's copies have these joined into the body: told by who it is.
            if (character == "journalist") aside = SatchelAside;
            if (character == "photographer") { aside = CameraAside; chest = CameraChestM; }
            this.root = root;
            hips = bones["Hips"];
            upLegL = bones["LeftUpLeg"];
            upLegR = bones["RightUpLeg"];
            spine = bones["Spine"];
            spine1 = bones["Spine1"];
            spine2 = bones["Spine2"];
            neck = bones["Neck"];
            head = bones["Head"];
            headRest = Quaternion.Inverse(root.rotation) * head.rotation;
            right = MakeArm(bones, "Right", 1);
            left = MakeArm(bones, "Left", -1);
            shape = new BodyShape(root, bones);
            left.Thick = shape.LeftArm + ClearM;
            right.Thick = shape.RightArm + ClearM;
            foreach (var g in list)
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
            foreach (var kind in new List<string>(Kinds) { Glass, Keys, Point, WindingKey, Plug, Notes, Handle, Nail })
            {
                places[kind] = LighterAt;
                grips[kind] = holds["hold"];
                if (kind == "lighter") continue;
                var fit = Grasp.For(bones, list, kind);
                var h = grips[kind] = new Hold { PerM = fit.PerM, At = Mirror(fit.At) + leftOff, Turn = Mirror(fit.Turn) };
                foreach (var kv in fit.Fingers)
                {
                    var mine = bones[kv.Key.Replace("Right", "Left")];
                    h.Fingers[mine] = mine.localRotation * Mirror(Quaternion.Inverse(bones[kv.Key].localRotation) * kv.Value);
                }
                places[kind] = Place("The " + kind + " in hand", left.Hand, h);
            }
        }

        void FitLeft(Dictionary<string, Transform> bones, Grasp.Grip[] list)
        {
            var was = new Dictionary<Transform, Quaternion>();
            foreach (var a in new[] { left, right }) foreach (var f in a.Fingers) was[f] = f.localRotation;
            foreach (var g in list)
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
            leftOff = off / n;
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
            var a = new Arm { Side = sign, Upper = bones[side + "Arm"], Fore = bones[side + "ForeArm"], Hand = bones[side + "Hand"], Thumb = bones[side + "HandThumb3"] };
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

        /// <summary>The way the upper body faces, whatever way the feet stand.</summary>
        Quaternion faces = Quaternion.identity;

        /// <summary>The arm's three bones for a wrist at `wrist` with the hand turned `hand`, the elbow swung out by `swivel` degrees.</summary>
        Solved Solve(Arm a, Vector3 wrist, Quaternion hand, float swivel)
        {
            var shoulder = a.Upper.position;
            var to = wrist - shoulder;
            float d = to.magnitude;
            var dir = d > 1e-4f ? to / d : -root.up;
            float nearest = Mathf.Sqrt(Mathf.Max(0, a.UpperLen * a.UpperLen + a.ForeLen * a.ForeLen + 2 * a.UpperLen * a.ForeLen * Mathf.Cos(ElbowMax * Mathf.Deg2Rad)));
            // Near its end the arm straightens ever more slowly, or the elbow would snap.
            // Over keys it is never near its end, and the finger must be right on them.
            float soft = a.Reach * (1 - (keys && a.Side < 0 ? Mathf.Lerp(SoftReach, PlaySoftReach, Ease(wipe)) : SoftReach));
            if (d > soft) d = soft + (a.Reach - soft) * (1 - Mathf.Exp(-(d - soft) / (a.Reach - soft)));
            d = Mathf.Max(d, nearest);
            var s = new Solved { Wrist = shoulder + dir * d };
            float along = (a.UpperLen * a.UpperLen - a.ForeLen * a.ForeLen + d * d) / (2 * d);
            float off = Mathf.Sqrt(Mathf.Max(0, a.UpperLen * a.UpperLen - along * along));
            // Down, or back when the arm itself hangs: where an elbow goes by itself.
            var rest = (faces * new Vector3(0, -1, -0.45f)).normalized;
            var e1 = (rest - dir * Vector3.Dot(rest, dir)).normalized;
            var outward = faces * Vector3.right * a.Side;
            var e2 = Vector3.Cross(dir, e1);
            if (Vector3.Dot(e2, outward) < 0) e2 = -e2;
            float r = swivel * Mathf.Deg2Rad;
            var elbow = shoulder + dir * along + (e1 * Mathf.Cos(r) + e2 * Mathf.Sin(r)) * off;
            var u = (elbow - shoulder).normalized;
            var f = (s.Wrist - elbow).normalized;
            s.Elbow = Vector3.Angle(u, f);
            var n = Vector3.Cross(u, f);
            n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.Cross(u, faces * Vector3.forward).normalized;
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
            // Along a pane the elbow may come further out.
            float out_ = a.Side < 0 ? wipe : 0;
            s.Cost = Sq(s.Flex / 20) + Sq(s.SideBend / 13) + Sq(s.Twist / 45) + Sq((swivel - 18) / Mathf.Lerp(30, WipeElbowEase, out_))
                // The elbow stays on its own side: it does not come across the body.
                + Sq(Mathf.Max(0, -Vector3.Dot(u, outward) - ElbowAcross) / 0.035f)
                // Nor does it, or the forearm by it, go into the body (the torch's arm hangs clear, but for at work).
                + (a.Side < 0 ? 1 : Ease(Mathf.Max(work, wipe))) * (Sq(shape.Depth(elbow, a.Thick, outward, out _, out _) / IntoBodyM) + Sq(shape.Depth(elbow + f * (a.ForeLen * ForeAt), a.Thick, outward, out _, out _) / IntoBodyM))
                // Nor through the pane the palm is on; and the forearm comes along it, not straight at it: a wrist does not bend that far.
                + (wipe > 0 && !keys && a.Side < 0 ? wipe * (Sq(Mathf.Max(0, PaneClearM - Vector3.Dot(elbow - at, pane)) / 0.02f) + Sq(Mathf.Max(0, -Vector3.Dot(f, pane) - AlongPane) / 0.08f)) : 0)
                + Sq(Over(s.Flex, WristFlexMax) / 4) + Sq(Over(s.SideBend, WristSideMax) / 4) + Sq(Over(twist, ForearmTwistMax) / 6) + Sq(Over(swivel - 25, Mathf.Lerp(45, WipeElbowOut, out_)) / 6);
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
        const float ArmDegPerSec = 850, ElbowAcross = 0.14f, SoftReach = 0.1f, SwingOutDeg = 29, StartAside = 0.16f, HangStartDeg = 15, HangReachDeg = 5, HangWipeDeg = 6;
        const float WorkAside = 0.052f, ClearM = 0.006f, IntoBodyM = 0.022f, ForeAt = 0.35f, KeepOutMaxDeg = 34, WristThick = 0.03f, KnucklesThick = 0.03f, KnucklesAt = 0.35f, ThumbThick = 0.02f, KeepOutPerSec = 24, KeepOutAgainPerSec = 13, LiftMaxDeg = 60;

        static float Sq(float x) { return x * x; }

        /// <summary>An arm no thing takes anywhere: where the clip has it in the body or a leg, it goes out to the side as far as it must.</summary>
        void KeepOut(Arm a, float share, float dt, ref float turned, ref float lifted, float perSec = KeepOutPerSec)
        {
            if (share <= 0) { turned = lifted = 0; return; }
            var way = faces * Vector3.right * a.Side;
            float most = 0, bend = 0;
            Vector3 shoulder = a.Upper.position, elbow = a.Fore.position, wrist = a.Hand.position, fore = wrist - elbow;
            void At(Vector3 p, float thick, float keep = 0.4f)
            {
                shape.Depth(p, thick, way, out float exit, out float lift, keep);
                bend = Mathf.Max(bend, lift / Mathf.Max(0.12f, (p - elbow).magnitude));
                most = Mathf.Max(most, exit / Mathf.Max(0.2f, shoulder.y - p.y));
            }
            At(elbow, a.Thick, 1);
            At(elbow + fore * (ForeAt / 2), a.Thick, 0.8f);
            At(elbow + fore * ForeAt, a.Thick);
            At(elbow + fore * 0.67f, (a.Thick + WristThick) / 2);
            At(wrist, WristThick);
            At(wrist + fore * KnucklesAt, KnucklesThick);
            At(a.Thumb.position, ThumbThick);
            turned = Mathf.Lerp(turned, Mathf.Min(KeepOutMaxDeg, most * Mathf.Rad2Deg), dt > 0 ? 1 - Mathf.Exp(-perSec * dt) : 1);
            // Crouched, the thigh lies level: the forearm comes up onto it.
            lifted = Mathf.Lerp(lifted, Mathf.Min(LiftMaxDeg, bend * Mathf.Rad2Deg), dt > 0 ? 1 - Mathf.Exp(-perSec * dt) : 1);
            a.Fore.rotation = Quaternion.AngleAxis(-lifted * share, faces * Vector3.right) * a.Fore.rotation;
            a.Upper.rotation = Quaternion.AngleAxis(a.Side * turned * share, faces * Vector3.forward) * a.Upper.rotation;
        }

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
            for (float step = 2.5f; step > 0.2f; step /= 2)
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

        /// <summary>How far forward the body is bent now (degrees, hips and back together).</summary>
        public float Lean { get { return lean; } }

        /// <summary>The least bend (degrees) that brings the shoulder to PlayReach arms from the key.</summary>
        float PlayBend(Arm a, Vector3 axis)
        {
            Vector3 pivot = (upLegL.position + upLegR.position) / 2, shoulder = a.Upper.position - pivot;
            float want = a.Reach * PlayReach;
            float Far(float deg) { return (at - pivot - Quaternion.AngleAxis(deg, axis) * shoulder).magnitude; }
            if (Far(0) <= want) return 0;
            if (Far(PlayLeanDeg) > want) return PlayLeanDeg;
            float lo = 0, hi = PlayLeanDeg;
            for (int i = 0; i < 12; i++) { float m = (lo + hi) / 2; if (Far(m) > want) lo = m; else hi = m; }
            return hi;
        }

        /// <summary>Of the lean over the keys, this much is at the hips.</summary>
        const float HipShare = 0.8f;

        /// <summary>The pelvis tips forward about the hip joints; the legs keep where and how they stood.</summary>
        void Hinge(Vector3 axis, float deg)
        {
            if (deg == 0) return;
            // The clips never set where the hip joints sit in the pelvis, so that is kept as it is: setting it
            // here would carry into the next frame and add up, the legs going round in a circle (a shake).
            Vector3 mid = (upLegL.position + upLegR.position) / 2;
            Quaternion legL = upLegL.rotation, legR = upLegR.rotation, turn = Quaternion.AngleAxis(deg, axis);
            hips.SetPositionAndRotation(mid + turn * (hips.position - mid), turn * hips.rotation);
            upLegL.rotation = legL;
            upLegR.rotation = legR;
        }

        static void Bend(Transform bone, Vector3 axis, float deg)
        {
            if (deg != 0) bone.rotation = Quaternion.AngleAxis(deg, axis) * bone.rotation;
        }

        const float LeanMaxDeg = 24, ReachLeanDeg = 38, LookUpMax = 60, LookDownMax = 55, TorchDownMax = 44, TorchWorkUp = 40, TorchTurnMax = 43, NeckNodMax = 58, NeckTurnMax = 40;
        /// <summary>How long each movement takes to start and to stop (seconds).</summary>
        const float UpSec = 0.6f, AimSec = 0.35f, WorkSec = 0.8f, GripSec = 0.2f;
        const float ToWheelSec = 0.2f, StrikePushSec = 0.07f, StrikeSec = 0.16f, StrikeDipM = 0.012f, OffSec = 0.45f;

        /// <summary>Straight to what is wanted, with no easing (a body just come into view).</summary>
        public void Snap(Wanted w)
        {
            up = w.Up ? 1 : 0;
            aim = w.Torch && w.TorchOn ? 1 : 0;
            gripRight = w.Torch && w.Up ? 1 : 0;
            Hand.Snap(w.Up ? w.Thing ?? "" : "");
            shown = InHand;
            gripLeft = shown != "" ? 1 : 0;
            scare = 9;
            guard = 0;
            work = w.Lighter && w.Work && w.Up ? 1 : 0;
            thumb = w.Open && !w.Settled ? work : 0;
            pitch = w.PitchDeg;
            at = w.At;
            atKnown = w.Work || w.Wipe || w.Play;
            keys = w.Play;
            pressesSeen = w.Presses;
            wrongsSeen = w.Wrongs;
            pressAge = sourAge = 9;
            nudge = Vector3.zero;
            wipe = (w.Wipe || w.Play) && w.Up && InHand == "" ? 1 : 0;
            press = w.Pressed ? wipe : 0;
            fresh = FreshSec;
            if (w.Wipe || w.Play) pane = w.Pane;
            handGrip = w.Wipe ? w.Grip ?? "" : "";
            gripTurn = w.GripTurn;
            strikesSeen = w.Strikes;
        }

        public void Apply(Wanted w, float dt)
        {
            StruckNow = false;
            up = Mathf.MoveTowards(up, w.Up ? 1 : 0, dt / UpSec);
            aim = Mathf.MoveTowards(aim, w.Torch && w.TorchOn ? 1 : 0, dt / AimSec);
            gripRight = Mathf.MoveTowards(gripRight, w.Torch && w.Up ? 1 : 0, dt / GripSec);
            faces = w.Facing;
            // The palm comes off the pane before the hand takes anything, and goes to it only empty.
            Hand.Tick(w.Up, wipe > 0 ? "" : w.Thing ?? "", dt);
            wipe = Mathf.MoveTowards(wipe, (w.Play && (keys || wipe <= 0) || w.Wipe && (!keys || wipe <= 0)) && w.Up && InHand == "" && !Hand.Busy && (wipe > 0 || Hand.Share <= 0) ? 1 : 0, dt / WipeSec);
            press = Mathf.MoveTowards(press, w.Wipe && w.Pressed && wipe >= PressFrom ? 1 : 0, dt / PressSec);
            if (w.Play && (keys || wipe <= 0)) keys = true;
            else if (w.Wipe && wipe <= 0) keys = false;
            if (w.Wipe || w.Play) pane = w.Pane;
            if (w.Wipe) { handGrip = w.Grip ?? ""; gripTurn = w.GripTurn; }
            playHang = Mathf.Max(keys ? Mathf.Clamp01(wipe * 7) : 0, playHang - dt / HangEndSec);
            pressAge += dt;
            sourAge += dt;
            if (w.Play && pressesSeen >= 0 && w.Presses > pressesSeen) pressAge = 0;
            if (w.Play && wrongsSeen >= 0 && w.Wrongs > wrongsSeen) sourAge = -PlayHeldSec * 0.5f;
            pressesSeen = w.Presses;
            wrongsSeen = w.Wrongs;
            // Just come into sight at it: the arm is looked for anew until the back has bent.
            fresh -= dt;
            if (fresh > 0 && wipe > 0) left.Known = false;
            bool lighter = w.Lighter && w.Up && InHand == "lighter";
            // The fingers close round a thing as it comes into the hand, and open as it leaves it.
            if (InHand != "" && gripLeft <= 0.01f) shown = InHand;
            gripLeft = Mathf.MoveTowards(gripLeft, InHand != "" && shown == InHand ? 1 : 0, dt / GripSec);
            scare += dt;
            work = Mathf.MoveTowards(work, lighter && w.Work ? 1 : 0, dt / WorkSec);
            pitch += (w.PitchDeg - pitch) * (1 - Mathf.Exp(-14 * dt));
            if (w.Work || w.Wipe || w.Play) { float high = at.y; at = atKnown && !w.Exact ? Vector3.Lerp(at, w.At, 1 - Mathf.Exp(-12 * dt)) : w.At; if (w.Play && atKnown && !w.Exact) at.y = Mathf.Lerp(high, w.At.y, 1 - Mathf.Exp(-KeySinkPerSec * dt)); atKnown = true; }
            else if (work <= 0 && wipe <= 0) atKnown = false;
            if (strikesSeen >= 0 && w.Strikes > strikesSeen && lighter && w.Work) { strikeAge = 0; StruckNow = true; }
            strikesSeen = w.Strikes;
            strikeAge += dt;
            bool ready = w.Open && !w.Settled && lighter && w.Work;
            thumb = Mathf.MoveTowards(thumb, ready ? 1 : 0, dt / (ready ? ToWheelSec : OffSec));
            bool push = ready && strikeAge < StrikeSec;
            struck = Mathf.MoveTowards(struck, push ? 1 : 0, dt / (push ? StrikePushSec : OffSec / 2));

            float all = Ease(up), working = Ease(work) * all, wiping = Ease(wipe) * all, busy = Mathf.Max(working, wiping);
            if (all <= 0)
            {
                left.Known = left.Moved = right.Known = false;
                Beam = w.Facing * Quaternion.Euler(-w.PitchDeg, 0, 0);
                return;
            }
            // The frame they face in, from the server: the clips turn the hips, never this.
            var face = w.Facing;
            var rightward = face * Vector3.right;

            // The back leans to what the hand works at, when the arm alone does not reach.
            float twist = Mathf.Clamp(Mathf.DeltaAngle(root.eulerAngles.y, face.eulerAngles.y), -TwistMaxDeg, TwistMaxDeg) * all;
            Bend(spine, Vector3.up, twist * 0.3f);
            Bend(spine1, Vector3.up, twist * 0.35f);
            Bend(spine2, Vector3.up, twist * 0.35f);
            float shortBy = busy > 0 ? Mathf.Max(0, (at - left.Upper.position).magnitude - left.Reach * 0.9f) : 0;
            float wantLean = Mathf.Min(LeanMaxDeg, shortBy * 130) * busy;
            // At the keys: bent over at the hips just until the key is as far from the shoulder as on the
            // characters posed in Blender (pose_piano.py prints it). The bones are still as the clip stood them,
            // so the shoulder is taken round the hips to see where each bend would put it.
            if (keys && wipe > 0) wantLean = PlayBend(left, rightward) * busy;
            if (w.LeanDeg > 0) { wantLean = Mathf.Max(wantLean, w.LeanDeg); lean = Mathf.Max(lean, w.LeanDeg); }
            // Low on the pane they bend to it.
            if (!keys) wantLean = Mathf.Max(wantLean, Mathf.Min(WipeLeanDeg, (left.Upper.position.y - at.y - WipeLowM) * WipeLowLeanDeg) * wiping);
            if (Hand.Reaching) wantLean = Mathf.Max(wantLean, Mathf.Min(ReachLeanDeg, Mathf.Max(0, (Hand.At - left.Upper.position).magnitude - left.Reach * 0.85f) * 110) * all);
            // Along the keys the body follows the hand slowly, as a player shifts, not from note to note; it bends to them at first as quickly as ever.
            lean = dt > 0 ? Mathf.Lerp(lean, wantLean, 1 - Mathf.Exp(-(keys && wiping >= 1 && Mathf.Abs(wantLean - lean) < PlayLeanNearDeg ? PlayLeanPerSec : 8) * dt)) : wantLean;
            // Over the keys a person bends at the hips, the back nearly straight and the legs as they stood
            // (posed first on every character in Blender: tools/art/blender/pose_piano.py).
            float atHips = keys ? HipShare * wiping : 0;
            if (atHips > 0) Hinge(rightward, lean * atHips);
            Bend(spine, rightward, lean * (1 - atHips) * 0.4f);
            Bend(spine1, rightward, lean * (1 - atHips) * 0.35f);
            Bend(spine2, rightward, lean * (1 - atHips) * 0.25f);
            // The working shoulder comes forward a little.
            Bend(spine1, Vector3.up, 8 * busy);
            Bend(spine2, Vector3.up, 6 * busy);

            // A start: the back jerks away and the head ducks, sharply, and slowly comes up again.
            float jump = Start() * all;
            Bend(spine1, rightward, -StartBackDeg * 0.5f * jump);
            Bend(spine2, rightward, StartBackDeg * 0.3f * jump);
            Bend(spine2, Vector3.up, scareTurn * 6 * jump);

            // A sour note: they draw back from the keys a little.
            if (keys && wiping > 0 && sourAge > 0) Bend(spine2, rightward, -SourHeadDeg * Sour * wiping);

            // The head and back follow the look: a little of it the back, the rest the neck and head, from
            // wherever the clip had them.
            float look = Mathf.Clamp(Mathf.Lerp(pitch, Mathf.Min(pitch, -StartDuckDeg), jump), -LookDownMax, LookUpMax) * all;
            Bend(spine1, rightward, -look * 0.08f);
            Bend(spine2, rightward, -look * 0.1f);
            var seen = Quaternion.Inverse(face) * (head.rotation * Quaternion.Inverse(headRest) * Vector3.forward);
            float turn = Mathf.Clamp(-Mathf.Atan2(seen.x, seen.z) * Mathf.Rad2Deg, -NeckTurnMax, NeckTurnMax) * 0.8f * all + scareTurn * 14 * jump;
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
            // An empty hand hangs a little further out while the back jerks or turns: clear of an apron or a wide trouser leg.
            right.Upper.rotation = Quaternion.AngleAxis(right.Side * (HangStartDeg * jump + HangReachDeg * Hand.Share * all) * (1 - pointing), face * Vector3.forward) * right.Upper.rotation;
            left.Upper.rotation = Quaternion.AngleAxis(left.Side * (HangStartDeg * jump * (1 - Hand.Share) + (keys ? HangPlayDeg * Ease(playHang) : HangWipeDeg * Ease(Mathf.Clamp01(wipe * 14)))), face * Vector3.forward) * left.Upper.rotation;
            KeepOut(right, 1 - pointing, dt, ref right.Out, ref right.Up);
            KeepOut(left, 1, dt, ref left.Out, ref left.Up);
            if (gripRight > 0) Fingers(right, holds["torch"], Ease(gripRight));
            if (pointing > 0)
            {
                var torch = holds["torch"];
                float lit = Mathf.Lerp(Mathf.Clamp(pitch * 0.3f - 34, -55, -15), Mathf.Clamp(pitch, -TorchDownMax, 75), Ease(aim));
                // At work it is pointed at the work, not along the look: the hand is far below the eyes.
                bool sure = keys && wipe > 0 && torchWas.HasValue;
                var to = Quaternion.Inverse(face) * (at - (sure ? root.TransformPoint(torchWas.Value) : TorchAt.position));
                float flat = new Vector2(to.x, to.z).magnitude, share = Ease(Mathf.Max(work, wipe)) * Ease(aim) * (to.z > 0.1f ? 1 : 0);
                float workPitch = Mathf.Clamp(Mathf.Atan2(to.y, flat) * Mathf.Rad2Deg, -TorchDownMax, TorchWorkUp);
                float workTurn = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -TorchTurnMax, TorchTurnMax);
                float follow = dt > 0 ? 1 - Mathf.Exp(-6 * dt) : 1;
                torchPitch = share > 0 ? Mathf.Lerp(torchPitch, workPitch, torchKnown ? follow : 1) : 0;
                torchTurn = share > 0 ? Mathf.Lerp(torchTurn, workTurn, torchKnown ? follow : 1) : 0;
                torchKnown = share > 0;
                lit = Mathf.Lerp(lit, torchPitch, share);
                var beam = face * Quaternion.Euler(-lit, torchTurn * share, 0);
                Beam = Quaternion.Slerp(Quaternion.Euler(-w.PitchDeg, 0, 0), Quaternion.Inverse(face) * Quaternion.LookRotation(at + Vector3.up * 0.06f - (sure ? root.TransformPoint(lensWas) : TorchAt.TransformPoint(0, 0, BodyTorch.LensM))), share);
                Beam = face * Beam;
                // The upper arm hangs; the forearm slants as the torch lies in the hand. Looking down, the elbow
                // comes forward and out, or the hand would be in the leg. Past TorchDownMax a wrist does not follow.
                float slant = Mathf.Clamp(lit - 46, -90, 30) * Mathf.Deg2Rad;
                float down = Ease(Mathf.InverseLerp(0, -TorchDownMax, lit));
                var upper = new Vector3(Mathf.Lerp(0.22f, 0.5f, down) + aside + StartAside * jump, -0.95f, Mathf.Lerp(Mathf.Lerp(0, -0.16f, Mathf.InverseLerp(0, 50, lit)), 0.42f, down));
                // At work the elbow goes back: the hand must be well behind what it lights.
                upper = Vector3.Lerp(upper, new Vector3(0.3f + aside * (keys && wipe > 0 ? PlayAside : 0.3f), -0.95f, -0.55f - 0.35f * wiping * Mathf.Clamp01((lean - 16) / 14)), share);
                var wrist = upper.normalized * right.UpperLen + new Vector3(Mathf.Lerp(-0.1f, 0.16f, down) + WorkAside * share + aside * Mathf.Lerp(0.5f, 0.1f, share), Mathf.Sin(slant), Mathf.Cos(slant)).normalized * right.ForeLen;
                wrist = right.Upper.position + face * wrist;
                var s = Best(right, (float roll, out Vector3 p, out Quaternion h) =>
                {
                    p = wrist;
                    h = HandFor(torch, beam * Quaternion.AngleAxis(roll, Vector3.forward));
                });
                Put(right, s, pointing, face * Vector3.forward, 0);
                // Where it ends up, for the next frame: over keys it is far from where the arm would hang.
                torchWas = root.InverseTransformPoint(TorchAt.position);
                lensWas = root.InverseTransformPoint(TorchAt.TransformPoint(0, 0, BodyTorch.LensM));
                KeepOut(right, 4 * pointing * (1 - pointing), dt, ref right.OutAgain, ref right.UpAgain, KeepOutAgainPerSec);
            }
            else { torchWas = null; right.Known = false; Beam = face * Quaternion.Euler(-w.PitchDeg, 0, 0); }

            // The left hand carries its thing in front, and takes it to what it works at.
            guard = Mathf.MoveTowards(guard, shielding && scare > 0 && scare < StartSec + StartHoldSec + GuardSec ? 1 : 0, dt / (shielding && scare < 1 ? GuardUpSec : GuardDownSec));
            float shield = Ease(guard);
            float used = Mathf.Max(Mathf.Max(Hand.Share, shield), Ease(wipe)) * all;
            if (gripLeft > 0.01f) LeftFingers();
            else if (wipe > 0) Fingers(left, grips[keys ? Keys : handGrip != "" ? handGrip : Glass], wiping);
            if (used > 0)
            {
                string kind = Hand.Grips != "" ? Hand.Grips : wipe > 0 ? keys ? Keys : handGrip != "" ? handGrip : Glass : shown != "" ? shown : "lighter";
                var hold = grips[kind];
                // From one thing's grip to another's the wrist turns over, it does not jump.
                regrip = kind == gripOf ? regrip + dt : 0;
                gripOf = kind;
                float begun = Ease(Mathf.Min(1, regrip / RegripSec));
                float turnOver = left.Known && dt > 0 ? 1 - Mathf.Exp(-9 * begun * dt) : 1;
                heldAt = Vector3.Lerp(heldAt, hold.At, turnOver);
                var turned = Quaternion.Slerp(heldTurn, hold.Turn, turnOver);
                heldTurn = turnOver < 1 ? Quaternion.RotateTowards(heldTurn, turned, TurnOverDegPerSec * begun * dt) : hold.Turn;
                float unit = left.Hand.lossyScale.x, size = (left.UpperLen + left.ForeLen) / 0.5f;
                var topAt = kind == "lighter" ? new Vector3(0, WickM * unit * hold.PerM, 0) : Vector3.zero;
                heldTip = Vector3.Lerp(heldTip, topAt, turnOver);
                Vector3 point = at;
                var tilt = Quaternion.identity;
                float fixedTurn = 0, upright = 0;
                if (wipe <= 0 || Hand.Share > 0)
                {
                    Goal(kind, w, face, size, out point, out tilt, out fixedTurn);
                    Hand.Ease(dt, ref point, ref tilt, ref fixedTurn, left.Upper.position, face);
                }
                if (wipe > 0)
                {
                    float there = Hand.Share > 0 ? Ease(wipe) : 1;
                    if (handGrip != "")
                    {
                        // The thing's frame is given whole: the hand is laid in it as the grip was made, turning with it.
                        point = Vector3.Lerp(point, at, there);
                        tilt = Quaternion.Slerp(tilt, Quaternion.Inverse(face) * gripTurn, there);
                        fixedTurn = Mathf.Lerp(fixedTurn, 1, there);
                    }
                    else if (keys)
                    {
                        float down_ = Pressing, sour = sourAge > 0 ? Sour : 0;
                        point = Vector3.Lerp(point, at + nudge + Vector3.up * (PlayHoverM * (1 - down_) + SourM * sour) + pane * (SourM * sour), there);
                        tilt = Quaternion.Slerp(tilt, Quaternion.Inverse(face) * Quaternion.LookRotation(-pane, Vector3.up) * Quaternion.Euler(PlaySlopeDeg + PlayTipDeg * (down_ - sour), 0, PlayRollDeg), there);
                    }
                    else point = Vector3.Lerp(point, at + pane * (PalmOnM + heel + PalmOffM * (1 - Ease(press))), there);
                    if (!keys && handGrip == "") tilt = Quaternion.Slerp(tilt, Quaternion.Inverse(face) * Quaternion.LookRotation(Vector3.up, pane), there);
                    // Its fingers point up, or toward the other hand where it wipes low: never down.
                    upright = handGrip != "" ? 0 : there;
                }
                float dip = strikeAge < StrikeSec ? Mathf.Sin(strikeAge / StrikeSec * Mathf.PI) * StrikeDipM : 0;
                if (atKnown && kind == "lighter") point = Vector3.Lerp(point, at, working);
                point -= Vector3.up * dip;
                point = Vector3.Lerp(point, head.position + face * new Vector3(0, 0.07f, 0.34f), shield) + face * new Vector3(-0.03f, 0, 0.07f) * (4 * shield * (1 - shield));
                tilt = Quaternion.Slerp(tilt, Quaternion.Euler(0, 0, -35), shield);
                Aim aimNow = (float roll, out Vector3 p, out Quaternion h) =>
                {
                    var thing = face * tilt * Quaternion.AngleAxis(Mathf.Lerp(Mathf.DeltaAngle(0, roll) * (1 - fixedTurn), keys ? PlayInDeg + PlayTurnDeg * Mathf.Sin(roll * Mathf.Deg2Rad) : WipeTurn(roll), upright), Vector3.up);
                    h = thing * Quaternion.Inverse(heldTurn);
                    p = point - thing * heldTip - h * heldAt * unit;
                };
                var s = Best(left, aimNow);
                PalmTurn = WipeTurn(left.Roll);
                // Where the wrist cannot lay the palm flat, the heel of the hand comes off and the fingers stay on it.
                aimNow(left.Roll, out _, out var flat);
                float lift = wipe > 0 && !keys && handGrip == "" ? HandM * Mathf.Sin(Mathf.Deg2Rad * Mathf.Min(40, Quaternion.Angle(flat, s.Hand))) : 0;
                heel = dt > 0 ? Mathf.Lerp(heel, lift, 1 - Mathf.Exp(-HeelPerSec * dt)) : lift;
                Short = Vector3.Distance(s.Wrist, left.Upper.position) >= left.Reach * 0.99f;
                // Where a wrist does not bend so far, the hand goes on until the finger is over its key.
                var miss = wipe >= 1 && keys && !Short ? point - nudge - (s.Wrist + s.Hand * (heldAt * unit)) : Vector3.zero;
                nudge = Vector3.ClampMagnitude(Vector3.Lerp(nudge, wipe >= 1 && keys ? nudge + miss : Vector3.zero, dt > 0 ? 1 - Mathf.Exp(-NudgePerSec * dt) : 1), NudgeMaxM);
                Put(left, s, used, face * Vector3.forward, dt);
                if (wipe > 0 && handGrip != "")
                {
                    var thingTurn = left.Hand.rotation * heldTurn;
                    HeldThingAt = left.Hand.position + left.Hand.rotation * (heldAt * unit) + thingTurn * heldTip;
                    HeldThingTurn = thingTurn;
                }
                else HeldThingAt = null;
                // The fingers that do not press lift a little as the one that does goes down.
                if (keys && wipe > 0)
                    foreach (var f in left.Fingers)
                        if (f.name.EndsWith("Middle1", System.StringComparison.Ordinal) || f.name.EndsWith("Ring1", System.StringComparison.Ordinal) || f.name.EndsWith("Pinky1", System.StringComparison.Ordinal))
                            Bend(f, rightward, -OthersUpDeg * Pressing * wiping);
                KeepOut(left, wipe > 0 && Hand.Share <= 0 ? Mathf.Clamp01(60 * used * (1 - used)) : 4 * used * (1 - used), dt, ref left.OutAgain, ref left.UpAgain, KeepOutAgainPerSec);
            }
            else left.Known = left.Moved = false;
        }

        // ------------------------------------------------------------ the left hand's things and movements

        /// <summary>What is in the left hand now, as drawn.</summary>
        public string InHand { get { return Hand.InHand; } }
        public readonly LeftHand Hand = new LeftHand();
        string shown = "";
        const float TurnOverDegPerSec = 420, RegripSec = 0.2f;
        string gripOf = "";
        float regrip;
        Vector3 heldAt, heldTip;
        Quaternion heldTurn = Quaternion.identity;
        /// <summary>Where the thing laid in the left hand by a grip (a plug, a key) really is once the arm is posed, and
        /// its turn: the arm turns at a capped speed and stops at its reach, so it can trail where it was sent. Null when
        /// the hand holds nothing so.</summary>
        public Vector3? HeldThingAt { get; private set; }

        /// <summary>A big thing's bail in the left hand, the arm hanging at the side (GDD 26.18, B3): the fist this far out
        /// from the shoulder and forward, and the arm this much of its length down (nearly straight; the grip's middle is
        /// a hand's breadth past the wrist).</summary>
        const float HangOutM = 0.07f, HangForwardM = 0.05f, HangDownShare = 0.93f, HangGripM = 0.07f;
        /// <summary>Where the bail's roll is held (the world), as the body faces.</summary>
        public Vector3 HangAt(Quaternion face)
        {
            return left.Upper.position + face * new Vector3(-HangOutM, -(left.UpperLen + left.ForeLen) * HangDownShare - HangGripM, HangForwardM);
        }
        public Quaternion HeldThingTurn { get; private set; }

        const float TwistMaxDeg = 48, PourTiltDeg = 105, CameraCarryDeg = 20, PourSwingM = 0.2f;
        const float ReachOutDeg = 55, ReachAcrossDeg = 30, ReachNearM = 0.24f, ReachDownM = 0.6f, ReachUpM = 0.35f;

        /// <summary>Where the hand should have its thing now, how the thing is tilted, and how much of its turn is given (a camera looks ahead).</summary>
        void Goal(string kind, Wanted w, Quaternion face, float size, out Vector3 point, out Quaternion tilt, out float fixedTurn)
        {
            var shoulder = left.Upper.position;
            tilt = Quaternion.identity;
            fixedTurn = 0;
            var carry = kind == "lighter" ? new Vector3(0.02f - chest, -0.27f, 0.33f) : kind == "relic" ? new Vector3(0.027f - chest, -0.226f, 0.39f) : kind == "camera" ? new Vector3(0.11f - chest * 1.8f, -0.22f, 0.31f + chest * 0.5f) : new Vector3(0.08f - chest, -0.26f, 0.33f);
            if (kind == "camera") tilt = Quaternion.Euler(CameraCarryDeg, 0, 0);
            switch (Hand.Where(w))
            {
                case "bag":
                    carry = new Vector3(-0.14f, -0.34f, 0.17f);
                    fixedTurn = 0;
                    break;
                case "reach":
                    point = Within(Hand.At, shoulder, face);
                    fixedTurn = 0;
                    return;
                case "fall":
                    carry = new Vector3(-0.06f, -0.36f, 0.3f);
                    break;
                case "eye":
                    fixedTurn = 1;
                    tilt = Quaternion.Euler(-Mathf.Clamp(pitch, -36, 16), 0, 0);
                    point = head.position + Quaternion.Slerp(face * tilt, head.rotation * Quaternion.Inverse(headRest), 0.3f) * Vector3.Lerp(new Vector3(-0.03f, 0.04f, 0.25f), new Vector3(-0.015f, 0.015f, 0.275f), Mathf.InverseLerp(0, -36, pitch)) * Mathf.Max(1, size);
                    return;
                case "pour":
                    float tip = PourTiltDeg * Mathf.SmoothStep(0, 1, w.Pour * 4);
                    carry = new Vector3(Mathf.Lerp(-0.02f, PourSwingM, w.Pour), -0.2f, 0.4f);
                    tilt = Quaternion.Euler(tip * 0.35f, 0, -tip);
                    break;
                case "place":
                    point = Within(w.PlaceAt, shoulder, face);
                    return;
            }
            point = shoulder + face * carry * size;
        }

        /// <summary>The nearest to there a hand would be held: in front, and not in the body.</summary>
        static Vector3 Within(Vector3 at, Vector3 shoulder, Quaternion face)
        {
            var to = Quaternion.Inverse(face) * (at - shoulder);
            float flat = Mathf.Max(ReachNearM, new Vector2(to.x, to.z).magnitude);
            float turn = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -ReachOutDeg, ReachAcrossDeg) * Mathf.Deg2Rad;
            return shoulder + face * new Vector3(Mathf.Sin(turn) * flat, Mathf.Clamp(to.y, -ReachDownM, ReachUpM), Mathf.Cos(turn) * flat);
        }

        // ------------------------------------------------------------ a start

        const float StartSec = 0.09f, StartHoldSec = 0.25f, StartEndSec = 1.1f, StartBackDeg = 14, StartDuckDeg = 24;
        float scare = 9, scareSize, scareTurn, scareFrom;
        /// <summary>The hand before the eyes: how long it takes up and down, and how much longer it stays.</summary>
        const float GuardUpSec = 0.3f, GuardDownSec = 0.7f, GuardSec = 0.25f;
        float guard;
        bool shielding;

        /// <summary>They start at something. size: 0 to 1. from: which side it is on (-1 left, 1 right). shield: a hand goes before the eyes.
        /// late: seconds before it begins (no two people start at once).</summary>
        public void Scare(float size, float from, bool shield, float late)
        {
            if (scare < StartHoldSec + StartSec) return;
            scareFrom = Start();
            scare = -late;
            scareSize = size;
            scareTurn = -Mathf.Clamp(from, -1, 1);
            shielding = shield;
        }

        /// <summary>How far into it they are now, 0 to 1.</summary>
        float Start()
        {
            if (scare < StartSec) return Mathf.Lerp(scareFrom, scareSize, Ease(Mathf.Clamp01(scare / StartSec)));
            return scareSize * (1 - Ease(Mathf.Clamp01((scare - StartSec - StartHoldSec) / StartEndSec)));
        }

        /// <summary>The wick's top over the lighter's foot, at the size the grip was made for.</summary>
        const float WickM = 0.049f * Lighter.InHandScale;

        static void Put(Arm a, Solved s, float share, Vector3 forward, float dt)
        {
            var u = a.Upper.localRotation;
            var f = a.Fore.localRotation;
            var h = a.Hand.localRotation;
            a.Upper.rotation = s.Upper;
            a.Fore.rotation = s.Fore;
            a.Hand.rotation = s.Hand;
            if (a.Moved && dt > 0)
            {
                a.Fore.localRotation = Quaternion.RotateTowards(a.LastFore, a.Fore.localRotation, ArmDegPerSec * dt);
                a.Hand.localRotation = Quaternion.RotateTowards(a.LastHand, a.Hand.localRotation, ArmDegPerSec * dt);
            }
            a.LastFore = a.Fore.localRotation;
            a.LastHand = a.Hand.localRotation;
            a.Moved = true;
            if (share >= 1) return;
            // Coming up from the side or going back, the arm swings out a little: past the hip, not through it.
            if (a.Side < 0) a.Upper.rotation = Quaternion.AngleAxis(a.Side * SwingOutDeg * Mathf.Sin(Mathf.PI * Mathf.Sqrt(Mathf.Max(0, share))), forward) * a.Upper.rotation;
            a.Upper.localRotation = Quaternion.Slerp(u, a.Upper.localRotation, share);
            a.Fore.localRotation = Quaternion.Slerp(f, a.Fore.localRotation, share);
            // The hand turns over last: beside the leg there is no room to.
            a.Hand.localRotation = Quaternion.Slerp(h, a.Hand.localRotation, a.Side < 0 ? share * share : share);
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
            float t = Ease(thumb), p = Ease(struck), share = Ease(gripLeft);
            if (shown != "" && shown != "lighter") { Fingers(left, grips[shown], share); return; }
            Hold hold = holds["hold"], wheel = holds["wheel"], past = holds["struck"];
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

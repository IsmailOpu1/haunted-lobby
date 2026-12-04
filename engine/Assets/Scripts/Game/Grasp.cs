using System;
using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// How a right hand closes round a thing it has no grip of its own for (docs/plans/tasks-v2.md section 5.1):
    /// the thing is laid against the palm where the torch lies in the checked torch grip, and every finger is
    /// closed from the hand's rest toward that grip until it touches the thing. A finger between two poses a hand
    /// can take bends as a hand bends, so any new thing needs only its shape.
    /// </summary>
    public static class Grasp
    {
        [Serializable] public class Bone { public string name = ""; public float[] r = null; }
        [Serializable] public class Grip { public string name = ""; public float perM = 100; public float[] at = null, turn = null; public Bone[] bones = null; }
        [Serializable] class Grips { public Grip[] grips = null; }

        /// <summary>
        /// A thing as the hand feels it (metres, about its own middle): a box, or round (a cylinder along y).
        /// Lower: how far it looks down from the way the fingers point (degrees), so it looks level with the forearm raised.
        /// Outward: how far it looks out from it, so the forearm comes from the side.
        /// Tray: it lies on the open palm. Otherwise the palm is at its left side, its top toward the thumb.
        /// </summary>
        public struct Shape { public Vector3 Half; public bool Round, Tray; public float Lower, Outward; }

        public const float FingerM = 0.0085f, PalmM = 0.004f, TorchRadiusM = 0.0195f;

        public static Shape Of(string kind)
        {
            if (kind == "salt") return new Shape { Half = new Vector3(0.034f, 0.045f, 0.034f), Round = true };
            if (kind == "camera") return new Shape { Half = new Vector3(0.062f, 0.04f, 0.026f), Lower = 40, Outward = 22 };
            return new Shape { Half = Vector3.one * 0.045f, Tray = true };
        }

        public static Grip[] Load(string character)
        {
            var text = Resources.Load<TextAsset>("Things/body_" + character);
            return text != null ? JsonUtility.FromJson<Grips>(text.text).grips : null;
        }

        /// <summary>glTF's axes in Unity's (x turned round).</summary>
        public static Vector3 At(float[] a) { return new Vector3(-a[0], a[1], a[2]); }
        public static Quaternion Turn(float[] q) { return new Quaternion(q[0], -q[1], -q[2], q[3]); }

        public class Fit
        {
            /// <summary>Where the thing's middle lies in the hand bone, and how it is turned there.</summary>
            public Vector3 At;
            public Quaternion Turn;
            /// <summary>The wrist as Blender bent it for this grip (the hand to its forearm), if the grip has one.</summary>
            public Quaternion? Wrist;
            public float PerM;
            /// <summary>Each finger bone's turn.</summary>
            public readonly Dictionary<string, Quaternion> Fingers = new Dictionary<string, Quaternion>();
        }

        static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        /// <summary>The grip made in Blender for this thing (tools/art/blender/build_thing_grips.py); closed on its shape if there is none.</summary>
        public static Fit For(Dictionary<string, Transform> bones, Grip[] list, string kind)
        {
            foreach (var g in list)
            {
                if (g.name != kind) continue;
                var made = new Fit { PerM = g.perM, At = At(g.at), Turn = Turn(g.turn) };
                // A pane's own axes: z the way the fingers point, y out of it toward the hand.
                if (kind == BodyPose.Glass) made.Turn *= Quaternion.LookRotation(Vector3.up, Vector3.back);
                foreach (var b in g.bones)
                {
                    if (b.name != "RightHand") made.Fingers[b.name] = Turn(b.r);
                    else made.Wrist = Turn(b.r);
                }
                return made;
            }
            return Make(bones, list[0], Of(kind));
        }

        /// <summary>bones: the right hand's, by plain name (RightHandIndex1...), standing in their rest pose; left as they were.</summary>
        public static Fit Make(Dictionary<string, Transform> bones, Grip torch, Shape shape)
        {
            var hand = bones["RightHand"];
            var closed = new Dictionary<string, Quaternion>();
            foreach (var b in torch.bones) if (b.name != "RightHand") closed[b.name] = Turn(b.r);
            var rest = new Dictionary<string, Quaternion>();
            foreach (var name in closed.Keys) rest[name] = bones[name].localRotation;
            float perM = torch.perM;
            Vector3 P(string n) { return hand.InverseTransformPoint(bones[n].position) / perM; }
            Vector3 mid = P("RightHandMiddle1"), axis = (Turn(torch.turn) * Vector3.forward).normalized;
            // Along the fingers, across the palm toward the thumb, and out of the palm: as the torch lies in it.
            var middle = At(torch.at) / perM;
            var grip = middle + axis * Vector3.Dot(mid * 0.75f - middle, axis);
            var along = (mid - axis * Vector3.Dot(mid, axis)).normalized;
            var outward = grip - mid * 0.75f;
            outward -= axis * Vector3.Dot(outward, axis) + along * Vector3.Dot(outward, along);
            var n = outward.normalized;
            var f = new Fit { PerM = perM };
            Vector3 touch = grip - n * TorchRadiusM, at;
            if (shape.Tray)
            {
                f.Turn = Quaternion.LookRotation(along, n);
                at = touch + n * (shape.Half.y + PalmM) + along * 0.015f;
            }
            else
            {
                // Its own z is the way the fingers point, so a camera looks ahead in either hand.
                var up = axis;
                var x = -n;
                f.Turn = Quaternion.LookRotation(Vector3.Cross(x, up), up) * Quaternion.Euler(shape.Lower, shape.Outward, 0);
                // How far the thing comes toward the palm, however it is turned.
                var toward = Quaternion.Inverse(f.Turn) * n;
                float deep = shape.Round ? shape.Half.x : Mathf.Abs(toward.x) * shape.Half.x + Mathf.Abs(toward.y) * shape.Half.y + Mathf.Abs(toward.z) * shape.Half.z;
                at = touch + n * (deep + PalmM);
                if (!shape.Round) at += along * 0.02f;
            }
            f.At = at * perM;
            var back = Quaternion.Inverse(f.Turn);
            foreach (var digit in Digits)
            {
                float best = 0;
                for (int i = 1; i <= 40; i++)
                {
                    float t = i / 40f;
                    for (int j = 1; j <= 3; j++)
                    {
                        string name = "RightHand" + digit + j;
                        bones[name].localRotation = Quaternion.Slerp(rest[name], closed[name], t);
                    }
                    bool free = true;
                    for (int j = 2; j <= 3 && free; j++)
                    {
                        Vector3 a = P("RightHand" + digit + j), b = Tip(bones, digit, j, hand, perM);
                        for (int k = 0; k <= 4 && free; k++) free = Off(shape, back * (Vector3.Lerp(a, b, k / 4f) - at)) > FingerM * 0.8f;
                    }
                    if (!free) break;
                    best = t;
                }
                for (int j = 1; j <= 3; j++)
                {
                    string name = "RightHand" + digit + j;
                    f.Fingers[name] = Quaternion.Slerp(rest[name], closed[name], best);
                    bones[name].localRotation = rest[name];
                }
            }
            return f;
        }

        /// <summary>A finger joint's far end; the last one's is as long again as the one before it.</summary>
        static Vector3 Tip(Dictionary<string, Transform> bones, string digit, int j, Transform hand, float perM)
        {
            var here = bones["RightHand" + digit + j];
            var next = j < 3 ? bones["RightHand" + digit + (j + 1)].position : here.TransformPoint(here.localPosition * 0.8f);
            return hand.InverseTransformPoint(next) / perM;
        }

        /// <summary>How far a point is off the thing's surface (metres; inside below 0).</summary>
        public static float Off(Shape s, Vector3 p)
        {
            if (s.Round)
            {
                var q = new Vector2(new Vector2(p.x, p.z).magnitude - s.Half.x, Mathf.Abs(p.y) - s.Half.y);
                return Mathf.Min(Mathf.Max(q.x, q.y), 0) + Vector2.Max(q, Vector2.zero).magnitude;
            }
            var d = new Vector3(Mathf.Abs(p.x), Mathf.Abs(p.y), Mathf.Abs(p.z)) - s.Half;
            return Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0) + Vector3.Max(d, Vector3.zero).magnitude;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// How thick someone is, clothes and all, measured once on their own mesh in its rest pose: the torso in slices
    /// that go with the back, the thighs as tapered rolls. An arm is kept out of these (BodyPose).
    /// </summary>
    class BodyShape
    {
        const int Slices = 16;
        const float SliceM = 0.04f, MostOf = 0.95f, ArmMostOf = 0.8f;

        struct Slice { public float X, Z, Wide, Deep; public bool Known; }
        class Thigh { public Transform Top, Knee; public float AtTop, AtKnee; }

        readonly Transform back;
        readonly Quaternion rest;
        readonly float below;
        readonly Slice[] slices = new Slice[Slices];
        readonly List<Thigh> thighs = new List<Thigh>();
        /// <summary>Half as thick as the arm is below the elbow, left and right.</summary>
        public readonly float LeftArm, RightArm;

        public BodyShape(Transform root, Dictionary<string, Transform> bones)
        {
            back = bones["Spine1"];
            rest = Quaternion.Inverse(root.rotation) * back.rotation;
            below = Slices * SliceM * 0.6f;
            var of = new Dictionary<string, List<Vector3>>();
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                var names = skin.bones.Select(b => b.name.Substring(b.name.IndexOf(':') + 1)).ToArray();
                var weights = mesh.boneWeights;
                var baked = new Mesh();
                skin.BakeMesh(baked, true);
                var v = baked.vertices;
                var to = Matrix4x4.Rotate(Quaternion.Inverse(root.rotation)) * Matrix4x4.Translate(-root.position) * skin.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length && i < weights.Length; i++)
                {
                    string n = names[weights[i].boneIndex0];
                    if (!of.TryGetValue(n, out var list)) of[n] = list = new List<Vector3>();
                    list.Add(to.MultiplyPoint3x4(v[i]));
                }
                if (Application.isPlaying) Object.Destroy(baked); else Object.DestroyImmediate(baked);
            }
            Vector3 At(string n) { return Quaternion.Inverse(root.rotation) * (bones[n].position - root.position); }
            IEnumerable<Vector3> On(params string[] n) { return n.Where(of.ContainsKey).SelectMany(x => of[x]); }
            var mid = At("Spine1");
            var torso = On("Hips", "Spine", "Spine1", "Spine2").Select(p => p - mid).ToList();
            for (int i = 0; i < Slices; i++)
            {
                float y = (i + 0.5f) * SliceM - below;
                var here = torso.Where(p => Mathf.Abs(p.y - y) < SliceM * 0.75f).ToList();
                if (here.Count < 12) continue;
                float rear = Of(here.Select(p => p.z), 0.03f), front = Of(here.Select(p => p.z), 0.97f), l = Of(here.Select(p => p.x), 0.03f), r = Of(here.Select(p => p.x), 0.97f);
                slices[i] = new Slice { Known = true, X = (l + r) / 2, Z = (rear + front) / 2, Wide = (r - l) / 2, Deep = (front - rear) / 2 };
            }
            foreach (var side in new[] { "Left", "Right" })
            {
                Vector3 top = At(side + "UpLeg"), knee = At(side + "Leg"), along = knee - top;
                var leg = On(side + "UpLeg").Select(p => (t: Vector3.Dot(p - top, along) / along.sqrMagnitude, p)).Select(x => (x.t, d: (x.p - top - along * x.t).magnitude)).ToList();
                float h = Of(leg.Where(x => x.t > 0.15f && x.t < 0.45f).Select(x => x.d), MostOf);
                float k = Of(leg.Where(x => x.t > 0.65f && x.t < 0.95f).Select(x => x.d), MostOf);
                if (h > 0 && k > 0) thighs.Add(new Thigh { Top = bones[side + "UpLeg"], Knee = bones[side + "Leg"], AtTop = h + (h - k) * 0.4f, AtKnee = k - (h - k) * 0.4f });
            }
            float Thick(string side)
            {
                Vector3 e = At(side + "ForeArm"), along = At(side + "Hand") - e;
                return Of(On(side + "ForeArm").Select(p => p - e).Where(p => Vector3.Dot(p, along) / along.sqrMagnitude < 0.35f).Select(p => Vector3.ProjectOnPlane(p, along.normalized).magnitude), ArmMostOf);
            }
            LeftArm = Thick("Left");
            RightArm = Thick("Right");
        }

        static float Of(IEnumerable<float> all, float share)
        {
            var s = all.OrderBy(x => x).ToList();
            return s.Count == 0 ? 0 : s[Mathf.Clamp(Mathf.RoundToInt(share * (s.Count - 1)), 0, s.Count - 1)];
        }

        public override string ToString()
        {
            return "torso " + string.Join(" ", slices.Select(s => s.Known ? (s.Wide * 100).ToString("F0") + "x" + (s.Deep * 100).ToString("F0") : "-")) +
                " thighs " + string.Join(" ", thighs.Select(t => (t.AtTop * 100).ToString("F1") + ">" + (t.AtKnee * 100).ToString("F1"))) + " arms " + (LeftArm * 100).ToString("F1") + " " + (RightArm * 100).ToString("F1");
        }

        /// <summary>How deep a ball of this radius is in the body; and how far it must go along `way` to be out, and up, off a thigh that lies level.</summary>
        public float Depth(Vector3 at, float radius, Vector3 way, out float exit, out float lift, float keep = 0.4f)
        {
            float deepest = exit = lift = 0;
            var turn = back.rotation * Quaternion.Inverse(rest);
            var p = Quaternion.Inverse(turn) * (at - back.position);
            float f = (p.y + below) / SliceM - 0.5f;
            int i = Mathf.FloorToInt(f);
            if (i >= 0 && i + 1 < Slices && slices[i].Known && slices[i + 1].Known)
            {
                Slice a = slices[i], b = slices[i + 1];
                float t = f - i;
                float x = p.x - Mathf.Lerp(a.X, b.X, t), z = p.z - Mathf.Lerp(a.Z, b.Z, t), wide = Mathf.Lerp(a.Wide, b.Wide, t) + radius, deep = Mathf.Lerp(a.Deep, b.Deep, t) + radius;
                float k = Mathf.Sqrt(x * x / (wide * wide) + z * z / (deep * deep)), r = Mathf.Sqrt(x * x + z * z);
                if (k < 1)
                {
                    deepest = k > 0.05f ? Mathf.Min((1 - k) * r / k, Mathf.Min(wide, deep)) : Mathf.Min(wide, deep);
                    var side = Quaternion.Inverse(turn) * way;
                    exit = Mathf.Min(deepest * 2.5f, Mathf.Max(0, wide * Mathf.Sqrt(Mathf.Max(0, 1 - z * z / (deep * deep))) - x * Mathf.Sign(side.x)));
                }
            }
            foreach (var leg in thighs)
            {
                Vector3 top = leg.Top.position, along = leg.Knee.position - top;
                float t = Vector3.Dot(at - top, along) / along.sqrMagnitude;
                if (t < 0 || t > 1.15f) continue;
                var off = at - top - along * t;
                float R = Mathf.Lerp(leg.AtTop, leg.AtKnee, t) + radius, depth = R - off.magnitude;
                if (depth <= 0) continue;
                // The hip's end is in the torso, and past the knee it thins out.
                depth *= Mathf.Clamp01(t / 0.12f) * Mathf.Clamp01((1.15f - t) / 0.15f);
                deepest = Mathf.Max(deepest, depth);
                var w = Vector3.ProjectOnPlane(way, along.normalized).normalized;
                float o = Vector3.Dot(off, w), h2 = off.sqrMagnitude - o * o;
                float level = Mathf.InverseLerp(0.85f, 0.55f, -along.normalized.y);
                exit = Mathf.Max(exit, (1 - (1 - keep) * level) * Mathf.Min(depth * 2.5f, Mathf.Sqrt(Mathf.Max(0, R * R - h2)) - o));
                w = Vector3.ProjectOnPlane(Vector3.up, along.normalized).normalized;
                o = Vector3.Dot(off, w);
                lift = Mathf.Max(lift, level * Mathf.Min(depth * 2.5f, Mathf.Sqrt(Mathf.Max(0, R * R - off.sqrMagnitude + o * o)) - o));
            }
            return deepest;
        }
    }
}

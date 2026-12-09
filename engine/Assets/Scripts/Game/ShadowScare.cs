using System;
using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// A shadow that watches (config scares.shadow; ShadowLogic): now and then, out of your view, a still dark figure
    /// (a tall man in a long coat and a top hat: tools/art/blender/build_watcher.py) comes to stand in a far doorway on
    /// your floor that you could see down to. It never moves. It is gone when your torch finds it, when you come near,
    /// when you look away once you have seen it, after a long stare, or if you never look. Only you see it.
    /// </summary>
    public class ShadowScare
    {
        /// <summary>Looks only: how far out of the doorway, on your side, he stands (framed by it, and seen down a
        /// corridor even when the doorway is in its side wall).</summary>
        const float OutM = 0.3f;

        // Looks only (the model: build_watcher.py, 2.13 m to the hat's top, facing +z).
        static readonly Color Coat = new Color(0.012f, 0.013f, 0.016f);
        // Bright (they hold out at the far end of a dark corridor) but under the bloom's 2.5: no ghostly glow.
        static readonly Color EyeColour = new Color(1.9f, 1.85f, 1.65f);
        const float EyeHeightM = 1.75f, EyeForwardM = 0.13f, EyeApartM = 0.075f, EyeM = 0.03f;
        /// <summary>Looks only: the eyes are never smaller than this angle (radians, about 2 px at 1080p), far or near.</summary>
        const float EyeMinRad = 0.0022f;
        readonly List<Transform> glints = new List<Transform>();

        readonly object c, torch;
        ShadowLogic logic;
        readonly List<Vector3> doors = new List<Vector3>();
        /// <summary>Each doorway's normal (across its wall), in Unity's frame.</summary>
        readonly List<Vector3> across = new List<Vector3>();
        readonly System.Random dice = new System.Random();
        readonly Transform figure;
        Vector3 at;

        /// <summary>A try-it run: he comes as soon as a doorway allows.</summary>
        public bool Always;

        public ShadowScare(object config, MapInfo map, WorldData world)
        {
            c = Json.Obj(Json.Obj(config, "scares"), "shadow");
            torch = Json.Obj(config, "flashlight");
            logic = new ShadowLogic(c);
            foreach (var d in map.Doors)
            {
                var a = Coords.Place(world, d.At.X, d.At.Z);
                // A door on an "x" wall (the wall runs along x) opens across z, and the other way round.
                var b = d.Axis == "x" ? Coords.Place(world, d.At.X, d.At.Z + 1) : Coords.Place(world, d.At.X + 1, d.At.Z);
                doors.Add(a);
                var n = b - a; n.y = 0;
                across.Add(n.normalized);
            }
            var model = Resources.Load<GameObject>("Things/watcher");
            if (model == null) { Debug.LogWarning("No watcher model"); return; }
            var made = UnityEngine.Object.Instantiate(model);
            made.name = "Watcher";
            UnityEngine.Object.DontDestroyOnLoad(made);
            foreach (var r in made.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // Black on a black corridor end is nothing at all: a breath above black, so he reads as a shape.
                foreach (var m in r.materials)
                    if (m.HasProperty("emissiveFactor")) m.SetVector("emissiveFactor", (Vector4)Coat);
            }
            // Two faint pale points where his eyes are: what you see first, down a dark corridor.
            var glint = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "watcher eyes" };
            glint.SetColor("_BaseColor", EyeColour);
            foreach (var side in new[] { -1f, 1f })
            {
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.Object.Destroy(eye.GetComponent<Collider>());
                eye.name = "eye";
                eye.transform.SetParent(made.transform, false);
                eye.transform.localPosition = new Vector3(side * EyeApartM / 2, EyeHeightM, EyeForwardM);
                eye.transform.localScale = Vector3.one * EyeM;
                glints.Add(eye.transform);
                var er = eye.GetComponent<MeshRenderer>();
                er.sharedMaterial = glint;
                er.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            figure = made.transform;
            made.SetActive(false);
            Debug.Log("Shadow: may stand in " + doors.Count + " doorways");
        }

        /// <summary>
        /// Each frame. myX, myZ: where you stand on the map; clear: the map's line of sight from you; beam: your torch's
        /// light now (0 off); may and take as for the other frights.
        /// </summary>
        Vector3 lastEye;
        double jumpedAt = double.NegativeInfinity;
        const float JumpM = 2f;
        const double SettleSec = 0.5;

        public void Update(double now, float dt, Camera eyes, double myX, double myZ, Func<double, double, bool> clear, float beam, bool may, Func<bool> take)
        {
            if (figure == null) return;
            var eye = eyes.transform.position;
            // After a jump (a test's teleport, a respawn) the camera and the map can be a frame apart: wait to settle.
            if ((eye - lastEye).sqrMagnitude > JumpM * JumpM) jumpedAt = now;
            lastEye = eye;
            if (!logic.Standing)
            {
                if (now - jumpedAt < SettleSec) return;
                if (!may || !(Always || logic.Due(now))) return;
                if (!Always && dice.NextDouble() >= Json.Num(c, "chance")) return;
                if (!Find(eyes, myX, myZ, clear, out at) || !take()) return;
                logic.Place(now);
                var toMe = eye - at;
                toMe.y = 0;
                figure.SetPositionAndRotation(at, Quaternion.LookRotation(toMe.normalized, Vector3.up));
                figure.gameObject.SetActive(true);
                DressedRooms.Current?.LightMovable(figure.gameObject, at.y);
                Debug.Log("Shadow stands at " + at.ToString("0.0") + ", " + Vector3.Distance(eye, at).ToString("0.0") + " m away");
                return;
            }
            var chest = at + Vector3.up * 1.4f;
            float dist = new Vector2(eye.x - at.x, eye.z - at.z).magnitude;
            foreach (var e in glints) e.localScale = Vector3.one * Mathf.Max(EyeM, dist * EyeMinRad);
            bool seen = InView(eyes, chest) && clear(MapX(at, eye, myX), MapZ(at, eye, myZ));
            var to = chest - eye;
            bool lit = beam > 0 && to.magnitude < Json.Num(torch, "coneM") && Vector3.Angle(eyes.transform.forward, to) < Json.Num(torch, "coneHalfAngleDeg");
            string why = logic.Update(now, dt, dist, seen, lit, may);
            if (why != null)
            {
                figure.gameObject.SetActive(false);
                Debug.Log("Shadow gone (" + why + ") after seen " + logic.SeenFor.ToString("0.0") + " s");
                if (Always) Always = false;
            }
        }

        /// <summary>A night begins or ends: no one in any doorway, and the clock between his visits starts afresh.</summary>
        public void NewNight()
        {
            logic = new ShadowLogic(c);
            if (figure != null) figure.gameObject.SetActive(false);
        }

        /// <summary>A doorway on your floor, minM to maxM away, in plain sight down the map, but out of your view now.</summary>
        bool Find(Camera eyes, double myX, double myZ, Func<double, double, bool> clear, out Vector3 found)
        {
            var eye = eyes.transform.position;
            var feet = eye.y - 1.6f;
            var choices = new List<Vector3>();
            for (int i = 0; i < doors.Count; i++)
            {
                var d = doors[i];
                if (Mathf.Abs(d.y - feet) > 1) continue;
                var flat = new Vector3(d.x - eye.x, 0, d.z - eye.z);
                float dist = flat.magnitude;
                if (dist < Json.Num(c, "minM") || dist > Json.Num(c, "maxM")) continue;
                var n = across[i];
                var spot = d + n * (Vector3.Dot(-flat, n) >= 0 ? OutM : -OutM);
                if (InView(eyes, spot + Vector3.up * 1.2f) || InView(eyes, spot + Vector3.up * 0.2f)) continue;
                if (!clear(MapX(spot, eye, myX), MapZ(spot, eye, myZ))) continue;
                choices.Add(spot);
            }
            found = choices.Count > 0 ? choices[dice.Next(choices.Count)] : Vector3.zero;
            return choices.Count > 0;
        }

        // A Unity point on your floor as a map point: moved as the map moves you (the camera stands where you do).
        static double MapX(Vector3 p, Vector3 eye, double myX) { return p.x - eye.x + myX; }
        static double MapZ(Vector3 p, Vector3 eye, double myZ) { return -(p.z - eye.z) + myZ; }

        static bool InView(Camera eyes, Vector3 p)
        {
            var v = eyes.WorldToViewportPoint(p);
            return v.z > 0 && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f;
        }
    }
}

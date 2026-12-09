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
        /// <summary>Looks only: how far into the doorway, beyond its middle, he stands.</summary>
        const float BeyondM = 0.35f;

        readonly object c, torch;
        readonly ShadowLogic logic;
        readonly List<Vector3> doors = new List<Vector3>();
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
            foreach (var d in map.Doors) doors.Add(Coords.Place(world, d.At.X, d.At.Z));
            var model = Resources.Load<GameObject>("Things/watcher");
            if (model == null) { Debug.LogWarning("No watcher model"); return; }
            var made = UnityEngine.Object.Instantiate(model);
            made.name = "Watcher";
            UnityEngine.Object.DontDestroyOnLoad(made);
            foreach (var r in made.GetComponentsInChildren<MeshRenderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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

        /// <summary>A doorway on your floor, minM to maxM away, in plain sight down the map, but out of your view now.</summary>
        bool Find(Camera eyes, double myX, double myZ, Func<double, double, bool> clear, out Vector3 found)
        {
            var eye = eyes.transform.position;
            var feet = eye.y - 1.6f;
            var choices = new List<Vector3>();
            foreach (var d in doors)
            {
                if (Mathf.Abs(d.y - feet) > 1) continue;
                var flat = new Vector3(d.x - eye.x, 0, d.z - eye.z);
                float dist = flat.magnitude;
                if (dist < Json.Num(c, "minM") || dist > Json.Num(c, "maxM")) continue;
                var spot = d + flat.normalized * BeyondM;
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

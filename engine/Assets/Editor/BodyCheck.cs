using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Haunted.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>
    /// Checks the bodies' movements (docs/plans/tasks-v2.md section 5.1) without playing: poses every character
    /// with the game's own code, measures every joint from where the bones ended up (never from the solver's own
    /// numbers) and takes pictures from all sides (BodyCheckPictures). Run in batch mode, with graphics:
    /// -executeMethod Haunted.Editor.BodyCheck.Run -out (folder) [-only detective,nurse] [-pictures 0].
    /// Every line that begins "FAIL" is something a person could not do, or that would look wrong.
    /// </summary>
    public static partial class BodyCheck
    {
        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static string folder;
        static bool pictures;
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky" };
        static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        class Subject
        {
            public string Id;
            public bool Low;
            public CharacterBody Body;
            public BodyPose Pose;
            public Dictionary<string, Transform> B = new Dictionary<string, Transform>();
            public Dictionary<string, Vector3> RestAt = new Dictionary<string, Vector3>();
            public Dictionary<string, Quaternion> Rest = new Dictionary<string, Quaternion>();
            public Dictionary<string, float> RestAngle = new Dictionary<string, float>();
            public Lighter Lighter;
            public GameObject Torch;
            public Dictionary<string, GameObject> Things = new Dictionary<string, GameObject>();
            /// <summary>The way they face, whatever way the feet stand.</summary>
            public Quaternion Faces = Quaternion.identity;
            public string Who { get { return Id + (Low ? " low" : ""); } }
            public Vector3 P(string bone) { return B[bone].position; }
        }

        static readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        static int fails;
        static readonly Dictionary<string, (float worst, int count, string where)> worst = new Dictionary<string, (float, int, string)>();

        static string F(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        static bool quiet;
        static int quietFails;

        static void Limit(string what, float value, float max, string where)
        {
            bool over = value > max;
            if (quiet) { if (over) quietFails++; return; }
            worst.TryGetValue(what, out var w);
            worst[what] = (w.where == null || value > w.worst ? value : w.worst, w.count + (over ? 1 : 0), w.where == null || value > w.worst ? where : w.where);
            if (!over) return;
            fails++;
            if (w.count < 400) Debug.Log("FAIL " + what + " " + F(value) + " (most " + F(max) + "): " + where);
        }

        public static void Run()
        {
            try { All(); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); return; }
            EditorApplication.Exit(0);
        }

        static void All()
        {
            folder = Arg("-out");
            if (folder == null) throw new System.ArgumentException("BodyCheck needs -out <folder>");
            pictures = Arg("-pictures") != "0";
            Directory.CreateDirectory(folder);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.transform.rotation = Quaternion.Euler(35, 200, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.5f);
            foreach (var c in CharacterArt.Load().clips) clips[c.name] = c;
            var only = Arg("-only")?.Split(',');
            int done = 0;
            foreach (var c in CharacterArt.Load().characters)
            {
                if (only != null && !only.Contains(c.id)) continue;
                foreach (bool low in new[] { false, true })
                {
                    var s = MakeSubject(c.id, low);
                    if (Arg("-dump") != null) { if (!low) Dump(s); Object.DestroyImmediate(s.Body.Root); continue; }
                    Trust(s);
                    Transfer(s);
                    Still(s);
                    Moving(s);
                    TrustHands(s);
                    Hands(s);
                    if (pictures && !low) Pictures(s);
                    Object.DestroyImmediate(s.Body.Root);
                    done++;
                }
            }
            foreach (var kv in worst.OrderBy(k => k.Key)) Debug.Log("BodyCheck worst " + kv.Key + ": " + F(kv.Value.worst) + (kv.Value.count > 0 ? ", " + kv.Value.count + " OVER" : "") + " at " + kv.Value.where);
            Debug.Log("BodyCheck: " + done + " bodies, " + (fails == 0 && done > 0 ? "ALL WITHIN LIMITS" : fails + " FAILED"));
        }

        /// <summary>-dump 1: the body's shape standing, kneeling at work and at the eye, as text, to see what pokes through what.</summary>
        static void Dump(Subject s)
        {
            foreach (var (name, put) in new (string, System.Action)[] { ("stand", () => Settle(s, "idle", 0.2f, Want(s, 0, true, false))), ("kneel", () => { var (n, w) = WorkPoses(s).First(); Settle(s, "crouch-idle", 0.2f, w); }) })
            {
                put();
                var o = new System.Text.StringBuilder();
                int b = 1;
                foreach (var r in s.Body.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var m = new Mesh();
                    r.BakeMesh(m, true);
                    var v = m.vertices;
                    o.AppendLine("o " + r.name);
                    foreach (var p in v) { var q = r.transform.TransformPoint(p); o.AppendLine("v " + q.x.ToString("F5") + " " + q.y.ToString("F5") + " " + q.z.ToString("F5")); }
                    var i = m.triangles;
                    for (int k = 0; k < i.Length; k += 3) o.AppendLine("f " + (i[k] + b) + " " + (i[k + 1] + b) + " " + (i[k + 2] + b));
                    b += v.Length;
                    Object.DestroyImmediate(m);
                }
                File.WriteAllText(Path.Combine(folder, s.Id + "-" + name + ".obj"), o.ToString());
            }
        }

        static Subject MakeSubject(string id, bool low)
        {
            var s = new Subject { Id = id, Low = low, Body = CharacterBody.Make(id, low, 1.8f) };
            foreach (var t in s.Body.Root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("mixamorig:")) { s.B[t.name.Substring(10)] = t; s.Rest[t.name.Substring(10)] = t.localRotation; s.RestAt[t.name.Substring(10)] = t.localPosition; }
            foreach (var side in new[] { "Left", "Right" })
            {
                MeasureWrist(s, side, out float flex, out float bend);
                s.RestAngle[side + "flex"] = flex;
                s.RestAngle[side + "bend"] = bend;
            }
            s.Pose = BodyPose.Make(s.Body.Root.transform, id);
            s.Torch = BodyTorch.Make(id, s.Pose.TorchAt)?.Root;
            if (s.Torch == null) throw new System.Exception("no torch for " + id);
            // Empty hands: nothing of the model's own is drawn in them (the torch is the game's).
            foreach (var r in s.Body.Root.GetComponentsInChildren<MeshRenderer>())
                if (!r.transform.IsChildOf(s.Torch.transform) && (r.transform.IsChildOf(s.B["LeftHand"]) || r.transform.IsChildOf(s.B["RightHand"]))) throw new System.Exception(s.Who + " still holds " + r.name);
            var art = CharacterArt.Load().Of(id);
            int Triangles(GameObject g) { int n = 0; foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) n += r.sharedMesh.triangles.Length / 3; return n; }
            var full = CharacterBody.FromModel(low && art.low != null ? art.low : art.model, "whole", 1.8f);
            Debug.Log("BodyCheck note: " + s.Who + " put away " + (Triangles(full.Root) - Triangles(s.Body.Root)) + " skinned triangles and " +
                s.Body.Root.GetComponentsInChildren<MeshRenderer>(true).Count(r => !r.gameObject.activeSelf && (r.transform.IsChildOf(s.B["LeftHand"]) || r.transform.IsChildOf(s.B["RightHand"])) && !r.transform.IsChildOf(s.Torch.transform)) + " pieces");
            Object.DestroyImmediate(full.Root);
            s.Lighter = new Lighter(s.Pose.LighterAt);
            s.Lighter.InHand();
            MakeThings(s);
            return s;
        }

        // ------------------------------------------------------------ measuring, from the bones' places alone

        static Vector3 Palm(Subject s, string side)
        {
            return Vector3.Cross(s.P(side + "HandPinky1") - s.P(side + "HandIndex1"), s.P(side + "HandMiddle1") - s.P(side + "Hand")).normalized * (side == "Right" ? 1 : -1);
        }

        /// <summary>How the hand is bent on the forearm: toward the palm or back, and sideways.</summary>
        static void MeasureWrist(Subject s, string side, out float flex, out float bend)
        {
            Vector3 wrist = s.P(side + "Hand"), arm = (wrist - s.P(side + "ForeArm")).normalized;
            Vector3 fingers = (s.P(side + "HandMiddle1") - wrist).normalized, palm = Palm(s, side);
            Vector3 across = Vector3.Cross(fingers, palm).normalized;
            flex = Mathf.Asin(Mathf.Clamp(Vector3.Dot(arm, palm), -1, 1)) * Mathf.Rad2Deg;
            bend = Mathf.Asin(Mathf.Clamp(Vector3.Dot(arm, across), -1, 1)) * Mathf.Rad2Deg;
        }

        /// <summary>How far a finger's joint is bent toward the palm (degrees; below 0, backward).</summary>
        static float FingerBend(Subject s, string side, string f, int j)
        {
            string n = side + "Hand" + f;
            Vector3 a = j == 1 ? s.P(side + "HandMiddle1") - s.P(side + "Hand") : s.P(n + j) - s.P(n + (j - 1));
            Vector3 b = s.P(n + (j + 1)) - s.P(n + j);
            // Round the line of the knuckles, which every finger joint bends about.
            Vector3 axis = Vector3.Cross(s.P(side + "HandMiddle1") - s.P(side + "Hand"), Palm(s, side)).normalized;
            a -= axis * Vector3.Dot(a, axis);
            b -= axis * Vector3.Dot(b, axis);
            return Vector3.SignedAngle(a, b, axis);
        }

        /// <summary>How far the forearm and hand are turned from a handshake (degrees).</summary>
        static float Twist(Subject s, string side)
        {
            Vector3 u = (s.P(side + "ForeArm") - s.P(side + "Arm")).normalized, f = (s.P(side + "Hand") - s.P(side + "ForeArm")).normalized;
            Vector3 hinge = Vector3.Cross(u, f);
            if (hinge.magnitude < 0.12f) return 0;
            Vector3 inward = hinge.normalized * (side == "Right" ? 1 : -1), palm = Palm(s, side);
            palm -= f * Vector3.Dot(palm, f);
            return palm.magnitude < 0.3f ? 0 : Vector3.Angle(inward, palm);
        }

        static float Seg(Vector3 p, Vector3 a, Vector3 b)
        {
            float t = Mathf.Clamp01(Vector3.Dot(p - a, b - a) / Mathf.Max(1e-9f, (b - a).sqrMagnitude));
            return Vector3.Distance(p, a + (b - a) * t);
        }

        static float Asin(float v) { return Mathf.Asin(Mathf.Clamp(v, -1, 1)) * Mathf.Rad2Deg; }

        static void Joints(Subject s, string where, bool rightGrips, bool leftGrips, bool rightArm, bool leftArm)
        {
            var root = s.Body.Root.transform;
            foreach (var side in new[] { "Left", "Right" })
            {
                bool grips = side == "Left" ? leftGrips : rightGrips, arm = side == "Left" ? leftArm : rightArm;
                string at = s.Who + ", " + where + ", " + side.ToLower();
                if (arm)
                {
                    Vector3 u = s.P(side + "ForeArm") - s.P(side + "Arm"), f = s.P(side + "Hand") - s.P(side + "ForeArm");
                    Limit("elbow bend", Vector3.Angle(u, f), 142, at);
                    MeasureWrist(s, side, out float flex, out float bend);
                    Limit("wrist bent", Mathf.Abs(flex - s.RestAngle[side + "flex"]), 47, at);
                    Limit("wrist sideways", Mathf.Abs(bend - s.RestAngle[side + "bend"]), where.Contains("at the eye") || where.Contains("placing") ? 31 : 29, at);
                    Limit("forearm twist", Twist(s, side), 88, at);
                    // The elbow: not up by the ear, not across the body, not wrenched behind.
                    Vector3 o = Quaternion.Inverse(s.Faces) * u.normalized;
                    Limit("elbow raised", Asin(o.y), where.Contains("at the eye") ? 25 : 15, at);
                    Limit("elbow across", Asin(-o.x * (side == "Right" ? 1 : -1)), where.Contains("placing") ? 40 : where.Contains("at the eye") ? 18 : 25, at);
                    Limit("elbow behind", Asin(-o.z), 50, at);
                }
                if (!grips) continue;
                foreach (var finger in Fingers)
                    for (int j = 1; j <= 3; j++)
                    {
                        float bent = FingerBend(s, side, finger, j);
                        Limit("finger joint " + j, bent, j == 1 ? 98 : j == 2 ? 110 : 80, at + " " + finger);
                        Limit("finger back", -bent, 12, at + " " + finger + j);
                    }
                // The hook (owner, 2026-11-30): the little finger lies beside the ring finger, along it.
                for (int j = 1; j <= 3; j++)
                {
                    string pinky = side + "HandPinky", ring = side + "HandRing";
                    Vector3 p = s.P(pinky + (j + 1));
                    float d = Enumerable.Range(1, 3).Min(k => Seg(p, s.P(ring + k), s.P(ring + (k + 1))));
                    Limit("little finger off the ring finger (mm)", d * 1000, 28, at + " " + j);
                    Limit("little finger apart (deg)", Vector3.Angle(s.P(pinky + (j + 1)) - s.P(pinky + j), s.P(ring + (j + 1)) - s.P(ring + j)), 26, at + " " + j);
                }
            }
            Limit("head bent", Vector3.Angle(s.B["Head"].up, root.up), 80, s.Who + ", " + where);
            foreach (var (b, most) in new[] { ("Spine", 35f), ("Spine1", 32f), ("Spine2", 32f), ("Neck", 45f), ("Head", 45f) })
                Limit("bend at " + b, Quaternion.Angle(s.B[b].localRotation, s.Rest[b]), most, s.Who + ", " + where);
        }

        // ------------------------------------------------------------ poses

        static void Clip(Subject s, string clip, float share)
        {
            var c = clips[clip];
            c.SampleAnimation(s.Body.Root, c.length * share);
            s.Body.AfterAnimation();
        }

        static BodyPose.Wanted Want(Subject s, float pitch, bool on, bool lighter)
        {
            return new BodyPose.Wanted { Up = true, Torch = true, TorchOn = on, Thing = lighter ? "lighter" : "", Pour = -1, PitchDeg = pitch, Facing = s.Faces };
        }

        /// <summary>Puts a pose straight on: the eased parts run until they are still.</summary>
        static void Settle(Subject s, string clip, float share, BodyPose.Wanted w)
        {
            s.Pose.Snap(w);
            for (int i = 0; i < 40; i++) { Clip(s, clip, share); s.Pose.Apply(w, 0.05f); }
            s.Torch.SetActive(w.Torch);
            ShowThing(s);
        }

        static readonly (string clip, float share)[] Phases =
        {
            ("idle", 0.1f), ("idle", 0.6f), ("walk", 0), ("walk", 0.25f), ("walk", 0.5f), ("walk", 0.75f), ("run", 0), ("run", 0.25f), ("run", 0.5f), ("run", 0.75f),
            ("crouch-idle", 0.2f), ("crouch-walk", 0), ("crouch-walk", 0.25f), ("crouch-walk", 0.5f), ("crouch-walk", 0.75f),
        };

        static void Still(Subject s)
        {
            foreach (var (clip, share) in Phases)
            {
                foreach (float pitch in new[] { -60f, -30f, 0f, 30f, 60f })
                    foreach (bool lighter in new[] { false, true })
                    {
                        string where = clip + " " + F(share) + ", looking " + F(pitch) + (lighter ? ", lighter" : "");
                        Settle(s, clip, share, Want(s, pitch, true, lighter));
                        Joints(s, where, true, lighter, true, lighter);
                        Things(s, where, pitch, lighter, false, Vector3.zero);
                        if (!s.Low && lighter && (pitch == 0 || Mathf.Abs(pitch) > 50)) Inside(s, where, true, true);
                    }
                Settle(s, clip, share, Want(s, 0, false, false));
                Joints(s, clip + " torch off", true, false, false, false);
                if (!s.Low) Inside(s, clip + " " + F(share) + " torch off", true, false);
            }
            foreach (var (name, w) in WorkPoses(s))
            {
                Settle(s, "crouch-idle", 0.2f, w);
                Joints(s, name, true, true, true, true);
                Things(s, name, w.PitchDeg, true, true, w.At);
                if (!s.Low) Inside(s, name, true, true);
            }
        }

        static IEnumerable<(string, BodyPose.Wanted)> WorkPoses(Subject s)
        {
            foreach (float away in new[] { 0.76f, 0.79f, 0.84f, 1.3f })
                foreach (float side in new[] { -0.15f, 0, 0.15f })
                    foreach (float high in new[] { 0.56f, 0.63f, 0.7f })
                    {
                        var w = Want(s, -25, true, true);
                        w.Work = w.Open = true;
                        w.At = new Vector3(side, high, away);
                        yield return ("working " + F(away * 100) + " cm away, " + F(side * 100) + " aside, " + F(high * 100) + " high", w);
                    }
        }

        static void Things(Subject s, string where, float pitch, bool lighter, bool work, Vector3 at)
        {
            var look = s.Faces * Quaternion.Euler(-pitch, 0, 0) * Vector3.forward;
            if (work) Limit("torch off the work (deg)", Vector3.Angle(s.Pose.TorchAt.forward, at - s.Pose.TorchAt.position), at.z > 1 ? 30 : 28, s.Who + ", " + where);
            else Limit("torch off the look (deg)", Vector3.Angle(s.Pose.TorchAt.forward, look), pitch < -44 ? 40 : 12, s.Who + ", " + where);
            if (!lighter) return;
            Limit("lighter tilted (deg)", Vector3.Angle(s.Pose.LighterAt.up, Vector3.up), 18, s.Who + ", " + where);
            if (!work || at.z > 1) return;
            Limit("cannot reach", s.Pose.Short ? 1 : 0, 0, s.Who + ", " + where);
            Limit("flame off its spot (mm)", Vector3.Distance(s.Pose.LighterAt.TransformPoint(new Vector3(0, 0.049f * Lighter.InHandScale, 0)), at) * 1000, 25, s.Who + ", " + where);
        }

        // ------------------------------------------------------------ is the checker to be trusted?

        /// <summary>The clips themselves pass; the mistakes the owner caught (a hooked little finger, a wrist bent sideways) fail.</summary>
        static void Trust(Subject s)
        {
            foreach (var clip in new[] { "idle", "walk", "run", "crouch-idle", "crouch-walk" })
            {
                quiet = true;
                quietFails = 0;
                for (int i = 0; i < 8; i++)
                {
                    Clip(s, clip, i / 8f);
                    Joints(s, "clip " + clip, false, false, true, true);
                }
                quiet = false;
                if (quietFails > 0) Debug.Log("BodyCheck note: the clip " + clip + " itself is past limits " + quietFails + " times, " + s.Who);
            }
            var w = Want(s, 0, true, true);
            quietFails = 0;
            foreach (var m in s.Body.Root.GetComponentsInChildren<SkinnedMeshRenderer>()) if (!m.sharedMesh.isReadable) Debug.Log("BodyCheck note: not readable " + m.name);
            Settle(s, "idle", 0.1f, w);
            // As it was: its first two joints hardly bent, while the ring finger's are.
            s.B["LeftHandPinky1"].localRotation = s.Rest["LeftHandPinky1"];
            MustFail(s, "hooked little finger");
            Settle(s, "idle", 0.1f, w);
            s.B["LeftHand"].rotation = Quaternion.AngleAxis(60, Palm(s, "Left")) * s.B["LeftHand"].rotation;
            MustFail(s, "wrist bent sideways");
            Settle(s, "idle", 0.1f, w);
            s.B["LeftHand"].rotation = Quaternion.AngleAxis(150, (s.P("LeftHand") - s.P("LeftForeArm")).normalized) * s.B["LeftHand"].rotation;
            MustFail(s, "hand wrung round");
            Settle(s, "idle", 0.1f, w);
            s.B["RightHandIndex2"].localRotation = s.Rest["RightHandIndex2"] * Quaternion.Euler(-50, 0, 0);
            s.B["RightHandMiddle2"].localRotation = s.Rest["RightHandMiddle2"] * Quaternion.Euler(50, 0, 0);
            if (FingerBend(s, "Right", "Index", 2) * FingerBend(s, "Right", "Middle", 2) >= 0) { fails++; Debug.Log("FAIL the checker cannot tell which way a finger bends, " + s.Who); }
            MustFail(s, "finger bent back");
            if (s.Low) return;
            // A hand put into the hair and into the belly.
            foreach (var bone in new[] { "Head", "Spine1" })
            {
                Settle(s, "idle", 0.1f, w);
                var into = bone == "Head" ? Vector3.Lerp(s.P("Head"), s.P("HeadTop_End"), 0.5f) : s.P("Spine1") + Vector3.forward * 0.04f;
                s.B["LeftHand"].position = into;
                quiet = true;
                quietFails = 0;
                Inside(s, bone, false, true);
                quiet = false;
                if (quietFails == 0) { fails++; Debug.Log("FAIL the checker let through: a hand in " + bone + ", " + s.Who); }
                s.B["LeftHand"].localPosition = s.RestAt["LeftHand"];
            }
        }

        static void MustFail(Subject s, string what)
        {
            quiet = true;
            quietFails = 0;
            Joints(s, what, true, true, true, true);
            quiet = false;
            if (quietFails > 0) return;
            fails++;
            Debug.Log("FAIL the checker let through: " + what + ", " + s.Who);
        }

        [System.Serializable] class CheckBone { public string name = ""; public float[] r = null; }
        [System.Serializable] class CheckGrip { public string name = ""; public float perM = 100; public float[] at = null, turn = null; public CheckBone[] bones = null; }
        [System.Serializable] class CheckGrips { public CheckGrip[] grips = null; }

        /// <summary>The left hand's fingers round the lighter are where the right hand's are, mirrored.</summary>
        static void Transfer(Subject s)
        {
            Settle(s, "idle", 0.1f, Want(s, 0, true, true));
            var hold = JsonUtility.FromJson<CheckGrips>(Resources.Load<TextAsset>("Things/body_" + s.Id).text).grips.First(g => g.name == "hold");
            foreach (var b in hold.bones) if (b.name != "RightHand") s.B[b.name].localRotation = new Quaternion(b.r[0], -b.r[1], -b.r[2], b.r[3]);
            var at = new GameObject("truth").transform;
            at.SetParent(s.B["RightHand"], false);
            at.localPosition = new Vector3(-hold.at[0], hold.at[1], hold.at[2]);
            at.localRotation = new Quaternion(hold.turn[0], -hold.turn[1], -hold.turn[2], hold.turn[3]);
            at.localScale = Vector3.one * hold.perM;
            foreach (var f in Digits)
                for (int j = 2; j <= 4; j++)
                {
                    var right = at.InverseTransformPoint(s.P("RightHand" + f + j));
                    right.x = -right.x;
                    var left = s.Pose.LighterAt.InverseTransformPoint(s.P("LeftHand" + f + j));
                    Limit("left grip off the right's (mm)", Vector3.Distance(right, left) * 1000, 6, s.Who + ", " + f + j);
                }
            Object.DestroyImmediate(at.gameObject);
            Limit("lighter's size off (%)", Mathf.Abs(s.Pose.LighterAt.lossyScale.x / s.Body.Root.transform.localScale.x - 1) * 100, 1, s.Who);
        }

        // ------------------------------------------------------------ inside the body?

        static Mesh baked;
        const float HairNearM = 0.015f;

        /// <summary>The hands, forearms and what they hold, against the body's own skin as posed (its arms left out), by winding number.</summary>
        /// <summary>graze: how many of the points looked at may touch (a fingertip that brushes a hem in a movement).</summary>
        static void Inside(Subject s, string where, bool torch, bool lighter, int graze = 0)
        {
            var corners = new List<Vector3>();
            // Each piece by itself: where one ends.
            var pieces = new List<(string, int)>();
            var hair = new List<Vector3>();
            foreach (var r in s.Body.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (baked == null) baked = new Mesh();
                r.BakeMesh(baked, true);
                // Hair is open strips: it has no inside, so nothing may come near it.
                if (r.name.Contains("Hair"))
                {
                    foreach (var h in baked.vertices) hair.Add(r.transform.localToWorldMatrix.MultiplyPoint3x4(h));
                    continue;
                }
                var v = baked.vertices;
                var m = r.transform.localToWorldMatrix;
                var w = r.sharedMesh.boneWeights;
                var body = new bool[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    string n = r.bones[w[i].boneIndex0].name;
                    body[i] = !(n.Contains("ForeArm") || n.Contains("Hand") || n.EndsWith("Arm"));
                    v[i] = m.MultiplyPoint3x4(v[i]);
                }
                var t = baked.triangles;
                for (int i = 0; i < t.Length; i += 3)
                    if (body[t[i]] && body[t[i + 1]] && body[t[i + 2]]) { corners.Add(v[t[i]]); corners.Add(v[t[i + 1]]); corners.Add(v[t[i + 2]]); }
                pieces.Add((r.name, corners.Count));
            }
            // And what they wear: the satchel, the apron.
            foreach (var r in s.Body.Root.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.GetComponentsInParent<Transform>().Any(t => t.name.EndsWith("Hand"))) continue;
                var f = r.GetComponent<MeshFilter>().sharedMesh;
                var v = f.vertices;
                foreach (int i in f.triangles) corners.Add(r.transform.TransformPoint(v[i]));
                pieces.Add((r.name, corners.Count));
            }
            var points = new List<(string, Vector3)>();
            foreach (var side in new[] { "Left", "Right" })
            {
                if (side == "Left" ? !lighter : !torch) continue;
                foreach (var f in Digits) foreach (int j in new[] { 2, 4 }) points.Add((side + " " + f + j, s.P(side + "Hand" + f + j)));
                points.Add((side + " hand", s.P(side + "Hand")));
                points.Add((side + " forearm", (s.P(side + "Hand") + s.P(side + "ForeArm")) / 2));
            }
            if (torch) foreach (float z in new[] { -0.12f, -0.06f, 0, 0.06f, 0.12f }) points.Add(("torch " + F(z * 100), s.Pose.TorchAt.TransformPoint(0, 0, z)));
            if (lighter) ThingPoints(s, points);
            int inside = 0;
            string which = "";
            var all = corners.ToArray();
            var found = new string[points.Count];
            System.Threading.Tasks.Parallel.For(0, points.Count, n =>
            {
                var (name, p) = points[n];
                foreach (var h in hair)
                    if ((h - p).sqrMagnitude < HairNearM * HairNearM) { found[n] += " " + name + " in hair,"; break; }
                int i = 0;
                foreach (var (piece, end) in pieces)
                {
                    double solid = 0;
                    for (; i < end; i += 3)
                    {
                        Vector3 a = all[i] - p, b = all[i + 1] - p, c = all[i + 2] - p;
                        float la = a.magnitude, lb = b.magnitude, lc = c.magnitude;
                        float num = a.x * (b.y * c.z - b.z * c.y) + a.y * (b.z * c.x - b.x * c.z) + a.z * (b.x * c.y - b.y * c.x);
                        float den = la * lb * lc + Vector3.Dot(a, b) * lc + Vector3.Dot(b, c) * la + Vector3.Dot(c, a) * lb;
                        solid += 2 * System.Math.Atan2(num, den);
                    }
                    if (System.Math.Abs(solid / (4 * System.Math.PI)) < 0.6) continue;
                    found[n] += " " + name + " in " + piece + ",";
                }
            });
            foreach (var one in found) if (one != null) { inside += one.Count(ch => ch == ','); which += one; }
            Limit("inside the body (points)", inside, graze, s.Who + ", " + where + ":" + which);
        }

        // ------------------------------------------------------------ moving

        static readonly string[] Watched = { "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand", "LeftHandThumb1", "LeftHandIndex1", "RightHandIndex1" };

        /// <summary>Every change from one movement to another, at 60 frames a second, the server's news late and uneven: nothing may jump.</summary>
        static void Moving(Subject s)
        {
            var random = new System.Random(7);
            foreach (var clip in new[] { "idle", "walk", "crouch-idle" })
            {
                var w = Want(s, 0, true, false);
                s.Pose.Snap(w);
                var last = new Dictionary<string, Quaternion>();
                var plain = new Dictionary<string, Quaternion>();
                var speeds = new Dictionary<string, float>();
                var c = clips[clip];
                for (int i = 0; i < 60 * 16; i++)
                {
                    float t = i / 60f;
                    // Drawn between the server's states, as RemotePlayers does it.
                    w.PitchDeg = t < 3 ? 0 : t < 4 ? Mathf.Lerp(0, 55, t - 3) : t < 6 ? Mathf.Lerp(55, -60, (t - 4) / 2) : Mathf.Lerp(-60, -25, t - 6);
                    w.TorchOn = !(t > 1 && t < 2) && !(t > 12.5f && t < 13);
                    w.Thing = t > 6.5f && t < 14 ? "lighter" : "";
                    w.Work = t > 8 && t < 11.5f || t > 11.7f && t < 12.2f;
                    w.Open = t > 8.4f && t < 11.5f;
                    w.Settled = t > 10.5f;
                    w.Strikes = t < 9 ? 0 : t < 9.6f ? 1 : 2;
                    if (i % (5 + random.Next(4)) == 0) w.At = new Vector3(Mathf.Sin(t * 1.8f) * 0.12f, 0.63f, 0.79f);
                    w.Up = t <= 15;
                    c.SampleAnimation(s.Body.Root, Mathf.Repeat(t, c.length));
                    s.Body.AfterAnimation();
                    foreach (var b in Watched)
                    {
                        speeds[b] = plain.TryGetValue(b, out var was) ? Quaternion.Angle(was, s.B[b].localRotation) * 60 : 0;
                        plain[b] = s.B[b].localRotation;
                    }
                    s.Pose.Apply(w, 1 / 60f);
                    string where = s.Who + ", " + clip + " at " + F(t);
                    foreach (var b in Watched)
                    {
                        if (i > 1 && last.TryGetValue(b, out var was))
                            Limit("speed of " + b + " (deg/s)", Mathf.Max(0, Quaternion.Angle(was, s.B[b].localRotation) * 60 - speeds[b]), b.Contains("Thumb1") ? 1400 : b.Contains("Index") ? 700 : t > 15 ? 900 : 520, where);
                        last[b] = s.B[b].localRotation;
                    }
                    // Half-way between two movements every joint is still a person's.
                    if (i % 4 != 0 || t > 15) continue;
                    Joints(s, clip + " moving at " + F(t), false, false, false, false);
                    foreach (var side in new[] { "Left", "Right" })
                    {
                        MeasureWrist(s, side, out float flex, out float bend);
                        Limit("wrist bent, moving", Mathf.Abs(flex - s.RestAngle[side + "flex"]), 62, where + " " + side);
                        Limit("wrist sideways, moving", Mathf.Abs(bend - s.RestAngle[side + "bend"]), 36, where + " " + side);
                    }
                }
            }
        }
    }
}

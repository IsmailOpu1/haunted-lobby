using System.Collections.Generic;
using System.IO;
using System.Linq;
using Haunted.Game;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>
    /// BodyCheck -record full|low: every movement written down frame by frame, skin and things and all, for
    /// tools/art/blender/check_movements.py, which measures how deep anything goes into anything else.
    /// id.json names the pieces and the movements; id.bin holds each frame's vertices (3 floats each, metres).
    /// </summary>
    public static partial class BodyCheck
    {
        static Recording recording;

        class Recording
        {
            [System.Serializable] public class Piece { public string name; public int first, count; public int[] tris; public string[] bones; public int[] bone; }
            [System.Serializable] public class Shown { public string movement; public float t; }
            [System.Serializable] public class All { public int vertices; public List<Piece> pieces = new List<Piece>(); public List<Shown> frames = new List<Shown>(); }

            readonly All all = new All();
            readonly BinaryWriter file;
            readonly List<(Renderer r, Mesh mesh, Vector3[] rigid)> drawn = new List<(Renderer, Mesh, Vector3[])>();
            readonly string path;

            public Recording(Subject s, string path)
            {
                this.path = path;
                file = new BinaryWriter(File.Create(path + ".bin"));
                var things = s.Things.Values.ToList();
                foreach (var skin in s.Body.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var m = skin.sharedMesh;
                    var weights = m.boneWeights;
                    Add(skin, new Mesh(), null, skin.name, m.triangles, m.vertexCount, skin.bones.Select(b => b.name).ToArray(), weights.Select(w => w.boneIndex0).ToArray());
                }
                foreach (var r in s.Body.Root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var thing = s.Things.FirstOrDefault(kv => r.transform.IsChildOf(kv.Value.transform)).Key;
                    bool torch = r.transform.IsChildOf(s.Torch.transform);
                    if (thing == null && !torch && !r.gameObject.activeInHierarchy) continue;
                    var m = r.GetComponent<MeshFilter>().sharedMesh;
                    if (m == null) continue;
                    var bone = r.transform;
                    while (bone != null && !bone.name.StartsWith("mixamorig:")) bone = bone.parent;
                    Add(r, null, m.vertices, thing != null ? "thing " + thing : torch ? "torch" : "worn " + r.name, m.triangles, m.vertexCount, new[] { bone != null ? bone.name : "" }, new int[m.vertexCount]);
                }
            }

            void Add(Renderer r, Mesh mesh, Vector3[] rigid, string name, int[] tris, int count, string[] bones, int[] bone)
            {
                all.pieces.Add(new Piece { name = name, first = all.vertices, count = count, tris = tris, bones = bones, bone = bone });
                all.vertices += count;
                drawn.Add((r, mesh, rigid));
            }

            public void Frame(string movement, float t)
            {
                all.frames.Add(new Shown { movement = movement, t = t });
                foreach (var (r, mesh, rigid) in drawn)
                {
                    var v = rigid;
                    if (mesh != null) { ((SkinnedMeshRenderer)r).BakeMesh(mesh, true); v = mesh.vertices; }
                    var to = r.transform.localToWorldMatrix;
                    bool seen = r.enabled && r.gameObject.activeInHierarchy;
                    foreach (var p in v)
                    {
                        var q = seen ? to.MultiplyPoint3x4(p) : new Vector3(0, -99, 0);
                        file.Write(q.x);
                        file.Write(q.y);
                        file.Write(q.z);
                    }
                }
            }

            public void Done()
            {
                file.Close();
                File.WriteAllText(path + ".json", JsonUtility.ToJson(all));
                Debug.Log("BodyCheck recorded " + path + ": " + all.vertices + " vertices, " + all.frames.Count + " frames");
            }
        }

        static void Record(Subject s)
        {
            recording = new Recording(s, Path.Combine(folder, s.Id + (s.Low ? "-low" : "")));
            // What the body looks like when nothing of the game's moves it: what goes into what then is the model's own.
            Clip(s, "idle", 0.2f);
            foreach (var t in s.Things.Values) t.SetActive(false);
            recording.Frame("plain", 0);
            if (Arg("-piano") != null) { PlayMoves(s); recording.Done(); recording = null; return; }
            WipeMoves(s);
            PlayMoves(s);
            if (Arg("-wipe") != null) { recording.Done(); recording = null; return; }
            Gestures(s);
            var none = Want(s, 0, true, false);
            Play(s, "works at the letter", "crouch-idle", 5, Holding(s, "lighter", -25), () => { }, 9999, (t, w) =>
            {
                w.At = new Vector3(Mathf.Sin(t * 1.8f) * 0.12f, 0.63f, 0.79f);
                w.Work = t > 0.3f && t < 4.2f;
                w.Open = t > 0.7f && t < 4;
                w.Settled = t > 2;
                w.Strikes = t < 1.2f ? 0 : t < 1.7f ? 1 : 2;
                return w;
            });
            Play(s, "places a relic", "idle", 3, Holding(s, "relic", 0), () => { }, 9999, (t, w) => { w.Place = t > 0.3f && t < 2; w.PlaceAt = new Vector3(0, 1.3f, 0.5f); return w; });
            foreach (var kind in new[] { "", "lighter", "camera", "relic", "salt" })
                foreach (var clip in new[] { "idle", "walk", "run", "crouch-walk" })
                {
                    var c = clips[clip];
                    var w = Holding(s, kind, 0);
                    Settle(s, clip, 0, w);
                    for (float t = 0; t < c.length; t += 1 / 12f)
                    {
                        Clip(s, clip, t / c.length);
                        s.Pose.Apply(w, 1 / 12f);
                        ShowThing(s);
                        recording.Frame(clip + " with " + (kind == "" ? "nothing" : kind), t);
                    }
                }
            foreach (var kind in new[] { "", "lighter" })
                Play(s, "looks down and up with " + (kind == "" ? "nothing" : kind), "idle", 4, Holding(s, kind, 0), () => { }, 9999, (t, w) => { w.PitchDeg = t < 1 ? 60 * t : t < 3 ? Mathf.Lerp(60, -60, (t - 1) / 2) : Mathf.Lerp(-60, 0, t - 3); return w; });
            recording.Done();
            recording = null;
        }
    }
}

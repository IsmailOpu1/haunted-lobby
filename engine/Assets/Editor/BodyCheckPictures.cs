using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Haunted.Game;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Haunted.Editor
{
    /// <summary>BodyCheck's pictures: each pose from the front, both sides and behind, and the hands close up.</summary>
    public static partial class BodyCheck
    {
        const int W = 330, H = 440;

        static void Pictures(Subject s)
        {
            var work = WorkPoses(s).First(p => p.Item2.At == new Vector3(0, 0.66f, 0.75f)).Item2;
            var rows = new List<(string clip, float share, BodyPose.Wanted w)>
            {
                ("idle", 0.1f, Want(s, 0, true, false)), ("idle", 0.1f, Want(s, 0, true, true)), ("idle", 0.1f, Want(s, 50, true, true)), ("idle", 0.1f, Want(s, -50, true, true)),
                ("walk", 0.25f, Want(s, 0, true, true)), ("run", 0.5f, Want(s, 0, true, true)), ("crouch-idle", 0.2f, Want(s, 0, true, true)), ("walk", 0.25f, Want(s, 0, false, false)),
                ("crouch-idle", 0.2f, work),
            };
            for (int half = 0; half < 2; half++)
            {
                var some = half == 0 ? rows.Take(4).ToList() : rows.Skip(4).ToList();
                var sheet = new Texture2D(W * 4, H * some.Count, TextureFormat.RGB24, false);
                for (int i = 0; i < some.Count; i++)
                {
                    Settle(s, some[i].clip, some[i].share, some[i].w);
                    for (int k = 0; k < 5; k++) s.Lighter.Update(0.2f, some[i].w.Work);
                    var b = Bake(s);
                    int x = 0;
                    foreach (var from in new[] { new Vector3(0.1f, 0.05f, 1), new Vector3(1, 0.1f, 0.15f), new Vector3(-1, 0.1f, 0.15f), new Vector3(0.5f, 0.25f, -1) })
                        sheet.SetPixels(W * x++, H * (some.Count - 1 - i), W, H, Shot(new Vector3(0, 0.93f, 0.12f), from, 2.05f, 4));
                    Unbake(s, b);
                }
                Save(sheet, s.Id + "-" + (half + 1));
            }
            var hands = new Texture2D(W * 4, H * 3, TextureFormat.RGB24, false);
            for (int row = 0; row < 3; row++)
            {
                Settle(s, row == 2 ? "crouch-idle" : "idle", 0.15f, row == 2 ? work : Want(s, 0, true, true));
                for (int k = 0; k < 5; k++) s.Lighter.Update(0.2f, row == 2);
                var at = row == 0 ? s.Pose.TorchAt.position : s.Pose.LighterAt.position + Vector3.up * 0.02f;
                var b = Bake(s);
                int x = 0;
                foreach (var from in new[] { new Vector3(0.15f, 0.2f, 1), new Vector3(1, 0.1f, 0.2f), new Vector3(-1, 0.1f, 0.2f), new Vector3(0.1f, 1, 0.1f) })
                    hands.SetPixels(W * x++, H * (2 - row), W, H, Shot(at, from, 0.42f, 0.5f));
                Unbake(s, b);
            }
            Save(hands, s.Id + "-hands");
        }

        static void Save(Texture2D t, string name)
        {
            t.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        /// <summary>The editor draws a skinned body as it was a frame ago: for a picture it is baked as it is now.</summary>
        static List<GameObject> Bake(Subject s)
        {
            var made = new List<GameObject>();
            foreach (var r in s.Body.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var go = new GameObject("Baked");
                var m = new Mesh();
                r.BakeMesh(m, true);
                go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                r.enabled = false;
                made.Add(go);
            }
            return made;
        }

        static void Unbake(Subject s, List<GameObject> made)
        {
            foreach (var go in made) { Object.DestroyImmediate(go.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(go); }
            foreach (var r in s.Body.Root.GetComponentsInChildren<SkinnedMeshRenderer>()) r.enabled = true;
        }

        static Color[] Shot(Vector3 at, Vector3 from, float tallM, float far)
        {
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = tallM / 2;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = far + 3;
            cam.transform.position = at + from.normalized * far;
            cam.transform.LookAt(at);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.35f, 0.38f, 0.42f);
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(W, H, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            t.Apply();
            RenderTexture.active = null;
            var px = t.GetPixels();
            Object.DestroyImmediate(t);
            Object.DestroyImmediate(cam.gameObject);
            rt.Release();
            Object.DestroyImmediate(rt);
            return px;
        }
    }
}

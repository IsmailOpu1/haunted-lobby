using System;
using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// Pictures that watch (config scares.pictures; PictureScareLogic): the hotel's portrait frames. Coming near one, now
    /// and then its painting is a portrait of a past guest (tools/art/blender/build_portraits.py) whose eyes follow you
    /// while you see it; look away and the head has turned to you; look away again and the old painting is back. Or,
    /// rarely, the sitter waits until you stand close and look, then the face leaps out of the canvas at you, which is
    /// left bare until you look away. Each frame once a night; only you see it.
    /// </summary>
    public class PictureScare
    {
        // Looks only: how far from the picture's middle you stand before the eyes go to that side; the lunge's end.
        const float SideDeg = 14, LungeStopM = 0.32f, PortraitTaskM = 3, FaceLight = 0.6f;
        static readonly string[] Sitters = { "gentleman", "lady", "widow" };

        class Picture
        {
            public MeshRenderer Canvas;
            public Material Own, Painted;
            public Vector3 Centre, Out;
            public float Height;
            public string Sitter;
            public PictureScareLogic Logic;
        }

        readonly object c;
        readonly List<Picture> pictures = new List<Picture>();
        readonly System.Random dice = new System.Random();
        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        readonly Transform face;
        readonly Material faceMaterial;
        Picture active;

        /// <summary>A try-it run: the next portrait you come near always comes alive (Lunge: and always leaps).</summary>
        public bool Always;
        public bool? Lunge;

        public PictureScare(object scares, MapInfo map, WorldData world, DressedRooms dressed)
        {
            c = Json.Obj(scares, "pictures");
            if (dressed == null) return;
            // The portraits task's own frames are its own (task-portraits): left alone.
            var tasks = new List<Vector3>();
            foreach (var t in map.Tasks)
                if (t.Id.Contains("portrait")) tasks.Add(Coords.Place(world, t.At.X, t.At.Z));
            int n = 0;
            foreach (var r in dressed.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.name.StartsWith("fancy_picture_frame_02", StringComparison.Ordinal) || !r.name.Contains("canvas")) continue;
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                var b = r.bounds;
                bool task = false;
                foreach (var t in tasks) if (Vector2.Distance(new Vector2(t.x, t.z), new Vector2(b.center.x, b.center.z)) < PortraitTaskM && Mathf.Abs(t.y - b.center.y) < 3) task = true;
                if (task) continue;
                var mesh = f.sharedMesh;
                var normal = mesh.normals.Length > 0 ? r.transform.TransformDirection(mesh.normals[0]).normalized : r.transform.forward;
                normal.y = 0;
                normal.Normalize();
                var size = b.size;
                pictures.Add(new Picture
                {
                    Canvas = r,
                    Own = r.sharedMaterial,
                    Centre = b.center,
                    Out = normal,
                    Height = size.y,
                    Sitter = Sitters[n++ % Sitters.Length],
                    Logic = new PictureScareLogic(c, dice),
                });
            }
            Debug.Log("Picture: " + pictures.Count + " portraits may watch" + (tasks.Count > 0 ? " (the portraits task's own left alone)" : ""));

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
            quad.name = "Portrait face";
            UnityEngine.Object.DontDestroyOnLoad(quad);
            face = quad.transform;
            faceMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            faceMaterial.SetFloat("_Surface", 1);
            faceMaterial.SetFloat("_Blend", 0);
            faceMaterial.SetOverrideTag("RenderType", "Transparent");
            faceMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            faceMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            faceMaterial.SetInt("_ZWrite", 0);
            faceMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            faceMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
            quad.GetComponent<MeshRenderer>().sharedMaterial = faceMaterial;
            quad.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quad.SetActive(false);
        }

        Texture2D Texture(string name)
        {
            if (!textures.TryGetValue(name, out var t))
            {
                t = Resources.Load<Texture2D>("Things/Portraits/" + name);
                if (t == null) Debug.LogWarning("No portrait " + name);
                textures[name] = t;
            }
            return t;
        }

        /// <summary>
        /// Each frame. myX, myZ: where you stand on the map (the camera is there too, so a canvas's map point is its
        /// Unity point moved as you are); clear: the map's line of sight; may and take as for the other frights.
        /// </summary>
        public void Update(double now, Camera eyes, double myX, double myZ, Func<double, double, bool> clear, bool may, Func<bool> take)
        {
            if (pictures.Count == 0) return;
            var at = eyes.transform.position;
            foreach (var p in pictures)
            {
                if (active != null && active != p) continue;
                var flat = new Vector2(at.x - p.Centre.x, at.z - p.Centre.z);
                double dist = Mathf.Abs(at.y - p.Centre.y) > 2.2f ? 99 : flat.magnitude;
                // In front of it, in view, and nothing between: seen.
                bool front = Vector3.Dot(at - p.Centre, p.Out) > 0.1f;
                double mx = p.Centre.x + 0.1f * p.Out.x + (myX - at.x), mz = -(p.Centre.z + 0.1f * p.Out.z) + (myZ + at.z);
                bool seen = front && InView(eyes, p.Centre) && clear(mx, mz);
                var was = p.Logic.Show;
                string what = p.Logic.Update(now, dist, seen, may, () => active == null && (Always || dice.NextDouble() < Json.Num(c, "chance")) && take(), Always ? Lunge : null);
                if (p.Logic.Show != ScareShow.None) active = p;
                if (what != null || was != p.Logic.Show) Debug.Log("Picture " + p.Sitter + " at " + p.Centre.ToString("0.0") + ": " + was + " -> " + p.Logic.Show + (what != null ? " (" + what + ")" : ""));
                if (what == "lunge") TaskSounds.Play("pictureSting");
                Draw(p, at);
                if (p.Logic.Show == ScareShow.None && active == p) active = null;
            }
        }

        /// <summary>A night begins or ends: every painting as it was, and each may watch again (once) this night.</summary>
        public void NewNight()
        {
            foreach (var p in pictures)
            {
                p.Logic = new PictureScareLogic(c, dice);
                if (p.Canvas != null && p.Canvas.sharedMaterial != p.Own) p.Canvas.sharedMaterial = p.Own;
            }
            if (face != null) face.gameObject.SetActive(false);
            active = null;
        }

        void Draw(Picture p, Vector3 at)
        {
            var show = p.Logic.Show;
            face.gameObject.SetActive(show == ScareShow.Lunge);
            if (show == ScareShow.None)
            {
                if (p.Canvas.sharedMaterial != p.Own) p.Canvas.sharedMaterial = p.Own;
                return;
            }
            if (p.Painted == null)
            {
                p.Painted = new Material(p.Own) { name = p.Own.name + " (portrait)" };
                // The old painting's own brushwork (its normal map) would show through: a flat canvas instead.
                if (p.Painted.HasProperty("normalTexture")) p.Painted.SetTexture("normalTexture", Texture2D.normalTexture);
                // An old matte varnish: a torch held straight at it must not wash the face out in glare.
                if (p.Painted.HasProperty("roughnessFactor")) p.Painted.SetFloat("roughnessFactor", 0.92f);
                if (p.Painted.HasProperty("metallicFactor")) p.Painted.SetFloat("metallicFactor", 0f);
                if (p.Painted.HasProperty("metallicRoughnessTexture")) p.Painted.SetTexture("metallicRoughnessTexture", Texture2D.whiteTexture);
            }
            // Which way the sitter looks: where you stand, across the picture (as you face it, + to your right).
            var right = Vector3.Cross(Vector3.up, -p.Out);
            var to = at - p.Centre;
            float side = Mathf.Atan2(Vector3.Dot(to, right), Mathf.Max(0.05f, Vector3.Dot(to, p.Out))) * Mathf.Rad2Deg;
            string dir = side > SideDeg ? "r" : side < -SideDeg ? "l" : "c";
            string name = show == ScareShow.Lying ? p.Sitter + "_eyes_c"
                : show == ScareShow.Eyes ? p.Sitter + "_eyes_" + dir
                : show == ScareShow.Turned ? p.Sitter + "_turn_" + (dir == "l" ? "l" : "r")
                : "empty";
            var tex = Texture(name);
            if (tex != null)
            {
                if (p.Painted.HasProperty("baseColorTexture")) p.Painted.SetTexture("baseColorTexture", tex);
                else p.Painted.mainTexture = tex;
            }
            if (p.Canvas.sharedMaterial != p.Painted) p.Canvas.sharedMaterial = p.Painted;
            if (show == ScareShow.Lunge)
            {
                // The face leaps from the canvas to just before yours, growing, over lungeSec.
                float k = (float)p.Logic.Lunge;
                float e = 1 - (1 - k) * (1 - k) * (1 - k);
                var stop = at + (p.Centre - at).normalized * LungeStopM;
                face.position = Vector3.Lerp(p.Centre + p.Out * 0.03f, stop, e);
                face.rotation = Quaternion.LookRotation(face.position - at, Vector3.up);
                float h = p.Height * 0.55f;
                face.localScale = new Vector3(h * 0.8f, h, 1) * Mathf.Lerp(1, 1.15f, e);
                faceMaterial.SetTexture("_BaseMap", Texture(p.Sitter + "_lunge"));
                // Unlit, so dimmed to the dark it leaps through.
                faceMaterial.SetColor("_BaseColor", new Color(FaceLight, FaceLight, FaceLight, Mathf.Clamp01(k * 6)));
            }
        }

        static bool InView(Camera eyes, Vector3 at)
        {
            var p = eyes.WorldToViewportPoint(at);
            return p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1;
        }
    }
}

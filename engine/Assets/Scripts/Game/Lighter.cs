using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// A flame: a soft teardrop of light facing you, added over what is behind it, that licks and
    /// leans. Its brightness is capped so the bloom never turns it into a lamp. Steady in
    /// photosensitivity mode (GDD 23).
    /// </summary>
    public class Flame
    {
        const int Rows = 10;
        /// <summary>The brightest its colour gets.</summary>
        const float Brightness = 1.8f;
        readonly GameObject go;
        readonly Mesh mesh;
        readonly Material mat;
        readonly Vector3[] v = new Vector3[(Rows + 1) * 2];
        readonly float w, h, seed;
        public Transform At { get { return go.transform; } }

        public Flame(Transform parent, float width, float height, float seed)
        {
            w = width;
            h = height;
            this.seed = seed;
            go = new GameObject("Flame");
            go.transform.SetParent(parent, false);
            // Left out of the occlusion's normals, as a name's label is: it would darken what is behind.
            go.layer = HauntedHeld.LabelLayer;
            mesh = new Mesh { name = "Flame" };
            mesh.MarkDynamic();
            var uv = new Vector2[v.Length];
            var tris = new List<int>();
            for (int i = 0; i <= Rows; i++)
            {
                uv[2 * i] = new Vector2(0, (float)i / Rows);
                uv[2 * i + 1] = new Vector2(1, (float)i / Rows);
                if (i == Rows) break;
                int a = 2 * i;
                tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
            mesh.vertices = v;
            mesh.uv = uv;
            mesh.triangles = tris.ToArray();
            mesh.bounds = new Bounds(Vector3.up * height / 2, Vector3.one * height * 2);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mat = Shapes.AddedGlow();
            mat.mainTexture = Picture();
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", Picture());
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
        }

        /// <summary>level: 0 out to 1 full. lean: how far its tip trails sideways, as a share of its height.</summary>
        public void Set(float level, double time, float lean)
        {
            go.SetActive(level > 0.01f);
            if (level <= 0.01f) return;
            bool still = Options.Photosensitive;
            float t = (float)(time % 3600) + seed * 7;
            float tall = h * level * (still ? 1 : 1 + 0.1f * Mathf.Sin(t * 7.3f) + 0.06f * Mathf.Sin(t * 17.1f));
            for (int i = 0; i <= Rows; i++)
            {
                float s = (float)i / Rows;
                float lick = still ? 0 : s * s * Mathf.Min(w, h * 0.3f) * (0.3f * Mathf.Sin(t * 6.1f - s * 4) + 0.18f * Mathf.Sin(t * 13.7f - s * 7));
                float x = lick + lean * s * s * tall;
                v[2 * i] = new Vector3(x - w / 2, s * tall, 0);
                v[2 * i + 1] = new Vector3(x + w / 2, s * tall, 0);
            }
            mesh.vertices = v;
            float b = Brightness * Mathf.Min(1, level * 1.5f);
            mat.SetColor("_BaseColor", new Color(b, b, b, 1));
        }

        /// <summary>Turns it about its own up to face a camera (a flame in the room).</summary>
        public void Face(Camera camera)
        {
            if (camera == null) return;
            var to = At.position - camera.transform.position;
            to.y = 0;
            if (to.sqrMagnitude > 0.0001f) At.rotation = Quaternion.LookRotation(to);
        }

        static Texture2D picture;

        /// <summary>The flame painted: blue at the root, a bright heart, and an orange edge fading to nothing.</summary>
        static Texture2D Picture()
        {
            if (picture != null) return picture;
            const int W = 64, H = 128;
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float s = (y + 0.5f) / H, u = ((x + 0.5f) / W - 0.5f) * 2;
                    // A teardrop: swelling from the wick, then drawn to a point.
                    float half = 0.78f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(s, 0.58f)), 1.15f) * (1 - 0.35f * s);
                    float d = half > 0.001f ? Mathf.Abs(u) / half : 9;
                    float body = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.35f, 1.1f, d));
                    float core = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0, 0.85f, d)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.06f, 0.32f, s)) * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.5f, 0.98f, s));
                    float root = body * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.0f, 0.2f, s));
                    float tip = body * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.05f, 0.3f, s));
                    px[y * W + x] = new Color(
                        Mathf.Clamp01(tip * 0.85f + core * 0.5f + root * 0.05f),
                        Mathf.Clamp01(tip * 0.33f + core * 0.5f + root * 0.14f),
                        Mathf.Clamp01(tip * 0.04f + core * 0.26f + root * 0.32f), 1);
                }
            picture = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Flame", wrapMode = TextureWrapMode.Clamp };
            picture.SetPixels32(px);
            picture.Apply(true, true);
            return picture;
        }
    }

    /// <summary>
    /// The lighter's model (tools/art/blender/build_lighter.py): its lid on a hinge and its wheel on an
    /// axle. Foot at the origin, 58 mm tall.
    /// </summary>
    public class Lighter
    {
        public const float HeightM = 0.058f, DepthM = 0.013f;
        /// <summary>In your own hand it is drawn this much bigger, to fill the grip.</summary>
        public const float InHandScale = 1.25f;
        /// <summary>How far the lid swings, and how fast (degrees).</summary>
        const float LidOpenDeg = 118, LidDegPerSec = 1100, SpinDeg = 140, SpinDegPerSec = 1500;
        /// <summary>The top of its wick, from its foot.</summary>
        static readonly Vector3 WickTop = new Vector3(0, 0.049f, 0);

        public readonly Transform Root;
        readonly Transform lid, wheel;
        float lidDeg, spinLeft;
        /// <summary>Where the flame stands.</summary>
        public readonly Transform Wick;

        public Lighter(Transform parent)
        {
            Root = new GameObject("Lighter").transform;
            Root.SetParent(parent, false);
            var source = Resources.Load<GameObject>("Things/lighter");
            Transform model = null;
            if (source != null)
            {
                model = Object.Instantiate(source, Root, false).transform;
                model.name = "Model";
            }
            else Debug.LogWarning("No lighter model");
            lid = Find(model, "Lid");
            wheel = Find(model, "Wheel");
            Wick = new GameObject("Wick").transform;
            Wick.SetParent(Root, false);
            // Between the hinge and the wheel, whichever way round the import put them.
            float side = wheel != null ? Mathf.Sign(Root.InverseTransformPoint(wheel.position).x) : 1;
            Wick.localPosition = WickTop + new Vector3(-0.004f * side, 0, 0);
        }

        static Transform Find(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var found = Find(c, name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>In the hand: drawn bigger, its front to you and the wheel by the thumb, as build_rigged_hand.py grips it (mirrored with the hand).</summary>
        public void InHand() { Root.localScale = new Vector3(InHandScale, InHandScale, -InHandScale); }

        public void Strike() { spinLeft = SpinDeg; }

        /// <summary>Moves the lid and the wheel on their way.</summary>
        public void Update(float dt, bool open)
        {
            lidDeg = Mathf.MoveTowards(lidDeg, open ? LidOpenDeg : 0, LidDegPerSec * dt);
            // It opens away from the wheel: the hinge's side.
            if (lid != null) lid.localRotation = Quaternion.Euler(0, 0, -Mathf.Sign(lid.localPosition.x) * lidDeg);
            float turn = Mathf.Min(spinLeft, SpinDegPerSec * dt);
            spinLeft -= turn;
            if (wheel != null) wheel.Rotate(0, 0, turn, Space.Self);
        }
    }
}

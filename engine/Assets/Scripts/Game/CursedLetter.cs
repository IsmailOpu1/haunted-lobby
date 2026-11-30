using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// The cursed letter, drawn to burn (GDD 26.18): a real sheet that bends as it swings, browns where
    /// the flame licks it, then is eaten away from the bottom by a glowing edge, black and brown behind
    /// it, with flames along it. What is left falls into the grate. Looks only: LighterLogic has the rules.
    /// </summary>
    public class CursedLetter
    {
        public const float WidthM = 0.15f, HeightM = 0.2f;
        const int Cols = 18, Rows = 24, Flames = 7;
        /// <summary>The burnt edge's bands, as shares of the letter: glowing, black, brown.</summary>
        const float EmberBand = 0.016f, BlackBand = 0.075f, BrownBand = 0.2f;
        /// <summary>How far round the flame it has browned and blackened when it is about to catch.</summary>
        const float HeatBrown = 0.34f, HeatBlack = 0.13f;
        /// <summary>When the thread burns through and the rest drops, as a share of the burning.</summary>
        const float DropAt = 0.72f, DropM = 0.5f;
        /// <summary>How much the fire has eaten when it drops.</summary>
        const float FrontAtDrop = 0.76f;
        const float CurlM = 0.02f;
        /// <summary>The burning paper's light, out in front of it: closer, it blinds the mantel behind.</summary>
        const float GlowIntensity = 0.55f;

        class Layer
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int> T = new List<int>();
            public Mesh Mesh;
            public GameObject Go;

            public Layer(string name, Transform parent, Material mat)
            {
                Mesh = new Mesh { name = name };
                Mesh.MarkDynamic();
                Go = new GameObject(name);
                Go.transform.SetParent(parent, false);
                Go.AddComponent<MeshFilter>().sharedMesh = Mesh;
                Go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }

            public void Clear() { V.Clear(); N.Clear(); U.Clear(); T.Clear(); }

            public void Fill()
            {
                Mesh.Clear();
                Mesh.SetVertices(V);
                Mesh.SetNormals(N);
                Mesh.SetUVs(0, U);
                Mesh.SetTriangles(T, 0);
                Mesh.RecalculateBounds();
            }
        }

        struct Pt { public Vector3 P, N; public Vector2 U; public float F; }

        readonly Transform hook, sheet;
        readonly GameObject thread;
        readonly Layer paper, brown, black, ember;
        readonly Pt[] grid = new Pt[(Cols + 1) * (Rows + 1)];
        readonly Flame[] flames = new Flame[Flames];
        readonly Vector3[] flameAt = new Vector3[Flames];
        readonly Flame[] fire;
        readonly Light glow;
        readonly Pt[] clipA = new Pt[8], clipB = new Pt[8];
        double lastTime;
        float bend, lastSway;
        float fireLevel;
        bool fireShown;
        /// <summary>How far the fire in the grate has taken hold, 0 to 1.</summary>
        public float Fire { get { return fireLevel; } }
        bool done, touched, alight;
        /// <summary>How it hangs when nobody works on it: half done, it stays so.</summary>
        float restHeat, restBurned;
        double lastBurned, burntAt = double.NegativeInfinity;
        /// <summary>You burned it: it stays gone this long while the server's word comes.</summary>
        const double WordSec = 2;

        /// <summary>Hangs in place of the old letter on the hook under the mantel; the fire is in the grate below.</summary>
        public CursedLetter(Transform root, Transform hook, GameObject thread)
        {
            this.hook = hook;
            this.thread = thread;
            sheet = new GameObject("Cursed letter").transform;
            sheet.SetParent(hook, false);
            var picture = Picture();
            paper = new Layer("Paper", sheet, Standard(Color.white, picture));
            brown = new Layer("Browned", sheet, Standard(new Color(0.42f, 0.27f, 0.14f), picture));
            black = new Layer("Charred", sheet, Standard(new Color(0.022f, 0.018f, 0.016f), null));
            var hot = Shapes.AddedGlow();
            hot.SetColor("_BaseColor", new Color(1.25f, 0.36f, 0.05f, 1));
            ember = new Layer("Ember", sheet, hot);
            ember.Go.layer = HauntedHeld.LabelLayer;
            ember.Go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < Flames; i++) flames[i] = new Flame(root, 0.035f + 0.012f * (i % 3), 0.085f + 0.02f * ((i * 5) % 3), i * 1.7f);
            fire = new Flame[9];
            for (int i = 0; i < fire.Length; i++)
            {
                fire[i] = new Flame(root, 0.13f + 0.03f * (i * 5 % 3), 0.4f - 0.05f * Mathf.Abs(i - 4) + 0.05f * (i * 7 % 3), i * 2.3f);
                fire[i].At.localPosition = new Vector3(-0.24f + i * 0.06f, 0.1f, -(0.02f + 0.06f * (i * 5 % 3)));
            }
            var lg = new GameObject("Letter glow");
            lg.transform.SetParent(sheet, false);
            glow = lg.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = Shapes.Hex(0xff8030);
            glow.range = 2.6f;
            glow.shadows = LightShadows.None;
            glow.intensity = 0;
            Set(0, 0, 0);
        }

        static Material Standard(Color c, Texture2D picture)
        {
            var m = Shapes.Mat(c, Shapes.Look.Standard);
            m.SetFloat("_Smoothness", 0.08f);
            m.SetFloat("_Metallic", 0);
            if (picture != null)
            {
                m.mainTexture = picture;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", picture);
            }
            return m;
        }

        /// <summary>When the fire reaches a point: 0 at the middle of the bottom edge, about 1 at the top corners.</summary>
        static float Field(float u, float s)
        {
            float dx = (u - 0.46f) * 0.55f;
            float d = Mathf.Sqrt(dx * dx + s * s * 0.86f);
            float rough = (Mathf.PerlinNoise(u * 4.1f + 3.7f, s * 5.3f + 1.9f) - 0.5f) * 0.15f + (Mathf.PerlinNoise(u * 14 + 9, s * 17 + 5) - 0.5f) * 0.05f;
            return Mathf.Max(0.002f, d + rough * Mathf.Clamp01(d * 4));
        }

        /// <summary>How it hangs from now on while nobody works on it, 0 to 1.</summary>
        public void Rest(double heat, double burned)
        {
            if (restHeat == (float)heat && restBurned == (float)burned) return;
            restHeat = (float)heat;
            restBurned = (float)burned;
            touched = true;
        }

        /// <summary>sway: sideways (m). heat and burned: 0 to 1. Once each frame while someone burns it. burning: the paper is alight.</summary>
        public void Set(double sway, double heat, double burned, bool burning = true)
        {
            alight = burning;
            double time = Time.timeAsDouble;
            touched = true;
            if (burned >= 1 && lastBurned < 1) burntAt = time;
            lastBurned = burned;
            float dt = Mathf.Clamp((float)(time - lastTime), 0, 0.1f);
            lastTime = time;
            float h = (float)heat, b = (float)burned;
            float drop = Mathf.Clamp01((b - DropAt) / (1 - DropAt));
            hook.localRotation = Shapes.R(0, 0, -System.Math.Atan2(sway, 0.2 + HeightM));
            // Its foot trails the swing.
            float speed = dt > 0 ? ((float)sway - lastSway) / dt : 0;
            lastSway = (float)sway;
            bend += (Mathf.Clamp(-speed * 0.12f, -0.03f, 0.03f) - bend) * Mathf.Min(1, dt * 6);
            sheet.localPosition = new Vector3(Mathf.Sin(drop * 5) * 0.03f * drop, -0.2f - drop * drop * DropM, 0);
            sheet.localRotation = Quaternion.Euler(drop * 35, drop * 60, Mathf.Sin(drop * 6) * 20 * drop);
            thread.SetActive(b < DropAt);
            bool shown = b < 1 && !done;
            sheet.gameObject.SetActive(shown);
            float front = b <= 0 ? -1 : b < DropAt ? b / DropAt * FrontAtDrop : FrontAtDrop + drop * (1.25f - FrontAtDrop);
            if (shown) Build(front, h, b, (float)time);
            PlaceFlames(front, b, shown && b > 0 && alight, time);
        }

        void Build(float front, float heat, float burned, float time)
        {
            for (int r = 0; r <= Rows; r++)
                for (int c = 0; c <= Cols; c++)
                {
                    float u = (float)c / Cols, s = (float)r / Rows;
                    float f = Field(u, s);
                    // A sheet once folded in three, hanging from its top, its foot trailing.
                    float down = 1 - s;
                    float z = -0.005f * Mathf.Sin(Mathf.PI * u) * down - 0.004f * Mathf.Abs(Mathf.Sin(Mathf.PI * 3 * s)) + 0.0022f * Mathf.Sin(time * 5 + s * 5 + u * 2) * down;
                    float near = Mathf.Clamp01(1 - (f - front) / 0.16f);
                    if (burned > 0) z -= near * near * CurlM * (0.6f + 0.8f * Mathf.PerlinNoise(u * 5, time * 0.7f));
                    else z -= Mathf.Clamp01(1 - f / 0.3f) * heat * CurlM * 0.5f;
                    grid[r * (Cols + 1) + c] = new Pt { P = new Vector3((u - 0.5f) * WidthM + bend * down * down, -down * HeightM, z), U = new Vector2(u, s), F = f };
                }
            for (int r = 0; r <= Rows; r++)
                for (int c = 0; c <= Cols; c++)
                {
                    var dx = grid[r * (Cols + 1) + Mathf.Min(Cols, c + 1)].P - grid[r * (Cols + 1) + Mathf.Max(0, c - 1)].P;
                    var dy = grid[Mathf.Min(Rows, r + 1) * (Cols + 1) + c].P - grid[Mathf.Max(0, r - 1) * (Cols + 1) + c].P;
                    grid[r * (Cols + 1) + c].N = Vector3.Cross(dy, dx).normalized;
                }
            float emberTo = burned > 0 && alight ? front + EmberBand : -1;
            float blackTo = burned > 0 ? front + BlackBand + HeatBlack * Mathf.Clamp01(1 - burned * 6) : heat > 0.35f ? HeatBlack * (heat - 0.35f) / 0.65f : -1;
            float brownTo = burned > 0 ? Mathf.Max(front + BrownBand, HeatBrown) : HeatBrown * Mathf.Sqrt(heat);
            if (burned <= 0 && heat <= 0.001f) brownTo = -1;
            paper.Clear(); brown.Clear(); black.Clear(); ember.Clear();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int i = r * (Cols + 1) + c;
                    Cut(grid[i], grid[i + Cols + 1], grid[i + 1], front, emberTo, blackTo, brownTo);
                    Cut(grid[i + 1], grid[i + Cols + 1], grid[i + Cols + 2], front, emberTo, blackTo, brownTo);
                }
            paper.Fill(); brown.Fill(); black.Fill(); ember.Fill();
        }

        void Cut(Pt a, Pt b, Pt c, float front, float emberTo, float blackTo, float brownTo)
        {
            float lo = Mathf.Min(a.F, Mathf.Min(b.F, c.F)), hi = Mathf.Max(a.F, Mathf.Max(b.F, c.F));
            if (hi <= front) return;
            float from = front;
            if (blackTo > from && lo < blackTo) Band(black, a, b, c, from, blackTo, 0);
            if (emberTo > front && lo < emberTo) Band(ember, a, b, c, front, emberTo, 0.0012f);
            from = Mathf.Max(from, blackTo);
            if (brownTo > from && lo < brownTo && hi > from) Band(brown, a, b, c, from, brownTo, 0);
            from = Mathf.Max(from, brownTo);
            if (hi > from) Band(paper, a, b, c, from, float.MaxValue, 0);
        }

        /// <summary>The part of a triangle the fire reaches between two times, from both sides.</summary>
        void Band(Layer layer, Pt a, Pt b, Pt c, float from, float to, float lift)
        {
            clipA[0] = a; clipA[1] = b; clipA[2] = c;
            int n = Clip(clipA, 3, clipB, from, true);
            n = Clip(clipB, n, clipA, to, false);
            if (n < 3) return;
            for (int side = 1; side >= -1; side -= 2)
            {
                int first = layer.V.Count;
                for (int i = 0; i < n; i++)
                {
                    layer.V.Add(clipA[i].P + clipA[i].N * (side * lift));
                    layer.N.Add(clipA[i].N * side);
                    layer.U.Add(clipA[i].U);
                }
                for (int i = 1; i + 1 < n; i++)
                {
                    layer.T.Add(first);
                    layer.T.Add(first + (side > 0 ? i : i + 1));
                    layer.T.Add(first + (side > 0 ? i + 1 : i));
                }
            }
        }

        static int Clip(Pt[] src, int n, Pt[] dst, float at, bool above)
        {
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                var p = src[i];
                var q = src[(i + 1) % n];
                bool pin = above ? p.F >= at : p.F <= at, qin = above ? q.F >= at : q.F <= at;
                if (pin) dst[m++] = p;
                if (pin == qin) continue;
                float t = (at - p.F) / (q.F - p.F);
                dst[m++] = new Pt { P = Vector3.Lerp(p.P, q.P, t), N = Vector3.Lerp(p.N, q.N, t), U = Vector2.Lerp(p.U, q.U, t), F = at };
            }
            return m;
        }

        /// <summary>Flames stand along the burning edge, each in its own column, and shrink as it runs out.</summary>
        void PlaceFlames(float front, float burned, bool on, double time)
        {
            float strength = on ? Mathf.Clamp01(burned * 8) * Mathf.Clamp01((1 - burned) * 5) : 0;
            var cam = Camera.main;
            Vector3 sum = Vector3.zero;
            int lit = 0;
            for (int i = 0; i < Flames; i++)
            {
                float level = 0;
                if (strength > 0)
                {
                    int c = Mathf.RoundToInt((i + 0.5f) / Flames * Cols);
                    for (int r = 0; r <= Rows; r++)
                    {
                        var p = grid[r * (Cols + 1) + c];
                        if (p.F <= front) continue;
                        // A column the fire has not come to has no flame yet.
                        if (r == 0 && p.F > front + 0.03f) break;
                        flameAt[i] = p.P;
                        level = strength * (0.75f + 0.25f * Mathf.Sin(i * 2.4f));
                        break;
                    }
                }
                if (level > 0)
                {
                    var at = sheet.TransformPoint(flameAt[i]);
                    flames[i].At.position = at + Vector3.down * 0.012f;
                    sum += at;
                    lit++;
                }
                flames[i].Set(level, time, 0);
                flames[i].Face(cam);
            }
            glow.intensity = lit > 0 ? strength * (Options.Photosensitive ? GlowIntensity : GlowIntensity * (1 + 0.09f * Mathf.Sin((float)time * 9))) : 0;
            if (lit > 0) glow.transform.position = sum / lit + hook.parent.rotation * new Vector3(0, -0.12f, -0.32f);
        }

        /// <summary>The server's word: burnt, and the fire in the grate alight; or hanging there whole. False: not yet believed.</summary>
        public bool SetDone(bool burnt)
        {
            if (!burnt && Time.timeAsDouble - burntAt < WordSec) return false;
            if (burnt == done && !touched) return true;
            done = burnt;
            Set(0, burnt ? 0 : restHeat, burnt ? 1 : restBurned, false);
            burntAt = double.NegativeInfinity;
            touched = false;
            return true;
        }

        /// <summary>The fire in the grate, once the letter has burnt.</summary>
        public void Tick(double time)
        {
            // It takes hold over a second and a half.
            fireLevel = Mathf.MoveTowards(fireLevel, done ? 1 : 0, done ? Time.deltaTime / 1.5f : 1);
            if (fireLevel <= 0 && !fireShown) return;
            fireShown = fireLevel > 0;
            var cam = Camera.main;
            foreach (var f in fire)
            {
                f.Set(fireLevel, time, 0);
                f.Face(cam);
            }
        }

        static Texture2D picture;

        /// <summary>
        /// The letter's face: old paper, foxed and creased where it was folded, lines of a hurried hand
        /// and a blot of dark wax. The hand is scrawl, not words: there is nothing to read.
        /// </summary>
        static Texture2D Picture()
        {
            if (picture != null) return picture;
            const int W = 384, H = 512;
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (float)x / W, s = (float)y / H;
                    float stain = Mathf.PerlinNoise(u * 3 + 11, s * 4 + 7) * 0.6f + Mathf.PerlinNoise(u * 13, s * 17) * 0.25f + Mathf.PerlinNoise(u * 60, s * 80) * 0.15f;
                    float edge = Mathf.Min(Mathf.Min(u, 1 - u) * 0.75f, Mathf.Min(s, 1 - s));
                    float age = Mathf.Clamp01(stain * 0.75f + Mathf.Clamp01(1 - edge / 0.09f) * 0.4f);
                    var c = Color.Lerp(new Color(0.83f, 0.76f, 0.6f), new Color(0.5f, 0.37f, 0.21f), age * 0.8f);
                    foreach (float fold in new[] { 1 / 3f, 2 / 3f }) c *= 1 - 0.3f * Mathf.Clamp01(1 - Mathf.Abs(s - fold) / 0.006f) + 0.06f * Mathf.Clamp01(1 - Mathf.Abs(s - fold - 0.008f) / 0.006f);
                    px[y * W + x] = c;
                }
            var dice = new System.Random(1931);
            var ink = new Color(0.12f, 0.075f, 0.05f);
            for (int line = 0; line < 13; line++)
            {
                float y = H - 62 - line * 29, x = 46 + dice.Next(8), end = line == 12 ? W * 0.45f : W - 44 - dice.Next(line % 4 == 3 ? 150 : 26);
                float phase = (float)dice.NextDouble() * 6, word = 0;
                while (x < end)
                {
                    if (word <= 0)
                    {
                        x += 9 + dice.Next(6);
                        word = 22 + dice.Next(46);
                        phase += (float)dice.NextDouble() * 3;
                    }
                    float step = 0.35f;
                    x += step;
                    word -= step;
                    phase += step * 0.62f;
                    float tall = 5.2f + 5 * Mathf.Max(0, Mathf.Sin(phase * 0.31f + line));
                    float px0 = x + Mathf.Sin(phase) * 2.4f, py0 = y + Mathf.Sin(phase * 0.97f + 1.1f) * tall * 0.62f + (x - 40) * 0.016f;
                    Dab(px, W, H, px0, py0, 0.75f + 0.4f * Mathf.Abs(Mathf.Cos(phase)), ink, 0.75f);
                }
            }
            // The wax seal, low on the right.
            for (int i = 0; i < 40; i++) Dab(px, W, H, W - 84 + (float)(dice.NextDouble() - 0.5) * 26, 62 + (float)(dice.NextDouble() - 0.5) * 26, 17 + (float)dice.NextDouble() * 5, new Color(0.23f, 0.02f, 0.02f), 0.5f);
            Dab(px, W, H, W - 84, 62, 13, new Color(0.15f, 0.01f, 0.012f), 0.75f);
            for (int i = 0; i < 24; i++) Dab(px, W, H, W - 84 + Mathf.Cos(i * 0.2618f) * 13, 62 + Mathf.Sin(i * 0.2618f) * 13, 1.6f, new Color(0.36f, 0.05f, 0.04f), 0.6f);
            picture = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Cursed letter", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            picture.SetPixels(px);
            picture.Apply(true, true);
            return picture;
        }

        static void Dab(Color[] px, int w, int h, float x, float y, float r, Color c, float strength)
        {
            for (int j = Mathf.Max(0, (int)(y - r - 1)); j <= Mathf.Min(h - 1, (int)(y + r + 1)); j++)
                for (int i = Mathf.Max(0, (int)(x - r - 1)); i <= Mathf.Min(w - 1, (int)(x + r + 1)); i++)
                {
                    float d = Mathf.Sqrt((i - x) * (i - x) + (j - y) * (j - y));
                    float a = Mathf.Clamp01(r + 0.5f - d) * strength;
                    if (a > 0) px[j * w + i] = Color.Lerp(px[j * w + i], c, a);
                }
        }
    }
}

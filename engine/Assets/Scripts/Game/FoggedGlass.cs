using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new mirror's fog as it looks (GDD 26.18): soft and fine, with wet streaks where a palm has been and
    /// drops that run down and leave clear trails. Only a look: what is wiped is WipeLogic's, or a friend's word.
    /// </summary>
    public class FoggedGlass
    {
        const float DropAlpha = 0.16f;
        const float FogAlpha = 0.97f, FilmAlpha = 0.035f, TrailClear = 0.75f, RedrawSec = 1 / 30f, FollowPerSec = 9, NearShade = 0.65f, MistPerSec = 0.12f;
        const int MostDrops = 10;
        const float DropEveryM = 0.11f, DropR = 0.0022f, DropMps = 0.11f;
        /// <summary>Breath that comes from the other side: how wide, and how long it takes to go.</summary>
        const float BreathR = 0.13f, BreathGoesSec = 2.5f;

        class Drop { public Transform At; public float U, V, Speed, Wait, End; public bool On; }

        readonly int cols, rows;
        readonly float w, h;
        readonly float[] shown, want, trail, noise;
        readonly Color32[] pixels;
        readonly Texture2D texture;
        readonly Drop[] drops = new Drop[MostDrops];
        readonly System.Random dice = new System.Random(11);
        /// <summary>The glass the fog lies on, its front toward -z.</summary>
        public readonly Transform Glass;
        /// <summary>Where the reflection is drawn, hidden until there is one.</summary>
        public readonly MeshRenderer Mirror;
        float sinceDrawn, run, breath;
        Vector2 breathAt;
        bool dirty = true, following, misting;

        public FoggedGlass(Transform glass, Mesh plane)
        {
            Glass = glass;
            // Left out of the reflection's own picture (MirrorSelf).
            glass.gameObject.layer = HauntedHeld.LabelLayer;
            cols = HandsConfig.I("wipe", "fineCols");
            rows = HandsConfig.I("wipe", "fineRows");
            w = (float)HandsConfig.N("wipe", "widthM");
            h = (float)HandsConfig.N("wipe", "heightM");
            shown = new float[cols * rows];
            want = new float[cols * rows];
            trail = new float[cols * rows];
            noise = new float[cols * rows];
            pixels = new Color32[cols * rows];
            // Clouds in it, and long streaks as steam runs down glass.
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                    noise[y * cols + x] = 0.5f * Mathf.PerlinNoise(x * 0.07f, y * 0.06f + 40) + 0.3f * Mathf.PerlinNoise(x * 0.31f + 9, y * 0.05f) + 0.2f * (float)dice.NextDouble();
            for (int i = 0; i < shown.Length; i++) shown[i] = want[i] = 1;
            texture = new Texture2D(cols, rows, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var fog = Mat(Color.white, Look.Clear, 1);
            fog.mainTexture = texture;
            fog.SetFloat("_Smoothness", 0.2f);
            // Not as white as it is: a torch is held right up to it, and it would be one glare.
            fog.SetColor("_BaseColor", new Color(NearShade, NearShade, NearShade, 1));
            Piece("Fog", plane, fog, -0.004f).renderingLayerMask |= HeldTorch.LightLayer;
            Mirror = Piece("Reflection", plane, Mat(new Color(0.8f, 0.82f, 0.82f), Look.Unlit), -0.0012f);
            // Taken from behind the glass: the other way round seen from in front.
            Mirror.sharedMaterial.mainTextureScale = new Vector2(-1, 1);
            Mirror.sharedMaterial.mainTextureOffset = new Vector2(1, 0);
            Mirror.enabled = false;
            // Clear water, lit as the fog is: what is behind shows through it.
            var water = Mat(Color.white, Look.Clear, 1);
            water.SetColor("_BaseColor", new Color(0.8f, 0.85f, 0.88f, DropAlpha));
            water.SetFloat("_Smoothness", 0.9f);
            for (int i = 0; i < MostDrops; i++)
            {
                var d = Sphere(glass, DropR, water);
                d.name = "Drop";
                d.layer = HauntedHeld.LabelLayer;
                var seen = d.GetComponent<MeshRenderer>();
                seen.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                seen.renderingLayerMask |= HeldTorch.LightLayer;
                d.SetActive(false);
                drops[i] = new Drop { At = d.transform };
            }
            Draw();
        }

        MeshRenderer Piece(string name, Mesh plane, Material mat, float z)
        {
            var go = new GameObject(name);
            go.layer = HauntedHeld.LabelLayer;
            go.transform.SetParent(Glass, false);
            go.transform.localPosition = new Vector3(0, 0, z);
            go.AddComponent<MeshFilter>().sharedMesh = plane;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// <summary>At once as it is there: every frame while you wipe it.</summary>
        public void Show(float[] fog)
        {
            System.Array.Copy(fog, shown, shown.Length);
            System.Array.Copy(fog, want, want.Length);
            following = false;
            dirty = true;
        }

        /// <summary>All of it the same: fogged (1) or clean (0).</summary>
        public void Rest(float fog)
        {
            for (int i = 0; i < shown.Length; i++) { shown[i] = want[i] = fog; trail[i] = 0; }
            foreach (var d in drops) End(d);
            following = false;
            breath = 0;
            dirty = true;
            Draw();
        }

        /// <summary>As a friend leaves it: it goes there softly. now: at once.</summary>
        public void Follow(string coarse, bool now = false)
        {
            if (!WipeLogic.Finer(coarse, want, cols, rows)) return;
            misting = false;
            if (now) System.Array.Copy(want, shown, want.Length);
            following = true;
            dirty = true;
        }

        /// <summary>Wiped and left, it slowly mists over again: what was done there, really or not, is not to be read off it later.</summary>
        public void Mist()
        {
            for (int i = 0; i < want.Length; i++) { want[i] = 1; trail[i] = 0; }
            following = misting = true;
        }

        /// <summary>A palm moved here (meters from the middle): water gathers under it and runs.</summary>
        public void Wiped(float u, float v, float movedM, float brushX, float brushY)
        {
            run += movedM;
            if (run < DropEveryM) return;
            run = 0;
            foreach (var d in drops)
            {
                if (d.On) continue;
                d.U = Mathf.Clamp(u + ((float)dice.NextDouble() * 2 - 1) * brushX * 0.8f, -w / 2 + 0.01f, w / 2 - 0.01f);
                d.V = Mathf.Max(-h / 2 + 0.01f, v - brushY * (0.55f + 0.4f * (float)dice.NextDouble()));
                d.Speed = DropMps * (0.5f + (float)dice.NextDouble());
                d.Wait = 0.15f + (float)dice.NextDouble() * 0.6f;
                d.End = Mathf.Max(-h / 2, d.V - 0.12f - (float)dice.NextDouble() * 0.5f);
                d.On = true;
                d.At.gameObject.SetActive(true);
                return;
            }
        }

        /// <summary>The glass fogs here from the other side.</summary>
        public void Breathe(float u, float v)
        {
            breathAt = new Vector2(u, v);
            breath = 1;
        }

        static void End(Drop d)
        {
            d.On = false;
            d.At.gameObject.SetActive(false);
        }

        public void Update(float dt)
        {
            if (following)
            {
                float k = 1 - Mathf.Exp(-(misting ? MistPerSec : FollowPerSec) * dt), most = 0;
                for (int i = 0; i < shown.Length; i++)
                {
                    float d = want[i] - shown[i];
                    shown[i] += d * k;
                    most = Mathf.Max(most, Mathf.Abs(d));
                }
                following = most > 0.004f;
                dirty = true;
            }
            foreach (var d in drops)
            {
                if (!d.On) continue;
                d.Wait -= dt;
                // It hangs, then slips a little way, then hangs again.
                if (d.Wait <= 0)
                {
                    d.V -= d.Speed * dt;
                    d.U += (Mathf.PerlinNoise(d.V * 30, d.U * 50) - 0.48f) * 0.012f * dt;
                    Trail(d.U, d.V);
                    if (dice.NextDouble() < dt * 2.2) d.Wait = 0.1f + (float)dice.NextDouble() * 0.5f;
                    dirty = true;
                }
                if (d.V <= d.End) { End(d); continue; }
                d.At.localPosition = new Vector3(d.U, d.V, -0.0046f);
                d.At.localScale = Vector3.Scale(Vector3.one * (2 * DropR), new Vector3(1, 1.5f, 0.35f));
            }
            if (breath > 0) { breath = Mathf.MoveTowards(breath, 0, dt / BreathGoesSec); dirty = true; }
            sinceDrawn += dt;
            if (!dirty || sinceDrawn < RedrawSec) return;
            Draw();
        }

        void Trail(float u, float v)
        {
            int x = (int)((u / w + 0.5f) * cols), y = (int)((v / h + 0.5f) * rows);
            if (x < 0 || x >= cols || y < 0 || y >= rows) return;
            trail[y * cols + x] = 1;
            if (x + 1 < cols) trail[y * cols + x + 1] = Mathf.Max(trail[y * cols + x + 1], 0.35f);
        }

        void Draw()
        {
            sinceDrawn = 0;
            dirty = false;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    int i = y * cols + x;
                    float f = shown[i], n = noise[i];
                    if (breath > 0)
                    {
                        float dx = (x + 0.5f) / cols * w - w / 2 - breathAt.x, dy = (y + 0.5f) / rows * h - h / 2 - breathAt.y, d = Mathf.Sqrt(dx * dx + dy * dy) / BreathR;
                        if (d < 1) f = Mathf.Max(f, breath * 0.8f * (1 - d * d));
                    }
                    // Half wiped, the cloudier parts stay longer: streaks, not an even grey.
                    float soft = Mathf.Clamp01(f * 1.25f - (1 - f) * (1 - n) * 0.5f);
                    float a = Mathf.Max(FogAlpha * soft * (0.86f + 0.14f * n) * (1 - TrailClear * trail[i]), FilmAlpha * n * (f > 0 ? 1 : 0.4f));
                    byte g = (byte)(190 + 22 * n);
                    pixels[i] = new Color32(g, (byte)(g + 4), (byte)(g + 6), (byte)Mathf.RoundToInt(255 * a));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }
    }
}

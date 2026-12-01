using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new piano's keyboard (GDD 26.18): 52 white and 36 black keys of a real piano's size, laid in the keybed
    /// in place of the eight big ones. The tune's keys, A to A in the middle, go down on their own; a key the piano
    /// plays by itself glows faintly at its front. Its axes are three's, as the station's are (Stations.cs).
    /// </summary>
    public class PianoKeyboard
    {
        /// <summary>The keys' tops, where their fronts and backs are (out from the station's middle), and how far apart they lie.</summary>
        public const float TopY = 0.805f, FrontZ = 0.535f, BackZ = 0.385f, PitchM = 0.0248f;
        /// <summary>Where a finger presses a key, out from the station's middle, and how far it sinks there.</summary>
        public const float PressZ = 0.5f, SinkM = 0.0095f;
        const int Whites = 52, First = 21;
        const float GapM = 0.0012f, KeyM = 0.034f, BlackM = 0.0115f, BlackUpM = 0.011f, BlackLongM = 0.095f, Bevel = 0.0016f;
        const float DownPerSec = 22, UpPerSec = 11, GlowPerSec = 9, ShiverSec = 0.6f, ShiverM = 0.0016f;
        const string Blacks = "1011011";
        public readonly Transform Root;
        readonly Transform[] keys;
        readonly Material[] fronts;
        readonly Color[] ivories;
        readonly float[] down, glow;
        readonly bool[] held, lit;
        float shiver;

        public PianoKeyboard(Transform station)
        {
            Root = Group(station, "Keyboard");
            int count = HandsConfig.I("piano", "keys");
            TaskSounds.WarmPiano();
            keys = new Transform[count];
            fronts = new Material[count];
            ivories = new Color[count];
            down = new float[count];
            glow = new float[count];
            held = new bool[count];
            lit = new bool[count];
            var dice = new System.Random(88);
            var ivory = new Material[4];
            for (int i = 0; i < ivory.Length; i++) ivory[i] = Mat(Hex(new[] { 0xd9cfb6, 0xd2c6a8, 0xddd4be, 0xc9bb98 }[i]), Look.Standard);
            foreach (var m in ivory) m.SetFloat("_Smoothness", 0.55f);
            var ebony = Mat(Hex(0x14110f), Look.Standard);
            ebony.SetFloat("_Smoothness", 0.5f);
            var wood = Mat(Hex(0x21130d), Look.Standard);
            wood.SetFloat("_Smoothness", 0.5f);
            // The board behind the keys, a strip of red felt at its foot, and the maker's line on it.
            Box(Root, Whites * PitchM + 0.02, 0.115, BackZ - 0.268, wood, 0, TopY + 0.0245, (BackZ + 0.268) / 2);
            Box(Root, Whites * PitchM, 0.005, 0.004, Mat(Hex(0x4a0f12)), 0, TopY + 0.0005, BackZ + 0.001);
            var gilt = Mat(Hex(0x8a6a34), Look.Standard);
            Box(Root, 0.16, 0.0016, 0.001, gilt, 0, TopY + 0.046, BackZ + 0.0004);
            Box(Root, 0.09, 0.0016, 0.001, gilt, 0, TopY + 0.038, BackZ + 0.0004);
            var still = new Dictionary<Material, List<CombineInstance>>();
            for (int i = 0; i < Whites; i++)
            {
                float x = (i - (Whites - 1) / 2f) * PitchM;
                var made = ivory[dice.Next(ivory.Length)];
                int k = i - First;
                if (k >= 0 && k < count)
                {
                    // It turns about its back end.
                    var pivot = Group(Root, "Key " + k, x, TopY, BackZ);
                    fronts[k] = new Material(Mat(made.color, Look.StandardGlow));
                    fronts[k].SetFloat("_Smoothness", 0.55f);
                    ivories[k] = made.color;
                    var go = new GameObject("White");
                    go.transform.SetParent(pivot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = White();
                    go.AddComponent<MeshRenderer>().sharedMaterial = fronts[k];
                    keys[k] = pivot;
                }
                else Still(still, made, White(), P(x, TopY, BackZ));
                if (i < Whites - 1 && Blacks[i % 7] == '1') Still(still, ebony, Black(), P(x + PitchM / 2, TopY, BackZ));
            }
            foreach (var kv in still)
            {
                var mesh = new Mesh { name = "Keys", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                var go = new GameObject("Keys");
                go.transform.SetParent(Root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
            }
            Show();
        }

        static void Still(Dictionary<Material, List<CombineInstance>> all, Material m, Mesh mesh, Vector3 at)
        {
            if (!all.TryGetValue(m, out var list)) all[m] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.Translate(at) });
        }

        static Mesh white, black;

        /// <summary>A white key, its back end's top at the middle: toward you along Unity's -z.</summary>
        static Mesh White()
        {
            if (white == null) white = Block((PitchM - GapM) / 2, (PitchM - GapM) / 2, FrontZ - BackZ, -KeyM, 0, Bevel, 0);
            return white;
        }

        static Mesh Black()
        {
            if (black == null) black = Block(BlackM / 2, BlackM / 2 - 0.0012f, BlackLongM, -0.004f, BlackUpM, Bevel, 0.007f);
            return black;
        }

        /// <summary>A block from the back end forward, with its top edges bevelled; slope: how much the top's front end is drawn back.</summary>
        static Mesh Block(float halfLow, float halfTop, float length, float y0, float y1, float bevel, float slope)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = v.Count;
                v.AddRange(new[] { a, b, c, d });
                t.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            float ym = y1 - bevel, hm = halfTop, ht = halfTop - bevel, zf = -length, zm = -length + slope, zt = zm + bevel;
            Vector3 lb = new Vector3(-halfLow, y0, 0), rb = new Vector3(halfLow, y0, 0), lf = new Vector3(-halfLow, y0, zf), rf = new Vector3(halfLow, y0, zf);
            Vector3 mlb = new Vector3(-hm, ym, 0), mrb = new Vector3(hm, ym, 0), mlf = new Vector3(-hm, ym, zm), mrf = new Vector3(hm, ym, zm);
            Vector3 tlb = new Vector3(-ht, y1, 0), trb = new Vector3(ht, y1, 0), tlf = new Vector3(-ht, y1, zt), trf = new Vector3(ht, y1, zt);
            Quad(lf, mlf, mrf, rf);
            Quad(lb, mlb, mlf, lf);
            Quad(rf, mrf, mrb, rb);
            Quad(mlf, tlf, trf, mrf);
            Quad(mlb, tlb, tlf, mlf);
            Quad(mrf, trf, trb, mrb);
            Quad(tlf, tlb, trb, trf);
            var m = new Mesh { name = "Key" };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public int Count { get { return keys.Length; } }

        /// <summary>How far along the keyboard a tune's key lies from the station's middle (0 its lowest; parts of one between two).</summary>
        public static float Along(double key) { return (First + (float)key - (Whites - 1) / 2f) * PitchM; }

        /// <summary>Where a finger lies on a key now (the world), sunk as the key is: off metres over it.</summary>
        public Vector3 Spot(double key, float off = 0)
        {
            int k = Mathf.Clamp(Mathf.RoundToInt((float)key), 0, Count - 1);
            return Root.TransformPoint(P(Along(key), TopY - SinkM * down[k] + off, PressZ));
        }

        /// <summary>The tune's key nearest to where a ray meets the keyboard, as a number between; null off it.</summary>
        public double? Under(Ray ray)
        {
            var plane = new UnityEngine.Plane(Root.up, Root.TransformPoint(P(0, TopY, 0)));
            if (!plane.Raycast(ray, out float enter)) return null;
            var at = Root.InverseTransformPoint(ray.GetPoint(enter));
            return Mathf.Clamp(at.x / PitchM - First + (Whites - 1) / 2f, 0, Count - 1);
        }

        /// <summary>A ray lies on the tune's keys or near enough: a click off them (at the card, say) presses none.</summary>
        public bool On(Ray ray)
        {
            var plane = new UnityEngine.Plane(Root.up, Root.TransformPoint(P(0, TopY, 0)));
            if (!plane.Raycast(ray, out float enter)) return false;
            var at = Root.InverseTransformPoint(ray.GetPoint(enter));
            return -at.z > BackZ - OffM && -at.z < FrontZ + OffM && at.x > Along(0) - OffM && at.x < Along(Count - 1) + OffM;
        }
        const float OffM = 0.09f;

        /// <summary>A finger holds this key down now (-1: none), and the piano this one.</summary>
        public void Set(int finger, int ghost)
        {
            for (int i = 0; i < Count; i++)
            {
                held[i] = i == finger || i == ghost;
                lit[i] = i == ghost;
            }
        }

        /// <summary>A sour note: every key shivers with the strings.</summary>
        public void Shiver() { shiver = ShiverSec; }

        public void Rest()
        {
            Set(-1, -1);
        }

        public bool Still()
        {
            if (shiver > 0) return false;
            for (int i = 0; i < Count; i++) if (held[i] || down[i] > 0 || glow[i] > 0) return false;
            return true;
        }

        public void Update(float dt)
        {
            if (Still()) return;
            shiver = Mathf.Max(0, shiver - dt);
            for (int i = 0; i < Count; i++)
            {
                // Down with a finger's speed, and up as the hammer's weight lets it.
                down[i] = Mathf.MoveTowards(down[i], held[i] ? 1 : 0, dt * (held[i] ? DownPerSec : UpPerSec));
                glow[i] = Mathf.MoveTowards(glow[i], lit[i] ? 1 : 0, dt * GlowPerSec);
            }
            Show();
        }

        void Show()
        {
            for (int i = 0; i < Count; i++)
            {
                float d = down[i] * down[i] * (3 - 2 * down[i]) * SinkM;
                if (shiver > 0) d += Mathf.Abs(Mathf.Sin(shiver * 71 + i * 2.3f)) * ShiverM * shiver / ShiverSec;
                keys[i].localRotation = Quaternion.Euler(-Mathf.Atan2(d, PressZ - BackZ) * Mathf.Rad2Deg, 0, 0);
                // By the torch's light a glow alone is lost: the ivory itself turns amber.
                fronts[i].SetColor("_BaseColor", Color.Lerp(ivories[i], Hex(0xe08a2a), 0.75f * glow[i]));
                fronts[i].SetColor("_EmissionColor", Hex(0xc07a28) * (0.3f * glow[i]));
            }
        }
    }
}

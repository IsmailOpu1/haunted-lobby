using System;
using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// S1, the bed that breathes (config scares.bed; BedScareLogic): sometimes, coming into a bedroom, a shape lies under
    /// the sheet of its bed, and near it, it breathes. Look away and back: it has sat up, or the bed is empty. The shape
    /// is a sheet cloth-simulated over a body in Blender (tools/art/blender/build_bed_shape.py), lying and sat up, laid on
    /// the bed's own mattress in the bed's own linen. Each bed of the map that a grown-up fits in (2 m long) may have it,
    /// once a night; one at a time. Only you see it: the server is not told.
    /// </summary>
    public class BedScare
    {
        // Looks only: how high the chest rises, how far in from the headboard the head lies, the sounds' loudness.
        const float BreathM = 0.014f, HeadInsetM = 0.12f, BreathGain = 0.32f, RustleGain = 0.5f, FitsM = 2;

        class Bed
        {
            public string Id;
            public double X, Z;
            public Vector3 Centre;
            public Quaternion Turn;
            public float Floor, Top, WidthScale;
            public Material Linen;
            public BedScareLogic Logic;
        }

        readonly object c;
        readonly List<Bed> beds = new List<Bed>();
        readonly Loaded dice = new Loaded();
        readonly Transform shape;
        readonly MeshFilter lying, sitting;
        readonly Material own;
        readonly Mesh breathing;
        readonly Vector3[] rest, moved;
        readonly float[] lift;
        readonly AudioSource sound;
        readonly AudioClip breath, rustle;
        Bed active;

        /// <summary>A try-it run: the next bed you come to always has it, and it always sits up.</summary>
        public bool Always { get { return dice.Low; } set { dice.Low = value; } }

        /// <summary>The beds' dice; in a try-it run every roll comes out low (it comes, and it sits up).</summary>
        class Loaded : System.Random
        {
            public bool Low;
            protected override double Sample() { return Low ? 0 : base.Sample(); }
            public override double NextDouble() { return Sample(); }
        }

        public BedScare(object scares, string mapJson, WorldData world, DressedRooms dressed)
        {
            c = Json.Obj(scares, "bed");
            var model = Resources.Load<GameObject>("Things/bed_shape");
            if (model == null) { Debug.LogWarning("No bed shape model"); return; }
            var made = UnityEngine.Object.Instantiate(model);
            made.name = "Bed shape";
            UnityEngine.Object.DontDestroyOnLoad(made);
            shape = made.transform;
            foreach (var f in made.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.name == "Lying") lying = f;
                else if (f.name == "Sitting") sitting = f;
            }
            if (lying == null || sitting == null) { Debug.LogWarning("The bed shape lacks Lying or Sitting"); shape = null; return; }
            own = lying.GetComponent<MeshRenderer>().sharedMaterial;
            // The lying mesh breathes: each vertex rises by its own share (the vertex colour's red: chest and belly).
            breathing = UnityEngine.Object.Instantiate(lying.sharedMesh);
            breathing.MarkDynamic();
            lying.sharedMesh = breathing;
            rest = breathing.vertices;
            moved = (Vector3[])rest.Clone();
            var colours = breathing.colors;
            lift = new float[rest.Length];
            for (int i = 0; i < lift.Length; i++) lift[i] = colours.Length == rest.Length ? colours[i].r : 0;
            var b = breathing.bounds;
            Debug.Log("Bed shape: lying " + b.size.ToString("0.00") + " centred " + b.center.ToString("0.00") + ", sitting " + sitting.sharedMesh.bounds.size.ToString("0.00"));
            made.SetActive(false);

            sound = made.AddComponent<AudioSource>();
            sound.spatialBlend = 1;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 0.6f;
            sound.maxDistance = (float)Json.Num(c, "roomM");
            sound.dopplerLevel = 0;
            sound.loop = true;
            breath = Breath((float)Json.Num(c, "breathSec"));
            rustle = Rustle();

            foreach (var o in Json.Arr((Dictionary<string, object>)Json.Parse(mapJson), "furniture"))
            {
                var f = (Dictionary<string, object>)o;
                if ((f["kind"] as string) != "bed") continue;
                double sx = Json.Num(f, "sizeX"), sz = Json.Num(f, "sizeZ");
                if (Math.Max(sx, sz) < FitsM) continue;
                var bed = Place((string)f["id"], Json.Num(f, "x"), Json.Num(f, "z"), sx, sz, world, dressed);
                if (bed != null) beds.Add(bed);
            }
            Debug.Log("Bed shape: may come in " + beds.Count + " beds (" + string.Join(", ", beds.ConvertAll(x => x.Id)) + ")");
        }

        /// <summary>Where the shape lies on this bed: on its mattress, its head at the end against the wall.</summary>
        Bed Place(string id, double x, double z, double sx, double sz, WorldData world, DressedRooms dressed)
        {
            var centre = Coords.Place(world, x, z);
            bool alongX = sx > sz;
            float length = (float)Math.Max(sx, sz), width = (float)Math.Min(sx, sz);
            var axis = alongX ? Vector3.right : Vector3.forward;
            // The head end is the one nearer a wall: the bed's own pieces stand taller there (the headboard).
            var box = new Bounds(centre + Vector3.up * 1.2f, new Vector3(alongX ? length : width, 2.4f, alongX ? width : length));
            var pieces = new List<MeshRenderer>();
            if (dressed != null)
                foreach (var r in dressed.Root.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.bounds.Intersects(box) && r.bounds.size.x < 4 && r.bounds.size.z < 4) pieces.Add(r);
            float tallA = 0, tallB = 0;
            foreach (var r in pieces)
            {
                float along = Vector3.Dot(r.bounds.center - centre, axis);
                if (along > length * 0.3f) tallA = Mathf.Max(tallA, r.bounds.max.y);
                if (along < -length * 0.3f) tallB = Mathf.Max(tallB, r.bounds.max.y);
            }
            var head = tallA >= tallB ? axis : -axis;
            // The mattress's top: a ray down on the bed's own pieces, the canopy above left out.
            float floor = centre.y, top = floor + 0.6f;
            var colliders = new List<MeshCollider>();
            foreach (var r in pieces)
            {
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = f.sharedMesh;
                colliders.Add(mc);
            }
            Physics.SyncTransforms();
            bool found = false;
            foreach (float along in new[] { 0f, -0.25f, 0.2f })
            {
                if (Physics.Raycast(centre + axis * along * length + Vector3.up * 1.25f, Vector3.down, out var hit, 1.1f) && hit.point.y > floor + 0.25f && hit.point.y < floor + 1.1f)
                {
                    top = found ? Mathf.Max(top, hit.point.y) : hit.point.y;
                    found = true;
                }
            }
            foreach (var mc in colliders) UnityEngine.Object.Destroy(mc);
            // No mattress under the ray (a bare frame, a bunk's under the one above): no one lies there.
            if (!found) { Debug.Log("Bed shape: no mattress found on " + id + ", left out"); return null; }
            Material linen = null;
            foreach (var r in pieces)
                foreach (var m in r.sharedMaterials)
                    if (linen == null && m != null && (m.name.Contains("sheet") || m.name.Contains("linen") || m.name.Contains("blanket"))) linen = m;
            var bed = new Bed
            {
                Id = id,
                X = x,
                Z = z,
                // The shape's head is its own -z (Blender's +y, through glTF): turned so it lies toward the headboard.
                Turn = Quaternion.LookRotation(-head, Vector3.up),
                Floor = floor,
                Top = top,
                WidthScale = Mathf.Clamp((width - 0.2f) / 0.9f, 0.85f, 1.2f),
                Linen = linen,
                Logic = new BedScareLogic(c, dice),
            };
            bed.Centre = centre + head * (length / 2 - HeadInsetM - 0.82f);
            bed.Centre.y = top + 0.004f;
            Debug.Log("Bed shape place " + id + ": top " + (top - floor).ToString("0.00") + " m" + ", head " + head + ", linen " + (linen != null ? linen.name : "-") + ", " + pieces.Count + " pieces");
            return bed;
        }

        /// <summary>
        /// Each frame. eyes: your camera; clear: the map's line of sight from you to a point; may: no hunt, silence
        /// before one or meeting; take: whether a fright may come now (the gap between them and the options).
        /// </summary>
        public void Update(double now, float dt, Camera eyes, Func<double, double, bool> clear, bool may, Func<bool> take)
        {
            if (shape == null) return;
            var at = eyes.transform.position;
            foreach (var bed in beds)
            {
                if (active != null && active != bed && bed.Logic.Show == ScareShow.None)
                {
                    // One at a time: the others only wait their turn.
                    continue;
                }
                var flat = new Vector2(at.x - bed.Centre.x, at.z - bed.Centre.z);
                double dist = Mathf.Abs(at.y - bed.Centre.y) > 2.5f ? 99 : flat.magnitude;
                bool seen = InView(eyes, bed.Centre + Vector3.up * 0.25f) && clear(bed.X, bed.Z);
                var was = bed.Logic.Show;
                string what = bed.Logic.Update(now, dt, dist, seen, may, () => active == null && (Always || dice.NextDouble() < Json.Num(c, "chance")) && take());
                if (bed.Logic.Show != was || what != null) Shown(bed, was, what);
            }
            if (active != null && active.Logic.Show == ScareShow.Lying) Breathe(now);
            if (active != null) sound.volume = (active.Logic.Breathing ? BreathGain : 0) * TaskSounds.Out;
        }

        /// <summary>A night begins or ends: nothing under a sheet, and every bed may have it again (once) this night.</summary>
        public void NewNight()
        {
            foreach (var bed in beds) bed.Logic = new BedScareLogic(c, dice);
            if (shape != null) shape.gameObject.SetActive(false);
            sound?.Stop();
            active = null;
        }

        void Shown(Bed bed, ScareShow was, string what)
        {
            var show = bed.Logic.Show;
            Debug.Log("Bed shape " + bed.Id + ": " + was + " -> " + show + (what != null ? " (" + what + ")" : ""));
            if (show == ScareShow.None)
            {
                shape.gameObject.SetActive(false);
                sound.Stop();
                if (active == bed) active = null;
                return;
            }
            active = bed;
            shape.SetPositionAndRotation(bed.Centre, bed.Turn);
            shape.localScale = new Vector3(bed.WidthScale, 1, 1);
            if (!shape.gameObject.activeSelf)
            {
                var linen = TwoSided(bed.Linen ?? own);
                lying.GetComponent<MeshRenderer>().sharedMaterial = linen;
                sitting.GetComponent<MeshRenderer>().sharedMaterial = linen;
                shape.gameObject.SetActive(true);
                DressedRooms.Current?.LightMovable(shape.gameObject, bed.Floor);
                sound.clip = breath;
                sound.volume = 0;
                sound.Play();
            }
            lying.gameObject.SetActive(show == ScareShow.Lying);
            sitting.gameObject.SetActive(show == ScareShow.Sitting);
            // It sat up behind your back: the sheet's rustle is all you hear of it.
            if (what == "sit") sound.PlayOneShot(rustle, RustleGain * TaskSounds.Out);
        }

        /// <summary>The chest and belly rise and fall, a slow sleeper's breath, in step with the sound.</summary>
        void Breathe(double now)
        {
            float period = (float)Json.Num(c, "breathSec");
            float t = (float)(now % period) / period;
            // In over the first 40 % (as the sound's breath in), out over the rest.
            float up = t < 0.4f ? Mathf.SmoothStep(0, 1, t / 0.4f) : Mathf.SmoothStep(1, 0, (t - 0.4f) / 0.6f);
            float h = up * BreathM;
            for (int i = 0; i < rest.Length; i++) moved[i] = rest[i] + Vector3.up * (lift[i] * h);
            breathing.vertices = moved;
            breathing.RecalculateNormals();
            if (sound.isPlaying && Mathf.Abs(sound.time - t * breath.length) > 0.15f) sound.time = t * breath.length;
        }

        readonly Dictionary<Material, Material> twoSided = new Dictionary<Material, Material>();

        /// <summary>The sheet is one cloth: seen from inside too (its hood's inside, where it is open), as glTFast makes
        /// a double-sided glTF material (_Cull off).</summary>
        Material TwoSided(Material m)
        {
            if (!twoSided.TryGetValue(m, out var made))
            {
                made = new Material(m) { name = m.name + " (both sides)", doubleSidedGI = true };
                made.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
                twoSided[m] = made;
            }
            return made;
        }

        static bool InView(Camera eyes, Vector3 at)
        {
            var p = eyes.WorldToViewportPoint(at);
            return p.z > 0 && p.x > -0.05f && p.x < 1.05f && p.y > -0.05f && p.y < 1.05f;
        }

        /// <summary>One slow breath of a sleeper under a sheet: air in through the nose, a long soft breath out.</summary>
        static AudioClip Breath(float sec)
        {
            const int rate = 44100;
            int n = (int)(sec * rate);
            var data = new float[n];
            var r = new System.Random(3);
            double lp1 = 0, lp2 = 0, hp = 0, prev = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)n, w = r.NextDouble() * 2 - 1;
                // In: brighter and quicker; out: duller, longer, a little voiced.
                bool inhale = t < 0.4;
                double env = inhale ? Math.Sin(Math.PI * t / 0.4) * 0.7 : Math.Pow(Math.Sin(Math.PI * (t - 0.4) / 0.6), 1.5);
                double cut = inhale ? 0.25 : 0.12;
                lp1 += (w - lp1) * cut;
                lp2 += (lp1 - lp2) * cut;
                hp = 0.97 * (hp + lp2 - prev);
                prev = lp2;
                double hum = inhale ? 0 : Math.Sin(2 * Math.PI * 110 * i / rate) * 0.04 * env;
                data[i] = (float)((hp * 2.4 + hum) * env);
            }
            float peak = 1e-6f;
            foreach (var v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.8f;
            var clip = AudioClip.Create("Breath", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Bedclothes dragged as someone sits up: a soft swelling rustle.</summary>
        static AudioClip Rustle()
        {
            const int rate = 44100;
            int n = (int)(1.1 * rate);
            var data = new float[n];
            var r = new System.Random(8);
            double lp = 0, prev = 0, hp = 0, crinkle = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)n, w = r.NextDouble() * 2 - 1;
                lp += (w - lp) * 0.35;
                hp = 0.9 * (hp + lp - prev);
                prev = lp;
                if (r.NextDouble() < 0.004) crinkle = 1;
                crinkle *= 0.995;
                double env = Math.Sin(Math.PI * Math.Pow(t, 0.7)) * (0.6 + 0.4 * crinkle);
                data[i] = (float)(hp * env);
            }
            float peak = 1e-6f;
            foreach (var v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.8f;
            var clip = AudioClip.Create("Rustle", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

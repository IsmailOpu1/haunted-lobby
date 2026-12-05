using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The laundry's furnace fed, then the valve (T14, GDD 26.18): the cast-iron firebox on the boiler's collar with its
    /// door (hinged on your right), the coal scuttles brought and standing on the floor at its left, the coal tipped from a
    /// scuttle over the sill and falling in lumps, the embers and flames inside lighting the room as the fire grows, smoke
    /// when it chokes, a burst when it blows back, the valve's cast wheel and the gauge's needle. The models are
    /// build_chores_parts.py's. Your own FurnaceTask and a friend's look (Game.ShowFurnaceLook) both draw through this.
    /// The station's axes are three's (Shapes.P): x across the boiler's front, its +z (Unity -z) toward whoever works it.
    /// </summary>
    public class Furnace
    {
        /// <summary>The firebox's back on the boiler's collar (build_room.py boiler): its middle this high, this far out.</summary>
        public const float FireboxY = 0.41f, FireboxZ = 0.385f;
        /// <summary>The door's hinge line on the firebox (its own axes: HINGE_X at the mouth's left, on its face); the bar's
        /// middle on the door (build_chores_parts.py DOOR_W - 0.045, DOOR_MID, 0.068).</summary>
        public static readonly Vector3 HingeOnFirebox = new Vector3(-0.162f, 0, 0.12f);
        static readonly Vector3 BarOnDoor = new Vector3(0.265f, 0.019f, 0.068f);
        /// <summary>Fully open, the door has turned this far out toward you.</summary>
        const float DoorOpenDeg = 105;
        /// <summary>Where a scuttle's lip rests on the sill, just inside the mouth (three's).</summary>
        const float LipY = FireboxY - 0.098f + 0.006f, LipZ = FireboxZ + 0.105f;
        /// <summary>The scuttle (build_chores_parts.py): its lip and the cast grip low behind, on the hod.</summary>
        static readonly Vector3 LipOnHod = new Vector3(0, 0.275f, 0.286f), BackOnHod = new Vector3(0, 0.04f, -0.14f);
        /// <summary>Leaning on the sill its foot is on the floor (lip a little up, degrees forward); tipped right over; its
        /// bail lying back when let go.</summary>
        const float PitchRest = -8.6f, PitchFull = 80, BailLyingDeg = -72;
        /// <summary>The valve's wheel: its hub (three's) in front of the baked stem, its rim's radius; the hand takes the rim
        /// here (degrees from your right, counterclockwise as you see it: low on the left) and carries it round.</summary>
        public const float WheelX = 0.25f, WheelY = 1.1f, WheelZ = 0.448f, WheelR = 0.12f, GripFromDeg = 220;
        /// <summary>The gauge's middle (three's), for the eyes.</summary>
        const float GaugeX = -0.2f, GaugeY = 1.4f, GaugeZ = 0.37f;
        /// <summary>Coal lumps falling in at most this many a second (a scuttle tipped right over); embers this bright at the most.</summary>
        const float LumpsPerSec = 16, EmberGlow = 1.1f;

        public readonly Transform Root;
        readonly BoilerModel model;
        readonly Transform firebox, hinge, wheel, bed, glow;
        readonly Transform[] hods, bails, heaps;
        readonly Flame[] flames;
        readonly Material[] embers;
        readonly Light fire, bedLight;
        /// <summary>The rendering layer only the firebox's own lumps are on, lit by a gentle light of their own.</summary>
        const uint BedLayer = 1u << 5;
        readonly Transform[] lumps;
        readonly Vector3[] lumpV;
        readonly Transform[] puffs;
        readonly Material[] puffMats;
        readonly float[] puffAge;
        readonly Vector3[] puffV;
        float lumpDue, puffDue;
        double fireNow, fedNow, blowNow = -1, chokeNow = -1, doorNow, flowNow;
        Vector3 pourFrom;

        public Furnace(BoilerModel m)
        {
            model = m;
            Root = m.Root;
            firebox = m.Firebox;
            hinge = m.DoorHinge;
            // The red wheel gives way to the cast one.
            if (m.OldWheel != null) foreach (var r in m.OldWheel.GetComponentsInChildren<Renderer>()) r.enabled = false;
            wheel = Group(Root, "Valve wheel", WheelX, WheelY, WheelZ);
            ChoreParts.Part("Wheel", wheel, Vector3.zero, Quaternion.Euler(0, 180, 0));
            if (m.SetBand != null) m.SetBand(FurnaceLogic.N("safeMin"), FurnaceLogic.N("safeMax"));
            int count = (int)FurnaceLogic.N("scuttles");
            hods = new Transform[count];
            bails = new Transform[count];
            heaps = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                hods[i] = ChoreParts.Part("Scuttle", Root, Vector3.zero, Quaternion.identity);
                if (hods[i] == null) continue;
                heaps[i] = ChoreParts.Part("Coal", hods[i], Vector3.zero, Quaternion.identity);
                OutOfFireLight(heaps[i]);
                bails[i] = ChoreParts.Part("ScuttleBail", hods[i], ChoreParts.ScuttleEars, Quaternion.Euler(BailLyingDeg, 0, 0));
            }
            if (firebox != null)
            {
                // The banked embers on the grate (lit by their "ember" material), the flames over them, the light they give.
                bed = ChoreParts.Part("CoalBed", firebox, new Vector3(0, -0.092f, 0.06f), Quaternion.identity);
                var mats = new System.Collections.Generic.List<Material>();
                if (bed != null)
                    foreach (var r in bed.GetComponentsInChildren<Renderer>())
                        foreach (var mat in r.materials)
                            if (mat.name.StartsWith("ember")) mats.Add(mat);
                embers = mats.ToArray();
                flames = new Flame[4];
                for (int i = 0; i < flames.Length; i++)
                {
                    flames[i] = new Flame(firebox, 0.07f + 0.012f * (i % 2), 0.13f - 0.02f * Mathf.Abs(i - 1.5f), i * 1.7f);
                    flames[i].At.localPosition = new Vector3(-0.085f + i * 0.057f, -0.085f, 0.04f + 0.02f * (i % 2));
                }
                var lg = new GameObject("Fire light");
                glow = lg.transform;
                glow.SetParent(firebox, false);
                // High in the mouth, a hand's breadth and more from the grate and a scuttle at the sill (nearer, they would wash
                // white): it lights the room through the mouth.
                glow.localPosition = new Vector3(0, 0.075f, 0.1f);
                fire = lg.AddComponent<Light>();
                fire.type = LightType.Point;
                fire.color = Hex(0xff7a2a);
                fire.range = 3.2f;
                fire.shadows = LightShadows.None;
                fire.intensity = 0;
                // The bed's lumps are left out of that light (a few centimetres off, it washed them white) and have their own,
                // from above and before the mouth, so their facets read and glow orange as the fire grows.
                if (bed != null) foreach (var r in bed.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask = BedLayer;
                var bl = new GameObject("Bed light");
                bl.transform.SetParent(firebox, false);
                bl.transform.localPosition = new Vector3(0, 0.25f, 0.32f);
                bedLight = bl.AddComponent<Light>();
                bedLight.type = LightType.Point;
                bedLight.color = Hex(0xff7a2a);
                bedLight.range = 0.8f;
                bedLight.shadows = LightShadows.None;
                bedLight.intensity = 0;
                bl.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>().renderingLayers = BedLayer;
            }
            else { embers = new Material[0]; flames = new Flame[0]; }
            lumps = new Transform[12];
            lumpV = new Vector3[lumps.Length];
            for (int i = 0; i < lumps.Length; i++)
            {
                lumps[i] = ChoreParts.Part("Lump", Root, Vector3.zero, Quaternion.identity);
                OutOfFireLight(lumps[i]);
                if (lumps[i] != null) lumps[i].gameObject.SetActive(false);
            }
            puffs = new Transform[7];
            puffMats = new Material[puffs.Length];
            puffAge = new float[puffs.Length];
            puffV = new Vector3[puffs.Length];
            for (int i = 0; i < puffs.Length; i++)
            {
                var go = new GameObject("Smoke");
                go.transform.SetParent(Root, false);
                go.AddComponent<MeshFilter>().sharedMesh = Quad;
                puffMats[i] = Mat(new Color(0.11f, 0.1f, 0.095f), Look.UnlitClear, 0);
                puffMats[i].mainTexture = Soft;
                if (puffMats[i].HasProperty("_BaseMap")) puffMats[i].SetTexture("_BaseMap", Soft);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = puffMats[i];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.layer = HauntedHeld.LabelLayer;
                go.SetActive(false);
                puffs[i] = go.transform;
                puffAge[i] = 99;
            }
            Rest(null);
        }

        // ---------------------------------------------------------------- smoke's soft puff

        static Mesh quad;
        static Texture2D soft;
        static Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "Puff" };
                quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                quad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                quad.RecalculateBounds();
                return quad;
            }
        }
        /// <summary>
        /// The coal brought (the scuttles' heaps and the lumps falling from them) is left out of the room's lights and the fire's
        /// (they light the default rendering layer): held at the mouth, a few centimetres from the fire's light, it would wash
        /// pale. It stays black; the torch's near light (its layer) still catches its facets.
        /// </summary>
        static void OutOfFireLight(Transform t)
        {
            if (t == null) return;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask = HeldTorch.LightLayer;
        }

        /// <summary>A soft, lumpy round of smoke: dense in the middle, gone at its edge.</summary>
        static Texture2D Soft
        {
            get
            {
                if (soft != null) return soft;
                const int n = 64;
                soft = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                        float a = Mathf.Atan2(v, u), r = Mathf.Sqrt(u * u + v * v);
                        float edge = 0.78f + 0.12f * Mathf.Sin(a * 3 + 1.3f) + 0.08f * Mathf.Sin(a * 7 + 0.4f);
                        float d = Mathf.Clamp01(1 - r / edge);
                        float lump = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.11f, y * 0.11f);
                        px[y * n + x] = new Color(1, 1, 1, d * d * (3 - 2 * d) * lump);
                    }
                soft.SetPixels(px);
                soft.Apply();
                return soft;
            }
        }

        // ---------------------------------------------------------------- where things are

        public Vector3 At(double x, double y, double z) { return Root.TransformPoint(P(x, y, z)); }
        public Vector3 Up { get { return Root.up; } }
        /// <summary>Toward whoever stands at it, in the world.</summary>
        public Vector3 Toward { get { return -Root.forward; } }
        public Vector3 Mouth { get { return At(0, FireboxY - 0.03, FireboxZ + 0.06); } }
        public Vector3 Gauge { get { return At(GaugeX, GaugeY, GaugeZ); } }
        public Vector3 WheelHub { get { return At(WheelX, WheelY, WheelZ); } }
        /// <summary>Between the wheel and the gauge: what you look at turning it.</summary>
        public Vector3 ValveView { get { return Vector3.Lerp(WheelHub, Gauge, 0.36f); } }
        Vector3 LipAt { get { return At(0, LipY, LipZ); } }

        /// <summary>Where scuttle i stands on the floor at the firebox's left (three's), turned with its lip to the mouth.</summary>
        static Vector3 SpotLocal(int i) { return P(-0.36 - 0.26 * i, 0, 0.8 - 0.12 * i); }
        Vector3 SpotFoot(int i) { return Root.TransformPoint(SpotLocal(i)); }
        static float SpotYaw(int i)
        {
            var to = P(0, 0, LipZ) - SpotLocal(i);
            return Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        }
        Quaternion Hod(float yaw, float pitch) { return Root.rotation * Quaternion.Euler(pitch, yaw, 0); }
        /// <summary>The scuttle's foot with its lip on the sill, tipped so far.</summary>
        Vector3 FootAtSill(float pitch) { return LipAt - Hod(0, pitch) * LipOnHod; }
        /// <summary>The bail's roll of a scuttle standing so, its bail turned so far from upright on the hod.</summary>
        static Vector3 RollOf(Vector3 foot, Quaternion hod, float bailDeg)
        {
            return foot + hod * (ChoreParts.ScuttleEars + Quaternion.Euler(bailDeg, 0, 0) * new Vector3(0, ChoreParts.ScuttleBailM, 0));
        }
        static Vector3 BackOf(Vector3 foot, Quaternion hod) { return foot + hod * BackOnHod; }

        /// <summary>A fist's frame on a bar (BodyPose.Handle, build_thing_grips.py): the bar along its y, the fingers wrapping
        /// round from the far side, the forearm coming from whoever stands at the furnace.</summary>
        public Quaternion Fist(Vector3 bar)
        {
            var away = Vector3.ProjectOnPlane(Root.forward, bar);
            if (away.sqrMagnitude < 1e-6) away = -Root.up;
            return Quaternion.LookRotation(away.normalized, bar.normalized);
        }

        /// <summary>The door's turn, opened so far (0 shut, 1 fully), and its bar's middle then (the world).</summary>
        Quaternion DoorTurn(double open) { return firebox.rotation * Quaternion.Euler(0, -(float)open * DoorOpenDeg, 0); }
        public Vector3 BarAt(double open)
        {
            if (firebox == null) return Mouth;
            return firebox.TransformPoint(HingeOnFirebox) + DoorTurn(open) * BarOnDoor;
        }
        /// <summary>The fist on the door's upright bar: the palm toward the hinge, the fingers round behind it.</summary>
        Quaternion BarFist(double open)
        {
            if (firebox == null) return Root.rotation;
            var t = DoorTurn(open);
            return Quaternion.LookRotation(t * Vector3.back, t * Vector3.up);
        }

        /// <summary>The rim's point at an angle (degrees from your right, counterclockwise as you see it), and the fist on it.</summary>
        public Vector3 Rim(float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return WheelHub + Root.TransformDirection(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0)) * WheelR;
        }
        public Quaternion RimFist(float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return Fist(Root.TransformDirection(new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0)));
        }

        // ---------------------------------------------------------------- the work, moment by moment

        /// <summary>Where the hand is at a moment of the work, and the scuttle being worked (Worked: its index, or -1).</summary>
        public struct Moment
        {
            public Vector3 Hand;
            public Quaternion Turn;
            /// <summary>The hand is at work (not resting before you).</summary>
            public bool Busy;
            public int Worked;
            public Vector3 Foot;
            public Quaternion HodTurn;
            public float Bail;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        static float Part(float t, float from, float to) { return Mathf.Clamp01((t - from) / (to - from)); }
        public static float Pitch(double tilt) { return Mathf.Lerp(PitchRest, PitchFull, Mathf.Clamp01((float)tilt)); }

        /// <summary>
        /// The hand and the scuttle being worked at a step of FurnaceLogic and how far through it (door, take, tilt, down;
        /// the valve's hold: degrees carried since taking the rim, and letting go to take it again), from and back to the
        /// hand resting before you (restAt, restTurn: the world). Every step starts where the one before it ends.
        /// </summary>
        public Moment Pose(FurnaceLogic.Step step, double door, int fed, double take, double tilt, double down, double handDeg, double regrip, double blowback, Vector3 restAt, Quaternion restTurn)
        {
            var m = new Moment { Hand = restAt, Turn = restTurn, Worked = -1, Bail = BailLyingDeg };
            int i = Mathf.Clamp(fed, 0, hods.Length - 1);
            float freeAt = (float)FurnaceLogic.N("doorFreeAt");
            switch (step)
            {
                case FurnaceLogic.Step.Open:
                {
                    // On the bar until the door swings on by itself; then the hand lets it go and draws back.
                    float d = (float)door;
                    if (d < freeAt) { m.Hand = BarAt(d); m.Turn = BarFist(d); m.Busy = true; }
                    else
                    {
                        float e = Ease((d - freeAt) / (1 - freeAt) * 2.5f);
                        m.Hand = Vector3.Lerp(BarAt(freeAt), restAt, e);
                        m.Turn = Quaternion.Slerp(BarFist(freeAt), restTurn, e);
                        m.Busy = e < 1;
                    }
                    break;
                }
                case FurnaceLogic.Step.Shut:
                    m.Hand = BarAt(door);
                    m.Turn = BarFist(door);
                    m.Busy = true;
                    break;
                case FurnaceLogic.Step.Take:
                {
                    // Reached for the next scuttle's bail, which is raised; carried by it over to the mouth and leant on the
                    // sill (its foot on the floor); the hand goes from the bail to the grip low behind.
                    float t = (float)take;
                    m.Worked = i;
                    m.Busy = true;
                    var spot = SpotFoot(i);
                    float yaw = SpotYaw(i);
                    var spotTurn = Hod(yaw, 0);
                    if (t < 0.25f)
                    {
                        float e = Ease(t / 0.25f);
                        m.Foot = spot; m.HodTurn = spotTurn; m.Bail = BailLyingDeg;
                        m.Hand = Vector3.Lerp(restAt, RollOf(spot, spotTurn, BailLyingDeg), e);
                        m.Turn = Quaternion.Slerp(restTurn, Fist(spotTurn * Vector3.right), e);
                    }
                    else if (t < 0.4f)
                    {
                        m.Foot = spot; m.HodTurn = spotTurn;
                        m.Bail = Mathf.Lerp(BailLyingDeg, 0, Ease(Part(t, 0.25f, 0.4f)));
                        m.Hand = RollOf(spot, spotTurn, m.Bail);
                        m.Turn = Fist(spotTurn * Vector3.right);
                    }
                    else if (t < 0.82f)
                    {
                        float c = Ease(Part(t, 0.4f, 0.82f));
                        float pitch = c * PitchRest;
                        m.HodTurn = Hod(Mathf.LerpAngle(yaw, 0, c), pitch);
                        m.Foot = Vector3.Lerp(spot, FootAtSill(PitchRest), c) + Up * (0.14f * Mathf.Sin(Mathf.PI * c));
                        // The bail hangs straight up from the ears, the hod hanging under the fist.
                        m.Bail = -pitch;
                        m.Hand = RollOf(m.Foot, m.HodTurn, m.Bail);
                        m.Turn = Fist(m.HodTurn * Vector3.right);
                    }
                    else
                    {
                        float c = Ease(Part(t, 0.82f, 1));
                        m.HodTurn = Hod(0, PitchRest);
                        m.Foot = FootAtSill(PitchRest);
                        m.Bail = Mathf.Lerp(-PitchRest, BailLyingDeg, c);
                        var roll = RollOf(m.Foot, m.HodTurn, -PitchRest);
                        var back = BackOf(m.Foot, m.HodTurn);
                        m.Hand = Vector3.Lerp(roll, back, c) + Up * (0.05f * Mathf.Sin(Mathf.PI * c));
                        m.Turn = Fist(m.HodTurn * Vector3.right);
                    }
                    break;
                }
                case FurnaceLogic.Step.Feed:
                {
                    // The back lifted: the scuttle turns about its lip on the sill and the coal slides in.
                    float pitch = Pitch(tilt);
                    m.Worked = i;
                    m.Busy = true;
                    m.HodTurn = Hod(0, pitch);
                    m.Foot = FootAtSill(pitch);
                    m.Bail = BailLyingDeg;
                    m.Hand = BackOf(m.Foot, m.HodTurn);
                    m.Turn = Fist(m.HodTurn * Vector3.right);
                    break;
                }
                case FurnaceLogic.Step.Down:
                {
                    // Emptied: righted onto its foot, taken by its bail and set back where it stood, its bail laid down.
                    float t = (float)down;
                    float yaw = SpotYaw(i);
                    var spot = SpotFoot(i);
                    m.Worked = i;
                    m.Busy = true;
                    float pitchWas = Pitch(tilt);
                    if (t < 0.2f)
                    {
                        float pitch = Mathf.Lerp(pitchWas, PitchRest, Ease(t / 0.2f));
                        m.HodTurn = Hod(0, pitch);
                        m.Foot = FootAtSill(pitch);
                        m.Bail = BailLyingDeg;
                        m.Hand = BackOf(m.Foot, m.HodTurn);
                        m.Turn = Fist(m.HodTurn * Vector3.right);
                    }
                    else if (t < 0.4f)
                    {
                        float c = Ease(Part(t, 0.2f, 0.4f));
                        m.HodTurn = Hod(0, PitchRest);
                        m.Foot = FootAtSill(PitchRest);
                        m.Bail = Mathf.Lerp(BailLyingDeg, -PitchRest, c);
                        m.Hand = Vector3.Lerp(BackOf(m.Foot, m.HodTurn), RollOf(m.Foot, m.HodTurn, -PitchRest), c) + Up * (0.05f * Mathf.Sin(Mathf.PI * c));
                        m.Turn = Fist(m.HodTurn * Vector3.right);
                    }
                    else if (t < 0.85f)
                    {
                        float c = Ease(Part(t, 0.4f, 0.85f));
                        float pitch = (1 - c) * PitchRest;
                        m.HodTurn = Hod(Mathf.LerpAngle(0, yaw, c), pitch);
                        m.Foot = Vector3.Lerp(FootAtSill(PitchRest), spot, c) + Up * (0.1f * Mathf.Sin(Mathf.PI * c));
                        m.Bail = -pitch;
                        m.Hand = RollOf(m.Foot, m.HodTurn, m.Bail);
                        m.Turn = Fist(m.HodTurn * Vector3.right);
                    }
                    else
                    {
                        float c = Ease(Part(t, 0.85f, 1));
                        m.HodTurn = Hod(yaw, 0);
                        m.Foot = spot;
                        m.Bail = Mathf.Lerp(0, BailLyingDeg, c);
                        m.Hand = RollOf(spot, m.HodTurn, m.Bail);
                        m.Turn = Fist(m.HodTurn * Vector3.right);
                    }
                    break;
                }
                case FurnaceLogic.Step.Valve:
                {
                    // Hand over hand: carried round on the rim regripDeg, then let go and taken again further back.
                    m.Busy = true;
                    if (regrip >= 0)
                    {
                        float r = Ease((float)regrip);
                        float from = GripFromDeg + (float)FurnaceLogic.N("regripDeg");
                        float deg = Mathf.Lerp(from, GripFromDeg, r);
                        m.Hand = Rim(deg) + Toward * (0.06f * Mathf.Sin(Mathf.PI * (float)regrip));
                        m.Turn = RimFist(deg);
                    }
                    else
                    {
                        float deg = GripFromDeg + (float)handDeg;
                        m.Hand = Rim(deg);
                        m.Turn = RimFist(deg);
                    }
                    break;
                }
            }
            // Blown back at: the hand snatched back from the mouth and up.
            if (blowback >= 0 && blowback < 1)
            {
                float b = Mathf.Sin(Mathf.PI * Mathf.Clamp01((float)blowback * 1.6f));
                m.Hand += (Toward * 0.16f + Up * 0.06f) * b;
            }
            return m;
        }

        /// <summary>The fist round a scuttle's bail with the arm hanging at your side: the roll along the way you face.</summary>
        public Quaternion HangTurn { get { return Quaternion.LookRotation(-Root.up, Root.forward); } }

        /// <summary>
        /// Brought in your hand (GDD 26.18): scuttle i swung from your side (the fist at hangAt, the world) down onto its place
        /// on the floor, then its bail laid back (t 0 to 1).
        /// </summary>
        public Moment SetDown(int i, float t, Vector3 hangAt)
        {
            var m = new Moment { Worked = i, Busy = true };
            var spot = SpotFoot(i);
            var spotTurn = Hod(SpotYaw(i), 0);
            if (t < 0.75f)
            {
                float c = Ease(t / 0.75f);
                m.HodTurn = Quaternion.Slerp(Hod(90, 0), spotTurn, c);
                m.Bail = 0;
                m.Hand = Vector3.Lerp(hangAt, RollOf(spot, spotTurn, 0), c);
                m.Turn = Quaternion.Slerp(HangTurn, Fist(spotTurn * Vector3.right), c);
                m.Foot = m.Hand - m.HodTurn * (ChoreParts.ScuttleEars + new Vector3(0, ChoreParts.ScuttleBailM, 0));
                return m;
            }
            m.HodTurn = spotTurn;
            m.Foot = spot;
            m.Bail = Mathf.Lerp(0, BailLyingDeg, Ease(Part(t, 0.75f, 1)));
            m.Hand = RollOf(spot, spotTurn, m.Bail);
            m.Turn = Fist(spotTurn * Vector3.right);
            return m;
        }

        // ---------------------------------------------------------------- drawing it

        /// <summary>The door opened so far (0 shut, 1 fully).</summary>
        public void Door(double open)
        {
            doorNow = Mathf.Clamp01((float)open);
            if (hinge != null) hinge.localRotation = Quaternion.Euler(0, -(float)doorNow * DoorOpenDeg, 0);
        }

        /// <summary>The valve's wheel turned so far (degrees, counterclockwise as you see it opens), and the gauge's needle.</summary>
        public void Valve(double wheelDeg, double needle)
        {
            if (wheel != null) wheel.localRotation = Quaternion.AngleAxis((float)wheelDeg, Vector3.forward);
            if (model.SetValve != null) model.SetValve(0, needle);
        }

        /// <summary>The fire (0 to 1), the coal fed so far (0 to 1), a blow-back and a choke under way (0 to 1, or -1).</summary>
        public void Fire(double fireLevel, double fed, double blowback, double choke)
        {
            if (choke >= 0 && chokeNow < 0) puffDue = 0;
            fireNow = fireLevel;
            fedNow = fed;
            blowNow = blowback;
            chokeNow = choke;
            if (bed != null) bed.localScale = new Vector3(1, 0.6f + 1.4f * Mathf.Clamp01((float)System.Math.Max(fed, fireLevel)), 1);
        }

        /// <summary>Coal pouring over the scuttle's lip so fast (0 to 1 of the most), from its lip (the world).</summary>
        public void Pour(double flowShare, Vector3 lip)
        {
            flowNow = flowShare;
            pourFrom = lip;
        }

        /// <summary>
        /// The scuttles: so many brought (standing at their places), so many burnt (empty); the one worked (or -1) where the
        /// moment has it, with coal left in it (0 to 1).
        /// </summary>
        public void Scuttles(int brought, int fed, Moment m, double coal)
        {
            for (int i = 0; i < hods.Length; i++)
            {
                if (hods[i] == null) continue;
                bool shown = i < brought;
                if (hods[i].gameObject.activeSelf != shown) hods[i].gameObject.SetActive(shown);
                if (!shown) continue;
                bool worked = i == m.Worked;
                if (worked)
                {
                    hods[i].position = m.Foot;
                    hods[i].rotation = m.HodTurn;
                }
                else
                {
                    hods[i].position = SpotFoot(i);
                    hods[i].rotation = Hod(SpotYaw(i), 0);
                }
                if (bails[i] != null) bails[i].localRotation = Quaternion.Euler(worked ? m.Bail : BailLyingDeg, 0, 0);
                // The heap sinks in the hod as it pours; burnt, the hod is empty.
                float left = i < fed ? 0 : worked ? Mathf.Clamp01((float)coal) : 1;
                if (heaps[i] != null)
                {
                    bool any = left > 0.04f;
                    if (heaps[i].gameObject.activeSelf != any) heaps[i].gameObject.SetActive(any);
                    float s = 0.55f + 0.45f * left;
                    heaps[i].localScale = new Vector3(s, s, s);
                    heaps[i].localPosition = new Vector3(0, 0.2f * (1 - s), 0.03f * (1 - s));
                }
            }
        }

        /// <summary>The lip of the scuttle worked, as the moment has it (the world).</summary>
        public Vector3 LipOf(Moment m) { return m.Foot + m.HodTurn * LipOnHod; }
        /// <summary>The middle of a scuttle as the moment has it (the world), for the torch.</summary>
        public Vector3 ScuttleMiddle(Moment m) { return m.Foot + m.HodTurn * new Vector3(0, 0.15f, 0.05f); }

        /// <summary>The fire flickers, flames lick, lumps fall and smoke rises; flames face this camera.</summary>
        public void Update(float dt, double time, Camera eye)
        {
            float f = Mathf.Clamp01((float)fireNow);
            bool still = Options.Photosensitive;
            float flicker = still ? 1 : 1 + 0.12f * Mathf.Sin((float)time * 9.3f) + 0.07f * Mathf.Sin((float)time * 23.1f + 1.1f);
            float burst = blowNow >= 0 ? Mathf.Sin(Mathf.PI * Mathf.Clamp01((float)blowNow)) : 0;
            float choked = chokeNow >= 0 ? 1 - 0.6f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((float)chokeNow)) : 1;
            float open = (float)doorNow;
            if (fire != null)
            {
                // Through the shut door only the vents and the gaps glow; open, the mouth lights the room.
                float out_ = 0.12f + 0.88f * Mathf.SmoothStep(0, 1, open);
                fire.intensity = (0.25f + 2.6f * f) * flicker * choked * out_ + 7 * burst;
                fire.range = 2.2f + 1.6f * f + 1.5f * burst;
                if (bedLight != null) bedLight.intensity = (0.3f + 1.5f * f) * flicker * choked + 2 * burst;
            }
            var ember = Hex(0xff5a18) * (EmberGlow * (0.25f + 0.75f * f) * flicker * choked + 2 * burst);
            foreach (var mat in embers)
                if (mat != null && mat.HasProperty("emissiveFactor")) mat.SetVector("emissiveFactor", new Vector4(ember.r, ember.g, ember.b, 1));
            for (int i = 0; i < flames.Length; i++)
            {
                float level = Mathf.Clamp01(f * 1.1f - 0.12f + 0.08f * (i % 2)) * choked;
                // A blow-back throws the flames out of the mouth at you.
                flames[i].At.localScale = Vector3.one * (1 + 1.8f * burst);
                flames[i].Set(Mathf.Max(level, burst), time, burst > 0 ? -0.6f * burst : 0.05f);
                if (eye != null) flames[i].Face(eye);
            }
            // Coal falling in lumps from the lip into the mouth.
            lumpDue -= dt * LumpsPerSec * Mathf.Clamp01((float)flowNow);
            var floor = Root.TransformPoint(P(0, FireboxY - 0.08, 0)).y;
            for (int i = 0; i < lumps.Length; i++)
            {
                var l = lumps[i];
                if (l == null) continue;
                if (!l.gameObject.activeSelf)
                {
                    if (lumpDue > 0 || flowNow <= 0) continue;
                    lumpDue += 1;
                    l.gameObject.SetActive(true);
                    float k = i * 0.618f % 1;
                    l.position = pourFrom + Root.TransformDirection(new Vector3((k - 0.5f) * 0.12f, 0, 0.01f));
                    l.rotation = Quaternion.Euler(k * 360, k * 720, k * 200);
                    lumpV[i] = Root.forward * (0.45f + 0.3f * k) + Up * 0.05f;
                    continue;
                }
                lumpV[i] += Vector3.down * 9.8f * dt;
                l.position += lumpV[i] * dt;
                l.Rotate(300 * dt, 170 * dt, 0);
                if (l.position.y < floor || Root.InverseTransformPoint(l.position).z > -(FireboxZ + 0.01f)) l.gameObject.SetActive(false);
            }
            if (lumpDue < 0) lumpDue = 0;
            // Smoke billowing out of the mouth while it is choked, and up the boiler's front.
            if (chokeNow >= 0 && chokeNow < 0.8)
            {
                puffDue -= dt;
                if (puffDue <= 0)
                    for (int i = 0; i < puffs.Length; i++)
                        if (puffAge[i] >= 1)
                        {
                            puffAge[i] = 0;
                            float k = i * 0.618f % 1;
                            puffs[i].position = Mouth + Root.TransformDirection(new Vector3((k - 0.5f) * 0.14f, 0.05f, -0.06f));
                            puffV[i] = Up * (0.28f + 0.12f * k) + Toward * (0.1f + 0.05f * k) + Root.right * ((k - 0.5f) * 0.08f);
                            puffDue = 0.16f;
                            break;
                        }
            }
            for (int i = 0; i < puffs.Length; i++)
            {
                bool on = puffAge[i] < 1;
                if (puffs[i].gameObject.activeSelf != on) puffs[i].gameObject.SetActive(on);
                if (!on) continue;
                puffAge[i] += dt / 2.2f;
                puffs[i].position += puffV[i] * dt;
                puffV[i] *= 1 - 0.6f * dt;
                float a = puffAge[i];
                puffs[i].localScale = Vector3.one * (0.12f + 0.5f * a);
                if (eye != null) puffs[i].rotation = Quaternion.LookRotation(puffs[i].position - eye.transform.position);
                var c = new Color(0.11f, 0.1f, 0.095f, 0.75f * Mathf.Sin(Mathf.PI * Mathf.Min(1, a * 1.4f)) * (1 - a));
                puffMats[i].color = c;
                if (puffMats[i].HasProperty("_BaseColor")) puffMats[i].SetColor("_BaseColor", c);
            }
        }

        /// <summary>Nobody at it: the door, scuttles, fire and valve as they were left (kept: yours, else as it starts).</summary>
        public void Rest(FurnaceLogic kept)
        {
            Door(kept != null ? kept.Door : 0);
            Valve(kept != null ? kept.Wheel : 0, kept != null ? kept.Needle : FurnaceLogic.N("startPressure"));
            Fire(kept != null ? kept.Fire : FurnaceLogic.N("startFire"), kept != null ? kept.FireTo : FurnaceLogic.N("startFire"), -1, -1);
            Pour(0, Mouth);
            Scuttles(kept != null ? kept.Brought : 0, kept != null ? kept.Fed : 0, new Moment { Worked = -1 }, 1);
        }
    }
}

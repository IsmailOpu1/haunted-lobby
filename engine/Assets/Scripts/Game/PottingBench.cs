using System.Collections.Generic;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The potting bench watered (T5, GDD 26.18): a cast-iron pitcher pump at the left end whose lever works the plunger,
    /// the zinc bucket you fetched (under the spout, or in a hand by its bail), the water in it and falling from the spout
    /// and over its lip, and three pots of dead roses whose soil darkens as it soaks. The models are build_chores_parts.py's;
    /// the room's baked pump, pail and roses are hidden while this draws. Your own WaterRosesTask and a friend's look
    /// (Game.ShowRosesLook) both draw through this. The station's axes are three's (Shapes.P): x along the bench, its +z
    /// (Unity -z) toward whoever stands at it.
    /// </summary>
    public class PottingBench
    {
        /// <summary>The bench's top; the pump's foot (its middle) and the line along the bench everything stands on.</summary>
        public const float TableY = (float)Stations.RosesTableY, PumpX = -0.62f, LineZ = 0.06f;
        /// <summary>The pump (build_chores_parts.py): the lever's pivot from its foot, the spout's lip, the plunger rod's length.</summary>
        const float PivotX = -0.045f, PivotY = 0.47f, SpoutX = 0.182f, SpoutY = 0.245f, LeverUpDeg = 42, LeverGripM = 0.25f, StubM = 0.06f;
        /// <summary>Worked all the way down, the lever turns this far.</summary>
        const float LeverDownDeg = 60;
        /// <summary>The bucket (build_chores_parts.py): its rim's radius and height, its ears, its bail's roll above them, its
        /// floor inside; the water's radius at the floor and at the rim.</summary>
        public const float RimR = 0.118f, PailH = 0.215f, EarY = 0.185f, BailH = 0.13f, FloorIn = 0.012f, WaterTopIn = 0.2f, WaterR0 = 0.087f, WaterR1 = 0.114f;
        /// <summary>The bail lying down toward you when nobody holds it.</summary>
        public const float BailDownDeg = -78;
        /// <summary>Tipped all the way (Tilt 1), the bucket leans this far.</summary>
        public const float TipDeg = 95;
        /// <summary>Carried over the pots, its ears this high over the bench (its foot just clear of the pots' rims), sinking to
        /// this as it tips all the way (its lip then a hand's width over a rim); set down, it stands this far right of the spout
        /// first (clear of the spout's lip when lifted); where it pours from when carried at its first (the logic's spout).</summary>
        public const float CarryEarsY = 0.4f, PourEarsY = 0.34f, ClearX = -0.29f, PourStartU = -0.17f;
        /// <summary>The pots: where along the bench (their middles), their soil's top, where the dead roses rise in them.</summary>
        public static readonly double[] PotU = { -0.14, 0.17, 0.48 };
        const float SoilY = 0.143f, RosesScale = 0.62f, PotRimY = 0.17f;
        /// <summary>Where along a pot the lip is held: a little left of its middle, over the soil and clear of the stems.</summary>
        public const float AimLeftM = 0.03f;
        /// <summary>Soaked soil is this much darker than dry.</summary>
        const float WetShade = 0.4f;
        Color drySoil = Color.white;

        public readonly Transform Root;
        readonly RosesModel model;
        readonly Transform pivot, lever, plunger, bucket, bail, water, spoutStream, pourStream;
        readonly Transform[] pots, soil, pools;
        readonly Material[] soilMats;
        readonly List<GameObject> old = new List<GameObject>();
        readonly List<GameObject> baked = new List<GameObject>();

        public PottingBench(RosesModel m)
        {
            model = m;
            Root = m.Root;
            // The old puzzle's live parts (the jugs, the vase, its tag) are put away; the table stays.
            foreach (Transform c in Root)
                if (c.gameObject != m.Table) old.Add(c.gameObject);
            HideOld();
            HideBaked();
            var pump = ChoreParts.Part("Pump", Root, P(PumpX, TableY, LineZ), Quaternion.identity);
            pivot = Group(Root, "Lever pivot");
            pivot.localPosition = P(PumpX + PivotX, TableY + PivotY, LineZ);
            // The lever's arm runs out to the left (its own -z turned to -x).
            lever = ChoreParts.Part("PumpHandle", pivot, Vector3.zero, Quaternion.Euler(0, 90, 0));
            plunger = ChoreParts.Part("Plunger", Root, Vector3.zero, Quaternion.identity);
            bucket = ChoreParts.Part("Bucket", Root, Vector3.zero, Quaternion.identity);
            if (bucket != null) bail = ChoreParts.Part("Bail", bucket, new Vector3(0, EarY, 0), Quaternion.Euler(BailDownDeg, 0, 0));
            water = ChoreParts.Part("Water", Root, Vector3.zero, Quaternion.identity);
            spoutStream = ChoreParts.Part("Stream", Root, Vector3.zero, Quaternion.identity);
            pourStream = ChoreParts.Part("Stream", Root, Vector3.zero, Quaternion.identity);
            pots = new Transform[PotU.Length];
            soil = new Transform[PotU.Length];
            pools = new Transform[PotU.Length];
            soilMats = new Material[PotU.Length];
            for (int i = 0; i < PotU.Length; i++)
            {
                pots[i] = ChoreParts.Part("Pot", Root, P(PotU[i], TableY, LineZ), Quaternion.Euler(0, 37 * i, 0));
                soil[i] = ChoreParts.Part("Soil", Root, P(PotU[i], TableY + SoilY, LineZ), Quaternion.identity);
                // The dead roses lean back and right in their pot, away from where the water goes.
                var bush = ChoreParts.Part(i % 2 == 0 ? "Roses" : "RosesB", Root, P(PotU[i] + 0.025, TableY + SoilY, LineZ - 0.03), Quaternion.Euler(0, 70 * i + 20, 0));
                if (bush != null) bush.localScale = Vector3.one * RosesScale;
                pools[i] = ChoreParts.Part("Water", Root, P(PotU[i], TableY + SoilY + 0.002, LineZ), Quaternion.identity);
                var r = soil[i] != null ? soil[i].GetComponentInChildren<Renderer>() : null;
                if (r != null) { soilMats[i] = r.material; drySoil = Colour(soilMats[i]); }
            }
            Lever(0);
            SetBucket(false, Vector3.zero, 0, BailDownDeg, 0);
            Streams(false, 0, false, 0);
            for (int i = 0; i < PotU.Length; i++) Soil(i, 0, 0);
        }

        void HideOld() { foreach (var g in old) if (g != null && g.activeSelf) g.SetActive(false); }

        /// <summary>The room's baked pump, pail and roses at this bench (build_room.py potting_bench: potbench_N_...).</summary>
        void HideBaked()
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                string n = r.gameObject.name;
                if (!n.StartsWith("potbench_")) continue;
                if (!(n.EndsWith("_cast_iron") || n.EndsWith("_zinc") || n.EndsWith("_dead_rose") || n.EndsWith("_dead_stem"))) continue;
                if (Vector3.Distance(r.bounds.center, Root.position) > 2) continue;
                r.gameObject.SetActive(false);
                baked.Add(r.gameObject);
            }
            if (baked.Count == 0) Debug.Log("Potting bench: no baked pump, pail or roses near the station");
        }

        /// <summary>A material's colour, whichever shader it has (glTFast's baseColorFactor, URP's _BaseColor).</summary>
        static void Tint(Material m, Color c)
        {
            if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else m.color = c;
        }

        static Color Colour(Material m)
        {
            if (m.HasProperty("baseColorFactor")) return m.GetColor("baseColorFactor");
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            return m.color;
        }

        static void Show(Transform t, bool shown) { if (t != null && t.gameObject.activeSelf != shown) t.gameObject.SetActive(shown); }

        /// <summary>A point on the bench (three's axes), in the world.</summary>
        public Vector3 At(double x, double y, double z) { return Root.TransformPoint(P(x, y, z)); }
        /// <summary>The bench's right (along it), up, and toward whoever stands at it, in the world.</summary>
        public Vector3 Right { get { return Root.right; } }
        public Vector3 Up { get { return Root.up; } }
        public Vector3 Toward { get { return -Root.forward; } }

        // ---------------------------------------------------------------- the pump

        float leverDeg;

        /// <summary>The lever worked down so far (0 up, 1 down); the short end lifts the plunger rod.</summary>
        public void Lever(double down)
        {
            leverDeg = Mathf.Clamp01((float)down) * LeverDownDeg;
            if (pivot != null) pivot.localRotation = Quaternion.AngleAxis(leverDeg, Vector3.forward);
            if (plunger != null)
            {
                plunger.position = Stub;
                plunger.rotation = Root.rotation;
            }
        }

        /// <summary>The lever's arm (outward, from the pivot) and its short end, in the pivot's axes.</summary>
        static Vector3 ArmDir { get { return new Vector3(-Mathf.Cos(LeverUpDeg * Mathf.Deg2Rad), Mathf.Sin(LeverUpDeg * Mathf.Deg2Rad), 0); } }
        Vector3 Stub { get { return pivot.TransformPoint(-ArmDir * StubM); } }
        /// <summary>The middle of the lever's grip (the world), where the fist goes.</summary>
        public Vector3 LeverGrip { get { return pivot.TransformPoint(ArmDir * LeverGripM); } }
        /// <summary>The fist on the lever: the grip's bar along the arm, the index toward the pivot, the palm on top.</summary>
        public Quaternion LeverTurn { get { return Fist(-pivot.TransformDirection(ArmDir)); } }
        /// <summary>A fist's frame on a bar (BodyPose.Handle, build_thing_grips.py): the bar along its y, the fingers wrapping
        /// round from the far side, the forearm coming from whoever stands at the bench.</summary>
        public Quaternion Fist(Vector3 bar)
        {
            var away = Vector3.ProjectOnPlane(Root.forward, bar);
            if (away.sqrMagnitude < 1e-6) away = Root.up;
            return Quaternion.LookRotation(away.normalized, bar.normalized);
        }
        /// <summary>The spout's lip (the world): water falls from here.</summary>
        public Vector3 SpoutLip { get { return At(PumpX + SpoutX, TableY + SpoutY, LineZ); } }
        /// <summary>Where the bucket stands under the spout (its foot's middle, the bench's axes).</summary>
        public static Vector3 RestFoot { get { return P(PumpX + SpoutX, TableY, LineZ); } }

        // ---------------------------------------------------------------- the bucket

        Vector3 earsLocal;
        float tipDeg, waterIn;
        bool bucketShown;

        /// <summary>The bucket's turn (the bench's own axes) tipped so far to the right: its right rim goes down.</summary>
        static Quaternion Tip(float deg) { return Quaternion.AngleAxis(-deg, Vector3.forward); }

        /// <summary>
        /// The bucket shown (or in a bag): its ears' middle (the world), tipped so far (degrees, to the right), its bail turned
        /// so far from upright (BailDownDeg: lying toward you), the water in it (0 to 1).
        /// </summary>
        public void SetBucket(bool shown, Vector3 ears, float tip, float bailDeg, double full)
        {
            bucketShown = shown;
            Show(bucket, shown);
            tipDeg = tip;
            waterIn = Mathf.Clamp01((float)full);
            if (!shown || bucket == null) { Show(water, false); return; }
            earsLocal = Root.InverseTransformPoint(ears);
            var turn = Tip(tip);
            bucket.localRotation = turn;
            bucket.localPosition = earsLocal - turn * new Vector3(0, EarY, 0);
            if (bail != null) bail.localRotation = Quaternion.Euler(bailDeg, 0, 0);
            // The water lies level whatever the bucket's lean: a disc through its axis, longer across the lean.
            bool wet = waterIn > 0.005f && water != null;
            Show(water, wet);
            if (!wet) return;
            float h = FloorIn + waterIn * (WaterTopIn - FloorIn), r = Mathf.Lerp(WaterR0, WaterR1, (h - FloorIn) / (WaterTopIn - FloorIn));
            water.localPosition = earsLocal + turn * new Vector3(0, h - EarY, 0);
            water.localRotation = Quaternion.identity;
            float stretch = 1 / Mathf.Max(0.35f, Mathf.Cos(tip * Mathf.Deg2Rad));
            water.localScale = new Vector3(r * stretch, 1, r);
        }

        /// <summary>The ears' middle (the world) of the bucket standing at a foot (the bench's axes).</summary>
        public Vector3 EarsOver(Vector3 footLocal) { return Root.TransformPoint(footLocal + new Vector3(0, EarY, 0)); }
        /// <summary>Carried with its lip over u (the bench's x) and tipped so far: where its ears are (the world).</summary>
        public Vector3 CarriedEars(double u, float tip)
        {
            var lip = Tip(tip) * new Vector3(RimR, PailH - EarY, 0);
            // It sinks late in the tip, so its foot's edge stays clear of the rim below it.
            float t = Mathf.Clamp01(tip / TipDeg);
            return Root.TransformPoint(new Vector3((float)u - lip.x, TableY + Mathf.Lerp(CarryEarsY, PourEarsY, t * t), -LineZ));
        }
        /// <summary>The bail's roll as the bucket is now (the world): where the fist holds it.</summary>
        public Vector3 BailRoll(float bailDeg) { return Root.TransformPoint(earsLocal + Tip(tipDeg) * (Quaternion.Euler(bailDeg, 0, 0) * new Vector3(0, BailH, 0))); }
        /// <summary>The fist on the bail's roll (the roll along the bucket's right).</summary>
        public Quaternion BailTurn { get { return Fist(Root.TransformDirection(Tip(tipDeg) * Vector3.right)); } }
        /// <summary>The fist round the bail with the arm hanging at your side: the roll along the way you face, the palm in.</summary>
        public Quaternion HangTurn { get { return Quaternion.LookRotation(-Root.up, Root.forward); } }
        /// <summary>The ears hanging from a fist at a roll (the world): straight down, upright.</summary>
        public Vector3 EarsUnder(Vector3 roll) { return roll - Root.up * BailH; }
        /// <summary>The lip on the bucket's right rim (the world).</summary>
        public Vector3 Lip { get { return Root.TransformPoint(earsLocal + Tip(tipDeg) * new Vector3(RimR, PailH - EarY, 0)); } }

        /// <summary>The fist's place on the bail's roll of a bucket whose ears are here (the world), tipped and its bail turned so far.</summary>
        public Vector3 RollAt(Vector3 ears, float tip, float bailDeg) { return ears + Root.TransformDirection(Tip(tip) * (Quaternion.Euler(bailDeg, 0, 0) * new Vector3(0, BailH, 0))); }
        public Quaternion RollTurn(float tip) { return Fist(Root.TransformDirection(Tip(tip) * Vector3.right)); }

        /// <summary>Where the hand and the bucket are at a moment of the work.</summary>
        public struct Moment
        {
            public Vector3 Hand, Ears;
            public Quaternion Turn;
            public bool Bucket;
            public float Tip, BailDeg;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        static float Part(float t, float from, float to) { return Mathf.Clamp01((t - from) / (to - from)); }

        /// <summary>
        /// The hand and the bucket at a step of WaterRosesLogic and how far through it (bag: from or to your side, place, lift;
        /// the bucket's place along the bench u and its tip), from and back to the hand hanging at your side at bagAt (the world). Every step
        /// starts where the one before it ends, so the hand never jumps.
        /// </summary>
        public Moment Pose(Haunted.Sim.WaterRosesLogic.Step step, double bag, double place, double lift, double u, double tilt, Vector3 bagAt, Vector3 restAt)
        {
            var m = new Moment { Turn = RollTurn(0), BailDeg = 0 };
            var restEars = EarsOver(RestFoot);
            var clearEars = EarsOver(P(ClearX, TableY, LineZ));
            var above = clearEars + Root.up * 0.07f;
            var downRoll = RollAt(restEars, 0, BailDownDeg);
            float tip = (float)tilt * TipDeg;
            switch (step)
            {
                case Haunted.Sim.WaterRosesLogic.Step.FromBag:
                {
                    // Swung up from your side by its bail, over the bench, the fist turning the roll across it.
                    float b = Ease((float)bag);
                    m.Bucket = true;
                    m.Hand = Vector3.Lerp(bagAt, above + Root.up * BailH, b);
                    m.Ears = m.Hand - Root.up * BailH;
                    m.Turn = Quaternion.Slerp(HangTurn, RollTurn(0), b);
                    return m;
                }
                case Haunted.Sim.WaterRosesLogic.Step.Place:
                case Haunted.Sim.WaterRosesLogic.Step.Back:
                {
                    float p = (float)place;
                    m.Bucket = true;
                    bool back = step == Haunted.Sim.WaterRosesLogic.Step.Back;
                    // Back: first righted and carried to where it was lifted, then let down as it was put down from the bag.
                    if (back && p < 0.4f)
                    {
                        float t = Ease(p / 0.4f);
                        m.Tip = tip * (1 - t);
                        m.Ears = CarriedEars(u, m.Tip);
                        m.Hand = RollAt(m.Ears, m.Tip, 0);
                        m.Turn = RollTurn(m.Tip);
                        return m;
                    }
                    float q = back ? Mathf.Lerp(0, 1, (p - 0.4f) / 0.6f) : p;
                    var from = back ? CarriedEars(PourStartU, 0) : above;
                    if (q < 0.35f) m.Ears = Vector3.Lerp(from, clearEars, Ease(q / 0.35f));
                    else if (q < 0.7f) m.Ears = Vector3.Lerp(clearEars, restEars, Ease(Part(q, 0.35f, 0.7f)));
                    else m.Ears = restEars;
                    m.BailDeg = q < 0.7f ? 0 : Mathf.Lerp(0, BailDownDeg, Ease(Part(q, 0.7f, 0.85f)));
                    m.Hand = RollAt(m.Ears, 0, m.BailDeg);
                    if (q >= 0.85f)
                    {
                        float t = Ease(Part(q, 0.85f, 1));
                        m.Hand = Vector3.Lerp(downRoll, LeverGrip, t);
                        m.Turn = Quaternion.Slerp(RollTurn(0), LeverTurn, t);
                    }
                    return m;
                }
                case Haunted.Sim.WaterRosesLogic.Step.Pump:
                    m.Bucket = true;
                    m.Ears = restEars;
                    m.BailDeg = BailDownDeg;
                    m.Hand = LeverGrip;
                    m.Turn = LeverTurn;
                    return m;
                case Haunted.Sim.WaterRosesLogic.Step.Lift:
                {
                    float l = (float)lift;
                    m.Bucket = true;
                    m.Ears = restEars;
                    m.BailDeg = BailDownDeg;
                    if (l < 0.2f)
                    {
                        float t = Ease(l / 0.2f);
                        m.Hand = Vector3.Lerp(LeverGrip, downRoll, t);
                        m.Turn = Quaternion.Slerp(LeverTurn, RollTurn(0), t);
                        return m;
                    }
                    m.BailDeg = Mathf.Lerp(BailDownDeg, 0, Ease(Part(l, 0.2f, 0.35f)));
                    if (l >= 0.35f && l < 0.6f) m.Ears = Vector3.Lerp(restEars, clearEars, Ease(Part(l, 0.35f, 0.6f)));
                    else if (l >= 0.6f) m.Ears = Vector3.Lerp(clearEars, CarriedEars(PourStartU, 0), Ease(Part(l, 0.6f, 1)));
                    m.Hand = RollAt(m.Ears, 0, m.BailDeg);
                    return m;
                }
                case Haunted.Sim.WaterRosesLogic.Step.Pour:
                    m.Bucket = true;
                    m.Tip = tip;
                    m.Ears = CarriedEars(u, tip);
                    m.Hand = RollAt(m.Ears, tip, 0);
                    m.Turn = RollTurn(tip);
                    return m;
                case Haunted.Sim.WaterRosesLogic.Step.ToBag:
                {
                    // Righted and brought back down to your side.
                    float b = Ease((float)bag);
                    m.Bucket = true;
                    var start = RollAt(CarriedEars(u, tip), tip, 0);
                    m.Hand = Vector3.Lerp(start, bagAt, b);
                    m.Tip = tip * (1 - Ease(Mathf.Min(1, (float)bag * 2)));
                    m.Ears = m.Hand - Root.TransformDirection(Tip(m.Tip) * new Vector3(0, BailH, 0));
                    m.Turn = Quaternion.Slerp(RollTurn(m.Tip), HangTurn, b);
                    return m;
                }
                default:
                    m.Hand = restAt;
                    return m;
            }
        }

        // ---------------------------------------------------------------- water falling, the soil

        /// <summary>Water gushing from the spout into the bucket (so thick, 0 to 1), and over the bucket's lip down to what
        /// is under it (a pot's soil, else the bench).</summary>
        public void Streams(bool gush, float gushThick, bool pour, float pourThick)
        {
            if (spoutStream != null)
            {
                Show(spoutStream, gush && bucketShown);
                if (gush && bucketShown)
                {
                    var from = SpoutLip;
                    float surface = Root.TransformPoint(earsLocal + new Vector3(0, FloorIn + waterIn * (WaterTopIn - FloorIn) - EarY, 0)).y;
                    Fall(spoutStream, from, Mathf.Max(0.02f, from.y - surface), gushThick);
                }
            }
            if (pourStream != null)
            {
                Show(pourStream, pour && bucketShown);
                if (pour && bucketShown)
                {
                    var from = Lip;
                    var local = Root.InverseTransformPoint(from);
                    float floor = TableY;
                    for (int i = 0; i < PotU.Length; i++)
                        if (Mathf.Abs(local.x - (float)PotU[i]) < 0.09f) floor = TableY + SoilY;
                    Fall(pourStream, from, Mathf.Max(0.02f, local.y - floor), pourThick);
                }
            }
        }

        void Fall(Transform s, Vector3 from, float long_, float thick)
        {
            s.position = from;
            s.rotation = Root.rotation;
            float w = Mathf.Lerp(0.5f, 1.6f, Mathf.Clamp01(thick));
            s.localScale = new Vector3(w, long_, w);
        }

        /// <summary>A pot's soil soaked so far (0 to 1 of what it needs) and the water standing on it (0 to 1 of what it holds).</summary>
        public void Soil(int i, double soaked, double pool)
        {
            if (soilMats[i] != null) { var wet = drySoil * WetShade; wet.a = drySoil.a; Tint(soilMats[i], Color.Lerp(drySoil, wet, Mathf.Clamp01((float)soaked))); }
            float p = Mathf.Clamp01((float)pool);
            Show(pools[i], p > 0.02f);
            if (pools[i] != null) pools[i].localScale = new Vector3(0.088f * Mathf.Sqrt(p), 1, 0.088f * Mathf.Sqrt(p));
        }

        /// <summary>Where along the bench whoever works it stands (its x): a little left of the pump while the bucket is at it
        /// (the hand on the lever out past its end), a little right of the bucket's lip while pouring, so the left arm comes
        /// in from the side and the pot under the lip stays in sight; between, as the bucket is carried.</summary>
        public const float StandLeftOfPumpM = 0.16f, StandRightOfLipM = 0.12f;
        public static double StandAlong(Haunted.Sim.WaterRosesLogic.Step step, double lift, double u)
        {
            double atPump = PumpX + 0.2 - StandLeftOfPumpM, atLip = u + StandRightOfLipM;
            switch (step)
            {
                case Haunted.Sim.WaterRosesLogic.Step.Pour: case Haunted.Sim.WaterRosesLogic.Step.ToBag: case Haunted.Sim.WaterRosesLogic.Step.Done: return atLip;
                case Haunted.Sim.WaterRosesLogic.Step.Lift: return atPump + (atLip - atPump) * Mathf.SmoothStep(0, 1, (float)lift);
                default: return atPump;
            }
        }

        /// <summary>The bucket's middle (the world) while it is shown, else the pump's: what the torch lights as it is moved.</summary>
        public Vector3 BucketMiddle { get { return bucketShown ? Root.TransformPoint(earsLocal + Tip(tipDeg) * new Vector3(0, PailH / 2 - EarY, 0)) : PumpMiddle; } }

        /// <summary>The middle of the pots (the world), and pot i's soil, for the eyes.</summary>
        public Vector3 Pot(int i) { return At(PotU[i], TableY + SoilY, LineZ); }
        public Vector3 Middle { get { return At(0.05, TableY + 0.15, LineZ); } }
        public Vector3 PumpMiddle { get { return At(PumpX + 0.1, TableY + 0.3, LineZ); } }

        /// <summary>Nobody at it: the bucket is in its bag, the lever up, the soil as soaked as it was left.</summary>
        public void Rest(Haunted.Sim.WaterRosesLogic kept)
        {
            HideOld();
            Lever(0);
            SetBucket(false, Vector3.zero, 0, BailDownDeg, 0);
            Streams(false, 0, false, 0);
            double need = Haunted.Sim.WaterRosesLogic.N("soakNeed");
            for (int i = 0; i < PotU.Length; i++) Soil(i, kept != null ? kept.Soak[i] / need : 0, 0);
        }
    }
}

using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new switchboard's live parts (GDD 26.18), on the room's baked cabinet (build_room.py switchboard_cabinet):
    /// eight numbered brass jacks with their lamps in two rows on the black board, four cord plugs standing in brass
    /// holes in the desk, each with its sign before it, the cords that hang from them, and the operator's notes in a
    /// clip on the board's left. The models are build_switchboard_parts.py's (each looks out along its own +z). Here
    /// everything is in the station's axes: +z into the board, +x to your right as you face it; a point on the board's
    /// face is Face(u, v, out).
    /// </summary>
    public class PlugBoard
    {
        /// <summary>The board's middle and face (three's axes, as Stations.cs BOARD_*), the desk's top and how far out its front is.</summary>
        public const float BoardY = 1.3f, FrontZ = -0.025f, DeskY = 0.8f, DeskOut = 0.29f;
        /// <summary>The plug holes stand this far out of the board, in the desk; the notes' middle on the board's left.</summary>
        public const float HoleOut = 0.15f, NotesU = -0.385f, NotesV = 0.1f;
        /// <summary>The plug: from its tip to its handle's middle (the grip's origin) and to its back, where the cord leaves
        /// it; its sleeve goes this deep into a jack.</summary>
        public const float HandleM = 0.0711f, BackM = 0.118f, SeatM = 0.027f;
        /// <summary>A plug in the hand is carried with its tip this far out of the board; a jack's ferrule stands out this far.</summary>
        public const float CarryOut = 0.035f, JackOut = 0.0045f;
        /// <summary>Standing in the desk, a plug's tip is this high above it (its handle rests on the hole's ferrule).</summary>
        public const float RestUp = 0.098f;
        /// <summary>The notes' card is pinched this far left of its middle (build_thing_grips.py notes).</summary>
        public const float PinchLeftM = 0.0355f;
        static readonly int[] Colors = { 0xb03a2e, 0x2e7d4f, 0x2f5fa8, 0xc9a23a };
        static readonly string[] ColorNames = { "red", "green", "blue", "yellow" };
        /// <summary>The picture light over the board: its wall plate on the board's face this high, its bulb this far out and
        /// up from there (build_switchboard_parts.py HOOD_OUT, HOOD_UP).</summary>
        const float LampV = 0.39f, BulbOut = 0.125f, BulbUp = 0.02f;
        /// <summary>Its light: warm, wide and soft, enough to read the notes and find the jacks by.</summary>
        const float LampIntensity = 0.85f, LampRangeM = 1.3f, LampAngleDeg = 125, LampInnerDeg = 70;

        public readonly Transform Root;
        public readonly List<GameObject> Plugs = new List<GameObject>();
        public readonly Transform Notes;
        readonly FacePoint[] jacks, holes;
        readonly List<Material> lampGlass = new List<Material>();
        readonly List<Cord> cords = new List<Cord>();
        readonly Material card, bulb;
        readonly Light lamp;
        /// <summary>Where each plug was when it began to fall back, and how it lay.</summary>
        readonly Vector3[] fellFrom;
        readonly Quaternion[] fellTurn;
        readonly bool[] falling;
        readonly List<Burst> sparks = new List<Burst>();

        public PlugBoard(Transform station)
        {
            Root = Group(station, "Plug board");
            int cables = (int)PlugBoardLogic.N("cables"), count = (int)PlugBoardLogic.N("jacks");
            jacks = PlugBoardLogic.Jacks(count);
            holes = PlugBoardLogic.Holes(cables);
            fellFrom = new Vector3[cables];
            fellTurn = new Quaternion[cables];
            falling = new bool[cables];
            var source = Resources.Load<GameObject>("Things/switchboard_parts");
            if (source == null) Debug.LogWarning("No switchboard parts model");
            // The parts look out along their +z; the board's out is the station's -z.
            var outTurn = Quaternion.Euler(0, 180, 0);
            for (int j = 0; j < count; j++)
            {
                var at = jacks[j];
                Part(source, "Jack", Root, Face(at.U, at.V, 0), outTurn);
                var lamp = Part(source, "Lamp", Root, Face(at.U, at.V + 0.048, 0), outTurn);
                // Its glass is lit by the game: dark amber, glowing when the line is through.
                var glass = Mat(Hex(0x3a2a14), Look.Glow);
                lampGlass.Add(glass);
                foreach (var r in lamp != null ? lamp.GetComponentsInChildren<Renderer>() : new Renderer[0])
                {
                    var mats = r.sharedMaterials;
                    for (int k = 0; k < mats.Length; k++) if (mats[k] != null && mats[k].name.StartsWith("lamp")) mats[k] = glass;
                    r.sharedMaterials = mats;
                }
                Part(source, "Plate", Root, Face(at.U, at.V - 0.038, 0), outTurn);
                // The number on white enamel, painted so it is seen only where light falls on it.
                var face = Shape(Root, Plane(0.037, 0.023), Vector3.one, PlateMat(j + 1), at.U, BoardY + at.V - 0.038, FrontZ + 0.0012);
                face.name = "Enamel " + (j + 1);
            }
            for (int i = 0; i < cables; i++)
            {
                Part(source, "Hole", Root, HoleTop(i), Quaternion.LookRotation(Vector3.up, Vector3.forward));
                // The cable's colour and sign on an enamel disc before its hole, as the notes name it.
                var sign = Shape(Root, Disc(0.016, 24), Vector3.one, SignMat(i), holes[i].U, DeskY + 0.0008, FrontZ + HoleOut + 0.045);
                sign.transform.localRotation = Quaternion.Euler(90, 0, 0);
                sign.name = "Sign " + i;
                var plug = Part(source, "Plug", Root, HoleTop(i), Quaternion.identity);
                if (plug == null) { plug = new GameObject("Plug").transform; plug.SetParent(Root, false); }
                plug.name = "Plug " + i;
                var c = Hex(Colors[i % Colors.Length]);
                foreach (var r in plug.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int k = 0; k < mats.Length; k++)
                        if (mats[k] != null && mats[k].name.StartsWith("handle"))
                        {
                            var m = new Material(mats[k]);
                            if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                            if (m.HasProperty("_Color")) m.color = c;
                            mats[k] = m;
                        }
                    r.sharedMaterials = mats;
                }
                // What the crosshair takes hold of: the handle, a little fatter than it is.
                var grab = new GameObject("plug:" + i);
                grab.transform.SetParent(plug, false);
                grab.transform.localPosition = new Vector3(0, 0, -HandleM);
                grab.AddComponent<BoxCollider>().size = new Vector3(0.045f, 0.045f, 0.1f);
                grab.AddComponent<HandPart>().Name = "plug:" + i;
                Plugs.Add(grab);
                cords.Add(new Cord(Root, Color.Lerp(c, Hex(0x18120c), 0.55f)));
            }
            // The notes: a clip on the board, and the card in it while it is up.
            Part(source, "Clip", Root, Face(NotesU, NotesV + 0.058, 0), outTurn);
            Notes = new GameObject("Notes").transform;
            Notes.SetParent(Root, false);
            card = Mat(Color.white, Look.Lit);
            card.mainTexture = CardTexture(null);
            Swap(Part(source, "Notes", Notes, Vector3.zero, outTurn), "notes", card);
            Notes.gameObject.SetActive(false);
            // The picture light over the board, and its bulb's light (on while someone works the board).
            bulb = Mat(Hex(0x3a3020), Look.Glow);
            Swap(Part(source, "Light", Root, Face(0, LampV, 0), outTurn), "lamp_bulb", bulb);
            var lightAt = new GameObject("Board light").transform;
            lightAt.SetParent(Root, false);
            lightAt.localPosition = Face(0, LampV + BulbUp, BulbOut);
            lightAt.localRotation = Quaternion.LookRotation(Face(0, -0.12, 0) - lightAt.localPosition);
            lamp = lightAt.gameObject.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = Hex(0xffc48a);
            lamp.intensity = LampIntensity;
            lamp.range = LampRangeM;
            lamp.spotAngle = LampAngleDeg;
            lamp.innerSpotAngle = LampInnerDeg;
            lamp.shadows = LightShadows.Soft;
            Rest(null);
        }

        /// <summary>A part's materials of this name (from the model) replaced by the game's.</summary>
        static void Swap(Transform part, string name, Material with)
        {
            if (part == null) return;
            foreach (var r in part.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++) if (mats[k] != null && mats[k].name.StartsWith(name)) mats[k] = with;
                r.sharedMaterials = mats;
            }
        }

        /// <summary>The picture light on (someone works the board) or off.</summary>
        public void SetLamp(bool on)
        {
            if (lamp.enabled == on) return;
            lamp.enabled = on;
            var c = on ? Hex(0xffe2b0) : Hex(0x3a3020);
            if (bulb.HasProperty("_EmissionColor")) bulb.SetColor("_EmissionColor", on ? Hex(0xffc27a) * 2.2f : Color.black);
            if (bulb.HasProperty("_BaseColor")) bulb.SetColor("_BaseColor", c);
            bulb.color = c;
        }

        /// <summary>The operator's notes where they were left (the errand's item): the same card, its face toward -z, the
        /// night's numbers not yet written in (they are the board's, read once the card is clipped to it).</summary>
        public static void LooseNotes(Transform parent)
        {
            var source = Resources.Load<GameObject>("Things/switchboard_parts");
            if (source == null) { Debug.LogWarning("No switchboard parts model"); return; }
            if (looseCard == null) { looseCard = Mat(Color.white, Look.Lit); looseCard.mainTexture = CardTexture(null); }
            Swap(Part(source, "Notes", parent, Vector3.zero, Quaternion.Euler(0, 180, 0)), "notes", looseCard);
        }
        static Material looseCard;

        static Material SignMat(int cable)
        {
            var m = Mat(Color.white, Look.Lit);
            m.mainTexture = Stations.SignTexture(cable);
            return m;
        }

        // ---------- Writing, painted into the card's and the plates' pictures (lit as the paper is) ----------

        /// <summary>Picture pixels per metre on the card and the plates.</summary>
        const float PxPerM = 4000;
        const float CardW = 0.095f, CardH = 0.13f;
        static readonly Dictionary<int, TextPainter> pens = new Dictionary<int, TextPainter>();
        static TextPainter Pen(float sizeM)
        {
            int px = Mathf.RoundToInt(sizeM * PxPerM);
            if (!pens.TryGetValue(px, out var pen)) pens[px] = pen = new TextPainter(px, "Night lines " + string.Join(" ", ColorNames) + " to 0123456789");
            return pen;
        }

        /// <summary>The operator's notes: an old buff card with its title, a ruled line under it, and for each cable its sign,
        /// its colour and, in red ink, the number it goes to (want null: not yet written in).</summary>
        static Texture2D CardTexture(int[] want)
        {
            int w = Mathf.RoundToInt(CardW * PxPerM), h = Mathf.RoundToInt(CardH * PxPerM);
            var px = new Color32[w * h];
            var paper = new Color32(0xe0, 0xd3, 0xb4, 0xff);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // A little grain and a faint yellowing toward the edges.
                    uint n = (uint)(x * 73856093 ^ y * 19349663) % 1000;
                    float edge = Mathf.Max(Mathf.Abs(x - w / 2f) / (w / 2f), Mathf.Abs(y - h / 2f) / (h / 2f));
                    float k = 1 - n / 1000f * 0.035f - Mathf.Max(0, edge - 0.8f) * 0.25f;
                    px[y * w + x] = new Color32((byte)(paper.r * k), (byte)(paper.g * k), (byte)(paper.b * k * 0.98f), 0xff);
                }
            Color32 ink = new Color32(0x24, 0x1a, 0x12, 0xff), faint = new Color32(0x9a, 0x86, 0x66, 0xff), red = new Color32(0x7a, 0x16, 0x0c, 0xff);
            float X(double m) { return (float)((m + CardW / 2) * PxPerM); }
            float Y(double m) { return (float)((CardH / 2 - m) * PxPerM); }
            Pen(0.0085f).Write(px, w, h, "Night lines", X(0), Y(0.047), ink, w - 40);
            Rule(px, w, h, X(-0.036), X(0.036), Y(0.038), 2, ink);
            for (int i = 0; i < ColorNames.Length; i++)
            {
                double y = 0.022 - i * 0.022;
                Sign(px, w, h, Stations.SignTexture(i), X(-0.03), Y(y), 0.013f * PxPerM);
                Pen(0.0062f).Write(px, w, h, ColorNames[i], X(-0.004), Y(y), ink, 0.026f * PxPerM);
                Rule(px, w, h, X(-0.04), X(0.042), Y(y - 0.0105), 1, faint);
                if (want != null && i < want.Length) Pen(0.011f).Write(px, w, h, "to " + (want[i] + 1), X(0.029), Y(y), red, 0.03f * PxPerM);
            }
            return TextPainter.Picture(px, w, h);
        }

        /// <summary>A plate's white enamel with its number.</summary>
        static Material PlateMat(int number)
        {
            if (plateMats.TryGetValue(number, out var m)) return m;
            int w = Mathf.RoundToInt(0.037f * PxPerM), h = Mathf.RoundToInt(0.023f * PxPerM);
            var px = new Color32[w * h];
            var enamel = new Color32(0xcf, 0xc5, 0xae, 0xff);
            for (int i = 0; i < px.Length; i++) px[i] = enamel;
            Pen(0.016f).Write(px, w, h, number.ToString(), w / 2f, h / 2f, new Color32(0x15, 0x10, 0x0c, 0xff), w - 10);
            m = Mat(Color.white, Look.Lit);
            m.mainTexture = TextPainter.Picture(px, w, h);
            return plateMats[number] = m;
        }
        static readonly Dictionary<int, Material> plateMats = new Dictionary<int, Material>();

        /// <summary>A line across the picture at canvas y (down), from x0 to x1, this many pixels thick.</summary>
        static void Rule(Color32[] px, int w, int h, float x0, float x1, float y, int thick, Color32 ink)
        {
            for (int t = 0; t < thick; t++)
            {
                int row = h - 1 - Mathf.RoundToInt(y) - t;
                if (row < 0 || row >= h) continue;
                for (int x = Mathf.Max(0, Mathf.RoundToInt(x0)); x < Mathf.Min(w, Mathf.RoundToInt(x1)); x++) px[row * w + x] = ink;
            }
        }

        /// <summary>A cable's sign (Stations.SignTexture), this many pixels square, centred on (cx, cy) (canvas, y down).</summary>
        static void Sign(Color32[] px, int w, int h, Texture2D sign, float cx, float cy, float size)
        {
            for (int y = 0; y < Mathf.CeilToInt(size); y++)
                for (int x = 0; x < Mathf.CeilToInt(size); x++)
                {
                    int ix = Mathf.RoundToInt(cx - size / 2) + x, iy = Mathf.RoundToInt(cy - size / 2) + y;
                    if (ix < 0 || ix >= w || iy < 0 || iy >= h) continue;
                    px[(h - 1 - iy) * w + ix] = sign.GetPixelBilinear((x + 0.5f) / size, 1 - (y + 0.5f) / size);
                }
        }

        /// <summary>A copy of one of the model's parts, laid at a place in the station.</summary>
        static Transform Part(GameObject source, string name, Transform parent, Vector3 at, Quaternion turn)
        {
            if (source == null) return null;
            var part = source.transform.Find(name);
            if (part == null) { Debug.LogWarning("No switchboard part " + name); return null; }
            var made = Object.Instantiate(part.gameObject, parent, false).transform;
            made.name = name;
            made.localPosition = at;
            made.localRotation = turn;
            made.localScale = Vector3.one;
            return made;
        }

        /// <summary>A point on the board's face, `out` toward you (the station's axes).</summary>
        public static Vector3 Face(double u, double v, double outM) { return P(u, BoardY + v, FrontZ + outM); }
        /// <summary>How far out of the board's face a point in the station's axes is.</summary>
        static float Out(Vector3 p) { return -p.z - FrontZ; }
        public Vector3 HoleTop(int i) { return P(holes[i].U, DeskY, FrontZ + HoleOut); }

        /// <summary>The night's lines on the notes: cable i to jack want[i] (numbered from 1).</summary>
        public void SetLines(int[] want)
        {
            var old = card.mainTexture;
            card.mainTexture = CardTexture(want);
            if (old != null) Object.Destroy(old);
        }

        /// <summary>The notes: shown at their pinch (the world) turned so (+z into what they face), or in the bag.</summary>
        public void SetNotes(bool shown, Vector3 pinch, Quaternion turn)
        {
            Notes.gameObject.SetActive(shown);
            if (!shown) return;
            Notes.position = pinch + turn * new Vector3(PinchLeftM, 0, 0);
            Notes.rotation = turn;
        }

        /// <summary>The notes' pinch when they are in their clip (the world), and the board's turn there.</summary>
        public Vector3 NotesPinch { get { return Root.TransformPoint(Face(NotesU - PinchLeftM, NotesV, 0.003)); } }
        public Quaternion BoardTurn { get { return Root.rotation; } }
        /// <summary>The board's middle, low between the jacks and the desk (the world): what you look at as you work.</summary>
        public Vector3 Middle { get { return Root.TransformPoint(Face(-0.03, -0.08, 0)); } }
        public Vector3 JackAt(int jack) { return Root.TransformPoint(Face(jacks[jack].U, jacks[jack].V, 0)); }

        /// <summary>A plug's tip when it stands in its hole (the station's axes): tip up.</summary>
        Vector3 RestTip(int i) { return HoleTop(i) + Vector3.up * RestUp; }
        static readonly Quaternion Upright = Quaternion.LookRotation(Vector3.up, -Vector3.forward);

        /// <summary>A plug's tip in a jack this far in (0 at its mouth, 1 home), the station's axes.</summary>
        public Vector3 JackTip(int jack, float push) { return Face(jacks[jack].U, jacks[jack].V, JackOut + 0.004 - (SeatM + 0.004) * push); }

        /// <summary>A plug in the hand on its way: up out of the desk (lift 0 to 1) to the board's face at `at`; or at a jack.</summary>
        public void Carried(int i, FacePoint at, float lift, int atJack, float push, out Vector3 tip, out Quaternion turn)
        {
            if (atJack >= 0) { tip = JackTip(atJack, push); turn = Quaternion.identity; return; }
            // First the fingers tip it over toward the board in its hole, its foot still in the ferrule (a hand cannot
            // take an upright plug from below); then it comes up out of the desk and over to the board.
            var tilted = Tilted(TipOverDeg);
            if (lift < TipOverShare)
            {
                turn = Tilted(TipOverDeg * Ease(lift / TipOverShare));
                tip = HoleTop(i) + turn * (Vector3.forward * RestUp);
                return;
            }
            float e = Ease((lift - TipOverShare) / (1 - TipOverShare));
            var from = HoleTop(i) + tilted * (Vector3.forward * RestUp);
            var to = Face(at.U, at.V, CarryOut);
            tip = Vector3.Lerp(from, to, e) + Vector3.up * 0.06f * Mathf.Sin(Mathf.PI * e);
            turn = Quaternion.Slerp(tilted, Quaternion.identity, e);
        }

        /// <summary>A plug tipped this far from upright toward the board (90: pointing into it), the station's axes.</summary>
        public static Quaternion Tilted(float deg) { return Quaternion.Slerp(Upright, Quaternion.identity, deg / 90); }
        /// <summary>How far the fingers tip a plug over in its hole before taking it up, and in what share of the lift.</summary>
        public const float TipOverDeg = 45, TipOverShare = 0.3f;

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        /// <summary>Where a plug is now (the station's axes): in the hand (held), home in its jack, falling back, or in its hole.
        /// out: how far a plug being pulled from its jack has come (0 to 1).</summary>
        public void Pose(int i, bool home, int jack, double back, Vector3? heldTip, Quaternion heldTurn, float pulledOut, float dt)
        {
            var plug = Plugs[i].transform.parent;
            Vector3 tip;
            Quaternion turn;
            if (heldTip.HasValue) { tip = heldTip.Value; turn = heldTurn; falling[i] = false; }
            else if (home) { tip = JackTip(jack, 1) - Vector3.forward * (SeatM + 0.03f) * Ease(pulledOut); turn = Quaternion.identity; falling[i] = false; }
            else if (back > 0)
            {
                if (!falling[i]) { falling[i] = true; fellFrom[i] = plug.localPosition; fellTurn[i] = plug.localRotation; }
                // The cord's weight hauls it down: slow to start, fast at the end, turning upright as it drops into its hole.
                float t = 1 - Mathf.Clamp01((float)(back / PlugBoardLogic.N("dropSec"))), e = t * t;
                var rest = RestTip(i);
                var mid = new Vector3(Mathf.Lerp(fellFrom[i].x, rest.x, 0.6f), Mathf.Max(rest.y + 0.12f, fellFrom[i].y - 0.15f), Mathf.Lerp(fellFrom[i].z, rest.z, 0.5f));
                tip = Vector3.Lerp(Vector3.Lerp(fellFrom[i], mid, e), Vector3.Lerp(mid, rest, e), e);
                turn = Quaternion.Slerp(fellTurn[i], Upright, Mathf.Clamp01(t * 1.5f));
            }
            else { tip = RestTip(i); turn = Upright; falling[i] = false; }
            plug.localPosition = tip;
            plug.localRotation = turn;
            // The cord: out of the desk to the plug's back, hidden while the plug stands in its hole.
            bool resting = !heldTip.HasValue && !home && back <= 0;
            cords[i].Update(Root, HoleTop(i), tip + turn * (Vector3.back * BackM), turn * Vector3.back, !resting, dt);
        }

        /// <summary>A plug's handle middle (the grip's origin) and turn, in the world.</summary>
        public Vector3 Grip(int i) { var p = Plugs[i].transform.parent; return p.position + p.rotation * (Vector3.back * HandleM); }
        public Quaternion PlugTurn(int i) { return Plugs[i].transform.parent.rotation; }
        /// <summary>Where a plug's grip will be: at a tip and turn in the station's axes (the world).</summary>
        public Vector3 GripAt(Vector3 tip, Quaternion turn) { return Root.TransformPoint(tip + turn * (Vector3.back * HandleM)); }
        public Quaternion World(Quaternion turn) { return Root.rotation * turn; }

        /// <summary>The lamps: lit where a line is through; bright (0 to 1) while the calls go through.</summary>
        public void Lamps(bool[] lit, float bright)
        {
            for (int j = 0; j < lampGlass.Count; j++)
            {
                bool on = j < lit.Length && lit[j];
                var m = lampGlass[j];
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", on ? Hex(0xff9a30) * (0.7f + 1.5f * bright) : Color.black);
                var c = on ? Hex(0xffd27a) : Hex(0x3a2a14);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                m.color = c;
            }
        }

        /// <summary>Which jacks have a line through.</summary>
        public bool[] Lit(bool[] home, int[] want)
        {
            var lit = new bool[jacks.Length];
            for (int i = 0; i < home.Length; i++) if (home[i]) lit[want[i]] = true;
            return lit;
        }

        /// <summary>All as it stands: each plug home or in the desk, the lamps, the notes away.</summary>
        public void Rest(bool[] home, int[] want)
        {
            for (int i = 0; i < Plugs.Count; i++) Pose(i, home != null && home[i], want != null ? want[i] : 0, 0, null, Quaternion.identity, 0, 0);
            Lamps(home != null && want != null ? Lit(home, want) : new bool[jacks.Length], 0);
            Notes.gameObject.SetActive(false);
            SetLamp(false);
        }
        public void Rest(PlugBoardLogic kept) { Rest(kept != null ? kept.Home : null, kept != null ? kept.Want : null); }

        /// <summary>A spark where a plug touched the wrong jack: a few bright specks and, but in Photosensitive mode, a flash.</summary>
        public void Spark(int jack, bool gentle)
        {
            var at = Root.TransformPoint(Face(jacks[jack].U, jacks[jack].V, 0.01));
            sparks.Add(new Burst(at, Root.TransformDirection(Vector3.back), gentle));
        }

        public void Tick(float dt)
        {
            for (int k = sparks.Count - 1; k >= 0; k--) if (!sparks[k].Update(dt)) sparks.RemoveAt(k);
        }

        /// <summary>A brief spray of glowing specks and a blue-white flash, gone in a third of a second.</summary>
        class Burst
        {
            readonly List<Transform> specks = new List<Transform>();
            readonly List<Vector3> speed = new List<Vector3>();
            readonly Light light;
            readonly GameObject root;
            float age;
            /// <summary>How long the specks fly; the light's brightest, fading over its first part; and how far out from the
            /// board it sits (right on it, the jack's face takes so much light it blooms over the whole view).</summary>
            const float LifeSec = 0.35f, LightPeak = 0.12f, LightSec = 0.12f, LightOutM = 0.08f;
            static readonly Vector3 Size = new Vector3(0.0015f, 0.0015f, 0.006f);

            public Burst(Vector3 at, Vector3 outward, bool gentle)
            {
                root = new GameObject("Spark");
                root.transform.position = at;
                var mat = Mat(Hex(0xfff0c0), Look.Unlit);
                for (int i = 0; i < (gentle ? 4 : 12); i++)
                {
                    var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(s.GetComponent<Collider>());
                    s.GetComponent<Renderer>().sharedMaterial = mat;
                    s.transform.SetParent(root.transform, false);
                    s.transform.localScale = Size;
                    specks.Add(s.transform);
                    speed.Add((outward + Random.insideUnitSphere * 0.9f).normalized * Random.Range(0.6f, 1.8f));
                }
                if (gentle) return;
                var glow = new GameObject("Spark light");
                glow.transform.SetParent(root.transform, false);
                glow.transform.position = at + outward.normalized * LightOutM;
                light = glow.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = Hex(0xbfd6ff);
                // A blue-white wink on the board and the hand, not a flash that whites out the view.
                light.range = 0.6f;
                light.intensity = LightPeak;
            }

            public bool Update(float dt)
            {
                age += dt;
                if (age >= LifeSec) { Object.Destroy(root); return false; }
                for (int i = 0; i < specks.Count; i++)
                {
                    speed[i] += Vector3.down * 9.8f * dt;
                    specks[i].position += speed[i] * dt;
                    if (speed[i].sqrMagnitude > 1e-6f) specks[i].rotation = Quaternion.LookRotation(speed[i]);
                    specks[i].localScale = Size * (1 - age / LifeSec);
                }
                if (light != null) light.intensity = LightPeak * Mathf.Max(0, 1 - age / LightSec);
                return true;
            }
        }

        /// <summary>
        /// A cord: a cloth-covered flex hanging from its hole in the desk to the plug's back, paid out as far as the plug
        /// is from its hole and a little more, so it sags and swings. Points held at their distance (Verlet), kept above
        /// the desk and out of the board, drawn as a tube.
        /// </summary>
        class Cord
        {
            const int Points = 18, Sides = 6;
            const float Radius = 0.0034f, SlackM = 0.07f, Damping = 0.985f;
            readonly Vector3[] now = new Vector3[Points], was = new Vector3[Points];
            readonly Mesh mesh;
            readonly GameObject go;
            readonly Vector3[] verts = new Vector3[Points * Sides];
            bool shown;

            public Cord(Transform root, Color color)
            {
                go = new GameObject("Cord");
                go.transform.SetParent(root, false);
                mesh = new Mesh { name = "Cord" };
                mesh.MarkDynamic();
                var tris = new List<int>();
                for (int p = 0; p < Points - 1; p++)
                    for (int s = 0; s < Sides; s++)
                    {
                        int a = p * Sides + s, b = p * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
                        tris.AddRange(new[] { a, b, c, b, d, c });
                    }
                mesh.vertices = verts;
                mesh.triangles = tris.ToArray();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = Mat(color, Look.Lit);
                go.SetActive(false);
            }

            /// <summary>From the hole's mouth to the plug's back, leaving the plug along `away` (the station's axes).</summary>
            public void Update(Transform root, Vector3 hole, Vector3 end, Vector3 away, bool show, float dt)
            {
                go.SetActive(show);
                if (!show) { shown = false; return; }
                var start = hole + Vector3.down * 0.03f;
                float length = Vector3.Distance(hole, end) * 1.05f + SlackM + 0.03f;
                float seg = length / (Points - 1);
                if (!shown)
                {
                    // Laid along the way at first, then let fall.
                    for (int p = 0; p < Points; p++) now[p] = was[p] = Vector3.Lerp(start, end, p / (float)(Points - 1));
                    shown = true;
                }
                float step = Mathf.Min(dt, 1 / 30f);
                var g = root.InverseTransformDirection(Vector3.down) * 9.8f * step * step;
                for (int p = 2; p < Points - 2; p++)
                {
                    var v = (now[p] - was[p]) * Damping;
                    was[p] = now[p];
                    now[p] += v + g;
                }
                for (int k = 0; k < 14; k++)
                {
                    now[0] = start;
                    now[1] = hole;
                    now[Points - 1] = end;
                    now[Points - 2] = end + away * Mathf.Min(seg, 0.02f);
                    for (int p = 1; p < Points - 2; p++)
                    {
                        var d = now[p + 1] - now[p];
                        float m = d.magnitude;
                        if (m < 1e-6f) continue;
                        var fix = d * (1 - seg / m) * 0.5f;
                        if (p > 1) now[p] += fix;
                        if (p + 1 < Points - 2) now[p + 1] -= fix;
                    }
                    for (int p = 2; p < Points - 2; p++)
                    {
                        // Above the desk's top where it is over the desk; never into the board.
                        var q = now[p];
                        float o = Out(q);
                        if (o < 0.006f) q.z = -(FrontZ + 0.006f);
                        if (o > 0 && o < DeskOut + 0.01f && q.y < DeskY + Radius) q.y = DeskY + Radius;
                        now[p] = q;
                    }
                }
                for (int p = 0; p < Points; p++)
                {
                    var along = (now[Mathf.Min(Points - 1, p + 1)] - now[Mathf.Max(0, p - 1)]).normalized;
                    if (along == Vector3.zero) along = Vector3.up;
                    var side = Vector3.Cross(along, Mathf.Abs(along.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                    var up = Vector3.Cross(side, along);
                    for (int s = 0; s < Sides; s++)
                    {
                        float a = s * Mathf.PI * 2 / Sides;
                        verts[p * Sides + s] = now[p] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * Radius;
                    }
                }
                mesh.vertices = verts;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
        }
    }
}

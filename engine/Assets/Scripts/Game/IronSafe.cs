using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The small iron safe (E4, GDD 26.18): standing on the floor against Guest Room 1's wall, its door hung on the left as
    /// you face it, the numbered dial with its wing above the lever handle, the bolts the handle draws. The models are
    /// build_batch2_parts.py's (Safe, SafeDoor, SafeBolts, SafeDial, SafeWing, SafeHandle; the parts' own axes are the
    /// script's: +z out of the safe's front, +x your left as you face it). Your own SafeTask and a friend's look
    /// (Game.ShowSafeLook) both draw through this. The station's root has its Unity +z toward the wall. Also the code's
    /// cards, painted at run time (Card).
    /// </summary>
    public class IronSafe
    {
        /// <summary>The wall's face this far ahead of the station's point (the safe's back stands on it).</summary>
        public const float WallZ = 0.35f;
        // The safe's measures (build_batch2_parts.py): the door's hinge line, the dial and the handle on the door.
        const float OpenW = 0.36f, OpenY0 = 0.09f, SafeD = 0.4f, DoorH = 0.386f, DoorW = 0.366f;
        static readonly Vector3 HingeOnSafe = new Vector3(OpenW / 2, OpenY0 - 0.003f, SafeD);
        static readonly Vector3 DialOnDoor = new Vector3(-DoorW / 2, DoorH * 0.64f, 0.017f), HandleOnDoor = new Vector3(-DoorW / 2, DoorH * 0.27f, 0);
        const float WingZ = 0.0205f;
        /// <summary>The fist round the handle's bar, on the handle (its axes).</summary>
        static readonly Vector3 FistOnHandle = new Vector3(-0.085f, 0, 0.032f);
        /// <summary>The handle turns this far down at its full turn; the bolts draw in this far; the door opens this far.</summary>
        const float HandleDownDeg = 72, BoltsDrawM = 0.035f, DoorOpenDeg = 105;
        /// <summary>A gate's give: the dial springs back this far, and settles.</summary>
        const float GiveDeg = 1.6f;

        public readonly Transform Root, Body, Door, Dial, Wing, Handle, Bolts;
        public readonly GameObject DialGrab, HandleGrab;

        public IronSafe(SafeModel m)
        {
            Root = m.Root;
            Body = ChoreParts.Part("Safe", Root, P(0, 0, -WallZ), Quaternion.Euler(0, 180, 0));
            if (Body == null) { Body = Group(Root, "Safe", 0, 0, -WallZ); Body.localRotation = Quaternion.Euler(0, 180, 0); }
            Door = new GameObject("Door").transform;
            Door.SetParent(Body, false);
            Door.localPosition = HingeOnSafe;
            ChoreParts.Part("SafeDoor", Door, Vector3.zero, Quaternion.identity);
            Bolts = ChoreParts.Part("SafeBolts", Door, Vector3.zero, Quaternion.identity) ?? new GameObject("Bolts").transform;
            if (Bolts.parent != Door) Bolts.SetParent(Door, false);
            Dial = ChoreParts.Part("SafeDial", Door, DialOnDoor, Quaternion.identity) ?? new GameObject("Dial").transform;
            if (Dial.parent != Door) { Dial.SetParent(Door, false); Dial.localPosition = DialOnDoor; }
            Wing = ChoreParts.Part("SafeWing", Dial, new Vector3(0, 0, WingZ), Quaternion.identity) ?? new GameObject("Wing").transform;
            if (Wing.parent != Dial) { Wing.SetParent(Dial, false); Wing.localPosition = new Vector3(0, 0, WingZ); }
            Handle = ChoreParts.Part("SafeHandle", Door, HandleOnDoor, Quaternion.identity) ?? new GameObject("Handle").transform;
            if (Handle.parent != Door) { Handle.SetParent(Door, false); Handle.localPosition = HandleOnDoor; }
            // What a hand takes hold of: the dial by its wing (the whole dial's face), the handle along its bar.
            DialGrab = Grab("dial", Door, DialOnDoor + new Vector3(0, 0, 0.015f), new Vector3(0.12f, 0.12f, 0.05f));
            HandleGrab = Grab("handle", Handle, new Vector3(-0.08f, 0, 0.03f), new Vector3(0.2f, 0.06f, 0.07f));
            m.Parts.Add(DialGrab);
            m.Parts.Add(HandleGrab);
        }

        static GameObject Grab(string name, Transform parent, Vector3 at, Vector3 size)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.AddComponent<BoxCollider>().size = size;
            g.AddComponent<HandPart>().Name = name;
            return g;
        }

        /// <summary>The dial turned (degrees, right positive), giving at a gate (0 to 1); the handle down (0 to 1, the bolts
        /// drawn with it once it passes the jam); the door open (0 to 1).</summary>
        public void Set(double dial, double give, double handle, double door, bool drawn)
        {
            // Turning right is clockwise as you see it: about the part's +z (out of the door), which faces you.
            Dial.localRotation = Quaternion.Euler(0, 0, (float)(dial - give * GiveDeg));
            Handle.localRotation = Quaternion.Euler(0, 0, (float)(handle * HandleDownDeg));
            Bolts.localPosition = new Vector3(drawn ? (float)(handle * BoltsDrawM) : 0, 0, 0);
            Door.localRotation = Quaternion.Euler(0, (float)(door * DoorOpenDeg), 0);
            bool shut = door <= 0.001;
            if (DialGrab.activeSelf != shut) DialGrab.SetActive(shut);
        }

        /// <summary>Into the safe (the world): the station's +z.</summary>
        public Vector3 Into { get { return Root.forward; } }
        /// <summary>The wing's middle, where finger and thumb pinch it (the world).</summary>
        public Vector3 WingAt { get { return Wing.position; } }
        /// <summary>The dial's face's middle (the world).</summary>
        public Vector3 DialAt { get { return Dial.position; } }
        /// <summary>The fist round the handle's bar (the world).</summary>
        public Vector3 FistAt { get { return Handle.TransformPoint(FistOnHandle); } }
        /// <summary>The safe's front, a little above its middle: what you look at kneeling to it.</summary>
        public Vector3 Front { get { return Body.TransformPoint(new Vector3(0, 0.26f, SafeD)); } }
        /// <summary>Between the dial and the handle, on the door's face.</summary>
        public Vector3 Between { get { return Door.TransformPoint(new Vector3(-DoorW / 2, DoorH * 0.45f, 0)); } }
        /// <summary>A spot in the station's axes (three's: +x right, +y up, +z toward you) in the world.</summary>
        public Vector3 At(float right, float up, float toward) { return Root.TransformPoint(P(right, up, toward)); }

        /// <summary>The pinch on the wing (the windingKey grip: its plate across y, its shaft along z into the dial) with the
        /// wing turned this far clockwise as you see it, from lying level.</summary>
        public Quaternion WingTurn(float deg) { return Root.rotation * Quaternion.AngleAxis(-deg, Vector3.forward); }
        /// <summary>The fist round the handle's bar as it is now: the knuckles toward the safe, the bar through the fist.</summary>
        public Quaternion HandleFist
        {
            get
            {
                var bar = Handle.TransformDirection(Vector3.left);
                var away = Vector3.ProjectOnPlane(Root.forward, bar);
                if (away.sqrMagnitude < 1e-6f) away = -Root.up;
                return Quaternion.LookRotation(away.normalized, bar.normalized);
            }
        }

        // ---------- The code's cards (GDD 26.18): an old hotel card, its wheel and its number ----------

        const float PxPerM = 4000, CardW = 0.11f, CardH = 0.075f;
        static readonly string[] Ordinals = { "first", "second", "third", "fourth", "fifth" };
        static TextPainter big, small;

        /// <summary>A card lying where it was left, its face up, its writing's foot toward you (its parent's -z).</summary>
        public static Transform Card(Transform parent, int wheel, int wheels, int number)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(quad.GetComponent<Collider>());
            quad.name = "Safe card";
            quad.transform.SetParent(parent, false);
            quad.transform.localRotation = Quaternion.Euler(90, 0, 0);
            quad.transform.localScale = new Vector3(CardW, CardH, 1);
            var m = Mat(Color.white, Look.Lit);
            m.mainTexture = CardTexture(wheel, wheels, number);
            quad.GetComponent<Renderer>().material = m;
            return quad.transform;
        }

        /// <summary>The card's face: the hotel's name, "the safe: the second number of three", and the number large.</summary>
        static Texture2D CardTexture(int wheel, int wheels, int number)
        {
            int w = Mathf.RoundToInt(CardW * PxPerM), h = Mathf.RoundToInt(CardH * PxPerM);
            var px = new Color32[w * h];
            var paper = new Color32(0xe6, 0xdc, 0xc2, 0xff);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    uint n = (uint)(x * 73856093 ^ y * 19349663) % 1000;
                    float edge = Mathf.Max(Mathf.Abs(x - w / 2f) / (w / 2f), Mathf.Abs(y - h / 2f) / (h / 2f));
                    float k = 1 - n / 1000f * 0.035f - Mathf.Max(0, edge - 0.8f) * 0.3f;
                    px[y * w + x] = new Color32((byte)(paper.r * k), (byte)(paper.g * k), (byte)(paper.b * k * 0.97f), 0xff);
                }
            Color32 ink = new Color32(0x22, 0x18, 0x12, 0xff), red = new Color32(0x7a, 0x16, 0x0c, 0xff), faint = new Color32(0x8a, 0x76, 0x58, 0xff);
            if (small == null) small = new TextPainter(Mathf.RoundToInt(0.0072f * PxPerM), "MARROW HOTEL The safe: the first second third fourth fifth number of one two three four five");
            if (big == null) big = new TextPainter(Mathf.RoundToInt(0.03f * PxPerM), "0123456789");
            float X(float m) { return (m + CardW / 2) * PxPerM; }
            float Y(float m) { return (CardH / 2 - m) * PxPerM; }
            string[] counts = { "one", "two", "three", "four", "five" };
            small.Write(px, w, h, "MARROW HOTEL", X(0), Y(0.028f), faint, w - 60);
            for (int x = (int)X(-0.04f); x < (int)X(0.04f); x++) for (int t = 0; t < 2; t++) px[Mathf.RoundToInt(Y(0.021f) + t) * w + x] = faint;
            small.Write(px, w, h, "The safe: the " + Ordinals[Mathf.Clamp(wheel, 0, 4)] + " number of " + counts[Mathf.Clamp(wheels - 1, 0, 4)], X(0), Y(0.011f), ink, w - 40);
            big.Write(px, w, h, number.ToString(), X(0), Y(-0.014f), red, w - 60);
            return TextPainter.Picture(px, w, h);
        }
    }
}

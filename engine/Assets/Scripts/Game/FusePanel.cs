using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The lighting panel (E1, GDD 26.18): its four porcelain fuses in their clips (one burnt out tonight), the spare laid
    /// in the tin tray, the main switch's lever, the pilot lamp that comes up with the power, the arc when live metal parts,
    /// and the hand's way through all of it. The models are build_batch2_parts.py's. Your own FusePanelTask and a friend's
    /// look (Game.ShowFuseLook) both draw through this. The station's axes are three's (Shapes.P): its +z (Unity -z)
    /// toward whoever works it; the panel's own (the part's) +z is out of it toward them, its +x their left.
    /// </summary>
    public class FusePanel
    {
        /// <summary>The panel's middle this high (chest high: a hand reaching up to eye height would draw its forearm flattened), its back this far behind the station's point (on the wall's face).</summary>
        public const float PanelY = 1.25f, WallZ = 0.35f;
        /// <summary>build_batch2_parts.py: the fuses' middles, the bases' floors, the knob's handle middle on a fuse, how far a
        /// fuse comes out of its clips; the tray; the lever's pivot, its length and how far down it swings; the pilot lamp.</summary>
        const float FuseY = 0.17f, FloorZ = 0.041f, KnobMid = 0.075f, DrawM = 0.075f;
        const float TrayY = 0.035f, TrayZ0 = 0.037f;
        const float PivotY = -0.25f, PivotZ = 0.067f, LeverLong = 0.15f, LeverDownDeg = 140;
        static readonly Vector3 LampOn = new Vector3(-0.19f, -0.12f, 0.041f);
        /// <summary>The fuse k (0 at the left as you face it): its middle across the panel.</summary>
        public static float FuseX(int k) { return 0.135f - 0.09f * k; }
        /// <summary>The pilot lamp's light at full power; an arc's flash.</summary>
        const float LampLight = 0.12f, LampRange = 0.9f, ArcLight = 0.35f, ArcRange = 1.6f;
        /// <summary>The spare lying in the tray on its side, its knob out toward you (the panel's axes), rolled so a hand takes it
        /// with the forearm from below.</summary>
        static readonly Vector3 TrayAt = new Vector3(0.02f, TrayY + 0.027f, TrayZ0 + 0.022f);
        static readonly Quaternion TrayTurn = Quaternion.Euler(0, 0, -90);

        public readonly Transform Root, Panel;
        readonly Transform[] fuses;
        readonly Transform spare, lever, clips, arcAt;
        readonly GameObject[] fuseGrabs;
        readonly GameObject trayGrab;
        readonly Renderer lamp;
        readonly Light lampLight, arcLight;
        readonly FusesModel model;
        readonly int count;
        int blown = -1;

        public FusePanel(FusesModel m)
        {
            model = m;
            Root = m.Root;
            count = (int)FusePanelLogic.N("fuses");
            Panel = ChoreParts.Part("FusePanel", Root, P(0, PanelY, -WallZ), Quaternion.Euler(0, 180, 0));
            if (Panel == null) { Panel = Group(Root, "Panel", 0, PanelY, -WallZ); Panel.localRotation = Quaternion.Euler(0, 180, 0); }
            fuses = new Transform[count];
            fuseGrabs = new GameObject[count];
            lever = ChoreParts.Part("FuseLever", Panel, new Vector3(0, PivotY, PivotZ), Quaternion.identity) ?? new GameObject("Lever").transform;
            if (lever.parent != Panel) { lever.SetParent(Panel, false); lever.localPosition = new Vector3(0, PivotY, PivotZ); }
            var leverGrab = Grab("lever", lever, new Vector3(0, LeverLong - 0.01f, 0), new Vector3(0.17f, 0.06f, 0.06f));
            // The empty clips (wanted once the burnt fuse is out), where its knob was; and the spare lying in the tray.
            var clipsGrab = Grab("clips", Panel, Vector3.zero, new Vector3(0.075f, 0.16f, 0.12f));
            clips = clipsGrab.transform;
            trayGrab = Grab("clips", Panel, TrayAt + new Vector3(-0.02f, 0.005f, 0.02f), new Vector3(0.2f, 0.07f, 0.12f));
            m.Parts.Add(leverGrab);
            m.Parts.Add(clipsGrab);
            m.Parts.Add(trayGrab);
            spare = ChoreParts.Part("Fuse", Panel, TrayAt, TrayTurn) ?? new GameObject("Spare").transform;
            var glass = ChoreParts.Part("PilotLamp", Panel, LampOn, Quaternion.identity);
            if (glass != null)
            {
                lamp = glass.GetComponentInChildren<Renderer>();
                if (lamp != null) lamp.material = Mat(Hex(0x5a1c0c), Look.Glow);
            }
            lampLight = NewLight("Pilot light", Panel, LampOn + new Vector3(0, 0, 0.08f), Hex(0xff8a40), LampRange);
            arcAt = new GameObject("Arc").transform;
            arcAt.SetParent(Panel, false);
            arcLight = NewLight("Arc light", arcAt, Vector3.zero, Hex(0xc8d8ff), ArcRange);
            Show(spare, false);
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

        static Light NewLight(string name, Transform parent, Vector3 at, Color c, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.shadows = LightShadows.None;
            l.intensity = 0;
            l.enabled = false;
            return l;
        }

        static void Show(Transform t, bool on) { if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

        /// <summary>Tonight's burnt fuse: its place gets the scorched one.</summary>
        public void SetBlown(int b)
        {
            if (b == blown) return;
            blown = b;
            for (int k = 0; k < count; k++)
            {
                if (fuses[k] != null) { model.Parts.Remove(fuseGrabs[k]); Object.Destroy(fuses[k].gameObject); }
                fuses[k] = ChoreParts.Part(k == b ? "FuseBurnt" : "Fuse", Panel, Slot(k, 0), Quaternion.identity) ?? new GameObject("Fuse " + k).transform;
                if (fuses[k].parent != Panel) fuses[k].SetParent(Panel, false);
                fuseGrabs[k] = Grab("fuse:" + k, fuses[k], new Vector3(0, 0, 0.05f), new Vector3(0.065f, 0.13f, 0.11f));
                model.Parts.Add(fuseGrabs[k]);
            }
            clips.localPosition = Slot(b, 0) + new Vector3(0, 0, 0.05f);
        }

        public int Blown { get { return blown; } }

        /// <summary>A fuse's back in its clips, drawn out so far (the panel's axes).</summary>
        static Vector3 Slot(int k, double drawn) { return new Vector3(FuseX(k), FuseY, FloorZ + (float)drawn * DrawM); }

        /// <summary>The middle of a fuse's knob in its clips, drawn so far (the world), and the plug grip's frame on it: the
        /// knob's handle along its z, which points into the panel (BodyPose.Plug, build_thing_grips.py).</summary>
        public Vector3 Knob(int k, double drawn) { return Panel.TransformPoint(Slot(k, drawn) + new Vector3(0, 0, KnobMid)); }
        public Quaternion KnobTurn { get { return Panel.rotation * Quaternion.Euler(0, 180, 0); } }
        public Vector3 TrayKnob { get { return Panel.TransformPoint(TrayAt + TrayTurn * new Vector3(0, 0, KnobMid)); } }
        Quaternion TrayKnobTurn { get { return Panel.rotation * TrayTurn * Quaternion.Euler(0, 180, 0); } }
        /// <summary>The lever's bar's middle with the lever so far up (1 live), and a fist's frame on it (BodyPose.Handle).</summary>
        public Vector3 Bar(double up) { return Panel.TransformPoint(new Vector3(0, PivotY, PivotZ) + LeverTurn(up) * new Vector3(0, LeverLong, 0)); }
        static Quaternion LeverTurn(double up) { return Quaternion.Euler((float)(1 - up) * LeverDownDeg, 0, 0); }
        public Quaternion BarFist(double up)
        {
            // The bar runs across the panel; the fingers wrap round from its far side, the forearm comes from below and you.
            var bar = Panel.TransformDirection(Vector3.left);
            var away = Vector3.ProjectOnPlane(Panel.TransformDirection(LeverTurn(up) * Vector3.back) + Vector3.down * 0.4f, bar);
            return Quaternion.LookRotation(away.normalized, bar);
        }
        /// <summary>The middle of the panel, of the fuses' row and of the tray (the world), for the eyes and the torch; out of it.</summary>
        public Vector3 Middle { get { return Panel.TransformPoint(new Vector3(0, 0.02f, 0.05f)); } }
        public Vector3 Row { get { return Panel.TransformPoint(new Vector3(0, FuseY, 0.08f)); } }
        public Vector3 Tray { get { return Panel.TransformPoint(TrayAt); } }
        public Vector3 Out { get { return Panel.TransformDirection(Vector3.forward); } }
        public Vector3 SlotAt(int k) { return Panel.TransformPoint(Slot(k, 0.5)); }

        /// <summary>Where the hand is and what it holds.</summary>
        public struct Moment
        {
            public Vector3 Hand;
            public Quaternion Turn;
            /// <summary>The hand is at work; it holds the lever's bar (the fist grip) rather than a fuse (the plug grip).</summary>
            public bool Busy, OnLever;
            /// <summary>The fuse in the hand (-1 none; the fuses' count: the spare).</summary>
            public int InHand;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        /// <summary>The hand as the rules have it. look and lookTurn: before the eyes, where a fuse is turned in the light;
        /// rest and bagAt: where the hand rests, and the bag at the hip.</summary>
        public Moment Pose(FusePanelLogic.Step step, double leverUp, bool onLever, int at, double drawn, double stow, double inspect, double bag, double back, double take, double push, double power, Vector3 look, Quaternion lookTurn, Vector3 restAt, Quaternion restTurn, Vector3 bagAt)
        {
            var m = new Moment { Hand = restAt, Turn = restTurn, InHand = -1 };
            int b = blown < 0 ? 0 : blown;
            switch (step)
            {
                case FusePanelLogic.Step.Stow:
                {
                    // From the bag up to the tray, laid in it, the hand back.
                    float t = (float)stow;
                    if (t < 0.7f) { float e = Ease(t / 0.7f); m.Hand = Vector3.Lerp(bagAt, TrayKnob + Out * 0.02f * (1 - e), e); m.Turn = Quaternion.Slerp(restTurn, TrayKnobTurn, e); m.InHand = count; }
                    else { float e = Ease((t - 0.7f) / 0.3f); m.Hand = Vector3.Lerp(TrayKnob, restAt, e); m.Turn = Quaternion.Slerp(TrayKnobTurn, restTurn, e); }
                    m.Busy = true;
                    break;
                }
                case FusePanelLogic.Step.Inspect:
                {
                    // Out to before the eyes, turned in the light this way and that.
                    float t = (float)inspect, e = Ease(t / 0.35f);
                    var twist = Quaternion.AngleAxis(Mathf.Sin(Mathf.Clamp01((t - 0.3f) / 0.7f) * Mathf.PI * 2) * 55, Vector3.up);
                    m.Hand = Vector3.Lerp(Knob(at, 1), look, e);
                    m.Turn = Quaternion.Slerp(KnobTurn, twist * lookTurn, e);
                    m.InHand = at;
                    m.Busy = true;
                    break;
                }
                case FusePanelLogic.Step.ToBag:
                {
                    float t = (float)bag;
                    if (t < 0.7f) { float e = Ease(t / 0.7f); m.Hand = Vector3.Lerp(look, bagAt, e); m.Turn = Quaternion.Slerp(lookTurn, restTurn, e); m.InHand = at; }
                    else { float e = Ease((t - 0.7f) / 0.3f); m.Hand = Vector3.Lerp(bagAt, restAt, e); }
                    m.Busy = true;
                    break;
                }
                case FusePanelLogic.Step.Back:
                {
                    // Back to its clips, and pushed home.
                    float t = (float)back;
                    if (t < 0.5f) { float e = Ease(t / 0.5f); m.Hand = Vector3.Lerp(look, Knob(at, 1), e); m.Turn = Quaternion.Slerp(lookTurn, KnobTurn, e); }
                    else { m.Hand = Knob(at, 1 - Ease((t - 0.5f) / 0.5f)); m.Turn = KnobTurn; }
                    m.InHand = at;
                    m.Busy = true;
                    break;
                }
                case FusePanelLogic.Step.Take:
                {
                    // To the tray, the spare taken up, and over to the empty clips.
                    float t = (float)take;
                    if (t < 0.45f) { float e = Ease(t / 0.45f); m.Hand = Vector3.Lerp(restAt, TrayKnob, e); m.Turn = Quaternion.Slerp(restTurn, TrayKnobTurn, e); }
                    else { float e = Ease((t - 0.45f) / 0.55f); m.Hand = Vector3.Lerp(TrayKnob, Knob(b, 1), e); m.Turn = Quaternion.Slerp(TrayKnobTurn, KnobTurn, e); m.InHand = count; }
                    m.Busy = true;
                    break;
                }
                case FusePanelLogic.Step.Fit:
                    m.Hand = Knob(b, 1 - push);
                    m.Turn = KnobTurn;
                    m.InHand = count;
                    m.Busy = true;
                    break;
                case FusePanelLogic.Step.Power:
                case FusePanelLogic.Step.Done:
                {
                    // The hand that put the lever up comes away from it.
                    float e = Ease((float)(power / 0.35));
                    m.Hand = Vector3.Lerp(Bar(1), restAt, e);
                    m.Turn = Quaternion.Slerp(BarFist(1), restTurn, e);
                    m.Busy = m.OnLever = e < 0.5f;
                    break;
                }
                default:
                    if (onLever) { m.Hand = Bar(leverUp); m.Turn = BarFist(leverUp); m.Busy = m.OnLever = true; }
                    else if (at >= 0 && drawn > 0) { m.Hand = Knob(at, drawn); m.Turn = KnobTurn; m.InHand = at; m.Busy = true; }
                    break;
            }
            return m;
        }

        /// <summary>The panel as it is: the lever, each fuse home, drawn, in the hand (at m's hand) or gone; the spare in the
        /// tray, in the hand or home; the pilot lamp (power 0 to 1) and an arc's flash (0 to 1, else none) at a fuse's clips.</summary>
        public void Set(double leverUp, double[] drawn, bool[] gone, bool seated, bool inTray, Moment m, double power, double arc, int arcSlot)
        {
            lever.localRotation = LeverTurn(leverUp);
            for (int k = 0; k < count; k++)
            {
                var f = fuses[k];
                if (f == null) continue;
                bool held = m.InHand == k;
                bool shown = held || !(gone != null && gone[k]) && !(k == blown && seated);
                Show(f, shown);
                if (!shown) continue;
                if (held) Hold(f, m);
                else { f.localRotation = Quaternion.identity; f.localPosition = Slot(k, drawn != null ? drawn[k] : 0); }
                // A fuse in the hand is not wanted; one in its clips is.
                if (fuseGrabs[k] != null && fuseGrabs[k].activeSelf == held) fuseGrabs[k].SetActive(!held);
            }
            bool spareHeld = m.InHand == count;
            Show(spare, spareHeld || inTray || seated);
            if (spareHeld) Hold(spare, m);
            else if (seated) { spare.localRotation = Quaternion.identity; spare.localPosition = Slot(blown < 0 ? 0 : blown, 0); }
            else if (inTray) { spare.localRotation = TrayTurn; spare.localPosition = TrayAt; }
            if (trayGrab.activeSelf != (inTray && !spareHeld)) trayGrab.SetActive(inTray && !spareHeld);
            // The empty clips are there to take hold of only once the burnt fuse is out (else they would be over it).
            bool empty = blown >= 0 && gone != null && gone[blown] && !seated;
            if (clips.gameObject.activeSelf != empty) clips.gameObject.SetActive(empty);
            float p = Mathf.Clamp01((float)power);
            if (lamp != null) SetGlow(lamp.gameObject, Hex(0xff7a30) * (p * 0.7f));
            lampLight.enabled = p > 0;
            lampLight.intensity = LampLight * p * (0.92f + 0.08f * Mathf.Sin(Time.time * 50));
            bool arcing = arc >= 0 && arc < 1;
            arcLight.enabled = arcing;
            if (arcing)
            {
                // Out from the board, as a light right on it blooms the whole view.
                arcAt.localPosition = Slot(Mathf.Clamp(arcSlot, 0, count - 1), 0.4) + new Vector3(0, 0, 0.1f);
                float fade = 1 - (float)arc;
                arcLight.intensity = ArcLight * fade * fade * (Options.Photosensitive ? 0.2f : 1) * (0.6f + 0.4f * Mathf.PerlinNoise(Time.time * 40, 0));
            }
        }

        /// <summary>A fuse in the hand: the grip's frame is its knob's, pointing into the panel; the fuse's own +z the other way.</summary>
        static void Hold(Transform f, Moment m)
        {
            f.rotation = m.Turn * Quaternion.Euler(0, 180, 0);
            f.position = m.Hand - f.rotation * new Vector3(0, 0, KnobMid);
        }

        /// <summary>Done: the new fuse home, the lever up, the pilot lamp burning.</summary>
        public void Lit() { Set(1, new double[count], new bool[count], true, false, new Moment { InHand = -1 }, 1, -1, 0); }

        /// <summary>Nobody at it: as it was left (kept), or as the night began.</summary>
        public void Rest(FusePanelLogic kept, int b)
        {
            SetBlown(b);
            var none = new Moment { InHand = -1 };
            if (kept == null) { Set(1, new double[count], new bool[count], false, false, none, 0, -1, 0); return; }
            Set(kept.Lever, kept.Drawn, kept.Gone, kept.Seated, kept.InTray, none, kept.Done ? 1 : 0, -1, 0);
        }
    }
}

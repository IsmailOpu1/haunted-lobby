using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// Hold the trunk shut (T13, GDD 26.18): kneeling at the old trunk, your left hand takes the twist of nails from your
    /// bag and lays it on the lid, then pinches a nail from it and sets it in each mark along the lid's front edge. It
    /// goes back to the bag for the hammer. Hold the button and your weight goes onto the lid (your view sinks a little
    /// with it); move the mouse up to raise the hammer and bring it down with a quick move down. A scratch inside warns of
    /// each heave; struck as the lid jumps, the nail bends and the claw pulls it. All home, a last thump and quiet, and the
    /// hammer goes back to the bag. The rules are NailTrunkLogic's; this draws the hand, the hammer and the nails and
    /// makes the sounds. One hand, two ways of holding (a nail's pinch, the hammer's fist), changed at the bag.
    /// </summary>
    public class NailTrunkTask : HandsTask
    {
        /// <summary>Your eyes as you kneel (the station's axes, three's): a little right of the middle, this far out from the
        /// lid's front and this high off the floor; leaning on the lid they sink and come in so far.</summary>
        const float EyeRightM = 0.07f, EyeOutM = 0.44f, EyeUpM = 1.0f, LeanDownM = 0.07f, LeanInM = 0.05f;
        /// <summary>The bag, and where the hand waits before it starts, from your eyes (right, up, forward).</summary>
        static readonly Vector3 BagAt = new Vector3(-0.16f, -0.62f, 0.22f), RestAt = new Vector3(-0.15f, -0.4f, 0.3f);
        /// <summary>The forearm's way from each grip, in the grip's frame (build_thing_grips.py prints it; Blender x, z, -y).</summary>
        static readonly Vector3 HandleArm = new Vector3(-0.2f, -0.11f, -0.97f).normalized, NailArm = new Vector3(-0.1f, 0.37f, -0.92f).normalized;
        /// <summary>From your body (the station's axes: left, up, toward you): the forearm comes half its grip's way, half this.</summary>
        static readonly Vector3 BodyArm = new Vector3(-0.25f, 0.35f, -0.9f).normalized;
        const float ArmM = 0.3f, ForearmLong = 1f;
        /// <summary>The hand eases toward where it goes (per second); a nail is carried this high over its mark before it is set.</summary>
        const float FollowPerSec = 9, OverMarkM = 0.035f, HoverRaise = 0.1f;
        /// <summary>A burst or a bent nail: the hand starts back this far and settles in this long.</summary>
        const float FlinchM = 0.05f, FlinchSec = 0.4f;
        const float ArriveSec = 0.5f;

        public readonly TrunkModel model;
        public readonly NailTrunkLogic logic;
        readonly NailTrunk trunk;
        readonly HandsEvents events;
        readonly Transform hammerPalm, nailPalm;
        readonly RiggedHand hammerHand, nailHand;
        readonly Vector3 paperLocal;
        readonly Quaternion paperTurn;
        Vector3 at, fromAt;
        Quaternion turn = Quaternion.identity, fromTurn;
        bool started;
        float flinch, arrive;
        int beats, burstsSeen, bendsSeen, nailSeen = -2, setSeen = -1;
        NailTrunkLogic.Step was;

        public override string Hint
        {
            get
            {
                switch (logic.Now)
                {
                    case NailTrunkLogic.Step.FromBag: case NailTrunkLogic.Step.Set: return "Something inside keeps pushing the lid up. You set a nail in each mark along the lid's edge.";
                    case NailTrunkLogic.Step.ToHammer: return "You take the hammer from your bag.";
                    case NailTrunkLogic.Step.Nail: return "Hold the mouse button to lean on the lid. Move the mouse up to raise the hammer, then down quickly to strike. When it scratches inside, wait for the heave to pass.";
                    case NailTrunkLogic.Step.Pull: return "The nail bent: you pull it with the claw.";
                    default: return "It goes quiet. You put the hammer back in your bag.";
                }
            }
        }

        public NailTrunkTask(TrunkModel m, HandsEvents e)
        {
            model = m;
            events = e;
            trunk = m.Fancy();
            int count = trunk.Count;
            logic = m.Kept ?? new NailTrunkLogic(Heard, count, (int)(Time.realtimeSinceStartup * 1000) & 0xffff);
            logic.Rehear(Heard);
            m.Kept = logic;
            if (trunk.Paper != null) { paperLocal = trunk.Paper.localPosition; paperTurn = trunk.Paper.localRotation; }
            Tool = new GameObject("Hand").transform;
            hammerPalm = new GameObject("Hammer grip").transform;
            hammerPalm.SetParent(Tool, false);
            nailPalm = new GameObject("Nail grip").transform;
            nailPalm.SetParent(Tool, false);
            if (e.Held != null)
            {
                hammerHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Handle, hammerPalm);
                nailHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Nail, nailPalm);
                if (hammerHand != null) { hammerHand.ForearmLong = ForearmLong; hammerHand.OwnColours(); }
                if (nailHand != null) { nailHand.ForearmLong = ForearmLong; nailHand.OwnColours(); }
            }
            was = logic.Now;
            burstsSeen = logic.Bursts;
            bendsSeen = logic.Bends;
            at = fromAt = FromEye(RestAt);
            turn = fromTurn = trunk.Upright;
            Look();
            Show();
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return false; }
        public override bool Glows(string part) { return false; }

        int Bits(bool[] b) { int bits = 0; for (int i = 0; i < b.Length; i++) if (b[i]) bits |= 1 << i; return bits; }

        public override Dictionary<string, object> Shown
        {
            get
            {
                var d = new Dictionary<string, object>
                {
                    { "nails", Bits(logic.Set) }, { "bent", Bits(logic.Bent) }, { "step", (int)logic.Now }, { "bag", logic.Bag },
                    { "setAt", logic.SetAt }, { "setting", logic.Setting }, { "pullAt", logic.PullAt }, { "pulling", logic.Pulling },
                    { "press", logic.Press }, { "raise", logic.Raise }, { "blow", logic.Blow }, { "lid", logic.LidM },
                    { "hammer", logic.Hammer ? 1 : 0 }, { "paper", logic.PaperOut ? 1 : 0 },
                    { "blows", logic.Blows }, { "heaves", logic.Heaves }, { "bursts", logic.Bursts }, { "bends", logic.Bends }, { "warn", logic.Warn > 0 ? 1 : 0 },
                };
                for (int i = 0; i < logic.Driven.Length; i++) d["d" + i] = logic.Driven[i];
                return d;
            }
        }

        public override int Beats { get { return beats; } }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) model.Kept = null;
            RestPaper();
            trunk.Rest(logic);
            if (hammerHand != null) hammerHand.Drop();
            if (nailHand != null) nailHand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "nails": TaskSounds.Play("nailsRustle"); return;
                case "setNail": TaskSounds.Play("nailSet"); return;
                case "hammerOut": TaskSounds.Play("hammerTake"); return;
                case "scratch": TaskSounds.Play("trunkScratch"); return;
                case "heave": TaskSounds.Play("trunkHeave"); return;
                case "burst": TaskSounds.Play("trunkBurst"); if (events.Noise != null) events.Noise(); return;
                case "swing": TaskSounds.Play("hammerSwing"); return;
                case "bend": TaskSounds.Play("nailBend"); return;
                case "pulled": TaskSounds.Play("nailPull"); return;
                case "bounce": TaskSounds.Play("hammerBounce"); if (events.Noise != null) events.Noise(); return;
                case "blow": TaskSounds.Play("hammerBlow"); if (events.Noise != null) events.Noise(); return;
                case "home": TaskSounds.Play("nailHome"); if (events.Noise != null) events.Noise(); return;
                case "lastThump": TaskSounds.Play("trunkThump"); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            logic.Update(f.Dt, f.Holding, f.DragY);
            if (logic.Now != was) { beats++; Began(); was = logic.Now; }
            int on = logic.Now == NailTrunkLogic.Step.Set ? logic.SetAt : logic.Now == NailTrunkLogic.Step.Pull ? logic.PullAt : logic.Current;
            if (on != nailSeen) { nailSeen = on; Look(); }
            if (logic.Bursts != burstsSeen || logic.Bends != bendsSeen)
            {
                bool burst = logic.Bursts != burstsSeen;
                burstsSeen = logic.Bursts;
                bendsSeen = logic.Bends;
                flinch = 1;
                if (events.Shake != null && !Options.Photosensitive) events.Shake(burst ? 0.3f : 0.15f, burst ? 0.012f : 0.006f);
            }
            if (events.Lean != null)
            {
                float press = (float)logic.Press;
                events.Lean(trunk.Root.TransformPoint(P(EyeRightM, EyeUpM - press * LeanDownM, NailTrunk.HingeZ + NailTrunk.LidDeep + EyeOutM - press * LeanInM)));
            }
            Show();
            Hand(dt);
            if (events.Held != null) events.Held.PointAt = on >= 0 ? trunk.Mark(on) : trunk.Middle;
        }

        void Began()
        {
            Look();
            fromAt = at;
            fromTurn = turn;
            started = false;
        }

        /// <summary>At the nail being set, driven or pulled; at the middle of the marks between.</summary>
        void Look()
        {
            if (events.Face == null) return;
            int on = logic.Now == NailTrunkLogic.Step.Set ? logic.SetAt : logic.Now == NailTrunkLogic.Step.Pull ? logic.PullAt : logic.Now == NailTrunkLogic.Step.Nail ? logic.Current : -1;
            events.Face(on >= 0 ? Vector3.Lerp(trunk.Mark(on), trunk.Middle, 0.35f) : trunk.Middle);
        }

        void Show()
        {
            trunk.Nails(logic.Set, logic.Driven, logic.Bent, logic.PullAt, logic.Pulling, logic.PaperOut);
            trunk.Lid(logic.LidM);
        }

        Vector3 FromEye(Vector3 v)
        {
            var eye = events.Eye != null ? events.Eye.transform.position : trunk.Root.TransformPoint(P(EyeRightM, EyeUpM, NailTrunk.HingeZ + NailTrunk.LidDeep + EyeOutM));
            // Right, up and forward as you face the trunk (its own -z, three's, is away from you).
            return eye + trunk.Root.TransformDirection(new Vector3(v.x, v.y, v.z));
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        void Go(Vector3 to, Quaternion toTurn, float t)
        {
            float e = Ease(t);
            at = Vector3.Lerp(fromAt, to, e);
            turn = Quaternion.Slerp(fromTurn, toTurn, e);
        }

        void Follow(Vector3 to, Quaternion toTurn, float dt)
        {
            float k = 1 - Mathf.Exp(-FollowPerSec * dt);
            at = Vector3.Lerp(at, to, k);
            turn = Quaternion.Slerp(turn, toTurn, k);
        }

        /// <summary>The paper of nails back on the lid where it lies.</summary>
        void RestPaper()
        {
            if (trunk.Paper == null) return;
            trunk.Paper.localPosition = paperLocal;
            trunk.Paper.localRotation = paperTurn;
        }

        /// <summary>The paper in the fingers: laid so its pinch is at the hand.</summary>
        void PaperAt(Vector3 pinch, Quaternion t)
        {
            if (trunk.Paper == null) return;
            trunk.Paper.gameObject.SetActive(true);
            trunk.Paper.rotation = t * Quaternion.Inverse(trunk.Upright) * trunk.Hinge.rotation * paperTurn;
            trunk.Paper.position = pinch - (trunk.Paper.TransformPoint(0.053f, 0.004f, 0) - trunk.Paper.position);
        }

        void Hand(float dt)
        {
            float bag = (float)logic.Bag;
            bool hammer = logic.Hammer, nailInHand = false, paperInHand = false, hammerAt = false;
            Vector3 hammerPos = Vector3.zero;
            Quaternion hammerTurn = Quaternion.identity;
            var upright = trunk.Upright;
            int k = logic.Current;
            switch (logic.Now)
            {
                case NailTrunkLogic.Step.FromBag:
                    if (bag < 0.5f)
                    {
                        if (!started) { started = true; fromAt = at; fromTurn = turn; }
                        Go(FromEye(BagAt), hammer ? turn : upright, bag / 0.5f);
                        if (hammer) { hammerAt = true; hammerPos = at; hammerTurn = turn; }
                    }
                    else
                    {
                        // Back from the bag: with the twist of nails the first time (laid on the lid), else for the next nail.
                        var to = trunk.PaperPinch + trunk.Hinge.up * 0.03f;
                        at = Vector3.Lerp(FromEye(BagAt), to, Ease((bag - 0.5f) / 0.5f));
                        turn = upright;
                        if (!logic.PaperOut) { paperInHand = true; PaperAt(at, turn); }
                    }
                    break;
                case NailTrunkLogic.Step.Set:
                {
                    int i = logic.SetAt;
                    float s = (float)logic.Setting;
                    if (i < 0) break;
                    if (i != setSeen) { setSeen = i; fromAt = at; fromTurn = turn; }
                    var pinch = trunk.PaperPinch;
                    var over = trunk.Mark(i) + trunk.Hinge.up * (NailTrunk.Stand(0) + OverMarkM);
                    var setAt = trunk.Mark(i) + trunk.Hinge.up * NailTrunk.Stand(0);
                    // To the paper, the fingers close on a nail and draw it out, over to its mark, and pressed in.
                    if (s < 0.3f) Go(pinch, upright, s / 0.3f);
                    else if (s < 0.4f) { at = pinch + trunk.Hinge.up * 0.02f * Ease((s - 0.3f) / 0.1f); turn = upright; nailInHand = true; }
                    else if (s < 0.8f) { at = Vector3.Lerp(pinch + trunk.Hinge.up * 0.02f, over, Ease((s - 0.4f) / 0.4f)); turn = upright; nailInHand = true; }
                    else { at = Vector3.Lerp(over, setAt, Ease((s - 0.8f) / 0.2f)); turn = upright; nailInHand = true; }
                    break;
                }
                case NailTrunkLogic.Step.ToHammer:
                    if (bag < 0.5f)
                    {
                        if (!started) { started = true; fromAt = at; fromTurn = turn; }
                        Go(FromEye(BagAt), upright, bag / 0.5f);
                    }
                    else
                    {
                        trunk.Swing(k >= 0 ? k : trunk.Count - 1, k >= 0 ? logic.Driven[k] : 1, HoverRaise * 2, -1, out var ready, out var readyTurn);
                        float t = Ease((bag - 0.5f) / 0.5f);
                        at = Vector3.Lerp(FromEye(BagAt), ready, t);
                        turn = Quaternion.Slerp(readyTurn * Quaternion.Euler(0, 0, 50), readyTurn, t);
                        hammerAt = true; hammerPos = at; hammerTurn = turn;
                    }
                    break;
                case NailTrunkLogic.Step.Nail:
                {
                    if (k < 0) break;
                    trunk.Swing(k, logic.Driven[k], System.Math.Max(logic.Raise, HoverRaise * (1 - logic.Press * 0.6)), logic.Blow, out var to, out var toTurn);
                    // The blow is the hammer's own; else the hand follows where the mouse has raised it.
                    if (logic.Blow >= 0) { at = to; turn = toTurn; }
                    else Follow(to, toTurn, dt * 1.6f);
                    hammerAt = true; hammerPos = at; hammerTurn = turn;
                    break;
                }
                case NailTrunkLogic.Step.Pull:
                {
                    trunk.Claw(logic.PullAt, logic.Pulling, out var to, out var toTurn);
                    Follow(to, toTurn, dt * (logic.Pulling < 0.15 ? 1 : 3));
                    hammerAt = true; hammerPos = at; hammerTurn = turn;
                    break;
                }
                case NailTrunkLogic.Step.Quiet:
                {
                    trunk.Swing(trunk.Count - 1, 1, 0.12, -1, out var to, out var toTurn);
                    Follow(to, toTurn, dt);
                    hammerAt = true; hammerPos = at; hammerTurn = turn;
                    break;
                }
                case NailTrunkLogic.Step.ToBag:
                case NailTrunkLogic.Step.Done:
                    if (bag < 0.5f)
                    {
                        if (!started) { started = true; fromAt = at; fromTurn = turn; }
                        Go(FromEye(BagAt), turn, bag / 0.5f);
                        hammerAt = true; hammerPos = at; hammerTurn = turn;
                    }
                    else { at = Vector3.Lerp(FromEye(BagAt), FromEye(RestAt), Ease((bag - 0.5f) / 0.5f)); turn = upright; hammer = false; }
                    break;
            }
            // A burst or a bend: the hand starts back from the lid and settles.
            if (flinch > 0)
            {
                flinch = Mathf.Max(0, flinch - dt / FlinchSec);
                float kick = Mathf.Sin(Mathf.PI * Mathf.Pow(1 - flinch, 0.6f)) * FlinchM;
                var back = -trunk.Root.forward * kick + Vector3.up * kick * 0.6f;
                at += back;
                hammerPos += back;
            }
            arrive = Mathf.Min(1, arrive + dt / ArriveSec);
            if (arrive < 1) at = Vector3.Lerp(FromEye(RestAt), at, Ease(arrive));
            // The hammer in the hand is drawn where the hand is; a nail in the fingers likewise, the paper on its way to the lid.
            trunk.SetHammer(hammerAt && hammer, hammerPos, hammerTurn);
            trunk.SetPinched(nailInHand, at, turn);
            if (!paperInHand) RestPaper();
            hammerPalm.gameObject.SetActive(hammer);
            nailPalm.gameObject.SetActive(!hammer);
            if (events.Eye == null || Tool.parent == null) return;
            var palm = hammer ? hammerPalm : nailPalm;
            var hand = hammer ? hammerHand : nailHand;
            var eye = events.Eye.transform;
            // The hands are drawn through a camera of their own angle (HauntedHeld): laid where the world's camera sees that spot.
            float scale = Mathf.Tan(HauntedHeld.HeldFovDeg * Mathf.Deg2Rad / 2) / Mathf.Tan(events.Eye.fieldOfView * Mathf.Deg2Rad / 2);
            Tool.localPosition = Vector3.zero;
            Tool.localRotation = Quaternion.identity;
            Tool.localScale = new Vector3(scale, scale, 1);
            palm.localPosition = eye.InverseTransformPoint(at);
            palm.localRotation = Quaternion.Inverse(eye.rotation) * turn;
            if (hand != null)
            {
                // The forearm comes half the way the grip was made for and half from your body, so the wrist stays nearly straight.
                var way = (turn * (hammer ? HandleArm : NailArm) + trunk.Root.TransformDirection(BodyArm)).normalized;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(at + way * ArmM)));
            }
        }
    }
}

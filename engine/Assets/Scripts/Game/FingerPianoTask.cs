using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// The new piano (GDD 26.18): your own bare hand over a real keyboard, one finger pressing the keys. Its rules
    /// are PianoLogic's, as the old one's are; this draws the hand and the keys and makes the sounds.
    /// </summary>
    public class FingerPianoTask : HandsTask
    {
        /// <summary>You lean over the keys: your eyes come this far over their tops and out from where they are pressed, and go a little with your hand.</summary>
        const float EyeUpM = 0.68f, EyeOutM = 0.5f, EyeAlong = 0.35f, FaceUpM = 0.1f;
        /// <summary>The first finger waits this far over its key; the hand goes along with a little weight, and tips as it presses.</summary>
        const float HoverM = 0.02f, LiftM = 0.012f, WaitBackM = 0.085f, FollowPerSec = 15, PressPerSec = 17, RisePerSec = 8, TipDeg = 5, SwayDeg = 9, SwayMps = 0.35f;
        /// <summary>The hand is raised before a press this long, and starts back this far at a sour note.</summary>
        const float HoldSec = 0.14f, RaiseSec = 0.55f, RaiseM = 0.3f, StartM = 0.075f, StartSec = 0.6f, InDeg = 7;
        /// <summary>Where the elbow is, from your eyes: right, up, forward.</summary>
        static readonly Vector3 Elbow = new Vector3(-0.27f, -0.5f, 0.04f);
        public readonly PianoModel model;
        public readonly PianoLogic logic;
        readonly PianoKeyboard board;
        public PianoKeyboard Board { get { return board; } }
        public double Key { get { return key; } }
        readonly Transform palm;
        readonly RiggedHand hand;
        readonly HandsEvents events;
        double key;
        float press, held, raised, start = 9, sway, breath;
        int pressedKey = -1;
        bool wasHolding;

        public override string Hint { get { return logic.Listening ? "Listen: the piano plays a tune, its keys going down by themselves." : "Your turn: look along the keys to move your hand and click to press. Play the same tune. A wrong key is a sour note the ghost can hear. Click the card to hear it again."; } }

        public FingerPianoTask(PianoModel m, HandsEvents e)
        {
            model = m;
            events = e;
            board = m.Fancy();
            m.Sound = Heard;
            m.Sour = Sour;
            logic = m.Kept ?? new PianoLogic((k, p) => m.Sound(k, p), () => m.Sour(), Random);
            m.Kept = logic;
            key = (board.Count - 1) / 2.0;
            Tool = new GameObject("Finger").transform;
            palm = new GameObject("Palm").transform;
            palm.SetParent(Tool, false);
            if (e.Held != null) hand = e.Held.Work(Tool, Vector3.zero, BodyPose.Keys, palm);
            if (hand != null) hand.OwnColours();
            Parts.Add(m.Card);
            Show();
            if (events.Face != null) events.Face(board.Spot(key) + Vector3.up * FaceUpM);
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return part == "card" && !logic.Listening && !logic.Done; }

        public override Dictionary<string, object> Shown
        {
            get { return new Dictionary<string, object> { { "key", key }, { "presses", model.Presses }, { "wrongs", model.Wrongs }, { "notes", model.Notes }, { "note", model.Note }, { "round", logic.Round } }; }
        }

        /// <summary>Counts up with every note and press: friends are told at once.</summary>
        public override int Beats { get { return model.Presses + model.Notes; } }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) { model.Kept = null; model.Presses = model.Wrongs = model.Notes = 0; }
            board.Rest();
            model.SetPiano(new PianoCard(), -1);
            if (hand != null) hand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            if (kind == "note")
            {
                if (logic.Listening) { model.Notes++; model.Note = pitch; }
                TaskSounds.Play("piano" + logic.Round, pitch);
                return;
            }
            TaskSounds.Play("sourPiano", pressedKey);
        }

        void Sour()
        {
            model.Wrongs++;
            start = 0;
            board.Shiver();
            if (events.Shake != null) events.Shake(0.25f, 0.012f);
            events.Noise();
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            Move(f, dt);
            // Each time the button goes down is one press, of the key under the first finger.
            bool clicked = f.Holding && !wasHolding;
            wasHolding = f.Holding;
            bool card = clicked && f.Held == "card";
            int now = -1;
            if (clicked && !card && board.On(f.Ray) && !logic.Listening && !logic.Done && logic.Ring <= 0 && start > StartSec * 0.6f)
            {
                now = pressedKey = Mathf.Clamp(Mathf.RoundToInt((float)key), 0, board.Count - 1);
                model.Presses++;
                held = HoldSec;
            }
            logic.Update(f.Dt, now, card);
            held -= dt;
            board.Set(held > 0 ? pressedKey : -1, logic.Listening ? logic.Showing : -1);
            board.Update(dt);
            Show();
            if (events.Lean != null)
            {
                var r = board.Root;
                events.Lean(r.TransformPoint(Shapes.P(PianoKeyboard.Along((board.Count - 1) / 2.0) + (key - (board.Count - 1) / 2.0) * PianoKeyboard.PitchM * EyeAlong, PianoKeyboard.TopY + EyeUpM, PianoKeyboard.PressZ + EyeOutM)));
            }
            // A little past the finger: the hand is not in its own light's way.
            if (events.Held != null) events.Held.PointAt = board.Root.TransformPoint(Shapes.P(PianoKeyboard.Along(key), PianoKeyboard.TopY, PianoKeyboard.PressZ - 0.03f));
            Hand(dt);
        }

        void Move(HandsFrame f, float dt)
        {
            double before = key;
            var want = board.Under(f.Ray);
            // The finger stays on its key while it presses it.
            if (want.HasValue && held <= 0.05f && dt > 0)
            {
                double to = want.Value;
                // Over a key it settles to the key's middle.
                double near = System.Math.Round(to);
                to = near + (to - near) * 0.35;
                key += (to - key) * (1 - System.Math.Exp(-FollowPerSec * dt));
            }
            float pace = dt > 0 ? (float)(key - before) * PianoKeyboard.PitchM / dt : 0;
            sway = Mathf.Lerp(sway, SwayDeg * Mathf.Clamp(pace / SwayMps, -1, 1), 1 - Mathf.Exp(-10 * dt));
        }

        void Hand(float dt)
        {
            press = Mathf.MoveTowards(press, held > 0 ? 1 : 0, dt * (held > 0 ? PressPerSec : RisePerSec));
            raised = Mathf.MoveTowards(raised, 1, dt / RaiseSec);
            start += dt;
            breath += dt;
            if (events.Eye == null || Tool.parent == null) return;
            float e = press * press * (3 - 2 * press), low = 1 - raised * raised * (3 - 2 * raised);
            // It waits higher while the piano plays, drawn back a little from keys that move by themselves.
            float jump = start < StartSec ? Mathf.Sin(Mathf.PI * Mathf.Pow(start / StartSec, 0.45f)) : 0;
            waiting = Mathf.MoveTowards(waiting, logic.Listening ? 1 : 0, dt * 2.5f);
            float w = waiting * waiting * (3 - 2 * waiting);
            float off = Mathf.Lerp(HoverM + LiftM * w + 0.0015f * Mathf.Sin(breath * 1.7f), 0, e) + StartM * jump;
            var at = board.Spot(key, off) - board.Root.TransformDirection(Shapes.P(0, 0, -WaitBackM * w - 0.07 * jump));
            var r = board.Root;
            // Fingers along the keys, a little in toward the middle.
            var turn = Quaternion.LookRotation(-r.TransformDirection(Shapes.P(0, 0, 1)), r.up) * Quaternion.Euler(TipDeg * e - 7 * jump - 4 * w, InDeg, -sway * 0.6f) * Quaternion.Euler(0, sway, 0);
            var eye = events.Eye.transform;
            // The hands are drawn through a camera of their own angle (HauntedHeld): laid where the world's camera sees that spot.
            var local = eye.InverseTransformPoint(at) + Vector3.down * (RaiseM * low);
            float k = Mathf.Tan(HauntedHeld.HeldFovDeg * Mathf.Deg2Rad / 2) / Mathf.Tan(events.Eye.fieldOfView * Mathf.Deg2Rad / 2);
            Tool.localPosition = Vector3.zero;
            Tool.localRotation = Quaternion.identity;
            Tool.localScale = new Vector3(k, k, 1);
            palm.localPosition = local;
            palm.localRotation = Quaternion.Inverse(eye.rotation) * turn;
            if (hand != null)
            {
                // The elbow is at your side, whichever way you look.
                var side = eye.position + r.TransformDirection(Shapes.P(Elbow.x, Elbow.y, -Elbow.z));
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(side)));
            }
        }
        float waiting = 1;

        void Show()
        {
            string mode = logic.Done ? "done" : !logic.Listening ? "play" : logic.Again ? "again" : "listen";
            model.SetPiano(new PianoCard { Round = logic.Round, Rounds = HandsConfig.I("piano", "rounds"), Notes = logic.Length, Played = !logic.Listening ? logic.Step : 0, Mode = mode }, -1);
        }
    }
}

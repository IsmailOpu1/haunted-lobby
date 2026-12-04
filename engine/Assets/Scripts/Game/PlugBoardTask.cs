using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new switchboard (GDD 26.18): your own bare left hand takes the operator's notes from your bag and clips them
    /// to the board; then you point at a plug standing in the desk and hold the button: the hand takes it up out of the
    /// desk on its cord, the mouse carries it over the board, and held at its jack the hand pushes it home. A wrong jack
    /// sparks, the hand starts back and the cord hauls the plug down into the desk. With all four home the calls go
    /// through; when the lamps go dark the hand pulls each cord out and takes the notes back. The rules are
    /// PlugBoardLogic's; this draws the hand, the notes, the plugs and their cords and makes the sounds. One hand, two
    /// ways of holding (the notes' pinch, the plug's); it changes from one to the other down at the bag, out of sight.
    /// </summary>
    public class PlugBoardTask : HandsTask
    {
        /// <summary>Where your eyes are as you work (the board's axes: right, out from its face): before the desk, a little
        /// right of the board's middle, so your left forearm comes in from the lower left.</summary>
        const float EyeRightM = 0.06f, EyeOutM = 0.75f;
        /// <summary>Where on the board's face you look (v, up from its middle): low, at the desk, to take a plug (the plugs sit
        /// above the hint at the bottom of the screen), and between the rows of jacks as the plug comes up to them (both
        /// rows and the notes above the hint). The working view is too narrow for both at once (about 45 degrees tall), so
        /// it rises with the plug as it is carried up, as your eyes would.</summary>
        const float DeskLookV = -0.55f, BoardLookV = 0.04f;
        /// <summary>The bag, from your eyes (right, up, forward), and where the hand waits before it starts.</summary>
        static readonly Vector3 BagAt = new Vector3(-0.15f, -0.75f, 0.3f), RestAt = new Vector3(-0.12f, -0.5f, 0.35f);
        /// <summary>The hand waits for the next plug above the desk, before the holes (the board's u, v, out).</summary>
        static readonly Vector3 ReadyAt = new Vector3(-0.08f, -0.3f, 0.2f);
        /// <summary>The forearm's way from each grip, in the grip's frame (build_thing_grips.py prints it; Blender x, z, -y),
        /// and how long it is drawn from the wrist to where the elbow is aimed.</summary>
        static readonly Vector3 PlugArm = new Vector3(-0.27f, 0.47f, -0.84f).normalized, NotesArm = new Vector3(-0.03f, -0.63f, -0.78f).normalized;
        const float ArmM = 0.3f, ForearmLong = 1f;
        /// <summary>From your body (the board's axes: left, down, toward you).</summary>
        static readonly Vector3 BodyArm = new Vector3(-0.3f, -0.35f, -0.89f).normalized;
        /// <summary>How fast the free hand follows where it is going (per second), and how long it takes to close on a plug.</summary>
        const float FollowPerSec = 14, CloseSec = 0.2f;
        /// <summary>Where the plug just taken was (the board's axes), as the fingers close on it.</summary>
        Vector3? takenFrom;
        Quaternion takenTurn;
        /// <summary>A spark: the hand starts back this far and settles in this long.</summary>
        const float FlinchM = 0.07f, FlinchSec = 0.35f;

        public readonly SwitchboardModel model;
        public readonly PlugBoardLogic logic;
        readonly PlugBoard board;
        readonly HandsEvents events;
        readonly Transform plugPalm, notesPalm;
        readonly RiggedHand plugHand, notesHand;
        Vector3 at;
        Quaternion turn = Quaternion.identity;
        bool holdingNotes, started;
        float eyeY, closed, flinch;
        int beats, sparksSeen, heldSeen = -1;
        PlugBoardLogic.Step was;
        Vector3 fromAt;
        Quaternion fromTurn;
        float arrive;
        const float ArriveSec = 0.5f;

        public override string Hint
        {
            get
            {
                switch (logic.Now)
                {
                    case PlugBoardLogic.Step.FromBag: case PlugBoardLogic.Step.Clip: return "You clip the operator's notes to the board: they say which number each cable goes to.";
                    case PlugBoardLogic.Step.Plug: return "Point at a plug in the desk and hold the mouse button: move the mouse to carry it to its number on the notes, and keep holding while your hand pushes it home. The wrong jack sparks.";
                    case PlugBoardLogic.Step.Calls: return "The calls go through.";
                    default: return "The lines are clear: you pull the cords and take your notes back.";
                }
            }
        }

        public PlugBoardTask(SwitchboardModel m, HandsEvents e)
        {
            model = m;
            events = e;
            board = m.Fancy();
            int cables = (int)PlugBoardLogic.N("cables"), count = (int)PlugBoardLogic.N("jacks");
            var lines = m.Lines ?? PlugBoardLogic.Lines("", "task-switchboard", cables, count);
            if (m.Kept != null && !SameLines(m.Kept.Want, lines)) m.Kept = null;
            logic = m.Kept ?? new PlugBoardLogic(Heard, PlugBoardLogic.Holes(cables), PlugBoardLogic.Jacks(count), lines);
            m.Kept = logic;
            board.SetLines(lines);
            board.SetLamp(true);
            Parts.AddRange(board.Plugs);
            Tool = new GameObject("Hand").transform;
            plugPalm = new GameObject("Plug grip").transform;
            plugPalm.SetParent(Tool, false);
            notesPalm = new GameObject("Notes grip").transform;
            notesPalm.SetParent(Tool, false);
            if (e.Held != null)
            {
                plugHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Plug, plugPalm);
                notesHand = e.Held.Work(Tool, Vector3.zero, BodyPose.Notes, notesPalm);
                if (plugHand != null) plugHand.ForearmLong = ForearmLong;
                if (notesHand != null) notesHand.ForearmLong = ForearmLong;
            }
            if (plugHand != null) plugHand.OwnColours();
            if (notesHand != null) notesHand.OwnColours();
            if (e.Eye != null) eyeY = e.Eye.transform.position.y - board.Root.position.y;
            was = logic.Now;
            sparksSeen = logic.Sparks;
            at = fromAt = FromEye(RestAt);
            turn = fromTurn = NotesTurn;
            Look();
            Show(0);
        }

        static bool SameLines(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return logic.CanTake(Index(part, "plug")); }
        public override bool Glows(string part) { return false; }

        /// <summary>The cables home, as bits.</summary>
        int HomeBits { get { int bits = 0; for (int i = 0; i < logic.Home.Length; i++) if (logic.Home[i]) bits |= 1 << i; return bits; } }
        /// <summary>The notes: 0 in the bag, rising to 1 as they come up to the clip, 2 when in it, back below 1 as they go to the bag.</summary>
        double NotesShown
        {
            get
            {
                switch (logic.Now)
                {
                    case PlugBoardLogic.Step.FromBag: return logic.Bag;
                    case PlugBoardLogic.Step.Clip: return 1 + logic.Clipped;
                    case PlugBoardLogic.Step.ToBag: return 3 + logic.Bag;
                    case PlugBoardLogic.Step.Done: return 0;
                    default: return 2;
                }
            }
        }

        public override Dictionary<string, object> Shown
        {
            get
            {
                return new Dictionary<string, object>
                {
                    { "plugs", HomeBits }, { "held", logic.Held }, { "u", logic.At.U }, { "v", logic.At.V }, { "lift", logic.Lift },
                    { "jack", logic.AtJack }, { "push", logic.Push }, { "sparks", logic.Sparks }, { "spark", logic.SparkJack },
                    { "notes", NotesShown }, { "pulling", logic.Pulling }, { "pull", logic.Pull }, { "calls", logic.Now == PlugBoardLogic.Step.Calls },
                };
            }
        }

        public override int Beats { get { return beats; } }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) model.Kept = null;
            board.Rest(logic.Done ? null : logic);
            if (plugHand != null) plugHand.Drop();
            if (notesHand != null) notesHand.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "clip": TaskSounds.Play("notesClip"); return;
                case "lift": TaskSounds.Play("plugLift"); return;
                case "touch": TaskSounds.Play("plugTouch"); return;
                case "plugIn": TaskSounds.Play("plugIn"); return;
                case "drop": TaskSounds.Play("plugDrop"); return;
                case "spark": TaskSounds.Play("plugSpark"); return;
                case "ring": TaskSounds.Play("switchRing"); return;
                case "unplug": TaskSounds.Play("plugOut"); TaskSounds.Play("plugDrop"); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            int heldIn = f.Holding ? Index(f.Held, "plug") : -1;
            logic.Update(f.Dt, heldIn, f.DragX, f.DragY);
            if (logic.Now != was) { beats++; Began(); was = logic.Now; }
            if (logic.Held != heldSeen)
            {
                beats++;
                // Put down or home: back to the desk for the next.
                if (logic.Held < 0 && events.Face != null && logic.Now == PlugBoardLogic.Step.Plug) events.Face(LookAt(DeskLookV, -0.03));
                heldSeen = logic.Held;
                closed = 0;
                takenFrom = null;
            }
            // Your eyes follow the plug you carry up from the desk to the jacks.
            if (logic.Held >= 0 && events.Face != null)
            {
                float up = Ease(Mathf.Clamp01(((float)logic.At.V - (float)PlugBoardLogic.HoleV - 0.06f) / 0.3f)) * (float)logic.Lift;
                events.Face(LookAt(Mathf.Lerp(DeskLookV, BoardLookV, up), Mathf.Lerp(-0.03f, (float)logic.At.U, 0.3f)));
            }
            if (logic.Sparks != sparksSeen)
            {
                sparksSeen = logic.Sparks;
                board.Spark(logic.SparkJack, Options.Photosensitive);
                flinch = 1;
                if (events.Shake != null && !Options.Photosensitive) events.Shake(0.004f, 0.2f);
            }
            if (events.Lean != null) events.Lean(board.Root.TransformPoint(PlugBoard.Face(EyeRightM, eyeY - PlugBoard.BoardY, EyeOutM)));
            Show(dt);
            Hand(dt, f.Aim);
            if (events.Held != null) events.Held.PointAt = logic.Held >= 0 ? board.Grip(logic.Held) : logic.Now == PlugBoardLogic.Step.FromBag || logic.Now == PlugBoardLogic.Step.Clip ? board.NotesPinch : board.Middle;
        }

        void Began()
        {
            Look();
            fromAt = at;
            fromTurn = turn;
            started = false;
        }

        /// <summary>Look at the notes as they go up and come back, at the desk as you take the plugs, at the board as the calls
        /// go through and the cords are pulled.</summary>
        void Look()
        {
            if (events.Face == null) return;
            switch (logic.Now)
            {
                case PlugBoardLogic.Step.FromBag: case PlugBoardLogic.Step.Clip: case PlugBoardLogic.Step.ToBag: events.Face(Vector3.Lerp(board.NotesPinch, board.Middle, 0.45f)); return;
                case PlugBoardLogic.Step.Plug: events.Face(LookAt(DeskLookV, -0.03)); return;
                default: events.Face(LookAt(BoardLookV, -0.03)); return;
            }
        }

        /// <summary>A point on the board's face, v up from its middle and u right (the world).</summary>
        Vector3 LookAt(float v, double u) { return board.Root.TransformPoint(PlugBoard.Face(u, v, 0)); }

        /// <summary>The plugs, their cords and the lamps as the rules have them.</summary>
        void Show(float dt)
        {
            for (int i = 0; i < logic.Home.Length; i++)
            {
                Vector3? tip = null;
                var plugTurn = Quaternion.identity;
                if (i == logic.Held)
                {
                    board.Carried(i, logic.At, (float)logic.Lift, logic.AtJack, (float)logic.Push, out var t, out plugTurn);
                    // Until the fingers have closed on it the plug waits where it was taken, then goes with the hand.
                    float c = Ease(closed);
                    if (c < 1)
                    {
                        if (!takenFrom.HasValue) { takenFrom = board.Plugs[i].transform.parent.localPosition; takenTurn = board.Plugs[i].transform.parent.localRotation; }
                        t = Vector3.Lerp(takenFrom.Value, t, c);
                        plugTurn = Quaternion.Slerp(takenTurn, plugTurn, c);
                    }
                    tip = t;
                }
                float pulled = i == logic.Pulling ? Mathf.Clamp01(((float)logic.Pull - 0.35f) / 0.65f) : 0;
                board.Pose(i, logic.Home[i], logic.Want[i], logic.Back[i], tip, plugTurn, pulled, dt);
            }
            float bright = logic.Now == PlugBoardLogic.Step.Calls ? 0.5f + 0.5f * Mathf.Sin((float)logic.Calls * 14) : 0;
            board.Lamps(logic.Now == PlugBoardLogic.Step.Clear || logic.Now == PlugBoardLogic.Step.ToBag ? new bool[8] : board.Lit(logic.Home, logic.Want), bright);
            board.Tick(dt);
        }

        Vector3 FromEye(Vector3 v)
        {
            var eye = events.Eye != null ? events.Eye.transform.position : board.Root.TransformPoint(PlugBoard.Face(EyeRightM, 0.3, EyeOutM));
            // Right, up and forward as you face the board (its +z is into it).
            return eye + board.Root.TransformDirection(v);
        }

        Quaternion NotesTurn { get { return board.BoardTurn; } }
        Quaternion ReadyTurn { get { return board.World(PlugBoard.Tilted(60)); } }
        Vector3 Ready { get { return board.Root.TransformPoint(PlugBoard.Face(ReadyAt.x, ReadyAt.y, ReadyAt.z)); } }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        void Go(Vector3 to, Quaternion toTurn, float t)
        {
            float e = Ease(t);
            at = Vector3.Lerp(fromAt, to, e);
            turn = Quaternion.Slerp(fromTurn, toTurn, e);
        }

        /// <summary>The free hand eases toward where it is going.</summary>
        void Follow(Vector3 to, Quaternion toTurn, float dt)
        {
            float k = 1 - Mathf.Exp(-FollowPerSec * dt);
            at = Vector3.Lerp(at, to, k);
            turn = Quaternion.Slerp(turn, toTurn, k);
        }

        void Hand(float dt, string aim)
        {
            float bag = (float)logic.Bag;
            bool notesInHand = false;
            switch (logic.Now)
            {
                case PlugBoardLogic.Step.FromBag:
                    holdingNotes = true;
                    if (bag < 0.5f) Go(FromEye(BagAt), NotesTurn, bag / 0.5f);
                    else
                    {
                        if (!started) { started = true; fromAt = FromEye(BagAt); fromTurn = NotesTurn; }
                        Go(board.NotesPinch + board.Root.TransformDirection(Vector3.back) * 0.04f, NotesTurn, (bag - 0.5f) / 0.5f);
                        notesInHand = true;
                    }
                    break;
                case PlugBoardLogic.Step.Clip:
                {
                    holdingNotes = true;
                    // Pressed into the clip, then the fingers let go and the hand comes back from the board.
                    float c = (float)logic.Clipped;
                    var pinch = board.NotesPinch;
                    var off = board.Root.TransformDirection(Vector3.back);
                    if (c < 0.5f) { at = pinch + off * 0.04f * (1 - Ease(c / 0.5f)); turn = NotesTurn; notesInHand = true; }
                    else { at = pinch + off * 0.05f * Ease((c - 0.5f) / 0.5f) + Vector3.down * 0.04f * Ease((c - 0.5f) / 0.5f); turn = NotesTurn; }
                    break;
                }
                case PlugBoardLogic.Step.Plug:
                case PlugBoardLogic.Step.Calls:
                {
                    if (holdingNotes)
                    {
                        // From the notes down to the desk; the hand changes its hold on the way, out of sight below.
                        holdingNotes = false;
                        fromAt = at;
                        fromTurn = turn;
                    }
                    if (logic.Held >= 0)
                    {
                        closed = Mathf.Min(1, closed + dt / CloseSec);
                        var grip = board.Grip(logic.Held);
                        var gripTurn = board.PlugTurn(logic.Held);
                        float e = Ease(closed);
                        at = Vector3.Lerp(at, grip, e);
                        turn = Quaternion.Slerp(turn, gripTurn, e);
                    }
                    else
                    {
                        // Over the plug the crosshair is on, ready to take it; else waiting above the desk.
                        int over = Index(aim, "plug");
                        if (logic.CanTake(over)) Follow(board.Grip(over) + board.Root.TransformDirection(Vector3.back) * 0.03f + Vector3.up * 0.02f, board.World(PlugBoard.Tilted(PlugBoard.TipOverDeg)), dt);
                        else Follow(Ready, ReadyTurn, dt);
                    }
                    break;
                }
                case PlugBoardLogic.Step.Clear:
                {
                    int k = logic.Pulling;
                    float p = (float)logic.Pull;
                    if (k >= 0)
                    {
                        var grip = board.Grip(k);
                        if (p < 0.35f) { if (!started || p < 0.01f) { started = true; fromAt = at; fromTurn = turn; } Go(grip, board.PlugTurn(k), p / 0.35f); }
                        else { at = grip; turn = board.PlugTurn(k); }
                    }
                    break;
                }
                case PlugBoardLogic.Step.ToBag:
                case PlugBoardLogic.Step.Done:
                    holdingNotes = true;
                    if (bag < 0.5f)
                    {
                        if (!started) { started = true; fromAt = at; fromTurn = turn; }
                        // To the clip, the notes out of it, and down to the bag.
                        if (bag < 0.25f) Go(board.NotesPinch, NotesTurn, bag / 0.25f);
                        else
                        {
                            float t = (bag - 0.25f) / 0.25f;
                            at = Vector3.Lerp(board.NotesPinch, FromEye(BagAt), Ease(t));
                            turn = NotesTurn;
                            notesInHand = true;
                        }
                    }
                    else at = Vector3.Lerp(FromEye(BagAt), FromEye(RestAt), Ease((bag - 0.5f) / 0.5f));
                    break;
            }
            // A spark: the hand starts back from the board and settles.
            if (flinch > 0)
            {
                flinch = Mathf.Max(0, flinch - dt / FlinchSec);
                float kick = Mathf.Sin(Mathf.PI * Mathf.Pow(1 - flinch, 0.6f)) * FlinchM;
                at += board.Root.TransformDirection(Vector3.back) * kick + Vector3.down * kick * 0.4f;
            }
            arrive = Mathf.Min(1, arrive + dt / ArriveSec);
            if (arrive < 1) at = Vector3.Lerp(FromEye(RestAt), at, Ease(arrive));
            // The notes in the clip, in the hand or in the bag.
            bool clipped = logic.NotesUp && !notesInHand;
            if (notesInHand) board.SetNotes(true, at, turn);
            else board.SetNotes(clipped, board.NotesPinch, NotesTurn);
            notesPalm.gameObject.SetActive(holdingNotes);
            plugPalm.gameObject.SetActive(!holdingNotes);
            if (events.Eye == null || Tool.parent == null) return;
            var palm = holdingNotes ? notesPalm : plugPalm;
            var hand = holdingNotes ? notesHand : plugHand;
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
                // The forearm comes the way the grip was made for, so the wrist stays nearly straight; on a plug tipped up
                // out of the desk that would be below it, so it comes half the grip's way and half from your body.
                var way = turn * (holdingNotes ? NotesArm : PlugArm);
                if (!holdingNotes) way = (way + board.Root.TransformDirection(BodyArm)).normalized;
                var elbow = at + way * ArmM;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(elbow)));
            }
        }
    }
}

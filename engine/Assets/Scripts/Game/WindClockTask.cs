using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new clock (GDD 26.18): your own bare hand opens the hood's door, takes the key from your bag, fits it and
    /// winds it half a turn at a time, puts it away, pushes the minute hand round with a fingertip and shuts the
    /// door. Its rules are WindClockLogic's; this draws the hand, the key and the door and makes the sounds. One hand,
    /// two ways of holding: pinching (the door's edge, the key) and pointing (the minute hand); it changes from one to
    /// the other down at the bag, out of sight.
    /// </summary>
    public class WindClockTask : HandsTask
    {
        /// <summary>Where your eyes are as you work: before the dial and back from it, so the whole dial is in view and the
        /// torch in your right hand lights it from the front, not across it from beside the hood's pillar; a little right of
        /// the key, so your left forearm comes in from the lower left and not at your eyes.</summary>
        const float EyeRightM = 0.15f, EyeOutM = 0.6f;
        /// <summary>Opening the door you stand back and to its free edge's side, out of its swing, and look between it and
        /// the dial (right, up from the dial's middle, out from it). Shutting it you stay before the dial, the open door
        /// edge-on at your left (from the side its glass would fill the view), and look a little toward it.</summary>
        const float DoorEyeRightM = 0.18f, DoorEyeOutM = 0.8f;
        static readonly Vector3 OpenLook = new Vector3(0.05f, -0.02f, 0.2f), ShutLook = new Vector3(-0.05f, 0, 0.1f);
        /// <summary>The bag, from your eyes (right, up, forward), and where the hand waits before it starts.</summary>
        static readonly Vector3 BagAt = new Vector3(-0.15f, -0.75f, 0.3f), RestAt = new Vector3(-0.12f, -0.5f, 0.35f);
        /// <summary>The forearm's way from a pointing finger, in its grip's frame, as Blender made it (build_thing_grips.py
        /// prints it; Blender x, z, -y). From the key's pinch: about 20 degrees below and left of Blender's (-0.16, -0.06,
        /// -0.98) and under 30 off the key's axis, so at a twist's ends the wrist bends no more than about 35 degrees, and with
        /// your eye a little right of the key the forearm leaves your view low on your own side. How long it is.</summary>
        static readonly Vector3 PinchArm = new Vector3(-0.33f, -0.33f, -0.88f).normalized, PointArm = new Vector3(-0.05f, 0.6f, -0.8f).normalized;
        const float ArmM = 0.3f;
        /// <summary>How much longer your forearm is drawn here (RiggedHand.ForearmLong).</summary>
        const float ClockForearmLong = 1f;
        /// <summary>The door: let go of it this far round, opening (it swings on by itself) and shutting; the hand then drops this far.</summary>
        const float LetGoOpen = 0.45f, LetGoShut = 0.12f, DropM = 0.1f;
        /// <summary>Letting go of the key: the fingers come this far off it.</summary>
        const float RegripOffM = 0.018f;

        /// <summary>Test only: the hand's roll and its forearm's way, made and wanted, in the clock's axes (x right, y up, z into it).</summary>
        public string Seen = "";
        public readonly ClockModel model;
        public readonly WindClockLogic logic;
        readonly WindingClock clock;
        readonly HandsEvents events;
        readonly Transform pinchPalm, pointPalm, keyInHand;
        readonly RiggedHand pinch, point;
        Vector3 from, letGo;
        Quaternion fromTurn;
        Vector3 at;
        Quaternion turn = Quaternion.identity;
        WindClockLogic.Step was;
        bool pointing, started, wasShutting;
        float eyeY, handOff, lastShown = -1;
        int beats;
        /// <summary>The hand comes up to its work at the start (back at it, it may be anywhere in it).</summary>
        float arrive;
        const float ArriveSec = 0.5f;

        public override string Hint
        {
            get
            {
                switch (logic.Now)
                {
                    case WindClockLogic.Step.Wind: return "Hold the mouse button and move the mouse right to wind the clock. It only turns one way; your fingers let go and take the key again every half turn.";
                    case WindClockLogic.Step.Set: return "Now set it: hold the button and move the mouse right or left to push the minute hand round to the time in the guest book, then let go.";
                    case WindClockLogic.Step.Shut: case WindClockLogic.Step.Done: return "The clock is going.";
                    default: return logic.IsWound ? "You put the key away." : "You open the hood's glass door and fit the winding key.";
                }
            }
        }

        public WindClockTask(ClockModel m, HandsEvents e)
        {
            model = m;
            events = e;
            clock = m.Fancy();
            logic = m.Kept ?? new WindClockLogic(Heard, m.Target);
            m.Kept = logic;
            Tool = new GameObject("Hand").transform;
            pinchPalm = new GameObject("Pinch").transform;
            pinchPalm.SetParent(Tool, false);
            pointPalm = new GameObject("Point").transform;
            pointPalm.SetParent(Tool, false);
            keyInHand = WindingClock.Model(pinchPalm);
            if (e.Held != null)
            {
                pinch = e.Held.Work(Tool, Vector3.zero, "windingKey", pinchPalm);
                point = e.Held.Work(Tool, Vector3.zero, BodyPose.Point, pointPalm);
                // Your forearm comes toward your eyes here: drawn twice as long it is twice as thick, a slab across the view.
                if (pinch != null) pinch.ForearmLong = ClockForearmLong;
                if (point != null) point.ForearmLong = ClockForearmLong;
            }
            if (pinch != null) pinch.OwnColours();
            if (point != null) point.OwnColours();
            if (e.Eye != null) eyeY = e.Eye.transform.position.y - clock.Root.position.y;
            was = logic.Now;
            // The hand comes up from your side.
            from = at = FromEye(RestAt);
            fromTurn = turn = KeyTurn(0);
            pointing = logic.Now == WindClockLogic.Step.Set;
            Look();
            Show();
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return false; }

        bool Shutting { get { return logic.Now == WindClockLogic.Step.Shut || logic.Now == WindClockLogic.Step.Done; } }
        float DoorShown { get { return WindingClock.Shown(logic.Door, Shutting); } }
        /// <summary>The key's turn as it is seen: it went in upright.</summary>
        float KeyDeg { get { return KeyStartDeg + (float)logic.Wound; } }

        public override Dictionary<string, object> Shown
        {
            get
            {
                return new Dictionary<string, object>
                {
                    { "door", DoorShown }, { "fitted", logic.In > 0 }, { "grip", logic.Gripping }, { "turn", (double)KeyDeg },
                    { "wound", logic.Wound / WindClockLogic.Full }, { "setting", logic.Setting }, { "minutes", logic.Clock.Minutes },
                };
            }
        }

        /// <summary>Counts up with every step, click and tick: friends are told at once.</summary>
        public override int Beats { get { return beats; } }

        public override void Leave()
        {
            logic.Left();
            if (logic.Done) model.Kept = null;
            clock.SetKey(logic.In > 0, (float)logic.In, KeyDeg);
            if (pinch != null) pinch.Drop();
            if (point != null) point.Drop();
            if (events.Held != null) events.Held.PointAt = null;
            if (events.Lean != null) events.Lean(null);
            if (model.ShowTime != null) model.ShowTime();
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                // The door's creak comes as it moves, not as the hand reaches for it (Update).
                case "door": return;
                case "shut": TaskSounds.Play("clockShut"); return;
                case "click": TaskSounds.Play("chime"); return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        public override void Update(HandsFrame f)
        {
            float dt = (float)f.Dt;
            bool winding = logic.Now == WindClockLogic.Step.Wind, setting = logic.Now == WindClockLogic.Step.Set;
            logic.Update(f.Dt, (winding || setting) && f.Holding, f.DragX);
            if (logic.Now != was) { beats++; Began(); was = logic.Now; }
            if (winding && logic.Regrip > 0 && !regripping) { regripping = true; beats++; }
            if (regripping && logic.Regrip <= 0) regripping = false;
            Show();
            bool atDoor = logic.Now == WindClockLogic.Step.Open;
            if (events.Lean != null) events.Lean(clock.Root.TransformPoint(atDoor ? P(DoorEyeRightM, eyeY, WindingClock.DialZ + DoorEyeOutM) : P(EyeRightM, eyeY, WindingClock.DialZ + EyeOutM)));
            Hand(dt);
            // The torch lights what the hand works on (at the door, the dial: on the glass it only glares).
            if (events.Held != null) events.Held.PointAt = logic.Now == WindClockLogic.Step.Open || Shutting ? clock.Root.TransformPoint(P(0, WindingClock.PivotY, WindingClock.DialZ)) : setting ? clock.MinuteTip(logic.Clock.MinuteDeg, 0.05f) : clock.Handle();
        }
        bool regripping;

        /// <summary>A step begins: the hand sets off from where it is.</summary>
        void Began()
        {
            Look();
            from = at;
            fromTurn = turn;
            started = false;
        }

        /// <summary>The door, the key in the clock and the hands as they are now; the door creaks as it starts to move.</summary>
        void Show()
        {
            float shown = DoorShown;
            bool moving = lastShown >= 0 && shown != lastShown;
            if (moving && (lastShown == 0 || lastShown == 1 || wasShutting != Shutting)) TaskSounds.Play("clockDoor");
            lastShown = shown;
            wasShutting = Shutting;
            clock.SetDoor(shown);
            // In the clock unless the fingers hold it: then the one in your hand is drawn, by its own light.
            bool inHole = logic.In > 0 && (pinch == null || logic.Now == WindClockLogic.Step.Wind && logic.Regrip > 0);
            clock.SetKey(inHole, (float)logic.In, KeyDeg);
            model.SetHands(logic.Clock.MinuteDeg, logic.Clock.HourDeg);
        }

        Vector3 FromEye(Vector3 v)
        {
            var eye = events.Eye != null ? events.Eye.transform.position : clock.Root.TransformPoint(P(EyeRightM, 1.6, WindingClock.DialZ + EyeOutM));
            // Right, up and forward as you face the dial (its front is three's +z).
            return eye + clock.Root.TransformDirection(P(v.x, v.y, -v.z));
        }

        Quaternion KeyTurn(float deg) { return clock.KeyTurn(deg); }
        Quaternion DoorTurn { get { return clock.DoorTurn; } }
        Quaternion PointTurn { get { return clock.PointTurn; } }
        const float KeyStartDeg = WindingClock.KeyStartDeg;

        /// <summary>Turn to what the hand works on: the door as it opens or shuts, the dial for the rest.</summary>
        void Look()
        {
            if (events.Face == null) return;
            var look = logic.Now == WindClockLogic.Step.Open ? OpenLook : Shutting ? ShutLook : Vector3.zero;
            events.Face(clock.Root.TransformPoint(P(look.x, WindingClock.PivotY + look.y, WindingClock.DialZ + look.z)));
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        void Go(Vector3 to, Quaternion toTurn, float t)
        {
            float e = Ease(t);
            at = Vector3.Lerp(from, to, e);
            turn = Quaternion.Slerp(fromTurn, toTurn, e);
        }

        void Hand(float dt)
        {
            // The hand's turn: the key's, less the half turns it has let go of (the handle looks the same each half turn).
            float bag = (float)logic.Bag, k = KeyStartDeg + (float)logic.Twist, twist = (float)HandsConfig.N("windClock", "twistDeg");
            bool keyShown = false;
            switch (logic.Now)
            {
                case WindClockLogic.Step.Open:
                {
                    pointing = false;
                    float reach = (float)logic.Door / WindingClock.ReachShare, open = DoorShown;
                    if (reach < 1) Go(clock.DoorEdge, DoorTurn, reach);
                    else if (open < LetGoOpen) { at = clock.DoorEdge; turn = DoorTurn; letGo = at; }
                    else { at = letGo + Vector3.down * DropM * Ease((open - LetGoOpen) / (1 - LetGoOpen)); }
                    break;
                }
                case WindClockLogic.Step.FromBag:
                    if (bag < 0.5f) Go(FromEye(BagAt), KeyTurn(k), bag / 0.5f);
                    else
                    {
                        if (!started) { started = true; from = FromEye(BagAt); fromTurn = KeyTurn(k); }
                        Go(clock.Handle(0), KeyTurn(k), (bag - 0.5f) / 0.5f);
                        keyShown = true;
                    }
                    break;
                case WindClockLogic.Step.Fit:
                case WindClockLogic.Step.Unfit:
                    at = clock.Handle((float)logic.In);
                    turn = KeyTurn(k);
                    keyShown = true;
                    break;
                case WindClockLogic.Step.Wind:
                    if (logic.Regrip > 0)
                    {
                        // Off the key, back half a turn, and on again.
                        float r = 1 - (float)(logic.Regrip / HandsConfig.N("windClock", "regripSec"));
                        at = clock.Handle() - clock.Into * RegripOffM * Mathf.Sin(Mathf.PI * r);
                        turn = KeyTurn(k - twist * Ease(r));
                    }
                    else
                    {
                        at = clock.Handle();
                        turn = KeyTurn(k);
                        keyShown = true;
                    }
                    break;
                case WindClockLogic.Step.ToBag:
                    if (bag < 0.5f) { Go(FromEye(BagAt), KeyTurn(k), bag / 0.5f); keyShown = true; }
                    else
                    {
                        // Down at the bag the fingers let the key go and the first finger comes up for the hands.
                        if (!started) { started = true; from = FromEye(BagAt); fromTurn = PointTurn; pointing = true; }
                        Go(Pad(), PointTurn, (bag - 0.5f) / 0.5f);
                    }
                    break;
                case WindClockLogic.Step.Set:
                    pointing = true;
                    at = Pad();
                    turn = PointTurn;
                    break;
                case WindClockLogic.Step.Shut:
                case WindClockLogic.Step.Done:
                {
                    float s = 1 - (float)logic.Door, open = DoorShown;
                    if (s < WindingClock.AwayShare) Go(FromEye(BagAt), fromTurn, s / WindingClock.AwayShare);
                    else if (s < WindingClock.AwayShare + WindingClock.BackShare)
                    {
                        // The pinch again, to swing the door shut.
                        if (!started) { started = true; from = FromEye(BagAt); fromTurn = DoorTurn; pointing = false; }
                        Go(clock.DoorEdge, DoorTurn, (s - WindingClock.AwayShare) / WindingClock.BackShare);
                    }
                    else if (open > LetGoShut) { at = clock.DoorEdge; turn = DoorTurn; letGo = at; }
                    else at = letGo + Vector3.down * DropM * Ease(1 - open / LetGoShut);
                    break;
                }
            }
            arrive = Mathf.Min(1, arrive + dt / ArriveSec);
            if (arrive < 1)
            {
                at = Vector3.Lerp(FromEye(RestAt), at, Ease(arrive));
                turn = Quaternion.Slerp(KeyTurn(0), turn, Ease(arrive));
            }
            pinchPalm.gameObject.SetActive(!pointing);
            pointPalm.gameObject.SetActive(pointing);
            if (keyInHand != null) keyInHand.gameObject.SetActive(keyShown && !pointing);
            if (events.Eye == null || Tool.parent == null) return;
            var palm = pointing ? pointPalm : pinchPalm;
            var hand = pointing ? point : pinch;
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
                // The forearm comes the way the grip was made for, so the wrist stays nearly straight (as far as RiggedHand lets it bend).
                // With the key the elbow stays put, low on your own side: on the clock the forearm lies nearly along the key,
                // and turning it is the forearm rolling about its own length, as yours does turning a key.
                bool onKey = !pointing && logic.Now != WindClockLogic.Step.Open && !Shutting;
                var arm = pointing ? PointArm : PinchArm;
                var elbow = at + (onKey ? KeyTurn(0) : turn) * arm * ArmM;
                hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(elbow)));
                var r = clock.Root;
                System.Func<Vector3, string> local = v => { var l = r.InverseTransformDirection(v.normalized); return "(" + l.x.ToString("0.00") + " " + l.y.ToString("0.00") + " " + l.z.ToString("0.00") + ")"; };
                Seen = logic.Now + " roll " + (KeyStartDeg + (float)logic.Twist).ToString("0") + " made " + local(turn * arm) + " wanted " + local(elbow - at) + " rig made " + local(eye.TransformDirection(Tool.InverseTransformDirection(hand.MadeWay))) + " rig wanted " + local(eye.TransformDirection(Tool.InverseTransformDirection(hand.WantedWay)));
            }
        }

        /// <summary>Where the first finger's pad lies on the minute hand now.</summary>
        Vector3 Pad() { return clock.Pad(logic.Clock.MinuteDeg); }
    }
}

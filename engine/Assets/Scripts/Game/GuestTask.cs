using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The guest who isn't there (N7, GDD 26.18): in Guest Room 3 your hand takes your camera from the bag and raises it to
    /// your eye, and the viewfinder comes up. Only through it a guest stands in the room: pale, see-through, one of the
    /// players' own figures, at one of the room's spots, watching you. Turn to it, near enough, and hold still: it comes
    /// into focus (it grows clearer). Click: the flash. Focused, the photograph is taken and it is gone, to stand somewhere
    /// else; not, the plate is wasted and the flash is a noise the ghost hears. Before the last photograph it is behind you,
    /// and framed it may come at you. The plates are the task's own: none of your shots is spent. The rules are GuestLogic's.
    /// </summary>
    public class GuestTask : HandsTask
    {
        /// <summary>Where the camera rests in your hand below your eyes, and where it is at your eye (from your eyes: right,
        /// up, forward), where it is last drawn as it comes up, and how far up it is then: from there you see through it.</summary>
        static readonly Vector3 RestAt = new Vector3(-0.05f, -0.15f, 0.32f), EyeAt = new Vector3(-0.02f, -0.08f, 0.22f);
        /// <summary>At rest the camera is tipped forward this far (its top and lens toward you), level at your eye.</summary>
        const float RestTipDeg = 30;
        const float SeeThroughAt = 0.8f;
        /// <summary>The forearm from the hand: down, back and out to your left side (from your eyes), this long.</summary>
        static readonly Vector3 ArmWay = new Vector3(-0.25f, -0.75f, -0.6f);
        const float ArmM = 0.3f;
        /// <summary>The guest: how tall, how pale (see-through at rest, clearer in focus), and where its eyes look from.</summary>
        public const float ChestM = 1.25f;
        const float GuestHeightM = 1.68f, ClearAlpha = 0.28f, FocusAlpha = 0.55f, LungeStopM = 0.45f;
        static readonly Color Pale = new Color(0.78f, 0.84f, 0.9f);
        const float GlowShare = 0.3f;
        /// <summary>Behind you it stands no nearer than this, with room for its body (half as wide, this far past it) clear
        /// of walls and furniture at its knees and its head.</summary>
        const float BehindLeastM = 0.7f, BehindStepM = 0.1f, BodyHalfM = 0.28f, BodyPastM = 0.3f, KneeM = 0.45f, HeadM = 1.5f;

        public readonly GuestModel model;
        public readonly GuestLogic logic;
        readonly HandsEvents events;
        readonly Transform palm, cameraThing;
        readonly RiggedHand hand;
        CharacterBody guest;
        Material guestMat;
        Vector3 behindAt;
        int beats, spotWas = -99;
        bool wasHolding, viewing, lungeHeld;
        GuestLogic.Step was;

        /// <summary>Where the guest is, in the world (on the floor), and how far it has come at you.</summary>
        public Vector3 GuestAt { get; private set; }
        /// <summary>For a test: how far the guest is from the middle of the frame (degrees) and how far off (m) just now.</summary>
        public double OffDeg { get; private set; } = 180;
        public double DistM { get; private set; }

        public override string Hint
        {
            get
            {
                string count = " (" + logic.Shots + " of " + GuestLogic.ShotsNeeded + ")";
                switch (logic.Now)
                {
                    case GuestLogic.Step.Raise: return "You raise your camera to your eye.";
                    case GuestLogic.Step.Look:
                        if (logic.Spot < 0 && !logic.SeenBehind) return "It is not where it was. Look for it" + count + ".";
                        if (logic.Focus >= 1) return "In focus: click to take it" + count + ".";
                        return "Through the camera, find the guest who isn't there. Turn to it, near enough, and hold still until it comes clear; then click" + count + ".";
                    case GuestLogic.Step.Gone: return "It is gone. Look for it again" + count + ".";
                    case GuestLogic.Step.Lower: return "You lower the camera.";
                    default: return "You have photographed the guest.";
                }
            }
        }

        public GuestTask(GuestModel m, HandsEvents e)
        {
            model = m;
            events = e;
            logic = m.Kept ?? new GuestLogic(Heard, m.Spots.Count, UnityEngine.Random.Range(0, int.MaxValue));
            logic.Rehear(Heard);
            m.Kept = logic;
            Tool = new GameObject("Hand").transform;
            palm = new GameObject("Camera grip").transform;
            palm.SetParent(Tool, false);
            cameraThing = Things.Make("camera").transform;
            cameraThing.SetParent(palm, false);
            if (e.Held != null)
            {
                hand = e.Held.Work(Tool, Vector3.zero, "camera", palm);
                if (hand != null) hand.OwnColours();
            }
            // Its figure: one of the players' own, not yours, pale and see-through.
            string mine = e.Character != null ? e.Character() : null;
            var pick = new List<string> { "priest", "journalist", "nurse", "student", "detective", "photographer", "mechanic", "caretaker" };
            pick.Remove(mine ?? "");
            guest = CharacterBody.Make(pick[(m.Id ?? "").Length % pick.Count], HauntedQuality.Current == HauntedQuality.Level.Low, GuestHeightM);
            if (guest != null)
            {
                guestMat = Mat(Pale, Look.Clear, ClearAlpha);
                // A faint glow of its own, so no part of it (the hair, a face turned from your torch) goes black.
                guestMat.EnableKeyword("_EMISSION");
                guestMat.SetColor("_EmissionColor", Pale * GlowShare);
                foreach (var r in guest.Root.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = guestMat;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                guest.Root.SetActive(false);
            }
            was = logic.Now;
            Show(0);
        }

        public override bool Done { get { return logic.Done; } }
        public override bool HandsShown { get { return true; } }
        public override bool CanHold(string part) { return false; }
        public override bool Glows(string part) { return false; }
        public override int Beats { get { return beats; } }

        public override Dictionary<string, object> Shown
        {
            get
            {
                return new Dictionary<string, object>
                {
                    { "lens", logic.Lens }, { "step", (int)logic.Now }, { "shots", logic.Shots }, { "flashes", logic.Flashes },
                    { "focus", logic.Focus }, { "start", logic.Start },
                };
            }
        }

        public override void Leave()
        {
            logic.Left();
            if (events.Viewfinder != null) events.Viewfinder(false);
            if (hand != null) hand.Drop();
            if (guest != null) guest.Destroy();
            guest = null;
        }

        void Heard(string kind, int pitch)
        {
            beats++;
            switch (kind)
            {
                case "shutter": TaskSounds.Play("guestShutter"); if (events.Flash != null) events.Flash(); return;
                // A plate wasted: the flash went off at nothing, and the ghost hears it.
                case "wasted": if (events.Noise != null) events.Noise(); return;
                case "focused": TaskSounds.Play("guestFocus"); return;
                case "taken": case "lastTaken": TaskSounds.Play("guestPlate"); return;
                case "there": TaskSounds.Play("guestThere"); return;
                // Scares as the night allows (a hunt, a meeting or a scare just now holds them back): the sting of it behind
                // you, and its coming at you, which otherwise it does not.
                case "behind": if (Scare()) TaskSounds.Play("mirrorSting"); return;
                case "lunge":
                    lungeHeld = !Scare();
                    if (lungeHeld) return;
                    TaskSounds.Play("sting");
                    if (events.Shake != null) events.Shake(0.4f, 0.02f);
                    return;
                default: TaskSounds.Play(kind, pitch); return;
            }
        }

        bool Scare()
        {
            if (events.AlwaysScare) return true;
            return (events.MayScare == null || events.MayScare()) && (events.TakeScare == null || events.TakeScare());
        }

        public override void Update(HandsFrame f)
        {
            bool click = f.Holding && !wasHolding && viewing;
            wasHolding = f.Holding;
            Measure(f.Ray);
            logic.Update(f.Dt, click, OffDeg, DistM, f.LookSpeed);
            // Where it stands after this frame (it may have gone to another spot).
            Measure(f.Ray);
            if (logic.Now != was) { beats++; was = logic.Now; }
            Show((float)f.Dt);
        }

        public override void LateUpdate(float dt) { if (guest != null && guest.Root.activeSelf) guest.AfterAnimation(); }

        /// <summary>Where the guest stands now, and how far it is off the middle of your frame.</summary>
        void Measure(Ray ray)
        {
            var eye = events.Eye != null ? events.Eye.transform : null;
            if (eye == null) return;
            if (logic.Spot != spotWas)
            {
                spotWas = logic.Spot;
                // Behind you: lastM back from where you stand, the way you face as it goes there.
                var back = Vector3.ProjectOnPlane(-eye.forward, Vector3.up).normalized;
                behindAt = new Vector3(eye.position.x, events.FloorY != null ? events.FloorY() : eye.position.y - 1.55f, eye.position.z) + back * Behind(back);
                if (logic.Spot < 0) Debug.Log("Guest: behind you, " + (new Vector2(behindAt.x - eye.position.x, behindAt.z - eye.position.z).magnitude).ToString("0.00") + " m back");
            }
            var at = logic.Spot >= 0 && logic.Spot < model.Spots.Count ? model.Spots[logic.Spot] : behindAt;
            if (logic.Lunge < 0) lungeHeld = false;
            if (logic.Lunge >= 0 && !lungeHeld)
            {
                // It comes at you: from where it stood almost to your face.
                var to = new Vector3(eye.position.x, at.y, eye.position.z);
                float k = (float)logic.Lunge;
                at = Vector3.Lerp(at, to + (at - to).normalized * LungeStopM, k * k * (3 - 2 * k));
            }
            GuestAt = at;
            var chest = at + Vector3.up * ChestM;
            var d = chest - ray.origin;
            OffDeg = Vector3.Angle(ray.direction, d);
            DistM = new Vector2(d.x, d.z).magnitude;
        }

        /// <summary>How far behind you it stands: lastM, or nearer where a wall or furniture is in the way.</summary>
        float Behind(Vector3 back)
        {
            float far = (float)GuestLogic.N("lastM");
            if (events.ClearFromMe == null) return far;
            var side = Vector3.Cross(Vector3.up, back) * BodyHalfM;
            for (float d = far; d > BehindLeastM; d -= BehindStepM)
            {
                var to = back * (d + BodyPastM);
                bool clear = true;
                foreach (var h in new[] { KneeM, HeadM })
                    foreach (var s in new[] { -1, 0, 1 })
                        clear &= events.ClearFromMe(to + side * s, h);
                if (clear) return d;
            }
            return BehindLeastM;
        }

        void Show(float dt)
        {
            // The camera from your hand to your eye, and back; at your eye you see through it.
            float lens = (float)logic.Lens, e = lens * lens * (3 - 2 * lens);
            bool see = lens >= SeeThroughAt && logic.Now != GuestLogic.Step.Done;
            if (see != viewing) { viewing = see; if (events.Viewfinder != null) events.Viewfinder(see); }
            palm.gameObject.SetActive(!see);
            // The guest: only through the lens, while it is there, facing you; clearer as the lens finds it.
            if (guest != null)
            {
                bool there = see && (logic.Now == GuestLogic.Step.Look || logic.Now == GuestLogic.Step.Gone && logic.Flash >= 0);
                if (guest.Root.activeSelf != there)
                {
                    guest.Root.SetActive(there);
                    // It stands as anyone waiting stands (the players' own idle), from the start each time it is seen.
                    if (there && guest.Animation != null && guest.Animation.GetClip("idle") != null) guest.Animation.Play("idle");
                }
                if (there && events.Eye != null)
                {
                    var eyeAt = events.Eye.transform.position;
                    guest.Root.transform.position = GuestAt;
                    var face = new Vector3(eyeAt.x - GuestAt.x, 0, eyeAt.z - GuestAt.z);
                    if (face.sqrMagnitude > 1e-4f) guest.Root.transform.rotation = Quaternion.LookRotation(face);
                    var c = Pale;
                    c.a = Mathf.Lerp(ClearAlpha, FocusAlpha, (float)logic.Focus);
                    guestMat.color = c;
                }
            }
            if (events.Eye == null || Tool.parent == null) return;
            var eye = events.Eye.transform;
            var at = Vector3.Lerp(eye.TransformPoint(RestAt), eye.TransformPoint(EyeAt), e);
            var turn = Quaternion.Slerp(eye.rotation * Quaternion.Euler(RestTipDeg, 0, 0), eye.rotation, e);
            float scale = Mathf.Tan(HauntedHeld.HeldFovDeg * Mathf.Deg2Rad / 2) / Mathf.Tan(events.Eye.fieldOfView * Mathf.Deg2Rad / 2);
            Tool.localPosition = Vector3.zero;
            Tool.localRotation = Quaternion.identity;
            Tool.localScale = new Vector3(scale, scale, 1);
            palm.localPosition = eye.InverseTransformPoint(at);
            palm.localRotation = Quaternion.Inverse(eye.rotation) * turn;
            if (hand != null) hand.Forearm(Tool.TransformPoint(eye.InverseTransformPoint(at + eye.rotation * ArmWay.normalized * ArmM)));
        }
    }
}

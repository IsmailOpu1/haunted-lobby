using System.Collections.Generic;
using System.Linq;
using Haunted.Game;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>BodyCheck's M2 part: everything the left hand carries and does, a start, and feet that stand another way.</summary>
    public static partial class BodyCheck
    {
        static readonly string[] Others = { "salt", "camera", "relic" };

        static void MakeThings(Subject s)
        {
            Shapes.Load(Resources.Load<Material>("Materials/GreyBox"));
            s.Things["lighter"] = s.Lighter.Root.gameObject;
            foreach (var kind in Others)
            {
                s.Things[kind] = Haunted.Game.Things.Make(kind);
                s.Things[kind].transform.SetParent(s.Pose.PlaceOf(kind), false);
            }
            ShowThing(s);
        }

        static void ShowThing(Subject s) { foreach (var kv in s.Things) kv.Value.SetActive(kv.Key == s.Pose.InHand); }

        /// <summary>The corners and middles of what is in the hand: none of it may be in the body.</summary>
        static void ThingPoints(Subject s, List<(string, Vector3)> points)
        {
            string kind = s.Pose.InHand;
            if (kind == "") return;
            var place = s.Pose.PlaceOf(kind);
            if (kind == "lighter") { foreach (float y in new[] { 0, 0.03f, 0.058f }) points.Add(("lighter", place.TransformPoint(0, y * Lighter.InHandScale, 0))); return; }
            var half = Grasp.Of(kind).Half * 0.95f;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        if (Mathf.Abs(x) + Mathf.Abs(y) + Mathf.Abs(z) != 2)
                            points.Add((kind, place.TransformPoint(Vector3.Scale(half, Grasp.Of(kind).Round && x != 0 && z != 0 ? new Vector3(x * 0.7f, y, z * 0.7f) : new Vector3(x, y, z)))));
        }

        static BodyPose.Wanted Holding(Subject s, string kind, float pitch)
        {
            var w = Want(s, pitch, true, false);
            w.Thing = kind;
            return w;
        }

        static void Must(Subject s, string what, System.Action a)
        {
            quiet = true;
            quietFails = 0;
            a();
            quiet = false;
            if (quietFails > 0) return;
            fails++;
            Debug.Log("FAIL the checker let through: " + what + ", " + s.Who);
        }

        /// <summary>Mistakes put in on purpose: each must be caught.</summary>
        static void TrustHands(Subject s)
        {
            foreach (var kind in Others)
            {
                var place = s.Pose.PlaceOf(kind);
                Settle(s, "idle", 0.1f, Holding(s, kind, 0));
                var was = place.localPosition;
                place.position = s.P("LeftHandMiddle2");
                Must(s, "fingers through the " + kind, () => Grip(s, kind, "mistake"));
                place.localPosition = was;
                place.position += Vector3.up * 0.2f;
                Must(s, "a " + kind + " that floats", () => Grip(s, kind, "mistake"));
                place.localPosition = was;
                if (s.Low) continue;
                place.position = s.P("Spine1") + Vector3.forward * 0.05f;
                Must(s, "a " + kind + " in the body", () => Inside(s, "mistake", false, true));
                place.localPosition = was;
            }
            // A hand that jumps from one place to another between two frames.
            Settle(s, "idle", 0.1f, Holding(s, "lighter", 0));
            var m = new Motion(s);
            m.Step("idle", 0.1f, Holding(s, "lighter", 0), 9999, "mistake");
            s.B["LeftArm"].localRotation *= Quaternion.Euler(0, 0, 20);
            Must(s, "an arm that jumps", () => m.Speeds(GestureMost, "mistake"));
        }

        /// <summary>The most any joint turns on its own in a movement (degrees a second), and in a start.</summary>
        const float GestureMost = 1000, StartMost = 1100;

        /// <summary>The fingers lie on the thing: none well inside it, and enough of them at it.</summary>
        static void Grip(Subject s, string kind, string where)
        {
            var place = s.Pose.PlaceOf(kind);
            var shape = Grasp.Of(kind);
            float deepest = 0;
            int touching = 0;
            string which = "";
            foreach (var f in Digits)
            {
                float near = 9;
                for (int j = 2; j <= 3; j++)
                    for (int k = 0; k <= 4; k++)
                    {
                        float off = Grasp.Off(shape, place.InverseTransformPoint(Vector3.Lerp(s.P("LeftHand" + f + j), s.P("LeftHand" + f + (j + 1)), k / 4f)));
                        near = Mathf.Min(near, off);
                        if (off < -deepest) { deepest = -off; which = f + j; }
                    }
                if (near < 0.02f) touching++;
            }
            Limit("finger in the " + kind + " (mm)", deepest * 1000, 6, s.Who + ", " + where + " " + which);
            Limit("fingers off the " + kind, 5 - touching, 2, s.Who + ", " + where);
        }

        /// <summary>One frame after another, the speed of every joint over what the clip itself does.</summary>
        class Motion
        {
            readonly Subject s;
            readonly Dictionary<string, Quaternion> last = new Dictionary<string, Quaternion>(), plain = new Dictionary<string, Quaternion>();
            readonly Dictionary<string, float> speeds = new Dictionary<string, float>();
            public Motion(Subject s) { this.s = s; }

            public void Step(string clip, float share, BodyPose.Wanted w, float most, string where)
            {
                Clip(s, clip, share);
                foreach (var b in Watched)
                {
                    speeds[b] = plain.TryGetValue(b, out var was) ? Quaternion.Angle(was, s.B[b].localRotation) * 60 : 0;
                    plain[b] = s.B[b].localRotation;
                }
                s.Pose.Apply(w, 1 / 60f);
                s.Pose.Hand.Tell();
                ShowThing(s);
                Speeds(most, where);
            }

            public void Speeds(float most, string where)
            {
                foreach (var b in Watched)
                {
                    if (most < 9999 && last.TryGetValue(b, out var was) && !b.Contains("Thumb1") && !b.Contains("Index"))
                        Limit("gesture: speed of " + b + " (deg/s)", Mathf.Max(0, Quaternion.Angle(was, s.B[b].localRotation) * 60 - speeds[b]), most, s.Who + ", " + where);
                    last[b] = s.B[b].localRotation;
                }
            }
        }

        static void Wrists(Subject s, string where)
        {
            foreach (var side in new[] { "Left", "Right" })
            {
                MeasureWrist(s, side, out float flex, out float bend);
                Limit("gesture: wrist bent", Mathf.Abs(flex - s.RestAngle[side + "flex"]), 62, s.Who + ", " + where + " " + side);
                Limit("gesture: wrist sideways", Mathf.Abs(bend - s.RestAngle[side + "bend"]), 36, s.Who + ", " + where + " " + side);
            }
        }

        /// <summary>A movement from its first frame to its last: how fast, whether a person could, and whether anything goes into the body.</summary>
        static void Play(Subject s, string where, string clip, float seconds, BodyPose.Wanted w, System.Action start, float most, System.Func<float, BodyPose.Wanted, BodyPose.Wanted> change = null)
        {
            var m = new Motion(s);
            s.Pose.Snap(w);
            for (int i = 0; i < 45; i++) m.Step(clip, 0.2f, w, 9999, where);
            start();
            for (int i = 0; i < seconds * 60; i++)
            {
                if (change != null) w = change(i / 60f, w);
                string at = where + " at " + F(i / 60f);
                m.Step(clip, 0.2f, w, recording != null ? 9999 : most, at);
                if (recording != null) { if (i % 2 == 0) recording.Frame(where, i / 60f); continue; }
                Joints(s, at, false, false, false, false);
                Wrists(s, at);
                if (!s.Low && i % 6 == 0) Inside(s, at, true, s.Pose.Hand.Share > 0.2f, 1);
            }
        }

        static void Hands(Subject s)
        {
            foreach (var kind in Others)
            {
                foreach (var (clip, share) in Phases)
                    foreach (float pitch in new[] { -60f, 0f, 60f })
                    {
                        string where = kind + ", " + clip + " " + F(share) + ", looking " + F(pitch);
                        Settle(s, clip, share, Holding(s, kind, pitch));
                        Joints(s, where, true, false, true, true);
                        // The forearm goes ahead, not out from the elbow like a wing.
                        var fore = Quaternion.Inverse(s.Faces) * (s.P("LeftHand") - s.P("LeftForeArm"));
                        Limit("forearm out to the side", Mathf.Atan2(-fore.x, new Vector2(fore.y, fore.z).magnitude) * Mathf.Rad2Deg, s.Who.StartsWith("photographer") ? 18 : 12, s.Who + ", " + where);
                        Limit(kind + " tilted (deg)", Vector3.Angle(s.Pose.PlaceOf(kind).up, Vector3.up), kind == "camera" ? 40 : 25, s.Who + ", " + where);
                        if (!s.Low) Inside(s, where, true, true, 1);
                    }
                Grip(s, kind, "carried");
            }
            foreach (float pitch in new[] { -50f, -25f, 0f, 25f, 50f })
                foreach (var clip in new[] { "idle", "crouch-idle", "walk" })
                {
                    string where = "camera at the eye, " + clip + ", looking " + F(pitch);
                    var w = Holding(s, "camera", pitch);
                    w.Aim = true;
                    Settle(s, clip, 0.2f, w);
                    Joints(s, where, true, false, true, true);
                    var place = s.Pose.PlaceOf("camera");
                    var eye = s.P("Head") + (s.P("HeadTop_End") - s.P("Head")) * 0.4f;
                    Limit("camera from the face (cm)", Vector3.Distance(place.position, eye) * 100, 30, s.Who + ", " + where);
                    Limit("camera off the look (deg)", Vector3.Angle(place.forward, Quaternion.Euler(-pitch, 0, 0) * Vector3.forward), (Mathf.Abs(pitch) > 40 ? 36 : 26) + (s.Who.StartsWith("priest") ? 5 : 0), s.Who + ", " + where);
                    if (!s.Low) Inside(s, where, true, true, 1);
                }
            foreach (float far in new[] { 0.1f, 0.3f, 0.5f, 0.75f, 1f })
                foreach (var clip in new[] { "idle", "crouch-idle" })
                {
                    string where = "pouring " + F(far * 100) + ", " + clip;
                    var w = Holding(s, "salt", -20);
                    w.Pour = far;
                    Settle(s, clip, 0.2f, w);
                    Joints(s, where, true, false, true, true);
                    if (far > 0.3f) Limit("jar not turned down (deg)", Vector3.Angle(s.Pose.PlaceOf("salt").up, Vector3.down), 85, s.Who + ", " + where);
                    if (!s.Low) Inside(s, where, true, true);
                }
            foreach (float side in new[] { -0.2f, 0, 0.2f })
            {
                string where = "placing a relic, " + F(side * 100) + " aside";
                var w = Holding(s, "relic", 0);
                w.Place = true;
                w.PlaceAt = new Vector3(side, 1.3f, 0.5f);
                Settle(s, "idle", 0.2f, w);
                Joints(s, where, true, false, true, true);
                Limit("relic from its slot (cm)", Vector3.Distance(s.Pose.PlaceOf("relic").position, w.PlaceAt) * 100, 15, s.Who + ", " + where);
                if (!s.Low) Inside(s, where, true, true);
            }
            Gestures(s);
            Turned(s);
            if (pictures && !s.Low) HandPictures(s);
        }

        /// <summary>Every movement of the hands, played from its first frame to its last.</summary>
        static void Gestures(Subject s)
        {
            var none = Want(s, 0, true, false);
            foreach (var kind in BodyPose.Kinds)
                foreach (var (name, high, clip) in new[] { ("the floor", 0.05f, "crouch-idle"), ("a table", 0.79f, "idle"), ("a shelf", 1.5f, "idle") })
                    foreach (float side in new[] { -0.15f, 0.12f })
                    {
                        if (kind != "lighter" && side > 0) continue;
                        var at = new Vector3(side, high, 0.46f);
                        float sec = high < 0.5f ? 0.62f : 0.42f, off = 9;
                        s.Pose.Hand.Took = k => { if (k != "") off = Vector3.Distance(s.Pose.PlaceOf(kind).position, at); };
                        Play(s, "takes the " + kind + " from " + name, clip, 2.2f, none, () => s.Pose.Hand.Take(kind, at, sec), GestureMost);
                        s.Pose.Hand.Took = k => { };
                        Limit("hand from what it takes (cm)", off * 100, 28, s.Who + ", " + kind + " from " + name + " " + F(side * 100));
                    }
            foreach (var kind in BodyPose.Kinds)
            {
                var with = Holding(s, kind, 0);
                var between = new Vector3(0, 1.06f, 0.52f);
                Play(s, "gives the " + kind, "idle", 1.6f, with, () => s.Pose.Hand.Give(kind, between, 0.54f), GestureMost, (t, w) => { w.Thing = ""; return w; });
                Play(s, "is given the " + kind, "idle", 1.6f, none, () => s.Pose.Hand.Receive(kind, between, 0.56f), GestureMost);
                Play(s, "drops the " + kind, "idle", 1.2f, with, () => s.Pose.Hand.Drop(kind), GestureMost, (t, w) => { w.Thing = ""; return w; });
                Play(s, "bags the " + kind + " and takes it out", "walk", 3f, with, () => { }, GestureMost, (t, w) => { w.Thing = t < 1.5f ? "" : kind; return w; });
            }
            Play(s, "one thing after another", "idle", 6, none, () => { }, GestureMost, (t, w) => { w.Thing = t < 1 ? "lighter" : t < 2 ? "camera" : t < 3 ? "relic" : t < 4 ? "salt" : t < 4.3f ? "camera" : t < 4.5f ? "lighter" : ""; return w; });
            Play(s, "camera up and down", "idle", 3, Holding(s, "camera", 0), () => { }, GestureMost, (t, w) => { w.Aim = t > 0.3f && t < 1.6f; return w; });
            Play(s, "pours", "idle", 2, Holding(s, "salt", -10), () => { }, GestureMost, (t, w) => { w.Pour = t > 0.2f && t < 1.2f ? t - 0.2f : -1; return w; });
            foreach (var kind in new[] { "", "lighter", "camera" })
                foreach (float from in new[] { -1f, 0, 1 })
                    foreach (bool shield in new[] { false, true })
                        foreach (var clip in new[] { "idle", "crouch-idle" })
                            Play(s, "starts" + (shield ? ", shielding" : "") + ", " + kind + ", " + clip, clip, 1.8f, Holding(s, kind, 0), () => s.Pose.Scare(1, from, shield, 0), StartMost);
        }

        static void Turned(Subject s)
        {
            // Feet that stand another way than they look.
            foreach (float off in new[] { -46f, -25, 25, 46 })
                foreach (var clip in new[] { "idle", "walk", "crouch-idle", "crouch-walk" })
                    foreach (var kind in new[] { "", "lighter", "camera" })
                        foreach (float pitch in new[] { -50f, 0, 50 })
                        {
                            string where = "feet " + F(off) + ", " + clip + ", " + kind + ", looking " + F(pitch);
                            s.Body.Root.transform.rotation = Quaternion.Euler(0, off, 0);
                            Settle(s, clip, 0.3f, Holding(s, kind, pitch));
                            Joints(s, where, true, kind == "lighter", true, kind != "");
                            var look = s.B["Head"].rotation * Vector3.forward;
                            if (pitch == 0) Limit("head off the look, feet turned (deg)", Mathf.Abs(Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg), 30, s.Who + ", " + where);
                            if (!s.Low) Inside(s, where, true, kind != "", 1);
                        }
            s.Body.Root.transform.rotation = Quaternion.identity;
        }

        static void HandPictures(Subject s)
        {
            var aim = Holding(s, "camera", 0);
            aim.Aim = true;
            var pour = Holding(s, "salt", -20);
            pour.Pour = 0.5f;
            var place = Holding(s, "relic", 0);
            place.Place = true;
            place.PlaceAt = new Vector3(0, 1.3f, 0.5f);
            var none = Want(s, -20, true, false);
            void Run(BodyPose.Wanted w, string clip, float seconds)
            {
                for (int i = 0; i < seconds * 60; i++) { Clip(s, clip, 0.2f); s.Pose.Apply(w, 1 / 60f); }
                ShowThing(s);
            }
            void From(BodyPose.Wanted w, string clip) { s.Pose.Snap(w); Run(w, clip, 1); }
            var rows = new List<System.Action>
            {
                () => Settle(s, "idle", 0.1f, Holding(s, "salt", 0)),
                () => Settle(s, "idle", 0.1f, Holding(s, "camera", 0)),
                () => Settle(s, "idle", 0.1f, Holding(s, "relic", 0)),
                () => Settle(s, "idle", 0.1f, aim),
                () => Settle(s, "idle", 0.1f, pour),
                () => Settle(s, "idle", 0.1f, place),
                () => { From(none, "crouch-idle"); s.Pose.Hand.Take("lighter", new Vector3(-0.1f, 0.05f, 0.52f), 0.62f); Run(none, "crouch-idle", 0.65f); },
                () => { From(none, "idle"); s.Pose.Hand.Take("salt", new Vector3(-0.1f, 0.91f, 0.52f), 0.42f); Run(none, "idle", 0.45f); },
                () => { var w = Holding(s, "lighter", 0); From(w, "idle"); s.Pose.Hand.Give("lighter", new Vector3(0, 1.06f, 0.52f), 0.54f); Run(w, "idle", 0.52f); },
                () => { var w = Holding(s, "lighter", 0); From(w, "idle"); w.Thing = ""; Run(w, "idle", 0.32f); },
                () => { var w = Holding(s, "lighter", 0); From(w, "idle"); s.Pose.Scare(1, 1, false, 0); Run(w, "idle", 0.15f); },
                () => { From(none, "idle"); s.Pose.Scare(1, 0, true, 0); Run(none, "idle", 0.4f); },
            };
            for (int third = 0; third < 3; third++)
            {
                var sheet = new Texture2D(W * 4, H * 4, TextureFormat.RGB24, false);
                for (int i = 0; i < 4; i++)
                {
                    rows[third * 4 + i]();
                    var b = Bake(s);
                    int x = 0;
                    foreach (var from in new[] { new Vector3(0.1f, 0.05f, 1), new Vector3(1, 0.1f, 0.15f), new Vector3(-1, 0.1f, 0.15f) })
                        sheet.SetPixels(W * x++, H * (3 - i), W, H, Shot(new Vector3(0, 0.93f, 0.12f), from, 2.05f, 4));
                    string kind = s.Pose.InHand;
                    var at = kind != "" ? s.Pose.PlaceOf(kind).position : s.P("LeftHand");
                    sheet.SetPixels(W * x, H * (3 - i), W, H, Shot(at, new Vector3(-0.5f, 0.35f, 1), 0.42f, 0.6f));
                    Unbake(s, b);
                }
                Save(sheet, s.Id + "-m2-" + (third + 1));
            }
        }
    }
}

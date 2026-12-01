using Haunted.Game;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>BodyCheck's T4 part: the bare left hand on the piano's keys, on every key of the tune, and every movement there.</summary>
    public static partial class BodyCheck
    {
        const int TuneKeys = 8;

        static BodyPose.Wanted PlayAt(Subject s, float key, int presses, int wrongs)
        {
            float along = PianoKeyboard.Along(key) - PianoKeyboard.Along((TuneKeys - 1) / 2f);
            var w = Want(s, -26, true, false);
            w.Play = true;
            w.Presses = presses;
            w.Wrongs = wrongs;
            w.Pane = Vector3.back;
            w.At = new Vector3(along * (1 - BodyPose.PlayAlong) - BodyPose.PlaySideM, PianoKeyboard.TopY, BodyPose.PlayOffM);
            return w;
        }

        /// <summary>The first finger is on its key (down) or over it, the others are off the keys, and nothing goes into the piano.</summary>
        static void OnKeys(Subject s, BodyPose.Wanted w, string where, bool down)
        {
            string at = s.Who + ", " + where;
            var tip = s.P("LeftHandIndex4");
            Limit("finger beside its key (mm)", Mathf.Abs(tip.x - w.At.x) * 1000, 11, at);
            Limit("finger off along its key (mm)", Mathf.Abs(tip.z - w.At.z) * 1000, 22, at);
            Limit("finger over its key (mm)", (tip.y - w.At.y) * 1000, down ? 11 : 40, at);
            Limit("finger into its key (mm)", (w.At.y - tip.y) * 1000, down ? 5 : -8, at);
            foreach (var f in Digits)
                if (f != "Index") Limit("other finger on the keys (mm)", (w.At.y - s.P("LeftHand" + f + "4").y) * 1000, -6, at + " " + f);
            Limit("wrist in the keys (mm)", (w.At.y - s.P("LeftHand").y) * 1000, -30, at);
            Limit("wrist far over the keys (mm)", (s.P("LeftHand").y - w.At.y) * 1000, 190, at);
            Limit("palm off down (deg)", Vector3.Angle(Palm(s, "Left"), Vector3.down), 48, at);
            Limit("fingers off along the keys (deg)", Mathf.Abs(Mathf.Atan2((s.P("LeftHandMiddle1") - s.P("LeftHand")).x, (s.P("LeftHandMiddle1") - s.P("LeftHand")).z)) * Mathf.Rad2Deg, 42, at);
            // The front of the case is this far before them; over it, the forearm and the torch must be higher than the keys.
            float front = BodyPose.PlayOffM - 0.06f;
            foreach (var b in new[] { "LeftForeArm", "RightForeArm", "RightHand", "Head", "Spine2" })
                if (s.P(b).z > front) Limit("into the piano (mm)", (w.At.y + 0.02f - s.P(b).y) * 1000, 0, at + " " + b);
            foreach (var b in new[] { "LeftLeg", "RightLeg", "LeftUpLeg", "RightUpLeg", "Hips", "Spine" }) Limit("body into the case (mm)", (s.P(b).z - front + 0.1f) * 1000, 0, at + " " + b);
            var lens = s.Pose.TorchAt.TransformPoint(0, 0, 0.12f);
            if (lens.z > front) Limit("torch into the piano (mm)", (w.At.y + 0.03f - lens.y) * 1000, 0, at);
            Limit("torch's light off the key (deg)", Vector3.Angle(s.Pose.Beam * Vector3.forward, w.At + Vector3.up * 0.06f - lens), 20, at);
        }

        static void Playing(Subject s)
        {
            for (int key = 0; key < TuneKeys; key++)
            {
                string where = "playing key " + key;
                var w = PlayAt(s, key, 0, 0);
                Settle(s, "idle", 0.2f, w);
                Joints(s, where, true, false, true, true);
                OnKeys(s, w, where, false);
                if (!s.Low) Inside(s, where, true, true, 1);
                w.Presses = 1;
                w.At.y -= PianoKeyboard.SinkM;
                for (int i = 0; i < 4; i++) { Clip(s, "idle", 0.2f); s.Pose.Apply(w, 0.025f); }
                Joints(s, where + " down", true, false, true, true);
                OnKeys(s, w, where + " down", true);
            }
            var on = PlayAt(s, 3, 0, 0);
            Settle(s, "idle", 0.2f, on);
            s.B["LeftHand"].rotation = Quaternion.AngleAxis(30, Vector3.right) * s.B["LeftHand"].rotation;
            Must(s, "a hand through the keys", () => OnKeys(s, on, "mistake", false));
            Settle(s, "idle", 0.2f, on);
            s.B["LeftArm"].rotation = Quaternion.AngleAxis(4, Vector3.up) * s.B["LeftArm"].rotation;
            Must(s, "a hand on the next key", () => OnKeys(s, on, "mistake", false));
            PlayMoves(s);
            AfterPlaying(s);
        }

        /// <summary>The letter, worked at after playing, is worked at just as it would be without.</summary>
        static void AfterPlaying(Subject s)
        {
            var work = Want(s, -25, true, true);
            work.Work = work.Open = true;
            work.At = new Vector3(0, 0.63f, 0.79f);
            void On(BodyPose.Wanted w, int frames) { for (int i = 0; i < frames; i++) { Clip(s, "crouch-idle", 0.2f); s.Pose.Apply(w, 0.05f); } }
            Settle(s, "crouch-idle", 0.2f, work);
            On(work, 60);
            Vector3 torch = s.Pose.TorchAt.position, shoulder = s.P("LeftArm"), hand = s.P("LeftHand");
            Settle(s, "crouch-idle", 0.2f, PlayAt(s, 3, 0, 0));
            On(Want(s, 0, true, false), 80);
            On(work, 160);
            Limit("torch elsewhere after playing (mm)", Vector3.Distance(torch, s.Pose.TorchAt.position) * 1000, 5, s.Who);
            Limit("shoulder elsewhere after playing (mm)", Vector3.Distance(shoulder, s.P("LeftArm")) * 1000, 5, s.Who);
            Limit("hand elsewhere after playing (mm)", Vector3.Distance(hand, s.P("LeftHand")) * 1000, 5, s.Who);
        }

        /// <summary>From the first frame to the last: up to the keys, along them and pressing, a sour note, and away. late: as it comes over the internet.</summary>
        static void PlayMoves(Subject s)
        {
            foreach (bool late in new[] { false, true })
            {
                var random = new System.Random(5);
                float next = 0;
                int[] tune = { 3, 5, 2, 6, 4, 7, 0, 7 };
                Play(s, "plays the piano" + (late ? ", late" : ""), "idle", 10, Want(s, 0, true, false), () => { }, GestureMost, (t, w) =>
                {
                    if (t < 0.5f || t > 8.6f) return Want(s, 0, true, false);
                    if (late && t < next) return w;
                    next = t + 0.1f + (float)random.NextDouble() * 0.1f;
                    float k = Mathf.Max(0, (t - 2) / 0.8f);
                    int i = Mathf.Min(tune.Length - 1, (int)k);
                    float from = i == 0 ? 3.5f : tune[i - 1], to = tune[i], u = Mathf.Clamp01((k - i) / 0.5f);
                    int presses = t < 2 ? 0 : i + (k - i > 0.6f ? 1 : 0);
                    return PlayAt(s, Mathf.Lerp(from, to, u * u * (3 - 2 * u)), presses, presses >= 6 ? 1 : 0);
                });
            }
        }
    }
}

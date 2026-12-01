using System.Linq;
using Haunted.Game;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>BodyCheck's T10 part: the bare palm on the mirror, still all over the glass, and every movement there.</summary>
    public static partial class BodyCheck
    {
        /// <summary>Where the glass is for a body at the middle of the room, as RemotePlayers and MirrorSelf stand it.</summary>
        const float GlassUp = 1.45f;
        const float WipeX = 0.2f, WipeY = 0.3f;

        static BodyPose.Wanted WipeAt(Subject s, float u, float v, bool pressed)
        {
            var w = Want(s, 0, true, false);
            w.Wipe = true;
            w.Pressed = pressed;
            w.Pane = Vector3.back;
            w.At = new Vector3(u - BodyPose.WipeSide(u, v), GlassUp + v, BodyPose.WipeOff(v));
            return w;
        }

        /// <summary>The palm lies flat where it should, nothing of it well through the glass.</summary>
        static void OnGlass(Subject s, BodyPose.Wanted w, string where)
        {
            string at = s.Who + ", " + where;
            // Lowest, about waist high, a wrist cannot lay it quite flat: the heel of the hand is off it, the fingers on it.
            Limit("palm off the glass's way (deg)", Vector3.Angle(Palm(s, "Left"), Vector3.forward), where.Contains("-30.0 high") ? 32 : 24, at);
            foreach (var f in Fingers)
                foreach (int j in new[] { 1, 2, 3, 4 })
                {
                    float z = s.P("LeftHand" + f + j).z - w.At.z;
                    Limit("finger through the glass (mm)", z * 1000, 6, at + " " + f + j);
                    Limit("finger off the glass (mm)", -z * 1000, where.Contains("-30.0 high") ? 66 : 60, at + " " + f + j);
                }
            Limit("wrist through the glass (mm)", (s.P("LeftHand").z - w.At.z) * 1000, -8, at);
            Limit("elbow through the glass (mm)", (s.P("LeftForeArm").z - w.At.z) * 1000, -40, at);
            var palm = (s.P("LeftHand") + s.P("LeftHandMiddle1")) / 2;
            Limit("palm from its spot (mm)", Vector2.Distance(palm, w.At) * 1000, 75, at);
            Limit("fingers point down (deg)", -Asin((s.P("LeftHandMiddle1") - s.P("LeftHand")).normalized.y), 25, at);
            Limit("torch through the glass (mm)", (s.Pose.TorchAt.TransformPoint(0, 0, 0.12f).z - w.At.z) * 1000, -10, at);
        }

        static void Wiping(Subject s)
        {
            foreach (float u in new[] { -WipeX, -WipeX / 2, 0, WipeX / 2, WipeX })
                foreach (float v in new[] { -WipeY, -WipeY / 2, 0, WipeY / 2, WipeY })
                {
                    string where = "wiping " + F(u * 100) + " aside, " + F(v * 100) + " high";
                    var w = WipeAt(s, u, v, true);
                    Settle(s, "idle", 0.2f, w);
                    Joints(s, where, true, false, true, true);
                    OnGlass(s, w, where);
                    if (!s.Low) Inside(s, where, true, true, 1);
                }
            var on = WipeAt(s, 0, 0, true);
            Settle(s, "idle", 0.2f, on);
            s.B["LeftHand"].rotation = Quaternion.AngleAxis(50, Vector3.right) * s.B["LeftHand"].rotation;
            Must(s, "a hand through the glass", () => OnGlass(s, on, "mistake"));
            WipeMoves(s);
        }

        /// <summary>From the first frame to the last: up to the glass, wiping, off it and on, a start, and away. late: as it comes over the internet.</summary>
        static void WipeMoves(Subject s)
        {
            foreach (bool late in new[] { false, true })
            {
                var random = new System.Random(5);
                float next = 0;
                bool started = false;
                Play(s, "wipes the mirror" + (late ? ", late" : ""), "idle", 13, Want(s, 0, true, false), () => { }, GestureMost, (t, w) =>
                {
                    if (t < 0.5f || t > 11.5f) return Want(s, 0, true, false);
                    if (late && t < next) return w;
                    next = t + 0.1f + (float)random.NextDouble() * 0.15f;
                    if (t > 8 && !started) { started = true; s.Pose.Scare(0.9f, 0, false, 0); }
                    float k = Mathf.Clamp((t - 1.5f) / 9, 0, 1);
                    // Six rows across at about the pace that wipes, and off the glass once.
                    float row = k * 6, across = Mathf.PingPong(row, 1) * 2 - 1;
                    return WipeAt(s, across * WipeX, WipeY - 2 * WipeY * Mathf.Floor(row) / 6 - 2 * WipeY / 6 * Mathf.Clamp01((row % 1 - 0.8f) * 5), !(t > 5 && t < 5.8f));
                });
            }
        }
    }
}

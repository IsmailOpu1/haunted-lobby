using Haunted.Sim;
using System;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// The porcelain doll in the Nursery's cradle (tools/art/blender/build_doll.py; tasks-v2 section 6). It faces you
    /// each time you come back: it turns only while you do not see it. Now and then, with you near, the cradle rocks
    /// by itself. Only this player sees any of it.
    /// </summary>
    public class Doll
    {
        readonly Transform frame, head, cradle;
        readonly Quaternion rest;
        double unseenSince = -1, nextRock = -1, rockFrom = -99;
        int swings;
        bool turned;

        /// <summary>How far the cradle is swung over by itself now (radians).</summary>
        public double Sway { get; private set; }

        public static Doll Make(Transform at, Transform cradle, Func<Transform, GameObject, string, bool, Transform> part)
        {
            var model = Resources.Load<GameObject>("Things/doll");
            if (model == null) { Debug.LogWarning("No doll model"); return null; }
            part(at, model, "Body", true);
            var head = part(at, model, "Head", true);
            return head != null ? new Doll(head, cradle) : null;
        }

        Doll(Transform head, Transform cradle)
        {
            this.head = head;
            this.cradle = cradle;
            frame = head.parent;
            rest = head.localRotation;
        }

        static float F(object c, string key) { return (float)Json.Num(c, key); }

        /// <summary>may: no meeting, hunt or silence before one. busy: you rock the cradle yourself.</summary>
        public void Update(double now, Camera eyes, bool may, bool busy, HouseSounds house, Scares scares)
        {
            var c = Json.Obj(scares.Config, "doll");
            float away = Vector3.Distance(eyes.transform.position, head.position);
            if (away < F(c, "seenM") && InView(eyes)) { unseenSince = -1; turned = false; }
            else if (unseenSince < 0) unseenSince = now;
            else if (may && Scares.On && now - unseenSince > F(c, "turnAfterSec"))
            {
                if (!turned) Debug.Log("The doll turns");
                turned = true;
                Face(eyes.transform.position, F(c, "headTurnDeg"), F(c, "headUpDeg"));
            }
            Rock(now, c, may && !busy && away < F(c, "rockNearM"), house, scares);
        }

        bool InView(Camera eyes)
        {
            var p = eyes.WorldToViewportPoint(head.position);
            return p.z > 0 && p.x > -0.1f && p.x < 1.1f && p.y > -0.1f && p.y < 1.1f;
        }

        /// <summary>Toward where you are now, for when you look again: it never moves in your sight.</summary>
        void Face(Vector3 at, float most, float up)
        {
            var d = frame.InverseTransformPoint(at) - head.localPosition;
            float yaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -most, most);
            float pitch = Mathf.Clamp(Mathf.Atan2(d.y - 0.1f, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -up, up);
            head.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * rest;
        }

        void Rock(double now, object c, bool near, HouseSounds house, Scares scares)
        {
            double sec = Json.Num(c, "rockSec"), t = now - rockFrom, period = Json.Num(c, "rockPeriodSec");
            if (t >= sec)
            {
                Sway = 0;
                if (!near) { nextRock = -1; return; }
                if (nextRock < 0) nextRock = now + scares.Gap(Json.Num(c, "rockMinGapSec"), Json.Num(c, "rockMaxGapSec")) / 4;
                if (now < nextRock) return;
                nextRock = now + scares.Gap(Json.Num(c, "rockMinGapSec"), Json.Num(c, "rockMaxGapSec"));
                if (!scares.Take(now)) return;
                rockFrom = now;
                swings = 0;
                Debug.Log("The cradle rocks by itself");
                return;
            }
            // It comes up to its swing as if pushed, and dies away.
            double share = t / sec, swing = Math.Min(1, t / 1.2) * (1 - share) * (1 - share * 0.3);
            Sway = Json.Num(c, "rockRad") * swing * Math.Sin(t / period * Math.PI * 2);
            int half = (int)(t / period * 2);
            if (half <= swings || swing < 0.15) return;
            swings = half;
            house.Wood(cradle.position, (float)(0.16 + 0.22 * swing), half % 2 == 0 ? 1.25f : 1.1f);
        }
    }
}

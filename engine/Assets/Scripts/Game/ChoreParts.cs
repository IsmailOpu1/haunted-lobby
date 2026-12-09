using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// The batch-one chores' parts (build_chores_parts.py: the bucket, the pump's lever, the pots of dead roses, the hammer
    /// and nails, the coal scuttle, the firebox and the valve wheel), and how their errand items look lying about the house.
    /// </summary>
    public static class ChoreParts
    {
        static GameObject source;
        static bool looked;

        public static GameObject Source
        {
            get
            {
                if (!looked) { looked = true; source = Resources.Load<GameObject>("Things/chores_parts"); if (source == null) Debug.LogWarning("No chores parts model"); }
                return source;
            }
        }

        static GameObject second;
        static bool lookedSecond;
        /// <summary>The batch-two chores' parts (build_batch2_parts.py: the power panel, its fuses and lever; the safe, its
        /// door, dial, wing, bolts and handle).</summary>
        static GameObject Second
        {
            get
            {
                if (!lookedSecond) { lookedSecond = true; second = Resources.Load<GameObject>("Things/batch2_parts"); if (second == null) Debug.LogWarning("No batch two parts model"); }
                return second;
            }
        }
        /// <summary>A copy of one of the parts (batch one's or two's), laid at a place under a parent (its own axes).</summary>
        public static Transform Part(string name, Transform parent, Vector3 at, Quaternion turn)
        {
            var part = Source != null ? Source.transform.Find(name) : null;
            if (part == null && Second != null) part = Second.transform.Find(name);
            if (part == null) { Debug.LogWarning("No chores part " + name); return null; }
            var made = Object.Instantiate(part.gameObject, parent, false).transform;
            made.name = name;
            made.localPosition = at;
            made.localRotation = turn;
            made.localScale = Vector3.one;
            return made;
        }

        /// <summary>The errand items as they lie where they were left (their origin on what they lie on): the hammer on its
        /// side with the twist of nails by it; the zinc bucket standing, its bail down; the coal scuttle, full.</summary>
        public static bool Loose(string kind, Transform parent)
        {
            switch (kind)
            {
                case "hammerNails":
                    // On its side: the shaft along x, the head's cheek down (the shaft is a little the thicker).
                    Part("Hammer", parent, new Vector3(0.11f, HammerSideUpM, 0), Quaternion.Euler(0, 0, 90));
                    Part("NailPaper", parent, new Vector3(-0.02f, 0, 0.07f), Quaternion.Euler(0, 25, 0));
                    return true;
                case "bucket":
                    Part("Bucket", parent, Vector3.zero, Quaternion.identity);
                    Part("Bail", parent, new Vector3(0, BucketEarsM, 0), Quaternion.Euler(78, 0, 0));
                    return true;
                case "coalScuttle":
                    Part("Scuttle", parent, Vector3.zero, Quaternion.identity);
                    Part("Coal", parent, Vector3.zero, Quaternion.identity);
                    // Its bail lying back over the hod.
                    Part("ScuttleBail", parent, ScuttleEars, Quaternion.Euler(-72, 0, 0));
                    return true;
                case "fuse":
                    // The spare porcelain fuse on its side, its knob along z (build_batch2_parts.py: the body 54 mm across).
                    Part("Fuse", parent, new Vector3(0, FuseSideUpM, 0), Quaternion.Euler(0, 0, 90));
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// A big thing hanging from a fist by its bail (GDD 26.18): the bail's roll at the origin along z (the way its carrier
        /// faces), the thing below it, upright. Null for any other kind.
        /// </summary>
        public static GameObject Hung(string kind)
        {
            if (kind != "bucket" && kind != "coalScuttle") return null;
            var thing = new GameObject("Hung " + kind);
            // Its roll runs across its x: turned so it runs along z.
            var hang = new GameObject("Hang").transform;
            hang.SetParent(thing.transform, false);
            hang.localRotation = Quaternion.Euler(0, -90, 0);
            if (kind == "bucket")
            {
                Part("Bucket", hang, new Vector3(0, -BucketEarsM - BucketBailM, 0), Quaternion.identity);
                Part("Bail", hang, new Vector3(0, -BucketBailM, 0), Quaternion.identity);
            }
            else
            {
                var foot = new Vector3(0, -ScuttleEarsY - ScuttleBailM, -ScuttleEars.z);
                Part("Scuttle", hang, foot, Quaternion.identity);
                Part("Coal", hang, foot, Quaternion.identity);
                Part("ScuttleBail", hang, new Vector3(0, -ScuttleBailM, 0), Quaternion.identity);
            }
            return thing;
        }

        /// <summary>The bucket's bail's roll above its ears, and the scuttle's above its ears' pivot (build_chores_parts.py BAIL_H,
        /// SCUTTLE_BAIL_Y - 0.004 - SCUTTLE_EAR_Y); the scuttle's ears' pivot on the hod (its bail's origin).</summary>
        public const float BucketBailM = 0.13f, ScuttleBailM = 0.102f, ScuttleEarsY = 0.254f;
        public static readonly Vector3 ScuttleEars = new Vector3(0, ScuttleEarsY, -0.012f);

        /// <summary>A loose item of these kinds lies with its origin on what it lies on.</summary>
        public static bool Stands(string kind) { return kind == "hammerNails" || kind == "bucket" || kind == "coalScuttle" || kind == "fuse"; }

        /// <summary>How high the hammer's shaft is off the table on its side; the bucket's ears (build_chores_parts.py EAR_Y).</summary>
        public const float HammerSideUpM = 0.0148f, BucketEarsM = 0.185f;
        /// <summary>A fuse on its side: its middle this high off what it lies on.</summary>
        public const float FuseSideUpM = 0.027f;
    }
}

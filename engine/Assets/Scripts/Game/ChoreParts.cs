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

        /// <summary>A copy of one of the parts, laid at a place under a parent (its own axes).</summary>
        public static Transform Part(string name, Transform parent, Vector3 at, Quaternion turn)
        {
            if (Source == null) return null;
            var part = Source.transform.Find(name);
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
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>A loose item of these kinds lies with its origin on what it lies on.</summary>
        public static bool Stands(string kind) { return kind == "hammerNails" || kind == "bucket" || kind == "coalScuttle"; }

        /// <summary>How high the hammer's shaft is off the table on its side; the bucket's ears (build_chores_parts.py EAR_Y).</summary>
        public const float HammerSideUpM = 0.0148f, BucketEarsM = 0.185f;
    }
}

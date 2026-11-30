using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// The things modelled in the characters' hands (toolbox, bag, notebook, magnifier, lantern) are not
    /// wanted (GDD 26.18): players come with empty hands. In the Low copies they are joined into the one
    /// skinned mesh: there it is every separate piece of the mesh that moves wholly with a hand bone.
    /// </summary>
    public static class HandProps
    {
        static readonly Dictionary<Mesh, Mesh> without = new Dictionary<Mesh, Mesh>();

        /// <summary>Takes them off a fresh body, before anything of the game's is put in its hands.</summary>
        public static void Remove(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (InHand(r.transform)) r.gameObject.SetActive(false);
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var whole = skin.sharedMesh;
                if (!without.TryGetValue(whole, out var mesh))
                {
                    var inHand = InHand(skin);
                    if (skin.name == TuckedTrousers) Tucked(whole, inHand);
                    without[whole] = mesh = System.Array.IndexOf(inHand, true) < 0 ? whole : Without(whole, inHand);
                }
                skin.sharedMesh = mesh;
            }
        }

        /// <summary>The top of the mechanic's trousers is never seen: it reaches up under the vest, and came through its back when they knelt.</summary>
        const string TuckedTrousers = "Ch17_Pants";
        const float TuckedFrom = 0.94f;

        static void Tucked(Mesh whole, bool[] gone)
        {
            var places = whole.vertices;
            float top = whole.bounds.max.y, from = Mathf.Lerp(whole.bounds.min.y, top, TuckedFrom);
            for (int i = 0; i < places.Length; i++) if (places[i].y > from) gone[i] = true;
        }

        static bool InHand(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name.EndsWith(":LeftHand") || t.name.EndsWith(":RightHand")) return true;
            return false;
        }

        static Mesh Without(Mesh whole, bool[] inHand)
        {
            var mesh = Object.Instantiate(whole);
            mesh.name = whole.name + " (hands free)";
            for (int part = 0; part < whole.subMeshCount; part++)
            {
                var kept = new List<int>();
                var t = whole.GetIndices(part);
                for (int i = 0; i + 2 < t.Length; i += 3)
                    if (!inHand[t[i]]) { kept.Add(t[i]); kept.Add(t[i + 1]); kept.Add(t[i + 2]); }
                mesh.SetIndices(kept, MeshTopology.Triangles, part, false);
            }
            return mesh;
        }

        /// <summary>Each vertex: whether it belongs to a thing in a hand.</summary>
        static bool[] InHand(SkinnedMeshRenderer skin)
        {
            var whole = skin.sharedMesh;
            var places = whole.vertices;
            var weights = whole.boneWeights;
            var inHand = new bool[places.Length];
            if (weights.Length != places.Length) return inHand;
            // Pieces: joined by triangles, and by lying at the same place.
            var piece = new int[places.Length];
            var first = new Dictionary<Vector3, int>();
            for (int i = 0; i < piece.Length; i++)
            {
                if (first.TryGetValue(places[i], out int same)) piece[i] = same;
                else { first[places[i]] = i; piece[i] = i; }
            }
            int Top(int i)
            {
                while (piece[i] != i) i = piece[i] = piece[piece[i]];
                return i;
            }
            for (int part = 0; part < whole.subMeshCount; part++)
            {
                var t = whole.GetIndices(part);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    piece[Top(t[i + 1])] = Top(t[i]);
                    piece[Top(t[i + 2])] = Top(t[i]);
                }
            }
            var of = new Dictionary<int, bool>();
            for (int i = 0; i < piece.Length; i++)
            {
                string bone = skin.bones[weights[i].boneIndex0].name;
                bool s = weights[i].weight0 >= 0.99f && (bone.EndsWith(":LeftHand") || bone.EndsWith(":RightHand"));
                int top = Top(i);
                of[top] = s && (!of.TryGetValue(top, out bool was) || was);
            }
            for (int i = 0; i < piece.Length; i++) inHand[i] = of[Top(i)];
            return inHand;
        }
    }
}

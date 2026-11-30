using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// What a character's model carries in its hands (the detective's glass, the nurse's bag), put away while
    /// the hand holds something else. In the Low copies it is joined into the one skinned mesh: there it is
    /// every separate piece of the mesh that moves wholly with the hand bone, and the mesh is drawn without it.
    /// </summary>
    public class HandProps
    {
        readonly SkinnedMeshRenderer skin;
        readonly Mesh whole;
        readonly int both;
        int hidden;

        static readonly Dictionary<(Mesh, int), Mesh> without = new Dictionary<(Mesh, int), Mesh>();
        static readonly Dictionary<Mesh, int[]> sideOf = new Dictionary<Mesh, int[]>();

        public HandProps(SkinnedMeshRenderer skin)
        {
            this.skin = skin;
            whole = skin.sharedMesh;
            foreach (int s in Sides()) both |= s;
        }

        /// <summary>1: some piece is the left hand's, 2: the right's.</summary>
        public int Has { get { return both; } }

        public string Describe()
        {
            int l = 0, r = 0;
            foreach (int s in Sides()) { if (s == 1) l++; else if (s == 2) r++; }
            return skin.name + ": " + l + " left, " + r + " right, of " + whole.vertexCount;
        }

        /// <summary>Hides the left hand's things (1), the right's (2) or both (3).</summary>
        public void Hide(int which)
        {
            which &= both;
            if (which == hidden) return;
            hidden = which;
            if (which == 0) { skin.sharedMesh = whole; return; }
            if (!without.TryGetValue((whole, which), out var mesh))
            {
                mesh = Object.Instantiate(whole);
                mesh.name = whole.name + " (hands free)";
                var side = Sides();
                for (int part = 0; part < whole.subMeshCount; part++)
                {
                    var kept = new List<int>();
                    var t = whole.GetIndices(part);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                        if ((side[t[i]] & which) == 0) { kept.Add(t[i]); kept.Add(t[i + 1]); kept.Add(t[i + 2]); }
                    mesh.SetIndices(kept, MeshTopology.Triangles, part, false);
                }
                without[(whole, which)] = mesh;
            }
            skin.sharedMesh = mesh;
        }

        /// <summary>Each vertex: 1 or 2 if it belongs to a thing in the left or right hand.</summary>
        int[] Sides()
        {
            if (sideOf.TryGetValue(whole, out var side)) return side;
            var places = whole.vertices;
            var weights = whole.boneWeights;
            side = new int[places.Length];
            sideOf[whole] = side;
            if (weights.Length != places.Length) return side;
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
            var of = new Dictionary<int, int>();
            for (int i = 0; i < piece.Length; i++)
            {
                string bone = skin.bones[weights[i].boneIndex0].name;
                int s = weights[i].weight0 < 0.99f ? 0 : bone.EndsWith("LeftHand") ? 1 : bone.EndsWith("RightHand") ? 2 : 0;
                int top = Top(i);
                of[top] = of.TryGetValue(top, out int was) ? was & s : s;
            }
            for (int i = 0; i < piece.Length; i++) side[i] = of[Top(i)];
            return side;
        }
    }
}

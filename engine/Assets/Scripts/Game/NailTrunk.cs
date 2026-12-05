using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The trunk nailed shut (T13, GDD 26.18): the nails in their marks along the lid's front edge (driven, standing or
    /// bent over), the twist of nails lying on the lid, the hammer and the nail in a hand. The models are
    /// build_chores_parts.py's. Your own NailTrunkTask and a friend's look (Game.ShowTrunkLook) both draw through this.
    /// The station's axes are three's (Shapes.P): its +z (Unity -z) toward whoever kneels at it.
    /// </summary>
    public class NailTrunk
    {
        /// <summary>The lid (build_trunk.py): its hinge at the back top edge, this deep; the canvas top this high above the
        /// hinge; the marks this far behind its front edge (over the trunk's front wall) and this far apart.</summary>
        public const float HingeY = 0.5f, HingeZ = -0.285f, LidDeep = 0.57f, TopY = 0.095f, DomeY = 0.12f, MarkIn = 0.024f, MarkApart = 0.3f;
        /// <summary>A nail (build_chores_parts.py): from under its head to its point; set in its mark the point goes this far in.</summary>
        public const float NailLong = 0.063f, SetIn = 0.006f;
        /// <summary>The hammer (build_chores_parts.py HEAD_Y): its face's middle from the grip's, and its claw's tip.</summary>
        public static readonly Vector3 FaceAt = new Vector3(0, 0.235f, 0.057f), ClawAt = new Vector3(0, 0.193f, -0.098f);
        /// <summary>The twist of nails on the lid, between the left slats (hinge's axes, three's).</summary>
        const float PaperX = -0.29f, PaperZ = 0.37f, PaperYawDeg = 14;
        /// <summary>A bent nail lies folded over, its head this high off the lid; pulled, it comes up this far.</summary>
        const float BentUp = 0.005f, PulledUpM = 0.045f;
        /// <summary>A raised hammer: the forearm lifts it so far from the elbow and the wrist cocks it so far more.</summary>
        const float RaiseDeg = 42, CockDeg = 30;

        public readonly Transform Root, Hinge;
        readonly TrunkModel model;
        readonly Transform[] nails, bent;
        /// <summary>The paper of nails on the lid, the hammer and the nail in a hand (each hidden until wanted).</summary>
        public readonly Transform Paper, Hammer, Pinched;
        readonly int count;

        public NailTrunk(TrunkModel m, Transform hinge, int nailCount)
        {
            model = m;
            Root = m.Root;
            Hinge = hinge;
            count = nailCount;
            var source = ChoreParts.Source;
            nails = new Transform[count];
            bent = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                nails[i] = Part(source, "Nail", Hinge, MarkLocal(i, count), Quaternion.identity);
                // Folded over toward the trunk's left, its head lying on the lid, the bent shank down into the hole.
                bent[i] = Part(source, "BentNail", Hinge, MarkLocal(i, count), Quaternion.Euler(0, 90, 0) * Quaternion.Euler(90, 0, 0));
                Show(nails[i], false);
                Show(bent[i], false);
            }
            Paper = Part(source, "NailPaper", Hinge, P(PaperX, DomeY, PaperZ), Quaternion.Euler(0, PaperYawDeg, 0));
            Show(Paper, false);
            Hammer = Part(source, "Hammer", Root, Vector3.zero, Quaternion.identity);
            Show(Hammer, false);
            Pinched = Part(source, "Nail", Root, Vector3.zero, Quaternion.identity);
            Show(Pinched, false);
            // The old latches hang open: they never held it; nails do.
            if (m.SetTrunk != null) m.SetTrunk(0, new double[count], 0);
        }

        static void Show(Transform t, bool shown) { if (t != null) t.gameObject.SetActive(shown); }

        /// <summary>Mark i on the lid, in the hinge's axes: along the front edge, over the trunk's front wall.</summary>
        public static Vector3 MarkLocal(int i, int count) { return P((i - (count - 1) / 2.0) * MarkApart, TopY, LidDeep - MarkIn); }
        public Vector3 Mark(int i) { return Hinge.TransformPoint(MarkLocal(i, count)); }
        /// <summary>How far a nail's head stands off the lid, driven so far (0 to 1).</summary>
        public static float Stand(double driven) { return (NailLong - SetIn) * (1 - Mathf.Clamp01((float)driven)); }
        /// <summary>Where a nail's head is (the world): under it, where the hammer's face lands and the fingers pinch.</summary>
        public Vector3 Head(int i, double driven) { return Mark(i) + Hinge.up * Stand(driven); }
        /// <summary>A nail's frame, standing in its mark: up the lid's up, its +z away from whoever kneels there.</summary>
        public Quaternion Upright { get { return Quaternion.LookRotation(Hinge.forward, Hinge.up); } }
        /// <summary>Where the fingers take a nail out of the paper (the world).</summary>
        public Vector3 PaperPinch { get { return Paper != null ? Paper.TransformPoint(0.053f, 0.004f, 0) : Hinge.TransformPoint(P(PaperX, DomeY + 0.02, PaperZ)); } }
        /// <summary>Middle of the marks (the world), for the eyes.</summary>
        public Vector3 Middle { get { return Hinge.TransformPoint(P(0, TopY, LidDeep - MarkIn - 0.04)); } }
        public int Count { get { return count; } }

        /// <summary>The lid stands this far up at its front (metres).</summary>
        public void Lid(double m)
        {
            double rad = Mathf.Asin(Mathf.Clamp((float)m / LidDeep, 0, 0.9f));
            if (model.SetTrunk != null) model.SetTrunk(rad / Stations.TrunkLidOpenRad, new double[count], 0);
        }

        /// <summary>The nails as they are: set in their marks, driven so far, bent over (and the one being pulled, how far);
        /// the one in a hand is not in its mark; the paper of nails on the lid or not yet.</summary>
        public void Nails(bool[] set, double[] driven, bool[] bentOver, int pullAt, double pulling, bool paper)
        {
            for (int i = 0; i < count; i++)
            {
                bool isBent = bentOver[i];
                Show(nails[i], set[i] && !isBent);
                Show(bent[i], set[i] && isBent);
                if (nails[i] != null) nails[i].localPosition = MarkLocal(i, count) + Vector3.up * Stand(driven[i]);
                if (bent[i] != null)
                {
                    float up = i == pullAt ? Mathf.SmoothStep(0, 1, (float)pulling) * PulledUpM : 0;
                    bent[i].localPosition = MarkLocal(i, count) + Vector3.up * (BentUp + up);
                }
            }
            Show(Paper, paper);
        }

        /// <summary>
        /// The hammer over nail i (the world): its face on the nail's head when struck; raised (0 to 1) by the forearm
        /// from the elbow, the wrist cocked back; coming down through a blow (0 to 1, -1: none), quicker as it falls.
        /// </summary>
        public void Swing(int i, double driven, double raise, double blow, out Vector3 at, out Quaternion turn)
        {
            var head = Head(i, driven);
            turn = Quaternion.LookRotation(-Hinge.up, Hinge.forward);
            at = head - turn * FaceAt;
            float r = Mathf.Clamp01((float)raise);
            if (blow >= 0) r *= 1 - Mathf.Pow(Mathf.Clamp01((float)blow), 2);
            if (r <= 0) return;
            // The elbow behind and above the hand; the forearm lifts the hand and the wrist cocks the head further back.
            var elbow = at - Hinge.forward * 0.28f + Hinge.up * 0.16f;
            var lift = Quaternion.AngleAxis(-r * RaiseDeg, Hinge.right);
            at = elbow + lift * (at - elbow);
            turn = Quaternion.AngleAxis(-r * CockDeg, Hinge.right) * lift * turn;
        }

        /// <summary>The hammer pulling bent nail i with its claw (the world): its claw under the head, the handle up toward
        /// whoever pulls; as it is pulled (0 to 1) the handle comes down toward them and the nail rises with the claw.</summary>
        public void Claw(int i, double pulling, out Vector3 at, out Quaternion turn)
        {
            float p = Mathf.SmoothStep(0, 1, (float)pulling);
            float a = Mathf.Lerp(58, 24, p) * Mathf.Deg2Rad;
            var shaft = Hinge.forward * Mathf.Cos(a) - Hinge.up * Mathf.Sin(a);
            var face = Hinge.forward * Mathf.Sin(a) + Hinge.up * Mathf.Cos(a);
            turn = Quaternion.LookRotation(face, shaft);
            var tip = Mark(i) + Hinge.up * (BentUp + p * PulledUpM + 0.004f);
            at = tip - turn * ClawAt;
        }

        /// <summary>The hammer shown at a place, or put away.</summary>
        public void SetHammer(bool shown, Vector3 at, Quaternion turn)
        {
            Show(Hammer, shown);
            if (!shown || Hammer == null) return;
            Hammer.position = at;
            Hammer.rotation = turn;
        }

        /// <summary>The nail in a hand (under its head at, standing so), or none.</summary>
        public void SetPinched(bool shown, Vector3 at, Quaternion turn)
        {
            Show(Pinched, shown);
            if (!shown || Pinched == null) return;
            Pinched.position = at;
            Pinched.rotation = turn;
        }

        /// <summary>Nobody at it: what is nailed stays, the lid lies down on the nails (or ajar), the hammer and a nail in hand are gone.</summary>
        public void Rest(Haunted.Sim.NailTrunkLogic kept)
        {
            SetHammer(false, Vector3.zero, Quaternion.identity);
            SetPinched(false, Vector3.zero, Quaternion.identity);
            if (kept == null) { Nails(new bool[count], new double[count], new bool[count], -1, 0, false); Lid(0); return; }
            Nails(kept.Set, kept.Driven, kept.Bent, -1, 0, kept.PaperOut);
            Lid(kept.AllHome ? 0 : Haunted.Sim.NailTrunkLogic.N("ajarM"));
        }

        static Transform Part(GameObject source, string name, Transform parent, Vector3 at, Quaternion turn) { return ChoreParts.Part(name, parent, at, turn); }
    }
}

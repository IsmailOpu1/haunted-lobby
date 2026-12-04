using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Haunted.Game
{
    /// <summary>
    /// Your character's other hand with its finger skeleton (tools/art/blender/build_rigged_hand.py):
    /// it closes round a thing by that thing's grips, and moves from one to another. Mirrored: the
    /// right hand made left. The thing's own origin is the grips' origin.
    /// </summary>
    public class RiggedHand
    {
        [Serializable] class Bone { public string name = ""; public float[] t = null, r = null; }
        [Serializable] class Grip { public string name = ""; public Bone[] bones = null; }
        [Serializable] class Grips { public Grip[] grips = null; }

        struct Place { public Vector3 At; public Quaternion Turn; }

        readonly List<Transform> bones = new List<Transform>();
        readonly List<Material> own = new List<Material>();
        readonly Dictionary<string, Place[]> grips = new Dictionary<string, Place[]>();
        Place[] from, to, now;
        float share = 1, sec = 1;
        string grip;
        readonly Transform root, fore, wrist;
        Vector3 foreAt;
        Quaternion foreTurn, wristTurn;
        /// <summary>A wrist bends no further than this to bring the forearm where it comes from (degrees).</summary>
        const float WristMaxDeg = 42;
        /// <summary>The forearm is drawn this much longer, away from the hand, so where it ends is out of view: and as much
        /// thicker, since it grows evenly. A hand whose forearm comes near your eyes has it shorter.</summary>
        public float ForearmLong = 2f;

        /// <summary>In its own colours, as the body beside it in a mirror has them: not toned for the torch's close light.</summary>
        public void OwnColours()
        {
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var worn = r.sharedMaterials;
                for (int i = 0; i < worn.Length; i++)
                {
                    if (worn[i] == null || !HeldTorch.Untinted(worn[i], out var color)) continue;
                    worn[i] = new Material(worn[i]);
                    worn[i].SetColor(BaseColorFactor, color);
                    // Dull: a light from behind the glass makes no streaks of shine along the sleeve.
                    worn[i].SetFloat(RoughnessFactor, 1);
                    worn[i].SetFloat(MetallicFactor, 0);
                    worn[i].SetFloat(NormalScale, 0.35f);
                    own.Add(worn[i]);
                }
                r.sharedMaterials = worn;
            }
        }

        static readonly int BaseColorFactor = Shader.PropertyToID("baseColorFactor"), RoughnessFactor = Shader.PropertyToID("roughnessFactor"),
            MetallicFactor = Shader.PropertyToID("metallicFactor"), NormalScale = Shader.PropertyToID("normalTexture_scale");

        /// <summary>Its own colours are thrown away with it.</summary>
        public void Drop()
        {
            foreach (var m in own) Object.Destroy(m);
            own.Clear();
        }

        /// <summary>The hand of this character, dressed in the held torch hand's own materials; null if it has none.
        /// kind: what it closes round: the lighter by its own grips, anything else by its shape (Grasp).</summary>
        public static RiggedHand Make(string character, GameObject torchHand, Transform parent, string kind = "lighter")
        {
            if (string.IsNullOrEmpty(character) || torchHand == null) return null;
            var source = Resources.Load<GameObject>("Things/hand_" + character);
            var text = Resources.Load<TextAsset>("Things/hand_" + character + "_grips");
            if (source == null || text == null) { Debug.LogWarning("No hand with fingers for " + character); return null; }
            return new RiggedHand(source, JsonUtility.FromJson<Grips>(text.text), torchHand, parent, character, kind);
        }

        RiggedHand(GameObject source, Grips list, GameObject torchHand, Transform parent, string character, string kind)
        {
            // Mirrored by a parent of its own: the model's root may be its skeleton, with a scale of its own.
            root = new GameObject("Other hand").transform;
            root.SetParent(parent, false);
            var model = Object.Instantiate(source, root, false).transform;
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.updateWhenOffscreen = true;
                foreach (var worn in torchHand.GetComponentsInChildren<Renderer>(true))
                    if (worn.name == r.name) r.sharedMaterials = worn.sharedMaterials;
            }
            var all = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) all[Plain(t.name)] = t;
            foreach (var b in list.grips[0].bones) bones.Add(all[b.name]);
            foreach (var g in list.grips)
            {
                var places = new Place[bones.Count];
                // glTF's axes in Unity's: x turned round, as the importer does it.
                for (int i = 0; i < places.Length; i++)
                {
                    var b = g.bones[i];
                    places[i] = new Place { At = new Vector3(-b.t[0], b.t[1], b.t[2]), Turn = new Quaternion(b.r[0], -b.r[1], -b.r[2], b.r[3]) };
                }
                grips[g.name] = places;
            }
            // Round another thing: the fingers as Grasp closes them (from the rest the model comes in), the hand placed so the thing is at the middle.
            var body = kind != "lighter" ? Grasp.Load(character) : null;
            var fit = body != null ? Grasp.For(all, body, kind) : null;
            now = (Place[])grips["hold"].Clone();
            grip = "hold";
            Show();
            if (fit != null)
            {
                for (int i = 0; i < now.Length; i++)
                {
                    if (fit.Fingers.TryGetValue(list.grips[0].bones[i].name, out var q)) now[i].Turn = q;
                    // The clock's grips keep Blender's wrist too, so the forearm comes the way it was made to (the others keep the hold's).
                    else if (list.grips[0].bones[i].name == "RightHand" && fit.Wrist.HasValue && OwnWrist.Contains(kind)) now[i].Turn = fit.Wrist.Value;
                }
                Show();
                var hand = all["RightHand"];
                var turn = Quaternion.Inverse(Quaternion.Inverse(root.rotation) * hand.rotation * fit.Turn);
                var at = root.InverseTransformPoint(hand.TransformPoint(fit.At));
                model.localRotation = turn * model.localRotation;
                model.localPosition = turn * (model.localPosition - at);
            }
            root.localScale = new Vector3(-1, 1, 1);
            all.TryGetValue("RightForeArm", out fore);
            all.TryGetValue("RightHand", out wrist);
            if (fore == null || wrist == null) return;
            foreAt = fore.localPosition;
            foreTurn = fore.localRotation;
            wristTurn = wrist.localRotation;
            foreScale = fore.localScale;
            wristScale = wrist.localScale;
        }

        Vector3 foreScale, wristScale;

        /// <summary>Evenly: along it alone, the hand's own turn would be skewed. The hand keeps its size and place.</summary>
        void Stretch(Vector3 pivot)
        {
            fore.localScale = foreScale * ForearmLong;
            wrist.localScale = wristScale / ForearmLong;
            fore.localPosition = pivot + (fore.localPosition - pivot) * ForearmLong;
        }

        /// <summary>The forearm comes from this elbow (the world), as far as a wrist bends; the hand stays as it lies.</summary>
        /// <summary>Grips whose wrist is Blender's in your own view (made with the forearm where it should come from).</summary>
        static readonly HashSet<string> OwnWrist = new HashSet<string> { BodyPose.WindingKey, BodyPose.Point };

        /// <summary>Test only: at the last Forearm, the way the grip made the forearm and the way it was wanted (the world).</summary>
        public Vector3 MadeWay, WantedWay;

        public void Forearm(Vector3 elbow)
        {
            if (fore == null || wrist == null) return;
            fore.localPosition = foreAt;
            fore.localRotation = foreTurn;
            wrist.localRotation = wristTurn;
            fore.localScale = foreScale;
            wrist.localScale = wristScale;
            // In the space the bones stand in: mirrored and stretched as it is, its own turns are true.
            var space = fore.parent;
            var hand = fore.localRotation * wrist.localRotation;
            var pivot = space.InverseTransformPoint(wrist.position);
            var now = fore.localPosition - pivot;
            var want = space.InverseTransformPoint(elbow) - pivot;
            var turn = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(now, want), WristMaxDeg);
            MadeWay = space.TransformDirection(now).normalized;
            WantedWay = space.TransformDirection(want).normalized;
            fore.localRotation = turn * fore.localRotation;
            fore.localPosition = pivot + turn * now;
            wrist.localRotation = Quaternion.Inverse(fore.localRotation) * hand;
            Stretch(pivot);
        }

        /// <summary>"mixamorig:RightHand" is RightHand, however the importer wrote the prefix.</summary>
        static string Plain(string name)
        {
            int i = name.IndexOf("Right", StringComparison.Ordinal);
            return i > 0 && name.StartsWith("mixamorig") ? name.Substring(i) : name;
        }

        /// <summary>Starts toward a grip, to be there in this long.</summary>
        public void To(string name, float seconds)
        {
            if (name == grip || !grips.ContainsKey(name)) return;
            grip = name;
            from = (Place[])now.Clone();
            to = grips[name];
            share = 0;
            sec = Mathf.Max(0.01f, seconds);
        }

        public void Update(float dt)
        {
            if (share >= 1) return;
            share = Mathf.Min(1, share + dt / sec);
            float s = share * share * (3 - 2 * share);
            for (int i = 0; i < now.Length; i++)
                now[i] = new Place { At = Vector3.Lerp(from[i].At, to[i].At, s), Turn = Quaternion.Slerp(from[i].Turn, to[i].Turn, s) };
            Show();
        }

        void Show()
        {
            for (int i = 0; i < bones.Count; i++)
            {
                bones[i].localPosition = now[i].At;
                bones[i].localRotation = now[i].Turn;
            }
        }
    }
}

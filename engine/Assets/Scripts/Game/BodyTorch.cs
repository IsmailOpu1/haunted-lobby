using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>The torch alone, for a body's own hand: the held torch's model without the first-person hand round it.</summary>
    public class BodyTorch
    {
        /// <summary>The lens's middle, from the torch's own (metres, along its axis).</summary>
        public const float LensM = 0.12f;
        /// <summary>heldFlashlight.ts: the lens glass glows as your own does.</summary>
        const int LensGlow = 0xffe2b0;
        const float LensGlowIntensity = 3;
        static readonly int EmissiveFactor = Shader.PropertyToID("emissiveFactor");

        public readonly GameObject Root;
        readonly List<Material> lens = new List<Material>();
        bool? glowing;

        BodyTorch(GameObject root) { Root = root; }

        public static BodyTorch Make(string character, Transform parent)
        {
            var art = CharacterArt.Load();
            if (art == null) return null;
            var c = art.Of(character);
            var source = c != null && c.held != null ? c.held : art.heldTorch;
            if (source == null) return null;
            var torch = new BodyTorch(new GameObject("Torch model"));
            torch.Root.transform.SetParent(parent, false);
            var copy = Object.Instantiate(source, torch.Root.transform, false);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r.name.StartsWith("torch") || r.name == "lens" || r.name == "reflector" || r.name == "bulb"))
                {
                    r.gameObject.SetActive(false);
                    continue;
                }
                if (!Application.isPlaying) continue;
                var materials = r.materials;
                for (int i = 0; i < materials.Length; i++)
                    if (art.heldLens != null && materials[i].name.ToLowerInvariant().Contains("glass"))
                    {
                        Object.Destroy(materials[i]);
                        materials[i] = new Material(art.heldLens) { name = "torch_lens_glass" };
                        torch.lens.Add(materials[i]);
                    }
                r.materials = materials;
            }
            LikeABody(torch.Root);
            return torch;
        }

        /// <summary>Lit as the body is.</summary>
        public static void LikeABody(GameObject thing)
        {
            foreach (var r in thing.GetComponentsInChildren<Renderer>(true))
            {
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        public void Glow(bool on)
        {
            if (glowing == on) return;
            glowing = on;
            var g = Shapes.Hex(LensGlow).linear * (on ? LensGlowIntensity : 0);
            foreach (var m in lens) if (m.HasProperty(EmissiveFactor)) m.SetVector(EmissiveFactor, new Vector4(g.r, g.g, g.b, 1));
        }
    }
}

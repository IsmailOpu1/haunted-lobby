using UnityEngine;

namespace Haunted.Game
{
    /// <summary>The torch alone, for a body's own hand: the held torch's model without the first-person hand round it.</summary>
    public static class BodyTorch
    {
        /// <summary>The lens's middle, from the torch's own (metres, along its axis).</summary>
        public const float LensM = 0.12f;

        public static GameObject Make(string character, Transform parent)
        {
            var art = CharacterArt.Load();
            if (art == null) return null;
            var c = art.Of(character);
            var source = c != null && c.held != null ? c.held : art.heldTorch;
            if (source == null) return null;
            var torch = new GameObject("Torch model");
            torch.transform.SetParent(parent, false);
            var copy = Object.Instantiate(source, torch.transform, false);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r.name.StartsWith("torch") || r.name == "lens" || r.name == "reflector" || r.name == "bulb"))
                {
                    r.gameObject.SetActive(false);
                    continue;
                }
                // Lit as the body is.
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return torch;
        }
    }
}

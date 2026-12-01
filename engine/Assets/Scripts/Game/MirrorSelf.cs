using System;
using Haunted.Sim;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Haunted.Game
{
    /// <summary>
    /// You, in the mirror you wipe (GDD 26.18): a real reflection, with your own body doing what your hand does.
    /// It is taken by a second camera where your eyes would be behind the glass, only while you work there.
    /// And it can go wrong: it stops copying you, lays its palm on its side of the glass, and comes at you.
    /// Only this player sees any of it: nothing in it is anyone else's face, nor the ghost's.
    /// </summary>
    public class MirrorSelf
    {
        /// <summary>Your body is drawn only for this camera: the main one leaves this layer out, as it does the studio.</summary>
        const int Layer = HauntedHeld.StudioLayer;
        const int HighTall = 900, LowTall = 640;
        const float FarM = 9, OffGlassM = 0.015f, HeightM = 1.8f;
        /// <summary>Your torch, come back off the glass onto you.</summary>
        const float BackLight = 1.9f, BackM = 0.6f, BackRangeM = 3.6f, BackAngle = 95, AwayLight = 0.16f, WashLight = 0.3f, WashDark = 0.03f;
        const float UnderLight = 0.08f, LungeBack = 0.07f, LungeHeadM = 0.25f, FaceLight = 0.28f, LungeLeanDeg = 36, FaceUpM = 0.09f, FacePerSec = 26, TiltDeg = 24, ChinDeg = 13, DarkSec = 0.35f, ShakeRad = 0.03f, TapAt = 0.55f, PalmSide = -0.19f, StepM = 0.1f;
        /// <summary>The camera that takes the reflection: the picture's last touches are the main view's to make (HauntedPost, HauntedAO).</summary>
        public static Camera Taking;

        readonly Transform glass;
        readonly FoggedGlass fog;
        readonly CharacterBody body;
        readonly BodyPose pose;
        readonly BodyTorch torch;
        readonly Camera cam;
        readonly RenderTexture picture;
        readonly Light back, under, wash;
        readonly Transform head;
        readonly float w, h;
        float side, stand, t = -1, dark;
        bool posed, tapped, stung;
        BodyPose.Wanted wanted, frozen;
        float frozenSide, headUp, headOut, lunging;

        /// <summary>It goes wrong now.</summary>
        public bool Wrong { get { return t >= 0; } }
        /// <summary>How far you are drawn to it while it looks at you: 0 to 1, and back as it comes.</summary>
        public float Draws { get { return !Wrong ? 0 : Ease(t / (N("stillSec") + N("palmSec") * 0.8f)); } }
        /// <summary>How far its palm is turned on the glass (BodyPose.PalmTurn).</summary>
        public float PalmTurn { get { return posed ? pose.PalmTurn : 0; } }
        /// <summary>It comes at you: a start, for you and for friends to see.</summary>
        public Action Lunged = () => { };

        /// <summary>Null without the character's art.</summary>
        public static MirrorSelf Make(FoggedGlass fog, string character)
        {
            bool low = HauntedQuality.Current == HauntedQuality.Level.Low;
            // Seen this near, always the full model: it is one body, and only while you work.
            var body = CharacterBody.Make(character, false, HeightM);
            if (body == null) return null;
            var pose = BodyPose.Make(body.Root.transform, character);
            if (pose == null) { body.Destroy(); return null; }
            return new MirrorSelf(fog, character, body, pose, low);
        }

        MirrorSelf(FoggedGlass fog, string character, CharacterBody body, BodyPose pose, bool low)
        {
            this.fog = fog;
            this.body = body;
            this.pose = pose;
            glass = fog.Glass;
            w = (float)HandsConfig.N("wipe", "widthM");
            h = (float)HandsConfig.N("wipe", "heightM");
            torch = BodyTorch.Make(character, pose.TorchAt);
            foreach (var x in body.Root.GetComponentsInChildren<Transform>(true))
                if (x.name.EndsWith(":Head")) head = x;
            foreach (var r in body.Root.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = Layer;
                r.renderingLayerMask |= HeldTorch.LightLayer;
            }
            body.Animation.Play("idle");
            picture = new RenderTexture(Mathf.RoundToInt((low ? LowTall : HighTall) * w / h), low ? LowTall : HighTall, 24, RenderTextureFormat.DefaultHDR) { name = "Mirror", wrapMode = TextureWrapMode.Clamp };
            cam = new GameObject("Mirror camera").AddComponent<Camera>();
            cam.enabled = false;
            cam.targetTexture = picture;
            cam.depth = -20;
            cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = HauntedHeld.WorldMask & ~(1 << HauntedHeld.LabelLayer) | 1 << Layer;
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>().renderShadows = false;
            Taking = cam;
            back = MakeLight(LightType.Spot, BackRangeM);
            back.spotAngle = BackAngle;
            back.innerSpotAngle = BackAngle * 0.4f;
            under = MakeLight(LightType.Point, 1.6f);
            wash = MakeLight(LightType.Point, 2.2f);
            fog.Mirror.sharedMaterial.mainTexture = picture;
        }

        static Light MakeLight(LightType type, float range)
        {
            var go = new GameObject("Mirror light");
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = Shapes.Hex(0xfff0d8);
            l.range = range;
            l.shadows = LightShadows.None;
            l.intensity = 0;
            go.AddComponent<UniversalAdditionalLightData>().renderingLayers = HeldTorch.LightLayer;
            return l;
        }

        public void Destroy()
        {
            fog.Mirror.enabled = false;
            fog.Mirror.sharedMaterial.mainTexture = null;
            if (Taking == cam) Taking = null;
            cam.targetTexture = null;
            Object.Destroy(cam.gameObject);
            Object.Destroy(back.gameObject);
            Object.Destroy(under.gameObject);
            Object.Destroy(wash.gameObject);
            body.Destroy();
            Object.Destroy(picture);
        }

        public void GoWrong()
        {
            if (Wrong) return;
            t = 0;
            frozen = wanted;
            frozenSide = side;
            tapped = stung = false;
            Debug.Log("The reflection stops copying you");
        }

        /// <summary>Over at once: a hunt, a meeting.</summary>
        public void Calm()
        {
            if (Wrong) { t = -1; under.intensity = 0; }
        }

        /// <summary>A test run's own (-softLight), never kept.</summary>
        static readonly bool TestSoft = Array.IndexOf(Environment.GetCommandLineArgs(), "-softLight") >= 0;

        static float N(string key) { return (float)HandsConfig.N("wipe", key); }
        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        /// <summary>
        /// Each frame you work: where your eyes are, the floor, where your palm is (the world) and whether it is
        /// on the glass, your look's pitch, and whether your torch is lit and pointed here (0 to 1).
        /// </summary>
        public void Update(Vector3 eye, float floorY, Vector3 palm, bool wiping, float pitchDeg, float lit, float dt)
        {
            var front = -glass.forward;
            var local = Quaternion.Inverse(glass.rotation) * (eye - glass.position);
            var on = Quaternion.Inverse(glass.rotation) * (palm - glass.position);
            float want = Mathf.Clamp(local.x * 0.5f, -0.15f, 0.15f) + BodyPose.WipeSide(on.x, on.y);
            side = posed ? Mathf.Lerp(side, want, 1 - Mathf.Exp(-5 * dt)) : want;
            stand = Wrong ? stand : posed ? Mathf.Lerp(stand, BodyPose.WipeOff(on.y), 1 - Mathf.Exp(-5 * dt)) : BodyPose.WipeOff(on.y);
            wanted = new BodyPose.Wanted
            {
                Up = true, Torch = true, TorchOn = lit > 0.05f, Thing = "", Pour = -1, PitchDeg = Mathf.Clamp(pitchDeg, -25, 12),
                Facing = Quaternion.LookRotation(-front), Wipe = true, Pressed = wiping, At = palm, Pane = front, Exact = true,
            };
            float shift = 0, up = 0;
            if (Wrong) Wrongly(eye, dt, ref shift, ref up);
            else headUp = headOut = 0;
            var root = body.Root.transform;
            root.SetPositionAndRotation(glass.position + front * (stand - shift) + glass.right * (Wrong ? frozenSide : side), Quaternion.LookRotation(-front));
            root.position = new Vector3(root.position.x, floorY + up, root.position.z);
            if (torch != null) torch.Glow(lit > 0.05f);
            // From behind the glass, through it, as the eye sees it.
            float away = Mathf.Max(0.12f, Vector3.Dot(eye - glass.position, front));
            cam.transform.SetPositionAndRotation(eye - front * (2 * away), Quaternion.LookRotation(front));
            var c = Quaternion.Inverse(cam.transform.rotation) * (glass.position - cam.transform.position);
            // The glass and what lies on it are on a layer this camera does not draw; what stands before it is all here, up to the glass.
            float near = away - OffGlassM, k = near / away;
            cam.nearClipPlane = near;
            cam.farClipPlane = away + FarM;
            cam.projectionMatrix = Matrix4x4.Frustum((c.x - w / 2) * k, (c.x + w / 2) * k, (c.y - h / 2) * k, (c.y + h / 2) * k, near, away + FarM);
            dark = Mathf.MoveTowards(dark, 0, dt / DarkSec);
            cam.enabled = true;
            fog.Mirror.enabled = true;
            // What comes back off the room onto the glass and your hand: the fog is seen away from the torch's spot too.
            wash.transform.position = eye + Vector3.up * 0.15f - glass.right * 0.2f;
            wash.intensity = Mathf.Lerp(WashDark, WashLight, lit) * (1 - dark);
            back.transform.SetPositionAndRotation(glass.position - front * BackM + Vector3.up * 0.05f, Quaternion.LookRotation(front + Vector3.down * 0.05f));
            back.intensity = Mathf.Lerp(AwayLight, BackLight, lit) * (1 - dark) * (Wrong ? Mathf.Lerp(0.7f, LungeBack, lunging) : 1);
            under.transform.position = head != null ? head.position - Vector3.up * 0.28f + root.forward * 0.36f : root.position + Vector3.up * 1.2f + root.forward * 0.2f;
        }

        /// <summary>The three parts: still, the palm, the lunge.</summary>
        void Wrongly(Vector3 eye, float dt, ref float shift, ref float up)
        {
            float still = N("stillSec"), press = N("palmSec"), lunge = N("lungeSec");
            t += dt;
            lunging = 0;
            wanted = frozen;
            float turn = Ease((t - still * 0.4f) / (still * 0.6f));
            wanted.PitchDeg = Mathf.Lerp(frozen.PitchDeg, 0, turn);
            under.intensity = UnderLight * 0.5f * Ease((t - still * 0.5f) / still);
            if (t < still) return;
            // Its hand leaves yours and comes to the glass before your face.
            float reach = Ease((t - still) / (press * 0.6f));
            var spot = glass.position - glass.up * 0.03f + glass.right * PalmSide;
            wanted.At = Vector3.Lerp(frozen.At, spot, reach);
            wanted.Pressed = true;
            shift = StepM * reach;
            if (!tapped && t > still + press * TapAt)
            {
                tapped = true;
                TaskSounds.Play("glassPalm");
                fog.Breathe(PalmSide + 0.03f, 0.1f);
            }
            if (t < still + press) return;
            float l = (t - still - press) / lunge, fast = Ease(l * 3);
            if (!stung)
            {
                stung = true;
                TaskSounds.Play("mirrorSting");
                Lunged();
                Debug.Log("The reflection comes at you");
            }
            // Its face comes to yours, however tall it is.
            if (head != null)
            {
                float k = 1 - Mathf.Exp(-FacePerSec * dt);
                headOut += (Vector3.Dot(head.position - glass.position, -glass.forward) - LungeHeadM) * k;
                headUp += (eye.y - head.position.y - FaceUpM) * k;
                frozenSide += Vector3.Dot(eye - head.position, glass.right) * k;
            }
            shift += headOut;
            up = headUp;
            wanted.LeanDeg = LungeLeanDeg * fast;
            lunging = fast;
            // Photosensitive: a soft glow that comes and goes, and no sudden dark (GDD 23).
            bool soft = Options.Photosensitive || TestSoft;
            float glow = soft ? 0.6f * Ease(l * 1.5f) : 1;
            if (soft) dark = Ease((l - 0.5f) * 2);
            under.intensity = FaceLight * glow * (soft ? 1 - dark : 1);
            if (l < 1) return;
            t = -1;
            under.intensity = 0;
            dark = 1;
        }

        /// <summary>After the clip has posed the bones.</summary>
        public void LateUpdate(float dt)
        {
            if (!cam.enabled) return;
            body.AfterAnimation();
            if (!posed) { pose.Snap(wanted); posed = true; }
            pose.Apply(wanted, dt);
            if (!Wrong || head == null) return;
            // The head goes over to one side as no neck of yours does now, and looks up from under its brow.
            float still = N("stillSec"), over = Ease((t - still * 0.45f) / (still * 0.8f));
            head.rotation = Quaternion.AngleAxis(TiltDeg * over, body.Root.transform.forward) * Quaternion.AngleAxis(ChinDeg * over, body.Root.transform.right) * head.rotation;
        }
    }
}

using System;
using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Haunted.Game
{
    /// <summary>
    /// One player's copy of a character (client/src/characterModels.ts CharacterModels.body): its own
    /// bones and materials, the shared clips, standing on the floor at its root, facing forward,
    /// config.body.heightM tall.
    /// </summary>
    public class CharacterBody
    {
        public readonly GameObject Root;
        public readonly Animation Animation;
        readonly Transform hips;
        /// <summary>The animations' hips movement scaled to this body's legs.</summary>
        readonly float legs;
        Vector3 hipsSet;
        readonly List<(Material material, int property, Color colour)> materials = new List<(Material, int, Color)>();

        const string HipsName = "mixamorig:Hips";
        const string HeadTopName = "mixamorig:HeadTop_End";
        static readonly int BaseColorFactor = Shader.PropertyToID("baseColorFactor");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        CharacterBody(GameObject root, Animation animation, Transform hips, float legs)
        {
            Root = root;
            Animation = animation;
            this.hips = hips;
            this.legs = legs;
        }

        /// <summary>A fresh body of this character (its Low copy for Low), or null without its art.</summary>
        public static CharacterBody Make(string character, bool low, float heightM)
        {
            var art = CharacterArt.Load();
            var c = art != null ? art.Of(character) : null;
            var source = c == null ? null : low && c.low != null ? c.low : c.model;
            if (source == null) return null;
            var body = FromModel(source, character + (low ? " (Low)" : ""), heightM);
            if (body != null) HandProps.Remove(body.Root);
            return body;
        }

        /// <summary>A fresh body of any model on the players' skeleton (the ghost's too), with the shared clips; null without the clips.</summary>
        public static CharacterBody FromModel(GameObject source, string label, float heightM)
        {
            var art = CharacterArt.Load();
            if (art == null || source == null) return null;
            var copy = Object.Instantiate(source);
            Transform top = null, hips = null;
            foreach (var t in copy.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == HeadTopName) top = t;
                else if (t.name == HipsName) hips = t;
            }
            // glTFast makes a lone glTF root node (the Armature, at 1/100 scale) the copy itself: put it
            // under a body of its own, named as the clips' paths ("Armature/mixamorig:Hips") expect.
            var root = new GameObject("Body " + label);
            if (hips != null && hips.parent == copy.transform) copy.name = "Armature";
            copy.transform.SetParent(root.transform, false);
            // Measured standing, before it is placed: scaled to config.body.heightM.
            float topY = top != null ? top.position.y : heightM;
            root.transform.localScale = Vector3.one * (heightM / Mathf.Max(0.01f, topY));
            float legs = hips != null && art.animHipsM > 0 ? hips.localPosition.magnitude / art.animHipsM : 1;
            var animation = root.AddComponent<Animation>();
            animation.cullingType = AnimationCullingType.AlwaysAnimate;
            animation.playAutomatically = false;
            foreach (var clip in art.clips) animation.AddClip(clip, clip.name);
            var body = new CharacterBody(root, animation, hips, legs);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                // Bounds are from the standing pose; a body lying down or crawling would be culled wrongly.
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
                // The browser lights people by the torches and the night fill only: no room reflection,
                // no shadows. Light probes "off" would drop the fill too; the scene has none of its
                // own, so blending them is the fill (the ambient probe) alone.
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var materials = Characters.BackThenFront(r, r.materials);
                r.materials = materials;
                foreach (var m in materials)
                {
                    int property = m.HasProperty(BaseColorFactor) ? BaseColorFactor : m.HasProperty(BaseColor) ? BaseColor : 0;
                    if (property != 0) body.materials.Add((m, property, m.GetColor(property)));
                }
            }
            var shaders = new HashSet<string>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) shaders.Add(m == null ? "none" : m.shader.name + (m.shader.isSupported ? "" : " (unsupported)"));
            Debug.Log("Body " + label + ": " + root.GetComponentsInChildren<Renderer>(true).Length + " pieces, scale " + root.transform.localScale.x.ToString("0.000") + ", head top " + topY.ToString("0.00") + " m, legs " + legs.ToString("0.00") + ", " + art.clips.Count + " clips, shaders " + string.Join(", ", shaders));
            return body;
        }

        /// <summary>After the clip has posed the bones: the hips' movement scaled to this body's legs.</summary>
        public void AfterAnimation()
        {
            if (hips == null || legs == 1) return;
            // Only when the clip set it this frame; otherwise it would grow every frame.
            if (hips.localPosition == hipsSet) return;
            hipsSet = hips.localPosition * legs;
            hips.localPosition = hipsSet;
        }

        /// <summary>Every material's own colour times this (in linear light), as three multiplies them.</summary>
        public void Tint(Color tint)
        {
            var t = tint.linear;
            foreach (var (material, property, colour) in materials)
            {
                if (property == 0) continue;
                var c = colour.linear;
                material.SetColor(property, new Color(c.r * t.r, c.g * t.g, c.b * t.b, c.a * t.a).gamma);
            }
        }

        /// <summary>What the body holds is tinted with it: its pieces' own copies of their materials.</summary>
        public void Adopt(GameObject thing)
        {
            foreach (var r in thing.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials)
                {
                    int property = m.HasProperty(BaseColorFactor) ? BaseColorFactor : m.HasProperty(BaseColor) ? BaseColor : 0;
                    materials.Add((m, property, property != 0 ? m.GetColor(property) : Color.white));
                }
        }

        public void Destroy()
        {
            foreach (var (material, _, _) in materials) Object.Destroy(material);
            Object.Destroy(Root);
        }
    }

    /// <summary>
    /// Everyone else (client/src/remotePlayers.ts): their character's body, animated by what they are
    /// doing (characterModels.ts chooseClip), a nameless shadow in the dark until you can tell who
    /// they are (GDD 22.2), a name over the head, and their torch. A plain body stands in until a
    /// character is dealt. Drawn config.net.interpolationMs in the past, blending between the two
    /// server states around that moment, so they move smoothly between the server's 20 updates a second.
    /// </summary>
    public class RemotePlayers
    {
        class Snapshot
        {
            public double Time, X, Z, Yaw, Pitch;
            public bool Crouching;
        }

        /// <summary>What the server says about a player now (the newest state, not blended).</summary>
        public class Latest
        {
            public string Name = "", Health = "alive", Character = "", Colour;
            public bool FlashlightOn, Visible;
            /// <summary>What is in their hand ("": nothing), and whether a relic glows through their bag (GDD 26.18).</summary>
            public string Holding = "";
            public bool Relic;
            /// <summary>Where they are in the simulation (the dead: where their body lies).</summary>
            public double X, Z;
        }

        class View
        {
            public GameObject Root;
            /// <summary>The plain body, while no character's model is in.</summary>
            public GameObject Plain;
            public Material PlainMaterial;
            public Transform Head;
            /// <summary>The name over the head: a quad turned to the camera, with its picture (NameLabel).</summary>
            public GameObject Label;
            public Material LabelMaterial;
            public Texture2D LabelPicture;
            public string LabelText;
            public Light Torch;
            public GameObject Held;
            public string HeldKind = "";
            /// <summary>What the body does over its clips, and what is in its own hands (GDD 26.18).</summary>
            public BodyPose Pose;
            public BodyTorch Beam;
            public Lighter Lighter;
            public bool PoseKnown;
            public double SimX, SimZ, Pitch, Yaw;
            public bool Crouching;
            /// <summary>How far the drawn body has stepped from where the server has it, to reach what it works at.</summary>
            public Vector3 Step;
            public Work Job;
            public bool Reaching, Kneeling, WasKneeling;
            /// <summary>How high the name is drawn from (metres).</summary>
            public float NameAt;
            public Vector3 ReachAt;
            public double LitAt;
            /// <summary>The flame on their lighter's wick.</summary>
            public GameObject FlameRoot;
            public Flame Flame;
            public Light FlameLight;
            public float FlameLevel;
            public Light RelicGlow;
            /// <summary>Red eyes that glow for a moment after they Summon (GDD 14.2).</summary>
            public GameObject Eyes;
            public double EyesUntil;
            public readonly List<Snapshot> Snapshots = new List<Snapshot>();
            public Latest State = new Latest();

            public CharacterBody Model;
            /// <summary>The character and quality the model is (or is to be) of.</summary>
            public string ModelCharacter = "";
            public bool ModelLow;
            public string Clip;
            public double Speed;
            public Vector3 LastAt;
            public bool HasLast;
            public float BodyTurn;
            /// <summary>0 a nameless shadow, 1 fully recognised; eased toward RevealTarget.</summary>
            public float Reveal, RevealTarget;
        }

        readonly WorldData world;
        readonly double delaySec;
        readonly float height, radius, eyeHeight, crouchEyeHeight;
        readonly Material baseMaterial;
        readonly double coneM, coneHalfAngleDeg;
        /// <summary>remotePlayers.ts: the torch's lens on the head (Unity's z forward), and its colour.</summary>
        static readonly Vector3 RemoteTorchAt = new Vector3(0.2f, -0.25f, 0.2f);
        /// <summary>remotePlayers.ts: a nameless shadow in the dark (GDD 22.2), and a dead body.</summary>
        const int BodyColour = 0x3a3a40;
        const int DeadColour = 0x1a1a1c;
        const float RevealFadePerSec = 6;
        const float LabelAboveHeadM = 0.35f;
        const float NamePerSec = 8;
        const int EyeColour = 0xff2a1a;
        const float EyeRadiusM = 0.035f, EyeApartM = 0.08f;
        /// <summary>Where the red eyes sit in front of the head's centre, on a character model.</summary>
        const float ModelEyesForwardM = 0.11f;
        /// <summary>Seconds one clip blends into the next.</summary>
        const float ClipBlendSec = 0.25f;
        /// <summary>How quickly the measured walking speed follows the real one, per second.</summary>
        const double SpeedSmoothingPerSec = 8;
        /// <summary>The speed (m/s) each moving clip was made at, so feet keep pace with the ground.</summary>
        static readonly Dictionary<string, double> ClipSpeedMps = new Dictionary<string, double> { { "walk", 1.6 }, { "run", 4.2 }, { "crouch-walk", 1.1 }, { "crawl", 0.6 } };
        const double ClipRateMin = 0.6, ClipRateMax = 1.8;
        /// <summary>characterModels.ts: slower than this counts as standing still (m/s).</summary>
        const double MovingMps = 0.2;
        /// <summary>characterModels.ts CRAWL_TURN_RAD: the downed clips lie head toward the body's back, so a crawler turns round.</summary>
        const float CrawlTurnDeg = 180;
        const float CrawlTurnPerSec = 5;
        readonly double walkMps, runMps;
        Material eyeMaterial;
        readonly Dictionary<string, View> views = new Dictionary<string, View>();

        public RemotePlayers(WorldData world, object config, Material baseMaterial)
        {
            this.world = world;
            this.baseMaterial = baseMaterial;
            delaySec = Json.Num(Json.Obj(config, "net"), "interpolationMs") / 1000;
            var body = Json.Obj(config, "body");
            height = (float)Json.Num(body, "heightM");
            radius = (float)Json.Num(body, "radiusM");
            var movement = Json.Obj(config, "movement");
            eyeHeight = (float)Json.Num(movement, "eyeHeightM");
            crouchEyeHeight = (float)Json.Num(movement, "crouchEyeHeightM");
            walkMps = Json.Num(movement, "walk");
            runMps = Json.Num(movement, "run");
            var flashlight = Json.Obj(config, "flashlight");
            coneM = Json.Num(flashlight, "coneM");
            coneHalfAngleDeg = Json.Num(flashlight, "coneHalfAngleDeg");
        }

        public int Count { get { return views.Count; } }

        /// <summary>The players drawn now, by session id.</summary>
        public IEnumerable<string> Ids { get { return views.Keys; } }

        /// <summary>Where a player's head is drawn now (their voice comes from there); null if unknown.</summary>
        public Vector3? PositionOf(string id)
        {
            View v;
            if (!views.TryGetValue(id, out v)) return null;
            return v.Head.position;
        }

        /// <summary>The newest server state of a player, or null.</summary>
        public Latest StateOf(string id)
        {
            View v;
            return views.TryGetValue(id, out v) ? v.State : null;
        }

        /// <summary>A new server state for one player. The dead are placed where their body lies.</summary>
        public void Push(string id, double time, double x, double z, double yaw, double pitch, bool crouching, Latest state)
        {
            View v;
            if (!views.TryGetValue(id, out v))
            {
                v = Create(id);
                views[id] = v;
            }
            v.State = state;
            if (v.LabelText != state.Name) SetName(v, state.Name);
            v.Torch.enabled = state.FlashlightOn;
            if (state.Visible && !v.Root.activeSelf) v.PoseKnown = false;
            v.Root.SetActive(state.Visible);
            ShowHeld(v);
            var last = v.Snapshots.Count > 0 ? v.Snapshots[v.Snapshots.Count - 1] : null;
            if (last != null && last.X == x && last.Z == z && last.Yaw == yaw && last.Pitch == pitch && last.Crouching == crouching)
            {
                last.Time = time; // standing still: keep the newest time so the blend does not stretch
                return;
            }
            v.Snapshots.Add(new Snapshot { Time = time, X = x, Z = z, Yaw = yaw, Pitch = pitch, Crouching = crouching });
            if (v.Snapshots.Count > 30) v.Snapshots.RemoveAt(0);
        }

        /// <summary>In the left hand (the torch is in the right): how far forward, left and up from the feet.</summary>
        static readonly Vector3 RemoteHeldAt = new Vector3(-0.28f, 1.05f, 0.34f);
        const float RelicGlowUpM = 1f, RelicGlowRangeM = 2.5f, RelicGlowIntensity = 0.35f;

        void ShowHeld(View v)
        {
            string kind = v.State.Health == "alive" ? v.State.Holding ?? "" : "";
            // The body's own hand holds the lighter; the rest still hang in front (tasks-v2, M2).
            if (kind == "lighter" && v.Pose != null) kind = "";
            if (kind != v.HeldKind)
            {
                v.HeldKind = kind;
                Object.Destroy(v.Held);
                v.Held = kind == "" ? null : Things.Make(kind);
                if (v.Held != null) v.Held.transform.SetParent(v.Root.transform, false);
            }
            bool glow = v.State.Relic && v.State.Health == "alive";
            if (glow && v.RelicGlow == null)
            {
                v.RelicGlow = new GameObject("Relic glow").AddComponent<Light>();
                v.RelicGlow.transform.SetParent(v.Root.transform, false);
                v.RelicGlow.transform.localPosition = Vector3.up * RelicGlowUpM;
                v.RelicGlow.type = LightType.Point;
                v.RelicGlow.color = Things.Gold;
                v.RelicGlow.range = RelicGlowRangeM;
                v.RelicGlow.intensity = RelicGlowIntensity;
            }
            if (v.RelicGlow != null) v.RelicGlow.enabled = glow;
        }

        const float FlameWideM = 0.022f, FlameTallM = 0.05f, FlameLightIntensity = 0.5f, FlameLightRangeM = 3.2f, FlameLightUpM = 0.11f;

        /// <summary>What a player works at with their lighter, as the server's taskLooks tell it.</summary>
        public class Work
        {
            public Transform At;
            public bool Lit, Open, Caught;
            public int Strikes;
        }

        /// <summary>Nothing solid between two simulation points (the game's collision); for looks only.</summary>
        public Func<double, double, double, double, bool> Clear = (a, b, c, d) => true;

        /// <summary>Every frame: who works at what (GDD 26.18).</summary>
        public void ShowWork(Dictionary<string, Work> work)
        {
            foreach (var kv in views) kv.Value.Job = work.TryGetValue(kv.Key, out var w) ? w : null;
        }

        const float StandOffM = 0.79f, StandSlackM = 0.03f, StepMps = 1.2f, StepBackMaxM = 0.35f, StepInMaxM = 1.4f, NearlyThereM = 0.12f, LowWorkM = 0.95f, KneelSec = 0.5f;
        /// <summary>As far from the thing as every character's arm was checked to reach (BodyCheck), and how far off it they may look.</summary>
        const float ReachSideM = 0.15f, ReachUpM = 0.07f, LookAtM = 0.4f, LookAwayM = 0.5f;

        /// <summary>
        /// A task is worked at from further off than an arm reaches, so the drawn body steps up to it (or a
        /// little back), and away again after. Only a look: the server has them where they were.
        /// </summary>
        Vector3 StepIn(View v, Vector3 pos, float dt)
        {
            var job = v.State.Health == "alive" && v.Pose != null ? v.Job : null;
            var goal = Vector3.zero;
            if (job != null)
            {
                var away = pos - job.At.position;
                away.y = 0;
                float d = away.magnitude;
                if (d > 0.05f && Mathf.Abs(d - StandOffM) > StandSlackM) goal = away / d * Mathf.Clamp(StandOffM - d, -StepInMaxM, StepBackMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            v.Step = v.PoseKnown ? Vector3.MoveTowards(v.Step, goal, StepMps * dt) : goal;
            bool there = (v.Step - goal).magnitude < NearlyThereM;
            v.Reaching = job != null && !job.Caught && there && OnTarget(v, job, pos, out v.ReachAt);
            // Down on their haunches until they are done with it, and not while still walking.
            v.Kneeling = job != null && there && job.At.position.y - pos.y < LowWorkM;
            return v.Step;
        }

        /// <summary>Where the flame is held: the point of what they look along nearest the thing, if it is near it.</summary>
        bool OnTarget(View v, Work job, Vector3 feet, out Vector3 at)
        {
            var thing = job.At.position;
            var eye = feet + Vector3.up * (v.Crouching ? crouchEyeHeight : eyeHeight);
            var look = Coords.Look(v.Yaw, v.Pitch) * Vector3.forward;
            var off = eye + look * Mathf.Max(0.1f, Vector3.Dot(thing - eye, look)) - thing;
            var right = Coords.Facing(v.Yaw) * Vector3.right;
            float side = Mathf.Clamp(Vector3.Dot(off, right), -ReachSideM, ReachSideM), up = Mathf.Clamp(off.y, -ReachUpM, ReachUpM);
            at = thing + right * side + Vector3.up * (up - FlameTallM * 0.85f);
            return off.magnitude < (v.Reaching ? LookAwayM : LookAtM);
        }

        /// <summary>After the clips: the body's pose, and then what stands on it: the torch's light, the lighter's flame, the eyes.</summary>
        void Pose(View v, Camera camera, float dt)
        {
            var root = v.Root.transform;
            bool alive = v.State.Health == "alive";
            var job = alive ? v.Job : null;
            if (job == null || !job.Lit) v.LitAt = Time.timeAsDouble;
            var w = new BodyPose.Wanted
            {
                Up = alive, Torch = true, TorchOn = v.State.FlashlightOn, Thing = alive && (v.State.Holding == "lighter" || job != null) ? "lighter" : "", Pour = -1,
                Facing = root.rotation, PitchDeg = (float)(v.Pitch * Mathf.Rad2Deg),
                Work = v.Reaching, At = v.ReachAt, Open = job != null && job.Open,
                Settled = job != null && job.Lit && Time.timeAsDouble - v.LitAt > HandsConfig.N("lighter", "settleSec"), Strikes = job != null ? job.Strikes : 0,
            };
            if (!v.PoseKnown) { v.Pose.Snap(w); v.PoseKnown = true; }
            v.Pose.Apply(w, dt);
            if (v.Pose.StruckNow) v.Lighter.Strike();
            v.Lighter.Root.gameObject.SetActive(v.Pose.HoldsLighter);
            v.Lighter.Update(dt, job != null && job.Open);
            if (v.Beam != null)
            {
                v.Beam.Root.SetActive(v.Pose.HoldsTorch);
                v.Beam.Glow(v.State.FlashlightOn);
            }
            // Lit from the lens, along the look itself; pulled back out of a wall the hand has gone into.
            var lens = v.Pose.TorchAt.TransformPoint(0, 0, BodyTorch.LensM);
            for (float share = 1; share >= 0; share -= 0.25f)
            {
                var at = new Vector3(Mathf.Lerp(root.position.x, lens.x, share), lens.y, Mathf.Lerp(root.position.z, lens.z, share));
                var off = at - root.position + v.Step;
                if (share > 0 && !Clear(v.SimX, v.SimZ, v.SimX + off.x, v.SimZ - off.z)) continue;
                v.Torch.transform.position = at;
                break;
            }
            v.Torch.transform.rotation = v.Pose.Beam;
            // An arm's length from what it lights, a beam is as dim as your own gets (BeamAdaptation).
            v.Torch.intensity = Torch.Intensity * Mathf.Lerp(1, BeamAdaptation.Min, v.Pose.Working);
            v.Pose.PlaceEyes(v.Eyes.transform);
            Burn(v, job, camera, dt);
        }

        void Burn(View v, Work job, Camera camera, float dt)
        {
            bool on = job != null && job.Lit && v.Pose.HoldsLighter;
            if (!on && v.FlameLevel <= 0) return;
            if (v.FlameRoot == null)
            {
                v.FlameRoot = new GameObject("Lighter lit");
                v.FlameRoot.transform.SetParent(v.Root.transform, false);
                v.Flame = new Flame(v.FlameRoot.transform, FlameWideM, FlameTallM, 1.3f);
                v.FlameLight = new GameObject("Light").AddComponent<Light>();
                v.FlameLight.transform.SetParent(v.FlameRoot.transform, false);
                v.FlameLight.transform.localPosition = new Vector3(0, FlameLightUpM, 0);
                v.FlameLight.type = LightType.Point;
                v.FlameLight.color = Shapes.Hex(0xffa850);
                v.FlameLight.range = FlameLightRangeM;
                v.FlameLight.shadows = LightShadows.None;
            }
            v.FlameLevel = Mathf.MoveTowards(v.FlameLevel, on ? 1 : 0, dt * 6);
            v.FlameRoot.SetActive(v.FlameLevel > 0);
            v.FlameRoot.transform.position = v.Lighter.Wick.position;
            v.Flame.At.position = v.Lighter.Wick.position;
            double t = Time.timeAsDouble;
            v.Flame.Set(v.FlameLevel, t, 0);
            if (camera != null) v.Flame.Face(camera);
            v.FlameLight.intensity = FlameLightIntensity * v.FlameLevel * (Options.Photosensitive ? 1 : 1 + 0.05f * Mathf.Sin((float)(t % 600) * 11));
        }

        public void Remove(string id)
        {
            View v;
            if (!views.TryGetValue(id, out v)) return;
            v.Model?.Destroy();
            Object.Destroy(v.PlainMaterial);
            Object.Destroy(v.LabelMaterial);
            Object.Destroy(v.LabelPicture);
            Object.Destroy(v.Root);
            views.Remove(id);
        }

        /// <summary>Removes players that are no longer in the room.</summary>
        public void Keep(HashSet<string> ids)
        {
            var gone = new List<string>();
            foreach (var id in views.Keys) if (!ids.Contains(id)) gone.Add(id);
            foreach (var id in gone) Remove(id);
        }

        /// <summary>Marks who you can recognise right now (GDD 22.2); the rest stay nameless shadows.</summary>
        public void Reveal(Func<string, bool> recognised)
        {
            foreach (var kv in views) kv.Value.RevealTarget = recognised(kv.Key) ? 1 : 0;
        }

        static GameObject Primitive(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        View Create(string id)
        {
            var v = new View();
            v.Root = new GameObject("Player " + id);
            v.PlainMaterial = new Material(baseMaterial) { color = Shapes.Hex(BodyColour) };
            v.Plain = Primitive(PrimitiveType.Capsule, v.Root.transform, v.PlainMaterial);
            v.Plain.transform.localScale = new Vector3(radius * 2, height / 2, radius * 2);
            v.Plain.transform.localPosition = new Vector3(0, height / 2, 0);

            var head = new GameObject("Head").transform;
            head.SetParent(v.Root.transform, false);
            head.localPosition = new Vector3(0, eyeHeight, 0);
            v.Head = head;

            v.Eyes = new GameObject("Eyes");
            v.Eyes.transform.SetParent(head, false);
            if (eyeMaterial == null) eyeMaterial = Shapes.Mat(Shapes.Hex(EyeColour), Shapes.Look.Unlit);
            foreach (int side in new[] { -1, 1 })
            {
                var eye = Primitive(PrimitiveType.Sphere, v.Eyes.transform, eyeMaterial);
                eye.transform.localPosition = new Vector3(side * EyeApartM, 0, 0);
                eye.transform.localScale = Vector3.one * EyeRadiusM * 2;
            }
            v.Eyes.transform.localPosition = new Vector3(0, 0, radius + 0.01f);
            v.Eyes.SetActive(false);

            // remotePlayers.ts: the torch at the right hip of the head, pointing straight ahead.
            v.Torch = Torch.Make(head, RemoteTorchAt, RemoteTorchAt + Vector3.forward, coneM, coneHalfAngleDeg);

            v.Label = new GameObject("Name");
            v.Label.transform.SetParent(v.Root.transform, false);
            v.Label.transform.localPosition = new Vector3(0, eyeHeight + LabelAboveHeadM, 0);
            v.Label.AddComponent<MeshFilter>().sharedMesh = NameLabel.Quad;
            // Names are hidden by what is nearer and fogged, as the browser's sprites are (Haunted/Label).
            v.LabelMaterial = new Material(Resources.Load<Material>("Materials/Label"));
            var labelRenderer = v.Label.AddComponent<MeshRenderer>();
            labelRenderer.sharedMaterial = v.LabelMaterial;
            // A sprite casts no shadow in three; the quad would darken the wall behind it in the torch.
            labelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            labelRenderer.receiveShadows = false;
            // Out of the occlusion's normals too (HauntedAO), or it would darken a box behind the name.
            v.Label.layer = HauntedHeld.LabelLayer;
            v.Label.SetActive(false);
            return v;
        }

        /// <summary>remotePlayers.ts drawLabel: a new picture for a new name, 0.22 m high.</summary>
        static void SetName(View v, string name)
        {
            v.LabelText = name;
            Object.Destroy(v.LabelPicture);
            v.LabelPicture = null;
            if (string.IsNullOrEmpty(name)) return;
            float widthM;
            v.LabelPicture = NameLabel.Bake(name, out widthM);
            v.LabelMaterial.mainTexture = v.LabelPicture;
            v.Label.transform.localScale = new Vector3(widthM, NameLabel.HeightM, 1);
        }

        /// <summary>This player's eyes glow red for seconds (they just Summoned the ghost).</summary>
        public void GlowEyes(string id, double until)
        {
            View v;
            if (views.TryGetValue(id, out v)) v.EyesUntil = until;
        }

        /// <summary>characterModels.ts chooseClip: which clip a body plays (GDD 9: alive, downed, dead).</summary>
        string ChooseClip(string health, bool crouching, double speed, bool knockedDownDone)
        {
            bool moving = speed > MovingMps;
            if (health == "dead") return "dying";
            if (health == "downed")
            {
                if (!knockedDownDone) return "knocked-down";
                return moving ? "crawl" : "downed-idle";
            }
            if (crouching) return moving ? "crouch-walk" : "crouch-idle";
            if (speed > (walkMps + runMps) / 2) return "run";
            return moving ? "walk" : "idle";
        }

        /// <summary>Swaps in this character's model (Low's copy on Low), or the plain body with none dealt.</summary>
        void UseCharacter(View v, string character, bool low)
        {
            v.Model?.Destroy();
            v.Model = null;
            v.Pose = null;
            v.Beam = null;
            v.Lighter = null;
            v.PoseKnown = false;
            v.Clip = null;
            v.ModelCharacter = character;
            v.ModelLow = low;
            v.Model = string.IsNullOrEmpty(character) ? null : CharacterBody.Make(character, low, height);
            v.Plain.SetActive(v.Model == null);
            if (v.Model == null)
            {
                v.Eyes.transform.localPosition = new Vector3(0, 0, radius + 0.01f);
                v.Eyes.transform.localRotation = Quaternion.identity;
                v.Torch.transform.localPosition = RemoteTorchAt;
                v.Torch.transform.localRotation = Quaternion.identity;
                ShowHeld(v);
                return;
            }
            // Still in its rest pose, before any clip.
            v.Pose = BodyPose.Make(v.Model.Root.transform, character);
            if (v.Pose != null)
            {
                v.Beam = BodyTorch.Make(character, v.Pose.TorchAt);
                v.Lighter = new Lighter(v.Pose.LighterAt);
                v.Lighter.InHand();
                BodyTorch.LikeABody(v.Lighter.Root.gameObject);
                if (v.Beam != null) v.Model.Adopt(v.Beam.Root);
                v.Model.Adopt(v.Lighter.Root.gameObject);
                v.Pose.KeepEyes(new Vector3(0, eyeHeight, radius + 0.01f - ModelEyesForwardM));
            }
            ShowHeld(v);
            v.Model.Root.transform.SetParent(v.Root.transform, false);
            v.Eyes.transform.localPosition = new Vector3(0, 0, radius + 0.01f - ModelEyesForwardM);
            // A player first seen downed or dead is already on the floor.
            if (v.State.Health == "dead") Play(v, "dying", true);
            else if (v.State.Health == "downed") Play(v, "downed-idle", true);
        }

        /// <summary>Blends into a clip; `atEnd` jumps straight to its last frame (a fall that already happened).</summary>
        void Play(View v, string name, bool atEnd = false, float blendSec = ClipBlendSec)
        {
            var animation = v.Model.Animation;
            var next = animation[name];
            if (next == null || v.Clip == name) return;
            bool first = v.Clip == null;
            v.Clip = name;
            if (atEnd || first)
            {
                animation.Play(name);
                if (atEnd) next.time = next.length;
            }
            else
            {
                next.time = 0;
                animation.CrossFade(name, blendSec);
            }
        }

        /// <summary>
        /// Each player in view as drawn this frame, for their footsteps (game.ts playFootsteps reads
        /// remotes.views()): id, feet, crouching, health, hidden.
        /// </summary>
        public void ForEachWalker(Action<string, Vector3, bool, string, bool> walker)
        {
            foreach (var kv in views)
            {
                var v = kv.Value;
                if (v.Snapshots.Count == 0) continue;
                walker(kv.Key, v.Root.transform.position, v.Snapshots[v.Snapshots.Count - 1].Crouching, v.State.Health, !v.State.Visible);
            }
        }

        public void Update(double now, Camera camera)
        {
            double at = now - delaySec;
            float dt = Time.deltaTime;
            bool low = HauntedQuality.Current == HauntedQuality.Level.Low;
            foreach (var v in views.Values)
            {
                var s = v.Snapshots;
                if (s.Count == 0) continue;
                Snapshot a = s[0], b = s[0];
                for (int i = 0; i < s.Count; i++)
                {
                    if (s[i].Time <= at) a = s[i];
                    if (s[i].Time >= at) { b = s[i]; break; }
                    b = s[i];
                }
                double t = b.Time > a.Time ? (at - a.Time) / (b.Time - a.Time) : 1;
                t = Math.Max(0, Math.Min(1, t));
                double x = a.X + (b.X - a.X) * t;
                double z = a.Z + (b.Z - a.Z) * t;
                // A walker crossing a flight's middle jumps between floor areas: do not blend across it.
                Vector3 pos = Levels.LevelOf(world, a.X, a.Z) == Levels.LevelOf(world, b.X, b.Z) ? Coords.Place(world, x, z) : Coords.Place(world, (t < 0.5 ? a : b).X, (t < 0.5 ? a : b).Z);
                double yaw = a.Yaw + Movement.NormalizeAngle(b.Yaw - a.Yaw) * t;
                double pitch = a.Pitch + (b.Pitch - a.Pitch) * t;
                v.SimX = x;
                v.SimZ = z;
                v.Yaw = yaw;
                v.Pitch = pitch;
                v.Crouching = b.Crouching;
                pos += StepIn(v, pos, dt);
                v.Root.transform.position = pos;
                v.Root.transform.rotation = Coords.Facing(yaw);
                v.Head.localRotation = Quaternion.Euler((float)(-pitch * Mathf.Rad2Deg), 0, 0);

                string health = v.State.Health;
                bool lying = health != "alive";
                if (lying)
                {
                    // Downed or dead: lying on the floor.
                    v.Plain.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    v.Plain.transform.localScale = new Vector3(radius * 2, height / 2, radius * 2);
                    v.Plain.transform.localPosition = new Vector3(0, radius, 0);
                    v.Head.localPosition = new Vector3(0, radius, 0);
                }
                else
                {
                    float crouch = b.Crouching ? crouchEyeHeight / eyeHeight : 1;
                    v.Plain.transform.localRotation = Quaternion.identity;
                    v.Plain.transform.localScale = new Vector3(radius * 2, height / 2 * crouch, radius * 2);
                    v.Plain.transform.localPosition = new Vector3(0, height / 2 * crouch, 0);
                    v.Head.localPosition = new Vector3(0, b.Crouching ? crouchEyeHeight : eyeHeight, 0);
                }
                // The name goes down and up with the body, not at once.
                float over = v.Kneeling ? crouchEyeHeight : v.Head.localPosition.y;
                v.NameAt = v.Reveal > 0 ? Mathf.Lerp(v.NameAt, over, 1 - Mathf.Exp(-dt * NamePerSec)) : over;
                v.Label.transform.localPosition = new Vector3(0, v.NameAt + LabelAboveHeadM, 0);
                if (camera != null) v.Label.transform.rotation = camera.transform.rotation;
                v.Eyes.SetActive(now < v.EyesUntil);
                if (v.Held != null) v.Held.transform.localPosition = new Vector3(RemoteHeldAt.x, RemoteHeldAt.y * (b.Crouching ? crouchEyeHeight / eyeHeight : 1), RemoteHeldAt.z);

                if (v.State.Character != v.ModelCharacter || (v.Model != null && v.ModelLow != low)) UseCharacter(v, v.State.Character, low);
                MeasureSpeed(v, pos, dt);
                Animate(v, b.Crouching, dt);
                Fade(v, dt);
            }
        }

        /// <summary>How fast they move across the floor, smoothed (m/s), from where they are drawn.</summary>
        static void MeasureSpeed(View v, Vector3 pos, float dt)
        {
            if (dt > 0 && v.HasLast)
            {
                double now = new Vector2(pos.x - v.LastAt.x, pos.z - v.LastAt.z).magnitude / dt;
                v.Speed += (now - v.Speed) * (1 - Math.Exp(-SpeedSmoothingPerSec * dt));
            }
            v.LastAt = pos;
            v.HasLast = true;
        }

        /// <summary>Picks the clip for what they are doing and keeps its pace (remotePlayers.ts animate).</summary>
        void Animate(View v, bool crouching, float dt)
        {
            if (v.Model == null) return;
            var animation = v.Model.Animation;
            var current = v.Clip != null ? animation[v.Clip] : null;
            // Downed: the fall plays once, then they lie breathing or crawl.
            bool knockedDownDone = v.Clip == "knocked-down"
                ? current != null && current.time >= current.length - ClipBlendSec
                : v.Clip == "downed-idle" || v.Clip == "crawl";
            string want = v.Kneeling ? "crouch-idle" : ChooseClip(v.State.Health, crouching, v.Speed, knockedDownDone);
            Play(v, want, false, v.Kneeling != v.WasKneeling ? KneelSec : ClipBlendSec);
            v.WasKneeling = v.Kneeling;
            var state = animation[want];
            double made;
            if (state != null) state.speed = ClipSpeedMps.TryGetValue(want, out made) ? (float)Math.Max(ClipRateMin, Math.Min(ClipRateMax, v.Speed / made)) : 1;
            // Turned round to crawl, they stay that way while lying there; standing up or a new fall resets it.
            if (want == "crawl") v.BodyTurn = CrawlTurnDeg;
            else if (want != "downed-idle" && want != "dying") v.BodyTurn = 0;
            var body = v.Model.Root.transform;
            float turn = body.localEulerAngles.y;
            if (turn > 180) turn -= 360;
            body.localRotation = Quaternion.Euler(0, turn + (v.BodyTurn - turn) * (1 - Mathf.Exp(-CrawlTurnPerSec * dt)), 0);
        }

        /// <summary>Called after Unity's animations have run this frame.</summary>
        public void LateUpdate(Camera camera)
        {
            foreach (var v in views.Values)
            {
                v.Model?.AfterAnimation();
                if (v.Pose != null && v.Root.activeSelf && v.Snapshots.Count > 0) Pose(v, camera, Time.deltaTime);
            }
        }

        /// <summary>How wide of a body the middle of your beam may be and still light mostly them.</summary>
        const float InBeamM = 0.45f;

        /// <summary>How far along a ray the nearest body drawn stands, or infinity.</summary>
        public float NearestBody(Ray ray)
        {
            float nearest = float.PositiveInfinity;
            foreach (var v in views.Values)
            {
                if (!v.Root.activeSelf || v.Snapshots.Count == 0) continue;
                // Their height's middle, nearer the ray where it can be.
                var feet = v.Root.transform.position;
                float tall = v.State.Health != "alive" ? radius * 2 : v.Kneeling || v.Crouching ? crouchEyeHeight : height;
                var flat = new Vector2(ray.direction.x, ray.direction.z);
                var to = new Vector2(feet.x - ray.origin.x, feet.z - ray.origin.z);
                float along = flat.sqrMagnitude > 1e-4f ? Mathf.Max(0, Vector2.Dot(to, flat) / flat.sqrMagnitude) : 0;
                var body = new Vector3(feet.x, Mathf.Clamp(ray.GetPoint(along).y, feet.y, feet.y + tall), feet.z);
                float ahead = Vector3.Dot(body - ray.origin, ray.direction);
                if (ahead <= 0) continue;
                // Off to the side they count for less, to nothing at the edge of the light: nothing steps as they walk through it.
                float edge = ahead * Mathf.Tan((float)coneHalfAngleDeg * Mathf.Deg2Rad) + radius;
                float off = Mathf.InverseLerp(Mathf.Min(InBeamM, edge * 0.9f), edge, (ray.GetPoint(ahead) - body).magnitude);
                if (off >= 1) continue;
                nearest = Mathf.Min(nearest, Mathf.Max(0.1f, ahead - radius * 0.5f) / (1 - off * off));
            }
            return nearest;
        }

        /// <summary>Eases the name and colour toward what you can see (remotePlayers.ts fade).</summary>
        void Fade(View v, float dt)
        {
            v.Reveal += (v.RevealTarget - v.Reveal) * (1 - Mathf.Exp(-RevealFadePerSec * dt));
            bool dead = v.State.Health == "dead";
            var shadow = Shapes.Hex(BodyColour);
            var own = Coords.ParseColor(v.State.Colour, shadow);
            v.PlainMaterial.color = dead ? Shapes.Hex(DeadColour) : Color.Lerp(shadow.linear, own.linear, v.Reveal).gamma;
            // A model keeps its own colours when recognised and falls to a shadow when not (GDD 22.2).
            if (v.Model != null) v.Model.Tint(dead ? Shapes.Hex(DeadColour) : Color.Lerp(shadow.linear, Color.white, v.Reveal).gamma);
            v.LabelMaterial.SetFloat("_Opacity", v.Reveal);
            v.Label.SetActive(v.Reveal > 0.02f && v.LabelPicture != null);
        }
    }
}

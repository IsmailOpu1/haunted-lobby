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
            /// <summary>The timed action they are at, and how far (0 to 1).</summary>
            public string Action = "";
            public double Progress;
            /// <summary>Where they are in the simulation (the dead: where their body lies).</summary>
            public double X, Z;
        }

        class View
        {
            public GameObject Root;
            /// <summary>Their camera at their eye for a task (Work.CameraUp).</summary>
            public bool CameraUp;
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
            public float BeamLevel = 1;
            public GameObject Held;
            public string HeldKind = "";
            /// <summary>What the body does over its clips, and what is in its own hands (GDD 26.18).</summary>
            public BodyPose Pose;
            public BodyTorch Beam;
            public Lighter Lighter;
            /// <summary>The things the left hand can hold, made once each and hung in it.</summary>
            public readonly Dictionary<string, GameObject> Things = new Dictionary<string, GameObject>();
            /// <summary>What was lying where the hand takes it from, drawn until it does.</summary>
            public GameObject Lies;
            /// <summary>The thing that just came into the hand, from where it was drawn before.</summary>
            public string Coming = "";
            public float ComingLeft;
            public Vector3 ComingAt, ComingScale;
            public Quaternion ComingTurn;
            /// <summary>What the hand is sent to, and where they stood when it began.</summary>
            public bool Fetching;
            public Vector3 FetchAt;
            public double FetchX, FetchZ;
            public Action<Transform> OnLeft;
            public string ActionWas = "";
            public double ProgressWas;
            public float Poured;
            public Stream Salt;
            /// <summary>The way the feet stand (degrees): they follow the look in steps.</summary>
            public float FeetDeg;
            public bool FeetKnown, Stepping, GettingUp;
            public bool PoseKnown;
            public double SimX, SimZ, Pitch, Yaw;
            public bool Crouching;
            /// <summary>How far the drawn body has stepped from where the server has it, to reach what it works at.</summary>
            public Vector3 Step;
            public Work Job;
            public bool Wiping, Playing;
            /// <summary>The way out from the keys they play at (zero: none lately).</summary>
            public Vector3 KeysOut;
            public Vector3 Pane;
            /// <summary>At the clock: the left hand's grip there (none: at their side) and its thing's frame.</summary>
            public string ClockGrip;
            public Quaternion ClockTurn;
            public float FaceWipe;
            public int StartsWas = -1;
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
        readonly object config;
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
            this.config = config;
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

        /// <summary>Where the thing in a player's left hand really is, as their arm is drawn (see BodyPose.HeldThingAt).</summary>
        public bool HeldThing(string id, out Vector3 at, out Quaternion turn)
        {
            View v;
            at = Vector3.zero;
            turn = Quaternion.identity;
            if (!views.TryGetValue(id, out v) || v.Pose == null || !v.Pose.HeldThingAt.HasValue) return false;
            at = v.Pose.HeldThingAt.Value;
            turn = v.Pose.HeldThingTurn;
            return true;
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
            if (kind == "cameraUp") kind = "camera";
            // The body's own hand holds it.
            if (v.Pose != null && Array.IndexOf(BodyPose.Kinds, kind) >= 0) kind = "";
            if (kind != v.HeldKind)
            {
                v.HeldKind = kind;
                Object.Destroy(v.Held);
                v.Held = kind == "" ? null : Things.Big(kind) ? ChoreParts.Hung(kind) : Things.Make(kind);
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
            /// <summary>A bare palm on the glass At instead: whether it is on it, and where (metres from its middle).</summary>
            public bool Wipe, Pressed;
            public float U, V;
            public int Starts;
            /// <summary>A finger on the piano's keys instead: the key it is over and how often it has pressed.</summary>
            public bool Play;
            public PianoKeyboard Board;
            public double Key;
            public int Presses, Wrongs;
            /// <summary>At the clock instead: its door, whether the key is in and held, its turn, and whether a finger sets the hands (GDD 26.18).</summary>
            public WindingClock Wind;
            public float Door, Turn;
            public bool Fitted, Grip, Setting;
            public double Minutes;
            /// <summary>At the switchboard instead (GDD 26.18): its board, and where their left hand is on it (Hand: whether it is
            /// on it), in which grip and turned so.</summary>
            public PlugBoard Plugs;
            /// <summary>At one of the batch-one chores instead (the trunk, the roses, the furnace; GDD 26.18): where they stand
            /// (the world, on the floor), the way they face, down on their knees or not, how far they lean in; the hand as
            /// at the switchboard.</summary>
            public bool Chore, Kneel;
            public Vector3 StandAt, Facing;
            public float LeanDeg;
            public bool Hand;
            public Vector3 HandAt;
            public Quaternion HandTurn;
            public string HandGrip;
            /// <summary>Only their camera at their eye (the guest's task, N7): no work pose, as if they held it up themselves.</summary>
            public bool CameraUp;
        }

        /// <summary>Nothing solid between two simulation points (the game's collision); for looks only.</summary>
        public Func<double, double, double, double, bool> Clear = (a, b, c, d) => true;

        /// <summary>Every frame: who works at what (GDD 26.18).</summary>
        public void ShowWork(Dictionary<string, Work> work)
        {
            foreach (var kv in views)
            {
                var w = work.TryGetValue(kv.Key, out var job) ? job : null;
                kv.Value.CameraUp = w != null && w.CameraUp;
                kv.Value.Job = w != null && w.CameraUp ? null : w;
            }
        }

        /// <summary>At a mirror they stand nearer, move along a little with the hand, and face it.</summary>
        const float WipeStart = 0.9f, FaceWipePerSec = 4;
        /// <summary>Where they stand at the clock: right of its dial and out from it.</summary>
        const float ClockStandRightM = 0.12f, ClockStandOutM = 0.5f;
        /// <summary>Where a friend stands at the switchboard: right of its middle and out from its face (before the desk).</summary>
        const float BoardStandRightM = 0.1f, BoardStandOutM = 0.62f;
        const float StandOffM = 0.79f, StandSlackM = 0.03f, StepMps = 1.2f, StepBackMaxM = 0.35f, StepInMaxM = 1.4f, PlayInMaxM = 2.1f, NearlyThereM = 0.12f, LowWorkM = 0.95f, KneelSec = 0.5f;
        /// <summary>How near the drawn body comes to a thing it takes or gives, how fast, and how low it must be to kneel for it.</summary>
        const float FetchOffM = 0.46f, FetchMps = 1.7f, LowFetchM = 0.5f, WalksOnM = 0.4f, ReachSec = 0.42f, LowReachSec = 0.62f, ComeSec = 0.16f, FallG = 9.8f, GiveHighM = 1.06f, AwaySec = 3;
        /// <summary>As far from the thing as every character's arm was checked to reach (BodyCheck), and how far off it they may look.</summary>
        const float ReachSideM = 0.15f, ReachUpM = 0.07f, LookAtM = 0.4f, LookAwayM = 0.5f;

        /// <summary>
        /// A task is worked at from further off than an arm reaches, so the drawn body steps up to it (or a
        /// little back), and away again after. Only a look: the server has them where they were.
        /// </summary>
        /// <summary>-logFeet: each frame, where a friend's feet, hips and facing are (to find a shake).</summary>
        static readonly bool FeetLog = Array.IndexOf(Environment.GetCommandLineArgs(), "-logFeet") >= 0;
        static void LogFeet(View v, string tag = "FEET")
        {
            Transform Find(string n) { foreach (var t in v.Root.GetComponentsInChildren<Transform>()) if (t.name == "mixamorig:" + n) return t; return null; }
            Transform l = Find("LeftFoot"), r = Find("RightFoot"), h = Find("Hips"), u = Find("LeftUpLeg"), k = Find("LeftLeg");
            if (l == null) return;
            string clips = "";
            var anim = v.Root.GetComponentInChildren<Animation>();
            if (anim != null) foreach (AnimationState s in anim) if (s.weight > 0.01f && anim.IsPlaying(s.name)) clips += s.name + ":" + s.weight.ToString("0.00") + " ";
            Debug.Log(tag + " " + Time.frameCount + " " + Time.time.ToString("0.000") + " play " + v.Playing + " face " + v.FaceWipe.ToString("0.00") + " yaw " + v.Root.transform.eulerAngles.y.ToString("0.0") + " root " + v.Root.transform.position.ToString("F3") + " step " + v.Step.ToString("F3") + " L " + l.position.ToString("F3") + " R " + r.position.ToString("F3") + " hips " + h.position.ToString("F3") + " " + h.eulerAngles.ToString("F1") + " lean " + (v.Pose != null ? v.Pose.Lean : 0).ToString("0.0") + " upL " + u.eulerAngles.ToString("F1") + " kneeL " + k.localEulerAngles.ToString("F1") + " clips " + clips);
        }

        Vector3 StepIn(View v, Vector3 pos, float dt)
        {
            var job = v.State.Health == "alive" && v.Pose != null ? v.Job : null;
            var goal = Vector3.zero;
            if (v.Fetching && (v.Pose == null || !v.Pose.Hand.Busy)) v.Fetching = false;
            bool placing = job == null && v.Pose != null && v.State.Health == "alive" && v.State.Action == "placeRelic";
            if (job == null && (v.Fetching || placing))
            {
                var away = pos - (v.Fetching ? v.FetchAt : RelicSlot);
                away.y = 0;
                float d = away.magnitude;
                if (d > FetchOffM) goal = away / d * Mathf.Max(FetchOffM - d, -StepInMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            if (job != null && job.Wipe)
            {
                goal = job.At.position - job.At.forward * BodyPose.WipeOff(job.V) + job.At.right * BodyPose.WipeSide(job.U, job.V) - pos;
                goal.y = 0;
                goal = Vector3.ClampMagnitude(goal, StepInMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            else if (job != null && job.Wind != null)
            {
                // Before the dial and a little to its right, so the left hand reaches the key, the hands and the door's edge.
                goal = job.Wind.Root.TransformPoint(Shapes.P(ClockStandRightM, 0, WindingClock.DialZ + ClockStandOutM)) - pos;
                goal.y = 0;
                goal = Vector3.ClampMagnitude(goal, StepInMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            else if (job != null && job.Chore)
            {
                // Where the chore is worked from, facing it.
                goal = job.StandAt - pos;
                goal.y = 0;
                goal = Vector3.ClampMagnitude(goal, StepInMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            else if (job != null && job.Plugs != null)
            {
                // Before the desk, a little right of the board's middle, so the left hand reaches the notes' clip, the plugs and the jacks.
                goal = job.Plugs.Root.TransformPoint(PlugBoard.Face(BoardStandRightM, -PlugBoard.BoardY, BoardStandOutM)) - pos;
                goal.y = 0;
                goal = Vector3.ClampMagnitude(goal, StepInMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            else if (job != null && job.Play)
            {
                // At the middle of the tune's keys, their left shoulder to them, along a little with the hand.
                float mid = PianoKeyboard.Along((job.Board.Count - 1) / 2.0), along = PianoKeyboard.Along(job.Key) - mid;
                goal = job.Board.Root.TransformPoint(Shapes.P(mid + BodyPose.PlaySideM + along * BodyPose.PlayAlong, 0, PianoKeyboard.PressZ + BodyPose.PlayOffM)) - pos;
                goal.y = 0;
                // E reaches as far as the piano's ends, so they may have farther to come than to other tasks.
                goal = Vector3.ClampMagnitude(goal, PlayInMaxM);
                v.KeysOut = -job.Board.Root.forward;
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            else if (job != null)
            {
                var away = pos - job.At.position;
                away.y = 0;
                float d = away.magnitude;
                if (d > 0.05f && Mathf.Abs(d - StandOffM) > StandSlackM) goal = away / d * Mathf.Clamp(StandOffM - d, -StepInMaxM, StepBackMaxM);
                if (!Clear(v.SimX, v.SimZ, v.SimX + goal.x, v.SimZ - goal.z)) goal = Vector3.zero;
            }
            // Round the piano's corner, not through it: out from it before along it, and back the same way.
            var by = goal;
            if (v.KeysOut != Vector3.zero)
            {
                var left = goal - v.Step;
                float outward = Vector3.Dot(left, v.KeysOut);
                var along = left - v.KeysOut * outward;
                if (outward > NearlyThereM) by = v.Step + v.KeysOut * outward;
                else if (outward < -NearlyThereM && along.magnitude > NearlyThereM) by = v.Step + along;
                if ((job == null || !job.Play) && left.magnitude < 0.01f) v.KeysOut = Vector3.zero;
            }
            v.Step = v.PoseKnown ? Vector3.MoveTowards(v.Step, by, (v.Fetching ? FetchMps : StepMps) * dt) : goal;
            bool there = (v.Step - goal).magnitude < NearlyThereM;
            v.Reaching = job != null && !job.Wipe && !job.Play && job.Wind == null && job.Plugs == null && !job.Chore && !job.Caught && there && OnTarget(v, job, pos, out v.ReachAt);
            v.Wiping = job != null && job.Wipe && there;
            if (v.Wiping) { v.ReachAt = job.At.position + job.At.right * job.U + job.At.up * job.V; v.Pane = -job.At.forward; }
            v.ClockGrip = null;
            if (job != null && job.Wind != null && there && job.Wind.FriendHand(job.Door, job.Fitted, job.Grip, job.Turn, job.Setting, job.Minutes, out var handAt, out var handTurn, out var grip))
            {
                v.Wiping = true;
                v.ReachAt = handAt;
                v.Pane = -job.Wind.Into;
                v.ClockGrip = grip;
                v.ClockTurn = handTurn;
            }
            // Facing the clock all the while they are at it, the hand on it or not.
            if (job != null && job.Wind != null && there) v.Pane = -job.Wind.Into;
            if (job != null && job.Plugs != null && there)
            {
                // And the switchboard: the left hand on the notes or a plug, in that grip.
                v.Pane = -job.Plugs.Root.forward;
                if (job.Hand)
                {
                    v.Wiping = true;
                    v.ReachAt = job.HandAt;
                    v.ClockGrip = job.HandGrip;
                    v.ClockTurn = job.HandTurn;
                }
            }
            if (job != null && job.Chore && there)
            {
                v.Pane = -job.Facing;
                if (job.Hand)
                {
                    v.Wiping = true;
                    v.ReachAt = job.HandAt;
                    v.ClockGrip = job.HandGrip;
                    v.ClockTurn = job.HandTurn;
                }
            }
            v.Playing = job != null && job.Play && there && goal != Vector3.zero;
            if (v.Playing) { v.ReachAt = job.Board.Spot(job.Key); v.Pane = -job.Board.Root.forward; }
            v.FaceWipe = Mathf.MoveTowards(v.FaceWipe, v.Wiping || v.Playing || job != null && (job.Wind != null || job.Plugs != null || job.Chore) && there ? 1 : 0, dt * FaceWipePerSec);
            // Down on their haunches until they are done with it, and not while still walking.
            v.Kneeling = job != null && job.Chore ? job.Kneel && there : job != null && !job.Play && job.Wind == null && job.Plugs == null && there && job.At.position.y - pos.y < LowWorkM || job == null && v.Fetching && v.FetchAt.y - pos.y < LowFetchM;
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
            string act = alive ? v.State.Action ?? "" : "", holds = alive ? v.State.Holding ?? "" : "";
            v.Poured = act == "salt" ? Mathf.MoveTowards(v.Poured, 1, dt / PourSec) : 0;
            string thing = job != null ? (job.Wipe || job.Play || job.Wind != null || job.Plugs != null || job.Chore ? "" : "lighter") : act == "salt" ? "salt" : act == "placeRelic" ? "relic" : holds == "cameraUp" || v.CameraUp ? "camera" : holds;
            if (!alive || Array.IndexOf(BodyPose.Kinds, thing) < 0) thing = "";
            var w = new BodyPose.Wanted
            {
                Up = alive, Torch = true, TorchOn = v.State.FlashlightOn, Thing = thing,
                Aim = holds == "cameraUp" || v.CameraUp, Pour = act == "salt" ? v.Poured : -1, Place = act == "placeRelic", PlaceAt = RelicSlot,
               
                Facing = root.rotation, PitchDeg = (float)(v.Pitch * Mathf.Rad2Deg),
                Play = v.Playing, Presses = job != null && job.Play ? job.Presses : 0, Wrongs = job != null && job.Play ? job.Wrongs : 0,
                Wipe = v.Wiping, Pressed = job != null && job.Pressed, Pane = v.Pane, Grip = v.ClockGrip, GripTurn = v.ClockTurn,
                Work = v.Reaching, At = v.ReachAt, Open = job != null && job.Open, LeanDeg = job != null && job.Chore ? job.LeanDeg : 0,
                Settled = job != null && job.Lit && Time.timeAsDouble - v.LitAt > HandsConfig.N("lighter", "settleSec"), Strikes = job != null ? job.Strikes : 0,
            };
            if (v.FaceWipe > 0 && v.Pane != Vector3.zero) w.Facing = Quaternion.Slerp(root.rotation, Quaternion.LookRotation(-v.Pane), v.FaceWipe);
            // Something big hangs by its bail from the left hand at their side, the arm down (GDD 26.18, B3): the fist round
            // the roll, which runs the way they face, the palm toward the leg.
            bool hang = alive && job == null && act == "" && Things.Big(holds) && v.PoseKnown && !v.Pose.Hand.Busy;
            if (hang)
            {
                w.Wipe = true;
                w.Exact = false;
                w.At = v.Pose.HangAt(root.rotation);
                w.Pane = -root.forward;
                w.Grip = BodyPose.Handle;
                w.GripTurn = Quaternion.LookRotation(-root.up, root.forward);
            }
            // They start at what they see in the glass.
            int starts = job != null && job.Wipe ? job.Starts : -1;
            if (starts > v.StartsWas && v.StartsWas >= 0 && v.PoseKnown) v.Pose.Scare(WipeStart, 0, false, 0);
            v.StartsWas = starts;
            if (!v.PoseKnown) { v.Pose.Snap(w); v.PoseKnown = true; v.Coming = ""; v.OnLeft = null; v.Fetching = false; DropLies(v); }
            // In its slot: the hand is empty, there is nothing to put in the bag.
            if (v.ActionWas == "placeRelic" && act != "placeRelic" && v.ProgressWas > DoneShare && !v.State.Relic && v.Pose.InHand == "relic") v.Pose.Hand.PutDown();
            v.ActionWas = act;
            if (act != "") v.ProgressWas = v.State.Progress;
            // They walk on from what they were to take.
            if (v.Pose.Hand.Busy && Math.Abs(v.SimX - v.FetchX) + Math.Abs(v.SimZ - v.FetchZ) > WalksOnM) { v.Pose.Hand.Hurry(); v.Fetching = false; }
            if (FeetLog) LogFeet(v, "PRE");
            v.Pose.Apply(w, dt);
            if (FeetLog) LogFeet(v);
            v.Pose.Hand.Tell();
            if (v.Pose.StruckNow) v.Lighter.Strike();
            foreach (var kv in v.Things) kv.Value.SetActive(v.Pose.InHand == kv.Key);
            // The big thing hangs straight down from where the fist really is.
            if (v.Held != null && Things.Big(v.HeldKind))
            {
                bool held = hang && v.Pose.HeldThingAt.HasValue;
                v.Held.SetActive(held);
                if (held) { v.Held.transform.position = v.Pose.HeldThingAt.Value; v.Held.transform.rotation = root.rotation; }
            }
            Come(v, dt);
            PourSalt(v, act, dt);
            if (v.Lies != null && !v.Pose.Hand.Busy) DropLies(v);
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
            float near = NearestBody(new Ray(v.Torch.transform.position, v.Torch.transform.forward), v);
            float level = Mathf.Min(BeamAdaptation.For(near), Mathf.Lerp(1, BeamAdaptation.Min, v.Pose.Working));
            v.BeamLevel = Mathf.Lerp(v.BeamLevel, level, 1 - Mathf.Exp(-BeamAdaptation.RatePerSec * dt));
            v.Torch.intensity = Torch.Intensity * v.BeamLevel;
            v.Pose.PlaceEyes(v.Eyes.transform);
            Burn(v, job, camera, dt);
        }

        const float DoneShare = 0.6f;
        float PourSec { get { return (float)Json.Num(Json.Obj(config, "salt"), "placeSec"); } }

        static Vector3 InHand(string kind) { return kind == "lighter" ? new Vector3(Lighter.InHandScale, Lighter.InHandScale, -Lighter.InHandScale) : Vector3.one; }

        /// <summary>The thing on its last bit of way into the hand.</summary>
        static void Come(View v, float dt)
        {
            if (v.Coming == "") return;
            var t = v.Things[v.Coming].transform;
            var place = v.Pose.PlaceOf(v.Coming);
            v.ComingLeft -= dt;
            float e = Mathf.Clamp01(v.ComingLeft / ComeSec);
            e = e * e * (3 - 2 * e);
            t.localScale = Vector3.Lerp(InHand(v.Coming), v.ComingScale, e);
            t.position = Vector3.Lerp(place.position, v.ComingAt, e);
            t.rotation = Quaternion.Slerp(place.rotation, v.ComingTurn, e);
            if (v.ComingLeft > 0 && v.Pose.InHand == v.Coming) return;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = InHand(v.Coming);
            v.Coming = "";
        }

        /// <summary>The thing in the hand comes into it from there.</summary>
        static void ComesFrom(View v, string kind, Vector3 at, Quaternion turn, Vector3 scale)
        {
            v.Coming = kind;
            v.ComingLeft = ComeSec;
            v.ComingAt = at;
            v.ComingTurn = turn;
            v.ComingScale = kind == "lighter" ? new Vector3(scale.x, scale.y, -scale.z) : scale;
        }

        void PourSalt(View v, string act, float dt)
        {
            bool on = act == "salt" && v.Pose.InHand == "salt" && v.Poured > 0.25f && v.Poured < 1;
            if (v.Salt == null && !on) return;
            if (v.Salt == null) v.Salt = new Stream(v.Root.transform);
            v.Salt.Update(on, v.Things["salt"].transform.TransformPoint(0, Grasp.Of("salt").Half.y, 0), v.Root.transform.position.y, dt);
        }

        /// <summary>Salt running out of a jar: grains that fall to the floor.</summary>
        class Stream
        {
            const int Grains = 26;
            const float ApartSec = 0.018f, SizeM = 0.009f, WideM = 0.012f;
            readonly Transform[] grains = new Transform[Grains];
            readonly float[] age = new float[Grains], from = new float[Grains];
            static Material salt;
            float due;
            int next;

            public Stream(Transform parent)
            {
                if (salt == null) salt = Shapes.Mat(Shapes.Hex(0xf2efe6), Shapes.Look.Lit);
                for (int i = 0; i < Grains; i++)
                {
                    grains[i] = Primitive(PrimitiveType.Cube, parent, salt).transform;
                    grains[i].GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    grains[i].gameObject.SetActive(false);
                }
            }

            public void Update(bool on, Vector3 mouth, float floor, float dt)
            {
                due = on ? due - dt : 0;
                for (; on && due <= 0; due += ApartSec)
                {
                    var g = grains[next];
                    age[next] = Mathf.Min(0.05f, -due);
                    from[next] = mouth.y;
                    g.position = mouth + new Vector3(Mathf.Sin(next * 12.9f), 0, Mathf.Sin(next * 78.2f)) * WideM;
                    g.rotation = Quaternion.Euler(next * 47, next * 91, 0);
                    g.localScale = new Vector3(0.6f, 1.6f, 0.6f) * SizeM;
                    g.gameObject.SetActive(true);
                    next = (next + 1) % Grains;
                }
                for (int i = 0; i < Grains; i++)
                {
                    if (!grains[i].gameObject.activeSelf) continue;
                    age[i] += dt;
                    float y = from[i] - 0.5f * FallG * age[i] * age[i];
                    var p = grains[i].position;
                    grains[i].position = new Vector3(p.x, y, p.z);
                    if (y < floor) grains[i].gameObject.SetActive(false);
                }
            }
        }

        // ------------------------------------------------------------ taking, dropping, giving (GDD 26.18)

        /// <summary>The relic door's slots: where a hand puts a relic.</summary>
        public Vector3 RelicSlot;
        /// <summary>The things lying about: not drawn lying while a hand has them.</summary>
        public Items Items;
        /// <summary>You: the floor under your hands, for what you give a friend or are given.</summary>
        public Func<Vector3> MyHands = () => Vector3.zero;

        class Falling { public GameObject Thing; public Vector3 From, To, Scale, ToScale; public Quaternion Turn, ToTurn; public float Age, Sec; public string Id; }
        readonly List<Falling> falling = new List<Falling>();

        /// <summary>A player whose hands are seen, or null.</summary>
        View Hands(string id) { return id != "" && views.TryGetValue(id, out var v) && v.Pose != null && v.Root.activeSelf && v.PoseKnown && v.State.Health == "alive" ? v : null; }

        /// <summary>What someone's hand just did. me: your own id (your body is not drawn).</summary>
        public void HandMoved(Night.HandMove m, string me)
        {
            if (Array.IndexOf(BodyPose.Kinds, m.Kind) < 0) return;
            var v = Hands(m.By);
            Items.Lying(m.Kind, m.Id, m.X, m.Z, m.HeightM, out var at, out var turn, out var scale);
            if (m.Move == "take")
            {
                if (v == null) return;
                Hurry(v);
                DropLies(v);
                bool low = at.y - v.Root.transform.position.y < LowFetchM;
                Fetch(v, at);
                v.Pose.Hand.Take(m.Kind, at + Vector3.up * (m.Kind == "relic" ? 0 : 0.03f), (low ? LowReachSec : ReachSec) + Far(v, at));
                v.Lies = Things.Make(m.Kind);
                v.Lies.transform.SetPositionAndRotation(at, turn);
                v.Lies.transform.localScale = scale;
                Items.Away(m.Id, AwaySec);
            }
            else if (m.Move == "drop")
            {
                if (v == null) return;
                Hurry(v);
                Items.Away(m.Id, AwaySec);
                v.OnLeft = t =>
                {
                    var thing = Things.Make(m.Kind);
                    falling.Add(new Falling
                    {
                        Thing = thing, From = t.position, Turn = t.rotation, To = at, ToTurn = turn, ToScale = scale, Id = m.Id,
                        Scale = m.Kind == "lighter" ? Vector3.one * Lighter.InHandScale : Vector3.one,
                        Sec = Mathf.Sqrt(2 * Mathf.Max(0.05f, t.position.y - at.y) / FallG),
                    });
                    thing.transform.SetPositionAndRotation(t.position, t.rotation);
                };
                Stay(v);
                v.Pose.Hand.Drop(m.Kind);
            }
            else if (m.Move == "give")
            {
                var to = Hands(m.To);
                if (v == null && to == null) return;
                // Between the two of them, at the height of the hands.
                Vector3 a = v != null ? Feet(v) : m.By == me ? MyHands() : Ahead(to), b = to != null ? Feet(to) : m.To == me ? MyHands() : Ahead(v);
                var middle = v == null ? a : to == null ? b : Vector3.Lerp(a, b, 0.5f);
                middle.y = (v ?? to).Root.transform.position.y + GiveHighM;
                float sec = ReachSec + 0.12f + Mathf.Max(v != null ? Far(v, middle) : 0, to != null ? Far(to, middle) : 0);
                if (v != null && v.Pose.InHand != m.Kind) sec += 0.3f;
                var apart = b - a;
                apart.y = 0;
                if (v != null)
                {
                    Fetch(v, middle);
                    Hurry(v);
                    v.OnLeft = t => { if (to != null) { to.ComingAt = t.position; to.ComingTurn = t.rotation; } };
                    v.Pose.Hand.Give(m.Kind, middle, sec - (v.Pose.InHand != m.Kind ? 0.3f : 0));
                }
                if (to == null) return;
                Fetch(to, middle);
                Hurry(to);
                DropLies(to);
                to.ComingAt = middle;
                to.ComingTurn = to.Root.transform.rotation;
                to.Pose.Hand.Receive(m.Kind, middle + apart.normalized * 0.02f, sec + 0.03f);
            }
        }

        /// <summary>What its hand was at is over, and told at once, before something else begins.</summary>
        static void Hurry(View v)
        {
            v.Pose.Hand.Hurry();
            v.Pose.Hand.Tell();
            v.OnLeft = null;
        }

        static Vector3 Ahead(View v) { return Feet(v) + v.Root.transform.forward * 0.5f; }

        static Vector3 Feet(View v) { return v.Root.transform.position - v.Step; }

        static float Far(View v, Vector3 at)
        {
            var to = at - Feet(v);
            to.y = 0;
            return Mathf.Min(0.6f, Mathf.Max(0, to.magnitude - FetchOffM) / FetchMps);
        }

        static void Fetch(View v, Vector3 at)
        {
            Stay(v);
            v.Fetching = true;
            v.FetchAt = at;
        }

        static void Stay(View v)
        {
            v.Fetching = false;
            v.FetchX = v.SimX;
            v.FetchZ = v.SimZ;
        }

        static void DropLies(View v)
        {
            if (v.Lies != null) Object.Destroy(v.Lies);
            v.Lies = null;
        }

        /// <summary>The hand has it: what lay there lies there no more.</summary>
        static void Took(View v, string kind)
        {
            if (kind == "") return;
            if (v.Lies != null) ComesFrom(v, kind, v.Lies.transform.position, v.Lies.transform.rotation, v.Lies.transform.localScale);
            else ComesFrom(v, kind, v.ComingAt, v.ComingTurn, Vector3.one);
            DropLies(v);
        }

        static void Gone(View v, string kind)
        {
            var left = v.OnLeft;
            v.OnLeft = null;
            left?.Invoke(v.Things[kind].transform);
        }

        void Fall(float dt)
        {
            for (int i = falling.Count - 1; i >= 0; i--)
            {
                var f = falling[i];
                f.Age += dt;
                float t = Mathf.Min(1, f.Age / f.Sec);
                f.Thing.transform.position = new Vector3(Mathf.Lerp(f.From.x, f.To.x, t), Mathf.Lerp(f.From.y, f.To.y, t * t), Mathf.Lerp(f.From.z, f.To.z, t));
                f.Thing.transform.rotation = Quaternion.Slerp(f.Turn, f.ToTurn, t);
                f.Thing.transform.localScale = Vector3.Lerp(f.Scale, f.ToScale, t);
                if (t < 1) continue;
                Object.Destroy(f.Thing);
                Items.Back(f.Id);
                falling.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------ starting at things (D2)

        /// <summary>No two start at once: up to this long after it, each their own.</summary>
        const float StartLateSec = 0.12f;
        static float Late(string id) { return (uint)id.GetHashCode() % 100 / 100f * StartLateSec; }

        /// <summary>
        /// Everyone who could hear or see something starts at it: nearer, more. shield: only those who face it,
        /// with a hand before the eyes. From what all near are told, and for every body alike: nothing in it is a role.
        /// </summary>
        public void Startle(Vector3 at, float withinM, float size, bool shield, string but = "")
        {
            foreach (var id in views.Keys)
            {
                var v = Hands(id);
                if (v == null || id == but) continue;
                var to = Quaternion.Inverse(Coords.Facing(v.Yaw)) * (at - v.Root.transform.position);
                float far = new Vector2(to.x, to.z).magnitude;
                if (Mathf.Abs(to.y) > 2 || far > withinM) continue;
                if (shield && (to.z <= 0 || Mathf.Abs(to.x) > to.z * 1.4f)) continue;
                v.Pose.Scare(size * Mathf.Lerp(1, 0.45f, far / withinM), to.x / Mathf.Max(1, far), shield, Late(id));
            }
        }

        /// <summary>Everyone (the hunt begins).</summary>
        public void StartleAll(float size)
        {
            foreach (var id in views.Keys) Hands(id)?.Pose.Scare(size, 0, false, Late(id));
        }

        /// <summary>The one who works there starts at what went wrong.</summary>
        public void StartleAt(double x, double z, float withinM, float size)
        {
            View nearest = null;
            double best = withinM;
            foreach (var kv in views)
            {
                double d = Math.Sqrt((kv.Value.SimX - x) * (kv.Value.SimX - x) + (kv.Value.SimZ - z) * (kv.Value.SimZ - z));
                if (kv.Value.State.Action != "task" || Hands(kv.Key) == null || d > best) continue;
                best = d;
                nearest = kv.Value;
            }
            nearest?.Pose.Scare(size, 0, false, 0);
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
            DropLies(v);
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
            v.Things.Clear();
            DropLies(v);
            v.Coming = "";
            v.OnLeft = null;
            v.Fetching = v.FeetKnown = false;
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
                v.Things["lighter"] = v.Lighter.Root.gameObject;
                foreach (var kind in BodyPose.Kinds)
                {
                    if (kind == "lighter") continue;
                    v.Things[kind] = Things.Make(kind);
                    v.Things[kind].transform.SetParent(v.Pose.PlaceOf(kind), false);
                }
                foreach (var thing in v.Things.Values) { BodyTorch.LikeABody(thing); v.Model.Adopt(thing); thing.SetActive(false); }
                if (v.Beam != null) v.Model.Adopt(v.Beam.Root);
                v.Pose.Hand.Took = kind => Took(v, kind);
                v.Pose.Hand.Left = (kind, fell) => Gone(v, kind);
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
                // At the keys or the glass the whole of them turns to it, feet and hips too: a back turned alone tips the body over.
                v.Root.transform.rotation = v.FaceWipe > 0 && v.Pane != Vector3.zero ? Quaternion.Slerp(Coords.Facing(yaw), Quaternion.LookRotation(-v.Pane), Mathf.SmoothStep(0, 1, v.FaceWipe)) : Coords.Facing(yaw);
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
                if (v.Held != null && !Things.Big(v.HeldKind)) v.Held.transform.localPosition = new Vector3(RemoteHeldAt.x, RemoteHeldAt.y * (b.Crouching ? crouchEyeHeight / eyeHeight : 1), RemoteHeldAt.z);

                if (v.State.Character != v.ModelCharacter || (v.Model != null && v.ModelLow != low)) UseCharacter(v, v.State.Character, low);
                MeasureSpeed(v, pos, dt);
                Animate(v, b.Crouching, dt);
                Fade(v, camera, dt);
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
            TurnFeet(v, ref want, dt);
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
            if (v.State.Health != "alive") v.GettingUp = true;
            else if (Mathf.Abs(turn) < FeetMostDeg) v.GettingUp = false;
            if (v.State.Health == "alive" && !v.GettingUp) turn = Mathf.DeltaAngle(Facing(v), v.FeetDeg);
            else turn += (v.BodyTurn - turn) * (1 - Mathf.Exp(-CrawlTurnPerSec * dt));
            body.localRotation = Quaternion.Euler(0, turn, 0);
            if (v.GettingUp) v.FeetDeg = Facing(v) + Mathf.Clamp(turn, -FeetMostDeg, FeetMostDeg);
        }

        static float Facing(View v) { return Coords.Facing(v.Yaw).eulerAngles.y; }

        /// <summary>Turning on the spot: how far the look goes before the feet step after it, and how fast they do.</summary>
        const float FeetStepDeg = 38, FeetMostDeg = 46, FeetThereDeg = 3, FeetTurnDegPerSec = 110, FeetMoveDegPerSec = 420;

        /// <summary>On the spot the feet stay where they are, until the look has gone too far round for them: then they step after it.</summary>
        static void TurnFeet(View v, ref string want, float dt)
        {
            float facing = Facing(v), off = Mathf.DeltaAngle(v.FeetDeg, facing);
            bool standing = want == "idle" || want == "crouch-idle" && !v.Kneeling;
            if (!v.FeetKnown || v.Pose == null || v.State.Health != "alive") { v.FeetDeg = facing; v.FeetKnown = true; v.Stepping = false; }
            else if (!standing) { v.FeetDeg = Mathf.MoveTowardsAngle(v.FeetDeg, facing, dt * FeetMoveDegPerSec); v.Stepping = false; }
            else
            {
                if (Mathf.Abs(off) > FeetStepDeg) v.Stepping = true;
                if (v.Stepping) v.FeetDeg = Mathf.MoveTowardsAngle(v.FeetDeg, facing, dt * Mathf.Max(FeetTurnDegPerSec, Mathf.Abs(off) * 5));
                if (Mathf.Abs(Mathf.DeltaAngle(v.FeetDeg, facing)) < FeetThereDeg) v.Stepping = false;
            }
            // Never further round than a back can twist.
            off = Mathf.DeltaAngle(v.FeetDeg, facing);
            if (Mathf.Abs(off) > FeetMostDeg) v.FeetDeg = facing - Mathf.Sign(off) * FeetMostDeg;
            if (v.Stepping) want = want == "idle" ? "walk" : "crouch-walk";
        }

        /// <summary>Called after Unity's animations have run this frame.</summary>
        public void LateUpdate(Camera camera)
        {
            foreach (var v in views.Values)
            {
                v.Model?.AfterAnimation();
                if (v.Pose != null && v.Root.activeSelf && v.Snapshots.Count > 0) Pose(v, camera, Time.deltaTime);
            }
            Fall(Time.deltaTime);
        }

        /// <summary>How wide of a body the middle of your beam may be and still light mostly them.</summary>
        const float InBeamM = 0.45f;

        /// <summary>How far along a ray the nearest body drawn stands, or infinity.</summary>
        public float NearestBody(Ray ray) { return NearestBody(ray, null); }

        float NearestBody(Ray ray, View but)
        {
            float nearest = float.PositiveInfinity;
            foreach (var v in views.Values)
            {
                if (v == but || !v.Root.activeSelf || v.Snapshots.Count == 0) continue;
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
        /// <summary>White clothes an arm's length from your own torch glare: how dark they go there, and from how near.</summary>
        static readonly Dictionary<string, float> GlareDim = new Dictionary<string, float> { { "nurse", 0.2f }, { "journalist", 0.6f }, { "caretaker", 0.3f } };
        const float GlareFarM = 3f, GlareNearM = 0.7f;

        void Fade(View v, Camera camera, float dt)
        {
            v.Reveal += (v.RevealTarget - v.Reveal) * (1 - Mathf.Exp(-RevealFadePerSec * dt));
            bool dead = v.State.Health == "dead";
            var shadow = Shapes.Hex(BodyColour);
            var own = Coords.ParseColor(v.State.Colour, shadow);
            v.PlainMaterial.color = dead ? Shapes.Hex(DeadColour) : Color.Lerp(shadow.linear, own.linear, v.Reveal).gamma;
            // A model keeps its own colours when recognised and falls to a shadow when not (GDD 22.2).
            float glare = 1;
            if (camera != null && v.ModelCharacter != null && GlareDim.TryGetValue(v.ModelCharacter, out float most))
                glare = Mathf.Lerp(most, 1, Mathf.InverseLerp(GlareNearM, GlareFarM, Vector3.Distance(camera.transform.position, v.Head.position)));
            if (v.Model != null) v.Model.Tint(((dead ? Shapes.Hex(DeadColour) : Color.Lerp(shadow.linear, Color.white, v.Reveal).gamma).linear * glare).gamma);
            v.LabelMaterial.SetFloat("_Opacity", v.Reveal);
            v.Label.SetActive(v.Reveal > 0.02f && v.LabelPicture != null);
        }
    }
}

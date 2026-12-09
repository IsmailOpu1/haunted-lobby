using System;
using System.Collections.Generic;
using Haunted.Sim;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Haunted.Game
{
    /// <summary>
    /// The rain and the storm (config storm; tasks-v2 section 6, row 1). In every open-air room of the map (the Garden
    /// Courtyard): rain falling, splashing and ringing the puddles, the ground and walls wet. Lightning, the same strikes
    /// for every player (StormLogic, from the room's code and the night clock): a flash that lights the open rooms only
    /// (its own rendering layer) and every pane of glass that looks out on them, rain on that glass, and the thunder
    /// after it, later and duller the farther it struck. The upper floor's corridors get the windows the courtyard's
    /// walls show from outside. The rain is heard muffled indoors, louder near a door or window to the open, and has its
    /// own volume in the options; thunder is muffled indoors too. Photosensitive mode softens every flash to one swell.
    /// </summary>
    public class Storm
    {
        /// <summary>The rendering layer the lightning lights: the open rooms' builds only.</summary>
        const uint OutdoorLayer = 1u << 5;
        static readonly int FlashId = Shader.PropertyToID("_HauntedFlash"), FlashSkyId = Shader.PropertyToID("_HauntedFlashSky");
        // Looks only (not game numbers): the rain's drops and the lightning's light.
        const float RainTopOverM = 2, RainFallMps = 11, RainSlantMps = 0.7f;
        const int RainHigh = 7500, RainLow = 3000, SplashHigh = 700, SplashLow = 260, RingsHigh = 320;
        /// <summary>The flash: the light from the sky on the baked open rooms (URP patch 11), and on what isn't baked there.</summary>
        const float FlashSkyLux = 0.9f, FlashLux = 1.2f;
        static readonly Color FlashColour = new Color(0.72f, 0.8f, 1f);
        /// <summary>How far from the open air the rain and splashes are still drawn (on the same floor or the one above).</summary>
        const float RainDrawnM = 40;
        /// <summary>The upper floor's windows on the courtyard: the facade's (tools/art/blender/build_room.py facade_windows).</summary>
        const float WindowW = 0.9f, WindowH = 1.5f, FrameW = 0.07f;

        readonly object c;
        StormLogic logic;
        readonly bool test;
        readonly List<Bounds> open = new List<Bounds>();
        readonly List<Vector3> openings = new List<Vector3>();
        readonly ParticleSystem rain, splash, rings;
        readonly Light flash;
        readonly AudioSource rainSound, thunderSound;
        readonly AudioLowPassFilter rainCut, thunderCut;
        readonly AudioClip[] thunder = new AudioClip[3];
        readonly System.Random dice = new System.Random();
        double clock = -1, lastNight = -1, lastNightAt, testFrom = -1;
        int fired = -1, heard = -1;
        float gain, cut = 22000;
        bool drawn = true;

        /// <summary>Test aid (-photoTest): the flash as in Photosensitive mode, without saving the option.</summary>
        public bool PhotoTest;

        /// <summary>Test aid (-flashHold 0.8): the flash held at this all night, to look at what it lights.</summary>
        public float Hold = -1;

        /// <summary>The flash now, 0 to 1 (for the test's pictures).</summary>
        public float Flash { get; private set; }

        public Storm(object config, MapInfo map, WorldData world, DressedRooms dressed, bool test)
        {
            c = Json.Obj(config, "storm");
            this.test = test;
            Shader.SetGlobalFloat(FlashId, 0);
            var root = new GameObject("Storm").transform;
            UnityEngine.Object.DontDestroyOnLoad(root.gameObject);

            // The open rooms, as Unity boxes from their floor up past the eaves; their doors are openings.
            foreach (var r in map.Rooms)
            {
                if (!r.Outdoor) continue;
                var a = Coords.Place(world, r.MinX, r.MinZ);
                var b = Coords.Place(world, r.MaxX, r.MaxZ);
                var box = new Bounds((a + b) / 2, new Vector3(Mathf.Abs(b.x - a.x), 0, Mathf.Abs(b.z - a.z)));
                box.Encapsulate(new Vector3(box.center.x, a.y + (float)world.WallHeightM * 2 + RainTopOverM, box.center.z));
                open.Add(box);
                foreach (var d in map.Doors)
                {
                    bool onX = Math.Abs(d.At.Z - r.MinZ) < 0.01 || Math.Abs(d.At.Z - r.MaxZ) < 0.01, onZ = Math.Abs(d.At.X - r.MinX) < 0.01 || Math.Abs(d.At.X - r.MaxX) < 0.01;
                    if ((onX && d.At.X > r.MinX && d.At.X < r.MaxX) || (onZ && d.At.Z > r.MinZ && d.At.Z < r.MaxZ)) openings.Add(Coords.Place(world, d.At.X, d.At.Z) + Vector3.up);
                }
            }
            if (open.Count == 0) Debug.Log("Storm: no open-air room on this map");

            var shapes = Shapes();
            rain = Particles(root, "Rain", shapes[0], 12000, ParticleSystemRenderMode.Stretch, new Color(0.6f, 0.66f, 0.78f, 0.16f));
            splash = Particles(root, "Splashes", shapes[1], 1500, ParticleSystemRenderMode.Billboard, new Color(0.62f, 0.66f, 0.74f, 0.22f));
            rings = Particles(root, "Rings", shapes[2], 600, ParticleSystemRenderMode.HorizontalBillboard, new Color(0.55f, 0.6f, 0.7f, 0.18f));
            SetUpRain();

            // The flash: a light from the sky that only the open rooms take.
            flash = new GameObject("Lightning").AddComponent<Light>();
            flash.transform.SetParent(root, false);
            flash.type = LightType.Directional;
            flash.color = FlashColour;
            flash.shadows = LightShadows.None;
            // URP takes a light's layers from its own data (as the torch's): the open rooms' only.
            flash.gameObject.AddComponent<UniversalAdditionalLightData>().renderingLayers = OutdoorLayer;
            Shader.SetGlobalVector(FlashSkyId, (Vector4)(FlashColour.linear * FlashSkyLux));
            flash.enabled = false;

            if (dressed != null)
            {
                foreach (var r in map.Rooms)
                    if (r.Outdoor) Wet(dressed.RenderersOf(r.Name));
                Windows(root, map, world, dressed);
            }

            rainSound = Source(root, "Rain", true, out rainCut);
            rainSound.clip = StormSounds.Rain();
            rainSound.timeSamples = dice.Next(rainSound.clip.samples);
            rainSound.Play();
            thunderSound = Source(root, "Thunder", false, out thunderCut);
            for (int i = 0; i < thunder.Length; i++) thunder[i] = StormSounds.Thunder(i, 11 + i);
            thunderSound.clip = thunder[0];
            HauntedQuality.Changed += _ => SetUpRain();
            Debug.Log("Storm: " + open.Count + " open rooms, " + openings.Count + " openings to them");
        }

        double N(string key) { return Json.Num(c, key); }

        /// <summary>The night's strikes, once the room's code and the night's length are known.</summary>
        public void Begin(string roomCode, double nightLengthSec, double nightTimeNow)
        {
            logic = new StormLogic(c, roomCode, nightLengthSec);
            if (test)
            {
                // A try-it run: a strike every 12 s from the third second, near and far by turns.
                logic.Strikes.Clear();
                for (int i = 0; i < 200; i++)
                    logic.Strikes.Add(new StormLogic.Strike { At = 3 + i * 12, Km = i % 3 == 0 ? N("nearKm") : i % 3 == 1 ? (N("nearKm") + N("farKm")) / 2 : N("farKm") * 0.9, Seed = (uint)(i * 2654435761u + 7) });
            }
            // A new night: the clock starts again, and a strike already past (joining late) is neither flashed nor heard.
            clock = -1; lastNight = -1; testFrom = -1;
            fired = heard = test ? -1 : logic.Last(nightTimeNow);
            Debug.Log("Storm: " + logic.Strikes.Count + " strikes tonight, the first at " + (logic.Strikes.Count > 0 ? logic.Strikes[0].At.ToString("0") : "-") + " s");
        }

        /// <summary>
        /// Each frame. nightTime: the server's clock (it updates a few times a second, so it is run on locally between);
        /// night: the night is on (not the lobby or the end). ears: the camera.
        /// </summary>
        public void Update(double now, float dt, double nightTime, bool night, Camera ears)
        {
            var at = ears.transform.position;
            Rain(at);
            Sound(at, dt);
            if (logic == null || !night) { SetFlash(0); return; }
            // The night clock, smooth: it is the server's, run on between its updates, never more than a second off.
            // A try-it run keeps its own clock from the night's start (its server's clock may be frozen for the try).
            if (nightTime != lastNight) { lastNight = nightTime; lastNightAt = now; }
            if (testFrom < 0) testFrom = now;
            double guess = test ? now - testFrom : lastNight + Math.Min(now - lastNightAt, 1.0);
            clock = clock < 0 || Math.Abs(guess - clock) > 1 ? guess : Math.Max(clock, clock + (guess - clock) * Math.Min(1, dt * 4));

            int last = logic.Last(clock);
            if (last > fired)
            {
                fired = last;
                var s = logic.Strikes[last];
                var dir = new StormLogic.Dice(s.Seed);
                dir.Next();
                flash.transform.rotation = Quaternion.Euler(35 + 25 * (float)dir.Next(), 360 * (float)dir.Next(), 0);
                Debug.Log("Lightning " + (last + 1) + ": " + s.Km.ToString("0.0") + " km away, thunder in " + logic.ThunderDelay(s).ToString("0.0") + " s");
            }
            float light = 0;
            if (fired >= 0) light = (float)logic.Flash(logic.Strikes[fired], clock - logic.Strikes[fired].At, PhotoTest || Options.Photosensitive);
            SetFlash(Hold >= 0 ? Hold : light);
            if (heard < fired)
            {
                var s = logic.Strikes[heard + 1];
                if (clock >= s.At + logic.ThunderDelay(s))
                {
                    heard++;
                    Thunder(s, at);
                }
            }
        }

        void SetFlash(float light)
        {
            Flash = light;
            Shader.SetGlobalFloat(FlashId, light);
            // The light itself is only for what isn't baked (the bulbs' glass, the rain lights itself), and it costs a
            // second pass over the open rooms while it shines: on High only. The baked rooms take the flash on Low too.
            flash.enabled = light > 0.002f && drawn && HauntedQuality.Current == HauntedQuality.Level.High;
            flash.intensity = light * FlashLux;
        }

        bool Outdoors(Vector3 at)
        {
            foreach (var b in open)
                if (at.x > b.min.x && at.x < b.max.x && at.z > b.min.z && at.z < b.max.z && at.y > b.min.y - 0.5f && at.y < b.min.y + 3.5f) return true;
            return false;
        }

        /// <summary>The rain is drawn while you are near enough to the open air to see it (not from the far wings or the cellar).</summary>
        void Rain(Vector3 at)
        {
            bool near = false;
            foreach (var b in open)
            {
                var p = b.ClosestPoint(at);
                if (Vector3.Distance(p, at) < RainDrawnM && at.y > b.min.y - 1) near = true;
            }
            if (near == drawn) return;
            drawn = near;
            foreach (var p in new[] { rain, splash, rings })
            {
                if (near) p.Play();
                else p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        /// <summary>The rain's loudness and muffling where you stand, gliding as you move; its own slider and the master on top.</summary>
        void Sound(Vector3 at, float dt)
        {
            float g, hz, d = 0;
            bool outdoors = Outdoors(at);
            if (outdoors) { g = (float)N("rainOutGain"); hz = 22000; }
            else
            {
                d = float.MaxValue;
                foreach (var o in openings) d = Mathf.Min(d, Vector3.Distance(o, at));
                float share = Mathf.Clamp01(1 - d / (float)N("openingM"));
                share *= share;
                g = Mathf.Lerp((float)N("rainInGain"), (float)N("rainOpeningGain"), share);
                hz = Mathf.Lerp((float)N("inCutHz"), (float)N("openingCutHz"), share);
            }
            float k = 1 - Mathf.Exp(-dt / 0.35f);
            gain += (g - gain) * k;
            cut += (hz - cut) * k;
            rainCut.cutoffFrequency = cut;
            rainSound.volume = gain * Options.RainVolume / 100f * TaskSounds.Out;
            // A test run (the sound can't be recorded muted): what the rain is set to where you stand, every 2 s.
            if (test && Time.time >= soundLogAt)
            {
                soundLogAt = Time.time + 2;
                Debug.Log("Rain sound: " + (outdoors ? "outdoors" : "indoors, " + d.ToString("0.0") + " m from an opening") + ", gain " + gain.ToString("0.000") + ", muffled above " + cut.ToString("0") + " Hz");
            }
        }

        float soundLogAt;

        void Thunder(StormLogic.Strike s, Vector3 at)
        {
            float near = (float)logic.Nearness(s);
            bool outside = Outdoors(at);
            int kind = near > 0.66f ? 0 : near > 0.33f ? 1 : 2;
            thunderCut.cutoffFrequency = outside ? 22000 : 700;
            thunderSound.pitch = 0.92f + 0.16f * (float)new StormLogic.Dice(s.Seed ^ 0x5bd1e995u).Next();
            float v = (float)N("thunderGain") * (0.45f + 0.55f * near) * (outside ? 1 : (float)N("thunderInShare"));
            thunderSound.PlayOneShot(thunder[kind], v * Options.RainVolume / 100f * TaskSounds.Out);
            Debug.Log("Thunder: " + (kind == 0 ? "near" : kind == 1 ? "rolling" : "far") + ", " + (outside ? "outside" : "inside"));
        }

        static AudioSource Source(Transform root, string name, bool loop, out AudioLowPassFilter cut)
        {
            var go = new GameObject(name + " sound");
            go.transform.SetParent(root, false);
            var s = go.AddComponent<AudioSource>();
            s.spatialBlend = 0;
            s.loop = loop;
            s.volume = 0;
            s.dopplerLevel = 0;
            cut = go.AddComponent<AudioLowPassFilter>();
            cut.lowpassResonanceQ = 0.8f;
            cut.cutoffFrequency = 22000;
            return s;
        }

        // ---------- The rain you see ----------

        ParticleSystem Particles(Transform root, string name, Texture2D shape, int most, ParticleSystemRenderMode mode, Color colour)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var p = go.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.maxParticles = most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = colour;
            main.playOnAwake = false;
            main.startSpeed = 0;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            var m = new Material(Shader.Find("Haunted/Rain"));
            m.SetTexture("_MainTex", shape);
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.renderingLayerMask = 1;
            go.layer = 0;
            return p;
        }

        /// <summary>The drops for the open rooms (the first: rain falls in a box over each of them alike), by the quality level.</summary>
        void SetUpRain()
        {
            if (open.Count == 0) return;
            var b = open[0];
            bool high = HauntedQuality.Current == HauntedQuality.Level.High;
            float floor = b.min.y, top = b.max.y;
            {
                var main = rain.main;
                main.startLifetime = (top - floor) / RainFallMps;
                main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.014f);
                var shape = rain.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.position = Vector3.zero;
                shape.scale = new Vector3(b.size.x, 0.01f, b.size.z);
                rain.transform.position = new Vector3(b.center.x, top, b.center.z);
                var v = rain.velocityOverLifetime;
                v.enabled = true;
                v.space = ParticleSystemSimulationSpace.World;
                v.x = new ParticleSystem.MinMaxCurve(RainSlantMps * 0.8f, RainSlantMps * 1.2f);
                v.y = new ParticleSystem.MinMaxCurve(-RainFallMps * 1.05f, -RainFallMps * 0.95f);
                v.z = new ParticleSystem.MinMaxCurve(RainSlantMps * 0.2f, RainSlantMps * 0.4f);
                var e = rain.emission;
                e.rateOverTime = high ? RainHigh : RainLow;
                var r = rain.GetComponent<ParticleSystemRenderer>();
                r.velocityScale = 0.035f;
                r.lengthScale = 1;
            }
            foreach (var p in new[] { splash, rings })
            {
                bool ring = p == rings;
                var main = p.main;
                main.startLifetime = ring ? new ParticleSystem.MinMaxCurve(0.45f, 0.7f) : new ParticleSystem.MinMaxCurve(0.08f, 0.15f);
                main.startSize = ring ? new ParticleSystem.MinMaxCurve(0.18f, 0.3f) : new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                var shape = p.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(b.size.x - 0.3f, 0.001f, b.size.z - 0.3f);
                p.transform.position = new Vector3(b.center.x, floor + (ring ? 0.012f : 0.03f), b.center.z);
                var size = p.sizeOverLifetime;
                size.enabled = true;
                size.size = ring ? new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 0.1f, 1, 1)) : new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.2f));
                var fade = p.colorOverLifetime;
                fade.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(ring ? 0.6f : 0.8f, 0.3f), new GradientAlphaKey(0, 1) });
                fade.color = g;
                var e = p.emission;
                e.rateOverTime = ring ? (high ? RingsHigh : 0) : (high ? SplashHigh : SplashLow);
            }
            if (drawn) { rain.Play(); splash.Play(); rings.Play(); }
        }

        /// <summary>The drops' shapes, drawn here: a soft streak, a splash's crown of droplets, a ring on water.</summary>
        static Texture2D[] Shapes()
        {
            var streak = new Texture2D(8, 64, TextureFormat.RGBA32, true);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 8; x++)
                {
                    float across = Mathf.Exp(-Mathf.Pow((x + 0.5f - 4) / 1.6f, 2)), along = Mathf.Sin(Mathf.PI * (y + 0.5f) / 64);
                    streak.SetPixel(x, y, new Color(1, 1, 1, across * along * along));
                }
            var crown = new Texture2D(32, 32, TextureFormat.RGBA32, true);
            var r = new System.Random(5);
            var drops = new List<Vector3>();
            for (int i = 0; i < 9; i++)
            {
                double a = Math.PI * (0.1 + 0.8 * r.NextDouble()), d = 6 + 7 * r.NextDouble();
                drops.Add(new Vector3(16 + (float)(Math.Cos(a) * d), 6 + (float)(Math.Sin(a) * d), 0.9f + (float)r.NextDouble()));
            }
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float a = 0;
                    foreach (var p in drops) a = Mathf.Max(a, Mathf.Clamp01(1.5f - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), p) / p.z * 1.2f));
                    // The little sheet of water thrown up where it struck.
                    float sheet = Mathf.Clamp01(1 - Mathf.Abs(y + 0.5f - 5) / 3) * Mathf.Clamp01(1 - Mathf.Abs(x + 0.5f - 16) / 9) * 0.6f;
                    crown.SetPixel(x, y, new Color(1, 1, 1, Mathf.Max(a, sheet)));
                }
            var ring = new Texture2D(64, 64, TextureFormat.RGBA32, true);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32, 32)) / 32;
                    float a = Mathf.Exp(-Mathf.Pow((d - 0.82f) / 0.06f, 2)) + 0.4f * Mathf.Exp(-Mathf.Pow((d - 0.62f) / 0.05f, 2));
                    ring.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a)));
                }
            foreach (var t in new[] { streak, crown, ring }) { t.wrapMode = TextureWrapMode.Clamp; t.Apply(true); }
            return new[] { streak, crown, ring };
        }

        // ---------- The open rooms wet, and lit by the lightning ----------

        static readonly string[] Colour = { "baseColorFactor", "_BaseColor" };
        static readonly string[] Rough = { "roughnessFactor" };

        /// <summary>Everything in the open rooms' builds: darker and glossier (wet), and lit by the flash.</summary>
        static void Wet(IReadOnlyList<MeshRenderer> renderers)
        {
            var made = new Dictionary<Material, Material>();
            int n = 0;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.renderingLayerMask |= OutdoorLayer;
                var shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    var m = shared[i];
                    if (m == null || m.name.Contains("glass") || r.name.StartsWith("bulb_", StringComparison.Ordinal)) continue;
                    if (!made.TryGetValue(m, out var wet))
                    {
                        wet = new Material(m) { name = m.name + " (wet)" };
                        foreach (var key in Colour)
                            if (wet.HasProperty(key)) { var col = wet.GetColor(key); wet.SetColor(key, new Color(col.r * 0.72f, col.g * 0.72f, col.b * 0.74f, col.a)); }
                        foreach (var key in Rough)
                            if (wet.HasProperty(key)) wet.SetFloat(key, wet.GetFloat(key) * 0.5f);
                        made[m] = wet;
                    }
                    shared[i] = wet;
                    changed = true;
                }
                if (changed) { r.sharedMaterials = shared; n++; }
            }
            Debug.Log("Storm: " + n + " pieces wet, " + made.Count + " wet materials");
            for (int i = 0; i < renderers.Count; i += Math.Max(1, renderers.Count / 6))
            {
                var r = renderers[i];
                if (r != null) Debug.Log("Storm piece " + r.name + ": shader " + r.sharedMaterial?.shader?.name + ", lightmap " + r.lightmapIndex + ", layers " + r.renderingLayerMask);
            }
        }

        // ---------- Windows ----------

        /// <summary>
        /// Rain on every pane that looks out on the open air: the shutters' panes (their glass mesh), and the upper floor's
        /// own windows behind the courtyard's facade windows, made here in the facade's own frame and paint, where nothing
        /// of the room stands in the way. Every pane is an opening for the rain's sound.
        /// </summary>
        void Windows(Transform root, MapInfo map, WorldData world, DressedRooms dressed)
        {
            var all = dressed.Root.GetComponentsInChildren<MeshRenderer>(true);
            Material paint = null, stone = null;
            var facade = new List<MeshRenderer>();
            foreach (var r in all)
            {
                string n = r.name;
                if (n.StartsWith("win_", StringComparison.Ordinal) && n.EndsWith("_glass", StringComparison.Ordinal)) facade.Add(r);
                else if (paint == null && n.StartsWith("win_", StringComparison.Ordinal) && n.EndsWith("_fl", StringComparison.Ordinal)) paint = r.sharedMaterial;
                else if (stone == null && n.StartsWith("win_", StringComparison.Ordinal) && n.EndsWith("_sill", StringComparison.Ordinal)) stone = r.sharedMaterial;
                else if (n.StartsWith("shwin_", StringComparison.Ordinal) && n.Contains("glass")) Pane(r.transform, r.GetComponent<MeshFilter>().sharedMesh, r.bounds, root);
            }
            int made = 0, skipped = 0;
            float thick = (float)world.WallThicknessM;
            foreach (var g in facade)
            {
                var b = g.bounds;
                // The facade's glass faces the courtyard; the room behind it is the other way, a wall's thickness in.
                Vector3 outward = Vector3.zero;
                foreach (var box in open)
                {
                    var c = b.center;
                    if (Mathf.Abs(c.x - box.min.x) < 0.2f) outward = Vector3.right;
                    else if (Mathf.Abs(c.x - box.max.x) < 0.2f) outward = Vector3.left;
                    else if (Mathf.Abs(c.z - box.min.z) < 0.2f) outward = Vector3.forward;
                    else if (Mathf.Abs(c.z - box.max.z) < 0.2f) outward = Vector3.back;
                }
                if (outward == Vector3.zero) continue;
                var inside = b.center - outward * (thick + 0.002f);
                if (!Inside(map, world, inside - outward * 0.3f) || Blocked(all, inside, outward)) { skipped++; continue; }
                // The room's own dressed wall can stand a little proud of the map's: the window goes on its face.
                inside += -outward * (Surface(all, inside, -outward) + 0.004f);
                Window(root, inside, -outward, b.min.y, paint, stone, dressed);
                if (test) Debug.Log("Storm window inside at " + inside.ToString("0.00") + " (Unity)");
                made++;
            }
            Debug.Log("Storm: " + made + " windows inside, " + skipped + " left out (something stands there, or no room behind)");
        }

        /// <summary>A map room (not an open one) stands at this Unity point.</summary>
        static bool Inside(MapInfo map, WorldData world, Vector3 at)
        {
            foreach (var r in map.Rooms)
            {
                if (r.Outdoor) continue;
                var a = Coords.Place(world, r.MinX, r.MinZ);
                var b = Coords.Place(world, r.MaxX, r.MaxZ);
                if (Mathf.Abs(a.y - at.y) > 2.5f && !(at.y > a.y && at.y < a.y + 3)) continue;
                if (at.x > Mathf.Min(a.x, b.x) && at.x < Mathf.Max(a.x, b.x) && at.z > Mathf.Min(a.z, b.z) && at.z < Mathf.Max(a.z, b.z) && at.y > a.y && at.y < a.y + 3) return true;
            }
            return false;
        }

        /// <summary>A piece of the room (not the walls, floor or ceiling themselves) is where the window would be.</summary>
        static bool Blocked(MeshRenderer[] all, Vector3 at, Vector3 outward)
        {
            var across = Vector3.Cross(Vector3.up, outward).normalized;
            var room = new Bounds(at - outward * 0.2f, Vector3.zero);
            room.Encapsulate(at - outward * 0.02f + across * (WindowW / 2 + 0.25f) + Vector3.up * (WindowH / 2 + 0.3f));
            room.Encapsulate(at - outward * 0.35f - across * (WindowW / 2 + 0.25f) - Vector3.up * (WindowH / 2 + 0.25f));
            foreach (var r in all)
            {
                var b = r.bounds;
                if (b.size.x > 3 || b.size.z > 3 || b.size.y > 2.6f) continue;
                if (r.name.StartsWith("win_", StringComparison.Ordinal) || r.name.StartsWith("bulb_", StringComparison.Ordinal)) continue;
                if (b.Intersects(room)) return true;
            }
            return false;
        }

        /// <summary>One window inside, its glass on the wall at `at` (its middle), facing `into` the room: frame, bars and stool in the facade's paint.</summary>
        /// <summary>How far into the room (0 to 15 cm) the dressed wall's face stands in front of a point on the map's
        /// wall: a ray from the room onto every drawn piece about it (each given a mesh to hit for the moment).</summary>
        static float Surface(MeshRenderer[] all, Vector3 at, Vector3 into)
        {
            const float Reach = 0.15f;
            var near = new Bounds(at, Vector3.one * 0.5f);
            var ray = new Ray(at + into * Reach, -into);
            float found = 0;
            foreach (var r in all)
            {
                if (r == null || !r.enabled || !r.bounds.Intersects(near)) continue;
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = f.sharedMesh;
                if (mc.Raycast(ray, out var hit, Reach + 0.01f)) found = Mathf.Max(found, Reach - hit.distance);
                UnityEngine.Object.DestroyImmediate(mc);
            }
            return found;
        }

        void Window(Transform root, Vector3 at, Vector3 into, float sill, Material paint, Material stone, DressedRooms dressed)
        {
            var go = new GameObject("Storm window");
            go.transform.SetParent(root, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(into, Vector3.up);
            var t = go.transform;
            float half = WindowW / 2, top = WindowH / 2, mid = 0;
            Action<string, Vector3, Vector3, Material> box = (name, centre, size, m) =>
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(b.GetComponent<Collider>());
                b.name = name;
                b.transform.SetParent(t, false);
                b.transform.localPosition = centre;
                b.transform.localScale = size;
                b.GetComponent<MeshRenderer>().sharedMaterial = m;
            };
            // Local: x across, y up, z into the room (the wall at z = 0).
            box("Frame left", new Vector3(-half - FrameW / 2, 0, 0.025f), new Vector3(FrameW, WindowH, 0.05f), paint);
            box("Frame right", new Vector3(half + FrameW / 2, 0, 0.025f), new Vector3(FrameW, WindowH, 0.05f), paint);
            box("Frame head", new Vector3(0, top + FrameW / 2, 0.025f), new Vector3(WindowW + FrameW * 2, FrameW, 0.05f), paint);
            box("Frame foot", new Vector3(0, -top - 0.015f, 0.025f), new Vector3(WindowW + FrameW * 2, 0.03f, 0.05f), paint);
            box("Meeting rail", new Vector3(0, mid, 0.02f), new Vector3(WindowW, 0.05f, 0.04f), paint);
            for (int j = 1; j <= 2; j++) box("Bar", new Vector3(-half + WindowW * j / 3, 0, 0.0125f), new Vector3(0.024f, WindowH, 0.025f), paint);
            foreach (float y in new[] { -top / 2, top / 2 }) box("Bar", new Vector3(0, y, 0.0125f), new Vector3(WindowW, 0.02f, 0.025f), paint);
            box("Stool", new Vector3(0, -top - 0.06f, 0.07f), new Vector3(WindowW + 0.28f, 0.05f, 0.14f), stone ?? paint);
            dressed.LightMovable(go, sill - 0.8f);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
            quad.name = "Glass";
            quad.transform.SetParent(t, false);
            quad.transform.localPosition = new Vector3(0, 0, 0.003f);
            quad.transform.localRotation = Quaternion.Euler(0, 180, 0);
            quad.transform.localScale = new Vector3(WindowW, WindowH, 1);
            Glass(quad.GetComponent<MeshRenderer>(), Vector3.Cross(Vector3.up, into).normalized, at.y - top, WindowH, true);
            openings.Add(at);
        }

        /// <summary>Rain over a pane of the bake's own glass: its mesh again, just inside it.</summary>
        void Pane(Transform glass, Mesh mesh, Bounds b, Transform root)
        {
            var go = new GameObject("Storm pane");
            go.transform.SetParent(root, false);
            var f = go.AddComponent<MeshFilter>();
            f.sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            // The pane's facing: the room is on the side the glass's normal shows (it is drawn from the room).
            var n = glass.TransformDirection(mesh.normals.Length > 0 ? mesh.normals[0] : Vector3.forward).normalized;
            go.transform.SetPositionAndRotation(glass.position + n * 0.004f, glass.rotation);
            go.transform.localScale = glass.lossyScale;
            // Across the pane: its longer side on the floor (the hotel's windows sit square to x or z). The mesh's first
            // normal is no guide to that: on the shutters' glass it can lie along the pane, and the rain became stripes.
            Glass(r, b.size.x >= b.size.z ? Vector3.right : Vector3.forward, b.min.y, b.size.y);
            openings.Add(b.center);
        }

        static void Glass(MeshRenderer r, Vector3 across, float bottom, float height, bool solid = false)
        {
            var m = new Material(Shader.Find("Haunted/RainGlass"));
            // A window made here has the wall behind it: its sky is painted whole, or a torch shows the wallpaper through.
            m.SetFloat("_Solid", solid ? 1 : 0);
            m.SetVector("_Right", across);
            m.SetFloat("_Bottom", bottom);
            m.SetFloat("_Height", height);
            m.SetFloat("_Seed", (bottom * 7.13f + across.x * 3.1f) % 1);
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    /// <summary>
    /// The storm's sounds, made here: rain (thousands of small drops on stone and leaves, a few heavier drips, a soft wash
    /// under them, never a steady drone: GDD 26.5) and thunder (a crack and a long roll when near, a low rumble when far).
    /// </summary>
    public static class StormSounds
    {
        const int Rate = 44100;

        /// <summary>A second-order filter (RBJ's cookbook): low-pass or band-pass.</summary>
        struct Biquad
        {
            double b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public static Biquad Low(double hz, double q) { return Make(hz, q, false); }
            public static Biquad Band(double hz, double q) { return Make(hz, q, true); }
            static Biquad Make(double hz, double q, bool band)
            {
                double w = 2 * Math.PI * Math.Min(hz, Rate * 0.45) / Rate, al = Math.Sin(w) / (2 * q), cs = Math.Cos(w), a0 = 1 + al;
                var f = new Biquad();
                if (band) { f.b0 = al / a0; f.b1 = 0; f.b2 = -al / a0; }
                else { f.b0 = (1 - cs) / 2 / a0; f.b1 = (1 - cs) / a0; f.b2 = (1 - cs) / 2 / a0; }
                f.a1 = -2 * cs / a0;
                f.a2 = (1 - al) / a0;
                return f;
            }
            public double Run(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        /// <summary>Twelve seconds of rain that loops without a seam (its end is faded into its start), two ears apart.</summary>
        public static AudioClip Rain()
        {
            const double sec = 12, overlap = 1;
            int n = (int)(sec * Rate), m = (int)((sec + overlap) * Rate);
            var ears = new double[2][];
            var r = new System.Random(21);
            for (int ch = 0; ch < 2; ch++)
            {
                var b = new double[m];
                // The wash: noise in the middle of the hearing, breathing slowly with the gusts.
                var wash = Biquad.Band(1800, 0.5);
                var wash2 = Biquad.Low(5000, 0.7);
                double g1 = r.NextDouble() * 6.28, g2 = r.NextDouble() * 6.28;
                for (int i = 0; i < m; i++)
                {
                    double t = i / (double)Rate, gust = 1 + 0.12 * Math.Sin(t * 0.7 + g1) + 0.08 * Math.Sin(t * 1.9 + g2);
                    b[i] = wash2.Run(wash.Run(r.NextDouble() * 2 - 1)) * 0.06 * gust;
                }
                // The drops: each a tiny tick of filtered noise, mostly small, now and then a big one.
                int drops = (int)(m / (double)Rate * 1400);
                for (int k = 0; k < drops; k++)
                {
                    int at = r.Next(m);
                    double size = Math.Pow(r.NextDouble(), 3), hz = 1500 + 6000 * r.NextDouble() * (1 - size * 0.6), decay = (0.002 + 0.008 * size) * Rate;
                    var f = Biquad.Band(hz, 1.6);
                    double amp = 0.05 + 0.35 * size;
                    for (int i = 0; i < decay * 5 && at + i < m; i++) b[at + i] += f.Run((r.NextDouble() * 2 - 1) * Math.Exp(-i / decay)) * amp;
                }
                // Heavier drips from the eaves into puddles: a little falling note each.
                int drips = (int)(m / (double)Rate * 3.5);
                for (int k = 0; k < drips; k++)
                {
                    int at = r.Next(m);
                    double hz = 500 + 900 * r.NextDouble(), phase = 0, amp = 0.04 + 0.05 * r.NextDouble();
                    for (int i = 0; i < 0.09 * Rate && at + i < m; i++)
                    {
                        double t = i / (double)Rate;
                        phase += 2 * Math.PI * hz * (1 + 0.6 * Math.Exp(-t / 0.01)) / Rate;
                        b[at + i] += Math.Sin(phase) * Math.Exp(-t / 0.025) * amp;
                    }
                }
                ears[ch] = b;
            }
            var data = new float[n * 2];
            int fade = (int)(overlap * Rate);
            double peak = 0;
            for (int i = 0; i < n; i++)
                for (int ch = 0; ch < 2; ch++)
                {
                    double v = ears[ch][i];
                    // The last second, faded into the first: the loop has no seam.
                    if (i < fade) { double w = i / (double)fade; v = v * w + ears[ch][n + i] * (1 - w); }
                    data[i * 2 + ch] = (float)v;
                    peak = Math.Max(peak, Math.Abs(v));
                }
            for (int i = 0; i < data.Length; i++) data[i] = (float)(data[i] / peak * 0.7);
            var clip = AudioClip.Create("Rain", n, 2, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Thunder: kind 0 near (a crack, then a long heavy roll), 1 rolling, 2 far (a low grumble that swells).</summary>
        public static AudioClip Thunder(int kind, int seed)
        {
            var r = new System.Random(seed);
            double sec = kind == 0 ? 9 : kind == 1 ? 8 : 7;
            int n = (int)(sec * Rate);
            var ears = new double[2][];
            double lowHz = kind == 0 ? 220 : kind == 1 ? 150 : 95, attack = kind == 0 ? 0.02 : kind == 1 ? 0.25 : 0.8;
            // The roll: several bursts of rumble one after another, each swelling and dying.
            var rolls = new List<double[]>();
            int count = 4 + r.Next(4);
            for (int i = 0; i < count; i++) rolls.Add(new[] { attack + (sec * 0.55) * Math.Pow(r.NextDouble(), 1.4), 0.3 + 0.9 * r.NextDouble(), (i == 0 ? 1 : 0.35 + 0.6 * r.NextDouble()) });
            for (int ch = 0; ch < 2; ch++)
            {
                var b = new double[n];
                var low = Biquad.Low(lowHz, 0.7);
                var low2 = Biquad.Low(lowHz * 1.3, 0.7);
                double brown = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)Rate;
                    brown = brown * 0.995 + (r.NextDouble() * 2 - 1) * 0.1;
                    double env = 0;
                    foreach (var roll in rolls)
                    {
                        double d = (t - roll[0]) / roll[1];
                        env += roll[2] * (d < 0 ? Math.Exp(-d * d * 8) : Math.Exp(-d * 1.4));
                    }
                    env *= Math.Min(1, t / attack) * Math.Exp(-t / (sec * 0.45));
                    b[i] = low2.Run(low.Run(brown)) * env;
                }
                if (kind == 0)
                {
                    // The crack: a tearing burst of bright noise in its first quarter second, in a few ripping parts.
                    var bright = Biquad.Band(2500, 0.4);
                    for (int part = 0; part < 4; part++)
                    {
                        int at = (int)((0.02 + 0.2 * r.NextDouble()) * Rate);
                        double amp = part == 0 ? 0.5 : 0.25;
                        for (int i = 0; i < 0.18 * Rate && at + i < n; i++)
                            b[at + i] += bright.Run(r.NextDouble() * 2 - 1) * amp * Math.Exp(-i / (0.045 * Rate));
                    }
                }
                ears[ch] = b;
            }
            double peak = 1e-9;
            foreach (var e in ears) foreach (var v in e) peak = Math.Max(peak, Math.Abs(v));
            var data = new float[n * 2];
            for (int i = 0; i < n; i++) for (int ch = 0; ch < 2; ch++) data[i * 2 + ch] = (float)(ears[ch][i] / peak * 0.85);
            var clip = AudioClip.Create("Thunder " + kind, n, 2, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

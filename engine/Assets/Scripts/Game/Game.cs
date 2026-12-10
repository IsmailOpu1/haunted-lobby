using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Colyseus;
using Haunted.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Haunted.Game
{
    /// <summary>
    /// The Unity version of the game (docs/plans/engine-port.md): join the same game server as the
    /// browser version, walk the hotel, and play the night (step C: Night holds what the server says,
    /// Hud shows it). A plain menu for now (step E brings the real menus).
    ///
    /// Command line, for unattended tests:
    ///   -server ws://localhost:2567  -name Rafi  -create | -join KQXRT
    ///   -codeFile path     write the room code there once in the room
    ///   -script walk       walk a fixed loop instead of reading the keys
    ///   -shot path -shotAt 12   save a screenshot after 12 s in the room
    ///   -quitAt 20         quit after 20 s in the room
    ///   -teleportAt 40 -20 -17   at 40 s in the room, ask a debug server to move us to x -20, z -17
    ///   -startWith 3       as host on a debug server, start the night (no countdown) once 3 players are in
    ///   -ready             press Ready on joining
    ///   -unityShutdown     on quitting, leave D3D12's teardown to Unity (shows the old crash)
    ///   -debugAtNight 30 '{"down":true}'   30 s into the night, send this debug message (may repeat)
    ///   -sendAtNight 12 pourSalt '{}'   12 s into the night, send this message as if a key were pressed (may repeat)
    ///   -sendAtNight 12 _face '{"yaw":1.57,"pitch":0}'   12 s into the night, look that way (radians)
    ///   -sendAtNight 12 _slot '{"n":0}'   12 s into the night, choose that place of the bag
    ///   -sendAtNight 12 _ghostAt '{"d":6}'   12 s into the night, draw the ghost 6 m ahead, facing you (d -1: the server's again);
    ///                                        add "v":1.4 to have it walk to you at 1.4 m/s, "run":true to move as in a hunt, "turn":1.2 to turn its body away (radians)
    ///   -shotAtNight 14 path   save a screenshot 14 s into the night (may repeat)
    ///   -rematchAfter 10   as host, press Rematch 10 s after the end screen
    ///   -nightUi           with -create or -join: the night's screens in the menus' panel, as with the menus (step E5)
    ///   -labelPng Rafi path   save the name label's picture for "Rafi" (may repeat)
    /// </summary>
    public class Game : MonoBehaviour
    {
        const string RoomName = "haunted";

        object config;
        WorldData world;
        Hotel hotel;
        HeldTorch held;
        LocalPlayer me;
        RemotePlayers others;
        Voice voice;
        MapInfo map;
        Night night;
        Hud hud;
        Items items;
        Stations stations;
        Scares scares;
        Doll doll;
        Storm storm;
        string stormFor;
        bool stormTest;
        float flashHold = -1;
        BedScare beds;
        PictureScare pictures;
        ShadowScare shadow;
        /// <summary>Test aid (-scareNow storm,bed,picture,shadow): those frights come at once in a try-it run.</summary>
        string[] scareNow = new string[0];
        /// <summary>A try-it run's frights wait this long into the night (test timing, not a rule).</summary>
        const double TryArmSec = 1.3;
        Doors doors;
        Haunting haunting;
        HouseSounds house;
        /// <summary>-soundTest DIR: the levels test (step D4).</summary>
        SoundTest soundTest;
        // game.ts BELL_CUE_SEC, SLAM_CUE_SEC and CUE_FLOOR_DIFF_M: how long the bell's and a slammed
        // door's subtitles stay up, and how far above or below you a sound is on another floor.
        const double BellCueSec = 4, SlamCueSec = 3;
        /// <summary>game.ts's black fog, from 1 to 18 m, and the camera's near plane (both cameras' 0.05 m).</summary>
        const float FogNearM = 1, FogFarM = 18;
        public const float CameraNearM = 0.05f;
        const float CueFloorDiffM = 1.5f;
        Vector3 bellCueAt, slamCueAt;
        double bellCueUntil = -1, slamCueUntil = -1;
        /// <summary>The nearest hidden relic within whisper range (its music box), and how far it is from your feet.</summary>
        Vector3? whisperAt;
        double whisperM;
        MeetingScreen meetingScreen;
        /// <summary>The possessed's power wheel (hold R): open, and where the mouse has moved since it opened.</summary>
        bool wheelOpen;

        // The bag (GDD 26.18).
        Bag bag;
        bool bagOpen;
        Vector2 bagPointer;
        int bagDragging = -1;
        /// <summary>What the server was last asked to put in your hand; null: ask again.</summary>
        string heldSent;
        string heldThingKind = "";
        /// <summary>Your thing, in camera space: the left hand (the torch is in the right).</summary>

        bool BagUsable()
        {
            var mine = night != null ? night.Me : null;
            return mine != null && room?.State != null && room.State.stage == "night" && night.End == null
                && string.IsNullOrEmpty(room.State.meeting) && mine.health == "alive";
        }

        void OpenBag(bool open)
        {
            if (open && (!BagUsable() || hands.Active || wheelOpen)) return;
            if (open && !bagOpen) bagPointer = new Vector2(0, Menus.StepPx / 2);
            bagOpen = open;
            bagDragging = -1;
            if (me != null) me.BagOpen = open;
            if (open) hud.CameraRaised = false;
            Debug.Log("Bag " + (open ? "open" : "closed"));
        }

        /// <summary>Each frame: what you have goes to its slots, and what you chose to your hand.</summary>
        void UpdateBag()
        {
            if (bag == null) bag = new Bag((int)Json.Num(Json.Obj(config, "bag"), "slots"), (int)Json.Num(Json.Obj(config, "bag"), "row"));
            var mine = night.Me;
            bool usable = BagUsable();
            if (bagOpen && (!usable || hands.Active)) OpenBag(false);
            if (mine == null || room.State.stage != "night") { bag.Clear(); heldSent = null; }
            else
            {
                var have = new List<string>();
                if (mine.salt > 0) have.Add("salt");
                if (mine.cameraShots > 0) have.Add("camera");
                if (!string.IsNullOrEmpty(mine.relic)) have.Add("relic");
                foreach (var i in night.BagItems) have.Add(i.Key);
                bag.Sync(have);
            }
            if (!usable) heldSent = null;
            else if (bag.Held != (heldSent ?? night.ServerHeld)) { heldSent = bag.Held; room.Send("hold", new Dictionary<string, object> { { "what", heldSent } }); }
            else if (heldSent == null) heldSent = bag.Held;
            if (bag.Held != "camera") hud.CameraRaised = false;
            if (!hands.Active) hud.TaskViewfinder = false;
            if (hud.CameraRaised != raiseSent) { raiseSent = hud.CameraRaised; room.Send("raise", new Dictionary<string, object> { { "up", raiseSent } }); }
            string kind = !usable || hands.Active || hud.CameraRaised ? "" : night.KindOf(bag.Held) ?? bag.Held;
            // Something big hangs from your hand at your side, out of sight (GDD 26.18).
            if (Things.Big(kind)) kind = "";
            if (kind != heldThingKind)
            {
                heldThingKind = kind;
                held.Carry(kind == "" ? null : Things.Make(kind));
            }
            hud.Bag = bag;
            hud.BagOpen = bagOpen;
            hud.BagPointer = bagPointer;
            hud.BagDragging = bagDragging;
            hud.ThingName = ThingName;
            hud.BagHint = BagHint();
        }

        /// <summary>What friends were last told of your camera: at your eye or not.</summary>
        bool raiseSent;

        KeyValuePair<string, int> ThingName(string thing)
        {
            var mine = night.Me;
            if (thing == "salt") return new KeyValuePair<string, int>("Salt", mine != null ? mine.salt : 0);
            if (thing == "camera") return new KeyValuePair<string, int>("Camera", mine != null ? mine.cameraShots : 0);
            Relic relic;
            if (thing == "relic") return new KeyValuePair<string, int>(mine != null && room.State.relics.TryGetValue(mine.relic ?? "", out relic) ? relic.name : "Relic", 0);
            string kind = night.KindOf(thing);
            return new KeyValuePair<string, int>(kind != null ? night.ItemName(kind) : "", 0);
        }

        string BagHint()
        {
            if (hands.Active) return "";
            if (bagOpen) return "Drag to move things · " + Options.Keys.Name("bag") + " to close";
            if (bag.Held == "") return "";
            if (bag.Held == "salt") return "Salt · click to pour a line";
            if (bag.Held == "camera") return hud.CameraRaised ? "" : "Camera · click to raise it";
            string name = ThingName(bag.Held).Key, text = name + " · " + Options.Keys.Name("drop") + " to drop";
            if (bag.Held == "relic") return text;
            string friend = FriendBeside();
            return friend == null ? text : text + " · " + Options.Keys.Name("give") + " to give to " + room.State.players[friend].name;
        }

        /// <summary>The nearest friend you could hand a thing to. The server decides.</summary>
        string FriendBeside()
        {
            double best = Json.Num(Json.Obj(config, "bag"), "giveM");
            string found = null;
            foreach (var kv in room.State.players)
            {
                var p = kv.Value;
                if (kv.Key == room.SessionId || p.health != "alive" || !p.connected || !string.IsNullOrEmpty(p.hidingSpot)) continue;
                double dx = p.x - me.State.X, dz = p.z - me.State.Z, d = Math.Sqrt(dx * dx + dz * dz);
                if (d <= best) { best = d; found = kv.Key; }
            }
            return found;
        }

        /// <summary>G: the item in your hand, otherwise the relic you carry.</summary>
        void DropThing()
        {
            var mine = night.Me;
            if (bag != null && night.KindOf(bag.Held) != null) room.Send("dropItem", new Dictionary<string, object> { { "id", bag.Held } });
            else if (mine != null && !string.IsNullOrEmpty(mine.relic)) room.Send("dropRelic");
        }

        void GiveThing()
        {
            string to = FriendBeside();
            if (to != null && night.KindOf(bag.Held) != null) room.Send("giveItem", new Dictionary<string, object> { { "id", bag.Held }, { "to", to } });
        }

        /// <summary>Left click on the world: use what is in your hand.</summary>
        void UseThing()
        {
            string held = bag != null ? bag.Held : "";
            if (hud.CameraRaised)
            {
                room.Send("photo");
                hud.CameraRaised = false;
            }
            else if (held == "camera") hud.CameraRaised = true;
            else if (held == "salt") room.Send("pourSalt");
            else room.Send("flashlight");
        }

        void MoveBagPointer(double dx, double dy)
        {
            float half = bag.Row * Menus.StepPx / 2;
            float top = (float)Math.Ceiling(bag.Slots.Length / (double)bag.Row) * Menus.StepPx;
            bagPointer = new Vector2(Mathf.Clamp(bagPointer.x + (float)dx, -half - Menus.StepPx, half + Menus.StepPx), Mathf.Clamp(bagPointer.y - (float)dy, 0, top + Menus.StepPx));
        }

        int BagSlotUnder() { return Menus.BagSlotAt(bagPointer, bag.Slots.Length, bag.Row); }
        Vector2 wheelMouse;
        /// <summary>Tests: a power the wheel picks by itself, and when it lets go.</summary>
        string wheelTestKind;
        double wheelTestRelease = -1;
        bool askPossessed;
        bool flashlightWas;
        string endShot;
        readonly HandsWork hands = new HandsWork();
        string openStation;
        /// <summary>Where the open task stands on this side ("none", "open", "finished", "left"), so taskClosed can say the right thing.</summary>
        string taskState = "none";
        double handsNoiseAt = double.NegativeInfinity;
        bool wasMeeting;
        float voiceToneHz;
        double nextVoiceLog;
        Client client;
        Room<GameState> room;
        Material baseMaterial;
        DressedRooms dressed;
        /// <summary>Your torch dims up close, as the browser's (flashlight.ts BeamAdaptation).</summary>
        BeamAdaptation beam;
        /// <summary>How bright your torch is now, 0 (off) to 1.</summary>
        float beamNow;
        RoomTour tour;

        Menus menus;
        Camera menuCamera;
        /// <summary>
        /// Came in through the menus, so the room page (step E3) is home in the room; test runs that
        /// join from the command line keep the plain HUD lobby. Whether the page is open now, and how
        /// the room let us go (a close code to act on in Update, as the room page does main.ts onLeave).
        /// </summary>
        bool roomPage, pageUp;
        int? leftWith;

        // The live server (Data/release.json, set in Start: Unity loads nothing in a constructor); test runs pass -server.
        string serverUrl;
        string playerName = "Unity";
        string joinCode = "";
        string status = "";
        bool busy;
        double inRoomSince = -1;

        // Unattended test options.
        string codeFile, shotPath;
        double shotAt = -1, quitAt = -1, teleportAt = -1, rematchAfter = -1;
        float teleportX, teleportZ;
        bool shotTaken, autoReady, left;
        int startWith;
        double nightSince = -1, endSince = -1;
        readonly List<KeyValuePair<double, string[]>> nightSends = new List<KeyValuePair<double, string[]>>();
        List<string> handsTest;
        /// <summary>The new task being tried alone (-tryTask), and whether the server has been asked for it and for quiet.</summary>
        string tryTask;
        bool tryAsked, tryQuiet;
        string handsShots = ".";
        HandsBot bot;
        readonly List<KeyValuePair<double, string>> nightShots = new List<KeyValuePair<double, string>>();
        /// <summary>Test aid (-sendAtNight SEC _tab {}): Tab held from then on, for the floor plan.</summary>
        bool tabTest;

        void Awake()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 1;
            Application.wantsToQuit += WantsToQuit;
            config = Json.Parse(Resources.Load<TextAsset>("Data/config").text);
            Things.SetItems(Json.Obj(config, "items"));
            world = GameData.LoadWorld(Resources.Load<TextAsset>("Data/map").text, Resources.Load<TextAsset>("Data/world").text);
            baseMaterial = Resources.Load<Material>("Materials/GreyBox");
            if (baseMaterial == null) baseMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Shapes.Load(baseMaterial);

            // The dressed rooms (step D) when engine/Assets/Hotel has been made; the grey box without them.
            var art = HotelArt.Load();
            dressed = art != null ? new DressedRooms(art) : null;
            SetUpLight();
            map = new MapInfo(Resources.Load<TextAsset>("Data/map").text);
            hotel = new Hotel(world, Json.Num(Json.Obj(config, "body"), "radiusM"), baseMaterial, Stations.Replaces(map), dressed);
            // A frame from now, once everything this sets up stands and before any player arrives.
            if (dressed != null) StartCoroutine(dressed.CaptureReflections());
            items = new Items(world, map, config, baseMaterial);
            others = new RemotePlayers(world, config, baseMaterial);
            HandsConfig.Load(config);
            stations = new Stations(world, map, config, dressed != null ? dressed.Drawn : null, art);
            doors = new Doors(world, map, art, dressed);
            haunting = new Haunting(world, map, config);
            house = new HouseSounds(config, Time.realtimeSinceStartupAsDouble);
            scares = new Scares(Json.Obj(config, "scares"));
            ReadCommandLine();
            storm = new Storm(config, map, world, dressed, stormTest || Array.IndexOf(scareNow, "storm") >= 0);
            if (flashHold >= 0) storm.Hold = flashHold;
            storm.PhotoTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-photoTest") >= 0;
            beds = new BedScare(Json.Obj(config, "scares"), Resources.Load<TextAsset>("Data/map").text, world, dressed) { Always = Array.IndexOf(scareNow, "bed") >= 0 };
            shadow = new ShadowScare(config, map, world) { Always = Array.IndexOf(scareNow, "shadow") >= 0 };
            pictures = new PictureScare(Json.Obj(config, "scares"), map, world, dressed) { Always = Array.IndexOf(scareNow, "picture") >= 0 || Array.IndexOf(scareNow, "lunge") >= 0, Lunge = Array.IndexOf(scareNow, "lunge") >= 0 ? true : Array.IndexOf(scareNow, "picture") >= 0 ? false : (bool?)null };
        }

        // game.ts DARK_AMBIENT and BLACKOUT_AMBIENT: the dressed hotel's faint fill, and in a blackout.
        const float DarkAmbient = 0.04f, BlackoutAmbient = 0.005f;
        bool blackoutLit, forceBlackout;

        /// <summary>
        /// The browser's hemisphere fill at this strength: sky b8c0d0 over ground 202020; three divides
        /// it by pi for a diffuse surface, Unity doesn't.
        /// </summary>
        static void SetFill(float strength)
        {
            float fill = strength / Mathf.PI;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            // Worked out in linear light; Unity reads these colours as sRGB, hence .gamma.
            Color sky = new Color(0xb8 / 255f, 0xc0 / 255f, 0xd0 / 255f).linear, ground = new Color(0x20 / 255f, 0x20 / 255f, 0x20 / 255f).linear;
            RenderSettings.ambientSkyColor = (sky * fill).gamma;
            RenderSettings.ambientEquatorColor = ((sky + ground) * (fill / 2)).gamma;
            RenderSettings.ambientGroundColor = (ground * fill).gamma;
            // The same fill on lightmapped surfaces, as three adds it (the patched URP's SampleLightmap).
            Shader.SetGlobalVector("_HauntedFillSky", sky * fill);
            Shader.SetGlobalVector("_HauntedFillGround", ground * fill);
            fillSky = sky * fill;
            fillGround = ground * fill;
        }

        /// <summary>The fill SetFill last set (the held torch's own little scene takes it too).</summary>
        static Color fillSky, fillGround;

        /// <summary>
        /// game.ts on the blackout: the lamps fade out (DressedRooms) and the fill drops at once to
        /// BLACKOUT_AMBIENT; fixing the fuse box brings both back. -blackout forces it (a test aid).
        /// </summary>
        void UpdateBlackout(float dt)
        {
            if (dressed == null) return;
            bool blackout = forceBlackout || (room != null && night != null && night.Blackout);
            if (blackout != blackoutLit)
            {
                blackoutLit = blackout;
                dressed.SetPower(!blackout);
                SetFill(blackout ? BlackoutAmbient : DarkAmbient);
            }
            dressed.Update(dt);
        }

        void SetUpLight()
        {
            // Close to the browser's grey box: a black fog from 1 to 18 m, a dim fill, and the torch.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.black;
            // URP measures fog depth from the near plane (0.05 m, as the browser's camera), three from the
            // eye: start and end come that much closer. The curve is three's smoothstep (URP patch 9).
            RenderSettings.fogStartDistance = FogNearM - CameraNearM;
            RenderSettings.fogEndDistance = FogFarM - CameraNearM;
            if (dressed != null)
            {
                // The dressed hotel is lit by its baked lightmaps, the torch and the browser's faint fill
                // (game.ts DARK_AMBIENT: a 0.04 hemisphere, sky b8c0d0 over ground 202020; three divides
                // it by pi for a diffuse surface, Unity doesn't). No moonlight: the bake has it.
                SetFill(DarkAmbient);
                // No sky to reflect: Unity's default reflects its bright built-in sky on every shiny
                // surface. The browser's rooms reflect only themselves (dressedRooms.ts probes, step D2).
                RenderSettings.skybox = null;
                var black = new Cubemap(1, TextureFormat.RGBA32, false);
                foreach (CubemapFace face in System.Enum.GetValues(typeof(CubemapFace)))
                    if (face != CubemapFace.Unknown) black.SetPixel(face, 0, 0, Color.black);
                black.Apply();
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = black;
                return;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.3f, 0.28f);
            var sun = new GameObject("Moonlight").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.7f, 0.75f, 0.9f);
            sun.intensity = 0.35f;
            sun.transform.rotation = Quaternion.Euler(55, 30, 0);
        }

        void ReadCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            Func<string, string> arg = key =>
            {
                int i = Array.IndexOf(args, key);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            };
            Options.TestScares = arg("-scares");
            // A try-it run of the storm: a strike every few seconds from the night's start.
            stormTest = Array.IndexOf(args, "-stormTest") >= 0;
            if (arg("-flashHold") != null) flashHold = float.Parse(arg("-flashHold"), CultureInfo.InvariantCulture);
            if (arg("-scareNow") != null) scareNow = arg("-scareNow").Split(',');
            serverUrl = arg("-server") ?? Release.Server;
            playerName = arg("-name") ?? playerName;
            codeFile = arg("-codeFile");
            shotPath = arg("-shot");
            if (arg("-shotAt") != null) shotAt = double.Parse(arg("-shotAt"), CultureInfo.InvariantCulture);
            if (arg("-quitAt") != null) quitAt = double.Parse(arg("-quitAt"), CultureInfo.InvariantCulture);
            int teleportArg = Array.IndexOf(args, "-teleportAt");
            if (teleportArg >= 0 && teleportArg + 3 < args.Length)
            {
                teleportAt = double.Parse(args[teleportArg + 1], CultureInfo.InvariantCulture);
                teleportX = float.Parse(args[teleportArg + 2], CultureInfo.InvariantCulture);
                teleportZ = float.Parse(args[teleportArg + 3], CultureInfo.InvariantCulture);
            }
            if (arg("-startWith") != null) startWith = int.Parse(arg("-startWith"), CultureInfo.InvariantCulture);
            if (arg("-rematchAfter") != null) rematchAfter = double.Parse(arg("-rematchAfter"), CultureInfo.InvariantCulture);
            autoReady = Array.IndexOf(args, "-ready") >= 0;
            askPossessed = Array.IndexOf(args, "-possessed") >= 0;
            tryTask = arg("-tryTask");
            for (int i = 0; i + 2 < args.Length; i++)
            {
                if (args[i] == "-handsTest" && i + 1 < args.Length)
                    handsTest = args[i + 1] == "mine" ? new List<string> { "mine" }
                        : args[i + 1] == "all"
                        ? map.Tasks.Select(t => t.Id).Concat(new[] { "relic-library", "relic-courtyard-1", "relic-kitchen" }).ToList()
                        : args[i + 1].Split(',').ToList();
                if (args[i] == "-handsShots" && i + 1 < args.Length) handsShots = args[i + 1];
                if (args[i] == "-shotAtEnd" && i + 1 < args.Length) endShot = args[i + 1];
                // Test aid: save a name's label picture (NameLabel) to compare with the browser's canvas.
                if (args[i] == "-labelPng")
                {
                    float widthM;
                    var pic = NameLabel.Bake(args[i + 1], out widthM, true);
                    System.IO.File.WriteAllBytes(args[i + 2], pic.EncodeToPNG());
                    Debug.Log("Label " + args[i + 1] + ": " + pic.width + " x " + pic.height + " px, " + widthM.ToString("0.000", CultureInfo.InvariantCulture) + " m");
                }
                if (args[i] != "-debugAtNight" && args[i] != "-shotAtNight" && args[i] != "-sendAtNight") continue;
                double at = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
                if (args[i] == "-debugAtNight") nightSends.Add(new KeyValuePair<double, string[]>(at, new[] { "debug", args[i + 2] }));
                if (args[i] == "-shotAtNight") nightShots.Add(new KeyValuePair<double, string>(at, args[i + 2]));
                if (args[i] == "-sendAtNight" && i + 3 < args.Length) nightSends.Add(new KeyValuePair<double, string[]>(at, new[] { args[i + 2], args[i + 3] }));
            }
            if (arg("-voiceTone") != null) voiceToneHz = float.Parse(arg("-voiceTone"), CultureInfo.InvariantCulture);
            // Test aid: the picture shows only the bloom (HauntedPost), to see what glows.
            // "-bloomOnly 2": everything counts as bright, to check the glow reaches the picture.
            if (Array.IndexOf(args, "-bloomOnly") >= 0) Shader.SetGlobalFloat("_HauntedBloomOnly", arg("-bloomOnly") == "2" ? 2 : 1);
            // Graphics quality (HauntedQuality): the Options choice, or what Auto chose; a test's
            // "-quality low" or "-quality high" overrides it for that run and keeps Auto from testing.
            qualityForced = arg("-quality") != null;
            HauntedQuality.Apply(qualityForced ? HauntedQuality.Parse(arg("-quality")) : Options.QualityLevel);
            Options.ApplyVolume();
            Options.Changed += ApplyOptions;
            // Test aid: the picture shows only the ambient occlusion (HauntedAO).
            // Test aid: the lamps out, as in the ghost's Blackout.
            forceBlackout = Array.IndexOf(args, "-blackout") >= 0;
            HauntedAO.ShowOnly = Array.IndexOf(args, "-aoOnly") >= 0;
            HauntedAO.Off = Array.IndexOf(args, "-noAO") >= 0;
            // Test aid: the torch in this character's hand alone, looking straight ahead (as the
            // browser's held scene, to compare the two).
            heldTest = arg("-heldTest");
            // Test aid: "-cast Rafi=nurse,Mim=detective": draw these players as these characters (to
            // set Unity's picture beside a browser night that was dealt otherwise). The server's deal stands.
            if (arg("-cast") != null)
                foreach (var pair in arg("-cast").Split(','))
                {
                    var bits = pair.Split('=');
                    if (bits.Length == 2) cast[bits[0]] = bits[1];
                }
            if (arg("-bloomScale") != null) HauntedPost.BloomScale = float.Parse(arg("-bloomScale"), System.Globalization.CultureInfo.InvariantCulture);
            if (arg("-bloomThreshold") != null) HauntedPost.ThresholdNow = float.Parse(arg("-bloomThreshold"), System.Globalization.CultureInfo.InvariantCulture);
            // -hdrOut: the light before bloom, up to 4 (or -hdrRange X) in the picture (HauntedPost).
            Shader.SetGlobalFloat("_HauntedHdrOut", Array.IndexOf(args, "-hdrOut") < 0 ? 0 : arg("-hdrRange") != null ? float.Parse(arg("-hdrRange"), System.Globalization.CultureInfo.InvariantCulture) : 4);
            if (arg("-exposure") != null) HauntedPost.ExposureScale = float.Parse(arg("-exposure"), System.Globalization.CultureInfo.InvariantCulture);
            if (arg("-soundTest") != null) soundTest = new SoundTest(arg("-soundTest"));
            if (arg("-recordSound") != null) soundTest = new SoundTest(arg("-recordSound"), true);
            if (arg("-roomShots") != null)
            {
                // The room-by-room picture test (RoomTour): no server, no HUD.
                tour = gameObject.AddComponent<RoomTour>();
                tour.Dir = arg("-roomShots");
                tour.World = world;
                tour.EyeHeightM = (float)Json.Num(Json.Obj(config, "movement"), "eyeHeightM");
                tour.Only = arg("-rooms");
                tour.Ready = () => dressed == null || dressed.ReflectionsReady;
                if (Array.IndexOf(args, "-torch") >= 0) tour.Flashlight = Json.Obj(config, "flashlight");
                if (Array.IndexOf(args, "-closeUps") >= 0) tour.Map = map;
                // As in the browser's tour, taken in a room: a night's relics, none placed yet.
                doors.SetSlots(0, (int)Json.Num(Json.Obj(config, "relics"), "count"));
                return;
            }
            string script = arg("-script");
            // -nightUi: a test that goes straight into a room still draws the night in the menus' panel (step E5).
            if (Array.IndexOf(args, "-nightUi") >= 0 && (Array.IndexOf(args, "-create") >= 0 || arg("-join") != null)) menus = new Menus(config) { Visible = false };
            if (Array.IndexOf(args, "-create") >= 0) Connect(null, script);
            else if (arg("-join") != null) Connect(arg("-join"), script);
            else ShowMenus(arg("-menuShots"));
        }

        /// <summary>The speed test while it runs (SpeedTest), else null.</summary>
        SpeedTest speedTest;

        /// <summary>
        /// Options' speed test (step E6): outside a room only, as the browser's (it moves the view
        /// round the hotel). The menus hide while it runs and come back with its result; the verdict
        /// becomes Auto quality's choice for this computer, and the result is saved as speed-test.txt.
        /// done hears the result (null if stopped or refused).
        /// </summary>
        void StartSpeedTest(Action<SpeedTest.Result> done = null)
        {
            if (speedTest != null) return;
            if (room != null)
            {
                menus.SpeedNote("Leave the room first: the test moves the view round the hotel.");
                done?.Invoke(null);
                return;
            }
            menus.Visible = false;
            // The backdrop's torch and figure go too: the test times the hotel alone.
            if (menuCamera != null) menuCamera.gameObject.SetActive(false);
            speedTest = gameObject.AddComponent<SpeedTest>();
            speedTest.World = world;
            speedTest.EyeHeightM = (float)Json.Num(Json.Obj(config, "movement"), "eyeHeightM");
            speedTest.Flashlight = Json.Obj(config, "flashlight");
            speedTest.HorizontalFovDeg = Options.Fov;
            speedTest.Ready = () => dressed == null || dressed.ReflectionsReady;
            speedTest.Progress = (what, fraction, fps) => menus.SpeedProgress(what, fraction, fps);
            speedTest.Finished = result =>
            {
                speedTest = null;
                if (menuCamera != null) menuCamera.gameObject.SetActive(true);
                string saved = null, note = null;
                if (result != null)
                {
                    try
                    {
                        saved = System.IO.Path.Combine(Application.persistentDataPath, "speed-test.txt");
                        System.IO.File.WriteAllText(saved, result.Text + "\n");
                    }
                    catch (Exception e) { Debug.LogWarning("Speed test: could not save the result: " + e.Message); saved = null; }
                    string pick = result.Recommended == HauntedQuality.Level.High ? "high" : "low";
                    string name = pick == "high" ? "High" : "Low";
                    Options.AutoQuality = pick;
                    note = Options.Quality == "auto" ? "Measured just now. Auto quality follows this result."
                        : "Your Quality is set to " + (Options.Quality == "high" ? "High" : "Low") + "; Auto would use " + name + " here.";
                    Debug.Log("Speed test result:\n" + result.Text);
                }
                menus.SpeedDone(result, saved, note);
                menus.Visible = true;
                done?.Invoke(result);
            };
        }

        /// <summary>
        /// Test aid "-speedTest FILE": from the Start screen, opens Options and runs the speed test
        /// as its button does, writes the result to FILE and quits ("-speedShots DIR": a picture
        /// partway through and one of the result). Gives up after 15 minutes.
        /// </summary>
        System.Collections.IEnumerator SpeedTestRun(string file, string shots)
        {
            const float LimitSec = 900;
            yield return new WaitForSecondsRealtime(2);
            if (menus.WarningShown) menus.HideWarning();
            menus.Go("options");
            bool over = false;
            SpeedTest.Result got = null;
            float started = Time.realtimeSinceStartup;
            StartSpeedTest(r => { got = r; over = true; });
            bool shotTaken = false, escTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-speedEsc") >= 0;
            string autoWas = Options.AutoQuality;
            var levelWas = HauntedQuality.Current;
            int vSyncWas = QualitySettings.vSyncCount;
            while (!over && Time.realtimeSinceStartup - started < LimitSec)
            {
                // -speedEsc: Esc pressed 10 s in, as a player would; the test stops and nothing changes.
                if (escTest && Time.realtimeSinceStartup - started > 10)
                {
                    escTest = false;
                    var keys = UnityEngine.InputSystem.InputSystem.AddDevice<Keyboard>("Test keyboard");
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Escape));
                    // Frames as well as time before the release: the test's first frames at High are
                    // slow, and a press and release landing in one update is no press at all.
                    int pressedFrame = Time.frameCount;
                    yield return new WaitForSecondsRealtime(0.1f);
                    while (Time.frameCount < pressedFrame + 3) yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return Until(() => over, 5);
                    yield return new WaitForSecondsRealtime(1);
                    bool ok = over && got == null && menus.Visible && menus.Current == "options" && Options.AutoQuality == autoWas
                        && HauntedQuality.Current == levelWas && QualitySettings.vSyncCount == vSyncWas
                        && menus.ScreenPoint("Speed test stopped. Nothing was changed.") != null;
                    Debug.Log("Speed test Esc: " + (ok ? "ok" : "FAIL") + " (stopped " + over + ", on " + menus.Current + ", auto " + Options.AutoQuality + " was " + autoWas
                        + ", quality " + HauntedQuality.Current + " was " + levelWas + ", vsync " + QualitySettings.vSyncCount + " was " + vSyncWas + ")");
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(keys);
                    if (shots != null)
                    {
                        System.IO.Directory.CreateDirectory(shots);
                        yield return new WaitForEndOfFrame();
                        var s = ScreenCapture.CaptureScreenshotAsTexture();
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, "speed-stopped.png"), s.EncodeToPNG());
                        Destroy(s);
                    }
                    Application.Quit();
                    yield break;
                }
                if (shots != null && !shotTaken && Time.realtimeSinceStartup - started > 25)
                {
                    shotTaken = true;
                    System.IO.Directory.CreateDirectory(shots);
                    yield return new WaitForEndOfFrame();
                    var shot = ScreenCapture.CaptureScreenshotAsTexture();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, "speed-running.png"), shot.EncodeToPNG());
                    Destroy(shot);
                }
                yield return null;
            }
            if (!over && speedTest != null) speedTest.Stop();
            System.IO.File.WriteAllText(file, got != null ? got.Text + "\n" : "Speed test did not finish.\n");
            Debug.Log("Speed test run: " + (got != null ? "done in " + (Time.realtimeSinceStartup - started).ToString("0", CultureInfo.InvariantCulture) + " s" : "FAILED"));
            if (shots != null)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                menus.ScrollToSpeedResult();
                yield return new WaitForSecondsRealtime(0.8f);
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, "speed-result.png"), shot.EncodeToPNG());
                Destroy(shot);
            }
            Application.Quit();
        }

        /// <summary>
        /// Before a room: the hotel behind the menus, a torch creeping down a corridor (TitleBackdrop;
        /// owner, 2026-11-27: an animated horror background). The browser had black (#050507).
        /// </summary>
        void MakeMenuCamera()
        {
            menuCamera = new GameObject("Menu camera").AddComponent<Camera>();
            menuCamera.clearFlags = CameraClearFlags.SolidColor;
            menuCamera.backgroundColor = new Color32(5, 5, 7, 255);
            menuCamera.cullingMask = 0;
            var backdrop = menuCamera.gameObject.AddComponent<TitleBackdrop>();
            backdrop.WobbleAllowed = () => Options.PhotoWarningSeen && !Options.Photosensitive;
            backdrop.Begin(menuCamera, world, config, baseMaterial);
        }

        /// <summary>
        /// -titleShots DIR (a test aid): the title screen over the backdrop at moments of its walk (the
        /// empty corridor, the figure far, a dip, the figure near, gone), then Start game and About; quits.
        /// </summary>
        System.Collections.IEnumerator TitleShots(string dir)
        {
            Directory.CreateDirectory(dir);
            if (menus.WarningShown)
            {
                yield return new WaitForSecondsRealtime(2);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "title-warning.png"));
                yield return null;
                menus.HideWarning();
            }
            var backdrop = menuCamera.GetComponent<TitleBackdrop>();
            foreach (float at in new[] { 7f, 18f, 25.9f, 30f, 44f })
            {
                backdrop.SkipTo(at);
                yield return new WaitForSecondsRealtime(0.6f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "title-" + at.ToString("0.0", CultureInfo.InvariantCulture) + "s.png"));
                yield return null;
                // The backdrop alone, to judge its light.
                menus.Visible = false;
                yield return null;
                yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "backdrop-" + at.ToString("0.0", CultureInfo.InvariantCulture) + "s.png"));
                yield return null;
                menus.Visible = true;
            }
            backdrop.SkipTo(19);
            foreach (var screen in new[] { "play", "about", "create", "join", "options" })
            {
                menus.Reset("start");
                menus.Go(screen);
                yield return new WaitForSecondsRealtime(1.2f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "title-" + screen + ".png"));
                yield return null;
                // Each of Options' tabs.
                for (int tab = 1; screen == "options" && menus.OpenTabForTest(tab); tab++)
                {
                    yield return new WaitForSecondsRealtime(0.6f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, "title-options-" + tab + ".png"));
                    yield return null;
                }
            }
            yield return new WaitForSecondsRealtime(1);
            Debug.Log("Title shots saved to " + dir);
            Application.Quit();
        }

        /// <summary>The menus (step E) when no test option says what to do: Start, Create, Join.</summary>
        void ShowMenus(string shotsDir)
        {
            MakeMenuCamera();
            menus = new Menus(config);
            StartCoroutine(Release.Check());
            menus.Create = name => { playerName = name; Connect(null, null); };
            menus.Join = (code, name) => { playerName = name; Connect(code, null); };
            menus.SpeedTestStart = () => StartSpeedTest();
            // Under test the window is often not in front (the desk is in use): the Input System would
            // switch the test's own mouse and keyboard off with the focus, and their clicks and Esc go nowhere.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-speedEsc") >= 0 || Array.IndexOf(Environment.GetCommandLineArgs(), "-menuInput") >= 0)
                UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-speedTest") is int st && st >= 0 && st + 1 < Environment.GetCommandLineArgs().Length)
                StartCoroutine(SpeedTestRun(Environment.GetCommandLineArgs()[st + 1], Array.IndexOf(Environment.GetCommandLineArgs(), "-speedShots") is int sh && sh >= 0 ? Environment.GetCommandLineArgs()[sh + 1] : null));
            if (shotsDir != null) StartCoroutine(MenuShots(shotsDir));
            if (TestArg("-titleShots") is string titleDir) StartCoroutine(TitleShots(titleDir));
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-menuInput") >= 0) StartCoroutine(MenuInput());
        }

        /// <summary>
        /// -menuInput: the menus driven by queued Input System events (a mouse and the keyboard, as a
        /// player's input arrives): the warning answered, a made-up code joined (an error), back,
        /// a room created by name. Logs each check as "Menu input:" and quits.
        /// </summary>
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

        Keyboard testKeys;
        Mouse testMouse;

        /// <summary>Test aid: one real key press, or a mouse movement, scroll or button, through the Input System.</summary>
        System.Collections.IEnumerator TestPress(Dictionary<string, object> body)
        {
            if (testKeys == null)
            {
                // As MenuInput: devices of their own, the desk's switched off.
                foreach (var device in UnityEngine.InputSystem.InputSystem.devices.ToArray())
                    if (device is Mouse || device is Keyboard) UnityEngine.InputSystem.InputSystem.DisableDevice(device);
                testKeys = UnityEngine.InputSystem.InputSystem.AddDevice<Keyboard>("Test keyboard");
                testMouse = UnityEngine.InputSystem.InputSystem.AddDevice<Mouse>("Test mouse");
                testKeys.MakeCurrent();
                testMouse.MakeCurrent();
                yield return null;
            }
            object key, button, v;
            if (body.TryGetValue("key", out key))
            {
                var k = (UnityEngine.InputSystem.Key)Enum.Parse(typeof(UnityEngine.InputSystem.Key), (string)key);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeys, new UnityEngine.InputSystem.LowLevel.KeyboardState(k));
                for (int i = 0; i < 4; i++) yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(testKeys, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield break;
            }
            if (body.TryGetValue("button", out button)) testButton = (bool)button;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(testMouse, new UnityEngine.InputSystem.LowLevel.MouseState
            {
                position = new Vector2(100, 100),
                delta = new Vector2(body.TryGetValue("dx", out v) ? Convert.ToSingle(v) : 0, body.TryGetValue("dy", out v) ? -Convert.ToSingle(v) : 0),
                scroll = new Vector2(0, body.TryGetValue("scroll", out v) ? Convert.ToSingle(v) : 0),
            }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, testButton));
        }

        bool testButton;

        System.Collections.IEnumerator MenuInput()
        {
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>("Test mouse");
            // A mouse of its own: the window runs unfocused under test, and the Input System parks
            // the real one while it is. The real ones are switched off too: a window opening under
            // the desk's cursor makes that mouse the current one, and its place would take the clicks.
            foreach (var device in UnityEngine.InputSystem.InputSystem.devices.ToArray())
                if (device is UnityEngine.InputSystem.Mouse && device != mouse) UnityEngine.InputSystem.InputSystem.DisableDevice(device);
            mouse.MakeCurrent();
            int failed = 0;
            menus.LogPointers();
            void Check(string what, bool ok) { if (!ok) failed++; Debug.Log("Menu input: " + (ok ? "ok   " : "FAIL ") + what); }
            System.Collections.IEnumerator Click(string text, int field = -1)
            {
                var p = field >= 0 ? menus.FieldPoint(field) : menus.ScreenPoint(text);
                // Again once a scroll (or the tab it opened) has been laid out.
                yield return new WaitForSecondsRealtime(0.2f);
                p = field >= 0 ? menus.FieldPoint(field) : menus.ScreenPoint(text);
                Check("found \"" + text + "\"", p != null);
                if (p == null) yield break;
                Debug.Log("Menu input: click state focused " + Application.isFocused + ", test mouse enabled " + mouse.enabled + ", current " + (UnityEngine.InputSystem.Mouse.current == mouse) + ", frame " + Time.frameCount + ", dt " + Time.unscaledDeltaTime.ToString("0.000"));
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p.Value });
                yield return new WaitForSecondsRealtime(0.15f);
                // Frames as well as time between the press and the release: on a slow frame both
                // would land in one update and UI Toolkit would see no press.
                int frame = Time.frameCount;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p.Value }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true));
                yield return new WaitForSecondsRealtime(0.1f);
                while (Time.frameCount < frame + 3) yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p.Value });
                yield return new WaitForSecondsRealtime(0.6f);
            }
            // Typing reaches UI Toolkit as the window's own key messages, so the test posts those.
            var window = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            System.Collections.IEnumerator Type(string text)
            {
                foreach (char c in text) { PostMessage(window, 0x0102, (IntPtr)c, (IntPtr)1); yield return new WaitForSecondsRealtime(0.05f); }
                yield return new WaitForSecondsRealtime(0.3f);
            }
            System.Collections.IEnumerator PressEnter()
            {
                PostMessage(window, 0x0100, (IntPtr)0x0D, (IntPtr)0x001C0001);
                yield return new WaitForSecondsRealtime(0.05f);
                PostMessage(window, 0x0101, (IntPtr)0x0D, unchecked((IntPtr)(int)0xC01C0001));
                yield return new WaitForSecondsRealtime(0.4f);
            }

            yield return new WaitForSecondsRealtime(1.5f);
            // The panel takes up a new mouse with its first event; this one only wakes it.
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(1, 1) });
            yield return new WaitForSecondsRealtime(0.3f);
            if (menus.WarningShown)
            {
                yield return Click("Continue");
                Check("warning answered", !menus.WarningShown);
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-story8") >= 0)
            {
                yield return Story8(Click, Type, Check);
                Debug.Log("Menu input: " + (failed == 0 ? "all passed" : failed + " failed"));
                Application.Quit();
                yield break;
            }
            yield return OptionsInput(mouse, window, Click, Type, PressEnter, Check);
            string joinCode = TestArg("-roomJoin");
            if (joinCode != null)
            {
                yield return RoomJoinInput(joinCode, Click, Type, PressEnter, Check);
                Debug.Log("Menu input: " + (failed == 0 ? "all passed" : failed + " failed"));
                Application.Quit();
                yield break;
            }
            // The title screen (owner, 2026-11-27): Start game opens Create and Join.
            yield return Click("START GAME");
            Check("start game list", menus.Current == "play");
            yield return Click("JOIN A ROOM");
            Check("join screen", menus.Current == "join");
            yield return Type("qqzzw");
            Check("code typed and upper-cased: " + string.Join("|", menus.FieldValues()), menus.FieldValues()[0] == "QQZZW");
            string saved = menus.FieldValues()[1];
            yield return Click("the name field", 1);
            yield return Type(saved == "" ? "Tester" : "");
            string name = saved == "" ? "Tester" : saved;
            Check("name typed: " + string.Join("|", menus.FieldValues()), menus.FieldValues()[1] == name);
            yield return PressEnter();
            float until = Time.realtimeSinceStartup + 10;
            while (menus.ShownError == "" && Time.realtimeSinceStartup < until) yield return null;
            Check("no such room: \"" + menus.ShownError + "\"", menus.ShownError != "" && room == null);
            yield return Click("BACK");
            Check("back to the start game list", menus.Current == "play");
            yield return Click("CREATE A ROOM");
            Check("create screen, name kept: " + string.Join("|", menus.FieldValues()), menus.Current == "create");
            if (menus.FieldValues()[0] == "") yield return Type(name);
            yield return Click("Create room");
            until = Time.realtimeSinceStartup + 15;
            while (room == null && Time.realtimeSinceStartup < until) yield return null;
            Check("room created as " + playerName + (room != null ? " (" + room.RoomId + ")" : ""), room != null && playerName == name);
            yield return RoomHostInput(mouse, name, Click, Check);
            Debug.Log("Menu input: " + (failed == 0 ? "all passed" : failed + " failed"));
            Application.Quit();
        }

        /// <summary>
        /// -menuInput -story8 (step E6, PRD Phase 7's done-when with a Unity host): through the real
        /// menus, makes a room, waits for 8 players (tools/playtest.ts e6 brings 7 bots, given the code
        /// by -codeFile), and plays two nights without restarting anything: Ready and Start, the night,
        /// its end screen, Rematch, a settings change (the Hardcore preset), Ready and Start again, the
        /// second night (new characters, the tasks afresh, Hardcore's night length), its end screen,
        /// and Leave. The bots end each night by dawn (a debug server's nightTime) and report what they see.
        /// </summary>
        System.Collections.IEnumerator Story8(Func<string, int, System.Collections.IEnumerator> click,
            Func<string, System.Collections.IEnumerator> type, Action<string, bool> check)
        {
            yield return click("START GAME", -1);
            yield return click("CREATE A ROOM", -1);
            if (menus.FieldValues()[0] == "") yield return type("Unity");
            yield return click("Create room", -1);
            yield return Until(() => room?.State?.players != null && menus.Current == "room", 20);
            check("room made: " + room?.RoomId, room != null && menus.Current == "room");
            // The speed test from inside a room is refused with a line (the room page has Options).
            yield return click("Options", -1);
            yield return click("Run the speed test", -1);
            yield return new WaitForSecondsRealtime(0.5f);
            check("speed test refused in a room", menus.Current == "options" && menus.Visible && menus.ScreenPoint("Leave the room first: the test moves the view round the hotel.") != null);
            yield return click("BACK", -1);
            check("back to the room page", menus.Current == "room");
            yield return Until(() => room.State.players.Count >= 8, 180);
            check("8 players in: " + string.Join(" / ", menus.PlayerRows()), room.State.players.Count == 8);
            bool OthersReady() { int n = 0; foreach (var kv in room.State.players) if (kv.Key != room.SessionId && kv.Value.ready) n++; return n == 7; }
            yield return Until(OthersReady, 60);
            check("the 7 others ready", OthersReady());
            yield return RoomShot("story-room-8");

            string characterWas = null;
            double lengthWas = 0;
            for (int n = 1; n <= 2; n++)
            {
                string tag = "night " + n + ": ";
                // The host has no Ready: Start counts as theirs.
                check(tag + "Start offered to the host", menus.ScreenPoint("Start the night") != null);
                yield return click("Start the night", -1);
                yield return Until(() => room.State.stage == "night" && night.End == null, 90);
                check(tag + "started (" + room.State.stage + ")", room.State.stage == "night" && night.End == null);
                yield return new WaitForSecondsRealtime(2);
                yield return RoomShot("story-started-" + n);
                // The room page stays up over the night's start until you go back to it (as the browser's).
                yield return click("Back to the night", -1);
                yield return new WaitForSecondsRealtime(1.5f);
                var mine = night.Me;
                check(tag + "the HUD is up, the room page and end screen away", !menus.Visible && !menus.EndUp && menus.NightBarUp);
                check(tag + "7 others drawn: " + others.Ids.Count(), others.Ids.Count() == 7);
                check(tag + "tasks afresh: " + room.State.tasksDone + "/" + room.State.tasksTotal + ", mine " + night.Tasks.Count, room.State.tasksDone == 0 && room.State.tasksTotal > 0 && night.Tasks.Count > 0);
                check(tag + "alive, as " + mine?.character + " (" + night.Role + ")", mine != null && mine.health == "alive" && !string.IsNullOrEmpty(mine.character));
                if (n == 1) { characterWas = mine?.character; lengthWas = room.State.nightLength; }
                else
                {
                    check(tag + "settings in effect: night " + lengthWas + " s -> " + room.State.nightLength + " s, code " + room.State.settingsCode,
                        room.State.settingsCode.StartsWith("HRD") && room.State.nightLength != lengthWas);
                    // Dealt afresh at random (HauntedRoom dealRoles), so the same one comes again one night in eight.
                    check(tag + "a character dealt again: " + characterWas + " -> " + mine?.character, mine != null && !string.IsNullOrEmpty(mine.character));
                }
                yield return RoomShot("story-night-" + n);
                yield return Until(() => night.End != null, 240);
                yield return new WaitForSecondsRealtime(2);
                check(tag + "ended: " + night.End?.Winner + " (" + night.End?.Reason + "), end screen up", night.End != null && menus.EndUp && menus.Visible == false);
                yield return RoomShot("story-end-" + n);
                if (n == 2) break;

                yield return click("Rematch", -1);
                yield return Until(() => room.State.stage == "waiting" && menus.Current == "room" && menus.Visible, 20);
                yield return new WaitForSecondsRealtime(1);
                check("rematch: back in the room, 8 players", room.State.stage == "waiting" && menus.Current == "room" && room.State.players.Count == 8);
                check("rematch: end screen and HUD gone, night cleared", !menus.EndUp && !menus.NightBarUp && night.End == null && night.Tasks.Count == 0);
                yield return RoomShot("story-rematch");
                yield return click("Change settings", -1);
                yield return click("Hardcore", -1);
                yield return Until(() => room.State.settingsCode.StartsWith("HRD"), 5);
                yield return new WaitForSecondsRealtime(0.5f);
                check("Hardcore chosen: shown " + menus.SettingsShown + ", server " + room.State.settingsCode,
                    room.State.settingsCode.StartsWith("HRD") && menus.SettingsShown.StartsWith(room.State.settingsCode));
                yield return click("BACK TO THE ROOM", -1);
                yield return Until(OthersReady, 60);
                check("the 7 others ready again", OthersReady());
            }
            yield return click("Leave", -1);
            yield return Until(() => room == null && menus.Current == "start", 10);
            check("left from the end screen: the start screen", room == null && menus.Current == "start" && menus.Visible);
        }

        static string TestArg(string key)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        System.Collections.IEnumerator ClickAt(UnityEngine.InputSystem.Mouse mouse, Vector2 p)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p });
            yield return new WaitForSecondsRealtime(0.15f);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true));
            yield return new WaitForSecondsRealtime(0.1f);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p });
            yield return new WaitForSecondsRealtime(0.6f);
        }

        /// <summary>-pageShots DIR: the screen as it is now, saved as DIR/unity-NAME.png and .json (its layout) for the browser comparison.</summary>
        System.Collections.IEnumerator RoomShot(string name)
        {
            string dir = TestArg("-pageShots");
            if (dir == null) yield break;
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "unity-" + name + ".png"));
            File.WriteAllText(Path.Combine(dir, "unity-" + name + ".json"), menus.Dump());
            yield return new WaitForSecondsRealtime(0.4f);
        }

        static System.Collections.IEnumerator Until(Func<bool> done, float sec)
        {
            float end = Time.realtimeSinceStartup + sec;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }

        /// <summary>
        /// -menuInput's room pass as host (step E3): the room page with its players (-roomPlayers N:
        /// wait for that many, e.g. tools/playtest.ts e3 bots and a browser player, given the code by
        /// -codeFile), the Hardcore preset, the match length changed by hand, back to the room, the
        /// first other player removed (Remove, then Sure?), a walk into the hotel and Esc back, Leave
        /// (twice), and a new room made after it.
        /// </summary>
        System.Collections.IEnumerator RoomHostInput(UnityEngine.InputSystem.Mouse mouse, string name,
            Func<string, int, System.Collections.IEnumerator> click, Action<string, bool> check)
        {
            yield return Until(() => (menus.Current == "room" || menus.Current == "mic") && room?.State?.players != null, 5);
            // Step E4: with voice on, the mic check opens by itself; it is done with the test tone (-voiceTone).
            yield return Until(() => menus.Current == "mic", voice != null ? 15 : 0);
            if (menus.Current == "mic")
            {
                check("mic check opened by itself", true);
                yield return RoomShot("mic");
                if (!micOptional)
                {
                    // A real server: later is allowed, but the room page says what is missing, and the
                    // check is found again under Options (main.ts showLookHint, #options-mic).
                    yield return click("Do it later", -1);
                    yield return new WaitForSecondsRealtime(0.5f);
                    check("room says the mic check is missing", menus.Current == "room" && menus.ScreenPoint("Do the mic check before you play.") != null);
                    yield return RoomShot("room-mic-needed");
                    yield return click("Options", -1);
                    yield return click("Test your mic or check it again", -1);
                    check("mic check from Options", menus.Current == "mic");
                }
                yield return click("Start mic check", -1);
                yield return Until(() => micChecked, 20);
                yield return new WaitForSecondsRealtime(0.5f);
                check("mic check done", micChecked && menus.ScreenPoint("Continue to the room") != null);
                yield return RoomShot("mic-done");
                yield return click("Continue to the room", -1);
                if (menus.Current == "options") yield return click("BACK", -1);
                check("look hint back to walking", menus.ScreenPoint("Walk around the hotel while you wait. Esc brings this page back.") != null);
            }
            check("room page shown: code " + room?.RoomId, menus.Visible && menus.Current == "room");
            yield return new WaitForSecondsRealtime(1);
            check("you in the list: " + string.Join(" / ", menus.PlayerRows()), menus.PlayerRows().Any(r => r.Contains(name)));
            int want = int.Parse(TestArg("-roomPlayers") ?? "1", CultureInfo.InvariantCulture);
            yield return Until(() => room.State.players.Count >= want, 180);
            // The others press Ready as they come in.
            yield return new WaitForSecondsRealtime(3);
            check(want + " in the room: " + string.Join(" / ", menus.PlayerRows()), menus.PlayerRows().Length >= want);
            yield return RoomShot("room-host");
            yield return click("Change settings", -1);
            check("settings screen", menus.Current == "settings");
            yield return RoomShot("settings-host");
            yield return click("ADVANCED", -1);
            yield return RoomShot("settings-advanced");
            yield return click("BASIC", -1);
            yield return click("Hardcore", -1);
            yield return Until(() => room.State.settingsCode.StartsWith("HRD"), 5);
            yield return new WaitForSecondsRealtime(0.3f);
            check("Hardcore: shown " + menus.SettingsShown + ", server " + room.State.settingsCode,
                room.State.settingsCode.StartsWith("HRD") && menus.SettingsShown.StartsWith(room.State.settingsCode));
            yield return new WaitForSecondsRealtime(2);
            yield return click("10 min", -1);
            yield return click("20 min", -1);
            yield return Until(() => room.State.settingsCode.StartsWith("CUS-20"), 5);
            yield return new WaitForSecondsRealtime(0.3f);
            check("match length 20 by hand: shown " + menus.SettingsShown + ", server " + room.State.settingsCode,
                room.State.settingsCode.StartsWith("CUS-20") && menus.SettingsShown.StartsWith(room.State.settingsCode));
            yield return new WaitForSecondsRealtime(2);
            yield return click("BACK TO THE ROOM", -1);
            check("back to the room, summary " + menus.SettingsShown, menus.Current == "room" && menus.SettingsShown.Contains("Custom · 20 min"));
            if (want > 1)
            {
                int before = room.State.players.Count;
                var rows = menus.PlayerRows();
                var p = menus.KickPoint(0);
                check("a Remove button", p != null);
                if (p != null)
                {
                    yield return ClickAt(mouse, p.Value);
                    check("Remove asks \"Sure?\"", menus.ScreenPoint("Sure?") != null && room.State.players.Count == before);
                    yield return ClickAt(mouse, menus.KickPoint(0) ?? p.Value);
                    yield return Until(() => room.State.players.Count == before - 1, 10);
                    yield return new WaitForSecondsRealtime(0.5f);
                    check("removed one: " + string.Join(" / ", rows) + "  ->  " + string.Join(" / ", menus.PlayerRows()),
                        room.State.players.Count == before - 1 && menus.PlayerRows().Length == before - 1);
                }
                yield return new WaitForSecondsRealtime(2);
            }
            // Into the hotel and back with Esc (a keyboard of the test's own, as the mouse).
            yield return click("Walk around the hotel", -1);
            yield return new WaitForSecondsRealtime(0.5f);
            check("walking: mouse held, page away", Cursor.lockState == CursorLockMode.Locked && !menus.Visible && hud.PageUp == false);
            var keys = UnityEngine.InputSystem.InputSystem.AddDevice<Keyboard>("Test keyboard");
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Escape));
            yield return new WaitForSecondsRealtime(0.1f);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return new WaitForSecondsRealtime(0.5f);
            check("Esc: the page is back", Cursor.lockState != CursorLockMode.Locked && menus.Visible && menus.Current == "room");
            UnityEngine.InputSystem.InputSystem.RemoveDevice(keys);
            yield return click("Leave room", -1);
            check("Leave asks again", menus.ScreenPoint("Click again to leave") != null && room != null);
            yield return RoomShot("room-leave");
            yield return click("Click again to leave", -1);
            check("left: the start screen, no room", room == null && menus.Visible && menus.Current == "start" && menuCamera != null);
            yield return new WaitForSecondsRealtime(1);
            yield return click("START GAME", -1);
            yield return click("CREATE A ROOM", -1);
            yield return click("Create room", -1);
            // A new room asks for the mic check again (main.ts reloads the page on leaving).
            yield return Until(() => room != null && (menus.Current == "room" || menus.Current == "mic"), 15);
            yield return new WaitForSecondsRealtime(voice != null ? 4 : 1);
            check("a new room after leaving: " + room?.RoomId + ", " + string.Join(" / ", menus.PlayerRows()) + ", on " + menus.Current,
                room != null && (menus.Current == "room" || (voice != null && menus.Current == "mic")) && menus.PlayerRows().Length == 1);
            yield return new WaitForSecondsRealtime(1);
        }

        /// <summary>
        /// -menuInput -roomJoin CODE (step E3): joins a browser host's room through the Join screen,
        /// logs each settings change it is shown, and waits (4 minutes at most) to be removed: back at
        /// Start with the host's reason.
        /// </summary>
        System.Collections.IEnumerator RoomJoinInput(string code, Func<string, int, System.Collections.IEnumerator> click,
            Func<string, System.Collections.IEnumerator> type, Func<System.Collections.IEnumerator> enter, Action<string, bool> check)
        {
            yield return click("START GAME", -1);
            yield return click("JOIN A ROOM", -1);
            yield return type(code.ToLowerInvariant());
            if (menus.FieldValues()[1] == "")
            {
                yield return click("the name field", 1);
                yield return type("Unity");
            }
            yield return enter();
            yield return Until(() => room != null && menus.Current == "room" && room.State?.players != null, 15);
            yield return new WaitForSecondsRealtime(1.5f);
            check("in the browser host's room " + code + ": " + string.Join(" / ", menus.PlayerRows()), room != null && menus.Current == "room");
            check("a guest sees the settings, not changes them", menus.ScreenPoint("See all settings") != null && menus.ScreenPoint("Change settings") == null);
            yield return RoomShot("room-guest");
            yield return click("See all settings", -1);
            yield return RoomShot("settings-guest");
            yield return click("BACK TO THE ROOM", -1);
            string seen = menus.SettingsShown;
            Debug.Log("Menu input: settings shown " + seen);
            int changes = 0;
            float end = Time.realtimeSinceStartup + 240;
            while (room != null && Time.realtimeSinceStartup < end)
            {
                if (menus.SettingsShown != seen) { seen = menus.SettingsShown; changes++; Debug.Log("Menu input: settings shown " + seen); }
                yield return null;
            }
            check(changes + " settings changes seen", changes > 0);
            yield return new WaitForSecondsRealtime(0.5f);
            check("removed: start screen saying \"" + menus.ShownError + "\"",
                room == null && menus.Current == "start" && menus.ShownError == "The host removed you from the room.");
        }

        /// <summary>
        /// -menuInput's Options pass (step E2): a slider dragged, a box ticked, the sensitivity typed,
        /// Low then High chosen, a key refused and one rebound, the keys reset. What the player had is put back.
        /// </summary>
        System.Collections.IEnumerator OptionsInput(UnityEngine.InputSystem.Mouse mouse, IntPtr window,
            Func<string, int, System.Collections.IEnumerator> click, Func<string, System.Collections.IEnumerator> type,
            Func<System.Collections.IEnumerator> enter, Action<string, bool> check)
        {
            int volume = Options.Volume;
            bool photo = Options.Photosensitive;
            double sensitivity = Options.Sensitivity;
            string quality = Options.Quality;
            void Key(int vk, int scan)
            {
                PostMessage(window, 0x0100, (IntPtr)vk, (IntPtr)(0x00000001 | scan << 16));
                PostMessage(window, 0x0101, (IntPtr)vk, unchecked((IntPtr)(int)(0xC0000001 | (uint)scan << 16)));
            }
            void Move(Vector2 p, bool down)
            {
                var state = new UnityEngine.InputSystem.LowLevel.MouseState { position = p };
                if (down) state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, state);
            }
            yield return click("OPTIONS", -1);
            check("options screen", menus.Current == "options");
            // Pressed at 30 %, dragged to 50 %, let go: the slider follows the held button.
            menus.RangePoint(0, 0.3f);
            yield return new WaitForSecondsRealtime(0.3f);
            Move(menus.RangePoint(0, 0.3f), false);
            yield return new WaitForSecondsRealtime(0.15f);
            Move(menus.RangePoint(0, 0.3f), true);
            yield return new WaitForSecondsRealtime(0.2f);
            check("volume pressed at 30%: " + Options.Volume, Options.Volume == 30);
            Move(menus.RangePoint(0, 0.5f), true);
            yield return new WaitForSecondsRealtime(0.2f);
            Move(menus.RangePoint(0, 0.5f), false);
            yield return new WaitForSecondsRealtime(0.3f);
            check("volume dragged to 50%: " + Options.Volume + ", heard at " + AudioListener.volume, Options.Volume == 50 && Mathf.Approximately(AudioListener.volume, Options.Muted ? 0 : 0.5f));
            yield return click("Photosensitivity mode", -1);
            check("photosensitivity toggled", Options.Photosensitive != photo);
            yield return click("Photosensitivity mode", -1);
            check("photosensitivity back", Options.Photosensitive == photo);
            yield return click("the sensitivity box", 0);
            // Clear the box (Backspace and Delete as key messages), then type.
            for (int i = 0; i < 8; i++)
            {
                Key(0x08, 0x0E);
                Key(0x2E, 0x153);
                yield return new WaitForSecondsRealtime(0.05f);
            }
            yield return type("3.18");
            yield return enter();
            check("sensitivity typed: " + Options.Sensitivity, Math.Abs(Options.Sensitivity - 3.18) < 1e-9);
            yield return click(Options.Quality == "auto" ? "Auto" : Options.Quality == "high" ? "High" : "Low", -1);
            yield return click("Low", -1);
            check("quality Low: " + Options.Quality + ", drawing " + HauntedQuality.Current, Options.Quality == "low" && HauntedQuality.Current == HauntedQuality.Level.Low);
            yield return click("Low", -1);
            yield return click("High", -1);
            check("quality High: drawing " + HauntedQuality.Current, Options.Quality == "high" && HauntedQuality.Current == HauntedQuality.Level.High);
            // Rebinding: use (E) waits for a key; L is a debug key and is refused; F is taken.
            yield return click("E", -1);
            check("listening for a key", menus.Listening);
            Key(0x4C, 0x26);
            yield return new WaitForSecondsRealtime(0.4f);
            check("L refused, still listening", menus.Listening && Options.Keys.Code("use") == "KeyE" && menus.ScreenPoint("Not that key") != null);
            Key(0x46, 0x21);
            yield return new WaitForSecondsRealtime(0.4f);
            check("use bound to F: " + Options.Keys.Code("use") + ", hint \"" + Options.Keys.Hint("Hold E  Hide") + "\"", !menus.Listening && Options.Keys.Code("use") == "KeyF" && Options.Keys.Hint("Hold E  Hide") == "Hold F  Hide");
            yield return click("Reset all keys", -1);
            check("keys reset", Options.Keys.Code("use") == "KeyE" && Options.Keys.Code("flashlight") == "KeyF" && menus.ScreenPoint("E") != null);
            // Put back what this player had.
            Options.Volume = volume;
            Options.Photosensitive = photo;
            Options.Sensitivity = sensitivity;
            Options.Quality = quality;
            Options.Notify();
            yield return click("BACK", -1);
            check("back to start from options", menus.Current == "start");
        }

        /// <summary>
        /// -menuShots DIR: each menu screen in turn, saved as DIR/unity-NAME.png, then quits. For step
        /// E's comparison with the browser (delete PlayerPrefs' photoWarningSeen to see the warning).
        /// </summary>
        System.Collections.IEnumerator MenuShots(string dir)
        {
            Directory.CreateDirectory(dir);
            if (menus.WarningShown)
            {
                yield return new WaitForSecondsRealtime(1.2f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "unity-warning.png"));
                File.WriteAllText(Path.Combine(dir, "unity-warning.json"), menus.Dump());
                yield return null;
                yield return null;
                menus.HideWarning();
            }
            foreach (var screen in new[] { "start", "play", "about", "create", "join", "options", "options-end" })
            {
                if (screen == "start") menus.Reset("start");
                else if (screen == "options-end") menus.ScrollToEnd();
                else { menus.Reset("start"); menus.Go(screen); }
                yield return new WaitForSecondsRealtime(1.2f);
                if (screen == "options") Debug.Log(menus.KerningLog());
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "unity-" + screen + ".png"));
                File.WriteAllText(Path.Combine(dir, "unity-" + screen + ".json"), menus.Dump());
                yield return null;
                yield return null;
            }
            // The last picture is written a moment after it is asked for.
            yield return new WaitForSecondsRealtime(1);
            Debug.Log("Menu shots saved to " + dir);
            Application.Quit();
        }

        /// <summary>
        /// Why this copy cannot play on that server (they speak different versions, config.protocol),
        /// or null. The server checks too, but one from before the check would let us in and the
        /// night would go wrong, so we ask first. No answer is no verdict: joining says what is wrong.
        /// </summary>
        static async Task<string> VersionProblem(string server, int mine)
        {
            using (var req = UnityWebRequest.Get("http" + server.Substring(2).TrimEnd('/') + "/health"))
            {
                req.timeout = VersionCheckTimeoutSec;
                var sent = req.SendWebRequest();
                while (!sent.isDone) await Task.Yield();
                if (req.result != UnityWebRequest.Result.Success) { Debug.Log("Version check: no answer (" + req.error + ")"); return null; }
                object theirs = null;
                try { (Json.Parse(req.downloadHandler.text) as Dictionary<string, object>)?.TryGetValue("protocol", out theirs); }
                catch (Exception e) { Debug.Log("Version check: not an answer we know (" + e.Message + ")"); return null; }
                // A server from before the check says no version.
                double its = theirs == null ? 0 : Convert.ToDouble(theirs, CultureInfo.InvariantCulture);
                Debug.Log("Version check: ours " + mine + ", the server's " + its);
                return its == mine ? null
                    : its < mine ? "The game server is older than your copy of the game. Try again later."
                    : "Your copy of the game is too old for this server. Download the new version.";
            }
        }
        /// <summary>The free server takes a minute or two to wake.</summary>
        const int VersionCheckTimeoutSec = 150;

        async void Connect(string code, string script)
        {
            busy = true;
            if (menus != null) menus.SetBusy(true);
            status = code == null ? "Creating a room..." : "Joining " + code + "...";
            try
            {
                int protocol = (int)Json.Num(config, "protocol");
                string problem = await VersionProblem(serverUrl, protocol);
                if (problem != null) throw new Exception(problem);
                client = new Client(serverUrl);
                var options = new Dictionary<string, object> { { "name", playerName }, { "protocol", protocol } };
                room = code == null
                    ? await client.Create<GameState>(RoomName, options)
                    : await client.JoinById<GameState>(code.Trim().ToUpperInvariant(), options);
                OnJoined(script);
            }
            catch (Exception e)
            {
                status = "Could not join: " + e.Message;
                Debug.LogError(status);
                busy = false;
                if (menus != null) { status = ""; menus.SetBusy(false); menus.ShowError(menus.JoinErrorText(e.Message)); }
            }
        }

        void OnJoined(string script)
        {
            status = "";
            busy = false;
            if (menuCamera != null) { Destroy(menuCamera.gameObject); menuCamera = null; }
            var move = GameData.LoadMovement(config);
            me = new LocalPlayer(hotel, move, config);
            ApplyOptions();
            held = new HeldTorch(me.Camera.transform);
            if (script == "walk") me.Script = WalkScript;
            var joined = room;
            room.OnStateChange += (state, first) => { if (room == joined) OnState(state); };
            room.OnLeave += code =>
            {
                Debug.Log("Left the room (" + code + ")");
                if (room != joined) return;
                status = "Left the room (" + code + ")";
                if (roomPage) leftWith = code;
            };
            room.OnError += (code, message) => Debug.LogError("Room error " + code + ": " + message);
            night = new Night(room, map, config) { MyName = playerName };
            night.Flashed += (by, x, z) =>
            {
                items.Flash(by == room.SessionId, x, z);
                others.Startle(Coords.Place(world, x, z), FlashStartM, 1, true, by);
            };
            ListenForTasks();
            hud = new Hud(night, () => room.State, () => room.SessionId, (type, msg) => { if (msg == null) room.Send(type); else room.Send(type, msg); }, config);
            meetingScreen = new MeetingScreen(night, config, (type, msg) => room.Send(type, msg));
            hud.Meeting = meetingScreen;
            // Step E5: the night's screens in the menus' panel (a run without menus keeps Hud's plain ones).
            hud.Ui = menus;
            hud.World = world;
            hud.Here = () => me != null ? new Vector2((float)me.State.X, (float)me.State.Z) : (Vector2?)null;
            hud.StaminaLeft = () => me != null && move.StaminaSec > 0 ? me.State.Stamina / move.StaminaSec : 1;
            hud.Facing = () => me != null ? me.Yaw : 0;
            if (menus != null) menus.SetFloorPlan(world, map.Walls);
            if (menus != null)
            {
                menus.ForgetRoom();
                menus.ShowNight(true);
                menus.EndRematch = () => { if (room != null) room.Send("rematch"); };
                menus.EndLeave = LeaveRoom;
            }
            EnterRoomPage();
            ListenForGhost();
            StartVoice();
            room.Send("tasksRequest");
            room.Send("bagRequest");
            if (autoReady) room.Send("ready", new Dictionary<string, object> { { "ready", true } });
            if (room.State != null) OnState(room.State);
            inRoomSince = Time.realtimeSinceStartupAsDouble;
            Debug.Log("In room " + room.RoomId + " as " + room.SessionId);
            if (codeFile != null) File.WriteAllText(codeFile, room.RoomId);
        }

        /// <summary>
        /// Asks for the voice pass once the handlers are in place, as the browser does: the server
        /// answers with where and how to join LiveKit, or that voice is off on this server.
        /// </summary>
        bool micOptional, micChecked;

        void ShowVoice(Menus.MicState state, string error = null)
        {
            Debug.Log("Voice: " + state + (error != null ? " (" + error + ")" : ""));
            if (menus != null && roomPage) menus.SetVoice(state, error, micOptional);
        }

        void StartVoice()
        {
            voice = new Voice(this) { TestToneHz = voiceToneHz };
            bool answered = false;
            room.OnMessage<Dictionary<string, object>>("voice", msg =>
            {
                if (answered) return;
                answered = true;
                object url, token, optional;
                if (msg != null && msg.TryGetValue("url", out url) && msg.TryGetValue("token", out token))
                {
                    micOptional = msg.TryGetValue("micOptional", out optional) && optional is bool && (bool)optional;
                    voice.Connect((string)url, (string)token);
                }
                else
                {
                    Debug.Log("Voice is off on this server");
                    ShowVoice(Menus.MicState.Off);
                }
            });
            // Step E4 (game.ts attach, main.ts setVoice): the mic check before Ready.
            micChecked = false;
            voice.StatusChanged += state =>
            {
                switch (state)
                {
                    case Voice.State.Connecting: ShowVoice(Menus.MicState.Connecting); break;
                    case Voice.State.NoMic: ShowVoice(Menus.MicState.NoMic); break;
                    case Voice.State.Failed: ShowVoice(Menus.MicState.Failed); break;
                    case Voice.State.On: ShowVoice(micChecked ? Menus.MicState.Ready : Menus.MicState.NeedsCheck); break;
                }
            };
            room.OnMessage<Dictionary<string, object>>("micCheck", msg =>
            {
                object ok, reason;
                if (msg != null && msg.TryGetValue("ok", out ok) && ok is bool && (bool)ok)
                {
                    micChecked = true;
                    ShowVoice(Menus.MicState.Ready);
                }
                else ShowVoice(Menus.MicState.NeedsCheck, msg != null && msg.TryGetValue("reason", out reason) ? reason as string : null);
                Debug.Log("Mic check: " + (micChecked ? "done" : "not heard"));
            });
            if (menus != null)
            {
                menus.StartMicCheck = () => { room.Send("micCheck"); ShowVoice(Menus.MicState.Checking); };
                menus.MicLevel = () => voice != null ? voice.MicLevel() : 0;
            }
            room.OnMessage<Dictionary<string, object>>("voiceMix", msg =>
            {
                var mix = new Dictionary<string, float[]>();
                foreach (var kv in msg)
                {
                    var list = kv.Value as System.Collections.IList;
                    if (list == null || list.Count < 3) continue;
                    mix[kv.Key] = new[] { Convert.ToSingle(list[0], CultureInfo.InvariantCulture), Convert.ToSingle(list[1], CultureInfo.InvariantCulture), Convert.ToSingle(list[2], CultureInfo.InvariantCulture) };
                }
                voice.SetMix(mix);
            });
            room.Send("voiceRequest");
        }

        /// <summary>For tests: walk forward, turn, walk on, and look around, so others can see us move.</summary>
        MoveInput WalkScript(double time)
        {
            double t = time - inRoomSince;
            double phase = t % 8;
            var input = new MoveInput { Forward = phase < 6 ? 1 : 0, Yaw = me.Yaw, Pitch = 0 };
            if (phase >= 6) input.Yaw = me.Yaw + 1.5 * (1.0 / 20);
            return input;
        }

        void OnState(GameState state)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (var kv in state.doors)
            {
                hotel.SetDoorOpen(kv.Key, kv.Value.open);
                doors.SetOpen(kv.Key, kv.Value.open);
            }
            int placed = 0;
            foreach (var kv in state.relics) if (kv.Value.status == "placed" || kv.Value.status == "crumbled") placed++;
            if (state.relics.Count > 0) doors.SetSlots(placed, state.relics.Count);
            var ids = new HashSet<string>();
            foreach (var kv in state.players)
            {
                var p = kv.Value;
                if (kv.Key == room.SessionId)
                {
                    me.Mode = !string.IsNullOrEmpty(state.meeting) ? MoveMode.Frozen
                        : p.health == "dead" ? MoveMode.Wisp
                        : p.health == "downed" ? MoveMode.Crawl
                        : !string.IsNullOrEmpty(p.hidingSpot) ? MoveMode.Frozen
                        : !string.IsNullOrEmpty(p.relic) || Things.Heavy(p.holding) ? MoveMode.Carry
                        : MoveMode.Normal;
                    if (!me.Ready) { me.Yaw = p.yaw; me.Pitch = p.pitch; }
                    if (p.health == "downed" && healthWas == "alive") me.Shake(DownedShakeSec, DownedShakeRad);
                    healthWas = p.health;
                    me.Reconcile(p.x, p.z, p.stamina, p.regenWait, p.crouching, p.lastSeq);
                    if (p.flashlightOn != flashlightWas) Debug.Log("Flashlight " + (p.flashlightOn ? "on" : "off"));
                    flashlightWas = p.flashlightOn;
                    me.FlashlightOn = p.flashlightOn;
                    continue;
                }
                ids.Add(kv.Key);
                // remotePlayers.ts: the dead lie where they fell until the body is gone; a hider is out of sight.
                bool dead = p.health == "dead";
                bool visible = p.connected && string.IsNullOrEmpty(p.hidingSpot) && !(dead && p.bodyGone);
                double x = dead ? p.bodyX : p.x, z = dead ? p.bodyZ : p.z;
                others.Push(kv.Key, now, x, z, p.yaw, p.pitch, p.crouching && !dead, new RemotePlayers.Latest
                {
                    Name = p.name ?? "", Health = p.health ?? "alive", Character = Cast(p.name, p.character) ?? "",
                    Colour = Characters.ColourOf(Cast(p.name, p.character)), FlashlightOn = p.flashlightOn && p.health == "alive",
                    Visible = visible, X = x, Z = z, Holding = p.holding ?? "", Relic = !string.IsNullOrEmpty(p.relic), Action = p.action ?? "", Progress = p.actionProgress,
                });
            }
            others.Keep(ids);
            night.OnState();
            items.OnState(state);
            stations.OnState(state);
            // A meeting stops anything in your hands; a new night forgets the old one's work.
            bool meeting = !string.IsNullOrEmpty(state.meeting);
            if (meeting && !wasMeeting)
            {
                // Everyone stops; let go of the mouse so you can vote; anything in your hands stops (game.ts updateMeeting).
                if (taskState == "open") LeaveTask();
                CloseWheel(false);
                meetingScreen.Begin();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Debug.Log("Meeting: " + state.meetingCaller + (string.IsNullOrEmpty(state.meetingBody) ? " rang the bell" : " reported " + state.meetingBody));
            }
            wasMeeting = meeting;
            haunting.OnState(state, room.SessionId, BasementOpen(state));
            if (state.stage == "waiting" && nightSince >= 0) { haunting.Reset(); ForgetWork(); }
            if (state.stage == "waiting" && taskState != "none") { taskState = "none"; if (hands.Active) StopHands(); }
            if (state.stage == "night" && nightSince < 0) nightSince = now;
            if (state.stage == "waiting") { nightSince = -1; endSince = -1; }
            if (askPossessed && state.stage == "waiting")
            {
                // Test: ask to be the possessed this night (debug servers only).
                askPossessed = false;
                room.Send("debug", new Dictionary<string, object> { { "possessed", true } });
            }
            // Try a new task alone, in peace (GDD 26.18): servers that are not for testing ignore it.
            if (tryTask != null && !tryAsked && state.stage == "waiting")
            {
                tryAsked = true;
                room.Send("debug", new Dictionary<string, object> { { "trialTasks", true }, { "mystery", false } });
                room.Send("debug", new Dictionary<string, object> { { "giveTask", tryTask } });
            }
            if (tryTask != null && tryAsked && !tryQuiet && state.stage == "night")
            {
                tryQuiet = true;
                room.Send("debug", new Dictionary<string, object> { { "toggleGhost", true }, { "freezeClock", true } });
            }
            if (startWith > 0 && state.stage == "waiting" && state.host == room.SessionId && state.players.Count >= startWith)
            {
                startWith = -startWith;
                room.Send("debug", new Dictionary<string, object> { { "startNow", true } });
                Debug.Log("Starting the night with " + state.players.Count + " players");
            }
        }

        void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (menus != null) menus.Tick();
            CountFrames(Time.unscaledDeltaTime);
            stations.Update(Time.timeAsDouble);
            UpdateBlackout(Time.deltaTime);
            doors.Update(Time.deltaTime);
            if (leftWith.HasValue)
            {
                // main.ts onLeave: removed by the host, or the connection lost: back to Start, saying why.
                int code = leftWith.Value;
                leftWith = null;
                string reason = night != null && night.KickedReason != null ? night.KickedReason
                    : code != 4000 ? "Lost the connection to the room. If the server restarted, that night is lost." : null;
                LeaveRoomPage(reason);
            }
            if (room != null && me != null)
            {
                if (roomPage) UpdateRoomPage();
                HandleKeys();
                MeasureForAuto(Time.unscaledDeltaTime);
                me.Update(Time.deltaTime, now, input => room.Send("input", new Dictionary<string, object>
                {
                    { "seq", input.Seq }, { "forward", input.Forward }, { "right", input.Right },
                    { "run", input.Run }, { "crouch", input.Crouch }, { "yaw", input.Yaw }, { "pitch", input.Pitch },
                }));
                if (night.End != null && hands.Active) StopHands();
                var feet = me.Camera.transform.position - Vector3.up * (float)Json.Num(Json.Obj(config, "movement"), "eyeHeightM");
                if (beam == null) beam = new BeamAdaptation(dressed?.Root);
 beam.Bodies = ray => others != null ? others.NearestBody(ray) : float.PositiveInfinity;
                float flicker = haunting.Update(now, Time.deltaTime, feet, me.Camera);
                PlaySounds(now, Time.deltaTime);
                beamNow = flashlightWas ? flicker : 0;
                me.Brightness = flicker * beam.Update(Time.deltaTime, me.Camera);
                // game.ts: the torch in your hand, not while working a task, holding up the camera, or as a Wisp.
                var mine = night.Me;
                if (mine != null) held.Wear(heldTest ?? Cast(mine.name, mine.character));
                held.Fill(fillSky, fillGround);
                me.BeamTo = held.BeamTo;
                me.BeamFrom = held.Update(Time.deltaTime, me.Camera.transform.position, me.Yaw, me.Pitch,
                    (mine == null || mine.health != "dead") && (!hands.Active || hands.HandsShown) && !hud.CameraRaised && !hud.TaskViewfinder, flashlightWas, flicker, dressed != null ? dressed.Power : 1);
                if (night.End != null || (night.Me != null && night.Me.health != "alive")) CloseWheel(false);
                if (bot != null) bot.Frame();
                UpdateHands(Time.deltaTime);
                others.Reveal(Recognises);
                others.Update(now, me.Camera);
                UpdateBag();
                hud.Prompt = night.PromptAt(me.State.X, me.State.Z);
                UpdateItems(now);
                UpdateCues(now);
                hud.WheelOpen = wheelOpen;
                hud.WheelSelected = wheelOpen ? PowerHud.Pick(wheelMouse) : null;
                if (voice != null)
                {
                    voice.Update(others.PositionOf);
                    if (now >= nextVoiceLog)
                    {
                        nextVoiceLog = now + 2;
                        foreach (var id in others.Ids) Debug.Log("Voice level from " + id + ": " + voice.HeardLevel(id).ToString("0.000", CultureInfo.InvariantCulture) + " (" + voice.SpeakerCount + " heard)");
                    }
                }
                RunTestSchedule(now);
            }
        }

        void LateUpdate()
        {
            if (others != null) others.LateUpdate(me != null ? me.Camera : null);
            if (hands.Active) hands.Task.LateUpdate(Time.deltaTime);
            if (haunting != null && me != null) haunting.LateUpdate(me.Camera.transform.position, Time.deltaTime);
            if (heldTest != null && me != null)
            {
                me.Camera.transform.rotation = Quaternion.identity;
                me.Camera.cullingMask = HauntedHeld.HeldMask;
                me.Camera.clearFlags = CameraClearFlags.SolidColor;
                me.Camera.backgroundColor = Color.black;
            }
        }
        /// <summary>-heldTest: whose hand to show alone (a test aid).</summary>
        string heldTest;
        /// <summary>-cast: characters drawn in place of the dealt ones, by player name (a test aid).</summary>
        readonly Dictionary<string, string> cast = new Dictionary<string, string>();
        string Cast(string name, string character) => name != null && cast.TryGetValue(name, out var c) ? c : character;

        /// <summary>Whether you can tell who another player is right now (GDD 22.2; game.ts recognises).</summary>
        bool Recognises(string id)
        {
            var other = others.StateOf(id);
            if (other == null || me == null || room?.State == null) return false;
            var f = Json.Obj(config, "flashlight");
            double darkVisionM = Json.Num(f, "darkVisionM"), nameRevealM = Json.Num(f, "nameRevealM");
            double halfRad = Json.Num(f, "coneHalfAngleDeg") * Math.PI / 180;
            double myX = me.State.X, myZ = me.State.Z;
            // Measured in the drawn world, so a floor above is further than its plan says (levels.ts worldDistance).
            float distM = Vector3.Distance(Coords.Place(world, myX, myZ), Coords.Place(world, other.X, other.Z));
            bool meeting = !string.IsNullOrEmpty(room.State.meeting);
            if (meeting || distM <= darkVisionM) return true;
            if (!flashlightWas || distM > nameRevealM) return false;
            double toward = Math.Atan2(-(other.X - myX), -(other.Z - myZ));
            double d = toward - me.Yaw;
            if (Math.Abs(Math.Atan2(Math.Sin(d), Math.Cos(d))) > halfRad) return false;
            return hotel.Collision.LineOfSight(myX, myZ, other.X, other.Z, Json.Num(Json.Obj(config, "movement"), "eyeHeightM"));
        }

        void HandleKeys()
        {
            var k = Keyboard.current;
            var mouse = Mouse.current;
            lockedThisFrame = false;
            // The lobby and the end screen keep the mouse for their buttons.
            bool menu = room.State == null || night.End != null || !string.IsNullOrEmpty(room.State.meeting)
                || (roomPage ? pageUp : room.State.stage == "waiting");
            if (menu && Cursor.lockState == CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (!menu && mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                lockedThisFrame = true;
            }
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (taskState == "open") LeaveTask();
                CloseWheel(false);
                if (bagOpen) OpenBag(false);
            }
            // The player's keys (Options.Keys, keys.ts); the mouse button and Esc stay fixed.
            hud.ShowTasks = KeyInput.Held("status") || tabTest;
            // The power wheel (GDD 14.2, input.ts): its key opens it, letting go uses the power the mouse points at.
            if (KeyInput.Pressed("powers") && Cursor.lockState == CursorLockMode.Locked && !hands.Active && !bagOpen) OpenWheel();
            if (KeyInput.Released("powers") && wheelOpen && wheelTestKind == null) CloseWheel(true);
            var mine = night.Me;
            if (Cursor.lockState != CursorLockMode.Locked) return;
            // The bag (GDD 26.18): number keys and the wheel choose, a click uses what is in your hand.
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame && !lockedThisFrame;
            if (hands.Active)
            {
                // Working (client/src/input.ts): the button grabs (the right one tips the roses' bucket), use or a step
                // stops, the flashlight still works. While either is down the mouse moves the hands, not the view.
                if (click) me.HandDown = hands.Button(false, true);
                if (mouse != null && mouse.leftButton.wasReleasedThisFrame) me.HandDown = hands.Button(false, false);
                if (mouse != null && mouse.rightButton.wasPressedThisFrame && !lockedThisFrame) me.HandDown = hands.Button(true, true);
                if (mouse != null && mouse.rightButton.wasReleasedThisFrame) me.HandDown = hands.Button(true, false);
                if (KeyInput.Pressed("flashlight")) room.Send("flashlight");
                bool stop = KeyInput.Pressed("use") || KeyInput.Pressed("forward") || KeyInput.Pressed("back") || KeyInput.Pressed("left") || KeyInput.Pressed("right");
                if (stop && taskState == "open") LeaveTask();
                if (KeyInput.Released("use")) room.Send("use", new Dictionary<string, object> { { "down", false } });
                return;
            }
            // game.ts onFloorKey: a Wisp floats to the floor above or below (GDD 17).
            bool wisp = mine != null && mine.health == "dead" && string.IsNullOrEmpty(room.State.meeting);
            if (wisp && KeyInput.Pressed("floatUp")) room.Send("wispFloor", new Dictionary<string, object> { { "dir", 1 } });
            if (wisp && KeyInput.Pressed("crouch")) room.Send("wispFloor", new Dictionary<string, object> { { "dir", -1 } });
            if (KeyInput.Pressed("bag")) OpenBag(!bagOpen);
            if (bag != null && !wheelOpen)
            {
                for (int i = 0; i < bag.Row; i++) if (KeyInput.Pressed("slot" + (i + 1))) bag.Choose(i);
                float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0;
                if (scroll != 0) bag.Step(scroll > 0 ? -1 : 1);
            }
            if (bagOpen)
            {
                if (click) { bagDragging = BagSlotUnder(); if (bagDragging >= 0 && bag.Slots[bagDragging] == "") bagDragging = -1; }
                if (mouse != null && mouse.leftButton.wasReleasedThisFrame && bagDragging >= 0) { bag.Swap(bagDragging, BagSlotUnder()); bagDragging = -1; }
            }
            else if (click) UseThing();
            if (KeyInput.Pressed("flashlight")) room.Send("flashlight");
            if (KeyInput.Pressed("drop")) DropThing();
            if (KeyInput.Pressed("give") && bag != null) GiveThing();
            if (KeyInput.Pressed("use")) room.Send("use", new Dictionary<string, object> { { "down", true } });
            if (KeyInput.Released("use")) room.Send("use", new Dictionary<string, object> { { "down", false } });
        }

        bool lockedThisFrame;

        // Screen shake (game.ts, GDD 23): a short jolt when a hunt starts, a harder one when you are knocked down.
        const float HuntShakeSec = 0.6f, HuntShakeRad = 0.012f, DownedShakeSec = 0.8f, DownedShakeRad = 0.03f;
        /// <summary>Your health at the last update, to shake the view when you are knocked down.</summary>
        string healthWas = "";
        /// <summary>A test chose the quality ("-quality"): Options and Auto leave it alone.</summary>
        bool qualityForced;

        // game.ts: Auto lets the hotel settle, then counts frames; at this rate or better it keeps High.
        const double AutoSettleSec = 2, AutoMeasureSec = 5, AutoHighFps = 55;
        // game.ts FPS_COUNTER_SEC: the counter's average is over this long.
        const double FpsCounterSec = 0.5;
        double autoSec, fpsSec;
        int autoFrames, fpsFrames;
        bool fpsShown;
        /// <summary>Test aid "-showFps": the counter for this run, without changing the player's choice.</summary>
        static readonly bool fpsTest = Array.IndexOf(Environment.GetCommandLineArgs(), "-showFps") >= 0;
        Unity.Profiling.ProfilerRecorder drawCalls, triangles;

        /// <summary>
        /// Auto quality (game.ts measureFrame): the first time you are in the hotel, a few seconds'
        /// frame rate chooses High or Low for this computer, remembered from then on.
        /// </summary>
        void MeasureForAuto(double dt)
        {
            if (qualityForced || Options.Quality != "auto" || Options.AutoQuality != null || !me.Ready) return;
            autoSec += dt;
            if (autoSec > AutoSettleSec) autoFrames++;
            if (autoSec < AutoSettleSec + AutoMeasureSec) return;
            double rate = autoFrames / AutoMeasureSec;
            Options.AutoQuality = rate >= AutoHighFps ? "high" : "low";
            Debug.Log("Auto quality: " + rate.ToString("0.#", CultureInfo.InvariantCulture) + " frames a second, so " + Options.AutoQuality);
            autoSec = 0;
            autoFrames = 0;
            HauntedQuality.Apply(Options.QualityLevel);
        }

        /// <summary>The FPS counter (Options): frames a second, draw calls and triangles, twice a second.</summary>
        void CountFrames(double dt)
        {
            if (menus == null)
            {
                // A test that went straight into a room has no menus: the counter needs their panel.
                if (!(Options.ShowFps || fpsTest)) return;
                menus = new Menus(config) { Visible = false };
            }
            if ((Options.ShowFps || fpsTest) != fpsShown)
            {
                fpsShown = Options.ShowFps || fpsTest;
                fpsSec = 0;
                fpsFrames = 0;
                if (fpsShown && !drawCalls.Valid)
                {
                    drawCalls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
                    triangles = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
                }
                menus.Fps = fpsShown ? "" : null;
            }
            if (!fpsShown) return;
            fpsSec += dt;
            fpsFrames++;
            if (fpsSec < FpsCounterSec) return;
            string text = Math.Round(fpsFrames / fpsSec) + " FPS";
            if (drawCalls.Valid) text += " · " + drawCalls.LastValue + " draws";
            if (triangles.Valid) text += " · " + Math.Round(triangles.LastValue / 1000.0) + "k triangles";
            menus.Fps = text;
            fpsSec = 0;
            fpsFrames = 0;
        }

        /// <summary>The Options screen changed something (or you just arrived): the night takes it up.</summary>
        void ApplyOptions()
        {
            if (!qualityForced && HauntedQuality.Current != Options.QualityLevel) HauntedQuality.Apply(Options.QualityLevel);
            // Choosing Auto again starts its count afresh (game.ts setQuality).
            if (Options.Quality != "auto") { autoSec = 0; autoFrames = 0; }
            if (me == null) return;
            me.Sensitivity = Options.Sensitivity;
            me.HorizontalFovDeg = Options.Fov;
        }

        /// <summary>The ghost, hunts, sounds from the house and the powers' effects (step C4).</summary>
        void ListenForGhost()
        {
            me.BagMove = MoveBagPointer;
            night.LookYaw = () => me.Yaw;
            others.Clear = (x, z, toX, toZ) => hotel.Collision.LineOfSight(x, z, toX, toZ, Json.Num(Json.Obj(config, "movement"), "eyeHeightM"));
            night.Clear = (x, z) => hotel.Collision.LineOfSight(me.State.X, me.State.Z, x, z, Json.Num(Json.Obj(config, "movement"), "eyeHeightM"));
            me.WheelMove = (dx, dy) => wheelMouse += new Vector2((float)dx, (float)dy);
            others.Items = items;
            others.MyHands = () => me.Camera.transform.position - Vector3.up * (float)Json.Num(Json.Obj(config, "movement"), "eyeHeightM") + Coords.Facing(me.Yaw) * Vector3.forward * MyHandsM;
            var slots = map.RelicDoor != null ? map.Doors.Find(d => d.Id == map.RelicDoor) : null;
            if (slots != null) others.RelicSlot = Coords.Place(world, slots.At.X, slots.At.Z) + Vector3.up * SlotHighM;
            night.HandMoved += m =>
            {
                others.HandMoved(m, room.SessionId);
                if (m.By == room.SessionId || m.To == room.SessionId)
                    held.Reach(m.By == room.SessionId ? m.Move == "take" : true, m.Kind, Coords.Place(world, m.X, m.Z) + Vector3.up * (float)(m.Move == "give" ? GiveHighM : m.HeightM));
            };
            night.GhostMoved += m => haunting.Push(m, Time.realtimeSinceStartupAsDouble);
            night.Hunted += phase =>
            {
                haunting.Hunt(phase, Time.realtimeSinceStartupAsDouble);
                if (phase == "start") { me.Shake(HuntShakeSec, HuntShakeRad); others.StartleAll(HuntStart); }
            };
            night.EyesGlow += id => others.GlowEyes(id, Time.realtimeSinceStartupAsDouble + Json.Num(Json.Obj(Json.Obj(config, "powers"), "summon"), "eyeGlowSec"));
            night.SoundAt += (kind, x, z) =>
            {
                var at = Coords.Place(world, x, z);
                // audio.ts: where each is heard from, and how far it carries.
                double t = Time.realtimeSinceStartupAsDouble;
                if (kind == "bellRing") { TaskSounds.PlayAt("bell", at, 4, 1); bellCueAt = at; bellCueUntil = t + BellCueSec; }
                else if (kind == "doorSlam") { others.Startle(at, SlamStartM, 1, false); TaskSounds.PlayAt("slam", at, 6, 1); slamCueAt = at; slamCueUntil = t + SlamCueSec; }
                else if (kind == "powerWhisper") TaskSounds.PlayAt("whisper", at, 1, 1.5f);
                else TaskSounds.PlayAt("thud", at);
                Debug.Log("Heard " + kind + " at " + x.ToString("0.0", CultureInfo.InvariantCulture) + ", " + z.ToString("0.0", CultureInfo.InvariantCulture));
            };
        }

        /// <summary>Every relic slot on the basement door is filled (a crumbled relic was placed first).</summary>
        static bool BasementOpen(GameState s)
        {
            if (s.relics.Count == 0) return false;
            foreach (var kv in s.relics) if (kv.Value.status != "placed" && kv.Value.status != "crumbled") return false;
            return true;
        }

        void OpenWheel()
        {
            var mine = night.Me;
            if (night.Role != "possessed" || mine == null || mine.health != "alive" || night.End != null || !string.IsNullOrEmpty(room.State.meeting)) return;
            wheelOpen = true;
            wheelMouse = Vector2.zero;
            me.WheelOpen = true;
        }

        void CloseWheel(bool use)
        {
            if (!wheelOpen) return;
            string picked = use ? PowerHud.Pick(wheelMouse) : null;
            wheelOpen = false;
            me.WheelOpen = false;
            wheelTestKind = null;
            if (picked != null) UsePower(picked);
        }

        /// <summary>Slam Door takes the door you look at, Summon the player you look at. The server checks the rest.</summary>
        void UsePower(string kind)
        {
            var powers = Json.Obj(config, "powers");
            string target = kind == "slamDoor" ? AimedDoor(Json.Num(Json.Obj(powers, "slamDoor"), "rangeM"))
                : kind == "summon" ? AimedPlayer(Json.Num(Json.Obj(powers, "summon"), "targetRangeM")) : null;
            var body = new Dictionary<string, object> { { "kind", kind } };
            if (target != null) body["target"] = target;
            room.Send("power", body);
            Debug.Log("Power " + kind + (target != null ? " at " + target : ""));
        }

        // game.ts: how far off the crosshair a door or a player may be.
        const double AimDoorRad = 35 * Math.PI / 180, AimPlayerRad = 20 * Math.PI / 180;

        /// <summary>How far off the crosshair a point is, in radians (facing yaw looks along -sin, -cos), and how far away.</summary>
        double Aim(double x, double z, out double dist)
        {
            double dx = x - me.State.X, dz = z - me.State.Z;
            dist = Math.Sqrt(dx * dx + dz * dz);
            double a = Math.Atan2(-dx, -dz) - me.Yaw;
            return Math.Abs(Math.Atan2(Math.Sin(a), Math.Cos(a)));
        }

        string AimedDoor(double range)
        {
            string best = null;
            double bestOff = double.MaxValue;
            foreach (var door in map.Doors)
            {
                if (door.Id == map.RelicDoor) continue;
                double dist, off = Aim(door.At.X, door.At.Z, out dist);
                if (dist <= range && off <= AimDoorRad && off < bestOff) { best = door.Id; bestOff = off; }
            }
            return best;
        }

        string AimedPlayer(double range)
        {
            string best = null;
            double bestOff = double.MaxValue;
            foreach (var kv in room.State.players)
            {
                var p = kv.Value;
                if (kv.Key == room.SessionId || p.health != "alive" || !string.IsNullOrEmpty(p.hidingSpot)) continue;
                double dist, off = Aim(p.x, p.z, out dist);
                if (dist <= range && off <= AimPlayerRad && off < bestOff) { best = kv.Key; bestOff = off; }
            }
            return best;
        }

        /// <summary>Hands-on work's messages (client/src/game.ts): open, found, closed, and noisy tasks of others.</summary>
        void ListenForTasks()
        {
            stations.SetSeed(room.RoomId);
            me.HandMove = (dx, dy) => hands.Move(dx, dy);
            night.TaskOpened += (id, kind, trial) =>
            {
                openStation = id;
                taskState = "open";
                StartHands(id, kind, trial);
            };
            night.SearchFound += id =>
            {
                if (id != openStation || !hands.Active) return;
                hands.Found();
                taskState = "open";
                night.ShowBanner("Something is down there. Keep digging.", 3);
            };
            night.TaskClosed += (id, reason) =>
            {
                // Places to search use the same flow as tasks.
                bool relic = map.RelicSpots.Any(s => s.Id == id || (s.Places != null && s.Places.Any(p => p.Id == id)));
                var def = map.TaskById(id);
                string what = relic ? "Search" : "Task";
                if (hands.Active) StopHands();
                if (reason == "empty") night.ShowBanner("Nothing here.", 2);
                else if (reason == "done") night.ShowBanner(relic ? "You found a relic. Take it to the basement door." : "Done: " + (def != null ? def.Name : "Task"), 3);
                else if (taskState == "open") night.ShowBanner(what + " cancelled. Start it again with E.", 3);
                else if (taskState == "finished") night.ShowBanner(what + " not accepted. Try it again.", 3);
                taskState = "none";
            };
            night.TaskNoise += (x, z, kind) => others.StartleAt(x, z, NoiseStartM, NoiseStart);
            night.TaskNoise += (x, z, kind) =>
            {
                string sound = TaskSounds.NoiseOf(kind);
                // The new piano's wrong key sounds as a piano does, to them as to the one who pressed it.
                if (kind == "piano")
                    foreach (var d in map.Tasks)
                        if (stations.Hands(d.Id) is PianoModel p && p.Board != null && Math.Abs(d.At.X - x) + Math.Abs(d.At.Z - z) < 2) sound = "sourPiano";
                TaskSounds.PlayAt(sound, Coords.Place(world, x, z));
            };
        }

        /// <summary>Starts hands-on work on a station or a place to search (GDD 26.5).</summary>
        void StartHands(string id, string kind, bool trial)
        {
            var model = stations.Hands(id);
            if (model == null || model.Kind != kind)
            {
                // No parts to work on: give it up rather than leave you stuck.
                Debug.LogWarning("No hands-on parts for " + id + " (" + kind + ")");
                LeaveTask();
                return;
            }
            double cooldown = Json.Num(Json.Obj(config, "tasks"), "noiseCooldownSec");
            var task = HandsTask.Create(model, new HandsEvents
            {
                Play = (sound, pitch) => TaskSounds.Play(sound, pitch),
                Brought = night.Brought,
                Need = night.Need,
                Noise = () =>
                {
                    double t = Time.realtimeSinceStartupAsDouble;
                    if (t - handsNoiseAt < cooldown) return;
                    handsNoiseAt = t;
                    room.Send("taskNoise");
                },
                Held = held,
                Eye = me.Camera,
                Character = () => night.Me != null ? Cast(night.Me.name, night.Me.character) : null,
                FloorY = () => Coords.Place(world, me.State.X, me.State.Z).y,
                Beam = () => beamNow,
                Lean = at => me.LeanTo = at,
                Face = me.Face,
                Shake = me.Shake,
                Viewfinder = up => hud.TaskViewfinder = up,
                ClearFromMe = (off, h) => hotel.Collision.LineOfSight(me.State.X, me.State.Z, me.State.X + off.x, me.State.Z - off.z, h),
                Flash = () => hud.TaskFlashAt = Time.realtimeSinceStartupAsDouble,
                AlwaysScare = tryTask != null,
                MayScare = () => night.End == null && string.IsNullOrEmpty(room.State.meeting) && !haunting.Hunting && !haunting.Warned(Time.realtimeSinceStartupAsDouble),
                TakeScare = () => tryTask != null ? Scares.On : scares.Take(Time.realtimeSinceStartupAsDouble),
            }, trial);
            stations.SetBusy(id);
            hands.Start(task, me.Yaw, me.Pitch);
            me.Working = true;
            // The how-to stays up the whole time you work: playtests showed a once-only hint is easily missed.
            ShowWorkHint();
            Debug.Log("Working on " + id + " (" + kind + ")");
        }

        void StopHands()
        {
            hands.Stop();
            stations.SetBusy(null);
            me.Working = false;
            me.HandDown = false;
            hud.WorkHint = null;
        }

        /// <summary>You stopped working: tell the server.</summary>
        void LeaveTask()
        {
            taskState = "left";
            var task = hands.Task;
            StopHands();
            // Friends see it as you leave it.
            if (task != null && task.Shown != null) room.Send("taskLook", task.Shown);
            room.Send("taskCancel");
        }

        string workHint;
        void ShowWorkHint()
        {
            workHint = hands.Hint;
            hud.WorkHint = workHint + "  (E or a step to stop)";
        }

        /// <summary>How near and how much friends start at things, where your hands are, how high the relic door's slots (looks only).</summary>
        const float SlamStartM = 9, FlashStartM = 6, NoiseStartM = 2.2f, NoiseStart = 0.6f, HuntStart = 0.8f, MyHandsM = 0.35f, GiveHighM = 1.1f, SlotHighM = 1.3f;
        double lookSentAt;
        int beatsSent;
        /// <summary>How friends' tasks look here, smoothed between the server's words (GDD 26.18).</summary>
        readonly Dictionary<string, Night.TaskLook> looksShown = new Dictionary<string, Night.TaskLook>();

        /// <summary>Friends' lighters burn and their papers char as they work; half done, a paper stays so.</summary>
        void ShowTaskLooks(float dt)
        {
            var work = new Dictionary<string, RemotePlayers.Work>();
            var near = new HashSet<string>();
            foreach (var l in night.TaskLooks)
            {
                if (l.By == room.SessionId || (hands.Active && l.StationId == openStation)) continue;
                if (stations.Hands(l.StationId) is MirrorModel mirror) { ShowMirrorLook(l, mirror, near, work); continue; }
                if (stations.Hands(l.StationId) is PianoModel piano) { ShowPianoLook(l, piano, near, work); continue; }
                if (stations.Hands(l.StationId) is ClockModel clockModel) { ShowClockLook(l, clockModel, near, work); continue; }
                if (stations.Hands(l.StationId) is SwitchboardModel switchboard) { if (l.Plugs >= 0) ShowPlugLook(l, switchboard, near, work, dt); continue; }
                if (stations.Hands(l.StationId) is TrunkModel trunkModel) { if (l.Chore != null && l.Chore.ContainsKey("nails")) ShowTrunkLook(l, trunkModel, near, work, dt); continue; }
                if (stations.Hands(l.StationId) is RosesModel rosesModel) { if (l.Chore != null && l.Chore.ContainsKey("pump")) ShowRosesLook(l, rosesModel, near, work, dt); continue; }
                if (stations.Hands(l.StationId) is BoilerModel boilerModel) { if (l.Chore != null && l.Chore.ContainsKey("hatch")) ShowFurnaceLook(l, boilerModel, near, work, dt); continue; }
                if (stations.Hands(l.StationId) is FusesModel fusesModel) { if (l.Chore != null && l.Chore.ContainsKey("mains")) ShowFuseLook(l, fusesModel, near, work, dt); continue; }
                if (stations.Hands(l.StationId) is SafeModel safeModel) { if (l.Chore != null && l.Chore.ContainsKey("dial")) ShowSafeLook(l, safeModel, near, work, dt); continue; }
                if (stations.Hands(l.StationId) is GuestModel) { if (l.Chore != null && l.Chore.ContainsKey("lens")) ShowGuestLook(l, work); continue; }
                var model = stations.Hands(l.StationId) as LetterModel;
                if (model == null) continue;
                // What you did yourself you know best.
                if (l.By == "" && model.Kept != null) continue;
                near.Add(l.StationId);
                if (l.By != "") work[l.By] = new RemotePlayers.Work { At = model.Bottom, Lit = l.Lit, Open = l.Open, Caught = l.Heat >= 1, Strikes = l.Strikes };
                Night.TaskLook s;
                if (!looksShown.TryGetValue(l.StationId, out s)) looksShown[l.StationId] = s = new Night.TaskLook { Heat = l.Heat, Burned = l.Burned, Sway = l.Sway };
                float k = Mathf.Min(1, dt * 10);
                s.Heat += (l.Heat - s.Heat) * k;
                s.Burned = l.By == "" ? l.Burned : s.Burned + (l.Burned - s.Burned) * k;
                s.Sway += (l.Sway - s.Sway) * k;
                model.Fancy().Rest(l.Heat, l.Burned);
                model.Fancy().Set(s.Sway, s.Heat, l.Burned >= 1 ? 1 : s.Burned, l.By != "" && l.Heat >= 1);
            }
            PianosRest(dt);
            FurnacesBurn(dt, near);
            others.ShowWork(work);
            if (looksShown.Count == near.Count) return;
            foreach (var id in looksShown.Keys.Where(k => !near.Contains(k)).ToList())
            {
                looksShown.Remove(id);
                var model = stations.Hands(id) as LetterModel;
                if (model != null && model.Kept == null && id != openStation) model.Fancy().Rest(0, 0);
                if (stations.Hands(id) is MirrorModel mirror && mirror.Kept == null && id != openStation) mirror.Mist();
                // A friend's clock with no look left: done (it swings) or forgotten; as you left it, if you did.
                if (stations.Hands(id) is ClockModel clockModel && id != openStation)
                {
                    if (clockModel.Winding != null && clockModel.Kept == null) { clockModel.Winding.SetDoor(0); clockModel.Winding.SetKey(false, 0, 0); }
                    clockModel.ShowTime();
                }
                // A friend's switchboard with no look left: as it stands (what is home stays home).
                if (stations.Hands(id) is SwitchboardModel switchboard && switchboard.Board != null && id != openStation)
                {
                    plugsShown.Remove(id);
                    switchboard.Board.Rest(switchboard.Kept);
                }
                // A friend's trunk with no look left: as it stands (what is nailed stays nailed).
                if (stations.Hands(id) is TrunkModel trunkModel && trunkModel.Board != null && id != openStation)
                {
                    choresShown.Remove(id);
                    trunkModel.Board.Rest(trunkModel.Kept);
                }
                // A friend's roses with no look left: the bucket back in their bag, the soil as wet as they left it.
                if (stations.Hands(id) is RosesModel rosesModel && rosesModel.Board != null && id != openStation)
                {
                    choresShown.Remove(id);
                    rosesModel.Board.Rest(rosesModel.Kept);
                }
                // A friend's furnace with no look left: as you left it, if you did, else as it starts.
                if (stations.Hands(id) is BoilerModel boilerModel && boilerModel.Board != null && id != openStation)
                {
                    choresShown.Remove(id);
                    boilerModel.Board.Rest(boilerModel.Kept);
                }
                // A friend's power panel with no look left: as you left it, if you did, else as the night began.
                if (stations.Hands(id) is FusesModel fusesModel && fusesModel.Board != null && id != openStation && !fusesModel.Done)
                {
                    choresShown.Remove(id);
                    fusesModel.Board.Rest(fusesModel.Kept, fusesModel.Blown);
                }
                // A friend's safe with no look left: as you left it, if you did, else shut as the night began.
                if (stations.Hands(id) is SafeModel safeModel && safeModel.Safe != null && id != openStation && !safeModel.Done)
                {
                    choresShown.Remove(id);
                    var kept = safeModel.Kept;
                    safeModel.Safe.Set(kept != null ? kept.Angle : 0, 0, kept != null && kept.Now != SafeLogic.Step.Dial ? 1 : 0, kept != null ? kept.Door : 0, true);
                }
            }
            stations.Refresh();
        }

        /// <summary>A friend's palm wipes the fog off as they work; half wiped, the glass stays so.</summary>
        void ShowMirrorLook(Night.TaskLook l, MirrorModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work)
        {
            if (l.By != "") work[l.By] = new RemotePlayers.Work { At = model.Glass.transform, Wipe = true, Pressed = l.Wiping, U = (float)(l.U * HandsConfig.N("wipe", "reachXM")), V = (float)(l.V * HandsConfig.N("wipe", "reachYM")), Starts = l.Starts };
            // What you did yourself you know best.
            else if (model.Kept != null) return;
            near.Add(l.StationId);
            bool first = !looksShown.TryGetValue(l.StationId, out var s);
            if (first) looksShown[l.StationId] = s = new Night.TaskLook();
            if (s.Fog == l.Fog) return;
            s.Fog = l.Fog;
            model.Fancy().Follow(l.Fog, first);
        }

        /// <summary>How long a friend's finger or the piano itself holds a key down here, and how near the piano its notes are at their loudest.</summary>
        const double FriendHoldSec = 0.14;
        const float PianoRefM = 2.5f, PianoNoteUpM = 0.2f;
        readonly Dictionary<string, KeyValuePair<double, int>[]> pianoKeys = new Dictionary<string, KeyValuePair<double, int>[]>();

        /// <summary>A friend plays: their hand over the keys, each key as it goes down, and every note from the piano.</summary>
        void ShowPianoLook(Night.TaskLook l, PianoModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work)
        {
            near.Add(l.StationId);
            if (l.By == "") { looksShown.Remove(l.StationId); near.Remove(l.StationId); return; }
            var board = model.Fancy();
            work[l.By] = new RemotePlayers.Work { At = board.Root, Play = true, Board = board, Key = l.Key, Presses = l.Presses, Wrongs = l.Wrongs };
            if (!looksShown.TryGetValue(l.StationId, out var s)) looksShown[l.StationId] = s = new Night.TaskLook { Presses = l.Presses, Wrongs = l.Wrongs, Notes = l.Notes };
            double t = Time.realtimeSinceStartupAsDouble;
            if (!pianoKeys.TryGetValue(l.StationId, out var down)) pianoKeys[l.StationId] = down = new KeyValuePair<double, int>[2];
            var at = board.Spot(l.Key) + Vector3.up * PianoNoteUpM;
            string kind = "piano" + Mathf.Clamp(l.Round, 0, 3);
            if (l.Presses > s.Presses)
            {
                int k = Mathf.Clamp(Mathf.RoundToInt((float)l.Key), 0, board.Count - 1);
                down[0] = new KeyValuePair<double, int>(t + FriendHoldSec, k);
                bool sour = l.Wrongs > s.Wrongs;
                // A wrong key is heard by everyone near already: it is a noise (Night.TaskNoise).
                if (sour) board.Shiver();
                else TaskSounds.PlayNoteAt(kind, k, at, PianoRefM);
            }
            if (l.Notes > s.Notes)
            {
                down[1] = new KeyValuePair<double, int>(t + HandsConfig.N("piano", "noteShowSec"), l.Note);
                TaskSounds.PlayNoteAt(kind, l.Note, at, PianoRefM);
            }
            s.Presses = l.Presses;
            s.Wrongs = l.Wrongs;
            s.Notes = l.Notes;
        }

        /// <summary>A friend at the clock: its door, the key in it and the hands as they have them, heard at the clock.</summary>
        void ShowClockLook(Night.TaskLook l, ClockModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work)
        {
            // What you did yourself you know best.
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var clock = model.Fancy();
            if (l.By != "") work[l.By] = new RemotePlayers.Work { At = model.Root.transform, Wind = clock, Door = (float)l.Door, Fitted = l.Fitted, Grip = l.Grip, Turn = (float)l.Turn, Setting = l.Setting, Minutes = l.Minutes };
            bool first = !looksShown.TryGetValue(l.StationId, out var s);
            if (first) looksShown[l.StationId] = s = new Night.TaskLook { Door = l.Door, Fitted = l.Fitted, Turn = l.Turn, Wound = l.Wound };
            var at = clock.Root.TransformPoint(Shapes.P(0, WindingClock.PivotY, WindingClock.DialZ));
            if (!first)
            {
                // The door creaks as it starts to move and shuts with a knock; the key goes in, and clicks as it is wound.
                if (l.Door != s.Door && (s.Door <= 0 || s.Door >= 1)) TaskSounds.PlayAt("clockDoor", at, ClockHeardM, 0);
                if (l.Door <= 0 && s.Door > 0) TaskSounds.PlayAt("clockShut", at, ClockHeardM, 0);
                if (l.Fitted && !s.Fitted) TaskSounds.PlayAt("keyIn", at, ClockHeardM, 0);
                if (l.Wound > s.Wound && Math.Floor(l.Wound * WindClockLogic.Full / 30) != Math.Floor(s.Wound * WindClockLogic.Full / 30)) TaskSounds.PlayAt("ratchet", at, ClockHeardM, 0);
                if (l.Wound >= 1 && s.Wound < 1) TaskSounds.PlayAt("wound", at, ClockHeardM, 0);
            }
            s.Door = l.Door;
            s.Fitted = l.Fitted;
            s.Wound = l.Wound;
            // Between looks (lookHz) the door, the key and the hands go on smoothly, the short way round.
            if (first || !clockShown.TryGetValue(l.StationId, out var shown)) shown = new Vector3((float)l.Door, (float)l.Turn, (float)l.Minutes);
            float k = Mathf.Min(1, Time.deltaTime * ClockFollowPerSec);
            shown.x += ((float)l.Door - shown.x) * k;
            shown.y += Mathf.DeltaAngle(shown.y, (float)l.Turn) * k;
            float gap = Mathf.Repeat((float)l.Minutes - shown.z + 360, 720) - 360;
            shown.z = Mathf.Repeat(shown.z + gap * k, 720);
            clockShown[l.StationId] = shown;
            clock.SetDoor(shown.x);
            clock.SetKey(l.Fitted, l.Fitted ? 1 : 0, shown.y);
            model.SetHands(shown.z % 60 * 6, shown.z / 720 * 360);
        }
        const float ClockHeardM = 2.5f, ClockFollowPerSec = 12;

        /// <summary>A friend's switchboard here between the server's words: where their plug is, and each plug's fall back into the desk.</summary>
        class PlugShown { public double U, V, Lift, Push, Pull; public double[] Back; }
        /// <summary>Where a friend's held plug should be (their hand is sent there), and how far their drawn hand may be from
        /// it for the plug to be drawn in the hand instead (beyond, a body that is not reaching yet).</summary>
        Vector3 heldGoal;
        Quaternion heldGoalTurn;
        const float PlugInHandM = 0.25f;
        readonly Dictionary<string, PlugShown> plugsShown = new Dictionary<string, PlugShown>();

        /// <summary>A friend at the switchboard: their notes in the clip, the plug in their hand on its cord, each cable home
        /// with its lamp, the sparks and the calls, heard at the board; their left hand on the plug or the notes.</summary>
        void ShowPlugLook(Night.TaskLook l, SwitchboardModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work, float dt)
        {
            // What you did yourself you know best.
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var board = model.Fancy();
            int cables = (int)PlugBoardLogic.N("cables");
            var want = model.Lines ?? PlugBoardLogic.Lines("", l.StationId, cables, (int)PlugBoardLogic.N("jacks"));
            bool first = !looksShown.TryGetValue(l.StationId, out var s);
            if (first) looksShown[l.StationId] = s = new Night.TaskLook { Plugs = l.Plugs, Held = l.Held, Jack = l.Jack, Sparks = l.Sparks, Pulling = l.Pulling, Calls = l.Calls, Paper = l.Paper };
            if (!plugsShown.TryGetValue(l.StationId, out var p)) plugsShown[l.StationId] = p = new PlugShown { U = l.U, V = l.V, Lift = l.Lift, Push = l.Push, Pull = l.Pull, Back = new double[cables] };
            var at = board.Middle;
            double dropSec = PlugBoardLogic.N("dropSec");
            for (int i = 0; i < p.Back.Length; i++) p.Back[i] = Math.Max(0, p.Back[i] - dt);
            if (!first)
            {
                // Each change heard at the board: the notes clipped, a plug taken up, touched to its jack, pushed home or let
                // fall, a spark, the calls ringing, a cord pulled out at the end.
                if (l.Paper >= 2 && s.Paper < 2 && l.Paper < 3) TaskSounds.PlayAt("notesClip", at, ClockHeardM, 0);
                if (l.Held != s.Held)
                {
                    if (s.Held >= 0 && s.Held < cables && (l.Plugs & 1 << s.Held) == 0) { p.Back[s.Held] = dropSec; TaskSounds.PlayAt("plugDrop", at, ClockHeardM, 0); }
                    if (l.Held >= 0) { TaskSounds.PlayAt("plugLift", at, ClockHeardM, 0); p.U = l.U; p.V = l.V; p.Lift = l.Lift; p.Push = l.Push; }
                }
                if (l.Jack >= 0 && s.Jack < 0) TaskSounds.PlayAt("plugTouch", at, ClockHeardM, 0);
                for (int i = 0; i < cables; i++)
                {
                    bool now = (l.Plugs & 1 << i) != 0, was = (s.Plugs & 1 << i) != 0;
                    if (now && !was) TaskSounds.PlayAt("plugIn", at, ClockHeardM, 0);
                    if (!now && was) { p.Back[i] = dropSec; TaskSounds.PlayAt("plugOut", at, ClockHeardM, 0); }
                }
                if (l.Sparks > s.Sparks && l.Spark >= 0) { board.Spark(l.Spark, Options.Photosensitive); TaskSounds.PlayAt("plugSpark", at, ClockHeardM, 0); }
                if (l.Calls && !s.Calls) TaskSounds.PlayAt("switchRing", at, ClockHeardM, 0);
            }
            s.Plugs = l.Plugs; s.Held = l.Held; s.Jack = l.Jack; s.Sparks = l.Sparks; s.Pulling = l.Pulling; s.Calls = l.Calls; s.Paper = l.Paper;
            // Between looks (lookHz) the plug goes on smoothly.
            double k = Math.Min(1, dt * ClockFollowPerSec);
            p.U += (l.U - p.U) * k;
            p.V += (l.V - p.V) * k;
            p.Lift += (l.Lift - p.Lift) * k;
            p.Push += (l.Push - p.Push) * k;
            p.Pull = l.Pulling >= 0 ? p.Pull + (l.Pull - p.Pull) * k : 0;
            var home = new bool[cables];
            for (int i = 0; i < cables; i++) home[i] = (l.Plugs & 1 << i) != 0;
            for (int i = 0; i < cables; i++)
            {
                Vector3? tip = null;
                var turn = Quaternion.identity;
                if (i == l.Held)
                {
                    board.Carried(i, new FacePoint(p.U, p.V), (float)p.Lift, l.Jack, (float)p.Push, out var t, out turn);
                    tip = t;
                    // Their hand goes where the plug should be; the plug is drawn where their hand is (a frame ago), so it
                    // is never left in the air while the arm catches up.
                    heldGoal = board.GripAt(t, turn);
                    heldGoalTurn = board.World(turn);
                    if (l.By != "" && others.HeldThing(l.By, out var handAt, out var handTurn) && Vector3.Distance(handAt, heldGoal) < PlugInHandM)
                    {
                        turn = Quaternion.Inverse(board.Root.rotation) * handTurn;
                        tip = board.Root.InverseTransformPoint(handAt) - turn * (Vector3.back * PlugBoard.HandleM);
                    }
                }
                float pulled = i == l.Pulling ? Mathf.Clamp01(((float)p.Pull - 0.35f) / 0.65f) : 0;
                board.Pose(i, home[i], want[i], p.Back[i], tip, turn, pulled, dt);
            }
            // The lamps go dark when the calls are done; the notes are in their clip from when they are pressed in until they come out.
            bool clearing = l.Pulling >= 0 || l.Paper >= 3;
            float bright = l.Calls ? 0.5f + 0.5f * Mathf.Sin(Time.time * 14) : 0;
            board.Lamps(clearing ? new bool[8] : board.Lit(home, want), bright);
            board.Tick(dt);
            bool notesUp = l.Paper >= 0.5 && l.Paper < 3.5;
            board.SetNotes(notesUp, board.NotesPinch, board.BoardTurn);
            // The board's light is on while someone works it.
            board.SetLamp(l.By != "");
            if (l.By == "") return;
            // Their left hand: on the notes as they clip them or take them back, on the plug they hold or pull out.
            bool onNotes = l.Paper >= 0.5 && l.Paper < 1.5 || l.Paper >= 3 && l.Paper < 3.5;
            int onPlug = l.Held >= 0 ? l.Held : l.Pulling >= 0 && l.Pull < 1 ? l.Pulling : -1;
            var job = new RemotePlayers.Work { At = board.Root, Plugs = board };
            if (onPlug >= 0 && onPlug < cables) { job.Hand = true; job.HandAt = onPlug == l.Held ? heldGoal : board.Grip(onPlug); job.HandTurn = onPlug == l.Held ? heldGoalTurn : board.PlugTurn(onPlug); job.HandGrip = BodyPose.Plug; }
            else if (onNotes) { job.Hand = true; job.HandAt = board.NotesPinch; job.HandTurn = board.BoardTurn; job.HandGrip = BodyPose.Notes; }
            work[l.By] = job;
        }
        /// <summary>A chore's look as last drawn: its numbers, smoothed between the server's words, and a blow under way.</summary>
        class ChoreShown { public Dictionary<string, double> Was, Smooth = new Dictionary<string, double>(); public double Blow = -1, BlowRaise; }
        readonly Dictionary<string, ChoreShown> choresShown = new Dictionary<string, ChoreShown>();
        /// <summary>Where a friend kneels at the trunk (the station's axes, three's): a little right of the middle, this far out from the lid's front.</summary>
        const float TrunkStandRightM = 0.07f, TrunkStandOutM = 0.55f, TrunkLeanDeg = 14;

        static double Num(Dictionary<string, double> d, string key, double or = 0) { return d != null && d.TryGetValue(key, out var v) ? v : or; }

        /// <summary>A friend at the trunk (T13): the nails set and driven, bent and pulled, the lid heaving, the hammer in their
        /// fist raised and brought down, the nail in their fingers; the sounds of it, where it is.</summary>
        void ShowTrunkLook(Night.TaskLook l, TrunkModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work, float dt)
        {
            // What you did yourself you know best.
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var trunk = model.Fancy();
            var c = l.Chore;
            int count = trunk.Count;
            bool first = !choresShown.TryGetValue(l.StationId, out var s);
            if (first) choresShown[l.StationId] = s = new ChoreShown { Was = new Dictionary<string, double>(c) };
            looksShown[l.StationId] = l;
            var at = trunk.Middle;
            Func<string, bool> rose = key => Num(c, key) > Num(s.Was, key);
            if (!first)
            {
                if (Num(c, "paper") > 0 && Num(s.Was, "paper") <= 0) TaskSounds.PlayAt("nailsRustle", at, ClockHeardM, 0);
                for (int i = 0; i < count; i++)
                {
                    int bit = 1 << i;
                    bool set = ((int)Num(c, "nails") & bit) != 0, wasSet = ((int)Num(s.Was, "nails") & bit) != 0;
                    bool bentNow = ((int)Num(c, "bent") & bit) != 0, wasBent = ((int)Num(s.Was, "bent") & bit) != 0;
                    if (set && !wasSet) TaskSounds.PlayAt("nailSet", at, ClockHeardM, 0);
                    if (!bentNow && wasBent) TaskSounds.PlayAt("nailPull", at, ClockHeardM, 0);
                    double d = Num(c, "d" + i), dWas = Num(s.Was, "d" + i);
                    if (d > dWas + 1e-6) TaskSounds.PlayAt(d >= 1 ? "nailHome" : "hammerBlow", at, ClockHeardM, 0);
                }
                if (rose("warn")) TaskSounds.PlayAt("trunkScratch", at, ClockHeardM, 0);
                if (rose("bursts")) TaskSounds.PlayAt("trunkBurst", at, ClockHeardM, 0);
                else if (rose("heaves")) TaskSounds.PlayAt("trunkHeave", at, ClockHeardM, 0);
                if (rose("bends")) TaskSounds.PlayAt("nailBend", at, ClockHeardM, 0);
                if (rose("blows")) { s.Blow = 0; s.BlowRaise = Math.Max(Num(s.Smooth, "raise", Num(c, "raise")), NailTrunkLogic.N("raiseMin")); TaskSounds.PlayAt("hammerSwing", at, ClockHeardM, 0); }
                if ((int)Num(c, "step") == (int)NailTrunkLogic.Step.Quiet && (int)Num(s.Was, "step") != (int)NailTrunkLogic.Step.Quiet) TaskSounds.PlayAt("trunkThump", at, ClockHeardM, 0);
            }
            s.Was = new Dictionary<string, double>(c);
            // Between looks (lookHz) the hammer, the lid and the hands go on smoothly.
            double k = Math.Min(1, dt * ClockFollowPerSec);
            foreach (var key in new[] { "raise", "press", "lid", "setting", "pulling", "bag" })
            {
                double to = Num(c, key), now = Num(s.Smooth, key, to);
                s.Smooth[key] = key == "setting" && to < now - 0.5 || key == "bag" && to < now - 0.5 ? to : now + (to - now) * k;
            }
            if (s.Blow >= 0) { s.Blow += dt / NailTrunkLogic.N("blowSec"); if (s.Blow >= 1) s.Blow = -1; }
            var set3 = new bool[count];
            var bent3 = new bool[count];
            var driven = new double[count];
            for (int i = 0; i < count; i++) { set3[i] = ((int)Num(c, "nails") & 1 << i) != 0; bent3[i] = ((int)Num(c, "bent") & 1 << i) != 0; driven[i] = Num(c, "d" + i); }
            int pullAt = (int)Num(c, "pullAt", -1), setAt = (int)Num(c, "setAt", -1);
            var step = (NailTrunkLogic.Step)(int)Num(c, "step");
            trunk.Nails(set3, driven, bent3, pullAt, Num(s.Smooth, "pulling"), Num(c, "paper") > 0);
            trunk.Lid(Num(s.Smooth, "lid"));
            int current = Array.FindIndex(driven, d => d < 1);
            bool hammer = Num(c, "hammer") > 0 && l.By != "";
            var job = l.By != "" ? new RemotePlayers.Work
            {
                At = trunk.Root, Chore = true, Kneel = true, Facing = trunk.Root.forward,
                StandAt = trunk.Root.TransformPoint(Shapes.P(TrunkStandRightM, 0, NailTrunk.HingeZ + NailTrunk.LidDeep + TrunkStandOutM)),
                LeanDeg = (float)Num(s.Smooth, "press") * TrunkLeanDeg,
            } : null;
            Vector3 goal = Vector3.zero;
            Quaternion goalTurn = Quaternion.identity;
            bool hand = false;
            if (hammer && (step == NailTrunkLogic.Step.Nail || step == NailTrunkLogic.Step.Quiet) && current >= 0 || hammer && step == NailTrunkLogic.Step.Quiet)
            {
                int on = current >= 0 ? current : count - 1;
                trunk.Swing(on, current >= 0 ? driven[on] : 1, s.Blow >= 0 ? s.BlowRaise : Math.Max(Num(s.Smooth, "raise"), 0.1), s.Blow, out goal, out goalTurn);
                hand = true;
            }
            else if (hammer && step == NailTrunkLogic.Step.Pull && pullAt >= 0) { trunk.Claw(pullAt, Num(s.Smooth, "pulling"), out goal, out goalTurn); hand = true; }
            if (hand)
            {
                // Their hand goes where the hammer should be; the hammer is drawn where their hand is, so it never hangs in the air.
                var drawAt = goal;
                var drawTurn = goalTurn;
                if (others.HeldThing(l.By, out var handAt, out var handTurn) && Vector3.Distance(handAt, goal) < PlugInHandM) { drawAt = handAt; drawTurn = handTurn; }
                trunk.SetHammer(true, drawAt, drawTurn);
                job.Hand = true; job.HandAt = goal; job.HandTurn = goalTurn; job.HandGrip = BodyPose.Handle;
            }
            else trunk.SetHammer(false, Vector3.zero, Quaternion.identity);
            // Setting a nail: from the paper to its mark, pinched.
            double sp = Num(s.Smooth, "setting");
            if (l.By != "" && step == NailTrunkLogic.Step.Set && setAt >= 0 && setAt < count && sp >= 0.3)
            {
                var pinch = trunk.PaperPinch + trunk.Hinge.up * 0.02f;
                var over = trunk.Mark(setAt) + trunk.Hinge.up * (NailTrunk.Stand(0) + 0.035f);
                var into = trunk.Mark(setAt) + trunk.Hinge.up * NailTrunk.Stand(0);
                goal = sp < 0.8 ? Vector3.Lerp(pinch, over, Mathf.SmoothStep(0, 1, (float)((sp - 0.4) / 0.4))) : Vector3.Lerp(over, into, (float)((sp - 0.8) / 0.2));
                goalTurn = trunk.Upright;
                var drawAt = goal;
                if (others.HeldThing(l.By, out var handAt, out var handTurn) && Vector3.Distance(handAt, goal) < PlugInHandM) drawAt = handAt;
                trunk.SetPinched(true, drawAt, goalTurn);
                job.Hand = true; job.HandAt = goal; job.HandTurn = goalTurn; job.HandGrip = BodyPose.Nail;
            }
            else trunk.SetPinched(false, Vector3.zero, Quaternion.identity);
            if (job != null) work[l.By] = job;
        }

        /// <summary>Where a friend stands at the potting bench (its axes, three's): this far out from its front (along it where
        /// PottingBench.StandAlong says); leaning in so far as they work.</summary>
        const float RosesStandOutM = 0.36f, RosesLeanDeg = 10;

        /// <summary>A friend at the potting bench (T5): the bucket under the spout and the lever going, the water gushing,
        /// the bucket lifted by its bail and tipped over a pot, the soil darkening; the sounds of it, where it is.</summary>
        void ShowRosesLook(Night.TaskLook l, RosesModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work, float dt)
        {
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var bench = model.Fancy();
            var c = l.Chore;
            bool first = !choresShown.TryGetValue(l.StationId, out var s);
            if (first) choresShown[l.StationId] = s = new ChoreShown { Was = new Dictionary<string, double>(c) };
            looksShown[l.StationId] = l;
            var step = (WaterRosesLogic.Step)(int)Num(c, "step");
            var wasStep = (WaterRosesLogic.Step)(int)Num(s.Was, "step");
            Func<string, bool> rose = key => Num(c, key) > Num(s.Was, key);
            var pumpAt = bench.SpoutLip;
            if (!first)
            {
                if (rose("coughs")) TaskSounds.PlayAt("pumpCough", pumpAt, ClockHeardM, 0);
                if (Num(c, "primed") > 0 && Num(s.Was, "primed") <= 0) TaskSounds.PlayAt("pumpPrimed", pumpAt, ClockHeardM, 0);
                if (Num(c, "primed") <= 0 && Num(s.Was, "primed") > 0 && step == WaterRosesLogic.Step.Pump) TaskSounds.PlayAt("pumpLosePrime", pumpAt, ClockHeardM, 0);
                if (rose("strokes") && Num(c, "primed") > 0) TaskSounds.PlayAt("pumpGush", pumpAt, ClockHeardM, 0);
                if (rose("water") && step == WaterRosesLogic.Step.Pump) s.Blow = 0.35;
                if ((step == WaterRosesLogic.Step.Pump || step == WaterRosesLogic.Step.Lift) && wasStep != step && (wasStep == WaterRosesLogic.Step.Place || wasStep == WaterRosesLogic.Step.Back)) TaskSounds.PlayAt("bucketDown", pumpAt, ClockHeardM, 0);
                if (step == WaterRosesLogic.Step.Pour && wasStep != step) TaskSounds.PlayAt("bucketUp", bench.Middle, ClockHeardM, 0);
                if (Num(c, "flow") > 0 && Num(s.Was, "flow") <= 0) TaskSounds.PlayAt("pourStart", bench.Middle, ClockHeardM, 0);
                if (Num(c, "flow") <= 0 && Num(s.Was, "flow") > 0) TaskSounds.PlayAt("pourStop", bench.Middle, ClockHeardM, 0);
                if (rose("spills")) TaskSounds.PlayAt("waterSpill", bench.Middle, ClockHeardM, 0);
                double need = WaterRosesLogic.N("soakNeed");
                for (int i = 0; i < PottingBench.PotU.Length; i++)
                    if (Num(c, "s" + i) >= need - 1e-9 && Num(s.Was, "s" + i) < need - 1e-9) TaskSounds.PlayAt("soilSoaked", bench.Pot(i), ClockHeardM, 0);
            }
            s.Was = new Dictionary<string, double>(c);
            // Between looks (lookHz) the lever, the bucket and the hand go on smoothly; a step's own counts start again from 0.
            double k = Math.Min(1, dt * ClockFollowPerSec);
            foreach (var key in new[] { "pump", "bag", "place", "lift", "u", "tilt", "water" })
            {
                double to = Num(c, key), now = Num(s.Smooth, key, to);
                s.Smooth[key] = (key == "bag" || key == "place" || key == "lift") && to < now - 0.5 ? to : now + (to - now) * k;
            }
            if (s.Blow >= 0) { s.Blow -= dt; if (s.Blow < 0) s.Blow = -1; }
            bench.Lever(Num(s.Smooth, "pump"));
            double soakNeed = WaterRosesLogic.N("soakNeed"), poolMax = WaterRosesLogic.N("poolMax");
            for (int i = 0; i < PottingBench.PotU.Length; i++) bench.Soil(i, Num(c, "s" + i) / soakNeed, Num(c, "p" + i) / poolMax);
            if (l.By == "") { bench.SetBucket(false, Vector3.zero, 0, PottingBench.BailDownDeg, 0); bench.Streams(false, 0, false, 0); return; }
            double u = Num(s.Smooth, "u");
            var standAt = bench.At(PottingBench.StandAlong(step, Num(s.Smooth, "lift"), u), 0, 0.25 + RosesStandOutM);
            // Their left hand hanging at their side with the bucket; their hand resting before them.
            var bagAt = standAt + bench.Up * 0.75f - bench.Right * 0.24f + bench.Toward * 0.02f;
            var restAt = standAt + bench.Up * 1.15f - bench.Toward * 0.3f;
            var m = bench.Pose(step, Num(s.Smooth, "bag"), Num(s.Smooth, "place"), Num(s.Smooth, "lift"), u, Num(s.Smooth, "tilt"), bagAt, restAt);
            // The bucket hangs from their own hand when it is in it, so it never hangs in the air.
            var ears = m.Ears;
            bool inHand = m.Bucket && Vector3.Distance(m.Ears, m.Hand) < 0.3f && step != WaterRosesLogic.Step.Pump;
            if (inHand && others.HeldThing(l.By, out var handAt, out _) && Vector3.Distance(handAt, m.Hand) < PlugInHandM) ears += handAt - m.Hand;
            bench.SetBucket(m.Bucket, ears, m.Tip, m.BailDeg, Num(s.Smooth, "water"));
            double flow = Num(c, "flow"), flowMax = WaterRosesLogic.N("flowPerSec");
            bench.Streams(s.Blow > 0, (float)(s.Blow / 0.35), flow > 0, (float)(flow / flowMax));
            bool lean = step == WaterRosesLogic.Step.Pump || step == WaterRosesLogic.Step.Pour;
            work[l.By] = new RemotePlayers.Work
            {
                At = bench.Root, Chore = true, Kneel = false, Facing = bench.Root.forward, StandAt = standAt, LeanDeg = lean ? RosesLeanDeg : 0,
                Hand = true, HandAt = m.Hand, HandTurn = m.Turn, HandGrip = BodyPose.Handle,
            };
        }

        /// <summary>Where a friend kneels at the firebox and stands at the valve (the station's axes, three's: on the floor).</summary>
        static readonly Vector3 FurnaceKneelAt = new Vector3(-0.06f, 0, 1.06f), FurnaceShutAt = new Vector3(0.1f, 0, 1.08f), FurnaceStandAt = new Vector3(0.27f, 0, 1.12f);
        const float FurnaceLeanDeg = 12;

        /// <summary>A friend at the furnace (T14): the door swung open and shut, the scuttle set down, carried to the mouth
        /// and tipped, the coal falling, the fire growing, smoke and blow-back, the wheel turned hand over hand and the needle;
        /// the sounds of it, where it is.</summary>
        void ShowFurnaceLook(Night.TaskLook l, BoilerModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work, float dt)
        {
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var furnace = model.Fancy();
            var c = l.Chore;
            bool first = !choresShown.TryGetValue(l.StationId, out var s);
            if (first) choresShown[l.StationId] = s = new ChoreShown { Was = new Dictionary<string, double>(c) };
            looksShown[l.StationId] = l;
            var step = (FurnaceLogic.Step)(int)Num(c, "step");
            var wasStep = (FurnaceLogic.Step)(int)Num(s.Was, "step");
            Func<string, bool> rose = key => Num(c, key) > Num(s.Was, key);
            var mouth = furnace.Mouth;
            if (!first)
            {
                if (Num(c, "hatch") > 0 && Num(s.Was, "hatch") <= 0) TaskSounds.PlayAt("fireLatch", mouth, ClockHeardM, 0);
                if (Num(c, "hatch") >= 1 && Num(s.Was, "hatch") < 1) TaskSounds.PlayAt("fireDoorOpen", mouth, ClockHeardM, 0);
                if (step == FurnaceLogic.Step.Valve && wasStep == FurnaceLogic.Step.Shut) TaskSounds.PlayAt("fireDoorShut", mouth, ClockHeardM, 0);
                if (rose("blowbacks")) TaskSounds.PlayAt("fireBlowback", mouth, ClockHeardM, 0);
                if (rose("chokes")) TaskSounds.PlayAt("fireChoke", mouth, ClockHeardM, 0);
                if (rose("bangs")) TaskSounds.PlayAt("boilerBang", furnace.Gauge, ClockHeardM, 0);
                if (step == FurnaceLogic.Step.Feed && wasStep == FurnaceLogic.Step.Take) TaskSounds.PlayAt("scuttleUp", mouth, ClockHeardM, 0);
                if (rose("fed") || Num(c, "set") >= 1 && Num(s.Was, "set") < 1) TaskSounds.PlayAt("scuttleDown", mouth, ClockHeardM, 0);
                if (Num(c, "flow") > 0 && Num(s.Was, "flow") <= 0) TaskSounds.PlayAt("coalPour", mouth, ClockHeardM, 0);
                if (Num(c, "flow") <= 0 && Num(s.Was, "flow") > 0) TaskSounds.PlayAt("coalStop", mouth, ClockHeardM, 0);
                if (Math.Floor(Num(c, "wheel") / 30) != Math.Floor(Num(s.Was, "wheel") / 30)) TaskSounds.PlayAt("valveTurn", furnace.WheelHub, ClockHeardM, 0);
                if (Num(c, "regrip") >= 0 && Num(s.Was, "regrip") < 0) TaskSounds.PlayAt("valveRegrip", furnace.WheelHub, ClockHeardM, 0);
                if (step == FurnaceLogic.Step.Done && wasStep != step) TaskSounds.PlayAt("boilerSettled", furnace.Gauge, ClockHeardM, 0);
            }
            s.Was = new Dictionary<string, double>(c);
            // Between looks (lookHz) the door, the scuttle, the wheel and the hand go on smoothly; a step's own counts start again from 0.
            double k = Math.Min(1, dt * ClockFollowPerSec);
            foreach (var key in new[] { "hatch", "take", "tilt", "down", "wheel", "handDeg", "needle", "fire", "fireTo", "coal", "set" })
            {
                double to = Num(c, key), now = Num(s.Smooth, key, to);
                s.Smooth[key] = (key == "take" || key == "down" || key == "coal" || key == "handDeg") && Math.Abs(to - now) > 0.5 * (key == "handDeg" ? 80 : 1) ? to : now + (to - now) * k;
            }
            furnace.Door(Num(s.Smooth, "hatch"));
            furnace.Valve(Num(s.Smooth, "wheel"), Num(s.Smooth, "needle"));
            furnace.Fire(Num(s.Smooth, "fire"), Num(s.Smooth, "fireTo"), l.By != "" ? Num(c, "blowback", -1) : -1, l.By != "" ? Num(c, "choke", -1) : -1);
            int brought = (int)Num(c, "brought"), fed = (int)Num(c, "fed");
            var idle = new Furnace.Moment { Worked = -1 };
            if (l.By == "")
            {
                furnace.Scuttles(brought, fed, idle, 1);
                furnace.Pour(0, mouth);
                furnace.Update(dt, Time.realtimeSinceStartupAsDouble, me.Camera);
                return;
            }
            var spot = step == FurnaceLogic.Step.Valve || step == FurnaceLogic.Step.Done ? FurnaceStandAt : step == FurnaceLogic.Step.Shut ? FurnaceShutAt : FurnaceKneelAt;
            var standAt = furnace.At(spot.x, 0, spot.z);
            bool kneel = step != FurnaceLogic.Step.Valve && step != FurnaceLogic.Step.Done;
            // Their left hand hanging at their side, or resting before them.
            var hangAt = standAt + furnace.Up * (kneel ? 0.45f : 0.75f) - furnace.Root.right * 0.24f + furnace.Toward * 0.02f;
            var restAt = standAt + furnace.Up * (kneel ? 0.62f : 1.15f) - furnace.Toward * 0.3f;
            double set = Num(s.Smooth, "set", 1);
            var m = set < 1 ? furnace.SetDown(Math.Max(0, brought - 1), (float)set, hangAt)
                : furnace.Pose(step, Num(s.Smooth, "hatch"), fed, Num(s.Smooth, "take"), Num(s.Smooth, "tilt"), Num(s.Smooth, "down"), Num(s.Smooth, "handDeg"), Num(c, "regrip", -1), Num(c, "blowback", -1), restAt, furnace.Fist(furnace.Up));
            // The scuttle hangs from their own hand when it is in it, so it never hangs in the air.
            if (m.Worked >= 0 && others.HeldThing(l.By, out var handAt, out _) && Vector3.Distance(handAt, m.Hand) < PlugInHandM) m.Foot += handAt - m.Hand;
            furnace.Scuttles(brought, fed, m, Num(s.Smooth, "coal"));
            double flow = Num(c, "flow"), flowMax = FurnaceLogic.N("coalPerSec");
            furnace.Pour(step == FurnaceLogic.Step.Feed ? flow / flowMax : 0, furnace.LipOf(m));
            furnace.Update(dt, Time.realtimeSinceStartupAsDouble, me.Camera);
            work[l.By] = new RemotePlayers.Work
            {
                At = furnace.Root, Chore = true, Kneel = kneel, Facing = furnace.Root.forward, StandAt = standAt,
                LeanDeg = step == FurnaceLogic.Step.Feed ? FurnaceLeanDeg : 0,
                Hand = m.Busy || m.Worked >= 0, HandAt = m.Hand, HandTurn = m.Turn, HandGrip = BodyPose.Handle,
            };
        }

        /// <summary>Where a friend stands at the power panel (the station's axes, three's): a little right of its middle, this far
        /// out from the station's point; their eyes this high.</summary>
        const float FuseStandRightM = 0.05f, FuseStandOutM = 0.5f, FuseEyeM = 1.55f;

        /// <summary>A friend at the power panel (E1): the lever pulled down and put up, a fuse drawn and turned before their eyes,
        /// the burnt one to their bag, the spare from the tray pushed home, an arc's flash, the pilot lamp coming up; the
        /// sounds of it, where it is.</summary>
        void ShowFuseLook(Night.TaskLook l, FusesModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work, float dt)
        {
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var board = model.Fancy();
            var c = l.Chore;
            int fuses = (int)FusePanelLogic.N("fuses");
            board.SetBlown((int)Num(c, "blown", model.Blown));
            bool first = !choresShown.TryGetValue(l.StationId, out var s);
            if (first) choresShown[l.StationId] = s = new ChoreShown { Was = new Dictionary<string, double>(c) };
            looksShown[l.StationId] = l;
            var step = (FusePanelLogic.Step)(int)Num(c, "step");
            var wasStep = (FusePanelLogic.Step)(int)Num(s.Was, "step");
            Func<string, bool> rose = key => Num(c, key) > Num(s.Was, key);
            var row = board.Row;
            bool arced = !first && rose("arcs");
            if (!first)
            {
                if (Num(c, "mains") <= 0 && Num(s.Was, "mains") > 0) TaskSounds.PlayAt("leverOff", board.Bar(0), ClockHeardM, 0);
                if (Num(c, "mains") >= 1 && Num(s.Was, "mains") < 1) TaskSounds.PlayAt("leverOn", board.Bar(1), ClockHeardM, 0);
                if (arced) TaskSounds.PlayAt("fuseArc", row, ClockHeardM * 2, 0);
                if (Num(c, "tray") >= 1 && Num(s.Was, "tray") < 1) TaskSounds.PlayAt("fuseTray", board.Tray, ClockHeardM, 0);
                if (step == FusePanelLogic.Step.Inspect && wasStep != step) TaskSounds.PlayAt("fuseOut", row, ClockHeardM, 0);
                if (step == FusePanelLogic.Step.ToBag && wasStep != step) TaskSounds.PlayAt("fuseBurnt", row, ClockHeardM, 0);
                if (wasStep == FusePanelLogic.Step.ToBag && step != wasStep) TaskSounds.PlayAt("bagIn", row, ClockHeardM, 0);
                if (wasStep == FusePanelLogic.Step.Back && step != wasStep || Num(c, "seated") >= 1 && Num(s.Was, "seated") < 1) TaskSounds.PlayAt("fuseHome", row, ClockHeardM, 0);
                if (step == FusePanelLogic.Step.Power && wasStep != step) TaskSounds.PlayAt("powerUp", board.Middle, ClockHeardM, 0);
            }
            s.Was = new Dictionary<string, double>(c);
            // Between looks (lookHz) the lever, the fuses, the trips and the hand go on smoothly; a trip starting again jumps.
            double k = Math.Min(1, dt * ClockFollowPerSec);
            var keys = new List<string> { "mains", "stow", "insp", "bag", "back", "take", "push", "power" };
            for (int i = 0; i < fuses; i++) keys.Add("f" + i);
            foreach (var key in keys)
            {
                double to = Num(c, key), now = Num(s.Smooth, key, to);
                s.Smooth[key] = Math.Abs(to - now) > 0.5 ? to : now + (to - now) * k;
            }
            var drawn = new double[fuses];
            var gone = new bool[fuses];
            int bits = (int)Num(c, "gone");
            for (int i = 0; i < fuses; i++) { drawn[i] = Num(s.Smooth, "f" + i); gone[i] = (bits & (1 << i)) != 0; }
            int at = (int)Num(c, "at", -1);
            bool seated = Num(c, "seated") >= 1, inTray = Num(c, "tray") >= 1;
            double lever = Num(s.Smooth, "mains"), power = Num(s.Smooth, "power");
            if (l.By == "")
            {
                board.Set(lever, drawn, gone, seated, inTray, new FusePanel.Moment { InHand = -1 }, step == FusePanelLogic.Step.Done ? 1 : power, -1, 0);
                return;
            }
            var root = board.Root;
            var standAt = root.TransformPoint(Shapes.P(FuseStandRightM, 0, FuseStandOutM));
            var eye = standAt + Vector3.up * FuseEyeM;
            var look = eye + root.forward * 0.38f + Vector3.down * 0.12f - root.right * 0.02f;
            var lookTurn = Quaternion.LookRotation((root.forward + Vector3.up * 0.8f).normalized, -root.forward);
            var restAt = eye + root.forward * 0.32f + Vector3.down * 0.42f - root.right * 0.12f;
            var bagAt = eye + root.forward * 0.12f + Vector3.down * 0.72f - root.right * 0.2f;
            // Their hand is on the lever while it is between its ends, or put up a moment ago.
            bool onLever = (step == FusePanelLogic.Step.Ready || step == FusePanelLogic.Step.Fit) && Num(c, "mains") > 0.02 && Num(c, "mains") < 0.98;
            var m = board.Pose(step, lever, onLever, at, at >= 0 ? drawn[at] : 0, Num(s.Smooth, "stow"), Num(s.Smooth, "insp"), Num(s.Smooth, "bag"), Num(s.Smooth, "back"), Num(s.Smooth, "take"), Num(s.Smooth, "push"), power,
                look, lookTurn, restAt, board.KnobTurn * Quaternion.Euler(20, 0, 0), bagAt);
            // A fuse in their fingers goes where their hand really is, so the two never part.
            if (m.InHand >= 0 && others.HeldThing(l.By, out var handAt, out _) && Vector3.Distance(handAt, m.Hand) < PlugInHandM) m.Hand = handAt;
            // An arc: the flash at the clips of the fuse drawn (or the empty ones).
            double arc = -1;
            if (arced || s.Blow >= 0) { s.Blow = arced ? 0 : s.Blow + dt / FusePanelLogic.N("arcSec"); if (s.Blow >= 1) s.Blow = -1; arc = s.Blow; }
            board.Set(lever, drawn, gone, seated, inTray, m, step == FusePanelLogic.Step.Done ? 1 : power, arc, at >= 0 ? at : board.Blown);
            work[l.By] = new RemotePlayers.Work
            {
                At = root, Chore = true, Kneel = false, Facing = root.forward, StandAt = standAt, LeanDeg = 0,
                Hand = m.Busy, HandAt = m.Hand, HandTurn = m.Turn, HandGrip = m.OnLever ? BodyPose.Handle : BodyPose.Plug,
            };
        }

        /// <summary>Where a friend kneels at the safe (the station's axes, three's: right, toward you from its point).</summary>
        const float SafeKneelRightM = 0.05f, SafeKneelOutM = 0.66f;
        /// <summary>A friend's fingers stay on the wing this long after the dial last turned.</summary>
        const float SafeStillSec = 0.6f;
        /// <summary>A friend's camera is drawn at their eye once it is this far raised.</summary>
        const double GuestUpAt = 0.5;
        /// <summary>The guest's flash, seen by others: this share of the Spirit Camera's, so the room is only touched by it.</summary>
        const float GuestFlashShare = 0.12f;

        /// <summary>A friend at the safe (E4): kneeling, their fingers on the dial's wing as it turns (and the ticks, the double
        /// clicks, the clunks and the rattle of it, where it is), their fist on the handle, the jam's clank, the bolts, the door
        /// swinging open. Only the one at the dial reads the cards; the dial's numbers are there for anyone kneeling close.</summary>
        void ShowSafeLook(Night.TaskLook l, SafeModel model, HashSet<string> near, Dictionary<string, RemotePlayers.Work> work, float dt)
        {
            if (l.By == "" && model.Kept != null) return;
            near.Add(l.StationId);
            var safe = model.Fancy();
            var c = l.Chore;
            bool first = !choresShown.TryGetValue(l.StationId, out var s);
            if (first) choresShown[l.StationId] = s = new ChoreShown { Was = new Dictionary<string, double>(c) };
            looksShown[l.StationId] = l;
            var step = (SafeLogic.Step)(int)Num(c, "step");
            var wasStep = (SafeLogic.Step)(int)Num(s.Was, "step");
            Func<string, bool> rose = key => Num(c, key) > Num(s.Was, key);
            // The dial's turn since the last look, the shorter way round (it is sent within 0 to 360).
            double turned = Num(c, "dial") - Num(s.Was, "dial");
            turned -= 360 * Math.Round(turned / 360);
            if (!first)
            {
                var dialAt = safe.DialAt;
                if (rose("contacts")) TaskSounds.PlayAt("safeContact", dialAt, ClockHeardM, 0);
                else if (rose("ticks")) TaskSounds.PlayAt("safeTick", dialAt, ClockHeardM * 0.6f, 0);
                if (rose("clunks")) TaskSounds.PlayAt("safeClunk", dialAt, ClockHeardM, 0);
                if (rose("spoils")) TaskSounds.PlayAt("safeLoose", dialAt, ClockHeardM, 0);
                if (rose("jams")) TaskSounds.PlayAt("safeJam", safe.FistAt, ClockHeardM * 2, 0);
                if (step == SafeLogic.Step.Door && wasStep == SafeLogic.Step.Dial) TaskSounds.PlayAt("safeBolts", safe.Between, ClockHeardM, 0);
                if (Num(c, "door") >= SafeLogic.N("doorFreeAt") && Num(s.Was, "door") < SafeLogic.N("doorFreeAt")) TaskSounds.PlayAt("safeDoorSwing", safe.Front, ClockHeardM, 0);
                if (step == SafeLogic.Step.Done && wasStep != step) TaskSounds.PlayAt("safeDoorStop", safe.Front, ClockHeardM, 0);
            }
            if (Math.Abs(turned) > 0.01) s.BlowRaise = SafeStillSec;
            else s.BlowRaise = Math.Max(0, s.BlowRaise - dt);
            s.Was = new Dictionary<string, double>(c);
            // Between looks (lookHz) the dial, the handle and the door go on smoothly; the dial unwound so it never spins back.
            double k = Math.Min(1, dt * ClockFollowPerSec);
            double dialTo = Num(s.Smooth, "dialTo", Num(c, "dial")) + (first ? 0 : turned);
            s.Smooth["dialTo"] = dialTo;
            double dialNow = Num(s.Smooth, "dialNow", dialTo);
            s.Smooth["dialNow"] = dialNow + (dialTo - dialNow) * k;
            foreach (var key in new[] { "handle", "door", "give" })
            {
                double to = Num(c, key), now = Num(s.Smooth, key, to);
                s.Smooth[key] = now + (to - now) * k;
            }
            double dial = s.Smooth["dialNow"], handle = Num(s.Smooth, "handle"), door = Num(s.Smooth, "door");
            safe.Set(dial, Num(s.Smooth, "give"), step == SafeLogic.Step.Dial ? handle : 1, door, true);
            if (l.By == "") return;
            var root = safe.Root;
            var standAt = safe.At(SafeKneelRightM, 0, SafeKneelOutM);
            // Their fist on the handle while it is down or they pull the door; their fingers on the wing while it turns.
            bool onHandle = step == SafeLogic.Step.Dial ? Num(c, "handle") > 0.01 : step == SafeLogic.Step.Door && Num(c, "door") < SafeLogic.N("doorFreeAt");
            bool onWing = !onHandle && step == SafeLogic.Step.Dial && s.BlowRaise > 0;
            float deg = Mathf.Repeat((float)dial + 90, 180) - 90;
            work[l.By] = new RemotePlayers.Work
            {
                At = root, Chore = true, Kneel = true, Facing = root.forward, StandAt = standAt, LeanDeg = 0,
                Hand = onHandle || onWing, HandAt = onHandle ? safe.FistAt : safe.WingAt, HandTurn = onHandle ? safe.HandleFist : safe.WingTurn(deg),
                HandGrip = onHandle ? BodyPose.Handle : BodyPose.WindingKey,
            };
        }

        /// <summary>
        /// A friend at the guest (N7, GDD 26.18): only their camera at their eye, and its flash going off each time they
        /// click. The guest itself is never shown: only the one at the lens sees it.
        /// </summary>
        void ShowGuestLook(Night.TaskLook l, Dictionary<string, RemotePlayers.Work> work)
        {
            if (l.By == "" || l.By == room.SessionId) return;
            var c = l.Chore;
            bool first = !choresShown.TryGetValue(l.StationId, out var s);
            if (first) choresShown[l.StationId] = s = new ChoreShown { Was = new Dictionary<string, double>(c) };
            looksShown[l.StationId] = l;
            if (!first && Num(c, "flashes") > Num(s.Was, "flashes") && room.State.players.ContainsKey(l.By))
            {
                var by = room.State.players[l.By];
                items.Flash(false, by.x, by.z, GuestFlashShare);
                TaskSounds.PlayAt("guestShutter", Coords.Place(world, by.x, by.z) + Vector3.up * 1.6f, ClockHeardM, 0);
            }
            s.Was = new Dictionary<string, double>(c);
            if (Num(c, "lens") > GuestUpAt) work[l.By] = new RemotePlayers.Work { CameraUp = true };
        }

        /// <summary>A furnace nobody is at (or only you, done with it) burns on: its flames lick and its light flickers.</summary>
        void FurnacesBurn(float dt, HashSet<string> drawn)
        {
            foreach (var d in map.Tasks)
            {
                if (hands.Active && d.Id == openStation || drawn.Contains(d.Id)) continue;
                var board = (stations.Hands(d.Id) as BoilerModel)?.Board;
                if (board != null) board.Update(dt, Time.realtimeSinceStartupAsDouble, me.Camera);
            }
        }

        readonly Dictionary<string, Vector3> clockShown = new Dictionary<string, Vector3>();

        /// <summary>The pianos' keys go down and come up again, but for the one you are at.</summary>
        void PianosRest(float dt)
        {
            double t = Time.realtimeSinceStartupAsDouble;
            foreach (var d in map.Tasks)
            {
                if (hands.Active && d.Id == openStation) continue;
                var board = (stations.Hands(d.Id) as PianoModel)?.Board;
                if (board == null) continue;
                pianoKeys.TryGetValue(d.Id, out var down);
                board.Set(down != null && down[0].Key > t ? down[0].Value : -1, down != null && down[1].Key > t ? down[1].Value : -1);
                board.Update(dt);
            }
        }

        /// <summary>Back in the waiting room, nothing of last night's work is left.</summary>
        void ForgetWork()
        {
            foreach (var t in map.Tasks)
            {
                if (stations.Hands(t.Id) is MirrorModel mirror && mirror.Kept != null) { mirror.Kept = null; mirror.Rest(); }
                if (stations.Hands(t.Id) is PianoModel piano) { piano.Kept = null; piano.Presses = piano.Wrongs = piano.Notes = 0; }
                if (stations.Hands(t.Id) is ClockModel clock && clock.Kept != null) { clock.Kept = null; if (clock.Winding != null) { clock.Winding.SetDoor(0); clock.Winding.SetKey(false, 0, 0); } clock.ShowTime(); }
                if (stations.Hands(t.Id) is SwitchboardModel switchboard) { switchboard.Kept = null; if (switchboard.Board != null) switchboard.Board.Rest(null); }
                if (stations.Hands(t.Id) is TrunkModel trunkModel) { trunkModel.Kept = null; if (trunkModel.Board != null) trunkModel.Board.Rest(null); }
                if (stations.Hands(t.Id) is RosesModel rosesModel) { rosesModel.Kept = null; if (rosesModel.Board != null) rosesModel.Board.Rest(null); }
                if (stations.Hands(t.Id) is BoilerModel boilerModel) { boilerModel.Kept = null; if (boilerModel.Board != null) boilerModel.Board.Rest(null); }
                if (stations.Hands(t.Id) is FusesModel fusesModel) { fusesModel.Kept = null; if (fusesModel.Board != null) fusesModel.Board.Rest(null, fusesModel.Blown); }
                if (stations.Hands(t.Id) is SafeModel safeModel) { safeModel.Kept = null; if (safeModel.Safe != null) safeModel.Safe.Set(0, 0, 0, 0, true); }
                if (stations.Hands(t.Id) is GuestModel guestModel) guestModel.Kept = null;
                var model = stations.Hands(t.Id) as LetterModel;
                if (model == null || model.Kept == null) continue;
                model.Kept = null;
                model.Fancy().Rest(0, 0);
            }
            stations.Refresh();
        }

        void UpdateHands(float dt)
        {
            if (hands.Active && taskState == "open" && hands.Shown != null && (hands.Task.Beats != beatsSent || Time.realtimeSinceStartupAsDouble - lookSentAt > 1 / HandsConfig.N(hands.Shown.ContainsKey("wiping") ? "wipe" : hands.Shown.ContainsKey("presses") ? "piano" : hands.Shown.ContainsKey("minutes") ? "windClock" : hands.Shown.ContainsKey("plugs") ? "plugBoard" : hands.Shown.ContainsKey("nails") ? "nailTrunk" : hands.Shown.ContainsKey("pump") ? "waterRoses" : hands.Shown.ContainsKey("hatch") ? "furnace" : hands.Shown.ContainsKey("mains") ? "fusePanel" : hands.Shown.ContainsKey("dial") ? "safe" : hands.Shown.ContainsKey("lens") ? "guest" : "lighter", "lookHz")))
            {
                beatsSent = hands.Task.Beats;
                lookSentAt = Time.realtimeSinceStartupAsDouble;
                room.Send("taskLook", hands.Shown);
            }
            if (hands.Active && hands.Frame(dt, me.Yaw, me.Pitch, me.Camera) && taskState == "open")
            {
                taskState = "finished";
                room.Send("taskDone", new Dictionary<string, object> { { "stationId", openStation } });
                Debug.Log("Task done on this side: " + openStation);
            }
            if (me.HandDown && hands.LetsGo) { hands.Button(true, false); me.HandDown = hands.Button(false, false); }
            if (hands.Active && !string.IsNullOrEmpty(hud.WorkHint) && hands.Hint != workHint) ShowWorkHint();
        }

        /// <summary>
        /// The house's sounds each frame (HouseSounds): the ambience and creaks round your ears, and
        /// the footsteps, yours and others' (game.ts playFootsteps).
        /// </summary>
        void NewNightFrights() { beds.NewNight(); pictures.NewNight(); shadow.NewNight(); }

        void PlaySounds(double now, float dt)
        {
            var ears = me.Camera.transform;
            TaskSounds.Ears = ears;
            house.Update(now, dt, ears.position, haunting.Silent, haunting.Hunting);
            var mine = night.Me;
            bool walking = mine != null && mine.health != "dead" && string.IsNullOrEmpty(mine.hidingSpot);
            house.MySteps(dt, ears.position, walking, me.State.Crouching, mine != null && mine.health == "downed");
            others.ForEachWalker((id, feet, crouching, health, hidden) => house.TheirSteps(id, dt, feet, crouching, health, hidden));
            house.KeepOnly(others.Ids);
            if (doll == null) doll = (stations.Hands("task-cradle") as CradleModel)?.Doll;
            bool mayScare = mine != null && string.IsNullOrEmpty(room.State.meeting) && !haunting.Warned(now) && !haunting.Hunting;
            if (doll != null)
                doll.Update(now, me.Camera, mayScare, openStation == "task-cradle", house, scares);
            // The small frights of step 6: each asks the same gap between frights (scares.Take) as the doll and the mirror.
            double eye = Json.Num(Json.Obj(config, "movement"), "eyeHeightM");
            Func<double, double, bool> clear = (x, z) => hotel.Collision.LineOfSight(me.State.X, me.State.Z, x, z, eye);
            Func<bool> take = () => tryTask != null ? Scares.On : scares.Take(now);
            // A try-it run (-scareNow) places and turns you first (try.mjs: at 0.5 and 1 s): nothing may start before,
            // or a portrait seen from where you spawned has turned its head before you ever see its eyes.
            bool frights = mayScare && room.State.stage == "night" && (scareNow.Length == 0 || (nightSince >= 0 && now - nightSince >= TryArmSec));
            beds.Update(now, dt, me.Camera, clear, frights, take);
            pictures.Update(now, me.Camera, me.State.X, me.State.Z, clear, frights, take);
            shadow.Update(now, dt, me.Camera, me.State.X, me.State.Z, clear, beamNow, frights, take);
            // The rain and the storm (Storm): the night's strikes are worked out once its room and length are known.
            bool stormNight = room.State.stage == "night";
            // A night's start and its end clear the frights: none left standing, and each may come again next night.
            if (!stormNight) { if (stormFor != null) NewNightFrights(); stormFor = null; }
            else if (stormFor != room.RoomId) { stormFor = room.RoomId; NewNightFrights(); storm.Begin(room.RoomId, room.State.nightLength, room.State.nightTime); }
            storm.Update(now, dt, room.State.nightTime, stormNight, me.Camera);
            if (soundTest != null && (now > 10 || soundTest.RecordOnly)) soundTest.Frame(now, ears, house);
        }

        /// <summary>
        /// The sound subtitles (game.ts updateWhereabouts): the music box, the bell, a slammed door,
        /// then the ghost, each with an arrow toward it and "above" or "below" on another floor.
        /// </summary>
        void UpdateCues(double now)
        {
            hud.SoundCues.Clear();
            var ears = me.Camera.transform;
            float floor = Coords.Place(world, me.State.X, me.State.Z).y;
            if (whisperAt.HasValue)
            {
                var search = Json.Obj(Json.Obj(config, "relics"), "search");
                double close = Json.Num(search, "closeM");
                string text = whisperM <= Json.Num(search, "veryCloseM") ? "A music box plays, very close"
                    : whisperM <= close ? "A music box plays close by" : "A faint music box";
                var cue = Cue(text, whisperAt.Value, ears, floor);
                // From afar a rough arrow (eight ways) points the way; up close there is none, so you
                // must listen and search (GDD 26.5).
                const float Eighth = Mathf.PI / 4;
                cue.Angle = whisperM <= close ? (float?)null : Mathf.Round(cue.Angle.Value / Eighth) * Eighth;
                hud.SoundCues.Add(cue);
            }
            if (now < bellCueUntil) hud.SoundCues.Add(Cue("The bell rings", bellCueAt, ears, floor));
            if (now < slamCueUntil) hud.SoundCues.Add(Cue("A door slams", slamCueAt, ears, floor));
            // While it hunts you hear its heavy steps from where it is; otherwise only your heart tells you it is close.
            if (haunting.Cue != null)
                hud.SoundCues.Add(haunting.CueAt.HasValue ? Cue(haunting.Cue, haunting.CueAt.Value, ears, floor) : new SoundCue { Text = haunting.Cue });
        }

        /// <summary>cues.ts directionTo: the turn from where you look to the sound (clockwise), and whether it is on another floor.</summary>
        static SoundCue Cue(string text, Vector3 at, Transform ears, float floor)
        {
            var ahead = ears.forward;
            ahead.y = 0;
            ahead.Normalize();
            var right = Vector3.Cross(Vector3.up, ahead);
            var d = at - ears.position;
            float dy = at.y - floor;
            return new SoundCue
            {
                Text = text,
                Angle = Mathf.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, ahead)),
                Vertical = dy > CueFloorDiffM ? "above" : dy < -CueFloorDiffM ? "below" : null,
            };
        }

        /// <summary>
        /// Items each frame: dropped relics, flashes, and the music box of the nearest hidden relic
        /// within whisper range (client/src/game.ts nearestHiddenRelic and whisperCue).
        /// </summary>
        void UpdateItems(double now)
        {
            items.SetDropped(night.RelicsNear);
            items.SetFetched(night.ItemsNear);
            ShowTaskLooks(Time.deltaTime);
            // A task's new version looks its new self before you work on it.
            foreach (var t in night.Tasks)
            {
                var letter = t.Trial ? stations.Hands(t.StationId) as LetterModel : null;
                if (letter != null) letter.Fancy();
                if (t.Trial && stations.Hands(t.StationId) is MirrorModel mirror) mirror.Fancy();
                if (t.Trial && stations.Hands(t.StationId) is PianoModel piano) piano.Fancy();
                if (t.Trial && stations.Hands(t.StationId) is ClockModel clock) clock.Fancy();
                if (t.Trial && stations.Hands(t.StationId) is SwitchboardModel switchboard && switchboard.Board == null) { switchboard.Fancy(); switchboard.Board?.Rest(switchboard.Kept); }
                if (t.Trial && stations.Hands(t.StationId) is TrunkModel trunk && trunk.Board == null) { trunk.Fancy(); trunk.Board?.Rest(trunk.Kept); }
                if (t.Trial && stations.Hands(t.StationId) is RosesModel roses && roses.Board == null) { roses.Fancy(); roses.Board?.Rest(roses.Kept); }
                if (t.Trial && stations.Hands(t.StationId) is BoilerModel boiler && boiler.Board == null) { boiler.Fancy(); boiler.Board?.Rest(boiler.Kept); }
            }
            var relics = Json.Obj(config, "relics");
            var search = Json.Obj(relics, "search");
            var feet = me.Camera.transform.position - Vector3.up * (float)Json.Num(Json.Obj(config, "movement"), "eyeHeightM");
            Vector3? whisper = null;
            float best = (float)Json.Num(relics, "whisperM");
            foreach (var r in night.RelicsNear)
            {
                if (!r.Hidden) continue;
                var at = Coords.Place(world, r.X, r.Z);
                float d = Vector3.Distance(at, feet);
                if (d <= best) { best = d; whisper = at; }
            }
            items.Update(now, whisper, whisper.HasValue ? 1 - best / Json.Num(relics, "whisperM") : 0);
            whisperAt = whisper;
            whisperM = best;
            hud.ScreenFlashAt = items.ScreenFlashAt;
            hud.ScreenFlashGentle = items.ScreenFlashGentle;
            var mine = night.Me;
            if (mine == null || mine.cameraShots <= 0 || mine.health != "alive") hud.CameraRaised = false;
        }

        void RunTestSchedule(double now)
        {
            double t = now - inRoomSince;
            if (handsTest != null && bot == null && nightSince >= 0 && now - nightSince > 4)
            {
                bot = new HandsBot
                {
                    Send = (type, body) => room.Send(type, body), Shot = path => { ScreenCapture.CaptureScreenshot(path); Debug.Log("Screenshot " + path); },
                    Hands = hands, Me = me, Map = map, Stations = stations, ShotDir = handsShots,
                    Carrying = () => night.Me != null ? night.Me.relic : "",
                    Shots = () => night.Me != null ? night.Me.cameraShots : -1,
                    RelicStatus = id => { Relic r; return room.State.relics.TryGetValue(id, out r) ? r.status : "?"; },
                };
                // The relic door, from the map data.
                var mapJson = (Dictionary<string, object>)Json.Parse(Resources.Load<TextAsset>("Data/map").text);
                foreach (var o in (List<object>)mapJson["doors"])
                {
                    var d = (Dictionary<string, object>)o;
                    if ((string)d["id"] != (string)mapJson["relicDoor"]) continue;
                    bot.DoorX = Convert.ToDouble(d["x"], CultureInfo.InvariantCulture);
                    bot.DoorZ = Convert.ToDouble(d["z"], CultureInfo.InvariantCulture);
                    bot.DoorAlongX = (string)d["axis"] == "x";
                }
                if (handsTest.Count == 1 && handsTest[0] == "mine")
                {
                    // Your own tasks, as dealt; the server checks each one.
                    bot.Mine = true;
                    handsTest = night.Tasks.Where(task => !task.Done).Select(task => task.StationId).ToList();
                    Debug.Log("Doing my tasks: " + string.Join(", ", handsTest.ToArray()));
                }
                StartCoroutine(bot.Run(handsTest));
            }
            if (shotPath != null && !shotTaken && shotAt >= 0 && t >= shotAt)
            {
                shotTaken = true;
                ScreenCapture.CaptureScreenshot(shotPath);
                Debug.Log("Screenshot saved to " + shotPath + " with " + others.Count + " other players in view list");
            }
            if (teleportAt >= 0 && t >= teleportAt)
            {
                teleportAt = -1;
                room.Send("debug", new Dictionary<string, object> { { "teleport", new Dictionary<string, object> { { "x", teleportX }, { "z", teleportZ } } } });
                Debug.Log("Asked to move to " + teleportX + ", " + teleportZ);
            }
            if (nightSince >= 0)
            {
                for (int i = nightSends.Count - 1; i >= 0; i--)
                {
                    if (now - nightSince < nightSends[i].Key) continue;
                    var body = Json.Parse(nightSends[i].Value[1]) as Dictionary<string, object>;
                    if (nightSends[i].Value[0] == "_wheel")
                    {
                        // Opens the wheel and moves the mouse toward the power, as a player would, then lets go.
                        OpenWheel();
                        wheelTestKind = (string)body["kind"];
                        int slot = Array.IndexOf(PowerHud.WheelOrder, wheelTestKind);
                        double a = slot * Math.PI * 2 / PowerHud.WheelOrder.Length;
                        wheelMouse = new Vector2((float)Math.Sin(a), -(float)Math.Cos(a)) * 80;
                        wheelTestRelease = now + 1.5;
                    }
                    else if (nightSends[i].Value[0] == "_turn")
                    {
                        // Look the other way (a Summoned ghost comes from behind).
                        me.Yaw += Math.PI;
                    }
                    else if (nightSends[i].Value[0] == "_face")
                    {
                        // Look a given way (radians), to take a shot from where a player stood.
                        me.Yaw = Json.Num(body, "yaw");
                        if (body.ContainsKey("pitch")) me.Pitch = Json.Num(body, "pitch");
                    }
                    // Choose a bag place (from 0), as its number key does.
                    else if (nightSends[i].Value[0] == "_slot") bag.Choose((int)Json.Num(body, "n"));
                    else if (nightSends[i].Value[0] == "_ghostAt")
                    {
                        // Draws the ghost this far ahead of you, facing you (d below 0: back to the server's ghost).
                        double d = Json.Num(body, "d");
                        var at = me.State;
                        haunting.TestAt = d < 0 ? (Vector3?)null : Coords.Place(world, at.X - Math.Sin(me.Yaw) * d, at.Z - Math.Cos(me.Yaw) * d);
                        haunting.TestYaw = me.Yaw + Math.PI;
                        // "turn": its body turned this far (radians) from facing you, so its head must turn.
                        if (body is Dictionary<string, object> bt && bt.TryGetValue("turn", out var turn)) haunting.TestYaw += Convert.ToDouble(turn);
                        // "v": it comes toward you at this speed (m/s), stopping short; "run": as in a hunt.
                        var bd = body as Dictionary<string, object>;
                        object v, run;
                        haunting.TestSpeed = bd != null && bd.TryGetValue("v", out v) ? Convert.ToSingle(v) : 0;
                        haunting.TestHunting = bd != null && bd.TryGetValue("run", out run) && run is bool && (bool)run;
                    }
                    else if (nightSends[i].Value[0] == "_tab") tabTest = true;
                    // The bag's own keys, without a keyboard: the same calls the keys make.
                    // Real key and mouse events, as a player's arrive: {"key":"Digit1"}, {"scroll":-1}, {"dx":10,"dy":5}, {"button":true}.
                    else if (nightSends[i].Value[0] == "_press") StartCoroutine(TestPress(body));
                    else if (nightSends[i].Value[0] == "_slot") bag.Choose((int)Json.Num(body, "n") - 1);
                    else if (nightSends[i].Value[0] == "_hold") { int at = Array.IndexOf(bag.Slots, (string)body["what"] == "item" && night.BagItems.Count > 0 ? night.BagItems[0].Key : (string)body["what"]); if (at >= 0 && bag.Chosen != at) bag.Choose(at); }
                    else if (nightSends[i].Value[0] == "_bag") OpenBag(!bagOpen);
                    else if (nightSends[i].Value[0] == "_swap") bag.Swap((int)Json.Num(body, "from"), (int)Json.Num(body, "to"));
                    else if (nightSends[i].Value[0] == "_point") bagPointer = new Vector2((float)Json.Num(body, "x"), (float)Json.Num(body, "y"));
                    else if (nightSends[i].Value[0] == "_drop") DropThing();
                    else if (nightSends[i].Value[0] == "_give") GiveThing();
                    else if (nightSends[i].Value[0] == "_click") UseThing();
                    else if (nightSends[i].Value[0] == "_say") Debug.Log("State " + (string)body["at"] + ": slots [" + string.Join(",", bag.Slots) + "] chosen " + bag.Chosen + ", prompt '" + hud.Prompt + "', floor " + night.ItemsNear.Count + ", open " + bagOpen + " locked " + (Cursor.lockState == CursorLockMode.Locked) + " torch " + flashlightWas + " yaw " + me.Yaw.ToString("0.00") + ", hint '" + hud.BagHint + "', others hold " + string.Join(",", others.Ids.Select(id => "'" + others.StateOf(id).Holding + "'")));
                    else if (nightSends[i].Value[0] == "_vote" || nightSends[i].Value[0] == "_ouija")
                    {
                        // Votes for (or, dead, pushes the planchette to) a player by name.
                        string target = (string)body["name"];
                        if (target != "skip" && target != "unknown") foreach (var kv in room.State.players) if (kv.Value.name == target) target = kv.Key;
                        room.Send(nightSends[i].Value[0].Substring(1), new Dictionary<string, object> { { "target", target } });
                    }
                    else if (body != null && body.Count > 0) room.Send(nightSends[i].Value[0], body);
                    else room.Send(nightSends[i].Value[0]);
                    Debug.Log("Sent " + nightSends[i].Value[0] + " " + nightSends[i].Value[1]);
                    nightSends.RemoveAt(i);
                }
                for (int i = nightShots.Count - 1; i >= 0; i--)
                {
                    if (now - nightSince < nightShots[i].Key) continue;
                    ScreenCapture.CaptureScreenshot(nightShots[i].Value);
                    Debug.Log("Screenshot " + nightShots[i].Value + " (prompt: " + hud.Prompt + ", cues: " + string.Join(" | ", hud.SoundCues.Select(c => c.Text + (c.Angle.HasValue ? " @" + (c.Angle.Value * Mathf.Rad2Deg).ToString("0", CultureInfo.InvariantCulture) : "") + (c.Vertical != null ? " " + c.Vertical : ""))) + ")");
                    nightShots.RemoveAt(i);
                }
            }
            if (wheelTestRelease >= 0 && now >= wheelTestRelease)
            {
                wheelTestRelease = -1;
                CloseWheel(true);
            }
            if (night.End != null && endSince < 0) endSince = now;
            if (endShot != null && endSince >= 0 && now - endSince >= 2)
            {
                // Test: the end screen, two seconds in.
                ScreenCapture.CaptureScreenshot(endShot);
                Debug.Log("End screen saved to " + endShot);
                endShot = null;
            }
            if (rematchAfter >= 0 && endSince >= 0 && now - endSince >= rematchAfter && room.State.host == room.SessionId)
            {
                rematchAfter = -1;
                room.Send("rematch");
                Debug.Log("Rematch");
            }
            if (quitAt >= 0 && t >= quitAt) Quit();
        }

        async void Quit()
        {
            quitAt = -1;
            left = true;
            try { if (room != null) await room.Leave(); } catch (Exception) { }
            Application.Quit();
        }

        /// <summary>
        /// In the room (main.ts enterLobby): the room page is home, over the hotel. Its buttons send to
        /// the room; Walk holds the mouse, Leave goes back to Start.
        /// </summary>
        void EnterRoomPage()
        {
            roomPage = menus != null && menus.Create != null;
            if (!roomPage) return;
            menus.SetBusy(false);
            menus.InRoom = true;
            menus.RoomCode = room.RoomId;
            menus.MicInRoom(true);
            menus.Send = (type, body) => { if (room == null) return; if (body == null) room.Send(type); else room.Send(type, body); };
            menus.Walk = () =>
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                lockedThisFrame = true;
            };
            menus.Leave = LeaveRoom;
            menus.IsMuted = id => voice != null && voice.IsMuted(id);
            menus.ToggleMute = id => voice != null && voice.ToggleMute(id);
            hud.RoomPage = true;
            pageUp = true;
            menus.Visible = true;
        }

        /// <summary>
        /// Each frame: the page is open unless you are looking around (the mouse held), at a meeting,
        /// on the end screen or at the role reveal (style.css body.looking, .meeting, .ended,
        /// .revealing); it follows the room state either way.
        /// </summary>
        void UpdateRoomPage()
        {
            var s = room.State;
            bool up = Cursor.lockState != CursorLockMode.Locked && night.End == null
                && (s == null || (string.IsNullOrEmpty(s.meeting) && s.stage != "intro"));
            if (up != pageUp || menus.Visible != up)
            {
                pageUp = up;
                menus.Visible = up;
            }
            hud.PageUp = up;
            menus.UpdateRoom(s, room.SessionId, night);
        }

        /// <summary>Leave room (a second click confirmed it): gone at once, the slot freed (no 60 s hold).</summary>
        async void LeaveRoom()
        {
            var r = room;
            LeaveRoomPage(null);
            try { if (r != null) await r.Leave(true); } catch (Exception) { }
        }

        /// <summary>
        /// Out of the room, back to Start (main.ts reloads its page): everything the room made goes,
        /// the hotel waits behind black again, and the reason shows if there is one.
        /// </summary>
        void LeaveRoomPage(string reason)
        {
            if (menus != null) { menus.MicInRoom(false); menus.ShowNight(false); menus.ForgetRoom(); }
            room = null;
            client = null;
            if (voice != null) { voice.Disconnect(); voice = null; }
            if (wheelOpen) { wheelOpen = false; wheelTestKind = null; }
            bagOpen = false;
            bagDragging = -1;
            bag = null;
            heldSent = null;
            heldThingKind = "";
            if (held != null) held.Carry(null);
            hud.Bag = null;
            if (hands.Active) StopHands();
            taskState = "none";
            openStation = null;
            wasMeeting = false;
            flashlightWas = false;
            nightSince = endSince = -1;
            haunting.Reset();
            others.Keep(new HashSet<string>());
            if (me != null) { Destroy(me.Camera.gameObject); me = null; }
            held = null;
            night = null;
            hud = null;
            meetingScreen = null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            MakeMenuCamera();
            roomPage = pageUp = false;
            menus.InRoom = false;
            menus.Visible = true;
            menus.SetBusy(false);
            if (reason != null) menus.ShowError(reason);
            Debug.Log("Back at the start" + (reason != null ? ": " + reason : ""));
        }

        void OnGUI()
        {
            if (tour != null) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 18 };
            if (room == null && menus != null) return;
            if (room == null)
            {
                GUILayout.BeginArea(new Rect(40, 40, 420, 400), GUI.skin.box);
                GUILayout.Label("Haunted Lobby (Unity, step A)", style);
                GUILayout.Label("Server");
                serverUrl = GUILayout.TextField(serverUrl);
                GUILayout.Label("Your name");
                playerName = GUILayout.TextField(playerName, 16);
                GUI.enabled = !busy;
                if (GUILayout.Button("Create a room", GUILayout.Height(32))) Connect(null, null);
                GUILayout.Label("Room code");
                joinCode = GUILayout.TextField(joinCode, 8);
                if (GUILayout.Button("Join", GUILayout.Height(32))) Connect(joinCode, null);
                GUI.enabled = true;
                GUILayout.Label(status);
                GUILayout.EndArea();
                return;
            }
            hud.Draw(room.RoomId);
            if (status != "") GUI.Label(new Rect(16, Screen.height - 70, 900, 30), status, style);
        }

        /// <summary>How long a quit waits for the server to let us go (WantsToQuit).</summary>
        const int LeaveTimeoutMs = 2000;

        /// <summary>
        /// Any quit (the window closed too): leave the room first and wait for it, so the server sees
        /// us go rather than lose us (OnApplicationQuit may end the process at once).
        /// </summary>
        bool WantsToQuit()
        {
            if (room == null || left) return true;
            LeaveThenQuit();
            return false;
        }

        async void LeaveThenQuit()
        {
            left = true;
            try { await Task.WhenAny(room.Leave(), Task.Delay(LeaveTimeoutMs)); } catch (Exception) { }
            Application.Quit();
        }

        void OnApplicationQuit()
        {
            if (voice != null) voice.Disconnect();
            if (room != null && !left) { left = true; room.Leave(); }
            if (soundTest != null) soundTest.SaveRecording();
            // Unity's D3D12 teardown saves its pipeline library (dx12_pso_cache_lib.bin) and crashed
            // doing so (D3D12Core CLibrary::Serialize under ~GfxDeviceD3D12), about one quit in two
            // after a night with others in it. With the game's own work done, the process ends here
            // instead; the cost is that new pipelines are not saved for the next launch.
            // -unityShutdown leaves the teardown to Unity (to show the crash).
            if (!Application.isEditor && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D12
                && Array.IndexOf(Environment.GetCommandLineArgs(), "-unityShutdown") < 0)
            {
                Debug.Log("Quitting: ending the process before Unity's D3D12 teardown");
                TerminateProcess(GetCurrentProcess(), 0);
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool TerminateProcess(IntPtr process, uint exitCode);
    }
}

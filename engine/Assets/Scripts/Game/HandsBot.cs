using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Haunted.Sim;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// Test only (-handsTest): robot hands that do each task the way a player would, so every kind
    /// can be tried unattended. They stand at the station, turn the view onto its real parts, and
    /// press and drag through the same path as the mouse (HandsWork.Press and Move), at speeds a
    /// careful player would use. They read the task's state only to decide what to do next.
    /// </summary>
    public class HandsBot
    {
        const double AIM_RAD_PER_SEC = 1.5, STAND_M = 1.0, KIND_TIMEOUT_SEC = 120;

        public Action<string, Dictionary<string, object>> Send;
        public Action<string> Shot;
        public Func<string> TaskState;
        public HandsWork Hands;
        public LocalPlayer Me;
        public MapInfo Map;
        public Stations Stations;
        public string ShotDir;
        /// <summary>The relic in your hands ("" for none), and a relic's status by id.</summary>
        public Func<string> Carrying;
        /// <summary>Your camera's shots left (the guest's task spends none).</summary>
        public Func<int> Shots;
        public Func<string, string> RelicStatus;
        /// <summary>The relic door (sim x, z) and the axis its wall runs along.</summary>
        [NonSerialized] public double DoorX, DoorZ;
        [NonSerialized] public bool DoorAlongX;
        public readonly List<string> Results = new List<string>();

        double vx, vy;

        static double Dt { get { return Time.deltaTime; } }

        /// <summary>Each frame: the drag the robot hand is making (pixels per second, right and down positive).</summary>
        public void Frame()
        {
            if (Hands.Active && Me.HandDown && (vx != 0 || vy != 0)) Hands.Move(vx * Dt, vy * Dt);
        }

        /// <summary>Do only your own tasks, as they were dealt (a full night), not every station.</summary>
        [NonSerialized] public bool Mine;

        public IEnumerator Run(List<string> ids)
        {
            // A full night (-handsTest mine) keeps the ghost and the clock; the task test stops both.
            if (!Mine)
            {
                Send("debug", new Dictionary<string, object> { { "toggleGhost", true } });
                Send("debug", new Dictionary<string, object> { { "freezeClock", true } });
            }
            // -errandNeed N: a task that may need several of its errand's item (the furnace's coal) needs N tonight.
            var args = Environment.GetCommandLineArgs();
            int needAt = Array.IndexOf(args, "-errandNeed");
            if (needAt >= 0 && needAt + 1 < args.Length) Send("debug", new Dictionary<string, object> { { "errandNeed", int.Parse(args[needAt + 1]) } });
            yield return new WaitForSeconds(1);
            foreach (var id in ids)
            {
                double x, z;
                bool place = !Where(id, out x, out z);
                if (!Mine) Send("debug", new Dictionary<string, object> { { place ? "hideRelicAt" : "giveTask", id } });
                double yaw = Stations.FacingYaw(Map, x, z);
                Send("debug", new Dictionary<string, object> { { "teleport", new Dictionary<string, object> { { "x", x + Math.Sin(yaw) * STAND_M }, { "z", z + Math.Cos(yaw) * STAND_M } } } });
                yield return new WaitForSeconds(1.2f);
                // Face the station (its front looks along yaw, so you look back along it), a little down.
                Me.Yaw = yaw;
                Me.Pitch = -0.35;
                yield return new WaitForSeconds(0.5f);
                Send("use", new Dictionary<string, object> { { "down", true } });
                yield return new WaitForSeconds(0.2f);
                Send("use", new Dictionary<string, object> { { "down", false } });
                double waited = 0;
                while (!Hands.Active && waited < 3) { waited += Dt; yield return null; }
                if (!Hands.Active) { Result(id, "did not open"); continue; }
                var task = Hands.Task;
                foreach (var part in task.Parts.Take(3))
                {
                    var r = part.GetComponent<Renderer>();
                    var mf = part.GetComponent<MeshFilter>();
                    Debug.Log("Part " + part.name + ": active " + part.activeInHierarchy + ", drawn " + (r != null && r.enabled) + ", at " + part.transform.position + ", bounds " + (r != null ? r.bounds.size.ToString() : "-") + ", verts " + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : -1) + ", shader " + (r != null ? r.sharedMaterial.shader.name : "-") + ", colour " + (r != null ? r.sharedMaterial.color.ToString() : "-") + ", queue " + (r != null ? r.sharedMaterial.renderQueue : 0) + ", keywords " + (r != null ? string.Join(" ", r.sharedMaterial.shaderKeywords) : "") + ", layer " + part.layer + ", scale " + part.transform.lossyScale);
                }
                yield return new WaitForSeconds(0.6f);
                Shot(ShotDir + "/" + id + "-open.png");
                double started = Time.realtimeSinceStartupAsDouble;
                var solve = Solve(task);
                while (Time.realtimeSinceStartupAsDouble - started < KIND_TIMEOUT_SEC)
                {
                    // A task stepped away from to fetch what it needs (the furnace's second scuttle) and opened again.
                    if (followTask != null) { task = followTask; followTask = null; }
                    if (!(Hands.Active && Hands.Task == task) && !fetching) break;
                    if (!solve.MoveNext()) { yield return null; continue; }
                    yield return solve.Current;
                }
                Release();
                // Done on this side: the server's answer closes it.
                waited = 0;
                while (Hands.Active && waited < 5) { waited += Dt; yield return null; }
                Result(id, task.Done ? "done in " + (Time.realtimeSinceStartupAsDouble - started).ToString("0.0") + " s" : "NOT done (timed out)");
                yield return new WaitForSeconds(0.8f);
                Shot(ShotDir + "/" + id + "-after.png");
                yield return new WaitForSeconds(0.5f);
                if (!string.IsNullOrEmpty(Carrying())) yield return PlaceRelic(id);
            }
            Debug.Log("Hands test finished: " + string.Join("; ", Results.ToArray()));
        }

        /// <summary>Carries the relic you found to the relic door and holds E to place it there (GDD 10).</summary>
        IEnumerator PlaceRelic(string from)
        {
            string relic = Carrying();
            Shot(ShotDir + "/" + from + "-carrying.png");
            foreach (var side in new[] { 1, -1 })
            {
                double x = DoorX + (DoorAlongX ? 0 : side * 0.9), z = DoorZ + (DoorAlongX ? side * 0.9 : 0);
                Send("debug", new Dictionary<string, object> { { "teleport", new Dictionary<string, object> { { "x", x }, { "z", z } } } });
                yield return new WaitForSeconds(1.2f);
                Send("use", new Dictionary<string, object> { { "down", true } });
                double waited = 0;
                while (RelicStatus(relic) != "placed" && waited < 6) { waited += Dt; yield return null; }
                Send("use", new Dictionary<string, object> { { "down", false } });
                if (RelicStatus(relic) == "placed") break;
            }
            Result(from + " relic " + relic, RelicStatus(relic) == "placed" ? "carried and placed at the relic door" : "NOT placed (status " + RelicStatus(relic) + ")");
            Shot(ShotDir + "/" + from + "-placed.png");
            yield return new WaitForSeconds(0.5f);
        }

        void Result(string id, string what)
        {
            Results.Add(id + " " + what);
            Debug.Log("Hands test: " + id + " " + what);
        }

        /// <summary>Where a task or a place to search is (sim x and z); false for a place.</summary>
        bool Where(string id, out double x, out double z)
        {
            var t = Map.TaskById(id);
            if (t != null) { x = t.At.X; z = t.At.Z; return true; }
            foreach (var s in Map.RelicSpots)
            {
                var list = s.Places ?? new List<MapInfo.Place> { new MapInfo.Place { Id = s.Id, At = s.At } };
                foreach (var p in list) if (p.Id == id) { x = p.At.X; z = p.At.Z; return false; }
            }
            throw new Exception("No task or place " + id);
        }

        // ---------- Hands ----------

        IEnumerator Aim(Vector3 target)
        {
            while (true)
            {
                // As the mouse does, aiming lets go of where the task turned the view.
                Me.LetGoFace();
                var d = (target - Me.Camera.transform.position).normalized;
                double wantYaw = Math.Atan2(-d.x, d.z), wantPitch = Math.Asin(d.y);
                double dy = Math.Atan2(Math.Sin(wantYaw - Me.Yaw), Math.Cos(wantYaw - Me.Yaw)), dp = wantPitch - Me.Pitch;
                double len = Math.Sqrt(dy * dy + dp * dp), step = AIM_RAD_PER_SEC * Dt;
                if (len <= step) { Me.Yaw += dy; Me.Pitch = wantPitch; yield return null; yield break; }
                Me.Yaw += dy / len * step;
                Me.Pitch += dp / len * step;
                yield return null;
            }
        }

        static Vector3 Centre(GameObject g) { return g.GetComponent<Renderer>().bounds.center; }

        void Press() { Me.LetGoFace(); Me.HandDown = Hands.Button(false, true); }
        void Release() { vx = vy = 0; if (Me.HandDown) { Hands.Button(true, false); Me.HandDown = Hands.Button(false, false); } }

        IEnumerator Grab(GameObject part) { yield return Aim(Centre(part)); yield return null; Press(); yield return null; }

        IEnumerator Click(GameObject part)
        {
            yield return Grab(part);
            yield return null;
            Release();
            yield return null;
        }

        IEnumerator Wait(double sec) { yield return new WaitForSeconds((float)sec); }

        /// <summary>A sharp flick down with the button held: strikes a match.</summary>
        IEnumerator Strike()
        {
            Press();
            yield return null;
            Hands.Move(0, 400);
            yield return null;
            Release();
            yield return Wait(0.3);
        }

        IEnumerator Solve(HandsTask task)
        {
            if (task is CandelabraTask) return Candelabra((CandelabraTask)task);
            if (task is LighterLetterTask) return Letter((LighterLetterTask)task);
            if (task is LetterTask) return Letter((LetterTask)task);
            if (task is StoveTask) return Stove((StoveTask)task);
            if (task is ShuttersTask) return Shutters((ShuttersTask)task);
            if (task is PortraitsTask) return Portraits((PortraitsTask)task);
            if (task is WindClockTask) return WindClock((WindClockTask)task);
            if (task is ClockTask) return Clock((ClockTask)task);
            if (task is BoilerTask) return Boiler((BoilerTask)task);
            if (task is RosesTask) return Roses((RosesTask)task);
            if (task is SwitchboardTask) return Switchboard((SwitchboardTask)task);
            if (task is PlugBoardTask) return Plugs((PlugBoardTask)task);
            if (task is NailTrunkTask) return Nails((NailTrunkTask)task);
            if (task is WaterRosesTask) return Roses((WaterRosesTask)task);
            if (task is FurnaceTask) return Furnace((FurnaceTask)task);
            if (task is FusePanelTask) return Fuses((FusePanelTask)task);
            if (task is SafeTask) return Safe((SafeTask)task);
            if (task is GuestTask) return Guest((GuestTask)task);
            if (task is FingerPianoTask) return Finger((FingerPianoTask)task);
            if (task is PalmMirrorTask) return Palm((PalmMirrorTask)task);
            if (task is MirrorTask) return Mirror((MirrorTask)task);
            if (task is TrunkTask) return Trunk((TrunkTask)task);
            if (task is PianoTask) return Piano((PianoTask)task);
            if (task is SheetsTask) return Sheets((SheetsTask)task);
            if (task is CradleTask) return Cradle((CradleTask)task);
            if (task is LockboxTask) return Lockbox((LockboxTask)task);
            if (task is DigTask) return Dig((DigTask)task);
            return Drain((DrainTask)task);
        }

        // ---------- Each task ----------

        IEnumerator Candelabra(CandelabraTask t)
        {
            var tips = t.model.Tips;
            yield return Aim(tips[2].position);
            while (!t.Done)
            {
                if (!t.logic.MatchLit) { yield return Strike(); continue; }
                int i = Array.FindIndex(t.logic.Lit, l => !l);
                if (i < 0) break;
                // The match head hangs just in front of the wick, at the crosshair.
                yield return Aim(tips[i].position);
                double held = 0;
                while (t.logic.MatchLit && !t.logic.Lit[i] && held < 4) { held += Dt; yield return null; }
            }
        }

        /// <summary>The new letter: strike the lighter, then follow the swaying bottom edge.</summary>
        IEnumerator Letter(LighterLetterTask t)
        {
            while (!t.Done)
            {
                yield return Aim(t.model.Bottom.position);
                if (!t.logic.Lit && !t.logic.Caught) yield return Strike();
            }
        }

        IEnumerator Letter(LetterTask t)
        {
            while (!t.Done)
            {
                if (!t.logic.Match.Lit) { yield return Aim(t.model.Bottom.position); yield return Strike(); continue; }
                // Follow the swaying letter's bottom edge.
                yield return Aim(t.model.Bottom.position);
            }
        }

        IEnumerator Stove(StoveTask t)
        {
            for (int i = 0; i < t.model.Knobs.Count; i++)
            {
                if (t.logic.InNotch[i]) continue;
                yield return Grab(t.model.Knobs[i]);
                while (!t.logic.InNotch[i])
                {
                    double a = t.logic.Angle[i];
                    // Fast while far from the off mark, slowly near it so the notch catches.
                    vx = -Math.Sign(a) * (Math.Abs(a) > 25 ? 600 : 160);
                    yield return null;
                }
                Release();
                yield return Wait(0.3);
            }
            while (!t.Done) yield return null;
        }

        IEnumerator Shutters(ShuttersTask t)
        {
            while (!t.Done)
            {
                int i = Array.FindIndex(t.logic.Latched, l => !l);
                yield return Grab(t.model.Panels[i]);
                while (!t.logic.Latched[i])
                {
                    vx = t.logic.Open[i] > 0.02 ? 500 : 60;
                    yield return null;
                }
                Release();
                yield return Wait(0.3);
            }
        }

        IEnumerator Portraits(PortraitsTask t)
        {
            while (!t.Done)
            {
                int i = Array.FindIndex(t.logic.Level, l => !l);
                yield return Grab(t.model.Frames[i]);
                double sign = 1, last = Math.Abs(t.logic.Tilt[i]);
                while (Math.Abs(t.logic.Tilt[i]) > 0.8)
                {
                    vx = -sign * Math.Sign(t.logic.Tilt[i]) * Math.Min(100, 20 + Math.Abs(t.logic.Tilt[i]) * 8);
                    yield return Wait(0.15);
                    double now = Math.Abs(t.logic.Tilt[i]);
                    if (now > last + 0.3) sign = -sign;
                    last = now;
                }
                Release();
                double waited = 0;
                while (!t.logic.Level[i] && waited < 3) { waited += Dt; yield return null; }
            }
        }

        IEnumerator Clock(ClockTask t)
        {
            yield return Grab(t.model.Face);
            while (true)
            {
                double diff = ((t.logic.Target - t.logic.Minutes) % 720 + 720) % 720;
                double gap = Math.Min(diff, 720 - diff);
                if (gap <= 1) break;
                vx = (diff < 360 ? 1 : -1) * (gap > 30 ? 450 : 60);
                yield return null;
            }
            Release();
            while (!t.Done) yield return null;
        }

        readonly bool[] leftClock = new bool[2];

        /// <summary>The new clock: watch the door open and the key come, wind it, set the hands; pictures of each moment.</summary>
        IEnumerator WindClock(WindClockTask t)
        {
            var l = t.logic;
            Debug.Log("Hands test: the clock at " + l.Now + ", door " + l.Door.ToString("0.00") + ", wound " + l.Wound.ToString("0") + ", twist " + l.Twist.ToString("0") + ", minutes " + l.Clock.Minutes.ToString("0"));
            var step = (WindClockLogic.Step)(-1);
            int n = 0, inStep = 0;
            double since = 0;
            System.Action shoot = () => { Debug.Log("Hands test: clock " + n.ToString("00") + " " + l.Now); Shot(ShotDir + "/clock-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + ".png"); };
            bool leave = Environment.CommandLine.Contains("-clockLeave");
            while (!t.Done)
            {
                // -clockLeave: step away half way through a twist, and again half way round with the hands; come back (the next -handsTest id).
                if (leave && (l.Now == WindClockLogic.Step.Wind && l.Twist > 80 && !leftClock[0] || l.Now == WindClockLogic.Step.Set && !leftClock[1] && Clue.Gap(l.Clock.Minutes, l.Clock.Target) < 200))
                {
                    leftClock[l.Now == WindClockLogic.Step.Wind ? 0 : 1] = true;
                    Shot(ShotDir + "/clock-leaving-" + l.Now.ToString().ToLower() + ".png");
                    Debug.Log("Hands test: the clock left at " + l.Now + ", wound " + l.Wound.ToString("0") + ", twist " + l.Twist.ToString("0") + ", minutes " + l.Clock.Minutes.ToString("0"));
                    Release();
                    Send("taskCancel", null);
                    yield return Wait(1);
                    yield break;
                }
                since += Dt;
                // A picture as each step begins and a few through it.
                if (l.Now != step) inStep = 0;
                if (l.Now != step || since > 0.2 && inStep < 8) { step = l.Now; since = 0; inStep++; shoot(); }
                if (l.Now == WindClockLogic.Step.Wind)
                {
                    if (!Me.HandDown) Press();
                    vx = 300;
                }
                else if (l.Now == WindClockLogic.Step.Set)
                {
                    double diff = ((l.Clock.Target - l.Clock.Minutes) % 720 + 720) % 720;
                    double gap = Math.Min(diff, 720 - diff);
                    if (gap <= 1) { Release(); yield return null; continue; }
                    if (!Me.HandDown) Press();
                    vx = (diff < 360 ? 1 : -1) * (gap > 30 ? 450 : 60);
                }
                else Release();
                yield return null;
            }
            Release();
        }

        IEnumerator Boiler(BoilerTask t)
        {
            yield return Grab(t.model.Wheel[0]);
            double mid = (HandsConfig.N("boiler", "safeMin") + HandsConfig.N("boiler", "safeMax")) / 2;
            while (!t.Done)
            {
                // Open the valve while the pressure is high, close it while low; the needle lags.
                double err = t.logic.Pressure - mid;
                vx = Math.Abs(err) < 0.02 ? 0 : Math.Sign(err) * Math.Min(200, Math.Abs(err) * 2000);
                yield return null;
            }
        }

        IEnumerator Roses(RosesTask t)
        {
            var l = t.logic;
            var plan = PlanRoses(l.Jugs, HandsConfig.I("roses", "vaseCap"), l.Target);
            Debug.Log("Roses plan: " + string.Join(", ", plan.Select(a => a.Kind + (a.Jug >= 0 ? " " + a.Jug : "")).ToArray()));
            foreach (var step in plan)
            {
                // step.Jug: the jug that acts (for a pour, the one poured into is in step.Kind's target).
                int from = step.From;
                if (from >= 0 && l.InHand != from)
                {
                    if (l.InHand >= 0) { yield return Click(t.model.Mats[l.InHand]); yield return Settle(l); }
                    yield return Click(t.model.Jugs[from]);
                    yield return Settle(l);
                }
                GameObject target = step.Kind == JugKind.Fill ? t.model.Pump : step.Kind == JugKind.Empty ? t.model.Bucket : step.Kind == JugKind.PourVase ? t.model.Vase : t.model.Jugs[step.Jug];
                yield return Click(target);
                yield return Settle(l);
            }
            if (l.InHand >= 0 && !t.Done) { yield return Click(t.model.Mats[l.InHand]); yield return Settle(l); }
            while (!t.Done) yield return null;
        }

        IEnumerator Settle(RosesLogic l) { yield return null; while (l.Busy > 0) yield return null; yield return Wait(0.15); }

        struct RoseStep { public JugKind Kind; public int From, Jug; }

        /// <summary>The fewest fills, pours and empties that leave exactly target in the vase.</summary>
        static List<RoseStep> PlanRoses(int[] caps, int vaseCap, int target)
        {
            var start = new[] { 0, 0, 0 };
            var seen = new Dictionary<string, KeyValuePair<string, RoseStep>>();
            Func<int[], string> key = s => s[0] + "," + s[1] + "," + s[2];
            var queue = new Queue<int[]>();
            queue.Enqueue(start);
            seen[key(start)] = new KeyValuePair<string, RoseStep>(null, new RoseStep());
            while (queue.Count > 0)
            {
                var s = queue.Dequeue();
                if (s[2] == target)
                {
                    var steps = new List<RoseStep>();
                    for (string k = key(s); seen[k].Key != null; k = seen[k].Key) steps.Add(seen[k].Value);
                    steps.Reverse();
                    return steps;
                }
                var next = new List<KeyValuePair<int[], RoseStep>>();
                for (int j = 0; j < 2; j++)
                {
                    var f = (int[])s.Clone(); f[j] = caps[j];
                    next.Add(new KeyValuePair<int[], RoseStep>(f, new RoseStep { Kind = JugKind.Fill, From = j, Jug = -1 }));
                    var e = (int[])s.Clone(); e[j] = 0;
                    next.Add(new KeyValuePair<int[], RoseStep>(e, new RoseStep { Kind = JugKind.Empty, From = j, Jug = -1 }));
                    int k2 = 1 - j;
                    var p = (int[])s.Clone(); int m = Math.Min(p[j], caps[k2] - p[k2]); p[j] -= m; p[k2] += m;
                    next.Add(new KeyValuePair<int[], RoseStep>(p, new RoseStep { Kind = JugKind.Pour, From = j, Jug = k2 }));
                    var v = (int[])s.Clone(); int mv = Math.Min(v[j], vaseCap - v[2]); v[j] -= mv; v[2] += mv;
                    next.Add(new KeyValuePair<int[], RoseStep>(v, new RoseStep { Kind = JugKind.PourVase, From = j, Jug = -1 }));
                }
                foreach (var n in next)
                {
                    if (seen.ContainsKey(key(n.Key))) continue;
                    seen[key(n.Key)] = new KeyValuePair<string, RoseStep>(key(s), n.Value);
                    queue.Enqueue(n.Key);
                }
            }
            throw new Exception("No way to fill the vase to " + target);
        }

        IEnumerator Switchboard(SwitchboardTask t)
        {
            var l = t.logic;
            for (int i = 0; i < l.Plug.Length; i++)
            {
                if (l.Plugged[i]) continue;
                yield return Grab(t.model.Plugs[i]);
                var socket = t.model.Sockets[l.SocketOf[i]];
                double mPerPx = HandsConfig.N("switchboard", "mPerPx");
                while (!l.Plugged[i])
                {
                    double du = socket.U - l.Plug[i].U, dv = socket.V - l.Plug[i].V, d = Math.Sqrt(du * du + dv * dv);
                    // Towards the socket at a steady pace; once on it, hold still until it seats.
                    double speed = d < 0.01 ? 0 : Math.Min(300, d / mPerPx / Math.Max(Dt, 0.001));
                    vx = d > 0 ? du / d * speed : 0;
                    vy = d > 0 ? -dv / d * speed : 0;
                    yield return null;
                }
                Release();
                yield return Wait(0.3);
            }
        }

        /// <summary>
        /// The new switchboard: waits while the notes go up, then takes each plug to the jack the notes give it, around the
        /// other jacks, and holds it there until it is home; then waits through the calls and the clearing. -plugWrong: the
        /// first plug goes to a wrong jack first (a spark). -plugLeave: steps away once the second plug is home, and comes
        /// back (the next -handsTest id). Pictures as each step begins, a few through it, and through the first plug's way.
        /// </summary>
        IEnumerator Plugs(PlugBoardTask t)
        {
            var l = t.logic;
            int n = 0, inStep = 0;
            double since = 0;
            var step = (PlugBoardLogic.Step)(-1);
            Action<string> shoot = what => { Debug.Log("Hands test: switchboard " + n.ToString("00") + " " + l.Now + " " + what); Shot(ShotDir + "/plug-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            Action look = () =>
            {
                since += Dt;
                if (l.Now != step) inStep = 0;
                if (l.Now != step || since > 0.25 && inStep < 4) { step = l.Now; since = 0; inStep++; shoot(""); }
            };
            bool wrongFirst = Environment.CommandLine.Contains("-plugWrong"), leave = Environment.CommandLine.Contains("-plugLeave");
            Debug.Log("Hands test: the switchboard at " + l.Now + ", lines " + string.Join(",", l.Want.Select(w => (w + 1).ToString()).ToArray()) + ", home " + string.Join(",", l.Home.Select(h => h ? "1" : "0").ToArray()));
            while (l.Now == PlugBoardLogic.Step.FromBag || l.Now == PlugBoardLogic.Step.Clip) { look(); yield return null; }
            var jacks = PlugBoardLogic.Jacks(l.Want.Length * 2);
            double mPerPx = PlugBoardLogic.N("mPerPx");
            for (int i = 0; i < l.Home.Length; i++)
            {
                while (!l.Home[i])
                {
                    while (!l.CanTake(i)) { look(); yield return null; }
                    yield return Aim(t.model.Board.Plugs[i].transform.position);
                    yield return null;
                    Press();
                    yield return null;
                    if (l.Held != i) { Release(); yield return Wait(0.3); continue; }
                    bool firstWay = i == 0 && plugPictures < 1;
                    // A wrong jack first, to see it spark: the low one beside the right one's column.
                    int to = wrongFirst && i == 0 && !sparked ? (l.Want[i] + 1) % jacks.Length : l.Want[i];
                    var target = jacks[to];
                    // Up off the desk below the jacks, along under them, and up between the columns to a top-row jack.
                    var way = new List<FacePoint> { new FacePoint(l.At.U, -0.12) };
                    if (target.V > 0.1)
                    {
                        double side = target.U + PlugBoardLogic.JackGapM / 2;
                        way.Add(new FacePoint(side, -0.12));
                        way.Add(new FacePoint(side, 0.1));
                        way.Add(new FacePoint(target.U, 0.1));
                    }
                    else way.Add(new FacePoint(target.U, -0.12));
                    way.Add(target);
                    double shotAt = 0;
                    int k = 0;
                    while (l.Held == i && l.AtJack < 0 && k < way.Count)
                    {
                        // Waits for the plug to come up and tip over in its hole before carrying it.
                        double du = way[k].U - l.At.U, dv = way[k].V - l.At.V, d = Math.Sqrt(du * du + dv * dv);
                        if (d < 0.006 && k < way.Count - 1) { k++; continue; }
                        double speed = l.Lift < PlugBoard.TipOverShare ? 0 : Math.Min(260, d / mPerPx / Math.Max(Dt, 0.001));
                        vx = d > 1e-6 ? du / d * speed : 0;
                        vy = d > 1e-6 ? -dv / d * speed : 0;
                        shotAt += Dt;
                        if (firstWay && shotAt > 0.2) { shotAt = 0; shoot("carry"); }
                        yield return null;
                    }
                    vx = vy = 0;
                    if (l.Held != i)
                    {
                        // Sparked: the hand starts back and the plug falls; let go and look.
                        sparked = true;
                        for (int f = 0; f < 6; f++) { shoot("spark"); yield return Wait(0.1); }
                        Release();
                        yield return Wait(0.6);
                        continue;
                    }
                    // At its jack: hold still while the hand pushes it home.
                    shoot("touch");
                    double pushShot = 0;
                    while (l.Held == i && !l.Home[i]) { pushShot += Dt; if (firstWay && pushShot > 0.3) { pushShot = 0; shoot("push"); } yield return null; }
                    if (firstWay) plugPictures++;
                    Release();
                    shoot("home");
                    yield return Wait(0.2);
                }
                if (leave && i == 1 && !leftPlugs)
                {
                    leftPlugs = true;
                    Shot(ShotDir + "/plug-leaving.png");
                    Debug.Log("Hands test: the switchboard left with " + l.Home.Count(h => h) + " home");
                    Release();
                    Send("taskCancel", null);
                    yield return Wait(1);
                    yield break;
                }
            }
            while (!t.Done) { look(); yield return null; }
        }
        bool sparked, leftPlugs;

        /// <summary>
        /// The trunk (T13) as a careful player: the nails set, then for each blow lean on the lid, raise the hammer slowly
        /// and flick it down, waiting out each scratch and heave. -trunkCareless: one blow struck into a heave (the nail
        /// bends and is pulled) and one heave let through without leaning (it bursts). -trunkLeave: steps away with one
        /// nail home.
        /// </summary>
        IEnumerator Nails(NailTrunkTask t)
        {
            var l = t.logic;
            int n = 0, inStep = 0;
            double since = 0;
            var step = (NailTrunkLogic.Step)(-1);
            Action<string> shoot = what => { Debug.Log("Hands test: trunk " + n.ToString("00") + " " + l.Now + " " + what + " press " + l.Press.ToString("0.00") + " raise " + l.Raise.ToString("0.00") + " lid " + l.LidM.ToString("0.000")); Shot(ShotDir + "/trunk-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            Action look = () =>
            {
                since += Dt;
                if (l.Now != step) inStep = 0;
                if (l.Now != step || since > 0.35 && inStep < 4) { step = l.Now; since = 0; inStep++; shoot(""); }
            };
            bool careless = Environment.CommandLine.Contains("-trunkCareless"), leave = Environment.CommandLine.Contains("-trunkLeave");
            bool bentOnce = false, burstOnce = false;
            Debug.Log("Hands test: the trunk at " + l.Now + ", driven " + string.Join(",", l.Driven.Select(d => d.ToString("0.00")).ToArray()));
            while (l.Now != NailTrunkLogic.Step.Nail && !t.Done) { look(); yield return null; }
            while (!t.Done)
            {
                if (l.Now != NailTrunkLogic.Step.Nail) { Release(); look(); yield return null; continue; }
                if (leave && !leftTrunk && l.Driven.Count(d => d >= 1) >= 1)
                {
                    leftTrunk = true;
                    Shot(ShotDir + "/trunk-leaving.png");
                    Debug.Log("Hands test: the trunk left with " + l.Driven.Count(d => d >= 1) + " home");
                    Release();
                    Send("taskCancel", null);
                    yield return Wait(1);
                    yield break;
                }
                // Careless once: let a heave come with nobody leaning on the lid.
                if (careless && !burstOnce && l.Warn > 0)
                {
                    Release();
                    while (l.Bursts == 0 && l.Now == NailTrunkLogic.Step.Nail) { look(); yield return null; }
                    burstOnce = true;
                    for (int f = 0; f < 5; f++) { shoot("burst"); yield return Wait(0.12); }
                    continue;
                }
                // A player's own click leaves the view where the task turned it (Press() lets it go, as aiming would).
                if (!Me.HandDown) { Hands.Press(true); Me.HandDown = true; }
                if (l.Press < 0.95) { look(); yield return null; continue; }
                bool intoHeave = careless && burstOnce && !bentOnce;
                // Wait out a scratch and its heave (unless careless: then strike into it).
                if (!intoHeave && (l.Warn > 0 || l.Heave >= 0 || l.NextHeaveIn < 1.2)) { vy = 0; look(); yield return null; continue; }
                if (intoHeave && l.Heave < 0 && l.Warn <= 0) { vy = 0; look(); yield return null; continue; }
                // Raise the hammer steadily, then bring it down with a quick move.
                double raised = 0;
                while (l.Raise < 0.9 && l.Now == NailTrunkLogic.Step.Nail && (intoHeave || l.Heave < 0) && raised < 2) { vy = -110; raised += Dt; look(); yield return null; }
                vy = 0;
                yield return null;
                if (l.Now != NailTrunkLogic.Step.Nail) continue;
                int blows = l.Blows;
                Hands.Move(0, NailTrunkLogic.N("flickPxPerSec") * 2.5 * Dt);
                yield return null;
                if (l.Blows == blows) continue;
                shoot("swing");
                while (l.Blow >= 0) yield return null;
                shoot(intoHeave ? "glance" : "struck");
                if (l.Now == NailTrunkLogic.Step.Pull)
                {
                    bentOnce = true;
                    while (l.Now == NailTrunkLogic.Step.Pull) { look(); yield return null; }
                }
                yield return Wait(0.35);
            }
            Release();
        }
        bool leftTrunk;

        /// <summary>
        /// The roses (T5) as a careful player: the pump worked at an easy pace (about a stroke a second) until the bucket is
        /// full, then each pot watered with the lip held over it, the right button held until the soil is soaked; back to the
        /// pump when the bucket is empty. -rosesClumsy: the bucket drifts about over each pot while it pours and the right
        /// button is let go a second late. -rosesCareless: clumsy, and three quick strokes once primed (it loses its prime)
        /// and the first pot poured on long after it is soaked (it runs over). -rosesLeave: steps away with one pot soaked.
        /// </summary>
        IEnumerator Roses(WaterRosesTask t)
        {
            var l = t.logic;
            int n = 0, inStep = 0;
            double since = 0;
            var step = (WaterRosesLogic.Step)(-1);
            Action<string> shoot = what => { Debug.Log("Hands test: roses " + n.ToString("00") + " " + l.Now + " " + what + " lever " + l.Lever.ToString("0.00") + " water " + l.Water.ToString("0.00") + " u " + l.U.ToString("0.00") + " tilt " + l.Tilt.ToString("0.00") + " flow " + l.Flow.ToString("0.000") + " soak " + string.Join(",", l.Soak.Select(v => v.ToString("0.00")).ToArray())); Shot(ShotDir + "/roses-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            Action look = () =>
            {
                since += Dt;
                if (l.Now != step) inStep = 0;
                if (l.Now != step || since > 0.6 && inStep < 4) { step = l.Now; since = 0; inStep++; shoot(""); }
            };
            bool careless = Environment.CommandLine.Contains("-rosesCareless"), leave = Environment.CommandLine.Contains("-rosesLeave");
            bool clumsy = careless || Environment.CommandLine.Contains("-rosesClumsy");
            bool rushed = false, spilt = false;
            double perPx = WaterRosesLogic.N("leverPerPx"), uPerPx = WaterRosesLogic.N("uPerPx"), need = WaterRosesLogic.N("soakNeed");
            Debug.Log("Hands test: the roses at " + l.Now + ", water " + l.Water.ToString("0.00") + ", soaked " + string.Join(",", l.Soak.Select(v => v.ToString("0.00")).ToArray()));
            while (!t.Done)
            {
                if (l.Now == WaterRosesLogic.Step.Pump)
                {
                    // A player's own click leaves the view where the task turned it.
                    if (!Me.HandDown) Me.HandDown = Hands.Button(false, true);
                    // Quick strokes, once: the pump loses its prime.
                    bool quick = careless && !rushed && l.Primed && l.Water > 0.2;
                    int strokes = quick ? 3 : 1;
                    for (int k = 0; k < strokes && l.Now == WaterRosesLogic.Step.Pump; k++)
                    {
                        double down = quick ? 0.3 : 0.6, up = quick ? 0.25 : 0.5;
                        for (double a = 0; a < down && l.Now == WaterRosesLogic.Step.Pump; a += Dt) { vy = 1.05 / perPx / down; look(); yield return null; }
                        if (quick && k == 1) shoot("rushed");
                        for (double a = 0; a < up && l.Now == WaterRosesLogic.Step.Pump; a += Dt) { vy = -1.05 / perPx / up; look(); yield return null; }
                    }
                    vy = 0;
                    if (quick) rushed = true;
                    // Full: let go of the lever.
                    if (l.Water >= WaterRosesLogic.N("fullAt")) { Release(); shoot("full"); while (l.Now == WaterRosesLogic.Step.Pump) yield return null; }
                    continue;
                }
                if (l.Now != WaterRosesLogic.Step.Pour) { Release(); look(); yield return null; continue; }
                if (leave && !leftRoses && Enumerable.Range(0, l.Soak.Length).Count(l.Soaked) >= 1)
                {
                    leftRoses = true;
                    Shot(ShotDir + "/roses-leaving.png");
                    Debug.Log("Hands test: the roses left with " + Enumerable.Range(0, l.Soak.Length).Count(l.Soaked) + " soaked");
                    Release();
                    Send("taskCancel", null);
                    yield return Wait(1);
                    yield break;
                }
                int pot = Enumerable.Range(0, l.Soak.Length).FirstOrDefault(i => !l.Soaked(i));
                // Clumsy, the lip is a little to one side of the pot's middle.
                double aim = PottingBench.PotU[pot] - PottingBench.AimLeftM + (clumsy ? (pot % 2 == 0 ? 0.03 : -0.03) : 0);
                if (!Me.HandDown) Me.HandDown = Hands.Button(false, true);
                // Carried along to the pot, upright, at an easy pace.
                while (Math.Abs(l.U - aim) > 0.004 && l.Now == WaterRosesLogic.Step.Pour)
                {
                    vx = Math.Sign(aim - l.U) * Math.Min(0.22, Math.Abs(aim - l.U) / Dt) / uPerPx;
                    look();
                    yield return null;
                }
                vx = 0;
                // The left let go, the right held: the bucket tips to its gentle pour until the soil is soaked dark (let go
                // a second late, clumsy; long after, careless, once: it runs over).
                Me.HandDown = Hands.Button(false, false);
                Me.HandDown = Hands.Button(true, true);
                bool rush = careless && !spilt;
                double late = 0, wobble = 0, lateMost = rush ? 2.5 : clumsy ? 1.0 : 0;
                while (l.Now == WaterRosesLogic.Step.Pour && l.Water > 1e-6 && (!l.Soaked(pot) || late < lateMost))
                {
                    if (l.Soaked(pot)) late += Dt;
                    // Clumsy, the hand drifts to and fro over the pot as it pours.
                    wobble += Dt;
                    vx = clumsy ? Math.Cos(wobble * 1.4) * 0.035 / uPerPx : 0;
                    if (rush && l.Spills > 0 && !spilt) { spilt = true; shoot("spill"); }
                    look();
                    yield return null;
                }
                // Righted before moving on.
                Release();
                while (l.Tilt > 0.02 && l.Now == WaterRosesLogic.Step.Pour) { look(); yield return null; }
                shoot(l.Soaked(pot) ? "soaked" : "empty");
            }
            Release();
        }
        bool leftRoses;
        /// <summary>Away fetching what a task needs, and the task opened again on coming back.</summary>
        bool fetching;
        HandsTask followTask;

        /// <summary>
        /// The furnace (T14) as a careful player: the door pulled open by its bar at an easy pace, each scuttle tipped
        /// steadily (the coal sliding in no faster than the fire takes it), the second fetched when the first is burnt (out
        /// of the task, a scuttle picked up, back in), the door pushed shut and the wheel turned hand over hand to the opening
        /// that holds the needle in the green. -furnaceCareless: the first scuttle tipped right over (the fire chokes).
        /// -furnaceLeave: steps away with one burnt.
        /// </summary>
        IEnumerator Furnace(FurnaceTask t)
        {
            var l = t.logic;
            int n = 0, inStep = 0;
            double since = 0;
            var step = (FurnaceLogic.Step)(-1);
            Action<string> shoot = what => { Debug.Log("Hands test: furnace " + n.ToString("00") + " " + l.Now + " " + what + " door " + l.Door.ToString("0.00") + " take " + l.Take.ToString("0.00") + " tilt " + l.Tilt.ToString("0.00") + " coal " + l.Coal.ToString("0.00") + " flow " + l.Flow.ToString("0.000") + " fire " + l.Fire.ToString("0.00") + " fed " + l.Fed + "/" + l.Brought + " wheel " + l.Wheel.ToString("0") + " needle " + l.Needle.ToString("0.00") + " chokes " + l.Chokes + " blowbacks " + l.Blowbacks); Shot(ShotDir + "/furnace-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            Action look = () =>
            {
                since += Dt;
                if (l.Now != step) inStep = 0;
                if (l.Now != step || since > 0.7 && inStep < 4) { step = l.Now; since = 0; inStep++; shoot(""); }
            };
            bool careless = Environment.CommandLine.Contains("-furnaceCareless"), leave = Environment.CommandLine.Contains("-furnaceLeave");
            double still = (1 - (FurnaceLogic.N("safeMin") + FurnaceLogic.N("safeMax")) / 2) / FurnaceLogic.N("ventShare") * FurnaceLogic.N("openDeg");
            Debug.Log("Hands test: the furnace at " + l.Now + ", brought " + l.Brought + ", fed " + l.Fed);
            while (!t.Done)
            {
                switch (l.Now)
                {
                    case FurnaceLogic.Step.Open:
                    case FurnaceLogic.Step.Shut:
                    {
                        bool open = l.Now == FurnaceLogic.Step.Open;
                        var was = l.Now;
                        // The scuttle set down first, then the hand on the bar.
                        while (t.Hint.StartsWith("You set")) { look(); yield return null; }
                        if (!Me.HandDown) { Hands.Press(true); Me.HandDown = true; }
                        while (l.Now == was) { vx = (open ? 1 : -1) * 0.55 / FurnaceLogic.N("doorPerPx"); if (open && l.Door >= FurnaceLogic.N("doorFreeAt")) { vx = 0; Release(); } look(); yield return null; }
                        Release();
                        continue;
                    }
                    case FurnaceLogic.Step.Feed:
                    {
                        bool rush = careless && l.Fed == 0 && l.Chokes == 0;
                        double want = rush ? 1 : FurnaceLogic.N("tiltStart") + (1 - FurnaceLogic.N("tiltStart")) * FurnaceLogic.N("chokeAt") / FurnaceLogic.N("coalPerSec") * 0.75;
                        if (!Me.HandDown) { Hands.Press(true); Me.HandDown = true; }
                        while (l.Now == FurnaceLogic.Step.Feed && l.Coal > 0)
                        {
                            vy = l.Tilt < want - 0.01 ? -(rush ? 0.75 : 0.3) / FurnaceLogic.N("tiltPerPx") : 0;
                            if (rush && l.Chokes > 0) { rush = false; shoot("choked"); want = 0.6; }
                            look();
                            yield return null;
                        }
                        vy = 0;
                        Release();
                        shoot("empty");
                        while (l.Now == FurnaceLogic.Step.Feed) { look(); yield return null; }
                        continue;
                    }
                    case FurnaceLogic.Step.More:
                    {
                        if (leave)
                        {
                            Shot(ShotDir + "/furnace-leaving.png");
                            Debug.Log("Hands test: the furnace left with " + l.Fed + " burnt");
                            Send("taskCancel", null);
                            yield return Wait(1.5);
                            yield break;
                        }
                        // Out to fetch the other scuttle: picked up where you stand, and the furnace opened again.
                        shoot("fetch");
                        fetching = true;
                        Send("taskCancel", null);
                        double w = 0;
                        while (Hands.Active && w < 3) { w += Dt; yield return null; }
                        yield return Wait(0.6);
                        Send("debug", new Dictionary<string, object> { { "spawnItem", "coalScuttle" } });
                        yield return Wait(0.6);
                        Send("use", new Dictionary<string, object> { { "down", true } });
                        yield return Wait(0.2);
                        Send("use", new Dictionary<string, object> { { "down", false } });
                        yield return Wait(1.0);
                        Shot(ShotDir + "/furnace-carrying.png");
                        Send("use", new Dictionary<string, object> { { "down", true } });
                        yield return Wait(0.2);
                        Send("use", new Dictionary<string, object> { { "down", false } });
                        w = 0;
                        while (!Hands.Active && w < 3) { w += Dt; yield return null; }
                        fetching = false;
                        if (!Hands.Active || !(Hands.Task is FurnaceTask)) { Debug.Log("Hands test: the furnace did not open again"); yield break; }
                        followTask = Hands.Task;
                        t = (FurnaceTask)Hands.Task;
                        l = t.logic;
                        yield return Wait(0.3);
                        shoot("back");
                        continue;
                    }
                    case FurnaceLogic.Step.Valve:
                    {
                        if (!Me.HandDown) { Hands.Press(true); Me.HandDown = true; }
                        // Hand over hand to the opening that settles the needle in the green, and held there.
                        double to = l.Fire > 0.95 ? still : still * 0.6;
                        double d = to - l.Wheel;
                        vx = Math.Abs(d) < 2 ? 0 : Math.Sign(d) * Math.Min(70, Math.Abs(d) * 3) / FurnaceLogic.N("wheelDegPerPx");
                        look();
                        yield return null;
                        continue;
                    }
                    default:
                        Release();
                        look();
                        yield return null;
                        continue;
                }
            }
            Release();
        }
        /// <summary>
        /// The power panel (E1), at a slow, natural pace. Careful: the lever pulled down, the burnt fuse (it shows its soot)
        /// drawn and bagged, the spare from the tray pushed home, the lever put up. -fuseClumsy: draws a fuse with the power on
        /// (it arcs), lets the lever go half way (it springs back up), draws a whole one first, steps away once the burnt one
        /// is bagged and comes back (the work is kept), and pushes the new one home with a drifting, late hand.
        /// </summary>
        IEnumerator Fuses(FusePanelTask t)
        {
            var l = t.logic;
            var panel = t.model.Board;
            int n = 0, inStep = 0;
            double since = 0;
            var step = (FusePanelLogic.Step)(-1);
            Action<string> shoot = what => { Debug.Log("Hands test: fuses " + n.ToString("00") + " " + l.Now + " " + what + " lever " + l.Lever.ToString("0.00") + " at " + l.At + " drawn " + string.Join(",", l.Drawn.Select(d => d.ToString("0.00")).ToArray()) + " gone " + string.Join(",", l.Gone.Select(g => g ? "1" : "0").ToArray()) + " tray " + l.InTray + " push " + l.Push.ToString("0.00") + " seated " + l.Seated + " arcs " + l.Arcs); Shot(ShotDir + "/fuses-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            Action look = () =>
            {
                since += Dt;
                if (l.Now != step) inStep = 0;
                if (l.Now != step || since > 0.4 && inStep < 3) { step = l.Now; since = 0; inStep++; shoot(""); }
            };
            bool clumsy = Environment.CommandLine.Contains("-fuseClumsy");
            Func<string, GameObject> part = name => t.Parts.FirstOrDefault(p => p != null && p.activeInHierarchy && p.GetComponent<HandPart>().Name == name);
            double wobble = 0;
            Debug.Log("Hands test: the power panel at " + l.Now + ", burnt fuse " + (l.Blown + 1) + " from the left");
            stuck = 0; while (Going("1", l) && l.Now == FusePanelLogic.Step.Stow) { look(); yield return null; }
            yield return Wait(0.6);

            // Takes hold of a part (aimed at, the button down); false if the hand did not take it.
            Func<string, IEnumerator> take = null;
            bool took = false;
            take = name => TakeHold(part(name), name, ok => took = ok);

            if (clumsy)
            {
                // A fuse drawn with the power still on: it arcs.
                int whole = (l.Blown + 1) % l.Drawn.Length;
                yield return take("fuse:" + whole);
                stuck = 0; while (Going("2", l) && took && l.Arcs == 0 && l.Now == FusePanelLogic.Step.Ready) { vy = 0.6 / FusePanelLogic.N("pullPerPx"); look(); yield return null; }
                vy = 0;
                Release();
                shoot("arced");
                stuck = 0; while (Going("3", l) && l.Arc >= 0) { look(); yield return null; }
                yield return Wait(0.8);
                // The lever pulled half way and let go: it springs back up.
                yield return take("lever");
                stuck = 0; while (Going("4", l) && took && l.Lever > 0.6) { vy = 0.5 / FusePanelLogic.N("leverPerPx"); look(); yield return null; }
                vy = 0;
                Release();
                shoot("lever-let-go");
                yield return Wait(0.7);
            }
            // The lever pulled right down.
            yield return take("lever");
            stuck = 0; while (Going("5", l) && took && l.Lever > 0) { vy = 0.7 / FusePanelLogic.N("leverPerPx"); look(); yield return null; }
            vy = 0;
            Release();
            yield return Wait(0.5);
            // Clumsy, a whole one first (it goes back); then the burnt one.
            var order = clumsy ? new[] { (l.Blown + 2) % l.Drawn.Length, l.Blown } : new[] { l.Blown };
            foreach (int k in order)
            {
                yield return take("fuse:" + k);
                stuck = 0; while (Going("6", l) && took && l.Now == FusePanelLogic.Step.Ready) { vy = (clumsy ? 0.45 : 0.6) / FusePanelLogic.N("pullPerPx"); vx = clumsy ? Math.Sin(wobble += Dt * 7) * 60 : 0; look(); yield return null; }
                vx = vy = 0;
                Release();
                stuck = 0; while (Going("7", l) && l.Now != FusePanelLogic.Step.Ready) { look(); yield return null; }
                yield return Wait(0.5);
            }
            if (!l.Gone[l.Blown]) { Debug.Log("Hands test: the burnt fuse was not bagged"); yield break; }
            if (clumsy)
            {
                // Stepped away and back: the burnt one stays in the bag, the spare in the tray, the lever down.
                shoot("leaving");
                fetching = true;
                Send("taskCancel", null);
                double w = 0;
                stuck = 0; while (Going("8", l) && Hands.Active && w < 3) { w += Dt; yield return null; }
                yield return Wait(1.2);
                Send("use", new Dictionary<string, object> { { "down", true } });
                yield return Wait(0.2);
                Send("use", new Dictionary<string, object> { { "down", false } });
                w = 0;
                stuck = 0; while (Going("9", l) && !Hands.Active && w < 3) { w += Dt; yield return null; }
                fetching = false;
                if (!Hands.Active || !(Hands.Task is FusePanelTask)) { Debug.Log("Hands test: the panel did not open again"); yield break; }
                followTask = Hands.Task;
                t = (FusePanelTask)Hands.Task;
                l = t.logic;
                yield return Wait(0.5);
                shoot("back");
                Debug.Log("Hands test: back at the panel: burnt one gone " + l.Gone[l.Blown] + ", spare in the tray " + l.InTray + ", lever " + l.Lever.ToString("0.00"));
            }
            // The spare from the tray, held at the empty clips and pushed home.
            yield return take("clips");
            stuck = 0; while (Going("10", l) && took && (l.Now == FusePanelLogic.Step.Take || l.Now == FusePanelLogic.Step.Fit) && !l.Seated)
            {
                // Clumsy, the hand waits a moment late and drifts as it pushes.
                vy = l.Now == FusePanelLogic.Step.Fit ? -(clumsy ? 0.35 : 0.5) / FusePanelLogic.N("pushPerPx") : 0;
                vx = clumsy ? Math.Sin(wobble += Dt * 6) * 80 : 0;
                look();
                yield return null;
            }
            vx = vy = 0;
            Release();
            yield return Wait(0.6);
            // The lever put up: the lights come on.
            yield return take("lever");
            stuck = 0; while (Going("11", l) && took && l.Lever < 1) { vy = -0.7 / FusePanelLogic.N("leverPerPx"); look(); yield return null; }
            vy = 0;
            Release();
            stuck = 0; while (Going("12", l) && !t.Done) { look(); yield return null; }
            shoot("lit");
        }

        /// <summary>
        /// The safe (E4), at a slow, natural pace, reading the code as a player reads it off the cards. Careful: right to the
        /// first number, back left to the second, right to the third, the handle down, the door pulled. -safeClumsy: turns
        /// past the second number so the wheels fall loose, dials the third wrong and jams the handle (the ghost hears it),
        /// steps away with two wheels caught and comes back (they stay caught), and turns the handle late with a drifting hand.
        /// </summary>
        /// <summary>
        /// The guest (N7): turned to it, held still until it comes clear, a click; again where it stands next, and behind.
        /// -guestClumsy: a click before it is in focus and one at nothing (both wasted), and a step away and back between
        /// photographs (those taken are kept). -guestNoFilm: your own camera's shots all spent first (the task needs none).
        /// </summary>
        IEnumerator Guest(GuestTask t)
        {
            var l = t.logic;
            int n = 0;
            bool clumsy = Environment.CommandLine.Contains("-guestClumsy");
            Func<int> shots = () => Shots != null ? Shots() : -1;
            Action<string> shoot = what => { Debug.Log("Hands test: guest " + n.ToString("00") + " " + l.Now + " " + what + " lens " + l.Lens.ToString("0.00") + " spot " + l.Spot + " off " + t.OffDeg.ToString("0.0") + " deg at " + t.DistM.ToString("0.00") + " m, focus " + l.Focus.ToString("0.00") + ", shots " + l.Shots + ", flashes " + l.Flashes + ", lunge " + l.Lunge.ToString("0.00") + ", your film " + shots()); Shot(ShotDir + "/guest-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            if (Environment.CommandLine.Contains("-guestNoFilm"))
            {
                for (int i = 0; i < 12 && shots() > 0; i++) { Send("photo", null); yield return Wait(0.3); }
                Debug.Log("Hands test: guest, your film spent: " + shots() + " left");
            }
            int filmAtStart = shots();
            Debug.Log("Hands test: the guest, spots " + t.model.Spots.Count + ", your film " + filmAtStart);
            shoot("raising");
            double w = 0;
            while (l.Lens < 0.5 && w < 2) { w += Dt; yield return null; }
            shoot("half-up");
            w = 0;
            stuck = 0; while (GoingG("g0", l) && l.Now == GuestLogic.Step.Raise && w < 4) { w += Dt; yield return null; }
            yield return Wait(0.3);
            shoot("through");
            Func<Vector3> at = () => t.GuestAt + Vector3.up * GuestTask.ChestM;
            bool wastedEarly = false, wastedAtNothing = false, steppedAway = false;
            while (!l.Done && l.Now != GuestLogic.Step.Lower)
            {
                w = 0;
                // Clumsy, before the last: turned with your back to the bed, so behind you there is no room to stand at
                // its full distance (it stands nearer, clear of it).
                if (clumsy && l.Shots == GuestLogic.ShotsNeeded - 1 && l.Now == GuestLogic.Step.Gone) { Me.LetGoFace(); Me.Yaw = Math.PI; Me.Pitch = 0; }
                stuck = 0; while (GoingG("g1", l) && l.Now == GuestLogic.Step.Gone && w < 4) { w += Dt; yield return null; }
                if (clumsy && !wastedAtNothing)
                {
                    // A click at nothing: the plate is wasted.
                    Me.Yaw += 1.2;
                    yield return Wait(0.6);
                    Press(); yield return null; Release();
                    yield return Wait(0.2);
                    shoot("wasted-nothing");
                    wastedAtNothing = true;
                    yield return Wait(0.6);
                }
                yield return Aim(at());
                shoot(l.Spot < 0 ? "behind" : "found");
                if (clumsy && !wastedEarly)
                {
                    // Too soon: clicked before it came clear.
                    Press(); yield return null; Release();
                    yield return Wait(0.2);
                    shoot("wasted-soon");
                    wastedEarly = true;
                    yield return Wait(0.5);
                }
                w = 0;
                bool half = false;
                stuck = 0;
                while (GoingG("g2", l) && l.Now == GuestLogic.Step.Look && l.Focus < 1 && w < 5)
                {
                    // Held on it (it may come at you, from behind): the view follows it.
                    if (l.Lunge >= 0) { var d = (at() - Me.Camera.transform.position).normalized; Me.Yaw = Math.Atan2(-d.x, d.z); Me.Pitch = Math.Asin(d.y); }
                    else if (t.OffDeg > GuestLogic.N("frameDeg")) yield return Aim(at());
                    if (!half && l.Focus > 0.5) { half = true; shoot("focusing"); }
                    w += Dt;
                    yield return null;
                }
                shoot("focused");
                int before = l.Shots;
                Press(); yield return null; Release();
                yield return Wait(0.05);
                shoot("flash");
                yield return Wait(0.4);
                shoot(l.Shots > before ? "taken" : "missed");
                if (clumsy && !steppedAway && l.Shots == 1)
                {
                    steppedAway = true;
                    int kept = l.Shots;
                    fetching = true;
                    Send("taskCancel", null);
                    w = 0;
                    stuck = 0; while (GoingG("g3", l) && Hands.Active && w < 3) { w += Dt; yield return null; }
                    yield return Wait(1.2);
                    Send("use", new Dictionary<string, object> { { "down", true } });
                    yield return Wait(0.2);
                    Send("use", new Dictionary<string, object> { { "down", false } });
                    w = 0;
                    stuck = 0; while (GoingG("g4", l) && !Hands.Active && w < 3) { w += Dt; yield return null; }
                    fetching = false;
                    if (!Hands.Active || !(Hands.Task is GuestTask)) { Debug.Log("Hands test: the guest did not open again"); yield break; }
                    followTask = Hands.Task;
                    t = (GuestTask)Hands.Task;
                    l = t.logic;
                    shoot("back-raising");
                    Debug.Log("Hands test: back at the guest: photographs kept " + l.Shots + " (were " + kept + ")");
                    w = 0;
                    stuck = 0; while (GoingG("g5", l) && l.Now == GuestLogic.Step.Raise && w < 4) { w += Dt; yield return null; }
                    shoot("back");
                }
            }
            w = 0;
            stuck = 0; while (GoingG("g6", l) && !l.Done && w < 4) { w += Dt; yield return null; }
            Debug.Log("Hands test: guest photographed " + l.Shots + ", flashes " + l.Flashes + ", started back " + l.Start + "; your film " + filmAtStart + " then " + shots());
        }

        /// <summary>A wait at the guest that has gone on too long: says where and how it is, and gives up.</summary>
        bool GoingG(string where, GuestLogic l)
        {
            stuck += Dt;
            if (stuck < 15) return true;
            Debug.Log("Hands test: guest stuck at wait " + where + ": " + l.Now + " spot " + l.Spot + " focus " + l.Focus.ToString("0.00") + " shots " + l.Shots);
            return false;
        }

        IEnumerator Safe(SafeTask t)
        {
            var l = t.logic;
            int n = 0, inStep = 0;
            double since = 0;
            string seen = "";
            Action<string> shoot = what => { Debug.Log("Hands test: safe " + n.ToString("00") + " " + l.Now + " " + what + " dial " + l.Angle.ToString("0.0") + " (" + l.Number + ") wheels " + l.Wheels + " handle " + l.Handle.ToString("0.00") + " door " + l.Door.ToString("0.00") + " ticks " + l.Ticks + " contacts " + l.Contacts + " clunks " + l.Clunks + " spoils " + l.Spoils + " jams " + l.Jams); Shot(ShotDir + "/safe-" + (n++).ToString("00") + "-" + l.Now.ToString().ToLower() + (what != "" ? "-" + what : "") + ".png"); };
            Action look = () =>
            {
                since += Dt;
                string now = l.Now + ":" + l.Wheels;
                if (now != seen) inStep = 0;
                if (now != seen || since > 0.5 && inStep < 3) { seen = now; since = 0; inStep++; shoot(""); }
            };
            bool clumsy = Environment.CommandLine.Contains("-safeClumsy");
            Func<string, GameObject> part = name => t.Parts.FirstOrDefault(p => p != null && p.activeInHierarchy && p.GetComponent<HandPart>().Name == name);
            bool took = false;
            double wobble = 0, step = SafeLogic.StepDeg;
            Debug.Log("Hands test: the safe, code " + string.Join("-", l.Code.Select(c => c.ToString()).ToArray()) + ", cards in " + (t.model.CardRooms != null ? string.Join(", ", t.model.CardRooms) : "nowhere"));
            yield return Wait(0.8);
            // The dial turned (right +1, left -1) to a number, slowing as it comes near, as a player listening for it.
            Func<int, int, double, IEnumerator> dialTo = null;
            dialTo = (way, number, past) => DialTurn(t, part, way, number, past, look, ok => took = ok);
            if (clumsy)
            {
                // Past the second number: turned back, the wheels fall loose.
                yield return dialTo(1, l.Code[0], 0);
                yield return dialTo(-1, l.Code[1], 2.6 * step);
                yield return dialTo(1, (int)Math.Round(l.Angle / step) + 1, 0);
                shoot(l.Spoils > 0 ? "loose" : "not-loose");
                yield return Wait(0.8);
                // The third dialled wrong: the handle jams.
                yield return dialTo(1, l.Code[0], 0);
                yield return dialTo(-1, l.Code[1], 0);
                yield return dialTo(1, l.Code[2], 2.2 * step);
                Release();
                yield return Wait(0.4);
                yield return TakeHold(part("handle"), "handle", ok => took = ok);
                stuck = 0; while (Going("s1", l) && took && l.Jams == 0) { vy = 0.4 / SafeLogic.N("handlePerPx"); look(); yield return null; }
                vy = 0;
                shoot("jam");
                Release();
                yield return Wait(1.2);
                // Two wheels caught, then away and back: they stay caught.
                yield return dialTo(1, l.Code[0], 0);
                yield return dialTo(-1, l.Code[1], 0);
                yield return dialTo(1, (int)Math.Round(l.Angle / step) + 1, 0);
                Release();
                shoot("leaving");
                int wheels = l.Wheels;
                fetching = true;
                Send("taskCancel", null);
                double w = 0;
                stuck = 0; while (Going("s2", l) && Hands.Active && w < 3) { w += Dt; yield return null; }
                yield return Wait(1.2);
                Send("use", new Dictionary<string, object> { { "down", true } });
                yield return Wait(0.2);
                Send("use", new Dictionary<string, object> { { "down", false } });
                w = 0;
                stuck = 0; while (Going("s3", l) && !Hands.Active && w < 3) { w += Dt; yield return null; }
                fetching = false;
                if (!Hands.Active || !(Hands.Task is SafeTask)) { Debug.Log("Hands test: the safe did not open again"); yield break; }
                followTask = Hands.Task;
                t = (SafeTask)Hands.Task;
                l = t.logic;
                yield return Wait(0.6);
                shoot("back");
                Debug.Log("Hands test: back at the safe: wheels caught " + l.Wheels + " (were " + wheels + "), dial " + l.Number);
                yield return dialTo(1, l.Code[2], 0);
            }
            else
            {
                yield return dialTo(1, l.Code[0], 0);
                yield return dialTo(-1, l.Code[1], 0);
                yield return dialTo(1, l.Code[2], 0);
            }
            Release();
            shoot("on-code");
            yield return Wait(0.6);
            // The handle down: the bolts draw; then the door pulled till it swings by itself.
            yield return TakeHold(part("handle"), "handle", ok => took = ok);
            stuck = 0; while (Going("s4", l) && took && (l.Now == SafeLogic.Step.Dial || l.Now == SafeLogic.Step.Door && l.Door < SafeLogic.N("doorFreeAt")))
            {
                vy = (clumsy ? 0.3 : 0.45) / SafeLogic.N(l.Now == SafeLogic.Step.Dial ? "handlePerPx" : "doorPerPx") * (l.Now == SafeLogic.Step.Dial ? 1 : 0.8);
                vx = clumsy ? Math.Sin(wobble += Dt * 6) * 60 : 0;
                look();
                yield return null;
            }
            vx = vy = 0;
            Release();
            stuck = 0; while (Going("s5", l) && !t.Done) { look(); yield return null; }
            yield return Wait(0.4);
            shoot("open");
        }

        /// <summary>Takes the dial (if the hand has not) and turns it `way` to `number` (and `past` degrees beyond it), fast far
        /// off and slowly near, as a player listening for the gate.</summary>
        IEnumerator DialTurn(SafeTask t, Func<string, GameObject> part, int way, int number, double past, Action look, Action<bool> ok)
        {
            var l = t.logic;
            if (!Me.HandDown || Hands.Task != t) { bool took = false; yield return TakeHold(part("dial"), "dial", b => took = b); ok(took); if (!took) yield break; }
            double target = number * SafeLogic.StepDeg;
            // The first such spot that way, at least a few degrees on.
            if (way > 0) { while (target < l.Angle + 3) target += 360; while (target - 360 >= l.Angle + 3) target -= 360; }
            else { while (target > l.Angle - 3) target -= 360; while (target + 360 <= l.Angle - 3) target += 360; }
            target += way * past;
            double degPerPx = SafeLogic.N("degPerPx");
            stuck = 0;
            while (Going("dial", l) && Me.HandDown && (way > 0 ? l.Angle < target - 0.05 : l.Angle > target + 0.05))
            {
                double left = Math.Abs(target - l.Angle);
                double degPerSec = Math.Min(75, Math.Max(10, left * 2.2));
                vx = way * Math.Min(degPerSec, left / Math.Max(Dt, 1e-3)) / degPerPx;
                look();
                yield return null;
            }
            vx = 0;
            yield return Wait(0.35);
        }

        double stuck;
        bool Going(string where, SafeLogic l)
        {
            stuck += Dt;
            if (stuck < 15) return true;
            Debug.Log("Hands test: safe stuck at wait " + where + ": " + l.Now + " held " + (Me.HandDown ? "down" : "up") + " dial " + l.Angle.ToString("0.0") + " wheels " + l.Wheels + " handle " + l.Handle.ToString("0.00") + " door " + l.Door.ToString("0.00"));
            return false;
        }
        /// <summary>A wait at the power panel that has gone on too long: says where and how the panel is, and gives up.</summary>
        bool Going(string where, FusePanelLogic l)
        {
            stuck += Dt;
            if (stuck < 12) return true;
            Debug.Log("Hands test: fuses stuck at wait " + where + ": " + l.Now + " held " + (Me.HandDown ? "down" : "up") + " lever " + l.Lever.ToString("0.00") + " at " + l.At + " arc " + l.Arc.ToString("0.00"));
            return false;
        }

        /// <summary>Aims at a part (its collider's middle) and takes hold; says whether the hand has it.</summary>
        IEnumerator TakeHold(GameObject p, string name, Action<bool> ok)
        {
            if (p == null) { Debug.Log("Hands test: no part " + name); ok(false); yield break; }
            var c = p.GetComponent<Collider>();
            yield return Aim(c != null ? c.bounds.center : p.transform.position);
            yield return null;
            Press();
            yield return null;
            ok(Me.HandDown);
        }

        int plugPictures;

        /// <summary>The palm taken to there, as steadily as a careful player.</summary>
        IEnumerator PalmTo(PalmMirrorTask t, double u, double v, double mPerSec)
        {
            double wantU = t.logic.U, wantV = t.logic.V, mPerPx = HandsConfig.N("wipe", "mPerPx");
            while (!t.logic.Clear && (Math.Abs(t.logic.U - u) > 0.006 || Math.Abs(t.logic.V - v) > 0.006))
            {
                double du = u - wantU, dv = v - wantV, d = Math.Sqrt(du * du + dv * dv), step = Math.Min(d, mPerSec * Dt);
                if (d > 1e-9) { du *= step / d; dv *= step / d; }
                wantU += du;
                wantV += dv;
                Hands.Move(du / mPerPx, -dv / mPerPx);
                yield return null;
            }
        }

        IEnumerator Palm(PalmMirrorTask t)
        {
            var shots = new[] { 0.5, 1.5, 3, 5, 7, 8.2, 8.6, 9, 9.2, 9.4, 9.6, 9.8, 10, 10.2, 10.4, 10.6, 10.8, 11, 11.5, 12, 13, 14 };
            int shot = 0, wrong = 0;
            double wrongAt = -1;
            double began = Time.timeAsDouble;
            void Look(string what = null)
            {
                if (t.Self != null && t.Self.Wrong && wrongAt < 0) wrongAt = Time.timeAsDouble;
                if (wrongAt >= 0 && wrong < 16 && Time.timeAsDouble - wrongAt >= wrong * 0.25) Shot(ShotDir + "/wrong-" + (wrong++).ToString("00") + ".png");
                if (what != null || shot < shots.Length && Time.timeAsDouble - began >= shots[shot]) Shot(ShotDir + "/palm-" + (what ?? shots[shot++].ToString("00.0", System.Globalization.CultureInfo.InvariantCulture)) + ".png");
            }
            yield return Wait(1);
            Look("rest");
            yield return Wait(0.3);
            Press();
            yield return null;
            double w = HandsConfig.N("wipe", "reachXM"), h = HandsConfig.N("wipe", "reachYM"), speed = HandsConfig.N("wipe", "maxMPerSec") * 0.8;
            began = Time.timeAsDouble;
            while (!t.Done)
            {
                for (int i = 0; i <= 5 && !t.logic.Clear; i++)
                    foreach (int side in i % 2 == 0 ? new[] { -1, 1 } : new[] { 1, -1 })
                        for (var to = PalmTo(t, side * w, h - 2 * h * i / 5, speed); to.MoveNext(); Look()) yield return null;
                Look();
                yield return null;
            }
            Release();
        }

        IEnumerator Mirror(MirrorTask t)
        {
            var l = t.logic;
            yield return Grab(t.model.Glass);
            double mPerPx = HandsConfig.N("mirror", "mPerPx");
            while (!t.Done)
            {
                if (l.Cloth == null) { yield return null; continue; }
                // Wipe toward the nearest fogged patch, slowly.
                int best = -1;
                double bestD = double.PositiveInfinity;
                for (int i = 0; i < l.Fog.Length; i++)
                {
                    if (l.Fog[i] == 0) continue;
                    double d = FacePoint.Distance(l.Cell(i), l.Cloth);
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (best < 0) { vx = vy = 0; yield return null; continue; }
                var c = l.Cell(best);
                double du = c.U - l.Cloth.U, dv = c.V - l.Cloth.V, len = Math.Max(1e-6, Math.Sqrt(du * du + dv * dv));
                double speed = Math.Min(220, Math.Max(40, len / mPerPx / 0.2));
                vx = du / len * speed;
                vy = -dv / len * speed;
                yield return null;
            }
        }

        IEnumerator Trunk(TrunkTask t)
        {
            var l = t.logic;
            yield return Grab(t.model.Lid);
            while (!l.Shut) { vy = 120; yield return null; }
            Release();
            for (int i = 0; i < l.Latch.Length; i++)
            {
                if (!l.Shut) yield break; // burst open: the task starts over (the robot tries again next pass)
                yield return Grab(t.model.Latches[i]);
                while (l.Latch[i] < 90 && l.Shut) { vx = 100; yield return null; }
                Release();
            }
            while (!t.Done) yield return null;
        }

        IEnumerator Piano(PianoTask t)
        {
            var l = t.logic;
            while (!t.Done)
            {
                if (l.Listening) { yield return null; continue; }
                int key = l.Tune[l.Step];
                int before = l.Step, round = l.Round;
                yield return Click(t.model.Keys[key]);
                double waited = 0;
                while (l.Step == before && l.Round == round && !l.Listening && waited < 1) { waited += Dt; yield return null; }
                yield return Wait(0.1);
            }
        }

        bool leftPiano;

        /// <summary>A wrong note in the second round (-pianoSour), then the right ones; pictures of each kind of moment.</summary>
        IEnumerator Finger(FingerPianoTask t)
        {
            var l = t.logic;
            bool left = leftPiano;
            leftPiano = true;
            bool carded = false;
            bool sour = Environment.CommandLine.Contains("-pianoSour"), soured = !sour;
            int slow = Environment.CommandLine.Contains("-pianoSlow") ? 6 : 1, shown = 0;
            double listened = 0;
            Debug.Log("Hands test: the piano is at round " + l.Round + ", step " + l.Step);
            yield return Wait(0.3);
            Shot(ShotDir + "/piano-coming.png");
            yield return Wait(0.6);
            while (!t.Done)
            {
                if (l.Listening)
                {
                    listened += Dt;
                    if (l.Showing >= 0 && shown < 2 && listened > 0.5) { shown++; listened = 0; Shot(ShotDir + "/piano-listen" + shown + ".png"); }
                    yield return null;
                    continue;
                }
                if (l.Round == 1 && l.Step == 2 && !left && Environment.CommandLine.Contains("-pianoLeave")) { left = true; Send("taskCancel", null); yield return Wait(1); yield break; }
                if (l.Round == 1 && l.Step == 1 && !carded && Environment.CommandLine.Contains("-pianoCard"))
                {
                    // Just off the card and off the keys: nothing happens. On it: the tune again, and no key pressed.
                    carded = true;
                    int presses = t.model.Presses, wrongs = t.model.Wrongs, notes = t.model.Notes;
                    yield return Aim(Centre(t.model.Card) + t.Board.Root.right * 0.6f);
                    Press(); yield return Wait(0.2); Release(); yield return Wait(0.2);
                    Debug.Log("Hands test: beside the card: presses " + (t.model.Presses - presses) + ", wrongs " + (t.model.Wrongs - wrongs) + ", listening " + l.Listening);
                    yield return Aim(Centre(t.model.Card));
                    yield return null;
                    Shot(ShotDir + "/piano-card.png");
                    Press(); yield return Wait(0.1); Release();
                    bool again = l.Listening;
                    yield return Wait(2.5);
                    Debug.Log("Hands test: on the card: presses " + (t.model.Presses - presses) + ", wrongs " + (t.model.Wrongs - wrongs) + ", listening " + again + ", step " + l.Step + ", notes heard " + (t.model.Notes - notes));
                    continue;
                }
                bool wrong = !soured && l.Round == 1 && l.Step == 2;
                int key = l.Tune[l.Step];
                if (wrong) { soured = true; key = (key + 1) % t.Board.Count; }
                while (Math.Abs(t.Key - key) > 0.12)
                {
                    yield return Aim(t.Board.Spot(key));
                    yield return null;
                    if (t.Done || l.Listening) break;
                }
                if (l.Listening) continue;
                int step = l.Step, round = l.Round;
                string at = round + "-" + step;
                bool pictures = round != 2 && (step < 4) && shown < 20;
                if (pictures) Shot(ShotDir + "/piano-" + at + "-over.png");
                Press();
                yield return Wait(0.07);
                if (pictures) Shot(ShotDir + "/piano-" + at + "-down.png");
                yield return Wait(0.05);
                Release();
                if (wrong) for (int i = 0; i < 6; i++) { Shot(ShotDir + "/piano-sour" + i + ".png"); yield return Wait(0.12); }
                yield return Wait(0.25 * slow);
            }
        }

        IEnumerator Sheets(SheetsTask t)
        {
            var l = t.logic;
            while (!t.Done)
            {
                int folds = l.Folds;
                yield return Grab(t.model.Flap);
                bool toward = l.TowardYou;
                while (l.Folds == folds) { vx = toward ? 0 : -150; vy = toward ? 150 : 0; yield return null; }
                Release();
                yield return Wait(0.4);
            }
        }

        IEnumerator Cradle(CradleTask t)
        {
            var l = t.logic;
            yield return Grab(t.model.Basket);
            while (!t.Done)
            {
                // Push with the swing, gently, only until it swings in the calm band.
                vx = l.Amplitude < 0.2 ? Math.Sign(l.Speed == 0 ? 1 : l.Speed) * 220 : 0;
                yield return null;
            }
        }

        IEnumerator Lockbox(LockboxTask t)
        {
            var l = t.logic;
            yield return Grab(t.model.Dial);
            while (!t.Done)
            {
                // Right for the first pin, left for the next, and so on.
                vx = (l.Set % 2 == 0 ? 1 : -1) * 180;
                yield return null;
            }
        }

        IEnumerator Dig(DigTask t)
        {
            yield return Grab(t.model.Soil);
            while (!t.Done) { vy = 500; yield return null; }
            Release();
            // The server says whether the relic is here; if so, dig on until it is out.
            yield return Wait(1);
            if (t.logic.Found)
            {
                yield return Grab(t.model.Soil);
                while (!t.Done) { vy = 500; yield return null; }
            }
        }

        IEnumerator Drain(DrainTask t)
        {
            var l = t.logic;
            yield return Grab(t.model.Water);
            while (!t.Done)
            {
                if (!l.Gripped)
                {
                    double du = l.Relic.U - l.Hand.U, dv = l.Relic.V - l.Hand.V, d = Math.Sqrt(du * du + dv * dv);
                    double speed = d < 0.01 ? 0 : 90;
                    vx = d > 0 ? du / d * speed : 0;
                    vy = d > 0 ? -dv / d * speed : 0;
                }
                else { vx = 0; vy = -150; }
                yield return null;
            }
        }
    }
}

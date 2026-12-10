using Haunted.Sim;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Haunted.Game
{
    /// <summary>
    /// The sounds a task makes (GDD 9 and 26.5), the browser's audio.ts taskSound recipes worked
    /// out sample by sample into clips once: the same oscillators, noise, filters and envelopes.
    /// Your own play in your ears; others' noisy tasks from where they are (inverse rolloff from 2 m).
    /// </summary>
    public static class TaskSounds
    {
        // audio.ts: the piano's old, slightly sad scale.
        const double PIANO_BASE_HZ = 220;
        static readonly int[] PIANO_SCALE = { 0, 2, 3, 5, 7, 8, 10, 12 };
        const float REF_DISTANCE_M = 2, MAX_DISTANCE_M = 40;

        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        /// <summary>Silence before each made sound (5.3 ms at 48 kHz): see Clip.</summary>
        const int LeadSamples = 256;
        static AudioSource flat;
        static int rate;
        [ThreadStatic] static System.Random noiseDiceOf;
        static System.Random noiseDice { get { return noiseDiceOf ?? (noiseDiceOf = new System.Random(7)); } }

        /// <summary>Which sound a noisy task makes for others (game.ts TASK_NOISES).</summary>
        public static string NoiseOf(string minigame)
        {
            switch (minigame)
            {
                case "cradle": return "cry";
                case "piano": return "badNote";
                case "shutters": return "bang";
                case "dig": return "scrape";
                default: return "badNote";
            }
        }

        /// <summary>
        /// audio.ts MASTER_LEVEL: every game sound (not the voices) goes through it in the browser.
        /// </summary>
        public const float MasterLevel = 0.8f;

        /// <summary>The placed sounds still playing, with their own loudness before the master.</summary>
        static readonly List<KeyValuePair<AudioSource, float>> placed = new List<KeyValuePair<AudioSource, float>>();
        static float level = 1;

        /// <summary>What a game sound is multiplied by now: the master, and the pre-hunt silence.</summary>
        public static float Out { get { return level * MasterLevel; } }

        /// <summary>
        /// How loud the game's own sounds are, 0 to 1: the hunt's warning drops them all to silence
        /// (audio.ts huntWarning). Voices are not touched, as in the browser.
        /// </summary>
        public static float Level
        {
            get { return level; }
            set
            {
                level = value;
                if (flat != null) flat.volume = Out;
                placed.RemoveAll(x => x.Key == null);
                foreach (var x in placed) x.Key.volume = x.Value * Out;
            }
        }

        /// <summary>One of your own sounds at a volume (a heartbeat's strength).</summary>
        public static void PlayScaled(string kind, float volume)
        {
            Play(kind, -1, false);
            flat.PlayOneShot(BothEars(Clip(kind, -1)), volume);
        }

        /// <summary>A sound that loops for as long as it plays, silent until its volume is raised.</summary>
        public static AudioSource Loop(string kind)
        {
            var go = new GameObject("Loop " + kind);
            UnityEngine.Object.DontDestroyOnLoad(go);
            var s = go.AddComponent<AudioSource>();
            s.clip = BothEars(Clip(kind, -1));
            s.loop = true;
            s.spatialBlend = 0;
            s.volume = 0;
            s.Play();
            return s;
        }

        public static void Play(string kind, int pitch = -1) { Play(kind, pitch, true); }

        /// <summary>One of your own sounds, higher or lower and at a volume. One at a time.</summary>
        public static void PlayPitched(string kind, float volume, float pitch)
        {
            if (pitched == null)
            {
                var go = new GameObject("Task sounds pitched");
                UnityEngine.Object.DontDestroyOnLoad(go);
                pitched = go.AddComponent<AudioSource>();
                pitched.spatialBlend = 0;
            }
            pitched.clip = BothEars(Clip(kind, -1));
            pitched.pitch = pitch;
            pitched.volume = volume * Out;
            pitched.Play();
        }
        static AudioSource pitched;

        static void Play(string kind, int pitch, bool sound)
        {
            if (flat == null)
            {
                var go = new GameObject("Task sounds");
                UnityEngine.Object.DontDestroyOnLoad(go);
                flat = go.AddComponent<AudioSource>();
                flat.spatialBlend = 0;
                flat.volume = Out;
            }
            if (sound) flat.PlayOneShot(BothEars(Clip(kind, pitch)), Scare(kind));
        }

        /// <summary>
        /// The jump scares (the hunt sting, a slammed door) go through audio.ts's scare bus: the Options
        /// slider sets their loudness (GDD 23). Every other sound plays at its own level.
        /// </summary>
        static float Scare(string kind)
        {
            return kind == "sting" || kind == "mirrorSting" || kind == "pictureSting" || kind == "slam" ? Options.ScareVolume / 100f : 1;
        }

        /// <summary>
        /// One footstep (audio.ts step): with a place it comes from there (inverse rolloff from 1.5 m,
        /// factor 1.3; a crawl's drag 0.2 m up), without one it is your own, in your ears. delaySec
        /// puts it that far ahead (the phantom steps' spacing).
        /// </summary>
        public static void Step(string kind, Vector3? at, double delaySec = 0, bool friend = false)
        {
            float refM = friend ? friendRefM : STEP_REF_M, rolloff = friend ? friendRolloff : STEP_ROLLOFF;
            // Each step is a little different: one of StepVariants clips made with audio.ts's 0.85-1.15 spread.
            var clip = Clip("step:" + kind + (friend ? "+" : "") + ":" + (FixedStepVariant ? StepVariants / 2 : noiseDice.Next(StepVariants)), -1);
            if (at.HasValue)
            {
                var from = at.Value + Vector3.up * (kind == "crawl" ? 0.2f : 0);
                if (Ears != null && Hrtf.Ready) PlayHrtf(clip, from, delaySec, refM, rolloff);
                else PlayClipAt(clip, from, refM, rolloff, 1, 1, delaySec);
                return;
            }
            Play("", -1, false);
            flat.PlayOneShot(BothEars(clip));
        }

        /// <summary>A sound from a point on the floor (world space); it is heard 1 m up, as the browser's.</summary>
        public static void PlayAt(string kind, Vector3 floor) { PlayAt(kind, floor, REF_DISTANCE_M, 1); }

        /// <summary>Where you hear from (the camera): set each frame by the game.</summary>
        public static Transform Ears;

        static readonly Dictionary<AudioClip, float[]> monoData = new Dictionary<AudioClip, float[]>();

        /// <summary>
        /// A step through the browser's HRTF panner (Hrtf): heard from where it is, at the panner's
        /// distance gain (inverse from 1.5 m, factor 1.3), as a stereo sound in your ears.
        /// </summary>
        static void PlayHrtf(AudioClip clip, Vector3 at, double delaySec, float refM, float rolloff)
        {
            if (!monoData.TryGetValue(clip, out var mono))
            {
                mono = new float[clip.samples];
                clip.GetData(mono, 0);
                monoData[clip] = mono;
            }
            var d = at - Ears.position;
            Hrtf.Angles(d, Ears.forward, out float azimuth, out float elevation);
            float dist = d.magnitude;
            float gain = refM / (refM + rolloff * (Mathf.Max(dist, refM) - refM));
            var heard = Hrtf.Render(mono, clip.name, azimuth, elevation);
            var go = new GameObject("Step " + clip.name);
            var s = go.AddComponent<AudioSource>();
            s.clip = heard;
            s.spatialBlend = 0;
            s.volume = gain * Out;
            placed.Add(new KeyValuePair<AudioSource, float>(s, gain));
            if (delaySec > 0) s.PlayScheduled(AudioSettings.dspTime + delaySec);
            else s.Play();
            float life = (float)delaySec + heard.length + 0.1f;
            UnityEngine.Object.Destroy(go, life);
            UnityEngine.Object.Destroy(heard, life + 0.1f);
        }

        /// <summary>A sound from a point (world space), lifted by up metres, with inverse rolloff from refM.</summary>
        public static void PlayAt(string kind, Vector3 floor, float refM, float up)
        {
            PlayClipAt(Clip(kind, -1), floor + Vector3.up * up, refM, 1, Scare(kind), 1, 0);
        }

        /// <summary>A sound as it is played, to be measured (SoundCheck).</summary>
        public static float[] Samples(string kind, int pitch)
        {
            var clip = Clip(kind, pitch);
            var b = new float[clip.samples];
            clip.GetData(b, 0);
            return b;
        }

        /// <summary>A note of a piano there.</summary>
        public static void PlayNoteAt(string kind, int pitch, Vector3 at, float refM) { PlayClipAt(Clip(kind, pitch), at, refM, 1, 1, 1, 0); }

        /// <summary>
        /// A clip from a point (world space), as a Web Audio panner with the "inverse" distance model
        /// gives it: refM / (refM + rolloff * (max(d, refM) - refM)). volume is its own loudness
        /// (before the master), pitch its playback rate.
        /// </summary>
        public static void PlayClipAt(AudioClip clip, Vector3 at, float refM, float rolloff, float volume, float pitch, double delaySec)
        {
            var go = new GameObject("Sound " + clip.name);
            go.transform.position = at;
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.spatialBlend = 1;
            s.dopplerLevel = 0;
            s.spread = 0;
            s.rolloffMode = AudioRolloffMode.Custom;
            s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff(refM, rolloff));
            s.maxDistance = MAX_DISTANCE_M;
            s.pitch = pitch;
            s.volume = volume * Out;
            placed.Add(new KeyValuePair<AudioSource, float>(s, volume));
            if (delaySec > 0) s.PlayScheduled(AudioSettings.dspTime + delaySec);
            else s.Play();
            UnityEngine.Object.Destroy(go, (float)delaySec + clip.length / Mathf.Max(0.01f, pitch) + 0.1f);
        }

        static readonly Dictionary<long, AnimationCurve> curves = new Dictionary<long, AnimationCurve>();

        /// <summary>Web Audio's inverse distance model as a Unity rolloff curve (out to MAX_DISTANCE_M, then held).</summary>
        static AnimationCurve Rolloff(float refM, float rolloff)
        {
            long key = ((long)Mathf.RoundToInt(refM * 1000) << 32) | (uint)Mathf.RoundToInt(rolloff * 1000);
            if (curves.TryGetValue(key, out var curve)) return curve;
            curve = new AnimationCurve();
            for (float d = 0; d <= MAX_DISTANCE_M; d += 0.25f)
                curve.AddKey(d / MAX_DISTANCE_M, refM / (refM + rolloff * (Mathf.Max(d, refM) - refM)));
            curves[key] = curve;
            return curve;
        }

        static readonly Dictionary<AudioClip, AudioClip> bothEars = new Dictionary<AudioClip, AudioClip>();

        /// <summary>
        /// A mono clip as two channels. The browser plays a mono sound into both ears at full level;
        /// Unity plays a mono clip in 2D at -3 dB each side (measured: the ambience 3.1 dB under), so
        /// the sounds in your ears are given to it as stereo.
        /// </summary>
        public static AudioClip BothEars(AudioClip mono)
        {
            if (mono.channels != 1) return mono;
            if (bothEars.TryGetValue(mono, out var stereo)) return stereo;
            var data = new float[mono.samples];
            mono.GetData(data, 0);
            var two = new float[data.Length * 2];
            for (int i = 0; i < data.Length; i++) two[i * 2] = two[i * 2 + 1] = data[i];
            stereo = AudioClip.Create(mono.name + " (both ears)", mono.samples, 2, mono.frequency, false);
            stereo.SetData(two, 0);
            bothEars[mono] = stereo;
            return stereo;
        }

        /// <summary>
        /// A hammered string: a knock of the hammer, then partials a little wide of the octave as a stiff string's
        /// are, the high ones gone first. Two strings to a note, apart by less each tune played back (0 to 3).
        /// </summary>
        static double[] Piano(double step, int round)
        {
            double f = PIANO_BASE_HZ * Math.Pow(2, step / 12.0), cents = new[] { 11, 7, 4, 1.2 }[round];
            var b = New(1.9);
            for (int s = 0; s < 2; s++)
                for (int n = 1; n <= 9; n++)
                {
                    double at = f * n * Math.Sqrt(1 + 0.0005 * n * n) * Math.Pow(2, (s == 0 ? -cents : cents) / 2400);
                    if (at > rate * 0.45) break;
                    double level = 0.105 * Math.Pow(n, -1.25) * (1 - 0.35 * (n % 7 == 0 ? 1 : 0)), len = 1.8 / (1 + 0.32 * (n - 1));
                    Osc(b, Wave.Sine, Fixed(at), Tone(level, len, 0), 0, Math.Min(1.9, len + 0.02));
                }
            Noise(b, Filter.BandPass, Fixed(Math.Min(2600, f * 6)), 1.2, Tone(0.16, 0.03, 0), 0, 0.04);
            Noise(b, Filter.LowPass, Fixed(180), 1, Tone(0.22, 0.05, 0), 0, 0.07);
            // The strings take the blow over a few milliseconds.
            int rise = (int)(0.003 * rate);
            for (int n = 0; n < rise; n++) b[n] *= n / (double)rise;
            return b;
        }

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double[]> ready = new System.Collections.Concurrent.ConcurrentDictionary<string, double[]>();
        static bool pianoWarm;

        /// <summary>The new piano's notes are made ahead, beside the game: each takes longer to make than a frame.</summary>
        public static void WarmPiano()
        {
            if (pianoWarm) return;
            pianoWarm = true;
            if (rate == 0) rate = AudioSettings.outputSampleRate;
            new System.Threading.Thread(() =>
            {
                foreach (var kind in new[] { "piano0", "piano1", "sourPiano", "piano2", "piano3" })
                    foreach (int step in PIANO_SCALE)
                        ready[kind + ":" + step] = Make(kind, step);
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Piano notes" }.Start();
        }

        static AudioClip Clip(string kind, int pitch)
        {
            if (kind != "note" && kind != "sourPiano" && !kind.StartsWith("piano", StringComparison.Ordinal)) pitch = 0;
            int step = PIANO_SCALE[Math.Max(0, pitch) % PIANO_SCALE.Length];
            string key = kind.StartsWith("step:", StringComparison.Ordinal) ? kind : kind + ":" + step;
            AudioClip clip;
            if (clips.TryGetValue(key, out clip)) return clip;
            if (rate == 0) rate = AudioSettings.outputSampleRate;
            double[] buf;
            if (!ready.TryRemove(key, out buf)) buf = kind.StartsWith("step:", StringComparison.Ordinal) ? MakeStep(kind) : Make(kind, step);
            // Unity fades every sound in over its first 64 samples or so (against clicks), which ate a
            // third of a tick (its loudness is in its first millisecond); a short silence takes the fade.
            // Not for the loop, which would then have a gap.
            int lead = kind == "pulse" || kind == "rub" ? 0 : LeadSamples;
            clip = AudioClip.Create(key, buf.Length + lead, 1, rate, false);
            var data = new float[buf.Length + lead];
            for (int i = 0; i < buf.Length; i++) data[lead + i] = (float)Math.Max(-1, Math.Min(1, buf[i]));
            clip.SetData(data, 0);
            clips[key] = clip;
            return clip;
        }

        // ---------- Footsteps (audio.ts STEP_SOUNDS and step) ----------

        const float STEP_REF_M = 1.5f, STEP_ROLLOFF = 1.3f;
        /// <summary>A friend's step (config house.friendSteps): at a friend's distance, as loud as your own, it was lost under the house.</summary>
        static double friendGain = 1, friendCrouchGain = 1;
        static float friendRefM = STEP_REF_M, friendRolloff = STEP_ROLLOFF;

        public static void FriendSteps(object c)
        {
            friendGain = Json.Num(c, "gain");
            friendCrouchGain = Json.Num(c, "crouchGain");
            friendRefM = (float)Json.Num(c, "refM");
            friendRolloff = (float)Json.Num(c, "rolloff");
        }

        /// <summary>How many slightly different clips each kind of step has (audio.ts varies every step); odd, so the middle one is unvaried.</summary>
        const int StepVariants = 9;
        /// <summary>Test aid (-soundTest): every step the unvaried middle clip, as the browser's with Math.random at 0.5.</summary>
        public static bool FixedStepVariant;

        /// <summary>
        /// audio.ts STEP_SOUNDS: gain, the low body's pitch (thudHz) and share (thudMix), the tap's
        /// band (noiseHz, q) and length. Player steps are mostly tap, above the heartbeat; the
        /// ghost's are heavy stomps.
        /// </summary>
        static readonly Dictionary<string, double[]> StepSounds = new Dictionary<string, double[]>
        {
            { "walk", new[] { 0.3, 130, 0.25, 1100, 1.4, 0.06 } },
            { "run", new[] { 0.4, 140, 0.3, 1300, 1.2, 0.05 } },
            { "crouch", new[] { 0.08, 120, 0.2, 1000, 1.4, 0.05 } },
            { "crawl", new[] { 0.14, 90, 0.1, 600, 0.7, 0.28 } },
            { "ghost", new[] { 0.9, 45, 0.6, 260, 0.9, 0.22 } },
        };

        /// <summary>"step:kind:n": the step at the n-th of StepVariants spreads between 0.85 and 1.15.</summary>
        static double[] MakeStep(string key)
        {
            var parts = key.Split(':');
            string kind = parts[1].TrimEnd('+');
            var p = StepSounds[kind];
            double gain = p[0] * (kind == parts[1] ? 1 : kind == "crouch" ? friendCrouchGain : friendGain), thudHz = p[1], thudMix = p[2], noiseHz = p[3], q = p[4], sec = p[5];
            double vary = 0.85 + 0.3 * (int.Parse(parts[2]) + 0.5) / StepVariants;
            var b = New(sec * 2);
            // The body: a short sine that drops in pitch.
            double body = gain * thudMix * vary;
            Osc(b, Wave.Sine, Exp(thudHz * vary, thudHz * 0.6, 0, sec), t => t < 0.006 ? ExpAt(0.0001, body, 0, 0.006, t) : ExpAt(body, 0.0001, 0.006, sec * 1.6, t), 0, sec * 2);
            // The tap: band-passed noise, like a shoe on old boards, driven harder for what the band-pass keeps.
            double tap = gain * (1 - thudMix) * 1.6 * vary;
            Noise(b, Filter.BandPass, Fixed(noiseHz * vary), q, t => t < 0.004 ? ExpAt(0.0001, tap, 0, 0.004, t) : ExpAt(tap, 0.0001, 0.004, sec, t), 0, sec + 0.05);
            return b;
        }

        // ---------- The recipes (audio.ts taskSound) ----------

        static double[] Make(string kind, int step)
        {
            switch (kind)
            {
                case "strike": { var b = New(0.25); Noise(b, Filter.BandPass, Fixed(3000), 1, Tone(0.3, 0.25, 0), 0, 0.25); return b; }
                case "fizz": { var b = New(0.4); Noise(b, Filter.HighPass, Fixed(5000), Math.Pow(10, 1 / 20.0), Tone(0.12, 0.4, 0), 0, 0.4); return b; }
                // The lighter (GDD 26.18): its lid clinking open and shut, the flint, the flame's puff.
                case "lid":
                {
                    var b = New(0.22);
                    Noise(b, Filter.BandPass, Fixed(4200), 3, Tone(0.5, 0.02, 0), 0, 0.02);
                    Osc(b, Wave.Sine, Fixed(5230), Tone(0.11, 0.16, 0.004), 0.004, 0.18);
                    Osc(b, Wave.Sine, Fixed(7410), Tone(0.06, 0.1, 0.004), 0.004, 0.12);
                    Osc(b, Wave.Triangle, Fixed(2950), Tone(0.07, 0.06, 0.03), 0.03, 0.12);
                    return b;
                }
                case "lidShut":
                {
                    var b = New(0.2);
                    Noise(b, Filter.BandPass, Fixed(2600), 2, Tone(0.7, 0.035, 0), 0, 0.04);
                    Osc(b, Wave.Triangle, Exp(1500, 700, 0, 0.05), Tone(0.22, 0.06, 0), 0, 0.07);
                    Osc(b, Wave.Sine, Fixed(4480), Tone(0.06, 0.12, 0.004), 0.004, 0.14);
                    return b;
                }
                case "flint":
                {
                    var b = New(0.16);
                    for (int i = 0; i < 6; i++) Noise(b, Filter.BandPass, Fixed(4200 + i * 420), 2, Tone(0.34 - i * 0.03, 0.02, i * 0.013), i * 0.013, i * 0.013 + 0.02);
                    return b;
                }
                case "flare":
                {
                    var b = New(0.5);
                    Noise(b, Filter.BandPass, Exp(520, 180, 0.06, 0.45), 0.8, t => t < 0.12 ? ExpAt(0.0001, 0.34, 0.06, 0.12, t) : ExpAt(0.34, 0.0001, 0.12, 0.45, t), 0.06, 0.45);
                    return b;
                }
                case "catch":
                {
                    // Paper catching and burning away: a puff, a low breath of fire, and dry crackles.
                    var b = New(5);
                    Noise(b, Filter.BandPass, Exp(700, 260, 0, 0.6), 0.7, t => t < 0.12 ? ExpAt(0.0001, 0.5, 0, 0.12, t) : ExpAt(0.5, 0.0001, 0.12, 0.7, t), 0, 0.7);
                    Noise(b, Filter.BandPass, Fixed(240), 0.6, t => t < 0.5 ? ExpAt(0.0001, 0.2, 0.1, 0.5, t) : ExpAt(0.2, 0.0001, 3, 4.6, Math.Max(3, t)), 0.1, 4.6);
                    var dice = new System.Random(11);
                    for (int i = 0; i < 46; i++)
                    {
                        double at = 0.2 + dice.NextDouble() * 4.1, loud = 0.1 + 0.22 * dice.NextDouble() * dice.NextDouble();
                        Noise(b, Filter.BandPass, Fixed(1600 + 3800 * dice.NextDouble()), 2.5, Tone(loud, 0.018, at), at, at + 0.02);
                    }
                    return b;
                }
                // The mirror (GDD 26.18): a wet palm on glass, laid on, rubbing (a loop) and squeaking; one laid on from the other side; and what comes of it.
                case "palmOn":
                {
                    var b = New(0.16);
                    Noise(b, Filter.LowPass, Exp(900, 300, 0, 0.12), 0.8, Tone(0.5, 0.12, 0), 0, 0.14);
                    Noise(b, Filter.BandPass, Fixed(2400), 1.2, Tone(0.08, 0.08, 0.01), 0.01, 0.1);
                    return b;
                }
                case "rub":
                {
                    // Longer than it is, and its end faded into its start: no seam.
                    var b = New(1.8);
                    Noise(b, Filter.BandPass, t => 620 + 90 * Math.Sin(2 * Math.PI * 1.5 * t), 0.7, t => 0.5, 0, 1.8);
                    Noise(b, Filter.BandPass, Fixed(2300), 1.4, t => 0.12, 0, 1.8);
                    int over = (int)(0.3 * rate), len = b.Length - over;
                    var loop = new double[len];
                    for (int i = 0; i < len; i++)
                    {
                        double k = i < over ? i / (double)over : 1;
                        loop[i] = b[i] * Math.Sqrt(k) + (i < over ? b[len + i] * Math.Sqrt(1 - k) : 0);
                    }
                    return loop;
                }
                case "squeak":
                {
                    // Skin that sticks and slips: a thin tone bent up and down, broken up.
                    var b = New(0.22);
                    Func<double, double> bend = t => 1150 + 420 * Math.Sin(Math.PI * Math.Min(1, t / 0.18));
                    Func<double, double> loud = t => (t < 0.02 ? t / 0.02 : Math.Max(0, 1 - (t - 0.02) / 0.17)) * (0.65 + 0.35 * Math.Sin(2 * Math.PI * 74 * t));
                    Osc(b, Wave.Triangle, bend, t => 0.09 * loud(t), 0, 0.2);
                    Osc(b, Wave.Sine, t => bend(t) * 2.02, t => 0.03 * loud(t), 0, 0.2);
                    Noise(b, Filter.BandPass, bend, 4, t => 0.12 * loud(t), 0, 0.2);
                    return b;
                }
                case "glassPalm":
                {
                    var b = New(0.7);
                    Noise(b, Filter.LowPass, Exp(420, 120, 0, 0.2), 1, Tone(0.9, 0.22, 0), 0, 0.24);
                    Osc(b, Wave.Sine, Exp(96, 60, 0, 0.3), Tone(0.5, 0.35, 0), 0, 0.4);
                    Osc(b, Wave.Sine, Fixed(1870), Tone(0.03, 0.6, 0.01), 0.01, 0.65);
                    return b;
                }
                case "pictureSting":
                {
                    // A portrait's face leaping out (tasks-v2 step 6): canvas torn, a rush of breath and a shriek of
                    // close, grinding tones falling away; a thump under it. Nothing of the hunt's or the mirror's.
                    var b = New(1.4);
                    Noise(b, Filter.BandPass, Exp(700, 4200, 0, 0.12), 1.4, Tone(1.0, 0.25, 0.002), 0, 0.3);
                    Noise(b, Filter.HighPass, Exp(2500, 900, 0.03, 0.9), 0.8, Tone(0.45, 0.9, 0.03), 0.02, 1.0);
                    Osc(b, Wave.Sine, Exp(90, 40, 0, 0.5), Tone(0.9, 0.5, 0), 0, 0.6);
                    foreach (var f in new double[] { 880, 932, 1397, 1480 }) Osc(b, Wave.Saw, Exp(f, f * 0.7, 0.02, 1.2), Tone(0.05, 1.0, 0.01), 0.02, 1.3);
                    return b;
                }
                case "mirrorSting":
                {
                    // A hand's blow on the glass, its ring, and a breath torn in: nothing of the hunt's.
                    var b = New(1.6);
                    Noise(b, Filter.LowPass, Exp(900, 110, 0, 0.3), 0.9, Tone(1.3, 0.35, 0), 0, 0.4);
                    Osc(b, Wave.Sine, Exp(72, 38, 0, 0.6), Tone(0.8, 0.7, 0), 0, 0.8);
                    foreach (var f in new double[] { 1244, 1319, 1865, 2794 }) Osc(b, Wave.Sine, Exp(f, f * 0.985, 0, 1.4), Tone(0.09, 1.4, 0.005), 0.005, 1.5);
                    Noise(b, Filter.BandPass, Exp(900, 3400, 0.02, 0.5), 2.2, t => t < 0.3 ? ExpAt(0.02, 0.7, 0.02, 0.3, t) : ExpAt(0.7, 0.0001, 0.3, 0.8, t), 0.02, 0.8);
                    return b;
                }
                // The new clock (GDD 26.18): its hood's door creaking on its hinge and shutting, the key going in, the
                // ratchet's click under the key, the spring wound tight, and the clock striking once as it starts.
                case "clockDoor":
                {
                    var b = New(0.75);
                    Func<double, double> bend = t => 430 + 260 * Math.Sin(Math.PI * Math.Min(1, t / 0.6)) + 40 * Math.Sin(2 * Math.PI * 9 * t);
                    Func<double, double> loud = t => (t < 0.06 ? t / 0.06 : Math.Max(0, 1 - (t - 0.06) / 0.66)) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 23 * t));
                    Osc(b, Wave.Triangle, bend, t => 0.05 * loud(t), 0, 0.72);
                    Noise(b, Filter.BandPass, t => bend(t) * 1.5, 5, t => 0.1 * loud(t), 0, 0.72);
                    return b;
                }
                case "clockShut":
                {
                    var b = New(0.3);
                    Noise(b, Filter.LowPass, Exp(700, 250, 0, 0.06), 0.8, Tone(0.6, 0.06, 0), 0, 0.08);
                    Osc(b, Wave.Sine, Fixed(3120), Tone(0.05, 0.16, 0.01), 0.01, 0.2);
                    Osc(b, Wave.Sine, Fixed(4710), Tone(0.03, 0.12, 0.012), 0.012, 0.16);
                    return b;
                }
                case "keyIn":
                {
                    var b = New(0.22);
                    Noise(b, Filter.BandPass, Exp(2600, 3800, 0, 0.12), 2, t => 0.1 * Math.Min(1, t / 0.02), 0, 0.12);
                    Osc(b, Wave.Triangle, Exp(1300, 800, 0.12, 0.17), Tone(0.22, 0.05, 0.12), 0.12, 0.19);
                    Noise(b, Filter.BandPass, Fixed(3400), 3, Tone(0.4, 0.012, 0.12), 0.12, 0.14);
                    return b;
                }
                case "ratchet":
                {
                    var b = New(0.06);
                    Noise(b, Filter.BandPass, Fixed(3600), 3, Tone(0.55, 0.012, 0), 0, 0.015);
                    Osc(b, Wave.Sine, Fixed(2350), Tone(0.08, 0.035, 0.002), 0.002, 0.045);
                    return b;
                }
                case "wound":
                {
                    var b = New(0.2);
                    Noise(b, Filter.BandPass, Fixed(2200), 2, Tone(0.6, 0.02, 0), 0, 0.03);
                    Osc(b, Wave.Triangle, Exp(760, 520, 0, 0.1), Tone(0.25, 0.1, 0), 0, 0.12);
                    return b;
                }
                // The roses watered (T5, GDD 26.18).
                case "bucketDown":
                {
                    // A zinc bucket set down on the boards: a hollow thump and the bail's wire rattling down.
                    var b = New(0.6);
                    Osc(b, Wave.Sine, Exp(170, 110, 0, 0.15), Tone(0.3, 0.2, 0), 0, 0.22);
                    Noise(b, Filter.BandPass, Fixed(900), 2.5, Tone(0.12, 0.12, 0), 0, 0.14);
                    Osc(b, Wave.Triangle, Fixed(2400), Tone(0.05, 0.25, 0.12), 0.12, 0.4);
                    Noise(b, Filter.HighPass, Fixed(3500), 1, t => 0.03 * Math.Max(0, 1 - (t - 0.14) / 0.3) * (0.5 + 0.5 * Math.Sin(2 * Math.PI * 31 * t)), 0.14, 0.45);
                    return b;
                }
                case "bucketUp":
                {
                    // Lifted by its bail: the wire creaks in its ears and the water slops against the zinc.
                    var b = New(0.7);
                    Noise(b, Filter.BandPass, Exp(2600, 3200, 0, 0.2), 8, Tone(0.05, 0.2, 0), 0, 0.22);
                    Noise(b, Filter.LowPass, Exp(700, 400, 0.15, 0.6), 1.2, t => 0.1 * Math.Sin(Math.PI * Math.Min(1, (t - 0.15) / 0.45)) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 5 * t)), 0.15, 0.6);
                    return b;
                }
                case "pumpLever":
                {
                    // The lever coming back up: iron on iron at the pivot, a dry squeak.
                    var b = New(0.3);
                    Noise(b, Filter.BandPass, Exp(1400, 2100, 0, 0.2), 10, t => 0.05 * Math.Sin(Math.PI * Math.Min(1, t / 0.22)), 0, 0.22);
                    Osc(b, Wave.Triangle, Fixed(820), Tone(0.04, 0.08, 0.2), 0.2, 0.28);
                    return b;
                }
                case "pumpCough":
                {
                    // Not yet primed: air sucked up the pipe, a wet gurgle and a gasp from the spout.
                    var b = New(0.7);
                    Noise(b, Filter.LowPass, Exp(300, 900, 0, 0.3), 1.5, t => 0.14 * Math.Min(1, t / 0.05) * Math.Max(0, 1 - t / 0.35) * (0.5 + 0.5 * Math.Sin(2 * Math.PI * 17 * t)), 0, 0.35);
                    Noise(b, Filter.BandPass, Exp(1800, 900, 0.3, 0.6), 2, Tone(0.08, 0.25, 0.32), 0.32, 0.6);
                    return b;
                }
                case "pumpPrimed":
                {
                    // It catches: a deep gulp down the pipe, then water.
                    var b = New(0.6);
                    Osc(b, Wave.Sine, Exp(140, 70, 0, 0.25), Tone(0.25, 0.25, 0), 0, 0.3);
                    Noise(b, Filter.LowPass, Fixed(1300), 1, Tone(0.08, 0.3, 0.2), 0.2, 0.55);
                    return b;
                }
                case "pumpGush":
                {
                    // A stroke's gush into the bucket: water splashing on zinc and on water, the bucket ringing faintly.
                    var b = New(0.9);
                    Noise(b, Filter.BandPass, Exp(1600, 900, 0, 0.7), 0.7, t => 0.16 * Math.Min(1, t / 0.04) * Math.Max(0, 1 - t / 0.75), 0, 0.75);
                    Noise(b, Filter.LowPass, Fixed(500), 1, t => 0.08 * Math.Min(1, t / 0.08) * Math.Max(0, 1 - t / 0.6), 0, 0.6);
                    Osc(b, Wave.Sine, Fixed(1150), Tone(0.02, 0.6, 0.02), 0.02, 0.7);
                    return b;
                }
                case "pumpLosePrime":
                {
                    // Worked too fast: the water drops back down the pipe with a hollow suck and a rattle of the plunger.
                    var b = New(0.8);
                    Noise(b, Filter.LowPass, Exp(1200, 200, 0, 0.5), 1.4, t => 0.15 * Math.Min(1, t / 0.03) * Math.Max(0, 1 - t / 0.5), 0, 0.5);
                    Osc(b, Wave.Sine, Exp(220, 60, 0.05, 0.5), Tone(0.15, 0.45, 0.05), 0.05, 0.55);
                    Osc(b, Wave.Triangle, Fixed(1900), Tone(0.05, 0.05, 0.5), 0.5, 0.56);
                    Osc(b, Wave.Triangle, Fixed(1700), Tone(0.04, 0.05, 0.6), 0.6, 0.66);
                    return b;
                }
                case "pourStart":
                {
                    // Water coming over the rim onto dry soil: a soft patter that swells.
                    var b = New(0.6);
                    Noise(b, Filter.BandPass, Exp(700, 1100, 0, 0.5), 0.8, t => 0.12 * Math.Min(1, t / 0.4), 0, 0.6);
                    return b;
                }
                case "pourStop":
                {
                    // The bucket righted: the last drops.
                    var b = New(0.6);
                    Noise(b, Filter.BandPass, Fixed(1000), 0.8, t => 0.1 * Math.Max(0, 1 - t / 0.25), 0, 0.25);
                    foreach (var d in new[] { 0.3, 0.42, 0.51 }) Osc(b, Wave.Sine, Exp(1800, 900, d, d + 0.05), Tone(0.04, 0.05, d), d, d + 0.06);
                    return b;
                }
                case "waterSpill":
                {
                    // Over the pot's rim: water splattering on the flagstones, loud in the quiet courtyard.
                    var b = New(0.9);
                    Noise(b, Filter.BandPass, Exp(1300, 600, 0, 0.8), 0.6, t => 0.22 * Math.Min(1, t / 0.03) * Math.Max(0, 1 - t / 0.85), 0, 0.85);
                    Noise(b, Filter.HighPass, Fixed(2600), 1, t => 0.06 * Math.Max(0, 1 - t / 0.5) * (0.5 + 0.5 * Math.Sin(2 * Math.PI * 37 * t)), 0, 0.5);
                    return b;
                }
                case "soilSoaked":
                {
                    // The pot has drunk its fill: a slow suck of wet soil and a last bubble.
                    var b = New(0.7);
                    Noise(b, Filter.LowPass, Exp(600, 250, 0, 0.5), 2, t => 0.08 * Math.Sin(Math.PI * Math.Min(1, t / 0.5)), 0, 0.5);
                    Osc(b, Wave.Sine, Exp(380, 620, 0.48, 0.56), Tone(0.05, 0.08, 0.48), 0.48, 0.58);
                    return b;
                }
                // The furnace fed, then the valve (T14, GDD 26.18).
                case "fireLatch":
                {
                    // The door's latch lifting off its keeper: a short iron clack and a scrape.
                    var b = New(0.25);
                    Noise(b, Filter.BandPass, Fixed(2100), 3, Tone(0.4, 0.015, 0), 0, 0.03);
                    Osc(b, Wave.Triangle, Exp(900, 700, 0, 0.06), Tone(0.18, 0.05, 0), 0, 0.08);
                    Noise(b, Filter.BandPass, Exp(1400, 1900, 0.05, 0.2), 6, t => 0.05 * Math.Sin(Math.PI * Math.Min(1, (t - 0.05) / 0.15)), 0.05, 0.2);
                    return b;
                }
                case "fireDoorOpen":
                {
                    // The heavy cast door coming round on dry hinges, then the fire's breath through the open mouth.
                    var b = New(1.4);
                    Noise(b, Filter.BandPass, Exp(380, 640, 0, 0.6), 12, t => 0.07 * Math.Sin(Math.PI * Math.Min(1, t / 0.6)) * (0.7 + 0.3 * Math.Sin(2 * Math.PI * 9 * t)), 0, 0.6);
                    Osc(b, Wave.Sine, Exp(95, 70, 0.55, 0.8), Tone(0.22, 0.2, 0.55), 0.55, 0.8);
                    Noise(b, Filter.LowPass, Exp(300, 700, 0.4, 1.4), 0.8, t => 0.09 * Math.Min(1, (t - 0.4) / 0.4) * Math.Max(0, 1 - (t - 0.8) / 0.6), 0.4, 1.4);
                    return b;
                }
                case "fireDoorShut":
                {
                    // Swung to: iron on iron, a deep clang that rings in the boiler, and the latch dropping.
                    var b = New(1.2);
                    Osc(b, Wave.Sine, Exp(140, 95, 0, 0.5), Tone(0.5, 0.5, 0), 0, 0.6);
                    Osc(b, Wave.Sine, Fixed(410), Tone(0.12, 0.7, 0), 0, 0.9);
                    Osc(b, Wave.Sine, Fixed(1033), Tone(0.05, 0.4, 0), 0, 0.5);
                    Noise(b, Filter.BandPass, Fixed(1500), 1.5, Tone(0.35, 0.03, 0), 0, 0.05);
                    Noise(b, Filter.BandPass, Fixed(2300), 3, Tone(0.25, 0.015, 0.22), 0.22, 0.26);
                    return b;
                }
                case "fireBlowback":
                {
                    // The banked fire takes the air all at once: a deep whump and a roar out of the mouth.
                    var b = New(1.6);
                    Osc(b, Wave.Sine, Exp(70, 38, 0, 0.4), Tone(0.7, 0.35, 0), 0, 0.45);
                    Noise(b, Filter.LowPass, Exp(400, 1800, 0, 0.25), 0.9, t => t < 0.06 ? ExpAt(0.0001, 0.6, 0, 0.06, t) : ExpAt(0.6, 0.0001, 0.06, 1.5, t), 0, 1.5);
                    Noise(b, Filter.BandPass, Exp(2600, 900, 0.05, 1.2), 1.2, t => 0.1 * Math.Max(0, 1 - t / 1.2) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 23 * t)), 0.05, 1.2);
                    return b;
                }
                case "scuttleUp":
                {
                    // The hod lifted by its bail: the wire creaks in its ears and the coal shifts inside.
                    var b = New(0.7);
                    Noise(b, Filter.BandPass, Exp(2200, 2900, 0, 0.2), 8, Tone(0.05, 0.2, 0), 0, 0.22);
                    foreach (var d in new[] { 0.12, 0.19, 0.24, 0.33, 0.41 }) Noise(b, Filter.BandPass, Fixed(1300 + 900 * (d * 7 % 1)), 3, Tone(0.12, 0.03, d), d, d + 0.06);
                    return b;
                }
                case "scuttleDown":
                {
                    // The iron hod set on the flagstones: a dull knock and a scrape of its foot.
                    var b = New(0.5);
                    Osc(b, Wave.Sine, Exp(150, 90, 0, 0.15), Tone(0.35, 0.15, 0), 0, 0.2);
                    Noise(b, Filter.BandPass, Fixed(1100), 2, Tone(0.2, 0.05, 0), 0, 0.08);
                    Noise(b, Filter.BandPass, Exp(1800, 1200, 0.05, 0.3), 3, t => 0.05 * Math.Max(0, 1 - (t - 0.05) / 0.25), 0.05, 0.3);
                    return b;
                }
                case "coalPour":
                {
                    // Coal sliding over the lip and tumbling onto the grate: a rattling rush that swells.
                    var b = New(1.2);
                    Noise(b, Filter.BandPass, Exp(900, 1500, 0, 1.2), 0.9, t => 0.18 * Math.Min(1, t / 0.3) * Math.Max(0, 1 - (t - 0.7) / 0.5), 0, 1.2);
                    for (int k = 0; k < 14; k++) { double d = 0.05 + k * 0.075 + 0.03 * Math.Sin(k * 7.1); Noise(b, Filter.BandPass, Fixed(700 + 120 * (k % 5)), 4, Tone(0.16, 0.04, d), d, d + 0.07); }
                    return b;
                }
                case "coalStop":
                {
                    // The hod righted: the last lumps rolling in.
                    var b = New(0.6);
                    foreach (var d in new[] { 0.0, 0.11, 0.26 }) Noise(b, Filter.BandPass, Fixed(800 + 300 * d), 4, Tone(0.14, 0.05, d), d, d + 0.08);
                    return b;
                }
                case "fireChoke":
                {
                    // Smothered: the flames gutter with a wet hiss and a cough of smoke from the mouth.
                    var b = New(1.4);
                    Noise(b, Filter.HighPass, Fixed(3000), 1, t => 0.08 * Math.Min(1, t / 0.1) * Math.Max(0, 1 - t / 1.3), 0, 1.3);
                    Noise(b, Filter.LowPass, Exp(600, 200, 0.1, 0.6), 1.2, t => 0.25 * Math.Sin(Math.PI * Math.Min(1, (t - 0.1) / 0.5)), 0.1, 0.6);
                    return b;
                }
                case "valveTurn":
                {
                    // The valve's stem turning in its packing: a dry, gritty squeal.
                    var b = New(0.4);
                    Noise(b, Filter.BandPass, Exp(700, 850, 0, 0.35), 14, t => 0.05 * Math.Sin(Math.PI * Math.Min(1, t / 0.35)) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 31 * t)), 0, 0.35);
                    return b;
                }
                case "valveRegrip":
                {
                    // The hand slapping back onto the cast rim.
                    var b = New(0.2);
                    Noise(b, Filter.BandPass, Fixed(1200), 1.5, Tone(0.2, 0.02, 0), 0, 0.04);
                    Osc(b, Wave.Sine, Fixed(620), Tone(0.06, 0.08, 0), 0, 0.12);
                    return b;
                }
                case "gaugeBand":
                {
                    // The needle settles in the green: the pipes stop knocking and the boiler hums.
                    var b = New(1.0);
                    Osc(b, Wave.Sine, Fixed(110), t => 0.08 * Math.Min(1, t / 0.3) * Math.Max(0, 1 - (t - 0.6) / 0.4), 0, 1.0);
                    Osc(b, Wave.Sine, Fixed(165), t => 0.04 * Math.Min(1, t / 0.3) * Math.Max(0, 1 - (t - 0.6) / 0.4), 0, 1.0);
                    return b;
                }
                case "boilerSettled":
                {
                    // Steady: a long sigh of steam from the safety valve, then quiet.
                    var b = New(1.8);
                    Noise(b, Filter.HighPass, Exp(2500, 1800, 0, 1.6), 1, t => 0.1 * Math.Min(1, t / 0.2) * Math.Max(0, 1 - t / 1.6), 0, 1.6);
                    Osc(b, Wave.Sine, Fixed(98), Tone(0.1, 1.2, 0), 0, 1.6);
                    return b;
                }
                case "boilerBang":
                {
                    // Past the red: a hammer-blow knock in the pipes and the boiler's shell ringing.
                    var b = New(1.3);
                    Osc(b, Wave.Sine, Exp(85, 55, 0, 0.3), Tone(0.75, 0.3, 0), 0, 0.4);
                    Osc(b, Wave.Sine, Fixed(233), Tone(0.15, 0.9, 0), 0, 1.2);
                    Osc(b, Wave.Sine, Fixed(587), Tone(0.07, 0.6, 0), 0, 0.8);
                    Noise(b, Filter.None, Fixed(0), 1, Tone(0.4, 0.04, 0), 0, 0.06);
                    return b;
                }
                // The trunk nailed shut (T13, GDD 26.18).
                case "nailsRustle":
                {
                    // The twist of brown paper opened on the lid: a crackle of paper and the nails in it chinking together.
                    var b = New(0.6);
                    Noise(b, Filter.BandPass, Fixed(2600), 0.9, t => 0.07 * Math.Min(1, t / 0.04) * Math.Max(0, 1 - t / 0.45) * (0.5 + 0.5 * Math.Abs(Math.Sin(2 * Math.PI * 23 * t))), 0, 0.45);
                    foreach (var c in new[] { new[] { 0.08, 4100 }, new[] { 0.17, 3600 }, new[] { 0.31, 4600 } })
                        Osc(b, Wave.Sine, Fixed(c[1]), Tone(0.035, 0.05, c[0]), c[0], c[0] + 0.06);
                    return b;
                }
                case "nailSet":
                {
                    // A nail's point pressed into old wood: a short creak of the grain and a tick of the steel.
                    var b = New(0.25);
                    Noise(b, Filter.BandPass, Exp(700, 1300, 0, 0.12), 4, t => 0.08 * Math.Min(1, t / 0.03) * Math.Max(0, 1 - t / 0.14), 0, 0.14);
                    Osc(b, Wave.Sine, Fixed(5200), Tone(0.025, 0.03, 0.12), 0.12, 0.16);
                    return b;
                }
                case "hammerTake":
                {
                    // The hammer drawn out of the bag: canvas and the head knocking against something in it.
                    var b = New(0.45);
                    Noise(b, Filter.BandPass, Fixed(1500), 0.8, t => 0.06 * Math.Min(1, t / 0.05) * Math.Max(0, 1 - t / 0.3), 0, 0.3);
                    Osc(b, Wave.Triangle, Exp(1900, 1500, 0.3, 0.42), Tone(0.08, 0.12, 0.3), 0.3, 0.42);
                    Noise(b, Filter.HighPass, Fixed(3000), 1, Tone(0.08, 0.02, 0.3), 0.3, 0.33);
                    return b;
                }
                case "trunkScratch":
                {
                    // Something inside drags its nails across the lid's underside: slow, uneven scrapes.
                    var b = New(1.0);
                    for (int i = 0; i < 3; i++)
                    {
                        double s0 = i * 0.27 + (i == 1 ? 0.05 : 0), e = s0 + 0.22;
                        Noise(b, Filter.BandPass, Exp(1800 + 500 * i, 3400, s0, e), 6, t => t < s0 || t > e ? 0 : 0.12 * Math.Sin(Math.PI * (t - s0) / 0.22) * (0.55 + 0.45 * Math.Sin(2 * Math.PI * 61 * t)), s0, e);
                    }
                    return b;
                }
                case "trunkHeave":
                {
                    // It heaves against your weight: a deep knock from inside, the lid's boards groaning, the nails creaking.
                    var b = New(0.8);
                    Osc(b, Wave.Sine, Exp(70, 45, 0, 0.35), Tone(0.5, 0.35, 0), 0, 0.4);
                    Noise(b, Filter.LowPass, Fixed(380), 0.9, Tone(0.3, 0.25, 0), 0, 0.3);
                    Noise(b, Filter.BandPass, Exp(420, 300, 0.05, 0.6), 9, t => 0.09 * Math.Min(1, (t - 0.05) / 0.08) * Math.Max(0, 1 - (t - 0.05) / 0.55), 0.05, 0.6);
                    return b;
                }
                case "trunkBurst":
                {
                    // Nobody on it: the lid bangs up against the nails and drops back with a slam.
                    var b = New(1.2);
                    Osc(b, Wave.Sine, Exp(90, 40, 0, 0.3), Tone(0.75, 0.3, 0), 0, 0.35);
                    Noise(b, Filter.LowPass, Exp(2400, 500, 0, 0.2), 0.8, Tone(0.6, 0.2, 0), 0, 0.25);
                    Noise(b, Filter.BandPass, Fixed(3300), 2, Tone(0.18, 0.04, 0.02), 0.02, 0.08);
                    Osc(b, Wave.Sine, Exp(110, 50, 0.55, 0.8), Tone(0.6, 0.25, 0.55), 0.55, 0.85);
                    Noise(b, Filter.LowPass, Exp(1800, 400, 0.55, 0.75), 0.8, Tone(0.5, 0.2, 0.55), 0.55, 0.8);
                    return b;
                }
                case "hammerSwing":
                {
                    // The hammer coming down: a short rush of air.
                    var b = New(0.25);
                    Noise(b, Filter.BandPass, Exp(500, 1400, 0, 0.2), 1.2, t => 0.06 * Math.Pow(Math.Min(1, t / 0.2), 2), 0, 0.22);
                    return b;
                }
                case "hammerBlow":
                {
                    // Steel on a nail's head driving it into oak: a hard ring over a woody knock.
                    var b = New(0.5);
                    Noise(b, Filter.HighPass, Fixed(2500), 1, Tone(0.35, 0.015, 0), 0, 0.03);
                    Osc(b, Wave.Sine, Fixed(3150), Tone(0.12, 0.25, 0), 0, 0.3);
                    Osc(b, Wave.Sine, Fixed(4740), Tone(0.06, 0.15, 0), 0, 0.2);
                    Osc(b, Wave.Triangle, Exp(240, 130, 0, 0.12), Tone(0.45, 0.14, 0), 0, 0.16);
                    Noise(b, Filter.LowPass, Fixed(900), 0.8, Tone(0.35, 0.08, 0), 0, 0.1);
                    return b;
                }
                case "nailHome":
                {
                    // The last blow: the head flush, the hammer meets the lid itself; a deader, deeper knock.
                    var b = New(0.5);
                    Noise(b, Filter.HighPass, Fixed(2200), 1, Tone(0.25, 0.012, 0), 0, 0.025);
                    Osc(b, Wave.Sine, Fixed(2850), Tone(0.06, 0.1, 0), 0, 0.12);
                    Osc(b, Wave.Triangle, Exp(170, 90, 0, 0.18), Tone(0.6, 0.2, 0), 0, 0.22);
                    Noise(b, Filter.LowPass, Fixed(600), 0.8, Tone(0.45, 0.12, 0), 0, 0.14);
                    return b;
                }
                case "hammerBounce":
                {
                    // Struck with nobody leaning on the lid: it gives and the hammer bounces off with a dull clack.
                    var b = New(0.4);
                    Osc(b, Wave.Triangle, Exp(330, 200, 0, 0.08), Tone(0.3, 0.09, 0), 0, 0.1);
                    Noise(b, Filter.BandPass, Fixed(1200), 1.5, Tone(0.2, 0.05, 0), 0, 0.06);
                    Osc(b, Wave.Triangle, Exp(300, 190, 0.11, 0.17), Tone(0.12, 0.06, 0.11), 0.11, 0.18);
                    return b;
                }
                case "nailBend":
                {
                    // Struck as the lid jumped: a glancing ring and the nail folding over with a short screech of steel.
                    var b = New(0.6);
                    Noise(b, Filter.HighPass, Fixed(2000), 1, Tone(0.3, 0.015, 0), 0, 0.03);
                    Osc(b, Wave.Sine, Exp(3300, 2400, 0, 0.3), Tone(0.1, 0.3, 0), 0, 0.32);
                    Noise(b, Filter.BandPass, Exp(4200, 2600, 0.03, 0.25), 8, t => 0.08 * Math.Max(0, 1 - (t - 0.03) / 0.22), 0.03, 0.25);
                    return b;
                }
                case "nailPull":
                {
                    // The claw draws the bent nail out of the wood: a long, rising squeal and a pop as it comes free.
                    var b = New(0.9);
                    Noise(b, Filter.BandPass, Exp(900, 2600, 0, 0.6), 10, t => 0.1 * Math.Min(1, t / 0.1) * (0.7 + 0.3 * Math.Sin(2 * Math.PI * 37 * t)), 0, 0.6);
                    Osc(b, Wave.Saw, Exp(220, 520, 0, 0.6), t => 0.025 * Math.Min(1, t / 0.1), 0, 0.6);
                    Noise(b, Filter.BandPass, Fixed(1800), 2, Tone(0.2, 0.04, 0.6), 0.6, 0.66);
                    Osc(b, Wave.Sine, Fixed(4300), Tone(0.04, 0.08, 0.68), 0.68, 0.78);
                    return b;
                }
                case "trunkThump":
                {
                    // All nailed down: one last heavy thump from inside, then nothing.
                    var b = New(1.0);
                    Osc(b, Wave.Sine, Exp(60, 35, 0, 0.5), Tone(0.7, 0.55, 0), 0, 0.6);
                    Noise(b, Filter.LowPass, Fixed(300), 0.9, Tone(0.4, 0.3, 0), 0, 0.35);
                    Noise(b, Filter.BandPass, Fixed(900), 6, Tone(0.05, 0.4, 0.05), 0.05, 0.45);
                    return b;
                }
                // The new switchboard's (GDD 26.18).
                case "fuseTray":
                {
                    // A porcelain fuse laid in the tin tray: a hollow tin knock and the china's little clink.
                    var b = New(0.3);
                    Osc(b, Wave.Triangle, Exp(620, 480, 0, 0.12), Tone(0.16, 0.1, 0), 0, 0.14);
                    Noise(b, Filter.BandPass, Fixed(2300), 4, Tone(0.12, 0.05, 0), 0, 0.06);
                    Osc(b, Wave.Sine, Fixed(3900), Tone(0.035, 0.08, 0.012), 0.012, 0.1);
                    return b;
                }
                case "fuseGrip":
                {
                    // Fingers taking the porcelain knob: a dry tick and the brass blades shifting in their clips.
                    var b = New(0.16);
                    Noise(b, Filter.BandPass, Fixed(3000), 3, Tone(0.12, 0.015, 0), 0, 0.02);
                    Noise(b, Filter.BandPass, Exp(1800, 2600, 0.02, 0.1), 2, Tone(0.06, 0.08, 0.02), 0.02, 0.12);
                    return b;
                }
                case "fuseOut":
                {
                    // The blades come out of the spring clips: a scrape and a brass snap.
                    var b = New(0.3);
                    Noise(b, Filter.BandPass, Exp(2200, 3400, 0, 0.08), 3, t => 0.1 * Math.Min(1, t / 0.05), 0, 0.08);
                    Noise(b, Filter.BandPass, Fixed(4200), 3, Tone(0.4, 0.012, 0.08), 0.08, 0.095);
                    Osc(b, Wave.Sine, Exp(1400, 900, 0.08, 0.2), Tone(0.12, 0.08, 0.08), 0.08, 0.2);
                    return b;
                }
                case "fuseBurnt":
                {
                    // The burnt one turned in the fingers: its melted wire's bead rattles loose inside the porcelain.
                    var b = New(0.6);
                    for (int i = 0; i < 5; i++)
                    {
                        double s = 0.04 + i * 0.09 + (i % 2) * 0.02;
                        Noise(b, Filter.BandPass, Fixed(5200 + 600 * (i % 3)), 5, Tone(0.09, 0.012, s), s, s + 0.02);
                    }
                    return b;
                }
                case "fuseWhole":
                {
                    // A whole one turned in the light: china rolled against a fingernail, nothing loose.
                    var b = New(0.25);
                    Noise(b, Filter.BandPass, Fixed(2600), 2, t => 0.04 * Math.Min(1, t / 0.05) * Math.Max(0, 1 - (t - 0.05) / 0.18), 0, 0.23);
                    return b;
                }
                case "bagIn":
                {
                    // Dropped in the canvas bag at your hip: a soft rustle and a muffled knock.
                    var b = New(0.4);
                    Noise(b, Filter.LowPass, Fixed(1600), 0.7, t => 0.12 * Math.Min(1, t / 0.04) * Math.Max(0, 1 - (t - 0.04) / 0.3), 0, 0.34);
                    Noise(b, Filter.LowPass, Fixed(420), 0.8, Tone(0.3, 0.06, 0.14), 0.14, 0.22);
                    return b;
                }
                case "fuseHome":
                {
                    // Pushed home: the blades drive into the clips with a firm brass click and the porcelain seats.
                    var b = New(0.3);
                    Noise(b, Filter.BandPass, Exp(3200, 2000, 0, 0.05), 3, t => 0.1 * Math.Min(1, t / 0.04), 0, 0.05);
                    Noise(b, Filter.BandPass, Fixed(3600), 3, Tone(0.45, 0.012, 0.05), 0.05, 0.065);
                    Osc(b, Wave.Triangle, Exp(1250, 800, 0.05, 0.12), Tone(0.18, 0.05, 0.05), 0.05, 0.12);
                    Noise(b, Filter.LowPass, Fixed(700), 0.8, Tone(0.25, 0.04, 0.052), 0.052, 0.11);
                    return b;
                }
                case "leverOff":
                {
                    // The knife switch pulled out of its jaws and down: a scrape of copper and a heavy clack at the stop.
                    var b = New(0.55);
                    Noise(b, Filter.BandPass, Exp(2600, 1500, 0, 0.12), 2, Tone(0.14, 0.1, 0), 0, 0.12);
                    Osc(b, Wave.Sine, Exp(170, 90, 0.12, 0.4), Tone(0.45, 0.25, 0.12), 0.12, 0.45);
                    Noise(b, Filter.LowPass, Fixed(900), 0.8, Tone(0.4, 0.06, 0.12), 0.12, 0.2);
                    return b;
                }
                case "leverOn":
                {
                    // Up and into the jaws: the blades bite with a hard clack.
                    var b = New(0.5);
                    Noise(b, Filter.BandPass, Exp(1500, 2800, 0, 0.1), 2, Tone(0.12, 0.09, 0), 0, 0.1);
                    Noise(b, Filter.BandPass, Fixed(3300), 3, Tone(0.5, 0.015, 0.1), 0.1, 0.12);
                    Osc(b, Wave.Sine, Exp(210, 110, 0.1, 0.35), Tone(0.4, 0.2, 0.1), 0.1, 0.4);
                    return b;
                }
                case "powerUp":
                {
                    // The lighting comes back: a mains hum swelling up through the panel and the wiring ticking as it warms.
                    var b = New(2.2);
                    Func<double, double> swell = t => Math.Min(1, t / 0.6) * Math.Max(0, 1 - Math.Max(0, t - 1.4) / 0.8);
                    Osc(b, Wave.Saw, Fixed(50), t => 0.035 * swell(t), 0, 2.2);
                    Osc(b, Wave.Sine, Fixed(100), t => 0.06 * swell(t), 0, 2.2);
                    Osc(b, Wave.Sine, Fixed(150), t => 0.02 * swell(t), 0, 2.2);
                    foreach (var s in new[] { 0.35, 0.8, 1.3 }) Noise(b, Filter.BandPass, Fixed(3400), 4, Tone(0.08, 0.01, s), s, s + 0.02);
                    return b;
                }
                case "guestShutter":
                {
                    // An old camera's shutter and flash: a crisp double snap of the blades, the bulb's soft pop under it.
                    var b = New(0.3);
                    Noise(b, Filter.BandPass, Fixed(3400), 4, Tone(0.45, 0.008, 0), 0, 0.02);
                    Noise(b, Filter.BandPass, Fixed(2800), 4, Tone(0.35, 0.01, 0.05), 0.05, 0.075);
                    Noise(b, Filter.LowPass, Fixed(1200), 1, Tone(0.3, 0.12, 0.005), 0.005, 0.22);
                    return b;
                }
                case "guestFocus":
                {
                    // The lens coming into focus on it: a soft brass click of the focusing ring settling.
                    var b = New(0.08);
                    Noise(b, Filter.BandPass, Fixed(4200), 7, Tone(0.16, 0.008, 0), 0, 0.015);
                    return b;
                }
                case "guestPlate":
                {
                    // The photograph taken: the plate slides out and the next drops in, a dry wooden slide and a knock.
                    var b = New(0.5);
                    Noise(b, Filter.BandPass, Exp(1400, 2200, 0.05, 0.3), 2, Tone(0.18, 0.12, 0.05), 0.05, 0.32);
                    Noise(b, Filter.LowPass, Fixed(700), 1, Tone(0.32, 0.05, 0.34), 0.34, 0.42);
                    return b;
                }
                case "guestThere":
                {
                    // It stands somewhere again: a faint low breath of air through the room.
                    var b = New(1.4);
                    Noise(b, Filter.BandPass, Exp(300, 520, 0, 1.2), 1.2, Tone(0.16, 0.6, 0), 0, 1.35);
                    return b;
                }
                case "safeTick":
                {
                    // A number of the dial passing the mark: a dry little tick.
                    var b = New(0.05);
                    Noise(b, Filter.BandPass, Fixed(5200), 6, Tone(0.14, 0.006, 0), 0, 0.012);
                    return b;
                }
                case "safeContact":
                {
                    // The fence touching a gate: a heavier double click, lower, the second a little louder, with a dull knock
                    // under it that the fingers feel.
                    var b = New(0.14);
                    Noise(b, Filter.BandPass, Fixed(2600), 5, Tone(0.3, 0.01, 0), 0, 0.02);
                    Noise(b, Filter.BandPass, Fixed(2300), 5, Tone(0.42, 0.012, 0.045), 0.045, 0.07);
                    Osc(b, Wave.Sine, Exp(420, 180, 0.045, 0.1), Tone(0.22, 0.05, 0.045), 0.045, 0.12);
                    return b;
                }
                case "safeClunk":
                {
                    // A wheel caught: a muffled clunk deep in the door.
                    var b = New(0.3);
                    Noise(b, Filter.LowPass, Fixed(900), 1, Tone(0.5, 0.06, 0), 0, 0.1);
                    Osc(b, Wave.Sine, Exp(150, 70, 0, 0.25), Tone(0.5, 0.18, 0), 0, 0.28);
                    return b;
                }
                case "safeLoose":
                {
                    // The wheels falling loose: a quick rattle of small metal settling.
                    var b = New(0.45);
                    for (int i = 0; i < 9; i++)
                    {
                        double t0 = 0.01 + i * 0.037 + (i % 3) * 0.009;
                        Noise(b, Filter.BandPass, Fixed(3000 + 500 * (i % 4)), 5, Tone(0.22 - i * 0.02, 0.012, t0), t0, t0 + 0.025);
                    }
                    return b;
                }
                case "safeJam":
                {
                    // The bolt hitting the wheels: a hard iron clank that rings in the safe's body.
                    var b = New(0.9);
                    Noise(b, Filter.BandPass, Exp(1800, 900, 0, 0.08), 1.5, Tone(0.75, 0.07, 0), 0, 0.1);
                    Osc(b, Wave.Sine, Fixed(523), Tone(0.16, 0.6, 0), 0, 0.8);
                    Osc(b, Wave.Sine, Fixed(1187), Tone(0.08, 0.35, 0), 0, 0.5);
                    Osc(b, Wave.Sine, Exp(120, 60, 0, 0.2), Tone(0.45, 0.15, 0), 0, 0.22);
                    return b;
                }
                case "safeBolts":
                {
                    // The bolts drawing back: a short scrape of brass, then a clack as they come home.
                    var b = New(0.5);
                    Noise(b, Filter.BandPass, Exp(1400, 2200, 0, 0.25), 2, t => 0.12 * Math.Min(1, t / 0.05) * Math.Max(0, 1 - t / 0.28), 0, 0.28);
                    Noise(b, Filter.BandPass, Fixed(2400), 3, Tone(0.45, 0.02, 0.29), 0.29, 0.33);
                    Osc(b, Wave.Sine, Exp(260, 140, 0.29, 0.45), Tone(0.3, 0.12, 0.29), 0.29, 0.45);
                    return b;
                }
                case "safeDoorSwing":
                {
                    // The heavy door swinging on dry hinges: a slow creak rising.
                    var b = New(1.4);
                    Func<double, double> env = t => 0.07 * Math.Min(1, t / 0.2) * Math.Max(0, 1 - Math.Max(0, t - 0.9) / 0.5);
                    Osc(b, Wave.Saw, Exp(180, 340, 0, 1.4), env, 0, 1.4);
                    Noise(b, Filter.BandPass, Exp(900, 1500, 0, 1.4), 8, env, 0, 1.4);
                    return b;
                }
                case "safeDoorStop":
                {
                    // Open against its stop: a dull iron bump.
                    var b = New(0.4);
                    Noise(b, Filter.LowPass, Fixed(700), 1, Tone(0.45, 0.05, 0), 0, 0.08);
                    Osc(b, Wave.Sine, Exp(110, 60, 0, 0.3), Tone(0.4, 0.2, 0), 0, 0.32);
                    return b;
                }
                case "fuseArc":
                {
                    // Live metal parted: a blue crack, a sputter and the panel buzzing for a moment.
                    var b = New(0.7);
                    Noise(b, Filter.HighPass, Fixed(1800), 0.8, Tone(0.7, 0.03, 0), 0, 0.05);
                    for (int i = 0; i < 7; i++)
                    {
                        double s = 0.02 + i * 0.024 + (i % 3) * 0.007;
                        Noise(b, Filter.HighPass, Fixed(2600 + 600 * (i % 4)), 1, Tone(0.35 - i * 0.04, 0.02, s), s, s + 0.03);
                    }
                    Osc(b, Wave.Square, Fixed(100), t => 0.07 * Math.Max(0, 1 - t / 0.5), 0, 0.5);
                    Osc(b, Wave.Sine, Exp(140, 60, 0, 0.3), Tone(0.3, 0.25, 0), 0, 0.3);
                    return b;
                }
                case "notesClip":
                {
                    // A bulldog clip's jaws let go on the card: a steel snap and the card's tap on the board.
                    var b = New(0.18);
                    Noise(b, Filter.BandPass, Fixed(4200), 3, Tone(0.5, 0.01, 0), 0, 0.014);
                    Osc(b, Wave.Sine, Fixed(2900), Tone(0.06, 0.05, 0.002), 0.002, 0.06);
                    Noise(b, Filter.LowPass, Fixed(900), 0.8, Tone(0.25, 0.04, 0.03), 0.03, 0.08);
                    return b;
                }
                case "plugLift":
                {
                    // The plug slides up out of its brass ferrule and the cord rustles up through the desk after it.
                    var b = New(0.45);
                    Noise(b, Filter.BandPass, Exp(2400, 3200, 0, 0.06), 3, Tone(0.18, 0.06, 0), 0, 0.07);
                    Noise(b, Filter.BandPass, Fixed(1300), 1.2, t => 0.07 * Math.Min(1, t / 0.08) * Math.Max(0, 1 - (t - 0.08) / 0.34) * (0.7 + 0.3 * Math.Sin(2 * Math.PI * 31 * t)), 0.04, 0.44);
                    return b;
                }
                case "plugTouch": return Simple(Wave.Triangle, Fixed(3300), 0.06, 0.025);
                case "plugIn":
                {
                    // Brass sliding home in the jack's springs, a firm click and the knock of the collar on the ferrule.
                    var b = New(0.3);
                    Noise(b, Filter.BandPass, Exp(2000, 3600, 0, 0.05), 3, t => 0.12 * Math.Min(1, t / 0.03), 0, 0.05);
                    Noise(b, Filter.BandPass, Fixed(3800), 3, Tone(0.5, 0.012, 0.05), 0.05, 0.065);
                    Osc(b, Wave.Triangle, Exp(1150, 700, 0.05, 0.12), Tone(0.22, 0.06, 0.05), 0.05, 0.13);
                    Noise(b, Filter.LowPass, Fixed(600), 0.8, Tone(0.35, 0.05, 0.052), 0.052, 0.12);
                    return b;
                }
                case "plugOut":
                {
                    // Pulled from the jack: the springs let go with a pop.
                    var b = New(0.18);
                    Noise(b, Filter.BandPass, Exp(3600, 2200, 0, 0.04), 3, Tone(0.18, 0.04, 0), 0, 0.045);
                    Osc(b, Wave.Sine, Exp(900, 500, 0.03, 0.09), Tone(0.2, 0.05, 0.03), 0.03, 0.1);
                    return b;
                }
                case "plugDrop":
                {
                    // The cord's weight hauls it down: the cord whirring through the desk, the plug knocking into its hole.
                    var b = New(0.7);
                    Noise(b, Filter.BandPass, Exp(900, 1600, 0, 0.45), 1.5, t => 0.09 * Math.Min(1, t / 0.05) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 40 * t)), 0, 0.45);
                    Noise(b, Filter.LowPass, Exp(800, 260, 0.45, 0.55), 0.8, Tone(0.55, 0.08, 0.45), 0.45, 0.58);
                    Osc(b, Wave.Sine, Exp(150, 70, 0.45, 0.65), Tone(0.3, 0.18, 0.45), 0.45, 0.68);
                    Noise(b, Filter.BandPass, Fixed(3100), 3, Tone(0.18, 0.01, 0.46), 0.46, 0.475);
                    return b;
                }
                case "plugSpark":
                {
                    // A live line touched: a crackling zap and a hum that dies at once.
                    var b = New(0.5);
                    for (int i = 0; i < 6; i++)
                    {
                        double s = i * 0.021 + (i % 3) * 0.006;
                        Noise(b, Filter.HighPass, Fixed(2500 + 700 * (i % 4)), 1, Tone(0.4 - i * 0.05, 0.02, s), s, s + 0.03);
                    }
                    Osc(b, Wave.Square, Fixed(100), t => 0.06 * Math.Max(0, 1 - t / 0.35), 0, 0.35);
                    Osc(b, Wave.Saw, Fixed(150), t => 0.03 * Math.Max(0, 1 - t / 0.3), 0, 0.3);
                    return b;
                }
                case "switchRing":
                {
                    // The calls going through: the board's little bell rung twice, an old buzzing trill.
                    var b = New(1.6);
                    for (int i = 0; i < 2; i++)
                    {
                        double s = i * 0.75, e = s + 0.55;
                        Func<double, double> trill = t => (t < s || t > e ? 0 : 0.5 + 0.5 * Math.Sign(Math.Sin(2 * Math.PI * 22 * t))) * Math.Min(1, Math.Max(0, (e - t) / 0.08));
                        foreach (var p in new[] { new[] { 2210, 0.07 }, new[] { 3340, 0.035 }, new[] { 5120, 0.02 } })
                        {
                            double hz = p[0], level = p[1];
                            Osc(b, Wave.Sine, Fixed(hz), t => level * trill(t), s, e + 0.25);
                        }
                    }
                    return b;
                }
                case "chime":
                {
                    var b = New(2.6);
                    foreach (var p in new[] { new[] { 293.0, 0.16, 2.4 }, new[] { 587.5, 0.09, 1.6 }, new[] { 881, 0.05, 1.1 }, new[] { 1251, 0.03, 0.7 } })
                        Osc(b, Wave.Sine, Fixed(p[0]), Tone(p[1], p[2], 0.004), 0.004, 0.004 + p[2]);
                    Noise(b, Filter.BandPass, Fixed(1800), 2, Tone(0.08, 0.02, 0), 0, 0.03);
                    return b;
                }
                case "tick": return Simple(Wave.Triangle, Fixed(1800), 0.12, 0.03);
                case "click": return Simple(Wave.Triangle, Fixed(900), 0.18, 0.06);
                case "wrong": return Simple(Wave.Square, Exp(140, 80, 0, 0.2), 0.2, 0.2);
                case "note":
                {
                    double f = PIANO_BASE_HZ * Math.Pow(2, step / 12.0);
                    var b = New(1.22);
                    Osc(b, Wave.Triangle, Fixed(f), Tone(0.22, 1.2, 0), 0, 1.22);
                    Osc(b, Wave.Sine, Fixed(f * 2), Tone(0.06, 0.8, 0), 0, 0.82);
                    return b;
                }
                case "piano0":
                case "piano1":
                case "piano2":
                case "piano3": return Piano(step, kind[5] - '0');
                case "sourPiano":
                {
                    // The key you pressed with its neighbours, every string loose, and the frame humming after.
                    var b = Piano(step, 0);
                    foreach (var off in new[] { 1.05, -1.1, 6.2 })
                    {
                        var c = Piano(step + off, 0);
                        for (int n = 0; n < b.Length; n++) b[n] += c[n] * 0.7;
                    }
                    Noise(b, Filter.LowPass, Exp(300, 90, 0, 0.4), 1, Tone(0.35, 0.5, 0), 0, 0.5);
                    for (int n = 0; n < b.Length; n++) b[n] = 0.62 * Math.Tanh(b[n] * 1.7);
                    return b;
                }
                case "badNote":
                {
                    // Three neighbouring notes at once: a loud, ugly clash.
                    var b = New(1.42);
                    foreach (var f in new double[] { 233, 247, 262 }) Osc(b, Wave.Saw, Fixed(f), Tone(0.12, 1.4, 0), 0, 1.42);
                    return b;
                }
                case "cry":
                {
                    // The doll's voice: the reed in its body, two worn bleats that sag (the cradle's cry).
                    var b = New(1.4);
                    for (int i = 0; i < 2; i++)
                    {
                        double s = i * 0.7;
                        var wail = New(1.4);
                        Func<double, double> freq = t => (t < s + 0.1 ? 455 : 455 - 150 * Math.Min(1, (t - s - 0.1) / 0.5)) * (1 + 0.02 * Math.Sin(t * 64));
                        Func<double, double> gain = t => t < s + 0.08 ? ExpAt(0.0001, 0.3, s, s + 0.08, t) : ExpAt(0.3, 0.0001, s + 0.08, s + 0.65, t);
                        Osc(wail, Wave.Saw, freq, t => 1, s, s + 0.7);
                        Biquad(wail, Filter.BandPass, t => t < s + 0.12 ? 620 : 1250, 2.2);
                        for (int n = 0; n < b.Length; n++) b[n] += wail[n] * gain(n / (double)rate);
                    }
                    return b;
                }
                case "scrape": { var b = New(0.18); Noise(b, Filter.BandPass, Fixed(700), 1, Tone(0.18, 0.18, 0), 0, 0.18); return b; }
                case "splash": { var b = New(0.35); Noise(b, Filter.BandPass, Exp(1200, 400, 0, 0.35), 1, Tone(0.2, 0.35, 0), 0, 0.35); return b; }
                case "spark": { var b = New(0.12); Noise(b, Filter.BandPass, Fixed(6000), 1, Tone(0.15, 0.12, 0), 0, 0.12); return b; }
                case "thud": return Simple(Wave.Sine, Exp(90, 45, 0, 0.25), 0.4, 0.25);
                case "bang":
                {
                    // A wooden shutter slamming: a deep knock with a crack of noise on top.
                    var b = New(0.37);
                    Osc(b, Wave.Sine, Exp(110, 50, 0, 0.35), Tone(0.6, 0.35, 0), 0, 0.37);
                    Osc(b, Wave.Square, Fixed(70), Tone(0.15, 0.12, 0), 0, 0.14);
                    Noise(b, Filter.None, Fixed(0), 1, Tone(0.35, 0.15, 0), 0, 0.15);
                    return b;
                }
                case "whistle":
                {
                    // Wind rising before a gust.
                    var b = New(1.1);
                    Noise(b, Filter.BandPass, Exp(500, 1400, 0, 1.1), 8, t => t < 0.935 ? ExpAt(0.0001, 0.5, 0, 0.935, t) : ExpAt(0.5, 0.0001, 0.935, 1.1, t), 0, 1.1);
                    return b;
                }
                case "hiss":
                {
                    // Gas escaping from a burner. (Web Audio reads a high-pass's Q in dB.)
                    var b = New(0.6);
                    Noise(b, Filter.HighPass, Fixed(4000), Math.Pow(10, 0.7 / 20), t => t < 0.05 ? ExpAt(0.0001, 0.15, 0, 0.05, t) : ExpAt(0.15, 0.0001, 0.05, 0.6, t), 0, 0.6);
                    return b;
                }
                case "bell":
                {
                    // The Bellboy's service bell (audio.ts serviceBell): two strikes of bright, slightly out-of-tune partials.
                    var b = New(2.6);
                    for (int i = 0; i < 2; i++)
                    {
                        double start = i * 0.32;
                        foreach (var part in new[] { new[] { 1870, 0.22, 2.2 }, new[] { 2690, 0.12, 1.4 }, new[] { 4310, 0.07, 0.8 } })
                            Osc(b, Wave.Sine, Fixed(part[0] * (i == 0 ? 1 : 0.998)), Tone(part[1], part[2], start), start, start + part[2]);
                    }
                    return b;
                }
                case "slam":
                {
                    // A door slammed shut and locked (audio.ts doorSlam): a heavy bang, then a latch.
                    var b = New(0.45);
                    Noise(b, Filter.BandPass, Fixed(90), 0.8, Tone(1.2, 0.4, 0), 0, 0.4);
                    Noise(b, Filter.BandPass, Fixed(1600), 6, Tone(0.35, 0.06, 0.22), 0.22, 0.28);
                    return b;
                }
                case "whisper":
                {
                    // A breathy whisper (audio.ts powerWhisper): five syllables, pitch and loudness wobbling like speech.
                    const int Syllables = 5;
                    const double Sec = 0.22, Level = 0.5;
                    double end = Syllables * Sec;
                    var b = New(end + 0.15);
                    var gains = new List<double[]> { new[] { 0.0, 0.0 } };
                    var freqs = new List<double[]> { new[] { 0.0, 2600.0 } };
                    for (int i = 0; i < Syllables; i++)
                    {
                        double st = i * Sec;
                        gains.Add(new[] { st + Sec * 0.3, Level });
                        gains.Add(new[] { st + Sec, Level * 0.15 });
                        freqs.Add(new[] { st + Sec, i % 2 == 1 ? 2200.0 : 3400.0 });
                    }
                    gains.Add(new[] { end + 0.1, 0.0 });
                    Noise(b, Filter.BandPass, Linear(freqs), 3, Linear(gains), 0, end + 0.15);
                    return b;
                }
                case "sting":
                {
                    // The hunt's start (audio.ts sting): three soft triangles sliding down an octave.
                    var b = New(1.5);
                    foreach (var f in new double[] { 233, 247, 277 }) Osc(b, Wave.Triangle, Exp(f, f * 0.5, 0, 1.2), Tone(0.1, 1.4, 0), 0, 1.5);
                    return b;
                }
                case "beat":
                {
                    // One heartbeat at full strength (audio.ts beat); the volume sets how hard it beats.
                    // Muffled through a low-pass at HEARTBEAT_LOWPASS_HZ (Web Audio's default Q, 1 dB),
                    // then shaped.
                    var b = New(0.3);
                    Osc(b, Wave.Sine, Exp(52, 34, 0, 0.2), t => 1, 0, 0.3);
                    Biquad(b, Filter.LowPass, Fixed(110), Math.Pow(10, 1 / 20.0));
                    for (int n = 0; n < b.Length; n++)
                    {
                        double t = n / (double)rate;
                        b[n] *= t < 0.025 ? ExpAt(0.0001, 1, 0, 0.025, t) : ExpAt(1, 0.0001, 0.025, 0.25, t);
                    }
                    return b;
                }
                case "pulse":
                {
                    // The hunt pulse (audio.ts): a deep 46 Hz sine whose loudness wobbles at 1.2 Hz; 5 s loops cleanly.
                    var b = New(5);
                    Osc(b, Wave.Sine, Fixed(46), t => 0.6 + 0.4 * Math.Sin(2 * Math.PI * 1.2 * t), 0, 5);
                    return b;
                }
                default:
                {
                    // scare: a sudden dissonant swell.
                    var b = New(1.12);
                    foreach (var f in new double[] { 311, 330, 466 }) Osc(b, Wave.Saw, Exp(f, f * 0.7, 0, 1.1), Tone(0.1, 1.1, 0), 0, 1.12);
                    return b;
                }
            }
        }

        // ---------- The parts ----------

        enum Wave { Sine, Triangle, Square, Saw }
        enum Filter { None, BandPass, HighPass, LowPass }

        static double[] New(double seconds) { return new double[(int)Math.Ceiling(seconds * rate)]; }

        /// <summary>audio.ts tone(): one oscillator from level falling to silence over len.</summary>
        static double[] Simple(Wave wave, Func<double, double> freq, double level, double len)
        {
            var b = New(len + 0.02);
            Osc(b, wave, freq, Tone(level, len, 0), 0, len + 0.02);
            return b;
        }

        static Func<double, double> Fixed(double v) { return t => v; }

        /// <summary>Web Audio's linearRampToValueAtTime through (time, value) points, held after the last.</summary>
        static Func<double, double> Linear(List<double[]> points)
        {
            return t =>
            {
                for (int i = 1; i < points.Count; i++)
                    if (t < points[i][0]) return points[i - 1][1] + (points[i][1] - points[i - 1][1]) * (t - points[i - 1][0]) / (points[i][0] - points[i - 1][0]);
                return points[points.Count - 1][1];
            };
        }
        static Func<double, double> Exp(double from, double to, double t0, double t1) { return t => ExpAt(from, to, t0, t1, t); }

        /// <summary>Web Audio's exponentialRampToValueAtTime from (t0, from) to (t1, to).</summary>
        static double ExpAt(double from, double to, double t0, double t1, double t)
        {
            if (t <= t0) return from;
            if (t >= t1) return to;
            return from * Math.Pow(to / from, (t - t0) / (t1 - t0));
        }

        /// <summary>A gain set to level at start that falls to 0.0001 over len.</summary>
        static Func<double, double> Tone(double level, double len, double start) { return t => ExpAt(level, 0.0001, start, start + len, t); }

        static void Osc(double[] b, Wave wave, Func<double, double> freq, Func<double, double> gain, double start, double stop)
        {
            double phase = 0;
            int from = (int)(start * rate), to = Math.Min(b.Length, (int)(stop * rate));
            for (int n = from; n < to; n++)
            {
                double t = n / (double)rate;
                double dp = freq(t) / rate;
                double v;
                switch (wave)
                {
                    case Wave.Sine: v = Math.Sin(2 * Math.PI * phase); break;
                    case Wave.Triangle: v = 4 * Math.Abs(phase - 0.5) - 1; break;
                    case Wave.Square: v = (phase < 0.5 ? 1 : -1) + Blep(phase, dp) - Blep((phase + 0.5) % 1, dp); break;
                    default: v = 2 * phase - 1 - Blep(phase, dp); break;
                }
                b[n] += v * gain(t);
                phase = (phase + dp) % 1;
            }
        }

        /// <summary>PolyBLEP: smooths the jumps of a square or saw wave, as Web Audio's band-limited ones are.</summary>
        static double Blep(double t, double dt)
        {
            if (t < dt) { t /= dt; return t + t - t * t - 1; }
            if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
            return 0;
        }

        static void Noise(double[] b, Filter filter, Func<double, double> freq, double q, Func<double, double> gain, double start, double stop)
        {
            var src = new double[b.Length];
            int from = (int)(start * rate), to = Math.Min(b.Length, (int)(stop * rate));
            for (int n = from; n < to; n++) src[n] = noiseDice.NextDouble() * 2 - 1;
            if (filter != Filter.None) Biquad(src, filter, freq, q);
            for (int n = from; n < to; n++) b[n] += src[n] * gain(n / (double)rate);
        }

        /// <summary>A biquad as Web Audio's (the RBJ cookbook), its frequency able to move.</summary>
        static void Biquad(double[] x, Filter filter, Func<double, double> freq, double q)
        {
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int n = 0; n < x.Length; n++)
            {
                double w0 = 2 * Math.PI * Math.Min(freq(n / (double)rate), rate * 0.49) / rate;
                double cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q);
                double b0, b1, b2, a0 = 1 + alpha, a1 = -2 * cos, a2 = 1 - alpha;
                if (filter == Filter.BandPass) { b0 = alpha; b1 = 0; b2 = -alpha; }
                else if (filter == Filter.LowPass) { b0 = (1 - cos) / 2; b1 = 1 - cos; b2 = (1 - cos) / 2; }
                else { b0 = (1 + cos) / 2; b1 = -(1 + cos); b2 = (1 + cos) / 2; }
                double y = (b0 * x[n] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0;
                x2 = x1; x1 = x[n]; y2 = y1; y1 = y;
                x[n] = y;
            }
        }
    }
}

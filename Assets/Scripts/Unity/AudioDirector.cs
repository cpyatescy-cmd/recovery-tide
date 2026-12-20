using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// H4: procedural Audio Director (GDD 13.6 / A50). Synthesises every SFX clip, two ambience beds and two
    /// music loops at startup from seeded oscillators/noise (no external files, deterministic).
    /// Detects gameplay events from the deterministic sim log + cheap state deltas (never mutates the sim).
    /// Safe with no audio device / batch mode; WebGL starts sources after the first user click (title button).
    /// </summary>
    public class AudioDirector : MonoBehaviour
    {
        public const int SR = 22050;
        public static AudioDirector Instance { get; private set; }
        public static float MasterVol = 1.0f, SfxVol = 1.0f, MusicVol = 0.55f, AmbVol = 0.65f;
        public static bool Muted;
        public static bool Ready { get; private set; }
        public static int ClipCount { get; private set; }
        public static float SynthMs { get; private set; }
        public static string InitError = "";
        public static int FiredCount { get; private set; }
        public static string LastFired = "";
        public static bool LogFired;
        static readonly HashSet<string> loggedKeys = new HashSet<string>();

        static bool settingsLoaded;

        // public clip keys (GDD 13.6 set + ambience/music)
        public static readonly string[] SfxKeys = new string[]
        {
            "ui_hover", "ui_click", "ui_confirm", "ui_deny", "build_place", "build_complete", "recover_complete", "restore_complete",
            "haul_pickup", "haul_deliver", "rifle_shot", "mg_shot", "autocannon_shot", "tower_shot", "heli_gun", "explosion_small",
            "explosion_building", "raid_klaxon", "raid_repelled", "raid_escape", "convoy_dispatch", "convoy_horn", "convoy_arrive",
            "ambush_alert", "ambush_repelled", "convoy_lost", "cyber_alarm", "cyber_countered", "counter_hack_ok", "global_alert",
            "blockade_break", "strike_impact", "tier_up", "victory_sting", "defeat_sting"
        };
        public static readonly string[] LoopKeys = new string[] { "amb_wind", "amb_ops", "mus_calm", "mus_tension" };

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, float> cooldownUntil = new Dictionary<string, float>();
        readonly Dictionary<string, float> cooldownLen = new Dictionary<string, float>();
        AudioSource sfxSrc, windSrc, opsSrc, calmSrc, tensionSrc;

        Boot boot;
        RecoverySim boundSim;
        long lastTick = -1;
        int lastLogCount;
        int lastBuiltAlive, lastBldTotal, lastRecovered, lastRestored, lastRaidersAlive, lastCommandLevel;
        string lastOutcome = "playing";
        readonly Dictionary<int, double> raiderHp = new Dictionary<int, double>();
        float pollAcc;
        float windW, opsW, calmW, tensionW;
        float globalNextPlay;
        bool audioOk;

        // ================================================================ lifecycle
        void Awake()
        {
            Instance = this;
            LoadSettings();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (sfxSrc != null) { sfxSrc.Stop(); }
            if (windSrc != null) windSrc.Stop();
            if (opsSrc != null) opsSrc.Stop();
            if (calmSrc != null) calmSrc.Stop();
            if (tensionSrc != null) tensionSrc.Stop();
        }

        public void Setup(Boot bootRef)
        {
            boot = bootRef;
            if (audioOk) return;
            try
            {
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                int made = 0;
                for (int i = 0; i < SfxKeys.Length; i++)
                {
                    float[] data = RenderKey(SfxKeys[i]);
                    AudioClip c = AudioClip.Create("rt_" + SfxKeys[i], data.Length, 1, SR, false);
                    c.SetData(data, 0);
                    clips[SfxKeys[i]] = c; made++;
                }
                for (int i = 0; i < LoopKeys.Length; i++)
                {
                    float[] data = RenderKey(LoopKeys[i]);
                    AudioClip c = AudioClip.Create("rt_" + LoopKeys[i], data.Length, 1, SR, false);
                    c.SetData(data, 0);
                    clips[LoopKeys[i]] = c; made++;
                }
                sfxSrc = MakeSource("RT_Sfx", false);
                windSrc = MakeSource("RT_AmbWind", true); windSrc.clip = clips["amb_wind"];
                opsSrc = MakeSource("RT_AmbOps", true); opsSrc.clip = clips["amb_ops"];
                calmSrc = MakeSource("RT_MusicCalm", true); calmSrc.clip = clips["mus_calm"];
                tensionSrc = MakeSource("RT_MusicTension", true); tensionSrc.clip = clips["mus_tension"];
                // Looped sources start once the AudioListener is running (WebGL resumes its AudioContext on the first click).
                windSrc.Play(); opsSrc.Play(); calmSrc.Play(); tensionSrc.Play();
                windW = 0f; opsW = 0f; calmW = 0f; tensionW = 0f;
                sw.Stop();
                SynthMs = (float)sw.Elapsed.TotalMilliseconds;
                ClipCount = made;
                Ready = true; audioOk = true;
                ApplyVolumes();
                Debug.Log("[RecoveryTide] audio: ready clips=" + made + " synth=" + SynthMs.ToString("0.0", Inv) + "ms master=" + MasterVol.ToString("0.00", Inv) + " sfx=" + SfxVol.ToString("0.00", Inv) + " music=" + MusicVol.ToString("0.00", Inv) + " amb=" + AmbVol.ToString("0.00", Inv) + " muted=" + (Muted ? "1" : "0"));
            }
            catch (Exception e)
            {
                audioOk = false; Ready = false; InitError = e.GetType().Name + ": " + e.Message;
                Debug.LogWarning("[RecoveryTide] audio disabled (no audio device?): " + InitError);
            }
        }

        AudioSource MakeSource(string name, bool loop)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f; s.volume = 0f; s.priority = 128; s.mute = false;
            s.reverbZoneMix = 0f; s.dopplerLevel = 0f;
            return s;
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ================================================================ settings (PlayerPrefs)
        public static void LoadSettings()
        {
            if (settingsLoaded) return;
            settingsLoaded = true;
            try
            {
                MasterVol = Mathf.Clamp01(PlayerPrefs.GetFloat("rt_vol_master", 1.0f));
                SfxVol = Mathf.Clamp01(PlayerPrefs.GetFloat("rt_vol_sfx", 1.0f));
                MusicVol = Mathf.Clamp01(PlayerPrefs.GetFloat("rt_vol_music", 0.55f));
                AmbVol = Mathf.Clamp01(PlayerPrefs.GetFloat("rt_vol_amb", 0.65f));
                Muted = PlayerPrefs.GetInt("rt_mute", 0) == 1;
            }
            catch (Exception) { }
        }

        public static void SaveSettings()
        {
            try
            {
                PlayerPrefs.SetFloat("rt_vol_master", MasterVol);
                PlayerPrefs.SetFloat("rt_vol_sfx", SfxVol);
                PlayerPrefs.SetFloat("rt_vol_music", MusicVol);
                PlayerPrefs.SetFloat("rt_vol_amb", AmbVol);
                PlayerPrefs.SetInt("rt_mute", Muted ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
            ApplyVolumes();
        }

        public static void ApplyVolumes()
        {
            try { AudioListener.volume = Muted ? 0f : Mathf.Clamp01(MasterVol); } catch (Exception) { }
            if (Instance != null && Instance.audioOk) Instance.ApplySourceVolumes();
        }

        void ApplySourceVolumes() { /* per-frame crossfade sets source volumes; sfx volume applied per shot */ }

        // ================================================================ playback API
        public static void Play(string key, float vol = 1f)
        {
            if (!Ready || Instance == null || string.IsNullOrEmpty(key)) return;
            Instance.PlayInternal(key, vol);
        }

        public static void Ui(string key)
        {
            if (key == "confirm") Play("ui_confirm", 0.7f);
            else if (key == "deny") Play("ui_deny", 0.7f);
            else if (key == "hover") Play("ui_hover", 0.35f);
            else if (key == "click") Play("ui_click", 0.6f);
        }

        void PlayInternal(string key, float vol)
        {
            if (!audioOk || sfxSrc == null) return;
            AudioClip c;
            if (!clips.TryGetValue(key, out c) || c == null) return;
            float now = Time.unscaledTime;
            float until;
            if (cooldownUntil.TryGetValue(key, out until) && now < until) return;
            if (now < globalNextPlay) return;
            float cd = 0.05f;
            cooldownLen.TryGetValue(key, out cd);
            cooldownUntil[key] = now + Mathf.Max(0.03f, cd);
            globalNextPlay = now + 0.035f;
            float v = Mathf.Clamp01(SfxVol * vol);
            if (v <= 0.001f) return;
            try { sfxSrc.PlayOneShot(c, v); FiredCount++; LastFired = key; if (LogFired && loggedKeys.Add(key)) Debug.Log("[RecoveryTide] audio fired: " + key + " vol=" + v.ToString("0.00", Inv)); } catch (Exception) { }
        }

        void SetCooldown(string key, float secs) { cooldownLen[key] = secs; }

        // ================================================================ event detection
        void Update()
        {
            if (!audioOk) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            // crossfades
            float tier = 0f;
            if (boot != null && boot.Rig != null) tier = CameraMath.ClampTier(boot.Rig.Tier);
            bool tension = false;
            RecoverySim sim = boot != null ? boot.Sim : null;
            if (sim != null && sim.State != null && sim.State.Meta != null)
                tension = sim.State.Meta.CommandLevel >= 3 || lastRaidersAlive > 0;
            float tw = Mathf.MoveTowards(tensionW, tension ? 1f : 0f, dt * 0.6f);
            tensionW = tw; calmW = 1f - tw;
            float ow = Mathf.MoveTowards(opsW, tier >= 1f ? 1f : 0f, dt * 0.7f);
            opsW = ow; windW = 1f - ow;
            float master = Muted ? 0f : MasterVol;
            if (windSrc != null) windSrc.volume = Mathf.Clamp01(master * AmbVol * windW * 0.9f);
            if (opsSrc != null) opsSrc.volume = Mathf.Clamp01(master * AmbVol * opsW * 0.8f);
            if (calmSrc != null) calmSrc.volume = Mathf.Clamp01(master * MusicVol * calmW * 0.85f);
            if (tensionSrc != null) tensionSrc.volume = Mathf.Clamp01(master * MusicVol * tensionW * 0.85f);
            if (!gameObject.activeInHierarchy) return;

            pollAcc += dt;
            if (pollAcc < 0.15f) return;
            pollAcc = 0f;
            if (sim == null || sim.State == null) return;
            if (sim != boundSim || sim.TickCount < lastTick) Baseline(sim);
            lastTick = sim.TickCount;
            PollLog(sim);
            PollState(sim);
        }

        void Baseline(RecoverySim sim)
        {
            boundSim = sim;
            lastTick = sim.TickCount;
            lastLogCount = sim.State.Log != null ? sim.State.Log.Count : 0;
            SnapshotCounts(sim, out lastBuiltAlive, out lastBldTotal, out lastRecovered, out lastRestored, out lastRaidersAlive);
            lastCommandLevel = sim.State.Meta != null ? sim.State.Meta.CommandLevel : 0;
            lastOutcome = sim.State.Meta != null ? (sim.State.Meta.Outcome ?? "playing") : "playing";
            raiderHp.Clear();
        }

        static void SnapshotCounts(RecoverySim sim, out int builtAlive, out int bldTotal, out int recovered, out int restored, out int raidersAlive)
        {
            builtAlive = 0; bldTotal = 0; recovered = 0; restored = 0; raidersAlive = 0;
            ZoneState z = sim.GetZone(0);
            if (z == null) return;
            if (z.Buildings != null)
            {
                bldTotal = z.Buildings.Count;
                for (int i = 0; i < z.Buildings.Count; i++) { BuildingState b = z.Buildings[i]; if (b != null && b.Built && !b.Destroyed && b.Hp > 0) builtAlive++; }
            }
            if (z.Sites != null)
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    if (s == null) continue;
                    if (s.State == "Recovered" || s.State == "Restored") recovered++;
                    if (s.State == "Restored") restored++;
                }
            if (z.Raiders != null)
                for (int i = 0; i < z.Raiders.Count; i++) { RaiderState r = z.Raiders[i]; if (r != null && r.Hp > 0) raidersAlive++; }
        }

        void PollState(RecoverySim sim)
        {
            int builtAlive, bldTotal, recovered, restored, raidersAlive;
            SnapshotCounts(sim, out builtAlive, out bldTotal, out recovered, out restored, out raidersAlive);
            if (bldTotal > lastBldTotal) PlayInternal("build_place", 0.75f);
            if (builtAlive > lastBuiltAlive) PlayInternal("build_complete", 0.75f);
            if (recovered > lastRecovered) PlayInternal("recover_complete", 0.75f);
            if (restored > lastRestored) PlayInternal("restore_complete", 0.8f);
            if (bldTotal < lastBldTotal && lastBldTotal > 0) PlayInternal("explosion_building", 0.8f);

            // combat: raider HP decreases / deaths
            ZoneState z = sim.GetZone(0);
            if (z != null && z.Raiders != null)
            {
                int hit = 0, killed = 0;
                HashSet<int> alive = new HashSet<int>();
                for (int i = 0; i < z.Raiders.Count; i++)
                {
                    RaiderState r = z.Raiders[i];
                    if (r == null || r.Hp <= 0) continue;
                    alive.Add(r.Id);
                    double prev;
                    if (raiderHp.TryGetValue(r.Id, out prev))
                    {
                        if (r.Hp < prev - 1e-6) hit++;
                    }
                    else if (lastTick > 0) hit++;
                    raiderHp[r.Id] = r.Hp;
                }
                foreach (KeyValuePair<int, double> kv in raiderHp)
                {
                    if (!alive.Contains(kv.Key)) killed++;
                }
                // prune old raiders
                if (raiderHp.Count > alive.Count + 8)
                {
                    List<int> dead = new List<int>();
                    foreach (int id in raiderHp.Keys) if (!alive.Contains(id)) dead.Add(id);
                    for (int i = 0; i < dead.Count; i++) raiderHp.Remove(dead[i]);
                }
                if (killed > 0) PlayInternal("explosion_small", 0.8f);
                else if (hit > 0)
                {
                    int towers = 0;
                    for (int i = 0; i < z.Buildings.Count; i++) { BuildingState b = z.Buildings[i]; if (b != null && b.Type == "tower" && b.Built && !b.Destroyed) towers++; }
                    PlayInternal(towers > 0 && (sim.TickCount & 1) == 0 ? "tower_shot" : "rifle_shot", 0.5f);
                }
            }

            int lvl = sim.State.Meta != null ? sim.State.Meta.CommandLevel : 0;
            if (lvl > lastCommandLevel) PlayInternal("tier_up", 0.9f);
            lastCommandLevel = lvl;
            string outcome = sim.State.Meta != null ? (sim.State.Meta.Outcome ?? "playing") : "playing";
            if (outcome != lastOutcome)
            {
                if (outcome == "victory") PlayInternal("victory_sting", 1.0f);
                else if (outcome != "playing") PlayInternal("defeat_sting", 1.0f);
                lastOutcome = outcome;
            }
            lastBuiltAlive = builtAlive; lastBldTotal = bldTotal; lastRecovered = recovered; lastRestored = restored; lastRaidersAlive = raidersAlive;
        }

        void PollLog(RecoverySim sim)
        {
            List<LogEntry> log = sim.State.Log;
            if (log == null) return;
            if (lastLogCount > log.Count) { lastLogCount = log.Count; return; }
            int played = 0;
            for (int i = lastLogCount; i < log.Count && played < 3; i++)
            {
                LogEntry e = log[i];
                if (e == null || string.IsNullOrEmpty(e.Text)) continue;
                string key = ClassifyLog(e.Text, e.Kind);
                if (key != null) { PlayInternal(key, key == "raid_klaxon" || key == "global_alert" || key == "strike_impact" ? 0.85f : 0.65f); played++; }
            }
            lastLogCount = log.Count;
        }

        static string ClassifyLog(string text, string kind)
        {
            string t = text.ToUpperInvariant();
            if (t.Contains("VICTORY")) return "victory_sting";
            if (t.Contains("DEFEAT")) return "defeat_sting";
            if (t.Contains("RAID INCOMING") || t.Contains("RAIDERS INBOUND") || t.Contains("PROBING THE")) return "raid_klaxon";
            if (t.Contains("RAID REPELLED")) return "raid_repelled";
            if (t.Contains("ESCAPED") || t.Contains("RAIDER ESCAPES")) return "raid_escape";
            if (t.Contains("AMBUSH REPELLED")) return "ambush_repelled";
            if (t.Contains("AMBUSH")) return "ambush_alert";
            if (t.Contains("CONVOY LOST") || t.Contains("CONVOY #") && t.Contains("LOST")) return "convoy_lost";
            if (t.Contains("CONVOY ARRIVED")) return "convoy_arrive";
            if (t.Contains("CONVOY #") && (t.Contains("DISPATCH") || t.Contains("EN ROUTE"))) return "convoy_dispatch";
            if (t.Contains("GLOBAL LIFT ARRIVED")) return "convoy_arrive";
            if (t.Contains("TRADE BLOCKADE BROKEN")) return "blockade_break";
            if (t.Contains("STRATEGIC STRIKE") || t.Contains("COUNTERFORCE STRIKE") || t.Contains("STILL WATER STRIKE")) return "strike_impact";
            if (t.Contains("TRADE BLOCKADE") || t.Contains("ULTIMATUM") || t.Contains("WMD") || t.Contains("CAPITULATED") || t.Contains("GLOBAL COMMAND")) return "global_alert";
            if (t.Contains("COUNTER-HACK") || t.Contains("COUNTER HACK")) return "counter_hack_ok";
            if (t.Contains("CYBER") || t.Contains("GHOST ORDERS") || t.Contains("SIGNAL CORPS") || t.Contains("SPOOFED")) return "cyber_alarm";
            if (t.Contains("DESTROYED IN") || t.Contains("DESTROYED")) return "explosion_building";
            if (t.Contains("RESTORED")) return "restore_complete";
            if (t.Contains("RECOVERED") && (t.Contains("SITE") || t.Contains("CACHE"))) return "recover_complete";
            if (t.Contains("RESEARCH COMPLETE") || t.Contains("BUILT") || t.Contains("COMPLETE.")) return "ui_confirm";
            if (t.Contains("SECURED")) return "tier_up";
            return null;
        }

        // ================================================================ synthesis (pure, offline, deterministic)
        static float[] RenderKey(string key)
        {
            float[] d;
            switch (key)
            {
                case "ui_hover": d = Tone(880, 990, 0.045f, 0.22f, 0, 0.004f, 0.03f); break;
                case "ui_click": d = Mix(Noise(0.035f, 0.35f, 4200f, 0.001f, 0.03f, 11), Tone(720, 560, 0.055f, 0.32f, 0, 0.003f, 0.04f)); break;
                case "ui_confirm": d = Seq(Tone(523.25f, 523.25f, 0.075f, 0.34f, 0, 0.004f, 0.04f), Tone(783.99f, 783.99f, 0.14f, 0.34f, 0, 0.004f, 0.1f)); break;
                case "ui_deny": d = Seq(Tone(233.08f, 207.65f, 0.09f, 0.3f, 1, 0.004f, 0.04f), Tone(185f, 155.56f, 0.16f, 0.3f, 1, 0.004f, 0.12f)); break;
                case "build_place": d = Mix(Noise(0.1f, 0.55f, 1100f, 0.002f, 0.09f, 21), Tone(120, 70, 0.16f, 0.5f, 0, 0.003f, 0.13f)); break;
                case "build_complete": d = Seq(Tone(440, 440, 0.085f, 0.32f, 3, 0.004f, 0.05f), Tone(659.25f, 659.25f, 0.085f, 0.32f, 3, 0.004f, 0.05f), Tone(880, 880, 0.24f, 0.32f, 3, 0.004f, 0.2f)); break;
                case "recover_complete": d = Mix(Noise(0.07f, 0.45f, 3600f, 0.001f, 0.06f, 31), Seq(Tone(698.46f, 698.46f, 0.08f, 0.3f, 0, 0.004f, 0.05f), Tone(1046.5f, 1046.5f, 0.16f, 0.3f, 0, 0.004f, 0.12f))); break;
                case "restore_complete": d = Seq(Tone(293.66f, 440f, 0.22f, 0.36f, 3, 0.02f, 0.08f), Tone(440f, 659.25f, 0.26f, 0.34f, 3, 0.01f, 0.1f), Tone(659.25f, 880f, 0.34f, 0.3f, 0, 0.01f, 0.26f)); break;
                case "haul_pickup": d = Mix(Noise(0.09f, 0.5f, 620f, 0.002f, 0.08f, 41), Tone(150, 92, 0.14f, 0.46f, 0, 0.003f, 0.11f)); break;
                case "haul_deliver": d = Seq(Tone(1174.66f, 1174.66f, 0.055f, 0.28f, 0, 0.003f, 0.04f), Tone(880, 880, 0.055f, 0.28f, 0, 0.003f, 0.04f), Tone(1479.98f, 1479.98f, 0.14f, 0.28f, 0, 0.003f, 0.11f)); break;
                case "rifle_shot": d = Mix(Noise(0.07f, 0.5f, 5400f, 0.0005f, 0.06f, 51), Tone(240, 120, 0.055f, 0.3f, 2, 0.001f, 0.05f)); break;
                case "mg_shot": d = Burst(3, 0.055f, "mg"); break;
                case "autocannon_shot": d = Mix(Noise(0.16f, 0.6f, 2600f, 0.001f, 0.14f, 61), Tone(96, 48, 0.2f, 0.6f, 2, 0.001f, 0.17f)); break;
                case "tower_shot": d = Mix(Noise(0.11f, 0.5f, 3400f, 0.001f, 0.1f, 71), Tone(170, 72, 0.16f, 0.5f, 2, 0.001f, 0.13f)); break;
                case "heli_gun": d = Burst(5, 0.042f, "heli"); break;
                case "explosion_small": d = Mix(Noise(0.42f, 0.8f, 1400f, 0.002f, 0.36f, 81), Tone(90, 38, 0.5f, 0.8f, 0, 0.002f, 0.42f)); break;
                case "explosion_building": d = Mix(Mix(Noise(0.95f, 0.85f, 720f, 0.004f, 0.85f, 91), Tone(72, 26, 1.0f, 0.85f, 0, 0.004f, 0.9f)), Noise(0.35f, 0.6f, 0.4f, 320f, 2900f, 0.004f, 0.5f, 93)); break;
                case "raid_klaxon": d = Klaxon(0.95f); break;
                case "raid_repelled": d = Seq(Tone(523.25f, 523.25f, 0.09f, 0.32f, 3, 0.004f, 0.04f), Tone(659.25f, 659.25f, 0.09f, 0.32f, 3, 0.004f, 0.04f), Tone(783.99f, 783.99f, 0.26f, 0.34f, 3, 0.004f, 0.2f)); break;
                case "raid_escape": d = Seq(Tone(440, 392, 0.12f, 0.3f, 1, 0.004f, 0.05f), Tone(349.23f, 293.66f, 0.24f, 0.3f, 1, 0.004f, 0.17f)); break;
                case "convoy_dispatch": d = Mix(Noise(0.055f, 0.35f, 2800f, 0.001f, 0.05f, 101), Seq(Tone(1244.5f, 1318.5f, 0.07f, 0.26f, 0, 0.003f, 0.04f), Tone(1568f, 1568f, 0.1f, 0.26f, 0, 0.003f, 0.06f))); break;
                case "convoy_horn": d = Seq(Tone(196, 196, 0.3f, 0.42f, 2, 0.03f, 0.06f), Tone(246.94f, 246.94f, 0.38f, 0.42f, 2, 0.03f, 0.24f)); break;
                case "convoy_arrive": d = Seq(Tone(880, 880, 0.09f, 0.3f, 0, 0.004f, 0.05f), Tone(1174.66f, 1174.66f, 0.2f, 0.3f, 0, 0.004f, 0.15f)); break;
                case "ambush_alert": d = Stutter(3, 0.08f); break;
                case "ambush_repelled": d = Seq(Tone(587.33f, 587.33f, 0.08f, 0.32f, 3, 0.004f, 0.04f), Tone(880, 880, 0.2f, 0.34f, 3, 0.004f, 0.15f)); break;
                case "convoy_lost": d = Seq(Tone(329.63f, 329.63f, 0.26f, 0.4f, 2, 0.02f, 0.08f), Tone(246.94f, 233.08f, 0.44f, 0.4f, 2, 0.02f, 0.3f)); break;
                case "cyber_alarm": d = Seq(Tone(932, 523, 0.16f, 0.34f, 1, 0.004f, 0.05f), Tone(784, 440, 0.16f, 0.34f, 1, 0.004f, 0.05f), Tone(932, 523, 0.22f, 0.34f, 1, 0.004f, 0.12f)); break;
                case "cyber_countered": d = Seq(Tone(587.33f, 880, 0.12f, 0.3f, 3, 0.004f, 0.05f), Tone(880, 1174.66f, 0.2f, 0.3f, 3, 0.004f, 0.14f)); break;
                case "counter_hack_ok": d = Mix(Noise(0.12f, 0.4f, 5200f, 0.001f, 0.1f, 111), Seq(Tone(698.46f, 1046.5f, 0.13f, 0.3f, 1, 0.004f, 0.05f), Tone(1046.5f, 1396.9f, 0.22f, 0.3f, 1, 0.004f, 0.15f))); break;
                case "global_alert": d = Mix(Mix(Tone(98, 73.42f, 1.15f, 0.55f, 2, 0.08f, 0.5f), Tone(146.83f, 110f, 1.15f, 0.32f, 2, 0.08f, 0.5f)), Noise(0.7f, 0.22f, 380f, 0.05f, 0.6f, 121)); break;
                case "blockade_break": d = Mix(Sweep(220, 990, 0.55f, 0.34f), Seq(Tone(659.25f, 659.25f, 0.09f, 0.3f, 3, 0.004f, 0.04f), Tone(987.77f, 987.77f, 0.24f, 0.32f, 3, 0.004f, 0.18f))); break;
                case "strike_impact": d = Mix(Mix(Noise(1.1f, 0.85f, 560f, 0.004f, 1.0f, 131), Tone(62, 27, 1.25f, 0.9f, 0, 0.004f, 1.1f)), Noise(0.5f, 0.6f, 0.4f, 220f, 4200f, 0.003f, 0.2f, 133)); break;
                case "tier_up": d = Mix(Arpeggio(new float[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.085f, 0.3f), Pad(new float[] { 261.63f, 329.63f, 392f, 523.25f }, 0.8f, 0.1f, 0.05f, 0.7f)); break;
                case "victory_sting": d = Mix(Pad(new float[] { 261.63f, 329.63f, 392f, 523.25f, 659.25f }, 1.8f, 0.16f, 0.35f, 1.6f), Arpeggio(new float[] { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f }, 0.11f, 0.22f)); break;
                case "defeat_sting": d = Mix(Pad(new float[] { 220f, 261.63f, 329.63f, 174.61f }, 2.0f, 0.2f, 0.4f, 1.8f), Arpeggio(new float[] { 440f, 349.23f, 293.66f, 220f }, 0.22f, 0.2f)); break;
                case "amb_wind": d = AmbWind(4.0f); break;
                case "amb_ops": d = AmbOps(4.0f); break;
                case "mus_calm": d = MusCalm(16.0f); break;
                case "mus_tension": d = MusTension(12.0f); break;
                default: d = Tone(440, 440, 0.05f, 0.2f, 0, 0.002f, 0.03f); break;
            }
            return Normalize(d, 0.86f);
        }

        // ---------------------------------------------------------------- DSP helpers
        static float[] New(int n) { return new float[n]; }
        static int N(float dur) { return Mathf.Max(1, (int)(dur * SR)); }
        static float Env(int i, int n, float a, float r)
        {
            float t = i / (float)SR, dur = n / (float)SR;
            float e = 1f;
            if (a > 0f && t < a) e = t / a;
            if (r > 0f && t > dur - r) e = Mathf.Min(e, Mathf.Max(0f, (dur - t) / r));
            return e;
        }
        static float Wave(int w, float phase)
        {
            float p = phase - Mathf.Floor(phase);
            switch (w)
            {
                case 1: return Mathf.Sin(p * 6.2831853f) >= 0f ? 0.8f : -0.8f;
                case 2: return (p * 2f - 1f) * 0.8f;
                case 3: return Mathf.Abs(p * 4f - 2f) - 1f;
                default: return Mathf.Sin(p * 6.2831853f);
            }
        }
        static float[] Tone(float f0, float f1, float dur, float vol, int wave, float attack, float release)
        {
            int n = N(dur); float[] o = New(n); double ph = 0; float logR = Mathf.Log(Mathf.Max(1f, f1) / Mathf.Max(1f, f0));
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n; float f = f0 * Mathf.Exp(logR * t);
                ph += f / SR;
                float s = Wave(wave, (float)ph);
                // soft second harmonic for body
                s += 0.18f * Wave(wave, (float)(ph * 2.0));
                o[i] = s * vol * Env(i, n, attack, release);
            }
            return o;
        }
        static float[] Noise(float dur, float vol, float lpHz, float attack, float release, int seed)
        {
            return Noise(0f, dur, vol, lpHz, 0f, attack, release, seed);
        }
        static float[] Noise(float delay, float dur, float vol, float lpHz, float hpHz, float attack, float release, int seed)
        {
            int n = N(dur), skip = N(delay); float[] o = New(skip + n);
            uint st = (uint)(seed * 2654435761u + 12345u);
            float a = Mathf.Clamp01(2f * Mathf.PI * lpHz / SR), lp = 0f;
            float hpA = Mathf.Clamp01(2f * Mathf.PI * Mathf.Max(0f, hpHz) / SR), hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                st ^= st << 13; st ^= st >> 17; st ^= st << 5;
                float x = ((st & 0xFFFFFF) / 8388608f) - 1f;
                lp += a * (x - lp);
                if (hpHz > 0f) { hp += hpA * (lp - hp); x = lp - hp; } else x = lp;
                prev = x;
                o[skip + i] = x * vol * Env(i, n, attack, release);
            }
            return o;
        }
        static float[] Mix(float[] a, float[] b)
        {
            int n = Mathf.Max(a.Length, b.Length); float[] o = New(n);
            for (int i = 0; i < n; i++) { float s = 0f; if (i < a.Length) s += a[i]; if (i < b.Length) s += b[i]; o[i] = s; }
            return o;
        }
        static float[] Seq(params float[][] parts)
        {
            int tot = 0; for (int i = 0; i < parts.Length; i++) tot += parts[i].Length;
            float[] o = New(tot); int k = 0;
            for (int p = 0; p < parts.Length; p++) { Array.Copy(parts[p], 0, o, k, parts[p].Length); k += parts[p].Length; }
            return o;
        }
        static float[] Sweep(float f0, float f1, float dur, float vol)
        {
            return Tone(f0, f1, dur, vol, 0, 0.01f, dur * 0.5f);
        }
        static float[] Burst(int count, float gap, string kind)
        {
            float shotDur = kind == "heli" ? 0.035f : 0.04f;
            List<float> all = new List<float>();
            for (int k = 0; k < count; k++)
            {
                float[] s = Noise(0.04f, 0.42f, kind == "heli" ? 4800f : 4400f, 0.0005f, 0.03f, 200 + k * 7);
                all.AddRange(s);
                int gapSamples = Mathf.Max(0, N(gap) - s.Length);
                for (int i = 0; i < gapSamples; i++) all.Add(0f);
            }
            return all.ToArray();
        }
        static float[] Stutter(int count, float gap)
        {
            List<float> all = new List<float>();
            for (int k = 0; k < count; k++)
            {
                float[] s = Noise(0.045f, 0.5f, 3200f, 0.0008f, 0.035f, 300 + k * 11);
                all.AddRange(s);
                int gapSamples = Mathf.Max(0, N(gap) - s.Length);
                for (int i = 0; i < gapSamples; i++) all.Add(0f);
            }
            return all.ToArray();
        }
        static float[] Klaxon(float dur)
        {
            int n = N(dur); float[] o = New(n); double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float hi = (Mathf.Sin(t * 6.2831853f * 2.6f) > 0f) ? 660f : 495f;
                ph += hi / SR;
                float e = Env(i, n, 0.03f, 0.2f);
                float s = Wave(2, (float)ph) * 0.75f + Wave(1, (float)(ph * 0.5)) * 0.25f;
                o[i] = s * 0.42f * e;
            }
            return o;
        }
        static float[] Arpeggio(float[] freqs, float noteDur, float vol)
        {
            float[][] parts = new float[freqs.Length][];
            for (int i = 0; i < freqs.Length; i++) parts[i] = Tone(freqs[i], freqs[i], noteDur, vol, 3, 0.004f, noteDur * 0.5f);
            return Seq(parts);
        }
        static float[] Pad(float[] freqs, float dur, float attack, float release, float sustainSecs)
        {
            int n = N(dur); float[] o = New(n);
            for (int f = 0; f < freqs.Length; f++)
            {
                float fr = freqs[f], det = 1f + 0.003f * (f - freqs.Length * 0.5f);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SR;
                    float e = Env(i, n, attack, release);
                    float sw = Mathf.Sin(t * 6.2831853f * 0.15f + f) * 0.0015f + 1f;
                    o[i] += (Mathf.Sin(t * 6.2831853f * fr * det * sw) + 0.25f * Mathf.Sin(t * 6.2831853f * fr * 2f * det)) * 0.11f * e;
                }
            }
            return o;
        }
        static float[] Loopify(float[] src, int n, int xf)
        {
            float[] o = New(n);
            Array.Copy(src, 0, o, 0, n);
            for (int i = 0; i < xf && i < n && n + i < src.Length; i++)
            {
                float t = i / (float)xf;
                o[i] = src[i] * t + src[n + i] * (1f - t);
            }
            return o;
        }
        static float[] AmbWind(float dur)
        {
            int n = N(dur), xf = N(0.5f); float[] raw = New(n + xf);
            uint st = 0x51F3A7u; float lp = 0f, lp2 = 0f;
            float a = Mathf.Clamp01(2f * Mathf.PI * 420f / SR), a2 = Mathf.Clamp01(2f * Mathf.PI * 1800f / SR);
            for (int i = 0; i < n + xf; i++)
            {
                st ^= st << 13; st ^= st >> 17; st ^= st << 5;
                float x = ((st & 0xFFFFFF) / 8388608f) - 1f;
                lp += a * (x - lp); lp2 += a2 * (lp - lp2);
                float t = i / (float)SR;
                float lfo = 0.62f + 0.25f * Mathf.Sin(t * 0.785398f) + 0.13f * Mathf.Sin(t * 0.3927f + 1.3f);
                raw[i] = lp2 * 0.42f * lfo;
            }
            return Loopify(raw, n, xf);
        }
        static float[] AmbOps(float dur)
        {
            int n = N(dur), xf = N(0.5f); float[] raw = New(n + xf);
            uint st = 0xBEEF11u; float bp = 0f;
            for (int i = 0; i < n + xf; i++)
            {
                float t = i / (float)SR;
                st ^= st << 13; st ^= st >> 17; st ^= st << 5;
                float nz = ((st & 0xFFFFFF) / 8388608f) - 1f;
                bp += 0.02f * (nz - bp);
                float hum = Mathf.Sin(t * 6.2831853f * 55f) * 0.16f + Mathf.Sin(t * 6.2831853f * 110f) * 0.08f + Mathf.Sin(t * 6.2831853f * 165f) * 0.035f;
                float pulse = 0.85f + 0.15f * Mathf.Sin(t * 6.2831853f * 0.5f);
                raw[i] = (hum + bp * 0.5f) * 0.5f * pulse;
            }
            return Loopify(raw, n, xf);
        }
        static float[] MusCalm(float dur)
        {
            // four 4-second chords (Cmaj7, Am7, Fmaj7, G6) with soft eighth pulses, crossfaded for a seamless loop
            int n = N(dur), xf = N(0.6f); float[] raw = New(n + xf);
            float[][] chords = new float[][]
            {
                new float[] { 130.81f, 196f, 246.94f, 329.63f },
                new float[] { 110f, 164.81f, 196f, 261.63f },
                new float[] { 87.31f, 130.81f, 174.61f, 220f },
                new float[] { 98f, 146.83f, 196f, 246.94f }
            };
            for (int i = 0; i < n + xf; i++)
            {
                float t = i / (float)SR;
                int ch = Mathf.Min(3, (int)(t / 4f) % 4);
                float tc = t - ((int)(t / 4f)) * 4f;
                float ce = Mathf.Clamp01(tc / 0.9f) * Mathf.Clamp01((4f - tc) / 0.9f);
                float s = 0f;
                for (int v = 0; v < 4; v++)
                {
                    float fr = chords[ch][v];
                    s += (Mathf.Sin(t * 6.2831853f * fr) + 0.22f * Mathf.Sin(t * 6.2831853f * fr * 2f)) * 0.11f;
                }
                s *= ce * 0.75f;
                // slow heartbeat pulse every 1 s on the root
                float pt = t - Mathf.Floor(t);
                float pulse = Mathf.Sin(pt * 6.2831853f * 3f) * Mathf.Exp(-pt * 9f) * 0.12f;
                s += pulse * Mathf.Sin(t * 6.2831853f * chords[ch][0] * 2f);
                raw[i] = s;
            }
            return Loopify(raw, n, xf);
        }
        static float[] MusTension(float dur)
        {
            int n = N(dur), xf = N(0.6f); float[] raw = New(n + xf);
            float[] bass = { 110f, 110f, 130.81f, 110f, 98f, 98f, 123.47f, 98f, 110f, 110f, 146.83f, 110f, 130.81f, 130.81f, 116.54f, 98f };
            for (int i = 0; i < n + xf; i++)
            {
                float t = i / (float)SR;
                int step = (int)(t / 0.75f) % bass.Length;
                float ts = t - Mathf.Floor(t / 0.75f) * 0.75f;
                float e = Mathf.Clamp01(ts / 0.02f) * Mathf.Exp(-ts * 3.2f);
                float f = bass[step];
                float s = (Wave(2, t * f) * 0.22f + Wave(0, t * f * 0.5f) * 0.18f) * e;
                s += Mathf.Sin(t * 6.2831853f * 220f + Mathf.Sin(t * 6.2831853f * 0.25f) * 2f) * 0.045f;
                // sparse ticking (off-beat)
                float tick = Mathf.Abs(Mathf.Sin(t * 6.2831853f * 1.3333f));
                if (tick > 0.985f) s += 0.06f * Mathf.Sin(t * 6.2831853f * 3200f);
                raw[i] = s * 0.85f;
            }
            return Loopify(raw, n, xf);
        }
        static float[] Normalize(float[] a, float peak)
        {
            float mx = 0f; for (int i = 0; i < a.Length; i++) { float v = Mathf.Abs(a[i]); if (v > mx) mx = v; }
            if (mx > 1e-6f) { float k = peak / mx; for (int i = 0; i < a.Length; i++) a[i] *= k; }
            for (int i = 0; i < a.Length; i++) if (float.IsNaN(a[i]) || float.IsInfinity(a[i])) a[i] = 0f;
            return a;
        }

        // ================================================================ headless self-test (A50)
        /// <summary>Pure synthesis check (no audio device needed): every GDD 13.6 clip key + loops renders non-silent finite PCM.</summary>
        public static string SelfTest()
        {
            int n = 0; float minRms = 9f, maxPeak = 0f; string bad = "";
            for (int pass = 0; pass < 2; pass++)
            {
                string[] keys = pass == 0 ? SfxKeys : LoopKeys;
                for (int k = 0; k < keys.Length; k++)
                {
                    float[] d = RenderKey(keys[k]);
                    if (d == null || d.Length < 64) { bad += keys[k] + ":short "; continue; }
                    double sum = 0.0; float pk = 0f; bool nan = false;
                    for (int i = 0; i < d.Length; i++) { float v = d[i]; if (float.IsNaN(v) || float.IsInfinity(v)) nan = true; sum += v * v; if (Mathf.Abs(v) > pk) pk = Mathf.Abs(v); }
                    float rms = (float)Math.Sqrt(sum / d.Length);
                    if (nan || rms < 0.01f || pk > 1.0f) bad += keys[k] + ":(nan=" + nan + ",rms=" + rms.ToString("0.000", Inv) + ",pk=" + pk.ToString("0.00", Inv) + ") ";
                    if (rms < minRms) minRms = rms;
                    if (pk > maxPeak) maxPeak = pk;
                    n++;
                }
            }
            string res = "audio selftest clips=" + n + " minRms=" + minRms.ToString("0.000", Inv) + " maxPeak=" + maxPeak.ToString("0.00", Inv) + " bad=[" + bad.Trim() + "]";
            return res;
        }

        // Build a compact summary for the HUD tooltip / dump.
        public static string StatusLine()
        {
            if (!Ready) return "audio unavailable" + (InitError.Length > 0 ? (" (" + InitError + ")") : "");
            return "clips=" + ClipCount + " fired=" + FiredCount + " distinct=" + loggedKeys.Count + " last=" + (LastFired ?? "-") + " synth=" + SynthMs.ToString("0.0", Inv) + "ms" + (Muted ? " MUTED" : "");
        }
    }
}

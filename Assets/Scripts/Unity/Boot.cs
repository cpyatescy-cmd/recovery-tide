using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// Recovery Tide runtime boot (R8a2: local 3D zone diorama + RecoverySim gameplay controller; IMGUI HUD is R8b).
    /// CLI (raw or after "--", TECH_SPEC 5.1): --seed=&lt;int&gt; (20261218), --zone=&lt;zoneId&gt; (0),
    /// --cam=yaw,pitch,d[,fx,fy], --shot=&lt;abs png&gt;, --shot-frames=&lt;N&gt; (24), --demo=none|closeup|tactical|overview|rotated|raid|event_modal,
    /// --sim-to=&lt;secs&gt;, --paused=1, --speed=1|2|4, --showcase=1 (R7 art showcase instead of sim), --no-hud, --night=1, --save-dir=&lt;dir&gt;.
    /// Logs "[RecoveryTide] boot ok", "[RecoveryTide] world ready: ...", "[RecoveryTide] gameplay ready: ...",
    /// "[RecoveryTide] screenshot saved: &lt;path&gt;" then quits.
    /// Lighting: sun (soft shadows 0.85, 2 cascades, distance 280, Euler 50,34,0), trilight ambient via RenderSettings +
    /// _RT_AmbientSky/Equator/Ground globals, exponential fog 0.0011, background #26302C-ish; SetNight(bool) switches.
    /// </summary>
    public class Boot : MonoBehaviour
    {
        public static bool Ready { get; private set; }
        public static string ShotPath = "";
        public static int ShotFrames = 24;
        public static bool NoHud = false;
        public static Boot Instance { get; private set; }

        // day / night lighting (Afterfall-verified values, Recovery Tide palette)
        static readonly Color DaySunColor = new Color(1.0f, 0.95f, 0.84f);
        const float DaySunIntensity = 1.15f;
        static readonly Color DayAmbientSky = new Color(0.60f, 0.64f, 0.70f);
        static readonly Color DayAmbientEquator = new Color(0.46f, 0.48f, 0.50f);
        static readonly Color DayAmbientGround = new Color(0.30f, 0.31f, 0.30f);
        static readonly Color DayFog = new Color(0.42f, 0.50f, 0.48f);
        static readonly Color DayBackground = new Color(0.149f, 0.188f, 0.173f);     // ~#26302C dark slate/olive

        static readonly Color NightSunColor = new Color(0.70f, 0.80f, 1.0f);
        const float NightSunIntensity = 0.55f;
        static readonly Color NightAmbientSky = new Color(0.32f, 0.39f, 0.56f);
        static readonly Color NightAmbientEquator = new Color(0.22f, 0.27f, 0.40f);
        static readonly Color NightAmbientGround = new Color(0.14f, 0.17f, 0.26f);
        static readonly Color NightFog = new Color(0.16f, 0.21f, 0.28f);
        static readonly Color NightBackground = new Color(0.075f, 0.10f, 0.15f);

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        string[] args;
        bool capturing;
        Light sun;
        Camera cam;
        CameraRig rig;
        WorldView view;
        RecoverySim sim;
        GameController controller;
        GameHud hud;
        StrategicView strategic;
        bool strategicFog;
        bool nightMode;
        int seed = Seeds.DefaultCampaignSeed;
        int zoneId = 0;
        string demoName = "none";
        bool showcase;
        bool titleOnLaunch;
        string scenarioArg = "";
        AudioDirector audioDir;
        public bool ShowTitle { get { return titleOnLaunch; } }

        public CameraRig Rig { get { return rig; } }
        public WorldView View { get { return view; } }
        public RecoverySim Sim { get { return sim; } }
        public GameController Controller { get { return controller; } }
        public GameHud Hud { get { return hud; } }
        public StrategicView Strategic { get { return strategic; } }
        public bool NightMode { get { return nightMode; } }
        public bool Showcase { get { return showcase; } }

        static Dictionary<string, string> urlArgs;
        /// <summary>WebGL/shareable links: reads ?key=value&... from Application.absoluteURL (e.g. ?scenario=global&amp;title=0&amp;autoplay=20).</summary>
        static void ParseUrlArgs()
        {
            urlArgs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string url = Application.absoluteURL;
                if (string.IsNullOrEmpty(url)) return;
                int q = url.IndexOf('?');
                if (q < 0) return;
                string qs = url.Substring(q + 1);
                int hash = qs.IndexOf('#');
                if (hash >= 0) qs = qs.Substring(0, hash);
                string[] parts = qs.Split('&');
                for (int i = 0; i < parts.Length; i++)
                {
                    string kv = parts[i];
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = Uri.UnescapeDataString(kv.Substring(0, eq));
                    string v = eq + 1 < kv.Length ? Uri.UnescapeDataString(kv.Substring(eq + 1)) : "";
                    urlArgs[k] = v;
                }
            }
            catch (Exception) { }
        }

        /// <summary>Reads --key=value from the raw command line (after or before "--"), falling back to ?key=value URL query parameters (WebGL / demo links).</summary>
        public static string CliVal(string key, string def)
        {
            string[] a = Environment.GetCommandLineArgs();
            string pre = "--" + key + "=";
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != null && a[i].StartsWith(pre, StringComparison.Ordinal))
                    return a[i].Substring(pre.Length).Trim('"');
            }
            if (urlArgs != null)
            {
                string v;
                if (urlArgs.TryGetValue(key, out v)) return v;
            }
            return def;
        }

        static int CliInt(string key, int def)
        {
            int v;
            if (int.TryParse(CliVal(key, ""), NumberStyles.Integer, Inv, out v)) return v;
            return def;
        }

        static double ParseDouble(string s, double def)
        {
            double v;
            if (double.TryParse(s.Trim(), NumberStyles.Float, Inv, out v)) return v;
            return def;
        }

        // ================================================================ lifecycle
        void Awake()
        {
            Instance = this;
            ParseUrlArgs();
            args = Environment.GetCommandLineArgs();
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
            SetupLighting();
            SetupCameraAndViews();
            // H4: procedural audio director (synthesised SFX / ambience / music; safe when muted or no device)
            GameObject ago = new GameObject("AudioDirector");
            ago.transform.SetParent(transform, false);
            audioDir = ago.AddComponent<AudioDirector>();
            if (CliVal("mute", "0") == "1") AudioDirector.Muted = true;
            audioDir.Setup(this);
            HudTheme.OnUiSound = delegate(string k) { AudioDirector.Ui(k); };
            AudioDirector.LogFired = CliVal("audiolog", "0") == "1";
            if (CliVal("audiotest", "0") == "1") Debug.Log("[RecoveryTide] " + AudioDirector.SelfTest());
            ShotPath = CliVal("shot", "");
            int frames = CliInt("shot-frames", 24);
            ShotFrames = Mathf.Clamp(frames, 1, 600);
            NoHud = CliVal("no-hud", "0") == "1";
            Ready = true;
            Debug.Log("[RecoveryTide] boot ok");
            Debug.Log("[RecoveryTide] boot: args=" + args.Length + " screen=" + Screen.width + "x" + Screen.height +
                      " gfx=" + SystemInfo.graphicsDeviceType + " rp=" + (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "none"));
        }

        void SetupLighting()
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowDistance = 280f;

            GameObject sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = DaySunColor;
            sun.intensity = DaySunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.4f;
            sun.shadowNearPlane = 0.2f;
            // Unity directional light shines along its local +Z; Euler(50, 34, 0) matches the verified Afterfall/Godot sun.
            sunGo.transform.rotation = Quaternion.Euler(50f, 34f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0011f;
            ApplyAmbient(DaySunColor, DaySunIntensity, DayAmbientSky, DayAmbientEquator, DayAmbientGround, DayFog, DayBackground);
        }

        void ApplyAmbient(Color sunCol, float sunInt, Color sky, Color equator, Color ground, Color fogCol, Color bg)
        {
            if (sun != null) { sun.color = sunCol; sun.intensity = sunInt; }
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.fogColor = fogCol;
            // Recovery Tide URP shaders read these trilight ambient globals directly.
            Shader.SetGlobalColor("_RT_AmbientSky", sky);
            Shader.SetGlobalColor("_RT_AmbientEquator", equator);
            Shader.SetGlobalColor("_RT_AmbientGround", ground);
            if (cam != null) cam.backgroundColor = bg;
        }

        /// <summary>Switches day/night lighting (sun, trilight ambient + globals, fog, clear colour) and repaints the ground texture.</summary>
        public void SetNight(bool night)
        {
            nightMode = night;
            if (night) ApplyAmbient(NightSunColor, NightSunIntensity, NightAmbientSky, NightAmbientEquator, NightAmbientGround, NightFog, NightBackground);
            else ApplyAmbient(DaySunColor, DaySunIntensity, DayAmbientSky, DayAmbientEquator, DayAmbientGround, DayFog, DayBackground);
            if (view != null) view.SetNight(night);
        }

        static readonly Color StrategicFogCol = new Color(0.065f, 0.090f, 0.095f);
        static readonly Color StrategicBgCol = new Color(0.034f, 0.048f, 0.052f);
        /// <summary>R10c/R13a: thins fog + darkens clear colour while a strategic board is shown; restores day/night look at LOCAL.</summary>
        public void SetStrategicFog(bool on)
        {
            if (strategicFog == on) return;
            strategicFog = on;
            if (on)
            {
                RenderSettings.fogDensity = 0.00035f;
                RenderSettings.fogColor = StrategicFogCol;
                if (cam != null) cam.backgroundColor = StrategicBgCol;
            }
            else
            {
                RenderSettings.fogDensity = 0.0011f;
                RenderSettings.fogColor = nightMode ? NightFog : DayFog;
                if (cam != null) cam.backgroundColor = nightMode ? NightBackground : DayBackground;
            }
        }

        void SetupCameraAndViews()
        {
            cam = Camera.main;
            if (cam == null)
            {
                GameObject cgo = new GameObject("Main Camera");
                cgo.tag = "MainCamera";
                cam = cgo.AddComponent<Camera>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = DayBackground;
            cam.orthographic = true;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 6000f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            if (cam.GetComponent<AudioListener>() == null && FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            rig = cam.GetComponent<CameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig>();
            rig.boardMinX = 0.0; rig.boardMinY = 0.0; rig.boardMaxX = WorldData.Size; rig.boardMaxY = WorldData.Size;
            rig.maxUnlockedTier = 0;          // Phase 2: REGIONAL..GLOBAL locked (zoom clamps at 205 + lock hint)

            GameObject vgo = new GameObject("WorldView");
            vgo.transform.SetParent(transform, false);
            view = vgo.AddComponent<WorldView>();
        }

        // ================================================================ world + sim build
        void BuildWorld()
        {
            seed = CliInt("seed", Seeds.DefaultCampaignSeed);
            zoneId = Mathf.Clamp(CliInt("zone", 0), 0, Ids.ZoneCount - 1);
            int c = Ids.ZoneC(zoneId), k = Ids.ZoneK(zoneId), r = Ids.ZoneR(zoneId), zz = Ids.ZoneZ(zoneId);
            nightMode = CliVal("night", "0") == "1";
            showcase = CliVal("showcase", "0") == "1";
            demoName = (CliVal("demo", "none") ?? "none").Trim().ToLowerInvariant();
            if (demoName.Length == 0) demoName = "none";
            scenarioArg = (CliVal("scenario", "") ?? "").Trim().ToLowerInvariant();
            string titleArg = CliVal("title", "");
            bool autoTitle = string.IsNullOrEmpty(ShotPath) && (demoName == "none" || demoName == "start") && !showcase && CliVal("sim-to", "0") == "0" && scenarioArg.Length == 0;
            titleOnLaunch = titleArg == "1" || (titleArg != "0" && autoTitle);
            if (CliInt("autoplay", 0) > 0) titleOnLaunch = false;

            float t0 = Time.realtimeSinceStartup;
            WorldData world = WorldGen.Generate(seed, c, k, r, zz);
            view.Build(world, nightMode);
            float buildSecs = Time.realtimeSinceStartup - t0;

            ZoneLayout L = world.Layout;
            rig.SetHome(L.CoreX, L.CoreY);       // Home reset / fit centre = zone core (zone_centre for the home zone)
            if (nightMode) SetNight(true);

            // ---- R8a2: RecoverySim + GameController (R7 showcase only when --showcase=1 or the sim fails to start)
            if (!showcase)
            {
                try
                {
                    sim = RecoverySim.StartLocalCampaign(seed);
                    sim.SetFocusZone(0);
                    int sp = CliInt("speed", 1);
                    sim.SetSpeed(sp == 2 || sp == 4 ? sp : 1);
                    GameObject go = new GameObject("GameController");
                    go.transform.SetParent(transform, false);
                    controller = go.AddComponent<GameController>();
                    controller.DemoPaused = !string.IsNullOrEmpty(ShotPath) || CliVal("paused", "0") == "1";
                    controller.Setup(this, sim, view, rig);
                    if (!NoHud)
                    {
                        GameObject hudGo = new GameObject("GameHud");
                        hudGo.transform.SetParent(transform, false);
                        hud = hudGo.AddComponent<GameHud>();
                        hud.Setup(this, controller, sim, view, rig);
                    }
                    // R10c/R13a: strategic boards (regional / national / continental / global) in the same world
                    GameObject svGo = new GameObject("StrategicView");
                    svGo.transform.SetParent(transform, false);
                    strategic = svGo.AddComponent<StrategicView>();
                    strategic.Setup(this, sim, rig, view);
                }
                catch (Exception e)
                {
                    Debug.LogError("[RecoveryTide] sim/controller setup failed, falling back to showcase: " + e);
                    sim = null;
                    controller = null;
                    hud = null;
                }
            }
            if (controller == null)
            {
                // R7 art showcase (Camp + 15 buildings, 9 unit kinds, 4 raiders, all sites, key sites in 3 states).
                view.BuildShowcase();
            }

            string camArg = CliVal("cam", "");
            double reqD = CameraMath.StartupZoomD;
            bool overridden = false;
            if (!string.IsNullOrEmpty(camArg))
            {
                string[] parts = camArg.Split(',');
                if (parts.Length >= 3)
                {
                    double yaw = ParseDouble(parts[0], CameraMath.StartupYawDeg);
                    double pitch = ParseDouble(parts[1], CameraMath.StartupPitchDeg);
                    reqD = ParseDouble(parts[2], CameraMath.StartupZoomD);
                    double fx = L.CoreX, fy = L.CoreY; bool hasF = false;
                    if (parts.Length >= 5) { fx = ParseDouble(parts[3], fx); fy = ParseDouble(parts[4], fy); hasF = true; }
                    rig.SetView(yaw, pitch, reqD, fx, fy, hasF, true);
                    overridden = true;
                }
                else Debug.LogWarning("[RecoveryTide] --cam ignored (expected yaw,pitch,d[,fx,fy]): " + camArg);
            }
            if (!overridden)
            {
                if (controller != null && IsSimDemo(demoName))
                {
                    bool ok = SetupDemo(demoName);
                    if (!ok) Debug.LogWarning("[RecoveryTide] unknown demo '" + demoName + "', using startup (tactical) view");
                }
                else
                {
                    bool ok = ApplyDemo(demoName, out reqD);
                    if (!ok) Debug.LogWarning("[RecoveryTide] unknown demo '" + demoName + "', using tactical (startup) view");
                }
            }

            string tabArg = (CliVal("tab", "") ?? "").Trim().ToLowerInvariant();
            if (hud != null && tabArg.Length > 0)
            {
                if (tabArg == "none" || tabArg == "off") { hud.CloseDrawer(); Debug.Log("[RecoveryTide] hud drawer closed (tab=" + tabArg + ")"); }
                else { hud.OpenTab(tabArg); Debug.Log("[RecoveryTide] hud tab opened: " + tabArg + " -> " + hud.OpenTabKey); }
            }
            // --sim-to=<secs>: free-run the sim (no orders) to the given time unless a sim demo script already drove it
            double simTo = ParseDouble(CliVal("sim-to", "0"), 0.0);
            if (controller != null && simTo > 0.0 && !IsSimDemo(demoName))
            {
                int n = controller.TickSimTo(simTo);
                controller.DemoPaused = true;
                controller.SyncNow();
                Debug.Log("[RecoveryTide] sim-to: target=" + simTo.ToString("0.##", Inv) + " ticks=" + n + " sim_t=" + sim.Now.ToString("0.00", Inv) +
                          " outcome=" + sim.State.Meta.Outcome + " modals=" + sim.State.Modals.Count);
            }

            ZoneLayout Lz = view.Layout;
            CameraState st = rig.State;
            if (scenarioArg.Length > 0 && controller != null && !showcase)
            {
                bool scOk = StartScenario(scenarioArg);
                if (!scOk) Debug.LogWarning("[RecoveryTide] unknown scenario '" + scenarioArg + "' (expected regional|national|continental|global)");
            }
            if (titleOnLaunch && controller != null) Debug.Log("[RecoveryTide] title screen open (press START or Enter; --title=0 skips)");
            Debug.Log("[RecoveryTide] audio: " + AudioDirector.StatusLine());
            Debug.Log("[RecoveryTide] world ready: zone=" + zoneId + " seed=" + seed + " sites=" + (view.SiteCount + view.KeySiteCount) +
                      " buildings=" + view.ShowcaseBuildings + " units=" + view.ShowcaseUnits + " raiders=" + view.ShowcaseRaiders +
                      " trees=" + view.TreeCount + " props=" + view.PropCount + " massing=" + view.MassingCount +
                      " entities=" + view.EntityCount + " tris=" + (view.GroundTris + view.DetailTris + view.OverlayTris) +
                      " biome=" + Lz.Biome + " kind=" + Lz.Kind + " centre=" + Lz.CoreX + "," + Lz.CoreY +
                      " build=" + buildSecs.ToString("0.00", Inv) + "s");
            Debug.Log("[RecoveryTide] camera: demo=" + demoName + " yaw=" + st.YawDeg.ToString("0.#", Inv) + " pitch=" + st.PitchDeg.ToString("0.#", Inv) +
                      " d=" + st.ZoomD.ToString("0.##", Inv) + " requested=" + reqD.ToString("0.##", Inv) + " ortho=" + (st.Orthographic ? "1" : "0") +
                      " tier=" + st.Tier + " lockedTier=" + st.LockedTier + " lod=" + st.LodStep + " focus=" + st.FocusX.ToString("0.##", Inv) + "," + st.FocusY.ToString("0.##", Inv));
            if (!string.IsNullOrEmpty(st.LockHint))
                Debug.Log("[RecoveryTide] camera lock active: requested d=" + reqD.ToString("0.##", Inv) + " clamped to " + st.TargetZoomD.ToString("0.##", Inv) +
                          " (tier " + st.LockedTier + " locked) \u2014 " + CameraMath.HudLockLine(st.LockHint));
            if (nightMode) Debug.Log("[RecoveryTide] night lighting on");
            LogGameplayReady();
        }

        void LogGameplayReady()
        {
            if (sim == null || controller == null) return;
            ZoneState z = sim.GetZone(controller.ZoneId);
            int built = 0, aliveUnits = 0, aliveRaiders = 0, recSites = 0, totalSites = 0;
            if (z != null)
            {
                for (int i = 0; i < z.Buildings.Count; i++) { BuildingState b = z.Buildings[i]; if (b != null && b.Built && !b.Destroyed) built++; }
                for (int i = 0; i < z.Units.Count; i++) { UnitState u = z.Units[i]; if (u != null && u.Hp > 0) aliveUnits++; }
                for (int i = 0; i < z.Raiders.Count; i++) { RaiderState rr = z.Raiders[i]; if (rr != null && rr.Hp > 0) aliveRaiders++; }
                for (int i = 0; i < z.Sites.Count; i++) { SiteState s = z.Sites[i]; if (s == null) continue; totalSites++; if (s.State != "Fresh") recSites++; }
            }
            bool paused = sim.State.Meta.Paused || controller.DemoPaused;
            Debug.Log("[RecoveryTide] gameplay ready: zone=" + controller.ZoneId + " seed=" + seed +
                      " sim_t=" + sim.Now.ToString("0.00", Inv) + " state=" + (z != null ? z.State : "none") +
                      " buildings=" + built + " units=" + aliveUnits + " raiders=" + aliveRaiders +
                      " sites=" + recSites + "/" + totalSites + " modals=" + (sim.State.Modals != null ? sim.State.Modals.Count : 0) +
                      " outcome=" + sim.State.Meta.Outcome + " paused=" + (paused ? "1" : "0") + " speed=" + sim.State.Meta.Speed +
                      " demo=" + demoName + " selected=" + controller.SelectedUnitIds.Count + " build=" + (controller.InBuildMode ? controller.BuildType : "none") +
                      " entities=" + view.EntityCount);
        }

        /// <summary>True for the sim-driven R8a2 demo states handled by SetupDemo.</summary>
        public static bool IsSimDemo(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "closeup":
                case "tactical":
                case "overview":
                case "overview_secured":
                case "secured_combine_ready":
                case "regional_board":
                case "national_board":
                case "national_cyber":
                case "globe_command":
                case "globe_wmd":
                case "continental_board":
                case "globe":
                case "rotated":
                case "raid":
                case "event_modal":
                case "ai_xo":
                case "ai_autopilot":
                case "settings":
                case "combat_fx":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Applies a named R7 camera demo preset (showcase path). Returns false for unknown names.</summary>
        public bool ApplyDemo(string name, out double requestedD)
        {
            requestedD = CameraMath.StartupZoomD;
            if (rig == null || view == null || view.Layout == null) return false;
            ZoneLayout L = view.Layout;
            double cx = L.CoreX, cy = L.CoreY;
            switch ((name ?? "none").ToLowerInvariant())
            {
                case "":
                case "none":
                case "start":
                case "tactical":
                    requestedD = CameraMath.StartupZoomD;
                    rig.SetView(0.0, 52.0, requestedD, cx, cy, true, true);
                    return true;
                case "closeup":
                    requestedD = 12.0;
                    rig.SetView(0.0, 52.0, requestedD, cx - 0.15, cy - 0.25, true, true);
                    return true;
                case "overview":
                    requestedD = 260.0;
                    rig.SetView(0.0, 52.0, requestedD, cx, cy, true, true);
                    return true;
                case "rotated":
                    requestedD = 60.0;
                    rig.SetView(38.0, 46.0, requestedD, cx, cy, true, true);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// TECH_SPEC 5.1 hook: sets up a named demo state and leaves the sim paused for capture.
        /// Sim demos (R8a2): closeup, tactical, overview, rotated, raid, event_modal. Falls back to the R7 camera presets
        /// when no controller is attached (showcase mode).
        /// </summary>
        public bool SetupDemo(string name)
        {
            name = (name ?? "none").Trim().ToLowerInvariant();
            if (controller == null || sim == null || view.Layout == null)
            {
                double ignored;
                return ApplyDemo(name, out ignored);
            }
            controller.DemoPaused = true;
            ZoneLayout L = view.Layout;
            double cx = L.CoreX, cy = L.CoreY;

            switch (name)
            {
                case "closeup":
                    {
                        controller.SelectUnits(new int[] { 1, 3 });
                        rig.SetView(0.0, 52.0, 12.0, cx + 0.7, cy + 0.7, true, true);
                        Debug.Log("[RecoveryTide] demo closeup: sim_t=" + sim.Now.ToString("0.00", Inv) + " selected=" + controller.SelectedUnitIds.Count + " focus=" + (cx + 0.7).ToString("0.##", Inv) + "," + (cy + 0.7).ToString("0.##", Inv) + " d=12");
                        return true;
                    }
                case "tactical":
                    {
                        bool a = sim.IssueRecover(new int[] { 1 }, 0);
                        bool b = sim.IssueMove(new int[] { 3 }, 55.5, 44.5);
                        int n = controller.TickSimTo(17.0);
                        controller.DemoPaused = true;
                        controller.SelectUnits(new int[] { 1, 3 });
                        controller.SyncNow();
                        rig.SetView(0.0, 52.0, 60.0, 55.0, 46.0, true, true);
                        ZoneState z = sim.GetZone(0);
                        SiteState s0 = z != null ? FindSiteById(z, 0) : null;
                        string s0txt = s0 != null ? (s0.State + " cache=" + CacheTotalText(s0.Cache)) : "missing";
                        Debug.Log("[RecoveryTide] demo tactical: recover=" + (a ? "ok" : "refused") + " move=" + (b ? "ok" : "refused") + " ticks=" + n +
                                  " sim_t=" + sim.Now.ToString("0.00", Inv) + " site0=" + s0txt + " selected=" + controller.SelectedUnitIds.Count +
                                  " focus=55,46 d=60");
                        return true;
                    }
                case "overview":
                    {
                        rig.SetView(0.0, 52.0, 260.0, cx, cy, true, true);
                        CameraState st = rig.State;
                        Debug.Log("[RecoveryTide] demo overview: requested=260 d=" + st.ZoomD.ToString("0.##", Inv) + " lockedTier=" + st.LockedTier +
                                  " hint=" + (string.IsNullOrEmpty(st.LockHint) ? "none" : st.LockHint));
                        return true;
                    }
                case "rotated":
                    {
                        rig.SetView(38.0, 46.0, 60.0, cx, cy, true, true);
                        Debug.Log("[RecoveryTide] demo rotated: yaw=38 pitch=46 d=60 focus=" + cx + "," + cy);
                        return true;
                    }
                case "raid":
                    {
                        ZoneState z0 = sim.GetZone(0);
                        double campX = cx, campY = cy;
                        if (z0 != null)
                        {
                            for (int i = 0; i < z0.Buildings.Count; i++)
                            {
                                BuildingState cb = z0.Buildings[i];
                                if (cb != null && cb.Type == "camp") { campX = cb.Tx + 1.0; campY = cb.Ty + 1.0; break; }
                            }
                        }
                        string why = "cap";
                        int n = controller.TickUntil(delegate
                        {
                            ZoneState z = sim.GetZone(0);
                            if (z == null) return true;
                            for (int i = 0; i < z.Raiders.Count; i++)
                            {
                                RaiderState r = z.Raiders[i];
                                if (r == null || r.Hp <= 0) continue;
                                double dx = r.X - campX, dy = r.Y - campY;
                                double dd = Math.Sqrt(dx * dx + dy * dy);
                                if (r.Goal != "approach") { why = "engaged:" + r.Goal; return true; }
                                if (dd <= 7.5) { why = "near:" + dd.ToString("0.0", Inv); return true; }
                            }
                            return false;
                        }, 20000);
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        // summary + camera bias 0.3 from camp toward the north gate
                        ZoneState za = sim.GetZone(0);
                        int alive = 0; string nearest = "none";
                        double best = 1e9;
                        if (za != null)
                        {
                            for (int i = 0; i < za.Raiders.Count; i++)
                            {
                                RaiderState r = za.Raiders[i];
                                if (r == null || r.Hp <= 0) continue;
                                alive++;
                                double dd = Math.Sqrt((r.X - campX) * (r.X - campX) + (r.Y - campY) * (r.Y - campY));
                                if (dd < best)
                                {
                                    best = dd;
                                    nearest = r.Kind + "#" + r.Id + "@" + r.X.ToString("0.0", Inv) + "," + r.Y.ToString("0.0", Inv) + " hp=" + r.Hp.ToString("0", Inv) + "/" + r.HpMax.ToString("0", Inv) + " goal=" + r.Goal;
                                }
                            }
                        }
                        double gx = (L.GateX != null && L.GateX.Length > 0) ? L.GateX[0] + 0.5 : cx;
                        double gy = (L.GateY != null && L.GateY.Length > 0) ? L.GateY[0] + 0.5 : cy;
                        double fx = campX + 0.3 * (gx - campX), fy = campY + 0.3 * (gy - campY);
                        rig.SetView(0.0, 52.0, 64.0, fx, fy, true, true);
                        Debug.Log("[RecoveryTide] demo raid: sim_t=" + sim.Now.ToString("0.00", Inv) + " ticks=" + n + " raiders=" + alive +
                                  " stop=" + why + " nearest=" + nearest + " nearest_d=" + (best < 1e8 ? best.ToString("0.0", Inv) : "n/a") +
                                  " focus=" + fx.ToString("0.##", Inv) + "," + fy.ToString("0.##", Inv) + " d=64");
                        return true;
                    }
                case "event_modal":
                    {
                        // R8b: place a base first (HQ etc. via bot steps, WITHOUT resolving modals) so the no-HQ-by-Day-6
                        // collapse rule does not fire before the first local event modal opens.
                        int n = 0;
                        while (sim.TickCount < 90000 && n < 90000 && !sim.HasBlockingModal() && sim.State.Meta.Outcome == "playing")
                        {
                            if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.SimBots.MvpStep(sim);
                            sim.Tick(); n++;
                        }
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        rig.SetView(0.0, 52.0, 60.0, cx, cy, true, true);
                        ModalState fm = controller.FirstEventModal();
                        Debug.Log("[RecoveryTide] demo event_modal: sim_t=" + sim.Now.ToString("0.00", Inv) + " ticks=" + n +
                                  " blocking=" + (sim.HasBlockingModal() ? "1" : "0") + " modals=" + (sim.State.Modals != null ? sim.State.Modals.Count : 0) +
                                  " first=" + (fm != null ? ("event k=" + fm.K + " zone=" + fm.ZoneId) : "none") +
                                  " event=" + (fm != null ? EventLabel(fm.K) : "none"));
                        return true;
                    }
                case "overview_secured":
                    {
                        int n = DriveMvp(delegate(ZoneState q) { return q.State == "Secured"; }, 21000L);
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        rig.regionalPrereqsMet = HasBuiltIn(sim.GetZone(0), "hub") && sim.HasTech("regional_net");
                        rig.SetView(0.0, 52.0, 170.0, cx, cy, true, true);
                        CameraState st = rig.State;
                        ZoneState z = sim.GetZone(0);
                        int built = 0; for (int i = 0; z != null && i < z.Buildings.Count; i++) if (z.Buildings[i] != null && z.Buildings[i].Built && !z.Buildings[i].Destroyed) built++;
                        Debug.Log("[RecoveryTide] demo overview_secured: ticks=" + n + " sim_t=" + sim.Now.ToString("0.00", Inv) + " state=" + (z != null ? z.State : "none") +
                                  " built=" + built + " control=" + (z != null ? z.Control.ToString("0.0", Inv) : "n/a") + " d=" + st.ZoomD.ToString("0.##", Inv) +
                                  " lockHint=" + (string.IsNullOrEmpty(st.LockHint) ? "none" : st.LockHint));
                        return true;
                    }
                case "secured_combine_ready":
                    {
                        int n = DriveMvp(delegate(ZoneState q) { return q.State == "Secured" && HasBuiltIn(q, "hub"); }, 42000L);
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        rig.regionalPrereqsMet = HasBuiltIn(sim.GetZone(0), "hub") && sim.HasTech("regional_net");
                        rig.SetView(0.0, 52.0, 205.0, cx, cy, true, true);
                        if (hud != null) hud.OpenTab("region");
                        CameraState st = rig.State;
                        ZoneState z = sim.GetZone(0);
                        CombineInfo ci = sim.GetHudSnapshot().Combine;
                        Debug.Log("[RecoveryTide] demo secured_combine_ready: ticks=" + n + " sim_t=" + sim.Now.ToString("0.00", Inv) + " state=" + (z != null ? z.State : "none") +
                                  " hub=" + (z != null && HasBuiltIn(z, "hub") ? "built" : "missing") + " hubZoneSet=" + (sim.State.Regions[0].HubZone == 0 ? "1" : "0") +
                                  " readiness=" + (ci != null ? ci.RegionReadiness : "n/a") + " d=" + st.ZoomD.ToString("0.##", Inv) + " lockHint=" + (string.IsNullOrEmpty(st.LockHint) ? "none" : st.LockHint) +
                                  " tab=" + (hud != null ? hud.OpenTabKey : "no-hud"));
                        return true;
                    }
                case "combat_fx":
                    {
                        // R17: drive the live sim tick-by-tick (syncing FX detection) until a firefight is in progress, then freeze the tracers mid-flight for capture
                        int n = 0, firstHit = -1; string why = "cap";
                        while (sim.TickCount < 60000 && n < 60000 && sim.State.Meta.Outcome == "playing")
                        {
                            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                            if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.SimBots.MvpStep(sim);
                            sim.Tick(); n++;
                            controller.SyncNow();
                            if (view.ActiveTracers >= 4) { why = "tracers"; break; }
                            if (view.ActiveTracers >= 1 && firstHit < 0) firstHit = (int)sim.TickCount;
                            if (firstHit >= 0 && sim.TickCount - firstHit >= 30) { why = "tracers-relaxed"; break; }
                        }
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        float tfx, tfy;
                        if (!view.TryGetTracerFocus(out tfx, out tfy)) { tfx = (float)cx; tfy = (float)cy; }
                        rig.SetView(0.0, 52.0, 32.0, tfx, tfy, true, true);
                        Debug.Log("[RecoveryTide] demo combat_fx: sim_t=" + sim.Now.ToString("0.00", Inv) + " ticks=" + n + " stop=" + why + " tracers=" + view.ActiveTracers + " focus=" + tfx.ToString("0.##", Inv) + "," + tfy.ToString("0.##", Inv) + " d=32");
                        return true;
                    }
                case "settings":
                    {
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        rig.SetView(0.0, 52.0, 60.0, cx, cy, true, true);
                        if (hud != null) hud.OpenPauseSettingsForDemo();
                        Debug.Log("[RecoveryTide] demo settings: pause=1 settings=1 audio=" + AudioDirector.StatusLine());
                        return true;
                    }
                case "ai_xo":
                    {
                        int n = 0;
                        bool foundExec = false;
                        while (sim.TickCount < 2400 && n < 2400 && sim.State.Meta.Outcome == "playing")
                        {
                            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                            if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.SimBots.MvpStep(sim);
                            sim.Tick(); n++;
                            if (sim.TickCount >= 240 && sim.TickCount % 20 == 0)
                            {
                                AiAdvisorState adv = AiAdvisor.Advise(sim, sim.GetHudSnapshot(), 0);
                                if (adv != null && adv.Advice != null && adv.Advice.Count > 0 && adv.Advice[0].Execute != null) { foundExec = true; break; }
                            }
                        }
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        if (hud != null) hud.OpenAiXo();
                        List<int> sel = new List<int>();
                        ZoneState zz = sim.GetZone(0);
                        if (zz != null) for (int i = 0; i < zz.Units.Count && sel.Count < 2; i++) if (zz.Units[i] != null && zz.Units[i].Hp > 0) sel.Add(zz.Units[i].Id);
                        controller.SelectUnits(sel.ToArray());
                        rig.SetView(0.0, 52.0, 60.0, 55.0, 46.0, true, true);
                        Debug.Log("[RecoveryTide] demo ai_xo: sim_t=" + sim.Now.ToString("0.00", Inv) + " ticks=" + n + " aiXo=" + (hud != null && hud.AiXoOpen ? "1" : "0"));
                        return true;
                    }
                case "ai_autopilot":
                    {
                        RecoveryTide.SimTests.RegionalBotResult rb = new RecoveryTide.SimTests.RegionalBotResult();
                        int n = 0;
                        while (sim.TickCount < 3600 && n < 3600 && sim.State.Meta.Outcome == "playing")
                        {
                            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                            if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.RegionalBot.LiveStep(sim, rb, false);
                            sim.Tick(); n++;
                        }
                        controller.DemoPaused = true;
                        controller.SyncNow();
                        controller.Autopilot = true;
                        if (hud != null) hud.OpenAiXo();
                        rig.SetView(0.0, 52.0, 70.0, cx, cy, true, true);
                        ZoneState zz = sim.GetZone(0);
                        Debug.Log("[RecoveryTide] demo ai_autopilot: sim_t=" + sim.Now.ToString("0.00", Inv) + " ticks=" + n + " state=" + (zz != null ? zz.State : "none") + " built=" + (zz != null ? zz.Buildings.Count : 0) + " autopilot=" + (controller.Autopilot ? "1" : "0"));
                        return true;
                    }
                case "national_board":
                case "national_cyber":
                    return SetupNationalDemo(name, cx, cy);
                case "globe_command":
                case "globe_wmd":
                    return SetupGlobeCommandDemo(name, cx, cy);
                case "regional_board":
                case "continental_board":
                case "globe":
                    return SetupBoardDemo(name, cx, cy);
                default:
                    return false;
            }
        }

        /// <summary>R11c: national-level live demo fixture. Drives the regional bot to a real combine (L=1), then builds the national
        /// state: national_authority, regions 1-2 Secured, CombineCountry(0) (L=2), a National Command Post in the capital zone with a
        /// stocked national pool; national_cyber also injects a revealed Ghost Orders (order_spoof) attack, cyber_command, a live
        /// freight queue and an active national project. Opens the NATION (J) drawer on the tier-2 board.</summary>
        bool SetupNationalDemo(string name, double cx, double cy)
        {
            int n = DriveRegional(delegate(RecoverySim s)
            {
                RegionState rg = s.GetRegion(0);
                return rg != null && rg.Combined && s.SecuredZones(0) >= 5;
            }, 60000L);
            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
            controller.DemoPaused = true;
            bool cyber = name == "national_cyber";
            if (!sim.HasTech("national_authority")) sim.State.Techs.Done.Add("national_authority");
            if (cyber && !sim.HasTech("cyber_command")) sim.State.Techs.Done.Add("cyber_command");
            for (int zi = 5; zi < 15; zi++)
            {
                ZoneState z = sim.GetZone(zi);
                if (z == null) continue;
                z.Established = true; z.Mode = "Delegated"; z.State = "Secured";
                z.Control = Math.Max(z.Control, 90.0); z.Stability = Math.Max(z.Stability, 80.0); z.Threat = Math.Min(z.Threat, 15.0);
                if (z.Stock != null) for (int k = 0; k < 8 && k < z.Stock.Length; k++) z.Stock[k] = Math.Max(z.Stock[k], 200.0);
            }
            // open region 1 with a built Regional Hub in zone 5 so it is a National Freight pool zone (capital zone 0 is the region-0 hub)
            RegionState reg1 = sim.GetRegion(1);
            ZoneState z5 = sim.GetZone(5);
            if (reg1 != null && z5 != null)
            {
                reg1.Opened = true; reg1.HubZone = z5.Id;
                if (!HasBuiltIn(z5, "hub"))
                {
                    BuildingState hb = new BuildingState();
                    hb.Id = z5.NextBuildingId++; hb.Type = "hub"; hb.Built = true; hb.Destroyed = false; hb.Hp = 300.0; hb.BuildLeft = 0.0;
                    hb.Tx = 12; hb.Ty = 12;
                    z5.Buildings.Add(hb);
                }
            }
            CountryState co = sim.GetCountry(0);
            bool combined = co != null && co.Combined;
            if (!combined) combined = sim.CombineCountry(0);
            ZoneState cap = sim.GetZone(0);
            if (co != null && cap != null)
            {
                co.CapitalZone = cap.Id;
                if (!HasBuiltIn(cap, "natcap"))
                {
                    BuildingState nb = new BuildingState();
                    nb.Id = cap.NextBuildingId++; nb.Type = "natcap"; nb.Built = true; nb.Destroyed = false; nb.Hp = 400.0; nb.BuildLeft = 0.0;
                    nb.Tx = 12; nb.Ty = 12;
                    cap.Buildings.Add(nb);
                }
                double[] natStockIni = new double[] { 900.0, 260.0, 420.0, 380.0, 180.0, 220.0, 150.0, 120.0 };
                if (cap.Stock != null) for (int k = 0; k < 8 && k < cap.Stock.Length; k++) cap.Stock[k] = Math.Max(cap.Stock[k], natStockIni[k]);
            }
            string attackTxt = "none", freightTxt = "none", projTxt = "none";
            if (cyber && co != null)
            {
                CyberAttack a = new CyberAttack();
                a.Id = 900; a.Kind = "order_spoof"; a.Scope = "country"; a.Region = -1; a.PoolZone = -1;
                a.Duration = 240.0; a.Left = 185.0; a.Revealed = true; a.OnsetRolled = true; a.Ended = false; a.EndReason = ""; a.CounterKey = ""; a.CounterLeft = 0.0;
                co.Attack = a;
                attackTxt = "order_spoof#900 left=185";
                int hubZ = (reg1 != null && reg1.HubZone >= 0) ? reg1.HubZone : 5;
                bool f1 = false, f2 = false, f3 = false;
                double[] c1 = new double[8]; c1[T.FOOD] = 20.0;
                f1 = sim.IssueFreight(0, 0, hubZ, c1);
                double[] c2 = new double[8]; c2[T.AMMO] = 15.0;
                f2 = sim.IssueFreight(0, hubZ, 0, c2);
                // third order: stays Queued (in-transit cap 2) and UNVERIFIED -> shows the VERIFY button + VERIFY ALL enabled
                double[] c3 = new double[8]; c3[T.WATER] = 10.0;
                f3 = sim.IssueFreight(0, 0, hubZ, c3);
                freightTxt = "food20>#" + hubZ + ":" + (f1 ? "ok" : "refused") + " ammo15>#0:" + (f2 ? "ok" : "refused") + " water10>#" + hubZ + ":" + (f3 ? "ok" : "refused");
                projTxt = sim.StartCountryProject(0, "nat_guard") ? "nat_guard active" : "nat_guard refused";
            }
            controller.ForcedMaxTier = 2;
            controller.SyncCameraUnlock();
            rig.regionalPrereqsMet = sim.HasTech("regional_net") && HasBuiltIn(sim.GetZone(0), "hub");
            double fx, fy;
            CameraMath.BoardCentreTile(2, cx, cy, out fx, out fy);
            rig.SetView(0.0, 52.0, 740.0, fx, fy, true, true);
            if (hud != null) hud.OpenTab("nation");
            controller.SyncNow();
            CameraState natCamSt = rig.State;
            CombineInfo ci = sim.GetHudSnapshot().Combine;
            Debug.Log("[RecoveryTide] demo " + name + ": ticks=" + n + " sim_t=" + sim.Now.ToString("0.00", Inv) + " L=" + sim.State.Meta.CommandLevel +
                " countryCombined=" + (combined ? "1" : "0") + " readiness=" + (ci != null ? ci.CountryReadiness : "n/a") +
                " attack=" + attackTxt + " freight=" + freightTxt + " project=" + projTxt +
                " d=" + natCamSt.ZoomD.ToString("0.##", Inv) + " tier=" + natCamSt.Tier + " lockHint=" + (string.IsNullOrEmpty(natCamSt.LockHint) ? "none" : natCamSt.LockHint) +
                " focus=" + fx.ToString("0.##", Inv) + "," + fy.ToString("0.##", Inv) + " hudTab=" + (hud != null ? hud.OpenTabKey : "no-hud"));
            return true;
        }

        /// <summary>R12c: global-command live fixture (L=4). Regional combine -> national_authority/regions 1-2 Secured -> CombineCountry(0)
        /// (L=2) -> natcap + stock -> combined countries flags -> CombineContinent(0), CombineContinent(1) (L=3) -> CombineGlobe (L=4).
        /// Then an active Trade Blockade on country 0 + a pending coup telegraph (45 s) on zone 0, region intel 30, a Global Lift from
        /// country 1, a continent project and a global project. globe_wmd additionally raises the Strategic Ultimatum modal
        /// (escalation 86, WmdPending, nat_deterrent project) for the Defy/Ceasefire/Counterforce buttons. Opens GLOBE (V) on the tier-4 board.</summary>
        bool SetupGlobeCommandDemo(string name, double cx, double cy)
        {
            int n = DriveRegional(delegate(RecoverySim s)
            {
                RegionState rg = s.GetRegion(0);
                return rg != null && rg.Combined && s.SecuredZones(0) >= 5;
            }, 60000L);
            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
            controller.DemoPaused = true;
            bool wmd = name == "globe_wmd";
            if (!sim.HasTech("national_authority")) sim.State.Techs.Done.Add("national_authority");
            if (!sim.HasTech("continental_charter")) sim.State.Techs.Done.Add("continental_charter");
            if (!sim.HasTech("global_mandate")) sim.State.Techs.Done.Add("global_mandate");
            if (!sim.HasTech("signal_corps")) sim.State.Techs.Done.Add("signal_corps");
            if (!sim.HasTech("rapid_response_wing")) sim.State.Techs.Done.Add("rapid_response_wing");
            for (int zi = 5; zi < 15; zi++)
            {
                ZoneState z = sim.GetZone(zi);
                if (z == null) continue;
                z.Established = true; z.Mode = "Delegated"; z.State = "Secured";
                z.Control = Math.Max(z.Control, 90.0); z.Stability = Math.Max(z.Stability, 80.0); z.Threat = Math.Min(z.Threat, 15.0);
                if (z.Stock != null) for (int k = 0; k < 8 && k < z.Stock.Length; k++) z.Stock[k] = Math.Max(z.Stock[k], 200.0);
            }
            RegionState reg1 = sim.GetRegion(1);
            ZoneState z5 = sim.GetZone(5);
            if (reg1 != null && z5 != null) { reg1.Opened = true; reg1.HubZone = z5.Id; }
            CountryState co = sim.GetCountry(0);
            bool combined = co != null && co.Combined;
            if (!combined) combined = sim.CombineCountry(0);
            ZoneState cap = sim.GetZone(0);
            if (co != null && cap != null)
            {
                co.CapitalZone = cap.Id;
                if (!HasBuiltIn(cap, "natcap"))
                {
                    BuildingState nb = new BuildingState();
                    nb.Id = cap.NextBuildingId++; nb.Type = "natcap"; nb.Built = true; nb.Destroyed = false; nb.Hp = 400.0; nb.BuildLeft = 0.0;
                    nb.Tx = 12; nb.Ty = 12;
                    cap.Buildings.Add(nb);
                }
                double[] st = new double[] { 900.0, 260.0, 420.0, 380.0, 180.0, 220.0, 150.0, 120.0 };
                if (cap.Stock != null) for (int k = 0; k < 8 && k < cap.Stock.Length; k++) cap.Stock[k] = Math.Max(cap.Stock[k], st[k]);
            }
            // partner countries (flags only) to satisfy 2+ combined countries per continent
            CountryState c1 = sim.GetCountry(1), c3 = sim.GetCountry(3), c4 = sim.GetCountry(4);
            if (c1 != null) c1.Combined = true;
            if (c3 != null) c3.Combined = true;
            if (c4 != null) c4.Combined = true;
            CountryState c7 = sim.GetCountry(7);
            if (c7 != null) c7.Combined = true;
            // country 1 gets a real natcap + capital pool so a Global Lift from it is valid
            ZoneState z15 = sim.GetZone(15);
            if (c1 != null && z15 != null)
            {
                c1.CapitalZone = z15.Id;
                if (!HasBuiltIn(z15, "natcap"))
                {
                    BuildingState nb1 = new BuildingState();
                    nb1.Id = z15.NextBuildingId++; nb1.Type = "natcap"; nb1.Built = true; nb1.Destroyed = false; nb1.Hp = 400.0; nb1.BuildLeft = 0.0;
                    nb1.Tx = 12; nb1.Ty = 12;
                    z15.Buildings.Add(nb1);
                }
                if (z15.Stock != null) for (int k = 0; k < 8 && k < z15.Stock.Length; k++) z15.Stock[k] = Math.Max(z15.Stock[k], 500.0);
            }
            bool cc0 = sim.CombineContinent(0);
            bool cc1 = sim.CombineContinent(1);
            bool cg = sim.CombineGlobe();
            GlobeState g = sim.State.Globe;
            for (int k = 0; k < 8; k++) g.Reserve[k] = 300.0;
            // active Trade Blockade on country 0 + pending coup telegraph on zone 0 (region 0)
            GlobalAttack blk = new GlobalAttack();
            blk.Id = g.NextAttackId++; blk.Kind = "blockade"; blk.Phase = "active"; blk.Applied = true; blk.WasSecured = false;
            blk.Country = 0; blk.Continent = 0; blk.Duration = Balance.Global.BLOCKADE_DURATION; blk.Left = 250.0; blk.TelegraphLeft = 0.0; blk.TelegraphTotal = 0.0;
            g.Active.Add(blk);
            GlobalAttack coup = new GlobalAttack();
            coup.Id = g.NextAttackId++; coup.Kind = "coup_attempt"; coup.Phase = "pending"; coup.Applied = false;
            coup.Country = 0; coup.Region = 0; coup.Zone = 0; coup.Continent = 0; coup.TelegraphTotal = 60.0; coup.TelegraphLeft = 45.0;
            g.Pending = coup;
            sim.GetRegion(0).Intel = 30.0;
            // a Global Lift already in transit from country 1 (country 0 is blockaded)
            double[] lcargo = new double[8]; lcargo[T.FOOD] = 30.0;
            bool liftOk = sim.IssueLift(1, lcargo);
            // continent + global projects (state only; paused so timers do not run)
            bool cpOk = sim.StartContinentProject(0, "cont_airlift");
            bool gpOk = sim.StartGlobalProject("glob_surge");
            string wmdTxt = "none";
            if (wmd)
            {
                sim.GetCountry(0).ProjectsDone.Add("nat_deterrent");
                g.Escalation = 86.0;
                g.WmdPending = true;
                wmdTxt = "escalation=86 wmdPending=1 det=" + sim.Deterrence() + " cfDeny='" + sim.UltimatumCounterforceDeniedReason() + "'";
            }
            { string cs = ""; for (int ci = 0; ci < Ids.CountryCount; ci++) { CountryState cc = sim.GetCountry(ci); cs += ci + ":" + (cc.Combined ? "C" : (cc.DirectorateAligned ? "E" : "N")) + " "; } Debug.Log("[RecoveryTide] fixture countries: " + cs); }
            controller.ForcedMaxTier = 4;
            controller.SyncCameraUnlock();
            rig.regionalPrereqsMet = sim.HasTech("regional_net") && HasBuiltIn(sim.GetZone(0), "hub");
            double fx, fy;
            CameraMath.BoardCentreTile(4, cx, cy, out fx, out fy);
            rig.SetView(0.0, 52.0, 1640.0, fx, fy, true, true);
            if (hud != null) hud.OpenTab("globe");
            controller.SyncNow();
            CameraState natCamSt = rig.State;
            int gc = sim.GetHudSnapshot().GlobalCards != null ? sim.GetHudSnapshot().GlobalCards.Count : -1;
            Debug.Log("[RecoveryTide] demo " + name + ": ticks=" + n + " sim_t=" + sim.Now.ToString("0.00", Inv) + " L=" + sim.State.Meta.CommandLevel +
                " continent0=" + (cc0 ? "1" : "0") + " continent1=" + (cc1 ? "1" : "0") + " globe=" + (cg ? "1" : "0") +
                " lift=" + (liftOk ? "ok" : "refused") + " contProject=" + (cpOk ? "ok" : "refused") + " globProject=" + (gpOk ? "ok" : "refused") +
                " globalCards=" + gc + " wmd=" + wmdTxt +
                " d=" + natCamSt.ZoomD.ToString("0.##", Inv) + " tier=" + natCamSt.Tier + " lockHint=" + (string.IsNullOrEmpty(natCamSt.LockHint) ? "none" : natCamSt.LockHint) +
                " focus=" + fx.ToString("0.##", Inv) + "," + fy.ToString("0.##", Inv) + " hudTab=" + (hud != null ? hud.OpenTabKey : "no-hud"));
            return true;
        }

        /// <summary>R10c/R13a strategic board demos: drive the bot to Secured+Hub, try a real combine, then frame the tier board.
        /// If the sim has not reached that command level yet the preview uses controller.ForcedMaxTier (logged "forcedTier").</summary>
        bool SetupBoardDemo(string name, double cx, double cy)
        {
            int tier; double d = 430.0; string tab = "";
            switch (name)
            {
                case "regional_board": tier = 1; d = 430.0; tab = "region"; break;
                case "continental_board": tier = 3; d = 1160.0; break;
                case "globe": tier = 4; d = 1640.0; break;
                default: return false;
            }
            // R10b: drive the live sim with the regional bot policy to a real combine + 5/5 Secured (L=1)
            int n = DriveRegional(delegate(RecoverySim s)
            {
                RegionState rg = s.GetRegion(0);
                return rg != null && rg.Combined && s.SecuredZones(0) >= 5;
            }, 60000L);
            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
            bool combined = sim.GetRegion(0) != null && sim.GetRegion(0).Combined;
            controller.DemoPaused = true;
            int lvl = sim.State.Meta.CommandLevel;
            bool forced = tier > lvl;
            if (forced) controller.ForcedMaxTier = tier;
            controller.SyncCameraUnlock();   // unlock the tier immediately (Update has not run yet during BuildWorld)
            rig.regionalPrereqsMet = sim.HasTech("regional_net") && HasBuiltIn(sim.GetZone(0), "hub");
            double fx, fy;
            CameraMath.BoardCentreTile(tier, cx, cy, out fx, out fy);
            rig.SetView(0.0, 52.0, d, fx, fy, true, true);
            if (tab.Length > 0 && hud != null) hud.OpenTab(tab);
            controller.SyncNow();
            CameraState st = rig.State;
            Debug.Log("[RecoveryTide] demo " + name + ": ticks=" + n + " sim_t=" + sim.Now.ToString("0.00", Inv) + " state=" + sim.GetZone(0).State +
                      " L=" + lvl + " combined=" + (combined ? "1" : "0") + " forcedTier=" + (forced ? tier.ToString() : "none") +
                      " d=" + st.ZoomD.ToString("0.##", Inv) + " tier=" + st.Tier + " lockHint=" + (string.IsNullOrEmpty(st.LockHint) ? "none" : st.LockHint) +
                      " focus=" + fx.ToString("0.##", Inv) + "," + fy.ToString("0.##", Inv) + " hudTab=" + (hud != null ? hud.OpenTabKey : "no-hud") +
                      " boardTris=" + (strategic != null ? strategic.ShownBoardTris : -1));
            return true;
        }

        /// <summary>R10b: drives the live sim with the regional bot (LiveStep every 2 s) until stop(sim) or maxTick.</summary>
        int DriveRegional(Func<RecoverySim, bool> stop, long maxTick)
        {
            long start = sim.TickCount;
            int guard = 0;
            RecoveryTide.SimTests.RegionalBotResult rb = new RecoveryTide.SimTests.RegionalBotResult();
            while (sim.TickCount < maxTick && guard < 200000)
            {
                if (sim.HasBlockingModal())
                {
                    RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                    if (sim.HasBlockingModal()) break;
                }
                if (sim.State.Meta.Outcome != "playing") break;
                if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.RegionalBot.LiveStep(sim, rb, false);
                sim.Tick(); guard++;
                if (stop(sim)) break;
            }
            Debug.Log("[RecoveryTide] DriveRegional: ticks=" + guard + " sim_t=" + sim.Now.ToString("0.00", Inv) + " outcome=" + sim.State.Meta.Outcome +
                      " L=" + sim.State.Meta.CommandLevel + " combined=" + (sim.GetRegion(0) != null && sim.GetRegion(0).Combined ? "1" : "0") +
                      " securedZones=" + sim.SecuredZones(0) + " tick=" + sim.TickCount + " (start " + start + ")");
            return (int)(sim.TickCount - start);
        }

        static bool HasBuiltIn(ZoneState z, string type)
        {
            if (z == null) return false;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b != null && b.Type == type && b.Built && !b.Destroyed) return true;
            }
            return false;
        }

        /// <summary>Drives the live sim with the MVP bot policy (DemoBot.cs copy of SimBot.cs) until stop() or maxTick.</summary>
        int DriveMvp(Func<ZoneState, bool> stop, long maxTick)
        {
            long start = sim.TickCount;
            int guard = 0;
            while (sim.TickCount < maxTick && guard < 200000)
            {
                if (sim.HasBlockingModal())
                {
                    RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                    if (sim.HasBlockingModal()) break;
                }
                if (sim.State.Meta.Outcome != "playing") break;
                if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.SimBots.MvpStep(sim);
                sim.Tick(); guard++;
                ZoneState z = sim.GetZone(0);
                if (z != null && stop(z)) break;
            }
            return (int)(sim.TickCount - start);
        }

        static SiteState FindSiteById(ZoneState z, int id)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Id == id) return z.Sites[i];
            return null;
        }

        static string CacheTotalText(double[] a)
        {
            double t = 0.0;
            if (a != null) for (int i = 0; i < a.Length; i++) t += a[i];
            return t.ToString("0.#", Inv);
        }

        static string EventLabel(int k)
        {
            try
            {
                EventDef ed = T.Event(k);
                if (ed != null && !string.IsNullOrEmpty(ed.Title)) return ed.Title;
                if (ed != null && !string.IsNullOrEmpty(ed.Key)) return ed.Key;
            }
            catch (Exception) { }
            return "k" + k;
        }

        // ================================================================ H2/H3: scenarios & campaign lifecycle
        /// <summary>Launches a playable Command Scenario from the title screen / --scenario= (regional, national, continental, global).</summary>
        public bool StartScenario(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            if (sim == null || controller == null || view == null || view.Layout == null) return false;
            ZoneLayout L = view.Layout;
            bool ok = false;
            if (key == "regional") ok = SetupBoardDemo("regional_board", L.CoreX, L.CoreY);
            else if (key == "national") ok = SetupNationalDemo("national_board", L.CoreX, L.CoreY);
            else if (key == "continental") ok = SetupBoardDemo("continental_board", L.CoreX, L.CoreY);
            else if (key == "global") ok = SetupGlobeCommandDemo("globe_command", L.CoreX, L.CoreY);
            if (!ok) return false;
            if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
            bool keepPaused = !string.IsNullOrEmpty(ShotPath);
            if (!keepPaused) { controller.DemoPaused = false; sim.SetPaused(false); }
            controller.InputBlocked = false;
            rig.inputEnabled = true;
            controller.SyncCameraUnlock();
            controller.SyncNow();
            if (hud != null) { hud.CloseTitle(); hud.OpenTab(key == "regional" ? "region" : (key == "national" ? "nation" : "globe")); }
            Debug.Log("[RecoveryTide] scenario: " + key + " ok=1 L=" + sim.State.Meta.CommandLevel + " tier=" + rig.Tier + " d=" + rig.ZoomD.ToString("0.##", Inv) + " paused=" + (keepPaused ? "1" : "0"));
            return true;
        }

        /// <summary>H2 pause-menu action: restart the local campaign with the same seed.</summary>
        public bool RestartCampaign()
        {
            if (controller == null || sim == null || view == null || view.Layout == null) return false;
            try
            {
                RecoverySim ns = RecoverySim.StartLocalCampaign(seed);
                ns.SetFocusZone(0);
                controller.Autopilot = false;
                controller.ReplaceSim(ns);
                controller.DemoPaused = false;
                sim = ns;
                controller.SyncCameraUnlock();
                rig.SetView(0.0, 52.0, CameraMath.StartupZoomD, view.Layout.CoreX, view.Layout.CoreY, true, true);
                Debug.Log("[RecoveryTide] campaign restarted: seed=" + seed + " L=" + sim.State.Meta.CommandLevel);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] RestartCampaign failed: " + e.Message); return false; }
        }

        /// <summary>H2 pause/title action: unpause, stop autopilot and reopen the title screen.</summary>
        public void ReturnToTitle()
        {
            if (controller != null) controller.Autopilot = false;
            if (hud != null) hud.ReopenTitle();
            Debug.Log("[RecoveryTide] returned to title");
        }

        IEnumerator Start()
        {
            yield return null;
            try { BuildWorld(); }
            catch (Exception e) { Debug.LogError("[RecoveryTide] world build failed: " + e); }
            yield return null;
            int autoplaySecs = CliInt("autoplay", 0);
            if (autoplaySecs > 0 && controller != null && sim != null)
            {
                if (hud != null) hud.CloseTitle();
                controller.DemoPaused = false;
                sim.SetPaused(false);
                sim.SetSpeed(4);
                controller.Autopilot = true;
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < autoplaySecs) yield return null;
                ZoneState az = sim.GetZone(0);
                int built = 0, units = 0, raiders = 0;
                if (az != null)
                {
                    for (int i = 0; i < az.Buildings.Count; i++) { BuildingState b = az.Buildings[i]; if (b != null && b.Built && !b.Destroyed) built++; }
                    for (int i = 0; i < az.Units.Count; i++) { UnitState u2 = az.Units[i]; if (u2 != null && u2.Hp > 0) units++; }
                    for (int i = 0; i < az.Raiders.Count; i++) { RaiderState r2 = az.Raiders[i]; if (r2 != null && r2.Hp > 0) raiders++; }
                }
                Debug.Log("[RecoveryTide] autoplay done: real=" + (Time.realtimeSinceStartup - t0).ToString("0.0", Inv) + "s sim_t=" + sim.Now.ToString("0.0", Inv) +
                          " state=" + (az != null ? az.State : "none") + " outcome=" + sim.State.Meta.Outcome + " L=" + sim.State.Meta.CommandLevel +
                          " built=" + built + " units=" + units + " raiders=" + raiders + " autopilotSteps=" + controller.AutopilotSteps +
                          " tracers=" + view.TracersSpawned + " entities=" + view.EntityCount + " " + AudioDirector.StatusLine());
                yield return null;
                Application.Quit();
                yield break;
            }
            if (!string.IsNullOrEmpty(ShotPath))
            {
                capturing = true;
                yield return StartCoroutine(CaptureShot(ShotPath, ShotFrames));
            }
        }

        // ================================================================ screenshot capture (verified pattern)
        IEnumerator CaptureShot(string path, int frames)
        {
            for (int i = 0; i < frames; i++) yield return new WaitForEndOfFrame();
            bool ok = false;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
            try
            {
                Texture2D shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false, false);
                shot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
                shot.Apply(false, false);
                byte[] png = shot.EncodeToPNG();
                Destroy(shot);
                if (png != null && png.Length > 0) { File.WriteAllBytes(path, png); ok = File.Exists(path); }
            }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] ReadPixels capture failed: " + e.Message); }
            if (!ok)
            {
                try { ScreenCapture.CaptureScreenshot(path); } catch (Exception e) { Debug.LogWarning("[RecoveryTide] CaptureScreenshot failed: " + e.Message); }
                float wait = 0f;
                while (wait < 2.0f)
                {
                    bool exists = false;
                    try { exists = File.Exists(path) && new FileInfo(path).Length > 0; } catch (Exception) { }
                    if (exists) { ok = true; break; }
                    wait += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            for (int i = 0; i < 4; i++) yield return new WaitForEndOfFrame();
            if (!ok) ok = File.Exists(path);
            if (ok) Debug.Log("[RecoveryTide] screenshot saved: " + path);
            else Debug.LogError("[RecoveryTide] screenshot failed: " + path);
            yield return null;
            Application.Quit();
        }
    }
}

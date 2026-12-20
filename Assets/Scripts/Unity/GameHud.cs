using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// R8b phase-2 HUD (IMGUI OnGUI; GDD 11, TECH_SPEC 5.4). Reference canvas 1400x900 scaled to the window
    /// (scale = min(w/1400, h/900)), centred. Draws: top bar (badge, zoom bar, clock, speed, 8 resource chips, meters, MENU),
    /// left column (objectives, alerts, log ticker), right column (selection inspector or zone summary), bottom tab strip +
    /// context hint, minimap, camera cluster, lock hint, ghost banner, toast, 760x360 drawers (Build/Logistics/Units/Tech/
    /// Region/Nation/Globe/Intel/Objectives/Log), event modal, pause menu, controls overlay (F1), victory/defeat screen.
    /// All numbers come from RecoverySim.GetHudSnapshot() / the controller; palette + procedural drawing in HudTheme.
    /// Hides itself under --no-hud or the R7 art showcase (Boot.Showcase / controller == null).
    /// </summary>
    public partial class GameHud : MonoBehaviour
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---- reference metrics (px at 1400x900; GDD 11.1 / TECH_SPEC 5.4) ----
        public const float RefW = 1400f, RefH = 900f;
        public const float TopBarH = 48f, LeftW = 300f, RightW = 340f, DrawerW = 760f, DrawerH = 360f, MinimapW = 200f, StripH = 44f, HintH = 22f;

        public static readonly string[] TabKeys = { "build", "logi", "units", "tech", "region", "nation", "globe", "intel", "objectives", "log" };
        public static readonly string[] TabLabels = { "BUILD", "LOGISTICS", "UNITS", "TECH", "REGION", "NATION", "GLOBE", "INTEL", "OBJECTIVES", "LOG" };
        public static readonly string[] TabKeyChar = { "B", "L", "U", "T", "K", "J", "V", "I", "O", "H" };
        public static readonly string[] TabForKeyChar = { "b", "l", "u", "t", "k", "j", "v", "i", "o", "h" };
        static readonly string[] TabTips = new string[]
        {
            "BUILD (B) — 15 local structures. Click a card to enter placement ghost mode.",
            "LOGISTICS (L) — zone stock & net/day, auto-haul, workshop recipes (requires Workshop + idle ENG).",
            "UNITS (U) — 9 unit kinds: stats, cost and Train buttons (requires the right training building).",
            "TECH (T) — Tier-1 techs + Regional Command Net (research queue is global; one at a time).",
            "REGION (K) — Regional command: combine readiness, regional board & projects (unlocks with a Regional Hub).",
            "NATION (J) \u2014 National command: combine country, cyber defence & counters, RRG/recon, national projects, T3 techs, National Freight builder & queue.",
            "GLOBE (V) — Continental & Global command: coalition, GRI, deterrence, escalation (Phases 5).",
            "INTEL (I) — Region intel pool, interdiction and the full alert stack.",
            "OBJECTIVES (O) — Onboarding chain, secured checklist and region combine readiness.",
            "LOG (H) — Scrollable campaign event log (info / warn / red / signal)."
        };

        // ---- wiring ----
        Boot boot; GameController controller; RecoverySim sim; WorldView view; CameraRig rig;
        bool wired;

        // ---- cached per-frame data ----
        HudSnapshot snap; SelectionInfo selection; CameraState camState;
        int snapFrame = -1; bool snapValid;
        bool visible; string tab = ""; bool pauseOpen, controlsOpen;
        bool prevModalOpen;
        string toast = ""; bool toastBad; float toastUntil;
        string lastClick = "";
        int frameCount; int lastRepaintFrame = -1;
        float layoutScale = 1f, layoutOx = 0f, layoutOy = 0f;

        // screen-space layout rects
        Rect rTop, rStrip, rHint, rDrawer, rMinimap, rCam;
        readonly List<Rect> blockRects = new List<Rect>();

        // minimap
        Texture2D mapTex;
        // log drawer scroll (first visible row index; -1 = follow newest)
        int logTop = -1;
        bool dumped;
        // R11c national freight builder state (from/to zone, resource index, amount)
        int natFromZone = -1, natToZone = -1, natRes = 0; double natAmt = 20.0;
        // R12c global lift builder state
        int globLiftCountry = 0, globLiftRes = 0; double globLiftAmt = 20.0;
        // ---- H2/H3/H4 hackathon polish state (implementation in GameHudHackathon.cs)
        bool titleOpen, titleSettingsOpen, titleCreditsOpen, settingsOpen;
        string pendingScenario = "";
        float titleShownAt;
        bool aiXoOpen;
        AiAdvisorState aiState; long aiStateSnapTick = -1; float aiRefreshAt;
        bool hintsOff;
        int coachDismissedThrough = 0;
        int uiScalePct = 100;

        // ================================================================ setup
        public void Setup(Boot bootRef, GameController ctrl, RecoverySim simRef, WorldView viewRef, CameraRig rigRef)
        {
            boot = bootRef; controller = ctrl; sim = simRef; view = viewRef; rig = rigRef;
            if (controller != null)
            {
                controller.onHotkey += OnHotkey;
                controller.onHudAction += OnControllerAction;
                controller.PointerOverHud = PointerOverHud;
                controller.InputBlocked = false;
            }
            wired = true;
            RefreshSnap();
            LoadHackathonPrefs();
            if (bootRef != null && bootRef.ShowTitle) ReopenTitle();
        }

        void OnDestroy()
        {
            if (controller != null)
            {
                controller.onHotkey -= OnHotkey;
                controller.onHudAction -= OnControllerAction;
                if (controller.PointerOverHud == (Func<Vector2, bool>)PointerOverHud) controller.PointerOverHud = null;
            }
        }

        public bool Visible { get { return visible; } }
        public string OpenTabKey { get { return tab; } }

        // ================================================================ public controls (Boot demos / QA)
        public void OpenTab(string name)
        {
            tab = TabFromName(name);
            if (tab == "log") logTop = -1;
            lastClick = "tab:" + name;
        }

        public void CloseDrawer() { tab = ""; }

        public void OpenPauseMenu()
        {
            pauseOpen = true;
            PauseForMenu();
        }

        public void SetControlsOpen(bool open) { controlsOpen = open; }

        static string TabFromName(string name)
        {
            string n = (name ?? "").Trim().ToLowerInvariant();
            switch (n)
            {
                case "b": case "build": return "build";
                case "l": case "logi": case "logistics": return "logi";
                case "u": case "units": return "units";
                case "t": case "tech": return "tech";
                case "k": case "region": return "region";
                case "j": case "nation": return "nation";
                case "v": case "globe": return "globe";
                case "i": case "intel": return "intel";
                case "o": case "objectives": return "objectives";
                case "h": case "log": return "log";
                default: return "";
            }
        }

        // ================================================================ hooks: controller -> HUD
        void OnHotkey(string key)
        {
            if (controller == null || sim == null) return;
            key = (key ?? "").Trim().ToLowerInvariant();
            if (key == "f1") { controlsOpen = !controlsOpen; lastClick = "hotkey:f1"; return; }
        if (key == "f2") { aiXoOpen = !aiXoOpen; aiRefreshAt = 0f; lastClick = "hotkey:f2"; return; }
            if (key == "esc")
            {
                if (controlsOpen) { controlsOpen = false; lastClick = "hotkey:esc"; return; }
                if (aiXoOpen) { aiXoOpen = false; lastClick = "ai_close"; return; }
                if (pauseOpen && settingsOpen) { settingsOpen = false; lastClick = "hotkey:esc"; return; }
                if (pauseOpen) { ResumeFromPause(); lastClick = "resume"; return; }
                if (!string.IsNullOrEmpty(tab)) { tab = ""; lastClick = "drawer_close"; return; }
                if (sim.HasBlockingModal()) return;
                pauseOpen = true;
                PauseForMenu();
                lastClick = "pause_open";
                return;
            }
            if (sim.HasBlockingModal()) return;
            for (int i = 0; i < TabForKeyChar.Length; i++)
            {
                if (TabForKeyChar[i] == key) { ToggleTab(TabKeys[i]); return; }
            }
        }

        void OnControllerAction(string action)
        {
            if (controller == null || string.IsNullOrEmpty(action)) return;
            string msg = controller.LastActionText ?? "";
            bool show = false, bad = false;
            switch (action)
            {
                case "save": show = true; break;
                case "save_failed": show = true; bad = true; break;
                case "load": show = true; break;
                case "load_failed": show = true; bad = true; break;
                case "build_placed": show = true; break;
                case "build_denied": case "build_unavailable": show = true; bad = true; break;
                case "event_resolved": case "research": case "train": case "order_recipe": case "order_denied": show = true; break;
            }
            if (!show || string.IsNullOrEmpty(msg)) return;
            toast = msg; toastBad = bad; toastUntil = Time.unscaledTime + 2.8f;
        }

        void PauseForMenu()
        {
            if (controller == null || sim == null) return;
            if (controller.DemoPaused) return;
            if (!sim.State.Meta.Paused) controller.HandleHudAction("set_paused", true);
        }

        void ResumeFromPause()
        {
            pauseOpen = false;
            if (controller != null) controller.HandleHudAction("set_paused", false);
        }

        void ToggleTab(string key)
        {
            if (tab == key) tab = ""; else tab = key;
            if (tab == "log") logTop = -1;
            lastClick = "tab:" + key;
        }

        void ShowToast(string msg, bool bad)
        {
            if (string.IsNullOrEmpty(msg)) return;
            toast = msg; toastBad = bad; toastUntil = Time.unscaledTime + 2.8f;
        }

        // ================================================================ pointer capture (controller + camera input isolation)
        Vector2 GuiToRef(Vector2 guiPos)
        {
            return new Vector2((guiPos.x - layoutOx) / Mathf.Max(0.01f, layoutScale), (guiPos.y - layoutOy) / Mathf.Max(0.01f, layoutScale));
        }

        /// <summary>GameController.PointerOverHud: point is in Input.mousePosition space (bottom-left origin).</summary>
        public bool PointerOverHud(Vector2 screenBL)
        {
            Vector2 gp = new Vector2(screenBL.x, Screen.height - screenBL.y);
            for (int i = 0; i < blockRects.Count; i++) if (blockRects[i].Contains(gp)) return true;
            return false;
        }

        /// <summary>Alias used by tests / QA: GUI-space (top-left origin) point over any HUD panel.</summary>
        public bool PointerOverHudGui(Vector2 guiPos)
        {
            for (int i = 0; i < blockRects.Count; i++) if (blockRects[i].Contains(guiPos)) return true;
            return false;
        }

        void Block(Rect r) { blockRects.Add(r); }

        // ================================================================ data refresh
        void RefreshSnap()
        {
            if (sim == null || controller == null) return;
            snap = sim.GetHudSnapshot();
            selection = controller.SelectionInfo;
            if (rig != null)
            {
                bool hubAlive = false;
                ZoneState hz = sim.GetZone(controller.ZoneId);
                if (hz != null) for (int i = 0; i < hz.Buildings.Count; i++) { BuildingState hb = hz.Buildings[i]; if (hb != null && hb.Type == "hub" && hb.Built && !hb.Destroyed) { hubAlive = true; break; } }
                rig.regionalPrereqsMet = hubAlive && sim.HasTech("regional_net");
            }
            camState = rig != null ? rig.State : null;
            snapFrame = Time.frameCount; snapValid = true;
        }

        ZoneState Zone() { return sim != null && controller != null ? sim.GetZone(controller.ZoneId) : null; }

        static float Px(float v) { return v * HudTheme.S; }

        // ================================================================ OnGUI
        void OnGUI()
        {
            if (!wired || boot == null || controller == null || sim == null) return;
            if (Boot.NoHud || boot.Showcase) { visible = false; return; }
            Event e = Event.current;
            if (e == null) return;
            visible = true;
            if (e.type == EventType.Layout || !snapValid || snapFrame != Time.frameCount) RefreshSnap();
            if (snap == null) return;

            float s = Mathf.Min(Screen.width / RefW, Screen.height / RefH);
            if (uiScalePct != 100) s *= uiScalePct / 100f;
            if (s <= 0.01f) s = 1f;
            layoutScale = s;
            layoutOx = (Screen.width - RefW * s) * 0.5f;
            layoutOy = (Screen.height - RefH * s) * 0.5f;
            HudTheme.BeginFrame(s, layoutOx, layoutOy);
            HudTheme.EnsureStyles(s);
            HudTheme.ResetTip();
            blockRects.Clear();
            ComputeRects();

            if (e.type == EventType.Repaint && lastRepaintFrame != Time.frameCount) { lastRepaintFrame = Time.frameCount; frameCount++; }

            // H2: title / command briefing screen owns the whole frame while open
            if (titleOpen)
            {
                bool enTitle = GUI.enabled;
                GUI.enabled = true;
                DrawTitleScreen();
                GUI.enabled = enTitle;
                HudTheme.DrawTooltip();
                MaybeDumpHud();
                return;
            }

            string outcome = snap.Outcome ?? "playing";
            bool modal = sim.HasBlockingModal();
            if (modal && !prevModalOpen) { pauseOpen = false; controlsOpen = false; }
            prevModalOpen = modal;
            bool outcomeScreen = outcome != "playing";
            bool overlay = modal || pauseOpen || controlsOpen || outcomeScreen;

            bool wasEnabled = GUI.enabled;
            if (overlay) GUI.enabled = false;
            DrawTopBar();
            DrawStrategicStrip();
            DrawCyberStrip();
            DrawLeftColumn();
            DrawRightColumn();
            DrawTabStrip();
            DrawHintLine();
            DrawMinimap();
            DrawCameraCluster();
            if (!string.IsNullOrEmpty(tab)) DrawDrawer();
            DrawLockHint();
            DrawGhostBanner();
            GUI.enabled = wasEnabled;
            DrawHackathonOverlays();

            DrawToast();

            if (outcomeScreen)
            {
                DrawOutcomeScreen();
                Block(new Rect(0f, 0f, Screen.width, Screen.height));
            }
            else if (modal)
            {
                DrawEventModal();
            }
            else
            {
                if (pauseOpen)
                {
                    bool en = GUI.enabled;
                    GUI.enabled = !controlsOpen;
                    DrawPauseMenuH();
                    GUI.enabled = en;
                }
                if (controlsOpen)
                {
                    bool en2 = GUI.enabled;
                    GUI.enabled = true;
                    DrawControlsOverlay();
                    GUI.enabled = en2;
                }
            }

            HudTheme.DrawTooltip();
            MaybeDumpHud();
        }

        void ComputeRects()
        {
            rTop = HudTheme.R(0, 0, RefW, TopBarH);
            rStrip = HudTheme.R(0, RefH - StripH - HintH, RefW, StripH);
            rHint = HudTheme.R(0, RefH - HintH, RefW, HintH);
            rDrawer = HudTheme.R(286f, RefH - StripH - HintH - 8f - DrawerH, DrawerW, DrawerH);   // x 286..1046, y 466..826
            rMinimap = HudTheme.R(RefW - 8f - MinimapW, RefH - StripH - HintH - 8f - MinimapW, MinimapW, MinimapW); // 1192,626..826
            rCam = HudTheme.R(8f, RefH - StripH - HintH - 8f - 54f, 272f, 54f);                   // 8,772..826
        }

        // ================================================================ TOP BAR (48 px)
        void DrawTopBar()
        {
            Rect r = rTop;
            Block(r);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(r, HudTheme.BgGlass);
                HudTheme.Fill(new Rect(r.x, r.yMax - Px(3f), r.width, Px(1f)), HudTheme.A(HudTheme.Cyan, 0.22f));
                HudTheme.Fill(new Rect(r.x, r.yMax - Px(1f), r.width, Px(1f)), HudTheme.A(HudTheme.Border, 0.95f));
            }

            // ---- tier badge: active camera tier (LOCAL / REGIONAL / NATIONAL / CONTINENTAL / GLOBAL) · focus name
            int activeTier = ActiveTier();
            Rect rBadge = HudTheme.R(8f, 9f, 62f, 30f);
            Color badgeBd = activeTier == 0 ? HudTheme.A(HudTheme.Olive, 0.95f) : (activeTier == 1 ? HudTheme.A(HudTheme.Cyan, 0.95f) : (activeTier == 2 ? HudTheme.A(HudTheme.Amber, 0.95f) : (activeTier == 3 ? HudTheme.A(HudTheme.Green, 0.95f) : HudTheme.A(HudTheme.Red, 0.95f))));
            HudTheme.Panel(rBadge, HudTheme.A(HudTheme.Olive, 0.26f), badgeBd, 3);
            HudTheme.LabelC(rBadge, CameraMath.TierNames[activeTier], HudTheme.LabelCaps, HudTheme.Sand);
            Rect rZone = HudTheme.R(76f, 9f, 136f, 30f);
            string zname = ("\u00b7 " + (activeTier == 0 ? (snap.ZoneName ?? "ZONE") : StrategicZoneLabel(activeTier))).ToUpperInvariant();
            HudTheme.Label(rZone, HudTheme.Fit(zname, HudTheme.HeaderSm, rZone.width), HudTheme.HeaderSm, HudTheme.Text);
            Rect rTier = new Rect(rBadge.x, rBadge.y, rZone.xMax - rBadge.x, rBadge.height);
            HudTheme.Tip(rTier, CameraMath.TierNames[activeTier] + " COMMAND (L" + snap.CommandLevel + ") \u2014 " + StrategicZoneLabel(activeTier) + " \u00b7 " + (activeTier == 0 ? (snap.Kind + " \u00b7 " + snap.Biome) : ("view tier " + activeTier + " of 4")) +
                               "\n" + snap.RegionName + ", " + snap.CountryName + ", " + snap.ContinentName +
                               "\nZone state: " + snap.ZoneState + " \u00b7 mode: " + snap.ZoneMode +
                               "\nCommand levels unlock by securing + combining zones: Local \u2192 Regional \u2192 National \u2192 Continental \u2192 Global.");

            DrawZoomBar(HudTheme.R(216f, 4f, 116f, 40f));

            // ---- clock
            Rect rClock = HudTheme.R(338f, 8f, 98f, 32f);
            HudTheme.Label(rClock, HudTheme.Fit(snap.ClockText ?? "", HudTheme.NumLg, rClock.width), HudTheme.NumLg, HudTheme.Text);
            HudTheme.Tip(rClock, "CAMPAIGN CLOCK \u2014 " + snap.ClockText + "\nsim t=" + snap.T.ToString("0.0", Inv) + " s \u00b7 tick " + snap.Tick +
                                "\n1 sim-second = " + Balance.GAME_MIN_PER_SEC.ToString("0", Inv) + " game minutes; 1 day = " + (Balance.DAY_MIN / Balance.GAME_MIN_PER_SEC).ToString("0", Inv) + " sim-seconds. Space pauses; Tab cycles 1\u00d7/2\u00d7/4\u00d7.");

            // ---- speed cluster: pause, 1x, 2x, 4x
            bool paused = snap.Paused || controller.DemoPaused;
            string[] spLabels = { "II", "1\u00d7", "2\u00d7", "4\u00d7" };
            int[] spValues = { 0, 1, 2, 4 };
            string[] spTips = { "PAUSE / RESUME (Space)", "Normal speed (1\u00d7)", "Double speed (2\u00d7)", "Quad speed (4\u00d7)" };
            for (int i = 0; i < 4; i++)
            {
                Rect rb = HudTheme.R(440f + i * 22f, 10f, 20f, 28f);
                bool active = i == 0 ? paused : (!paused && snap.Speed == spValues[i]);
                Color acc = i == 0 ? HudTheme.Amber : HudTheme.Cyan;
                if (HudTheme.Button(rb, spLabels[i], true, acc, active))
                {
                    lastClick = i == 0 ? "pause" : ("speed" + spValues[i]);
                    if (i == 0) controller.HandleHudAction("toggle_pause", null);
                    else { controller.HandleHudAction("set_paused", false); controller.HandleHudAction("speed", spValues[i]); }
                    RefreshSnap();
                }
                HudTheme.Tip(rb, spTips[i] + "\nCurrent: " + (paused ? "PAUSED" : (snap.Speed + "\u00d7")));
            }

            // ---- 8 resource chips
            for (int k = 0; k < 8; k++)
            {
                double stock = snap.Stock != null && k < snap.Stock.Length ? snap.Stock[k] : 0.0;
                double cap = snap.Cap != null && k < snap.Cap.Length ? snap.Cap[k] : 0.0;
                double net = snap.NetPerDay != null && k < snap.NetPerDay.Length ? snap.NetPerDay[k] : 0.0;
                string keyName = snap.ResourceKeys != null && k < snap.ResourceKeys.Length ? snap.ResourceKeys[k] : HudTheme.ResShort[k];
                DrawResourceChip(HudTheme.R(536f + k * 47f, 6f, 44f, 36f), k, stock, cap, net, keyName);
            }

            // ---- meters
            DrawMeter(HudTheme.R(922f, 4f, 80f, 40f), "CONTROL", HudTheme.Num(snap.Control) + "/75",
                snap.Control >= Balance.SECURED_CONTROL_MIN ? HudTheme.Green : (snap.Control >= 40.0 ? HudTheme.Amber : HudTheme.Red),
                (float)(snap.Control / 100.0), 0.75f,
                "CONTROL \u2014 " + HudTheme.Num(snap.Control) + " (Secured needs \u2265 " + Balance.SECURED_CONTROL_MIN.ToString("0", Inv) + ")." +
                "\nControl* = " + HudTheme.Num(snap.ControlStar) + "; control moves toward Control* at \u2264 12/day." +
                (snap.ZoneSummary != null && !string.IsNullOrEmpty(snap.ZoneSummary.ControlBreakdown) ? "\n" + snap.ZoneSummary.ControlBreakdown : ""));
            DrawMeter(HudTheme.R(1004f, 4f, 80f, 40f), "STABILITY", HudTheme.Num(snap.Stability),
                snap.Stability >= Balance.SECURED_STABILITY_MIN ? HudTheme.Green : (snap.Stability >= 30.0 ? HudTheme.Amber : HudTheme.Red),
                (float)(snap.Stability / 100.0), 0.55f,
                "STABILITY \u2014 " + HudTheme.Num(snap.Stability) + " (Secured needs \u2265 " + Balance.SECURED_STABILITY_MIN.ToString("0", Inv) + ")." +
                (snap.ZoneSummary != null && !string.IsNullOrEmpty(snap.ZoneSummary.StabilityDeltaBreakdown) ? "\n" + snap.ZoneSummary.StabilityDeltaBreakdown : ""));
            DrawMeter(HudTheme.R(1086f, 4f, 80f, 40f), "THREAT", HudTheme.Num(snap.Threat),
                snap.Threat <= Balance.SECURED_THREAT_MAX ? HudTheme.Green : (snap.Threat <= 55.0 ? HudTheme.Amber : HudTheme.Red),
                (float)(snap.Threat / 100.0), 0.35f,
                "THREAT \u2014 " + HudTheme.Num(snap.Threat) + " (Secured needs \u2264 " + Balance.SECURED_THREAT_MAX.ToString("0", Inv) + ")." +
                (snap.ZoneSummary != null && !string.IsNullOrEmpty(snap.ZoneSummary.ThreatDeltaBreakdown) ? "\n" + snap.ZoneSummary.ThreatDeltaBreakdown : ""));
            DrawMeter(HudTheme.R(1168f, 4f, 80f, 40f), "POWER", HudTheme.Num(snap.PowerSupply) + "/" + HudTheme.Num(snap.PowerDemand),
                snap.PowerEff >= 0.999 ? HudTheme.Green : (snap.PowerEff >= 0.5 ? HudTheme.Amber : HudTheme.Red),
                (float)snap.PowerEff, -1f,
                "POWER \u2014 supply " + HudTheme.Num(snap.PowerSupply) + " PU / demand " + HudTheme.Num(snap.PowerDemand) + " PU \u00b7 efficiency \u00d7" + snap.PowerEff.ToString("0.00", Inv) +
                "\nPower deficit scales output by efficiency; build Power plants (+24 PU each).");
            DrawMeter(HudTheme.R(1250f, 4f, 80f, 40f), "INTEL", HudTheme.Num(snap.Intel), HudTheme.Cyan,
                (float)(snap.Intel / 100.0), -1f,
                "REGION INTEL \u2014 " + HudTheme.Num(snap.Intel) + " (region " + snap.RegionName + ")" +
                "\nInterdiction " + HudTheme.Num(snap.Interdiction) + " \u00b7 cyber threat " + HudTheme.Num(snap.CyberThreat) + " / defence " + HudTheme.Num(snap.CyberDefence) +
                "\nIntel reveals incoming raids and (Phase 3+) rogue movements.");

            // ---- MENU
            Rect rMenu = HudTheme.R(1338f, 10f, 54f, 28f);
            bool menuHover = HudTheme.Hover(rMenu);
            if (HudTheme.Button(rMenu, "MENU", true, HudTheme.Amber, pauseOpen))
            {
                lastClick = "menu";
                if (pauseOpen && !controlsOpen) ResumeFromPause();
                else { pauseOpen = true; controlsOpen = false; PauseForMenu(); }
            }
            HudTheme.Tip(rMenu, "MENU \u2014 pause menu: Resume, Save, Load, Controls (F1).\nEsc with nothing open also opens the pause menu." + (menuHover ? "" : ""));
        }

        // ================================================================ R10c strategic context (camera tiers 1..4)
        int ActiveTier()
        {
            if (camState != null) return CameraMath.ClampTier(camState.Tier);
            return rig != null ? CameraMath.ClampTier(rig.Tier) : 0;
        }

        string StrategicZoneLabel(int tier)
        {
            if (tier <= 0) return snap != null ? (snap.ZoneName ?? "") : "";
            if (tier == 1) return snap != null ? (snap.RegionName ?? "") : "";
            if (tier == 2) return snap != null ? (snap.CountryName ?? "") : "";
            if (tier == 3) return snap != null ? (snap.ContinentName ?? "") : "";
            return "GLOBE";
        }

        /// <summary>Compact strategic context strip between the side columns while a strategic board (tier >= 1) is shown.</summary>
        void DrawStrategicStrip()
        {
            if (snap == null || controller == null) return;
            int tier = ActiveTier();
            if (tier <= 0) return;
            Rect r = HudTheme.R(316f, 54f, 728f, 30f);
            Block(r);
            Color acc = tier == 1 ? HudTheme.Cyan : (tier == 2 ? HudTheme.Amber : (tier == 3 ? HudTheme.Green : HudTheme.Red));
            HudTheme.Panel(r, HudTheme.A(HudTheme.BgGlass, 0.94f), HudTheme.A(acc, 0.85f), 3);
            string left = CameraMath.TierNames[tier] + " \u00b7 " + StrategicZoneLabel(tier) + " \u00b7 L" + snap.CommandLevel;
            HudTheme.Label(new Rect(r.x + Px(10f), r.y, Px(292f), r.height), HudTheme.Fit(left.ToUpperInvariant(), HudTheme.LabelCaps, Px(292f)), HudTheme.LabelCaps, HudTheme.Sand);
            string metrics = "";
            try
            {
                if (sim != null && sim.State != null)
                {
                    if (tier == 1)
                    {
                        RegionState reg = sim.State.Regions[0];
                        metrics = "Secured " + sim.SecuredZones(0) + "/5 \u00b7 Interdiction " + HudTheme.Num(reg.Interdiction) + " \u00b7 Intel " + HudTheme.Num(reg.Intel) + " \u00b7 Combine " + (snap.Combine != null ? snap.Combine.RegionReadiness : "0/3");
                    }
                    else if (tier == 2)
                    {
                        int combinedRegions = 0;
                        for (int rI = 0; rI < Ids.RegionsPerCountry && rI < sim.State.Regions.Count; rI++) { RegionState rr = sim.State.Regions[rI]; if (rr != null && rr.Combined) combinedRegions++; }
                        CountryState co = sim.State.Countries.Count > 0 ? sim.State.Countries[0] : null;
                        metrics = "Regions " + combinedRegions + "/3 \u00b7 Cyber threat " + HudTheme.Num(snap.CyberThreat) + " \u00b7 Defence " + HudTheme.Num(sim.CyberDefence(0)) + " \u00b7 " + (co != null && co.Combined ? "COMBINED" : "not combined");
                    }
                    else if (tier == 3)
                    {
                        int combinedCountries = 0;
                        for (int cI = 0; cI < Ids.CountriesPerContinent && cI < sim.State.Countries.Count; cI++) { CountryState co = sim.State.Countries[cI]; if (co != null && co.Combined) combinedCountries++; }
                        ContinentState ct = sim.State.Continents.Count > 0 ? sim.State.Continents[0] : null;
                        metrics = "Countries " + combinedCountries + "/3 \u00b7 Deterrence " + HudTheme.Num(snap.Deterrence) + " \u00b7 GRI " + HudTheme.Num(snap.Gri) + " \u00b7 " + (ct != null && ct.Combined ? "COMBINED" : "not combined");
                    }
                    else
                    {
                        int cc = 0;
                        for (int cI = 0; cI < sim.State.Continents.Count; cI++) { ContinentState ct = sim.State.Continents[cI]; if (ct != null && ct.Combined) cc++; }
                        metrics = "Continents " + cc + "/3 \u00b7 Capacity " + HudTheme.Num(snap.RogueCapacity) + " \u00b7 Escalation " + HudTheme.Num(snap.Escalation) + " \u00b7 GRI " + HudTheme.Num(snap.Gri) + " \u00b7 L" + snap.CommandLevel;
                    }
                }
            }
            catch (Exception) { metrics = ""; }
            if (metrics.Length > 0)
                HudTheme.LabelR(new Rect(r.x + Px(302f), r.y, r.width - Px(312f), r.height), HudTheme.Fit(metrics, HudTheme.Small, r.width - Px(312f)), HudTheme.Small, HudTheme.Text);
            HudTheme.Tip(r, "Strategic view \u2014 wheel in/out to hand off between the LOCAL diorama and the tier boards. Q/E orbit \u00b7 R/F tilt \u00b7 Home reset.");
        }

        void DrawZoomBar(Rect r)
        {
            // caption: ZOOM d=60 · TACTICAL
            double d = camState != null ? camState.ZoomD : CameraMath.StartupZoomD;
            string band = camState != null ? CameraMath.LocalBandName(camState.OrthoSize) : "TACTICAL";
            string cap = "ZOOM " + HudTheme.Num(d) + " \u00b7 " + band;
            HudTheme.Label(new Rect(r.x, r.y + Px(1f), r.width, Px(14f)), HudTheme.Fit(cap, HudTheme.Tiny, r.width), HudTheme.Tiny, HudTheme.Muted);

            int curTier = camState != null ? CameraMath.ClampTier(camState.Tier) : 0;
            int maxU = rig != null ? CameraMath.ClampTier(rig.maxUnlockedTier) : 0;
            float sw = Px(20f), sh = Px(8f), gap = Px(2f);
            float x0 = r.x + Px(2f), y0 = r.y + Px(23f);
            string tip = "ZOOM BAR \u2014 zoom_d=" + HudTheme.Num(d) + " (ortho height " + (camState != null ? camState.OrthoSize.ToString("0.##", Inv) : HudTheme.Num(d * 0.62)) + ")" +
                         "\nLOCAL [2\u2013210) fit 80 \u00b7 REGIONAL [210\u2013520) fit 484 \u00b7 NATIONAL [520\u2013900) fit 806 \u00b7 CONTINENTAL [900\u20131400) fit 1258 \u00b7 GLOBAL [1400\u20132000] fit 1500";
            for (int i = 0; i < 5; i++)
            {
                Rect seg = new Rect(x0 + i * (sw + gap), y0, sw, sh);
                bool unlocked = i <= maxU;
                bool active = i == curTier;
                Color fill = active ? HudTheme.Amber : (unlocked ? HudTheme.A(HudTheme.Cyan, 0.75f) : HudTheme.A(HudTheme.Border, 0.45f));
                Color bd = active ? Color.white : (unlocked ? HudTheme.Cyan : HudTheme.A(HudTheme.Olive, 0.8f));
                HudTheme.Panel(seg, fill, bd, 2);
                if (!unlocked)
                {
                    // locked tier marker: diagonal slash drawn as a tiny bright pixel block
                    if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(seg.x + seg.width - Px(5f), seg.y + Px(2f), Px(3f), seg.height - Px(4f)), HudTheme.A(HudTheme.Red, 0.8f));
                }
                tip += "\n" + CameraMath.TierNames[i] + (i == curTier ? " \u25b8 active" : "") + (unlocked ? "" : " \u2014 LOCKED (clamp " + CameraMath.LockClamp(i).ToString("0", Inv) + ")");
            }
            if (camState != null && !string.IsNullOrEmpty(camState.LockHint)) tip += "\n" + CameraMath.HudLockLine(camState.LockHint);
            HudTheme.Tip(r, tip);
        }

        // Compact stock/cap for the narrow 44 px resource chips (e.g. "40/100", "14/30", "40/2.5k").
        static string ChipVal(double stock, double cap)
        {
            long si = (long)Math.Floor(stock + 1e-6);
            long ci = (long)Math.Round(cap);
            string cs = ci >= 1000 ? (ci / 1000.0).ToString("0.#", Inv) + "k" : ci.ToString(Inv);
            return si.ToString(Inv) + "/" + cs;
        }

        void DrawResourceChip(Rect rc, int k, double stock, double cap, double net, string keyName)
        {
            Color acc = HudTheme.ResColors[k];
            bool low = stock <= 0.05 * Math.Max(cap, 1.0) || (stock <= 0.2 * cap && net < -0.05);
            bool full = cap > 0.0 && stock >= cap - 0.05;
            bool hov = HudTheme.Hover(rc) && GUI.enabled;
            Color bd = low ? HudTheme.Red : (full ? HudTheme.Amber : (hov ? HudTheme.Cyan : HudTheme.A(HudTheme.Border, 0.9f)));
            if (stock <= 0.001 && cap > 0.0) { float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f); bd = HudTheme.A(HudTheme.Red, pulse); }
            Color fill = hov ? HudTheme.Mix(HudTheme.BgRaised, HudTheme.Cyan, 0.10f) : HudTheme.BgRaised;
            HudTheme.Panel(rc, fill, bd, 3);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(rc.x + Px(2f), rc.y + Px(4f), Px(2f), rc.height - Px(8f)), acc);

            HudTheme.Label(new Rect(rc.x + Px(6f), rc.y + Px(1f), rc.width - Px(8f), Px(12f)), HudTheme.ResShort[k], HudTheme.Tiny, acc);
            string val = ChipVal(stock, cap);
            Color vc = low ? HudTheme.Red : (full ? HudTheme.Amber : HudTheme.Text);
            float vw = rc.width - Px(8f);
            GUIStyle vs = HudTheme.NumSm;
            if (HudTheme.TextW(val, vs) > vw) vs = HudTheme.Tiny;
            HudTheme.Label(new Rect(rc.x + Px(6f), rc.y + Px(12f), vw, Px(14f)), HudTheme.Fit(val, vs, vw), vs, vc);
            Color nc = net > 0.05 ? HudTheme.Green : (net < -0.05 ? HudTheme.Red : HudTheme.Muted);
            HudTheme.Label(new Rect(rc.x + Px(6f), rc.y + Px(24f), rc.width - Px(8f), Px(11f)), HudTheme.Signed(net) + "/d", HudTheme.Tiny, nc);

            string tip = HudTheme.ResNames[k].ToUpperInvariant() + " (" + keyName + ") \u2014 " + HudTheme.Num(stock) + " / " + HudTheme.Num(cap) + " \u00b7 net " + HudTheme.Signed(net) + "/day" +
                         (low ? "\nLOW \u2014 " + (stock <= 0.001 ? "stock empty; production and orders needing it are blocked." : "stock below 20 % of capacity with negative net.") : "") +
                         (full ? "\nFULL \u2014 at storage capacity; overflow is lost." : "") +
                         "\nStored in the focused Direct zone pool. Click to open LOGISTICS.";
            HudTheme.Tip(rc, tip);
            if (HudTheme.Hit(rc, true)) { lastClick = "chip:" + keyName; ToggleTab("logi"); }
        }

        void DrawMeter(Rect r, string caption, string value, Color color, float frac, float tick, string tip)
        {
            HudTheme.Label(new Rect(r.x, r.y + Px(2f), r.width, Px(12f)), caption, HudTheme.Tiny, HudTheme.Muted);
            HudTheme.Label(new Rect(r.x, r.y + Px(14f), r.width, Px(16f)), HudTheme.Fit(value, HudTheme.NumSm, r.width), HudTheme.NumSm, color);
            Rect bar = new Rect(r.x, r.y + Px(33f), r.width, Px(4f));
            HudTheme.Bar(bar, frac, color, HudTheme.A(HudTheme.Border, 0.55f));
            if (tick > 0f && tick < 1f && HudTheme.IsRepaint) HudTheme.Fill(new Rect(bar.x + bar.width * tick - Px(0.5f), bar.y - Px(1f), Px(1f), bar.height + Px(2f)), HudTheme.A(HudTheme.Text, 0.85f));
            HudTheme.Tip(r, tip);
        }

        // ================================================================ LEFT COLUMN (300 px)
        void DrawLeftColumn()
        {
            float x = 8f, y = 56f, w = LeftW;
            ZoneState z = Zone();
            int nObj = snap.Objectives != null ? snap.Objectives.Count : 0;
            int doneObj = 0; for (int i = 0; i < nObj; i++) if (snap.Objectives[i].Done) doneObj++;

            // ---------- Objectives card
            const int maxObjRows = 7;
            int rows = Math.Min(nObj, maxObjRows);
            bool objMore = nObj > maxObjRows;
            float hObj = 30f + rows * 17f + (objMore ? 15f : 0f) + 8f;
            if (rows == 0) hObj = 48f;
            DrawLeftCard(x, y, w, hObj, "OBJECTIVES", doneObj + "/" + nObj, HudTheme.Amber);
            float cy = y + 30f;
            if (rows == 0)
            {
                HudTheme.Label(HudTheme.R(x + 10f, cy, w - 20f, 16f), "No objectives reported.", HudTheme.Small, HudTheme.Muted);
            }
            else
            {
                int start = 0;
                if (objMore)
                {
                    for (int i = 0; i < nObj; i++) if (snap.Objectives[i].Active) { start = Math.Max(0, Math.Min(nObj - maxObjRows, i - 2)); break; }
                }
                for (int r = 0; r < rows; r++)
                {
                    ObjectiveItem o = snap.Objectives[start + r];
                    string mark = o.Done ? "[x]" : (o.Active ? "[>]" : "[ ]");
                    Color mc = o.Done ? HudTheme.Green : (o.Active ? HudTheme.Amber : HudTheme.Muted);
                    Rect rr = HudTheme.R(x + 8f, cy + r * 17f, w - 16f, 16f);
                    HudTheme.Label(new Rect(rr.x, rr.y, Px(26f), rr.height), mark, HudTheme.Small, mc);
                    HudTheme.Label(new Rect(rr.x + Px(26f), rr.y, rr.width - Px(26f), rr.height), HudTheme.Fit(o.Text ?? "", HudTheme.Small, rr.width - Px(26f)), HudTheme.Small, o.Done ? HudTheme.Muted : (o.Active ? HudTheme.Text : HudTheme.Sand));
                    HudTheme.Tip(rr, "OBJECTIVE " + (o.Index + 1) + " \u2014 " + (o.Text ?? "") + "\n" + (o.Done ? "Done." : (o.Active ? "Active \u2014 complete this step next." : "Pending.")));
                }
                if (objMore) HudTheme.Label(HudTheme.R(x + 34f, cy + rows * 17f, w - 44f, 14f), "+" + (nObj - rows) + " more \u2014 open OBJECTIVES (O)", HudTheme.Tiny, HudTheme.Muted);
            }
            y += hObj + 8f;

            // ---------- Alerts card
            List<AlertItem> alerts = snap.Alerts ?? new List<AlertItem>();
            int shownAlerts = Math.Min(3, alerts.Count);
            float textW = w - 34f;
            float[] ah = new float[shownAlerts];
            float sumAh = 0f;
            for (int i = 0; i < shownAlerts; i++)
            {
                float th = HudTheme.TextH(alerts[i].Text ?? "", HudTheme.SmallWrap, Px(textW));
                ah[i] = Mathf.Clamp(th, Px(15f), Px(42f)) + Px(10f);
                sumAh += ah[i];
            }
            float hAlerts = 30f + (shownAlerts == 0 ? 18f : sumAh + (alerts.Count > 3 ? 15f : 0f)) + 8f;
            DrawLeftCard(x, y, w, hAlerts, "ALERTS", alerts.Count.ToString(Inv), alerts.Count > 0 ? HudTheme.Red : HudTheme.Muted);
            cy = y + 30f;
            if (shownAlerts == 0)
            {
                HudTheme.Label(HudTheme.R(x + 10f, cy, w - 20f, 16f), "All quiet \u2014 no active alerts.", HudTheme.Small, HudTheme.Muted);
            }
            else
            {
                for (int i = 0; i < shownAlerts; i++)
                {
                    AlertItem a = alerts[i];
                    Color sc = SeverityColor(a.Severity);
                    Rect rr = HudTheme.R(x + 8f, cy, w - 16f, ah[i] / layoutScale - 4f);
                    Block(rr);
                    HudTheme.Panel(rr, HudTheme.A(HudTheme.BgRaised, 0.85f), HudTheme.A(sc, 0.75f), 3);
                    if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(rr.x + Px(2f), rr.y + Px(3f), Px(3f), rr.height - Px(6f)), sc);
                    HudTheme.Label(new Rect(rr.x + Px(10f), rr.y + Px(3f), rr.width - Px(14f), rr.height - Px(6f)), a.Text ?? "", HudTheme.SmallWrap, sc == HudTheme.Muted ? HudTheme.Text : HudTheme.Mix(HudTheme.Text, sc, 0.45f));
                    HudTheme.Tip(rr, "ALERT #" + (a.Priority > 0 ? a.Priority.ToString(Inv) : (i + 1).ToString(Inv)) + " (" + (a.Severity ?? "info").ToUpperInvariant() + ") \u2014 " + (a.Text ?? ""));
                    cy += ah[i] / layoutScale;
                    if (!alerts[i].Equals(a)) break;
                    cy = cy; // (kept explicit)
                    // advance in screen px corrected below
                }
                if (alerts.Count > 3) HudTheme.Label(HudTheme.R(x + 10f, y + hAlerts - 20f, w - 20f, 14f), "+" + (alerts.Count - 3) + " more \u2014 open INTEL (I) for the full stack", HudTheme.Tiny, HudTheme.Muted);
            }
            y += hAlerts + 8f;

            // ---------- Log ticker card
            List<TickerItem> tick = snap.LogTicker ?? new List<TickerItem>();
            int shownLog = Math.Min(3, tick.Count);
            float[] lh = new float[shownLog];
            float sumLh = 0f;
            for (int i = 0; i < shownLog; i++)
            {
                float th = HudTheme.TextH(tick[i].Text ?? "", HudTheme.SmallWrap, Px(w - 34f));
                lh[i] = Mathf.Clamp(th, Px(14f), Px(28f)) + Px(4f);
                sumLh += lh[i];
            }
            float hLog = 30f + (shownLog == 0 ? 18f : sumLh) + 8f;
            if (y + hLog > 620f) hLog = Math.Max(46f, 620f - y);
            DrawLeftCard(x, y, w, hLog, "LOG", "latest " + shownLog, HudTheme.Cyan);
            cy = y + 30f;
            if (shownLog == 0)
            {
                HudTheme.Label(HudTheme.R(x + 10f, cy, w - 20f, 16f), "No log entries yet.", HudTheme.Small, HudTheme.Muted);
            }
            else
            {
                for (int i = 0; i < shownLog; i++)
                {
                    Color kc = KindColor(tick[i].Kind);
                    Rect rr = HudTheme.R(x + 8f, cy, w - 16f, lh[i] / layoutScale);
                    if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(rr.x + Px(1f), rr.y + Px(5f), Px(5f), Px(5f)), kc);
                    HudTheme.Label(new Rect(rr.x + Px(12f), rr.y + Px(2f), rr.width - Px(14f), rr.height - Px(2f)), tick[i].Text ?? "", HudTheme.SmallWrap, HudTheme.Mix(HudTheme.Muted, kc, 0.35f));
                    HudTheme.Tip(rr, "[" + (tick[i].Kind ?? "info").ToUpperInvariant() + "] " + (tick[i].Text ?? "") + "\nOpen LOG (H) for the full campaign log.");
                    cy += lh[i] / layoutScale;
                }
            }
        }

        void DrawLeftCard(float x, float y, float w, float h, string title, string right, Color accent)
        {
            Rect r = HudTheme.R(x, y, w, h);
            Block(r);
            HudTheme.Panel(r, HudTheme.BgRaised, HudTheme.A(HudTheme.Border, 0.95f), 4);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(new Rect(r.x + Px(3f), r.y + Px(6f), Px(3f), Px(16f)), accent);
                HudTheme.Fill(new Rect(r.x + Px(10f), r.y + Px(29f), r.width - Px(20f), Px(1f)), HudTheme.A(HudTheme.Border, 0.8f));
            }
            HudTheme.Label(HudTheme.R(x + 12f, y + 6f, w - 80f, 20f), title, HudTheme.LabelCaps, accent);
            if (!string.IsNullOrEmpty(right)) HudTheme.LabelR(HudTheme.R(x + w - 92f, y + 6f, 82f, 20f), right, HudTheme.LabelCaps10, HudTheme.Muted);
        }

        Color SeverityColor(string sev)
        {
            if (sev == "red") return HudTheme.Red;
            if (sev == "amber") return HudTheme.Amber;
            return HudTheme.Cyan;
        }

        Color KindColor(string kind)
        {
            if (kind == "red") return HudTheme.Red;
            if (kind == "warn") return HudTheme.Amber;
            if (kind == "signal") return HudTheme.Cyan;
            return HudTheme.Muted;
        }

        // ================================================================ RIGHT COLUMN (340 px): inspector / zone summary
        void DrawRightColumn()
        {
            float x = 1052f, y = 56f, w = RightW;
            if (selection != null)
            {
                if (selection.Units != null && selection.Units.Length > 0) { DrawUnitSelection(x, y, w); return; }
                if (selection.Buildings != null && selection.Buildings.Length > 0) { DrawBuildingInspect(x, y, w, selection.Buildings[0]); return; }
                if (selection.Sites != null && selection.Sites.Length > 0) { DrawSiteInspect(x, y, w, selection.Sites[0]); return; }
                if (selection.RaiderIds != null && selection.RaiderIds.Length > 0) { DrawRaiderInspect(x, y, w, selection.RaiderIds[0]); return; }
            }
            DrawZoneSummary(x, y, w);
        }

        Rect RightCard(float x, float y, float w, float h, string title, Color accent)
        {
            if (y + h > 620f) h = Math.Max(60f, 620f - y);
            Rect r = HudTheme.R(x, y, w, h);
            Block(r);
            HudTheme.Panel(r, HudTheme.BgRaised, HudTheme.A(HudTheme.Border, 0.95f), 4);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(new Rect(r.x + Px(3f), r.y + Px(6f), Px(3f), Px(16f)), accent);
                HudTheme.Fill(new Rect(r.x + Px(10f), r.y + Px(29f), r.width - Px(20f), Px(1f)), HudTheme.A(HudTheme.Border, 0.8f));
            }
            HudTheme.Label(HudTheme.R(x + 12f, y + 6f, w - 24f, 20f), title, HudTheme.LabelCaps, accent);
            return r;
        }

        static double CargoTotal(double[] a)
        {
            if (a == null) return 0.0;
            double t = 0.0; for (int i = 0; i < a.Length && i < 8; i++) t += a[i];
            return t;
        }

        static string SiteName(ZoneState z, int siteId, out SiteState site, out bool isKey, out string kind)
        {
            site = null; isKey = false; kind = "";
            if (z != null)
            {
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    if (s != null && s.Id == siteId) { site = s; isKey = s.Key; kind = s.Kind; break; }
                }
            }
            if (string.IsNullOrEmpty(kind)) return "Site #" + siteId;
            if (isKey) { var kd = T.KeyPoi(kind); if (kd != null && !string.IsNullOrEmpty(kd.Name)) return kd.Name; }
            else { var sd = T.Poi(kind); if (sd != null && !string.IsNullOrEmpty(sd.Name)) return sd.Name; }
            return kind;
        }

        void DrawUnitSelection(float x, float y, float w)
        {
            SelectionUnitInfo[] units = selection.Units;
            int n = units.Length;
            int shown = Math.Min(n, 4);
            float h = 36f + shown * 74f + 62f + 8f;
            RightCard(x, y, w, h, "SELECTION \u2014 " + n + " UNIT" + (n == 1 ? "" : "S"), HudTheme.Amber);
            for (int i = 0; i < shown; i++)
            {
                SelectionUnitInfo u = units[i];
                float uy = y + 36f + i * 74f;
                string nm = (!string.IsNullOrEmpty(u.Name) ? u.Name : (u.Kind ?? "unit").ToUpperInvariant() + "-" + u.Id);
                HudTheme.Label(HudTheme.R(x + 12f, uy, w - 70f, 18f), HudTheme.Fit(nm, HudTheme.HeaderSm, Px(w - 70f)), HudTheme.HeaderSm, HudTheme.Text);
                HudTheme.LabelR(HudTheme.R(x + w - 66f, uy, 54f, 18f), (u.Kind ?? "").ToUpperInvariant(), HudTheme.LabelCaps10, HudTheme.Amber);
                string l2 = (u.Task ?? "idle").ToUpperInvariant() + " \u00b7 " + (u.Rank ?? "Rookie").ToUpperInvariant() + " \u00d7" + u.Vet.ToString("0.0", Inv) + " \u00b7 KILLS " + u.Kills;
                HudTheme.Label(HudTheme.R(x + 12f, uy + 18f, w - 24f, 14f), HudTheme.Fit(l2, HudTheme.Tiny, Px(w - 24f)), HudTheme.Tiny, HudTheme.Muted);
                float frac = u.HpMax > 1e-9 ? (float)Math.Max(0.0, Math.Min(1.0, u.Hp / u.HpMax)) : 1f;
                Color hc = frac > 0.6f ? HudTheme.Green : (frac > 0.3f ? HudTheme.Amber : HudTheme.Red);
                Rect hb = HudTheme.R(x + 12f, uy + 38f, w - 24f - 78f, 7f);
                HudTheme.Bar(hb, frac, hc, HudTheme.A(HudTheme.Border, 0.6f));
                HudTheme.LabelR(HudTheme.R(x + w - 12f - 74f, uy + 33f, 74f, 16f), "HP " + HudTheme.Num(u.Hp) + "/" + HudTheme.Num(u.HpMax), HudTheme.NumSm, hc);
                double ct = CargoTotal(u.Cargo);
                string cargo = ct > 1e-6 ? ("CARGO: " + HudTheme.CargoText(u.Cargo, 4) + " (" + HudTheme.Num(ct) + "/" + HudTheme.Num(u.Carry) + ")") : "CARGO: empty";
                HudTheme.Label(HudTheme.R(x + 12f, uy + 50f, w - 24f, 14f), HudTheme.Fit(cargo, HudTheme.Tiny, Px(w - 24f)), HudTheme.Tiny, ct > 1e-6 ? HudTheme.Sand : HudTheme.Muted);
            }
            if (n > shown) HudTheme.Label(HudTheme.R(x + 12f, y + 36f + shown * 74f - 4f, w - 24f, 14f), "+" + (n - shown) + " more selected (showing first " + shown + ")", HudTheme.Tiny, HudTheme.Muted);

            float by = y + h - 64f;
            float bw = (w - 24f - 3f * 4f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                Rect rb = HudTheme.R(x + 12f + i * (bw + 4f), by, bw, 26f);
                if (HudTheme.Button(rb, hudOrderLabels[i], true, hudOrderColors[i])) DoUnitOrderQuick(i);
                HudTheme.Tip(rb, hudOrderTips[i]);
            }
            HudTheme.Label(HudTheme.R(x + 12f, y + h - 32f, w - 24f, 24f), "Right-click a raider, site or building on the map for context orders.", HudTheme.TinyWrap, HudTheme.Muted);
        }

        static readonly string[] hudOrderLabels = { "RECOVER", "HAUL", "DELIVER", "STOP" };
        static readonly Color[] hudOrderColors = { HudTheme.Green, HudTheme.Amber, HudTheme.Cyan, HudTheme.Muted };
        static readonly string[] hudOrderTips =
        {
            "RECOVER \u2014 send the selected engineer team(s) to the nearest Fresh recovery site.",
            "HAUL \u2014 send the selected carrier(s) to the nearest site cache.",
            "DELIVER \u2014 send the selected carrier(s) to the nearest built Depot / HQ / Camp.",
            "STOP \u2014 idle the selected units at their current position (X)."
        };

        void DoUnitOrderQuick(int which)
        {
            ZoneState z = Zone();
            if (z == null) return;
            int[] ids = controller.SelectedUnitIdsArray();
            if (ids == null || ids.Length == 0) return;
            double cx = 48.0, cy = 48.0; int cnt = 0;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u == null || u.Hp <= 0) continue;
                for (int k = 0; k < ids.Length; k++) if (ids[k] == u.Id) { cx += u.X; cy += u.Y; cnt++; }
            }
            if (cnt > 0) { cx /= cnt; cy /= cnt; }
            if (which == 3) { controller.HandleHudAction("stop", null); return; }
            if (which == 0)
            {
                double best = 1e18; int bid = -1;
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    if (s == null || s.State != "Fresh") continue;
                    double d = (s.Tx - cx) * (s.Tx - cx) + (s.Ty - cy) * (s.Ty - cy);
                    if (d < best) { best = d; bid = s.Id; }
                }
                if (bid < 0) { ShowToast("No Fresh recovery site on the map.", true); return; }
                FireAndToast("order_recover", bid);
                return;
            }
            if (which == 1)
            {
                double best = 1e18; int bid = -1;
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    if (s == null || CargoTotal(s.Cache) <= 1e-6) continue;
                    double d = (s.Tx - cx) * (s.Tx - cx) + (s.Ty - cy) * (s.Ty - cy);
                    if (d < best) { best = d; bid = s.Id; }
                }
                if (bid < 0) { ShowToast("No site cache to haul right now.", true); return; }
                FireAndToast("order_haul", bid);
                return;
            }
            if (which == 2)
            {
                double best = 1e18; int bid = -1;
                for (int i = 0; i < z.Buildings.Count; i++)
                {
                    BuildingState b = z.Buildings[i];
                    if (b == null || !b.Built || b.Destroyed) continue;
                    if (b.Type != "depot" && b.Type != "hq" && b.Type != "camp") continue;
                    double d = (b.Tx - cx) * (b.Tx - cx) + (b.Ty - cy) * (b.Ty - cy);
                    if (d < best) { best = d; bid = b.Id; }
                }
                if (bid < 0) { ShowToast("No built Depot / HQ / Camp to deliver to.", true); return; }
                FireAndToast("order_deliver", bid);
            }
        }

        void FireAndToast(string action, object arg)
        {
            bool ok = controller.HandleHudAction(action, arg);
            ShowToast(controller.LastActionText, !ok);
            if (ok) lastClick = action;
        }

        void DrawBuildingInspect(float x, float y, float w, SelectionBuildingInfo b)
        {
            var bd = T.Building(b.Type ?? "");
            string name = bd != null ? bd.Name : (b.Type ?? "Building");
            float h = 36f + 5f * 18f + 44f;
            RightCard(x, y, w, h, "INSPECT \u2014 BUILDING #" + b.Id, HudTheme.Amber);
            float cy = y + 36f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 20f), HudTheme.Fit(name.ToUpperInvariant(), HudTheme.HeaderSm, Px(w - 24f)), HudTheme.HeaderSm, HudTheme.Text);
            HudTheme.LabelR(HudTheme.R(x + w - 110f, cy, 98f, 20f), (b.State ?? "").ToUpperInvariant(), HudTheme.LabelCaps10, b.State == "Built" ? HudTheme.Green : (b.State == "Destroyed" ? HudTheme.Red : HudTheme.Amber));
            cy += 22f;
            float frac = b.HpMax > 1e-9 ? (float)Math.Max(0.0, Math.Min(1.0, b.Hp / b.HpMax)) : 0f;
            Color hc = frac > 0.6f ? HudTheme.Green : (frac > 0.3f ? HudTheme.Amber : HudTheme.Red);
            Rect hb = HudTheme.R(x + 12f, cy + 4f, w - 24f - 96f, 7f);
            HudTheme.Bar(hb, frac, hc, HudTheme.A(HudTheme.Border, 0.6f));
            HudTheme.LabelR(HudTheme.R(x + w - 12f - 90f, cy, 90f, 16f), "HP " + HudTheme.Num(b.Hp) + "/" + HudTheme.Num(b.HpMax), HudTheme.NumSm, hc);
            cy += 22f;
            string l1 = "Tile " + b.Tx + "," + b.Ty + (bd != null ? (" \u00b7 " + (bd.PowerSupply > 0 ? "+" : "") + HudTheme.Num(bd.PowerSupply > 0 ? bd.PowerSupply : -bd.PowerDraw) + " PU") : "");
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), l1, HudTheme.Small, HudTheme.Muted);
            cy += 18f;
            if (!b.Built && !b.Destroyed)
            {
                double secs = bd != null ? bd.BuildSecs : 0.0;
                float prog = secs > 1e-9 ? (float)Math.Max(0.0, Math.Min(1.0, 1.0 - b.BuildLeft / secs)) : 0f;
                HudTheme.Bar(HudTheme.R(x + 12f, cy + 4f, w - 24f - 90f, 6f), prog, HudTheme.Amber, HudTheme.A(HudTheme.Border, 0.6f));
                HudTheme.LabelR(HudTheme.R(x + w - 12f - 84f, cy, 84f, 16f), "BUILD " + HudTheme.Num(Math.Max(0.0, b.BuildLeft)) + "s", HudTheme.Tiny, HudTheme.Amber);
                cy += 18f;
            }
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 28f), "Select an engineer team, then right-click the building on the map to repair it.", HudTheme.TinyWrap, HudTheme.Muted);
            Rect r1 = HudTheme.R(x + 12f, y + h - 36f, 110f, 26f);
            if (HudTheme.Button(r1, "CENTRE", true, HudTheme.Cyan)) { lastClick = "centre"; controller.HandleHudAction("focus_selection", null); }
            HudTheme.Tip(r1, "Centre the camera on the inspected building (C).");
            Rect r2 = HudTheme.R(x + 128f, y + h - 36f, 100f, 26f);
            if (HudTheme.Button(r2, "CLOSE", true, HudTheme.Muted)) { lastClick = "inspect_close"; controller.ClearSelection(); RefreshSnap(); }
            HudTheme.Tip(r2, "Clear the inspection (Esc).");
        }

        UnitState NearestIdle(ZoneState z, string kindA, string kindB, double tx, double ty)
        {
            if (z == null) return null;
            UnitState best = null; double bd = 1e18;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u == null || u.Hp <= 0 || u.Task != "idle") continue;
                if (u.Kind != kindA && u.Kind != kindB) continue;
                double d = (u.X - tx) * (u.X - tx) + (u.Y - ty) * (u.Y - ty);
                if (d < bd) { bd = d; best = u; }
            }
            return best;
        }

        void DrawSiteInspect(float x, float y, float w, SelectionSiteInfo s)
        {
            ZoneState z = Zone();
            SiteState full; bool isKey; string kind;
            string name = SiteName(z, s.Id, out full, out isKey, out kind);
            double[] cache = s.Cache ?? new double[8];
            double cacheTotal = CargoTotal(cache);
            float h = 36f + 5f * 18f + 36f + 18f + 40f;
            RightCard(x, y, w, h, "INSPECT \u2014 " + (isKey ? "KEY SITE" : "SITE") + " #" + s.Id, isKey ? HudTheme.Sand : HudTheme.Amber);
            float cy = y + 36f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 96f, 20f), HudTheme.Fit(name.ToUpperInvariant(), HudTheme.HeaderSm, Px(w - 96f)), HudTheme.HeaderSm, HudTheme.Text);
            Color sc = s.State == "Fresh" ? HudTheme.Sand : (s.State == "Restored" ? HudTheme.Green : HudTheme.Cyan);
            HudTheme.LabelR(HudTheme.R(x + w - 92f, cy, 80f, 20f), (s.State ?? "").ToUpperInvariant(), HudTheme.LabelCaps10, sc);
            cy += 22f;
            string l1 = (isKey ? "Key recovery node" : "Standard recovery site") + " \u00b7 plan risk " + (full != null ? (isKey ? KeyRisk(kind).ToString("0", Inv) : StdRisk(kind).ToString("0", Inv)) : "?") + "%";
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), HudTheme.Fit(l1, HudTheme.Small, Px(w - 24f)), HudTheme.Small, HudTheme.Muted);
            cy += 18f;
            string ctext = cacheTotal > 1e-6 ? ("Cache: " + HudTheme.CargoText(cache, 5) + " (" + HudTheme.Num(cacheTotal) + ")") : "Cache: empty";
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), HudTheme.Fit(ctext, HudTheme.Small, Px(w - 24f)), HudTheme.Small, cacheTotal > 1e-6 ? HudTheme.Amber : HudTheme.Muted);
            cy += 18f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), isKey ? "Recover \u2192 Restore (2-step key node)" : "Recover with an ENG team to unlock the cache", HudTheme.Tiny, HudTheme.Muted);
            cy += 20f;

            float bw = (w - 24f - 8f) / 3f;
            Rect rA = HudTheme.R(x + 12f, cy, bw, 26f);
            Rect rB = HudTheme.R(x + 12f + bw + 4f, cy, bw, 26f);
            Rect rC = HudTheme.R(x + 12f + 2f * (bw + 4f), cy, bw, 26f);
            double tx, ty; SiteCoords(s.Id, out tx, out ty);
            string label; string tip; int mode;
            // RECOVER
            UnitState eng = null;
            if (s.State == "Fresh") eng = NearestIdle(z, "eng", "eng", tx, ty);
            label = "RECOVER"; mode = 0;
            tip = s.State != "Fresh" ? "Site already recovered." : (eng != null ? "Order nearest idle engineer " + UnitName(eng) + " to recover this site." : "No idle engineer team available (ENG).");
            DrawSiteButton(rA, label, eng != null, HudTheme.Green, tip, mode, s.Id, name);
            // RESTORE
            if (isKey && s.State == "Recovered") eng = NearestIdle(z, "eng", "eng", tx, ty);
            else eng = null;
            label = "RESTORE";
            tip = !(isKey && s.State == "Recovered") ? (isKey ? "Recover the key site first." : "Only key sites can be restored.") : (eng != null ? "Order nearest idle engineer " + UnitName(eng) + " to restore this key site (resources required)." : "No idle engineer team available (ENG).");
            DrawSiteButton(rB, label, eng != null, HudTheme.Amber, tip, 1, s.Id, name);
            // HAUL
            UnitState car = cacheTotal > 1e-6 ? NearestIdle(z, "trk", "rig", tx, ty) : null;
            if (car == null && cacheTotal > 1e-6) car = NearestIdle(z, "eng", "eng", tx, ty);
            label = "HAUL";
            tip = cacheTotal <= 1e-6 ? "No cache left on this site." : (car != null ? "Order nearest idle carrier " + UnitName(car) + " to haul this cache." : "No idle TRK / RIG / ENG carrier available.");
            DrawSiteButton(rC, label, car != null, HudTheme.Cyan, tip, 2, s.Id, name);
            cy += 30f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 24f), "Site buttons use the nearest idle unit; you can also select units and right-click the site.", HudTheme.TinyWrap, HudTheme.Muted);
        }

        void DrawSiteButton(Rect rb, string label, bool enabled, Color accent, string tip, int mode, int siteId, string siteName)
        {
            if (HudTheme.Button(rb, label, enabled, accent)) DoSiteQuickAction(mode, siteId, siteName);
            HudTheme.Tip(rb, tip);
        }

        void SiteCoords(int siteId, out double tx, out double ty)
        {
            tx = 48.0; ty = 48.0;
            ZoneState z = Zone();
            if (z == null) return;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (s != null && s.Id == siteId) { tx = s.Tx + 1.0; ty = s.Ty + 1.0; return; }
            }
        }

        void DoSiteQuickAction(int mode, int siteId, string siteName)
        {
            ZoneState z = Zone();
            if (z == null) return;
            double tx, ty; SiteCoords(siteId, out tx, out ty);
            bool ok = false; string who = "";
            if (mode == 0) { UnitState u = NearestIdle(z, "eng", "eng", tx, ty); if (u != null) { ok = sim.IssueRecover(new int[] { u.Id }, siteId); who = UnitName(u); } }
            else if (mode == 1) { UnitState u = NearestIdle(z, "eng", "eng", tx, ty); if (u != null) { ok = sim.IssueRestore(new int[] { u.Id }, siteId); who = UnitName(u); } }
            else
            {
                UnitState u = NearestIdle(z, "trk", "rig", tx, ty);
                if (u == null) u = NearestIdle(z, "eng", "eng", tx, ty);
                if (u != null) { ok = sim.IssueHaul(new int[] { u.Id }, siteId); who = UnitName(u); }
            }
            if (ok) { lastClick = "site_order:" + mode; ShowToast((mode == 0 ? "Recover" : (mode == 1 ? "Restore" : "Haul")) + " order: " + siteName + " (" + who + ").", false); controller.SyncNow(); }
            else ShowToast((mode == 0 ? "Recover" : (mode == 1 ? "Restore" : "Haul")) + " refused: " + siteName + " (engineer, carrier or resources unavailable).", true);
            RefreshSnap();
        }

        static string UnitName(UnitState u) { return u == null ? "unit" : (!string.IsNullOrEmpty(u.Name) ? u.Name : (u.Kind ?? "unit").ToUpperInvariant() + "-" + u.Id); }

        static double StdRisk(string kind) { var sd = T.Poi(kind); return sd != null ? sd.Risk : 0.0; }
        static double KeyRisk(string kind) { var kd = T.KeyPoi(kind); return kd != null ? kd.Risk : 0.0; }

        void DrawRaiderInspect(float x, float y, float w, int raiderId)
        {
            ZoneState z = Zone();
            RaiderState rr = null;
            if (z != null) for (int i = 0; i < z.Raiders.Count; i++) if (z.Raiders[i] != null && z.Raiders[i].Id == raiderId) { rr = z.Raiders[i]; break; }
            var rd = rr != null ? T.Raider(rr.Kind) : null;
            string name = rd != null ? rd.Name : (rr != null ? rr.Kind : "Raider");
            float h = 36f + 5f * 18f + 36f;
            RightCard(x, y, w, h, "INSPECT \u2014 HOSTILE #" + raiderId, HudTheme.Red);
            if (rr == null)
            {
                HudTheme.Label(HudTheme.R(x + 12f, y + 38f, w - 24f, 16f), "Raider no longer on the map.", HudTheme.Small, HudTheme.Muted);
                return;
            }
            float cy = y + 36f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 20f), HudTheme.Fit(name.ToUpperInvariant() + " \u00b7 " + rr.Kind.ToUpperInvariant(), HudTheme.HeaderSm, Px(w - 24f)), HudTheme.HeaderSm, HudTheme.Text);
            cy += 22f;
            float frac = rr.HpMax > 1e-9 ? (float)Math.Max(0.0, Math.Min(1.0, rr.Hp / rr.HpMax)) : 1f;
            HudTheme.Bar(HudTheme.R(x + 12f, cy + 4f, w - 24f - 96f, 7f), frac, HudTheme.Red, HudTheme.A(HudTheme.Border, 0.6f));
            HudTheme.LabelR(HudTheme.R(x + w - 12f - 90f, cy, 90f, 16f), "HP " + HudTheme.Num(rr.Hp) + "/" + HudTheme.Num(rr.HpMax), HudTheme.NumSm, HudTheme.Red);
            cy += 22f;
            double ct = CargoTotal(rr.Cargo);
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), ct > 1e-6 ? ("Loot: " + HudTheme.CargoText(rr.Cargo, 5) + " (" + HudTheme.Num(ct) + ")") : "Loot: none", HudTheme.Small, ct > 1e-6 ? HudTheme.Amber : HudTheme.Muted);
            cy += 18f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), "Goal: " + (rr.Goal ?? "approach") + " \u00b7 DIRECTORATE PROXY", HudTheme.Tiny, HudTheme.Muted);
            cy += 20f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 28f), "Select combat units (SEC / APC / IFV / HEL) and right-click the raider on the map to attack.", HudTheme.TinyWrap, HudTheme.Muted);
            Rect r1 = HudTheme.R(x + 12f, y + h - 36f, 110f, 26f);
            if (HudTheme.Button(r1, "CENTRE", true, HudTheme.Cyan)) { lastClick = "centre"; controller.HandleHudAction("focus_selection", null); }
            HudTheme.Tip(r1, "Centre the camera on the inspected raider (C).");
            Rect r2 = HudTheme.R(x + 128f, y + h - 36f, 100f, 26f);
            if (HudTheme.Button(r2, "CLOSE", true, HudTheme.Muted)) { lastClick = "inspect_close"; controller.ClearSelection(); RefreshSnap(); }
            HudTheme.Tip(r2, "Clear the inspection (Esc).");
        }

        void DrawZoneSummary(float x, float y, float w)
        {
            ZoneSummaryInfo zs = snap.ZoneSummary ?? new ZoneSummaryInfo();
            SecuredCheck[] checks = zs.SecuredChecks != null ? zs.SecuredChecks : new SecuredCheck[0];
            int nChecks = checks.Length;
            int nCaches = zs.Caches != null ? zs.Caches.Length : 0;
            int shownCaches = Math.Min(nCaches, 2);
            float h = 36f + 15f + 16f + 16f + nChecks * 15f + 8f + 14f + 3f * 17f + (nCaches == 0 ? 18f : 18f + shownCaches * 16f) + 8f + 38f + 16f + 28f + 28f + 28f + 10f;
            RightCard(x, y, w, h, "ZONE SUMMARY", HudTheme.Cyan);
            float cy = y + 36f;

            // header: name + state badge
            Color stc = ZoneStateColor(snap.ZoneState);
            Rect badge = HudTheme.R(x + w - 104f, cy, 92f, 18f);
            HudTheme.Panel(badge, HudTheme.A(HudTheme.BgGlass, 0.9f), HudTheme.A(stc, 0.9f), 3);
            HudTheme.LabelC(badge, (snap.ZoneState ?? "").ToUpperInvariant(), HudTheme.LabelCaps10, stc);
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 122f, 18f), HudTheme.Fit((snap.ZoneName ?? "").ToUpperInvariant(), HudTheme.HeaderSm, Px(w - 122f)), HudTheme.HeaderSm, HudTheme.Text);
            HudTheme.Tip(badge, "ZONE STATE \u2014 " + snap.ZoneState + " (" + snap.ZoneMode + " command)\nActive \u2192 Secured when every checklist item holds; lapses to Contested if Control/Stability fall or the HQ is destroyed.");
            cy += 20f;
            string sub = ("MODE " + (snap.ZoneMode ?? "").ToUpperInvariant() + " \u00b7 " + (snap.RegionName ?? "") + " \u00b7 " + (snap.Biome ?? "").ToUpperInvariant() + " \u00b7 POP " + HudTheme.Num(zs.Pop));
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 14f), HudTheme.Fit(sub, HudTheme.Tiny, Px(w - 24f)), HudTheme.Tiny, HudTheme.Muted);
            cy += 15f;

            // secured checklist
            int okCount = 0; for (int i = 0; i < nChecks; i++) if (checks[i].Ok) okCount++;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 15f), "SECURED CHECKLIST", HudTheme.LabelCaps10, HudTheme.Amber);
            HudTheme.LabelR(HudTheme.R(x + w - 80f, cy, 68f, 15f), okCount + "/" + nChecks, HudTheme.LabelCaps10, okCount >= nChecks && nChecks > 0 ? HudTheme.Green : HudTheme.Muted);
            cy += 16f;
            for (int i = 0; i < nChecks; i++)
            {
                SecuredCheck sc = checks[i];
                Rect rc = HudTheme.R(x + 12f, cy, w - 24f, 15f);
                HudTheme.Label(new Rect(rc.x, rc.y, Px(22f), rc.height), sc.Ok ? "[x]" : "[ ]", HudTheme.Small, sc.Ok ? HudTheme.Green : HudTheme.Red);
                HudTheme.Label(new Rect(rc.x + Px(22f), rc.y, rc.width - Px(92f), rc.height), HudTheme.Fit(sc.Label ?? sc.Key ?? "", HudTheme.Small, rc.width - Px(92f)), HudTheme.Small, HudTheme.Text);
                string vt = sc.Need > 1e-9 ? HudTheme.Num(sc.Value) + "/" + HudTheme.Num(sc.Need) : (sc.Ok ? "yes" : "no");
                HudTheme.LabelR(new Rect(rc.xMax - Px(68f), rc.y, Px(68f), rc.height), vt, HudTheme.NumSm, sc.Ok ? HudTheme.Green : HudTheme.Red);
                HudTheme.Tip(rc, (sc.Label ?? sc.Key ?? "Check") + " \u2014 current " + HudTheme.Num(sc.Value) + (sc.Need > 1e-9 ? ", needs " + HudTheme.Num(sc.Need) : "") + (sc.Ok ? " (met)" : " (not met)") + "\nSecured requires the whole checklist: Control \u2265 75, Stability \u2265 55, Threat \u2264 35, HQ built, power stable, key nodes restored.");
                cy += 15f;
            }
            cy += 7f;

            // meters block
            string ctrlLine = "Control* " + HudTheme.Num(zs.ControlStar) + " \u00b7 " + (snap.Control >= zs.ControlStar ? "drift +" : "toward target");
            Rect rCtrl = HudTheme.R(x + 12f, cy, w - 24f, 14f);
            HudTheme.Label(rCtrl, HudTheme.Fit(ctrlLine, HudTheme.Tiny, rCtrl.width), HudTheme.Tiny, HudTheme.Text);
            HudTheme.Tip(rCtrl, "CONTROL STAR \u2014 " + HudTheme.Num(zs.ControlStar) + " (control moves toward Control* at \u2264 12/day)\n" + (zs.ControlBreakdown ?? ""));
            cy += 14f;
            HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 14f), HudTheme.Signed(zs.StabilityDeltaBreakdown != null && zs.StabilityDeltaBreakdown.Length > 0 ? zs.StabilityDeltaBreakdown.Length : 0) == "0" ? "" : "", HudTheme.Tiny, HudTheme.Muted);
            Rect rS = HudTheme.R(x + 12f, cy, w - 24f, 14f);
            HudTheme.Label(rS, HudTheme.Fit("Stability: " + (zs.StabilityDeltaBreakdown ?? "no daily terms"), HudTheme.Tiny, rS.width), HudTheme.Tiny, HudTheme.Muted);
            HudTheme.Tip(rS, "STABILITY DAILY TERMS\n" + (zs.StabilityDeltaBreakdown ?? "none"));
            cy += 14f;
            Rect rT = HudTheme.R(x + 12f, cy, w - 24f, 14f);
            HudTheme.Label(rT, HudTheme.Fit("Threat: " + (zs.ThreatDeltaBreakdown ?? "no daily terms"), HudTheme.Tiny, rT.width), HudTheme.Tiny, HudTheme.Muted);
            HudTheme.Tip(rT, "THREAT DAILY TERMS\n" + (zs.ThreatDeltaBreakdown ?? "none"));
            cy += 14f;
            Color pc = zs.Eff >= 0.999 ? HudTheme.Green : (zs.Eff >= 0.5 ? HudTheme.Amber : HudTheme.Red);
            string pLine = "Power " + HudTheme.Num(zs.Supply) + " / " + HudTheme.Num(zs.Demand) + " PU \u00b7 eff \u00d7" + zs.Eff.ToString("0.00", Inv);
            Rect rP = HudTheme.R(x + 12f, cy, w - 24f, 14f);
            HudTheme.Label(rP, HudTheme.Fit(pLine, HudTheme.Tiny, rP.width), HudTheme.Tiny, pc);
            HudTheme.Tip(rP, "POWER \u2014 supply " + HudTheme.Num(zs.Supply) + " / demand " + HudTheme.Num(zs.Demand) + " \u00b7 efficiency \u00d7" + zs.Eff.ToString("0.00", Inv) + "\nPower deficit scales all production by efficiency.");
            cy += 19f;

            // caches
            if (nCaches == 0)
            {
                HudTheme.Label(HudTheme.R(x + 12f, cy, w - 24f, 16f), "CACHES: none on the ground", HudTheme.Small, HudTheme.Muted);
                cy += 18f;
            }
            else
            {
                HudTheme.Label(HudTheme.R(x + 12f, cy - 3f, w - 24f, 16f), "CACHES (" + nCaches + ")", HudTheme.LabelCaps10, HudTheme.Amber);
                cy += 14f;
                for (int i = 0; i < shownCaches; i++)
                {
                    CacheInfo ci = zs.Caches[i];
                    SiteState fs; bool ik; string kd;
                    string sn = SiteName(Zone(), ci.SiteId, out fs, out ik, out kd);
                    string line = "\u00b7 #" + ci.SiteId + " " + sn + ": " + HudTheme.Num(ci.Total) + " (" + HudTheme.CargoText(ci.Items, 4) + ")";
                    HudTheme.Label(HudTheme.R(x + 14f, cy, w - 26f, 15f), HudTheme.Fit(line, HudTheme.Small, Px(w - 26f)), HudTheme.Small, HudTheme.Amber);
                    cy += 16f;
                }
            }
            cy += 6f;

            // combine readiness
            Rect rComb = HudTheme.R(x + 12f, cy, w - 24f, 34f);
            Block(rComb);
            bool rdy = snap.Combine != null && snap.Combine.RegionReady;
            HudTheme.Panel(rComb, HudTheme.A(HudTheme.BgGlass, 0.9f), HudTheme.A(rdy ? HudTheme.Green : HudTheme.Border, 0.9f), 3);
            hudBoxDirtyHack(cy, x);
            HudTheme.Label(new Rect(rComb.x + Px(8f), rComb.y + Px(2f), rComb.width - Px(16f), Px(15f)),
                "REGION COMBINE READINESS " + (snap.Combine != null ? snap.Combine.RegionReadiness : "0/3") + (rdy ? " \u2014 READY" : ""), HudTheme.LabelCaps10, rdy ? HudTheme.Green : HudTheme.Amber);
            string cwhy = snap.Combine != null && !string.IsNullOrEmpty(snap.Combine.RegionDeniedReason) ? snap.Combine.RegionDeniedReason : "Combine 3 contiguous Secured zones + Hub + Regional Command Net.";
            HudTheme.Label(new Rect(rComb.x + Px(8f), rComb.y + Px(17f), rComb.width - Px(16f), Px(14f)), HudTheme.Fit(cwhy, HudTheme.Tiny, rComb.width - Px(16f)), HudTheme.Tiny, HudTheme.Muted);
            HudTheme.Tip(rComb, "REGION COMBINE READINESS \u2014 " + (snap.Combine != null ? snap.Combine.RegionReadiness : "0/3") + " in " + snap.RegionName +
                               "\nNeeds 3 contiguous Secured zones, a built Regional Hub and the Regional Command Net tech." +
                               (rdy ? "\nREADY \u2014 open REGION (K) to combine." : "\nOpen REGION (K) for the full checklist."));
            cy += 38f;

            // posture
            HudTheme.Label(HudTheme.R(x + 12f, cy + 4f, 64f, 18f), "POSTURE", HudTheme.LabelCaps10, HudTheme.Muted);
            string[] pops = new string[] { "Balanced", "Fortified", "Recovery" };
            string[] popTips = new string[] { "BALANCED \u2014 no trade-off.", "FORTIFIED \u2014 +defence, slower recovery output.", "RECOVERY \u2014 +recovery output, weaker defence." };
            bool direct = snap.ZoneMode == "Direct";
            float pbw = (w - 24f - 60f - 2f * 3f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                Rect rb = HudTheme.R(x + 78f + i * (pbw + 3f), cy, pbw, 24f);
                bool act = string.Equals(zs.Posture ?? "Balanced", pops[i], StringComparison.OrdinalIgnoreCase);
                if (HudTheme.Button(rb, pops[i].ToUpperInvariant(), direct, HudTheme.Cyan, act))
                {
                    bool ok = sim.SetPosture(controller.ZoneId, pops[i]);
                    lastClick = "posture:" + pops[i];
                    ShowToast(ok ? ("Posture: " + pops[i] + ".") : "Posture refused.", !ok);
                    controller.SyncNow(); RefreshSnap();
                }
                HudTheme.Tip(rb, "ZONE POSTURE \u2014 " + popTips[i] + (direct ? "" : "\nOnly a Direct-commanded zone can change posture."));
            }
            cy += 28f;

            // auto-haul + delegate
            Rect rAH = HudTheme.R(x + 12f, cy, 150f, 24f);
            if (HudTheme.Button(rAH, "AUTO-HAUL: " + (zs.AutoHaul ? "ON" : "OFF"), direct, zs.AutoHaul ? HudTheme.Green : HudTheme.Muted, zs.AutoHaul))
            {
                bool ok = sim.ToggleAutoHaul(controller.ZoneId);
                lastClick = "autohaul";
                ShowToast(ok ? ("Auto-Haul " + (zs.AutoHaul ? "off." : "on.")) : "Auto-Haul refused.", !ok);
                controller.SyncNow(); RefreshSnap();
            }
            HudTheme.Tip(rAH, "AUTO-HAUL \u2014 when ON, idle TRK / RIG units automatically haul the nearest site cache to the Depot / HQ / Camp.\nIdle defenders may be pulled to caches; turn it OFF when you need them at the post.");
            Rect rDel = HudTheme.R(x + w - 12f - 150f, cy, 150f, 24f);
            HudTheme.Button(rDel, "DELEGATE (PHASE 3)", false, HudTheme.Muted);
            HudTheme.Hit(rDel, false);
            HudTheme.Tip(rDel, "DELEGATE \u2014 hand this zone to the Zone Autonomy Model (auto-supply, auto-rebuild, posture).\nDelegated zones arrive with the Regional layer (Phase 3).");
        }

        void hudBoxDirtyHack(float cy, float x) { }

        Color ZoneStateColor(string st)
        {
            if (st == "Secured") return HudTheme.Green;
            if (st == "Active") return HudTheme.Cyan;
            if (st == "Contested") return HudTheme.Red;
            if (st == "Expedition" || st == "Operation") return HudTheme.Amber;
            return HudTheme.Muted;
        }

        // ================================================================ BOTTOM: tab strip + context hint
        void DrawTabStrip()
        {
            Rect r = rStrip;
            Block(r);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(r, HudTheme.BgGlass);
                HudTheme.Fill(new Rect(r.x, r.y, r.width, Px(1f)), HudTheme.A(HudTheme.Border, 0.95f));
            }
            for (int i = 0; i < TabKeys.Length; i++)
            {
                Rect rb = HudTheme.R(8f + i * 132f, 840f, 128f, 32f);
                bool active = tab == TabKeys[i];
                Color acc = active ? HudTheme.Amber : HudTheme.Cyan;
                string label = TabLabels[i] + " \u00b7 " + TabKeyChar[i];
                if (HudTheme.Button(rb, label, true, acc, active))
                {
                    ToggleTab(TabKeys[i]);
                }
                HudTheme.Tip(rb, TabTips[i] + "\nClick or press " + TabKeyChar[i] + " to toggle the drawer.");
            }
        }

        void DrawHintLine()
        {
            Rect r = rHint;
            Block(r);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(r, HudTheme.BgGlassDeep);
                HudTheme.Fill(new Rect(r.x, r.y, r.width, Px(1f)), HudTheme.A(HudTheme.Border, 0.7f));
            }
            string hint = (snap.ContextHint ?? "Right-click: order \u00b7 Wheel: zoom \u00b7 Q/E orbit \u00b7 R/F tilt \u00b7 Space pause") +
                          "   \u00b7   B/L/U/T/K/J/V/I/O/H drawers   \u00b7   F1 controls   \u00b7   F2 AI XO   \u00b7   Esc menu";
            HudTheme.Label(HudTheme.R(10f, 878f, RefW - 20f, HintH), HudTheme.Fit(hint, HudTheme.Small, Px(RefW - 20f)), HudTheme.Small, HudTheme.Muted);
        }

        // ================================================================ MINIMAP (200x200, bottom-right)
        void EnsureMinimap()
        {
            if (mapTex != null || view == null || view.World == null) return;
            byte[] terr = view.World.Terrain;
            if (terr == null || terr.Length < 96 * 96) return;
            mapTex = new Texture2D(96, 96, TextureFormat.RGBA32, false);
            mapTex.hideFlags = HideFlags.HideAndDontSave;
            mapTex.filterMode = FilterMode.Point;
            mapTex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[96 * 96];
            Color32 c0 = new Color32(44, 56, 48, 255);    // land
            Color32 c1 = new Color32(60, 92, 66, 255);    // green
            Color32 c2 = new Color32(112, 118, 108, 255); // road
            Color32 c3 = new Color32(132, 134, 122, 255); // urban
            Color32 c4 = new Color32(38, 104, 124, 255);  // water
            for (int y = 0; y < 96; y++)
            {
                for (int x = 0; x < 96; x++)
                {
                    byte t = terr[y * 96 + x];
                    Color32 c = t == 1 ? c1 : (t == 2 ? c2 : (t == 3 ? c3 : (t == 4 ? c4 : c0)));
                    px[(95 - y) * 96 + x] = c;
                }
            }
            mapTex.SetPixels32(px);
            mapTex.Apply(false, false);
        }

        void MapDot(Rect m, double tx, double ty, float vpx, Color c)
        {
            if (!HudTheme.IsRepaint) return;
            float sz = Px(vpx);
            double cx = Math.Max(0.0, Math.Min(96.0, tx)), cy = Math.Max(0.0, Math.Min(96.0, ty));
            float sx = m.x + (float)(cx / 96.0) * m.width;
            float sy = m.y + (float)(cy / 96.0) * m.height;
            HudTheme.Fill(new Rect(sx - sz * 0.5f, sy - sz * 0.5f, sz, sz), c);
        }

        Vector2 MapPoint(Rect m, double tx, double ty, double groundY)
        {
            double cx = Math.Max(0.0, Math.Min(96.0, tx)), cy = Math.Max(0.0, Math.Min(96.0, ty));
            return new Vector2(m.x + (float)(cx / 96.0) * m.width, m.y + (float)(cy / 96.0) * m.height);
        }

        void DrawMinimap()
        {
            Rect r = rMinimap;
            Block(r);
            HudTheme.Panel(r, HudTheme.BgRaised, HudTheme.A(HudTheme.Border, 0.95f), 4);
            Rect m = new Rect(r.x + Px(4f), r.y + Px(4f), r.width - Px(8f), r.height - Px(8f));
            EnsureMinimap();
            if (HudTheme.IsRepaint)
            {
                if (mapTex != null)
                {
                    Color old = GUI.color;
                    GUI.color = new Color(0.92f, 0.97f, 0.95f, 1f);
                    GUI.DrawTexture(m, mapTex, ScaleMode.StretchToFill, false);
                    GUI.color = old;
                }
                else HudTheme.Fill(m, HexColor(28, 38, 34));
                HudTheme.Frame(m, HudTheme.A(HudTheme.Border, 0.8f), 1f);
            }
            ZoneState z = Zone();
            if (HudTheme.IsRepaint && z != null)
            {
                EnsureMinimap();
                // sites + caches
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    if (s == null) continue;
                    Color sc = s.Key ? (s.State == "Restored" ? HudTheme.Green : (s.State == "Recovered" ? HudTheme.Cyan : HudTheme.Sand)) : (s.State == "Fresh" ? HudTheme.Sand : HudTheme.Cyan);
                    MapDot(m, s.Tx + 1.0, s.Ty + 1.0, 3.4f, sc);
                    if (CargoTotal(s.Cache) > 1e-6) MapDot(m, s.Tx + 3.2, s.Ty + 3.2, 2.6f, HudTheme.Amber);
                }
                // buildings
                for (int i = 0; i < z.Buildings.Count; i++)
                {
                    BuildingState b = z.Buildings[i];
                    if (b == null) continue;
                    Color bc = b.Destroyed ? HudTheme.A(HudTheme.CrimsonDark, 0.95f) : (!b.Built ? HudTheme.Amber : (b.Type == "hq" ? HudTheme.Amber : (b.Type == "camp" ? HudTheme.Sand : HexColor(201, 211, 194))));
                    MapDot(m, b.Tx + 1.0, b.Ty + 1.0, b.Type == "hq" ? 5.0f : (b.Built ? 3.6f : 2.4f), bc);
                }
                // units
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u == null || u.Hp <= 0) continue;
                    if (controller.SelectedUnitIds.Contains(u.Id)) { MapDot(m, u.X, u.Y, 6.2f, HudTheme.Amber); MapDot(m, u.X, u.Y, 3.6f, HudTheme.Cyan); }
                    else MapDot(m, u.X, u.Y, 3.6f, HudTheme.Cyan);
                }
                // raiders
                for (int i = 0; i < z.Raiders.Count; i++)
                {
                    RaiderState ra = z.Raiders[i];
                    if (ra == null || ra.Hp <= 0) continue;
                    if (CargoTotal(ra.Cargo) > 1e-6) MapDot(m, ra.X, ra.Y, 6.2f, HudTheme.Amber);
                    MapDot(m, ra.X, ra.Y, 4.0f, HudTheme.Red);
                }
            }
            // camera viewport outline
            if (rig != null && HudTheme.IsRepaint)
            {
                float sw = Screen.width, sh = Screen.height;
                double[] cxs = new double[4], cys = new double[4];
                bool okAll = true;
                Vector3[] corners = new Vector3[] { new Vector3(0f, 0f, 0f), new Vector3(sw, 0f, 0f), new Vector3(sw, sh, 0f), new Vector3(0f, sh, 0f) };
                for (int i = 0; i < 4 && okAll; i++)
                {
                    double tx, ty;
                    if (!rig.ScreenToTile(corners[i], 0.35f, out tx, out ty)) okAll = false;
                    else { cxs[i] = tx; cys[i] = ty; }
                }
                if (okAll)
                {
                    Vector2[] pts = new Vector2[4];
                    for (int i = 0; i < 4; i++) pts[i] = MapPoint(m, cxs[i], cys[i], 0.35);
                    for (int i = 0; i < 4; i++) HudTheme.Line(pts[i], pts[(i + 1) % 4], HudTheme.A(HudTheme.Sand, 0.95f), 1.4f);
                }
            }
            // click / drag -> move camera focus
            Event e = Event.current;
            if (e != null && rig != null && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && m.Contains(e.mousePosition))
            {
                float fx = Mathf.Clamp01((e.mousePosition.x - m.x) / m.width);
                float fy = Mathf.Clamp01((e.mousePosition.y - m.y) / m.height);
                rig.SetFocusTile(fx * 96.0, fy * 96.0, false);
                if (e.type == EventType.MouseDown) { lastClick = "minimap"; e.Use(); }
            }
            HudTheme.Tip(r, "MINIMAP \u2014 96\u00d796 zone. Click or drag to move the camera." +
                            "\ncyan: own units \u00b7 red: raiders (amber ring = carrying loot) \u00b7 amber: caches & HQ \u00b7 sand/blue: sites \u00b7 pale outline: camera view.");
        }

        static Color HexColor(int r, int g, int b) { return new Color(r / 255f, g / 255f, b / 255f, 1f); }

        // ================================================================ CAMERA CLUSTER (bottom-left)
        void DrawCameraCluster()
        {
            Rect r = rCam;
            Block(r);
            HudTheme.Panel(r, HudTheme.BgRaised, HudTheme.A(HudTheme.Border, 0.95f), 4);
            string cap = "CAMERA";
            if (camState != null)
                cap = "CAMERA \u00b7 " + (camState.Orthographic ? "ORTHO" : "PERSP") + " \u00b7 d=" + HudTheme.Num(camState.ZoomD) + " \u00b7 " + CameraMath.LocalBandName(camState.OrthoSize) + " \u00b7 PITCH " + camState.PitchDeg.ToString("0", Inv) + "\u00b0 \u00b7 YAW " + camState.YawDeg.ToString("0", Inv) + "\u00b0";
            HudTheme.Label(new Rect(r.x + Px(8f), r.y + Px(3f), r.width - Px(16f), Px(14f)), HudTheme.Fit(cap, HudTheme.Tiny, r.width - Px(16f)), HudTheme.Tiny, HudTheme.Muted);

            float bh = 26f, by = r.y + r.height - Px(3f) - Px(bh);
            float x = r.x + Px(8f);
            // zoom out / in
            DrawCamBtn(new Rect(x, by, Px(22f), Px(bh)), "-", "Zoom out (wheel / [). zoom_d \u00d7 1.136 per notch.", delegate { if (rig != null) rig.ZoomByFactor(CameraMath.ZoomOutFactor); }); x += Px(26f);
            DrawCamBtn(new Rect(x, by, Px(22f), Px(bh)), "+", "Zoom in (wheel / ]). zoom_d \u00d7 0.88 per notch.", delegate { if (rig != null) rig.ZoomByFactor(CameraMath.ZoomInFactor); }); x += Px(26f);
            DrawCamBtn(new Rect(x, by, Px(24f), Px(bh)), "Q", "Orbit yaw left (Q).", delegate { if (rig != null) rig.OrbitBy(-8f, 0f); }); x += Px(28f);
            DrawCamBtn(new Rect(x, by, Px(24f), Px(bh)), "E", "Orbit yaw right (E).", delegate { if (rig != null) rig.OrbitBy(8f, 0f); }); x += Px(28f);
            DrawCamBtn(new Rect(x, by, Px(24f), Px(bh)), "R", "Tilt pitch down (R). Clamped 30\u201375\u00b0.", delegate { if (rig != null) rig.OrbitBy(0f, -6f); }); x += Px(28f);
            DrawCamBtn(new Rect(x, by, Px(24f), Px(bh)), "F", "Tilt pitch up (F). Clamped 30\u201375\u00b0.", delegate { if (rig != null) rig.OrbitBy(0f, 6f); }); x += Px(28f);
            DrawCamBtn(new Rect(x, by, Px(50f), Px(bh)), "HOME", "Reset view: focus = zone core, yaw 0, pitch 52\u00b0, zoom_d = tier fit (Home).", delegate { if (rig != null) rig.ResetView(false); }); x += Px(54f);
            DrawCamBtn(new Rect(x, by, Px(24f), Px(bh)), "C", "Centre on selection (C).", delegate { if (rig != null) rig.CentreOnSelection(false); });
            HudTheme.Tip(r, "CAMERA CLUSTER \u2014 Q/E orbit \u00b7 R/F tilt \u00b7 Home reset \u00b7 C centre \u00b7 P ortho/persp \u00b7 wheel zoom \u00b7 WASD pan \u00b7 right-drag orbit.");
        }

        void DrawCamBtn(Rect rb, string label, string tip, Action act)
        {
            if (HudTheme.Button(rb, label, true, HudTheme.Cyan)) { lastClick = "cam:" + label; act(); }
            HudTheme.Tip(rb, tip);
        }

        // ================================================================ LOCK HINT / GHOST BANNER / TOAST
        void DrawLockHint()
        {
            string req = camState != null ? camState.LockHint : "";
            if (string.IsNullOrEmpty(req)) return;
            string line = CameraMath.HudLockLine(req);
            float tw = HudTheme.TextW(line, HudTheme.Small) / Mathf.Max(0.01f, layoutScale);
            float w = Mathf.Clamp(tw + 104f, 320f, 760f);
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 4.5f);
            Rect r = HudTheme.R((RefW - w) * 0.5f, 428f, w, 32f);
            Block(r);
            HudTheme.Panel(r, HudTheme.Hex("#141A12", 0.97f), HudTheme.A(HudTheme.Amber, 0.55f + 0.45f * pulse), 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(r.x + Px(4f), r.y + Px(4f), Px(3f), r.height - Px(8f)), HudTheme.A(HudTheme.Amber, pulse));
            HudTheme.Label(new Rect(r.x + Px(14f), r.y + Px(2f), r.width - Px(98f), r.height - Px(4f)), HudTheme.Fit(line, HudTheme.Small, r.width - Px(98f)), HudTheme.Small, HudTheme.Text);
            string target = req.IndexOf("REGIONAL", StringComparison.OrdinalIgnoreCase) >= 0 ? "region"
                : (req.IndexOf("NATIONAL", StringComparison.OrdinalIgnoreCase) >= 0 ? "nation" : "globe");
            Rect rb = new Rect(r.xMax - Px(78f), r.y + Px(4f), Px(70f), r.height - Px(8f));
            if (HudTheme.Button(rb, "OPEN " + TabKeyChar[Array.IndexOf(TabKeys, target)], true, HudTheme.Amber))
            {
                lastClick = "lockhint:" + target;
                tab = target;
            }
            HudTheme.Tip(rb, "Open the " + TabLabels[Array.IndexOf(TabKeys, target)] + " drawer for the unlock checklist.");
            HudTheme.Tip(r, "ZOOM LOCKED \u2014 " + req + "\nThe camera never bounces: zoom_d stops at the lock clamp (" + (camState != null ? CameraMath.LockClamp(camState.LockedTier).ToString("0", Inv) : "205") + ") until the requirement is met.");
        }

        void DrawGhostBanner()
        {
            if (controller == null || !controller.InBuildMode) return;
            string btype = controller.BuildType ?? "";
            var bd = T.Building(btype);
            string bname = bd != null ? bd.Name : btype;
            bool bad = !string.IsNullOrEmpty(controller.GhostReason);
            bool hover = controller.HasHoverTile;
            string status = bad ? controller.GhostReason : (hover ? "Left-click to place \u00b7 Shift keeps placing" : "Move cursor over the map");
            string tile = hover ? (" \u00b7 tile " + (int)controller.HoverTile.x + "," + (int)controller.HoverTile.y) : "";
            string line = "PLACING " + bname.ToUpperInvariant() + "  \u00b7  " + status + tile + "  \u00b7  RMB / Esc cancel";
            float tw = HudTheme.TextW(line, HudTheme.Small) / Mathf.Max(0.01f, layoutScale);
            float w = Mathf.Clamp(tw + 104f, 360f, 900f);
            Rect r = HudTheme.R((RefW - w) * 0.5f, 56f, w, 32f);
            Block(r);
            Color bc = bad ? HudTheme.Red : HudTheme.Green;
            HudTheme.Panel(r, HudTheme.Hex("#141A12", 0.97f), HudTheme.A(bc, 0.9f), 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(r.x + Px(4f), r.y + Px(4f), Px(3f), r.height - Px(8f)), bc);
            HudTheme.Label(new Rect(r.x + Px(14f), r.y + Px(2f), r.width - Px(100f), r.height - Px(4f)), HudTheme.Fit(line, HudTheme.Small, r.width - Px(100f)), HudTheme.Small, bad ? HudTheme.Red : HudTheme.Text);
            Rect rb = new Rect(r.xMax - Px(80f), r.y + Px(4f), Px(72f), r.height - Px(8f));
            if (HudTheme.Button(rb, "CANCEL", true, HudTheme.Red))
            {
                lastClick = "build_cancel";
                controller.HandleHudAction("build_cancel", null);
                RefreshSnap();
            }
            HudTheme.Tip(rb, "Cancel placement (RMB / Esc).");
            HudTheme.Tip(r, "BUILD MODE \u2014 " + bname + "\nThe green/red 2\u00d72 footprint ghost follows the cursor. Green = legal; red = blocked (reason shown).\nShift+click keeps placement mode; RMB or Esc cancels.");
        }

        void DrawToast()
        {
            if (string.IsNullOrEmpty(toast) || Time.unscaledTime > toastUntil) return;
            float tw = HudTheme.TextW(toast, HudTheme.Body) / Mathf.Max(0.01f, layoutScale);
            float w = Mathf.Clamp(tw + 44f, 220f, 620f);
            float ty = 56f + (controller != null && controller.InBuildMode ? 38f : 0f);
            float a = Mathf.Clamp01((toastUntil - Time.unscaledTime) / 0.4f);
            Rect r = HudTheme.R((RefW - w) * 0.5f, ty, w, 28f);
            Block(r);
            Color bc = toastBad ? HudTheme.Red : HudTheme.Green;
            HudTheme.Panel(r, HudTheme.Hex("#141A12", 0.97f * a), HudTheme.A(bc, 0.9f * a), 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(r.x + Px(4f), r.y + Px(4f), Px(3f), r.height - Px(8f)), HudTheme.A(bc, a));
            HudTheme.LabelC(new Rect(r.x + Px(10f), r.y, r.width - Px(20f), r.height), HudTheme.Fit(toast, HudTheme.Body, r.width - Px(20f)), HudTheme.Body, HudTheme.A(HudTheme.Text, a));
            HudTheme.Tip(r, toast);
        }

        void DrawWmdModal()
        {
            float gw = 700f, gh = 330f, gx = (RefW - gw) * 0.5f, gy = (RefH - gh) * 0.5f - 10f;
            Rect gp = HudTheme.R(gx, gy, gw, gh);
            Block(gp);
            HudTheme.Tip(gp, "");
            HudTheme.Panel(gp, HudTheme.Hex("#141A12", 0.98f), HudTheme.Red, 4);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(new Rect(gp.x + Px(6f), gp.y + Px(2f), gp.width - Px(12f), Px(3f)), HudTheme.Red);
                HudTheme.Fill(new Rect(gp.x + Px(24f), gp.y + Px(74f), gp.width - Px(48f), Px(1f)), HudTheme.A(HudTheme.Border, 0.9f));
            }
            float ix = gx + 24f, iw = gw - 48f;
            GlobeState g = sim.State.Globe;
            int det = sim.Deterrence();
            string denyCf = sim.UltimatumCounterforceDeniedReason();
            HudTheme.Label(HudTheme.R(ix, gy + 14f, iw, 16f), "STRATEGIC ULTIMATUM  \u00b7  " + (snap.ClockText ?? "") + "  \u00b7  ROGUE TIER T" + snap.RogueTier, HudTheme.LabelCaps10, HudTheme.Muted);
            HudTheme.Label(HudTheme.R(ix, gy + 34f, iw, 34f), "DIRECTORATE STRATEGIC ULTIMATUM", HudTheme.ModalTitle, HudTheme.Amber);
            HudTheme.Label(HudTheme.R(ix, gy + 86f, iw, 48f),
                "The Vorland Directorate demands the Recovery stand down and threatens strategic strikes. Escalation " + HudTheme.Num(g.Escalation) + " / 100 \u00b7 Deterrence " + det + " \u00b7 Rogue Capacity " + HudTheme.Num(g.RogueCapacity) + ". The simulation is frozen until you choose.",
                HudTheme.BodyLgWrap, HudTheme.Text);
            HudTheme.Label(HudTheme.R(ix, gy + 140f, iw, 16f),
                "DEFY \u2014 Deterrence >= 1: bluff exposed (Escalation \u221225, Capacity \u22128). Otherwise: strategic strike on the capital (control \u221220, stability \u221220, 25 % stock, one building destroyed; Escalation \u221210).",
                HudTheme.Tiny, det >= 1 ? HudTheme.Green : HudTheme.Amber);
            HudTheme.Label(HudTheme.R(ix, gy + 162f, iw, 16f),
                "CEASEFIRE \u2014 Escalation \u221220, 20 % capital stock ceded, Rogue Capacity +5, 360 s pause on global attacks.",
                HudTheme.Tiny, HudTheme.Amber);
            HudTheme.Label(HudTheme.R(ix, gy + 184f, iw, 16f),
                "COUNTERFORCE STRIKE \u2014 needs Strategic Deterrent Posture + fuel 30 / ammo 50: Escalation = 40, Rogue Capacity \u221215." + (denyCf.Length > 0 ? ("  [" + denyCf + "]") : ""),
                HudTheme.Tiny, denyCf.Length == 0 ? HudTheme.Green : HudTheme.Red);
            float bw = (iw - 24f) / 3f;
            Rect b0 = HudTheme.R(ix, gy + gh - 68f, bw, 38f);
            Rect b1 = HudTheme.R(ix + bw + 12f, gy + gh - 68f, bw, 38f);
            Rect b2 = HudTheme.R(ix + 2f * (bw + 12f), gy + gh - 68f, bw, 38f);
            if (HudTheme.Button(b0, "DEFY", true, HudTheme.Red))
            {
                bool ok = controller.HandleHudAction("ultimatum", 0);
                ShowToast(string.IsNullOrEmpty(controller.LastActionText) ? (ok ? "Ultimatum defied." : "Refused.") : controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Tip(b0, det >= 1 ? "Defy with deterrence: the ultimatum is a bluff (Escalation -25, Capacity -8, no strike)." : "Defy without deterrence: the Directorate strikes the capital (control/stability -20, 25 % stock lost, one non-HQ building destroyed, Escalation -10).");
            if (HudTheme.Button(b1, "CEASEFIRE", true, HudTheme.Amber))
            {
                bool ok = controller.HandleHudAction("ultimatum", 1);
                ShowToast(string.IsNullOrEmpty(controller.LastActionText) ? (ok ? "Ceasefire accepted." : "Refused.") : controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Tip(b1, "Ceasefire: the Directorate consolidates (Capacity +5), Escalation -20, 20 % of capital stock ceded, 360 s pause.");
            if (HudTheme.Button(b2, "COUNTERFORCE STRIKE", denyCf.Length == 0, denyCf.Length == 0 ? HudTheme.Green : HudTheme.Muted))
            {
                bool ok = controller.HandleHudAction("ultimatum", 2);
                ShowToast(string.IsNullOrEmpty(controller.LastActionText) ? (ok ? "Counterforce Strike launched." : "Refused.") : controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Hit(b2, denyCf.Length == 0);
            HudTheme.Tip(b2, denyCf.Length == 0 ? "Counterforce Strike: Escalation = 40, Rogue Capacity -15, costs fuel 30 / ammo 50 from the largest national stockpile." : ("Refused: " + denyCf));
        }

        // ================================================================ DRAWERS (760x360 above the tab strip)
        void DrawDrawer()
        {
            Rect r = rDrawer;
            Block(r);
            HudTheme.Panel(r, HudTheme.A(HudTheme.BgRaised, 0.98f), HudTheme.A(HudTheme.Border, 1f), 4);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(new Rect(r.x + Px(6f), r.y + Px(2f), r.width - Px(12f), Px(2f)), HudTheme.A(HudTheme.Amber, 0.85f));
                HudTheme.Fill(new Rect(r.x + Px(12f), r.y + Px(40f), r.width - Px(24f), Px(1f)), HudTheme.A(HudTheme.Border, 0.9f));
            }
            int ti = Array.IndexOf(TabKeys, tab);
            if (ti < 0) return;
            string title = TabLabels[ti] + "  \u00b7  " + TabKeyChar[ti];
            string sub = "";
            switch (tab)
            {
                case "build": sub = (snap.BuildCards != null ? snap.BuildCards.Count : 0) + " structures \u00b7 click a card, then left-click a free 2\u00d72 tile"; break;
                case "logi": sub = "Zone stock \u00b7 auto-haul \u00b7 workshop recipes"; break;
                case "units": sub = (snap.UnitCards != null ? snap.UnitCards.Count : 0) + " unit kinds \u00b7 click TRAIN to queue at the right building"; break;
                case "tech": sub = "Global research queue \u00b7 Tier 1 + Regional Command Net"; break;
                case "region": sub = snap.RegionName + " \u00b7 combine readiness " + (snap.Combine != null ? snap.Combine.RegionReadiness : "0/3"); break;
                case "nation": sub = snap.CountryName + " \u00b7 national command & cyber defence"; break;
                case "globe": sub = snap.ContinentName + " \u00b7 continental & global command"; break;
                case "intel": sub = "Region " + snap.RegionName + " \u00b7 intel & alert stack"; break;
                case "objectives": sub = "Onboarding chain + combine readiness"; break;
                case "log": sub = (sim.State.Log != null ? sim.State.Log.Count : 0) + " entries \u00b7 newest last"; break;
            }
            HudTheme.Label(HudTheme.R(286f + 14f, 466f + 9f, 560f, 24f), title, HudTheme.Header, HudTheme.Amber);
            float titleW = HudTheme.TextW(title, HudTheme.Header) / Mathf.Max(0.01f, layoutScale);
            HudTheme.Label(HudTheme.R(286f + 14f + titleW + 12f, 466f + 11f, 760f - 70f - titleW - 26f, 22f), HudTheme.Fit(sub, HudTheme.Small, Px(760f - 70f - titleW - 26f)), HudTheme.Small, HudTheme.Muted);
            Rect rClose = HudTheme.R(286f + 760f - 40f, 466f + 10f, 28f, 22f);
            if (HudTheme.Button(rClose, "X", true, HudTheme.Red)) { lastClick = "drawer_close"; tab = ""; }
            HudTheme.Tip(rClose, "Close drawer (Esc).");
            HudTheme.Tip(new Rect(r.x, r.y, r.width, Px(40f)), "");
            if (tab == "") return;

            Rect c = new Rect(r.x + Px(12f), r.y + Px(46f), r.width - Px(24f), r.height - Px(56f));
            switch (tab)
            {
                case "build": DrawBuildDrawer(c); break;
                case "logi": DrawLogiDrawer(c); break;
                case "units": DrawUnitsDrawer(c); break;
                case "tech": DrawTechDrawer(c); break;
                case "region": DrawRegionDrawer(c); break;
                case "nation": DrawNationDrawer(c); break;
                case "globe": DrawGlobeDrawer(c); break;
                case "intel": DrawIntelDrawer(c); break;
                case "objectives": DrawObjectivesDrawer(c); break;
                case "log": DrawLogDrawer(c); break;
            }
            HudTheme.Tip(r, "");
            HudTheme.Tip(new Rect(r.x, r.y, r.width, Px(40f)), "");
        }

        void DrawBuildDrawer(Rect c)
        {
            List<BuildCardInfo> cards = snap.BuildCards;
            if (cards == null || cards.Count == 0) { HudTheme.Label(c, "No build cards available.", HudTheme.Body, HudTheme.Muted); return; }
            float g = Px(6f);
            float cw = (c.width - 4f * g) / 5f;
            float ch = (c.height - 2f * g) / 3f;
            for (int i = 0; i < cards.Count && i < 15; i++)
            {
                BuildCardInfo bc = cards[i];
                int col = i % 5, row = i / 5;
                Rect cell = new Rect(c.x + col * (cw + g), c.y + row * (ch + g), cw, ch);
                bool enabled = string.IsNullOrEmpty(bc.DisabledReason);
                bool hov = HudTheme.Hover(cell) && GUI.enabled;
                Color fill = enabled ? (hov ? HudTheme.Mix(HudTheme.BgRaised, HudTheme.Cyan, 0.12f) : HudTheme.BgGlass) : HudTheme.A(HudTheme.BgGlass, 0.65f);
                Color bd = enabled ? (hov ? HudTheme.Cyan : HudTheme.A(HudTheme.Amber, 0.5f)) : HudTheme.A(HudTheme.BorderSoft, 0.85f);
                HudTheme.Panel(cell, fill, bd, 3);
                float ix = cell.x + Px(7f), iw = cell.width - Px(14f);
                string nm = (bc.Name ?? bc.Key ?? "?").ToUpperInvariant();
                GUIStyle nmSt = HudTheme.TextW(nm, HudTheme.LabelCaps10) > iw - Px(30f) ? HudTheme.Tiny : HudTheme.LabelCaps10;
                HudTheme.Label(new Rect(ix, cell.y + Px(5f), iw - Px(30f), Px(16f)), HudTheme.Fit(nm, nmSt, iw - Px(30f)), nmSt, enabled ? HudTheme.Text : HudTheme.Muted);
                if (bc.BuiltCount > 0) HudTheme.LabelR(new Rect(cell.xMax - Px(34f), cell.y + Px(5f), Px(28f), Px(16f)), "\u00d7" + bc.BuiltCount, HudTheme.NumSm, HudTheme.Cyan);
                HudTheme.Label(new Rect(ix, cell.y + Px(24f), iw, Px(15f)), HudTheme.Fit(HudTheme.CostText(bc.Cost), HudTheme.NumSm, iw), HudTheme.NumSm, bc.Affordable ? HudTheme.Green : HudTheme.Red);
                string pwr = bc.PowerSupply > 0 ? ("+" + HudTheme.Num(bc.PowerSupply) + " PU") : (bc.PowerDraw > 0 ? ("-" + HudTheme.Num(bc.PowerDraw) + " PU") : "");
                string stats = HudTheme.Num(bc.BuildSecs) + "s \u00b7 HP " + HudTheme.Num(bc.Hp) + (pwr.Length > 0 ? " \u00b7 " + pwr : "");
                HudTheme.Label(new Rect(ix, cell.y + Px(42f), iw, Px(13f)), HudTheme.Fit(stats, HudTheme.Tiny, iw), HudTheme.Tiny, HudTheme.Muted);
                string caps = !string.IsNullOrEmpty(bc.CapsText) ? bc.CapsText : (bc.BuiltCount > 0 ? ("Built: " + bc.BuiltCount) : "");
                HudTheme.Label(new Rect(ix, cell.y + Px(56f), iw, Px(13f)), HudTheme.Fit(caps, HudTheme.Tiny, iw), HudTheme.Tiny, HudTheme.A(HudTheme.Muted, 0.85f));
                string status = enabled ? (bc.Affordable ? "PLACE \u25b8" : "PLACE (stock short)") : bc.DisabledReason;
                Color sc = enabled ? (bc.Affordable ? HudTheme.Green : HudTheme.Amber) : HudTheme.Red;
                HudTheme.Label(new Rect(ix, cell.yMax - Px(20f), iw, Px(15f)), HudTheme.Fit(status, HudTheme.Tiny, iw), HudTheme.Tiny, sc);

                string tip = nm + " \u2014 " + (enabled ? (bc.Affordable ? "ready to place." : "placeable, but stock is short.") : bc.DisabledReason) +
                             "\nCost: " + HudTheme.CostLong(bc.Cost) + " \u00b7 build " + HudTheme.Num(bc.BuildSecs) + " s \u00b7 HP " + HudTheme.Num(bc.Hp) +
                             (pwr.Length > 0 ? " \u00b7 " + pwr : "") + (caps.Length > 0 ? "\nCaps: " + bc.CapsText : "") + "\nAll 2\u00d72 footprints; click to enter placement mode.";
                HudTheme.Tip(cell, tip);
                if (HudTheme.Hit(cell, enabled))
                {
                    lastClick = "build:" + bc.Key;
                    bool ok = controller.HandleHudAction("build_begin", bc.Key);
                    if (ok) tab = "";
                    else ShowToast(controller.LastActionText, true);
                    RefreshSnap();
                }
            }
        }

        void DrawLogiDrawer(Rect c)
        {
            // ---- left: stock table
            float lx = c.x, lw = Px(356f);
            HudTheme.Label(new Rect(lx, c.y, lw, Px(16f)), "ZONE STOCK", HudTheme.LabelCaps10, HudTheme.Amber);
            HudTheme.LabelR(new Rect(lx, c.y, lw, Px(16f)), "stock / cap \u00b7 net/day", HudTheme.Tiny, HudTheme.Muted);
            float ry0 = c.y + Px(20f), rowH = Px(24f);
            for (int k = 0; k < 8; k++)
            {
                double stock = snap.Stock != null && k < snap.Stock.Length ? snap.Stock[k] : 0.0;
                double cap = snap.Cap != null && k < snap.Cap.Length ? snap.Cap[k] : 0.0;
                double net = snap.NetPerDay != null && k < snap.NetPerDay.Length ? snap.NetPerDay[k] : 0.0;
                float y = ry0 + k * rowH;
                Color acc = HudTheme.ResColors[k];
                Rect row = new Rect(lx, y, lw, rowH);
                if (HudTheme.IsRepaint && (k % 2 == 0)) HudTheme.Fill(row, HudTheme.A(HudTheme.BgGlass, 0.55f));
                HudTheme.Label(new Rect(lx + Px(4f), y, Px(62f), rowH), HudTheme.ResShort[k], HudTheme.LabelCaps10, acc);
                bool low = stock <= 0.05 * Math.Max(cap, 1.0);
                HudTheme.LabelR(new Rect(lx + Px(168f), y, Px(96f), rowH), HudTheme.Num(stock) + " / " + HudTheme.Num(cap), HudTheme.NumSm, low ? HudTheme.Red : (stock >= cap - 0.05 && cap > 0 ? HudTheme.Amber : HudTheme.Text));
                Color ncRow = net > 0.05 ? HudTheme.Green : (net < -0.05 ? HudTheme.Red : HudTheme.Muted);
                HudTheme.LabelR(new Rect(lx + Px(266f), y, Px(86f), rowH), HudTheme.Signed(net) + "/d", HudTheme.Small, ncRow);
                Rect bar = new Rect(lx + Px(70f), y + rowH * 0.5f - Px(3f), Px(92f), Px(6f));
                HudTheme.Bar(bar, cap > 1e-9 ? (float)(stock / cap) : 0f, low ? HudTheme.Red : acc, HudTheme.A(HudTheme.Border, 0.6f));
                HudTheme.Tip(row, HudTheme.ResNames[k] + " (" + HudTheme.ResShort[k] + ") \u2014 " + HudTheme.Num(stock) + " / " + HudTheme.Num(cap) + ", net " + HudTheme.Signed(net) + "/day.\nStock at cap overflows and is lost.");
            }
            float by = ry0 + 8f * rowH + Px(8f);
            ZoneSummaryInfo zs = snap.ZoneSummary ?? new ZoneSummaryInfo();
            bool direct = snap.ZoneMode == "Direct";
            Rect rAH = new Rect(lx, by, Px(170f), Px(26f));
            if (HudTheme.Button(rAH, "AUTO-HAUL: " + (zs.AutoHaul ? "ON" : "OFF"), direct, zs.AutoHaul ? HudTheme.Green : HudTheme.Muted, zs.AutoHaul))
            {
                bool ok = sim.ToggleAutoHaul(controller.ZoneId);
                lastClick = "autohaul";
                ShowToast(ok ? ("Auto-Haul " + (zs.AutoHaul ? "off." : "on.")) : "Auto-Haul refused.", !ok);
                controller.SyncNow(); RefreshSnap();
            }
            HudTheme.Tip(rAH, "AUTO-HAUL \u2014 idle TRK / RIG units automatically haul the nearest site cache to the Depot / HQ / Camp.\nTurn OFF if you need idle defenders to hold position instead of walking to caches.");
            int nc = zs.Caches != null ? zs.Caches.Length : 0;
            HudTheme.Label(new Rect(lx + Px(180f), by, Px(176f), Px(26f)), nc == 0 ? "Caches on ground: none" : ("Caches on ground: " + nc + " (open ZONE SUMMARY to inspect)"), HudTheme.Tiny, nc > 0 ? HudTheme.Amber : HudTheme.Muted);

            // ---- right: recipes
            float rx = c.x + Px(372f), rw = c.width - Px(372f);
            HudTheme.Label(new Rect(rx, c.y, rw, Px(16f)), "WORKSHOP RECIPES", HudTheme.LabelCaps10, HudTheme.Amber);
            HudTheme.LabelR(new Rect(rx, c.y, rw, Px(16f)), "needs built Workshop + idle ENG", HudTheme.Tiny, HudTheme.Muted);
            List<RecipeCardInfo> recipes = snap.RecipeCards ?? new List<RecipeCardInfo>();
            if (recipes.Count == 0) { HudTheme.Label(new Rect(rx, c.y + Px(24f), rw, Px(16f)), "No workshop recipes available.", HudTheme.Small, HudTheme.Muted); return; }
            ZoneState z = Zone();
            float rrh = Px(66f);
            for (int i = 0; i < recipes.Count && i < 4; i++)
            {
                RecipeCardInfo rc = recipes[i];
                float y = c.y + Px(22f) + i * (rrh + Px(4f));
                Rect row = new Rect(rx, y, rw, rrh);
                Block(row);
                bool can = string.IsNullOrEmpty(rc.DisabledReason);
                bool hov = HudTheme.Hover(row) && GUI.enabled;
                HudTheme.Panel(row, can ? (hov ? HudTheme.Mix(HudTheme.BgGlass, HudTheme.Cyan, 0.10f) : HudTheme.BgGlass) : HudTheme.A(HudTheme.BgGlass, 0.65f), can ? HudTheme.A(HudTheme.Olive, 0.85f) : HudTheme.A(HudTheme.BorderSoft, 0.85f), 3);
                float ix = row.x + Px(8f), iw = row.width - Px(92f);
                HudTheme.Label(new Rect(ix, row.y + Px(4f), iw, Px(16f)), HudTheme.Fit((rc.Name ?? rc.Key ?? "Recipe").ToUpperInvariant(), HudTheme.LabelCaps10, iw), HudTheme.LabelCaps10, can ? HudTheme.Text : HudTheme.Muted);
                string io = HudTheme.CostText(rc.Inputs) + "  \u2192  " + HudTheme.CostText(rc.Outputs);
                HudTheme.Label(new Rect(ix, row.y + Px(21f), iw, Px(14f)), HudTheme.Fit(io, HudTheme.NumSm, iw), HudTheme.NumSm, can ? HudTheme.Green : HudTheme.Muted);
                string sub = HudTheme.Num(rc.WorkSecs) + " s work \u00b7 " + (can ? "ready" : rc.DisabledReason);
                HudTheme.Label(new Rect(ix, row.y + Px(38f), iw, Px(14f)), HudTheme.Fit(sub, HudTheme.Tiny, iw), HudTheme.Tiny, can ? HudTheme.Muted : HudTheme.Red);
                Rect rb = new Rect(row.xMax - Px(80f), row.y + (rrh - Px(26f)) * 0.5f, Px(72f), Px(26f));
                UnitState eng = can && z != null ? NearestIdle(z, "eng", "eng", 48.0, 48.0) : null;
                bool canNow = can && eng != null;
                if (HudTheme.Button(rb, "CRAFT", canNow, HudTheme.Green)) DoCraft(rc, eng);
                HudTheme.Hit(rb, canNow);
                HudTheme.Tip(rb, !can ? rc.DisabledReason : (eng != null ? "Assign idle engineer " + UnitName(eng) + ": " + HudTheme.CostLong(rc.Inputs) + " \u2192 " + HudTheme.CostLong(rc.Outputs) + " in " + HudTheme.Num(rc.WorkSecs) + " s." : "No idle engineer team (ENG) to run the workshop."));
                HudTheme.Tip(row, (rc.Name ?? rc.Key) + " \u2014 inputs: " + HudTheme.CostLong(rc.Inputs) + " \u2192 outputs: " + HudTheme.CostLong(rc.Outputs) + " \u00b7 work " + HudTheme.Num(rc.WorkSecs) + " s.\n" + (can ? "Requires a built, powered Workshop and an idle ENG team." : rc.DisabledReason));
            }
        }

        void DoCraft(RecipeCardInfo rc, UnitState eng)
        {
            if (eng == null) { ShowToast("No idle engineer team (ENG) to run the workshop.", true); return; }
            bool ok = sim.IssueRecipe(eng.Id, rc.Key);
            lastClick = "recipe:" + rc.Key;
            ShowToast(ok ? ("Crafting started: " + rc.Name + " (" + UnitName(eng) + ").") : "Crafting refused (workshop power, resources or engineer state).", !ok);
            if (ok) controller.SyncNow();
            RefreshSnap();
        }

        void DrawUnitsDrawer(Rect c)
        {
            List<UnitCardInfo> cards = snap.UnitCards;
            if (cards == null || cards.Count == 0) { HudTheme.Label(c, "No unit cards available.", HudTheme.Body, HudTheme.Muted); return; }
            float g = Px(6f);
            float cw = (c.width - 4f * g) / 5f;
            float ch = (c.height - g) / 2f;
            for (int i = 0; i < cards.Count && i < 10; i++)
            {
                UnitCardInfo uc = cards[i];
                int col = i % 5, row = i / 5;
                Rect cell = new Rect(c.x + col * (cw + g), c.y + row * (ch + g), cw, ch);
                bool enabled = string.IsNullOrEmpty(uc.DisabledReason) && !uc.Training;
                bool hov = HudTheme.Hover(cell) && GUI.enabled;
                HudTheme.Panel(cell, hov ? HudTheme.Mix(HudTheme.BgGlass, HudTheme.Cyan, 0.10f) : HudTheme.BgGlass, enabled || uc.Training ? (hov ? HudTheme.Cyan : HudTheme.A(HudTheme.Olive, 0.85f)) : HudTheme.A(HudTheme.BorderSoft, 0.85f), 3);
                float ix = cell.x + Px(7f), iw = cell.width - Px(14f);
                Rect badge = new Rect(ix, cell.y + Px(6f), Px(32f), Px(16f));
                HudTheme.Panel(badge, HudTheme.A(HudTheme.Olive, 0.30f), HudTheme.A(HudTheme.Olive, 0.9f), 2);
                HudTheme.LabelC(badge, uc.Badge ?? (uc.Key ?? "").ToUpperInvariant(), HudTheme.Tiny, HudTheme.Sand);
                HudTheme.Label(new Rect(ix + Px(37f), cell.y + Px(6f), iw - Px(37f), Px(16f)), HudTheme.Fit((uc.Name ?? uc.Key ?? "?").ToUpperInvariant(), HudTheme.Small, iw - Px(37f)), HudTheme.Small, enabled || uc.Training ? HudTheme.Text : HudTheme.Muted);
                HudTheme.Label(new Rect(ix, cell.y + Px(26f), iw, Px(13f)), "CREW " + uc.Crew + " \u00b7 HP " + HudTheme.Num(uc.Hp) + " \u00b7 DMG " + HudTheme.Num(uc.Dmg), HudTheme.Tiny, HudTheme.Muted);
                HudTheme.Label(new Rect(ix, cell.y + Px(40f), iw, Px(13f)), "RNG " + HudTheme.Num(uc.Range) + " \u00b7 INT " + uc.Interval.ToString("0.##", Inv) + "s \u00b7 CARRY " + HudTheme.Num(uc.Carry), HudTheme.Tiny, HudTheme.Muted);
                HudTheme.Label(new Rect(ix, cell.y + Px(55f), iw, Px(15f)), HudTheme.Fit(HudTheme.CostText(uc.Cost), HudTheme.NumSm, iw), HudTheme.NumSm, enabled || uc.Training ? HudTheme.Sand : HudTheme.Muted);
                if (uc.Training)
                {
                    Rect tb = new Rect(ix, cell.y + Px(74f), iw, Px(5f));
                    HudTheme.Bar(tb, (float)uc.Progress, HudTheme.Green, HudTheme.A(HudTheme.Border, 0.6f));
                    HudTheme.Label(new Rect(ix, cell.y + Px(82f), iw, Px(13f)), "TRAINING " + Mathf.RoundToInt((float)uc.Progress * 100f) + "% \u00b7 " + HudTheme.Num(uc.TrainLeft) + "s left", HudTheme.Tiny, HudTheme.Green);
                }
                else
                {
                    string st = enabled ? "READY \u2014 click TRAIN" : uc.DisabledReason;
                    HudTheme.Label(new Rect(ix, cell.y + Px(74f), iw, Px(24f)), HudTheme.Fit(st, HudTheme.Tiny, iw), HudTheme.Tiny, enabled ? HudTheme.Green : HudTheme.Red);
                }
                Rect rb = new Rect(ix, cell.yMax - Px(32f), iw, Px(26f));
                bool canTrain = enabled && GUI.enabled;
                if (HudTheme.Button(rb, uc.Training ? "IN TRAINING" : "TRAIN", canTrain, uc.Training ? HudTheme.Amber : HudTheme.Green, uc.Training)) DoTrain(uc);
                HudTheme.Hit(rb, canTrain);
                HudTheme.Tip(rb, uc.Training ? (uc.Name + " is already in training (" + HudTheme.Num(uc.TrainLeft) + " s left).") : (enabled ? ("Queue " + uc.Name + " at the " + TrainBuildingName(uc.Key) + " for " + HudTheme.CostLong(uc.Cost) + ".") : uc.DisabledReason));
                HudTheme.Tip(cell, (uc.Name ?? uc.Key) + " \u2014 crew " + uc.Crew + " \u00b7 HP " + HudTheme.Num(uc.Hp) + " \u00b7 DMG " + HudTheme.Num(uc.Dmg) + " / " + uc.Interval.ToString("0.##", Inv) + " s \u00b7 range " + HudTheme.Num(uc.Range) + " \u00b7 carry " + HudTheme.Num(uc.Carry) +
                                   "\nCost: " + HudTheme.CostLong(uc.Cost) + (enabled ? "" : "\n" + uc.DisabledReason));
            }
        }

        static string TrainBuildingName(string kind)
        {
            var ud = T.Unit(kind ?? "");
            if (ud == null) return "training building";
            return ud.TrainBuilding == "garage" ? "Garage" : (ud.TrainBuilding == "helipad" ? "Helipad" : "Barracks");
        }

        void DoTrain(UnitCardInfo uc)
        {
            lastClick = "train:" + uc.Key;
            bool ok = controller.HandleHudAction("train", uc.Key);
            ShowToast(controller.LastActionText, !ok);
            RefreshSnap();
        }

        void DrawTechDrawer(Rect c)
        {
            List<TechCardInfo> show = new List<TechCardInfo>();
            int hidden = 0;
            List<TechCardInfo> all = snap.TechCards ?? new List<TechCardInfo>();
            for (int i = 0; i < all.Count; i++)
            {
                TechCardInfo tc = all[i];
                bool vis = tc.Tier <= 5 && tc.State != "locked";
                if (vis && show.Count < 8) show.Add(tc); else hidden++;
            }
            float g = Px(6f);
            float cw = (c.width - g) * 0.5f;
            float ch = (c.height - 3f * g) / 4f;
            TechDef active = null;
            if (sim.State.Techs != null && !string.IsNullOrEmpty(sim.State.Techs.Active)) active = T.Tech(sim.State.Techs.Active);
            for (int i = 0; i < 8; i++)
            {
                int col = i % 2, row = i / 2;
                Rect cell = new Rect(c.x + col * (cw + g), c.y + row * (ch + g), cw, ch);
                if (i >= show.Count)
                {
                    if (i == show.Count) HudTheme.Label(new Rect(cell.x + Px(8f), cell.y + Px(16f), cell.width - Px(16f), cell.height - Px(24f)),
                        "+" + hidden + " more techs are locked or belong to higher tiers.\nCombine regions / raise command level to unlock them (GDD 6.7 / 7.6).", HudTheme.SmallWrap, HudTheme.Muted);
                    continue;
                }
                TechCardInfo tc = show[i];
                bool avail = tc.State == "available";
                bool isActive = tc.State == "active";
                bool done = tc.State == "done";
                bool hov = HudTheme.Hover(cell) && GUI.enabled;
                Color bd = done ? HudTheme.A(HudTheme.Green, 0.7f) : (isActive ? HudTheme.Amber : (avail ? (hov ? HudTheme.Cyan : HudTheme.A(HudTheme.Olive, 0.85f)) : HudTheme.A(HudTheme.BorderSoft, 0.85f)));
                HudTheme.Panel(cell, hov && avail ? HudTheme.Mix(HudTheme.BgGlass, HudTheme.Cyan, 0.10f) : HudTheme.BgGlass, bd, 3);
                float ix = cell.x + Px(9f), iw = cell.width - Px(108f);
                HudTheme.Label(new Rect(ix, cell.y + Px(5f), iw, Px(16f)), HudTheme.Fit((tc.Name ?? tc.Key ?? "?").ToUpperInvariant(), HudTheme.LabelCaps, iw), HudTheme.LabelCaps, done ? HudTheme.Green : (avail || isActive ? HudTheme.Text : HudTheme.Muted));
                string sub;
                Color sc;
                if (done) { sub = "RESEARCHED"; sc = HudTheme.Green; }
                else if (isActive) { sub = "RESEARCHING " + Mathf.RoundToInt((float)tc.Progress * 100f) + "% \u00b7 " + tc.Key; sc = HudTheme.Amber; }
                else if (avail) { sub = "T" + tc.Tier + " \u00b7 " + HudTheme.Num(tc.Secs) + " s \u00b7 " + HudTheme.CostText(tc.Cost); sc = HudTheme.Green; }
                else { sub = tc.DisabledReason; sc = HudTheme.Amber; }
                HudTheme.Label(new Rect(ix, cell.y + Px(22f), cell.width - Px(18f), Px(14f)), HudTheme.Fit(sub, HudTheme.Tiny, cell.width - Px(18f)), HudTheme.Tiny, sc);
                HudTheme.Label(new Rect(ix, cell.y + Px(37f), cell.width - Px(18f), Px(14f)), HudTheme.Fit("T" + tc.Tier + " \u00b7 " + HudTheme.Num(tc.Secs) + " s \u00b7 cost " + HudTheme.CostText(tc.Cost), HudTheme.Tiny, cell.width - Px(18f)), HudTheme.Tiny, HudTheme.Muted);
                if (isActive) HudTheme.Bar(new Rect(ix, cell.yMax - Px(11f), iw, Px(4f)), (float)tc.Progress, HudTheme.Amber, HudTheme.A(HudTheme.Border, 0.6f));
                Rect rb = new Rect(cell.xMax - Px(94f), cell.y + (cell.height - Px(26f)) * 0.5f, Px(86f), Px(26f));
                string btn = done ? "DONE" : (isActive ? "ACTIVE" : "RESEARCH");
                if (HudTheme.Button(rb, btn, avail && GUI.enabled, done ? HudTheme.Green : (avail ? HudTheme.Green : HudTheme.Muted), isActive || done)) DoResearch(tc);
                HudTheme.Hit(rb, avail && GUI.enabled);
                HudTheme.Tip(rb, done ? "Already researched." : (isActive ? ("In progress: " + HudTheme.Num(tc.Progress * 100.0) + "%.") : (avail ? ("Start research: " + tc.Name + " \u00b7 " + HudTheme.CostLong(tc.Cost) + " \u00b7 " + HudTheme.Num(tc.Secs) + " s.") : tc.DisabledReason)));
                HudTheme.Tip(cell, (tc.Name ?? tc.Key) + " (Tier " + tc.Tier + ") \u2014 cost " + HudTheme.CostLong(tc.Cost) + " \u00b7 " + HudTheme.Num(tc.Secs) + " s." +
                                   (done ? "\nResearched." : (avail ? "\nAvailable." : (isActive ? "\nResearching." : "\n" + tc.DisabledReason))));
            }
        }

        void DoResearch(TechCardInfo tc)
        {
            lastClick = "research:" + tc.Key;
            bool ok = controller.HandleHudAction("research", tc.Key);
            ShowToast(controller.LastActionText, !ok);
            RefreshSnap();
        }

        // ---- shared small list helpers for strategic drawers
        float DrawConditionList(Rect c, float x, float y, float w, CombineCondition[] conds, Color accent)
        {
            if (conds == null) return y;
            for (int i = 0; i < conds.Length; i++)
            {
                CombineCondition cc = conds[i];
                Rect rr = new Rect(x, y, w, Px(17f));
                HudTheme.Label(new Rect(rr.x, rr.y, Px(22f), rr.height), cc.Ok ? "[x]" : "[ ]", HudTheme.Small, cc.Ok ? HudTheme.Green : HudTheme.Amber);
                string prog = string.IsNullOrEmpty(cc.Progress) ? "" : ("  " + cc.Progress);
                HudTheme.Label(new Rect(rr.x + Px(22f), rr.y, rr.width - Px(22f), rr.height), HudTheme.Fit((cc.Label ?? "") + prog, HudTheme.Small, rr.width - Px(22f)), HudTheme.Small, cc.Ok ? HudTheme.Green : HudTheme.Text);
                HudTheme.Tip(rr, (cc.Label ?? "Condition") + (prog.Length > 0 ? " \u2014 " + cc.Progress : "") + (cc.Ok ? " (met)" : " (not met)"));
                y += Px(18f);
            }
            return y;
        }

        void DrawColumnHeader(float x, float y, float w, string text, Color col)
        {
            HudTheme.Label(new Rect(x, y, w, Px(16f)), text, HudTheme.LabelCaps10, col);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(x, y + Px(17f), w, Px(1f)), HudTheme.A(HudTheme.Border, 0.7f));
        }

        void DoStartRegionProject(ProjectCardInfo pc)
        {
            lastClick = "start_region_project:" + pc.Key;
            bool ok = controller.HandleHudAction("start_region_project", "0," + pc.Key);
            ShowToast(string.IsNullOrEmpty(controller.LastActionText) ? (ok ? "Regional project started." : "Regional project refused.") : controller.LastActionText, !ok);
            RefreshSnap();
        }

        void DrawRegionDrawer(Rect c)
        {
            CombineInfo cb = snap.Combine ?? new CombineInfo();
            RegionState reg = null;
            try { if (sim != null && sim.State != null && sim.State.Regions.Count > 0) reg = sim.State.Regions[0]; } catch (Exception) { }
            bool combined = reg != null && reg.Combined;
            int hubZone = reg != null ? reg.HubZone : -1;
            double interd = reg != null ? reg.Interdiction : 0.0;
            double intel = reg != null ? reg.Intel : 0.0;
            int slotsUsed = 0, slotsTotal = 4;
            try { if (sim != null) slotsTotal = sim.ConvoySlots(0); } catch (Exception) { }
            if (reg != null && reg.Convoys != null)
            {
                for (int i = 0; i < reg.Convoys.Count; i++)
                {
                    ConvoyOrder co = reg.Convoys[i];
                    if (co != null && (co.Status == "Scheduled" || co.Status == "EnRoute")) slotsUsed++;
                }
            }
            float lw = Px(366f), rx = c.x + lw + Px(12f), rw = c.width - lw - Px(12f);
            float lx = c.x, y = c.y;

            // ================= LEFT: command, readiness, combine, projects
            DrawColumnHeader(lx, y, lw, "REGIONAL COMMAND \u2014 " + (snap.RegionName ?? "").ToUpperInvariant(), HudTheme.Amber);
            y += Px(21f);
            string status = combined ? ("COMBINED \u00b7 " + ((reg.ActiveProject != null && reg.ActiveProject.Length > 0) ? ("project " + reg.ActiveProject) : "regional command active")) : (reg != null && reg.Opened ? "OPENED \u00b7 awaiting combine" : "NOT OPENED");
            HudTheme.Label(new Rect(lx, y, lw, Px(16f)), status, HudTheme.LabelCaps10, combined ? HudTheme.Green : HudTheme.Sand);
            y += Px(18f);
            HudTheme.Label(new Rect(lx, y, lw - Px(134f), Px(19f)), "Combine readiness: " + (cb.RegionReadiness ?? "0/3") + (cb.RegionReady ? " \u2014 READY" : ""), HudTheme.NumSm, cb.RegionReady ? HudTheme.Green : HudTheme.Amber);
            Rect rComb = new Rect(lx + lw - Px(126f), y - Px(2f), Px(126f), Px(24f));
            bool canCombine = cb.RegionReady && GUI.enabled;
            if (HudTheme.Button(rComb, combined ? "COMBINED" : "COMBINE REGION", canCombine, combined ? HudTheme.Green : HudTheme.Amber, combined))
            {
                bool ok = controller.HandleHudAction("combine_region", 0);
                ShowToast(string.IsNullOrEmpty(controller.LastActionText) ? (ok ? "Regional command established." : "Combine refused.") : controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Hit(rComb, canCombine);
            HudTheme.Tip(rComb, combined ? "This region is already under Regional Command." : ("combine_region \u2014 research Regional Command Net, build a Regional Hub in a Secured zone and secure 3 contiguous zones." + (string.IsNullOrEmpty(cb.RegionDeniedReason) ? "" : "\nRefused: " + cb.RegionDeniedReason)));
            y += Px(27f);
            y = DrawConditionList(c, lx, y, lw, cb.RegionConditions, HudTheme.Amber);
            if (!combined && !string.IsNullOrEmpty(cb.RegionDeniedReason))
                HudTheme.Label(new Rect(lx, y + Px(1f), lw, Px(14f)), HudTheme.Fit("Refused: " + cb.RegionDeniedReason, HudTheme.Tiny, lw), HudTheme.Tiny, HudTheme.Red);
            y += Px(19f);

            DrawColumnHeader(lx, y, lw, "REGION PROJECTS", HudTheme.Cyan);
            y += Px(21f);
            List<ProjectCardInfo> projs = new List<ProjectCardInfo>();
            if (snap.RegionProjectCards != null) for (int i = 0; i < snap.RegionProjectCards.Count; i++) if (snap.RegionProjectCards[i] != null) projs.Add(snap.RegionProjectCards[i]);
            for (int i = 0; i < projs.Count && i < 4; i++)
            {
                ProjectCardInfo pc = projs[i];
                bool done = pc.State == "done", active = pc.State == "active", avail = pc.State == "available";
                Rect rr = new Rect(lx, y, lw, Px(34f));
                Color bd = done ? HudTheme.A(HudTheme.Green, 0.6f) : (active ? HudTheme.Amber : (avail ? HudTheme.A(HudTheme.Olive, 0.85f) : HudTheme.A(HudTheme.BorderSoft, 0.85f)));
                HudTheme.Panel(rr, HudTheme.BgGlass, bd, 3);
                HudTheme.Label(new Rect(rr.x + Px(7f), rr.y + Px(2f), Px(216f), Px(15f)), HudTheme.Fit((pc.Name ?? pc.Key ?? "?").ToUpperInvariant(), HudTheme.Small, Px(216f)), HudTheme.Small, done ? HudTheme.Green : (avail || active ? HudTheme.Text : HudTheme.Muted));
                string sub = done ? "COMPLETE" : (active ? ("IN PROGRESS " + Mathf.RoundToInt((float)pc.Progress * 100f) + "%") : (avail ? (HudTheme.Num(pc.Secs) + " s \u00b7 " + HudTheme.CostText(pc.Cost)) : pc.DisabledReason));
                HudTheme.Label(new Rect(rr.x + Px(7f), rr.y + Px(16f), rr.width - Px(92f), Px(14f)), HudTheme.Fit(sub, HudTheme.Tiny, rr.width - Px(92f)), HudTheme.Tiny, done ? HudTheme.Green : (active ? HudTheme.Amber : (avail ? HudTheme.Green : HudTheme.Muted)));
                if (active) HudTheme.Bar(new Rect(rr.x + Px(7f), rr.yMax - Px(4f), rr.width - Px(92f), Px(3f)), (float)pc.Progress, HudTheme.Amber, HudTheme.A(HudTheme.Border, 0.6f));
                Rect rb = new Rect(rr.xMax - Px(82f), rr.y + Px(5f), Px(76f), Px(24f));
                if (!done && !active)
                {
                    if (HudTheme.Button(rb, "START", avail && GUI.enabled, HudTheme.Green)) DoStartRegionProject(pc);
                    HudTheme.Hit(rb, avail && GUI.enabled);
                }
                else HudTheme.LabelR(new Rect(rb.x, rb.y + Px(4f), rb.width - Px(4f), Px(16f)), done ? "BUILT" : "ACTIVE", HudTheme.LabelCaps10, done ? HudTheme.Green : HudTheme.Amber);
                HudTheme.Tip(rr, (pc.Name ?? pc.Key) + " \u2014 " + HudTheme.Num(pc.Secs) + " s \u00b7 " + HudTheme.CostLong(pc.Cost) + (done ? "\nComplete." : (active ? "\nIn progress." : (avail ? "\nClick START to begin (paid from the hub zone stock; one project per region)." : "\n" + pc.DisabledReason))));
                y += Px(37f);
            }
            if (projs.Count == 0) HudTheme.Label(new Rect(lx, y, lw, Px(16f)), "No regional project cards.", HudTheme.Tiny, HudTheme.Muted);

            // ================= RIGHT: live region board (5 zones) + T2 tech
            float ry = c.y;
            DrawColumnHeader(rx, ry, rw, "REGION BOARD \u2014 " + (snap.RegionName ?? "").ToUpperInvariant(), HudTheme.Cyan);
            ry += Px(21f);
            HudTheme.Label(new Rect(rx, ry, rw, Px(15f)), HudTheme.Fit("Hub " + (hubZone >= 0 ? ("#" + hubZone) : "none") + " \u00b7 slots " + slotsUsed + "/" + slotsTotal + " \u00b7 interdiction " + HudTheme.Num(interd) + " \u00b7 intel " + HudTheme.Num(intel), HudTheme.Tiny, rw), HudTheme.Tiny, HudTheme.Muted);
            ry += Px(16f);
            StrategicZoneInfo[] zs = (snap.Strategic != null ? snap.Strategic.Zones : null) ?? new StrategicZoneInfo[0];
            for (int slot = 0; slot < 5; slot++)
            {
                ZoneState z = null;
                try { if (sim != null) z = sim.GetZone(Ids.ZoneIdOfRegionSlot(0, slot)); } catch (Exception) { }
                StrategicZoneInfo zi = slot < zs.Length ? zs[slot] : null;
                string zn = (z != null && !string.IsNullOrEmpty(z.Name)) ? z.Name : (zi != null ? zi.Label : ("Zone " + slot));
                string zst = z != null ? z.State : (zi != null ? zi.State : "Locked");
                string zmd = z != null ? z.Mode : (zi != null ? zi.Mode : "");
                int keys = 0; if (z != null && z.KeyRestored != null) for (int k = 0; k < 4; k++) if (z.KeyRestored[k]) keys++;
                Color zc = ZoneStateColor(zst);
                Rect rr = new Rect(rx, ry, rw, Px(21f));
                HudTheme.Panel(rr, HudTheme.A(HudTheme.BgGlass, 0.8f), HudTheme.A(zc, 0.55f), 2);
                string slotL = slot == 0 ? "C" : (slot == 1 ? "N" : (slot == 2 ? "E" : (slot == 3 ? "S" : "W")));
                HudTheme.Label(new Rect(rr.x + Px(5f), rr.y, Px(12f), rr.height), slotL, HudTheme.Small, zc);
                HudTheme.Label(new Rect(rr.x + Px(18f), rr.y, Px(92f), rr.height), HudTheme.Fit(zn.ToUpperInvariant(), HudTheme.Small, Px(92f)), HudTheme.Small, HudTheme.Text);
                HudTheme.Label(new Rect(rr.x + Px(112f), rr.y, Px(74f), rr.height), HudTheme.Fit(zst.ToUpperInvariant(), HudTheme.LabelCaps10, Px(74f)), HudTheme.LabelCaps10, zc);
                string meters = z != null ? ("C" + HudTheme.Num(z.Control) + " S" + HudTheme.Num(z.Stability) + " T" + HudTheme.Num(z.Threat) + " K" + keys + "/4") : "";
                HudTheme.LabelR(new Rect(rr.x + Px(184f), rr.y, rr.width - Px(190f), rr.height), HudTheme.Fit(meters, HudTheme.Tiny, rr.width - Px(190f)), HudTheme.Tiny, zst == "Secured" ? HudTheme.Green : HudTheme.Muted);
                HudTheme.Tip(rr, zn + " \u2014 " + zst + " \u00b7 " + zmd + (z != null ? ("\nControl " + HudTheme.Num(z.Control) + " \u00b7 Stability " + HudTheme.Num(z.Stability) + " \u00b7 Threat " + HudTheme.Num(z.Threat) + " \u00b7 keys " + keys + "/4") : "")); 
                ry += Px(22f);
            }
            ry += Px(4f);
            DrawColumnHeader(rx, ry, rw, "TIER-2 TECH", HudTheme.Amber);
            ry += Px(19f);
            List<TechCardInfo> t2 = new List<TechCardInfo>();
            if (snap.TechCards != null) for (int i = 0; i < snap.TechCards.Count; i++) { TechCardInfo tc = snap.TechCards[i]; if (tc != null && tc.Tier == 2) t2.Add(tc); }
            for (int i = 0; i < t2.Count && i < 7; i++)
            {
                TechCardInfo tc = t2[i];
                bool done = tc.State == "done", active = tc.State == "active", avail = tc.State == "available";
                Rect rr = new Rect(rx, ry, rw, Px(19f));
                if (HudTheme.IsRepaint) HudTheme.Fill(rr, HudTheme.A(HudTheme.BgGlass, i % 2 == 0 ? 0.7f : 0.35f));
                HudTheme.Label(new Rect(rr.x + Px(4f), rr.y, Px(104f), rr.height), HudTheme.Fit((tc.Name ?? tc.Key ?? "?").ToUpperInvariant(), HudTheme.Tiny, Px(104f)), HudTheme.Tiny, done ? HudTheme.Green : (avail || active ? HudTheme.Text : HudTheme.Muted));
                string info = done ? "DONE" : (active ? ("ACTIVE " + Mathf.RoundToInt((float)tc.Progress * 100f) + "%") : (HudTheme.Num(tc.Secs) + "s " + HudTheme.CostText(tc.Cost)));
                HudTheme.Label(new Rect(rr.x + Px(110f), rr.y, Px(168f), rr.height), HudTheme.Fit(info, HudTheme.Tiny, Px(168f)), HudTheme.Tiny, done ? HudTheme.Green : (active ? HudTheme.Amber : (avail ? HudTheme.Cyan : HudTheme.Muted)));
                Rect rb = new Rect(rr.xMax - Px(80f), rr.y, Px(76f), Px(17f));
                if (!done && !active)
                {
                    if (HudTheme.Button(rb, "RESEARCH", avail && GUI.enabled, HudTheme.Green)) DoResearch(tc);
                    HudTheme.Hit(rb, avail && GUI.enabled);
                }
                else HudTheme.LabelR(new Rect(rb.x, rb.y, rb.width - Px(4f), Px(17f)), done ? "BUILT" : "ACTIVE", HudTheme.LabelCaps10, done ? HudTheme.Green : HudTheme.Amber);
                HudTheme.Tip(rr, (tc.Name ?? tc.Key) + " (Tier 2) \u2014 " + HudTheme.Num(tc.Secs) + " s \u00b7 " + HudTheme.CostLong(tc.Cost) + (done ? "\nResearched." : (active ? "\nResearching." : (avail ? "\nClick RESEARCH (paid from the hub zone stock; one research at a time)." : "\n" + tc.DisabledReason))));
                ry += Px(20f);
            }
        }

        void DoNationAction(string action, string arg, string okText, string failText)
        {
            lastClick = action + ":" + arg;
            bool ok = controller.HandleHudAction(action, arg);
            string msg = controller.LastActionText;
            if (string.IsNullOrEmpty(msg)) msg = ok ? okText : failText;
            ShowToast(msg, !ok);
            RefreshSnap();
        }

        void DrawCyberStrip()
        {
            if (snap == null || controller == null) return;
            CyberPanelInfo cy = snap.Cyber;
            if (cy == null) return;
            bool hasActive = cy.Attack != null;
            bool hasPending = cy.Pending != null;
            bool phantom = !string.IsNullOrEmpty(cy.PhantomBanner);
            if (!hasActive && !hasPending && !phantom) return;
            if (ActiveTier() <= 0) return;
            Rect r = HudTheme.R(316f, 86f, 728f, 22f);
            Block(r);
            bool red = hasActive;
            Color acc = red ? HudTheme.Red : HudTheme.Amber;
            HudTheme.Panel(r, HudTheme.Hex(red ? "#2A1512" : "#2A2410", 0.95f), HudTheme.A(acc, 0.9f), 3);
            string ka = "";
            if (cy.Attack != null)
            {
                if (!cy.Attack.Revealed) ka = "CYBER ANOMALY \u2014 unverified traffic (attack masked)";
                else
                {
                    ka = "CYBER ATTACK: " + (cy.Attack.Name ?? cy.Attack.Kind ?? "?") + " \u2192 " + (cy.Attack.TargetText ?? "") + " \u00b7 " + HudTheme.Num(cy.Attack.Left) + " s";
                    if (!string.IsNullOrEmpty(cy.Attack.CounterKey) && cy.Attack.CounterLeft > 0.0) ka += " \u00b7 counter " + HudTheme.Num(cy.Attack.CounterLeft) + " s";
                }
            }
            else if (cy.Pending != null) ka = "CYBER TELEGRAPH: " + (cy.Pending.Name ?? cy.Pending.Kind ?? "?") + " \u2192 " + (cy.Pending.TargetText ?? "") + " in " + HudTheme.Num(cy.Pending.Left) + " s";
            if (phantom) ka += (ka.Length > 0 ? "   " : "") + cy.PhantomBanner;
            HudTheme.Label(new Rect(r.x + Px(8f), r.y, r.width - Px(120f), r.height), HudTheme.Fit(ka, HudTheme.Small, r.width - Px(120f)), HudTheme.Small, red ? HudTheme.Red : HudTheme.Amber);
            Rect rb = new Rect(r.xMax - Px(110f), r.y + Px(2f), Px(104f), Px(18f));
            if (HudTheme.Button(rb, "OPEN PANEL", GUI.enabled, acc)) { if (hudOpenNationSafe()) ToggleTab("nation"); }
            HudTheme.Tip(r, "National cyber defence strip \u2014 click OPEN CYBER PANEL (NATION J) for the attack telegraph, counters, cyber teams, RRG and recon controls.");
        }

        bool hudOpenNationSafe() { return true; }

        void DrawNationDrawer(Rect c)
        {
            CombineInfo cb = snap.Combine ?? new CombineInfo();
            StrategicSnapshot st = snap.Strategic ?? new StrategicSnapshot();
            CyberPanelInfo cy = snap.Cyber ?? new CyberPanelInfo();
            int cid = cy.CountryId;
            CountryState co = null;
            try { if (sim != null && sim.State != null && cid >= 0 && cid < sim.State.Countries.Count) co = sim.State.Countries[cid]; } catch (Exception) { }
            bool combined = co != null && co.Combined;
            ZoneState cap = null;
            try { if (co != null && co.CapitalZone >= 0 && sim != null) cap = sim.GetZone(co.CapitalZone); } catch (Exception) { }
            CyberTeamCardInfo ct = snap.CyberTeamCard ?? new CyberTeamCardInfo();
            RrgInfo rrg = snap.RrgInfo ?? new RrgInfo();
            ReconFlightInfo rf = snap.ReconFlightInfo ?? new ReconFlightInfo();

            float lw = Px(366f), rx = c.x + lw + Px(12f), rw = c.width - lw - Px(12f);
            float lx = c.x, y = c.y;

            // ================= LEFT: national command, combine country, national projects
            DrawColumnHeader(lx, y, lw, "NATIONAL COMMAND \u2014 " + (snap.CountryName ?? "").ToUpperInvariant(), HudTheme.Amber);
            y += Px(21f);
            string status = combined ? ("COMBINED \u00b7 L" + snap.CommandLevel) : "NOT COMBINED \u00b7 awaiting Combine Country";
            HudTheme.Label(new Rect(lx, y, Px(150f), Px(16f)), HudTheme.Fit(status, HudTheme.LabelCaps10, Px(150f)), HudTheme.LabelCaps10, combined ? HudTheme.Green : HudTheme.Sand);
            string natStock = cap != null ? ("cap #" + co.CapitalZone + " \u00b7 mats " + HudTheme.Num(cap.Stock[3]) + " \u00b7 fuel " + HudTheme.Num(cap.Stock[4]) + " \u00b7 ammo " + HudTheme.Num(cap.Stock[5]) + " \u00b7 parts " + HudTheme.Num(cap.Stock[6])) : "no capital";
            HudTheme.LabelR(new Rect(lx + Px(152f), y, lw - Px(152f), Px(16f)), HudTheme.Fit(natStock, HudTheme.Tiny, lw - Px(152f)), HudTheme.Tiny, combined ? HudTheme.Amber : HudTheme.Muted);
            y += Px(18f);
            string rd = "Combine readiness: " + (cb.CountryReadiness ?? "0/3") + (cb.CountryReady ? " \u2014 READY" : (!string.IsNullOrEmpty(cb.CountryDeniedReason) ? " \u2014 " + cb.CountryDeniedReason : ""));
            HudTheme.Label(new Rect(lx, y, lw - Px(134f), Px(19f)), HudTheme.Fit(rd, HudTheme.Small, lw - Px(134f)), HudTheme.Small, cb.CountryReady ? HudTheme.Green : HudTheme.Amber);
            Rect rComb = new Rect(lx + lw - Px(126f), y - Px(2f), Px(126f), Px(24f));
            bool canCombine = cb.CountryReady && !combined && GUI.enabled;
            if (HudTheme.Button(rComb, combined ? "COMBINED" : "COMBINE COUNTRY", canCombine, combined ? HudTheme.Green : HudTheme.Amber, combined))
                DoNationAction("combine_country", cid.ToString(Inv), "National command established.", "Combine refused.");
            HudTheme.Hit(rComb, canCombine);
            HudTheme.Tip(rComb, combined ? "This country is already under National Command." : ("combine_country \u2014 research National Command Authority and secure all 3 regions (15 zones) of the country." + (string.IsNullOrEmpty(cb.CountryDeniedReason) ? "" : "\nRefused: " + cb.CountryDeniedReason)));
            y += Px(26f);
            y = DrawConditionList(c, lx, y, lw, cb.CountryConditions, HudTheme.Amber);
            if (!combined && !string.IsNullOrEmpty(cb.CountryDeniedReason))
            {
                HudTheme.Label(new Rect(lx, y, lw, Px(14f)), HudTheme.Fit("Refused: " + cb.CountryDeniedReason, HudTheme.Tiny, lw), HudTheme.Tiny, HudTheme.Red);
                y += Px(15f);
            }
            else y += Px(3f);

            DrawColumnHeader(lx, y, lw, "NATIONAL PROJECTS", HudTheme.Cyan);
            y += Px(20f);
            List<ProjectCardInfo> projs = snap.CountryProjectCards ?? new List<ProjectCardInfo>();
            float rowH = Px(18f);
            float availH = c.yMax - y + Px(3f);
            if (projs.Count > 0 && availH < projs.Count * rowH) rowH = Mathf.Max(Px(14.5f), availH / projs.Count);
            for (int i = 0; i < projs.Count; i++)
            {
                ProjectCardInfo pc = projs[i];
                if (pc == null) continue;
                bool done = pc.State == "done", active = pc.State == "active", avail = pc.State == "available";
                Rect rr = new Rect(lx, y, lw, rowH);
                if (HudTheme.IsRepaint && i % 2 == 0) HudTheme.Fill(new Rect(rr.x, rr.y + Px(1f), rr.width, rr.height - Px(2f)), HudTheme.A(HudTheme.BgGlass, 0.55f));
                if (active && HudTheme.IsRepaint) HudTheme.Fill(new Rect(lx, rr.yMax - Px(2f), lw * Mathf.Clamp01((float)pc.Progress), Px(2f)), HudTheme.Amber);
                HudTheme.Label(new Rect(rr.x + Px(4f), rr.y, Px(150f), rr.height), HudTheme.Fit((pc.Name ?? pc.Key ?? "?").ToUpperInvariant(), HudTheme.Tiny, Px(150f)), HudTheme.Tiny, done ? HudTheme.Green : (avail || active ? HudTheme.Text : HudTheme.Muted));
                float subW = lw - Px(158f) - Px(56f);
                string sub = done ? "COMPLETE" : (active ? ("IN PROGRESS " + Mathf.RoundToInt((float)pc.Progress * 100f) + "%") : (avail ? (HudTheme.Num(pc.Secs) + "s " + HudTheme.CostText(pc.Cost)) : pc.DisabledReason));
                HudTheme.Label(new Rect(rr.x + Px(156f), rr.y, subW, rr.height), HudTheme.Fit(sub, HudTheme.Tiny, subW), HudTheme.Tiny, done ? HudTheme.Green : (active ? HudTheme.Amber : (avail ? HudTheme.Green : HudTheme.Muted)));
                Rect rb = new Rect(rr.xMax - Px(52f), rr.y + Px(1f), Px(50f), rowH - Px(2f));
                if (!done && !active)
                {
                    if (HudTheme.Button(rb, "START", avail && GUI.enabled, HudTheme.Green)) DoNationAction("start_country_project", cid + "," + pc.Key, "National project started.", "National project refused.");
                    HudTheme.Hit(rb, avail && GUI.enabled);
                }
                else HudTheme.LabelR(new Rect(rb.x, rb.y, rb.width - Px(2f), rb.height), done ? "BUILT" : "ACTIVE", HudTheme.LabelCaps10, done ? HudTheme.Green : HudTheme.Amber);
                HudTheme.Tip(rr, (pc.Name ?? pc.Key) + " \u2014 " + HudTheme.Num(pc.Secs) + " s \u00b7 " + HudTheme.CostLong(pc.Cost) + (done ? "\nComplete." : (active ? "\nIn progress." : (avail ? "\nClick START (paid from the national stockpile in the capital zone; one project per country)." : "\n" + pc.DisabledReason))));
                y += rowH;
            }
            if (projs.Count == 0) HudTheme.Label(new Rect(lx, y, lw, Px(16f)), "No national project cards.", HudTheme.Tiny, HudTheme.Muted);

            // ================= RIGHT: cyber defence panel, RRG/recon, national freight
            float ry = c.y;
            DrawColumnHeader(rx, ry, rw, "CYBER DEFENCE & NATIONAL FREIGHT", HudTheme.Cyan);
            ry += Px(20f);
            HudTheme.Label(new Rect(rx, ry, rw, Px(14f)), HudTheme.Fit("Threat " + HudTheme.Num(cy.Threat) + " \u00b7 defence " + HudTheme.Num(cy.Defence) + " \u00b7 teams " + ct.Teams + "/" + ct.Max + " \u00b7 RRG " + rrg.Charges + (rrg.Ready ? " ready" : (rrg.CooldownLeft > 0.0 ? " cd " + HudTheme.Num(rrg.CooldownLeft) + "s" : "")) + " \u00b7 recon " + (rf.Available ? "ready" : "n/a"), HudTheme.Tiny, rw), HudTheme.Tiny, combined ? HudTheme.Text : HudTheme.Muted);
            ry += Px(15f);
            CyberAttackInfo ai = cy.Attack;
            if (ai != null && ai.Revealed)
            {
                bool cnt = !string.IsNullOrEmpty(ai.CounterKey) && ai.CounterLeft > 0.0;
                HudTheme.Label(new Rect(rx, ry, rw, Px(15f)), HudTheme.Fit("ATTACK: " + (ai.Name ?? ai.Kind ?? "?").ToUpperInvariant() + " \u2192 " + (ai.TargetText ?? ""), HudTheme.Small, rw), HudTheme.Small, HudTheme.Red);
                string tl = "left " + HudTheme.Num(ai.Left) + " s \u00b7 dur " + HudTheme.Num(ai.Duration) + " s";
                if (cnt) tl += " \u00b7 COUNTER " + (ai.CounterKey ?? "").Replace('_', ' ').ToUpperInvariant() + " " + HudTheme.Num(ai.CounterLeft) + " s";
                HudTheme.LabelR(new Rect(rx, ry + Px(14f), rw, Px(14f)), HudTheme.Fit(tl, HudTheme.Tiny, rw), HudTheme.Tiny, cnt ? HudTheme.Green : HudTheme.Amber);
            }
            else if (ai != null)
            {
                HudTheme.Label(new Rect(rx, ry, rw, Px(15f)), "ANOMALY: unverified traffic (attack masked)", HudTheme.Small, HudTheme.Amber);
                HudTheme.LabelR(new Rect(rx, ry + Px(14f), rw, Px(14f)), "reveal with AUDIT STOCK or TRACE & COUNTER", HudTheme.Tiny, HudTheme.Muted);
            }
            else if (cy.Pending != null)
            {
                HudTheme.Label(new Rect(rx, ry, rw, Px(15f)), HudTheme.Fit("TELEGRAPH: " + (cy.Pending.Name ?? cy.Pending.Kind ?? "?").ToUpperInvariant() + " \u2192 " + (cy.Pending.TargetText ?? ""), HudTheme.Small, rw), HudTheme.Small, HudTheme.Amber);
                HudTheme.LabelR(new Rect(rx, ry + Px(14f), rw, Px(14f)), "INTRUSION IMMINENT in " + HudTheme.Num(cy.Pending.Left) + " s", HudTheme.Tiny, HudTheme.Amber);
            }
            else HudTheme.Label(new Rect(rx, ry, rw, Px(15f)), combined ? "No active cyber attack." : "Combine the country to run cyber defence.", HudTheme.Small, HudTheme.Muted);
            ry += Px(29f);
            if (!string.IsNullOrEmpty(cy.PhantomBanner))
            {
                HudTheme.Label(new Rect(rx, ry, rw, Px(13f)), HudTheme.Fit("! " + cy.PhantomBanner + "  (phantom broadcast?)", HudTheme.Tiny, rw), HudTheme.Tiny, HudTheme.Amber);
                ry += Px(14f);
            }
            // telegraph = counter reset button (always available, costs 40 intel; sim.UseCyberCounter "trace_counter" reveals)
            // counters from BuildCyberPanel: attack-specific, verify_all (order_spoof), trace_counter (cyber_command), audit_stock
            CyberCounterInfo[] counters = cy.Counters ?? new CyberCounterInfo[0];
            for (int i = 0; i < counters.Length; i++)
            {
                CyberCounterInfo ci = counters[i];
                if (ci == null) continue;
                bool can = ci.Enabled && !ci.Active && GUI.enabled;
                Rect rr = new Rect(rx, ry, rw, Px(18f));
                bool ready = ci.Enabled && !ci.Active;
                HudTheme.Label(new Rect(rr.x, rr.y, Px(150f), rr.height), HudTheme.Fit((ci.Label ?? ci.Key ?? "?").ToUpperInvariant(), HudTheme.Tiny, Px(150f)), HudTheme.Tiny, ci.Active ? HudTheme.Green : (ready ? HudTheme.Text : HudTheme.Muted));
                float iw = rw - Px(152f) - Px(50f);
                bool hasCost = false; if (ci.Cost != null) for (int q = 0; q < ci.Cost.Length; q++) if (ci.Cost[q] > 0.0) hasCost = true;
                string ciInfo = ci.Active ? "IN PROGRESS" : (ready ? (hasCost ? ("cost " + HudTheme.CostText(ci.Cost)) : "free") : (ci.Reason ?? "Unavailable"));
                HudTheme.Label(new Rect(rr.x + Px(152f), rr.y, iw, rr.height), HudTheme.Fit(ciInfo, HudTheme.Tiny, iw), HudTheme.Tiny, ci.Active ? HudTheme.Green : (ready ? HudTheme.Cyan : HudTheme.Red));
                Rect rb = new Rect(rr.xMax - Px(46f), rr.y + Px(1f), Px(46f), Px(16f));
                if (HudTheme.Button(rb, ci.Active ? "ACTIVE" : "USE", can, ci.Active ? HudTheme.Green : HudTheme.Cyan, ci.Active))
                {
                    string ck = (ci.Key ?? "").ToLowerInvariant();
                    string act = "cyber_counter", carg = cid + "," + ck;
                    if (ck == "audit_stock") { act = "audit_stock"; carg = cid.ToString(Inv); }
                    else if (ck == "verify_all") { act = "verify_all"; carg = cid.ToString(Inv); }
                    else if (ck == "stand_down") { act = "stand_down"; carg = cid.ToString(Inv); }
                    else if (ck == "trace_counter") { act = "trace_counter"; carg = cid.ToString(Inv); }
                    DoNationAction(act, carg, "Counter started: " + (ci.Label ?? ck) + ".", "Counter refused.");
                }
                HudTheme.Hit(rb, can);
                HudTheme.Tip(rr, (ci.Label ?? ci.Key) + " \u2014 " + (ready ? ((hasCost ? ("cost " + HudTheme.CostLong(ci.Cost)) : "free") + " \u00b7 click USE.") : (ci.Reason ?? "Unavailable.")));
                ry += Px(18f);
            }
            if (counters.Length == 0) ry += Px(2f);

            // RRG / recon / cyber team action row (5 compact buttons)
            int zStrike = -1, zReinf = -1, regId = -1, regAir = -1;
            try
            {
                if (sim != null && sim.State != null && combined)
                {
                    int z0 = cid * 15;
                    for (int zi = z0; zi < z0 + 15 && zi < sim.State.Zones.Count; zi++)
                    {
                        ZoneState z = sim.State.Zones[zi];
                        if (z == null || !z.Established) continue;
                        bool okst = z.State == "Active" || z.State == "Secured" || z.State == "Contested";
                        if (!okst) continue;
                        bool hasRaiders = z.Raiders != null && z.Raiders.Count > 0;
                        if (z.Mode == "Direct" && (zStrike < 0 || (hasRaiders && zStrike == co.CapitalZone))) zStrike = zi;
                        if (z.Mode == "Delegated" && zReinf < 0) zReinf = zi;
                    }
                    if (zStrike < 0 && co != null && co.CapitalZone >= 0) zStrike = co.CapitalZone;
                    for (int ri = cid * 3; ri < cid * 3 + 3 && ri < sim.State.Regions.Count; ri++)
                    {
                        if (sim.State.Regions[ri] != null && sim.State.Regions[ri].Opened) { regId = ri; break; }
                    }
                    regAir = regId;
                }
            }
            catch (Exception) { }
            float by = ry + Px(2f), bg = Px(3f);
            float bw = (rw - 4f * bg) / 5f;
            float bh = Px(19f);
            Rect bTeam = new Rect(rx, by, bw, bh);
            bool canTeam = combined && ct.Teams < ct.Max && GUI.enabled;
            if (HudTheme.Button(bTeam, "TEAM+", canTeam, HudTheme.Cyan)) DoNationAction("recruit_team", cid.ToString(Inv), "Cyber team training started.", "Cyber team refused.");
            HudTheme.Hit(bTeam, canTeam);
            HudTheme.Tip(bTeam, "RECRUIT CYBER TEAM (" + ct.Teams + "/" + ct.Max + ") \u2014 paid from the capital stock" + (ct.TeamLeft > 0.0 ? ("; training " + HudTheme.Num(ct.TeamLeft) + " s left.") : "."));
            Rect bRecon = new Rect(rx + (bw + bg), by, bw, bh);
            bool canRecon = regId >= 0 && GUI.enabled;
            if (HudTheme.Button(bRecon, "RECON", canRecon, HudTheme.Cyan)) DoNationAction("use_recon_flight", cid + "," + (regId >= 0 ? regId : 0), "Strategic Recon Flight launched.", "Recon flight refused.");
            HudTheme.Hit(bRecon, canRecon);
            HudTheme.Tip(bRecon, "STRATEGIC RECON FLIGHT" + (regId >= 0 ? (" over region #" + regId) : " (no opened region)") + " \u2014 requires Rapid Response Wing & fuel; jammed/blackout blocks recon." + (rf.Available ? "" : " Currently unavailable."));
            Rect bStrike = new Rect(rx + 2f * (bw + bg), by, bw, bh);
            bool canStrike = combined && zStrike >= 0 && GUI.enabled;
            if (HudTheme.Button(bStrike, "STRIKE", canStrike, HudTheme.Amber)) DoNationAction("use_rrg", cid + ",strike," + zStrike, "RRG strike launched.", "RRG refused.");
            HudTheme.Hit(bStrike, canStrike);
            HudTheme.Tip(bStrike, "RRG STRIKE \u2014 Direct zone #" + zStrike + " (charges " + rrg.Charges + ", targets raiders; requires Rapid Response Wing).");
            Rect bReinf = new Rect(rx + 3f * (bw + bg), by, bw, bh);
            bool canReinf = combined && zReinf >= 0 && GUI.enabled;
            if (HudTheme.Button(bReinf, "REINF", canReinf, HudTheme.Amber)) DoNationAction("use_rrg", cid + ",reinforce," + zReinf, "RRG reinforce dispatched.", "RRG refused.");
            HudTheme.Hit(bReinf, canReinf);
            HudTheme.Tip(bReinf, "RRG REINFORCE \u2014 Delegated zone #" + zReinf + " (+Guaranteed Pay at the next check).");
            Rect bAir = new Rect(rx + 4f * (bw + bg), by, bw, bh);
            bool canAir = combined && regAir >= 0 && GUI.enabled;
            if (HudTheme.Button(bAir, "AIR", canAir, HudTheme.Amber)) DoNationAction("use_rrg", cid + ",air_cover," + regAir, "RRG air cover active.", "RRG refused.");
            HudTheme.Hit(bAir, canAir);
            HudTheme.Tip(bAir, "RRG AIR COVER \u2014 region #" + regAir + " (denied under comms blackout).");
            ry = by + bh + Px(4f);

            // National Freight queue (up to 2 rows) + builder
            DrawColumnHeader(rx, ry, rw, "NATIONAL FREIGHT", HudTheme.Cyan);
            ry += Px(19f);
            List<FreightCardInfo> fq = snap.FreightCards ?? new List<FreightCardInfo>();
            int shownRows = 0;
            for (int i = 0; i < fq.Count && shownRows < 3; i++)
            {
                FreightCardInfo fc = fq[i];
                if (fc == null) continue;
                Rect rr = new Rect(rx, ry, rw, Px(17f));
                string cinfo = "";
                if (fc.Cargo != null) for (int k = 0; k < 8 && k < fc.Cargo.Length; k++) if (fc.Cargo[k] > 0.01) { cinfo += (cinfo.Length > 0 ? "+" : "") + HudTheme.ResShort[k] + HudTheme.Num(fc.Cargo[k]); }
                string line = "#" + fc.Id + " " + (fc.Status ?? "") + " " + fc.FromZone + "\u2192" + fc.ToZone + " " + cinfo;
                HudTheme.Label(new Rect(rr.x + Px(4f), rr.y, rw - Px(64f), rr.height), HudTheme.Fit(line, HudTheme.Tiny, rw - Px(64f)), HudTheme.Tiny, fc.Status == "Done" ? HudTheme.Muted : (fc.Verified ? HudTheme.Text : HudTheme.Amber));
                if (fc.Status != "Done" && !fc.Verified)
                {
                    Rect vb = new Rect(rr.xMax - Px(56f), rr.y, Px(56f), Px(16f));
                    if (HudTheme.Button(vb, fc.VerifyLeft > 0.0 ? "VERIFYING" : "VERIFY", fc.VerifyLeft <= 0.0 && GUI.enabled, fc.VerifyLeft > 0.0 ? HudTheme.Amber : HudTheme.Cyan, fc.VerifyLeft > 0.0))
                        DoNationAction("verify_freight", cid + "," + fc.Id, "Verifying freight order.", "Verify refused.");
                    HudTheme.Hit(vb, fc.VerifyLeft <= 0.0 && GUI.enabled);
                }
                else HudTheme.LabelR(new Rect(rr.xMax - Px(56f), rr.y, Px(54f), rr.height), fc.Verified ? "VERIFIED" : "UNVERIFIED", HudTheme.LabelCaps10, fc.Verified ? HudTheme.Green : HudTheme.Amber);
                string ftip = "Freight #" + fc.Id + " \u00b7 " + fc.Status + " \u00b7 zone " + fc.FromZone + " \u2192 " + fc.ToZone + " \u00b7 " + HudTheme.Num(fc.TotalCargo) + " cargo \u00b7 " + (fc.Verified ? "verified" : "UNVERIFIED (loss risk / spoofable)");
                if (fc.Status != "Done") ftip += "\ntransit " + HudTheme.Num(fc.TransitLeft) + "/" + HudTheme.Num(fc.TransitTotal) + " s" + (fc.VerifyLeft > 0.0 ? " \u00b7 verify " + HudTheme.Num(fc.VerifyLeft) + " s left" : "");
                HudTheme.Tip(rr, ftip);
                ry += Px(17f);
                shownRows++;
            }
            if (shownRows == 0)
            {
                HudTheme.Label(new Rect(rx + Px(4f), ry, rw, Px(14f)), combined ? "No freight orders \u2014 dispatch from the capital below." : "Combine the country to unlock National Freight.", HudTheme.Tiny, HudTheme.Muted);
                ry += Px(16f);
            }
            if (combined && co != null)
            {
                if (natFromZone < 0 || natFromZone >= cid * 15 || natFromZone >= cid * 15 + 15) natFromZone = co.CapitalZone >= 0 ? co.CapitalZone : cid * 15;
                if (natToZone < 0) { int hub = -1; try { for (int ri = cid * 3; ri < cid * 3 + 3 && ri < sim.State.Regions.Count; ri++) { RegionState rg = sim.State.Regions[ri]; if (rg != null && rg.Opened && rg.HubZone >= 0 && rg.HubZone != co.CapitalZone) { hub = rg.HubZone; break; } } } catch (Exception) { } natToZone = hub >= 0 ? hub : Math.Min(Ids.ZoneCount - 1, cid * 15 + 5); }
            }
            else { if (natFromZone < 0) natFromZone = 0; if (natToZone < 0) natToZone = 5; }
            float qg = Px(3f), qbh = Px(19f), qw = (rw - 3f * qg) / 4f;
            string rkey = (Balance.RESOURCE_KEYS != null && natRes >= 0 && natRes < Balance.RESOURCE_KEYS.Length) ? Balance.RESOURCE_KEYS[natRes] : "food";
            string rshort = (HudTheme.ResShort != null && natRes >= 0 && natRes < HudTheme.ResShort.Length) ? HudTheme.ResShort[natRes] : "FOOD";
            Rect qf = new Rect(rx, ry, qw, qbh);
            if (HudTheme.Button(qf, "FROM #" + natFromZone, GUI.enabled, HudTheme.Cyan)) natFromZone = (natFromZone + 1) % Ids.ZoneCount;
            HudTheme.Tip(qf, "Freight origin zone (click to cycle zones 0.." + (Ids.ZoneCount - 1) + "). Defaults to the national capital.");
            Rect qt = new Rect(rx + (qw + qg), ry, qw, qbh);
            if (HudTheme.Button(qt, "TO #" + natToZone, GUI.enabled, HudTheme.Cyan)) natToZone = (natToZone + 1) % Ids.ZoneCount;
            HudTheme.Tip(qt, "Freight destination zone (click to cycle). Defaults to the region Hub.");
            Rect qr = new Rect(rx + 2f * (qw + qg), ry, qw, qbh);
            if (HudTheme.Button(qr, rshort, GUI.enabled, HudTheme.Cyan)) natRes = (natRes + 1) % 8;
            HudTheme.Tip(qr, "Resource to ship: " + rkey + " (click to cycle all 8 resources).");
            Rect qa = new Rect(rx + 3f * (qw + qg), ry, qw, qbh);
            if (HudTheme.Button(qa, "\u00d7" + HudTheme.Num(natAmt), GUI.enabled, HudTheme.Cyan)) natAmt = natAmt >= 100.0 ? 5.0 : natAmt * 2.0;
            HudTheme.Tip(qa, "Amount to ship (click to cycle \u00d75\u2192" + HudTheme.Num(natAmt * 2.0) + ").");
            ry += qbh + qg;
            float dbw = rw - Px(92f) - qg;
            Rect qd = new Rect(rx, ry, dbw, Px(20f));
            bool canDispatch = combined && GUI.enabled;
            if (HudTheme.Button(qd, "DISPATCH FREIGHT", canDispatch, HudTheme.Green))
                DoNationAction("issue_freight", cid + "," + natFromZone + "," + natToZone + "," + rkey + "," + natAmt.ToString("0.##", Inv), "Freight issued.", "Freight order refused.");
            HudTheme.Hit(qd, canDispatch);
            HudTheme.Tip(qd, combined ? ("issue_freight " + cid + "," + natFromZone + "," + natToZone + "," + rkey + "," + HudTheme.Num(natAmt) + " \u2014 cargo + fuel are paid at dispatch; queue cap 6, in transit cap 2; unverified orders are spoofable.") : "Requires a combined country (National Command).");
            Rect qv = new Rect(rx + dbw + qg, ry, Px(92f), Px(20f));
            bool canVerify = combined && GUI.enabled;
            if (HudTheme.Button(qv, "VERIFY ALL", canVerify, HudTheme.Cyan)) DoNationAction("verify_all", cid.ToString(Inv), "Verify All: unverified orders verified.", "Verify All refused.");
            HudTheme.Hit(qv, canVerify);
            HudTheme.Tip(qv, "VERIFY ALL \u2014 pay parts to clear unverified freight orders (the same counter answers Ghost Orders / order_spoof).");
            ry += Px(22f);
            Rect qauto = new Rect(rx, ry, rw, Px(18f));
            bool autoPaused = co != null && co.AutoLogisticsPaused;
            if (HudTheme.Button(qauto, autoPaused ? "AUTO-LOGISTICS: PAUSED \u2014 click to resume" : "AUTO-LOGISTICS: ON \u2014 click to pause", combined && GUI.enabled, autoPaused ? HudTheme.Amber : HudTheme.Green, autoPaused))
                DoNationAction("pause_auto_logistics", cid + "," + (autoPaused ? "0" : "1"), autoPaused ? "Auto-logistics resumed." : "Auto-logistics paused.", "Auto-logistics toggle refused.");
            HudTheme.Hit(qauto, combined && GUI.enabled);
            HudTheme.Tip(qauto, "pause_auto_logistics \u2014 pause/resume national auto-supply. Auto-supply convoys are always unverified (GDD 7.3), so a spoof attack can hijack them until STAND DOWN AUTO-LOGISTICS is used.");
        }

        void DoGlobalAction(string action, string arg, string okText, string failText)
        {
            lastClick = action + ":" + arg;
            bool ok = controller.HandleHudAction(action, arg);
            string msg = controller.LastActionText;
            if (string.IsNullOrEmpty(msg)) msg = ok ? okText : failText;
            ShowToast(msg, !ok);
            RefreshSnap();
        }

        void DrawGlobeDrawer(Rect c)
        {
            CombineInfo cb = snap.Combine ?? new CombineInfo();
            StrategicSnapshot st = snap.Strategic ?? new StrategicSnapshot();
            int ctid = snap.FocusContinentId; if (ctid < 0 || ctid >= Ids.Continents) ctid = 0;
            ContinentState ct = null;
            try { if (sim != null && sim.State != null && ctid < sim.State.Continents.Count) ct = sim.State.Continents[ctid]; } catch (Exception) { }
            bool contCombined = ct != null && ct.Combined;
            bool globeCombined = st.GlobeCombined;
            float lw = Px(366f), rx = c.x + lw + Px(12f), rw = c.width - lw - Px(12f);
            float lx = c.x, y = c.y;

            // ================= LEFT: continental command, continent projects, continents, global projects
            DrawColumnHeader(lx, y, lw, "CONTINENTAL COMMAND \u2014 " + (snap.ContinentName ?? "").ToUpperInvariant(), HudTheme.Amber);
            y += Px(21f);
            string rd = "Combine readiness: " + (cb.ContinentReadiness ?? "0/2") + (cb.ContinentReady ? " \u2014 READY" : (contCombined ? " \u2014 already combined" : ""));
            HudTheme.Label(new Rect(lx, y, lw - Px(134f), Px(19f)), HudTheme.Fit(rd, HudTheme.Small, lw - Px(134f)), HudTheme.Small, cb.ContinentReady ? HudTheme.Green : HudTheme.Amber);
            Rect rComb = new Rect(lx + lw - Px(126f), y - Px(2f), Px(126f), Px(24f));
            bool canCombine = cb.ContinentReady && !contCombined && GUI.enabled;
            if (HudTheme.Button(rComb, contCombined ? "COMBINED" : "COMBINE CONTINENT", canCombine, contCombined ? HudTheme.Green : HudTheme.Amber, contCombined))
                DoGlobalAction("combine_continent", ctid.ToString(Inv), "Continental command established.", "Combine refused.");
            HudTheme.Hit(rComb, canCombine);
            HudTheme.Tip(rComb, contCombined ? "This continent is already under Continental Command." : ("combine_continent \u2014 research Continental Command Charter (T4) with 2+ combined countries in the continent." + (string.IsNullOrEmpty(cb.ContinentDeniedReason) ? "" : "\nRefused: " + cb.ContinentDeniedReason)));
            y += Px(26f);
            y = DrawConditionList(c, lx, y, lw, cb.ContinentConditions, HudTheme.Amber);
            if (!contCombined && !string.IsNullOrEmpty(cb.ContinentDeniedReason))
            {
                HudTheme.Label(new Rect(lx, y, lw, Px(14f)), HudTheme.Fit("Refused: " + cb.ContinentDeniedReason, HudTheme.Tiny, lw), HudTheme.Tiny, HudTheme.Red);
                y += Px(15f);
            }
            else y += Px(3f);
            DrawColumnHeader(lx, y, lw, "CONTINENT PROJECTS", HudTheme.Cyan);
            y += Px(19f);
            List<ProjectCardInfo> cprojs = snap.ContinentProjectCards ?? new List<ProjectCardInfo>();
            for (int i = 0; i < cprojs.Count && i < 4; i++)
            {
                ProjectCardInfo pc = cprojs[i];
                if (pc == null) continue;
                bool done = pc.State == "done", active = pc.State == "active", avail = pc.State == "available";
                Rect rr = new Rect(lx, y, lw, Px(18f));
                if (HudTheme.IsRepaint && i % 2 == 0) HudTheme.Fill(new Rect(rr.x, rr.y + Px(1f), rr.width, rr.height - Px(2f)), HudTheme.A(HudTheme.BgGlass, 0.55f));
                if (active && HudTheme.IsRepaint) HudTheme.Fill(new Rect(lx, rr.yMax - Px(2f), lw * Mathf.Clamp01((float)pc.Progress), Px(2f)), HudTheme.Amber);
                HudTheme.Label(new Rect(rr.x + Px(4f), rr.y, Px(150f), rr.height), HudTheme.Fit((pc.Name ?? pc.Key ?? "?").ToUpperInvariant(), HudTheme.Tiny, Px(150f)), HudTheme.Tiny, done ? HudTheme.Green : (avail || active ? HudTheme.Text : HudTheme.Muted));
                float subW = lw - Px(158f) - Px(56f);
                string sub = done ? "COMPLETE" : (active ? ("IN PROGRESS " + Mathf.RoundToInt((float)pc.Progress * 100f) + "%") : (avail ? (HudTheme.Num(pc.Secs) + "s " + HudTheme.CostText(pc.Cost)) : pc.DisabledReason));
                HudTheme.Label(new Rect(rr.x + Px(156f), rr.y, subW, rr.height), HudTheme.Fit(sub, HudTheme.Tiny, subW), HudTheme.Tiny, done ? HudTheme.Green : (active ? HudTheme.Amber : (avail ? HudTheme.Green : HudTheme.Muted)));
                Rect rb = new Rect(rr.xMax - Px(52f), rr.y + Px(1f), Px(50f), rr.height - Px(2f));
                if (!done && !active)
                {
                    if (HudTheme.Button(rb, "START", avail && GUI.enabled, HudTheme.Green)) DoGlobalAction("start_continent_project", ctid + "," + pc.Key, "Continental project started.", "Continental project refused.");
                    HudTheme.Hit(rb, avail && GUI.enabled);
                }
                else HudTheme.LabelR(new Rect(rb.x, rb.y, rb.width - Px(2f), rb.height), done ? "BUILT" : "ACTIVE", HudTheme.LabelCaps10, done ? HudTheme.Green : HudTheme.Amber);
                HudTheme.Tip(rr, (pc.Name ?? pc.Key) + " \u2014 " + HudTheme.Num(pc.Secs) + " s \u00b7 " + HudTheme.CostLong(pc.Cost) + (done ? "\nComplete." : (active ? "\nIn progress." : (avail ? "\nClick START (paid from the largest national stockpile in this continent)." : "\n" + pc.DisabledReason))));
                y += Px(18f);
            }
            if (cprojs.Count == 0) { HudTheme.Label(new Rect(lx, y, lw, Px(15f)), "No continental project cards.", HudTheme.Tiny, HudTheme.Muted); y += Px(16f); }
            y += Px(4f);
            DrawColumnHeader(lx, y, lw, "CONTINENTS", HudTheme.Cyan);
            y += Px(19f);
            StrategicContinentInfo[] cts = st.Continents ?? new StrategicContinentInfo[0];
            for (int i = 0; i < cts.Length && i < 3; i++)
            {
                StrategicContinentInfo ci = cts[i];
                if (ci == null) continue;
                Color cc = ci.Combined ? HudTheme.Green : (ci.Opened ? HudTheme.Cyan : HudTheme.Sand);
                string line = (ci.Opened ? "\u25b8 " : "\u00b7 ") + (ci.Name ?? ("Continent " + ci.ContinentId)).ToUpperInvariant() + " \u2014 " + (ci.Combined ? "COMBINED" : (ci.Opened ? "OPENED" : "LOCKED")) + " \u00b7 countries " + ci.CountriesCombined + "/3";
                HudTheme.Label(new Rect(lx, y, lw, Px(16f)), HudTheme.Fit(line, HudTheme.Small, lw), HudTheme.Small, cc);
                y += Px(17f);
            }
            if (cts.Length == 0) { HudTheme.Label(new Rect(lx, y, lw, Px(15f)), "No continent records.", HudTheme.Tiny, HudTheme.Muted); y += Px(16f); }
            y += Px(4f);
            DrawColumnHeader(lx, y, lw, "GLOBAL PROJECTS", HudTheme.Cyan);
            y += Px(19f);
            List<ProjectCardInfo> gprojs = snap.GlobalProjectCards ?? new List<ProjectCardInfo>();
            for (int i = 0; i < gprojs.Count && i < 2; i++)
            {
                ProjectCardInfo pc = gprojs[i];
                if (pc == null) continue;
                bool done = pc.State == "done", active = pc.State == "active", avail = pc.State == "available";
                Rect rr = new Rect(lx, y, lw, Px(19f));
                HudTheme.Label(new Rect(rr.x + Px(4f), rr.y, Px(170f), rr.height), HudTheme.Fit((pc.Name ?? pc.Key ?? "?").ToUpperInvariant(), HudTheme.Tiny, Px(170f)), HudTheme.Tiny, done ? HudTheme.Green : (avail || active ? HudTheme.Text : HudTheme.Muted));
                float subW = lw - Px(178f) - Px(56f);
                string sub = done ? "COMPLETE" : (active ? ("IN PROGRESS " + Mathf.RoundToInt((float)pc.Progress * 100f) + "%") : (avail ? (HudTheme.Num(pc.Secs) + "s " + HudTheme.CostText(pc.Cost)) : pc.DisabledReason));
                HudTheme.Label(new Rect(rr.x + Px(176f), rr.y, subW, rr.height), HudTheme.Fit(sub, HudTheme.Tiny, subW), HudTheme.Tiny, done ? HudTheme.Green : (active ? HudTheme.Amber : (avail ? HudTheme.Green : HudTheme.Muted)));
                Rect rb = new Rect(rr.xMax - Px(52f), rr.y + Px(1f), Px(50f), rr.height - Px(2f));
                if (!done && !active)
                {
                    if (HudTheme.Button(rb, "START", avail && GUI.enabled, HudTheme.Green)) DoGlobalAction("start_global_project", pc.Key, "Global project started.", "Global project refused.");
                    HudTheme.Hit(rb, avail && GUI.enabled);
                }
                else HudTheme.LabelR(new Rect(rb.x, rb.y, rb.width - Px(2f), rb.height), done ? "BUILT" : "ACTIVE", HudTheme.LabelCaps10, done ? HudTheme.Green : HudTheme.Amber);
                HudTheme.Tip(rr, (pc.Name ?? pc.Key) + " \u2014 " + HudTheme.Num(pc.Secs) + " s \u00b7 " + HudTheme.CostLong(pc.Cost) + (done ? "\nComplete." : (active ? "\nIn progress." : (avail ? "\nClick START (paid from the Global Reserve)." : "\n" + pc.DisabledReason))));
                y += Px(19f);
            }

            // ================= RIGHT: global command, global attacks + counters, offensives, reserve & lift
            float ry = c.y;
            DrawColumnHeader(rx, ry, rw, "GLOBAL COMMAND \u2014 GLOBE", HudTheme.Cyan);
            ry += Px(20f);
            string grd = "Combine readiness: " + (cb.GlobeReadiness ?? "0/2") + (cb.GlobeReady ? " \u2014 READY" : (globeCombined ? " \u2014 combined" : ""));
            HudTheme.Label(new Rect(rx, ry, rw - Px(120f), Px(19f)), HudTheme.Fit(grd, HudTheme.Small, rw - Px(120f)), HudTheme.Small, cb.GlobeReady ? HudTheme.Green : HudTheme.Amber);
            Rect rGlobe = new Rect(rx + rw - Px(112f), ry - Px(2f), Px(112f), Px(24f));
            bool canGlobe = cb.GlobeReady && !globeCombined && GUI.enabled;
            if (HudTheme.Button(rGlobe, globeCombined ? "COMBINED" : "COMBINE GLOBE", canGlobe, globeCombined ? HudTheme.Green : HudTheme.Amber, globeCombined))
                DoGlobalAction("combine_globe", "0", "Global command established.", "Combine refused.");
            HudTheme.Hit(rGlobe, canGlobe);
            HudTheme.Tip(rGlobe, globeCombined ? "Global Command is established." : ("combine_globe \u2014 research Global Recovery Mandate (T5) with 2+ combined continents." + (string.IsNullOrEmpty(cb.GlobeDeniedReason) ? "" : "\nRefused: " + cb.GlobeDeniedReason)));
            ry += Px(25f);
            ry = DrawConditionList(c, rx, ry, rw, cb.GlobeConditions, HudTheme.Amber);
            ry += Px(2f);

            List<GlobalAttackCardInfo> cards = snap.GlobalCards ?? new List<GlobalAttackCardInfo>();
            DrawColumnHeader(rx, ry, rw, "GLOBAL ATTACKS (" + cards.Count + ")", cards.Count > 0 ? HudTheme.Red : HudTheme.Cyan);
            ry += Px(18f);
            if (cards.Count == 0) { HudTheme.Label(new Rect(rx + Px(4f), ry, rw, Px(15f)), "No active or telegraphed Directorate global ops.", HudTheme.Tiny, HudTheme.Muted); ry += Px(17f); }
            for (int i = 0; i < cards.Count && i < 2; i++)
            {
                GlobalAttackCardInfo gc = cards[i];
                if (gc == null) continue;
                bool pend = gc.Phase == "pending";
                Rect rr = new Rect(rx, ry, rw, Px(31f));
                HudTheme.Panel(rr, HudTheme.A(HudTheme.BgGlass, 0.75f), HudTheme.A(pend ? HudTheme.Amber : HudTheme.Red, 0.6f), 2);
                string nm = (gc.Name ?? gc.Kind ?? "?").ToUpperInvariant();
                string when = pend ? ("TELEGRAPH " + HudTheme.Num(gc.TelegraphLeft) + " s") : ("LEFT " + HudTheme.Num(gc.Left) + " s");
                HudTheme.Label(new Rect(rr.x + Px(5f), rr.y + Px(1f), rw - Px(130f), Px(14f)), HudTheme.Fit(nm + " \u00b7 " + when, HudTheme.Small, rw - Px(130f)), HudTheme.Small, pend ? HudTheme.Amber : HudTheme.Red);
                HudTheme.Label(new Rect(rr.x + Px(5f), rr.y + Px(15f), rw - Px(130f), Px(13f)), HudTheme.Fit((gc.TargetText ?? "") + (gc.ActiveCounter ? (" \u00b7 counter " + HudTheme.Num(gc.CounterLeft) + " s") : ""), HudTheme.Tiny, rw - Px(130f)), HudTheme.Tiny, gc.ActiveCounter ? HudTheme.Green : HudTheme.Muted);
                string ck = gc.CounterKey ?? "";
                if (ck.Length > 0)
                {
                    Rect rb = new Rect(rr.xMax - Px(126f), rr.y + Px(4f), Px(122f), Px(21f));
                    bool can = gc.CounterEnabled && GUI.enabled;
                    string bl = gc.ActiveCounter ? ("COUNTER " + HudTheme.Num(gc.CounterLeft) + "s") : (gc.CounterLabel ?? ck).ToUpperInvariant();
                    if (HudTheme.Button(rb, bl, can, gc.ActiveCounter ? HudTheme.Green : HudTheme.Cyan, gc.ActiveCounter))
                    {
                        string act = ck, carg = "0";
                        int tgtCountry = -1, tgtRegion = -1, tgtZone = -1;
                        try
                        {
                            if (sim != null && sim.State != null && sim.State.Globe != null)
                            {
                                GlobeState gg = sim.State.Globe;
                                if (pend && gg.Pending != null && gg.Pending.Id == gc.Id) { tgtCountry = gg.Pending.Country; tgtRegion = gg.Pending.Region; tgtZone = gg.Pending.Zone; }
                                for (int ai = 0; ai < gg.Active.Count; ai++) if (gg.Active[ai] != null && gg.Active[ai].Id == gc.Id) { tgtCountry = gg.Active[ai].Country; tgtRegion = gg.Active[ai].Region; tgtZone = gg.Active[ai].Zone; }
                            }
                        }
                        catch (Exception) { }
                        if (ck == "expose_network") { act = "expose_network"; carg = (tgtRegion >= 0 ? tgtRegion : 0) + "," + (tgtZone >= 0 ? tgtZone : 0); }
                        else if (ck == "break_blockade") { act = "break_blockade"; carg = (tgtCountry >= 0 ? tgtCountry : 0).ToString(Inv); }
                        else if (ck == "audit_corridors") { act = "audit_corridors"; carg = (tgtCountry >= 0 ? tgtCountry : 0).ToString(Inv); }
                        else if (ck == "ground_relay_fallback") { act = "ground_relay_fallback"; carg = "0"; }
                        else if (ck == "emergency_broadcast") { act = "cyber_counter"; carg = (tgtCountry >= 0 ? tgtCountry : 0) + ",emergency_broadcast"; }
                        DoGlobalAction(act, carg, "Counter started: " + bl + ".", "Counter refused.");
                    }
                    HudTheme.Hit(rb, can);
                    HudTheme.Tip(rb, (gc.CounterLabel ?? ck) + " \u2014 " + (gc.ActiveCounter ? "channel in progress (" + HudTheme.Num(gc.CounterLeft) + " s left)." : (gc.CounterEnabled ? "click to start the counter." : (gc.CounterReason ?? "unavailable"))));
                }
                HudTheme.Tip(rr, nm + " \u2014 " + (gc.TargetText ?? "") + (pend ? ("\nTelegraph: " + HudTheme.Num(gc.TelegraphLeft) + "/" + HudTheme.Num(gc.TelegraphTotal) + " s") : ("\nLeft " + HudTheme.Num(gc.Left) + "/" + HudTheme.Num(gc.Duration) + " s")));
                ry += Px(33f);
            }
            if (cards.Count > 2) { HudTheme.Label(new Rect(rx + Px(4f), ry, rw, Px(12f)), "+" + (cards.Count - 2) + " more active global attacks", HudTheme.Tiny, HudTheme.Muted); ry += Px(13f); }
            float hg = Px(3f), hbw = (rw - hg) * 0.5f;
            Rect bJtf = new Rect(rx, ry, hbw, Px(20f));
            bool canJtf = globeCombined && GUI.enabled;
            if (HudTheme.Button(bJtf, "JTF OFFENSIVE", canJtf, HudTheme.Cyan)) DoGlobalAction("launch_jtf", "-1", "Joint Task Force Offensive launched.", "JTF offensive refused.");
            HudTheme.Hit(bJtf, canJtf);
            HudTheme.Tip(bJtf, "launch_jtf \u2014 L>=3 + continental_charter + free TF slot + cooldown 180 s; paid from the largest national stockpile (fuel 30 / ammo 60 / pers 15); 360 s -> Rogue Capacity \u221212.");
            Rect bSw = new Rect(rx + hbw + hg, ry, hbw, Px(20f));
            bool canSw = globeCombined && GUI.enabled;
            if (HudTheme.Button(bSw, "OPERATION STILL WATER", canSw, HudTheme.Amber)) DoGlobalAction("launch_still_water", "0", "Operation Still Water launched.", "Still Water refused.");
            HudTheme.Hit(bSw, canSw);
            HudTheme.Tip(bSw, "launch_still_water \u2014 L=4 + global_mandate + Reserve fuel 60 / ammo 120 / pers 40; 540 s -> Rogue Capacity \u221220.");
            ry += Px(23f);

            DrawColumnHeader(rx, ry, rw, "GLOBAL RESERVE & LIFT", HudTheme.Cyan);
            ry += Px(18f);
            double[] res = st.Reserve ?? new double[8];
            HudTheme.Label(new Rect(rx, ry, rw, Px(14f)), HudTheme.Fit("Reserve: food " + HudTheme.Num(res[0]) + " \u00b7 fuel " + HudTheme.Num(res[4]) + " \u00b7 ammo " + HudTheme.Num(res[5]) + " \u00b7 parts " + HudTheme.Num(res[6]) + " \u00b7 pers " + HudTheme.Num(res[7]), HudTheme.Tiny, rw), HudTheme.Tiny, globeCombined ? HudTheme.Text : HudTheme.Muted);
            ry += Px(15f);
            float lq = Px(3f), lw2 = (rw - 3f * lq) / 4f, lbh = Px(19f);
            string lrkey = (Balance.RESOURCE_KEYS != null && globLiftRes >= 0 && globLiftRes < Balance.RESOURCE_KEYS.Length) ? Balance.RESOURCE_KEYS[globLiftRes] : "food";
            string lrshort = (HudTheme.ResShort != null && globLiftRes >= 0 && globLiftRes < HudTheme.ResShort.Length) ? HudTheme.ResShort[globLiftRes] : "FOOD";
            Rect lc = new Rect(rx, ry, lw2, lbh);
            if (HudTheme.Button(lc, "CTY #" + globLiftCountry, GUI.enabled, HudTheme.Cyan)) globLiftCountry = (globLiftCountry + 1) % Ids.CountryCount;
            HudTheme.Tip(lc, "Global Lift source country (click to cycle 0.." + (Ids.CountryCount - 1) + "). Cargo + fuel are paid from its national capital stock.");
            Rect lres = new Rect(rx + lw2 + lq, ry, lw2, lbh);
            if (HudTheme.Button(lres, lrshort, GUI.enabled, HudTheme.Cyan)) globLiftRes = (globLiftRes + 1) % 8;
            HudTheme.Tip(lres, "Lift cargo resource: " + lrkey + " (click to cycle all 8).");
            Rect lam = new Rect(rx + 2f * (lw2 + lq), ry, lw2, lbh);
            if (HudTheme.Button(lam, "\u00d7" + HudTheme.Num(globLiftAmt), GUI.enabled, HudTheme.Cyan)) globLiftAmt = globLiftAmt >= 100.0 ? 5.0 : globLiftAmt * 2.0;
            HudTheme.Tip(lam, "Lift cargo amount (click to cycle 5/10/20/40/80/100+).");
            Rect lgo = new Rect(rx + 3f * (lw2 + lq), ry, lw2, lbh);
            bool canLift = globeCombined && GUI.enabled;
            if (HudTheme.Button(lgo, "ISSUE LIFT", canLift, HudTheme.Green)) DoGlobalAction("issue_lift", globLiftCountry + "," + lrkey + "," + globLiftAmt.ToString("0.##", Inv), "Global Lift dispatched.", "Global Lift refused.");
            HudTheme.Hit(lgo, canLift);
            HudTheme.Tip(lgo, globeCombined ? ("issue_lift " + globLiftCountry + "," + lrkey + "," + HudTheme.Num(globLiftAmt) + " \u2014 requires L=4 + combined country + alive natcap; paused by blockade/orbital; queue cap 6; arrives in the Global Reserve (caps goods " + HudTheme.Num(Balance.GOODS_CAP_RESERVE) + " / pers " + HudTheme.Num(Balance.PERS_CAP_RESERVE) + ", overflow lost).") : "Requires Global Command.");
            ry += lbh + Px(3f);
            List<LiftCardInfo> lcards = snap.LiftCards ?? new List<LiftCardInfo>();
            for (int i = 0; i < lcards.Count && i < 2; i++)
            {
                LiftCardInfo lc2 = lcards[i];
                if (lc2 == null) continue;
                string cinfo = "";
                if (lc2.Cargo != null) for (int k = 0; k < 8 && k < lc2.Cargo.Length; k++) if (lc2.Cargo[k] > 0.01) { cinfo += (cinfo.Length > 0 ? "+" : "") + HudTheme.ResShort[k] + HudTheme.Num(lc2.Cargo[k]); }
                Rect rr = new Rect(rx, ry, rw, Px(15f));
                HudTheme.Label(new Rect(rr.x + Px(4f), rr.y, rw - Px(8f), rr.height), HudTheme.Fit("LIFT #" + lc2.Id + " " + (lc2.Status ?? "") + " \u00b7 cty " + lc2.Country + " \u00b7 " + cinfo + " \u00b7 " + HudTheme.Num(lc2.TransitLeft) + "/" + HudTheme.Num(lc2.TransitTotal) + " s", HudTheme.Tiny, rw - Px(8f)), HudTheme.Tiny, HudTheme.Text);
                HudTheme.Tip(rr, "Global Lift #" + lc2.Id + " from country " + lc2.Country + " \u00b7 " + cinfo + " \u00b7 " + (lc2.Status ?? "") + " \u00b7 transit " + HudTheme.Num(lc2.TransitLeft) + "/" + HudTheme.Num(lc2.TransitTotal) + " s");
                ry += Px(15f);
            }
            if (lcards.Count == 0) HudTheme.Label(new Rect(rx + Px(4f), ry, rw, Px(13f)), "No Global Lift in transit.", HudTheme.Tiny, HudTheme.Muted);
        }

        void DrawIntelDrawer(Rect c)
        {
            float colW = (c.width - Px(16f)) * 0.5f;
            float lx = c.x, rx = c.x + colW + Px(16f);
            float y = c.y;
            DrawColumnHeader(lx, y, colW, "REGIONAL INTEL \u2014 " + (snap.RegionName ?? "").ToUpperInvariant(), HudTheme.Amber);
            y += Px(21f);
            string[] rows = new string[]
            {
                "Intel pool: " + HudTheme.Num(snap.Intel) + " (region " + snap.RegionName + ")",
                "Interdiction: " + HudTheme.Num(snap.Interdiction) + " (Phase 3 convoy corridors)",
                "Cyber threat " + HudTheme.Num(snap.CyberThreat) + " / defence " + HudTheme.Num(snap.CyberDefence),
                "Rogue tier T" + snap.RogueTier + " \u00b7 escalation " + HudTheme.Num(snap.Escalation) + " / " + HudTheme.Num(snap.EscalationTarget),
                "Deterrence " + HudTheme.Num(snap.Deterrence) + " \u00b7 rogue capacity " + HudTheme.Num(snap.RogueCapacity),
                "GRI " + HudTheme.Num(snap.Gri) + " \u00b7 combined continents " + snap.CombinedContinentsCount
            };
            for (int i = 0; i < rows.Length; i++)
            {
                HudTheme.Label(new Rect(lx, y, colW, Px(17f)), HudTheme.Fit(rows[i], HudTheme.Small, Px(colW)), HudTheme.Small, i < 2 ? HudTheme.Text : HudTheme.Muted);
                y += Px(19f);
            }
            y += Px(6f);
            HudTheme.Label(new Rect(lx, y, colW, Px(64f)),
                "Detailed intel reports (ambush estimates, rogue attack targets, hidden coup suspicion, pending global attacks and telegraph timers) arrive with the Regional, National and Global layers. Intel income and recon missions are spent from this pool.",
                HudTheme.SmallWrap, HudTheme.Muted);

            List<AlertItem> alerts = snap.Alerts ?? new List<AlertItem>();
            y = c.y;
            DrawColumnHeader(rx, y, colW, "ALERT STACK (" + alerts.Count + ")", HudTheme.Cyan);
            y += Px(21f);
            if (alerts.Count == 0) HudTheme.Label(new Rect(rx, y, colW, Px(16f)), "All quiet \u2014 no active alerts.", HudTheme.Small, HudTheme.Muted);
            for (int i = 0; i < alerts.Count && i < 11; i++)
            {
                AlertItem a = alerts[i];
                Color sc = SeverityColor(a.Severity);
                Rect rr = new Rect(rx, y, colW, Px(18f));
                if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(rr.x, rr.y + Px(4f), Px(3f), Px(10f)), sc);
                HudTheme.Label(new Rect(rr.x + Px(8f), rr.y, rr.width - Px(10f), rr.height), HudTheme.Fit((a.Severity ?? "info").ToUpperInvariant() + "  " + (a.Text ?? ""), HudTheme.Small, rr.width - Px(10f)), HudTheme.Small, sc == HudTheme.Muted ? HudTheme.Text : HudTheme.Mix(HudTheme.Text, sc, 0.45f));
                HudTheme.Tip(rr, (a.Text ?? "") + "\nSeverity: " + a.Severity + " \u00b7 priority " + a.Priority);
                y += Px(19f);
            }
            if (alerts.Count > 11) HudTheme.Label(new Rect(rx, y, colW, Px(14f)), "+" + (alerts.Count - 11) + " more alerts", HudTheme.Tiny, HudTheme.Muted);
        }

        void DrawObjectivesDrawer(Rect c)
        {
            List<ObjectiveItem> objs = snap.Objectives ?? new List<ObjectiveItem>();
            CombineInfo cb = snap.Combine ?? new CombineInfo();
            float y = c.y;
            if (objs.Count == 0) HudTheme.Label(new Rect(c.x, y, c.width, Px(16f)), "No objectives reported.", HudTheme.Small, HudTheme.Muted);
            float rowH = Px(19f);
            int maxRows = (int)((c.height - Px(52f)) / rowH);
            if (maxRows < 4) maxRows = 4;
            for (int i = 0; i < objs.Count && i < maxRows; i++)
            {
                ObjectiveItem o = objs[i];
                Rect rr = new Rect(c.x, y, c.width, rowH);
                if (HudTheme.IsRepaint && i % 2 == 0) HudTheme.Fill(rr, HudTheme.A(HudTheme.BgGlass, 0.5f));
                Color mc = o.Done ? HudTheme.Green : (o.Active ? HudTheme.Amber : HudTheme.Muted);
                HudTheme.Label(new Rect(rr.x + Px(6f), rr.y, Px(26f), rr.height), o.Done ? "[x]" : (o.Active ? "[>]" : "[ ]"), HudTheme.Small, mc);
                HudTheme.Label(new Rect(rr.x + Px(32f), rr.y, rr.width - Px(110f), rr.height), HudTheme.Fit(o.Text ?? "", HudTheme.Small, rr.width - Px(110f)), HudTheme.Small, o.Done ? HudTheme.Muted : (o.Active ? HudTheme.Text : HudTheme.Sand));
                HudTheme.LabelR(new Rect(rr.xMax - Px(76f), rr.y, Px(70f), rr.height), o.Done ? "DONE" : (o.Active ? "ACTIVE" : "PENDING"), HudTheme.LabelCaps10, mc);
                HudTheme.Tip(rr, "OBJECTIVE " + (o.Index + 1) + " \u2014 " + (o.Text ?? "") + "\n" + (o.Done ? "Completed." : (o.Active ? "Active now." : "Pending.")));
                y += rowH;
            }
            if (objs.Count > maxRows) HudTheme.Label(new Rect(c.x + Px(6f), c.yMax - Px(34f), c.width - Px(12f), Px(14f)), "+" + (objs.Count - maxRows) + " more objectives (combine checklist items) \u2014 see REGION (K) / NATION (J) / GLOBE (V).", HudTheme.Tiny, HudTheme.Muted);
            Rect foot = new Rect(c.x, c.yMax - Px(20f), c.width, Px(18f));
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(foot.x, foot.y, foot.width, Px(1f)), HudTheme.A(HudTheme.Border, 0.8f));
            HudTheme.Label(new Rect(foot.x + Px(4f), foot.y + Px(2f), foot.width - Px(8f), Px(16f)),
                "Region combine readiness: " + (cb.RegionReadiness ?? "0/3") + (cb.RegionReady ? " \u2014 READY" : "") + "   \u00b7   Country " + (cb.CountryReadiness ?? "0/3") + "   \u00b7   Continent " + (cb.ContinentReadiness ?? "0/2") + "   \u00b7   Globe " + (cb.GlobeReadiness ?? "0/2"),
                HudTheme.Tiny, HudTheme.Amber);
        }

        void DrawLogDrawer(Rect c)
        {
            List<LogEntry> log = sim.State.Log ?? new List<LogEntry>();
            float rowsArea = c.height - Px(26f);
            float rowH = Px(16f);
            int vis = Mathf.Max(1, (int)(rowsArea / rowH));
            int total = log.Count;
            int maxTop = Mathf.Max(0, total - vis);
            if (logTop < 0) logTop = maxTop;
            if (logTop < 0) logTop = 0;
            if (logTop > maxTop) logTop = maxTop;

            // header controls
            Rect rNew = new Rect(c.x, c.y, Px(64f), Px(22f));
            Rect rOld = new Rect(c.x + Px(68f), c.y, Px(64f), Px(22f));
            if (HudTheme.Button(rNew, "NEWER", logTop < maxTop, HudTheme.Cyan)) { logTop = Mathf.Max(0, logTop - vis); lastClick = "log:newer"; }
            HudTheme.Tip(rNew, "Scroll toward the newest entries.");
            if (HudTheme.Button(rOld, "OLDER", logTop > 0, HudTheme.Cyan)) { logTop = Mathf.Max(0, logTop - Mathf.Max(1, vis / 2)); logTop = Mathf.Max(0, logTop); lastClick = "log:older"; }
            HudTheme.Tip(rOld, "Scroll toward older entries.");
            string range = total == 0 ? "no entries" : ("showing " + (logTop + 1) + "\u2013" + Mathf.Min(total, logTop + vis) + " of " + total);
            HudTheme.LabelR(new Rect(c.x + Px(140f), c.y, c.width - Px(144f), Px(22f)), range + "  \u00b7  wheel over the list scrolls  \u00b7  red=red  warn=amber  signal=cyan  info=muted", HudTheme.Tiny, HudTheme.Muted);
            float ly = c.y + Px(26f);
            Rect list = new Rect(c.x, ly, c.width, rowsArea);
            Block(list);
            if (HudTheme.IsRepaint) HudTheme.Fill(list, HudTheme.A(HudTheme.BgGlass, 0.65f));
            if (total == 0)
            {
                HudTheme.Label(new Rect(list.x + Px(8f), ly + Px(4f), list.width - Px(16f), rowH), "No log entries yet.", HudTheme.Small, HudTheme.Muted);
            }
            else
            {
                for (int r = 0; r < vis && logTop + r < total; r++)
                {
                    LogEntry le = log[logTop + r];
                    Color kc = KindColor(le.Kind);
                    float yy = ly + r * rowH;
                    Rect rr = new Rect(list.x, yy, list.width, rowH);
                    if (HudTheme.IsRepaint && r % 2 == 0) HudTheme.Fill(rr, new Color(1f, 1f, 1f, 0.025f));
                    HudTheme.Label(new Rect(rr.x + Px(6f), rr.y, Px(52f), rr.height), LogTime(le.Tick), HudTheme.Tiny, HudTheme.Muted);
                    string ktag = (le.Kind ?? "info").ToUpperInvariant();
                    HudTheme.Label(new Rect(rr.x + Px(60f), rr.y, Px(46f), rr.height), ktag, HudTheme.LabelCaps10, kc);
                    HudTheme.Label(new Rect(rr.x + Px(108f), rr.y, rr.width - Px(114f), rr.height), le.Text ?? "", HudTheme.LogSt, kc == HudTheme.Muted ? HudTheme.Text : HudTheme.Mix(HudTheme.Text, kc, 0.35f));
                    HudTheme.Tip(rr, "[" + ktag + "] " + LogTime(le.Tick) + " \u2014 " + (le.Text ?? "") + (le.ZoneId >= 0 ? ("\nZone #" + le.ZoneId) : ""));
                }
            }
            Event e = Event.current;
            if (e != null && e.type == EventType.ScrollWheel && list.Contains(e.mousePosition))
            {
                logTop = Mathf.Clamp(logTop + (e.delta.y > 0f ? 3 : -3), 0, maxTop);
                e.Use();
            }
        }

        static string LogTime(long tick)
        {
            double t = tick * RecoverySim.DT;
            int totalMin = Balance.START_TIME_MIN + (int)Math.Floor(t * Balance.GAME_MIN_PER_SEC + 1e-9);
            int day = totalMin / Balance.DAY_MIN + 1;
            int mod = totalMin % Balance.DAY_MIN; if (mod < 0) mod += Balance.DAY_MIN;
            return "D" + day + " " + (mod / 60).ToString("00", Inv) + ":" + (mod % 60).ToString("00", Inv);
        }

        // ================================================================ EVENT MODAL (centred, freezes sim)
        void DrawEventModal()
        {
            Rect dim = new Rect(0f, 0f, Screen.width, Screen.height);
            Block(dim);
            HudTheme.Tip(dim, "");
            if (HudTheme.IsRepaint) HudTheme.Fill(dim, HudTheme.Dim);
            ModalState m = controller.FirstEventModal();
            if (m == null)
            {
                if (sim != null && sim.State != null && sim.State.Globe != null && sim.State.Globe.WmdPending)
                {
                    DrawWmdModal();
                    return;
                }
                float gw = 580f, gh = 220f, gx = (RefW - gw) * 0.5f, gy = (RefH - gh) * 0.5f - 10f;
                Rect gp = HudTheme.R(gx, gy, gw, gh);
                Block(gp);
                HudTheme.Panel(gp, HudTheme.A(HudTheme.BgRaised, 0.98f), HudTheme.Red, 4);
                HudTheme.Tip(gp, "");
                HudTheme.Label(HudTheme.R(gx + 24f, gy + 18f, gw - 48f, 28f), "DECISION PENDING", HudTheme.ModalTitle, HudTheme.Amber);
                HudTheme.Label(HudTheme.R(gx + 24f, gy + 58f, gw - 48f, 20f), "A blocking decision is pending.", HudTheme.BodyLg, HudTheme.Text);
                HudTheme.Label(HudTheme.R(gx + 24f, gy + 86f, gw - 48f, 90f),
                    "The simulation is frozen until this modal is resolved. (Local events are resolved from this panel; the Directorate Strategic Ultimatum is resolved with Defy / Ceasefire / Counterforce Strike.)",
                    HudTheme.SmallWrap, HudTheme.Muted);
                return;
            }
            EventDef ev = T.Event(m.K);
            string title = ev != null && !string.IsNullOrEmpty(ev.Title) ? ev.Title : ("Event k=" + m.K);
            string body = ev != null ? (ev.Body ?? "") : "A local event needs your decision.";
            string c0 = ev != null && !string.IsNullOrEmpty(ev.Choice0) ? ev.Choice0 : "Accept";
            string c1 = ev != null && !string.IsNullOrEmpty(ev.Choice1) ? ev.Choice1 : "Decline";
            string e0 = ev != null && !string.IsNullOrEmpty(ev.Effect0) ? ev.Effect0 : "apply the event effect";
            string e1 = ev != null && !string.IsNullOrEmpty(ev.Effect1) ? ev.Effect1 : "nothing";
            string req = "";
            if (ev != null && ev.Require0 != null)
            {
                bool hasReq = false; double[] need = new double[8];
                for (int k = 0; k < 8; k++) if (ev.Require0[k] > 1e-9) { hasReq = true; need[k] = ev.Require0[k]; }
                if (hasReq)
                {
                    bool short0 = false; string shortTxt = "";
                    for (int k = 0; k < 8; k++)
                    {
                        if (need[k] <= 1e-9) continue;
                        double have = snap.Stock != null && k < snap.Stock.Length ? snap.Stock[k] : 0.0;
                        if (have + 1e-9 < need[k]) { short0 = true; shortTxt += (shortTxt.Length > 0 ? ", " : "") + HudTheme.ResNames[k] + " " + HudTheme.Num(have) + "/" + HudTheme.Num(need[k]); }
                    }
                    req = "Needs " + HudTheme.CostLong(need) + " \u2014 " + (short0 ? ("SHORT: " + shortTxt) : "available");
                }
            }

            float pw = 640f, ph = 348f;
            float px = (RefW - pw) * 0.5f, py = (RefH - ph) * 0.5f - 8f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Tip(p, "");
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.98f), HudTheme.Amber, 4);
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Amber);
                HudTheme.Fill(new Rect(p.x + Px(24f), p.y + Px(74f), p.width - Px(48f), Px(1f)), HudTheme.A(HudTheme.Border, 0.9f));
            }
            float ix = px + 24f, iw = pw - 48f;
            int modals = sim.State.Modals != null ? sim.State.Modals.Count : 0;
            HudTheme.Label(HudTheme.R(ix, py + 14f, iw, 16f), "LOCAL EVENT  \u00b7  " + (snap.ZoneName ?? "").ToUpperInvariant() + "  \u00b7  " + (snap.ClockText ?? "") + (modals > 1 ? ("  \u00b7  +" + (modals - 1) + " MORE QUEUED") : ""), HudTheme.LabelCaps10, HudTheme.Muted);
            HudTheme.Label(HudTheme.R(ix, py + 34f, iw, 34f), title.ToUpperInvariant(), HudTheme.ModalTitle, HudTheme.Amber);
            HudTheme.Label(HudTheme.R(ix, py + 84f, iw, 46f), body, HudTheme.BodyLgWrap, HudTheme.Text);
            // effects
            HudTheme.Label(HudTheme.R(ix, py + 138f, iw, 16f), "A \u00b7 " + c0.ToUpperInvariant() + "  \u2014  " + e0 + (req.Length > 0 ? "   (" + req + ")" : ""), HudTheme.Small, req.IndexOf("SHORT", StringComparison.Ordinal) >= 0 ? HudTheme.Amber : HudTheme.Green);
            HudTheme.Label(HudTheme.R(ix, py + 164f, iw, 16f), "B \u00b7 " + c1.ToUpperInvariant() + "  \u2014  " + e1, HudTheme.Small, HudTheme.Muted);
            float bw = (iw - 12f) * 0.5f;
            Rect bA = HudTheme.R(ix, py + ph - 78f, bw, 36f);
            Rect bB = HudTheme.R(ix + bw + 12f, py + ph - 78f, bw, 36f);
            if (HudTheme.Button(bA, "A \u2014 " + c0.ToUpperInvariant(), true, HudTheme.Green))
            {
                lastClick = "event:" + m.K + ":0";
                bool ok = controller.HandleHudAction("event_choice", 0);
                ShowToast(controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Tip(bA, "Choose A: " + c0 + " \u2014 " + e0 + (req.Length > 0 ? "\n" + req : "") + "\nHotkey: A / 1");
            if (HudTheme.Button(bB, "B \u2014 " + c1.ToUpperInvariant(), true, HudTheme.Muted))
            {
                lastClick = "event:" + m.K + ":1";
                bool ok = controller.HandleHudAction("event_choice", 1);
                ShowToast(controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Tip(bB, "Choose B: " + c1 + " \u2014 " + e1 + "\nHotkey: B / 2");
            HudTheme.LabelC(HudTheme.R(ix, py + ph - 34f, iw, 18f), "SIMULATION FROZEN \u2014 choose A or B to resume the campaign clock.", HudTheme.Tiny, HudTheme.Sand);
            // keyboard: A/1 -> choice 0, B/2 -> choice 1
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown && GUI.enabled)
            {
                if (e.keyCode == KeyCode.Alpha1 || e.keyCode == KeyCode.A)
                {
                    lastClick = "event:" + m.K + ":0";
                    bool ok = controller.HandleHudAction("event_choice", 0);
                    ShowToast(controller.LastActionText, !ok);
                    e.Use(); RefreshSnap();
                }
                else if (e.keyCode == KeyCode.Alpha2 || e.keyCode == KeyCode.B)
                {
                    lastClick = "event:" + m.K + ":1";
                    bool ok = controller.HandleHudAction("event_choice", 1);
                    ShowToast(controller.LastActionText, !ok);
                    e.Use(); RefreshSnap();
                }
            }
        }

        // ================================================================ PAUSE MENU
        void DrawPauseMenu()
        {
            Rect dim = new Rect(0f, 0f, Screen.width, Screen.height);
            Block(dim);
            HudTheme.Tip(dim, "");
            if (HudTheme.IsRepaint) HudTheme.Fill(dim, HudTheme.Dim);

            float pw = 380f, ph = 372f;
            float px = (RefW - pw) * 0.5f, py = (RefH - ph) * 0.5f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Tip(p, "");
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.98f), HudTheme.Amber, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Amber);
            HudTheme.LabelC(HudTheme.R(px, py + 20f, pw, 30f), "PAUSED", HudTheme.ModalTitle, HudTheme.Amber);
            HudTheme.LabelC(HudTheme.R(px, py + 52f, pw, 16f), "Simulation paused \u2014 camera stays live", HudTheme.Small, HudTheme.Muted);

            float bx = px + 40f, bw = pw - 80f, bh = 34f, gap = 8f, by = py + 84f;
            Rect bResume = HudTheme.R(bx, by, bw, bh);
            if (HudTheme.Button(bResume, "RESUME", true, HudTheme.Green, true)) { lastClick = "resume"; ResumeFromPause(); }
            HudTheme.Tip(bResume, "Resume the simulation (Esc / Space).");
            by += bh + gap;
            Rect bSave = HudTheme.R(bx, by, bw, bh);
            if (HudTheme.Button(bSave, "SAVE \u2014 MANUAL SLOT", true, HudTheme.Cyan)) { lastClick = "save_manual"; controller.HandleHudAction("save", "manual"); }
            HudTheme.Tip(bSave, "Save the campaign to the manual slot (JSON, schema v1, atomic write).\n" + controller.SaveDir);
            by += bh + gap;
            Rect bLoad = HudTheme.R(bx, by, bw, bh);
            if (HudTheme.Button(bLoad, "LOAD \u2014 MANUAL SLOT", true, HudTheme.Cyan))
            {
                lastClick = "load_manual";
                bool ok = controller.HandleHudAction("load", "manual");
                if (ok) pauseOpen = false;
                RefreshSnap();
            }
            HudTheme.Tip(bLoad, "Load the manual save slot. Missing file shows \"No save file found.\"; corrupt files show \"Save file unreadable.\".");
            by += bh + gap;
            Rect bCtl = HudTheme.R(bx, by, bw, bh);
            if (HudTheme.Button(bCtl, "CONTROLS (F1)", true, HudTheme.Amber)) { lastClick = "controls"; controlsOpen = true; }
            HudTheme.Tip(bCtl, "Open the Controls & Shortcuts overlay (F1).");
            by += bh + 12f;
            HudTheme.LabelC(HudTheme.R(bx, by, bw, 30f), "Esc resumes \u00b7 Space resumes\nSave folder: " + HudTheme.Fit(controller.SaveDir, HudTheme.Tiny, Px(bw)), HudTheme.TinyWrap, HudTheme.Muted);
        }

        // ================================================================ CONTROLS OVERLAY (F1)
        static readonly string[,] ControlsLeft = new string[,]
        {
            { "W A S D / Arrows", "Pan camera in ground plane (Shift \u00d72.5; speed 0.85 \u00d7 zoom_d)" },
            { "Mouse wheel", "Zoom 0.88\u00d7 in / 1.136\u00d7 out per notch (d 2 \u2026 2000)" },
            { "[ / ] (hold)", "Zoom out / in (1.6 notches per 0.1 s)" },
            { "Q / E", "Orbit yaw left / right (60\u00b0/s)" },
            { "R / F", "Tilt pitch down / up (35\u00b0/s, clamp 30\u201375\u00b0)" },
            { "RMB drag", "Orbit yaw + pitch (0.25\u00b0/px; \u2264 6 px = right-click)" },
            { "Middle drag", "Pan \u2014 grab the world (1 px = world units)" },
            { "P", "Toggle orthographic \u2194 perspective (38\u00b0 FOV)" },
            { "Home", "Reset view: core/node centre, yaw 0, pitch 52\u00b0, tier fit" },
            { "C", "Centre on selection (HQ \u2192 Camp \u2192 hub \u2192 capital)" },
            { "Enter / Backspace", "Descend / ascend one command tier" }
        };
        static readonly string[,] ControlsRight = new string[,]
        {
            { "LMB", "Select own unit \u00b7 inspect building, site or raider" },
            { "Shift + LMB", "Add / toggle selection" },
            { "RMB", "Smart order: attack \u00b7 repair \u00b7 haul \u00b7 recover \u00b7 restore \u00b7 deliver \u00b7 move" },
            { "1\u20139 / Ctrl+1\u20139", "Recall / assign control group" },
            { "X", "Stop selected units" },
            { "Space", "Pause / resume the simulation" },
            { "Tab", "Cycle speed 1\u00d7 \u2192 2\u00d7 \u2192 4\u00d7" },
            { "B L U T K J V I O H", "Drawers: Build, Logistics, Units, Tech, Region, Nation, Globe, Intel, Objectives, Log" },
            { "A / B or 1 / 2", "Event modal: choose option A or B" },
            { "Esc", "Close drawer / overlay \u00b7 cancel build or order \u00b7 pause menu" },
            { "F1", "Toggle this Controls & Shortcuts overlay" }
        };

        void DrawControlsOverlay()
        {
            Rect dim = new Rect(0f, 0f, Screen.width, Screen.height);
            Block(dim);
            HudTheme.Tip(dim, "");
            if (HudTheme.IsRepaint) HudTheme.Fill(dim, HudTheme.A(HudTheme.Hex("#050806", 1f), 0.72f));

            float pw = 860f, ph = 640f;
            float px = (RefW - pw) * 0.5f, py = (RefH - ph) * 0.5f - 12f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Tip(p, "");
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.985f), HudTheme.Amber, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Amber);
            HudTheme.Label(HudTheme.R(px + 24f, py + 14f, pw - 48f, 28f), "CONTROLS & SHORTCUTS", HudTheme.ModalTitle, HudTheme.Amber);
            HudTheme.Label(HudTheme.R(px + 24f, py + 42f, pw - 48f, 16f), "Camera \u00b7 Selection & orders \u00b7 Drawers \u00b7 Simulation \u2014 GDD \u00a710.3 / \u00a711", HudTheme.Tiny, HudTheme.Muted);

            float colW = (pw - 48f - 20f) * 0.5f;
            float ly = py + 72f;
            float rowH = 27f;
            for (int i = 0; i < ControlsLeft.GetLength(0); i++)
            {
                Rect kc = HudTheme.R(px + 24f, ly + i * rowH, 120f, 21f);
                HudTheme.KeyCap(kc, ControlsLeft[i, 0], HudTheme.Amber);
                HudTheme.Label(HudTheme.R(px + 24f + 128f, ly + i * rowH, colW - 128f, 21f), HudTheme.Fit(ControlsLeft[i, 1], HudTheme.Small, Px(colW - 128f)), HudTheme.Small, HudTheme.Text);
            }
            float rx = px + 24f + colW + 20f;
            for (int i = 0; i < ControlsRight.GetLength(0); i++)
            {
                Rect kc = HudTheme.R(rx, ly + i * rowH, 120f, 21f);
                HudTheme.KeyCap(kc, ControlsRight[i, 0], HudTheme.Cyan);
                HudTheme.Label(HudTheme.R(rx + 128f, ly + i * rowH, colW - 128f, 21f), HudTheme.Fit(ControlsRight[i, 1], HudTheme.Small, Px(colW - 128f)), HudTheme.Small, HudTheme.Text);
            }
            float sy = ly + 11f * rowH + 12f;
            HudTheme.Label(HudTheme.R(px + 24f, sy, pw - 48f, 16f), "ONE-LINE SUMMARY (GameController.ControlsSummary)", HudTheme.LabelCaps10, HudTheme.Muted);
            if (HudTheme.IsRepaint) HudTheme.Fill(HudTheme.R(px + 24f, sy + 17f, pw - 48f, 1f), HudTheme.A(HudTheme.Border, 0.8f));
            HudTheme.Label(HudTheme.R(px + 24f, sy + 22f, pw - 48f, 52f), ControllerControlsSummary(), HudTheme.SmallWrap, HudTheme.Sand);
            Rect bClose = HudTheme.R(px + pw - 24f - 140f, py + ph - 52f, 140f, 34f);
            if (HudTheme.Button(bClose, "CLOSE  (F1)", true, HudTheme.Green, true)) { lastClick = "controls_close"; controlsOpen = false; }
            HudTheme.Tip(bClose, "Close the controls overlay (F1 / Esc).");
            HudTheme.Label(HudTheme.R(px + 24f, py + ph - 46f, pw - 48f - 150f, 24f), "Tooltips appear after hovering any chip, meter, card or button for 0.15 s.", HudTheme.Tiny, HudTheme.Muted);
        }

        static string ControllerControlsSummary()
        {
            return GameController.ControlsSummary();
        }

        // ================================================================ OUTCOME SCREEN (victory / defeat)
        void DrawOutcomeScreen()
        {
            string outcome = snap.Outcome ?? "playing";
            bool victory = outcome == "victory";
            string title = victory ? "VICTORY \u2014 THE TIDE HAS TURNED" : (outcome == "defeat_local" ? "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER." : "DEFEAT \u2014 RECOVERY LOST.");
            Color acc = victory ? HudTheme.Green : HudTheme.Red;
            Rect dim = new Rect(0f, 0f, Screen.width, Screen.height);
            Block(dim);
            HudTheme.Tip(dim, "");
            if (HudTheme.IsRepaint) HudTheme.Fill(dim, HudTheme.DimHeavy);

            float pw = 680f, ph = 360f;
            float px = (RefW - pw) * 0.5f, py = (RefH - ph) * 0.5f - 10f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Tip(p, "");
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.985f), acc, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), acc);
            HudTheme.LabelC(HudTheme.R(px + 20f, py + 22f, pw - 40f, 34f), title, HudTheme.ModalTitle, acc);
            HudTheme.LabelC(HudTheme.R(px + 20f, py + 58f, pw - 40f, 18f), (victory ? "CAMPAIGN COMPLETE" : "LOCAL COMMAND ENDED") + "  \u00b7  " + (snap.ClockText ?? ""), HudTheme.LabelCaps10, HudTheme.Muted);
            if (HudTheme.IsRepaint) HudTheme.Fill(HudTheme.R(px + 28f, py + 88f, pw - 56f, 1f), HudTheme.A(HudTheme.Border, 0.9f));
            StatsState st = sim.State.Meta.Stats;
            string[] lines = new string[]
            {
                "Days elapsed: " + snap.Day + "  \u00b7  sim time: " + snap.T + " s  \u00b7  ticks: " + snap.Tick,
                "Zone: " + snap.ZoneName + " \u2014 " + snap.ZoneState + "  \u00b7  Control " + HudTheme.Num(snap.Control) + " \u00b7 Stability " + HudTheme.Num(snap.Stability) + " \u00b7 Threat " + HudTheme.Num(snap.Threat),
                "Raiders killed " + st.RaidersKilled + "  \u00b7  waves repelled " + st.WavesRepelled + "  \u00b7  raider escapes " + st.RaiderEscapes,
                "Buildings lost " + st.BuildingsLost + "  \u00b7  units lost " + st.UnitsLost + "  \u00b7  units trained " + st.UnitsTrained + "  \u00b7  hauls " + st.Hauls,
                "Sites recovered: " + (CountNonFresh()) + "  \u00b7  region combine readiness " + (snap.Combine != null ? snap.Combine.RegionReadiness : "0/3") + "  \u00b7  seed " + sim.State.Meta.CampaignSeed
            };
            for (int i = 0; i < lines.Length; i++)
            {
                HudTheme.LabelC(HudTheme.R(px + 24f, py + 100f + i * 22f, pw - 48f, 20f), HudTheme.Fit(lines[i], HudTheme.Small, Px(pw - 48f)), HudTheme.Small, HudTheme.Text);
            }
            HudTheme.LabelC(HudTheme.R(px + 30f, py + 222f, pw - 60f, 36f),
                "RESTART \u2014 relaunch Recovery Tide to start a fresh campaign from Day 1 (in-session New Campaign arrives with Phase 6).\nYou can also load the manual save slot to roll back.",
                HudTheme.TinyWrap, HudTheme.Sand);
            float bw = 200f, gap = 12f;
            Rect bLoad = HudTheme.R(px + (pw - 2f * bw - gap) * 0.5f, py + ph - 60f, bw, 34f);
            if (HudTheme.Button(bLoad, "LOAD MANUAL SAVE", true, HudTheme.Cyan))
            {
                lastClick = "outcome_load";
                bool ok = controller.HandleHudAction("load", "manual");
                ShowToast(controller.LastActionText, !ok);
                RefreshSnap();
            }
            HudTheme.Tip(bLoad, "Load the manual save slot from " + controller.SaveDir + ".");
            Rect bAgain = HudTheme.R(px + (pw - 2f * bw - gap) * 0.5f + bw + gap, py + ph - 60f, bw, 34f);
            if (HudTheme.Button(bAgain, "RESTART HINT", true, HudTheme.Amber)) { lastClick = "outcome_hint"; ShowToast("Restart: close this window and launch RecoveryTide again to start a new campaign.", false); }
            HudTheme.Hit(bAgain, true);
            HudTheme.Tip(bAgain, "A new campaign starts when the game is relaunched (in-session restart arrives in Phase 6).");
        }

        int CountNonFresh()
        {
            ZoneState z = Zone();
            if (z == null) return 0;
            int n = 0;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i] != null && z.Sites[i].State != "Fresh") n++;
            return n;
        }

        // ================================================================ DEBUG SNAPSHOT (TECH_SPEC 5.4 + R8b keys)
        public Dictionary<string, object> DebugSnapshot()
        {
            if (wired && sim != null && controller != null)
            {
                try { RefreshSnap(); } catch (Exception) { }
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            string outcome = snap != null ? (snap.Outcome ?? "playing") : "";
            bool modalOpen = sim != null && sim.HasBlockingModal();
            d["visible"] = visible;
            d["tab"] = tab ?? "";
            d["drawer_open"] = !string.IsNullOrEmpty(tab);
            d["drawer"] = tab ?? "";
            d["topbar_h"] = 48;
            d["left_w"] = 300;
            d["right_w"] = 340;
            d["drawer_w"] = 760;
            d["drawer_h"] = 360;
            d["minimap_w"] = 200;
            d["resource_chips"] = snap != null && snap.Stock != null ? snap.Stock.Length : 0;
            d["tabs"] = TabKeys.Length;
            d["modal_open"] = modalOpen;
            d["modal"] = modalOpen ? (controller != null && controller.FirstEventModal() != null ? "event" : "blocking") : "";
            d["pause_menu"] = pauseOpen;
            d["controls_open"] = controlsOpen;
            d["title_open"] = titleOpen; d["title_settings"] = titleSettingsOpen; d["title_credits"] = titleCreditsOpen;
            d["settings_open"] = settingsOpen; d["ai_xo_open"] = aiXoOpen;
            d["autopilot"] = controller != null && controller.Autopilot; d["autopilot_steps"] = controller != null ? controller.AutopilotSteps : 0;
            d["coach_hints_off"] = hintsOff; d["coach_dismissed_through"] = coachDismissedThrough; d["hud_scale_pct"] = uiScalePct;
            d["audio_ready"] = AudioDirector.Ready; d["audio_clips"] = AudioDirector.ClipCount; d["audio_fired"] = AudioDirector.FiredCount; d["audio_last"] = AudioDirector.LastFired ?? "";
            d["ai_advice"] = aiState != null && aiState.Advice != null && aiState.Advice.Count > 0 ? aiState.Advice[0].Title : "";
            d["combat_tracers"] = view != null ? view.ActiveTracers : 0;
            d["defeat_screen"] = outcome != "playing" && outcome.Length > 0;
            d["outcome"] = outcome;
            d["tooltip"] = HudTheme.CurrentTipText ?? "";
            d["ghost_banner"] = controller != null && controller.InBuildMode;
            d["ghost_reason"] = controller != null ? (controller.GhostReason ?? "") : "";
            d["build_type"] = controller != null ? (controller.BuildType ?? "") : "";
            d["frame_count"] = frameCount;
            d["last_click"] = lastClick ?? "";
            d["screen_w"] = Screen.width;
            d["screen_h"] = Screen.height;
            d["scale"] = layoutScale;

            d["tier"] = camState != null ? CameraMath.TierNames[CameraMath.ClampTier(camState.Tier)] : "LOCAL";
            d["zoom_d"] = camState != null ? camState.ZoomD : CameraMath.StartupZoomD;
            d["ortho_size"] = camState != null ? camState.OrthoSize : CameraMath.OrthoSize(CameraMath.StartupZoomD);
            d["camera_tier"] = camState != null ? camState.Tier : 0;
            d["lock_hint"] = camState != null ? (camState.LockHint ?? "") : "";
            d["tier_badge"] = CameraMath.TierNames[ActiveTier()] + " \u00b7 " + (snap != null ? (ActiveTier() == 0 ? (snap.ZoneName ?? "") : StrategicZoneLabel(ActiveTier())) : "");
            d["strategic_visible"] = ActiveTier() >= 1;
            if (snap == null) return d;

            bool paused = snap.Paused || (controller != null && controller.DemoPaused);
            d["clock_text"] = snap.ClockText ?? "";
            d["speed_label"] = paused ? "PAUSED" : (snap.Speed + "\u00d7");
            List<object> chips = new List<object>();
            for (int k = 0; k < 8; k++)
            {
                double stock = snap.Stock != null && k < snap.Stock.Length ? snap.Stock[k] : 0.0;
                double cap = snap.Cap != null && k < snap.Cap.Length ? snap.Cap[k] : 0.0;
                double net = snap.NetPerDay != null && k < snap.NetPerDay.Length ? snap.NetPerDay[k] : 0.0;
                Dictionary<string, object> c = new Dictionary<string, object>();
                c["key"] = snap.ResourceKeys != null && k < snap.ResourceKeys.Length ? snap.ResourceKeys[k] : HudTheme.ResShort[k];
                c["value"] = stock; c["cap"] = cap; c["net"] = net;
                c["flash"] = stock <= 0.001 || stock <= 0.2 * cap && net < -0.05;
                chips.Add(c);
            }
            d["stock_chips"] = chips;
            Dictionary<string, object> meters = new Dictionary<string, object>();
            meters["control"] = snap.Control; meters["stability"] = snap.Stability; meters["threat"] = snap.Threat; meters["control_star"] = snap.ControlStar;
            meters["power_supply"] = snap.PowerSupply; meters["power_demand"] = snap.PowerDemand; meters["power_eff"] = snap.PowerEff;
            meters["intel"] = snap.Intel; meters["interdiction"] = snap.Interdiction; meters["cyber_threat"] = snap.CyberThreat; meters["cyber_defence"] = snap.CyberDefence;
            meters["gri"] = snap.Gri; meters["capacity"] = snap.RogueCapacity; meters["escalation"] = snap.Escalation; meters["deterrence"] = snap.Deterrence; meters["tier"] = snap.RogueTier;
            d["meters"] = meters;
            List<object> alerts = new List<object>();
            if (snap.Alerts != null)
            {
                for (int i = 0; i < snap.Alerts.Count; i++)
                {
                    AlertItem a = snap.Alerts[i];
                    Dictionary<string, object> o = new Dictionary<string, object>();
                    o["priority"] = a.Priority; o["severity"] = a.Severity ?? ""; o["text"] = a.Text ?? "";
                    alerts.Add(o);
                }
            }
            d["alerts"] = alerts;
            d["alert_text"] = snap.Alerts != null && snap.Alerts.Count > 0 ? (snap.Alerts[0].Text ?? "") : "";
            List<object> objs = new List<object>();
            if (snap.Objectives != null)
            {
                for (int i = 0; i < snap.Objectives.Count; i++)
                {
                    ObjectiveItem o = snap.Objectives[i];
                    Dictionary<string, object> x = new Dictionary<string, object>();
                    x["index"] = o.Index; x["text"] = o.Text ?? ""; x["done"] = o.Done; x["active"] = o.Active;
                    objs.Add(x);
                }
            }
            d["objectives"] = objs;
            List<object> sui = new List<object>(), sbi = new List<object>(), ssi = new List<object>();
            if (selection != null)
            {
                if (selection.UnitIds != null) for (int i = 0; i < selection.UnitIds.Length; i++) sui.Add(selection.UnitIds[i]);
                if (selection.BuildingIds != null) for (int i = 0; i < selection.BuildingIds.Length; i++) sbi.Add(selection.BuildingIds[i]);
                if (selection.SiteIds != null) for (int i = 0; i < selection.SiteIds.Length; i++) ssi.Add(selection.SiteIds[i]);
            }
            d["selection_unit_ids"] = sui; d["selection_building_ids"] = sbi; d["selection_site_ids"] = ssi;
            d["zone_state"] = snap.ZoneState ?? ""; d["zone_mode"] = snap.ZoneMode ?? "";
            d["combine_readiness"] = snap.Combine != null ? (snap.Combine.RegionReadiness ?? "") : "";
            d["country_readiness"] = snap.Combine != null ? (snap.Combine.CountryReadiness ?? "") : "";
            List<object> checks = new List<object>();
            SecuredCheck[] scs = snap.ZoneSummary != null && snap.ZoneSummary.SecuredChecks != null ? snap.ZoneSummary.SecuredChecks : new SecuredCheck[0];
            for (int i = 0; i < scs.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["key"] = scs[i].Key ?? ""; o["label"] = scs[i].Label ?? ""; o["ok"] = scs[i].Ok; o["value"] = scs[i].Value; o["need"] = scs[i].Need;
                checks.Add(o);
            }
            d["secured_checks"] = checks;
            List<object> bcs = new List<object>();
            if (snap.BuildCards != null) for (int i = 0; i < snap.BuildCards.Count; i++) { Dictionary<string, object> o = new Dictionary<string, object>(); o["key"] = snap.BuildCards[i].Key ?? ""; o["disabled_reason"] = snap.BuildCards[i].DisabledReason ?? ""; bcs.Add(o); }
            d["build_cards"] = bcs;
            List<object> ucs = new List<object>();
            if (snap.UnitCards != null) for (int i = 0; i < snap.UnitCards.Count; i++) { Dictionary<string, object> o = new Dictionary<string, object>(); o["key"] = snap.UnitCards[i].Key ?? ""; o["disabled_reason"] = snap.UnitCards[i].DisabledReason ?? ""; ucs.Add(o); }
            d["unit_cards"] = ucs;
            List<object> tcs = new List<object>();
            if (snap.TechCards != null) for (int i = 0; i < snap.TechCards.Count; i++) { Dictionary<string, object> o = new Dictionary<string, object>(); o["key"] = snap.TechCards[i].Key ?? ""; o["state"] = snap.TechCards[i].State ?? ""; o["tier"] = snap.TechCards[i].Tier; o["disabled_reason"] = snap.TechCards[i].DisabledReason ?? ""; tcs.Add(o); }
            d["tech_cards"] = tcs;
            d["minimap_present"] = mapTex != null || (view != null && view.World != null);
            d["ghost_hint"] = controller != null ? (controller.LastActionText ?? "") : "";
            Dictionary<string, object> rects = new Dictionary<string, object>();
            rects["top"] = RectDict(rTop); rects["left"] = RectDict(HudTheme.R(8f, 56f, LeftW, 562f)); rects["right"] = RectDict(HudTheme.R(1052f, 56f, RightW, 562f));
            rects["bottom"] = RectDict(rStrip); rects["hint"] = RectDict(rHint); rects["drawer"] = RectDict(rDrawer); rects["minimap"] = RectDict(rMinimap); rects["camera"] = RectDict(rCam);
            d["hud_rects"] = rects;
            Dictionary<string, object> pal = new Dictionary<string, object>();
            foreach (KeyValuePair<string, string> kv in HudTheme.PaletteHex()) pal[kv.Key] = kv.Value;
            d["palette"] = pal;
            return d;
        }

        static Dictionary<string, object> RectDict(Rect r)
        {
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["x"] = r.x; o["y"] = r.y; o["w"] = r.width; o["h"] = r.height;
            return o;
        }

        // ================================================================ optional --dump-hud=<abs json path>
        void MaybeDumpHud()
        {
            if (dumped) return;
            string path = Boot.CliVal("dump-hud", "");
            if (string.IsNullOrEmpty(path)) return;
            if (frameCount < 6) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            dumped = true;
            try
            {
                string json = ToJson(DebugSnapshot());
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, json, new UTF8Encoding(false));
                Debug.Log("[RecoveryTide] hud snapshot dumped: " + path);
            }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] hud snapshot dump failed: " + e.Message); }
        }

        public static string ToJson(object o)
        {
            StringBuilder sb = new StringBuilder();
            JsonVal(sb, o);
            return sb.ToString();
        }

        static void JsonStr(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", Inv));
                else sb.Append(c);
            }
            sb.Append('"');
        }

        static void JsonVal(StringBuilder sb, object o)
        {
            if (o == null) { sb.Append("null"); return; }
            string s = o as string;
            if (s != null) { JsonStr(sb, s); return; }
            if (o is bool) { sb.Append(((bool)o) ? "true" : "false"); return; }
            if (o is int || o is long) { sb.Append(Convert.ToString(o, Inv)); return; }
            if (o is float) { sb.Append(((float)o).ToString("0.####", Inv)); return; }
            if (o is double) { double v = (double)o; if (double.IsNaN(v) || double.IsInfinity(v)) sb.Append("0"); else sb.Append(v.ToString("0.####", Inv)); return; }
            IDictionary<string, object> dict = o as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    JsonStr(sb, kv.Key); sb.Append(':'); JsonVal(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            IEnumerable en = o as IEnumerable;
            if (en != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object it in en)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    JsonVal(sb, it);
                }
                sb.Append(']');
                return;
            }
            JsonStr(sb, Convert.ToString(o, Inv));
        }
    }
}

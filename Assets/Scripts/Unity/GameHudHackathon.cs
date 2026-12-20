using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// H2/H3/H4 hackathon additions to the HUD (kept in a partial file so the core R8-R12 layout stays untouched):
    /// title / command briefing screen, Command Scenarios, coach-mark hints, AI XO panel (advisor + autopilot + forecast),
    /// pause-menu Settings (audio sliders, mute, HUD scale, hints), tutorial/attribution overlays.
    /// </summary>
    public partial class GameHud
    {
        static readonly CultureInfo Inv2 = CultureInfo.InvariantCulture;

        // GDD 14.1 coach-mark chain (index 1..12 = ObjectiveItem.Index): short title + anchored hint text
        static readonly string[] CoachTitles = new string[]
        {
            "Build your Command Post",
            "Recover a site",
            "Bank a haul",
            "Power & water",
            "Defend the zone",
            "Recover & restore a key site",
            "Repel a raid wave",
            "Reach Secured",
            "Unlock Regional Command",
            "Research Regional Command Net",
            "Build a Regional Hub",
            "Combine the region"
        };
        static readonly string[] CoachBodies = new string[]
        {
            "Press B (or click BUILD) \u2192 pick COMMAND POST (HQ) \u2192 click a free 2\u00d72 tile beside the Camp. Engineers walk over and build it; the HQ unlocks every other building.",
            "Select ENG-1 and right-click a recovery site \u2014 or open AI XO (F2) and press EXECUTE. Fresh sites hold the stock you need to rebuild.",
            "Select TRK-1 and right-click a cache marker, or switch Auto-Haul ON in LOGISTICS (L). Hauls bank into Depot \u2192 HQ \u2192 Camp.",
            "Build a POWER PLANT and a WATER RECLAIMER (B). If power supply is below demand every building runs at reduced output.",
            "Build BARRACKS and a DEFENCE TOWER (B), then train a SECURITY SQUAD (U). The first Directorate raid probes in 90 seconds.",
            "Key sites have two steps: RECOVER the cache, then RESTORE the service. Four restored key sites are required for Secured.",
            "Loot carriers retreat to a gate. Focus fire them before they escape \u2014 AI XO (F2) names the priority target and can order it.",
            "Secured needs Control \u2265 75, Stability \u2265 55, Threat \u2264 35, HQ + Depot alive and 4 key sites restored. Watch OBJECTIVES (O).",
            "Research REGIONAL COMMAND NET (T) and build a REGIONAL HUB (B). Then zoom out past d=205 to the Regional board.",
            "Regional Command Net is the gateway to Regional Command: convoys, the Zone Autonomy Model and regional projects.",
            "A Regional Hub in a Secured zone opens Regional Command. Three contiguous Secured zones can then combine.",
            "Combine from REGION (K) \u2014 or let AI XO combine it \u2014 to unlock convoys, ZAM and Task Force Operations."
        };

        // ================================================================ lifecycle helpers
        void LoadHackathonPrefs()
        {
            try
            {
                hintsOff = PlayerPrefs.GetInt("rt_hints_off", 0) == 1;
                uiScalePct = PlayerPrefs.GetInt("rt_ui_scale", 100) == 88 ? 88 : 100;
            }
            catch (Exception) { hintsOff = false; uiScalePct = 100; }
        }

        void SaveHackathonPrefs()
        {
            try
            {
                PlayerPrefs.SetInt("rt_hints_off", hintsOff ? 1 : 0);
                PlayerPrefs.SetInt("rt_ui_scale", uiScalePct);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>H2: show the title / command briefing overlay (pauses the sim, blocks world input).</summary>
        public void ReopenTitle()
        {
            titleOpen = true; titleSettingsOpen = false; titleCreditsOpen = false;
            titleShownAt = Time.unscaledTime;
            pauseOpen = false; settingsOpen = false; controlsOpen = false; aiXoOpen = false; tab = "";
            pendingScenario = "";
            if (controller != null)
            {
                controller.InputBlocked = true;
                PauseForMenu();
            }
            if (rig != null) rig.inputEnabled = false;
            lastClick = "title_open";
        }

        /// <summary>H2: leave the title and hand control to the player (called by Boot.StartScenario too).</summary>
        public void CloseTitle()
        {
            titleOpen = false; titleSettingsOpen = false; titleCreditsOpen = false;
            pendingScenario = "";
            if (controller != null) controller.InputBlocked = false;
            if (rig != null) rig.inputEnabled = true;
        }

        public bool TitleOpen { get { return titleOpen; } }
        public bool AiXoOpen { get { return aiXoOpen; } }
        public void OpenAiXo() { aiXoOpen = true; aiRefreshAt = 0f; }
        public void ClosePause() { pauseOpen = false; settingsOpen = false; }
        /// <summary>Boot capture hook: pause the sim and open the pause menu with the Settings block visible.</summary>
        public void OpenPauseSettingsForDemo() { pauseOpen = true; settingsOpen = true; PauseForMenu(); }

        void Update()
        {
            if (!wired || boot == null) return;
            if (pendingScenario.Length > 0)
            {
                string key = pendingScenario; pendingScenario = "";
                bool ok = boot.StartScenario(key);
                if (!ok)
                {
                    ShowToast("Scenario unavailable: " + key, true);
                    titleOpen = true;
                }
            }
        }

        // ================================================================ title actions
        void TitleStartCampaign()
        {
            lastClick = "title_start";
            CloseTitle();
            if (controller != null)
            {
                controller.DemoPaused = false;
                controller.HandleHudAction("set_paused", false);
            }
            AudioDirector.Ui("confirm");
            ShowToast("Campaign started \u2014 follow the COACH card or open AI XO (F2).", false);
        }

        void TitleContinue()
        {
            lastClick = "title_continue";
            bool ok = controller != null && controller.LoadSlot("auto");
            if (!ok && controller != null) ok = controller.LoadSlot("manual");
            if (ok)
            {
                CloseTitle();
                controller.DemoPaused = false;
                controller.HandleHudAction("set_paused", false);
                ShowToast(controller.LastActionText, false);
                AudioDirector.Ui("confirm");
            }
            else
            {
                ShowToast(controller != null ? controller.LastActionText : "No save file found.", true);
                AudioDirector.Ui("deny");
            }
        }

        void TitleAiDemo()
        {
            lastClick = "title_ai_demo";
            CloseTitle();
            if (controller != null)
            {
                controller.DemoPaused = false;
                controller.HandleHudAction("set_paused", false);
                controller.Autopilot = true;
                aiXoOpen = true; aiRefreshAt = 0f;
            }
            AudioDirector.Ui("confirm");
            ShowToast("AI COMMAND DEMO \u2014 the heuristic commander is playing. Press F2 to close AI XO or open MENU to take over.", false);
        }

        void TitleChooseScenario(string key)
        {
            lastClick = "title_scenario:" + key;
            AudioDirector.Ui("click");
            pendingScenario = key;
            titleOpen = false;
        }

        void TitleQuit()
        {
            lastClick = "title_quit";
            Application.Quit();
        }

        // ================================================================ AI XO state cache
        AiAdvisorState GetAiState()
        {
            if (sim == null || snap == null || controller == null) return null;
            if (aiState == null || aiStateSnapTick != snap.Tick || Time.unscaledTime >= aiRefreshAt)
            {
                try { aiState = AiAdvisor.Advise(sim, snap, controller.ZoneId); }
                catch (Exception e) { Debug.LogWarning("[RecoveryTide] AiAdvisor: " + e.Message); aiState = null; }
                aiStateSnapTick = snap.Tick;
                aiRefreshAt = Time.unscaledTime + 0.6f;
            }
            return aiState;
        }

        bool ExecuteAdvice(AiAdvice adv)
        {
            if (adv == null) return false;
            bool ok = true; string msg = "";
            try
            {
                if (adv.Execute != null) msg = adv.Execute();
                if (!string.IsNullOrEmpty(adv.OpenTab)) OpenTab(adv.OpenTab);
            }
            catch (Exception e) { ok = false; msg = "AI action failed: " + e.Message; }
            if (string.IsNullOrEmpty(msg)) msg = adv.Title;
            bool bad = msg.ToLowerInvariant().Contains("refused") || msg.ToLowerInvariant().Contains("failed") || msg.ToLowerInvariant().Contains("unavailable");
            ok = !bad;
            if (controller != null) controller.LastActionText = msg;
            ShowToast(msg, bad);
            AudioDirector.Ui(bad ? "deny" : "confirm");
            aiState = null; aiRefreshAt = 0f;
            RefreshSnap();
            lastClick = "ai_execute:" + adv.Tag;
            return ok;
        }

        void ToggleAutopilot()
        {
            if (controller == null) return;
            controller.Autopilot = !controller.Autopilot;
            if (controller.Autopilot && !string.IsNullOrEmpty(tab)) { /* keep panel visible */ }
            ShowToast(controller.LastActionText, false);
            aiState = null; aiRefreshAt = 0f;
            lastClick = "ai_autopilot";
        }

        // ================================================================ OnGUI hooks (called from GameHud.OnGUI)
        void DrawHackathonOverlays()
        {
            if (snap == null || controller == null) return;
            string outcome = snap.Outcome ?? "playing";
            bool modal = sim.HasBlockingModal();
            bool outcomeScreen = outcome != "playing";
            bool overlay = modal || pauseOpen || controlsOpen || outcomeScreen || titleOpen;
            if (!overlay)
            {
                if (controller.Autopilot) DrawAutopilotBanner();
                else if (!aiXoOpen) DrawCoachMark();
                if (aiXoOpen) DrawAiXoPanel();
            }
        }

        // ================================================================ TITLE SCREEN
        void DrawTitleScreen()
        {
            Event e = Event.current;
            Block(new Rect(0f, 0f, Screen.width, Screen.height));
            HudTheme.Tip(new Rect(0f, 0f, Screen.width, Screen.height), "");
            if (HudTheme.IsRepaint)
            {
                HudTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.020f, 0.035f, 0.034f, 0.80f));
                HudTheme.Fill(HudTheme.R(0f, 0f, 840f, RefH), new Color(0.016f, 0.028f, 0.028f, 0.55f));
                HudTheme.Fill(HudTheme.R(0f, 0f, 420f, RefH), new Color(0.012f, 0.022f, 0.022f, 0.45f));
                HudTheme.Fill(HudTheme.R(0f, 0f, RefW, 4f), HudTheme.A(HudTheme.Amber, 0.9f));
                HudTheme.Fill(HudTheme.R(0f, RefH - 4f, RefW, 4f), HudTheme.A(HudTheme.Cyan, 0.5f));
            }

            // ---- left column: identity + actions
            HudTheme.Label(HudTheme.R(72f, 40f, 640f, 16f), "STARFIELD LABS  \u00b7  ULTIMATE AI GAME HACKATHON 2026\u201327  \u00b7  ORIGINAL WORK", HudTheme.LabelCaps, HudTheme.Amber);
            GUIStyle big = new GUIStyle(HudTheme.ModalTitleLg);
            big.fontSize = Mathf.Max(22, Mathf.RoundToInt(60f * HudTheme.S));
            big.fontStyle = FontStyle.Bold; big.alignment = TextAnchor.UpperLeft; big.wordWrap = false; big.clipping = TextClipping.Overflow;
            HudTheme.LabelShadow(HudTheme.R(68f, 62f, 760f, 76f), "RECOVERY TIDE", big, HudTheme.Text, new Color(0f, 0f, 0f, 0.85f));
            GUIStyle sub = new GUIStyle(HudTheme.ModalTitleLg);
            sub.fontSize = Mathf.Max(14, Mathf.RoundToInt(25f * HudTheme.S));
            sub.fontStyle = FontStyle.Bold; sub.alignment = TextAnchor.UpperLeft; sub.wordWrap = false; sub.clipping = TextClipping.Overflow;
            HudTheme.Label(HudTheme.R(74f, 138f, 640f, 34f), "LOGISTICS COMMAND", sub, HudTheme.Cyan);
            HudTheme.Label(HudTheme.R(74f, 178f, 560f, 52f),
                "The tide is going out. One commander, one engineer, one truck \u2014 rebuild water, power and civil order across 135 zones while the Vorland Directorate pushes back.",
                HudTheme.BodyWrap, HudTheme.Sand);

            // five-tier progression chips
            string[] tiers = { "LOCAL", "REGIONAL", "NATIONAL", "CONTINENTAL", "GLOBAL" };
            Color[] tierCols = { HudTheme.Olive, HudTheme.Cyan, HudTheme.Amber, HudTheme.Green, HudTheme.Red };
            for (int i = 0; i < tiers.Length; i++)
            {
                Rect rc = HudTheme.R(74f + i * 112f, 240f, 102f, 24f);
                HudTheme.Panel(rc, HudTheme.A(HudTheme.BgGlass, 0.9f), HudTheme.A(tierCols[i], 0.9f), 3);
                HudTheme.LabelC(rc, (i + 1) + " \u00b7 " + tiers[i], HudTheme.LabelCaps10, tierCols[i]);
                if (i < tiers.Length - 1) HudTheme.Label(HudTheme.R(74f + i * 112f + 102f, 240f, 10f, 24f), "\u203a", HudTheme.Small, HudTheme.Muted);
            }
            HudTheme.Label(HudTheme.R(74f, 272f, 560f, 16f), "ONE CONTINUOUS CAMERA  \u00b7  DETERMINISTIC SIM  \u00b7  AI XO ADVISOR + AUTOPILOT  \u00b7  OFFLINE", HudTheme.LabelCaps10, HudTheme.Muted);

            if (titleSettingsOpen)
            {
                DrawTitleSettingsPanel();
                DrawTitleFooter();
                return;
            }
            if (titleCreditsOpen)
            {
                DrawTitleCreditsPanel();
                DrawTitleFooter();
                return;
            }

            float bx = 74f, bw = 430f, by = 306f;
            // primary START
            Rect bStart = HudTheme.R(bx, by, bw, 46f);
            if (HudTheme.Button(bStart, "\u25b6  START CAMPAIGN   [Enter]", true, HudTheme.Green, true)) { TitleStartCampaign(); }
            HudTheme.Tip(bStart, "Start a new local campaign in Senne Quarter (seed 20261218).\nCoach-marks and AI XO (F2) guide the first 15 minutes; 1\u00d7/2\u00d7/4\u00d7 speed with pause.");
            by += 54f;
            Rect bCont = HudTheme.R(bx, by, bw, 34f);
            if (HudTheme.Button(bCont, "CONTINUE \u2014 AUTOSAVE", true, HudTheme.Cyan)) { TitleContinue(); }
            HudTheme.Tip(bCont, "Load the autosave slot (written every daily tick). Falls back to the manual slot.");
            by += 40f;
            Rect bDemo = HudTheme.R(bx, by, bw, 34f);
            if (HudTheme.Button(bDemo, "\u25b6  WATCH AI COMMAND DEMO", true, HudTheme.Amber)) { TitleAiDemo(); }
            HudTheme.Tip(bDemo, "Hands-off attract mode: the in-game AI XO autopilot (heuristic commander) plays the local + regional loop.\nOpen MENU to take over at any time; F2 toggles the AI XO panel.");
            by += 50f;

            HudTheme.Label(HudTheme.R(bx, by, bw, 16f), "COMMAND SCENARIOS \u2014 JUMP STRAIGHT TO ANY TIER", HudTheme.LabelCaps10, HudTheme.Amber);
            by += 20f;
            string[] scKey = { "regional", "national", "continental", "global" };
            string[] scLabel = { "REGIONAL  \u00b7  L1", "NATIONAL  \u00b7  L2", "CONTINENTAL  \u00b7  L3", "GLOBAL  \u00b7  L4" };
            string[] scTip = {
                "Regional Command (L1): region combined, all 5 zones Secured, convoys + ZAM + regional projects live.",
                "National Command (L2): country combined, National Command Post stocked, cyber panel, freight and T3 projects live.",
                "Continental Command (L3): combined continent, coalition projects and T4 research visible on the Continental board.",
                "Global Command (L4): global mandate, Global Reserve/Lift, active Trade Blockade + coup telegraph, WMD deterrence options."
            };
            for (int i = 0; i < 4; i++)
            {
                float sx = bx + (i & 1) * 219f, sy = by + (i >> 1) * 44f;
                Rect rs = HudTheme.R(sx, sy, 211f, 36f);
                if (HudTheme.Button(rs, scLabel[i], true, HudTheme.Cyan)) { TitleChooseScenario(scKey[i]); }
                HudTheme.Tip(rs, scTip[i] + "\nScenario starts from an accelerated command state (not a fresh campaign).");
            }
            by += 96f;

            float tw = 138f;
            Rect bSet = HudTheme.R(bx, by, tw, 32f);
            if (HudTheme.Button(bSet, "SETTINGS", true, HudTheme.Amber)) { titleSettingsOpen = true; titleCreditsOpen = false; }
            HudTheme.Tip(bSet, "Audio volume sliders, mute, HUD scale and coach-hint toggle.");
            Rect bCr = HudTheme.R(bx + tw + 8f, by, tw, 32f);
            if (HudTheme.Button(bCr, "CREDITS", true, HudTheme.Cyan)) { titleCreditsOpen = true; titleSettingsOpen = false; }
            HudTheme.Tip(bCr, "How the game was built, AI tools used and original-work statement.");
            Rect bQ = HudTheme.R(bx + (tw + 8f) * 2f, by, tw, 32f);
            if (HudTheme.Button(bQ, "QUIT", true, HudTheme.Red)) { TitleQuit(); }

            // ---- right column: live AI XO briefing (value of the in-game AI on the very first screen)
            DrawTitleAiBriefing(HudTheme.R(888f, 96f, 452f, 640f));

            DrawTitleFooter();

            // keyboard shortcuts
            if (e != null && e.type == EventType.KeyDown && GUI.enabled)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { TitleStartCampaign(); e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { e.Use(); }
            }
        }

        void DrawTitleFooter()
        {
            HudTheme.Label(HudTheme.R(74f, 858f, 1000f, 18f), "ORIGINAL WORK  \u00b7  PROCEDURAL 3D, UI & SYNTHESISED AUDIO  \u00b7  WINDOWS x64 + WEBGL  \u00b7  NO EXTERNAL ASSETS  \u00b7  v1.0 HACKATHON BUILD", HudTheme.LabelCaps10, HudTheme.Muted);
            HudTheme.LabelR(HudTheme.R(1000f, 858f, 330f, 18f), "F1 controls  \u00b7  F2 AI XO  \u00b7  Esc menu", HudTheme.Tiny, HudTheme.Muted);
        }

        void DrawTitleAiBriefing(Rect r)
        {
            Block(r);
            HudTheme.Panel(r, HudTheme.Hex("#0E1512", 0.94f), HudTheme.A(HudTheme.Cyan, 0.75f), 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(r.x + Px(6f), r.y + Px(2f), r.width - Px(12f), Px(3f)), HudTheme.Cyan);
            float x = r.x + Px(16f), w = r.width - Px(32f);
            float y = r.y + Px(14f);
            HudTheme.Label(new Rect(x, y, w, Px(16f)), "AI XO  \u00b7  LIVE BRIEFING  \u00b7  HEURISTIC COMMAND ADVISOR", HudTheme.LabelCaps, HudTheme.Cyan);
            y += Px(20f);
            AiAdvisorState st = GetAiState();
            if (st == null) { HudTheme.Label(new Rect(x, y, w, Px(20f)), "Advisor initialising\u2026", HudTheme.Small, HudTheme.Muted); return; }
            HudTheme.Label(new Rect(x, y, w, Px(16f)), HudTheme.Fit((st.TierLine ?? "").ToUpperInvariant(), HudTheme.LabelCaps10, w), HudTheme.LabelCaps10, HudTheme.Amber);
            y += Px(18f);
            HudTheme.Label(new Rect(x, y, w, Px(38f)), st.Intent, HudTheme.BodyWrap, HudTheme.Text);
            y += Px(36f);
            // advice cards
            for (int i = 0; i < st.Advice.Count; i++)
            {
                AiAdvice a = st.Advice[i];
                if (a == null) continue;
                float ch = Px(88f);
                Rect cr = new Rect(x, y, w, ch);
                HudTheme.Panel(cr, HudTheme.A(HudTheme.BgRaised, 0.85f), HudTheme.A(i == 0 ? HudTheme.Green : HudTheme.Border, 0.7f), 3);
                HudTheme.Label(new Rect(x + Px(10f), y + Px(6f), Px(80f), Px(14f)), (a.Tag ?? "TIP") + "  " + Mathf.RoundToInt(a.Confidence * 100f) + "%", HudTheme.LabelCaps10, i == 0 ? HudTheme.Green : HudTheme.Cyan);
                HudTheme.Label(new Rect(x + Px(92f), y + Px(4f), w - Px(102f), Px(18f)), HudTheme.Fit(a.Title ?? "", HudTheme.HeaderSm, w - Px(102f)), HudTheme.HeaderSm, HudTheme.Text);
                HudTheme.Label(new Rect(x + Px(10f), y + Px(24f), w - Px(20f), Px(16f)), HudTheme.Fit(a.Detail ?? "", HudTheme.Small, w - Px(20f)), HudTheme.Small, HudTheme.Sand);
                HudTheme.Label(new Rect(x + Px(10f), y + Px(42f), w - Px(20f), Px(40f)), a.Why ?? "", HudTheme.TinyWrap, HudTheme.Muted);
                y += ch + Px(8f);
            }
            // forecast
            HudTheme.Label(new Rect(x, y, w, Px(14f)), "WARGAME FORECAST", HudTheme.LabelCaps10, HudTheme.Amber);
            y += Px(17f);
            for (int i = 0; i < st.Forecast.Count && i < 5; i++)
            {
                HudTheme.Label(new Rect(x, y, w, Px(16f)), "\u203a  " + HudTheme.Fit(st.Forecast[i] ?? "", HudTheme.Small, w - Px(8f)), HudTheme.Small, HudTheme.Text);
                y += Px(17f);
            }
            HudTheme.Label(new Rect(x, r.yMax - Px(42f), w, Px(34f)),
                "The AI XO reads the live deterministic sim every 0.6 s and issues orders through the same validated command API as a human. 100% offline \u2014 no network, no hidden state.",
                HudTheme.TinyWrap, HudTheme.Muted);
        }

        void DrawTitleSettingsPanel()
        {
            float pw = 560f, ph = 430f, px = 74f, py = 306f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.98f), HudTheme.Amber, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Amber);
            HudTheme.Label(HudTheme.R(px + 22f, py + 14f, pw - 44f, 22f), "SETTINGS", HudTheme.Header, HudTheme.Amber);
            float endY = DrawSettingsBlock(px + 22f, py + 48f, pw - 44f);
            Rect back = HudTheme.R(px + 22f, py + ph - 52f, 200f, 36f);
            if (HudTheme.Button(back, "\u25c0  BACK TO TITLE", true, HudTheme.Cyan)) { titleSettingsOpen = false; AudioDirector.SaveSettings(); SaveHackathonPrefs(); AudioDirector.Ui("confirm"); }
        }

        void DrawTitleCreditsPanel()
        {
            float pw = 700f, ph = 500f, px = 60f, py = 280f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.98f), HudTheme.Cyan, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Cyan);
            HudTheme.Label(HudTheme.R(px + 22f, py + 14f, pw - 44f, 22f), "CREDITS & HOW THIS GAME WAS BUILT", HudTheme.Header, HudTheme.Cyan);
            string txt =
                "ORIGINAL WORK \u2014 Recovery Tide: Logistics Command was created from scratch for the Starfield Labs Ultimate AI Game Hackathon (2026\u201327). No characters, art, maps, music or code from GTA or any other game are used. Every 3D model, UI panel and sound is generated procedurally at runtime from code.\n\n" +
                "AI IN THE PIPELINE \u2014 AI coding agents (Claude Code, DeepSeek, Gemini and OpenCode sub-agents) wrote, tested and documented the C# simulation, Unity presentation layer, test harness and this very HUD under human direction; AI image generation/local pipelines were used only for optional key-art (never shipped as game assets). The game was verified with 149 core checks, 200+ simulation checks, scripted bots and windowed capture QA.\n\n" +
                "AI IN THE GAME \u2014 The AI XO (F2) is a deterministic heuristic command advisor + autopilot: it reads live sim state every 0.6 s, ranks build/research/recovery/defence/combine/cyber actions with explanations and a wargame forecast, and executes them through the same validated command API a human uses. It runs 100% offline.\n\n" +
                "TECHNOLOGY \u2014 Unity 6 (6000.7.1f1) \u00b7 URP 17.7 \u00b7 C# deterministic Core/Sim (no UnityEngine references) \u00b7 IMGUI HUD \u00b7 procedural vertex-colour meshes \u00b7 procedural PCM audio \u00b7 Windows x64 + WebGL2 builds.\n\n" +
                "ASSETS \u2014 None external. No downloaded models, textures, fonts or audio. Only UnityEngine built-in modules and the Universal Render Pipeline package.";
            HudTheme.Label(HudTheme.R(px + 22f, py + 48f, pw - 44f, ph - 110f), txt, HudTheme.SmallWrap, HudTheme.Text);
            Rect back = HudTheme.R(px + 22f, py + ph - 52f, 200f, 36f);
            if (HudTheme.Button(back, "\u25c0  BACK TO TITLE", true, HudTheme.Cyan)) { titleCreditsOpen = false; AudioDirector.Ui("confirm"); }
        }

        // ================================================================ SETTINGS BLOCK (shared: title + pause)
        /// <summary>Draws audio sliders, mute, HUD scale and hints toggle; returns the ref-space Y after the block.</summary>
        float DrawSettingsBlock(float x, float y, float w)
        {
            float rowH = 30f;
            // --- Master volume
            HudTheme.Label(HudTheme.R(x, y + 4f, 96f, 20f), "MASTER", HudTheme.LabelCaps, HudTheme.Sand);
            float v = HudTheme.Slider(HudTheme.R(x + 104f, y + 9f, w - 210f, 12f), AudioDirector.MasterVol, HudTheme.Amber);
            if (Mathf.Abs(v - AudioDirector.MasterVol) > 1e-4f) { AudioDirector.MasterVol = v; AudioDirector.SaveSettings(); }
            HudTheme.LabelR(HudTheme.R(x + w - 96f, y + 4f, 96f, 20f), Mathf.RoundToInt(AudioDirector.MasterVol * 100f) + "%", HudTheme.Small, HudTheme.Text);
            y += rowH;
            // --- SFX
            HudTheme.Label(HudTheme.R(x, y + 4f, 96f, 20f), "SFX", HudTheme.LabelCaps, HudTheme.Sand);
            v = HudTheme.Slider(HudTheme.R(x + 104f, y + 9f, w - 210f, 12f), AudioDirector.SfxVol, HudTheme.Cyan);
            if (Mathf.Abs(v - AudioDirector.SfxVol) > 1e-4f) { AudioDirector.SfxVol = v; AudioDirector.SaveSettings(); }
            HudTheme.LabelR(HudTheme.R(x + w - 96f, y + 4f, 96f, 20f), Mathf.RoundToInt(AudioDirector.SfxVol * 100f) + "%", HudTheme.Small, HudTheme.Text);
            y += rowH;
            // --- Music
            HudTheme.Label(HudTheme.R(x, y + 4f, 96f, 20f), "MUSIC", HudTheme.LabelCaps, HudTheme.Sand);
            v = HudTheme.Slider(HudTheme.R(x + 104f, y + 9f, w - 210f, 12f), AudioDirector.MusicVol, HudTheme.Green);
            if (Mathf.Abs(v - AudioDirector.MusicVol) > 1e-4f) { AudioDirector.MusicVol = v; AudioDirector.SaveSettings(); }
            HudTheme.LabelR(HudTheme.R(x + w - 96f, y + 4f, 96f, 20f), Mathf.RoundToInt(AudioDirector.MusicVol * 100f) + "%", HudTheme.Small, HudTheme.Text);
            y += rowH;
            // --- Ambience
            HudTheme.Label(HudTheme.R(x, y + 4f, 96f, 20f), "AMBIENCE", HudTheme.LabelCaps, HudTheme.Sand);
            v = HudTheme.Slider(HudTheme.R(x + 104f, y + 9f, w - 210f, 12f), AudioDirector.AmbVol, HudTheme.Cyan);
            if (Mathf.Abs(v - AudioDirector.AmbVol) > 1e-4f) { AudioDirector.AmbVol = v; AudioDirector.SaveSettings(); }
            HudTheme.LabelR(HudTheme.R(x + w - 96f, y + 4f, 96f, 20f), Mathf.RoundToInt(AudioDirector.AmbVol * 100f) + "%", HudTheme.Small, HudTheme.Text);
            y += rowH + 6f;
            // --- toggles row
            Rect bMute = HudTheme.R(x, y, 132f, 30f);
            if (HudTheme.Button(bMute, AudioDirector.Muted ? "MUTE: ON" : "MUTE: OFF", true, AudioDirector.Muted ? HudTheme.Red : HudTheme.Green, AudioDirector.Muted))
            { AudioDirector.Muted = !AudioDirector.Muted; AudioDirector.SaveSettings(); AudioDirector.Ui("click"); }
            HudTheme.Tip(bMute, "Mute/unmute all game audio (persisted).");
            Rect bScale = HudTheme.R(x + 140f, y, 150f, 30f);
            if (HudTheme.Button(bScale, "HUD SIZE: " + uiScalePct + "%", true, HudTheme.Cyan, uiScalePct != 100))
            { uiScalePct = uiScalePct == 100 ? 88 : 100; SaveHackathonPrefs(); AudioDirector.Ui("click"); }
            HudTheme.Tip(bScale, "HUD size 100% (reference 1400x900) or 88% (more of the world visible).");
            Rect bHints = HudTheme.R(x + 298f, y, 150f, 30f);
            if (HudTheme.Button(bHints, hintsOff ? "COACH: OFF" : "COACH: ON", true, hintsOff ? HudTheme.Muted : HudTheme.Amber, !hintsOff))
            { hintsOff = !hintsOff; SaveHackathonPrefs(); AudioDirector.Ui("click"); }
            HudTheme.Tip(bHints, "Coach-mark hints guide the first objectives. Off hides hints only; OBJECTIVES (O) keeps the full checklist.");
            y += 38f;
            HudTheme.Label(HudTheme.R(x, y, w, 16f), AudioDirector.StatusLine(), HudTheme.Tiny, HudTheme.Muted);
            y += 20f;
            HudTheme.Label(HudTheme.R(x, y, w, 30f), "Procedural audio: synthesised at startup from code (GDD 13.6). Click or drag a bar to set volume.", HudTheme.TinyWrap, HudTheme.Muted);
            return y + 30f;
        }

        // ================================================================ PAUSE MENU (H2 upgrade; replaces the R8b layout)
        void DrawPauseMenuH()
        {
            Event ev = Event.current;
            bool modal2D = false;
            Rect dim = new Rect(0f, 0f, Screen.width, Screen.height);
            Block(dim);
            HudTheme.Tip(dim, "");
            if (HudTheme.IsRepaint) HudTheme.Fill(dim, HudTheme.Dim);
            float pw = 470f, ph = settingsOpen ? 548f : 396f;
            float px = (RefW - pw) * 0.5f, py = (RefH - ph) * 0.5f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Panel(p, HudTheme.Hex("#141A12", 0.98f), HudTheme.Amber, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Amber);
            HudTheme.LabelC(HudTheme.R(px, py + 16f, pw, 30f), "PAUSED", HudTheme.ModalTitle, HudTheme.Amber);
            HudTheme.LabelC(HudTheme.R(px, py + 46f, pw, 16f), "Simulation paused \u2014 camera stays live", HudTheme.Small, HudTheme.Muted);

            float bx = px + 36f, bw = pw - 72f, bh = 34f, gap = 8f, by = py + 72f;
            Rect bResume = HudTheme.R(bx, by, bw, bh);
            if (HudTheme.Button(bResume, "RESUME", true, HudTheme.Green, true)) { lastClick = "resume"; settingsOpen = false; ResumeFromPause(); }
            HudTheme.Tip(bResume, "Resume the simulation (Esc / Space).");
            by += bh + gap;
            float hw = (bw - 8f) * 0.5f;
            Rect bSave = HudTheme.R(bx, by, hw, bh);
            if (HudTheme.Button(bSave, "SAVE \u2014 MANUAL", true, HudTheme.Cyan)) { lastClick = "save_manual"; controller.HandleHudAction("save", "manual"); ShowToast(controller.LastActionText, false); }
            HudTheme.Tip(bSave, "Save the campaign to the manual slot (JSON, schema v1, atomic write).\n" + controller.SaveDir);
            Rect bLoad = HudTheme.R(bx + hw + 8f, by, hw, bh);
            if (HudTheme.Button(bLoad, "LOAD \u2014 MANUAL", true, HudTheme.Cyan))
            {
                lastClick = "load_manual";
                bool ok = controller.HandleHudAction("load", "manual");
                ShowToast(controller.LastActionText, !ok);
                if (ok) { pauseOpen = false; settingsOpen = false; }
                RefreshSnap();
            }
            HudTheme.Tip(bLoad, "Load the manual save slot. Missing file shows \"No save file found.\"; corrupt files show \"Save file unreadable.\".");
            by += bh + gap;
            Rect bCtl = HudTheme.R(bx, by, hw, bh);
            if (HudTheme.Button(bCtl, "CONTROLS (F1)", true, HudTheme.Amber)) { lastClick = "controls"; controlsOpen = true; }
            HudTheme.Tip(bCtl, "Open the Controls & Shortcuts overlay (F1).");
            Rect bAi = HudTheme.R(bx + hw + 8f, by, hw, bh);
            if (HudTheme.Button(bAi, "AI XO (F2)", true, HudTheme.Cyan, aiXoOpen)) { lastClick = "ai_xo"; pauseOpen = false; settingsOpen = false; ResumeFromPause(); aiXoOpen = true; aiRefreshAt = 0f; }
            HudTheme.Tip(bAi, "Open the AI XO panel: ranked recommendations, wargame forecast and AUTOPILOT toggle.");
            by += bh + gap;
            Rect bSet = HudTheme.R(bx, by, bw, bh);
            if (HudTheme.Button(bSet, settingsOpen ? "HIDE SETTINGS" : "SETTINGS \u2014 AUDIO / HUD / HINTS", true, HudTheme.Amber, settingsOpen)) { settingsOpen = !settingsOpen; lastClick = "settings"; }
            HudTheme.Tip(bSet, "Master / SFX / music / ambience volume, mute, HUD size and coach hints.");
            by += bh + gap;
            float hw2 = (bw - 8f) * 0.5f;
            Rect bRestart = HudTheme.R(bx, by, hw2, bh);
            if (HudTheme.Button(bRestart, "RESTART CAMPAIGN", true, HudTheme.Red))
            {
                lastClick = "restart";
                pauseOpen = false; settingsOpen = false;
                bool ok = boot != null && boot.RestartCampaign();
                ShowToast(ok ? "Campaign restarted \u2014 fresh Senne Quarter." : "Restart failed.", !ok);
                aiState = null;
            }
            HudTheme.Tip(bRestart, "Restart a fresh local campaign with the same seed (current unsaved progress is lost).");
            Rect bTitle = HudTheme.R(bx + hw2 + 8f, by, hw2, bh);
            if (HudTheme.Button(bTitle, "QUIT TO TITLE", true, HudTheme.Amber))
            {
                lastClick = "to_title";
                AudioDirector.SaveSettings(); SaveHackathonPrefs();
                if (boot != null) boot.ReturnToTitle();
            }
            HudTheme.Tip(bTitle, "Stop autopilot and return to the title screen (autosave keeps the campaign).");
            by += bh + gap + 4f;
            if (settingsOpen)
            {
                Rect sp = HudTheme.R(bx - 8f, by, bw + 16f, 214f);
                Block(sp);
                HudTheme.Panel(sp, HudTheme.A( HudTheme.BgGlassDeep, 0.9f), HudTheme.A(HudTheme.Border, 0.8f), 3);
                DrawSettingsBlock(bx + 4f, by + 10f, bw - 8f);
            }
            else
            {
                HudTheme.LabelC(HudTheme.R(bx, by, bw, 30f), "Esc resumes \u00b7 Space resumes \u00b7 F2 AI XO\nSave folder: " + HudTheme.Fit(controller.SaveDir, HudTheme.Tiny, Px(bw)), HudTheme.TinyWrap, HudTheme.Muted);
            }
            if (ev != null && ev.type == EventType.KeyDown && GUI.enabled)
            {
                // number keys 1..4 adjust the master volume only while settings is open (accessibility shortcut)
                if (settingsOpen && ev.keyCode >= KeyCode.Alpha1 && ev.keyCode <= KeyCode.Alpha4)
                {
                    float v = (ev.keyCode - KeyCode.Alpha0) * 0.25f;
                    AudioDirector.MasterVol = v; AudioDirector.Muted = false; AudioDirector.SaveSettings();
                    ev.Use();
                }
            }
        }

        // ================================================================ COACH-MARK CARD
        void DrawCoachMark()
        {
            if (hintsOff || snap == null || controller == null) return;
            if (snap.Objectives == null) return;
            ObjectiveItem cur = null;
            for (int i = 0; i < snap.Objectives.Count; i++)
            {
                ObjectiveItem o = snap.Objectives[i];
                if (o == null) continue;
                if (o.Active) { cur = o; break; }
                if (!o.Done && cur == null) cur = o;
            }
            if (cur == null || cur.Index < 1 || cur.Index > CoachTitles.Length) return;
            if (cur.Index <= coachDismissedThrough) return;
            if (ActiveTier() != 0) return;
            int idx = cur.Index - 1;
            Rect r = HudTheme.R(316f, 54f, 728f, 86f);
            Block(r);
            HudTheme.Panel(r, HudTheme.Hex("#101612", 0.95f), HudTheme.Amber, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(r.x + Px(4f), r.y + Px(8f), Px(3f), r.height - Px(16f)), HudTheme.Amber);
            float x = r.x + Px(14f), y = r.y + Px(8f);
            HudTheme.Label(new Rect(x, y, Px(280f), Px(15f)), "COACH  \u00b7  STEP " + cur.Index + " OF 12", HudTheme.LabelCaps10, HudTheme.Amber);
            HudTheme.Label(new Rect(x + Px(150f), y, Px(360f), Px(15f)), HudTheme.Fit("OBJECTIVE: " + (cur.Text ?? ""), HudTheme.LabelCaps10, Px(360f)), HudTheme.LabelCaps10, HudTheme.Muted);
            HudTheme.Label(new Rect(x, y + Px(17f), Px(420f), Px(20f)), CoachTitles[idx], HudTheme.HeaderSm, HudTheme.Text);
            HudTheme.Label(new Rect(x, y + Px(38f), r.width - Px(226f), Px(44f)), CoachBodies[idx], HudTheme.SmallWrap, HudTheme.Sand);
            // right-hand buttons
            float bw = 62f, bh2 = 24f, bx = 728f - 64f - 64f + 10f + 64f; // computed in ref coords below
            Rect bAi = HudTheme.R(316f + 728f - 206f, 54f + 10f, 62f, 24f);
            if (HudTheme.Button(bAi, "AI XO", true, HudTheme.Cyan, aiXoOpen)) { aiXoOpen = !aiXoOpen; aiRefreshAt = 0f; lastClick = "coach_ai"; }
            HudTheme.Tip(bAi, "Open AI XO (F2): the advisor can execute this step for you.");
            Rect bOk = HudTheme.R(316f + 728f - 140f, 54f + 10f, 62f, 24f);
            if (HudTheme.Button(bOk, "GOT IT", true, HudTheme.Green)) { coachDismissedThrough = Math.Max(coachDismissedThrough, cur.Index); AudioDirector.Ui("click"); lastClick = "coach_next"; }
            HudTheme.Tip(bOk, "Dismiss this hint until the next objective.");
            Rect bSkip = HudTheme.R(316f + 728f - 206f, 54f + 40f, 192f, 22f);
            if (HudTheme.Button(bSkip, "SKIP ALL HINTS", true, HudTheme.Muted)) { hintsOff = true; SaveHackathonPrefs(); AudioDirector.Ui("click"); lastClick = "coach_skip"; }
            HudTheme.Tip(bSkip, "Hide coach-marks only. The full checklist stays in OBJECTIVES (O). Re-enable in Settings.");
            Rect bObj = HudTheme.R(316f + 728f - 206f, 54f + 64f, 192f, 18f);
            HudTheme.LabelC(bObj, "F2 AI XO  \u00b7  F1 CONTROLS  \u00b7  O OBJECTIVES", HudTheme.LabelCaps10, HudTheme.Muted);
        }

        // ================================================================ AI AUTOPILOT BANNER
        void DrawAutopilotBanner()
        {
            Rect r = HudTheme.R(316f, 54f, 728f, 26f);
            Block(r);
            HudTheme.Panel(r, HudTheme.Hex("#0E1A12", 0.95f), HudTheme.Green, 3);
            string txt = "AI AUTOPILOT ON  \u00b7  heuristic commander issuing orders (steps: " + controller.AutopilotSteps + ")  \u00b7  F2 review / switch off  \u00b7  manual orders still work";
            HudTheme.LabelC(r, txt, HudTheme.LabelCaps10, HudTheme.Green);
        }

        // ================================================================ AI XO PANEL
        void DrawAiXoPanel()
        {
            AiAdvisorState st = GetAiState();
            int nAdv = st != null && st.Advice != null ? st.Advice.Count : 0;
            int nFc = st != null && st.Forecast != null ? Math.Min(4, st.Forecast.Count) : 0;
            float ph = Mathf.Clamp(118f + nAdv * 104f + 24f + nFc * 18f + 44f, 280f, 600f);
            float pw = 680f, px = 360f, py = 84f;
            Rect p = HudTheme.R(px, py, pw, ph);
            Block(p);
            HudTheme.Panel(p, HudTheme.Hex("#0D1412", 0.97f), HudTheme.Cyan, 4);
            if (HudTheme.IsRepaint) HudTheme.Fill(new Rect(p.x + Px(6f), p.y + Px(2f), p.width - Px(12f), Px(3f)), HudTheme.Cyan);
            float x = px + 18f, w = pw - 36f, y = py + 12f;
            HudTheme.Label(HudTheme.R(x, y, w - 40f, 22f), "AI XO  \u00b7  COMMAND ADVISOR & AUTOPILOT", HudTheme.Header, HudTheme.Cyan);
            Rect bClose = HudTheme.R(px + pw - 46f, py + 8f, 34f, 26f);
            if (HudTheme.Button(bClose, "X", true, HudTheme.Muted)) { aiXoOpen = false; lastClick = "ai_close"; }
            HudTheme.Tip(bClose, "Close AI XO (F2).");
            y += 26f;
            if (st == null)
            {
                HudTheme.Label(HudTheme.R(x, y, w, 24f), "Advisor unavailable.", HudTheme.Body, HudTheme.Muted);
                return;
            }
            HudTheme.Label(HudTheme.R(x, y, w - 210f, 16f), HudTheme.Fit((st.TierLine ?? "").ToUpperInvariant() + "  \u00b7  INTENT: " + (st.Intent ?? ""), HudTheme.LabelCaps10, Px(w - 210f)), HudTheme.LabelCaps10, HudTheme.Amber);
            Rect bAuto = HudTheme.R(px + pw - 206f, y - 4f, 188f, 26f);
            if (HudTheme.Button(bAuto, controller.Autopilot ? "AUTOPILOT: ON (STOP)" : "AUTOPILOT: OFF (RUN)", true, controller.Autopilot ? HudTheme.Green : HudTheme.Amber, controller.Autopilot)) { ToggleAutopilot(); }
            HudTheme.Tip(bAuto, "AUTOPILOT hands the local + regional loop to the heuristic commander bot (SimBots / RegionalBot policy).\nIt steps every 40 ticks through the public sim command API, answers event modals with the default option and can be switched off at any moment.");
            y += 22f;
            // advice cards
            float cardH = 96f;
            for (int i = 0; i < st.Advice.Count; i++)
            {
                AiAdvice a = st.Advice[i];
                if (a == null) continue;
                Rect cr = HudTheme.R(x, y, w, cardH);
                HudTheme.Panel(cr, HudTheme.A(HudTheme.BgRaised, 0.90f), HudTheme.A(i == 0 ? HudTheme.Green : HudTheme.Border, 0.75f), 3);
                Color tagCol = i == 0 ? HudTheme.Green : HudTheme.Cyan;
                HudTheme.Label(HudTheme.R(x + 10f, y + 6f, 132f, 16f), (a.Tag ?? "TIP") + "  \u00b7  " + Mathf.RoundToInt(a.Confidence * 100f) + "%", HudTheme.LabelCaps10, tagCol);
                HudTheme.Label(HudTheme.R(x + 144f, y + 4f, w - 250f, 20f), HudTheme.Fit(a.Title ?? "", HudTheme.HeaderSm, Px(w - 250f)), HudTheme.HeaderSm, HudTheme.Text);
                HudTheme.Label(HudTheme.R(x + 10f, y + 24f, w - 20f, 16f), HudTheme.Fit(a.Detail ?? "", HudTheme.Small, Px(w - 20f)), HudTheme.Small, HudTheme.Sand);
                HudTheme.Label(HudTheme.R(x + 10f, y + 42f, w - 20f, 46f), a.Why ?? "", HudTheme.TinyWrap, HudTheme.Muted);
                if (a.Execute != null)
                {
                    Rect be = HudTheme.R(x + w - 108f, y + 8f, 98f, 28f);
                    if (HudTheme.Button(be, a.OpenTab != null && a.OpenTab.Length > 0 ? "OPEN " + a.OpenTab.ToUpperInvariant() : "EXECUTE", true, tagCol, i == 0)) { ExecuteAdvice(a); }
                    HudTheme.Tip(be, "Let the AI XO perform: " + a.Title + "\nIssued through the same validated command API as manual orders; refusals are reported safely.");
                }
                else
                {
                    Rect be = HudTheme.R(x + w - 108f, y + 8f, 98f, 28f);
                    HudTheme.LabelC(be, "ADVISORY", HudTheme.LabelCaps10, HudTheme.Muted);
                }
                y += cardH + 8f;
            }
            // forecast footer
            float fy = y + 4f;
            HudTheme.Label(HudTheme.R(x, fy, w, 14f), "WARGAME FORECAST", HudTheme.LabelCaps10, HudTheme.Amber);
            fy += 18f;
            for (int i = 0; i < st.Forecast.Count && i < 4; i++)
            {
                HudTheme.Label(HudTheme.R(x, fy, w, 16f), "\u203a  " + st.Forecast[i], HudTheme.Small, HudTheme.Text);
                fy += 18f;
            }
            HudTheme.Label(HudTheme.R(x, fy + 4f, w, 16f), "Offline heuristic planner \u00b7 reads the live deterministic sim every 0.6 s \u00b7 no network \u00b7 F2 toggles this panel", HudTheme.LabelCaps10, HudTheme.Muted);
            HudTheme.Label(HudTheme.R(x, fy + 22f, w, 14f), "Audio: " + AudioDirector.StatusLine(), HudTheme.Tiny, HudTheme.Muted);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// Recovery Tide gameplay controller (R8a2): drives the RecoverySim clock on unscaled real time, maps zone-0 sim state to
    /// WorldView.SyncEntities() every frame, and handles world input (LMB select / build placement, RMB smart orders,
    /// hotkeys). The full IMGUI HUD (R8b) sits on top of this through the public hooks below:
    ///   data:   Sim, SelectedUnitIds, InspectBuildingId, InspectSiteId, InspectRaiderId, BuildType, HoverTile,
    ///           SelectionCentre(), SelectionInfo, LastActionText, DemoPaused, FirstEventModal(), ControlsSummary()
    ///   calls:  SyncNow(), HandleHudAction(action, arg), SelectUnits(ids), ClearSelection(), BeginBuild(type),
    ///           CancelBuild(), PlaceAt(tx,ty,keepMode), TogglePause(), CycleSpeed(), SaveSlot(slot), LoadSlot(slot)
    ///   events: onHotkey(key), onHudAction(action), PointerOverHud(screenPos), InputBlocked
    /// Sim loop: tickAcc += min(unscaledDt, 0.25) * speed; Tick() per 0.05 s while playing, not paused, no blocking modal
    /// and not DemoPaused. CameraRig.RightClicked drives the smart-order click (camera owns right-drag orbit).
    /// </summary>
    public class GameController : MonoBehaviour
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ================================================================ R8b HUD hooks
        /// <summary>Forwarded keys: "f1" (controls overlay), "esc" (nothing left to cancel), "b","l","u","t","k","j","v","i","o","h" (HUD panels).</summary>
        public Action<string> onHotkey;
        /// <summary>Action-name notifications from the world layer ("pause","speed","select","inspect_building","build_begin","build_placed","build_cancel","order_attack","order_move", ...).</summary>
        public Action<string> onHudAction;
        /// <summary>R8b: return true when the screen point (Input.mousePosition space, bottom-left origin) is over a HUD panel; world clicks/hover are ignored there.</summary>
        public Func<Vector2, bool> PointerOverHud;
        /// <summary>R8b: set true while a HUD text field / blocking panel owns the keyboard (hotkeys are ignored).</summary>
        public bool InputBlocked;

        // ---- H3: AI XO autopilot (heuristic commander policy driven only through the public sim command API)
        bool autopilot;
        RecoveryTide.SimTests.RegionalBotResult autoRb;
        int autopilotSteps;
        /// <summary>AI AUTOPILOT: when on, the heuristic commander bot steps every 40 ticks (local + regional policy).</summary>
        public bool Autopilot
        {
            get { return autopilot; }
            set
            {
                if (autopilot == value) return;
                autopilot = value;
                if (value && autoRb == null) autoRb = new RecoveryTide.SimTests.RegionalBotResult();
                lastActionText = value ? "AI AUTOPILOT ON \u2014 heuristic commander is issuing orders." : "AI AUTOPILOT OFF \u2014 manual control.";
                FireHud(value ? "autopilot_on" : "autopilot_off");
            }
        }
        public int AutopilotSteps { get { return autopilotSteps; } }

        // ---- R17 combat FX shot detection (purely visual; reads sim state, never mutates it)
        readonly Dictionary<int, double> fxUnitCd = new Dictionary<int, double>();
        readonly Dictionary<int, double> fxRaiderCd = new Dictionary<int, double>();
        readonly Dictionary<int, double[]> fxRaiderPos = new Dictionary<int, double[]>();
        long fxLastTick = -1;

        // ================================================================ wiring
        Boot boot;
        RecoverySim sim;
        WorldView view;
        CameraRig cam;
        int zoneId;

        // ================================================================ runtime state
        double tickAcc;
        bool demoPaused;
        string buildType = "";
        int inspectBuildingId = -1, inspectSiteId = -1, inspectRaiderId = -1;
        readonly List<int> selected = new List<int>();
        readonly int[][] groups = new int[10][];
        bool hasHover;
        int hoverTx, hoverTy;
        string ghostReason = "";
        string lastActionText = "";
        int coreX = 48, coreY = 48;
        int forcedMaxTier = -1;            // R10c demos: preview-only override when the sim cannot yet reach a tier (logged "forced-tier")

        // facing + last-position tracking (key = 100000 + unitId / 200000 + raiderId)
        readonly Dictionary<int, float> unitRot = new Dictionary<int, float>();
        readonly Dictionary<int, float> raiderRot = new Dictionary<int, float>();
        readonly Dictionary<int, double[]> lastPos = new Dictionary<int, double[]>();
        readonly List<EntityView> views = new List<EntityView>(256);

        static readonly KeyCode[] HudKeys = new KeyCode[]
        {
            KeyCode.B, KeyCode.L, KeyCode.U, KeyCode.T, KeyCode.K, KeyCode.J, KeyCode.V, KeyCode.I, KeyCode.O, KeyCode.H
        };
        static readonly string[] HudKeyNames = new string[] { "b", "l", "u", "t", "k", "j", "v", "i", "o", "h" };

        // ================================================================ public hooks (R8b)
        public RecoverySim Sim { get { return sim; } }
        public WorldView View { get { return view; } }
        public CameraRig Cam { get { return cam; } }
        public Boot Boot { get { return boot; } }
        public int ZoneId { get { return zoneId; } }
        public int CoreX { get { return coreX; } }
        public int CoreY { get { return coreY; } }
        public IList<int> SelectedUnitIds { get { return selected; } }
        public int[] SelectedUnitIdsArray() { return selected.ToArray(); }
        public int InspectBuildingId { get { return inspectBuildingId; } }
        public int InspectSiteId { get { return inspectSiteId; } }
        public int InspectRaiderId { get { return inspectRaiderId; } }
        public string BuildType { get { return buildType; } }
        public bool InBuildMode { get { return !string.IsNullOrEmpty(buildType); } }
        public bool HasHoverTile { get { return hasHover; } }
        /// <summary>Tile corner (x = tx, y = ty) under the cursor; (-1,-1) when none.</summary>
        public Vector2 HoverTile { get { return hasHover ? new Vector2(hoverTx, hoverTy) : new Vector2(-1f, -1f); } }
        /// <summary>Why the current ghost position is blocked ("" when legal or not in build mode).</summary>
        public string GhostReason { get { return ghostReason; } }
        public string LastActionText { get { return lastActionText; } set { lastActionText = value ?? ""; } }
        public bool DemoPaused { get { return demoPaused; } set { demoPaused = value; if (value) tickAcc = 0.0; } }
        public bool SimRunning { get { return IsSimRunning(); } }
        /// <summary>R10c: preview-only camera unlock override (-1 = live CommandLevel). Set by Boot demos when the sim cannot yet reach a tier.</summary>
        public int ForcedMaxTier { get { return forcedMaxTier; } set { forcedMaxTier = value; SyncCameraUnlock(); } }
        public double TickAccumulator { get { return tickAcc; } }
        public int EntityViewCount { get { return views.Count; } }
        public bool HasInspect { get { return inspectBuildingId >= 0 || inspectSiteId >= 0 || inspectRaiderId >= 0; } }

        /// <summary>Selection + inspect DTO for the HUD (SelectionUnitInfo / SelectionBuildingInfo / SelectionSiteInfo / RaiderIds).</summary>
        public RecoveryTide.Sim.SelectionInfo SelectionInfo { get { return BuildSelectionInfo(); } }

        public static string ControlsSummary()
        {
            return "LMB select \u00b7 Shift+LMB add/toggle \u00b7 RMB smart order (attack / repair / haul / recover / restore / deliver / move) \u00b7 " +
                   "Space pause \u00b7 Tab speed 1x/2x/4x \u00b7 X stop \u00b7 Esc cancel build / deselect \u00b7 Ctrl+1..9 group, 1..9 recall \u00b7 " +
                   "WASD pan \u00b7 Q/E orbit \u00b7 R/F tilt \u00b7 Wheel zoom \u00b7 P ortho/persp \u00b7 C centre selection \u00b7 Home reset \u00b7 F1 help";
        }

        // ================================================================ lifecycle
        void OnDestroy()
        {
            if (cam != null) cam.RightClicked -= OnRightClicked;
        }

        /// <summary>Wires the controller to the boot, sim, world view and camera rig (called once by Boot.BuildWorld).</summary>
        public void Setup(Boot boot, RecoverySim sim, WorldView view, CameraRig cam)
        {
            this.boot = boot;
            this.view = view;
            this.cam = cam;
            AdoptSim(sim, false);
            if (cam != null)
            {
                cam.centreSelection = SelectionCentre;
                cam.RightClicked -= OnRightClicked;
                cam.RightClicked += OnRightClicked;
            }
            tickAcc = 0.0;
            SyncCameraUnlock();
            SyncNow();
        }

        /// <summary>
        /// R13a: raises CameraRig.maxUnlockedTier from live sim progress every frame (L0 LOCAL .. L4 GLOBAL = Meta.CommandLevel)
        /// and feeds the lock-hint progress numbers (regions secured in the focused country / countries combined in its continent).
        /// </summary>
        public void SyncCameraUnlock()
        {
            if (cam == null || sim == null || sim.State == null) return;
            CampaignState st = sim.State;
            int lvl = CameraMath.ClampTier(st.Meta.CommandLevel);
            int mx = lvl;
            if (forcedMaxTier >= 0 && forcedMaxTier > mx) mx = CameraMath.ClampTier(forcedMaxTier);
            cam.maxUnlockedTier = mx;
            if (st.Meta != null && st.Zones != null && st.Regions != null && st.Countries != null && st.Continents != null)
            {
                int fz = Mathf.Clamp(st.Meta.FocusZone, 0, Ids.ZoneCount - 1);
                int fc = Ids.CountryOfZone(fz), fct = Ids.ContinentOfZone(fz);
                int regs = 0;
                for (int r = 0; r < Ids.RegionsPerCountry; r++)
                {
                    int rid = fc * Ids.RegionsPerCountry + r;
                    if (rid < st.Regions.Count && st.Regions[rid] != null && st.Regions[rid].Combined) regs++;
                }
                cam.lockRegionsSecured = CameraMath.RegionsProgress(regs);
                int ctry = 0;
                for (int k = 0; k < Ids.CountriesPerContinent; k++)
                {
                    int cid = fct * Ids.CountriesPerContinent + k;
                    if (cid < st.Countries.Count && st.Countries[cid] != null && st.Countries[cid].Combined) ctry++;
                }
                cam.lockCountriesCombined = ctry;
            }
        }

        void AdoptSim(RecoverySim ns, bool keepSelection)
        {
            sim = ns;
            zoneId = 0;
            if (sim != null)
            {
                int dz = sim.DirectZoneId();
                zoneId = dz >= 0 ? dz : 0;
            }
            if (view != null && view.Layout != null) { coreX = view.Layout.CoreX; coreY = view.Layout.CoreY; }
            if (!keepSelection) { selected.Clear(); }
            inspectBuildingId = -1; inspectSiteId = -1; inspectRaiderId = -1;
            buildType = "";
            unitRot.Clear(); raiderRot.Clear(); lastPos.Clear();
            tickAcc = 0.0;
            autoRb = null; forcedMaxTier = -1;
            fxUnitCd.Clear(); fxRaiderCd.Clear(); fxRaiderPos.Clear(); fxLastTick = -1;
            if (view != null) view.fxPaused = false;
            PruneSelection(Zone());
        }

        /// <summary>H2/H3: swap the live sim (restart campaign / scenario) keeping the controller + world views wired.</summary>
        public void ReplaceSim(RecoverySim ns)
        {
            if (ns == null) return;
            AdoptSim(ns, false);
            SyncCameraUnlock();
            SyncNow();
        }

        bool IsSimRunning()
        {
            if (sim == null || demoPaused) return false;
            MetaState m = sim.State.Meta;
            if (m.Paused) return false;
            if (m.Outcome != "playing") return false;
            if (sim.HasBlockingModal()) return false;
            return true;
        }

        void Update()
        {
            if (sim == null) return;
            try
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
                if (dt < 0f) dt = 0f;
                SyncCameraUnlock();
                if (view != null) view.fxPaused = !IsSimRunning();
                if (autopilot && sim.HasBlockingModal() && sim.State.Meta.Outcome == "playing")
                {
                    // AI autopilot answers local event modals with the default (accept/share) choice so a hands-off demo never stalls.
                    RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                }
                if (IsSimRunning())
                {
                    int speed = sim.State.Meta.Speed;
                    if (speed != 2 && speed != 4) speed = 1;
                    tickAcc += dt * speed;
                    if (tickAcc > 1.0) tickAcc = 1.0;
                    int guard = 0;
                    while (tickAcc >= RecoverySim.DT - 1e-9 && IsSimRunning() && guard < 40)
                    {
                        if (autopilot && sim.TickCount % 40 == 0)
                        {
                            if (autoRb == null) autoRb = new RecoveryTide.SimTests.RegionalBotResult();
                            RecoveryTide.SimTests.RegionalBot.LiveStep(sim, autoRb, false);
                            autopilotSteps++;
                        }
                        sim.Tick();
                        tickAcc -= RecoverySim.DT;
                        guard++;
                    }
                    if (!IsSimRunning()) tickAcc = 0.0;
                }
                else tickAcc = 0.0;

                UpdateHover();
                HandleHotkeys();
                HandleMouse();
                SyncEntities();
            }
            catch (Exception e)
            {
                Debug.LogError("[RecoveryTide] GameController.Update: " + e);
            }
        }

        // ================================================================ sim ticking (demos / --sim-to)
        /// <summary>Ticks the sim (no input) until Now &gt;= seconds, or a blocking modal / outcome stops it. Returns ticks run.</summary>
        public int TickSimTo(double seconds)
        {
            if (sim == null) return 0;
            MetaState m = sim.State.Meta;
            m.Paused = false;
            int n = 0;
            int cap = 400000;
            while (sim.Now + 1e-9 < seconds && n < cap)
            {
                if (m.Outcome != "playing" || sim.HasBlockingModal()) break;
                sim.Tick();
                n++;
            }
            tickAcc = 0.0;
            return n;
        }

        /// <summary>Runs ticks until the predicate says stop (or cap ticks). The predicate is evaluated after each tick.</summary>
        public int TickUntil(Func<bool> stop, int cap)
        {
            if (sim == null || stop == null) return 0;
            MetaState m = sim.State.Meta;
            m.Paused = false;
            int n = 0;
            while (n < cap)
            {
                if (m.Outcome != "playing" || sim.HasBlockingModal()) break;
                sim.Tick();
                n++;
                if (stop()) break;
            }
            tickAcc = 0.0;
            return n;
        }

        // ================================================================ helpers: zone lookups
        ZoneState Zone()
        {
            if (sim == null) return null;
            if (sim.State != null && sim.State.Zones != null && zoneId >= 0 && zoneId < sim.State.Zones.Count)
            {
                ZoneState z0 = sim.State.Zones[zoneId];
                if (z0 != null && z0.Id == zoneId) return z0;
            }
            return sim.GetZone(zoneId);
        }

        static UnitState FindUnit(ZoneState z, int id)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Id == id) return z.Units[i];
            return null;
        }

        static BuildingState FindBuilding(ZoneState z, int id)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Id == id) return z.Buildings[i];
            return null;
        }

        static SiteState FindSite(ZoneState z, int id)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Id == id) return z.Sites[i];
            return null;
        }

        static RaiderState FindRaider(ZoneState z, int id)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Raiders.Count; i++) if (z.Raiders[i].Id == id && z.Raiders[i].Hp > 0) return z.Raiders[i];
            return null;
        }

        static double CargoTotal(double[] a)
        {
            if (a == null) return 0.0;
            double t = 0.0;
            for (int i = 0; i < a.Length; i++) t += a[i];
            return t;
        }

        static double Dist2(double ax, double ay, double bx, double by)
        {
            double dx = ax - bx, dy = ay - by;
            return dx * dx + dy * dy;
        }

        static bool InFootprint(int tx, int ty, double x, double y, double pad)
        {
            return x >= tx - pad && x <= tx + 2.0 + pad && y >= ty - pad && y <= ty + 2.0 + pad;
        }

        static string SiteName(SiteState s)
        {
            if (s == null) return "site";
            if (s.Key)
            {
                Balance.Sites.KeySiteDef kd = T.KeyPoi(s.Kind);
                if (kd != null && !string.IsNullOrEmpty(kd.Name)) return kd.Name;
            }
            else
            {
                Balance.Sites.SiteDef sd = T.Poi(s.Kind);
                if (sd != null && !string.IsNullOrEmpty(sd.Name)) return sd.Name;
            }
            return s.Kind;
        }

        // ---- picking (tile coordinates in, sim state out)
        static RaiderState PickRaider(ZoneState z, double x, double y, double radius)
        {
            if (z == null) return null;
            RaiderState best = null; double bestD = radius * radius;
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r.Hp <= 0) continue;
                double d = Dist2(r.X, r.Y, x, y);
                double rr = radius + (r.Kind == "column" ? 0.35 : 0.0);
                if (d <= rr * rr && d < bestD) { bestD = d; best = r; }
            }
            return best;
        }

        static UnitState PickUnit(ZoneState z, double x, double y, double radius)
        {
            if (z == null) return null;
            UnitState best = null; double bestD = radius * radius;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0) continue;
                double d = Dist2(u.X, u.Y, x, y);
                if (d <= bestD) { bestD = d; best = u; }
            }
            return best;
        }

        static BuildingState PickBuilding(ZoneState z, double x, double y)
        {
            if (z == null) return null;
            BuildingState best = null; double bestD = 1e9;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
                double d = Dist2(cx, cy, x, y);
                if ((InFootprint(b.Tx, b.Ty, x, y, 0.2) || d <= 1.85 * 1.85) && d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        static SiteState PickSite(ZoneState z, double x, double y)
        {
            if (z == null) return null;
            SiteState best = null; double bestD = 1e9;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                double cx = s.Tx + 1.0, cy = s.Ty + 1.0;
                double d = Dist2(cx, cy, x, y);
                if ((InFootprint(s.Tx, s.Ty, x, y, 0.2) || d <= 1.95 * 1.95) && d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        static bool IsDeliverBuilding(string type)
        {
            return type == "depot" || type == "hq" || type == "camp";
        }

        // ================================================================ ground picking / hover
        bool PickGround(Vector3 screen, out double tx, out double ty)
        {
            tx = 0.0; ty = 0.0;
            if (cam == null || view == null) return false;
            double x0, y0;
            if (!cam.ScreenToTile(screen, 0.35f, out x0, out y0)) return false;
            // two ground-height refinement passes so picks stay accurate on displaced terrain
            for (int i = 0; i < 2; i++)
            {
                float gh = view.GroundHeight(x0, y0);
                double x1, y1;
                if (cam.ScreenToTile(screen, gh + 0.05f, out x1, out y1)) { x0 = x1; y0 = y1; }
            }
            tx = x0; ty = y0;
            return true;
        }

        bool OverHud(Vector3 screen)
        {
            if (PointerOverHud == null) return false;
            try { return PointerOverHud(new Vector2(screen.x, screen.y)); }
            catch (Exception) { return false; }
        }

        void UpdateHover()
        {
            hasHover = false;
            ghostReason = "";
            Vector3 m = Input.mousePosition;
            if (OverHud(m)) return;
            double tx, ty;
            if (!PickGround(m, out tx, out ty)) return;
            int ix = (int)Math.Floor(tx), iy = (int)Math.Floor(ty);
            if (ix < 0 || iy < 0 || ix >= WorldView.Size || iy >= WorldView.Size) return;
            hoverTx = ix; hoverTy = iy; hasHover = true;
            if (!string.IsNullOrEmpty(buildType) && sim != null)
            {
                string reason;
                if (!sim.CanPlace(zoneId, buildType, ix, iy, out reason)) ghostReason = reason ?? "";
            }
        }

        // ================================================================ hotkeys
        void HandleHotkeys()
        {
            if (InputBlocked) return;
            if (Input.GetKeyDown(KeyCode.F1))
            {
                if (onHotkey != null) onHotkey("f1");
                else lastActionText = ControlsSummary();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F2))
            {
                if (onHotkey != null) onHotkey("f2");
                return;
            }
            if (sim.HasBlockingModal())
            {
                // R8b HUD owns modal choices; only forward Esc so it can close/dismiss its panels
                if (Input.GetKeyDown(KeyCode.Escape) && onHotkey != null) onHotkey("esc");
                return;
            }

            // control groups: Ctrl+1..9 assign, 1..9 recall
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            for (int d = 1; d <= 9; d++)
            {
                if (!Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + d))) continue;
                if (ctrl)
                {
                    groups[d] = selected.ToArray();
                    lastActionText = "Group " + d + " assigned (" + groups[d].Length + " unit" + (groups[d].Length == 1 ? "" : "s") + ").";
                    FireHud("group_assign");
                }
                else if (groups[d] != null && groups[d].Length > 0)
                {
                    ZoneState z = Zone();
                    selected.Clear();
                    for (int i = 0; i < groups[d].Length; i++)
                    {
                        UnitState u = FindUnit(z, groups[d][i]);
                        if (u != null && u.Hp > 0 && !selected.Contains(u.Id)) selected.Add(u.Id);
                    }
                    ClearInspect();
                    if (selected.Count > 0) lastActionText = "Group " + d + " recalled (" + selected.Count + ").";
                    FireHud("select");
                }
            }

            if (Input.GetKeyDown(KeyCode.Space)) TogglePause();
            if (Input.GetKeyDown(KeyCode.Tab)) CycleSpeed();
            if (Input.GetKeyDown(KeyCode.X)) StopSelected();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (InBuildMode) CancelBuild();
                else if (selected.Count > 0 || HasInspect) ClearSelection();
                else if (onHotkey != null) onHotkey("esc");
                else lastActionText = ControlsSummary();
                return;
            }
            for (int i = 0; i < HudKeys.Length; i++)
            {
                if (Input.GetKeyDown(HudKeys[i]) && onHotkey != null) onHotkey(HudKeyNames[i]);
            }
        }

        public void TogglePause()
        {
            if (sim == null) return;
            if (demoPaused)
            {
                demoPaused = false;
                sim.SetPaused(false);
                lastActionText = "Resumed.";
            }
            else
            {
                sim.TogglePaused();
                lastActionText = sim.State.Meta.Paused ? "Paused." : "Resumed.";
            }
            FireHud("pause");
        }

        public void CycleSpeed()
        {
            if (sim == null) return;
            int s = sim.State.Meta.Speed;
            int ns = s == 1 ? 2 : (s == 2 ? 4 : 1);
            sim.SetSpeed(ns);
            lastActionText = "Sim speed x" + ns + ".";
            FireHud("speed");
        }

        void StopSelected()
        {
            PruneSelection(Zone());
            if (selected.Count == 0) { lastActionText = "No units selected."; return; }
            if (sim.IssueStop(selected.ToArray())) { lastActionText = "Stop order."; FireHud("order_stop"); }
            else { lastActionText = "Stop order refused."; FireHud("order_denied"); }
        }

        // ================================================================ mouse
        void HandleMouse()
        {
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetMouseButtonDown(0))
            {
                if (InputBlocked) return;
                Vector3 m = Input.mousePosition;
                if (OverHud(m)) return;
                if (sim.HasBlockingModal()) return;
                HandleLeftClick(m, shift);
            }
        }

        void HandleLeftClick(Vector3 screen, bool shift)
        {
            double tx, ty;
            if (!PickGround(screen, out tx, out ty)) return;
            if (InBuildMode)
            {
                int ix = (int)Math.Floor(tx), iy = (int)Math.Floor(ty);
                if (ix < 0 || iy < 0 || ix >= WorldView.Size || iy >= WorldView.Size) return;
                PlaceAt(ix, iy, shift);
                return;
            }
            ZoneState z = Zone();
            if (z == null) return;

            UnitState pu = PickUnit(z, tx, ty, 0.85);
            if (pu != null)
            {
                ClearInspect();
                if (shift)
                {
                    if (selected.Contains(pu.Id)) selected.Remove(pu.Id); else selected.Add(pu.Id);
                }
                else
                {
                    selected.Clear();
                    selected.Add(pu.Id);
                }
                lastActionText = (string.IsNullOrEmpty(pu.Name) ? pu.Kind + "-" + pu.Id : pu.Name) + (selected.Contains(pu.Id) ? " selected." : " deselected.");
                FireHud("select");
                SyncNow();
                return;
            }

            BuildingState pb = PickBuilding(z, tx, ty);
            if (pb != null)
            {
                selected.Clear();
                inspectBuildingId = pb.Id; inspectSiteId = -1; inspectRaiderId = -1;
                BuildingDef bd = T.Building(pb.Type);
                lastActionText = "Inspecting " + (bd != null ? bd.Name : pb.Type) + ".";
                FireHud("inspect_building");
                SyncNow();
                return;
            }

            SiteState ps = PickSite(z, tx, ty);
            if (ps != null)
            {
                selected.Clear();
                inspectBuildingId = -1; inspectSiteId = ps.Id; inspectRaiderId = -1;
                lastActionText = "Inspecting " + SiteName(ps) + " (" + ps.State + ").";
                FireHud("inspect_site");
                SyncNow();
                return;
            }

            RaiderState pr = PickRaider(z, tx, ty, 1.0);
            if (pr != null)
            {
                selected.Clear();
                inspectBuildingId = -1; inspectSiteId = -1; inspectRaiderId = pr.Id;
                RaiderDef rd = T.Raider(pr.Kind);
                lastActionText = "Inspecting " + (rd != null ? rd.Name : pr.Kind) + ".";
                FireHud("inspect_raider");
                SyncNow();
                return;
            }

            if (selected.Count > 0 || HasInspect)
            {
                ClearSelection();
                lastActionText = "";
                FireHud("deselect");
                SyncNow();
            }
        }

        // ================================================================ right-click smart order
        void OnRightClicked(Vector3 screenPos)
        {
            try
            {
                if (sim == null || InputBlocked) return;
                if (OverHud(screenPos)) return;
                if (sim.HasBlockingModal()) return;
                if (InBuildMode) { CancelBuild(); return; }
                double tx, ty;
                if (!PickGround(screenPos, out tx, out ty)) return;
                SmartOrder(tx, ty);
                SyncEntities();
            }
            catch (Exception e)
            {
                Debug.LogError("[RecoveryTide] GameController.OnRightClicked: " + e);
            }
        }

        void SmartOrder(double tx, double ty)
        {
            ZoneState z = Zone();
            if (z == null) return;
            PruneSelection(z);
            if (selected.Count == 0)
            {
                lastActionText = "Select units first (left-click, then right-click to give an order).";
                FireHud("order_none");
                return;
            }
            int[] ids = selected.ToArray();

            // 1. raider -> attack
            RaiderState r = PickRaider(z, tx, ty, 1.25);
            if (r != null)
            {
                if (sim.IssueAttack(ids, r.Id)) { lastActionText = "Attack order: raider #" + r.Id + "."; FireHud("order_attack"); return; }
                lastActionText = "No combat units in selection (SEC, APC, IFV or HEL required).";
                FireHud("order_denied");
                return;
            }

            // 2. building -> repair (if damaged) / deliver (depot, HQ, camp) / move to entrance
            BuildingState b = PickBuilding(z, tx, ty);
            if (b != null)
            {
                BuildingDef bd = T.Building(b.Type);
                string bname = bd != null ? bd.Name : b.Type;
                double maxHp = bd != null ? bd.Hp : 1.0;
                if (b.Built && !b.Destroyed && b.Hp < maxHp - 1e-6)
                {
                    if (sim.IssueRepair(ids, b.Id)) { lastActionText = "Repair order: " + bname + "."; FireHud("order_repair"); return; }
                }
                if (b.Built && !b.Destroyed && IsDeliverBuilding(b.Type))
                {
                    if (sim.IssueDeliver(ids, b.Id)) { lastActionText = "Deliver order: " + bname + "."; FireHud("order_deliver"); return; }
                    MoveOrder(ids, b.Tx + 1.0, b.Ty + 1.0);
                    return;
                }
                MoveOrder(ids, b.Tx + 1.0, b.Ty + 1.0);
                return;
            }

            // 3. site -> haul (cache) / recover (fresh) / restore (recovered key site) / move
            SiteState s = PickSite(z, tx, ty);
            if (s != null)
            {
                string sname = SiteName(s);
                double cache = CargoTotal(s.Cache);
                if (cache > 1e-9)
                {
                    if (sim.IssueHaul(ids, s.Id)) { lastActionText = "Haul order: " + sname + " cache."; FireHud("order_haul"); return; }
                }
                if (s.State == "Fresh")
                {
                    if (sim.IssueRecover(ids, s.Id)) { lastActionText = "Recover order: " + sname + "."; FireHud("order_recover"); return; }
                    lastActionText = "Engineer team required to recover " + sname + ".";
                    FireHud("order_denied");
                    return;
                }
                if (s.Key && s.State == "Recovered")
                {
                    if (sim.IssueRestore(ids, s.Id)) { lastActionText = "Restore order: " + sname + "."; FireHud("order_restore"); return; }
                    lastActionText = "Cannot restore " + sname + " (engineer team and resources required).";
                    FireHud("order_denied");
                    if (cache <= 1e-9) return;
                }
                if (cache > 1e-9)
                {
                    lastActionText = "No carrier in selection (TRK, RIG or HEL required to haul).";
                    FireHud("order_denied");
                    return;
                }
                MoveOrder(ids, s.Tx + 1.0, s.Ty + 1.0);
                return;
            }

            // 4. ground -> move
            MoveOrder(ids, tx, ty);
        }

        void MoveOrder(int[] ids, double x, double y)
        {
            if (sim.IssueMove(ids, x, y))
            {
                lastActionText = "Move order (" + x.ToString("0.0", Inv) + ", " + y.ToString("0.0", Inv) + ").";
                FireHud("order_move");
            }
            else
            {
                lastActionText = "Move order refused.";
                FireHud("order_denied");
            }
        }

        // ================================================================ build mode
        public void BeginBuild(string type)
        {
            if (sim == null) return;
            if (string.IsNullOrEmpty(type)) { CancelBuild(); return; }
            type = type.Trim();
            BuildingDef def = T.Building(type);
            if (def == null) { lastActionText = "Unknown building: " + type; FireHud("build_unavailable"); return; }
            string disabled = sim.BuildDisabledReason(zoneId, type);
            if (!string.IsNullOrEmpty(disabled))
            {
                lastActionText = disabled;
                FireHud("build_unavailable");
                return;
            }
            buildType = type;
            lastActionText = "Placing " + def.Name + " \u2014 left-click a free 2x2 tile (Shift keeps placing, Esc/right-click cancels).";
            FireHud("build_begin");
        }

        public void CancelBuild()
        {
            if (string.IsNullOrEmpty(buildType)) return;
            buildType = "";
            ghostReason = "";
            lastActionText = "Build cancelled.";
            FireHud("build_cancel");
            SyncNow();
        }

        /// <summary>Places the current build type at tile corner (tx, ty). keepMode = stay in build mode (Shift-click).</summary>
        public bool PlaceAt(int tx, int ty, bool keepMode)
        {
            if (sim == null || !InBuildMode) return false;
            if (tx < 0 || ty < 0 || tx >= WorldView.Size || ty >= WorldView.Size) return false;
            string reason;
            if (!sim.CanPlace(zoneId, buildType, tx, ty, out reason))
            {
                lastActionText = string.IsNullOrEmpty(reason) ? "Cannot build there." : reason;
                FireHud("build_denied");
                return false;
            }
            string type = buildType;
            int id = sim.PlaceBuilding(zoneId, type, tx, ty);
            if (id <= 0)
            {
                lastActionText = "Cannot build there.";
                FireHud("build_denied");
                return false;
            }
            BuildingDef def = T.Building(type);
            lastActionText = "Placed " + (def != null ? def.Name : type) + " site.";
            selected.Clear();
            inspectBuildingId = id; inspectSiteId = -1; inspectRaiderId = -1;
            if (!keepMode) { buildType = ""; ghostReason = ""; }
            FireHud("build_placed");
            SyncNow();
            return true;
        }

        // ================================================================ selection / inspect
        public void SelectUnits(int[] ids)
        {
            selected.Clear();
            ZoneState z = Zone();
            if (ids != null && z != null)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    UnitState u = FindUnit(z, ids[i]);
                    if (u != null && u.Hp > 0 && !selected.Contains(u.Id)) selected.Add(u.Id);
                }
            }
            ClearInspect();
            FireHud("select");
            SyncNow();
        }

        public void ClearInspect()
        {
            inspectBuildingId = -1; inspectSiteId = -1; inspectRaiderId = -1;
        }

        public void ClearSelection()
        {
            selected.Clear();
            ClearInspect();
            FireHud("deselect");
            SyncNow();
        }

        void PruneSelection(ZoneState z)
        {
            if (selected.Count == 0) return;
            if (z == null) { selected.Clear(); return; }
            for (int i = selected.Count - 1; i >= 0; i--)
            {
                UnitState u = FindUnit(z, selected[i]);
                if (u == null || u.Hp <= 0) selected.RemoveAt(i);
            }
        }

        /// <summary>Camera "C" hook: centroid of the selected units, else the inspected entity, else null (rig falls back to home).</summary>
        public Vector2? SelectionCentre()
        {
            ZoneState z = Zone();
            if (z == null) return null;
            if (selected.Count > 0)
            {
                double sx = 0.0, sy = 0.0; int n = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    UnitState u = FindUnit(z, selected[i]);
                    if (u != null && u.Hp > 0) { sx += u.X; sy += u.Y; n++; }
                }
                if (n > 0) return new Vector2((float)(sx / n), (float)(sy / n));
            }
            if (inspectBuildingId >= 0)
            {
                BuildingState b = FindBuilding(z, inspectBuildingId);
                if (b != null) return new Vector2(b.Tx + 1f, b.Ty + 1f);
            }
            if (inspectSiteId >= 0)
            {
                SiteState s = FindSite(z, inspectSiteId);
                if (s != null) return new Vector2(s.Tx + 1f, s.Ty + 1f);
            }
            if (inspectRaiderId >= 0)
            {
                RaiderState r = FindRaider(z, inspectRaiderId);
                if (r != null) return new Vector2((float)r.X, (float)r.Y);
            }
            return null;
        }

        /// <summary>Builds the SelectionInfo DTO for the current unit selection + inspected building / site / raider.</summary>
        public RecoveryTide.Sim.SelectionInfo BuildSelectionInfo()
        {
            RecoveryTide.Sim.SelectionInfo si = new RecoveryTide.Sim.SelectionInfo();
            ZoneState z = Zone();
            if (z == null) return si;

            List<int> uids = new List<int>();
            List<SelectionUnitInfo> us = new List<SelectionUnitInfo>();
            for (int i = 0; i < selected.Count; i++)
            {
                UnitState u = FindUnit(z, selected[i]);
                if (u == null || u.Hp <= 0) continue;
                uids.Add(u.Id);
                SelectionUnitInfo ui = new SelectionUnitInfo();
                ui.Id = u.Id; ui.Kind = u.Kind; ui.Name = u.Name; ui.Task = u.Task;
                ui.Hp = u.Hp; ui.HpMax = u.HpMax; ui.Kills = u.Kills;
                ui.Cargo = u.Cargo != null ? (double[])u.Cargo.Clone() : new double[8];
                ui.Carry = CargoTotal(ui.Cargo);
                if (u.Kills >= T.ELITE_KILLS) { ui.Rank = "Elite"; ui.Vet = 1.0 + T.ELITE_BONUS; }
                else if (u.Kills >= T.VET_KILLS) { ui.Rank = "Veteran"; ui.Vet = 1.0 + T.VET_BONUS; }
                else { ui.Rank = "Rookie"; ui.Vet = 1.0; }
                us.Add(ui);
            }
            si.UnitIds = uids.ToArray();
            si.Units = us.ToArray();

            if (inspectBuildingId >= 0)
            {
                BuildingState b = FindBuilding(z, inspectBuildingId);
                if (b != null)
                {
                    BuildingDef def = T.Building(b.Type);
                    SelectionBuildingInfo bi = new SelectionBuildingInfo();
                    bi.Id = b.Id; bi.Type = b.Type; bi.Tx = b.Tx; bi.Ty = b.Ty;
                    bi.Built = b.Built; bi.Destroyed = b.Destroyed; bi.BuildLeft = b.BuildLeft;
                    bi.Hp = b.Hp; bi.HpMax = def != null ? def.Hp : 0.0;
                    bi.State = b.Destroyed ? "Destroyed" : (b.Built ? "Built" : "Scaffold");
                    si.BuildingIds = new int[] { b.Id };
                    si.Buildings = new SelectionBuildingInfo[] { bi };
                }
            }
            if (inspectSiteId >= 0)
            {
                SiteState s = FindSite(z, inspectSiteId);
                if (s != null)
                {
                    SelectionSiteInfo sti = new SelectionSiteInfo();
                    sti.Id = s.Id; sti.Kind = s.Kind; sti.State = s.State; sti.IsKey = s.Key;
                    sti.Recovered = s.State != "Fresh"; sti.WorkLeft = s.WorkLeft;
                    sti.Cache = s.Cache != null ? (double[])s.Cache.Clone() : new double[8];
                    si.SiteIds = new int[] { s.Id };
                    si.Sites = new SelectionSiteInfo[] { sti };
                }
            }
            if (inspectRaiderId >= 0)
            {
                RaiderState r = FindRaider(z, inspectRaiderId);
                if (r != null) si.RaiderIds = new int[] { r.Id };
            }
            return si;
        }

        /// <summary>The first queued "event" modal (R8b HUD draws it), or null.</summary>
        public ModalState FirstEventModal()
        {
            if (sim == null || sim.State == null || sim.State.Modals == null) return null;
            for (int i = 0; i < sim.State.Modals.Count; i++)
            {
                ModalState m = sim.State.Modals[i];
                if (m != null && m.Kind == "event") return m;
            }
            return null;
        }

        // ================================================================ save / load
        public string SaveDir
        {
            get
            {
                string dir = Boot.CliVal("save-dir", "");
                if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.persistentDataPath, "saves");
                return dir;
            }
        }

        public bool SaveSlot(string slot)
        {
            if (sim == null || string.IsNullOrEmpty(slot)) return false;
            bool ok = false;
            try { ok = sim.Save(SaveDir, slot); }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] SaveSlot failed: " + e.Message); }
            lastActionText = ok ? "Saved (" + slot + ")." : "Save failed.";
            FireHud(ok ? "save" : "save_failed");
            return ok;
        }

        public bool LoadSlot(string slot)
        {
            if (string.IsNullOrEmpty(slot)) return false;
            RecoverySim ns = null;
            string err = "";
            try { ns = RecoverySim.Load(SaveDir, slot, out err); }
            catch (Exception e) { err = e.Message; }
            if (ns == null)
            {
                lastActionText = string.IsNullOrEmpty(err) ? "Load failed." : err;
                FireHud("load_failed");
                return false;
            }
            AdoptSim(ns, false);
            lastActionText = "Loaded (" + slot + ").";
            FireHud("load");
            SyncNow();
            return true;
        }

        // ================================================================ HUD actions
        static string ArgStr(object arg, string def)
        {
            if (arg == null) return def;
            if (arg is string) return (string)arg;
            return Convert.ToString(arg, Inv);
        }

        static int ArgInt(object arg, int def)
        {
            if (arg == null) return def;
            if (arg is int) return (int)arg;
            if (arg is long) return (int)(long)arg;
            if (arg is double) return (int)Math.Round((double)arg);
            if (arg is float) return (int)Math.Round((float)arg);
            if (arg is bool) return ((bool)arg) ? 1 : 0;
            string s = ArgStr(arg, "").Trim();
            int v;
            if (int.TryParse(s, NumberStyles.Integer, Inv, out v)) return v;
            double d;
            if (double.TryParse(s, NumberStyles.Float, Inv, out d)) return (int)Math.Round(d);
            return def;
        }

        static double ArgDouble(object arg, double def)
        {
            if (arg == null) return def;
            if (arg is double) return (double)arg;
            if (arg is float) return (float)arg;
            if (arg is int) return (int)arg;
            string s = ArgStr(arg, "").Trim();
            double d;
            if (double.TryParse(s, NumberStyles.Float, Inv, out d)) return d;
            return def;
        }

        static bool ArgBool(object arg, bool def)
        {
            if (arg == null) return def;
            if (arg is bool) return (bool)arg;
            if (arg is int) return (int)arg != 0;
            string s = ArgStr(arg, "").Trim().ToLowerInvariant();
            if (s == "1" || s == "true" || s == "on" || s == "yes") return true;
            if (s == "0" || s == "false" || s == "off" || s == "no") return false;
            return def;
        }

        static bool ParseInts(object arg, out int[] ids)
        {
            ids = null;
            if (arg == null) return false;
            if (arg is int) { ids = new int[] { (int)arg }; return true; }
            if (arg is int[])
            {
                int[] src = (int[])arg;
                List<int> l = new List<int>();
                for (int i = 0; i < src.Length; i++) if (src[i] > 0) l.Add(src[i]);
                ids = l.ToArray();
                return ids.Length > 0;
            }
            string[] parts = ArgStr(arg, "").Split(new char[] { ',', ';', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries);
            List<int> res = new List<int>();
            for (int i = 0; i < parts.Length; i++)
            {
                int v;
                if (int.TryParse(parts[i].Trim(), NumberStyles.Integer, Inv, out v) && v > 0) res.Add(v);
            }
            ids = res.ToArray();
            return ids.Length > 0;
        }

        static bool ParsePair(object arg, out int id, out string key)
        {
            id = -1; key = "";
            if (arg == null) return false;
            string[] parts = null;
            if (arg is string) parts = ((string)arg).Split(new char[] { ',', ':', '|', ';' }, StringSplitOptions.RemoveEmptyEntries);
            else if (arg is string[])
            {
                string[] sa = (string[])arg;
                if (sa.Length >= 2) parts = sa;
            }
            else if (arg is object[])
            {
                object[] oa = (object[])arg;
                if (oa.Length >= 2) { id = ArgInt(oa[0], -1); key = ArgStr(oa[1], "").Trim(); return id > 0 && key.Length > 0; }
            }
            if (parts == null || parts.Length < 2) return false;
            id = ArgInt(parts[0], -1);
            key = parts[1].Trim();
            return id > 0 && key.Length > 0;
        }

        static bool ParseCoords(object arg, out double x, out double y)
        {
            x = 0.0; y = 0.0;
            if (arg == null) return false;
            if (arg is Vector2) { Vector2 v = (Vector2)arg; x = v.x; y = v.y; return true; }
            if (arg is Vector3) { Vector3 v3 = (Vector3)arg; x = v3.x; y = v3.y; return true; }
            if (arg is double[])
            {
                double[] da = (double[])arg;
                if (da.Length >= 2) { x = da[0]; y = da[1]; return true; }
                return false;
            }
            string[] parts = ArgStr(arg, "").Split(new char[] { ',', ';', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return false;
            double px, py;
            if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, Inv, out px)) return false;
            if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, Inv, out py)) return false;
            x = px; y = py; return true;
        }

        /// <summary>Verbatim refusal text written by the sim's last command (Refuse logs a "warn" entry); fallback when none. Public so the HUD / QA can reuse it.</summary>
        public string LastRefusal(string fallback)
        {
            if (sim != null && sim.State != null && sim.State.Log != null && sim.State.Log.Count > 0)
            {
                LogEntry le = sim.State.Log[sim.State.Log.Count - 1];
                if (le != null && le.Kind == "warn" && !string.IsNullOrEmpty(le.Text)) return le.Text;
            }
            return fallback;
        }

        static string RegionName(RecoverySim s, int regionId)
        {
            RegionState r = s != null ? s.GetRegion(regionId) : null;
            return r != null && !string.IsNullOrEmpty(r.Name) ? r.Name : ("Region #" + regionId);
        }

        static string ZoneNameOf(RecoverySim s, int zid)
        {
            ZoneState z = s != null ? s.GetZone(zid) : null;
            return z != null && !string.IsNullOrEmpty(z.Name) ? z.Name : ("Zone #" + zid);
        }

        static string CountryNameOf(RecoverySim s, int countryId)
        {
            CountryState c = s != null ? s.GetCountry(countryId) : null;
            return c != null && !string.IsNullOrEmpty(c.Name) ? c.Name : ("Country #" + countryId);
        }

        /// <summary>Splits a comma/colon/pipe/semicolon separated HUD action argument, trimming each part.</summary>
        static string[] SplitArgs(object arg)
        {
            string raw = ArgStr(arg, "").Trim();
            string[] parts = raw.Split(new char[] { ',', ':', '|', ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
            return parts;
        }

        static string ArgNum(double v) { return v.ToString("0.##", Inv); }

        /// <summary>
        /// R8b HUD action dispatcher. Recognised actions (case-insensitive):
        ///   pause / toggle_pause, set_paused(bool), speed(1|2|4), cycle_speed, stop / order_stop,
        ///   build_begin(type) / begin_build, build_cancel / cancel_build, place("tx,ty" | Vector2),
        ///   order_move("x,y" | Vector2 | double[2]), order_attack(raiderId), order_recover/order_restore/order_haul(siteId),
        ///   order_deliver/order_repair(buildingId), order_recipe("unitId,recipeKey" | object[]{unitId,key}),
        ///   research(techKey), train("kind" | "zoneId,kind"), event_choice(0|1),
        ///   save(slot), load(slot), select_units("1,2" | int[]), clear_selection, inspect_building/site/raider(id),
        ///   focus_selection, note(text), set_night(bool), refresh.
        /// </summary>
        public bool HandleHudAction(string action, object arg)
        {
            if (sim == null || string.IsNullOrEmpty(action)) return false;
            string a = action.Trim().ToLowerInvariant();
            bool ok = false;
            try
            {
                ZoneState z = Zone();
                switch (a)
                {
                    case "pause":
                    case "toggle_pause":
                        TogglePause();
                        ok = true;
                        break;
                    case "set_paused":
                        demoPaused = false;
                        sim.SetPaused(ArgBool(arg, true));
                        lastActionText = sim.State.Meta.Paused ? "Paused." : "Resumed.";
                        FireHud("pause");
                        ok = true;
                        break;
                    case "speed":
                        {
                            int sp = ArgInt(arg, 1);
                            if (sp != 1 && sp != 2 && sp != 4) sp = 1;
                            sim.SetSpeed(sp);
                            lastActionText = "Sim speed x" + sp + ".";
                            FireHud("speed");
                            ok = true;
                        }
                        break;
                    case "cycle_speed":
                        CycleSpeed();
                        ok = true;
                        break;
                    case "autopilot":
                        Autopilot = ArgBool(arg, !autopilot);
                        ok = true;
                        break;
                    case "stop":
                    case "order_stop":
                        PruneSelection(z);
                        if (selected.Count > 0 && sim.IssueStop(selected.ToArray())) { lastActionText = "Stop order."; FireHud("order_stop"); ok = true; }
                        else { lastActionText = "No units selected."; FireHud("order_denied"); }
                        break;
                    case "build_begin":
                    case "begin_build":
                        BeginBuild(ArgStr(arg, ""));
                        ok = InBuildMode;
                        break;
                    case "build_cancel":
                    case "cancel_build":
                        CancelBuild();
                        ok = true;
                        break;
                    case "place":
                        {
                            double px, py;
                            if (ParseCoords(arg, out px, out py)) ok = PlaceAt((int)Math.Floor(px), (int)Math.Floor(py), false);
                        }
                        break;
                    case "order_move":
                        {
                            PruneSelection(z);
                            double mx, my;
                            if (selected.Count > 0 && ParseCoords(arg, out mx, out my)) { MoveOrder(selected.ToArray(), mx, my); ok = true; }
                            else if (selected.Count == 0) { lastActionText = "No units selected."; FireHud("order_denied"); }
                        }
                        break;
                    case "order_attack":
                        {
                            PruneSelection(z);
                            RaiderState r = FindRaider(z, ArgInt(arg, -1));
                            if (selected.Count > 0 && r != null)
                            {
                                ok = sim.IssueAttack(selected.ToArray(), r.Id);
                                lastActionText = ok ? "Attack order: raider #" + r.Id + "." : "No combat units in selection (SEC, APC, IFV or HEL required).";
                                FireHud(ok ? "order_attack" : "order_denied");
                            }
                        }
                        break;
                    case "order_recover":
                    case "order_restore":
                    case "order_haul":
                        {
                            PruneSelection(z);
                            int sid = ArgInt(arg, -1);
                            SiteState s = FindSite(z, sid);
                            if (selected.Count > 0 && s != null)
                            {
                                int[] ids = selected.ToArray();
                                if (a == "order_recover") ok = sim.IssueRecover(ids, sid);
                                else if (a == "order_restore") ok = sim.IssueRestore(ids, sid);
                                else ok = sim.IssueHaul(ids, sid);
                                lastActionText = ok ? (a == "order_recover" ? "Recover order: " : (a == "order_restore" ? "Restore order: " : "Haul order: ")) + SiteName(s) + "." : "Order refused (" + a + ").";
                                FireHud(ok ? a : "order_denied");
                            }
                            else if (selected.Count == 0) { lastActionText = "No units selected."; FireHud("order_denied"); }
                        }
                        break;
                    case "order_deliver":
                    case "order_repair":
                        {
                            PruneSelection(z);
                            int bid = ArgInt(arg, -1);
                            BuildingState b = FindBuilding(z, bid);
                            if (selected.Count > 0 && b != null)
                            {
                                ok = a == "order_deliver" ? sim.IssueDeliver(selected.ToArray(), bid) : sim.IssueRepair(selected.ToArray(), bid);
                                BuildingDef bd = T.Building(b.Type);
                                string bn = bd != null ? bd.Name : b.Type;
                                lastActionText = ok ? ((a == "order_deliver" ? "Deliver order: " : "Repair order: ") + bn + ".") : "Order refused (" + a + ").";
                                FireHud(ok ? a : "order_denied");
                            }
                            else if (selected.Count == 0) { lastActionText = "No units selected."; FireHud("order_denied"); }
                        }
                        break;
                    case "order_recipe":
                    case "recipe":
                        {
                            int uid; string key;
                            if (ParsePair(arg, out uid, out key))
                            {
                                ok = sim.IssueRecipe(uid, key);
                                lastActionText = ok ? "Crafting order: " + key + "." : "Crafting order refused (idle engineer + powered Workshop + materials required).";
                                FireHud(ok ? "order_recipe" : "order_denied");
                            }
                        }
                        break;
                    case "research":
                        {
                            string tk = ArgStr(arg, "").Trim();
                            if (tk.Length > 0)
                            {
                                ok = sim.Research(tk);
                                if (ok) lastActionText = "Research started: " + tk + ".";
                                else { lastActionText = sim.ResearchDisabledReason(tk); FireHud("order_denied"); }
                                if (ok) FireHud("research");
                            }
                        }
                        break;
                    case "train":
                        {
                            int tz = zoneId; string kind = ArgStr(arg, "").Trim();
                            int comma = kind.IndexOfAny(new char[] { ',', ':', '|' });
                            if (comma > 0)
                            {
                                int pz;
                                if (int.TryParse(kind.Substring(0, comma), NumberStyles.Integer, Inv, out pz)) tz = pz;
                                kind = kind.Substring(comma + 1).Trim();
                            }
                            if (kind.Length > 0)
                            {
                                ok = sim.TrainUnit(tz, kind);
                                if (ok) lastActionText = "Training started: " + kind + ".";
                                else { lastActionText = sim.TrainDisabledReason(tz, kind); FireHud("order_denied"); }
                                if (ok) FireHud("train");
                            }
                        }
                        break;
                    // ---- R10c regional command actions (strategic layer): sim APIs + verbatim refusal toast text
                    case "combine_region":
                        {
                            int rid = ArgInt(arg, 0);
                            ok = sim.CombineRegion(rid);
                            if (ok)
                            {
                                lastActionText = "Regional command established \u2014 " + RegionName(sim, rid) + ".";
                                FireHud("combine_region");
                            }
                            else
                            {
                                lastActionText = LastRefusal("Cannot combine the region yet.");
                                FireHud("order_denied");
                            }
                            SyncCameraUnlock();
                        }
                        break;
                    case "start_region_project":
                        {
                            int rid = 0; string key = "";
                            string raw = ArgStr(arg, "").Trim();
                            string[] parts = raw.Split(new char[] { ',', ':', '|', ';' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 2)
                            {
                                int rid2;
                                if (int.TryParse(parts[0].Trim(), NumberStyles.Integer, Inv, out rid2)) rid = rid2;
                                key = parts[1].Trim();
                            }
                            else if (parts.Length == 1) { rid = 0; key = parts[0].Trim(); }   // single key => home region 0
                            if (rid < 0) rid = 0;
                            if (key.Length > 0)
                            {
                                ok = sim.StartRegionProject(rid, key);
                                if (ok) { lastActionText = "Regional project started: " + key + " (" + RegionName(sim, rid) + ")."; FireHud("start_region_project"); }
                                else { lastActionText = LastRefusal("Regional project refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Regional project refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "issue_expedition":
                        {
                            // arg "regionId,zoneId,packageKey" (packageKey "standard" | "new_region")
                            string raw = ArgStr(arg, "").Trim();
                            string[] parts = raw.Split(new char[] { ',', ':', '|', ';' }, StringSplitOptions.RemoveEmptyEntries);
                            int rid = 0, zid = -1; string pkg = "standard";
                            if (parts.Length >= 3)
                            {
                                int.TryParse(parts[0].Trim(), NumberStyles.Integer, Inv, out rid);
                                int.TryParse(parts[1].Trim(), NumberStyles.Integer, Inv, out zid);
                                pkg = parts[2].Trim().ToLowerInvariant();
                            }
                            else if (parts.Length == 2)
                            {
                                int.TryParse(parts[0].Trim(), NumberStyles.Integer, Inv, out zid);
                                pkg = parts[1].Trim().ToLowerInvariant();
                            }
                            else if (parts.Length == 1) int.TryParse(parts[0].Trim(), NumberStyles.Integer, Inv, out zid);
                            if (zid >= 0)
                            {
                                ok = sim.IssueExpedition(rid, zid, pkg);
                                if (ok) { lastActionText = "Expedition launched: " + ZoneNameOf(sim, zid) + " (" + pkg + " package)."; FireHud("issue_expedition"); }
                                else { lastActionText = LastRefusal("Expedition refused."); FireHud("order_denied"); }
                                SyncCameraUnlock();
                            }
                        }
                        break;
                    case "issue_tf":
                    case "issue_task_force":
                        {
                            // arg "regionId,zoneId" or "zoneId" (region defaults to the zone's region)
                            string raw = ArgStr(arg, "").Trim();
                            string[] parts = raw.Split(new char[] { ',', ':', '|', ';' }, StringSplitOptions.RemoveEmptyEntries);
                            int rid = -1, zid = -1;
                            if (parts.Length >= 2)
                            {
                                int.TryParse(parts[0].Trim(), NumberStyles.Integer, Inv, out rid);
                                int.TryParse(parts[1].Trim(), NumberStyles.Integer, Inv, out zid);
                            }
                            else if (parts.Length == 1) int.TryParse(parts[0].Trim(), NumberStyles.Integer, Inv, out zid);
                            if (zid >= 0)
                            {
                                if (rid < 0) rid = Ids.RegionOfZone(Mathf.Clamp(zid, 0, Ids.ZoneCount - 1));
                                ok = sim.IssueTaskForceOp(rid, zid);
                                if (ok) { lastActionText = "Task force operation launched: " + ZoneNameOf(sim, zid) + "."; FireHud("issue_tf"); }
                                else { lastActionText = LastRefusal("Task force operation refused."); FireHud("order_denied"); }
                                SyncCameraUnlock();
                            }
                        }
                        break;
                    // ---- R11c national command actions: cyber counters, teams, RRG, recon flight, freight, projects
                    //      (all call the sim APIs; refusal toast text = verbatim sim warn log via LastRefusal; FireHud("order_denied") on refusal)
                    case "verify_all":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.VerifyAllFreight(cid);
                            if (ok) { lastActionText = "Verify All: unverified freight orders verified."; FireHud("verify_all"); }
                            else { lastActionText = LastRefusal("Verify All refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "audit_stock":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.AuditStock(cid);
                            if (ok) { lastActionText = "Stockpile audit complete."; FireHud("audit_stock"); }
                            else { lastActionText = LastRefusal("Audit refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "stand_down":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.UseCyberCounter(cid, "stand_down");
                            if (ok) { lastActionText = "Auto-logistics stood down \u2014 auto-supply paused until the attack ends."; FireHud("cyber_counter"); }
                            else { lastActionText = LastRefusal("Stand Down refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "trace_counter":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.UseCounterHack(cid);
                            if (ok) { lastActionText = "Trace & Counter started (" + ArgNum(Balance.Cyber.COUNTERHACK_SECS) + " s)."; FireHud("cyber_counter"); }
                            else { lastActionText = LastRefusal("Trace & Counter refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "cyber_counter":
                        {
                            // arg "countryId,counterKey" (audit_stock | stand_down | verify_all | trace_counter | reroute_relay | isolate_grid | reboot_uplink | emergency_broadcast)
                            string[] parts = SplitArgs(arg);
                            int cid = 0; string ckey = "";
                            if (parts.Length >= 2)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                ckey = parts[1].ToLowerInvariant();
                            }
                            if (ckey.Length > 0)
                            {
                                ok = sim.UseCyberCounter(cid, ckey);
                                if (ok) { lastActionText = "Cyber counter started: " + ckey.Replace('_', ' ').ToUpperInvariant() + "."; FireHud("cyber_counter"); }
                                else { lastActionText = LastRefusal("Cyber counter refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Cyber counter refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "recruit_team":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.RecruitCyberTeam(cid) > 0;
                            if (ok) { lastActionText = "Cyber team training started (" + ArgNum(Balance.Cyber.TEAM_SECS) + " s)."; FireHud("recruit_team"); }
                            else { lastActionText = LastRefusal("Cyber team refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "use_rrg":
                        {
                            // arg "countryId,mode,target" (mode: strike | reinforce | air_cover)
                            string[] parts = SplitArgs(arg);
                            int cid = 0, rtarget = -1; string mode = "";
                            if (parts.Length >= 3)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                mode = parts[1].ToLowerInvariant();
                                int.TryParse(parts[2], NumberStyles.Integer, Inv, out rtarget);
                            }
                            if (mode.Length > 0 && rtarget >= 0)
                            {
                                ok = sim.UseRrg(cid, mode, rtarget);
                                if (ok)
                                {
                                    lastActionText = mode == "strike" ? "Rapid Response Group: strike launched." : (mode == "reinforce" ? "Rapid Response Group: reinforce dispatched." : "Rapid Response Group: air cover active.");
                                    FireHud("use_rrg");
                                }
                                else { lastActionText = LastRefusal("Rapid Response Group refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Rapid Response Group refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "use_recon_flight":
                        {
                            // arg "countryId,regionId"
                            string[] parts = SplitArgs(arg);
                            int cid = 0, rid = -1;
                            if (parts.Length >= 2)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                int.TryParse(parts[1], NumberStyles.Integer, Inv, out rid);
                            }
                            else if (parts.Length == 1) { cid = 0; rid = ArgInt(arg, -1); }
                            if (rid >= 0)
                            {
                                ok = sim.UseReconFlight(cid, rid);
                                if (ok) { lastActionText = "Strategic Recon Flight over " + RegionName(sim, rid) + "."; FireHud("use_recon_flight"); }
                                else { lastActionText = LastRefusal("Recon flight refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Recon flight refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "start_country_project":
                        {
                            // arg "countryId,key" or "key" (key only => country 0)
                            string[] parts = SplitArgs(arg);
                            int cid = 0; string key = "";
                            if (parts.Length >= 2)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                key = parts[1];
                            }
                            else if (parts.Length == 1) { cid = 0; key = parts[0]; }
                            if (cid < 0) cid = 0;
                            if (key.Length > 0)
                            {
                                ok = sim.StartCountryProject(cid, key);
                                if (ok) { lastActionText = "National project started: " + key + " (" + CountryNameOf(sim, cid) + ")."; FireHud("start_country_project"); }
                                else { lastActionText = LastRefusal("National project refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "National project refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "issue_freight":
                        {
                            // arg "countryId,fromZone,toZone,resKey,amount"
                            string[] parts = SplitArgs(arg);
                            int cid = 0, fromZone = -1, toZone = -1; string resKey = ""; double amount = 0.0;
                            if (parts.Length >= 5)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                int.TryParse(parts[1], NumberStyles.Integer, Inv, out fromZone);
                                int.TryParse(parts[2], NumberStyles.Integer, Inv, out toZone);
                                resKey = parts[3].ToLowerInvariant();
                                double.TryParse(parts[4], NumberStyles.Float, Inv, out amount);
                            }
                            int ridx = resKey.Length > 0 ? Balance.StockIndex(resKey) : -1;
                            if (fromZone >= 0 && toZone >= 0 && ridx >= 0 && amount > 0.0)
                            {
                                double[] cargo = new double[8];
                                cargo[ridx] = amount;
                                ok = sim.IssueFreight(cid, fromZone, toZone, cargo);
                                if (ok) { lastActionText = "Freight issued: " + ArgNum(amount) + " " + resKey + " \u2192 " + ZoneNameOf(sim, toZone) + "."; FireHud("issue_freight"); }
                                else { lastActionText = LastRefusal("Freight order refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Freight order refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "pause_auto_logistics":
                        {
                            // arg "countryId,0|1" or countryId (toggle)
                            string[] parts = SplitArgs(arg);
                            int cid = 0; bool paused;
                            if (parts.Length >= 2)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                paused = ArgBool(parts[1], false);
                            }
                            else
                            {
                                cid = ArgInt(arg, 0);
                                CountryState cco = sim.GetCountry(cid);
                                paused = !(cco != null && cco.AutoLogisticsPaused);
                            }
                            ok = sim.PauseAutoLogistics(cid, paused);
                            if (ok)
                            {
                                lastActionText = paused ? ("Auto-logistics paused (" + CountryNameOf(sim, cid) + ").") : ("Auto-logistics resumed (" + CountryNameOf(sim, cid) + ").");
                                FireHud("pause_auto_logistics");
                            }
                            else { lastActionText = LastRefusal("Auto-logistics toggle refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "verify_freight":
                        {
                            // arg "countryId,orderId"
                            string[] parts = SplitArgs(arg);
                            int cid = 0, oid = -1;
                            if (parts.Length >= 2)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                int.TryParse(parts[1], NumberStyles.Integer, Inv, out oid);
                            }
                            if (oid >= 0)
                            {
                                ok = sim.VerifyFreight(cid, oid);
                                if (ok) { lastActionText = "Verifying freight order #" + oid + " (" + ArgNum(Balance.National.VERIFY_SECS) + " s)."; FireHud("verify_freight"); }
                                else { lastActionText = LastRefusal("Verify refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Verify refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "combine_country":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.CombineCountry(cid);
                            if (ok) { lastActionText = "National command established \u2014 " + CountryNameOf(sim, cid) + "."; FireHud("combine_country"); }
                            else { lastActionText = LastRefusal("Cannot combine the country yet."); FireHud("order_denied"); }
                            SyncCameraUnlock();
                        }
                        break;
                    case "combine_continent":
                        {
                            int ctid = ArgInt(arg, 0);
                            ok = sim.CombineContinent(ctid);
                            if (ok) { lastActionText = "Continental command established."; FireHud("combine_continent"); }
                            else { lastActionText = LastRefusal("Cannot combine the continent yet."); FireHud("order_denied"); }
                            SyncCameraUnlock();
                        }
                        break;
                    case "combine_globe":
                        {
                            ok = sim.CombineGlobe();
                            if (ok) { lastActionText = "Global command established."; FireHud("combine_globe"); }
                            else { lastActionText = LastRefusal("Cannot combine the globe yet."); FireHud("order_denied"); }
                            SyncCameraUnlock();
                        }
                        break;
                    case "ultimatum":
                        {
                            int choice = ArgInt(arg, 0);
                            ok = sim.ResolveUltimatum(choice);
                            if (ok) { lastActionText = choice == 0 ? "Ultimatum defied." : (choice == 1 ? "Ceasefire accepted." : "Counterforce Strike launched."); FireHud("ultimatum"); }
                            else { lastActionText = LastRefusal("Ultimatum choice refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "ground_relay_fallback":
                        {
                            ok = sim.GroundRelayFallback();
                            if (ok) { lastActionText = "Ground Relay Fallback initiated (30 s)."; FireHud("ground_relay_fallback"); }
                            else { lastActionText = LastRefusal("Ground relay fallback refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "break_blockade":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.BreakBlockade(cid);
                            if (ok) { lastActionText = "Break Blockade started (60 s)."; FireHud("break_blockade"); }
                            else { lastActionText = LastRefusal("Break blockade refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "audit_corridors":
                        {
                            int cid = ArgInt(arg, 0);
                            ok = sim.AuditCorridors(cid);
                            if (ok) { lastActionText = "Audit Corridors started (30 s)."; FireHud("audit_corridors"); }
                            else { lastActionText = LastRefusal("Audit corridors refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "expose_network":
                        {
                            string[] parts = SplitArgs(arg);
                            int rid = 0, zid = 0;
                            if (parts.Length >= 2) { int.TryParse(parts[0], NumberStyles.Integer, Inv, out rid); int.TryParse(parts[1], NumberStyles.Integer, Inv, out zid); }
                            ok = sim.ExposeNetwork(rid, zid);
                            if (ok) { lastActionText = "Expose Network: coup attempt cancelled."; FireHud("expose_network"); }
                            else { lastActionText = LastRefusal("Expose Network refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "launch_jtf":
                        {
                            int cid = ArgInt(arg, -1);
                            ok = sim.LaunchJtfOffensive(cid);
                            if (ok) { lastActionText = "Joint Task Force Offensive launched (360 s)."; FireHud("launch_jtf"); }
                            else { lastActionText = LastRefusal("Joint Task Force offensive refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "launch_still_water":
                        {
                            ok = sim.LaunchStillWater();
                            if (ok) { lastActionText = "Operation Still Water launched (540 s)."; FireHud("launch_still_water"); }
                            else { lastActionText = LastRefusal("Operation Still Water refused."); FireHud("order_denied"); }
                        }
                        break;
                    case "start_continent_project":
                        {
                            string[] parts = SplitArgs(arg);
                            int ctid = 0; string key = "";
                            if (parts.Length >= 2) { int.TryParse(parts[0], NumberStyles.Integer, Inv, out ctid); key = parts[1]; }
                            else if (parts.Length == 1) key = parts[0];
                            if (key.Length > 0)
                            {
                                ok = sim.StartContinentProject(ctid, key);
                                if (ok) { lastActionText = "Continental project started: " + key + "."; FireHud("start_continent_project"); }
                                else { lastActionText = LastRefusal("Continental project refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Continental project refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "start_global_project":
                        {
                            string key = ArgStr(arg, "").Trim();
                            if (key.Length > 0)
                            {
                                ok = sim.StartGlobalProject(key);
                                if (ok) { lastActionText = "Global project started: " + key + "."; FireHud("start_global_project"); }
                                else { lastActionText = LastRefusal("Global project refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Global project refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "issue_lift":
                        {
                            string[] parts = SplitArgs(arg);
                            int cid = 0; string resKey = ""; double amount = 0.0;
                            if (parts.Length >= 3)
                            {
                                int.TryParse(parts[0], NumberStyles.Integer, Inv, out cid);
                                resKey = parts[1].ToLowerInvariant();
                                double.TryParse(parts[2], NumberStyles.Float, Inv, out amount);
                            }
                            int ridx = resKey.Length > 0 ? Balance.StockIndex(resKey) : -1;
                            if (ridx >= 0 && amount > 0.0)
                            {
                                double[] cargo = new double[8]; cargo[ridx] = amount;
                                ok = sim.IssueLift(cid, cargo);
                                if (ok) { lastActionText = "Global Lift dispatched: " + ArgNum(amount) + " " + resKey + "."; FireHud("issue_lift"); }
                                else { lastActionText = LastRefusal("Global Lift refused."); FireHud("order_denied"); }
                            }
                            else { lastActionText = "Global Lift refused."; FireHud("order_denied"); }
                        }
                        break;
                    case "event_choice":
                    case "resolve_event":
                        {
                            int choice = ArgInt(arg, -1);
                            ModalState m = FirstEventModal();
                            if (m != null && (choice == 0 || choice == 1))
                            {
                                ok = sim.ResolveEvent(m.ZoneId, choice);
                                lastActionText = ok ? "Event resolved (choice " + (choice == 0 ? "A" : "B") + ")." : "Event choice refused.";
                                FireHud(ok ? "event_resolved" : "order_denied");
                            }
                            else
                            {
                                lastActionText = m == null ? "No event modal is open." : "Choice must be 0 or 1.";
                                FireHud("order_denied");
                            }
                        }
                        break;
                    case "save":
                        ok = SaveSlot(ArgStr(arg, "slot1"));
                        break;
                    case "load":
                        ok = LoadSlot(ArgStr(arg, "slot1"));
                        break;
                    case "select_units":
                    case "select":
                        {
                            int[] ids;
                            if (ParseInts(arg, out ids)) { SelectUnits(ids); ok = selected.Count > 0; }
                            else { ClearSelection(); ok = true; }
                        }
                        break;
                    case "add_unit":
                        {
                            int uid = ArgInt(arg, -1);
                            UnitState u = FindUnit(z, uid);
                            if (u != null && u.Hp > 0)
                            {
                                ClearInspect();
                                if (!selected.Contains(uid)) selected.Add(uid);
                                FireHud("select");
                                ok = true;
                            }
                        }
                        break;
                    case "clear_selection":
                    case "deselect":
                        ClearSelection();
                        ok = true;
                        break;
                    case "inspect_building":
                        {
                            int id = ArgInt(arg, -1);
                            if (FindBuilding(z, id) != null) { selected.Clear(); inspectBuildingId = id; inspectSiteId = -1; inspectRaiderId = -1; FireHud("inspect_building"); ok = true; }
                        }
                        break;
                    case "inspect_site":
                        {
                            int id = ArgInt(arg, -1);
                            if (FindSite(z, id) != null) { selected.Clear(); inspectBuildingId = -1; inspectSiteId = id; inspectRaiderId = -1; FireHud("inspect_site"); ok = true; }
                        }
                        break;
                    case "inspect_raider":
                        {
                            int id = ArgInt(arg, -1);
                            if (FindRaider(z, id) != null) { selected.Clear(); inspectBuildingId = -1; inspectSiteId = -1; inspectRaiderId = id; FireHud("inspect_raider"); ok = true; }
                        }
                        break;
                    case "focus_selection":
                    case "centre_selection":
                    case "center_selection":
                        if (cam != null) cam.CentreOnSelection(false);
                        ok = true;
                        break;
                    case "note":
                        sim.Note(ArgStr(arg, ""));
                        ok = true;
                        break;
                    case "set_night":
                        if (boot != null) boot.SetNight(ArgBool(arg, false));
                        ok = true;
                        break;
                    case "refresh":
                    case "sync":
                        ok = true;
                        break;
                    default:
                        return false;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[RecoveryTide] HandleHudAction('" + action + "'): " + e);
                return false;
            }
            SyncNow();
            return ok;
        }

        // ================================================================ sim -> EntityView sync
        /// <summary>Rebuilds the WorldView entity list from the sim state right now.</summary>
        public void SyncNow()
        {
            try { SyncEntities(); }
            catch (Exception e) { Debug.LogError("[RecoveryTide] SyncNow: " + e); }
        }

        static float TrackFacing(Dictionary<int, float> rots, Dictionary<int, double[]> pos, int key, double x, double y, bool hasGoal, double gx, double gy, double faceDist, double moveEps)
        {
            float rot;
            if (!rots.TryGetValue(key, out rot))
            {
                double dx = gx - x, dy = gy - y;
                rot = (hasGoal && dx * dx + dy * dy > faceDist * faceDist) ? (float)(Math.Atan2(dx, -dy) * 180.0 / Math.PI) : 0f;
                rots[key] = rot;
                pos[key] = new double[] { x, y };
                return rot;
            }
            double[] lp;
            if (!pos.TryGetValue(key, out lp)) { pos[key] = new double[] { x, y }; return rot; }
            double mdx = x - lp[0], mdy = y - lp[1];
            if (mdx * mdx + mdy * mdy > moveEps * moveEps)
            {
                rot = (float)(Math.Atan2(mdx, -mdy) * 180.0 / Math.PI);
                rots[key] = rot;
            }
            lp[0] = x; lp[1] = y;
            return rot;
        }

        void SyncEntities()
        {
            if (view == null || sim == null) return;
            ZoneState z = Zone();
            if (z == null) { view.SyncEntities(null); return; }
            PruneSelection(z);
            if (inspectBuildingId >= 0 && FindBuilding(z, inspectBuildingId) == null) inspectBuildingId = -1;
            if (inspectSiteId >= 0 && FindSite(z, inspectSiteId) == null) inspectSiteId = -1;
            if (inspectRaiderId >= 0 && FindRaider(z, inspectRaiderId) == null) inspectRaiderId = -1;

            CameraState st = cam != null ? cam.State : null;
            bool lod = st != null && st.LodStep >= 2;
            views.Clear();

            // ---- buildings (built / scaffold with progress / rubble)
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b == null) continue;
                BuildingDef def = T.Building(b.Type);
                EntityView v = new EntityView();
                v.Id = "b_" + b.Id; v.Kind = 0; v.Model = b.Type;
                v.X = b.Tx + 1.0; v.Y = b.Ty + 1.0; v.RotDeg = 0f;
                if (b.Destroyed)
                {
                    v.State = 2; v.Progress = 1f; v.HpFrac = -1f;
                }
                else if (!b.Built)
                {
                    double secs = def != null ? def.BuildSecs : 0.0;
                    float prog = secs > 1e-9 ? (float)(1.0 - b.BuildLeft / secs) : 1f;
                    v.State = 1; v.Progress = Mathf.Clamp01(prog); v.HpFrac = -1f;
                }
                else
                {
                    double maxHp = def != null ? def.Hp : 1.0;
                    v.State = 0; v.Progress = 1f;
                    v.HpFrac = maxHp > 1e-9 ? Mathf.Clamp01((float)(b.Hp / maxHp)) : 1f;
                }
                v.Selected = inspectBuildingId == b.Id;
                views.Add(v);
            }

            // ---- units (alive)
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u == null || u.Hp <= 0) continue;
                float rot = TrackFacing(unitRot, lastPos, 100000 + u.Id, u.X, u.Y, u.Task != "idle", u.GoalX, u.GoalY, 0.45, 0.03);
                EntityView v = new EntityView();
                v.Id = "u_" + u.Id; v.Kind = 1; v.Model = u.Kind;
                v.X = u.X; v.Y = u.Y; v.RotDeg = rot;
                v.HpFrac = u.HpMax > 1e-9 ? Mathf.Clamp01((float)(u.Hp / u.HpMax)) : 1f;
                v.Selected = selected.Contains(u.Id);
                v.Lod = lod;
                views.Add(v);
            }

            // ---- raiders (alive)
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r == null || r.Hp <= 0) continue;
                float rot = TrackFacing(raiderRot, lastPos, 200000 + r.Id, r.X, r.Y, r.Goal == "approach", r.GoalX, r.GoalY, 0.6, 0.03);
                EntityView v = new EntityView();
                v.Id = "r_" + r.Id; v.Kind = 2; v.Model = r.Kind;
                v.X = r.X; v.Y = r.Y; v.RotDeg = rot;
                v.HpFrac = r.HpMax > 1e-9 ? Mathf.Clamp01((float)(r.Hp / r.HpMax)) : 1f;
                v.Carrying = CargoTotal(r.Cargo) > 1e-6;
                v.Selected = inspectRaiderId == r.Id;
                v.Lod = lod;
                views.Add(v);
            }

            // ---- sites (standard POIs, key sites, cache stacks when a site holds loot)
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (s == null) continue;
                double cache = CargoTotal(s.Cache);
                if (s.Key)
                {
                    int kstate = s.State == "Restored" ? 2 : (s.State == "Recovered" ? 1 : 0);
                    EntityView v = new EntityView();
                    v.Id = "k_" + s.Id; v.Kind = 4; v.Model = s.Kind;
                    v.X = s.Tx + 1.0; v.Y = s.Ty + 1.0; v.State = kstate; v.HpFrac = -1f;
                    v.Selected = inspectSiteId == s.Id;
                    views.Add(v);
                    if (kstate >= 1 && cache > 1e-6)
                    {
                        EntityView c = new EntityView();
                        c.Id = "ck_" + s.Id; c.Kind = 5; c.Model = "cache";
                        c.X = s.Tx + 1.72; c.Y = s.Ty + 1.74; c.RotDeg = 20f + (s.Id & 3) * 40f; c.HpFrac = -1f;
                        views.Add(c);
                    }
                }
                else
                {
                    int sstate = s.State == "Fresh" ? 0 : 1;
                    EntityView v = new EntityView();
                    v.Id = "s_" + s.Id; v.Kind = 3; v.Model = s.Kind;
                    v.X = s.Tx + 1.0; v.Y = s.Ty + 1.0; v.State = sstate; v.HpFrac = -1f;
                    v.Selected = inspectSiteId == s.Id;
                    views.Add(v);
                    if (sstate >= 1 && cache > 1e-6)
                    {
                        EntityView c = new EntityView();
                        c.Id = "c_" + s.Id; c.Kind = 5; c.Model = "cache";
                        c.X = s.Tx + 1.62; c.Y = s.Ty + 1.72; c.RotDeg = (s.Id * 37) % 360; c.HpFrac = -1f;
                        views.Add(c);
                    }
                }
            }

            // ---- build-mode ghost (visual only; not a sim entity)
            if (!string.IsNullOrEmpty(buildType) && hasHover)
            {
                string reason;
                bool okPlace = sim.CanPlace(zoneId, buildType, hoverTx, hoverTy, out reason);
                EntityView g = new EntityView();
                g.Id = "ghost"; g.Kind = 0; g.Model = buildType;
                g.X = hoverTx + 1.0; g.Y = hoverTy + 1.0; g.Ghost = true; g.GhostValid = okPlace;
                views.Add(g);
            }

            view.SyncEntities(views);
            DetectCombatFx(z);
        }

        // ---- R17: derives visual tracer shots from authoritative sim state (unit cooldown resets, tower cadence,
        // raider auto-fire cooldown resets) and spawns short-lived muzzle-flash / tracer / impact FX in the WorldView.
        void DetectCombatFx(ZoneState z)
        {
            if (view == null || sim == null || z == null) return;
            long tick = sim.TickCount;
            if (tick < fxLastTick) { fxUnitCd.Clear(); fxRaiderCd.Clear(); fxRaiderPos.Clear(); fxLastTick = tick; }
            if (tick == fxLastTick) return;

            // remember raider positions of the previous frame so a shot that killed its target can still draw to the last known spot
            Dictionary<int, double[]> prevPos = new Dictionary<int, double[]>(fxRaiderPos);

            // ---- friendly units: cooldown resets from <= 0 to def.Interval when the unit fires
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u == null || u.Hp <= 0) continue;
                UnitDef ud = T.Unit(u.Kind);
                double prev; bool had = fxUnitCd.TryGetValue(u.Id, out prev);
                fxUnitCd[u.Id] = u.Cooldown;
                if (!had || ud == null || ud.Dmg <= 0) continue;
                if (!(u.Cooldown > prev + 0.05 && prev < 0.35 && u.Cooldown > 0.25)) continue;
                double tx = u.X, ty = u.Y - 1.0; bool found = false;
                RaiderState r = u.TargetId >= 0 ? FindRaider(z, u.TargetId) : null;
                if (r != null && r.Hp > 0) { tx = r.X; ty = r.Y; found = true; }
                if (!found)
                {
                    double lim = (ud.Range + 0.6) * (ud.Range + 0.6);
                    for (int k = 0; k < z.Raiders.Count; k++)
                    {
                        RaiderState q = z.Raiders[k];
                        if (q == null || q.Hp <= 0) continue;
                        double dx = q.X - u.X, dy = q.Y - u.Y; double d2 = dx * dx + dy * dy;
                        if (d2 <= lim) { lim = d2; tx = q.X; ty = q.Y; found = true; }
                    }
                }
                if (!found)
                {
                    double lim = (ud.Range + 1.2) * (ud.Range + 1.2);
                    foreach (KeyValuePair<int, double[]> kv in prevPos)
                    {
                        double dx = kv.Value[0] - u.X, dy = kv.Value[1] - u.Y; double d2 = dx * dx + dy * dy;
                        if (d2 <= lim) { lim = d2; tx = kv.Value[0]; ty = kv.Value[1]; found = true; }
                    }
                }
                if (!found) continue;
                bool heavy = u.Kind == "ifv" || u.Kind == "apc" || u.Kind == "hel";
                if (u.Kind == "hel")
                {
                    view.TracerShot(u.X, u.Y, 0.62f, tx, ty, 0.36f, WorldModels.Hex(0xFFD65A), 0.075f, 0.22f, 0);
                    view.TracerShot(u.X, u.Y, 0.62f, tx, ty, 0.36f, WorldModels.Hex(0xFFD65A), 0.075f, 0.27f, 0);
                }
                else
                {
                    view.TracerShot(u.X, u.Y, heavy ? 0.5f : 0.42f, tx, ty, 0.34f, WorldModels.Hex((uint)(heavy ? 0xFFB347 : 0xFFD65A)), heavy ? 0.095f : 0.068f, heavy ? 0.24f : 0.2f, 0);
                }
            }

            // ---- defence towers: deterministic 1 s cadence, tick % 20 == (buildingId * 7) % 20; muzzle height 2.05
            bool gd = sim.HasTech("garrison_doctrine");
            double towerRange = gd ? Balance.TOWER_RANGE_GARRISON : Balance.TOWER_RANGE;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b == null || b.Type != "tower" || !b.Built || b.Destroyed) continue;
                long phase = (b.Id * 7L) % 20L;
                long startT = fxLastTick + 1;
                long rem = ((startT - phase) % 20 + 20) % 20;
                long firstHit = startT + ((20 - rem) % 20);
                if (firstHit > tick) continue;
                double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
                double bx = cx, by = cy; bool found = false; double lim = towerRange * towerRange;
                for (int k = 0; k < z.Raiders.Count; k++)
                {
                    RaiderState q = z.Raiders[k];
                    if (q == null || q.Hp <= 0) continue;
                    double dx = q.X - cx, dy = q.Y - cy; double d2 = dx * dx + dy * dy;
                    if (d2 <= lim) { lim = d2; bx = q.X; by = q.Y; found = true; }
                }
                if (!found)
                {
                    double lim2 = (towerRange + 1.0) * (towerRange + 1.0);
                    foreach (KeyValuePair<int, double[]> kv in prevPos)
                    {
                        double dx = kv.Value[0] - cx, dy = kv.Value[1] - cy; double d2 = dx * dx + dy * dy;
                        if (d2 <= lim2) { lim2 = d2; bx = kv.Value[0]; by = kv.Value[1]; found = true; }
                    }
                }
                if (found) view.TracerShot(cx, cy, 2.05f, bx, by, 0.34f, WorldModels.Hex(0xFF9A3C), 0.12f, 0.28f, 1);
            }

            // ---- raiders auto-fire (cooldown resets): crimson tracers at units, or at the building they are assaulting
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r == null || r.Hp <= 0) continue;
                RaiderDef rd = T.Raider(r.Kind);
                double prev; bool had = fxRaiderCd.TryGetValue(r.Id, out prev);
                fxRaiderCd[r.Id] = r.Cooldown;
                if (!had || rd == null || rd.Dmg <= 0) continue;
                if (!(r.Cooldown > prev + 0.05 && prev < 0.35 && r.Cooldown > 0.25)) continue;
                double tx = r.X, ty = r.Y - 1.0; bool found = false;
                UnitState tu = r.TargetId >= 0 ? FindUnit(z, r.TargetId) : null;
                if (tu != null && tu.Hp > 0) { tx = tu.X; ty = tu.Y; found = true; }
                if (!found)
                {
                    double lim = (rd.Range + 0.5) * (rd.Range + 0.5);
                    for (int k = 0; k < z.Units.Count; k++)
                    {
                        UnitState q = z.Units[k];
                        if (q == null || q.Hp <= 0) continue;
                        double dx = q.X - r.X, dy = q.Y - r.Y; double d2 = dx * dx + dy * dy;
                        if (d2 <= lim) { lim = d2; tx = q.X; ty = q.Y; found = true; }
                    }
                }
                if (!found)
                {
                    BuildingState tb = r.TargetId >= 0 ? FindBuilding(z, r.TargetId) : null;
                    if (tb != null && !tb.Destroyed) { tx = tb.Tx + 1.0; ty = tb.Ty + 1.0; found = true; }
                }
                if (found) view.TracerShot(r.X, r.Y, 0.42f, tx, ty, 0.38f, WorldModels.Hex(0xFF5A3C), 0.068f, 0.2f, 2);
            }

            // roll the raider position cache (keeps the last position of raiders that died this frame)
            fxRaiderPos.Clear();
            for (int i = 0; i < z.Raiders.Count; i++) { RaiderState q = z.Raiders[i]; if (q != null && q.Hp > 0) fxRaiderPos[q.Id] = new double[] { q.X, q.Y }; }
            if (fxRaiderPos.Count == 0 && prevPos.Count > 0) { /* keep nothing; targets are gone */ }
            fxLastTick = tick;
        }

        // ================================================================ HUD notifications
        void FireHud(string action)
        {
            if (onHudAction == null) return;
            try { onHudAction(action); }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] onHudAction('" + action + "') threw: " + e.Message); }
        }
    }
}

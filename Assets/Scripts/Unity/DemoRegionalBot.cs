// R10c/R10b: copy of Tools/LocalPreview/SimRegionalBot.cs compiled into the Unity assembly so Boot demos can drive the live sim.
// Keep in sync with the Tools copy when bot policy changes.
using System;
using System.Collections.Generic;
using System.Text;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.SimTests
{
    /// <summary>Result of a RegionalBot run (GDD 15.4 Regional bot; R10b). Inherits the BotResult fields used by SimBot.cs.</summary>
    public class RegionalBotResult : BotResult
    {
        public double firstCombineAt = -1.0;
        public double fiveOfFiveAt = -1.0;
        public double firstTfLaunchAt = -1.0;
        public double lastTfSecuredAt = -1.0;
        public double[] tfLaunchAt = new double[5] { -1, -1, -1, -1, -1 };
        public double[] outerSecuredAt = new double[5] { -1, -1, -1, -1, -1 };
        public double escortFirstUsedAt = -1.0;
        public double combinedHubAmmo, combinedHubFuel;
        public double minHubAmmoAfterCombine = -1.0, minHubFuelAfterCombine = -1.0;
        public double endHubAmmo = -1.0, endHubFuel = -1.0, endHubMats = -1.0, endHubParts = -1.0, endHubPers = -1.0, endHubMed = -1.0;
        public int tfLaunched, tfCompleted;
        public string techOrder = "";
        public string projectsDone = "";
        public string motorPool = "";
        public int convoysArrived, convoysLost, ambushesRepelled, ambushesCostly, ambushesOverrun;
        public int ambushOverrunsAfterEscort;
        public int autoSupplyLogs, manualConvoys, reconUses, expeditionAttempts;
        public int region1OpenedDay = -1, region2OpenedDay = -1;
        public double region1OpenedAt = -1.0, region2OpenedAt = -1.0;
        public int daysTotal, daysFiveTotal, daysAfter12, daysAfter12Five;
        public string dayFiveFlags = "";
        public double fiveOfFiveFractionAfter12 = 0.0;
        public int shortageWarnsRegion0, overrunLogsRegion0, pressedLogsRegion0, heldLogsRegion0;
        public int totalLogWarns;
        public long combineTick;
    }

    /// <summary>
    /// R10b RegionalBot (GDD 15.4 "Regional bot (Phase 3)"; deterministic, command-level only).
    /// Drives a RecoverySim from NewGame(seed) using the MVP local policy (SimBots.MvpStep, regionalEconomy flag)
    /// for the home zone plus the regional policy:
    ///   - every 60 s TF package check (hub stock >= TF package + 30 % buffer, free TF slot, lowest-index
    ///     Unentered outer zone) -> IssueTaskForceOp(0, zoneId);
    ///   - CombineRegion(0) as soon as CombineDeniedReason(0,0) == "";
    ///   - after combine: T2 research order convoy_doctrine -> route_planning -> escort_command ->
    ///     corridor_patrols -> air_bridge; motor pool truck x2 -> escort_apc x1 -> heavy_truck x1;
    ///     auto_supply ON for Delegated zones; regional projects biofuel_refinery -> hub_expansion ->
    ///     corridor_fortification -> regional_arsenal; Route Recon highest-risk edge while intel allows and
    ///     IntelSpentToday < 10; escorted manual convoys for outer-zone deficits (verdict REPELLED checked
    ///     with PreviewConvoy) so auto-supply never has to send unescorted convoys; New Region Expeditions
    ///     to regions 1, 2 when L >= 1 and region 0 is Secured (5/5);
    ///   - economy supplements: recipe targeting in the home zone for the TF package / steady reserves, ZAM
    ///     posture Fortified -> Balanced -> Recovery hysteresis on outer zones, and the home zone is kept as
    ///     the single Direct zone (re-taken after combine / Expedition arrivals) because ammo_press in a
    ///     Direct workshop is the only renewable ammo source above ZAM upkeep (see QA_LOG).
    /// </summary>
    public static class RegionalBot
    {
        public const int STEP_TICKS = 40;               // 2 s command cadence (same as MvpStep)
        public const long PACKAGE_CHECK_TICKS = 1200;   // 60 s package / expedition check
        public const double PACKAGE_BUFFER = 1.30;      // GDD 15.4: TF package + 30 % buffer

        static readonly string[] T2Order = new string[] { "convoy_doctrine", "route_planning", "escort_command", "water_purification", "corridor_patrols", "air_bridge" };
        static readonly string[] ProjectOrder = new string[] { "biofuel_refinery", "hub_expansion", "corridor_fortification", "regional_arsenal" };
        static readonly string[] PoolWanted = new string[] { "truck", "truck", "escort_apc", "heavy_truck" };
        // steady-state stock reserves at the hub zone (key order: food, water, med, mats, fuel, ammo, parts, pers)
        static readonly double[] SteadyReserve = new double[] { 45, 45, 8, 20, 18, 30, 16, 10 };
        // outer-zone supply service: top up when below target + low[k], fill to target + high[k]
        static readonly int[] SupplyKeyOrder = new int[] { 5, 4, 2, 3, 0, 1, 6 };   // ammo, fuel, med, food, water, mats, parts
        // extra hub target per established outer zone (keeps the hub stocked for deliveries) and the hub reserve never shipped
        static readonly double[] ZoneExtra = new double[] { 0, 0, 1, 2, 2, 2, 1, 0 };
        static readonly double[] HubReserve = new double[] { 25, 25, 4, 10, 8, 10, 6, 4 };

        static string F0(double v) { return v.ToString("0", System.Globalization.CultureInfo.InvariantCulture); }
        static string F1(double v) { return Math.Round(v, 1, MidpointRounding.AwayFromZero).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }
        static string F2(double v) { return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static double SupplyLow(int k) { return k == T.AMMO ? 6.0 : (k == T.FUEL ? 4.0 : (k + 1 < 8 && (k == T.FOOD || k == T.WATER) ? 6.0 : (k == T.MED ? 2.0 : (k == T.MATS ? 4.0 : 3.0)))); }
        static double SupplyHigh(int k) { return k == T.AMMO ? 14.0 : (k == T.FUEL ? 10.0 : (k + 1 < 8 && (k == T.FOOD || k == T.WATER) ? 14.0 : (k == T.MED ? 5.0 : (k == T.MATS ? 9.0 : 7.0)))); }

        static ZoneState HubZone(RecoverySim sim, RegionState reg)
        {
            if (reg == null || reg.HubZone < 0) return null;
            ZoneState hz = sim.GetZone(reg.HubZone);
            if (hz == null || !RecoverySim.IsAlive(hz, "hub")) return null;
            return hz;
        }

        static bool Covers(double[] stock, double[] cost, double mult)
        {
            for (int k = 0; k < 8; k++)
                if (cost[k] > 0 && stock[k] + 1e-9 < cost[k] * mult) return false;
            return true;
        }

        static bool HubPlaced(ZoneState home)
        {
            if (home == null) return false;
            for (int i = 0; i < home.Buildings.Count; i++)
                if (home.Buildings[i].Type == "hub" && !home.Buildings[i].Destroyed) return true;
            return false;
        }

        static bool AnyOuterPending(RecoverySim sim)
        {
            for (int slot = 1; slot < 5; slot++)
            {
                ZoneState oz = sim.GetZone(slot);
                if (oz != null && (oz.State == "Unentered" || oz.State == "Operation")) return true;
            }
            return false;
        }

        static bool ExpeditionPending(RecoverySim sim)
        {
            for (int rid = 1; rid <= 2; rid++)
            {
                RegionState tr = sim.GetRegion(rid);
                ZoneState tz = sim.GetZone(rid * 5);
                if (tr != null && tz != null && !tr.Opened && tz.State == "Locked") return true;
            }
            return false;
        }

        static int CountPool(RegionState reg, string kind)
        {
            int n = 0;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++) if (reg.ConvoyUnits[i].Kind == kind) n++;
            return n;
        }

        // ================================================================== Economy supplements
        /// <summary>Target stock levels at the home zone for the current strategic phase.</summary>
        static void StockTargets(RecoverySim sim, out double[] target)
        {
            target = new double[8];
            bool needTf = AnyOuterPending(sim);
            RegionState reg = sim.GetRegion(0);
            bool regSecured = reg != null && reg.Combined && sim.SecuredZones(0) == 5;
            bool needExped = regSecured && sim.State.Meta.CommandLevel >= 1 && ExpeditionPending(sim);
            int zones = 0;
            for (int slot = 1; slot < 5; slot++)
            {
                ZoneState oz = sim.GetZone(slot);
                if (oz != null && oz.Established && (oz.State == "Secured" || oz.State == "Contested")) zones++;
            }
            for (int k = 0; k < 8; k++)
            {
                double t;
                if (needTf) t = Balance.PACKAGE_TASK_FORCE[k] * PACKAGE_BUFFER;
                else if (needExped) t = Balance.PACKAGE_NEW_REGION[k] * PACKAGE_BUFFER;
                else t = SteadyReserve[k];
                target[k] = t + ZoneExtra[k] * zones;
            }
        }

        /// <summary>Recipe selection for idle engineers in the Direct home zone (runs before MvpStep so it pre-empts PickRecipe).
        /// Phase floors keep the next milestone (regional_net / Hub) affordable before stock is converted into recipes.</summary>
        static void HomeRecipePolicy(RecoverySim sim, RegionalBotResult r, bool verbose)
        {
            ZoneState z = sim.GetZone(0);
            if (z == null || z.Mode != "Direct" || !z.Established) return;
            if (z.State != "Active" && z.State != "Secured" && z.State != "Contested") return;
            if (!RecoverySim.IsAlive(z, "workshop") || sim.PowerEff(0) <= 0.0) return;
            bool net = sim.HasTech("regional_net");
            bool netActive = sim.State.Techs.Active == "regional_net";
            if (!net && !netActive && z.State != "Secured") return;      // pre-Secured: MVP policy owns the engineers
            bool hubPlaced = HubPlaced(z);
            double[] target;
            StockTargets(sim, out target);
            double floorMats = 0.0, floorFuel = 0.0, padFuel = 0.0;
            RegionState regHome = sim.GetRegion(0);
            double partsGoal = target[T.PARTS];
            int mode;
            if (!net && !netActive)
            {
                // saving for regional_net (parts 20 + mats 20 + fuel 10)
                mode = 1; floorMats = 20.0; floorFuel = 10.0; partsGoal = 20.0; target[T.PARTS] = 20.0;
            }
            else if (!hubPlaced)
            {
                // saving for the Regional Hub (mats 24 + parts 12 + fuel 4)
                mode = 2; floorMats = 24.0; floorFuel = 4.0; partsGoal = 12.0;
                if (target[T.PARTS] < 12.0) target[T.PARTS] = 12.0;
            }
            else
            {
                mode = 3; padFuel = 2.0;
                if (AnyOuterPending(sim)) floorMats = Math.Max(0.0, target[T.MATS]);   // hold the next TF package's mats reserve
                else if (regHome != null && regHome.Combined && (regHome.ActiveProject == null || regHome.ActiveProject.Length == 0))
                {
                    // hold mats for the next regional project so steady-state ammo/fuel recipes cannot starve it
                    for (int pi = 0; pi < ProjectOrder.Length; pi++)
                    {
                        if (regHome.ProjectsDone.Contains(ProjectOrder[pi])) continue;
                        ProjectDef ppd = T.Project(ProjectOrder[pi]);
                        if (ppd != null && ppd.Cost[T.MATS] > floorMats) floorMats = ppd.Cost[T.MATS];
                        break;
                    }
                }
            }
            double safetyAmmo = mode == 3 ? 24.0 : 16.0;
            double[] st = z.Stock;
            double fuelFloorHard = floorFuel + padFuel;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Kind != "eng" || u.Task != "idle") continue;
                string key = "";
                // water floor: while an outer zone still needs a TF package, engineers must not convert the water
                // reserve into fuel/med (that starved the water target and blocked the 4th TF Operation)
                bool needTfW = AnyOuterPending(sim);
                double waterKeep = needTfW ? Balance.PACKAGE_TASK_FORCE[T.WATER] * PACKAGE_BUFFER : 8.0;
                bool canParts = st[T.MATS] - 3.0 >= floorMats - 1e-9 && st[T.FUEL] - 1.0 >= fuelFloorHard - 1e-9;
                double matFloorFlow = Math.Min(floorMats, 8.0);   // ammo/fuel keep flowing even while mats are saved for a project/TF package
                bool canFuel = st[T.MATS] - 5.0 >= matFloorFlow - 1e-9 && st[T.WATER] - 4.0 >= waterKeep - 1e-9;
                bool canAmmo = st[T.MATS] - 4.0 >= matFloorFlow - 1e-9 && st[T.FUEL] - 1.0 >= fuelFloorHard - 1e-9;
                bool canAmmoEmergency = st[T.MATS] >= 4.0 && st[T.FUEL] >= 1.0;
                bool canMed = st[T.WATER] - 4.0 >= waterKeep - 1e-9 && st[T.PARTS] - 1.0 >= 3.0 - 1e-9;
                // 1. emergency healing stock; then phase gates (research / hub parts), ammo safety, targets
                bool canFuelEmerg = st[T.MATS] >= 5.0 && st[T.WATER] - 4.0 >= waterKeep - 1e-9;
                if (st[T.FUEL] < 8.0 && canFuelEmerg) key = "fuel_synth";       // fuel is ammo_press input + ZAM logistics: never let it hit 0
                else if (st[T.AMMO] < 18.0 && canAmmoEmergency) key = "ammo_press";   // never let the Direct defenders run dry (towers/SEC/APC hold fire at 0 ammo)
                else if (st[T.MED] < 1.0 && canMed) key = "med_synth";
                else if (mode != 3 && st[T.PARTS] < partsGoal - 1e-9 && canParts) key = "parts_fab";
                else if (st[T.AMMO] < safetyAmmo - 1e-9 && canAmmo) key = "ammo_press";
                else if (st[T.AMMO] < safetyAmmo - 1e-9 && canFuel) key = "fuel_synth";
                else if (st[T.PARTS] < partsGoal - 1e-9 && canParts) key = "parts_fab";
                else if (st[T.MED] < target[T.MED] - 1e-9 && canMed) key = "med_synth";
                else if (st[T.FUEL] < target[T.FUEL] - 1e-9 && canFuel) key = "fuel_synth";
                else if (st[T.AMMO] < target[T.AMMO] - 1e-9 && canAmmo) key = "ammo_press";
                else if (st[T.MED] < target[T.MED] - 1e-9 && canMed) key = "med_synth";
                if (key.Length == 0) continue;
                sim.IssueRecipe(u.Id, key);
            }
        }

        /// <summary>Basic ZAM GP estimate for a Delegated zone (uses the sim's own GP when no tech modifiers are active).</summary>
        static double GpBase(RecoverySim sim, ZoneState z)
        {
            double gp = 0.0;
            for (int i = 0; i < 9; i++) gp += z.Garrison[i] * Balance.Zam.GP_WEIGHTS[i];
            int towers = 0;
            for (int b = 0; b < z.Buildings.Count; b++)
            {
                BuildingState bs = z.Buildings[b];
                if (!bs.Built || bs.Destroyed) continue;
                if (bs.Type == "tower") towers++;
            }
            gp += Balance.Zam.GP_TOWER * towers;
            if (RecoverySim.IsAlive(z, "hq")) gp += Balance.Zam.GP_HQ;
            if (RecoverySim.IsAlive(z, "comms")) gp += Balance.Zam.GP_COMMS;
            return gp * sim.PowerEff(z.Id);
        }

        static double RpEstimate(RecoverySim sim, ZoneState z)
        {
            double zoneValue = Balance.Zam.ZONE_VALUE_BUILDING * RecoverySim.CountBuiltAliveTotal(z)
                + Balance.Zam.ZONE_VALUE_SITE * RecoverySim.RecoveredSites(z);
            return Balance.Zam.RP_BASE + Balance.Zam.RP_ZONE_VALUE * zoneValue
                + Balance.Zam.RP_THREAT * z.Threat + Balance.Zam.RP_T * sim.RogueTier();
        }

        /// <summary>Posture hysteresis for Delegated outer zones: Fortified while the Balanced ratio is marginal,
        /// Balanced once the threat has dropped (no fuel burn), Recovery when the much cheaper posture still holds.</summary>
        static void PosturePolicy(RecoverySim sim, RegionalBotResult r, bool verbose)
        {
            for (int slot = 1; slot < 5; slot++)
            {
                ZoneState z = sim.GetZone(slot);
                if (z == null || !z.Established || z.Mode != "Delegated") continue;
                if (z.State != "Secured" && z.State != "Contested") continue;
                double gp = GpBase(sim, z);
                double rp = RpEstimate(sim, z);
                if (rp < 1.0) rp = 1.0;
                double ratio = gp / rp;
                double ratioRec = (gp * 0.80) / rp;
                string want = z.Posture;
                if (z.Posture == "Fortified")
                {
                    if (ratio >= 1.06) want = (ratioRec >= 1.06 && z.Threat <= 1.5) ? "Recovery" : "Balanced";
                }
                else if (z.Posture == "Recovery")
                {
                    if (ratioRec < 1.01) want = ratio < 0.96 ? "Fortified" : "Balanced";
                }
                else
                {
                    if (ratio < 0.96) want = "Fortified";
                    else if (ratioRec >= 1.06 && z.Threat <= 1.5) want = "Recovery";
                }
                // Fortified without 2 fuel loses its GP bonus and keeps the x0.85 production penalty
                if (want == "Fortified" && z.Stock[T.FUEL] < Balance.Zam.FORTIFIED_FUEL) want = "Balanced";
                if (want != z.Posture)
                {
                    if (sim.SetPosture(z.Id, want) && verbose)
                        Console.WriteLine("[RegBot] " + F0(sim.Now) + "s posture " + z.Name + " " + z.Posture + " (GP/RP " + F2(ratio) + ", GP " + F1(gp) + " RP " + F1(rp) + ", threat " + F1(z.Threat) + ")");
                }
            }
        }

        // ================================================================== Home defence positioning
        // TakeDirect re-materialises the garrison around the HQ (fresh HP, Kills 0). MvpStep only walks idle units
        // back to the post when they are > 6 tiles away, so units spawned 3-5 tiles from the post never rejoin the
        // medic at (49.5, 46.5). Pull idle combat units and the medic back to the post when the zone is quiet.
        const double POST_X = 48.5, POST_Y = 45.5, MED_X = 49.5, MED_Y = 46.5;

        static void HomeDefensePositioning(RecoverySim sim)
        {
            ZoneState z = sim.GetZone(0);
            if (z == null || z.Mode != "Direct" || !z.Established) return;
            if (z.State != "Active" && z.State != "Secured" && z.State != "Contested") return;
            if (RecoverySim.RaiderAliveCount(z) > 0) return;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Task != "idle") continue;
                double tx = u.Kind == "med" ? MED_X : POST_X, ty = u.Kind == "med" ? MED_Y : POST_Y;
                double dx = u.X - tx, dy = u.Y - ty;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (u.Kind == "med") { if (d > 0.9) sim.IssueMove(new int[] { u.Id }, MED_X, MED_Y); }
                else if (u.Kind == "sec" || u.Kind == "apc" || u.Kind == "ifv" || u.Kind == "hel")
                { if (d > 1.8) sim.IssueMove(new int[] { u.Id }, POST_X, POST_Y); }
            }
        }

        // ================================================================== Regional commands
        static void T2Research(RecoverySim sim, RegionalBotResult r, bool verbose)
        {
            TechState ts = sim.State.Techs;
            if (ts.Active != null && ts.Active.Length > 0) return;
            for (int i = 0; i < T2Order.Length; i++)
            {
                string key = T2Order[i];
                if (sim.HasTech(key)) continue;
                if (sim.ResearchDisabledReason(key, 0) == "")
                {
                    if (sim.Research(key, 0))
                    {
                        TechDef td = T.Tech(key);
                        if (verbose) Console.WriteLine("[RegBot] " + F0(sim.Now) + "s research " + key + " (" + (td != null ? td.Name : key) + ")");
                    }
                }
                return;   // at most one order per step, strictly in order
            }
        }

        static void MotorPoolPolicy(RecoverySim sim, RegionState reg, ZoneState hub, RegionalBotResult r, bool verbose)
        {
            if (hub == null) return;
            int truckHave = CountPool(reg, "truck"), escortHave = CountPool(reg, "escort_apc"), heavyHave = CountPool(reg, "heavy_truck");
            for (int i = 0; i < PoolWanted.Length; i++)
            {
                string kind = PoolWanted[i];
                int cnt = kind == "truck" ? truckHave : (kind == "escort_apc" ? escortHave : heavyHave);
                if (cnt > 0)
                {
                    if (kind == "truck") truckHave--; else if (kind == "escort_apc") escortHave--; else heavyHave--;
                    continue;
                }
                ConvoyUnitDef ud = Balance.Convoys.Get(kind);
                if (ud == null) return;
                if (ud.PrereqTech != null && ud.PrereqTech.Length > 0 && !sim.HasTech(ud.PrereqTech)) return;
                if (!Covers(hub.Stock, ud.Cost, 1.0)) return;
                int id = sim.BuyConvoyUnit(0, kind);
                if (id >= 0 && verbose) Console.WriteLine("[RegBot] " + F0(sim.Now) + "s motor pool buy " + kind + " #" + id);
                return;
            }
        }

        /// <summary>True while at least one outer zone still needs a TF package launch (Unentered): projects wait
        /// until the hub can afford them on top of the next TF package + 30 % buffer so 5/5 Secured arrives first.</summary>
        static bool SavingForTf(RecoverySim sim)
        {
            for (int slot = 1; slot < 5; slot++)
            {
                ZoneState oz = sim.GetZone(slot);
                if (oz != null && oz.State == "Unentered") return true;
            }
            return false;
        }

        static void ProjectPolicy(RecoverySim sim, RegionState reg, ZoneState hub, RegionalBotResult r, bool verbose)
        {
            if (reg.ActiveProject != null && reg.ActiveProject.Length > 0) return;
            bool saving = SavingForTf(sim);
            for (int i = 0; i < ProjectOrder.Length; i++)
            {
                string key = ProjectOrder[i];
                if (reg.ProjectsDone.Contains(key)) continue;
                if (saving)
                {
                    ProjectDef pd = T.Project(key);
                    if (pd == null || hub == null) return;
                    bool extraOk = true;
                    for (int k = 0; k < 8; k++)
                    {
                        double need = pd.Cost[k] + Balance.PACKAGE_TASK_FORCE[k] * PACKAGE_BUFFER;
                        if (hub.Stock[k] + 1e-9 < need) { extraOk = false; break; }
                    }
                    if (!extraOk) return;
                }
                if (sim.ProjectDisabledReason(key, 0) == "")
                {
                    if (sim.StartRegionProject(0, key) && verbose)
                    {
                        ProjectDef pd = T.Project(key);
                        Console.WriteLine("[RegBot] " + F0(sim.Now) + "s regional project start " + key + " (" + (pd != null ? pd.Name : key) + ")");
                    }
                }
                return;   // strict order: wait for the first unfinished project
            }
        }

        static void RouteReconPolicy(RecoverySim sim, RegionState reg, RegionalBotResult r, bool verbose)
        {
            if (!reg.Combined) return;
            bool routePlanning = sim.HasTech("route_planning");
            double cost = routePlanning ? Balance.Regional.RECON_COST_ROUTE_PLANNING : Balance.Regional.RECON_COST;
            int guard = 0;
            while (reg.IntelSpentToday < 10.0 - 1e-9 && reg.Intel + 1e-9 >= cost && guard < 3)
            {
                bool night = sim.IsNightAt(sim.Now);
                int best = -1; double bestRisk = -1.0;
                for (int pass = 0; pass < 2 && best < 0; pass++)
                {
                    for (int e = 0; e < Ids.EdgeCount; e++)
                    {
                        bool active = reg.ReconUntil[e] > sim.Now;
                        if (pass == 0 && active) continue;
                        double p = sim.EdgeRiskForConvoy(reg, e, false, night, null, true);
                        if (p > bestRisk + 1e-12) { bestRisk = p; best = e; }
                    }
                }
                if (best < 0) break;
                if (!sim.IssueRouteRecon(0, best)) break;
                r.reconUses++;
                if (verbose && guard == 0)
                    Console.WriteLine("[RegBot] " + F0(sim.Now) + "s route recon edge " + best + " (risk " + F1(bestRisk * 100.0) + "%, intel " + F1(reg.Intel) + ", spent today " + F1(reg.IntelSpentToday) + ")");
                guard++;
            }
        }

        static int EdgeBetweenSlots(int slotA, int slotB)
        {
            for (int e = 0; e < Ids.EdgeCount; e++)
                if ((Ids.EdgeA[e] == slotA && Ids.EdgeB[e] == slotB) || (Ids.EdgeA[e] == slotB && Ids.EdgeB[e] == slotA)) return e;
            return -1;
        }

        static double PathMaxRisk(RecoverySim sim, RegionState reg, int[] routeGlobal, bool night)
        {
            double max = 0.0;
            int baseId = reg.Id * Ids.ZonesPerRegion;
            for (int leg = 0; leg + 1 < routeGlobal.Length; leg++)
            {
                int e = EdgeBetweenSlots(routeGlobal[leg] - baseId, routeGlobal[leg + 1] - baseId);
                if (e < 0) continue;
                double p = sim.EdgeRiskForConvoy(reg, e, false, night, null, true);
                if (p > max) max = p;
            }
            return max;
        }

        /// <summary>
        /// Supply service for the Delegated outer zones: pre-emptively top up deficits with escorted convoys
        /// (minimum 1 APxC, more until PreviewConvoy reports REPELLED). Keeping zone stock above the auto-supply
        /// target means auto-supply stays ON but has no unescorted convoy to send, so no convoy can be Overrun.
        /// </summary>
        static void SupplyPolicy(RecoverySim sim, RegionState reg, ZoneState hub, RegionalBotResult r, bool verbose)
        {
            if (!reg.Combined || hub == null) return;
            if (RecoverySim.CountEnRoute(reg) >= sim.ConvoySlots(0)) return;
            // needs at least one idle escort: the bot never sends an unescorted convoy
            int escortIdle = 0;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
                if (reg.ConvoyUnits[i].State == "Idle" && reg.ConvoyUnits[i].Kind == "escort_apc") escortIdle++;
            if (escortIdle <= 0) return;
            bool night = sim.IsNightAt(sim.Now);
            int bestSlot = -1, bestKey = -1; double bestScore = -1.0; int[] bestRoute = null; double bestCargo = 0.0;
            for (int slot = 1; slot < 5; slot++)
            {
                ZoneState dz = sim.GetZone(slot);
                if (dz == null || !dz.Established || dz.Mode != "Delegated") continue;
                if (dz.State != "Secured" && dz.State != "Contested") continue;
                if (!(RecoverySim.IsAlive(dz, "depot") || RecoverySim.IsAlive(dz, "hub"))) continue;
                int[] route = null;
                double pathRisk = -1.0;
                for (int ki = 0; ki < SupplyKeyOrder.Length; ki++)
                {
                    int k = SupplyKeyOrder[ki];
                    double target = sim.AutoSupplyTarget(dz, k);
                    double low = target + SupplyHigh(k) + 6.0;   // keep outer zones comfortably stocked (they burn ammo daily under ZAM)
                    if (dz.Stock[k] >= low - 1e-9) continue;
                    double fillTo = target + SupplyHigh(k);
                    double candCargo = fillTo - dz.Stock[k];
                    double keep = HubReserve[k];
                    bool savingPkg = AnyOuterPending(sim) || (reg.Combined && sim.SecuredZones(0) == 5 && sim.State.Meta.CommandLevel >= 1 && ExpeditionPending(sim));
                    if (savingPkg)
                    {
                        double[] saveTgt;
                        StockTargets(sim, out saveTgt);
                        if (saveTgt != null && saveTgt[k] > keep) keep = saveTgt[k];   // save for next TF package / expedition
                    }
                    double avail = hub.Stock[k] - keep;
                    if (avail < 1.0) continue;
                    if (candCargo > avail) candCargo = avail;
                    if (candCargo < 1.0) candCargo = 1.0;
                    if (route == null)
                    {
                        route = sim.FindAutoRoute(0, hub.Id, dz.Id, false);
                        if (route == null || route.Length < 2) break;
                        pathRisk = PathMaxRisk(sim, reg, route, night);
                    }
                    // candidate score: largest supply gap first (ammo/fuel weighted), so no single zone monopolises the escort
                    double gap = fillTo - dz.Stock[k];
                    double score = gap + (k == T.AMMO ? 25.0 : (k == T.FUEL ? 12.0 : 0.0));
                    if (score > bestScore + 1e-9)
                    {
                        bestScore = score; bestSlot = slot; bestKey = k; bestRoute = route; bestCargo = candCargo;
                    }
                    break;   // one key per zone per pass (highest priority deficit)
                }
            }
            if (bestSlot < 0 || bestRoute == null) return;
            ZoneState dest = sim.GetZone(bestSlot);
            // choose an idle road transport (prefer truck when it fits, else heavy, else truck)
            int trIdx = -1; double trCap = 0.0;
            ConvoyUnitDef dt = Balance.Convoys.Get("truck"), dh = Balance.Convoys.Get("heavy_truck");
            int idleTruck = -1, idleHeavy = -1;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
            {
                ConvoyUnitState u = reg.ConvoyUnits[i];
                if (u.State != "Idle") continue;
                if (u.Kind == "truck" && idleTruck < 0) idleTruck = i;
                else if (u.Kind == "heavy_truck" && idleHeavy < 0) idleHeavy = i;
            }
            if (idleTruck >= 0 && dt != null && bestCargo <= dt.Cargo + 1e-9) { trIdx = idleTruck; trCap = dt.Cargo; }
            else if (idleHeavy >= 0 && dh != null) { trIdx = idleHeavy; trCap = dh.Cargo; }
            else if (idleTruck >= 0 && dt != null) { trIdx = idleTruck; trCap = dt.Cargo; }
            if (trIdx < 0) return;
            double cargo = Math.Min(bestCargo, trCap);
            if (cargo < 1.0) return;
            int[] idleEsc = new int[escortIdle];
            int n = 0;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
                if (reg.ConvoyUnits[i].State == "Idle" && reg.ConvoyUnits[i].Kind == "escort_apc") idleEsc[n++] = reg.ConvoyUnits[i].Id;
            int maxEsc = Math.Min(3, idleEsc.Length);
            double[] cargoArr = new double[8];
            cargoArr[bestKey] = cargo;
            for (int use = 1; use <= maxEsc; use++)
            {
                ConvoyRequest req = new ConvoyRequest();
                req.RegionId = 0;
                req.Origin = hub.Id;
                req.Dest = dest.Id;
                req.Path = bestRoute;
                req.AutoRoute = false;
                req.Cargo = cargoArr;
                req.TransportIds = new int[] { reg.ConvoyUnits[trIdx].Id };
                req.EscortIds = new int[use];
                for (int i = 0; i < use; i++) req.EscortIds[i] = idleEsc[i];
                req.DepartAt = sim.Now;
                ConvoyPlan plan = sim.PreviewConvoy(req);
                if (!plan.ok) return;
                if (plan.verdict == "OVERRUN RISK" || plan.verdict == "N/A") continue;   // COSTLY still never Overruns (E >= 0.6A)
                int cid = sim.DispatchConvoy(req);
                if (cid >= 0)
                {
                    r.manualConvoys++;
                    if (verbose)
                        Console.WriteLine("[RegBot] " + F0(sim.Now) + "s escorted convoy #" + cid + ": " + hub.Name + " -> " + dest.Name + " " + Balance.RESOURCE_KEYS[bestKey] + " " + F1(cargo) + " (" + reg.ConvoyUnits[trIdx].Kind + " +" + use + " escort_apc, route risk " + F1(PathMaxRisk(sim, reg, bestRoute, night) * 100.0) + "%, E " + F1(plan.ePower) + " vs A " + F1(plan.aEst) + ")");
                }
                return;
            }
        }

        // ================================================================== Main runner
        /// <summary>Diagnostic per-20 s state dump (off by default).</summary>
        public static bool diagDump = false;

        public static RegionalBotResult Run(int seed, long maxTicks, bool verbose = false)
        {
            RegionalBotResult r = new RegionalBotResult();
            r.name = "regional";
            RecoverySim sim = RecoverySim.NewGame(seed);
            int maxDay = (int)(maxTicks / Balance.TICKS_PER_DAY) + 2;
            bool[] dayFive = new bool[maxDay];
            bool[] dayCounted = new bool[maxDay];
            bool escortSeen = false;
            int maxLogSeen = 0;

            while (sim.TickCount < maxTicks)
            {
                if (sim.HasBlockingModal())
                {
                    if (!SimBots.ResolveModals(sim, 0)) break;
                }
                long tk = sim.TickCount;
                double t = tk * Balance.DT;
                if (tk % STEP_TICKS == 0L)
                {
                    HomeRecipePolicy(sim, r, verbose);
                    ZoneState home0 = sim.GetZone(0);
                    if (home0 != null && home0.Mode == "Direct") { SimBots.MvpStep(sim, true); HomeDefensePositioning(sim); }
                    RegionalStep(sim, r, tk, t, verbose);
                    if (diagDump && verbose && tk % (PACKAGE_CHECK_TICKS * 2L) == 0L)
                    {
                        ZoneState h0 = sim.GetZone(0);
                        if (h0 != null)
                            Console.WriteLine("[RegBot] @" + F0(t) + "s " + h0.State + "/" + h0.Mode + " ctl" + F0(h0.Control) + " stab" + F0(h0.Stability) + " thr" + F0(h0.Threat)
                                + " F" + F0(h0.Stock[0]) + " W" + F0(h0.Stock[1]) + " M" + F1(h0.Stock[2]) + " mats" + F1(h0.Stock[3]) + " fuel" + F1(h0.Stock[4]) + " ammo" + F1(h0.Stock[5]) + " parts" + F1(h0.Stock[6]) + " pers" + F1(h0.Stock[7])
                                + " | units=" + h0.Units.Count + " raiders=" + RecoverySim.RaiderAliveCount(h0) + " waves=" + h0.Raid.WaveCount
                                + " | z1=" + sim.GetZone(1).State + "/" + sim.GetZone(1).Posture + " z2=" + sim.GetZone(2).State + "/" + sim.GetZone(2).Posture
                                + " z3=" + sim.GetZone(3).State + "/" + sim.GetZone(3).Posture + " z4=" + sim.GetZone(4).State + "/" + sim.GetZone(4).Posture);
                    }
                }
                sim.Tick();

                // ---- per-tick tracking (cheap)
                long tkNow = sim.TickCount;
                double now = tkNow * Balance.DT;
                ZoneState home = sim.GetZone(0);
                RegionState reg = sim.GetRegion(0);
                if (r.hubAt < 0 && HubZone(sim, reg) != null) { r.hubAt = now; if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s Regional Hub online"); }
                if (r.regionalNetAt < 0 && sim.HasTech("regional_net")) { r.regionalNetAt = now; if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s regional_net complete"); }
                if (r.securedAt < 0 && home != null && home.State == "Secured") { r.securedAt = now; if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s home zone Secured (anchor)"); }
                if (r.firstCombineAt < 0 && reg != null && reg.Combined) { r.firstCombineAt = now; r.combineTick = tkNow; if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s region 0 COMBINED (L=" + sim.State.Meta.CommandLevel + ")"); }
                if (r.fiveOfFiveAt < 0 && reg != null && reg.Combined && sim.SecuredZones(0) == 5) { r.fiveOfFiveAt = now; if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s region 0 at 5/5 Secured"); }
                if (reg != null)
                {
                    for (int slot = 1; slot < 5; slot++)
                    {
                        ZoneState oz = sim.GetZone(slot);
                        if (oz == null) continue;
                        if (oz.State == "Operation" && r.tfLaunchAt[slot] < 0) r.tfLaunchAt[slot] = now;
                        if (oz.State == "Secured" && r.outerSecuredAt[slot] < 0)
                        {
                            r.outerSecuredAt[slot] = now;
                            r.lastTfSecuredAt = now;
                            r.tfCompleted++;
                            if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s outer zone " + slot + " (" + oz.Name + ") Secured");
                        }
                    }
                    if (!escortSeen)
                    {
                        for (int i = 0; i < reg.Convoys.Count; i++)
                        {
                            ConvoyOrder c = reg.Convoys[i];
                            if (c.Escorts != null && c.Escorts.Length > 0) { escortSeen = true; r.escortFirstUsedAt = now; break; }
                        }
                    }
                    if (sim.State.Log.Count > maxLogSeen)
                    {
                        for (int li = maxLogSeen; li < sim.State.Log.Count; li++)
                        {
                            LogEntry le = sim.State.Log[li];
                            string tx = le.Text ?? "";
                            bool inRegion0 = le.ZoneId >= 0 && le.ZoneId < 5;
                            if (le.Kind == "warn" || le.Kind == "red")
                            {
                                if (tx.IndexOf("Shortage in ", StringComparison.Ordinal) >= 0 && inRegion0) r.shortageWarnsRegion0++;
                                if (tx.IndexOf("ZAM ", StringComparison.Ordinal) >= 0 && tx.IndexOf(": OVERRUN", StringComparison.Ordinal) >= 0 && inRegion0) r.overrunLogsRegion0++;
                                if (tx.IndexOf("ZAM ", StringComparison.Ordinal) >= 0 && tx.IndexOf(": raid pressed", StringComparison.Ordinal) >= 0 && inRegion0) r.pressedLogsRegion0++;
                                if (tx.IndexOf("Auto-supply: ", StringComparison.Ordinal) >= 0) r.autoSupplyLogs++;
                                if (tx.IndexOf("Convoy lost on ", StringComparison.Ordinal) >= 0 && escortSeen) r.ambushOverrunsAfterEscort++;
                            }
                        }
                        maxLogSeen = sim.State.Log.Count;
                    }
                    if (reg.Combined)
                    {
                        ZoneState hz = sim.GetZone(reg.HubZone >= 0 ? reg.HubZone : 0);
                        if (hz != null)
                        {
                            double am = hz.Stock[T.AMMO], fu = hz.Stock[T.FUEL];
                            if (r.minHubAmmoAfterCombine < 0 || am < r.minHubAmmoAfterCombine) r.minHubAmmoAfterCombine = am;
                            if (r.minHubFuelAfterCombine < 0 || fu < r.minHubFuelAfterCombine) r.minHubFuelAfterCombine = fu;
                        }
                    }
                }
                RegionState tr1 = sim.GetRegion(1), tr2 = sim.GetRegion(2);
                if (r.region1OpenedAt < 0 && tr1 != null && tr1.Opened) { r.region1OpenedAt = now; r.region1OpenedDay = 1 + (int)(now / Balance.DAY_SEC); if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s region 1 opened"); }
                if (r.region2OpenedAt < 0 && tr2 != null && tr2.Opened) { r.region2OpenedAt = now; r.region2OpenedDay = 1 + (int)(now / Balance.DAY_SEC); if (verbose) Console.WriteLine("[RegBot] " + F0(now) + "s region 2 opened"); }
                if (tkNow > 0 && tkNow % Balance.TICKS_PER_DAY == 0)
                {
                    int dayIdx = (int)(tkNow / Balance.TICKS_PER_DAY);
                    RegionState rg = sim.GetRegion(0);
                    bool five = rg != null && rg.Combined && sim.SecuredZones(0) == 5;
                    if (dayIdx >= 0 && dayIdx < maxDay) { dayFive[dayIdx] = five; dayCounted[dayIdx] = true; }
                }
                if (sim.State.Meta.Outcome != "playing") break;
            }

            // ---- finalise result
            ZoneState hzFin = sim.GetZone(0);
            RegionState reg0 = sim.GetRegion(0);
            r.finalTick = sim.TickCount; r.finalNow = sim.Now; r.finalDigest = sim.Digest();
            r.outcome = sim.State.Meta.Outcome; r.defeated = r.outcome != "playing" && r.outcome != "victory";
            StatsState st = sim.State.Meta.Stats;
            r.convoysArrived = st.ConvoysArrived; r.convoysLost = st.ConvoysLost;
            r.ambushesOverrun = st.AmbushesOverrun; r.ambushesRepelled = st.AmbushesRepelled; r.ambushesCostly = st.AmbushesCostly;
            r.buildingsLost = st.BuildingsLost; r.unitsLost = st.UnitsLost; r.unitsTrained = st.UnitsTrained;
            r.raidersKilled = st.RaidersKilled; r.raiderEscapes = st.RaiderEscapes; r.wavesRepelled = st.WavesRepelled; r.hauls = st.Hauls;
            r.endHubAmmo = hzFin != null ? hzFin.Stock[T.AMMO] : 0.0;
            r.endHubFuel = hzFin != null ? hzFin.Stock[T.FUEL] : 0.0;
            r.endHubMats = hzFin != null ? hzFin.Stock[T.MATS] : 0.0;
            r.endHubParts = hzFin != null ? hzFin.Stock[T.PARTS] : 0.0;
            r.endHubPers = hzFin != null ? hzFin.Stock[T.PERS] : 0.0;
            r.endHubMed = hzFin != null ? hzFin.Stock[T.MED] : 0.0;
            r.zoneState = hzFin != null ? hzFin.State : ""; r.control = hzFin != null ? hzFin.Control : 0; r.stability = hzFin != null ? hzFin.Stability : 0; r.threat = hzFin != null ? hzFin.Threat : 0;
            r.hubBuilt = HubZone(sim, reg0) != null; r.hubZoneSet = reg0 != null && reg0.HubZone == 0;
            r.combineReadiness = sim.GetHudSnapshot().Combine.RegionReadiness;
            r.keyRestored = hzFin != null ? RecoverySim.KRestored(hzFin) : 0;
            r.recoveredSites = hzFin != null ? RecoverySim.RecoveredSites(hzFin) : 0;
            r.waves = hzFin != null ? hzFin.Raid.WaveCount : 0;
            StringBuilder tb = new StringBuilder();
            for (int i = 0; i < sim.State.Techs.Done.Count; i++) { if (tb.Length > 0) tb.Append(","); tb.Append(sim.State.Techs.Done[i]); }
            r.techOrder = tb.ToString();
            StringBuilder pb = new StringBuilder();
            if (reg0 != null) for (int i = 0; i < ProjectOrder.Length; i++) if (reg0.ProjectsDone.Contains(ProjectOrder[i])) { if (pb.Length > 0) pb.Append(","); pb.Append(ProjectOrder[i]); }
            r.projectsDone = pb.ToString();
            StringBuilder mb = new StringBuilder();
            if (reg0 != null)
                for (int i = 0; i < reg0.ConvoyUnits.Count; i++) { if (mb.Length > 0) mb.Append(","); mb.Append(reg0.ConvoyUnits[i].Kind).Append(":").Append(reg0.ConvoyUnits[i].State); }
            r.motorPool = mb.ToString();
            int dAfter = 0, dAfterFive = 0, dTot = 0, dTotFive = 0;
            StringBuilder fb = new StringBuilder();
            for (int d = 0; d < maxDay; d++)
            {
                if (!dayCounted[d]) continue;
                bool five = dayFive[d];
                if (five) { dTotFive++; if (d >= 12) dAfterFive++; }
                dTot++;
                if (d >= 12)
                {
                    dAfter++;
                    fb.Append(five ? '1' : '0');
                }
            }
            r.daysTotal = dTot; r.daysFiveTotal = dTotFive; r.daysAfter12 = dAfter; r.daysAfter12Five = dAfterFive;
            r.fiveOfFiveFractionAfter12 = dAfter > 0 ? (double)dAfterFive / (double)dAfter : 0.0;
            r.dayFiveFlags = fb.ToString();
            r.autoSupplyLogs = 0;
            for (int li = 0; li < sim.State.Log.Count; li++)
            {
                LogEntry le = sim.State.Log[li];
                if (le.Text == null) continue;
                if (le.Text.IndexOf("Auto-supply: ", StringComparison.Ordinal) >= 0) r.autoSupplyLogs++;
                if (le.Kind == "warn" || le.Kind == "red") r.totalLogWarns++;
                if (le.Text.IndexOf("ZAM ", StringComparison.Ordinal) >= 0 && le.Text.IndexOf(": raid held", StringComparison.Ordinal) >= 0 && le.ZoneId >= 0 && le.ZoneId < 5) r.heldLogsRegion0++;
            }
            return r;
        }

        /// <summary>One 2 s regional policy evaluation (reads sim state only; no hidden bot state).</summary>
        static void RegionalStep(RecoverySim sim, RegionalBotResult r, long tk, double t, bool verbose)
        {
            RegionState reg = sim.GetRegion(0);
            if (reg == null) return;
            ZoneState home = sim.GetZone(0);

            // ---- 1. Keep the home hub zone under direct command once the region is combined
            // (it is the ammo/recipe factory; CombineRegion / Expedition arrivals demote it to Delegated).
            if (reg.Combined && home != null && home.Established && home.Mode != "Direct"
                && (home.State == "Active" || home.State == "Secured" || home.State == "Contested"))
            {
                if (sim.TakeDirect(0) && verbose)
                    Console.WriteLine("[RegBot] " + F0(t) + "s home zone (hub) re-taken under direct command");
            }

            ZoneState hub = HubZone(sim, reg);

            // ---- 2. auto_supply is kept OFF for Delegated zones: the sim's auto-supply only adds escorts when
            // the predicted risk is >= 8 %, so at low risk it would dispatch unescorted convoys that can be Overrun
            // at T >= 1. SupplyPolicy below sends escorted convoys instead (zero Overrun after escorts are used).
            if (reg.Combined)
            {
                for (int slot = 0; slot < 5; slot++)
                {
                    ZoneState z = sim.GetZone(slot);
                    if (z == null || !z.Established || z.Mode != "Delegated") continue;
                    if (z.State != "Active" && z.State != "Secured" && z.State != "Contested") continue;
                    if (z.AutoSupply) sim.ToggleAutoSupply(z.Id);   // force OFF (returns new state)
                }
            }

            // ---- 3. TF package check + New Region Expeditions every 60 s
            if (tk % PACKAGE_CHECK_TICKS == 0L)
            {
                if (hub != null && sim.TfUsed() < sim.TfCap())
                {
                    for (int slot = 1; slot < 5; slot++)
                    {
                        ZoneState oz = sim.GetZone(slot);
                        if (oz == null || oz.State != "Unentered") continue;
                        if (Covers(hub.Stock, Balance.PACKAGE_TASK_FORCE, PACKAGE_BUFFER))
                        {
                            if (sim.IssueTaskForceOp(0, oz.Id))
                            {
                                r.tfLaunched++;
                                r.tfLaunchAt[slot] = t;
                                if (r.firstTfLaunchAt < 0) r.firstTfLaunchAt = t;
                                if (verbose)
                                    Console.WriteLine("[RegBot] " + F0(t) + "s Task Force Operation launched: zone " + slot + " (" + oz.Name + "), hub F" + F0(hub.Stock[0]) + " W" + F0(hub.Stock[1]) + " M" + F0(hub.Stock[2]) + " mats" + F0(hub.Stock[3]) + " fuel" + F0(hub.Stock[4]) + " ammo" + F0(hub.Stock[5]) + " parts" + F0(hub.Stock[6]) + " pers" + F0(hub.Stock[7]));
                            }
                        }
                        break;   // lowest-index Unentered zone only
                    }
                }
                // New Region Expeditions: GDD 15.4 "advance to regions 1, 2 via New Region Expedition when L >= 1 and region 0 Secured"
                if (reg.Combined && sim.SecuredZones(0) == 5 && sim.State.Meta.CommandLevel >= 1 && hub != null)
                {
                    for (int rid = 1; rid <= 2; rid++)
                    {
                        RegionState trg = sim.GetRegion(rid);
                        ZoneState tz = sim.GetZone(rid * 5);
                        if (trg == null || tz == null || trg.Opened || tz.State != "Locked") continue;
                        if (Covers(hub.Stock, Balance.PACKAGE_NEW_REGION, PACKAGE_BUFFER))
                        {
                            r.expeditionAttempts++;
                            if (sim.IssueExpedition(rid, tz.Id, "new_region") && verbose)
                                Console.WriteLine("[RegBot] " + F0(t) + "s New Region Expedition dispatched to region " + rid + " (zone " + tz.Id + ")");
                        }
                        break;
                    }
                }
            }

            // ---- 4. Combine as soon as the readiness rule holds
            if (!reg.Combined && sim.CombineDeniedReason(0, 0) == "")
            {
                if (sim.CombineRegion(0))
                {
                    r.firstCombineAt = t; r.combineTick = tk;
                    ZoneState hzNow = sim.GetZone(0);
                    r.combinedHubAmmo = hzNow != null ? hzNow.Stock[T.AMMO] : 0.0;
                    r.combinedHubFuel = hzNow != null ? hzNow.Stock[T.FUEL] : 0.0;
                    if (verbose)
                        Console.WriteLine("[RegBot] " + F0(t) + "s CombineRegion(0) accepted (interdiction 20, L=" + sim.State.Meta.CommandLevel + ")");
                    if (home != null && home.Mode != "Direct" && sim.TakeDirect(0) && verbose)
                        Console.WriteLine("[RegBot] " + F0(t) + "s home zone (hub) re-taken under direct command");
                    // combine_region raises L to 1 (2 TF slots): launch the next TF Operation immediately instead of
                    // waiting for the next 60 s package check, so the 4th outer zone secures on the day-13 boundary
                    if (hub != null && sim.TfUsed() < sim.TfCap())
                    {
                        for (int slot = 1; slot < 5; slot++)
                        {
                            ZoneState oz2 = sim.GetZone(slot);
                            if (oz2 == null || oz2.State != "Unentered") continue;
                            if (Covers(hub.Stock, Balance.PACKAGE_TASK_FORCE, PACKAGE_BUFFER) && sim.IssueTaskForceOp(0, oz2.Id))
                            {
                                r.tfLaunched++;
                                r.tfLaunchAt[slot] = t;
                                if (r.firstTfLaunchAt < 0) r.firstTfLaunchAt = t;
                                if (verbose) Console.WriteLine("[RegBot] " + F0(t) + "s Task Force Operation launched: zone " + slot + " (" + oz2.Name + ") [post-combine slot]");
                            }
                            break;
                        }
                    }
                }
            }

            if (!reg.Combined) return;

            // ---- 5. After combine: T2 research, motor pool, projects, recon, postures, escorted supply
            T2Research(sim, r, verbose);
            MotorPoolPolicy(sim, reg, hub, r, verbose);
            ProjectPolicy(sim, reg, hub, r, verbose);
            RouteReconPolicy(sim, reg, r, verbose);
            PosturePolicy(sim, r, verbose);
            SupplyPolicy(sim, reg, hub, r, verbose);
        }

        // ================================================================== CLI runner (--bot=regional)
        public const int DefaultDays = 20;   // regional review window: day 13..20 all at 5/5 (steady state before the 40-day campaign horizon)

        public static RegionalBotResult Run(int seed, int maxDays)
        {
            return Run(seed, (long)maxDays * Balance.TICKS_PER_DAY, false);
        }

        static string F(double v) { return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>Drives one live-sim policy step (called every STEP_TICKS by Boot demos / tools).</summary>
        public static void LiveStep(RecoverySim sim, RegionalBotResult r, bool verbose)
        {
            long tk = sim.TickCount;
            double t = tk * Balance.DT;
            HomeRecipePolicy(sim, r, verbose);
            ZoneState home0 = sim.GetZone(0);
            if (home0 != null && home0.Mode == "Direct") { SimBots.MvpStep(sim, true); HomeDefensePositioning(sim); }
            RegionalStep(sim, r, tk, t, verbose);
        }

        public static int RunRegionalBot(int seed, int maxDays)
        {
            Console.WriteLine("[RegBot] === Regional bot, seed " + seed + ", maxDays " + maxDays + " ===");
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            RegionalBotResult r = Run(seed, (long)maxDays * Balance.TICKS_PER_DAY, true);
            sw.Stop();
            Console.WriteLine("[RegBot] timeline: secured=" + F(r.securedAt) + "s regionalNet=" + F(r.regionalNetAt) + "s hub=" + F(r.hubAt) + "s firstTfLaunch=" + F(r.firstTfLaunchAt) + "s TFlaunched=" + r.tfLaunched + "/" + r.tfCompleted + " outerSecured(z1..4)=" + F(r.outerSecuredAt[1]) + "/" + F(r.outerSecuredAt[2]) + "/" + F(r.outerSecuredAt[3]) + "/" + F(r.outerSecuredAt[4]) + "s combine=" + F(r.firstCombineAt) + "s deltaAfterSecured=" + F(r.firstCombineAt - r.securedAt) + "s 5/5=" + F(r.fiveOfFiveAt) + "s");
            Console.WriteLine("[RegBot] steady: days=" + r.daysTotal + " days5of5=" + r.daysFiveTotal + " afterDay12=" + r.daysAfter12Five + "/" + r.daysAfter12 + " (" + (r.daysAfter12 > 0 ? F(r.fiveOfFiveFractionAfter12 * 100.0) : "0") + "%) 5/5AtDay=" + (r.fiveOfFiveAt >= 0 ? (1 + (int)(r.fiveOfFiveAt / Balance.DAY_SEC)) : -1) + " flags=" + r.dayFiveFlags);
            Console.WriteLine("[RegBot] convoys: arrived=" + r.convoysArrived + " lost=" + r.convoysLost + " manualEscorted=" + r.manualConvoys + " autoSupplyLogs=" + r.autoSupplyLogs + " ambushRepelled=" + r.ambushesRepelled + " costly=" + r.ambushesCostly + " overrun=" + r.ambushesOverrun + " afterEscorts=" + r.ambushOverrunsAfterEscort + " escortFirstUsed=" + F(r.escortFirstUsedAt) + "s reconUses=" + r.reconUses + " expeditions=" + r.expeditionAttempts + " r1=" + (r.region1OpenedAt >= 0 ? F(r.region1OpenedAt) + "s" : "-") + " r2=" + (r.region2OpenedAt >= 0 ? F(r.region2OpenedAt) + "s" : "-"));
            Console.WriteLine("[RegBot] projects: done=[" + r.projectsDone + "] motorPool=[" + r.motorPool + "]");
            Console.WriteLine("[RegBot] techs: done=[" + r.techOrder + "]");
            Console.WriteLine("[RegBot] balance: hubAmmo=" + F(r.endHubAmmo) + " (atCombine " + F(r.combinedHubAmmo) + ", minAfter " + F(r.minHubAmmoAfterCombine) + ") hubFuel=" + F(r.endHubFuel) + " (atCombine " + F(r.combinedHubFuel) + ", minAfter " + F(r.minHubFuelAfterCombine) + ") hubMats=" + F(r.endHubMats) + " hubParts=" + F(r.endHubParts) + " hubMed=" + F(r.endHubMed) + " hubPers=" + F(r.endHubPers));
            Console.WriteLine("[RegBot] zam(region0): heldLogs=" + r.heldLogsRegion0 + " pressedLogs=" + r.pressedLogsRegion0 + " overrunLogs=" + r.overrunLogsRegion0 + " shortageWarns=" + r.shortageWarnsRegion0 + " buildingsLost=" + r.buildingsLost + " unitsLost=" + r.unitsLost);
            Console.WriteLine("[RegBot] final: digest=" + r.finalDigest + " tick=" + r.finalTick + " outcome=" + r.outcome + " wall=" + F(sw.Elapsed.TotalSeconds) + "s");

            List<string> fails = new List<string>();
            if (r.outcome != "playing" && r.outcome != "victory") fails.Add("outcome=" + r.outcome);
            if (r.firstCombineAt < 0) fails.Add("never combined");
            else if (r.securedAt >= 0 && r.firstCombineAt - r.securedAt > 3600.0 + 1e-6) fails.Add("combine " + F(r.firstCombineAt - r.securedAt) + "s after Secured > 3600s");
            if (r.daysAfter12 <= 0) fails.Add("no days after day 12");
            else if (r.fiveOfFiveFractionAfter12 < 0.90 - 1e-9) fails.Add("5/5 days after day 12 = " + r.daysAfter12Five + "/" + r.daysAfter12);
            if (r.ambushesOverrun != 0) fails.Add("overrun convoys=" + r.ambushesOverrun);
            if (r.escortFirstUsedAt < 0) fails.Add("escorts never used");
            if (r.convoysArrived < 5) fails.Add("convoysArrived " + r.convoysArrived + " < 5");
            if (r.endHubAmmo < 5.0) fails.Add("hub ammo " + F(r.endHubAmmo) + " < 5");
            if (r.endHubFuel < 1.0) fails.Add("hub fuel " + F(r.endHubFuel) + " < 1");
            if (r.shortageWarnsRegion0 > 0) fails.Add("region0 shortage warns=" + r.shortageWarnsRegion0);
            if (fails.Count > 0)
            {
                Console.WriteLine("REGIONAL BOT FAILED: " + string.Join("; ", fails.ToArray()));
                return 1;
            }
            Console.WriteLine("REGIONAL BOT PASSED");
            return 0;
        }
    }
}

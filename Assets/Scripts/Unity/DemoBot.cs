// R10c/R10b: copy of Tools/LocalPreview/SimBot.cs compiled into the Unity assembly so Boot demos can drive the live sim.
// Keep in sync with the Tools copy when bot policy changes.
using System;
using System.Collections.Generic;
using System.IO;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.SimTests
{
    public class BotResult
    {
        public string name = "";
        public long finalTick;
        public double finalNow;
        public string finalDigest = "";
        public string outcome = "playing";
        public bool defeated;
        public double securedAt = -1, hubAt = -1, hqAt = -1, depotAt = -1, powerAt = -1, firstBuildingAt = -1, firstRecoverAt = -1, firstRepelAt = -1, key4At = -1;
        public double firstRestoreAt = -1, firstStandardAt = -1, firstEscapeAt = -1, firstUnitLostAt = -1, firstBuildingLostAt = -1, regionalNetAt = -1;
        public int buildingsLost, unitsLost, unitsTrained, raidersKilled, raiderEscapes, wavesRepelled, hauls, warnLogs, logCount;
        public string zoneState = "", combineReadiness = "", unitRoster = "";
        public double control, stability, threat, controlStar, supply, demand, eff;
        public double finalMats, finalParts, finalFuel, finalAmmo, finalPers, finalFood, finalWater, finalMed;
        public int recoveredSites, keyRestored, waves, maxP;
        public string buildingList = "";
        public bool saveLoadChecked, saveLoadOk;
        public string saveLoadDetail = "";
        public string timeline = "";
        public bool hubBuilt, hubZoneSet;
        public string simLog = "";
    }

    public static class SimBots
    {
        // ------------------------------------------------------------------ Bot policy constants (R6d tuned)
        // Command step: 2.0 sim-s matches Auto-Haul's period and keeps orders responsive without state.
        const long STEP_TICKS = 40;
        const int ZID = 0;

        // Post: just north of the Camp at the core-pad centre (walkable tile centre).
        const double POST_X = 48.5, POST_Y = 45.5;
        // Safe spot for idle non-combat units (behind the post, next to the Camp).
        const double SAFE_X = 48.5, SAFE_Y = 46.5;
        // Engage raiders that come within this distance of the post (else hold & let towers fire).
        const double ENGAGE_RADIUS = 20.0;
        const double HOLD_LEASH = 2.0;

        // Build queue: type + target count (evaluated in order; first placeable with PU headroom is placed).
        static readonly string[] BuildOrder = new string[]
        {
            "hq", "depot", "power", "tower", "barracks", "water", "farm", "recovery", "tower", "workshop", "comms", "tower", "garage", "hub"
        };
        static readonly int[] BuildCounts = new int[] { 1, 1, 1, 1, 1, 1, 1, 1, 2, 1, 1, 3, 1, 1 };

        // Preferred rim slots per type (core-pad rim: north row ty=41 is closest to the post at (48.5,45.5)).
        static bool PreferredSlot(string type, out int tx, out int ty)
        {
            tx = -1; ty = -1;
            switch (type)
            {
                case "hq": tx = 47; ty = 41; return true;
                case "tower": tx = 45; ty = 41; return true;
                case "depot": tx = 51; ty = 41; return true;
                case "power": tx = 41; ty = 41; return true;
                case "barracks": tx = 55; ty = 41; return true;
                case "water": tx = 53; ty = 41; return true;
                case "farm": tx = 39; ty = 41; return true;
                case "recovery": tx = 37; ty = 41; return true;
                case "comms": tx = 35; ty = 41; return true;
                case "workshop": tx = 33; ty = 41; return true;
                case "garage": tx = 57; ty = 41; return true;
                case "hub": tx = 31; ty = 41; return true;
            }
            return false;
        }

        static readonly string[] KeyRestoreOrder = new string[] { "power_node", "civic_node", "water_node", "comms_node" };

        // Extra slots for repeatable towers (first two towers flank the HQ; third sits west of the post).
        static readonly int[] TowerSlots = new int[] { 45, 41, 49, 41, 43, 41, 51, 41, 37, 54, 45, 54 };
        static readonly int[] OtherSlots = new int[]
        {
            47, 41, 45, 41, 49, 41, 43, 41, 51, 41, 41, 41, 53, 41, 39, 41, 37, 41, 35, 41, 33, 41, 55, 41, 57, 41, 31, 41,
            47, 54, 45, 54, 49, 54, 43, 54, 51, 54, 41, 54, 53, 54, 39, 54,
            40, 45, 40, 47, 40, 43, 40, 49, 40, 51, 40, 41, 55, 45, 55, 47, 55, 43, 55, 49, 55, 51, 55, 41
        };

        // Recover plan (value / travel time). Each recovered site raises raid pressure P by 1,
        // so the bot only recovers the sites the economy needs (4 key + 5 standard).
        static readonly string[] RecoverPlan = new string[] { "fuel_depot", "vehicle_depot", "hospital", "machine", "water_node", "civic_node", "power_node", "relay", "comms_node" };

        // ------------------------------------------------------------------ Small helpers
        static double Total8(double[] a)
        {
            double s = 0; for (int i = 0; i < a.Length; i++) s += a[i]; return s;
        }

        static double SiteTotal(SiteState s) { double t = 0; for (int i = 0; i < 8; i++) t += s.Cache[i]; return t; }

        static bool Alive(ZoneState z, string type)
        {
            for (int i = 0; i < z.Buildings.Count; i++) { BuildingState b = z.Buildings[i]; if (b.Type == type && b.Built && !b.Destroyed) return true; }
            return false;
        }

        static BuildingState FirstBuilt(ZoneState z, string type)
        {
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == type && b.Built && !b.Destroyed) return b;
            }
            return null;
        }

        static BuildingState FirstIdleTrainer(ZoneState z, string type)
        {
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == type && b.Built && !b.Destroyed && !(b.TrainLeft > 0 && b.TrainKind != null && b.TrainKind.Length > 0)) return b;
            }
            return null;
        }

        static int CountPlaced(ZoneState z, string type)
        {
            int n = 0;
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Type == type && !z.Buildings[i].Destroyed) n++;
            return n;
        }

        static int CountAliveB(ZoneState z, string type)
        {
            int n = 0;
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Type == type && z.Buildings[i].Built && !z.Buildings[i].Destroyed) n++;
            return n;
        }

        static int CountUnitKind(ZoneState z, string kind)
        {
            int n = 0;
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0 && z.Units[i].Kind == kind) n++;
            return n;
        }

        static int CountAliveRaiders(ZoneState z)
        {
            int n = 0;
            for (int i = 0; i < z.Raiders.Count; i++) if (z.Raiders[i].Hp > 0) n++;
            return n;
        }

        static bool IsCombat(string kind) { return kind == "sec" || kind == "apc" || kind == "ifv" || kind == "hel"; }

        static UnitState FirstIdleKind(ZoneState z, string kind)
        {
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp > 0 && u.Task == "idle" && u.Kind == kind) return u;
            }
            return null;
        }

        static UnitState FirstIdleCombat(ZoneState z)
        {
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp > 0 && u.Task == "idle" && IsCombat(u.Kind)) return u;
            }
            return null;
        }

        static bool SiteBusy(ZoneState z, int siteId)
        {
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0) continue;
                if ((u.Task == "recover" || u.Task == "restore") && u.TargetId == siteId) return true;
            }
            return false;
        }

        static SiteState FindKey(ZoneState z, string kind)
        {
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Key && z.Sites[i].Kind == kind) return z.Sites[i];
            return null;
        }

        static SiteState FindFreshStandard(ZoneState z, string kind)
        {
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (!s.Key && s.Kind == kind && s.State == "Fresh") return s;
            }
            return null;
        }

        static SiteState NearestCacheTo(ZoneState z, double x, double y)
        {
            SiteState best = null; double bestD = double.MaxValue;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                double tot = SiteTotal(s);
                if (tot <= 1e-9) continue;
                double dx = s.Tx + 1.0 - x, dy = s.Ty + 1.0 - y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && best != null && s.Id < best.Id)) { bestD = d; best = s; }
            }
            return best;
        }

        static int UnstaffedBuildings(ZoneState z)
        {
            int n = 0;
            for (int bi = 0; bi < z.Buildings.Count; bi++)
            {
                BuildingState b = z.Buildings[bi];
                if (b.Built || b.Destroyed) continue;
                bool has = false;
                for (int ui = 0; ui < z.Units.Count; ui++)
                {
                    UnitState u = z.Units[ui];
                    if (u.Hp > 0 && u.Task == "build" && u.TargetId == b.Id) { has = true; break; }
                }
                if (!has) n++;
            }
            return n;
        }

        static double Dist(double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1, dy = y2 - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // ------------------------------------------------------------------ Modal handling
        /// <summary>Resolve blocking event modals. choice: 0 = Accept/Trade/Share/Fund/Supply/Collect, 1 = Decline/Ignore.</summary>
        public static bool ResolveModals(RecoverySim sim, int choice)
        {
            bool any = false;
            for (int guard = 0; guard < 16; guard++)
            {
                if (!sim.HasBlockingModal()) break;
                bool acted = false;
                CampaignState st = sim.State;
                for (int i = st.Modals.Count - 1; i >= 0; i--)
                {
                    ModalState m = st.Modals[i];
                    if (m.Kind == "event")
                    {
                        if (sim.ResolveEvent(m.ZoneId, choice)) { acted = true; any = true; }
                    }
                }
                if (!acted) break;
            }
            return any;
        }

        // ------------------------------------------------------------------ Placement
        static bool TrySlots(RecoverySim sim, string type, int[] slots, out int bx, out int by)
        {
            for (int i = 0; i + 1 < slots.Length; i += 2)
            {
                string reason;
                if (sim.CanPlace(ZID, type, slots[i], slots[i + 1], out reason)) { bx = slots[i]; by = slots[i + 1]; return true; }
            }
            bx = -1; by = -1;
            return false;
        }

        static bool FindBuildTile(RecoverySim sim, string type, out int bx, out int by)
        {
            int px, py;
            if (type == "tower")
            {
                // first tower at the preferred west slot; further towers use the tower slot ring (skipping occupied)
                if (TrySlots(sim, type, TowerSlots, out bx, out by)) return true;
            }
            else if (PreferredSlot(type, out px, out py))
            {
                string reason;
                if (sim.CanPlace(ZID, type, px, py, out reason)) { bx = px; by = py; return true; }
                if (TrySlots(sim, type, OtherSlots, out bx, out by)) return true;
            }
            else if (TrySlots(sim, type, OtherSlots, out bx, out by)) return true;
            bx = -1; by = -1;
            for (int ring = 0; ring <= 30; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int tx = 48 + dx - 1, ty = 44 + dy;
                        string reason;
                        if (sim.CanPlace(ZID, type, tx, ty, out reason)) { bx = tx; by = ty; return true; }
                    }
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ Bot policy (GDD 15.3, R6d tuned)
        /// <summary>One deterministic policy evaluation. Reads sim state only (no hidden bot state) so a reloaded sim continues identically.</summary>
        public static void MvpStep(RecoverySim sim) { MvpStep(sim, false); }

        /// <summary>regionalEconomy: used by RegionalBot — suspends post-Secured home training so personnel go to TF packages.</summary>
        public static void MvpStep(RecoverySim sim, bool regionalEconomy)
        {
            ZoneState z = sim.GetZone(ZID);
            if (z == null || z.Mode != "Direct") return;

            // ---- P0: Auto-Haul OFF for the bot run. Idle defenders must never be dragged to caches;
            // dedicated TRK / recovering ENG carry the logistics (Auto-Haul itself is covered by SimTests).
            if (z.AutoHaul) sim.ToggleAutoHaul(ZID);

            bool secured = z.State == "Secured";
            bool securedOnce = secured || z.SecureLatch == "Secured" || sim.HasTech("regional_net") || CountPlaced(z, "hub") > 0;
            int kNow = KeyRestoredCount(z);
            int secAlive = CountUnitKind(z, "sec");
            int engAlive = CountUnitKind(z, "eng");
            int raidersAlive = CountAliveRaiders(z);

            // ---- P5 research
            TechState ts = sim.State.Techs;
            bool researching = ts.Active != null && ts.Active.Length > 0;
            if (!researching)
            {
                if (securedOnce && !sim.HasTech("regional_net"))
                {
                    if (sim.ResearchDisabledReason("regional_net", ZID) == "") sim.Research("regional_net", ZID);
                }
                else if (!securedOnce && false)
                {
                    // T1 field_engineering deliberately skipped in the MVP bot: its parts/mats cost starves the
                    // regional_net (20 parts / 20 mats) + Hub (12 parts / 24 mats) budget needed right after Secured.
                    if (!sim.HasTech("field_engineering") && z.Stock[T.MATS] >= 56.0 && z.Stock[T.PARTS] >= 30.0 && CountAliveB(z, "workshop") >= 1)
                    {
                        if (sim.ResearchDisabledReason("field_engineering", ZID) == "") sim.Research("field_engineering", ZID);
                    }
                }
            }

            // ---- P3 build queue
            for (int pass = 0; pass < 2; pass++)
            {
                string type; int tx, ty;
                if (!TryNextBuild(sim, z, out type, out tx, out ty)) break;
                if (sim.PlaceBuilding(ZID, type, tx, ty) < 0) break;
            }

            // ---- Defense (P6): combat units
            if (raidersAlive > 0)
            {
                RaiderState target = PickRaidTarget(z);
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u.Hp <= 0 || !IsCombat(u.Kind)) continue;
                    // regionalEconomy: units re-materialised by TakeDirect have no veterancy — wounded combat units
                    // fall back to the post (inside medic range) to heal instead of trading blows in the open
                    if (regionalEconomy && u.Hp < 0.5 * u.HpMax)
                    {
                        if (u.Task != "move" && Dist(u.X, u.Y, POST_X, POST_Y) > 1.8)
                            sim.IssueMove(new int[] { u.Id }, POST_X, POST_Y);
                        continue;
                    }
                    if (target != null)
                    {
                        // focus fire: every combat unit takes the same priority raider
                        if (u.Task != "attack" || u.TargetId != target.Id)
                            sim.IssueAttack(new int[] { u.Id }, target.Id);
                    }
                    else if (u.Task == "attack" || u.Task == "haul" || u.Task == "deliver" || u.Task == "move")
                    {
                        if (Dist(u.X, u.Y, POST_X, POST_Y) > HOLD_LEASH)
                            sim.IssueMove(new int[] { u.Id }, POST_X, POST_Y);
                        else
                            sim.IssueStop(new int[] { u.Id });
                    }
                }
            }
            else
            {
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u.Hp <= 0 || !IsCombat(u.Kind)) continue;
                    if (u.Task == "haul" || u.Task == "deliver")
                    {
                        sim.IssueMove(new int[] { u.Id }, POST_X, POST_Y);
                    }
                    else if (u.Task == "idle")
                    {
                        if (Dist(u.X, u.Y, POST_X, POST_Y) > 6.0) sim.IssueMove(new int[] { u.Id }, POST_X, POST_Y);
                    }
                }
            }
            // Non-combat units (ENG/TRK): while any raider is alive, pull back to the rally point behind the post
            // whenever they are working far from the post or a raider gets close.
            if (raidersAlive > 0)
            {
                const double RALLY_X = 48.5, RALLY_Y = 47.5;
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u.Hp <= 0 || IsCombat(u.Kind) || u.Kind == "med") continue;
                    bool nearRaider = false;
                    for (int ri = 0; ri < z.Raiders.Count; ri++)
                    {
                        RaiderState ra = z.Raiders[ri];
                        if (ra.Hp > 0 && Dist(ra.X, ra.Y, u.X, u.Y) <= 18.0) { nearRaider = true; break; }
                    }
                    if (!nearRaider) continue;
                    if (Dist(u.X, u.Y, RALLY_X, RALLY_Y) <= 2.5) continue;
                    if (u.Task == "move" && Dist(u.X, u.Y, RALLY_X, RALLY_Y) <= 7.0) continue;
                    sim.IssueMove(new int[] { u.Id }, RALLY_X, RALLY_Y);
                }
            }
            // MED: stay near the post (heals defenders within 3.0)
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Kind != "med") continue;
                double d = Dist(u.X, u.Y, POST_X, POST_Y);
                if (d > 4.0 && (u.Task == "idle" || u.Task == "haul" || u.Task == "deliver" || u.Task == "move"))
                    sim.IssueMove(new int[] { u.Id }, POST_X, POST_Y + 1.0);
            }

            // ---- P4 training (suspended during the post-Secured Hub rush: mats/parts go to Hub first;
            // and in regionalEconomy mode after Secured so volunteers fund the TF packages)
            bool hubRushTrain = securedOnce && CountPlaced(z, "hub") == 0;
            if (!hubRushTrain && !(regionalEconomy && securedOnce))
            for (int bIdx = 0; bIdx < 2; bIdx++)
            {
                string bType = bIdx == 0 ? "barracks" : "garage";
                BuildingState tb = FirstIdleTrainer(z, bType);
                if (tb == null) continue;
                string want = PickTraining(sim, z, bType, securedOnce);
                if (want.Length > 0 && sim.TrainDisabledReason(ZID, want) == "") sim.TrainUnit(ZID, want);
            }

            // ---- Economy: engineers (build > restore > recover > salvage > craft)
            int keepForBuilds = UnstaffedBuildings(z);
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Kind != "eng" || u.Task != "idle") continue;
                if (keepForBuilds > 0) { keepForBuilds--; continue; }

                // P1 restore key nodes (need material + parts buffer so building does not starve)
                if (TryRestoreNext(sim, z, u)) continue;

                // P2 recover sites
                if (TryRecoverNext(sim, z, u, securedOnce)) continue;

                // salvage caches with the idle engineer if TRK not around
                SiteState cache = NearestCacheTo(z, u.X, u.Y);
                if (cache != null && HasIdleTruck(z) == null) { sim.IssueHaul(new int[] { u.Id }, cache.Id); continue; }

                // P2c recipes at the workshop
                if (Alive(z, "workshop")) PickRecipe(sim, z, u, securedOnce);
            }

            // ---- TRK hauling (P2b)
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Kind != "trk") continue;
                if (u.Task == "idle")
                {
                    SiteState cache = NearestCacheTo(z, u.X, u.Y);
                    if (cache != null) sim.IssueHaul(new int[] { u.Id }, cache.Id);
                    else if (Total8(u.Cargo) > 1e-9)
                    {
                        BuildingState del = FirstBuilt(z, "depot");
                        if (del == null) del = FirstBuilt(z, "hq");
                        if (del == null) del = FirstBuilt(z, "camp");
                        if (del != null) sim.IssueDeliver(new int[] { u.Id }, del.Id);
                    }
                }
                else if (u.Task == "haul" || u.Task == "deliver")
                {
                    // keep dedicated trucks hauling even while raiders are in the zone
                }
            }
        }

        static int KeyRestoredCount(ZoneState z)
        {
            int k = 0;
            for (int i = 0; i < 4; i++) if (z.KeyRestored[i]) k++;
            return k;
        }

        static UnitState HasIdleTruck(ZoneState z)
        {
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp > 0 && u.Kind == "trk" && u.Task == "idle") return u;
            }
            return null;
        }

        static RaiderState PickRaidTarget(ZoneState z)
        {
            RaiderState best = null; double bestScore = double.MaxValue;
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r.Hp <= 0) continue;
                bool carrier = Total8(r.Cargo) > 1e-9;
                double dPost = Dist(r.X, r.Y, POST_X, POST_Y);
                double score;
                if (carrier) score = -1000.0 + dPost;              // loot carriers first, wherever they run
                else
                {
                    if (dPost > ENGAGE_RADIUS) continue;             // far raider: hold post & let it approach/towers fire
                    score = dPost;
                    if (r.Kind == "sapper") score -= 15.0;
                    else if (r.Kind == "technical") score -= 10.0;
                    else if (r.Kind == "column") score -= 5.0;
                }
                if (score < bestScore - 1e-12 || (Math.Abs(score - bestScore) <= 1e-12 && best != null && r.Id < best.Id)) { bestScore = score; best = r; }
            }
            return best;
        }

        // ------------------------------------------------------------------ Research/build/training/recipes
        /// <summary>H3 AI XO helper: exposes the bot's next queued build (type + validated slot) without side effects.</summary>
        public static bool NextBuildSlot(RecoverySim sim, ZoneState z, out string outType, out int outTx, out int outTy)
        {
            return TryNextBuild(sim, z, out outType, out outTx, out outTy);
        }

        static bool TryNextBuild(RecoverySim sim, ZoneState z, out string outType, out int outTx, out int outTy)
        {
            outType = ""; outTx = -1; outTy = -1;
            double supply = sim.PowerSupply(ZID), demand = sim.PowerDemand(ZID);
            bool hubRush = (z.SecureLatch == "Secured" || sim.HasTech("regional_net")) && CountPlaced(z, "hub") == 0;
            for (int i = 0; i < BuildOrder.Length; i++)
            {
                string type = BuildOrder[i];
                if (hubRush && type != "hub") continue;
                if (CountPlaced(z, type) >= BuildCounts[i]) continue;
                if (type == "hub" && z.State != "Secured" && !sim.HasTech("regional_net")) continue;
                string dr = sim.BuildDisabledReason(ZID, type);
                if (dr.Length > 0) continue;
                BuildingDef def = T.Building(type);
                if (def == null) continue;
                // First foundation: the HQ is placed before any power supply exists (Power Plant requires a built HQ).
                bool firstHq = type == "hq" && CountPlaced(z, "hq") == 0;
                if (!firstHq && type != "power" && demand + def.PowerDraw > supply + 1e-9)
                {
                    // PU headroom fails: try Power Plant first if it is not placed yet
                    if (CountPlaced(z, "power") == 0 && sim.BuildDisabledReason(ZID, "power") == "")
                    {
                        int px, py;
                        if (FindBuildTile(sim, "power", out px, out py)) { outType = "power"; outTx = px; outTy = py; return true; }
                    }
                    continue;
                }
                // optional garage: only when the economy can afford it and the core set is done
                if (type == "garage")
                {
                    bool coreDone = CountAliveB(z, "hq") >= 1 && CountAliveB(z, "depot") >= 1 && CountAliveB(z, "power") >= 1 && CountAliveB(z, "water") >= 1
                        && CountAliveB(z, "farm") >= 1 && CountAliveB(z, "recovery") >= 1 && CountAliveB(z, "comms") >= 1 && CountAliveB(z, "workshop") >= 1 && CountAliveB(z, "tower") >= 2;
                    if (!coreDone) continue;
                }
                // third tower only once the army is staffed and ammo is not tight
                if (type == "tower" && CountPlaced(z, "tower") >= 2)
                {
                    if (z.Stock[T.AMMO] < 24.0 || CountUnitKind(z, "sec") < 3) continue;
                }
                if (type == "hub" && (z.State != "Secured")) continue;
                int tx, ty;
                if (!FindBuildTile(sim, type, out tx, out ty)) continue;
                outType = type; outTx = tx; outTy = ty;
                return true;
            }
            return false;
        }

        static string PickTraining(RecoverySim sim, ZoneState z, string bType, bool securedOnce)
        {
            if (bType == "barracks")
            {
                int eng = CountUnitKind(z, "eng"), sec = CountUnitKind(z, "sec"), med = CountUnitKind(z, "med");
                if (eng < 2) return "eng";
                if (sec < 2) return "sec";
                if (med < 1) return "med";
                if (sec < 3) return "sec";
                if (eng < 3) return "eng";
                if (sec < 4) return "sec";
                return "";
            }
            if (bType == "garage")
            {
                int apc = CountUnitKind(z, "apc");
                if (apc < 1) return "apc";
                if (apc < 2 && z.Stock[T.MATS] >= 40.0 && z.Stock[T.PARTS] >= 12.0) return "apc";
                return "";
            }
            return "";
        }

        static bool TryRestoreNext(RecoverySim sim, ZoneState z, UnitState eng)
        {
            for (int oi = 0; oi < KeyRestoreOrder.Length; oi++)
            {
                SiteState ks = FindKey(z, KeyRestoreOrder[oi]);
                if (ks == null || ks.State != "Recovered" || SiteBusy(z, ks.Id)) continue;
                Balance.Sites.KeySiteDef kd = T.KeyPoi(ks.Kind);
                if (kd == null) continue;
                // keep a small buffer over the restore cost so the build queue still has breathing room
                if (z.Stock[T.MATS] + 1e-9 < kd.RestoreCost[T.MATS] + 6.0) return false;
                if (z.Stock[T.PARTS] + 1e-9 < kd.RestoreCost[T.PARTS]) return false;
                if (sim.IssueRestore(new int[] { eng.Id }, ks.Id)) return true;
            }
            return false;
        }

        static readonly string[] KeyRecoverOrder = new string[] { "water_node", "power_node", "civic_node", "comms_node" };
        static readonly string[] StandardPriority = new string[] { "fuel_depot", "machine", "hardware", "warehouse", "vehicle_depot", "data", "hospital", "pharmacy", "grain", "watertower", "solar", "relay", "police", "apartments" };

        static bool TryRecoverNext(RecoverySim sim, ZoneState z, UnitState eng, bool securedOnce)
        {
            // Key sites first while any is fresh (recover -> restore chain), in tuned order
            for (int oi = 0; oi < KeyRecoverOrder.Length; oi++)
            {
                SiteState ks = FindKey(z, KeyRecoverOrder[oi]);
                if (ks == null || ks.State != "Fresh" || SiteBusy(z, ks.Id)) continue;
                if (sim.IssueRecover(new int[] { eng.Id }, ks.Id)) return true;
            }
            // Standard sites in value/travel order
            for (int pi = 0; pi < StandardPriority.Length; pi++)
            {
                SiteState s = FindFreshStandard(z, StandardPriority[pi]);
                if (s == null || SiteBusy(z, s.Id)) continue;
                if (sim.IssueRecover(new int[] { eng.Id }, s.Id)) return true;
            }
            return false;
        }

        static void PickRecipe(RecoverySim sim, ZoneState z, UnitState eng, bool securedOnce)
        {
            double mats = z.Stock[T.MATS], fuel = z.Stock[T.FUEL], parts = z.Stock[T.PARTS], ammo = z.Stock[T.AMMO];
            double water = z.Stock[T.WATER], med = z.Stock[T.MED];
            string key = "";
            // keep enough mats/fuel for the next queued buildings; recipes run on surplus
            double matFloor = 14.0, fuelFloor = 4.0;
            if (!securedOnce)
            {
                if (parts < 14.0 && mats >= matFloor + 3.0 && fuel >= fuelFloor + 1.0) key = "parts_fab";
                else if (ammo < 26.0 && mats >= matFloor + 4.0 && fuel >= fuelFloor + 1.0) key = "ammo_press";
                else if (med < 4.0 && water >= 12.0 && parts >= 2.0) key = "med_synth";
            }
            else
            {
                // post-Secured: keep a small med reserve so the medic can heal wounded defenders, then craft parts
                // toward regional_net (20 parts) first and the Hub (12 parts) after.
                if (med < 2.0 && water >= 30.0 && parts >= 4.0) key = "med_synth";
                else if (!sim.HasTech("regional_net"))
                {
                    if (parts < 21.5 && mats >= 26.0 && fuel >= 4.0) key = "parts_fab";
                }
                else
                {
                    if (parts < 12.5 && mats >= 27.0 && fuel >= 4.0) key = "parts_fab";
                }
            }
            if (key.Length == 0) return;
            if (sim.IssueRecipe(eng.Id, key)) return;
        }

        // ------------------------------------------------------------------ Run loops
        static void TrackTick(RecoverySim sim, BotResult r)
        {
            ZoneState z = sim.GetZone(ZID);
            if (z == null) return;
            if (r.firstBuildingAt < 0 && FirstBuilt(z, "hq") != null) r.firstBuildingAt = sim.Now;
            if (r.hqAt < 0 && FirstBuilt(z, "hq") != null) r.hqAt = sim.Now;
            if (r.depotAt < 0 && FirstBuilt(z, "depot") != null) r.depotAt = sim.Now;
            if (r.powerAt < 0 && FirstBuilt(z, "power") != null) r.powerAt = sim.Now;
            if (r.firstRecoverAt < 0) { for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].State != "Fresh") { r.firstRecoverAt = sim.Now; break; } }
            if (r.firstRestoreAt < 0) { for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Key && z.Sites[i].State == "Restored") { r.firstRestoreAt = sim.Now; break; } }
            if (r.firstStandardAt < 0) { for (int i = 0; i < z.Sites.Count; i++) if (!z.Sites[i].Key && z.Sites[i].State != "Fresh") { r.firstStandardAt = sim.Now; break; } }
            if (r.firstRepelAt < 0 && sim.State.Meta.Stats.WavesRepelled > 0) r.firstRepelAt = sim.Now;
            if (r.firstEscapeAt < 0 && sim.State.Meta.Stats.RaiderEscapes > 0) r.firstEscapeAt = sim.Now;
            if (r.firstUnitLostAt < 0 && sim.State.Meta.Stats.UnitsLost > 0) r.firstUnitLostAt = sim.Now;
            if (r.firstBuildingLostAt < 0 && sim.State.Meta.Stats.BuildingsLost > 0) r.firstBuildingLostAt = sim.Now;
            if (r.regionalNetAt < 0 && sim.HasTech("regional_net")) r.regionalNetAt = sim.Now;
            if (r.key4At < 0) { int k = 0; for (int i = 0; i < 4; i++) if (z.KeyRestored[i]) k++; if (k >= 4) r.key4At = sim.Now; }
            if (r.securedAt < 0 && z.State == "Secured") r.securedAt = sim.Now;
            if (r.hubAt < 0 && FirstBuilt(z, "hub") != null) r.hubAt = sim.Now;
        }

        static bool StopReached(RecoverySim sim, BotResult r, bool stopAtHub)
        {
            if (sim.State.Meta.Outcome != "playing") return true;
            if (stopAtHub && r.hubAt >= 0) return true;
            return false;
        }

        static void DumpDebug(RecoverySim sim, ZoneState z, int wave)
        {
            double P = DbgP(z);
            System.Text.StringBuilder ub = new System.Text.StringBuilder();
            for (int ui = 0; ui < z.Units.Count; ui++)
            {
                UnitState u = z.Units[ui];
                ub.Append(u.Kind).Append("#").Append(u.Id).Append("[").Append(u.Task).Append(" ").Append(u.X.ToString("0.0")).Append(",").Append(u.Y.ToString("0.0")).Append(" hp").Append(u.Hp.ToString("0")).Append("] ");
            }
            System.Text.StringBuilder bb = new System.Text.StringBuilder();
            for (int bi = 0; bi < z.Buildings.Count; bi++)
            {
                BuildingState b = z.Buildings[bi];
                if (b.Type == "camp") continue;
                bb.Append(b.Type).Append(b.Built ? "+" : "-").Append("(").Append(b.Tx).Append(",").Append(b.Ty).Append(b.Built ? "" : " " + b.BuildLeft.ToString("0") + "s").Append(") ");
            }
            string rec = "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int ri = 0; ri < z.Raiders.Count; ri++)
            {
                RaiderState ra = z.Raiders[ri];
                if (ra.Hp <= 0) continue;
                sb.Append(ra.Kind[0]).Append(ra.Wave).Append("@").Append(ra.X.ToString("0")).Append(",").Append(ra.Y.ToString("0")).Append(" hp").Append(ra.Hp.ToString("0")).Append(" ").Append(ra.Goal).Append(Total8(ra.Cargo) > 0.01 ? "*" : "").Append(" ");
            }
            rec = sb.ToString();
            int fresh = 0, donestd = 0;
            for (int si = 0; si < z.Sites.Count; si++) { SiteState st = z.Sites[si]; if (st.State == "Fresh") fresh++; else if (!st.Key) donestd++; }
            string stash = "";
            System.Text.StringBuilder cb = new System.Text.StringBuilder();
            for (int si = 0; si < z.Sites.Count; si++)
            {
                SiteState st = z.Sites[si];
                if (SiteTotal(st) > 0.01) { cb.Append((st.Key ? "K" : "S")).Append(st.Id).Append(":").Append(SiteTotal(st).ToString("0")).Append("@").Append(st.Tx).Append(",").Append(st.Ty).Append(" "); }
            }
            stash = cb.ToString();
            Console.WriteLine("[dbg " + sim.Now.ToString("0") + "s] ctl=" + z.Control.ToString("0.0") + " (star " + sim.ControlStar(ZID).ToString("0.0") + ") stab=" + z.Stability.ToString("0.0") + " thr=" + z.Threat.ToString("0.0") + " P=" + P.ToString("0") + " fresh=" + fresh + " stdRec=" + donestd + " K=" + KeyRestoredCount(z)
                + " | F" + z.Stock[0].ToString("0") + " W" + z.Stock[1].ToString("0") + " M" + z.Stock[2].ToString("0") + " mats" + z.Stock[3].ToString("0") + " fuel" + z.Stock[4].ToString("0") + " ammo" + z.Stock[5].ToString("0") + " parts" + z.Stock[6].ToString("0") + " pers" + z.Stock[7].ToString("0")
                + " | res=" + (sim.State.Techs.Active != null && sim.State.Techs.Active.Length > 0 ? sim.State.Techs.Active + ":" + sim.State.Techs.Left.ToString("0") : "-") + " | waves=" + z.Raid.WaveCount + " raiders=[" + rec + "] caches=[" + stash + "] | bld: " + bb.ToString() + "| units: " + ub.ToString());
        }

        static double DbgP(ZoneState z)
        {
            int b = 0;
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Built && !z.Buildings[i].Destroyed) b++;
            int s = 0;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].State != "Fresh") s++;
            return b + s + Math.Floor(z.Control / 25.0);
        }

        public static BotResult RunMvp(int seed, bool stopAtHub, bool saveLoadAtSecured)
        {
            BotResult r = new BotResult();
            r.name = "mvp";
            RecoverySim sim = RecoverySim.NewGame(seed);
            long maxTick = 2400L * 20L;
            bool saved = false;
            string saveDir = Path.Combine(Path.GetTempPath(), "rt_simbot_save_" + System.Diagnostics.Process.GetCurrentProcess().Id);
            long savedTick = -1; string savedDigest = "";
            long checkTick = -1;
            int dbgNext = 0;
            while (sim.TickCount < maxTick)
            {
                if (sim.HasBlockingModal()) ResolveModals(sim, 0);
                if (sim.HasBlockingModal()) break;
                if (sim.TickCount % STEP_TICKS == 0L) MvpStep(sim);
                sim.Tick();
                TrackTick(sim, r);
                if (dumpLog && !saveLoadAtSecured && sim.TickCount % 600L == 0L)
                {
                    ZoneState zz = sim.GetZone(ZID);
                    int wave = zz.Raid.WaveCount;
                    if (dbgNext == 0 || sim.Now >= dbgNext)
                    {
                        DumpDebug(sim, zz, wave);
                        dbgNext = (int)(sim.Now + 30.0);
                    }
                }
                if (saveLoadAtSecured && !saved && r.securedAt >= 0)
                {
                    try { Directory.CreateDirectory(saveDir); } catch { }
                    saved = sim.Save(saveDir, "manual");
                    savedTick = sim.TickCount; savedDigest = sim.Digest();
                    checkTick = savedTick + 300;
                }
                if (StopReached(sim, r, stopAtHub)) break;
                if (saved && sim.TickCount >= checkTick) break;
            }
            r.finalTick = sim.TickCount; r.finalNow = sim.Now; r.finalDigest = sim.Digest();
            ZoneState z = sim.GetZone(ZID);
            r.outcome = sim.State.Meta.Outcome; r.defeated = r.outcome != "playing" && r.outcome != "victory";
            r.zoneState = z.State; r.control = z.Control; r.stability = z.Stability; r.threat = z.Threat; r.controlStar = sim.ControlStar(ZID);
            r.supply = sim.PowerSupply(ZID); r.demand = sim.PowerDemand(ZID); r.eff = sim.PowerEff(ZID);
            r.finalFood = z.Stock[0]; r.finalWater = z.Stock[1]; r.finalMed = z.Stock[2]; r.finalMats = z.Stock[3]; r.finalFuel = z.Stock[4]; r.finalAmmo = z.Stock[5]; r.finalParts = z.Stock[6]; r.finalPers = z.Stock[7];
            r.buildingsLost = sim.State.Meta.Stats.BuildingsLost; r.unitsLost = sim.State.Meta.Stats.UnitsLost; r.unitsTrained = sim.State.Meta.Stats.UnitsTrained;
            r.raidersKilled = sim.State.Meta.Stats.RaidersKilled; r.raiderEscapes = sim.State.Meta.Stats.RaiderEscapes; r.wavesRepelled = sim.State.Meta.Stats.WavesRepelled;
            r.hauls = sim.State.Meta.Stats.Hauls;
            r.hubBuilt = FirstBuilt(z, "hub") != null; r.hubZoneSet = sim.State.Regions[0].HubZone == 0;
            r.combineReadiness = sim.GetHudSnapshot().Combine.RegionReadiness;
            r.keyRestored = KeyRestoredCount(z);
            int recSites = 0; for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].State != "Fresh") recSites++;
            r.recoveredSites = recSites;
            r.waves = z.Raid.WaveCount; r.maxP = (int)DbgP(z);
            System.Text.StringBuilder bl = new System.Text.StringBuilder();
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Destroyed) continue;
                if (bl.Length > 0) bl.Append(",");
                bl.Append(b.Type).Append(b.Built ? "" : "(building)");
            }
            r.buildingList = bl.ToString();
            System.Text.StringBuilder roster = new System.Text.StringBuilder();
            for (int i = 0; i < z.Units.Count; i++) { if (roster.Length > 0) roster.Append(", "); roster.Append(z.Units[i].Name); }
            r.unitRoster = roster.ToString();
            int warns = 0; for (int i = 0; i < sim.State.Log.Count; i++) if (sim.State.Log[i].Kind == "warn") warns++;
            r.warnLogs = warns; r.logCount = sim.State.Log.Count;
            System.Text.StringBuilder lb = new System.Text.StringBuilder();
            for (int i = 0; i < sim.State.Log.Count; i++) { LogEntry le = sim.State.Log[i]; lb.Append("  [log ").Append(F(le.Tick * Balance.DT)).Append("s ").Append(le.Kind).Append(" z").Append(le.ZoneId).Append("] ").Append(le.Text).Append("\n"); }
            r.simLog = lb.ToString();

            if (saveLoadAtSecured)
            {
                r.saveLoadChecked = true;
                if (!saved || savedTick < 0) { r.saveLoadOk = false; r.saveLoadDetail = "no save captured at Secured (Secured never reached)"; }
                else
                {
                    string err;
                    RecoverySim loaded = RecoverySim.Load(saveDir, "manual", out err);
                    if (loaded == null)
                    {
                        r.saveLoadOk = false; r.saveLoadDetail = "load failed: " + err;
                    }
                    else
                    {
                        bool loadDigestOk = loaded.Digest() == savedDigest;
                        // continue loaded sim with identical loop rule until checkTick (Secured + 300 ticks)
                        while (loaded.TickCount < checkTick)
                        {
                            if (loaded.HasBlockingModal()) ResolveModals(loaded, 0);
                            if (loaded.HasBlockingModal()) break;
                            if (loaded.TickCount % STEP_TICKS == 0L) MvpStep(loaded);
                            loaded.Tick();
                        }
                        string dLoad = loaded.Digest();
                        r.saveLoadOk = loadDigestOk && dLoad == r.finalDigest && loaded.TickCount == r.finalTick;
                        r.saveLoadDetail = "savedTick=" + savedTick + " savedDigest=" + savedDigest + " loadDigestSame=" + loadDigestOk + " interruptedFinal=" + r.finalDigest + " loadedFinal=" + dLoad + " ticks=" + r.finalTick + "/" + loaded.TickCount;
                    }
                }
                try { if (Directory.Exists(saveDir)) Directory.Delete(saveDir, true); } catch { }
            }
            return r;
        }

        public static BotResult RunIdle(int seed, int maxDay)
        {
            BotResult r = new BotResult();
            r.name = "idle";
            RecoverySim sim = RecoverySim.NewGame(seed);
            long maxTick = (long)maxDay * Balance.TICKS_PER_DAY;
            while (sim.TickCount < maxTick)
            {
                if (sim.HasBlockingModal())
                {
                    bool acted = ResolveModals(sim, 1);
                    if (!acted) { r.timeline += "blocked-modal@" + sim.Now + " "; break; }
                }
                sim.Tick();
                if (sim.State.Meta.Outcome != "playing") break;
            }
            ZoneState zone = sim.GetZone(ZID);
            r.finalTick = sim.TickCount; r.finalNow = sim.Now; r.finalDigest = sim.Digest();
            r.outcome = sim.State.Meta.Outcome; r.defeated = r.outcome == "defeat_local" || r.outcome == "defeat_global";
            r.zoneState = zone.State; r.control = zone.Control; r.stability = zone.Stability; r.threat = zone.Threat; r.controlStar = sim.ControlStar(ZID);
            r.raidersKilled = sim.State.Meta.Stats.RaidersKilled; r.raiderEscapes = sim.State.Meta.Stats.RaiderEscapes; r.wavesRepelled = sim.State.Meta.Stats.WavesRepelled;
            r.buildingsLost = sim.State.Meta.Stats.BuildingsLost; r.unitsLost = sim.State.Meta.Stats.UnitsLost;
            r.timeline = "collapseDays=" + sim.State.Meta.LocalCollapseDays;
            if (dumpLog)
            {
                for (int li = 0; li < sim.State.Log.Count; li++)
                {
                    LogEntry le = sim.State.Log[li];
                    Console.WriteLine("  [ilog " + F(le.Tick * Balance.DT) + "s " + le.Kind + "] " + le.Text);
                }
            }
            return r;
        }

        public static string DayClock(double t)
        {
            int mins = (int)Math.Floor(t * Balance.GAME_MIN_PER_SEC) + Balance.START_TIME_MIN;
            int day = 1 + mins / Balance.DAY_MIN;
            int tm = mins % Balance.DAY_MIN;
            return "Day " + day + " " + (tm / 60).ToString("00") + ":" + (tm % 60).ToString("00");
        }

        // ------------------------------------------------------------------ Bot entry points (markers: MVP BOT PASSED / IDLE BOT PASSED / SIM BOT PASSED)
        public static bool dumpLog = false;

        public static int RunMvpBot(int seed)
        {
            Console.WriteLine("[SimBot] === MVP bot, seed " + seed + " ===");
            BotResult a = RunMvp(seed, true, false);
            BotResult sl = RunMvp(seed, false, true); // save/load at Secured + 300 ticks (stops at 915 s)
            a.saveLoadChecked = sl.saveLoadChecked; a.saveLoadOk = sl.saveLoadOk; a.saveLoadDetail = sl.saveLoadDetail;
            Console.WriteLine("[SimBot] timeline: hq=" + F(a.hqAt) + "s depot=" + F(a.depotAt) + "s power=" + F(a.powerAt) + "s firstRecover=" + F(a.firstRecoverAt) + "s firstRestore=" + F(a.firstRestoreAt) + "s firstRepel=" + F(a.firstRepelAt) + "s key4Restored=" + F(a.key4At) + "s regionalNet=" + F(a.regionalNetAt) + "s Secured=" + F(a.securedAt) + "s Hub=" + F(a.hubAt) + "s end=" + F(a.finalNow) + "s (" + DayClock(a.finalNow) + ")");
            Console.WriteLine("[SimBot] losses timing: firstEscape=" + F(a.firstEscapeAt) + "s firstUnitLost=" + F(a.firstUnitLostAt) + "s firstBuildingLost=" + F(a.firstBuildingLostAt) + "s");
            Console.WriteLine("[SimBot] final: digest=" + a.finalDigest + " tick=" + a.finalTick + " outcome=" + a.outcome + " zoneState=" + a.zoneState + " hubBuilt=" + a.hubBuilt + " hubZoneSet=" + a.hubZoneSet + " combineReadiness=" + a.combineReadiness);
            Console.WriteLine("[SimBot] meters: control=" + F(a.control) + " stability=" + F(a.stability) + " threat=" + F(a.threat) + " controlStar=" + F(a.controlStar) + " supply=" + F(a.supply) + " demand=" + F(a.demand) + " eff=" + F(a.eff));
            Console.WriteLine("[SimBot] stock: food=" + F(a.finalFood) + " water=" + F(a.finalWater) + " med=" + F(a.finalMed) + " mats=" + F(a.finalMats) + " fuel=" + F(a.finalFuel) + " ammo=" + F(a.finalAmmo) + " parts=" + F(a.finalParts) + " pers=" + F(a.finalPers) + " recoveredSites=" + a.recoveredSites + " keyRestored=" + a.keyRestored + " waves=" + a.waves);
            Console.WriteLine("[SimBot] stats: buildingsLost=" + a.buildingsLost + " unitsLost=" + a.unitsLost + " unitsTrained=" + a.unitsTrained + " raidersKilled=" + a.raidersKilled + " escapes=" + a.raiderEscapes + " wavesRepelled=" + a.wavesRepelled + " hauls=" + a.hauls + " warnLogs=" + a.warnLogs + " logEntries=" + a.logCount);
            Console.WriteLine("[SimBot] buildings: " + a.buildingList);
            Console.WriteLine("[SimBot] roster: " + a.unitRoster);
            if (dumpLog) Console.Write(a.simLog);
            Console.WriteLine("[SimBot] save/load@" + (sl.securedAt >= 0 ? F(sl.securedAt) + "s+300 ticks" : "n/a") + ": " + (sl.saveLoadOk ? "PASS" : "FAIL") + " " + sl.saveLoadDetail);

            BotResult b = RunMvp(seed, true, false);
            bool det = a.finalDigest == b.finalDigest && a.finalTick == b.finalTick;
            Console.WriteLine("[SimBot] repeat run digest=" + b.finalDigest + " tick=" + b.finalTick + " identical=" + det);

            List<string> fails = new List<string>();
            if (a.outcome == "playing" || a.outcome == "victory") { } else fails.Add("defeat outcome=" + a.outcome);
            if (a.securedAt < 0) fails.Add("never Secured");
            else if (a.securedAt > 1800.0) fails.Add("Secured " + F(a.securedAt) + "s > hard 1800s");
            if (a.securedAt > 1500.0 && a.securedAt <= 1800.0) Console.WriteLine("[SimBot] WARN: Secured " + F(a.securedAt) + "s misses target 1500s (within hard 1800s)");
            if (a.hubAt < 0) fails.Add("Hub never built");
            else if (a.hubAt > 1900.0) fails.Add("Hub " + F(a.hubAt) + "s > 1900s");
            if (!a.hubBuilt) fails.Add("hub not built");
            if (!a.hubZoneSet) fails.Add("region.HubZone != 0");
            if (a.buildingsLost > 2) fails.Add("BuildingsLost " + a.buildingsLost + " > 2");
            if (a.unitsLost > 3) fails.Add("UnitsLost " + a.unitsLost + " > 3");
            if (!det) fails.Add("repeat run digest differs");
            if (!a.saveLoadOk) fails.Add("save/load at Secured+300 differs");
            if (!(a.combineReadiness == "1/3")) fails.Add("combine readiness '" + a.combineReadiness + "' != 1/3");
            if (fails.Count > 0) { Console.WriteLine("MVP BOT FAILED: " + string.Join("; ", fails.ToArray())); return 1; }
            Console.WriteLine("MVP BOT PASSED");
            return 0;
        }

        public static int RunIdleBot(int seed)
        {
            Console.WriteLine("[SimBot] === idle bot, seed " + seed + " ===");
            BotResult r = RunIdle(seed, 11);
            Console.WriteLine("[SimBot] idle: outcome=" + r.outcome + " collapseTick=" + r.finalTick + " t=" + F(r.finalNow) + "s (" + DayClock(r.finalNow) + ") digest=" + r.finalDigest + " control=" + F(r.control) + " stability=" + F(r.stability) + " threat=" + F(r.threat) + " (" + r.timeline + ")");
            int day = 1 + (int)(r.finalTick / Balance.TICKS_PER_DAY);
            if (r.finalTick > 0 && r.finalTick % Balance.TICKS_PER_DAY == 0) { /* collapse evaluated at daily tick */ }
            Console.WriteLine("[SimBot] idle: defeated=" + r.defeated + " atDay=" + day + " buildingsLost=" + r.buildingsLost + " unitsLost=" + r.unitsLost + " raidersKilled=" + r.raidersKilled + " escapes=" + r.raiderEscapes + " wavesRepelled=" + r.wavesRepelled);
            bool ok = r.defeated && r.outcome == "defeat_local" && day <= 10;
            if (!ok) { Console.WriteLine("IDLE BOT FAILED: expected defeat_local by Day <= 10, got outcome=" + r.outcome + " day=" + day); return 1; }
            Console.WriteLine("IDLE BOT PASSED");
            return 0;
        }

        static string F(double v) { return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    }
}

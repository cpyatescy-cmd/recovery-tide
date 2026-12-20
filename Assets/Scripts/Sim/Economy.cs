using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // Shared zone economy daily tick, Control*/Stability/Threat, power, ZAM subset, GRI, Secured/Contested (GDD 4.4-4.8, 6.2, 9.1).
    public partial class RecoverySim
    {
        // NarrativeFlags indices (GDD 5.7 / 8.7)
        internal const int NF_START = 0, NF_FIRST_RAID = 1, NF_FIRST_HQ = 2, NF_SECURED = 3, NF_REGION_COMBINE = 4,
            NF_FIRST_AMBUSH = 5, NF_FIRST_CYBER = 6, NF_NATIONAL_COMBINE = 7, NF_CONTINENT_COMBINE = 8, NF_GLOBE_COMBINE = 9,
            NF_TIER1 = 10, NF_TIER2 = 11, NF_TIER3 = 12, NF_TIER4 = 13, NF_WMD = 14, NF_VICTORY = 15;

        // ------------------------------------------------------------------ Building helpers
        internal static bool IsAlive(ZoneState z, string type)
        {
            if (z == null || z.Buildings == null) return false;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == type && b.Built && !b.Destroyed) return true;
            }
            return false;
        }

        internal static int CountAlive(ZoneState z, string type)
        {
            int n = 0;
            if (z == null || z.Buildings == null) return 0;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == type && b.Built && !b.Destroyed) n++;
            }
            return n;
        }

        internal static BuildingState FirstAlive(ZoneState z, string type)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == type && b.Built && !b.Destroyed) return b;
            }
            return null;
        }

        internal static BuildingState FindBuilding(ZoneState z, int id)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Id == id) return z.Buildings[i];
            return null;
        }

        internal static BuildingState FindAnyBuilding(ZoneState z, string type)
        {
            // lowest-id building of type that is not destroyed (built or under construction)
            if (z == null) return null;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == type && !b.Destroyed) return b;
            }
            return null;
        }

        internal static SiteState FindSite(ZoneState z, int siteId)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Id == siteId) return z.Sites[i];
            return null;
        }

        internal static UnitState FindUnit(ZoneState z, int unitId)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Id == unitId) return z.Units[i];
            return null;
        }

        internal static RaiderState FindRaider(ZoneState z, int raiderId)
        {
            if (z == null) return null;
            for (int i = 0; i < z.Raiders.Count; i++) if (z.Raiders[i].Id == raiderId) return z.Raiders[i];
            return null;
        }

        internal static int KRestored(ZoneState z)
        {
            int n = 0;
            if (z != null && z.KeyRestored != null) for (int i = 0; i < 4; i++) if (z.KeyRestored[i]) n++;
            return n;
        }

        internal static int RecoveredSites(ZoneState z)
        {
            int n = 0;
            if (z == null) return 0;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].State != "Fresh") n++;
            return n;
        }

        internal static int StandardRecoveredSites(ZoneState z)
        {
            int n = 0;
            if (z == null) return 0;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (!s.Key && s.State != "Fresh") n++;
            }
            return n;
        }

        internal static int StandardSiteCount(ZoneState z)
        {
            int n = 0;
            if (z == null) return 0;
            for (int i = 0; i < z.Sites.Count; i++) if (!z.Sites[i].Key) n++;
            return n;
        }

        // ------------------------------------------------------------------ Power (GDD 4.5)
        internal double PowerSupplyOf(ZoneState z)
        {
            double s = 0;
            s += Balance.POWER_PLANT_SUPPLY * CountAlive(z, "power");
            SiteState pn = KeySiteOf(z, "power_node");
            if (pn != null && pn.State == "Restored") s += Balance.KEY_POWER_SUPPLY;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState st = z.Sites[i];
                if (!st.Key && st.Kind == "solar" && st.State != "Fresh") s += Balance.SOLAR_SITE_POWER;
            }
            // Cyber grid_shutdown (GDD 7.4 / R11a): supply x0.5 (x0.75 with grid_isolation or nat_microgrid)
            double gridMult = GridSupplyMultOf(z);
            if (gridMult < 1.0) s *= gridMult;
            return s;
        }

        internal double PowerDemandOf(ZoneState z)
        {
            double d = 0;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (!b.Built || b.Destroyed) continue;
                BuildingDef def = T.Building(b.Type);
                if (def != null) d += def.PowerDraw;
            }
            return d;
        }

        internal double PowerEffOf(ZoneState z)
        {
            double demand = PowerDemandOf(z);
            if (demand <= 0) return 1.0;
            double supply = PowerSupplyOf(z);
            double e = supply / demand;
            return e > 1.0 ? 1.0 : (e < 0 ? 0 : e);
        }

        bool HasGridShutdownFor(ZoneState z)
        {
            return RegionUnderGridShutdown(Ids.RegionOfZone(z.Id));
        }

        // ------------------------------------------------------------------ Personnel / caps
        internal int PersonnelOf(ZoneState z)
        {
            int p = 0;
            if (z.Mode == "Direct")
            {
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u.Hp <= 0) continue;
                    UnitDef d = T.Unit(u.Kind);
                    if (d != null) p += d.Crew;
                }
            }
            else
            {
                for (int i = 0; i < 9; i++)
                {
                    if (z.Garrison[i] <= 0) continue;
                    UnitDef d = T.Unit(Ids.UnitKinds[i]);
                    if (d != null) p += z.Garrison[i] * d.Crew;
                }
                // Delegated zones never hold live units; C3 collapses them into Garrison.
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u.Hp <= 0) continue;
                    UnitDef d = T.Unit(u.Kind);
                    if (d != null) p += d.Crew;
                }
            }
            return p;
        }

        internal void CapOf(ZoneState z, out double goodsCap, out double persCap)
        {
            // National Command Post replaces the zone total cap (GDD 4.2)
            if (IsAlive(z, "natcap")) { goodsCap = Balance.GOODS_CAP_NATCAP; persCap = Balance.PERS_CAP_NATCAP; return; }
            double g = 0, p = 0;
            int depots = 0;
            bool hub = false;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (!b.Built || b.Destroyed) continue;
                switch (b.Type)
                {
                    case "camp": g += Balance.GOODS_CAP_CAMP; p += Balance.PERS_CAP_CAMP; break;
                    case "hq": g += Balance.GOODS_CAP_HQ; p += Balance.PERS_CAP_HQ; break;
                    case "depot": depots++; break;
                    case "hub": hub = true; break;
                }
            }
            double depotGoods = Balance.GOODS_CAP_DEPOT;
            if (HasTech("hardened_depots")) depotGoods += 50.0;   // T2 hardened_depots (+50 each Depot)
            if (hub)
            {
                // Hub counts as the hub's Depot: +300/+60 total instead of that Depot's +100/+30
                g += Balance.GOODS_CAP_HUB + Balance.HUB_CAP_DELTA_OVER_DEPOT_GOODS * 0;  // 300
                p += Balance.PERS_CAP_HUB;
                if (depots > 1) { g += (depots - 1) * depotGoods; p += (depots - 1) * Balance.PERS_CAP_DEPOT; }
                // hub_expansion regional project: Hub goods cap +250
                int rid = Ids.RegionOfZone(z.Id);
                RegionState reg = _state.Regions[rid];
                if (reg != null && reg.ProjectsDone.Contains("hub_expansion")) g += 250.0;
            }
            else
            {
                g += depots * depotGoods;
                p += depots * Balance.PERS_CAP_DEPOT;
            }
            goodsCap = g; persCap = p;
        }

        void DepositStock(ZoneState z, int key, double amt, double goodsCap, double persCap)
        {
            if (amt <= 0) return;
            double cap = key == T.PERS ? persCap : goodsCap;
            double v = z.Stock[key] + amt;
            if (v > cap)
            {
                double lost = v - cap;
                z.OverflowAcc[key] += lost;
                v = cap;
            }
            if (v < 0) v = 0;
            z.Stock[key] = v;
        }

        void FlushOverflow(ZoneState z, double goodsCap, double persCap)
        {
            bool any = false;
            for (int i = 0; i < 8; i++) if (z.OverflowAcc[i] > 1e-9) { any = true; break; }
            if (!any) return;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < 8; i++)
            {
                if (z.OverflowAcc[i] <= 1e-9) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Fmt1(z.OverflowAcc[i])).Append(' ').Append(Balance.RESOURCE_KEYS[i]);
                z.OverflowAcc[i] = 0;
            }
            z.OverflowLoggedToday = true;
            z.LastOverflowText = "Storage overflow at " + z.Name + ": lost " + sb.ToString() + ".";
            AddLog("warn", z.LastOverflowText, z.Id);
        }

        // ------------------------------------------------------------------ Control* / Stability / Threat (GDD 4.8)
        internal static SiteState KeySiteOf(ZoneState z, string kind)
        {
            for (int i = 0; i < z.Sites.Count; i++)
                if (z.Sites[i].Key && z.Sites[i].Kind == kind) return z.Sites[i];
            return null;
        }

        internal static int RaiderAliveCount(ZoneState z)
        {
            int n = 0;
            for (int i = 0; i < z.Raiders.Count; i++) if (z.Raiders[i].Hp > 0) n++;
            return n;
        }

        internal static int SecAliveCount(ZoneState z)
        {
            int n = 0;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp > 0 && u.Kind == "sec") n++;
            }
            return n;
        }

        internal double GpPreOf(ZoneState z) { return GpEstOf(z, true); }

        /// <summary>ZAM garrison power estimate. consumeRrg=false leaves the pending one-shot RRG reinforce buff in place (target selection / HUD forecast).</summary>
        internal double GpEstOf(ZoneState z, bool consumeRrg)
        {
            // ZAM garrison power (GDD 6.2): (garrison weights + 3*towers + 2*HQ + 1*Comms)
            //   * power_eff * posture_gp * (1 + 0.10*nat_guard + 0.10*unified_command + 0.10*glob_stability_force)
            double eff = PowerEffOf(z);
            double gp = 0;
            for (int i = 0; i < 9; i++) gp += z.Garrison[i] * Balance.Zam.GP_WEIGHTS[i];
            gp += Balance.Zam.GP_TOWER * CountAlive(z, "tower") + Balance.Zam.GP_HQ * (IsAlive(z, "hq") ? 1 : 0)
                + Balance.Zam.GP_COMMS * (IsAlive(z, "comms") ? 1 : 0);
            gp *= eff * PostureGpMult(z);
            double mult = 1.0;
            if (CountryProjectActive(z, "nat_guard")) mult += Balance.Zam.GP_NAT_GUARD;
            if (HasTech("unified_command")) mult += Balance.Zam.GP_UNIFIED;
            if (_state.Globe.ProjectsDone.Contains("glob_stability_force")) mult += Balance.Zam.GP_STAB_FORCE;
            gp *= mult;
            if (z.RrgGpNextDaily > 0) { gp += z.RrgGpNextDaily; if (consumeRrg) z.RrgGpNextDaily = 0; }
            return gp;
        }

        static double PostureGpMult(ZoneState z)
        {
            if (z.Posture == "Fortified") return (z.Stock[T.FUEL] >= Balance.Zam.FORTIFIED_FUEL) ? Balance.Zam.POSTURE_GP[1] : 1.0;
            if (z.Posture == "Recovery") return Balance.Zam.POSTURE_GP[2];
            return 1.0;
        }

        static double PostureProdMult(ZoneState z)
        {
            if (z.Posture == "Fortified") return Balance.Zam.POSTURE_PROD[1];
            if (z.Posture == "Recovery") return Balance.Zam.POSTURE_PROD[2];
            return 1.0;
        }

        /// <summary>Control* target (GDD 4.8). Delegated substitutes: SEC_alive -> floor(GP/10) cap 4, raiders -> 0.</summary>
        internal double ControlStarOf(ZoneState z)
        {
            bool delegated = z.Mode != "Direct";
            int k = KRestored(z);
            int hq = IsAlive(z, "hq") ? 1 : 0;
            int depot = IsAlive(z, "depot") ? 1 : 0;
            int comms = IsAlive(z, "comms") ? 1 : 0;
            int towers = Math.Min(T.CTRL_TOWER_CAP, CountAlive(z, "tower"));
            int sec;
            int raiders;
            if (delegated)
            {
                double gp = GpPreOf(z);
                sec = Math.Min(T.CTRL_SEC_CAP, (int)Math.Floor(gp / 10.0));
                raiders = 0;
            }
            else
            {
                sec = Math.Min(T.CTRL_SEC_CAP, SecAliveCount(z));
                raiders = RaiderAliveCount(z);
            }
            double nat = IsAlive(z, "natcap") ? T.CTRL_NATCAP : 0.0;
            double c = T.CTRL_BASE + T.CTRL_K * k + T.CTRL_HQ * hq + T.CTRL_DEPOT * depot + T.CTRL_COMMS * comms
                + T.CTRL_TOWER * towers + T.CTRL_SEC * sec + T.CTRL_STAB * z.Stability + T.CTRL_THREAT * z.Threat
                + T.CTRL_RAIDER * raiders + nat;
            return Num.Clamp(c, 0.0, 100.0);
        }

        static void AddStability(ZoneState z, double d) { z.Stability = Num.Clamp(z.Stability + d, 0.0, 100.0); }
        static void AddControl(ZoneState z, double d) { z.Control = Num.Clamp(z.Control + d, 0.0, 100.0); }
        static void AddThreat(ZoneState z, double d) { z.Threat = Num.Clamp(z.Threat + d, 0.0, 100.0); }

        internal static double ThreatPressureP(ZoneState z)
        {
            // P = built&alive buildings + recovered_sites + floor(control/25)
            return CountBuiltAliveTotal(z) + RecoveredSites(z) + Math.Floor(z.Control / 25.0);
        }

        internal static int CountBuiltAliveTotal(ZoneState z)
        {
            int n = 0;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Built && !b.Destroyed) n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ Daily tick (TECH_SPEC 4.3, frozen order)
        void DailyTick(double t)
        {
            // A. Zones in id order
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                if (z.State != "Active" && z.State != "Secured" && z.State != "Contested") continue;
                ZoneDailyTick(z, t);
                // A8: Direct zones roll a local event after their daily tick (zone.events stream)
                if (_state.Meta.Outcome == "playing" && z.Mode == "Direct" && z.Established)
                {
                    Rng ev = OpenEvents(z);
                    double roll = ev.Next();               // tag: events.roll
                    if (roll < T.EVENT_CHANCE)
                    {
                        int k = (int)Math.Floor(ev.Next() * T.EVENT_KINDS);   // tag: events.kind
                        if (k < 0) k = 0;
                        if (k >= T.EVENT_KINDS) k = T.EVENT_KINDS - 1;
                        z.PendingEventK = k;
                        ModalState m = new ModalState();
                        m.Kind = "event"; m.ZoneId = z.Id; m.K = k; m.Country = -1;
                        _state.Modals.Add(m);
                    }
                    CloseEvents(z, ev);
                }
            }

            // B. Regions in id order: interdiction drift, intel reset, project completion check, hub/opened refresh
            TickRegionsDaily(t);

            // C. Countries in id order: cyber_threat drift, blocked flag reset (R11a)
            TickCountriesDaily(t);

            // D. Globe
            GlobeState g = _state.Globe;
            int det = Deterrence();
            double regen = T.CAPACITY_REGEN - T.CAPACITY_REGEN_DET * det;
            if (regen < 0) regen = 0;
            if (g.RogueCapacity < 100.0 && g.RogueCapacity > 0.0)
            {
                double before = g.RogueCapacity;
                g.RogueCapacity = Math.Min(100.0, g.RogueCapacity + regen);
                _state.Meta.Stats.CapacityRegen += g.RogueCapacity - before;
            }
            if (g.RogueCapacity > 100.0) g.RogueCapacity = 100.0;
            if (g.RogueCapacity < 0.0) g.RogueCapacity = 0.0;
            if (g.RogueCapacity <= 0.0) g.Capitulated = true;

            PushRing(g.DeliveredRing, g.DeliveredToday);
            PushRing(g.LostRing, g.LostToday);
            g.DeliveredToday = 0; g.LostToday = 0;

            double gri = ComputeGri(false);
            g.LastGri = gri;
            g.GriSum += gri;
            AppendHistory(g, gri);
            _state.Meta.Stats.CapacityReducedByDefence += 0; // (no-op; stats accumulated at source)

            // D1 Victory
            if (_state.Meta.Outcome == "playing" && _state.Continents.Count == 3
                && _state.Continents[0].Combined && _state.Continents[1].Combined && _state.Continents[2].Combined
                && g.RogueCapacity <= 0.0 && gri >= T.GRI_VICTORY_MIN)
            {
                _state.Meta.Outcome = "victory";
                if (!_state.Meta.NarrativeFlags[NF_VICTORY]) { _state.Meta.NarrativeFlags[NF_VICTORY] = true; }
                AddLog("signal", "VICTORY \u2014 THE TIDE HAS TURNED.", 0);
            }

            // D2 Local Collapse (L == 0)
            if (_state.Meta.Outcome == "playing" && _state.Meta.CommandLevel == 0)
            {
                ZoneState home = _state.Zones[Ids.HomeZoneId];
                if (home.Control <= 5.0) _state.Meta.LocalCollapseDays++; else _state.Meta.LocalCollapseDays = 0;
                // Lead ruling (balance): a recovery with no operational Command Post (HQ) by the start of Day 6 collapses
                // (gives the GDD 14.2 idle-policy defeat target <= Day 10 a reachable path; a competent start builds HQ in < 20 s).
                bool hasHq = false;
                for (int bi = 0; bi < home.Buildings.Count; bi++)
                {
                    BuildingState bb = home.Buildings[bi];
                    if (bb.Type == "hq" && bb.Built && !bb.Destroyed && bb.Hp > 0.0) { hasHq = true; break; }
                }
                bool noHqDeadline = (!hasHq && _state.Meta.Tick >= 5L * Balance.TICKS_PER_DAY); // start of Day 6
                if (_state.Meta.LocalCollapseDays >= 2 || home.Pop <= 0.0 || noHqDeadline)
                {
                    _state.Meta.Outcome = "defeat_local";
                    AddLog("red", "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER.", 0);
                }
            }

            // D3 Global Collapse (L >= 2)
            if (_state.Meta.Outcome == "playing" && _state.Meta.CommandLevel >= 2 && gri <= T.GRI_COLLAPSE_MAX)
            {
                _state.Meta.Outcome = "defeat_global";
                AddLog("red", "DEFEAT \u2014 RECOVERY LOST.", 0);
            }

            // D4 Narrative flags (escalation tier-ups)
            if (_state.Meta.Outcome == "playing")
            {
                int tier = RogueTier();
                if (tier >= 1 && !_state.Meta.NarrativeFlags[NF_TIER1]) { _state.Meta.NarrativeFlags[NF_TIER1] = true; AddLog("red", "Directorate interdiction network is fully active.", 0); }
                if (tier >= 2 && !_state.Meta.NarrativeFlags[NF_TIER2]) { _state.Meta.NarrativeFlags[NF_TIER2] = true; AddLog("red", "Directorate escalates: proxy offensives and sabotage across the theatre.", 0); }
                if (tier >= 3 && !_state.Meta.NarrativeFlags[NF_TIER3]) { _state.Meta.NarrativeFlags[NF_TIER3] = true; AddLog("red", "Directorate escalates: sabotage across multiple theatres.", 0); }
                if (tier >= 4 && !_state.Meta.NarrativeFlags[NF_TIER4]) { _state.Meta.NarrativeFlags[NF_TIER4] = true; AddLog("red", "Directorate threatens strategic weapons. Deterrence or defiance will decide this.", 0); }
            }

            UpdateObjectives();

            // E. Autosave flag (presentation consumes and clears it)
            _state.Meta.AutosaveDue = true;
        }

        static void PushRing(double[] ring, double v)
        {
            ring[0] = ring[1]; ring[1] = ring[2]; ring[2] = v;
        }

        static void AppendHistory(GlobeState g, double gri)
        {
            double[] h;
            if (g.GriHistory == null || g.GriHistory.Length == 0) { h = new double[1]; h[0] = gri; }
            else if (g.GriHistory.Length < 40)
            {
                h = new double[g.GriHistory.Length + 1];
                for (int i = 0; i < g.GriHistory.Length; i++) h[i] = g.GriHistory[i];
                h[g.GriHistory.Length] = gri;
            }
            else
            {
                h = new double[40];
                for (int i = 1; i < 40; i++) h[i - 1] = g.GriHistory[i];
                h[39] = gri;
            }
            g.GriHistory = h;
        }

        void RefreshRegionFlags(RegionState reg)
        {
            int hub = -1;
            for (int z = 0; z < Ids.ZonesPerRegion; z++)
            {
                ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, z)];
                // GDD 6.1: region.opened = Zone 0 established (never reset once opened)
                if (zn.Established) reg.Opened = true;
                for (int b = 0; b < zn.Buildings.Count; b++)
                {
                    BuildingState bs = zn.Buildings[b];
                    if (bs.Type == "hub" && bs.Built && !bs.Destroyed && hub < 0) hub = zn.Id;
                }
            }
            if (hub < 0) { reg.HubZone = -1; }
            else if (reg.HubZone < 0) reg.HubZone = hub;
            // If the recorded hub zone no longer has a live hub, refresh
            if (reg.HubZone >= 0)
            {
                ZoneState hz = _state.Zones[reg.HubZone];
                if (!IsAlive(hz, "hub")) reg.HubZone = hub;
            }
        }

        // ------------------------------------------------------------------ Shared zone daily tick (GDD 4.4 / 4.8)
        void ZoneDailyTick(ZoneState z, double t)
        {
            z.LastOverflowText = "";
            z.OverflowLoggedToday = false;
            bool delegated = z.Mode != "Direct";
            double eff = PowerEffOf(z);
            double prodMult = delegated ? PostureProdMult(z) : 1.0;
            // ZAM garrison power before this tick's raid check (ammo upkeep in step 4)
            double gpPre = delegated ? GpPreOf(z) : 0.0;
            double goodsCap, persCap; CapOf(z, out goodsCap, out persCap);
            double needTerm;

            // 1. needs
            int personnel = PersonnelOf(z);
            double needFood = Balance.NEED_FOOD_PER_PERS * personnel + Balance.NEED_FOOD_PER_POP * z.Pop;
            double needWater = Balance.NEED_WATER_PER_PERS * personnel + Balance.NEED_WATER_PER_POP * z.Pop
                * (HasTech("water_purification") ? Balance.WATER_PURIFY_NEED_MULT : 1.0);

            // 2. production (built & alive buildings x power_eff; Delegated x posture prod mod)
            double pm = eff * prodMult;
            if (IsAlive(z, "water")) DepositStock(z, T.WATER, Balance.WATER_RECLAIMER_OUTPUT * (HasTech("water_purification") ? Balance.WATER_PURIFY_PROD_MULT : 1.0) * pm, goodsCap, persCap);
            if (IsAlive(z, "farm")) DepositStock(z, T.FOOD, Balance.FARM_OUTPUT * pm, goodsCap, persCap);
            if (IsAlive(z, "clinic")) DepositStock(z, T.MED, Balance.CLINIC_OUTPUT * (HasTech("field_medicine") ? Balance.FIELD_MED_PROD_MULT : 1.0) * pm, goodsCap, persCap);
            if (IsAlive(z, "recovery")) { DepositStock(z, T.MATS, Balance.RECOVERY_CENTER_MATS * pm, goodsCap, persCap); DepositStock(z, T.PARTS, Balance.RECOVERY_CENTER_PARTS * pm, goodsCap, persCap); }
            if (IsAlive(z, "workshop")) DepositStock(z, T.AMMO, Balance.WORKSHOP_AMMO * pm, goodsCap, persCap);

            int rid = Ids.RegionOfZone(z.Id);
            RegionState reg = _state.Regions[rid];
            int cid = Ids.CountryOfZone(z.Id);
            CountryState co = _state.Countries[cid];

            // Comms & Radar: +4 intel/day to its region pool (needs power_eff > 0; region combined)
            if (IsAlive(z, "comms") && eff > 0 && reg != null && reg.Combined)
                reg.Intel = Math.Min(100.0, reg.Intel + Balance.COMMS_INTEL_PER_DAY);
            // Key nodes
            SiteState wn = KeySiteOf(z, "water_node");
            if (wn != null && wn.State == "Restored") DepositStock(z, T.WATER, Balance.KEY_WATER_OUTPUT, goodsCap, persCap);
            SiteState cn = KeySiteOf(z, "comms_node");
            if (cn != null && cn.State == "Restored" && reg != null)
                reg.Intel = Math.Min(100.0, reg.Intel + Balance.KEY_COMMS_INTEL);
            // Regional / national project outputs (only in hub / capital zones)
            if (reg != null)
            {
                if (reg.HubZone == z.Id)
                {
                    if (reg.ProjectsDone.Contains("biofuel_refinery")) DepositStock(z, T.FUEL, 12.0 * pm, goodsCap, persCap);
                    if (reg.ProjectsDone.Contains("regional_arsenal")) DepositStock(z, T.AMMO, 6.0 * pm, goodsCap, persCap);
                }
            }
            if (co != null && co.CapitalZone == z.Id)
            {
                if (co.ProjectsDone.Contains("nat_refinery")) DepositStock(z, T.FUEL, 10.0 * pm, goodsCap, persCap);
                if (co.ProjectsDone.Contains("nat_pharma")) DepositStock(z, T.MED, 6.0 * pm, goodsCap, persCap);
                if (co.ProjectsDone.Contains("nat_arsenal")) DepositStock(z, T.AMMO, 12.0 * pm, goodsCap, persCap);
            }

            // 3. volunteers
            double vol = z.Stability >= Balance.VOLUNTEER_STAB_MIN
                ? Balance.VOLUNTEER_PER_POP * 2.0 * Balance.VOLUNTEER_LOW_MULT * z.Pop     // 0.0025 * pop * 0.5 = 0.00125 * pop
                : Balance.VOLUNTEER_PER_POP * 2.0 * 0.125 * z.Pop;                          // 0.00125 * pop * 0.25
            if (vol > 0) DepositStock(z, T.PERS, vol, goodsCap, persCap);

            // 4. consumption
            bool foodMet = z.Stock[T.FOOD] >= needFood - 1e-9;
            bool waterMet = z.Stock[T.WATER] >= needWater - 1e-9;
            // need_term (GDD 4.8): both met +0.30 | one short -0.30 (stock existed but covered < need) |
            // any need unmet -0.80 (stock was zero for a needed key). Ruling recorded in TECH_SPEC addendum.
            bool needUnmet = (needFood > 1e-9 && z.Stock[T.FOOD] <= 1e-9) || (needWater > 1e-9 && z.Stock[T.WATER] <= 1e-9);
            needTerm = (foodMet && waterMet) ? T.STAB_NEED_BOTH : (needUnmet ? T.STAB_NEED_NONE : T.STAB_NEED_ONE);
            z.Stock[T.FOOD] = Math.Max(0.0, z.Stock[T.FOOD] - needFood);
            z.Stock[T.WATER] = Math.Max(0.0, z.Stock[T.WATER] - needWater);
            if (delegated)
            {
                z.Stock[T.AMMO] = Math.Max(0.0, z.Stock[T.AMMO] - T.ZAM_AMMO_UPKEEP * gpPre);
                if (z.Posture == "Fortified")
                {
                    double burn = Math.Min(T.ZAM_FORTIFIED_FUEL, z.Stock[T.FUEL]);
                    z.Stock[T.FUEL] -= burn;
                }
            }
            bool needsMet = foodMet && waterMet;
            if (!needsMet)
            {
                // R12a cont_relief: Continental Relief Corps member zones shortage loss x0.98 -> x0.99 per day
                double shrink = ContinentHasProject(z.C, "cont_relief") ? Balance.RELIEF_CORPS_SHORTAGE_MULT : Balance.POP_SHORTAGE_MULT;
                z.Pop = Math.Max(0.0, z.Pop * shrink);
                AddLog("warn", "Shortage in " + z.Name + ": population falling.", z.Id);
            }
            // pop growth: +0.2 %/day if Stability >= 55 & needs met (cap 2x pop_init; +0.5 %/day with civic_node restored)
            if (needsMet && z.Stability >= Balance.POP_GROWTH_STAB_MIN && z.Pop > 0)
            {
                SiteState civic = KeySiteOf(z, "civic_node");
                bool civicRestored = civic != null && civic.State == "Restored";
                double g = Balance.POP_GROWTH + (civicRestored ? Balance.POP_GROWTH_CIVIC : 0.0);
                z.Pop = Math.Min(Balance.POP_CAP_MULT * z.PopInit, z.Pop * (1.0 + g));
            }

            // 5. power (eff already computed; recompute after any building changes for stability term)
            eff = PowerEffOf(z);

            // Clinic healing: all units in zone +4 HP/day (needs med >= 1, power_eff > 0) - Direct zones
            if (!delegated && IsAlive(z, "clinic") && z.Stock[T.MED] >= 1.0 && eff > 0)
            {
                double heal = Balance.CLINIC_HEAL_PER_DAY * eff;
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u.Hp <= 0) continue;
                    if (u.Hp < u.HpMax) u.Hp = Math.Min(u.HpMax, u.Hp + heal);
                }
            }

            // 6. meters
            double raidTerm = 0.0;      // Delegated: ZAM sets 0 / 0.5 / 1.0; Direct: live raider entities
            if (delegated)
            {
                // auto-repair 3 HP/day at 0.5 mats/HP while mats >= 20
                if (z.Stock[T.MATS] >= T.ZAM_REPAIR_MATS_FLOOR)
                {
                    for (int i = 0; i < z.Buildings.Count; i++)
                    {
                        BuildingState b = z.Buildings[i];
                        if (!b.Built || b.Destroyed) continue;
                        BuildingDef bd = T.Building(b.Type);
                        if (bd == null) continue;
                        double missing = bd.Hp - b.Hp;
                        if (missing <= 0) continue;
                        double gain = Math.Min(T.ZAM_REPAIR_HP, missing);
                        double cost = gain * T.ZAM_REPAIR_MATS;
                        if (z.Stock[T.MATS] < cost) { gain = z.Stock[T.MATS] / T.ZAM_REPAIR_MATS; cost = gain * T.ZAM_REPAIR_MATS; }
                        b.Hp += gain;
                        z.Stock[T.MATS] -= cost;
                        if (z.Stock[T.MATS] < T.ZAM_REPAIR_MATS_FLOOR) break;
                    }
                }
                // rebuild queue: timer progresses continuously in TickRegions (C9); the daily tick retries an
                // unaffordable rebuild (Left already 0) and logs the amber alert
                if (z.RebuildQueue.Count > 0)
                {
                    RebuildItem item = z.RebuildQueue[0];
                    if (item.Left > 0.0) item.Left = 0.0;
                    TryRebuild(z, item, true);
                }
                // ZAM check
                raidTerm = ZamResolve(z, gpPre, eff);
            }
            else
            {
                raidTerm = RaiderAliveCount(z) >= 1 ? T.STAB_RAIDERS : 0.0;
            }

            // Control drift (per-tick for Direct in LocalTick; daily step here for Delegated)
            if (delegated)
            {
                double cs = ControlStarOf(z);
                double d = cs - z.Control;
                if (d > T.CTRL_DRIFT_PER_DAY) d = T.CTRL_DRIFT_PER_DAY;
                if (d < -T.CTRL_DRIFT_PER_DAY) d = -T.CTRL_DRIFT_PER_DAY;
                AddControl(z, d);
            }

            // Stability daily delta
            int k = KRestored(z);
            SiteState civicS = KeySiteOf(z, "civic_node");
            SiteState waterS = KeySiteOf(z, "water_node");
            double gpNow = delegated ? GpPreOf(z) : 0.0;
            double dStab = 0.0;
            if (IsAlive(z, "hq") && z.Control >= T.STAB_HQ_CTRL) dStab += T.STAB_HQ;
            dStab += T.STAB_K * k;
            if ((IsAlive(z, "water") && eff > 0) || (waterS != null && waterS.State == "Restored")) dStab += T.STAB_WATER;
            if (IsAlive(z, "farm") && eff > 0) dStab += T.STAB_FARM;
            bool medAlive = false;
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0 && z.Units[i].Kind == "med") { medAlive = true; break; }
            if ((IsAlive(z, "clinic") && eff > 0) || medAlive || (delegated && gpNow >= 12.0)) dStab += T.STAB_CLINIC;
            if (IsAlive(z, "comms") && eff > 0) dStab += T.STAB_COMMS;
            if (civicS != null && civicS.State == "Restored") dStab += T.STAB_CIVIC;
            dStab += needTerm;
            dStab -= raidTerm;
            if (z.DestroyedToday) dStab -= T.STAB_DESTROYED;
            if (z.Control >= T.STAB_CTRL_HI_TH) dStab += T.STAB_CTRL_HI;
            if (z.Control < T.STAB_CTRL_LO_TH) dStab += T.STAB_CTRL_LO;
            if (z.Threat > T.STAB_THREAT_DRAG_FROM) dStab -= T.STAB_THREAT_DRAG * (z.Threat - T.STAB_THREAT_DRAG_FROM);
            if (eff < 1.0) dStab += T.STAB_POWER_DEFICIT;
            // R12a cont_relief: member zones Stability daily delta +0.15
            if (ContinentHasProject(z.C, "cont_relief")) dStab += Balance.RELIEF_CORPS_STAB;
            AddStability(z, dStab);

            // Threat daily drift (GDD 4.8): 0.45 + 0.05P - 0.40*min(3,Towers) - 0.10*min(4,SEC) - 0.25*CommsPowered
            //                                - 0.15*(control>=70) - 0.15*(K>=4)
            double P = ThreatPressureP(z);
            int towers = Math.Min(T.CTRL_TOWER_CAP, CountAlive(z, "tower"));
            int secAlive = delegated ? Math.Min(T.CTRL_SEC_CAP, (int)Math.Floor(gpNow / 10.0)) : Math.Min(T.CTRL_SEC_CAP, SecAliveCount(z));
            double dThreat = T.THREAT_BASE + T.THREAT_PER_P * P + T.THREAT_TOWER * towers + T.THREAT_SEC * secAlive
                + (IsAlive(z, "comms") && eff > 0 ? T.THREAT_COMMS : 0.0)
                + (z.Control >= 70 ? T.THREAT_CTRL_HI : 0.0) + (k >= 4 ? T.THREAT_K4 : 0.0);
            AddThreat(z, dThreat);

            // 7. state transitions (GDD 3.3)
            bool criteria = IsAlive(z, "hq") && IsAlive(z, "depot") && z.Control >= 75.0 && z.Stability >= 55.0 && z.Threat <= 35.0 && k == 4;
            if (z.State == "Secured")
            {
                bool lapse = !IsAlive(z, "hq") || !IsAlive(z, "depot") || z.Control < 55.0 || z.Stability < 40.0 || z.Threat > 55.0;
                if (lapse)
                {
                    z.State = "Contested";
                    z.SecureLatch = "Contested";
                    AddLog("red", z.Name + " LOST SECURED STATUS (control " + ((int)Math.Floor(z.Control)) + ")", z.Id);
                }
            }
            else if (z.State == "Active" || z.State == "Contested")
            {
                if (criteria)
                {
                    z.State = "Secured";
                    bool first = z.SecureLatch != "Secured" && !(z.Home && _state.Meta.NarrativeFlags[NF_SECURED]);
                    z.SecureLatch = "Secured";
                    if (first)
                    {
                        if (z.Home) _state.Meta.NarrativeFlags[NF_SECURED] = true;
                        AddLog("signal", z.Name.ToUpperInvariant() + " SECURED \u2014 recovery holds here.", z.Id);
                    }
                }
            }

            // end of zone daily tick bookkeeping
            FlushOverflow(z, goodsCap, persCap);
            z.DestroyedToday = false;
        }

        void TryRebuild(ZoneState z, RebuildItem item, bool logUnaffordable)
        {
            if (item.Left > 0) return;
            BuildingDef bd = T.Building(item.Type);
            if (bd == null) { z.RebuildQueue.RemoveAt(0); return; }
            if (item.Type == "camp") { z.RebuildQueue.RemoveAt(0); return; }
            double goodsCap, persCap; CapOf(z, out goodsCap, out persCap);
            if (!CanAffordStock(z.Stock, bd.Cost))
            {
                if (logUnaffordable) AddLog("warn", z.Name + ": cannot afford rebuild of " + bd.Name + ".", z.Id);
                return;   // waits (Left stays 0)
            }
            for (int i = 0; i < 8; i++) if (bd.Cost[i] > 0) z.Stock[i] = Math.Max(0.0, z.Stock[i] - bd.Cost[i]);
            // restore the lowest-id destroyed building of that type
            BuildingState target = null;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type == item.Type && b.Destroyed) { target = b; break; }
            }
            if (target != null)
            {
                target.Built = true; target.Destroyed = false; target.Hp = bd.Hp; target.BuildLeft = 0;
            }
            else
            {
                int tx, ty;
                if (FindFreeBuildingTile(z, item.Type, out tx, out ty))
                {
                    BuildingState nb = new BuildingState();
                    nb.Id = z.NextBuildingId++; nb.Type = item.Type; nb.Tx = tx; nb.Ty = ty;
                    nb.Built = true; nb.Destroyed = false; nb.Hp = bd.Hp;
                    z.Buildings.Add(nb);
                }
            }
            // GDD 7.1: rebuilding a natcap restores capital_zone
            if (item.Type == "natcap")
            {
                CountryState co = _state.Countries[Ids.CountryOfZone(z.Id)];
                if (co != null) co.CapitalZone = z.Id;
            }
            z.RebuildQueue.RemoveAt(0);
            if (z.RebuildQueue.Count > 0) z.RebuildQueue[0].Left = Balance.Zam.ZAM_REBUILD_SECS;
            AddLog("info", bd.Name + " rebuilt in " + z.Name + ".", z.Id);
        }

        static bool CanAffordStock(double[] stock, double[] cost)
        {
            for (int i = 0; i < 8; i++) if (stock[i] + 1e-9 < cost[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ ZAM subset (GDD 6.2; full ZAM completes in R10)
        double ZamResolve(ZoneState z, double gpPre, double eff)
        {
            double gp = gpPre;
            if (z.Stock[T.AMMO] <= 1e-9) gp *= 0.5;
            double zoneValue = 5.0 * CountBuiltAliveTotal(z) + 3.0 * RecoveredSites(z);
            double Ttier = RogueTier();
            double rp = T.ZAM_RP_BASE + T.ZAM_RP_ZONE * zoneValue + T.ZAM_RP_THREAT * z.Threat + T.ZAM_RP_T * Ttier;
            if (HasTech("security_pact")) rp *= Balance.Zam.RP_SECURITY_PACT;
            if (CountryProjectActive(z, "nat_guard")) rp *= Balance.Zam.RP_NAT_GUARD;
            if (z.Posture == "Fortified" && z.Stock[T.FUEL] >= Balance.Zam.FORTIFIED_FUEL) rp *= Balance.Zam.FORTIFIED_RP;
            if (z.RpMultNext > 1.0) { rp *= z.RpMultNext; z.RpMultNext = 1.0; }
            double ratio = gp / Math.Max(1.0, rp);
            if (ratio >= 1.0)
            {
                AddThreat(z, -2.0);
                AddLog("info", "ZAM " + z.Name + ": raid held (GP " + Fmt1(gp) + " vs RP " + Fmt1(rp) + ").", z.Id);
                return 0.0;
            }
            if (ratio >= 0.6)
            {
                AddThreat(z, 1.0); AddControl(z, -0.8); AddStability(z, -0.6);
                z.Stock[T.AMMO] = Math.Max(0.0, z.Stock[T.AMMO] - 6.0);
                z.Stock[T.FUEL] = Math.Max(0.0, z.Stock[T.FUEL] - 2.0);
                if (ratio < 0.8)
                {
                    BuildingState target = null; double bestHp = double.MaxValue;
                    for (int i = 0; i < z.Buildings.Count; i++)
                    {
                        BuildingState b = z.Buildings[i];
                        if (!b.Built || b.Destroyed) continue;
                        if (b.Type == "hq" || b.Type == "camp") continue;
                        if (b.Hp < bestHp) { bestHp = b.Hp; target = b; }
                    }
                    if (target == null) target = FirstAlive(z, "hq");
                    if (target != null)
                    {
                        BuildingDef bd = T.Building(target.Type);
                        target.Hp = Math.Max(1.0, target.Hp - 0.25 * (bd != null ? bd.Hp : target.Hp));
                    }
                }
                AddLog("warn", "ZAM " + z.Name + ": raid pressed (GP " + Fmt1(gp) + " vs RP " + Fmt1(rp) + ").", z.Id);
                return 0.50;
            }
            // Overrun
            AddControl(z, -2.5); AddStability(z, -1.5); AddThreat(z, 4.0);
            int[] siphonKeys = new int[] { T.MATS, T.FOOD, T.FUEL, T.AMMO, T.PARTS };
            for (int i = 0; i < siphonKeys.Length; i++)
            {
                int key = siphonKeys[i];
                z.Stock[key] = Math.Max(0.0, z.Stock[key] - Math.Floor(z.Stock[key] * T.ZAM_SIPHON));
            }
            // one building destroyed: lowest HP non-HQ non-Camp; ratio < 0.3 -> HQ first; Camp only if sole building
            BuildingState victim = null;
            BuildingState hq = FirstAlive(z, "hq");
            BuildingState camp = FirstAlive(z, "camp");
            if (ratio < 0.3 && hq != null) victim = hq;
            else
            {
                double best = double.MaxValue;
                for (int i = 0; i < z.Buildings.Count; i++)
                {
                    BuildingState b = z.Buildings[i];
                    if (!b.Built || b.Destroyed) continue;
                    if (b.Type == "hq" || b.Type == "camp") continue;
                    if (b.Hp < best) { best = b.Hp; victim = b; }
                }
                if (victim == null) victim = hq;
                if (victim == null) victim = camp;
            }
            if (victim != null)
            {
                BuildingDef bd = T.Building(victim.Type);
                victim.Destroyed = true; victim.Hp = 0; z.DestroyedToday = true;
                _state.Meta.Stats.BuildingsLost++;
                if (victim.Type == "hq") AddStability(z, T.INST_HQ_DESTROYED);
                else if (victim.Type == "camp") AddStability(z, T.INST_CAMP_DESTROYED);
                else AddStability(z, T.INST_BLD_DESTROYED);
                AddThreat(z, T.THREAT_BLD_DESTROYED);
                QueueRebuild(z, victim.Type);
                AddLog("red", (bd != null ? bd.Name : victim.Type) + " destroyed in " + z.Name + ".", z.Id);
            }
            // one garrison unit lost (value order trk > eng > med > rig > drone > apc > hel > ifv > sec)
            string[] lossOrder = new string[] { "trk", "eng", "med", "rig", "drone", "apc", "hel", "ifv", "sec" };
            for (int i = 0; i < lossOrder.Length; i++)
            {
                int ui = T.UnitIndex(lossOrder[i]);
                if (ui >= 0 && z.Garrison[ui] > 0) { z.Garrison[ui]--; break; }
            }
            AddLog("red", "ZAM " + z.Name + ": OVERRUN (GP " + Fmt1(gp) + " vs RP " + Fmt1(rp) + ").", z.Id);
            return 1.00;
        }

        void QueueRebuild(ZoneState z, string type)
        {
            if (type == "camp") return;
            for (int i = 0; i < z.RebuildQueue.Count; i++) if (z.RebuildQueue[i].Type == type) return;
            RebuildItem it = new RebuildItem();
            it.Type = type; it.Left = 360.0;
            // insertion order follows the rebuild priority order (C9)
            int rank = Array.IndexOf(T.RebuildOrder, type);
            int pos = z.RebuildQueue.Count;
            for (int i = 0; i < z.RebuildQueue.Count; i++)
            {
                int other = Array.IndexOf(T.RebuildOrder, z.RebuildQueue[i].Type);
                if (rank < other) { pos = i; break; }
            }
            z.RebuildQueue.Insert(pos, it);
        }

        // ------------------------------------------------------------------ GRI (GDD 9.1)
        internal double ZoneStateScore(ZoneState z)
        {
            switch (z.State)
            {
                case "Secured": return 1.00;
                case "Active": return IsAlive(z, "hq") ? 0.35 : 0.10;
                case "Contested": return 0.25;
                case "Operation": return 0.10;
                case "Expedition": return 0.05;
                default: return 0.0;
            }
        }

        double ComputeGri(bool includeToday)
        {
            double territorySum = 0, stabilitySum = 0, infraNum = 0, infraDen = 0;
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                territorySum += ZoneStateScore(z);
                stabilitySum += z.Stability;
                int kr = KRestored(z);
                int sr = StandardRecoveredSites(z);
                int sn = StandardSiteCount(z);
                infraNum += kr + 0.25 * sr;
                infraDen += 4.0 + 0.25 * sn;
            }
            double territory = 100.0 * territorySum / _state.Zones.Count;
            double stability = stabilitySum / _state.Zones.Count;
            GlobeState g = _state.Globe;
            int L = _state.Meta.CommandLevel;
            double delivered3 = g.DeliveredRing[0] + g.DeliveredRing[1] + g.DeliveredRing[2];
            double lost3 = g.LostRing[0] + g.LostRing[1] + g.LostRing[2];
            if (includeToday) { delivered3 += g.DeliveredToday; lost3 += g.LostToday; }
            double logistics = infraDen > 0 ? Num.Clamp(100.0 * (delivered3 - 3.0 * lost3) / (T.GRI_LOGISTICS_BASE + T.GRI_LOGISTICS_L * L), 0.0, 100.0) : 0.0;
            double infrastructure = infraDen > 0 ? 100.0 * infraNum / infraDen : 0.0;
            double containment = Num.Clamp(100.0 - T.GRI_CONTAINMENT_CAP * g.RogueCapacity - T.GRI_CONTAINMENT_ESC * g.Escalation, 0.0, 100.0);
            double total = T.GRI_W_TERRITORY * territory + T.GRI_W_STABILITY * stability + T.GRI_W_LOGISTICS * logistics
                + T.GRI_W_INFRASTRUCTURE * infrastructure + T.GRI_W_CONTAINMENT * containment;
            return Math.Round(total, 1, MidpointRounding.AwayFromZero);
        }

        internal GriBreakdown GriCore(bool includeToday)
        {
            GriBreakdown b = new GriBreakdown();
            double territorySum = 0, stabilitySum = 0, infraNum = 0, infraDen = 0;
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                territorySum += ZoneStateScore(z);
                stabilitySum += z.Stability;
                infraNum += KRestored(z) + 0.25 * StandardRecoveredSites(z);
                infraDen += 4.0 + 0.25 * StandardSiteCount(z);
            }
            b.Territory = 100.0 * territorySum / _state.Zones.Count;
            b.Stability = stabilitySum / _state.Zones.Count;
            GlobeState g = _state.Globe;
            int L = _state.Meta.CommandLevel;
            double delivered3 = g.DeliveredRing[0] + g.DeliveredRing[1] + g.DeliveredRing[2];
            double lost3 = g.LostRing[0] + g.LostRing[1] + g.LostRing[2];
            if (includeToday) { delivered3 += g.DeliveredToday; lost3 += g.LostToday; }
            b.Logistics = Num.Clamp(100.0 * (delivered3 - 3.0 * lost3) / (T.GRI_LOGISTICS_BASE + T.GRI_LOGISTICS_L * L), 0.0, 100.0);
            b.Infrastructure = infraDen > 0 ? 100.0 * infraNum / infraDen : 0.0;
            b.Containment = Num.Clamp(100.0 - T.GRI_CONTAINMENT_CAP * g.RogueCapacity - T.GRI_CONTAINMENT_ESC * g.Escalation, 0.0, 100.0);
            b.Total = Math.Round(0.30 * b.Territory + 0.25 * b.Stability + 0.20 * b.Logistics + 0.15 * b.Infrastructure + 0.10 * b.Containment, 1, MidpointRounding.AwayFromZero);
            return b;
        }

        // ------------------------------------------------------------------ ObjectivesFlags (onboarding steps 1..9, GDD 14.1)
        void UpdateObjectives()
        {
            bool[] f = _state.Meta.ObjectivesFlags;
            if (f == null || f.Length < Balance.OBJECTIVE_COUNT) f = new bool[Balance.OBJECTIVE_COUNT];
            ZoneState home = _state.Zones[Ids.HomeZoneId];
            bool hq = IsAlive(home, "hq");
            if (hq) f[0] = true;
            int recovered = 0;
            for (int i = 0; i < home.Sites.Count; i++) if (home.Sites[i].State != "Fresh") recovered++;
            if (recovered >= 2) f[1] = true;
            if (_state.Meta.Stats.Hauls >= 1) f[2] = true;
            if (IsAlive(home, "power") && IsAlive(home, "water")) f[3] = true;
            if (IsAlive(home, "barracks") && IsAlive(home, "tower") && _state.Meta.Stats.UnitsTrained >= 1) f[4] = true;
            if (KRestored(home) >= 1) f[5] = true;
            if (_state.Meta.Stats.WavesRepelled >= 1) f[6] = true;
            if (home.State == "Secured") f[7] = true;
            if (HasTech("regional_net") && IsAlive(home, "hub")) f[8] = true;
            _state.Meta.ObjectivesFlags = f;
        }
    }
}

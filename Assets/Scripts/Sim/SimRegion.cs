using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    /// <summary>
    /// Phase 3 regional core (R10a-1; GDD 6.1-6.4, 6.7; TECH_SPEC 4.3/4.4): region graph & opening,
    /// Expedition arrivals (standard / new_region), Task Force Operation completion (TF standard set),
    /// continuous ZAM rebuild timer (C9), regional projects, combine_region acceptance effects,
    /// interdiction daily drift (step B), edge-risk / ambush / escort helpers.
    /// Convoys, motor pool, auto-supply, ambush resolution & route recon planner are R10a-2
    /// (their command stubs in Commands.cs stay as-is).
    /// </summary>
    public partial class RecoverySim
    {
        // ------------------------------------------------------------------ Region tick (TECH_SPEC 4.3 step 4)
        void TickRegions(double t)
        {
            for (int i = 0; i < _state.Regions.Count; i++)
            {
                RegionState reg = _state.Regions[i];
                for (int zslot = 0; zslot < Ids.ZonesPerRegion; zslot++)
                {
                    ZoneState z = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, zslot)];
                    if (z.State == "Expedition")
                    {
                        z.ExpeditionLeft -= DT;
                        if (z.ExpeditionLeft <= 0.0)
                        {
                            z.ExpeditionLeft = 0.0;
                            CompleteExpedition(z);
                            continue;
                        }
                    }
                    else if (z.State == "Operation")
                    {
                        z.OpLeft -= DT;
                        if (z.OpLeft <= 0.0)
                        {
                            z.OpLeft = 0.0;
                            CompleteTaskForceOp(z);
                            continue;
                        }
                    }
                    // C9: delegated rebuild timer counts continuously each tick; completion attempts immediately
                    // when affordable (otherwise Left stays 0 and the daily tick retries + logs the amber alert).
                    if (z.Established && z.Mode != "Direct" && z.RebuildQueue.Count > 0)
                    {
                        RebuildItem item = z.RebuildQueue[0];
                        if (item.Left > 0.0)
                        {
                            item.Left -= DT;
                            if (item.Left < 1e-9) item.Left = 0.0;   // snap float residue (0.5 - 10*0.05) so completion fires exactly
                        }
                        if (item.Left <= 0.0) TryRebuild(z, item, false);
                    }
                }
                // Convoys, motor-pool timers, auto-supply (GDD 6.5; TECH_SPEC step 4)
                TickRegionConvoys(reg, t, _state.Meta.Tick);
                // Regional project timer (C18: progresses per tick by DT; completes at 0)
                if (reg.ActiveProject != null && reg.ActiveProject.Length > 0)
                {
                    reg.ProjectLeft -= DT;
                    if (reg.ProjectLeft <= 0.0) CompleteRegionProject(reg);
                }
            }
        }

        // ------------------------------------------------------------------ Daily tick step B (TECH_SPEC 4.3)
        internal double RegionInterdictionDrift(RegionState reg)
        {
            // GDD 6.6: +0.55 + 0.20*S - 0.30*(corridor_patrols) - 0.20*(corridor_fortification)
            //          - 0.25*(intel_spent_today >= 10) - 0.20*clamp((mean control of Secured - 70)/10, 0, 3)
            //          - 0.10*(security_pact)
            int S = SecuredZones(reg.Id);
            double drift = Balance.Regional.INT_DRIFT_BASE + Balance.Regional.INT_DRIFT_S * S;
            if (HasTech("corridor_patrols")) drift += Balance.Regional.INT_DRIFT_PATROLS;
            if (reg.ProjectsDone.Contains("corridor_fortification")) drift += Balance.Regional.INT_DRIFT_FORT;
            if (reg.IntelSpentToday >= Balance.Regional.INT_DRIFT_INTEL_SPEND - 1e-9) drift += Balance.Regional.INT_DRIFT_INTEL;
            double sum = 0.0; int n = 0;
            for (int z = 0; z < Ids.ZonesPerRegion; z++)
            {
                ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, z)];
                if (zn.State == "Secured") { sum += zn.Control; n++; }
            }
            double meanSec = n > 0 ? sum / n : 0.0;
            double term = (meanSec - Balance.Regional.INT_DRIFT_CONTROL_BASE) / Balance.Regional.INT_DRIFT_CONTROL_DIV;
            term = Num.Clamp(term, 0.0, Balance.Regional.INT_DRIFT_CONTROL_CAP);
            drift += Balance.Regional.INT_DRIFT_CONTROL * term;
            if (HasTech("security_pact")) drift += Balance.Regional.INT_DRIFT_SECURITY_PACT;
            return drift;
        }

        void TickRegionsDaily(double t)
        {
            for (int i = 0; i < _state.Regions.Count; i++)
            {
                RegionState reg = _state.Regions[i];
                double drift = RegionInterdictionDrift(reg);
                reg.Interdiction = Num.Clamp(reg.Interdiction + drift, 0.0, Balance.INTERDICTION_CAP);
                reg.IntelSpentToday = 0.0;
                if (reg.ActiveProject != null && reg.ActiveProject.Length > 0 && reg.ProjectLeft <= 0.0) CompleteRegionProject(reg);
                RefreshRegionFlags(reg);
            }
        }

        // ------------------------------------------------------------------ Helpers
        ZoneState HubZoneOf(RegionState reg)
        {
            if (reg == null || reg.HubZone < 0 || reg.HubZone >= _state.Zones.Count) return null;
            ZoneState hz = _state.Zones[reg.HubZone];
            return IsAlive(hz, "hub") ? hz : null;
        }

        static void PayFrom(ZoneState z, double[] cost)
        {
            for (int k = 0; k < 8; k++) if (cost[k] > 0) z.Stock[k] = Math.Max(0.0, z.Stock[k] - cost[k]);
        }

        /// <summary>First short key in resource key order: "Package short: &lt;key&gt; &lt;have&gt;/&lt;need&gt;." else "".</summary>
        static string FirstShortPackage(double[] stock, double[] cost)
        {
            for (int k = 0; k < 8; k++)
            {
                if (cost[k] > 0 && stock[k] + 1e-9 < cost[k])
                    return Balance.Refusals.PackageShort(Balance.RESOURCE_KEYS[k], Fmt1(stock[k]), Fmt1(cost[k]));
            }
            return "";
        }

        bool CountryProjectActive(ZoneState z, string key)
        {
            if (z == null) return false;
            CountryState co = _state.Countries[Ids.CountryOfZone(z.Id)];
            if (co == null || !co.Combined || co.ProjectsDone == null || !co.ProjectsDone.Contains(key)) return false;
            if (co.CapitalZone < 0) return false;
            return IsAlive(_state.Zones[co.CapitalZone], "natcap");
        }

        // ------------------------------------------------------------------ Expedition / TF arrival
        void DemoteOtherDirectZones(int keepZoneId)
        {
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState other = _state.Zones[i];
                if (other.Id != keepZoneId && other.Mode == "Direct")
                {
                    CollapseZoneToDelegated(other);
                    AddLog("info", other.Name + " delegated to zone autonomy.", other.Id);
                }
            }
        }

        /// <summary>GDD 5.1 standard zone start (home / Expedition / Country Package arrival).</summary>
        void ApplyStandardStart(ZoneState z)
        {
            z.State = "Active";
            z.Established = true;
            for (int i = 0; i < 8; i++) z.Stock[i] = Balance.START_STOCK[i];
            z.Control = Balance.CONTROL_START; z.Stability = Balance.STABILITY_START; z.Threat = Balance.THREAT_START;
            z.Pop = z.PopInit;
            z.ExpeditionLeft = 0.0; z.OpLeft = 0.0; z.TransitKind = "";
            z.KeyRestored = new bool[4];
            z.RebuildQueue.Clear();
            z.Units.Clear(); z.Raiders.Clear(); z.Buildings.Clear();
            for (int i = 0; i < 9; i++) z.Garrison[i] = 0;
            z.Raid = new RaidState();
            z.Raid.Timer = Balance.RAID_GRACE;
            z.AutoHaul = true; z.AutoSupply = false;
            z.Posture = "Balanced";
            z.SecureLatch = "";
            z.NextBuildingId = 1; z.NextUnitId = 1;

            WorldData w = GetWorld(z.Id);
            ZoneLayout layout = w != null ? w.Layout : null;
            int tx, ty;
            FindCampTile(layout, w, out tx, out ty);
            BuildingState camp = new BuildingState();
            camp.Id = z.NextBuildingId++; camp.Type = "camp"; camp.Tx = tx; camp.Ty = ty;
            camp.Built = true; camp.Destroyed = false; camp.BuildLeft = 0;
            camp.Hp = T.Building("camp").Hp;
            z.Buildings.Add(camp);

            double cx = tx + 1.0, cy = ty + 1.0;
            string[] kinds = Balance.START_UNIT_KINDS;
            string[] calls = Balance.START_UNIT_CALLSIGNS;
            for (int i = 0; i < kinds.Length; i++)
            {
                UnitDef ud = T.Unit(kinds[i]);
                double ux, uy;
                FindSpawnNear(w, z, cx, cy, out ux, out uy);
                UnitState u = new UnitState();
                u.Id = z.NextUnitId++;
                u.Kind = kinds[i]; u.Name = ud.Badge + "-" + u.Id + " \"" + calls[i] + "\"";
                u.X = ux; u.Y = uy; u.Hp = ud.Hp; u.HpMax = ud.Hp;
                u.Task = "idle"; u.TargetId = -1; u.GoalX = ux; u.GoalY = uy;
                u.Cargo = new double[8];
                z.Units.Add(u);
            }
        }

        void CompleteExpedition(ZoneState z)
        {
            string kind = z.TransitKind != null ? z.TransitKind : "";
            RegionState reg = _state.Regions[Ids.RegionOfZone(z.Id)];
            z.ExpeditionLeft = 0.0;
            z.TransitKind = "";
            if (kind == "new_region" && reg != null)
            {
                reg.Opened = true;
                // Opening a region: outer zones (1..4) become Unentered (GDD 6.1 / task 1)
                for (int slot = 1; slot < Ids.ZonesPerRegion; slot++)
                {
                    ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, slot)];
                    if (zn.State == "Locked")
                    {
                        zn.State = "Unentered"; zn.Mode = "Delegated"; zn.Established = false;
                    }
                }
            }
            else if (kind == "country" && reg != null)
            {
                // R12a Country Package arrival: Region 0 of the country opens; outer zones of Region 0 become Unentered
                reg.Opened = true;
                for (int slot = 1; slot < Ids.ZonesPerRegion; slot++)
                {
                    ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, slot)];
                    if (zn.State == "Locked")
                    {
                        zn.State = "Unentered"; zn.Mode = "Delegated"; zn.Established = false;
                    }
                }
            }
            // C3 one-Direct-zone rule: demote any existing Direct zone before establishing this one Direct
            DemoteOtherDirectZones(z.Id);
            ApplyStandardStart(z);
            z.Mode = "Direct";
            z.AutoSupply = false;
            if (kind == "new_region") AddLog("signal", "New region opened: " + (reg != null ? reg.Name : "") + " \u2014 " + z.Name + " established.", z.Id);
            else if (kind == "country")
            {
                CountryState co = _state.Countries[Ids.CountryOfZone(z.Id)];
                AddLog("signal", "COUNTRY OPENED \u2014 " + (co != null ? co.Name : "") + ": " + z.Name + " established.", z.Id);
            }
            else AddLog("info", "Expedition arrived at " + z.Name + ": base camp established.", z.Id);
        }

        /// <summary>GDD 6.2 TF standard set: 10 built&amp;alive buildings (tower x2), 4 key nodes restored, stock, garrison, meters.</summary>
        void ApplyTfStandardSet(ZoneState z)
        {
            z.State = "Secured"; z.Mode = "Delegated"; z.Established = true;
            z.AutoSupply = true; z.Posture = "Balanced"; z.SecureLatch = "Secured";
            z.Pop = z.PopInit;
            z.ExpeditionLeft = 0.0; z.OpLeft = 0.0; z.TransitKind = "";
            for (int i = 0; i < 8; i++) z.Stock[i] = Balance.TF_STANDARD_STOCK[i];
            z.Control = Balance.TF_STANDARD_CONTROL; z.Stability = Balance.TF_STANDARD_STABILITY; z.Threat = Balance.TF_STANDARD_THREAT;
            z.Units.Clear(); z.Raiders.Clear(); z.Buildings.Clear(); z.RebuildQueue.Clear();
            z.NextBuildingId = 1;
            for (int i = 0; i < 9; i++) z.Garrison[i] = Balance.TF_STANDARD_GARRISON[i];
            // hq first so the prereq chain + reachability anchor are valid for every later building
            for (int i = 0; i < Balance.TF_STANDARD_BUILDINGS.Length; i++)
            {
                string type = Balance.TF_STANDARD_BUILDINGS[i];
                BuildingDef bd = T.Building(type);
                if (bd == null) continue;
                int tx, ty;
                if (!FindFreeBuildingTile(z, type, out tx, out ty)) continue;
                BuildingState b = new BuildingState();
                b.Id = z.NextBuildingId++; b.Type = type; b.Tx = tx; b.Ty = ty;
                b.Built = true; b.Destroyed = false; b.BuildLeft = 0; b.Hp = bd.Hp;
                z.Buildings.Add(b);
            }
            for (int i = 0; i < 4; i++) z.KeyRestored[i] = true;
            for (int i = 0; i < z.Sites.Count; i++)
                if (z.Sites[i].Key) z.Sites[i].State = "Restored";
            z.Raid = new RaidState();
            z.Raid.Timer = Balance.RAID_GRACE;
        }

        void CompleteTaskForceOp(ZoneState z)
        {
            z.OpLeft = 0.0; z.TransitKind = "";
            ApplyTfStandardSet(z);
            AddLog("signal", "Task Force Operation complete: " + z.Name + " secured under zone autonomy.", z.Id);
        }

        // ------------------------------------------------------------------ Regional projects completion
        void CompleteRegionProject(RegionState reg)
        {
            string key = reg.ActiveProject;
            if (key == null || key.Length == 0) { reg.ProjectLeft = 0.0; return; }
            ProjectDef pd = T.Project(key);
            reg.ActiveProject = "";
            reg.ProjectLeft = 0.0;
            if (!reg.ProjectsDone.Contains(key)) reg.ProjectsDone.Add(key);
            AddLog("info", (pd != null ? pd.Name : key) + " complete.", reg.HubZone >= 0 ? reg.HubZone : -1);
        }

        // ------------------------------------------------------------------ Regional edge / risk helpers (GDD 6.6)
        bool IsNightNow()
        {
            long tk = _state.Meta.Tick;
            int totalMin = Balance.START_TIME_MIN + (int)Math.Floor(tk * DT * Balance.GAME_MIN_PER_SEC + 1e-9);
            int mod = totalMin % Balance.DAY_MIN;
            if (mod < 0) mod += Balance.DAY_MIN;
            return mod < Balance.NIGHT_END_MIN || mod >= Balance.NIGHT_START_MIN;
        }

        static bool HubAdjacentEdge(RegionState reg, int edge)
        {
            if (reg == null || reg.HubZone < 0 || edge < 0 || edge >= Ids.EdgeCount) return false;
            int hz = reg.HubZone;
            int regionBase = reg.Id * Ids.ZonesPerRegion;
            int a = regionBase + Ids.EdgeA[edge];
            int b = regionBase + Ids.EdgeB[edge];
            return a == hz || b == hz;
        }

        static bool HasCorridorFort(RegionState reg)
        {
            return reg != null && reg.ProjectsDone != null && reg.ProjectsDone.Contains("corridor_fortification");
        }

        internal double EdgeRiskCalc(RegionState reg, int edge, bool airlift, bool night)
        {
            if (reg == null || edge < 0 || edge >= Ids.EdgeCount) return 0.0;
            double exposure = Balance.Regional.EdgeExposure(edge);
            double p = exposure * (0.25 + 0.75 * reg.Interdiction / 100.0);
            if (night) p *= Balance.Regional.MOD_NIGHT;
            if (reg.ReconUntil != null && reg.ReconUntil[edge] > Now) p *= Balance.Regional.MOD_RECON;
            if (airlift) p *= Balance.Regional.MOD_AIR;
            if (HasCorridorFort(reg) && HubAdjacentEdge(reg, edge)) p *= Balance.Regional.MOD_FORT;
            return Num.Clamp(p, 0.0, Balance.Regional.P_EDGE_CAP);
        }

        internal double AmbushPowerCalc(RegionState reg, int edge, bool airlift, bool night)
        {
            if (reg == null || edge < 0 || edge >= Ids.EdgeCount) return 0.0;
            int Ttier = RogueTier();
            int S = SecuredZones(reg.Id);
            double a = Balance.Regional.A_BASE + Balance.Regional.A_INT * reg.Interdiction
                + Balance.Regional.A_T * Ttier + Balance.Regional.A_S * S
                + (night ? Balance.Regional.A_NIGHT : 0.0);
            if (HasCorridorFort(reg) && HubAdjacentEdge(reg, edge)) a += Balance.Regional.A_FORT;
            a = Math.Round(a, 0, MidpointRounding.AwayFromZero);
            if (airlift) a = Math.Floor(Balance.Regional.AIR_A_MULT * a);
            return a;
        }

        internal double EscortPowerCalc(RegionState reg, int edge, int[] escorts)
        {
            if (reg == null) return 0.0;
            int n = escorts != null ? escorts.Length : 0;
            double e = n * (Balance.Regional.E_ESCORT + (HasTech("escort_command") ? Balance.Regional.E_ESCORT_COMMAND_BONUS : 0.0));
            if (HasTech("corridor_patrols") && HubAdjacentEdge(reg, edge)) e += Balance.Regional.E_PATROLS;
            if (edge >= 0 && edge < Ids.EdgeCount && reg.ReconUntil != null && reg.ReconUntil[edge] > Now) e += Balance.Regional.E_RECON;
            // GDD 7.4 blackout: RRG air cover unusable in the target region
            if (reg.AirCoverUntil > Now && !RegionUnderBlackout(reg.Id)) e += Balance.Regional.E_AIR_COVER;
            return e;
        }
    }
}

using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    public class ConvoyRequest
    {
        public int RegionId, Origin, Dest;
        public int[] Path;
        public double[] Cargo = new double[8];
        public int[] TransportIds;
        public int[] EscortIds = new int[0];
        public double DepartAt;
        public bool AutoRoute;
    }

    public class ConvoyPlan
    {
        public bool ok;
        public List<string> errors = new List<string>();
        public int[] path = new int[0];
        public double[] pEdge = new double[8];
        public double fuel, etaSecs, ePower, aEst;
        public bool aExact;
        public string verdict = "N/A";
        public bool slotsOk, cargoOk;
    }

    // Public command surface (TECH_SPEC 4.4). Local commands are fully executed in Phase 2; regional /
    // national / global commands validate input and follow the stub rule ("Phase N feature.").
    public partial class RecoverySim
    {
        // ================================================================== Order helpers
        bool ResolveOrderZone(int[] unitIds, out ZoneState z, out List<UnitState> units)
        {
            z = null; units = new List<UnitState>();
            if (unitIds == null || unitIds.Length == 0) return false;
            int first = unitIds[0];
            ZoneState owner = null;
            for (int i = 0; i < _state.Zones.Count && owner == null; i++)
            {
                ZoneState zn = _state.Zones[i];
                if (zn.Mode != "Direct") continue;
                for (int u = 0; u < zn.Units.Count; u++) if (zn.Units[u].Id == first) { owner = zn; break; }
            }
            if (owner == null)
            {
                // unit may exist in a non-direct zone -> resolve zone for the refusal
                for (int i = 0; i < _state.Zones.Count && owner == null; i++)
                {
                    ZoneState zn = _state.Zones[i];
                    for (int u = 0; u < zn.Units.Count; u++) if (zn.Units[u].Id == first) { owner = zn; break; }
                }
                if (owner == null) return false;
                return Refuse("Zone is not under direct command.", owner.Id);
            }
            if (owner.Mode != "Direct" || !owner.Established) return Refuse("Zone is not under direct command.", owner.Id);
            for (int i = 0; i < unitIds.Length; i++)
            {
                UnitState u = FindUnit(owner, unitIds[i]);
                if (u == null || u.Hp <= 0) return false;
                units.Add(u);
            }
            z = owner;
            return true;
        }

        static List<UnitState> SortedById(List<UnitState> units)
        {
            List<UnitState> list = new List<UnitState>(units);
            list.Sort(delegate(UnitState a, UnitState b) { return a.Id.CompareTo(b.Id); });
            return list;
        }

        // ================================================================== Local commands (Phase 2)
        public bool IssueMove(int[] unitIds, double x, double y)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            double[] ring = new double[] { 0, 0, 0.8, 0, -0.8, 0, 0, 0.8, 0, -0.8, 0.8, 0.8, -0.8, 0.8, 0.8, -0.8, -0.8, -0.8 };
            List<UnitState> sorted = SortedById(units);
            for (int i = 0; i < sorted.Count; i++)
            {
                UnitState u = sorted[i];
                UnitDef def = T.Unit(u.Kind);
                double ox = 0, oy = 0;
                if (i < 9) { ox = ring[i * 2]; oy = ring[i * 2 + 1]; }
                double gx = Num.Clamp(x + ox, 0.5, 95.5), gy = Num.Clamp(y + oy, 0.5, 95.5);
                if (def != null && !def.Flying)
                {
                    double sx, sy;
                    SnapToWalkable(z, gx, gy, out sx, out sy);
                    gx = sx; gy = sy;
                }
                u.Task = "move"; u.TargetId = -1; u.GoalX = gx; u.GoalY = gy; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
            }
            return true;
        }

        public bool IssueAttack(int[] unitIds, int raiderId)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            RaiderState r = FindRaider(z, raiderId);
            if (r == null || r.Hp <= 0) return false;
            bool any = false;
            for (int i = 0; i < units.Count; i++)
            {
                UnitState u = units[i];
                if (u.Kind != "sec" && u.Kind != "apc" && u.Kind != "ifv" && u.Kind != "hel") continue;
                u.Task = "attack"; u.TargetId = raiderId; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false; u.GoalX = r.X; u.GoalY = r.Y;
                any = true;
            }
            return any;
        }

        public bool IssueRecover(int[] unitIds, int siteId)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            SiteState s = FindSite(z, siteId);
            if (s == null) return false;
            List<UnitState> elig = new List<UnitState>();
            for (int i = 0; i < units.Count; i++) if (units[i].Kind == "eng" || units[i].Kind == "rig") elig.Add(units[i]);
            if (elig.Count == 0) return false;
            if (s.State != "Fresh") return Refuse("Already recovered.", z.Id);
            for (int i = 0; i < elig.Count; i++)
            {
                UnitState u = elig[i];
                u.Task = "recover"; u.TargetId = s.Id; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
                u.GoalX = s.Tx + 1.0; u.GoalY = s.Ty + 1.0;
            }
            return true;
        }

        public bool IssueRestore(int[] unitIds, int siteId)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            SiteState s = FindSite(z, siteId);
            if (s == null || !s.Key) return false;
            List<UnitState> elig = new List<UnitState>();
            for (int i = 0; i < units.Count; i++) if (units[i].Kind == "eng") elig.Add(units[i]);
            if (elig.Count == 0) return false;
            if (s.State == "Restored") return Refuse("Already restored.", z.Id);
            if (s.State != "Recovered") return Refuse("Site is not recovered yet.", z.Id);
            Balance.Sites.KeySiteDef kd = T.KeyPoi(s.Kind);
            if (!CanAffordStock(z.Stock, kd.RestoreCost)) return Refuse("Not enough resources.", z.Id);
            for (int i = 0; i < 8; i++) if (kd.RestoreCost[i] > 0) z.Stock[i] = Math.Max(0.0, z.Stock[i] - kd.RestoreCost[i]);
            for (int i = 0; i < elig.Count; i++)
            {
                UnitState u = elig[i];
                u.Task = "restore"; u.TargetId = s.Id; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
                u.GoalX = s.Tx + 1.0; u.GoalY = s.Ty + 1.0;
            }
            return true;
        }

        public bool IssueHaul(int[] unitIds, int siteId)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            SiteState s = FindSite(z, siteId);
            if (s == null) return false;
            if (CacheTotal(s) <= 1e-9) return Refuse("Cache is empty.", z.Id);
            bool any = false;
            for (int i = 0; i < units.Count; i++)
            {
                UnitState u = units[i];
                if (T.CarryOf(u.Kind, HasTech("air_logistics")) <= 0) continue;
                u.Task = "haul"; u.TargetId = s.Id; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
                u.GoalX = s.Tx + 1.0; u.GoalY = s.Ty + 1.0;
                any = true;
            }
            return any;
        }

        public bool IssueDeliver(int[] unitIds, int buildingId)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            BuildingState b = FindBuilding(z, buildingId);
            if (b == null || !b.Built || b.Destroyed || !IsDeliveryBuilding(b.Type)) return false;
            bool any = false;
            for (int i = 0; i < units.Count; i++)
            {
                UnitState u = units[i];
                if (T.CarryOf(u.Kind, HasTech("air_logistics")) <= 0) continue;
                u.Task = "deliver"; u.TargetId = buildingId; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
                u.GoalX = b.Tx + 1.0; u.GoalY = b.Ty + 1.0;
                any = true;
            }
            return any;
        }

        public bool IssueRepair(int[] unitIds, int buildingId)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            BuildingState b = FindBuilding(z, buildingId);
            if (b == null || b.Destroyed || !b.Built) return false;
            BuildingDef bd = T.Building(b.Type);
            if (bd == null || b.Hp >= bd.Hp - 1e-9) return false;
            List<UnitState> elig = new List<UnitState>();
            for (int i = 0; i < units.Count; i++) if (units[i].Kind == "eng") elig.Add(units[i]);
            if (elig.Count == 0) return false;
            if (z.Stock[T.MATS] <= 1e-9) return Refuse("Not enough resources.", z.Id);
            for (int i = 0; i < elig.Count; i++)
            {
                UnitState u = elig[i];
                u.Task = "repair"; u.TargetId = buildingId; u.WorkLeft = 0; u.RecipeKey = "";
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
                u.GoalX = b.Tx + 1.0; u.GoalY = b.Ty + 1.0;
            }
            return true;
        }

        public bool IssueRecipe(int unitId, string recipeKey)
        {
            RecipeDef rcp = T.Recipe(recipeKey);
            if (rcp == null) return false;
            ZoneState z = null; UnitState unit = null;
            for (int i = 0; i < _state.Zones.Count && z == null; i++)
            {
                ZoneState zn = _state.Zones[i];
                if (zn.Mode != "Direct") continue;
                UnitState u = FindUnit(zn, unitId);
                if (u != null && u.Hp > 0) { z = zn; unit = u; }
            }
            if (z == null || unit == null) return false;
            if (unit.Kind != "eng" || unit.Task != "idle") return Refuse("No idle engineer team.", z.Id);
            if (!IsAlive(z, "workshop")) return Refuse("Requires built Workshop & Fabricator.", z.Id);
            if (PowerEffOf(z) <= 0.0) return Refuse("Workshop has no power.", z.Id);
            if (!CanAffordStock(z.Stock, rcp.Inputs)) return Refuse("Not enough resources.", z.Id);
            for (int i = 0; i < 8; i++) if (rcp.Inputs[i] > 0) z.Stock[i] = Math.Max(0.0, z.Stock[i] - rcp.Inputs[i]);
            unit.Task = "craft"; unit.RecipeKey = recipeKey; unit.TargetId = -1; unit.WorkLeft = 0;
            unit.Path = null; unit.PathIdx = 0; unit.HasLastPath = false;
            BuildingState ws = FirstAlive(z, "workshop");
            unit.GoalX = ws.Tx + 1.0; unit.GoalY = ws.Ty + 1.0;
            return true;
        }

        public bool IssueStop(int[] unitIds)
        {
            ZoneState z; List<UnitState> units;
            if (!ResolveOrderZone(unitIds, out z, out units)) return false;
            for (int i = 0; i < units.Count; i++) IdleUnit(units[i]);
            return true;
        }

        // ================================================================== Building placement (GDD 5.2, TECH_SPEC 4.4)
        /// <summary>Returns "" when placement is valid, else the exact refusal reason (in GDD validation order).</summary>
        string PlaceReason(ZoneState z, string type, int tx, int ty, bool includeCost, bool includeZoneMode)
        {
            if (z == null) return "Target zone is not reachable.";
            if (includeZoneMode && (z.Mode != "Direct" || !z.Established)) return "Zone is not under direct command.";
            BuildingDef def = T.Building(type);
            if (def == null) return "Unknown building.";
            if (!def.Buildable) return "Not buildable.";
            // 1. tech
            if (def.PrereqTech != null && def.PrereqTech.Length > 0 && !HasTech(def.PrereqTech))
            {
                TechDef td = T.Tech(def.PrereqTech);
                return "Requires tech: " + (td != null ? td.Name : def.PrereqTech) + ".";
            }
            // 2. prereq buildings
            if (def.PrereqBuildings != null)
            {
                for (int i = 0; i < def.PrereqBuildings.Length; i++)
                {
                    string pk = def.PrereqBuildings[i];
                    if (!IsAlive(z, pk))
                    {
                        BuildingDef pd = T.Building(pk);
                        return "Requires built " + (pd != null ? pd.Name : pk) + ".";
                    }
                }
            }
            // 3. unique / per-zone max / hub-per-region / natcap-per-country
            if (type == "hub")
            {
                RegionState reg = _state.Regions[Ids.RegionOfZone(z.Id)];
                for (int zz = 0; zz < Ids.ZonesPerRegion; zz++)
                {
                    ZoneState other = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, zz)];
                    if (other.Id == z.Id) continue;
                    for (int b = 0; b < other.Buildings.Count; b++)
                    {
                        BuildingState bs = other.Buildings[b];
                        if (bs.Type == "hub" && !bs.Destroyed && bs.Built) return "Another hub exists in this region.";
                    }
                }
            }
            if (type == "natcap")
            {
                if (!_state.Countries[Ids.CountryOfZone(z.Id)].Combined) return "Requires a combined country.";
                int rid = Ids.CountryOfZone(z.Id);
                for (int zz = 0; zz < 15; zz++)
                {
                    ZoneState other = _state.Zones[rid * 15 + zz];
                    if (other.Id == z.Id) continue;
                    for (int b = 0; b < other.Buildings.Count; b++)
                    {
                        BuildingState bs = other.Buildings[b];
                        if (bs.Type == "natcap" && !bs.Destroyed && bs.Built) return "Unique building already exists.";
                    }
                }
            }
            int existing = 0;
            for (int b = 0; b < z.Buildings.Count; b++)
            {
                BuildingState bs = z.Buildings[b];
                if (bs.Type == type && !bs.Destroyed) existing++;
            }
            if (existing >= def.MaxPerZone) return "Unique building already exists.";
            // 4. Secured requirement for natcap
            if (type == "natcap" && z.State != "Secured") return "Requires a Secured zone.";

            // 5. buildability (ordered checks)
            if (tx < 1 || ty < 1 || tx + 1 > 94 || ty + 1 > 94) return "Outside the map.";
            WorldData w = GetWorld(z.Id);
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                    if (w.TerrainAt(tx + dx, ty + dy) == (int)TerrainKind.Water) return "Blocked by water.";
            // core pad (13 x 11 around CoreX/CoreY: x in [CoreX-6..CoreX+6], y in [CoreY-5..CoreY+5])
            if (w.Layout != null)
            {
                int coreX = w.Layout.CoreX, coreY = w.Layout.CoreY;
                for (int dy = 0; dy < 2; dy++)
                {
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int x = tx + dx, y = ty + dy;
                        if (x >= coreX - 6 && x <= coreX + 6 && y >= coreY - 5 && y <= coreY + 5) return "Blocked by the core pad.";
                    }
                }
            }
            // building overlap (non-destroyed)
            for (int b = 0; b < z.Buildings.Count; b++)
            {
                BuildingState bs = z.Buildings[b];
                if (bs.Destroyed) continue;
                if (Overlap2x2(tx, ty, bs.Tx, bs.Ty)) return "Blocked by a building.";
            }
            // site / POI footprints (any state)
            for (int s = 0; s < z.Sites.Count; s++)
            {
                SiteState st = z.Sites[s];
                if (Overlap2x2(tx, ty, st.Tx, st.Ty)) return "Blocked by a site.";
            }
            // unit inside footprint expanded by 0.35
            for (int u = 0; u < z.Units.Count; u++)
            {
                UnitState us = z.Units[u];
                if (us.Hp <= 0) continue;
                if (us.X > tx - 0.35 && us.X < tx + 2.0 + 0.35 && us.Y > ty - 0.35 && us.Y < ty + 2.0 + 0.35) return "A unit is in the way.";
            }
            for (int r = 0; r < z.Raiders.Count; r++)
            {
                RaiderState rs = z.Raiders[r];
                if (rs.Hp <= 0) continue;
                if (rs.X > tx - 0.35 && rs.X < tx + 2.0 + 0.35 && rs.Y > ty - 0.35 && rs.Y < ty + 2.0 + 0.35) return "A unit is in the way.";
            }
            // access tile (ring 1-2 around footprint): non-Water, non-building
            bool access = false;
            List<int> accessTiles = new List<int>();
            for (int y = ty - 2; y <= ty + 3 && !access; y++)
            {
                for (int x = tx - 2; x <= tx + 3; x++)
                {
                    if (x >= tx && x <= tx + 1 && y >= ty && y <= ty + 1) continue;
                    int ddx = x < tx ? tx - x : (x > tx + 1 ? x - (tx + 1) : 0);
                    int ddy = y < ty ? ty - y : (y > ty + 1 ? y - (ty + 1) : 0);
                    int ring = Math.Max(ddx, ddy);
                    if (ring < 1 || ring > 2) continue;
                    if (x < 0 || y < 0 || x >= T.MAP || y >= T.MAP) continue;
                    if (w.TerrainAt(x, y) == (int)TerrainKind.Water) continue;
                    bool inBuilding = false;
                    for (int b = 0; b < z.Buildings.Count; b++)
                    {
                        BuildingState bs = z.Buildings[b];
                        if (bs.Destroyed) continue;
                        if (x >= bs.Tx && x <= bs.Tx + 1 && y >= bs.Ty && y <= bs.Ty + 1) { inBuilding = true; break; }
                    }
                    if (inBuilding) continue;
                    access = true;
                    accessTiles.Add(y * T.MAP + x);
                }
            }
            if (!access) return "No access tile.";
            // access tile reachable by 4-neighbour BFS from HQ (else Camp, else zone_centre tile)
            bool[] reach = ReachableSet(z, w);
            bool anyReach = false;
            for (int i = 0; i < accessTiles.Count; i++) if (reach[accessTiles[i]]) { anyReach = true; break; }
            if (!anyReach) return "No path to the site.";
            // 6. cost
            if (includeCost && !CanAffordStock(z.Stock, def.Cost)) return "Not enough resources.";
            return "";
        }

        static bool Overlap2x2(int ax, int ay, int bx, int by)
        {
            return ax < bx + 2 && ax + 2 > bx && ay < by + 2 && ay + 2 > by;
        }

        /// <summary>Walkable tiles reachable by 4-neighbour BFS from HQ (else Camp, else zone centre tile).</summary>
        bool[] ReachableSet(ZoneState z, WorldData w)
        {
            bool[] seen = new bool[T.MAP * T.MAP];
            int[] queue = new int[T.MAP * T.MAP];
            int qh = 0, qt = 0;
            // anchor: built&alive HQ footprint; seed = walkable ring-1 tiles around it
            BuildingState anchor = FirstAlive(z, "hq");
            if (anchor == null) anchor = FirstAlive(z, "camp");
            if (anchor != null)
            {
                for (int y = anchor.Ty - 1; y <= anchor.Ty + 2; y++)
                {
                    for (int x = anchor.Tx - 1; x <= anchor.Tx + 2; x++)
                    {
                        if (x >= anchor.Tx && x <= anchor.Tx + 1 && y >= anchor.Ty && y <= anchor.Ty + 1) continue;
                        if (!IsWalkableTileIn(w, z, x, y)) continue;
                        int idx = y * T.MAP + x;
                        if (!seen[idx]) { seen[idx] = true; queue[qt++] = idx; }
                    }
                }
            }
            if (qt == 0)
            {
                int cx = w.Layout != null ? w.Layout.CoreX : 48, cy = w.Layout != null ? w.Layout.CoreY : 48;
                int bestX = cx, bestY = cy; bool found = false;
                for (int ring = 0; ring <= 8 && !found; ring++)
                {
                    for (int dy = -ring; dy <= ring && !found; dy++)
                    {
                        for (int dx = -ring; dx <= ring; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                            int x = cx + dx, y = cy + dy;
                            if (!IsWalkableTileIn(w, z, x, y)) continue;
                            bestX = x; bestY = y; found = true; break;
                        }
                    }
                }
                int idx = bestY * T.MAP + bestX;
                seen[idx] = true; queue[qt++] = idx;
            }
            int[] ddx = new int[] { 1, 0, -1, 0 };
            int[] ddy = new int[] { 0, 1, 0, -1 };
            while (qh < qt)
            {
                int cur = queue[qh++];
                int cx = cur % T.MAP, cy = cur / T.MAP;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + ddx[k], ny = cy + ddy[k];
                    if (!IsWalkableTileIn(w, z, nx, ny)) continue;
                    int ni = ny * T.MAP + nx;
                    if (seen[ni]) continue;
                    seen[ni] = true; queue[qt++] = ni;
                }
            }
            return seen;
        }

        bool FindFreeBuildingTile(ZoneState z, string type, out int tx, out int ty)
        {
            tx = -1; ty = -1;
            WorldData w = GetWorld(z.Id);
            int cx = w.Layout != null ? w.Layout.CoreX : 48, cy = w.Layout != null ? w.Layout.CoreY : 48;
            // search around the HQ / camp area outward
            for (int ring = 0; ring <= 30; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int x = cx - 1 + dx, y = cy - 1 + dy;
                        if (PlaceReason(z, type, x, y, false, false) == "") { tx = x; ty = y; return true; }
                    }
                }
            }
            return false;
        }

        public int PlaceBuilding(int zoneId, string type, int tx, int ty)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return -1;
            ZoneState z = _state.Zones[zi];
            if (z.Mode != "Direct" || !z.Established) { Refuse("Zone is not under direct command.", z.Id); return -1; }
            string reason = PlaceReason(z, type, tx, ty, true, true);
            if (reason.Length > 0) { Refuse(reason, z.Id); return -1; }
            BuildingDef def = T.Building(type);
            for (int i = 0; i < 8; i++) if (def.Cost[i] > 0) z.Stock[i] = Math.Max(0.0, z.Stock[i] - def.Cost[i]);
            BuildingState b = new BuildingState();
            b.Id = z.NextBuildingId++;
            b.Type = type; b.Tx = tx; b.Ty = ty;
            b.Built = false; b.Destroyed = false; b.BuildLeft = def.BuildSecs; b.Hp = def.Hp;
            z.Buildings.Add(b);
            AddLog("info", "Placed " + def.Name + " site.", z.Id);
            EnsureBuilders(z);
            return b.Id;
        }

        public bool CanPlace(int zoneId, string type, int tx, int ty, out string reason)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) { reason = "Target zone is not reachable."; return false; }
            reason = PlaceReason(_state.Zones[zi], type, tx, ty, true, true);
            return reason.Length == 0;
        }

        public string BuildDisabledReason(int zoneId, string type)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return "Target zone is not reachable.";
            ZoneState z = _state.Zones[zi];
            if (z.Mode != "Direct" || !z.Established) return "Zone is not under direct command.";
            BuildingDef def = T.Building(type);
            if (def == null) return "Unknown building.";
            if (!def.Buildable) return "Not buildable.";
            if (def.PrereqTech != null && def.PrereqTech.Length > 0 && !HasTech(def.PrereqTech))
            {
                TechDef td = T.Tech(def.PrereqTech);
                return "Requires tech: " + (td != null ? td.Name : def.PrereqTech) + ".";
            }
            if (def.PrereqBuildings != null)
            {
                for (int i = 0; i < def.PrereqBuildings.Length; i++)
                {
                    string pk = def.PrereqBuildings[i];
                    if (!IsAlive(z, pk))
                    {
                        BuildingDef pd = T.Building(pk);
                        return "Requires built " + (pd != null ? pd.Name : pk) + ".";
                    }
                }
            }
            if (type == "hub")
            {
                RegionState reg = _state.Regions[Ids.RegionOfZone(z.Id)];
                for (int zz = 0; zz < Ids.ZonesPerRegion; zz++)
                {
                    ZoneState other = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, zz)];
                    if (other.Id == z.Id) continue;
                    for (int b = 0; b < other.Buildings.Count; b++)
                    {
                        BuildingState bs = other.Buildings[b];
                        if (bs.Type == "hub" && !bs.Destroyed && bs.Built) return "Another hub exists in this region.";
                    }
                }
            }
            if (type == "natcap")
            {
                if (!_state.Countries[Ids.CountryOfZone(z.Id)].Combined) return "Requires a combined country.";
                int rid = Ids.CountryOfZone(z.Id);
                for (int zz = 0; zz < 15; zz++)
                {
                    ZoneState other = _state.Zones[rid * 15 + zz];
                    if (other.Id == z.Id) continue;
                    for (int b = 0; b < other.Buildings.Count; b++)
                    {
                        BuildingState bs = other.Buildings[b];
                        if (bs.Type == "natcap" && !bs.Destroyed && bs.Built) return "Unique building already exists.";
                    }
                }
            }
            int existing = 0;
            for (int b = 0; b < z.Buildings.Count; b++) { BuildingState bs = z.Buildings[b]; if (bs.Type == type && !bs.Destroyed) existing++; }
            if (existing >= def.MaxPerZone) return "Unique building already exists.";
            if (type == "natcap" && z.State != "Secured") return "Requires a Secured zone.";
            if (!CanAffordStock(z.Stock, def.Cost)) return "Not enough resources.";
            return "";
        }

        // ================================================================== Training (GDD 5.3)
        string TrainReason(ZoneState z, string unitKind, bool includeZoneMode)
        {
            if (z == null) return "Target zone is not reachable.";
            if (includeZoneMode && (z.Mode != "Direct" || !z.Established)) return "Zone is not under direct command.";
            UnitDef ud = T.Unit(unitKind);
            if (ud == null) return "Unknown unit.";
            if (ud.PrereqTech != null && ud.PrereqTech.Length > 0 && !HasTech(ud.PrereqTech))
            {
                TechDef td = T.Tech(ud.PrereqTech);
                return "Requires tech: " + (td != null ? td.Name : ud.PrereqTech) + ".";
            }
            if (ud.PrereqBuilding != null && ud.PrereqBuilding.Length > 0 && !IsAlive(z, ud.PrereqBuilding))
            {
                BuildingDef pd = T.Building(ud.PrereqBuilding);
                return "Requires built " + (pd != null ? pd.Name : ud.PrereqBuilding) + ".";
            }
            BuildingState tb = FirstAlive(z, ud.TrainBuilding);
            if (tb == null)
            {
                BuildingDef pd = T.Building(ud.TrainBuilding);
                return "Requires built " + (pd != null ? pd.Name : ud.TrainBuilding) + ".";
            }
            if (tb.TrainLeft > 0 && tb.TrainKind != null && tb.TrainKind.Length > 0) return "Training in progress.";
            if (!CanAffordStock(z.Stock, ud.Cost)) return "Not enough resources.";
            return "";
        }

        public bool TrainUnit(int zoneId, string unitKind)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            ZoneState z = _state.Zones[zi];
            if (z.Mode != "Direct" || !z.Established) return Refuse("Zone is not under direct command.", z.Id);
            string reason = TrainReason(z, unitKind, true);
            if (reason.Length > 0) return Refuse(reason, z.Id);
            UnitDef ud = T.Unit(unitKind);
            BuildingState tb = FirstAlive(z, ud.TrainBuilding);
            for (int i = 0; i < 8; i++) if (ud.Cost[i] > 0) z.Stock[i] = Math.Max(0.0, z.Stock[i] - ud.Cost[i]);
            tb.TrainKind = unitKind; tb.TrainLeft = ud.TrainSecs;
            return true;
        }

        public string TrainDisabledReason(int zoneId, string unitKind)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return "Target zone is not reachable.";
            return TrainReason(_state.Zones[zi], unitKind, true);
        }

        // ================================================================== Research (GDD 3.1, C10)
        struct PayPool { public double[] Stock; public int ZoneIndex; public int CountryIndex; }

        string ResearchReason(string techKey, int payerId, out PayPool pool)
        {
            pool = new PayPool(); pool.ZoneIndex = -1; pool.CountryIndex = -1;
            TechDef td = T.Tech(techKey);
            if (td == null) return "Unknown tech.";
            if (HasTech(techKey)) return "Already researched.";
            TechState ts = _state.Techs;
            if (ts.Active != null && ts.Active.Length > 0) return "Research in progress.";
            // prereq tech
            if (td.PrereqTech != null && td.PrereqTech.Length > 0 && !HasTech(td.PrereqTech))
            {
                TechDef pt = T.Tech(td.PrereqTech);
                return "Requires tech: " + (pt != null ? pt.Name : td.PrereqTech) + ".";
            }
            int L = _state.Meta.CommandLevel;
            // tier gates (Balance.TechDef.PrereqLevel = minimum command level L; GDD 3.1)
            if (td.PrereqLevel >= 0 && L < td.PrereqLevel) return "Requires L >= " + td.PrereqLevel + ".";
            if (td.Tier == 1)
            {
                int zoneId = payerId >= 0 ? payerId : _state.Meta.FocusZone;
                int zi = FindZoneIndex(zoneId);
                if (zi < 0) return "Target zone is not reachable.";
                ZoneState z = _state.Zones[zi];
                if (z.Mode != "Direct" || !z.Established)
                {
                    // C10: default = focused Direct zone; fall back to the current Direct zone if focus is elsewhere
                    int dz0 = payerId >= 0 ? -1 : DirectZoneId();
                    if (dz0 < 0) return "Zone is not under direct command.";
                    zi = dz0; z = _state.Zones[zi];
                }
                pool.ZoneIndex = zi; pool.Stock = z.Stock;
            }
            else if (td.Tier == 2)
            {
                if (td.Key == "regional_net")
                {
                    // prerequisite: a built, powered Comms & Radar in a Secured zone (GDD 3.1 / 6.7)
                    bool ok = false;
                    for (int i = 0; i < _state.Zones.Count && !ok; i++)
                    {
                        ZoneState zn = _state.Zones[i];
                        if (zn.State != "Secured") continue;
                        if (IsAlive(zn, "comms") && PowerEffOf(zn) > 0) ok = true;
                    }
                    if (!ok) return "Requires a powered Comms & Radar in a Secured zone.";
                }
                int regionId;
                if (payerId >= 0) regionId = payerId;
                else
                {
                    // C10: default = region of focused Direct zone if combined with hub, else lowest-id combined region with hub_zone >= 0
                    int frid = Ids.RegionOfZone(Num.ClampInt(_state.Meta.FocusZone, 0, Ids.ZoneCount - 1));
                    RegionState freg = _state.Regions[frid];
                    if (freg.Combined && freg.HubZone >= 0) regionId = frid;
                    else
                    {
                        regionId = -1;
                        for (int i = 0; i < _state.Regions.Count; i++)
                        {
                            RegionState rr = _state.Regions[i];
                            if (rr.Combined && rr.HubZone >= 0) { regionId = i; break; }
                        }
                        if (regionId < 0) regionId = frid;
                    }
                }
                if (regionId < 0 || regionId >= Ids.RegionCount) return "Target zone is not reachable.";
                RegionState reg = _state.Regions[regionId];
                int poolZone;
                if (reg.Combined && reg.HubZone >= 0) poolZone = reg.HubZone;
                else if (td.Key == "regional_net")
                {
                    // pre-Hub ordering (MVP flow): paid from the Direct zone of that region (or the zone with a built Hub)
                    poolZone = -1;
                    if (reg.HubZone >= 0) poolZone = reg.HubZone;
                    else
                    {
                        int dz = DirectZoneId();
                        if (dz >= 0 && Ids.RegionOfZone(dz) == regionId) poolZone = dz;
                        else if (reg.Opened) poolZone = Ids.ZoneIdOfRegionSlot(regionId, 0);
                    }
                    if (poolZone < 0) return "Target zone is not reachable.";
                }
                else return "Requires Regional Command.";
                pool.ZoneIndex = poolZone; pool.Stock = _state.Zones[poolZone].Stock;
            }
            else if (td.Tier == 3)
            {
                int focusCountry = Ids.CountryOfZone(Num.ClampInt(_state.Meta.FocusZone, 0, Ids.ZoneCount - 1));
                int countryId = payerId >= 0 ? payerId : focusCountry;
                if (countryId < 0 || countryId >= Ids.CountryCount) countryId = Ids.HomeCountry;
                bool anyPost = false;
                for (int i = 0; i < _state.Countries.Count; i++) if (CountryNationalPostAlive(_state.Countries[i])) { anyPost = true; break; }
                if (!anyPost)
                {
                    // Lead bootstrap ruling (R11a): before any natcap exists, T3 research pays from the hub-zone stock
                    // of a combined region in the focus country (largest goods total, ties lowest region id).
                    int bestZone = -1; double bestTot = -1.0;
                    for (int r = 0; r < Ids.RegionsPerCountry; r++)
                    {
                        int rid = countryId * Ids.RegionsPerCountry + r;
                        RegionState rr = _state.Regions[rid];
                        if (rr == null || !rr.Combined || rr.HubZone < 0) continue;
                        if (!IsAlive(_state.Zones[rr.HubZone], "hub")) continue;
                        double tot = GoodsTotal(_state.Zones[rr.HubZone].Stock);
                        if (tot > bestTot + 1e-12) { bestTot = tot; bestZone = rr.HubZone; }
                    }
                    if (bestZone < 0) return "No National Command Post.";
                    pool.ZoneIndex = bestZone; pool.CountryIndex = countryId; pool.Stock = _state.Zones[bestZone].Stock;
                }
                else
                {
                    CountryState co = _state.Countries[countryId];
                    if ((!co.Combined || !CountryNationalPostAlive(co)) && payerId < 0)
                    {
                        // C10 default: country of focused zone if combined with natcap, else lowest-id combined country with natcap
                        for (int i = 0; i < _state.Countries.Count; i++)
                        {
                            CountryState c2 = _state.Countries[i];
                            if (c2.Combined && CountryNationalPostAlive(c2)) { countryId = i; co = c2; break; }
                        }
                    }
                    if (!co.Combined || !CountryNationalPostAlive(co)) return "No National Command Post.";
                    pool.CountryIndex = countryId; pool.Stock = _state.Zones[co.CapitalZone].Stock;
                }
            }
            else
            {
                // T4/T5: payerId ignored -> combined country's national stockpile with the largest total goods
                int best = -1; double bestTotal = -1;
                for (int i = 0; i < _state.Countries.Count; i++)
                {
                    CountryState co = _state.Countries[i];
                    if (!co.Combined || !CountryNationalPostAlive(co)) continue;
                    double t = GoodsTotal(_state.Zones[co.CapitalZone].Stock);
                    if (t > bestTotal + 1e-12) { bestTotal = t; best = i; }
                }
                if (best < 0) return "No National Command Post.";
                pool.CountryIndex = best; pool.Stock = _state.Zones[_state.Countries[best].CapitalZone].Stock;
            }
            // cost check: report the first short key in resource key order ("Not enough parts (12/20).")
            for (int k = 0; k < 8; k++)
            {
                if (td.Cost[k] > 0 && pool.Stock[k] + 1e-9 < td.Cost[k])
                {
                    return "Not enough " + Balance.RESOURCE_KEYS[k] + " (" + Fmt1(pool.Stock[k]) + "/" + Fmt1(td.Cost[k]) + ").";
                }
            }
            return "";
        }

        public bool Research(string techKey, int payerId = -1)
        {
            PayPool pool;
            string reason = ResearchReason(techKey, payerId, out pool);
            if (reason.Length > 0)
            {
                if (reason == "Research in progress." || reason == "Not enough resources.") return Refuse(reason, -1);
                if (reason.StartsWith("Not enough ", StringComparison.Ordinal)) return Refuse("Not enough resources.", -1);
                return Refuse(reason, -1);
            }
            TechDef td = T.Tech(techKey);
            for (int k = 0; k < 8; k++) if (td.Cost[k] > 0) pool.Stock[k] = Math.Max(0.0, pool.Stock[k] - td.Cost[k]);
            TechState ts = _state.Techs;
            ts.Active = techKey; ts.Left = td.Secs;
            ts.PayingZone = pool.ZoneIndex; ts.PayingCountry = pool.CountryIndex;
            AddLog("info", "Research started: " + td.Name + ".", pool.ZoneIndex >= 0 ? _state.Zones[pool.ZoneIndex].Id : -1);
            return true;
        }

        public string ResearchDisabledReason(string techKey, int payerId = -1)
        {
            PayPool pool;
            return ResearchReason(techKey, payerId, out pool);
        }

        // ================================================================== Events (GDD 5.7)
        public bool ResolveEvent(int zoneId, int choice)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            if (choice != 0 && choice != 1) return false;
            ZoneState z = _state.Zones[zi];
            int mi = -1;
            for (int i = 0; i < _state.Modals.Count; i++)
            {
                ModalState m = _state.Modals[i];
                if (m.Kind == "event" && m.ZoneId == zoneId) { mi = i; break; }
            }
            if (mi < 0) return false;
            ModalState modal = _state.Modals[mi];
            int k = modal.K;
            if (k < 0 || k >= T.EVENT_KINDS) return false;
            // Data-driven choice resolution from Balance.Events (GDD 5.7): Require0/Delta0/Delta1, pop/stab/threat deltas,
            // ShortLog0 on a failed choice-0 requirement, BonusTech/BonusResIdx/BonusAmt (rainfall + water_purification).
            EventDef ev = Balance.Events.Get(k);
            if (ev == null) return false;
            double goodsCap, persCap; CapOf(z, out goodsCap, out persCap);
            if (choice == 0)
            {
                bool canPay = true;
                for (int r = 0; r < 8; r++) if (ev.Require0[r] > 0 && z.Stock[r] + 1e-9 < ev.Require0[r]) { canPay = false; break; }
                if (!canPay)
                {
                    if (ev.ShortLog0 != null && ev.ShortLog0.Length > 0) AddLog("warn", ev.ShortLog0, z.Id);
                }
                else
                {
                    for (int r = 0; r < 8; r++)
                    {
                        double d = ev.Delta0[r];
                        if (d < 0) z.Stock[r] = Math.Max(0.0, z.Stock[r] + d);
                        else if (d > 0) DepositStock(z, r, d, goodsCap, persCap);
                    }
                    if (ev.BonusTech != null && ev.BonusTech.Length > 0 && ev.BonusResIdx >= 0 && ev.BonusResIdx < 8 && HasTech(ev.BonusTech))
                        DepositStock(z, ev.BonusResIdx, ev.BonusAmt, goodsCap, persCap);
                    if (ev.PopDelta0 != 0) z.Pop = Math.Max(0.0, z.Pop + ev.PopDelta0);
                    if (ev.StabDelta0 != 0) AddStability(z, ev.StabDelta0);
                    if (ev.ThreatDelta0 != 0) AddThreat(z, ev.ThreatDelta0);
                }
            }
            else
            {
                for (int r = 0; r < 8; r++)
                {
                    double d = ev.Delta1[r];
                    if (d < 0) z.Stock[r] = Math.Max(0.0, z.Stock[r] + d);
                    else if (d > 0) DepositStock(z, r, d, goodsCap, persCap);
                }
                if (ev.PopDelta1 != 0) z.Pop = Math.Max(0.0, z.Pop + ev.PopDelta1);
                if (ev.StabDelta1 != 0) AddStability(z, ev.StabDelta1);
                if (ev.ThreatDelta1 != 0) AddThreat(z, ev.ThreatDelta1);
            }
            _state.Modals.RemoveAt(mi);
            z.PendingEventK = -1;
            AddLog("info", ev.Title + ": " + (choice == 0 ? ev.Choice0 : ev.Choice1) + ".", z.Id);
            return true;
        }

        public bool ResolveUltimatum(int choice)
        {
            if (!_state.Globe.WmdPending) return false;
            return ResolveUltimatumCore(choice);
        }

        // ================================================================== Zone mode & toggles (C3, C11)
        void CollapseZoneToDelegated(ZoneState z)
        {
            // units collapse into Garrison counts (counts preserved exactly)
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0) continue;
                int ui = T.UnitIndex(u.Kind);
                if (ui >= 0) z.Garrison[ui]++;
            }
            z.Units.Clear();
            z.Raiders.Clear();                    // removed without escape/repel bonuses
            z.Raid.WaveAlive = 0;
            if (z.Raid.Timer < T.RAID_INTERVAL_MIN) z.Raid.Timer = T.RAID_INTERVAL_MIN;
            z.Raid.PlannedComp = "";
            z.Raid.PlannedGate = 0;
            z.Raid.PlannedBudget = 0;
            z.Mode = "Delegated";
            z.AutoSupply = true;                  // GDD 6.5: auto-supply default ON for Delegated zones
        }

        public bool DelegateZone(int zoneId)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            ZoneState z = _state.Zones[zi];
            if (!(z.State == "Active" || z.State == "Secured" || z.State == "Contested") || !z.Established)
                return Refuse("Target zone is not reachable.", z.Id);
            if (z.Mode == "Delegated") return true;
            CollapseZoneToDelegated(z);
            AddLog("info", z.Name + " delegated to zone autonomy.", z.Id);
            return true;
        }

        public bool TakeDirect(int zoneId)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            ZoneState z = _state.Zones[zi];
            if (!(z.State == "Active" || z.State == "Secured" || z.State == "Contested") || !z.Established)
                return Refuse("Target zone is not reachable.", z.Id);
            if (z.Mode == "Direct") return true;
            // demote any other Direct zone (C3)
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState other = _state.Zones[i];
                if (other.Id != z.Id && other.Mode == "Direct") CollapseZoneToDelegatedNpc(other);
            }
            z.Mode = "Direct";
            z.AutoSupply = false;                 // GDD 6.5: auto-supply default OFF for Direct zones
            // materialise units from Garrison (C11)
            BuildingState anchor = FirstAlive(z, "hq");
            if (anchor == null) anchor = FirstAlive(z, "camp");
            double ax, ay;
            if (anchor != null) { ax = anchor.Tx + 1.0; ay = anchor.Ty + 1.0; }
            else
            {
                WorldData w = GetWorld(z.Id);
                ax = w.Layout != null ? w.Layout.CoreX + 1.0 : 49.0;
                ay = w.Layout != null ? w.Layout.CoreY + 1.0 : 49.0;
            }
            for (int k = 0; k < 9; k++)
            {
                int count = z.Garrison[k];
                for (int c = 0; c < count; c++)
                {
                    string kind = Ids.UnitKinds[k];
                    UnitDef ud = T.Unit(kind);
                    double ux, uy;
                    FindSpawnAround(z, ax, ay, out ux, out uy);
                    UnitState u = new UnitState();
                    u.Id = z.NextUnitId++;
                    u.Kind = kind; u.Name = ud.Badge + "-" + u.Id;
                    u.X = ux; u.Y = uy; u.Hp = ud.Hp; u.HpMax = ud.Hp; u.Kills = 0;
                    u.Task = "idle"; u.TargetId = -1; u.GoalX = ux; u.GoalY = uy;
                    u.Cargo = new double[8];
                    z.Units.Add(u);
                }
            }
            for (int k = 0; k < 9; k++) z.Garrison[k] = 0;
            EnsureBuilders(z);
            AddLog("info", z.Name + " under direct command.", z.Id);
            return true;
        }

        void CollapseZoneToDelegatedNpc(ZoneState z)
        {
            CollapseZoneToDelegated(z);
        }

        void FindSpawnAround(ZoneState z, double cx, double cy, out double ux, out double uy)
        {
            WorldData w = GetWorld(z.Id);
            // offset ring around the fallback point, then rings 1..8 (same contract as zone start, C11)
            for (int i = 0; i < CampOffsets.Length; i += 2)
            {
                int tx = (int)Math.Floor(cx + CampOffsets[i]);
                int ty = (int)Math.Floor(cy + CampOffsets[i + 1]);
                if (!IsWalkableTileIn(w, z, tx, ty)) continue;
                if (UnitAtTile(z, tx, ty)) continue;
                ux = tx + 0.5; uy = ty + 0.5; return;
            }
            int bcx = (int)Math.Floor(cx), bcy = (int)Math.Floor(cy);
            for (int ring = 1; ring <= 8; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int tx = bcx + dx, ty = bcy + dy;
                        if (!IsWalkableTileIn(w, z, tx, ty)) continue;
                        if (UnitAtTile(z, tx, ty)) continue;
                        ux = tx + 0.5; uy = ty + 0.5; return;
                    }
                }
            }
            ux = cx; uy = cy;
        }

        public bool SetPosture(int zoneId, string posture)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            if (posture != "Balanced" && posture != "Fortified" && posture != "Recovery") return false;
            ZoneState z = _state.Zones[zi];
            if (!z.Established) return false;
            if (z.Mode == "Direct") return Refuse("Zone is under direct command.", z.Id);
            z.Posture = posture;
            return true;
        }

        public bool ToggleAutoHaul(int zoneId)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            ZoneState z = _state.Zones[zi];
            if (!z.Established) return false;
            z.AutoHaul = !z.AutoHaul;
            return z.AutoHaul;
        }

        public bool ToggleAutoSupply(int zoneId)
        {
            int zi = FindZoneIndex(zoneId);
            if (zi < 0) return false;
            ZoneState z = _state.Zones[zi];
            if (!z.Established) return false;
            z.AutoSupply = !z.AutoSupply;
            return z.AutoSupply;
        }

        // ================================================================== Combine readiness / validation
        int[] SecuredZonesInRegionList(int regionId)
        {
            List<int> list = new List<int>();
            for (int z = 0; z < 5; z++)
            {
                int zid = Ids.ZoneIdOfRegionSlot(regionId, z);
                if (_state.Zones[zid].State == "Secured") list.Add(z);
            }
            return list.ToArray();
        }

        int ContiguousSecuredCount(int regionId)
        {
            // induced subgraph on Secured zones of W5: 3 nodes connected iff they form a path/star through the wheel
            bool[] sec = new bool[5];
            int total = 0;
            for (int z = 0; z < 5; z++) { sec[z] = _state.Zones[Ids.ZoneIdOfRegionSlot(regionId, z)].State == "Secured"; if (sec[z]) total++; }
            // largest connected component (W5: spokes 0-1..0-4, ring 1-2-3-4-1)
            bool[,] adj = new bool[5, 5];
            int[] ea = new int[] { 0, 0, 0, 0, 1, 2, 3, 4 };
            int[] eb = new int[] { 1, 2, 3, 4, 2, 3, 4, 1 };
            for (int e = 0; e < 8; e++) { adj[ea[e], eb[e]] = true; adj[eb[e], ea[e]] = true; }
            int best = 0;
            for (int start = 0; start < 5; start++)
            {
                if (!sec[start]) continue;
                bool[] seen = new bool[5]; int[] q = new int[5]; int qh = 0, qt = 0;
                seen[start] = true; q[qt++] = start;
                while (qh < qt)
                {
                    int c = q[qh++];
                    for (int n = 0; n < 5; n++) if (sec[n] && adj[c, n] && !seen[n]) { seen[n] = true; q[qt++] = n; }
                }
                if (qt > best) best = qt;
            }
            return best;
        }

        // ================================================================== Regional commands (GDD 6; R10a-1 core)
        public bool IssueExpedition(int regionId, int zoneId, string packageKey, bool payFromReserve = false)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || zoneId < 0 || zoneId >= Ids.ZoneCount) return false;
            if (Ids.RegionOfZone(zoneId) != regionId) return false;
            ZoneState z = _state.Zones[zoneId];
            RegionState reg = _state.Regions[regionId];
            if (packageKey == "standard")
            {
                // outer Unentered zone of an opened region; paid from that region's hub zone stock (120 s)
                if (!reg.Opened || z.Z == 0 || z.State != "Unentered") return Refuse(Balance.Refusals.TargetZoneNotReachable, z.Id);
                ZoneState hub = HubZoneOf(reg);
                if (hub == null) return Refuse(Balance.Refusals.RequiresBuilt("Regional Hub"), z.Id);
                string shortMsg = FirstShortPackage(hub.Stock, Balance.PACKAGE_STANDARD_ZONE);
                if (shortMsg.Length > 0) return Refuse(shortMsg, z.Id);
                PayFrom(hub, Balance.PACKAGE_STANDARD_ZONE);
                z.State = "Expedition"; z.Mode = "Delegated"; z.Established = false;
                z.ExpeditionLeft = Balance.TRANSIT_STANDARD_ZONE; z.TransitKind = "standard";
                _state.Meta.Stats.PackagesLaunched++;
                AddLog("info", "Expedition dispatched to " + z.Name + " (standard package).", z.Id);
                return true;
            }
            if (packageKey == "new_region")
            {
                // Zone 0 of an unopened region, from any combined region with 5 Secured zones in the same country (180 s)
                if (reg.Opened || z.Z != 0 || z.State != "Locked") return Refuse(Balance.Refusals.TargetZoneNotReachable, z.Id);
                int country = Ids.CountryOfZone(z.Id);
                ZoneState srcHub = null; double bestScore = -1.0;
                for (int r = 0; r < Ids.RegionsPerCountry; r++)
                {
                    int srid = country * Ids.RegionsPerCountry + r;
                    if (srid == regionId) continue;
                    RegionState sr = _state.Regions[srid];
                    if (!sr.Combined || SecuredZones(srid) != Ids.ZonesPerRegion) continue;
                    ZoneState hub = HubZoneOf(sr);
                    if (hub == null) continue;
                    double score = 0.0;
                    for (int k = 0; k < 8; k++) if (Balance.PACKAGE_NEW_REGION[k] > 0) score += hub.Stock[k];
                    if (score > bestScore + 1e-12) { bestScore = score; srcHub = hub; }   // ties -> lowest region id
                }
                if (srcHub == null) return Refuse("Requires a combined region with 5 Secured zones.", z.Id);
                string shortMsg = FirstShortPackage(srcHub.Stock, Balance.PACKAGE_NEW_REGION);
                if (shortMsg.Length > 0) return Refuse(shortMsg, z.Id);
                PayFrom(srcHub, Balance.PACKAGE_NEW_REGION);
                z.State = "Expedition"; z.Mode = "Delegated"; z.Established = false;
                z.ExpeditionLeft = Balance.TRANSIT_NEW_REGION; z.TransitKind = "new_region";
                _state.Meta.Stats.PackagesLaunched++;
                AddLog("info", "New Region Expedition dispatched to " + z.Name + ".", z.Id);
                return true;
            }
            if (packageKey == "country")
            {
                // Country Package (GDD 3.4, 8.1, C14 v): Zone 0 of Region 0 of a country in an opened continent
                if (z.Z != 0 || z.R != 0 || z.Established || !(z.State == "Locked" || z.State == "Unentered"))
                    return Refuse(Balance.Refusals.TargetZoneNotReachable, z.Id);
                int c = Ids.ContinentOfZone(z.Id);
                int L = _state.Meta.CommandLevel;
                bool opened = (c == 0 && L >= 2) || (c > 0 && L >= 3);
                if (!opened) return Refuse("Continent not opened (requires L >= " + (c == 0 ? 2 : 3) + ").", z.Id);
                double[] cost = Balance.PACKAGE_COUNTRY;
                ZoneState logPool;
                if (payFromReserve)
                {
                    if (L < 4) return Refuse("Requires Global Command.", z.Id);
                    string shortMsg = FirstShortPackage(_state.Globe.Reserve, cost);
                    if (shortMsg.Length > 0) return Refuse(shortMsg, z.Id);
                    PayFromReserve(cost);
                    logPool = null;
                }
                else
                {
                    CountryState payer = LargestNationalStockpileCountry();
                    if (payer == null) return Refuse(Balance.Refusals.NoNationalCommandPost, z.Id);
                    ZoneState cap = _state.Zones[payer.CapitalZone];
                    string shortMsg = FirstShortPackage(cap.Stock, cost);
                    if (shortMsg.Length > 0) return Refuse(shortMsg, z.Id);
                    PayFrom(cap, cost);
                    logPool = cap;
                }
                z.State = "Expedition"; z.Mode = "Delegated"; z.Established = false;
                z.ExpeditionLeft = Balance.TRANSIT_COUNTRY; z.TransitKind = "country";
                _state.Meta.Stats.PackagesLaunched++;
                AddLog("info", "Country Package dispatched to " + z.Name + "." + (logPool != null ? "" : " (Global Reserve)"), z.Id);
                return true;
            }
            return Refuse(Balance.Refusals.TargetZoneNotReachable, z.Id);
        }

        public bool IssueTaskForceOp(int regionId, int zoneId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || zoneId < 0 || zoneId >= Ids.ZoneCount) return false;
            if (Ids.RegionOfZone(zoneId) != regionId) return false;
            ZoneState z = _state.Zones[zoneId];
            RegionState reg = _state.Regions[regionId];
            // outer Unentered zone of an opened region; paid from that region's hub zone stock; 360 s; 1 TF slot
            if (!reg.Opened || z.Z == 0 || z.State != "Unentered") return Refuse(Balance.Refusals.TargetZoneNotReachable, z.Id);
            ZoneState hub = HubZoneOf(reg);
            if (hub == null) return Refuse(Balance.Refusals.RequiresBuilt("Regional Hub"), z.Id);
            if (TfUsed() >= TfCap()) return Refuse(Balance.Refusals.NoFreeTaskForceSlot, z.Id);
            string shortMsg = FirstShortPackage(hub.Stock, Balance.PACKAGE_TASK_FORCE);
            if (shortMsg.Length > 0) return Refuse(shortMsg, z.Id);
            PayFrom(hub, Balance.PACKAGE_TASK_FORCE);
            z.State = "Operation"; z.Mode = "Delegated"; z.Established = false;
            z.OpLeft = Balance.TASK_FORCE_OP_SECS; z.TransitKind = "tfop";
            _state.Meta.Stats.PackagesLaunched++;
            AddLog("info", "Task Force Operation dispatched to " + z.Name + ".", z.Id);
            return true;
        }

        // BuyConvoyUnit / DispatchConvoy / CancelConvoy / PreviewConvoy / FindAutoRoute live in SimConvoy.cs (R10a-2).

        public bool IssueRouteRecon(int regionId, int edge)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || edge < 0 || edge >= Ids.EdgeCount) return false;
            RegionState reg = _state.Regions[regionId];
            if (!reg.Combined) return Refuse("Requires Regional Command.", -1);
            if (RegionUnderBlackout(regionId) || GlobeUnderOrbital()) return Refuse(Balance.Refusals.ReconUnavailable, -1);
            bool routePlanning = HasTech("route_planning");
            double cost = routePlanning ? Balance.Regional.RECON_COST_ROUTE_PLANNING : Balance.Regional.RECON_COST;
            // free when the hub zone or either endpoint zone holds an alive drone unit (disabled under drone_jam; blackout refused above)
            int hubZone = reg.HubZone;
            int slotA = Ids.EdgeA[edge], slotB = Ids.EdgeB[edge];
            bool drone = !RegionUnderDroneJam(regionId) && ((hubZone >= 0 && HasAliveKind(_state.Zones[hubZone], "drone"))
                || HasAliveKind(_state.Zones[Ids.ZoneIdOfRegionSlot(regionId, slotA)], "drone")
                || HasAliveKind(_state.Zones[Ids.ZoneIdOfRegionSlot(regionId, slotB)], "drone"));
            if (!drone)
            {
                if (reg.Intel + 1e-9 < cost) return Refuse(Balance.Refusals.NotEnoughIntel, -1);
                reg.Intel = Math.Max(0.0, reg.Intel - cost);
                reg.IntelSpentToday += cost;
            }
            double secs = routePlanning ? Balance.Regional.RECON_SECS_ROUTE_PLANNING : Balance.Regional.RECON_SECS;
            reg.ReconUntil[edge] = Now + secs;
            AddLog("info", "Route Recon ordered: edge " + edge + " cleared for " + Fmt1(secs) + " s.", hubZone >= 0 ? hubZone : -1);
            return true;
        }

        public bool StartRegionProject(int regionId, string key)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return false;
            ProjectDef pd = T.Project(key);
            if (pd == null || pd.Scope != "region") return false;
            string reason = ProjectDisabledReason(key, regionId);
            if (reason.Length > 0) return Refuse(reason, -1);
            RegionState reg = _state.Regions[regionId];
            ZoneState hub = _state.Zones[reg.HubZone];
            PayFrom(hub, pd.Cost);
            reg.ActiveProject = key; reg.ProjectLeft = pd.Secs;
            AddLog("info", "Regional project started: " + pd.Name + ".", hub.Id);
            return true;
        }

        /// <summary>combine_region (GDD 6.1): validated via CombineDeniedReason; accepted sets L>=1, Delegated, interdiction 20.</summary>
        public bool CombineRegion(int regionId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return false;
            string reason = CombineDeniedReason(0, regionId);
            if (reason.Length > 0) return Refuse(reason, -1);
            RegionState reg = _state.Regions[regionId];
            reg.Combined = true;
            if (_state.Meta.CommandLevel < 1) _state.Meta.CommandLevel = 1;
            for (int zslot = 0; zslot < Ids.ZonesPerRegion; zslot++)
            {
                ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(regionId, zslot)];
                if (zn.State == "Secured" && zn.Mode != "Delegated") CollapseZoneToDelegated(zn);
                if (zn.State == "Secured") zn.AutoSupply = true;
            }
            reg.Interdiction = Balance.INTERDICTION_AT_COMBINE;
            int logZone = reg.HubZone >= 0 ? reg.HubZone : -1;
            AddLog("signal", "REGIONAL COMMAND ESTABLISHED \u2014 " + reg.Name + ".", logZone);
            if (!_state.Meta.NarrativeFlags[NF_REGION_COMBINE])
            {
                _state.Meta.NarrativeFlags[NF_REGION_COMBINE] = true;
                AddLog("signal", "REGIONAL COMMAND ESTABLISHED \u2014 " + reg.Name + " answers to you.", logZone);
            }
            return true;
        }

        // R12a Phase-5 commands (CombineContinent, CombineGlobe, StartContinentProject, StartGlobalProject,
        // ExposeNetwork, BreakBlockade, AuditCorridors, GroundRelayFallback, IssueLift, LaunchJtfOffensive,
        // LaunchStillWater) are implemented in SimGlobal.cs (same partial class).
    }
}

using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    /// <summary>
    /// Recovery Tide deterministic simulation (pure C#5, UnityEngine-free). Partial class:
    ///   RecoverySim.cs  - fields, lifecycle, Tick, clock/speed/pause, helpers (this file)
    ///   Economy.cs      - shared zone daily tick, Control*/Stability/Threat, power, GRI, Secured/Contested
    ///   SimLocal.cs     - local Direct-zone tick: units, tasks, pathing, raiders, combat, healing, it embeds RaidDirector call
    ///   Directors.cs    - RaidDirector (local raid scheduling/budget/composition)
    ///   Commands.cs     - all public commands (local executed; later-tier validated stubs)
    ///   Queries.cs      - all public queries, HudSnapshot, alerts, objectives
    ///   SaveIo.cs       - canonical JSON writer/parser, ToDict/LoadState, save slots, digest
    ///   SimTables.cs    - GDD data tables (local fallback until Balance R6a-1 lands)
    /// Frozen contract: .studio/TECH_SPEC.md section 4.
    /// </summary>
    public partial class RecoverySim
    {
        public const double DT = Balance.DT;
        static readonly string[] GateNames = new string[] { "N", "E", "S", "W" };
        static readonly double[] CampOffsets = new double[]
        {
            0, 0, 1, 0, -1, 0, 0, -1, 0, 1, 1, 1, -1, 1, 1, -1, -1, -1, 2, 0, -2, 0, 0, 2, 0, -2
        };

        CampaignState _state;
        WorldData[] _worlds = new WorldData[Ids.ZoneCount];

        public CampaignState State { get { return _state; } }
        public long TickCount { get { return _state.Meta.Tick; } }
        public double Now { get { return _state.Meta.Tick * DT; } }
        public bool IsPaused { get { return _state.Meta.Paused; } }
        public int Speed { get { return _state.Meta.Speed; } }

        // ------------------------------------------------------------------ Lifecycle
        public static RecoverySim NewGame(int campaignSeed)
        {
            return StartLocalCampaign(campaignSeed);
        }

        public static RecoverySim StartLocalCampaign(int campaignSeed)
        {
            RecoverySim sim = new RecoverySim();
            sim._state = BuildNewState(campaignSeed);
            return sim;
        }

        public static RecoverySim FromState(CampaignState state)
        {
            if (state == null) return null;
            RecoverySim sim = new RecoverySim();
            sim._state = state;
            sim._worlds = new WorldData[Ids.ZoneCount];
            return sim;
        }

        static CampaignState BuildNewState(int campaignSeed)
        {
            CampaignState s = new CampaignState();
            s.Meta = new MetaState();
            s.Meta.Version = 1;
            s.Meta.CampaignSeed = campaignSeed;
            s.Meta.Tick = 0;
            s.Meta.Speed = 1;
            s.Meta.Paused = false;
            s.Meta.CommandLevel = 0;
            s.Meta.Outcome = "playing";
            s.Meta.FocusZone = 0;
            s.Meta.ObjectivesFlags = new bool[Balance.OBJECTIVE_COUNT];
            s.Meta.Settings = new UiSettings();
            s.Meta.Stats = new StatsState();
            s.Meta.NarrativeFlags = new bool[16];
            s.Techs = new TechState();

            // Zones in (c,k,r,z) order
            for (int c = 0; c < Ids.Continents; c++)
            {
                for (int k = 0; k < Ids.CountriesPerContinent; k++)
                {
                    for (int r = 0; r < Ids.RegionsPerCountry; r++)
                    {
                        for (int z = 0; z < Ids.ZonesPerRegion; z++)
                        {
                            int id = Ids.ZoneId(c, k, r, z);
                            bool home = id == Ids.HomeZoneId;
                            ZoneState zn = new ZoneState();
                            zn.Id = id; zn.C = c; zn.K = k; zn.R = r; zn.Z = z;
                            zn.Name = CampaignNames.ZoneName(c, k, r, z);
                            zn.Home = home;
                            ZoneMeta meta = home ? WorldGen.HomeMeta() : WorldGen.RollMeta(campaignSeed, c, k, r, z);
                            if (meta == null) meta = WorldGen.HomeMeta();
                            zn.Biome = meta.Biome; zn.Kind = meta.Kind; zn.PopInit = meta.PopInit;
                            zn.Pop = meta.PopInit;

                            bool homeRegion = Ids.RegionId(c, k, r) == Ids.HomeRegion;
                            if (home)
                            {
                                zn.State = "Active"; zn.Mode = "Direct"; zn.Established = true;
                                zn.Control = Balance.CONTROL_START; zn.Stability = Balance.STABILITY_START; zn.Threat = Balance.THREAT_START;
                                zn.Pop = meta.PopInit;
                                for (int i = 0; i < 8; i++) zn.Stock[i] = Balance.START_STOCK[i];
                                zn.AutoHaul = true; zn.AutoSupply = false;
                                zn.Raid = new RaidState();
                                zn.Raid.Timer = Balance.RAID_GRACE;
                            }
                            else
                            {
                                zn.State = homeRegion ? "Unentered" : "Locked";
                                zn.Mode = "Delegated"; zn.Established = false;
                                zn.Control = Balance.BASELINE_CONTROL; zn.Stability = Balance.BASELINE_STABILITY; zn.Threat = Balance.BASELINE_THREAT;
                                zn.Pop = meta.PopInit;
                                zn.AutoHaul = false; zn.AutoSupply = false;
                                zn.Raid = new RaidState();
                                zn.Raid.Timer = Balance.RAID_GRACE;
                            }

                            // Per-zone RNG stream states (zone.raid / zone.loot / zone.events)
                            int zoneSeed = Seeds.ZoneSeed(campaignSeed, c, k, r, z);
                            zn.RngRaid = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneRaid)).StateU;
                            zn.RngLoot = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneLoot)).StateU;
                            zn.RngEvents = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneEvents)).StateU;

                            // Sites from the deterministic layout (all 135 zones fixed at campaign start)
                            WorldData homeWorld = null;
                            ZoneLayout layout;
                            if (home)
                            {
                                homeWorld = WorldGen.BuildBase(campaignSeed, c, k, r, z);
                                layout = homeWorld.Layout;
                            }
                            else
                            {
                                layout = WorldGen.BuildLayout(campaignSeed, c, k, r, z);
                            }
                            BuildSitesFromLayout(zn, layout);

                            if (home) InitHomeZone(zn, layout, homeWorld);
                            s.Zones.Add(zn);
                        }
                    }
                }
            }

            // Regions
            for (int c = 0; c < Ids.Continents; c++)
            {
                for (int k = 0; k < Ids.CountriesPerContinent; k++)
                {
                    for (int r = 0; r < Ids.RegionsPerCountry; r++)
                    {
                        int rid = Ids.RegionId(c, k, r);
                        RegionState reg = new RegionState();
                        reg.Id = rid; reg.C = c; reg.K = k; reg.R = r;
                        reg.Name = CampaignNames.RegionName(c, k, r);
                        reg.Opened = rid == Ids.HomeRegion;
                        reg.Combined = false; reg.HubZone = -1;
                        reg.Interdiction = 0; reg.Intel = 0; reg.IntelSpentToday = 0;
                        reg.RngState = new Rng(Seeds.ZoneStream(Seeds.RegionSeed(campaignSeed, c, k, r), Salts.RegionRng)).StateU;
                        s.Regions.Add(reg);
                    }
                }
            }

            // Countries
            for (int c = 0; c < Ids.Continents; c++)
            {
                for (int k = 0; k < Ids.CountriesPerContinent; k++)
                {
                    int cid = Ids.CountryId(c, k);
                    CountryState co = new CountryState();
                    co.Id = cid; co.C = c; co.K = k;
                    co.Name = CampaignNames.CountryName(c, k);
                    co.DirectorateAligned = (k == 2);   // R14: third country of each continent is Directorate-aligned (enemy marker)
                    co.Combined = false; co.CapitalZone = -1;
                    co.CyberThreat = 0; co.CyberTimer = 0; co.CyberTeams = 0; co.TeamLeft = 0;
                    co.RngState = new Rng(Seeds.ZoneStream(Seeds.CountrySeed(campaignSeed, c, k), Salts.CountryCyber)).StateU;
                    s.Countries.Add(co);
                }
            }

            // Continents
            for (int c = 0; c < Ids.Continents; c++)
            {
                ContinentState ct = new ContinentState();
                ct.Id = c; ct.Name = CampaignNames.ContinentName(c); ct.Combined = false;
                s.Continents.Add(ct);
            }

            // Globe
            GlobeState g = new GlobeState();
            g.Escalation = Balance.ESCALATION_START;
            g.RogueCapacity = Balance.CAPACITY_START;
            g.GlobalTimer = 0; g.WmdReadyAt = 0; g.WmdPending = false; g.Ceasefire = false; g.CeasefireUntil = 0;
            g.RngState = new Rng(Seeds.GlobeStream(campaignSeed)).StateU;
            g.Reserve = new double[8];
            g.DeliveredRing = new double[3]; g.LostRing = new double[3];
            g.GriHistory = new double[0];
            s.Globe = g;

            // Campaign start narrative beat (GDD 5.7)
            LogEntry le = new LogEntry();
            le.Kind = "info"; le.Tick = 0; le.ZoneId = 0;
            le.Text = "Day 1 \u2014 Senne Quarter: the tide is going out. Recover what you can.";
            s.Log.Add(le);

            return s;
        }

        static void BuildSitesFromLayout(ZoneState zn, ZoneLayout layout)
        {
            zn.Sites = new List<SiteState>();
            if (layout == null) return;
            if (layout.StandardSites != null)
            {
                for (int i = 0; i < layout.StandardSites.Length; i++)
                {
                    SiteDef sd = layout.StandardSites[i];
                    SiteState st = new SiteState();
                    st.Id = i; st.Kind = sd.Kind; st.Key = false; st.Tx = sd.Tx; st.Ty = sd.Ty;
                    st.State = "Fresh"; st.Cache = new double[8];
                    zn.Sites.Add(st);
                }
            }
            if (layout.KeySites != null)
            {
                for (int ki = 0; ki < 4 && ki < layout.KeySites.Length; ki++)
                {
                    SiteDef sd = layout.KeySites[ki];
                    SiteState st = new SiteState();
                    st.Id = Ids.KeySiteIdBase + ki; st.Kind = Ids.KeySiteKinds[ki]; st.Key = true; st.Tx = sd.Tx; st.Ty = sd.Ty;
                    st.State = "Fresh"; st.Cache = new double[8];
                    zn.Sites.Add(st);
                }
            }
        }

        static void InitHomeZone(ZoneState zn, ZoneLayout layout, WorldData world)
        {
            // Camp at preferred tile (cx-1, cy-1) else scan rings 1..8 for the first valid 2x2 non-Water tile
            // (prefer non-Road) - GDD 5.1.
            int tx, ty;
            FindCampTile(layout, world, out tx, out ty);
            BuildingState camp = new BuildingState();
            camp.Id = 1; camp.Type = "camp"; camp.Tx = tx; camp.Ty = ty;
            camp.Built = true; camp.Destroyed = false; camp.BuildLeft = 0; camp.Hp = T.Building("camp").Hp;
            zn.Buildings.Add(camp);
            zn.NextBuildingId = 2;

            // Start units: ENG-1 "Pioneers", SEC-1 "Watch", TRK-1 "Haul-1"
            string[] kinds = new string[] { "eng", "sec", "trk" };
            string[] calls = new string[] { "Pioneers", "Watch", "Haul-1" };
            double cx = tx + 1.0, cy = ty + 1.0;
            for (int i = 0; i < 3; i++)
            {
                UnitDef ud = T.Unit(kinds[i]);
                double ux, uy;
                FindSpawnNear(world, zn, cx, cy, out ux, out uy);
                UnitState u = new UnitState();
                u.Id = zn.NextUnitId++;
                u.Kind = kinds[i]; u.Name = ud.Badge + "-" + u.Id + " \"" + calls[i] + "\"";
                u.X = ux; u.Y = uy; u.Hp = ud.Hp; u.HpMax = ud.Hp; u.Kills = 0;
                u.Task = "idle"; u.TargetId = -1; u.GoalX = ux; u.GoalY = uy;
                u.Cooldown = 0; u.Cargo = new double[8];
                zn.Units.Add(u);
            }
        }

        static void FindCampTile(ZoneLayout layout, WorldData world, out int tx, out int ty)
        {
            int cx = layout.CoreX, cy = layout.CoreY;
            int px = cx - 1, py = cy - 1;
            if (ValidNonWater2x2(world, px, py)) { tx = px; ty = py; return; }
            for (int pass = 0; pass < 2; pass++)
            {
                for (int ring = 1; ring <= 8; ring++)
                {
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        for (int dx = -ring; dx <= ring; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                            int x = px + dx, y = py + dy;
                            if (!ValidNonWater2x2(world, x, y)) continue;
                            if (pass == 0 && IsRoad2x2(world, x, y)) continue;
                            tx = x; ty = y; return;
                        }
                    }
                }
            }
            tx = px; ty = py;
        }

        internal static bool ValidNonWater2x2(WorldData world, int tx, int ty)
        {
            if (tx < 1 || ty < 1 || tx + 1 > 94 || ty + 1 > 94) return false;
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                    if (world.TerrainAt(tx + dx, ty + dy) == (int)TerrainKind.Water) return false;
            return true;
        }

        static bool IsRoad2x2(WorldData world, int tx, int ty)
        {
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                    if (world.TerrainAt(tx + dx, ty + dy) != (int)TerrainKind.Road) return false;
            return true;
        }

        /// <summary>First unused walkable tile centre from the offset ring around a point (GDD 5.1 / C11).</summary>
        internal static void FindSpawnNear(WorldData world, ZoneState zn, double cx, double cy, out double ux, out double uy)
        {
            for (int i = 0; i < CampOffsets.Length; i += 2)
            {
                int tx = (int)Math.Floor(cx + CampOffsets[i]);
                int ty = (int)Math.Floor(cy + CampOffsets[i + 1]);
                if (!IsWalkableTileIn(world, zn, tx, ty)) continue;
                if (UnitAtTile(zn, tx, ty)) continue;
                ux = tx + 0.5; uy = ty + 0.5;
                return;
            }
            for (int ring = 1; ring <= 8; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int tx = (int)Math.Floor(cx) + dx, ty = (int)Math.Floor(cy) + dy;
                        if (!IsWalkableTileIn(world, zn, tx, ty)) continue;
                        if (UnitAtTile(zn, tx, ty)) continue;
                        ux = tx + 0.5; uy = ty + 0.5;
                        return;
                    }
                }
            }
            ux = cx; uy = cy;
        }

        static bool UnitAtTile(ZoneState zn, int tx, int ty)
        {
            for (int i = 0; i < zn.Units.Count; i++)
            {
                UnitState u = zn.Units[i];
                if (u.Hp <= 0) continue;
                if ((int)Math.Floor(u.X) == tx && (int)Math.Floor(u.Y) == ty) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ Tick (TECH_SPEC 4.3, frozen order)
        public void Tick()
        {
            if (_state.Meta.Outcome != "playing") return;
            if (HasBlockingModal()) return;
            _state.Meta.Tick++;
            long tk = _state.Meta.Tick;
            double t = tk * DT;

            // 3. Direct zone tick (at most one Direct zone)
            int dz = DirectZoneId();
            if (dz >= 0) LocalTick(_state.Zones[dz], t, tk);

            // 4. Regions (expeditions/TF ops, rebuild timers, convoys, regional projects)
            TickRegions(t);
            // 5. Countries (R11a: cyber director, freight, teams, national projects)
            TickCountries(t);

            // 6. Globe: research progress at start of step 6, then escalation drift
            TickResearch(t);
            TickGlobe(t);

            // 7. Daily boundary: t a positive multiple of 180 s
            if (tk % Balance.TICKS_PER_DAY == 0) DailyTick(t);
        }

        public bool HasBlockingModal()
        {
            if (_state.Modals.Count > 0) return true;
            if (_state.Globe.WmdPending) return true;
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                if (z.PendingEventK >= 0 && z.Mode == "Direct" && z.Established) return true;
            }
            return false;
        }

        void TickResearch(double t)
        {
            TechState ts = _state.Techs;
            if (ts == null || ts.Active == null || ts.Active.Length == 0) return;
            ts.Left -= DT;
            if (ts.Left <= 0)
            {
                string key = ts.Active;
                TechDef td = T.Tech(key);
                ts.Done.Add(key);
                ts.Active = "";
                ts.Left = 0;
                ts.PayingZone = -1;
                ts.PayingCountry = -1;
                AddLog("signal", "Research complete: " + (td != null ? td.Name : key) + ".", -1);
                if (key == "regional_net")
                {
                    // no automatic HUD event needed; ObjectivesFlags step 9 handled in UpdateObjectives
                }
                UpdateObjectives();
            }
        }

        void TickGlobe(double t)
        {
            GlobeState g = _state.Globe;
            double escTarget = EscalationTarget();
            double diff = escTarget - g.Escalation;
            if (diff > T.ESC_DRIFT_UP) diff = T.ESC_DRIFT_UP;
            if (diff < -T.ESC_DRIFT_DOWN) diff = -T.ESC_DRIFT_DOWN;
            g.Escalation = Num.Clamp(g.Escalation + diff * DT / Balance.DAY_SEC, 0.0, 100.0);
            if (g.RogueCapacity <= 0.0) g.Capitulated = true;
            // R12a (GDD 8, TECH_SPEC 4.3 step 6): per-tick progress in the owning entity, lift, TF ops, global rogue-ops director.
            TickContinents(t);
            TickGlobalProjects(t);
            TickLifts(t);
            TickTfOps(t);
            TickGlobalDirector(t);
        }

        // ------------------------------------------------------------------ Clock / speed / pause (C21)
        public void SetSpeed(int speed)
        {
            if (speed == 1 || speed == 2 || speed == 4) _state.Meta.Speed = speed;
        }

        public void SetPaused(bool paused) { _state.Meta.Paused = paused; }
        public void TogglePaused() { _state.Meta.Paused = !_state.Meta.Paused; }

        public void SetFocusZone(int zoneId)
        {
            if (zoneId < 0 || zoneId >= Ids.ZoneCount) return;
            if (_state.Meta.FocusZone != zoneId) _state.Meta.FocusZone = zoneId;
        }

        // ------------------------------------------------------------------ RNG stream accessors
        public uint[] GetRngStates()
        {
            // [0..3*135) raid, loot, events per zone; [405] region 0..26 (27); [432] country 0..8 (9); [441] globe
            // Layout: zone raid/loot/events triples (405), regions (27), countries (9), globe (1) = 442 entries.
            uint[] a = new uint[Ids.ZoneCount * 3 + Ids.RegionCount + Ids.CountryCount + 1];
            int p = 0;
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                a[p++] = z.RngRaid; a[p++] = z.RngLoot; a[p++] = z.RngEvents;
            }
            for (int i = 0; i < _state.Regions.Count; i++) a[p++] = _state.Regions[i].RngState;
            for (int i = 0; i < _state.Countries.Count; i++) a[p++] = _state.Countries[i].RngState;
            a[p++] = _state.Globe.RngState;
            return a;
        }

        public void SetRngStates(uint[] states)
        {
            if (states == null) return;
            int need = Ids.ZoneCount * 3 + Ids.RegionCount + Ids.CountryCount + 1;
            if (states.Length < need) return;
            int p = 0;
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                z.RngRaid = states[p++]; z.RngLoot = states[p++]; z.RngEvents = states[p++];
            }
            for (int i = 0; i < _state.Regions.Count; i++) _state.Regions[i].RngState = states[p++];
            for (int i = 0; i < _state.Countries.Count; i++) _state.Countries[i].RngState = states[p++];
            _state.Globe.RngState = states[p++];
        }

        // RNG stream open/close helpers: streams are stored as uint state on the owning entity.
        Rng OpenRaid(ZoneState z) { return new Rng(z.RngRaid); }
        void CloseRaid(ZoneState z, Rng r) { z.RngRaid = r.StateU; }
        Rng OpenLoot(ZoneState z) { return new Rng(z.RngLoot); }
        void CloseLoot(ZoneState z, Rng r) { z.RngLoot = r.StateU; }
        Rng OpenEvents(ZoneState z) { return new Rng(z.RngEvents); }
        void CloseEvents(ZoneState z, Rng r) { z.RngEvents = r.StateU; }

        // ------------------------------------------------------------------ Logging
        public void AddLog(string kind, string text, int zoneId)
        {
            LogEntry le = new LogEntry();
            le.Kind = kind; le.Tick = _state.Meta.Tick; le.ZoneId = zoneId; le.Text = text;
            _state.Log.Add(le);
            if (_state.Log.Count > 600) _state.Log.RemoveRange(0, _state.Log.Count - 600);
        }

        public void Note(string text) { AddLog("info", text, -1); }

        bool Refuse(string msg, int zoneId)
        {
            AddLog("warn", msg, zoneId);
            return false;
        }

        int FindZoneIndex(int zoneId)
        {
            if (zoneId == Ids.HomeZoneId) return 0;
            for (int i = 0; i < _state.Zones.Count; i++) if (_state.Zones[i].Id == zoneId) return i;
            return -1;
        }

        static string Fmt1(double v) { return Math.Round(v, 1, MidpointRounding.AwayFromZero).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }
        static string Fmt2(double v) { return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>Total goods (7 keys, excludes pers) of a stock array.</summary>
        static double GoodsTotal(double[] stock)
        {
            double s = 0; for (int i = 0; i < Balance.GOODS_COUNT; i++) s += stock[i]; return s;
        }

        static double Total8(double[] stock)
        {
            double s = 0; for (int i = 0; i < 8; i++) s += stock[i]; return s;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecoveryTide.Core
{
    /// <summary>
    /// Deterministic 96x96 zone generation for Recovery Tide (GDD 2.2, 2.3, 4.9; TECH_SPEC 3.4, 3.5).
    /// R6a-2 complete generator: meta prefix, centre jitter, hydrography (river + 0..2 lakes), road network
    /// (spine, arterial, extra axis road, 4..7 side streets, bridges), biome/kind-weighted cover (urban,
    /// green, land), gate snap, 4 key sites, 12..14 standard sites, then render-only Decorate (fields, trees,
    /// props, urban massing, elevation).
    ///
    /// FROZEN API (TECH_SPEC 3.5):
    ///   RollMeta(campaignSeed,c,k,r,z) -> null for home
    ///   BuildLayout(...) -> BuildBase(...).Layout
    ///   BuildBase(...)   -> raster + layout (sim + render); sets RngStateAfterLayout
    ///   Decorate(data)   -> render-only feature lists + elevation (continues the stream; idempotent)
    ///   Generate(...)    -> BuildBase + Decorate
    ///   HomeMeta()       -> cold_temperate / metro / 2400
    ///   LayoutHash(data) -> 16 hex FNV-1a-64 over canonical layout string (A4 golden)
    ///
    /// ================================================================================================
    /// FROZEN DRAW ORDER on zone.world = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneWorld))
    /// ("Next" = Rng.Next(); "NextInt(a,b)" = Rng.NextInt(a,b) inclusive; both consume exactly 1 draw)
    /// ================================================================================================
    /// 1. META PREFIX (non-home only; home = ZERO draws):
    ///      world.meta.biome        Next  (c==0: <0.55 cold_temperate else temperate; c==1: <0.65 arid else
    ///                                      temperate; c==2: <0.65 tropical else temperate)
    ///      world.meta.kind         Next  (SKIPPED when z==0: kind = k==0 ? "metro" : "town";
    ///                                      else <0.40 town, <0.70 rural, <0.90 industrial, else metro)
    ///      world.meta.pop          NextInt(min,max) by kind (metro 2400..6000, town 1200..3000,
    ///                                      rural 400..1200, industrial 800..2000)
    /// 2. CENTRE (non-home only; home = ZERO draws, centre (48,48)):
    ///      world.centre.jx         NextInt(-6, 6)
    ///      world.centre.jy         NextInt(-6, 6)
    /// 3. HYDROGRAPHY (all zones):
    ///      world.hydro.vertical    Next  (<0.5: river flows north-south, else west-east)
    ///      world.hydro.width       NextInt(0, 3) + 3   -> river width 3..6 tiles
    ///      world.hydro.offset      Next  -> (v - 0.5) * 28
    ///      world.hydro.amp         Next  -> 2 + v * 4
    ///      world.hydro.freq        Next  -> 0.05 + v * 0.05
    ///      world.hydro.phase       Next  -> v * 2*pi
    ///      world.hydro.haslake     Next  (<0.5) ; if true:
    ///        world.hydro.lakex     Next  -> 8 + v * 80
    ///        world.hydro.lakey     Next  -> 8 + v * 80
    ///        world.hydro.laker     Next  -> 4 + v * 3
    ///      world.hydro.haslake2    Next  (<0.35, ALWAYS drawn) ; if true:
    ///        world.hydro.lake2x    Next  -> 8 + v * 80
    ///        world.hydro.lake2y    Next  -> 8 + v * 80
    ///        world.hydro.lake2r    Next  -> 3.5 + v * 2.5
    ///    (lakes rejected when too close to the zone centre or each other; the draws still happen).
    ///    The river / lakes are carved as TerrainKind.Water; the preferred Camp 2x2
    ///    (CoreX-1..CoreX, CoreY-1..CoreY) is forced non-Water.
    /// 4. ROADS (all zones):
    ///      world.road.vx           NextInt(-4, 4) -> rvx = floor(CentreX) + v  (N-S spine, width 3)
    ///      world.road.hy           NextInt(-4, 4) -> rhy = floor(CentreY) + v  (W-E arterial, width 3)
    ///      world.road.ex           Next  (<0.5 ? 0 : 1)  extra road axis (0 = N-S, 1 = W-E)
    ///      world.road.eyside       Next  (<0.5 ? -1 : +1) extra road side
    ///      world.road.ey           NextInt(0, 8) -> extraOff = 14 + v
    ///      world.road.sidecount    NextInt(4, 7) -> number of side streets
    ///      for i in 0..sidecount-1 (4 draws each, width 2):
    ///        world.road.side.&lt;i&gt;.axis   Next  (<0.5 ? 0 vertical : 1 horizontal)
    ///        world.road.side.&lt;i&gt;.pos    NextInt(8, 87)
    ///        world.road.side.&lt;i&gt;.len    NextInt(24, 70)
    ///        world.road.side.&lt;i&gt;.start  NextInt(0, 96 - len)
    ///    Roads overwrite Water (bridge tiles are Road = walkable); bridge runs are recorded as
    ///    RoadCurve Kind 4. Main spine/arterial reach all four map edges and cross the core pad.
    /// 5. GROUND COVER (all zones; ZERO RNG draws): deterministic hash/value noise seeded by zoneSeed +
    ///    biome/kind + road/water distance fields (Urban near centre, along roads and industrial patches;
    ///    Green woodland/scrub/riverbank; remaining Land). core pad is never water.
    /// 6. GATES (ZERO draws): anchors N (48,3), E (92,48), S (48,92), W (3,48); each snapped to the nearest
    ///    non-Water tile by scanning rings 0..16, tie lowest tile index y*96+x.
    /// 7. KEY SITES (6 draws total):
    ///      water_node: deterministic scan, ZERO draws (nearest bank tile >= 16 from centre, <= 40).
    ///      world.keysite.power_node.ang  Next ; .rad NextInt(16, 24)
    ///      world.keysite.civic_node.ang  Next ; .rad NextInt(12, 18)
    ///      world.keysite.comms_node.ang  Next ; .rad NextInt(20, 30)
    /// 8. STANDARD SITES:
    ///      world.sites.count             NextInt(9, 11)  (pickCount; N = 3 + pickCount)
    ///      world.sites.pick.&lt;i&gt;          Next  for i = 0..pickCount-1 (weighted without replacement over the
    ///                                    11 non-guaranteed kinds in GDD 4.9 table order)
    ///      world.sites.pos.&lt;i&gt;.a         Next  for i = 0..N-1 (quadrant q = i % 4, angle q*90deg + v*90deg)
    ///      world.sites.pos.&lt;i&gt;.r         Next  for i = 0..N-1 (radius 14 + v*26)
    ///    Site order = fuel_depot, warehouse, machine, then the drawn kinds in pick order.
    ///
    /// DECORATE (continues from RngStateAfterLayout; render-only, never read by Sim):
    ///      world.decor.fieldcount        NextInt(min,max) by kind (rural 6..10, town 4..7, industrial 2..4,
    ///                                    metro 2..4) ; per field attempt 6 draws:
    ///                                    field.&lt;i&gt;.x, .y, .w, .h, .rot, .crop
    ///      world.decor.treecount         NextInt(0, 300)  -> treeTarget = 1300 + v (cap 600 accepted)
    ///                                    per tree attempt 4 draws: tree.&lt;i&gt;.x, .y, .kind, .scale
    ///      world.decor.propcount         NextInt(0, 160)  -> propTarget = 480 + v (cap 220 accepted)
    ///                                    per prop attempt 4 draws: prop.&lt;i&gt;.x, .y, .rot, .kind
    ///      world.decor.lotcount          NextInt(0, 100)  -> lotTarget = 260 + v
    ///                                    per lot attempt 6 draws: lot.&lt;i&gt;.idx (NextInt over urban tiles in
    ///                                    y*96+x order), .w, .d, .kind, .h, .rot
    ///    Elevation uses hash/value noise only (ZERO draws).
    /// </summary>
    public static class WorldGen
    {
        public const int Size = 96;
        const double TwoPi = Math.PI * 2.0;

        // ------------------------------------------------------------------ meta
        public static ZoneMeta HomeMeta()
        {
            ZoneMeta m = new ZoneMeta();
            m.Biome = "cold_temperate"; m.Kind = "metro"; m.PopInit = 2400;
            return m;
        }

        public static bool IsHome(int c, int k, int r, int z)
        {
            return c == 0 && k == 0 && r == 0 && z == 0;
        }

        /// <summary>Meta rolls only (fast; used by the sim for every non-home zone). Returns null for the home zone.</summary>
        public static ZoneMeta RollMeta(int campaignSeed, int c, int k, int r, int z)
        {
            if (IsHome(c, k, r, z)) return null;
            int zoneSeed = Seeds.ZoneSeed(campaignSeed, c, k, r, z);
            Rng w = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneWorld));
            return RollMetaCore(w, c, k, z);
        }

        static ZoneMeta RollMetaCore(Rng w, int c, int k, int z)
        {
            ZoneMeta m = new ZoneMeta();
            double r = w.Next();                                   // world.meta.biome
            if (c == 0) m.Biome = r < 0.55 ? "cold_temperate" : "temperate";
            else if (c == 1) m.Biome = r < 0.65 ? "arid" : "temperate";
            else m.Biome = r < 0.65 ? "tropical" : "temperate";

            if (z == 0)
            {
                m.Kind = (k == 0) ? "metro" : "town";              // no draw
            }
            else
            {
                double kd = w.Next();                              // world.meta.kind
                if (kd < 0.40) m.Kind = "town";
                else if (kd < 0.70) m.Kind = "rural";
                else if (kd < 0.90) m.Kind = "industrial";
                else m.Kind = "metro";
            }

            int lo, hi;
            if (m.Kind == "metro") { lo = 2400; hi = 6000; }
            else if (m.Kind == "town") { lo = 1200; hi = 3000; }
            else if (m.Kind == "rural") { lo = 400; hi = 1200; }
            else { lo = 800; hi = 2000; }
            m.PopInit = w.NextInt(lo, hi);                         // world.meta.pop
            return m;
        }

        // ------------------------------------------------------------------ site kind tables (from Balance.Sites)
        static readonly string[] GuaranteedSites = BuildGuaranteedSites();
        static readonly string[] DrawSites = BuildDrawSites();
        static readonly double[] DrawWeights = BuildDrawWeights();

        static string[] BuildGuaranteedSites()
        {
            return (string[])Balance.Sites.GUARANTEED_SITES.Clone();
        }

        static string[] BuildDrawSites()
        {
            List<string> list = new List<string>();
            for (int i = 0; i < Balance.Sites.StandardSites.Length; i++)
                if (!Balance.Sites.StandardSites[i].Guaranteed) list.Add(Balance.Sites.StandardSites[i].Key);
            return list.ToArray();
        }

        static double[] BuildDrawWeights()
        {
            List<double> list = new List<double>();
            for (int i = 0; i < Balance.Sites.StandardSites.Length; i++)
                if (!Balance.Sites.StandardSites[i].Guaranteed) list.Add(Balance.Sites.StandardSites[i].Weight);
            return list.ToArray();
        }

        // ------------------------------------------------------------------ BuildBase / BuildLayout / Generate
        public static ZoneLayout BuildLayout(int campaignSeed, int c, int k, int r, int z)
        {
            return BuildBase(campaignSeed, c, k, r, z).Layout;
        }

        public static WorldData Generate(int campaignSeed, int c, int k, int r, int z)
        {
            WorldData d = BuildBase(campaignSeed, c, k, r, z);
            Decorate(d);
            return d;
        }

        public static WorldData BuildBase(int campaignSeed, int c, int k, int r, int z)
        {
            bool isHome = IsHome(c, k, r, z);
            int zoneSeed = Seeds.ZoneSeed(campaignSeed, c, k, r, z);
            Rng w = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneWorld));

            // 1. meta prefix (home: zero draws)
            ZoneMeta meta = isHome ? HomeMeta() : RollMetaCore(w, c, k, z);
            // 2. centre jitter (home: zero draws)
            int jx = 0, jy = 0;
            if (!isHome)
            {
                jx = w.NextInt(-6, 6);                             // world.centre.jx
                jy = w.NextInt(-6, 6);                             // world.centre.jy
            }
            ZoneLayout L = new ZoneLayout();
            L.Biome = meta.Biome; L.Kind = meta.Kind; L.PopInit = meta.PopInit; L.IsHome = isHome;
            L.CentreX = 48.0 + jx; L.CentreY = 48.0 + jy;
            L.CoreX = (int)Math.Floor(L.CentreX); L.CoreY = (int)Math.Floor(L.CentreY);

            byte[] terrain = new byte[Size * Size];
            List<RoadCurve> roads = new List<RoadCurve>();
            List<WaterCurve> waters = new List<WaterCurve>();
            // 3. hydrography then 4. roads (bridges where roads cross water)
            BuildHydro(w, terrain, waters, L);
            bool[] bridge = new bool[Size * Size];
            BuildRoads(w, terrain, roads, bridge, L);
            AddBridgeCurves(bridge, roads);
            // 5. cover (zero draws)
            BuildCover(terrain, L, zoneSeed);
            float[] tint = BuildTint(terrain, L, zoneSeed);

            WorldData data = new WorldData();
            data.ZoneSeed = zoneSeed; data.C = c; data.K = k; data.R = r; data.Z = z;
            data.Meta = meta; data.Layout = L; data.IsHome = isHome;
            data.Terrain = terrain; data.Roads = roads; data.Waters = waters; data.Tint = tint;

            // 6. gates (no draws): N (48,3), E (92,48), S (48,92), W (3,48) snapped to nearest non-Water tile.
            SnapGate(terrain, 48, 3, out L.GateX[0], out L.GateY[0]);
            SnapGate(terrain, 92, 48, out L.GateX[1], out L.GateY[1]);
            SnapGate(terrain, 48, 92, out L.GateX[2], out L.GateY[2]);
            SnapGate(terrain, 3, 48, out L.GateX[3], out L.GateY[3]);

            // 7. key sites, 8. standard sites
            PlaceKeySites(w, terrain, L);
            PlaceStandardSites(w, terrain, L);

            data.RngStateAfterLayout = w.StateU;
            return data;
        }

        // ------------------------------------------------------------------ hydrography
        static double RiverCentre(double t, double offset, double amp, double freq, double phase)
        {
            return 48.0 + offset + amp * Math.Sin(t * freq + phase) + amp * 0.35 * Math.Sin(t * freq * 2.3 + phase * 1.7 + 0.9);
        }

        static void BuildHydro(Rng w, byte[] terrain, List<WaterCurve> waters, ZoneLayout L)
        {
            double cx = L.CentreX, cy = L.CentreY;

            // world.hydro.* draws (order frozen in the header comment)
            bool vertical = w.Next() < 0.5;                        // world.hydro.vertical
            int width = 3 + w.NextInt(0, 3);                       // world.hydro.width (3..6)
            double offset = (w.Next() - 0.5) * 28.0;               // world.hydro.offset
            double amp = 2.0 + w.Next() * 4.0;                     // world.hydro.amp
            double freq = 0.05 + w.Next() * 0.05;                  // world.hydro.freq
            double phase = w.Next() * TwoPi;                       // world.hydro.phase

            bool lake1 = false;
            double l1x = 0, l1y = 0, l1r = 0;
            bool hasLake1 = w.Next() < 0.5;                        // world.hydro.haslake
            if (hasLake1)
            {
                l1x = 8 + w.Next() * 80;                           // world.hydro.lakex
                l1y = 8 + w.Next() * 80;                           // world.hydro.lakey
                l1r = 4.0 + w.Next() * 3.0;                        // world.hydro.laker
                double d1x = l1x - cx, d1y = l1y - cy;
                if (Math.Sqrt(d1x * d1x + d1y * d1y) >= 18.0 + l1r) lake1 = true;
            }
            bool lake2 = false;
            double l2x = 0, l2y = 0, l2r = 0;
            bool hasLake2 = w.Next() < 0.35;                       // world.hydro.haslake2 (always drawn)
            if (hasLake2)
            {
                l2x = 8 + w.Next() * 80;                           // world.hydro.lake2x
                l2y = 8 + w.Next() * 80;                           // world.hydro.lake2y
                l2r = 3.5 + w.Next() * 2.5;                        // world.hydro.lake2r
                double d2x = l2x - cx, d2y = l2y - cy;
                bool ok = Math.Sqrt(d2x * d2x + d2y * d2y) >= 20.0 + l2r;
                if (ok && lake1)
                {
                    double ax = l2x - l1x, ay = l2y - l1y;
                    if (Math.Sqrt(ax * ax + ay * ay) < l1r + l2r + 3.0) ok = false;
                }
                lake2 = ok;
            }

            // River ribbon: meanders across the whole map (enters one edge, exits the opposite edge).
            WaterCurve wc = new WaterCurve();
            wc.Lake = false; wc.Width = width;
            for (double t = -4; t <= 100; t += 4)
            {
                if (vertical) { wc.X.Add(RiverCentre(t, offset, amp, freq, phase)); wc.Y.Add(t); }
                else { wc.X.Add(t); wc.Y.Add(RiverCentre(t, offset, amp, freq, phase)); }
            }
            waters.Add(wc);

            double half = width * 0.5;
            for (int y = 0; y < Size; y++)
            {
                double rx = vertical ? RiverCentre(y + 0.5, offset, amp, freq, phase) : 0.0;
                for (int x = 0; x < Size; x++)
                {
                    if (vertical)
                    {
                        if (Math.Abs(x + 0.5 - rx) <= half) terrain[y * Size + x] = (byte)TerrainKind.Water;
                    }
                    else
                    {
                        double ry = RiverCentre(x + 0.5, offset, amp, freq, phase);
                        if (Math.Abs(y + 0.5 - ry) <= half) terrain[y * Size + x] = (byte)TerrainKind.Water;
                    }
                }
            }

            if (lake1) CarveLake(terrain, waters, l1x, l1y, l1r, 14);
            if (lake2) CarveLake(terrain, waters, l2x, l2y, l2r, 12);

            // Preferred Camp 2x2 (CoreX-1..CoreX, CoreY-1..CoreY) must never be water (GDD 5.1).
            for (int yy = L.CoreY - 1; yy <= L.CoreY; yy++)
                for (int xx = L.CoreX - 1; xx <= L.CoreX; xx++)
                    if (xx >= 0 && yy >= 0 && xx < Size && yy < Size && terrain[yy * Size + xx] == (byte)TerrainKind.Water)
                        terrain[yy * Size + xx] = (byte)TerrainKind.Land;
        }

        static void CarveLake(byte[] terrain, List<WaterCurve> waters, double lx, double ly, double lr, int points)
        {
            WaterCurve lk = new WaterCurve();
            lk.Lake = true; lk.Width = lr * 2.0;
            for (int a = 0; a < points; a++)
            {
                double ang = a * TwoPi / points;
                double wob = 1.0 + 0.12 * Math.Sin(ang * 3.0 + lx * 0.3);
                lk.X.Add(lx + Math.Cos(ang) * lr * wob);
                lk.Y.Add(ly + Math.Sin(ang) * lr * wob);
            }
            waters.Add(lk);
            int x0 = (int)Math.Floor(lx - lr - 1.5), x1 = (int)Math.Ceiling(lx + lr + 1.5);
            int y0 = (int)Math.Floor(ly - lr - 1.5), y1 = (int)Math.Ceiling(ly + lr + 1.5);
            for (int y = Math.Max(0, y0); y <= Math.Min(Size - 1, y1); y++)
            {
                for (int x = Math.Max(0, x0); x <= Math.Min(Size - 1, x1); x++)
                {
                    double dx = x + 0.5 - lx, dy = y + 0.5 - ly;
                    if (dx * dx + dy * dy <= lr * lr) terrain[y * Size + x] = (byte)TerrainKind.Water;
                }
            }
        }

        // ------------------------------------------------------------------ roads
        static void StampRoad(byte[] terrain, bool[] bridge, int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            int i = y * Size + x;
            if (terrain[i] == (byte)TerrainKind.Water) bridge[i] = true;
            terrain[i] = (byte)TerrainKind.Road;
        }

        static void StampVertical(byte[] terrain, bool[] bridge, int x, int y0, int y1, int halfWidth)
        {
            for (int y = y0; y <= y1; y++)
                for (int dx = -halfWidth; dx <= halfWidth; dx++)
                    StampRoad(terrain, bridge, x + dx, y);
        }

        static void StampHorizontal(byte[] terrain, bool[] bridge, int y, int x0, int x1, int halfWidth)
        {
            for (int x = x0; x <= x1; x++)
                for (int dy = -halfWidth; dy <= halfWidth; dy++)
                    StampRoad(terrain, bridge, x, y + dy);
        }

        static void AddRoadCurve(List<RoadCurve> roads, int kind, double width, double x0, double y0, double x1, double y1)
        {
            RoadCurve r = new RoadCurve();
            r.Kind = kind; r.Width = width;
            r.X.Add(x0); r.X.Add(x1); r.Y.Add(y0); r.Y.Add(y1);
            roads.Add(r);
        }

        static void BuildRoads(Rng w, byte[] terrain, List<RoadCurve> roads, bool[] bridge, ZoneLayout L)
        {
            double cx = L.CentreX, cy = L.CentreY;

            // world.road.* draws (order frozen in the header comment)
            int rvx = (int)Math.Floor(cx) + w.NextInt(-4, 4);      // world.road.vx
            int rhy = (int)Math.Floor(cy) + w.NextInt(-4, 4);      // world.road.hy
            int extraAxis = w.Next() < 0.5 ? 0 : 1;                // world.road.ex
            int extraSide = w.Next() < 0.5 ? -1 : 1;               // world.road.eyside
            int extraOff = 14 + w.NextInt(0, 8);                   // world.road.ey
            int sideCount = w.NextInt(4, 7);                       // world.road.sidecount

            // N-S spine (width 3) reaches north and south map edges
            StampVertical(terrain, bridge, rvx, 0, Size - 1, 1);
            AddRoadCurve(roads, 1, 3.0, rvx + 0.5, 0.0, rvx + 0.5, 96.0);
            // W-E arterial (width 3) reaches west and east map edges
            StampHorizontal(terrain, bridge, rhy, 0, Size - 1, 1);
            AddRoadCurve(roads, 0, 3.0, 0.0, rhy + 0.5, 96.0, rhy + 0.5);
            // Extra axis road (width 3)
            if (extraAxis == 0)
            {
                int ex = ClampInt((int)Math.Floor(cx) + extraSide * extraOff, 3, Size - 4);
                StampVertical(terrain, bridge, ex, 0, Size - 1, 1);
                AddRoadCurve(roads, 2, 3.0, ex + 0.5, 0.0, ex + 0.5, 96.0);
            }
            else
            {
                int ey = ClampInt((int)Math.Floor(cy) + extraSide * extraOff, 3, Size - 4);
                StampHorizontal(terrain, bridge, ey, 0, Size - 1, 1);
                AddRoadCurve(roads, 2, 3.0, 0.0, ey + 0.5, 96.0, ey + 0.5);
            }
            // Side streets (width 2): local blocks & lanes
            for (int i = 0; i < sideCount; i++)
            {
                int axis = w.Next() < 0.5 ? 0 : 1;                 // world.road.side.<i>.axis
                int pos = w.NextInt(8, 87);                        // world.road.side.<i>.pos
                int len = w.NextInt(24, 70);                       // world.road.side.<i>.len
                int start = w.NextInt(0, Size - len);              // world.road.side.<i>.start
                if (axis == 0)
                {
                    StampVertical(terrain, bridge, pos, start, start + len - 1, 1);
                    AddRoadCurve(roads, 3, 2.0, pos + 0.5, start, pos + 0.5, start + len);
                }
                else
                {
                    StampHorizontal(terrain, bridge, pos, start, start + len - 1, 1);
                    AddRoadCurve(roads, 3, 2.0, start, pos + 0.5, start + len, pos + 0.5);
                }
            }
        }

        /// <summary>Converts contiguous bridge tiles into RoadCurve Kind 4 segments (longer run wins).</summary>
        static void AddBridgeCurves(bool[] bridge, List<RoadCurve> roads)
        {
            bool[] used = new bool[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    if (!bridge[i] || used[i]) continue;
                    int hlen = 1;
                    while (x + hlen < Size && bridge[y * Size + x + hlen] && !used[y * Size + x + hlen]) hlen++;
                    int vlen = 1;
                    while (y + vlen < Size && bridge[(y + vlen) * Size + x] && !used[(y + vlen) * Size + x]) vlen++;
                    if (vlen >= hlen)
                    {
                        for (int k = 0; k < vlen; k++) used[(y + k) * Size + x] = true;
                        AddRoadCurve(roads, 4, 3.0, x + 0.5, y, x + 0.5, y + vlen);
                    }
                    else
                    {
                        for (int k = 0; k < hlen; k++) used[y * Size + x + k] = true;
                        AddRoadCurve(roads, 4, 3.0, x, y + 0.5, x + hlen, y + 0.5);
                    }
                }
            }
        }

        static int ClampInt(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

        // ------------------------------------------------------------------ noise helpers
        static double Hash01(int x, int y, int seed)
        {
            uint h = unchecked((uint)seed) ^ 0x9E3779B9u;
            unchecked
            {
                h ^= (uint)(x * 374761393);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= (uint)(y * 668265263);
                h ^= h >> 16;
                h *= 2246822519u;
                h ^= h >> 13;
            }
            return (h & 0xFFFFFFu) / 16777216.0;
        }

        /// <summary>Smooth value noise in [0,1] (bilinear interpolation of hashed lattice values).</summary>
        static double ValueNoise(double x, double y, int seed)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            fx = fx * fx * (3.0 - 2.0 * fx);
            fy = fy * fy * (3.0 - 2.0 * fy);
            double a = Hash01(x0, y0, seed), b = Hash01(x0 + 1, y0, seed);
            double c = Hash01(x0, y0 + 1, seed), d = Hash01(x0 + 1, y0 + 1, seed);
            double ab = a + (b - a) * fx, cd = c + (d - c) * fx;
            return ab + (cd - ab) * fy;
        }

        static double Fbm(double x, double y, int seed)
        {
            return 0.58 * ValueNoise(x, y, seed) + 0.28 * ValueNoise(x * 2.1, y * 2.1, seed + 101) + 0.14 * ValueNoise(x * 4.3, y * 4.3, seed + 211);
        }

        /// <summary>Chebyshev-4 (Manhattan steps) distance field to the nearest tile of the given terrain kind, capped.</summary>
        static int[] DistanceField(byte[] terrain, byte targetKind, int cap)
        {
            int n = Size * Size;
            int[] dist = new int[n];
            int[] queue = new int[n];
            int head = 0, tail = 0;
            for (int i = 0; i < n; i++)
            {
                dist[i] = cap + 1;
                if (terrain[i] == targetKind) { dist[i] = 0; queue[tail++] = i; }
            }
            while (head < tail)
            {
                int cur = queue[head++];
                int d = dist[cur];
                if (d >= cap) continue;
                int x = cur % Size, y = cur / Size;
                if (x > 0) { int j = cur - 1; if (dist[j] > d + 1) { dist[j] = d + 1; queue[tail++] = j; } }
                if (x < Size - 1) { int j = cur + 1; if (dist[j] > d + 1) { dist[j] = d + 1; queue[tail++] = j; } }
                if (y > 0) { int j = cur - Size; if (dist[j] > d + 1) { dist[j] = d + 1; queue[tail++] = j; } }
                if (y < Size - 1) { int j = cur + Size; if (dist[j] > d + 1) { dist[j] = d + 1; queue[tail++] = j; } }
            }
            return dist;
        }

        // ------------------------------------------------------------------ cover
        static void BuildCover(byte[] terrain, ZoneLayout L, int zoneSeed)
        {
            double cx = L.CentreX, cy = L.CentreY;
            int seed = zoneSeed ^ 0x5A17C0DE;
            int[] roadDist = DistanceField(terrain, (byte)TerrainKind.Road, 10);
            int[] waterDist = DistanceField(terrain, (byte)TerrainKind.Water, 6);

            double urbanRadius, greenThreshold;
            int roadBand;
            if (L.Kind == "metro") { urbanRadius = 24.0; roadBand = 3; greenThreshold = 0.56; }
            else if (L.Kind == "town") { urbanRadius = 17.0; roadBand = 2; greenThreshold = 0.51; }
            else if (L.Kind == "industrial") { urbanRadius = 20.0; roadBand = 3; greenThreshold = 0.55; }
            else { urbanRadius = 9.0; roadBand = 1; greenThreshold = 0.44; }

            if (L.Biome == "tropical") greenThreshold -= 0.09;
            else if (L.Biome == "arid") greenThreshold += 0.10;
            else if (L.Biome == "cold_temperate") greenThreshold -= 0.02;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    if (terrain[i] == (byte)TerrainKind.Water || terrain[i] == (byte)TerrainKind.Road) continue;
                    double n1 = Fbm(x / 13.0, y / 13.0, seed);
                    double n2 = ValueNoise(x / 5.0, y / 5.0, seed + 977);
                    double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    double ur = urbanRadius * (0.78 + 0.50 * n1);
                    int rd = roadDist[i];
                    bool urban = false;
                    if (dist < ur) urban = true;
                    else if (rd <= roadBand && n2 > 0.22) urban = true;
                    else if (L.Kind == "industrial" && rd <= 7 && n1 > 0.58) urban = true;
                    else if (L.Kind == "metro" && dist < urbanRadius + 12.0 && rd <= 5 && n2 > 0.50) urban = true;
                    else if (L.Kind == "town" && dist < urbanRadius + 8.0 && rd <= 4 && n2 > 0.55) urban = true;

                    if (urban) { terrain[i] = (byte)TerrainKind.Urban; continue; }

                    int wd = waterDist[i];
                    if (wd <= 1) { terrain[i] = (byte)TerrainKind.Green; continue; }   // riverbank green
                    double g = n1 * 0.62 + n2 * 0.38;
                    double th = greenThreshold + (wd <= 3 ? -0.06 : 0.0) + (rd <= 2 ? 0.06 : 0.0);
                    terrain[i] = g > th ? (byte)TerrainKind.Green : (byte)TerrainKind.Land;
                }
            }
        }

        /// <summary>Paint helper mask 0..1 = "urbanness" (render only; never used by rules).</summary>
        static float[] BuildTint(byte[] terrain, ZoneLayout L, int zoneSeed)
        {
            float[] tint = new float[Size * Size];
            int seed = zoneSeed ^ 0x71A7C0DE;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    double n = ValueNoise(x / 4.0, y / 4.0, seed);
                    byte t = terrain[i];
                    double v;
                    if (t == (byte)TerrainKind.Urban) v = 0.72 + 0.28 * n;
                    else if (t == (byte)TerrainKind.Road) v = 0.50 + 0.10 * n;
                    else if (t == (byte)TerrainKind.Green) v = 0.06 + 0.12 * n;
                    else if (t == (byte)TerrainKind.Water) v = 0.0;
                    else v = 0.16 + 0.14 * n;
                    bool inPad = x >= L.CoreX - 6 && x <= L.CoreX + 6 && y >= L.CoreY - 5 && y <= L.CoreY + 5;
                    if (inPad && t != (byte)TerrainKind.Water) v += 0.18;
                    if (v > 1.0) v = 1.0;
                    tint[i] = (float)v;
                }
            }
            return tint;
        }

        // ------------------------------------------------------------------ gates
        static void SnapGate(byte[] terrain, int ax, int ay, out int gx, out int gy)
        {
            for (int r = 0; r <= 16; r++)
            {
                int bestIdx = int.MaxValue, bx = -1, by = -1;
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        int x = ax + dx, y = ay + dy;
                        if (x < 0 || y < 0 || x >= Size || y >= Size) continue;
                        if (terrain[y * Size + x] == (byte)TerrainKind.Water) continue;
                        int idx = y * Size + x;
                        if (idx < bestIdx) { bestIdx = idx; bx = x; by = y; }
                    }
                }
                if (bx >= 0) { gx = bx; gy = by; return; }
            }
            gx = ax; gy = ay;
        }

        // ------------------------------------------------------------------ site helpers
        static bool FootprintNonWater(byte[] terrain, int tx, int ty)
        {
            if (tx < 0 || ty < 0 || tx + 1 >= Size || ty + 1 >= Size) return false;
            return terrain[ty * Size + tx] != (byte)TerrainKind.Water
                && terrain[ty * Size + tx + 1] != (byte)TerrainKind.Water
                && terrain[(ty + 1) * Size + tx] != (byte)TerrainKind.Water
                && terrain[(ty + 1) * Size + tx + 1] != (byte)TerrainKind.Water;
        }

        static bool InsideMapMargin(int tx, int ty)
        {
            return tx >= 1 && ty >= 1 && tx + 1 <= Size - 2 && ty + 1 <= Size - 2;
        }

        static bool OverlapsCorePad(ZoneLayout L, int tx, int ty, int margin)
        {
            int px0 = L.CoreX - 6 - margin, px1 = L.CoreX + 6 + margin;
            int py0 = L.CoreY - 5 - margin, py1 = L.CoreY + 5 + margin;
            return !(tx > px1 || tx + 1 < px0 || ty > py1 || ty + 1 < py0);
        }

        static double CentreDist(ZoneLayout L, int tx, int ty)
        {
            double dx = tx + 1.0 - L.CentreX, dy = ty + 1.0 - L.CentreY;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        static double FootDist(int ax, int ay, int bx, int by)
        {
            double dx = (ax + 1.0) - (bx + 1.0), dy = (ay + 1.0) - (by + 1.0);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= TwoPi;
            while (a < -Math.PI) a += TwoPi;
            return a;
        }

        // ------------------------------------------------------------------ key sites
        static void PlaceKeySites(Rng w, byte[] terrain, ZoneLayout L)
        {
            // 1) water_node: deterministic scan (0 draws): nearest bank tile >= 16 from centre, radius <= 40.
            int bestTx = -1, bestTy = -1; double bestD = double.MaxValue;
            for (int ty = 1; ty <= Size - 3; ty++)
            {
                for (int tx = 1; tx <= Size - 3; tx++)
                {
                    if (!FootprintNonWater(terrain, tx, ty)) continue;
                    if (OverlapsCorePad(L, tx, ty, 0)) continue;
                    double d = CentreDist(L, tx, ty);
                    if (d < 16.0 || d > 40.0) continue;
                    if (!HasWaterWithin(terrain, tx, ty, 2)) continue;
                    if (d < bestD - 1e-9) { bestD = d; bestTx = tx; bestTy = ty; }
                }
            }
            if (bestTx < 0)
            {
                // Defensive fallback: any non-water 2x2 outside the core pad at >= 12 tiles.
                for (int ty = 1; ty <= Size - 3 && bestTx < 0; ty++)
                    for (int tx = 1; tx <= Size - 3 && bestTx < 0; tx++)
                        if (FootprintNonWater(terrain, tx, ty) && !OverlapsCorePad(L, tx, ty, 0) && CentreDist(L, tx, ty) >= 12.0)
                        { bestTx = tx; bestTy = ty; }
                if (bestTx < 0) { bestTx = ClampInt(L.CoreX + 16, 1, Size - 3); bestTy = ClampInt(L.CoreY, 1, Size - 3); }
            }
            SiteDef wn = new SiteDef(); wn.Kind = "water_node"; wn.Key = true; wn.Tx = bestTx; wn.Ty = bestTy;
            L.KeySites[0] = wn;

            // 2) power_node (16-24), civic_node (12-18), comms_node (20-30): 2 draws each.
            // world.keysite.power_node.ang ; world.keysite.power_node.rad
            PlaceRadialKey(w, terrain, L, 1, "power_node", 16, 24);
            // world.keysite.civic_node.ang ; world.keysite.civic_node.rad
            PlaceRadialKey(w, terrain, L, 2, "civic_node", 12, 18);
            // world.keysite.comms_node.ang ; world.keysite.comms_node.rad
            PlaceRadialKey(w, terrain, L, 3, "comms_node", 20, 30);
        }

        /// <summary>True when a Water tile lies within 2 tiles (Chebyshev) of the 2x2 footprint ("bank tile").</summary>
        static bool HasWaterWithin(byte[] terrain, int tx, int ty, int r)
        {
            for (int y = ty - r; y <= ty + 1 + r; y++)
            {
                if (y < 0 || y >= Size) continue;
                for (int x = tx - r; x <= tx + 1 + r; x++)
                {
                    if (x < 0 || x >= Size) continue;
                    if (terrain[y * Size + x] == (byte)TerrainKind.Water) return true;
                }
            }
            return false;
        }

        static bool KeySiteValid(byte[] terrain, ZoneLayout L, int slot, int tx, int ty)
        {
            if (!InsideMapMargin(tx, ty)) return false;
            if (!FootprintNonWater(terrain, tx, ty)) return false;
            if (OverlapsCorePad(L, tx, ty, 1)) return false;
            double d = CentreDist(L, tx, ty);
            if (d < 12.0) return false;
            for (int s = 0; s < slot; s++)
            {
                SiteDef o = L.KeySites[s];
                if (o == null) continue;
                if (FootDist(tx, ty, o.Tx, o.Ty) < 10.0) return false;
            }
            return true;
        }

        static void PlaceRadialKey(Rng w, byte[] terrain, ZoneLayout L, int slot, string kind, int rMin, int rMax)
        {
            double ang = w.Next() * TwoPi;                        // world.keysite.<kind>.ang
            int rad = w.NextInt(rMin, rMax);                      // world.keysite.<kind>.rad
            int tx = (int)Math.Floor(L.CentreX + Math.Cos(ang) * rad) - 1;
            int ty = (int)Math.Floor(L.CentreY + Math.Sin(ang) * rad) - 1;
            if (!KeySiteValid(terrain, L, slot, tx, ty))
            {
                double bestCost = double.MaxValue; int bx = -1, by = -1;
                for (int y = 1; y <= Size - 3; y++)
                {
                    for (int x = 1; x <= Size - 3; x++)
                    {
                        if (!KeySiteValid(terrain, L, slot, x, y)) continue;
                        double ddx = x + 1.0 - L.CentreX, ddy = y + 1.0 - L.CentreY;
                        double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                        double a = Math.Atan2(ddy, ddx);
                        double cost = Math.Abs(d - rad) + 0.35 * Math.Abs(WrapAngle(a - ang));
                        if (cost < bestCost - 1e-9) { bestCost = cost; bx = x; by = y; }
                    }
                }
                if (bx >= 0) { tx = bx; ty = by; }
                else
                {
                    // Defensive fallback: first non-water tile of the whole map outside the core pad.
                    bool found = false;
                    for (int y = 1; y <= Size - 3 && !found; y++)
                        for (int x = 1; x <= Size - 3 && !found; x++)
                        {
                            if (!InsideMapMargin(x, y) || !FootprintNonWater(terrain, x, y)) continue;
                            if (OverlapsCorePad(L, x, y, 0)) continue;
                            bool farEnough = true;
                            for (int s = 0; s < slot; s++)
                            {
                                SiteDef o = L.KeySites[s];
                                if (o != null && FootDist(x, y, o.Tx, o.Ty) < 6.0) { farEnough = false; break; }
                            }
                            if (!farEnough) continue;
                            tx = x; ty = y; found = true;
                        }
                }
            }
            SiteDef sdef = new SiteDef(); sdef.Kind = kind; sdef.Key = true; sdef.Tx = tx; sdef.Ty = ty;
            L.KeySites[slot] = sdef;
        }

        // ------------------------------------------------------------------ standard sites
        static int QuadrantOf(double dx, double dySouth)
        {
            if (dx >= 0) return dySouth < 0 ? 0 : 1;   // NE, SE
            return dySouth >= 0 ? 2 : 3;                // SW, NW
        }

        static void PlaceStandardSites(Rng w, byte[] terrain, ZoneLayout L)
        {
            // 1) kind picks: 9..11 distinct kinds weighted without replacement
            int pickCount = w.NextInt(9, 11);                      // world.sites.count
            bool[] used = new bool[DrawSites.Length];
            List<string> kinds = new List<string>();
            for (int i = 0; i < GuaranteedSites.Length; i++) kinds.Add(GuaranteedSites[i]);
            for (int i = 0; i < pickCount; i++)
            {
                double total = 0;
                for (int k = 0; k < DrawSites.Length; k++) if (!used[k]) total += DrawWeights[k];
                double r = w.Next() * total;                       // world.sites.pick.<i>
                double acc = 0; int chosen = -1;
                for (int k = 0; k < DrawSites.Length; k++)
                {
                    if (used[k]) continue;
                    acc += DrawWeights[k];
                    if (r < acc) { chosen = k; break; }
                }
                if (chosen < 0) { for (int k = DrawSites.Length - 1; k >= 0; k--) if (!used[k]) { chosen = k; break; } }
                used[chosen] = true;
                kinds.Add(DrawSites[chosen]);
            }

            int n = kinds.Count;
            SiteDef[] placed = new SiteDef[n];
            for (int i = 0; i < n; i++)
            {
                int q = i % 4;
                double ang = q * (Math.PI * 0.5) + w.Next() * (Math.PI * 0.5);   // world.sites.pos.<i>.a
                double rad = 14.0 + w.Next() * 26.0;                               // world.sites.pos.<i>.r
                int tx = (int)Math.Floor(L.CentreX + Math.Cos(ang) * rad) - 1;
                int ty = (int)Math.Floor(L.CentreY + Math.Sin(ang) * rad) - 1;
                if (!StandardSiteValid(terrain, L, placed, i, tx, ty, q, true))
                {
                    double winCentre = q * (Math.PI * 0.5) + Math.PI * 0.25;
                    if (!ScanStandardSite(terrain, L, placed, i, rad, ang, q, true, winCentre, out tx, out ty))
                    {
                        // Relax the quadrant if that quadrant has no valid tile at all.
                        if (!ScanStandardSite(terrain, L, placed, i, rad, ang, q, false, winCentre, out tx, out ty))
                        {
                            tx = ClampInt(L.CoreX, 1, Size - 3); ty = ClampInt(L.CoreY + 18, 1, Size - 3);
                        }
                    }
                }
                SiteDef s = new SiteDef(); s.Kind = kinds[i]; s.Key = false; s.Tx = tx; s.Ty = ty;
                placed[i] = s;
            }
            L.StandardSites = placed;
        }

        static bool StandardSiteValid(byte[] terrain, ZoneLayout L, SiteDef[] placed, int count, int tx, int ty, int quadrant, bool requireQuadrant)
        {
            if (!InsideMapMargin(tx, ty)) return false;
            if (!FootprintNonWater(terrain, tx, ty)) return false;
            if (OverlapsCorePad(L, tx, ty, 0)) return false;
            double d = CentreDist(L, tx, ty);
            if (d < 14.0 || d > 40.0) return false;
            if (requireQuadrant)
            {
                double dx = tx + 1.0 - L.CentreX, dy = ty + 1.0 - L.CentreY;
                if (QuadrantOf(dx, dy) != quadrant) return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (placed[i] == null) continue;
                if (FootDist(tx, ty, placed[i].Tx, placed[i].Ty) < 6.0) return false;
            }
            for (int k = 0; k < 4; k++)
            {
                SiteDef ks = L.KeySites[k];
                if (ks == null) continue;
                if (FootDist(tx, ty, ks.Tx, ks.Ty) < 4.0) return false;
            }
            return true;
        }

        static bool ScanStandardSite(byte[] terrain, ZoneLayout L, SiteDef[] placed, int count, double rad, double ang, int quadrant, bool requireQuadrant, double windowCentre, out int bestX, out int bestY)
        {
            double bestCost = double.MaxValue; bestX = -1; bestY = -1;
            for (int y = 1; y <= Size - 3; y++)
            {
                for (int x = 1; x <= Size - 3; x++)
                {
                    if (!StandardSiteValid(terrain, L, placed, count, x, y, quadrant, requireQuadrant)) continue;
                    double ddx = x + 1.0 - L.CentreX, ddy = y + 1.0 - L.CentreY;
                    double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                    double a = Math.Atan2(ddy, ddx);
                    double cost = Math.Abs(d - rad) + 0.35 * Math.Abs(WrapAngle(a - windowCentre));
                    if (cost < bestCost - 1e-9) { bestCost = cost; bestX = x; bestY = y; }
                }
            }
            return bestX >= 0;
        }

        // ------------------------------------------------------------------ decorate (render-only; not sim state)
        static bool NearAnySite(ZoneLayout L, int x, int y, int pad)
        {
            for (int k = 0; k < L.KeySites.Length; k++)
            {
                SiteDef s = L.KeySites[k];
                if (s != null && x >= s.Tx - pad && x <= s.Tx + 1 + pad && y >= s.Ty - pad && y <= s.Ty + 1 + pad) return true;
            }
            for (int k = 0; k < L.StandardSites.Length; k++)
            {
                SiteDef s = L.StandardSites[k];
                if (s != null && x >= s.Tx - pad && x <= s.Tx + 1 + pad && y >= s.Ty - pad && y <= s.Ty + 1 + pad) return true;
            }
            return false;
        }

        static int PickTreeKind(string biome, double roll, bool nearWater)
        {
            // R13 expanded set: 0 conifer, 1 broadleaf, 2 palm, 3 dead, 4 birch, 5 oak, 6 shrub/bush, 7 cypress/poplar, 8 cactus, 9 willow
            if (biome == "cold_temperate")
            {
                if (roll < 0.44) return 0;
                if (roll < 0.60) return 4;
                if (roll < 0.74) return 1;
                if (roll < 0.83) return 7;
                if (roll < 0.89) return 3;
                if (roll < 0.95) return 5;
                return 0;
            }
            if (biome == "arid")
            {
                if (nearWater && roll < 0.62) return 2;
                if (roll < 0.16) return 2;
                if (roll < 0.42) return 3;
                if (roll < 0.66) return 8;
                if (roll < 0.84) return 6;
                return 0;   // dry scrub conifer proxy
            }
            if (biome == "tropical")
            {
                if (roll < 0.40) return 2;
                if (roll < 0.62) return 1;
                if (roll < 0.78) return 5;
                if (roll < 0.88) return nearWater ? 9 : 6;
                if (roll < 0.94) return 3;
                return 2;
            }
            // temperate
            if (roll < 0.36) return 1;
            if (roll < 0.56) return 0;
            if (roll < 0.68) return 5;
            if (roll < 0.76) return 4;
            if (roll < 0.82) return 7;
            if (roll < 0.88) return 6;
            if (roll < 0.93) return 3;
            if (roll < 0.97) return nearWater ? 9 : 5;
            return 1;
        }

        /// <summary>R13: maps the decoration base category (0..9) to the extended prop model (0..31) by terrain context (zero RNG draws).</summary>
        static int ResolvePropKind(int baseKind, byte terrain, bool nearRoad, int ix, int iy, int zoneSeed)
        {
            double h = Hash01(ix, iy, zoneSeed + 0x5150);
            bool road = terrain == (byte)TerrainKind.Road, urban = terrain == (byte)TerrainKind.Urban;
            if (road)
            {
                switch (baseKind)
                {
                    case 0: return h < 0.22 ? 10 : 0;
                    case 1: return h < 0.45 ? 20 : (h < 0.70 ? 21 : 1);
                    case 2: return h < 0.40 ? 2 : (h < 0.72 ? 22 : 23);
                    case 3: return h < 0.50 ? 24 : 3;
                    default: return h < 0.40 ? 13 : (h < 0.70 ? 30 : 4);
                }
            }
            if (urban)
            {
                switch (baseKind)
                {
                    case 0: return h < 0.30 ? 29 : 0;
                    case 1: return h < 0.40 ? 20 : (h < 0.72 ? 21 : 12);
                    case 2: return h < 0.35 ? 2 : (h < 0.70 ? 22 : 23);
                    case 3: return h < 0.35 ? 24 : (h < 0.65 ? 18 : 3);
                    case 4: return h < 0.40 ? 13 : (h < 0.70 ? 30 : 4);
                    case 5: return h < 0.40 ? 15 : (h < 0.70 ? 14 : 5);
                    case 6: return h < 0.45 ? 26 : 6;
                    case 7: return h < 0.50 ? 14 : 7;
                    case 8: return h < 0.40 ? 31 : (h < 0.70 ? 10 : 8);
                    default: return h < 0.20 ? 9 : (h < 0.45 ? 17 : (h < 0.68 ? 16 : (h < 0.86 ? 25 : 19)));
                }
            }
            if (nearRoad)
            {
                switch (baseKind)
                {
                    case 0: return h < 0.50 ? 10 : (h < 0.80 ? 29 : 0);
                    case 1: return h < 0.50 ? 12 : (h < 0.80 ? 21 : 1);
                    case 2: return 2;
                    default: return h < 0.35 ? 30 : (h < 0.60 ? 27 : 4);
                }
            }
            if (baseKind == 9) return h < 0.35 ? 17 : (h < 0.62 ? 25 : 9);
            if (baseKind == 2) return 2;
            return h < 0.30 ? 27 : (h < 0.55 ? 28 : (h < 0.80 ? 30 : 4));
        }

        static bool SampleFieldTile(byte[] terrain, ZoneLayout L, int x, int y)
        {
            if (x < 1 || y < 1 || x > Size - 2 || y > Size - 2) return false;
            byte t = terrain[y * Size + x];
            if (t != (byte)TerrainKind.Land && t != (byte)TerrainKind.Green) return false;
            if (OverlapsCorePad(L, x, y, 1)) return false;
            if (NearAnySite(L, x, y, 2)) return false;
            return true;
        }

        /// <summary>Adds render-only decoration (fields, trees, props, massing, elevation) continuing the zone.world stream.</summary>
        public static void Decorate(WorldData data)
        {
            if (data == null || data.Elevation != null) return;   // idempotent
            Rng w = new Rng(data.RngStateAfterLayout);
            ZoneLayout L = data.Layout;
            byte[] terrain = data.Terrain;
            string biome = L.Biome, kind = L.Kind;
            int zoneSeed = data.ZoneSeed;

            // ---- Elevation: smooth hash/value noise shaped by terrain (ZERO RNG draws) ----
            float[] elev = new float[Size * Size];
            int es = zoneSeed ^ 0x0E1E7A7E;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    double h = Fbm(x / 18.0, y / 18.0, es);
                    double detail = ValueNoise(x / 5.0, y / 5.0, es + 53);
                    double dx = x + 0.5 - 48.0, dy = y + 0.5 - 48.0;
                    double edge = Math.Min(1.0, Math.Sqrt(dx * dx + dy * dy) / 46.0);
                    double v = 0.16 + 0.52 * h + 0.10 * detail + 0.14 * edge * edge;
                    byte t = terrain[i];
                    if (t == (byte)TerrainKind.Water) v = 0.05 + 0.03 * h;
                    else if (t == (byte)TerrainKind.Road || t == (byte)TerrainKind.Urban) v = 0.30 + 0.10 * h + 0.04 * detail;
                    if (v < 0.0) v = 0.0; else if (v > 1.0) v = 1.0;
                    elev[i] = (float)v;
                }
            }
            data.Elevation = elev;

            int[] waterDist = DistanceField(terrain, (byte)TerrainKind.Water, 5);

            // ---- Fields: world.decor.field.<i>.{x,y,w,h,rot,crop} ----
            int fieldMin, fieldMax;
            if (kind == "rural") { fieldMin = 6; fieldMax = 10; }
            else if (kind == "town") { fieldMin = 4; fieldMax = 7; }
            else if (kind == "industrial") { fieldMin = 2; fieldMax = 4; }
            else { fieldMin = 2; fieldMax = 4; }
            int fieldAttempts = w.NextInt(fieldMin, fieldMax);
            for (int i = 0; i < fieldAttempts; i++)
            {
                double fx = 6.0 + w.Next() * 84.0;
                double fy = 6.0 + w.Next() * 84.0;
                double fw = 2.5 + w.Next() * 4.5;
                double fh = 2.5 + w.Next() * 4.5;
                double frot = w.Next() * TwoPi;
                int crop = (int)Math.Floor(w.Next() * 4.0);
                if (crop > 3) crop = 3;
                bool ok = SampleFieldTile(terrain, L, (int)fx, (int)fy);
                if (ok)
                {
                    double r = Math.Min(fw, fh) * 0.32;
                    for (int s = 0; s < 4 && ok; s++)
                    {
                        double ang = frot + s * (Math.PI * 0.5);
                        int sx = (int)(fx + Math.Cos(ang) * r), sy = (int)(fy + Math.Sin(ang) * r);
                        if (!SampleFieldTile(terrain, L, sx, sy)) ok = false;
                    }
                }
                if (!ok) continue;
                FieldParcel fp = new FieldParcel();
                fp.X = fx; fp.Y = fy; fp.W = fw; fp.H = fh; fp.Rot = frot; fp.Crop = crop;
                data.Fields.Add(fp);
            }

            // ---- Trees: world.decor.tree.<i>.{x,y,kind,scale} (<= 600 accepted) ----
            int treeTarget = 1300 + w.NextInt(0, 300);
            for (int i = 0; i < treeTarget && data.Trees.Count < 600; i++)
            {
                double tx = 1.5 + w.Next() * 93.0;
                double ty = 1.5 + w.Next() * 93.0;
                double kroll = w.Next();
                double sc = 0.65 + w.Next() * 0.75;
                int ix = (int)tx, iy = (int)ty;
                byte t = terrain[iy * Size + ix];
                if (t != (byte)TerrainKind.Green && t != (byte)TerrainKind.Land) continue;
                if (OverlapsCorePad(L, ix, iy, 1) || NearAnySite(L, ix, iy, 1)) continue;
                if (t == (byte)TerrainKind.Land)
                {
                    // scattered trees only where the woodland noise is high
                    double wood = ValueNoise(ix / 9.0, iy / 9.0, zoneSeed ^ 0x7EE5);
                    if (wood < 0.55 || Hash01(ix, iy, zoneSeed + 7) < 0.50) continue;
                }
                else if (kroll > 0.985)
                {
                    // tiny clearing in dense forest
                    continue;
                }
                TreeInst ti = new TreeInst();
                ti.X = tx; ti.Y = ty; ti.Scale = sc;
                ti.Kind = PickTreeKind(biome, kroll, waterDist[iy * Size + ix] <= 3);
                data.Trees.Add(ti);
            }

            // ---- Props: world.decor.prop.<i>.{x,y,rot,kind} (<= 220 accepted) ----
            int propTarget = 480 + w.NextInt(0, 160);
            for (int i = 0; i < propTarget && data.Props.Count < 220; i++)
            {
                double tx = 1.5 + w.Next() * 93.0;
                double ty = 1.5 + w.Next() * 93.0;
                double rot = w.Next() * TwoPi;
                int kindP = w.NextInt(0, 9);
                int ix = (int)tx, iy = (int)ty;
                byte t = terrain[iy * Size + ix];
                if (t == (byte)TerrainKind.Water) continue;
                if (OverlapsCorePad(L, ix, iy, 1) || NearAnySite(L, ix, iy, 1)) continue;
                bool nearRoad = HasNeighbourTerrain(terrain, ix, iy, (byte)TerrainKind.Road, 1);
                if (t == (byte)TerrainKind.Road)
                {
                    if (kindP > 4) continue;                 // lamp, barrier, wreck_car, container, rubble
                }
                else if (t == (byte)TerrainKind.Urban)
                {
                    if (Hash01(ix, iy, zoneSeed + 31) < 0.15) continue;
                }
                else if (nearRoad)
                {
                    if (kindP != 0 && kindP != 1 && kindP != 2 && kindP != 4) continue;
                }
                else
                {
                    // Open green/land: only occasional rubble, wrecks or flags
                    if (kindP != 4 && kindP != 2 && kindP != 9) continue;
                    if (Hash01(ix, iy, zoneSeed + 43) < 0.72) continue;
                }
                PropInst p = new PropInst(); p.X = tx; p.Y = ty; p.Rot = rot; p.Kind = ResolvePropKind(kindP, t, nearRoad, ix, iy, zoneSeed);
                data.Props.Add(p);
            }

            // ---- Background urban massing: world.decor.lot.<i>.{idx,w,d,kind,h,rot} ----
            List<int> urbanTiles = new List<int>();
            for (int y = 1; y <= Size - 2; y++)
                for (int x = 1; x <= Size - 2; x++)
                    if (terrain[y * Size + x] == (byte)TerrainKind.Urban) urbanTiles.Add(y * Size + x);
            int lotTarget = 260 + w.NextInt(0, 100);
            bool[] occupied = new bool[Size * Size];
            if (urbanTiles.Count > 0)
            {
                for (int i = 0; i < lotTarget; i++)
                {
                    int pick = w.NextInt(0, urbanTiles.Count - 1);       // world.decor.lot.<i>.idx
                    double ww = 1.5 + w.Next() * 1.6;                     // world.decor.lot.<i>.w
                    double dd = 1.5 + w.Next() * 1.6;                     // world.decor.lot.<i>.d
                    double kr = w.Next();                                 // world.decor.lot.<i>.kind
                    // R13 massing kinds: 0 house, 1 midrise, 2 shed, 3 civic, 4 apartment block, 5 warehouse, 6 chapel, 7 factory, 8 petrol station, 9 tower
                    int mkind = kr < 0.40 ? 0 : (kr < 0.60 ? 1 : (kr < 0.70 ? 2 : (kr < 0.77 ? 3 : (kr < 0.86 ? 4 : (kr < 0.91 ? 5 : (kr < 0.94 ? 6 : (kr < 0.97 ? 7 : (kr < 0.985 ? 8 : 9))))))));
                    double hr = w.Next();
                    double hh;
                    if (mkind == 0) hh = 0.9 + hr * 0.7;
                    else if (mkind == 1) hh = 1.8 + hr * 1.8;
                    else if (mkind == 2) hh = 0.8 + hr * 0.5;
                    else if (mkind == 3) hh = 1.5 + hr * 1.2;
                    else if (mkind == 4) hh = 1.5 + hr * 1.0;
                    else if (mkind == 5) hh = 0.9 + hr * 0.5;
                    else if (mkind == 6) hh = 1.7 + hr * 0.9;
                    else if (mkind == 7) hh = 1.2 + hr * 0.8;
                    else if (mkind == 8) hh = 0.9 + hr * 0.4;
                    else hh = 2.7 + hr * 1.1;                             // world.decor.lot.<i>.h
                    double rot = w.Next() * TwoPi;                        // world.decor.lot.<i>.rot
                    int tx = urbanTiles[pick] % Size, ty = urbanTiles[pick] / Size;
                    // Loose 2x2 lot footprint must be Urban, outside the core pad, >= 2 tiles from any site.
                    // A 4x4 occupancy ring keeps neighbouring lots from touching.
                    bool ok = true;
                    for (int yy = ty; yy <= ty + 1 && ok; yy++)
                    {
                        for (int xx = tx; xx <= tx + 1 && ok; xx++)
                        {
                            if (xx < 1 || yy < 1 || xx > Size - 2 || yy > Size - 2) { ok = false; break; }
                            int idx2 = yy * Size + xx;
                            if (terrain[idx2] != (byte)TerrainKind.Urban) ok = false;
                            else if (OverlapsCorePad(L, xx, yy, 0)) ok = false;
                            else if (NearAnySite(L, xx, yy, 2)) ok = false;
                        }
                    }
                    if (!ok) continue;
                    for (int yy = ty - 1; yy <= ty + 2 && ok; yy++)
                    {
                        for (int xx = tx - 1; xx <= tx + 2 && ok; xx++)
                        {
                            if (xx < 0 || yy < 0 || xx >= Size || yy >= Size) continue;
                            if (occupied[yy * Size + xx]) ok = false;
                        }
                    }
                    if (!ok) continue;
                    for (int yy = ty - 1; yy <= ty + 2; yy++)
                    {
                        for (int xx = tx - 1; xx <= tx + 2; xx++)
                        {
                            if (xx < 0 || yy < 0 || xx >= Size || yy >= Size) continue;
                            occupied[yy * Size + xx] = true;
                        }
                    }
                    MassingInst mi = new MassingInst();
                    mi.X = tx + 0.5; mi.Y = ty + 0.5; mi.W = ww; mi.D = dd; mi.H = hh; mi.Rot = rot; mi.Kind = mkind;
                    data.Massing.Add(mi);
                }
            }
        }

        static bool HasNeighbourTerrain(byte[] terrain, int x, int y, byte kind, int r)
        {
            for (int yy = y - r; yy <= y + r; yy++)
            {
                if (yy < 0 || yy >= Size) continue;
                for (int xx = x - r; xx <= x + r; xx++)
                {
                    if (xx < 0 || xx >= Size) continue;
                    if (terrain[yy * Size + xx] == kind) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ layout hash (A4 golden)
        public static string LayoutHash(WorldData data)
        {
            StringBuilder sb = new StringBuilder(512);
            ZoneLayout L = data.Layout;
            sb.Append(L.Biome).Append('|').Append(L.Kind).Append('|').Append(L.PopInit.ToString(CultureInfo.InvariantCulture));
            sb.Append('|').Append(L.IsHome ? '1' : '0');
            sb.Append('|').Append(L.CentreX.ToString("0.####", CultureInfo.InvariantCulture)).Append(',').Append(L.CentreY.ToString("0.####", CultureInfo.InvariantCulture));
            for (int g = 0; g < 4; g++) sb.Append("|G").Append(L.GateX[g].ToString(CultureInfo.InvariantCulture)).Append(',').Append(L.GateY[g].ToString(CultureInfo.InvariantCulture));
            for (int k = 0; k < 4; k++)
            {
                SiteDef s = L.KeySites[k];
                sb.Append("|K").Append(s.Kind).Append(',').Append(s.Tx.ToString(CultureInfo.InvariantCulture)).Append(',').Append(s.Ty.ToString(CultureInfo.InvariantCulture));
            }
            for (int i = 0; i < L.StandardSites.Length; i++)
            {
                SiteDef s = L.StandardSites[i];
                sb.Append("|S").Append(s.Kind).Append(',').Append(s.Tx.ToString(CultureInfo.InvariantCulture)).Append(',').Append(s.Ty.ToString(CultureInfo.InvariantCulture));
            }
            return Fnv.Hex64(Fnv.Fnv1a64(sb.ToString()));
        }
    }
}

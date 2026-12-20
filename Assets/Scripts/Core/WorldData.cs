using System;
using System.Collections.Generic;

namespace RecoveryTide.Core
{
    /// <summary>Gameplay terrain raster classes (GDD 2.3).</summary>
    public enum TerrainKind { Land = 0, Green = 1, Road = 2, Urban = 3, Water = 4 }

    /// <summary>Per-zone strategic metadata (GDD 2.2): biome, kind, pop_init.</summary>
    public class ZoneMeta
    {
        public string Biome;   // cold_temperate | temperate | arid | tropical
        public string Kind;    // metro | town | rural | industrial
        public int PopInit;
    }

    /// <summary>A 2x2 recovery site / key site footprint (top-left tile).</summary>
    public class SiteDef
    {
        public string Kind;
        public bool Key;
        public int Tx, Ty;
    }

    /// <summary>Deterministic zone layout (drawn from zone.world, stored compactly by the sim).</summary>
    public class ZoneLayout
    {
        public string Biome, Kind;
        public int PopInit;
        public bool IsHome;
        public double CentreX, CentreY;      // fractional tile
        public int CoreX, CoreY;             // floor(CentreX/Y): 13x11 core pad centred here
        public int[] GateX = new int[4];     // N, E, S, W infiltration vector tiles
        public int[] GateY = new int[4];
        public SiteDef[] KeySites = new SiteDef[4];       // water_node, power_node, civic_node, comms_node
        public SiteDef[] StandardSites = new SiteDef[0];  // 12..14: fuel_depot, warehouse, machine, drawn...
    }

    public class RoadCurve
    {
        public int Kind;                     // 0 arterial, 1 spine, 2 side street, 3 lane, 4 bridge
        public double Width;
        public List<double> X = new List<double>();
        public List<double> Y = new List<double>();
    }

    public class WaterCurve
    {
        public bool Lake;                    // false: river ribbon centreline; true: lake polygon
        public double Width;
        public List<double> X = new List<double>();
        public List<double> Y = new List<double>();
    }

    public class FieldParcel { public double X, Y, W, H, Rot; public int Crop; }
    public class TreeInst { public double X, Y, Scale; public int Kind; }           // 0 conifer, 1 broadleaf, 2 palm, 3 dead
    public class PropInst { public double X, Y, Rot; public int Kind; }             // 0 lamp..9 flag (see TECH_SPEC 3.4)
    public class MassingInst { public double X, Y, W, D, H, Rot; public int Kind; } // 0 house, 1 midrise, 2 shed, 3 civic

    /// <summary>
    /// Full 96x96 zone world data (GDD 2.3): gameplay raster (Terrain) + layout (POIs, gates, centre) +
    /// render-only feature lists (Decorate). Feature lists are never serialised: regenerate from
    /// (campaignSeed, c, k, r, z) via WorldGen.Generate.
    /// </summary>
    public class WorldData
    {
        public const int Size = 96;

        public int Width = 96;
        public int Height = 96;
        public int ZoneSeed;
        public int C, K, R, Z;
        public ZoneMeta Meta;
        public ZoneLayout Layout;
        public bool IsHome;

        public byte[] Terrain;               // 96*96 TerrainKind, index y*96+x
        public float[] Elevation;            // 96*96 render displacement 0..1 (Decorate; cosmetic)
        public uint RngStateAfterLayout;     // stream hand-off BuildBase -> Decorate (not saved)

        public List<RoadCurve> Roads = new List<RoadCurve>();
        public List<WaterCurve> Waters = new List<WaterCurve>();
        public float[] Tint;                 // 96*96 paint helper mask 0..1 = "urbanness" (render only)
        public List<FieldParcel> Fields = new List<FieldParcel>();
        public List<TreeInst> Trees = new List<TreeInst>();
        public List<PropInst> Props = new List<PropInst>();
        public List<MassingInst> Massing = new List<MassingInst>();

        public static int Idx(int x, int y) { return y * 96 + x; }

        public bool InMap(int x, int y) { return x >= 0 && y >= 0 && x < 96 && y < 96; }

        /// <summary>Terrain class at tile (x,y); -1 outside the map.</summary>
        public int TerrainAt(int x, int y)
        {
            if (x < 0 || y < 0 || x >= 96 || y >= 96) return -1;
            return Terrain != null ? Terrain[y * 96 + x] : (int)TerrainKind.Land;
        }

        public bool IsWater(int x, int y) { return TerrainAt(x, y) == (int)TerrainKind.Water; }

        /// <summary>Debug dump of the raster (96 lines of single digits).</summary>
        public string RasterText()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(96 * 98);
            for (int y = 0; y < 96; y++)
            {
                for (int x = 0; x < 96; x++) sb.Append((char)('0' + Terrain[y * 96 + x]));
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}

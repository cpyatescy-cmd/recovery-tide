using System;
using System.Collections.Generic;
using System.Globalization;

namespace RecoveryTide.Core
{
    /// <summary>
    /// Campaign structure constants and id math (GDD section 2.2). Order is always (c, k, r, z) ascending.
    /// 3 continents x 3 countries x 3 regions x 5 zones = 135 zones / 27 regions / 9 countries / 3 continents.
    /// </summary>
    public static class Ids
    {
        public const int Continents = 3;
        public const int CountriesPerContinent = 3;
        public const int RegionsPerCountry = 3;
        public const int ZonesPerRegion = 5;
        public const int CountryCount = 9;
        public const int RegionCount = 27;
        public const int ZoneCount = 135;
        public const int KeySiteIdBase = 100;   // key sites use ids 100..103, standard sites 0..13 (TECH_SPEC C5)
        public const int EdgeCount = 8;

        public const int HomeContinent = 0;
        public const int HomeCountry = 0;
        public const int HomeRegion = 0;
        public const int HomeZoneSlot = 0;
        public const int HomeZoneId = 0;

        // Edge order E0..E7 (GDD section 6.1): spokes 0-1, 0-2, 0-3, 0-4 then ring 1-2, 2-3, 3-4, 4-1.
        public static readonly int[] EdgeA = new int[] { 0, 0, 0, 0, 1, 2, 3, 4 };
        public static readonly int[] EdgeB = new int[] { 1, 2, 3, 4, 2, 3, 4, 1 };
        public static readonly double[] EdgeExposure = new double[] { 0.07, 0.07, 0.07, 0.07, 0.11, 0.11, 0.11, 0.11 };

        public static int ZoneId(int c, int k, int r, int z) { return ((c * 3 + k) * 3 + r) * 5 + z; }
        public static int RegionId(int c, int k, int r) { return (c * 3 + k) * 3 + r; }
        public static int CountryId(int c, int k) { return c * 3 + k; }

        public static int ZoneC(int id) { return id / 45; }
        public static int ZoneK(int id) { return (id / 15) % 3; }
        public static int ZoneR(int id) { return (id / 5) % 3; }
        public static int ZoneZ(int id) { return id % 5; }

        public static int ZoneIdOfRegionSlot(int regionId, int z) { return regionId * 5 + z; }
        public static int RegionOfZone(int zoneId) { return zoneId / 5; }
        public static int CountryOfZone(int zoneId) { return zoneId / 15; }
        public static int ContinentOfZone(int zoneId) { return zoneId / 45; }
        public static int RegionC(int id) { return id / 9; }
        public static int RegionK(int id) { return (id / 3) % 3; }
        public static int RegionR(int id) { return id % 3; }
        public static int CountryC(int id) { return id / 3; }
        public static int CountryK(int id) { return id % 3; }

        /// <summary>Key-site order used everywhere (key_restored[0..3], K count, site ids 100..103).</summary>
        public static readonly string[] KeySiteKinds = new string[] { "water_node", "power_node", "civic_node", "comms_node" };
        public static int KeySiteIndex(string kind)
        {
            for (int i = 0; i < KeySiteKinds.Length; i++) if (KeySiteKinds[i] == kind) return i;
            return -1;
        }
        /// <summary>Unit-kind order used by Garrison[9], GP weights and unit tables.</summary>
        public static readonly string[] UnitKinds = new string[] { "eng", "sec", "med", "trk", "apc", "ifv", "rig", "drone", "hel" };
    }

    /// <summary>Fixed campaign names (GDD section 2.2 / 17.2) and derived zone names.</summary>
    public static class CampaignNames
    {
        public static readonly string[] Continents = new string[] { "Meridia", "Kaskara", "Verdania" };

        public static readonly string[] Countries = new string[]
        {
            "Lotharingia", "Ostrelia", "Vannmark",
            "Azharat", "Numir", "Qashar",
            "Suvarna", "Halcyon", "Pelagis"
        };

        // Index = (c*3 + k)*3 + r. Home country Lotharingia's three regions are fixed; the other 24 come
        // from the pool below in (c,k,r) order without replacement starting at pool index 0 (GDD 17.2).
        public static readonly string[] HomeRegions = new string[] { "Senne Basin", "Kempen Corridor", "Ardennes Belt" };

        public static readonly string[] RegionPool = new string[]
        {
            "Ems Plain", "Weser Valley", "Harz Foothills", "Oder Flats", "Vistula Bend", "Sudeten Pass",
            "Wadi Nur", "Sahel Gate", "Atlas Foothills", "Cyrenaic Shelf", "Red Dune Belt", "Salt Pan Reach",
            "Siwa Belt", "Rif Corridor", "Tell Plateau",
            "Suvarna Delta", "Halcyon Straits", "Pelagic Coast", "Ternate Basin", "Mahala Ridge", "Anam Shelf",
            "Irra Reach", "Kora Uplands", "Selat Coast"
        };

        static readonly string[] RegionNamesCache = BuildRegionNames();

        static string[] BuildRegionNames()
        {
            string[] names = new string[Ids.RegionCount];
            int pool = 0;
            for (int c = 0; c < 3; c++)
            {
                for (int k = 0; k < 3; k++)
                {
                    for (int r = 0; r < 3; r++)
                    {
                        int rid = Ids.RegionId(c, k, r);
                        if (c == 0 && k == 0) names[rid] = HomeRegions[r];
                        else names[rid] = RegionPool[pool++];
                    }
                }
            }
            return names;
        }

        public static string ContinentName(int c) { return Continents[c]; }
        public static string CountryName(int c, int k) { return Countries[c * 3 + k]; }
        public static string CountryNameById(int id) { return Countries[id]; }
        public static string RegionName(int c, int k, int r) { return RegionNamesCache[Ids.RegionId(c, k, r)]; }
        public static string RegionNameById(int regionId) { return RegionNamesCache[regionId]; }

        public static string ZoneShortSuffix(int z)
        {
            switch (z)
            {
                case 1: return "N";
                case 2: return "E";
                case 3: return "S";
                case 4: return "W";
                default: return "";
            }
        }

        public static string ZoneName(int c, int k, int r, int z)
        {
            if (c == 0 && k == 0 && r == 0 && z == 0) return "Senne Quarter";
            string region = RegionName(c, k, r);
            switch (z)
            {
                case 0: return region + " Centre";
                case 1: return region + " North";
                case 2: return region + " East";
                case 3: return region + " South";
                case 4: return region + " West";
                default: return region;
            }
        }

        public static string ZoneNameById(int zoneId)
        {
            return ZoneName(Ids.ZoneC(zoneId), Ids.ZoneK(zoneId), Ids.ZoneR(zoneId), Ids.ZoneZ(zoneId));
        }
    }

    /// <summary>Player UI settings stored in the save (non-digest, GDD section 14.4 "settings(ui)").</summary>
    public class UiSettings
    {
        public double MasterVolume = 0.8;
        public double SfxVolume = 0.8;
        public double MusicVolume = 0.6;
        public double AmbienceVolume = 0.5;
        public double UiScale = 1.0;
        public bool EdgeTint = true;
        public bool HintsOn = true;

        public UiSettings Clone()
        {
            UiSettings s = new UiSettings();
            s.MasterVolume = MasterVolume; s.SfxVolume = SfxVolume; s.MusicVolume = MusicVolume;
            s.AmbienceVolume = AmbienceVolume; s.UiScale = UiScale; s.EdgeTint = EdgeTint; s.HintsOn = HintsOn;
            return s;
        }
    }

    /// <summary>Small deterministic helpers shared by Core / Sim (C#5 compatible, culture-invariant).</summary>
    public static class Num
    {
        public static double Clamp(double v, double a, double b) { return v < a ? a : (v > b ? b : v); }
        public static int ClampInt(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }
        public static double Frac(double v) { return v - Math.Floor(v); }
        public static double R4(double v) { return Math.Round(v, 4, MidpointRounding.AwayFromZero); }
        public static string Inv(double v) { return v.ToString("G17", CultureInfo.InvariantCulture); }
        public static string Inv4(double v) { return R4(v).ToString("0.####", CultureInfo.InvariantCulture); }
    }
}

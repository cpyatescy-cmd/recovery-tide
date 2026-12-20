using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RecoveryTide.Core;

namespace RecoveryTide.Tests
{
    /// <summary>
    /// Fast standalone Core tests (compiled with csc against Assets/Scripts/Core/*.cs only).
    /// R6a suite:
    ///  - Rng / FNV / seeds / names (A4 part);
    ///  - A5 content parity: Balance tables vs an independent hard-coded copy of GDD 17.1 / 4-8 tables
    ///    (prints CONTENT CHECKS / CONTENT MISMATCHES);
    ///  - WorldGen invariants across all 135 zones & seeds, seed sensitivity &gt;= 95 %, home golden
    ///    LayoutHash, draw-stream replay audit (tag register), decoration richness/caps, determinism;
    ///  - WorldPainter determinism/size/palette/night/state tints/preview/richness;
    ///  - save schema v1 validation vectors (R6a-3);
    ///  - refusal-string table checks against GDD 17.3 (R6a-3);
    ///  - draw-tag register audit (Core strict, Sim informational) (R6a-3);
    ///  - A6 hygiene scan (comments stripped).
    /// Markers: "[CoreTests] PASS/FAIL name", "CORE TESTS PASSED", exit code 0/1.
    /// </summary>
    public static class CoreTests
    {
        static int passed = 0, failed = 0;
        static readonly List<string> failures = new List<string>();

        // A5 parity counters
        static int contentChecks = 0, contentMismatches = 0;
        static readonly List<string> mismatchSamples = new List<string>();

        // Frozen golden layout hash for the home zone (seed 20261218, c=0,k=0,r=0,z=0) - R6a-2 / TECH_SPEC 11.
        public const string HomeGoldenLayoutHash = "caa20aba3e47e345";
        public const string HomeGoldenZoneSeed = "-218110717";

        static void Check(string name, bool ok, string detail)
        {
            if (ok) { passed++; Console.WriteLine("[CoreTests] PASS " + name); }
            else
            {
                failed++;
                if (detail != null && detail.Length > 420) detail = detail.Substring(0, 420) + "...";
                string line = name + (detail != null && detail.Length > 0 ? " :: " + detail : "");
                failures.Add(line);
                Console.WriteLine("[CoreTests] FAIL " + line);
            }
        }
        static void Check(string name, bool ok) { Check(name, ok, ""); }

        static void Info(string text) { Console.WriteLine("[CoreTests] INFO " + text); }
        static void MismatchSample(string text) { if (mismatchSamples.Count < 10) mismatchSamples.Add(text); }

        public static int Main(string[] args)
        {
            Console.WriteLine("[CoreTests] Recovery Tide core tests (R6a suite)");
            TestRng();
            TestSeeds();
            TestBalanceBasics();
            TestContentParity();
            TestWorldLayouts();
            TestDecoration();
            TestPainter();
            TestSaveSchemaVectors();
            TestRefusalStrings();
            TestDrawTagAudit();
            TestHygiene();

            Console.WriteLine("[CoreTests] passed=" + passed + " failed=" + failed);
            if (failed > 0)
            {
                Console.WriteLine("CORE TESTS FAILED");
                for (int i = 0; i < failures.Count; i++) Console.WriteLine("  - " + failures[i]);
                return 1;
            }
            Console.WriteLine("CORE TESTS PASSED");
            return 0;
        }

        // ================================================================== RNG (A4)
        static void TestRng()
        {
            Rng r = new Rng(1);
            uint v1 = r.NextUInt();
            uint v2 = r.NextUInt();
            Check("rng.xorshift32.vector", v1 == 270369u && v2 == 67634689u, "got " + v1 + "," + v2);
            Rng r2 = new Rng(1);
            double a = r2.Next();
            Check("rng.next.unit-range", Math.Abs(a - (270369u / 4294967296.0)) < 1e-15 && a >= 0.0 && a < 1.0);
            Rng r3 = new Rng(unchecked((int)0x80000000u));
            bool inRange = true;
            for (int i = 0; i < 5000; i++) { int x = r3.NextInt(-6, 6); if (x < -6 || x > 6) inRange = false; }
            Check("rng.nextint.inclusive-range", inRange);
            Rng r4 = new Rng(12345);
            for (int i = 0; i < 7; i++) r4.NextUInt();
            int st = r4.State;
            uint n1 = r4.NextUInt(); uint n2 = r4.NextUInt();
            Rng r5 = new Rng(999); r5.State = st;
            Check("rng.state.save-restore", r5.NextUInt() == n1 && r5.NextUInt() == n2);
            Rng z = new Rng(0);
            Check("rng.zero-state-remapped", z.StateU == 0x9E3779B9u);
            z.StateU = 0; Check("rng.zero-setter-remapped", z.StateU == 0x9E3779B9u);
            // NextInt bounds inclusive & single draw consumption
            Rng d1 = new Rng(777), d2 = new Rng(777);
            int pick = d1.NextInt(9, 11); d2.Next();
            Check("rng.nextint.single-draw", pick >= 9 && pick <= 11 && d1.StateU == d2.StateU);
        }

        // ================================================================== FNV / seeds / names
        static void TestSeeds()
        {
            uint f = Fnv.Fnv1a32("RT:20261218:0:0:0:0");
            Check("fnv.zone-seed.formula", Seeds.ZoneSeed(Seeds.DefaultCampaignSeed, 0, 0, 0, 0) == unchecked((int)f));
            Check("fnv.region-seed.formula", Seeds.RegionSeed(20261218, 1, 2, 0) == unchecked((int)Fnv.Fnv1a32("RT:20261218:1:2:0")));
            Check("fnv.country-seed.formula", Seeds.CountrySeed(20261218, 2, 1) == unchecked((int)Fnv.Fnv1a32("RT:20261218:2:1")));
            Check("fnv.fnv1a32.known", Fnv.Fnv1a32("") == 2166136261u && Fnv.Fnv1a32("a") == 0xE40C292Cu, "a=" + Fnv.Fnv1a32("a").ToString("x8"));
            Check("fnv.fnv1a64.known", Fnv.Fnv1a64("") == 14695981039346656037ul && Fnv.Fnv1a64("a") == 0xAF63DC4C8601EC8Cul, "a=" + Fnv.Fnv1a64("a").ToString("x16"));
            Check("fnv.hex64", Fnv.Hex64(0ul) == "0000000000000000" && Fnv.Hex64(0xABCDEF0123456789ul) == "abcdef0123456789");
            Check("seeds.salts", Salts.ZoneWorld == 0x574F524Cu && Salts.ZoneRaid == 0x52414944u && Salts.ZoneLoot == 0x4C4F4F54u && Salts.ZoneEvents == 0x45564E54u && Salts.RegionRng == 0x5245474Eu && Salts.CountryCyber == 0x43594252u && Salts.GlobeRogue == 0x524F4755u);
            int z0 = Seeds.ZoneSeed(20261218, 0, 0, 0, 0);
            int s0 = Seeds.ZoneStream(z0, Salts.ZoneWorld);
            Check("seeds.stream.xor", s0 == unchecked((int)(unchecked((uint)z0) ^ Salts.ZoneWorld)));
            Check("seeds.home-zone-seed-golden", z0.ToString(CultureInfo.InvariantCulture) == HomeGoldenZoneSeed, "seed=" + z0);
            Check("seeds.globe-stream", Seeds.GlobeStream(20261218) == (20261218 ^ unchecked((int)0x524F4755u)));
            HashSet<int> zoneSeeds = new HashSet<int>();
            for (int i = 0; i < 135; i++) zoneSeeds.Add(Seeds.ZoneSeed(20261218, Ids.ZoneC(i), Ids.ZoneK(i), Ids.ZoneR(i), Ids.ZoneZ(i)));
            Check("seeds.zone-distinct-135", zoneSeeds.Count == 135, "distinct=" + zoneSeeds.Count);
            Check("names.counts", CampaignNames.Continents.Length == 3 && CampaignNames.Countries.Length == 9 && CampaignNames.RegionPool.Length == 24);
            HashSet<string> rn = new HashSet<string>();
            for (int i = 0; i < 27; i++) rn.Add(CampaignNames.RegionNameById(i));
            Check("names.regions-27-distinct", rn.Count == 27, "distinct=" + rn.Count);
            Check("names.home", CampaignNames.ZoneNameById(0) == "Senne Quarter" && CampaignNames.RegionNameById(0) == "Senne Basin" && CampaignNames.CountryName(0, 0) == "Lotharingia" && CampaignNames.ContinentName(0) == "Meridia");
            Check("names.derived-zones", CampaignNames.ZoneName(0, 0, 1, 0) == "Kempen Corridor Centre" && CampaignNames.ZoneName(0, 0, 1, 4) == "Kempen Corridor West");
            Check("names.continents", string.Join(",", CampaignNames.Continents) == "Meridia,Kaskara,Verdania");
            Check("names.countries", string.Join(",", CampaignNames.Countries) == "Lotharingia,Ostrelia,Vannmark,Azharat,Numir,Qashar,Suvarna,Halcyon,Pelagis");
            Check("ids.roundtrip", Ids.ZoneId(2, 1, 0, 3) == 108 && Ids.ZoneC(108) == 2 && Ids.ZoneK(108) == 1 && Ids.ZoneR(108) == 0 && Ids.ZoneZ(108) == 3);
            Check("ids.counts", Ids.ZoneCount == 135 && Ids.RegionCount == 27 && Ids.CountryCount == 9 && Ids.Continents == 3 && Ids.ZoneId(0, 0, 0, 0) == 0 && Ids.RegionId(2, 2, 2) == 26);
            Check("ids.edges", Ids.EdgeA.Length == 8 && Ids.EdgeA[7] == 4 && Ids.EdgeB[7] == 1 && Ids.EdgeExposure[0] == 0.07 && Ids.EdgeExposure[4] == 0.11);
            Check("ids.keysite-order", Ids.KeySiteIndex("water_node") == 0 && Ids.KeySiteIndex("comms_node") == 3 && Ids.KeySiteIdBase == 100);
            Check("ids.unit-kinds", string.Join(",", Ids.UnitKinds) == "eng,sec,med,trk,apc,ifv,rig,drone,hel");
        }

        // ================================================================== Balance basics (scaffold checks kept)
        static void TestBalanceBasics()
        {
            Check("balance.time", Balance.DT == 0.05 && Balance.TICKS_PER_SEC == 20 && Math.Abs(Balance.DT * Balance.TICKS_PER_SEC - 1.0) < 1e-12 && Balance.DAY_SEC == 180 && Balance.TICKS_PER_DAY == 3600);
            string keys = string.Join(",", Balance.RESOURCE_KEYS);
            Check("balance.resource-keys", keys == "food,water,med,mats,fuel,ammo,parts,pers", keys);
            Check("balance.start-stock", Balance.START_STOCK.Length == 8 && Balance.START_STOCK[0] == 40 && Balance.START_STOCK[3] == 90 && Balance.START_STOCK[7] == 26);
            Check("balance.camera", Balance.ORTHO_SIZE_FACTOR == 0.62 && Balance.BAND_MIN[1] == 210 && Balance.BAND_MAX[4] == 2000 && Balance.TIER_FIT[1] == 484 && Balance.TIER_LOCK[1] == 205 && Balance.TIER_LOCK[4] == 1395);
            Check("balance.packages", Balance.PACKAGE_STANDARD_ZONE.Length == 8 && Balance.PACKAGE_STANDARD_ZONE[7] == 24 && Balance.TASK_FORCE_OP_SECS == 360 && Balance.TRANSIT_NEW_REGION == 180);
            Check("balance.boards", Balance.RegionNodeX.Length == 5 && Balance.RegionNodeX[2] == 180 && Balance.RegionNodeY[1] == 180 && Balance.NationalNodeY[0] == 340 && Balance.ContinentNodeX[1] == 530 && Balance.GlobeRadius == 850);
            Check("balance.lookups", Balance.StockIndex("mats") == 3 && Balance.StockIndex("nope") == -1 && Balance.UnitIndex("rig") == 6 && Balance.UnitIndex("nope") == -1);
            Check("balance.helpers.refusals", Balance.Refusals.RequiresTech("Cyber Command") == "Requires tech: Cyber Command." && Balance.Refusals.CombineDeniedZones(1) == "Combine denied: need 3 contiguous Secured zones (1/3)." && Balance.Refusals.PackageShort("mats", "12", "20") == "Package short: mats 12/20.");
            Check("balance.posture-helpers", Balance.Zam.PostureGp("Fortified") == 1.30 && Balance.Zam.PostureGp("Recovery") == 0.80 && Balance.Zam.PostureProd("Fortified") == 0.85 && Balance.Zam.PostureProd("Recovery") == 1.20);
            Check("balance.edge-helpers", Balance.Regional.EdgeExposure(4) == 0.11 && Balance.Regional.EdgeEndpoints(7)[0] == 4 && Balance.Regional.EdgeEndpoints(7)[1] == 1);
        }

        // ================================================================== A5 content parity
        static string F(double v)
        {
            if (v == 0.0) return "0";
            return v.ToString("0.########", CultureInfo.InvariantCulture);
        }
        static string Fa(double[] a)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < a.Length; i++) { if (i > 0) sb.Append(','); sb.Append(F(a[i])); }
            return sb.ToString();
        }
        static string F1(bool b) { return b ? "1" : "0"; }
        static string Fkeys(string[] a) { return string.Join(",", a); }

        static void NC(string name, double actual, double expected)
        {
            contentChecks++;
            if (Math.Abs(actual - expected) > 1e-9)
            {
                contentMismatches++;
                MismatchSample(name + " got " + F(actual) + " want " + F(expected));
            }
        }
        static void NS(string name, string actual, string expected)
        {
            contentChecks++;
            if (actual != expected)
            {
                contentMismatches++;
                MismatchSample(name + " got [" + actual + "] want [" + expected + "]");
            }
        }
        static void CompareList(string group, string[] actualRows, string[] expectedRows)
        {
            contentChecks++;
            if (actualRows.Length != expectedRows.Length)
            {
                contentMismatches++;
                MismatchSample(group + " count got " + actualRows.Length + " want " + expectedRows.Length);
            }
            int n = Math.Min(actualRows.Length, expectedRows.Length);
            for (int i = 0; i < n; i++)
            {
                contentChecks++;
                if (actualRows[i] != expectedRows[i])
                {
                    contentMismatches++;
                    string key = expectedRows[i].Split('|')[0];
                    MismatchSample(group + "." + key + " got [" + actualRows[i] + "] want [" + expectedRows[i] + "]");
                }
            }
        }
        static string[] NonEmptyRows(List<string> actual, int expectedCount)
        {
            return actual.ToArray();
        }

        static void TestContentParity()
        {
            contentChecks = 0; contentMismatches = 0; mismatchSamples.Clear();

            // ---------------- constants (GDD 17.1 + section tables) ----------------
            NC("time.DT", Balance.DT, 0.05); NC("time.TICKS_PER_SEC", Balance.TICKS_PER_SEC, 20);
            NS("time.SPEEDS", string.Join(",", Balance.SPEEDS), "1,2,4");
            NC("time.DAY_SEC", Balance.DAY_SEC, 180); NC("time.GAME_MIN_PER_SEC", Balance.GAME_MIN_PER_SEC, 8);
            NC("time.DAY_MIN", Balance.DAY_MIN, 1440); NC("time.START_TIME_MIN", Balance.START_TIME_MIN, 480);
            NC("time.NIGHT_START_MIN", Balance.NIGHT_START_MIN, 1200); NC("time.NIGHT_END_MIN", Balance.NIGHT_END_MIN, 360);
            NC("time.TICKS_PER_DAY", Balance.TICKS_PER_DAY, 3600);

            NS("res.keys", Fkeys(Balance.RESOURCE_KEYS), "food,water,med,mats,fuel,ammo,parts,pers");
            NS("res.goods", Fkeys(Balance.GOODS_KEYS), "food,water,med,mats,fuel,ammo,parts");
            NC("res.goods_count", Balance.GOODS_COUNT, 7); NC("res.pers_idx", Balance.PERS_IDX, 7);
            NS("res.start_stock", Fa(Balance.START_STOCK), "40,40,6,90,30,40,14,26");
            NC("res.idx", Balance.IDX_FOOD + Balance.IDX_WATER + Balance.IDX_MED + Balance.IDX_MATS + Balance.IDX_FUEL + Balance.IDX_AMMO + Balance.IDX_PARTS + Balance.IDX_PERS, 28);

            NC("storage.camp", Balance.GOODS_CAP_CAMP, 100); NC("storage.pers_camp", Balance.PERS_CAP_CAMP, 30);
            NC("storage.hq", Balance.GOODS_CAP_HQ, 60); NC("storage.pers_hq", Balance.PERS_CAP_HQ, 10);
            NC("storage.depot", Balance.GOODS_CAP_DEPOT, 100); NC("storage.pers_depot", Balance.PERS_CAP_DEPOT, 30);
            NC("storage.hub", Balance.GOODS_CAP_HUB, 300); NC("storage.pers_hub", Balance.PERS_CAP_HUB, 60);
            NC("storage.natcap", Balance.GOODS_CAP_NATCAP, 2500); NC("storage.pers_natcap", Balance.PERS_CAP_NATCAP, 500);
            NC("storage.reserve", Balance.GOODS_CAP_RESERVE, 9999); NC("storage.pers_reserve", Balance.PERS_CAP_RESERVE, 3000);
            NC("storage.depot_max", Balance.DEPOT_MAX_PER_ZONE, 3);
            NC("storage.hub_delta_goods", Balance.HUB_CAP_DELTA_OVER_DEPOT_GOODS, 200); NC("storage.hub_delta_pers", Balance.HUB_CAP_DELTA_OVER_DEPOT_PERS, 30);
            NC("storage.hardened", Balance.HARDENED_DEPOT_CAP_BONUS, 50); NC("storage.hub_expansion", Balance.HUB_EXPANSION_CAP_BONUS, 250);

            NC("meters.control", Balance.CONTROL_START, 10); NC("meters.stability", Balance.STABILITY_START, 35); NC("meters.threat", Balance.THREAT_START, 15);
            NC("meters.base_control", Balance.BASELINE_CONTROL, 10); NC("meters.base_stability", Balance.BASELINE_STABILITY, 20); NC("meters.base_threat", Balance.BASELINE_THREAT, 20);
            NC("meters.base_surge", Balance.BASELINE_STABILITY_SURGE, 24);
            NC("meters.interdiction", Balance.INTERDICTION_AT_COMBINE, 20); NC("meters.cyber_threat", Balance.CYBER_THREAT_AT_COMBINE, 15);
            NC("meters.capacity", Balance.CAPACITY_START, 100); NC("meters.escalation", Balance.ESCALATION_START, 8);
            NC("meters.cyber_timer", Balance.CYBER_TIMER_START, 120); NC("meters.global_timer", Balance.GLOBAL_TIMER_START, 180);
            NC("meters.raid_grace", Balance.RAID_GRACE, 90); NC("meters.wmd_esc", Balance.WMD_ESCALATION, 80); NC("meters.wmd_cd", Balance.WMD_COOLDOWN, 1080);
            NC("secured.control", Balance.SECURED_CONTROL_MIN, 75); NC("secured.stability", Balance.SECURED_STABILITY_MIN, 55); NC("secured.threat", Balance.SECURED_THREAT_MAX, 35);
            NC("secured.keys", Balance.SECURED_KEY_SITES, 4);
            NC("lapse.control", Balance.LAPSE_CONTROL_BELOW, 55); NC("lapse.stability", Balance.LAPSE_STABILITY_BELOW, 40); NC("lapse.threat", Balance.LAPSE_THREAT_ABOVE, 55);
            NC("collapse.control", Balance.LOCAL_COLLAPSE_CONTROL, 5); NC("collapse.days", Balance.LOCAL_COLLAPSE_DAYS, 2);

            NC("econ.need_food_pers", Balance.NEED_FOOD_PER_PERS, 0.15); NC("econ.need_water_pers", Balance.NEED_WATER_PER_PERS, 0.15);
            NC("econ.need_food_pop", Balance.NEED_FOOD_PER_POP, 0.001); NC("econ.need_water_pop", Balance.NEED_WATER_PER_POP, 0.001);
            NC("econ.water_need", Balance.WATER_PURIFY_NEED_MULT, 0.85); NC("econ.water_prod", Balance.WATER_PURIFY_PROD_MULT, 1.3);
            NC("econ.field_eng", Balance.FIELD_ENGINEERING_MULT, 1.25); NC("econ.field_med_prod", Balance.FIELD_MED_PROD_MULT, 4.0 / 3.0);
            NC("econ.field_med_heal", Balance.FIELD_MED_HEAL_MULT, 1.5); NC("econ.field_med_hazard", Balance.FIELD_MED_HAZARD_MULT, 0.7);
            NC("econ.recovery_center_work", Balance.RECOVERY_CENTER_WORK_MULT, 1.5);
            NC("econ.rec_eng", Balance.RECOVERY_RATE_ENG, 1.0); NC("econ.rec_rig", Balance.RECOVERY_RATE_RIG, 1.6);
            NC("econ.volunteer", Balance.VOLUNTEER_PER_POP, 0.00125); NC("econ.volunteer_low", Balance.VOLUNTEER_LOW_MULT, 0.25); NC("econ.volunteer_stab", Balance.VOLUNTEER_STAB_MIN, 45);
            NC("econ.shortage", Balance.POP_SHORTAGE_MULT, 0.98); NC("econ.relief_shortage", Balance.RELIEF_CORPS_SHORTAGE_MULT, 0.99);
            NC("econ.pop_growth", Balance.POP_GROWTH, 0.002); NC("econ.pop_growth_civic", Balance.POP_GROWTH_CIVIC, 0.005); NC("econ.pop_growth_stab", Balance.POP_GROWTH_STAB_MIN, 55);
            NC("econ.pop_cap", Balance.POP_CAP_MULT, 2.0); NC("econ.pop_surge", Balance.POP_SURGE_MULT, 1.05);
            NC("econ.power_deficit", Balance.POWER_DEFICIT_STAB, -0.15);
            NC("econ.clinic_heal", Balance.CLINIC_HEAL_PER_DAY, 4.0); NC("econ.clinic_min_med", Balance.CLINIC_HEAL_MIN_MED, 1.0);
            NC("econ.medic_heal", Balance.MEDIC_HEAL_PER_SEC, 3.0); NC("econ.medic_med", Balance.MEDIC_MED_PER_HP, 0.03); NC("econ.medic_range", Balance.MEDIC_RANGE, 3.0);
            NC("econ.hazard_min", Balance.HAZARD_DMG_MIN, 8); NC("econ.hazard_max", Balance.HAZARD_DMG_MAX, 18); NC("econ.hazard_floor", Balance.HAZARD_HP_FLOOR, 5);
            NC("econ.farm", Balance.FARM_OUTPUT, 20); NC("econ.water", Balance.WATER_RECLAIMER_OUTPUT, 26); NC("econ.clinic", Balance.CLINIC_OUTPUT, 3);
            NC("econ.rec_mats", Balance.RECOVERY_CENTER_MATS, 32); NC("econ.rec_parts", Balance.RECOVERY_CENTER_PARTS, 12); // Lead balance ruling 2026-12-18 (was 8/2); R10b pacing tune 2026-12-19 (was 16/4) NC("econ.workshop_ammo", Balance.WORKSHOP_AMMO, 2); NC("econ.power", Balance.POWER_PLANT_SUPPLY, 24);
            NC("econ.key_water", Balance.KEY_WATER_OUTPUT, 12); NC("econ.key_power", Balance.KEY_POWER_SUPPLY, 14); NC("econ.key_comms_intel", Balance.KEY_COMMS_INTEL, 3); NC("econ.key_civic_stab", Balance.KEY_CIVIC_STAB, 0.12);
            NC("econ.key_civic_pop", Balance.KEY_CIVIC_POP_GROWTH, 0.005); NC("econ.key_comms_def", Balance.KEY_COMMS_CYBER_DEF, 2);
            NC("econ.key_rec_stab", Balance.KEY_RECOVER_STAB, 1.0); NC("econ.key_res_stab", Balance.KEY_RESTORE_STAB, 2.0);
            NC("econ.comms_intel", Balance.COMMS_INTEL_PER_DAY, 4); NC("econ.comms_def", Balance.COMMS_CYBER_DEF, 2); NC("econ.solar", Balance.SOLAR_SITE_POWER, 8);
            NC("econ.control_base", Balance.CONTROL_TARGET_BASE, 20);

            NC("range.recover", Balance.RECOVER_RANGE, 1.8); NC("range.restore", Balance.RESTORE_RANGE, 2.0); NC("range.restore_work", Balance.RESTORE_WORK_SECS, 12);
            NC("range.delivery", Balance.DELIVERY_RANGE, 1.8); NC("range.recipe", Balance.RECIPE_RANGE, 2.0);
            NC("range.autohaul", Balance.AUTO_HAUL_PERIOD, 2.0); NC("range.autohaul_tick", Balance.AUTO_HAUL_TICK_INTERVAL, 40);
            NC("range.build", Balance.BUILD_RANGE, 2.2); NC("range.remote_margin", Balance.BUILD_REMOTE_MARGIN, 0.2); NC("range.remote", Balance.BUILD_REMOTE_RANGE, 2.6); NC("range.remote_rate", Balance.BUILD_REMOTE_RATE, 0.8);
            NC("range.repair", Balance.REPAIR_RANGE, 2.2); NC("range.repair_rate", Balance.REPAIR_RATE, 4.0); NC("range.repair_mats", Balance.REPAIR_MATS_PER_HP, 0.1);
            NC("range.move_shortage", Balance.MOVE_SHORTAGE_SPEED_MULT, 0.7);
            NC("drone.recon", Balance.DRONE_RECON_SECS, 45); NC("drone.range", Balance.DRONE_DESIGNATE_RANGE, 6.0); NC("drone.bonus", Balance.DRONE_DESIGNATE_BONUS, 0.10);
            NC("econ.rain_bonus", Balance.RAIN_PURIFY_BONUS, 4); NC("econ.surge_stab", Balance.SURGE_STAB, 4.0); NC("econ.relief_stab", Balance.RELIEF_CORPS_STAB, 0.15);

            NC("control.k", Balance.CTRL_K, 9); NC("control.hq", Balance.CTRL_HQ, 8); NC("control.depot", Balance.CTRL_DEPOT, 5); NC("control.comms", Balance.CTRL_COMMS, 4);
            NC("control.tower", Balance.CTRL_TOWER, 3); NC("control.tower_cap", Balance.CTRL_TOWER_CAP, 3); NC("control.sec", Balance.CTRL_SEC, 2); NC("control.sec_cap", Balance.CTRL_SEC_CAP, 4);
            NC("control.stab", Balance.CTRL_STAB, 0.35); NC("control.threat", Balance.CTRL_THREAT, -0.45); NC("control.raider", Balance.CTRL_RAIDER, -2.5); NC("control.natcap", Balance.CTRL_NATCAP, 10);
            // Lead balance ruling 2026-12-18: control drift clamp raised 1.5 -> 12.0/day (Secured <=1500 s otherwise unreachable)
            NC("control.drift", Balance.CTRL_DRIFT_PER_DAY, 12.0);
            NC("control.delegated_gp_div", Balance.CTRL_DELEGATED_SEC_PER_GP, 10);
            NC("control.escape", Balance.CTRL_ESCAPE, -1.5); NC("control.repelled", Balance.CTRL_REPELLED, 1.0);

            NC("stab.hq", Balance.STAB_HQ, 0.30); NC("stab.hq_ctrl_min", Balance.STAB_HQ_CONTROL_MIN, 40); NC("stab.key", Balance.STAB_KEY_PER_NODE, 0.25);
            NC("stab.water", Balance.STAB_WATER, 0.30); NC("stab.farm", Balance.STAB_FARM, 0.20); NC("stab.clinic", Balance.STAB_CLINIC, 0.20); NC("stab.clinic_gp", Balance.STAB_CLINIC_GP_MIN, 12);
            NC("stab.comms", Balance.STAB_COMMS, 0.15); NC("stab.civic", Balance.STAB_CIVIC, 0.12);
            NC("stab.need_both", Balance.STAB_NEED_BOTH, 0.30); NC("stab.need_one", Balance.STAB_NEED_ONE_SHORT, -0.30); NC("stab.need_unmet", Balance.STAB_NEED_UNMET, -0.80);
            NC("stab.raiders", Balance.STAB_RAIDERS_ALIVE, -0.50); NC("stab.bldg_today", Balance.STAB_BUILDING_DESTROYED_TODAY, -1.0);
            NC("stab.ctrl_high", Balance.STAB_CONTROL_HIGH, 0.20); NC("stab.ctrl_low", Balance.STAB_CONTROL_LOW, -0.30);
            NC("stab.ctrl_high_min", Balance.STAB_CONTROL_HIGH_MIN, 70); NC("stab.ctrl_low_below", Balance.STAB_CONTROL_LOW_BELOW, 30);
            NC("stab.threat_free", Balance.STAB_THREAT_FREE, 30); NC("stab.threat_slope", Balance.STAB_THREAT_SLOPE, -0.01); NC("stab.power", Balance.STAB_POWER_DEFICIT, -0.15);
            NC("stab.inst.key_rec", Balance.STAB_KEY_RECOVER, 1.0); NC("stab.inst.key_res", Balance.STAB_KEY_RESTORE, 2.0); NC("stab.inst.hospital", Balance.STAB_HOSPITAL_RECOVER, 1.5);
            NC("stab.inst.wave", Balance.STAB_WAVE_REPELLED, 0.8); NC("stab.inst.hq", Balance.STAB_HQ_COMPLETE, 1.0); NC("stab.inst.escape", Balance.STAB_RAIDER_ESCAPE, -1.0);
            NC("stab.inst.bldg", Balance.STAB_BUILDING_DESTROYED, -2.0); NC("stab.inst.hq_destroyed", Balance.STAB_HQ_DESTROYED, -6.0); NC("stab.inst.camp_destroyed", Balance.STAB_CAMP_DESTROYED, -8.0);
            NC("stab.inst.overrun", Balance.STAB_CONVOY_OVERRUN, -1.5); NC("stab.inst.kill", Balance.STAB_RAIDER_KILLED, 0.1); NC("stab.inst.unit_death", Balance.STAB_UNIT_DEATH, -0.3);

            NC("threat.base", Balance.THREAT_DRIFT_BASE, 0.45); NC("threat.p", Balance.THREAT_DRIFT_P, 0.05); NC("threat.tower", Balance.THREAT_DRIFT_TOWER, -0.40); NC("threat.sec", Balance.THREAT_DRIFT_SEC, -0.10);
            NC("threat.comms", Balance.THREAT_DRIFT_COMMS, -0.25); NC("threat.ctrl_high", Balance.THREAT_DRIFT_CONTROL_HIGH, -0.15); NC("threat.k_high", Balance.THREAT_DRIFT_K_HIGH, -0.15);
            NC("threat.tower_cap", Balance.THREAT_DRIFT_TOWER_CAP, 3); NC("threat.sec_cap", Balance.THREAT_DRIFT_SEC_CAP, 4); NC("threat.k_min", Balance.THREAT_DRIFT_K_MIN, 4); NC("threat.ctrl_min", Balance.THREAT_DRIFT_CONTROL_MIN, 70);
            NC("threat.p_div", Balance.THREAT_P_CONTROL_DIV, 25);
            NC("threat.inst.site", Balance.THREAT_SITE_RECOVERED, 0.5); NC("threat.inst.bldg", Balance.THREAT_BUILDING_DESTROYED, 3.0); NC("threat.inst.escape", Balance.THREAT_RAIDER_ESCAPE, 1.0);
            NC("threat.inst.kill", Balance.THREAT_RAIDER_KILLED, -0.3); NC("threat.inst.wave", Balance.THREAT_WAVE_REPELLED, -1.5); NC("threat.inst.tfop", Balance.THREAT_TF_OP_COMPLETE, -1.0);

            NC("combat.ammo_sec", Balance.AMMO_COST_SEC, 0.05); NC("combat.ammo_apc", Balance.AMMO_COST_APC, 0.10); NC("combat.ammo_ifv", Balance.AMMO_COST_IFV, 0.20);
            NC("combat.ammo_hel", Balance.AMMO_COST_HEL, 0.05); NC("combat.ammo_tower", Balance.TOWER_AMMO_PER_SHOT, 0.25);
            NC("combat.tower_dmg", Balance.TOWER_DMG, 18); NC("combat.tower_int", Balance.TOWER_INTERVAL, 1.0); NC("combat.tower_range", Balance.TOWER_RANGE, 8.0);
            NC("combat.tower_dmg_g", Balance.TOWER_DMG_GARRISON_MULT, 1.25); NC("combat.tower_range_g", Balance.TOWER_RANGE_GARRISON, 9.0);
            NC("combat.sec_g", Balance.SEC_DMG_GARRISON_MULT, 1.2); NC("combat.combined", Balance.APC_IFV_DMG_COMBINED_ARMS_MULT, 1.15);
            NC("combat.hel_carry", Balance.HEL_CARRY_AIR_LOGISTICS, 24); NC("combat.hel_speed", Balance.HEL_SPEED_AIR_LOGISTICS, 1.1);
            NC("combat.vet", Balance.VETERAN_KILLS, 3); NC("combat.elite", Balance.ELITE_KILLS, 8); NC("combat.vet_bonus", Balance.VETERAN_DMG_BONUS, 0.10); NC("combat.elite_bonus", Balance.ELITE_DMG_BONUS, 0.20); NC("combat.elite_hp", Balance.ELITE_HP_BONUS, 0.15);
            NC("combat.chase", Balance.ATTACK_CHASE_RANGE_FACTOR, 0.9); NC("combat.ammo_zero", Balance.AMMO_ZERO_GP_MULT, 0.5);
            NC("objectives.count", Balance.OBJECTIVE_COUNT, 9);

            NS("pkg.std", Fa(Balance.PACKAGE_STANDARD_ZONE), "40,40,8,80,30,40,20,24"); NC("pkg.std_t", Balance.TRANSIT_STANDARD_ZONE, 120);
            NS("pkg.newreg", Fa(Balance.PACKAGE_NEW_REGION), "60,60,12,120,45,60,30,36"); NC("pkg.newreg_t", Balance.TRANSIT_NEW_REGION, 180);
            NS("pkg.tf", Fa(Balance.PACKAGE_TASK_FORCE), "30,30,0,20,4,8,6,1"); // R10b pacing tune 2026-12-19 (Lead; was 50,50,10,100,35,50,25,22 then 30,30,6,50,20,25,10,10) NC("pkg.tf_t", Balance.TASK_FORCE_OP_SECS, 360);
            NS("pkg.country", Fa(Balance.PACKAGE_COUNTRY), "80,80,16,160,60,80,40,48"); NC("pkg.country_t", Balance.TRANSIT_COUNTRY, 180);
            NC("pkg.tf_cap_base", Balance.TF_CAP_BASE, 1);
            NS("tf.stock", Fa(Balance.TF_STANDARD_STOCK), "20,20,4,20,10,20,5,10");
            NS("tf.bldgs", string.Join(",", Balance.TF_STANDARD_BUILDINGS), "hq,depot,water,farm,power,comms,workshop,recovery,tower,tower");
            NS("tf.garrison", Fa(new double[] { Balance.TF_STANDARD_GARRISON[0], Balance.TF_STANDARD_GARRISON[1], Balance.TF_STANDARD_GARRISON[2], Balance.TF_STANDARD_GARRISON[3], Balance.TF_STANDARD_GARRISON[4], Balance.TF_STANDARD_GARRISON[5], Balance.TF_STANDARD_GARRISON[6], Balance.TF_STANDARD_GARRISON[7], Balance.TF_STANDARD_GARRISON[8] }), "1,2,0,1,0,0,0,0,0");
            NS("tf.meters", Fa(Balance.TF_STANDARD_METERS), "80,60,30");
            NS("start.units", string.Join(",", Balance.START_UNIT_KINDS) + "|" + string.Join(",", Balance.START_UNIT_CALLSIGNS), "eng,sec,trk|Pioneers,Watch,Haul-1");

            NC("camera.zoom_min", Balance.ZOOM_MIN, 2); NC("camera.zoom_max", Balance.ZOOM_MAX, 2000); NC("camera.ortho", Balance.ORTHO_SIZE_FACTOR, 0.62);
            NC("camera.fov", Balance.PERSP_FOV, 38); NC("camera.eye", Balance.PERSP_EYE_FACTOR, 1.8); NC("camera.pitch_min", Balance.PITCH_MIN, 30); NC("camera.pitch_max", Balance.PITCH_MAX, 75);
            NC("camera.pitch_default", Balance.PITCH_DEFAULT, 52); NC("camera.yaw_default", Balance.YAW_DEFAULT, 0);
            NS("camera.fits", Fa(Balance.TIER_FIT), "80,484,806,1258,1500"); NC("camera.fit_local_default", Balance.FIT_LOCAL_DEFAULT, 60);
            NS("camera.locks", Fa(Balance.LOCKS), "205,515,895,1395");
            NS("camera.band_min", Fa(Balance.BAND_MIN), "2,210,520,900,1400"); NS("camera.band_max", Fa(Balance.BAND_MAX), "210,520,900,1400,2000");
            NC("camera.zoom_in", Balance.ZOOM_IN_FACTOR, 0.88); NC("camera.zoom_out", Balance.ZOOM_OUT_FACTOR, 1.136);
            NC("camera.pan", Balance.PAN_SPEED_FACTOR, 0.85); NC("camera.pan_shift", Balance.PAN_SHIFT_MULT, 2.5);
            NC("camera.orbit_key", Balance.ORBIT_KEY_DEG_PER_SEC, 60); NC("camera.tilt_key", Balance.TILT_KEY_DEG_PER_SEC, 35); NC("camera.rdrag", Balance.RIGHT_DRAG_DEG_PER_PX, 0.25);
            NC("camera.drag_threshold", Balance.DRAG_THRESHOLD_PX, 6); NC("camera.tau_pos", Balance.TAU_POS, 0.10); NC("camera.tau_zoom", Balance.TAU_ZOOM, 0.12); NC("camera.tau_orbit", Balance.TAU_ORBIT, 0.08);
            NC("camera.transition", Balance.TRANSITION_SECS, 0.45);
            NS("board.region", Fa(Balance.RegionNodeX) + "|" + Fa(Balance.RegionNodeY) + "|" + F(Balance.RegionPlate), "0,0,180,0,-180|0,180,0,-180,0|120");
            NS("board.national", Fa(Balance.NationalNodeX) + "|" + Fa(Balance.NationalNodeY) + "|" + F(Balance.NationalPlate), "0,300,-300|340,-170,-170|380");
            NS("board.continent", Fa(Balance.ContinentNodeX) + "|" + Fa(Balance.ContinentNodeY) + "|" + F(Balance.ContinentPlateW) + "x" + F(Balance.ContinentPlateH), "0,530,-530|520,-310,-310|640x580");
            NS("board.globe", Fa(Balance.GlobeNodeX) + "|" + Fa(Balance.GlobeNodeY) + "|" + F(Balance.GlobeRadius), "-400,650,-150|500,160,-600|850");

            // ---------------- Buildings (16) ----------------
            List<string> bld = new List<string>();
            for (int i = 0; i < Balance.Buildings.All.Length; i++)
            {
                BuildingDef b = Balance.Buildings.All[i];
                bld.Add(b.Key + "|" + b.Name + "|" + Fa(b.Cost) + "|" + F(b.BuildSecs) + "|" + F(b.Hp) + "|" + F(b.PowerDraw) + "|" + F(b.PowerSupply) + "|" + b.PrereqTech + "|" + string.Join("+", b.PrereqBuildings) + "|" + F1(b.Unique) + "|" + b.MaxPerZone + "|" + b.MaxPerRegion + "|" + b.MaxPerCountry + "|" + F1(b.Buildable) + "|" + F1(b.RequiresSecured) + "|" + b.Trains);
            }
            string[] expBld = new string[]
            {
                "camp|Settlement Camp|0,0,0,0,0,0,0,0|0|200|0|0|||1|1|0|0|0|0|",
                "hq|Command Post (HQ)|0,0,0,20,0,0,5,0|14|320|2|0|||1|1|0|0|1|0|",
                "depot|Logistics Depot|0,0,0,14,2,0,0,0|10|220|1|0||hq|0|3|0|0|1|0|",
                "water|Water Reclaimer|0,0,0,14,0,0,4,0|10|180|4|0||hq|1|1|0|0|1|0|",
                "farm|Hydroponic Farm|0,0,0,12,0,0,2,0|10|160|3|0||hq|1|1|0|0|1|0|",
                "clinic|Field Clinic|0,0,2,14,0,0,3,0|12|180|3|0||hq|1|1|0|0|1|0|",
                "workshop|Workshop & Fabricator|0,0,0,16,0,0,4,0|12|200|5|0||hq|1|1|0|0|1|0|",
                "power|Power Plant|0,0,0,18,0,0,5,0|12|200|0|24||hq|1|1|0|0|1|0|",
                "barracks|Barracks & Muster Yard|4,0,0,14,0,0,0,0|10|200|1|0||hq|1|1|0|0|1|0|eng,sec,med",
                "garage|Vehicle Bay|0,0,0,20,2,0,5,0|14|240|2|0||hq+workshop|1|1|0|0|1|0|trk,apc,ifv,rig",
                "helipad|Helipad|0,0,0,18,3,0,7,0|16|200|1|0||hq+workshop|1|1|0|0|1|0|drone,hel",
                "comms|Comms & Radar Station|0,0,0,14,0,0,8,0|14|200|4|0||hq|1|1|0|0|1|0|",
                "recovery|Recovery Center|0,0,0,16,0,0,4,0|14|220|3|0||hq|1|1|0|0|1|0|",
                "tower|Defence Tower|0,0,0,10,0,0,2,0|8|180|1|0||hq|0|3|0|0|1|0|",
                "hub|Regional Hub|0,0,0,24,4,0,12,0|18|280|3|0|regional_net|hq+depot+comms|1|1|1|0|1|0|",
                "natcap|National Command Post|0,0,0,70,10,0,35,0|30|500|4|0|national_authority|hq+depot+comms|1|1|0|1|1|1|"
            };
            CompareList("buildings", bld.ToArray(), expBld);
            Check("balance.buildings.lookup", Balance.Buildings.Get("hub") != null && Balance.Buildings.Get("hub").PrereqTech == "regional_net" && Balance.Buildings.Get("nope") == null);

            // ---------------- Units (9) ----------------
            List<string> units = new List<string>();
            for (int i = 0; i < Balance.Units.All.Length; i++)
            {
                UnitDef u = Balance.Units.All[i];
                units.Add(u.Key + "|" + u.Name + "|" + u.Badge + "|" + u.Crew + "|" + F(u.Hp) + "|" + F(u.Speed) + "|" + F1(u.Flying) + "|" + F(u.Dmg) + "|" + F(u.Interval) + "|" + F(u.Range) + "|" + F(u.AmmoPerShot) + "|" + F(u.Carry) + "|" + u.TrainBuilding + "|" + F(u.TrainSecs) + "|" + Fa(u.Cost) + "|" + u.PrereqTech + "|" + u.PrereqBuilding);
            }
            string[] expUnits = new string[]
            {
                "eng|Engineer Team|ENG|8|120|2|0|0|0|0|0|10|barracks|8|4,0,0,0,0,0,0,8||",
                "sec|Security Squad|SEC|10|180|2.1|0|10|0.8|6.5|0.05|6|barracks|8|0,0,0,0,0,4,0,10||",
                "med|Field Medic Team|MED|4|70|2.1|0|0|0|0|0|4|barracks|8|2,0,2,0,0,0,0,4||",
                "trk|Utility Truck|TRK|1|140|3|0|0|0|0|0|40|garage|12|0,0,0,10,0,0,3,1||",
                "apc|APC|APC|2|340|2.6|0|15|0.6|7.5|0.1|16|garage|18|0,0,0,22,0,0,6,2||",
                "ifv|IFV|IFV|3|460|2.4|0|28|0.7|9.5|0.2|0|garage|22|0,0,0,34,0,6,10,3|combined_arms|",
                "rig|Recovery Rig|RIG|2|260|1.6|0|0|0|0|0|20|garage|18|0,0,0,24,0,0,6,2||recovery",
                "drone|Recon Drone|RCN|1|50|5.5|1|0|0|0|0|0|helipad|8|0,0,0,0,0,0,4,1||",
                "hel|Utility Helicopter|HEL|2|190|5|1|9|0.3|8|0.05|18|helipad|22|0,0,0,26,4,0,12,2|air_logistics|"
            };
            CompareList("units", units.ToArray(), expUnits);
            Check("balance.units.order-matches-ids", Balance.Units.All.Length == Ids.UnitKinds.Length);
            for (int i = 0; i < Balance.Units.All.Length && i < Ids.UnitKinds.Length; i++)
                if (Balance.Units.All[i].Key != Ids.UnitKinds[i]) { contentMismatches++; MismatchSample("units order index " + i); }

            // ---------------- Recipes (4) ----------------
            List<string> rec = new List<string>();
            for (int i = 0; i < Balance.Recipes.All.Length; i++)
            {
                RecipeDef rc = Balance.Recipes.All[i];
                rec.Add(rc.Key + "|" + rc.Name + "|" + Fa(rc.Inputs) + "|" + Fa(rc.Outputs) + "|" + F(rc.WorkSecs));
            }
            string[] expRec = new string[]
            {
                "ammo_press|Ammo Press|0,0,0,4,1,0,0,0|0,0,0,0,0,8,0,0|6",
                "parts_fab|Parts Fabrication|0,0,0,3,1,0,0,0|0,0,0,0,0,0,2,0|8",
                "med_synth|Medicine Synthesis|0,4,0,0,0,0,1,0|0,0,2,0,0,0,0,0|7",
                "fuel_synth|Biofuel Synthesis|0,4,0,5,0,0,0,0|0,0,0,0,3,0,0,0|10"
            };
            CompareList("recipes", rec.ToArray(), expRec);

            // ---------------- Standard sites (14) + Key sites (4) ----------------
            List<string> sites = new List<string>();
            for (int i = 0; i < Balance.Sites.StandardSites.Length; i++)
            {
                Balance.Sites.SiteDef s = Balance.Sites.StandardSites[i];
                sites.Add(s.Key + "|" + s.Name + "|" + F(s.Risk) + "|" + F(s.WorkSecs) + "|" + Fa(s.YieldMin) + "|" + Fa(s.YieldMax) + "|" + s.PopMin + "|" + s.PopMax + "|" + F(s.Weight) + "|" + F1(s.Guaranteed) + "|" + F(s.RegionIntel) + "|" + F(s.StabilityOnRecover) + "|" + F(s.RestoredPower));
            }
            string[] expSites = new string[]
            {
                "warehouse|Supply Warehouse|0.12|8|6,0,0,30,2,0,0,0|10,0,0,44,4,0,0,0|0|0|0|1|0|0|0",
                "fuel_depot|Fuel Depot|0.2|8|0,0,0,6,14,0,0,0|0,0,0,12,22,0,0,0|0|0|0|1|0|0|0",
                "machine|Machine Shop|0.14|6|0,0,0,16,0,0,5,0|0,0,0,24,0,0,9,0|0|0|0|1|0|0|0",
                "hardware|Hardware Yard|0.12|6|0,0,0,26,0,0,2,0|0,0,0,38,0,0,4,0|0|0|1.2|0|0|0|0",
                "vehicle_depot|Vehicle Depot|0.16|8|0,0,0,20,4,6,0,0|0,0,0,30,8,12,0,0|0|0|1|0|0|0|0",
                "data|Data Centre|0.18|8|0,0,0,3,0,0,8,0|0,0,0,6,0,0,14,0|0|0|1.2|0|8|0|0",
                "hospital|City Hospital|0.15|8|0,0,6,5,0,0,2,0|0,0,10,9,0,0,4,0|0|0|1|0|0|1.5|0",
                "grain|Grain Silo|0.1|6|16,2,0,0,0,0,0,0|26,5,0,0,0,0,0,0|0|0|1.2|0|0|0|0",
                "watertower|Water Tower|0.08|6|0,16,0,0,0,0,1,0|0,26,0,0,0,0,3,0|0|0|1.2|0|0|0|0",
                "pharmacy|Pharmacy|0.1|6|0,2,4,0,0,0,1,0|0,4,8,0,0,0,2,0|0|0|1|0|0|0|0",
                "police|Police Armoury|0.25|8|0,0,1,0,0,16,2,0|0,0,2,0,0,26,4,0|0|0|0.9|0|0|0|0",
                "apartments|Apartment Block|0.1|6|6,6,0,8,0,0,0,0|10,10,0,14,0,0,0,0|120|200|1|0|0|0|0",
                "solar|Solar Microgrid|0.12|8|0,0,0,0,0,0,4,0|0,0,0,0,0,0,7,0|0|0|1|0|0|0|8",
                "relay|Relay Mast|0.15|8|0,0,0,0,0,2,4,0|0,0,0,0,0,4,7,0|0|0|0.9|0|10|0|0"
            };
            CompareList("sites.standard", sites.ToArray(), expSites);

            List<string> ksites = new List<string>();
            for (int i = 0; i < Balance.Sites.KeySites.Length; i++)
            {
                Balance.Sites.KeySiteDef s = Balance.Sites.KeySites[i];
                ksites.Add(s.Key + "|" + s.Name + "|" + F(s.Risk) + "|" + F(s.WorkSecs) + "|" + Fa(s.RecoverYield) + "|" + Fa(s.RestoreCost) + "|" + F(s.RestoreSecs) + "|" + F(s.RecoverRegionIntel) + "|" + F(s.RecoverStability) + "|" + F(s.RestoreStability));
            }
            string[] expKSites = new string[]
            {
                "water_node|Water Works|0.1|10|0,20,0,0,0,0,2,0|0,0,0,12,0,0,3,0|12|0|1|2",
                "power_node|Substation|0.15|10|0,0,0,6,6,0,3,0|0,0,0,14,0,0,5,0|12|0|1|2",
                "civic_node|Civic Centre|0.08|10|8,0,4,0,0,0,1,0|0,0,0,12,0,0,3,0|12|0|1|2",
                "comms_node|Signal Relay|0.15|10|0,0,0,0,0,0,4,0|0,0,0,10,0,0,6,0|12|10|1|2"
            };
            CompareList("sites.key", ksites.ToArray(), expKSites);
            NS("sites.guaranteed", string.Join(",", Balance.Sites.GUARANTEED_SITES), "fuel_depot,warehouse,machine");
            NC("sites.count_min", Balance.Sites.STANDARD_COUNT_MIN, 12); NC("sites.count_max", Balance.Sites.STANDARD_COUNT_MAX, 14);
            NC("sites.pick_min", Balance.Sites.STANDARD_PICK_MIN, 9); NC("sites.pick_max", Balance.Sites.STANDARD_PICK_MAX, 11);
            NC("sites.radius_min", Balance.Sites.SITE_RADIUS_MIN, 14); NC("sites.radius_max", Balance.Sites.SITE_RADIUS_MAX, 40);
            NC("sites.spacing", Balance.Sites.SITE_MIN_SPACING, 6.0); NC("sites.key_clearance", Balance.Sites.SITE_KEY_CLEARANCE, 4.0);
            NC("sites.key_min_dist", Balance.Sites.KEY_SITE_MIN_CENTRE_DIST, 12.0); NC("sites.key_spacing", Balance.Sites.KEY_SITE_MIN_SPACING, 10.0); NC("sites.water_min_dist", Balance.Sites.WATER_NODE_MIN_CENTRE_DIST, 16.0);
            NS("sites.key_radii_min", Fa(new double[] { Balance.Sites.KEY_SITE_RADIUS_MIN[0], Balance.Sites.KEY_SITE_RADIUS_MIN[1], Balance.Sites.KEY_SITE_RADIUS_MIN[2], Balance.Sites.KEY_SITE_RADIUS_MIN[3] }), "16,16,12,20");
            NS("sites.key_radii_max", Fa(new double[] { Balance.Sites.KEY_SITE_RADIUS_MAX[0], Balance.Sites.KEY_SITE_RADIUS_MAX[1], Balance.Sites.KEY_SITE_RADIUS_MAX[2], Balance.Sites.KEY_SITE_RADIUS_MAX[3] }), "40,24,18,30");

            // ---------------- Raiders (4) + Raid director ----------------
            List<string> raiders = new List<string>();
            for (int i = 0; i < Balance.Raiders.All.Length; i++)
            {
                RaiderDef rd = Balance.Raiders.All[i];
                raiders.Add(rd.Key + "|" + rd.Name + "|" + F(rd.Hp) + "|" + F(rd.Speed) + "|" + F(rd.Dmg) + "|" + F(rd.Interval) + "|" + F(rd.Range) + "|" + F(rd.BudgetCost) + "|" + F(rd.CarryCap) + "|" + F(rd.SiphonRate) + "|" + F(rd.SapperPlantSecs) + "|" + F(rd.SapperFuseSecs) + "|" + F(rd.SapperDamage));
            }
            string[] expRaiders = new string[]
            {
                "squad|Raider Squad|80|1.7|5|0.9|5|1|12|3|2|3|50",
                "technical|Armed Technical|130|2.6|7|0.5|6.5|2|16|4|2|3|50",
                "sapper|Sapper Team|55|2.2|0|0|1.6|2|0|0|2|3|50",
                "column|Assault Column|240|1.4|11|0.6|8|5|24|5|2|3|50"
            };
            CompareList("raiders", raiders.ToArray(), expRaiders);

            NC("raid.interval_base", Balance.Raid.RAID_INTERVAL_BASE, 200); NC("raid.interval_p", Balance.Raid.RAID_INTERVAL_P, 4); NC("raid.interval_min", Balance.Raid.RAID_INTERVAL_MIN, 85); NC("raid.interval_max", Balance.Raid.RAID_INTERVAL_MAX, 200);
            NC("raid.b_base", Balance.Raid.WAVE_B_BASE, 1); NC("raid.b_p", Balance.Raid.WAVE_B_P, 0.25); NC("raid.b_threat", Balance.Raid.WAVE_B_THREAT, 0.05); NC("raid.b_threat_div", Balance.Raid.WAVE_B_THREAT_DIV, 20);
            NC("raid.b_min", Balance.Raid.WAVE_B_MIN, 1); NC("raid.b_cap", Balance.Raid.WAVE_B_CAP, 14);
            NC("raid.assault_mod", Balance.Raid.WAVE_ASSAULT_MOD, 1.6); NC("raid.assault_cap", Balance.Raid.WAVE_ASSAULT_CAP, 18);
            NC("raid.assault_every", Balance.Raid.ASSAULT_EVERY, 4); NC("raid.assault_min_wave", Balance.Raid.ASSAULT_MIN_WAVE, 4); NC("raid.assault_threat", Balance.Raid.ASSAULT_THREAT, 70);
            NC("raid.column_cap_base", Balance.Raid.COLUMN_CAP_BASE, 1); NC("raid.column_cap_assault", Balance.Raid.COLUMN_CAP_ASSAULT, 2);
            NC("raid.column_min_b", Balance.Raid.COLUMN_MIN_B, 5); NC("raid.column_threat_min", Balance.Raid.COLUMN_THREAT_MIN, 55); NC("raid.column_threat_min_b", Balance.Raid.COLUMN_THREAT_MIN_B, 11);
            NC("raid.tech_min_b", Balance.Raid.TECHNICAL_MIN_B, 2); NC("raid.tech_threat_min", Balance.Raid.TECHNICAL_THREAT_MIN, 40); NC("raid.tech_threat_bonus", Balance.Raid.TECHNICAL_THREAT_BONUS, 6);
            NC("raid.sapper_min_b", Balance.Raid.SAPPER_MIN_B, 2); NC("raid.sapper_min_p", Balance.Raid.SAPPER_MIN_P, 8);
            NC("raid.alive_cap", Balance.Raid.ALIVE_CAP, 40); NC("raid.cap_squads", Balance.Raid.CAP_SQUADS, 10); NC("raid.cap_technicals", Balance.Raid.CAP_TECHNICALS, 4); NC("raid.cap_sappers", Balance.Raid.CAP_SAPPERS, 3);
            NC("raid.w_squad", Balance.Raid.WEIGHT_SQUAD, 30); NC("raid.w_tech", Balance.Raid.WEIGHT_TECHNICAL, 14); NC("raid.w_tech_threat", Balance.Raid.WEIGHT_TECHNICAL_THREAT, 6); NC("raid.w_sapper", Balance.Raid.WEIGHT_SAPPER, 8); NC("raid.w_column", Balance.Raid.WEIGHT_COLUMN, 6);
            NC("raid.gates", Balance.Raid.GATE_COUNT, 4); NC("raid.telegraph_comms", Balance.Raid.TELEGRAPH_COMMS, 30); NC("raid.telegraph_drone", Balance.Raid.TELEGRAPH_DRONE, 45);
            NC("raid.repelled_capacity", Balance.Raid.WAVE_REPELLED_CAPACITY, 0.4);
            NC("raiders.siphon_range", Balance.Raiders.SIPHON_RANGE, 2.0); NC("raiders.siphon_timeout", Balance.Raiders.SIPHON_TIMEOUT, 8.0); NC("raiders.repath", Balance.Raiders.REPATH_SECS, 1.5);
            NC("raiders.escape_range", Balance.Raiders.ESCAPE_RANGE, 2.0); NC("raiders.hardened_siphon", Balance.Raiders.HARDENED_DEPOT_SIPHON_MULT, 0.5);

            // ---------------- ZAM ----------------
            NS("zam.gp_weights", Fa(Balance.Zam.GP_WEIGHTS), "4,8,2,1,10,16,3,2,8");
            NC("zam.gp_tower", Balance.Zam.GP_TOWER, 3); NC("zam.gp_hq", Balance.Zam.GP_HQ, 2); NC("zam.gp_comms", Balance.Zam.GP_COMMS, 1);
            NC("zam.gp_guard", Balance.Zam.GP_NAT_GUARD, 0.10); NC("zam.gp_unified", Balance.Zam.GP_UNIFIED, 0.10); NC("zam.gp_stab_force", Balance.Zam.GP_STAB_FORCE, 0.10); NC("zam.gp_ammo_zero", Balance.Zam.GP_AMMO_ZERO_MULT, 0.5);
            NS("zam.posture_gp", Fa(Balance.Zam.POSTURE_GP), "1,1.3,0.8"); NS("zam.posture_prod", Fa(Balance.Zam.POSTURE_PROD), "1,0.85,1.2");
            NS("zam.posture_names", string.Join(",", Balance.Zam.POSTURE_NAMES), "Balanced,Fortified,Recovery");
            NC("zam.fort_fuel", Balance.Zam.FORTIFIED_FUEL, 2); NC("zam.fort_rp", Balance.Zam.FORTIFIED_RP, 0.92);
            NC("zam.rp_base", Balance.Zam.RP_BASE, 8); NC("zam.rp_zone", Balance.Zam.RP_ZONE_VALUE, 0.15); NC("zam.rp_threat", Balance.Zam.RP_THREAT, 0.30); NC("zam.rp_t", Balance.Zam.RP_T, 2.5);
            NC("zam.rp_pact", Balance.Zam.RP_SECURITY_PACT, 0.90); NC("zam.rp_guard", Balance.Zam.RP_NAT_GUARD, 0.92);
            NC("zam.zone_value_b", Balance.Zam.ZONE_VALUE_BUILDING, 5); NC("zam.zone_value_s", Balance.Zam.ZONE_VALUE_SITE, 3);
            NC("zam.rp_proxy", Balance.Zam.RP_PROXY_MULT, 2.2); NC("zam.rp_proxy_pact", Balance.Zam.RP_PROXY_MULT_SECURITY_PACT, 1.8);
            NC("zam.ammo_upkeep", Balance.Zam.ZAM_AMMO_UPKEEP, 0.15);
            NC("zam.held_int", Balance.Zam.ZAM_HELD_INT, 1.0); NC("zam.pressed_int", Balance.Zam.ZAM_PRESSED_INT, 0.6); NC("zam.overrun_int", Balance.Zam.ZAM_OVERRUN_INT, 0.6); NC("zam.overrun_strong", Balance.Zam.ZAM_OVERRUN_STRONG, 0.3);
            NC("zam.pressed_dmg_int", Balance.Zam.ZAM_PRESSED_DAMAGE_INT, 0.8); NC("zam.damage", Balance.Zam.ZAM_DAMAGE, 0.25); NC("zam.siphon", Balance.Zam.ZAM_SIPHON, 0.15);
            NC("zam.repair_hp", Balance.Zam.ZAM_REPAIR_HP, 3.0); NC("zam.repair_mats", Balance.Zam.ZAM_REPAIR_MATS_PER_HP, 0.5); NC("zam.repair_floor", Balance.Zam.ZAM_REPAIR_MATS_FLOOR, 20); NC("zam.rebuild_secs", Balance.Zam.ZAM_REBUILD_SECS, 360);
            NC("zam.held_threat", Balance.Zam.ZAM_HELD_THREAT, -2.0);
            NC("zam.pressed_threat", Balance.Zam.ZAM_PRESSED_THREAT, 1.0); NC("zam.pressed_ctrl", Balance.Zam.ZAM_PRESSED_CONTROL, -0.8); NC("zam.pressed_stab", Balance.Zam.ZAM_PRESSED_STAB, -0.6);
            NC("zam.pressed_ammo", Balance.Zam.ZAM_PRESSED_AMMO, -6); NC("zam.pressed_fuel", Balance.Zam.ZAM_PRESSED_FUEL, -2); NC("zam.pressed_stab_term", Balance.Zam.ZAM_PRESSED_STAB_TERM, -0.5);
            NC("zam.overrun_ctrl", Balance.Zam.ZAM_OVERRUN_CONTROL, -2.5); NC("zam.overrun_stab", Balance.Zam.ZAM_OVERRUN_STAB, -1.5); NC("zam.overrun_threat", Balance.Zam.ZAM_OVERRUN_THREAT, 4.0); NC("zam.overrun_stab_term", Balance.Zam.ZAM_OVERRUN_STAB_TERM, -1.0);
            NS("zam.siphon_keys", string.Join(",", Balance.Zam.ZAM_OVERRUN_SIPHON_KEYS), "3,0,4,5,6");
            NS("zam.loss_order", string.Join(",", Balance.Zam.ZAM_UNIT_LOSS_ORDER), "trk,eng,med,rig,drone,apc,hel,ifv,sec");
            NS("zam.rebuild_order", string.Join(",", Balance.Zam.ZAM_REBUILD_ORDER), "hq,depot,hub,comms,power,water,farm,workshop,recovery,tower,garage,helipad,barracks,clinic,natcap");

            // ---------------- Regional & convoys ----------------
            NC("reg.edges", Balance.Regional.EDGE_COUNT, 8);
            string ep = ""; for (int i = 0; i < Balance.Regional.EDGE_ENDPOINTS.Length; i++) { if (i > 0) ep += ","; ep += Balance.Regional.EDGE_ENDPOINTS[i][0] + "-" + Balance.Regional.EDGE_ENDPOINTS[i][1]; }
            NS("reg.edge_endpoints", ep, "0-1,0-2,0-3,0-4,1-2,2-3,3-4,4-1");
            NC("reg.exp_spoke", Balance.Regional.EDGE_SPOKE_EXPOSURE, 0.07); NC("reg.exp_ring", Balance.Regional.EDGE_RING_EXPOSURE, 0.11);
            NS("reg.exposures", Fa(Balance.Regional.EDGE_EXPOSURES), "0.07,0.07,0.07,0.07,0.11,0.11,0.11,0.11");
            NC("reg.p_base", Balance.Regional.P_EDGE_BASE, 0.25); NC("reg.p_slope", Balance.Regional.P_EDGE_SLOPE, 0.75); NC("reg.p_cap", Balance.Regional.P_EDGE_CAP, 0.60);
            NC("reg.mod_night", Balance.Regional.MOD_NIGHT, 1.25); NC("reg.mod_recon", Balance.Regional.MOD_RECON, 0.6); NC("reg.mod_air", Balance.Regional.MOD_AIR, 0.4); NC("reg.mod_fort", Balance.Regional.MOD_FORT, 0.8); NC("reg.mod_deter", Balance.Regional.MOD_DETER, 0.5);
            NC("reg.deter_ratio", Balance.Regional.DETER_RATIO, 1.5);
            NC("reg.a_base", Balance.Regional.A_BASE, 13); NC("reg.a_int", Balance.Regional.A_INT, 0.22); NC("reg.a_t", Balance.Regional.A_T, 3); NC("reg.a_s", Balance.Regional.A_S, 2); NC("reg.a_night", Balance.Regional.A_NIGHT, 2); NC("reg.a_fort", Balance.Regional.A_FORT, -3); NC("reg.air_a", Balance.Regional.AIR_A_MULT, 0.7);
            NC("reg.e_escort", Balance.Regional.E_ESCORT, 18); NC("reg.e_escort_cmd", Balance.Regional.E_ESCORT_COMMAND_BONUS, 4); NC("reg.e_patrols", Balance.Regional.E_PATROLS, 6); NC("reg.e_recon", Balance.Regional.E_RECON, 6); NC("reg.e_air", Balance.Regional.E_AIR_COVER, 14);
            NC("reg.out_repelled", Balance.Regional.OUTCOME_REPELLED, 1.0); NC("reg.out_costly", Balance.Regional.OUTCOME_COSTLY, 0.6); NC("reg.out_overrun_escort", Balance.Regional.OUTCOME_OVERRUN_ESCORT, 0.3);
            NC("reg.costly_loss", Balance.Regional.COSTLY_CARGO_LOSS, 0.25); NC("reg.costly_hp", Balance.Regional.COSTLY_ESCORT_HP_LOSS, 0.30); NC("reg.overrun_hp", Balance.Regional.OVERRUN_ESCORT_HP_FRAC, 0.25);
            NC("reg.overrun_int", Balance.Regional.OVERRUN_INT, 6); NC("reg.repelled_int", Balance.Regional.REPELLED_INT, -4); NC("reg.costly_int", Balance.Regional.COSTLY_INT, -1);
            NC("reg.repelled_cap", Balance.Regional.REPELLED_CAPACITY, 0.5); NC("reg.ambush_frac", Balance.Regional.AMBUSH_RESOLVE_FRAC, 0.5); NC("reg.return_mult", Balance.Regional.TRANSIT_RETURN_MULT, 0.5);
            NC("reg.hub_adjacent", Balance.Regional.HUB_ADJACENT_EDGES, 3);
            NC("reg.slots_base", Balance.Regional.CONVOY_SLOTS_BASE, 2); NC("reg.slots_cap", Balance.Regional.CONVOY_SLOTS_CAP, 6);
            NC("reg.slots_doctrine", Balance.Regional.CONVOY_SLOTS_CONVOY_DOCTRINE, 1); NC("reg.slots_expansion", Balance.Regional.CONVOY_SLOTS_HUB_EXPANSION, 1); NC("reg.slots_joint", Balance.Regional.CONVOY_SLOTS_JOINT_LOGISTICS, 1);
            NC("reg.motor_cap", Balance.Regional.MOTOR_POOL_CAP, 12); NC("reg.queue_cap", Balance.Regional.CONVOY_QUEUE_CAP, 6);
            NC("reg.transports_min", Balance.Regional.CONVOY_TRANSPORTS_MIN, 1); NC("reg.transports_max", Balance.Regional.CONVOY_TRANSPORTS_MAX, 3); NC("reg.escorts_max", Balance.Regional.CONVOY_ESCORTS_MAX, 3); NC("reg.min_cargo", Balance.Regional.CONVOY_MIN_CARGO, 1);
            NC("reg.autosupply_period", Balance.Regional.AUTO_SUPPLY_PERIOD, 20); NC("reg.autosupply_max", Balance.Regional.AUTO_SUPPLY_MAX_DISPATCH, 2); NC("reg.autosupply_reserve", Balance.Regional.AUTO_SUPPLY_RESERVE, 25);
            NC("reg.autosupply_food", Balance.Regional.AUTO_SUPPLY_FOOD_MIN, 20); NC("reg.autosupply_water", Balance.Regional.AUTO_SUPPLY_WATER_MIN, 20); NC("reg.autosupply_days", Balance.Regional.AUTO_SUPPLY_DAYS, 3);
            NC("reg.autosupply_ammo_gp", Balance.Regional.AUTO_SUPPLY_AMMO_GP_MULT, 0.15); NC("reg.autosupply_ammo_days", Balance.Regional.AUTO_SUPPLY_AMMO_DAYS, 2); NC("reg.autosupply_ammo_flat", Balance.Regional.AUTO_SUPPLY_AMMO_FLAT, 10);
            NC("reg.autosupply_med", Balance.Regional.AUTO_SUPPLY_MED, 5); NC("reg.autosupply_fuel", Balance.Regional.AUTO_SUPPLY_FUEL, 8); NC("reg.autosupply_mats", Balance.Regional.AUTO_SUPPLY_MATS, 10); NC("reg.autosupply_parts", Balance.Regional.AUTO_SUPPLY_PARTS, 6);
            NC("reg.autosupply_min_deficit", Balance.Regional.AUTO_SUPPLY_MIN_DEFICIT, 12); NC("reg.autosupply_escort_risk", Balance.Regional.AUTO_SUPPLY_ESCORT_RISK_MIN, 0.08); NC("reg.autosupply_escort_ratio", Balance.Regional.AUTO_SUPPLY_ESCORT_RATIO, 0.9); NC("reg.autosupply_escort_max", Balance.Regional.AUTO_SUPPLY_ESCORT_MAX, 3);
            NC("reg.int_drift_base", Balance.Regional.INT_DRIFT_BASE, 0.55); NC("reg.int_drift_s", Balance.Regional.INT_DRIFT_S, 0.20); NC("reg.int_drift_patrols", Balance.Regional.INT_DRIFT_PATROLS, -0.30); NC("reg.int_drift_fort", Balance.Regional.INT_DRIFT_FORT, -0.20);
            NC("reg.int_drift_intel", Balance.Regional.INT_DRIFT_INTEL, -0.25); NC("reg.int_drift_intel_spend", Balance.Regional.INT_DRIFT_INTEL_SPEND, 10); NC("reg.int_drift_ctrl", Balance.Regional.INT_DRIFT_CONTROL, -0.20); NC("reg.int_drift_ctrl_base", Balance.Regional.INT_DRIFT_CONTROL_BASE, 70); NC("reg.int_drift_ctrl_div", Balance.Regional.INT_DRIFT_CONTROL_DIV, 10); NC("reg.int_drift_ctrl_cap", Balance.Regional.INT_DRIFT_CONTROL_CAP, 3);
            NC("reg.int_drift_pact", Balance.Regional.INT_DRIFT_SECURITY_PACT, -0.10);
            NC("reg.recon_cost", Balance.Regional.RECON_COST, 15); NC("reg.recon_cost_rp", Balance.Regional.RECON_COST_ROUTE_PLANNING, 8); NC("reg.recon_secs", Balance.Regional.RECON_SECS, 360); NC("reg.recon_secs_rp", Balance.Regional.RECON_SECS_ROUTE_PLANNING, 540);
            NC("reg.recon_exact_intel", Balance.Regional.RECON_EXACT_INTEL, 20); NC("reg.recon_exact_intel_rp", Balance.Regional.RECON_EXACT_INTEL_ROUTE_PLANNING, 10); NC("reg.fort_exposure", Balance.Regional.FORT_EXPOSURE_MULT, 0.8); NC("reg.fort_drift", Balance.Regional.FORT_DRIFT, -0.20);

            List<string> convoys = new List<string>();
            for (int i = 0; i < Balance.Convoys.All.Length; i++)
            {
                ConvoyUnitDef c = Balance.Convoys.All[i];
                convoys.Add(c.Key + "|" + c.Name + "|" + F(c.Cargo) + "|" + F(c.SecsPerEdge) + "|" + F(c.FuelPerEdge) + "|" + F(c.Hp) + "|" + F(c.EscortPower) + "|" + Fa(c.Cost) + "|" + F(c.BuildSecs) + "|" + c.PrereqTech);
            }
            string[] expConvoys = new string[]
            {
                "truck|Convoy Truck|40|45|2|80|0|0,0,0,12,0,0,3,1|10|",
                "heavy_truck|Heavy Truck|80|60|4|120|0|0,0,0,22,0,0,6,2|16|convoy_doctrine",
                "airlift|Transport Helicopter|24|20|6|110|0|0,0,0,24,0,0,12,2|18|air_bridge",
                "escort_apc|APC Escort|0|0|2|160|18|0,0,0,20,0,0,6,2|14|escort_command"
            };
            CompareList("convoys", convoys.ToArray(), expConvoys);

            // ---------------- Techs (27) ----------------
            List<string> techs = new List<string>();
            for (int i = 0; i < Balance.Techs.All.Length; i++)
            {
                TechDef t = Balance.Techs.All[i];
                techs.Add(t.Key + "|" + t.Name + "|" + t.Tier + "|" + Fa(t.Cost) + "|" + F(t.Secs) + "|" + t.PrereqTech + "|" + t.PrereqText + "|" + t.PrereqLevel);
            }
            string[] expTechs = new string[]
            {
                "field_engineering|Field Engineering|1|0,0,0,28,0,0,14,0|45|||-1",
                "water_purification|Water Purification|1|0,0,0,24,0,0,12,0|40|||-1",
                "field_medicine|Field Medicine|1|0,0,4,18,0,0,12,0|45|||-1",
                "garrison_doctrine|Garrison Doctrine|1|0,0,0,0,0,12,16,0|50|||-1",
                "combined_arms|Combined Arms|1|0,0,0,30,8,0,20,0|60|||-1",
                "air_logistics|Air Logistics|1|0,0,0,26,10,0,20,0|60|||-1",
                "regional_net|Regional Command Net|2|0,0,0,20,10,0,20,0|90||A built, powered Comms & Radar in a Secured zone|-1",
                "convoy_doctrine|Convoy Doctrine|2|0,0,0,20,8,0,16,0|60|regional_net|regional_net|-1",
                "route_planning|Route Planning Centre|2|0,0,0,0,8,0,14,0|60|regional_net|regional_net|-1",
                "escort_command|Escort Command|2|0,0,0,0,0,10,14,0|60|regional_net|regional_net|-1",
                "corridor_patrols|Corridor Patrols|2|0,0,0,0,10,10,18,0|90|convoy_doctrine|convoy_doctrine|-1",
                "air_bridge|Air Bridge|2|0,0,0,0,10,0,18,0|90|air_logistics|air_logistics (T1)|-1",
                "hardened_depots|Hardened Depots|2|0,0,0,30,0,0,12,0|60|regional_net|regional_net|-1",
                "national_authority|National Command Authority|3|0,0,0,40,15,0,30,0|180||L >= 1|1",
                "cyber_command|Cyber Command|3|0,0,0,0,10,0,30,0|120|national_authority|national_authority|-1",
                "signal_corps|Signal Corps|3|0,0,0,0,12,0,24,0|120|national_authority|national_authority|-1",
                "rapid_response_wing|Rapid Response Wing|3|0,0,0,20,15,0,24,0|150|national_authority|national_authority|-1",
                "grid_isolation|Grid Isolation|3|0,0,0,20,0,0,22,0|120|national_authority|national_authority|-1",
                "frequency_hopping|Frequency Hopping|3|0,0,0,0,8,0,22,0|120|national_authority|national_authority|-1",
                "civic_comms|Civic Comms|3|0,0,0,0,8,0,20,0|120|national_authority|national_authority|-1",
                "continental_charter|Continental Command Charter|4|0,0,0,80,30,0,60,0|240||L >= 2|2",
                "joint_logistics|Joint Logistics|4|0,0,0,0,25,0,50,0|180||L >= 2|2",
                "joint_task_force|Joint Task Force|4|0,0,0,0,20,30,50,0|180||L >= 2|2",
                "security_pact|Security Pact Framework|4|0,0,0,0,30,0,60,0|240|continental_charter|continental_charter|-1",
                "global_mandate|Global Recovery Mandate|5|0,0,0,100,40,0,80,0|300||L >= 3|3",
                "global_early_warning|Global Early Warning|5|0,0,0,0,30,0,70,0|240|global_mandate|global_mandate|-1",
                "unified_command|Unified Command|5|0,0,0,0,40,0,80,0|240|global_mandate|global_mandate|-1"
            };
            CompareList("techs", techs.ToArray(), expTechs);
            int t1 = 0, t2 = 0, t3 = 0, t4 = 0, t5 = 0;
            for (int i = 0; i < Balance.Techs.All.Length; i++)
            {
                int tier = Balance.Techs.All[i].Tier;
                if (tier == 1) t1++; else if (tier == 2) t2++; else if (tier == 3) t3++; else if (tier == 4) t4++; else if (tier == 5) t5++;
            }
            NC("techs.count_total", Balance.Techs.All.Length, 27); NC("techs.count_t1", t1, 6); NC("techs.count_t2", t2, 7); NC("techs.count_t3", t3, 7); NC("techs.count_t4", t4, 4); NC("techs.count_t5", t5, 3);
            NC("techs.consts", Balance.Techs.TIER1_COUNT + Balance.Techs.TIER2_COUNT + Balance.Techs.TIER3_COUNT + Balance.Techs.TIER4_COUNT + Balance.Techs.TIER5_COUNT, 27);

            // ---------------- Projects (17) ----------------
            List<string> projs = new List<string>();
            for (int i = 0; i < Balance.Projects.All.Length; i++)
            {
                ProjectDef p = Balance.Projects.All[i];
                projs.Add(p.Key + "|" + p.Name + "|" + p.Scope + "|" + Fa(p.Cost) + "|" + F(p.Secs) + "|" + p.PrereqTech + "|" + p.PrereqBuilding + "|" + F1(p.Once));
            }
            string[] expProjs = new string[]
            {
                "biofuel_refinery|Biofuel Refinery|region|0,0,0,60,0,0,20,0|180|||0",
                "hub_expansion|Hub Expansion|region|0,0,0,50,0,0,20,0|120|||1",
                "corridor_fortification|Hub Corridor Fortification|region|0,0,0,40,0,20,15,0|120|corridor_patrols||0",
                "regional_arsenal|Regional Arsenal|region|0,0,0,50,0,0,25,0|150|||0",
                "nat_refinery|National Refinery Restart|country|0,0,0,60,0,0,20,0|360||natcap|0",
                "nat_pharma|Pharmaceutical Plant|country|0,0,5,50,0,0,30,0|360||natcap|0",
                "nat_arsenal|National Arsenal Line|country|0,0,0,70,0,0,30,0|360||natcap|0",
                "nat_rail|Rail & Airlift Command|country|0,0,0,60,10,0,35,0|270||natcap|0",
                "nat_guard|National Guard Mobilisation|country|0,0,0,50,0,30,15,0|120||natcap|0",
                "nat_deterrent|Strategic Deterrent Posture|country|0,0,0,80,30,0,50,0|360||natcap|0",
                "nat_ledger|Hardened Ledger & Backup Nodes|country|0,0,0,40,0,0,40,0|180||natcap|0",
                "nat_microgrid|Decentralised Microgrids|country|0,0,0,50,0,0,30,0|180||natcap|0",
                "cont_airlift|Continental Airlift Command|continent|0,0,0,80,20,0,40,0|360|||0",
                "cont_deterrent|Continental Deterrent Shield|continent|0,0,0,60,0,0,40,0|360|||0",
                "cont_relief|Continental Relief Corps|continent|0,0,0,60,0,0,30,0|270|||0",
                "glob_surge|Global Reconstruction Surge|globe|60,0,20,60,0,0,40,0|540|||0",
                "glob_stability_force|Global Stability Force|globe|0,0,0,80,0,0,40,30|540|||0"
            };
            CompareList("projects", projs.ToArray(), expProjs);

            // ---------------- Cyber (6 + weights + constants) ----------------
            List<string> cyber = new List<string>();
            for (int i = 0; i < Balance.Cyber.All.Length; i++)
            {
                CyberDef c = Balance.Cyber.All[i];
                cyber.Add(c.Key + "|" + c.Name + "|" + F(c.BaseDur) + "|" + F1(c.RegionScope) + "|" + F1(c.Hidden) + "|" + c.Scope + "|" + c.CounterKey + "|" + Fa(c.CounterCost) + "|" + F(c.CounterSecs) + "|" + F(c.CounterCooldown));
            }
            string[] expCyber = new string[]
            {
                "blackout|Comms Blackout|150|1|0|region|reroute_relay|0,0,0,0,0,0,6,0|30|0",
                "stock_spoof|Ledger Skim|120|0|1|pool|audit_stock|0,0,0,0,0,0,0,0|0|90",
                "order_spoof|Ghost Orders|180|0|1|country|stand_down|0,0,0,0,0,0,0,0|0|0",
                "grid_shutdown|Grid Blackout|120|1|0|region|isolate_grid|0,0,0,0,8,0,0,0|20|0",
                "drone_jam|Signal Jamming|150|1|0|region|reboot_uplink|0,0,0,0,0,0,8,0|30|0",
                "misinfo|Disinformation|180|0|1|country|emergency_broadcast|0,0,0,0,6,0,2,0|20|60"
            };
            CompareList("cyber.kinds", cyber.ToArray(), expCyber);
            NS("cyber.w01.keys", Fkeys(Balance.Cyber.WEIGHT_KEYS_T01), "blackout,stock_spoof,misinfo,order_spoof");
            NS("cyber.w01", Fa(Balance.Cyber.WEIGHTS_T01), "30,25,25,20");
            NS("cyber.w2.keys", Fkeys(Balance.Cyber.WEIGHT_KEYS_T2), "blackout,stock_spoof,misinfo,order_spoof,grid_shutdown,drone_jam");
            NS("cyber.w2", Fa(Balance.Cyber.WEIGHTS_T2), "22,20,18,16,14,10");
            NS("cyber.w3.keys", Fkeys(Balance.Cyber.WEIGHT_KEYS_T3), "blackout,stock_spoof,order_spoof,grid_shutdown,drone_jam,misinfo");
            NS("cyber.w3", Fa(Balance.Cyber.WEIGHTS_T3), "18,18,16,18,16,14");
            NC("cyber.ap_base", Balance.Cyber.AP_BASE, 25); NC("cyber.ap_threat", Balance.Cyber.AP_THREAT, 0.5); NC("cyber.ap_t", Balance.Cyber.AP_T, 5);
            NC("cyber.ap_multi_base", Balance.Cyber.AP_MULTI_BASE, 35); NC("cyber.ap_multi_t", Balance.Cyber.AP_MULTI_T, 5);
            NC("cyber.p_base", Balance.Cyber.P_SUCCESS_BASE, 0.20); NC("cyber.p_div", Balance.Cyber.P_SUCCESS_DIV, 130); NC("cyber.p_min", Balance.Cyber.P_SUCCESS_MIN, 0.05); NC("cyber.p_max", Balance.Cyber.P_SUCCESS_MAX, 0.90);
            NC("cyber.reset_base", Balance.Cyber.GATE_RESET_BASE, 260); NC("cyber.reset_threat", Balance.Cyber.GATE_RESET_THREAT, 2.5); NC("cyber.reset_t", Balance.Cyber.GATE_RESET_T, 12); NC("cyber.reset_min", Balance.Cyber.GATE_RESET_MIN, 90); NC("cyber.reset_max", Balance.Cyber.GATE_RESET_MAX, 260);
            NC("cyber.team_dur", Balance.Cyber.TEAM_DUR_MULT, 0.85); NC("cyber.pending", Balance.Cyber.PENDING_SECS, 30);
            NC("cyber.detect_base", Balance.Cyber.DETECT_BASE, 0.15); NC("cyber.detect_cd", Balance.Cyber.DETECT_CD_DIV, 150); NC("cyber.detect_signal", Balance.Cyber.DETECT_SIGNAL, 0.40); NC("cyber.detect_team", Balance.Cyber.DETECT_PER_TEAM, 0.08); NC("cyber.detect_min", Balance.Cyber.DETECT_MIN, 0.10); NC("cyber.detect_max", Balance.Cyber.DETECT_MAX, 0.95);
            NC("cyber.def_base", Balance.Cyber.DEF_BASE, 10); NC("cyber.def_comms", Balance.Cyber.DEF_COMMS, 2); NC("cyber.def_comms_cap", Balance.Cyber.DEF_COMMS_CAP, 10); NC("cyber.def_node", Balance.Cyber.DEF_NODE, 2); NC("cyber.def_node_cap", Balance.Cyber.DEF_NODE_CAP, 4);
            NC("cyber.def_cybercmd", Balance.Cyber.DEF_CYBER_COMMAND, 15); NC("cyber.def_signal", Balance.Cyber.DEF_SIGNAL_CORPS, 8); NC("cyber.def_team", Balance.Cyber.DEF_TEAM, 10); NC("cyber.def_team_cap", Balance.Cyber.DEF_TEAM_CAP, 3); NC("cyber.def_ledger", Balance.Cyber.DEF_NAT_LEDGER, 10); NC("cyber.def_cap", Balance.Cyber.DEF_CAP, 100);
            NC("cyber.td_base", Balance.Cyber.THREAT_DRIFT_BASE, 0.50); NC("cyber.td_t", Balance.Cyber.THREAT_DRIFT_T, 0.35); NC("cyber.td_secured", Balance.Cyber.THREAT_DRIFT_SECURED, 0.04);
            NC("cyber.td_cmd", Balance.Cyber.THREAT_DRIFT_CYBER_COMMAND, -0.45); NC("cyber.td_team", Balance.Cyber.THREAT_DRIFT_TEAM, -0.15); NC("cyber.td_team_cap", Balance.Cyber.THREAT_DRIFT_TEAM_CAP, 3); NC("cyber.td_ledger", Balance.Cyber.THREAT_DRIFT_NAT_LEDGER, -0.30); NC("cyber.td_blocked", Balance.Cyber.THREAT_DRIFT_BLOCKED, -0.50);
            NC("cyber.skim_max", Balance.Cyber.SKIM_MAX, 60); NC("cyber.skim_frac", Balance.Cyber.SKIM_FRAC, 0.12); NC("cyber.skim_ledger", Balance.Cyber.SKIM_NAT_LEDGER_MULT, 0.5); NC("cyber.skim_auto", Balance.Cyber.SKIM_AUTO_REVEAL_FRAC, 0.5);
            NC("cyber.audit_frac", Balance.Cyber.AUDIT_RECOVER_FRAC, 0.5); NC("cyber.audit_intel", Balance.Cyber.AUDIT_INTEL, 6); NC("cyber.audit_threat", Balance.Cyber.AUDIT_THREAT, -2); NC("cyber.audit_cd", Balance.Cyber.AUDIT_CD, 90);
            NC("cyber.reroute_parts", Balance.Cyber.REROUTE_COST_PARTS, 6); NC("cyber.reroute_secs", Balance.Cyber.REROUTE_SECS, 30);
            NC("cyber.isolate_fuel", Balance.Cyber.ISOLATE_COST_FUEL, 8); NC("cyber.isolate_secs", Balance.Cyber.ISOLATE_SECS, 20); NC("cyber.grid_iso_mult", Balance.Cyber.GRID_ISOLATION_DUR_MULT, 0.5);
            NC("cyber.grid_supply", Balance.Cyber.GRID_SUPPLY_MULT, 0.5); NC("cyber.grid_supply_soft", Balance.Cyber.GRID_SUPPLY_MULT_SOFT, 0.75); NC("cyber.grid_stab", Balance.Cyber.GRID_STAB_EXTRA, -0.20);
            NC("cyber.reboot_parts", Balance.Cyber.REBOOT_COST_PARTS, 8); NC("cyber.reboot_secs", Balance.Cyber.REBOOT_SECS, 30);
            NC("cyber.freq_mult", Balance.Cyber.FREQ_HOPPING_DUR_MULT, 0.5); NC("cyber.jam_hel", Balance.Cyber.DRONE_JAM_HEL_SPEED, 0.7);
            NC("cyber.broadcast_fuel", Balance.Cyber.BROADCAST_COST_FUEL, 6); NC("cyber.broadcast_parts", Balance.Cyber.BROADCAST_COST_PARTS, 2); NC("cyber.broadcast_secs", Balance.Cyber.BROADCAST_SECS, 20); NC("cyber.broadcast_stab", Balance.Cyber.BROADCAST_STAB, 0.5); NC("cyber.broadcast_cd", Balance.Cyber.BROADCAST_CD, 60); NC("cyber.broadcast_cd_civic", Balance.Cyber.BROADCAST_CD_CIVIC, 30);
            NC("cyber.verify_secs", Balance.Cyber.VERIFY_SECS, 5); NC("cyber.verify_all_parts", Balance.Cyber.VERIFY_ALL_PARTS, 4);
            NC("cyber.misinfo_stab", Balance.Cyber.MISINFO_STAB_TOTAL, -2.0); NC("cyber.misinfo_ctrl", Balance.Cyber.MISINFO_CONTROL_TOTAL, -1.5); NC("cyber.misinfo_phantom", Balance.Cyber.MISINFO_PHANTOM_SECS, 60);
            NC("cyber.civic_misinfo", Balance.Cyber.CIVIC_COMMS_MISINFO_MULT, 0.5); NC("cyber.civic_coup", Balance.Cyber.CIVIC_COMMS_COUP_MULT, 0.5);
            NC("cyber.blackout_signal", Balance.Cyber.BLACKOUT_DUR_SIGNAL_CORPS, 0.6); NC("cyber.spoof_chance", Balance.Cyber.SPOOF_CHANCE, 0.5); NC("cyber.spoof_int", Balance.Cyber.SPOOF_AUTO_INTERDICTION, 4.0);
            NC("cyber.counterhack_parts", Balance.Cyber.COUNTERHACK_COST_PARTS, 10); NC("cyber.counterhack_secs", Balance.Cyber.COUNTERHACK_SECS, 20); NC("cyber.counterhack_base", Balance.Cyber.COUNTERHACK_BASE, 0.5); NC("cyber.counterhack_div", Balance.Cyber.COUNTERHACK_CD_DIV, 200); NC("cyber.counterhack_cap", Balance.Cyber.COUNTERHACK_CAPACITY, 3);
            NC("cyber.team_max", Balance.Cyber.TEAM_MAX, 3); NS("cyber.team_cost", Fa(Balance.Cyber.TEAM_COST), "0,0,0,0,0,0,10,4"); NC("cyber.team_secs", Balance.Cyber.TEAM_SECS, 20); NC("cyber.team_def", Balance.Cyber.TEAM_DEF, 10); NC("cyber.team_detect", Balance.Cyber.TEAM_DETECT, 0.08);
            NC("cyber.rrg_cd", Balance.Cyber.RRG_COOLDOWN, 120); NC("cyber.rrg_cd_bonus", Balance.Cyber.RRG_COOLDOWN_BONUS, 30); NC("cyber.rrg_charges", Balance.Cyber.RRG_BASE_CHARGES, 1); NS("cyber.rrg_cost", Fa(Balance.Cyber.RRG_COST), "0,0,0,0,8,10,0,0");
            NC("cyber.rrg_dmg", Balance.Cyber.RRG_STRIKE_DMG, 100); NC("cyber.rrg_targets", Balance.Cyber.RRG_STRIKE_TARGETS, 6); NC("cyber.rrg_buff", Balance.Cyber.RRG_BUFF, 0.20); NC("cyber.rrg_buff_secs", Balance.Cyber.RRG_BUFF_SECS, 60);
            NC("cyber.rrg_gp", Balance.Cyber.RRG_DELEGATED_GP, 15); NC("cyber.rrg_air", Balance.Cyber.RRG_AIR_COVER_SECS, 180);
            NC("cyber.recon_fuel", Balance.Cyber.RECON_FLIGHT_COST_FUEL, 6); NC("cyber.recon_intel", Balance.Cyber.RECON_FLIGHT_INTEL, 30); NC("cyber.recon_secs", Balance.Cyber.RECON_FLIGHT_SECS, 180);
            NC("cyber.block_intel", Balance.Cyber.BLOCK_INTEL, 4); NC("cyber.block_threat", Balance.Cyber.BLOCK_THREAT, -2); NC("cyber.block_cap", Balance.Cyber.BLOCK_CAPACITY, 0.5);

            // ---------------- National freight / lift / offensives ----------------
            NC("nat.freight_queue", Balance.National.FREIGHT_QUEUE_CAP, 6); NC("nat.freight_transit", Balance.National.FREIGHT_IN_TRANSIT_CAP, 2);
            NC("nat.freight_base", Balance.National.FREIGHT_BASE_SECS, 60); NC("nat.freight_per10", Balance.National.FREIGHT_SECS_PER_10, 1.5); NC("nat.freight_fuel_div", Balance.National.FREIGHT_FUEL_DIV, 25);
            NC("nat.freight_rail_t", Balance.National.FREIGHT_TIME_RAIL, 0.7); NC("nat.freight_jl_t", Balance.National.FREIGHT_TIME_JOINT_LOGISTICS, 0.7); NC("nat.freight_block_t", Balance.National.FREIGHT_TIME_BLOCKADE, 2.0);
            NC("nat.freight_rail_f", Balance.National.FREIGHT_FUEL_RAIL, 0.75); NC("nat.freight_jl_f", Balance.National.FREIGHT_FUEL_JOINT_LOGISTICS, 0.75); NC("nat.freight_block_f", Balance.National.FREIGHT_FUEL_BLOCKADE, 1.5);
            NC("nat.lift_queue", Balance.National.LIFT_QUEUE_CAP, 6); NC("nat.lift_base", Balance.National.LIFT_BASE_SECS, 90); NC("nat.lift_per20", Balance.National.LIFT_SECS_PER_20, 1.0); NC("nat.lift_fuel_div", Balance.National.LIFT_FUEL_DIV, 40);
            NC("nat.lift_t", Balance.National.LIFT_TIME_MOD, 0.7); NC("nat.lift_f", Balance.National.LIFT_FUEL_MOD, 0.75);
            NS("nat.jtf_cost", Fa(Balance.National.JTF_COST), "0,0,0,0,30,60,0,15"); NC("nat.jtf_secs", Balance.National.JTF_SECS, 360); NC("nat.jtf_cap", Balance.National.JTF_CAPACITY, 12); NC("nat.jtf_cd", Balance.National.JTF_COOLDOWN, 180);
            NS("nat.sw_cost", Fa(Balance.National.STILL_WATER_COST), "0,0,0,0,60,120,0,40"); NC("nat.sw_secs", Balance.National.STILL_WATER_SECS, 540); NC("nat.sw_cap", Balance.National.STILL_WATER_CAPACITY, 20);

            // ---------------- Global ----------------
            NC("glob.esc_base", Balance.Global.ESC_BASE, 8); NC("glob.esc_l", Balance.Global.ESC_L, 15); NC("glob.esc_gri", Balance.Global.ESC_GRI, 0.22); NC("glob.esc_det", Balance.Global.ESC_DET, 12);
            NC("glob.esc_up", Balance.Global.ESC_DRIFT_UP, 1.2); NC("glob.esc_down", Balance.Global.ESC_DRIFT_DOWN, 3.0); NC("glob.tier_div", Balance.Global.TIER_DIV, 20); NC("glob.tier_max", Balance.Global.TIER_MAX, 4); NC("glob.det_max", Balance.Global.DET_MAX, 3);
            NC("glob.cap_max", Balance.Global.CAP_MAX, 100); NC("glob.cap_regen", Balance.Global.CAP_REGEN, 0.35); NC("glob.cap_regen_det", Balance.Global.CAP_REGEN_DET, 0.15);
            NC("glob.cap_wave", Balance.Global.CAP_REWARD_WAVE_REPELLED, 0.4); NC("glob.cap_ambush", Balance.Global.CAP_REWARD_AMBUSH_REPELLED, 0.5); NC("glob.cap_cyber", Balance.Global.CAP_REWARD_CYBER_BLOCKED, 0.5);
            NC("glob.cap_hack", Balance.Global.CAP_REWARD_COUNTERHACK, 3.0); NC("glob.cap_bluff", Balance.Global.CAP_REWARD_DEFY_BLUFF, 8.0); NC("glob.cap_counterforce", Balance.Global.CAP_REWARD_COUNTERFORCE, 15.0);
            NC("glob.cap_jtf", Balance.Global.CAP_REWARD_JTF, 12.0); NC("glob.cap_sw", Balance.Global.CAP_REWARD_STILL_WATER, 20.0);
            NC("glob.timer_base", Balance.Global.GLOBAL_TIMER_BASE, 340); NC("glob.timer_esc", Balance.Global.GLOBAL_TIMER_ESC, 2.5); NC("glob.timer_min", Balance.Global.GLOBAL_TIMER_MIN, 120); NC("glob.timer_max", Balance.Global.GLOBAL_TIMER_MAX, 340);
            NC("glob.tg_cap", Balance.Global.TELEGRAPH_CAP, 90); NC("glob.early", Balance.Global.EARLY_WARNING_BONUS, 40); NC("glob.rerolls", Balance.Global.GLOBAL_KIND_REROLLS, 3);
            NC("glob.bm_base", Balance.Global.BM_BASE, 10); NC("glob.bm_esc", Balance.Global.BM_ESC, 0.25); NC("glob.bm_t", Balance.Global.BM_T, 2); NC("glob.bm_cap", Balance.Global.BM_CAP, 24); NC("glob.bm_pact", Balance.Global.BM_SECURITY_PACT, 0.8); NC("glob.bm_unified", Balance.Global.BM_UNIFIED, 0.75); NC("glob.bm_columns", Balance.Global.BM_COLUMN_CAP, 2);
            NS("glob.w1.keys", Fkeys(Balance.Global.WEIGHT_KEYS_T1), "blockade,proxy_offensive"); NS("glob.w1", Fa(Balance.Global.GLOBAL_WEIGHTS_T1), "40,60");
            NS("glob.w2.keys", Fkeys(Balance.Global.WEIGHT_KEYS_T2), "blockade,proxy_offensive,coup_attempt,economic_shock"); NS("glob.w2", Fa(Balance.Global.GLOBAL_WEIGHTS_T2), "25,35,20,20");
            NS("glob.w3.keys", Fkeys(Balance.Global.WEIGHT_KEYS_T3), "blockade,proxy_offensive,coup_attempt,economic_shock,orbital_disruption,multi_theatre"); NS("glob.w3", Fa(Balance.Global.GLOBAL_WEIGHTS_T3), "18,25,15,14,16,12");
            NS("glob.w4.keys", Fkeys(Balance.Global.WEIGHT_KEYS_T4), "blockade,proxy_offensive,coup_attempt,economic_shock,orbital_disruption,multi_theatre"); NS("glob.w4", Fa(Balance.Global.GLOBAL_WEIGHTS_T4), "15,22,12,10,15,18");
            NC("glob.blockade_dur", Balance.Global.BLOCKADE_DURATION, 360); NC("glob.blockade_det1", Balance.Global.BLOCKADE_DURATION_DET1, 180); NC("glob.blockade_tg", Balance.Global.BLOCKADE_TELEGRAPH_BONUS, 60);
            NC("glob.blockade_stab", Balance.Global.BLOCKADE_STAB_PER_DAY, -0.20); NC("glob.blockade_fuel", Balance.Global.BLOCKADE_BREAK_FUEL, 10); NC("glob.blockade_ammo", Balance.Global.BLOCKADE_BREAK_AMMO, 15); NC("glob.blockade_break", Balance.Global.BLOCKADE_BREAK_SECS, 60);
            NC("glob.proxy_tg", Balance.Global.PROXY_TG_BASE, 20); NC("glob.proxy_pact_tg", Balance.Global.PROXY_TG_SECURITY_PACT, 40); NC("glob.proxy_ew_tg", Balance.Global.PROXY_TG_EARLY_WARNING, 40);
            NC("glob.proxy_rp", Balance.Global.PROXY_RP_MULT, 2.2); NC("glob.proxy_rp_pact", Balance.Global.PROXY_RP_MULT_SECURITY_PACT, 1.8);
            NC("glob.coup_tg", Balance.Global.COUP_TG_BASE, 0); NC("glob.coup_tg_extra", Balance.Global.COUP_TG_EXTRA, 60); NC("glob.coup_cd_thresh", Balance.Global.COUP_CD_THRESHOLD, 40); NC("glob.coup_dur", Balance.Global.COUP_DURATION, 120);
            NC("glob.coup_ctrl", Balance.Global.COUP_CONTROL_LOSS, 15); NC("glob.coup_stab", Balance.Global.COUP_STABILITY_LOSS, 12); NC("glob.coup_contest", Balance.Global.COUP_CONTEST_BELOW_CONTROL, 50); NC("glob.coup_expose", Balance.Global.COUP_EXPOSE_INTEL, 25);
            NC("glob.econ_dur", Balance.Global.ECONOMIC_DURATION, 360); NC("glob.econ_det2", Balance.Global.ECONOMIC_DURATION_DET2, 180); NC("glob.econ_loss", Balance.Global.ECONOMIC_LOSS_FRAC, 0.15); NC("glob.econ_ledger", Balance.Global.ECONOMIC_LOSS_NAT_LEDGER, 0.075); NC("glob.econ_stab", Balance.Global.ECONOMIC_STAB_PER_DAY, -0.25);
            NC("glob.econ_parts", Balance.Global.ECONOMIC_AUDIT_COST_PARTS, 10); NC("glob.econ_secs", Balance.Global.ECONOMIC_AUDIT_SECS, 30);
            NC("glob.orb_dur", Balance.Global.ORBITAL_DURATION, 180); NC("glob.orb_signal", Balance.Global.ORBITAL_DURATION_SIGNAL_CORPS_MULT, 0.6); NC("glob.orb_parts", Balance.Global.ORBITAL_FALLBACK_COST_PARTS, 15); NC("glob.orb_secs", Balance.Global.ORBITAL_FALLBACK_SECS, 30); NC("glob.orb_rrg_delay", Balance.Global.ORBITAL_RRG_DELAY, 20);
            NC("glob.multi_tg", Balance.Global.MULTI_TG_BASE, 20); NC("glob.multi_tg_ew", Balance.Global.MULTI_TG_EARLY_WARNING, 40); NC("glob.multi_ap_base", Balance.Global.MULTI_CYBER_AP_BASE, 35); NC("glob.multi_ap_t", Balance.Global.MULTI_CYBER_AP_T, 5); NC("glob.multi_int", Balance.Global.MULTI_INTERDICTION_ADD, 10);
            NS("glob.wmd_title", Balance.Global.WMD_TITLE, "DIRECTORATE STRATEGIC ULTIMATUM");
            NC("glob.wmd_bluff_esc", Balance.Global.WMD_DEFY_BLUFF_ESC, -25); NC("glob.wmd_bluff_cap", Balance.Global.WMD_DEFY_BLUFF_CAP, 8);
            NC("glob.wmd_strike_ctrl", Balance.Global.WMD_DEFY_STRIKE_CONTROL, 20); NC("glob.wmd_strike_stab", Balance.Global.WMD_DEFY_STRIKE_STAB, 20); NC("glob.wmd_strike_loss", Balance.Global.WMD_DEFY_STRIKE_STOCK_LOSS, 0.25); NC("glob.wmd_strike_esc", Balance.Global.WMD_DEFY_STRIKE_ESC, -10);
            NC("glob.wmd_cease_esc", Balance.Global.WMD_CEASEFIRE_ESC, -20); NC("glob.wmd_cease_cede", Balance.Global.WMD_CEASEFIRE_CEDE, 0.20); NC("glob.wmd_cease_cap", Balance.Global.WMD_CEASEFIRE_CAP, 5); NC("glob.wmd_cease_pause", Balance.Global.WMD_CEASEFIRE_PAUSE_SECS, 360);
            NC("glob.wmd_cf_esc", Balance.Global.WMD_COUNTERFORCE_ESC, 40); NC("glob.wmd_cf_cap", Balance.Global.WMD_COUNTERFORCE_CAP, 15); NS("glob.wmd_cf_cost", Fa(Balance.Global.WMD_COUNTERFORCE_COST), "0,0,0,0,30,50,0,0");

            List<string> gattacks = new List<string>();
            for (int i = 0; i < Balance.Global.All.Length; i++)
            {
                GlobalAttackDef ga = Balance.Global.All[i];
                gattacks.Add(ga.Key + "|" + ga.Name + "|" + ga.MinTier + "|" + F(ga.BaseTelegraph) + "|" + F(ga.Duration) + "|" + ga.CounterKey + "|" + Fa(ga.CounterCost) + "|" + F(ga.CounterSecs) + "|" + F(ga.CounterIntel) + "|" + ga.RequiresTech);
            }
            string[] expGAttacks = new string[]
            {
                "blockade|Trade Blockade|1|0|360|break_blockade|0,0,0,0,10,15,0,0|60|0|",
                "proxy_offensive|Proxy Offensive|1|20|0||0,0,0,0,0,0,0,0|0|0|",
                "coup_attempt|Coup Attempt|2|0|120|expose_network|0,0,0,0,0,0,0,0|0|25|",
                "economic_shock|Aid Diversion|2|0|360|audit_corridors|0,0,0,0,0,0,10,0|30|0|",
                "orbital_disruption|Orbital / Comms Disruption|3|0|180|ground_relay_fallback|0,0,0,0,0,0,15,0|30|0|signal_corps",
                "multi_theatre|Coordinated Multi-Theatre Strikes|3|20|0||0,0,0,0,0,0,0,0|0|0|",
                "wmd_ultimatum|Strategic Ultimatum|4|0|0||0,0,0,0,0,0,0,0|0|0|"
            };
            CompareList("global.attacks", gattacks.ToArray(), expGAttacks);

            // ---------------- GRI ----------------
            NC("gri.w_territory", Balance.Gri.GRI_W_TERRITORY, 0.30); NC("gri.w_stability", Balance.Gri.GRI_W_STABILITY, 0.25); NC("gri.w_logistics", Balance.Gri.GRI_W_LOGISTICS, 0.20); NC("gri.w_infra", Balance.Gri.GRI_W_INFRASTRUCTURE, 0.15); NC("gri.w_containment", Balance.Gri.GRI_W_CONTAINMENT, 0.10);
            NC("gri.log_base", Balance.Gri.GRI_LOGISTICS_BASE, 180); NC("gri.log_l", Balance.Gri.GRI_LOGISTICS_L, 180);
            NC("gri.cont_cap", Balance.Gri.GRI_CONTAINMENT_CAP, 0.8); NC("gri.cont_esc", Balance.Gri.GRI_CONTAINMENT_ESC, 0.15);
            NC("gri.victory", Balance.Gri.GRI_VICTORY_MIN, 70); NC("gri.collapse", Balance.Gri.GRI_COLLAPSE_MAX, 10); NC("gri.ring_days", Balance.Gri.LOGISTICS_RING_DAYS, 3); NC("gri.history_cap", Balance.Gri.GRI_HISTORY_CAP, 40);
            NC("gri.state_locked", Balance.Gri.GRI_STATE_LOCKED, 0); NC("gri.state_unentered", Balance.Gri.GRI_STATE_UNENTERED, 0); NC("gri.state_expedition", Balance.Gri.GRI_STATE_EXPEDITION, 0.05); NC("gri.state_operation", Balance.Gri.GRI_STATE_OPERATION, 0.10);
            NC("gri.state_active_no_hq", Balance.Gri.GRI_STATE_ACTIVE_NO_HQ, 0.10); NC("gri.state_active_hq", Balance.Gri.GRI_STATE_ACTIVE_HQ, 0.35); NC("gri.state_secured", Balance.Gri.GRI_STATE_SECURED, 1.00); NC("gri.state_contested", Balance.Gri.GRI_STATE_CONTESTED, 0.25);
            NC("gri.infra_key", Balance.Gri.GRI_INFRA_KEY_SITE, 1.0); NC("gri.infra_std", Balance.Gri.GRI_INFRA_STD_SITE, 0.25); NC("gri.infra_key_total", Balance.Gri.GRI_INFRA_KEY_TOTAL, 4.0);

            // ---------------- Events (6) ----------------
            List<string> evs = new List<string>();
            for (int i = 0; i < Balance.Events.All.Length; i++)
            {
                EventDef e = Balance.Events.All[i];
                evs.Add(e.K + "|" + e.Key + "|" + e.Title + "|" + e.Choice0 + "|" + e.Choice1 + "|" + Fa(e.Require0) + "|" + Fa(e.Delta0) + "|" + Fa(e.Delta1) + "|" + F(e.PopDelta0) + "|" + F(e.StabDelta0) + "|" + F(e.ThreatDelta0) + "|" + F(e.StabDelta1) + "|" + F(e.ThreatDelta1) + "|" + e.ShortLog0 + "|" + e.BonusTech + "|" + e.BonusResIdx + "|" + F(e.BonusAmt));
            }
            string[] expEvents = new string[]
            {
                "0|volunteers|Volunteer Intake|Accept|Decline|0,0,0,0,0,0,0,0|0,0,0,0,0,0,0,10|0,0,0,0,0,0,0,0|-60|0|0|0|0|||-1|0",
                "1|rainfall|Rainfall Catch|Collect|Ignore|0,0,0,0,0,0,0,0|0,14,0,0,0,0,0,0|0,0,0,0,0,0,0,0|0|0|0|0|0||water_purification|1|4",
                "2|traders|Wandering Traders|Trade|Decline|0,0,0,14,0,0,0,0|0,0,0,-14,4,0,4,0|0,0,0,0,0,0,0,0|0|0|0|0|0|Not enough materials to trade (need 14).||-1|0",
                "3|refugees|Refugees Seek Shelter|Share|Decline|6,8,0,0,0,0,0,0|-6,-8,0,0,0,0,0,0|0,0,0,0,0,0,0,0|150|1.5|0|0|0|Not enough supplies to help.||-1|0",
                "4|sabotage_rumor|Sabotage Rumour|Fund arrests|Ignore|0,0,0,0,4,6,0,0|0,0,0,0,-4,-6,0,0|0,0,0,0,0,0,0,0|0|1|-3|-1|2|Not enough fuel or ammo.||-1|0",
                "5|medical_outreach|Medical Outreach|Supply|Decline|4,0,2,0,0,0,0,0|-4,0,-2,0,0,0,0,0|0,0,0,0,0,0,0,0|80|1.5|0|0|0|Not enough food or medicine.||-1|0"
            };
            CompareList("events", evs.ToArray(), expEvents);
            NC("events.chance", Balance.Events.EVENT_CHANCE, 0.22); NC("events.kinds", Balance.Events.EVENT_KINDS, 6);

            // ---------------- Audio ----------------
            NC("audio.master", Balance.Audio.VOL_MASTER, 0.8); NC("audio.sfx", Balance.Audio.VOL_SFX, 0.8); NC("audio.music", Balance.Audio.VOL_MUSIC, 0.6); NC("audio.ambience", Balance.Audio.VOL_AMBIENCE, 0.5);
            NC("audio.clip_count", Balance.Audio.CLIP_NAMES.Length, 37);

            Info("CONTENT CHECKS: " + contentChecks);
            Info("CONTENT MISMATCHES: " + contentMismatches);
            for (int mi = 0; mi < mismatchSamples.Count; mi++) Info("CONTENT MISMATCH: " + mismatchSamples[mi]);
            Check("A5.content-parity", contentMismatches == 0, contentMismatches + " mismatches; " + string.Join(" ;; ", mismatchSamples.ToArray()));
        }

        // ================================================================== WorldGen layouts (A4 / A11 / R6a-2)
        public static void LayoutChecks(WorldData d, List<string> p)
        {
            ZoneLayout L = d.Layout;
            if (L == null) { p.Add("layout null"); return; }
            if (L.KeySites.Length != 4) { p.Add("keysites!=4"); return; }
            if (L.StandardSites.Length < 12 || L.StandardSites.Length > 14) p.Add("standard count " + L.StandardSites.Length);
            if (d.Terrain == null || d.Terrain.Length != 96 * 96) { p.Add("terrain size"); return; }
            if (L.PopInit < 400 || L.PopInit > 6000) p.Add("pop out of range " + L.PopInit);
            string[] wantKeys = new string[] { "water_node", "power_node", "civic_node", "comms_node" };
            for (int k = 0; k < 4; k++)
            {
                SiteDef s = L.KeySites[k];
                if (s == null) { p.Add("keysite null " + k); continue; }
                if (s.Kind != wantKeys[k]) p.Add("keysite kind " + k + "=" + s.Kind);
                if (!FootprintOk(d, s.Tx, s.Ty)) p.Add("keysite " + s.Kind + " footprint invalid @" + s.Tx + "," + s.Ty);
                if (OverlapsPad(L, s.Tx, s.Ty, 0)) p.Add("keysite in core pad " + s.Kind);
                double dist = Dist(L, s.Tx, s.Ty);
                if (dist < 12.0 - 1e-6) p.Add("keysite too close " + s.Kind + " d=" + dist);
                if (s.Key != true) p.Add("keysite Key flag false " + s.Kind);
            }
            for (int a = 0; a < 4; a++)
                for (int b = a + 1; b < 4; b++)
                    if (FD(L.KeySites[a].Tx, L.KeySites[a].Ty, L.KeySites[b].Tx, L.KeySites[b].Ty) < 10.0 - 1e-6)
                        p.Add("keysites too close " + L.KeySites[a].Kind + "/" + L.KeySites[b].Kind);

            bool g1 = false, g2 = false, g3 = false;
            HashSet<string> stdKinds = new HashSet<string>();
            for (int i = 0; i < L.StandardSites.Length; i++)
            {
                SiteDef s = L.StandardSites[i];
                if (i == 0 && s.Kind != "fuel_depot") p.Add("standard[0] must be fuel_depot got " + s.Kind);
                if (i == 1 && s.Kind != "warehouse") p.Add("standard[1] must be warehouse got " + s.Kind);
                if (i == 2 && s.Kind != "machine") p.Add("standard[2] must be machine got " + s.Kind);
                if (stdKinds.Contains(s.Kind)) p.Add("duplicate standard kind " + s.Kind);
                stdKinds.Add(s.Kind);
                if (s.Kind == "fuel_depot") g1 = true;
                if (s.Kind == "warehouse") g2 = true;
                if (s.Kind == "machine") g3 = true;
                if (Balance.Sites.GetStandard(s.Kind) == null) p.Add("unknown standard kind " + s.Kind);
                if (s.Key) p.Add("standard flagged Key " + s.Kind);
                if (!FootprintOk(d, s.Tx, s.Ty)) p.Add("standard " + s.Kind + " footprint invalid @" + s.Tx + "," + s.Ty);
                if (OverlapsPad(L, s.Tx, s.Ty, 0)) p.Add("standard in core pad " + s.Kind);
                double dist = Dist(L, s.Tx, s.Ty);
                if (dist < 14.0 - 1e-6 || dist > 40.0 + 1e-6) p.Add("standard radius " + s.Kind + " d=" + dist.ToString("0.###", CultureInfo.InvariantCulture));
                for (int j = 0; j < i; j++)
                    if (FD(s.Tx, s.Ty, L.StandardSites[j].Tx, L.StandardSites[j].Ty) < 6.0 - 1e-6) p.Add("standard too close " + s.Kind + "/" + L.StandardSites[j].Kind);
                for (int k = 0; k < 4; k++)
                    if (FD(s.Tx, s.Ty, L.KeySites[k].Tx, L.KeySites[k].Ty) < 4.0 - 1e-6) p.Add("standard too close to keysite " + s.Kind + "/" + L.KeySites[k].Kind);
            }
            if (!(g1 && g2 && g3)) p.Add("guaranteed sites missing");

            // Gates: walkable and equal to the nearest non-water tile to its anchor (tie lowest index); never inside core pad.
            int[] ax = new int[] { 48, 92, 48, 3 };
            int[] ay = new int[] { 3, 48, 92, 48 };
            for (int g = 0; g < 4; g++)
            {
                int gx = L.GateX[g], gy = L.GateY[g];
                if (d.TerrainAt(gx, gy) == (int)TerrainKind.Water || d.TerrainAt(gx, gy) < 0) p.Add("gate " + g + " not walkable");
                int ex, ey;
                ExpectedGate(d, ax[g], ay[g], out ex, out ey);
                if (ex != gx || ey != gy) p.Add("gate " + g + " not nearest non-water (" + gx + "," + gy + " vs " + ex + "," + ey + ")");
                if (OverlapsPad(L, gx, gy, 0)) p.Add("gate " + g + " inside core pad");
            }

            bool anyWater = false;
            for (int i = 0; i < d.Terrain.Length; i++) if (d.Terrain[i] == (byte)TerrainKind.Water) { anyWater = true; break; }
            if (!anyWater) p.Add("no water feature");

            int edges = 0;
            for (int x = 0; x < 96; x++) { if (d.TerrainAt(x, 0) == (int)TerrainKind.Road) { edges++; break; } }
            for (int x = 0; x < 96; x++) { if (d.TerrainAt(x, 95) == (int)TerrainKind.Road) { edges++; break; } }
            for (int y = 0; y < 96; y++) { if (d.TerrainAt(0, y) == (int)TerrainKind.Road) { edges++; break; } }
            for (int y = 0; y < 96; y++) { if (d.TerrainAt(95, y) == (int)TerrainKind.Road) { edges++; break; } }
            if (edges < 3) p.Add("roads reach only " + edges + " edges");

            bool roadInCore = false;
            for (int y = L.CoreY - 5; y <= L.CoreY + 5 && !roadInCore; y++)
                for (int x = L.CoreX - 6; x <= L.CoreX + 6 && !roadInCore; x++)
                    if (d.TerrainAt(x, y) == (int)TerrainKind.Road) roadInCore = true;
            if (!roadInCore) p.Add("no road crosses the core pad");

            // Core pad must offer the preferred Camp 2x2 (CoreX-1, CoreY-1) as non-water (GDD 5.1).
            if (!FootprintOk(d, L.CoreX - 1, L.CoreY - 1)) p.Add("preferred camp 2x2 blocked");

            // Cover classes: at least some Urban and some Green/Land outside water/road.
            int nUrban = 0, nGreen = 0, nLand = 0;
            for (int i = 0; i < d.Terrain.Length; i++)
            {
                byte t = d.Terrain[i];
                if (t == (byte)TerrainKind.Urban) nUrban++;
                else if (t == (byte)TerrainKind.Green) nGreen++;
                else if (t == (byte)TerrainKind.Land) nLand++;
            }
            if (nUrban < 40) p.Add("too little urban cover " + nUrban);
            if (nGreen + nLand < 1000) p.Add("too little open cover");
            if (d.Tint == null || d.Tint.Length != 96 * 96) p.Add("tint mask missing");
        }

        static bool FootprintOk(WorldData d, int tx, int ty)
        {
            if (tx < 0 || ty < 0 || tx + 1 >= 96 || ty + 1 >= 96) return false;
            return d.TerrainAt(tx, ty) != (int)TerrainKind.Water && d.TerrainAt(tx + 1, ty) != (int)TerrainKind.Water
                && d.TerrainAt(tx, ty + 1) != (int)TerrainKind.Water && d.TerrainAt(tx + 1, ty + 1) != (int)TerrainKind.Water;
        }
        static bool OverlapsPad(ZoneLayout L, int tx, int ty, int margin)
        {
            int px0 = L.CoreX - 6 - margin, px1 = L.CoreX + 6 + margin;
            int py0 = L.CoreY - 5 - margin, py1 = L.CoreY + 5 + margin;
            return !(tx > px1 || tx + 1 < px0 || ty > py1 || ty + 1 < py0);
        }
        static double Dist(ZoneLayout L, int tx, int ty)
        {
            double dx = tx + 1.0 - L.CentreX, dy = ty + 1.0 - L.CentreY;
            return Math.Sqrt(dx * dx + dy * dy);
        }
        static double FD(int ax, int ay, int bx, int by)
        {
            double dx = ax - bx, dy = ay - by;
            return Math.Sqrt(dx * dx + dy * dy);
        }
        static void ExpectedGate(WorldData d, int ax, int ay, out int gx, out int gy)
        {
            int bestRing = int.MaxValue, bestIdx = int.MaxValue; gx = ax; gy = ay;
            for (int y = 0; y < 96; y++)
            {
                for (int x = 0; x < 96; x++)
                {
                    if (d.Terrain[y * 96 + x] == (byte)TerrainKind.Water) continue;
                    int ring = Math.Max(Math.Abs(x - ax), Math.Abs(y - ay));
                    int idx = y * 96 + x;
                    if (ring < bestRing || (ring == bestRing && idx < bestIdx)) { bestRing = ring; bestIdx = idx; gx = x; gy = y; }
                }
            }
        }

        /// <summary>
        /// Replays the DOCUMENTED zone.world draw sequence (header of WorldGen.cs / TECH_SPEC 4.8) on a fresh
        /// RNG and returns its final state. Must equal WorldData.RngStateAfterLayout - the tag/stream audit.
        /// </summary>
        static uint ReplayLayoutStream(int campaignSeed, int c, int k, int r, int z)
        {
            bool isHome = WorldGen.IsHome(c, k, r, z);
            int zoneSeed = Seeds.ZoneSeed(campaignSeed, c, k, r, z);
            Rng w = new Rng(Seeds.ZoneStream(zoneSeed, Salts.ZoneWorld));
            if (!isHome)
            {
                w.Next();                        // world.meta.biome
                if (z != 0) w.Next();            // world.meta.kind (skipped z==0)
                w.Next();                        // world.meta.pop (NextInt)
                w.Next(); w.Next();              // world.centre.jx, world.centre.jy (NextInt)
            }
            w.Next();                            // world.hydro.vertical
            w.Next();                            // world.hydro.width (NextInt)
            w.Next(); w.Next(); w.Next(); w.Next();   // offset, amp, freq, phase
            bool hasLake1 = w.Next() < 0.5;      // world.hydro.haslake
            if (hasLake1) { w.Next(); w.Next(); w.Next(); }   // lakex, lakey, laker
            bool hasLake2 = w.Next() < 0.35;     // world.hydro.haslake2
            if (hasLake2) { w.Next(); w.Next(); w.Next(); }   // lake2x, lake2y, lake2r
            w.Next(); w.Next();                  // world.road.vx, world.road.hy (NextInt)
            w.Next(); w.Next();                  // world.road.ex, world.road.eyside
            w.Next();                            // world.road.ey (NextInt)
            int sideCount = 4 + (int)Math.Floor(w.Next() * 4.0);   // world.road.sidecount = NextInt(4,7)
            for (int i = 0; i < sideCount; i++) { w.Next(); w.Next(); w.Next(); w.Next(); }   // axis, pos, len, start
            // key sites: water_node scan (0 draws); power, civic, comms 2 draws each
            for (int i = 0; i < 6; i++) w.Next();
            int pickCount = 9 + (int)Math.Floor(w.Next() * 3.0);   // world.sites.count = NextInt(9,11)
            for (int i = 0; i < pickCount; i++) w.Next();          // world.sites.pick.<i>
            int nSites = 3 + pickCount;
            for (int i = 0; i < nSites; i++) { w.Next(); w.Next(); }   // world.sites.pos.<i>.a, world.sites.pos.<i>.r
            return w.StateU;
        }

        static void TestWorldLayouts()
        {
            WorldData d = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, 0, 0, 0, 0);
            Check("home.meta-fixed", d.IsHome && d.Layout.Biome == "cold_temperate" && d.Layout.Kind == "metro" && d.Layout.PopInit == 2400);
            Check("home.centre-48-48", d.Layout.CentreX == 48.0 && d.Layout.CentreY == 48.0 && d.Layout.CoreX == 48 && d.Layout.CoreY == 48);
            Check("home.zonename", CampaignNames.ZoneNameById(0) == "Senne Quarter");
            List<string> p = new List<string>();
            LayoutChecks(d, p);
            Check("home.layout-invariants", p.Count == 0, p.Count > 0 ? string.Join("; ", p.ToArray()) : "");
            string h1 = WorldGen.LayoutHash(d);
            string h2 = WorldGen.LayoutHash(WorldGen.BuildBase(Seeds.DefaultCampaignSeed, 0, 0, 0, 0));
            Check("home.layout-deterministic", h1 == h2 && h1.Length == 16, h1 + " vs " + h2);
            Check("home.layout-hash-golden", h1 == HomeGoldenLayoutHash, "got " + h1 + " want " + HomeGoldenLayoutHash);
            Check("home.revisit-equal", WorldGen.LayoutHash(WorldGen.BuildBase(Seeds.DefaultCampaignSeed, 0, 0, 0, 0)) == h1);
            Info("home.LayoutHash=" + h1 + " zoneSeed=" + d.ZoneSeed + " sites=" + d.Layout.StandardSites.Length + " roads=" + d.Roads.Count + " waters=" + d.Waters.Count);

            // draw-stream replay audit (Core strict): documented draw list must land on RngStateAfterLayout
            int replayBad = 0; string replayDetail = "";
            int[] sampleZones = new int[] { 0, 1, 4, 7, 13, 22, 45, 46, 67, 88, 90, 100, 134 };
            for (int s = 0; s < sampleZones.Length; s++)
            {
                int id = sampleZones[s];
                WorldData dz = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, Ids.ZoneC(id), Ids.ZoneK(id), Ids.ZoneR(id), Ids.ZoneZ(id));
                uint expect = ReplayLayoutStream(Seeds.DefaultCampaignSeed, Ids.ZoneC(id), Ids.ZoneK(id), Ids.ZoneR(id), Ids.ZoneZ(id));
                if (expect != dz.RngStateAfterLayout)
                {
                    replayBad++;
                    if (replayDetail.Length == 0) replayDetail = "zone " + id + " got " + dz.RngStateAfterLayout + " replay " + expect;
                }
            }
            Check("world.draw-stream-replay", replayBad == 0, replayDetail);

            // all 135 zones invariants (default seed)
            int bad = 0; string firstBad = "";
            HashSet<string> hashes = new HashSet<string>();
            for (int id = 0; id < 135; id++)
            {
                int c = Ids.ZoneC(id), k = Ids.ZoneK(id), r = Ids.ZoneR(id), z = Ids.ZoneZ(id);
                WorldData dz = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, c, k, r, z);
                List<string> pz = new List<string>();
                LayoutChecks(dz, pz);
                if (pz.Count > 0) { bad++; if (firstBad.Length == 0) firstBad = "zone " + id + ": " + string.Join("; ", pz.ToArray()); }
                hashes.Add(WorldGen.LayoutHash(dz));
            }
            Check("zones.layout-invariants-135", bad == 0, bad > 0 ? firstBad : "");
            Check("zones.layout-hashes-distinct", hashes.Count >= 133, "distinct=" + hashes.Count + "/135");

            ZoneMeta m = WorldGen.RollMeta(Seeds.DefaultCampaignSeed, 0, 0, 0, 5);
            Check("zones.meta-home-null", WorldGen.RollMeta(Seeds.DefaultCampaignSeed, 0, 0, 0, 0) == null);
            Check("zones.meta-outer-present", m != null && m.PopInit >= 400 && m.PopInit <= 6000 && m.Biome.Length > 0 && m.Kind.Length > 0);
            ZoneMeta mz0 = WorldGen.RollMeta(Seeds.DefaultCampaignSeed, 0, 1, 0, 0);
            Check("zones.meta-z0-town", mz0 != null && mz0.Kind == "town" && (mz0.Biome == "cold_temperate" || mz0.Biome == "temperate"));
            ZoneMeta mz00 = WorldGen.RollMeta(Seeds.DefaultCampaignSeed, 0, 0, 0, 0);
            Check("zones.meta-home-fixed", mz00 == null && WorldGen.HomeMeta().Biome == "cold_temperate" && WorldGen.HomeMeta().Kind == "metro" && WorldGen.HomeMeta().PopInit == 2400);
            // meta prefix consistency: RollMeta == BuildBase layout meta; z-order independence
            bool metaSame = true;
            for (int id = 0; id < 135; id += 9)
            {
                int c = Ids.ZoneC(id), k = Ids.ZoneK(id), r = Ids.ZoneR(id), z = Ids.ZoneZ(id);
                ZoneMeta rm = WorldGen.RollMeta(Seeds.DefaultCampaignSeed, c, k, r, z);
                WorldData dz = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, c, k, r, z);
                if (rm == null) { if (!dz.IsHome) metaSame = false; }
                else if (rm.Biome != dz.Layout.Biome || rm.Kind != dz.Layout.Kind || rm.PopInit != dz.Layout.PopInit) metaSame = false;
            }
            Check("zones.meta-matches-layout", metaSame);
            // biome / kind distribution sanity over the campaign
            int metro = 0, town = 0, rural = 0, industrial = 0, cold = 0, temp = 0, arid = 0, trop = 0;
            for (int id = 0; id < 135; id++)
            {
                WorldData dz = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, Ids.ZoneC(id), Ids.ZoneK(id), Ids.ZoneR(id), Ids.ZoneZ(id));
                switch (dz.Layout.Kind) { case "metro": metro++; break; case "town": town++; break; case "rural": rural++; break; default: industrial++; break; }
                switch (dz.Layout.Biome) { case "cold_temperate": cold++; break; case "temperate": temp++; break; case "arid": arid++; break; default: trop++; break; }
                // biome must be valid for continent
                int cc = Ids.ZoneC(id);
                if (cc == 0 && dz.Layout.Biome != "cold_temperate" && dz.Layout.Biome != "temperate") { bad++; firstBad = "biome " + dz.Layout.Biome + " in continent 0"; }
                if (cc == 1 && dz.Layout.Biome != "arid" && dz.Layout.Biome != "temperate") { bad++; firstBad = "biome " + dz.Layout.Biome + " in continent 1"; }
                if (cc == 2 && dz.Layout.Biome != "tropical" && dz.Layout.Biome != "temperate") { bad++; firstBad = "biome " + dz.Layout.Biome + " in continent 2"; }
            }
            Check("zones.biomes-valid-per-continent", bad == 0, firstBad);
            Check("zones.kinds-all-present", metro > 0 && town > 0 && rural > 0 && industrial > 0, "metro=" + metro + " town=" + town + " rural=" + rural + " industrial=" + industrial);
            Check("zones.biomes-all-present", cold > 0 && temp > 0 && arid > 0 && trop > 0, "cold=" + cold + " temp=" + temp + " arid=" + arid + " trop=" + trop);
            Info("zones kinds metro=" + metro + " town=" + town + " rural=" + rural + " industrial=" + industrial + " | biomes cold=" + cold + " temp=" + temp + " arid=" + arid + " tropical=" + trop);

            // seed sensitivity >= 95 % (A4)
            int[] otherSeeds = new int[] { 1, 424242 };
            for (int s = 0; s < otherSeeds.Length; s++)
            {
                int os = otherSeeds[s];
                int diff = 0, total = 0, badS = 0; string firstBadS = "";
                for (int id = 0; id < 135; id++)
                {
                    int c = Ids.ZoneC(id), k = Ids.ZoneK(id), r = Ids.ZoneR(id), z = Ids.ZoneZ(id);
                    WorldData a = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, c, k, r, z);
                    WorldData b = WorldGen.BuildBase(os, c, k, r, z);
                    if (WorldGen.LayoutHash(a) != WorldGen.LayoutHash(b)) diff++;
                    total++;
                    List<string> pz = new List<string>();
                    LayoutChecks(b, pz);
                    if (pz.Count > 0) { badS++; if (firstBadS.Length == 0) firstBadS = "seed " + os + " zone " + id + ": " + string.Join("; ", pz.ToArray()); }
                }
                double ratio = (double)diff / Math.Max(1, total);
                Check("seeds.differs-95pct-" + os, ratio >= 0.95, "diff=" + diff + "/" + total);
                Check("seeds.layout-invariants-" + os, badS == 0, firstBadS);
            }
        }

        // ================================================================== Decoration richness & determinism (R6a-2)
        static void TestDecoration()
        {
            WorldData a = WorldGen.Generate(Seeds.DefaultCampaignSeed, 0, 0, 0, 0);
            WorldData b = WorldGen.BuildBase(Seeds.DefaultCampaignSeed, 0, 0, 0, 0);
            Check("decorate.keeps-layout-hash", WorldGen.LayoutHash(a) == WorldGen.LayoutHash(b) && WorldGen.LayoutHash(a) == HomeGoldenLayoutHash);
            Check("decorate.home-trees", a.Trees.Count >= 250 && a.Trees.Count <= 600, "trees=" + a.Trees.Count);
            Check("decorate.home-props", a.Props.Count >= 120 && a.Props.Count <= 220, "props=" + a.Props.Count);
            Check("decorate.home-massing", a.Massing.Count >= 60 && a.Massing.Count <= 400, "massing=" + a.Massing.Count);
            Check("decorate.home-fields", a.Fields.Count >= 2 && a.Fields.Count <= 10, "fields=" + a.Fields.Count);
            Check("decorate.home-roads-rich", a.Roads.Count >= 8 && a.Waters.Count >= 1, "roads=" + a.Roads.Count + " waters=" + a.Waters.Count);

            // elevation: present, within 0..1, varied, flat-ish on urban/road, low in water
            bool elevOk = a.Elevation != null && a.Elevation.Length == 96 * 96;
            float minE = 1f, maxE = 0f; double sumE = 0, sumE2 = 0; double sumW = 0, sumU = 0; int nW = 0, nU = 0;
            if (elevOk)
            {
                for (int i = 0; i < a.Elevation.Length; i++)
                {
                    float e = a.Elevation[i];
                    if (e < minE) minE = e; if (e > maxE) maxE = e;
                    sumE += e; sumE2 += e * e;
                    if (a.Terrain[i] == (byte)TerrainKind.Water) { sumW += e; nW++; }
                    else if (a.Terrain[i] == (byte)TerrainKind.Urban || a.Terrain[i] == (byte)TerrainKind.Road) { sumU += e; nU++; }
                }
            }
            double meanE = sumE / (96 * 96);
            double sdE = Math.Sqrt(Math.Max(0.0, sumE2 / (96 * 96) - meanE * meanE));
            Check("decorate.elevation-range", elevOk && minE >= 0f && maxE <= 1f && minE < 0.15f && maxE > 0.55f, "min=" + minE.ToString("0.###", CultureInfo.InvariantCulture) + " max=" + maxE.ToString("0.###", CultureInfo.InvariantCulture));
            Check("decorate.elevation-varied", sdE > 0.08, "sd=" + sdE.ToString("0.###", CultureInfo.InvariantCulture));
            Check("decorate.elevation-water-low", nW > 0 && (sumW / nW) < 0.12, "water mean=" + (nW > 0 ? (sumW / nW).ToString("0.###", CultureInfo.InvariantCulture) : "n/a"));
            Check("decorate.elevation-urban-flatter", nU > 0 && (sumU / nU) > 0.25 && (sumU / nU) < 0.55, "urban mean=" + (nU > 0 ? (sumU / nU).ToString("0.###", CultureInfo.InvariantCulture) : "n/a"));

            // trees: kinds valid, on land/green, not in sites/core
            int badTrees = 0, badProps = 0;
            for (int i = 0; i < a.Trees.Count; i++)
            {
                TreeInst t = a.Trees[i];
                if (t.Kind < 0 || t.Kind > 9) badTrees++;
                if (t.Scale < 0.5 || t.Scale > 1.5) badTrees++;
                int ix = (int)t.X, iy = (int)t.Y;
                if (ix < 0 || iy < 0 || ix >= 96 || iy >= 96) { badTrees++; continue; }
                int kind = a.TerrainAt(ix, iy);
                if (kind != (int)TerrainKind.Green && kind != (int)TerrainKind.Land) badTrees++;
                if (OverlapsPad(a.Layout, ix, iy, 0)) badTrees++;
            }
            for (int i = 0; i < a.Props.Count; i++)
            {
                PropInst pr = a.Props[i];
                if (pr.Kind < 0 || pr.Kind > 31) badProps++;
                int ix = (int)pr.X, iy = (int)pr.Y;
                if (ix < 0 || iy < 0 || ix >= 96 || iy >= 96) { badProps++; continue; }
                if (a.TerrainAt(ix, iy) == (int)TerrainKind.Water) badProps++;
                if (OverlapsPad(a.Layout, ix, iy, 0)) badProps++;
            }
            Check("decorate.home-trees-valid", badTrees == 0, "bad=" + badTrees);
            Check("decorate.home-props-valid", badProps == 0, "bad=" + badProps);

            // massing: inside map, urban tiles, outside core pad & >= 2 tiles from sites
            int badMass = 0;
            for (int i = 0; i < a.Massing.Count; i++)
            {
                MassingInst ms = a.Massing[i];
                int tx = (int)Math.Floor(ms.X - 0.5), ty = (int)Math.Floor(ms.Y - 0.5);
                if (tx < 1 || ty < 1 || tx > 93 || ty > 93) { badMass++; continue; }
                if (ms.Kind < 0 || ms.Kind > 9) badMass++;
                if (ms.H < 0.5 || ms.H > 4.0) badMass++;
                for (int yy = ty; yy <= ty + 1; yy++)
                    for (int xx = tx; xx <= tx + 1; xx++)
                    {
                        if (a.TerrainAt(xx, yy) != (int)TerrainKind.Urban) badMass++;
                        if (OverlapsPad(a.Layout, xx, yy, 0)) badMass++;
                    }
            }
            Check("decorate.home-massing-valid", badMass == 0, "bad=" + badMass);

            // Decorate is idempotent
            int trees1 = a.Trees.Count, props1 = a.Props.Count, mass1 = a.Massing.Count, fields1 = a.Fields.Count;
            WorldGen.Decorate(a);
            Check("decorate.idempotent", a.Trees.Count == trees1 && a.Props.Count == props1 && a.Massing.Count == mass1 && a.Fields.Count == fields1);

            // Decorate determinism: regenerate and compare counts
            WorldData a2 = WorldGen.Generate(Seeds.DefaultCampaignSeed, 0, 0, 0, 0);
            bool same = a2.Trees.Count == trees1 && a2.Props.Count == props1 && a2.Massing.Count == mass1 && a2.Fields.Count == fields1;
            for (int i = 0; i < 96 * 96 && same; i++) if (a2.Elevation[i] != a.Elevation[i]) same = false;
            Check("decorate.deterministic", same);

            // caps & non-empty across a sample of zones (different kinds/biomes)
            int[] sampleIds = new int[] { 13, 27, 40, 63, 75, 99, 113, 134 };
            bool capsOk = true, nonEmptyOk = true; string capsDetail = "";
            for (int s = 0; s < sampleIds.Length; s++)
            {
                int id = sampleIds[s];
                WorldData dz = WorldGen.Generate(Seeds.DefaultCampaignSeed, Ids.ZoneC(id), Ids.ZoneK(id), Ids.ZoneR(id), Ids.ZoneZ(id));
                if (dz.Trees.Count > 600 || dz.Props.Count > 220 || dz.Elevation == null || dz.Elevation.Length != 96 * 96) { capsOk = false; capsDetail += "zone " + id + " trees=" + dz.Trees.Count + " props=" + dz.Props.Count + "; "; }
                if (dz.Trees.Count < 80 || dz.Props.Count < 30 || dz.Roads.Count < 5) { nonEmptyOk = false; capsDetail += "sparse zone " + id + " trees=" + dz.Trees.Count + " props=" + dz.Props.Count + "; "; }
            }
            Check("decorate.sample-caps", capsOk, capsDetail);
            Check("decorate.sample-richt", nonEmptyOk, capsDetail);
            Info("home decor trees=" + a.Trees.Count + " props=" + a.Props.Count + " massing=" + a.Massing.Count + " fields=" + a.Fields.Count + " roads=" + a.Roads.Count + " waters=" + a.Waters.Count);
        }

        // ================================================================== WorldPainter (R6a-2)
        static void TestPainter()
        {
            WorldData d = WorldGen.Generate(Seeds.DefaultCampaignSeed, 0, 0, 0, 0);
            byte[] px = WorldPainter.Paint(d, 12, false, false);
            Check("painter.size-1152", px.Length == 1152 * 1152 * 4, "len=" + px.Length);
            byte[] px2 = WorldPainter.Paint(d, 12, false, false);
            bool same = px.Length == px2.Length;
            if (same) for (int i = 0; i < px.Length; i++) if (px[i] != px2[i]) { same = false; break; }
            Check("painter.deterministic", same);

            byte[] night = WorldPainter.Paint(d, 12, true, false);
            bool differs = false;
            for (int i = 0; i < px.Length; i += 997) if (px[i] != night[i]) { differs = true; break; }
            Check("painter.night-differs", differs);
            byte[] small = WorldPainter.Paint(d, 4, false, false);
            Check("painter.scale-4", small.Length == 384 * 384 * 4);
            byte[] preview = WorldPainter.Paint(d, 12, false, true);
            Check("painter.preview-size", preview.Length == px.Length);
            bool previewDiffers = false;
            for (int i = 0; i < px.Length; i += 389) if (px[i] != preview[i]) { previewDiffers = true; break; }
            Check("painter.preview-differs", previewDiffers);

            int[] pal = WorldPainter.PaletteFor("cold_temperate");
            Check("painter.palette", pal.Length == 5 && pal[4] == 0x3F6478 && pal[0] == 0x5A5446 && pal[1] == 0x6B7A55 && pal[2] == 0x7D7A70 && pal[3] == 0xA88E6E);
            int[] pT = WorldPainter.PaletteFor("temperate"), pA = WorldPainter.PaletteFor("arid"), pTr = WorldPainter.PaletteFor("tropical");
            Check("painter.palette.temperate", pT[0] == 0x6A5F48 && pT[1] == 0x73824F && pT[2] == 0x86827A && pT[3] == 0xB59B78 && pT[4] == 0x3F7386);
            Check("painter.palette.arid", pA[0] == 0xA5865A && pA[1] == 0x8A8B55 && pA[2] == 0xA7997F && pA[3] == 0xC4A57A && pA[4] == 0x4E8A93);
            Check("painter.palette.tropical", pTr[0] == 0x6E5A3E && pTr[1] == 0x4E8348 && pTr[2] == 0x8B8774 && pTr[3] == 0xB89A72 && pTr[4] == 0x2F7F8A);

            // alpha all 255 on a sample; colour richness
            bool alphaOk = true; HashSet<int> colours = new HashSet<int>();
            for (int i = 0; i < px.Length; i += 4 * 11)
            {
                if (px[i + 3] != 255) alphaOk = false;
                colours.Add((px[i] << 16) | (px[i + 1] << 8) | px[i + 2]);
            }
            Check("painter.alpha-opaque", alphaOk);
            Check("painter.colour-richness", colours.Count >= 500, "sampled distinct=" + colours.Count);

            // per-class mean colours (tile resolution) must differ clearly between terrain classes and follow palette hues
            int[] rs = new int[5], gs = new int[5], bs = new int[5], cnt = new int[5];
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++)
                {
                    int kind = d.TerrainAt(x, y);
                    if (kind < 0 || kind > 4) continue;
                    int pxi = (x * 12 + 6), pyi = (y * 12 + 6);
                    int o = (pyi * 1152 + pxi) * 4;
                    rs[kind] += px[o]; gs[kind] += px[o + 1]; bs[kind] += px[o + 2]; cnt[kind]++;
                }
            double[] mr = new double[5], mg = new double[5], mb = new double[5];
            bool allClasses = true;
            for (int k = 0; k < 5; k++)
            {
                if (cnt[k] == 0) { allClasses = false; continue; }
                mr[k] = (double)rs[k] / cnt[k]; mg[k] = (double)gs[k] / cnt[k]; mb[k] = (double)bs[k] / cnt[k];
            }
            Check("painter.all-terrain-classes-present", allClasses);
            bool distinct = true; string distDetail = "";
            if (allClasses)
            {
                for (int i = 0; i < 5; i++)
                    for (int j = i + 1; j < 5; j++)
                    {
                        double dd = Math.Sqrt((mr[i] - mr[j]) * (mr[i] - mr[j]) + (mg[i] - mg[j]) * (mg[i] - mg[j]) + (mb[i] - mb[j]) * (mb[i] - mb[j]));
                        if (dd < 12.0) { distinct = false; distDetail += "class " + i + "/" + j + " d=" + dd.ToString("0.0", CultureInfo.InvariantCulture) + "; "; }
                    }
                if (!(mb[4] > mr[4])) { distinct = false; distDetail += "water not blue-dominant; "; }
                if (!(mg[1] > mr[1] || mg[1] >= mr[1] - 4)) { distinct = false; distDetail += "green not green-dominant; "; }
            }
            Check("painter.class-colours-distinct", distinct, distDetail);
            Info("painter means land=(" + mr[0].ToString("0") + "," + mg[0].ToString("0") + "," + mb[0].ToString("0") + ") green=(" + mr[1].ToString("0") + "," + mg[1].ToString("0") + "," + mb[1].ToString("0") + ") road=(" + mr[2].ToString("0") + "," + mg[2].ToString("0") + "," + mb[2].ToString("0") + ") urban=(" + mr[3].ToString("0") + "," + mg[3].ToString("0") + "," + mb[3].ToString("0") + ") water=(" + mr[4].ToString("0") + "," + mg[4].ToString("0") + "," + mb[4].ToString("0") + ")");

            // night is on average darker
            double daySum = 0, nightSum = 0; int nS = 0;
            for (int i = 0; i < px.Length; i += 4 * 101) { daySum += px[i] + px[i + 1] + px[i + 2]; nightSum += night[i] + night[i + 1] + night[i + 2]; nS++; }
            Check("painter.night-darker", nightSum < daySum * 0.92, "day=" + (int)(daySum / nS) + " night=" + (int)(nightSum / nS));

            // state tints (GDD 13.3): Locked/Unentered desaturate, Expedition cyan hatch, Secured greener, Contested dustier
            byte[] locked = WorldPainter.Paint(d, 12, false, false, "Locked");
            byte[] secured = WorldPainter.Paint(d, 12, false, false, "Secured");
            byte[] contested = WorldPainter.Paint(d, 12, false, false, "Contested");
            byte[] expo = WorldPainter.Paint(d, 12, false, false, "Expedition");
            Check("painter.tint-differs", !SameBytes(locked, px) && !SameBytes(secured, px) && !SameBytes(contested, px) && !SameBytes(expo, px));
            Check("painter.tint-deterministic", SameBytes(locked, WorldPainter.Paint(d, 12, false, false, "Locked")));
            Check("painter.tint-active-neutral", SameBytes(px, WorldPainter.Paint(d, 12, false, false, "Active")) && SameBytes(px, WorldPainter.Paint(d, 12, false, false, "")));
            double satLocked = 0, satDay = 0, blueExpo = 0; int nT = 0;
            for (int i = 0; i < px.Length; i += 4 * 97)
            {
                satDay += Math.Abs(px[i] - px[i + 1]) + Math.Abs(px[i + 1] - px[i + 2]);
                satLocked += Math.Abs(locked[i] - locked[i + 1]) + Math.Abs(locked[i + 1] - locked[i + 2]);
                blueExpo += (expo[i + 2] - expo[i]) - (px[i + 2] - px[i]);
                nT++;
            }
            Check("painter.tint-locked-desaturates", satLocked < satDay * 0.75, "day=" + (int)(satDay / nT) + " locked=" + (int)(satLocked / nT));
            Check("painter.tint-expo-cyan", blueExpo > 0, "delta=" + (blueExpo / nT).ToString("0.0", CultureInfo.InvariantCulture));
            double greenDelta = 0, dustSatDelta = 0, dustLumDelta = 0;
            for (int i = 0; i < px.Length; i += 4 * 97)
            {
                greenDelta += (secured[i + 1] - secured[i]) - (px[i + 1] - px[i]);
                int dSatDay = Math.Abs(px[i] - px[i + 1]) + Math.Abs(px[i + 1] - px[i + 2]);
                int dSatDust = Math.Abs(contested[i] - contested[i + 1]) + Math.Abs(contested[i + 1] - contested[i + 2]);
                dustSatDelta += dSatDust - dSatDay;
                dustLumDelta += (contested[i] + contested[i + 1] + contested[i + 2]) - (px[i] + px[i + 1] + px[i + 2]);
            }
            Check("painter.tint-secured-greener", greenDelta > 0, "delta=" + (greenDelta / nT).ToString("0.0", CultureInfo.InvariantCulture));
            Check("painter.tint-contested-dusty", dustSatDelta < 0 && dustLumDelta < 0, "satDelta=" + (dustSatDelta / nT).ToString("0.0", CultureInfo.InvariantCulture) + " lumDelta=" + (dustLumDelta / nT).ToString("0.0", CultureInfo.InvariantCulture));

            // biome painter produces different textures for the same layout
            WorldData aridZone = WorldGen.Generate(Seeds.DefaultCampaignSeed, 1, 0, 0, 0);
            byte[] aridPx = WorldPainter.Paint(aridZone, 12, false, false);
            Check("painter.biome-varies", aridPx.Length == 1152 * 1152 * 4 && !SameBytes(aridPx, px));
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ================================================================== R6a-3 save schema v1 validation vectors
        static void TestSaveSchemaVectors()
        {
            Check("save.version", SaveSchema.Version == 1);
            Check("save.slot-files", SaveSchema.SlotFile("auto") == "rt_auto.json" && SaveSchema.SlotFile("manual") == "rt_manual.json" && SaveSchema.SlotAutoFile == "rt_auto.json" && SaveSchema.SlotManualFile == "rt_manual.json");
            Check("save.temp-file", SaveSchema.TempFile("rt_auto.json") == "rt_auto.json.tmp" && SaveSchema.TempSuffix == ".tmp");
            Check("save.errors", SaveSchema.NoFileError == "No save file found." && SaveSchema.UnreadableError == "Save file unreadable." && SaveSchema.NoFileError == Balance.Refusals.NoSaveFileFound && SaveSchema.UnreadableError == Balance.Refusals.SaveFileUnreadable);
            Check("save.balance-refusals-match", Balance.Refusals.NoSaveFileFound == "No save file found." && Balance.Refusals.SaveFileUnreadable == "Save file unreadable." && Balance.Refusals.AuditClean == "Audit clean.");

            // required-key list sizes (frozen save tree, TECH_SPEC 4.7)
            Check("save.keys.top", SaveSchema.TopLevelKeys.Length == 10 && string.Join(",", SaveSchema.TopLevelKeys) == "version,meta,techs,zones,regions,countries,continents,globe,modals,log");
            Check("save.keys.counts.a", SaveSchema.MetaKeys.Length == 13 && SaveSchema.SettingsKeys.Length == 7 && SaveSchema.StatsKeys.Length == 33 && SaveSchema.TechsKeys.Length == 5);
            Check("save.keys.counts.zone", SaveSchema.ZoneKeys.Length == 42 && SaveSchema.RaidKeys.Length == 8 && SaveSchema.BuildingKeys.Length == 10 && SaveSchema.UnitKeys.Length == 19 && SaveSchema.RaiderKeys.Length == 19 && SaveSchema.SiteKeys.Length == 7 && SaveSchema.RebuildItemKeys.Length == 2);
            Check("save.keys.counts.region", SaveSchema.RegionKeys.Length == 23 && SaveSchema.ConvoyUnitKeys.Length == 8 && SaveSchema.ConvoyKeys.Length == 20);
            Check("save.keys.counts.country", SaveSchema.CountryKeys.Length == 29 && SaveSchema.CyberAttackKeys.Length == 18 && SaveSchema.FreightKeys.Length == 10 && SaveSchema.ContinentKeys.Length == 6);
            Check("save.keys.counts.globe", SaveSchema.GlobeKeys.Length == 29 && SaveSchema.GlobalAttackKeys.Length == 20 && SaveSchema.LiftKeys.Length == 7 && SaveSchema.TfOpKeys.Length == 4 && SaveSchema.ModalKeys.Length == 4 && SaveSchema.LogKeys.Length == 4);
            Check("save.keys.no-duplicates", NoDuplicates(SaveSchema.TopLevelKeys) && NoDuplicates(SaveSchema.ZoneKeys) && NoDuplicates(SaveSchema.CountryKeys) && NoDuplicates(SaveSchema.GlobeKeys) && NoDuplicates(SaveSchema.RegionKeys));

            // validation vectors: (name, fileExists, version, keys, expected)
            List<string> full = new List<string>(SaveSchema.TopLevelKeys);
            Check("save.vector.valid", SaveSchema.ValidateLoad(true, 1, full) == "");
            Check("save.vector.missing-file", SaveSchema.ValidateLoad(false, 1, full) == "No save file found.");
            Check("save.vector.missing-file-wins", SaveSchema.ValidateLoad(false, 99, null) == "No save file found.");
            Check("save.vector.version-0", SaveSchema.ValidateLoad(true, 0, full) == "Save file unreadable.");
            Check("save.vector.version-2", SaveSchema.ValidateLoad(true, 2, full) == "Save file unreadable.");
            Check("save.vector.null-keys", SaveSchema.ValidateLoad(true, 1, null) == "Save file unreadable.");
            // unknown keys ignored
            List<string> extra = new List<string>(full); extra.Add("future_field"); extra.Add("zzz");
            Check("save.vector.unknown-ignored", SaveSchema.ValidateLoad(true, 1, extra) == "");
            // each missing top-level key -> unreadable
            int missingBad = 0; string missingDetail = "";
            for (int i = 0; i < SaveSchema.TopLevelKeys.Length; i++)
            {
                List<string> sub = new List<string>(full);
                sub.Remove(SaveSchema.TopLevelKeys[i]);
                string res = SaveSchema.ValidateLoad(true, 1, sub);
                if (res != "Save file unreadable.") { missingBad++; missingDetail += SaveSchema.TopLevelKeys[i] + " -> [" + res + "]; "; }
            }
            Check("save.vector.each-missing-top-key", missingBad == 0, missingDetail);
            // nested object vectors
            Check("save.vector.nested-zone-valid", SaveSchema.ValidateRequired(new List<string>(SaveSchema.ZoneKeys), SaveSchema.ZoneKeys) == "");
            string nestedMissing = SaveSchema.ValidateRequired(new List<string>(SaveSchema.UnitKeys), SaveSchema.UnitKeys); // self list = valid
            List<string> badZone = new List<string>(SaveSchema.ZoneKeys); badZone.Remove("stock");
            Check("save.vector.nested-missing-key", nestedMissing == "" && SaveSchema.ValidateRequired(badZone, SaveSchema.ZoneKeys) == "Save file unreadable.");
            List<string> extraZone = new List<string>(SaveSchema.ZoneKeys); extraZone.Add("unknown_extra");
            Check("save.vector.nested-unknown-ignored", SaveSchema.ValidateRequired(extraZone, SaveSchema.ZoneKeys) == "");
            Check("save.vector.first-missing", SaveSchema.FirstMissing(badZone, SaveSchema.ZoneKeys) == "stock" && SaveSchema.FirstMissing(new List<string>(SaveSchema.ZoneKeys), SaveSchema.ZoneKeys) == null);

            // fixed lengths & digest rules (C7)
            Check("save.lengths", SaveSchema.ValidArrayLength(8, SaveSchema.StockLength) && !SaveSchema.ValidArrayLength(7, SaveSchema.StockLength) && SaveSchema.KeyRestoredLength == 4 && SaveSchema.GarrisonLength == 9 && SaveSchema.ReconLength == 8 && SaveSchema.NarrativeFlagsLength == 16 && SaveSchema.ObjectivesFlagsLength == 9 && SaveSchema.RingLength == 3 && SaveSchema.GriHistoryCap == 40 && SaveSchema.ZoneCount == 135 && SaveSchema.RegionCount == 27 && SaveSchema.CountryCount == 9 && SaveSchema.ContinentCount == 3);
            Check("save.digest-exclusions", string.Join(",", SaveSchema.DigestExcludedTop) == "log,modals" && string.Join(",", SaveSchema.DigestExcludedMeta) == "settings,speed,paused,focus_zone,autosave_due" && SaveSchema.IsDigestExcludedTop("log") && SaveSchema.IsDigestExcludedMeta("focus_zone") && !SaveSchema.IsDigestExcludedMeta("tick_count"));
            Check("save.digest-round", SaveSchema.DigestRound(0.12345) == 0.1235 && SaveSchema.DigestRound(-1.23456) == -1.2346 && SaveSchema.DigestRound(3.0) == 3.0 && SaveSchema.DigestRound(-0.00001) == 0.0 && (1.0 / SaveSchema.DigestRound(-0.0)) > 0 && SaveSchema.DoubleFormat == "G17" && SaveSchema.DigestFormat == "0.####");
        }

        static bool NoDuplicates(string[] a)
        {
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < a.Length; i++) if (!seen.Add(a[i])) return false;
            return true;
        }

        // ================================================================== R6a-3 refusal strings (GDD 17.3)
        static void TestRefusalStrings()
        {
            string[] gdd = new string[]
            {
                "Not enough resources.", "Requires tech: <Tech>.", "Requires built <Name>.", "Unique building already exists.",
                "Another hub exists in this region.", "Requires a Secured zone.", "Outside the map.", "Blocked by water.",
                "Blocked by a building.", "Blocked by a site.", "A unit is in the way.", "No access tile.", "No path to the site.",
                "Training in progress.", "No idle engineer team.", "Already recovered.", "Already restored.", "Site is not recovered yet.",
                "Research in progress.", "Not enough intel.", "Recon unavailable (jammed/blackout).", "No free convoy slot.",
                "Destination has no Depot.", "Convoy order queue full (6).", "No free task force slot.", "Target zone is not reachable.",
                "Package short: <key> <have>/<need>.", "No National Command Post.", "Freight needs a hub zone.",
                "Freight order queue full (6).", "Lift paused (blockade/orbital disruption).", "Lift queue full (6).",
                "Not enough RRG charges.", "RRG recharging (<n> s).", "Cannot afford counter.",
                "Combine denied: need 3 contiguous Secured zones (<n>/3).", "Combine denied: build a Regional Hub.",
                "Combine denied: <n>/3 regions Secured (<m>/15 zones).", "Combine denied: <n>/2 countries Secured.",
                "Combine denied: <n>/2 continents combined.", "No save file found.", "Save file unreadable.", "Audit clean."
            };
            HashSet<string> pinned = new HashSet<string>(Balance.Refusals.PINNED_TEMPLATES);
            Check("refusals.pinned-count", Balance.Refusals.PINNED_TEMPLATES.Length == 43 && gdd.Length == 43, "pinned=" + Balance.Refusals.PINNED_TEMPLATES.Length + " gdd=" + gdd.Length);
            List<string> missing = new List<string>();
            for (int i = 0; i < gdd.Length; i++) if (!pinned.Contains(gdd[i])) missing.Add(gdd[i]);
            Check("refusals.gdd-17-3-table-complete", missing.Count == 0, string.Join(" | ", missing.ToArray()));

            // exact constant spot-checks against GDD 17.3 / TECH_SPEC 4.4 / C19
            Check("refusals.exact.a", Balance.Refusals.NotEnoughResources == "Not enough resources." && Balance.Refusals.UniqueBuildingAlreadyExists == "Unique building already exists." && Balance.Refusals.AnotherHubExistsInRegion == "Another hub exists in this region." && Balance.Refusals.RequiresSecuredZone == "Requires a Secured zone.");
            Check("refusals.exact.b", Balance.Refusals.OutsideMap == "Outside the map." && Balance.Refusals.BlockedByWater == "Blocked by water." && Balance.Refusals.BlockedByBuilding == "Blocked by a building." && Balance.Refusals.BlockedBySite == "Blocked by a site." && Balance.Refusals.UnitInTheWay == "A unit is in the way." && Balance.Refusals.NoAccessTile == "No access tile." && Balance.Refusals.NoPathToTheSite == "No path to the site." && Balance.Refusals.BlockedByCorePad == "Blocked by the core pad.");
            Check("refusals.exact.c", Balance.Refusals.TrainingInProgress == "Training in progress." && Balance.Refusals.NoIdleEngineerTeam == "No idle engineer team." && Balance.Refusals.AlreadyRecovered == "Already recovered." && Balance.Refusals.AlreadyRestored == "Already restored." && Balance.Refusals.SiteNotRecoveredYet == "Site is not recovered yet." && Balance.Refusals.ResearchInProgress == "Research in progress." && Balance.Refusals.NotEnoughIntel == "Not enough intel." && Balance.Refusals.ReconUnavailable == "Recon unavailable (jammed/blackout).");
            Check("refusals.exact.d", Balance.Refusals.NoFreeConvoySlot == "No free convoy slot." && Balance.Refusals.DestinationHasNoDepot == "Destination has no Depot." && Balance.Refusals.ConvoyOrderQueueFull == "Convoy order queue full (6)." && Balance.Refusals.NoFreeTaskForceSlot == "No free task force slot." && Balance.Refusals.TargetZoneNotReachable == "Target zone is not reachable." && Balance.Refusals.NoNationalCommandPost == "No National Command Post." && Balance.Refusals.FreightNeedsHubZone == "Freight needs a hub zone." && Balance.Refusals.FreightOrderQueueFull == "Freight order queue full (6).");
            Check("refusals.exact.e", Balance.Refusals.LiftPaused == "Lift paused (blockade/orbital disruption)." && Balance.Refusals.LiftQueueFull == "Lift queue full (6)." && Balance.Refusals.NotEnoughRRGCharges == "Not enough RRG charges." && Balance.Refusals.NoRRGChargeAvailable == "No RRG charge available." && Balance.Refusals.CannotAffordCounter == "Cannot afford counter." && Balance.Refusals.AuditClean == "Audit clean." && Balance.Refusals.ZoneNotDirect == "Zone is not under direct command.");
            Check("refusals.templates", Balance.Refusals.RequiresBuilt("Workshop & Fabricator") == "Requires built Workshop & Fabricator." && Balance.Refusals.RrgRecharging("12") == "RRG recharging (12 s)." && Balance.Refusals.CombineDeniedRegions(2, 12) == "Combine denied: 2/3 regions Secured (12/15 zones)." && Balance.Refusals.CombineDeniedCountries(1) == "Combine denied: 1/2 countries Secured." && Balance.Refusals.CombineDeniedContinents(1) == "Combine denied: 1/2 continents combined." && Balance.Refusals.CombineDeniedHub == "Combine denied: build a Regional Hub.");
            Check("refusals.event-logs", Balance.Refusals.NotEnoughMaterialsToTrade == "Not enough materials to trade (need 14)." && Balance.Refusals.NotEnoughSuppliesToHelp == "Not enough supplies to help." && Balance.Refusals.NotEnoughFuelOrAmmo == "Not enough fuel or ammo." && Balance.Refusals.NotEnoughFoodOrMedicine == "Not enough food or medicine.");
            // every event ShortLog0 constant is exported verbatim
            for (int i = 0; i < Balance.Events.All.Length; i++)
            {
                EventDef e = Balance.Events.All[i];
                if (e.ShortLog0.Length > 0)
                {
                    bool found = e.ShortLog0 == Balance.Refusals.NotEnoughMaterialsToTrade || e.ShortLog0 == Balance.Refusals.NotEnoughSuppliesToHelp || e.ShortLog0 == Balance.Refusals.NotEnoughFuelOrAmmo || e.ShortLog0 == Balance.Refusals.NotEnoughFoodOrMedicine;
                    if (!found) { Check("refusals.event-log." + e.Key, false, e.ShortLog0); return; }
                }
            }
            Check("refusals.event-log-constants", true);
        }

        // ================================================================== R6a-3 draw-tag register audit
        static void TestDrawTagAudit()
        {
            string root = FindRoot();
            if (root == null) { Check("audit.root", false, "project root not found"); return; }
            string wgPath = Path.Combine(root, "Assets", "Scripts", "Core", "WorldGen.cs");
            string wg = File.Exists(wgPath) ? File.ReadAllText(wgPath) : "";
            // Core (zone.world) draw tags that must be present in WorldGen.cs (TECH_SPEC 4.8)
            string[] coreTags = new string[]
            {
                "world.meta.biome", "world.meta.kind", "world.meta.pop", "world.centre.jx", "world.centre.jy",
                "world.hydro.vertical", "world.hydro.width", "world.hydro.offset", "world.hydro.amp", "world.hydro.freq", "world.hydro.phase",
                "world.hydro.haslake", "world.hydro.lakex", "world.hydro.lakey", "world.hydro.laker",
                "world.hydro.lake2x", "world.hydro.lake2y", "world.hydro.lake2r",
                "world.road.vx", "world.road.hy", "world.road.ex", "world.road.eyside", "world.road.ey", "world.road.sidecount", "world.road.side.",
                "world.keysite.power_node.ang", "world.keysite.power_node.rad", "world.keysite.civic_node.ang", "world.keysite.civic_node.rad",
                "world.keysite.comms_node.ang", "world.keysite.comms_node.rad",
                "world.sites.count", "world.sites.pick.", "world.sites.pos.",
                "world.decor.field", "world.decor.tree.", "world.decor.prop.", "world.decor.lot."
            };
            List<string> coreMissing = new List<string>();
            for (int i = 0; i < coreTags.Length; i++) if (wg.IndexOf(coreTags[i], StringComparison.Ordinal) < 0) coreMissing.Add(coreTags[i]);
            Check("audit.worldgen-tags-present", coreMissing.Count == 0, "missing: " + string.Join(", ", coreMissing.ToArray()));
            Check("audit.worldgen-stream-mapping", wg.IndexOf("Seeds.ZoneStream(zoneSeed, Salts.ZoneWorld)", StringComparison.Ordinal) >= 0);
            // Core never touches the other streams directly
            string[] coreFiles = Directory.GetFiles(Path.Combine(root, "Assets", "Scripts", "Core"), "*.cs");
            // Core owns zone.world only; the gameplay streams live in Sim (Rng.cs defines the salts).
            string[] simSalts = new string[] { "Salts.ZoneRaid", "Salts.ZoneLoot", "Salts.ZoneEvents", "Salts.RegionRng", "Salts.CountryCyber", "Salts.GlobeRogue" };
            List<string> coreStreamHits = new List<string>();
            for (int f = 0; f < coreFiles.Length; f++)
            {
                string name = Path.GetFileName(coreFiles[f]);
                if (name == "Rng.cs") continue;   // defines the salts
                string[] lines = File.ReadAllLines(coreFiles[f]);
                for (int li = 0; li < lines.Length; li++)
                {
                    string code = StripLineComment(lines[li]);
                    for (int s = 0; s < simSalts.Length; s++)
                        if (code.IndexOf(simSalts[s], StringComparison.Ordinal) >= 0) coreStreamHits.Add(name + ":" + (li + 1) + " " + simSalts[s]);
                }
            }
            Check("audit.core-stream-isolation", coreStreamHits.Count == 0, string.Join("; ", coreStreamHits.ToArray()));
            // WorldGen must reference every stream tag in its header documentation (tag register frozen in header)
            Check("audit.worldgen-header-register", wg.IndexOf("world.keysite.<kind>.ang", StringComparison.Ordinal) >= 0 && wg.IndexOf("world.decor.tree.<i>", StringComparison.Ordinal) >= 0 && wg.IndexOf("world.sites.pick.<i>", StringComparison.Ordinal) >= 0);

            // Sim stream tags: informational audit (Sim is owned by gameplay-engineer and lands concurrently).
            string[] simTags = new string[]
            {
                "raid.compose.", "raid.gate", "loot.", "events.roll", "events.kind", "region.ambush.roll.",
                "cyber.gate.", "cyber.kind.", "cyber.target.", "cyber.detect.", "cyber.spoof.", "cyber.counterhack.",
                "rogue.kind.", "rogue.target.economic_shock", "rogue.target.blockade", "rogue.target.proxy_offensive.2", "rogue.target.multi_theatre.skip"
            };
            string simDir = Path.Combine(root, "Assets", "Scripts", "Sim");
            string simAll = "";
            int simFiles = 0;
            if (Directory.Exists(simDir))
            {
                string[] fs = Directory.GetFiles(simDir, "*.cs", SearchOption.AllDirectories);
                for (int i = 0; i < fs.Length; i++)
                {
                    string nm = Path.GetFileName(fs[i]);
                    if (nm == "SimTests.cs" || nm == "SimBot.cs") continue;
                    simFiles++;
                    simAll += File.ReadAllText(fs[i]) + "\n";
                }
            }
            List<string> simFound = new List<string>();
            List<string> simMissing = new List<string>();
            for (int i = 0; i < simTags.Length; i++)
            {
                if (simAll.IndexOf(simTags[i], StringComparison.Ordinal) >= 0) simFound.Add(simTags[i]); else simMissing.Add(simTags[i]);
            }
            string[] simSaltsUsed = new string[] { "Salts.ZoneRaid", "Salts.ZoneLoot", "Salts.ZoneEvents", "Salts.RegionRng", "Salts.CountryCyber", "Salts.GlobeRogue" };
            int saltsUsed = 0;
            for (int i = 0; i < simSaltsUsed.Length; i++) if (simAll.IndexOf(simSaltsUsed[i], StringComparison.Ordinal) >= 0) saltsUsed++;
            Info("SIM DRAW TAG AUDIT: files=" + simFiles + " tagsFound=" + simFound.Count + "/" + simTags.Length + " saltsUsed=" + saltsUsed + "/6" + (simMissing.Count > 0 ? " missing=" + string.Join(",", simMissing.ToArray()) : ""));
            Check("audit.sim-tags-informational", true, "");
        }

        // ================================================================== source hygiene (A6)
        static string FindRoot()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
            {
                if (Directory.Exists(Path.Combine(dir, "Assets", "Scripts", "Core"))) return dir;
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            return null;
        }

        /// <summary>Returns the code part of a line with // comments and string literals removed (A6 scan).</summary>
        static string StripLineComment(string line)
        {
            bool inStr = false; char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == quote) inStr = false;
                    continue;
                }
                if (c == '"' || c == '\'') { inStr = true; quote = c; continue; }
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') return line.Substring(0, i);
            }
            return inStr ? "" : line;
        }

        static void TestHygiene()
        {
            string root = FindRoot();
            Check("hygiene.root-found", root != null, "run from recovery-unity/Tools/LocalPreview/bin");
            if (root == null) return;
            string[] dirs = new string[] { Path.Combine(root, "Assets", "Scripts", "Core"), Path.Combine(root, "Assets", "Scripts", "Sim") };
            string[] bad = new string[] { "Unity" + "Engine", "System." + "Random", "new " + "Random(", "Date" + "Time", "Environment." + "TickCount", "Guid." + "NewGuid" };
            string[] isolation = new string[] { "RecoveryTide." + "Sim", "RecoveryTide." + "Unity" };
            List<string> hits = new List<string>();
            int files = 0;
            for (int di = 0; di < dirs.Length; di++)
            {
                if (!Directory.Exists(dirs[di])) continue;
                string[] fs = Directory.GetFiles(dirs[di], "*.cs", SearchOption.AllDirectories);
                for (int fi = 0; fi < fs.Length; fi++)
                {
                    string name = Path.GetFileName(fs[fi]);
                    if (name == "CoreTests.cs" || name == "SimTests.cs" || name == "SimBot.cs") continue;
                    files++;
                    string[] lines = File.ReadAllLines(fs[fi]);
                    bool inBlock = false;
                    for (int li = 0; li < lines.Length; li++)
                    {
                        string raw = lines[li];
                        // strip /* ... */ block comments (single-line or multi-line)
                        StringBuilder sb = new StringBuilder();
                        for (int ci = 0; ci < raw.Length; ci++)
                        {
                            if (inBlock)
                            {
                                if (ci + 1 < raw.Length && raw[ci] == '*' && raw[ci + 1] == '/') { inBlock = false; ci++; }
                                continue;
                            }
                            if (ci + 1 < raw.Length && raw[ci] == '/' && raw[ci + 1] == '*') { inBlock = true; ci++; continue; }
                            sb.Append(raw[ci]);
                        }
                        string code = StripLineComment(sb.ToString());
                        for (int bi = 0; bi < bad.Length; bi++)
                            if (code.IndexOf(bad[bi], StringComparison.Ordinal) >= 0) hits.Add(name + ":" + (li + 1) + " [" + bad[bi] + "]");
                        if (di == 0)
                            for (int ii = 0; ii < isolation.Length; ii++)
                                if (code.IndexOf(isolation[ii], StringComparison.Ordinal) >= 0) hits.Add(name + ":" + (li + 1) + " [core-isolation " + isolation[ii] + "]");
                    }
                }
            }
            Check("hygiene.sources-clean", hits.Count == 0, hits.Count > 0 ? string.Join("; ", hits.ToArray()) : ("files=" + files));
            Check("hygiene.files-scanned", files >= 6, "files=" + files);
        }
    }
}

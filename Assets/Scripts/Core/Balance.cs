using System;
using System.Collections.Generic;

namespace RecoveryTide.Core
{
    /// <summary>
    /// Balance (R6a-1 complete): the single source of truth for every number pinned by the GDD
    /// (.studio/GDD.md v1.0 section 17.1 quick sheet and the section tables it cites; section tables are
    /// authoritative if a copy differs). Pure data, C# 5 syntax, culture-invariant, UnityEngine-free.
    ///
    /// Conventions:
    ///  - Resource order everywhere: food, water, med, mats, fuel, ammo, parts, pers (indices 0..7).
    ///  - Cost / delta / yield arrays are double[8] in that order.
    ///  - Scalar constants live at the top level of Balance (Balance.DT, Balance.START_STOCK, ...) - these are
    ///    the scaffold-frozen names. Tables and table-specific constants live in nested static classes
    ///    (Balance.Buildings, Balance.Units, ..., Balance.Refusals) documented in .studio/TECH_SPEC.md section 11.
    ///  - Table row classes (BuildingDef, UnitDef, ...) are plain public classes with public fields (C# 5).
    ///  - The hard-coded parity copy lives in Tools/LocalPreview/CoreTests.cs (acceptance A5).
    /// </summary>
    public static class Balance
    {
        // ================================================================ Time (GDD conventions, 17.1)
        public const double DT = 0.05;
        public const int TICKS_PER_SEC = 20;
        public static readonly int[] SPEEDS = new int[] { 1, 2, 4 };
        public const double DAY_SEC = 180.0;
        public const double GAME_MIN_PER_SEC = 8.0;
        public const int DAY_MIN = 1440;
        public const int START_TIME_MIN = 480;       // Day 1 08:00
        public const int NIGHT_START_MIN = 1200;     // 20:00
        public const int NIGHT_END_MIN = 360;        // 06:00
        public const int TICKS_PER_DAY = 3600;       // DAY_SEC / DT

        // ================================================================ Resources (GDD 4.1)
        public static readonly string[] RESOURCE_KEYS = new string[] { "food", "water", "med", "mats", "fuel", "ammo", "parts", "pers" };
        public static readonly string[] GOODS_KEYS = new string[] { "food", "water", "med", "mats", "fuel", "ammo", "parts" };
        public const int GOODS_COUNT = 7;
        public const int PERS_IDX = 7;
        public const int IDX_FOOD = 0, IDX_WATER = 1, IDX_MED = 2, IDX_MATS = 3, IDX_FUEL = 4, IDX_AMMO = 5, IDX_PARTS = 6, IDX_PERS = 7;
        public static readonly double[] START_STOCK = new double[] { 40, 40, 6, 90, 30, 40, 14, 26 };

        // ================================================================ Storage caps (GDD 4.2)
        public const double GOODS_CAP_CAMP = 100, PERS_CAP_CAMP = 30;
        public const double GOODS_CAP_HQ = 60, PERS_CAP_HQ = 10;
        public const double GOODS_CAP_DEPOT = 100, PERS_CAP_DEPOT = 30;
        public const double GOODS_CAP_HUB = 300, PERS_CAP_HUB = 60;
        public const double GOODS_CAP_NATCAP = 2500, PERS_CAP_NATCAP = 500;
        public const double GOODS_CAP_RESERVE = 9999, PERS_CAP_RESERVE = 3000;
        public const int DEPOT_MAX_PER_ZONE = 3;
        public const double HUB_CAP_DELTA_OVER_DEPOT_GOODS = 200;
        public const double HUB_CAP_DELTA_OVER_DEPOT_PERS = 30;
        public const double HARDENED_DEPOT_CAP_BONUS = 50;      // tech hardened_depots: each Depot +50 goods (GDD 6.7)
        public const double HUB_EXPANSION_CAP_BONUS = 250;      // project hub_expansion: Hub goods cap +250 (GDD 6.3)

        // ================================================================ Meters (GDD 4.3, 17.1)
        public const double CONTROL_START = 10, STABILITY_START = 35, THREAT_START = 15;
        public const double BASELINE_CONTROL = 10, BASELINE_STABILITY = 20, BASELINE_THREAT = 20;
        public const double BASELINE_STABILITY_SURGE = 24;       // glob_surge: unentered/locked baseline 20 -> 24
        public const double INTERDICTION_AT_COMBINE = 20;
        public const double CYBER_THREAT_AT_COMBINE = 15;
        public const double CAPACITY_START = 100, ESCALATION_START = 8;
        public const double CYBER_TIMER_START = 120, GLOBAL_TIMER_START = 180;
        public const double RAID_GRACE = 90.0;
        public const double WMD_ESCALATION = 80.0, WMD_COOLDOWN = 1080.0;
        public const double METER_MIN = 0.0, METER_MAX = 100.0;
        public const double INTEL_CAP = 100.0, INTERDICTION_CAP = 100.0;
        public const double SECURED_CONTROL_MIN = 75.0, SECURED_STABILITY_MIN = 55.0, SECURED_THREAT_MAX = 35.0;
        public const int SECURED_KEY_SITES = 4;
        public const double LAPSE_CONTROL_BELOW = 55.0, LAPSE_STABILITY_BELOW = 40.0, LAPSE_THREAT_ABOVE = 55.0;
        public const double LOCAL_COLLAPSE_CONTROL = 5.0;
        public const int LOCAL_COLLAPSE_DAYS = 2;

        // ================================================================ Economy core (GDD 4.4-4.8, 17.1)
        public const double NEED_FOOD_PER_PERS = 0.15, NEED_WATER_PER_PERS = 0.15;
        public const double NEED_FOOD_PER_POP = 0.001, NEED_WATER_PER_POP = 0.001;
        public const double WATER_PURIFY_NEED_MULT = 0.85, WATER_PURIFY_PROD_MULT = 1.3;
        public const double FIELD_ENGINEERING_MULT = 1.25;       // build / recover / restore / craft (T1 field_engineering)
        public const double FIELD_MED_PROD_MULT = 4.0 / 3.0;     // clinic output with field_medicine
        public const double FIELD_MED_HEAL_MULT = 1.5;           // medic heal rate with field_medicine
        public const double FIELD_MED_HAZARD_MULT = 0.7;
        public const double RECOVERY_CENTER_WORK_MULT = 1.5;     // recovery work x1.5 with Recovery Center built & alive
        public const double RECOVERY_RATE_ENG = 1.0, RECOVERY_RATE_RIG = 1.6;
        public const double VOLUNTEER_PER_POP = 0.00125, VOLUNTEER_LOW_MULT = 0.25, VOLUNTEER_STAB_MIN = 45.0;
        public const double POP_SHORTAGE_MULT = 0.98;
        public const double RELIEF_CORPS_SHORTAGE_MULT = 0.99;   // project cont_relief: shortage loss halved
        public const double POP_GROWTH = 0.002, POP_GROWTH_CIVIC = 0.005, POP_GROWTH_STAB_MIN = 55.0;
        public const double POP_CAP_MULT = 2.0;
        public const double POP_SURGE_MULT = 1.05;               // glob_surge: every zone pop +5 %
        public const double POWER_DEFICIT_STAB = -0.15;
        public const double CLINIC_HEAL_PER_DAY = 4.0;
        public const double CLINIC_HEAL_MIN_MED = 1.0;
        public const double MEDIC_HEAL_PER_SEC = 3.0, MEDIC_MED_PER_HP = 0.03, MEDIC_RANGE = 3.0;
        public const int HAZARD_DMG_MIN = 8, HAZARD_DMG_MAX = 18;
        public const double HAZARD_HP_FLOOR = 5.0;
        public const double FARM_OUTPUT = 20.0, WATER_RECLAIMER_OUTPUT = 26.0, CLINIC_OUTPUT = 3.0;
        public const double RECOVERY_CENTER_MATS = 32.0, RECOVERY_CENTER_PARTS = 12.0, WORKSHOP_AMMO = 2.0, POWER_PLANT_SUPPLY = 24.0; // Lead balance ruling 2026-12-18: raised from 8/2 to 16/4 for the MVP Hub <=1900 s target; R10b pacing tune (2026-12-19): 16/4 -> 32/12 so the regional bot can fund two TF packages + healing sink within combine_region <= 3,600 s after anchor Secured
        public const double KEY_WATER_OUTPUT = 12.0, KEY_POWER_SUPPLY = 14.0, KEY_COMMS_INTEL = 3.0, KEY_CIVIC_STAB = 0.12;
        public const double KEY_CIVIC_POP_GROWTH = 0.005;        // civic_node restored: pop growth +0.5 %/day
        public const double KEY_COMMS_CYBER_DEF = 2.0;           // comms_node restored: +2 cyber defence (country)
        public const double KEY_RECOVER_STAB = 1.0, KEY_RESTORE_STAB = 2.0;
        public const double COMMS_INTEL_PER_DAY = 4.0, SOLAR_SITE_POWER = 8.0;
        public const double COMMS_CYBER_DEF = 2.0;               // built, alive, powered Comms (GDD 5.2)
        public const double CONTROL_TARGET_BASE = 20.0;

        // Interaction ranges / work rules (GDD 4.6-4.7, 5.2, 5.4)
        public const double RECOVER_RANGE = 1.8;
        public const double RESTORE_RANGE = 2.0;
        public const double RESTORE_WORK_SECS = 12.0;
        public const double DELIVERY_RANGE = 1.8;
        public const double RECIPE_RANGE = 2.0;
        public const double AUTO_HAUL_PERIOD = 2.0;
        public const int AUTO_HAUL_TICK_INTERVAL = 40;           // 2.0 s / DT
        public const double BUILD_RANGE = 2.2;
        public const double BUILD_REMOTE_MARGIN = 0.2;
        public const double BUILD_REMOTE_RANGE = 2.6;
        public const double BUILD_REMOTE_RATE = 0.8;
        public const double REPAIR_RANGE = 2.2;
        public const double REPAIR_RATE = 4.0;
        public const double REPAIR_MATS_PER_HP = 0.1;
        public const double MOVE_SHORTAGE_SPEED_MULT = 0.7;      // speed x0.7 while zone food < 1 or water < 1
        public const double DRONE_RECON_SECS = 45.0;
        public const double DRONE_DESIGNATE_RANGE = 6.0;
        public const double DRONE_DESIGNATE_BONUS = 0.10;
        public const double RAIN_PURIFY_BONUS = 4.0;             // rainfall event: +4 water with water_purification
        public const double SURGE_STAB = 4.0;                    // glob_surge: every zone stability +4.0
        public const double RELIEF_CORPS_STAB = 0.15;            // cont_relief: member zones Stability daily +0.15

        // ================================================================ Control (GDD 4.8)
        public const double CTRL_K = 9, CTRL_HQ = 8, CTRL_DEPOT = 5, CTRL_COMMS = 4, CTRL_TOWER = 3, CTRL_SEC = 2;
        public const int CTRL_TOWER_CAP = 3, CTRL_SEC_CAP = 4;
        public const double CTRL_STAB = 0.35, CTRL_THREAT = -0.45, CTRL_RAIDER = -2.5;
        public const double CTRL_NATCAP = 10;
        public const double CTRL_DRIFT_PER_DAY = 12.0;   // Lead ruling 2026-12-18: Phase-2 balance lever raised 1.5 -> 12.0/day so Control 10 -> 75 (Secured) is reachable within the GDD MVP target <=1500 s (clamp 1.5/day made it mathematically impossible: max +12.5 over 8.33 days)
        public const double CTRL_DELEGATED_SEC_PER_GP = 10.0;    // Delegated: SEC_alive -> floor(GP/10) capped 4
        public const double CTRL_ESCAPE = -1.5, CTRL_REPELLED = 1.0;
        public const double CTRL_COUP_LOSS = -15.0, CTRL_STRIKE_LOSS = -20.0;   // global attacks (GDD 8.3)

        // ================================================================ Stability (GDD 4.8)
        public const double STAB_HQ = 0.30;
        public const double STAB_HQ_CONTROL_MIN = 40.0;
        public const double STAB_KEY_PER_NODE = 0.25;
        public const double STAB_WATER = 0.30;
        public const double STAB_FARM = 0.20;
        public const double STAB_CLINIC = 0.20;
        public const double STAB_CLINIC_GP_MIN = 12.0;
        public const double STAB_COMMS = 0.15;
        public const double STAB_CIVIC = 0.12;
        public const double STAB_NEED_BOTH = 0.30, STAB_NEED_ONE_SHORT = -0.30, STAB_NEED_UNMET = -0.80;
        public const double STAB_RAIDERS_ALIVE = -0.50;
        public const double STAB_BUILDING_DESTROYED_TODAY = -1.00;
        public const double STAB_CONTROL_HIGH = 0.20, STAB_CONTROL_LOW = -0.30;
        public const double STAB_CONTROL_HIGH_MIN = 70.0, STAB_CONTROL_LOW_BELOW = 30.0;
        public const double STAB_THREAT_FREE = 30.0, STAB_THREAT_SLOPE = -0.01;
        public const double STAB_POWER_DEFICIT = -0.15;
        // Instant shocks
        public const double STAB_KEY_RECOVER = 1.0, STAB_KEY_RESTORE = 2.0;
        public const double STAB_HOSPITAL_RECOVER = 1.5;
        public const double STAB_WAVE_REPELLED = 0.8;
        public const double STAB_HQ_COMPLETE = 1.0;
        public const double STAB_RAIDER_ESCAPE = -1.0;
        public const double STAB_BUILDING_DESTROYED = -2.0;
        public const double STAB_HQ_DESTROYED = -6.0;
        public const double STAB_CAMP_DESTROYED = -8.0;
        public const double STAB_CONVOY_OVERRUN = -1.5;
        public const double STAB_RAIDER_KILLED = 0.1;
        public const double STAB_UNIT_DEATH = -0.3;

        // ================================================================ Threat (GDD 4.8)
        public const double THREAT_DRIFT_BASE = 0.45, THREAT_DRIFT_P = 0.05;
        public const double THREAT_DRIFT_TOWER = -0.40, THREAT_DRIFT_SEC = -0.10, THREAT_DRIFT_COMMS = -0.25;
        public const double THREAT_DRIFT_CONTROL_HIGH = -0.15, THREAT_DRIFT_K_HIGH = -0.15;
        public const int THREAT_DRIFT_TOWER_CAP = 3, THREAT_DRIFT_SEC_CAP = 4, THREAT_DRIFT_K_MIN = 4;
        public const double THREAT_DRIFT_CONTROL_MIN = 70.0;
        public const double THREAT_P_CONTROL_DIV = 25.0;
        public const double THREAT_SITE_RECOVERED = 0.5, THREAT_BUILDING_DESTROYED = 3.0;
        public const double THREAT_RAIDER_ESCAPE = 1.0, THREAT_RAIDER_KILLED = -0.3;
        public const double THREAT_WAVE_REPELLED = -1.5, THREAT_TF_OP_COMPLETE = -1.0;

        // ================================================================ Combat (player; GDD 5.2-5.3, 17.1)
        public const double AMMO_COST_SEC = 0.05, AMMO_COST_APC = 0.10, AMMO_COST_IFV = 0.20, AMMO_COST_HEL = 0.05;
        public const double TOWER_DMG = 18.0, TOWER_INTERVAL = 1.0, TOWER_RANGE = 8.0, TOWER_AMMO_PER_SHOT = 0.25; // Lead balance ruling 2026-12-18: dmg 12->18, range 7->8 so the MVP bot keeps UnitLoss <= 3 under late raid pressure
        public const double TOWER_DMG_GARRISON_MULT = 1.25, TOWER_RANGE_GARRISON = 9.0;
        public const double SEC_DMG_GARRISON_MULT = 1.2;         // +20 % dmg vs raiders with garrison_doctrine
        public const double APC_IFV_DMG_COMBINED_ARMS_MULT = 1.15;
        public const double HEL_CARRY_AIR_LOGISTICS = 24.0;
        public const double HEL_SPEED_AIR_LOGISTICS = 1.1;
        public const int VETERAN_KILLS = 3, ELITE_KILLS = 8;
        public const double VETERAN_DMG_BONUS = 0.10, ELITE_DMG_BONUS = 0.20, ELITE_HP_BONUS = 0.15;
        public const double ATTACK_CHASE_RANGE_FACTOR = 0.9;
        public const double AMMO_ZERO_GP_MULT = 0.5;             // Delegated zone with ammo == 0 fights at GP x 0.5

        // ================================================================ Onboarding objectives (GDD 14.1)
        public const int OBJECTIVE_COUNT = 9;

        // ================================================================ Packages & task forces (GDD 3.4, 5.1, 6.2)
        public static readonly double[] PACKAGE_STANDARD_ZONE = new double[] { 40, 40, 8, 80, 30, 40, 20, 24 };
        public const double TRANSIT_STANDARD_ZONE = 120.0;
        public static readonly double[] PACKAGE_NEW_REGION = new double[] { 60, 60, 12, 120, 45, 60, 30, 36 };
        public const double TRANSIT_NEW_REGION = 180.0;
        public static readonly double[] PACKAGE_TASK_FORCE = new double[] { 30, 30, 0, 20, 4, 8, 6, 1 };   // R10b pacing tune 2026-12-19 (Lead): med 0, fuel 4, ammo 8 so the post-combine 2nd TF slot launches the 4th zone at the combine tick (5/5 on the day-13 boundary; pacing lever, GDD 14.3)
        public const double TASK_FORCE_OP_SECS = 360.0;
        public static readonly double[] PACKAGE_COUNTRY = new double[] { 80, 80, 16, 160, 60, 80, 40, 48 };
        public const double TRANSIT_COUNTRY = 180.0;
        public const int TF_CAP_BASE = 1;
        // TECH_SPEC 3.2 freezes these aliases
        public static readonly double[] StandardZonePackage = PACKAGE_STANDARD_ZONE;
        public const double StandardZoneTransit = TRANSIT_STANDARD_ZONE;
        public static readonly double[] NewRegionPackage = PACKAGE_NEW_REGION;
        public const double NewRegionTransit = TRANSIT_NEW_REGION;
        public static readonly double[] TaskForcePackage = PACKAGE_TASK_FORCE;
        public const double TaskForceOpSecs = TASK_FORCE_OP_SECS;
        public static readonly double[] CountryPackage = PACKAGE_COUNTRY;
        public const double CountryTransit = TRANSIT_COUNTRY;

        // TF standard set (created by a completed Task Force Operation; GDD 6.2)
        public const double TF_STANDARD_CONTROL = 80.0, TF_STANDARD_STABILITY = 60.0, TF_STANDARD_THREAT = 30.0;
        public static readonly double[] TF_STANDARD_STOCK = new double[] { 20, 20, 4, 20, 10, 20, 5, 10 };
        public const double TF_STANDARD_FUEL = 10.0, TF_STANDARD_PARTS = 5.0, TF_STANDARD_PERS = 10.0;
        public static readonly double[] TF_STANDARD_METERS = new double[] { 80, 60, 30 };
        // 10 entries: tower appears twice (tower x2), all others once.
        public static readonly string[] TF_STANDARD_BUILDINGS = new string[]
        {
            "hq", "depot", "water", "farm", "power", "comms", "workshop", "recovery", "tower", "tower"
        };
        // int[9] in unit-kind order (eng, sec, med, trk, apc, ifv, rig, drone, hel): 1 eng + 2 sec + 1 trk
        public static readonly int[] TF_STANDARD_GARRISON = new int[] { 1, 2, 0, 1, 0, 0, 0, 0, 0 };

        // Standard zone start units (GDD 5.1): ENG-1 "Pioneers", SEC-1 "Watch", TRK-1 "Haul-1"
        public static readonly string[] START_UNIT_KINDS = new string[] { "eng", "sec", "trk" };
        public static readonly string[] START_UNIT_CALLSIGNS = new string[] { "Pioneers", "Watch", "Haul-1" };

        // ================================================================ Camera & boards (GDD 10.1, 17.1)
        public const double ZOOM_MIN = 2.0, ZOOM_MAX = 2000.0;
        public const double ORTHO_SIZE_FACTOR = 0.62;
        public const double PERSP_FOV = 38.0, PERSP_EYE_FACTOR = 1.8;
        public const double PITCH_MIN = 30.0, PITCH_MAX = 75.0, PITCH_DEFAULT = 52.0, YAW_DEFAULT = 0.0;
        public const double FIT_LOCAL = 80.0, FIT_LOCAL_DEFAULT = 60.0, FIT_REGIONAL = 484.0, FIT_NATIONAL = 806.0, FIT_CONTINENTAL = 1258.0, FIT_GLOBAL = 1500.0;
        public const double LOCK_LOCAL_TO_REGIONAL = 205.0, LOCK_REGIONAL_TO_NATIONAL = 515.0, LOCK_NATIONAL_TO_CONTINENTAL = 895.0, LOCK_CONTINENTAL_TO_GLOBAL = 1395.0;
        public const double ZOOM_IN_FACTOR = 0.88, ZOOM_OUT_FACTOR = 1.136;
        public const double PAN_SPEED_FACTOR = 0.85, PAN_SHIFT_MULT = 2.5;
        public const double ORBIT_KEY_DEG_PER_SEC = 60.0, TILT_KEY_DEG_PER_SEC = 35.0, RIGHT_DRAG_DEG_PER_PX = 0.25;
        public const double DRAG_THRESHOLD_PX = 6.0;
        public const double TAU_POS = 0.10, TAU_ZOOM = 0.12, TAU_ORBIT = 0.08;
        public const double TRANSITION_SECS = 0.45;
        public const double ZOOM_KEY_NOTCHES_PER_0_1S = 1.6;
        public static readonly double[] BAND_MIN = new double[] { 2.0, 210.0, 520.0, 900.0, 1400.0 };
        public static readonly double[] BAND_MAX = new double[] { 210.0, 520.0, 900.0, 1400.0, 2000.0 };
        public static readonly double[] TIER_FIT = new double[] { 80.0, 484.0, 806.0, 1258.0, 1500.0 };
        public static readonly double[] TIER_LOCK = new double[] { 0.0, 205.0, 515.0, 895.0, 1395.0 };
        public static readonly double[] FITS = TIER_FIT;
        public const double FITS_LOCAL_DEFAULT = FIT_LOCAL_DEFAULT;
        public static readonly double[] LOCKS = new double[] { 205.0, 515.0, 895.0, 1395.0 };
        public const double HANDOFF_FADE_SECS = TRANSITION_SECS;
        // Board node positions (board units, x right, y up) - GDD 10.1.
        public static readonly double[] RegionNodeX = new double[] { 0, 0, 180, 0, -180 };
        public static readonly double[] RegionNodeY = new double[] { 0, 180, 0, -180, 0 };
        public const double RegionPlate = 120.0;
        public static readonly double[] NationalNodeX = new double[] { 0, 300, -300 };
        public static readonly double[] NationalNodeY = new double[] { 340, -170, -170 };
        public const double NationalPlate = 380.0;
        public static readonly double[] ContinentNodeX = new double[] { 0, 530, -530 };
        public static readonly double[] ContinentNodeY = new double[] { 520, -310, -310 };
        public const double ContinentPlateW = 640.0, ContinentPlateH = 580.0;
        public const double GlobeRadius = 850.0;
        public static readonly double[] GlobeNodeX = new double[] { -400, 650, -150 };
        public static readonly double[] GlobeNodeY = new double[] { 500, 160, -600 };

        public static int StockIndex(string key)
        {
            for (int i = 0; i < RESOURCE_KEYS.Length; i++) if (RESOURCE_KEYS[i] == key) return i;
            return -1;
        }

        public static int UnitIndex(string kind)
        {
            for (int i = 0; i < Ids.UnitKinds.Length; i++) if (Ids.UnitKinds[i] == kind) return i;
            return -1;
        }

        // ================================================================ Balance.Buildings (GDD 5.2)
        public static class Buildings
        {
            public static readonly BuildingDef[] All = new BuildingDef[]
            {
                new BuildingDef { Key = "camp", Name = "Settlement Camp", Cost = new double[] { 0, 0, 0, 0, 0, 0, 0, 0 },
                    BuildSecs = 0, Hp = 200, PowerDraw = 0, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[0],
                    Unique = true, MaxPerZone = 1, Buildable = false,
                    Effect = "Caps +100 goods / +30 pers. Siphon target. Destroyed = lost permanently." },
                new BuildingDef { Key = "hq", Name = "Command Post (HQ)", Cost = new double[] { 0, 0, 0, 20, 0, 0, 5, 0 },
                    BuildSecs = 14, Hp = 320, PowerDraw = 2, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[0],
                    Unique = true, MaxPerZone = 1,
                    Effect = "Unique. Required for every other buildable. Caps +60/+10. Control* +8. Completion: Stability +1.0. Unit spawn fallback point." },
                new BuildingDef { Key = "depot", Name = "Logistics Depot", Cost = new double[] { 0, 0, 0, 14, 2, 0, 0, 0 },
                    BuildSecs = 10, Hp = 220, PowerDraw = 1, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = false, MaxPerZone = 3,
                    Effect = "Max 3. Caps +100 goods / +30 pers each. Cargo delivery dock. Siphon target. Required for zone convoys & Secured." },
                new BuildingDef { Key = "water", Name = "Water Reclaimer", Cost = new double[] { 0, 0, 0, 14, 0, 0, 4, 0 },
                    BuildSecs = 10, Hp = 180, PowerDraw = 4, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "+26 water/day (x1.3 with water_purification), xpower_eff." },
                new BuildingDef { Key = "farm", Name = "Hydroponic Farm", Cost = new double[] { 0, 0, 0, 12, 0, 0, 2, 0 },
                    BuildSecs = 10, Hp = 160, PowerDraw = 3, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "+20 food/day, xpower_eff." },
                new BuildingDef { Key = "clinic", Name = "Field Clinic", Cost = new double[] { 0, 0, 2, 14, 0, 0, 3, 0 },
                    BuildSecs = 12, Hp = 180, PowerDraw = 3, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "+3 med/day (x4/3 with field_medicine), xpower_eff. All units in zone +4 HP/day (needs med >= 1, power_eff > 0)." },
                new BuildingDef { Key = "workshop", Name = "Workshop & Fabricator", Cost = new double[] { 0, 0, 0, 16, 0, 0, 4, 0 },
                    BuildSecs = 12, Hp = 200, PowerDraw = 5, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "+2 ammo/day. Enables the 4 recipes and Garage/Helipad prereqs." },
                new BuildingDef { Key = "power", Name = "Power Plant", Cost = new double[] { 0, 0, 0, 18, 0, 0, 5, 0 },
                    BuildSecs = 12, Hp = 200, PowerDraw = 0, PowerSupply = 24, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "+24 PU supply. No fuel use." },
                new BuildingDef { Key = "barracks", Name = "Barracks & Muster Yard", Cost = new double[] { 4, 0, 0, 14, 0, 0, 0, 0 },
                    BuildSecs = 10, Hp = 200, PowerDraw = 1, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1, Trains = "eng,sec,med",
                    Effect = "Trains eng, sec, med." },
                new BuildingDef { Key = "garage", Name = "Vehicle Bay", Cost = new double[] { 0, 0, 0, 20, 2, 0, 5, 0 },
                    BuildSecs = 14, Hp = 240, PowerDraw = 2, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq", "workshop" },
                    Unique = true, MaxPerZone = 1, Trains = "trk,apc,ifv,rig",
                    Effect = "Trains trk, apc, ifv, rig." },
                new BuildingDef { Key = "helipad", Name = "Helipad", Cost = new double[] { 0, 0, 0, 18, 3, 0, 7, 0 },
                    BuildSecs = 16, Hp = 200, PowerDraw = 1, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq", "workshop" },
                    Unique = true, MaxPerZone = 1, Trains = "drone,hel",
                    Effect = "Trains drone, hel." },
                new BuildingDef { Key = "comms", Name = "Comms & Radar Station", Cost = new double[] { 0, 0, 0, 14, 0, 0, 8, 0 },
                    BuildSecs = 14, Hp = 200, PowerDraw = 4, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "Unique. +4 intel/day to its region (needs power_eff > 0). 30 s early raid warning & incoming strength (needs power). +2 cyber defence (country). Prereq for Hub/Natcap; counts toward Control*." },
                new BuildingDef { Key = "recovery", Name = "Recovery Center", Cost = new double[] { 0, 0, 0, 16, 0, 0, 4, 0 },
                    BuildSecs = 14, Hp = 220, PowerDraw = 3, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = true, MaxPerZone = 1,
                    Effect = "+16 mats/day, +4 parts/day (xpower_eff). Zone recovery work x1.5. Prereq for rig." },
                new BuildingDef { Key = "tower", Name = "Defence Tower", Cost = new double[] { 0, 0, 0, 10, 0, 0, 2, 0 },
                    BuildSecs = 8, Hp = 180, PowerDraw = 1, PowerSupply = 0, PrereqTech = "", PrereqBuildings = new string[] { "hq" },
                    Unique = false, MaxPerZone = 3,
                    Effect = "Auto-fires: 18 dmg / 1.0 s / 8.0 tiles / 0.25 ammo per shot (x1.25 dmg & 9.0 tiles with garrison_doctrine). Repeatable up to 3." },
                new BuildingDef { Key = "hub", Name = "Regional Hub", Cost = new double[] { 0, 0, 0, 24, 4, 0, 12, 0 },
                    BuildSecs = 18, Hp = 280, PowerDraw = 3, PowerSupply = 0, PrereqTech = "regional_net", PrereqBuildings = new string[] { "hq", "depot", "comms" },
                    Unique = true, MaxPerZone = 1, MaxPerRegion = 1,
                    Effect = "Unique per region: only buildable if no other zone in the region has a built hub. Replaces its Depot's cap contribution with +300 goods / +60 pers (net +200/+30 over a Depot). Sets region hub_zone. Required for combine, expeditions, TF ops, motor pool, auto-supply, regional projects & regional freight I/O." },
                new BuildingDef { Key = "natcap", Name = "National Command Post", Cost = new double[] { 0, 0, 0, 70, 10, 0, 35, 0 },
                    BuildSecs = 30, Hp = 500, PowerDraw = 4, PowerSupply = 0, PrereqTech = "national_authority", PrereqBuildings = new string[] { "hq", "depot", "comms" },
                    Unique = true, MaxPerZone = 1, MaxPerCountry = 1, RequiresSecured = true, RequiresCombined = true,
                    Effect = "Unique per country. Sets capital_zone; caps become 2,500 goods / 500 pers; Control* +10; enables national stockpile, projects, teams, RRG, T3 research." }
            };

            public static BuildingDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Units (GDD 5.3)
        public static class Units
        {
            public static readonly UnitDef[] All = new UnitDef[]
            {
                new UnitDef { Key = "eng", Name = "Engineer Team", Badge = "ENG", Crew = 8, Hp = 120, Speed = 2.0, Flying = false,
                    Dmg = 0, Interval = 0, Range = 0, AmmoPerShot = 0, Carry = 10, TrainBuilding = "barracks", TrainSecs = 8,
                    Cost = new double[] { 4, 0, 0, 0, 0, 0, 0, 8 }, PrereqTech = "", PrereqBuilding = "",
                    Abilities = "Build, Recover, Restore, Repair, Haul. Builds x1.0 (x1.25 field_engineering)." },
                new UnitDef { Key = "sec", Name = "Security Squad", Badge = "SEC", Crew = 10, Hp = 180, Speed = 2.1, Flying = false,
                    Dmg = 10, Interval = 0.8, Range = 6.5, AmmoPerShot = 0.05, Carry = 6, TrainBuilding = "barracks", TrainSecs = 8,
                    Cost = new double[] { 0, 0, 0, 0, 0, 4, 0, 10 }, PrereqTech = "", PrereqBuilding = "",
                    Abilities = "Attack, auto-fire, Haul. +20 % dmg vs raiders with garrison_doctrine." },
                new UnitDef { Key = "med", Name = "Field Medic Team", Badge = "MED", Crew = 4, Hp = 70, Speed = 2.1, Flying = false,
                    Dmg = 0, Interval = 0, Range = 0, AmmoPerShot = 0, Carry = 4, TrainBuilding = "barracks", TrainSecs = 8,
                    Cost = new double[] { 2, 0, 2, 0, 0, 0, 0, 4 }, PrereqTech = "", PrereqBuilding = "",
                    Abilities = "Auto-treat nearest injured friendly within 3.0 tiles: +3 HP/s, 0.03 med per HP. Haul." },
                new UnitDef { Key = "trk", Name = "Utility Truck", Badge = "TRK", Crew = 1, Hp = 140, Speed = 3.0, Flying = false,
                    Dmg = 0, Interval = 0, Range = 0, AmmoPerShot = 0, Carry = 40, TrainBuilding = "garage", TrainSecs = 12,
                    Cost = new double[] { 0, 0, 0, 10, 0, 0, 3, 1 }, PrereqTech = "", PrereqBuilding = "",
                    Abilities = "Haul (local logistics workhorse)." },
                new UnitDef { Key = "apc", Name = "APC", Badge = "APC", Crew = 2, Hp = 340, Speed = 2.6, Flying = false,
                    Dmg = 15, Interval = 0.6, Range = 7.5, AmmoPerShot = 0.10, Carry = 16, TrainBuilding = "garage", TrainSecs = 18,
                    Cost = new double[] { 0, 0, 0, 22, 0, 0, 6, 2 }, PrereqTech = "", PrereqBuilding = "",
                    Abilities = "Attack, Haul. +15 % dmg with combined_arms." },
                new UnitDef { Key = "ifv", Name = "IFV", Badge = "IFV", Crew = 3, Hp = 460, Speed = 2.4, Flying = false,
                    Dmg = 28, Interval = 0.7, Range = 9.5, AmmoPerShot = 0.20, Carry = 0, TrainBuilding = "garage", TrainSecs = 22,
                    Cost = new double[] { 0, 0, 0, 34, 0, 6, 10, 3 }, PrereqTech = "combined_arms", PrereqBuilding = "",
                    Abilities = "Attack (main battle asset). +15 % dmg with combined_arms." },
                new UnitDef { Key = "rig", Name = "Recovery Rig", Badge = "RIG", Crew = 2, Hp = 260, Speed = 1.6, Flying = false,
                    Dmg = 0, Interval = 0, Range = 0, AmmoPerShot = 0, Carry = 20, TrainBuilding = "garage", TrainSecs = 18,
                    Cost = new double[] { 0, 0, 0, 24, 0, 0, 6, 2 }, PrereqTech = "", PrereqBuilding = "recovery",
                    Abilities = "Recover at rate 1.6 (x1.5 Recovery Center xpower_eff); Haul. No build/restore." },
                new UnitDef { Key = "drone", Name = "Recon Drone", Badge = "RCN", Crew = 1, Hp = 50, Speed = 5.5, Flying = true,
                    Dmg = 0, Interval = 0, Range = 0, AmmoPerShot = 0, Carry = 0, TrainBuilding = "helipad", TrainSecs = 8,
                    Cost = new double[] { 0, 0, 0, 0, 0, 0, 4, 1 }, PrereqTech = "", PrereqBuilding = "",
                    Abilities = "Recon: 45 s early warning of incoming waves & gate (within zone); Designate: own units +10 % dmg vs raiders within 6.0 tiles of the drone; enables free Route Recon for edges touching its zone (if Direct)." },
                new UnitDef { Key = "hel", Name = "Utility Helicopter", Badge = "HEL", Crew = 2, Hp = 190, Speed = 5.0, Flying = true,
                    Dmg = 9, Interval = 0.3, Range = 8.0, AmmoPerShot = 0.05, Carry = 18, TrainBuilding = "helipad", TrainSecs = 22,
                    Cost = new double[] { 0, 0, 0, 26, 4, 0, 12, 2 }, PrereqTech = "air_logistics", PrereqBuilding = "",
                    Abilities = "Attack, Haul (fast air haul, ignores terrain). Speed x1.1 with air_logistics; carry 18 (24 with air_logistics)." }
            };

            public static UnitDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }

            public static int Index(string key) { return Balance.UnitIndex(key); }
        }

        // ================================================================ Balance.Recipes (GDD 4.6)
        public static class Recipes
        {
            public static readonly RecipeDef[] All = new RecipeDef[]
            {
                new RecipeDef { Key = "ammo_press", Name = "Ammo Press",
                    Inputs = new double[] { 0, 0, 0, 4, 1, 0, 0, 0 }, Outputs = new double[] { 0, 0, 0, 0, 0, 8, 0, 0 }, WorkSecs = 6,
                    Use = "Turns salvage into munitions when POIs are dry." },
                new RecipeDef { Key = "parts_fab", Name = "Parts Fabrication",
                    Inputs = new double[] { 0, 0, 0, 3, 1, 0, 0, 0 }, Outputs = new double[] { 0, 0, 0, 0, 0, 0, 2, 0 }, WorkSecs = 8,
                    Use = "Parts bottleneck relief." },
                new RecipeDef { Key = "med_synth", Name = "Medicine Synthesis",
                    Inputs = new double[] { 0, 4, 0, 0, 0, 0, 1, 0 }, Outputs = new double[] { 0, 0, 2, 0, 0, 0, 0, 0 }, WorkSecs = 7,
                    Use = "Clinic upkeep & Stability needs." },
                new RecipeDef { Key = "fuel_synth", Name = "Biofuel Synthesis",
                    Inputs = new double[] { 0, 4, 0, 5, 0, 0, 0, 0 }, Outputs = new double[] { 0, 0, 0, 0, 3, 0, 0, 0 }, WorkSecs = 10,
                    Use = "Local fuel for research/hub/convoys." }
            };

            public static RecipeDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Sites (GDD 4.9, 2.3)
        public static class Sites
        {
            public class SiteDef
            {
                public string Key, Name, Special;
                public double Risk, WorkSecs;
                public double[] YieldMin = new double[8];
                public double[] YieldMax = new double[8];
                public int PopMin, PopMax;
                public double Weight;            // 0 = guaranteed (not drawn)
                public bool Guaranteed;
                public double RegionIntel;       // region intel granted on Recover
                public double StabilityOnRecover;
                public double RestoredPower;     // solar: permanent +8 PU once Recovered
            }

            public class KeySiteDef
            {
                public string Key, Name, Effect;
                public double Risk, WorkSecs, RestoreSecs;
                public double[] RecoverYield = new double[8];   // fixed yields (no roll)
                public double[] RestoreCost = new double[8];
                public double RecoverRegionIntel;               // comms_node: +10 intel on Recover
                public double RestoreStability;                 // +2.0 on Restore
                public double RecoverStability;                 // +1.0 on Recover
            }

            // Site order = GDD 4.9 table order. Yield arrays are indexed by resource key order
            // (food, water, med, mats, fuel, ammo, parts, pers); loot draws iterate that array order.
            public static readonly SiteDef[] StandardSites = new SiteDef[]
            {
                new SiteDef { Key = "warehouse", Name = "Supply Warehouse", Risk = 0.12, WorkSecs = 8,
                    YieldMin = new double[] { 6, 0, 0, 30, 2, 0, 0, 0 }, YieldMax = new double[] { 10, 0, 0, 44, 4, 0, 0, 0 },
                    Weight = 0, Guaranteed = true, Special = "" },
                new SiteDef { Key = "fuel_depot", Name = "Fuel Depot", Risk = 0.20, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 0, 6, 14, 0, 0, 0 }, YieldMax = new double[] { 0, 0, 0, 12, 22, 0, 0, 0 },
                    Weight = 0, Guaranteed = true, Special = "" },
                new SiteDef { Key = "machine", Name = "Machine Shop", Risk = 0.14, WorkSecs = 6,
                    YieldMin = new double[] { 0, 0, 0, 16, 0, 0, 5, 0 }, YieldMax = new double[] { 0, 0, 0, 24, 0, 0, 9, 0 },
                    Weight = 0, Guaranteed = true, Special = "" },
                new SiteDef { Key = "hardware", Name = "Hardware Yard", Risk = 0.12, WorkSecs = 6,
                    YieldMin = new double[] { 0, 0, 0, 26, 0, 0, 2, 0 }, YieldMax = new double[] { 0, 0, 0, 38, 0, 0, 4, 0 },
                    Weight = 1.2, Guaranteed = false, Special = "" },
                new SiteDef { Key = "vehicle_depot", Name = "Vehicle Depot", Risk = 0.16, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 0, 20, 4, 6, 0, 0 }, YieldMax = new double[] { 0, 0, 0, 30, 8, 12, 0, 0 },
                    Weight = 1.0, Guaranteed = false, Special = "" },
                new SiteDef { Key = "data", Name = "Data Centre", Risk = 0.18, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 0, 3, 0, 0, 8, 0 }, YieldMax = new double[] { 0, 0, 0, 6, 0, 0, 14, 0 },
                    Weight = 1.2, Guaranteed = false, RegionIntel = 8, Special = "region intel +8" },
                new SiteDef { Key = "hospital", Name = "City Hospital", Risk = 0.15, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 6, 5, 0, 0, 2, 0 }, YieldMax = new double[] { 0, 0, 10, 9, 0, 0, 4, 0 },
                    Weight = 1.0, Guaranteed = false, StabilityOnRecover = 1.5, Special = "Stability +1.5" },
                new SiteDef { Key = "grain", Name = "Grain Silo", Risk = 0.10, WorkSecs = 6,
                    YieldMin = new double[] { 16, 2, 0, 0, 0, 0, 0, 0 }, YieldMax = new double[] { 26, 5, 0, 0, 0, 0, 0, 0 },
                    Weight = 1.2, Guaranteed = false, Special = "" },
                new SiteDef { Key = "watertower", Name = "Water Tower", Risk = 0.08, WorkSecs = 6,
                    YieldMin = new double[] { 0, 16, 0, 0, 0, 0, 1, 0 }, YieldMax = new double[] { 0, 26, 0, 0, 0, 0, 3, 0 },
                    Weight = 1.2, Guaranteed = false, Special = "" },
                new SiteDef { Key = "pharmacy", Name = "Pharmacy", Risk = 0.10, WorkSecs = 6,
                    YieldMin = new double[] { 0, 2, 4, 0, 0, 0, 1, 0 }, YieldMax = new double[] { 0, 4, 8, 0, 0, 0, 2, 0 },
                    Weight = 1.0, Guaranteed = false, Special = "" },
                new SiteDef { Key = "police", Name = "Police Armoury", Risk = 0.25, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 1, 0, 0, 16, 2, 0 }, YieldMax = new double[] { 0, 0, 2, 0, 0, 26, 4, 0 },
                    Weight = 0.9, Guaranteed = false, Special = "" },
                new SiteDef { Key = "apartments", Name = "Apartment Block", Risk = 0.10, WorkSecs = 6,
                    YieldMin = new double[] { 6, 6, 0, 8, 0, 0, 0, 0 }, YieldMax = new double[] { 10, 10, 0, 14, 0, 0, 0, 0 },
                    PopMin = 120, PopMax = 200, Weight = 1.0, Guaranteed = false, Special = "pop +120-200" },
                new SiteDef { Key = "solar", Name = "Solar Microgrid", Risk = 0.12, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 0, 0, 0, 0, 4, 0 }, YieldMax = new double[] { 0, 0, 0, 0, 0, 0, 7, 0 },
                    Weight = 1.0, Guaranteed = false, RestoredPower = 8, Special = "permanent +8 PU" },
                new SiteDef { Key = "relay", Name = "Relay Mast", Risk = 0.15, WorkSecs = 8,
                    YieldMin = new double[] { 0, 0, 0, 0, 0, 2, 4, 0 }, YieldMax = new double[] { 0, 0, 0, 0, 0, 4, 7, 0 },
                    Weight = 0.9, Guaranteed = false, RegionIntel = 10, Special = "region intel +10" }
            };

            public static readonly KeySiteDef[] KeySites = new KeySiteDef[]
            {
                new KeySiteDef { Key = "water_node", Name = "Water Works", Risk = 0.10, WorkSecs = 10, RestoreSecs = 12,
                    RecoverYield = new double[] { 0, 20, 0, 0, 0, 0, 2, 0 },
                    RestoreCost = new double[] { 0, 0, 0, 12, 0, 0, 3, 0 },
                    RecoverStability = 1.0, RestoreStability = 2.0,
                    Effect = "+12 water/day; water-flowing Stability term; counts K" },
                new KeySiteDef { Key = "power_node", Name = "Substation", Risk = 0.15, WorkSecs = 10, RestoreSecs = 12,
                    RecoverYield = new double[] { 0, 0, 0, 6, 6, 0, 3, 0 },
                    RestoreCost = new double[] { 0, 0, 0, 14, 0, 0, 5, 0 },
                    RecoverStability = 1.0, RestoreStability = 2.0,
                    Effect = "+14 PU supply; counts K" },
                new KeySiteDef { Key = "civic_node", Name = "Civic Centre", Risk = 0.08, WorkSecs = 10, RestoreSecs = 12,
                    RecoverYield = new double[] { 8, 0, 4, 0, 0, 0, 1, 0 },
                    RestoreCost = new double[] { 0, 0, 0, 12, 0, 0, 3, 0 },
                    RecoverStability = 1.0, RestoreStability = 2.0,
                    Effect = "+0.12 Stability/day, pop growth +0.5 %/day; counts K" },
                new KeySiteDef { Key = "comms_node", Name = "Signal Relay", Risk = 0.15, WorkSecs = 10, RestoreSecs = 12,
                    RecoverYield = new double[] { 0, 0, 0, 0, 0, 0, 4, 0 },
                    RestoreCost = new double[] { 0, 0, 0, 10, 0, 0, 6, 0 },
                    RecoverRegionIntel = 10, RecoverStability = 1.0, RestoreStability = 2.0,
                    Effect = "+3 intel/day, +2 cyber defence (country); counts K" }
            };

            public static readonly string[] GUARANTEED_SITES = new string[] { "fuel_depot", "warehouse", "machine" };
            public const int STANDARD_SITES_COUNT = 14, KEY_SITES_COUNT = 4;
            public const int STANDARD_COUNT_MIN = 12, STANDARD_COUNT_MAX = 14;
            public const int STANDARD_PICK_MIN = 9, STANDARD_PICK_MAX = 11;
            public const int SITE_FOOTPRINT = 2;
            public const double SITE_RADIUS_MIN = 14.0, SITE_RADIUS_MAX = 40.0;
            public const double SITE_MIN_SPACING = 6.0, SITE_KEY_CLEARANCE = 4.0;
            public const double KEY_SITE_MIN_CENTRE_DIST = 12.0, KEY_SITE_MIN_SPACING = 10.0, WATER_NODE_MIN_CENTRE_DIST = 16.0;
            public const double KEY_SITE_CORE_PAD_MARGIN = 1.0;
            public const double WATER_NODE_RADIUS_MIN = 16.0, WATER_NODE_RADIUS_MAX = 40.0;
            public const double POWER_NODE_RADIUS_MIN = 16.0, POWER_NODE_RADIUS_MAX = 24.0;
            public const double CIVIC_NODE_RADIUS_MIN = 12.0, CIVIC_NODE_RADIUS_MAX = 18.0;
            public const double COMMS_NODE_RADIUS_MIN = 20.0, COMMS_NODE_RADIUS_MAX = 30.0;
            // key-site order: water_node, power_node, civic_node, comms_node
            public static readonly int[] KEY_SITE_RADIUS_MIN = new int[] { 16, 16, 12, 20 };
            public static readonly int[] KEY_SITE_RADIUS_MAX = new int[] { 40, 24, 18, 30 };
            public const double WATER_BANK_RANGE = 2.0;          // water within 2 tiles of the footprint
            public const double WATER_NODE_NEAREST_PREFERENCE = 1.0;
            public const int KEY_SITE_GAP = 1;
            public const int CORE_PAD_W = 13, CORE_PAD_H = 11, CORE_PAD_HALF_W = 6, CORE_PAD_HALF_H = 5;
            public const double APPROX_FALLBACK_ANGLE_WEIGHT = 0.35;

            public static SiteDef GetStandard(string key)
            {
                for (int i = 0; i < StandardSites.Length; i++) if (StandardSites[i].Key == key) return StandardSites[i];
                return null;
            }

            public static KeySiteDef GetKey(string key)
            {
                for (int i = 0; i < KeySites.Length; i++) if (KeySites[i].Key == key) return KeySites[i];
                return null;
            }
        }

        // ================================================================ Balance.Raiders (GDD 5.5)
        public static class Raiders
        {
            public static readonly RaiderDef[] All = new RaiderDef[]
            {
                new RaiderDef { Key = "squad", Name = "Raider Squad", Hp = 80, Speed = 1.7, Dmg = 5, Interval = 0.9, Range = 5.0,
                    BudgetCost = 1, CarryCap = 12, SiphonRate = 3.0,
                    Priority = "Nearest player unit within 9 tiles -> else nearest of {Depot, HQ, Camp, any cache with cargo} -> else nearest built building (tie lowest id). After siphon done -> retreat." },
                new RaiderDef { Key = "technical", Name = "Armed Technical", Hp = 130, Speed = 2.6, Dmg = 7, Interval = 0.5, Range = 6.5,
                    BudgetCost = 2, CarryCap = 16, SiphonRate = 4.0,
                    Priority = "Nearest of {Depot, HQ, Camp, cache with cargo} anywhere -> else nearest built building." },
                new RaiderDef { Key = "sapper", Name = "Sapper Team", Hp = 55, Speed = 2.2, Dmg = 0, Interval = 0, Range = 1.6,
                    BudgetCost = 2, CarryCap = 0, SiphonRate = 0, SapperPlantSecs = 2.0, SapperFuseSecs = 3.0, SapperDamage = 50,
                    Priority = "Buildings in order: power, water, farm, comms, recovery, workshop, depot, hub, hq, barracks, garage, helipad, clinic, tower, camp. Plants 2.0 s stationary, charge 3.0 s, moves to next. Charge is cancelled if the sapper dies before planting completes." },
                new RaiderDef { Key = "column", Name = "Assault Column", Hp = 240, Speed = 1.4, Dmg = 11, Interval = 0.6, Range = 8.0,
                    BudgetCost = 5, CarryCap = 24, SiphonRate = 5.0,
                    Priority = "HQ -> Depot -> cache -> Camp -> nearest built building." }
            };

            public const double SQUAD_UNIT_LEASH = 9.0;
            public const double SIPHON_RANGE = 2.0, SIPHON_TIMEOUT = 8.0;
            public const double SPAWN_OFFSET = 2.0;
            public const double REPATH_SECS = 1.5;
            public const double SIDESTEP_BLOCKED_SECS = 0.3, SIDESTEP_SECS = 0.6;
            public const double PLANT_RANGE = 1.6;
            public const double ESCAPE_RANGE = 2.0;
            public const double HARDENED_DEPOT_SIPHON_MULT = 0.5;   // tech hardened_depots

            public static RaiderDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Raid (local raid director; GDD 5.6)
        public static class Raid
        {
            public const double P_CONTROL_DIV = 25.0;
            public const double RAID_INTERVAL_BASE = 200.0, RAID_INTERVAL_P = 4.0, RAID_INTERVAL_MIN = 85.0, RAID_INTERVAL_MAX = 200.0;
            public const double WAVE_B_BASE = 1.0, WAVE_B_P = 0.25, WAVE_B_THREAT = 0.05, WAVE_B_THREAT_DIV = 20.0;
            public const double WAVE_B_MIN = 1.0, WAVE_B_CAP = 14.0;
            public const double WAVE_ASSAULT_MOD = 1.6, WAVE_ASSAULT_CAP = 18.0;
            public const int ASSAULT_EVERY = 4, ASSAULT_MIN_WAVE = 4;
            public const double ASSAULT_THREAT = 70.0;
            public const int COLUMN_CAP_BASE = 1, COLUMN_CAP_ASSAULT = 2;
            public const double COLUMN_MIN_B = 5.0, COLUMN_THREAT_MIN = 55.0, COLUMN_THREAT_MIN_B = 11.0;
            public const double TECHNICAL_MIN_B = 2.0, TECHNICAL_THREAT_MIN = 40.0, TECHNICAL_THREAT_BONUS = 6.0;
            public const double SAPPER_MIN_B = 2.0, SAPPER_MIN_P = 8.0;
            public const int ALIVE_CAP = 40, CAP_SQUADS = 10, CAP_TECHNICALS = 4, CAP_SAPPERS = 3;
            public const double WEIGHT_SQUAD = 30.0, WEIGHT_TECHNICAL = 14.0, WEIGHT_TECHNICAL_THREAT = 6.0, WEIGHT_SAPPER = 8.0, WEIGHT_COLUMN = 6.0;
            public const int GATE_COUNT = 4;
            public const double TELEGRAPH_COMMS = 30.0, TELEGRAPH_DRONE = 45.0;
            public const double WAVE_REPELLED_CAPACITY = 0.4;
            public const int SPAWN_SCAN_RINGS = 8;
        }

        // ================================================================ Balance.Zam (GDD 6.2)
        public static class Zam
        {
            // GP weights in unit-kind order (eng, sec, med, trk, apc, ifv, rig, drone, hel)
            public static readonly double[] GP_WEIGHTS = new double[] { 4, 8, 2, 1, 10, 16, 3, 2, 8 };
            public const double GP_TOWER = 3, GP_HQ = 2, GP_COMMS = 1;
            public const double GP_NAT_GUARD = 0.10, GP_UNIFIED = 0.10, GP_STAB_FORCE = 0.10;
            public const double GP_AMMO_ZERO_MULT = 0.5;
            public static readonly string[] POSTURE_NAMES = new string[] { "Balanced", "Fortified", "Recovery" };
            public static readonly double[] POSTURE_GP = new double[] { 1.0, 1.30, 0.80 };
            public static readonly double[] POSTURE_PROD = new double[] { 1.0, 0.85, 1.20 };
            public const double FORTIFIED_FUEL = 2.0, FORTIFIED_RP = 0.92;
            public const double RP_BASE = 8, RP_ZONE_VALUE = 0.15, RP_THREAT = 0.30, RP_T = 2.5;
            public const double RP_SECURITY_PACT = 0.90, RP_NAT_GUARD = 0.92;
            public const double ZONE_VALUE_BUILDING = 5.0, ZONE_VALUE_SITE = 3.0;
            public const double RP_PROXY_MULT = 2.2, RP_PROXY_MULT_SECURITY_PACT = 1.8;
            public const double ZAM_AMMO_UPKEEP = 0.15;
            public const double ZAM_HELD_INT = 1.0, ZAM_PRESSED_INT = 0.6, ZAM_OVERRUN_INT = 0.6, ZAM_OVERRUN_STRONG = 0.3;
            public const double ZAM_PRESSED_DAMAGE_INT = 0.8;
            public const double ZAM_DAMAGE = 0.25;
            public const double ZAM_SIPHON = 0.15;
            public const double ZAM_REPAIR_HP = 3.0, ZAM_REPAIR_MATS_PER_HP = 0.5, ZAM_REPAIR_MATS_FLOOR = 20.0;
            public const double ZAM_REBUILD_SECS = 360.0;
            // outcomes
            public const double ZAM_HELD_THREAT = -2.0;
            public const double ZAM_PRESSED_THREAT = 1.0, ZAM_PRESSED_CONTROL = -0.8, ZAM_PRESSED_STAB = -0.6;
            public const double ZAM_PRESSED_AMMO = -6.0, ZAM_PRESSED_FUEL = -2.0;
            public const double ZAM_PRESSED_STAB_TERM = -0.50;
            public const double ZAM_OVERRUN_CONTROL = -2.5, ZAM_OVERRUN_STAB = -1.5, ZAM_OVERRUN_THREAT = 4.0;
            public const double ZAM_OVERRUN_STAB_TERM = -1.00;
            public const double ZAM_HELD_RAID_TERM = 0.0;
            public static readonly int[] ZAM_OVERRUN_SIPHON_KEYS = new int[] { 3, 0, 4, 5, 6 };   // mats, food, fuel, ammo, parts
            // garrison unit loss priority: trk > eng > med > rig > drone > apc > hel > ifv > sec
            public static readonly string[] ZAM_UNIT_LOSS_ORDER = new string[] { "trk", "eng", "med", "rig", "drone", "apc", "hel", "ifv", "sec" };
            // delegated rebuild order (C9); camp is never rebuilt
            public static readonly string[] ZAM_REBUILD_ORDER = new string[]
            {
                "hq", "depot", "hub", "comms", "power", "water", "farm", "workshop", "recovery", "tower", "garage", "helipad", "barracks", "clinic", "natcap"
            };

            public static double PostureGp(string posture)
            {
                if (posture == "Fortified") return POSTURE_GP[1];
                if (posture == "Recovery") return POSTURE_GP[2];
                return POSTURE_GP[0];
            }

            public static double PostureProd(string posture)
            {
                if (posture == "Fortified") return POSTURE_PROD[1];
                if (posture == "Recovery") return POSTURE_PROD[2];
                return POSTURE_PROD[0];
            }
        }

        // ================================================================ Balance.Regional (GDD 6.1, 6.4-6.6)
        public static class Regional
        {
            public const int EDGE_COUNT = 8;
            public static readonly int[][] EDGE_ENDPOINTS = new int[][]
            {
                new int[] { 0, 1 }, new int[] { 0, 2 }, new int[] { 0, 3 }, new int[] { 0, 4 },
                new int[] { 1, 2 }, new int[] { 2, 3 }, new int[] { 3, 4 }, new int[] { 4, 1 }
            };
            public const double EDGE_SPOKE_EXPOSURE = 0.07, EDGE_RING_EXPOSURE = 0.11;
            public static readonly double[] EDGE_EXPOSURES = new double[] { 0.07, 0.07, 0.07, 0.07, 0.11, 0.11, 0.11, 0.11 };
            public const double P_EDGE_BASE = 0.25, P_EDGE_SLOPE = 0.75, P_EDGE_CAP = 0.60;
            public const double MOD_NIGHT = 1.25, MOD_RECON = 0.6, MOD_AIR = 0.4, MOD_FORT = 0.8, MOD_DETER = 0.5;
            public const double DETER_RATIO = 1.5;
            public const double A_BASE = 13, A_INT = 0.22, A_T = 3, A_S = 2, A_NIGHT = 2, A_FORT = -3, AIR_A_MULT = 0.7;
            public const double E_ESCORT = 18, E_ESCORT_COMMAND_BONUS = 4, E_PATROLS = 6, E_RECON = 6, E_AIR_COVER = 14;
            public const double OUTCOME_REPELLED = 1.0, OUTCOME_COSTLY = 0.6, OUTCOME_OVERRUN_ESCORT = 0.3;
            public const double COSTLY_CARGO_LOSS = 0.25;
            public const double COSTLY_ESCORT_HP_LOSS = 0.30, OVERRUN_ESCORT_HP_FRAC = 0.25;
            public const double OVERRUN_INT = 6, REPELLED_INT = -4, COSTLY_INT = -1;
            public const double REPELLED_CAPACITY = 0.5;
            public const double AMBUSH_RESOLVE_FRAC = 0.5;
            public const double TRANSIT_RETURN_MULT = 0.5;
            public const int HUB_ADJACENT_EDGES = 3;
            public const int CONVOY_SLOTS_BASE = 2, CONVOY_SLOTS_CAP = 6;
            public const int CONVOY_SLOTS_CONVOY_DOCTRINE = 1, CONVOY_SLOTS_HUB_EXPANSION = 1, CONVOY_SLOTS_JOINT_LOGISTICS = 1;
            public const int CONVOY_SLOTS_SECURED_THRESHOLD = 3, CONVOY_SLOTS_EXTRA_PER = 2;
            public const int MOTOR_POOL_CAP = 12, CONVOY_QUEUE_CAP = 6;
            public const int CONVOY_TRANSPORTS_MIN = 1, CONVOY_TRANSPORTS_MAX = 3, CONVOY_ESCORTS_MAX = 3;
            public const double CONVOY_MIN_CARGO = 1.0;
            // auto-supply
            public const double AUTO_SUPPLY_PERIOD = 20.0;
            public const int AUTO_SUPPLY_MAX_DISPATCH = 2;
            public const double AUTO_SUPPLY_RESERVE = 25.0;
            public const double AUTO_SUPPLY_FOOD_MIN = 20.0, AUTO_SUPPLY_WATER_MIN = 20.0;
            public const int AUTO_SUPPLY_DAYS = 3;
            public const double AUTO_SUPPLY_AMMO_GP_MULT = 0.15, AUTO_SUPPLY_AMMO_DAYS = 2.0, AUTO_SUPPLY_AMMO_FLAT = 10.0;
            public const double AUTO_SUPPLY_MED = 5.0, AUTO_SUPPLY_FUEL = 8.0, AUTO_SUPPLY_MATS = 10.0, AUTO_SUPPLY_PARTS = 6.0;
            public const double AUTO_SUPPLY_MIN_DEFICIT = 12.0;
            public const double AUTO_SUPPLY_ESCORT_RISK_MIN = 0.08, AUTO_SUPPLY_ESCORT_RATIO = 0.9;
            public const int AUTO_SUPPLY_ESCORT_MAX = 3;
            public const double AUTO_SUPPLY_MIN_CARGO = 12.0, AUTO_SUPPLY_TRUCK_MAX = 40.0;
            // interdiction drift
            public const double INT_DRIFT_BASE = 0.55, INT_DRIFT_S = 0.20;
            public const double INT_DRIFT_PATROLS = -0.30, INT_DRIFT_FORT = -0.20;
            public const double INT_DRIFT_INTEL = -0.25, INT_DRIFT_INTEL_SPEND = 10.0;
            public const double INT_DRIFT_CONTROL = -0.20, INT_DRIFT_CONTROL_BASE = 70.0, INT_DRIFT_CONTROL_DIV = 10.0, INT_DRIFT_CONTROL_CAP = 3.0;
            public const double INT_DRIFT_SECURITY_PACT = -0.10;
            // intel & route recon
            public const double RECON_COST = 15.0, RECON_COST_ROUTE_PLANNING = 8.0;
            public const double RECON_SECS = 360.0, RECON_SECS_ROUTE_PLANNING = 540.0;
            public const double RECON_EXACT_INTEL = 20.0, RECON_EXACT_INTEL_ROUTE_PLANNING = 10.0;
            public const double INTEL_CAP = 100.0;
            // corridor fortification
            public const double FORT_EXPOSURE_MULT = 0.8;
            public const double FORT_A_DELTA = -3.0;
            public const double FORT_DRIFT = -0.20;

            public static double EdgeExposure(int edge)
            {
                if (edge < 0 || edge >= EDGE_EXPOSURES.Length) return 0.0;
                return EDGE_EXPOSURES[edge];
            }

            public static int[] EdgeEndpoints(int edge)
            {
                if (edge < 0 || edge >= EDGE_ENDPOINTS.Length) return new int[] { -1, -1 };
                return EDGE_ENDPOINTS[edge];
            }
        }

        // ================================================================ Balance.Convoys (GDD 6.5)
        public static class Convoys
        {
            public static readonly ConvoyUnitDef[] All = new ConvoyUnitDef[]
            {
                new ConvoyUnitDef { Key = "truck", Name = "Convoy Truck", Role = "road transport", Cargo = 40, SecsPerEdge = 45, FuelPerEdge = 2,
                    Hp = 80, EscortPower = 0, Cost = new double[] { 0, 0, 0, 12, 0, 0, 3, 1 }, BuildSecs = 10, PrereqTech = "" },
                new ConvoyUnitDef { Key = "heavy_truck", Name = "Heavy Truck", Role = "road transport", Cargo = 80, SecsPerEdge = 60, FuelPerEdge = 4,
                    Hp = 120, EscortPower = 0, Cost = new double[] { 0, 0, 0, 22, 0, 0, 6, 2 }, BuildSecs = 16, PrereqTech = "convoy_doctrine" },
                new ConvoyUnitDef { Key = "airlift", Name = "Transport Helicopter", Role = "air transport", Cargo = 24, SecsPerEdge = 20, FuelPerEdge = 6,
                    Hp = 110, EscortPower = 0, Cost = new double[] { 0, 0, 0, 24, 0, 0, 12, 2 }, BuildSecs = 18, PrereqTech = "air_bridge" },
                new ConvoyUnitDef { Key = "escort_apc", Name = "APC Escort", Role = "escort", Cargo = 0, SecsPerEdge = 0, FuelPerEdge = 2,
                    Hp = 160, EscortPower = 18, Cost = new double[] { 0, 0, 0, 20, 0, 0, 6, 2 }, BuildSecs = 14, PrereqTech = "escort_command" }
            };
            public const double AIRLIFT_LEG_SECS = 20.0;

            public static ConvoyUnitDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Techs (GDD 6.7, 7.6, 8.2; T1 costs frozen in R6a-1)
        public static class Techs
        {
            public const int TIER1_COUNT = 6, TIER2_COUNT = 7, TIER3_COUNT = 7, TIER4_COUNT = 4, TIER5_COUNT = 3, TOTAL = 27;

            public static readonly TechDef[] All = new TechDef[]
            {
                // ---- T1 (6): costs are not pinned by GDD v1.0; frozen here against the 15.3 bot thresholds
                new TechDef { Key = "field_engineering", Name = "Field Engineering", Tier = 1,
                    Cost = new double[] { 0, 0, 0, 28, 0, 0, 14, 0 }, Secs = 45,
                    Effect = "Build, recover, restore and craft work x1.25." },
                new TechDef { Key = "water_purification", Name = "Water Purification", Tier = 1,
                    Cost = new double[] { 0, 0, 0, 24, 0, 0, 12, 0 }, Secs = 40,
                    Effect = "Water Reclaimer output x1.3; civil water need x0.85; rainfall event +4 water." },
                new TechDef { Key = "field_medicine", Name = "Field Medicine", Tier = 1,
                    Cost = new double[] { 0, 0, 4, 18, 0, 0, 12, 0 }, Secs = 45,
                    Effect = "Clinic output x4/3; medic heal x1.5; hazard damage x0.7." },
                new TechDef { Key = "garrison_doctrine", Name = "Garrison Doctrine", Tier = 1,
                    Cost = new double[] { 0, 0, 0, 0, 0, 12, 16, 0 }, Secs = 50,
                    Effect = "Tower +25 % dmg & +1.0 range; SEC +20 % dmg vs raiders." },
                new TechDef { Key = "combined_arms", Name = "Combined Arms", Tier = 1,
                    Cost = new double[] { 0, 0, 0, 30, 8, 0, 20, 0 }, Secs = 60,
                    Effect = "Unlocks IFV; APC and IFV +15 % dmg." },
                new TechDef { Key = "air_logistics", Name = "Air Logistics", Tier = 1,
                    Cost = new double[] { 0, 0, 0, 26, 10, 0, 20, 0 }, Secs = 60,
                    Effect = "Unlocks Utility Helicopter; HEL carry 24, speed x1.1." },

                // ---- T2 (7)
                new TechDef { Key = "regional_net", Name = "Regional Command Net", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 20, 10, 0, 20, 0 }, Secs = 90,
                    PrereqText = "A built, powered Comms & Radar in a Secured zone",
                    Effect = "Opens regional command: hub building, region board actions, expeditions, TF ops, combine." },
                new TechDef { Key = "convoy_doctrine", Name = "Convoy Doctrine", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 20, 8, 0, 16, 0 }, Secs = 60, PrereqTech = "regional_net", PrereqText = "regional_net",
                    Effect = "Unlocks Heavy Truck; +1 convoy slot." },
                new TechDef { Key = "route_planning", Name = "Route Planning Centre", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 0, 8, 0, 14, 0 }, Secs = 60, PrereqTech = "regional_net", PrereqText = "regional_net",
                    Effect = "Route Recon costs 8 intel & lasts 540 s; auto-route uses live risk optimum; exact A shown at intel >= 10." },
                new TechDef { Key = "escort_command", Name = "Escort Command", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 0, 0, 10, 14, 0 }, Secs = 60, PrereqTech = "regional_net", PrereqText = "regional_net",
                    Effect = "Unlocks APC Escort; each escort +4 power (18 -> 22)." },
                new TechDef { Key = "corridor_patrols", Name = "Corridor Patrols", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 0, 10, 10, 18, 0 }, Secs = 90, PrereqTech = "convoy_doctrine", PrereqText = "convoy_doctrine",
                    Effect = "+6 E on hub-adjacent edges; interdiction drift -0.30/day; unlocks corridor_fortification." },
                new TechDef { Key = "air_bridge", Name = "Air Bridge", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 0, 10, 0, 18, 0 }, Secs = 90, PrereqTech = "air_logistics", PrereqText = "air_logistics (T1)",
                    Effect = "Unlocks Transport Helicopter & airlift convoys." },
                new TechDef { Key = "hardened_depots", Name = "Hardened Depots", Tier = 2,
                    Cost = new double[] { 0, 0, 0, 30, 0, 0, 12, 0 }, Secs = 60, PrereqTech = "regional_net", PrereqText = "regional_net",
                    Effect = "Depot/HQ/Camp/cache siphon rate x0.5; each Depot goods cap +50." },

                // ---- T3 (7)
                new TechDef { Key = "national_authority", Name = "National Command Authority", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 40, 15, 0, 30, 0 }, Secs = 180, PrereqLevel = 1, PrereqText = "L >= 1",
                    Effect = "Unlocks country board, National Command Post, national stockpile, National Freight, cyber layer, national projects." },
                new TechDef { Key = "cyber_command", Name = "Cyber Command", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 0, 10, 0, 30, 0 }, Secs = 120, PrereqTech = "national_authority", PrereqText = "national_authority",
                    Effect = "+15 cyber defence; unlocks Cyber Teams & Trace & Counter." },
                new TechDef { Key = "signal_corps", Name = "Signal Corps", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 0, 12, 0, 24, 0 }, Secs = 120, PrereqTech = "national_authority", PrereqText = "national_authority",
                    Effect = "30 s telegraph & +0.40 detection for cyber; auto-verifies orders; blackout duration x0.6; +8 cyber defence; enables Orbital fallback (Ground Relay Fallback)." },
                new TechDef { Key = "rapid_response_wing", Name = "Rapid Response Wing", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 20, 15, 0, 24, 0 }, Secs = 150, PrereqTech = "national_authority", PrereqText = "national_authority",
                    Effect = "Unlocks RRG & Strategic Recon Flight." },
                new TechDef { Key = "grid_isolation", Name = "Grid Isolation", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 20, 0, 0, 22, 0 }, Secs = 120, PrereqTech = "national_authority", PrereqText = "national_authority",
                    Effect = "Grid shutdown: duration x0.5, supply x0.75 instead of x0.5 (and auto-revealed)." },
                new TechDef { Key = "frequency_hopping", Name = "Frequency Hopping", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 0, 8, 0, 22, 0 }, Secs = 120, PrereqTech = "national_authority", PrereqText = "national_authority",
                    Effect = "Drone jamming: duration x0.5, no HEL speed penalty, Comms warning kept." },
                new TechDef { Key = "civic_comms", Name = "Civic Comms", Tier = 3,
                    Cost = new double[] { 0, 0, 0, 0, 8, 0, 20, 0 }, Secs = 120, PrereqTech = "national_authority", PrereqText = "national_authority",
                    Effect = "Misinformation totals x0.5; coup attempt losses x0.5; Emergency Broadcast cooldown 30 s." },

                // ---- T4 (4)
                new TechDef { Key = "continental_charter", Name = "Continental Command Charter", Tier = 4,
                    Cost = new double[] { 0, 0, 0, 80, 30, 0, 60, 0 }, Secs = 240, PrereqLevel = 2, PrereqText = "L >= 2",
                    Effect = "Unlocks continent board, coalition projects, JTF Offensive, combine_continent." },
                new TechDef { Key = "joint_logistics", Name = "Joint Logistics", Tier = 4,
                    Cost = new double[] { 0, 0, 0, 0, 25, 0, 50, 0 }, Secs = 180, PrereqLevel = 2, PrereqText = "L >= 2",
                    Effect = "National Freight & Global Lift time x0.7, fuel x0.75; +1 convoy slot per hub; TF_CAP +1." },
                new TechDef { Key = "joint_task_force", Name = "Joint Task Force", Tier = 4,
                    Cost = new double[] { 0, 0, 0, 0, 20, 30, 50, 0 }, Secs = 180, PrereqLevel = 2, PrereqText = "L >= 2",
                    Effect = "RRG +1 charge per country; RRG cooldown -30 s." },
                new TechDef { Key = "security_pact", Name = "Security Pact Framework", Tier = 4,
                    Cost = new double[] { 0, 0, 0, 0, 30, 0, 60, 0 }, Secs = 240, PrereqTech = "continental_charter", PrereqText = "continental_charter",
                    Effect = "Proxy offensives telegraphed +40 s; Delegated RP x0.90; proxy major-assault budget x0.8; interdiction drift -0.10/day." },

                // ---- T5 (3)
                new TechDef { Key = "global_mandate", Name = "Global Recovery Mandate", Tier = 5,
                    Cost = new double[] { 0, 0, 0, 100, 40, 0, 80, 0 }, Secs = 300, PrereqLevel = 3, PrereqText = "L >= 3",
                    Effect = "Unlocks globe, Global Reserve & Lift, global projects, Operation Still Water, combine_globe." },
                new TechDef { Key = "global_early_warning", Name = "Global Early Warning", Tier = 5,
                    Cost = new double[] { 0, 0, 0, 0, 30, 0, 70, 0 }, Secs = 240, PrereqTech = "global_mandate", PrereqText = "global_mandate",
                    Effect = "All global attacks telegraphed +40 s (cap 90 s); coup attempts telegraphed 60 s; ambush power A always shown exactly." },
                new TechDef { Key = "unified_command", Name = "Unified Command", Tier = 5,
                    Cost = new double[] { 0, 0, 0, 0, 40, 0, 80, 0 }, Secs = 240, PrereqTech = "global_mandate", PrereqText = "global_mandate",
                    Effect = "TF_CAP +1; RRG +1 charge per country; Delegated GP x1.10 in all zones; proxy major-assault budgets (both kinds) x0.75." }
            };

            public static TechDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Projects (GDD 6.3, 7.2, 8.2)
        public static class Projects
        {
            public const int REGIONAL_COUNT = 4, NATIONAL_COUNT = 8, CONTINENTAL_COUNT = 3, GLOBAL_COUNT = 2, TOTAL = 17;

            public static readonly ProjectDef[] All = new ProjectDef[]
            {
                // ---- Regional (4)
                new ProjectDef { Key = "biofuel_refinery", Name = "Biofuel Refinery", Scope = "region",
                    Cost = new double[] { 0, 0, 0, 60, 0, 0, 20, 0 }, Secs = 180, PrereqText = "combined",
                    Effect = "+12 fuel/day into the hub zone stock." },
                new ProjectDef { Key = "hub_expansion", Name = "Hub Expansion", Scope = "region",
                    Cost = new double[] { 0, 0, 0, 50, 0, 0, 20, 0 }, Secs = 120, PrereqText = "combined; once", Once = true,
                    Effect = "Hub goods cap +250; +1 convoy slot." },
                new ProjectDef { Key = "corridor_fortification", Name = "Hub Corridor Fortification", Scope = "region",
                    Cost = new double[] { 0, 0, 0, 40, 0, 20, 15, 0 }, Secs = 120, PrereqTech = "corridor_patrols", PrereqText = "combined + tech corridor_patrols",
                    Effect = "Hub-adjacent edges: exposure x0.8 and ambush power -3; interdiction drift -0.20/day." },
                new ProjectDef { Key = "regional_arsenal", Name = "Regional Arsenal", Scope = "region",
                    Cost = new double[] { 0, 0, 0, 50, 0, 0, 25, 0 }, Secs = 150, PrereqText = "combined",
                    Effect = "+6 ammo/day into the hub zone stock." },

                // ---- National (8)
                new ProjectDef { Key = "nat_refinery", Name = "National Refinery Restart", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 60, 0, 0, 20, 0 }, Secs = 360, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "+10 fuel/day into the capital stock." },
                new ProjectDef { Key = "nat_pharma", Name = "Pharmaceutical Plant", Scope = "country",
                    Cost = new double[] { 0, 0, 5, 50, 0, 0, 30, 0 }, Secs = 360, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "+6 med/day into the capital stock." },
                new ProjectDef { Key = "nat_arsenal", Name = "National Arsenal Line", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 70, 0, 0, 30, 0 }, Secs = 360, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "+12 ammo/day into the capital stock." },
                new ProjectDef { Key = "nat_rail", Name = "Rail & Airlift Command", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 60, 10, 0, 35, 0 }, Secs = 270, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "National Freight & Global Lift time x0.7 and fuel x0.75 (global effect)." },
                new ProjectDef { Key = "nat_guard", Name = "National Guard Mobilisation", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 50, 0, 30, 15, 0 }, Secs = 120, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "Delegated zones in this country: GP x1.10, RP x0.92 (stops if capital zone loses natcap)." },
                new ProjectDef { Key = "nat_deterrent", Name = "Strategic Deterrent Posture", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 80, 30, 0, 50, 0 }, Secs = 360, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "Deterrence +1 (global, counted while the country is combined); unlocks Counterforce Strike at the WMD ultimatum." },
                new ProjectDef { Key = "nat_ledger", Name = "Hardened Ledger & Backup Nodes", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 40, 0, 0, 40, 0 }, Secs = 180, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "Cyber defence +10; ledger skim total x0.5 and auto-detected when 50 % siphoned." },
                new ProjectDef { Key = "nat_microgrid", Name = "Decentralised Microgrids", Scope = "country",
                    Cost = new double[] { 0, 0, 0, 50, 0, 0, 30, 0 }, Secs = 180, PrereqBuilding = "natcap", PrereqText = "natcap",
                    Effect = "Under grid_shutdown: supply x0.75 instead of x0.5; Stability extra term removed." },

                // ---- Continental (3)
                new ProjectDef { Key = "cont_airlift", Name = "Continental Airlift Command", Scope = "continent",
                    Cost = new double[] { 0, 0, 0, 80, 20, 0, 40, 0 }, Secs = 360, PrereqText = "combined continent",
                    Effect = "National Freight & Global Lift involving member countries: time x0.7, fuel x0.75." },
                new ProjectDef { Key = "cont_deterrent", Name = "Continental Deterrent Shield", Scope = "continent",
                    Cost = new double[] { 0, 0, 0, 60, 0, 0, 40, 0 }, Secs = 360, PrereqText = "combined continent",
                    Effect = "Deterrence +1 (counted while any combined continent has it); blockades on member countries telegraphed 60 s ahead." },
                new ProjectDef { Key = "cont_relief", Name = "Continental Relief Corps", Scope = "continent",
                    Cost = new double[] { 0, 0, 0, 60, 0, 0, 30, 0 }, Secs = 270, PrereqText = "combined continent",
                    Effect = "Member zones: Stability daily delta +0.15; pop shortage loss x0.98 -> x0.99 per day (halved)." },

                // ---- Global (2)
                new ProjectDef { Key = "glob_surge", Name = "Global Reconstruction Surge", Scope = "globe",
                    Cost = new double[] { 60, 0, 20, 60, 0, 0, 40, 0 }, Secs = 540,
                    Effect = "On completion: every zone stability +4.0 (clamp 100); unentered/locked baseline stability 20 -> 24; every zone pop +5 %." },
                new ProjectDef { Key = "glob_stability_force", Name = "Global Stability Force", Scope = "globe",
                    Cost = new double[] { 0, 0, 0, 80, 0, 0, 40, 30 }, Secs = 540,
                    Effect = "Deterrence +1; RRG cooldown -30 s in all countries; Delegated GP x1.10 in all zones." }
            };

            public static ProjectDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Cyber (GDD 7.4, 7.5)
        public static class Cyber
        {
            public static readonly CyberDef[] All = new CyberDef[]
            {
                new CyberDef { Key = "blackout", Name = "Comms Blackout", BaseDur = 150, RegionScope = true, Hidden = false, Scope = "region",
                    CounterKey = "reroute_relay", CounterLabel = "REROUTE VIA RELAY",
                    CounterCost = new double[] { 0, 0, 0, 0, 0, 0, 6, 0 }, CounterSecs = 30, CounterCooldown = 0,
                    Passive = "signal_corps: dur x0.6",
                    Effect = "Target region: strategic data hidden; auto-supply paused; Route Recon & drone recon unavailable; RRG air cover unusable; Auto-Haul disabled in Direct zones." },
                new CyberDef { Key = "stock_spoof", Name = "Ledger Skim", BaseDur = 120, RegionScope = false, Hidden = true, Scope = "pool",
                    CounterKey = "audit_stock", CounterLabel = "AUDIT STOCK", CounterCost = new double[8], CounterSecs = 0, CounterCooldown = 90,
                    Passive = "nat_ledger: total x0.5; auto-revealed at 50 % siphoned",
                    Effect = "Target pool: at onset K = largest stock key, total = min(60, floor(0.12 x stock[K])); drains total/dur per s; HUD shows real + remaining_siphon." },
                new CyberDef { Key = "order_spoof", Name = "Ghost Orders", BaseDur = 180, RegionScope = false, Hidden = true, Scope = "country",
                    CounterKey = "stand_down", CounterLabel = "STAND DOWN AUTO-LOGISTICS", CounterCost = new double[8], CounterSecs = 0, CounterCooldown = 0,
                    Passive = "signal_corps: all orders auto-verified",
                    Effect = "Country: freight orders created & auto-supply dispatches during the attack are unverified; spoof roll at dispatch. VERIFY ALL parts 4." },
                new CyberDef { Key = "grid_shutdown", Name = "Grid Blackout", BaseDur = 120, RegionScope = true, Hidden = false, Scope = "region",
                    CounterKey = "isolate_grid", CounterLabel = "ISOLATE GRID",
                    CounterCost = new double[] { 0, 0, 0, 0, 8, 0, 0, 0 }, CounterSecs = 20, CounterCooldown = 0,
                    Passive = "grid_isolation: dur x0.5, supply x0.75, auto-revealed; nat_microgrid: supply x0.75, no Stability term",
                    Effect = "Target region: every zone power supply x0.5; extra stability -0.20/day pro-rated per zone." },
                new CyberDef { Key = "drone_jam", Name = "Signal Jamming", BaseDur = 150, RegionScope = true, Hidden = false, Scope = "region",
                    CounterKey = "reboot_uplink", CounterLabel = "REBOOT UPLINK",
                    CounterCost = new double[] { 0, 0, 0, 0, 0, 0, 8, 0 }, CounterSecs = 30, CounterCooldown = 0,
                    Passive = "frequency_hopping: dur x0.5, no HEL penalty, Comms warning kept",
                    Effect = "Target region: DRONE units grounded; HEL speed x0.7; Comms early raid warning disabled; Strategic Recon Flight unavailable." },
                new CyberDef { Key = "misinfo", Name = "Disinformation", BaseDur = 180, RegionScope = false, Hidden = true, Scope = "country",
                    CounterKey = "emergency_broadcast", CounterLabel = "EMERGENCY BROADCAST",
                    CounterCost = new double[] { 0, 0, 0, 0, 6, 0, 2, 0 }, CounterSecs = 20, CounterCooldown = 60,
                    Passive = "civic_comms: totals x0.5; Emergency Broadcast cooldown 30 s",
                    Effect = "Country: every non-Locked zone stability -2.0 and control -1.5 pro-rated; phantom alert banner and toast while active." }
            };

            // Ordered key/weight tables per GDD 7.4 by rogue tier
            public static readonly string[] WEIGHT_KEYS_T01 = new string[] { "blackout", "stock_spoof", "misinfo", "order_spoof" };
            public static readonly double[] WEIGHTS_T01 = new double[] { 30, 25, 25, 20 };
            public static readonly string[] WEIGHT_KEYS_T2 = new string[] { "blackout", "stock_spoof", "misinfo", "order_spoof", "grid_shutdown", "drone_jam" };
            public static readonly double[] WEIGHTS_T2 = new double[] { 22, 20, 18, 16, 14, 10 };
            public static readonly string[] WEIGHT_KEYS_T3 = new string[] { "blackout", "stock_spoof", "order_spoof", "grid_shutdown", "drone_jam", "misinfo" };
            public static readonly double[] WEIGHTS_T3 = new double[] { 18, 18, 16, 18, 16, 14 };

            // gate & power
            public const double AP_BASE = 25, AP_THREAT = 0.5, AP_T = 5;
            public const double AP_MULTI_BASE = 35, AP_MULTI_T = 5;
            public const double P_SUCCESS_BASE = 0.20, P_SUCCESS_DIV = 130, P_SUCCESS_MIN = 0.05, P_SUCCESS_MAX = 0.90;
            public const double GATE_RESET_BASE = 260, GATE_RESET_THREAT = 2.5, GATE_RESET_T = 12;
            public const double GATE_RESET_MIN = 90, GATE_RESET_MAX = 260;
            public const double BLOCK_INTEL = 4, BLOCK_THREAT = -2, BLOCK_CAPACITY = 0.5;
            public const double TEAM_DUR_MULT = 0.85, PENDING_SECS = 30;
            // detection at onset (hidden kinds)
            public const double DETECT_BASE = 0.15, DETECT_CD_DIV = 150, DETECT_SIGNAL = 0.40, DETECT_PER_TEAM = 0.08;
            public const double DETECT_MIN = 0.10, DETECT_MAX = 0.95;
            // cyber defence formula (GDD 7.4)
            public const double DEF_BASE = 10, DEF_COMMS = 2, DEF_COMMS_CAP = 10, DEF_NODE = 2, DEF_NODE_CAP = 4;
            public const double DEF_CYBER_COMMAND = 15, DEF_SIGNAL_CORPS = 8, DEF_TEAM = 10, DEF_TEAM_CAP = 3;
            public const double DEF_NAT_LEDGER = 10, DEF_CAP = 100;
            // cyber_threat daily drift
            public const double THREAT_DRIFT_BASE = 0.50, THREAT_DRIFT_T = 0.35, THREAT_DRIFT_SECURED = 0.04;
            public const double THREAT_DRIFT_CYBER_COMMAND = -0.45, THREAT_DRIFT_TEAM = -0.15, THREAT_DRIFT_TEAM_CAP = 3;
            public const double THREAT_DRIFT_NAT_LEDGER = -0.30, THREAT_DRIFT_BLOCKED = -0.50;
            // per-kind numbers
            public const double SKIM_MAX = 60, SKIM_FRAC = 0.12, SKIM_NAT_LEDGER_MULT = 0.5, SKIM_AUTO_REVEAL_FRAC = 0.5;
            public const double AUDIT_RECOVER_FRAC = 0.5, AUDIT_INTEL = 6, AUDIT_THREAT = -2, AUDIT_CD = 90;
            public const double REROUTE_COST_PARTS = 6, REROUTE_SECS = 30;
            public const double ISOLATE_COST_FUEL = 8, ISOLATE_SECS = 20, GRID_ISOLATION_DUR_MULT = 0.5;
            public const double GRID_SUPPLY_MULT = 0.5, GRID_SUPPLY_MULT_SOFT = 0.75, GRID_STAB_EXTRA = -0.20;
            public const double REBOOT_COST_PARTS = 8, REBOOT_SECS = 30;
            public const double FREQ_HOPPING_DUR_MULT = 0.5, DRONE_JAM_HEL_SPEED = 0.7;
            public const double BROADCAST_COST_FUEL = 6, BROADCAST_COST_PARTS = 2, BROADCAST_SECS = 20, BROADCAST_STAB = 0.5;
            public const double BROADCAST_CD = 60, BROADCAST_CD_CIVIC = 30;
            public const double VERIFY_SECS = 5, VERIFY_ALL_PARTS = 4;
            public const double MISINFO_STAB_TOTAL = -2.0, MISINFO_CONTROL_TOTAL = -1.5, MISINFO_PHANTOM_SECS = 60;
            public const double CIVIC_COMMS_MISINFO_MULT = 0.5, CIVIC_COMMS_COUP_MULT = 0.5;
            public const double BLACKOUT_DUR_SIGNAL_CORPS = 0.6, SIGNAL_CORPS_DUR_MULT = 0.6;
            public const double SPOOF_CHANCE = 0.5, SPOOF_AUTO_INTERDICTION = 4.0;
            // Counter-Hack
            public const double COUNTERHACK_COST_PARTS = 10, COUNTERHACK_SECS = 20, COUNTERHACK_BASE = 0.5, COUNTERHACK_CD_DIV = 200, COUNTERHACK_CAPACITY = 3;
            // Cyber teams / RRG / Strategic Recon Flight (national capabilities; GDD 7.5)
            public const int TEAM_MAX = 3;
            public static readonly double[] TEAM_COST = new double[] { 0, 0, 0, 0, 0, 0, 10, 4 };
            public const double TEAM_SECS = 20, TEAM_DEF = 10, TEAM_DETECT = 0.08;
            public const double RRG_COOLDOWN = 120, RRG_COOLDOWN_BONUS = 30;
            public const int RRG_BASE_CHARGES = 1;
            public static readonly double[] RRG_COST = new double[] { 0, 0, 0, 0, 8, 10, 0, 0 };
            public const double RRG_STRIKE_DMG = 100, RRG_STRIKE_TARGETS = 6, RRG_BUFF = 0.20, RRG_BUFF_SECS = 60;
            public const double RRG_DELEGATED_GP = 15, RRG_AIR_COVER_SECS = 180;
            public const double RECON_FLIGHT_COST_FUEL = 6, RECON_FLIGHT_INTEL = 30, RECON_FLIGHT_SECS = 180;

            public static CyberDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.National (GDD 7.3, 7.5, 8.2)
        public static class National
        {
            // National Freight
            public const int FREIGHT_QUEUE_CAP = 6, FREIGHT_IN_TRANSIT_CAP = 2;
            public const double FREIGHT_BASE_SECS = 60, FREIGHT_SECS_PER_10 = 1.5, FREIGHT_CARGO_DIV = 10;
            public const double FREIGHT_FUEL_DIV = 25;
            public const double FREIGHT_TIME_RAIL = 0.7, FREIGHT_TIME_JOINT_LOGISTICS = 0.7, FREIGHT_TIME_BLOCKADE = 2.0;
            public const double FREIGHT_FUEL_RAIL = 0.75, FREIGHT_FUEL_JOINT_LOGISTICS = 0.75, FREIGHT_FUEL_BLOCKADE = 1.5;
            // Global Lift
            public const int LIFT_QUEUE_CAP = 6;
            public const double LIFT_BASE_SECS = 90, LIFT_SECS_PER_20 = 1.0, LIFT_CARGO_DIV = 20, LIFT_FUEL_DIV = 40;
            public const double LIFT_TIME_MOD = 0.7, LIFT_FUEL_MOD = 0.75;
            // Offensives
            public static readonly double[] JTF_COST = new double[] { 0, 0, 0, 0, 30, 60, 0, 15 };
            public const double JTF_SECS = 360, JTF_CAPACITY = 12, JTF_COOLDOWN = 180;   // cooldown 1 day = 180 sim-s
            public static readonly double[] STILL_WATER_COST = new double[] { 0, 0, 0, 0, 60, 120, 0, 40 };
            public const double STILL_WATER_SECS = 540, STILL_WATER_CAPACITY = 20;
            // Verification
            public const double VERIFY_SECS = 5, VERIFY_ALL_PARTS = 4;
        }

        // ================================================================ Balance.Global (GDD 8.3, 8.4)
        public static class Global
        {
            public static readonly GlobalAttackDef[] All = new GlobalAttackDef[]
            {
                new GlobalAttackDef { Key = "blockade", Name = "Trade Blockade", MinTier = 1, BaseTelegraph = 0,
                    Duration = 360, CounterKey = "break_blockade", CounterLabel = "BREAK BLOCKADE",
                    CounterCost = new double[] { 0, 0, 0, 0, 10, 15, 0, 0 }, CounterSecs = 60,
                    Effect = "Combined country: Lift paused; National Freight time x2 and fuel x1.5; all non-Locked zones stability -0.20/day. Duration 180 s if deterrence >= 1. Counter costs 1 RRG charge." },
                new GlobalAttackDef { Key = "proxy_offensive", Name = "Proxy Offensive", MinTier = 1, BaseTelegraph = 20, Duration = 0,
                    Effect = "Each target: Direct -> Major Assault wave (Bm); Delegated -> zam_rp_mult_next = 2.2 (x1.8 security_pact), max one pending." },
                new GlobalAttackDef { Key = "coup_attempt", Name = "Coup Attempt", MinTier = 2, BaseTelegraph = 0, Duration = 120,
                    CounterKey = "expose_network", CounterLabel = "EXPOSE NETWORK", CounterIntel = 25,
                    Effect = "Target zone over 120 s: control -15, stability -12 total (x0.5 civic_comms); after 120 s if control < 50 and zone was Secured -> Contested. Log: COUP ATTEMPT in <zone>!" },
                new GlobalAttackDef { Key = "economic_shock", Name = "Aid Diversion", MinTier = 2, BaseTelegraph = 0, Duration = 360,
                    CounterKey = "audit_corridors", CounterLabel = "AUDIT CORRIDORS",
                    CounterCost = new double[] { 0, 0, 0, 0, 0, 0, 10, 0 }, CounterSecs = 30,
                    Effect = "Combined country: each Freight arrival loses floor(0.15 x amt) per key (0.075 nat_ledger); non-Locked zones stability -0.25/day. Duration 180 s if deterrence >= 2." },
                new GlobalAttackDef { Key = "orbital_disruption", Name = "Orbital / Comms Disruption", MinTier = 3, BaseTelegraph = 0, Duration = 180,
                    CounterKey = "ground_relay_fallback", CounterLabel = "GROUND RELAY FALLBACK",
                    CounterCost = new double[] { 0, 0, 0, 0, 0, 0, 15, 0 }, CounterSecs = 30, RequiresTech = "signal_corps",
                    Effect = "Global: strategic overlays NO SIGNAL; auto-supply paused; recon unavailable; Lift paused; telegraphs frozen; RRG applies after 20 s. Duration x0.6 with signal_corps." },
                new GlobalAttackDef { Key = "multi_theatre", Name = "Coordinated Multi-Theatre Strikes", MinTier = 3, BaseTelegraph = 20, Duration = 0,
                    Effect = "2 continents (tie lowest index): (a) proxy offensive on lowest GP_est region-combined Secured/Contested zone; (b) immediate cyber attack in a combined country (AP 35 + 5T, skip if active); (c) interdiction +10 in every combined region." },
                new GlobalAttackDef { Key = "wmd_ultimatum", Name = "Strategic Ultimatum", MinTier = 4, BaseTelegraph = 0, Duration = 0,
                    Effect = "Fires immediately when escalation crosses >= 80 (cooldown 1,080 s). Modal title: DIRECTORATE STRATEGIC ULTIMATUM. Choices: Defy, Ceasefire, Counterforce Strike." }
            };

            // Escalation / tier / deterrence / capacity
            public const double ESC_BASE = 8, ESC_L = 15, ESC_GRI = 0.22, ESC_DET = 12;
            public const double ESC_MIN = 0, ESC_MAX = 100, ESC_DRIFT_UP = 1.2, ESC_DRIFT_DOWN = 3.0;
            public const double TIER_DIV = 20; public const int TIER_MAX = 4, DET_MAX = 3;
            public const double CAP_START = 100, CAP_MAX = 100, CAP_REGEN = 0.35, CAP_REGEN_DET = 0.15;
            // Capacity reductions (GDD 8.4)
            public const double CAP_REWARD_WAVE_REPELLED = 0.4, CAP_REWARD_AMBUSH_REPELLED = 0.5, CAP_REWARD_CYBER_BLOCKED = 0.5;
            public const double CAP_REWARD_COUNTERHACK = 3.0, CAP_REWARD_DEFY_BLUFF = 8.0, CAP_REWARD_COUNTERFORCE = 15.0;
            public const double CAP_REWARD_JTF = 12.0, CAP_REWARD_STILL_WATER = 20.0;
            // Global timer & telegraphs
            public const double GLOBAL_TIMER_BASE = 340, GLOBAL_TIMER_ESC = 2.5, GLOBAL_TIMER_MIN = 120, GLOBAL_TIMER_MAX = 340;
            public const double TELEGRAPH_CAP = 90, EARLY_WARNING_BONUS = 40, GLOBAL_KIND_REROLLS = 3;
            // Proxy major assault budget
            public const double BM_BASE = 10, BM_ESC = 0.25, BM_T = 2, BM_CAP = 24, BM_SECURITY_PACT = 0.8, BM_UNIFIED = 0.75;
            public const int BM_COLUMN_CAP = 2;
            // Kind weight tables by rogue tier (GDD 8.4); only kinds with MinTier <= T participate
            public static readonly string[] WEIGHT_KEYS_T1 = new string[] { "blockade", "proxy_offensive" };
            public static readonly double[] GLOBAL_WEIGHTS_T1 = new double[] { 40, 60 };
            public static readonly string[] WEIGHT_KEYS_T2 = new string[] { "blockade", "proxy_offensive", "coup_attempt", "economic_shock" };
            public static readonly double[] GLOBAL_WEIGHTS_T2 = new double[] { 25, 35, 20, 20 };
            public static readonly string[] WEIGHT_KEYS_T3 = new string[] { "blockade", "proxy_offensive", "coup_attempt", "economic_shock", "orbital_disruption", "multi_theatre" };
            public static readonly double[] GLOBAL_WEIGHTS_T3 = new double[] { 18, 25, 15, 14, 16, 12 };
            public static readonly string[] WEIGHT_KEYS_T4 = new string[] { "blockade", "proxy_offensive", "coup_attempt", "economic_shock", "orbital_disruption", "multi_theatre" };
            public static readonly double[] GLOBAL_WEIGHTS_T4 = new double[] { 15, 22, 12, 10, 15, 18 };
            // blockade
            public const double BLOCKADE_DURATION = 360, BLOCKADE_DURATION_DET1 = 180, BLOCKADE_TELEGRAPH_BONUS = 60;
            public const double BLOCKADE_STAB_PER_DAY = -0.20;
            public const double BLOCKADE_BREAK_FUEL = 10, BLOCKADE_BREAK_AMMO = 15, BLOCKADE_BREAK_SECS = 60;
            public const int BLOCKADE_BREAK_RRG = 1;
            // proxy offensive
            public const double PROXY_TG_BASE = 20, PROXY_TG_SECURITY_PACT = 40, PROXY_TG_EARLY_WARNING = 40;
            public const double PROXY_RP_MULT = 2.2, PROXY_RP_MULT_SECURITY_PACT = 1.8;
            // coup
            public const double COUP_TG_BASE = 0, COUP_TG_EXTRA = 60, COUP_CD_THRESHOLD = 40, COUP_DURATION = 120;
            public const double COUP_CONTROL_LOSS = 15, COUP_STABILITY_LOSS = 12, COUP_CONTEST_BELOW_CONTROL = 50;
            public const double COUP_EXPOSE_INTEL = 25;
            // economic shock
            public const double ECONOMIC_DURATION = 360, ECONOMIC_DURATION_DET2 = 180;
            public const double ECONOMIC_LOSS_FRAC = 0.15, ECONOMIC_LOSS_NAT_LEDGER = 0.075, ECONOMIC_STAB_PER_DAY = -0.25;
            public const double ECONOMIC_AUDIT_COST_PARTS = 10, ECONOMIC_AUDIT_SECS = 30;
            // orbital
            public const double ORBITAL_DURATION = 180, ORBITAL_DURATION_SIGNAL_CORPS_MULT = 0.6;
            public const double ORBITAL_FALLBACK_COST_PARTS = 15, ORBITAL_FALLBACK_SECS = 30, ORBITAL_RRG_DELAY = 20;
            // multi-theatre
            public const double MULTI_TG_BASE = 20, MULTI_TG_EARLY_WARNING = 40;
            public const double MULTI_CYBER_AP_BASE = 35, MULTI_CYBER_AP_T = 5, MULTI_INTERDICTION_ADD = 10;
            // WMD ultimatum
            public const string WMD_TITLE = "DIRECTORATE STRATEGIC ULTIMATUM";
            public const double WMD_DEFY_BLUFF_ESC = -25, WMD_DEFY_BLUFF_CAP = 8;
            public const double WMD_DEFY_STRIKE_CONTROL = 20, WMD_DEFY_STRIKE_STAB = 20, WMD_DEFY_STRIKE_STOCK_LOSS = 0.25, WMD_DEFY_STRIKE_ESC = -10;
            public const double WMD_CEASEFIRE_ESC = -20, WMD_CEASEFIRE_CEDE = 0.20, WMD_CEASEFIRE_CAP = 5, WMD_CEASEFIRE_PAUSE_SECS = 360;
            public const double WMD_COUNTERFORCE_ESC = 40, WMD_COUNTERFORCE_CAP = 15;
            public static readonly double[] WMD_COUNTERFORCE_COST = new double[] { 0, 0, 0, 0, 30, 50, 0, 0 };

            public static GlobalAttackDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Gri (GDD 9.1)
        public static class Gri
        {
            public const double GRI_W_TERRITORY = 0.30, GRI_W_STABILITY = 0.25, GRI_W_LOGISTICS = 0.20, GRI_W_INFRASTRUCTURE = 0.15, GRI_W_CONTAINMENT = 0.10;
            public const double GRI_LOGISTICS_BASE = 180, GRI_LOGISTICS_L = 180;
            public const double GRI_CONTAINMENT_CAP = 0.8, GRI_CONTAINMENT_ESC = 0.15;
            public const double GRI_VICTORY_MIN = 70, GRI_COLLAPSE_MAX = 10;
            public const int LOGISTICS_RING_DAYS = 3;
            public const int GRI_HISTORY_CAP = 40;
            public const int GRI_ROUND_DECIMALS = 1;
            public const double GRI_STATE_LOCKED = 0.0, GRI_STATE_UNENTERED = 0.0, GRI_STATE_EXPEDITION = 0.05, GRI_STATE_OPERATION = 0.10;
            public const double GRI_STATE_ACTIVE_NO_HQ = 0.10, GRI_STATE_ACTIVE_HQ = 0.35, GRI_STATE_SECURED = 1.00, GRI_STATE_CONTESTED = 0.25;
            public const double GRI_INFRA_KEY_SITE = 1.0, GRI_INFRA_STD_SITE = 0.25, GRI_INFRA_KEY_TOTAL = 4.0;
        }

        // ================================================================ Balance.Events (GDD 5.7)
        public static class Events
        {
            public const double EVENT_CHANCE = 0.22;
            public const int EVENT_KINDS = 6;

            public static readonly EventDef[] All = new EventDef[]
            {
                new EventDef { K = 0, Key = "volunteers", Title = "Volunteer Intake", Body = "Local volunteers offer to join the recovery.",
                    Choice0 = "Accept", Choice1 = "Decline",
                    Delta0 = new double[] { 0, 0, 0, 0, 0, 0, 0, 10 }, PopDelta0 = -60,
                    Effect0 = "pers +10, pop -60", Effect1 = "nothing" },
                new EventDef { K = 1, Key = "rainfall", Title = "Rainfall Catch", Body = "Rain is falling - collect it?",
                    Choice0 = "Collect", Choice1 = "Ignore",
                    Delta0 = new double[] { 0, 14, 0, 0, 0, 0, 0, 0 },
                    BonusTech = "water_purification", BonusResIdx = 1, BonusAmt = 4,
                    Effect0 = "water +14 (+4 more with water_purification)", Effect1 = "nothing" },
                new EventDef { K = 2, Key = "traders", Title = "Wandering Traders", Body = "Traders offer parts 4 + fuel 4 for mats 14.",
                    Choice0 = "Trade", Choice1 = "Decline",
                    Require0 = new double[] { 0, 0, 0, 14, 0, 0, 0, 0 },
                    Delta0 = new double[] { 0, 0, 0, -14, 4, 0, 4, 0 },
                    ShortLog0 = "Not enough materials to trade (need 14).",
                    Effect0 = "mats -14, parts +4, fuel +4 (needs mats >= 14)", Effect1 = "nothing" },
                new EventDef { K = 3, Key = "refugees", Title = "Refugees Seek Shelter", Body = "Families ask for 8 water and 6 food.",
                    Choice0 = "Share", Choice1 = "Decline",
                    Require0 = new double[] { 6, 8, 0, 0, 0, 0, 0, 0 },
                    Delta0 = new double[] { -6, -8, 0, 0, 0, 0, 0, 0 }, PopDelta0 = 150, StabDelta0 = 1.5,
                    ShortLog0 = "Not enough supplies to help.",
                    Effect0 = "water -8, food -6, stability +1.5, pop +150 (needs stock)", Effect1 = "nothing" },
                new EventDef { K = 4, Key = "sabotage_rumor", Title = "Sabotage Rumour", Body = "Informants name a Directorate cell near the depot. Fund arrests?",
                    Choice0 = "Fund arrests", Choice1 = "Ignore",
                    Require0 = new double[] { 0, 0, 0, 0, 4, 6, 0, 0 },
                    Delta0 = new double[] { 0, 0, 0, 0, -4, -6, 0, 0 }, StabDelta0 = 1.0, ThreatDelta0 = -3.0,
                    ShortLog0 = "Not enough fuel or ammo.",
                    StabDelta1 = -1.0, ThreatDelta1 = 2.0,
                    Effect0 = "fuel -4, ammo -6, stability +1.0, threat -3.0 (needs fuel >= 4 & ammo >= 6)", Effect1 = "stability -1.0, threat +2.0" },
                new EventDef { K = 5, Key = "medical_outreach", Title = "Medical Outreach", Body = "A relief NGO will run a clinic day if we supply it.",
                    Choice0 = "Supply", Choice1 = "Decline",
                    Require0 = new double[] { 4, 0, 2, 0, 0, 0, 0, 0 },
                    Delta0 = new double[] { -4, 0, -2, 0, 0, 0, 0, 0 }, PopDelta0 = 80, StabDelta0 = 1.5,
                    ShortLog0 = "Not enough food or medicine.",
                    Effect0 = "food -4, med -2, stability +1.5, pop +80 (needs food >= 4 & med >= 2)", Effect1 = "nothing" }
            };

            public static EventDef Get(int k)
            {
                if (k < 0 || k >= All.Length) return null;
                return All[k];
            }

            public static EventDef Get(string key)
            {
                for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
                return null;
            }
        }

        // ================================================================ Balance.Audio (GDD 13.6; Phase 6)
        public static class Audio
        {
            public const double VOL_MASTER = 0.8, VOL_SFX = 0.8, VOL_MUSIC = 0.6, VOL_AMBIENCE = 0.5;
            public static readonly string[] CLIP_NAMES = new string[]
            {
                "ui_hover", "ui_click", "ui_confirm", "ui_deny",
                "build_place", "build_complete",
                "recover_complete", "restore_complete",
                "haulpickup", "haul_deliver",
                "rifle_shot", "mg_shot", "autocannon_shot", "tower_shot", "heli_gun",
                "explosion_small", "explosion_building",
                "heli_loop", "truck_engine",
                "raid_klaxon", "raid_repelled", "raid_escape",
                "convoy_dispatch", "convoy_horn", "convoy_arrive",
                "ambush_alert", "ambush_repelled", "convoy_lost",
                "cyber_alarm", "cyber_countered", "counter_hack_ok",
                "global_alert", "blockade_break", "strike_impact",
                "tier_up", "victory_sting", "defeat_sting"
            };
        }

        // ================================================================ Balance.Refusals (GDD 17.3, TECH_SPEC 4.4 / C19)
        public static class Refusals
        {
            public const string NotEnoughResources = "Not enough resources.";
            public const string RequiresTechFmt = "Requires tech: {0}.";
            public const string RequiresBuiltFmt = "Requires built {0}.";
            public const string UniqueBuildingAlreadyExists = "Unique building already exists.";
            public const string AnotherHubExistsInRegion = "Another hub exists in this region.";
            public const string RequiresSecuredZone = "Requires a Secured zone.";
            public const string OutsideMap = "Outside the map.";
            public const string BlockedByWater = "Blocked by water.";
            public const string BlockedByCorePad = "Blocked by the core pad.";
            public const string BlockedByBuilding = "Blocked by a building.";
            public const string BlockedBySite = "Blocked by a site.";
            public const string UnitInTheWay = "A unit is in the way.";
            public const string NoAccessTile = "No access tile.";
            public const string NoPathToTheSite = "No path to the site.";
            public const string TrainingInProgress = "Training in progress.";
            public const string NoIdleEngineerTeam = "No idle engineer team.";
            public const string AlreadyRecovered = "Already recovered.";
            public const string AlreadyRestored = "Already restored.";
            public const string SiteNotRecoveredYet = "Site is not recovered yet.";
            public const string ResearchInProgress = "Research in progress.";
            public const string NotEnoughIntel = "Not enough intel.";
            public const string ReconUnavailable = "Recon unavailable (jammed/blackout).";
            public const string NoFreeConvoySlot = "No free convoy slot.";
            public const string DestinationHasNoDepot = "Destination has no Depot.";
            public const string ConvoyOrderQueueFull = "Convoy order queue full (6).";
            public const string NoFreeTaskForceSlot = "No free task force slot.";
            public const string TargetZoneNotReachable = "Target zone is not reachable.";
            public const string PackageShortFmt = "Package short: {0} {1}/{2}.";
            public const string NoNationalCommandPost = "No National Command Post.";
            public const string FreightNeedsHubZone = "Freight needs a hub zone.";
            public const string FreightOrderQueueFull = "Freight order queue full (6).";
            public const string LiftPaused = "Lift paused (blockade/orbital disruption).";
            public const string LiftQueueFull = "Lift queue full (6).";
            public const string NotEnoughRRGCharges = "Not enough RRG charges.";
            public const string NoRRGChargeAvailable = "No RRG charge available.";
            public const string RrgRechargingFmt = "RRG recharging ({0} s).";
            public const string CannotAffordCounter = "Cannot afford counter.";
            public const string CombineDeniedZonesFmt = "Combine denied: need 3 contiguous Secured zones ({0}/3).";
            public const string CombineDeniedHub = "Combine denied: build a Regional Hub.";
            public const string CombineDeniedRegionsFmt = "Combine denied: {0}/3 regions Secured ({1}/15 zones).";
            public const string CombineDeniedCountriesFmt = "Combine denied: {0}/2 countries Secured.";
            public const string CombineDeniedContinentsFmt = "Combine denied: {0}/2 continents combined.";
            public const string NoSaveFileFound = "No save file found.";
            public const string SaveFileUnreadable = "Save file unreadable.";
            public const string AuditClean = "Audit clean.";
            public const string ZoneNotDirect = "Zone is not under direct command.";
            public const string Phase3Feature = "Phase 3 feature.";
            public const string Phase4Feature = "Phase 4 feature.";
            public const string Phase5Feature = "Phase 5 feature.";
            // event short logs (GDD 5.7)
            public const string NotEnoughMaterialsToTrade = "Not enough materials to trade (need 14).";
            public const string NotEnoughSuppliesToHelp = "Not enough supplies to help.";
            public const string NotEnoughFuelOrAmmo = "Not enough fuel or ammo.";
            public const string NotEnoughFoodOrMedicine = "Not enough food or medicine.";
            // order spoof + other log formats
            public const string OrderSpoofedFmt = "Order spoofed! {0} diverted and lost.";
            public const string StorageOverflowFmt = "Storage overflow at {0}: lost {1}.";

            // GDD 17.3 pinned strings verbatim (angle-bracket placeholders as printed in the GDD).
            public static readonly string[] PINNED_TEMPLATES = new string[]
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

            public static string RequiresTech(string techName) { return string.Format("Requires tech: {0}.", techName); }
            public static string RequiresBuilt(string buildingName) { return string.Format("Requires built {0}.", buildingName); }
            public static string PackageShort(string key, string have, string need) { return string.Format("Package short: {0} {1}/{2}.", key, have, need); }
            public static string RrgRecharging(string secs) { return string.Format("RRG recharging ({0} s).", secs); }
            public static string CombineDeniedZones(int n) { return string.Format("Combine denied: need 3 contiguous Secured zones ({0}/3).", n); }
            public static string CombineDeniedRegions(int regions, int zones) { return string.Format("Combine denied: {0}/3 regions Secured ({1}/15 zones).", regions, zones); }
            public static string CombineDeniedCountries(int n) { return string.Format("Combine denied: {0}/2 countries Secured.", n); }
            public static string CombineDeniedContinents(int n) { return string.Format("Combine denied: {0}/2 continents combined.", n); }
        }
    }

    // ================================================================ Table row classes
    public class BuildingDef
    {
        public string Key, Name;
        public double[] Cost = new double[8];
        public double BuildSecs, Hp, PowerDraw, PowerSupply;
        public string PrereqTech = "";
        public string[] PrereqBuildings = new string[0];
        public bool Unique;              // "Unique building already exists." when a built/alive one exists
        public int MaxPerZone = 1;       // depot 3, tower 3, others 1
        public int MaxPerRegion = 0;     // hub 1 ("Another hub exists in this region.")
        public int MaxPerCountry = 0;    // natcap 1
        public bool Buildable = true;    // camp false (pre-built only)
        public bool RequiresSecured;     // natcap
        public bool RequiresCombined;    // hub (tech regional_net already implies regional work); natcap (country combined)
        public string Trains = "";       // comma list of unit kinds
        public string Effect = "";
    }

    public class UnitDef
    {
        public string Key, Name, Badge;
        public int Crew;
        public double Hp, Speed;
        public bool Flying;
        public double Dmg, Interval, Range, AmmoPerShot, Carry;
        public string TrainBuilding;
        public double TrainSecs;
        public double[] Cost = new double[8];
        public string PrereqTech = "";
        public string PrereqBuilding = "";
        public string Abilities = "";
    }

    public class RecipeDef
    {
        public string Key, Name;
        public double[] Inputs = new double[8];
        public double[] Outputs = new double[8];
        public double WorkSecs;
        public string Use = "";
    }

    public class RaiderDef
    {
        public string Key, Name;
        public double Hp, Speed, Dmg, Interval, Range;
        public double BudgetCost, CarryCap, SiphonRate;
        public double SapperPlantSecs = 2.0, SapperFuseSecs = 3.0, SapperDamage = 50.0;
        public string Priority = "";
    }

    public class ConvoyUnitDef
    {
        public string Key, Name, Role;
        public double Cargo, SecsPerEdge, FuelPerEdge, Hp, EscortPower;
        public double[] Cost = new double[8];
        public double BuildSecs;
        public string PrereqTech = "";
    }

    public class TechDef
    {
        public string Key, Name;
        public int Tier;
        public double[] Cost = new double[8];
        public double Secs;
        public string PrereqTech = "";       // tech key prerequisite ("" = none)
        public string PrereqText = "";       // GDD prerequisites column, verbatim (ASCII)
        public int PrereqLevel = -1;         // minimum command level L (-1 = none)
        public string PrereqBuilding = "";   // building key that must exist ("" = none)
        public string Effect = "";
    }

    public class ProjectDef
    {
        public string Key, Name, Scope;      // "region" | "country" | "continent" | "globe"
        public double[] Cost = new double[8];
        public double Secs;
        public string PrereqTech = "";
        public string PrereqBuilding = "";
        public string PrereqText = "";
        public bool Once;
        public string Effect = "";
    }

    public class CyberDef
    {
        public string Key, Name;
        public double BaseDur;
        public bool RegionScope, Hidden;
        public string Scope = "";            // "region" | "pool" | "country"
        public string CounterKey = "", CounterLabel = "";
        public double[] CounterCost = new double[8];
        public double CounterSecs, CounterCooldown;
        public string Passive = "";
        public string Effect = "";
    }

    public class GlobalAttackDef
    {
        public string Key, Name;
        public int MinTier;
        public double BaseTelegraph, Duration;
        public string CounterKey = "", CounterLabel = "";
        public double[] CounterCost = new double[8];
        public double CounterSecs, CounterIntel;
        public string RequiresTech = "";
        public string Effect = "";
    }

    public class EventDef
    {
        public int K;
        public string Key, Title, Body;
        public string Choice0, Choice1;
        public double[] Require0 = new double[8];   // stock needed for choice 0 (short -> ShortLog0, no effect)
        public double[] Delta0 = new double[8];     // stock delta on choice 0
        public double[] Delta1 = new double[8];     // stock delta on choice 1
        public double PopDelta0, PopDelta1;
        public double StabDelta0, StabDelta1;
        public double ThreatDelta0, ThreatDelta1;
        public string ShortLog0 = "";
        public string BonusTech = "";               // tech that boosts choice 0
        public int BonusResIdx = -1;
        public double BonusAmt;
        public string Effect0 = "", Effect1 = "";
    }

}

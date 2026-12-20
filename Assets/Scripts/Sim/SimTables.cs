using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // =====================================================================================================
    // BALANCE BRIDGE (R6b migration).
    //
    // Every value, table and row class used by the Sim now comes from the frozen Core `Balance` class
    // (Assets/Scripts/Core/Balance.cs, R6a-1). This file holds NO data copies: `T.*` are compile-time
    // aliases to `Balance.*` constants/tables (kept so the Sim call sites stay terse), and the lookup
    // helpers forward to Balance.Buildings / Balance.Units / Balance.Recipes / Balance.Sites /
    // Balance.Raiders / Balance.Techs / Balance.Projects / Balance.Events.
    //
    // Local supplements (clearly marked, NOT present in Balance.cs - reported to tech-architect):
    //   * SapperOrder  - GDD 5.5 sapper building priority list (also prose in RaiderDef.Priority)
    //   * RaiderOrder  - GDD 5.6 composition order column, technical, sapper, squad
    // =====================================================================================================
    public static class T
    {
        // ---------------------------------------------------------------- Resource indices (Balance)
        public const int FOOD = Balance.IDX_FOOD, WATER = Balance.IDX_WATER, MED = Balance.IDX_MED, MATS = Balance.IDX_MATS;
        public const int FUEL = Balance.IDX_FUEL, AMMO = Balance.IDX_AMMO, PARTS = Balance.IDX_PARTS, PERS = Balance.IDX_PERS;

        // ---------------------------------------------------------------- Control* (GDD 4.8 -> Balance)
        public const double CTRL_BASE = Balance.CONTROL_TARGET_BASE;
        public const double CTRL_K = Balance.CTRL_K, CTRL_HQ = Balance.CTRL_HQ, CTRL_DEPOT = Balance.CTRL_DEPOT, CTRL_COMMS = Balance.CTRL_COMMS;
        public const double CTRL_TOWER = Balance.CTRL_TOWER; public const int CTRL_TOWER_CAP = Balance.CTRL_TOWER_CAP;
        public const double CTRL_SEC = Balance.CTRL_SEC; public const int CTRL_SEC_CAP = Balance.CTRL_SEC_CAP;
        public const double CTRL_STAB = Balance.CTRL_STAB, CTRL_THREAT = Balance.CTRL_THREAT, CTRL_RAIDER = Balance.CTRL_RAIDER;
        public const double CTRL_NATCAP = Balance.CTRL_NATCAP, CTRL_DRIFT_PER_DAY = Balance.CTRL_DRIFT_PER_DAY;
        public const double CTRL_ESCAPE = Balance.CTRL_ESCAPE, CTRL_WAVE_REPELLED = Balance.CTRL_REPELLED;

        // ---------------------------------------------------------------- Stability daily delta (GDD 4.8)
        public const double STAB_HQ = Balance.STAB_HQ, STAB_HQ_CTRL = Balance.STAB_HQ_CONTROL_MIN, STAB_K = Balance.STAB_KEY_PER_NODE;
        public const double STAB_WATER = Balance.STAB_WATER, STAB_FARM = Balance.STAB_FARM, STAB_CLINIC = Balance.STAB_CLINIC;
        public const double STAB_COMMS = Balance.STAB_COMMS, STAB_CIVIC = Balance.STAB_CIVIC;
        public const double STAB_NEED_BOTH = Balance.STAB_NEED_BOTH, STAB_NEED_ONE = Balance.STAB_NEED_ONE_SHORT, STAB_NEED_NONE = Balance.STAB_NEED_UNMET;
        public const double STAB_RAIDERS = -Balance.STAB_RAIDERS_ALIVE, STAB_DESTROYED = -Balance.STAB_BUILDING_DESTROYED_TODAY;
        public const double STAB_CTRL_HI = Balance.STAB_CONTROL_HIGH, STAB_CTRL_HI_TH = Balance.STAB_CONTROL_HIGH_MIN;
        public const double STAB_CTRL_LO = Balance.STAB_CONTROL_LOW, STAB_CTRL_LO_TH = Balance.STAB_CONTROL_LOW_BELOW;
        // magnitude of the -0.01 * max(0, threat - 30) drag (call sites subtract it)
        public const double STAB_THREAT_DRAG = -Balance.STAB_THREAT_SLOPE, STAB_THREAT_DRAG_FROM = Balance.STAB_THREAT_FREE;
        public const double STAB_POWER_DEFICIT = Balance.STAB_POWER_DEFICIT;

        // Stability instant shocks (GDD 4.8 / 4.9 / 5.2 / 5.3 / 5.5)
        public const double INST_KEY_RESTORED = Balance.STAB_KEY_RESTORE, INST_KEY_RECOVERED = Balance.STAB_KEY_RECOVER;
        public const double INST_HOSPITAL = Balance.STAB_HOSPITAL_RECOVER;
        public const double INST_WAVE_REPELLED = Balance.STAB_WAVE_REPELLED, INST_HQ_COMPLETE = Balance.STAB_HQ_COMPLETE;
        public const double INST_ESCAPE = Balance.STAB_RAIDER_ESCAPE;
        public const double INST_BLD_DESTROYED = Balance.STAB_BUILDING_DESTROYED, INST_HQ_DESTROYED = Balance.STAB_HQ_DESTROYED;
        public const double INST_CAMP_DESTROYED = Balance.STAB_CAMP_DESTROYED;
        public const double INST_UNIT_LOST = Balance.STAB_UNIT_DEATH, INST_RAIDER_KILLED = Balance.STAB_RAIDER_KILLED;
        public const double INST_CONVOY_OVERRUN = Balance.STAB_CONVOY_OVERRUN;

        // ---------------------------------------------------------------- Threat (GDD 4.8)
        public const double THREAT_BASE = Balance.THREAT_DRIFT_BASE, THREAT_PER_P = Balance.THREAT_DRIFT_P;
        public const double THREAT_TOWER = Balance.THREAT_DRIFT_TOWER, THREAT_SEC = Balance.THREAT_DRIFT_SEC;
        public const double THREAT_COMMS = Balance.THREAT_DRIFT_COMMS, THREAT_CTRL_HI = Balance.THREAT_DRIFT_CONTROL_HIGH, THREAT_K4 = Balance.THREAT_DRIFT_K_HIGH;
        public const double THREAT_SITE_RECOVERED = Balance.THREAT_SITE_RECOVERED, THREAT_BLD_DESTROYED = Balance.THREAT_BUILDING_DESTROYED;
        public const double THREAT_ESCAPE = Balance.THREAT_RAIDER_ESCAPE, THREAT_RAIDER_KILLED = Balance.THREAT_RAIDER_KILLED;
        public const double THREAT_WAVE_REPELLED = Balance.THREAT_WAVE_REPELLED, THREAT_TFOP = Balance.THREAT_TF_OP_COMPLETE;

        // ---------------------------------------------------------------- Local raid director (GDD 5.6 -> Balance.Raid)
        public const double RAID_INTERVAL_BASE = Balance.Raid.RAID_INTERVAL_BASE, RAID_INTERVAL_P = Balance.Raid.RAID_INTERVAL_P;
        public const double RAID_INTERVAL_MIN = Balance.Raid.RAID_INTERVAL_MIN, RAID_INTERVAL_MAX = Balance.Raid.RAID_INTERVAL_MAX;
        public const double WAVE_B_BASE = Balance.Raid.WAVE_B_BASE, WAVE_B_P = Balance.Raid.WAVE_B_P, WAVE_B_THREAT = Balance.Raid.WAVE_B_THREAT;
        public const double WAVE_B_CAP = Balance.Raid.WAVE_B_CAP;
        public const double WAVE_ASSAULT_MOD = Balance.Raid.WAVE_ASSAULT_MOD, WAVE_ASSAULT_CAP = Balance.Raid.WAVE_ASSAULT_CAP;
        public const int ASSAULT_EVERY = Balance.Raid.ASSAULT_EVERY, ALIVE_CAP = Balance.Raid.ALIVE_CAP;
        public const double ASSAULT_THREAT = Balance.Raid.ASSAULT_THREAT, COLUMN_THREAT = Balance.Raid.COLUMN_THREAT_MIN;
        public const double COLUMN_B_MIN = Balance.Raid.COLUMN_THREAT_MIN_B, TECHNICAL_THREAT_ADD = Balance.Raid.TECHNICAL_THREAT_BONUS;
        public const int CAP_SQUADS = Balance.Raid.CAP_SQUADS, CAP_TECHNICALS = Balance.Raid.CAP_TECHNICALS, CAP_SAPPERS = Balance.Raid.CAP_SAPPERS;
        public const int COLUMN_CAP_ASSAULT = Balance.Raid.COLUMN_CAP_ASSAULT, COLUMN_CAP_NORMAL = Balance.Raid.COLUMN_CAP_BASE;
        public const double WEIGHT_SQUAD = Balance.Raid.WEIGHT_SQUAD, WEIGHT_TECHNICAL = Balance.Raid.WEIGHT_TECHNICAL;
        public const double WEIGHT_TECHNICAL_THREAT = Balance.Raid.WEIGHT_TECHNICAL_THREAT, WEIGHT_SAPPER = Balance.Raid.WEIGHT_SAPPER, WEIGHT_COLUMN = Balance.Raid.WEIGHT_COLUMN;
        public const double SAPPER_MIN_P = Balance.Raid.SAPPER_MIN_P, B_TECH_MIN = Balance.Raid.TECHNICAL_MIN_B, B_COL_MIN = Balance.Raid.COLUMN_MIN_B;
        public const double CAPACITY_WAVE_REPELLED = Balance.Raid.WAVE_REPELLED_CAPACITY;
        public const double SIPHON_RADIUS = Balance.Raiders.SIPHON_RANGE, SIPHON_TIMEOUT = Balance.Raiders.SIPHON_TIMEOUT;
        public const double ESCAPE_RADIUS = Balance.Raiders.ESCAPE_RANGE, RAIDER_REPATH = Balance.Raiders.REPATH_SECS;
        public const double RAID_WARN_RANGE = Balance.Raid.TELEGRAPH_COMMS, RAID_WARN_RANGE_DRONE = Balance.Raid.TELEGRAPH_DRONE;

        // ---------------------------------------------------------------- Unit combat constants (GDD 5.2-5.5)
        public const double SEC_VS_RAIDER_BONUS = Balance.SEC_DMG_GARRISON_MULT - 1.0;
        public const double VEHICLE_DMG_BONUS = Balance.APC_IFV_DMG_COMBINED_ARMS_MULT - 1.0;
        public const double TOWER_BASE_DMG = Balance.TOWER_DMG, TOWER_INTERVAL = Balance.TOWER_INTERVAL, TOWER_BASE_RANGE = Balance.TOWER_RANGE;
        public const double TOWER_AMMO = Balance.TOWER_AMMO_PER_SHOT, TOWER_TECH_DMG = Balance.TOWER_DMG_GARRISON_MULT, TOWER_TECH_RANGE = Balance.TOWER_RANGE_GARRISON;
        public const double DESIGNATE_BONUS = Balance.DRONE_DESIGNATE_BONUS, DESIGNATE_RADIUS = Balance.DRONE_DESIGNATE_RANGE;
        public const double RRG_STRIKE_BUFF = Balance.Cyber.RRG_BUFF;
        public const int VET_KILLS = Balance.VETERAN_KILLS, ELITE_KILLS = Balance.ELITE_KILLS;
        public const double VET_BONUS = Balance.VETERAN_DMG_BONUS, ELITE_BONUS = Balance.ELITE_DMG_BONUS, ELITE_HP_BONUS = Balance.ELITE_HP_BONUS;
        public const double RECOVER_RADIUS = Balance.RECOVER_RANGE, RESTORE_RADIUS = Balance.RESTORE_RANGE, DELIVER_RADIUS = Balance.DELIVERY_RANGE;
        public const double BUILD_RADIUS = Balance.BUILD_RANGE, REMOTE_BUILD_RADIUS = Balance.BUILD_REMOTE_RANGE, REMOTE_RATE = Balance.BUILD_REMOTE_RATE;
        public const double CRAFT_RADIUS = Balance.RECIPE_RANGE, REPAIR_RADIUS = Balance.REPAIR_RANGE;
        public const double REPAIR_RATE = Balance.REPAIR_RATE, REPAIR_MATS_PER_HP = Balance.REPAIR_MATS_PER_HP;
        public const double ENG_RECOVER_RATE = Balance.RECOVERY_RATE_ENG, RIG_RECOVER_RATE = Balance.RECOVERY_RATE_RIG, RECOVERY_CENTER_RATE = Balance.RECOVERY_CENTER_WORK_MULT;
        public const double RESTORE_WORK = Balance.RESTORE_WORK_SECS;
        public const double KEY_RECOVER_STAB = Balance.KEY_RECOVER_STAB;
        public const double AUTO_HAUL_PERIOD = Balance.AUTO_HAUL_PERIOD;
        public const double FOOD_SHORT_SPEED = Balance.MOVE_SHORTAGE_SPEED_MULT;
        public const double SAPPER_PLANT_RADIUS = Balance.Raiders.PLANT_RANGE;
        public const double UNIT_STUCK_LIMIT = Balance.Raiders.SIDESTEP_BLOCKED_SECS, UNIT_SIDESTEP_SECS = Balance.Raiders.SIDESTEP_SECS;

        // ---------------------------------------------------------------- GRI (GDD 9.1 -> Balance.Gri)
        public const double GRI_W_TERRITORY = Balance.Gri.GRI_W_TERRITORY, GRI_W_STABILITY = Balance.Gri.GRI_W_STABILITY;
        public const double GRI_W_LOGISTICS = Balance.Gri.GRI_W_LOGISTICS, GRI_W_INFRASTRUCTURE = Balance.Gri.GRI_W_INFRASTRUCTURE, GRI_W_CONTAINMENT = Balance.Gri.GRI_W_CONTAINMENT;
        public const double GRI_LOGISTICS_BASE = Balance.Gri.GRI_LOGISTICS_BASE, GRI_LOGISTICS_L = Balance.Gri.GRI_LOGISTICS_L;
        public const double GRI_CONTAINMENT_CAP = Balance.Gri.GRI_CONTAINMENT_CAP, GRI_CONTAINMENT_ESC = Balance.Gri.GRI_CONTAINMENT_ESC;
        public const double GRI_VICTORY_MIN = Balance.Gri.GRI_VICTORY_MIN, GRI_COLLAPSE_MAX = Balance.Gri.GRI_COLLAPSE_MAX;

        // ---------------------------------------------------------------- Global / escalation / capacity (Balance.Global)
        public const double ESC_BASE = Balance.Global.ESC_BASE, ESC_L = Balance.Global.ESC_L, ESC_GRI = Balance.Global.ESC_GRI, ESC_DET = Balance.Global.ESC_DET;
        public const double ESC_DRIFT_UP = Balance.Global.ESC_DRIFT_UP, ESC_DRIFT_DOWN = Balance.Global.ESC_DRIFT_DOWN;
        public const double CAPACITY_REGEN = Balance.Global.CAP_REGEN, CAPACITY_REGEN_DET = Balance.Global.CAP_REGEN_DET;

        // ---------------------------------------------------------------- ZAM subset (GDD 6.2 -> Balance.Zam; full ZAM R10)
        public const double ZAM_AMMO_UPKEEP = Balance.Zam.ZAM_AMMO_UPKEEP, ZAM_SIPHON = Balance.Zam.ZAM_SIPHON;
        public const double ZAM_REPAIR_HP = Balance.Zam.ZAM_REPAIR_HP, ZAM_REPAIR_MATS = Balance.Zam.ZAM_REPAIR_MATS_PER_HP, ZAM_REPAIR_MATS_FLOOR = Balance.Zam.ZAM_REPAIR_MATS_FLOOR;
        public const double ZAM_FORTIFIED_FUEL = Balance.Zam.FORTIFIED_FUEL, ZAM_FORTIFIED_RP = Balance.Zam.FORTIFIED_RP;
        public static readonly double ZAM_FORTIFIED_GP = Balance.Zam.POSTURE_GP[1], ZAM_FORTIFIED_PROD = Balance.Zam.POSTURE_PROD[1];
        public static readonly double ZAM_RECOVERY_GP = Balance.Zam.POSTURE_GP[2], ZAM_RECOVERY_PROD = Balance.Zam.POSTURE_PROD[2];
        public const double ZAM_RP_BASE = Balance.Zam.RP_BASE, ZAM_RP_ZONE = Balance.Zam.RP_ZONE_VALUE, ZAM_RP_THREAT = Balance.Zam.RP_THREAT, ZAM_RP_T = Balance.Zam.RP_T;
        public static readonly double[] ZAM_GP_WEIGHTS = Balance.Zam.GP_WEIGHTS;

        // ---------------------------------------------------------------- World-space constants (GDD 2.3 / 5.2)
        public const int MAP = 96;
        public const double UNIT_SPAWN_HALF = 0.35;

        // ---------------------------------------------------------------- Events (Balance.Events)
        public const double EVENT_CHANCE = Balance.Events.EVENT_CHANCE;
        public const int EVENT_KINDS = Balance.Events.EVENT_KINDS;

        // ---------------------------------------------------------------- Local supplements (not exported by Balance.cs)
        // GDD 5.5 sapper building priority (also prose in Balance.Raiders.Get("sapper").Priority).
        public static readonly string[] SapperOrder = new string[]
        { "power", "water", "farm", "comms", "recovery", "workshop", "depot", "hub", "hq", "barracks", "garage", "helipad", "clinic", "tower", "camp" };
        // GDD 5.6 composition loop pick order.
        public static readonly string[] RaiderOrder = new string[] { "column", "technical", "sapper", "squad" };
        // C9 delegated rebuild queue order (same list as Balance.Zam.ZAM_REBUILD_ORDER).
        public static readonly string[] RebuildOrder = Balance.Zam.ZAM_REBUILD_ORDER;

        // ---------------------------------------------------------------- Lookup API -> Balance tables
        public static BuildingDef Building(string key) { return Balance.Buildings.Get(key); }
        public static BuildingDef[] Buildings { get { return Balance.Buildings.All; } }
        public static UnitDef Unit(string key) { return Balance.Units.Get(key); }
        public static UnitDef[] Units { get { return Balance.Units.All; } }
        public static RecipeDef Recipe(string key) { return Balance.Recipes.Get(key); }
        public static RecipeDef[] Recipes { get { return Balance.Recipes.All; } }
        public static Balance.Sites.SiteDef Poi(string key) { return Balance.Sites.GetStandard(key); }
        public static Balance.Sites.SiteDef[] Pois { get { return Balance.Sites.StandardSites; } }
        public static Balance.Sites.KeySiteDef KeyPoi(string key) { return Balance.Sites.GetKey(key); }
        public static Balance.Sites.KeySiteDef[] KeyPois { get { return Balance.Sites.KeySites; } }
        public static RaiderDef Raider(string key) { return Balance.Raiders.Get(key); }
        public static RaiderDef[] Raiders { get { return Balance.Raiders.All; } }
        public static TechDef Tech(string key) { return Balance.Techs.Get(key); }
        public static TechDef[] Techs { get { return Balance.Techs.All; } }
        public static ProjectDef Project(string key) { return Balance.Projects.Get(key); }
        public static ProjectDef[] Projects { get { return Balance.Projects.All; } }
        public static EventDef Event(int k) { return Balance.Events.Get(k); }
        public static EventDef[] Events { get { return Balance.Events.All; } }

        public static int UnitIndex(string kind)
        {
            return Balance.UnitIndex(kind);
        }

        public static double CarryOf(string unitKind, bool airLogistics)
        {
            if (unitKind == "hel" && airLogistics) return Balance.HEL_CARRY_AIR_LOGISTICS;
            UnitDef u = Balance.Units.Get(unitKind);
            return u != null ? u.Carry : 0.0;
        }
    }
}

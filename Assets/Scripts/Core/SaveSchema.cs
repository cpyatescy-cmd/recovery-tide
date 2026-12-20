using System;
using System.Collections.Generic;

namespace RecoveryTide.Core
{
    /// <summary>
    /// Save schema v1 constants and validation helpers (R6a-3; .studio/TECH_SPEC.md section 4.7).
    /// Pure data / string helpers, C# 5, engine-free so the headless CoreTests harness can assert
    /// validation vectors without compiling Sim/SaveIo.cs. SaveIo.cs (owner gameplay-engineer) is the
    /// canonical JSON writer/parser and may reference these constants.
    ///
    /// Rules frozen by TECH_SPEC 4.7:
    ///  - File: UTF-8 JSON, no BOM, slot files &lt;dir&gt;/rt_&lt;slot&gt;.json (slot "auto" | "manual"), atomic write via .tmp.
    ///  - Unknown JSON keys are ignored on load; missing required keys -> "Save file unreadable.";
    ///    missing file -> "No save file found."; version != 1 -> "Save file unreadable.".
    ///  - Doubles written with "G17" invariant; digest doubles rounded to 4 decimals (AwayFromZero), "0.####".
    /// </summary>
    public static class SaveSchema
    {
        public const int Version = 1;
        public const string NoFileError = "No save file found.";
        public const string UnreadableError = "Save file unreadable.";
        public const string AutoSlot = "auto";
        public const string ManualSlot = "manual";
        public const string FilePrefix = "rt_";
        public const string FileSuffix = ".json";
        public const string TempSuffix = ".tmp";
        public const string DoubleFormat = "G17";
        public const int DigestRoundDecimals = 4;
        public const string DigestFormat = "0.####";
        public const int ZoneCount = 135, RegionCount = 27, CountryCount = 9, ContinentCount = 3;
        public const int StockLength = 8, KeyRestoredLength = 4, GarrisonLength = 9, ReconLength = 8;
        public const int NarrativeFlagsLength = 16, ObjectivesFlagsLength = 9, RingLength = 3, GriHistoryCap = 40;
        public const int RaidPath8Length = 8;

        public const string SlotAutoFile = "rt_auto.json";
        public const string SlotManualFile = "rt_manual.json";

        public static string SlotFile(string slot) { return FilePrefix + slot + FileSuffix; }
        public static string TempFile(string file) { return file + TempSuffix; }

        // Top-level save tree (TECH_SPEC 4.7). Every key shown in the frozen tree is required.
        public static readonly string[] TopLevelKeys = new string[]
        {
            "version", "meta", "techs", "zones", "regions", "countries", "continents", "globe", "modals", "log"
        };
        public static readonly string[] MetaKeys = new string[]
        {
            "version", "campaign_seed", "tick_count", "speed", "paused", "command_level", "outcome", "focus_zone",
            "objectives_flags", "stats", "local_collapse_days", "narrative_flags", "settings"
        };
        public static readonly string[] SettingsKeys = new string[]
        {
            "master_volume", "sfx_volume", "music_volume", "ambience_volume", "ui_scale", "edge_tint", "hints_on"
        };
        public static readonly string[] StatsKeys = new string[]
        {
            "raiders_killed", "raider_escapes", "waves_repelled", "raids_survived", "hauls", "convoys_arrived",
            "convoys_lost", "ambushes_repelled", "ambushes_costly", "ambushes_overrun", "buildings_lost", "units_lost",
            "units_trained", "packages_launched", "deliveries", "freight_arrived", "lift_arrived", "cyber_blocked",
            "cyber_succeeded", "cyber_countered", "cyber_counters_used", "skims_audited", "orders_spoofed",
            "global_attacks", "jtf_offensives", "still_waters", "delivered", "cargo_lost", "cargo_spoiled",
            "capacity_reduced_by_defence", "capacity_reduced_by_offence", "capacity_reduced_by_deterrence", "capacity_regen"
        };
        public static readonly string[] TechsKeys = new string[]
        {
            "done", "active", "left", "paying_zone", "paying_country"
        };
        public static readonly string[] ZoneKeys = new string[]
        {
            "id", "c", "k", "r", "z", "name", "home", "biome", "kind", "pop_init", "state", "mode", "established",
            "stock", "control", "stability", "threat", "pop", "key_restored", "rp_mult_next", "rrg_gp_next_daily",
            "rrg_buff_until", "posture", "auto_supply", "auto_haul", "raid", "expedition_left", "op_left", "transit_kind",
            "buildings", "units", "raiders", "sites", "garrison", "rebuild_queue", "destroyed_today", "pending_event_k",
            "next_building_id", "next_unit_id", "delivered_today", "lost_today", "secure_latch"
        };
        public static readonly string[] RaidKeys = new string[]
        {
            "timer", "wave_count", "next_raider_id", "wave_alive", "planned_budget", "planned_gate", "planned_comp", "last_wave_escapes"
        };
        public static readonly string[] BuildingKeys = new string[]
        {
            "id", "type", "tx", "ty", "built", "build_left", "hp", "destroyed", "train_kind", "train_left"
        };
        public static readonly string[] UnitKeys = new string[]
        {
            "id", "kind", "name", "x", "y", "hp", "hp_max", "kills", "task", "target_id", "goal_x", "goal_y", "work_left",
            "cooldown", "recipe_key", "cargo", "path", "path_idx", "repath_left"
        };
        public static readonly string[] RaiderKeys = new string[]
        {
            "id", "kind", "x", "y", "hp", "hp_max", "cargo", "goal", "target_id", "goal_x", "goal_y", "work_left",
            "cooldown", "fuse", "siphon_secs", "repath_left", "path", "path_idx", "wave"
        };
        public static readonly string[] SiteKeys = new string[] { "id", "kind", "key", "tx", "ty", "state", "cache" };
        public static readonly string[] RebuildItemKeys = new string[] { "type", "left" };
        public static readonly string[] RegionKeys = new string[]
        {
            "id", "c", "k", "r", "name", "opened", "combined", "hub_zone", "interdiction", "intel", "intel_spent_today",
            "recon_until", "air_cover_until", "recon_flight_until", "auto_paused_until", "projects_done", "active_project",
            "project_left", "convoy_units", "next_convoy_unit_id", "convoys", "next_convoy_id", "rng_state"
        };
        public static readonly string[] ConvoyUnitKeys = new string[]
        {
            "id", "kind", "state", "train_left", "return_left", "hp", "hp_max", "convoy_id"
        };
        public static readonly string[] ConvoyKeys = new string[]
        {
            "id", "origin", "dest", "path", "cargo", "transports", "escorts", "verified", "depart_at", "status", "leg_idx",
            "leg_left", "leg_secs", "return_left", "ambush_rolled", "ambush_resolved", "ambush_result", "total_cargo",
            "is_auto_supply", "source_zone"
        };
        public static readonly string[] CountryKeys = new string[]
        {
            "id", "c", "k", "name", "combined", "capital_zone", "cyber_threat", "cyber_timer", "cyber_teams", "team_left",
            "attack", "pending", "next_attack_id", "gate_count", "rrg_charges", "rrg_cooldown_left", "rrg_ready_at",
            "freight", "next_freight_id", "projects_done", "active_project", "project_left", "blocked_today", "audit_cd_left",
            "broadcast_cd_left", "next_audit_at", "next_broadcast_at", "rng_state", "dispatch_ready_at"
        };
        public static readonly string[] CyberAttackKeys = new string[]
        {
            "id", "kind", "scope", "region", "pool_zone", "siphon_key", "siphon_total", "siphon_remaining", "siphon_rate",
            "duration", "left", "revealed", "onset_rolled", "ended", "end_reason", "counter_key", "counter_left", "counter_hacked"
        };
        public static readonly string[] FreightKeys = new string[]
        {
            "id", "from_zone", "to_zone", "cargo", "total_cargo", "verified", "status", "transit_left", "transit_total", "verify_left"
        };
        public static readonly string[] ContinentKeys = new string[]
        {
            "id", "name", "combined", "projects_done", "active_project", "project_left"
        };
        public static readonly string[] GlobeKeys = new string[]
        {
            "escalation", "rogue_capacity", "global_timer", "wmd_ready_at", "wmd_pending", "ceasefire", "ceasefire_until",
            "pending", "active", "next_attack_id", "projects_done", "active_project", "project_left", "lift", "next_lift_id",
            "lift_ready_at", "tf_ops", "jtf_ready_at", "still_water_ready_at", "reserve", "delivered_ring", "lost_ring",
            "delivered_today", "lost_today", "last_gri", "gri_sum", "gri_history", "rng_state", "capitulated"
        };
        public static readonly string[] GlobalAttackKeys = new string[]
        {
            "id", "kind", "phase", "country", "region", "zone", "continent", "target2_region", "target2_zone",
            "target2_country", "extra_zones", "extra_countries", "extra_regions", "telegraph_left", "telegraph_total",
            "duration", "left", "applied", "counter_key", "counter_left"
        };
        public static readonly string[] LiftKeys = new string[]
        {
            "id", "country", "cargo", "total_cargo", "transit_left", "transit_total", "status"
        };
        public static readonly string[] TfOpKeys = new string[] { "kind", "country", "left", "total" };
        public static readonly string[] ModalKeys = new string[] { "kind", "zone_id", "k", "country" };
        public static readonly string[] LogKeys = new string[] { "kind", "tick", "zone_id", "text" };

        // Digest projection (C7 / TECH_SPEC 4.7): removed before canonicalisation.
        public static readonly string[] DigestExcludedTop = new string[] { "log", "modals" };
        public static readonly string[] DigestExcludedMeta = new string[] { "settings", "speed", "paused", "focus_zone", "autosave_due" };

        // Transitional non-digest fields of the save tree noted in TECH_SPEC 4.2/4.7.
        public static bool IsDigestExcludedTop(string key) { return key == "log" || key == "modals"; }
        public static bool IsDigestExcludedMeta(string key)
        {
            return key == "settings" || key == "speed" || key == "paused" || key == "focus_zone" || key == "autosave_due";
        }

        /// <summary>Returns the first required key that is missing from the key set (or null if all present).</summary>
        public static string FirstMissing(ICollection<string> keys, string[] required)
        {
            if (required == null) return null;
            if (keys == null) return required.Length > 0 ? required[0] : null;
            for (int i = 0; i < required.Length; i++) if (!keys.Contains(required[i])) return required[i];
            return null;
        }

        /// <summary>Checks a nested object/array of objects for required keys. Unknown keys are ignored. "" = ok.</summary>
        public static string ValidateRequired(ICollection<string> keys, string[] required)
        {
            if (FirstMissing(keys, required) != null) return UnreadableError;
            return "";
        }

        /// <summary>Validates the envelope (version + required top-level keys). Unknown keys are ignored. "" = ok.</summary>
        public static string ValidateEnvelope(int version, ICollection<string> topKeys)
        {
            if (version != Version) return UnreadableError;
            if (FirstMissing(topKeys, TopLevelKeys) != null) return UnreadableError;
            return "";
        }

        /// <summary>Full load validation order: missing file first, then version/required keys. "" = ok.</summary>
        public static string ValidateLoad(bool fileExists, int version, ICollection<string> topKeys)
        {
            if (!fileExists) return NoFileError;
            return ValidateEnvelope(version, topKeys);
        }

        /// <summary>Checks fixed-length arrays of the save tree (stock[8], key_restored[4], garrison[9], ...).</summary>
        public static bool ValidArrayLength(int actual, int expected) { return actual == expected; }

        /// <summary>Digest rounding rule: Round(v, 4, AwayFromZero); negative zero maps to positive zero.</summary>
        public static double DigestRound(double v)
        {
            double r = Math.Round(v, DigestRoundDecimals, MidpointRounding.AwayFromZero);
            if (r == 0.0) r = 0.0;
            return r;
        }
    }
}

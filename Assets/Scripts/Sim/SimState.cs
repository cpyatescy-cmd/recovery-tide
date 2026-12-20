using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // =====================================================================================================
    // Frozen campaign state schema (TECH_SPEC 4.2). Field names and semantics are frozen; save JSON names
    // are defined in TECH_SPEC 4.7 (SaveIo.cs). C#5, UnityEngine-free, no behaviour here.
    // =====================================================================================================

    public class CampaignState
    {
        public MetaState Meta = new MetaState();
        public TechState Techs = new TechState();
        public List<ZoneState> Zones = new List<ZoneState>();
        public List<RegionState> Regions = new List<RegionState>();
        public List<CountryState> Countries = new List<CountryState>();
        public List<ContinentState> Continents = new List<ContinentState>();
        public GlobeState Globe = new GlobeState();
        public List<LogEntry> Log = new List<LogEntry>();          // non-digest
        public List<ModalState> Modals = new List<ModalState>();   // non-digest
    }

    public class MetaState
    {
        public int Version = 1;
        public int CampaignSeed;
        public long Tick;                       // t = Tick * DT
        public int Speed = 1;                   // non-digest (presentation)
        public bool Paused;                     // non-digest (presentation)
        public int CommandLevel;                // L 0..4
        public string Outcome = "playing";      // playing|victory|defeat_local|defeat_global
        public int FocusZone = 0;               // last focused zone (HUD/camera; digest-excluded)
        public bool[] ObjectivesFlags = new bool[9];
        public UiSettings Settings = new UiSettings();   // non-digest
        public StatsState Stats = new StatsState();
        public bool AutosaveDue;                // non-digest transient
        public int LocalCollapseDays;
        public bool FirstRaidLogged, FirstAmbushLogged, FirstCyberLogged;
        public bool[] NarrativeFlags = new bool[16];
    }

    public class StatsState
    {
        public int RaidersKilled, RaiderEscapes, WavesRepelled, RaidsSurvived, Hauls, ConvoysArrived, ConvoysLost, AmbushesRepelled, AmbushesCostly,
                   AmbushesOverrun, BuildingsLost, UnitsLost, UnitsTrained, PackagesLaunched, Deliveries, FreightArrived, LiftArrived,
                   CyberBlocked, CyberSucceeded, CyberCountered, CyberCountersUsed, SkimsAudited, OrdersSpoofed, GlobalAttacks, JtfOffensives, StillWaters;
        public double Delivered, CargoLost, CargoSpoiled, CapacityReducedByDefence, CapacityReducedByOffence, CapacityReducedByDeterrence, CapacityRegen;
    }

    public class ZoneState
    {
        public int Id, C, K, R, Z;
        public string Name = "";
        public bool Home;
        public string Biome = "", Kind = "";
        public int PopInit;
        public string State = "Locked";     // Locked | Unentered | Expedition | Operation | Active | Secured | Contested
        public string Mode = "Delegated";   // "Direct" | "Delegated"
        public bool Established;            // Zone 0 of opened region (Active/Secured/Contested)
        public double[] Stock = new double[8];
        public double Control, Stability, Threat, Pop;
        public bool[] KeyRestored = new bool[4];
        public double RpMultNext = 1.0;
        public double RrgGpNextDaily;
        public double RrgBuffUntil;
        public string Posture = "Balanced"; // Balanced | Fortified | Recovery
        public bool AutoSupply, AutoHaul = true;
        public RaidState Raid = new RaidState();
        public double ExpeditionLeft, OpLeft;
        public string TransitKind = "";
        public List<BuildingState> Buildings = new List<BuildingState>();
        public List<UnitState> Units = new List<UnitState>();
        public List<RaiderState> Raiders = new List<RaiderState>();
        public List<SiteState> Sites = new List<SiteState>();
        public int[] Garrison = new int[9];
        public List<RebuildItem> RebuildQueue = new List<RebuildItem>();
        public bool DestroyedToday;
        public int PendingEventK = -1;
        public int NextBuildingId = 1, NextUnitId = 1;
        public double DeliveredToday, LostToday;
        public string SecureLatch = "";     // "Secured" | "Contested" | ""
        // Per-zone RNG stream states (zone.raid / zone.loot / zone.events; zone.world is only read by WorldGen).
        // Saved as rng_raid / rng_loot / rng_events in the zone JSON (contract note C23, see report).
        public uint RngRaid, RngLoot, RngEvents;
        // Transient per-day overflow bookkeeping (not saved; reset each daily tick; logs are non-digest)
        public bool OverflowLoggedToday;
        public double[] OverflowAcc = new double[8];
        public string LastOverflowText = "";
    }

    public class RebuildItem
    {
        public string Type = "";
        public double Left;
    }

    public class RaidState
    {
        public double Timer = Balance.RAID_GRACE;
        public int WaveCount;
        public int NextRaiderId = 1;
        public int WaveAlive;
        public int PlannedBudget;
        public int PlannedGate;
        public string PlannedComp = "";
        public int LastWaveEscapes;
    }

    public class BuildingState
    {
        public int Id;
        public string Type = "";
        public int Tx, Ty;
        public bool Built, Destroyed;
        public double BuildLeft, Hp;
        public string TrainKind = "";
        public double TrainLeft;
    }

    public class UnitState
    {
        public int Id;
        public string Kind = "", Name = "";
        public double X, Y, Hp, HpMax;
        public int Kills;
        public string Task = "idle";   // idle|move|attack|recover|restore|haul|deliver|build|repair|craft
        public int TargetId = -1;
        public double GoalX, GoalY, WorkLeft, Cooldown;
        public string RecipeKey = "";
        public double[] Cargo = new double[8];
        public int[] Path;
        public int PathIdx;
        public double RepathLeft;
        // transient steering state (not saved; rebuilt after load)
        public double StuckTime, SideTime, SideDir;
        public double LastPathX, LastPathY;
        public bool HasLastPath;
    }

    public class RaiderState
    {
        public int Id;
        public string Kind = "";
        public double X, Y, Hp, HpMax;
        public double[] Cargo = new double[8];
        public string Goal = "approach"; // approach|attack|siphon|plant|fuse|retreat
        public int TargetId = -1;
        public double GoalX, GoalY, WorkLeft, Cooldown, Fuse, SiphonSecs, RepathLeft;
        public int[] Path;
        public int PathIdx;
        public int Wave;
        // transient steering state (not saved)
        public double StuckTime, SideTime, SideDir;
        public double LastPathX, LastPathY;
        public bool HasLastPath;
    }

    public class SiteState
    {
        public int Id;
        public string Kind = "";
        public bool Key;
        public int Tx, Ty;
        public string State = "Fresh";  // Fresh|Recovered|Restored
        public double[] Cache = new double[8];
        public double WorkLeft;         // unused (per-unit work lives on UnitState.WorkLeft)
    }

    public class RegionState
    {
        public int Id, C, K, R;
        public string Name = "";
        public bool Opened, Combined;
        public int HubZone = -1;
        public double Interdiction, Intel, IntelSpentToday;
        public double[] ReconUntil = new double[8];
        public double AirCoverUntil, ReconFlightUntil, AutoPausedUntil;
        public List<string> ProjectsDone = new List<string>();
        public string ActiveProject = "";
        public double ProjectLeft;
        public List<ConvoyUnitState> ConvoyUnits = new List<ConvoyUnitState>();
        public int NextConvoyUnitId = 1;
        public List<ConvoyOrder> Convoys = new List<ConvoyOrder>();
        public int NextConvoyId = 1;
        public uint RngState;
    }

    public class ConvoyUnitState
    {
        public int Id;
        public string Kind = "";
        public string State = "Idle"; // Idle|Training|Reserved|EnRoute|Returning
        public double TrainLeft, ReturnLeft, Hp, HpMax;
        public int ConvoyId = -1;
    }

    public class ConvoyOrder
    {
        public int Id, RegionId, Origin, Dest;
        public int[] Path;
        public double[] Cargo = new double[8];
        public int[] Transports, Escorts;
        public bool Verified = true;
        public double DepartAt;
        public string Status = "Scheduled"; // Scheduled|EnRoute|Done|Cancelled|Lost
        public int LegIdx;
        public double LegLeft, LegSecs, ReturnLeft;
        public bool AmbushRolled, AmbushResolved;
        public string AmbushResult = "";
        public double TotalCargo;
        public bool IsAutoSupply;
        public int SourceZone = -1;
    }

    public class CountryState
    {
        public int Id, C, K;
        public string Name = "";
        public bool Combined;
        public bool DirectorateAligned;     // R14: Directorate-aligned regime (enemy country marker) until combined
        public int CapitalZone = -1;
        public double CyberThreat, CyberTimer;
        public int CyberTeams;
        public double TeamLeft;
        public CyberAttack Attack;
        public CyberAttack Pending;
        public int NextAttackId = 1;
        public int GateCount;
        public int RrgCharges;
        public double RrgCooldownLeft;
        public double RrgReadyAt;
        public List<FreightOrder> Freight = new List<FreightOrder>();
        public int NextFreightId = 1;
        public List<string> ProjectsDone = new List<string>();
        public string ActiveProject = "";
        public double ProjectLeft;
        public bool BlockedToday;
        public double AuditCdLeft, BroadcastCdLeft, NextAuditAt, NextBroadcastAt;
        public uint RngState;
        public double DispatchReadyAt;
        public bool AutoLogisticsPaused;    // R11a: STAND DOWN AUTO-LOGISTICS / PauseAutoLogistics (until attack ends)
    }

    public class CyberAttack
    {
        public int Id;
        public string Kind = "";
        public string Scope = "region"; // region|pool|country
        public int Region = -1, PoolZone = -1;
        public string SiphonKey = "";
        public double SiphonTotal, SiphonRemaining, SiphonRate;
        public double Duration, Left;
        public bool Revealed, OnsetRolled, Ended;
        public string EndReason = "";
        public string CounterKey = "";
        public double CounterLeft;
        public bool CounterHacked;
    }

    public class FreightOrder
    {
        public int Id, FromZone, ToZone;
        public double[] Cargo = new double[8];
        public double TotalCargo;
        public bool Verified = true;
        public string Status = "Queued"; // Queued|InTransit|Done|Spoofed|Lost
        public double TransitLeft, TransitTotal, VerifyLeft;
    }

    public class ContinentState
    {
        public int Id;
        public string Name = "";
        public bool Combined;
        public List<string> ProjectsDone = new List<string>();
        public string ActiveProject = "";
        public double ProjectLeft;
    }

    public class GlobeState
    {
        public bool Combined;               // R12a: combine_globe accepted (L = 4 global command)
        public double Escalation = 8.0, RogueCapacity = 100.0, GlobalTimer = 0.0, WmdReadyAt;
        public bool WmdPending;
        public bool Ceasefire;
        public double CeasefireUntil;
        public GlobalAttack Pending;
        public List<GlobalAttack> Active = new List<GlobalAttack>();
        public int NextAttackId = 1;
        public List<string> ProjectsDone = new List<string>();
        public string ActiveProject = "";
        public double ProjectLeft;
        public List<LiftOrder> Lift = new List<LiftOrder>();
        public int NextLiftId = 1;
        public double LiftReadyAt;
        public List<TfOp> TfOps = new List<TfOp>();
        public double JtfReadyAt;
        public double StillWaterReadyAt;
        public double[] Reserve = new double[8];
        public double[] DeliveredRing = new double[3];
        public double[] LostRing = new double[3];
        public double DeliveredToday, LostToday, LastGri, GriSum;
        public double[] GriHistory = new double[0];
        public uint RngState;
        public bool Capitulated;
    }

    public class GlobalAttack
    {
        public int Id;
        public string Kind = "";
        public string Phase = "pending"; // pending|active|done
        public int Country = -1, Region = -1, Zone = -1, Continent = -1;
        public int Target2Region = -1, Target2Zone = -1, Target2Country = -1;
        public int[] ExtraZones;
        public int[] ExtraCountries;
        public int[] ExtraRegions;
        public int[] ExtraContinents;       // R12a: multi_theatre targeted continents (index order)
        public bool WasSecured;             // R12a: coup_attempt target was Secured at D-day
        public double TelegraphLeft, TelegraphTotal, Duration, Left;
        public bool Applied;
        public string CounterKey = "";
        public double CounterLeft;
    }

    public class LiftOrder
    {
        public int Id, Country;
        public double[] Cargo = new double[8];
        public double TotalCargo, TransitLeft, TransitTotal;
        public string Status = "InTransit";
    }

    public class TfOp
    {
        public string Kind = ""; // "jtf" | "still_water"
        public int Country = -1;
        public double Left, Total;
    }

    public class TechState
    {
        public List<string> Done = new List<string>();
        public string Active = "";
        public double Left;
        public int PayingZone = -1;
        public int PayingCountry = -1;
    }

    public class ModalState
    {
        public string Kind = ""; // "event" | "wmd"
        public int ZoneId = -1;
        public int K = -1;
        public int Country = -1;
    }

    public class LogEntry
    {
        public string Kind = "info"; // info|warn|red|signal
        public long Tick;
        public int ZoneId = -1;
        public string Text = "";
    }

    /// <summary>Small array-to-JSON-list helpers shared by the DTO ToDict() methods.</summary>
    public static class Jv
    {
        public static List<object> Arr(double[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
        public static List<object> Arr(int[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
        public static List<object> Arr(bool[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
        public static List<object> Arr(string[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
    }

    // ---------------------------------------------------------------------------------------------------
    // Queries / HUD DTOs (Queries.cs builds these; TECH_SPEC 4.5)
    // ---------------------------------------------------------------------------------------------------
    public class AlertItem
    {
        public int Priority;
        public string Severity = "info";   // red|amber|info
        public string Kind = "";
        public string Text = "";
        public int ZoneId = -1, RegionId = -1, CountryId = -1;
        public double Until;
    }

    public class ObjectiveItem
    {
        public int Index;
        public string Text = "";
        public bool Done;
        public bool Active;
    }

    public class GriBreakdown
    {
        public double Territory, Stability, Logistics, Infrastructure, Containment, Total;
    }
}

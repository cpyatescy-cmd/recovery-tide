using System;
using System.Collections.Generic;
using System.Globalization;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // =====================================================================================================
    // Public read-only query surface, HUD snapshot DTOs, alerts, objectives, combine readiness (TECH_SPEC 4.4/4.5).
    // =====================================================================================================

    public class SecuredCheck { public string Key = "", Label = ""; public double Value, Need; public bool Ok; }
    public class CacheInfo { public int SiteId; public string Kind = ""; public double Total; public double[] Items = new double[8]; }

    public class ZoneSummaryInfo
    {
        public string State = "", Mode = "";
        public double Pop, PopInit, Control, Stability, Threat, ControlStar;
        public string ControlBreakdown = "", StabilityDeltaBreakdown = "", ThreatDeltaBreakdown = "";
        public double Supply, Demand, Eff;
        public SecuredCheck[] SecuredChecks = new SecuredCheck[0];
        public CacheInfo[] Caches = new CacheInfo[0];
        public int[] Garrison = new int[9];
        public string Posture = "Balanced";
        public bool AutoHaul, AutoSupply;
        public string[] PostureOptions = new string[] { "Balanced", "Fortified", "Recovery" };

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["state"] = State; d["mode"] = Mode; d["pop"] = Pop; d["pop_init"] = PopInit;
            d["control"] = Control; d["stability"] = Stability; d["threat"] = Threat; d["control_star"] = ControlStar;
            d["control_breakdown"] = ControlBreakdown; d["stability_delta_breakdown"] = StabilityDeltaBreakdown; d["threat_delta_breakdown"] = ThreatDeltaBreakdown;
            d["supply"] = Supply; d["demand"] = Demand; d["eff"] = Eff;
            List<object> sc = new List<object>();
            for (int i = 0; i < SecuredChecks.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["key"] = SecuredChecks[i].Key; o["label"] = SecuredChecks[i].Label; o["value"] = SecuredChecks[i].Value; o["need"] = SecuredChecks[i].Need; o["ok"] = SecuredChecks[i].Ok;
                sc.Add(o);
            }
            d["secured_checks"] = sc;
            List<object> ca = new List<object>();
            for (int i = 0; i < Caches.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["site_id"] = Caches[i].SiteId; o["kind"] = Caches[i].Kind; o["total"] = Caches[i].Total;
                List<object> items = new List<object>();
                for (int k = 0; k < 8; k++) items.Add(Caches[i].Items[k]);
                o["items"] = items;
                ca.Add(o);
            }
            d["caches"] = ca;
            List<object> g = new List<object>(); for (int i = 0; i < 9; i++) g.Add(Garrison[i]);
            d["garrison"] = g;
            d["posture"] = Posture; d["auto_haul"] = AutoHaul; d["auto_supply"] = AutoSupply;
            List<object> po = new List<object>(); for (int i = 0; i < PostureOptions.Length; i++) po.Add(PostureOptions[i]);
            d["posture_options"] = po;
            return d;
        }
    }

    public class SelectionUnitInfo { public int Id; public string Kind = "", Name = "", Rank = "Rookie", Task = "idle"; public double Hp, HpMax, Carry, Vet; public int Kills; public double[] Cargo = new double[8]; }
    public class SelectionBuildingInfo { public int Id; public string Type = "", State = ""; public int Tx, Ty; public bool Built, Destroyed; public double BuildLeft, Hp, HpMax; }
    public class SelectionSiteInfo { public int Id; public string Kind = "", State = ""; public bool IsKey, Recovered; public double WorkLeft; public double[] Cache = new double[8]; }

    public class SelectionInfo
    {
        public int[] UnitIds = new int[0];
        public SelectionUnitInfo[] Units = new SelectionUnitInfo[0];
        public int[] BuildingIds = new int[0];
        public SelectionBuildingInfo[] Buildings = new SelectionBuildingInfo[0];
        public int[] SiteIds = new int[0];
        public SelectionSiteInfo[] Sites = new SelectionSiteInfo[0];
        public int[] RaiderIds = new int[0];

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            List<object> ui = new List<object>(); for (int i = 0; i < UnitIds.Length; i++) ui.Add(UnitIds[i]);
            d["unit_ids"] = ui;
            List<object> us = new List<object>();
            for (int i = 0; i < Units.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["id"] = Units[i].Id; o["kind"] = Units[i].Kind; o["name"] = Units[i].Name; o["hp"] = Units[i].Hp; o["hp_max"] = Units[i].HpMax;
                o["kills"] = Units[i].Kills; o["rank"] = Units[i].Rank; o["task"] = Units[i].Task;
                List<object> c = new List<object>(); for (int k = 0; k < 8; k++) c.Add(Units[i].Cargo[k]);
                o["cargo"] = c; o["carry"] = Units[i].Carry; o["vet"] = Units[i].Vet;
                us.Add(o);
            }
            d["units"] = us;
            List<object> bi = new List<object>(); for (int i = 0; i < BuildingIds.Length; i++) bi.Add(BuildingIds[i]);
            d["building_ids"] = bi;
            List<object> bs = new List<object>();
            for (int i = 0; i < Buildings.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["id"] = Buildings[i].Id; o["type"] = Buildings[i].Type; o["tx"] = Buildings[i].Tx; o["ty"] = Buildings[i].Ty;
                o["built"] = Buildings[i].Built; o["build_left"] = Buildings[i].BuildLeft; o["hp"] = Buildings[i].Hp; o["hp_max"] = Buildings[i].HpMax;
                o["destroyed"] = Buildings[i].Destroyed; o["state"] = Buildings[i].State;
                bs.Add(o);
            }
            d["buildings"] = bs;
            List<object> si = new List<object>(); for (int i = 0; i < SiteIds.Length; i++) si.Add(SiteIds[i]);
            d["site_ids"] = si;
            List<object> ss = new List<object>();
            for (int i = 0; i < Sites.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["id"] = Sites[i].Id; o["kind"] = Sites[i].Kind; o["is_key"] = Sites[i].IsKey; o["state"] = Sites[i].State;
                o["work_left"] = Sites[i].WorkLeft; o["recovered"] = Sites[i].Recovered;
                List<object> c = new List<object>(); for (int k = 0; k < 8; k++) c.Add(Sites[i].Cache[k]);
                o["cache"] = c;
                ss.Add(o);
            }
            d["sites"] = ss;
            List<object> ri = new List<object>(); for (int i = 0; i < RaiderIds.Length; i++) ri.Add(RaiderIds[i]);
            d["raider_ids"] = ri;
            return d;
        }
    }

    public class CombineCondition { public string Label = ""; public bool Ok; public string Progress = ""; }
    public class CombineInfo
    {
        public string RegionReadiness = "0/3"; public bool RegionReady; public string RegionDeniedReason = "";
        public CombineCondition[] RegionConditions = new CombineCondition[0];
        public string CountryReadiness = "0/3"; public bool CountryReady; public string CountryDeniedReason = "";
        public CombineCondition[] CountryConditions = new CombineCondition[0];
        public string ContinentReadiness = "0/2"; public bool ContinentReady; public string ContinentDeniedReason = "";
        public CombineCondition[] ContinentConditions = new CombineCondition[0];
        public string GlobeReadiness = "0/2"; public bool GlobeReady; public string GlobeDeniedReason = "";
        public CombineCondition[] GlobeConditions = new CombineCondition[0];

        static List<object> Conds(CombineCondition[] c)
        {
            List<object> l = new List<object>();
            for (int i = 0; i < c.Length; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["label"] = c[i].Label; o["ok"] = c[i].Ok; o["progress"] = c[i].Progress;
                l.Add(o);
            }
            return l;
        }

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["region_readiness"] = RegionReadiness; d["region_ready"] = RegionReady; d["region_denied_reason"] = RegionDeniedReason;
            d["region_conditions"] = Conds(RegionConditions);
            d["country_readiness"] = CountryReadiness; d["country_ready"] = CountryReady; d["country_denied_reason"] = CountryDeniedReason;
            d["country_conditions"] = Conds(CountryConditions);
            d["continent_readiness"] = ContinentReadiness; d["continent_ready"] = ContinentReady; d["continent_denied_reason"] = ContinentDeniedReason;
            d["continent_conditions"] = Conds(ContinentConditions);
            d["globe_readiness"] = GlobeReadiness; d["globe_ready"] = GlobeReady; d["globe_denied_reason"] = GlobeDeniedReason;
            d["globe_conditions"] = Conds(GlobeConditions);
            return d;
        }
    }

    public class TickerItem { public string Kind = "", Text = ""; }

    public class BuildCardInfo
    {
        public string Key = "", Name = "", DisabledReason = "", CapsText = "";
        public double[] Cost = new double[8]; public bool Affordable; public double PowerDraw, PowerSupply, BuildSecs, Hp; public int BuiltCount;

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = Key; d["name"] = Name; d["cost"] = Jv.Arr(Cost); d["affordable"] = Affordable; d["disabled_reason"] = DisabledReason;
            d["power_draw"] = PowerDraw; d["power_supply"] = PowerSupply; d["caps_text"] = CapsText; d["build_secs"] = BuildSecs; d["hp"] = Hp; d["built_count"] = BuiltCount;
            return d;
        }
    }

    public class UnitCardInfo
    {
        public string Key = "", Name = "", Badge = "", DisabledReason = "";
        public int Crew; public double Hp, Dmg, Interval, Range, Carry, TrainLeft, Progress; public double[] Cost = new double[8];
        public bool Training;

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = Key; d["name"] = Name; d["badge"] = Badge; d["crew"] = Crew; d["hp"] = Hp; d["dmg"] = Dmg; d["interval"] = Interval; d["range"] = Range;
            d["carry"] = Carry; d["cost"] = Jv.Arr(Cost); d["disabled_reason"] = DisabledReason; d["training"] = Training; d["progress"] = Progress; d["train_left"] = TrainLeft;
            return d;
        }
    }

    public class SiteCardInfo
    {
        public int SiteId; public string Kind = "", Name = "", State = ""; public bool IsKey, CanRecover, CanRestore;
        public double Risk, WorkLeft, CacheTotal; public double[] RestoreCost = new double[8];

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["site_id"] = SiteId; d["kind"] = Kind; d["name"] = Name; d["is_key"] = IsKey; d["state"] = State; d["risk"] = Risk;
            d["work_left"] = WorkLeft; d["cache_total"] = CacheTotal; d["can_recover"] = CanRecover; d["can_restore"] = CanRestore; d["restore_cost"] = Jv.Arr(RestoreCost);
            return d;
        }
    }

    public class RecipeCardInfo
    {
        public string Key = "", Name = "", DisabledReason = ""; public double[] Inputs = new double[8], Outputs = new double[8]; public double WorkSecs;
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = Key; d["name"] = Name; d["inputs"] = Jv.Arr(Inputs); d["outputs"] = Jv.Arr(Outputs); d["work_secs"] = WorkSecs; d["disabled_reason"] = DisabledReason;
            return d;
        }
    }

    public class TechCardInfo
    {
        public string Key = "", Name = "", State = "locked", DisabledReason = ""; public int Tier; public double[] Cost = new double[8]; public double Secs, Progress;
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = Key; d["name"] = Name; d["tier"] = Tier; d["cost"] = Jv.Arr(Cost); d["secs"] = Secs; d["state"] = State; d["progress"] = Progress; d["disabled_reason"] = DisabledReason;
            return d;
        }
    }

    public class ProjectCardInfo
    {
        public string Key = "", Name = "", Scope = "", State = "locked", DisabledReason = ""; public double[] Cost = new double[8]; public double Secs, Progress;
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = Key; d["name"] = Name; d["scope"] = Scope; d["cost"] = Jv.Arr(Cost); d["secs"] = Secs; d["state"] = State; d["progress"] = Progress; d["disabled_reason"] = DisabledReason;
            return d;
        }
    }

    public class ConvoyUnitCardInfo { public string Key = "", Name = "", DisabledReason = ""; public int Count; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["key"] = Key; d["name"] = Name; d["count"] = Count; d["disabled_reason"] = DisabledReason; return d; } }
    public class ConvoyCardInfo { public int Id; public string Route = "", Status = ""; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["id"] = Id; d["route"] = Route; d["status"] = Status; return d; } }
    public class FreightCardInfo
    {
        public int Id, FromZone = -1, ToZone = -1; public string Status = "";
        public bool Verified = true; public double TotalCargo, TransitLeft, TransitTotal, VerifyLeft; public double[] Cargo = new double[8];
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = Id; d["status"] = Status; d["verified"] = Verified; d["from_zone"] = FromZone; d["to_zone"] = ToZone;
            d["total_cargo"] = TotalCargo; d["transit_left"] = TransitLeft; d["transit_total"] = TransitTotal; d["verify_left"] = VerifyLeft; d["cargo"] = Jv.Arr(Cargo);
            return d;
        }
    }
    public class LiftCardInfo { public int Id, Country; public string Status = ""; public double TotalCargo, TransitLeft, TransitTotal; public double[] Cargo = new double[8]; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["id"] = Id; d["status"] = Status; d["country"] = Country; d["total_cargo"] = TotalCargo; d["cargo"] = Jv.Arr(Cargo); d["transit_left"] = TransitLeft; d["transit_total"] = TransitTotal; return d; } }

    public class CyberTeamCardInfo { public int Teams, Max = 3; public double TeamLeft; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["teams"] = Teams; d["max"] = Max; d["team_left"] = TeamLeft; return d; } }
    public class RrgInfo { public int Charges; public double CooldownLeft; public bool Ready; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["charges"] = Charges; d["cooldown_left"] = CooldownLeft; d["ready"] = Ready; return d; } }
    public class ReconFlightInfo { public bool Available; public double Until; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["available"] = Available; d["until"] = Until; return d; } }
    public class TfInfo { public int Cap, Used; public string[] Busy = new string[0]; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["cap"] = Cap; d["used"] = Used; List<object> b = new List<object>(); for (int i = 0; i < Busy.Length; i++) b.Add(Busy[i]); d["busy"] = b; return d; } }

    public class StrategicZoneInfo { public int ZoneId; public string State = "", Mode = "", SecuredBadge = "", Label = ""; public double CacheTotal; public bool Hub; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["zone_id"] = ZoneId; d["state"] = State; d["mode"] = Mode; d["secured_badge"] = SecuredBadge; d["label"] = Label; d["cache_total"] = CacheTotal; d["hub"] = Hub; return d; } }
    public class StrategicEdgeInfo { public int Edge; public bool Exposed; public double ReconLeft, P, EstA; public bool PHidden; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["edge"] = Edge; d["exposed"] = Exposed; d["recon_left"] = ReconLeft; d["p_hidden"] = PHidden; d["p"] = P; d["est_a"] = EstA; return d; } }
    public class StrategicRegionInfo { public int RegionId; public string Name = ""; public bool Opened, Combined; public int Secured, HubZone; public double RegionControl; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["region_id"] = RegionId; d["name"] = Name; d["opened"] = Opened; d["combined"] = Combined; d["secured"] = Secured; d["hub_zone"] = HubZone; d["region_control"] = RegionControl; return d; } }
    public class StrategicCountryInfo { public int CountryId; public string Name = ""; public bool Combined, Blockade, Shock, DirectorateAligned; public int Capital, SecuredRegions; public double CyberThreat, CyberDefence; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["country_id"] = CountryId; d["name"] = Name; d["combined"] = Combined; d["directorate_aligned"] = DirectorateAligned; d["capital"] = Capital; d["cyber_threat"] = CyberThreat; d["cyber_defence"] = CyberDefence; d["secured_regions"] = SecuredRegions; d["blockade"] = Blockade; d["shock"] = Shock; return d; } }
    public class StrategicContinentInfo { public int ContinentId; public string Name = ""; public bool Opened, Combined; public int CountriesCombined; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["continent_id"] = ContinentId; d["name"] = Name; d["opened"] = Opened; d["combined"] = Combined; d["countries_combined"] = CountriesCombined; return d; } }

    public class StrategicSnapshot
    {
        public bool RegionOpened, RegionCombined; public int HubZone;
        public double Interdiction, Intel;
        public int SlotsUsed, SlotsTotal;
        public StrategicZoneInfo[] Zones = new StrategicZoneInfo[0];
        public StrategicEdgeInfo[] Edges = new StrategicEdgeInfo[0];
        public int[] MotorPool = new int[0];
        public ConvoyCardInfo[] Convoys = new ConvoyCardInfo[0];
        public FreightCardInfo[] FreightQueue = new FreightCardInfo[0];
        public StrategicRegionInfo[] Regions = new StrategicRegionInfo[0];
        public StrategicCountryInfo[] Countries = new StrategicCountryInfo[0];
        public StrategicContinentInfo[] Continents = new StrategicContinentInfo[0];
        public double[] Reserve = new double[8];
        public double Delivered3d, Lost3d, Gri, Capacity, Escalation, Deterrence; public int Tier;
        public bool Orbital, Ceasefire, WmdPending, GlobeCombined; public double GlobalTimer, JtfReadyAt, StillWaterReadyAt, CeasefireUntil;

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["region_opened"] = RegionOpened; d["region_combined"] = RegionCombined; d["hub_zone"] = HubZone;
            d["interdiction"] = Interdiction; d["intel"] = Intel;
            Dictionary<string, object> slots = new Dictionary<string, object>(); slots["used"] = SlotsUsed; slots["total"] = SlotsTotal;
            d["slots"] = slots;
            List<object> zl = new List<object>(); for (int i = 0; i < Zones.Length; i++) if (Zones[i] != null) zl.Add(Zones[i].ToDict());
            d["zones"] = zl;
            List<object> el = new List<object>(); for (int i = 0; i < Edges.Length; i++) if (Edges[i] != null) el.Add(Edges[i].ToDict());
            d["edges"] = el;
            d["motor_pool"] = Jv.Arr(MotorPool);
            List<object> cl = new List<object>(); for (int i = 0; i < Convoys.Length; i++) cl.Add(Convoys[i].ToDict());
            d["convoys"] = cl;
            List<object> fl = new List<object>(); for (int i = 0; i < FreightQueue.Length; i++) fl.Add(FreightQueue[i].ToDict());
            d["freight_queue"] = fl;
            List<object> rl = new List<object>(); for (int i = 0; i < Regions.Length; i++) rl.Add(Regions[i].ToDict());
            d["regions"] = rl;
            List<object> col = new List<object>(); for (int i = 0; i < Countries.Length; i++) col.Add(Countries[i].ToDict());
            d["countries"] = col;
            List<object> ctl = new List<object>(); for (int i = 0; i < Continents.Length; i++) ctl.Add(Continents[i].ToDict());
            d["continents"] = ctl;
            Dictionary<string, object> g = new Dictionary<string, object>();
            g["reserve"] = Jv.Arr(Reserve); g["delivered3d"] = Delivered3d; g["lost3d"] = Lost3d; g["gri"] = Gri; g["capacity"] = Capacity;
            g["escalation"] = Escalation; g["tier"] = Tier; g["deterrence"] = Deterrence;
            g["orbital"] = Orbital; g["ceasefire"] = Ceasefire; g["wmd_pending"] = WmdPending; g["globe_combined"] = GlobeCombined;
            g["global_timer"] = GlobalTimer; g["jtf_ready_at"] = JtfReadyAt; g["still_water_ready_at"] = StillWaterReadyAt; g["ceasefire_until"] = CeasefireUntil;
            d["globe"] = g;
            return d;
        }
    }

    public class CyberAttackInfo { public int Id; public string Kind = "", Name = "", TargetText = "", EndReason = "", CounterKey = ""; public bool Revealed; public double Left, Duration, CounterLeft; public bool Anomaly; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["id"] = Id; d["kind"] = Kind; d["name"] = Name; d["target_text"] = TargetText; d["revealed"] = Revealed; d["left"] = Left; d["duration"] = Duration; d["counter_key"] = CounterKey; d["counter_left"] = CounterLeft; d["anomaly"] = Anomaly; return d; } }
    public class CyberCounterInfo { public string Key = "", Label = "", Reason = ""; public double[] Cost = new double[8]; public bool Enabled, Active; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["key"] = Key; d["label"] = Label; d["cost"] = Jv.Arr(Cost); d["enabled"] = Enabled; d["reason"] = Reason; d["active"] = Active; return d; } }
    public class CyberTargetInfo { public string Kind = "", Name = "", TargetText = ""; public double Left; public Dictionary<string, object> ToDict() { Dictionary<string, object> d = new Dictionary<string, object>(); d["kind"] = Kind; d["name"] = Name; d["left"] = Left; d["target_text"] = TargetText; return d; } }

    public class CyberPanelInfo
    {
        public int CountryId; public double Threat, Defence, Timer;
        public CyberAttackInfo Attack; public CyberTargetInfo Pending;
        public CyberCounterInfo[] Counters = new CyberCounterInfo[0];
        public double AuditCd, BroadcastCd;
        public string PhantomBanner = "", PhantomToast = "";   // misinfo cosmetic phantom alert/toast (GDD 7.4)

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["country_id"] = CountryId; d["threat"] = Threat; d["defence"] = Defence; d["timer"] = Timer;
            d["attack"] = Attack != null ? Attack.ToDict() : null;
            d["pending"] = Pending != null ? Pending.ToDict() : null;
            List<object> cl = new List<object>(); for (int i = 0; i < Counters.Length; i++) cl.Add(Counters[i].ToDict());
            d["counters"] = cl;
            d["audit_cd"] = AuditCd; d["broadcast_cd"] = BroadcastCd;
            d["phantom_banner"] = PhantomBanner; d["phantom_toast"] = PhantomToast;
            return d;
        }
    }

    public class GlobalAttackCardInfo
    {
        public int Id; public string Kind = "", Name = "", Phase = "pending", TargetText = "", CounterKey = "", CounterLabel = "", CounterReason = "";
        public double TelegraphLeft, TelegraphTotal, Left, Duration, CounterLeft; public bool CounterEnabled, ActiveCounter; public double[] CounterCost = new double[8];
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = Id; d["kind"] = Kind; d["name"] = Name; d["phase"] = Phase; d["telegraph_left"] = TelegraphLeft; d["telegraph_total"] = TelegraphTotal;
            d["left"] = Left; d["duration"] = Duration; d["target_text"] = TargetText; d["counter_key"] = CounterKey; d["counter_label"] = CounterLabel;
            d["counter_cost"] = Jv.Arr(CounterCost); d["counter_enabled"] = CounterEnabled; d["counter_reason"] = CounterReason; d["active_counter"] = ActiveCounter;
            return d;
        }
    }

    public class HudSnapshot
    {
        public int CommandLevel; public string CommandLevelLabel = ""; public long Tick; public double T; public int Day, TimeMin; public string ClockText = "";
        public int Speed; public bool Paused; public string Outcome = "playing";
        public int FocusZoneId, FocusRegionId, FocusCountryId, FocusContinentId;
        public string ZoneName = "", RegionName = "", CountryName = "", ContinentName = "", Biome = "", Kind = "";
        public string[] ResourceKeys = Balance.RESOURCE_KEYS;
        public double[] Stock = new double[8], Cap = new double[8], NetPerDay = new double[8];
        public double Control, Stability, Threat, ControlStar, PowerSupply, PowerDemand, PowerEff, Interdiction, Intel, CyberThreat, CyberDefence;
        public int RogueTier;
        public double Escalation, EscalationTarget, Deterrence, RogueCapacity, Gri;
        public GriBreakdown GriBreakdown = new GriBreakdown();
        public int SecuredZonesInRegion, SecuredRegionsInCountry, CombinedCountriesInContinent, CombinedContinentsCount;
        public string ZoneState = "", ZoneMode = "";
        public ZoneSummaryInfo ZoneSummary = new ZoneSummaryInfo();
        public SelectionInfo Selection = new SelectionInfo();
        public List<AlertItem> Alerts = new List<AlertItem>();
        public List<TickerItem> LogTicker = new List<TickerItem>();
        public List<ObjectiveItem> Objectives = new List<ObjectiveItem>();
        public CombineInfo Combine = new CombineInfo();
        public List<BuildCardInfo> BuildCards = new List<BuildCardInfo>();
        public List<UnitCardInfo> UnitCards = new List<UnitCardInfo>();
        public List<SiteCardInfo> SiteCards = new List<SiteCardInfo>();
        public List<RecipeCardInfo> RecipeCards = new List<RecipeCardInfo>();
        public List<TechCardInfo> TechCards = new List<TechCardInfo>();
        public List<ProjectCardInfo> RegionProjectCards = new List<ProjectCardInfo>();
        public List<ProjectCardInfo> CountryProjectCards = new List<ProjectCardInfo>();
        public List<ProjectCardInfo> ContinentProjectCards = new List<ProjectCardInfo>();
        public List<ProjectCardInfo> GlobalProjectCards = new List<ProjectCardInfo>();
        public List<ConvoyUnitCardInfo> ConvoyUnitCards = new List<ConvoyUnitCardInfo>();
        public List<ConvoyCardInfo> ConvoyCards = new List<ConvoyCardInfo>();
        public List<FreightCardInfo> FreightCards = new List<FreightCardInfo>();
        public List<LiftCardInfo> LiftCards = new List<LiftCardInfo>();
        public CyberTeamCardInfo CyberTeamCard = new CyberTeamCardInfo();
        public RrgInfo RrgInfo = new RrgInfo();
        public ReconFlightInfo ReconFlightInfo = new ReconFlightInfo();
        public TfInfo TfInfo = new TfInfo();
        public StrategicSnapshot Strategic = new StrategicSnapshot();
        public CyberPanelInfo Cyber = new CyberPanelInfo();
        public List<GlobalAttackCardInfo> GlobalCards = new List<GlobalAttackCardInfo>();
        public string LockHint = "";
        public string ContextHint = "Right-click: order \u00b7 Wheel: zoom \u00b7 Q/E orbit \u00b7 R/F tilt \u00b7 Space pause";

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["command_level"] = CommandLevel; d["command_level_label"] = CommandLevelLabel; d["tick"] = Tick; d["t"] = T;
            d["day"] = Day; d["time_min"] = TimeMin; d["clock_text"] = ClockText; d["speed"] = Speed; d["paused"] = Paused; d["outcome"] = Outcome;
            d["focus_zone_id"] = FocusZoneId; d["focus_region_id"] = FocusRegionId; d["focus_country_id"] = FocusCountryId; d["focus_continent_id"] = FocusContinentId;
            d["zone_name"] = ZoneName; d["region_name"] = RegionName; d["country_name"] = CountryName; d["continent_name"] = ContinentName;
            d["biome"] = Biome; d["kind"] = Kind;
            d["resource_keys"] = Jv.Arr(ResourceKeys); d["stock"] = Jv.Arr(Stock); d["cap"] = Jv.Arr(Cap); d["net_per_day"] = Jv.Arr(NetPerDay);
            d["control"] = Control; d["stability"] = Stability; d["threat"] = Threat; d["control_star"] = ControlStar;
            d["power_supply"] = PowerSupply; d["power_demand"] = PowerDemand; d["power_eff"] = PowerEff;
            d["interdiction"] = Interdiction; d["intel"] = Intel; d["cyber_threat"] = CyberThreat; d["cyber_defence"] = CyberDefence;
            d["rogue_tier"] = RogueTier; d["escalation"] = Escalation; d["escalation_target"] = EscalationTarget; d["deterrence"] = Deterrence;
            d["rogue_capacity"] = RogueCapacity; d["gri"] = Gri;
            Dictionary<string, object> gb = new Dictionary<string, object>();
            gb["territory"] = GriBreakdown.Territory; gb["stability"] = GriBreakdown.Stability; gb["logistics"] = GriBreakdown.Logistics;
            gb["infrastructure"] = GriBreakdown.Infrastructure; gb["containment"] = GriBreakdown.Containment; gb["total"] = GriBreakdown.Total;
            d["gri_breakdown"] = gb;
            d["secured_zones_in_region"] = SecuredZonesInRegion; d["secured_regions_in_country"] = SecuredRegionsInCountry;
            d["combined_countries_in_continent"] = CombinedCountriesInContinent; d["combined_continents_count"] = CombinedContinentsCount;
            d["zone_state"] = ZoneState; d["zone_mode"] = ZoneMode;
            d["zone_summary"] = ZoneSummary != null ? ZoneSummary.ToDict() : null;
            d["selection"] = Selection != null ? Selection.ToDict() : null;
            List<object> al = new List<object>();
            for (int i = 0; i < Alerts.Count; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["priority"] = Alerts[i].Priority; o["severity"] = Alerts[i].Severity; o["kind"] = Alerts[i].Kind; o["text"] = Alerts[i].Text;
                o["zone_id"] = Alerts[i].ZoneId; o["region_id"] = Alerts[i].RegionId; o["country_id"] = Alerts[i].CountryId; o["until"] = Alerts[i].Until;
                al.Add(o);
            }
            d["alerts"] = al;
            List<object> lt = new List<object>();
            for (int i = 0; i < LogTicker.Count; i++) { Dictionary<string, object> o = new Dictionary<string, object>(); o["kind"] = LogTicker[i].Kind; o["text"] = LogTicker[i].Text; lt.Add(o); }
            d["log_ticker"] = lt;
            List<object> ob = new List<object>();
            for (int i = 0; i < Objectives.Count; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["index"] = Objectives[i].Index; o["text"] = Objectives[i].Text; o["done"] = Objectives[i].Done; o["active"] = Objectives[i].Active; ob.Add(o);
            }
            d["objectives"] = ob;
            d["combine"] = Combine != null ? Combine.ToDict() : null;
            d["build_cards"] = Cards(BuildCards); d["unit_cards"] = Cards(UnitCards); d["site_cards"] = Cards(SiteCards);
            d["recipe_cards"] = Cards(RecipeCards); d["tech_cards"] = Cards(TechCards);
            d["region_project_cards"] = Cards(RegionProjectCards); d["country_project_cards"] = Cards(CountryProjectCards);
            d["continent_project_cards"] = Cards(ContinentProjectCards); d["global_project_cards"] = Cards(GlobalProjectCards);
            d["convoy_unit_cards"] = Cards(ConvoyUnitCards); d["convoy_cards"] = Cards(ConvoyCards);
            d["freight_cards"] = Cards(FreightCards); d["lift_cards"] = Cards(LiftCards);
            d["cyber_team_card"] = CyberTeamCard != null ? CyberTeamCard.ToDict() : null;
            d["rrg_info"] = RrgInfo != null ? RrgInfo.ToDict() : null;
            d["recon_flight_info"] = ReconFlightInfo != null ? ReconFlightInfo.ToDict() : null;
            d["tf_info"] = TfInfo != null ? TfInfo.ToDict() : null;
            d["strategic"] = Strategic != null ? Strategic.ToDict() : null;
            d["cyber"] = Cyber != null ? Cyber.ToDict() : null;
            List<object> gc = new List<object>();
            for (int i = 0; i < GlobalCards.Count; i++) gc.Add(GlobalCards[i].ToDict());
            d["global_cards"] = gc;
            d["lock_hint"] = LockHint; d["context_hint"] = ContextHint;
            return d;
        }

        static List<object> Cards(List<BuildCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<UnitCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<SiteCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<RecipeCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<TechCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<ProjectCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<ConvoyUnitCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<ConvoyCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<FreightCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
        static List<object> Cards(List<LiftCardInfo> list) { List<object> l = new List<object>(); for (int i = 0; i < list.Count; i++) l.Add(list[i].ToDict()); return l; }
    }

    public partial class RecoverySim
    {
        // ================================================================== World cache & basic getters
        public WorldData GetWorld(int zoneId)
        {
            if (zoneId < 0 || zoneId >= Ids.ZoneCount) return null;
            WorldData w = _worlds[zoneId];
            if (w != null) return w;
            ZoneState z = _state.Zones[zoneId];
            w = WorldGen.BuildBase(_state.Meta.CampaignSeed, z.C, z.K, z.R, z.Z);
            _worlds[zoneId] = w;
            return w;
        }

        public ZoneState GetZone(int zoneId) { int i = FindZoneIndex(zoneId); return i >= 0 ? _state.Zones[i] : null; }
        public RegionState GetRegion(int regionId) { return (regionId >= 0 && regionId < _state.Regions.Count) ? _state.Regions[regionId] : null; }
        public CountryState GetCountry(int countryId) { return (countryId >= 0 && countryId < _state.Countries.Count) ? _state.Countries[countryId] : null; }
        public ContinentState GetContinent(int c) { return (c >= 0 && c < _state.Continents.Count) ? _state.Continents[c] : null; }

        public bool HasTech(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            List<string> done = _state.Techs.Done;
            for (int i = 0; i < done.Count; i++) if (done[i] == key) return true;
            return false;
        }

        public int DirectZoneId()
        {
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                if (z.Mode == "Direct" && z.Established && (z.State == "Active" || z.State == "Secured" || z.State == "Contested")) return z.Id;
            }
            return -1;
        }

        public int SecuredZones(int regionId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return 0;
            int n = 0;
            for (int z = 0; z < 5; z++) if (_state.Zones[Ids.ZoneIdOfRegionSlot(regionId, z)].State == "Secured") n++;
            return n;
        }

        public int SecuredRegions(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return 0;
            int n = 0;
            for (int r = 0; r < 3; r++) if (SecuredZones(countryId * 3 + r) == 5) n++;
            return n;
        }

        public int CombinedCountries(int continentId)
        {
            if (continentId < 0 || continentId >= Ids.Continents) return 0;
            int n = 0;
            for (int k = 0; k < 3; k++) if (_state.Countries[continentId * 3 + k].Combined) n++;
            return n;
        }

        public int CombinedContinents()
        {
            int n = 0;
            for (int c = 0; c < Ids.Continents; c++) if (_state.Continents[c].Combined) n++;
            return n;
        }

        public double RegionControl(int regionId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return 0;
            double sum = 0; int sec = 0;
            for (int z = 0; z < 5; z++)
            {
                ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(regionId, z)];
                if (zn.State == "Locked" || zn.State == "Unentered") sum += 10.0; else sum += zn.Control;
                if (zn.State == "Secured") sec++;
            }
            return 0.6 * (sum / 5.0) + 0.4 * 100.0 * sec / 5.0;
        }

        public double ControlStar(int zoneId) { ZoneState z = GetZone(zoneId); return z != null ? ControlStarOf(z) : 0; }
        public double PowerSupply(int zoneId) { ZoneState z = GetZone(zoneId); return z != null ? PowerSupplyOf(z) : 0; }
        public double PowerDemand(int zoneId) { ZoneState z = GetZone(zoneId); return z != null ? PowerDemandOf(z) : 0; }
        public double PowerEff(int zoneId) { ZoneState z = GetZone(zoneId); return z != null ? PowerEffOf(z) : 1; }

        public int RogueTier()
        {
            int t = (int)Math.Floor(_state.Globe.Escalation / 20.0);
            if (t < 0) t = 0; if (t > 4) t = 4;
            return t;
        }

        public double EscalationTarget()
        {
            int L = _state.Meta.CommandLevel;
            double g = Gri();
            return Num.Clamp(T.ESC_BASE + T.ESC_L * L + T.ESC_GRI * g - T.ESC_DET * Deterrence(), 0.0, 100.0);
        }

        public int Deterrence()
        {
            int d = 0;
            // nat_deterrent built in a combined country
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];
                if (co.Combined && co.ProjectsDone.Contains("nat_deterrent")) { d++; break; }
            }
            for (int i = 0; i < _state.Continents.Count; i++)
            {
                ContinentState ct = _state.Continents[i];
                if (ct.Combined && ct.ProjectsDone.Contains("cont_deterrent")) { d++; break; }
            }
            if (_state.Globe.ProjectsDone.Contains("glob_stability_force")) d++;
            if (d > 3) d = 3;
            return d;
        }

        public double Gri() { return ComputeGri(true); }
        public GriBreakdown GetGri() { return GriCore(true); }

        public double CyberDefence(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return 0;
            int comms = 0, nodes = 0;
            for (int zi = 0; zi < 15; zi++)
            {
                ZoneState z = _state.Zones[countryId * 15 + zi];
                if (IsAlive(z, "comms") && PowerEffOf(z) > 0) comms++;
                SiteState cn = KeySiteOf(z, "comms_node");
                if (cn != null && cn.State == "Restored") nodes++;
            }
            CountryState co = _state.Countries[countryId];
            double cd = 10 + 2 * Math.Min(10, comms) + 2 * Math.Min(4, nodes) + (HasTech("cyber_command") ? 15 : 0)
                + (HasTech("signal_corps") ? 8 : 0) + 10 * Math.Min(3, co.CyberTeams) + (co.ProjectsDone.Contains("nat_ledger") ? 10 : 0);
            return Num.Clamp(cd, 0.0, 100.0);
        }

        public double CyberAttackPower(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return 0;
            CountryState co = _state.Countries[countryId];
            return 25.0 + 0.5 * co.CyberThreat + 5.0 * RogueTier();
        }

        public int ConvoySlots(int regionId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return 0;
            RegionState reg = _state.Regions[regionId];
            int slots = 2 + (HasTech("convoy_doctrine") ? 1 : 0) + (reg.ProjectsDone.Contains("hub_expansion") ? 1 : 0) + (HasTech("joint_logistics") ? 1 : 0)
                + (int)Math.Floor(Math.Max(0, SecuredZones(regionId) - 3) / 2.0);
            return Num.ClampInt(slots, 2, 6);
        }

        public int TfCap() { return 1 + _state.Meta.CommandLevel + (HasTech("joint_logistics") ? 1 : 0) + (HasTech("unified_command") ? 1 : 0); }

        public int TfUsed()
        {
            int n = 0;
            for (int i = 0; i < _state.Zones.Count; i++) if (_state.Zones[i].State == "Operation") n++;
            n += _state.Globe.TfOps.Count;
            return n;
        }

        public int MotorPoolCount(int regionId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return 0;
            return _state.Regions[regionId].ConvoyUnits.Count;
        }

        public double EdgeRisk(int regionId, int edge)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || edge < 0 || edge >= Ids.EdgeCount) return 0;
            // current-modifier road risk (no night unless the current clock is night; planner/convoy passes explicit night)
            return EdgeRiskCalc(_state.Regions[regionId], edge, false, IsNightNow());
        }

        public double AmbushPower(int regionId, int edge, bool airlift, bool night, int[] escorts, bool consumeAirCover)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || edge < 0 || edge >= Ids.EdgeCount) return 0;
            return AmbushPowerCalc(_state.Regions[regionId], edge, airlift, night);
        }

        public double EscortPower(int regionId, int edge, int[] escorts)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return 0;
            return EscortPowerCalc(_state.Regions[regionId], edge, escorts);
        }

        // ================================================================== Combine readiness / refusals
        /// <summary>scope: 0 = region, 1 = country, 2 = continent, 3 = globe (TECH_SPEC 4.4: int scope, int id).</summary>
        public string CombineDeniedReason(int scope, int id)
        {
            int L = _state.Meta.CommandLevel;
            if (scope == 0)
            {
                if (id < 0 || id >= Ids.RegionCount) return "Target zone is not reachable.";
                RegionState reg = _state.Regions[id];
                if (reg.Combined) return "Already combined.";
                if (!HasTech("regional_net")) return "Combine denied: research Regional Command Net.";
                bool hubOk = reg.HubZone >= 0 && IsAlive(_state.Zones[reg.HubZone], "hub") && _state.Zones[reg.HubZone].State == "Secured";
                if (!hubOk) return "Combine denied: build a Regional Hub.";
                int contiguous = ContiguousSecuredCount(id);
                if (contiguous < 3) return "Combine denied: need 3 contiguous Secured zones (" + contiguous + "/3).";
                return "";
            }
            if (scope == 1)
            {
                if (id < 0 || id >= Ids.CountryCount) return "Target zone is not reachable.";
                CountryState co = _state.Countries[id];
                if (co.Combined) return "Already combined.";
                if (L < 1 || !HasTech("national_authority")) return "Combine denied: research National Command Authority.";
                int regionsSec = SecuredRegions(id);
                int zonesSec = 0;
                for (int zi = 0; zi < 15; zi++) if (_state.Zones[id * 15 + zi].State == "Secured") zonesSec++;
                if (regionsSec < 3) return "Combine denied: " + regionsSec + "/3 regions Secured (" + zonesSec + "/15 zones).";
                return "";
            }
            if (scope == 2)
            {
                if (id < 0 || id >= Ids.Continents) return "Target zone is not reachable.";
                ContinentState ct = _state.Continents[id];
                if (ct.Combined) return "Already combined.";
                if (L < 2 || !HasTech("continental_charter")) return "Combine denied: research Continental Command Charter.";
                int cc = CombinedCountries(id);
                if (cc < 2) return "Combine denied: " + cc + "/2 countries Secured.";
                return "";
            }
            if (scope == 3)
            {
                if (_state.Globe.Combined) return "Already combined.";
                if (L < 3 || !HasTech("global_mandate")) return "Combine denied: research Global Recovery Mandate.";
                int cc = CombinedContinents();
                if (cc < 2) return "Combine denied: " + cc + "/2 continents combined.";
                return "";
            }
            return "";
        }

        public string ProjectDisabledReason(string key, int scopeId)
        {
            ProjectDef pd = T.Project(key);
            if (pd == null) return "Unknown project.";
            int L = _state.Meta.CommandLevel;
            if (pd.Scope == "region")
            {
                if (L < 1) return "Requires Regional Command.";
                if (scopeId < 0 || scopeId >= Ids.RegionCount) return "Target zone is not reachable.";
                RegionState reg = _state.Regions[scopeId];
                if (!reg.Combined) return "Requires Regional Command.";
                if (reg.ActiveProject != null && reg.ActiveProject.Length > 0) return "Project in progress.";
                if (pd.Key == "hub_expansion" && reg.ProjectsDone.Contains("hub_expansion")) return "Already built.";
                if (pd.PrereqTech != null && pd.PrereqTech.Length > 0 && !HasTech(pd.PrereqTech)) return "Requires tech: " + TechName(pd.PrereqTech) + ".";
                int hz = reg.HubZone;
                if (hz < 0) return "Requires Regional Hub.";
                if (!CanAffordStock(_state.Zones[hz].Stock, pd.Cost)) return "Not enough resources.";
                return "";
            }
            if (pd.Scope == "country")
            {
                if (scopeId < 0 || scopeId >= Ids.CountryCount) return "Target zone is not reachable.";
                CountryState co = _state.Countries[scopeId];
                if (!co.Combined || !CountryNationalPostAlive(co)) return "No National Command Post.";
                if (pd.PrereqTech != null && pd.PrereqTech.Length > 0 && !HasTech(pd.PrereqTech)) return "Requires tech: " + TechName(pd.PrereqTech) + ".";
                if (co.ActiveProject != null && co.ActiveProject.Length > 0) return "Project in progress.";
                if (co.ProjectsDone.Contains(key)) return "Already built.";
                if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, pd.Cost)) return "Not enough resources.";
                return "";
            }
            if (pd.Scope == "continent")
            {
                if (scopeId < 0 || scopeId >= Ids.Continents) return "Target zone is not reachable.";
                ContinentState ct = _state.Continents[scopeId];
                if (!ct.Combined) return "Requires Continental Command.";
                if (ct.ActiveProject != null && ct.ActiveProject.Length > 0) return "Project in progress.";
                if (ct.ProjectsDone.Contains(key)) return "Already built.";
                CountryState payer = LargestCountryInContinent(scopeId);
                if (payer == null) return Balance.Refusals.NoNationalCommandPost;
                if (!CanAffordStock(_state.Zones[payer.CapitalZone].Stock, pd.Cost)) return Balance.Refusals.NotEnoughResources;
                return "";
            }
            // Global projects (C18: paid from Global Reserve; ordered at L = 4)
            if (_state.Globe.ProjectsDone.Contains(key)) return "Already built.";
            if (L < 4 || !_state.Globe.Combined) return "Requires Global Command.";
            if (_state.Globe.ActiveProject != null && _state.Globe.ActiveProject.Length > 0) return "Project in progress.";
            if (!CanAffordStock(_state.Globe.Reserve, pd.Cost)) return Balance.Refusals.NotEnoughResources;
            return "";
        }

        public string ConvoyDisabledReason(int regionId, int? transportKindHint)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return "Target zone is not reachable.";
            RegionState reg = _state.Regions[regionId];
            if (!reg.Combined) return "Requires Regional Command.";
            ZoneState hub = HubZoneOf(reg);
            if (hub == null) return Balance.Refusals.RequiresBuilt("Regional Hub");
            ConvoyUnitDef ud = null;
            if (transportKindHint.HasValue)
            {
                int idx = transportKindHint.Value;
                if (idx < 0 || idx >= Balance.Convoys.All.Length) return "Unknown convoy unit.";
                ud = Balance.Convoys.All[idx];
                if (ud.PrereqTech != null && ud.PrereqTech.Length > 0 && !HasTech(ud.PrereqTech))
                    return Balance.Refusals.RequiresTech(TechName(ud.PrereqTech));
            }
            if (reg.ConvoyUnits.Count >= Balance.Regional.MOTOR_POOL_CAP)
                return "Motor pool full (" + Balance.Regional.MOTOR_POOL_CAP + ").";
            if (ud != null && !CanAffordStock(hub.Stock, ud.Cost)) return Balance.Refusals.NotEnoughResources;
            return "";
        }

        static string ConvoyRouteText(ConvoyOrder c)
        {
            return CampaignNames.ZoneNameById(c.Origin) + " \u2192 " + CampaignNames.ZoneNameById(c.Dest);
        }

        static ConvoyCardInfo ConvoyCardOf(ConvoyOrder c)
        {
            ConvoyCardInfo ci = new ConvoyCardInfo();
            ci.Id = c.Id; ci.Route = ConvoyRouteText(c); ci.Status = c.Status ?? "";
            return ci;
        }

        internal static string TechName(string key)
        {
            TechDef td = T.Tech(key);
            return td != null ? td.Name : key;
        }

        // ================================================================== Alerts (GDD 11.4)
        public List<AlertItem> GetAlerts()
        {
            List<AlertItem> list = new List<AlertItem>();
            ZoneState focus = GetZone(_state.Meta.FocusZone);
            int L = _state.Meta.CommandLevel;
            int dz = DirectZoneId();

            // Priority 5 / 6 / 7 / 8 / 9: zone-scoped alerts in zone id order
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                bool established = z.Established;
                if (!established) continue;
                // 5 (red): lapsed to Contested / HQ destroyed
                if (z.State == "Contested")
                {
                    AlertItem a = NewAlert(5, "red", "zone_contested", z.Name + " LOST SECURED STATUS (control " + ((int)Math.Floor(z.Control)) + ")", z.Id);
                    list.Add(a);
                }
                bool hqDestroyed = false;
                for (int b = 0; b < z.Buildings.Count; b++) if (z.Buildings[b].Type == "hq" && z.Buildings[b].Destroyed) hqDestroyed = true;
                if (hqDestroyed && !IsAlive(z, "hq"))
                {
                    AlertItem a = NewAlert(5, "red", "hq_destroyed", z.Name + ": HQ destroyed", z.Id);
                    list.Add(a);
                }
                // 6 (red): raiders present and out of ammo
                int raiders = RaiderAliveCount(z);
                if (raiders > 0 && z.Stock[T.AMMO] <= 1e-9)
                {
                    AlertItem a = NewAlert(6, "red", "out_of_ammo", z.Name + ": OUT OF AMMO \u2014 defenders cannot fire", z.Id);
                    list.Add(a);
                }
                // 7 (amber): power deficit
                double demand = PowerDemandOf(z);
                double eff = PowerEffOf(z);
                if (demand > 0 && eff < 1.0)
                {
                    double supply = PowerSupplyOf(z);
                    string txt = z.Name + ": POWER DEFICIT " + Fmt1(supply) + "/" + Fmt1(demand) + " \u2014 output \u00d7" + Fmt2(eff);
                    AlertItem a = NewAlert(7, "amber", "power_deficit", txt, z.Id);
                    list.Add(a);
                }
                // 8 (amber): cannot afford rebuild
                if (z.RebuildQueue.Count > 0 && z.RebuildQueue[0].Left <= 0)
                {
                    BuildingDef bd = T.Building(z.RebuildQueue[0].Type);
                    if (bd != null && !CanAffordStock(z.Stock, bd.Cost))
                    {
                        AlertItem a = NewAlert(8, "amber", "rebuild_unaffordable", z.Name + ": cannot afford rebuild of " + bd.Name + ".", z.Id);
                        list.Add(a);
                    }
                }
                // 9 (amber): storage overflow this day
                if (z.OverflowLoggedToday && z.LastOverflowText != null && z.LastOverflowText.Length > 0)
                {
                    AlertItem a = NewAlert(9, "amber", "overflow", z.LastOverflowText, z.Id);
                    list.Add(a);
                }
            }

            // Priority 1 (red): cyber attack pending/revealed/active in the focused country (GDD 11.4)
            CountryState fco = _state.Countries[Ids.CountryOfZone(Num.ClampInt(_state.Meta.FocusZone, 0, Ids.ZoneCount - 1))];
            if (fco != null)
            {
                int alZone = fco.CapitalZone >= 0 ? fco.CapitalZone : -1;
                if (fco.Pending != null && !fco.Pending.Ended)
                {
                    int secs = (int)Math.Ceiling(Math.Max(0.0, fco.Pending.Left) - 1e-9);
                    AlertItem a = NewAlert(1, "red", "cyber_pending", "CYBER: " + CyberNameOf(fco.Pending.Kind) + " \u2192 " + CyberTargetText(fco, fco.Pending) + " (" + secs + " s)", alZone);
                    list.Add(a);
                }
                CyberAttack ca = ActiveAttackOfCountry(fco.Id);
                if (ca != null && ca.Revealed)
                {
                    int secs = (int)Math.Ceiling(Math.Max(0.0, ca.Left) - 1e-9);
                    AlertItem a = NewAlert(1, "red", "cyber_attack", "CYBER: " + CyberNameOf(ca.Kind) + " \u2192 " + CyberTargetText(fco, ca) + " (" + secs + " s)", alZone);
                    list.Add(a);
                }
            }

            // Priority 3 (red): raid wave alive in the Direct zone, or inbound warning
            if (dz >= 0)
            {
                ZoneState z = _state.Zones[dz];
                int alive = RaiderAliveCount(z);
                if (alive > 0)
                {
                    int carrying = 0;
                    for (int i = 0; i < z.Raiders.Count; i++)
                    {
                        RaiderState r = z.Raiders[i];
                        if (r.Hp > 0 && Total8(r.Cargo) > 1e-9) carrying++;
                    }
                    AlertItem a = NewAlert(3, "red", "raid", "RAID: " + alive + " hostiles in " + z.Name + " \u2014 " + carrying + " carrying loot", z.Id);
                    list.Add(a);
                }
                else
                {
                    double warnRange = RaidWarnRange(z);
                    if (warnRange > 0 && z.Raid.Timer <= warnRange && z.Raid.PlannedComp != null && z.Raid.PlannedComp.Length > 0)
                    {
                        int secs = (int)Math.Ceiling(Math.Max(0.0, z.Raid.Timer) - 1e-9);
                        bool drone = HasAliveKind(z, "drone");
                        int gate = Num.ClampInt(z.Raid.PlannedGate, 0, 3);
                        string txt;
                        if (drone) txt = "RAID INBOUND \u2014 " + z.Raid.PlannedComp + " from " + GateNames[gate] + " in " + secs + " s";
                        else txt = "RAID INBOUND \u2014 ~" + z.Raid.PlannedBudget + " from " + GateNames[gate] + " in " + secs + " s";
                        AlertItem a = NewAlert(3, "red", "raid_inbound", txt, z.Id);
                        list.Add(a);
                    }
                }
            }

            // Stable sort by priority (insertion order preserved for ties)
            List<AlertItem> sorted = new List<AlertItem>();
            for (int p = 1; p <= 12; p++)
                for (int i = 0; i < list.Count; i++) if (list[i].Priority == p) sorted.Add(list[i]);
            return sorted;
        }

        static AlertItem NewAlert(int priority, string severity, string kind, string text, int zoneId)
        {
            AlertItem a = new AlertItem();
            a.Priority = priority; a.Severity = severity; a.Kind = kind; a.Text = text; a.ZoneId = zoneId;
            a.RegionId = zoneId >= 0 ? Ids.RegionOfZone(zoneId) : -1;
            a.CountryId = zoneId >= 0 ? Ids.CountryOfZone(zoneId) : -1;
            a.Until = 0;
            return a;
        }

        internal static bool HasAliveKind(ZoneState z, string kind)
        {
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0 && z.Units[i].Kind == kind) return true;
            return false;
        }

        /// <summary>Raid pre-warning range: 45 s with a drone alive, 30 s with built+powered Comms, else 0 (GDD 5.6).</summary>
        internal double RaidWarnRange(ZoneState z)
        {
            // GDD 7.4 drone_jam: Comms early raid warning disabled (0 s); frequency_hopping keeps the Comms warning.
            // DRONE units are grounded under jamming, so no drone 45 s warning either while jammed.
            bool jam = RegionUnderDroneJam(Ids.RegionOfZone(z.Id));
            if (jam && !HasTech("frequency_hopping")) return 0.0;
            if (!jam && z.Raiders != null && HasAliveKind(z, "drone")) return T.RAID_WARN_RANGE_DRONE;
            if (IsAlive(z, "comms") && PowerEffOf(z) > 0) return T.RAID_WARN_RANGE;
            return 0;
        }

        public string AlertText()
        {
            List<AlertItem> a = GetAlerts();
            return a.Count > 0 ? a[0].Text : "";
        }

        /// <summary>Raid banner / telegraph text for the Direct zone (GDD 5.6); "" when no warning is active.</summary>
        public string RaidTelegraphText()
        {
            int dz = DirectZoneId();
            if (dz < 0) return "";
            ZoneState z = _state.Zones[dz];
            if (RaiderAliveCount(z) > 0) return "";
            if (z.Raid.PlannedComp == null || z.Raid.PlannedComp.Length == 0) return "";
            double range = RaidWarnRange(z);
            if (range <= 0 || z.Raid.Timer > range) return "";
            int secs = (int)Math.Ceiling(Math.Max(0.0, z.Raid.Timer) - 1e-9);
            int gate = Num.ClampInt(z.Raid.PlannedGate, 0, 3);
            if (HasAliveKind(z, "drone"))
                return "RAID INBOUND \u2014 " + z.Raid.PlannedComp + " from the " + GateNames[gate] + " gate in " + secs + " s";
            return "RAID INBOUND \u2014 ~" + z.Raid.PlannedBudget + " strength from the " + GateNames[gate] + " gate in " + secs + " s";
        }

        // ================================================================== Objectives (GDD 14.1)
        static readonly string[] ObjectiveTexts = new string[]
        {
            "Place & build a Command Post (HQ)",
            "Recover 2 sites with ENG-1",
            "Bank a haul at a Depot/HQ/Camp",
            "Build a Power Plant and a Water Reclaimer",
            "Build Barracks & a Defence Tower; train a Security Squad",
            "Recover & Restore a Key Site",
            "Repel a raid wave (zero escapes)",
            "Reach Secured",
            "Research Regional Command Net & build a Regional Hub"
        };

        public List<ObjectiveItem> Objectives()
        {
            List<ObjectiveItem> list = new List<ObjectiveItem>();
            bool[] f = _state.Meta.ObjectivesFlags;
            bool activeSet = false;
            for (int i = 0; i < Balance.OBJECTIVE_COUNT; i++)
            {
                ObjectiveItem o = new ObjectiveItem();
                o.Index = i + 1;
                o.Text = ObjectiveTexts[i];
                o.Done = f != null && i < f.Length && f[i];
                if (!o.Done && !activeSet) { o.Active = true; activeSet = true; }
                list.Add(o);
            }
            // Combine checklist items
            int rid = Ids.RegionOfZone(_state.Meta.FocusZone);
            RegionState reg = _state.Regions[rid];
            int contig = ContiguousSecuredCount(rid);
            list.Add(CombineObjective(10, "Research Regional Command Net", HasTech("regional_net")));
            list.Add(CombineObjective(11, "Build a Regional Hub", reg != null && reg.HubZone >= 0 && IsAlive(_state.Zones[reg.HubZone], "hub")));
            list.Add(CombineObjective(12, "3 contiguous Secured zones (" + contig + "/3)", contig >= 3));
            return list;
        }

        static ObjectiveItem CombineObjective(int index, string text, bool done)
        {
            ObjectiveItem o = new ObjectiveItem();
            o.Index = index; o.Text = text; o.Done = done; o.Active = false;
            return o;
        }

        public string ObjectivesText()
        {
            List<ObjectiveItem> list = Objectives();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(list[i].Done ? "[x] " : "[ ] ").Append(list[i].Index).Append(". ").Append(list[i].Text);
            }
            return sb.ToString();
        }

        // ================================================================== HUD snapshot (TECH_SPEC 4.5)
        public string NextTierRequirementText()
        {
            int L = _state.Meta.CommandLevel;
            if (L == 0)
            {
                RegionState reg = _state.Regions[Ids.RegionOfZone(_state.Meta.FocusZone)];
                bool hub = reg != null && reg.HubZone >= 0 && IsAlive(_state.Zones[reg.HubZone], "hub");
                if (!hub) return "REGIONAL VIEW LOCKED \u2014 build a Regional Hub (requires Regional Command Net).";
                int contig = ContiguousSecuredCount(reg.Id);
                return "REGIONAL VIEW LOCKED \u2014 combine a region (" + contig + "/3 contiguous Secured zones).";
            }
            if (L == 1) return "NATIONAL VIEW LOCKED \u2014 combine a country (0/3 regions secured).";
            if (L == 2) return "CONTINENTAL VIEW LOCKED \u2014 combine a continent (0/2 countries secured).";
            if (L == 3) return "GLOBAL VIEW LOCKED \u2014 combine the globe (0/2 continents combined).";
            return "";
        }

        public HudSnapshot GetHudSnapshot()
        {
            HudSnapshot h = new HudSnapshot();
            MetaState meta = _state.Meta;
            long tk = meta.Tick;
            double t = tk * DT;
            int totalMin = Balance.START_TIME_MIN + (int)Math.Floor(t * Balance.GAME_MIN_PER_SEC + 1e-9);
            int day = totalMin / Balance.DAY_MIN + 1;
            int mod = totalMin % Balance.DAY_MIN;
            if (mod < 0) mod += Balance.DAY_MIN;
            int hh = mod / 60, mm = mod % 60;
            h.CommandLevel = meta.CommandLevel;
            h.CommandLevelLabel = meta.CommandLevel == 0 ? "LOCAL" : meta.CommandLevel == 1 ? "REGIONAL" : meta.CommandLevel == 2 ? "NATIONAL" : meta.CommandLevel == 3 ? "CONTINENTAL" : "GLOBAL";
            h.Tick = tk; h.T = t; h.Day = day; h.TimeMin = mod;
            h.ClockText = "DAY " + day + " " + hh.ToString("00", CultureInfo.InvariantCulture) + ":" + mm.ToString("00", CultureInfo.InvariantCulture);
            h.Speed = meta.Speed; h.Paused = meta.Paused; h.Outcome = meta.Outcome ?? "playing";

            int fz = Num.ClampInt(meta.FocusZone, 0, Ids.ZoneCount - 1);
            ZoneState zone = _state.Zones[fz];
            RegionState reg = _state.Regions[Ids.RegionOfZone(fz)];
            CountryState co = _state.Countries[Ids.CountryOfZone(fz)];
            ContinentState ct = _state.Continents[Ids.ContinentOfZone(fz)];
            h.FocusZoneId = fz; h.FocusRegionId = reg.Id; h.FocusCountryId = co.Id; h.FocusContinentId = ct.Id;
            h.ZoneName = zone.Name; h.RegionName = reg.Name; h.CountryName = co.Name; h.ContinentName = ct.Name;
            h.Biome = zone.Biome; h.Kind = zone.Kind;

            // Resource chips: focused Direct zone (Local) or the tier's pool
            int dz = DirectZoneId();
            ZoneState chipZone = dz >= 0 ? _state.Zones[dz] : zone;
            double goodsCap, persCap; CapOf(chipZone, out goodsCap, out persCap);
            h.ResourceKeys = Balance.RESOURCE_KEYS;
            h.Stock = new double[8]; h.Cap = new double[8]; h.NetPerDay = new double[8];
            for (int k = 0; k < 8; k++) { h.Stock[k] = chipZone.Stock[k]; h.Cap[k] = k == T.PERS ? persCap : goodsCap; }
            FillNetPerDay(chipZone, h.NetPerDay);

            // Meters
            h.Control = zone.Control; h.Stability = zone.Stability; h.Threat = zone.Threat; h.ControlStar = ControlStarOf(zone);
            h.PowerSupply = PowerSupplyOf(zone); h.PowerDemand = PowerDemandOf(zone); h.PowerEff = PowerEffOf(zone);
            h.Interdiction = reg.Interdiction; h.Intel = reg.Intel;
            h.CyberThreat = co.CyberThreat; h.CyberDefence = CyberDefence(co.Id);
            h.RogueTier = RogueTier(); h.Escalation = _state.Globe.Escalation; h.EscalationTarget = EscalationTarget(); h.Deterrence = Deterrence();
            h.RogueCapacity = _state.Globe.RogueCapacity; h.Gri = Gri(); h.GriBreakdown = GetGri();
            h.SecuredZonesInRegion = SecuredZones(reg.Id); h.SecuredRegionsInCountry = SecuredRegions(co.Id);
            h.CombinedCountriesInContinent = CombinedCountries(ct.Id); h.CombinedContinentsCount = CombinedContinents();

            h.ZoneState = zone.State; h.ZoneMode = zone.Mode;
            h.ZoneSummary = BuildZoneSummary(zone);
            h.Selection = new SelectionInfo();
            h.Alerts = GetAlerts();
            // log ticker: last 3 lines
            h.LogTicker = new List<TickerItem>();
            int startLog = Math.Max(0, _state.Log.Count - 3);
            for (int i = startLog; i < _state.Log.Count; i++)
            {
                TickerItem ti = new TickerItem(); ti.Kind = _state.Log[i].Kind; ti.Text = _state.Log[i].Text;
                h.LogTicker.Add(ti);
            }
            h.Objectives = Objectives();
            h.Combine = BuildCombineInfo(fz);
            BuildCardsInto(h, chipZone);
            h.TechCards = BuildTechCards();
            h.RegionProjectCards = BuildProjectCards("region");
            h.CountryProjectCards = BuildProjectCards("country");
            h.ContinentProjectCards = BuildProjectCards("continent");
            h.GlobalProjectCards = BuildProjectCards("globe");
            h.ConvoyUnitCards = new List<ConvoyUnitCardInfo>();
            string[] cuKeys = new string[] { "truck", "heavy_truck", "airlift", "escort_apc" };
            string[] cuNames = new string[] { "Convoy Truck", "Heavy Truck", "Transport Helicopter", "APC Escort" };
            for (int i = 0; i < 4; i++)
            {
                ConvoyUnitCardInfo c = new ConvoyUnitCardInfo();
                c.Key = cuKeys[i]; c.Name = cuNames[i]; c.DisabledReason = ConvoyDisabledReason(reg.Id, i);
                c.Count = ConvoyUnitKindCount(reg, cuKeys[i]);
                h.ConvoyUnitCards.Add(c);
            }
            h.ConvoyCards = new List<ConvoyCardInfo>();
            for (int i = 0; i < reg.Convoys.Count; i++) h.ConvoyCards.Add(ConvoyCardOf(reg.Convoys[i]));
            h.FreightCards = new List<FreightCardInfo>();
            if (co.Freight != null) for (int i = 0; i < co.Freight.Count; i++) h.FreightCards.Add(FreightCardOf(co.Freight[i]));
            h.LiftCards = BuildLiftCards();
            CyberTeamCardInfo ctc = new CyberTeamCardInfo();
            ctc.Teams = co.CyberTeams; ctc.Max = Balance.Cyber.TEAM_MAX; ctc.TeamLeft = co.TeamLeft; h.CyberTeamCard = ctc;
            RrgInfo rr = new RrgInfo();
            rr.Charges = co.RrgCharges; rr.CooldownLeft = Math.Max(0.0, co.RrgReadyAt - t);
            rr.Ready = co.RrgCharges > 0 && t + 1e-9 >= co.RrgReadyAt; h.RrgInfo = rr;
            ReconFlightInfo rf = new ReconFlightInfo();
            rf.Available = co.Combined && CountryNationalPostAlive(co) && HasTech("rapid_response_wing") && reg.Opened
                && Ids.CountryOfZone(Ids.ZoneIdOfRegionSlot(reg.Id, 0)) == co.Id && !RegionUnderDroneJam(reg.Id);
            rf.Until = reg.ReconFlightUntil; h.ReconFlightInfo = rf;
            TfInfo tf = new TfInfo(); tf.Cap = TfCap(); tf.Used = TfUsed(); tf.Busy = new string[0]; h.TfInfo = tf;
            h.Strategic = BuildStrategic(fz);
            h.Cyber = BuildCyberPanel(co);
            h.GlobalCards = BuildGlobalCards();
            h.LockHint = "";
            h.ContextHint = meta.CommandLevel == 0 ? "Right-click: order \u00b7 Wheel: zoom \u00b7 Q/E orbit \u00b7 R/F tilt \u00b7 Space pause" : h.ContextHint;
            return h;
        }

        void FillNetPerDay(ZoneState z, double[] net)
        {
            double eff = PowerEffOf(z);
            int personnel = PersonnelOf(z);
            double needFood = Balance.NEED_FOOD_PER_PERS * personnel + Balance.NEED_FOOD_PER_POP * z.Pop;
            double needWater = Balance.NEED_WATER_PER_PERS * personnel + Balance.NEED_WATER_PER_POP * z.Pop * (HasTech("water_purification") ? Balance.WATER_PURIFY_NEED_MULT : 1.0);
            net[T.FOOD] = (IsAlive(z, "farm") ? Balance.FARM_OUTPUT * eff : 0) - needFood;
            net[T.WATER] = (IsAlive(z, "water") ? Balance.WATER_RECLAIMER_OUTPUT * (HasTech("water_purification") ? Balance.WATER_PURIFY_PROD_MULT : 1.0) * eff : 0)
                + ((KeySiteOf(z, "water_node") != null && KeySiteOf(z, "water_node").State == "Restored") ? Balance.KEY_WATER_OUTPUT : 0) - needWater;
            net[T.MED] = IsAlive(z, "clinic") ? Balance.CLINIC_OUTPUT * (HasTech("field_medicine") ? 4.0 / 3.0 : 1.0) * eff : 0;
            net[T.MATS] = IsAlive(z, "recovery") ? Balance.RECOVERY_CENTER_MATS * eff : 0;
            net[T.FUEL] = 0;
            net[T.AMMO] = IsAlive(z, "workshop") ? Balance.WORKSHOP_AMMO * eff : 0;
            net[T.PARTS] = IsAlive(z, "recovery") ? Balance.RECOVERY_CENTER_PARTS * eff : 0;
            net[T.PERS] = (z.Stability >= Balance.VOLUNTEER_STAB_MIN ? Balance.VOLUNTEER_PER_POP * z.Pop : Balance.VOLUNTEER_PER_POP * Balance.VOLUNTEER_LOW_MULT * z.Pop);
        }

        ZoneSummaryInfo BuildZoneSummary(ZoneState z)
        {
            ZoneSummaryInfo s = new ZoneSummaryInfo();
            s.State = z.State; s.Mode = z.Mode; s.Pop = z.Pop; s.PopInit = z.PopInit;
            s.Control = z.Control; s.Stability = z.Stability; s.Threat = z.Threat; s.ControlStar = ControlStarOf(z);
            s.Supply = PowerSupplyOf(z); s.Demand = PowerDemandOf(z); s.Eff = PowerEffOf(z);
            s.AutoHaul = z.AutoHaul; s.AutoSupply = z.AutoSupply; s.Posture = z.Posture;
            s.Garrison = new int[9]; for (int i = 0; i < 9; i++) s.Garrison[i] = z.Garrison[i];
            // Control* breakdown
            int k = KRestored(z);
            bool delegated = z.Mode != "Direct";
            int secAlive = delegated ? Math.Min(T.CTRL_SEC_CAP, (int)Math.Floor(GpPreOf(z) / 10.0)) : Math.Min(T.CTRL_SEC_CAP, SecAliveCount(z));
            int raiders = delegated ? 0 : RaiderAliveCount(z);
            s.ControlBreakdown = "base " + Fmt1(T.CTRL_BASE) + ", key nodes +" + Fmt1(T.CTRL_K * k) + ", HQ +" + Fmt1(T.CTRL_HQ * (IsAlive(z, "hq") ? 1 : 0))
                + ", depot +" + Fmt1(T.CTRL_DEPOT * (IsAlive(z, "depot") ? 1 : 0)) + ", comms +" + Fmt1(T.CTRL_COMMS * (IsAlive(z, "comms") ? 1 : 0))
                + ", towers +" + Fmt1(T.CTRL_TOWER * Math.Min(T.CTRL_TOWER_CAP, CountAlive(z, "tower"))) + ", SEC +" + Fmt1(T.CTRL_SEC * secAlive)
                + ", stability +" + Fmt1(T.CTRL_STAB * z.Stability) + ", threat " + Fmt1(T.CTRL_THREAT * z.Threat) + ", raiders " + Fmt1(T.CTRL_RAIDER * raiders)
                + (IsAlive(z, "natcap") ? ", natcap +10" : "") + " = " + Fmt1(s.ControlStar);
            // Daily delta breakdowns (informational estimates mirroring the daily tick)
            double eff = s.Eff;
            s.StabilityDeltaBreakdown = "HQ " + Fmt1((IsAlive(z, "hq") && z.Control >= T.STAB_HQ_CTRL) ? T.STAB_HQ : 0) + ", key nodes " + Fmt1(T.STAB_K * k)
                + ", water " + Fmt1((IsAlive(z, "water") && eff > 0) || (KeySiteOf(z, "water_node") != null && KeySiteOf(z, "water_node").State == "Restored") ? T.STAB_WATER : 0)
                + ", farm " + Fmt1(IsAlive(z, "farm") && eff > 0 ? T.STAB_FARM : 0)
                + ", clinic/med " + Fmt1((IsAlive(z, "clinic") && eff > 0) || HasAliveKind(z, "med") ? T.STAB_CLINIC : 0)
                + ", comms " + Fmt1(IsAlive(z, "comms") && eff > 0 ? T.STAB_COMMS : 0)
                + ", civic " + Fmt1((KeySiteOf(z, "civic_node") != null && KeySiteOf(z, "civic_node").State == "Restored") ? T.STAB_CIVIC : 0)
                + ", control>=70 " + Fmt1(z.Control >= 70 ? T.STAB_CTRL_HI : 0) + ", control<30 " + Fmt1(z.Control < 30 ? T.STAB_CTRL_LO : 0)
                + ", threat>30 " + Fmt1(z.Threat > 30 ? -T.STAB_THREAT_DRAG * (z.Threat - 30) : 0)
                + ", power " + Fmt1(eff < 1 ? T.STAB_POWER_DEFICIT : 0);
            double P = ThreatPressureP(z);
            int towers = Math.Min(T.CTRL_TOWER_CAP, CountAlive(z, "tower"));
            double dThreat = T.THREAT_BASE + T.THREAT_PER_P * P + T.THREAT_TOWER * towers + T.THREAT_SEC * secAlive
                + ((IsAlive(z, "comms") && eff > 0) ? T.THREAT_COMMS : 0) + (z.Control >= 70 ? T.THREAT_CTRL_HI : 0) + (k >= 4 ? T.THREAT_K4 : 0);
            s.ThreatDeltaBreakdown = "base +" + Fmt1(T.THREAT_BASE) + ", P=" + Fmt1(P) + " +" + Fmt2(T.THREAT_PER_P * P) + ", towers " + Fmt1(T.THREAT_TOWER * towers)
                + ", SEC " + Fmt1(T.THREAT_SEC * secAlive) + " = " + Fmt2(dThreat) + "/day";
            // Secured checklist (6)
            SecuredCheck[] checks = new SecuredCheck[6];
            checks[0] = Check("hq", "Command Post built & alive", IsAlive(z, "hq") ? 1 : 0, 1, IsAlive(z, "hq"));
            checks[1] = Check("depot", "Logistics Depot built & alive", IsAlive(z, "depot") ? 1 : 0, 1, IsAlive(z, "depot"));
            checks[2] = Check("control", "Control", z.Control, 75, z.Control >= 75.0);
            checks[3] = Check("stability", "Stability", z.Stability, 55, z.Stability >= 55.0);
            checks[4] = Check("threat", "Threat", z.Threat, 35, z.Threat <= 35.0);
            checks[5] = Check("key_nodes", "Key sites restored", k, 4, k == 4);
            s.SecuredChecks = checks;
            // Caches
            List<CacheInfo> caches = new List<CacheInfo>();
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState st = z.Sites[i];
                double total = CacheTotal(st);
                if (total <= 1e-9) continue;
                CacheInfo ci = new CacheInfo();
                ci.SiteId = st.Id; ci.Kind = st.Kind; ci.Total = total;
                for (int q = 0; q < 8; q++) ci.Items[q] = st.Cache[q];
                caches.Add(ci);
            }
            s.Caches = caches.ToArray();
            return s;
        }

        static SecuredCheck Check(string key, string label, double value, double need, bool ok)
        {
            SecuredCheck c = new SecuredCheck();
            c.Key = key; c.Label = label; c.Value = value; c.Need = need; c.Ok = ok;
            return c;
        }

        CombineInfo BuildCombineInfo(int focusZone)
        {
            CombineInfo ci = new CombineInfo();
            int rid = Ids.RegionOfZone(focusZone);
            RegionState reg = _state.Regions[rid];
            int contig = ContiguousSecuredCount(rid);
            bool hubOk = reg.HubZone >= 0 && IsAlive(_state.Zones[reg.HubZone], "hub");
            bool hubSecured = hubOk && _state.Zones[reg.HubZone].State == "Secured";
            ci.RegionReadiness = Math.Min(3, contig) + "/3";
            ci.RegionDeniedReason = CombineDeniedReason(0, rid);
            ci.RegionReady = ci.RegionDeniedReason.Length == 0;
            ci.RegionConditions = new CombineCondition[]
            {
                Cond("Regional Command Net", HasTech("regional_net"), HasTech("regional_net") ? "done" : "0/1"),
                Cond("Regional Hub (in a Secured zone)", hubOk, hubOk ? (hubSecured ? "1/1" : "not Secured") : "0/1"),
                Cond("3 contiguous Secured zones", contig >= 3, Math.Min(3, contig) + "/3")
            };
            int cid = Ids.CountryOfZone(focusZone);
            int regionsSec = SecuredRegions(cid);
            int zonesSec = 0;
            for (int zi = 0; zi < 15; zi++) if (_state.Zones[cid * 15 + zi].State == "Secured") zonesSec++;
            ci.CountryReadiness = regionsSec + "/3";
            ci.CountryDeniedReason = CombineDeniedReason(1, cid);
            ci.CountryReady = ci.CountryDeniedReason.Length == 0;
            ci.CountryConditions = new CombineCondition[]
            {
                Cond("National Command Authority", HasTech("national_authority"), HasTech("national_authority") ? "done" : "0/1"),
                Cond("3/3 regions Secured (15/15 zones)", regionsSec >= 3, regionsSec + "/3 regions, " + zonesSec + "/15 zones")
            };
            int ctid = Ids.ContinentOfZone(focusZone);
            int cc = CombinedCountries(ctid);
            ci.ContinentReadiness = Math.Min(2, cc) + "/2";
            ci.ContinentDeniedReason = CombineDeniedReason(2, ctid);
            ci.ContinentReady = ci.ContinentDeniedReason.Length == 0;
            ci.ContinentConditions = new CombineCondition[]
            {
                Cond("Continental Command Charter", HasTech("continental_charter"), HasTech("continental_charter") ? "done" : "0/1"),
                Cond("2 combined countries", cc >= 2, cc + "/2")
            };
            int ccs = CombinedContinents();
            ci.GlobeReadiness = Math.Min(2, ccs) + "/2";
            ci.GlobeDeniedReason = CombineDeniedReason(3, 0);
            ci.GlobeReady = ci.GlobeDeniedReason.Length == 0;
            ci.GlobeConditions = new CombineCondition[]
            {
                Cond("Global Recovery Mandate", HasTech("global_mandate"), HasTech("global_mandate") ? "done" : "0/1"),
                Cond("2 combined continents", ccs >= 2, ccs + "/2")
            };
            return ci;
        }

        static CombineCondition Cond(string label, bool ok, string progress)
        {
            CombineCondition c = new CombineCondition();
            c.Label = label; c.Ok = ok; c.Progress = progress;
            return c;
        }

        void BuildCardsInto(HudSnapshot h, ZoneState chipZone)
        {
            int zi = chipZone != null ? chipZone.Id : _state.Meta.FocusZone;
            ZoneState z = GetZone(zi);
            h.BuildCards = new List<BuildCardInfo>();
            for (int i = 0; i < T.Buildings.Length; i++)
            {
                BuildingDef d = T.Buildings[i];
                if (!d.Buildable) continue;
                BuildCardInfo c = new BuildCardInfo();
                c.Key = d.Key; c.Name = d.Name; c.Cost = d.Cost;
                c.Affordable = z != null && CanAffordStock(z.Stock, d.Cost);
                c.DisabledReason = BuildDisabledReason(zi, d.Key);
                c.PowerDraw = d.PowerDraw; c.PowerSupply = d.PowerSupply; c.BuildSecs = d.BuildSecs; c.Hp = d.Hp;
                c.BuiltCount = z != null ? CountAlive(z, d.Key) : 0;
                c.CapsText = CapsTextFor(d.Key);
                h.BuildCards.Add(c);
            }
            h.UnitCards = new List<UnitCardInfo>();
            BuildingState busyBarracks = z != null ? FirstAlive(z, "barracks") : null;
            BuildingState busyGarage = z != null ? FirstAlive(z, "garage") : null;
            BuildingState busyHelipad = z != null ? FirstAlive(z, "helipad") : null;
            for (int i = 0; i < T.Units.Length; i++)
            {
                UnitDef d = T.Units[i];
                UnitCardInfo c = new UnitCardInfo();
                c.Key = d.Key; c.Name = d.Name; c.Badge = d.Badge; c.Crew = d.Crew; c.Hp = d.Hp; c.Dmg = d.Dmg; c.Interval = d.Interval; c.Range = d.Range; c.Carry = d.Carry;
                c.Cost = d.Cost;
                c.DisabledReason = TrainDisabledReason(zi, d.Key);
                BuildingState tb = d.TrainBuilding == "barracks" ? busyBarracks : (d.TrainBuilding == "garage" ? busyGarage : busyHelipad);
                if (tb != null && tb.TrainLeft > 0 && tb.TrainKind != null && tb.TrainKind.Length > 0)
                {
                    c.Training = true; c.TrainLeft = tb.TrainLeft;
                    UnitDef td = T.Unit(tb.TrainKind);
                    c.Progress = td != null && td.TrainSecs > 0 ? Num.Clamp(1.0 - tb.TrainLeft / td.TrainSecs, 0.0, 1.0) : 0;
                }
                h.UnitCards.Add(c);
            }
            h.SiteCards = new List<SiteCardInfo>();
            if (z != null)
            {
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    SiteCardInfo c = new SiteCardInfo();
                    c.SiteId = s.Id; c.Kind = s.Kind; c.Name = SiteName(s); c.IsKey = s.Key; c.State = s.State;
                    c.Risk = s.Key ? T.KeyPoi(s.Kind).Risk : T.Poi(s.Kind).Risk;
                    c.CacheTotal = CacheTotal(s);
                    c.CanRecover = s.State == "Fresh";
                    c.CanRestore = s.Key && s.State == "Recovered" && CanAffordStock(z.Stock, T.KeyPoi(s.Kind).RestoreCost);
                    c.RestoreCost = s.Key ? T.KeyPoi(s.Kind).RestoreCost : new double[8];
                    c.WorkLeft = 0;
                    h.SiteCards.Add(c);
                }
            }
            h.RecipeCards = new List<RecipeCardInfo>();
            for (int i = 0; i < T.Recipes.Length; i++)
            {
                RecipeDef r = T.Recipes[i];
                RecipeCardInfo c = new RecipeCardInfo();
                c.Key = r.Key; c.Name = r.Name; c.Inputs = r.Inputs; c.Outputs = r.Outputs; c.WorkSecs = r.WorkSecs;
                c.DisabledReason = RecipeDisabledReason(z, r);
                h.RecipeCards.Add(c);
            }
        }

        static string CapsTextFor(string key)
        {
            switch (key)
            {
                case "camp": return "+100 goods / +30 pers";
                case "hq": return "+60 goods / +10 pers";
                case "depot": return "+100 goods / +30 pers";
                case "hub": return "+300 goods / +60 pers (replaces a Depot)";
                case "natcap": return "2,500 goods / 500 pers (zone total)";
                case "power": return "+24 PU";
                default: return "";
            }
        }

        string RecipeDisabledReason(ZoneState z, RecipeDef r)
        {
            if (z == null || z.Mode != "Direct") return "Zone is not under direct command.";
            if (!IsAlive(z, "workshop")) return "Requires built Workshop & Fabricator.";
            if (PowerEffOf(z) <= 0) return "Workshop has no power.";
            if (!CanAffordStock(z.Stock, r.Inputs)) return "Not enough resources.";
            bool idleEng = false;
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0 && z.Units[i].Kind == "eng" && z.Units[i].Task == "idle") { idleEng = true; break; }
            if (!idleEng) return "No idle engineer team.";
            return "";
        }

        List<TechCardInfo> BuildTechCards()
        {
            List<TechCardInfo> list = new List<TechCardInfo>();
            int L = _state.Meta.CommandLevel;
            for (int i = 0; i < T.Techs.Length; i++)
            {
                TechDef td = T.Techs[i];
                TechCardInfo c = new TechCardInfo();
                c.Key = td.Key; c.Name = td.Name; c.Tier = td.Tier; c.Cost = td.Cost; c.Secs = td.Secs;
                c.DisabledReason = ResearchDisabledReason(td.Key, -1);
                if (HasTech(td.Key)) { c.State = "done"; c.Progress = 1.0; c.DisabledReason = "Already researched."; }
                else if (_state.Techs.Active == td.Key) { c.State = "active"; c.Progress = td.Secs > 0 ? Num.Clamp(1.0 - _state.Techs.Left / td.Secs, 0.0, 1.0) : 0; }
                else if (c.DisabledReason.StartsWith("Requires tech:", StringComparison.Ordinal) || c.DisabledReason.StartsWith("Requires L >=", StringComparison.Ordinal)) c.State = "prereq";
                else if (td.Tier >= 3 && L < td.Tier - 2 && !(td.PrereqText != null && td.PrereqText.Length > 0)) c.State = "locked";
                else if (td.Tier == 2 && td.Key != "regional_net" && L < 1) c.State = "locked";
                else if (td.Tier >= 3 && L + 2 < td.Tier) c.State = "locked";
                else c.State = "available";
                list.Add(c);
            }
            return list;
        }

        List<ProjectCardInfo> BuildProjectCards(string scope)
        {
            List<ProjectCardInfo> list = new List<ProjectCardInfo>();
            int scopeId = scope == "region" ? Ids.RegionOfZone(_state.Meta.FocusZone)
                : (scope == "country" ? Ids.CountryOfZone(_state.Meta.FocusZone) : (scope == "continent" ? Ids.ContinentOfZone(_state.Meta.FocusZone) : 0));
            for (int i = 0; i < T.Projects.Length; i++)
            {
                ProjectDef pd = T.Projects[i];
                if (pd.Scope != scope) continue;
                ProjectCardInfo c = new ProjectCardInfo();
                c.Key = pd.Key; c.Name = pd.Name; c.Scope = pd.Scope; c.Cost = pd.Cost; c.Secs = pd.Secs;
                c.DisabledReason = ProjectDisabledReason(pd.Key, scopeId);
                c.State = c.DisabledReason.Length == 0 ? "available" : "locked";
                if (scope == "region")
                {
                    RegionState reg = _state.Regions[scopeId];
                    if (reg.ProjectsDone.Contains(pd.Key)) { c.State = "done"; c.Progress = 1.0; }
                    else if (reg.ActiveProject == pd.Key) { c.State = "active"; c.Progress = pd.Secs > 0 ? Num.Clamp(1.0 - reg.ProjectLeft / pd.Secs, 0.0, 1.0) : 0; }
                }
                else if (scope == "country")
                {
                    CountryState co = _state.Countries[scopeId];
                    if (co.ProjectsDone.Contains(pd.Key)) { c.State = "done"; c.Progress = 1.0; }
                    else if (co.ActiveProject == pd.Key) { c.State = "active"; c.Progress = pd.Secs > 0 ? Num.Clamp(1.0 - co.ProjectLeft / pd.Secs, 0.0, 1.0) : 0; }
                }
                else if (scope == "continent")
                {
                    ContinentState ct = _state.Continents[scopeId];
                    if (ct.ProjectsDone.Contains(pd.Key)) { c.State = "done"; c.Progress = 1.0; }
                    else if (ct.ActiveProject == pd.Key) { c.State = "active"; c.Progress = pd.Secs > 0 ? Num.Clamp(1.0 - ct.ProjectLeft / pd.Secs, 0.0, 1.0) : 0; }
                }
                else
                {
                    if (_state.Globe.ProjectsDone.Contains(pd.Key)) { c.State = "done"; c.Progress = 1.0; }
                    else if (_state.Globe.ActiveProject == pd.Key) { c.State = "active"; c.Progress = pd.Secs > 0 ? Num.Clamp(1.0 - _state.Globe.ProjectLeft / pd.Secs, 0.0, 1.0) : 0; }
                }
                list.Add(c);
            }
            return list;
        }

        StrategicSnapshot BuildStrategic(int focusZone)
        {
            StrategicSnapshot s = new StrategicSnapshot();
            int rid = Ids.RegionOfZone(focusZone);
            RegionState reg = _state.Regions[rid];
            s.RegionOpened = reg.Opened; s.RegionCombined = reg.Combined; s.HubZone = reg.HubZone;
            s.Interdiction = reg.Interdiction; s.Intel = reg.Intel;
            s.SlotsTotal = ConvoySlots(rid);
            int used = 0;
            for (int i = 0; i < reg.Convoys.Count; i++) if (reg.Convoys[i].Status == "EnRoute") used++;
            s.SlotsUsed = used;
            StrategicZoneInfo[] zs = new StrategicZoneInfo[5];
            for (int z = 0; z < 5; z++)
            {
                ZoneState zn = _state.Zones[Ids.ZoneIdOfRegionSlot(rid, z)];
                StrategicZoneInfo zi = new StrategicZoneInfo();
                zi.ZoneId = zn.Id; zi.State = zn.State; zi.Mode = zn.Mode; zi.SecuredBadge = zn.State == "Secured" ? "SECURED" : "";
                zi.Label = CampaignNames.ZoneShortSuffix(z); if (zi.Label.Length == 0) zi.Label = "C";
                double ctot = 0; for (int k = 0; k < zn.Sites.Count; k++) ctot += CacheTotal(zn.Sites[k]);
                zi.CacheTotal = ctot; zi.Hub = IsAlive(zn, "hub");
                zs[z] = zi;
            }
            s.Zones = zs;
            StrategicEdgeInfo[] es = new StrategicEdgeInfo[8];
            for (int e = 0; e < 8; e++)
            {
                StrategicEdgeInfo ei = new StrategicEdgeInfo();
                ei.Edge = e; ei.Exposed = true; ei.ReconLeft = Math.Max(0.0, reg.ReconUntil[e] - Now); ei.P = EdgeRisk(rid, e); ei.EstA = AmbushPower(rid, e, false, false, null, false);
                ei.PHidden = RegionUnderBlackout(rid);   // GDD 7.4 blackout: p% hidden on strategic data
                es[e] = ei;
            }
            s.Edges = es;
            int[] mp = new int[reg.ConvoyUnits.Count];
            for (int i = 0; i < mp.Length; i++) mp[i] = reg.ConvoyUnits[i].Id;
            s.MotorPool = mp;
            ConvoyCardInfo[] cc = new ConvoyCardInfo[reg.Convoys.Count];
            for (int i = 0; i < reg.Convoys.Count; i++) cc[i] = ConvoyCardOf(reg.Convoys[i]);
            s.Convoys = cc;
            s.FreightQueue = new FreightCardInfo[0];
            {
                CountryState fco = _state.Countries[Ids.CountryOfZone(focusZone)];
                if (fco != null && fco.Freight != null)
                {
                    s.FreightQueue = new FreightCardInfo[fco.Freight.Count];
                    for (int i = 0; i < fco.Freight.Count; i++) s.FreightQueue[i] = FreightCardOf(fco.Freight[i]);
                }
            }
            StrategicRegionInfo[] rl = new StrategicRegionInfo[3];
            int cid = Ids.CountryOfZone(focusZone);
            for (int r = 0; r < 3; r++)
            {
                int rid2 = cid * 3 + r;
                RegionState rr = _state.Regions[rid2];
                StrategicRegionInfo ri = new StrategicRegionInfo();
                ri.RegionId = rid2; ri.Name = rr.Name; ri.Opened = rr.Opened; ri.Combined = rr.Combined; ri.Secured = SecuredZones(rid2); ri.HubZone = rr.HubZone; ri.RegionControl = RegionControl(rid2);
                rl[r] = ri;
            }
            s.Regions = rl;
            StrategicCountryInfo[] cl = new StrategicCountryInfo[3];
            int ctid = Ids.ContinentOfZone(focusZone);
            for (int k = 0; k < 3; k++)
            {
                int cid2 = ctid * 3 + k;
                CountryState co = _state.Countries[cid2];
                StrategicCountryInfo ci = new StrategicCountryInfo();
                ci.CountryId = cid2; ci.Name = co.Name; ci.Combined = co.Combined; ci.DirectorateAligned = co.DirectorateAligned; ci.Capital = co.CapitalZone; ci.CyberThreat = co.CyberThreat;
                ci.CyberDefence = CyberDefence(cid2); ci.SecuredRegions = SecuredRegions(cid2);
                ci.Blockade = IsCountryBlockaded(cid2); ci.Shock = IsCountryUnderEconomicShock(cid2);
                cl[k] = ci;
            }
            s.Countries = cl;
            StrategicContinentInfo[] ctl = new StrategicContinentInfo[3];
            for (int c = 0; c < 3; c++)
            {
                ContinentState ct = _state.Continents[c];
                StrategicContinentInfo ci = new StrategicContinentInfo();
                ci.ContinentId = c; ci.Name = ct.Name; ci.Combined = ct.Combined; ci.CountriesCombined = CombinedCountries(c);
                ci.Opened = (c == 0 && _state.Meta.CommandLevel >= 2) || (c > 0 && _state.Meta.CommandLevel >= 3);
                ctl[c] = ci;
            }
            s.Continents = ctl;
            GlobeState g = _state.Globe;
            s.Reserve = g.Reserve;
            s.Delivered3d = g.DeliveredRing[0] + g.DeliveredRing[1] + g.DeliveredRing[2] + g.DeliveredToday;
            s.Lost3d = g.LostRing[0] + g.LostRing[1] + g.LostRing[2] + g.LostToday;
            s.Gri = Gri(); s.Capacity = g.RogueCapacity; s.Escalation = g.Escalation; s.Deterrence = Deterrence(); s.Tier = RogueTier();
            s.Orbital = GlobeUnderOrbital(); s.Ceasefire = g.Ceasefire; s.WmdPending = g.WmdPending; s.GlobeCombined = g.Combined;
            s.GlobalTimer = g.GlobalTimer; s.JtfReadyAt = g.JtfReadyAt; s.StillWaterReadyAt = g.StillWaterReadyAt; s.CeasefireUntil = g.CeasefireUntil;
            return s;
        }

        FreightCardInfo FreightCardOf(FreightOrder f)
        {
            FreightCardInfo c = new FreightCardInfo();
            c.Id = f.Id; c.Status = f.Status; c.Verified = f.Verified; c.FromZone = f.FromZone; c.ToZone = f.ToZone;
            c.TotalCargo = f.TotalCargo; c.TransitLeft = f.TransitLeft; c.TransitTotal = f.TransitTotal; c.VerifyLeft = f.VerifyLeft;
            c.Cargo = f.Cargo != null ? f.Cargo : new double[8];
            return c;
        }

        CyberPanelInfo BuildCyberPanel(CountryState co)
        {
            CyberPanelInfo p = new CyberPanelInfo();
            p.CountryId = co.Id; p.Threat = co.CyberThreat; p.Defence = CyberDefence(co.Id); p.Timer = co.CyberTimer;
            p.AuditCd = co.AuditCdLeft; p.BroadcastCd = co.BroadcastCdLeft;
            p.PhantomBanner = ""; p.PhantomToast = "";
            // telegraph (signal_corps 30 s pending phase): INTRUSION IMMINENT - <kind> -> <target> in N s
            if (co.Pending != null && !co.Pending.Ended)
            {
                CyberTargetInfo pt = new CyberTargetInfo();
                pt.Kind = co.Pending.Kind; pt.Name = CyberNameOf(co.Pending.Kind);
                pt.TargetText = CyberTargetText(co, co.Pending); pt.Left = Math.Max(0.0, co.Pending.Left);
                p.Pending = pt;
            }
            List<CyberCounterInfo> counters = new List<CyberCounterInfo>();
            CyberAttack a = ActiveAttackOfCountry(co.Id);
            if (a != null)
            {
                CyberDef cd = Balance.Cyber.Get(a.Kind);
                CyberAttackInfo ai = new CyberAttackInfo();
                ai.Id = a.Id; ai.Revealed = a.Revealed; ai.Anomaly = !a.Revealed;
                ai.EndReason = a.EndReason ?? "";
                ai.CounterKey = a.CounterKey ?? "";
                ai.CounterLeft = (a.CounterKey != null && a.CounterKey.Length > 0) ? Math.Max(0.0, a.CounterLeft) : 0.0;
                if (a.Revealed)
                {
                    ai.Kind = a.Kind; ai.Name = CyberNameOf(a.Kind); ai.TargetText = CyberTargetText(co, a);
                    ai.Left = Math.Max(0.0, a.Left); ai.Duration = a.Duration;
                }
                else
                {
                    // hidden attack: no kind/target/timer leak (amber ANOMALY? chip only)
                    ai.Kind = ""; ai.Name = ""; ai.TargetText = ""; ai.Left = 0.0; ai.Duration = 0.0;
                }
                p.Attack = ai;
                if (a.Kind == "misinfo")
                {
                    // cosmetic phantom banner/toast for the first 60 s (cleared when the attack ends)
                    double elapsed = a.Duration - a.Left;
                    if (elapsed < Balance.Cyber.MISINFO_PHANTOM_SECS - 1e-9)
                    {
                        p.PhantomBanner = "RAID INBOUND \u2014 wave strength 12";
                        p.PhantomToast = "PACKAGE SHORT: mats";
                    }
                }
                if (a.Revealed)
                {
                    if (cd != null && cd.CounterKey != null && cd.CounterKey.Length > 0 && cd.CounterKey != "audit_stock")
                    {
                        string label; double[] cost;
                        string reason = CyberCounterDeniedReason(co.Id, cd.CounterKey, out label, out cost);
                        CyberCounterInfo ci = new CyberCounterInfo();
                        ci.Key = cd.CounterKey; ci.Label = label.Length > 0 ? label : cd.CounterLabel;
                        ci.Cost = cost != null ? cost : new double[8]; ci.Reason = reason; ci.Enabled = reason.Length == 0;
                        ci.Active = a.CounterKey == cd.CounterKey;
                        counters.Add(ci);
                    }
                    if (a.Kind == "order_spoof")
                    {
                        string label; double[] cost;
                        string reason = CyberCounterDeniedReason(co.Id, "verify_all", out label, out cost);
                        CyberCounterInfo ci = new CyberCounterInfo();
                        ci.Key = "verify_all"; ci.Label = "VERIFY ALL"; ci.Cost = cost != null ? cost : new double[8];
                        ci.Reason = reason; ci.Enabled = reason.Length == 0;
                        counters.Add(ci);
                    }
                    if (HasTech("cyber_command"))
                    {
                        string label; double[] cost;
                        string reason = CyberCounterDeniedReason(co.Id, "trace_counter", out label, out cost);
                        CyberCounterInfo ci = new CyberCounterInfo();
                        ci.Key = "trace_counter"; ci.Label = "TRACE & COUNTER"; ci.Cost = cost != null ? cost : new double[8];
                        ci.Reason = reason; ci.Enabled = reason.Length == 0; ci.Active = a.CounterKey == "counter_hack";
                        counters.Add(ci);
                    }
                }
            }
            // AUDIT STOCK: always available in the Nation drawer (free; 90 s cooldown per country)
            if (co.Combined)
            {
                string label; double[] cost;
                string reason = CyberCounterDeniedReason(co.Id, "audit_stock", out label, out cost);
                CyberCounterInfo ci = new CyberCounterInfo();
                ci.Key = "audit_stock"; ci.Label = "AUDIT STOCK"; ci.Cost = cost != null ? cost : new double[8];
                ci.Reason = reason; ci.Enabled = reason.Length == 0;
                counters.Add(ci);
            }
            p.Counters = counters.ToArray();
            return p;
        }

        /// <summary>Canonical non-digest JSON of HudSnapshot + GRI + counts (QA).</summary>
        public string DebugSnapshotJson()
        {
            HudSnapshot h = GetHudSnapshot();
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["hud"] = h.ToDict();
            GriBreakdown g = GetGri();
            Dictionary<string, object> gd = new Dictionary<string, object>();
            gd["territory"] = g.Territory; gd["stability"] = g.Stability; gd["logistics"] = g.Logistics; gd["infrastructure"] = g.Infrastructure; gd["containment"] = g.Containment; gd["total"] = g.Total;
            root["gri"] = gd;
            Dictionary<string, object> counts = new Dictionary<string, object>();
            int built = 0, aliveUnits = 0, raiders = 0, sitesRec = 0, caches = 0;
            ZoneState z = _state.Zones[Ids.HomeZoneId];
            built = CountBuiltAliveTotal(z);
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0) aliveUnits++;
            raiders = RaiderAliveCount(z);
            for (int i = 0; i < z.Sites.Count; i++) { if (z.Sites[i].State != "Fresh") sitesRec++; if (CacheTotal(z.Sites[i]) > 0) caches++; }
            counts["buildings_built_alive"] = built; counts["units_alive"] = aliveUnits; counts["raiders_alive"] = raiders;
            counts["sites_recovered"] = sitesRec; counts["caches"] = caches;
            counts["log_entries"] = _state.Log.Count; counts["modals"] = _state.Modals.Count;
            root["counts"] = counts;
            return Json.Write(root);
        }
    }
}

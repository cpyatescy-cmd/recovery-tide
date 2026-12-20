using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using RecoveryTide.Core;
using RecoveryTide.Sim;
using RecoveryTide.SimTests;

namespace RecoveryTide.Unity
{
    /// <summary>One explainable recommendation from the AI XO (in-game tactical/strategic advisor).</summary>
    public class AiAdvice
    {
        public string Tag = "";
        public string Title = "";
        public string Detail = "";
        public string Why = "";
        public string OpenTab = "";
        public float Confidence = 0.7f;
        public Func<string> Execute;
    }

    public class AiAdvisorState
    {
        public string Intent = "";
        public string TierLine = "";
        public long Tick = -1;
        public List<AiAdvice> Advice = new List<AiAdvice>();
        public List<string> Forecast = new List<string>();
    }

    /// <summary>
    /// H3: in-game AI XO. Reads the live deterministic simulation (no hidden state, no network) and produces
    /// (a) a short Commander's Intent, (b) wargame forecast lines, (c) up to three ranked, explainable next-best
    /// actions. Executing a recommendation calls the same validated command API a human uses, so refusals stay safe.
    /// Autopilot itself lives in GameController (heuristic commander bot policy from SimBots/RegionalBot).
    /// </summary>
    public static class AiAdvisor
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // Strategic research priority used when nothing more urgent is queued (locked tiers are filtered by the sim reason check).
        static readonly string[] TechPriority = { "regional_net", "national_authority", "continental_charter", "global_mandate", "field_engineering", "convoy_doctrine", "cyber_command", "joint_task_force", "global_early_warning", "unified_command", "joint_logistics", "security_pact", "route_planning" };

        static string Fmt(double secs)
        {
            if (secs < 0) secs = 0;
            int s = (int)Math.Ceiling(secs - 1e-9);
            return (s / 60) + ":" + (s % 60).ToString("00", Inv);
        }

        static double CargoSum(double[] c)
        {
            if (c == null) return 0;
            double t = 0;
            for (int i = 0; i < c.Length && i < 8; i++) t += c[i];
            return t;
        }

        static bool IsAlive(BuildingState b) { return b != null && b.Built && !b.Destroyed && b.Hp > 0; }

        static bool IsCombatKind(string k) { return k == "sec" || k == "ifv" || k == "apc"; }

        static string Short(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\n", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max - 1).TrimEnd() + "\u2026";
        }

        static string BuildName(string type)
        {
            BuildingDef d = T.Building(type);
            return d != null && !string.IsNullOrEmpty(d.Name) ? d.Name : type;
        }

        static string UnitName(string kind)
        {
            UnitDef d = T.Unit(kind);
            return d != null && !string.IsNullOrEmpty(d.Name) ? d.Name : kind;
        }

        static string TechName(string key)
        {
            TechDef d = T.Tech(key);
            return d != null && !string.IsNullOrEmpty(d.Name) ? d.Name : key;
        }

        /// <summary>Computes ranked advice + forecast from the live sim and the HUD snapshot (read-only).</summary>
        public static AiAdvisorState Advise(RecoverySim sim, HudSnapshot snap, int zoneId)
        {
            AiAdvisorState st = new AiAdvisorState();
            if (sim == null || snap == null) return st;
            st.Tick = sim.TickCount;
            ZoneState z = sim.GetZone(zoneId);
            int L = snap.CommandLevel;

            if (L <= 0) st.Intent = "Secure " + (snap.ZoneName ?? "the zone") + ": build the base, recover the sites, hold against raids.";
            else if (L == 1) st.Intent = "Combine the region and push outward: logistics wins the corridor war.";
            else if (L == 2) st.Intent = "Combine the country, verify freight and answer cyber attacks fast.";
            else if (L == 3) st.Intent = "Combine the continent; build deterrence and capacity before the Directorate escalates.";
            else st.Intent = "Global command: drive Capacity to 0, protect the GRI and finish Operation Still Water.";
            st.TierLine = "L" + L + " \u00b7 " + (snap.RegionName ?? "") + " / " + (snap.CountryName ?? "") + " / " + (snap.ContinentName ?? "");

            // ---------------- live counters
            int towers = 0, squads = 0, engs = 0, trks = 0, rigs = 0, meds = 0, raiders = 0, idleEng = -1, idleRig = -1, idleTrk = -1;
            int[] allEng = new int[16]; int engCount = 0;
            if (z != null)
            {
                for (int i = 0; i < z.Buildings.Count; i++)
                {
                    BuildingState b = z.Buildings[i];
                    if (!IsAlive(b)) continue;
                    if (b.Type == "tower") towers++;
                }
                for (int i = 0; i < z.Units.Count; i++)
                {
                    UnitState u = z.Units[i];
                    if (u == null || u.Hp <= 0) continue;
                    if (u.Kind == "sec" || u.Kind == "ifv" || u.Kind == "apc") squads++;
                    else if (u.Kind == "eng")
                    {
                        engs++;
                        if (engCount < allEng.Length) allEng[engCount++] = u.Id;
                        if (idleEng < 0 && (u.Task == "idle" || u.Task == "move")) idleEng = u.Id;
                    }
                    else if (u.Kind == "trk") { trks++; if (idleTrk < 0 && (u.Task == "idle" || u.Task == "move")) idleTrk = u.Id; }
                    else if (u.Kind == "rig") { rigs++; if (idleRig < 0 && (u.Task == "idle" || u.Task == "move")) idleRig = u.Id; }
                    else if (u.Kind == "med") meds++;
                }
                for (int i = 0; i < z.Raiders.Count; i++) { RaiderState r = z.Raiders[i]; if (r != null && r.Hp > 0) raiders++; }
            }

            // ---------------- wargame forecast
            if (z != null && z.Mode == "Direct")
            {
                string comp = (z.Raid != null && !string.IsNullOrEmpty(z.Raid.PlannedComp) && z.Raid.Timer <= 34.0) ? (" \u00b7 " + Short(z.Raid.PlannedComp, 40)) : "";
                st.Forecast.Add("Wave " + (((z.Raid != null) ? z.Raid.WaveCount : 0) + 1) + " ETA " + Fmt(z.Raid != null ? z.Raid.Timer : 0.0) + comp);
                st.Forecast.Add("Defence: " + towers + " tower" + (towers == 1 ? "" : "s") + " \u00b7 " + squads + " squad" + (squads == 1 ? "" : "s") + " \u00b7 ammo " + HudTheme.Num(z.Stock != null ? z.Stock[T.AMMO] : 0.0));
                if (raiders > 0) st.Forecast.Add("Contact: " + raiders + " raider" + (raiders == 1 ? "" : "s") + " active \u2014 repel with zero escapes for the bonus.");
                if (z.Raid != null && z.Raid.PlannedComp != null && z.Raid.PlannedComp.Length > 0 && z.Raid.Timer > 34.0)
                    st.Forecast.Add("Comms warn: " + Short(z.Raid.PlannedComp, 44));
            }
            if (snap.Combine != null)
            {
                if (L == 0) st.Forecast.Add("Region combine " + snap.Combine.RegionReadiness + (snap.Combine.RegionReady ? " \u2014 READY" : (snap.Combine.RegionDeniedReason.Length > 0 ? " \u00b7 " + Short(snap.Combine.RegionDeniedReason, 42) : "")));
                else if (L == 1) st.Forecast.Add("Country combine " + snap.Combine.CountryReadiness + (snap.Combine.CountryReady ? " \u2014 READY" : (snap.Combine.CountryDeniedReason.Length > 0 ? " \u00b7 " + Short(snap.Combine.CountryDeniedReason, 42) : "")));
                else if (L == 2) st.Forecast.Add("Continent combine " + snap.Combine.ContinentReadiness + (snap.Combine.ContinentReady ? " \u2014 READY" : (snap.Combine.ContinentDeniedReason.Length > 0 ? " \u00b7 " + Short(snap.Combine.ContinentDeniedReason, 42) : "")));
                else if (L == 3) st.Forecast.Add("Globe combine " + snap.Combine.GlobeReadiness + (snap.Combine.GlobeReady ? " \u2014 READY" : (snap.Combine.GlobeDeniedReason.Length > 0 ? " \u00b7 " + Short(snap.Combine.GlobeDeniedReason, 42) : "")));
                else st.Forecast.Add("GRI " + HudTheme.Num(snap.Gri) + " (70 needed) \u00b7 Capacity " + HudTheme.Num(snap.RogueCapacity) + " \u00b7 Deterrence " + HudTheme.Num(snap.Deterrence));
            }

            List<AiAdvice> list = new List<AiAdvice>();

            // ---------------- 1) cyber attacks (national tier)
            if (snap.Cyber != null && snap.Cyber.Attack != null && !string.IsNullOrEmpty(snap.Cyber.Attack.Kind))
            {
                CyberAttackInfo atk = snap.Cyber.Attack;
                CyberCounterInfo best = null;
                if (snap.Cyber.Counters != null)
                {
                    for (int i = 0; i < snap.Cyber.Counters.Length; i++)
                    {
                        CyberCounterInfo c = snap.Cyber.Counters[i];
                        if (c == null || !c.Enabled || c.Active) continue;
                        if (best == null) best = c;
                        string ck = (c.Key ?? "").ToLowerInvariant();
                        if (ck.Contains("reroute") || ck.Contains("isolate") || ck.Contains("reboot") || ck.Contains("broadcast") || ck.Contains("stand_down") || ck.Contains("audit_stock")) { best = c; break; }
                    }
                }
                int cid = snap.Cyber.CountryId;
                if (atk.Revealed && best != null)
                {
                    CyberCounterInfo chosen = best;
                    AiAdvice a = new AiAdvice();
                    a.Tag = "CYBER"; a.Confidence = 0.95f;
                    a.Title = "Counter cyber attack: " + Short(chosen.Label ?? chosen.Key, 34);
                    a.Detail = (atk.Name ?? atk.Kind) + " \u2014 " + Short(atk.TargetText ?? "", 44) + " \u00b7 " + Fmt(atk.Left) + " left";
                    a.Why = "An active Directorate intrusion is skimming or disrupting the country. " + (chosen.Label ?? chosen.Key) + " is affordable now and listed as the recommended counter.";
                    a.Execute = delegate { bool ok = sim.UseCyberCounter(cid, chosen.Key); return ok ? ("AI XO: " + (chosen.Label ?? chosen.Key) + " started.") : "Counter refused \u2014 open NATION (J) for details."; };
                    list.Add(a);
                }
                else
                {
                    CyberAttackInfo attackRef = atk;
                    AiAdvice a = new AiAdvice();
                    a.Tag = "CYBER"; a.Confidence = 0.8f; a.OpenTab = "nation";
                    a.Title = atk.Revealed ? "Cyber intrusion active \u2014 open NATION (J)" : "Unrevealed cyber anomaly \u2014 audit the stock";
                    a.Detail = (atk.Name ?? atk.Kind) + " \u00b7 " + Fmt(atk.Left) + " left \u00b7 no affordable counter";
                    a.Why = "Counters are locked or unaffordable right now; Audit Stock in the NATION drawer can reclaim hidden skims and expose spoofed orders.";
                    a.Execute = delegate { return "Opened NATION \u2014 review the cyber panel."; };
                    list.Add(a);
                }
            }

            // ---------------- 2) global attack telegraph / active counters
            if (snap.GlobalCards != null)
            {
                for (int i = 0; i < snap.GlobalCards.Count; i++)
                {
                    GlobalAttackCardInfo g = snap.GlobalCards[i];
                    if (g == null || g.Phase == "done") continue;
                    bool hasCounter = !string.IsNullOrEmpty(g.CounterLabel) || !string.IsNullOrEmpty(g.CounterKey);
                    AiAdvice a = new AiAdvice();
                    a.Tag = "GLOBAL"; a.Confidence = g.Phase == "pending" ? 0.86f : 0.74f; a.OpenTab = "globe";
                    a.Title = (g.Phase == "pending" ? "Telegraph: " : "Active: ") + Short(g.Name ?? g.Kind, 30);
                    a.Detail = Short(g.TargetText ?? "", 46) + (g.Phase == "pending" ? (" \u00b7 hits in " + Fmt(g.TelegraphLeft)) : (" \u00b7 " + Fmt(g.Left) + " left")) + (hasCounter ? (" \u00b7 counter: " + (g.CounterEnabled ? g.CounterLabel : "not ready")) : "");
                    a.Why = g.Phase == "pending"
                        ? "Directorate global operations are telegraphed before they land \u2014 pre-empt with the listed counter or fortify the target."
                        : "The operation is already applying its penalty; press the counter in GLOBE (V) as soon as it is enabled.";
                    a.Execute = delegate { return "Opened GLOBE \u2014 " + (g.Name ?? g.Kind) + (hasCounter ? (" counter: " + g.CounterLabel) : "") + "."; };
                    list.Add(a);
                    break; // one global card is enough in the top list
                }
            }

            // ---------------- 3) combine readiness (the macro spike)
            if (snap.Combine != null)
            {
                if (snap.Combine.RegionReady)
                {
                    int rid = snap.FocusRegionId;
                    AiAdvice a = new AiAdvice();
                    a.Tag = "COMBINE"; a.Confidence = 0.99f;
                    a.Title = "COMBINE REGION \u2014 " + (snap.RegionName ?? "");
                    a.Detail = "Regional Command established \u00b7 L1 \u00b7 opens convoys, ZAM and regional projects";
                    a.Why = "All combine conditions are green. Combining raises command level, delegates Secured zones and unlocks the Regional layer.";
                    a.Execute = delegate { bool ok = sim.CombineRegion(rid); return ok ? ("AI XO: " + (snap.RegionName ?? "Region") + " combined \u2014 Regional Command established.") : "Combine refused."; };
                    list.Add(a);
                }
                else if (snap.Combine.CountryReady)
                {
                    int cid = snap.FocusCountryId;
                    AiAdvice a = new AiAdvice();
                    a.Tag = "COMBINE"; a.Confidence = 0.99f;
                    a.Title = "COMBINE COUNTRY \u2014 " + (snap.CountryName ?? "");
                    a.Detail = "National Command \u00b7 L2 \u00b7 opens continental packages, JTF and T4 research";
                    a.Why = "All 15 zones are Secured. Combining completes the national layer.";
                    a.Execute = delegate { bool ok = sim.CombineCountry(cid); return ok ? ("AI XO: " + (snap.CountryName ?? "Country") + " combined.") : "Combine refused."; };
                    list.Add(a);
                }
                else if (snap.Combine.ContinentReady)
                {
                    int ctid = snap.FocusContinentId;
                    AiAdvice a = new AiAdvice();
                    a.Tag = "COMBINE"; a.Confidence = 0.99f;
                    a.Title = "COMBINE CONTINENT \u2014 " + (snap.ContinentName ?? "");
                    a.Detail = "Continental Command \u00b7 L3 \u00b7 opens Global Reserve, Lift and JTF offensives";
                    a.Why = "Two combined countries and the charter conditions are met.";
                    a.Execute = delegate { bool ok = sim.CombineContinent(ctid); return ok ? ("AI XO: " + (snap.ContinentName ?? "Continent") + " combined.") : "Combine refused."; };
                    list.Add(a);
                }
                else if (snap.Combine.GlobeReady)
                {
                    AiAdvice a = new AiAdvice();
                    a.Tag = "COMBINE"; a.Confidence = 0.99f;
                    a.Title = "COMBINE GLOBE \u2014 Global Command";
                    a.Detail = "L4 \u00b7 unlocks Operation Still Water and the final campaign against the Directorate";
                    a.Why = "Two continents are combined and the global mandate conditions are met.";
                    a.Execute = delegate { bool ok = sim.CombineGlobe(); return ok ? "AI XO: Global Command established." : "Combine refused."; };
                    list.Add(a);
                }
            }

            // ---------------- 4) local tactical layer (Direct zone)
            if (z != null && z.Mode == "Direct")
            {
                // 4a) defence focus
                if (raiders > 0)
                {
                    RaiderState tgt = PickRaider(z);
                    if (tgt != null)
                    {
                        List<int> fighters = new List<int>();
                        for (int i = 0; i < z.Units.Count; i++)
                        {
                            UnitState u = z.Units[i];
                            if (u == null || u.Hp <= 0 || !IsCombatKind(u.Kind)) continue;
                            if (u.Task == "attack" && u.TargetId == tgt.Id) continue;
                            fighters.Add(u.Id);
                        }
                        bool hasLoot = CargoSum(tgt.Cargo) > 0.5;
                        AiAdvice a = new AiAdvice();
                        a.Tag = "DEFEND"; a.Confidence = 0.92f;
                        a.Title = "Focus fire raider #" + tgt.Id + " (" + tgt.Kind + ")";
                        a.Detail = raiders + " raider" + (raiders == 1 ? "" : "s") + " in zone \u00b7 " + (hasLoot ? "loot carrier" : "hostile") + " \u00b7 " + towers + " tower" + (towers == 1 ? "" : "s");
                        a.Why = hasLoot
                            ? "Loot carriers retreat to a gate. Kill it first to recover the stolen supplies and deny the escape penalty."
                            : "Concentrating idle combat units on one raider removes hostile damage fastest; towers keep firing automatically.";
                        if (fighters.Count > 0)
                        {
                            int[] ids = fighters.ToArray(); int targetId = tgt.Id;
                            a.Execute = delegate { bool ok = sim.IssueAttack(ids, targetId); return ok ? ("AI XO: " + ids.Length + " combat unit(s) ordered onto raider #" + targetId + ".") : "Attack order refused."; };
                        }
                        else
                        {
                            a.Title = "Hold \u2014 units already engaged";
                            a.Why = "Every combat unit is already attacking this raider; let towers and squads finish it.";
                        }
                        list.Add(a);
                    }
                }

                // 4b) next build from the bot's validated build queue (same order as the AI commander)
                string bType; int bTx, bTy;
                if (SimBots.NextBuildSlot(sim, z, out bType, out bTx, out bTy))
                {
                    BuildCardInfo card = null;
                    if (snap.BuildCards != null) for (int i = 0; i < snap.BuildCards.Count; i++) { BuildCardInfo c = snap.BuildCards[i]; if (c != null && c.Key == bType) { card = c; break; } }
                    bool afford = card == null || card.Affordable;
                    AiAdvice a = new AiAdvice();
                    a.Tag = "BUILD"; a.Confidence = afford ? 0.84f : 0.6f;
                    a.Title = (afford ? "Build " : "Save up for ") + BuildName(bType);
                    a.Detail = afford ? ("Slot " + bTx + "," + bTy + " \u00b7 " + (card != null ? HudTheme.CostText(card.Cost) : "affordable")) : ("Short of resources \u00b7 " + (card != null ? HudTheme.CostText(card.Cost) : ""));
                    a.Why = bType == "hq" ? "The Command Post is the first foundation: it unlocks every other building and raises Control."
                        : (bType == "power" ? "Buildings draw power; a deficit scales all output by efficiency."
                        : (bType == "tower" ? "Towers fire automatically and cover the core against the next raid wave."
                        : (bType == "hub" ? "The Regional Hub is the gateway to Regional Command and convoys."
                        : "Next in the base plan: it raises capacity, output or recovery speed.")));
                    if (afford)
                    {
                        string type = bType; int tx = bTx, ty = bTy;
                        a.Execute = delegate { int id = sim.PlaceBuilding(zoneId, type, tx, ty); return id >= 0 ? ("AI XO: " + BuildName(type) + " site placed at " + tx + "," + ty + " \u2014 engineers will build it.") : ("Placement refused \u2014 " + BuildName(type) + "."); };
                    }
                    list.Add(a);
                }

                // 4c) research (one at a time)
                bool researching = sim.State.Techs != null && sim.State.Techs.Active != null && sim.State.Techs.Active.Length > 0;
                if (!researching)
                {
                    bool securedOnce = z.State == "Secured" || z.SecureLatch == "Secured" || sim.HasTech("regional_net");
                    for (int i = 0; i < TechPriority.Length; i++)
                    {
                        string key = TechPriority[i];
                        if (sim.HasTech(key)) continue;
                        if (key == "field_engineering" && securedOnce) continue; // save parts for regional_net / Hub
                        if (sim.ResearchDisabledReason(key, zoneId) != "") continue;
                        TechDef td = T.Tech(key);
                        AiAdvice a = new AiAdvice();
                        a.Tag = "RESEARCH"; a.Confidence = 0.72f;
                        a.Title = "Research " + TechName(key);
                        a.Detail = td != null ? ("T" + td.Tier + " \u00b7 " + Fmt(td.Secs) + " s \u00b7 " + HudTheme.CostText(td.Cost)) : key;
                        a.Why = key == "regional_net" ? "Regional Command Net + a Regional Hub opens Regional Command (3 contiguous Secured zones combine into a region)."
                            : (key == "national_authority" ? "National Authority unlocks the National Command Post and T3 research."
                            : (key == "continental_charter" ? "Continental Charter unlocks country packages and continental projects."
                            : "A permanent upgrade for the current command tier."));
                        string techKey = key;
                        a.Execute = delegate { bool ok = sim.Research(techKey, zoneId); return ok ? ("AI XO: research started \u2014 " + TechName(techKey) + ".") : "Research refused."; };
                        list.Add(a);
                        break;
                    }
                }

                // 4d) site orders from the snapshot cards (restore key nodes first when possible, then recover, then haul)
                if (snap.SiteCards != null)
                {
                    SiteCardInfo restore = null, recover = null, haul = null;
                    for (int i = 0; i < snap.SiteCards.Count; i++)
                    {
                        SiteCardInfo s = snap.SiteCards[i];
                        if (s == null) continue;
                        if (s.CanRestore && idleEng >= 0 && restore == null) restore = s;
                        if (s.CanRecover && (idleEng >= 0 || idleRig >= 0))
                        {
                            if (recover == null) recover = s;
                            else if (s.IsKey && !recover.IsKey) recover = s;
                            else if (s.IsKey == recover.IsKey && s.CacheTotal > recover.CacheTotal) recover = s;
                        }
                        if (s.CacheTotal > 0.5 && s.State != "Fresh" && haul == null) haul = s;
                    }
                    if (restore != null)
                    {
                        int uid = idleEng, sid = restore.SiteId;
                        AiAdvice a = new AiAdvice();
                        a.Tag = "RESTORE"; a.Confidence = 0.86f;
                        a.Title = "Restore " + Short(restore.Name ?? restore.Kind, 32);
                        a.Detail = "Key node \u00b7 " + HudTheme.CostText(restore.RestoreCost) + " \u00b7 ENG #" + uid;
                        a.Why = "Four restored key sites are required for Secured; each one adds power, water, intel or stability every day.";
                        a.Execute = delegate { bool ok = sim.IssueRestore(new int[] { uid }, sid); return ok ? ("AI XO: ENG #" + uid + " ordered to restore " + (restore.Name ?? restore.Kind) + ".") : "Restore order refused."; };
                        list.Add(a);
                    }
                    else if (recover != null)
                    {
                        int uid = idleEng >= 0 ? idleEng : idleRig; int sid = recover.SiteId;
                        AiAdvice a = new AiAdvice();
                        a.Tag = "RECOVER"; a.Confidence = 0.8f;
                        a.Title = "Recover " + Short(recover.Name ?? recover.Kind, 32);
                        a.Detail = (recover.IsKey ? "Key site" : "Site") + " \u00b7 cache " + HudTheme.Num(recover.CacheTotal) + " \u00b7 risk " + HudTheme.Num(recover.Risk * 100.0) + "%";
                        a.Why = "Fresh sites hold the stock needed to build and restore; a recovering unit loads its carry and hauls it to the nearest depot.";
                        a.Execute = delegate { bool ok = sim.IssueRecover(new int[] { uid }, sid); return ok ? ("AI XO: unit #" + uid + " ordered to recover " + (recover.Name ?? recover.Kind) + ".") : "Recover order refused."; };
                        list.Add(a);
                    }
                    else if (haul != null)
                    {
                        int uid = idleTrk >= 0 ? idleTrk : (idleEng >= 0 ? idleEng : -1); int sid = haul.SiteId;
                        if (uid >= 0)
                        {
                            AiAdvice a = new AiAdvice();
                            a.Tag = "HAUL"; a.Confidence = 0.76f;
                            a.Title = "Haul cache from " + Short(haul.Name ?? haul.Kind, 30);
                            a.Detail = HudTheme.Num(haul.CacheTotal) + " stock waiting \u00b7 unit #" + uid;
                            a.Why = "Caches left in the field are visible to raiders. Haul them to a Depot, HQ or the Camp before a wave arrives.";
                            a.Execute = delegate { bool ok = sim.IssueHaul(new int[] { uid }, sid); return ok ? ("AI XO: unit #" + uid + " ordered to haul " + (haul.Name ?? haul.Kind) + ".") : "Haul order refused."; };
                            list.Add(a);
                        }
                    }
                }

                // 4e) training when a building is ready and the roster has a gap
                if (snap.UnitCards != null)
                {
                    string want = "";
                    if (squads < 1) want = "sec";
                    else if (engs < 2) want = "eng";
                    else if (trks < 1) want = "trk";
                    else if (meds < 1) want = "med";
                    else if (towers < 1 || z.Threat >= 30.0) want = squads < 3 ? "sec" : want;
                    else if (squads < 2) want = "sec";
                    if (want.Length > 0 && sim.TrainDisabledReason(zoneId, want) == "")
                    {
                        string kind = want;
                        AiAdvice a = new AiAdvice();
                        a.Tag = "TRAIN"; a.Confidence = 0.7f;
                        a.Title = "Train " + UnitName(kind);
                        a.Detail = "Roster: " + engs + " ENG \u00b7 " + trks + " TRK \u00b7 " + squads + " combat \u00b7 " + meds + " MED";
                        a.Why = kind == "sec" ? "Raiders scale with Threat and building count; more squads plus towers keep waves repelled with zero escapes."
                            : (kind == "eng" ? "Engineers build, recover, restore and repair; a second ENG doubles logistics throughput."
                            : (kind == "trk" ? "A truck hauls 40 stock per trip; dedicated hauling keeps caches out of raider hands."
                            : "A medic heals squads between waves so losses stay low."));
                        a.Execute = delegate { bool ok = sim.TrainUnit(zoneId, kind); return ok ? ("AI XO: training " + UnitName(kind) + ".") : "Training refused."; };
                        list.Add(a);
                    }
                }
            }

            // ---------------- 5) regional follow-ups (when the region is combined)
            if (L >= 1 && snap.Combine != null && !snap.Combine.CountryReady)
            {
                RegionState reg = sim.GetRegion(snap.FocusRegionId);
                if (reg != null && reg.Combined)
                {
                    // Launch a Task Force Operation on the first Unentered outer zone if a TF slot is free
                    for (int slot = 1; slot <= 4; slot++)
                    {
                        int zid = Ids.ZoneIdOfRegionSlot(snap.FocusRegionId, slot);
                        ZoneState oz = sim.GetZone(zid);
                        if (oz == null || oz.State != "Unentered") continue;
                        AiAdvice a = new AiAdvice();
                        a.Tag = "REGION"; a.Confidence = 0.78f;
                        a.Title = "Task Force Operation \u2192 " + Short(oz.Name ?? ("zone " + zid), 26);
                        a.Detail = "Unentered zone \u00b7 " + Fmt(360.0) + " s \u00b7 TF set arrives Secured/Delegated";
                        a.Why = "Three contiguous Secured zones combine into the region. TF slots are free; the operation opens the next zone without a manual expedition.";
                        int targetZone = zid, rid = snap.FocusRegionId;
                        a.Execute = delegate { bool ok = sim.IssueTaskForceOp(rid, targetZone); return ok ? ("AI XO: Task Force Operation dispatched to " + Short(oz.Name ?? ("zone " + targetZone), 26) + ".") : "Task Force Operation refused (slot busy or package unaffordable)."; };
                        list.Add(a);
                        break;
                    }
                }
            }

            // ---------------- advisory-only tips when fewer than two executable options are available
            if (list.Count < 2 && z != null && z.Mode == "Direct" && raiders == 0)
            {
                if (towers == 0)
                {
                    AiAdvice tip = new AiAdvice();
                    tip.Tag = "DEFENCE"; tip.Confidence = 0.58f;
                    tip.Title = "No Defence Tower yet \u2014 wave ETA " + Fmt(z.Raid != null ? z.Raid.Timer : 0.0);
                    tip.Detail = squads + " squad" + (squads == 1 ? "" : "s") + " \u00b7 " + towers + " towers \u00b7 ammo " + HudTheme.Num(z.Stock[T.AMMO]);
                    tip.Why = "Towers fire automatically and are the backbone of zero-escape repels. Build one from BUILD (B) as soon as power and materials allow.";
                    list.Add(tip);
                }
                else if (z.Stock[T.AMMO] < 12.0)
                {
                    AiAdvice tip = new AiAdvice();
                    tip.Tag = "LOGISTICS"; tip.Confidence = 0.54f;
                    tip.Title = "Ammo reserve low (" + HudTheme.Num(z.Stock[T.AMMO]) + ")";
                    tip.Detail = "Towers and squads hold fire at zero ammo";
                    tip.Why = "Queue an Ammo Press recipe in LOGISTICS (L) while the Workshop is idle, or keep enough ammo banked for the next wave.";
                    list.Add(tip);
                }
            }

            // ---------------- fallback: nothing urgent
            if (list.Count == 0)
            {
                AiAdvice a = new AiAdvice();
                a.Tag = "HOLD"; a.Confidence = 0.5f;
                if (snap.Outcome != "playing") { a.Title = "Campaign resolved"; a.Detail = "Outcome: " + snap.Outcome; a.Why = "Start a new campaign or a Command Scenario from the title screen."; }
                else if (z != null && z.Mode == "Direct")
                {
                    a.Title = "Consolidate and hold";
                    a.Detail = "Next wave in " + Fmt(z.Raid != null ? z.Raid.Timer : 0.0) + " \u00b7 Control* " + HudTheme.Num(snap.ControlStar);
                    a.Why = "No build, research or site order is affordable or idle right now. Keep hauling, let Auto-Haul work and answer the next telegraph.";
                }
                else { a.Title = "Review the strategic board"; a.Detail = st.TierLine; a.Why = "Nothing actionable in the local zone. Open REGION / NATION / GLOBE to plan the next combine."; }
                list.Add(a);
            }

            // rank by confidence (stable) and keep top 3
            list.Sort(delegate(AiAdvice x, AiAdvice y) { return y.Confidence.CompareTo(x.Confidence); });
            for (int i = 0; i < list.Count && i < 3; i++) st.Advice.Add(list[i]);
            return st;
        }

        // what a strategic action would target (helper kept public for tests / tooltips)
        public static bool HasAction(AiAdvisorState st)
        {
            if (st == null || st.Advice == null) return false;
            for (int i = 0; i < st.Advice.Count; i++) if (st.Advice[i] != null && st.Advice[i].Execute != null) return true;
            return false;
        }

        static RaiderState PickRaider(ZoneState z)
        {
            RaiderState best = null; double bestScore = 1e18;
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r == null || r.Hp <= 0) continue;
                double cargo = CargoSum(r.Cargo);
                double dx = r.X - 48.5, dy = r.Y - 45.5;
                double score = Math.Sqrt(dx * dx + dy * dy) - (cargo > 0.5 ? 40.0 : 0.0) - (r.Goal == "retreat" ? 60.0 : 0.0);
                if (score < bestScore) { bestScore = score; best = r; }
            }
            return best;
        }
    }
}

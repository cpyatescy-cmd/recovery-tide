using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    /// <summary>Self-contained JSON writer/parser (no external libraries). Canonical: keys ordinal-sorted, no whitespace.</summary>
    public static class Json
    {
        public static string Write(object node)
        {
            StringBuilder sb = new StringBuilder(4096);
            WriteNode(node, sb, false);
            return sb.ToString();
        }

        public static void WriteCanonical(object node, StringBuilder sb, bool digestNumbers)
        {
            WriteNode(node, sb, digestNumbers);
        }

        static void WriteNode(object node, StringBuilder sb, bool digestNumbers)
        {
            if (node == null) { sb.Append("null"); return; }
            if (node is string) { WriteString((string)node, sb); return; }
            if (node is bool) { sb.Append((bool)node ? "true" : "false"); return; }
            if (node is int) { sb.Append(((int)node).ToString(CultureInfo.InvariantCulture)); return; }
            if (node is long) { sb.Append(((long)node).ToString(CultureInfo.InvariantCulture)); return; }
            if (node is uint) { sb.Append(((uint)node).ToString(CultureInfo.InvariantCulture)); return; }
            if (node is double) { sb.Append(FormatDouble((double)node, digestNumbers)); return; }
            if (node is float) { sb.Append(FormatDouble((double)(float)node, digestNumbers)); return; }
            IDictionary<string, object> dict = node as IDictionary<string, object>;
            if (dict != null)
            {
                List<string> keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append('{');
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteString(keys[i], sb);
                    sb.Append(':');
                    WriteNode(dict[keys[i]], sb, digestNumbers);
                }
                sb.Append('}');
                return;
            }
            System.Collections.IList list = node as System.Collections.IList;
            if (list != null)
            {
                sb.Append('[');
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteNode(list[i], sb, digestNumbers);
                }
                sb.Append(']');
                return;
            }
            throw new FormatException("Unsupported JSON node type: " + node.GetType().Name);
        }

        static string FormatDouble(double v, bool digestNumbers)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            if (digestNumbers)
            {
                double r = Math.Round(v, 4, MidpointRounding.AwayFromZero);
                if (r == 0.0) r = 0.0;   // normalise -0
                string s = r.ToString("0.####", CultureInfo.InvariantCulture);
                if (s == "-0") s = "0";
                return s;
            }
            if (v == 0.0) return "0";
            return v.ToString("G17", CultureInfo.InvariantCulture);
        }

        public static void WriteString(string s, StringBuilder sb)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("null input");
            int pos = 0;
            // skip UTF-8 BOM if present
            if (text.Length > 0 && text[0] == '\uFEFF') pos = 1;
            object v = ParseValue(text, ref pos);
            SkipWs(text, ref pos);
            if (pos != text.Length) throw new FormatException("trailing characters");
            return v;
        }

        static void SkipWs(string s, ref int pos)
        {
            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') pos++;
                else break;
            }
        }

        static object ParseValue(string s, ref int pos)
        {
            SkipWs(s, ref pos);
            if (pos >= s.Length) throw new FormatException("unexpected end");
            char c = s[pos];
            if (c == '{') return ParseObject(s, ref pos);
            if (c == '[') return ParseArray(s, ref pos);
            if (c == '"') return ParseString(s, ref pos);
            if (c == 't') { Expect(s, ref pos, "true"); return true; }
            if (c == 'f') { Expect(s, ref pos, "false"); return false; }
            if (c == 'n') { Expect(s, ref pos, "null"); return null; }
            if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(s, ref pos);
            throw new FormatException("unexpected character '" + c + "'");
        }

        static void Expect(string s, ref int pos, string lit)
        {
            if (pos + lit.Length > s.Length || string.CompareOrdinal(s, pos, lit, 0, lit.Length) != 0) throw new FormatException("expected " + lit);
            pos += lit.Length;
        }

        static Dictionary<string, object> ParseObject(string s, ref int pos)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            pos++; // {
            SkipWs(s, ref pos);
            if (pos < s.Length && s[pos] == '}') { pos++; return d; }
            while (true)
            {
                SkipWs(s, ref pos);
                if (pos >= s.Length || s[pos] != '"') throw new FormatException("expected key");
                string key = ParseString(s, ref pos);
                SkipWs(s, ref pos);
                if (pos >= s.Length || s[pos] != ':') throw new FormatException("expected ':'");
                pos++;
                object val = ParseValue(s, ref pos);
                d[key] = val;
                SkipWs(s, ref pos);
                if (pos >= s.Length) throw new FormatException("unexpected end in object");
                if (s[pos] == ',') { pos++; continue; }
                if (s[pos] == '}') { pos++; return d; }
                throw new FormatException("expected ',' or '}'");
            }
        }

        static List<object> ParseArray(string s, ref int pos)
        {
            List<object> a = new List<object>();
            pos++; // [
            SkipWs(s, ref pos);
            if (pos < s.Length && s[pos] == ']') { pos++; return a; }
            while (true)
            {
                object v = ParseValue(s, ref pos);
                a.Add(v);
                SkipWs(s, ref pos);
                if (pos >= s.Length) throw new FormatException("unexpected end in array");
                if (s[pos] == ',') { pos++; continue; }
                if (s[pos] == ']') { pos++; return a; }
                throw new FormatException("expected ',' or ']'");
            }
        }

        static string ParseString(string s, ref int pos)
        {
            pos++; // opening quote
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (pos >= s.Length) throw new FormatException("unterminated string");
                char c = s[pos++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (pos >= s.Length) throw new FormatException("bad escape");
                char e = s[pos++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (pos + 4 > s.Length) throw new FormatException("bad unicode escape");
                        int code = int.Parse(s.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        sb.Append((char)code);
                        pos += 4;
                        break;
                    default: throw new FormatException("bad escape char");
                }
            }
        }

        static object ParseNumber(string s, ref int pos)
        {
            int start = pos;
            bool isReal = false;
            if (s[pos] == '-') pos++;
            while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') pos++;
            if (pos < s.Length && s[pos] == '.') { isReal = true; pos++; while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') pos++; }
            if (pos < s.Length && (s[pos] == 'e' || s[pos] == 'E'))
            {
                isReal = true; pos++;
                if (pos < s.Length && (s[pos] == '+' || s[pos] == '-')) pos++;
                while (pos < s.Length && s[pos] >= '0' && s[pos] <= '9') pos++;
            }
            string tok = s.Substring(start, pos - start);
            if (!isReal)
            {
                long lv;
                if (long.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
            }
            double dv;
            if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
            throw new FormatException("bad number " + tok);
        }
    }

    // =====================================================================================================
    // Save schema v1 (TECH_SPEC 4.7): ToDict / LoadState / Save / Load / Digest.
    // =====================================================================================================
    public class SaveUnreadableException : Exception
    {
        public SaveUnreadableException(string msg) : base(msg) { }
    }

    public partial class RecoverySim
    {
        // ------------------------------------------------------------------ ToDict helpers
        static List<object> Arr(double[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
        static List<object> Arr(int[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
        static List<object> Arr(bool[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }
        static List<object> Arr(string[] a) { List<object> l = new List<object>(); if (a != null) for (int i = 0; i < a.Length; i++) l.Add(a[i]); return l; }

        public Dictionary<string, object> ToDict()
        {
            return StateToDict(_state);
        }

        public static Dictionary<string, object> StateToDict(CampaignState s)
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["version"] = 1;
            root["meta"] = MetaToDict(s.Meta);
            root["techs"] = TechToDict(s.Techs);
            List<object> zones = new List<object>();
            for (int i = 0; i < s.Zones.Count; i++) zones.Add(ZoneToDict(s.Zones[i]));
            root["zones"] = zones;
            List<object> regions = new List<object>();
            for (int i = 0; i < s.Regions.Count; i++) regions.Add(RegionToDict(s.Regions[i]));
            root["regions"] = regions;
            List<object> countries = new List<object>();
            for (int i = 0; i < s.Countries.Count; i++) countries.Add(CountryToDict(s.Countries[i]));
            root["countries"] = countries;
            List<object> continents = new List<object>();
            for (int i = 0; i < s.Continents.Count; i++) continents.Add(ContinentToDict(s.Continents[i]));
            root["continents"] = continents;
            root["globe"] = GlobeToDict(s.Globe);
            List<object> modals = new List<object>();
            for (int i = 0; i < s.Modals.Count; i++)
            {
                ModalState m = s.Modals[i];
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["kind"] = m.Kind; d["zone_id"] = m.ZoneId; d["k"] = m.K; d["country"] = m.Country;
                modals.Add(d);
            }
            root["modals"] = modals;
            List<object> log = new List<object>();
            for (int i = 0; i < s.Log.Count; i++)
            {
                LogEntry le = s.Log[i];
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["kind"] = le.Kind; d["tick"] = le.Tick; d["zone_id"] = le.ZoneId; d["text"] = le.Text ?? "";
                log.Add(d);
            }
            root["log"] = log;
            return root;
        }

        static Dictionary<string, object> MetaToDict(MetaState m)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["version"] = m.Version; d["campaign_seed"] = m.CampaignSeed; d["tick_count"] = m.Tick;
            d["speed"] = m.Speed; d["paused"] = m.Paused; d["command_level"] = m.CommandLevel; d["outcome"] = m.Outcome ?? "playing";
            d["focus_zone"] = m.FocusZone;
            d["objectives_flags"] = Arr(m.ObjectivesFlags);
            d["stats"] = StatsToDict(m.Stats);
            d["local_collapse_days"] = m.LocalCollapseDays;
            d["first_raid_logged"] = m.FirstRaidLogged; d["first_ambush_logged"] = m.FirstAmbushLogged; d["first_cyber_logged"] = m.FirstCyberLogged;
            d["narrative_flags"] = Arr(m.NarrativeFlags);
            d["autosave_due"] = m.AutosaveDue;
            UiSettings ui = m.Settings ?? new UiSettings();
            Dictionary<string, object> sd = new Dictionary<string, object>();
            sd["master_volume"] = ui.MasterVolume; sd["sfx_volume"] = ui.SfxVolume; sd["music_volume"] = ui.MusicVolume;
            sd["ambience_volume"] = ui.AmbienceVolume; sd["ui_scale"] = ui.UiScale; sd["edge_tint"] = ui.EdgeTint; sd["hints_on"] = ui.HintsOn;
            d["settings"] = sd;
            return d;
        }

        static Dictionary<string, object> StatsToDict(StatsState s)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["raiders_killed"] = s.RaidersKilled; d["raider_escapes"] = s.RaiderEscapes; d["waves_repelled"] = s.WavesRepelled;
            d["raids_survived"] = s.RaidsSurvived; d["hauls"] = s.Hauls; d["convoys_arrived"] = s.ConvoysArrived; d["convoys_lost"] = s.ConvoysLost;
            d["ambushes_repelled"] = s.AmbushesRepelled; d["ambushes_costly"] = s.AmbushesCostly; d["ambushes_overrun"] = s.AmbushesOverrun;
            d["buildings_lost"] = s.BuildingsLost; d["units_lost"] = s.UnitsLost; d["units_trained"] = s.UnitsTrained;
            d["packages_launched"] = s.PackagesLaunched; d["deliveries"] = s.Deliveries; d["freight_arrived"] = s.FreightArrived; d["lift_arrived"] = s.LiftArrived;
            d["cyber_blocked"] = s.CyberBlocked; d["cyber_succeeded"] = s.CyberSucceeded; d["cyber_countered"] = s.CyberCountered;
            d["cyber_counters_used"] = s.CyberCountersUsed; d["skims_audited"] = s.SkimsAudited; d["orders_spoofed"] = s.OrdersSpoofed;
            d["global_attacks"] = s.GlobalAttacks; d["jtf_offensives"] = s.JtfOffensives; d["still_waters"] = s.StillWaters;
            d["delivered"] = s.Delivered; d["cargo_lost"] = s.CargoLost; d["cargo_spoiled"] = s.CargoSpoiled;
            d["capacity_reduced_by_defence"] = s.CapacityReducedByDefence; d["capacity_reduced_by_offence"] = s.CapacityReducedByOffence;
            d["capacity_reduced_by_deterrence"] = s.CapacityReducedByDeterrence; d["capacity_regen"] = s.CapacityRegen;
            return d;
        }

        static Dictionary<string, object> TechToDict(TechState t)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["done"] = Arr(t.Done.ToArray());
            d["active"] = t.Active ?? ""; d["left"] = t.Left; d["paying_zone"] = t.PayingZone; d["paying_country"] = t.PayingCountry;
            return d;
        }

        static Dictionary<string, object> ZoneToDict(ZoneState z)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = z.Id; d["c"] = z.C; d["k"] = z.K; d["r"] = z.R; d["z"] = z.Z;
            d["name"] = z.Name ?? ""; d["home"] = z.Home; d["biome"] = z.Biome ?? ""; d["kind"] = z.Kind ?? ""; d["pop_init"] = z.PopInit;
            d["state"] = z.State ?? "Locked"; d["mode"] = z.Mode ?? "Delegated"; d["established"] = z.Established;
            d["stock"] = Arr(z.Stock);
            d["control"] = z.Control; d["stability"] = z.Stability; d["threat"] = z.Threat; d["pop"] = z.Pop;
            d["key_restored"] = Arr(z.KeyRestored);
            d["rp_mult_next"] = z.RpMultNext; d["rrg_gp_next_daily"] = z.RrgGpNextDaily; d["rrg_buff_until"] = z.RrgBuffUntil;
            d["posture"] = z.Posture ?? "Balanced"; d["auto_supply"] = z.AutoSupply; d["auto_haul"] = z.AutoHaul;
            Dictionary<string, object> raid = new Dictionary<string, object>();
            raid["timer"] = z.Raid.Timer; raid["wave_count"] = z.Raid.WaveCount; raid["next_raider_id"] = z.Raid.NextRaiderId;
            raid["wave_alive"] = z.Raid.WaveAlive; raid["planned_budget"] = z.Raid.PlannedBudget; raid["planned_gate"] = z.Raid.PlannedGate;
            raid["planned_comp"] = z.Raid.PlannedComp ?? ""; raid["last_wave_escapes"] = z.Raid.LastWaveEscapes;
            d["raid"] = raid;
            d["expedition_left"] = z.ExpeditionLeft; d["op_left"] = z.OpLeft; d["transit_kind"] = z.TransitKind ?? "";
            List<object> blds = new List<object>();
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                Dictionary<string, object> bd = new Dictionary<string, object>();
                bd["id"] = b.Id; bd["type"] = b.Type ?? ""; bd["tx"] = b.Tx; bd["ty"] = b.Ty;
                bd["built"] = b.Built; bd["build_left"] = b.BuildLeft; bd["hp"] = b.Hp; bd["destroyed"] = b.Destroyed;
                bd["train_kind"] = b.TrainKind ?? ""; bd["train_left"] = b.TrainLeft;
                blds.Add(bd);
            }
            d["buildings"] = blds;
            List<object> units = new List<object>();
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                Dictionary<string, object> ud = new Dictionary<string, object>();
                ud["id"] = u.Id; ud["kind"] = u.Kind ?? ""; ud["name"] = u.Name ?? "";
                ud["x"] = u.X; ud["y"] = u.Y; ud["hp"] = u.Hp; ud["hp_max"] = u.HpMax; ud["kills"] = u.Kills;
                ud["task"] = u.Task ?? "idle"; ud["target_id"] = u.TargetId; ud["goal_x"] = u.GoalX; ud["goal_y"] = u.GoalY;
                ud["work_left"] = u.WorkLeft; ud["cooldown"] = u.Cooldown; ud["recipe_key"] = u.RecipeKey ?? "";
                ud["cargo"] = Arr(u.Cargo);
                ud["path"] = u.Path != null ? Arr(u.Path) : new List<object>();
                ud["path_idx"] = u.PathIdx; ud["repath_left"] = u.RepathLeft;
                // Lead determinism ruling 2026-12-18: steering state is digest-relevant and must round-trip
                // (otherwise a loaded sim forces an immediate repath and diverges from the uninterrupted run).
                ud["stuck_time"] = u.StuckTime; ud["side_time"] = u.SideTime; ud["side_dir"] = u.SideDir;
                ud["last_path_x"] = u.LastPathX; ud["last_path_y"] = u.LastPathY; ud["has_last_path"] = u.HasLastPath;
                units.Add(ud);
            }
            d["units"] = units;
            List<object> raiders = new List<object>();
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                Dictionary<string, object> rd = new Dictionary<string, object>();
                rd["id"] = r.Id; rd["kind"] = r.Kind ?? ""; rd["x"] = r.X; rd["y"] = r.Y; rd["hp"] = r.Hp; rd["hp_max"] = r.HpMax;
                rd["cargo"] = Arr(r.Cargo); rd["goal"] = r.Goal ?? "approach"; rd["target_id"] = r.TargetId;
                rd["goal_x"] = r.GoalX; rd["goal_y"] = r.GoalY; rd["work_left"] = r.WorkLeft; rd["cooldown"] = r.Cooldown;
                rd["fuse"] = r.Fuse; rd["siphon_secs"] = r.SiphonSecs; rd["repath_left"] = r.RepathLeft;
                rd["path"] = r.Path != null ? Arr(r.Path) : new List<object>();
                rd["path_idx"] = r.PathIdx; rd["wave"] = r.Wave;
                rd["stuck_time"] = r.StuckTime; rd["side_time"] = r.SideTime; rd["side_dir"] = r.SideDir;
                rd["last_path_x"] = r.LastPathX; rd["last_path_y"] = r.LastPathY; rd["has_last_path"] = r.HasLastPath;
                raiders.Add(rd);
            }
            d["raiders"] = raiders;
            List<object> sites = new List<object>();
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState st = z.Sites[i];
                Dictionary<string, object> sd2 = new Dictionary<string, object>();
                sd2["id"] = st.Id; sd2["kind"] = st.Kind ?? ""; sd2["key"] = st.Key; sd2["tx"] = st.Tx; sd2["ty"] = st.Ty;
                sd2["state"] = st.State ?? "Fresh"; sd2["cache"] = Arr(st.Cache);
                sites.Add(sd2);
            }
            d["sites"] = sites;
            d["garrison"] = Arr(z.Garrison);
            List<object> rq = new List<object>();
            for (int i = 0; i < z.RebuildQueue.Count; i++)
            {
                Dictionary<string, object> q = new Dictionary<string, object>();
                q["type"] = z.RebuildQueue[i].Type ?? ""; q["left"] = z.RebuildQueue[i].Left;
                rq.Add(q);
            }
            d["rebuild_queue"] = rq;
            d["destroyed_today"] = z.DestroyedToday; d["pending_event_k"] = z.PendingEventK;
            d["next_building_id"] = z.NextBuildingId; d["next_unit_id"] = z.NextUnitId;
            d["delivered_today"] = z.DeliveredToday; d["lost_today"] = z.LostToday; d["secure_latch"] = z.SecureLatch ?? "";
            // Per-zone RNG stream states (contract note C23)
            d["rng_raid"] = (long)z.RngRaid; d["rng_loot"] = (long)z.RngLoot; d["rng_events"] = (long)z.RngEvents;
            return d;
        }

        static Dictionary<string, object> RegionToDict(RegionState r)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = r.Id; d["c"] = r.C; d["k"] = r.K; d["r"] = r.R; d["name"] = r.Name ?? "";
            d["opened"] = r.Opened; d["combined"] = r.Combined; d["hub_zone"] = r.HubZone;
            d["interdiction"] = r.Interdiction; d["intel"] = r.Intel; d["intel_spent_today"] = r.IntelSpentToday;
            d["recon_until"] = Arr(r.ReconUntil); d["air_cover_until"] = r.AirCoverUntil; d["recon_flight_until"] = r.ReconFlightUntil;
            d["auto_paused_until"] = r.AutoPausedUntil;
            d["projects_done"] = Arr(r.ProjectsDone.ToArray());
            d["active_project"] = r.ActiveProject ?? ""; d["project_left"] = r.ProjectLeft;
            List<object> cu = new List<object>();
            for (int i = 0; i < r.ConvoyUnits.Count; i++)
            {
                ConvoyUnitState c = r.ConvoyUnits[i];
                Dictionary<string, object> cd = new Dictionary<string, object>();
                cd["id"] = c.Id; cd["kind"] = c.Kind ?? ""; cd["state"] = c.State ?? "Idle";
                cd["train_left"] = c.TrainLeft; cd["return_left"] = c.ReturnLeft; cd["hp"] = c.Hp; cd["hp_max"] = c.HpMax; cd["convoy_id"] = c.ConvoyId;
                cu.Add(cd);
            }
            d["convoy_units"] = cu;
            d["next_convoy_unit_id"] = r.NextConvoyUnitId;
            List<object> convs = new List<object>();
            for (int i = 0; i < r.Convoys.Count; i++)
            {
                ConvoyOrder c = r.Convoys[i];
                Dictionary<string, object> cd = new Dictionary<string, object>();
                cd["id"] = c.Id; cd["origin"] = c.Origin; cd["dest"] = c.Dest;
                cd["path"] = c.Path != null ? Arr(c.Path) : new List<object>();
                cd["cargo"] = Arr(c.Cargo);
                cd["transports"] = c.Transports != null ? Arr(c.Transports) : new List<object>();
                cd["escorts"] = c.Escorts != null ? Arr(c.Escorts) : new List<object>();
                cd["verified"] = c.Verified; cd["depart_at"] = c.DepartAt; cd["status"] = c.Status ?? "Scheduled";
                cd["leg_idx"] = c.LegIdx; cd["leg_left"] = c.LegLeft; cd["leg_secs"] = c.LegSecs; cd["return_left"] = c.ReturnLeft;
                cd["ambush_rolled"] = c.AmbushRolled; cd["ambush_resolved"] = c.AmbushResolved; cd["ambush_result"] = c.AmbushResult ?? "";
                cd["total_cargo"] = c.TotalCargo; cd["is_auto_supply"] = c.IsAutoSupply; cd["source_zone"] = c.SourceZone;
                convs.Add(cd);
            }
            d["convoys"] = convs;
            d["next_convoy_id"] = r.NextConvoyId;
            d["rng_state"] = (long)r.RngState;
            return d;
        }

        static Dictionary<string, object> CyberAttackToDict(CyberAttack a)
        {
            if (a == null) return null;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = a.Id; d["kind"] = a.Kind ?? ""; d["scope"] = a.Scope ?? "region"; d["region"] = a.Region; d["pool_zone"] = a.PoolZone;
            d["siphon_key"] = a.SiphonKey ?? ""; d["siphon_total"] = a.SiphonTotal; d["siphon_remaining"] = a.SiphonRemaining; d["siphon_rate"] = a.SiphonRate;
            d["duration"] = a.Duration; d["left"] = a.Left; d["revealed"] = a.Revealed; d["onset_rolled"] = a.OnsetRolled; d["ended"] = a.Ended;
            d["end_reason"] = a.EndReason ?? ""; d["counter_key"] = a.CounterKey ?? ""; d["counter_left"] = a.CounterLeft; d["counter_hacked"] = a.CounterHacked;
            return d;
        }

        static Dictionary<string, object> CountryToDict(CountryState c)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = c.Id; d["c"] = c.C; d["k"] = c.K; d["name"] = c.Name ?? ""; d["combined"] = c.Combined; d["directorate_aligned"] = c.DirectorateAligned; d["capital_zone"] = c.CapitalZone;
            d["cyber_threat"] = c.CyberThreat; d["cyber_timer"] = c.CyberTimer; d["cyber_teams"] = c.CyberTeams; d["team_left"] = c.TeamLeft;
            d["attack"] = CyberAttackToDict(c.Attack); d["pending"] = CyberAttackToDict(c.Pending);
            d["next_attack_id"] = c.NextAttackId; d["gate_count"] = c.GateCount; d["rrg_charges"] = c.RrgCharges;
            d["rrg_cooldown_left"] = c.RrgCooldownLeft; d["rrg_ready_at"] = c.RrgReadyAt;
            List<object> fr = new List<object>();
            for (int i = 0; i < c.Freight.Count; i++)
            {
                FreightOrder f = c.Freight[i];
                Dictionary<string, object> fd = new Dictionary<string, object>();
                fd["id"] = f.Id; fd["from_zone"] = f.FromZone; fd["to_zone"] = f.ToZone; fd["cargo"] = Arr(f.Cargo);
                fd["total_cargo"] = f.TotalCargo; fd["verified"] = f.Verified; fd["status"] = f.Status ?? "Queued";
                fd["transit_left"] = f.TransitLeft; fd["transit_total"] = f.TransitTotal; fd["verify_left"] = f.VerifyLeft;
                fr.Add(fd);
            }
            d["freight"] = fr;
            d["next_freight_id"] = c.NextFreightId;
            d["projects_done"] = Arr(c.ProjectsDone.ToArray());
            d["active_project"] = c.ActiveProject ?? ""; d["project_left"] = c.ProjectLeft;
            d["blocked_today"] = c.BlockedToday; d["audit_cd_left"] = c.AuditCdLeft; d["broadcast_cd_left"] = c.BroadcastCdLeft;
            d["next_audit_at"] = c.NextAuditAt; d["next_broadcast_at"] = c.NextBroadcastAt;
            d["rng_state"] = (long)c.RngState; d["dispatch_ready_at"] = c.DispatchReadyAt;
            d["auto_logistics_paused"] = c.AutoLogisticsPaused;
            return d;
        }

        static Dictionary<string, object> ContinentToDict(ContinentState c)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = c.Id; d["name"] = c.Name ?? ""; d["combined"] = c.Combined;
            d["projects_done"] = Arr(c.ProjectsDone.ToArray());
            d["active_project"] = c.ActiveProject ?? ""; d["project_left"] = c.ProjectLeft;
            return d;
        }

        static Dictionary<string, object> GlobalAttackToDict(GlobalAttack a)
        {
            if (a == null) return null;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = a.Id; d["kind"] = a.Kind ?? ""; d["phase"] = a.Phase ?? "pending";
            d["country"] = a.Country; d["region"] = a.Region; d["zone"] = a.Zone; d["continent"] = a.Continent;
            d["target2_region"] = a.Target2Region; d["target2_zone"] = a.Target2Zone; d["target2_country"] = a.Target2Country;
            d["extra_zones"] = a.ExtraZones != null ? Arr(a.ExtraZones) : new List<object>();
            d["extra_countries"] = a.ExtraCountries != null ? Arr(a.ExtraCountries) : new List<object>();
            d["extra_regions"] = a.ExtraRegions != null ? Arr(a.ExtraRegions) : new List<object>();
            d["extra_continents"] = a.ExtraContinents != null ? Arr(a.ExtraContinents) : new List<object>();
            d["was_secured"] = a.WasSecured;
            d["telegraph_left"] = a.TelegraphLeft; d["telegraph_total"] = a.TelegraphTotal; d["duration"] = a.Duration; d["left"] = a.Left;
            d["applied"] = a.Applied; d["counter_key"] = a.CounterKey ?? ""; d["counter_left"] = a.CounterLeft;
            return d;
        }

        static Dictionary<string, object> GlobeToDict(GlobeState g)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["combined"] = g.Combined;
            d["escalation"] = g.Escalation; d["rogue_capacity"] = g.RogueCapacity; d["global_timer"] = g.GlobalTimer;
            d["wmd_ready_at"] = g.WmdReadyAt; d["wmd_pending"] = g.WmdPending; d["ceasefire"] = g.Ceasefire; d["ceasefire_until"] = g.CeasefireUntil;
            d["pending"] = GlobalAttackToDict(g.Pending);
            List<object> act = new List<object>();
            for (int i = 0; i < g.Active.Count; i++) act.Add(GlobalAttackToDict(g.Active[i]));
            d["active"] = act;
            d["next_attack_id"] = g.NextAttackId;
            d["projects_done"] = Arr(g.ProjectsDone.ToArray());
            d["active_project"] = g.ActiveProject ?? ""; d["project_left"] = g.ProjectLeft;
            List<object> lift = new List<object>();
            for (int i = 0; i < g.Lift.Count; i++)
            {
                LiftOrder l = g.Lift[i];
                Dictionary<string, object> ld = new Dictionary<string, object>();
                ld["id"] = l.Id; ld["country"] = l.Country; ld["cargo"] = Arr(l.Cargo); ld["total_cargo"] = l.TotalCargo;
                ld["transit_left"] = l.TransitLeft; ld["transit_total"] = l.TransitTotal; ld["status"] = l.Status ?? "InTransit";
                lift.Add(ld);
            }
            d["lift"] = lift;
            d["next_lift_id"] = g.NextLiftId; d["lift_ready_at"] = g.LiftReadyAt;
            List<object> tfs = new List<object>();
            for (int i = 0; i < g.TfOps.Count; i++)
            {
                TfOp t = g.TfOps[i];
                Dictionary<string, object> td = new Dictionary<string, object>();
                td["kind"] = t.Kind ?? ""; td["country"] = t.Country; td["left"] = t.Left; td["total"] = t.Total;
                tfs.Add(td);
            }
            d["tf_ops"] = tfs;
            d["jtf_ready_at"] = g.JtfReadyAt; d["still_water_ready_at"] = g.StillWaterReadyAt;
            d["reserve"] = Arr(g.Reserve); d["delivered_ring"] = Arr(g.DeliveredRing); d["lost_ring"] = Arr(g.LostRing);
            d["delivered_today"] = g.DeliveredToday; d["lost_today"] = g.LostToday;
            d["last_gri"] = g.LastGri; d["gri_sum"] = g.GriSum;
            d["gri_history"] = Arr(g.GriHistory);
            d["rng_state"] = (long)g.RngState; d["capitulated"] = g.Capitulated;
            return d;
        }

        // ------------------------------------------------------------------ Digest (TECH_SPEC 4.7, C7, C17)
        public string Digest()
        {
            Dictionary<string, object> d = ToDict();
            d.Remove("log");
            d.Remove("modals");
            Dictionary<string, object> meta = d["meta"] as Dictionary<string, object>;
            if (meta != null)
            {
                meta.Remove("settings"); meta.Remove("speed"); meta.Remove("paused"); meta.Remove("focus_zone"); meta.Remove("autosave_due");
            }
            // C17: unit name strings are non-digest; zone-level presentation-only flag none
            List<object> zones = d["zones"] as List<object>;
            if (zones != null)
            {
                for (int zi = 0; zi < zones.Count; zi++)
                {
                    Dictionary<string, object> zd = zones[zi] as Dictionary<string, object>;
                    if (zd == null) continue;
                    List<object> units = zd["units"] as List<object>;
                    if (units == null) continue;
                    for (int ui = 0; ui < units.Count; ui++)
                    {
                        Dictionary<string, object> ud = units[ui] as Dictionary<string, object>;
                        if (ud != null) ud.Remove("name");
                    }
                }
            }
            StringBuilder sb = new StringBuilder(16384);
            Json.WriteCanonical(d, sb, true);
            return Fnv.Hex64(Fnv.Fnv1a64(sb.ToString()));
        }

        /// <summary>Canonical (non-digest) JSON of ToDict - useful for save-size checks and QA diffs.</summary>
        public string ToJson()
        {
            return Json.Write(ToDict());
        }

        // ------------------------------------------------------------------ Save / Load (file slots)
        public bool Save(string dir, string slot)
        {
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(slot)) return false;
            try
            {
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "rt_" + slot + ".json");
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, ToJson(), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
                return true;
            }
            catch (Exception)
            {
                AddLog("warn", "Save failed.", -1);
                return false;
            }
        }

        public static RecoverySim Load(string dir, string slot, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(slot)) { error = "No save file found."; return null; }
            string file = Path.Combine(dir, "rt_" + slot + ".json");
            if (!File.Exists(file)) { error = "No save file found."; return null; }
            string text;
            try { text = File.ReadAllText(file, Encoding.UTF8); }
            catch (Exception) { error = "Save file unreadable."; return null; }
            RecoverySim sim = FromJson(text);
            if (sim == null) { error = "Save file unreadable."; return null; }
            return sim;
        }

        public static RecoverySim FromJson(string json)
        {
            try
            {
                object parsed = Json.Parse(json);
                Dictionary<string, object> root = parsed as Dictionary<string, object>;
                if (root == null) return null;
                CampaignState st = LoadState(root);
                return FromState(st);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------ LoadState (dict -> CampaignState)
        static Dictionary<string, object> RD(object o)
        {
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d == null) throw new SaveUnreadableException("expected object");
            return d;
        }
        static object Req(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v)) throw new SaveUnreadableException("missing key " + k);
            return v;
        }
        static string S(Dictionary<string, object> d, string k) { object v = Req(d, k); if (v == null) return ""; string s = v as string; if (s == null) throw new SaveUnreadableException("expected string " + k); return s; }
        static bool B(Dictionary<string, object> d, string k) { object v = Req(d, k); if (!(v is bool)) throw new SaveUnreadableException("expected bool " + k); return (bool)v; }
        static long Lg(Dictionary<string, object> d, string k)
        {
            object v = Req(d, k);
            if (v is long) return (long)v;
            if (v is int) return (int)v;
            if (v is double) return (long)(double)v;
            throw new SaveUnreadableException("expected int " + k);
        }
        static int I(Dictionary<string, object> d, string k) { return (int)Lg(d, k); }
        static double Db(Dictionary<string, object> d, string k)
        {
            object v = Req(d, k);
            if (v is double) return (double)v;
            if (v is long) return (double)(long)v;
            if (v is int) return (double)(int)v;
            throw new SaveUnreadableException("expected number " + k);
        }
        static uint U(Dictionary<string, object> d, string k) { return unchecked((uint)Lg(d, k)); }
        static double[] DbArr(Dictionary<string, object> d, string k, int len)
        {
            object v = Req(d, k);
            List<object> a = v as List<object>;
            if (a == null) throw new SaveUnreadableException("expected array " + k);
            double[] r = new double[len];
            for (int i = 0; i < len; i++)
            {
                if (i >= a.Count) break;
                object o = a[i];
                if (o is double) r[i] = (double)o;
                else if (o is long) r[i] = (double)(long)o;
                else if (o is int) r[i] = (double)(int)o;
                else throw new SaveUnreadableException("bad number in " + k);
            }
            return r;
        }
        static int[] IntArr(Dictionary<string, object> d, string k, int len)
        {
            object v = Req(d, k);
            List<object> a = v as List<object>;
            if (a == null) throw new SaveUnreadableException("expected array " + k);
            if (len < 0) len = a.Count;
            int[] r = new int[len];
            for (int i = 0; i < len && i < a.Count; i++)
            {
                object o = a[i];
                if (o is long) r[i] = (int)(long)o;
                else if (o is int) r[i] = (int)o;
                else if (o is double) r[i] = (int)(double)o;
                else throw new SaveUnreadableException("bad int in " + k);
            }
            return r;
        }
        static int[] OptIntArr(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return new int[0];
            List<object> a = v as List<object>;
            if (a == null) return new int[0];
            int[] r = new int[a.Count];
            for (int i = 0; i < a.Count; i++)
            {
                object o = a[i];
                if (o is long) r[i] = (int)(long)o; else if (o is double) r[i] = (int)(double)o;
            }
            return r;
        }
        static bool[] BoolArr(Dictionary<string, object> d, string k, int len)
        {
            object v = Req(d, k);
            List<object> a = v as List<object>;
            if (a == null) throw new SaveUnreadableException("expected array " + k);
            bool[] r = new bool[len];
            for (int i = 0; i < len && i < a.Count; i++) { if (!(a[i] is bool)) throw new SaveUnreadableException("bad bool in " + k); r[i] = (bool)a[i]; }
            return r;
        }
        static List<string> StrList(Dictionary<string, object> d, string k)
        {
            object v = Req(d, k);
            List<object> a = v as List<object>;
            if (a == null) throw new SaveUnreadableException("expected array " + k);
            List<string> l = new List<string>();
            for (int i = 0; i < a.Count; i++) { string s = a[i] as string; if (s == null) throw new SaveUnreadableException("bad string in " + k); l.Add(s); }
            return l;
        }
        static List<object> ListOf(Dictionary<string, object> d, string k)
        {
            object v = Req(d, k);
            List<object> a = v as List<object>;
            if (a == null) throw new SaveUnreadableException("expected array " + k);
            return a;
        }
        static double[] OptDblArr(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return new double[0];
            List<object> a = v as List<object>;
            if (a == null) return new double[0];
            double[] r = new double[a.Count];
            for (int i = 0; i < a.Count; i++) { object o = a[i]; r[i] = o is double ? (double)o : (o is long ? (double)(long)o : 0.0); }
            return r;
        }

        public static CampaignState LoadState(Dictionary<string, object> root)
        {
            if (root == null) throw new SaveUnreadableException("null root");
            long ver = Lg(root, "version");
            if (ver != 1) throw new SaveUnreadableException("unsupported version");
            CampaignState s = new CampaignState();

            // meta
            Dictionary<string, object> md = RD(Req(root, "meta"));
            MetaState m = new MetaState();
            m.Version = I(md, "version");
            m.CampaignSeed = I(md, "campaign_seed");
            m.Tick = Lg(md, "tick_count");
            m.Speed = I(md, "speed");
            m.Paused = B(md, "paused");
            m.CommandLevel = I(md, "command_level");
            m.Outcome = S(md, "outcome");
            m.FocusZone = I(md, "focus_zone");
            m.ObjectivesFlags = BoolArr(md, "objectives_flags", Balance.OBJECTIVE_COUNT);
            Dictionary<string, object> sd = RD(Req(md, "stats"));
            StatsState st = new StatsState();
            st.RaidersKilled = I(sd, "raiders_killed"); st.RaiderEscapes = I(sd, "raider_escapes"); st.WavesRepelled = I(sd, "waves_repelled");
            st.RaidsSurvived = I(sd, "raids_survived"); st.Hauls = I(sd, "hauls"); st.ConvoysArrived = I(sd, "convoys_arrived"); st.ConvoysLost = I(sd, "convoys_lost");
            st.AmbushesRepelled = I(sd, "ambushes_repelled"); st.AmbushesCostly = I(sd, "ambushes_costly"); st.AmbushesOverrun = I(sd, "ambushes_overrun");
            st.BuildingsLost = I(sd, "buildings_lost"); st.UnitsLost = I(sd, "units_lost"); st.UnitsTrained = I(sd, "units_trained");
            st.PackagesLaunched = I(sd, "packages_launched"); st.Deliveries = I(sd, "deliveries"); st.FreightArrived = I(sd, "freight_arrived"); st.LiftArrived = I(sd, "lift_arrived");
            st.CyberBlocked = I(sd, "cyber_blocked"); st.CyberSucceeded = I(sd, "cyber_succeeded"); st.CyberCountered = I(sd, "cyber_countered");
            st.CyberCountersUsed = I(sd, "cyber_counters_used"); st.SkimsAudited = I(sd, "skims_audited"); st.OrdersSpoofed = I(sd, "orders_spoofed");
            st.GlobalAttacks = I(sd, "global_attacks"); st.JtfOffensives = I(sd, "jtf_offensives"); st.StillWaters = I(sd, "still_waters");
            st.Delivered = Db(sd, "delivered"); st.CargoLost = Db(sd, "cargo_lost"); st.CargoSpoiled = Db(sd, "cargo_spoiled");
            st.CapacityReducedByDefence = Db(sd, "capacity_reduced_by_defence"); st.CapacityReducedByOffence = Db(sd, "capacity_reduced_by_offence");
            st.CapacityReducedByDeterrence = Db(sd, "capacity_reduced_by_deterrence"); st.CapacityRegen = Db(sd, "capacity_regen");
            m.Stats = st;
            m.LocalCollapseDays = I(md, "local_collapse_days");
            if (md.ContainsKey("first_raid_logged")) m.FirstRaidLogged = B(md, "first_raid_logged");
            if (md.ContainsKey("first_ambush_logged")) m.FirstAmbushLogged = B(md, "first_ambush_logged");
            if (md.ContainsKey("first_cyber_logged")) m.FirstCyberLogged = B(md, "first_cyber_logged");
            m.NarrativeFlags = BoolArr(md, "narrative_flags", 16);
            if (md.ContainsKey("autosave_due")) m.AutosaveDue = B(md, "autosave_due");
            if (md.ContainsKey("settings") && md["settings"] != null)
            {
                Dictionary<string, object> ui = RD(md["settings"]);
                UiSettings u = new UiSettings();
                if (ui.ContainsKey("master_volume")) u.MasterVolume = Db(ui, "master_volume");
                if (ui.ContainsKey("sfx_volume")) u.SfxVolume = Db(ui, "sfx_volume");
                if (ui.ContainsKey("music_volume")) u.MusicVolume = Db(ui, "music_volume");
                if (ui.ContainsKey("ambience_volume")) u.AmbienceVolume = Db(ui, "ambience_volume");
                if (ui.ContainsKey("ui_scale")) u.UiScale = Db(ui, "ui_scale");
                if (ui.ContainsKey("edge_tint")) u.EdgeTint = B(ui, "edge_tint");
                if (ui.ContainsKey("hints_on")) u.HintsOn = B(ui, "hints_on");
                m.Settings = u;
            }
            s.Meta = m;

            // techs
            Dictionary<string, object> td = RD(Req(root, "techs"));
            TechState ts = new TechState();
            ts.Done = StrList(td, "done");
            ts.Active = S(td, "active"); ts.Left = Db(td, "left"); ts.PayingZone = I(td, "paying_zone"); ts.PayingCountry = I(td, "paying_country");
            s.Techs = ts;

            // zones
            List<object> zl = ListOf(root, "zones");
            for (int zi = 0; zi < zl.Count; zi++)
            {
                Dictionary<string, object> zd = RD(zl[zi]);
                ZoneState z = new ZoneState();
                z.Id = I(zd, "id"); z.C = I(zd, "c"); z.K = I(zd, "k"); z.R = I(zd, "r"); z.Z = I(zd, "z");
                z.Name = S(zd, "name"); z.Home = B(zd, "home"); z.Biome = S(zd, "biome"); z.Kind = S(zd, "kind"); z.PopInit = I(zd, "pop_init");
                z.State = S(zd, "state"); z.Mode = S(zd, "mode"); z.Established = B(zd, "established");
                z.Stock = DbArr(zd, "stock", 8);
                z.Control = Db(zd, "control"); z.Stability = Db(zd, "stability"); z.Threat = Db(zd, "threat"); z.Pop = Db(zd, "pop");
                z.KeyRestored = BoolArr(zd, "key_restored", 4);
                z.RpMultNext = Db(zd, "rp_mult_next"); z.RrgGpNextDaily = Db(zd, "rrg_gp_next_daily"); z.RrgBuffUntil = Db(zd, "rrg_buff_until");
                z.Posture = S(zd, "posture"); z.AutoSupply = B(zd, "auto_supply"); z.AutoHaul = B(zd, "auto_haul");
                Dictionary<string, object> rdd = RD(Req(zd, "raid"));
                RaidState rs = new RaidState();
                rs.Timer = Db(rdd, "timer"); rs.WaveCount = I(rdd, "wave_count"); rs.NextRaiderId = I(rdd, "next_raider_id");
                rs.WaveAlive = I(rdd, "wave_alive"); rs.PlannedBudget = I(rdd, "planned_budget"); rs.PlannedGate = I(rdd, "planned_gate");
                rs.PlannedComp = S(rdd, "planned_comp"); rs.LastWaveEscapes = I(rdd, "last_wave_escapes");
                z.Raid = rs;
                z.ExpeditionLeft = Db(zd, "expedition_left"); z.OpLeft = Db(zd, "op_left"); z.TransitKind = S(zd, "transit_kind");
                List<object> bl = ListOf(zd, "buildings");
                for (int i = 0; i < bl.Count; i++)
                {
                    Dictionary<string, object> bd = RD(bl[i]);
                    BuildingState b = new BuildingState();
                    b.Id = I(bd, "id"); b.Type = S(bd, "type"); b.Tx = I(bd, "tx"); b.Ty = I(bd, "ty");
                    b.Built = B(bd, "built"); b.BuildLeft = Db(bd, "build_left"); b.Hp = Db(bd, "hp"); b.Destroyed = B(bd, "destroyed");
                    b.TrainKind = S(bd, "train_kind"); b.TrainLeft = Db(bd, "train_left");
                    z.Buildings.Add(b);
                }
                List<object> ul = ListOf(zd, "units");
                for (int i = 0; i < ul.Count; i++)
                {
                    Dictionary<string, object> ud = RD(ul[i]);
                    UnitState u = new UnitState();
                    u.Id = I(ud, "id"); u.Kind = S(ud, "kind"); u.Name = S(ud, "name"); u.X = Db(ud, "x"); u.Y = Db(ud, "y");
                    u.Hp = Db(ud, "hp"); u.HpMax = Db(ud, "hp_max"); u.Kills = I(ud, "kills");
                    u.Task = S(ud, "task"); u.TargetId = I(ud, "target_id"); u.GoalX = Db(ud, "goal_x"); u.GoalY = Db(ud, "goal_y");
                    u.WorkLeft = Db(ud, "work_left"); u.Cooldown = Db(ud, "cooldown"); u.RecipeKey = S(ud, "recipe_key");
                    u.Cargo = DbArr(ud, "cargo", 8);
                    int[] path = OptIntArr(ud, "path");
                    u.Path = path.Length > 0 ? path : null;
                    u.PathIdx = I(ud, "path_idx"); u.RepathLeft = Db(ud, "repath_left");
                    u.StuckTime = Db(ud, "stuck_time"); u.SideTime = Db(ud, "side_time"); u.SideDir = Db(ud, "side_dir");
                    u.LastPathX = Db(ud, "last_path_x"); u.LastPathY = Db(ud, "last_path_y"); u.HasLastPath = B(ud, "has_last_path");
                    z.Units.Add(u);
                }
                List<object> rl = ListOf(zd, "raiders");
                for (int i = 0; i < rl.Count; i++)
                {
                    Dictionary<string, object> rd = RD(rl[i]);
                    RaiderState r = new RaiderState();
                    r.Id = I(rd, "id"); r.Kind = S(rd, "kind"); r.X = Db(rd, "x"); r.Y = Db(rd, "y"); r.Hp = Db(rd, "hp"); r.HpMax = Db(rd, "hp_max");
                    r.Cargo = DbArr(rd, "cargo", 8); r.Goal = S(rd, "goal"); r.TargetId = I(rd, "target_id");
                    r.GoalX = Db(rd, "goal_x"); r.GoalY = Db(rd, "goal_y"); r.WorkLeft = Db(rd, "work_left"); r.Cooldown = Db(rd, "cooldown");
                    r.Fuse = Db(rd, "fuse"); r.SiphonSecs = Db(rd, "siphon_secs"); r.RepathLeft = Db(rd, "repath_left");
                    int[] path = OptIntArr(rd, "path");
                    r.Path = path.Length > 0 ? path : null;
                    r.PathIdx = I(rd, "path_idx"); r.Wave = I(rd, "wave");
                    r.StuckTime = Db(rd, "stuck_time"); r.SideTime = Db(rd, "side_time"); r.SideDir = Db(rd, "side_dir");
                    r.LastPathX = Db(rd, "last_path_x"); r.LastPathY = Db(rd, "last_path_y"); r.HasLastPath = B(rd, "has_last_path");
                    z.Raiders.Add(r);
                }
                List<object> sl = ListOf(zd, "sites");
                for (int i = 0; i < sl.Count; i++)
                {
                    Dictionary<string, object> sdd = RD(sl[i]);
                    SiteState site = new SiteState();
                    site.Id = I(sdd, "id"); site.Kind = S(sdd, "kind"); site.Key = B(sdd, "key"); site.Tx = I(sdd, "tx"); site.Ty = I(sdd, "ty");
                    site.State = S(sdd, "state"); site.Cache = DbArr(sdd, "cache", 8);
                    z.Sites.Add(site);
                }
                z.Garrison = IntArr(zd, "garrison", 9);
                List<object> ql = ListOf(zd, "rebuild_queue");
                for (int i = 0; i < ql.Count; i++)
                {
                    Dictionary<string, object> qd = RD(ql[i]);
                    RebuildItem it = new RebuildItem();
                    it.Type = S(qd, "type"); it.Left = Db(qd, "left");
                    z.RebuildQueue.Add(it);
                }
                z.DestroyedToday = B(zd, "destroyed_today"); z.PendingEventK = I(zd, "pending_event_k");
                z.NextBuildingId = I(zd, "next_building_id"); z.NextUnitId = I(zd, "next_unit_id");
                z.DeliveredToday = Db(zd, "delivered_today"); z.LostToday = Db(zd, "lost_today"); z.SecureLatch = S(zd, "secure_latch");
                // per-zone RNG states (missing -> re-derive from seed so old/hand-written saves still load)
                if (zd.ContainsKey("rng_raid")) z.RngRaid = U(zd, "rng_raid");
                else z.RngRaid = new Rng(Seeds.ZoneStream(Seeds.ZoneSeed(m.CampaignSeed, z.C, z.K, z.R, z.Z), Salts.ZoneRaid)).StateU;
                if (zd.ContainsKey("rng_loot")) z.RngLoot = U(zd, "rng_loot");
                else z.RngLoot = new Rng(Seeds.ZoneStream(Seeds.ZoneSeed(m.CampaignSeed, z.C, z.K, z.R, z.Z), Salts.ZoneLoot)).StateU;
                if (zd.ContainsKey("rng_events")) z.RngEvents = U(zd, "rng_events");
                else z.RngEvents = new Rng(Seeds.ZoneStream(Seeds.ZoneSeed(m.CampaignSeed, z.C, z.K, z.R, z.Z), Salts.ZoneEvents)).StateU;
                if (z.RngRaid == 0u) z.RngRaid = 0x9E3779B9u;
                if (z.RngLoot == 0u) z.RngLoot = 0x9E3779B9u;
                if (z.RngEvents == 0u) z.RngEvents = 0x9E3779B9u;
                s.Zones.Add(z);
            }

            // regions
            List<object> rgl = ListOf(root, "regions");
            for (int i = 0; i < rgl.Count; i++)
            {
                Dictionary<string, object> rd = RD(rgl[i]);
                RegionState r = new RegionState();
                r.Id = I(rd, "id"); r.C = I(rd, "c"); r.K = I(rd, "k"); r.R = I(rd, "r"); r.Name = S(rd, "name");
                r.Opened = B(rd, "opened"); r.Combined = B(rd, "combined"); r.HubZone = I(rd, "hub_zone");
                r.Interdiction = Db(rd, "interdiction"); r.Intel = Db(rd, "intel"); r.IntelSpentToday = Db(rd, "intel_spent_today");
                r.ReconUntil = DbArr(rd, "recon_until", 8); r.AirCoverUntil = Db(rd, "air_cover_until"); r.ReconFlightUntil = Db(rd, "recon_flight_until");
                r.AutoPausedUntil = Db(rd, "auto_paused_until");
                r.ProjectsDone = StrList(rd, "projects_done");
                r.ActiveProject = S(rd, "active_project"); r.ProjectLeft = Db(rd, "project_left");
                List<object> cul = ListOf(rd, "convoy_units");
                for (int k = 0; k < cul.Count; k++)
                {
                    Dictionary<string, object> cd = RD(cul[k]);
                    ConvoyUnitState cu = new ConvoyUnitState();
                    cu.Id = I(cd, "id"); cu.Kind = S(cd, "kind"); cu.State = S(cd, "state");
                    cu.TrainLeft = Db(cd, "train_left"); cu.ReturnLeft = Db(cd, "return_left"); cu.Hp = Db(cd, "hp"); cu.HpMax = Db(cd, "hp_max"); cu.ConvoyId = I(cd, "convoy_id");
                    r.ConvoyUnits.Add(cu);
                }
                r.NextConvoyUnitId = I(rd, "next_convoy_unit_id");
                List<object> cvl = ListOf(rd, "convoys");
                for (int k = 0; k < cvl.Count; k++)
                {
                    Dictionary<string, object> cd = RD(cvl[k]);
                    ConvoyOrder co = new ConvoyOrder();
                    co.Id = I(cd, "id"); co.Origin = I(cd, "origin"); co.Dest = I(cd, "dest");
                    co.Path = IntArr(cd, "path", -1);
                    co.Cargo = DbArr(cd, "cargo", 8);
                    co.Transports = IntArr(cd, "transports", -1);
                    co.Escorts = IntArr(cd, "escorts", -1);
                    co.Verified = B(cd, "verified"); co.DepartAt = Db(cd, "depart_at"); co.Status = S(cd, "status");
                    co.LegIdx = I(cd, "leg_idx"); co.LegLeft = Db(cd, "leg_left"); co.LegSecs = Db(cd, "leg_secs"); co.ReturnLeft = Db(cd, "return_left");
                    co.AmbushRolled = B(cd, "ambush_rolled"); co.AmbushResolved = B(cd, "ambush_resolved"); co.AmbushResult = S(cd, "ambush_result");
                    co.TotalCargo = Db(cd, "total_cargo"); co.IsAutoSupply = B(cd, "is_auto_supply"); co.SourceZone = I(cd, "source_zone");
                    co.RegionId = r.Id;
                    r.Convoys.Add(co);
                }
                r.NextConvoyId = I(rd, "next_convoy_id");
                r.RngState = U(rd, "rng_state");
                s.Regions.Add(r);
            }

            // countries
            List<object> col = ListOf(root, "countries");
            for (int i = 0; i < col.Count; i++)
            {
                Dictionary<string, object> cd = RD(col[i]);
                CountryState c = new CountryState();
                c.Id = I(cd, "id"); c.C = I(cd, "c"); c.K = I(cd, "k"); c.Name = S(cd, "name"); c.Combined = B(cd, "combined"); c.DirectorateAligned = cd.ContainsKey("directorate_aligned") ? B(cd, "directorate_aligned") : (c.K == 2); c.CapitalZone = I(cd, "capital_zone");
                c.CyberThreat = Db(cd, "cyber_threat"); c.CyberTimer = Db(cd, "cyber_timer"); c.CyberTeams = I(cd, "cyber_teams"); c.TeamLeft = Db(cd, "team_left");
                c.Attack = LoadCyberAttack(cd.ContainsKey("attack") ? cd["attack"] : null);
                c.Pending = LoadCyberAttack(cd.ContainsKey("pending") ? cd["pending"] : null);
                c.NextAttackId = I(cd, "next_attack_id"); c.GateCount = I(cd, "gate_count"); c.RrgCharges = I(cd, "rrg_charges");
                c.RrgCooldownLeft = Db(cd, "rrg_cooldown_left"); c.RrgReadyAt = Db(cd, "rrg_ready_at");
                List<object> fl = ListOf(cd, "freight");
                for (int k = 0; k < fl.Count; k++)
                {
                    Dictionary<string, object> fd = RD(fl[k]);
                    FreightOrder fo = new FreightOrder();
                    fo.Id = I(fd, "id"); fo.FromZone = I(fd, "from_zone"); fo.ToZone = I(fd, "to_zone"); fo.Cargo = DbArr(fd, "cargo", 8);
                    fo.TotalCargo = Db(fd, "total_cargo"); fo.Verified = B(fd, "verified"); fo.Status = S(fd, "status");
                    fo.TransitLeft = Db(fd, "transit_left"); fo.TransitTotal = Db(fd, "transit_total"); fo.VerifyLeft = Db(fd, "verify_left");
                    c.Freight.Add(fo);
                }
                c.NextFreightId = I(cd, "next_freight_id");
                c.ProjectsDone = StrList(cd, "projects_done");
                c.ActiveProject = S(cd, "active_project"); c.ProjectLeft = Db(cd, "project_left");
                c.BlockedToday = B(cd, "blocked_today"); c.AuditCdLeft = Db(cd, "audit_cd_left"); c.BroadcastCdLeft = Db(cd, "broadcast_cd_left");
                c.NextAuditAt = Db(cd, "next_audit_at"); c.NextBroadcastAt = Db(cd, "next_broadcast_at");
                c.RngState = U(cd, "rng_state"); c.DispatchReadyAt = Db(cd, "dispatch_ready_at");
                c.AutoLogisticsPaused = cd.ContainsKey("auto_logistics_paused") ? B(cd, "auto_logistics_paused") : false;
                s.Countries.Add(c);
            }

            // continents
            List<object> ctl = ListOf(root, "continents");
            for (int i = 0; i < ctl.Count; i++)
            {
                Dictionary<string, object> cd = RD(ctl[i]);
                ContinentState c = new ContinentState();
                c.Id = I(cd, "id"); c.Name = S(cd, "name"); c.Combined = B(cd, "combined");
                c.ProjectsDone = StrList(cd, "projects_done");
                c.ActiveProject = S(cd, "active_project"); c.ProjectLeft = Db(cd, "project_left");
                s.Continents.Add(c);
            }

            // globe
            Dictionary<string, object> gd = RD(Req(root, "globe"));
            GlobeState g = new GlobeState();
            g.Combined = gd.ContainsKey("combined") ? B(gd, "combined") : false;
            g.Escalation = Db(gd, "escalation"); g.RogueCapacity = Db(gd, "rogue_capacity"); g.GlobalTimer = Db(gd, "global_timer");
            g.WmdReadyAt = Db(gd, "wmd_ready_at"); g.WmdPending = B(gd, "wmd_pending"); g.Ceasefire = B(gd, "ceasefire"); g.CeasefireUntil = Db(gd, "ceasefire_until");
            g.Pending = LoadGlobalAttack(gd.ContainsKey("pending") ? gd["pending"] : null);
            List<object> gal = ListOf(gd, "active");
            for (int i = 0; i < gal.Count; i++) g.Active.Add(LoadGlobalAttack(gal[i]));
            g.NextAttackId = I(gd, "next_attack_id");
            g.ProjectsDone = StrList(gd, "projects_done");
            g.ActiveProject = S(gd, "active_project"); g.ProjectLeft = Db(gd, "project_left");
            List<object> ll = ListOf(gd, "lift");
            for (int i = 0; i < ll.Count; i++)
            {
                Dictionary<string, object> ld = RD(ll[i]);
                LiftOrder lo = new LiftOrder();
                lo.Id = I(ld, "id"); lo.Country = I(ld, "country"); lo.Cargo = DbArr(ld, "cargo", 8); lo.TotalCargo = Db(ld, "total_cargo");
                lo.TransitLeft = Db(ld, "transit_left"); lo.TransitTotal = Db(ld, "transit_total"); lo.Status = S(ld, "status");
                g.Lift.Add(lo);
            }
            g.NextLiftId = I(gd, "next_lift_id"); g.LiftReadyAt = Db(gd, "lift_ready_at");
            List<object> tl = ListOf(gd, "tf_ops");
            for (int i = 0; i < tl.Count; i++)
            {
                Dictionary<string, object> td2 = RD(tl[i]);
                TfOp t = new TfOp();
                t.Kind = S(td2, "kind"); t.Country = I(td2, "country"); t.Left = Db(td2, "left"); t.Total = Db(td2, "total");
                g.TfOps.Add(t);
            }
            g.JtfReadyAt = Db(gd, "jtf_ready_at"); g.StillWaterReadyAt = Db(gd, "still_water_ready_at");
            g.Reserve = DbArr(gd, "reserve", 8); g.DeliveredRing = DbArr(gd, "delivered_ring", 3); g.LostRing = DbArr(gd, "lost_ring", 3);
            g.DeliveredToday = Db(gd, "delivered_today"); g.LostToday = Db(gd, "lost_today");
            g.LastGri = Db(gd, "last_gri"); g.GriSum = Db(gd, "gri_sum");
            g.GriHistory = OptDblArr(gd, "gri_history");
            g.RngState = U(gd, "rng_state"); g.Capitulated = B(gd, "capitulated");
            s.Globe = g;

            // modals
            List<object> mods = ListOf(root, "modals");
            for (int i = 0; i < mods.Count; i++)
            {
                Dictionary<string, object> md2 = RD(mods[i]);
                ModalState ms = new ModalState();
                ms.Kind = S(md2, "kind"); ms.ZoneId = I(md2, "zone_id"); ms.K = I(md2, "k"); ms.Country = I(md2, "country");
                s.Modals.Add(ms);
            }
            // log
            List<object> logs = ListOf(root, "log");
            for (int i = 0; i < logs.Count; i++)
            {
                Dictionary<string, object> ld = RD(logs[i]);
                LogEntry le = new LogEntry();
                le.Kind = S(ld, "kind"); le.Tick = Lg(ld, "tick"); le.ZoneId = I(ld, "zone_id"); le.Text = S(ld, "text");
                s.Log.Add(le);
            }
            return s;
        }

        static CyberAttack LoadCyberAttack(object o)
        {
            if (o == null) return null;
            Dictionary<string, object> d = RD(o);
            CyberAttack a = new CyberAttack();
            a.Id = I(d, "id"); a.Kind = S(d, "kind"); a.Scope = S(d, "scope"); a.Region = I(d, "region"); a.PoolZone = I(d, "pool_zone");
            a.SiphonKey = S(d, "siphon_key"); a.SiphonTotal = Db(d, "siphon_total"); a.SiphonRemaining = Db(d, "siphon_remaining"); a.SiphonRate = Db(d, "siphon_rate");
            a.Duration = Db(d, "duration"); a.Left = Db(d, "left"); a.Revealed = B(d, "revealed"); a.OnsetRolled = B(d, "onset_rolled"); a.Ended = B(d, "ended");
            a.EndReason = S(d, "end_reason"); a.CounterKey = S(d, "counter_key"); a.CounterLeft = Db(d, "counter_left"); a.CounterHacked = B(d, "counter_hacked");
            return a;
        }

        static GlobalAttack LoadGlobalAttack(object o)
        {
            if (o == null) return null;
            Dictionary<string, object> d = RD(o);
            GlobalAttack a = new GlobalAttack();
            a.Id = I(d, "id"); a.Kind = S(d, "kind"); a.Phase = S(d, "phase");
            a.Country = I(d, "country"); a.Region = I(d, "region"); a.Zone = I(d, "zone"); a.Continent = I(d, "continent");
            a.Target2Region = I(d, "target2_region"); a.Target2Zone = I(d, "target2_zone"); a.Target2Country = I(d, "target2_country");
            a.ExtraZones = OptIntArr(d, "extra_zones"); a.ExtraCountries = OptIntArr(d, "extra_countries"); a.ExtraRegions = OptIntArr(d, "extra_regions");
            a.ExtraContinents = d.ContainsKey("extra_continents") ? OptIntArr(d, "extra_continents") : null;
            a.WasSecured = d.ContainsKey("was_secured") ? B(d, "was_secured") : false;
            a.TelegraphLeft = Db(d, "telegraph_left"); a.TelegraphTotal = Db(d, "telegraph_total"); a.Duration = Db(d, "duration"); a.Left = Db(d, "left");
            a.Applied = B(d, "applied"); a.CounterKey = S(d, "counter_key"); a.CounterLeft = Db(d, "counter_left");
            return a;
        }
    }
}

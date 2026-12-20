using System;
using System.Collections.Generic;
using System.Text;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    /// <summary>
    /// Phase 4 national layer (R11a; GDD 7.1-7.6, TECH_SPEC 4.3 step 5 / daily step C / C10 / C14 / C18).
    /// Partial class:
    ///   - New Region Expedition gaps (sim-region helper hooks),
    ///   - national_authority bootstrap + CombineCountry + natcap stockpile helpers,
    ///   - National Freight IssueFreight / Verify / Verify All / spoof / dispatch / arrival,
    ///   - CyberDirector: gate roll (AP / p_success), kind weights, target picks, onset & detection,
    ///     6 kinds with durations/effects, counters (Reroute, Audit, Stand Down, Verify All, Isolate Grid,
    ///     Reboot Uplink, Emergency Broadcast), Trace & Counter, Cyber Teams,
    ///   - RRG (strike / reinforce / air_cover), Strategic Recon Flight,
    ///   - 8 national projects + 7 T3 techs effects (hooks read by economy / queries),
    ///   - daily step C (cyber_threat drift, blocked flag reset), cooldown expiries.
    /// RNG: country stream (co.RngState, Salts.CountryCyber) is the only stream used here.
    /// </summary>
    public partial class RecoverySim
    {
        // ================================================================== RNG stream helpers
        Rng OpenCyber(CountryState co) { return new Rng(co.RngState); }
        void CloseCyber(CountryState co, Rng r) { co.RngState = r.StateU; }

        static double CeilEps(double x) { return Math.Ceiling(x - 1e-9); }

        static int ResourceIndexOf(string key)
        {
            if (key == null) return -1;
            for (int i = 0; i < 8; i++) if (Balance.RESOURCE_KEYS[i] == key) return i;
            return -1;
        }

        // ================================================================== Shared state predicates
        internal bool CountryNationalPostAlive(CountryState co)
        {
            if (co == null || co.CapitalZone < 0 || co.CapitalZone >= _state.Zones.Count) return false;
            return IsAlive(_state.Zones[co.CapitalZone], "natcap");
        }

        internal bool CountryNationalPostAlive(int countryId)
        {
            if (countryId < 0 || countryId >= _state.Countries.Count) return false;
            return CountryNationalPostAlive(_state.Countries[countryId]);
        }

        /// <summary>Permanent national project effect (project done in a combined country).</summary>
        internal bool CountryHasProject(CountryState co, string key)
        {
            return co != null && co.Combined && co.ProjectsDone != null && co.ProjectsDone.Contains(key);
        }

        /// <summary>nat_rail: global effect (any combined country that built it).</summary>
        public bool HasNatRail()
        {
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];
                if (co.Combined && co.ProjectsDone != null && co.ProjectsDone.Contains("nat_rail")) return true;
            }
            return false;
        }

        // ---- Phase 5 hooks (Globe.Active is always empty in Phase 4; wired so R12 needs no edits)
        internal bool IsCountryBlockaded(int countryId)
        {
            GlobeState g = _state.Globe;
            if (g == null || g.Active == null) return false;
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a != null && a.Kind == "blockade" && a.Country == countryId && a.Phase != "done") return true;
            }
            return false;
        }

        internal bool IsCountryUnderEconomicShock(int countryId)
        {
            GlobeState g = _state.Globe;
            if (g == null || g.Active == null) return false;
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a != null && a.Kind == "economic_shock" && a.Country == countryId && a.Phase != "done") return true;
            }
            return false;
        }

        internal CyberAttack ActiveAttackOfCountry(int countryId)
        {
            if (countryId < 0 || countryId >= _state.Countries.Count) return null;
            CyberAttack a = _state.Countries[countryId].Attack;
            return (a != null && !a.Ended) ? a : null;
        }

        internal bool CountryUnderAttackKind(int countryId, string kind)
        {
            CyberAttack a = ActiveAttackOfCountry(countryId);
            return a != null && a.Kind == kind;
        }

        internal CyberAttack RegionAttackOfKind(int regionId, string kind)
        {
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CyberAttack a = ActiveAttackOfCountry(i);
                if (a != null && a.Kind == kind && a.Scope == "region" && a.Region == regionId) return a;
            }
            return null;
        }

        internal bool RegionUnderBlackout(int regionId) { return RegionAttackOfKind(regionId, "blackout") != null; }
        internal bool RegionUnderGridShutdown(int regionId) { return RegionAttackOfKind(regionId, "grid_shutdown") != null; }
        internal bool RegionUnderDroneJam(int regionId) { return RegionAttackOfKind(regionId, "drone_jam") != null; }
        internal bool CountryUnderOrderSpoof(int countryId) { return CountryUnderAttackKind(countryId, "order_spoof"); }
        internal bool CountryUnderMisinfo(int countryId) { return CountryUnderAttackKind(countryId, "misinfo"); }

        /// <summary>Grid shutdown supply multiplier: x0.5 base, x0.75 with grid_isolation or nat_microgrid.</summary>
        internal double GridSupplyMultOf(ZoneState z)
        {
            if (z == null) return 1.0;
            int rid = Ids.RegionOfZone(z.Id);
            if (!RegionUnderGridShutdown(rid)) return 1.0;
            bool soft = HasTech("grid_isolation") || CountryHasProject(_state.Countries[Ids.CountryOfZone(z.Id)], "nat_microgrid");
            return soft ? Balance.Cyber.GRID_SUPPLY_MULT_SOFT : Balance.Cyber.GRID_SUPPLY_MULT;
        }

        internal bool GridShutdownStabilityApplies(ZoneState z)
        {
            if (z == null) return false;
            if (!RegionUnderGridShutdown(Ids.RegionOfZone(z.Id))) return false;
            // nat_microgrid: "Stability extra term removed"
            return !CountryHasProject(_state.Countries[Ids.CountryOfZone(z.Id)], "nat_microgrid");
        }

        internal bool DronesGrounded(ZoneState z)
        {
            return z != null && RegionUnderDroneJam(Ids.RegionOfZone(z.Id));
        }

        internal bool AutoHaulDisabled(ZoneState z)
        {
            return z != null && RegionUnderBlackout(Ids.RegionOfZone(z.Id));
        }

        /// <summary>Country auto-logistics pause (order_spoof STAND DOWN or PauseAutoLogistics).</summary>
        internal bool CountryAutoLogisticsPaused(int countryId)
        {
            if (countryId < 0 || countryId >= _state.Countries.Count) return false;
            return _state.Countries[countryId].AutoLogisticsPaused;
        }

        internal bool RegionAutoSupplyPaused(RegionState reg)
        {
            if (reg == null) return true;
            if (RegionUnderBlackout(reg.Id)) return true;
            if (GlobeUnderOrbital()) return true;     // R12a orbital_disruption: auto-supply paused everywhere
            int cid = Ids.CountryOfZone(Ids.ZoneIdOfRegionSlot(reg.Id, 0));
            return CountryAutoLogisticsPaused(cid);
        }

        int RrgMaxCharges()
        {
            int n = Balance.Cyber.RRG_BASE_CHARGES;
            if (HasTech("joint_task_force")) n += 1;
            if (HasTech("unified_command")) n += 1;
            return n;
        }

        double RrgCooldownSecs()
        {
            double cd = HasTech("joint_task_force") ? (Balance.Cyber.RRG_COOLDOWN - Balance.Cyber.RRG_COOLDOWN_BONUS) : Balance.Cyber.RRG_COOLDOWN;
            if (GlobeHasProject("glob_stability_force")) cd -= Balance.Cyber.RRG_COOLDOWN_BONUS;   // R12a: -30 s in all countries
            return cd > 0 ? cd : 0;
        }

        // ================================================================== Tick step 5 (TECH_SPEC 4.3)
        void TickCountries(double t)
        {
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];

                // signal_corps: all orders auto-verified
                if (HasTech("signal_corps") && co.Freight != null)
                {
                    for (int f = 0; f < co.Freight.Count; f++)
                        if (!co.Freight[f].Verified) { co.Freight[f].Verified = true; co.Freight[f].VerifyLeft = 0; }
                }

                // Cyber Team training (20 s, one timer per country)
                if (co.TeamLeft > 0)
                {
                    co.TeamLeft -= DT;
                    if (co.TeamLeft <= 1e-9)
                    {
                        co.TeamLeft = 0;
                        if (co.CyberTeams < Balance.Cyber.TEAM_MAX) co.CyberTeams++;
                        AddLog("info", "Cyber Team ready (" + co.Name + ") \u2014 " + co.CyberTeams + "/" + Balance.Cyber.TEAM_MAX + ".", co.CapitalZone);
                    }
                }

                // HUD cooldown leftovers (time-based truth: NextAuditAt / NextBroadcastAt)
                co.AuditCdLeft = co.NextAuditAt > t + 1e-9 ? Math.Max(0.0, co.NextAuditAt - t) : 0.0;
                co.BroadcastCdLeft = co.NextBroadcastAt > t + 1e-9 ? Math.Max(0.0, co.NextBroadcastAt - t) : 0.0;

                // RRG shared cooldown -> refill charges to max when ready
                if (co.RrgCooldownLeft > 0 || co.RrgReadyAt > 0)
                {
                    co.RrgCooldownLeft = co.RrgReadyAt > t + 1e-9 ? Math.Max(0.0, co.RrgReadyAt - t) : 0.0;
                    if (t + 1e-9 >= co.RrgReadyAt)
                    {
                        co.RrgReadyAt = 0; co.RrgCooldownLeft = 0;
                        if (co.Combined) co.RrgCharges = RrgMaxCharges();
                    }
                }

                // National Freight: verify timers, transit, arrivals, dispatch
                TickFreight(co, t);

                // National project timer (C18: per tick by DT; one active project per country)
                if (co.ActiveProject != null && co.ActiveProject.Length > 0)
                {
                    co.ProjectLeft -= DT;
                    if (co.ProjectLeft <= 1e-9) CompleteCountryProject(co);
                }

                if (!co.Combined) continue;

                // Active attack per-tick effects & counter channel
                if (co.Attack != null) TickActiveAttack(co, co.Attack, t);

                // Pending telegraph (signal_corps 30 s) -> onset
                if (co.Pending != null)
                {
                    co.Pending.Left -= DT;
                    if (co.Pending.Left <= 1e-9)
                    {
                        CyberAttack a = co.Pending;
                        co.Pending = null;
                        a.Left = a.Duration;
                        co.Attack = a;
                        Rng cyber = OpenCyber(co);
                        OnsetAttack(co, a, t, cyber);
                        CloseCyber(co, cyber);
                    }
                }

                // cyber_timer counts down only while no attack/pending; at 0 -> GATE (paused by WMD Ceasefire, GDD 8.3)
                if (co.Attack == null && co.Pending == null && co.CyberTimer > 0 && !CeasefireActive(t))
                {
                    co.CyberTimer -= DT;
                    if (co.CyberTimer <= 1e-9)
                    {
                        co.CyberTimer = 0;
                        CyberGate(co, t);
                    }
                }
            }
        }

        // ================================================================== Daily step C (TECH_SPEC 4.3)
        void TickCountriesDaily(double t)
        {
            int T = RogueTier();
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];
                if (!co.Combined) { co.BlockedToday = false; continue; }
                int secured = 0;
                for (int zi = 0; zi < 15; zi++) if (_state.Zones[co.Id * 15 + zi].State == "Secured") secured++;
                double drift = Balance.Cyber.THREAT_DRIFT_BASE + Balance.Cyber.THREAT_DRIFT_T * T + Balance.Cyber.THREAT_DRIFT_SECURED * secured;
                if (HasTech("cyber_command")) drift += Balance.Cyber.THREAT_DRIFT_CYBER_COMMAND;
                drift += Balance.Cyber.THREAT_DRIFT_TEAM * Math.Min(Balance.Cyber.THREAT_DRIFT_TEAM_CAP, co.CyberTeams);
                if (CountryHasProject(co, "nat_ledger")) drift += Balance.Cyber.THREAT_DRIFT_NAT_LEDGER;
                if (co.BlockedToday) drift += Balance.Cyber.THREAT_DRIFT_BLOCKED;
                co.CyberThreat = Num.Clamp(co.CyberThreat + drift, 0.0, 100.0);
                co.BlockedToday = false;
            }
        }

        // ================================================================== CombineCountry (GDD 3.3, 7.1)
        public bool CombineCountry(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            string reason = CombineDeniedReason(1, countryId);
            if (reason.Length > 0) return Refuse(reason, -1);
            CountryState co = _state.Countries[countryId];
            co.Combined = true;
            if (_state.Meta.CommandLevel < 2) _state.Meta.CommandLevel = 2;
            // R12a: global_timer starts 180 s when L reaches 2 (GDD 8.4)
            if (_state.Globe.GlobalTimer <= 1e-9 && _state.Globe.Pending == null && _state.Globe.NextAttackId == 1 && !_state.Globe.Ceasefire)
                _state.Globe.GlobalTimer = Balance.GLOBAL_TIMER_START;
            // CyberDirector: timer 120 s, threat 15 at combine; RRG charges refilled
            co.CyberTimer = Balance.CYBER_TIMER_START;
            co.CyberThreat = Balance.CYBER_THREAT_AT_COMBINE;
            co.RrgCharges = RrgMaxCharges();
            co.RrgReadyAt = 0; co.RrgCooldownLeft = 0;
            AddLog("signal", "NATIONAL COMMAND \u2014 " + co.Name + " is secured.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
            if (!_state.Meta.NarrativeFlags[NF_NATIONAL_COMBINE])
            {
                _state.Meta.NarrativeFlags[NF_NATIONAL_COMBINE] = true;
            }
            return true;
        }

        // ================================================================== National projects (GDD 7.2, C18)
        public bool StartCountryProject(int countryId, string key)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            ProjectDef pd = T.Project(key);
            if (pd == null || pd.Scope != "country") return false;
            string reason = ProjectDisabledReason(key, countryId);
            if (reason.Length > 0) return Refuse(reason, -1);
            CountryState co = _state.Countries[countryId];
            ZoneState cap = _state.Zones[co.CapitalZone];
            PayFrom(cap, pd.Cost);
            co.ActiveProject = key; co.ProjectLeft = pd.Secs;
            AddLog("info", "National project started: " + pd.Name + ".", cap.Id);
            return true;
        }

        void CompleteCountryProject(CountryState co)
        {
            string key = co.ActiveProject;
            if (key == null || key.Length == 0) { co.ProjectLeft = 0; return; }
            ProjectDef pd = T.Project(key);
            co.ActiveProject = ""; co.ProjectLeft = 0;
            if (!co.ProjectsDone.Contains(key)) co.ProjectsDone.Add(key);
            AddLog("info", (pd != null ? pd.Name : key) + " complete.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
        }

        // ================================================================== National Freight (GDD 7.3, C14)
        bool IsFreightPoolZone(CountryState co, int zoneId)
        {
            if (zoneId < 0 || zoneId >= Ids.ZoneCount) return false;
            if (Ids.CountryOfZone(zoneId) != co.Id) return false;
            if (co.CapitalZone == zoneId) return IsAlive(_state.Zones[zoneId], "natcap");
            RegionState reg = _state.Regions[Ids.RegionOfZone(zoneId)];
            return reg != null && reg.HubZone == zoneId && IsAlive(_state.Zones[zoneId], "hub");
        }

        public double FreightTransitSecs(int countryId, double totalCargo)
        {
            double baseT = Balance.National.FREIGHT_BASE_SECS + Balance.National.FREIGHT_SECS_PER_10 * CeilEps(totalCargo / Balance.National.FREIGHT_CARGO_DIV);
            double mods = 1.0;
            if (HasNatRail()) mods *= Balance.National.FREIGHT_TIME_RAIL;
            if (HasTech("joint_logistics")) mods *= Balance.National.FREIGHT_TIME_JOINT_LOGISTICS;
            if (HasContAirlift(countryId)) mods *= Balance.National.LIFT_TIME_MOD;
            if (IsCountryBlockaded(countryId)) mods *= Balance.National.FREIGHT_TIME_BLOCKADE;
            return Math.Floor(baseT * mods + 1e-9);
        }

        public double FreightFuelOf(int countryId, double totalCargo)
        {
            double baseFuel = CeilEps(totalCargo / Balance.National.FREIGHT_FUEL_DIV);
            double mods = 1.0;
            if (HasNatRail()) mods *= Balance.National.FREIGHT_FUEL_RAIL;
            if (HasTech("joint_logistics")) mods *= Balance.National.FREIGHT_FUEL_JOINT_LOGISTICS;
            if (HasContAirlift(countryId)) mods *= Balance.National.LIFT_FUEL_MOD;
            if (IsCountryBlockaded(countryId)) mods *= Balance.National.FREIGHT_FUEL_BLOCKADE;
            return Math.Ceiling(baseFuel * mods - 1e-9);
        }

        public bool IssueFreight(int countryId, int fromZone, int toZone, double[] cargo)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            if (!IsFreightPoolZone(co, fromZone) || !IsFreightPoolZone(co, toZone))
                return Refuse(Balance.Refusals.FreightNeedsHubZone, -1);
            if (fromZone == toZone) return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
            double[] cg = new double[8];
            double total = 0.0;
            for (int k = 0; k < 8; k++)
            {
                double v = cargo != null ? cargo[k] : 0.0;
                if (!(v > 0.0)) v = 0.0;
                cg[k] = v; total += v;
            }
            if (total <= 1e-9) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            double fuel = FreightFuelOf(countryId, total);
            ZoneState from = _state.Zones[fromZone];
            for (int k = 0; k < 8; k++)
            {
                double need = cg[k] + (k == T.FUEL ? fuel : 0.0);
                if (need > 0 && from.Stock[k] + 1e-9 < need) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            }
            if (co.Freight.Count >= Balance.National.FREIGHT_QUEUE_CAP) return Refuse(Balance.Refusals.FreightOrderQueueFull, -1);
            // pay cargo + transport fuel from the sending pool at creation
            for (int k = 0; k < 8; k++) if (cg[k] > 0) from.Stock[k] = Math.Max(0.0, from.Stock[k] - cg[k]);
            from.Stock[T.FUEL] = Math.Max(0.0, from.Stock[T.FUEL] - fuel);

            FreightOrder f = new FreightOrder();
            f.Id = co.NextFreightId++;
            f.FromZone = fromZone; f.ToZone = toZone;
            f.Cargo = cg; f.TotalCargo = total;
            f.Verified = !(CountryUnderOrderSpoof(countryId) && !HasTech("signal_corps"));
            f.Status = "Queued"; f.TransitLeft = 0; f.TransitTotal = 0; f.VerifyLeft = 0;
            co.Freight.Add(f);
            AddLog("info", "Freight order #" + f.Id + ": " + CargoListText(cg) + " \u2192 " + _state.Zones[toZone].Name + ".", fromZone);
            DispatchFreight(co, Now);
            return true;
        }

        int FreightInTransitCount(CountryState co)
        {
            int n = 0;
            for (int i = 0; i < co.Freight.Count; i++) if (co.Freight[i].Status == "InTransit") n++;
            return n;
        }

        void DispatchFreight(CountryState co, double t)
        {
            int guard = 0;
            while (guard++ < 16)
            {
                if (FreightInTransitCount(co) >= Balance.National.FREIGHT_IN_TRANSIT_CAP) break;
                FreightOrder next = null;
                for (int i = 0; i < co.Freight.Count; i++)
                {
                    FreightOrder f = co.Freight[i];
                    if (f.Status != "Queued") continue;
                    if (next == null || f.Id < next.Id) next = f;
                }
                if (next == null) break;
                if (!next.Verified)
                {
                    Rng cyber = OpenCyber(co);
                    double roll = cyber.Next();   // tag: cyber.spoof_freight
                    CloseCyber(co, cyber);
                    if (roll < Balance.Cyber.SPOOF_CHANCE)
                    {
                        double lost = GoodsCargo7(next.Cargo);
                        _state.Meta.Stats.OrdersSpoofed++;
                        _state.Meta.Stats.CargoLost += lost;
                        _state.Globe.LostToday += lost;
                        AddLog("red", string.Format(Balance.Refusals.OrderSpoofedFmt, CargoListText(next.Cargo)), next.FromZone);
                        co.Freight.Remove(next);
                        continue;
                    }
                    next.Verified = true;
                }
                next.Status = "InTransit";
                next.TransitTotal = FreightTransitSecs(co.Id, next.TotalCargo);
                next.TransitLeft = next.TransitTotal;
                AddLog("info", "Freight dispatched to " + _state.Zones[next.ToZone].Name + ": " + CargoListText(next.Cargo) + " (" + Fmt1(next.TransitTotal) + " s).", next.FromZone);
            }
        }

        void TickFreight(CountryState co, double t)
        {
            if (co.Freight == null || co.Freight.Count == 0) return;
            // verification timers (5 s free per order)
            for (int i = 0; i < co.Freight.Count; i++)
            {
                FreightOrder f = co.Freight[i];
                if (!f.Verified && f.VerifyLeft > 0)
                {
                    f.VerifyLeft -= DT;
                    if (f.VerifyLeft <= 1e-9)
                    {
                        f.VerifyLeft = 0; f.Verified = true;
                        AddLog("info", "Freight order #" + f.Id + " verified.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                    }
                }
            }
            // transit in id order (list order = creation order)
            List<FreightOrder> remove = null;
            for (int i = 0; i < co.Freight.Count; i++)
            {
                FreightOrder f = co.Freight[i];
                if (f.Status != "InTransit") continue;
                f.TransitLeft -= DT;
                if (f.TransitLeft <= 1e-9)
                {
                    f.TransitLeft = 0;
                    ArriveFreightOrder(co, f);
                    if (remove == null) remove = new List<FreightOrder>();
                    remove.Add(f);
                }
            }
            if (remove != null) for (int i = 0; i < remove.Count; i++) co.Freight.Remove(remove[i]);
            // dispatch queued orders in id order while a transit slot is free
            if (CountryNationalPostAlive(co)) DispatchFreight(co, t);
        }

        void ArriveFreightOrder(CountryState co, FreightOrder f)
        {
            ZoneState dest = (f.ToZone >= 0 && f.ToZone < _state.Zones.Count) ? _state.Zones[f.ToZone] : null;
            double[] cargo = new double[8];
            for (int k = 0; k < 8; k++) cargo[k] = f.Cargo != null ? f.Cargo[k] : 0.0;
            // Phase 5 hook: economic_shock arrival loss (15 %, 7.5 % with nat_ledger)
            if (IsCountryUnderEconomicShock(co.Id))
            {
                double frac = CountryHasProject(co, "nat_ledger") ? Balance.Global.ECONOMIC_LOSS_NAT_LEDGER : Balance.Global.ECONOMIC_LOSS_FRAC;
                for (int k = 0; k < 8; k++)
                {
                    if (cargo[k] <= 0) continue;
                    double lost = Math.Floor(cargo[k] * frac + 1e-9);
                    if (lost > 0) cargo[k] = Math.Max(0.0, cargo[k] - lost);
                }
            }
            double goodsDelivered = GoodsCargo7(cargo);
            if (dest != null)
            {
                double goodsCap, persCap; CapOf(dest, out goodsCap, out persCap);
                for (int k = 0; k < 8; k++) if (cargo[k] > 0) DepositStock(dest, k, cargo[k], goodsCap, persCap);
                FlushOverflow(dest, goodsCap, persCap);
                dest.DeliveredToday += goodsDelivered;
            }
            _state.Globe.DeliveredToday += goodsDelivered;
            _state.Meta.Stats.Delivered += goodsDelivered;
            _state.Meta.Stats.FreightArrived++;
            f.Status = "Done";
            AddLog("info", "Freight arrived at " + (dest != null ? dest.Name : "?") + ": +" + CargoListText(cargo) + ".", dest != null ? dest.Id : -1);
        }

        FreightOrder FindFreightOrder(CountryState co, int orderId)
        {
            for (int i = 0; i < co.Freight.Count; i++) if (co.Freight[i].Id == orderId) return co.Freight[i];
            return null;
        }

        public bool VerifyFreight(int countryId, int orderId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            FreightOrder f = FindFreightOrder(co, orderId);
            if (f == null) return Refuse("Freight order not found.", -1);
            if (f.Verified) return Refuse("Already verified.", -1);
            if (f.VerifyLeft > 0) return Refuse("Verification in progress.", -1);
            if (f.Status != "Queued" && f.Status != "InTransit") return false;
            f.VerifyLeft = Balance.National.VERIFY_SECS;
            AddLog("info", "Verifying freight order #" + f.Id + " (" + Fmt1(Balance.National.VERIFY_SECS) + " s).", co.CapitalZone >= 0 ? co.CapitalZone : -1);
            return true;
        }

        bool AnyUnverifiedFreight(CountryState co)
        {
            for (int i = 0; i < co.Freight.Count; i++)
            {
                FreightOrder f = co.Freight[i];
                if (!f.Verified && (f.Status == "Queued" || f.Status == "InTransit")) return true;
            }
            return false;
        }

        bool VerifyAllCore(CountryState co)
        {
            if (!CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            int n = 0;
            for (int i = 0; i < co.Freight.Count; i++)
            {
                FreightOrder f = co.Freight[i];
                if (!f.Verified && (f.Status == "Queued" || f.Status == "InTransit")) { f.Verified = true; f.VerifyLeft = 0; n++; }
            }
            if (n == 0) return Refuse("No unverified orders.", -1);
            double[] cost = new double[8]; cost[T.PARTS] = Balance.National.VERIFY_ALL_PARTS;
            ZoneState cap = _state.Zones[co.CapitalZone];
            if (!CanAffordStock(cap.Stock, cost)) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            PayFrom(cap, cost);
            _state.Meta.Stats.CyberCountersUsed++;
            AddLog("info", "Verify All: " + n + " order(s) verified.", cap.Id);
            return true;
        }

        public bool VerifyAllFreight(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            return VerifyAllCore(co);
        }

        // ================================================================== Audit Stock (GDD 7.4)
        public bool AuditStock(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            if (Now + 1e-9 < co.NextAuditAt)
            {
                int secs = (int)Math.Ceiling(Math.Max(0.0, co.NextAuditAt - Now) - 1e-9);
                return Refuse("Audit recharging (" + secs + " s).", -1);
            }
            co.NextAuditAt = Now + Balance.Cyber.AUDIT_CD;
            co.AuditCdLeft = Balance.Cyber.AUDIT_CD;
            _state.Meta.Stats.CyberCountersUsed++;
            CyberAttack a = ActiveAttackOfCountry(countryId);
            if (a != null && a.Kind == "stock_spoof")
            {
                a.Revealed = true;
                int kidx = ResourceIndexOf(a.SiphonKey);
                double siphoned = Num.Clamp(a.SiphonTotal - a.SiphonRemaining, 0.0, a.SiphonTotal);
                double recovered = siphoned * Balance.Cyber.AUDIT_RECOVER_FRAC;
                ZoneState pool = (a.PoolZone >= 0 && a.PoolZone < _state.Zones.Count) ? _state.Zones[a.PoolZone] : null;
                if (pool != null && kidx >= 0 && recovered > 0)
                {
                    double goodsCap, persCap; CapOf(pool, out goodsCap, out persCap);
                    DepositStock(pool, kidx, recovered, goodsCap, persCap);
                    FlushOverflow(pool, goodsCap, persCap);
                }
                a.SiphonRemaining = 0; a.SiphonRate = 0;
                int capReg = co.CapitalZone >= 0 ? Ids.RegionOfZone(co.CapitalZone) : co.Id * 3;
                RegionState cr = _state.Regions[capReg];
                if (cr != null) cr.Intel = Math.Min(Balance.INTEL_CAP, cr.Intel + Balance.Cyber.AUDIT_INTEL);
                co.CyberThreat = Num.Clamp(co.CyberThreat + Balance.Cyber.AUDIT_THREAT, 0.0, 100.0);
                _state.Meta.Stats.SkimsAudited++;
                _state.Meta.Stats.CyberCountered++;
                AddLog("signal", "Audit exposed a ledger skim: recovered " + Fmt1(recovered) + " " + a.SiphonKey + ".", pool != null ? pool.Id : -1);
                EndAttack(co, a, "audited");
            }
            else
            {
                AddLog("info", "Audit clean.", -1);
            }
            return true;
        }

        public bool PauseAutoLogistics(int countryId, bool paused)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            co.AutoLogisticsPaused = paused;
            AddLog("info", paused ? ("Auto-logistics paused (" + co.Name + ").") : ("Auto-logistics resumed (" + co.Name + ")."), co.CapitalZone);
            return true;
        }

        // ================================================================== Cyber Teams (GDD 7.5)
        public int RecruitCyberTeam(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return 0;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) { Refuse(Balance.Refusals.NoNationalCommandPost, -1); return 0; }
            if (!HasTech("cyber_command")) { Refuse(Balance.Refusals.RequiresTech(TechName("cyber_command")), -1); return 0; }
            if (co.TeamLeft > 0) { AddLog("warn", Balance.Refusals.TrainingInProgress, -1); return 0; }
            int pending = co.CyberTeams + (co.TeamLeft > 0 ? 1 : 0);
            if (pending >= Balance.Cyber.TEAM_MAX) { Refuse("Cyber team limit reached (" + Balance.Cyber.TEAM_MAX + ").", -1); return 0; }
            double[] cost = Balance.Cyber.TEAM_COST;
            ZoneState cap = _state.Zones[co.CapitalZone];
            if (!CanAffordStock(cap.Stock, cost)) { Refuse(Balance.Refusals.NotEnoughResources, -1); return 0; }
            PayFrom(cap, cost);
            co.TeamLeft = Balance.Cyber.TEAM_SECS;
            AddLog("info", "Cyber Team training started (" + co.Name + ").", cap.Id);
            return 1;
        }

        // ================================================================== RRG & Strategic Recon Flight (GDD 7.5)
        public bool UseRrg(int countryId, string mode, int target)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            if (!HasTech("rapid_response_wing")) return Refuse(Balance.Refusals.RequiresTech(TechName("rapid_response_wing")), -1);
            if (mode != "strike" && mode != "reinforce" && mode != "air_cover") return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
            if (co.RrgCooldownLeft > 1e-9 || (co.RrgReadyAt > 0 && Now + 1e-9 < co.RrgReadyAt))
            {
                int secs = (int)Math.Ceiling(Math.Max(0.0, co.RrgReadyAt - Now) - 1e-9);
                return Refuse(Balance.Refusals.RrgRecharging(secs.ToString(System.Globalization.CultureInfo.InvariantCulture)), -1);
            }
            if (co.RrgCharges <= 0) return Refuse(Balance.Refusals.NotEnoughRRGCharges, -1);
            // target validation
            ZoneState tz = null; RegionState treg = null;
            if (mode == "strike")
            {
                if (target < 0 || target >= Ids.ZoneCount) return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
                tz = _state.Zones[target];
                if (!tz.Established || tz.Mode != "Direct" || !(tz.State == "Active" || tz.State == "Secured" || tz.State == "Contested"))
                    return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
            }
            else if (mode == "reinforce")
            {
                if (target < 0 || target >= Ids.ZoneCount) return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
                tz = _state.Zones[target];
                if (!tz.Established || tz.Mode != "Delegated" || !(tz.State == "Active" || tz.State == "Secured" || tz.State == "Contested"))
                    return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
            }
            else
            {
                if (target < 0 || target >= Ids.RegionCount) return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
                treg = _state.Regions[target];
                if (!treg.Opened) return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
                if (RegionUnderBlackout(treg.Id)) return Refuse(Balance.Refusals.ReconUnavailable, -1);
            }
            ZoneState cap = _state.Zones[co.CapitalZone];
            if (!CanAffordStock(cap.Stock, Balance.Cyber.RRG_COST)) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            PayFrom(cap, Balance.Cyber.RRG_COST);
            co.RrgCharges--;
            double cd = RrgCooldownSecs();
            co.RrgReadyAt = Now + cd; co.RrgCooldownLeft = cd;

            if (mode == "strike")
            {
                List<RaiderState> list = new List<RaiderState>();
                for (int i = 0; i < tz.Raiders.Count; i++)
                {
                    RaiderState r = tz.Raiders[i];
                    if (r == null || r.Hp <= 0) continue;
                    list.Add(r);
                }
                list.Sort(delegate(RaiderState a, RaiderState b)
                {
                    int c = b.Hp.CompareTo(a.Hp);
                    return c != 0 ? c : a.Id.CompareTo(b.Id);
                });
                int n = Math.Min((int)Balance.Cyber.RRG_STRIKE_TARGETS, list.Count);
                for (int i = 0; i < n; i++)
                {
                    RaiderState r = list[i];
                    r.Hp -= Balance.Cyber.RRG_STRIKE_DMG;
                    if (r.Hp <= 0) KillRaider(tz, null, r, Now);
                }
                tz.RrgBuffUntil = Now + Balance.Cyber.RRG_BUFF_SECS;
                AddLog("signal", "Rapid Response Group strike: " + n + " raider(s) hit in " + tz.Name + ".", tz.Id);
            }
            else if (mode == "reinforce")
            {
                tz.RrgGpNextDaily += Balance.Cyber.RRG_DELEGATED_GP;
                AddLog("signal", "Rapid Response Group reinforce: +" + Fmt1(Balance.Cyber.RRG_DELEGATED_GP) + " GP to " + tz.Name + " (next check).", tz.Id);
            }
            else
            {
                treg.AirCoverUntil = Now + Balance.Cyber.RRG_AIR_COVER_SECS;
                AddLog("signal", "Rapid Response Group air cover over " + treg.Name + " (" + Fmt1(Balance.Cyber.RRG_AIR_COVER_SECS) + " s).", Ids.ZoneIdOfRegionSlot(treg.Id, 0));
            }
            return true;
        }

        public bool UseReconFlight(int countryId, int regionId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            if (!HasTech("rapid_response_wing")) return Refuse(Balance.Refusals.RequiresTech(TechName("rapid_response_wing")), -1);
            if (regionId < 0 || regionId >= Ids.RegionCount) return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
            RegionState reg = _state.Regions[regionId];
            if (Ids.CountryOfZone(Ids.ZoneIdOfRegionSlot(regionId, 0)) != countryId || !reg.Opened)
                return Refuse(Balance.Refusals.TargetZoneNotReachable, -1);
            if (RegionUnderDroneJam(regionId) || GlobeUnderOrbital()) return Refuse(Balance.Refusals.ReconUnavailable, -1);
            ZoneState cap = _state.Zones[co.CapitalZone];
            double[] cost = new double[8]; cost[T.FUEL] = Balance.Cyber.RECON_FLIGHT_COST_FUEL;
            if (!CanAffordStock(cap.Stock, cost)) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            PayFrom(cap, cost);
            reg.Intel = Math.Min(Balance.INTEL_CAP, reg.Intel + Balance.Cyber.RECON_FLIGHT_INTEL);
            reg.ReconFlightUntil = Now + Balance.Cyber.RECON_FLIGHT_SECS;
            AddLog("info", "Strategic Recon Flight over " + reg.Name + ": intel +" + Fmt1(Balance.Cyber.RECON_FLIGHT_INTEL) + " (" + Fmt1(Balance.Cyber.RECON_FLIGHT_SECS) + " s exact A).", Ids.ZoneIdOfRegionSlot(reg.Id, 0));
            return true;
        }

        // ================================================================== Cyber director (GDD 7.4)
        string CyberNameOf(string kind)
        {
            CyberDef d = Balance.Cyber.Get(kind);
            return d != null ? d.Name : kind;
        }

        internal string CyberTargetText(CountryState co, CyberAttack a)
        {
            if (a == null) return "";
            if (a.Scope == "region" && a.Region >= 0 && a.Region < _state.Regions.Count) return _state.Regions[a.Region].Name;
            if (a.Scope == "pool" && a.PoolZone >= 0 && a.PoolZone < _state.Zones.Count) return _state.Zones[a.PoolZone].Name;
            return co != null ? co.Name : "";
        }

        double CyberDurationOf(CountryState co, string kind)
        {
            CyberDef cd = Balance.Cyber.Get(kind);
            double dur = cd != null ? cd.BaseDur : 0.0;
            dur *= Math.Pow(Balance.Cyber.TEAM_DUR_MULT, Math.Min(Balance.Cyber.TEAM_MAX, co.CyberTeams));
            if (kind == "blackout" && HasTech("signal_corps")) dur *= Balance.Cyber.BLACKOUT_DUR_SIGNAL_CORPS;
            else if (kind == "grid_shutdown" && HasTech("grid_isolation")) dur *= Balance.Cyber.GRID_ISOLATION_DUR_MULT;
            else if (kind == "drone_jam" && HasTech("frequency_hopping")) dur *= Balance.Cyber.FREQ_HOPPING_DUR_MULT;
            return dur;
        }

        string PickCyberKind(int T, Rng cyber)
        {
            string[] keys; double[] ws;
            if (T <= 1) { keys = Balance.Cyber.WEIGHT_KEYS_T01; ws = Balance.Cyber.WEIGHTS_T01; }
            else if (T == 2) { keys = Balance.Cyber.WEIGHT_KEYS_T2; ws = Balance.Cyber.WEIGHTS_T2; }
            else { keys = Balance.Cyber.WEIGHT_KEYS_T3; ws = Balance.Cyber.WEIGHTS_T3; }
            double total = 0.0;
            for (int i = 0; i < ws.Length; i++) total += ws[i];
            double roll = cyber.Next();     // tag: cyber.kind
            double target = roll * total;
            double acc = 0.0;
            for (int i = 0; i < keys.Length; i++)
            {
                acc += ws[i];
                if (target < acc - 1e-12) return keys[i];
            }
            return keys[keys.Length - 1];
        }

        bool ChooseCyberTarget(CountryState co, CyberAttack a, Rng cyber)
        {
            CyberDef cd = Balance.Cyber.Get(a.Kind);
            string scope = cd != null ? cd.Scope : "country";
            if (scope == "region")
            {
                int[] cand = new int[3]; int n = 0;
                for (int r = 0; r < 3; r++)
                {
                    int rid = co.Id * 3 + r;
                    if (SecuredZones(rid) >= 1) cand[n++] = rid;
                }
                int pick;
                if (n > 0)
                {
                    int idx = (int)Math.Floor(cyber.Next() * n);   // tag: cyber.target
                    if (idx < 0) idx = 0; if (idx >= n) idx = n - 1;
                    pick = cand[idx];
                }
                else pick = co.Id * 3;   // fallback: home region (Region 0 of the country)
                a.Scope = "region"; a.Region = pick; a.PoolZone = -1;
                return true;
            }
            if (scope == "pool")
            {
                int best = -1; double bestTotal = -1.0;
                for (int r = 0; r < 3; r++)
                {
                    RegionState reg = _state.Regions[co.Id * 3 + r];
                    if (reg.HubZone >= 0 && IsAlive(_state.Zones[reg.HubZone], "hub"))
                    {
                        double tot = GoodsTotal(_state.Zones[reg.HubZone].Stock);
                        if (tot > bestTotal + 1e-12) { bestTotal = tot; best = reg.HubZone; }
                    }
                }
                if (co.CapitalZone >= 0 && IsAlive(_state.Zones[co.CapitalZone], "natcap"))
                {
                    double tot = GoodsTotal(_state.Zones[co.CapitalZone].Stock);
                    if (tot > bestTotal + 1e-12) { bestTotal = tot; best = co.CapitalZone; }
                }
                if (best < 0) return false;
                a.Scope = "pool"; a.PoolZone = best; a.Region = -1;
                return true;
            }
            a.Scope = "country"; a.Region = -1; a.PoolZone = -1;
            return true;
        }

        double CyberGateReset(CountryState co, int T)
        {
            return Num.Clamp(Balance.Cyber.GATE_RESET_BASE - Balance.Cyber.GATE_RESET_THREAT * co.CyberThreat - Balance.Cyber.GATE_RESET_T * T,
                Balance.Cyber.GATE_RESET_MIN, Balance.Cyber.GATE_RESET_MAX);
        }

        /// <summary>Gate roll at cyber_timer 0: AP = 25 + 0.5*threat + 5*T; p_success = clamp(0.20 + (AP-CD)/130, 0.05, 0.90).</summary>
        void CyberGate(CountryState co, double t)
        {
            if (_state.Globe.RogueCapacity <= 0.0) return;     // C13: no new gate attempts while capitulated
            int T = RogueTier();
            double AP = 25.0 + 0.5 * co.CyberThreat + 5.0 * T;
            double CD = CyberDefence(co.Id);
            double p = Num.Clamp(Balance.Cyber.P_SUCCESS_BASE + (AP - CD) / Balance.Cyber.P_SUCCESS_DIV, Balance.Cyber.P_SUCCESS_MIN, Balance.Cyber.P_SUCCESS_MAX);
            Rng cyber = OpenCyber(co);
            double r = cyber.Next();     // tag: cyber.gate
            if (r >= p)
            {
                // blocked
                CloseCyber(co, cyber);
                _state.Meta.Stats.CyberBlocked++;
                co.BlockedToday = true;
                co.CyberThreat = Num.Clamp(co.CyberThreat + Balance.Cyber.BLOCK_THREAT, 0.0, 100.0);
                ReduceRogueCapacityDefence(Balance.Cyber.BLOCK_CAPACITY);
                int capReg = co.CapitalZone >= 0 ? Ids.RegionOfZone(co.CapitalZone) : co.Id * 3;
                RegionState cr = _state.Regions[capReg];
                if (cr != null) cr.Intel = Math.Min(Balance.INTEL_CAP, cr.Intel + Balance.Cyber.BLOCK_INTEL);
                AddLog("signal", "Cyber intrusion blocked (" + co.Name + ").", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                co.CyberTimer = CyberGateReset(co, T);
                return;
            }
            // success: pick kind & target
            CyberAttack a = new CyberAttack();
            a.Id = co.NextAttackId++;
            a.Kind = PickCyberKind(T, cyber);
            a.Ended = false; a.Revealed = false; a.OnsetRolled = false;
            a.SiphonKey = ""; a.SiphonTotal = 0; a.SiphonRemaining = 0; a.SiphonRate = 0;
            a.CounterKey = ""; a.CounterLeft = 0; a.CounterHacked = false;
            a.Duration = CyberDurationOf(co, a.Kind);
            a.Left = a.Duration;
            bool ok = ChooseCyberTarget(co, a, cyber);
            if (!ok)
            {
                CloseCyber(co, cyber);
                co.CyberTimer = CyberGateReset(co, T);
                return;
            }
            _state.Meta.Stats.CyberSucceeded++;
            if (!_state.Meta.FirstCyberLogged)
            {
                _state.Meta.FirstCyberLogged = true;
                _state.Meta.NarrativeFlags[NF_FIRST_CYBER] = true;
                AddLog("red", "Directorate cyber operators are inside our networks.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
            }
            co.CyberTimer = CyberGateReset(co, T);
            if (HasTech("signal_corps"))
            {
                // 30 s telegraph: pending phase (panel: INTRUSION IMMINENT — kind -> target in N s)
                a.Left = Balance.Cyber.PENDING_SECS;
                co.Pending = a;
                CloseCyber(co, cyber);
            }
            else
            {
                co.Attack = a;
                OnsetAttack(co, a, t, cyber);
                CloseCyber(co, cyber);
            }
        }

        void OnsetAttack(CountryState co, CyberAttack a, double t, Rng cyber)
        {
            CyberDef cd = Balance.Cyber.Get(a.Kind);
            a.OnsetRolled = true;
            if (cd != null && cd.Hidden)
            {
                bool autoReveal = (a.Kind == "grid_shutdown" && HasTech("grid_isolation"));
                if (autoReveal) a.Revealed = true;
                else
                {
                    double p = Num.Clamp(Balance.Cyber.DETECT_BASE + CyberDefence(co.Id) / Balance.Cyber.DETECT_CD_DIV
                        + (HasTech("signal_corps") ? Balance.Cyber.DETECT_SIGNAL : 0.0)
                        + Balance.Cyber.DETECT_PER_TEAM * co.CyberTeams,
                        Balance.Cyber.DETECT_MIN, Balance.Cyber.DETECT_MAX);
                    double roll = cyber.Next();      // tag: cyber.detect
                    if (roll < p) a.Revealed = true;
                }
            }
            else a.Revealed = true;
            if (a.Kind == "stock_spoof")
            {
                ZoneState pool = (a.PoolZone >= 0 && a.PoolZone < _state.Zones.Count) ? _state.Zones[a.PoolZone] : null;
                if (pool != null)
                {
                    int K = 0; double best = pool.Stock[0];
                    for (int k = 1; k < 8; k++) if (pool.Stock[k] > best) { best = pool.Stock[k]; K = k; }
                    double total = Math.Min(Balance.Cyber.SKIM_MAX, Math.Floor(Balance.Cyber.SKIM_FRAC * pool.Stock[K] + 1e-9));
                    if (CountryHasProject(co, "nat_ledger")) total *= Balance.Cyber.SKIM_NAT_LEDGER_MULT;
                    a.SiphonKey = Balance.RESOURCE_KEYS[K];
                    a.SiphonTotal = total; a.SiphonRemaining = total;
                    a.SiphonRate = a.Duration > 1e-9 ? total / a.Duration : 0.0;
                }
            }
            if (a.Revealed)
            {
                int logZone = a.Scope == "region" ? Ids.ZoneIdOfRegionSlot(a.Region, 0) : (a.Scope == "pool" ? a.PoolZone : (co.CapitalZone >= 0 ? co.CapitalZone : -1));
                AddLog("red", "Cyber attack: " + (cd != null ? cd.Name : a.Kind) + " \u2014 " + CyberTargetText(co, a) + ".", logZone);
            }
        }

        void EndAttack(CountryState co, CyberAttack a, string reason)
        {
            if (a == null || a.Ended) return;
            a.Ended = true; a.EndReason = reason; a.Left = 0; a.CounterKey = ""; a.CounterLeft = 0;
            if (co.Attack == a) co.Attack = null;
            if (a.Kind == "order_spoof") co.AutoLogisticsPaused = false;
        }

        void TickActiveAttack(CountryState co, CyberAttack a, double t)
        {
            // counter channel completion
            if (a.CounterKey != null && a.CounterKey.Length > 0 && a.CounterLeft > 0)
            {
                a.CounterLeft -= DT;
                if (a.CounterLeft <= 1e-9)
                {
                    a.CounterLeft = 0;
                    string key = a.CounterKey;
                    a.CounterKey = "";
                    ApplyCounterCompletion(co, a, key);
                    if (a.Ended) return;
                }
            }
            // per-kind effects
            if (a.Kind == "stock_spoof")
            {
                int kidx = ResourceIndexOf(a.SiphonKey);
                ZoneState pool = (a.PoolZone >= 0 && a.PoolZone < _state.Zones.Count) ? _state.Zones[a.PoolZone] : null;
                if (pool != null && kidx >= 0 && a.SiphonRemaining > 1e-9 && a.SiphonRate > 0)
                {
                    double drain = Math.Min(a.SiphonRate * DT, Math.Min(a.SiphonRemaining, pool.Stock[kidx]));
                    if (drain > 0)
                    {
                        pool.Stock[kidx] = Math.Max(0.0, pool.Stock[kidx] - drain);
                        a.SiphonRemaining -= drain;
                        if (a.SiphonRemaining < 1e-9) a.SiphonRemaining = 0;
                    }
                }
                // nat_ledger: auto-detected once 50 % siphoned
                if (!a.Revealed && a.SiphonTotal > 1e-9 && CountryHasProject(co, "nat_ledger")
                    && (a.SiphonTotal - a.SiphonRemaining) + 1e-9 >= Balance.Cyber.SKIM_AUTO_REVEAL_FRAC * a.SiphonTotal)
                {
                    a.Revealed = true;
                    AddLog("red", "Ledger anomaly confirmed: skim detected at " + (pool != null ? pool.Name : "stockpile") + ".", pool != null ? pool.Id : -1);
                }
            }
            else if (a.Kind == "misinfo")
            {
                double mult = HasTech("civic_comms") ? Balance.Cyber.CIVIC_COMMS_MISINFO_MULT : 1.0;
                double dur = a.Duration > 1e-9 ? a.Duration : 1.0;
                double dStab = Balance.Cyber.MISINFO_STAB_TOTAL * mult / dur * DT;
                double dCtrl = Balance.Cyber.MISINFO_CONTROL_TOTAL * mult / dur * DT;
                int baseZi = co.Id * 15;
                for (int zi = 0; zi < 15; zi++)
                {
                    ZoneState z = _state.Zones[baseZi + zi];
                    if (z.State == "Locked") continue;
                    AddStability(z, dStab);
                    AddControl(z, dCtrl);
                }
            }
            else if (a.Kind == "grid_shutdown")
            {
                if (a.Region >= 0 && a.Region < Ids.RegionCount)
                {
                    int baseZi = co.Id * 15;
                    for (int zi = 0; zi < 15; zi++)
                    {
                        ZoneState z = _state.Zones[baseZi + zi];
                        if (Ids.RegionOfZone(z.Id) != a.Region) continue;
                        if (!GridShutdownStabilityApplies(z)) continue;
                        if (z.State == "Locked") continue;
                        AddStability(z, Balance.Cyber.GRID_STAB_EXTRA * DT / Balance.DAY_SEC);
                    }
                }
            }
            // duration
            a.Left -= DT;
            if (a.Left <= 1e-9)
            {
                a.Left = 0;
                EndAttack(co, a, "expired");
            }
        }

        void ApplyCounterCompletion(CountryState co, CyberAttack a, string key)
        {
            if (key == "counter_hack")
            {
                double p = Balance.Cyber.COUNTERHACK_BASE + CyberDefence(co.Id) / Balance.Cyber.COUNTERHACK_CD_DIV;
                Rng cyber = OpenCyber(co);
                double roll = cyber.Next();    // tag: cyber.counterhack
                CloseCyber(co, cyber);
                if (roll < p)
                {
                    ReduceRogueCapacityDefence(Balance.Cyber.COUNTERHACK_CAPACITY);
                    co.BlockedToday = true;
                    _state.Meta.Stats.CyberCountered++;
                    AddLog("signal", "Counter-hack succeeded: Directorate node burned. Capacity \u22123.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                    EndAttack(co, a, "counter_hack");
                }
                else
                {
                    AddLog("warn", "Counter-hack failed.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                }
                return;
            }
            if (key == "reroute_relay")
            {
                _state.Meta.Stats.CyberCountered++;
                AddLog("info", "Comms rerouted via relay \u2014 blackout ended.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                EndAttack(co, a, "rerouted");
                return;
            }
            if (key == "isolate_grid")
            {
                _state.Meta.Stats.CyberCountered++;
                AddLog("info", "Grid isolated \u2014 grid shutdown ended.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                EndAttack(co, a, "grid_isolated");
                return;
            }
            if (key == "reboot_uplink")
            {
                _state.Meta.Stats.CyberCountered++;
                AddLog("info", "Uplink rebooted \u2014 signal jamming ended.", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                EndAttack(co, a, "rebooted");
                return;
            }
            if (key == "emergency_broadcast")
            {
                for (int zi = 0; zi < 15; zi++)
                {
                    ZoneState z = _state.Zones[co.Id * 15 + zi];
                    if (z.State == "Locked") continue;
                    AddStability(z, Balance.Cyber.BROADCAST_STAB);
                }
                _state.Meta.Stats.CyberCountered++;
                AddLog("info", "Emergency Broadcast \u2014 misinformation ended, stability +" + Fmt1(Balance.Cyber.BROADCAST_STAB) + ".", co.CapitalZone >= 0 ? co.CapitalZone : -1);
                EndAttack(co, a, "broadcast");
                return;
            }
        }

        // ================================================================== Cyber counter commands
        public bool UseCounterHack(int countryId)
        {
            return UseCyberCounter(countryId, "trace_counter");
        }

        /// <summary>Counter button reason ("" = enabled). Keys: reroute_relay | audit_stock | stand_down | verify_all | isolate_grid | reboot_uplink | emergency_broadcast | trace_counter.</summary>
        public string CyberCounterDeniedReason(int countryId, string counterKey, out string label, out double[] cost)
        {
            label = ""; cost = new double[8];
            if (countryId < 0 || countryId >= Ids.CountryCount) return "No National Command Post.";
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Balance.Refusals.NoNationalCommandPost;
            if (counterKey == "stand_down")
            {
                label = "STAND DOWN AUTO-LOGISTICS";
                CyberAttack a0 = ActiveAttackOfCountry(countryId);
                if (a0 == null) return "No active cyber attack.";
                if (!a0.Revealed) return "Attack not revealed.";
                if (a0.Kind != "order_spoof") return "Not available for this attack.";
                if (co.AutoLogisticsPaused) return "Already stood down.";
                return "";
            }
            if (counterKey == "verify_all")
            {
                label = "VERIFY ALL"; cost[T.PARTS] = Balance.National.VERIFY_ALL_PARTS;
                CyberAttack a0 = ActiveAttackOfCountry(countryId);
                if (a0 == null) return "No active cyber attack.";
                if (!a0.Revealed) return "Attack not revealed.";
                if (a0.Kind != "order_spoof") return "Not available for this attack.";
                if (a0.CounterKey != null && a0.CounterKey.Length > 0) return "Counter already in progress.";
                if (!AnyUnverifiedFreight(co)) return "No unverified orders.";
                if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, cost)) return Balance.Refusals.NotEnoughResources;
                return "";
            }
            if (counterKey == "trace_counter" || counterKey == "counter_hack")
            {
                label = "TRACE & COUNTER"; cost[T.PARTS] = Balance.Cyber.COUNTERHACK_COST_PARTS;
                if (!HasTech("cyber_command")) return Balance.Refusals.RequiresTech(TechName("cyber_command"));
                CyberAttack a0 = ActiveAttackOfCountry(countryId);
                if (a0 == null) return "No active cyber attack.";
                if (!a0.Revealed) return "Attack not revealed.";
                if (a0.CounterHacked) return "Trace & Counter already used.";
                if (a0.CounterKey != null && a0.CounterKey.Length > 0) return "Counter already in progress.";
                if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, cost)) return Balance.Refusals.CannotAffordCounter;
                return "";
            }
            if (counterKey == "audit_stock")
            {
                label = "AUDIT STOCK";
                if (Now + 1e-9 < co.NextAuditAt) return "Audit recharging.";
                return "";
            }
            if (counterKey == "emergency_broadcast" && ActiveAttackOfCountry(countryId) == null && ActiveCoupForCountry(countryId) != null)
            {
                label = "EMERGENCY BROADCAST";
                cost[T.FUEL] = Balance.Cyber.BROADCAST_COST_FUEL; cost[T.PARTS] = Balance.Cyber.BROADCAST_COST_PARTS;
                return CoupBroadcastReason(countryId);
            }
            CyberAttack a = ActiveAttackOfCountry(countryId);
            if (a == null) return "No active cyber attack.";
            if (!a.Revealed) return "Attack not revealed.";
            CyberDef cd = Balance.Cyber.Get(a.Kind);
            if (cd == null || cd.CounterKey != counterKey) return "Not available for this attack.";
            label = cd.CounterLabel; cost = cd.CounterCost;
            if (a.CounterKey != null && a.CounterKey.Length > 0) return "Counter already in progress.";
            if (counterKey == "emergency_broadcast" && Now + 1e-9 < co.NextBroadcastAt) return "Emergency Broadcast recharging.";
            if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, cd.CounterCost)) return Balance.Refusals.CannotAffordCounter;
            return "";
        }

        public bool UseCyberCounter(int countryId, string counterKey)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            if (counterKey == "audit_stock") return AuditStock(countryId);
            // R12a coup_attempt active: shared EMERGENCY BROADCAST counter (GDD 8.3)
            if (counterKey == "emergency_broadcast" && ActiveAttackOfCountry(countryId) == null && ActiveCoupForCountry(countryId) != null)
                return StartCoupBroadcast(countryId);
            CountryState co = _state.Countries[countryId];
            string label; double[] cost;
            string reason = CyberCounterDeniedReason(countryId, counterKey, out label, out cost);
            if (reason.Length > 0) return Refuse(reason, -1);
            CyberAttack a = ActiveAttackOfCountry(countryId);
            ZoneState cap = _state.Zones[co.CapitalZone];
            if (counterKey == "stand_down")
            {
                co.AutoLogisticsPaused = true;
                _state.Meta.Stats.CyberCountersUsed++;
                AddLog("info", "Auto-logistics stood down (" + co.Name + ") \u2014 auto-supply paused until the attack ends.", cap.Id);
                return true;
            }
            if (counterKey == "verify_all")
            {
                return VerifyAllCore(co);
            }
            if (counterKey == "trace_counter" || counterKey == "counter_hack")
            {
                PayFrom(cap, cost);
                a.CounterKey = "counter_hack"; a.CounterLeft = Balance.Cyber.COUNTERHACK_SECS;
                a.CounterHacked = true;
                _state.Meta.Stats.CyberCountersUsed++;
                AddLog("info", "Trace & Counter started (" + Fmt1(Balance.Cyber.COUNTERHACK_SECS) + " s).", cap.Id);
                return true;
            }
            CyberDef cd = Balance.Cyber.Get(a.Kind);
            if (cd == null || cd.CounterKey != counterKey) return Refuse("Not available for this attack.", -1);
            if (cap.Stock == null || !CanAffordStock(cap.Stock, cd.CounterCost)) return Refuse(Balance.Refusals.CannotAffordCounter, -1);
            PayFrom(cap, cd.CounterCost);
            a.CounterKey = counterKey; a.CounterLeft = cd.CounterSecs;
            if (counterKey == "emergency_broadcast")
            {
                double bcd = HasTech("civic_comms") ? Balance.Cyber.BROADCAST_CD_CIVIC : Balance.Cyber.BROADCAST_CD;
                co.NextBroadcastAt = Now + bcd; co.BroadcastCdLeft = bcd;
            }
            _state.Meta.Stats.CyberCountersUsed++;
            AddLog("info", "Counter started: " + label + " (" + Fmt1(cd.CounterSecs) + " s).", cap.Id);
            return true;
        }

        // ================================================================== HUD helpers (Queries calls these)
        /// <summary>Displayed ledger value for a pool/key: real stock + remaining siphon while a skim is active on that pool/key.</summary>
        public double LedgerShown(int zoneId, int key)
        {
            if (zoneId < 0 || zoneId >= _state.Zones.Count || key < 0 || key >= 8) return 0.0;
            double v = _state.Zones[zoneId].Stock[key];
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CyberAttack a = ActiveAttackOfCountry(i);
                if (a == null || a.Kind != "stock_spoof" || a.PoolZone != zoneId) continue;
                if (ResourceIndexOf(a.SiphonKey) == key) v += Math.Max(0.0, a.SiphonRemaining);
            }
            return v;
        }
    }
}

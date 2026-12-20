using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    /// <summary>
    /// Phase 5 (R12a) Continental &amp; Global layer (GDD 8, 15.4, TECH_SPEC 4.3 step 6 / C10 / C12 / C13 / C14 / C18).
    /// Partial class sections:
    ///   - continent/globe combine + paying pools (largest national stockpile),
    ///   - continental projects (cont_airlift / cont_deterrent / cont_relief) & global projects (glob_surge / glob_stability_force),
    ///   - Global Reserve &amp; Lift (IssueLift / TickLifts / caps / pause),
    ///   - Global Rogue-Ops director (escalation drift stays in RecoverySim.TickGlobe): global timer, kind weights,
    ///     telegraphs, 7 attack kinds, D-day effects, active per-tick effects, counters,
    ///     WMD ultimatum trigger + ResolveUltimatum,
    ///   - Joint Task Force Offensive &amp; Operation Still Water (TF ops),
    ///   - capacity reductions (defence / offence / deterrence) with capitulation,
    ///   - HUD builders called by Queries.cs (global attack cards, lift cards, counter reasons).
    /// RNG: globe stream (Globe.RngState); multi-theatre cyber uses the target country's stream (co.RngState);
    /// proxy major assault uses the target zone's raid stream (z.RngRaid).
    /// </summary>
    public partial class RecoverySim
    {
        // ================================================================== RNG stream helpers
        Rng OpenGlobe() { return new Rng(_state.Globe.RngState); }
        void CloseGlobe(Rng r) { _state.Globe.RngState = r.StateU; }

        // ================================================================== Predicates
        /// <summary>Active orbital_disruption (global): overlay BLACKOUT, auto-supply/Lift/recon paused, telegraphs frozen.</summary>
        internal bool GlobeUnderOrbital()
        {
            GlobeState g = _state.Globe;
            if (g == null || g.Active == null) return false;
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a != null && a.Kind == "orbital_disruption" && a.Phase != "done") return true;
            }
            return false;
        }

        internal bool CeasefireActive(double t)
        {
            GlobeState g = _state.Globe;
            return g != null && g.Ceasefire && t + 1e-9 < g.CeasefireUntil;
        }

        internal GlobalAttack ActiveGlobalAttack(int countryId, string kind)
        {
            GlobeState g = _state.Globe;
            if (g == null || g.Active == null) return null;
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a != null && a.Kind == kind && a.Country == countryId && a.Phase != "done") return a;
            }
            return null;
        }

        internal GlobalAttack ActiveGlobalKind(string kind)
        {
            GlobeState g = _state.Globe;
            if (g == null || g.Active == null) return null;
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a != null && a.Kind == kind && a.Phase != "done") return a;
            }
            return null;
        }

        bool IsGlobalKindActive(string kind)
        {
            if (ActiveGlobalKind(kind) != null) return true;
            GlobalAttack p = _state.Globe.Pending;
            return p != null && p.Kind == kind;
        }

        /// <summary>cont_airlift: National Freight &amp; Global Lift involving member countries time x0.7, fuel x0.75.</summary>
        internal bool HasContAirlift(int countryId)
        {
            if (countryId < 0 || countryId >= _state.Countries.Count) return false;
            int c = _state.Countries[countryId].C;
            if (c < 0 || c >= _state.Continents.Count) return false;
            ContinentState ct = _state.Continents[c];
            return ct != null && ct.Combined && ct.ProjectsDone != null && ct.ProjectsDone.Contains("cont_airlift");
        }

        /// <summary>Entity that owns the largest national stockpile among combined countries with an alive natcap (ties lowest (c,k)).</summary>
        CountryState LargestNationalStockpileCountry()
        {
            CountryState best = null; double bestTotal = -1.0;
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];
                if (!co.Combined || !CountryNationalPostAlive(co)) continue;
                double tot = GoodsTotal(_state.Zones[co.CapitalZone].Stock);
                if (tot > bestTotal + 1e-12) { bestTotal = tot; best = co; }
            }
            return best;
        }

        CountryState LargestCountryInContinent(int continentId)
        {
            CountryState best = null; double bestTotal = -1.0;
            for (int k = 0; k < Ids.CountriesPerContinent; k++)
            {
                int cid = continentId * Ids.CountriesPerContinent + k;
                if (cid < 0 || cid >= _state.Countries.Count) continue;
                CountryState co = _state.Countries[cid];
                if (!co.Combined || !CountryNationalPostAlive(co)) continue;
                double tot = GoodsTotal(_state.Zones[co.CapitalZone].Stock);
                if (tot > bestTotal + 1e-12) { bestTotal = tot; best = co; }
            }
            return best;
        }

        bool AnyCountryHasProject(string key)
        {
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];
                if (co.Combined && co.ProjectsDone != null && co.ProjectsDone.Contains(key)) return true;
            }
            return false;
        }

        // ================================================================== Capacity reductions (C13: clamp 0..100, stats by source)
        void OnCapitulationCheck()
        {
            GlobeState g = _state.Globe;
            if (g.RogueCapacity < 0.0) g.RogueCapacity = 0.0;
            if (g.RogueCapacity <= 0.0)
            {
                g.RogueCapacity = 0.0;
                bool first = !g.Capitulated;
                g.Capitulated = true;
                if (first)
                {
                    if (g.Pending != null) g.Pending = null;
                    AddLog("signal", "The Directorate has capitulated. The recovery holds.", -1);
                }
            }
            else g.Capitulated = false;
        }

        void ReduceRogueCapacityOffence(double amt)
        {
            GlobeState g = _state.Globe;
            if (amt <= 0 || g.RogueCapacity <= 0) return;
            double before = g.RogueCapacity;
            g.RogueCapacity = Math.Max(0.0, before - amt);
            _state.Meta.Stats.CapacityReducedByOffence += before - g.RogueCapacity;
            OnCapitulationCheck();
        }

        void ReduceRogueCapacityDeterrence(double amt)
        {
            GlobeState g = _state.Globe;
            if (amt <= 0 || g.RogueCapacity <= 0) return;
            double before = g.RogueCapacity;
            g.RogueCapacity = Math.Max(0.0, before - amt);
            _state.Meta.Stats.CapacityReducedByDeterrence += before - g.RogueCapacity;
            OnCapitulationCheck();
        }

        // ================================================================== Combining (GDD 3.3, 8.1, 8.2)
        public bool CombineContinent(int continentId)
        {
            if (continentId < 0 || continentId >= Ids.Continents) return false;
            string reason = CombineDeniedReason(2, continentId);
            if (reason.Length > 0) return Refuse(reason, -1);
            ContinentState ct = _state.Continents[continentId];
            ct.Combined = true;
            if (_state.Meta.CommandLevel < 3) _state.Meta.CommandLevel = 3;
            AddLog("signal", "CONTINENTAL COALITION FORMED \u2014 " + ct.Name + ".", -1);
            _state.Meta.NarrativeFlags[NF_CONTINENT_COMBINE] = true;
            return true;
        }

        public bool CombineGlobe()
        {
            string reason = CombineDeniedReason(3, 0);
            if (reason.Length > 0) return Refuse(reason, -1);
            GlobeState g = _state.Globe;
            g.Combined = true;
            if (_state.Meta.CommandLevel < 4) _state.Meta.CommandLevel = 4;
            AddLog("signal", "GLOBAL COMMAND \u2014 the Recovery Tide has turned.", -1);
            _state.Meta.NarrativeFlags[NF_GLOBE_COMBINE] = true;
            return true;
        }

        // ================================================================== Continental & Global projects (GDD 8.2, C18)
        public bool StartContinentProject(int continentId, string key)
        {
            if (continentId < 0 || continentId >= Ids.Continents) return false;
            ProjectDef pd = T.Project(key);
            if (pd == null || pd.Scope != "continent") return false;
            string reason = ProjectDisabledReason(key, continentId);
            if (reason.Length > 0) return Refuse(reason, -1);
            CountryState payer = LargestCountryInContinent(continentId);
            if (payer == null) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            ZoneState cap = _state.Zones[payer.CapitalZone];
            PayFrom(cap, pd.Cost);
            ContinentState ct = _state.Continents[continentId];
            ct.ActiveProject = key; ct.ProjectLeft = pd.Secs;
            AddLog("info", "Continental project started: " + pd.Name + ".", cap.Id);
            return true;
        }

        public bool StartGlobalProject(string key)
        {
            ProjectDef pd = T.Project(key);
            if (pd == null || pd.Scope != "globe") return false;
            string reason = ProjectDisabledReason(key, 0);
            if (reason.Length > 0) return Refuse(reason, -1);
            GlobeState g = _state.Globe;
            for (int k = 0; k < 8; k++) if (pd.Cost[k] > 0) g.Reserve[k] = Math.Max(0.0, g.Reserve[k] - pd.Cost[k]);
            g.ActiveProject = key; g.ProjectLeft = pd.Secs;
            AddLog("info", "Global project started: " + pd.Name + ".", -1);
            return true;
        }

        void TickContinents(double t)
        {
            for (int i = 0; i < _state.Continents.Count; i++)
            {
                ContinentState ct = _state.Continents[i];
                if (ct.ActiveProject == null || ct.ActiveProject.Length == 0) continue;
                ct.ProjectLeft -= DT;
                if (ct.ProjectLeft <= 1e-9)
                {
                    string key = ct.ActiveProject;
                    ProjectDef pd = T.Project(key);
                    ct.ActiveProject = ""; ct.ProjectLeft = 0;
                    if (!ct.ProjectsDone.Contains(key)) ct.ProjectsDone.Add(key);
                    AddLog("info", (pd != null ? pd.Name : key) + " complete.", -1);
                }
            }
        }

        void TickGlobalProjects(double t)
        {
            GlobeState g = _state.Globe;
            if (g.ActiveProject == null || g.ActiveProject.Length == 0) return;
            g.ProjectLeft -= DT;
            if (g.ProjectLeft > 1e-9) return;
            string key = g.ActiveProject;
            ProjectDef pd = T.Project(key);
            g.ActiveProject = ""; g.ProjectLeft = 0;
            if (!g.ProjectsDone.Contains(key)) g.ProjectsDone.Add(key);
            if (key == "glob_surge")
            {
                for (int i = 0; i < _state.Zones.Count; i++)
                {
                    ZoneState z = _state.Zones[i];
                    z.Stability = Num.Clamp(z.Stability + Balance.SURGE_STAB, 0.0, 100.0);
                    z.Pop = z.Pop * Balance.POP_SURGE_MULT;
                }
            }
            AddLog("signal", (pd != null ? pd.Name : key) + " complete.", -1);
        }

        // ================================================================== Global Reserve & Lift (GDD 8.2, C14 iii)
        static double GoodsCargo7Public(double[] cargo) { return GoodsCargo7(cargo); }

        public double LiftTransitSecs(int countryId, double totalCargo)
        {
            double baseT = Balance.National.LIFT_BASE_SECS + Balance.National.LIFT_SECS_PER_20 * CeilEps(totalCargo / Balance.National.LIFT_CARGO_DIV);
            double mods = 1.0;
            if (HasNatRail()) mods *= Balance.National.LIFT_TIME_MOD;
            if (HasTech("joint_logistics")) mods *= Balance.National.LIFT_TIME_MOD;
            if (HasContAirlift(countryId)) mods *= Balance.National.LIFT_TIME_MOD;
            return Math.Floor(baseT * mods + 1e-9);
        }

        public double LiftFuelOf(int countryId, double totalCargo)
        {
            double baseFuel = CeilEps(totalCargo / Balance.National.LIFT_FUEL_DIV);
            double mods = 1.0;
            if (HasNatRail()) mods *= Balance.National.LIFT_FUEL_MOD;
            if (HasTech("joint_logistics")) mods *= Balance.National.LIFT_FUEL_MOD;
            if (HasContAirlift(countryId)) mods *= Balance.National.LIFT_FUEL_MOD;
            return Math.Ceiling(baseFuel * mods - 1e-9);
        }

        public bool IssueLift(int countryId, double[] cargo)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            if (_state.Meta.CommandLevel < 4) return Refuse("Requires Global Command.", -1);
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            if (IsCountryBlockaded(countryId) || GlobeUnderOrbital()) return Refuse(Balance.Refusals.LiftPaused, -1);
            GlobeState g = _state.Globe;
            if (g.Lift.Count >= Balance.National.LIFT_QUEUE_CAP) return Refuse(Balance.Refusals.LiftQueueFull, -1);
            double[] cg = new double[8];
            double total = 0.0;
            for (int k = 0; k < 8; k++)
            {
                double v = cargo != null ? cargo[k] : 0.0;
                if (!(v > 0.0)) v = 0.0;
                cg[k] = v; total += v;
            }
            if (total <= 1e-9) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            double fuel = LiftFuelOf(countryId, total);
            ZoneState cap = _state.Zones[co.CapitalZone];
            for (int k = 0; k < 8; k++)
            {
                double need = cg[k] + (k == T.FUEL ? fuel : 0.0);
                if (need > 0 && cap.Stock[k] + 1e-9 < need) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            }
            for (int k = 0; k < 8; k++) if (cg[k] > 0) cap.Stock[k] = Math.Max(0.0, cap.Stock[k] - cg[k]);
            cap.Stock[T.FUEL] = Math.Max(0.0, cap.Stock[T.FUEL] - fuel);
            double transit = LiftTransitSecs(countryId, total);
            LiftOrder lo = new LiftOrder();
            lo.Id = g.NextLiftId++;
            lo.Country = countryId;
            lo.Cargo = cg;
            lo.TotalCargo = total;
            lo.TransitLeft = transit; lo.TransitTotal = transit;
            lo.Status = "InTransit";
            g.Lift.Add(lo);
            AddLog("info", "Global Lift dispatched from " + co.Name + ": " + CargoListText(cg) + " (" + Fmt1(transit) + " s).", cap.Id);
            return true;
        }

        void TickLifts(double t)
        {
            GlobeState g = _state.Globe;
            if (g.Lift == null) g.Lift = new List<LiftOrder>();
            for (int i = 0; i < g.Lift.Count; i++)
            {
                LiftOrder lo = g.Lift[i];
                if (lo.Status != "InTransit") continue;
                bool paused = IsCountryBlockaded(lo.Country) || GlobeUnderOrbital();
                if (paused) continue;
                lo.TransitLeft -= DT;
                if (lo.TransitLeft > 1e-9) continue;
                lo.TransitLeft = 0; lo.Status = "Done";
                // arrival: add to Global Reserve with caps (overflow lost)
                double overflow = 0.0;
                for (int k = 0; k < 8; k++)
                {
                    double amt = lo.Cargo != null ? lo.Cargo[k] : 0.0;
                    if (amt <= 0) continue;
                    double capk = k == T.PERS ? Balance.PERS_CAP_RESERVE : Balance.GOODS_CAP_RESERVE;
                    double room = Math.Max(0.0, capk - g.Reserve[k]);
                    double add = Math.Min(amt, room);
                    g.Reserve[k] += add;
                    overflow += amt - add;
                }
                double goods = GoodsCargo7(lo.Cargo);
                g.DeliveredToday += goods;
                _state.Meta.Stats.Delivered += goods;
                _state.Meta.Stats.LiftArrived++;
                _state.Meta.Stats.Deliveries++;
                AddLog("info", "Global Lift arrived: +" + CargoListText(lo.Cargo) + ".", lo.Country >= 0 && _state.Countries[lo.Country].CapitalZone >= 0 ? _state.Countries[lo.Country].CapitalZone : -1);
                if (overflow > 1e-9)
                {
                    _state.Meta.Stats.CargoSpoiled += overflow;
                    AddLog("warn", "Storage overflow at Global Reserve: lost " + Fmt1(overflow) + " units.", -1);
                }
            }
            for (int i = g.Lift.Count - 1; i >= 0; i--) if (g.Lift[i].Status != "InTransit") g.Lift.RemoveAt(i);
        }

        // ================================================================== JTF Offensive & Operation Still Water (GDD 7.5)
        public bool LaunchJtfOffensive(int countryId = -1)
        {
            if (_state.Meta.CommandLevel < 3) return Refuse("Requires L >= 3.", -1);
            if (!HasTech("continental_charter")) return Refuse(Balance.Refusals.RequiresTech(TechName("continental_charter")), -1);
            CountryState co;
            if (countryId == -1) co = LargestNationalStockpileCountry();
            else
            {
                if (countryId < 0 || countryId >= Ids.CountryCount) return false;
                co = _state.Countries[countryId];
                if (!co.Combined || !CountryNationalPostAlive(co)) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            }
            if (co == null) return Refuse(Balance.Refusals.NoNationalCommandPost, -1);
            if (TfUsed() >= TfCap()) return Refuse(Balance.Refusals.NoFreeTaskForceSlot, -1);
            GlobeState g = _state.Globe;
            if (Now + 1e-9 < g.JtfReadyAt)
            {
                int secs = (int)Math.Ceiling(Math.Max(0.0, g.JtfReadyAt - Now) - 1e-9);
                return Refuse("Joint Task Force recharging (" + secs.ToString(System.Globalization.CultureInfo.InvariantCulture) + " s).", -1);
            }
            if (g.RogueCapacity <= 0.0) return Refuse("The Directorate has capitulated.", -1);
            ZoneState cap = _state.Zones[co.CapitalZone];
            if (!CanAffordStock(cap.Stock, Balance.National.JTF_COST)) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            PayFrom(cap, Balance.National.JTF_COST);
            TfOp op = new TfOp(); op.Kind = "jtf"; op.Country = co.Id; op.Left = Balance.National.JTF_SECS; op.Total = Balance.National.JTF_SECS;
            g.TfOps.Add(op);
            g.JtfReadyAt = Now + Balance.National.JTF_COOLDOWN;
            AddLog("signal", "Joint Task Force Offensive launched (" + co.Name + ", " + Fmt1(Balance.National.JTF_SECS) + " s).", cap.Id);
            return true;
        }

        public bool LaunchStillWater()
        {
            if (_state.Meta.CommandLevel < 4 || !HasTech("global_mandate")) return Refuse("Requires Global Command.", -1);
            GlobeState g = _state.Globe;
            if (g.RogueCapacity <= 0.0) return Refuse("The Directorate has capitulated.", -1);
            if (TfUsed() >= TfCap()) return Refuse(Balance.Refusals.NoFreeTaskForceSlot, -1);
            if (!CanAffordStock(g.Reserve, Balance.National.STILL_WATER_COST)) return Refuse(Balance.Refusals.NotEnoughResources, -1);
            PayFromReserve(Balance.National.STILL_WATER_COST);
            TfOp op = new TfOp(); op.Kind = "still_water"; op.Country = -1; op.Left = Balance.National.STILL_WATER_SECS; op.Total = Balance.National.STILL_WATER_SECS;
            g.TfOps.Add(op);
            AddLog("signal", "OPERATION STILL WATER launched (" + Fmt1(Balance.National.STILL_WATER_SECS) + " s).", -1);
            return true;
        }

        void PayFromReserve(double[] cost)
        {
            GlobeState g = _state.Globe;
            for (int k = 0; k < 8; k++) if (cost[k] > 0) g.Reserve[k] = Math.Max(0.0, g.Reserve[k] - cost[k]);
        }

        void TickTfOps(double t)
        {
            GlobeState g = _state.Globe;
            if (g.TfOps == null) g.TfOps = new List<TfOp>();
            for (int i = 0; i < g.TfOps.Count; i++)
            {
                TfOp op = g.TfOps[i];
                op.Left -= DT;
                if (op.Left > 1e-9) continue;
                op.Left = 0;
                if (op.Kind == "jtf")
                {
                    _state.Meta.Stats.JtfOffensives++;
                    ReduceRogueCapacityOffence(Balance.Global.CAP_REWARD_JTF);
                    AddLog("signal", "Joint Task Force offensive complete: Directorate Capacity \u2212" + Fmt1(Balance.Global.CAP_REWARD_JTF).Replace(".0", "") + ".", op.Country >= 0 && _state.Countries[op.Country].CapitalZone >= 0 ? _state.Countries[op.Country].CapitalZone : -1);
                }
                else if (op.Kind == "still_water")
                {
                    _state.Meta.Stats.StillWaters++;
                    ReduceRogueCapacityOffence(Balance.Global.CAP_REWARD_STILL_WATER);
                    AddLog("signal", "OPERATION STILL WATER strike complete: Directorate Capacity \u2212" + Fmt1(Balance.Global.CAP_REWARD_STILL_WATER).Replace(".0", "") + ".", -1);
                }
            }
            for (int i = g.TfOps.Count - 1; i >= 0; i--) if (g.TfOps[i].Left <= 1e-9) g.TfOps.RemoveAt(i);
        }

        // ================================================================== Global Rogue-Ops director (GDD 8.3, 8.4, C12, C13)
        static string TrimCapNum(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 1e-9) return ((int)Math.Round(v)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        string GlobalNameOf(string kind)
        {
            GlobalAttackDef d = Balance.Global.Get(kind);
            return d != null ? d.Name : kind;
        }

        string GlobalTargetText(GlobalAttack a)
        {
            if (a == null) return "";
            if (a.Kind == "orbital_disruption") return "Global";
            if (a.Kind == "multi_theatre")
            {
                string s = "";
                if (a.ExtraContinents != null)
                    for (int i = 0; i < a.ExtraContinents.Length; i++)
                    {
                        int c = a.ExtraContinents[i];
                        if (c < 0 || c >= _state.Continents.Count) continue;
                        if (s.Length > 0) s += ", ";
                        s += _state.Continents[c].Name;
                    }
                return s;
            }
            if (a.Kind == "proxy_offensive")
            {
                string s = a.Zone >= 0 && a.Zone < _state.Zones.Count ? _state.Zones[a.Zone].Name : "?";
                if (a.Target2Zone >= 0 && a.Target2Zone < _state.Zones.Count) s += ", " + _state.Zones[a.Target2Zone].Name;
                return s;
            }
            if (a.Zone >= 0 && a.Zone < _state.Zones.Count && (a.Kind == "coup_attempt")) return _state.Zones[a.Zone].Name;
            if (a.Country >= 0 && a.Country < _state.Countries.Count) return _state.Countries[a.Country].Name;
            return "Global";
        }

        double GlobalTelegraphFor(GlobalAttack a)
        {
            double tg = 0.0;
            if (a.Kind == "blockade")
            {
                bool contDet = a.Continent >= 0 && a.Continent < _state.Continents.Count && _state.Continents[a.Continent].Combined
                    && _state.Continents[a.Continent].ProjectsDone.Contains("cont_deterrent");
                if (contDet || HasTech("global_early_warning")) tg = Balance.Global.BLOCKADE_TELEGRAPH_BONUS;
            }
            else if (a.Kind == "proxy_offensive")
            {
                tg = Balance.Global.PROXY_TG_BASE;
                if (HasTech("security_pact")) tg += Balance.Global.PROXY_TG_SECURITY_PACT;
                if (HasTech("global_early_warning")) tg += Balance.Global.PROXY_TG_EARLY_WARNING;
            }
            else if (a.Kind == "coup_attempt")
            {
                if (HasTech("global_early_warning") || (a.Country >= 0 && CyberDefence(a.Country) >= Balance.Global.COUP_CD_THRESHOLD))
                    tg = Balance.Global.COUP_TG_EXTRA;
            }
            else if (a.Kind == "economic_shock" || a.Kind == "orbital_disruption") tg = 0.0;
            else if (a.Kind == "multi_theatre")
            {
                tg = Balance.Global.MULTI_TG_BASE;
                if (HasTech("global_early_warning")) tg += Balance.Global.MULTI_TG_EARLY_WARNING;
            }
            return Math.Min(Balance.Global.TELEGRAPH_CAP, tg);
        }

        List<int> CombinedCountryList()
        {
            List<int> l = new List<int>();
            for (int i = 0; i < _state.Countries.Count; i++) if (_state.Countries[i].Combined) l.Add(i);
            return l;
        }

        int PickCombinedCountryByRng(Rng rng)
        {
            List<int> l = CombinedCountryList();
            if (l.Count == 0) return -1;
            double roll = rng.Next();     // tag: globe.target_country
            int idx = (int)Math.Floor(roll * l.Count);
            if (idx < 0) idx = 0; if (idx >= l.Count) idx = l.Count - 1;
            return l[idx];
        }

        /// <summary>Lowest GP_est Secured/Contested zone in a combined region (continentFilter -1 = any); tie lowest (c,k,r,z) via ascending id scan.</summary>
        internal int LowestGpZoneInCombinedRegions(int continentFilter)
        {
            int best = -1; double bestGp = double.MaxValue;
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                if (continentFilter >= 0 && z.C != continentFilter) continue;
                RegionState reg = _state.Regions[Ids.RegionOfZone(z.Id)];
                if (reg == null || !reg.Combined) continue;
                if (!(z.State == "Secured" || z.State == "Contested")) continue;
                double gp = GpEstOf(z, false);
                if (gp < bestGp - 1e-12) { bestGp = gp; best = z.Id; }
            }
            return best;
        }

        int ProxySecondTargetZone(int firstZone, Rng rng)
        {
            int firstRegion = Ids.RegionOfZone(firstZone);
            List<int> cand = new List<int>();
            for (int i = 0; i < _state.Zones.Count; i++)
            {
                ZoneState z = _state.Zones[i];
                int rid = Ids.RegionOfZone(z.Id);
                if (rid == firstRegion) continue;
                RegionState reg = _state.Regions[rid];
                if (reg == null || !reg.Combined) continue;
                if (!(z.State == "Secured" || z.State == "Contested")) continue;
                cand.Add(z.Id);
            }
            if (cand.Count == 0) return -1;
            double roll = rng.Next();     // tag: globe.target_proxy2
            int idx = (int)Math.Floor(roll * cand.Count);
            if (idx < 0) idx = 0; if (idx >= cand.Count) idx = cand.Count - 1;
            return cand[idx];
        }

        int CoupTargetCountry()
        {
            int best = -1; double bestMean = double.MaxValue;
            for (int i = 0; i < _state.Countries.Count; i++)
            {
                CountryState co = _state.Countries[i];
                if (!co.Combined) continue;
                double sum = 0.0; int n = 0;
                for (int zi = 0; zi < 15; zi++)
                {
                    ZoneState z = _state.Zones[co.Id * 15 + zi];
                    if (z.State == "Locked") continue;
                    sum += z.Stability; n++;
                }
                if (n == 0) continue;
                double mean = sum / n;
                if (mean < bestMean - 1e-12) { bestMean = mean; best = co.Id; }
            }
            return best;
        }

        int CoupTargetZone(int countryId)
        {
            CountryState co = _state.Countries[countryId];
            int best = -1; double bestStab = double.MaxValue;
            for (int zi = 0; zi < 15; zi++)
            {
                ZoneState z = _state.Zones[co.Id * 15 + zi];
                if (z.State != "Secured") continue;
                if (z.Stability < bestStab - 1e-12) { bestStab = z.Stability; best = z.Id; }
            }
            if (best >= 0) return best;
            return co.CapitalZone;
        }

        int[] MultiTargetContinents()
        {
            int[] counts = new int[Ids.Continents];
            for (int c = 0; c < Ids.Continents; c++) counts[c] = CombinedCountries(c);
            List<int> order = new List<int>();
            for (int c = 0; c < Ids.Continents; c++) if (counts[c] > 0) order.Add(c);
            // sort: most combined countries first, ties lowest index
            for (int i = 1; i < order.Count; i++)
            {
                int cur = order[i]; int j = i - 1;
                while (j >= 0 && (counts[order[j]] < counts[cur] || (counts[order[j]] == counts[cur] && order[j] > cur)))
                {
                    order[j + 1] = order[j]; j--;
                }
                order[j + 1] = cur;
            }
            int n = Math.Min(2, order.Count);
            if (n == 0) return null;
            int[] res = new int[n];
            for (int i = 0; i < n; i++) res[i] = order[i];
            Array.Sort(res);
            return res;
        }

        string PickGlobalKind(int T, Rng rng)
        {
            string[] keys; double[] ws;
            if (T <= 1) { keys = Balance.Global.WEIGHT_KEYS_T1; ws = Balance.Global.GLOBAL_WEIGHTS_T1; }
            else if (T == 2) { keys = Balance.Global.WEIGHT_KEYS_T2; ws = Balance.Global.GLOBAL_WEIGHTS_T2; }
            else if (T == 3) { keys = Balance.Global.WEIGHT_KEYS_T3; ws = Balance.Global.GLOBAL_WEIGHTS_T3; }
            else { keys = Balance.Global.WEIGHT_KEYS_T4; ws = Balance.Global.GLOBAL_WEIGHTS_T4; }
            double total = 0.0;
            for (int i = 0; i < keys.Length; i++)
            {
                GlobalAttackDef d = Balance.Global.Get(keys[i]);
                if (d != null && d.MinTier <= T) total += ws[i];
            }
            if (total <= 1e-12) return "";
            string picked = "";
            for (int attempt = 0; attempt <= Balance.Global.GLOBAL_KIND_REROLLS; attempt++)
            {
                double roll = rng.Next();     // tag: globe.kind
                double target = roll * total;
                double acc = 0.0;
                picked = "";
                for (int i = 0; i < keys.Length; i++)
                {
                    GlobalAttackDef d = Balance.Global.Get(keys[i]);
                    if (d == null || d.MinTier > T) continue;
                    acc += ws[i];
                    if (target < acc - 1e-12) { picked = keys[i]; break; }
                }
                if (picked.Length == 0) picked = keys[keys.Length - 1];
                if (!IsGlobalKindActive(picked)) return picked;
            }
            for (int i = 0; i < keys.Length; i++)
            {
                GlobalAttackDef d = Balance.Global.Get(keys[i]);
                if (d == null || d.MinTier > T) continue;
                if (!IsGlobalKindActive(keys[i])) return keys[i];
            }
            return "";
        }

        GlobalAttack PrepareGlobalAttack(string kind, int T, double t, Rng rng)
        {
            GlobeState g = _state.Globe;
            GlobalAttack a = new GlobalAttack();
            a.Kind = kind; a.Phase = "pending"; a.WasSecured = false; a.Applied = false;
            a.Country = -1; a.Region = -1; a.Zone = -1; a.Continent = -1;
            a.Target2Region = -1; a.Target2Zone = -1; a.Target2Country = -1;
            a.ExtraZones = null; a.ExtraCountries = null; a.ExtraRegions = null; a.ExtraContinents = null;
            if (kind == "blockade")
            {
                int cid = PickCombinedCountryByRng(rng);
                if (cid < 0) return null;
                a.Country = cid; a.Continent = _state.Countries[cid].C;
            }
            else if (kind == "proxy_offensive")
            {
                int z1 = LowestGpZoneInCombinedRegions(-1);
                if (z1 < 0) return null;
                a.Zone = z1; a.Region = Ids.RegionOfZone(z1); a.Country = Ids.CountryOfZone(z1); a.Continent = _state.Zones[z1].C;
                int z2 = ProxySecondTargetZone(z1, rng);
                if (z2 >= 0) { a.Target2Zone = z2; a.Target2Region = Ids.RegionOfZone(z2); a.Target2Country = Ids.CountryOfZone(z2); }
            }
            else if (kind == "coup_attempt")
            {
                int cid = CoupTargetCountry();
                if (cid < 0) return null;
                int zid = CoupTargetZone(cid);
                if (zid < 0) return null;
                a.Country = cid; a.Zone = zid; a.Region = Ids.RegionOfZone(zid); a.Continent = _state.Countries[cid].C;
            }
            else if (kind == "economic_shock")
            {
                int cid = PickCombinedCountryByRng(rng);
                if (cid < 0) return null;
                a.Country = cid; a.Continent = _state.Countries[cid].C;
            }
            else if (kind == "orbital_disruption")
            {
                // global
            }
            else if (kind == "multi_theatre")
            {
                int[] cs = MultiTargetContinents();
                if (cs == null || cs.Length == 0) return null;
                a.ExtraContinents = cs; a.Continent = cs[0];
            }
            else return null;
            a.Id = g.NextAttackId++;
            a.TelegraphTotal = GlobalTelegraphFor(a);
            a.TelegraphLeft = a.TelegraphTotal;
            return a;
        }

        internal int ProxyAssaultBudget()
        {
            GlobeState g = _state.Globe;
            int T = RogueTier();
            double bm = Math.Floor(Balance.Global.BM_BASE + Balance.Global.BM_ESC * g.Escalation + Balance.Global.BM_T * T);
            if (bm > Balance.Global.BM_CAP) bm = Balance.Global.BM_CAP;
            if (HasTech("security_pact")) bm *= Balance.Global.BM_SECURITY_PACT;
            if (HasTech("unified_command")) bm *= Balance.Global.BM_UNIFIED;
            return (int)Math.Max(1.0, Math.Floor(bm + 1e-9));
        }

        /// <summary>Proxy Offensive Direct target: spawns a Major Assault wave immediately (does not reset raid.timer).</summary>
        void SpawnMajorAssaultWave(ZoneState z)
        {
            RaidState r = z.Raid;
            int b = ProxyAssaultBudget();
            bool assaultDummy; int dummyCap; double P;
            RaidBudgets(z, r.WaveCount + 1, out assaultDummy, out dummyCap, out P);
            int columnCap = Balance.Global.BM_COLUMN_CAP;
            int countColumn = 0, countTech = 0, countSapper = 0, countSquad = 0;
            int alivePlanned = RaiderAliveCount(z);
            int costColumn = (int)T.Raider("column").BudgetCost, costTech = (int)T.Raider("technical").BudgetCost;
            int costSapper = (int)T.Raider("sapper").BudgetCost, costSquad = (int)T.Raider("squad").BudgetCost;
            Rng rng = OpenRaid(z);
            int guard = 0;
            while (b >= 1 && alivePlanned < T.ALIVE_CAP && guard < 200)
            {
                guard++;
                int wColumn = (b >= T.B_COL_MIN && countColumn < columnCap) ? (int)T.WEIGHT_COLUMN : 0;
                int wTech = (b >= T.B_TECH_MIN && countTech < T.CAP_TECHNICALS) ? (int)(T.WEIGHT_TECHNICAL + (z.Threat >= T.TECHNICAL_THREAT_ADD ? T.WEIGHT_TECHNICAL_THREAT : 0)) : 0;
                int wSapper = (b >= 2 && countSapper < T.CAP_SAPPERS && P >= T.SAPPER_MIN_P) ? (int)T.WEIGHT_SAPPER : 0;
                int wSquad = (countSquad < T.CAP_SQUADS) ? (int)T.WEIGHT_SQUAD : 0;
                int total = wColumn + wTech + wSapper + wSquad;
                if (total == 0) break;
                double roll = rng.Next();     // tag: raid.proxy_compose.<iter>
                int pick = (int)Math.Floor(roll * total);
                if (pick < wColumn) { countColumn++; b -= costColumn; }
                else if (pick < wColumn + wTech) { countTech++; b -= costTech; }
                else if (pick < wColumn + wTech + wSapper) { countSapper++; b -= costSapper; }
                else { countSquad++; b -= costSquad; }
                alivePlanned++;
            }
            int gate = (int)Math.Floor(rng.Next() * 4.0);     // tag: raid.proxy_gate
            if (gate < 0) gate = 0;
            if (gate > 3) gate = 3;
            CloseRaid(z, rng);
            WorldData w = GetWorld(z.Id);
            double sx, sy;
            GateSpawnPoint(z, w, gate, out sx, out sy);
            r.WaveCount += 1;
            int wave = r.WaveCount;
            int spawned = 0;
            for (int i = 0; i < countColumn; i++) { SpawnRaider(z, "column", wave, sx, sy); spawned++; }
            for (int i = 0; i < countTech; i++) { SpawnRaider(z, "technical", wave, sx, sy); spawned++; }
            for (int i = 0; i < countSapper; i++) { SpawnRaider(z, "sapper", wave, sx, sy); spawned++; }
            for (int i = 0; i < countSquad; i++) { SpawnRaider(z, "squad", wave, sx, sy); spawned++; }
            r.WaveAlive = spawned;
            r.LastWaveEscapes = 0;
            r.PlannedGate = gate;
        }

        void ApplyProxyTarget(ZoneState z)
        {
            if (z == null) return;
            if (z.Mode == "Direct" && z.Established && (z.State == "Active" || z.State == "Secured" || z.State == "Contested"))
            {
                SpawnMajorAssaultWave(z);
                AddLog("red", "PROXY OFFENSIVE: major assault on " + z.Name + "!", z.Id);
            }
            else
            {
                double mult = HasTech("security_pact") ? Balance.Global.PROXY_RP_MULT_SECURITY_PACT : Balance.Global.PROXY_RP_MULT;
                if (z.RpMultNext < mult) z.RpMultNext = mult;
                AddLog("warn", "PROXY OFFENSIVE: sabotage cells active in " + z.Name + " (next ZAM \u00d7" + Fmt2(mult) + ").", z.Id);
            }
        }

        /// <summary>Multi-theatre step (b): immediate cyber attack (no gate roll, kind by tier weights, AP 35 + 5T).</summary>
        void ApplyImmediateCyber(CountryState co, int T)
        {
            if (co == null) return;
            if (co.Attack != null || co.Pending != null) return;
            Rng cyber = OpenCyber(co);
            CyberAttack a = new CyberAttack();
            a.Id = co.NextAttackId++;
            a.Kind = PickCyberKind(T, cyber);
            a.Ended = false; a.Revealed = false; a.OnsetRolled = false;
            a.SiphonKey = ""; a.SiphonTotal = 0; a.SiphonRemaining = 0; a.SiphonRate = 0;
            a.CounterKey = ""; a.CounterLeft = 0; a.CounterHacked = false;
            a.Duration = CyberDurationOf(co, a.Kind);
            a.Left = a.Duration;
            bool ok = ChooseCyberTarget(co, a, cyber);
            if (ok)
            {
                _state.Meta.Stats.CyberSucceeded++;
                co.Attack = a;
                OnsetAttack(co, a, Now, cyber);
            }
            CloseCyber(co, cyber);
        }

        void AddGlobalActive(GlobalAttack a)
        {
            a.Phase = "active";
            a.Applied = true;
            _state.Globe.Active.Add(a);
        }

        void ExecuteGlobalDday(GlobalAttack a, double t)
        {
            GlobeState g = _state.Globe;
            int T = RogueTier();
            int det = Deterrence();
            _state.Meta.Stats.GlobalAttacks++;
            if (a.Kind == "blockade")
            {
                a.Duration = det >= 1 ? Balance.Global.BLOCKADE_DURATION_DET1 : Balance.Global.BLOCKADE_DURATION;
                a.Left = a.Duration;
                AddGlobalActive(a);
                AddLog("red", "Trade Blockade: " + GlobalTargetText(a) + " cut off (" + Fmt1(a.Duration) + " s).", a.Country >= 0 && _state.Countries[a.Country].CapitalZone >= 0 ? _state.Countries[a.Country].CapitalZone : -1);
            }
            else if (a.Kind == "economic_shock")
            {
                a.Duration = det >= 2 ? Balance.Global.ECONOMIC_DURATION_DET2 : Balance.Global.ECONOMIC_DURATION;
                a.Left = a.Duration;
                AddGlobalActive(a);
                AddLog("red", "Aid Diversion: " + GlobalTargetText(a) + " corridors compromised (" + Fmt1(a.Duration) + " s).", a.Country >= 0 && _state.Countries[a.Country].CapitalZone >= 0 ? _state.Countries[a.Country].CapitalZone : -1);
            }
            else if (a.Kind == "orbital_disruption")
            {
                a.Duration = Balance.Global.ORBITAL_DURATION * (HasTech("signal_corps") ? Balance.Global.ORBITAL_DURATION_SIGNAL_CORPS_MULT : 1.0);
                a.Left = a.Duration;
                AddGlobalActive(a);
                AddLog("red", "Orbital / Comms Disruption: strategic systems offline (" + Fmt1(a.Duration) + " s).", -1);
            }
            else if (a.Kind == "coup_attempt")
            {
                ZoneState z = a.Zone >= 0 && a.Zone < _state.Zones.Count ? _state.Zones[a.Zone] : null;
                if (z == null) return;
                a.Duration = Balance.Global.COUP_DURATION;
                a.Left = a.Duration;
                a.WasSecured = z.State == "Secured";
                AddGlobalActive(a);
                AddLog("red", "COUP ATTEMPT in " + z.Name + "!", z.Id);
            }
            else if (a.Kind == "proxy_offensive")
            {
                if (a.Zone >= 0 && a.Zone < _state.Zones.Count) ApplyProxyTarget(_state.Zones[a.Zone]);
                if (a.Target2Zone >= 0 && a.Target2Zone < _state.Zones.Count) ApplyProxyTarget(_state.Zones[a.Target2Zone]);
            }
            else if (a.Kind == "multi_theatre")
            {
                int[] cs = a.ExtraContinents;
                if (cs == null) return;
                int skipIdx = -1;
                if (det >= 2)
                {
                    Rng rg = OpenGlobe();
                    double roll = rg.Next();     // tag: globe.multi_skip
                    int idx = (int)Math.Floor(roll * cs.Length);
                    CloseGlobe(rg);
                    if (idx < 0) idx = 0; if (idx >= cs.Length) idx = cs.Length - 1;
                    skipIdx = idx;
                }
                for (int i = 0; i < cs.Length; i++)
                {
                    int c = cs[i];
                    if (c < 0 || c >= Ids.Continents) continue;
                    bool skipA = (i == skipIdx);
                    bool skipB = (i == skipIdx && det >= 3);
                    if (!skipA)
                    {
                        int tz = LowestGpZoneInCombinedRegions(c);
                        if (tz >= 0) ApplyProxyTarget(_state.Zones[tz]);
                    }
                    if (!skipB)
                    {
                        for (int k = 0; k < Ids.CountriesPerContinent; k++)
                        {
                            int cid = c * Ids.CountriesPerContinent + k;
                            if (cid < 0 || cid >= _state.Countries.Count) continue;
                            CountryState co = _state.Countries[cid];
                            if (!co.Combined) continue;
                            if (co.Attack != null || co.Pending != null) continue;
                            ApplyImmediateCyber(co, T);
                            break;
                        }
                    }
                    for (int k = 0; k < Ids.CountriesPerContinent; k++)
                    {
                        for (int r = 0; r < Ids.RegionsPerCountry; r++)
                        {
                            int rid = (c * Ids.CountriesPerContinent + k) * Ids.RegionsPerCountry + r;
                            RegionState reg = _state.Regions[rid];
                            if (reg == null || !reg.Combined) continue;
                            reg.Interdiction = Num.Clamp(reg.Interdiction + Balance.Global.MULTI_INTERDICTION_ADD, 0.0, Balance.INTERDICTION_CAP);
                        }
                    }
                }
                AddLog("red", "Coordinated Multi-Theatre Strikes: " + GlobalTargetText(a) + ".", -1);
            }
        }

        void EndGlobalAttack(GlobalAttack a, string reason)
        {
            if (a == null || a.Phase == "done") return;
            a.Phase = "done"; a.Left = 0; a.CounterKey = ""; a.CounterLeft = 0;
            if (a.Kind == "coup_attempt" && reason == "expired")
            {
                ZoneState z = a.Zone >= 0 && a.Zone < _state.Zones.Count ? _state.Zones[a.Zone] : null;
                if (z != null && a.WasSecured && z.State == "Secured" && z.Control < Balance.Global.COUP_CONTEST_BELOW_CONTROL)
                {
                    z.State = "Contested";
                    z.SecureLatch = "Contested";
                    AddLog("red", "COUP ATTEMPT succeeds in " + z.Name + " \u2014 zone contested.", z.Id);
                }
            }
        }

        void TickActiveGlobalAttack(GlobalAttack a, double t)
        {
            // counter channel completion (C12: applies at 0 if the attack is still active)
            if (a.CounterKey != null && a.CounterKey.Length > 0 && a.CounterLeft > 0)
            {
                a.CounterLeft -= DT;
                if (a.CounterLeft <= 1e-9)
                {
                    a.CounterLeft = 0;
                    string key = a.CounterKey;
                    a.CounterKey = "";
                    if (key == "break_blockade")
                    {
                        EndGlobalAttack(a, "broken");
                        AddLog("signal", "Trade Blockade broken \u2014 " + (a.Country >= 0 ? _state.Countries[a.Country].Name : "country") + ".", a.Country >= 0 && _state.Countries[a.Country].CapitalZone >= 0 ? _state.Countries[a.Country].CapitalZone : -1);
                        return;
                    }
                    if (key == "audit_corridors")
                    {
                        EndGlobalAttack(a, "audited");
                        AddLog("signal", "Aid Diversion ended \u2014 corridors audited.", a.Country >= 0 && _state.Countries[a.Country].CapitalZone >= 0 ? _state.Countries[a.Country].CapitalZone : -1);
                        return;
                    }
                    if (key == "ground_relay_fallback")
                    {
                        EndGlobalAttack(a, "fallback");
                        AddLog("signal", "Ground relay fallback active \u2014 orbital disruption ended.", -1);
                        return;
                    }
                    if (key == "emergency_broadcast")
                    {
                        EndGlobalAttack(a, "broadcast");
                        if (a.Country >= 0 && a.Country < _state.Countries.Count)
                        {
                            for (int zi = 0; zi < 15; zi++)
                            {
                                ZoneState z = _state.Zones[a.Country * 15 + zi];
                                if (z.State == "Locked") continue;
                                AddStability(z, Balance.Cyber.BROADCAST_STAB);
                            }
                        }
                        AddLog("signal", "Emergency Broadcast \u2014 coup attempt ended, stability +" + Fmt1(Balance.Cyber.BROADCAST_STAB) + ".", a.Country >= 0 && _state.Countries[a.Country].CapitalZone >= 0 ? _state.Countries[a.Country].CapitalZone : -1);
                        return;
                    }
                }
            }
            // per-tick effects
            if (a.Kind == "blockade")
            {
                if (a.Country >= 0 && a.Country < _state.Countries.Count)
                {
                    for (int zi = 0; zi < 15; zi++)
                    {
                        ZoneState z = _state.Zones[a.Country * 15 + zi];
                        if (z.State == "Locked") continue;
                        AddStability(z, Balance.Global.BLOCKADE_STAB_PER_DAY * DT / Balance.DAY_SEC);
                    }
                }
            }
            else if (a.Kind == "economic_shock")
            {
                if (a.Country >= 0 && a.Country < _state.Countries.Count)
                {
                    for (int zi = 0; zi < 15; zi++)
                    {
                        ZoneState z = _state.Zones[a.Country * 15 + zi];
                        if (z.State == "Locked") continue;
                        AddStability(z, Balance.Global.ECONOMIC_STAB_PER_DAY * DT / Balance.DAY_SEC);
                    }
                }
            }
            else if (a.Kind == "coup_attempt")
            {
                ZoneState z = a.Zone >= 0 && a.Zone < _state.Zones.Count ? _state.Zones[a.Zone] : null;
                if (z != null)
                {
                    double mult = HasTech("civic_comms") ? Balance.Cyber.CIVIC_COMMS_COUP_MULT : 1.0;
                    double dur = a.Duration > 1e-9 ? a.Duration : 1.0;
                    AddControl(z, -Balance.Global.COUP_CONTROL_LOSS * mult / dur * DT);
                    AddStability(z, -Balance.Global.COUP_STABILITY_LOSS * mult / dur * DT);
                }
            }
            // duration
            a.Left -= DT;
            if (a.Left <= 1e-9)
            {
                a.Left = 0;
                EndGlobalAttack(a, "expired");
            }
        }

        void TickGlobalDirector(double t)
        {
            GlobeState g = _state.Globe;
            int L = _state.Meta.CommandLevel;
            if (g.Ceasefire && t + 1e-9 >= g.CeasefireUntil) g.Ceasefire = false;

            // active attacks: counters + per-tick effects + duration
            if (g.Active == null) g.Active = new List<GlobalAttack>();
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a.Phase == "done") continue;
                TickActiveGlobalAttack(a, t);
            }
            for (int i = g.Active.Count - 1; i >= 0; i--) if (g.Active[i].Phase == "done") g.Active.RemoveAt(i);

            bool ceasefire = CeasefireActive(t);
            bool halted = g.RogueCapacity <= 0.0;

            // C13: capitulated -> no pending, timer frozen
            if (halted) { if (g.Pending != null) g.Pending = null; }
            else if (g.Pending != null)
            {
                GlobalAttack p = g.Pending;
                if (L < 2) { g.Pending = null; }
                else
                {
                    bool frozen = GlobeUnderOrbital();
                    if (!frozen) p.TelegraphLeft -= DT;
                    if (p.TelegraphLeft <= 1e-9)
                    {
                        p.TelegraphLeft = 0;
                        g.Pending = null;
                        ExecuteGlobalDday(p, t);
                        g.GlobalTimer = Num.Clamp(Balance.Global.GLOBAL_TIMER_BASE - Balance.Global.GLOBAL_TIMER_ESC * g.Escalation,
                            Balance.Global.GLOBAL_TIMER_MIN, Balance.Global.GLOBAL_TIMER_MAX);
                    }
                }
            }
            else if (!ceasefire && !halted && L >= 2)
            {
                // arm the timer (180 s) the first time global ops become active
                if (g.GlobalTimer <= 1e-9 && g.NextAttackId == 1)
                {
                    g.GlobalTimer = Balance.GLOBAL_TIMER_START;
                }
                else
                {
                    g.GlobalTimer -= DT;
                    if (g.GlobalTimer <= 1e-9)
                    {
                        g.GlobalTimer = 0;
                        int T = RogueTier();
                        Rng rg = OpenGlobe();
                        string kind = PickGlobalKind(T, rg);
                        GlobalAttack a = kind.Length > 0 ? PrepareGlobalAttack(kind, T, t, rg) : null;
                        CloseGlobe(rg);
                        if (a == null)
                        {
                            g.GlobalTimer = Balance.Global.GLOBAL_TIMER_MIN;
                        }
                        else
                        {
                            g.Pending = a;
                            if (a.TelegraphLeft <= 1e-9)
                            {
                                g.Pending = null;
                                ExecuteGlobalDday(a, t);
                                g.GlobalTimer = Num.Clamp(Balance.Global.GLOBAL_TIMER_BASE - Balance.Global.GLOBAL_TIMER_ESC * g.Escalation,
                                    Balance.Global.GLOBAL_TIMER_MIN, Balance.Global.GLOBAL_TIMER_MAX);
                            }
                            else
                            {
                                AddLog("red", "Global threat: " + GlobalNameOf(a.Kind) + " \u2014 " + GlobalTargetText(a) + " (" + ((int)Math.Ceiling(a.TelegraphLeft)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " s).", a.Zone >= 0 ? a.Zone : -1);
                            }
                        }
                    }
                }
            }

            // WMD ultimatum trigger (GDD 8.3/8.4): checked each tick while L >= 2
            if (L >= 2 && !g.WmdPending && g.Escalation >= Balance.WMD_ESCALATION - 1e-9 && t + 1e-9 >= g.WmdReadyAt)
            {
                g.WmdPending = true;
                g.WmdReadyAt = t + Balance.WMD_COOLDOWN;
                _state.Meta.NarrativeFlags[NF_WMD] = true;
                ModalState m = new ModalState();
                m.Kind = "wmd"; m.ZoneId = -1; m.K = -1; m.Country = -1;
                _state.Modals.Add(m);
                AddLog("red", Balance.Global.WMD_TITLE + ".", -1);
            }
        }

        // ================================================================== Counters (GDD 8.3, C12)
        GlobalAttack PendingCoupFor(int regionId, int zoneId)
        {
            GlobalAttack p = _state.Globe.Pending;
            if (p == null || p.Kind != "coup_attempt") return null;
            if (zoneId >= 0 && p.Zone != zoneId) return null;
            if (regionId >= 0 && p.Region != regionId) return null;
            return p;
        }

        public string ExposeNetworkReason(int regionId, int zoneId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || zoneId < 0 || zoneId >= Ids.ZoneCount) return "Target zone is not reachable.";
            GlobalAttack p = _state.Globe.Pending;
            if (p == null || p.Kind != "coup_attempt") return "No pending coup attempt.";
            if (p.Zone != zoneId || p.Region != regionId) return "Target zone is not reachable.";
            RegionState reg = _state.Regions[regionId];
            if (reg.Intel + 1e-9 < Balance.Global.COUP_EXPOSE_INTEL)
                return "Not enough intel (" + Fmt1(reg.Intel) + "/" + Fmt1(Balance.Global.COUP_EXPOSE_INTEL) + ").";
            return "";
        }

        public bool ExposeNetwork(int regionId, int zoneId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount || zoneId < 0 || zoneId >= Ids.ZoneCount) return false;
            string reason = ExposeNetworkReason(regionId, zoneId);
            if (reason.Length > 0) return Refuse(reason, zoneId);
            GlobalAttack p = PendingCoupFor(regionId, zoneId);
            RegionState reg = _state.Regions[regionId];
            reg.Intel = Math.Max(0.0, reg.Intel - Balance.Global.COUP_EXPOSE_INTEL);
            reg.IntelSpentToday += Balance.Global.COUP_EXPOSE_INTEL;
            _state.Globe.Pending = null;
            AddLog("signal", "EXPOSE NETWORK: coup attempt in " + _state.Zones[zoneId].Name + " exposed and cancelled.", zoneId);
            return true;
        }

        public string BreakBlockadeReason(int countryId, out string label, out double[] cost)
        {
            label = "BREAK BLOCKADE"; cost = new double[8];
            GlobalAttackDef def = Balance.Global.Get("blockade");
            if (def != null && def.CounterCost != null) { cost = (double[])def.CounterCost.Clone(); label = def.CounterLabel; }
            if (countryId < 0 || countryId >= Ids.CountryCount) return "Target zone is not reachable.";
            GlobalAttack a = ActiveGlobalAttack(countryId, "blockade");
            if (a == null) return "No active blockade.";
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Balance.Refusals.NoNationalCommandPost;
            if (a.CounterKey != null && a.CounterKey.Length > 0) return "Counter already in progress.";
            if (co.RrgCharges < Balance.Global.BLOCKADE_BREAK_RRG) return Balance.Refusals.NoRRGChargeAvailable;
            if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, cost)) return Balance.Refusals.NotEnoughResources;
            return "";
        }

        public bool BreakBlockade(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            string label; double[] cost;
            string reason = BreakBlockadeReason(countryId, out label, out cost);
            if (reason.Length > 0) return Refuse(reason, -1);
            GlobalAttack a = ActiveGlobalAttack(countryId, "blockade");
            CountryState co = _state.Countries[countryId];
            ZoneState cap = _state.Zones[co.CapitalZone];
            PayFrom(cap, cost);
            co.RrgCharges -= Balance.Global.BLOCKADE_BREAK_RRG;
            double cd = RrgCooldownSecs();
            co.RrgReadyAt = Now + cd; co.RrgCooldownLeft = cd;
            a.CounterKey = "break_blockade"; a.CounterLeft = Balance.Global.BLOCKADE_BREAK_SECS;
            AddLog("info", "BREAK BLOCKADE started (" + Fmt1(Balance.Global.BLOCKADE_BREAK_SECS) + " s).", cap.Id);
            return true;
        }

        public string AuditCorridorsReason(int countryId, out double[] cost)
        {
            cost = new double[8]; cost[T.PARTS] = Balance.Global.ECONOMIC_AUDIT_COST_PARTS;
            if (countryId < 0 || countryId >= Ids.CountryCount) return "Target zone is not reachable.";
            GlobalAttack a = ActiveGlobalAttack(countryId, "economic_shock");
            if (a == null) return "No active economic shock.";
            CountryState co = _state.Countries[countryId];
            if (!co.Combined || !CountryNationalPostAlive(co)) return Balance.Refusals.NoNationalCommandPost;
            if (a.CounterKey != null && a.CounterKey.Length > 0) return "Counter already in progress.";
            if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, cost)) return Balance.Refusals.NotEnoughResources;
            return "";
        }

        public bool AuditCorridors(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return false;
            double[] cost;
            string reason = AuditCorridorsReason(countryId, out cost);
            if (reason.Length > 0) return Refuse(reason, -1);
            GlobalAttack a = ActiveGlobalAttack(countryId, "economic_shock");
            CountryState co = _state.Countries[countryId];
            ZoneState cap = _state.Zones[co.CapitalZone];
            PayFrom(cap, cost);
            a.CounterKey = "audit_corridors"; a.CounterLeft = Balance.Global.ECONOMIC_AUDIT_SECS;
            AddLog("info", "AUDIT CORRIDORS started (" + Fmt1(Balance.Global.ECONOMIC_AUDIT_SECS) + " s).", cap.Id);
            return true;
        }

        public string GroundRelayFallbackReason(out double[] cost)
        {
            cost = new double[8]; cost[T.PARTS] = Balance.Global.ORBITAL_FALLBACK_COST_PARTS;
            if (!HasTech("signal_corps")) return Balance.Refusals.RequiresTech(TechName("signal_corps"));
            GlobalAttack a = ActiveGlobalKind("orbital_disruption");
            if (a == null) return "No active orbital disruption.";
            CountryState payer = LargestNationalStockpileCountry();
            if (payer == null) return Balance.Refusals.NoNationalCommandPost;
            if (a.CounterKey != null && a.CounterKey.Length > 0) return "Counter already in progress.";
            if (!CanAffordStock(_state.Zones[payer.CapitalZone].Stock, cost)) return Balance.Refusals.NotEnoughResources;
            return "";
        }

        public bool GroundRelayFallback()
        {
            double[] cost;
            string reason = GroundRelayFallbackReason(out cost);
            if (reason.Length > 0) return Refuse(reason, -1);
            GlobalAttack a = ActiveGlobalKind("orbital_disruption");
            CountryState payer = LargestNationalStockpileCountry();
            if (a == null || payer == null) return false;
            ZoneState cap = _state.Zones[payer.CapitalZone];
            PayFrom(cap, cost);
            a.CounterKey = "ground_relay_fallback"; a.CounterLeft = Balance.Global.ORBITAL_FALLBACK_SECS;
            AddLog("info", "GROUND RELAY FALLBACK started (" + Fmt1(Balance.Global.ORBITAL_FALLBACK_SECS) + " s).", cap.Id);
            return true;
        }

        // ---- Coup Emergency Broadcast (paired with UseCyberCounter "emergency_broadcast" in SimNational.cs)
        internal GlobalAttack ActiveCoupForCountry(int countryId)
        {
            if (countryId < 0 || countryId >= Ids.CountryCount) return null;
            for (int i = 0; i < _state.Globe.Active.Count; i++)
            {
                GlobalAttack a = _state.Globe.Active[i];
                if (a != null && a.Kind == "coup_attempt" && a.Country == countryId && a.Phase != "done") return a;
            }
            return null;
        }

        internal string CoupBroadcastReason(int countryId)
        {
            GlobalAttack a = ActiveCoupForCountry(countryId);
            if (a == null) return "No active coup attempt.";
            if (a.CounterKey != null && a.CounterKey.Length > 0) return "Counter already in progress.";
            CountryState co = _state.Countries[countryId];
            if (Now + 1e-9 < co.NextBroadcastAt) return "Emergency Broadcast recharging.";
            double[] cost = new double[8]; cost[T.FUEL] = Balance.Cyber.BROADCAST_COST_FUEL; cost[T.PARTS] = Balance.Cyber.BROADCAST_COST_PARTS;
            if (!co.Combined || !CountryNationalPostAlive(co)) return Balance.Refusals.NoNationalCommandPost;
            if (!CanAffordStock(_state.Zones[co.CapitalZone].Stock, cost)) return Balance.Refusals.CannotAffordCounter;
            return "";
        }

        internal bool StartCoupBroadcast(int countryId)
        {
            string reason = CoupBroadcastReason(countryId);
            if (reason.Length > 0) return Refuse(reason, -1);
            GlobalAttack a = ActiveCoupForCountry(countryId);
            CountryState co = _state.Countries[countryId];
            double[] cost = new double[8]; cost[T.FUEL] = Balance.Cyber.BROADCAST_COST_FUEL; cost[T.PARTS] = Balance.Cyber.BROADCAST_COST_PARTS;
            ZoneState cap = _state.Zones[co.CapitalZone];
            PayFrom(cap, cost);
            a.CounterKey = "emergency_broadcast"; a.CounterLeft = Balance.Cyber.BROADCAST_SECS;
            double bcd = HasTech("civic_comms") ? Balance.Cyber.BROADCAST_CD_CIVIC : Balance.Cyber.BROADCAST_CD;
            co.NextBroadcastAt = Now + bcd; co.BroadcastCdLeft = bcd;
            AddLog("info", "EMERGENCY BROADCAST started (" + Fmt1(Balance.Cyber.BROADCAST_SECS) + " s).", cap.Id);
            return true;
        }

        // ================================================================== WMD ultimatum (GDD 8.3, 8.4)
        public string UltimatumCounterforceDeniedReason()
        {
            if (!_state.Globe.WmdPending) return "No strategic ultimatum.";
            if (!AnyCountryHasProject("nat_deterrent")) return "Requires project: Strategic Deterrent Posture.";
            CountryState payer = LargestNationalStockpileCountry();
            if (payer == null) return Balance.Refusals.NoNationalCommandPost;
            if (!CanAffordStock(_state.Zones[payer.CapitalZone].Stock, Balance.Global.WMD_COUNTERFORCE_COST)) return Balance.Refusals.NotEnoughResources;
            return "";
        }

        internal bool ResolveUltimatumCore(int choice)
        {
            GlobeState g = _state.Globe;
            if (!g.WmdPending) return false;
            if (choice != 0 && choice != 1 && choice != 2) return false;
            if (choice == 2)
            {
                string reason = UltimatumCounterforceDeniedReason();
                if (reason.Length > 0) return Refuse(reason, -1);
            }
            if (choice == 0)
            {
                if (Deterrence() >= 1)
                {
                    g.Escalation = Num.Clamp(g.Escalation + Balance.Global.WMD_DEFY_BLUFF_ESC, 0.0, 100.0);
                    ReduceRogueCapacityDeterrence(Balance.Global.CAP_REWARD_DEFY_BLUFF);
                    AddLog("signal", "The Directorate's ultimatum was a bluff. Deterrence held.", -1);
                }
                else
                {
                    // Strategic Strike on the capital zone of the largest combined country
                    CountryState co = LargestNationalStockpileCountry();
                    if (co != null)
                    {
                        ZoneState cap = _state.Zones[co.CapitalZone];
                        AddControl(cap, -Balance.Global.WMD_DEFY_STRIKE_CONTROL);
                        for (int zi = 0; zi < 15; zi++)
                        {
                            ZoneState z = _state.Zones[co.Id * 15 + zi];
                            if (z.State == "Locked") continue;
                            AddStability(z, -Balance.Global.WMD_DEFY_STRIKE_STAB);
                        }
                        int[] keys = new int[] { T.FOOD, T.FUEL, T.AMMO, T.MATS };
                        for (int i = 0; i < keys.Length; i++)
                        {
                            int k = keys[i];
                            double lost = Math.Floor(cap.Stock[k] * Balance.Global.WMD_DEFY_STRIKE_STOCK_LOSS + 1e-9);
                            if (lost > 0) cap.Stock[k] = Math.Max(0.0, cap.Stock[k] - lost);
                        }
                        // one built-alive non-HQ building destroyed: highest build cost, tie lowest id
                        BuildingState victim = null; double bestCost = -1.0;
                        for (int bi = 0; bi < cap.Buildings.Count; bi++)
                        {
                            BuildingState b = cap.Buildings[bi];
                            if (!b.Built || b.Destroyed || b.Hp <= 0) continue;
                            if (b.Type == "hq") continue;
                            BuildingDef bd = T.Building(b.Type);
                            double cost = bd != null ? Total8(bd.Cost) : 0.0;
                            if (cost > bestCost + 1e-12) { bestCost = cost; victim = b; }
                        }
                        if (victim != null)
                        {
                            victim.Destroyed = true; victim.Hp = 0; cap.DestroyedToday = true;
                            _state.Meta.Stats.BuildingsLost++;
                            if (victim.Type == "natcap") co.CapitalZone = -1;
                            BuildingDef vd = T.Building(victim.Type);
                            AddLog("red", "Strategic Strike: " + (vd != null ? vd.Name : victim.Type) + " destroyed in " + cap.Name + ".", cap.Id);
                        }
                        AddLog("red", "Strategic Strike on " + cap.Name + "!", cap.Id);
                    }
                    g.Escalation = Num.Clamp(g.Escalation + Balance.Global.WMD_DEFY_STRIKE_ESC, 0.0, 100.0);
                }
            }
            else if (choice == 1)
            {
                g.Pending = null;
                g.Ceasefire = true;
                g.CeasefireUntil = Now + Balance.Global.WMD_CEASEFIRE_PAUSE_SECS;
                g.Escalation = Num.Clamp(g.Escalation + Balance.Global.WMD_CEASEFIRE_ESC, 0.0, 100.0);
                CountryState co = LargestNationalStockpileCountry();
                if (co != null)
                {
                    ZoneState cap = _state.Zones[co.CapitalZone];
                    int[] keys = new int[] { T.FOOD, T.FUEL, T.AMMO, T.MATS };
                    for (int i = 0; i < keys.Length; i++)
                    {
                        int k = keys[i];
                        double lost = Math.Floor(cap.Stock[k] * Balance.Global.WMD_CEASEFIRE_CEDE + 1e-9);
                        if (lost > 0) cap.Stock[k] = Math.Max(0.0, cap.Stock[k] - lost);
                    }
                }
                g.RogueCapacity = Num.Clamp(g.RogueCapacity + Balance.Global.WMD_CEASEFIRE_CAP, 0.0, Balance.Global.CAP_MAX);
                OnCapitulationCheck();
                AddLog("warn", "Ceasefire accepted \u2014 the Directorate consolidates (+" + Fmt1(Balance.Global.WMD_CEASEFIRE_CAP) + " Capacity).", -1);
            }
            else
            {
                CountryState co = LargestNationalStockpileCountry();
                ZoneState cap = _state.Zones[co.CapitalZone];
                PayFrom(cap, Balance.Global.WMD_COUNTERFORCE_COST);
                g.Escalation = Balance.Global.WMD_COUNTERFORCE_ESC;
                ReduceRogueCapacityOffence(Balance.Global.CAP_REWARD_COUNTERFORCE);
                AddLog("signal", "Counterforce Strike launched \u2014 Directorate launch sites destroyed. Capacity \u221215.", cap.Id);
            }
            g.WmdPending = false;
            for (int i = _state.Modals.Count - 1; i >= 0; i--) if (_state.Modals[i].Kind == "wmd") _state.Modals.RemoveAt(i);
            return true;
        }

        // ================================================================== HUD builders (Queries.cs calls these)
        List<GlobalAttackCardInfo> BuildGlobalCards()
        {
            List<GlobalAttackCardInfo> list = new List<GlobalAttackCardInfo>();
            GlobeState g = _state.Globe;
            if (g.Pending != null)
            {
                GlobalAttack a = g.Pending;
                GlobalAttackCardInfo c = new GlobalAttackCardInfo();
                c.Id = a.Id; c.Kind = a.Kind; c.Name = GlobalNameOf(a.Kind); c.Phase = "pending";
                c.TargetText = GlobalTargetText(a); c.TelegraphLeft = Math.Max(0.0, a.TelegraphLeft); c.TelegraphTotal = a.TelegraphTotal;
                c.Left = 0; c.Duration = 0;
                if (a.Kind == "coup_attempt")
                {
                    c.CounterKey = "expose_network"; c.CounterLabel = "EXPOSE NETWORK";
                    c.CounterCost = new double[8];
                    c.CounterReason = ExposeNetworkReason(a.Region, a.Zone);
                    c.CounterEnabled = c.CounterReason.Length == 0;
                }
                c.CounterCost = c.CounterCost != null ? c.CounterCost : new double[8];
                list.Add(c);
            }
            for (int i = 0; i < g.Active.Count; i++)
            {
                GlobalAttack a = g.Active[i];
                if (a.Phase == "done") continue;
                GlobalAttackCardInfo c = new GlobalAttackCardInfo();
                c.Id = a.Id; c.Kind = a.Kind; c.Name = GlobalNameOf(a.Kind); c.Phase = "active";
                c.TargetText = GlobalTargetText(a); c.Left = Math.Max(0.0, a.Left); c.Duration = a.Duration;
                c.ActiveCounter = a.CounterKey != null && a.CounterKey.Length > 0;
                c.CounterLeft = c.ActiveCounter ? Math.Max(0.0, a.CounterLeft) : 0.0;
                c.CounterCost = new double[8];
                if (a.Kind == "blockade")
                {
                    string label; double[] cost;
                    c.CounterKey = "break_blockade"; c.CounterLabel = "BREAK BLOCKADE";
                    c.CounterReason = BreakBlockadeReason(a.Country, out label, out cost);
                    c.CounterCost = cost != null ? cost : new double[8];
                    c.CounterEnabled = c.CounterReason.Length == 0 && !c.ActiveCounter;
                    if (c.CounterLabel.Length == 0) c.CounterLabel = label;
                }
                else if (a.Kind == "economic_shock")
                {
                    double[] cost;
                    c.CounterKey = "audit_corridors"; c.CounterLabel = "AUDIT CORRIDORS";
                    c.CounterReason = AuditCorridorsReason(a.Country, out cost);
                    c.CounterCost = cost != null ? cost : new double[8];
                    c.CounterEnabled = c.CounterReason.Length == 0 && !c.ActiveCounter;
                }
                else if (a.Kind == "orbital_disruption")
                {
                    double[] cost;
                    c.CounterKey = "ground_relay_fallback"; c.CounterLabel = "GROUND RELAY FALLBACK";
                    c.CounterReason = GroundRelayFallbackReason(out cost);
                    c.CounterCost = cost != null ? cost : new double[8];
                    c.CounterEnabled = c.CounterReason.Length == 0 && !c.ActiveCounter;
                }
                else if (a.Kind == "coup_attempt")
                {
                    c.CounterKey = "emergency_broadcast"; c.CounterLabel = "EMERGENCY BROADCAST";
                    c.CounterReason = CoupBroadcastReason(a.Country);
                    double[] cost = new double[8]; cost[T.FUEL] = Balance.Cyber.BROADCAST_COST_FUEL; cost[T.PARTS] = Balance.Cyber.BROADCAST_COST_PARTS;
                    c.CounterCost = cost;
                    c.CounterEnabled = c.CounterReason.Length == 0 && !c.ActiveCounter;
                }
                list.Add(c);
            }
            return list;
        }

        List<LiftCardInfo> BuildLiftCards()
        {
            List<LiftCardInfo> list = new List<LiftCardInfo>();
            GlobeState g = _state.Globe;
            for (int i = 0; i < g.Lift.Count; i++)
            {
                LiftOrder lo = g.Lift[i];
                LiftCardInfo c = new LiftCardInfo();
                c.Id = lo.Id; c.Status = lo.Status; c.Country = lo.Country; c.TotalCargo = lo.TotalCargo;
                c.Cargo = lo.Cargo != null ? (double[])lo.Cargo.Clone() : new double[8];
                c.TransitLeft = Math.Max(0.0, lo.TransitLeft); c.TransitTotal = lo.TransitTotal;
                list.Add(c);
            }
            return list;
        }
    }
}

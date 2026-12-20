using System;
using System.Collections.Generic;
using System.Text;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    /// <summary>
    /// Phase 3 regional logistics (R10a-2; GDD 6.4-6.6; TECH_SPEC 4.3 step 4 / 4.4 regional commands):
    ///   - convoy units & motor pool (BuyConvoyUnit; sequential training queue; pool cap 12)
    ///   - convoy validation / planning (PreviewConvoy, DispatchConvoy, CancelConvoy)
    ///   - routing (FindAutoRoute Dijkstra-equivalent over the 8 undirected edges with tie-breaks)
    ///   - per-leg execution at fixed DT (Scheduled -> EnRoute, ambush roll at leg entry on region.rng,
    ///     resolution at 50 % of the leg, arrival deposit / overflow / delivered_today, Returning 0.5x transit)
    ///   - ambush resolution (Repelled / Costly Repulse / Overrun) & interdiction / capacity / stability effects
    ///   - auto-supply pass every 20 sim-s (t mod 20 == 0), max 2 dispatches per pass
    /// Everything is deterministic (no wall-clock, no System.Random); state lives in RegionState / ConvoyOrder.
    /// </summary>
    public partial class RecoverySim
    {
        // ------------------------------------------------------------------ Night helper (generalised time)
        internal bool IsNightAt(double t)
        {
            int totalMin = Balance.START_TIME_MIN + (int)Math.Floor(t * Balance.GAME_MIN_PER_SEC + 1e-9);
            int mod = totalMin % Balance.DAY_MIN;
            if (mod < 0) mod += Balance.DAY_MIN;
            return mod < Balance.NIGHT_END_MIN || mod >= Balance.NIGHT_START_MIN;
        }

        // ------------------------------------------------------------------ Id / pool helpers
        /// <summary>Zone slot 0..4 inside regionId from either a global zone id (region base + slot) or a bare slot 0..4.</summary>
        internal static int RegionSlotOf(int regionId, int id)
        {
            int baseId = regionId * Ids.ZonesPerRegion;
            if (id >= baseId && id < baseId + Ids.ZonesPerRegion) return id - baseId;
            if (id >= 0 && id < Ids.ZonesPerRegion) return id;
            return -1;
        }

        static int EdgeBetween(int slotA, int slotB)
        {
            for (int e = 0; e < Ids.EdgeCount; e++)
            {
                if ((Ids.EdgeA[e] == slotA && Ids.EdgeB[e] == slotB) || (Ids.EdgeA[e] == slotB && Ids.EdgeB[e] == slotA)) return e;
            }
            return -1;
        }

        internal static ConvoyUnitState FindConvoyUnit(RegionState reg, int unitId)
        {
            if (reg == null || reg.ConvoyUnits == null) return null;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++) if (reg.ConvoyUnits[i].Id == unitId) return reg.ConvoyUnits[i];
            return null;
        }

        internal static ConvoyOrder FindConvoyOrder(RegionState reg, int convoyId)
        {
            if (reg == null || reg.Convoys == null) return null;
            for (int i = 0; i < reg.Convoys.Count; i++) if (reg.Convoys[i].Id == convoyId) return reg.Convoys[i];
            return null;
        }

        internal static int CountEnRoute(RegionState reg)
        {
            int n = 0;
            if (reg == null || reg.Convoys == null) return 0;
            for (int i = 0; i < reg.Convoys.Count; i++) if (reg.Convoys[i].Status == "EnRoute") n++;
            return n;
        }

        internal static int CountActiveConvoys(RegionState reg)
        {
            int n = 0;
            if (reg == null || reg.Convoys == null) return 0;
            for (int i = 0; i < reg.Convoys.Count; i++)
            {
                string s = reg.Convoys[i].Status;
                if (s == "Scheduled" || s == "EnRoute") n++;
            }
            return n;
        }

        internal int ConvoyUnitKindCount(RegionState reg, string kind)
        {
            int n = 0;
            if (reg == null) return 0;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++) if (reg.ConvoyUnits[i].Kind == kind) n++;
            return n;
        }

        static double TotalCargo8(double[] cargo)
        {
            double t = 0; if (cargo != null) for (int k = 0; k < 8; k++) t += cargo[k];
            return t;
        }

        static double GoodsCargo7(double[] cargo)
        {
            double t = 0; if (cargo != null) for (int k = 0; k < Balance.GOODS_COUNT; k++) t += cargo[k];
            return t;
        }

        static string CargoListText(double[] cargo)
        {
            StringBuilder sb = new StringBuilder();
            for (int k = 0; k < 8; k++)
            {
                if (cargo == null || cargo[k] <= 1e-9) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Fmt1(cargo[k])).Append(' ').Append(Balance.RESOURCE_KEYS[k]);
            }
            return sb.ToString();
        }

        static string RiskPercentText(double p)
        {
            int pct = (int)Math.Round(p * 100.0, MidpointRounding.AwayFromZero);
            if (pct < 0) pct = 0; if (pct > 100) pct = 100;
            return pct.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static int[] CopyInts(int[] a)
        {
            if (a == null) return new int[0];
            int[] r = new int[a.Length];
            for (int i = 0; i < a.Length; i++) r[i] = a[i];
            return r;
        }

        bool ConvoyIsAirlift(RegionState reg, ConvoyOrder c)
        {
            if (c == null || c.Transports == null) return false;
            for (int i = 0; i < c.Transports.Length; i++)
            {
                ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                if (u != null) return u.Kind == "airlift";
            }
            return false;
        }

        // ------------------------------------------------------------------ Risk / power helpers (GDD 6.6)
        internal double EscortPowerStaticCount(RegionState reg, int edge, int n)
        {
            if (reg == null) return 0.0;
            double e = n * (Balance.Regional.E_ESCORT + (HasTech("escort_command") ? Balance.Regional.E_ESCORT_COMMAND_BONUS : 0.0));
            if (HasTech("corridor_patrols") && HubAdjacentEdge(reg, edge)) e += Balance.Regional.E_PATROLS;
            return e;
        }

        /// <summary>E_static (GDD 6.6): escorts + patrols only (excludes recon +6 and air cover +14).</summary>
        internal double EscortPowerStatic(RegionState reg, int edge, int[] escorts)
        {
            return EscortPowerStaticCount(reg, edge, escorts != null ? escorts.Length : 0);
        }

        /// <summary>
        /// p_edge for a convoy leg: exposure * (0.25 + 0.75*interdiction/100) * mods (night, recon, air, fort, deter),
        /// clamped 0..0.60. C13: 0 while RogueCapacity &lt;= 0. Deter uses E_static &gt;= 1.5*A_est.
        /// </summary>
        internal double EdgeRiskForConvoy(RegionState reg, int edge, bool airlift, bool night, int[] escorts, bool applyDeter)
        {
            if (reg == null || edge < 0 || edge >= Ids.EdgeCount) return 0.0;
            if (_state.Globe.RogueCapacity <= 0.0) return 0.0;
            double p = EdgeRiskCalc(reg, edge, airlift, night);
            if (applyDeter)
            {
                double aEst = AmbushPowerCalc(reg, edge, airlift, night);
                double eStat = EscortPowerStatic(reg, edge, escorts);
                if (eStat > 0.0 && eStat + 1e-9 >= Balance.Regional.DETER_RATIO * aEst) p *= Balance.Regional.MOD_DETER;
            }
            return Num.Clamp(p, 0.0, Balance.Regional.P_EDGE_CAP);
        }

        // ------------------------------------------------------------------ BuyConvoyUnit (GDD 6.5; C14 i)
        public int BuyConvoyUnit(int regionId, string unitKind)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return -1;
            ConvoyUnitDef ud = Balance.Convoys.Get(unitKind);
            if (ud == null) return -1;
            RegionState reg = _state.Regions[regionId];
            if (!reg.Combined) { Refuse("Requires Regional Command.", -1); return -1; }
            ZoneState hub = HubZoneOf(reg);
            if (hub == null) { Refuse(Balance.Refusals.RequiresBuilt("Regional Hub"), reg.HubZone >= 0 ? reg.HubZone : -1); return -1; }
            if (ud.PrereqTech != null && ud.PrereqTech.Length > 0 && !HasTech(ud.PrereqTech))
            {
                Refuse(Balance.Refusals.RequiresTech(TechName(ud.PrereqTech)), hub.Id);
                return -1;
            }
            if (reg.ConvoyUnits.Count >= Balance.Regional.MOTOR_POOL_CAP)
            {
                Refuse("Motor pool full (" + Balance.Regional.MOTOR_POOL_CAP + ").", hub.Id);
                return -1;
            }
            if (!CanAffordStock(hub.Stock, ud.Cost)) { Refuse(Balance.Refusals.NotEnoughResources, hub.Id); return -1; }
            PayFrom(hub, ud.Cost);
            ConvoyUnitState u = new ConvoyUnitState();
            u.Id = reg.NextConvoyUnitId++;
            u.Kind = ud.Key;
            u.State = "Training";
            u.TrainLeft = ud.BuildSecs;
            u.ReturnLeft = 0.0;
            u.Hp = ud.Hp; u.HpMax = ud.Hp;
            u.ConvoyId = -1;
            reg.ConvoyUnits.Add(u);
            AddLog("info", "Motor pool: " + ud.Name + " queued for training (" + Fmt1(ud.BuildSecs) + " s).", hub.Id);
            return u.Id;
        }

        // ------------------------------------------------------------------ Convoy evaluation (validation + plan)
        class ConvoyEval
        {
            public RegionState Reg;
            public ZoneState OriginZone, DestZone;
            public int OriginSlot = -1, DestSlot = -1;
            public int[] Path;          // global zone ids
            public int[] EdgeIds;       // per leg edge index
            public int[] TransportIds = new int[0], EscortIds = new int[0];
            public double[] Cargo = new double[8];
            public bool Airlift;
            public double Capacity, Fuel, LegSecs, EtaSecs;
            public bool SlotsOk, CargoOk;
            public double[] PEdge = new double[8];
            public double EPower, AEst;
            public bool AExact;
            public string Verdict = "N/A";
            public bool PathOk;
            public List<string> Errors = new List<string>();
        }

        internal static double ConvoyUnitCargo(ConvoyUnitState u)
        {
            if (u == null) return 0;
            ConvoyUnitDef d = Balance.Convoys.Get(u.Kind);
            return d != null ? d.Cargo : 0.0;
        }

        ConvoyEval EvalConvoyRequest(ConvoyRequest req)
        {
            ConvoyEval ev = new ConvoyEval();
            if (req == null) { ev.Errors.Add("Invalid convoy order."); return ev; }
            int regionId = req.RegionId;
            if (regionId < 0 || regionId >= Ids.RegionCount) { ev.Errors.Add(Balance.Refusals.TargetZoneNotReachable); return ev; }
            RegionState reg = _state.Regions[regionId];
            ev.Reg = reg;
            if (!reg.Combined) { ev.Errors.Add("Requires Regional Command."); return ev; }

            int oSlot = RegionSlotOf(regionId, req.Origin);
            int dSlot = RegionSlotOf(regionId, req.Dest);
            ev.OriginSlot = oSlot; ev.DestSlot = dSlot;
            ZoneState oz = oSlot >= 0 ? _state.Zones[Ids.ZoneIdOfRegionSlot(regionId, oSlot)] : null;
            ZoneState dz = dSlot >= 0 ? _state.Zones[Ids.ZoneIdOfRegionSlot(regionId, dSlot)] : null;
            ev.OriginZone = oz; ev.DestZone = dz;

            // origin & dest have a built & alive Depot (hub counts); origin != dest (GDD 6.5 order)
            if (oSlot < 0) ev.Errors.Add(Balance.Refusals.TargetZoneNotReachable);
            else if (!(IsAlive(oz, "depot") || IsAlive(oz, "hub"))) ev.Errors.Add("Origin has no Depot.");
            if (dSlot < 0) ev.Errors.Add(Balance.Refusals.TargetZoneNotReachable);
            else if (!(IsAlive(dz, "depot") || IsAlive(dz, "hub"))) ev.Errors.Add(Balance.Refusals.DestinationHasNoDepot);
            if (oSlot >= 0 && dSlot >= 0 && oSlot == dSlot) ev.Errors.Add("Origin and destination must differ.");

            // transports: 1-3, all road (truck/heavy_truck) or all airlift, Idle
            int[] tids = req.TransportIds != null ? req.TransportIds : new int[0];
            ev.TransportIds = CopyInts(tids);
            List<ConvoyUnitState> trUnits = new List<ConvoyUnitState>();
            bool hasRoad = false, hasAir = false, trBad = false;
            if (tids.Length < Balance.Regional.CONVOY_TRANSPORTS_MIN || tids.Length > Balance.Regional.CONVOY_TRANSPORTS_MAX)
            {
                ev.Errors.Add("Convoy needs 1-3 transports.");
                trBad = true;
            }
            else
            {
                for (int i = 0; i < tids.Length; i++)
                {
                    bool dup = false;
                    for (int j = 0; j < i; j++) if (tids[j] == tids[i]) { dup = true; break; }
                    if (dup) { ev.Errors.Add("Unit assigned twice."); trBad = true; continue; }
                    ConvoyUnitState u = FindConvoyUnit(reg, tids[i]);
                    if (u == null || u.State != "Idle") { ev.Errors.Add("Transport is not idle."); trBad = true; continue; }
                    if (u.Kind == "truck" || u.Kind == "heavy_truck") hasRoad = true;
                    else if (u.Kind == "airlift") hasAir = true;
                    else { ev.Errors.Add("Invalid transport."); trBad = true; continue; }
                    trUnits.Add(u);
                }
                if (hasRoad && hasAir) { ev.Errors.Add("Convoy cannot mix road and air transports."); trBad = true; }
            }
            ev.Airlift = hasAir && !hasRoad;

            // escorts: 0-3, escort_apc only, Idle, road convoys only
            int[] eids = req.EscortIds != null ? req.EscortIds : new int[0];
            ev.EscortIds = CopyInts(eids);
            List<ConvoyUnitState> escUnits = new List<ConvoyUnitState>();
            bool escBad = false;
            if (eids.Length > Balance.Regional.CONVOY_ESCORTS_MAX) { ev.Errors.Add("At most 3 escorts."); escBad = true; }
            else
            {
                for (int i = 0; i < eids.Length; i++)
                {
                    bool dup = false;
                    for (int j = 0; j < i; j++) if (eids[j] == eids[i]) { dup = true; break; }
                    for (int j = 0; j < tids.Length && !dup; j++) if (tids[j] == eids[i]) dup = true;
                    if (dup) { ev.Errors.Add("Unit assigned twice."); escBad = true; continue; }
                    ConvoyUnitState u = FindConvoyUnit(reg, eids[i]);
                    if (u == null || u.State != "Idle") { ev.Errors.Add("Escort is not idle."); escBad = true; continue; }
                    if (u.Kind != "escort_apc") { ev.Errors.Add("Invalid escort."); escBad = true; continue; }
                    escUnits.Add(u);
                }
                if (ev.Airlift && eids.Length > 0) { ev.Errors.Add("Escorts cannot accompany airlift convoys."); escBad = true; }
            }

            // cargo array
            double[] cargo = new double[8];
            if (req.Cargo != null) for (int k = 0; k < 8 && k < req.Cargo.Length; k++) cargo[k] = req.Cargo[k];
            ev.Cargo = cargo;

            // path (auto-route when requested, else manual simple contiguous path origin -> dest)
            int[] pathSlots = null;
            bool pathOk = false;
            int edges = 0;
            bool auto = req.AutoRoute || req.Path == null || req.Path.Length == 0;
            if (auto)
            {
                if (oSlot >= 0 && dSlot >= 0)
                {
                    int[] escArg = (!escBad && eids.Length > 0) ? ev.EscortIds : null;
                    pathSlots = AutoRouteSlots(reg, oSlot, dSlot, ev.Airlift, escArg);
                    pathOk = pathSlots != null && pathSlots.Length >= 1;
                }
            }
            else
            {
                int[] raw = req.Path;
                pathSlots = new int[raw.Length];
                pathOk = raw.Length >= 2 && raw.Length <= Ids.ZonesPerRegion;
                for (int i = 0; i < raw.Length; i++)
                {
                    int s = RegionSlotOf(regionId, raw[i]);
                    if (s < 0) pathOk = false; else pathSlots[i] = s;
                }
                if (pathOk)
                {
                    if (pathSlots[0] != oSlot || pathSlots[pathSlots.Length - 1] != dSlot) pathOk = false;
                    for (int i = 0; i < pathSlots.Length && pathOk; i++)
                    {
                        for (int j = i + 1; j < pathSlots.Length; j++)
                            if (pathSlots[j] == pathSlots[i]) { pathOk = false; break; }
                        if (i > 0 && EdgeBetween(pathSlots[i - 1], pathSlots[i]) < 0) pathOk = false;
                    }
                }
            }
            ev.PathOk = pathOk;
            if (pathOk)
            {
                ev.Path = new int[pathSlots.Length];
                for (int i = 0; i < pathSlots.Length; i++) ev.Path[i] = Ids.ZoneIdOfRegionSlot(regionId, pathSlots[i]);
                edges = pathSlots.Length - 1;
                ev.EdgeIds = new int[edges];
                for (int i = 0; i < edges; i++) ev.EdgeIds[i] = EdgeBetween(pathSlots[i], pathSlots[i + 1]);
            }
            else if (!auto)
            {
                ev.Errors.Add("Invalid route.");
            }
            else if (oSlot >= 0 && dSlot >= 0)
            {
                ev.Errors.Add("Invalid route.");
            }

            // cargo capacity / stock
            double total = 0; for (int k = 0; k < 8; k++) total += cargo[k];
            double cap = 0; for (int i = 0; i < trUnits.Count; i++) cap += ConvoyUnitCargo(trUnits[i]);
            ev.Capacity = cap;
            bool cargoOk = !trBad && trUnits.Count > 0;
            if (total < Balance.Regional.CONVOY_MIN_CARGO - 1e-9) { ev.Errors.Add("No cargo loaded."); cargoOk = false; }
            if (cap > 0 && total > cap + 1e-9) { ev.Errors.Add("Cargo exceeds transport capacity."); cargoOk = false; }
            for (int k = 0; k < 8; k++)
            {
                if (cargo[k] < -1e-9) { ev.Errors.Add("Invalid cargo."); cargoOk = false; }
                else if (oz != null && cargo[k] > oz.Stock[k] + 1e-9)
                {
                    ev.Errors.Add("Not enough " + Balance.RESOURCE_KEYS[k] + " at origin.");
                    cargoOk = false;
                }
            }
            ev.CargoOk = cargoOk;

            // fuel = sum units fuel_per_edge * path_length (escorts included, airlift x1 = its table value)
            double fuelPerEdge = 0;
            for (int i = 0; i < trUnits.Count; i++)
            {
                ConvoyUnitDef d = Balance.Convoys.Get(trUnits[i].Kind);
                if (d != null) fuelPerEdge += d.FuelPerEdge;
            }
            for (int i = 0; i < escUnits.Count; i++)
            {
                ConvoyUnitDef d = Balance.Convoys.Get(escUnits[i].Kind);
                if (d != null) fuelPerEdge += d.FuelPerEdge;
            }
            ev.Fuel = pathOk ? fuelPerEdge * edges : 0.0;
            if (oz != null && pathOk && ev.Fuel > oz.Stock[T.FUEL] + 1e-9) ev.Errors.Add("Not enough fuel at origin.");

            // leg seconds & ETA (GDD 6.5)
            double leg = 0.0;
            if (ev.Airlift) leg = Balance.Convoys.AIRLIFT_LEG_SECS;
            else
            {
                for (int i = 0; i < trUnits.Count; i++)
                {
                    ConvoyUnitDef d = Balance.Convoys.Get(trUnits[i].Kind);
                    if (d != null && d.SecsPerEdge > leg) leg = d.SecsPerEdge;
                }
                if (leg <= 0.0) leg = 45.0;
            }
            ev.LegSecs = leg;
            double delay = req.DepartAt > Now ? req.DepartAt - Now : 0.0;
            ev.EtaSecs = delay + edges * leg;

            // queue cap & slots
            if (CountActiveConvoys(reg) >= Balance.Regional.CONVOY_QUEUE_CAP) ev.Errors.Add(Balance.Refusals.ConvoyOrderQueueFull);
            ev.SlotsOk = CountEnRoute(reg) < ConvoySlots(regionId);
            if (req.DepartAt <= Now + 1e-9 && !ev.SlotsOk) ev.Errors.Add(Balance.Refusals.NoFreeConvoySlot);

            // per-edge risk (with current modifiers incl. deter from chosen escorts) & A/E verdict
            bool night = IsNightNow();
            for (int e = 0; e < Ids.EdgeCount; e++) ev.PEdge[e] = EdgeRiskForConvoy(reg, e, ev.Airlift, night, ev.EscortIds, true);
            if (pathOk && edges >= 1)
            {
                int worstRank = -1;
                double minE = double.MaxValue, maxA = 0.0;
                for (int i = 0; i < edges; i++)
                {
                    int edge = ev.EdgeIds[i];
                    double a = AmbushPowerCalc(reg, edge, ev.Airlift, night);
                    double ep = EscortPowerCalc(reg, edge, ev.EscortIds);
                    int rank = ep + 1e-9 >= a ? 0 : (ep + 1e-9 >= Balance.Regional.OUTCOME_COSTLY * a ? 1 : 2);
                    if (ep < minE) minE = ep;
                    if (a > maxA) maxA = a;
                    if (rank > worstRank) worstRank = rank;
                }
                ev.EPower = minE;
                ev.AEst = maxA;
                ev.Verdict = worstRank == 0 ? "REPELLED" : (worstRank == 1 ? "COSTLY" : "OVERRUN RISK");
            }
            double exactIntel = HasTech("route_planning") ? Balance.Regional.RECON_EXACT_INTEL_ROUTE_PLANNING : Balance.Regional.RECON_EXACT_INTEL;
            ev.AExact = reg.Intel >= exactIntel - 1e-9 || reg.ReconFlightUntil > Now || HasTech("global_early_warning");
            return ev;
        }

        public ConvoyPlan PreviewConvoy(ConvoyRequest req)
        {
            ConvoyEval ev = EvalConvoyRequest(req);
            ConvoyPlan plan = new ConvoyPlan();
            plan.ok = ev.Errors.Count == 0;
            plan.errors = ev.Errors;
            plan.path = ev.Path != null ? ev.Path : new int[0];
            plan.pEdge = ev.PEdge != null && ev.PEdge.Length == 8 ? ev.PEdge : new double[8];
            plan.fuel = ev.Fuel;
            plan.etaSecs = ev.EtaSecs;
            plan.ePower = ev.EPower;
            plan.aEst = ev.AEst;
            plan.aExact = ev.AExact;
            plan.verdict = ev.Verdict;
            plan.slotsOk = ev.SlotsOk;
            plan.cargoOk = ev.CargoOk;
            return plan;
        }

        public int DispatchConvoy(ConvoyRequest req)
        {
            if (req == null) return -1;
            int cid; string err;
            if (!TryDispatchConvoy(req, false, out cid, out err))
            {
                if (err != null && err.Length > 0) Refuse(err, -1);
                return -1;
            }
            return cid;
        }

        internal bool TryDispatchConvoy(ConvoyRequest req, bool autoSupply, out int convoyId, out string error)
        {
            convoyId = -1; error = "";
            ConvoyEval ev = EvalConvoyRequest(req);
            if (ev.Errors.Count > 0) { error = ev.Errors[0]; return false; }
            RegionState reg = ev.Reg;
            ZoneState oz = ev.OriginZone;
            for (int k = 0; k < 8; k++) if (ev.Cargo[k] > 0) oz.Stock[k] = Math.Max(0.0, oz.Stock[k] - ev.Cargo[k]);
            oz.Stock[T.FUEL] = Math.Max(0.0, oz.Stock[T.FUEL] - ev.Fuel);
            ConvoyOrder c = new ConvoyOrder();
            c.Id = reg.NextConvoyId++;
            c.RegionId = reg.Id;
            c.Origin = ev.OriginZone.Id;
            c.Dest = ev.DestZone.Id;
            c.Path = ev.Path;
            c.Cargo = new double[8];
            for (int k = 0; k < 8; k++) c.Cargo[k] = ev.Cargo[k];
            c.Transports = ev.TransportIds;
            c.Escorts = ev.EscortIds;
            c.Verified = !autoSupply;   // GDD 6.5: auto-supply dispatches are created unverified (VerifyAllFreight / AuditStock can clear spoof risk)
            c.DepartAt = req.DepartAt <= Now + 1e-9 ? Now : req.DepartAt;
            c.Status = "Scheduled";
            c.LegIdx = 0; c.LegLeft = 0.0; c.LegSecs = ev.LegSecs; c.ReturnLeft = 0.0;
            c.AmbushRolled = false; c.AmbushResolved = false; c.AmbushResult = "";
            c.TotalCargo = TotalCargo8(c.Cargo);
            c.IsAutoSupply = autoSupply;
            c.SourceZone = ev.OriginZone.Id;
            reg.Convoys.Add(c);
            for (int i = 0; i < c.Transports.Length; i++)
            {
                ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                if (u != null) { u.State = "Reserved"; u.ConvoyId = c.Id; }
            }
            for (int i = 0; i < c.Escorts.Length; i++)
            {
                ConvoyUnitState u = FindConvoyUnit(reg, c.Escorts[i]);
                if (u != null) { u.State = "Reserved"; u.ConvoyId = c.Id; }
            }
            if (c.DepartAt <= Now + 1e-9 && CountEnRoute(reg) < ConvoySlots(reg.Id)) DepartConvoy(reg, c);
            convoyId = c.Id;
            return true;
        }

        public bool CancelConvoy(int regionId, int convoyId)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return false;
            RegionState reg = _state.Regions[regionId];
            ConvoyOrder c = FindConvoyOrder(reg, convoyId);
            if (c == null) return false;
            if (c.Status != "Scheduled") return Refuse("Only scheduled convoys can be cancelled.", -1);
            ZoneState origin = (c.Origin >= 0 && c.Origin < _state.Zones.Count) ? _state.Zones[c.Origin] : null;
            if (origin != null)
            {
                double goodsCap, persCap; CapOf(origin, out goodsCap, out persCap);
                if (c.Cargo != null) for (int k = 0; k < 8; k++) if (c.Cargo[k] > 0) DepositStock(origin, k, c.Cargo[k], goodsCap, persCap);
                double fuel = ConvoyFuelOf(reg, c);
                if (fuel > 0) DepositStock(origin, T.FUEL, fuel, goodsCap, persCap);
                FlushOverflow(origin, goodsCap, persCap);
            }
            if (c.Transports != null)
                for (int i = 0; i < c.Transports.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                    if (u != null && u.State == "Reserved" && u.ConvoyId == c.Id) { u.State = "Idle"; u.ConvoyId = -1; }
                }
            if (c.Escorts != null)
                for (int i = 0; i < c.Escorts.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Escorts[i]);
                    if (u != null && u.State == "Reserved" && u.ConvoyId == c.Id) { u.State = "Idle"; u.ConvoyId = -1; }
                }
            c.Status = "Cancelled";
            AddLog("info", "Convoy #" + c.Id + " cancelled; cargo and fuel refunded.", origin != null ? origin.Id : -1);
            TrimConvoyHistory(reg);
            return true;
        }

        /// <summary>Fuel for an order: sum of unit fuel_per_edge * path_length (escorts included; airlift x1).</summary>
        internal double ConvoyFuelOf(RegionState reg, ConvoyOrder c)
        {
            if (c == null || c.Path == null || c.Path.Length < 2) return 0.0;
            int edges = c.Path.Length - 1;
            double perEdge = 0;
            if (c.Transports != null)
                for (int i = 0; i < c.Transports.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                    ConvoyUnitDef d = u != null ? Balance.Convoys.Get(u.Kind) : null;
                    if (d != null) perEdge += d.FuelPerEdge;
                }
            if (c.Escorts != null)
                for (int i = 0; i < c.Escorts.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Escorts[i]);
                    ConvoyUnitDef d = u != null ? Balance.Convoys.Get(u.Kind) : null;
                    if (d != null) perEdge += d.FuelPerEdge;
                }
            return perEdge * edges;
        }

        // ------------------------------------------------------------------ Auto-route (Dijkstra over 8 undirected edges)
        /// <summary>
        /// Risk-optimal route over W5; weight = p_edge with current modifiers, E_static known, airlift set.
        /// Ties -> fewer edges -> lexicographically smallest zone sequence. Returns slot ids (origin..dest) or null.
        /// </summary>
        int[] AutoRouteSlots(RegionState reg, int originSlot, int destSlot, bool airlift, int[] escorts)
        {
            if (reg == null || originSlot < 0 || originSlot >= Ids.ZonesPerRegion || destSlot < 0 || destSlot >= Ids.ZonesPerRegion) return null;
            if (originSlot == destSlot) return new int[] { originSlot };
            double[] w = new double[Ids.EdgeCount];
            bool night = IsNightNow();
            for (int e = 0; e < Ids.EdgeCount; e++) w[e] = EdgeRiskForConvoy(reg, e, airlift, night, escorts, true);
            int[] bestPath = null; double bestCost = 0.0; int bestHops = 0;
            List<int> path = new List<int>();
            bool[] used = new bool[Ids.ZonesPerRegion];
            path.Add(originSlot); used[originSlot] = true;
            AutoRouteDfs(originSlot, destSlot, w, 0.0, path, used, ref bestPath, ref bestCost, ref bestHops);
            return bestPath;
        }

        void AutoRouteDfs(int cur, int dest, double[] w, double cost, List<int> path, bool[] used, ref int[] bestPath, ref double bestCost, ref int bestHops)
        {
            if (bestPath != null && cost > bestCost + 1e-12) return;
            if (cur == dest)
            {
                int hops = path.Count - 1;
                int[] cand = path.ToArray();
                bool better = false;
                if (bestPath == null) better = true;
                else if (cost < bestCost - 1e-12) better = true;
                else if (cost <= bestCost + 1e-12)
                {
                    if (hops < bestHops) better = true;
                    else if (hops == bestHops)
                    {
                        for (int i = 0; i < cand.Length && i < bestPath.Length; i++)
                        {
                            if (cand[i] != bestPath[i]) { if (cand[i] < bestPath[i]) better = true; break; }
                        }
                    }
                }
                if (better) { bestPath = cand; bestCost = cost; bestHops = hops; }
                return;
            }
            for (int next = 0; next < Ids.ZonesPerRegion; next++)
            {
                if (next == cur || used[next]) continue;
                int edge = EdgeBetween(cur, next);
                if (edge < 0) continue;
                used[next] = true; path.Add(next);
                AutoRouteDfs(next, dest, w, cost + w[edge], path, used, ref bestPath, ref bestCost, ref bestHops);
                path.RemoveAt(path.Count - 1); used[next] = false;
            }
        }

        public int[] FindAutoRoute(int regionId, int origin, int dest, bool airlift)
        {
            if (regionId < 0 || regionId >= Ids.RegionCount) return new int[0];
            int os = RegionSlotOf(regionId, origin);
            int ds = RegionSlotOf(regionId, dest);
            if (os < 0 || ds < 0) return new int[0];
            RegionState reg = _state.Regions[regionId];
            int[] slots = AutoRouteSlots(reg, os, ds, airlift, null);
            if (slots == null) return new int[0];
            int[] res = new int[slots.Length];
            for (int i = 0; i < slots.Length; i++) res[i] = Ids.ZoneIdOfRegionSlot(regionId, slots[i]);
            return res;
        }

        // ------------------------------------------------------------------ Per-tick convoy execution (TECH_SPEC step 4)
        void TickRegionConvoys(RegionState reg, double t, long tk)
        {
            // 1. unit timers in id order: sequential training queue (first Training unit) + return timers
            bool trainingActive = false;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
            {
                ConvoyUnitState u = reg.ConvoyUnits[i];
                if (u.State == "Training")
                {
                    if (!trainingActive)
                    {
                        trainingActive = true;
                        u.TrainLeft -= DT;
                        if (u.TrainLeft <= 1e-9)
                        {
                            u.TrainLeft = 0.0; u.State = "Idle";
                            ConvoyUnitDef ud = Balance.Convoys.Get(u.Kind);
                            AddLog("info", "Motor pool: " + (ud != null ? ud.Name : u.Kind) + " ready.", reg.HubZone >= 0 ? reg.HubZone : -1);
                        }
                    }
                }
                else if (u.State == "Returning")
                {
                    u.ReturnLeft -= DT;
                    if (u.ReturnLeft <= 1e-9) { u.ReturnLeft = 0.0; u.State = "Idle"; u.ConvoyId = -1; }
                }
            }

            // 2. convoys in id order
            for (int i = 0; i < reg.Convoys.Count; i++)
            {
                ConvoyOrder c = reg.Convoys[i];
                if (c.Status == "Scheduled")
                {
                    if (t + 1e-9 >= c.DepartAt)
                    {
                        // a scheduled convoy waits for a free slot if all slots are busy
                        if (CountEnRoute(reg) < ConvoySlots(reg.Id)) DepartConvoy(reg, c);
                    }
                    continue;
                }
                if (c.Status != "EnRoute") continue;
                c.LegLeft -= DT;
                if (c.AmbushRolled && !c.AmbushResolved && c.LegLeft <= Balance.Regional.AMBUSH_RESOLVE_FRAC * c.LegSecs + 1e-9)
                {
                    ResolveAmbush(reg, c, t);
                    if (c.Status != "EnRoute") continue;    // convoy destroyed (Overrun)
                }
                if (c.LegLeft <= 1e-9)
                {
                    int legCount = c.Path != null ? c.Path.Length - 1 : 0;
                    if (legCount <= 0 || c.LegIdx >= legCount - 1)
                    {
                        ArriveConvoy(reg, c, t);
                        continue;
                    }
                    c.LegIdx++;
                    BeginLeg(reg, c);
                }
            }
            TrimConvoyHistory(reg);

            // 3. auto-supply pass every 20 sim-s (t mod 20 == 0)
            long periodTicks = (long)Math.Round(Balance.Regional.AUTO_SUPPLY_PERIOD / DT);
            if (periodTicks > 0 && tk % periodTicks == 0) RunAutoSupply(reg, t);
        }

        void TrimConvoyHistory(RegionState reg)
        {
            int finished = 0;
            for (int i = 0; i < reg.Convoys.Count; i++)
            {
                string s = reg.Convoys[i].Status;
                if (s != "Scheduled" && s != "EnRoute") finished++;
            }
            for (int i = 0; i < reg.Convoys.Count && finished > 8; )
            {
                string s = reg.Convoys[i].Status;
                if (s != "Scheduled" && s != "EnRoute") { reg.Convoys.RemoveAt(i); finished--; }
                else i++;
            }
        }

        double ComputeLegSecs(RegionState reg, ConvoyOrder c)
        {
            if (ConvoyIsAirlift(reg, c)) return Balance.Convoys.AIRLIFT_LEG_SECS;
            double leg = 0.0;
            if (c.Transports != null)
                for (int i = 0; i < c.Transports.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                    ConvoyUnitDef d = u != null ? Balance.Convoys.Get(u.Kind) : null;
                    if (d != null && d.SecsPerEdge > leg) leg = d.SecsPerEdge;
                }
            if (leg <= 0.0) leg = 45.0;
            return leg;
        }

        void DepartConvoy(RegionState reg, ConvoyOrder c)
        {
            c.Status = "EnRoute";
            c.LegIdx = 0;
            c.LegSecs = ComputeLegSecs(reg, c);
            c.LegLeft = c.LegSecs;
            c.AmbushRolled = false; c.AmbushResolved = false; c.AmbushResult = "";
            if (c.Transports != null)
                for (int i = 0; i < c.Transports.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                    if (u != null) { u.State = "EnRoute"; u.ConvoyId = c.Id; }
                }
            if (c.Escorts != null)
                for (int i = 0; i < c.Escorts.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Escorts[i]);
                    if (u != null) { u.State = "EnRoute"; u.ConvoyId = c.Id; }
                }
            BeginLeg(reg, c);
        }

        int EdgeOfLeg(RegionState reg, ConvoyOrder c, int legIdx)
        {
            if (c == null || c.Path == null || legIdx < 0 || legIdx + 1 >= c.Path.Length) return -1;
            int baseId = reg.Id * Ids.ZonesPerRegion;
            int a = c.Path[legIdx] - baseId, b = c.Path[legIdx + 1] - baseId;
            return EdgeBetween(a, b);
        }

        /// <summary>Leg entry: roll ambush r = region.rng.Next() &lt; p_edge (airlift: air p; night/fort/recon/deter mods).</summary>
        void BeginLeg(RegionState reg, ConvoyOrder c)
        {
            int edge = EdgeOfLeg(reg, c, c.LegIdx);
            bool airlift = ConvoyIsAirlift(reg, c);
            bool night = IsNightNow();
            double p = EdgeRiskForConvoy(reg, edge, airlift, night, c.Escorts, true);
            Rng rng = new Rng(reg.RngState);
            double r = rng.Next();
            reg.RngState = rng.StateU;
            c.AmbushRolled = r < p;
            c.AmbushResolved = false;
            c.AmbushResult = "";
            c.LegLeft = c.LegSecs;
            if (c.AmbushRolled && !_state.Meta.FirstAmbushLogged)
            {
                _state.Meta.FirstAmbushLogged = true;
                _state.Meta.NarrativeFlags[NF_FIRST_AMBUSH] = true;
                AddLog("red", "Directorate interdiction teams are hunting our convoys.", reg.HubZone >= 0 ? reg.HubZone : -1);
            }
        }

        void ReduceRogueCapacityDefence(double amt)
        {
            GlobeState g = _state.Globe;
            if (amt <= 0 || g.RogueCapacity <= 0) return;
            double before = g.RogueCapacity;
            g.RogueCapacity = Math.Max(0.0, before - amt);
            _state.Meta.Stats.CapacityReducedByDefence += before - g.RogueCapacity;
            if (g.RogueCapacity <= 0.0) g.Capitulated = true;
        }

        string ZoneNamesForEdge(RegionState reg, int edge, out ZoneState zoneA, out ZoneState zoneB)
        {
            zoneA = null; zoneB = null;
            if (reg == null || edge < 0 || edge >= Ids.EdgeCount) return "?";
            zoneA = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, Ids.EdgeA[edge])];
            zoneB = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, Ids.EdgeB[edge])];
            return zoneA.Name + "\u2013" + zoneB.Name;
        }

        /// <summary>Ambush resolution at 50 % of the leg (GDD 6.6 outcome table).</summary>
        void ResolveAmbush(RegionState reg, ConvoyOrder c, double t)
        {
            int edge = EdgeOfLeg(reg, c, c.LegIdx);
            bool airlift = ConvoyIsAirlift(reg, c);
            // night modifier is fixed by the leg-entry clock (derived from time - elapsed in leg)
            double entryT = t - (c.LegSecs - c.LegLeft);
            bool night = IsNightAt(entryT);
            double A = AmbushPowerCalc(reg, edge, airlift, night);
            int[] escorts = c.Escorts != null ? c.Escorts : new int[0];
            double E = EscortPowerCalc(reg, edge, escorts);
            bool usedAirCover = reg.AirCoverUntil > t && !RegionUnderBlackout(reg.Id);   // blackout: air cover unusable
            if (usedAirCover) reg.AirCoverUntil = 0.0;      // consumed by this ambush
            c.AmbushResolved = true;
            ZoneState za, zb;
            string edgeName = ZoneNamesForEdge(reg, edge, out za, out zb);
            double transit = (c.Path != null ? (c.Path.Length - 1) : 1) * c.LegSecs;
            double returnSecs = Balance.Regional.TRANSIT_RETURN_MULT * transit;

            if (E + 1e-9 >= A)
            {
                // Repelled: convoy survives, cargo intact; interdiction -4; Capacity -0.5; Stats.AmbushesRepelled++
                c.AmbushResult = "Repelled";
                reg.Interdiction = Num.Clamp(reg.Interdiction - 4.0, 0.0, Balance.INTERDICTION_CAP);
                ReduceRogueCapacityDefence(Balance.Regional.REPELLED_CAPACITY);
                _state.Meta.Stats.AmbushesRepelled++;
                AddLog("info", "Ambush repelled on " + edgeName + " (E " + Fmt1(E) + " vs A " + Fmt1(A) + ").", reg.HubZone >= 0 ? reg.HubZone : -1);
                return;
            }
            if (E + 1e-9 >= Balance.Regional.OUTCOME_COSTLY * A)
            {
                // Costly Repulse: each cargo key loses floor(amount*0.25); escorts lose 30 % max HP (survive >= 1 HP)
                c.AmbushResult = "Costly";
                double goodsLost = 0.0;
                if (c.Cargo != null)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        if (c.Cargo[k] <= 0) continue;
                        double lost = Math.Floor(c.Cargo[k] * Balance.Regional.COSTLY_CARGO_LOSS);
                        if (lost <= 0) continue;
                        c.Cargo[k] -= lost;
                        if (k < Balance.GOODS_COUNT) goodsLost += lost;
                    }
                }
                c.TotalCargo = TotalCargo8(c.Cargo);
                _state.Meta.Stats.CargoLost += goodsLost;
                for (int i = 0; i < escorts.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, escorts[i]);
                    if (u == null) continue;
                    u.Hp = Math.Max(1.0, u.Hp - Balance.Regional.COSTLY_ESCORT_HP_LOSS * u.HpMax);
                }
                reg.Interdiction = Num.Clamp(reg.Interdiction - 1.0, 0.0, Balance.INTERDICTION_CAP);
                _state.Meta.Stats.AmbushesCostly++;
                AddLog("warn", "Costly repulse on " + edgeName + ": cargo reduced 25 %.", reg.HubZone >= 0 ? reg.HubZone : -1);
                return;
            }
            // Overrun: convoy destroyed; all cargo lost; transports lost; escorts lost if E < 0.3A else survive at 25 % HP
            c.AmbushResult = "Overrun";
            double cargoLost = GoodsCargo7(c.Cargo);
            if (c.Cargo != null) for (int k = 0; k < 8; k++) c.Cargo[k] = 0.0;
            c.TotalCargo = 0.0;
            _state.Meta.Stats.CargoLost += cargoLost;
            _state.Globe.LostToday += cargoLost;
            // transports lost (removed from the motor pool)
            if (c.Transports != null)
                for (int i = 0; i < c.Transports.Length; i++) RemoveConvoyUnit(reg, c.Transports[i]);
            bool escortsLost = E + 1e-9 < Balance.Regional.OUTCOME_OVERRUN_ESCORT * A;
            if (escorts != null)
            {
                for (int i = 0; i < escorts.Length; i++)
                {
                    if (escortsLost) { RemoveConvoyUnit(reg, escorts[i]); continue; }
                    ConvoyUnitState u = FindConvoyUnit(reg, escorts[i]);
                    if (u == null) continue;
                    u.Hp = Math.Max(1.0, Balance.Regional.OVERRUN_ESCORT_HP_FRAC * u.HpMax);
                    u.State = "Returning"; u.ReturnLeft = returnSecs; u.ConvoyId = -1;
                }
            }
            reg.Interdiction = Num.Clamp(reg.Interdiction + Balance.Regional.OVERRUN_INT, 0.0, Balance.INTERDICTION_CAP);
            if (za != null && za.State != "Locked") AddStability(za, Balance.STAB_CONVOY_OVERRUN);
            if (zb != null && zb.State != "Locked") AddStability(zb, Balance.STAB_CONVOY_OVERRUN);
            _state.Meta.Stats.ConvoysLost++;
            _state.Meta.Stats.AmbushesOverrun++;
            c.Status = "Lost";
            AddLog("red", "Convoy lost on " + edgeName + " corridor.", reg.HubZone >= 0 ? reg.HubZone : -1);
        }

        void RemoveConvoyUnit(RegionState reg, int unitId)
        {
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
                if (reg.ConvoyUnits[i].Id == unitId) { reg.ConvoyUnits.RemoveAt(i); return; }
        }

        /// <summary>Arrival at destination: deposit cargo (overflow lost), delivered_today (zone + globe), stats, Returning units.</summary>
        void ArriveConvoy(RegionState reg, ConvoyOrder c, double t)
        {
            ZoneState dest = (c.Dest >= 0 && c.Dest < _state.Zones.Count) ? _state.Zones[c.Dest] : null;
            double goodsDelivered = GoodsCargo7(c.Cargo);
            if (dest != null)
            {
                double goodsCap, persCap; CapOf(dest, out goodsCap, out persCap);
                if (c.Cargo != null)
                    for (int k = 0; k < 8; k++) if (c.Cargo[k] > 0) DepositStock(dest, k, c.Cargo[k], goodsCap, persCap);
                FlushOverflow(dest, goodsCap, persCap);
                dest.DeliveredToday += goodsDelivered;
            }
            _state.Globe.DeliveredToday += goodsDelivered;
            _state.Meta.Stats.Delivered += goodsDelivered;
            _state.Meta.Stats.ConvoysArrived++;
            c.Status = "Done";
            double transit = (c.Path != null ? (c.Path.Length - 1) : 1) * c.LegSecs;
            double returnSecs = Balance.Regional.TRANSIT_RETURN_MULT * transit;
            if (c.Transports != null)
                for (int i = 0; i < c.Transports.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Transports[i]);
                    if (u != null) { u.State = "Returning"; u.ReturnLeft = returnSecs; u.ConvoyId = -1; }
                }
            if (c.Escorts != null)
                for (int i = 0; i < c.Escorts.Length; i++)
                {
                    ConvoyUnitState u = FindConvoyUnit(reg, c.Escorts[i]);
                    if (u != null) { u.State = "Returning"; u.ReturnLeft = returnSecs; u.ConvoyId = -1; }
                }
            AddLog("info", "Convoy arrived at " + (dest != null ? dest.Name : c.Dest.ToString()) + ": +" + CargoListText(c.Cargo) + ".", dest != null ? dest.Id : -1);
        }

        // ------------------------------------------------------------------ Auto-supply (GDD 6.5)
        internal double AutoSupplyTarget(ZoneState z, int k)
        {
            switch (k)
            {
                case 0:
                    {
                        double need = Balance.NEED_FOOD_PER_PERS * PersonnelOf(z) + Balance.NEED_FOOD_PER_POP * z.Pop;
                        return Math.Max(Balance.Regional.AUTO_SUPPLY_FOOD_MIN, Math.Ceiling(Balance.Regional.AUTO_SUPPLY_DAYS * need));
                    }
                case 1:
                    {
                        double need = Balance.NEED_WATER_PER_PERS * PersonnelOf(z) + Balance.NEED_WATER_PER_POP * z.Pop
                            * (HasTech("water_purification") ? Balance.WATER_PURIFY_NEED_MULT : 1.0);
                        return Math.Max(Balance.Regional.AUTO_SUPPLY_WATER_MIN, Math.Ceiling(Balance.Regional.AUTO_SUPPLY_DAYS * need));
                    }
                case 5:
                    return Math.Ceiling(Balance.Regional.AUTO_SUPPLY_AMMO_GP_MULT * GpPreOf(z) * Balance.Regional.AUTO_SUPPLY_AMMO_DAYS + Balance.Regional.AUTO_SUPPLY_AMMO_FLAT);
                case 2: return Balance.Regional.AUTO_SUPPLY_MED;
                case 4: return Balance.Regional.AUTO_SUPPLY_FUEL;
                case 3: return Balance.Regional.AUTO_SUPPLY_MATS;
                case 6: return Balance.Regional.AUTO_SUPPLY_PARTS;
            }
            return 0.0;
        }

        ConvoyUnitState ChooseAutoTransport(RegionState reg, double deficit, out double cap)
        {
            cap = 0.0;
            ConvoyUnitState truck = null, heavy = null;
            double capTruck = 0.0, capHeavy = 0.0;
            ConvoyUnitDef dt = Balance.Convoys.Get("truck"), dh = Balance.Convoys.Get("heavy_truck");
            if (dt != null) capTruck = dt.Cargo;
            if (dh != null) capHeavy = dh.Cargo;
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
            {
                ConvoyUnitState u = reg.ConvoyUnits[i];
                if (u.State != "Idle") continue;
                if (u.Kind == "truck" && truck == null) truck = u;
                else if (u.Kind == "heavy_truck" && heavy == null) heavy = u;
            }
            bool truckFits = truck != null && capTruck + 1e-9 >= deficit;
            bool heavyFits = heavy != null && capHeavy + 1e-9 >= deficit;
            // smallest capacity >= deficit (prefer truck when deficit <= 40, else heavy_truck)
            if (deficit <= Balance.Regional.AUTO_SUPPLY_TRUCK_MAX + 1e-9)
            {
                if (truckFits) { cap = capTruck; return truck; }
                if (heavyFits) { cap = capHeavy; return heavy; }
            }
            else
            {
                if (heavyFits) { cap = capHeavy; return heavy; }
                if (truckFits) { cap = capTruck; return truck; }
            }
            // none >= deficit: the largest idle road transport with capacity >= 12
            if (heavy != null && capHeavy + 1e-9 >= Balance.Regional.AUTO_SUPPLY_MIN_CARGO) { cap = capHeavy; return heavy; }
            if (truck != null && capTruck + 1e-9 >= Balance.Regional.AUTO_SUPPLY_MIN_CARGO) { cap = capTruck; return truck; }
            return null;
        }

        int[] ChooseAutoEscorts(RegionState reg, int[] pathGlobal, double totalP)
        {
            if (totalP + 1e-9 < Balance.Regional.AUTO_SUPPLY_ESCORT_RISK_MIN) return new int[0];
            List<int> idle = new List<int>();
            for (int i = 0; i < reg.ConvoyUnits.Count; i++)
            {
                ConvoyUnitState u = reg.ConvoyUnits[i];
                if (u.State == "Idle" && u.Kind == "escort_apc") idle.Add(u.Id);
            }
            int maxM = Math.Min(Balance.Regional.AUTO_SUPPLY_ESCORT_MAX, idle.Count);
            if (maxM <= 0) return new int[0];
            bool night = IsNightNow();
            int edges = pathGlobal.Length - 1;
            int[] edgeIds = new int[edges];
            int baseId = reg.Id * Ids.ZonesPerRegion;
            for (int i = 0; i < edges; i++) edgeIds[i] = EdgeBetween(pathGlobal[i] - baseId, pathGlobal[i + 1] - baseId);
            int chosen = 0;
            for (int m = 1; m <= maxM && chosen == 0; m++)
            {
                bool allOk = true;
                for (int i = 0; i < edges; i++)
                {
                    double a = AmbushPowerCalc(reg, edgeIds[i], false, night);
                    double e = EscortPowerStaticCount(reg, edgeIds[i], m);
                    if (e + 1e-9 < a) { allOk = false; break; }
                }
                if (allOk) chosen = m;
            }
            if (chosen == 0)
            {
                // near-sufficient escorts: E_static >= 0.9 * A_est (E_static excludes recon/air cover)
                double aMax = 0.0, eMin = double.MaxValue;
                for (int i = 0; i < edges; i++)
                {
                    double a = AmbushPowerCalc(reg, edgeIds[i], false, night);
                    double e = EscortPowerStaticCount(reg, edgeIds[i], maxM);
                    if (a > aMax) aMax = a;
                    if (e < eMin) eMin = e;
                }
                if (eMin + 1e-9 >= Balance.Regional.AUTO_SUPPLY_ESCORT_RATIO * aMax) chosen = maxM;
            }
            if (chosen <= 0) return new int[0];
            int[] res = new int[chosen];
            for (int i = 0; i < chosen; i++) res[i] = idle[i];
            return res;
        }

        /// <summary>Auto-supply pass: every 20 sim-s per combined region; max 2 dispatches per pass.</summary>
        internal void RunAutoSupply(RegionState reg, double t)
        {
            if (reg == null || !reg.Combined) return;
            if (RegionAutoSupplyPaused(reg)) return;               // blackout or country auto_logistics_paused (GDD 7.4)
            if (reg.AutoPausedUntil > t + 1e-9) return;          // paused / region blackout hook
            ZoneState hub = HubZoneOf(reg);
            if (hub == null) return;
            int[] keyOrder = new int[] { 0, 1, 5, 2, 4, 3, 6 };   // food, water, ammo, med, fuel, mats, parts
            int dispatched = 0;
            for (int zslot = 0; zslot < Ids.ZonesPerRegion && dispatched < Balance.Regional.AUTO_SUPPLY_MAX_DISPATCH; zslot++)
            {
                ZoneState dest = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, zslot)];
                if (!(dest.State == "Secured" || dest.State == "Contested")) continue;
                if (!dest.AutoSupply) continue;
                for (int ki = 0; ki < keyOrder.Length && dispatched < Balance.Regional.AUTO_SUPPLY_MAX_DISPATCH; ki++)
                {
                    int k = keyOrder[ki];
                    double target = AutoSupplyTarget(dest, k);
                    double deficit = target - dest.Stock[k];
                    if (deficit <= 1e-9) continue;
                    double needSurplus = Math.Max(deficit, Balance.Regional.AUTO_SUPPLY_MIN_DEFICIT);
                    ZoneState src = null; double surplus = 0.0;
                    // source: hub if hub.stock[k] - 25 >= max(deficit, 12)
                    if (hub.Id != dest.Id)
                    {
                        double hs = hub.Stock[k] - Balance.Regional.AUTO_SUPPLY_RESERVE;
                        if (hs + 1e-9 >= needSurplus) { src = hub; surplus = hs; }
                    }
                    // else the other Secured zone (lowest index) with stock[k] - target[k] - 25 >= max(deficit, 12)
                    if (src == null)
                    {
                        for (int s = 0; s < Ids.ZonesPerRegion; s++)
                        {
                            if (s == zslot) continue;
                            ZoneState cand = _state.Zones[Ids.ZoneIdOfRegionSlot(reg.Id, s)];
                            if (cand.State != "Secured") continue;
                            double ct = AutoSupplyTarget(cand, k);
                            double cs = cand.Stock[k] - ct - Balance.Regional.AUTO_SUPPLY_RESERVE;
                            if (cs + 1e-9 >= needSurplus) { src = cand; surplus = cs; break; }
                        }
                    }
                    if (src == null) continue;
                    double cap;
                    ConvoyUnitState tr = ChooseAutoTransport(reg, deficit, out cap);
                    if (tr == null) continue;
                    double amt = Math.Min(deficit, Math.Min(cap, surplus));
                    if (amt <= 1e-9) continue;
                    int srcSlot = Ids.ZoneZ(src.Id);
                    int[] pathSlots = AutoRouteSlots(reg, srcSlot, zslot, false, null);
                    if (pathSlots == null || pathSlots.Length < 2) continue;
                    int[] pathGlobal = new int[pathSlots.Length];
                    for (int i = 0; i < pathSlots.Length; i++) pathGlobal[i] = Ids.ZoneIdOfRegionSlot(reg.Id, pathSlots[i]);
                    bool night = IsNightNow();
                    int edges = pathGlobal.Length - 1;
                    int baseId = reg.Id * Ids.ZonesPerRegion;
                    double totalP = 0.0;
                    for (int i = 0; i < edges; i++)
                    {
                        int e = EdgeBetween(pathGlobal[i] - baseId, pathGlobal[i + 1] - baseId);
                        totalP += EdgeRiskForConvoy(reg, e, false, night, null, true);
                    }
                    int[] escorts = ChooseAutoEscorts(reg, pathGlobal, totalP);
                    double riskP = 0.0;
                    for (int i = 0; i < edges; i++)
                    {
                        int e = EdgeBetween(pathGlobal[i] - baseId, pathGlobal[i + 1] - baseId);
                        riskP += EdgeRiskForConvoy(reg, e, false, night, escorts, true);
                    }
                    ConvoyRequest req = new ConvoyRequest();
                    req.RegionId = reg.Id;
                    req.Origin = src.Id;
                    req.Dest = dest.Id;
                    req.Path = pathGlobal;
                    req.AutoRoute = false;
                    req.Cargo = new double[8];
                    req.Cargo[k] = amt;
                    req.TransportIds = new int[] { tr.Id };
                    req.EscortIds = escorts;
                    req.DepartAt = t;
                    int cid; string err;
                    // GDD 7.3: under order_spoof an auto-supply dispatch is unverified: roll cyber.Next() on the
                    // country stream; < 0.5 -> spoofed: cargo & fuel lost, no convoy, OrdersSpoofed++, interdiction +4.
                    if (!HasTech("signal_corps") && CountryUnderOrderSpoof(Ids.CountryOfZone(src.Id)))
                    {
                        ConvoyEval sev = EvalConvoyRequest(req);
                        if (sev.Errors.Count > 0) continue;
                        CountryState co = _state.Countries[Ids.CountryOfZone(src.Id)];
                        Rng cyber = OpenCyber(co);
                        double spoofRoll = cyber.Next();     // tag: cyber.spoof_auto
                        CloseCyber(co, cyber);
                        if (spoofRoll < Balance.Cyber.SPOOF_CHANCE)
                        {
                            double totalLost = GoodsCargo7(sev.Cargo);
                            for (int kk = 0; kk < 8; kk++) if (sev.Cargo[kk] > 0) sev.OriginZone.Stock[kk] = Math.Max(0.0, sev.OriginZone.Stock[kk] - sev.Cargo[kk]);
                            sev.OriginZone.Stock[T.FUEL] = Math.Max(0.0, sev.OriginZone.Stock[T.FUEL] - sev.Fuel);
                            _state.Meta.Stats.OrdersSpoofed++;
                            _state.Meta.Stats.CargoLost += totalLost;
                            _state.Globe.LostToday += totalLost;
                            reg.Interdiction = Num.Clamp(reg.Interdiction + Balance.Cyber.SPOOF_AUTO_INTERDICTION, 0.0, Balance.INTERDICTION_CAP);
                            AddLog("red", string.Format(Balance.Refusals.OrderSpoofedFmt, CargoListText(sev.Cargo)), dest.Id);
                            dispatched++;
                            continue;
                        }
                    }
                    if (!TryDispatchConvoy(req, true, out cid, out err)) continue;
                    dispatched++;
                    AddLog("info", "Auto-supply: " + src.Name + " \u2192 " + dest.Name + " " + Balance.RESOURCE_KEYS[k] + " " + Fmt1(amt) + " (risk " + RiskPercentText(riskP) + "%).", dest.Id);
                }
            }
        }
    }
}

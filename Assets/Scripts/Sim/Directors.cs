using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // Local RaidDirector (GDD 5.6, TECH_SPEC 4.6 / C15). RegionalInterdiction, CyberDirector and GlobalRogueOps
    // arrive with R10/R11/R12; their query surfaces live in Queries.cs.
    public partial class RecoverySim
    {
        /// <summary>Raid cadence: clamp(200 - 4*P, 85, 200).</summary>
        internal double RaidInterval(ZoneState z)
        {
            double P = ThreatPressureP(z);
            return Num.Clamp(T.RAID_INTERVAL_BASE - T.RAID_INTERVAL_P * P, T.RAID_INTERVAL_MIN, T.RAID_INTERVAL_MAX);
        }

        /// <summary>Wave budget for an upcoming wave: B = clamp(1 + floor(0.25P) + floor(Threat/20), 1, 14); assault rule; column cap.</summary>
        internal int RaidBudgets(ZoneState z, int waveNumber, out bool assault, out int columnCap, out double P)
        {
            P = ThreatPressureP(z);
            double b = T.WAVE_B_BASE + Math.Floor(T.WAVE_B_P * P) + Math.Floor(z.Threat / 20.0);
            b = Num.Clamp(b, 1.0, T.WAVE_B_CAP);
            assault = ((waveNumber % T.ASSAULT_EVERY == 0) && waveNumber >= T.ASSAULT_EVERY) || z.Threat >= T.ASSAULT_THREAT;
            if (assault)
            {
                b = Math.Min(T.WAVE_ASSAULT_CAP, Math.Floor(T.WAVE_ASSAULT_MOD * b));
                columnCap = T.COLUMN_CAP_ASSAULT;
            }
            else
            {
                columnCap = (z.Threat >= T.COLUMN_THREAT && b >= T.COLUMN_B_MIN) ? T.COLUMN_CAP_NORMAL : 0;
            }
            return (int)b;
        }

        /// <summary>
        /// Plans the next wave (drawn via zone.raid: composition loop then gate) and stores it in
        /// Raid.PlannedBudget / PlannedGate / PlannedComp so Comms/drone telegraphs can read it.
        /// Tags: raid.compose.&lt;wave&gt;.&lt;iter&gt;, raid.gate.
        /// </summary>
        void EnsureWavePlan(ZoneState z)
        {
            if (z.Raid.PlannedComp != null && z.Raid.PlannedComp.Length > 0) return;
            int upcoming = z.Raid.WaveCount + 1;
            bool assault; int columnCap; double P;
            int b = RaidBudgets(z, upcoming, out assault, out columnCap, out P);
            int plannedB = b;   // "<planned B> strength" for the Comms telegraph (GDD 5.6)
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
                double roll = rng.Next();   // tag: raid.compose.<wave>.<iter>
                int pick = (int)Math.Floor(roll * total);
                if (pick < wColumn) { countColumn++; b -= costColumn; }
                else if (pick < wColumn + wTech) { countTech++; b -= costTech; }
                else if (pick < wColumn + wTech + wSapper) { countSapper++; b -= costSapper; }
                else { countSquad++; b -= costSquad; }
                alivePlanned++;
            }
            int gate = (int)Math.Floor(rng.Next() * 4.0);     // tag: raid.gate
            if (gate < 0) gate = 0;
            if (gate > 3) gate = 3;
            CloseRaid(z, rng);

            z.Raid.PlannedGate = gate;
            z.Raid.PlannedComp = ComposeString(countColumn, countTech, countSapper, countSquad);
            z.Raid.PlannedBudget = plannedB;   // planned wave budget B (after assault modifier) for "~<B> strength"
            if (z.Raid.PlannedComp.Length == 0) z.Raid.PlannedComp = "0 squad";
        }

        static string ComposeString(int column, int technical, int sapper, int squad)
        {
            // Order: column, technical, sapper, squad; omit zero counts (C15)
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (column > 0) sb.Append(column).Append(" column");
            if (technical > 0) { if (sb.Length > 0) sb.Append(", "); sb.Append(technical).Append(" technical"); }
            if (sapper > 0) { if (sb.Length > 0) sb.Append(", "); sb.Append(sapper).Append(" sapper"); }
            if (squad > 0) { if (sb.Length > 0) sb.Append(", "); sb.Append(squad).Append(" squad"); }
            return sb.ToString();
        }

        /// <summary>Raid director per-tick (GDD 5.6): timer countdown; wave spawn at &lt;= 0; timer = interval.</summary>
        void RaidDirectorTick(ZoneState z, double t)
        {
            RaidState r = z.Raid;
            if (_state.Globe.RogueCapacity <= 0.0) return;   // C13: capitulated -> no new waves
            EnsureWavePlan(z);
            r.Timer -= DT;
            if (r.Timer <= 0)
            {
                SpawnPlannedWave(z, t);
                r.Timer = RaidInterval(z);
            }
        }

        void SpawnPlannedWave(ZoneState z, double t)
        {
            RaidState r = z.Raid;
            if (r.PlannedComp == null || r.PlannedComp.Length == 0) EnsureWavePlan(z);
            int gate = Num.ClampInt(r.PlannedGate, 0, 3);
            // Spawn positions: C15 - nearest walkable tile to the gate anchor (rings 0..8, dy then dx).
            WorldData w = GetWorld(z.Id);
            double sx, sy;
            GateSpawnPoint(z, w, gate, out sx, out sy);
            string comp = r.PlannedComp;
            // Parse plan counts from the composition string we generated (deterministic, no extra state)
            int nCol = CountInComp(comp, "column"), nTech = CountInComp(comp, "technical"), nSap = CountInComp(comp, "sapper"), nSq = CountInComp(comp, "squad");
            r.WaveCount += 1;
            int wave = r.WaveCount;
            int spawned = 0;
            for (int i = 0; i < nCol; i++) { SpawnRaider(z, "column", wave, sx, sy); spawned++; }
            for (int i = 0; i < nTech; i++) { SpawnRaider(z, "technical", wave, sx, sy); spawned++; }
            for (int i = 0; i < nSap; i++) { SpawnRaider(z, "sapper", wave, sx, sy); spawned++; }
            for (int i = 0; i < nSq; i++) { SpawnRaider(z, "squad", wave, sx, sy); spawned++; }
            r.WaveAlive = spawned;
            r.LastWaveEscapes = 0;
            AddLog("red", "RAID INCOMING: wave " + wave + " \u2014 " + comp + " from the " + GateNames[gate] + " gate.", z.Id);
            if (!_state.Meta.FirstRaidLogged)
            {
                _state.Meta.FirstRaidLogged = true;
                _state.Meta.NarrativeFlags[NF_FIRST_RAID] = true;
                AddLog("red", "Directorate proxies probing the Quarter \u2014 hold the line.", z.Id);
            }
            // Clear the plan; the next wave is planned on the next director tick. PlannedBudget keeps the
            // planned wave budget B for display; PlannedGate stays readable.
            r.PlannedComp = "";
            z.Raid.PlannedGate = gate;
        }

        static int CountInComp(string comp, string word)
        {
            if (string.IsNullOrEmpty(comp)) return 0;
            string suffix = " " + word;
            int idx = comp.IndexOf(suffix, StringComparison.Ordinal);
            if (idx < 0) return 0;
            // walk back to the number start
            int end = idx;
            int start = end;
            while (start > 0 && comp[start - 1] != ' ' && comp[start - 1] != ',') start--;
            string num = comp.Substring(start, end - start);
            int n;
            if (int.TryParse(num, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) return n;
            return 0;
        }

        void SpawnRaider(ZoneState z, string kind, int wave, double sx, double sy)
        {
            RaiderDef rd = T.Raider(kind);
            RaiderState ra = new RaiderState();
            ra.Id = z.Raid.NextRaiderId++;
            ra.Kind = kind;
            ra.X = sx; ra.Y = sy;
            ra.Hp = rd.Hp; ra.HpMax = rd.Hp;
            ra.Cargo = new double[8];
            ra.Goal = "approach"; ra.TargetId = -1; ra.GoalX = sx; ra.GoalY = sy;
            ra.WorkLeft = 0; ra.Cooldown = 0; ra.Fuse = 0; ra.SiphonSecs = 0; ra.RepathLeft = 0;
            ra.Wave = wave;
            z.Raiders.Add(ra);
        }

        /// <summary>Nearest walkable tile to the gate anchor: rings 0..8 around the gate tile, dy then dx ascending, tie lowest index (C15).</summary>
        internal void GateSpawnPoint(ZoneState z, WorldData w, int gateIdx, out double sx, out double sy)
        {
            int gx = 48, gy = 48;
            if (w != null && w.Layout != null && w.Layout.GateX != null && gateIdx >= 0 && gateIdx < w.Layout.GateX.Length)
            {
                gx = w.Layout.GateX[gateIdx]; gy = w.Layout.GateY[gateIdx];
            }
            int bestTx = -1, bestTy = -1;
            bool found = false;
            for (int ring = 0; ring <= 8 && !found; ring++)
            {
                for (int dy = -ring; dy <= ring && !found; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int tx = gx + dx, ty = gy + dy;
                        if (!IsWalkableTileIn(w, z, tx, ty)) continue;
                        int cand = ty * T.MAP + tx;
                        if (!found || cand < bestTy * T.MAP + bestTx) { bestTx = tx; bestTy = ty; found = true; }
                    }
                }
            }
            if (!found) { sx = gx + 0.5; sy = gy + 0.5; return; }
            sx = bestTx + 0.5; sy = bestTy + 0.5;
        }
    }
}

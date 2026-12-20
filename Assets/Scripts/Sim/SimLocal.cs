using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // Local Direct-zone tick (TECH_SPEC 4.3 step 3): units (tasks, movement, work, auto-fire, healing),
    // raiders (AI, movement, siphon, sapper, combat, retreat/escape), towers, building timers,
    // auto-haul pass, auto-builder pass, dead removal, wave end.
    public partial class RecoverySim
    {
        // ------------------------------------------------------------------ Geometry helpers
        internal static double Dist(double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1, dy = y2 - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        internal static double DistToFootprint(double x, double y, int tx, int ty)
        {
            // distance from point to the 2x2 footprint rectangle [tx, tx+2] x [ty, ty+2]
            double cx = x < tx ? tx : (x > tx + 2.0 ? tx + 2.0 : x);
            double cy = y < ty ? ty : (y > ty + 2.0 ? ty + 2.0 : y);
            return Dist(x, y, cx, cy);
        }

        internal static bool IsWalkableTileIn(WorldData w, ZoneState z, int tx, int ty)
        {
            if (w == null) return false;
            if (tx < 0 || ty < 0 || tx >= T.MAP || ty >= T.MAP) return false;
            if (w.TerrainAt(tx, ty) == (int)TerrainKind.Water) return false;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Destroyed) continue;
                if (tx >= b.Tx && tx <= b.Tx + 1 && ty >= b.Ty && ty <= b.Ty + 1) return false;
            }
            return true;
        }

        internal bool IsWalkableTile(ZoneState z, int tx, int ty)
        {
            return IsWalkableTileIn(GetWorld(z.Id), z, tx, ty);
        }

        internal bool IsWalkablePos(ZoneState z, double x, double y)
        {
            WorldData w = GetWorld(z.Id);
            int tx = (int)Math.Floor(x), ty = (int)Math.Floor(y);
            if (tx < 0 || ty < 0 || tx >= T.MAP || ty >= T.MAP) return false;
            return IsWalkableTileIn(w, z, tx, ty);
        }

        internal bool NearestWalkableTile(ZoneState z, int gx, int gy, int maxRing, out int tx, out int ty)
        {
            WorldData w = GetWorld(z.Id);
            for (int ring = 0; ring <= maxRing; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int x = gx + dx, y = gy + dy;
                        if (!IsWalkableTileIn(w, z, x, y)) continue;
                        tx = x; ty = y;
                        return true;
                    }
                }
            }
            tx = gx; ty = gy;
            return false;
        }

        /// <summary>Snap a point to the nearest walkable tile centre (rings 0..8, dy then dx ascending).</summary>
        internal void SnapToWalkable(ZoneState z, double x, double y, out double sx, out double sy)
        {
            if (x < 0.5) x = 0.5; if (x > 95.5) x = 95.5;
            if (y < 0.5) y = 0.5; if (y > 95.5) y = 95.5;
            int tx, ty;
            if (NearestWalkableTile(z, (int)Math.Floor(x), (int)Math.Floor(y), 8, out tx, out ty))
            {
                sx = tx + 0.5; sy = ty + 0.5;
            }
            else { sx = x; sy = y; }
        }

        // ------------------------------------------------------------------ BFS path + string-pull (GDD 2.3)
        internal int[] FindPath(ZoneState z, int sx, int sy, int gx, int gy)
        {
            WorldData w = GetWorld(z.Id);
            if (sx < 0 || sy < 0 || sx >= T.MAP || sy >= T.MAP) return null;
            if (sx == gx && sy == gy) return new int[] { gy * T.MAP + gx };
            if (!IsWalkableTileIn(w, z, gx, gy))
            {
                int ntx, nty;
                if (!NearestWalkableTile(z, gx, gy, 8, out ntx, out nty)) return null;
                gx = ntx; gy = nty;
                if (sx == gx && sy == gy) return new int[] { gy * T.MAP + gx };
            }
            int[] prev = new int[T.MAP * T.MAP];
            for (int i = 0; i < prev.Length; i++) prev[i] = -1;
            int[] queue = new int[T.MAP * T.MAP];
            int qh = 0, qt = 0;
            int start = sy * T.MAP + sx, goal = gy * T.MAP + gx;
            prev[start] = start; queue[qt++] = start;
            int[] ddx = new int[] { 1, 0, -1, 0 };
            int[] ddy = new int[] { 0, 1, 0, -1 };
            while (qh < qt)
            {
                int cur = queue[qh++];
                if (cur == goal) break;
                int cx = cur % T.MAP, cy = cur / T.MAP;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + ddx[k], ny = cy + ddy[k];
                    if (!IsWalkableTileIn(w, z, nx, ny)) continue;
                    int ni = ny * T.MAP + nx;
                    if (prev[ni] != -1) continue;
                    prev[ni] = cur;
                    queue[qt++] = ni;
                }
            }
            if (prev[goal] == -1) return null;
            List<int> rev = new List<int>();
            int p = goal;
            while (p != start) { rev.Add(p); p = prev[p]; }
            rev.Add(start);
            rev.Reverse();
            // string-pull: greedy line-of-sight waypoints on tile centres
            List<int> smooth = new List<int>();
            int si = 0;
            smooth.Add(rev[0]);
            while (si < rev.Count - 1)
            {
                int j = rev.Count - 1;
                while (j > si + 1 && !LineWalkable(w, z, rev[si], rev[j])) j--;
                smooth.Add(rev[j]);
                si = j;
            }
            return smooth.ToArray();
        }

        static bool LineWalkable(WorldData w, ZoneState z, int tileA, int tileB)
        {
            double ax = (tileA % T.MAP) + 0.5, ay = (tileA / T.MAP) + 0.5;
            double bx = (tileB % T.MAP) + 0.5, by = (tileB / T.MAP) + 0.5;
            double dist = Dist(ax, ay, bx, by);
            int steps = (int)Math.Ceiling(dist * 4.0);
            if (steps < 1) steps = 1;
            for (int s = 0; s <= steps; s++)
            {
                double tt = (double)s / steps;
                int tx = (int)Math.Floor(ax + (bx - ax) * tt);
                int ty = (int)Math.Floor(ay + (by - ay) * tt);
                if (!IsWalkableTileIn(w, z, tx, ty)) return false;
            }
            return true;
        }

        bool LineWalkablePos(ZoneState z, double ax, double ay, double bx, double by)
        {
            int atx = (int)Math.Floor(ax), aty = (int)Math.Floor(ay);
            int btx = (int)Math.Floor(bx), bty = (int)Math.Floor(by);
            WorldData w = GetWorld(z.Id);
            double dist = Dist(ax, ay, bx, by);
            int steps = (int)Math.Ceiling(dist * 4.0);
            if (steps < 1) steps = 1;
            for (int s = 0; s <= steps; s++)
            {
                double tt = (double)s / steps;
                int tx = (int)Math.Floor(ax + (bx - ax) * tt);
                int ty = (int)Math.Floor(ay + (by - ay) * tt);
                if (!IsWalkableTileIn(w, z, tx, ty)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ Generic actor movement (path-follow with slide + sidestep)
        internal void MoveActorToward(ZoneState z, bool flying, int actorId,
            ref double x, ref double y, ref int[] path, ref int pathIdx, ref double repathLeft,
            ref bool hasLast, ref double lastX, ref double lastY, ref double stuckTime, ref double sideTime, ref double sideDir,
            double gx, double gy, double speed, double dt)
        {
            if (speed <= 0) return;
            if (gx < 0.5) gx = 0.5; if (gx > 95.5) gx = 95.5;
            if (gy < 0.5) gy = 0.5; if (gy > 95.5) gy = 95.5;
            if (!flying)
            {
                repathLeft -= dt;
                bool need = path == null || pathIdx >= path.Length || repathLeft <= 0 || !hasLast
                    || Math.Abs(lastX - gx) > 1.0 || Math.Abs(lastY - gy) > 1.0;
                if (need)
                {
                    double dGoal = Dist(x, y, gx, gy);
                    if (dGoal <= 1.6 && LineWalkablePos(z, x, y, gx, gy))
                    {
                        path = null; pathIdx = 0;
                    }
                    else
                    {
                        int[] np = FindPath(z, (int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(gx), (int)Math.Floor(gy));
                        path = np; pathIdx = (np != null && np.Length > 1) ? 1 : 0;
                    }
                    repathLeft = 0.75;
                    lastX = gx; lastY = gy; hasLast = true;
                }
            }
            double wx = gx, wy = gy;
            if (!flying && path != null && pathIdx < path.Length)
            {
                int ti = path[pathIdx];
                wx = (ti % T.MAP) + 0.5; wy = (ti / T.MAP) + 0.5;
                int guard = 0;
                while (Dist(x, y, wx, wy) <= 0.12 && pathIdx < path.Length - 1 && guard < 64)
                {
                    guard++;
                    pathIdx++;
                    ti = path[pathIdx];
                    wx = (ti % T.MAP) + 0.5; wy = (ti / T.MAP) + 0.5;
                }
            }
            double dx = wx - x, dy = wy - y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist <= 1e-9) return;
            double step = speed * dt;
            double nx = x + dx / dist * step, ny = y + dy / dist * step;
            if (flying)
            {
                x = nx; y = ny;
                if (x < 0.5) x = 0.5; if (x > 95.5) x = 95.5;
                if (y < 0.5) y = 0.5; if (y > 95.5) y = 95.5;
                return;
            }
            if (IsWalkablePos(z, nx, ny)) { x = nx; y = ny; stuckTime = 0; }
            else if (IsWalkablePos(z, nx, y)) { x = nx; stuckTime = 0; }
            else if (IsWalkablePos(z, x, ny)) { y = ny; stuckTime = 0; }
            else
            {
                stuckTime += dt;
                if (stuckTime > T.UNIT_STUCK_LIMIT) { sideTime = T.UNIT_SIDESTEP_SECS; sideDir = (actorId % 2 == 0) ? 1.0 : -1.0; stuckTime = 0; repathLeft = 0; }
            }
            if (sideTime > 0)
            {
                sideTime -= dt;
                double px = -dy / dist * sideDir, py = dx / dist * sideDir;
                double sx2 = x + px * step, sy2 = y + py * step;
                if (IsWalkablePos(z, sx2, sy2)) { x = sx2; y = sy2; }
            }
        }

        void MoveUnitToward(ZoneState z, UnitState u, UnitDef def, double gx, double gy, double speed, double dt)
        {
            MoveActorToward(z, def.Flying, u.Id, ref u.X, ref u.Y, ref u.Path, ref u.PathIdx, ref u.RepathLeft,
                ref u.HasLastPath, ref u.LastPathX, ref u.LastPathY, ref u.StuckTime, ref u.SideTime, ref u.SideDir, gx, gy, speed, dt);
        }

        void MoveRaiderToward(ZoneState z, RaiderState r, double gx, double gy, double speed, double dt)
        {
            MoveActorToward(z, false, r.Id, ref r.X, ref r.Y, ref r.Path, ref r.PathIdx, ref r.RepathLeft,
                ref r.HasLastPath, ref r.LastPathX, ref r.LastPathY, ref r.StuckTime, ref r.SideTime, ref r.SideDir, gx, gy, speed, dt);
        }

        // ------------------------------------------------------------------ Local tick (TECH_SPEC 4.3 step 3)
        void LocalTick(ZoneState z, double t, long tk)
        {
            // RaidDirector.Tick
            RaidDirectorTick(z, t);

            // Units in id order: task logic, movement, work, auto-fire/cooldowns
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0) continue;
                UnitDef def = T.Unit(u.Kind);
                if (def == null) continue;
                u.Cooldown -= DT;
                if (u.Cooldown < 0) u.Cooldown = 0;
                UnitTaskTick(z, u, def, t);
                UnitFireTick(z, u, def, t);
            }
            // Healing: Field Medic Team auto-treats the nearest injured friendly unit within 3.0 tiles
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Kind != "med") continue;
                MedicHealTick(z, u, t);
            }
            // Control drifts toward Control* every tick: control += clamp(Control* - control, -1.5, +1.5) * DT/180
            double cs = ControlStarOf(z);
            double cd = cs - z.Control;
            if (cd > T.CTRL_DRIFT_PER_DAY) cd = T.CTRL_DRIFT_PER_DAY;
            if (cd < -T.CTRL_DRIFT_PER_DAY) cd = -T.CTRL_DRIFT_PER_DAY;
            AddControl(z, cd * DT / Balance.DAY_SEC);

            // Raiders in id order: AI, movement, siphon, sapper, combat, retreat/escape
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r.Hp <= 0) continue;
                RaiderTick(z, r, t);
            }

            // Towers auto-fire (id order)
            TowerTick(z, t, tk);

            // Building timers / training completion
            BuildingTimersTick(z, t);

            // Auto-haul pass on the 2.0 s boundary (disabled in Direct zones of a blacked-out region, GDD 7.4)
            if (z.AutoHaul && !AutoHaulDisabled(z) && (tk % (long)Math.Round(T.AUTO_HAUL_PERIOD / DT) == 0)) AutoHaulPass(z);

            // Auto-builder pass
            EnsureBuilders(z);

            // Remove dead
            RemoveDead(z);

            UpdateObjectives();
        }

        // ------------------------------------------------------------------ Unit tasks
        void IdleUnit(UnitState u)
        {
            u.Task = "idle"; u.TargetId = -1; u.WorkLeft = 0; u.RecipeKey = "";
            u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
            u.GoalX = u.X; u.GoalY = u.Y;
        }

        double UnitSpeedOf(ZoneState z, UnitState u, UnitDef def)
        {
            double speed = def.Speed;
            if (u.Kind == "hel" && HasTech("air_logistics")) speed *= 1.1;
            // GDD 7.4 drone_jam: HEL speed x0.7 unless frequency_hopping
            if (u.Kind == "hel" && RegionUnderDroneJam(Ids.RegionOfZone(z.Id)) && !HasTech("frequency_hopping"))
                speed *= Balance.Cyber.DRONE_JAM_HEL_SPEED;
            if (z.Stock[T.FOOD] < 1.0 || z.Stock[T.WATER] < 1.0) speed *= T.FOOD_SHORT_SPEED;
            return speed;
        }

        static double CacheTotal(SiteState s)
        {
            double t = 0; for (int i = 0; i < 8; i++) t += s.Cache[i]; return t;
        }

        internal static bool IsDeliveryBuilding(string type)
        {
            return type == "depot" || type == "hq" || type == "camp";
        }

        BuildingState NearestDeliveryBuilding(ZoneState z, double x, double y)
        {
            BuildingState best = null; double bestD = double.MaxValue;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type != "depot" || !b.Built || b.Destroyed) continue;
                double d = Dist(x, y, b.Tx + 1.0, b.Ty + 1.0);
                if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) { bestD = d; best = b; }
            }
            if (best != null) return best;
            best = FirstAlive(z, "hq");
            if (best != null) return best;
            return FirstAlive(z, "camp");
        }

        void UnitTaskTick(ZoneState z, UnitState u, UnitDef def, double t)
        {
            double eff = PowerEffOf(z);
            double speed = UnitSpeedOf(z, u, def);
            switch (u.Task)
            {
                case "idle":
                    break;
                case "move":
                    MoveUnitToward(z, u, def, u.GoalX, u.GoalY, speed, DT);
                    if (Dist(u.X, u.Y, u.GoalX, u.GoalY) <= 0.1) IdleUnit(u);
                    break;
                case "attack":
                    TaskAttack(z, u, def, speed, DT);
                    break;
                case "recover":
                    TaskRecover(z, u, def, speed, eff, DT, t);
                    break;
                case "restore":
                    TaskRestore(z, u, def, speed, eff, DT, t);
                    break;
                case "haul":
                    TaskHaul(z, u, def, speed, DT);
                    break;
                case "deliver":
                    TaskDeliver(z, u, def, speed, DT);
                    break;
                case "build":
                    TaskBuild(z, u, def, speed, DT, t);
                    break;
                case "repair":
                    TaskRepair(z, u, def, speed, eff, DT);
                    break;
                case "craft":
                    TaskCraft(z, u, def, speed, eff, DT);
                    break;
                default:
                    IdleUnit(u);
                    break;
            }
        }

        void TaskAttack(ZoneState z, UnitState u, UnitDef def, double speed, double dt)
        {
            if (def.Dmg <= 0) { IdleUnit(u); return; }
            RaiderState r = FindRaider(z, u.TargetId);
            if (r == null || r.Hp <= 0) { IdleUnit(u); return; }
            double stop = 0.9 * def.Range;
            double d = Dist(u.X, u.Y, r.X, r.Y);
            if (d > stop) MoveUnitToward(z, u, def, r.X, r.Y, speed, dt);
        }

        void TaskRecover(ZoneState z, UnitState u, UnitDef def, double speed, double eff, double dt, double t)
        {
            if (u.Kind != "eng" && u.Kind != "rig") { IdleUnit(u); return; }
            SiteState s = FindSite(z, u.TargetId);
            if (s == null || s.State != "Fresh") { IdleUnit(u); return; }
            double cx = s.Tx + 1.0, cy = s.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            if (d > T.RECOVER_RADIUS - 0.05) { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            bool rc = IsAlive(z, "recovery");
            double rate;
            if (u.Kind == "rig") rate = T.RIG_RECOVER_RATE * (rc ? T.RECOVERY_CENTER_RATE : 1.0) * eff;
            else rate = T.ENG_RECOVER_RATE * (HasTech("field_engineering") ? Balance.FIELD_ENGINEERING_MULT : 1.0) * (rc ? T.RECOVERY_CENTER_RATE : 1.0) * eff;
            u.WorkLeft += dt * rate;
            double need = s.Key ? T.KeyPoi(s.Kind).WorkSecs : T.Poi(s.Kind).WorkSecs;
            if (u.WorkLeft >= need - 1e-9) CompleteRecover(z, u, s, t);
        }

        void TaskRestore(ZoneState z, UnitState u, UnitDef def, double speed, double eff, double dt, double t)
        {
            if (u.Kind != "eng") { IdleUnit(u); return; }
            SiteState s = FindSite(z, u.TargetId);
            if (s == null || !s.Key || s.State != "Recovered") { IdleUnit(u); return; }
            double cx = s.Tx + 1.0, cy = s.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            if (d > T.RESTORE_RADIUS - 0.05) { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            double rate = (HasTech("field_engineering") ? Balance.FIELD_ENGINEERING_MULT : 1.0) * eff;
            u.WorkLeft += dt * rate;
            if (u.WorkLeft >= T.RESTORE_WORK - 1e-9) CompleteRestore(z, u, s, t);
        }

        void TaskHaul(ZoneState z, UnitState u, UnitDef def, double speed, double dt)
        {
            double carry = T.CarryOf(u.Kind, HasTech("air_logistics"));
            if (carry <= 0) { IdleUnit(u); return; }
            SiteState s = FindSite(z, u.TargetId);
            if (s == null || CacheTotal(s) <= 1e-9) { IdleUnit(u); return; }
            double cx = s.Tx + 1.0, cy = s.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            if (d > T.DELIVER_RADIUS - 0.05) { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            // load greedily in key order up to carry
            double free = carry - Total8(u.Cargo);
            for (int k = 0; k < 8 && free > 1e-9; k++)
            {
                double take = Math.Min(s.Cache[k], free);
                if (take <= 0) continue;
                s.Cache[k] -= take;
                u.Cargo[k] += take;
                free -= take;
            }
            if (Total8(u.Cargo) <= 1e-9) { IdleUnit(u); return; }
            BuildingState target = NearestDeliveryBuilding(z, u.X, u.Y);
            if (target == null) { IdleUnit(u); return; }
            u.Task = "deliver"; u.TargetId = target.Id; u.WorkLeft = 0;
            u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
        }

        void TaskDeliver(ZoneState z, UnitState u, UnitDef def, double speed, double dt)
        {
            if (Total8(u.Cargo) <= 1e-9) { IdleUnit(u); return; }
            BuildingState b = FindBuilding(z, u.TargetId);
            if (b == null || !b.Built || b.Destroyed || !IsDeliveryBuilding(b.Type))
            {
                b = NearestDeliveryBuilding(z, u.X, u.Y);
                if (b == null) { IdleUnit(u); return; }
                u.TargetId = b.Id; u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
            }
            double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            if (d > T.DELIVER_RADIUS - 0.05) { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            double goodsCap, persCap; CapOf(z, out goodsCap, out persCap);
            double deliveredGoods = 0;
            for (int k = 0; k < 8; k++)
            {
                if (u.Cargo[k] <= 0) continue;
                if (k < Balance.GOODS_COUNT) deliveredGoods += u.Cargo[k];
                DepositStock(z, k, u.Cargo[k], goodsCap, persCap);
                u.Cargo[k] = 0;
            }
            z.DeliveredToday += deliveredGoods;
            _state.Meta.Stats.Delivered += deliveredGoods;
            _state.Meta.Stats.Hauls++;
            IdleUnit(u);
        }

        void TaskBuild(ZoneState z, UnitState u, UnitDef def, double speed, double dt, double t)
        {
            if (u.Kind != "eng") { IdleUnit(u); return; }
            BuildingState b = FindBuilding(z, u.TargetId);
            if (b == null || b.Built || b.Destroyed) { IdleUnit(u); return; }
            double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            double rate;
            // at-work within 2.2 tiles of the footprint centre (GDD 5.2); remote work x0.8 up to 2.6 tiles
            if (d <= T.BUILD_RADIUS) rate = (HasTech("field_engineering") ? Balance.FIELD_ENGINEERING_MULT : 1.0);
            else if (d <= T.REMOTE_BUILD_RADIUS) rate = (HasTech("field_engineering") ? Balance.FIELD_ENGINEERING_MULT : 1.0) * T.REMOTE_RATE;
            else { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            b.BuildLeft -= dt * rate;
            if (b.BuildLeft <= 0) CompleteBuilding(z, b, t);
        }

        void TaskRepair(ZoneState z, UnitState u, UnitDef def, double speed, double eff, double dt)
        {
            if (u.Kind != "eng") { IdleUnit(u); return; }
            BuildingState b = FindBuilding(z, u.TargetId);
            if (b == null || b.Destroyed || !b.Built) { IdleUnit(u); return; }
            BuildingDef bd = T.Building(b.Type);
            if (bd == null || b.Hp >= bd.Hp - 1e-9 || z.Stock[T.MATS] <= 1e-9) { IdleUnit(u); return; }
            double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            if (d > T.REPAIR_RADIUS - 0.05) { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            double rate = T.REPAIR_RATE * eff;
            double want = rate * dt;
            double missing = bd.Hp - b.Hp;
            if (want > missing) want = missing;
            double mats = want * T.REPAIR_MATS_PER_HP;
            if (mats > z.Stock[T.MATS]) { want = z.Stock[T.MATS] / T.REPAIR_MATS_PER_HP; mats = want * T.REPAIR_MATS_PER_HP; }
            if (want <= 1e-9) { IdleUnit(u); return; }
            b.Hp += want;
            z.Stock[T.MATS] = Math.Max(0.0, z.Stock[T.MATS] - mats);
            if (b.Hp >= bd.Hp - 1e-9) IdleUnit(u);
        }

        void TaskCraft(ZoneState z, UnitState u, UnitDef def, double speed, double eff, double dt)
        {
            RecipeDef rcp = T.Recipe(u.RecipeKey);
            BuildingState ws = FirstAlive(z, "workshop");
            if (rcp == null || ws == null) { IdleUnit(u); return; }
            double cx = ws.Tx + 1.0, cy = ws.Ty + 1.0;
            double d = Dist(u.X, u.Y, cx, cy);
            if (d > T.CRAFT_RADIUS - 0.05) { MoveUnitToward(z, u, def, cx, cy, speed, dt); return; }
            double rate = eff * (HasTech("field_engineering") ? Balance.FIELD_ENGINEERING_MULT : 1.0);
            u.WorkLeft += dt * rate;
            if (u.WorkLeft >= rcp.WorkSecs - 1e-9)
            {
                double goodsCap, persCap; CapOf(z, out goodsCap, out persCap);
                for (int k = 0; k < 8; k++) if (rcp.Outputs[k] > 0) DepositStock(z, k, rcp.Outputs[k], goodsCap, persCap);
                IdleUnit(u);
            }
        }

        // ------------------------------------------------------------------ Completion handlers
        static string SiteName(SiteState s)
        {
            if (s.Key) { Balance.Sites.KeySiteDef kd = T.KeyPoi(s.Kind); return kd != null ? kd.Name : s.Kind; }
            Balance.Sites.SiteDef pd = T.Poi(s.Kind);
            return pd != null ? pd.Name : s.Kind;
        }

        void AddRegionIntel(ZoneState z, double amt)
        {
            RegionState reg = _state.Regions[Ids.RegionOfZone(z.Id)];
            if (reg != null) reg.Intel = Math.Min(100.0, reg.Intel + amt);
        }

        void RollHazard(ZoneState z, SiteState s, double risk, UnitState u, Rng rng, double t)
        {
            double r = rng.Next();   // tag: loot.<siteId>.hazard
            if (r >= risk) return;
            int dmgBase = 8 + (int)Math.Floor(rng.Next() * 11.0);   // tag: loot.<siteId>.dmg (inclusive 8..18)
            double dmg = dmgBase * (HasTech("field_medicine") ? Balance.FIELD_MED_HAZARD_MULT : 1.0);
            double floorHp = Balance.HAZARD_HP_FLOOR;
            double nh = u.Hp - dmg;
            if (nh < floorHp) nh = Math.Min(u.Hp, floorHp);
            u.Hp = nh;
            AddLog("warn", u.Name + " injured recovering " + SiteName(s) + " (-" + Fmt1(dmg) + " hp).", z.Id);
        }

        void CompleteRecover(ZoneState z, UnitState u, SiteState s, double t)
        {
            if (!s.Key)
            {
                Balance.Sites.SiteDef pd = T.Poi(s.Kind);
                Rng rng = OpenLoot(z);
                // yields rolled inclusive in resource key order (food..pers) where max > min (TECH_SPEC 4.8)
                for (int key = 0; key < 8; key++)
                {
                    double mn = pd.YieldMin[key], mx = pd.YieldMax[key];
                    if (mx <= mn) continue;
                    int lo = (int)Math.Floor(mn + 0.5), hi = (int)Math.Floor(mx + 0.5);
                    int amt = lo + (int)Math.Floor(rng.Next() * (hi - lo + 1));   // tag: loot.<siteId>.yield.<key>
                    s.Cache[key] += amt;
                }
                if (pd.PopMin > 0)
                {
                    int popAdd = pd.PopMin + (int)Math.Floor(rng.Next() * (pd.PopMax - pd.PopMin + 1));   // tag: loot.<siteId>.pop
                    z.Pop += popAdd;
                }
                RollHazard(z, s, pd.Risk, u, rng, t);
                CloseLoot(z, rng);
                if (pd.RegionIntel > 0) AddRegionIntel(z, pd.RegionIntel);
                if (pd.StabilityOnRecover > 0) AddStability(z, pd.StabilityOnRecover);
            }
            else
            {
                Balance.Sites.KeySiteDef kd = T.KeyPoi(s.Kind);
                for (int k = 0; k < 8; k++) s.Cache[k] += kd.RecoverYield[k];
                if (kd.RecoverRegionIntel > 0) AddRegionIntel(z, kd.RecoverRegionIntel);
                Rng rng = OpenLoot(z);
                RollHazard(z, s, kd.Risk, u, rng, t);
                CloseLoot(z, rng);
                AddStability(z, kd.RecoverStability);   // key-site Recover completion: Stability +1.0
            }
            s.State = "Recovered";
            AddThreat(z, T.THREAT_SITE_RECOVERED);
            // Completing unit automatically switches to haul
            double carry = T.CarryOf(u.Kind, HasTech("air_logistics"));
            if (carry > 0) { u.Task = "haul"; u.TargetId = s.Id; u.WorkLeft = 0; u.Path = null; u.PathIdx = 0; u.HasLastPath = false; }
            else IdleUnit(u);
        }

        void CompleteRestore(ZoneState z, UnitState u, SiteState s, double t)
        {
            int ki = Ids.KeySiteIndex(s.Kind);
            s.State = "Restored";
            if (ki >= 0) z.KeyRestored[ki] = true;
            Balance.Sites.KeySiteDef kd = T.KeyPoi(s.Kind);
            AddStability(z, kd != null ? kd.RestoreStability : T.INST_KEY_RESTORED);
            AddLog("info", (kd != null ? kd.Name : s.Kind) + " restored \u2014 " + (kd != null ? kd.Effect : "") + ".", z.Id);
            IdleUnit(u);
        }

        void CompleteBuilding(ZoneState z, BuildingState b, double t)
        {
            BuildingDef bd = T.Building(b.Type);
            b.Built = true; b.BuildLeft = 0; b.Hp = bd.Hp;
            AddLog("info", bd.Name + " online.", z.Id);
            if (b.Type == "hq")
            {
                AddStability(z, T.INST_HQ_COMPLETE);
                if (!_state.Meta.NarrativeFlags[NF_FIRST_HQ] && z.Home)
                {
                    _state.Meta.NarrativeFlags[NF_FIRST_HQ] = true;
                    AddLog("info", "Command Post online. The Quarter is watching.", z.Id);
                }
            }
            else if (b.Type == "hub")
            {
                RegionState reg = _state.Regions[Ids.RegionOfZone(z.Id)];
                if (reg != null) reg.HubZone = z.Id;
            }
            else if (b.Type == "natcap")
            {
                CountryState co = _state.Countries[Ids.CountryOfZone(z.Id)];
                if (co != null) co.CapitalZone = z.Id;
            }
            // builders idle
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp > 0 && u.Task == "build" && u.TargetId == b.Id) IdleUnit(u);
            }
        }

        void DestroyBuilding(ZoneState z, BuildingState b, double t)
        {
            if (b == null || b.Destroyed) return;
            BuildingDef bd = T.Building(b.Type);
            b.Hp = 0; b.Destroyed = true; b.Built = true;
            z.DestroyedToday = true;
            _state.Meta.Stats.BuildingsLost++;
            if (b.Type == "hq") AddStability(z, T.INST_HQ_DESTROYED);
            else if (b.Type == "camp") AddStability(z, T.INST_CAMP_DESTROYED);
            else AddStability(z, T.INST_BLD_DESTROYED);
            AddThreat(z, T.THREAT_BLD_DESTROYED);
            if (b.TrainLeft > 0 || (b.TrainKind != null && b.TrainKind.Length > 0)) { b.TrainKind = ""; b.TrainLeft = 0; }
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp > 0 && u.Task == "build" && u.TargetId == b.Id) IdleUnit(u);
            }
            if (z.Mode != "Direct") QueueRebuild(z, b.Type);
            if (b.Type == "natcap")
            {
                // GDD 7.1: destruction clears capital_zone (national stockpile & national-layer commands go offline)
                CountryState co = _state.Countries[Ids.CountryOfZone(z.Id)];
                if (co != null && co.CapitalZone == z.Id)
                {
                    co.CapitalZone = -1;
                    AddLog("red", "National Command Post lost \u2014 " + co.Name + " national stockpile offline.", z.Id);
                }
            }
            AddLog("red", (bd != null ? bd.Name : b.Type) + " destroyed in " + z.Name + ".", z.Id);
        }

        void KillUnit(ZoneState z, UnitState u, double t)
        {
            // Idempotent guard: callers (raider auto-fire) reduce Hp to <= 0 before calling,
            // so a "Hp <= 0" early-out here would silently skip the stats/log/stability bookkeeping
            // and let RemoveDead delete the unit with no "lost." line (R6d bug fix).
            if (u.Task == "dead") return;
            u.Hp = 0;
            _state.Meta.Stats.UnitsLost++;
            AddStability(z, T.INST_UNIT_LOST);
            AddLog("warn", u.Name + " lost.", z.Id);
            // cargo carried is lost; unfinished build/recover work is dropped with the unit
            for (int k = 0; k < 8; k++) u.Cargo[k] = 0;
            u.Task = "dead"; u.TargetId = -1;
        }

        // ------------------------------------------------------------------ Auto-fire / towers / kills
        bool DroneDesignates(ZoneState z, double x, double y)
        {
            if (DronesGrounded(z)) return false;   // GDD 7.4 drone_jam: DRONE units grounded (no designate)
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState d = z.Units[i];
                if (d.Hp > 0 && d.Kind == "drone" && Dist(d.X, d.Y, x, y) <= T.DESIGNATE_RADIUS) return true;
            }
            return false;
        }

        static double RankMult(int kills)
        {
            if (kills >= T.ELITE_KILLS) return 1.0 + T.ELITE_BONUS;
            if (kills >= T.VET_KILLS) return 1.0 + T.VET_BONUS;
            return 1.0;
        }

        void UnitFireTick(ZoneState z, UnitState u, UnitDef def, double t)
        {
            if (def.Dmg <= 0) return;
            if (u.Cooldown > 0) return;
            RaiderState best = null; double bestD = double.MaxValue;
            for (int i = 0; i < z.Raiders.Count; i++)
            {
                RaiderState r = z.Raiders[i];
                if (r.Hp <= 0) continue;
                double d = Dist(u.X, u.Y, r.X, r.Y);
                if (d > def.Range) continue;
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && best != null && r.Id < best.Id)) { bestD = d; best = r; }
            }
            if (best == null) return;
            if (z.Stock[T.AMMO] < def.AmmoPerShot - 1e-9) return;   // hold fire (no negative stock)
            z.Stock[T.AMMO] = Math.Max(0.0, z.Stock[T.AMMO] - def.AmmoPerShot);
            u.Cooldown = def.Interval;
            double dmg = def.Dmg * RankMult(u.Kills);
            if (u.Kind == "sec" && HasTech("garrison_doctrine")) dmg *= 1.0 + T.SEC_VS_RAIDER_BONUS;
            if ((u.Kind == "apc" || u.Kind == "ifv") && HasTech("combined_arms")) dmg *= 1.0 + T.VEHICLE_DMG_BONUS;
            if (DroneDesignates(z, best.X, best.Y)) dmg *= 1.0 + T.DESIGNATE_BONUS;
            if (z.RrgBuffUntil > t) dmg *= 1.0 + T.RRG_STRIKE_BUFF;
            best.Hp -= dmg;
            if (best.Hp <= 0) KillRaider(z, u, best, t);
        }

        void TowerTick(ZoneState z, double t, long tk)
        {
            // Deterministic 1.0 s cadence staggered by building id (BuildingState has no cooldown field;
            // see report contract note). Tick % 20 == phase -> one shot per second per tower.
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b.Type != "tower" || !b.Built || b.Destroyed) continue;
                long phase = (b.Id * 7L) % 20L;
                if (tk % 20L != phase) continue;
                bool gd = HasTech("garrison_doctrine");
                double range = gd ? T.TOWER_TECH_RANGE : T.TOWER_BASE_RANGE;
                double dmg = T.TOWER_BASE_DMG * (gd ? T.TOWER_TECH_DMG : 1.0);
                double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
                RaiderState best = null; double bestD = double.MaxValue;
                for (int k = 0; k < z.Raiders.Count; k++)
                {
                    RaiderState r = z.Raiders[k];
                    if (r.Hp <= 0) continue;
                    double d = Dist(cx, cy, r.X, r.Y);
                    if (d > range) continue;
                    if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && best != null && r.Id < best.Id)) { bestD = d; best = r; }
                }
                if (best == null) continue;
                if (z.Stock[T.AMMO] < T.TOWER_AMMO - 1e-9) continue;
                z.Stock[T.AMMO] = Math.Max(0.0, z.Stock[T.AMMO] - T.TOWER_AMMO);
                if (DroneDesignates(z, best.X, best.Y)) dmg *= 1.0 + T.DESIGNATE_BONUS;
                if (z.RrgBuffUntil > t) dmg *= 1.0 + T.RRG_STRIKE_BUFF;
                best.Hp -= dmg;
                if (best.Hp <= 0) KillRaider(z, null, best, t);
            }
        }

        void KillRaider(ZoneState z, UnitState killer, RaiderState r, double t)
        {
            if (r.Hp > 0) r.Hp = 0;
            double cargo = Total8(r.Cargo);
            double goodsCap, persCap; CapOf(z, out goodsCap, out persCap);
            for (int k = 0; k < 8; k++)
            {
                if (r.Cargo[k] > 0) { DepositStock(z, k, r.Cargo[k], goodsCap, persCap); r.Cargo[k] = 0; }
            }
            _state.Meta.Stats.RaidersKilled++;
            AddStability(z, T.INST_RAIDER_KILLED);
            AddThreat(z, T.THREAT_RAIDER_KILLED);
            AddLog("info", "Raiders eliminated \u2014 stolen supplies recovered (+" + Fmt1(cargo) + ").", z.Id);
            if (killer != null)
            {
                killer.Kills += 1;
                if (killer.Kills == T.ELITE_KILLS)
                {
                    UnitDef kd = T.Unit(killer.Kind);
                    double baseHp = kd != null ? kd.Hp : killer.HpMax;
                    killer.HpMax = baseHp * (1.0 + T.ELITE_HP_BONUS);
                    killer.Hp = Math.Min(killer.HpMax, killer.Hp + baseHp * T.ELITE_HP_BONUS);
                }
            }
            if (r.Wave == z.Raid.WaveCount)
            {
                int aliveNow = 0;
                for (int i = 0; i < z.Raiders.Count; i++) { RaiderState o = z.Raiders[i]; if (o.Hp > 0 && o.Wave == z.Raid.WaveCount) aliveNow++; }
                z.Raid.WaveAlive = aliveNow;
                if (aliveNow <= 0) WaveEnd(z, t);
            }
        }

        void WaveEnd(ZoneState z, double t)
        {
            z.Raid.WaveAlive = 0;
            if (z.Raid.LastWaveEscapes == 0)
            {
                AddControl(z, T.CTRL_WAVE_REPELLED);
                AddStability(z, T.INST_WAVE_REPELLED);
                AddThreat(z, T.THREAT_WAVE_REPELLED);
                GlobeState g = _state.Globe;
                double before = g.RogueCapacity;
                g.RogueCapacity = Math.Max(0.0, g.RogueCapacity - T.CAPACITY_WAVE_REPELLED);
                _state.Meta.Stats.CapacityReducedByDefence += before - g.RogueCapacity;
                if (g.RogueCapacity <= 0.0) g.Capitulated = true;
                _state.Meta.Stats.WavesRepelled++;
                AddLog("signal", "Raid repelled. Control +1.0, Stability +0.8, Threat \u22121.5.", z.Id);
            }
            else
            {
                AddLog("warn", "Raid over: " + z.Raid.LastWaveEscapes + " escaped.", z.Id);
            }
            _state.Meta.Stats.RaidsSurvived++;
            UpdateObjectives();
        }

        // ------------------------------------------------------------------ Healing
        void MedicHealTick(ZoneState z, UnitState medic, double t)
        {
            if (z.Stock[T.MED] <= 1e-9) return;
            UnitState target = null; double bestD = double.MaxValue;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Hp >= u.HpMax - 1e-9) continue;
                double d = Dist(medic.X, medic.Y, u.X, u.Y);
                if (d > 3.0) continue;
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && target != null && u.Id < target.Id)) { bestD = d; target = u; }
            }
            if (target == null) return;
            double rate = Balance.MEDIC_HEAL_PER_SEC * (HasTech("field_medicine") ? Balance.FIELD_MED_HEAL_MULT : 1.0);
            double heal = rate * DT;
            double missing = target.HpMax - target.Hp;
            if (heal > missing) heal = missing;
            double medCost = heal * Balance.MEDIC_MED_PER_HP;
            if (medCost > z.Stock[T.MED]) { heal = z.Stock[T.MED] / Balance.MEDIC_MED_PER_HP; medCost = heal * Balance.MEDIC_MED_PER_HP; }
            if (heal <= 0) return;
            target.Hp += heal;
            z.Stock[T.MED] = Math.Max(0.0, z.Stock[T.MED] - medCost);
        }

        // ------------------------------------------------------------------ Building timers
        void BuildingTimersTick(ZoneState z, double t)
        {
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (!b.Built || b.Destroyed) continue;
                if (b.TrainLeft > 0 && b.TrainKind != null && b.TrainKind.Length > 0)
                {
                    b.TrainLeft -= DT;
                    if (b.TrainLeft <= 0)
                    {
                        string kind = b.TrainKind;
                        b.TrainKind = ""; b.TrainLeft = 0;
                        SpawnTrainedUnit(z, b, kind);
                    }
                }
            }
        }

        void SpawnTrainedUnit(ZoneState z, BuildingState b, string kind)
        {
            UnitDef ud = T.Unit(kind);
            if (ud == null) return;
            // nearest walkable tile centre to (bx+1, by+2.5), rings 0..6, dy then dx ascending
            int anchorX = b.Tx + 1;
            int anchorY = (int)Math.Floor(b.Ty + 2.5);
            int bestTx = anchorX, bestTy = anchorY; bool found = false;
            WorldData w = GetWorld(z.Id);
            for (int pass = 0; pass < 2 && !found; pass++)
            {
                for (int ring = 0; ring <= 6 && !found; ring++)
                {
                    for (int dy = -ring; dy <= ring && !found; dy++)
                    {
                        for (int dx = -ring; dx <= ring; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                            int x = anchorX + dx, y = anchorY + dy;
                            if (!IsWalkableTileIn(w, z, x, y)) continue;
                            if (pass == 0 && UnitAtTile(z, x, y)) continue;
                            bestTx = x; bestTy = y; found = true; break;
                        }
                    }
                }
            }
            UnitState u = new UnitState();
            u.Id = z.NextUnitId++;
            u.Kind = kind; u.Name = ud.Badge + "-" + u.Id;
            u.X = bestTx + 0.5; u.Y = bestTy + 0.5;
            u.Hp = ud.Hp; u.HpMax = ud.Hp; u.Kills = 0;
            u.Task = "idle"; u.TargetId = -1; u.GoalX = u.X; u.GoalY = u.Y;
            u.Cargo = new double[8];
            z.Units.Add(u);
            _state.Meta.Stats.UnitsTrained++;
        }

        // ------------------------------------------------------------------ Auto-haul / auto-builder
        void AutoHaulPass(ZoneState z)
        {
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0 || u.Task != "idle") continue;
                UnitDef def = T.Unit(u.Kind);
                if (def == null || T.CarryOf(u.Kind, HasTech("air_logistics")) <= 0) continue;
                SiteState best = null; double bestD = double.MaxValue;
                for (int k = 0; k < z.Sites.Count; k++)
                {
                    SiteState s = z.Sites[k];
                    if (CacheTotal(s) <= 1e-9) continue;
                    double d = Dist(u.X, u.Y, s.Tx + 1.0, s.Ty + 1.0);
                    if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && best != null && s.Id < best.Id)) { bestD = d; best = s; }
                }
                if (best == null) continue;
                u.Task = "haul"; u.TargetId = best.Id; u.WorkLeft = 0;
                u.Path = null; u.PathIdx = 0; u.HasLastPath = false;
            }
        }

        void EnsureBuilders(ZoneState z)
        {
            for (int bi = 0; bi < z.Buildings.Count; bi++)
            {
                BuildingState b = z.Buildings[bi];
                if (b.Built || b.Destroyed) continue;
                bool has = false;
                for (int ui = 0; ui < z.Units.Count; ui++)
                {
                    UnitState u = z.Units[ui];
                    if (u.Hp > 0 && u.Task == "build" && u.TargetId == b.Id) { has = true; break; }
                }
                if (has) continue;
                UnitState best = null; double bestD = double.MaxValue;
                double cx = b.Tx + 1.0, cy = b.Ty + 1.0;
                for (int ui = 0; ui < z.Units.Count; ui++)
                {
                    UnitState u = z.Units[ui];
                    if (u.Hp <= 0 || u.Kind != "eng" || u.Task != "idle") continue;
                    double d = Dist(u.X, u.Y, cx, cy);
                    if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && best != null && u.Id < best.Id)) { bestD = d; best = u; }
                }
                if (best == null) continue;
                best.Task = "build"; best.TargetId = b.Id; best.WorkLeft = 0;
                best.Path = null; best.PathIdx = 0; best.HasLastPath = false;
            }
        }

        void RemoveDead(ZoneState z)
        {
            for (int i = z.Raiders.Count - 1; i >= 0; i--) if (z.Raiders[i].Hp <= 0) z.Raiders.RemoveAt(i);
            for (int i = z.Units.Count - 1; i >= 0; i--) if (z.Units[i].Hp <= 0) z.Units.RemoveAt(i);
        }

        // ------------------------------------------------------------------ Raider AI (GDD 5.5)
        void RaiderTick(ZoneState z, RaiderState r, double t)
        {
            RaiderDef rd = T.Raider(r.Kind);
            if (rd == null) return;
            r.Cooldown -= DT; if (r.Cooldown < 0) r.Cooldown = 0;
            if (r.Kind == "sapper") { SapperTick(z, r, rd, t); return; }
            if (r.Goal == "retreat") { RetreatTick(z, r, rd, t); return; }

            // Target priority (re-evaluated each tick)
            // targetKind: 0 none, 1 player unit, 2 built building (any), 3 siphon pool (building), 4 siphon cache site
            int tKind = 0; int tId = -1; double tx = 0, ty = 0;

            if (r.Kind == "squad")
            {
                UnitState pu = NearestUnitTo(z, r.X, r.Y, 9.0);
                if (pu != null) { tKind = 1; tId = pu.Id; tx = pu.X; ty = pu.Y; }
                else PickSiphonTarget(z, r, false, out tKind, out tId, out tx, out ty);
                if (tKind == 0) PickAnyBuilding(z, r, out tKind, out tId, out tx, out ty);
            }
            else if (r.Kind == "technical")
            {
                PickSiphonTarget(z, r, false, out tKind, out tId, out tx, out ty);
                if (tKind == 0) PickAnyBuilding(z, r, out tKind, out tId, out tx, out ty);
            }
            else if (r.Kind == "column")
            {
                // HQ -> Depot -> cache -> Camp -> nearest built building (GDD 5.5); siphon only targets with cargo
                BuildingState hq = FirstAlive(z, "hq");
                BuildingState dep = FirstAlive(z, "depot");
                BuildingState camp = FirstAlive(z, "camp");
                if (PoolHasCargo(z) && hq != null) { tKind = 3; tId = hq.Id; tx = hq.Tx + 1.0; ty = hq.Ty + 1.0; }
                else if (PoolHasCargo(z) && dep != null) { tKind = 3; tId = dep.Id; tx = dep.Tx + 1.0; ty = dep.Ty + 1.0; }
                else if (PickNearestCache(z, r, out tId, out tx, out ty)) tKind = 4;
                else if (PoolHasCargo(z) && camp != null) { tKind = 3; tId = camp.Id; tx = camp.Tx + 1.0; ty = camp.Ty + 1.0; }
                else
                {
                    PickSiphonTarget(z, r, false, out tKind, out tId, out tx, out ty);
                    if (tKind == 0) PickAnyBuilding(z, r, out tKind, out tId, out tx, out ty);
                }
            }
            else
            {
                PickSiphonTarget(z, r, false, out tKind, out tId, out tx, out ty);
            }

            r.TargetId = tKind == 0 ? -1 : tId;

            // Siphon state
            if (r.Goal == "siphon")
            {
                if (tKind == 3 || tKind == 4)
                {
                    if (Dist(r.X, r.Y, tx, ty) <= T.SIPHON_RADIUS + 0.25)
                    {
                        SiphonTick(z, r, rd, tKind, tId, tx, ty);
                        return;
                    }
                    r.Goal = "approach";
                }
                else r.Goal = "approach";
            }

            // Move toward target / attack
            if (tKind == 0)
            {
                // Nothing to do: drift to nearest gate? stand.
                return;
            }
            if (tKind == 1)
            {
                UnitState pu = FindUnit(z, tId);
                if (pu == null || pu.Hp <= 0) { return; }
                tx = pu.X; ty = pu.Y;
                double d = Dist(r.X, r.Y, tx, ty);
                if (d > rd.Range * 0.85) MoveRaiderToward(z, r, tx, ty, rd.Speed, DT);
            }
            else if (tKind == 2)
            {
                // attack a building with ranged fire
                double d = Dist(r.X, r.Y, tx, ty);
                if (d > rd.Range * 0.85) MoveRaiderToward(z, r, tx, ty, rd.Speed, DT);
                else RaiderFireAtBuilding(z, r, rd, tId, t);
            }
            else
            {
                // siphon pool/cache (3 building, 4 site)
                bool hasCargo = (tKind == 4) ? CacheTotal(FindSite(z, tId)) > 1e-9 : PoolHasCargo(z);
                if (!hasCargo)
                {
                    // emptied: pick the next target next tick
                    r.Goal = "approach";
                    return;
                }
                double d = Dist(r.X, r.Y, tx, ty);
                if (d > T.SIPHON_RADIUS - 0.05) MoveRaiderToward(z, r, tx, ty, rd.Speed, DT);
                else { r.Goal = "siphon"; r.SiphonSecs = 0; SiphonTick(z, r, rd, tKind, tId, tx, ty); return; }
            }

            // Ranged auto-fire at the nearest player unit within range while moving
            RaiderAutoFire(z, r, rd, t);
        }

        bool PoolHasCargo(ZoneState z)
        {
            for (int k = 0; k < Balance.GOODS_COUNT; k++) if (z.Stock[k] > 1e-9) return true;
            return false;
        }

        /// <summary>Nearest cache site with cargo (tie lowest site id).</summary>
        bool PickNearestCache(ZoneState z, RaiderState r, out int siteId, out double tx, out double ty)
        {
            siteId = -1; tx = 0; ty = 0;
            double bestD = double.MaxValue;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (CacheTotal(s) <= 1e-9) continue;
                double d = Dist(r.X, r.Y, s.Tx + 1.0, s.Ty + 1.0);
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && siteId >= 0 && s.Id < siteId))
                { bestD = d; siteId = s.Id; tx = s.Tx + 1.0; ty = s.Ty + 1.0; }
            }
            return siteId >= 0;
        }

        UnitState NearestUnitTo(ZoneState z, double x, double y, double maxDist)
        {
            UnitState best = null; double bestD = double.MaxValue;
            for (int i = 0; i < z.Units.Count; i++)
            {
                UnitState u = z.Units[i];
                if (u.Hp <= 0) continue;
                double d = Dist(x, y, u.X, u.Y);
                if (d > maxDist) continue;
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && best != null && u.Id < best.Id)) { bestD = d; best = u; }
            }
            return best;
        }

        /// <summary>Nearest of {Depot, HQ, Camp, any cache with cargo} (tie lowest id).</summary>
        void PickSiphonTarget(ZoneState z, RaiderState r, bool onlyWithin, out int tKind, out int tId, out double tx, out double ty)
        {
            tKind = 0; tId = -1; tx = 0; ty = 0;
            double bestD = double.MaxValue;
            bool poolHasCargo = PoolHasCargo(z);
            if (poolHasCargo)
            {
                for (int i = 0; i < z.Buildings.Count; i++)
                {
                    BuildingState b = z.Buildings[i];
                    if (!b.Built || b.Destroyed) continue;
                    if (b.Type != "depot" && b.Type != "hq" && b.Type != "camp") continue;
                    double d = Dist(r.X, r.Y, b.Tx + 1.0, b.Ty + 1.0);
                    if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && tKind != 0 && b.Id < tId))
                    {
                        bestD = d; tKind = 3; tId = b.Id; tx = b.Tx + 1.0; ty = b.Ty + 1.0;
                    }
                }
            }
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (CacheTotal(s) <= 1e-9) continue;
                double d = Dist(r.X, r.Y, s.Tx + 1.0, s.Ty + 1.0);
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && tKind != 0 && s.Id < tId))
                {
                    bestD = d; tKind = 4; tId = s.Id; tx = s.Tx + 1.0; ty = s.Ty + 1.0;
                }
            }
        }

        void PickAnyBuilding(ZoneState z, RaiderState r, out int tKind, out int tId, out double tx, out double ty)
        {
            tKind = 0; tId = -1; tx = 0; ty = 0;
            double bestD = double.MaxValue;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (!b.Built || b.Destroyed) continue;
                double d = Dist(r.X, r.Y, b.Tx + 1.0, b.Ty + 1.0);
                if (d < bestD - 1e-12 || (Math.Abs(d - bestD) <= 1e-12 && tKind != 0 && b.Id < tId))
                { bestD = d; tKind = 2; tId = b.Id; tx = b.Tx + 1.0; ty = b.Ty + 1.0; }
            }
        }

        void SiphonTick(ZoneState z, RaiderState r, RaiderDef rd, int tKind, int tId, double tx, double ty)
        {
            double carried = Total8(r.Cargo);
            double remaining = rd.CarryCap - carried;
            double rate = rd.SiphonRate;
            if (HasTech("hardened_depots")) rate *= Balance.Raiders.HARDENED_DEPOT_SIPHON_MULT;
            double take = Math.Min(rate * DT, remaining);
            SiteState site = tKind == 4 ? FindSite(z, tId) : null;
            for (int k = 0; k < Balance.GOODS_COUNT && take > 1e-9; k++)   // key order food..parts
            {
                double avail = site != null ? site.Cache[k] : z.Stock[k];
                double tk = Math.Min(avail, take);
                if (tk <= 0) continue;
                if (site != null) site.Cache[k] -= tk; else z.Stock[k] -= tk;
                r.Cargo[k] += tk;
                take -= tk;
            }
            r.SiphonSecs += DT;
            if (Total8(r.Cargo) >= rd.CarryCap - 1e-9 || r.SiphonSecs >= T.SIPHON_TIMEOUT)
            {
                r.Goal = "retreat";
                r.Path = null; r.PathIdx = 0; r.HasLastPath = false;
            }
        }

        void RetreatTick(ZoneState z, RaiderState r, RaiderDef rd, double t)
        {
            WorldData w = GetWorld(z.Id);
            int bestGate = 0; double bestD = double.MaxValue;
            double gx = 0, gy = 0;
            for (int g = 0; g < 4; g++)
            {
                double sx, sy;
                GateSpawnPoint(z, w, g, out sx, out sy);
                double d = Dist(r.X, r.Y, sx, sy);
                if (d < bestD - 1e-12) { bestD = d; bestGate = g; gx = sx; gy = sy; }
            }
            if (Dist(r.X, r.Y, gx, gy) <= T.ESCAPE_RADIUS - 0.05)
            {
                RaiderEscapes(z, r, t);
                return;
            }
            MoveRaiderToward(z, r, gx, gy, rd.Speed, DT);
        }

        void RaiderEscapes(ZoneState z, RaiderState r, double t)
        {
            double cargo = Total8(r.Cargo);
            r.Hp = 0;
            _state.Meta.Stats.RaiderEscapes++;
            z.Raid.LastWaveEscapes++;
            AddStability(z, T.INST_ESCAPE);
            AddControl(z, T.CTRL_ESCAPE);
            AddThreat(z, T.THREAT_ESCAPE);
            AddLog("red", "Raiders escaped with " + Fmt1(cargo) + " supplies.", z.Id);
            for (int k = 0; k < 8; k++) r.Cargo[k] = 0;
            if (r.Wave == z.Raid.WaveCount)
            {
                int aliveNow = 0;
                for (int i = 0; i < z.Raiders.Count; i++) { RaiderState o = z.Raiders[i]; if (o.Hp > 0 && o.Wave == z.Raid.WaveCount) aliveNow++; }
                z.Raid.WaveAlive = aliveNow;
                if (aliveNow <= 0) WaveEnd(z, t);
            }
        }

        void RaiderAutoFire(ZoneState z, RaiderState r, RaiderDef rd, double t)
        {
            if (rd.Dmg <= 0 || r.Cooldown > 0) return;
            UnitState target = NearestUnitTo(z, r.X, r.Y, rd.Range);
            if (target == null) return;
            r.Cooldown = rd.Interval;
            target.Hp -= rd.Dmg;
            if (target.Hp <= 0) KillUnit(z, target, t);
        }

        void RaiderFireAtBuilding(ZoneState z, RaiderState r, RaiderDef rd, int buildingId, double t)
        {
            if (rd.Dmg <= 0 || r.Cooldown > 0) return;
            BuildingState b = FindBuilding(z, buildingId);
            if (b == null || b.Destroyed) return;
            r.Cooldown = rd.Interval;
            b.Hp -= rd.Dmg;
            if (b.Hp <= 0) DestroyBuilding(z, b, t);
        }

        // ------------------------------------------------------------------ Sapper (GDD 5.5)
        BuildingState PickSapperTarget(ZoneState z)
        {
            for (int i = 0; i < T.SapperOrder.Length; i++)
            {
                BuildingState b = FirstAlive(z, T.SapperOrder[i]);
                if (b != null) return b;
            }
            return null;
        }

        void SapperTick(ZoneState z, RaiderState r, RaiderDef rd, double t)
        {
            if (r.Goal == "fuse")
            {
                r.Fuse -= DT;
                if (r.Fuse <= 0)
                {
                    BuildingState tb = FindBuilding(z, r.TargetId);
                    if (tb != null && !tb.Destroyed)
                    {
                        tb.Hp -= rd.SapperDamage;
                        if (tb.Hp <= 0) DestroyBuilding(z, tb, t);
                    }
                    r.Goal = "approach"; r.TargetId = -1; r.WorkLeft = 0; r.Fuse = 0;
                }
                return;
            }
            if (r.Goal == "plant")
            {
                BuildingState tb = FindBuilding(z, r.TargetId);
                if (tb == null || tb.Destroyed) { r.Goal = "approach"; r.TargetId = -1; r.WorkLeft = 0; return; }
                r.WorkLeft += DT;
                if (r.WorkLeft >= rd.SapperPlantSecs - 1e-9)
                {
                    r.Goal = "fuse"; r.Fuse = rd.SapperFuseSecs; r.WorkLeft = 0;
                }
                return;
            }
            BuildingState target = FindBuilding(z, r.TargetId);
            if (target == null || target.Destroyed || !target.Built)
            {
                target = PickSapperTarget(z);
                if (target == null) return;
                r.TargetId = target.Id;
                r.Path = null; r.PathIdx = 0; r.HasLastPath = false;
            }
            double dEdge = DistToFootprint(r.X, r.Y, target.Tx, target.Ty);
            if (dEdge <= T.SAPPER_PLANT_RADIUS)
            {
                r.Goal = "plant"; r.WorkLeft = 0; r.Path = null;
                return;
            }
            MoveRaiderToward(z, r, target.Tx + 1.0, target.Ty + 1.0, rd.Speed, DT);
        }
    }
}

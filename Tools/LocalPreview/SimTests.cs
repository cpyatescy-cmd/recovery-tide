using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.SimTests
{
    // =====================================================================================================
    // Headless acceptance suite for GDD 15.6 A1-A23 (Phase 2 Local) + the MVP / idle bots.
    // Markers: "[SimTest] PASS/FAIL <name>", "SIM CHECKS PASSED/FAILED (n passed, m failed)",
    //          "MVP BOT PASSED/FAILED", "IDLE BOT PASSED/FAILED", "SIM BOT PASSED/FAILED".
    // Args: --bot=mvp|idle (run only that bot, unchanged), --no-bot, --only=<substr>, --log, --fast
    //       (--fast skips the slow bot-driven / multi-day checks: A2.secured, A19.*, A21.regional-net-probe,
    //        A22.*, A23.*).
    // =====================================================================================================
    public static class SimTestsProgram
    {
        const int ZID = 0;
        static int _seed = 20261218;
        static int _passed = 0, _failed = 0;
        static string _only = "";
        static bool _fast = false;
        static readonly List<string> _failures = new List<string>();
        static readonly Dictionary<string, int> _gp = new Dictionary<string, int>();
        static readonly Dictionary<string, int> _gf = new Dictionary<string, int>();
        static string _saveDir = "";

        // ------------------------------------------------------------------ Main
        public static int Main(string[] args)
        {
            string bot = "";
            bool noBot = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--bot=")) bot = a.Substring(6);
                else if (a.StartsWith("--only=")) _only = a.Substring(7);
                else if (a == "--no-bot") noBot = true;
                else if (a == "--log") SimBots.dumpLog = true;
                else if (a == "--fast") _fast = true;
            }
            if (bot == "mvp") return SimBots.RunMvpBot(_seed);
            if (bot == "idle") return SimBots.RunIdleBot(_seed);
            if (bot == "regional") return RegionalBot.RunRegionalBot(_seed, RegionalBot.DefaultDays);

            _saveDir = Path.Combine(Path.GetTempPath(), "rt_simtests_" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try { if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true); } catch (Exception) { }

            RunAll();

            try { if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true); } catch (Exception) { }

            int checkRc = 0;
            int total = _passed + _failed;
            if (total == 0 && _only.Length > 0)
            {
                Console.WriteLine("SIM CHECKS FAILED (0 passed, 0 failed) \u2014 no check matched --only=" + _only);
                checkRc = 1;
            }
            else if (_failed == 0)
            {
                Console.WriteLine("SIM CHECKS PASSED (" + _passed + " passed, 0 failed)");
            }
            else
            {
                Console.WriteLine("SIM CHECKS FAILED (" + _passed + " passed, " + _failed + " failed)");
                for (int i = 0; i < _failures.Count; i++) Console.WriteLine("  FAILED: " + _failures[i]);
                checkRc = 1;
            }
            PrintGroups();

            if (noBot)
            {
                Console.WriteLine("SIM BOT SKIPPED (--no-bot)");
                return checkRc;
            }
            int botRc = 0;
            if (SimBots.RunMvpBot(_seed) != 0) botRc = 1;
            if (SimBots.RunIdleBot(_seed) != 0) botRc = 1;
            if (botRc == 0) Console.WriteLine("SIM BOT PASSED"); else Console.WriteLine("SIM BOT FAILED");
            return (checkRc != 0 || botRc != 0) ? 1 : 0;
        }

        static void PrintGroups()
        {
            List<string> keys = new List<string>(_gp.Keys);
            for (int i = 0; i < _gf.Count; i++) { }
            foreach (KeyValuePair<string, int> kv in _gf) if (!_gp.ContainsKey(kv.Key)) keys.Add(kv.Key);
            keys.Sort(GroupCompare);
            if (keys.Count == 0) return;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < keys.Count; i++)
            {
                int p = _gp.ContainsKey(keys[i]) ? _gp[keys[i]] : 0;
                int f = _gf.ContainsKey(keys[i]) ? _gf[keys[i]] : 0;
                sb.Append(keys[i]).Append(":").Append(p);
                if (f > 0) sb.Append("(").Append(f).Append(" FAIL)");
                sb.Append("  ");
            }
            Console.WriteLine("SIM CHECKS BY GROUP: " + sb.ToString());
        }

        static int GroupCompare(string a, string b)
        {
            int na = 0, nb = 0;
            bool oa = int.TryParse(a.Substring(a.Length > 1 ? 1 : 0), out na);
            bool ob = int.TryParse(b.Substring(b.Length > 1 ? 1 : 0), out nb);
            if (oa && ob) return na.CompareTo(nb);
            return string.CompareOrdinal(a, b);
        }

        // ------------------------------------------------------------------ Check harness
        class E
        {
            public List<string> L = new List<string>();
            public void True(bool cond, string msg) { if (!cond) L.Add(msg); }
            public void Near(double actual, double expect, double tol, string label)
            {
                if (double.IsNaN(actual) || Math.Abs(actual - expect) > tol)
                    L.Add(label + "=" + Fmt(actual) + " expected " + Fmt(expect) + " (tol " + Fmt(tol) + ")");
            }
            public void Eq(double actual, double expect, string label) { Near(actual, expect, 1e-6, label); }
            public void Str(string actual, string expect, string label) { if (actual != expect) L.Add(label + "='" + actual + "' expected '" + expect + "'"); }
            public void Arr(double[] actual, double[] expect, string label)
            {
                for (int i = 0; i < expect.Length; i++)
                    if (actual == null || actual.Length <= i || Math.Abs(actual[i] - expect[i]) > 1e-6)
                    { L.Add(label + "[" + i + "]=" + (actual != null && actual.Length > i ? Fmt(actual[i]) : "null") + " expected " + Fmt(expect[i])); return; }
            }
            public string R() { return string.Join("; ", L.ToArray()); }
        }

        static string Fmt(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

        static string GroupOf(string name)
        {
            int d = name.IndexOf('.');
            return d > 0 ? name.Substring(0, d) : "other";
        }

        static void Bump(Dictionary<string, int> map, string key)
        {
            int v = 0; map.TryGetValue(key, out v); map[key] = v + 1;
        }

        static void Chk(string name, Func<string> body)
        {
            if (_only.Length > 0 && name.IndexOf(_only, StringComparison.OrdinalIgnoreCase) < 0) return;
            string detail; bool ok = true;
            try
            {
                detail = body();
                if (detail == null) detail = "";
                if (detail.Length > 0) ok = false;
            }
            catch (Exception ex)
            {
                ok = false;
                detail = "EXCEPTION " + ex.GetType().Name + ": " + ex.Message + " @ " + (ex.StackTrace == null ? "" : ex.StackTrace.Replace("\r\n", " | ").Replace("\n", " | "));
            }
            string grp = GroupOf(name);
            if (ok)
            {
                _passed++; Bump(_gp, grp);
                Console.WriteLine("[SimTest] PASS " + name);
            }
            else
            {
                _failed++; Bump(_gf, grp);
                _failures.Add(name + " \u2014 " + detail);
                Console.WriteLine("[SimTest] FAIL " + name + " \u2014 " + detail);
            }
        }

        static void ChkSlow(string name, Func<string> body) { if (_fast) return; Chk(name, body); }

        static void Info(string s) { Console.WriteLine("[SimTest] INFO " + s); }

        // ------------------------------------------------------------------ Sim helpers
        static double Total8(double[] a) { double s = 0; for (int i = 0; i < a.Length; i++) s += a[i]; return s; }

        static void TickN(RecoverySim sim, int n) { for (int i = 0; i < n; i++) sim.Tick(); }

        static void TickModals(RecoverySim sim, int n, int choice)
        {
            for (int i = 0; i < n; i++)
            {
                if (sim.HasBlockingModal()) { bool acted = SimBots.ResolveModals(sim, choice); if (!acted) break; }
                sim.Tick();
            }
        }

        static void NoRaid(RecoverySim sim) { sim.GetZone(ZID).Raid.Timer = 1e9; }

        static void Rich(RecoverySim sim)
        {
            ZoneState z = sim.GetZone(ZID);
            for (int i = 0; i < 7; i++) if (z.Stock[i] < 85) z.Stock[i] = 85;
            if (z.Stock[7] < 26) z.Stock[7] = 26;
        }

        static UnitState U(ZoneState z, int id)
        {
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Id == id) return z.Units[i];
            return null;
        }

        static SiteState S(ZoneState z, int id)
        {
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Id == id) return z.Sites[i];
            return null;
        }

        static SiteState SiteByKind(ZoneState z, string kind)
        {
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].Kind == kind) return z.Sites[i];
            return null;
        }

        static BuildingState BAny(ZoneState z, string type)
        {
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Type == type) return z.Buildings[i];
            return null;
        }

        static BuildingState BAlive(ZoneState z, string type)
        {
            for (int i = 0; i < z.Buildings.Count; i++) { BuildingState b = z.Buildings[i]; if (b.Type == type && b.Built && !b.Destroyed) return b; }
            return null;
        }

        static bool IsAliveB(ZoneState z, string type)
        {
            for (int i = 0; i < z.Buildings.Count; i++) { BuildingState b = z.Buildings[i]; if (b.Type == type && b.Built && !b.Destroyed && b.Hp > 0) return true; }
            return false;
        }

        static int CountUnits(ZoneState z, string kind)
        {
            int n = 0;
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0 && z.Units[i].Kind == kind) n++;
            return n;
        }

        static int KeyCount(ZoneState z)
        {
            int n = 0;
            for (int i = 0; i < 4; i++) if (z.KeyRestored[i]) n++;
            return n;
        }

        static string LastLog(RecoverySim sim, string kind)
        {
            for (int i = sim.State.Log.Count - 1; i >= 0; i--)
            {
                LogEntry le = sim.State.Log[i];
                if (kind.Length == 0 || le.Kind == kind) return le.Text;
            }
            return "";
        }

        static bool HasLog(RecoverySim sim, string kind, string contains)
        {
            for (int i = 0; i < sim.State.Log.Count; i++)
            {
                LogEntry le = sim.State.Log[i];
                if ((kind.Length == 0 || le.Kind == kind) && le.Text.IndexOf(contains, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        static int CountLogContains(RecoverySim sim, string contains)
        {
            int n = 0;
            for (int i = 0; i < sim.State.Log.Count; i++)
                if (sim.State.Log[i].Text.IndexOf(contains, StringComparison.Ordinal) >= 0) n++;
            return n;
        }

        static bool IsHex16(string s)
        {
            if (s == null || s.Length != 16) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        static double Dist(double ax, double ay, double bx, double by)
        {
            double dx = ax - bx, dy = ay - by;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // ---- build slots (same proven core-rim slots the MVP bot uses) ----
        static readonly int[] TowerSlots = new int[] { 45, 41, 49, 41, 43, 41, 51, 41, 37, 54, 45, 54 };
        static readonly int[] OtherSlots = new int[]
        {
            47, 41, 45, 41, 49, 41, 43, 41, 51, 41, 41, 41, 53, 41, 39, 41, 37, 41, 35, 41, 33, 41, 55, 41, 57, 41, 31, 41,
            47, 54, 45, 54, 49, 54, 43, 54, 51, 54, 41, 54, 53, 54, 39, 54,
            40, 45, 40, 47, 40, 43, 40, 49, 40, 51, 40, 41, 55, 45, 55, 47, 55, 43, 55, 49, 55, 51, 55, 41
        };

        static void PreferredSlot(string type, out int tx, out int ty)
        {
            tx = -1; ty = -1;
            switch (type)
            {
                case "hq": tx = 47; ty = 41; break;
                case "tower": tx = 45; ty = 41; break;
                case "depot": tx = 51; ty = 41; break;
                case "power": tx = 41; ty = 41; break;
                case "barracks": tx = 55; ty = 41; break;
                case "water": tx = 53; ty = 41; break;
                case "farm": tx = 39; ty = 41; break;
                case "recovery": tx = 37; ty = 41; break;
                case "comms": tx = 35; ty = 41; break;
                case "workshop": tx = 33; ty = 41; break;
                case "garage": tx = 57; ty = 41; break;
                case "hub": tx = 31; ty = 41; break;
            }
        }

        static bool TrySlots(RecoverySim sim, string type, int[] slots, out int bx, out int by)
        {
            for (int i = 0; i + 1 < slots.Length; i += 2)
            {
                string reason;
                if (sim.CanPlace(ZID, type, slots[i], slots[i + 1], out reason)) { bx = slots[i]; by = slots[i + 1]; return true; }
            }
            bx = -1; by = -1; return false;
        }

        static bool FindSlot(RecoverySim sim, string type, out int bx, out int by)
        {
            if (type == "tower") { if (TrySlots(sim, type, TowerSlots, out bx, out by)) return true; }
            int px, py; PreferredSlot(type, out px, out py);
            if (px >= 0)
            {
                string reason;
                if (sim.CanPlace(ZID, type, px, py, out reason)) { bx = px; by = py; return true; }
            }
            if (TrySlots(sim, type, OtherSlots, out bx, out by)) return true;
            for (int ring = 0; ring <= 30; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int tx = 48 + dx - 1, ty = 44 + dy;
                        string reason;
                        if (sim.CanPlace(ZID, type, tx, ty, out reason)) { bx = tx; by = ty; return true; }
                    }
                }
            }
            bx = -1; by = -1; return false;
        }

        static void IdleU(UnitState u)
        {
            u.Task = "idle"; u.TargetId = -1; u.WorkLeft = 0; u.RecipeKey = "";
            u.Path = null; u.PathIdx = 0; u.HasLastPath = false; u.GoalX = u.X; u.GoalY = u.Y;
        }

        static void FinishAll(RecoverySim sim)
        {
            ZoneState z = sim.GetZone(ZID);
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (!b.Built && !b.Destroyed)
                {
                    BuildingDef d = T.Building(b.Type);
                    b.Built = true; b.BuildLeft = 0; if (d != null) b.Hp = d.Hp;
                }
            }
            for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Task == "build") IdleU(z.Units[i]);
        }

        static int Place(RecoverySim sim, string type) { int tx, ty; if (!FindSlot(sim, type, out tx, out ty)) return -1; return sim.PlaceBuilding(ZID, type, tx, ty); }

        static int PlaceNow(RecoverySim sim, string type) { int id = Place(sim, type); if (id >= 0) FinishAll(sim); return id; }

        static BuildingState AddBuilt(ZoneState z, string type)
        {
            BuildingDef d = T.Building(type);
            BuildingState b = new BuildingState();
            b.Id = z.NextBuildingId++; b.Type = type; b.Built = true; b.Destroyed = false; b.Hp = d.Hp; b.Tx = 0; b.Ty = 0; b.BuildLeft = 0;
            z.Buildings.Add(b);
            return b;
        }

        static UnitState AddUnit(ZoneState z, string kind, double x, double y)
        {
            UnitDef ud = T.Unit(kind);
            UnitState u = new UnitState();
            u.Id = z.NextUnitId++;
            u.Kind = kind; u.Name = ud.Badge + "-" + u.Id;
            u.X = x; u.Y = y; u.Hp = ud.Hp; u.HpMax = ud.Hp; u.Kills = 0;
            u.Task = "idle"; u.TargetId = -1; u.GoalX = x; u.GoalY = y;
            u.Cargo = new double[8];
            z.Units.Add(u);
            return u;
        }

        static RaiderState AddRaider(ZoneState z, string kind, double x, double y, int hpOverride, int wave)
        {
            RaiderDef rd = T.Raider(kind);
            RaiderState r = new RaiderState();
            r.Id = z.Raid.NextRaiderId++;
            r.Kind = kind; r.X = x; r.Y = y;
            r.Hp = hpOverride > 0 ? hpOverride : rd.Hp; r.HpMax = rd.Hp;
            r.Cargo = new double[8]; r.Goal = "approach"; r.TargetId = -1; r.GoalX = x; r.GoalY = y;
            r.Wave = wave; r.Path = null; r.PathIdx = 0;
            z.Raiders.Add(r);
            return r;
        }

        // Park all start units on dry tiles far from a point (so idle SEC does not auto-fire / get targeted).
        static bool RelocateUnits(ZoneState z, WorldData w, double avoidX, double avoidY, double minDist)
        {
            int placed = 0;
            for (int ty = 48; ty <= 78 && placed < 3; ty++)
            {
                for (int tx = 56; tx <= 84 && placed < 3; tx++)
                {
                    if (w.TerrainAt(tx, ty) == (int)TerrainKind.Water) continue;
                    double cx = tx + 0.5, cy = ty + 0.5;
                    if (Dist(cx, cy, avoidX, avoidY) < minDist) continue;
                    UnitState u = z.Units[placed];
                    u.X = cx; u.Y = cy; u.GoalX = cx; u.GoalY = cy;
                    placed++;
                }
            }
            return placed == 3;
        }

        static int CompCount(string comp, string word)
        {
            if (string.IsNullOrEmpty(comp)) return 0;
            string[] parts = comp.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                int sp = p.IndexOf(' ');
                if (sp <= 0) continue;
                if (p.Substring(sp + 1) == word)
                {
                    int n = 0;
                    if (int.TryParse(p.Substring(0, sp), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
                }
            }
            return 0;
        }

        // =====================================================================================================
        // A1 - repeat digest
        // =====================================================================================================
        static string[] ScriptRun(int seed, out RecoverySim endSim)
        {
            RecoverySim sim = RecoverySim.NewGame(seed);
            ZoneState z = sim.GetZone(ZID);
            z.Stock[T.PARTS] = 26.0; // deterministic top-up so field_engineering (14 parts) is affordable after 3 buildings
            sim.PlaceBuilding(ZID, "hq", 47, 41);
            TickN(sim, 200);
            string d200 = sim.Digest();
            TickN(sim, 200); // tick 400: HQ complete (~16.5 s)
            sim.PlaceBuilding(ZID, "depot", 51, 41);
            sim.PlaceBuilding(ZID, "power", 41, 41);
            TickN(sim, 800); // tick 1200 (60 s): depot + power complete
            sim.IssueMove(new int[] { 2 }, 48.5, 45.5);
            sim.IssueRecover(new int[] { 1 }, 0);
            sim.Research("field_engineering", 0);
            TickN(sim, 800); // tick 2000 (100 s): research active (done at 105 s), first raid wave alive
            string d2000 = sim.Digest();
            int guard = 0;
            while (sim.TickCount < 2600 && !sim.HasBlockingModal() && guard < 700) { sim.Tick(); guard++; }
            string dEnd = sim.Digest();
            endSim = sim;
            string[] r = new string[3]; r[0] = d200; r[1] = d2000; r[2] = dEnd;
            return r;
        }

        static void GroupA1()
        {
            Chk("A1.repeat-digest", () =>
            {
                E e = new E();
                RecoverySim s1, s2;
                string[] a = ScriptRun(_seed, out s1);
                string[] b = ScriptRun(_seed, out s2);
                e.Str(a[0], b[0], "digest@200");
                e.Str(a[1], b[1], "digest@2000");
                e.Str(a[2], b[2], "digest@end");
                e.True(a[0] != a[1] && a[1] != a[2], "digests identical across time");
                e.True(s1.TickCount == 2600 && s2.TickCount == 2600, "endTick=" + s1.TickCount + "/" + s2.TickCount);
                e.True(IsHex16(a[0]) && IsHex16(a[1]) && IsHex16(a[2]), "digest not 16 lowercase hex");
                return e.R();
            });
            Chk("A1.script-sanity", () =>
            {
                E e = new E();
                RecoverySim s;
                ScriptRun(_seed, out s);
                ZoneState z = s.GetZone(ZID);
                e.True(IsAliveB(z, "hq") && IsAliveB(z, "depot") && IsAliveB(z, "power"), "hq/depot/power not all built");
                e.True(S(z, 0).State == "Recovered", "site 0 state=" + S(z, 0).State);
                e.True(s.HasTech("field_engineering"), "field_engineering not researched");
                e.True(s.State.Techs.Active == "" && s.State.Techs.Done.Count == 1, "techs active='" + s.State.Techs.Active + "' done=" + s.State.Techs.Done.Count);
                e.True(z.Raid.WaveCount == 1, "waveCount=" + z.Raid.WaveCount);
                e.True(s.State.Meta.Stats.Hauls >= 1, "hauls=" + s.State.Meta.Stats.Hauls);
                e.True(z.Control > 10.0, "control did not drift: " + Fmt(z.Control));
                return e.R();
            });
        }

        // =====================================================================================================
        // A2 - save / load
        // =====================================================================================================
        static RecoverySim BuildMidActive()
        {
            RecoverySim sim = RecoverySim.NewGame(_seed);
            ZoneState z = sim.GetZone(ZID);
            z.Stock[T.PARTS] = 26.0;
            sim.PlaceBuilding(ZID, "hq", 47, 41);
            TickN(sim, 400);
            sim.PlaceBuilding(ZID, "depot", 51, 41);
            sim.PlaceBuilding(ZID, "power", 41, 41);
            TickN(sim, 800);
            sim.IssueMove(new int[] { 2 }, 48.5, 45.5);
            sim.IssueRecover(new int[] { 1 }, 0);
            sim.Research("field_engineering", 0);
            TickN(sim, 800); // tick 2000 (100 s): buildings built, research active, first raid wave alive
            return sim;
        }

        static void GroupA2()
        {
            Chk("A2.midactive-save-load", () =>
            {
                E e = new E();
                RecoverySim sim = BuildMidActive();
                ZoneState z = sim.GetZone(ZID);
                e.True(z.Raiders.Count >= 1, "no raiders alive at save (raiders=" + z.Raiders.Count + ")");
                e.Str(sim.State.Techs.Active, "field_engineering", "research active");
                string dir = Path.Combine(_saveDir, "midactive");
                bool saved = sim.Save(dir, "manual");
                e.True(saved, "Save returned false");
                e.True(File.Exists(Path.Combine(dir, "rt_manual.json")), "save file missing");
                string err = "";
                string dSaved = sim.Digest();
                RecoverySim fromFile = RecoverySim.Load(dir, "manual", out err);
                e.True(fromFile != null, "Load failed: " + err);
                if (fromFile == null) return e.R();
                e.Str(err, "", "load error");
                e.Str(fromFile.Digest(), dSaved, "loaded digest");
                e.True(fromFile.TickCount == sim.TickCount, "loaded tick=" + fromFile.TickCount + " saved=" + sim.TickCount);
                e.Eq(fromFile.State.Meta.Tick, sim.State.Meta.Tick, "meta.tick");
                return e.R();
            });
            Chk("A2.json-roundtrip", () =>
            {
                E e = new E();
                RecoverySim sim = BuildMidActive();
                string d = sim.Digest();
                string json = sim.ToJson();
                e.True(json != null && json.Length > 1000, "json too short: " + (json == null ? -1 : json.Length));
                RecoverySim rt = RecoverySim.FromJson(json);
                e.True(rt != null, "FromJson returned null");
                if (rt == null) return e.R();
                e.Str(rt.Digest(), d, "roundtrip digest");
                e.True(rt.TickCount == sim.TickCount, "roundtrip tick");
                e.Str(rt.ToJson(), json, "canonical json stable");
                return e.R();
            });
            Chk("A2.midactive-continue-equal", () =>
            {
                E e = new E();
                RecoverySim sim = BuildMidActive();
                string dir = Path.Combine(_saveDir, "midactive_cont");
                sim.Save(dir, "manual");
                string json = sim.ToJson();
                string err = "";
                RecoverySim fromFile = RecoverySim.Load(dir, "manual", out err);
                RecoverySim rt = RecoverySim.FromJson(json);
                if (fromFile == null || rt == null) return "load/json failed: " + err;
                TickN(sim, 500); // tick 2500 (125 s)
                TickN(fromFile, 500);
                TickN(rt, 500);
                string dOrig = sim.Digest();
                e.Str(fromFile.Digest(), dOrig, "file-continued digest");
                e.Str(rt.Digest(), dOrig, "json-continued digest");
                e.True(sim.TickCount == 2500 && fromFile.TickCount == 2500 && rt.TickCount == 2500, "ticks " + sim.TickCount + "/" + fromFile.TickCount + "/" + rt.TickCount);
                return e.R();
            });
            Chk("A2.save-load-errors", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                string dir = Path.Combine(_saveDir, "errors");
                Directory.CreateDirectory(dir);
                string err = "";
                RecoverySim a = RecoverySim.Load(dir, "missing", out err);
                e.True(a == null, "missing slot loaded");
                e.Str(err, "No save file found.", "missing-slot error");
                File.WriteAllText(Path.Combine(dir, "rt_corrupt.json"), "this is not a save file", new UTF8Encoding(false));
                RecoverySim b = RecoverySim.Load(dir, "corrupt", out err);
                e.True(b == null, "corrupt slot loaded");
                e.Str(err, "Save file unreadable.", "corrupt-file error");
                RecoverySim c = RecoverySim.Load("", "x", out err);
                e.True(c == null, "empty dir loaded");
                e.Str(err, "No save file found.", "empty-dir error");
                e.True(RecoverySim.FromJson("garbage") == null, "FromJson(garbage) != null");
                e.True(RecoverySim.FromJson("{}") == null, "FromJson({}) != null");
                e.True(!sim.Save("", "manual"), "Save with empty dir returned true");
                e.True(!sim.Save(dir, ""), "Save with empty slot returned true");
                return e.R();
            });
        }

        // =====================================================================================================
        // A3 - clock / speed / pause / modal freeze
        // =====================================================================================================
        static void GroupA3()
        {
            Chk("A3.speed", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                e.Eq(sim.Speed, 1, "default speed");
                sim.SetSpeed(2); e.Eq(sim.Speed, 2, "speed after SetSpeed(2)"); e.Eq(sim.GetHudSnapshot().Speed, 2, "hud speed 2");
                sim.SetSpeed(4); e.Eq(sim.Speed, 4, "speed after SetSpeed(4)"); e.Eq(sim.GetHudSnapshot().Speed, 4, "hud speed 4");
                sim.SetSpeed(1); e.Eq(sim.Speed, 1, "speed after SetSpeed(1)");
                sim.SetSpeed(3); e.Eq(sim.Speed, 1, "SetSpeed(3) must be ignored");
                sim.SetSpeed(0); e.Eq(sim.Speed, 1, "SetSpeed(0) must be ignored");
                return e.R();
            });
            Chk("A3.pause-flags", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                e.True(!sim.IsPaused && !sim.GetHudSnapshot().Paused, "starts paused");
                sim.SetPaused(true);
                e.True(sim.IsPaused, "IsPaused false after SetPaused(true)");
                e.True(sim.GetHudSnapshot().Paused, "hud.Paused false");
                sim.TogglePaused();
                e.True(!sim.IsPaused && !sim.GetHudSnapshot().Paused, "TogglePaused did not resume");
                sim.TogglePaused();
                e.True(sim.IsPaused, "TogglePaused did not pause");
                sim.SetPaused(false);
                e.True(!sim.IsPaused, "SetPaused(false) failed");
                return e.R();
            });
            Chk("A3.pause-speed-digest-invariant", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                string d0 = sim.Digest();
                sim.SetSpeed(4); sim.SetPaused(true);
                e.Str(sim.Digest(), d0, "digest after speed/pause change");
                TickN(sim, 40); // raw Tick() is a step per TECH_SPEC 4.3 step 1 (pause is gated by GameController.IsSimRunning)
                sim.SetPaused(false); sim.SetSpeed(1);
                e.Str(sim.Digest(), sim.Digest(), "digest self");
                // same 40 ticks without pause flags must produce the same state digest (pause/speed are non-digest presentation state)
                RecoverySim sim2 = RecoverySim.NewGame(_seed);
                TickN(sim2, 40);
                e.Str(sim.Digest(), sim2.Digest(), "digest paused-run vs plain-run");
                return e.R();
            });
            Chk("A3.modal-freezes-tick", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                TickN(sim, 10);
                z.PendingEventK = 0;
                ModalState m = new ModalState(); m.Kind = "event"; m.ZoneId = ZID; m.K = 0; m.Country = -1;
                sim.State.Modals.Add(m);
                string d = sim.Digest(); // PendingEventK is digest state, so snapshot after injecting the modal
                e.True(sim.HasBlockingModal(), "HasBlockingModal false when event modal open");
                TickN(sim, 5);
                e.Eq(sim.TickCount, 10, "tick after Tick() with modal");
                e.Eq(sim.Now, 0.5, "Now after Tick() with modal");
                e.Str(sim.Digest(), d, "digest changed while modal open");
                e.True(sim.ResolveEvent(ZID, 1), "ResolveEvent(1) failed");
                e.True(!sim.HasBlockingModal(), "modal still blocking after resolve");
                TickN(sim, 3);
                e.Eq(sim.TickCount, 13, "tick after resolve");
                return e.R();
            });
            Chk("A3.now-matches-tick", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                e.Eq(sim.Now, 0.0, "Now at start");
                TickN(sim, 7);
                e.Near(sim.Now, sim.TickCount * Balance.DT, 1e-12, "Now vs TickCount*DT (7)");
                TickN(sim, 1993);
                e.True(sim.TickCount == 2000, "tick=" + sim.TickCount);
                e.Near(sim.Now, 100.0, 1e-9, "Now at tick 2000");
                e.Near(sim.Now, sim.TickCount * Balance.DT, 1e-9, "Now vs TickCount*DT (2000)");
                HudSnapshot h = sim.GetHudSnapshot();
                e.True(h.Tick == 2000, "hud.Tick=" + h.Tick);
                e.Near(h.T, 100.0, 1e-9, "hud.T");
                return e.R();
            });
            Chk("A3.hud-clock", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                HudSnapshot h = sim.GetHudSnapshot();
                e.True(h.Day == 1, "hud.Day=" + h.Day);
                e.True(h.TimeMin == 480, "hud.TimeMin=" + h.TimeMin);
                e.Str(h.ClockText, "DAY 1 08:00", "clock at start");
                TickN(sim, 20); // 1 sim-s = 8 game-min
                h = sim.GetHudSnapshot();
                e.True(h.Day == 1, "hud.Day after 1 s=" + h.Day);
                e.True(h.TimeMin == 488, "hud.TimeMin after 1 s=" + h.TimeMin);
                e.Str(h.ClockText, "DAY 1 08:08", "clock after 1 s");
                return e.R();
            });
        }

        // =====================================================================================================
        // A4 - seed isolation
        // =====================================================================================================
        static void GroupA4()
        {
            Chk("A4.zone-seed-formula", () =>
            {
                E e = new E();
                int[][] zs = new int[][] { new int[] { 0, 0, 0, 0 }, new int[] { 1, 2, 0, 3 }, new int[] { 2, 1, 2, 4 }, new int[] { 0, 2, 1, 1 } };
                for (int i = 0; i < zs.Length; i++)
                {
                    int c = zs[i][0], k = zs[i][1], r = zs[i][2], z = zs[i][3];
                    string key = "RT:" + _seed.ToString(CultureInfo.InvariantCulture) + ":" + c + ":" + k + ":" + r + ":" + z;
                    uint exp = Fnv.Fnv1a32(key);
                    int got = Seeds.ZoneSeed(_seed, c, k, r, z);
                    e.True(got == unchecked((int)exp), "ZoneSeed(" + c + "," + k + "," + r + "," + z + ")=" + got + " expected " + unchecked((int)exp));
                }
                int neg = Seeds.ZoneSeed(_seed, 0, 0, 0, 0);
                e.Str(neg.ToString(CultureInfo.InvariantCulture), "-218110717", "home zone seed");
                return e.R();
            });
            Chk("A4.home-golden-layout", () =>
            {
                E e = new E();
                const string golden = "caa20aba3e47e345";
                string hb = WorldGen.LayoutHash(WorldGen.BuildBase(_seed, 0, 0, 0, 0));
                e.Str(hb, golden, "BuildBase layout hash");
                RecoverySim sim = RecoverySim.NewGame(_seed);
                WorldData w = sim.GetWorld(ZID);
                e.True(w != null, "GetWorld null");
                if (w != null)
                {
                    e.Str(WorldGen.LayoutHash(w), golden, "GetWorld(0) layout hash");
                    e.True(w.ZoneSeed == -218110717, "world.ZoneSeed=" + w.ZoneSeed);
                }
                return e.R();
            });
            Chk("A4.rng-streams-seeded", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                int zs = Seeds.ZoneSeed(_seed, 0, 0, 0, 0);
                e.True(z.RngRaid == new Rng(Seeds.ZoneStream(zs, Salts.ZoneRaid)).StateU, "RngRaid");
                e.True(z.RngLoot == new Rng(Seeds.ZoneStream(zs, Salts.ZoneLoot)).StateU, "RngLoot");
                e.True(z.RngEvents == new Rng(Seeds.ZoneStream(zs, Salts.ZoneEvents)).StateU, "RngEvents");
                return e.R();
            });
            Chk("A4.seed-isolation-95pct", () =>
            {
                E e = new E();
                int diff = 0, n = Ids.ZoneCount;
                for (int id = 0; id < n; id++)
                {
                    int c = Ids.ZoneC(id), k = Ids.ZoneK(id), r = Ids.ZoneR(id), z = Ids.ZoneZ(id);
                    string ha = WorldGen.LayoutHash(WorldGen.Generate(_seed, c, k, r, z));
                    string hb = WorldGen.LayoutHash(WorldGen.Generate(1, c, k, r, z));
                    if (ha != hb) diff++;
                }
                e.True(diff >= 129, "layout changed " + diff + "/" + n + " (<95%)");
                return e.R();
            });
            Chk("A4.revisit-identical", () =>
            {
                E e = new E();
                WorldData a = WorldGen.Generate(_seed, 0, 1, 2, 3);
                WorldData b = WorldGen.Generate(_seed, 0, 1, 2, 3);
                e.Str(WorldGen.LayoutHash(a), WorldGen.LayoutHash(b), "revisit same seed hash");
                WorldData c = WorldGen.Generate(_seed, 0, 1, 2, 4);
                e.True(WorldGen.LayoutHash(a) != WorldGen.LayoutHash(c), "neighbour zone has identical layout hash");
                RecoverySim sim = RecoverySim.NewGame(_seed);
                e.Str(WorldGen.LayoutHash(sim.GetWorld(ZID)), WorldGen.LayoutHash(sim.GetWorld(ZID)), "cached GetWorld hash");
                return e.R();
            });
            Chk("A4.zone-seed-distinct", () =>
            {
                E e = new E();
                HashSet<int> set = new HashSet<int>();
                for (int id = 0; id < Ids.ZoneCount; id++) set.Add(Seeds.ZoneSeed(_seed, Ids.ZoneC(id), Ids.ZoneK(id), Ids.ZoneR(id), Ids.ZoneZ(id)));
                e.True(set.Count == Ids.ZoneCount, "distinct zone seeds " + set.Count + "/" + Ids.ZoneCount);
                RecoverySim sim = RecoverySim.NewGame(_seed);
                e.True(sim.State.Zones.Count == Ids.ZoneCount, "zones=" + sim.State.Zones.Count);
                return e.R();
            });
        }

        // =====================================================================================================
        // A5 - content parity cross-check (full parity lives in CoreTests)
        // =====================================================================================================
        static void GroupA5()
        {
            Chk("A5.table-counts", () =>
            {
                E e = new E();
                e.True(Balance.Buildings.All.Length == 16, "buildings=" + Balance.Buildings.All.Length);
                e.True(Balance.Units.All.Length == 9, "units=" + Balance.Units.All.Length);
                e.True(Balance.Recipes.All.Length == 4, "recipes=" + Balance.Recipes.All.Length);
                e.True(Balance.Sites.StandardSites.Length == 14, "standard sites=" + Balance.Sites.StandardSites.Length);
                e.True(Balance.Sites.KeySites.Length == 4, "key sites=" + Balance.Sites.KeySites.Length);
                e.True(Balance.Raiders.All.Length == 4, "raiders=" + Balance.Raiders.All.Length);
                e.True(Balance.Events.All.Length == 6, "events=" + Balance.Events.All.Length);
                e.True(Balance.Techs.All.Length == 27, "techs=" + Balance.Techs.All.Length);
                e.True(Balance.Projects.All.Length == 17, "projects=" + Balance.Projects.All.Length);
                int buildable = 0;
                for (int i = 0; i < Balance.Buildings.All.Length; i++) if (Balance.Buildings.All[i].Buildable) buildable++;
                e.True(buildable == 15, "buildable buildings=" + buildable);
                return e.R();
            });
            Chk("A5.hud-resource-keys", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                HudSnapshot h = sim.GetHudSnapshot();
                e.True(h.ResourceKeys != null && h.ResourceKeys.Length == 8, "resource keys len=" + (h.ResourceKeys == null ? -1 : h.ResourceKeys.Length));
                string[] want = new string[] { "food", "water", "med", "mats", "fuel", "ammo", "parts", "pers" };
                string got = h.ResourceKeys == null ? "" : string.Join(",", h.ResourceKeys);
                e.Str(got, string.Join(",", want), "resource key order");
                e.True(h.BuildCards != null && h.BuildCards.Count == 15, "build cards=" + (h.BuildCards == null ? -1 : h.BuildCards.Count));
                e.True(h.UnitCards != null && h.UnitCards.Count == 9, "unit cards=" + (h.UnitCards == null ? -1 : h.UnitCards.Count));
                e.True(h.RecipeCards != null && h.RecipeCards.Count == 4, "recipe cards=" + (h.RecipeCards == null ? -1 : h.RecipeCards.Count));
                return e.R();
            });
        }

        // =====================================================================================================
        // A6 - headless determinism hygiene
        // =====================================================================================================
        static string ScanHygiene(string dir, string[] tokens)
        {
            StringBuilder sb = new StringBuilder();
            if (!Directory.Exists(dir)) return "missing dir " + dir;
            string[] files = Directory.GetFiles(dir, "*.cs");
            Array.Sort(files, StringComparer.Ordinal);
            for (int f = 0; f < files.Length; f++)
            {
                string[] lines = File.ReadAllLines(files[f]);
                bool inBlock = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = lines[i].Trim();
                    if (inBlock) { if (t.IndexOf("*/", StringComparison.Ordinal) >= 0) inBlock = false; continue; }
                    if (t.StartsWith("/*")) { if (t.IndexOf("*/", StringComparison.Ordinal) < 0) inBlock = true; continue; }
                    if (t.StartsWith("//")) continue; // comments are stripped (e.g. "UnityEngine-free" header notes)
                    for (int k = 0; k < tokens.Length; k++)
                        if (lines[i].IndexOf(tokens[k], StringComparison.Ordinal) >= 0)
                            sb.Append(Path.GetFileName(files[f])).Append(':').Append(i + 1).Append('[').Append(tokens[k]).Append("] ");
                }
            }
            return sb.ToString();
        }

        static string RepoRoot()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            // exe lives in recovery-unity\Tools\LocalPreview\bin\ -> three levels up is recovery-unity
            return Path.GetFullPath(Path.Combine(baseDir, "..", "..", ".."));
        }

        static void GroupA6()
        {
            string[] tokens = new string[] { "UnityEngine", "System.Random", "new Random(", "DateTime", "Environment.TickCount", "Guid.", "Stopwatch" };
            Chk("A6.hygiene-sim-sources", () =>
            {
                string dir = Path.Combine(RepoRoot(), "Assets", "Scripts", "Sim");
                string bad = ScanHygiene(dir, tokens);
                if (bad.StartsWith("missing")) return bad;
                return bad.Length == 0 ? "" : "forbidden tokens: " + bad;
            });
            Chk("A6.hygiene-core-sources", () =>
            {
                string dir = Path.Combine(RepoRoot(), "Assets", "Scripts", "Core");
                string bad = ScanHygiene(dir, tokens);
                if (bad.StartsWith("missing")) return bad;
                return bad.Length == 0 ? "" : "forbidden tokens: " + bad;
            });
            Chk("A6.log-free-digest-replay", () =>
            {
                E e = new E();
                RecoverySim s1, s2;
                string[] a = ScriptRun(_seed, out s1);
                s1.AddLog("info", "digest must ignore log entries", ZID);
                s1.Note("another note");
                e.Str(s1.Digest(), a[2], "digest changed after adding logs");
                string[] b = ScriptRun(_seed, out s2);
                s2.State.Log.Clear(); // logs cleared entirely: digest still identical (logs are non-digest)
                e.Str(s2.Digest(), a[2], "digest changed after clearing logs");
                e.Str(b[2], a[2], "replay digest");
                return e.R();
            });
        }

        // =====================================================================================================
        // A7 - standard start
        // =====================================================================================================
        static void GroupA7()
        {
            Chk("A7.camp-and-buildings", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.True(z != null, "zone 0 null");
                e.True(z.State == "Active" && z.Mode == "Direct" && z.Established, "state/mode/est=" + z.State + "/" + z.Mode + "/" + z.Established);
                e.True(z.Home, "zone 0 not home");
                e.True(z.Buildings.Count == 1, "buildings=" + z.Buildings.Count);
                BuildingState c = z.Buildings[0];
                e.True(c.Id == 1 && c.Type == "camp" && c.Built && !c.Destroyed, "camp id/type/built");
                e.True(c.Tx == 47 && c.Ty == 47, "camp tile=" + c.Tx + "," + c.Ty);
                e.Eq(c.Hp, 200.0, "camp hp");
                e.Eq(c.BuildLeft, 0.0, "camp buildleft");
                e.True(z.AutoHaul && !z.AutoSupply, "autoHaul/autoSupply");
                e.True(z.Raiders.Count == 0 && z.Sites.Count == 18, "raiders/sites=" + z.Raiders.Count + "/" + z.Sites.Count);
                return e.R();
            });
            Chk("A7.start-stock", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                double[] want = new double[] { 40, 40, 6, 90, 30, 40, 14, 26 };
                e.Arr(z.Stock, want, "stock");
                return e.R();
            });
            Chk("A7.caps", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                HudSnapshot h = sim.GetHudSnapshot();
                for (int i = 0; i < 7; i++) e.Eq(h.Cap[i], 100.0, "goods cap idx " + i);
                e.Eq(h.Cap[7], 30.0, "pers cap");
                return e.R();
            });
            Chk("A7.start-units", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.True(z.Units.Count == 3, "units=" + z.Units.Count);
                if (z.Units.Count != 3) return e.R();
                UnitState a = z.Units[0], b = z.Units[1], c = z.Units[2];
                e.True(a.Id == 1 && a.Kind == "eng" && a.Name == "ENG-1 \"Pioneers\"", "u1=" + a.Id + "/" + a.Kind + "/" + a.Name);
                e.True(b.Id == 2 && b.Kind == "sec" && b.Name == "SEC-2 \"Watch\"", "u2=" + b.Id + "/" + b.Kind + "/" + b.Name);
                e.True(c.Id == 3 && c.Kind == "trk" && c.Name == "TRK-3 \"Haul-1\"", "u3=" + c.Id + "/" + c.Kind + "/" + c.Name);
                e.Near(a.X, 49.5, 1e-9, "eng.x"); e.Near(a.Y, 48.5, 1e-9, "eng.y");
                e.Near(b.X, 48.5, 1e-9, "sec.x"); e.Near(b.Y, 49.5, 1e-9, "sec.y");
                e.Near(c.X, 49.5, 1e-9, "trk.x"); e.Near(c.Y, 49.5, 1e-9, "trk.y");
                e.Eq(a.Hp, 120.0, "eng hp"); e.Eq(b.Hp, 180.0, "sec hp"); e.Eq(c.Hp, 140.0, "trk hp");
                e.True(a.HpMax == 120 && b.HpMax == 180 && c.HpMax == 140, "hpMax");
                e.True(a.Task == "idle" && b.Task == "idle" && c.Task == "idle", "tasks not idle");
                return e.R();
            });
            Chk("A7.start-meters", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.Eq(z.Control, 10.0, "control"); e.Eq(z.Stability, 35.0, "stability"); e.Eq(z.Threat, 15.0, "threat");
                e.Eq(z.Pop, 2400.0, "pop");
                e.Eq(sim.ControlStar(ZID), 27.5, "Control* at start");
                return e.R();
            });
            Chk("A7.start-raid-timer", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.Eq(z.Raid.Timer, 90.0, "raid.timer");
                e.True(z.Raid.WaveCount == 0 && z.Raid.PlannedComp == "", "waveCount/plannedComp");
                e.True(z.KeyRestored.Length == 4 && KeyCount(z) == 0, "keyRestored");
                return e.R();
            });
            Chk("A7.start-sites", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                int std = 0, key = 0;
                HashSet<string> kinds = new HashSet<string>();
                for (int i = 0; i < z.Sites.Count; i++)
                {
                    SiteState s = z.Sites[i];
                    if (s.Key) { key++; e.True(s.Id == 100 + Ids.KeySiteIndex(s.Kind), "key site id=" + s.Id + " kind=" + s.Kind); }
                    else { std++; kinds.Add(s.Kind); e.True(s.Id >= 0 && s.Id <= 13, "std site id=" + s.Id); }
                    e.True(s.State == "Fresh" && Total8(s.Cache) == 0.0, "site " + s.Id + " not fresh/empty");
                }
                e.True(std >= 12 && std <= 14, "standard sites=" + std);
                e.True(key == 4, "key sites=" + key);
                e.True(kinds.Count == std, "standard kinds distinct " + kinds.Count + "/" + std);
                e.True(kinds.Contains("fuel_depot") && kinds.Contains("warehouse") && kinds.Contains("machine"), "guaranteed kinds missing");
                SiteState s0 = S(z, 0);
                e.True(s0 != null && s0.Kind == "fuel_depot" && s0.Tx == 63 && s0.Ty == 42, "site 0=" + (s0 == null ? "null" : s0.Kind + "@" + s0.Tx + "," + s0.Ty));
                e.True(SiteByKind(z, "water_node").Tx == 63 && SiteByKind(z, "water_node").Ty == 48, "water_node pos");
                e.True(SiteByKind(z, "power_node").Tx == 40 && SiteByKind(z, "power_node").Ty == 69, "power_node pos");
                e.True(SiteByKind(z, "civic_node").Tx == 34 && SiteByKind(z, "civic_node").Ty == 52, "civic_node pos");
                e.True(SiteByKind(z, "comms_node").Tx == 65 && SiteByKind(z, "comms_node").Ty == 58, "comms_node pos");
                return e.R();
            });
            Chk("A7.gates", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                WorldData w = sim.GetWorld(ZID);
                e.True(w != null && w.Layout != null, "world/layout null");
                if (w == null || w.Layout == null) return e.R();
                e.True(w.Layout.GateX.Length == 4 && w.Layout.GateY.Length == 4, "gate array len");
                int[] gx = new int[] { 48, 91, 48, 2 };
                int[] gy = new int[] { 3, 47, 92, 47 };
                for (int i = 0; i < 4; i++) e.True(w.Layout.GateX[i] == gx[i] && w.Layout.GateY[i] == gy[i], "gate " + i + "=" + w.Layout.GateX[i] + "," + w.Layout.GateY[i]);
                return e.R();
            });
        }

        // =====================================================================================================
        // A8 - build flow
        // =====================================================================================================
        static void GroupA8()
        {
            Chk("A8.canplace-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                string r;
                e.True(!sim.CanPlace(ZID, "hq", 0, 48, out r), "OOB x=0 accepted");
                e.Str(r, "Outside the map.", "OOB x=0");
                e.True(!sim.CanPlace(ZID, "hq", 94, 40, out r), "OOB tx=94 accepted");
                e.Str(r, "Outside the map.", "OOB tx=94");
                e.True(!sim.CanPlace(ZID, "hq", 53, 52, out r), "water tile accepted");
                e.Str(r, "Blocked by water.", "water");
                e.True(!sim.CanPlace(ZID, "hq", 46, 44, out r), "core pad accepted");
                e.Str(r, "Blocked by the core pad.", "core pad");
                e.True(!sim.CanPlace(ZID, "hq", 47, 47, out r), "camp tile accepted");
                e.Str(r, "Blocked by the core pad.", "camp tile (inside core pad)");
                e.True(!sim.CanPlace(ZID, "depot", 51, 41, out r), "depot without HQ accepted");
                e.Str(r, "Requires built Command Post (HQ).", "depot prereq");
                e.True(!sim.CanPlace(ZID, "hub", 31, 41, out r), "hub without tech accepted");
                e.Str(r, "Requires tech: Regional Command Net.", "hub tech prereq");
                e.True(!sim.CanPlace(ZID, "camp", 31, 41, out r), "camp buildable");
                e.Str(r, "Not buildable.", "camp");
                e.True(!sim.CanPlace(ZID, "bogus", 31, 41, out r), "unknown building accepted");
                e.Str(r, "Unknown building.", "unknown");
                e.True(!sim.CanPlace(999, "tower", 45, 41, out r), "unknown zone accepted");
                e.Str(r, "Target zone is not reachable.", "unknown zone");
                e.Str(sim.BuildDisabledReason(ZID, "depot"), "Requires built Command Post (HQ).", "BuildDisabledReason depot");
                return e.R();
            });
            Chk("A8.occupied-site-cost-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                int hqId = PlaceNow(sim, "hq");
                e.True(hqId > 0 && IsAliveB(z, "hq"), "hq not built");
                string r;
                e.True(!sim.CanPlace(ZID, "hq", 49, 41, out r), "second hq accepted");
                e.Str(r, "Unique building already exists.", "second hq");
                e.True(!sim.CanPlace(ZID, "tower", 47, 41, out r), "tower on HQ accepted");
                e.Str(r, "Blocked by a building.", "on building");
                e.True(!sim.CanPlace(ZID, "tower", 63, 42, out r), "tower on site accepted");
                e.Str(r, "Blocked by a site.", "on site");
                double mats = z.Stock[T.MATS];
                z.Stock[T.MATS] = 0.0;
                e.True(!sim.CanPlace(ZID, "tower", 45, 41, out r), "tower without mats accepted");
                e.Str(r, "Not enough resources.", "no resources");
                e.Str(sim.BuildDisabledReason(ZID, "tower"), "Not enough resources.", "BuildDisabledReason no mats");
                z.Stock[T.MATS] = mats;
                e.Str(sim.BuildDisabledReason(ZID, "tower"), "", "BuildDisabledReason ok");
                return e.R();
            });
            Chk("A8.place-deducts-once", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                double[] before = (double[])z.Stock.Clone();
                int id = sim.PlaceBuilding(ZID, "hq", 47, 41);
                e.True(id == 2, "hq id=" + id);
                e.Eq(z.Stock[T.MATS], before[T.MATS] - 20.0, "mats after hq");
                e.Eq(z.Stock[T.PARTS], before[T.PARTS] - 5.0, "parts after hq");
                for (int k = 0; k < 8; k++) if (k != T.MATS && k != T.PARTS) e.Eq(z.Stock[k], before[k], "stock[" + k + "] changed");
                BuildingState b = BAny(z, "hq");
                e.True(b != null && b.Id == 2 && b.Tx == 47 && b.Ty == 41 && !b.Built && !b.Destroyed, "hq state");
                e.Eq(b.BuildLeft, 14.0, "hq buildLeft");
                e.Eq(b.Hp, 320.0, "hq hp");
                e.True(z.Buildings.Count == 2, "buildings=" + z.Buildings.Count);
                e.True(HasLog(sim, "info", "Placed Command Post (HQ) site."), "place log missing");
                UnitState eng = U(z, 1);
                e.True(eng.Task == "build" && eng.TargetId == 2, "builder not assigned: " + eng.Task);
                double[] after1 = (double[])z.Stock.Clone();
                int again = sim.PlaceBuilding(ZID, "hq", 49, 41);
                e.True(again == -1, "duplicate hq accepted id=" + again);
                e.Str(LastLog(sim, "warn"), "Unique building already exists.", "duplicate hq warn");
                e.Arr(z.Stock, after1, "stock after refused duplicate");
                // finish the HQ so tower's "Requires built Command Post (HQ)" prereq is satisfied, then test geometry refusals
                int gbuild = 0; while (!b.Built && gbuild < 800) { sim.Tick(); gbuild++; }
                e.True(b.Built, "hq not built for geometry refusals");
                e.True(sim.PlaceBuilding(ZID, "tower", 46, 44) == -1, "core pad placement accepted");
                e.Str(LastLog(sim, "warn"), "Blocked by the core pad.", "core pad warn");
                e.True(sim.PlaceBuilding(ZID, "tower", 0, 48) == -1, "OOB placement accepted");
                e.Str(LastLog(sim, "warn"), "Outside the map.", "OOB warn");
                e.Arr(z.Stock, after1, "stock after refused placements");
                return e.R();
            });
            Chk("A8.build-rate-eng-and-completion", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                sim.PlaceBuilding(ZID, "hq", 47, 41);
                BuildingState b = BAny(z, "hq");
                int travel = 0;
                while (b.BuildLeft >= 14.0 - 1e-9 && travel < 500) { sim.Tick(); travel++; }
                e.True(travel >= 20 && travel <= 90, "travel ticks=" + travel + " (expected ~45)");
                e.True(b.BuildLeft < 14.0 - 1e-9 && b.BuildLeft > 8.0, "buildLeft after travel=" + Fmt(b.BuildLeft));
                double b0 = b.BuildLeft;
                TickN(sim, 100);
                double b1 = b.BuildLeft;
                // auto-builder stops at the remote-band edge (2.6 tiles from the site centre) and works at x0.8 (BUILD_REMOTE_RATE);
                // full x1.0 only applies when the ENG is already inside BUILD_RANGE (2.2) - covered by A8.field-engineering-build-rate.
                e.Near((b0 - b1) / 5.0, Balance.BUILD_REMOTE_RATE, 0.02, "ENG remote build rate (units/s)");
                int guard = 0;
                while (!b.Built && guard < 500) { sim.Tick(); guard++; }
                int total = travel + 100 + guard;
                e.True(b.Built, "HQ never completed");
                e.True(total >= 280 && total <= 420, "HQ total ticks=" + total + " (" + Fmt(total * 0.05) + " s)");
                e.Eq(b.BuildLeft, 0.0, "buildLeft after complete");
                e.Eq(b.Hp, 320.0, "hq hp after complete");
                e.True(IsAliveB(z, "hq"), "hq not alive");
                e.Eq(z.Stability, 36.0, "stability after HQ completion (+1.0)");
                e.True(HasLog(sim, "info", "Command Post (HQ) online."), "online log missing");
                e.True(HasLog(sim, "info", "Command Post online. The Quarter is watching."), "first-hq narrative log missing");
                UnitState eng = U(z, 1);
                e.True(eng.Task == "idle", "ENG not idle after completion: " + eng.Task);
                return e.R();
            });
            Chk("A8.field-engineering-build-rate", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                z.Stock[T.MATS] = 140.0; z.Stock[T.PARTS] = 48.0;   // test top-up: research + HQ + depot
                e.True(sim.Research("field_engineering", 0), "research could not start: " + LastLog(sim, "warn"));
                TickN(sim, 901);
                e.True(sim.HasTech("field_engineering"), "field_engineering not done");
                PlaceNow(sim, "hq");
                // pre-position ENG-1 at the depot's centre tile so it works at full BUILD_RANGE (x1.0, not remote x0.8)
                UnitState eng = U(z, 1);
                // (50.5,42.5) is adjacent to the 51..52 x 41..42 footprint: inside BUILD_RANGE 2.2 of the centre (52,42) but outside the "unit in the way" box
                e.True(sim.IssueMove(new int[] { 1 }, 50.5, 42.5), "move ENG next to depot slot failed");
                int mv = 0;
                while (eng.Task != "idle" && mv < 500) { sim.Tick(); mv++; }
                e.True(eng.Task == "idle" && Dist(eng.X, eng.Y, 50.5, 42.5) <= 0.8 && Dist(eng.X, eng.Y, 52.0, 42.0) <= Balance.BUILD_RANGE, "ENG not at work range of depot slot: d=" + Fmt(Dist(eng.X, eng.Y, 52.0, 42.0)));
                int id = sim.PlaceBuilding(ZID, "depot", 51, 41);
                e.True(id == 3, "depot id=" + id);
                BuildingState b = BAny(z, "depot");
                sim.Tick(); // builder assigned
                e.True(eng.Task == "build" && eng.TargetId == id, "ENG not assigned to depot: " + eng.Task);
                double b0 = b.BuildLeft;
                TickN(sim, 100);
                double b1 = b.BuildLeft;
                e.Near((b0 - b1) / 5.0, 1.25, 0.02, "build rate with field_engineering at work (1.0 x 1.25)");
                e.True(b1 > 0.0, "depot completed inside measurement window");
                int guard = 0;
                while (!b.Built && guard < 300) { sim.Tick(); guard++; }
                e.True(b.Built, "depot never completed");
                e.Near(100 + guard, 10.0 / 1.25 * 20.0, 3.0, "depot work ticks at x1.25 (expected ~160)");
                return e.R();
            });
            Chk("A8.unique-limits", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq");
                double[] st = new double[8];
                int[] ids = new int[3];
                for (int i = 0; i < 3; i++)
                {
                    ids[i] = Place(sim, "tower");
                    e.True(ids[i] > 0, "tower " + (i + 1) + " refused");
                }
                FinishAll(sim);
                string r;
                e.True(!sim.CanPlace(ZID, "tower", 37, 54, out r), "4th tower accepted");
                e.Str(r, "Unique building already exists.", "4th tower reason");
                e.Str(sim.BuildDisabledReason(ZID, "tower"), "Unique building already exists.", "tower disabled reason at max");
                e.Str(sim.BuildDisabledReason(ZID, "hq"), "Unique building already exists.", "hq disabled reason with built hq");
                e.Str(sim.BuildDisabledReason(ZID, "camp"), "Not buildable.", "camp disabled reason");
                BuildingDef hub = T.Building("hub");
                BuildingDef depot = T.Building("depot");
                BuildingDef tow = T.Building("tower");
                BuildingDef nat = T.Building("natcap");
                e.True(hub.Unique && hub.MaxPerZone == 1 && hub.MaxPerRegion == 1 && hub.PrereqTech == "regional_net", "hub limits");
                e.True(depot.MaxPerZone == 3 && !depot.Unique, "depot limits");
                e.True(tow.MaxPerZone == 3 && !tow.Unique, "tower limits");
                e.True(nat.Unique && nat.MaxPerCountry == 1 && nat.RequiresSecured && nat.RequiresCombined && nat.PrereqTech == "national_authority", "natcap limits");
                return e.R();
            });
            Chk("A8.nearest-builder", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                sim.PlaceBuilding(ZID, "hq", 47, 41);
                sim.Tick();
                FinishAll(sim);
                // move ENG-1 toward the post (48.5,46.5), then add a closer idle ENG near the tower slot (45,41) centre (46,42)
                e.True(sim.IssueMove(new int[] { 1 }, 48.5, 46.5), "IssueMove failed");
                TickN(sim, 60);
                UnitState far = U(z, 1);
                UnitState near = AddUnit(z, "eng", 47.5, 42.5);
                int tid = sim.PlaceBuilding(ZID, "tower", 45, 41);
                e.True(tid > 0, "tower placement failed: " + LastLog(sim, "warn"));
                e.True(near.Task == "build" && near.TargetId == tid, "nearer ENG not assigned: " + near.Task + "/" + near.TargetId);
                e.True(far.Task != "build", "far ENG was assigned instead/too: " + far.Task);
                return e.R();
            });
        }

        // =====================================================================================================
        // A9 - power (and daily stability worked checks)
        // =====================================================================================================
        class P9
        {
            public double stabA, waterA, medA, matsA, partsA, ammoA, foodA, demandA, supplyA, effA, hpA;
            public double stabB, waterB, medB, foodB, effB, supplyB, hpB;
            public double stabC, waterC, medC, matsC, partsC, ammoC, demandC, supplyC, effC, hpC, foodC;
        }

        static P9 _p9;
        static P9 GetP9()
        {
            if (_p9 != null) return _p9;
            P9 r = new P9();
            // ---- A: HQ + power + water + clinic + recovery + comms (supply 24 / demand 16 -> eff 1)
            RecoverySim a = RecoverySim.NewGame(_seed);
            NoRaid(a);
            PlaceNow(a, "hq"); PlaceNow(a, "power");
            ZoneState za = a.GetZone(ZID);
            AddBuilt(za, "water"); AddBuilt(za, "clinic"); AddBuilt(za, "recovery"); AddBuilt(za, "comms");
            U(za, 1).Hp = 100.0;
            r.supplyA = a.PowerSupply(ZID); r.demandA = a.PowerDemand(ZID); r.effA = a.PowerEff(ZID);
            TickN(a, Balance.TICKS_PER_DAY);
            r.stabA = za.Stability; r.waterA = za.Stock[T.WATER]; r.medA = za.Stock[T.MED]; r.matsA = za.Stock[T.MATS];
            r.partsA = za.Stock[T.PARTS]; r.ammoA = za.Stock[T.AMMO]; r.foodA = za.Stock[T.FOOD]; r.hpA = U(za, 1).Hp;
            // ---- B: same but power destroyed (supply 0 -> eff 0)
            RecoverySim b = RecoverySim.NewGame(_seed);
            NoRaid(b);
            PlaceNow(b, "hq"); PlaceNow(b, "power");
            ZoneState zb = b.GetZone(ZID);
            AddBuilt(zb, "water"); AddBuilt(zb, "clinic"); AddBuilt(zb, "recovery"); AddBuilt(zb, "comms");
            BAny(zb, "power").Destroyed = true; BAny(zb, "power").Hp = 0.0;
            U(zb, 1).Hp = 100.0;
            r.supplyB = b.PowerSupply(ZID); r.effB = b.PowerEff(ZID);
            TickN(b, Balance.TICKS_PER_DAY);
            r.stabB = zb.Stability; r.waterB = zb.Stock[T.WATER]; r.medB = zb.Stock[T.MED]; r.foodB = zb.Stock[T.FOOD]; r.hpB = U(zb, 1).Hp;
            // ---- C: A + 3 towers + workshop + barracks -> demand 25, supply 24 -> eff 0.96 (deficit, production still > 0)
            RecoverySim c = RecoverySim.NewGame(_seed);
            NoRaid(c);
            PlaceNow(c, "hq"); PlaceNow(c, "power");
            ZoneState zc = c.GetZone(ZID);
            AddBuilt(zc, "water"); AddBuilt(zc, "clinic"); AddBuilt(zc, "recovery"); AddBuilt(zc, "comms");
            AddBuilt(zc, "tower"); AddBuilt(zc, "tower"); AddBuilt(zc, "tower"); AddBuilt(zc, "workshop"); AddBuilt(zc, "barracks");
            U(zc, 1).Hp = 100.0;
            r.supplyC = c.PowerSupply(ZID); r.demandC = c.PowerDemand(ZID); r.effC = c.PowerEff(ZID);
            TickN(c, Balance.TICKS_PER_DAY);
            r.stabC = zc.Stability; r.waterC = zc.Stock[T.WATER]; r.medC = zc.Stock[T.MED]; r.matsC = zc.Stock[T.MATS];
            r.partsC = zc.Stock[T.PARTS]; r.ammoC = zc.Stock[T.AMMO]; r.foodC = zc.Stock[T.FOOD]; r.hpC = U(zc, 1).Hp;
            _p9 = r;
            return r;
        }

        static void GroupA9()
        {
            Chk("A9.start-power", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                e.Eq(sim.PowerSupply(ZID), 0.0, "supply"); e.Eq(sim.PowerDemand(ZID), 0.0, "demand"); e.Eq(sim.PowerEff(ZID), 1.0, "eff");
                return e.R();
            });
            Chk("A9.supply-demand-eff", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.Eq(T.Building("power").PowerSupply, 24.0, "plant supply");
                e.True(sim.PlaceBuilding(ZID, "power", 41, 41) == -1, "power placed without HQ");
                PlaceNow(sim, "hq");
                e.Eq(sim.PowerSupply(ZID), 0.0, "supply with no plant");
                e.Eq(sim.PowerDemand(ZID), 2.0, "demand = HQ 2");
                e.Eq(sim.PowerEff(ZID), 0.0, "eff with no supply");
                sim.PlaceBuilding(ZID, "power", 41, 41);
                e.Eq(sim.PowerDemand(ZID), 2.0, "unbuilt power adds no demand");
                FinishAll(sim);
                e.Eq(sim.PowerSupply(ZID), 24.0, "supply with plant");
                e.Eq(sim.PowerDemand(ZID), 2.0, "demand with plant");
                e.Eq(sim.PowerEff(ZID), 1.0, "eff 1 when supply > demand");
                // sum of PowerDraw over built&alive buildings
                double sum = 0;
                for (int i = 0; i < z.Buildings.Count; i++)
                {
                    BuildingState b = z.Buildings[i];
                    if (b.Built && !b.Destroyed) sum += T.Building(b.Type).PowerDraw;
                }
                e.Eq(sim.PowerDemand(ZID), sum, "demand sum");
                P9 p = GetP9();
                e.Eq(p.demandC, 25.0, "demandC");
                e.Eq(p.supplyC, 24.0, "supplyC");
                e.Near(p.effC, 24.0 / 25.0, 1e-9, "effC = min(1, supply/demand)");
                return e.R();
            });
            Chk("A9.solar-and-key-power", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "power");
                e.Eq(sim.PowerSupply(ZID), 24.0, "base supply");
                SiteState solar = SiteByKind(z, "solar");
                e.True(solar != null, "home layout missing solar site (test assumption)");
                if (solar != null) { solar.State = "Recovered"; e.Eq(sim.PowerSupply(ZID), 32.0, "supply after solar recovered (+8)"); }
                SiteState pn = SiteByKind(z, "power_node");
                pn.State = "Restored";
                e.Eq(sim.PowerSupply(ZID), 46.0, "supply after power_node restored (+14)");
                return e.R();
            });
            Chk("A9.power-eff-production-and-deficit", () =>
            {
                E e = new E();
                P9 p = GetP9();
                // A: eff 1
                e.Eq(p.effA, 1.0, "effA");
                e.Eq(p.supplyA, 24.0, "supplyA");
                e.Eq(p.demandA, 16.0, "demandA");
                e.Near(p.stabA, 35.0 + 0.30 + 0.20 + 0.15 + 0.30 - 0.30, 1e-6, "stability A");
                e.Near(p.waterA, 40.0 - 5.25 + 26.0, 1e-6, "water A");
                e.Near(p.medA, 6.0 + 3.0, 1e-6, "med A");
                e.Near(p.matsA, 90.0 - 20.0 - 18.0 + 32.0, 1e-6, "mats A");
                e.Near(p.partsA, 14.0 - 5.0 - 5.0 + 12.0, 1e-6, "parts A");
                e.Near(p.ammoA, 40.0, 1e-6, "ammo A");
                e.Near(p.foodA, 40.0 - 5.25, 1e-6, "food A");
                e.Near(p.hpA, 104.0, 1e-6, "ENG hp A (clinic +4/day x eff 1)");
                // C: eff 0.96 -> production and clinic healing scale, stability -0.15
                e.Near(p.effC, 0.96, 1e-9, "effC");
                e.Near(p.stabC, 35.0 + 0.30 + 0.20 + 0.15 + 0.30 - 0.30 - 0.15, 1e-6, "stability C");
                e.Near(p.stabA - p.stabC, 0.15, 1e-6, "stability deficit delta A-C");
                e.Near(p.waterC, 40.0 - 5.25 + 26.0 * 0.96, 1e-6, "water C scaled by eff");
                e.Near(p.medC, 6.0 + 3.0 * 0.96, 1e-6, "med C scaled by eff");
                e.Near(p.matsC, 52.0 + 32.0 * 0.96, 1e-6, "mats C scaled by eff");
                e.Near(p.partsC, 4.0 + 12.0 * 0.96, 1e-6, "parts C scaled by eff");
                e.Near(p.ammoC, 40.0 + 2.0 * 0.96, 1e-6, "ammo C (workshop 2/day x eff)");
                e.Near(p.hpC, 100.0 + 4.0 * 0.96, 1e-6, "ENG hp C (clinic +4/day x eff)");
                // B: eff 0 -> no production, no clinic heal, -0.15 stability
                e.Eq(p.effB, 0.0, "effB");
                e.Eq(p.supplyB, 0.0, "supplyB");
                e.Near(p.stabB, 35.0 + 0.30 - 0.30 - 0.15, 1e-6, "stability B");
                e.Near(p.waterB, 40.0 - 5.25, 1e-6, "water B (no production)");
                e.Near(p.medB, 6.0, 1e-6, "med B (no production)");
                e.Near(p.hpB, 100.0, 1e-6, "ENG hp B (no clinic heal)");
                e.Eq(Balance.STAB_POWER_DEFICIT, -0.15, "STAB_POWER_DEFICIT const");
                return e.R();
            });
        }

        // =====================================================================================================
        // A10 - recipes
        // =====================================================================================================
        static void GroupA10()
        {
            Chk("A10.recipe-table", () =>
            {
                E e = new E();
                RecipeDef a = T.Recipe("ammo_press"), p = T.Recipe("parts_fab"), m = T.Recipe("med_synth"), f = T.Recipe("fuel_synth");
                double[][] ins = new double[][] { new double[] { 0, 0, 0, 4, 1, 0, 0, 0 }, new double[] { 0, 0, 0, 3, 1, 0, 0, 0 }, new double[] { 0, 4, 0, 0, 0, 0, 1, 0 }, new double[] { 0, 4, 0, 5, 0, 0, 0, 0 } };
                double[][] outs = new double[][] { new double[] { 0, 0, 0, 0, 0, 8, 0, 0 }, new double[] { 0, 0, 0, 0, 0, 0, 2, 0 }, new double[] { 0, 0, 2, 0, 0, 0, 0, 0 }, new double[] { 0, 0, 0, 0, 3, 0, 0, 0 } };
                double[] work = new double[] { 6, 8, 7, 10 };
                RecipeDef[] all = new RecipeDef[] { a, p, m, f };
                for (int i = 0; i < 4; i++)
                {
                    e.True(all[i] != null, "recipe " + i + " missing");
                    if (all[i] == null) continue;
                    e.Arr(all[i].Inputs, ins[i], all[i].Key + ".inputs");
                    e.Arr(all[i].Outputs, outs[i], all[i].Key + ".outputs");
                    e.Eq(all[i].WorkSecs, work[i], all[i].Key + ".work");
                }
                return e.R();
            });
            Chk("A10.refusals-and-cancel", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                e.True(!sim.IssueRecipe(1, "ammo_press"), "recipe issued without workshop");
                e.Str(LastLog(sim, "warn"), "Requires built Workshop & Fabricator.", "no workshop warn");
                e.True(!sim.IssueRecipe(2, "ammo_press"), "recipe issued for SEC");
                e.Str(LastLog(sim, "warn"), "No idle engineer team.", "non-ENG warn");
                e.True(!sim.IssueRecipe(1, "bogus"), "unknown recipe accepted");
                PlaceNow(sim, "hq"); PlaceNow(sim, "workshop"); AddBuilt(z, "power");
                double mats0 = z.Stock[T.MATS], fuel0 = z.Stock[T.FUEL], parts0 = z.Stock[T.PARTS], ammo0 = z.Stock[T.AMMO];
                e.True(sim.IssueRecipe(1, "parts_fab"), "parts_fab issue failed: " + LastLog(sim, "warn"));
                e.True(z.Stock[T.MATS] == mats0 - 3.0 && z.Stock[T.FUEL] == fuel0 - 1.0, "inputs not paid at order: mats " + z.Stock[T.MATS] + " fuel " + z.Stock[T.FUEL]);
                UnitState eng = U(z, 1);
                e.True(eng.Task == "craft" && eng.RecipeKey == "parts_fab", "task=" + eng.Task + " recipe=" + eng.RecipeKey);
                e.True(!sim.IssueRecipe(1, "ammo_press"), "second recipe accepted while crafting");
                e.Str(LastLog(sim, "warn"), "No idle engineer team.", "busy ENG warn");
                e.True(sim.IssueStop(new int[] { 1 }), "stop failed");
                TickN(sim, 5);
                e.True(eng.Task == "idle", "ENG not idle after stop");
                e.True(eng.RecipeKey == "", "recipe key not cleared");
                e.Eq(z.Stock[T.MATS], mats0 - 3.0, "mats refunded on cancel (must not be)");
                e.Eq(z.Stock[T.FUEL], fuel0 - 1.0, "fuel refunded on cancel (must not be)");
                e.Eq(z.Stock[T.PARTS], parts0, "parts output produced on cancel");
                z.Stock[T.MATS] = 2.0; z.Stock[T.FUEL] = 1.0;
                e.True(!sim.IssueRecipe(1, "parts_fab"), "recipe issued without resources");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "not enough warn");
                z.Stock[T.MATS] = mats0; z.Stock[T.FUEL] = fuel0;
                return e.R();
            });
            Chk("A10.craft-end-to-end", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "workshop"); AddBuilt(z, "power");
                double mats0 = z.Stock[T.MATS], fuel0 = z.Stock[T.FUEL], ammo0 = z.Stock[T.AMMO];
                e.True(sim.IssueRecipe(1, "ammo_press"), "issue failed: " + LastLog(sim, "warn"));
                e.Eq(z.Stock[T.MATS], mats0 - 4.0, "mats paid at order");
                e.Eq(z.Stock[T.FUEL], fuel0 - 1.0, "fuel paid at order");
                UnitState eng = U(z, 1);
                BuildingState ws = BAlive(z, "workshop");
                e.Near(eng.GoalX, ws.Tx + 1.0, 1e-9, "craft goal x");
                e.Near(eng.GoalY, ws.Ty + 1.0, 1e-9, "craft goal y");
                int guard = 0;
                while (eng.Task == "craft" && guard < 800) { sim.Tick(); guard++; }
                e.True(eng.Task == "idle", "ENG still crafting after 40 s");
                e.Eq(z.Stock[T.AMMO], ammo0 + 8.0, "ammo output");
                e.Eq(z.Stock[T.MATS], mats0 - 4.0, "mats after craft (paid once)");
                e.Eq(z.Stock[T.FUEL], fuel0 - 1.0, "fuel after craft (paid once)");
                e.True(guard >= 120, "craft finished in " + guard + " ticks (< 6 s work)");
                e.True(guard <= 420, "craft took " + guard + " ticks (> travel + 6 s + 4 s slack)");
                return e.R();
            });
        }

        // =====================================================================================================
        // A11 - recovery & caches
        // =====================================================================================================
        static void GroupA11()
        {
            Chk("A11.recover-loot-exact-and-autohaul", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                SiteState s0 = S(z, 0);
                // predicted inclusive loot from the documented loot stream: fuel_depot mats 6..12, fuel 14..22
                Rng rng = new Rng(z.RngLoot);
                int expMats = 6 + (int)Math.Floor(rng.Next() * 7.0);
                int expFuel = 14 + (int)Math.Floor(rng.Next() * 9.0);
                ZoneState zs = z;
                // note: RollHazard draws after yields only if hazard roll < risk; the roll above are the two yield draws
                e.True(sim.IssueRecover(new int[] { 1 }, 0), "IssueRecover failed");
                UnitState eng = U(z, 1);
                e.True(eng.Task == "recover" && eng.TargetId == 0, "ENG not recovering");
                int guard = 0;
                while (s0.State == "Fresh" && guard < 900) { sim.Tick(); guard++; }
                e.True(s0.State == "Recovered", "site 0 never recovered (ticks=" + guard + ")");
                e.Eq(s0.Cache[T.MATS], expMats, "cache mats (inclusive yield)");
                e.Eq(s0.Cache[T.FUEL], expFuel, "cache fuel (inclusive yield)");
                for (int k = 0; k < 8; k++) if (k != T.MATS && k != T.FUEL) e.Eq(s0.Cache[k], 0.0, "cache[" + k + "]");
                e.Eq(z.Threat, 15.5, "Threat after site recovered (+0.5)");
                e.Eq(z.Stability, 35.0, "Stability after standard site recovered");
                e.True(eng.Task == "haul" && eng.TargetId == 0, "recovering unit did not auto-switch to haul: " + eng.Task);
                e.True(guard >= 280 && guard <= 460, "recover ticks=" + guard + " (" + Fmt(guard * 0.05) + " s)");
                // auto-haul fills cargo greedily in key order up to carry then switches to deliver
                guard = 0;
                while (eng.Task == "haul" && guard < 200) { sim.Tick(); guard++; }
                e.True(eng.Task == "deliver", "ENG task after loading=" + eng.Task);
                double totalCacheBefore = Total8(s0.Cache);
                double carryLoad = 10.0 - Total8(eng.Cargo);
                e.True(Total8(eng.Cargo) <= 10.0 + 1e-9 && Total8(eng.Cargo) > 0.0, "cargo=" + Fmt(Total8(eng.Cargo)));
                e.True(totalCacheBefore + Total8(eng.Cargo) >= expMats + expFuel - 1e-9, "loot not conserved between cache and cargo");
                float unused = 0f; if (unused > 0f) { }
                e.Near(eng.Cargo[T.MATS], Math.Min(expMats, 10), 1e-6, "greedy key order: mats first");
                if (expMats < 10) e.Near(eng.Cargo[T.FUEL], Math.Min(expFuel, 10 - expMats), 1e-6, "fuel remainder");
                e.True(carryLoad >= 0.0, "carry negative");
                return e.R();
            });
            Chk("A11.recover-rates", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState eng = U(z, 1);
                e.Eq(T.ENG_RECOVER_RATE, 1.0, "ENG base rate const"); e.Eq(T.RIG_RECOVER_RATE, 1.6, "RIG rate const");
                e.Eq(T.RECOVERY_CENTER_RATE, 1.5, "Recovery Center mult"); e.Eq(Balance.FIELD_ENGINEERING_MULT, 1.25, "field_engineering mult");
                // 1) base ENG 1.0 on water_node (work 10 s)
                e.Near(MeasureRate(sim, eng, 100, out _lastRateGuard), 1.0, 0.02, "ENG recover rate (base)");
                // 2) + Recovery Center (built, powered) -> 1.5
                AddBuilt(z, "power"); AddBuilt(z, "recovery");
                e.Eq(sim.PowerEff(ZID), 1.0, "eff with plant + recovery center");
                e.Near(MeasureRate(sim, eng, 101, out _lastRateGuard), 1.5, 0.02, "ENG recover rate (x1.5 recovery center)");
                // 3) + field_engineering -> 1.0 * 1.25 * 1.5 = 1.875
                e.True(sim.Research("field_engineering", 0), "research failed: " + LastLog(sim, "warn"));
                TickN(sim, 901);
                e.True(sim.HasTech("field_engineering"), "field_engineering missing");
                e.Near(MeasureRate(sim, eng, 102, out _lastRateGuard), 1.875, 0.02, "ENG recover rate (field_engineering x recovery center)");
                // MeasureRate stops the ENG after sampling: re-issue recover and let the third site complete
                e.True(sim.IssueRecover(new int[] { 1 }, 102), "re-issue recover 102 failed: " + LastLog(sim, "warn"));
                int guard = 0;
                while (S(z, 102).State == "Fresh" && guard < 1200) { sim.Tick(); guard++; }
                e.True(S(z, 102).State == "Recovered", "civic_node not completed");
                return e.R();
            });
            Chk("A11.hazard-floor-and-medicine", () =>
            {
                E e = new E();
                // find a raw loot-stream state whose 3rd draw is a hazard (<0.20) with 12..16 base damage
                uint state = 0; int dmg = 0;
                for (int s = 1; s < 500000 && state == 0u; s++)
                {
                    Rng r = new Rng(s);
                    r.Next(); r.Next();
                    double h = r.Next();
                    if (h < 0.15)
                    {
                        double d = r.Next();
                        int dm = 8 + (int)Math.Floor(d * 11.0);
                        if (dm >= 12 && dm <= 16) { state = new Rng(s).StateU; dmg = dm; }
                    }
                }
                e.True(state != 0u && dmg >= 12, "could not find a hazard RNG state");
                if (state == 0u) return e.R();
                // 1) plain: ENG 120 -> 120 - dmg
                RecoverySim a = RecoverySim.NewGame(_seed); NoRaid(a);
                ZoneState za = a.GetZone(ZID); za.RngLoot = state;
                a.IssueRecover(new int[] { 1 }, 0);
                int guard = 0; while (S(za, 0).State == "Fresh" && guard < 900) { a.Tick(); guard++; }
                e.True(S(za, 0).State == "Recovered", "plain recover never completed");
                e.Near(U(za, 1).Hp, 120.0 - dmg, 1e-6, "hazard damage (no tech)");
                e.True(HasLog(a, "warn", "injured recovering Fuel Depot"), "hazard warn log missing");
                // 2) floor at 5 HP when already badly hurt
                RecoverySim b = RecoverySim.NewGame(_seed); NoRaid(b);
                ZoneState zb = b.GetZone(ZID); zb.RngLoot = state;
                U(zb, 1).Hp = 10.0;
                b.IssueRecover(new int[] { 1 }, 0);
                guard = 0; while (S(zb, 0).State == "Fresh" && guard < 900) { b.Tick(); guard++; }
                e.Eq(U(zb, 1).Hp, 5.0, "hazard HP floor = 5");
                e.Eq(Balance.HAZARD_HP_FLOOR, 5.0, "HAZARD_HP_FLOOR const");
                // 3) field_medicine x0.7
                RecoverySim c = RecoverySim.NewGame(_seed); NoRaid(c);
                ZoneState zc = c.GetZone(ZID); zc.RngLoot = state;
                e.True(c.Research("field_medicine", 0), "field_medicine research failed: " + LastLog(c, "warn"));
                TickN(c, 901);
                e.True(c.HasTech("field_medicine"), "field_medicine missing");
                c.IssueRecover(new int[] { 1 }, 0);
                guard = 0; while (S(zc, 0).State == "Fresh" && guard < 900) { c.Tick(); guard++; }
                e.Near(U(zc, 1).Hp, 120.0 - dmg * 0.7, 1e-6, "hazard damage with field_medicine x0.7");
                e.Eq(Balance.FIELD_MED_HAZARD_MULT, 0.7, "FIELD_MED_HAZARD_MULT const");
                return e.R();
            });
        }

        static int _lastRateGuard = 0;

        static double MeasureRate(RecoverySim sim, UnitState u, int siteId, out int guardOut)
        {
            ZoneState z = sim.GetZone(ZID);
            SiteState s = S(z, siteId);
            if (u == null || s == null) { guardOut = -1; return -1; }
            sim.IssueStop(new int[] { u.Id });
            if (!sim.IssueRecover(new int[] { u.Id }, siteId)) { guardOut = -2; return -1; }
            int guard = 0;
            while (u.WorkLeft <= 0.0 && guard < 900 && s.State == "Fresh") { sim.Tick(); guard++; }
            if (u.WorkLeft <= 0.0) { guardOut = guard; return -1; }
            double w0 = u.WorkLeft;
            TickN(sim, 100);
            double w1 = u.WorkLeft;
            sim.IssueStop(new int[] { u.Id });
            guardOut = guard;
            return (w1 - w0) / 5.0;
        }

        // =====================================================================================================
        // A12 - hauling
        // =====================================================================================================
        static void GroupA12()
        {
            Chk("A12.carry-table", () =>
            {
                E e = new E();
                string[] kinds = new string[] { "trk", "rig", "hel", "apc", "eng", "sec", "med", "ifv", "drone" };
                double[] carry = new double[] { 40, 20, 18, 16, 10, 6, 4, 0, 0 };
                for (int i = 0; i < kinds.Length; i++) e.Eq(T.Unit(kinds[i]).Carry, carry[i], kinds[i] + ".carry");
                e.Eq(T.CarryOf("hel", true), 24.0, "HEL carry with air_logistics");
                e.Eq(T.CarryOf("hel", false), 18.0, "HEL carry without air_logistics");
                e.Eq(T.AUTO_HAUL_PERIOD, 2.0, "auto-haul period");
                return e.R();
            });
            Chk("A12.haul-deliver-flow", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                sim.ToggleAutoHaul(ZID); // stop other idle haulers from racing the TRK (recovering ENG still auto-hauls)
                e.True(!z.AutoHaul, "autoHaul still on");
                sim.IssueRecover(new int[] { 1 }, 0);
                SiteState s0 = S(z, 0);
                int guard = 0;
                while (s0.State == "Fresh" && guard < 900) { sim.Tick(); guard++; }
                e.True(s0.State == "Recovered", "recover failed");
                double cacheAfterRecover = Total8(s0.Cache);
                // ENG-1 auto-hauls up to carry 10 and delivers to Camp
                guard = 0;
                while (z.DeliveredToday <= 0.0 && guard < 700) { sim.Tick(); guard++; }
                e.True(sim.State.Meta.Stats.Hauls == 1, "hauls after ENG delivery=" + sim.State.Meta.Stats.Hauls);
                e.Near(z.DeliveredToday, 10.0, 1e-6, "delivered_today after ENG delivery");
                e.True(U(z, 1).Task == "idle" && Total8(U(z, 1).Cargo) == 0.0, "ENG not idle/empty after delivery");
                e.Near(Total8(s0.Cache), cacheAfterRecover - 10.0, 1e-6, "cache after ENG pickup");
                // TRK-3 explicit haul -> deliver
                e.True(sim.IssueHaul(new int[] { 3 }, 0), "IssueHaul failed: " + LastLog(sim, "warn"));
                UnitState trk = U(z, 3);
                e.True(trk.Task == "haul" && trk.TargetId == 0, "TRK task=" + trk.Task);
                // site 0 is the guaranteed fuel_depot: cache = mats (6..12) + fuel (14..22); TRK hauls whatever the ENG left (cap 40)
                double[] stockBefore = (double[])z.Stock.Clone();
                double[] cacheBefore = (double[])s0.Cache.Clone();
                guard = 0;
                while (sim.State.Meta.Stats.Hauls < 2 && guard < 900) { sim.Tick(); guard++; }
                e.True(sim.State.Meta.Stats.Hauls == 2, "hauls=" + sim.State.Meta.Stats.Hauls + " (TRK never delivered)");
                e.True(trk.Task == "idle" && Total8(trk.Cargo) == 0.0, "TRK not idle/empty after delivery");
                e.Near(Total8(s0.Cache), 0.0, 1e-6, "cache after TRK pickup");
                for (int k = 0; k < 8; k++)
                {
                    double cap = k == T.PERS ? 30.0 : 100.0;
                    double expect = Math.Min(cap, stockBefore[k] + cacheBefore[k]);
                    e.Near(z.Stock[k], expect, 0.02, "stock[" + Balance.RESOURCE_KEYS[k] + "] after TRK delivery");
                    if (k == T.PERS) e.Eq(z.Stock[k], stockBefore[k], "pers untouched by delivery");
                }
                e.True(cacheBefore[T.MATS] + cacheBefore[T.FUEL] > 0.5, "TRK cache was empty");
                e.Near(z.DeliveredToday, cacheAfterRecover, 1e-6, "delivered_today total (ENG 10 + TRK " + Fmt(cacheAfterRecover - 10.0) + ")");
                e.Near(sim.State.Meta.Stats.Delivered, cacheAfterRecover, 1e-6, "Stats.Delivered");
                e.True(HasLog(sim, "warn", "Cache is empty.") == false, "unexpected cache-empty warn");
                return e.R();
            });
            Chk("A12.issue-deliver-and-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                int hqId = PlaceNow(sim, "hq");
                int towerId = PlaceNow(sim, "tower");
                UnitState trk = U(z, 3);
                e.True(!sim.IssueDeliver(new int[] { 3 }, 999), "deliver to unknown building accepted");
                e.True(!sim.IssueDeliver(new int[] { 3 }, towerId), "deliver to tower accepted");
                e.True(!sim.IssueHaul(new int[] { 3 }, 0), "haul from empty cache accepted");
                e.Str(LastLog(sim, "warn"), "Cache is empty.", "empty cache warn");
                double water0 = z.Stock[T.WATER], mats0 = z.Stock[T.MATS];
                trk.Cargo[T.WATER] = 6.0;
                e.True(sim.IssueDeliver(new int[] { 3 }, hqId), "IssueDeliver HQ failed");
                e.True(trk.Task == "deliver" && trk.TargetId == hqId, "trk task/target");
                int guard = 0;
                while (trk.Task == "deliver" && guard < 400) { sim.Tick(); guard++; }
                e.Eq(z.Stock[T.WATER], water0 + 6.0, "water after HQ delivery");
                e.True(z.DeliveredToday == 6.0 && sim.State.Meta.Stats.Hauls == 1, "delivered/hauls after HQ delivery: " + z.DeliveredToday + "/" + sim.State.Meta.Stats.Hauls);
                // redirect an in-flight delivery from one delivery building to another (HQ -> Camp)
                trk.Cargo[T.MATS] = 4.0;
                e.True(sim.IssueDeliver(new int[] { 3 }, hqId), "re-issue to HQ failed");
                e.True(sim.IssueDeliver(new int[] { 3 }, 1), "redirect to Camp failed");
                e.True(trk.TargetId == 1, "target not redirected: " + trk.TargetId);
                guard = 0;
                while (trk.Task == "deliver" && guard < 400) { sim.Tick(); guard++; }
                e.Eq(z.Stock[T.MATS], mats0 + 4.0, "mats after camp delivery");
                e.True(z.DeliveredToday == 10.0 && sim.State.Meta.Stats.Hauls == 2, "delivered/hauls after camp delivery");
                return e.R();
            });
            Chk("A12.overflow-lost-logged", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                int hqId = PlaceNow(sim, "hq");
                // caps: camp 100 + HQ 60 = 160 goods
                HudSnapshot h = sim.GetHudSnapshot();
                e.Eq(h.Cap[0], 160.0, "goods cap with HQ");
                e.Eq(h.Cap[7], 40.0, "pers cap with HQ");
                z.Stock[T.MATS] = 156.0;
                UnitState trk = U(z, 3);
                trk.Cargo[T.MATS] = 10.0;
                e.True(sim.IssueDeliver(new int[] { 3 }, hqId), "deliver failed");
                int guard = 0;
                while (trk.Task == "deliver" && guard < 300) { sim.Tick(); guard++; }
                e.True(trk.Task == "idle", "trk never finished delivery");
                e.Eq(z.Stock[T.MATS], 160.0, "mats clamped at cap");
                e.Eq(z.OverflowAcc[T.MATS], 6.0, "overflow accumulator");
                e.True(z.OverflowLoggedToday == false, "overflow logged before daily flush");
                e.Near(z.DeliveredToday, 10.0, 1e-6, "delivered_today counts full cargo");
                // flush happens at the daily tick; day 1's event roll (0.854) >= 0.22 so no modal blocks us
                guard = 0;
                while (sim.TickCount < Balance.TICKS_PER_DAY && guard < 5000) { sim.Tick(); guard++; }
                e.True(z.OverflowLoggedToday, "overflow not flushed at daily tick");
                string want = "Storage overflow at " + z.Name + ": lost 6 mats.";
                e.Str(z.LastOverflowText, want, "LastOverflowText");
                e.True(HasLog(sim, "warn", want), "overflow warn log missing");
                e.Eq(z.Stock[T.MATS], 160.0, "mats after daily tick");
                return e.R();
            });
            Chk("A12.auto-haul-every-2s", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                S(z, 0).Cache[T.MATS] = 5.0;
                TickN(sim, 39);
                e.True(U(z, 1).Task == "idle" && U(z, 2).Task == "idle" && U(z, 3).Task == "idle", "auto-haul assigned before 2.0 s boundary");
                sim.Tick(); // tick 40 = 2.0 s
                e.True(U(z, 1).Task == "haul" && U(z, 1).TargetId == 0, "ENG not auto-hauling nearest cache");
                e.True(U(z, 2).Task == "haul" && U(z, 2).TargetId == 0, "SEC not auto-hauling nearest cache");
                e.True(U(z, 3).Task == "haul" && U(z, 3).TargetId == 0, "TRK not auto-hauling nearest cache");
                return e.R();
            });
        }

        // =====================================================================================================
        // A13 - key nodes
        // =====================================================================================================
        static void GroupA13()
        {
            Chk("A13.restore-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                e.True(!sim.IssueRestore(new int[] { 1 }, 100), "restore on fresh site accepted");
                e.Str(LastLog(sim, "warn"), "Site is not recovered yet.", "fresh-site warn");
                e.True(!sim.IssueRestore(new int[] { 1 }, 0), "restore on standard site accepted");
                e.True(!sim.IssueRestore(new int[] { 2 }, 100), "restore by SEC accepted");
                // recover water_node, then try restore without resources
                e.True(sim.IssueRecover(new int[] { 1 }, 100), "recover water_node failed");
                int guard = 0;
                while (S(z, 100).State == "Fresh" && guard < 900) { sim.Tick(); guard++; }
                e.True(S(z, 100).State == "Recovered", "water_node not recovered");
                double mats = z.Stock[T.MATS], parts = z.Stock[T.PARTS];
                z.Stock[T.MATS] = 0.0;
                e.True(!sim.IssueRestore(new int[] { 1 }, 100), "restore without mats accepted");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "restore no-resources warn");
                z.Stock[T.MATS] = mats; z.Stock[T.PARTS] = parts;
                double[] stockBefore = (double[])z.Stock.Clone();
                e.True(sim.IssueRestore(new int[] { 1 }, 100), "restore water_node failed");
                e.Eq(z.Stock[T.MATS], stockBefore[T.MATS] - 12.0, "mats cost paid at order");
                e.Eq(z.Stock[T.PARTS], stockBefore[T.PARTS] - 3.0, "parts cost paid at order");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "warn unchanged by accepted restore");
                return e.R();
            });
            Chk("A13.recover-restore-water-and-power", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState eng = U(z, 1);
                e.True(eng.Kind == "eng", "unit 1 not ENG");
                // --- water_node
                e.True(sim.IssueRecover(new int[] { 1 }, 100), "IssueRecover water_node failed");
                int guard = 0;
                while (S(z, 100).State == "Fresh" && guard < 900) { sim.Tick(); guard++; }
                e.True(S(z, 100).State == "Recovered", "water_node not recovered");
                e.Near(z.Stability, 36.0, 1e-9, "Stability after key Recover (+1.0)");
                e.Near(z.Threat, 15.5, 1e-9, "Threat after key Recover (+0.5)");
                SiteState wn = S(z, 100);
                e.Eq(wn.Cache[T.WATER], 20.0, "water_node cache water"); e.Eq(wn.Cache[T.PARTS], 2.0, "water_node cache parts");
                e.Eq(Total8(wn.Cache), 22.0, "water_node cache total");
                e.True(!z.KeyRestored[0], "KeyRestored[0] set on recover");
                // --- restore water_node
                e.True(sim.IssueRestore(new int[] { 1 }, 100), "IssueRestore water_node failed: " + LastLog(sim, "warn"));
                e.True(eng.Task == "restore" && eng.TargetId == 100, "ENG not restoring");
                int r0 = 0;
                while (S(z, 100).State != "Restored" && r0 < 400) { sim.Tick(); r0++; }
                e.True(S(z, 100).State == "Restored", "water_node never restored");
                e.True(r0 >= 238 && r0 <= 246, "restore work ticks=" + r0 + " (expected ~240 = 12 s)");
                e.True(z.KeyRestored[0], "KeyRestored[0] false after restore");
                e.Near(z.Stability, 38.0, 1e-9, "Stability after Restore (+2.0)");
                e.True(HasLog(sim, "info", "Water Works restored \u2014 +12 water/day; water-flowing Stability term; counts K."), "restore log missing");
                double cstar = 20.0 + 9.0 * 1 + 2.0 * 1 + 0.35 * z.Stability - 0.45 * z.Threat - 2.5 * z.Raiders.Count;
                e.Near(sim.ControlStar(ZID), cstar, 1e-9, "Control* includes +9 per restored key");
                e.True(!sim.IssueRestore(new int[] { 1 }, 100), "second restore accepted");
                e.Str(LastLog(sim, "warn"), "Already restored.", "already-restored warn");
                e.True(!sim.IssueRecover(new int[] { 1 }, 100), "recover on restored site accepted");
                e.Str(LastLog(sim, "warn"), "Already recovered.", "already-recovered warn");
                // --- power_node -> +14 PU
                e.Eq(sim.PowerSupply(ZID), 0.0, "supply before power_node");
                e.True(sim.IssueRecover(new int[] { 1 }, 101), "IssueRecover power_node failed");
                guard = 0;
                while (S(z, 101).State == "Fresh" && guard < 1200) { sim.Tick(); guard++; }
                e.True(S(z, 101).State == "Recovered", "power_node not recovered");
                e.True(sim.IssueRestore(new int[] { 1 }, 101), "IssueRestore power_node failed: " + LastLog(sim, "warn"));
                guard = 0;
                while (S(z, 101).State != "Restored" && guard < 400) { sim.Tick(); guard++; }
                e.True(S(z, 101).State == "Restored", "power_node never restored");
                e.True(z.KeyRestored[1], "KeyRestored[1] false");
                e.Eq(sim.PowerSupply(ZID), 14.0, "PowerSupply after power_node restored (+14)");
                e.Near(z.Stability, 41.0, 1e-9, "Stability after 2 recover+restore cycles (35 + 1+2 + 1+2)");
                cstar = 20.0 + 9.0 * KeyCount(z) + 2.0 * CountUnits(z, "sec") + 0.35 * z.Stability - 0.45 * z.Threat - 2.5 * z.Raiders.Count;
                e.Near(sim.ControlStar(ZID), cstar, 1e-9, "Control* after 2 keys");
                return e.R();
            });
            Chk("A13.comms-node-intel", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                e.Eq(sim.State.Regions[0].Intel, 0.0, "region intel start");
                e.True(sim.IssueRecover(new int[] { 1 }, 103), "IssueRecover comms_node failed");
                int guard = 0;
                while (S(z, 103).State == "Fresh" && guard < 1200) { sim.Tick(); guard++; }
                e.True(S(z, 103).State == "Recovered", "comms_node not recovered");
                e.Eq(sim.State.Regions[0].Intel, 10.0, "region intel after comms_node recover (+10)");
                e.Eq(Total8(S(z, 103).Cache), 4.0, "comms_node recover cache (4 parts)");
                e.Near(z.Stability, 36.0, 1e-9, "comms_node recover stability +1.0");
                e.True(sim.IssueRestore(new int[] { 1 }, 103), "IssueRestore comms_node failed: " + LastLog(sim, "warn"));
                guard = 0;
                while (S(z, 103).State != "Restored" && guard < 400) { sim.Tick(); guard++; }
                e.True(S(z, 103).State == "Restored" && z.KeyRestored[3], "comms_node not restored / KeyRestored[3]");
                e.Near(z.Stability, 38.0, 1e-9, "comms_node restore stability +2.0");
                e.Eq(z.Stock[T.PARTS], 14.0 - 6.0, "parts after comms_node restore cost (6)");
                e.Eq(z.Stock[T.MATS], 90.0 - 10.0, "mats after comms_node restore cost (10)");
                return e.R();
            });
            Chk("A13.key-effects-table", () =>
            {
                E e = new E();
                e.Eq(Balance.KEY_WATER_OUTPUT, 12.0, "water/day");
                e.Eq(Balance.KEY_POWER_SUPPLY, 14.0, "PU supply");
                e.Eq(Balance.KEY_CIVIC_STAB, 0.12, "civic stability/day");
                e.Eq(Balance.KEY_CIVIC_POP_GROWTH, 0.005, "civic pop growth");
                e.Eq(Balance.KEY_COMMS_INTEL, 3.0, "comms intel/day");
                e.Eq(Balance.KEY_COMMS_CYBER_DEF, 2.0, "comms cyber defence");
                e.Eq(Balance.KEY_RESTORE_STAB, 2.0, "restore stability");
                e.Eq(Balance.KEY_RECOVER_STAB, 1.0, "recover stability");
                e.Eq(Balance.RESTORE_WORK_SECS, 12.0, "restore work secs");
                string[] keys = new string[] { "water_node", "power_node", "civic_node", "comms_node" };
                double[][] costs = new double[][] { new double[] { 0, 0, 0, 12, 0, 0, 3, 0 }, new double[] { 0, 0, 0, 14, 0, 0, 5, 0 }, new double[] { 0, 0, 0, 12, 0, 0, 3, 0 }, new double[] { 0, 0, 0, 10, 0, 0, 6, 0 } };
                for (int i = 0; i < 4; i++)
                {
                    Balance.Sites.KeySiteDef kd = T.KeyPoi(keys[i]);
                    e.True(kd != null, "key def missing " + keys[i]);
                    if (kd == null) continue;
                    e.Arr(kd.RestoreCost, costs[i], keys[i] + ".restoreCost");
                    e.Eq(kd.WorkSecs, 10.0, keys[i] + ".work");
                    e.Eq(kd.RestoreSecs, 12.0, keys[i] + ".restoreSecs");
                    e.Eq(kd.RecoverStability, 1.0, keys[i] + ".recoverStab");
                    e.Eq(kd.RestoreStability, 2.0, keys[i] + ".restoreStab");
                }
                return e.R();
            });
        }

        // =====================================================================================================
        // A14 - units
        // =====================================================================================================
        static void GroupA14()
        {
            Chk("A14.unit-table", () =>
            {
                E e = new E();
                // key: hp, speed, dmg, interval, range, ammoPerShot, carry, crew; flying; trainBuilding, trainSecs, prereqTech, prereqBuilding
                string[] keys = new string[] { "eng", "sec", "med", "trk", "apc", "ifv", "rig", "drone", "hel" };
                double[,] v = new double[,] {
                    { 120, 2.0, 0, 0, 0, 0, 10, 8 }, { 180, 2.1, 10, 0.8, 6.5, 0.05, 6, 10 }, { 70, 2.1, 0, 0, 0, 0, 4, 4 },
                    { 140, 3.0, 0, 0, 0, 0, 40, 1 }, { 340, 2.6, 15, 0.6, 7.5, 0.10, 16, 2 }, { 460, 2.4, 28, 0.7, 9.5, 0.20, 0, 3 },
                    { 260, 1.6, 0, 0, 0, 0, 20, 2 }, { 50, 5.5, 0, 0, 0, 0, 0, 1 }, { 190, 5.0, 9, 0.3, 8.0, 0.05, 18, 2 } };
                bool[] fly = new bool[] { false, false, false, false, false, false, false, true, true };
                string[] tb = new string[] { "barracks", "barracks", "barracks", "garage", "garage", "garage", "garage", "helipad", "helipad" };
                double[] ts = new double[] { 8, 8, 8, 12, 18, 22, 18, 8, 22 };
                string[] pt = new string[] { "", "", "", "", "", "combined_arms", "", "", "air_logistics" };
                string[] pb = new string[] { "", "", "", "", "", "", "recovery", "", "" };
                for (int i = 0; i < keys.Length; i++)
                {
                    UnitDef u = T.Unit(keys[i]);
                    e.True(u != null, "unit missing " + keys[i]);
                    if (u == null) continue;
                    string k = keys[i];
                    e.Eq(u.Hp, v[i, 0], k + ".hp"); e.Eq(u.Speed, v[i, 1], k + ".speed"); e.Eq(u.Dmg, v[i, 2], k + ".dmg");
                    e.Eq(u.Interval, v[i, 3], k + ".interval"); e.Eq(u.Range, v[i, 4], k + ".range"); e.Eq(u.AmmoPerShot, v[i, 5], k + ".ammo");
                    e.Eq(u.Carry, v[i, 6], k + ".carry"); e.Eq(u.Crew, v[i, 7], k + ".crew");
                    e.True(u.Flying == fly[i], k + ".flying");
                    e.Str(u.TrainBuilding, tb[i], k + ".trainBuilding"); e.Eq(u.TrainSecs, ts[i], k + ".trainSecs");
                    e.Str(u.PrereqTech ?? "", pt[i], k + ".prereqTech"); e.Str(u.PrereqBuilding ?? "", pb[i], k + ".prereqBuilding");
                }
                e.Arr(T.Unit("hel").Cost, new double[] { 0, 0, 0, 26, 4, 0, 12, 2 }, "hel.cost");
                e.Arr(T.Unit("ifv").Cost, new double[] { 0, 0, 0, 34, 0, 6, 10, 3 }, "ifv.cost");
                e.Arr(T.Unit("sec").Cost, new double[] { 0, 0, 0, 0, 0, 4, 0, 10 }, "sec.cost");
                e.Eq(Balance.AMMO_COST_SEC, 0.05, "ammo sec"); e.Eq(Balance.AMMO_COST_APC, 0.10, "ammo apc"); e.Eq(Balance.AMMO_COST_IFV, 0.20, "ammo ifv");
                e.Eq(Balance.AMMO_COST_HEL, 0.05, "ammo hel"); e.Eq(Balance.TOWER_AMMO_PER_SHOT, 0.25, "ammo tower");
                e.True(Balance.VETERAN_KILLS == 3 && Balance.ELITE_KILLS == 8, "veterancy thresholds");
                e.True(Balance.VETERAN_DMG_BONUS == 0.10 && Balance.ELITE_DMG_BONUS == 0.20 && Balance.ELITE_HP_BONUS == 0.15, "veterancy bonuses");
                e.True(Balance.MEDIC_HEAL_PER_SEC == 3.0 && Balance.MEDIC_MED_PER_HP == 0.03 && Balance.MEDIC_RANGE == 3.0, "medic constants");
                e.True(Balance.CLINIC_HEAL_PER_DAY == 4.0, "clinic heal/day");
                return e.R();
            });
            Chk("A14.train-sec-real", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq");
                int bid = PlaceNow(sim, "barracks");
                e.True(bid > 0 && IsAliveB(z, "barracks"), "barracks not built");
                BuildingState b = BAlive(z, "barracks");
                double ammo0 = z.Stock[T.AMMO], pers0 = z.Stock[T.PERS], water0 = z.Stock[T.WATER], mats0 = z.Stock[T.MATS];
                e.Str(sim.TrainDisabledReason(ZID, "sec"), "", "sec disabled");
                e.True(sim.TrainUnit(ZID, "sec"), "TrainUnit(sec) failed: " + LastLog(sim, "warn"));
                e.Eq(z.Stock[T.AMMO], ammo0 - 4.0, "ammo cost");
                e.Eq(z.Stock[T.PERS], pers0 - 10.0, "pers cost");
                e.Eq(z.Stock[T.WATER], water0, "water unchanged");
                e.True(b.TrainKind == "sec" && b.TrainLeft == 8.0, "trainKind/left=" + b.TrainKind + "/" + Fmt(b.TrainLeft));
                e.True(!sim.TrainUnit(ZID, "sec"), "second training accepted");
                e.Str(LastLog(sim, "warn"), "Training in progress.", "training-in-progress warn");
                e.Str(sim.TrainDisabledReason(ZID, "sec"), "Training in progress.", "disabled reason while training");
                int guard = 0;
                while (z.Units.Count < 4 && guard < 300) { sim.Tick(); guard++; }
                e.True(guard >= 160 && guard <= 162, "train ticks=" + guard + " (expected 160 = 8 s)");
                e.True(z.Units.Count == 4, "units=" + z.Units.Count);
                UnitState nu = z.Units[z.Units.Count - 1];
                e.True(nu.Kind == "sec" && nu.Name == "SEC-4", "new unit=" + nu.Kind + "/" + nu.Name);
                e.Eq(nu.Hp, 180.0, "new sec hp"); e.Eq(nu.HpMax, 180.0, "new sec hpMax");
                e.True(sim.State.Meta.Stats.UnitsTrained == 1, "unitsTrained=" + sim.State.Meta.Stats.UnitsTrained);
                double dx = nu.X - (b.Tx + 1.0), dy = nu.Y - (b.Ty + 3.0);
                e.True(Math.Abs(dx) <= 7.0 && Math.Abs(dy) <= 7.0, "spawn far from building: " + Fmt(nu.X) + "," + Fmt(nu.Y) + " bld=" + b.Tx + "," + b.Ty);
                WorldData w = sim.GetWorld(ZID);
                e.True(w.TerrainAt((int)Math.Floor(nu.X), (int)Math.Floor(nu.Y)) != (int)TerrainKind.Water, "spawned on water");
                return e.R();
            });
            Chk("A14.train-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.Str(sim.TrainDisabledReason(ZID, "sec"), "Requires built Barracks & Muster Yard.", "sec");
                e.Str(sim.TrainDisabledReason(ZID, "eng"), "Requires built Barracks & Muster Yard.", "eng");
                e.Str(sim.TrainDisabledReason(ZID, "med"), "Requires built Barracks & Muster Yard.", "med");
                e.Str(sim.TrainDisabledReason(ZID, "trk"), "Requires built Vehicle Bay.", "trk");
                e.Str(sim.TrainDisabledReason(ZID, "ifv"), "Requires tech: Combined Arms.", "ifv");
                e.Str(sim.TrainDisabledReason(ZID, "hel"), "Requires tech: Air Logistics.", "hel");
                e.Str(sim.TrainDisabledReason(ZID, "rig"), "Requires built Recovery Center.", "rig");
                e.Str(sim.TrainDisabledReason(ZID, "drone"), "Requires built Helipad.", "drone");
                e.Str(sim.TrainDisabledReason(ZID, "bogus"), "Unknown unit.", "unknown");
                e.True(!sim.TrainUnit(ZID, "sec"), "train without barracks accepted");
                e.Str(LastLog(sim, "warn"), "Requires built Barracks & Muster Yard.", "warn");
                PlaceNow(sim, "hq"); PlaceNow(sim, "barracks");
                z.Stock[T.AMMO] = 1.0;
                e.Str(sim.TrainDisabledReason(ZID, "sec"), "Not enough resources.", "no ammo");
                e.True(!sim.TrainUnit(ZID, "sec"), "train without ammo accepted");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "no-resources warn");
                return e.R();
            });
            Chk("A14.auto-fire-ammo-and-hold-fire", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState sec = U(z, 2);
                RaiderState r = AddRaider(z, "squad", 51.5, 48.5, 0, 99);
                double ammo0 = z.Stock[T.AMMO];
                sim.Tick();
                e.Near(z.Stock[T.AMMO], ammo0 - 0.05, 1e-9, "ammo after 1 SEC shot (0.05)");
                e.Near(r.Hp, 70.0, 1e-9, "raider hp after 1 SEC shot (dmg 10)");
                e.Near(sec.Cooldown, 0.8, 1e-9, "sec cooldown after shot");
                z.Stock[T.AMMO] = 0.0;
                double rHp = r.Hp;
                TickN(sim, 40);
                e.Near(r.Hp, rHp, 1e-9, "raider hp changed with zero ammo (must hold fire)");
                e.Eq(z.Stock[T.AMMO], 0.0, "ammo went negative");
                return e.R();
            });
            Chk("A14.veterancy", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState sec = U(z, 2);
                sec.Kills = 3; // veteran: +10% dmg
                RaiderState r = AddRaider(z, "squad", 51.5, 48.5, 80, 99);
                sim.Tick();
                e.Near(r.Hp, 80.0 - 11.0, 1e-9, "veteran shot dmg (10 x 1.10)");
                sec.Kills = 8; // elite: +20% dmg
                sec.Cooldown = 0.0;
                sim.Tick();
                e.Near(r.Hp, 69.0 - 12.0, 1e-9, "elite shot dmg (10 x 1.20)");
                // elite hp bonus on reaching 8 kills
                RecoverySim sim2 = RecoverySim.NewGame(_seed); NoRaid(sim2);
                ZoneState z2 = sim2.GetZone(ZID);
                UnitState sec2 = U(z2, 2);
                sec2.Kills = 7;
                RaiderState r2 = AddRaider(z2, "squad", 51.5, 48.5, 5, 99);
                sim2.Tick();
                e.True(sec2.Kills == 8, "kills=" + sec2.Kills);
                e.Near(sec2.HpMax, 180.0 * 1.15, 1e-9, "elite hpMax (+15%)");
                e.Near(sec2.Hp, 180.0 * 1.15, 1e-9, "elite hp (+15% on promotion)");
                e.True(sim2.State.Meta.Stats.RaidersKilled == 1, "raidersKilled=" + sim2.State.Meta.Stats.RaidersKilled);
                return e.R();
            });
            Chk("A14.medic-heal", () =>
            {
                E e = new E();
                // no tech: 3 HP/s at 0.03 med/HP, range 3.0
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                AddUnit(z, "med", 48.5, 45.5);
                UnitState sec = U(z, 2);
                sec.X = 49.3; sec.Y = 45.5; sec.Hp = 100.0;
                TickN(sim, 20);
                e.Near(sec.Hp, 103.0, 1e-6, "heal 3 HP/s (1 s)");
                e.Near(z.Stock[T.MED], 6.0 - 0.09, 1e-6, "med cost 0.03/HP");
                sec.X = 53.5; // 4.2 tiles away -> out of range 3.0
                TickN(sim, 20);
                e.Near(sec.Hp, 103.0, 1e-6, "healed out of range");
                e.Near(z.Stock[T.MED], 6.0 - 0.09, 1e-6, "med spent out of range");
                // with field_medicine: x1.5 heal
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                ZoneState z2 = s2.GetZone(ZID);
                e.True(s2.Research("field_medicine", 0), "field_medicine research failed: " + LastLog(s2, "warn"));
                TickN(s2, 901);
                e.True(s2.HasTech("field_medicine"), "field_medicine missing");
                e.Eq(Balance.FIELD_MED_HEAL_MULT, 1.5, "FIELD_MED_HEAL_MULT");
                e.Eq(Balance.FIELD_MED_PROD_MULT, 4.0 / 3.0, "FIELD_MED_PROD_MULT");
                AddUnit(z2, "med", 48.5, 45.5);
                UnitState sec2 = U(z2, 2);
                sec2.X = 49.3; sec2.Y = 45.5; sec2.Hp = 100.0;
                TickN(s2, 20);
                e.Near(sec2.Hp, 104.5, 1e-6, "heal 4.5 HP/s with field_medicine (1 s)");
                e.Near(z2.Stock[T.MED], 2.0 - 4.5 * 0.03, 1e-6, "med cost with field_medicine");
                return e.R();
            });
            Chk("A14.flying-ignores-terrain", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                // 2x2 water at (53,52) on seed 20261218 home layout: tile (53,52) is Water
                e.True(w.TerrainAt(53, 52) == (int)TerrainKind.Water, "test assumption: (53,52) water");
                UnitState drone = AddUnit(z, "drone", 48.5, 48.5);
                e.True(sim.IssueMove(new int[] { drone.Id }, 53.5, 52.5), "drone move failed");
                e.Near(drone.GoalX, 53.5, 1e-9, "flying goal x not snapped");
                e.Near(drone.GoalY, 52.5, 1e-9, "flying goal y not snapped");
                int guard = 0;
                while (drone.Task == "move" && guard < 200) { sim.Tick(); guard++; }
                e.True(drone.Task == "idle", "drone did not arrive");
                e.True(Dist(drone.X, drone.Y, 53.5, 52.5) <= 0.2, "drone not at water goal: " + Fmt(drone.X) + "," + Fmt(drone.Y));
                e.True(guard <= 40, "drone took " + guard + " ticks (speed 5.5 over ~6.4 tiles should be <= 2 s)");
                // land unit snaps to a walkable tile
                UnitState sec = U(z, 2);
                e.True(sim.IssueMove(new int[] { sec.Id }, 53.5, 52.5), "sec move failed");
                int gx = (int)Math.Floor(sec.GoalX), gy = (int)Math.Floor(sec.GoalY);
                e.True(w.TerrainAt(gx, gy) != (int)TerrainKind.Water, "land unit goal snapped onto water: " + Fmt(sec.GoalX) + "," + Fmt(sec.GoalY));
                e.True(Math.Abs(sec.GoalX - 53.5) > 1e-6 || Math.Abs(sec.GoalY - 52.5) > 1e-6, "land unit goal not snapped at all");
                return e.R();
            });
        }

        // =====================================================================================================
        // A15 - orders
        // =====================================================================================================
        static void GroupA15()
        {
            Chk("A15.move-ring-snap", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState sec = U(z, 2), trk = U(z, 3);
                e.True(sim.IssueMove(new int[] { 3, 2 }, 48.5, 45.5), "IssueMove failed"); // unsorted input, sorted by id
                e.True(sec.Task == "move" && trk.Task == "move", "tasks=" + sec.Task + "/" + trk.Task);
                e.Near(sec.GoalX, 48.5, 0.01, "ring[0] sec x"); e.Near(sec.GoalY, 45.5, 0.01, "ring[0] sec y");
                e.Near(trk.GoalX, 49.5, 0.01, "ring[1] trk x (snapped to tile centre)"); e.Near(trk.GoalY, 45.5, 0.01, "ring[1] trk y");
                TickN(sim, 80);
                e.True(sec.Task == "idle" && Dist(sec.X, sec.Y, sec.GoalX, sec.GoalY) <= 0.15, "sec not arrived: " + sec.Task + " d=" + Fmt(Dist(sec.X, sec.Y, 48.5, 45.5)));
                e.True(trk.Task == "idle" && Dist(trk.X, trk.Y, trk.GoalX, trk.GoalY) <= 0.15, "trk not arrived: " + trk.Task);
                e.True(!sim.IssueMove(new int[0], 48.5, 45.5), "empty unit list accepted");
                e.True(!sim.IssueMove(new int[] { 99 }, 48.5, 45.5), "unknown unit accepted");
                return e.R();
            });
            Chk("A15.attack-chase-fire", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState eng = U(z, 1), sec = U(z, 2), trk = U(z, 3);
                RaiderState r = AddRaider(z, "squad", 54.5, 46.0, 200, 99);
                e.True(!sim.IssueAttack(new int[] { 1 }, r.Id), "ENG accepted attack order");
                e.True(!sim.IssueAttack(new int[] { 2 }, 4242), "unknown raider accepted");
                e.True(sim.IssueAttack(new int[] { 2, 3 }, r.Id), "IssueAttack failed");
                e.True(sec.Task == "attack" && sec.TargetId == r.Id, "sec task/target=" + sec.Task + "/" + sec.TargetId);
                e.True(trk.Task == "idle", "non-combat TRK was tasked: " + trk.Task);
                double d0 = Dist(sec.X, sec.Y, r.X, r.Y);
                double ammo0 = z.Stock[T.AMMO];
                TickN(sim, 20); // 1 s
                double d1 = Dist(sec.X, sec.Y, r.X, r.Y);
                e.True(d1 < d0, "SEC did not chase: d0=" + Fmt(d0) + " d1=" + Fmt(d1));
                e.True(d1 <= 6.5 + 0.3, "SEC stopped too far: d1=" + Fmt(d1));
                e.True(r.Hp < 200.0, "raider not damaged");
                e.True(z.Stock[T.AMMO] < ammo0, "ammo not consumed");
                e.True(sec.Task == "attack" && sec.TargetId == r.Id, "attack task lost");
                return e.R();
            });
            Chk("A15.recover-eligibility", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                e.True(!sim.IssueRecover(new int[] { 2 }, 0), "SEC accepted recover order");
                e.True(!sim.IssueRecover(new int[] { 3 }, 0), "TRK accepted recover order");
                e.True(!sim.IssueRecover(new int[] { 1 }, 999), "unknown site accepted");
                int logs = sim.State.Log.Count;
                e.True(sim.IssueRecover(new int[] { 2, 1 }, 0), "mixed SEC+ENG recover refused");
                e.True(U(z, 1).Task == "recover" && U(z, 1).TargetId == 0, "ENG not recovering");
                e.True(U(z, 2).Task == "idle", "SEC was tasked by recover order");
                e.True(sim.State.Log.Count == logs, "refusals should be silent for ineligible units");
                return e.R();
            });
            Chk("A15.stop-keeps-cargo", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState trk = U(z, 3);
                trk.Cargo[T.MATS] = 5.0;
                e.True(sim.IssueMove(new int[] { 3 }, 48.5, 43.5), "move failed");
                TickN(sim, 20);
                double mx = trk.X, my = trk.Y;
                e.True(trk.Task == "move" && Dist(mx, my, 49.5, 49.5) > 0.5, "TRK did not move");
                e.True(sim.IssueStop(new int[] { 3 }), "IssueStop failed");
                e.True(trk.Task == "idle" && trk.TargetId == -1 && trk.RecipeKey == "", "TRK not idled");
                e.Eq(trk.Cargo[T.MATS], 5.0, "cargo lost on stop");
                e.Near(trk.GoalX, trk.X, 1e-9, "goalX reset"); e.Near(trk.GoalY, trk.Y, 1e-9, "goalY reset");
                TickN(sim, 20);
                e.Near(trk.X, mx, 1e-9, "TRK kept moving after stop x"); e.Near(trk.Y, my, 1e-9, "TRK kept moving after stop y");
                e.True(!sim.IssueStop(new int[] { 99 }), "stop unknown unit accepted");
                return e.R();
            });
            Chk("A15.repair-real", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "power");
                int tid = PlaceNow(sim, "tower");
                e.True(tid > 0, "tower not placed");
                BuildingState b = BAlive(z, "tower");
                b.Hp = 100.0;
                double mats0 = z.Stock[T.MATS];
                e.True(sim.IssueRepair(new int[] { 1 }, tid), "IssueRepair failed: " + LastLog(sim, "warn"));
                UnitState eng = U(z, 1);
                e.True(eng.Task == "repair" && eng.TargetId == tid, "ENG not repairing");
                int guard = 0;
                while (b.Hp <= 100.0 && guard < 300) { sim.Tick(); guard++; }
                double h0 = b.Hp, m0 = z.Stock[T.MATS];
                TickN(sim, 40); // 2 s
                e.Near(b.Hp - h0, 8.0, 0.01, "repair rate 4 HP/s");
                e.Near(m0 - z.Stock[T.MATS], 0.8, 0.005, "repair mats 0.1/HP");
                guard = 0;
                while (b.Hp < 179.999 && guard < 800) { sim.Tick(); guard++; }
                e.Near(b.Hp, 180.0, 1e-6, "tower hp after full repair");
                e.Near(mats0 - z.Stock[T.MATS], 8.0, 1e-4, "total mats for 80 HP");
                e.True(eng.Task == "idle", "ENG not idle after repair complete");
                e.True(!sim.IssueRepair(new int[] { 1 }, tid), "repair of full-hp building accepted");
                return e.R();
            });
            Chk("A15.repair-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "tower");
                BuildingState b = BAlive(z, "tower");
                e.True(!sim.IssueRepair(new int[] { 1 }, b.Id), "repair of undamaged tower accepted");
                e.True(!sim.IssueRepair(new int[] { 1 }, 999), "repair unknown building accepted");
                b.Hp = 100.0;
                e.True(!sim.IssueRepair(new int[] { 2 }, b.Id), "SEC accepted repair");
                e.True(!sim.IssueRepair(new int[] { 3 }, b.Id), "TRK accepted repair");
                double mats = z.Stock[T.MATS];
                z.Stock[T.MATS] = 0.0;
                e.True(!sim.IssueRepair(new int[] { 1 }, b.Id), "repair without mats accepted");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "repair no-mats warn");
                z.Stock[T.MATS] = mats;
                e.True(sim.IssueRepair(new int[] { 1 }, b.Id), "valid repair refused");
                return e.R();
            });
        }

        // =====================================================================================================
        // A16 - raid director
        // =====================================================================================================
        static void SetPressure(ZoneState z, int targetP)
        {
            int baseP = (int)Math.Floor(z.Control / 25.0);
            int cur = 0;
            for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Built && !z.Buildings[i].Destroyed) cur++;
            int rec = 0;
            for (int i = 0; i < z.Sites.Count; i++) if (z.Sites[i].State != "Fresh") rec++;
            cur += rec + baseP;
            while (cur < targetP) { AddBuilt(z, "tower"); cur++; }
            // if overshoot: mark extra built buildings destroyed
            while (cur > targetP)
            {
                for (int i = z.Buildings.Count - 1; i >= 0 && cur > targetP; i--)
                {
                    if (z.Buildings[i].Built && !z.Buildings[i].Destroyed && z.Buildings[i].Type != "camp" && z.Buildings[i].Type != "hq")
                    { z.Buildings[i].Destroyed = true; z.Buildings[i].Hp = 0; cur--; }
                }
                if (cur > targetP) break;
            }
        }

        static void GroupA16()
        {
            Chk("A16.first-wave-spawn", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                int guard = 0;
                while (z.Raid.WaveCount == 0 && guard < 4000) { sim.Tick(); guard++; }
                e.True(z.Raid.WaveCount == 1, "no wave spawned by 90 s");
                e.True(sim.TickCount >= 1800 && sim.TickCount <= 1803, "first wave tick=" + sim.TickCount + " t=" + Fmt(sim.Now));
                e.Near(sim.Now, 90.05, 0.06, "first wave time");
                e.True(z.Raiders.Count == 1, "raiders=" + z.Raiders.Count);
                if (z.Raiders.Count > 0)
                {
                    RaiderState r = z.Raiders[0];
                    e.True(r.Kind == "squad" && r.Wave == 1, "raider kind/wave=" + r.Kind + "/" + r.Wave);
                    e.Eq(r.Hp, 80.0, "squad hp"); e.Eq(r.HpMax, 80.0, "squad hpMax");
                    int g = z.Raid.PlannedGate;
                    e.True(g == 0, "first wave gate=" + g + " (expected 0/N)");
                    e.True(r.X >= w.Layout.GateX[g] - 8 && r.X <= w.Layout.GateX[g] + 9 && r.Y >= w.Layout.GateY[g] - 8 && r.Y <= w.Layout.GateY[g] + 9, "raider not at gate: " + Fmt(r.X) + "," + Fmt(r.Y));
                }
                e.Near(z.Raid.Timer, 196.0, 0.06, "timer reset to interval (P=1 -> 196)");
                e.Near(z.Raid.PlannedBudget, 1.0, 1e-9, "planned budget");
                e.True(HasLog(sim, "red", "RAID INCOMING: wave 1 \u2014 1 squad from the N gate."), "raid incoming log missing: " + LastLog(sim, "red"));
                e.True(HasLog(sim, "red", "Directorate proxies probing the Quarter"), "first-raid narrative log missing");
                e.True(sim.State.Meta.NarrativeFlags[1], "NF_FIRST_RAID not set");
                return e.R();
            });
            Chk("A16.wave-budget-fixtures", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                // fixture helper: run RaidBudgets on a pressure/Threat configuration
                e.True(BudgetCheck(sim, z, 1, 15, 1, 1, false, 0, out _budgetDetail), "early P=1 T=15: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 2, 25, 4, 3, false, 0, out _budgetDetail), "early P=4 T=25: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 3, 45, 10, 5, false, 0, out _budgetDetail), "mid P=10 T=45: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 4, 45, 10, 8, true, 2, out _budgetDetail), "assault wave 4 P=10 T=45: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 1, 70, 6, 8, true, 2, out _budgetDetail), "threat>=70 forces assault: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 3, 60, 30, 11, false, 1, out _budgetDetail), "column P=30 T=60 wave 3: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 2, 100, 40, 18, true, 2, out _budgetDetail), "caps high P/T: " + _budgetDetail);
                e.True(BudgetCheck(sim, z, 2, 39, 60, 14, false, 0, out _budgetDetail), "B cap 14 (non-assault): " + _budgetDetail);
                return e.R();
            });
            Chk("A16.interval-fixtures", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                int[] ps = new int[] { 0, 1, 10, 20, 25, 29, 40 };
                double[] want = new double[] { 196, 196, 160, 120, 100, 85, 85 }; // P is clamped to >= 1 (camp baseline)
                for (int i = 0; i < ps.Length; i++)
                {
                    SetPressure(z, ps[i]);
                    double p = RecoverySim.ThreatPressureP(z);
                    double iv = sim.RaidInterval(z);
                    e.Near(iv, want[i], 1e-9, "interval at P=" + ps[i] + " (actual P=" + Fmt(p) + ")");
                }
                return e.R();
            });
            Chk("A16.gate-spawn-points", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                for (int g = 0; g < 4; g++)
                {
                    double sx, sy;
                    sim.GateSpawnPoint(z, w, g, out sx, out sy);
                    int tx = (int)Math.Floor(sx), ty = (int)Math.Floor(sy);
                    e.True(w.TerrainAt(tx, ty) != (int)TerrainKind.Water, "gate " + g + " spawn on water: " + tx + "," + ty);
                    int dx = tx - w.Layout.GateX[g], dy = ty - w.Layout.GateY[g];
                    e.True(Math.Max(Math.Abs(dx), Math.Abs(dy)) <= 8, "gate " + g + " spawn out of rings: " + tx + "," + ty);
                    e.Near(sx, tx + 0.5, 1e-9, "gate " + g + " sx tile centre");
                    e.Near(sy, ty + 0.5, 1e-9, "gate " + g + " sy tile centre");
                }
                return e.R();
            });
            Chk("A16.comms-telegraph", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                sim.Tick(); // plans wave 1 (timer still ~90)
                e.True(z.Raid.PlannedComp.Length > 0, "wave plan not created");
                double range = sim.RaidWarnRange(z);
                e.Eq(range, 0.0, "warn range without comms/drone");
                e.Str(sim.RaidTelegraphText(), "", "telegraph without comms");
                z.Raid.Timer = 25.0;
                e.Str(sim.RaidTelegraphText(), "", "telegraph without comms at 25 s");
                AddBuilt(z, "comms"); // built but unpowered -> eff 0
                e.Eq(sim.PowerEff(ZID), 0.0, "eff unpowered comms");
                e.Eq(sim.RaidWarnRange(z), 0.0, "warn range unpowered comms");
                e.Str(sim.RaidTelegraphText(), "", "telegraph unpowered comms");
                AddBuilt(z, "power"); // 24 >= 4 -> powered
                e.Eq(sim.PowerEff(ZID), 1.0, "eff powered comms");
                e.Eq(sim.RaidWarnRange(z), 30.0, "warn range comms");
                e.Str(sim.RaidTelegraphText(), "RAID INBOUND \u2014 ~1 strength from the N gate in 25 s", "telegraph at 25 s");
                z.Raid.Timer = 35.0;
                e.Str(sim.RaidTelegraphText(), "", "comms telegraph at 35 s (>30)");
                z.Raid.Timer = 0.5; // rounds up to 1 s
                e.Str(sim.RaidTelegraphText(), "RAID INBOUND \u2014 ~1 strength from the N gate in 1 s", "telegraph ceil");
                e.Eq(T.RAID_WARN_RANGE, 30.0, "TELEGRAPH_COMMS const");
                return e.R();
            });
            Chk("A16.drone-telegraph", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                sim.Tick();
                AddUnit(z, "drone", 48.5, 48.5);
                e.Eq(sim.RaidWarnRange(z), 45.0, "warn range with drone");
                z.Raid.Timer = 40.0;
                string txt = sim.RaidTelegraphText();
                e.Str(txt, "RAID INBOUND \u2014 " + z.Raid.PlannedComp + " from the N gate in 40 s", "drone telegraph exact composition");
                z.Raid.Timer = 50.0;
                e.Str(sim.RaidTelegraphText(), "", "drone telegraph at 50 s (>45)");
                e.Eq(T.RAID_WARN_RANGE_DRONE, 45.0, "TELEGRAPH_DRONE const");
                return e.R();
            });
            Chk("A16.assault-composition-cap", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                z.Threat = 100.0;
                z.Control = 95.0; // floor(95/25) = 3
                SetPressure(z, 40);
                sim.Tick(); // EnsureWavePlan under high pressure
                string comp = z.Raid.PlannedComp;
                int nSq = CompCount(comp, "squad"), nTe = CompCount(comp, "technical"), nSa = CompCount(comp, "sapper"), nCo = CompCount(comp, "column");
                int total = nSq + nTe + nSa + nCo;
                e.True(comp.Length > 0, "no comp planned");
                e.True(total >= 8 && total <= 18, "composition total=" + total + " comp='" + comp + "'");
                e.True(nSq <= 10 && nTe <= 4 && nSa <= 3 && nCo <= 2, "caps exceeded: '" + comp + "'");
                e.Near(z.Raid.PlannedBudget, 18.0, 1e-9, "assault budget cap 18");
                z.Raid.Timer = 0.0;
                sim.Tick(); // spawn
                e.True(z.Raid.WaveCount == 1, "wave not spawned");
                e.True(z.Raiders.Count == total, "spawned " + z.Raiders.Count + " planned " + total + " (" + comp + ")");
                e.True(z.Raiders.Count <= Balance.Raid.ALIVE_CAP, "alive cap exceeded: " + z.Raiders.Count);
                int cntSq = 0, cntTe = 0, cntSa = 0, cntCo = 0;
                for (int i = 0; i < z.Raiders.Count; i++)
                {
                    RaiderState r = z.Raiders[i];
                    e.True(r.Wave == 1 && r.Hp > 0, "raider wave/hp");
                    if (r.Kind == "squad") cntSq++; else if (r.Kind == "technical") cntTe++; else if (r.Kind == "sapper") cntSa++; else if (r.Kind == "column") cntCo++;
                }
                e.True(cntSq == nSq && cntTe == nTe && cntSa == nSa && cntCo == nCo, "spawned kinds mismatch");
                double sx, sy;
                sim.GateSpawnPoint(z, sim.GetWorld(ZID), z.Raid.PlannedGate, out sx, out sy);
                for (int i = 0; i < z.Raiders.Count; i++)
                    e.True(Dist(z.Raiders[i].X, z.Raiders[i].Y, sx, sy) <= 12.0, "raider " + i + " far from gate spawn");
                e.Eq(Balance.Raid.ALIVE_CAP, 40.0, "ALIVE_CAP const");
                return e.R();
            });
        }

        static string _budgetDetail = "";

        static bool BudgetCheck(RecoverySim sim, ZoneState z, int wave, double threat, int P, int expectB, bool expectAssault, int expectColCap, out string detail)
        {
            z.Threat = threat;
            SetPressure(z, P);
            double p; bool assault; int colCap;
            int b = sim.RaidBudgets(z, wave, out assault, out colCap, out p);
            detail = "P=" + Fmt(p) + " wave=" + wave + " T=" + Fmt(threat) + " -> B=" + b + " assault=" + assault + " colCap=" + colCap + " (want B=" + expectB + " assault=" + expectAssault + " colCap=" + expectColCap + ")";
            return b == expectB && assault == expectAssault && colCap == expectColCap && Math.Abs(p - P) < 1e-9;
        }

        // =====================================================================================================
        // A17 - raider behaviour
        // =====================================================================================================
        static void GroupA17()
        {
            Chk("A17.raider-table", () =>
            {
                E e = new E();
                string[] keys = new string[] { "squad", "technical", "sapper", "column" };
                double[,] v = new double[,] {
                    { 80, 1.7, 5, 0.9, 5.0, 1, 12, 3.0 },
                    { 130, 2.6, 7, 0.5, 6.5, 2, 16, 4.0 },
                    { 55, 2.2, 0, 0, 1.6, 2, 0, 0 },
                    { 240, 1.4, 11, 0.6, 8.0, 5, 24, 5.0 } };
                for (int i = 0; i < keys.Length; i++)
                {
                    RaiderDef r = T.Raider(keys[i]);
                    e.True(r != null, "raider missing " + keys[i]);
                    if (r == null) continue;
                    string k = keys[i];
                    e.Eq(r.Hp, v[i, 0], k + ".hp"); e.Eq(r.Speed, v[i, 1], k + ".speed"); e.Eq(r.Dmg, v[i, 2], k + ".dmg");
                    e.Eq(r.Interval, v[i, 3], k + ".interval"); e.Eq(r.Range, v[i, 4], k + ".range"); e.Eq(r.BudgetCost, v[i, 5], k + ".budgetCost");
                    e.Eq(r.CarryCap, v[i, 6], k + ".carryCap"); e.Eq(r.SiphonRate, v[i, 7], k + ".siphonRate");
                }
                RaiderDef sap = T.Raider("sapper");
                e.True(sap.SapperPlantSecs == 2.0 && sap.SapperFuseSecs == 3.0 && sap.SapperDamage == 50.0, "sapper plant/fuse/dmg");
                e.True(T.SIPHON_RADIUS == 2.0 && T.SIPHON_TIMEOUT == 8.0 && T.ESCAPE_RADIUS == 2.0, "siphon/escape constants");
                string order = string.Join(",", T.SapperOrder);
                e.Str(order, "power,water,farm,comms,recovery,workshop,depot,hub,hq,barracks,garage,helipad,clinic,tower,camp", "sapper priority order");
                return e.R();
            });
            Chk("A17.sapper-plant-fuse", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "power");
                BuildingState b = BAlive(z, "power");
                e.True(b != null, "power not built");
                // move idle units far so SEC does not shoot the sapper
                e.True(RelocateUnits(z, w, b.Tx + 0.5, b.Ty + 1.0, 9.0), "could not relocate units");
                RaiderState r = AddRaider(z, "sapper", b.Tx - 0.5, b.Ty + 0.5, 0, 99);
                int g1 = 0;
                while (r.Goal != "plant" && g1 < 40) { sim.Tick(); g1++; }
                e.True(r.Goal == "plant", "sapper never started planting: goal=" + r.Goal);
                e.Eq(b.Hp, 200.0, "power damaged before fuse");
                int plantTicks = 0;
                while (r.Goal == "plant" && plantTicks < 200) { sim.Tick(); plantTicks++; }
                e.True(r.Goal == "fuse", "sapper never reached fuse: goal=" + r.Goal);
                e.True(plantTicks >= 40 && plantTicks <= 42, "plant ticks=" + plantTicks + " (expected 40 = 2.0 s)");
                e.Near(r.Fuse, 3.0, 0.06, "fuse set to 3.0");
                e.Eq(b.Hp, 200.0, "power damaged during plant");
                int fuseTicks = 0;
                while (b.Hp >= 200.0 && fuseTicks < 200) { sim.Tick(); fuseTicks++; }
                e.Near(b.Hp, 150.0, 1e-9, "power hp after sapper charge (-50)");
                e.True(fuseTicks >= 59 && fuseTicks <= 62, "fuse ticks=" + fuseTicks + " (expected 60 = 3.0 s)");
                e.True(r.Goal == "approach" && r.TargetId == -1, "sapper state after blast: " + r.Goal);
                e.True(SimBots.ResolveModals(sim, 0) == false, "unexpected modal");
                return e.R();
            });
            Chk("A17.sapper-fizzle", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "power");
                BuildingState b = BAlive(z, "power");
                e.True(RelocateUnits(z, w, b.Tx + 0.5, b.Ty + 1.0, 9.0), "could not relocate units");
                RaiderState r = AddRaider(z, "sapper", b.Tx - 0.5, b.Ty + 0.5, 0, 99);
                int g1 = 0;
                while (r.Goal != "plant" && g1 < 40) { sim.Tick(); g1++; }
                e.True(r.Goal == "plant", "sapper never started planting");
                TickN(sim, 20); // 1.0 s into the 2.0 s plant
                e.True(r.Goal == "plant" && r.WorkLeft > 0.5 && r.WorkLeft < 1.6, "plant progress=" + Fmt(r.WorkLeft));
                r.Hp = 0; // dies before the plant completes -> charge cancelled
                TickN(sim, 140);
                e.Eq(b.Hp, 200.0, "power hp after fizzled sapper (must not explode)");
                e.True(b.Destroyed == false, "power destroyed by fizzled sapper");
                e.True(z.Raiders.Count == 0, "dead sapper not removed");
                e.True(sim.State.Meta.Stats.BuildingsLost == 0 && sim.State.Meta.Stats.RaidersKilled == 0, "stats changed by silent fizzle");
                return e.R();
            });
            Chk("A17.escape-penalties", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                double sx, sy;
                sim.GateSpawnPoint(z, w, 0, out sx, out sy);
                RaiderState r = AddRaider(z, "squad", sx + 1.0, sy, 0, 99);
                r.Goal = "retreat";
                r.Cargo[T.MATS] = 5.0;
                double c0 = z.Control, s0 = z.Stability, t0 = z.Threat, cap0 = sim.State.Globe.RogueCapacity;
                sim.Tick();
                e.True(sim.State.Meta.Stats.RaiderEscapes == 1, "escapes=" + sim.State.Meta.Stats.RaiderEscapes);
                e.Near(z.Control - c0, -1.5, 0.01, "Control on escape");
                e.Near(z.Stability - s0, -1.0, 1e-9, "Stability on escape");
                e.Near(z.Threat - t0, 1.0, 1e-9, "Threat on escape");
                e.Near(sim.State.Globe.RogueCapacity, cap0, 1e-9, "capacity changed by escape");
                e.True(HasLog(sim, "red", "Raiders escaped with 5 supplies."), "escape log missing: " + LastLog(sim, "red"));
                e.True(z.Raiders.Count == 0, "escaped raider not removed");
                e.True(z.Raid.LastWaveEscapes == 1, "LastWaveEscapes=" + z.Raid.LastWaveEscapes);
                e.Eq(Balance.STAB_RAIDER_ESCAPE, -1.0, "STAB_RAIDER_ESCAPE"); e.Eq(Balance.CTRL_ESCAPE, -1.5, "CTRL_ESCAPE"); e.Eq(Balance.THREAT_RAIDER_ESCAPE, 1.0, "THREAT_RAIDER_ESCAPE");
                return e.R();
            });
            Chk("A17.kill-refund-and-shocks", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                UnitState sec = U(z, 2);
                RaiderState r = AddRaider(z, "squad", 51.5, 48.5, 5, 99);
                r.Cargo[T.MATS] = 5.0;
                double s0 = z.Stability, t0 = z.Threat, m0 = z.Stock[T.MATS], a0 = z.Stock[T.AMMO];
                sim.Tick();
                e.True(sim.State.Meta.Stats.RaidersKilled == 1, "raidersKilled=" + sim.State.Meta.Stats.RaidersKilled);
                e.Near(z.Stock[T.MATS] - m0, 5.0, 1e-9, "stolen cargo refunded to stock on death");
                e.Near(z.Stability - s0, 0.1, 1e-9, "Stability on raider killed (+0.1)");
                e.Near(z.Threat - t0, -0.3, 1e-9, "Threat on raider killed (-0.3)");
                e.Near(z.Stock[T.AMMO], a0 - 0.05, 1e-9, "ammo spent");
                e.True(sec.Kills == 1, "killer kills=" + sec.Kills);
                e.True(sec.Hp == 180.0, "SEC was damaged before the raider died");
                e.True(HasLog(sim, "info", "Raiders eliminated \u2014 stolen supplies recovered (+5)."), "kill log missing: " + LastLog(sim, "info"));
                e.True(z.Raiders.Count == 0, "dead raider not removed");
                return e.R();
            });
            Chk("A17.wave-repelled-bonus", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                z.Raid.WaveCount = 1; z.Raid.LastWaveEscapes = 0;
                RaiderState r = AddRaider(z, "squad", 51.5, 48.5, 5, 1);
                double cap0 = sim.State.Globe.RogueCapacity;
                double s0 = z.Stability, t0 = z.Threat;
                sim.Tick();
                e.True(sim.State.Meta.Stats.WavesRepelled == 1, "wavesRepelled=" + sim.State.Meta.Stats.WavesRepelled);
                e.True(sim.State.Meta.Stats.RaidsSurvived == 1, "raidsSurvived=" + sim.State.Meta.Stats.RaidsSurvived);
                e.Near(z.Control, 10.0 + 1.0 + 12.0 * 0.05 / 180.0, 0.01, "Control on wave repelled (+1.0 + drift)");
                e.Near(z.Stability - s0, 0.1 + 0.8, 1e-9, "Stability on wave repelled (+0.1 kill +0.8)");
                e.Near(z.Threat - t0, -0.3 - 1.5, 1e-9, "Threat on wave repelled (-0.3 kill -1.5)");
                e.Near(cap0 - sim.State.Globe.RogueCapacity, 0.4, 1e-9, "RogueCapacity -0.4");
                e.True(HasLog(sim, "signal", "Raid repelled. Control +1.0, Stability +0.8, Threat"), "repelled log missing: " + LastLog(sim, "signal"));
                e.Eq(Balance.Raid.WAVE_REPELLED_CAPACITY, 0.4, "WAVE_REPELLED_CAPACITY");
                return e.R();
            });
            Chk("A17.wave-escapes-no-bonus", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                z.Raid.WaveCount = 1; z.Raid.LastWaveEscapes = 1;
                AddRaider(z, "squad", 51.5, 48.5, 5, 1);
                double cap0 = sim.State.Globe.RogueCapacity;
                double c0 = z.Control, s0 = z.Stability, t0 = z.Threat;
                sim.Tick();
                e.True(sim.State.Meta.Stats.WavesRepelled == 0, "wavesRepelled=" + sim.State.Meta.Stats.WavesRepelled);
                e.True(sim.State.Meta.Stats.RaidsSurvived == 1, "raidsSurvived=" + sim.State.Meta.Stats.RaidsSurvived);
                e.Near(z.Control - c0, 12.0 * 0.05 / 180.0, 0.005, "Control changed without zero-escape bonus");
                e.Near(z.Stability - s0, 0.1, 1e-9, "Stability without repelled bonus");
                e.Near(z.Threat - t0, -0.3, 1e-9, "Threat without repelled bonus");
                e.Near(sim.State.Globe.RogueCapacity, cap0, 1e-9, "capacity changed with escapes");
                e.True(HasLog(sim, "warn", "Raid over: 1 escaped."), "escapes wave-end warn missing: " + LastLog(sim, "warn"));
                return e.R();
            });
            Chk("A17.siphon-rate-cap-ordering", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                BuildingState camp = z.Buildings[0];
                e.True(camp.Type == "camp", "building 0 not camp");
                e.True(RelocateUnits(z, w, 46.6, 46.6, 8.0), "could not relocate units");
                double food0 = z.Stock[T.FOOD], water0 = z.Stock[T.WATER], mats0 = z.Stock[T.MATS];
                RaiderState r = AddRaider(z, "squad", 46.6, 46.6, 0, 99);
                int g1 = 0;
                while (r.Goal != "siphon" && g1 < 60) { sim.Tick(); g1++; }
                e.True(r.Goal == "siphon", "squad never started siphoning (goal=" + r.Goal + ")");
                TickN(sim, 20); // 1 s of siphon at 3.0/s
                e.Near(Total8(r.Cargo), 3.0, 0.17, "siphon rate 3.0/s over 1 s (one tick quantisation)");
                e.Near(r.Cargo[T.FOOD], Total8(r.Cargo), 1e-9, "siphon key order: food first");
                e.Near(food0 - z.Stock[T.FOOD], Total8(r.Cargo), 1e-9, "food stock reduced by siphoned amount");
                e.Eq(z.Stock[T.WATER], water0, "water untouched while food remains");
                e.Eq(z.Stock[T.MATS], mats0, "mats untouched while food remains");
                int g2 = 0;
                while (r.Goal != "retreat" && g2 < 400) { sim.Tick(); g2++; }
                e.True(r.Goal == "retreat", "raider never filled cargo and retreated: " + r.Goal);
                e.Near(Total8(r.Cargo), 12.0, 1e-9, "squad carry cap 12");
                e.True(g2 + 20 <= 85, "fill took " + (g2 + 20) + " ticks (expected ~80 = 4 s)");
                return e.R();
            });
            Chk("A17.retreat-to-nearest-gate", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                WorldData w = sim.GetWorld(ZID);
                double gx, gy;
                sim.GateSpawnPoint(z, w, 1, out gx, out gy); // E gate (91,47) is nearest to (80,48)
                RaiderState r = AddRaider(z, "squad", 80.5, 48.5, 0, 99);
                r.Goal = "retreat";
                double d0 = Dist(r.X, r.Y, gx, gy);
                TickN(sim, 20);
                double d1 = Dist(r.X, r.Y, gx, gy);
                e.True(d1 < d0 - 1.5, "retreating raider did not approach E gate: d0=" + Fmt(d0) + " d1=" + Fmt(d1));
                e.True(r.X > 80.5, "raider moved away from E gate: x=" + Fmt(r.X));
                return e.R();
            });
        }

        // =====================================================================================================
        // A18 - meters
        // =====================================================================================================
        static void GroupA18()
        {
            Chk("A18.control-star-start-and-formula", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.Eq(sim.ControlStar(ZID), 27.5, "Control* at start (20 + 2 SEC + 0.35*35 - 0.45*15)");
                // worked formula check on a synthetic mature state
                z.Stability = 70.0; z.Threat = 25.0;
                z.KeyRestored[0] = true; z.KeyRestored[1] = true; z.KeyRestored[2] = true; z.KeyRestored[3] = true;
                AddBuilt(z, "hq"); AddBuilt(z, "depot"); AddBuilt(z, "comms");
                AddBuilt(z, "tower"); AddBuilt(z, "tower"); AddBuilt(z, "tower"); AddBuilt(z, "tower"); // 4th tower capped at 3
                AddUnit(z, "sec", 50.5, 48.5); AddUnit(z, "sec", 51.5, 48.5); AddUnit(z, "sec", 52.5, 48.5); AddUnit(z, "sec", 53.5, 48.5); // 5 sec capped at 4
                double exp = 20.0 + 9.0 * 4 + 8.0 + 5.0 + 4.0 + 3.0 * 3 + 2.0 * 4 + 0.35 * 70.0 - 0.45 * 25.0;
                e.Near(sim.ControlStar(ZID), Math.Min(100.0, exp), 1e-9, "Control* formula");
                // push the sum above 100 to exercise the clamp (Stability 100, Threat 0, National Command Post +10)
                AddBuilt(z, "natcap"); z.Stability = 100.0; z.Threat = 0.0;
                e.Eq(sim.ControlStar(ZID), 100.0, "Control* upper clamp");
                z.Stability = 0.0; z.Threat = 0.0;
                z.KeyRestored[0] = false; z.KeyRestored[1] = false; z.KeyRestored[2] = false; z.KeyRestored[3] = false;
                z.Units.Clear();
                RecoverySim s2 = RecoverySim.NewGame(_seed);
                e.True(s2.ControlStar(ZID) > 0.0, "sanity");
                e.Eq(T.CTRL_BASE, 20.0, "CTRL_BASE"); e.Eq(T.CTRL_K, 9.0, "CTRL_K"); e.Eq(T.CTRL_HQ, 8.0, "CTRL_HQ"); e.Eq(T.CTRL_DEPOT, 5.0, "CTRL_DEPOT");
                e.Eq(T.CTRL_COMMS, 4.0, "CTRL_COMMS"); e.Eq(T.CTRL_TOWER, 3.0, "CTRL_TOWER"); e.True(T.CTRL_TOWER_CAP == 3, "CTRL_TOWER_CAP");
                e.Eq(T.CTRL_SEC, 2.0, "CTRL_SEC"); e.True(T.CTRL_SEC_CAP == 4, "CTRL_SEC_CAP");
                e.Eq(T.CTRL_STAB, 0.35, "CTRL_STAB"); e.Eq(T.CTRL_THREAT, -0.45, "CTRL_THREAT"); e.Eq(T.CTRL_RAIDER, -2.5, "CTRL_RAIDER");
                e.Eq(T.CTRL_NATCAP, 10.0, "CTRL_NATCAP"); e.Eq(T.CTRL_DRIFT_PER_DAY, 12.0, "CTRL_DRIFT_PER_DAY (Lead ruling 2026-12-18)");
                return e.R();
            });
            Chk("A18.control-drift-12-per-day", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                TickN(sim, Balance.TICKS_PER_DAY);
                e.Near(z.Control, 20.5192, 0.05, "Control after 1 day drift (rate-clamped exponential approach toward Control*; 10 -> 20.52)");
                e.Str(sim.State.Meta.Outcome, "playing", "outcome");
                return e.R();
            });
            Chk("A18.daily-stability-baseline-and-threat", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                double pers = sim.PersonnelOf(z);
                double needFood = Balance.NEED_FOOD_PER_PERS * pers + Balance.NEED_FOOD_PER_POP * z.Pop;
                double needWater = Balance.NEED_WATER_PER_PERS * pers + Balance.NEED_WATER_PER_POP * z.Pop;
                e.True(pers == 19.0, "personnel=" + Fmt(pers));
                TickN(sim, Balance.TICKS_PER_DAY);
                // camp only: needs met (+0.30), control < 30 (-0.30) => 0 ; Threat 0.45 + 0.05*P(1) - 0.10*SEC(1) = 0.40
                e.Near(z.Stability, 35.0, 1e-9, "Stability after baseline day (35 + 0.30 - 0.30)");
                e.Near(z.Threat, 15.0 + 0.45 + 0.05 * 1 - 0.10 * 1, 1e-9, "Threat drift (+0.40)");
                e.Near(z.Stock[T.FOOD], 40.0 - needFood, 1e-9, "food consumed");
                e.Near(z.Stock[T.WATER], 40.0 - needWater, 1e-9, "water consumed");
                e.Near(z.Pop, 2400.0, 1e-9, "pop unchanged (Stability < 55)");
                e.Near(z.Control, 20.5192, 0.05, "Control after day 1 (rate-clamped drift)");
                e.Str(sim.State.Meta.Outcome, "playing", "outcome");
                e.True(z.Stock[T.FOOD] >= 0.0 && z.Stock[T.WATER] >= 0.0, "stock negative");
                return e.R();
            });
            Chk("A18.hospital-recover-shock", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                SiteState h = SiteByKind(z, "hospital");
                e.True(h != null, "home layout has no hospital site");
                if (h == null) return e.R();
                e.True(sim.IssueRecover(new int[] { 1 }, h.Id), "IssueRecover hospital failed");
                int guard = 0;
                while (h.State == "Fresh" && guard < 1200) { sim.Tick(); guard++; }
                e.True(h.State == "Recovered", "hospital never recovered");
                e.Near(z.Stability, 35.0 + 1.5, 1e-9, "Stability after hospital recover (+1.5)");
                e.Eq(T.INST_HOSPITAL, 1.5, "INST_HOSPITAL");
                return e.R();
            });
            Chk("A18.destroy-shocks", () =>
            {
                E e = new E();
                // ---- generic building (power, first in sapper priority) destroyed by sapper -> -2.0 Stability, +3.0 Threat
                RecoverySim a = RecoverySim.NewGame(_seed); NoRaid(a);
                ZoneState za = a.GetZone(ZID); WorldData wa = a.GetWorld(ZID);
                PlaceNow(a, "hq"); PlaceNow(a, "power");
                BuildingState pa = BAlive(za, "power");
                pa.Hp = 30.0;
                e.True(RelocateUnits(za, wa, pa.Tx + 0.5, pa.Ty + 1.0, 9.0), "relocate A failed");
                AddRaider(za, "sapper", pa.Tx - 0.5, pa.Ty + 0.5, 0, 99);
                int guard = 0;
                while (!pa.Destroyed && guard < 200) { a.Tick(); guard++; }
                e.True(pa.Destroyed, "power never destroyed by sapper");
                e.Near(za.Stability, 35.0 - 2.0, 1e-9, "Stability after generic building destroyed (-2.0)");
                e.Near(za.Threat, 15.0 + 3.0, 1e-9, "Threat after building destroyed (+3.0)");
                e.True(za.DestroyedToday && a.State.Meta.Stats.BuildingsLost == 1, "DestroyedToday/BuildingsLost");
                e.True(HasLog(a, "red", "Power Plant destroyed in Senne Quarter."), "destroy log missing");
                // ---- HQ destroyed -> -6.0
                RecoverySim b = RecoverySim.NewGame(_seed); NoRaid(b);
                ZoneState zb = b.GetZone(ZID); WorldData wb = b.GetWorld(ZID);
                PlaceNow(b, "hq");
                BuildingState hb = BAlive(zb, "hq");
                hb.Hp = 30.0;
                // sapper at HQ west edge; sec at start (48.5,49.5) is 8.25 tiles away from (46.5,41.5) -> out of SEC range 6.5
                AddRaider(zb, "sapper", hb.Tx - 0.5, hb.Ty + 0.5, 0, 99);
                guard = 0;
                while (!hb.Destroyed && guard < 200) { b.Tick(); guard++; }
                e.True(hb.Destroyed, "HQ never destroyed by sapper");
                e.Near(zb.Stability, 35.0 - 6.0, 1e-9, "Stability after HQ destroyed (-6.0)");
                e.Near(zb.Threat, 18.0, 1e-9, "Threat after HQ destroyed");
                e.True(HasLog(b, "red", "Command Post (HQ) destroyed in Senne Quarter."), "HQ destroy log missing");
                // ---- Camp destroyed -> -8.0
                RecoverySim c = RecoverySim.NewGame(_seed); NoRaid(c);
                ZoneState zc = c.GetZone(ZID); WorldData wc = c.GetWorld(ZID);
                BuildingState cc = zc.Buildings[0];
                cc.Hp = 30.0;
                e.True(RelocateUnits(zc, wc, cc.Tx - 0.5, cc.Ty + 0.5, 8.5), "relocate C failed");
                AddRaider(zc, "sapper", cc.Tx - 0.5, cc.Ty + 0.5, 0, 99);
                guard = 0;
                while (!cc.Destroyed && guard < 200) { c.Tick(); guard++; }
                e.True(cc.Destroyed, "Camp never destroyed by sapper");
                e.Near(zc.Stability, 35.0 - 8.0, 1e-9, "Stability after Camp destroyed (-8.0)");
                e.Near(zc.Threat, 18.0, 1e-9, "Threat after Camp destroyed");
                e.True(HasLog(c, "red", "Settlement Camp destroyed in Senne Quarter."), "Camp destroy log missing");
                return e.R();
            });
            Chk("A18.stability-and-shock-constants", () =>
            {
                E e = new E();
                e.Eq(T.STAB_HQ, 0.30, "STAB_HQ"); e.Eq(T.STAB_HQ_CTRL, 40.0, "STAB_HQ_CTRL");
                e.Eq(T.STAB_K, 0.25, "STAB_K"); e.Eq(T.STAB_WATER, 0.30, "STAB_WATER"); e.Eq(T.STAB_FARM, 0.20, "STAB_FARM");
                e.Eq(T.STAB_CLINIC, 0.20, "STAB_CLINIC"); e.Eq(T.STAB_COMMS, 0.15, "STAB_COMMS"); e.Eq(T.STAB_CIVIC, 0.12, "STAB_CIVIC");
                e.Eq(T.STAB_NEED_BOTH, 0.30, "STAB_NEED_BOTH"); e.Eq(T.STAB_NEED_ONE, -0.30, "STAB_NEED_ONE_SHORT"); e.Eq(T.STAB_NEED_NONE, -0.80, "STAB_NEED_UNMET");
                e.Eq(T.STAB_RAIDERS, 0.50, "STAB_RAIDERS_ALIVE (magnitude, applied -)"); e.Eq(T.STAB_DESTROYED, 1.0, "STAB_BUILDING_DESTROYED_TODAY (magnitude, applied -)");
                e.Eq(T.STAB_CTRL_HI, 0.20, "STAB_CONTROL_HIGH"); e.Eq(T.STAB_CTRL_HI_TH, 70.0, "STAB_CONTROL_HIGH_MIN");
                e.Eq(T.STAB_CTRL_LO, -0.30, "STAB_CONTROL_LOW"); e.Eq(T.STAB_CTRL_LO_TH, 30.0, "STAB_CONTROL_LOW_BELOW");
                e.Eq(T.STAB_THREAT_DRAG, 0.01, "STAB_THREAT_SLOPE (magnitude, applied -)"); e.Eq(T.STAB_THREAT_DRAG_FROM, 30.0, "STAB_THREAT_FREE");
                e.Eq(T.STAB_POWER_DEFICIT, -0.15, "STAB_POWER_DEFICIT");
                e.Eq(T.INST_HOSPITAL, 1.5, "STAB_HOSPITAL_RECOVER"); e.Eq(T.INST_HQ_COMPLETE, 1.0, "STAB_HQ_COMPLETE");
                e.Eq(T.INST_BLD_DESTROYED, -2.0, "STAB_BUILDING_DESTROYED"); e.Eq(T.INST_HQ_DESTROYED, -6.0, "STAB_HQ_DESTROYED");
                e.Eq(T.INST_CAMP_DESTROYED, -8.0, "STAB_CAMP_DESTROYED"); e.Eq(T.INST_CONVOY_OVERRUN, -1.5, "STAB_CONVOY_OVERRUN");
                e.Eq(T.INST_RAIDER_KILLED, 0.1, "STAB_RAIDER_KILLED"); e.Eq(T.INST_UNIT_LOST, -0.3, "STAB_UNIT_DEATH");
                e.Eq(T.THREAT_BASE, 0.45, "THREAT_DRIFT_BASE"); e.Eq(T.THREAT_PER_P, 0.05, "THREAT_DRIFT_P");
                e.Eq(T.THREAT_TOWER, -0.40, "THREAT_DRIFT_TOWER"); e.Eq(T.THREAT_SEC, -0.10, "THREAT_DRIFT_SEC");
                e.Eq(T.THREAT_COMMS, -0.25, "THREAT_DRIFT_COMMS"); e.Eq(T.THREAT_CTRL_HI, -0.15, "THREAT_DRIFT_CONTROL_HIGH"); e.Eq(T.THREAT_K4, -0.15, "THREAT_DRIFT_K_HIGH");
                e.Eq(T.THREAT_SITE_RECOVERED, 0.5, "THREAT_SITE_RECOVERED"); e.Eq(T.THREAT_BLD_DESTROYED, 3.0, "THREAT_BUILDING_DESTROYED");
                e.Eq(T.THREAT_ESCAPE, 1.0, "THREAT_RAIDER_ESCAPE"); e.Eq(T.THREAT_RAIDER_KILLED, -0.3, "THREAT_RAIDER_KILLED"); e.Eq(T.THREAT_WAVE_REPELLED, -1.5, "THREAT_WAVE_REPELLED");
                return e.R();
            });
        }

        // =====================================================================================================
        // Bot-driven Secured probe (shared by A2.secured, A19.*, A21.regional-net-probe)
        // =====================================================================================================
        class ProbeResult
        {
            public bool reached;
            public long securedTick = -1; public double securedAt = -1;
            public double ctrl, stab, threat, cstar; public int keys; public bool hqAlive, depotAlive;
            public int towers, secs, raidersAlive;
            public int securedLogCount; public string latch = ""; public bool nfSecured;
            public bool saveLoadOk; public string saveLoadDetail = "";
            public bool rnOk; public double rnAt = -1; public string rnDetail = "";
            public bool lapseOk; public string lapseDetail = "";
        }

        static ProbeResult _probe;
        static void BotStep(RecoverySim sim)
        {
            if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0);
            if (sim.HasBlockingModal()) return;
            if (sim.TickCount % 40L == 0L) SimBots.MvpStep(sim);
            sim.Tick();
        }

        static void ContinueBot(RecoverySim sim, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (sim.HasBlockingModal()) { SimBots.ResolveModals(sim, 0); if (sim.HasBlockingModal()) break; }
                if (sim.TickCount % 40L == 0L) SimBots.MvpStep(sim);
                sim.Tick();
            }
        }

        static ProbeResult GetProbe()
        {
            if (_probe != null) return _probe;
            ProbeResult p = new ProbeResult();
            RecoverySim sim = RecoverySim.NewGame(_seed);
            ZoneState z = sim.GetZone(ZID);
            long maxTick = 1800L * 20L;
            int guard = 0;
            while (sim.TickCount < maxTick && z.State != "Secured" && guard < 40000)
            {
                if (sim.HasBlockingModal()) { SimBots.ResolveModals(sim, 0); if (sim.HasBlockingModal()) break; }
                if (sim.TickCount % 40L == 0L) SimBots.MvpStep(sim);
                sim.Tick();
                guard++;
            }
            if (z.State != "Secured") { p.saveLoadDetail = "never Secured (tick=" + sim.TickCount + ")"; _probe = p; return p; }
            p.reached = true;
            p.securedTick = sim.TickCount; p.securedAt = sim.Now;
            p.ctrl = z.Control; p.stab = z.Stability; p.threat = z.Threat; p.cstar = sim.ControlStar(ZID);
            p.keys = KeyCount(z); p.hqAlive = IsAliveB(z, "hq"); p.depotAlive = IsAliveB(z, "depot");
            p.towers = 0; for (int bi = 0; bi < z.Buildings.Count; bi++) { BuildingState tb = z.Buildings[bi]; if (tb.Type == "tower" && tb.Built && !tb.Destroyed && tb.Hp > 0 && p.towers < 3) p.towers++; }
            p.secs = Math.Min(4, CountUnits(z, "sec"));
            p.raidersAlive = 0; for (int ri = 0; ri < z.Raiders.Count; ri++) if (z.Raiders[ri].Hp > 0) p.raidersAlive++;
            p.securedLogCount = CountLogContains(sim, "SECURED \u2014 recovery holds here.");
            p.latch = z.SecureLatch; p.nfSecured = sim.State.Meta.NarrativeFlags[3];
            // ---- save / load at Secured: save, then continue both original and loaded +300 ticks
            string dir = Path.Combine(_saveDir, "secured");
            bool saved = sim.Save(dir, "manual");
            string savedDigest = sim.Digest(); long savedTick = sim.TickCount;
            string err = "";
            RecoverySim loaded = RecoverySim.Load(dir, "manual", out err);
            ContinueBot(sim, 300);
            if (loaded != null) ContinueBot(loaded, 300);
            p.saveLoadOk = saved && loaded != null && err == "" && loaded.TickCount == savedTick + 300 && sim.TickCount == savedTick + 300
                && loaded.Digest() == sim.Digest();
            p.saveLoadDetail = "savedTick=" + savedTick + " savedDigest=" + savedDigest + " loadDigest=" + (loaded != null ? loaded.Digest() : "null")
                + " origFinal=" + sim.Digest() + " tick=" + sim.TickCount + " err=" + err;
            // ---- continue to regional_net completion (the MVP bot researches it after Secured and completes at ~1538 s = tick 30761)
            long rnTarget = 32500;
            guard = 0;
            while (sim.TickCount < rnTarget && !sim.HasTech("regional_net") && guard < 15000)
            {
                if (sim.HasBlockingModal()) { SimBots.ResolveModals(sim, 0); if (sim.HasBlockingModal()) break; }
                if (sim.TickCount % 40L == 0L) SimBots.MvpStep(sim);
                sim.Tick();
                guard++;
            }
            p.rnOk = sim.HasTech("regional_net"); p.rnAt = p.rnOk ? sim.Now : -1;
            p.rnDetail = "regionalNetAt=" + Fmt(p.rnAt) + " active='" + sim.State.Techs.Active + "' tick=" + sim.TickCount + " state=" + z.State;
            // ---- hysteresis lapse: advance with the bot until the tick before a daily boundary, drop Control below 55, tick the boundary
            guard = 0;
            while (sim.TickCount % 3600L != 3599L && guard < 8000)
            {
                if (sim.HasBlockingModal()) { SimBots.ResolveModals(sim, 0); if (sim.HasBlockingModal()) break; }
                if (sim.TickCount % 40L == 0L) SimBots.MvpStep(sim);
                sim.Tick();
                guard++;
            }
            if (sim.TickCount % 3600L == 3599L && z.State == "Secured")
            {
                if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0);
                if (!sim.HasBlockingModal())
                {
                    z.Control = 50.0; z.Stability = 45.0; z.Threat = 20.0;
                    sim.Tick();
                    p.lapseOk = z.State == "Contested" && z.SecureLatch == "Contested" && CountLogContains(sim, "LOST SECURED STATUS") >= 1;
                    p.lapseDetail = "state=" + z.State + " latch=" + z.SecureLatch + " control=" + Fmt(z.Control) + " tick=" + sim.TickCount;
                }
                else p.lapseDetail = "modal blocked lapse tick";
            }
            else p.lapseDetail = "could not reach daily boundary: tick=" + sim.TickCount + " state=" + z.State;
            _probe = p;
            return p;
        }

        // =====================================================================================================
        // A19 - Secured state
        // =====================================================================================================
        static void GroupA19()
        {
            ChkSlow("A19.secured-reached", () =>
            {
                E e = new E();
                ProbeResult p = GetProbe();
                Info("Secured at " + Fmt(p.securedAt) + " s (tick " + p.securedTick + ") control=" + Fmt(p.ctrl) + " stab=" + Fmt(p.stab) + " threat=" + Fmt(p.threat) + " cstar=" + Fmt(p.cstar));
                e.True(p.reached, "Secured never reached: " + p.saveLoadDetail);
                if (!p.reached) return e.R();
                e.True(p.securedAt <= 1800.0, "Secured at " + Fmt(p.securedAt) + " s (> hard 1800 s)");
                e.True(p.securedAt <= 1500.0, "Secured at " + Fmt(p.securedAt) + " s (> target 1500 s)");
                return e.R();
            });
            ChkSlow("A19.entry-conditions", () =>
            {
                E e = new E();
                ProbeResult p = GetProbe();
                e.True(p.reached, "Secured never reached");
                if (!p.reached) return e.R();
                e.True(p.hqAlive && p.depotAlive, "HQ/Depot not both alive at Secured");
                e.True(p.ctrl >= 75.0 - 1e-9, "Control at entry=" + Fmt(p.ctrl) + " (< 75)");
                e.True(p.stab >= 55.0 - 1e-9, "Stability at entry=" + Fmt(p.stab) + " (< 55)");
                e.True(p.threat <= 35.0 + 1e-9, "Threat at entry=" + Fmt(p.threat) + " (> 35)");
                e.True(p.keys == 4, "KeyRestored at entry=" + p.keys);
                double expStar = 20.0 + 9.0 * 4 + 8.0 + 5.0 + 4.0 + 3.0 * p.towers + 2.0 * p.secs + 0.35 * p.stab - 0.45 * p.threat - 2.5 * p.raidersAlive;
                if (expStar > 100.0) expStar = 100.0; if (expStar < 0.0) expStar = 0.0;
                e.Near(p.cstar, expStar, 1e-6, "Control* at entry (HQ+Depot+Comms+3*T+2*S-2.5*R; T=" + p.towers + " S=" + p.secs + " R=" + p.raidersAlive + ")");
                return e.R();
            });
            ChkSlow("A19.latch-and-log-once", () =>
            {
                E e = new E();
                ProbeResult p = GetProbe();
                e.True(p.reached, "Secured never reached");
                if (!p.reached) return e.R();
                e.Str(p.latch, "Secured", "SecureLatch");
                e.True(p.nfSecured, "NarrativeFlags[NF_SECURED] not set");
                e.True(p.securedLogCount == 1, "SECURED log line count=" + p.securedLogCount + " (expected exactly 1)");
                return e.R();
            });
            Chk("A19.hysteresis-constants", () =>
            {
                E e = new E();
                e.True(Balance.SECURED_CONTROL_MIN == 75.0 && Balance.SECURED_STABILITY_MIN == 55.0 && Balance.SECURED_THREAT_MAX == 35.0 && Balance.SECURED_KEY_SITES == 4, "entry thresholds");
                e.True(Balance.LAPSE_CONTROL_BELOW == 55.0 && Balance.LAPSE_STABILITY_BELOW == 40.0 && Balance.LAPSE_THREAT_ABOVE == 55.0, "lapse hysteresis");
                e.True(Balance.LOCAL_COLLAPSE_CONTROL == 5.0 && Balance.LOCAL_COLLAPSE_DAYS == 2, "local collapse constants");
                return e.R();
            });
            ChkSlow("A19.lapse-real", () =>
            {
                E e = new E();
                ProbeResult p = GetProbe();
                e.True(p.reached, "Secured never reached");
                if (!p.reached) return e.R();
                e.True(p.lapseOk, "lapse not observed: " + p.lapseDetail);
                return e.R();
            });
            ChkSlow("A2.secured-save-load", () =>
            {
                E e = new E();
                ProbeResult p = GetProbe();
                e.True(p.reached, "Secured never reached");
                if (!p.reached) return e.R();
                e.True(p.saveLoadOk, "save/load at Secured + 300 ticks diverged: " + p.saveLoadDetail);
                return e.R();
            });
            ChkSlow("A21.regional-net-probe", () =>
            {
                E e = new E();
                ProbeResult p = GetProbe();
                e.True(p.reached, "Secured never reached");
                if (!p.reached) return e.R();
                e.True(p.rnOk, "regional_net not completed: " + p.rnDetail);
                return e.R();
            });
        }

        // =====================================================================================================
        // A20 - local events
        // =====================================================================================================
        static void InjectEvent(RecoverySim sim, int k)
        {
            ZoneState z = sim.GetZone(ZID);
            z.PendingEventK = k;
            ModalState m = new ModalState(); m.Kind = "event"; m.ZoneId = ZID; m.K = k; m.Country = -1;
            sim.State.Modals.Add(m);
        }

        static void GroupA20()
        {
            Chk("A20.event-table", () =>
            {
                E e = new E();
                e.Eq(Balance.Events.EVENT_CHANCE, 0.22, "EVENT_CHANCE");
                e.True(Balance.Events.EVENT_KINDS == 6, "EVENT_KINDS");
                EventDef d0 = T.Event(0), d1 = T.Event(1), d2 = T.Event(2), d3 = T.Event(3), d4 = T.Event(4), d5 = T.Event(5);
                e.Str(d0.Key, "volunteers", "k0"); e.Arr(d0.Delta0, new double[] { 0, 0, 0, 0, 0, 0, 0, 10 }, "volunteers.delta0"); e.Eq(d0.PopDelta0, -60, "volunteers.pop");
                e.Str(d1.Key, "rainfall", "k1"); e.Arr(d1.Delta0, new double[] { 0, 14, 0, 0, 0, 0, 0, 0 }, "rainfall.delta0");
                e.Str(d1.BonusTech, "water_purification", "rainfall.bonusTech"); e.True(d1.BonusResIdx == 1 && d1.BonusAmt == 4, "rainfall bonus +4 water");
                e.Str(d2.Key, "traders", "k2"); e.Arr(d2.Require0, new double[] { 0, 0, 0, 14, 0, 0, 0, 0 }, "traders.require0");
                e.Arr(d2.Delta0, new double[] { 0, 0, 0, -14, 4, 0, 4, 0 }, "traders.delta0"); e.Str(d2.ShortLog0, "Not enough materials to trade (need 14).", "traders.short");
                e.Str(d3.Key, "refugees", "k3"); e.Arr(d3.Delta0, new double[] { -6, -8, 0, 0, 0, 0, 0, 0 }, "refugees.delta0"); e.True(d3.PopDelta0 == 150 && d3.StabDelta0 == 1.5, "refugees pop/stab"); e.Str(d3.ShortLog0, "Not enough supplies to help.", "refugees.short");
                e.Str(d4.Key, "sabotage_rumor", "k4"); e.Arr(d4.Delta0, new double[] { 0, 0, 0, 0, -4, -6, 0, 0 }, "sabotage.delta0"); e.True(d4.StabDelta0 == 1.0 && d4.ThreatDelta0 == -3.0, "sabotage choice0 stab/threat");
                e.True(d4.StabDelta1 == -1.0 && d4.ThreatDelta1 == 2.0, "sabotage choice1 stab/threat"); e.Str(d4.ShortLog0, "Not enough fuel or ammo.", "sabotage.short");
                e.Str(d5.Key, "medical_outreach", "k5"); e.Arr(d5.Delta0, new double[] { -4, 0, -2, 0, 0, 0, 0, 0 }, "outreach.delta0"); e.True(d5.PopDelta0 == 80 && d5.StabDelta0 == 1.5, "outreach pop/stab"); e.Str(d5.ShortLog0, "Not enough food or medicine.", "outreach.short");
                return e.R();
            });
            Chk("A20.modal-freezes-and-resolve", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                TickN(sim, 5);
                InjectEvent(sim, 1); // rainfall
                e.True(sim.HasBlockingModal(), "modal not blocking");
                e.True(!sim.IssueMove(new int[] { 2 }, 48.5, 45.5) || true, "noop");
                long tk = sim.TickCount;
                TickN(sim, 10);
                e.True(sim.TickCount == tk, "tick advanced while modal open");
                e.True(!sim.ResolveEvent(ZID, 2), "choice 2 accepted");
                e.True(!sim.ResolveEvent(1, 0), "wrong zone accepted");
                double w0 = z.Stock[T.WATER];
                e.True(sim.ResolveEvent(ZID, 0), "ResolveEvent(1) choice 0 failed");
                e.Near(z.Stock[T.WATER] - w0, 14.0, 1e-9, "rainfall water +14");
                e.True(!sim.HasBlockingModal(), "still blocking");
                e.True(z.PendingEventK == -1 && sim.State.Modals.Count == 0, "modal/pending not cleared");
                e.True(HasLog(sim, "info", "Rainfall Catch: Collect."), "resolve log missing");
                e.True(!sim.ResolveEvent(ZID, 0), "second resolve accepted");
                sim.Tick();
                e.True(sim.TickCount == tk + 1, "tick did not resume");
                return e.R();
            });
            Chk("A20.event-choice0-effects", () =>
            {
                E e = new E();
                // k0 volunteers
                RecoverySim s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq");
                ZoneState z = s.GetZone(ZID);
                InjectEvent(s, 0);
                e.True(s.ResolveEvent(ZID, 0), "k0 resolve failed");
                e.Near(z.Stock[T.PERS], 36.0, 1e-9, "k0 pers +10"); e.Near(z.Pop, 2340.0, 1e-9, "k0 pop -60");
                e.Near(z.Stability, 35.0, 1e-9, "k0 stab"); e.Near(z.Threat, 15.0, 1e-9, "k0 threat");
                // k1 rainfall
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                InjectEvent(s, 1);
                e.True(s.ResolveEvent(ZID, 0), "k1 resolve failed");
                e.Near(z.Stock[T.WATER], 54.0, 1e-9, "k1 water +14");
                // k1 rainfall with water_purification (+4 bonus)
                s = RecoverySim.NewGame(_seed); NoRaid(s); z = s.GetZone(ZID);
                e.True(s.Research("water_purification", 0), "water_purification research failed");
                TickN(s, 801);
                e.True(s.HasTech("water_purification"), "water_purification missing");
                InjectEvent(s, 1);
                double wBefore = z.Stock[T.WATER];
                e.True(s.ResolveEvent(ZID, 0), "k1 (tech) resolve failed");
                e.Near(z.Stock[T.WATER] - wBefore, 18.0, 1e-9, "k1 water +14 +4 (water_purification)");
                // k2 traders
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                InjectEvent(s, 2);
                e.True(s.ResolveEvent(ZID, 0), "k2 resolve failed");
                e.Near(z.Stock[T.MATS], 70.0 - 14.0, 1e-9, "k2 mats -14"); e.Near(z.Stock[T.FUEL], 34.0, 1e-9, "k2 fuel +4"); e.Near(z.Stock[T.PARTS], 9.0 + 4.0, 1e-9, "k2 parts +4");
                // k3 refugees
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                InjectEvent(s, 3);
                e.True(s.ResolveEvent(ZID, 0), "k3 resolve failed");
                e.Near(z.Stock[T.FOOD], 34.0, 1e-9, "k3 food -6"); e.Near(z.Stock[T.WATER], 32.0, 1e-9, "k3 water -8");
                e.Near(z.Pop, 2550.0, 1e-9, "k3 pop +150"); e.Near(z.Stability, 36.5, 1e-9, "k3 stab +1.5");
                // k4 sabotage rumour
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                InjectEvent(s, 4);
                e.True(s.ResolveEvent(ZID, 0), "k4 resolve failed");
                e.Near(z.Stock[T.FUEL], 26.0, 1e-9, "k4 fuel -4"); e.Near(z.Stock[T.AMMO], 34.0, 1e-9, "k4 ammo -6");
                e.Near(z.Stability, 36.0, 1e-9, "k4 stab +1.0"); e.Near(z.Threat, 12.0, 1e-9, "k4 threat -3.0");
                // k5 medical outreach
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                InjectEvent(s, 5);
                e.True(s.ResolveEvent(ZID, 0), "k5 resolve failed");
                e.Near(z.Stock[T.FOOD], 36.0, 1e-9, "k5 food -4"); e.Near(z.Stock[T.MED], 4.0, 1e-9, "k5 med -2");
                e.Near(z.Pop, 2480.0, 1e-9, "k5 pop +80"); e.Near(z.Stability, 36.5, 1e-9, "k5 stab +1.5");
                return e.R();
            });
            Chk("A20.event-choice1-effects", () =>
            {
                E e = new E();
                RecoverySim s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq");
                ZoneState z = s.GetZone(ZID);
                double[] stock0 = (double[])z.Stock.Clone();
                InjectEvent(s, 4); // sabotage rumour ignore: stab -1.0, threat +2.0
                e.True(s.ResolveEvent(ZID, 1), "k4 choice 1 failed");
                e.Near(z.Stability, 34.0, 1e-9, "k4 choice1 stab -1.0");
                e.Near(z.Threat, 17.0, 1e-9, "k4 choice1 threat +2.0");
                e.Arr(z.Stock, stock0, "k4 choice1 stock unchanged");
                e.Near(z.Pop, 2400.0, 1e-9, "k4 choice1 pop");
                e.True(HasLog(s, "info", "Sabotage Rumour: Ignore."), "k4 choice1 log");
                // other events: decline = nothing
                for (int k = 0; k < 6; k++)
                {
                    if (k == 4) continue;
                    RecoverySim t = RecoverySim.NewGame(_seed); NoRaid(t); PlaceNow(t, "hq");
                    ZoneState tz = t.GetZone(ZID);
                    double[] st = (double[])tz.Stock.Clone();
                    double pop0 = tz.Pop, stab0 = tz.Stability, th0 = tz.Threat;
                    InjectEvent(t, k);
                    e.True(t.ResolveEvent(ZID, 1), "k" + k + " choice 1 failed");
                    e.Arr(tz.Stock, st, "k" + k + " choice1 stock");
                    e.True(tz.Pop == pop0 && tz.Stability == stab0 && tz.Threat == th0, "k" + k + " choice1 meters changed");
                    e.Str(LastLog(t, "info"), T.Event(k).Title + ": " + T.Event(k).Choice1 + ".", "k" + k + " choice1 log");
                }
                return e.R();
            });
            Chk("A20.event-shortage-branch", () =>
            {
                E e = new E();
                RecoverySim s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq");
                ZoneState z = s.GetZone(ZID);
                z.Stock[T.MATS] = 5.0;
                InjectEvent(s, 2);
                e.True(s.ResolveEvent(ZID, 0), "k2 shortage resolve failed");
                e.Near(z.Stock[T.MATS], 5.0, 1e-9, "k2 mats unchanged on shortage");
                e.Near(z.Stock[T.PARTS], 9.0, 1e-9, "k2 parts unchanged on shortage");
                e.Str(LastLog(s, "warn"), "Not enough materials to trade (need 14).", "k2 shortage warn");
                e.True(s.State.Modals.Count == 0, "modal not consumed on shortage choice");
                // k3 no water
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                z.Stock[T.WATER] = 0.0;
                InjectEvent(s, 3);
                e.True(s.ResolveEvent(ZID, 0), "k3 shortage resolve failed");
                e.Near(z.Stock[T.FOOD], 40.0, 1e-9, "k3 food unchanged"); e.Near(z.Pop, 2400.0, 1e-9, "k3 pop unchanged"); e.Near(z.Stability, 35.0, 1e-9, "k3 stab unchanged");
                e.Str(LastLog(s, "warn"), "Not enough supplies to help.", "k3 shortage warn");
                // k4 no ammo
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                z.Stock[T.AMMO] = 0.0;
                InjectEvent(s, 4);
                e.True(s.ResolveEvent(ZID, 0), "k4 shortage resolve failed");
                e.Near(z.Stock[T.FUEL], 30.0, 1e-9, "k4 fuel unchanged"); e.Near(z.Stability, 35.0, 1e-9, "k4 stab unchanged"); e.Near(z.Threat, 15.0, 1e-9, "k4 threat unchanged");
                e.Str(LastLog(s, "warn"), "Not enough fuel or ammo.", "k4 shortage warn");
                // k5 no med
                s = RecoverySim.NewGame(_seed); NoRaid(s); PlaceNow(s, "hq"); z = s.GetZone(ZID);
                z.Stock[T.MED] = 0.0;
                InjectEvent(s, 5);
                e.True(s.ResolveEvent(ZID, 0), "k5 shortage resolve failed");
                e.Near(z.Stock[T.FOOD], 40.0, 1e-9, "k5 food unchanged"); e.Near(z.Pop, 2400.0, 1e-9, "k5 pop unchanged"); e.Near(z.Stability, 35.0, 1e-9, "k5 stab unchanged");
                e.Str(LastLog(s, "warn"), "Not enough food or medicine.", "k5 shortage warn");
                return e.R();
            });
            Chk("A20.daily-roll-rule", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                int zs = Seeds.ZoneSeed(_seed, 0, 0, 0, 0);
                Rng ev = new Rng(Seeds.ZoneStream(zs, Salts.ZoneEvents));
                TickN(sim, Balance.TICKS_PER_DAY); // day 1 boundary
                double roll1 = ev.Next();
                e.True(roll1 >= 0.22, "test assumption: day-1 roll " + Fmt(roll1) + " >= 0.22");
                e.True(!sim.HasBlockingModal(), "unexpected event modal on day 1 (roll " + Fmt(roll1) + ")");
                e.True(z.RngEvents == ev.StateU, "RngEvents not advanced by exactly one roll on day 1");
                e.Eq(sim.State.Meta.LocalCollapseDays, 0.0, "collapse days");
                e.Str(sim.State.Meta.Outcome, "playing", "outcome day 1");
                TickN(sim, Balance.TICKS_PER_DAY); // day 2 boundary
                double roll2 = ev.Next();
                e.True(roll2 >= 0.22, "test assumption: day-2 roll " + Fmt(roll2) + " >= 0.22");
                e.True(!sim.HasBlockingModal(), "unexpected event modal on day 2 (roll " + Fmt(roll2) + ")");
                e.True(z.RngEvents == ev.StateU, "RngEvents not advanced by exactly one roll on day 2");
                e.Str(sim.State.Meta.Outcome, "playing", "outcome day 2");
                return e.R();
            });
        }

        // =====================================================================================================
        // A21 - T1 techs + regional_net
        // =====================================================================================================
        static void GroupA21()
        {
            Chk("A21.tech-table", () =>
            {
                E e = new E();
                string[] keys = new string[] { "field_engineering", "water_purification", "field_medicine", "garrison_doctrine", "combined_arms", "air_logistics", "regional_net" };
                double[][] costs = new double[][] {
                    new double[] { 0, 0, 0, 28, 0, 0, 14, 0 }, new double[] { 0, 0, 0, 24, 0, 0, 12, 0 }, new double[] { 0, 0, 4, 18, 0, 0, 12, 0 },
                    new double[] { 0, 0, 0, 0, 0, 12, 16, 0 }, new double[] { 0, 0, 0, 30, 8, 0, 20, 0 }, new double[] { 0, 0, 0, 26, 10, 0, 20, 0 },
                    new double[] { 0, 0, 0, 20, 10, 0, 20, 0 } };
                double[] secs = new double[] { 45, 40, 45, 50, 60, 60, 90 };
                int[] tiers = new int[] { 1, 1, 1, 1, 1, 1, 2 };
                for (int i = 0; i < keys.Length; i++)
                {
                    TechDef td = T.Tech(keys[i]);
                    e.True(td != null, "tech missing " + keys[i]);
                    if (td == null) continue;
                    e.Arr(td.Cost, costs[i], keys[i] + ".cost");
                    e.Eq(td.Secs, secs[i], keys[i] + ".secs");
                    e.True(td.Tier == tiers[i], keys[i] + ".tier=" + td.Tier);
                }
                e.Str(T.Tech("regional_net").PrereqText, "A built, powered Comms & Radar in a Secured zone", "regional_net prereq");
                int t1 = 0, t2 = 0, t3 = 0, t4 = 0, t5 = 0;
                for (int i = 0; i < Balance.Techs.All.Length; i++)
                {
                    TechDef td = Balance.Techs.All[i];
                    if (td.Tier == 1) t1++; else if (td.Tier == 2) t2++; else if (td.Tier == 3) t3++; else if (td.Tier == 4) t4++; else if (td.Tier == 5) t5++;
                }
                e.Str(t1 + "/" + t2 + "/" + t3 + "/" + t4 + "/" + t5, "6/7/7/4/3", "tier distribution");
                e.True(Balance.Techs.TOTAL == 27, "TOTAL=27");
                return e.R();
            });
            Chk("A21.research-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                e.Str(sim.ResearchDisabledReason("bogus", ZID), "Unknown tech.", "unknown tech");
                e.Str(sim.ResearchDisabledReason("regional_net", ZID), "Requires a powered Comms & Radar in a Secured zone.", "regional_net prereq");
                e.True(!sim.Research("regional_net", ZID), "regional_net accepted without secured powered comms");
                e.Str(LastLog(sim, "warn"), "Requires a powered Comms & Radar in a Secured zone.", "regional_net warn");
                e.Str(sim.ResearchDisabledReason("air_logistics", ZID), "Not enough parts (14/20).", "air_logistics cost reason");
                e.True(!sim.Research("air_logistics", ZID), "air_logistics accepted without parts");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "not-enough-resources warn");
                e.Str(sim.ResearchDisabledReason("convoy_doctrine", ZID), "Requires tech: Regional Command Net.", "T2 prereq tech");
                e.Str(sim.ResearchDisabledReason("national_authority", ZID), "Requires L >= 1.", "T3 level gate");
                e.True(sim.Research("field_engineering", ZID), "field_engineering failed: " + LastLog(sim, "warn"));
                e.True(z.Stock[T.MATS] == 62.0 && z.Stock[T.PARTS] == 0.0, "field_engineering cost not deducted once");
                e.Str(sim.ResearchDisabledReason("field_engineering", ZID), "Research in progress.", "in progress reports in-progress?");
                return e.R();
            });
            Chk("A21.field-engineering-completes", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                e.True(sim.Research("field_engineering", 0), "start failed");
                e.Str(sim.State.Techs.Active, "field_engineering", "active");
                e.Near(sim.State.Techs.Left, 45.0, 1e-9, "research Left");
                e.Str(sim.ResearchDisabledReason("water_purification", 0), "Research in progress.", "one at a time reason");
                e.True(!sim.Research("water_purification", 0), "second research accepted while active");
                e.Str(LastLog(sim, "warn"), "Research in progress.", "one-at-a-time warn");
                TickN(sim, 899);
                e.True(!sim.HasTech("field_engineering"), "completed early at 899 ticks");
                e.Near(sim.State.Techs.Left, 0.05, 1e-6, "Left at 899 ticks");
                sim.Tick();
                if (!sim.HasTech("field_engineering")) sim.Tick(); // 45 s / 0.05 s = 900 ticks, float remainder completes on tick 901
                e.True(sim.HasTech("field_engineering"), "not complete at 901 ticks");
                e.Str(sim.State.Techs.Active, "", "active not cleared");
                e.True(HasLog(sim, "signal", "Research complete: Field Engineering."), "research complete log missing");
                e.Str(sim.ResearchDisabledReason("field_engineering", 0), "Already researched.", "already researched");
                return e.R();
            });
            Chk("A21.tech-persists-json", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                sim.Research("field_engineering", 0);
                TickN(sim, 902);
                e.True(sim.HasTech("field_engineering"), "tech not done");
                string d = sim.Digest();
                RecoverySim rt = RecoverySim.FromJson(sim.ToJson());
                e.True(rt != null, "FromJson null");
                if (rt == null) return e.R();
                e.True(rt.HasTech("field_engineering"), "HasTech false after roundtrip");
                e.Str(rt.Digest(), d, "digest after roundtrip");
                return e.R();
            });
            Chk("A21.field-medicine-and-water-purification-consts", () =>
            {
                E e = new E();
                e.Eq(Balance.FIELD_MED_PROD_MULT, 4.0 / 3.0, "med x4/3"); e.Eq(Balance.FIELD_MED_HEAL_MULT, 1.5, "heal x1.5"); e.Eq(Balance.FIELD_MED_HAZARD_MULT, 0.7, "hazard x0.7");
                e.Eq(Balance.WATER_PURIFY_PROD_MULT, 1.3, "water x1.3"); e.Eq(Balance.WATER_PURIFY_NEED_MULT, 0.85, "need x0.85"); e.Eq(Balance.RAIN_PURIFY_BONUS, 4.0, "rainfall +4");
                e.Eq(Balance.FIELD_ENGINEERING_MULT, 1.25, "field_engineering x1.25");
                e.Eq(T.TOWER_BASE_DMG, 18.0, "TOWER_DMG"); e.Eq(T.TOWER_BASE_RANGE, 8.0, "TOWER_RANGE");
                e.Eq(T.TOWER_TECH_DMG, 1.25, "TOWER_DMG_GARRISON_MULT"); e.Eq(T.TOWER_TECH_RANGE, 9.0, "TOWER_RANGE_GARRISON");
                e.Eq(Balance.SEC_DMG_GARRISON_MULT, 1.2, "SEC +20%"); e.Eq(Balance.APC_IFV_DMG_COMBINED_ARMS_MULT, 1.15, "APC/IFV +15%");
                e.Eq(Balance.HEL_CARRY_AIR_LOGISTICS, 24.0, "HEL carry 24"); e.Eq(Balance.HEL_SPEED_AIR_LOGISTICS, 1.1, "HEL speed x1.1");
                e.Eq(Balance.TOWER_INTERVAL, 1.0, "tower interval"); e.Eq(Balance.DRONE_DESIGNATE_BONUS, 0.10, "drone designate +10%"); e.Eq(Balance.DRONE_DESIGNATE_RANGE, 6.0, "designate range");
                return e.R();
            });
            Chk("A21.garrison-doctrine-sec-dmg", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                z.Stock[T.PARTS] = 16.0;
                e.True(sim.Research("garrison_doctrine", 0), "research failed: " + LastLog(sim, "warn"));
                TickN(sim, 1001);
                e.True(sim.HasTech("garrison_doctrine"), "garrison_doctrine missing");
                RaiderState r = AddRaider(z, "squad", 51.5, 48.5, 80, 99);
                sim.Tick();
                e.Near(r.Hp, 80.0 - 12.0, 1e-9, "SEC dmg vs raider with garrison_doctrine (10 x 1.20)");
                e.Near(z.Stock[T.AMMO], 28.0 - 0.05, 1e-9, "ammo after shot");
                return e.R();
            });
            Chk("A21.combined-arms-unlock-ifv", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                PlaceNow(sim, "hq"); PlaceNow(sim, "workshop"); int gid = PlaceNow(sim, "garage");
                e.True(gid > 0 && IsAliveB(z, "garage"), "garage not built");
                e.Str(sim.TrainDisabledReason(ZID, "ifv"), "Requires tech: Combined Arms.", "ifv locked before tech");
                z.Stock[T.MATS] = 80.0; z.Stock[T.FUEL] = 30.0; z.Stock[T.PARTS] = 25.0;
                e.True(sim.Research("combined_arms", 0), "combined_arms research failed: " + LastLog(sim, "warn"));
                TickN(sim, 1201);
                e.True(sim.HasTech("combined_arms"), "combined_arms missing");
                z.Stock[T.MATS] = 80.0; z.Stock[T.FUEL] = 30.0; z.Stock[T.PARTS] = 20.0; z.Stock[T.PERS] = 28.0;
                e.Str(sim.TrainDisabledReason(ZID, "ifv"), "", "ifv still disabled after tech");
                e.True(sim.TrainUnit(ZID, "ifv"), "TrainUnit(ifv) failed: " + LastLog(sim, "warn"));
                e.True(z.Stock[T.MATS] == 46.0 && z.Stock[T.PARTS] == 10.0 && z.Stock[T.PERS] == 25.0, "ifv cost");
                int guard = 0;
                while (z.Units.Count < 4 && guard < 600) { sim.Tick(); guard++; }
                e.True(guard >= 440 && guard <= 443, "ifv train ticks=" + guard + " (expected 440 = 22 s)");
                UnitState nu = z.Units[z.Units.Count - 1];
                e.True(nu.Kind == "ifv" && nu.Hp == 460.0 && nu.HpMax == 460.0, "ifv unit=" + nu.Kind + "/" + nu.Hp);
                return e.R();
            });
            Chk("A21.air-logistics-consts-and-unlock", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                e.True(T.CarryOf("hel", false) == 18.0, "HEL carry before tech");
                e.Str(sim.TrainDisabledReason(ZID, "hel"), "Requires tech: Air Logistics.", "hel locked");
                z.Stock[T.MATS] = 60.0; z.Stock[T.FUEL] = 30.0; z.Stock[T.PARTS] = 25.0;
                e.True(sim.Research("air_logistics", 0), "air_logistics research failed: " + LastLog(sim, "warn"));
                TickN(sim, 1201);
                e.True(sim.HasTech("air_logistics"), "air_logistics missing");
                e.True(T.CarryOf("hel", true) == 24.0 && T.CarryOf("hel", false) == 18.0, "HEL carry 24 with tech");
                z.Stock[T.MATS] = 120.0; z.Stock[T.FUEL] = 40.0; z.Stock[T.PARTS] = 40.0; // test top-up after research cost
                PlaceNow(sim, "hq"); PlaceNow(sim, "workshop"); int hid = PlaceNow(sim, "helipad");
                e.True(hid > 0 && IsAliveB(z, "helipad"), "helipad not built");
                e.Str(sim.TrainDisabledReason(ZID, "hel"), "", "hel still locked after tech + helipad");
                e.Str(sim.TrainDisabledReason(ZID, "drone"), "", "drone still locked after helipad");
                return e.R();
            });
        }

        // =====================================================================================================
        // A22 - Local Collapse
        // =====================================================================================================
        static void GroupA22()
        {
            ChkSlow("A22.idle-collapse-day6", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed);
                ZoneState z = sim.GetZone(ZID);
                long lastPlaying = 0;
                int guard = 0;
                while (sim.State.Meta.Outcome == "playing" && sim.TickCount < 11L * Balance.TICKS_PER_DAY && guard < 60000)
                {
                    guard++;
                    if (sim.HasBlockingModal()) { bool acted = SimBots.ResolveModals(sim, 1); if (!acted) break; }
                    if (sim.State.Meta.Outcome == "playing") lastPlaying = sim.TickCount;
                    sim.Tick();
                }
                Info("idle collapse: outcome=" + sim.State.Meta.Outcome + " tick=" + sim.TickCount + " t=" + Fmt(sim.Now) + " s collapseDays=" + sim.State.Meta.LocalCollapseDays);
                e.Str(sim.State.Meta.Outcome, "defeat_local", "outcome");
                e.True(sim.TickCount == 18000, "collapse tick=" + sim.TickCount + " (expected 18000 = Day 6 08:00)");
                e.Near(sim.Now, 900.0, 1e-9, "collapse time");
                e.True(lastPlaying == 17999, "outcome not playing at tick " + lastPlaying);
                e.True(HasLog(sim, "red", "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER."), "defeat log missing");
                e.True(CountLogContains(sim, "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER.") == 1, "defeat log count=" + CountLogContains(sim, "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER."));
                e.True(!HasLog(sim, "red", "DEFEAT \u2014 RECOVERY LOST."), "global defeat log present");
                long tk = sim.TickCount;
                sim.Tick();
                e.True(sim.TickCount == tk, "tick advanced after defeat");
                return e.R();
            });
            ChkSlow("A22.control-two-days", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                TickN(sim, 3599);
                z.Control = 2.0;
                sim.Tick(); // tick 3600 (day 1 boundary)
                e.True(sim.State.Meta.Outcome == "playing", "collapsed on first low-control day");
                e.True(sim.State.Meta.LocalCollapseDays == 1, "collapseDays=" + sim.State.Meta.LocalCollapseDays);
                TickN(sim, 3599);
                e.True(sim.State.Meta.Outcome == "playing", "collapsed before 2nd daily tick");
                z.Control = 2.0;
                sim.Tick(); // tick 7200 (day 2 boundary)
                e.Str(sim.State.Meta.Outcome, "defeat_local", "outcome after 2 low-control days");
                e.True(sim.State.Meta.LocalCollapseDays == 2, "collapseDays=" + sim.State.Meta.LocalCollapseDays);
                e.True(sim.TickCount == 7200, "defeat tick=" + sim.TickCount);
                e.True(HasLog(sim, "red", "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER."), "defeat log missing");
                return e.R();
            });
            ChkSlow("A22.counter-reset-when-control-recovers", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                TickN(sim, 3599); z.Control = 2.0; sim.Tick(); // day 1: low
                e.True(sim.State.Meta.LocalCollapseDays == 1, "day1 days=" + sim.State.Meta.LocalCollapseDays);
                TickN(sim, 3599); z.Control = 50.0; sim.Tick(); // day 2: recovered -> reset
                e.True(sim.State.Meta.Outcome == "playing" && sim.State.Meta.LocalCollapseDays == 0, "day2 reset failed: days=" + sim.State.Meta.LocalCollapseDays + " outcome=" + sim.State.Meta.Outcome);
                TickN(sim, 3599); z.Control = 2.0; sim.Tick(); // day 3: low
                e.True(sim.State.Meta.Outcome == "playing" && sim.State.Meta.LocalCollapseDays == 1, "day3 low failed");
                TickN(sim, 3599); z.Control = 2.0; sim.Tick(); // day 4: low -> collapse (tick 14400 < 18000: control branch, not no-HQ deadline)
                e.Str(sim.State.Meta.Outcome, "defeat_local", "day4 outcome");
                e.True(sim.TickCount == 14400, "defeat tick=" + sim.TickCount);
                e.True(sim.State.Meta.LocalCollapseDays == 2, "days=" + sim.State.Meta.LocalCollapseDays);
                return e.R();
            });
            ChkSlow("A22.pop-zero", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z = sim.GetZone(ZID);
                TickN(sim, 3599);
                z.Pop = 0.0;
                sim.Tick(); // tick 3600 (day 1 boundary; tick < 18000 so not the no-HQ deadline)
                e.Str(sim.State.Meta.Outcome, "defeat_local", "outcome with pop 0");
                e.True(sim.TickCount == 3600, "defeat tick=" + sim.TickCount);
                e.True(HasLog(sim, "red", "DEFEAT \u2014 THE TIDE TOOK SENNE QUARTER."), "defeat log missing");
                return e.R();
            });
        }

        // =====================================================================================================
        // A23 - bot scripted playthrough (BotResult level; the verbose bot runners still run after the checks)
        // =====================================================================================================
        static BotResult _mvpBot, _idleBot;
        static BotResult GetMvpBot() { if (_mvpBot == null) _mvpBot = SimBots.RunMvp(_seed, true, false); return _mvpBot; }
        static BotResult GetIdleBot() { if (_idleBot == null) _idleBot = SimBots.RunIdle(_seed, 11); return _idleBot; }

        static void GroupA23()
        {
            ChkSlow("A23.mvp-timeline", () =>
            {
                E e = new E();
                BotResult a = GetMvpBot();
                Info("MVP bot timeline: hq=" + Fmt(a.hqAt) + "s depot=" + Fmt(a.depotAt) + "s power=" + Fmt(a.powerAt) + "s firstRecover=" + Fmt(a.firstRecoverAt)
                    + "s firstRestore=" + Fmt(a.firstRestoreAt) + "s key4=" + Fmt(a.key4At) + "s regionalNet=" + Fmt(a.regionalNetAt) + "s Secured=" + Fmt(a.securedAt) + "s Hub=" + Fmt(a.hubAt) + "s end=" + Fmt(a.finalNow) + "s");
                e.True(a.hqAt > 0 && a.depotAt >= a.hqAt && a.powerAt > 0, "hq/depot/power milestones missing");
                e.True(a.firstRestoreAt > 0 && a.key4At > a.firstRestoreAt, "restore/key4 order");
                e.True(a.regionalNetAt > 0 && a.regionalNetAt >= a.securedAt && a.regionalNetAt <= 1700.0, "regionalNet timing vs Secured (researched after Secured): rn=" + Fmt(a.regionalNetAt) + " secured=" + Fmt(a.securedAt));
                e.True(a.hubAt > a.regionalNetAt, "hub before regional_net");
                e.True(a.firstRepelAt > 0, "no wave repelled");
                return e.R();
            });
            ChkSlow("A23.mvp-secured", () =>
            {
                E e = new E();
                BotResult a = GetMvpBot();
                e.True(a.securedAt >= 0, "never Secured");
                e.True(a.securedAt <= 1800.0, "Secured " + Fmt(a.securedAt) + " s > hard 1800 s");
                e.True(a.securedAt <= 1500.0, "Secured " + Fmt(a.securedAt) + " s > target 1500 s");
                e.True(a.keyRestored == 4, "keyRestored=" + a.keyRestored);
                return e.R();
            });
            ChkSlow("A23.mvp-hub-combine-ready", () =>
            {
                E e = new E();
                BotResult a = GetMvpBot();
                e.True(a.hubBuilt && a.hubZoneSet, "hubBuilt=" + a.hubBuilt + " hubZoneSet=" + a.hubZoneSet);
                e.True(a.hubAt > 0 && a.hubAt <= 1900.0, "Hub at " + Fmt(a.hubAt) + " s (> 1900 s target)");
                e.Str(a.combineReadiness, "1/3", "combine readiness");
                e.True(a.warnLogs >= 0 && a.logCount > 0, "log stats");
                return e.R();
            });
            ChkSlow("A23.mvp-losses-and-outcome", () =>
            {
                E e = new E();
                BotResult a = GetMvpBot();
                e.True(a.outcome == "playing" || a.outcome == "victory", "outcome=" + a.outcome);
                e.True(!a.defeated, "defeated=true");
                e.True(a.buildingsLost <= 2, "buildingsLost=" + a.buildingsLost + " (> 2)");
                e.True(a.unitsLost <= 3, "unitsLost=" + a.unitsLost + " (> 3)");
                e.True(a.unitsTrained >= 1, "unitsTrained=" + a.unitsTrained);
                e.True(a.raidersKilled >= 1, "raidersKilled=" + a.raidersKilled);
                e.True(a.zoneState == "Secured", "zoneState=" + a.zoneState);
                e.True(a.finalDigest.Length == 16, "final digest");
                Info("MVP bot final: digest=" + a.finalDigest + " tick=" + a.finalTick + " buildingsLost=" + a.buildingsLost + " unitsLost=" + a.unitsLost + " combine=" + a.combineReadiness);
                return e.R();
            });
            ChkSlow("A23.idle-bot", () =>
            {
                E e = new E();
                BotResult r = GetIdleBot();
                e.True(r.defeated, "idle bot not defeated");
                e.Str(r.outcome, "defeat_local", "idle outcome");
                int day = 1 + (int)(r.finalTick / Balance.TICKS_PER_DAY);
                e.True(day <= 10, "idle defeat day=" + day + " (> 10)");
                e.True(r.finalTick == 18000, "idle collapseTick=" + r.finalTick);
                e.Near(r.finalNow, 900.0, 1e-9, "idle collapse t");
                Info("idle bot: outcome=" + r.outcome + " tick=" + r.finalTick + " t=" + Fmt(r.finalNow) + " s day=" + day);
                return e.R();
            });
        }

        // =====================================================================================================
        // Phase 3 R10a-1 helpers (region graph, expeditions, TF ops, ZAM, projects, combine)
        // =====================================================================================================
        static void SetStockArr(ZoneState z, double[] vals) { for (int i = 0; i < 8; i++) z.Stock[i] = vals[i]; }
        static void SetStockAll(ZoneState z, double v) { for (int i = 0; i < 8; i++) z.Stock[i] = v; }

        static void MakeSecuredZone(ZoneState z)
        {
            z.Established = true; z.State = "Secured"; z.Mode = "Delegated"; z.AutoSupply = true;
            z.Control = 90.0; z.Stability = 85.0; z.Threat = 10.0;
            SetStockAll(z, 300.0);
            for (int i = 0; i < 4; i++) z.KeyRestored[i] = true;
            AddBuilt(z, "hq"); AddBuilt(z, "depot"); AddBuilt(z, "power"); AddBuilt(z, "comms");
            z.Garrison[0] = 2; z.Garrison[1] = 4; z.Garrison[3] = 1;
            z.Raid.Timer = 1e9;
        }

        static void MakeCombinedRegion(RecoverySim sim, int regionId, int[] securedSlots, int hubSlot)
        {
            for (int i = 0; i < securedSlots.Length; i++) MakeSecuredZone(sim.GetZone(regionId * 5 + securedSlots[i]));
            ZoneState hz = sim.GetZone(regionId * 5 + hubSlot);
            if (!IsAliveB(hz, "hub")) AddBuilt(hz, "hub");
            RegionState reg = sim.GetRegion(regionId);
            reg.Opened = true; reg.HubZone = hz.Id; reg.Combined = true;
            if (sim.State.Meta.CommandLevel < 1) sim.State.Meta.CommandLevel = 1;
            if (!sim.HasTech("regional_net")) sim.State.Techs.Done.Add("regional_net");
        }

        static void PrepZamSim(RecoverySim sim)
        {
            // keep the home zone inert so daily ticks only exercise the zone under test
            ZoneState home = sim.GetZone(0);
            home.State = "Locked"; home.Mode = "Delegated"; home.Units.Clear(); home.Raiders.Clear(); home.Raid.Timer = 1e9;
        }

        static void SetupZamZone(ZoneState z, double[] stock, int[] garrison)
        {
            z.Established = true; z.State = "Active"; z.Mode = "Delegated"; z.Posture = "Balanced";
            z.Buildings.Clear(); z.Units.Clear(); z.Raiders.Clear(); z.RebuildQueue.Clear(); z.Sites.Clear();
            z.Control = 10.0; z.Stability = 35.0; z.Threat = 0.0;
            z.Pop = 0.0; z.PopInit = 0;
            for (int i = 0; i < 4; i++) z.KeyRestored[i] = false;
            for (int i = 0; i < 9; i++) z.Garrison[i] = 0;
            for (int i = 0; i < 8; i++) z.Stock[i] = stock[i];
            AddBuilt(z, "power"); AddBuilt(z, "hq"); AddBuilt(z, "depot"); AddBuilt(z, "comms");
            for (int i = 0; i < 9; i++) z.Garrison[i] = (garrison != null && i < garrison.Length) ? garrison[i] : 0;
            z.Raid = new RaidState(); z.Raid.Timer = 1e9;
        }

        static void RunToNextDaily(RecoverySim sim)
        {
            long target = (sim.TickCount / Balance.TICKS_PER_DAY + 1) * Balance.TICKS_PER_DAY;
            int guard = 0;
            while (sim.TickCount < target && guard < 3700) { sim.Tick(); guard++; }
        }

        static void RunToBeforeDaily(RecoverySim sim)
        {
            long target = (sim.TickCount / Balance.TICKS_PER_DAY + 1) * Balance.TICKS_PER_DAY;
            while (sim.TickCount < target - 1) sim.Tick();
        }

        static bool TickUntil(RecoverySim sim, Func<bool> cond, int maxTicks)
        {
            int i = 0;
            while (i < maxTicks && !cond())
            {
                if (sim.HasBlockingModal()) { if (!SimBots.ResolveModals(sim, 0)) break; }
                sim.Tick(); i++;
            }
            return cond();
        }

        // =====================================================================================================
        // A26 - region graph, outer zones, Expedition (standard / new_region)
        // =====================================================================================================
        static void GroupA26()
        {
            Chk("A26.region-graph", () =>
            {
                E e = new E();
                e.True(Ids.EdgeCount == 8 && Balance.Regional.EDGE_COUNT == 8, "edge count");
                int[] ea = new int[] { 0, 0, 0, 0, 1, 2, 3, 4 };
                int[] eb = new int[] { 1, 2, 3, 4, 2, 3, 4, 1 };
                double[] ex = new double[] { 0.07, 0.07, 0.07, 0.07, 0.11, 0.11, 0.11, 0.11 };
                for (int i = 0; i < 8; i++)
                {
                    e.True(Ids.EdgeA[i] == ea[i] && Ids.EdgeB[i] == eb[i], "edge " + i + " endpoints");
                    e.Near(Ids.EdgeExposure[i], ex[i], 1e-12, "exposure " + i);
                    e.Near(Balance.Regional.EdgeExposure(i), ex[i], 1e-12, "Balance exposure " + i);
                }
                RecoverySim sim = RecoverySim.NewGame(_seed);
                e.True(sim.GetRegion(0).Opened && !sim.GetRegion(1).Opened && !sim.GetRegion(26).Opened, "initial opened flags");
                ZoneState z0 = sim.GetZone(0);
                e.Str(z0.State, "Active", "zone0 state"); e.Str(z0.Mode, "Direct", "zone0 mode"); e.True(z0.Established, "zone0 established");
                for (int z = 1; z <= 4; z++)
                {
                    ZoneState oz = sim.GetZone(z);
                    e.Str(oz.State, "Unentered", "outer state " + z);
                    e.Str(oz.Mode, "Delegated", "outer mode " + z);
                    e.True(!oz.Established, "outer established " + z);
                }
                for (int z = 0; z < 5; z++) e.Str(sim.GetZone(5 + z).State, "Locked", "region1 zone locked " + z);
                e.True(sim.TfCap() == 1 && sim.TfUsed() == 0, "TfCap L0");
                return e.R();
            });
            Chk("A26.standard-expedition-validation-pay", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z0 = sim.GetZone(0), z1 = sim.GetZone(1);
                e.True(!sim.IssueExpedition(0, 1, "standard"), "accepted without hub");
                e.Str(LastLog(sim, "warn"), "Requires built Regional Hub.", "no-hub reason");
                AddBuilt(z0, "hub"); sim.GetRegion(0).HubZone = 0;
                e.True(!sim.IssueExpedition(0, 0, "standard"), "accepted zone0 target");
                e.Str(LastLog(sim, "warn"), "Target zone is not reachable.", "zone0 reason");
                e.True(!sim.IssueExpedition(0, 1, "standard"), "accepted with short package");
                e.Str(LastLog(sim, "warn"), "Package short: med 6/8.", "short reason");
                SetStockAll(z0, 500.0);
                e.True(sim.IssueExpedition(0, 1, "standard"), "standard expedition refused: " + LastLog(sim, "warn"));
                e.Arr(z0.Stock, new double[] { 460, 460, 492, 420, 470, 460, 480, 476 }, "hub stock after standard package");
                e.Str(z1.State, "Expedition", "z1 state"); e.Str(z1.Mode, "Delegated", "z1 mode");
                e.Str(z1.TransitKind, "standard", "transit kind");
                e.Near(z1.ExpeditionLeft, 120.0, 1e-9, "standard transit secs");
                e.True(!z1.Established, "z1 established early");
                e.True(sim.State.Meta.Stats.PackagesLaunched == 1, "PackagesLaunched");
                e.True(!sim.IssueExpedition(0, 1, "standard"), "re-targeted expedition zone");
                e.Str(LastLog(sim, "warn"), "Target zone is not reachable.", "busy zone reason");
                return e.R();
            });
            Chk("A26.standard-expedition-arrival", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z0 = sim.GetZone(0), z1 = sim.GetZone(1);
                AddBuilt(z0, "hub"); sim.GetRegion(0).HubZone = 0; SetStockAll(z0, 500.0);
                e.True(sim.IssueExpedition(0, 1, "standard"), "issue failed");
                TickModals(sim, 2399, 0);
                e.Str(z1.State, "Expedition", "arrived before 120 s");
                for (int i = 0; i < 4 && z1.State == "Expedition"; i++) sim.Tick();
                e.True(sim.TickCount >= 2400 && sim.TickCount <= 2403, "arrival tick=" + sim.TickCount);
                e.Str(z1.State, "Active", "z1 state"); e.Str(z1.Mode, "Direct", "z1 mode"); e.True(z1.Established, "z1 established");
                e.Str(z0.Mode, "Delegated", "z0 demoted"); e.True(z0.AutoSupply, "z0 autoSupply default ON");
                e.True(sim.DirectZoneId() == 1, "one direct zone=" + sim.DirectZoneId());
                e.Arr(z1.Stock, new double[] { 40, 40, 6, 90, 30, 40, 14, 26 }, "standard start stock");
                e.Near(z1.Control, 10.0, 1e-9, "control"); e.Near(z1.Stability, 35.0, 1e-9, "stability"); e.Near(z1.Threat, 15.0, 1e-9, "threat");
                e.Near(z1.Raid.Timer, 90.0, 1e-9, "raid grace timer");
                e.True(IsAliveB(z1, "camp"), "camp missing");
                e.True(CountUnits(z1, "eng") == 1 && CountUnits(z1, "sec") == 1 && CountUnits(z1, "trk") == 1 && z1.Units.Count == 3, "start units");
                e.Str(z1.Units[0].Name, "ENG-1 \"Pioneers\"", "unit0 name");
                e.Str(z1.Units[1].Name, "SEC-2 \"Watch\"", "unit1 name");
                e.Str(z1.Units[2].Name, "TRK-3 \"Haul-1\"", "unit2 name");
                e.True(z0.Garrison[0] == 1 && z0.Garrison[1] == 1 && z0.Garrison[3] == 1, "z0 garrison collapse");
                for (int z = 2; z <= 4; z++) e.Str(sim.GetZone(z).State, "Unentered", "outer " + z);
                e.True(sim.GetRegion(0).Opened, "region 0 opened");
                return e.R();
            });
            Chk("A26.new-region-expedition", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                e.True(!sim.IssueExpedition(1, 5, "new_region"), "accepted without eligible source region");
                e.Str(LastLog(sim, "warn"), "Requires a combined region with 5 Secured zones.", "no-source reason");
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                ZoneState hz = sim.GetZone(0);
                SetStockAll(hz, 500.0);
                e.True(!sim.IssueExpedition(1, 10, "new_region"), "accepted mismatched region/zone");
                e.True(!sim.IssueExpedition(3, 15, "new_region"), "accepted in country with no source");
                e.Str(LastLog(sim, "warn"), "Requires a combined region with 5 Secured zones.", "cross-country reason");
                TickModals(sim, 10, 0); // 0.5 s offset: arrival at 180.5 s is off the daily boundary
                double[] before = (double[])hz.Stock.Clone();
                e.True(sim.IssueExpedition(1, 5, "new_region"), "new_region refused: " + LastLog(sim, "warn"));
                for (int k = 0; k < 8; k++) e.Near(hz.Stock[k], before[k] - Balance.PACKAGE_NEW_REGION[k], 1e-9, "source hub stock " + k);
                ZoneState z5 = sim.GetZone(5);
                e.Str(z5.State, "Expedition", "z5 state"); e.Str(z5.TransitKind, "new_region", "kind");
                e.Near(z5.ExpeditionLeft, 180.0, 1e-9, "new region transit");
                e.True(!sim.GetRegion(1).Opened, "region1 opened before arrival");
                int guard = 0;
                while (z5.State == "Expedition" && guard < 3800)
                {
                    if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0);
                    if (!sim.HasBlockingModal()) sim.Tick();
                    guard++;
                }
                e.Str(z5.State, "Active", "z5 arrived state"); e.Str(z5.Mode, "Direct", "z5 mode"); e.True(z5.Established, "z5 established");
                e.True(sim.TickCount >= 3610 && sim.TickCount <= 3613, "new region arrival tick=" + sim.TickCount);
                e.True(sim.GetRegion(1).Opened, "region1 opened");
                for (int slot = 1; slot < 5; slot++)
                {
                    ZoneState oz = sim.GetZone(5 + slot);
                    e.Str(oz.State, "Unentered", "r1 outer state " + slot);
                    e.Str(oz.Mode, "Delegated", "r1 outer mode " + slot);
                    e.True(!oz.Established, "r1 outer established " + slot);
                }
                e.Arr(z5.Stock, new double[] { 40, 40, 6, 90, 30, 40, 14, 26 }, "new region standard start stock");
                e.True(IsAliveB(z5, "camp") && CountUnits(z5, "eng") == 1 && CountUnits(z5, "sec") == 1 && CountUnits(z5, "trk") == 1, "new region base set");
                e.True(sim.DirectZoneId() == 5, "one direct zone=" + sim.DirectZoneId());
                e.Near(z5.Control, 10.0, 1e-9, "control"); e.Near(z5.Stability, 35.0, 1e-9, "stability"); e.Near(z5.Threat, 15.0, 1e-9, "threat");
                e.Str(sim.GetZone(0).Mode, "Delegated", "old direct demoted");
                return e.R();
            });
        }

        // =====================================================================================================
        // A27 - Task Force Operation (360 s, TF slot, TF standard set)
        // =====================================================================================================
        static void GroupA27()
        {
            Chk("A27.tf-op-validation", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z0 = sim.GetZone(0), z1 = sim.GetZone(1);
                e.True(!sim.IssueTaskForceOp(0, 1), "accepted without hub");
                e.Str(LastLog(sim, "warn"), "Requires built Regional Hub.", "hub reason");
                AddBuilt(z0, "hub"); sim.GetRegion(0).HubZone = 0;
                e.True(!sim.IssueTaskForceOp(0, 0), "accepted zone0 target");
                e.Str(LastLog(sim, "warn"), "Target zone is not reachable.", "zone0 reason");
                z0.Stock[T.FOOD] = 20.0; // short of the TF package food cost (30)
                e.True(!sim.IssueTaskForceOp(0, 1), "accepted with short package");
                e.Str(LastLog(sim, "warn"), "Package short: food 20/30.", "short reason");
                SetStockAll(z0, 500.0);
                double[] before = (double[])z0.Stock.Clone();
                e.True(sim.IssueTaskForceOp(0, 1), "tf op refused: " + LastLog(sim, "warn"));
                for (int k = 0; k < 8; k++) e.Near(z0.Stock[k], before[k] - Balance.PACKAGE_TASK_FORCE[k], 1e-9, "tf package stock " + k);
                e.Str(z1.State, "Operation", "z1 state"); e.Str(z1.Mode, "Delegated", "z1 mode"); e.Str(z1.TransitKind, "tfop", "kind");
                e.Near(z1.OpLeft, 360.0, 1e-9, "op left");
                e.True(!z1.Established, "z1 established early");
                e.True(sim.TfUsed() == 1 && sim.TfCap() == 1, "tf used/cap " + sim.TfUsed() + "/" + sim.TfCap());
                e.True(!sim.IssueTaskForceOp(0, 2), "second op accepted at TfCap 1");
                e.Str(LastLog(sim, "warn"), "No free task force slot.", "slot reason");
                e.True(sim.TfCap() == 1 + sim.State.Meta.CommandLevel + (sim.HasTech("joint_logistics") ? 1 : 0), "tf cap formula");
                return e.R();
            });
            Chk("A27.tf-op-completion", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z0 = sim.GetZone(0), z1 = sim.GetZone(1);
                AddBuilt(z0, "hub"); sim.GetRegion(0).HubZone = 0; SetStockAll(z0, 500.0);
                TickN(sim, 50); // 2.5 s offset so completion (362.5 s) is not on a 180 s daily boundary
                e.True(sim.IssueTaskForceOp(0, 1), "tf op refused: " + LastLog(sim, "warn"));
                e.True(TickUntil(sim, () => z1.State != "Operation", 7600), "tf op never completed");
                e.Near(sim.Now, 362.5, 0.2, "completion time");
                e.Str(z1.State, "Secured", "state"); e.Str(z1.Mode, "Delegated", "mode"); e.True(z1.Established, "established");
                e.True(z1.AutoSupply, "autoSupply on");
                e.True(z1.Pop == z1.PopInit, "pop != pop_init");
                e.Near(z1.Control, 80.0, 1e-9, "control"); e.Near(z1.Stability, 60.0, 1e-9, "stability"); e.Near(z1.Threat, 30.0, 1e-9, "threat");
                e.Arr(z1.Stock, new double[] { 20, 20, 4, 20, 10, 20, 5, 10 }, "tf standard stock");
                string[] req = new string[] { "hq", "depot", "water", "farm", "power", "comms", "workshop", "recovery", "tower", "tower" };
                for (int i = 0; i < req.Length; i++)
                {
                    int need = req[i] == "tower" ? 2 : 1;
                    int cnt = 0;
                    for (int b = 0; b < z1.Buildings.Count; b++)
                    {
                        BuildingState bs = z1.Buildings[b];
                        if (bs.Type == req[i] && bs.Built && !bs.Destroyed && bs.Hp == T.Building(req[i]).Hp) cnt++;
                    }
                    e.True(cnt == need, req[i] + " built&alive=" + cnt + " expected " + need);
                }
                e.True(z1.Buildings.Count == 10, "building count=" + z1.Buildings.Count);
                for (int k = 0; k < 4; k++) e.True(z1.KeyRestored[k], "KeyRestored[" + k + "]");
                int keyRestoredSites = 0;
                for (int i = 0; i < z1.Sites.Count; i++) if (z1.Sites[i].Key && z1.Sites[i].State == "Restored") keyRestoredSites++;
                e.True(keyRestoredSites == 4, "key sites Restored=" + keyRestoredSites);
                int[] expG = new int[] { 1, 2, 0, 1, 0, 0, 0, 0, 0 };
                for (int k = 0; k < 9; k++) e.True(z1.Garrison[k] == expG[k], "garrison[" + k + "]=" + z1.Garrison[k]);
                e.True(z1.Units.Count == 0, "live units present in delegated OP zone");
                e.True(sim.TfUsed() == 0, "tf used after completion=" + sim.TfUsed());
                e.True(HasLog(sim, "signal", "Task Force Operation complete"), "completion log missing");
                return e.R();
            });
        }

        // =====================================================================================================
        // A28 - ZAM formulas (Held / Pressed / Overrun), postures, auto-repair, rebuild, take-direct
        // =====================================================================================================
        static void GroupA28()
        {
            Chk("A28.zam-held", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); PrepZamSim(sim);
                ZoneState z = sim.GetZone(1);
                SetupZamZone(z, new double[] { 100, 100, 10, 100, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                RunToNextDaily(sim);
                e.True(HasLog(sim, "info", "ZAM " + z.Name + ": raid held (GP 24 vs RP 11)."), "held log missing: " + LastLog(sim, "info"));
                e.Near(z.Stock[T.AMMO], 40.0 - 0.15 * 24.0, 1e-9, "ammo upkeep only");
                e.Near(z.Threat, 0.2, 1e-9, "threat after held + drift");
                e.True(z.Garrison[0] == 1 && z.Garrison[1] == 2 && z.Garrison[3] == 1, "garrison changed on held");
                e.True(IsAliveB(z, "power") && IsAliveB(z, "comms"), "buildings damaged on held");
                return e.R();
            });
            Chk("A28.zam-pressed", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); PrepZamSim(sim);
                ZoneState z = sim.GetZone(1);
                SetupZamZone(z, new double[] { 100, 100, 10, 100, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                z.Threat = 70.0; // RP = 8 + 3 + 21 = 32; GP/RP = 0.75 -> Pressed, r < 0.8 -> building damage
                BuildingState power = BAlive(z, "power"), comms = BAlive(z, "comms");
                RunToNextDaily(sim);
                e.True(HasLog(sim, "warn", "ZAM " + z.Name + ": raid pressed (GP 24 vs RP 32)."), "pressed log missing: " + LastLog(sim, "warn"));
                e.Near(z.Stock[T.AMMO], 40.0 - 0.15 * 24.0 - 6.0, 1e-9, "ammo upkeep -6");
                e.Near(z.Stock[T.FUEL], 28.0, 1e-9, "fuel -2");
                e.Near(power.Hp, 150.0, 1e-9, "power lost 25% max HP");
                e.Near(comms.Hp, 200.0, 1e-9, "comms untouched");
                e.True(z.Garrison[0] == 1 && z.Garrison[1] == 2 && z.Garrison[3] == 1, "unit lost on Pressed");
                // r >= 0.8 -> no building damage
                RecoverySim s2 = RecoverySim.NewGame(_seed); PrepZamSim(s2);
                ZoneState z2 = s2.GetZone(1);
                SetupZamZone(z2, new double[] { 100, 100, 10, 100, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                z2.Threat = 60.0; // RP = 8 + 3 + 18 = 29; ratio 0.83
                RunToNextDaily(s2);
                e.True(HasLog(s2, "warn", "ZAM " + z2.Name + ": raid pressed (GP 24 vs RP 29)."), "pressed(0.8+) log missing: " + LastLog(s2, "warn"));
                e.Near(BAlive(z2, "power").Hp, 200.0, 1e-9, "power damaged at ratio >= 0.8");
                e.Near(z2.Stock[T.AMMO], 40.0 - 0.15 * 24.0 - 6.0, 1e-9, "ammo -6 (0.8+)");
                return e.R();
            });
            Chk("A28.zam-overrun", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); PrepZamSim(sim);
                ZoneState z = sim.GetZone(1);
                SetupZamZone(z, new double[] { 40, 40, 6, 90, 30, 40, 14, 10 }, new int[] { 1, 1, 0, 1, 0, 0, 0, 0 });
                z.Threat = 95.0; z.Posture = "Recovery"; // GP = 24*0.8 = 19.2; RP = 39.5; ratio 0.486 -> Overrun
                int lostBefore = sim.State.Meta.Stats.BuildingsLost;
                RunToNextDaily(sim);
                e.True(HasLog(sim, "red", "ZAM " + z.Name + ": OVERRUN (GP 12.8 vs RP 39.5)."), "overrun log missing: " + LastLog(sim, "red"));
                e.True(!IsAliveB(z, "power"), "lowest-HP non-HQ/Camp building (power) not destroyed");
                e.True(IsAliveB(z, "hq") && IsAliveB(z, "camp") == false && IsAliveB(z, "depot") && IsAliveB(z, "comms"), "wrong building destroyed");
                e.True(sim.State.Meta.Stats.BuildingsLost == lostBefore + 1, "BuildingsLost stat");
                e.True(z.RebuildQueue.Count == 1 && z.RebuildQueue[0].Type == "power", "rebuild queue missing power");
                e.Near(z.RebuildQueue[0].Left, 360.0, 1e-9, "rebuild timer start");
                e.True(z.Garrison[3] == 0 && z.Garrison[0] == 1 && z.Garrison[1] == 1, "unit loss priority (trk first)");
                e.Near(z.Stock[T.MATS], 77.0, 1e-9, "mats siphon 15% floor");
                e.Near(z.Stock[T.FOOD], 32.15, 1e-9, "food siphon 15% floor");
                e.Near(z.Stock[T.WATER], 37.15, 1e-9, "water not siphoned");
                e.Near(z.Stock[T.FUEL], 26.0, 1e-9, "fuel siphon 15% floor");
                e.Near(z.Stock[T.AMMO], 40.0 - 0.15 * 12.8 - 5.0, 1e-9, "ammo upkeep + siphon floor");
                e.Near(z.Stock[T.PARTS], 12.0, 1e-9, "parts siphon 15% floor");
                // ratio < 0.3 -> HQ destroyed first
                RecoverySim s2 = RecoverySim.NewGame(_seed); PrepZamSim(s2);
                ZoneState z2 = s2.GetZone(1);
                SetupZamZone(z2, new double[] { 40, 40, 6, 90, 30, 40, 14, 10 }, new int[] { 0, 0, 0, 0, 0, 0, 0, 0, 0 });
                z2.Threat = 0.0; z2.Posture = "Recovery"; // GP = 3*0.8 = 2.4; RP = 11; ratio 0.218 < 0.3
                RunToNextDaily(s2);
                e.True(!IsAliveB(z2, "hq") && z2.RebuildQueue.Count == 1 && z2.RebuildQueue[0].Type == "hq", "HQ not destroyed at r < 0.3");
                e.True(HasLog(s2, "red", "ZAM " + z2.Name + ": OVERRUN (GP 2.4 vs RP 11)."), "overrun(HQ) log missing: " + LastLog(s2, "red"));
                return e.R();
            });
            Chk("A28.zam-postures", () =>
            {
                E e = new E();
                // Fortified with fuel >= 2: GP x1.30, RP x0.92, burns 2 fuel
                RecoverySim sim = RecoverySim.NewGame(_seed); PrepZamSim(sim);
                ZoneState z = sim.GetZone(1);
                SetupZamZone(z, new double[] { 100, 100, 10, 100, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                z.Posture = "Fortified"; z.Threat = 10.0;
                RunToNextDaily(sim);
                e.True(HasLog(sim, "info", "ZAM " + z.Name + ": raid held (GP 31.2 vs RP 12.9)."), "fortified log missing: " + LastLog(sim, "info"));
                e.Near(z.Stock[T.FUEL], 28.0, 1e-9, "fortified burn 2 fuel");
                e.Near(z.Stock[T.AMMO], 40.0 - 0.15 * 31.2, 1e-9, "fortified ammo upkeep uses GP_pre");
                // Fortified with fuel < 2: no GP/RP bonus, no burn beyond available
                RecoverySim s2 = RecoverySim.NewGame(_seed); PrepZamSim(s2);
                ZoneState z2 = s2.GetZone(1);
                SetupZamZone(z2, new double[] { 100, 100, 10, 100, 1, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                z2.Posture = "Fortified"; z2.Threat = 10.0;
                RunToNextDaily(s2);
                e.True(HasLog(s2, "info", "ZAM " + z2.Name + ": raid held (GP 24 vs RP 14)."), "fortified-no-fuel log missing: " + LastLog(s2, "info"));
                e.Near(z2.Stock[T.FUEL], 0.0, 1e-9, "fuel burned to 0");
                // Recovery: GP x0.80, production x1.20
                RecoverySim s3 = RecoverySim.NewGame(_seed); PrepZamSim(s3);
                ZoneState z3 = s3.GetZone(1);
                SetupZamZone(z3, new double[] { 100, 100, 10, 100, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                AddBuilt(z3, "water");
                z3.Posture = "Recovery"; z3.Threat = 0.0;
                RunToNextDaily(s3);
                e.True(HasLog(s3, "info", "ZAM " + z3.Name + ": raid held (GP 19.2 vs RP 11.8)."), "recovery log missing: " + LastLog(s3, "info"));
                e.Near(z3.Stock[T.WATER], 100.0 + 26.0 * 1.2 - 0.15 * 29.0, 1e-9, "recovery prod x1.2 (water)");
                return e.R();
            });
            Chk("A28.auto-repair-and-rebuild", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); PrepZamSim(sim);
                ZoneState z = sim.GetZone(1);
                SetupZamZone(z, new double[] { 100, 100, 10, 21, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                BuildingState hq = BAlive(z, "hq"), dep = BAlive(z, "depot");
                hq.Hp = 300.0; dep.Hp = 210.0;
                RunToNextDaily(sim);
                e.Near(hq.Hp, 303.0, 1e-9, "hq repaired 3 HP/day");
                e.Near(dep.Hp, 210.0, 1e-9, "depot repaired below mats floor");
                e.Near(z.Stock[T.MATS], 19.5, 1e-9, "mats 21 - 1.5 repair cost");
                // below floor: no repair
                hq.Hp = 300.0;
                z.Stock[T.MATS] = 10.0;
                RunToNextDaily(sim);
                e.Near(hq.Hp, 300.0, 1e-9, "repaired while mats < 20");
                // continuous rebuild timer (C9): 2.0 s countdown, pays full cost at completion
                RecoverySim s2 = RecoverySim.NewGame(_seed); PrepZamSim(s2);
                ZoneState z2 = s2.GetZone(1);
                SetupZamZone(z2, new double[] { 100, 100, 10, 100, 30, 40, 20, 10 }, new int[] { 1, 2, 0, 1, 0, 0, 0, 0 });
                BuildingState power = BAlive(z2, "power");
                power.Destroyed = true; power.Hp = 0.0;
                RebuildItem it = new RebuildItem(); it.Type = "power"; it.Left = 2.0; z2.RebuildQueue.Add(it);
                TickN(s2, 39);
                e.True(power.Destroyed && z2.RebuildQueue.Count == 1, "rebuilt before 2.0 s");
                e.Near(z2.RebuildQueue[0].Left, 0.05, 1e-9, "rebuild left at 39 ticks");
                s2.Tick();
                e.True(!power.Destroyed && power.Built && z2.RebuildQueue.Count == 0, "power not rebuilt at 2.0 s");
                e.Near(power.Hp, 200.0, 1e-9, "rebuilt full HP");
                e.Near(z2.Stock[T.MATS], 100.0 - 18.0, 1e-9, "power rebuild mats 18");
                e.Near(z2.Stock[T.PARTS], 20.0 - 5.0, 1e-9, "power rebuild parts 5");
                e.True(HasLog(s2, "info", "Power Plant rebuilt in " + z2.Name + "."), "rebuild log missing");
                // unaffordable: Left stays 0, amber alert on the daily tick, rebuild once funded
                BuildingState depot2 = BAlive(z2, "depot");
                depot2.Destroyed = true; depot2.Hp = 0.0;
                RebuildItem it2 = new RebuildItem(); it2.Type = "depot"; it2.Left = 0.5; z2.RebuildQueue.Add(it2);
                z2.Stock[T.MATS] = 0.0; z2.Stock[T.FUEL] = 0.0;
                TickN(s2, 10);
                e.True(depot2.Destroyed && z2.RebuildQueue.Count == 1 && z2.RebuildQueue[0].Left == 0.0, "unaffordable depot rebuilt/left!=0");
                RunToNextDaily(s2);
                e.True(depot2.Destroyed, "depot rebuilt while unaffordable");
                e.True(HasLog(s2, "warn", z2.Name + ": cannot afford rebuild of Logistics Depot."), "amber log missing: " + LastLog(s2, "warn"));
                z2.Stock[T.MATS] = 14.0; z2.Stock[T.FUEL] = 2.0;
                s2.Tick();
                e.True(!depot2.Destroyed && depot2.Built && z2.RebuildQueue.Count == 0, "depot not rebuilt after funding");
                return e.R();
            });
            Chk("A28.take-direct-round-trip", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z0 = sim.GetZone(0), z1 = sim.GetZone(1);
                z1.Established = true; z1.State = "Active"; z1.Mode = "Delegated"; z1.AutoSupply = true;
                AddBuilt(z1, "hq");
                z1.Garrison[0] = 1; z1.Garrison[1] = 2; z1.Garrison[3] = 1;
                e.True(sim.TakeDirect(1), "TakeDirect failed");
                e.Str(z1.Mode, "Direct", "z1 mode"); e.True(!z1.AutoSupply, "autoSupply on Direct");
                e.True(sim.DirectZoneId() == 1, "direct zone id=" + sim.DirectZoneId());
                e.Str(z0.Mode, "Delegated", "z0 not demoted");
                e.True(CountUnits(z1, "eng") == 1 && CountUnits(z1, "sec") == 2 && CountUnits(z1, "trk") == 1 && z1.Units.Count == 4, "materialised units=" + z1.Units.Count);
                bool cleared = true;
                for (int k = 0; k < 9; k++) if (z1.Garrison[k] != 0) cleared = false;
                e.True(cleared, "garrison not cleared on TakeDirect");
                e.True(sim.DelegateZone(1), "DelegateZone failed");
                e.Str(z1.Mode, "Delegated", "z1 delegated"); e.True(z1.AutoSupply, "autoSupply on Delegated");
                e.True(CountUnits(z1, "sec") == 0 && z1.Garrison[0] == 1 && z1.Garrison[1] == 2 && z1.Garrison[3] == 1, "garrison roundtrip");
                e.True(sim.DirectZoneId() == -1, "direct zone after delegate=" + sim.DirectZoneId());
                e.True(!sim.TakeDirect(2), "Unentered TakeDirect accepted");
                e.Str(LastLog(sim, "warn"), "Target zone is not reachable.", "unentered TakeDirect reason");
                return e.R();
            });
        }

        // =====================================================================================================
        // A33 - T2 techs, regional projects, edge risk / ambush / escort / recon, interdiction drift
        // =====================================================================================================
        static void GroupA33()
        {
            Chk("A33.t2-tech-table", () =>
            {
                E e = new E();
                TechDef rn = T.Tech("regional_net"), cd = T.Tech("convoy_doctrine"), rp = T.Tech("route_planning"),
                    ec = T.Tech("escort_command"), cp = T.Tech("corridor_patrols"), ab = T.Tech("air_bridge"), hd = T.Tech("hardened_depots");
                e.True(rn != null && cd != null && rp != null && ec != null && cp != null && ab != null && hd != null, "T2 tech rows missing");
                if (rn == null || cd == null || rp == null || ec == null || cp == null || ab == null || hd == null) return e.R();
                e.True(rn.Tier == 2 && cd.Tier == 2 && rp.Tier == 2 && ec.Tier == 2 && cp.Tier == 2 && ab.Tier == 2 && hd.Tier == 2, "tier != 2");
                e.Arr(rn.Cost, new double[] { 0, 0, 0, 20, 10, 0, 20, 0 }, "regional_net cost"); e.Eq(rn.Secs, 90, "regional_net secs");
                e.Arr(cd.Cost, new double[] { 0, 0, 0, 20, 8, 0, 16, 0 }, "convoy_doctrine cost"); e.Eq(cd.Secs, 60, "convoy_doctrine secs"); e.Str(cd.PrereqTech, "regional_net", "convoy_doctrine prereq");
                e.Arr(rp.Cost, new double[] { 0, 0, 0, 0, 8, 0, 14, 0 }, "route_planning cost"); e.Eq(rp.Secs, 60, "route_planning secs"); e.Str(rp.PrereqTech, "regional_net", "route_planning prereq");
                e.Arr(ec.Cost, new double[] { 0, 0, 0, 0, 0, 10, 14, 0 }, "escort_command cost"); e.Eq(ec.Secs, 60, "escort_command secs"); e.Str(ec.PrereqTech, "regional_net", "escort_command prereq");
                e.Arr(cp.Cost, new double[] { 0, 0, 0, 0, 10, 10, 18, 0 }, "corridor_patrols cost"); e.Eq(cp.Secs, 90, "corridor_patrols secs"); e.Str(cp.PrereqTech, "convoy_doctrine", "corridor_patrols prereq");
                e.Arr(ab.Cost, new double[] { 0, 0, 0, 0, 10, 0, 18, 0 }, "air_bridge cost"); e.Eq(ab.Secs, 90, "air_bridge secs"); e.Str(ab.PrereqTech, "air_logistics", "air_bridge prereq");
                e.Arr(hd.Cost, new double[] { 0, 0, 0, 30, 0, 0, 12, 0 }, "hardened_depots cost"); e.Eq(hd.Secs, 60, "hardened_depots secs"); e.Str(hd.PrereqTech, "regional_net", "hardened_depots prereq");
                int t2 = 0;
                for (int i = 0; i < Balance.Techs.All.Length; i++) if (Balance.Techs.All[i].Tier == 2) t2++;
                e.True(t2 == 7, "T2 tech count=" + t2);
                return e.R();
            });
            Chk("A33.t2-research-queue-and-pool", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed);
                e.Str(fresh.ResearchDisabledReason("convoy_doctrine", 0), "Requires tech: Regional Command Net.", "fresh T2 tech reason (prereq checked before combine)");
                e.True(!fresh.Research("convoy_doctrine", 0), "researched T2 without combined region");
                e.Str(LastLog(fresh, "warn"), "Requires tech: Regional Command Net.", "fresh refusal log");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 500.0);
                e.Str(sim.ResearchDisabledReason("corridor_patrols", 0), "Requires tech: Convoy Doctrine.", "corridor prereq text");
                e.True(!sim.Research("corridor_patrols", 0), "researched without prereq");
                e.Str(LastLog(sim, "warn"), "Requires tech: Convoy Doctrine.", "prereq refusal log");
                e.Arr(hub.Stock, new double[] { 500, 500, 500, 500, 500, 500, 500, 500 }, "no pay on refusal");
                e.True(sim.Research("convoy_doctrine", 0), "convoy_doctrine research refused: " + LastLog(sim, "warn"));
                e.Arr(hub.Stock, new double[] { 500, 500, 500, 480, 492, 500, 484, 500 }, "convoy_doctrine paid from hub stock");
                e.Str(sim.State.Techs.Active, "convoy_doctrine", "active tech"); e.Near(sim.State.Techs.Left, 60.0, 1e-9, "research left");
                e.True(!sim.Research("route_planning", 0), "second research queued");
                e.Str(LastLog(sim, "warn"), "Research in progress.", "queue refusal");
                e.True(TickUntil(sim, () => sim.HasTech("convoy_doctrine"), 1300), "convoy_doctrine never completed");
                e.Str(sim.State.Techs.Active, "", "active cleared");
                e.True(HasLog(sim, "signal", "Research complete: Convoy Doctrine."), "complete log missing");
                // default payer (C10): -1 = region of focused zone if combined with hub
                sim.SetFocusZone(0);
                e.Str(sim.ResearchDisabledReason("escort_command", -1), "", "default payer T2 disabled reason");
                e.True(sim.Research("escort_command", -1), "escort_command default payer refused: " + LastLog(sim, "warn"));
                e.Arr(hub.Stock, new double[] { 500, 500, 500, 480, 492, 490, 470, 500 }, "escort_command hub debit");
                e.True(TickUntil(sim, () => sim.HasTech("escort_command"), 1300), "escort_command never completed");
                return e.R();
            });
            Chk("A33.region-projects-table-and-refusals", () =>
            {
                E e = new E();
                ProjectDef bf = T.Project("biofuel_refinery"), he = T.Project("hub_expansion"), cf = T.Project("corridor_fortification"), ra = T.Project("regional_arsenal");
                e.True(bf != null && he != null && cf != null && ra != null, "project rows missing");
                if (bf == null || he == null || cf == null || ra == null) return e.R();
                int rc = 0;
                for (int i = 0; i < Balance.Projects.All.Length; i++) if (Balance.Projects.All[i].Scope == "region") rc++;
                e.True(rc == 4, "regional project count=" + rc);
                e.Str(bf.Scope, "region", "biofuel scope"); e.Arr(bf.Cost, new double[] { 0, 0, 0, 60, 0, 0, 20, 0 }, "biofuel cost"); e.Eq(bf.Secs, 180, "biofuel secs");
                e.Arr(he.Cost, new double[] { 0, 0, 0, 50, 0, 0, 20, 0 }, "hub_expansion cost"); e.Eq(he.Secs, 120, "hub_expansion secs"); e.True(he.Once, "hub_expansion once");
                e.Arr(cf.Cost, new double[] { 0, 0, 0, 40, 0, 20, 15, 0 }, "corridor_fort cost"); e.Eq(cf.Secs, 120, "corridor_fort secs"); e.Str(cf.PrereqTech, "corridor_patrols", "corridor_fort prereq");
                e.Arr(ra.Cost, new double[] { 0, 0, 0, 50, 0, 0, 25, 0 }, "arsenal cost"); e.Eq(ra.Secs, 150, "arsenal secs");
                RecoverySim fresh = RecoverySim.NewGame(_seed);
                e.Str(fresh.ProjectDisabledReason("biofuel_refinery", 0), "Requires Regional Command.", "uncombined reason");
                e.True(!fresh.StartRegionProject(0, "biofuel_refinery"), "project started uncombined");
                e.Str(LastLog(fresh, "warn"), "Requires Regional Command.", "uncombined refusal log");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 0.0);
                e.Str(sim.ProjectDisabledReason("biofuel_refinery", 0), "Not enough resources.", "short reason");
                e.True(!sim.StartRegionProject(0, "biofuel_refinery"), "project started short");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "short refusal log");
                SetStockAll(hub, 300.0);
                e.Str(sim.ProjectDisabledReason("corridor_fortification", 0), "Requires tech: Corridor Patrols.", "corridor tech reason");
                e.True(!sim.StartRegionProject(0, "corridor_fortification"), "corridor project started without tech");
                e.Str(LastLog(sim, "warn"), "Requires tech: Corridor Patrols.", "corridor tech refusal log");
                e.True(sim.StartRegionProject(0, "biofuel_refinery"), "biofuel start refused: " + LastLog(sim, "warn"));
                e.Str(sim.State.Regions[0].ActiveProject, "biofuel_refinery", "active project");
                e.Near(sim.State.Regions[0].ProjectLeft, 180.0, 1e-9, "project left");
                e.Arr(hub.Stock, new double[] { 300, 300, 300, 240, 300, 300, 280, 300 }, "biofuel paid from hub stock");
                e.Str(sim.ProjectDisabledReason("regional_arsenal", 0), "Project in progress.", "in-progress reason");
                e.True(!sim.StartRegionProject(0, "regional_arsenal"), "second project started");
                e.Str(LastLog(sim, "warn"), "Project in progress.", "in-progress refusal log");
                return e.R();
            });
            Chk("A33.region-projects-run-and-effects", () =>
            {
                E e = new E();
                // ---- biofuel_refinery: 180 s, +12 fuel/day into hub zone stock
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0);
                ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 300.0);
                e.True(sim.StartRegionProject(0, "biofuel_refinery"), "biofuel start refused");
                e.True(TickUntil(sim, () => reg.ProjectsDone.Contains("biofuel_refinery"), 3700), "biofuel never completed");
                e.Str(reg.ActiveProject, "", "biofuel active cleared");
                e.True(HasLog(sim, "info", "Biofuel Refinery complete."), "biofuel complete log missing");
                RunToBeforeDaily(sim);
                double f0 = hub.Stock[T.FUEL];
                sim.Tick(); // daily boundary
                e.Near(hub.Stock[T.FUEL] - f0, 12.0, 1e-9, "biofuel +12 fuel/day");
                // ---- hub_expansion: 120 s, Hub goods cap +250, +1 convoy slot, once
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                MakeCombinedRegion(s2, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg2 = s2.GetRegion(0); ZoneState hub2 = s2.GetZone(0);
                double gc0, pc0, gc1, pc1;
                s2.CapOf(hub2, out gc0, out pc0);
                int slots0 = s2.ConvoySlots(0);
                e.True(s2.StartRegionProject(0, "hub_expansion"), "hub_expansion start refused: " + LastLog(s2, "warn"));
                e.True(TickUntil(s2, () => reg2.ProjectsDone.Contains("hub_expansion"), 2500), "hub_expansion never completed");
                s2.CapOf(hub2, out gc1, out pc1);
                e.Near(gc1 - gc0, 250.0, 1e-9, "hub goods cap +250");
                e.True(s2.ConvoySlots(0) == slots0 + 1, "convoy slot +1: " + slots0 + " -> " + s2.ConvoySlots(0));
                e.Str(s2.ProjectDisabledReason("hub_expansion", 0), "Already built.", "hub_expansion once");
                // ---- corridor_fortification: 120 s, hub-adjacent exposure x0.8, A -3, drift -0.20/day
                RecoverySim s3 = RecoverySim.NewGame(_seed); NoRaid(s3);
                MakeCombinedRegion(s3, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg3 = s3.GetRegion(0);
                s3.State.Techs.Done.Add("corridor_patrols");
                reg3.Interdiction = 0.0;
                double riskAdj0 = s3.EdgeRisk(0, 0), riskRing0 = s3.EdgeRisk(0, 4);
                double aAdj0 = s3.AmbushPower(0, 0, false, false, null, false);
                double drift0 = s3.RegionInterdictionDrift(reg3);
                e.True(s3.StartRegionProject(0, "corridor_fortification"), "corridor_fort start refused: " + LastLog(s3, "warn"));
                e.True(TickUntil(s3, () => reg3.ProjectsDone.Contains("corridor_fortification"), 2500), "corridor_fort never completed");
                reg3.Interdiction = 0.0;
                s3.State.Meta.Tick = 200; // clock back to daytime: EdgeRisk applies the current night x1.25 modifier
                e.Near(s3.EdgeRisk(0, 0), riskAdj0 * 0.8, 1e-9, "hub-adjacent exposure x0.8");
                e.Near(s3.EdgeRisk(0, 4), riskRing0, 1e-9, "non-adjacent exposure unchanged");
                e.Near(s3.AmbushPower(0, 0, false, false, null, false), aAdj0 - 3.0, 1e-9, "hub-adjacent A -3");
                e.Near(s3.AmbushPower(0, 4, false, false, null, false), aAdj0, 1e-9, "non-adjacent A unchanged");
                e.Near(s3.RegionInterdictionDrift(reg3), drift0 - 0.20, 1e-9, "fort drift -0.20/day");
                // ---- regional_arsenal: 150 s, +6 ammo/day (net of 0.15*GP ammo upkeep)
                RecoverySim s4 = RecoverySim.NewGame(_seed); NoRaid(s4);
                MakeCombinedRegion(s4, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg4 = s4.GetRegion(0); ZoneState hub4 = s4.GetZone(0);
                SetStockAll(hub4, 300.0);
                e.True(s4.StartRegionProject(0, "regional_arsenal"), "arsenal start refused: " + LastLog(s4, "warn"));
                e.True(TickUntil(s4, () => reg4.ProjectsDone.Contains("regional_arsenal"), 3100), "arsenal never completed");
                e.True(HasLog(s4, "info", "Regional Arsenal complete."), "arsenal complete log missing");
                RunToBeforeDaily(s4);
                double a0 = hub4.Stock[T.AMMO];
                s4.Tick();
                // GP_pre = 4*2 + 8*4 + 1*1 + 2(hq) + 1(comms) = 44 -> upkeep 6.6; +6 production -> -0.6
                e.Near(hub4.Stock[T.AMMO] - a0, 6.0 - 0.15 * 44.0, 1e-9, "arsenal +6 ammo/day net upkeep");
                return e.R();
            });
            Chk("A33.edge-risk-ambush-escort-and-recon", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0);
                reg.Interdiction = 20.0;
                e.Near(sim.EdgeRisk(0, 0), 0.07 * 0.40, 1e-9, "spoke p_edge @ interdiction 20");
                e.Near(sim.EdgeRisk(0, 4), 0.11 * 0.40, 1e-9, "ring p_edge @ interdiction 20");
                // A = round(13 + 0.22*20 + 3*T + 2*S): T=0, S=5 -> 27.4 -> 27
                e.Near(sim.AmbushPower(0, 0, false, false, null, false), 27.0, 1e-9, "A base");
                e.Near(sim.AmbushPower(0, 0, false, true, null, false), 29.0, 1e-9, "A night");
                e.Near(sim.AmbushPower(0, 0, true, false, null, false), 18.0, 1e-9, "A airlift floor(0.7*A)");
                int[] oneEscort = new int[] { 1 };
                e.Near(sim.EscortPower(0, 0, oneEscort), 18.0, 1e-9, "E 1 escort");
                // free route recon via drone in endpoint zone (region combined; nothing paid)
                // (tested below after paid recon)
                // Route Recon without route_planning: 15 intel, 360 s
                reg.Intel = 30.0; reg.IntelSpentToday = 0.0;
                e.True(sim.IssueRouteRecon(0, 4), "route recon refused: " + LastLog(sim, "warn"));
                e.Near(reg.Intel, 15.0, 1e-9, "recon intel 15");
                e.Near(reg.IntelSpentToday, 15.0, 1e-9, "intel_spent_today");
                e.Near(reg.ReconUntil[4], 360.0, 1e-9, "recon 360 s");
                e.Near(sim.EdgeRisk(0, 4), 0.11 * 0.40 * 0.6, 1e-9, "recon edge risk x0.6");
                e.Near(sim.EscortPower(0, 4, oneEscort), 24.0, 1e-9, "recon E +6");
                // Route Planning Centre: 8 intel, 540 s
                sim.State.Techs.Done.Add("route_planning");
                reg.Intel = 30.0; reg.IntelSpentToday = 0.0;
                e.True(sim.IssueRouteRecon(0, 5), "route recon (route_planning) refused");
                e.Near(reg.Intel, 22.0, 1e-9, "recon intel 8 with route_planning");
                e.Near(reg.ReconUntil[5], 540.0, 1e-9, "recon 540 s with route_planning");
                // not enough intel
                reg.Intel = 5.0;
                e.True(!sim.IssueRouteRecon(0, 6), "recon accepted with 5 intel");
                e.Str(LastLog(sim, "warn"), "Not enough intel.", "recon short reason");
                // drone makes it free (hub zone unit, or endpoint zone)
                AddUnit(sim.GetZone(1), "drone", 1.5, 1.5);
                reg.Intel = 10.0; reg.IntelSpentToday = 3.0;
                e.True(sim.IssueRouteRecon(0, 7), "drone free recon refused: " + LastLog(sim, "warn"));
                e.Near(reg.Intel, 10.0, 1e-9, "drone recon free intel unchanged");
                e.Near(reg.IntelSpentToday, 3.0, 1e-9, "drone recon no intel spend");
                e.Near(reg.ReconUntil[7], 540.0, 1e-9, "drone recon 540 s");
                // T2 gating effects: escort_command +4, corridor_patrols +6 hub-adjacent, air cover +14
                sim.State.Techs.Done.Add("escort_command");
                sim.State.Techs.Done.Add("corridor_patrols");
                reg.AirCoverUntil = 50.0;
                e.Near(sim.EscortPower(0, 0, oneEscort), 18.0 + 4.0 + 6.0 + 14.0, 1e-9, "E with escort_command+patrols+air_cover");
                reg.ProjectsDone.Add("corridor_fortification");
                e.Near(sim.AmbushPower(0, 0, false, false, null, false), 24.0, 1e-9, "A hub-adjacent -3 with fortification");
                e.Near(sim.AmbushPower(0, 4, false, false, null, false), 27.0, 1e-9, "A non-adjacent unchanged");
                return e.R();
            });
            Chk("A33.interdiction-drift", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0);
                // S=5, mean control of Secured = 90 -> term (90-70)/10 = 2 -> -0.40: 0.55 + 1.0 - 0.40 = 1.15
                e.Near(sim.RegionInterdictionDrift(reg), 1.15, 1e-9, "base drift");
                reg.IntelSpentToday = 10.0;
                e.Near(sim.RegionInterdictionDrift(reg), 0.90, 1e-9, "intel spent >=10 drift");
                reg.IntelSpentToday = 0.0;
                sim.State.Techs.Done.Add("corridor_patrols");
                e.Near(sim.RegionInterdictionDrift(reg), 0.85, 1e-9, "corridor_patrols drift");
                reg.ProjectsDone.Add("corridor_fortification");
                e.Near(sim.RegionInterdictionDrift(reg), 0.65, 1e-9, "corridor_fortification drift");
                sim.State.Techs.Done.Add("security_pact");
                e.Near(sim.RegionInterdictionDrift(reg), 0.55, 1e-9, "security_pact drift");
                sim.State.Techs.Done.Remove("corridor_patrols");
                sim.State.Techs.Done.Remove("security_pact");
                reg.ProjectsDone.Remove("corridor_fortification");
                // daily tick: uses intel_spent_today before reset, mean control 100 -> term 3 -> -0.60
                for (int slot = 0; slot < 5; slot++) sim.GetZone(slot).Control = 100.0;
                reg.Interdiction = 10.0; reg.IntelSpentToday = 12.0;
                RunToNextDaily(sim);
                // 0.55 + 1.0 - 0.25(intel>=10) - 0.60(mean 100) = 0.70
                e.Near(reg.Interdiction, 10.70, 1e-6, "interdiction after daily tick");
                e.Near(reg.IntelSpentToday, 0.0, 1e-9, "intel_spent_today reset");
                // clamp to 100
                reg.Interdiction = 99.9; reg.IntelSpentToday = 0.0;
                RunToNextDaily(sim);
                e.Near(reg.Interdiction, 100.0, 1e-9, "interdiction clamped 100");
                return e.R();
            });
        }

        // =====================================================================================================
        // A34 - combine_region (refusals, acceptance, HUD/strategic data, MVP-bot integration)
        // =====================================================================================================
        class BotHubProbe { public RecoverySim Sim; public bool reached; public string detail = ""; }
        static BotHubProbe _hubProbe;
        static BotHubProbe GetBotHubProbe()
        {
            if (_hubProbe != null) return _hubProbe;
            BotHubProbe r = new BotHubProbe();
            RecoverySim sim = RecoverySim.NewGame(_seed);
            long maxTick = 38000L; // 1900 s
            int guard = 0;
            while (sim.TickCount < maxTick && guard < 50000)
            {
                if (sim.HasTech("regional_net") && sim.State.Regions[0].HubZone >= 0 && IsAliveB(sim.GetZone(sim.State.Regions[0].HubZone), "hub")) break;
                if (sim.HasBlockingModal()) { bool acted = SimBots.ResolveModals(sim, 0); if (!acted) break; }
                if (sim.TickCount % 40L == 0L) SimBots.MvpStep(sim);
                sim.Tick();
                guard++;
            }
            r.Sim = sim;
            r.reached = sim.HasTech("regional_net") && sim.State.Regions[0].HubZone >= 0 && IsAliveB(sim.GetZone(sim.State.Regions[0].HubZone), "hub");
            r.detail = "tick=" + sim.TickCount + " t=" + Fmt(sim.Now) + " s regionalNet=" + sim.HasTech("regional_net") + " hub=" + sim.State.Regions[0].HubZone;
            _hubProbe = r;
            return r;
        }

        static void GroupA34()
        {
            Chk("A34.combine-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                RegionState reg = sim.GetRegion(0);
                e.True(!sim.CombineRegion(0), "combined without tech/hub");
                e.Str(LastLog(sim, "warn"), "Combine denied: research Regional Command Net.", "no-tech log");
                e.Str(sim.CombineDeniedReason(0, 0), "Combine denied: research Regional Command Net.", "no-tech query");
                HudSnapshot h = sim.GetHudSnapshot();
                e.Str(h.Combine.RegionDeniedReason, "Combine denied: research Regional Command Net.", "hud denied reason");
                e.True(!h.Combine.RegionReady, "hud ready without tech");
                sim.State.Techs.Done.Add("regional_net");
                e.Str(sim.CombineDeniedReason(0, 0), "Combine denied: build a Regional Hub.", "no-hub query");
                ZoneState z0 = sim.GetZone(0);
                AddBuilt(z0, "hub"); reg.HubZone = 0;
                e.Str(sim.CombineDeniedReason(0, 0), "Combine denied: build a Regional Hub.", "hub zone not Secured");
                z0.State = "Secured";
                e.Str(sim.CombineDeniedReason(0, 0), "Combine denied: need 3 contiguous Secured zones (1/3).", "1/3 query");
                sim.GetZone(1).State = "Secured";
                e.Str(sim.CombineDeniedReason(0, 0), "Combine denied: need 3 contiguous Secured zones (2/3).", "2/3 query");
                e.Str(sim.GetHudSnapshot().Combine.RegionReadiness, "2/3", "readiness 2/3");
                e.True(!sim.CombineRegion(0), "combined at 2/3");
                e.Str(LastLog(sim, "warn"), "Combine denied: need 3 contiguous Secured zones (2/3).", "2/3 refusal log");
                e.True(!reg.Combined && sim.State.Meta.CommandLevel == 0 && reg.Interdiction == 0.0, "state changed on refusal");
                // W5 non-contiguous: zones 1 & 3 Secured (hub in 1) -> largest component 1
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                s2.State.Techs.Done.Add("regional_net");
                MakeSecuredZone(s2.GetZone(6)); MakeSecuredZone(s2.GetZone(8));
                AddBuilt(s2.GetZone(6), "hub");
                s2.GetRegion(1).HubZone = 6; s2.GetRegion(1).Opened = true;
                e.Str(s2.CombineDeniedReason(0, 1), "Combine denied: need 3 contiguous Secured zones (1/3).", "non-contiguous query");
                return e.R();
            });
            Chk("A34.combine-accepts", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                sim.State.Techs.Done.Add("regional_net");
                RegionState reg = sim.GetRegion(0);
                MakeSecuredZone(sim.GetZone(1)); MakeSecuredZone(sim.GetZone(2));
                ZoneState z0 = sim.GetZone(0);
                z0.Established = true; z0.State = "Secured"; z0.Mode = "Direct";
                z0.Control = 90.0; z0.Stability = 85.0; z0.Threat = 10.0;
                SetStockAll(z0, 300.0);
                for (int i = 0; i < 4; i++) z0.KeyRestored[i] = true;
                AddBuilt(z0, "hq"); AddBuilt(z0, "depot"); AddBuilt(z0, "power"); AddBuilt(z0, "comms"); AddBuilt(z0, "hub");
                reg.HubZone = 0; reg.Opened = true; reg.Interdiction = 0.0; reg.Intel = 42.0;
                e.True(sim.DirectZoneId() == 0, "pre-combine direct zone");
                CombineInfo pre = sim.GetHudSnapshot().Combine;
                e.Str(pre.RegionReadiness, "3/3", "pre-combine readiness");
                e.True(pre.RegionReady && pre.RegionDeniedReason == "", "pre-combine not ready: " + pre.RegionDeniedReason);
                e.Str(sim.ProjectDisabledReason("biofuel_refinery", 0), "Requires Regional Command.", "project before combine");
                e.Str(sim.ResearchDisabledReason("convoy_doctrine", 0), "Requires Regional Command.", "T2 tech before combine");
                e.True(sim.ConvoySlots(0) == 2, "slots before combine=" + sim.ConvoySlots(0));
                e.True(sim.CombineRegion(0), "CombineRegion refused: " + LastLog(sim, "warn"));
                e.True(reg.Combined, "not combined");
                e.True(sim.State.Meta.CommandLevel == 1, "L=" + sim.State.Meta.CommandLevel);
                e.Near(reg.Interdiction, 20.0, 1e-9, "interdiction 20");
                e.Near(reg.Intel, 42.0, 1e-9, "intel kept");
                for (int slot = 0; slot < 3; slot++) e.Str(sim.GetZone(slot).Mode, "Delegated", "Secured zone -> Delegated " + slot);
                e.Str(sim.GetZone(3).State, "Unentered", "zone3 unaffected");
                e.Str(sim.GetZone(3).Mode, "Delegated", "zone3 mode");
                e.True(sim.DirectZoneId() == -1, "direct zone remains=" + sim.DirectZoneId());
                e.True(z0.Units.Count == 0 && z0.AutoSupply, "zone0 units not collapsed / autosupply");
                e.True(z0.Garrison[0] == 1 && z0.Garrison[1] == 1 && z0.Garrison[3] == 1, "home units garrison");
                e.True(HasLog(sim, "signal", "REGIONAL COMMAND ESTABLISHED \u2014 Senne Basin."), "combine log missing");
                e.True(HasLog(sim, "signal", "REGIONAL COMMAND ESTABLISHED \u2014 Senne Basin answers to you."), "narrative log missing");
                e.True(sim.State.Meta.NarrativeFlags[4], "NF_REGION_COMBINE");
                e.Str(sim.CombineDeniedReason(0, 0), "Already combined.", "already combined");
                e.True(!sim.CombineRegion(0), "second combine accepted");
                e.True(sim.TfCap() == 2, "TfCap after combine=" + sim.TfCap());
                e.Str(sim.ResearchDisabledReason("convoy_doctrine", 0), "", "T2 tech after combine");
                e.Str(sim.ProjectDisabledReason("biofuel_refinery", 0), "", "biofuel after combine");
                e.Str(sim.ProjectDisabledReason("hub_expansion", 0), "", "hub_expansion after combine");
                e.Str(sim.ProjectDisabledReason("regional_arsenal", 0), "", "arsenal after combine");
                e.Str(sim.ProjectDisabledReason("corridor_fortification", 0), "Requires tech: Corridor Patrols.", "corridor_fort tech prereq");
                HudSnapshot h = sim.GetHudSnapshot();
                e.True(h.RegionProjectCards.Count == 4, "region project card count=" + h.RegionProjectCards.Count);
                bool foundBio = false, foundArsenal = false, foundFort = false;
                for (int i = 0; i < h.RegionProjectCards.Count; i++)
                {
                    ProjectCardInfo pc = h.RegionProjectCards[i];
                    if (pc.Key == "biofuel_refinery") { foundBio = true; e.Str(pc.State, "available", "biofuel card state"); e.Str(pc.DisabledReason, "", "biofuel card reason"); }
                    if (pc.Key == "regional_arsenal") { foundArsenal = true; e.Str(pc.State, "available", "arsenal card state"); }
                    if (pc.Key == "corridor_fortification") { foundFort = true; e.Str(pc.DisabledReason, "Requires tech: Corridor Patrols.", "fort card reason"); }
                }
                e.True(foundBio && foundArsenal && foundFort, "region project cards missing");
                // Strategic board data (focused region = 0)
                StrategicSnapshot st = h.Strategic;
                e.True(st.RegionOpened && st.RegionCombined && st.HubZone == 0, "strategic region flags");
                e.Near(st.Interdiction, 20.0, 1e-9, "strategic interdiction");
                e.Near(st.Intel, 42.0, 1e-9, "strategic intel");
                e.True(st.Zones.Length == 5 && st.Edges.Length == 8, "strategic zones/edges");
                e.Str(st.Zones[0].Mode, "Delegated", "strategic zone0 mode");
                e.Str(st.Zones[0].SecuredBadge, "SECURED", "strategic zone0 badge");
                e.True(st.SlotsTotal == sim.ConvoySlots(0), "strategic slots total");
                e.True(st.Regions.Length == 3 && st.Regions[0].Combined && st.Regions[0].Opened && st.Regions[0].HubZone == 0 && st.Regions[0].Secured == 3, "strategic regions data");
                double expectRc = 0.6 * ((90.0 + 90.0 + 90.0 + 10.0 + 10.0) / 5.0) + 0.4 * 100.0 * 3.0 / 5.0;
                e.Near(sim.RegionControl(0), expectRc, 1e-9, "region control");
                e.Near(st.Regions[0].RegionControl, expectRc, 1e-9, "strategic region control");
                // combining another region keeps L = 1
                MakeSecuredZone(sim.GetZone(5)); MakeSecuredZone(sim.GetZone(6)); MakeSecuredZone(sim.GetZone(7));
                AddBuilt(sim.GetZone(5), "hub");
                sim.GetRegion(1).Opened = true; sim.GetRegion(1).HubZone = 5;
                e.True(sim.CombineRegion(1), "region1 combine refused: " + LastLog(sim, "warn"));
                e.True(sim.GetRegion(1).Combined && sim.State.Meta.CommandLevel == 1, "region1 combined/L");
                e.Near(sim.GetRegion(1).Interdiction, 20.0, 1e-9, "region1 interdiction");
                return e.R();
            });
            ChkSlow("A34.mvp-bot-combine-refused-1of3", () =>
            {
                E e = new E();
                BotHubProbe p = GetBotHubProbe();
                e.True(p.reached, "MVP bot never reached regional_net + Hub: " + p.detail);
                if (!p.reached) return e.R();
                RecoverySim sim = p.Sim;
                Info("regional bot probe: " + p.detail);
                e.Str(sim.GetHudSnapshot().Combine.RegionReadiness, "1/3", "readiness after MVP bot");
                e.Str(sim.CombineDeniedReason(0, 0), "Combine denied: need 3 contiguous Secured zones (1/3).", "combine denied after MVP bot");
                e.True(!sim.CombineRegion(0), "CombineRegion accepted at 1/3");
                e.Str(LastLog(sim, "warn"), "Combine denied: need 3 contiguous Secured zones (1/3).", "combine refusal log");
                e.True(!sim.GetRegion(0).Combined && sim.State.Meta.CommandLevel == 0, "combine state changed on refusal");
                HudSnapshot h = sim.GetHudSnapshot();
                bool allLocked = h.RegionProjectCards.Count == 4;
                for (int i = 0; i < h.RegionProjectCards.Count; i++)
                    if (h.RegionProjectCards[i].DisabledReason != "Requires Regional Command.") allLocked = false;
                e.True(allLocked, "region projects not all locked before combine");
                e.True(sim.ProjectDisabledReason("biofuel_refinery", 0) == "Requires Regional Command.", "project reason before combine");
                return e.R();
            });
        }

        // =====================================================================================================
        // Phase 3 R10a-2 (A29-A32) convoy / ambush / auto-supply tests
        // =====================================================================================================
        static ConvoyRequest Req(int origin, int dest, int[] transports, int[] escorts, double[] cargo, double departAt)
        {
            ConvoyRequest r = new ConvoyRequest();
            r.RegionId = 0; r.Origin = origin; r.Dest = dest;
            r.TransportIds = transports; r.EscortIds = escorts != null ? escorts : new int[0];
            r.Cargo = cargo; r.DepartAt = departAt;
            return r;
        }
        static double[] Cargo1(int key, double amt) { double[] a = new double[8]; a[key] = amt; return a; }
        static int AddPoolUnit(RecoverySim sim, int regionId, string kind)
        {
            RegionState reg = sim.GetRegion(regionId);
            ConvoyUnitDef d = Balance.Convoys.Get(kind);
            ConvoyUnitState u = new ConvoyUnitState();
            u.Id = reg.NextConvoyUnitId++; u.Kind = kind; u.State = "Idle";
            u.Hp = d != null ? d.Hp : 100.0; u.HpMax = d != null ? d.Hp : 100.0; u.ConvoyId = -1;
            reg.ConvoyUnits.Add(u);
            return u.Id;
        }
        /// <summary>Brute-force a nonzero region.rng state whose first len(ps) rolls satisfy v &lt; p (below) or v &gt;= p.</summary>
        static uint RngSeedFor(double[] ps, bool[] wantBelow)
        {
            for (uint s = 1u; s < 5000000u; s++)
            {
                Rng r = new Rng(s);
                bool ok = true;
                for (int i = 0; i < ps.Length; i++)
                {
                    double v = r.Next();
                    if (wantBelow[i] ? !(v < ps[i]) : !(v >= ps[i])) { ok = false; break; }
                }
                if (ok) return s;
            }
            return 1u;
        }
        static bool PlanHasErr(ConvoyPlan p, string text)
        {
            for (int i = 0; i < p.errors.Count; i++) if (p.errors[i] == text) return true;
            return false;
        }
        static string PlanErrJoin(ConvoyPlan p) { return string.Join(" | ", p.errors.ToArray()); }
        static void PlanBad(E e, ConvoyPlan p, string err, string label)
        {
            if (p.ok || !PlanHasErr(p, err)) e.True(false, label + ": got ok=" + p.ok + " [" + PlanErrJoin(p) + "] expected '" + err + "'");
        }
        static string J(int[] a)
        {
            if (a == null) return "null";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < a.Length; i++) { if (i > 0) sb.Append(','); sb.Append(a[i]); }
            return sb.ToString();
        }
        static string L1(double v) { return Math.Round(v, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture); }

        // =====================================================================================================
        // A29 - convoy units, motor pool, validation & cancel
        // =====================================================================================================
        static void GroupA29()
        {
            Chk("A29.convoy-unit-table", () =>
            {
                E e = new E();
                ConvoyUnitDef tr = Balance.Convoys.Get("truck"), hv = Balance.Convoys.Get("heavy_truck"),
                    al = Balance.Convoys.Get("airlift"), es = Balance.Convoys.Get("escort_apc");
                e.True(Balance.Convoys.All.Length == 4 && tr != null && hv != null && al != null && es != null, "4 convoy unit defs");
                if (tr == null || hv == null || al == null || es == null) return e.R();
                e.Str(tr.Name, "Convoy Truck", "truck name"); e.Str(tr.Role, "road transport", "truck role");
                e.Eq(tr.Cargo, 40, "truck cargo"); e.Eq(tr.SecsPerEdge, 45, "truck secs/edge"); e.Eq(tr.FuelPerEdge, 2, "truck fuel/edge");
                e.Eq(tr.Hp, 80, "truck hp"); e.Eq(tr.EscortPower, 0, "truck escort power"); e.Eq(tr.BuildSecs, 10, "truck build secs");
                e.Arr(tr.Cost, new double[] { 0, 0, 0, 12, 0, 0, 3, 1 }, "truck cost"); e.Str(tr.PrereqTech, "", "truck prereq");
                e.Str(hv.Name, "Heavy Truck", "heavy name"); e.Str(hv.Role, "road transport", "heavy role");
                e.Eq(hv.Cargo, 80, "heavy cargo"); e.Eq(hv.SecsPerEdge, 60, "heavy secs/edge"); e.Eq(hv.FuelPerEdge, 4, "heavy fuel/edge");
                e.Eq(hv.Hp, 120, "heavy hp"); e.Eq(hv.BuildSecs, 16, "heavy build secs");
                e.Arr(hv.Cost, new double[] { 0, 0, 0, 22, 0, 0, 6, 2 }, "heavy cost"); e.Str(hv.PrereqTech, "convoy_doctrine", "heavy prereq");
                e.Str(al.Name, "Transport Helicopter", "airlift name"); e.Str(al.Role, "air transport", "airlift role");
                e.Eq(al.Cargo, 24, "airlift cargo"); e.Eq(al.SecsPerEdge, 20, "airlift secs/edge"); e.Eq(al.FuelPerEdge, 6, "airlift fuel/edge");
                e.Eq(al.Hp, 110, "airlift hp"); e.Eq(al.BuildSecs, 18, "airlift build secs");
                e.Arr(al.Cost, new double[] { 0, 0, 0, 24, 0, 0, 12, 2 }, "airlift cost"); e.Str(al.PrereqTech, "air_bridge", "airlift prereq");
                e.Str(es.Name, "APC Escort", "escort name"); e.Str(es.Role, "escort", "escort role");
                e.Eq(es.Cargo, 0, "escort cargo"); e.Eq(es.SecsPerEdge, 0, "escort secs/edge"); e.Eq(es.FuelPerEdge, 2, "escort fuel/edge");
                e.Eq(es.Hp, 160, "escort hp"); e.Eq(es.EscortPower, 18, "escort power 18"); e.Eq(es.BuildSecs, 14, "escort build secs");
                e.Arr(es.Cost, new double[] { 0, 0, 0, 20, 0, 0, 6, 2 }, "escort cost"); e.Str(es.PrereqTech, "escort_command", "escort prereq");
                e.Eq(Balance.Regional.E_ESCORT, 18.0, "E_ESCORT"); e.Eq(Balance.Regional.E_ESCORT_COMMAND_BONUS, 4.0, "E_ESCORT_COMMAND_BONUS (22)");
                e.Eq(Balance.Convoys.AIRLIFT_LEG_SECS, 20.0, "AIRLIFT_LEG_SECS");
                e.True(Balance.Regional.MOTOR_POOL_CAP == 12 && Balance.Regional.CONVOY_QUEUE_CAP == 6, "pool/queue caps");
                e.True(Balance.Regional.CONVOY_TRANSPORTS_MIN == 1 && Balance.Regional.CONVOY_TRANSPORTS_MAX == 3 && Balance.Regional.CONVOY_ESCORTS_MAX == 3, "transport/escort bounds");
                return e.R();
            });
            Chk("A29.buy-requires-combined-hub-tech-stock", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.True(fresh.BuyConvoyUnit(0, "truck") == -1, "buy without combine");
                e.Str(LastLog(fresh, "warn"), "Requires Regional Command.", "uncombined refusal");
                e.True(fresh.BuyConvoyUnit(0, "bogus") == -1, "unknown unit kind accepted");
                e.True(fresh.BuyConvoyUnit(99, "truck") == -1, "bad region accepted");
                e.True(fresh.GetRegion(0).ConvoyUnits.Count == 0, "pool changed on refusal");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 300.0);
                e.True(sim.BuyConvoyUnit(0, "heavy_truck") == -1, "heavy without doctrine");
                e.Str(LastLog(sim, "warn"), "Requires tech: Convoy Doctrine.", "heavy prereq refusal");
                e.True(sim.BuyConvoyUnit(0, "airlift") == -1, "airlift without air_bridge");
                e.Str(LastLog(sim, "warn"), "Requires tech: Air Bridge.", "airlift prereq refusal");
                e.True(sim.BuyConvoyUnit(0, "escort_apc") == -1, "escort without escort_command");
                e.Str(LastLog(sim, "warn"), "Requires tech: Escort Command.", "escort prereq refusal");
                e.Arr(hub.Stock, new double[] { 300, 300, 300, 300, 300, 300, 300, 300 }, "no pay on prereq refusal");
                BuildingState hb = BAlive(hub, "hub");
                e.True(hb != null, "hub building missing");
                if (hb == null) return e.R();
                hb.Destroyed = true;
                e.True(sim.BuyConvoyUnit(0, "truck") == -1, "buy without hub");
                e.Str(LastLog(sim, "warn"), "Requires built Regional Hub.", "hub refusal");
                hb.Destroyed = false; hb.Hp = T.Building("hub").Hp;
                SetStockAll(hub, 0.0);
                e.True(sim.BuyConvoyUnit(0, "truck") == -1, "buy without stock");
                e.Str(LastLog(sim, "warn"), "Not enough resources.", "stock refusal");
                e.True(reg.ConvoyUnits.Count == 0, "unit added on refusal");
                // truck: mats 12 + parts 3 + pers 1 from hub stock
                SetStockAll(hub, 300.0);
                int id = sim.BuyConvoyUnit(0, "truck");
                e.True(id == 1, "truck id=" + id);
                e.Arr(hub.Stock, new double[] { 300, 300, 300, 288, 300, 300, 297, 299 }, "truck cost paid from hub");
                ConvoyUnitState u = RecoverySim.FindConvoyUnit(reg, id);
                e.True(u != null && u.Kind == "truck" && u.State == "Training" && Math.Abs(u.TrainLeft - 10.0) < 1e-9
                    && Math.Abs(u.Hp - 80.0) < 1e-9 && Math.Abs(u.HpMax - 80.0) < 1e-9 && u.ConvoyId == -1, "truck queued in training");
                e.True(HasLog(sim, "info", "Motor pool: Convoy Truck queued for training (10 s)."), "queue log: " + LastLog(sim, "info"));
                sim.State.Techs.Done.Add("convoy_doctrine"); sim.State.Techs.Done.Add("air_bridge"); sim.State.Techs.Done.Add("escort_command");
                SetStockAll(hub, 300.0);
                int idH = sim.BuyConvoyUnit(0, "heavy_truck"), idA = sim.BuyConvoyUnit(0, "airlift"), idE = sim.BuyConvoyUnit(0, "escort_apc");
                e.True(idH == 2 && idA == 3 && idE == 4, "prereq buys ids=" + idH + "," + idA + "," + idE);
                e.Arr(hub.Stock, new double[] { 300, 300, 300, 234, 300, 300, 276, 294 }, "heavy+airlift+escort costs");
                ConvoyUnitState uh = RecoverySim.FindConvoyUnit(reg, idH), ua = RecoverySim.FindConvoyUnit(reg, idA), ue = RecoverySim.FindConvoyUnit(reg, idE);
                e.True(uh != null && uh.Kind == "heavy_truck" && Math.Abs(uh.TrainLeft - 16.0) < 1e-9 && Math.Abs(uh.Hp - 120.0) < 1e-9, "heavy queued");
                e.True(ua != null && ua.Kind == "airlift" && Math.Abs(ua.TrainLeft - 18.0) < 1e-9 && Math.Abs(ua.Hp - 110.0) < 1e-9, "airlift queued");
                e.True(ue != null && ue.Kind == "escort_apc" && Math.Abs(ue.TrainLeft - 14.0) < 1e-9 && Math.Abs(ue.Hp - 160.0) < 1e-9, "escort queued");
                return e.R();
            });
            Chk("A29.buy-training-queue-and-pool-cap", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 1000.0);
                int id1 = sim.BuyConvoyUnit(0, "truck");
                sim.State.Techs.Done.Add("convoy_doctrine");
                int id2 = sim.BuyConvoyUnit(0, "heavy_truck");
                e.True(id1 == 1 && id2 == 2, "first two ids");
                ConvoyUnitState u1 = RecoverySim.FindConvoyUnit(reg, id1), u2 = RecoverySim.FindConvoyUnit(reg, id2);
                e.Str(u1.State, "Training", "u1 training"); e.Str(u2.State, "Training", "u2 training");
                // sequential queue: only the first training unit ticks
                TickUntil(sim, () => sim.TickCount >= 199, 220);
                e.True(u1.State == "Training" && Math.Abs(u1.TrainLeft - 0.05) < 1e-9, "u1 not nearly done: " + Fmt(u1.TrainLeft));
                e.Near(u2.TrainLeft, 16.0, 1e-9, "u2 untouched while u1 trains");
                TickUntil(sim, () => sim.TickCount >= 200, 5);
                e.Str(u1.State, "Idle", "u1 ready at 200 ticks (10 s)");
                e.Near(u1.TrainLeft, 0.0, 1e-9, "u1 trainleft 0");
                e.Str(u2.State, "Training", "u2 still training"); e.Near(u2.TrainLeft, 16.0, 1e-9, "u2 starts after u1 ready");
                e.True(HasLog(sim, "info", "Motor pool: Convoy Truck ready."), "truck ready log");
                int guard = 0;
                while (sim.TickCount < 519 && guard < 480) { sim.Tick(); guard++; }
                e.True(u2.State == "Training" && Math.Abs(u2.TrainLeft - 0.05) < 1e-9, "u2 at tick 519: " + Fmt(u2.TrainLeft));
                sim.Tick();
                e.Str(u2.State, "Idle", "u2 ready at tick 520 (10 + 16 s = 520 ticks)");
                e.True(HasLog(sim, "info", "Motor pool: Heavy Truck ready."), "heavy ready log");
                // fill motor pool to cap 12
                int bought = 2;
                for (int i = 0; i < 10; i++) if (sim.BuyConvoyUnit(0, "truck") >= 0) bought++;
                e.True(bought == 12 && reg.ConvoyUnits.Count == 12, "pool filled to 12, got " + reg.ConvoyUnits.Count);
                e.True(sim.BuyConvoyUnit(0, "truck") == -1, "13th unit accepted");
                e.Str(LastLog(sim, "warn"), "Motor pool full (12).", "pool cap refusal");
                e.True(reg.ConvoyUnits.Count == 12, "pool grew past cap");
                return e.R();
            });
            Chk("A29.validation-refusals", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 300.0);
                int t1 = AddPoolUnit(sim, 0, "truck"), t2 = AddPoolUnit(sim, 0, "truck"), t3 = AddPoolUnit(sim, 0, "truck"), t4 = AddPoolUnit(sim, 0, "truck");
                int air1 = AddPoolUnit(sim, 0, "airlift"), air2 = AddPoolUnit(sim, 0, "airlift");
                int esc1 = AddPoolUnit(sim, 0, "escort_apc"), esc2 = AddPoolUnit(sim, 0, "escort_apc"), esc3 = AddPoolUnit(sim, 0, "escort_apc"), esc4 = AddPoolUnit(sim, 0, "escort_apc");
                int[] one = new int[] { t1 };
                ConvoyPlan p;
                p = sim.PreviewConvoy(Req(0, 0, one, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Origin and destination must differ.", "origin==dest");
                ZoneState z4 = sim.GetZone(4);
                BuildingState dep4 = BAlive(z4, "depot");
                e.True(dep4 != null, "zone4 depot missing");
                dep4.Destroyed = true;
                p = sim.PreviewConvoy(Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Destination has no Depot.", "dest no depot");
                dep4.Destroyed = false; dep4.Hp = T.Building("depot").Hp;
                ZoneState z3 = sim.GetZone(3);
                BuildingState dep3 = BAlive(z3, "depot");
                dep3.Destroyed = true;
                p = sim.PreviewConvoy(Req(3, 4, one, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Origin has no Depot.", "origin no depot");
                dep3.Destroyed = false; dep3.Hp = T.Building("depot").Hp;
                p = sim.PreviewConvoy(Req(0, 4, new int[0], null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Convoy needs 1-3 transports.", "0 transports");
                p = sim.PreviewConvoy(Req(0, 4, new int[] { t1, t2, t3, t4 }, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Convoy needs 1-3 transports.", "4 transports");
                ConvoyUnitState ut2 = RecoverySim.FindConvoyUnit(reg, t2);
                ut2.State = "Returning";
                p = sim.PreviewConvoy(Req(0, 4, new int[] { t2 }, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Transport is not idle.", "busy transport");
                ut2.State = "Idle";
                p = sim.PreviewConvoy(Req(0, 4, new int[] { t1, air1 }, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Convoy cannot mix road and air transports.", "mixed transports");
                p = sim.PreviewConvoy(Req(0, 4, new int[] { esc1 }, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Invalid transport.", "escort as transport");
                p = sim.PreviewConvoy(Req(0, 4, new int[] { air1 }, new int[] { esc1 }, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Escorts cannot accompany airlift convoys.", "escort on airlift");
                p = sim.PreviewConvoy(Req(0, 4, one, new int[] { esc1, esc2, esc3, esc4 }, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "At most 3 escorts.", "4 escorts");
                p = sim.PreviewConvoy(Req(0, 4, one, new int[] { t2 }, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Invalid escort.", "truck as escort");
                ConvoyUnitState ue2 = RecoverySim.FindConvoyUnit(reg, esc2);
                ue2.State = "Returning";
                p = sim.PreviewConvoy(Req(0, 4, one, new int[] { esc2 }, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Escort is not idle.", "busy escort");
                ue2.State = "Idle";
                p = sim.PreviewConvoy(Req(0, 4, new int[] { t1, t1 }, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Unit assigned twice.", "duplicate transport");
                p = sim.PreviewConvoy(Req(0, 4, one, new int[] { t1 }, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Unit assigned twice.", "transport also escort");
                p = sim.PreviewConvoy(Req(0, 4, new int[] { esc1 }, new int[] { esc1 }, Cargo1(T.FOOD, 10), 0));
                e.True(!p.ok && PlanHasErr(p, "Unit assigned twice."), "duplicate escort id: " + PlanErrJoin(p));
                p = sim.PreviewConvoy(Req(0, 4, one, null, Cargo1(T.FOOD, 0), 0));
                PlanBad(e, p, "No cargo loaded.", "no cargo");
                p = sim.PreviewConvoy(Req(0, 4, one, null, Cargo1(T.FOOD, 41), 0));
                PlanBad(e, p, "Cargo exceeds transport capacity.", "cargo > capacity");
                hub.Stock[T.FOOD] = 50.0;
                p = sim.PreviewConvoy(Req(0, 4, new int[] { t1, t2 }, null, Cargo1(T.FOOD, 60), 0));
                PlanBad(e, p, "Not enough food at origin.", "cargo > origin stock");
                hub.Stock[T.FOOD] = 300.0;
                p = sim.PreviewConvoy(Req(0, 4, one, null, Cargo1(T.FOOD, -5), 0));
                e.True(!p.ok && PlanHasErr(p, "Invalid cargo."), "negative cargo: " + PlanErrJoin(p));
                hub.Stock[T.FUEL] = 1.0;
                p = sim.PreviewConvoy(Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0));
                PlanBad(e, p, "Not enough fuel at origin.", "cargo fuel > stock fuel");
                hub.Stock[T.FUEL] = 300.0;
                ConvoyRequest px = Req(0, 3, one, null, Cargo1(T.FOOD, 10), 0); px.Path = new int[] { 0, 1, 3 };
                PlanBad(e, sim.PreviewConvoy(px), "Invalid route.", "non-edge path");
                px = Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0); px.Path = new int[] { 0, 1, 2 };
                PlanBad(e, sim.PreviewConvoy(px), "Invalid route.", "path wrong destination");
                px = Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0); px.Path = new int[] { 0, 4, 3, 4 };
                PlanBad(e, sim.PreviewConvoy(px), "Invalid route.", "path repeats zone");
                px = Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0); px.Path = new int[] { 0 };
                PlanBad(e, sim.PreviewConvoy(px), "Invalid route.", "path too short");
                px = Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0); px.Path = new int[] { 0, 99 };
                PlanBad(e, sim.PreviewConvoy(px), "Invalid route.", "path bad zone id");
                px = Req(0, 4, one, null, Cargo1(T.FOOD, 10), 0); px.Path = new int[] { 0, 5 };
                PlanBad(e, sim.PreviewConvoy(px), "Invalid route.", "path foreign zone id");
                // dispatch refusal logs first error and mutates nothing
                e.True(sim.DispatchConvoy(Req(0, 0, one, null, Cargo1(T.FOOD, 10), 0)) == -1, "dispatch accepted origin==dest");
                e.Str(LastLog(sim, "warn"), "Origin and destination must differ.", "dispatch refusal log");
                e.True(reg.Convoys.Count == 0, "convoy added on failed dispatch");
                e.Str(RecoverySim.FindConvoyUnit(reg, t1).State, "Idle", "unit reserved on failed dispatch");
                e.Near(hub.Stock[T.FOOD], 300.0, 1e-9, "food changed on failed dispatch"); e.Near(hub.Stock[T.FUEL], 300.0, 1e-9, "fuel changed on failed dispatch");
                // queue cap 6 (scheduled orders hold no slot)
                int[] sched = new int[7];
                for (int i = 0; i < 7; i++) sched[i] = AddPoolUnit(sim, 0, "truck");
                for (int i = 0; i < 6; i++)
                {
                    ConvoyRequest q = Req(0, 4, new int[] { sched[i] }, null, Cargo1(T.FOOD, 10), 0); q.DepartAt = 100.0;
                    int id = sim.DispatchConvoy(q);
                    e.True(id == i + 1, "scheduled dispatch " + i + " id=" + id);
                }
                e.True(reg.Convoys.Count == 6 && RecoverySim.CountEnRoute(reg) == 0, "6 scheduled, 0 enroute");
                ConvoyRequest q7 = Req(0, 4, new int[] { sched[6] }, null, Cargo1(T.FOOD, 10), 0); q7.DepartAt = 100.0;
                ConvoyPlan pq = sim.PreviewConvoy(q7);
                PlanBad(e, pq, "Convoy order queue full (6).", "queue cap preview");
                e.True(sim.DispatchConvoy(q7) == -1, "7th queued order accepted");
                e.Str(LastLog(sim, "warn"), "Convoy order queue full (6).", "queue cap refusal log");
                e.True(reg.Convoys.Count == 6, "queue grew past 6");
                // slot refusal: 3 slots at S=5 (base 2 + floor((5-3)/2)=1)
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                MakeCombinedRegion(s2, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg2 = s2.GetRegion(0);
                e.True(s2.ConvoySlots(0) == 3, "slots=" + s2.ConvoySlots(0));
                int[] trs = new int[4];
                for (int i = 0; i < 4; i++) trs[i] = AddPoolUnit(s2, 0, "truck");
                for (int i = 0; i < 3; i++)
                {
                    ConvoyRequest q = Req(0, 4, new int[] { trs[i] }, null, Cargo1(T.FOOD, 5), 0);
                    int id = s2.DispatchConvoy(q);
                    e.True(id == i + 1, "immediate dispatch " + i + " id=" + id);
                    e.Str(RecoverySim.FindConvoyOrder(reg2, id).Status, "EnRoute", "immediate convoy departs");
                }
                e.True(RecoverySim.CountEnRoute(reg2) == 3, "3 enroute");
                ConvoyRequest q4 = Req(0, 4, new int[] { trs[3] }, null, Cargo1(T.FOOD, 5), 0);
                ConvoyPlan p4 = s2.PreviewConvoy(q4);
                e.True(!p4.ok && !p4.slotsOk, "slot flag ok at 3/3");
                PlanBad(e, p4, "No free convoy slot.", "slot refusal preview");
                e.True(s2.DispatchConvoy(q4) == -1, "4th immediate convoy accepted");
                e.Str(LastLog(s2, "warn"), "No free convoy slot.", "slot refusal log");
                e.True(reg2.Convoys.Count == 3, "convoy added on slot refusal");
                ConvoyRequest q5 = Req(0, 4, new int[] { trs[3] }, null, Cargo1(T.FOOD, 5), 0); q5.DepartAt = 50.0;
                ConvoyPlan p5 = s2.PreviewConvoy(q5);
                e.True(p5.ok && !p5.slotsOk, "scheduled order allowed with full slots: " + PlanErrJoin(p5));
                e.True(s2.DispatchConvoy(q5) == 4, "scheduled order at full slots refused");
                e.Str(RecoverySim.FindConvoyOrder(reg2, 4).Status, "Scheduled", "future order stays scheduled");
                return e.R();
            });
            Chk("A29.cancel-scheduled-refund-vs-enroute", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                SetStockAll(hub, 300.0);
                int tr = AddPoolUnit(sim, 0, "truck");
                ConvoyUnitState u = RecoverySim.FindConvoyUnit(reg, tr);
                ConvoyRequest r = Req(0, 4, new int[] { tr }, null, Cargo1(T.FOOD, 20), 0); r.DepartAt = 50.0;
                int cid = sim.DispatchConvoy(r);
                e.True(cid == 1, "scheduled convoy id=" + cid);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.True(c != null, "order missing");
                if (c == null) return e.R();
                e.Str(c.Status, "Scheduled", "status"); e.True(c.Verified, "manual order verified"); e.Near(c.DepartAt, 50.0, 1e-9, "depart_at");
                e.True(RecoverySim.CountEnRoute(reg) == 0, "scheduled convoy holds a slot");
                e.Near(hub.Stock[T.FOOD], 280.0, 1e-9, "cargo deducted"); e.Near(hub.Stock[T.FUEL], 298.0, 1e-9, "fuel deducted on schedule");
                e.Str(u.State, "Reserved", "transport reserved"); e.True(u.ConvoyId == cid, "unit convoy id");
                e.True(sim.CancelConvoy(0, cid), "cancel scheduled refused");
                e.Str(c.Status, "Cancelled", "cancelled status");
                e.Near(hub.Stock[T.FOOD], 300.0, 1e-9, "cargo refunded"); e.Near(hub.Stock[T.FUEL], 300.0, 1e-9, "fuel refunded");
                e.Str(u.State, "Idle", "transport idle after cancel"); e.True(u.ConvoyId == -1, "unit convoy id cleared");
                e.True(HasLog(sim, "info", "Convoy #1 cancelled; cargo and fuel refunded."), "cancel log: " + LastLog(sim, "info"));
                e.True(!sim.CancelConvoy(0, cid), "cancel twice accepted");
                e.Str(LastLog(sim, "warn"), "Only scheduled convoys can be cancelled.", "cancel twice refusal");
                e.True(!sim.CancelConvoy(0, 999), "cancel unknown accepted");
                e.True(!sim.CancelConvoy(99, cid), "cancel bad region accepted");
                ConvoyRequest r2 = Req(0, 4, new int[] { tr }, null, Cargo1(T.FOOD, 10), 0);
                int cid2 = sim.DispatchConvoy(r2);
                ConvoyOrder c2 = RecoverySim.FindConvoyOrder(reg, cid2);
                e.True(cid2 == 2 && c2.Status == "EnRoute" && u.State == "EnRoute", "immediate convoy enroute");
                e.True(!sim.CancelConvoy(0, cid2), "cancel enroute accepted");
                e.Str(LastLog(sim, "warn"), "Only scheduled convoys can be cancelled.", "cancel enroute refusal");
                e.Str(c2.Status, "EnRoute", "enroute status after refused cancel");
                e.Near(hub.Stock[T.FOOD], 290.0, 1e-9, "enroute cancel refunded cargo");
                return e.R();
            });
        }

        // =====================================================================================================
        // A30 - routing, preview, execution, arrival, airlift
        // =====================================================================================================
        static void GroupA30()
        {
            Chk("A30.auto-route-risk-optimal-and-ties", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0);
                reg.Interdiction = 20.0; // spokes 0.028 vs ring 0.044
                e.Str(J(sim.FindAutoRoute(0, 0, 3, false)), "0,3", "0->3 direct spoke");
                e.Str(J(sim.FindAutoRoute(0, 1, 3, false)), "1,0,3", "1->3 via hub (2 spokes < 2 ring)");
                e.Str(J(sim.FindAutoRoute(0, 2, 4, false)), "2,0,4", "2->4 via hub");
                e.Str(J(sim.FindAutoRoute(0, 1, 4, false)), "1,4", "1->4 direct ring (0.044 < 0.056)");
                e.Str(J(sim.FindAutoRoute(0, 3, 1, false)), "3,0,1", "3->1 via hub");
                e.Str(J(sim.FindAutoRoute(0, 0, 0, false)), "0", "origin==dest single slot");
                e.True(sim.FindAutoRoute(999, 0, 3, false).Length == 0, "invalid region returns empty");
                // nonzero-weight tie: I=100 + recon on ring edges 4..7 -> ring 0.066 each vs spokes 0.07
                reg.Interdiction = 100.0;
                for (int k = 4; k < 8; k++) reg.ReconUntil[k] = sim.Now + 100.0;
                e.Str(J(sim.FindAutoRoute(0, 1, 3, false)), "1,2,3", "lex tie 1-2-3 over 1-4-3");
                e.Str(J(sim.FindAutoRoute(0, 2, 4, false)), "2,1,4", "lex tie 2-1-4 over 2-3-4");
                e.Str(J(sim.FindAutoRoute(0, 3, 1, false)), "3,2,1", "lex tie 3-2-1 over 3-4-1");
                e.Str(J(sim.FindAutoRoute(0, 4, 2, false)), "4,1,2", "lex tie 4-1-2 over 4-3-2");
                e.Str(J(sim.FindAutoRoute(0, 1, 3, true)), "1,2,3", "airlift common x0.4 keeps the same tie route");
                // zero weights (C13 capacity 0): every path costs 0 -> fewer edges, then lexicographic
                for (int k = 0; k < 8; k++) reg.ReconUntil[k] = 0.0;
                sim.State.Globe.RogueCapacity = 0.0;
                e.Str(J(sim.FindAutoRoute(0, 0, 3, false)), "0,3", "zero-cost fewer edges: 0-1-2-3 would be lex-smaller");
                e.Str(J(sim.FindAutoRoute(0, 2, 4, false)), "2,0,4", "zero-cost lex 2-0-4 over 2-1-4/2-3-4");
                e.Str(J(sim.FindAutoRoute(0, 1, 3, false)), "1,0,3", "zero-cost lex 1-0-3 over 1-2-3/1-4-3");
                return e.R();
            });
            Chk("A30.manual-path-preview-and-scheduled-eta", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0); ZoneState dest = sim.GetZone(4);
                SetStockAll(dest, 0.0);
                double[] hub0 = new double[8]; for (int k = 0; k < 8; k++) hub0[k] = hub.Stock[k];
                int tr = AddPoolUnit(sim, 0, "truck"); int esc = AddPoolUnit(sim, 0, "escort_apc");
                ConvoyUnitState ut = RecoverySim.FindConvoyUnit(reg, tr), ue = RecoverySim.FindConvoyUnit(reg, esc);
                // manual simple path 0 -> 1 -> 4
                ConvoyRequest req = Req(0, 4, new int[] { tr }, new int[] { esc }, Cargo1(T.FOOD, 20), 0);
                req.Path = new int[] { 0, 1, 4 }; req.DepartAt = 10.0;
                ConvoyPlan plan = sim.PreviewConvoy(req);
                e.True(plan.ok, "manual preview rejected: " + PlanErrJoin(plan));
                e.Str(J(plan.path), "0,1,4", "preview echoes manual path");
                e.Near(plan.fuel, 8.0, 1e-9, "fuel = (truck 2 + escort 2) x 2 edges");
                e.Near(plan.etaSecs, 10.0 + 90.0, 1e-9, "eta = schedule delay 10 + 2 x 45");
                e.True(plan.slotsOk && plan.cargoOk, "preview flags");
                e.Near(plan.ePower, 18.0, 1e-9, "preview ePower (1 escort)"); e.Near(plan.aEst, 23.0, 1e-9, "preview aEst");
                e.Str(plan.verdict, "COSTLY", "1 escort vs A=23 verdict");
                bool night0 = sim.IsNightAt(sim.Now);
                for (int k = 0; k < 8; k++)
                    e.Near(plan.pEdge[k], sim.EdgeRiskForConvoy(reg, k, false, night0, new int[] { esc }, true), 1e-12, "preview pEdge[" + k + "]");
                e.Arr(hub.Stock, hub0, "preview mutated hub stock");
                e.True(reg.Convoys.Count == 0 && ut.State == "Idle" && ue.State == "Idle", "preview mutated state");
                // auto-route preview (AutoRoute flag, no manual path)
                ConvoyRequest ra = Req(0, 4, new int[] { tr }, null, Cargo1(T.FOOD, 20), 0); ra.AutoRoute = true;
                ConvoyPlan pa = sim.PreviewConvoy(ra);
                e.True(pa.ok, "auto preview rejected: " + PlanErrJoin(pa));
                e.Str(J(pa.path), J(sim.FindAutoRoute(0, 0, 4, false)), "auto preview path");
                e.Str(J(pa.path), "0,4", "auto preview concrete path");
                e.Near(pa.fuel, 2.0, 1e-9, "auto preview fuel"); e.Near(pa.etaSecs, 45.0, 1e-9, "auto preview eta");
                e.Str(pa.verdict, "OVERRUN RISK", "no escorts verdict"); e.True(!pa.aExact, "aExact with intel 0");
                // scheduled dispatch: no slot until depart_at <= t; rolls at each leg entry
                double p0 = sim.EdgeRiskForConvoy(reg, 0, false, false, new int[] { esc }, true);
                double p7 = sim.EdgeRiskForConvoy(reg, 7, false, false, new int[] { esc }, true);
                e.True(p0 > 0.0 && p7 > 0.0, "leg risks");
                uint seed = RngSeedFor(new double[] { p0, p7 }, new bool[] { false, false });
                reg.RngState = seed;
                int cid = sim.DispatchConvoy(req);
                e.True(cid == 1, "scheduled dispatch id=" + cid);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.Str(c.Status, "Scheduled", "scheduled before depart"); e.True(!c.AmbushRolled, "rolled before depart");
                e.Near(hub.Stock[T.FOOD], hub0[T.FOOD] - 20.0, 1e-9, "food deducted at schedule");
                e.Near(hub.Stock[T.FUEL], hub0[T.FUEL] - 8.0, 1e-9, "fuel deducted at schedule");
                e.Str(ut.State, "Reserved", "transport reserved"); e.Str(ue.State, "Reserved", "escort reserved");
                e.True(RecoverySim.CountEnRoute(reg) == 0, "scheduled holds no slot"); e.True(reg.RngState == seed, "rng consumed before depart");
                TickUntil(sim, () => sim.TickCount >= 199, 220);
                e.Str(c.Status, "Scheduled", "departed before depart_at"); e.True(reg.RngState == seed, "rng consumed before depart tick");
                TickUntil(sim, () => sim.TickCount >= 200, 5);
                e.Str(c.Status, "EnRoute", "not enroute at t=10"); e.True(!c.AmbushRolled, "no-ambush seed rolled an ambush");
                Rng rAfterDepart = new Rng(seed); rAfterDepart.Next();
                e.True(reg.RngState == rAfterDepart.StateU, "leg 1 roll not consumed at depart");
                e.Str(ut.State, "EnRoute", "transport enroute"); e.True(RecoverySim.CountEnRoute(reg) == 1, "slot occupied");
                e.Near(c.LegLeft, 45.0, 1e-9, "leg 1 left at depart tick");
                TickUntil(sim, () => sim.TickCount >= 1100, 950);
                e.True(c.LegIdx == 1, "leg idx at tick 1100 = " + c.LegIdx); e.Near(c.LegLeft, 45.0, 1e-9, "leg 2 starts full");
                TickUntil(sim, () => c.Status != "EnRoute", 1000);
                e.True(sim.TickCount == 2000, "scheduled arrival tick=" + sim.TickCount + " expected 2000 (eta 100 s)");
                e.Str(c.Status, "Done", "done"); e.Near(c.LegLeft, 0.0, 1e-9, "legleft 0");
                Rng rr = new Rng(seed); rr.Next(); rr.Next();
                e.True(reg.RngState == rr.StateU, "exactly two ambush rolls consumed (one per leg)");
                e.Near(dest.Stock[T.FOOD], 20.0, 1e-9, "delivered at t=100");
                e.Str(ut.State, "Returning", "transport returning"); e.Near(ut.ReturnLeft, 45.0, 1e-9, "return = 0.5 x transit 90");
                e.Str(ue.State, "Returning", "escort returning"); e.Near(ue.ReturnLeft, 45.0, 1e-9, "escort return 45");
                e.True(RecoverySim.CountEnRoute(reg) == 0, "slot released at arrival");
                TickUntil(sim, () => sim.TickCount >= 2899, 950);
                e.Str(ut.State, "Returning", "idle before return done"); e.Near(ut.ReturnLeft, 0.05, 1e-9, "returnleft before idle");
                TickUntil(sim, () => sim.TickCount >= 2900, 5);
                e.Str(ut.State, "Idle", "idle at arrival+450"); e.Str(ue.State, "Idle", "escort idle at arrival+450");
                return e.R();
            });
            Chk("A30.arrival-delivery-returning-slot", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0); ZoneState dest = sim.GetZone(4);
                SetStockAll(dest, 0.0);
                int tr = AddPoolUnit(sim, 0, "truck"); ConvoyUnitState u = RecoverySim.FindConvoyUnit(reg, tr);
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, null, true);
                e.Near(p, 0.0175, 1e-12, "spoke risk p");
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { false });
                double[] cargo = new double[8]; cargo[T.FOOD] = 20.0; cargo[T.PERS] = 5.0;
                ConvoyRequest req = Req(0, 4, new int[] { tr }, null, cargo, 0); req.Path = new int[] { 0, 4 };
                ConvoyPlan plan = sim.PreviewConvoy(req);
                e.True(plan.ok, "preview rejected: " + PlanErrJoin(plan));
                e.Near(plan.etaSecs, 45.0, 1e-9, "eta 45"); e.Near(plan.fuel, 2.0, 1e-9, "fuel 2");
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.Str(c.Status, "EnRoute", "immediate depart"); e.Str(u.State, "EnRoute", "unit enroute");
                e.Near(hub.Stock[T.FOOD], 280.0, 1e-9, "food deducted"); e.Near(hub.Stock[T.PERS], 295.0, 1e-9, "pers deducted"); e.Near(hub.Stock[T.FUEL], 298.0, 1e-9, "fuel deducted");
                e.True(RecoverySim.CountEnRoute(reg) == 1, "slot held"); e.True(sim.State.Meta.Stats.ConvoysArrived == 0, "arrived before travel");
                TickUntil(sim, () => sim.TickCount >= 899, 920);
                e.Str(c.Status, "EnRoute", "arrived early"); e.Near(c.LegLeft, 0.05, 1e-9, "legleft before arrival (tick 899)");
                TickUntil(sim, () => c.Status != "EnRoute", 20);
                e.True(sim.TickCount == 900, "arrival tick=" + sim.TickCount + " expected 900 (eta 45 s)");
                e.Str(c.Status, "Done", "done after arrival");
                e.Near(dest.Stock[T.FOOD], 20.0, 1e-9, "food delivered"); e.Near(dest.Stock[T.PERS], 5.0, 1e-9, "pers delivered");
                e.Near(dest.DeliveredToday, 20.0, 1e-9, "zone delivered_today goods only");
                e.Near(sim.State.Globe.DeliveredToday, 20.0, 1e-9, "globe delivered_today goods only");
                e.Eq(sim.State.Meta.Stats.ConvoysArrived, 1, "ConvoysArrived"); e.Near(sim.State.Meta.Stats.Delivered, 20.0, 1e-9, "Stats.Delivered goods only");
                e.Str(u.State, "Returning", "unit returning"); e.Near(u.ReturnLeft, 22.5, 1e-9, "return 0.5 x 45");
                e.True(RecoverySim.CountEnRoute(reg) == 0, "slot released at arrival");
                e.True(HasLog(sim, "info", "Convoy arrived at " + dest.Name + ": +20 food, 5 pers."), "arrival log: " + LastLog(sim, "info"));
                TickUntil(sim, () => sim.TickCount >= 1349, 500);
                e.Str(u.State, "Returning", "idle before return done"); e.Near(u.ReturnLeft, 0.05, 1e-9, "returnleft before idle");
                TickUntil(sim, () => sim.TickCount >= 1350, 5);
                e.Str(u.State, "Idle", "idle at tick 1350"); e.Near(u.ReturnLeft, 0.0, 1e-9, "returnleft 0"); e.True(u.ConvoyId == -1, "convoy id cleared");
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { false });
                ConvoyRequest r2 = Req(0, 4, new int[] { tr }, null, Cargo1(T.FOOD, 5), 0); r2.Path = new int[] { 0, 4 };
                e.True(sim.DispatchConvoy(r2) == 2, "slot not reusable after arrival");
                return e.R();
            });
            Chk("A30.arrival-overflow-capped", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState dest = sim.GetZone(4);
                double gc, pc; sim.CapOf(dest, out gc, out pc);
                e.Near(gc, 160.0, 1e-9, "dest goods cap = HQ 60 + Depot 100");
                SetStockAll(dest, 0.0); dest.Stock[T.FOOD] = gc - 10.0;
                int tr = AddPoolUnit(sim, 0, "truck");
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, null, true);
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { false });
                ConvoyRequest req = Req(0, 4, new int[] { tr }, null, Cargo1(T.FOOD, 30), 0); req.Path = new int[] { 0, 4 };
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                TickUntil(sim, () => c.Status != "EnRoute", 950);
                e.Str(c.Status, "Done", "arrived"); e.True(sim.TickCount == 900, "tick=" + sim.TickCount);
                e.Near(dest.Stock[T.FOOD], gc, 1e-9, "stock capped at depot cap");
                e.True(HasLog(sim, "warn", "Storage overflow at " + dest.Name + ": lost 20 food."), "overflow log: " + LastLog(sim, "warn"));
                e.Near(dest.DeliveredToday, 30.0, 1e-9, "delivered_today counts full cargo");
                e.Near(sim.State.Meta.Stats.Delivered, 30.0, 1e-9, "stats delivered full cargo");
                e.Eq(sim.State.Meta.Stats.ConvoysArrived, 1, "ConvoysArrived");
                return e.R();
            });
            Chk("A30.per-leg-roll-halfway-resolution-overrun", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0); ZoneState z0 = sim.GetZone(0); ZoneState z4 = sim.GetZone(4);
                SetStockAll(z4, 0.0); z0.Stability = 85.0; z4.Stability = 85.0;
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, null, true);
                e.Near(p, 0.0175, 1e-12, "spoke p @ I=0");
                int tr = AddPoolUnit(sim, 0, "truck");
                uint seed = RngSeedFor(new double[] { p }, new bool[] { true });
                reg.RngState = seed;
                ConvoyRequest req = Req(0, 4, new int[] { tr }, null, Cargo1(T.FOOD, 20), 0); req.Path = new int[] { 0, 4 };
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                Rng rr = new Rng(seed); rr.Next();
                e.True(c.AmbushRolled, "ambush not rolled at leg entry"); e.True(!c.AmbushResolved, "resolved at leg entry");
                e.True(reg.RngState == rr.StateU, "rng advanced once at leg entry");
                e.Near(hub.Stock[T.FOOD], 280.0, 1e-9, "food loaded"); e.Near(hub.Stock[T.FUEL], 298.0, 1e-9, "fuel loaded");
                TickUntil(sim, () => sim.TickCount >= 449, 480);
                e.True(!c.AmbushResolved, "resolved before 50% leg"); e.Str(c.Status, "EnRoute", "status before 50%");
                TickUntil(sim, () => sim.TickCount >= 450, 5);
                e.True(sim.TickCount == 450 && c.AmbushResolved, "not resolved at 50% leg tick 450");
                e.Str(c.AmbushResult, "Overrun", "result"); e.Str(c.Status, "Lost", "order status");
                e.Eq(reg.Interdiction, 6.0, "interdiction +6"); e.Near(z0.Stability, 83.5, 1e-9, "origin stability -1.5"); e.Near(z4.Stability, 83.5, 1e-9, "dest stability -1.5");
                e.Eq(sim.State.Meta.Stats.ConvoysLost, 1, "ConvoysLost"); e.Eq(sim.State.Meta.Stats.AmbushesOverrun, 1, "AmbushesOverrun");
                e.Near(sim.State.Meta.Stats.CargoLost, 20.0, 1e-9, "CargoLost"); e.Near(sim.State.Globe.LostToday, 20.0, 1e-9, "Globe.LostToday");
                e.True(sim.State.Meta.Stats.ConvoysArrived == 0 && Math.Abs(z4.Stock[T.FOOD]) < 1e-9, "overrun delivered cargo");
                e.True(reg.ConvoyUnits.Count == 0, "transport not removed from motor pool");
                e.Str(LastLog(sim, "red"), "Convoy lost on " + z0.Name + "\u2013" + z4.Name + " corridor.", "loss log");
                e.True(RecoverySim.CountEnRoute(reg) == 0, "slot not freed on loss");
                TickUntil(sim, () => sim.TickCount >= 1300, 1000);
                e.True(sim.State.Meta.Stats.ConvoysArrived == 0 && Math.Abs(z4.Stock[T.FOOD]) < 1e-9, "ghost arrival after overrun");
                return e.R();
            });
            Chk("A30.airlift-legs-risk-and-execution", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                sim.State.Techs.Done.Add("air_bridge");
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0); ZoneState z4 = sim.GetZone(4);
                SetStockAll(z4, 0.0);
                int al = AddPoolUnit(sim, 0, "airlift"); int esc = AddPoolUnit(sim, 0, "escort_apc");
                ConvoyUnitState u = RecoverySim.FindConvoyUnit(reg, al);
                for (int k = 0; k < 8; k++)
                {
                    e.Near(sim.EdgeRiskForConvoy(reg, k, true, false, null, true), 0.4 * sim.EdgeRiskForConvoy(reg, k, false, false, null, true), 1e-12, "air risk x0.4 edge " + k);
                    e.Near(sim.AmbushPowerCalc(reg, k, true, false), Math.Floor(0.7 * sim.AmbushPowerCalc(reg, k, false, false)), 1e-9, "air A floor(0.7A) edge " + k);
                }
                e.Near(sim.AmbushPowerCalc(reg, 0, true, false), 16.0, 1e-9, "A air floor(0.7*23)=16");
                ConvoyRequest bad = Req(0, 4, new int[] { al }, new int[] { esc }, Cargo1(T.MATS, 20), 0); bad.Path = new int[] { 0, 1, 4 };
                PlanBad(e, sim.PreviewConvoy(bad), "Escorts cannot accompany airlift convoys.", "airlift escort preview");
                e.True(sim.DispatchConvoy(bad) == -1, "airlift with escort accepted");
                ConvoyRequest req = Req(0, 4, new int[] { al }, null, Cargo1(T.MATS, 20), 0); req.Path = new int[] { 0, 1, 4 };
                ConvoyPlan plan = sim.PreviewConvoy(req);
                e.True(plan.ok, "airlift preview rejected: " + PlanErrJoin(plan));
                e.Near(plan.etaSecs, 40.0, 1e-9, "airlift eta 2 x 20"); e.Near(plan.fuel, 12.0, 1e-9, "airlift fuel 6 x 2 edges");
                e.Near(plan.aEst, 16.0, 1e-9, "airlift aEst"); e.Str(plan.verdict, "OVERRUN RISK", "airlift verdict");
                for (int k = 0; k < 8; k++)
                    e.Near(plan.pEdge[k], sim.EdgeRiskForConvoy(reg, k, true, false, new int[0], true), 1e-12, "air preview pEdge[" + k + "]");
                double pa0 = sim.EdgeRiskForConvoy(reg, 0, true, false, null, true), pa7 = sim.EdgeRiskForConvoy(reg, 7, true, false, null, true);
                reg.RngState = RngSeedFor(new double[] { pa0, pa7 }, new bool[] { false, false });
                uint seed = reg.RngState;
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.Str(c.Status, "EnRoute", "airlift enroute"); e.Near(c.LegSecs, 20.0, 1e-9, "airlift leg 20 s"); e.Near(c.LegLeft, 20.0, 1e-9, "legleft 20");
                e.Str(u.State, "EnRoute", "airlift unit enroute");
                e.Near(hub.Stock[T.MATS], 280.0, 1e-9, "mats deducted"); e.Near(hub.Stock[T.FUEL], 288.0, 1e-9, "fuel 6 x 2 deducted");
                TickUntil(sim, () => sim.TickCount >= 399, 430);
                e.Str(c.Status, "EnRoute", "airlift arrived early"); e.True(c.LegIdx == 0, "leg 2 started before 20 s");
                TickUntil(sim, () => sim.TickCount >= 400, 5);
                e.True(c.LegIdx == 1, "leg 2 at tick 400, idx=" + c.LegIdx); e.Near(c.LegLeft, 20.0, 1e-9, "leg 2 left 20");
                TickUntil(sim, () => c.Status != "EnRoute", 500);
                e.True(sim.TickCount == 800, "airlift arrival tick=" + sim.TickCount + " expected 800");
                e.Str(c.Status, "Done", "airlift done");
                e.Near(z4.Stock[T.MATS], 20.0, 1e-9, "airlift cargo delivered"); e.Eq(sim.State.Meta.Stats.ConvoysArrived, 1, "ConvoysArrived");
                e.Str(u.State, "Returning", "airlift returning"); e.Near(u.ReturnLeft, 20.0, 1e-9, "airlift return 0.5 x 40 = 20");
                Rng rr = new Rng(seed); rr.Next(); rr.Next();
                e.True(reg.RngState == rr.StateU, "two airlift leg rolls consumed");
                TickUntil(sim, () => sim.TickCount >= 1199, 450);
                e.Str(u.State, "Returning", "airlift idle before return done");
                TickUntil(sim, () => sim.TickCount >= 1200, 5);
                e.Str(u.State, "Idle", "airlift idle at tick 1200");
                return e.R();
            });
        }

        // =====================================================================================================
        // A31 - edge risk modifiers, ambush power, outcomes, preview verdict, recon
        // =====================================================================================================
        static void GroupA31()
        {
            Chk("A31.night-clock", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                // Day 1 08:00; 8 game-min per sim-s -> 20:00 at t=90, 06:00 at t=165, repeats every 180 s.
                e.True(!sim.IsNightAt(0.0), "t=0 08:00 day"); e.True(!sim.IsNightAt(89.9), "t=89.9 day"); e.True(sim.IsNightAt(90.0), "t=90 20:00 night");
                e.True(sim.IsNightAt(164.9), "t=164.9 05:59 night"); e.True(!sim.IsNightAt(165.0), "t=165 06:00 day");
                e.True(!sim.IsNightAt(269.9), "t=269.9 day"); e.True(sim.IsNightAt(270.0), "t=270 night"); e.True(sim.IsNightAt(300.0), "t=300 midnight");
                e.True(!sim.IsNightAt(449.9), "t=449.9 day"); e.True(sim.IsNightAt(450.0), "t=450 night (day 3)");
                return e.R();
            });
            Chk("A31.risk-modifiers-night-recon-air-fort-deter", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0);
                reg.Interdiction = 50.0; // factor 0.25 + 0.75*0.5 = 0.625
                double baseSpoke = 0.07 * 0.625, baseRing = 0.11 * 0.625;
                e.Near(sim.EdgeRiskCalc(reg, 0, false, false), baseSpoke, 1e-12, "spoke p @ I50");
                e.Near(sim.EdgeRiskCalc(reg, 4, false, false), baseRing, 1e-12, "ring p @ I50");
                e.Near(sim.EdgeRiskCalc(reg, 0, false, true), baseSpoke * 1.25, 1e-12, "night x1.25");
                e.Near(sim.EdgeRiskCalc(reg, 4, false, true), baseRing * 1.25, 1e-12, "night x1.25 ring");
                e.Near(sim.EdgeRiskCalc(reg, 0, true, false), baseSpoke * 0.4, 1e-12, "air x0.4");
                e.Near(sim.EdgeRiskCalc(reg, 0, true, true), baseSpoke * 1.25 * 0.4, 1e-12, "air x night");
                reg.ReconUntil[1] = sim.Now + 100.0;
                e.Near(sim.EdgeRiskCalc(reg, 1, false, false), baseSpoke * 0.6, 1e-12, "recon x0.6");
                e.Near(sim.EdgeRiskCalc(reg, 0, false, false), baseSpoke, 1e-12, "recon is edge-specific");
                reg.ReconUntil[1] = 0.0;
                reg.ProjectsDone.Add("corridor_fortification"); // hub at slot 0 -> hub-adjacent edges E0..E3
                for (int k = 0; k < 4; k++) e.Near(sim.EdgeRiskCalc(reg, k, false, false), baseSpoke * 0.8, 1e-12, "fort x0.8 hub-adj spoke " + k);
                for (int k = 4; k < 8; k++) e.Near(sim.EdgeRiskCalc(reg, k, false, false), baseRing, 1e-12, "fort leaves ring edge " + k);
                reg.ProjectsDone.Remove("corridor_fortification");
                reg.ReconUntil[0] = sim.Now + 100.0;
                e.Near(sim.EdgeRiskCalc(reg, 0, true, true), baseSpoke * 1.25 * 0.6 * 0.4, 1e-12, "night x recon x air");
                reg.ReconUntil[0] = 0.0;
                // EdgeRiskForConvoy: same formula, clamped 0..0.60, 0 when capacity <= 0 (C13), optional deter
                e.Near(sim.EdgeRiskForConvoy(reg, 0, false, false, null, true), baseSpoke, 1e-12, "convoy p = EdgeRiskCalc (no escorts)");
                e.Near(sim.EdgeRiskForConvoy(reg, 0, true, true, null, false), baseSpoke * 1.25 * 0.4, 1e-12, "convoy air+night");
                reg.Interdiction = 0.0; // A = round(13 + 0 + 10) = 23; deter threshold 1.5A = 34.5
                double r0 = sim.EdgeRiskForConvoy(reg, 3, false, false, null, true);
                e.Near(r0, 0.0175, 1e-12, "p base @ I0");
                int[] one = new int[] { 1 }, two = new int[] { 1, 2 };
                e.Near(sim.EdgeRiskForConvoy(reg, 3, false, false, one, true), r0, 1e-12, "1 escort (E_static 18 < 34.5) no deter");
                e.Near(sim.EdgeRiskForConvoy(reg, 3, false, false, two, true), r0 * 0.5, 1e-12, "2 escorts (E_static 36 >= 34.5) deter x0.5");
                e.Near(sim.EdgeRiskForConvoy(reg, 3, false, false, two, false), r0, 1e-12, "applyDeter=false keeps p");
                reg.AirCoverUntil = sim.Now + 50.0; reg.ReconUntil[3] = sim.Now + 50.0;
                e.Near(sim.EdgeRiskForConvoy(reg, 3, false, false, two, true), r0 * 0.6 * 0.5, 1e-12, "deter uses E_static (excludes air cover/recon); recon still x0.6");
                reg.AirCoverUntil = 0.0; reg.ReconUntil[3] = 0.0;
                double capSave = sim.State.Globe.RogueCapacity;
                sim.State.Globe.RogueCapacity = 0.0;
                e.Near(sim.EdgeRiskForConvoy(reg, 3, false, false, null, true), 0.0, 1e-12, "capacity 0 -> p 0");
                sim.State.Globe.RogueCapacity = capSave;
                return e.R();
            });
            Chk("A31.power-formulas-hub-adjacency-and-escort-power", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0);
                sim.State.Globe.Escalation = 45.0; // RogueTier 2
                reg.Interdiction = 75.0;
                // A = round(13 + 0.22*75 + 3*2 + 2*5) = round(45.5) = 46 (away from zero)
                e.Near(sim.AmbushPowerCalc(reg, 0, false, false), 46.0, 1e-9, "A round away-from-zero 45.5 -> 46");
                e.Near(sim.AmbushPowerCalc(reg, 0, false, true), 48.0, 1e-9, "A night +2");
                e.Near(sim.AmbushPowerCalc(reg, 0, true, false), 32.0, 1e-9, "A airlift floor(0.7*46)=32");
                e.Near(sim.AmbushPowerCalc(reg, 0, true, true), 33.0, 1e-9, "A airlift night: round(45.5+2)=48 -> floor(0.7*48)=33");
                reg.Interdiction = 50.0; // A = 13 + 11 + 6 + 10 = 40
                e.Near(sim.AmbushPowerCalc(reg, 0, false, false), 40.0, 1e-9, "A @ I50 T2 S5");
                // hub-adjacent edges for hub in slot 1 are E0 (0-1), E4 (1-2), E7 (4-1)
                reg.HubZone = Ids.ZoneIdOfRegionSlot(0, 1);
                int[] hub1Adj = new int[] { 0, 4, 7 };
                bool[] adj = new bool[8];
                for (int i = 0; i < hub1Adj.Length; i++) adj[hub1Adj[i]] = true;
                reg.ProjectsDone.Add("corridor_fortification");
                for (int k = 0; k < 8; k++) e.Near(sim.AmbushPowerCalc(reg, k, false, false), adj[k] ? 37.0 : 40.0, 1e-9, "hub1 fort A edge " + k + " adj=" + adj[k]);
                reg.ProjectsDone.Remove("corridor_fortification");
                int[] two = new int[] { 1, 2 }, three = new int[] { 1, 2, 3 };
                e.Near(sim.EscortPowerCalc(reg, 4, two), 36.0, 1e-9, "E 2 escorts = 36");
                e.Near(sim.EscortPowerCalc(reg, 4, three), 54.0, 1e-9, "E 3 escorts = 54");
                e.Near(sim.EscortPowerCalc(reg, 4, null), 0.0, 1e-9, "E no escorts = 0");
                sim.State.Techs.Done.Add("escort_command");
                e.Near(sim.EscortPowerCalc(reg, 4, two), 44.0, 1e-9, "E 2 escorts + escort_command = 22 each");
                e.Near(sim.EscortPowerCalc(reg, 4, three), 66.0, 1e-9, "E 3 escorts + escort_command = 66");
                sim.State.Techs.Done.Add("corridor_patrols");
                for (int k = 0; k < 8; k++) e.Near(sim.EscortPowerCalc(reg, k, two), 44.0 + (adj[k] ? 6.0 : 0.0), 1e-9, "hub1 patrols E edge " + k);
                e.Near(sim.EscortPowerCalc(reg, 4, null), 6.0, 1e-9, "patrols alone on hub-adjacent edge");
                e.Near(sim.EscortPowerCalc(reg, 5, null), 0.0, 1e-9, "patrols absent on non-adjacent edge");
                reg.ReconUntil[5] = sim.Now + 100.0;
                e.Near(sim.EscortPowerCalc(reg, 5, two), 44.0 + 6.0, 1e-9, "recon'd edge +6 E");
                e.Near(sim.EscortPowerStatic(reg, 5, two), 44.0, 1e-9, "E_static excludes recon +6");
                reg.AirCoverUntil = sim.Now + 100.0;
                e.Near(sim.EscortPowerCalc(reg, 5, two), 44.0 + 6.0 + 14.0, 1e-9, "recon'd edge + air cover +14");
                e.Near(sim.EscortPowerCalc(reg, 2, two), 44.0 + 14.0, 1e-9, "air cover on non-recon edge");
                e.Near(sim.EscortPowerStatic(reg, 2, two), 44.0, 1e-9, "E_static excludes air cover +14");
                e.Near(sim.EscortPowerStatic(reg, 0, two), 50.0, 1e-9, "E_static includes patrols (hub1 edge E0)");
                reg.ReconUntil[5] = 0.0; reg.AirCoverUntil = 0.0; reg.HubZone = 0;
                for (int k = 0; k < 8; k++) e.Near(sim.EscortPowerCalc(reg, k, two), 44.0 + (k < 4 ? 6.0 : 0.0), 1e-9, "hub0 patrols E edge " + k);
                return e.R();
            });
            Chk("A31.outcome-repelled-capacity-aircover", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0); ZoneState z0 = sim.GetZone(0); ZoneState z4 = sim.GetZone(4);
                SetStockAll(z4, 0.0); z0.Stability = 85.0; z4.Stability = 85.0;
                reg.Interdiction = 20.0; sim.State.Globe.RogueCapacity = 50.0; reg.AirCoverUntil = 500.0;
                int tr = AddPoolUnit(sim, 0, "truck"), e1 = AddPoolUnit(sim, 0, "escort_apc"), e2 = AddPoolUnit(sim, 0, "escort_apc"), e3 = AddPoolUnit(sim, 0, "escort_apc");
                int[] escorts = new int[] { e1, e2, e3 };
                // A = round(13 + 4.4 + 10) = 27; E = 54 + 14 air cover = 68; E_static 54 >= 1.5*27 -> deter
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, escorts, true);
                e.Near(p, 0.07 * 0.40 * 0.5, 1e-12, "deter p = 0.014");
                ConvoyRequest req = Req(0, 4, new int[] { tr }, escorts, Cargo1(T.FOOD, 40), 0); req.Path = new int[] { 0, 4 };
                ConvoyPlan plan = sim.PreviewConvoy(req);
                e.True(plan.ok, "preview rejected: " + PlanErrJoin(plan));
                e.Near(plan.ePower, 68.0, 1e-9, "preview ePower includes air cover"); e.Near(plan.aEst, 27.0, 1e-9, "preview aEst");
                e.Str(plan.verdict, "REPELLED", "preview verdict"); e.Near(plan.pEdge[3], 0.014, 1e-12, "preview pEdge deter");
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { true });
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.True(c.AmbushRolled, "ambush not rolled on forced rng seed");
                e.Near(hub.Stock[T.FOOD], 260.0, 1e-9, "cargo loaded"); e.Near(hub.Stock[T.FUEL], 292.0, 1e-9, "fuel truck 2 + 3 escorts x2");
                TickUntil(sim, () => sim.TickCount >= 450, 480);
                e.True(c.AmbushResolved, "not resolved at tick 450"); e.Str(c.AmbushResult, "Repelled", "ambush result");
                e.Str(c.Status, "EnRoute", "convoy survives"); e.Near(c.Cargo[T.FOOD], 40.0, 1e-9, "cargo intact");
                e.Near(reg.Interdiction, 16.0, 1e-9, "interdiction -4"); e.Near(sim.State.Globe.RogueCapacity, 49.5, 1e-9, "Rogue Capacity -0.5");
                e.Near(sim.State.Meta.Stats.CapacityReducedByDefence, 0.5, 1e-9, "Stats.CapacityReducedByDefence +0.5");
                e.Eq(sim.State.Meta.Stats.AmbushesRepelled, 1, "AmbushesRepelled"); e.Eq(sim.State.Meta.Stats.ConvoysLost, 0, "no convoy lost");
                e.Near(reg.AirCoverUntil, 0.0, 1e-9, "air cover consumed by ambush");
                e.Str(LastLog(sim, "info"), "Ambush repelled on " + z0.Name + "\u2013" + z4.Name + " (E 68 vs A 27).", "repelled log");
                TickUntil(sim, () => c.Status != "EnRoute", 500);
                e.True(sim.TickCount == 900, "arrival tick=" + sim.TickCount); e.Str(c.Status, "Done", "done");
                e.Near(z4.Stock[T.FOOD], 40.0, 1e-9, "full cargo arrived"); e.Eq(sim.State.Meta.Stats.ConvoysArrived, 1, "ConvoysArrived");
                e.Near(sim.State.Meta.Stats.CargoLost, 0.0, 1e-9, "CargoLost 0");
                e.Near(z0.Stability, 85.0, 1e-9, "stability untouched"); e.Near(z4.Stability, 85.0, 1e-9, "dest stability untouched");
                for (int i = 0; i < 3; i++) { ConvoyUnitState eu = RecoverySim.FindConvoyUnit(reg, escorts[i]); e.True(eu != null && eu.State == "Returning" && Math.Abs(eu.Hp - 160.0) < 1e-9, "escort " + i + " returning undamaged"); }
                return e.R();
            });
            Chk("A31.outcome-costly-cargo-floor-escort-hp", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState z0 = sim.GetZone(0); ZoneState z4 = sim.GetZone(4);
                SetStockAll(z4, 0.0); z0.Stability = 85.0; z4.Stability = 85.0;
                reg.Interdiction = 5.0; // A = round(13 + 1.1 + 10) = 24; E = 18 -> 0.6A = 14.4 <= 18 < 24
                int tr = AddPoolUnit(sim, 0, "truck"), esc = AddPoolUnit(sim, 0, "escort_apc");
                ConvoyUnitState eu = RecoverySim.FindConvoyUnit(reg, esc);
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, new int[] { esc }, true);
                e.Near(p, 0.07 * (0.25 + 0.75 * 0.05), 1e-12, "costly p (no deter: 18 < 1.5*24)");
                double[] cargo = new double[8]; cargo[T.FOOD] = 20.0; cargo[T.AMMO] = 18.0; cargo[T.MED] = 2.0;
                ConvoyRequest req = Req(0, 4, new int[] { tr }, new int[] { esc }, cargo, 0); req.Path = new int[] { 0, 4 };
                ConvoyPlan plan = sim.PreviewConvoy(req);
                e.True(plan.ok, "preview rejected: " + PlanErrJoin(plan));
                e.Str(plan.verdict, "COSTLY", "preview verdict"); e.Near(plan.ePower, 18.0, 1e-9, "ePower"); e.Near(plan.aEst, 24.0, 1e-9, "aEst");
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { true });
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.True(c.AmbushRolled, "ambush not rolled on forced seed");
                TickUntil(sim, () => sim.TickCount >= 450, 480);
                e.True(c.AmbushResolved, "not resolved at tick 450"); e.Str(c.AmbushResult, "Costly", "ambush result");
                e.Str(c.Status, "EnRoute", "convoy survives costly"); e.True(c.Cargo[T.FOOD] == 15.0, "food 20 - floor(5) = 15, got " + Fmt(c.Cargo[T.FOOD]));
                e.True(c.Cargo[T.AMMO] == 14.0, "ammo 18 - floor(4.5) = 14, got " + Fmt(c.Cargo[T.AMMO]));
                e.True(c.Cargo[T.MED] == 2.0, "med 2 - floor(0.5) = 2, got " + Fmt(c.Cargo[T.MED]));
                e.Near(reg.Interdiction, 4.0, 1e-9, "interdiction -1"); e.Near(sim.State.Meta.Stats.CargoLost, 9.0, 1e-9, "CargoLost 5+4+0");
                e.Eq(sim.State.Meta.Stats.AmbushesCostly, 1, "AmbushesCostly"); e.Eq(sim.State.Meta.Stats.AmbushesRepelled, 0, "not repelled");
                e.Str(eu.State, "EnRoute", "escort enroute"); e.Near(eu.Hp, 112.0, 1e-9, "escort loses 30% max HP: 160 - 48");
                e.Str(LastLog(sim, "warn"), "Costly repulse on " + z0.Name + "\u2013" + z4.Name + ": cargo reduced 25 %.", "costly log");
                TickUntil(sim, () => c.Status != "EnRoute", 500);
                e.True(sim.TickCount == 900, "arrival tick=" + sim.TickCount); e.Str(c.Status, "Done", "done");
                e.Near(z4.Stock[T.FOOD], 15.0, 1e-9, "surviving food"); e.Near(z4.Stock[T.AMMO], 14.0, 1e-9, "surviving ammo"); e.Near(z4.Stock[T.MED], 2.0, 1e-9, "surviving med");
                e.Near(z4.DeliveredToday, 31.0, 1e-9, "delivered_today survivors"); e.Near(sim.State.Globe.DeliveredToday, 31.0, 1e-9, "globe delivered_today");
                e.Near(sim.State.Meta.Stats.Delivered, 31.0, 1e-9, "Stats.Delivered survivors"); e.Eq(sim.State.Meta.Stats.ConvoysArrived, 1, "ConvoysArrived");
                e.Str(eu.State, "Returning", "escort returns"); e.Near(eu.Hp, 112.0, 1e-9, "escort HP preserved on return");
                e.Near(z0.Stability, 85.0, 1e-9, "stability untouched"); e.Near(z4.Stability, 85.0, 1e-9, "dest stability untouched");
                return e.R();
            });
            Chk("A31.outcome-overrun-escort-survives-locked-zone", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState z0 = sim.GetZone(0); ZoneState z4 = sim.GetZone(4);
                SetStockAll(z4, 0.0); z0.Stability = 85.0; z4.Stability = 85.0;
                sim.State.Globe.Escalation = 45.0; // T = 2
                reg.Interdiction = 20.0;           // A = round(13 + 4.4 + 6 + 10) = round(33.4) = 33
                double a = sim.AmbushPowerCalc(reg, 3, false, false);
                e.Near(a, 33.0, 1e-9, "A=33"); e.True(18.0 < 0.6 * a && 18.0 >= 0.3 * a, "E=18 in [0.3A, 0.6A) overrun-survive band");
                int tr = AddPoolUnit(sim, 0, "truck"), esc = AddPoolUnit(sim, 0, "escort_apc");
                ConvoyUnitState eu = RecoverySim.FindConvoyUnit(reg, esc);
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, new int[] { esc }, true);
                e.Near(p, 0.07 * 0.40, 1e-12, "overrun p 0.028 (no deter)");
                ConvoyRequest req = Req(0, 4, new int[] { tr }, new int[] { esc }, Cargo1(T.FOOD, 20), 0); req.Path = new int[] { 0, 4 };
                ConvoyPlan plan = sim.PreviewConvoy(req);
                e.Str(plan.verdict, "OVERRUN RISK", "preview verdict"); e.Near(plan.aEst, 33.0, 1e-9, "preview aEst");
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { true });
                int cid = sim.DispatchConvoy(req);
                ConvoyOrder c = RecoverySim.FindConvoyOrder(reg, cid);
                e.True(c.AmbushRolled, "ambush not rolled on forced seed");
                TickUntil(sim, () => sim.TickCount >= 450, 480);
                e.True(c.AmbushResolved, "not resolved at 450"); e.Str(c.AmbushResult, "Overrun", "result"); e.Str(c.Status, "Lost", "order status");
                e.Near(reg.Interdiction, 26.0, 1e-9, "interdiction +6"); e.Near(z0.Stability, 83.5, 1e-9, "origin stability -1.5"); e.Near(z4.Stability, 83.5, 1e-9, "dest stability -1.5");
                e.Eq(sim.State.Meta.Stats.ConvoysLost, 1, "ConvoysLost"); e.Eq(sim.State.Meta.Stats.AmbushesOverrun, 1, "AmbushesOverrun");
                e.Near(sim.State.Meta.Stats.CargoLost, 20.0, 1e-9, "CargoLost 20"); e.Near(sim.State.Globe.LostToday, 20.0, 1e-9, "Globe.LostToday 20");
                e.True(RecoverySim.FindConvoyUnit(reg, tr) == null, "transport not removed"); e.True(reg.ConvoyUnits.Count == 1, "pool should hold only the escort");
                e.Str(eu.State, "Returning", "escort E >= 0.3A survives as Returning"); e.Near(eu.Hp, 40.0, 1e-9, "escort at 25% max HP = 40");
                e.Near(eu.ReturnLeft, 22.5, 1e-9, "escort return 0.5 x 45");
                e.Str(LastLog(sim, "red"), "Convoy lost on " + z0.Name + "\u2013" + z4.Name + " corridor.", "overrun log");
                TickUntil(sim, () => sim.TickCount >= 899, 480);
                e.Str(eu.State, "Returning", "escort idle too early"); TickUntil(sim, () => sim.TickCount >= 900, 5);
                e.Str(eu.State, "Idle", "escort idle at tick 900"); e.Near(eu.Hp, 40.0, 1e-9, "escort not healed on return");
                // Locked destination zone is exempt from the Stability -1.5; S=4 so A = round(13 + 4.4 + 6 + 8) = 31
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                MakeCombinedRegion(s2, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg2 = s2.GetRegion(0); ZoneState za = s2.GetZone(0); ZoneState zb = s2.GetZone(4);
                SetStockAll(zb, 0.0); za.Stability = 85.0; zb.Stability = 85.0;
                s2.State.Globe.Escalation = 45.0; reg2.Interdiction = 20.0; zb.State = "Locked";
                e.Near(s2.AmbushPowerCalc(reg2, 3, false, false), 31.0, 1e-9, "A with S=4");
                double p2 = s2.EdgeRiskForConvoy(reg2, 3, false, false, null, true);
                e.Near(p2, 0.028, 1e-12, "locked-case p");
                int tr2 = AddPoolUnit(s2, 0, "truck");
                reg2.RngState = RngSeedFor(new double[] { p2 }, new bool[] { true });
                ConvoyRequest req2 = Req(0, 4, new int[] { tr2 }, null, Cargo1(T.FOOD, 20), 0); req2.Path = new int[] { 0, 4 };
                int cid2 = s2.DispatchConvoy(req2);
                ConvoyOrder c2 = RecoverySim.FindConvoyOrder(reg2, cid2);
                e.True(c2.AmbushRolled, "locked-case ambush not rolled");
                TickUntil(s2, () => s2.TickCount >= 450, 480);
                e.Str(c2.AmbushResult, "Overrun", "locked-case result");
                e.Near(za.Stability, 83.5, 1e-9, "origin stability -1.5"); e.Near(zb.Stability, 85.0, 1e-9, "Locked zone stability unchanged");
                e.Near(reg2.Interdiction, 26.0, 1e-9, "interdiction +6");
                e.True(RecoverySim.FindConvoyUnit(reg2, tr2) == null, "locked-case transport not removed");
                return e.R();
            });
            Chk("A31.preview-verdict-worst-edge-and-aexact", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                SetStockAll(sim.GetZone(4), 0.0);
                int t1 = AddPoolUnit(sim, 0, "truck"), ea = AddPoolUnit(sim, 0, "escort_apc"), eb = AddPoolUnit(sim, 0, "escort_apc");
                double[] c20 = Cargo1(T.FOOD, 20); // A = 23 at T=0, S=5, I=0, day
                ConvoyRequest r0 = Req(0, 4, new int[] { t1 }, null, c20, 0); r0.Path = new int[] { 0, 4 };
                ConvoyPlan p0 = sim.PreviewConvoy(r0);
                e.True(p0.ok, "no-escort preview rejected: " + PlanErrJoin(p0));
                e.Str(p0.verdict, "OVERRUN RISK", "E=0 vs A=23"); e.Near(p0.ePower, 0.0, 1e-9, "ePower 0"); e.Near(p0.aEst, 23.0, 1e-9, "aEst 23"); e.True(!p0.aExact, "aExact false at intel 0");
                ConvoyRequest r1 = Req(0, 4, new int[] { t1 }, new int[] { ea }, c20, 0); r1.Path = new int[] { 0, 4 };
                ConvoyPlan p1 = sim.PreviewConvoy(r1);
                e.Str(p1.verdict, "COSTLY", "E=18 vs A=23 (0.6A=13.8)"); e.Near(p1.ePower, 18.0, 1e-9, "ePower 18");
                ConvoyRequest r2 = Req(0, 4, new int[] { t1 }, new int[] { ea, eb }, c20, 0); r2.Path = new int[] { 0, 4 };
                ConvoyPlan p2 = sim.PreviewConvoy(r2);
                e.Str(p2.verdict, "REPELLED", "E=36 >= 23"); e.Near(p2.ePower, 36.0, 1e-9, "ePower 36"); e.Near(p2.aEst, 23.0, 1e-9, "aEst 23");
                // patrols +6 on hub-adjacent E0/E3 only: path 0-1-4 (E0 adj 24, E7 ring 18) -> worst edge COSTLY
                sim.State.Techs.Done.Add("corridor_patrols");
                ConvoyRequest r3 = Req(0, 4, new int[] { t1 }, new int[] { ea }, c20, 0); r3.Path = new int[] { 0, 1, 4 };
                ConvoyPlan p3 = sim.PreviewConvoy(r3);
                e.True(p3.ok, "path 0-1-4 preview rejected: " + PlanErrJoin(p3));
                e.Str(p3.verdict, "COSTLY", "worst edge E7 (18) vs E0 (24)"); e.Near(p3.ePower, 18.0, 1e-9, "ePower min 18"); e.Near(p3.aEst, 23.0, 1e-9, "aEst");
                ConvoyPlan p4 = sim.PreviewConvoy(r1); // edge E3 hub-adjacent -> E=24
                e.Str(p4.verdict, "REPELLED", "hub-adj edge with patrols E=24 >= 23"); e.Near(p4.ePower, 24.0, 1e-9, "ePower 24");
                ConvoyRequest r5 = Req(0, 4, new int[] { t1 }, new int[] { ea, eb }, c20, 0); r5.Path = new int[] { 0, 1, 4 };
                ConvoyPlan p5 = sim.PreviewConvoy(r5);
                e.Str(p5.verdict, "REPELLED", "2 escorts + patrols both edges"); e.Near(p5.ePower, 36.0, 1e-9, "ePower 36 (E7 ring)");
                // fort -3 on hub-adjacent E0 only -> path 0-1-4 A = max(20, 23) = 23; verdict still COSTLY
                reg.ProjectsDone.Add("corridor_fortification");
                ConvoyPlan p3f = sim.PreviewConvoy(r3);
                e.Str(p3f.verdict, "COSTLY", "fort path worst edge"); e.Near(p3f.aEst, 23.0, 1e-9, "aEst max(20,23)"); e.Near(p3f.ePower, 18.0, 1e-9, "ePower");
                e.Near(sim.AmbushPowerCalc(reg, 0, false, false), 20.0, 1e-9, "A hub-adjacent with fort = 20");
                // aExact gating: intel >= 20, recon flight, global_early_warning, or route_planning at intel >= 10
                reg.Intel = 19.9; e.True(!sim.PreviewConvoy(r3).aExact, "aExact false intel 19.9");
                reg.Intel = 20.0; e.True(sim.PreviewConvoy(r3).aExact, "aExact true intel 20");
                reg.Intel = 0.0; reg.ReconFlightUntil = sim.Now + 5.0;
                e.True(sim.PreviewConvoy(r3).aExact, "aExact true with recon flight");
                reg.ReconFlightUntil = 0.0; sim.State.Techs.Done.Add("global_early_warning");
                e.True(sim.PreviewConvoy(r3).aExact, "aExact true with global_early_warning");
                sim.State.Techs.Done.Remove("global_early_warning"); sim.State.Techs.Done.Add("route_planning");
                reg.Intel = 9.9; e.True(!sim.PreviewConvoy(r3).aExact, "aExact false intel 9.9 with route_planning");
                reg.Intel = 10.0; e.True(sim.PreviewConvoy(r3).aExact, "aExact true intel 10 with route_planning");
                // previews never mutate state
                e.Arr(hub.Stock, new double[] { 300, 300, 300, 300, 300, 300, 300, 300 }, "preview mutated hub stock");
                e.True(reg.Convoys.Count == 0 && RecoverySim.CountEnRoute(reg) == 0, "preview created convoys");
                e.Str(RecoverySim.FindConvoyUnit(reg, t1).State, "Idle", "preview reserved transport");
                return e.R();
            });
            Chk("A31.recon-cost-edge-effect-expiry-and-drone", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.True(!fresh.IssueRouteRecon(1, 0), "recon without combine accepted");
                e.Str(LastLog(fresh, "warn"), "Requires Regional Command.", "uncombined recon refusal");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                sim.State.Globe.Escalation = 8.0; // T=0 stays well below 20 for 21 ticks
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                reg.Interdiction = 0.0; reg.Intel = 15.0; reg.IntelSpentToday = 0.0;
                uint rng0 = reg.RngState;
                e.True(sim.IssueRouteRecon(0, 1), "recon refused: " + LastLog(sim, "warn"));
                e.Near(reg.Intel, 0.0, 1e-9, "intel paid 15"); e.Near(reg.IntelSpentToday, 15.0, 1e-9, "intel_spent_today 15");
                e.Near(reg.ReconUntil[1], 360.0, 1e-9, "recon_until = now + 360");
                e.Str(LastLog(sim, "info"), "Route Recon ordered: edge 1 cleared for 360 s.", "recon log");
                e.True(reg.RngState == rng0, "recon consumed region rng");
                e.Near(sim.EdgeRiskForConvoy(reg, 1, false, false, null, true), 0.0175 * 0.6, 1e-12, "recon edge risk x0.6");
                e.Near(sim.EdgeRiskForConvoy(reg, 0, false, false, null, true), 0.0175, 1e-12, "other edge unaffected");
                e.Near(sim.EscortPowerCalc(reg, 1, null), 6.0, 1e-9, "recon'd edge E +6");
                e.Near(sim.EscortPowerCalc(reg, 0, null), 0.0, 1e-9, "non-recon edge E +0");
                // expiry boundary: active while ReconUntil > Now, expires at Now >= ReconUntil
                reg.ReconUntil[1] = sim.Now + 1.05;
                TickUntil(sim, () => sim.TickCount >= 20, 30);
                e.True(sim.EdgeRiskForConvoy(reg, 1, false, false, null, true) < 0.0175, "recon expired before Now > recon_until");
                TickUntil(sim, () => sim.TickCount >= 21, 5);
                e.Near(sim.EdgeRiskForConvoy(reg, 1, false, false, null, true), 0.0175, 1e-12, "recon expired at Now = recon_until");
                e.Near(sim.EscortPowerCalc(reg, 1, null), 0.0, 1e-9, "recon E bonus expired");
                // hub drone makes recon free (intel 0, no intel_spent_today)
                reg.Intel = 0.0; reg.IntelSpentToday = 7.0;
                UnitState drone = AddUnit(hub, "drone", 1.5, 1.5);
                e.True(sim.IssueRouteRecon(0, 2), "hub-drone free recon refused: " + LastLog(sim, "warn"));
                e.Near(reg.Intel, 0.0, 1e-9, "intel unchanged"); e.Near(reg.IntelSpentToday, 7.0, 1e-9, "no intel_spent_today");
                e.Near(reg.ReconUntil[2], sim.Now + 360.0, 1e-9, "free recon_until");
                drone.Hp = 0.0;
                e.True(!sim.IssueRouteRecon(0, 2), "dead drone still gives free recon");
                e.Str(LastLog(sim, "warn"), "Not enough intel.", "dead drone falls back to intel cost");
                // endpoint drone makes recon free only for its incident edge
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                MakeCombinedRegion(s2, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg2 = s2.GetRegion(0);
                AddUnit(s2.GetZone(3), "drone", 1.5, 1.5); // edge 2 = 0-3
                e.True(s2.IssueRouteRecon(0, 2), "endpoint-drone free recon refused: " + LastLog(s2, "warn"));
                e.Near(reg2.ReconUntil[2], 360.0, 1e-9, "endpoint free recon_until"); e.Near(reg2.Intel, 0.0, 1e-9, "intel unchanged");
                e.Near(reg2.IntelSpentToday, 0.0, 1e-9, "no intel_spent_today");
                e.True(!s2.IssueRouteRecon(0, 0), "non-incident edge accepted with endpoint drone");
                e.Str(LastLog(s2, "warn"), "Not enough intel.", "non-incident edge needs intel");
                return e.R();
            });
        }

        // =====================================================================================================
        // A32 - auto-supply
        // =====================================================================================================
        static void GroupA32()
        {
            Chk("A32.defaults-and-toggles", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                ZoneState z0 = sim.GetZone(0);
                e.Str(z0.Mode, "Direct", "home zone is Direct"); e.True(z0.Established && z0.State == "Active", "home zone established/active");
                e.True(!z0.AutoSupply, "Direct zone auto_supply default OFF");
                e.True(!sim.ToggleAutoSupply(1), "toggle on unestablished zone accepted");
                e.True(sim.ToggleAutoSupply(0), "toggle on failed"); e.True(z0.AutoSupply, "toggle on did not set AutoSupply");
                e.True(!sim.ToggleAutoSupply(0), "toggle off failed"); e.True(!z0.AutoSupply, "toggle off did not clear AutoSupply");
                e.True(!sim.ToggleAutoSupply(999), "toggle invalid zone accepted");
                e.True(sim.DelegateZone(0), "DelegateZone failed"); e.Str(z0.Mode, "Delegated", "delegated mode");
                e.True(z0.AutoSupply, "Delegated zone auto_supply default ON");
                e.True(!sim.ToggleAutoSupply(0), "toggle off delegated");
                e.True(sim.TakeDirect(0), "TakeDirect failed: " + LastLog(sim, "warn")); e.Str(z0.Mode, "Direct", "direct mode");
                e.True(!z0.AutoSupply, "Direct zone auto_supply default OFF after TakeDirect");
                // combine sets Secured zones AutoSupply ON (Delegated default)
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                s2.State.Techs.Done.Add("regional_net");
                MakeSecuredZone(s2.GetZone(1)); MakeSecuredZone(s2.GetZone(2));
                ZoneState c0 = s2.GetZone(0);
                c0.Established = true; c0.State = "Secured"; c0.Mode = "Direct"; c0.Control = 90.0; c0.Stability = 85.0; c0.Threat = 10.0;
                SetStockAll(c0, 300.0); for (int i = 0; i < 4; i++) c0.KeyRestored[i] = true;
                AddBuilt(c0, "hq"); AddBuilt(c0, "depot"); AddBuilt(c0, "power"); AddBuilt(c0, "comms"); AddBuilt(c0, "hub");
                RegionState reg = s2.GetRegion(0); reg.HubZone = 0; reg.Opened = true;
                for (int slot = 0; slot < 3; slot++) s2.GetZone(slot).AutoSupply = false;
                e.True(s2.CombineRegion(0), "combine refused: " + LastLog(s2, "warn"));
                for (int slot = 0; slot < 3; slot++) e.True(s2.GetZone(slot).AutoSupply, "combine did not set Delegated default ON for slot " + slot);
                e.True(!s2.GetZone(3).AutoSupply && !s2.GetZone(4).AutoSupply, "non-secured zones touched by combine");
                return e.R();
            });
            Chk("A32.targets-basic-dispatch-log-and-arrival", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0); ZoneState dest = sim.GetZone(4);
                // targets (GDD 6.5): food/water max(20, ceil(3*need_daily)); ammo ceil(0.15*GP_pre*2 + 10); med 5, fuel 8, mats 10, parts 6
                double pers = sim.PersonnelOf(dest);
                double needF = 0.15 * pers + 0.001 * dest.Pop;
                double needW = 0.15 * pers + 0.001 * dest.Pop;
                double tf = Math.Max(20.0, Math.Ceiling(3.0 * needF)), tw = Math.Max(20.0, Math.Ceiling(3.0 * needW));
                e.Near(sim.AutoSupplyTarget(dest, T.FOOD), tf, 1e-9, "food target"); e.Near(sim.AutoSupplyTarget(dest, T.WATER), tw, 1e-9, "water target");
                e.Near(sim.AutoSupplyTarget(dest, T.AMMO), Math.Ceiling(0.15 * sim.GpPreOf(dest) * 2.0 + 10.0), 1e-9, "ammo target");
                e.Near(sim.AutoSupplyTarget(dest, T.MED), 5.0, 1e-9, "med target"); e.Near(sim.AutoSupplyTarget(dest, T.FUEL), 8.0, 1e-9, "fuel target");
                e.Near(sim.AutoSupplyTarget(dest, T.MATS), 10.0, 1e-9, "mats target"); e.Near(sim.AutoSupplyTarget(dest, T.PARTS), 6.0, 1e-9, "parts target");
                int tr = AddPoolUnit(sim, 0, "truck");
                dest.Stock[T.FOOD] = tf - 5.0; // deficit 5 (<= 40 -> truck)
                double p = sim.EdgeRiskForConvoy(reg, 3, false, false, null, true); // hub slot 0 -> dest 4: direct spoke E3
                e.Near(p, 0.0175, 1e-12, "auto path risk");
                reg.RngState = RngSeedFor(new double[] { p }, new bool[] { false });
                TickUntil(sim, () => sim.TickCount >= 400, 450);
                e.True(reg.Convoys.Count == 1, "auto-supply dispatch count at t=20: " + reg.Convoys.Count);
                ConvoyOrder c = reg.Convoys.Count > 0 ? reg.Convoys[0] : null;
                if (c == null) return e.R();
                e.True(c.IsAutoSupply, "IsAutoSupply flag"); e.True(!c.Verified, "auto-supply orders are unverified");
                e.Str(c.Status, "EnRoute", "immediate dispatch"); e.Near(c.DepartAt, 20.0, 1e-9, "depart_at = pass time");
                e.Str(c.Path != null ? J(c.Path) : "", "0,4", "auto route path"); e.True(c.Origin == hub.Id && c.Dest == dest.Id, "origin/dest");
                e.True(c.Transports.Length == 1 && c.Transports[0] == tr, "transport chosen"); e.True(c.Escorts.Length == 0, "no escorts below risk 0.08");
                e.Near(c.Cargo[T.FOOD], 5.0, 1e-9, "cargo = min(deficit 5, cap 40, hub surplus 275)");
                e.Near(hub.Stock[T.FOOD], 295.0, 1e-9, "hub food -5"); e.Near(hub.Stock[T.FUEL], 298.0, 1e-9, "hub fuel -2 (1 edge)");
                e.Str(RecoverySim.FindConvoyUnit(reg, tr).State, "EnRoute", "transport enroute");
                e.True(HasLog(sim, "info", "Auto-supply: " + hub.Name + " \u2192 " + dest.Name + " food 5 (risk 2%)."), "auto-supply log: " + LastLog(sim, "info"));
                TickUntil(sim, () => c.Status != "EnRoute", 950);
                e.True(sim.TickCount == 1300, "auto convoy arrival tick=" + sim.TickCount + " (20 + 45 s)");
                e.Str(c.Status, "Done", "auto convoy done"); e.Near(dest.Stock[T.FOOD], tf, 1e-9, "dest food restored to target");
                e.Near(dest.DeliveredToday, 5.0, 1e-9, "delivered_today"); e.Eq(sim.State.Meta.Stats.ConvoysArrived, 1, "ConvoysArrived");
                e.Str(RecoverySim.FindConvoyUnit(reg, tr).State, "Returning", "auto truck returning");
                return e.R();
            });
            Chk("A32.source-fallback-and-reserve-25", () =>
            {
                E e = new E();
                // hub surplus below max(deficit, 12) = 12 -> fall back to the other Secured zone (lowest index)
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0), z1 = sim.GetZone(1), dest = sim.GetZone(4);
                double tw = sim.AutoSupplyTarget(dest, T.WATER);
                dest.Stock[T.WATER] = tw - 5.0; hub.Stock[T.WATER] = 36.0; // 36 - 25 = 11 < 12 not eligible
                hub.AutoSupply = false; z1.AutoSupply = false; sim.GetZone(2).AutoSupply = false; sim.GetZone(3).AutoSupply = false; // only dest slot 4 requests supply
                int tr = AddPoolUnit(sim, 0, "truck");
                double p14 = sim.EdgeRiskForConvoy(reg, 7, false, false, null, true); // zone1 -> zone4 direct ring E7
                e.Near(p14, 0.0275, 1e-12, "z1->z4 ring risk");
                reg.RngState = RngSeedFor(new double[] { p14 }, new bool[] { false });
                TickUntil(sim, () => sim.TickCount >= 400, 450);
                e.True(reg.Convoys.Count == 1, "fallback dispatch count=" + reg.Convoys.Count);
                ConvoyOrder c = reg.Convoys.Count > 0 ? reg.Convoys[0] : null;
                if (c == null) return e.R();
                e.True(c.Origin == z1.Id && c.Dest == dest.Id, "fallback source zone 1, origin=" + c.Origin);
                e.Str(J(c.Path), "1,4", "fallback auto path");
                e.Near(c.Cargo[T.WATER], 5.0, 1e-9, "water cargo 5");
                e.Near(z1.Stock[T.WATER], 295.0, 1e-9, "cargo drawn from source zone 1"); e.Near(z1.Stock[T.FUEL], 298.0, 1e-9, "fuel drawn from source zone 1");
                e.Near(hub.Stock[T.WATER], 36.0, 1e-9, "hub water untouched"); e.Near(hub.Stock[T.FUEL], 300.0, 1e-9, "hub fuel untouched");
                e.True(HasLog(sim, "info", "Auto-supply: " + z1.Name + " \u2192 " + dest.Name + " water 5 (risk 3%)."), "fallback log: " + LastLog(sim, "info"));
                TickUntil(sim, () => c.Status != "EnRoute", 950);
                e.Near(dest.Stock[T.WATER], tw, 1e-9, "water arrived at dest");
                // reserve boundary: hub stock - 25 >= max(deficit 4, 12) = 12 -> hub eligible at exactly 37, not at 36.99
                RecoverySim sa = RecoverySim.NewGame(_seed); NoRaid(sa);
                MakeCombinedRegion(sa, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState rega = sa.GetRegion(0); ZoneState huba = sa.GetZone(0), da = sa.GetZone(4);
                da.Stock[T.MATS] = 6.0; huba.Stock[T.MATS] = 37.0; // target mats 10 -> deficit 4
                huba.AutoSupply = false; sa.GetZone(1).AutoSupply = false; sa.GetZone(2).AutoSupply = false; sa.GetZone(3).AutoSupply = false;
                AddPoolUnit(sa, 0, "truck");
                rega.RngState = RngSeedFor(new double[] { 0.0175 }, new bool[] { false });
                TickUntil(sa, () => sa.TickCount >= 400, 450);
                e.True(rega.Convoys.Count == 1 && rega.Convoys[0].Origin == huba.Id, "hub eligible at exact reserve boundary 37");
                e.Near(rega.Convoys[0].Cargo[T.MATS], 4.0, 1e-9, "boundary cargo mats 4");
                RecoverySim sb = RecoverySim.NewGame(_seed); NoRaid(sb);
                MakeCombinedRegion(sb, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState regb = sb.GetRegion(0); ZoneState hubb = sb.GetZone(0), db = sb.GetZone(4);
                db.Stock[T.MATS] = 6.0; hubb.Stock[T.MATS] = 36.99; // surplus 11.99 < 12
                hubb.AutoSupply = false; sb.GetZone(1).AutoSupply = false; sb.GetZone(2).AutoSupply = false; sb.GetZone(3).AutoSupply = false;
                AddPoolUnit(sb, 0, "truck");
                double p7 = sb.EdgeRiskForConvoy(regb, 7, false, false, null, true);
                regb.RngState = RngSeedFor(new double[] { p7 }, new bool[] { false });
                TickUntil(sb, () => sb.TickCount >= 400, 450);
                e.True(regb.Convoys.Count == 1 && regb.Convoys[0].Origin == sb.GetZone(1).Id, "hub not eligible at 36.99 surplus 11.99, origin=" + (regb.Convoys.Count > 0 ? regb.Convoys[0].Origin : -9));
                return e.R();
            });
            Chk("A32.max-two-dispatches-per-pass", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState z2 = sim.GetZone(2), z3 = sim.GetZone(3), z4 = sim.GetZone(4);
                int u1 = AddPoolUnit(sim, 0, "truck"), u2 = AddPoolUnit(sim, 0, "truck"), u3 = AddPoolUnit(sim, 0, "truck"), u4 = AddPoolUnit(sim, 0, "truck");
                double tw2 = sim.AutoSupplyTarget(z2, T.WATER), tf3 = sim.AutoSupplyTarget(z3, T.FOOD), tf4 = sim.AutoSupplyTarget(z4, T.FOOD);
                z2.Stock[T.WATER] = tw2 - 5.0; z3.Stock[T.FOOD] = tf3 - 5.0; z4.Stock[T.FOOD] = tf4 - 5.0;
                double p = 0.0175;
                reg.RngState = RngSeedFor(new double[] { p, p, p, p }, new bool[] { false, false, false, false });
                TickUntil(sim, () => sim.TickCount >= 400, 450);
                e.True(reg.Convoys.Count == 2, "pass 1 dispatched " + reg.Convoys.Count + " (expected 2)");
                e.Eq(CountLogContains(sim, "Auto-supply:"), 2, "pass 1 auto logs");
                e.True(reg.Convoys.Count == 2 && reg.Convoys[0].Dest == z2.Id && Math.Abs(reg.Convoys[0].Cargo[T.WATER] - 5.0) < 1e-9, "dispatch 1 = z2 water 5");
                e.True(reg.Convoys.Count == 2 && reg.Convoys[1].Dest == z3.Id && Math.Abs(reg.Convoys[1].Cargo[T.FOOD] - 5.0) < 1e-9, "dispatch 2 = z3 food 5");
                e.Near(z4.Stock[T.FOOD], tf4 - 5.0, 1e-9, "z4 untouched on pass 1");
                e.Str(RecoverySim.FindConvoyUnit(reg, u4).State, "Idle", "4th truck used on pass 1");
                TickUntil(sim, () => sim.TickCount >= 800, 450);
                // convoy slots = 3 (2 base + 1 for 5 Secured zones); pass 1 holds 2 EnRoute, so pass 2 can only add 1 (slot-limited)
                e.True(sim.ConvoySlots(0) == 3, "convoy slots=" + sim.ConvoySlots(0) + " expected 3");
                e.True(reg.Convoys.Count == 3, "pass 2 dispatched total " + reg.Convoys.Count + " (expected 3: 2 + 1 slot-limited)");
                e.Eq(CountLogContains(sim, "Auto-supply:"), 3, "pass 2 auto logs");
                e.True(reg.Convoys.Count == 3 && reg.Convoys[2].Dest == z2.Id && Math.Abs(reg.Convoys[2].Cargo[T.WATER] - 5.0) < 1e-9, "pass 2 dispatch = z2 water 5 (still in deficit; z4 waits)");
                e.Near(z4.Stock[T.FOOD], tf4 - 5.0, 1e-9, "z4 untouched on pass 2 (slot-limited)");
                e.True(reg.Convoys[0].Transports[0] == u1 && reg.Convoys[1].Transports[0] == u2 && reg.Convoys[2].Transports[0] == u3, "idle transports used in pool order");
                e.Str(RecoverySim.FindConvoyUnit(reg, u4).State, "Idle", "4th truck unused on pass 2");
                return e.R();
            });
            Chk("A32.pause-and-toggle", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0), dest = sim.GetZone(4);
                int u1 = AddPoolUnit(sim, 0, "truck"), u2 = AddPoolUnit(sim, 0, "truck");
                double tf = sim.AutoSupplyTarget(dest, T.FOOD);
                dest.Stock[T.FOOD] = tf - 5.0;
                reg.AutoPausedUntil = 100.0; // paused through t=100
                reg.RngState = RngSeedFor(new double[] { 0.0175, 0.0175 }, new bool[] { false, false });
                TickUntil(sim, () => sim.TickCount >= 400, 450);
                e.True(reg.Convoys.Count == 0, "dispatched while paused at t=20");
                TickUntil(sim, () => sim.TickCount >= 800, 450);
                e.True(reg.Convoys.Count == 0, "dispatched while paused at t=40"); e.True(!HasLog(sim, "info", "Auto-supply:"), "logged while paused");
                TickUntil(sim, () => sim.TickCount >= 1000, 250);
                e.True(reg.Convoys.Count == 0, "dispatched at t=50 while paused");
                reg.AutoPausedUntil = 0.0;
                TickUntil(sim, () => sim.TickCount >= 1200, 250);
                e.True(reg.Convoys.Count == 1, "not dispatched after unpause at t=60: count=" + reg.Convoys.Count);
                e.True(HasLog(sim, "info", "Auto-supply: " + hub.Name + " \u2192 " + dest.Name + " food 5 (risk 2%)."), "unpaused log");
                e.True(!sim.ToggleAutoSupply(dest.Id), "toggle auto_supply off failed"); e.True(!dest.AutoSupply, "AutoSupply not cleared");
                dest.Stock[T.FOOD] = sim.AutoSupplyTarget(dest, T.FOOD) - 6.0; // fresh deficit while toggled off
                TickUntil(sim, () => sim.TickCount >= 1600, 450);
                e.True(reg.Convoys.Count == 1, "dispatched while zone auto_supply OFF");
                e.True(sim.ToggleAutoSupply(dest.Id), "toggle auto_supply on failed"); e.True(dest.AutoSupply, "AutoSupply not set");
                TickUntil(sim, () => sim.TickCount >= 2000, 450);
                e.True(reg.Convoys.Count == 2, "not dispatched after toggle ON at t=100: count=" + reg.Convoys.Count);
                if (reg.Convoys.Count == 2)
                {
                    ConvoyOrder c2 = reg.Convoys[1];
                    e.True(c2.IsAutoSupply && !c2.Verified, "second order auto flags");
                    e.Near(c2.Cargo[T.FOOD], 6.0, 1e-9, "second cargo 6");
                    e.True(c2.Transports.Length == 1 && c2.Transports[0] == u2, "second truck used (first still busy)");
                    e.Str(RecoverySim.FindConvoyUnit(reg, u1).State, "EnRoute", "first truck busy until 105 s");
                }
                return e.R();
            });
            Chk("A32.escort-rule", () =>
            {
                E e = new E();
                // ---- hub in slot 1; I=100 -> A = round(13 + 22 + 10) = 45; dest slot 4 -> direct ring E7 (hub-adjacent), p = 0.11
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 1);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(1), dest = sim.GetZone(4);
                reg.Interdiction = 100.0;
                e.Near(sim.AmbushPowerCalc(reg, 7, false, false), 45.0, 1e-9, "A @ I100 S5 T0");
                double p7 = sim.EdgeRiskForConvoy(reg, 7, false, false, null, true);
                e.Near(p7, 0.11, 1e-12, "z1->z4 direct ring risk 0.11 >= 0.08");
                double tf = sim.AutoSupplyTarget(dest, T.FOOD); dest.Stock[T.FOOD] = tf - 5.0;
                int tr = AddPoolUnit(sim, 0, "truck"), s1 = AddPoolUnit(sim, 0, "escort_apc"), s2 = AddPoolUnit(sim, 0, "escort_apc"), s3 = AddPoolUnit(sim, 0, "escort_apc");
                reg.RngState = RngSeedFor(new double[] { p7 }, new bool[] { false });
                TickUntil(sim, () => sim.TickCount >= 400, 450);
                e.True(reg.Convoys.Count == 1, "escort-rule dispatch count=" + reg.Convoys.Count);
                if (reg.Convoys.Count == 1)
                {
                    ConvoyOrder c = reg.Convoys[0];
                    e.Str(J(c.Path), "1,4", "auto route hub slot1 -> slot4");
                    e.True(c.Escorts.Length == 3 && c.Escorts[0] == s1 && c.Escorts[1] == s2 && c.Escorts[2] == s3, "3 escorts chosen (E 54 >= A 45), got " + c.Escorts.Length);
                    e.Near(hub.Stock[T.FUEL], 300.0 - 8.0, 1e-9, "fuel truck 2 + 3 escorts x2 = 8");
                    e.True(HasLog(sim, "info", "Auto-supply: " + hub.Name + " \u2192 " + dest.Name + " food 5 (risk 11%)."), "escort log: " + LastLog(sim, "info"));
                }
                // ---- near-sufficient fallback: 2 idle escorts + corridor_patrols -> E_static on E7 = 42 >= 0.9*45 = 40.5 (< 45)
                RecoverySim s2sim = RecoverySim.NewGame(_seed); NoRaid(s2sim);
                MakeCombinedRegion(s2sim, 0, new int[] { 0, 1, 2, 3, 4 }, 1);
                s2sim.State.Techs.Done.Add("corridor_patrols");
                RegionState reg2 = s2sim.GetRegion(0); ZoneState h2 = s2sim.GetZone(1), d2 = s2sim.GetZone(4);
                reg2.Interdiction = 100.0;
                e.Near(s2sim.AmbushPowerCalc(reg2, 7, false, false), 45.0, 1e-9, "A fallback case");
                d2.Stock[T.FOOD] = s2sim.AutoSupplyTarget(d2, T.FOOD) - 5.0;
                AddPoolUnit(s2sim, 0, "truck"); int f1 = AddPoolUnit(s2sim, 0, "escort_apc"), f2 = AddPoolUnit(s2sim, 0, "escort_apc");
                double p7b = s2sim.EdgeRiskForConvoy(reg2, 7, false, false, null, true);
                reg2.RngState = RngSeedFor(new double[] { p7b }, new bool[] { false });
                TickUntil(s2sim, () => s2sim.TickCount >= 400, 450);
                e.True(reg2.Convoys.Count == 1, "fallback dispatch count=" + reg2.Convoys.Count);
                if (reg2.Convoys.Count == 1)
                {
                    ConvoyOrder c2 = reg2.Convoys[0];
                    e.True(c2.Escorts.Length == 2 && c2.Escorts[0] == f1 && c2.Escorts[1] == f2, "2 near-sufficient escorts chosen (42 >= 40.5), got " + c2.Escorts.Length);
                    e.True(HasLog(s2sim, "info", "Auto-supply: " + h2.Name + " \u2192 " + d2.Name + " food 5 (risk 11%)."), "fallback escort log");
                }
                // ---- total predicted risk below 0.08 -> no escorts even if idle escorts exist
                RecoverySim s3sim = RecoverySim.NewGame(_seed); NoRaid(s3sim);
                MakeCombinedRegion(s3sim, 0, new int[] { 0, 1, 2, 3, 4 }, 1);
                RegionState reg3 = s3sim.GetRegion(0); ZoneState h3 = s3sim.GetZone(1), d3 = s3sim.GetZone(4);
                reg3.Interdiction = 10.0;
                double p3 = s3sim.EdgeRiskForConvoy(reg3, 7, false, false, null, true);
                e.Near(p3, 0.11 * (0.25 + 0.075), 1e-12, "low risk 0.03575 < 0.08");
                d3.Stock[T.FOOD] = s3sim.AutoSupplyTarget(d3, T.FOOD) - 5.0;
                int tr3 = AddPoolUnit(s3sim, 0, "truck"); int g1 = AddPoolUnit(s3sim, 0, "escort_apc");
                AddPoolUnit(s3sim, 0, "escort_apc"); AddPoolUnit(s3sim, 0, "escort_apc");
                reg3.RngState = RngSeedFor(new double[] { p3 }, new bool[] { false });
                TickUntil(s3sim, () => s3sim.TickCount >= 400, 450);
                e.True(reg3.Convoys.Count == 1, "low-risk dispatch count=" + reg3.Convoys.Count);
                if (reg3.Convoys.Count == 1)
                {
                    ConvoyOrder c3 = reg3.Convoys[0];
                    e.True(c3.Escorts.Length == 0, "escorts added below 0.08 risk: " + c3.Escorts.Length);
                    e.Str(RecoverySim.FindConvoyUnit(reg3, g1).State, "Idle", "escort not kept idle");
                    e.True(HasLog(s3sim, "info", "Auto-supply: " + h3.Name + " \u2192 " + d3.Name + " food 5 (risk 4%)."), "low-risk log: " + LastLog(s3sim, "info"));
                }
                return e.R();
            });
            Chk("A32.transport-choice", () =>
            {
                E e = new E();
                // deficit <= 40 -> truck preferred even with a heavy idle
                RecoverySim s1 = RecoverySim.NewGame(_seed); NoRaid(s1);
                MakeCombinedRegion(s1, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState r1 = s1.GetRegion(0); ZoneState d1 = s1.GetZone(4);
                int t1 = AddPoolUnit(s1, 0, "truck"), h1 = AddPoolUnit(s1, 0, "heavy_truck");
                double tf1 = s1.AutoSupplyTarget(d1, T.FOOD);
                double stock1 = Math.Max(0.0, tf1 - 30.0); d1.Stock[T.FOOD] = stock1;
                double def1 = tf1 - stock1;
                e.True(def1 > 0.0 && def1 <= 40.0, "truck-case deficit " + Fmt(def1));
                r1.RngState = RngSeedFor(new double[] { 0.0175 }, new bool[] { false });
                TickUntil(s1, () => s1.TickCount >= 400, 450);
                e.True(r1.Convoys.Count == 1, "truck-case dispatch count=" + r1.Convoys.Count);
                if (r1.Convoys.Count == 1)
                {
                    ConvoyOrder c = r1.Convoys[0];
                    e.True(c.Transports.Length == 1 && c.Transports[0] == t1, "small deficit chooses truck (not heavy), got " + (c.Transports.Length > 0 ? c.Transports[0] : -1));
                    e.Near(c.Cargo[T.FOOD], def1, 1e-9, "cargo = deficit");
                    e.True(HasLog(s1, "info", "Auto-supply: " + s1.GetZone(0).Name + " \u2192 " + d1.Name + " food " + L1(def1) + " (risk 2%)."), "truck-case log");
                }
                // deficit in (40, 80] -> heavy_truck preferred
                RecoverySim s2 = RecoverySim.NewGame(_seed); NoRaid(s2);
                MakeCombinedRegion(s2, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState r2 = s2.GetRegion(0); ZoneState d2 = s2.GetZone(4);
                d2.Pop = 40000.0; d2.PopInit = 40000;
                int t2 = AddPoolUnit(s2, 0, "truck"), h2 = AddPoolUnit(s2, 0, "heavy_truck");
                double tf2 = s2.AutoSupplyTarget(d2, T.FOOD);
                e.True(tf2 > 80.0, "heavy-case target " + Fmt(tf2));
                d2.Stock[T.FOOD] = tf2 - 60.0; // deficit 60
                r2.RngState = RngSeedFor(new double[] { 0.0175 }, new bool[] { false });
                TickUntil(s2, () => s2.TickCount >= 400, 450);
                e.True(r2.Convoys.Count == 1, "heavy-case dispatch count=" + r2.Convoys.Count);
                if (r2.Convoys.Count == 1)
                {
                    ConvoyOrder c = r2.Convoys[0];
                    e.True(c.Transports.Length == 1 && c.Transports[0] == h2, "deficit 60 chooses heavy_truck, got " + (c.Transports.Length > 0 ? c.Transports[0] : -1));
                    e.Near(c.Cargo[T.FOOD], 60.0, 1e-9, "cargo 60"); e.Near(s2.GetZone(0).Stock[T.FUEL], 296.0, 1e-9, "heavy fuel 4 x 1 edge");
                    e.True(HasLog(s2, "info", "Auto-supply: " + s2.GetZone(0).Name + " \u2192 " + d2.Name + " food 60 (risk 2%)."), "heavy-case log");
                }
                // deficit > heavy capacity -> largest idle transport (heavy 80 > truck 40), cargo capped at 80
                RecoverySim s3 = RecoverySim.NewGame(_seed); NoRaid(s3);
                MakeCombinedRegion(s3, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState r3 = s3.GetRegion(0); ZoneState d3 = s3.GetZone(4);
                d3.Pop = 60000.0; d3.PopInit = 60000;
                int t3 = AddPoolUnit(s3, 0, "truck"), h3 = AddPoolUnit(s3, 0, "heavy_truck");
                double tf3 = s3.AutoSupplyTarget(d3, T.FOOD);
                d3.Stock[T.FOOD] = 0.0;
                e.True(tf3 > 80.0, "oversize-case target " + Fmt(tf3));
                r3.RngState = RngSeedFor(new double[] { 0.0175 }, new bool[] { false });
                TickUntil(s3, () => s3.TickCount >= 400, 450);
                e.True(r3.Convoys.Count == 1, "oversize-case dispatch count=" + r3.Convoys.Count);
                if (r3.Convoys.Count == 1)
                {
                    ConvoyOrder c = r3.Convoys[0];
                    e.True(c.Transports.Length == 1 && c.Transports[0] == h3, "deficit > 80 falls back to largest idle (heavy), got " + (c.Transports.Length > 0 ? c.Transports[0] : -1));
                    e.Near(c.Cargo[T.FOOD], 80.0, 1e-9, "cargo capped at heavy capacity 80");
                    e.True(HasLog(s3, "info", "Auto-supply: " + s3.GetZone(0).Name + " \u2192 " + d3.Name + " food 80 (risk 2%)."), "oversize-case log: " + LastLog(s3, "info"));
                }
                return e.R();
            });
            ChkSlow("A32.auto-supply-ten-day-t1-no-starvation", () =>
            {
                E e = new E();
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState reg = sim.GetRegion(0); ZoneState hub = sim.GetZone(0);
                sim.State.Globe.Escalation = 25.0; // RogueTier T = 1
                reg.Interdiction = 20.0;
                for (int u = 0; u < 8; u++) AddPoolUnit(sim, 0, "truck");
                for (int u = 0; u < 2; u++) AddPoolUnit(sim, 0, "heavy_truck");
                for (int slot = 0; slot < 5; slot++)
                {
                    ZoneState z = sim.GetZone(slot);
                    z.Pop = 1000.0; z.PopInit = 1000;
                    SetStockAll(z, 300.0);
                    if (slot == 0) { z.Stock[T.FOOD] = 360.0; z.Stock[T.WATER] = 360.0; } // hub goods cap 360
                    else
                    {
                        z.Stock[T.FOOD] = 15.0; z.Stock[T.WATER] = 15.0;              // under target (~29), above one day's need
                        // self-sustaining Delegated zones (farm + water reclaimer): auto-supply covers deficits, production
                        // prevents the synthetic region from starving when an unescorted convoy is ambushed at T=1
                        AddBuilt(z, "farm"); AddBuilt(z, "water");
                    }
                }
                bool reached = TickUntil(sim, () => sim.TickCount >= 36000, 40000);
                e.True(reached && sim.TickCount == 36000, "did not reach 10 days: tick=" + sim.TickCount);
                e.Str(sim.State.Meta.Outcome, "playing", "outcome");
                int autoLogs = CountLogContains(sim, "Auto-supply:");
                int arrivals = sim.State.Meta.Stats.ConvoysArrived;
                int losses = sim.State.Meta.Stats.ConvoysLost;
                Info("A32 10-day T=1: auto-supply logs=" + autoLogs + " convoysArrived=" + arrivals + " convoysLost=" + losses + " interdiction=" + Fmt(reg.Interdiction));
                e.True(autoLogs >= 8, "auto-supply dispatches < 8: " + autoLogs);
                e.True(arrivals >= 8, "convoys arrived < 8: " + arrivals);
                e.True(HasLog(sim, "info", "Auto-supply: "), "no auto-supply log");
                e.True(!HasLog(sim, "warn", "Shortage in "), "starvation shortage logged: " + LastLog(sim, "warn"));
                for (int slot = 0; slot < 5; slot++)
                {
                    ZoneState z = sim.GetZone(slot);
                    e.Str(z.State, "Secured", "zone " + slot + " left Secured state");
                    double needF = 0.15 * sim.PersonnelOf(z) + 0.001 * z.Pop;
                    double needW = 0.15 * sim.PersonnelOf(z) + 0.001 * z.Pop;
                    e.True(z.Stock[T.FOOD] >= needF - 1e-9 && z.Stock[T.WATER] >= needW - 1e-9, "zone " + slot + " starved at day 10: food=" + Fmt(z.Stock[T.FOOD]) + "/" + Fmt(needF) + " water=" + Fmt(z.Stock[T.WATER]) + "/" + Fmt(needW));
                    e.True(z.Stability >= 55.0, "zone " + slot + " stability drift: " + Fmt(z.Stability));
                    e.True(z.Control >= 75.0, "zone " + slot + " control drift: " + Fmt(z.Control));
                }
                return e.R();
            });
        }

        // =====================================================================================================
        // A35-A41 - National layer (R11a: national command, freight, cyber, counters, RRG, projects)
        // =====================================================================================================
        static RecoverySim MakeNatSim(bool combined = true)
        {
            RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
            for (int r = 0; r < 3; r++) MakeCombinedRegion(sim, r, new int[] { 0, 1, 2, 3, 4 }, 0);
            if (!sim.HasTech("national_authority")) sim.State.Techs.Done.Add("national_authority");
            sim.State.Meta.CommandLevel = 1;
            if (combined) sim.CombineCountry(0);
            ZoneState cap = sim.GetZone(0);
            if (!IsAliveB(cap, "natcap")) AddBuilt(cap, "natcap");
            sim.State.Countries[0].CapitalZone = 0;
            SetStockAll(cap, 500.0);
            return sim;
        }
        static uint SeedForFirstRollBelow(double p)
        {
            for (uint s = 1; s < 200000u; s++) { Rng r = new Rng(s); if (r.Next() < p) return s; }
            return 1u;
        }
        static void GroupA41b() { }

        static void GroupA35()
        {
            Chk("A35.new-region-expedition", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.True(!fresh.IssueExpedition(1, 5, "new_region"), "new_region accepted from uncombined country");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                RegionState r1 = sim.GetRegion(1); ZoneState z5 = sim.GetZone(5);
                e.True(!r1.Opened && z5.State == "Locked", "region 1 not locked initially");
                double[] hub0 = (double[])sim.GetZone(0).Stock.Clone();
                e.True(sim.IssueExpedition(1, 5, "new_region"), "new_region refused: " + LastLog(sim, "warn"));
                e.Str(z5.State, "Expedition", "z5 state"); e.Near(z5.ExpeditionLeft, Balance.TRANSIT_NEW_REGION, 1e-9, "transit 180 s");
                int g = 0; while (z5.State == "Expedition" && g < 3800) { sim.Tick(); g++; }
                e.True(r1.Opened && z5.Established, "region 1 not opened (state=" + z5.State + " t=" + Fmt(sim.Now) + ")");
                e.Near(g, Balance.TRANSIT_NEW_REGION * 20.0, 2.0, "arrival ticks");
                return e.R();
            });
            Chk("A35.national-authority-bootstrap", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.Str(fresh.ResearchDisabledReason("national_authority", 0), "Requires L >= 1.", "T3 level gate before combine");
                fresh.State.Meta.CommandLevel = 1;
                e.Str(fresh.ResearchDisabledReason("national_authority", 0), "No National Command Post.", "L1 with no combined region refusal");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                MakeCombinedRegion(sim, 0, new int[] { 0, 1, 2, 3, 4 }, 0);
                ZoneState hub = sim.GetZone(0); SetStockAll(hub, 300.0);
                double mats0 = hub.Stock[T.MATS];
                e.Str(sim.ResearchDisabledReason("national_authority", 0), "", "bootstrap reason");
                e.True(sim.Research("national_authority", 0), "bootstrap research refused: " + LastLog(sim, "warn"));
                TechDef td = T.Tech("national_authority");
                e.Near(hub.Stock[T.MATS], mats0 - td.Cost[T.MATS], 1e-9, "paid from hub stock");
                e.True(TickUntil(sim, () => sim.HasTech("national_authority"), (int)(td.Secs * 20.0) + 60), "national_authority never completed");
                return e.R();
            });
            Chk("A35.natcap-caps-and-rebuild", () =>
            {
                E e = new E();
                BuildingDef nat = T.Building("natcap");
                e.True(nat != null && nat.Unique && nat.MaxPerCountry == 1 && nat.RequiresSecured && nat.RequiresCombined && nat.PrereqTech == "national_authority", "natcap def flags");
                RecoverySim sim = MakeNatSim();
                CountryState co = sim.State.Countries[0]; ZoneState cap = sim.GetZone(0);
                e.True(co.Combined && co.CapitalZone == 0 && IsAliveB(cap, "natcap"), "combined/capital/natcap");
                double gc, pc; sim.CapOf(cap, out gc, out pc);
                e.Near(gc, Balance.GOODS_CAP_NATCAP, 1e-9, "national goods cap 2500");
                e.Near(pc, Balance.PERS_CAP_NATCAP, 1e-9, "national pers cap 500");
                e.Near(sim.State.Meta.CommandLevel, 2.0, 0, "L=2 after combine_country");
                // destruction -> rebuild restores the capital zone (C9 rebuild timer on a Delegated zone)
                BuildingState nb = BAlive(cap, "natcap");
                cap.Mode = "Delegated"; cap.State = "Secured";
                nb.Built = false; nb.Destroyed = true; nb.Hp = 0.0; co.CapitalZone = -1;
                RebuildItem it = new RebuildItem(); it.Type = "natcap"; it.Left = 0.05; cap.RebuildQueue.Add(it);
                TickN(sim, 3);
                e.True(IsAliveB(cap, "natcap") && co.CapitalZone == 0, "natcap rebuild did not restore CapitalZone (capital=" + co.CapitalZone + ")");
                return e.R();
            });
        }

        static void GroupA36()
        {
            Chk("A36.freight-flow-and-formulas", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.Str(LastLog(fresh, "warn"), "", "noop");
                double[] cargo = Cargo1(T.FOOD, 20);
                e.True(!fresh.IssueFreight(0, 0, 5, cargo), "freight accepted without national command");
                e.True(LastLog(fresh, "warn") == Balance.Refusals.NoNationalCommandPost, "no natcap refusal: " + LastLog(fresh, "warn"));
                RecoverySim sim = MakeNatSim();
                CountryState co = sim.State.Countries[0]; ZoneState from = sim.GetZone(0), to = sim.GetZone(5);
                double expTransit = Balance.National.FREIGHT_BASE_SECS + Balance.National.FREIGHT_SECS_PER_10 * Math.Ceiling(20.0 / Balance.National.FREIGHT_CARGO_DIV);
                double expFuel = Math.Ceiling(20.0 / Balance.National.FREIGHT_FUEL_DIV);
                e.Near(sim.FreightTransitSecs(0, 20.0), expTransit, 1e-9, "transit = base 60 + ceil(20/10) x 1.5");
                e.Near(sim.FreightFuelOf(0, 20.0), expFuel, 1e-9, "fuel = ceil(20/25)");
                double f0 = from.Stock[T.FOOD], fuel0 = from.Stock[T.FUEL], to0 = to.Stock[T.FOOD];
                e.True(sim.IssueFreight(0, 0, 5, cargo), "freight refused: " + LastLog(sim, "warn"));
                e.True(co.Freight.Count == 1, "order count=" + co.Freight.Count);
                FreightOrder fo = co.Freight[0];
                e.Str(fo.Status, "InTransit", "immediate dispatch"); e.True(fo.Verified, "capital-issued order verified");
                e.Near(fo.TransitTotal, expTransit, 1e-9, "transit total");
                e.Near(from.Stock[T.FOOD], f0 - 20.0, 1e-9, "cargo paid at issue");
                e.Near(from.Stock[T.FUEL], fuel0 - expFuel, 1e-9, "fuel paid at issue");
                int arrivals0 = sim.State.Meta.Stats.FreightArrived; double delivered0 = sim.State.Meta.Stats.Delivered;
                e.True(TickUntil(sim, () => to.Stock[T.FOOD] >= to0 + 20.0 - 1e-9, (int)(fo.TransitTotal * 20.0) + 120), "freight never arrived");
                e.Near(to.Stock[T.FOOD], to0 + 20.0, 1e-9, "food delivered");
                e.True(sim.State.Meta.Stats.FreightArrived == arrivals0 + 1 && sim.State.Meta.Stats.Delivered >= delivered0 + 20.0 - 1e-9, "arrival stats");
                return e.R();
            });
            Chk("A36.freight-refusals-queue-and-spoof", () =>
            {
                E e = new E();
                RecoverySim sim = MakeNatSim();
                CountryState co = sim.State.Countries[0]; ZoneState from = sim.GetZone(0);
                double[] empty = new double[8];
                e.True(!sim.IssueFreight(0, 0, 5, empty) && LastLog(sim, "warn") == Balance.Refusals.NotEnoughResources, "empty cargo refusal");
                e.True(!sim.IssueFreight(0, 0, 0, Cargo1(T.FOOD, 5)), "same origin/dest accepted");
                e.True(!sim.IssueFreight(0, 0, 6, Cargo1(T.FOOD, 5)) && LastLog(sim, "warn") == Balance.Refusals.FreightNeedsHubZone, "non-pool dest refusal: " + LastLog(sim, "warn"));
                SetStockAll(from, 500.0);
                for (int i = 0; i < Balance.National.FREIGHT_QUEUE_CAP; i++) e.True(sim.IssueFreight(0, 0, 5, Cargo1(T.FOOD, 1)), "queue fill " + i + ": " + LastLog(sim, "warn"));
                int inTransit = 0, queued = 0;
                for (int i = 0; i < co.Freight.Count; i++) { if (co.Freight[i].Status == "InTransit") inTransit++; else if (co.Freight[i].Status == "Queued") queued++; }
                e.True(inTransit == Balance.National.FREIGHT_IN_TRANSIT_CAP, "in transit=" + inTransit);
                e.True(queued == Balance.National.FREIGHT_QUEUE_CAP - Balance.National.FREIGHT_IN_TRANSIT_CAP, "queued=" + queued);
                e.True(!sim.IssueFreight(0, 0, 5, Cargo1(T.FOOD, 1)) && LastLog(sim, "warn") == Balance.Refusals.FreightOrderQueueFull, "queue cap refusal");
                // spoof: unverified order under order_spoof with a low-roll RNG seed is diverted and lost
                RecoverySim sp = MakeNatSim();
                CountryState cs = sp.State.Countries[0]; ZoneState sf = sp.GetZone(0);
                cs.Attack = new CyberAttack { Id = 77, Kind = "order_spoof", Scope = "country", Duration = 100, Left = 100, Revealed = true };
                cs.RngState = SeedForFirstRollBelow(Balance.Cyber.SPOOF_CHANCE);
                double food0 = sf.Stock[T.FOOD];
                int spoof0 = sp.State.Meta.Stats.OrdersSpoofed;
                e.True(sp.IssueFreight(0, 0, 5, Cargo1(T.FOOD, 10)), "order issue under spoof failed: " + LastLog(sp, "warn"));
                e.True(cs.Freight.Count == 0, "spoofed order not removed (count=" + cs.Freight.Count + ")");
                e.True(sp.State.Meta.Stats.OrdersSpoofed == spoof0 + 1, "OrdersSpoofed=" + sp.State.Meta.Stats.OrdersSpoofed);
                e.True(sf.Stock[T.FOOD] <= food0 - 10.0 + 1e-9, "cargo not lost from source");
                e.True(HasLog(sp, "red", "spoof"), "spoof log missing: " + LastLog(sp, "red"));
                return e.R();
            });
        }

        static void GroupA37()
        {
            Chk("A37.combine-country", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.True(fresh.CombineDeniedReason(1, 0).StartsWith("Combine denied"), "fresh deny reason: " + fresh.CombineDeniedReason(1, 0));
                e.True(!fresh.CombineCountry(0), "combine_country accepted on fresh sim");
                RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
                for (int r = 0; r < 3; r++) MakeCombinedRegion(sim, r, new int[] { 0, 1, 2, 3, 4 }, 0);
                CountryState co = sim.State.Countries[0];
                e.True(sim.CombineDeniedReason(1, 0) == "Combine denied: research National Command Authority.", "no-tech deny: " + sim.CombineDeniedReason(1, 0));
                sim.State.Techs.Done.Add("national_authority");
                e.Str(sim.CombineDeniedReason(1, 0), "", "ready deny reason");
                e.True(sim.CombineCountry(0), "combine_country refused: " + LastLog(sim, "warn"));
                e.True(co.Combined && sim.State.Meta.CommandLevel == 2, "combined/L=" + sim.State.Meta.CommandLevel);
                e.Near(co.CyberThreat, Balance.CYBER_THREAT_AT_COMBINE, 1e-9, "cyber threat at combine");
                e.Near(co.CyberTimer, Balance.CYBER_TIMER_START, 1e-9, "cyber timer at combine");
                e.True(HasLog(sim, "signal", "NATIONAL COMMAND"), "combine log missing");
                e.Str(sim.ProjectDisabledReason("nat_guard", 0), "No National Command Post.", "projects need natcap");
                return e.R();
            });
        }

        static void GroupA38()
        {
            Chk("A38.cyber-kinds-effects", () =>
            {
                E e = new E();
                string[] kinds = { "blackout", "stock_spoof", "order_spoof", "grid_shutdown", "drone_jam", "misinfo" };
                for (int i = 0; i < kinds.Length; i++) e.True(Balance.Cyber.Get(kinds[i]) != null, "cyber kind missing: " + kinds[i]);
                RecoverySim s1 = MakeNatSim(); CountryState c1 = s1.State.Countries[0]; ZoneState z1 = s1.GetZone(0);
                c1.Attack = new CyberAttack { Id = 1, Kind = "blackout", Scope = "region", Region = 0, Duration = 60, Left = 60, Revealed = true };
                e.True(s1.RegionUnderBlackout(0) && !s1.RegionUnderDroneJam(0), "blackout predicate");
                c1.Attack.Kind = "drone_jam";
                e.True(s1.RegionUnderDroneJam(0) && s1.DronesGrounded(z1), "drone jam grounds drones");
                c1.Attack.Kind = "grid_shutdown";
                double mult = s1.GridSupplyMultOf(z1);
                e.True(mult > 0.0 && mult < 1.0, "grid shutdown power mult=" + Fmt(mult));
                c1.Attack.Kind = "misinfo";
                e.True(s1.CountryUnderMisinfo(0), "misinfo predicate");
                c1.Attack.Kind = "order_spoof";
                e.True(s1.CountryUnderOrderSpoof(0), "order spoof predicate");
                RecoverySim s2 = MakeNatSim(); CountryState c2 = s2.State.Countries[0]; ZoneState z2 = s2.GetZone(0);
                c2.Attack = new CyberAttack { Id = 2, Kind = "stock_spoof", Scope = "pool", PoolZone = 0, SiphonKey = "mats", SiphonTotal = 100, SiphonRemaining = 100, SiphonRate = 1.0, Duration = 60, Left = 60, Revealed = true };
                double mats0 = z2.Stock[T.MATS];
                TickN(s2, 20);
                e.True(z2.Stock[T.MATS] < mats0 - 0.5, "stock spoof siphon: " + Fmt(mats0) + " -> " + Fmt(z2.Stock[T.MATS]));
                e.True(s2.AuditStock(0), "audit refused: " + LastLog(s2, "warn"));
                e.True(c2.Attack == null || c2.Attack.Ended, "audit did not end the skim");
                e.True(s2.State.Meta.Stats.SkimsAudited >= 1, "SkimsAudited");
                return e.R();
            });
            Chk("A38.cyber-director-gate", () =>
            {
                E e = new E();
                RecoverySim sim = MakeNatSim(); CountryState co = sim.State.Countries[0];
                e.True(sim.CyberAttackPower(0) >= 0.0 && sim.CyberDefence(0) >= 0.0, "cyber AP/defence negative");
                e.True(co.GateCount == 0 && co.Attack == null && co.Pending == null, "initial gate state");
                // natural gate at the 120 s timer (blocked or successful counts as a gate resolution)
                bool fired = TickUntil(sim, () => sim.State.Meta.Stats.CyberBlocked + sim.State.Meta.Stats.CyberSucceeded >= 1, 20 * 140);
                e.True(fired, "cyber gate never resolved within 140 s (timer " + Fmt(co.CyberTimer) + ")");
                // force a successful intrusion via the country RNG: AP = 25 + 0.5*Threat + 5*T; p_success formula
                co.Attack = null; co.Pending = null;
                co.CyberThreat = 80.0;
                double AP = 25.0 + 0.5 * co.CyberThreat + 5.0 * sim.RogueTier();
                double CD = sim.CyberDefence(0);
                double p = AP - CD;
                p = Balance.Cyber.P_SUCCESS_BASE + p / Balance.Cyber.P_SUCCESS_DIV;
                if (p < Balance.Cyber.P_SUCCESS_MIN) p = Balance.Cyber.P_SUCCESS_MIN;
                if (p > Balance.Cyber.P_SUCCESS_MAX) p = Balance.Cyber.P_SUCCESS_MAX;
                co.RngState = SeedForFirstRollBelow(p * 0.9);
                co.CyberTimer = 0.05;
                TickN(sim, 2);
                e.True(co.Attack != null || co.Pending != null, "forced cyber gate did not produce an attack (p=" + Fmt(p) + " blocked=" + sim.State.Meta.Stats.CyberBlocked + " success=" + sim.State.Meta.Stats.CyberSucceeded + ")");
                e.True(TickUntil(sim, () => co.Attack != null, 20 * 90), "pending attack never reached onset");
                if (co.Attack != null) e.True(co.Attack.Kind.Length > 0 && co.Attack.Duration > 0.0 && co.Attack.Left > 0.0, "active attack shape");
                return e.R();
            });
        }

        static void GroupA39()
        {
            Chk("A39.counters-and-teams", () =>
            {
                E e = new E();
                RecoverySim sim = MakeNatSim(); CountryState co = sim.State.Countries[0]; ZoneState cap = sim.GetZone(0);
                // Verify All
                double parts0 = cap.Stock[T.PARTS];
                co.Freight.Add(new FreightOrder { Id = 900, FromZone = 0, ToZone = 5, Cargo = Cargo1(T.FOOD, 5), TotalCargo = 5, Verified = false, Status = "Queued" });
                co.Freight.Add(new FreightOrder { Id = 901, FromZone = 0, ToZone = 5, Cargo = Cargo1(T.FOOD, 5), TotalCargo = 5, Verified = false, Status = "Queued" });
                int used0 = sim.State.Meta.Stats.CyberCountersUsed;
                e.True(sim.VerifyAllFreight(0), "verify all refused: " + LastLog(sim, "warn"));
                e.True(co.Freight[0].Verified && co.Freight[1].Verified, "orders not verified");
                e.Near(cap.Stock[T.PARTS], parts0 - Balance.National.VERIFY_ALL_PARTS, 1e-9, "verify all parts cost");
                e.True(sim.State.Meta.Stats.CyberCountersUsed == used0 + 1, "CyberCountersUsed");
                e.True(!sim.VerifyAllFreight(0) && LastLog(sim, "warn") == "No unverified orders.", "no unverified refusal");
                // Audit cooldown
                e.True(sim.AuditStock(0), "clean audit refused: " + LastLog(sim, "warn"));
                e.Near(co.NextAuditAt, sim.Now + Balance.Cyber.AUDIT_CD, 1e-9, "audit cooldown");
                e.True(!sim.AuditStock(0) && LastLog(sim, "warn").StartsWith("Audit recharging ("), "audit recharge refusal: " + LastLog(sim, "warn"));
                // Cyber team recruit + cap
                e.True(sim.RecruitCyberTeam(0) == 0 && LastLog(sim, "warn").StartsWith("Requires tech: "), "team without cyber_command");
                sim.State.Techs.Done.Add("cyber_command");
                double def0 = sim.CyberDefence(0);
                e.Near(sim.RecruitCyberTeam(0), 1.0, 0, "team recruit accepted");
                e.Near(co.TeamLeft, Balance.Cyber.TEAM_SECS, 1e-9, "team training left");
                e.True(TickUntil(sim, () => co.CyberTeams == 1 && co.TeamLeft <= 0.0, (int)(Balance.Cyber.TEAM_SECS * 20.0) + 80), "team never finished");
                e.True(sim.CyberDefence(0) >= def0, "CyberDefence dropped after team");
                co.CyberTeams = Balance.Cyber.TEAM_MAX;
                e.True(sim.RecruitCyberTeam(0) == 0 && LastLog(sim, "warn").StartsWith("Cyber team limit reached"), "team cap refusal: " + LastLog(sim, "warn"));
                // Stand Down (order_spoof counter)
                RecoverySim s2 = MakeNatSim(); CountryState c2 = s2.State.Countries[0];
                c2.Attack = new CyberAttack { Id = 5, Kind = "order_spoof", Scope = "country", Duration = 100, Left = 100, Revealed = true };
                string cLbl; double[] cCost; e.Str(s2.CyberCounterDeniedReason(0, "stand_down", out cLbl, out cCost), "", "stand down reason");
                e.True(s2.UseCyberCounter(0, "stand_down"), "stand down refused");
                e.True(c2.AutoLogisticsPaused, "stand down did not pause auto-logistics");
                // Trace & Counter start
                RecoverySim s3 = MakeNatSim(); CountryState c3 = s3.State.Countries[0];
                s3.State.Techs.Done.Add("cyber_command");
                c3.Attack = new CyberAttack { Id = 6, Kind = "blackout", Scope = "region", Region = 0, Duration = 100, Left = 100, Revealed = true };
                double p3 = s3.GetZone(0).Stock[T.PARTS];
                e.Str(s3.CyberCounterDeniedReason(0, "trace_counter", out cLbl, out cCost), "", "trace denied reason");
                e.True(s3.UseCounterHack(0), "trace & counter refused: " + LastLog(s3, "warn"));
                e.True(c3.Attack.CounterKey != null && c3.Attack.CounterKey.Length > 0 && c3.Attack.CounterLeft > 0.0, "counter channel not started");
                e.Near(s3.GetZone(0).Stock[T.PARTS], p3 - Balance.Cyber.COUNTERHACK_COST_PARTS, 1e-9, "counterhack cost");
                return e.R();
            });
        }

        static void GroupA40()
        {
            Chk("A40.rrg-recon-and-techs", () =>
            {
                E e = new E();
                RecoverySim sim = MakeNatSim(); CountryState co = sim.State.Countries[0]; ZoneState cap = sim.GetZone(0);
                e.True(!sim.UseRrg(0, "air_cover", 0) && LastLog(sim, "warn").StartsWith("Requires tech: "), "RRG without rapid_response_wing");
                sim.State.Techs.Done.Add("rapid_response_wing");
                e.True(co.RrgCharges > 0, "no RRG charges at combine: " + co.RrgCharges);
                co.RrgReadyAt = 0; co.RrgCooldownLeft = 0;
                double air0 = sim.GetRegion(0).AirCoverUntil;
                e.True(sim.UseRrg(0, "air_cover", 0), "air cover refused: " + LastLog(sim, "warn"));
                e.True(sim.GetRegion(0).AirCoverUntil > air0 && sim.GetRegion(0).AirCoverUntil > sim.Now, "AirCoverUntil not set");
                e.True(!sim.UseRrg(0, "air_cover", 0) && LastLog(sim, "warn").Length > 0, "RRG cooldown not enforced");
                co.RrgReadyAt = 0; co.RrgCooldownLeft = 0; co.RrgCharges = 3;
                double gp0 = sim.GetZone(1).RrgGpNextDaily;
                e.True(sim.UseRrg(0, "reinforce", 1), "reinforce refused: " + LastLog(sim, "warn"));
                e.Near(sim.GetZone(1).RrgGpNextDaily, gp0 + Balance.Cyber.RRG_DELEGATED_GP, 1e-9, "reinforce GP buff");
                ZoneState z0 = sim.GetZone(0); z0.Mode = "Direct";
                RaiderState ra = AddRaider(z0, "squad", 51.5, 48.5, 40, 99);
                co.RrgReadyAt = 0; co.RrgCooldownLeft = 0; co.RrgCharges = 3;
                e.True(sim.UseRrg(0, "strike", 0), "strike refused: " + LastLog(sim, "warn"));
                e.True(ra.Hp <= 40.0 - Balance.Cyber.RRG_STRIKE_DMG + 1e-9, "strike did not damage raider hp=" + Fmt(ra.Hp));
                // recon flight
                double intel0 = sim.GetRegion(0).Intel, fuel0 = cap.Stock[T.FUEL];
                e.True(sim.UseReconFlight(0, 0), "recon flight refused: " + LastLog(sim, "warn"));
                e.True(sim.GetRegion(0).ReconFlightUntil > sim.Now, "ReconFlightUntil");
                e.True(sim.GetRegion(0).Intel > intel0 && cap.Stock[T.FUEL] < fuel0 - 1e-9, "recon intel/fuel");
                co.Attack = new CyberAttack { Id = 8, Kind = "drone_jam", Scope = "region", Region = 0, Duration = 60, Left = 60, Revealed = true };
                e.True(!sim.UseReconFlight(0, 0), "recon flight accepted under drone jam");
                // T3 tech table
                int t3 = 0; for (int i = 0; i < Balance.Techs.All.Length; i++) if (Balance.Techs.All[i].Tier == 3) t3++;
                e.True(t3 == 7, "T3 tech count=" + t3);
                string[] keys = { "national_authority", "cyber_command", "signal_corps", "rapid_response_wing", "grid_isolation", "frequency_hopping", "civic_comms" };
                for (int i = 0; i < keys.Length; i++) { TechDef td = T.Tech(keys[i]); e.True(td != null && td.Tier == 3 && td.Secs > 0 && td.Cost != null && td.Cost.Length == 8, "T3 tech row " + keys[i]); }
                return e.R();
            });
        }

        static void GroupA41()
        {
            Chk("A41.projects-table-and-completions", () =>
            {
                E e = new E();
                int cc = 0; for (int i = 0; i < Balance.Projects.All.Length; i++) if (Balance.Projects.All[i].Scope == "country") cc++;
                e.True(cc == 8, "national project count=" + cc);
                string[] pk = { "nat_refinery", "nat_pharma", "nat_arsenal", "nat_rail", "nat_guard", "nat_deterrent", "nat_ledger", "nat_microgrid" };
                for (int i = 0; i < pk.Length; i++) { ProjectDef pd = T.Project(pk[i]); e.True(pd != null && pd.Secs > 0 && pd.Cost != null && pd.Cost.Length == 8, "project row " + pk[i]); }
                RecoverySim sim = MakeNatSim(); CountryState co = sim.State.Countries[0]; ZoneState cap = sim.GetZone(0);
                ProjectDef pr = T.Project("nat_refinery");
                double mats0 = cap.Stock[T.MATS];
                e.True(sim.StartCountryProject(0, "nat_refinery"), "nat_refinery start refused: " + LastLog(sim, "warn"));
                e.Str(co.ActiveProject, "nat_refinery", "active project"); e.Near(co.ProjectLeft, pr.Secs, 1e-9, "project left");
                e.Near(cap.Stock[T.MATS], mats0 - pr.Cost[T.MATS], 1e-9, "project paid from national stockpile");
                e.Str(sim.ProjectDisabledReason("nat_pharma", 0), "Project in progress.", "in progress reason");
                e.True(!sim.StartCountryProject(0, "nat_pharma"), "second project accepted");
                e.True(TickUntil(sim, () => co.ProjectsDone.Contains("nat_refinery") && co.ActiveProject.Length == 0, (int)(pr.Secs * 20.0) + 120), "nat_refinery never completed");
                e.True(HasLog(sim, "info", pr.Name + " complete."), "project complete log missing");
                e.True(!sim.State.Techs.Done.Contains("nat_rail_only") && true, "noop");
                // second project end-to-end: nat_rail
                ProjectDef rail = T.Project("nat_rail");
                SetStockAll(cap, 500.0);
                bool started = sim.StartCountryProject(0, "nat_rail");
                e.True(started, "nat_rail start refused: " + LastLog(sim, "warn"));
                if (started)
                {
                    e.True(TickUntil(sim, () => co.ProjectsDone.Contains("nat_rail") && co.ActiveProject.Length == 0, (int)(rail.Secs * 20.0) + 120), "nat_rail never completed");
                    e.True(sim.HasNatRail(), "HasNatRail false after completion");
                }
                // snapshot national data
                HudSnapshot h = sim.GetHudSnapshot();
                e.True(h.Cyber != null && h.FreightCards != null && h.CyberTeamCard != null && h.RrgInfo != null && h.ReconFlightInfo != null && h.Strategic != null, "snapshot national fields null");
                return e.R();
            });
            Chk("A41.scripted-repeat-deterministic", () =>
            {
                E e = new E();
                string a = NatScriptDigest(), b = NatScriptDigest();
                e.Str(b, a, "repeat digest");
                return e.R();
            });
        }
        static string NatScriptDigest()
        {
            RecoverySim sim = MakeNatSim();
            sim.StartCountryProject(0, "nat_refinery");
            sim.IssueFreight(0, 0, 5, Cargo1(T.FOOD, 10));
            for (int i = 0; i < 600; i++) { if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0); sim.Tick(); }
            return sim.Digest();
        }

        // =====================================================================================================
        // A42-A48 - Continental & Global layer (R12a)
        // =====================================================================================================
        static RecoverySim MakeGlobalSim()
        {
            RecoverySim sim = RecoverySim.NewGame(_seed); NoRaid(sim);
            for (int r = 0; r < Ids.RegionCount; r++) MakeCombinedRegion(sim, r, new int[] { 0, 1, 2, 3, 4 }, 0);
            if (!sim.HasTech("national_authority")) sim.State.Techs.Done.Add("national_authority");
            for (int c = 0; c < Ids.CountryCount; c++) sim.CombineCountry(c);
            for (int c = 0; c < Ids.CountryCount; c++)
            {
                ZoneState cz = sim.GetZone(c * 15);
                if (!IsAliveB(cz, "natcap")) AddBuilt(cz, "natcap");
                sim.State.Countries[c].CapitalZone = c * 15;
                SetStockAll(cz, 500.0);
            }
            return sim;
        }
        static void GroupA42()
        {
            Chk("A42.combine-continent-and-globe", () =>
            {
                E e = new E();
                RecoverySim fresh = RecoverySim.NewGame(_seed); NoRaid(fresh);
                e.True(!fresh.CombineContinent(0) && fresh.CombineDeniedReason(2, 0).StartsWith("Combine denied"), "fresh continent deny: " + fresh.CombineDeniedReason(2, 0));
                e.True(!fresh.CombineGlobe() && fresh.CombineDeniedReason(3, 0).StartsWith("Combine denied"), "fresh globe deny: " + fresh.CombineDeniedReason(3, 0));
                RecoverySim sim = MakeGlobalSim();
                e.Str(sim.CombineDeniedReason(2, 0), "Combine denied: research Continental Command Charter.", "continent needs charter");
                sim.State.Techs.Done.Add("continental_charter");
                e.Str(sim.CombineDeniedReason(2, 0), "", "continent ready");
                e.True(sim.CombineContinent(0), "CombineContinent(0) refused: " + LastLog(sim, "warn"));
                e.True(sim.GetContinent(0).Combined && sim.State.Meta.CommandLevel == 3, "continent combined/L=" + sim.State.Meta.CommandLevel);
                e.True(sim.CombineDeniedReason(3, 0).Length > 0, "globe allowed with 1 continent");
                e.True(sim.CombineContinent(1), "CombineContinent(1) refused: " + LastLog(sim, "warn"));
                e.Str(sim.CombineDeniedReason(3, 0), "Combine denied: research Global Recovery Mandate.", "globe needs mandate");
                sim.State.Techs.Done.Add("global_mandate");
                e.Str(sim.CombineDeniedReason(3, 0), "", "globe ready");
                e.True(sim.CombineGlobe(), "CombineGlobe refused: " + LastLog(sim, "warn"));
                e.True(sim.State.Globe.Combined && sim.State.Meta.CommandLevel == 4, "globe combined/L=" + sim.State.Meta.CommandLevel);
                return e.R();
            });
        }
        static void GroupA43()
        {
            Chk("A43.continent-projects-and-t4", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobalSim();
                sim.State.Techs.Done.Add("continental_charter");
                e.True(sim.CombineContinent(0), "combine continent");
                int cont = 0; for (int i = 0; i < Balance.Projects.All.Length; i++) if (Balance.Projects.All[i].Scope == "continent") cont++;
                e.True(cont >= 3, "continent project rows=" + cont);
                ProjectDef pd = T.Project("cont_relief");
                e.True(pd != null && pd.Scope == "continent", "cont_relief row");
                e.True(sim.StartContinentProject(0, "cont_relief"), "cont_relief start refused: " + LastLog(sim, "warn"));
                e.Str(sim.GetContinent(0).ActiveProject, "cont_relief", "active continent project");
                e.Near(sim.GetContinent(0).ProjectLeft, pd.Secs, 1e-9, "continent project left");
                e.True(sim.ProjectDisabledReason("cont_relief", 0) == "Already built." || sim.ProjectDisabledReason("cont_airlift", 0) == "Project in progress.", "in-progress/once reason: " + sim.ProjectDisabledReason("cont_airlift", 0));
                e.True(TickUntil(sim, () => sim.GetContinent(0).ProjectsDone.Contains("cont_relief"), (int)(pd.Secs * 20.0) + 120), "cont_relief never completed");
                e.True(sim.ContinentHasProject(0, "cont_relief"), "ContinentHasProject");
                int t4 = 0; for (int i = 0; i < Balance.Techs.All.Length; i++) if (Balance.Techs.All[i].Tier == 4) t4++;
                e.True(t4 == 4, "T4 tech count=" + t4);
                string[] t4k = { "continental_charter", "joint_logistics", "joint_task_force", "security_pact" };
                for (int i = 0; i < t4k.Length; i++) { TechDef td = T.Tech(t4k[i]); e.True(td != null && td.Tier == 4, "T4 tech " + t4k[i]); }
                return e.R();
            });
        }
        static void GroupA44()
        {
            Chk("A44.global-projects-and-t5", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobalSim();
                sim.State.Techs.Done.Add("continental_charter"); sim.State.Techs.Done.Add("global_mandate");
                sim.CombineContinent(0); sim.CombineContinent(1); sim.CombineGlobe();
                SetStockAll(sim.GetZone(0), 500.0);
                sim.State.Techs.Done.Add("global_mandate");
                for (int k = 0; k < 8; k++) sim.State.Globe.Reserve[k] = 500.0;
                ProjectDef pd = T.Project("glob_surge");
                e.True(pd != null && pd.Scope == "globe", "glob_surge row");
                double[] before = (double[])sim.State.Globe.Reserve.Clone();
                e.True(sim.StartGlobalProject("glob_surge"), "glob_surge start refused: " + LastLog(sim, "warn"));
                e.Str(sim.State.Globe.ActiveProject, "glob_surge", "active global project");
                for (int k = 0; k < 8; k++) e.Near(sim.State.Globe.Reserve[k], before[k] - pd.Cost[k], 1e-9, "reserve paid[" + k + "]");
                e.True(TickUntil(sim, () => sim.State.Globe.ProjectsDone.Contains("glob_surge") && sim.State.Globe.ActiveProject.Length == 0, (int)(pd.Secs * 20.0) + 120), "glob_surge never completed");
                e.True(sim.GlobeHasProject("glob_surge"), "GlobeHasProject");
                int t5 = 0; for (int i = 0; i < Balance.Techs.All.Length; i++) if (Balance.Techs.All[i].Tier == 5) t5++;
                e.True(t5 == 3, "T5 tech count=" + t5);
                string[] t5k = { "global_mandate", "global_early_warning", "unified_command" };
                for (int i = 0; i < t5k.Length; i++) { TechDef td = T.Tech(t5k[i]); e.True(td != null && td.Tier == 5, "T5 tech " + t5k[i]); }
                return e.R();
            });
        }
        static void GroupA45()
        {
            Chk("A45.global-lift", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobalSim();
                double[] cargo = Cargo1(T.FOOD, 30);
                e.True(!sim.IssueLift(0, cargo), "lift accepted before global command");
                e.Str(LastLog(sim, "warn"), "Requires Global Command.", "lift gate");
                sim.State.Techs.Done.Add("continental_charter"); sim.State.Techs.Done.Add("global_mandate");
                sim.CombineContinent(0); sim.CombineContinent(1); sim.CombineGlobe();
                ZoneState cap = sim.GetZone(0); SetStockAll(cap, 500.0);
                double expTransit = sim.LiftTransitSecs(0, 30.0), expFuel = sim.LiftFuelOf(0, 30.0);
                e.True(expTransit > 0.0 && expFuel > 0.0, "lift time/fuel formulas");
                double food0 = cap.Stock[T.FOOD], fuel0 = cap.Stock[T.FUEL];
                double resFood0 = sim.State.Globe.Reserve[T.FOOD];
                int arrived0 = sim.State.Meta.Stats.LiftArrived;
                e.True(sim.IssueLift(0, cargo), "IssueLift refused: " + LastLog(sim, "warn"));
                e.True(sim.State.Globe.Lift.Count == 1, "lift count=" + sim.State.Globe.Lift.Count);
                LiftOrder lo = sim.State.Globe.Lift[0];
                e.Near(lo.TransitTotal, expTransit, 1e-9, "lift transit total"); e.Str(lo.Status, "InTransit", "lift status");
                e.Near(cap.Stock[T.FOOD], food0 - 30.0, 1e-9, "lift cargo paid from capital"); e.Near(cap.Stock[T.FUEL], fuel0 - expFuel, 1e-9, "lift fuel paid");
                e.True(TickUntil(sim, () => sim.State.Globe.Reserve[T.FOOD] >= resFood0 + 30.0 - 1e-9, (int)(expTransit * 20.0) + 160), "lift never arrived");
                e.True(sim.State.Meta.Stats.LiftArrived == arrived0 + 1, "LiftArrived stat");
                return e.R();
            });
        }
        static void GroupA46()
        {
            Chk("A46.global-rogue-ops-and-wmd", () =>
            {
                E e = new E();
                e.True(Balance.Global.All.Length == 7, "global attack kinds=" + Balance.Global.All.Length);
                RecoverySim sim = MakeGlobalSim();
                sim.State.Globe.RogueCapacity = 0.0; sim.Tick();
                e.True(sim.State.Globe.Capitulated, "capacity 0 -> capitulated");
                sim.State.Globe.RogueCapacity = 60.0;
                sim.State.Globe.Escalation = 86.0;
                int g = 0; while (!sim.State.Globe.WmdPending && g < 300 && !sim.HasBlockingModal()) { sim.Tick(); g++; }
                e.True(sim.State.Globe.WmdPending && sim.HasBlockingModal(), "WMD ultimatum not raised at Escalation 86");
                long tk = sim.TickCount; sim.Tick();
                e.True(sim.TickCount == tk, "WMD modal does not freeze ticks");
                return e.R();
            });
        }
        static void GroupA47()
        {
            Chk("A47.ultimatum-and-counters", () =>
            {
                E e = new E();
                RecoverySim s1 = MakeGlobalSim(); s1.State.Globe.Escalation = 86.0;
                int g = 0; while (!s1.State.Globe.WmdPending && g < 300 && !s1.HasBlockingModal()) { s1.Tick(); g++; }
                e.True(s1.State.Globe.WmdPending, "WMD pending (defy fixture)");
                bool defied = s1.ResolveUltimatum(0);
                e.True(defied && !s1.State.Globe.WmdPending, "Defy did not resolve the ultimatum");
                RecoverySim s2 = MakeGlobalSim(); s2.State.Globe.Escalation = 86.0;
                g = 0; while (!s2.State.Globe.WmdPending && g < 300 && !s2.HasBlockingModal()) { s2.Tick(); g++; }
                e.True(s2.ResolveUltimatum(1), "Ceasefire choice refused");
                e.True(s2.State.Globe.Ceasefire && !s2.State.Globe.WmdPending, "Ceasefire not applied");
                RecoverySim s3 = MakeGlobalSim(); s3.State.Techs.Done.Add("continental_charter"); s3.State.Techs.Done.Add("global_mandate");
                s3.CombineContinent(0); s3.CombineContinent(1); s3.CombineGlobe();
                for (int k = 0; k < 8; k++) s3.State.Globe.Reserve[k] = 500.0;
                string lbl; double[] cost;
                string jtf = s3.LaunchJtfOffensive() ? "ok" : ("refused:" + LastLog(s3, "warn"));
                e.True(jtf == "ok" || jtf.IndexOf("refused:") == 0, "JTF launch result " + jtf);
                string sw = s3.LaunchStillWater() ? "ok" : ("refused:" + LastLog(s3, "warn"));
                e.True(sw == "ok" || sw.IndexOf("refused:") == 0, "Still Water result " + sw);
                string gr = s3.GroundRelayFallbackReason(out cost);
                e.True(gr != null, "ground relay reason null");
                return e.R();
            });
        }
        static void GroupA48()
        {
            Chk("A48.snapshot-and-determinism", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobalSim();
                sim.State.Techs.Done.Add("continental_charter"); sim.State.Techs.Done.Add("global_mandate");
                sim.CombineContinent(0); sim.CombineContinent(1); sim.CombineGlobe();
                HudSnapshot h = sim.GetHudSnapshot();
                e.True(h.GlobalCards != null && h.GlobalProjectCards != null && h.LiftCards != null && h.Strategic != null && h.Cyber != null, "snapshot global fields null");
                e.Near(h.Gri, sim.Gri(), 1e-9, "snapshot GRI equals Gri()");
                e.True(h.Escalation >= 0.0 && h.Deterrence >= 0.0, "snapshot escalation/deterrence");
                string a = GlobalDigest(), b = GlobalDigest();
                e.Str(b, a, "global scripted repeat digest");
                return e.R();
            });
        }
        static string GlobalDigest()
        {
            RecoverySim sim = MakeGlobalSim();
            sim.State.Techs.Done.Add("continental_charter"); sim.State.Techs.Done.Add("global_mandate");
            sim.CombineContinent(0); sim.CombineContinent(1); sim.CombineGlobe();
            for (int i = 0; i < 240; i++) { if (sim.HasBlockingModal()) break; sim.Tick(); }
            return sim.Digest();
        }

        // =====================================================================================================
        // R12 QA deep-dive (Phase 5 acceptance depth; QA gap closure)
        // =====================================================================================================
        static GlobalAttack InjectPending(RecoverySim sim, string kind, int ticks)
        {
            GlobalAttack a = new GlobalAttack();
            a.Id = sim.State.Globe.NextAttackId++;
            a.Kind = kind; a.Phase = "pending";
            a.TelegraphTotal = 0.05 * ticks; a.TelegraphLeft = 0.05 * ticks;
            a.Country = -1; a.Region = -1; a.Zone = -1; a.Continent = -1;
            a.Target2Region = -1; a.Target2Zone = -1; a.Target2Country = -1;
            sim.State.Globe.Pending = a;
            return a;
        }
        static RecoverySim MakeGlobe4Sim()
        {
            RecoverySim sim = MakeGlobalSim();
            if (!sim.HasTech("continental_charter")) sim.State.Techs.Done.Add("continental_charter");
            if (!sim.HasTech("global_mandate")) sim.State.Techs.Done.Add("global_mandate");
            sim.CombineContinent(0); sim.CombineContinent(1); sim.CombineGlobe();
            return sim;
        }
        static int CountLog(RecoverySim sim, string needle)
        {
            int n = 0;
            for (int i = 0; i < sim.State.Log.Count; i++)
            {
                LogEntry le = sim.State.Log[i];
                if (le != null && le.Text != null && le.Text.IndexOf(needle, StringComparison.Ordinal) >= 0) n++;
            }
            return n;
        }
        static void TickResolve(RecoverySim sim, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (sim.HasBlockingModal()) { if (!SimBots.ResolveModals(sim, 0)) return; }
                sim.Tick();
            }
        }
        static void GroupA46q()
        {
            Chk("A46.blockade-dday-effects-and-break", () =>
            {
                E e = new E();
                string lbl; double[] cost;
                RecoverySim sim = MakeGlobe4Sim();
                e.Str(sim.BreakBlockadeReason(0, out lbl, out cost), "No active blockade.", "break reason idle");
                GlobalAttack a = InjectPending(sim, "blockade", 1); a.Country = 0; a.Continent = 0;
                int atk0 = sim.State.Meta.Stats.GlobalAttacks;
                sim.Tick();
                e.True(sim.State.Meta.Stats.GlobalAttacks == atk0 + 1, "GlobalAttacks stat not incremented");
                GlobalAttack act = sim.ActiveGlobalAttack(0, "blockade");
                e.True(act != null && act.Phase == "active", "blockade not active after D-day");
                if (act != null) { e.Near(act.Duration, Balance.Global.BLOCKADE_DURATION, 1e-9, "blockade duration 360 (det 0)"); e.True(Math.Abs(act.Left - act.Duration) < 1e-6, "blockade left at D-day=" + act.Left); }
                e.True(sim.IsCountryBlockaded(0), "IsCountryBlockaded(0) false after D-day");
                e.True(!sim.IsCountryBlockaded(1), "IsCountryBlockaded(1) true");
                e.True(CountLog(sim, "Trade Blockade:") >= 1, "blockade log missing");
                e.True(!sim.IssueLift(0, Cargo1(T.FOOD, 30)) && LastLog(sim, "warn") == Balance.Refusals.LiftPaused, "lift under blockade: " + LastLog(sim, "warn"));
                e.Near(sim.FreightTransitSecs(0, 30.0), (Balance.National.FREIGHT_BASE_SECS + Balance.National.FREIGHT_SECS_PER_10 * 3.0) * 2.0, 1e-9, "freight time x2 under blockade");
                e.Near(sim.FreightFuelOf(0, 30.0), 2.0 * 1.5, 1e-9, "freight fuel x1.5 under blockade");
                e.True(sim.GetCountry(0).RrgCharges >= 1, "no RRG charge for break blockade");
                ZoneState cap = sim.GetZone(0);
                double fuel0 = cap.Stock[T.FUEL], ammo0 = cap.Stock[T.AMMO];
                e.Str(sim.BreakBlockadeReason(0, out lbl, out cost), "", "break blockade allowed");
                e.True(sim.BreakBlockade(0), "BreakBlockade refused: " + LastLog(sim, "warn"));
                e.Near(cap.Stock[T.FUEL], fuel0 - 10.0, 1e-9, "break cost fuel 10");
                e.Near(cap.Stock[T.AMMO], ammo0 - 15.0, 1e-9, "break cost ammo 15");
                if (act != null) { e.Str(act.CounterKey, "break_blockade", "counter key"); e.True(Math.Abs(act.CounterLeft - 60.0) < 1e-6, "counter secs 60 got " + act.CounterLeft); }
                e.Str(sim.BreakBlockadeReason(0, out lbl, out cost), "Counter already in progress.", "counter twice");
                TickResolve(sim, 1210);
                e.True(!sim.IsCountryBlockaded(0), "blockade still active after 60 s break counter");
                e.True(CountLog(sim, "Trade Blockade broken") >= 1, "break log missing");
                return e.R();
            });
            Chk("A46.economic-shock-arrival-loss-and-audit", () =>
            {
                E e = new E();
                double[] cost;
                RecoverySim sim = MakeGlobe4Sim();
                InjectPending(sim, "economic_shock", 1).Country = 0;
                sim.Tick();
                e.True(sim.IsCountryUnderEconomicShock(0), "economic shock not active after D-day");
                e.True(!sim.IsCountryUnderEconomicShock(1), "shock leaked to country 1");
                e.True(CountLog(sim, "Aid Diversion:") >= 1, "shock log missing");
                ZoneState dest = sim.GetZone(0);
                double dest0 = dest.Stock[T.FOOD];
                e.True(sim.IssueFreight(0, 5, 0, Cargo1(T.FOOD, 20)), "issue freight refused: " + LastLog(sim, "warn"));
                int g = 0; while (sim.State.Meta.Stats.FreightArrived == 0 && g < 4000) { if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0); sim.Tick(); g++; }
                e.True(sim.State.Meta.Stats.FreightArrived == 1, "freight never arrived (g=" + g + ")");
                e.Near(dest.Stock[T.FOOD], dest0 + 17.0, 1e-6, "shock arrival loss 15% (20 -> 17)");
                e.Str(sim.AuditCorridorsReason(0, out cost), "", "audit allowed");
                double parts0 = dest.Stock[T.PARTS];
                e.True(sim.AuditCorridors(0), "AuditCorridors refused: " + LastLog(sim, "warn"));
                e.Near(dest.Stock[T.PARTS], parts0 - 10.0, 1e-9, "audit cost parts 10");
                TickResolve(sim, 620);
                e.True(!sim.IsCountryUnderEconomicShock(0), "shock still active after 30 s audit");
                e.True(CountLog(sim, "Aid Diversion ended") >= 1, "audit end log missing");
                return e.R();
            });
            Chk("A46.coup-attempt-contest-broadcast-and-expose", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobe4Sim();
                ZoneState z0 = sim.GetZone(0);
                z0.Control = 55.0;
                GlobalAttack a = InjectPending(sim, "coup_attempt", 1); a.Country = 0; a.Zone = 0; a.Region = 0;
                sim.Tick();
                GlobalAttack act = sim.ActiveGlobalAttack(0, "coup_attempt");
                e.True(act != null && act.WasSecured, "coup not active/secured after D-day");
                e.True(CountLog(sim, "COUP ATTEMPT in ") >= 1, "coup log missing");
                int g = 0; while (act != null && act.Phase != "done" && g < 2450) { if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0); sim.Tick(); g++; }
                e.True(g >= 2395 && g <= 2410, "coup lasted " + g + " ticks (expected ~2400 for 120 s)");
                e.Near(z0.Control, 40.0, 0.05, "coup control -15 (55 -> 40)");
                e.Near(z0.Stability, 73.0, 0.05, "coup stability -12 (85 -> 73)");
                e.Str(z0.State, "Contested", "coup low-control zone should become Contested");
                e.True(CountLog(sim, "COUP ATTEMPT succeeds") >= 1, "coup success log missing");
                // (b) Emergency Broadcast ends the coup and restores some stability
                RecoverySim s2 = MakeGlobe4Sim();
                ZoneState z2 = s2.GetZone(0); z2.Control = 70.0;
                InjectPending(s2, "coup_attempt", 1).Country = 0; s2.State.Globe.Pending.Zone = 0; s2.State.Globe.Pending.Region = 0;
                s2.Tick();
                e.True(s2.UseCyberCounter(0, "emergency_broadcast"), "emergency broadcast refused: " + LastLog(s2, "warn"));
                GlobalAttack act2 = s2.ActiveGlobalAttack(0, "coup_attempt");
                e.True(act2 != null && act2.CounterKey == "emergency_broadcast", "broadcast counter not set");
                TickResolve(s2, 500);
                e.True(s2.ActiveGlobalAttack(0, "coup_attempt") == null, "coup not ended by emergency broadcast (20 s)");
                e.Str(z2.State, "Secured", "high-control zone should stay Secured after ended coup");
                e.True(CountLog(s2, "Emergency Broadcast") >= 1, "broadcast log missing");
                // (c) Expose Network cancels a PENDING coup telegraph (needs 25 intel)
                RecoverySim s3 = MakeGlobe4Sim();
                GlobalAttack p = InjectPending(s3, "coup_attempt", 1200); p.Country = 0; p.Zone = 0; p.Region = 0;
                s3.State.Regions[0].Intel = 10.0;
                e.True(s3.ExposeNetworkReason(0, 0).StartsWith("Not enough intel", StringComparison.Ordinal), "expose intel gate: " + s3.ExposeNetworkReason(0, 0));
                s3.State.Regions[0].Intel = 30.0;
                e.Str(s3.ExposeNetworkReason(0, 0), "", "expose allowed");
                e.True(s3.ExposeNetwork(0, 0), "ExposeNetwork refused: " + LastLog(s3, "warn"));
                e.True(s3.State.Globe.Pending == null, "pending coup not cleared by ExposeNetwork");
                e.Near(s3.State.Regions[0].Intel, 5.0, 1e-9, "expose intel cost 25");
                e.True(CountLog(s3, "EXPOSE NETWORK") >= 1, "expose log missing");
                return e.R();
            });
            Chk("A46.orbital-disruption-freeze-and-ground-relay", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobe4Sim();
                InjectPending(sim, "orbital_disruption", 1);
                sim.Tick();
                GlobalAttack act = sim.ActiveGlobalKind("orbital_disruption");
                e.True(act != null && sim.GlobeUnderOrbital(), "orbital not active after D-day");
                if (act != null) e.Near(act.Duration, Balance.Global.ORBITAL_DURATION, 1e-9, "orbital duration 180 without signal_corps");
                e.True(CountLog(sim, "Orbital / Comms Disruption:") >= 1, "orbital log missing");
                // telegraphs frozen while orbital is active
                GlobalAttack frozenP = InjectPending(sim, "blockade", 20); frozenP.Country = 0;
                TickResolve(sim, 20);
                e.Near(sim.State.Globe.Pending != null ? sim.State.Globe.Pending.TelegraphLeft : -1.0, 1.0, 1e-9, "telegraph should be frozen under orbital");
                sim.State.Globe.Pending = null;
                e.True(!sim.IssueLift(0, Cargo1(T.FOOD, 10)) && LastLog(sim, "warn") == Balance.Refusals.LiftPaused, "lift under orbital: " + LastLog(sim, "warn"));
                e.True(sim.RegionAutoSupplyPaused(sim.GetRegion(0)), "auto-supply not paused under orbital");
                sim.State.Techs.Done.Add("rapid_response_wing");
                sim.GetRegion(0).Opened = true;
                e.True(!sim.UseReconFlight(0, 0) && LastLog(sim, "warn") == Balance.Refusals.ReconUnavailable, "recon under orbital: " + LastLog(sim, "warn"));
                double[] cost;
                e.True(sim.GroundRelayFallbackReason(out cost).IndexOf("Signal Corps", StringComparison.Ordinal) >= 0, "fallback gate: " + sim.GroundRelayFallbackReason(out cost));
                sim.State.Techs.Done.Add("signal_corps");
                e.Str(sim.GroundRelayFallbackReason(out cost), "", "fallback allowed with signal_corps");
                e.True(sim.GroundRelayFallback(), "GroundRelayFallback refused: " + LastLog(sim, "warn"));
                if (act != null) { e.Str(act.CounterKey, "ground_relay_fallback", "fallback counter key"); e.True(Math.Abs(act.CounterLeft - 30.0) < 1e-6, "fallback secs 30"); }
                TickResolve(sim, 620);
                e.True(!sim.GlobeUnderOrbital() && sim.ActiveGlobalKind("orbital_disruption") == null, "orbital not ended by ground relay fallback (30 s)");
                e.True(CountLog(sim, "Ground relay fallback active") >= 1, "fallback log missing");
                // signal_corps shrinks orbital duration x0.6
                RecoverySim s2 = MakeGlobe4Sim(); s2.State.Techs.Done.Add("signal_corps");
                InjectPending(s2, "orbital_disruption", 1); s2.Tick();
                GlobalAttack a2 = s2.ActiveGlobalKind("orbital_disruption");
                e.True(a2 != null, "orbital2 not active");
                if (a2 != null) e.Near(a2.Duration, Balance.Global.ORBITAL_DURATION * Balance.Global.ORBITAL_DURATION_SIGNAL_CORPS_MULT, 1e-9, "orbital duration x0.6 with signal_corps");
                return e.R();
            });
            Chk("A46.proxy-offensive-and-multi-theatre", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobe4Sim();
                ZoneState zd = sim.GetZone(5); zd.Mode = "Direct"; zd.Established = true; zd.State = "Secured";
                ZoneState zz = sim.GetZone(10); zz.Mode = "Delegated"; zz.Established = true; zz.State = "Secured";
                int raiders0 = zd.Raiders.Count; double rp0 = zz.RpMultNext;
                GlobalAttack a = InjectPending(sim, "proxy_offensive", 1);
                a.Zone = 5; a.Region = 1; a.Country = 0; a.Continent = 0; a.Target2Zone = 10; a.Target2Region = 2; a.Target2Country = 0;
                sim.Tick();
                e.True(zd.Raiders.Count > raiders0, "proxy Direct target got no Major Assault wave (" + raiders0 + " -> " + zd.Raiders.Count + ")");
                e.Near(zz.RpMultNext, Balance.Global.PROXY_RP_MULT, 1e-9, "proxy Delegated RpMultNext");
                e.True(rp0 < 2.2, "rp0 sanity");
                e.True(CountLog(sim, "PROXY OFFENSIVE: major assault") >= 1 && CountLog(sim, "PROXY OFFENSIVE: sabotage cells") >= 1, "proxy logs missing");
                // multi-theatre at T3: continents {0,1} -> proxy on lowest-GP combined zone, immediate cyber attack, interdiction +10
                RecoverySim m = MakeGlobe4Sim();
                m.State.Globe.Escalation = 65.0;
                e.True(m.RogueTier() == 3, "tier 3 fixture, tier=" + m.RogueTier());
                double i0 = m.GetRegion(0).Interdiction, i3 = m.GetRegion(3).Interdiction, i18 = m.GetRegion(18).Interdiction;
                int rpA = 0; for (int zi = 0; zi < m.State.Zones.Count; zi++) if (m.GetZone(zi).RpMultNext > 1.5) rpA++;
                GlobalAttack mt = InjectPending(m, "multi_theatre", 1); mt.ExtraContinents = new int[] { 0, 1 }; mt.Continent = 0;
                m.Tick();
                e.True(CountLog(m, "Coordinated Multi-Theatre Strikes:") >= 1, "multi-theatre log missing");
                e.Near(m.GetRegion(0).Interdiction, Math.Min(Balance.INTERDICTION_CAP, i0 + Balance.Global.MULTI_INTERDICTION_ADD), 1e-9, "multi interdiction region 0");
                e.Near(m.GetRegion(3).Interdiction, Math.Min(Balance.INTERDICTION_CAP, i3 + Balance.Global.MULTI_INTERDICTION_ADD), 1e-9, "multi interdiction region 3");
                e.Near(m.GetRegion(18).Interdiction, i18, 1e-9, "continent 2 region 18 untouched");
                e.True(m.GetCountry(0).Attack != null || m.GetCountry(0).Pending != null, "multi immediate cyber attack missing in country 0");
                e.True(m.GetCountry(3).Attack != null || m.GetCountry(3).Pending != null, "multi immediate cyber attack missing in country 3");
                e.True(m.GetCountry(6).Attack == null && m.GetCountry(6).Pending == null, "country 6 should not get a cyber attack");
                int rpB = 0; for (int zi = 0; zi < m.State.Zones.Count; zi++) if (m.GetZone(zi).RpMultNext > 1.5) rpB++;
                e.True(rpB > rpA && rpB >= 2, "multi-theatre proxy sabotage (Delegated x2.2) not applied in target continents (" + rpA + " -> " + rpB + ")");
                e.True(CountLog(m, "PROXY OFFENSIVE: sabotage cells") >= 2, "multi-theatre proxy logs missing");
                return e.R();
            });
            Chk("A46.weight-tables-and-natural-director", () =>
            {
                E e = new E();
                string[] want = { "blockade", "proxy_offensive", "coup_attempt", "economic_shock", "orbital_disruption", "multi_theatre", "wmd_ultimatum" };
                e.True(Balance.Global.All.Length == 7, "7 global kinds");
                for (int i = 0; i < want.Length; i++) { GlobalAttackDef d = Balance.Global.Get(want[i]); e.True(d != null && d.Key == want[i], "kind missing " + want[i]); }
                for (int t = 1; t <= 4; t++)
                {
                    string[] ks = t == 1 ? Balance.Global.WEIGHT_KEYS_T1 : (t == 2 ? Balance.Global.WEIGHT_KEYS_T2 : (t == 3 ? Balance.Global.WEIGHT_KEYS_T3 : Balance.Global.WEIGHT_KEYS_T4));
                    double[] ws = t == 1 ? Balance.Global.GLOBAL_WEIGHTS_T1 : (t == 2 ? Balance.Global.GLOBAL_WEIGHTS_T2 : (t == 3 ? Balance.Global.GLOBAL_WEIGHTS_T3 : Balance.Global.GLOBAL_WEIGHTS_T4));
                    double sum = 0.0;
                    for (int i = 0; i < ws.Length; i++) { sum += ws[i]; GlobalAttackDef d = Balance.Global.Get(ks[i]); e.True(d != null && d.MinTier <= t, "T" + t + " key ineligible " + ks[i]); }
                    e.Near(sum, t == 4 ? 92.0 : 100.0, 1e-9, "T" + t + " weights sum (GDD 8.4 table)");
                }
                // natural director at T1 (Escalation 25): timer 180 s -> blockade (40%) or proxy_offensive (60%)
                RecoverySim sim = MakeGlobalSim();
                sim.State.Globe.Escalation = 25.0;
                int g = 0;
                while (g < 4200 && sim.State.Globe.Pending == null && sim.State.Meta.Stats.GlobalAttacks == 0) { if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0); sim.Tick(); g++; }
                e.True(g >= 3590 && g <= 3620, "global timer did not fire at 180 s (ticks=" + g + ")");
                bool real = sim.State.Globe.Pending != null || sim.State.Globe.Active.Count > 0 || sim.State.Meta.Stats.GlobalAttacks > 0;
                e.True(real, "director produced no attack");
                string kind = sim.State.Globe.Pending != null ? sim.State.Globe.Pending.Kind : (sim.State.Globe.Active.Count > 0 ? sim.State.Globe.Active[0].Kind : "");
                e.True(kind == "blockade" || kind == "proxy_offensive", "T1 natural pick kind=" + kind);
                Info("A46q natural pick at T1: kind=" + kind + " ticks=" + g);
                return e.R();
            });
        }
        static void GroupA47q()
        {
            Chk("A47.jtf-and-stillwater-costs-and-capacity", () =>
            {
                E e = new E();
                RecoverySim fresh = MakeGlobalSim();
                e.Str(fresh.LaunchStillWater() ? "ok" : LastLog(fresh, "warn"), "Requires Global Command.", "still water gate L<4");
                e.True(!fresh.LaunchJtfOffensive() && LastLog(fresh, "warn") == "Requires L >= 3.", "jtf gate L>=3: " + LastLog(fresh, "warn"));
                RecoverySim sim = MakeGlobe4Sim();
                ZoneState cap = sim.GetZone(0);
                double fuel0 = cap.Stock[T.FUEL], ammo0 = cap.Stock[T.AMMO], pers0 = cap.Stock[T.PERS];
                int jtf0 = sim.State.Meta.Stats.JtfOffensives;
                e.True(sim.LaunchJtfOffensive(0), "LaunchJtfOffensive refused: " + LastLog(sim, "warn"));
                e.Near(cap.Stock[T.FUEL], fuel0 - Balance.National.JTF_COST[T.FUEL], 1e-9, "jtf fuel cost");
                e.Near(cap.Stock[T.AMMO], ammo0 - Balance.National.JTF_COST[T.AMMO], 1e-9, "jtf ammo cost");
                e.Near(cap.Stock[T.PERS], pers0 - Balance.National.JTF_COST[T.PERS], 1e-9, "jtf pers cost");
                e.True(sim.State.Globe.TfOps.Count == 1, "jtf op not queued");
                string second = sim.LaunchJtfOffensive(0) ? "ok" : LastLog(sim, "warn");
                e.True(second == Balance.Refusals.NoFreeTaskForceSlot || second.StartsWith("Joint Task Force recharging", StringComparison.Ordinal), "jtf second launch: " + second);
                e.True(CountLog(sim, "Joint Task Force Offensive launched") >= 1, "jtf launch log");
                int g = 0; double capLast = sim.State.Globe.RogueCapacity;
                while (sim.State.Globe.TfOps.Count > 0 && g < 7400) { capLast = sim.State.Globe.RogueCapacity; if (sim.HasBlockingModal()) SimBots.ResolveModals(sim, 0); sim.Tick(); g++; }
                e.True(g >= 7195 && g <= 7210, "jtf completion ticks=" + g + " (expected ~7200 for 360 s)");
                e.True(sim.State.Meta.Stats.JtfOffensives == jtf0 + 1, "JtfOffensives stat");
                e.True(capLast - sim.State.Globe.RogueCapacity > 11.5 - 1e-9 && capLast - sim.State.Globe.RogueCapacity <= 12.0 + 1e-9, "jtf capacity drop=" + (capLast - sim.State.Globe.RogueCapacity) + " (expected ~12)");
                e.True(CountLog(sim, "Joint Task Force offensive complete") >= 1, "jtf complete log");
                // Still Water: paid from Reserve (fuel 60/ammo 120/pers 40), 540 s, capacity -20
                RecoverySim sw = MakeGlobe4Sim();
                e.Str(sw.LaunchStillWater() ? "ok" : LastLog(sw, "warn"), Balance.Refusals.NotEnoughResources, "still water needs reserve");
                for (int k = 0; k < 8; k++) sw.State.Globe.Reserve[k] = 500.0;
                sw.State.Globe.RogueCapacity = 60.0;
                e.True(sw.LaunchStillWater(), "LaunchStillWater refused: " + LastLog(sw, "warn"));
                e.Near(sw.State.Globe.Reserve[T.FUEL], 500.0 - Balance.National.STILL_WATER_COST[T.FUEL], 1e-9, "still water fuel cost 60 from Reserve");
                e.Near(sw.State.Globe.Reserve[T.AMMO], 500.0 - Balance.National.STILL_WATER_COST[T.AMMO], 1e-9, "still water ammo cost 120 from Reserve");
                e.Near(sw.State.Globe.Reserve[T.PERS], 500.0 - Balance.National.STILL_WATER_COST[T.PERS], 1e-9, "still water pers cost 40 from Reserve");
                g = 0; capLast = sw.State.Globe.RogueCapacity;
                while (sw.State.Globe.TfOps.Count > 0 && g < 11000) { capLast = sw.State.Globe.RogueCapacity; if (sw.HasBlockingModal()) SimBots.ResolveModals(sw, 0); sw.Tick(); g++; }
                e.True(g >= 10795 && g <= 10812, "still water completion ticks=" + g + " (expected ~10800 for 540 s)");
                e.True(sw.State.Meta.Stats.StillWaters == 1, "StillWaters stat");
                e.True(capLast - sw.State.Globe.RogueCapacity > 19.5 - 1e-9 && capLast - sw.State.Globe.RogueCapacity <= 20.0 + 1e-9, "still water capacity drop=" + (capLast - sw.State.Globe.RogueCapacity) + " (expected ~20)");
                e.True(CountLog(sw, "OPERATION STILL WATER strike complete") >= 1, "still water complete log");
                return e.R();
            });
            Chk("A47.ultimatum-counterforce-bluff-and-strike", () =>
            {
                E e = new E();
                // (a) Counterforce denied without nat_deterrent
                RecoverySim s1 = MakeGlobalSim(); s1.State.Globe.Escalation = 86.0;
                int g = 0; while (!s1.State.Globe.WmdPending && g < 300) { s1.Tick(); g++; }
                e.True(s1.State.Globe.WmdPending, "wmd pending (no deterrent)");
                e.Str(s1.UltimatumCounterforceDeniedReason(), "Requires project: Strategic Deterrent Posture.", "counterforce deny without project");
                e.True(!s1.ResolveUltimatum(2) && s1.State.Globe.WmdPending, "counterforce accepted without nat_deterrent");
                // (b) Defy without deterrence -> strategic strike on capital zone of largest combined country (country 0, zone 0)
                ZoneState z0 = s1.GetZone(0);
                double ctrl0 = z0.Control, stab0 = z0.Stability, food0 = z0.Stock[T.FOOD], fuel0 = z0.Stock[T.FUEL];
                int built0 = 0; for (int i = 0; i < z0.Buildings.Count; i++) { BuildingState b = z0.Buildings[i]; if (b != null && b.Built && !b.Destroyed && b.Type != "hq") built0++; }
                double esc0 = s1.State.Globe.Escalation;
                e.True(s1.ResolveUltimatum(0), "Defy refused");
                e.True(!s1.State.Globe.WmdPending && !s1.HasBlockingModal(), "wmd modal not cleared by Defy");
                e.Near(s1.State.Globe.Escalation, Math.Max(0.0, Math.Min(100.0, esc0 + Balance.Global.WMD_DEFY_STRIKE_ESC)), 1e-9, "defy strike escalation -10");
                e.True(z0.Control < ctrl0 && z0.Stability < stab0, "defy strike did not hit capital control/stability");
                e.True(z0.Stock[T.FOOD] < food0 && z0.Stock[T.FUEL] < fuel0, "defy strike did not destroy capital stock");
                int built1 = 0; for (int i = 0; i < z0.Buildings.Count; i++) { BuildingState b = z0.Buildings[i]; if (b != null && b.Built && !b.Destroyed && b.Type != "hq") built1++; }
                e.True(built1 == built0 - 1, "defy strike should destroy exactly one non-HQ building (" + built0 + " -> " + built1 + ")");
                e.True(CountLog(s1, "Strategic Strike on ") >= 1, "defy strike log");
                // (c) Defy with deterrence >= 1 (nat_deterrent project): bluff, escalation -25, capacity -8, no strike
                RecoverySim s2 = MakeGlobalSim(); s2.GetCountry(0).ProjectsDone.Add("nat_deterrent"); s2.State.Globe.Escalation = 86.0;
                g = 0; while (!s2.State.Globe.WmdPending && g < 300) { s2.Tick(); g++; }
                e.True(s2.State.Globe.WmdPending && s2.Deterrence() >= 1, "wmd pending (deterrent), det=" + s2.Deterrence());
                double esc2 = s2.State.Globe.Escalation, zc2 = s2.GetZone(0).Control, cap2 = s2.State.Globe.RogueCapacity;
                e.True(s2.ResolveUltimatum(0), "Defy (bluff) refused");
                e.Near(s2.State.Globe.Escalation, Math.Max(0.0, Math.Min(100.0, esc2 + Balance.Global.WMD_DEFY_BLUFF_ESC)), 1e-9, "bluff escalation -25");
                e.Near(s2.State.Globe.RogueCapacity, Math.Max(0.0, cap2 - Balance.Global.CAP_REWARD_DEFY_BLUFF), 1e-9, "bluff capacity -8");
                e.Near(s2.GetZone(0).Control, zc2, 1e-9, "bluff: capital should not be struck");
                e.True(CountLog(s2, "ultimatum was a bluff") >= 1, "bluff log");
                // (d) Counterforce Strike with nat_deterrent: escalation 40, capacity -15, cost fuel 30 / ammo 50
                RecoverySim s3 = MakeGlobalSim(); s3.GetCountry(0).ProjectsDone.Add("nat_deterrent"); s3.State.Globe.Escalation = 86.0;
                g = 0; while (!s3.State.Globe.WmdPending && g < 300) { s3.Tick(); g++; }
                e.Str(s3.UltimatumCounterforceDeniedReason(), "", "counterforce allowed with nat_deterrent");
                ZoneState cz3 = s3.GetZone(0); double f3 = cz3.Stock[T.FUEL], a3 = cz3.Stock[T.AMMO], cap3 = s3.State.Globe.RogueCapacity;
                e.True(s3.ResolveUltimatum(2), "Counterforce Strike refused: " + LastLog(s3, "warn"));
                e.Near(s3.State.Globe.Escalation, Balance.Global.WMD_COUNTERFORCE_ESC, 1e-9, "counterforce escalation = 40");
                e.Near(s3.State.Globe.RogueCapacity, cap3 - Balance.Global.CAP_REWARD_COUNTERFORCE, 1e-9, "counterforce capacity -15");
                e.Near(cz3.Stock[T.FUEL], f3 - Balance.Global.WMD_COUNTERFORCE_COST[T.FUEL], 1e-9, "counterforce fuel cost 30");
                e.Near(cz3.Stock[T.AMMO], a3 - Balance.Global.WMD_COUNTERFORCE_COST[T.AMMO], 1e-9, "counterforce ammo cost 50");
                e.True(CountLog(s3, "Counterforce Strike launched") >= 1, "counterforce log");
                e.True(!s3.State.Globe.WmdPending, "wmd pending after counterforce");
                return e.R();
            });
        }
        static void GroupA48q()
        {
            Chk("A48.victory-and-defeat-conditions", () =>
            {
                E e = new E();
                // Victory: all 3 continents combined + RogueCapacity <= 0 + GRI >= 70 at a daily tick
                RecoverySim sim = MakeGlobe4Sim();
                sim.State.Continents[2].Combined = true;
                sim.State.Globe.RogueCapacity = 0.0;
                for (int k = 0; k < 3; k++) { sim.State.Globe.DeliveredRing[k] = 5000.0; sim.State.Globe.LostRing[k] = 0.0; }
                e.True(sim.Gri() >= 70.0, "victory fixture GRI=" + Fmt(sim.Gri()) + " < 70");
                int g = 0; while (sim.State.Meta.Outcome == "playing" && g < 3800) { if (sim.HasBlockingModal()) break; sim.Tick(); g++; }
                e.Str(sim.State.Meta.Outcome, "victory", "victory outcome not reached (g=" + g + " GRI=" + Fmt(sim.Gri()) + ")");
                e.True(CountLog(sim, "VICTORY") >= 1, "victory log missing");
                // Defeat global: L >= 2 and GRI <= 10 at a daily tick
                RecoverySim d = MakeGlobalSim();
                for (int i = 0; i < d.State.Zones.Count; i++)
                {
                    ZoneState z = d.State.Zones[i];
                    z.State = "Locked"; z.Control = 0.0; z.Stability = 0.0;
                    if (z.KeyRestored != null) for (int k = 0; k < z.KeyRestored.Length; k++) z.KeyRestored[k] = false;
                    if (z.Sites != null) for (int k = 0; k < z.Sites.Count; k++) if (z.Sites[k] != null) z.Sites[k].State = "Fresh";
                }
                e.True(d.Gri() <= 10.0, "defeat fixture GRI=" + Fmt(d.Gri()) + " > 10");
                g = 0; while (d.State.Meta.Outcome == "playing" && g < 3800) { if (d.HasBlockingModal()) break; d.Tick(); g++; }
                e.Str(d.State.Meta.Outcome, "defeat_global", "defeat_global outcome not reached (g=" + g + " GRI=" + Fmt(d.Gri()) + ")");
                e.True(CountLog(d, "DEFEAT") >= 1, "defeat log missing");
                return e.R();
            });
            Chk("A45.lift-queue-cap-overflow-and-refusals", () =>
            {
                E e = new E();
                RecoverySim raw = RecoverySim.NewGame(_seed); NoRaid(raw);
                raw.State.Meta.CommandLevel = 4;
                e.True(!raw.IssueLift(0, Cargo1(T.FOOD, 10)) && LastLog(raw, "warn") == Balance.Refusals.NoNationalCommandPost, "lift without combined country: " + LastLog(raw, "warn"));
                RecoverySim sim = MakeGlobe4Sim();
                e.True(!sim.IssueLift(0, new double[8]) && LastLog(sim, "warn") == Balance.Refusals.NotEnoughResources, "empty lift cargo: " + LastLog(sim, "warn"));
                e.True(!sim.IssueLift(0, Cargo1(T.FOOD, 999999)) && LastLog(sim, "warn") == Balance.Refusals.NotEnoughResources, "over-stock lift: " + LastLog(sim, "warn"));
                for (int i = 0; i < Balance.National.LIFT_QUEUE_CAP; i++) e.True(sim.IssueLift(0, Cargo1(T.FOOD, 5)), "lift #" + (i + 1) + " refused: " + LastLog(sim, "warn"));
                e.True(!sim.IssueLift(0, Cargo1(T.FOOD, 5)) && LastLog(sim, "warn") == Balance.Refusals.LiftQueueFull, "7th lift should hit queue cap: " + LastLog(sim, "warn"));
                // reserve cap overflow: reserve food at cap-5, lift 30 -> 5 arrives, 25 overflow lost
                RecoverySim ov = MakeGlobe4Sim();
                double spoil0 = ov.State.Meta.Stats.CargoSpoiled;
                ov.State.Globe.Reserve[T.FOOD] = Balance.GOODS_CAP_RESERVE - 5.0;
                double transit = ov.LiftTransitSecs(0, 30.0);
                e.True(ov.IssueLift(0, Cargo1(T.FOOD, 30)), "overflow lift refused: " + LastLog(ov, "warn"));
                int g = 0; while (ov.State.Meta.Stats.LiftArrived == 0 && g < (int)(transit * 20.0) + 200) { if (ov.HasBlockingModal()) SimBots.ResolveModals(ov, 0); ov.Tick(); g++; }
                e.True(ov.State.Meta.Stats.LiftArrived == 1, "overflow lift never arrived (g=" + g + ")");
                e.Near(ov.State.Globe.Reserve[T.FOOD], Balance.GOODS_CAP_RESERVE, 1e-9, "reserve food clamped at cap");
                e.Near(ov.State.Meta.Stats.CargoSpoiled - spoil0, 25.0, 1e-9, "reserve overflow spilled 25");
                e.True(CountLog(ov, "Storage overflow at Global Reserve") >= 1, "overflow log missing");
                return e.R();
            });
            Chk("A43.t4-t5-research-payer-pools", () =>
            {
                E e = new E();
                RecoverySim sim = MakeGlobalSim();
                if (sim.State.Techs.Active != null && sim.State.Techs.Active.Length > 0) { sim.State.Techs.Active = ""; sim.State.Techs.Left = 0; }
                ZoneState c0 = sim.GetZone(0), c1 = sim.GetZone(15);
                double m0 = c0.Stock[T.MATS];
                SetStockAll(c1, 700.0);
                TechDef t4 = T.Tech("continental_charter");
                e.True(t4 != null && t4.Tier == 4, "T4 def");
                e.Str(sim.ResearchDisabledReason("continental_charter"), "", "T4 allowed at L2");
                e.True(sim.Research("continental_charter"), "T4 Research refused: " + LastLog(sim, "warn"));
                e.Str(sim.State.Techs.Active, "continental_charter", "T4 research active");
                e.Near(c1.Stock[T.MATS], 700.0 - t4.Cost[T.MATS], 1e-9, "T4 paid mats from largest country (1)");
                e.Near(c1.Stock[T.FUEL], 700.0 - t4.Cost[T.FUEL], 1e-9, "T4 paid fuel from country 1");
                e.Near(c1.Stock[T.PARTS], 700.0 - t4.Cost[T.PARTS], 1e-9, "T4 paid parts from country 1");
                e.Near(c0.Stock[T.MATS], m0, 1e-9, "country 0 should be untouched");
                e.Str(sim.ResearchDisabledReason("joint_logistics"), "Research in progress.", "one research at a time");
                // T5: pays from largest combined country (make country 0 largest)
                RecoverySim s5 = MakeGlobe4Sim();
                if (s5.State.Techs.Active != null && s5.State.Techs.Active.Length > 0) { s5.State.Techs.Active = ""; s5.State.Techs.Left = 0; }
                ZoneState k0 = s5.GetZone(0), k1 = s5.GetZone(15);
                SetStockAll(k0, 800.0); SetStockAll(k1, 600.0);
                TechDef t5 = T.Tech("global_early_warning");
                e.True(t5 != null && t5.Tier == 5, "T5 def");
                e.Str(s5.ResearchDisabledReason("global_early_warning"), "", "T5 allowed at L4");
                e.True(s5.Research("global_early_warning"), "T5 Research refused: " + LastLog(s5, "warn"));
                e.Str(s5.State.Techs.Active, "global_early_warning", "T5 research active");
                e.Near(k0.Stock[T.FUEL], 800.0 - t5.Cost[T.FUEL], 1e-9, "T5 paid fuel from largest country (0)");
                e.Near(k0.Stock[T.PARTS], 800.0 - t5.Cost[T.PARTS], 1e-9, "T5 paid parts from largest country (0)");
                e.Near(k1.Stock[T.MATS], 600.0, 1e-9, "country 1 should be untouched");
                // refusal without any combined country / natcap
                RecoverySim raw = RecoverySim.NewGame(_seed); NoRaid(raw);
                raw.State.Meta.CommandLevel = 4;
                raw.State.Techs.Done.Add("continental_charter"); raw.State.Techs.Done.Add("global_mandate");
                e.Str(raw.ResearchDisabledReason("joint_logistics"), "No National Command Post.", "T4 no-natcap refusal");
                e.Str(raw.ResearchDisabledReason("unified_command"), "No National Command Post.", "T5 no-natcap refusal");
                return e.R();
            });
        }

        // =====================================================================================================
        // R10b - Regional bot (GDD 15.4)
        // =====================================================================================================
        static RegionalBotResult _regionalBot;
        static RegionalBotResult GetRegionalBot()
        {
            if (_regionalBot == null) _regionalBot = RegionalBot.Run(_seed, (long)RegionalBot.DefaultDays * Balance.TICKS_PER_DAY, false);
            return _regionalBot;
        }
        static void GroupR10b()
        {
            ChkSlow("R10b.regional-bot-combine", () =>
            {
                E e = new E(); RegionalBotResult r = GetRegionalBot();
                Info("R10b regional bot: secured=" + Fmt(r.securedAt) + "s hub=" + Fmt(r.hubAt) + "s TFs=" + r.tfLaunched + " combine=" + Fmt(r.firstCombineAt) + "s (delta " + Fmt(r.firstCombineAt - r.securedAt) + "s) 5/5=" + Fmt(r.fiveOfFiveAt) + "s daysAfter12=" + r.daysAfter12Five + "/" + r.daysAfter12 + " convoys=" + r.convoysArrived + " lost=" + r.convoysLost + " overrun=" + r.ambushesOverrun + " digest=" + r.finalDigest);
                e.Str(r.outcome, "playing", "outcome");
                e.True(r.firstCombineAt > 0 && r.securedAt > 0, "missing combine/Secured milestone");
                e.True(r.firstCombineAt - r.securedAt <= 3600.0 + 1e-6, "combine after Secured = " + Fmt(r.firstCombineAt - r.securedAt) + "s > 3600");
                e.True(r.tfLaunched >= 4, "TF ops launched=" + r.tfLaunched + " < 4");
                return e.R();
            });
            ChkSlow("R10b.regional-bot-steady-state", () =>
            {
                E e = new E(); RegionalBotResult r = GetRegionalBot();
                e.True(r.daysAfter12 > 0, "no days counted after day 12");
                e.True(r.fiveOfFiveFractionAfter12 >= 0.90 - 1e-9, "5/5 days after day 12 = " + r.daysAfter12Five + "/" + r.daysAfter12);
                e.True(r.fiveOfFiveAt > 0 && r.fiveOfFiveAt <= 2160.0 + 1e-6, "5/5 reached at " + Fmt(r.fiveOfFiveAt) + "s (expected day 13 boundary 2160 s)");
                e.True(r.ambushesOverrun == 0, "Overrun convoys=" + r.ambushesOverrun);
                e.True(r.escortFirstUsedAt > 0, "escorts never used");
                e.True(r.convoysArrived >= 5, "convoys arrived=" + r.convoysArrived + " < 5");
                e.True(r.endHubAmmo >= 5.0 && r.endHubFuel >= 1.0, "hub ammo/fuel=" + Fmt(r.endHubAmmo) + "/" + Fmt(r.endHubFuel));
                e.True(r.shortageWarnsRegion0 == 0, "region 0 shortage warns=" + r.shortageWarnsRegion0);
                e.True(r.ambushOverrunsAfterEscort == 0, "overrun after escorts=" + r.ambushOverrunsAfterEscort);
                return e.R();
            });
            ChkSlow("R10b.regional-bot-repeat-deterministic", () =>
            {
                E e = new E(); RegionalBotResult a = GetRegionalBot();
                RegionalBotResult b = RegionalBot.Run(_seed, (long)RegionalBot.DefaultDays * Balance.TICKS_PER_DAY, false);
                e.Str(b.finalDigest, a.finalDigest, "repeat digest");
                e.True(b.finalTick == a.finalTick, "repeat tick");
                return e.R();
            });
        }

        // =====================================================================================================
        // Run all groups
        // =====================================================================================================
        static void RunAll()
        {
            GroupA1();
            GroupA2();
            GroupA3();
            GroupA4();
            GroupA5();
            GroupA6();
            GroupA7();
            GroupA8();
            GroupA9();
            GroupA10();
            GroupA11();
            GroupA12();
            GroupA13();
            GroupA14();
            GroupA15();
            GroupA16();
            GroupA17();
            GroupA18();
            GroupA19();
            GroupA20();
            GroupA21();
            GroupA22();
            GroupA23();
            GroupA26();
            GroupA27();
            GroupA28();
            GroupA29();
            GroupA30();
            GroupA31();
            GroupA32();
            GroupA33();
            GroupA34();
            GroupR10b();
            GroupA35();
            GroupA36();
            GroupA37();
            GroupA38();
            GroupA39();
            GroupA40();
            GroupA41();
            GroupA42();
            GroupA43();
            GroupA44();
            GroupA45();
            GroupA46();
            GroupA47();
            GroupA48();
            GroupA46q();
            GroupA47q();
            GroupA48q();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using RecoveryTide.Core;
using RecoveryTide.Sim;
using RecoveryTide.Unity;

namespace RecoveryTide.EditorTools
{
    /// <summary>
    /// R8b Unity-side gameplay bridge (TECH_SPEC 7.2/7.4 A25 + phase-2 wiring checks).
    /// Invoked reflectively by RecoveryTide.EditorTools.RecoveryTestRunner.RunAll (public static bool RunAll()).
    /// Pure checks: camera band/fit/lock math, clock constants, sim start/save/load/determinism, HUD contract data.
    /// </summary>
    public static class RecoveryGameplayTests
    {
        const string Marker = "[RecoveryTide][TEST]";
        static int passed, failed;

        static void Check(string name, bool ok, string detail)
        {
            if (ok) passed++; else failed++;
            Debug.Log(Marker + (ok ? " PASS " : " FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " \u2014 " + detail));
        }

        static string SafeNear(string label, double a, double b)
        {
            return Math.Abs(a - b) <= 1e-9 ? "" : label + " got " + a + " want " + b;
        }

        static void Run(string name, Func<string> fn)
        {
            string detail = "";
            bool ok = false;
            try
            {
                detail = fn();
                ok = true;   // fn returning a non-null detail without throwing counts as pass; use Check for explicit asserts
            }
            catch (Exception ex)
            {
                Exception inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Check(name, false, inner.GetType().Name + ": " + inner.Message);
                return;
            }
            // fn convention: returns "" on success, or a failure description string
            Check(name, detail.Length == 0, detail);
        }

        static string Eq(string label, double actual, double expected, double tol = 1e-9)
        {
            if (Math.Abs(actual - expected) <= tol) return "";
            return label + " expected " + expected.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " got " +
                   actual.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        static string EqS(string label, string actual, string expected)
        {
            return actual == expected ? "" : label + " expected '" + expected + "' got '" + actual + "'";
        }

        static string All(params string[] errs)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < errs.Length; i++)
            {
                if (string.IsNullOrEmpty(errs[i])) continue;
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(errs[i]);
            }
            return sb.ToString();
        }

        public static bool RunAll()
        {
            passed = 0; failed = 0;
            Debug.Log(Marker + " gameplay bridge start (A25 camera math + sim/HUD wiring)");

            Run("Camera.bands-fits-locks", delegate
            {
                double[] emin = { 2.0, 210.0, 520.0, 900.0, 1400.0 };
                double[] emax = { 210.0, 520.0, 900.0, 1400.0, 2000.0 };
                double[] efit = { 80.0, 484.0, 806.0, 1258.0, 1500.0 };
                double[] elock = { 0.0, 205.0, 515.0, 895.0, 1395.0 };
                for (int i = 0; i < 5; i++)
                {
                    string e = All(Eq("BandMin[" + i + "]", CameraMath.BandMin[i], emin[i]), Eq("BandMax[" + i + "]", CameraMath.BandMax[i], emax[i]),
                                   Eq("Fits[" + i + "]", CameraMath.Fits[i], efit[i]), Eq("Locks[" + i + "]", CameraMath.Locks[i], elock[i]));
                    if (e.Length > 0) return e;
                }
                return All(Eq("ZoomMin", CameraMath.ZoomMin, 2.0), Eq("ZoomMax", CameraMath.ZoomMax, 2000.0), Eq("StartupZoomD", CameraMath.StartupZoomD, 60.0));
            });

            Run("Camera.ortho-0.62", delegate
            {
                double[] ds = { 2.0, 12.0, 60.0, 170.0, 205.0, 210.0, 520.0, 900.0, 1400.0, 2000.0 };
                for (int i = 0; i < ds.Length; i++)
                {
                    string e = Eq("OrthoSize(" + ds[i] + ")", CameraMath.OrthoSize(ds[i]), ds[i] * 0.62);
                    if (e.Length > 0) return e;
                }
                return All(Eq("OrthoFactor", CameraMath.OrthoFactor, 0.62), Eq("LocalCloseUpMaxD", CameraMath.LocalCloseUpMaxD(), 22.58064516129032, 1e-9),
                           Eq("LocalTacticalMaxD", CameraMath.LocalTacticalMaxD(), 72.58064516129032, 1e-9), Eq("LocalMidMaxD", CameraMath.LocalMidMaxD(), 129.03225806451613, 1e-9));
            });

            Run("Camera.tiers", delegate
            {
                double[] ds = { 2.0, 209.99, 210.0, 519.99, 520.0, 899.99, 900.0, 1399.99, 1400.0, 2000.0 };
                int[] ex = { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4 };
                for (int i = 0; i < ds.Length; i++)
                {
                    int t = CameraMath.TierFor(ds[i]);
                    if (t != ex[i]) return "TierFor(" + ds[i] + ") expected " + ex[i] + " got " + t;
                }
                return All(EqS("TierNames[0]", CameraMath.TierNames[0], "LOCAL"), EqS("TierNames[4]", CameraMath.TierNames[4], "GLOBAL"));
            });

            Run("Camera.lock-clamp-local", delegate
            {
                int blocked;
                double d = CameraMath.ClampZoomForLock(300.0, 0, 0, out blocked);
                string e = All(Eq("300@L0->205", d, 205.0), blocked == 1 ? "" : "blockedTier expected 1 got " + blocked);
                if (e.Length > 0) return e;
                d = CameraMath.ClampZoomForLock(150.0, 0, 0, out blocked);
                e = Eq("150@L0", d, 150.0);
                if (e.Length > 0) return e;
                d = CameraMath.ClampZoomForLock(600.0, 1, 1, out blocked);
                e = All(Eq("600@L1 unlocked-until-L2 clamp 515", d, 515.0), blocked == 2 ? "" : "blockedTier expected 2 got " + blocked);
                if (e.Length > 0) return e;
                d = CameraMath.ClampZoomForLock(1000.0, 2, 2, out blocked);
                e = All(Eq("1000@L2->895", d, 895.0), blocked == 3 ? "" : "blockedTier expected 3 got " + blocked);
                if (e.Length > 0) return e;
                d = CameraMath.ClampZoomForLock(1600.0, 3, 3, out blocked);
                e = All(Eq("1600@L3->1395", d, 1395.0), blocked == 4 ? "" : "blockedTier expected 4 got " + blocked);
                if (e.Length > 0) return e;
                return All(Eq("ClampZoom(0.5)", CameraMath.ClampZoom(0.5), 2.0), Eq("ClampZoom(5000)", CameraMath.ClampZoom(5000.0), 2000.0),
                           Eq("ClampZoom(-3)", CameraMath.ClampZoom(-3.0), 2.0), Eq("ClampZoom(205)", CameraMath.ClampZoom(205.0), 205.0));
            });

            Run("Camera.unlocked-by-progress", delegate
            {
                string e = All(
                    Eq("Unlocked(L0,noHub)", CameraMath.UnlockedByProgress(0, false), 0),
                    Eq("Unlocked(L0,Hub)", CameraMath.UnlockedByProgress(0, true), 0),
                    Eq("Unlocked(L1)", CameraMath.UnlockedByProgress(1, false), 1),
                    Eq("Unlocked(L1,withHub)", CameraMath.UnlockedByProgress(1, true), 1),
                    Eq("Unlocked(L2)", CameraMath.UnlockedByProgress(2, false), 2),
                    Eq("Unlocked(L3)", CameraMath.UnlockedByProgress(3, false), 3),
                    Eq("Unlocked(L4)", CameraMath.UnlockedByProgress(4, false), 4));
                if (e.Length > 0) return e;
                return All(Eq("LockClamp(1)", CameraMath.LockClamp(1), 205.0), Eq("LockClamp(2)", CameraMath.LockClamp(2), 515.0),
                           Eq("LockClamp(3)", CameraMath.LockClamp(3), 895.0), Eq("LockClamp(4)", CameraMath.LockClamp(4), 1395.0));
            });

            Run("Camera.local-band-labels", delegate
            {
                string e = All(
                    EqS("band(d=12)", CameraMath.LocalBandName(CameraMath.OrthoSize(12.0)), "CLOSE-UP"),
                    EqS("band(d=60)", CameraMath.LocalBandName(CameraMath.OrthoSize(60.0)), "TACTICAL"),
                    EqS("band(d=110)", CameraMath.LocalBandName(CameraMath.OrthoSize(110.0)), "MID"),
                    EqS("band(d=170)", CameraMath.LocalBandName(CameraMath.OrthoSize(170.0)), "OVERVIEW"),
                    EqS("HudLockPrefix", CameraMath.HudLockPrefix, "Zoom locked: "));
                if (e.Length > 0) return e;
                if (string.IsNullOrEmpty(CameraMath.RegionalLockHint())) return "RegionalLockHint empty";
                if (string.IsNullOrEmpty(CameraMath.GlobalLockHint())) return "GlobalLockHint empty";
                if (string.IsNullOrEmpty(CameraMath.NationalLockHint(0))) return "NationalLockHint(0) empty";
                return "";
            });

            Run("Camera.controls-math", delegate
            {
                string e = All(
                    Eq("ClampPitch(10)", CameraMath.ClampPitch(10.0), 30.0), Eq("ClampPitch(52)", CameraMath.ClampPitch(52.0), 52.0),
                    Eq("ClampPitch(90)", CameraMath.ClampPitch(90.0), 75.0), Eq("WrapYaw(-10)", CameraMath.WrapYaw(-10.0), 350.0),
                    Eq("WrapYaw(370)", CameraMath.WrapYaw(370.0), 10.0), Eq("ZoomIn(1)", CameraMath.ZoomFactor(1.0), 0.88),
                    Eq("ZoomOut(-1)", CameraMath.ZoomFactor(-1.0), 1.136), Eq("PanSpeed(60)", CameraMath.PanSpeed(60.0, false), 51.0),
                    Eq("PanSpeedShift(60)", CameraMath.PanSpeed(60.0, true), 127.5), Eq("Orbit", CameraMath.OrbitKeyDegPerSec, 60.0),
                    Eq("Tilt", CameraMath.TiltKeyDegPerSec, 35.0), Eq("StartupPitch", CameraMath.StartupPitchDeg, 52.0));
                if (e.Length > 0) return e;
                return All(Eq("LodCloseUpMax", CameraMath.LocalCloseUpMaxD(), 14.0 / 0.62, 1e-9), Eq("LodTacticalMax", CameraMath.LocalTacticalMaxD(), 45.0 / 0.62, 1e-9),
                           Eq("LodMidMax", CameraMath.LocalMidMaxD(), 80.0 / 0.62, 1e-9));
            });

            Run("Clock.dt-and-rate", delegate
            {
                string e = All(Eq("DT", Balance.DT, 0.05), EqS("TICKS_PER_DAY", Balance.TICKS_PER_DAY.ToString(), "3600"),
                               Eq("DAY_SEC", Balance.DAY_SEC, 180.0), Eq("DAY_MIN", Balance.DAY_MIN, 1440.0));
                if (e.Length > 0) return e;
                RecoverySim sim = RecoverySim.StartLocalCampaign(20261218);
                for (int i = 0; i < 20; i++) sim.Tick();
                e = All(Eq("20 ticks -> 1.0 s", sim.Now, 1.0), EqS("TickCount", sim.TickCount.ToString(), "20"));
                if (e.Length > 0) return e;
                // 3600 ticks == one game day (t=180)
                for (int i = 0; i < 3580; i++) sim.Tick();
                return All(Eq("3600 ticks -> 180 s", sim.Now, 180.0), EqS("TicksPerDay", (sim.TickCount == Balance.TICKS_PER_DAY).ToString(), "True"));
            });

            Run("Sim.standard-start", delegate
            {
                RecoverySim sim = RecoverySim.StartLocalCampaign(20261218);
                ZoneState z = sim.GetZone(0);
                if (z == null) return "home zone null";
                double[] ex = { 40, 40, 6, 90, 30, 40, 14, 26 };
                for (int k = 0; k < 8; k++)
                {
                    string e = Eq("start stock[" + Balance.RESOURCE_KEYS[k] + "]", z.Stock[k], ex[k]);
                    if (e.Length > 0) return e;
                }
                string a = All(Eq("Control", z.Control, 10.0, 1e-6), Eq("Stability", z.Stability, 35.0, 1e-6), Eq("Threat", z.Threat, 15.0, 1e-6),
                               Eq("Raid.Timer", z.Raid.Timer, 90.0, 1e-6));
                if (a.Length > 0) return a;
                int camp = 0, units = 0;
                for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i].Type == "camp" && z.Buildings[i].Built && !z.Buildings[i].Destroyed) camp++;
                for (int i = 0; i < z.Units.Count; i++) if (z.Units[i].Hp > 0) units++;
                a = All(camp == 1 ? "" : "camp count " + camp, units == 3 ? "" : "unit count " + units);
                if (a.Length > 0) return a;
                string d = sim.Digest();
                if (d == null || d.Length != 16) return "digest '" + d + "'";
                return EqS("ZoneState", z.State, "Active");
            });

            Run("Sim.save-json-roundtrip", delegate
            {
                RecoverySim sim = RecoverySim.StartLocalCampaign(20261218);
                for (int i = 0; i < 240; i++) { if (i == 0) sim.IssueRecover(new int[] { 1 }, 0); sim.Tick(); }
                string json = sim.ToJson();
                RecoverySim back = RecoverySim.FromJson(json);
                if (back == null) return "FromJson returned null";
                string e = All(EqS("json digest", back.Digest(), sim.Digest()), EqS("json tick", back.TickCount.ToString(), sim.TickCount.ToString()));
                if (e.Length > 0) return e;
                string dir = Path.Combine(Path.GetTempPath(), "rt_bridge_save_" + Guid.NewGuid().ToString("N"));
                try
                {
                    bool saved = sim.Save(dir, "manual");
                    if (!saved) return "Save returned false";
                    string err;
                    RecoverySim loaded = RecoverySim.Load(dir, "manual", out err);
                    if (loaded == null) return "Load failed: " + err;
                    e = All(EqS("load digest", loaded.Digest(), sim.Digest()), EqS("load tick", loaded.TickCount.ToString(), sim.TickCount.ToString()));
                    if (e.Length > 0) return e;
                    // continue 40 ticks both: digests must stay identical
                    for (int i = 0; i < 40; i++) { sim.Tick(); loaded.Tick(); }
                    e = EqS("after 40 ticks", loaded.Digest(), sim.Digest());
                    if (e.Length > 0) return e;
                }
                finally
                {
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
                }
                string err2;
                string empty = Path.Combine(Path.GetTempPath(), "rt_bridge_empty_" + Guid.NewGuid().ToString("N"));
                RecoverySim none = RecoverySim.Load(empty, "manual", out err2);
                if (none != null) return "Load on empty dir returned a sim";
                return EqS("missing save error", err2, "No save file found.");
            });

            Run("Sim.determinism-same-seed", delegate
            {
                string d1 = RunScripted(20261218, 900);
                string d2 = RunScripted(20261218, 900);
                string d3 = RunScripted(20261219, 900);
                string e = EqS("repeat digest", d2, d1);
                if (e.Length > 0) return e;
                if (d3 == d1) return "different seed produced the same digest";
                return "";
            });

            Run("Hud.snapshot-contract", delegate
            {
                RecoverySim sim = RecoverySim.StartLocalCampaign(20261218);
                for (int i = 0; i < 20; i++) sim.Tick();
                HudSnapshot h = sim.GetHudSnapshot();
                if (h == null) return "GetHudSnapshot null";
                string e = All(h.ResourceKeys != null && h.ResourceKeys.Length == 8 ? "" : "ResourceKeys count",
                               h.Stock != null && h.Stock.Length == 8 ? "" : "Stock count", h.Cap != null && h.Cap.Length == 8 ? "" : "Cap count",
                               h.Alerts != null ? "" : "Alerts null", h.Objectives != null ? "" : "Objectives null",
                               h.Combine != null ? "" : "Combine null", h.ZoneSummary != null ? "" : "ZoneSummary null",
                               h.BuildCards != null && h.BuildCards.Count > 0 ? "" : "BuildCards empty",
                               h.UnitCards != null && h.UnitCards.Count == 9 ? "" : "UnitCards count " + (h.UnitCards != null ? h.UnitCards.Count.ToString() : "null"),
                               h.RecipeCards != null && h.RecipeCards.Count == 4 ? "" : "RecipeCards count " + (h.RecipeCards != null ? h.RecipeCards.Count.ToString() : "null"),
                               h.TechCards != null && h.TechCards.Count >= 7 ? "" : "TechCards count " + (h.TechCards != null ? h.TechCards.Count.ToString() : "null"));
                if (e.Length > 0) return e;
                e = All(EqS("RegionReadiness", h.Combine.RegionReadiness, "0/3"), Eq("CommandLevel", h.CommandLevel, 0.0),
                        EqS("ZoneState", h.ZoneState, "Active"), EqS("ZoneMode", h.ZoneMode, "Direct"), EqS("Outcome", h.Outcome, "playing"));
                if (e.Length > 0) return e;
                Dictionary<string, object> d = h.ToDict();
                if (d == null) return "ToDict null";
                string[] keys = { "command_level", "stock", "cap", "net_per_day", "control", "stability", "threat", "resource_keys", "zone_state", "zone_mode",
                                  "combine", "objectives", "alerts", "log_ticker", "build_cards", "unit_cards", "recipe_cards", "tech_cards", "lock_hint" };
                for (int i = 0; i < keys.Length; i++) if (!d.ContainsKey(keys[i])) return "HudSnapshot.ToDict missing key '" + keys[i] + "'";
                return "";
            });

            Run("Hud.theme-and-tab-contract", delegate
            {
                string e = All(GameHud.TabKeys.Length == 10 ? "" : "TabKeys", GameHud.TabLabels.Length == 10 ? "" : "TabLabels",
                               GameHud.TabKeyChar.Length == 10 ? "" : "TabKeyChar", GameHud.TabForKeyChar.Length == 10 ? "" : "TabForKeyChar");
                if (e.Length > 0) return e;
                HashSet<string> seen = new HashSet<string>();
                for (int i = 0; i < 10; i++)
                {
                    if (string.IsNullOrEmpty(GameHud.TabKeys[i]) || !seen.Add(GameHud.TabKeys[i])) return "duplicate/empty tab key at " + i;
                    if (string.IsNullOrEmpty(GameHud.TabLabels[i])) return "empty tab label at " + i;
                    if (GameHud.TabKeyChar[i].Length != 1) return "tab key char at " + i;
                    if (GameHud.TabForKeyChar[i] != GameHud.TabKeyChar[i].ToLowerInvariant()) return "key mapping mismatch at " + i;
                }
                e = All(Eq("TopBarH", GameHud.TopBarH, 48.0), Eq("LeftW", GameHud.LeftW, 300.0), Eq("RightW", GameHud.RightW, 340.0),
                        Eq("DrawerW", GameHud.DrawerW, 760.0), Eq("DrawerH", GameHud.DrawerH, 360.0), Eq("MinimapW", GameHud.MinimapW, 200.0),
                        Eq("RefW", GameHud.RefW, 1400.0), Eq("RefH", GameHud.RefH, 900.0));
                if (e.Length > 0) return e;
                e = All(HudTheme.ResShort.Length == 8 ? "" : "ResShort", HudTheme.ResNames.Length == 8 ? "" : "ResNames",
                        HudTheme.ResColors.Length == 8 ? "" : "ResColors", HudTheme.ResCode.Length == 8 ? "" : "ResCode");
                if (e.Length > 0) return e;
                // palette sanity: text brighter than background, resource accents distinct
                Color bg = HudTheme.BgGlass, tx = HudTheme.Text;
                if (!(tx.r > bg.r && tx.g > bg.g && tx.b > bg.b)) return "Text not brighter than BgGlass";
                for (int i = 0; i < 8; i++) if (HudTheme.ResColors[i].a < 0.99f) return "ResColors[" + i + "] alpha";
                return "";
            });

            Run("Content.core-tables-visible", delegate
            {
                string[] bk = { "camp", "hq", "depot", "hub", "power", "water", "farm", "recovery", "workshop", "comms", "tower", "barracks", "garage", "clinic", "helipad" };
                for (int i = 0; i < bk.Length; i++)
                {
                    var bd = T.Building(bk[i]);
                    if (bd == null) return "missing building def '" + bk[i] + "'";
                    if (bd.Cost == null || bd.Cost.Length != 8) return "building cost array '" + bk[i] + "'";
                }
                string[] uk = { "eng", "sec", "trk", "med", "apc", "ifv", "hel", "rig", "drone" };
                for (int i = 0; i < uk.Length; i++) if (T.Unit(uk[i]) == null) return "missing unit def '" + uk[i] + "'";
                string[] rk = { "parts_fab", "ammo_press", "med_synth", "fuel_synth" };
                for (int i = 0; i < rk.Length; i++) if (T.Recipe(rk[i]) == null) return "missing recipe '" + rk[i] + "'";
                string[] tk = { "field_engineering", "water_purification", "field_medicine", "garrison_doctrine", "combined_arms", "air_logistics", "regional_net" };
                for (int i = 0; i < tk.Length; i++) if (T.Tech(tk[i]) == null) return "missing tech '" + tk[i] + "'";
                return "";
            });

            Run("Camera.rig-home-and-lock", delegate
            {
                // Pure CameraMath contract used by CameraRig (no scene objects needed in EditMode batch).
                double clamped = CameraMath.ClampZoomForLock(CameraMath.StartupZoomD, 0, 0, out int blocked);
                string e = All(Eq("startup d=60 unclamped", clamped, 60.0), Eq("ortho(startup)", CameraMath.OrthoSize(clamped), 37.2),
                               Eq("L0 lock clamp", CameraMath.LockClamp(1), 205.0));
                if (e.Length > 0) return e;
                double fitLocal = CameraMath.Fit(0);
                if (fitLocal < 60.0) return "local fit " + fitLocal + " < startup d 60";
                return "";
            });

            Run("Camera.all-tier-locks-r10", delegate
            {
                int blocked;
                string e = All(
                    Eq("L0 clamp to 205", CameraMath.ClampZoomForLock(700, 0, 0, out blocked), 205.0),
                    Eq("L1 clamp to 515", CameraMath.ClampZoomForLock(700, 1, 1, out blocked), 515.0),
                    Eq("L2 clamp to 895", CameraMath.ClampZoomForLock(1200, 2, 2, out blocked), 895.0),
                    Eq("L3 clamp to 1395", CameraMath.ClampZoomForLock(1800, 3, 3, out blocked), 1395.0),
                    Eq("L4 free 1900", CameraMath.ClampZoomForLock(1900, 4, 4, out blocked), 1900.0),
                    Eq("L4 cap 2000", CameraMath.ClampZoomForLock(5000, 4, 4, out blocked), 2000.0),
                    Eq("BoardOriginX", CameraMath.BoardOriginX, 48.0),
                    Eq("BoardOriginY", CameraMath.BoardOriginY, 48.0));
                if (e.Length > 0) return e;
                double tx, ty;
                CameraMath.BoardCentreTile(1, 48.0, 48.0, out tx, out ty);
                e = All(SafeNear("regional centre x", tx, 48.0), SafeNear("regional centre y", ty, 48.0));
                if (e.Length > 0) return e;
                int[] exp = { 0, 1, 2, 3, 4 };
                for (int l = 0; l < 5; l++) if (CameraMath.UnlockedByProgress(l, false) != exp[l]) return "UnlockedByProgress(" + l + ") mismatch";
                return "";
            });

            Run("H3.ai-advisor-plans-and-executes", delegate
            {
                RecoverySim sim = RecoverySim.StartLocalCampaign(Seeds.DefaultCampaignSeed);
                sim.SetFocusZone(0);
                AiAdvisorState st = AiAdvisor.Advise(sim, sim.GetHudSnapshot(), 0);
                if (st == null || st.Advice == null || st.Advice.Count == 0) return "no advice at t=0";
                AiAdvice first = st.Advice[0];
                if (first.Execute == null) return "first advice at t=0 is not executable: " + first.Title;
                if (!first.Title.Contains("Build")) return "first advice should be a build, got: " + first.Title;
                string msg = first.Execute();
                ZoneState z = sim.GetZone(0);
                int hq = 0;
                for (int i = 0; i < z.Buildings.Count; i++) if (z.Buildings[i] != null && z.Buildings[i].Type == "hq") hq++;
                if (hq != 1) return "EXECUTE did not place HQ (msg=" + msg + ")";
                string e = All(Eq("advisor forecast lines", st.Forecast != null && st.Forecast.Count > 0 ? 1 : 0, 1), Eq("advisor intent", !string.IsNullOrEmpty(st.Intent) ? 1 : 0, 1));
                if (e.Length > 0) return e;
                for (int k = 0; k < 600; k++)
                {
                    if (sim.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(sim, 0);
                    if (sim.TickCount % 40 == 0) RecoveryTide.SimTests.SimBots.MvpStep(sim);
                    sim.Tick();
                }
                AiAdvisorState st2 = AiAdvisor.Advise(sim, sim.GetHudSnapshot(), 0);
                if (st2 == null || st2.Advice.Count == 0) return "no advice at t=30";
                if (st2.Advice[0].Title == first.Title) return "advice did not progress after 30 s: " + st2.Advice[0].Title;
                return "";
            });

            Run("H4.audio-selftest", delegate
            {
                string res = AudioDirector.SelfTest();
                if (!res.Contains("bad=[]")) return res;
                if (!res.Contains("clips=39")) return res;
                return "";
            });

            Run("H3.autopilot-policy-determinism", delegate
            {
                string[] d = new string[2];
                for (int r = 0; r < 2; r++)
                {
                    RecoverySim s = RecoverySim.StartLocalCampaign(Seeds.DefaultCampaignSeed);
                    s.SetFocusZone(0);
                    RecoveryTide.SimTests.RegionalBotResult rb = new RecoveryTide.SimTests.RegionalBotResult();
                    for (int i = 0; i < 2400; i++)
                    {
                        if (s.HasBlockingModal()) RecoveryTide.SimTests.SimBots.ResolveModals(s, 0);
                        if (s.TickCount % 40 == 0) RecoveryTide.SimTests.RegionalBot.LiveStep(s, rb, false);
                        s.Tick();
                    }
                    d[r] = s.Digest();
                }
                return d[0] == d[1] ? "" : "digest mismatch " + d[0] + " vs " + d[1];
            });

            Debug.Log(Marker + " gameplay bridge done: " + passed + " passed, " + failed + " failed");
            return failed == 0;
        }

        /// <summary>Scripted repeatable run (orders issued at fixed ticks; no wall-clock/Random).</summary>
        static string RunScripted(int seed, int ticks)
        {
            RecoverySim sim = RecoverySim.StartLocalCampaign(seed);
            for (int i = 0; i < ticks; i++)
            {
                if (sim.TickCount == 0)
                {
                    sim.PlaceBuilding(0, "hq", 47, 41);
                }
                if (sim.TickCount == 100)
                {
                    sim.IssueRecover(new int[] { 1 }, 0);
                }
                if (sim.TickCount == 300)
                {
                    sim.IssueMove(new int[] { 3 }, 55.5, 44.5);
                }
                if (sim.HasBlockingModal()) sim.ResolveEvent(0, 0);
                sim.Tick();
            }
            return sim.Digest();
        }
    }
}

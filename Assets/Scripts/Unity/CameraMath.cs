using System;
using System.Globalization;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// Snapshot of the camera rig state (TECH_SPEC 5.2). Exposed by CameraRig.State; HUD, picking and
    /// tests read this instead of poking the rig's internals.
    /// </summary>
    public class CameraState
    {
        public double ZoomD;          // smoothed zoom distance (display units of the active tier)
        public double TargetZoomD;    // target zoom distance (what the wheel / keys / HUD drive)
        public double FocusX, FocusY; // smoothed focus in tile space (x east, y south)
        public float YawDeg;          // 0..360, 0 = north-up
        public float PitchDeg;        // 30..75
        public bool Orthographic;
        public int Tier;              // 0 LOCAL .. 4 GLOBAL (derived from TargetZoomD after lock clamps)
        public int LockedTier;        // 1..4 when the next tier out is locked, else 0
        public string LockHint = "";  // verbatim requirement text while the zoom target sits at the lock clamp, else ""
        public int LodStep;           // CameraMath.LodStep(Tier, OrthoSize(ZoomD))
        public double OrthoSize;      // ZoomD * 0.62 (Unity orthographicSize / GDD "ortho height" o)
        public double ViewHeight;     // 2 * OrthoSize (world units visible vertically at the focus plane)
    }

    /// <summary>
    /// Pure-C# camera / zoom-band / lock / LOD / board-address math (no UnityEngine dependency, C# 5 safe)
    /// shared by CameraRig, HUD and tests. Mirrors GDD 10.1/10.2/10.4 and Balance.Camera constants
    /// (TECH_SPEC 5.2). All values frozen; parity is asserted by tests.
    /// </summary>
    public static class CameraMath
    {
        // ---- frozen constants (GDD 10.1, 10.3, 10.4; identical to Balance.Camera) ----
        public const double ZoomMin = 2.0, ZoomMax = 2000.0;
        public const double OrthoFactor = 0.62, Fov = 38.0, PerspEyeFactor = 1.8;
        public const double PitchMin = 30.0, PitchMax = 75.0, PitchDefault = 52.0, YawDefault = 0.0;
        public const double ZoomInFactor = 0.88, ZoomOutFactor = 1.136;
        public const double PanSpeedFactor = 0.85, PanShiftMult = 2.5;
        public const double OrbitKeyDegPerSec = 60.0, TiltKeyDegPerSec = 35.0, RightDragDegPerPx = 0.25, DragThresholdPx = 6.0;
        public const double TauPos = 0.10, TauZoom = 0.12, TauOrbit = 0.08, TransitionSecs = 0.45;
        public const double BracketNotchesPerSec = 16.0;      // "[" / "]" held: 1.6 notches per 0.1 s
        public const double StartupZoomD = 60.0, StartupPitchDeg = 52.0, StartupYawDeg = 0.0;
        public const double FitLocal = 80.0, FitRegional = 484.0, FitNational = 806.0, FitContinental = 1258.0, FitGlobal = 1500.0;
        public const double LockLocalToRegional = 205.0, LockRegionalToNational = 515.0, LockNationalToContinental = 895.0, LockContinentalToGlobal = 1395.0;
        public const double PanMarginBoardFrac = 0.10;        // focus may leave the board by 10 % on each side (GDD 10.3)
        public const double LocalBoardSize = 96.0;
        public const string HudLockPrefix = "Zoom locked: ";

        /// <summary>Verbatim lock requirement for REGIONAL (TECH_SPEC 5.2 / GDD 10.2).</summary>
        public const string RegionalLockedText = "REGIONAL VIEW LOCKED — build a Regional Hub (requires Regional Command Net).";
        public const string RegionalCombineLockedText = "REGIONAL VIEW LOCKED — combine the region to unlock Regional command (Phase 3).";
        /// <summary>Verbatim GLOBAL lock requirement.</summary>
        public const string GlobalLockedText = "GLOBAL VIEW LOCKED — research Global Recovery Mandate and combine the globe.";

        /// <summary>zoom_d lower bounds per tier: LOCAL 2, REGIONAL 210, NATIONAL 520, CONTINENTAL 900, GLOBAL 1400.</summary>
        public static readonly double[] BandMin = new double[] { 2.0, 210.0, 520.0, 900.0, 1400.0 };
        /// <summary>zoom_d upper bounds per tier: 210, 520, 900, 1400, 2000.</summary>
        public static readonly double[] BandMax = new double[] { 210.0, 520.0, 900.0, 1400.0, 2000.0 };
        /// <summary>Fit d per tier (whole board in view): 80, 484, 806, 1258, 1500.</summary>
        public static readonly double[] Fits = new double[] { 80.0, 484.0, 806.0, 1258.0, 1500.0 };
        /// <summary>Lock clamps per tier (tier min - 5): 0 (n/a), 205, 515, 895, 1395.</summary>
        public static readonly double[] Locks = new double[] { 0.0, 205.0, 515.0, 895.0, 1395.0 };

        public static readonly string[] TierNames = new string[] { "LOCAL", "REGIONAL", "NATIONAL", "CONTINENTAL", "GLOBAL" };
        public static readonly string[] LocalLodNames = new string[] { "CLOSE-UP", "TACTICAL", "MID", "OVERVIEW" };

        // ---- board node positions (board units, x right, y up; GDD 10.1 / TECH_SPEC 5.2) ----
        public static readonly double[] RegionNodeX = new double[] { 0.0, 0.0, 180.0, 0.0, -180.0 };
        public static readonly double[] RegionNodeY = new double[] { 0.0, 180.0, 0.0, -180.0, 0.0 };
        public static readonly double[] NationalNodeX = new double[] { 0.0, 300.0, -300.0 };
        public static readonly double[] NationalNodeY = new double[] { 340.0, -170.0, -170.0 };
        public static readonly double[] ContinentNodeX = new double[] { 0.0, 530.0, -530.0 };
        public static readonly double[] ContinentNodeY = new double[] { 520.0, -310.0, -310.0 };
        public static readonly double[] GlobeNodeX = new double[] { -400.0, 650.0, -150.0 };
        public static readonly double[] GlobeNodeY = new double[] { 500.0, 160.0, -600.0 };
        public const double GlobeRadius = 850.0;

        public static int ClampTier(int tier) { return tier < 0 ? 0 : (tier > 4 ? 4 : tier); }

        /// <summary>Tier for a zoom distance d: [2,210) LOCAL, [210,520) REGIONAL, [520,900) NATIONAL, [900,1400) CONTINENTAL, [1400,2000] GLOBAL.</summary>
        public static int TierFor(double zoomD)
        {
            if (zoomD < BandMin[1]) return 0;
            if (zoomD < BandMin[2]) return 1;
            if (zoomD < BandMin[3]) return 2;
            if (zoomD < BandMin[4]) return 3;
            return 4;
        }

        /// <summary>Lower bound of the tier's zoom band (2, 210, 520, 900, 1400).</summary>
        public static double TierMin(int tier) { return BandMin[ClampTier(tier)]; }

        /// <summary>Upper bound of the tier's zoom band (210, 520, 900, 1400, 2000).</summary>
        public static double TierMax(int tier) { return BandMax[ClampTier(tier)]; }

        /// <summary>Fit d for a tier (whole board in view): 80, 484, 806, 1258, 1500.</summary>
        public static double Fit(int tier) { return Fits[ClampTier(tier)]; }

        /// <summary>Lock clamp for a tier: tier min - 5 (LOCAL 0/none, REGIONAL 205, NATIONAL 515, CONTINENTAL 895, GLOBAL 1395).</summary>
        public static double LockClamp(int tier)
        {
            int t = ClampTier(tier);
            return t == 0 ? 0.0 : Locks[t];
        }

        /// <summary>Unity orthographicSize / GDD "ortho height" o = zoom_d * 0.62 (half the visible height).</summary>
        public static double OrthoSize(double zoomD) { return zoomD * OrthoFactor; }

        /// <summary>Vertical world extent visible at the focus plane = 2 * o = 1.24 * zoom_d (ortho and perspective framed identically).</summary>
        public static double ViewHeight(double zoomD) { return 2.0 * OrthoFactor * zoomD; }

        /// <summary>Perspective eye distance from the focus = zoom_d * 1.8 (vertical FOV 38; frames the focus plane like the ortho view).</summary>
        public static double PerspEyeDistance(double zoomD) { return zoomD * PerspEyeFactor; }

        public static double ClampZoom(double zoomD)
        {
            if (zoomD < ZoomMin) return ZoomMin;
            if (zoomD > ZoomMax) return ZoomMax;
            return zoomD;
        }

        /// <summary>
        /// Clamp a requested zoom target for the given tier and highest unlocked tier (lock rule): when the next
        /// tier out is locked the zoom stops at LockClamp(next) and never bounces. blockedTier = next locked tier (0 = none).
        /// </summary>
        public static double ClampZoomForLock(double zoomD, int currentTier, int maxUnlockedTier, out int blockedTier)
        {
            double d = ClampZoom(zoomD);
            blockedTier = 0;
            int cur = ClampTier(currentTier);
            int maxU = ClampTier(maxUnlockedTier);
            if (cur >= 4) return d;
            int next = cur + 1;
            if (next > maxU)
            {
                blockedTier = next;
                double lim = LockClamp(next);
                if (d > lim) d = lim;
            }
            return d;
        }

        /// <summary>First locked tier above the unlocked prefix: 1..4, or 0 when every tier is unlocked.</summary>
        public static int FirstLockedTier(int maxUnlockedTier)
        {
            if (maxUnlockedTier >= 4) return 0;
            return ClampTier(maxUnlockedTier) + 1;
        }

        /// <summary>
        /// Highest tier unlocked by campaign progress (R13a, all five tiers): command level L0 =&gt; LOCAL, L1 =&gt; REGIONAL,
        /// L2 =&gt; NATIONAL, L3 =&gt; CONTINENTAL, L4 =&gt; GLOBAL. The sim raises Meta.CommandLevel on combine_region / _country /
        /// _continent / _globe (GDD 3.1 / 10.1); hubBuilt is kept for signature compatibility (the regional board always exists,
        /// so a built Hub no longer gates the REGIONAL band).
        /// </summary>
        public static int UnlockedByProgress(int commandLevel, bool hubBuilt)
        {
            return ClampTier(commandLevel);
        }

        // ---- strategic board anchoring (R10c / R13a) ----
        // Every strategic board is centred on the diorama centre (the home zone core, tile 48,48) in the same world, so the
        // [210,520) hand-off is a straight zoom continuation (GDD 10.1 note): the centre plate of the region cross sits where
        // the diorama was. Board units: x right (east), y up (north). Tile space: x east, y south.
        public const double BoardOriginX = 48.0, BoardOriginY = 48.0;
        public const double RegionalHalfExtent = 250.0, NationalHalfExtent = 600.0, ContinentalHalfExtent = 920.0, GlobalHalfExtent = 960.0;
        /// <summary>Board-space y of each strategic board's fit centre (regional origin, national layout midpoint, continental midpoint, globe origin).</summary>
        public static readonly double[] BoardCentreBoardY = new double[] { 0.0, 0.0, 85.0, 105.0, 0.0 };

        /// <summary>Tile-space position of a strategic board point (bx right, by north, board units) around the board anchor.</summary>
        public static void BoardToTile(double bx, double by, out double tx, out double ty) { tx = BoardOriginX + bx; ty = BoardOriginY - by; }

        /// <summary>Board-space position (bx right, by north) of a tile-space point.</summary>
        public static void TileToBoard(double tx, double ty, out double bx, out double by) { bx = tx - BoardOriginX; by = BoardOriginY - ty; }

        /// <summary>Tile-space position of node <paramref name="node"/> on tier <paramref name="tier"/>'s board (tier 4 node 0..2 = continent medallions).</summary>
        public static void BoardNodeTile(int tier, int node, out double tx, out double ty)
        {
            double bx, by;
            BoardNode(tier, node, out bx, out by);
            BoardToTile(bx, by, out tx, out ty);
        }

        /// <summary>Default focus (tile space) for a tier: LOCAL = home core; strategic tiers = the board's fit centre.</summary>
        public static void BoardCentreTile(int tier, double homeX, double homeY, out double tx, out double ty)
        {
            int t = ClampTier(tier);
            if (t == 0) { tx = homeX; ty = homeY; return; }
            BoardToTile(0.0, BoardCentreBoardY[t], out tx, out ty);
        }

        /// <summary>Half extents (tile space, around the board anchor) of the pannable board at a tier (pan-bounds clamp).</summary>
        public static void BoardHalfExtent(int tier, out double hx, out double hy)
        {
            switch (ClampTier(tier))
            {
                case 1: hx = RegionalHalfExtent; hy = RegionalHalfExtent; return;
                case 2: hx = NationalHalfExtent; hy = NationalHalfExtent; return;
                case 3: hx = ContinentalHalfExtent; hy = ContinentalHalfExtent; return;
                case 4: hx = GlobalHalfExtent; hy = GlobalHalfExtent; return;
                default: hx = 48.0; hy = 48.0; return;
            }
        }

        /// <summary>Lock progress for the NATIONAL hint: regions of the focused country that are combined (or fully Secured).</summary>
        public static int RegionsProgress(int combinedOrSecuredRegions) { return combinedOrSecuredRegions < 0 ? 0 : (combinedOrSecuredRegions > 3 ? 3 : combinedOrSecuredRegions); }

        // ---- LOD steps (GDD 10.4; ortho height o = zoom_d * 0.62) ----
        public const int LodCloseUp = 0, LodTactical = 1, LodMid = 2, LodOverview = 3;
        public const int LodRegionalNear = 0, LodRegionalFar = 1;
        public const int LodNationalNear = 0, LodNationalFar = 1;

        /// <summary>
        /// LOCAL: o &lt;= 14 =&gt; 0 close-up, &lt;= 45 =&gt; 1 full simplified, &lt;= 80 =&gt; 2 proxies + icon counters, &gt; 80 =&gt; 3 icon counters only.
        /// REGIONAL: o &lt;= 260 =&gt; 0 tokens, &gt; 260 =&gt; 1 flat counters. NATIONAL: o &lt;= 700 =&gt; 0, &gt; 700 =&gt; 1.
        /// CONTINENTAL / GLOBAL: always 0 (full plate/token sets).
        /// </summary>
        public static int LodStep(int tier, double orthoHeight)
        {
            int t = ClampTier(tier);
            if (t == 0)
            {
                if (orthoHeight <= 14.0) return 0;
                if (orthoHeight <= 45.0) return 1;
                if (orthoHeight <= 80.0) return 2;
                return 3;
            }
            if (t == 1) return orthoHeight <= 260.0 ? 0 : 1;
            if (t == 2) return orthoHeight <= 700.0 ? 0 : 1;
            return 0;
        }

        /// <summary>LOCAL LOD boundary zoom distances (d = o / 0.62): close-up ends at 22.58, tactical at 72.58, mid at 129.03.</summary>
        public static double LocalCloseUpMaxD() { return 14.0 / OrthoFactor; }
        public static double LocalTacticalMaxD() { return 45.0 / OrthoFactor; }
        public static double LocalMidMaxD() { return 80.0 / OrthoFactor; }

        /// <summary>Human-readable LOCAL band label for an ortho height (Close-up / Tactical / Mid / Overview).</summary>
        public static string LocalBandName(double orthoHeight)
        {
            if (orthoHeight <= 14.0) return "CLOSE-UP";
            if (orthoHeight <= 45.0) return "TACTICAL";
            if (orthoHeight <= 80.0) return "MID";
            return "OVERVIEW";
        }

        // ---- controls helpers (GDD 10.3) ----
        /// <summary>Pan speed in display units (= tiles at LOCAL) per second: 0.85 * zoom_d; Shift x2.5.</summary>
        public static double PanSpeed(double zoomD, bool shift) { return PanSpeedFactor * zoomD * (shift ? PanShiftMult : 1.0); }

        /// <summary>Zoom factor for a number of notches (positive = zoom in x0.88 each, negative = zoom out x1.136 each).</summary>
        public static double ZoomFactor(double notches)
        {
            if (notches >= 0.0) return Math.Pow(ZoomInFactor, notches);
            return Math.Pow(ZoomOutFactor, -notches);
        }

        /// <summary>World units (= tiles at LOCAL) per screen pixel at the focus plane (ortho and perspective match by design).</summary>
        public static double WorldUnitsPerPixel(double zoomD, double screenHeight)
        {
            if (screenHeight < 1.0) screenHeight = 1.0;
            return ViewHeight(zoomD) / screenHeight;
        }

        /// <summary>Exponential critically-damped smoothing factor for a frame dt and time constant tau: 1 - exp(-dt / tau).</summary>
        public static double DampFactor(double dt, double tau)
        {
            if (dt <= 0.0) return 1.0;
            if (tau <= 1e-6) return 1.0;
            return 1.0 - Math.Exp(-dt / tau);
        }

        public static double ClampPitch(double pitchDeg) { return pitchDeg < PitchMin ? PitchMin : (pitchDeg > PitchMax ? PitchMax : pitchDeg); }

        public static double WrapYaw(double yawDeg)
        {
            double y = yawDeg % 360.0;
            if (y < 0.0) y += 360.0;
            if (y >= 360.0) y -= 360.0;
            return y;
        }

        /// <summary>Clamp a focus coordinate to [boardMin - margin, boardMin + boardSize + margin] (GDD 10.3: board bounds + 10 % margin).</summary>
        public static double ClampFocusAxis(double v, double boardMin, double boardSize, double marginFrac)
        {
            double m = boardSize * marginFrac;
            double lo = boardMin - m, hi = boardMin + boardSize + m;
            return v < lo ? lo : (v > hi ? hi : v);
        }

        // ---- lock hint text helpers (verbatim TECH_SPEC 5.2 / GDD 10.2) ----
        public static string RegionalLockHint() { return RegionalLockedText; }

        public static string NationalLockHint(int regionsSecured)
        {
            return "NATIONAL VIEW LOCKED — combine a country (" + regionsSecured.ToString(CultureInfo.InvariantCulture) + "/3 regions secured).";
        }

        public static string ContinentalLockHint(int countriesSecured)
        {
            return "CONTINENTAL VIEW LOCKED — combine a continent (" + countriesSecured.ToString(CultureInfo.InvariantCulture) + "/2 countries secured).";
        }

        public static string GlobalLockHint() { return GlobalLockedText; }

        /// <summary>Lock requirement text for a target tier: 1 =&gt; REGIONAL, 2 =&gt; NATIONAL, 3 =&gt; CONTINENTAL, 4 =&gt; GLOBAL, else "".</summary>
        public static string LockRequirement(int tier, int regionsSecured, int countriesSecured)
        {
            switch (tier)
            {
                case 1: return RegionalLockHint();
                case 2: return NationalLockHint(regionsSecured);
                case 3: return ContinentalLockHint(countriesSecured);
                case 4: return GlobalLockHint();
                default: return "";
            }
        }

        /// <summary>HUD centre-bottom line: "Zoom locked: &lt;requirement&gt;" (empty when requirement is empty).</summary>
        public static string HudLockLine(string requirement)
        {
            if (string.IsNullOrEmpty(requirement)) return "";
            return HudLockPrefix + requirement;
        }

        /// <summary>Short padlock label for the zoom bar / HUD (e.g. "REGIONAL LOCKED").</summary>
        public static string LockBadge(int tier)
        {
            int t = ClampTier(tier);
            return t == 0 ? "" : TierNames[t] + " LOCKED";
        }

        // ---- board addressing (TECH_SPEC 5.2 board positions; used from Phase 3 on) ----
        /// <summary>Board position (board units, x right, y up) of node <paramref name="node"/> on a tier's board. Tier 0 =&gt; board origin; tier 4 =&gt; globe centre (0,0).</summary>
        public static bool BoardNode(int tier, int node, out double x, out double y)
        {
            x = 0.0; y = 0.0;
            switch (ClampTier(tier))
            {
                case 1:
                    if (node < 0 || node > 4) return false;
                    x = RegionNodeX[node]; y = RegionNodeY[node]; return true;
                case 2:
                    if (node < 0 || node > 2) return false;
                    x = NationalNodeX[node]; y = NationalNodeY[node]; return true;
                case 3:
                    if (node < 0 || node > 2) return false;
                    x = ContinentNodeX[node]; y = ContinentNodeY[node]; return true;
                case 4:
                    if (node < 0 || node > 2) { x = 0.0; y = 0.0; return true; }
                    x = GlobeNodeX[node]; y = GlobeNodeY[node]; return true;
                default:
                    return true; // LOCAL board origin = zone centre
            }
        }
    }
}

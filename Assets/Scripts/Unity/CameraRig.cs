using System;
using UnityEngine;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// Recovery Tide single orthographic/perspective isometric camera rig (GDD 10, TECH_SPEC 5.2).
    /// Attached to Main Camera at runtime by Boot (or in-scene by RecoveryProjectBuilder). All motion is
    /// critically damped on unscaled real time (camera keeps working while the sim is paused).
    ///
    /// Controls (GDD 10.3): WASD/arrows pan at 0.85*zoom_d display units/s (Shift x2.5, screen-aligned),
    /// wheel zoom x0.88 in / x1.136 out per notch, [ / ] held 16 notches/s, Q/E orbit -/+ 60 deg/s,
    /// R/F tilt down/up 35 deg/s (pitch 30..75), right-drag orbit 0.25 deg/px (<= 6 px = right-click event),
    /// middle-drag pan (1 px = world units at focus plane), P ortho/persp, Home reset, C centre selection,
    /// Enter descend tier, Backspace ascend tier (Phase 2: ascending hits the lock clamp at 205 + LockHint).
    ///
    /// Public hooks for GameController/HUD/tests: State, Cam, SetZoomTarget, ZoomByNotches, SetFocusTile,
    /// SetView, ResetView, CentreOnSelection, OrbitBy, PanScreen, ToggleProjection, ApplyImmediate,
    /// EnterDescend, BackspaceAscend, RightClicked event, centreSelection delegate, maxUnlockedTier and
    /// lock-progress fields (R8/R10/R13 fill them from sim state).
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        const float Deg2RadF = Mathf.Deg2Rad;
        const double Deg2Rad = Math.PI / 180.0;

        // ---------------------------------------------------------------- wiring / config
        [Header("Board (tile space)")]
        public double boardMinX = 0.0, boardMinY = 0.0, boardMaxX = 96.0, boardMaxY = 96.0;
        public double homeX = 48.0, homeY = 48.0;
        public double startupZoom = CameraMath.StartupZoomD;

        [Header("Input")]
        public bool inputEnabled = true;        // GameController may disable while a modal/drawer owns the keyboard
        public bool handleRightDrag = true;     // false => GameController owns right-drag (use rightClickThresholdPx itself)

        [Header("Tier unlocks (Phase 2: LOCAL only)")]
        public int maxUnlockedTier = 0;         // R8/R10/R13 raise this from sim progress (0..4)
        public int lockRegionsSecured = 0;      // progress number for the NATIONAL lock hint ("n/3 regions secured")
        public int lockCountriesCombined = 0;   // progress number for the CONTINENTAL lock hint ("n/2 countries secured")

        /// <summary>Optional selection-centre override for "C" (returns tile coords, or null to fall back to home). Set by GameController.</summary>
        public Func<Vector2?> centreSelection;

        /// <summary>Raised on right-button press/release with &lt;= 6 px movement (a right-click, not an orbit drag). R8 orders hook here.</summary>
        public event Action<Vector3> RightClicked;

        // ---------------------------------------------------------------- live + target state
        double tZoom, tFx, tFy, tYaw, tPitch;
        double cZoom, cFx, cFy, cYaw, cPitch;
        bool ortho = true;
        int tier = 0;
        int lockedTier = 0;
        string lockHint = "";
        public bool regionalPrereqsMet = false; // set by HUD when regional_net + Hub are built (hint context)
        float handoff;                         // seconds remaining of the 0.45 s tier hand-off (presentation hook)

        // per-tier memory (focus / yaw / pitch / zoom)
        readonly bool[] memValid = new bool[5];
        readonly double[] memFx = new double[5], memFy = new double[5], memYaw = new double[5], memPitch = new double[5], memZoom = new double[5];
        readonly double[] boardFx = new double[5], boardFy = new double[5];

        // drag / notch accumulators
        bool rightDown, midDown;
        Vector3 rightStart, rightLast, midLast;
        float rightMaxPx;
        double scrollAcc, bracketAcc;

        Camera cam;
        readonly CameraState state = new CameraState();

        // ---------------------------------------------------------------- public accessors
        public Camera Cam { get { EnsureCamera(); return cam; } }
        public CameraState State { get { UpdateLockAndTierPreview(); FillState(); return state; } }
        public double ZoomD { get { return cZoom; } }
        public double TargetZoomD { get { return tZoom; } }
        public double FocusX { get { return cFx; } }
        public double FocusY { get { return cFy; } }
        public double TargetFocusX { get { return tFx; } }
        public double TargetFocusY { get { return tFy; } }
        public float YawDeg { get { return (float)cYaw; } }
        public float PitchDeg { get { return (float)cPitch; } }
        public float TargetYawDeg { get { return (float)tYaw; } }
        public float TargetPitchDeg { get { return (float)tPitch; } }
        public bool Orthographic { get { return ortho; } }
        public int Tier { get { return tier; } }
        public int LockedTier { get { return lockedTier; } }
        public string LockHint { get { return lockHint; } }
        public float TierHandoff { get { return handoff; } }
        public string TierName { get { return CameraMath.TierNames[CameraMath.ClampTier(tier)]; } }
        public string ProjectionLabel { get { return ortho ? "ORTHO" : "PERSP"; } }
        public float WorldUnitsPerPixel { get { return (float)CameraMath.WorldUnitsPerPixel(cZoom, Screen.height); } }

        // ---------------------------------------------------------------- lifecycle
        void Awake()
        {
            EnsureCamera();
            ConfigureCameraComponent();
            homeX = ClampX(homeX); homeY = ClampY(homeY);
            for (int t = 0; t < 5; t++)
            {
                double bx, by;
                CameraMath.BoardCentreTile(t, homeX, homeY, out bx, out by);
                boardFx[t] = ClampXAt(t, bx); boardFy[t] = ClampYAt(t, by);
            }
            tZoom = cZoom = CameraMath.ClampZoom(startupZoom);
            tFx = cFx = boardFx[0]; tFy = cFy = boardFy[0];
            tYaw = cYaw = CameraMath.YawDefault;
            tPitch = cPitch = CameraMath.PitchDefault;
            tier = 0;
            ApplyImmediate();
        }

        void EnsureCamera()
        {
            if (cam == null)
            {
                cam = GetComponent<Camera>();
                if (cam == null) cam = gameObject.AddComponent<Camera>();
            }
        }

        void ConfigureCameraComponent()
        {
            if (cam == null) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 6000f;
            cam.depth = 0f;
        }

        /// <summary>Sets the Home (fit centre) tile; at LOCAL this is the zone core / zone_centre.</summary>
        public void SetHome(double tx, double ty)
        {
            homeX = ClampXAt(0, tx); homeY = ClampYAt(0, ty);
            boardFx[0] = homeX; boardFy[0] = homeY;
            for (int t = 1; t < 5; t++)
            {
                double bx, by;
                CameraMath.BoardCentreTile(t, homeX, homeY, out bx, out by);
                boardFx[t] = ClampXAt(t, bx); boardFy[t] = ClampYAt(t, by);
            }
        }

        // ---------------------------------------------------------------- zoom
        /// <summary>Sets the zoom target (clamped to [2,2000] and to the next locked tier's clamp); LockHint updates immediately.</summary>
        public void SetZoomTarget(double d, bool immediate = false)
        {
            int blocked;
            double c = CameraMath.ClampZoomForLock(d, tier, maxUnlockedTier, out blocked);
            tZoom = c;
            ApplyTierFromTarget();
            UpdateLockAndTierPreview();
            if (immediate) SnapCurrentToTarget();
            FillState();
        }

        /// <summary>Zooms by a number of wheel notches (positive = zoom in x0.88 each, negative = zoom out x1.136 each).</summary>
        public void ZoomByNotches(double notches)
        {
            if (Math.Abs(notches) < 1e-6) return;
            SetZoomTarget(tZoom * CameraMath.ZoomFactor(notches));
        }

        /// <summary>Multiplies the zoom target by an arbitrary factor (HUD zoom-bar / scripts).</summary>
        public void ZoomByFactor(double factor)
        {
            if (factor <= 0.0) return;
            SetZoomTarget(tZoom * factor);
        }

        // ---------------------------------------------------------------- focus / orbit
        /// <summary>Sets the focus target to tile (tx, ty) (clamped to the board + 10 % pan margin).</summary>
        public void SetFocusTile(double tx, double ty, bool immediate = false)
        {
            int ft = TierForTarget();
            tFx = ClampXAt(ft, tx); tFy = ClampYAt(ft, ty);
            if (immediate) { cFx = tFx; cFy = tFy; ApplyTransform(); FillState(); }
        }

        /// <summary>Orbit by delta yaw / pitch in degrees (pitch clamped 30..75, yaw wrapped 0..360).</summary>
        public void OrbitBy(float dyawDeg, float dpitchDeg)
        {
            tYaw = CameraMath.WrapYaw(tYaw + dyawDeg);
            tPitch = CameraMath.ClampPitch(tPitch + dpitchDeg);
        }

        /// <summary>Pans the focus like a middle-mouse drag: dxPx right / dyPx up (Unity screen pixels).</summary>
        public void PanScreen(float dxPx, float dyPx)
        {
            double upp = CameraMath.WorldUnitsPerPixel(cZoom, Screen.height);
            double yr = cYaw * Deg2Rad;
            double cs = Math.Cos(yr), sn = Math.Sin(yr);
            // right tile = (cos, -sin), forward tile = (-sin, -cos); focus += (-right*dx + forward*dy) * upp
            tFx = ClampX(tFx + (-cs * dxPx - sn * dyPx) * upp);
            tFy = ClampY(tFy + (sn * dxPx - cs * dyPx) * upp);
        }

        public void ToggleProjection()
        {
            ortho = !ortho;
            ApplyTransform();
            FillState();
        }

        public void SetOrthographic(bool value)
        {
            ortho = value;
            ApplyTransform();
            FillState();
        }

        /// <summary>Home: focus = zone core (LOCAL fit centre), yaw 0, pitch 52, zoom = tier fit (LOCAL 80). Projection kept.</summary>
        public void ResetView(bool immediate = false)
        {
            tYaw = CameraMath.YawDefault;
            tPitch = CameraMath.PitchDefault;
            if (tier == 0) { tFx = ClampX(homeX); tFy = ClampY(homeY); }
            else { tFx = boardFx[tier]; tFy = boardFy[tier]; }
            SetZoomTarget(CameraMath.Fit(tier), immediate);
        }

        /// <summary>"C": centre on selection via the GameController hook, else fall back to the zone core / Camp (home).</summary>
        public void CentreOnSelection(bool immediate = false)
        {
            if (centreSelection != null)
            {
                Vector2? p = centreSelection();
                if (p.HasValue) { SetFocusTile(p.Value.x, p.Value.y, immediate); return; }
            }
            SetFocusTile(homeX, homeY, immediate);
        }

        /// <summary>Applies a full view (CLI --cam=yaw,pitch,d[,fx,fy] or scripted demos). Clamps through the lock rule; immediate snaps the damping.</summary>
        public void SetView(double yawDeg, double pitchDeg, double d, double fx, double fy, bool hasFocus, bool immediate = true)
        {
            tYaw = CameraMath.WrapYaw(yawDeg);
            tPitch = CameraMath.ClampPitch(pitchDeg);
            int blocked;
            tZoom = CameraMath.ClampZoomForLock(d, tier, maxUnlockedTier, out blocked);
            int ft = TierForTarget();
            tFx = ClampXAt(ft, tFx); tFy = ClampYAt(ft, tFy);
            if (hasFocus) { tFx = ClampXAt(ft, fx); tFy = ClampYAt(ft, fy); }
            ApplyTierFromTarget();
            UpdateLockAndTierPreview();
            if (immediate) SnapCurrentToTarget();
            FillState();
        }

        /// <summary>Tier that the current zoom target resolves to (0..maxUnlockedTier): selects the board whose pan bounds apply.</summary>
        int TierForTarget()
        {
            int nt = CameraMath.TierFor(tZoom);
            int mx = CameraMath.ClampTier(maxUnlockedTier);
            return nt > mx ? Mathf.Min(mx, Mathf.Max(tier, 0)) : nt;
        }

        /// <summary>Snaps the smoothed currents to the targets (no damping) and re-applies the transform.</summary>
        public void ApplyImmediate()
        {
            SnapCurrentToTarget();
            handoff = 0f;
            UpdateLockAndTierPreview();
            FillState();
        }

        void SnapCurrentToTarget()
        {
            cZoom = tZoom; cFx = tFx; cFy = tFy; cYaw = tYaw; cPitch = tPitch;
            ApplyTransform();
        }

        // ---------------------------------------------------------------- tier transitions (Enter / Backspace / zoom crossing)
        void ApplyTierFromTarget()
        {
            int nt = CameraMath.TierFor(tZoom);
            if (nt == tier) return;
            // Lock safety: a locked tier can never be entered.
            if (nt > maxUnlockedTier)
            {
                int blocked = Mathf.Clamp(tier + 1, 1, 4);
                tZoom = CameraMath.LockClamp(blocked);
                UpdateLockAndTierPreview();
                return;
            }
            ChangeTier(nt, false);
        }

        void ChangeTier(int nt, bool restoreZoom)
        {
            // remember the tier we leave
            memValid[tier] = true; memFx[tier] = tFx; memFy[tier] = tFy;
            memYaw[tier] = tYaw; memPitch[tier] = tPitch; memZoom[tier] = tZoom;
            tier = CameraMath.ClampTier(nt);
            handoff = (float)CameraMath.TransitionSecs;
            if (memValid[tier])
            {
                tFx = ClampXAt(tier, memFx[tier]); tFy = ClampYAt(tier, memFy[tier]);
                tYaw = memYaw[tier]; tPitch = memPitch[tier];
                if (restoreZoom) SetZoomTarget(memZoom[tier]);
            }
            else
            {
                tFx = ClampXAt(tier, boardFx[tier]); tFy = ClampYAt(tier, boardFy[tier]);
                if (restoreZoom) SetZoomTarget(CameraMath.Fit(tier));
            }
            UpdateLockAndTierPreview();
        }

        /// <summary>Enter: descend one tier (0.45 s layer hand-off in strategic tiers; at LOCAL this is a no-op until boards exist).</summary>
        public void EnterDescend()
        {
            if (tier <= 0) return;
            ChangeTier(tier - 1, true);
            FillState();
        }

        /// <summary>Backspace/breadcrumb: ascend one tier if unlocked, else clamp at the lock clamp and populate LockHint.</summary>
        public void BackspaceAscend()
        {
            if (tier >= 4) return;
            int next = tier + 1;
            if (next > maxUnlockedTier)
            {
                SetZoomTarget(CameraMath.LockClamp(next));   // clamps + fills LockHint, never bounces
                return;
            }
            ChangeTier(next, true);
            FillState();
        }

        /// <summary>Recomputes LockedTier + LockHint from the zoom target (hint shown while the target sits on the locked clamp).</summary>
        void UpdateLockAndTierPreview()
        {
            int lt = 0;
            double lim = CameraMath.ZoomMax;
            if (tier < 4)
            {
                int next = tier + 1;
                if (next > maxUnlockedTier) { lt = next; lim = CameraMath.LockClamp(next); }
            }
            lockedTier = lt;
            if (lt != 0 && tZoom >= lim - 0.01)
            {
                if (lt == 1 && regionalPrereqsMet) lockHint = CameraMath.RegionalCombineLockedText;
                else lockHint = CameraMath.LockRequirement(lt, lockRegionsSecured, lockCountriesCombined);
            }
            else lockHint = "";
        }

        void FillState()
        {
            state.ZoomD = cZoom; state.TargetZoomD = tZoom;
            state.FocusX = cFx; state.FocusY = cFy;
            state.YawDeg = (float)cYaw; state.PitchDeg = (float)cPitch;
            state.Orthographic = ortho;
            state.Tier = tier; state.LockedTier = lockedTier; state.LockHint = lockHint;
            state.OrthoSize = CameraMath.OrthoSize(cZoom);
            state.ViewHeight = CameraMath.ViewHeight(cZoom);
            state.LodStep = CameraMath.LodStep(tier, state.OrthoSize);
        }

        /// <summary>Pan-bounds clamp using the current tier: LOCAL = the 96-tile diorama (+10 % margin); strategic tiers = that tier's board around the anchor.</summary>
        double ClampX(double x) { return ClampXAt(tier, x); }
        double ClampY(double y) { return ClampYAt(tier, y); }

        double ClampXAt(int t, double x)
        {
            if (t <= 0) return CameraMath.ClampFocusAxis(x, boardMinX, boardMaxX - boardMinX, CameraMath.PanMarginBoardFrac);
            double hx, hy; CameraMath.BoardHalfExtent(t, out hx, out hy);
            return CameraMath.ClampFocusAxis(x, CameraMath.BoardOriginX - hx, 2.0 * hx, CameraMath.PanMarginBoardFrac);
        }

        double ClampYAt(int t, double y)
        {
            if (t <= 0) return CameraMath.ClampFocusAxis(y, boardMinY, boardMaxY - boardMinY, CameraMath.PanMarginBoardFrac);
            double hx, hy; CameraMath.BoardHalfExtent(t, out hx, out hy);
            return CameraMath.ClampFocusAxis(y, CameraMath.BoardOriginY - hy, 2.0 * hy, CameraMath.PanMarginBoardFrac);
        }

        double ClampPitch(double p) { return p < CameraMath.PitchMin ? CameraMath.PitchMin : (p > CameraMath.PitchMax ? CameraMath.PitchMax : p); }

        // ---------------------------------------------------------------- per-frame update
        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (inputEnabled) HandleInput(dt);

            // unlock regression guard (e.g. loading an earlier save): never stay in a tier above maxUnlockedTier
            if (tier > CameraMath.ClampTier(maxUnlockedTier))
            {
                int nt = CameraMath.ClampTier(maxUnlockedTier);
                tier = nt;
                double lim = CameraMath.ZoomMax;
                if (nt < 4 && tZoom > CameraMath.BandMax[nt]) { lim = CameraMath.LockClamp(nt + 1); if (tZoom > lim) tZoom = lim; }
                tFx = ClampX(tFx); tFy = ClampY(tFy);
                UpdateLockAndTierPreview();
            }

            double kp = CameraMath.DampFactor(dt, CameraMath.TauPos);
            double kz = CameraMath.DampFactor(dt, CameraMath.TauZoom);
            double ko = CameraMath.DampFactor(dt, CameraMath.TauOrbit);
            cFx += (tFx - cFx) * kp; cFy += (tFy - cFy) * kp;
            cZoom += (tZoom - cZoom) * kz;
            // shortest-arc yaw smoothing so 359 <-> 0 does not spin the long way round
            double dy = tYaw - cYaw;
            if (dy > 180.0) dy -= 360.0; else if (dy < -180.0) dy += 360.0;
            cYaw = CameraMath.WrapYaw(cYaw + dy * ko);
            cPitch += (tPitch - cPitch) * ko;
            if (handoff > 0f) handoff = Mathf.Max(0f, handoff - dt);

            UpdateLockAndTierPreview();
            ApplyTransform();
            FillState();
        }

        void HandleInput(float dt)
        {
            // --- WASD / arrows pan, screen-aligned in the ground plane
            float h = 0f, v = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (h != 0f || v != 0f)
            {
                if (h != 0f && v != 0f) { h *= 0.70710678f; v *= 0.70710678f; }
                bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                double sp = CameraMath.PanSpeed(tZoom, shift) * dt;
                double yr = tYaw * Deg2Rad;
                double cs = Math.Cos(yr), sn = Math.Sin(yr);
                // right tile = (cos, -sin); forward tile (up on screen) = (-sin, -cos)
                tFx = ClampX(tFx + (cs * h - sn * v) * sp);
                tFy = ClampY(tFy + (-sn * h - cs * v) * sp);
            }

            // --- Q/E orbit yaw, R/F tilt pitch
            if (Input.GetKey(KeyCode.Q)) tYaw = CameraMath.WrapYaw(tYaw - CameraMath.OrbitKeyDegPerSec * dt);
            if (Input.GetKey(KeyCode.E)) tYaw = CameraMath.WrapYaw(tYaw + CameraMath.OrbitKeyDegPerSec * dt);
            if (Input.GetKey(KeyCode.R)) tPitch = ClampPitch(tPitch - CameraMath.TiltKeyDegPerSec * dt);
            if (Input.GetKey(KeyCode.F)) tPitch = ClampPitch(tPitch + CameraMath.TiltKeyDegPerSec * dt);

            // --- mouse wheel zoom (per notch x0.88 in / x1.136 out)
            float scroll = Input.mouseScrollDelta.y;
            if (scroll > 0.001f || scroll < -0.001f) scrollAcc += scroll;
            int wheelNotches = (int)scrollAcc;
            if (wheelNotches != 0)
            {
                scrollAcc -= wheelNotches;
                ZoomByNotches(wheelNotches);
            }

            // --- [ / ] held: 16 notches per second (= 1.6 notches per 0.1 s)
            bool brOut = Input.GetKey(KeyCode.LeftBracket);
            bool brIn = Input.GetKey(KeyCode.RightBracket);
            if (brOut || brIn)
            {
                if (brOut) bracketAcc -= CameraMath.BracketNotchesPerSec * dt;
                if (brIn) bracketAcc += CameraMath.BracketNotchesPerSec * dt;
                int bn = (int)bracketAcc;
                if (bn != 0)
                {
                    bracketAcc -= bn;
                    ZoomByNotches(bn);
                }
            }
            else bracketAcc = 0.0;

            // --- discrete keys
            if (Input.GetKeyDown(KeyCode.P)) ToggleProjection();
            if (Input.GetKeyDown(KeyCode.Home)) ResetView(false);
            if (Input.GetKeyDown(KeyCode.C)) CentreOnSelection(false);
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) EnterDescend();
            if (Input.GetKeyDown(KeyCode.Backspace)) BackspaceAscend();

            // --- right mouse: orbit drag (yaw + pitch 0.25 deg/px) or a click when <= 6 px
            if (handleRightDrag)
            {
                if (Input.GetMouseButtonDown(1))
                {
                    rightDown = true; rightStart = rightLast = Input.mousePosition; rightMaxPx = 0f;
                }
                if (rightDown)
                {
                    if (Input.GetMouseButton(1))
                    {
                        Vector3 m = Input.mousePosition;
                        float ddx = m.x - rightLast.x, ddy = m.y - rightLast.y;
                        if (Mathf.Abs(ddx) > 0.001f || Mathf.Abs(ddy) > 0.001f)
                        {
                            float moved = Vector3.Distance(m, rightStart);
                            if (moved > rightMaxPx) rightMaxPx = moved;
                            if (rightMaxPx > CameraMath.DragThresholdPx)
                            {
                                float s = (float)CameraMath.RightDragDegPerPx;
                                OrbitBy(-ddx * s, ddy * s);
                            }
                            rightLast = m;
                        }
                    }
                    else
                    {
                        rightDown = false;
                        if (rightMaxPx <= CameraMath.DragThresholdPx && RightClicked != null) RightClicked(Input.mousePosition);
                    }
                }
            }
            else rightDown = false;

            // --- middle mouse: pan (grab the world; 1 px = world units at the focus plane)
            if (Input.GetMouseButtonDown(2)) { midDown = true; midLast = Input.mousePosition; }
            if (midDown)
            {
                if (Input.GetMouseButton(2))
                {
                    Vector3 m = Input.mousePosition;
                    float ddx = m.x - midLast.x, ddy = m.y - midLast.y;
                    if (Mathf.Abs(ddx) > 0.001f || Mathf.Abs(ddy) > 0.001f) { PanScreen(ddx, ddy); midLast = m; }
                }
                else midDown = false;
            }
        }

        // ---------------------------------------------------------------- transform application
        void ApplyTransform()
        {
            EnsureCamera();
            double yr = cYaw * Deg2Rad, pr = cPitch * Deg2Rad;
            double cp = Math.Cos(pr);
            // yaw 0 = north-up: camera sits south of the focus looking north (+world z = tile north)
            Vector3 dirToCam = new Vector3((float)(-Math.Sin(yr) * cp), (float)Math.Sin(pr), (float)(-Math.Cos(yr) * cp));
            float dist = (float)(ortho ? cZoom : cZoom * CameraMath.PerspEyeFactor);
            Vector3 focus = new Vector3((float)cFx, 0f, (float)(-cFy));
            Vector3 pos = focus + dirToCam * dist;
            transform.position = pos;
            Vector3 look = focus - pos;
            if (look.sqrMagnitude < 1e-8f) look = Vector3.down;
            transform.rotation = Quaternion.LookRotation(look, Vector3.up);
            if (cam != null)
            {
                cam.orthographic = ortho;
                if (ortho) cam.orthographicSize = Mathf.Max(0.5f, (float)CameraMath.OrthoSize(cZoom));
                else cam.fieldOfView = (float)CameraMath.Fov;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 6000f;
            }
        }

        // ---------------------------------------------------------------- picking helpers (R8)
        /// <summary>Screen pixel -> ground-plane tile coordinates using the rendered camera (works for ortho and perspective).</summary>
        public bool ScreenToTile(Vector3 screenPos, float groundY, out double tx, out double ty)
        {
            Camera c = Cam;
            tx = 0.0; ty = 0.0;
            Ray r = c.ScreenPointToRay(screenPos);
            if (Math.Abs(r.direction.y) < 1e-6f) return false;
            float t = (groundY - r.origin.y) / r.direction.y;
            if (t < 0f) return false;
            Vector3 p = r.origin + r.direction * t;
            tx = p.x; ty = -p.z;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using RecoveryTide.Core;
using RecoveryTide.Sim;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// R10c / R13a procedural strategic boards (GDD 5.2 / 10.1 / TECH_SPEC 5.2-5.3). One board per strategic tier:
    ///   REGIONAL (tier 1)  : 5 zone plates 120x120 on the W5 cross at C(0,0) N(0,180) E(180,0) S(0,-180) W(-180,0), spokes + ring arcs,
    ///                        plate/rim colours by zone state, mode bar, hub beacon, secured gem, raider pips, cache crate, focus brackets;
    ///   NATIONAL (tier 2)  : 3 region plates 380x380 at R0(0,340) R1(300,-170) R2(-300,-170) holding their region board in miniature
    ///                        (380/480 scale), freight link ribbons, secured pips, hub/capital/command beacons, cyber badge;
    ///   CONTINENTAL (tier 3): 3 country plates 640x580 at K0(0,520) K1(530,-310) K2(-530,-310) holding the country's national board in
    ///                        miniature (0.52 scale), coalition link ribbons, capital/command beacons, blockade anchors, cyber pips;
    ///   GLOBAL (tier 4)    : low-poly ellipsoid disc radius 850 with 3 continent medallions at (-400,500) (650,160) (-150,-600),
    ///                        relay arcs, Global Reserve vault at centre, escalation ring + deterrence shields, attack markers.
    /// All geometry is built with the vertex-coloured MeshBuilder (RecoveryTide/VertexLit); no external assets.
    /// Boards live in the same world as the zone diorama, anchored on its centre (CameraMath.BoardOriginX/Y = tile 48,48) so the
    /// LOCAL -> REGIONAL hand-off is a straight zoom continuation. The local WorldView is hidden while a strategic tier is shown,
    /// fog is thinned (Boot.SetStrategicFog), and the active board scales in over the 0.45 s layer hand-off.
    /// </summary>
    public class StrategicView : MonoBehaviour
    {
        public const int FirstTier = 1, LastTier = 4;

        // ---- wiring
        RecoverySim sim;
        CameraRig rig;
        WorldView viewRef;
        Boot bootRef;
        Material mat;
        bool built;

        // ---- per-tier objects + cached meshes
        readonly Transform[] root = new Transform[5];
        readonly MeshFilter[] mf = new MeshFilter[5];
        readonly MeshRenderer[] mr = new MeshRenderer[5];
        readonly Mesh[] mesh = new Mesh[5];
        readonly string[] sig = new string[5];
        readonly int[] tris = new int[5];
        readonly float[] appear = new float[5];
        int shownTier;
        int rebuilds;
        int lastScanFrame = -1;

        public int ShownTier { get { return shownTier; } }
        public int Rebuilds { get { return rebuilds; } }
        public bool LocalActive { get { return viewRef != null && viewRef.gameObject.activeSelf; } }
        public int TierTris(int tier) { return tier >= FirstTier && tier <= LastTier ? tris[tier] : 0; }
        public string TierSignature(int tier) { return tier >= FirstTier && tier <= LastTier ? (sig[tier] ?? "") : ""; }
        public bool BoardActive(int tier)
        {
            return tier >= FirstTier && tier <= LastTier && root[tier] != null && root[tier].gameObject.activeSelf;
        }
        public float TierAppear(int tier) { return tier >= FirstTier && tier <= LastTier ? appear[tier] : 0f; }
        public int ShownBoardTris { get { return shownTier >= FirstTier && shownTier <= LastTier ? tris[shownTier] : 0; } }

        // ================================================================ lifecycle
        public void Setup(Boot boot, RecoverySim simRef, CameraRig rigRef, WorldView view)
        {
            bootRef = boot; sim = simRef; rig = rigRef; viewRef = view;
            mat = WorldModels.CreateVertexMaterial();
            for (int t = FirstTier; t <= LastTier; t++)
            {
                if (root[t] != null) continue;
                GameObject go = new GameObject("Board_" + CameraMath.TierNames[t]);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3((float)CameraMath.BoardOriginX, 0f, -(float)CameraMath.BoardOriginY);
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                root[t] = go.transform;
                mf[t] = go.AddComponent<MeshFilter>();
                mr[t] = go.AddComponent<MeshRenderer>();
                mr[t].sharedMaterial = mat;
                mr[t].shadowCastingMode = ShadowCastingMode.On;
                mr[t].receiveShadows = true;
                mr[t].lightProbeUsage = LightProbeUsage.Off;
                mr[t].reflectionProbeUsage = ReflectionProbeUsage.Off;
                go.SetActive(false);
                sig[t] = "";
            }
            built = true;
            shownTier = 0;
        }

        void LateUpdate()
        {
            if (!built) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            int tier = rig != null ? CameraMath.ClampTier(rig.Tier) : 0;
            bool localOn = tier == 0;

            // 1) local diorama visible only at LOCAL; fog thinned on strategic tiers so far boards keep contrast
            if (sim != null && viewRef != null && viewRef.gameObject.activeSelf != localOn) viewRef.gameObject.SetActive(localOn);
            if (bootRef != null) bootRef.SetStrategicFog(!localOn);

            // 2) toggle the active board, run the 0.45 s layer hand-off (ease-out drop-in)
            for (int t = FirstTier; t <= LastTier; t++)
            {
                if (root[t] == null) continue;
                bool on = t == tier;
                if (root[t].gameObject.activeSelf != on) root[t].gameObject.SetActive(on);
                if (on) appear[t] = Mathf.MoveTowards(appear[t], 1f, dt / (float)CameraMath.TransitionSecs);
                else appear[t] = 0f;
            }
            shownTier = tier;
            if (tier == 0) return;

            // 3) rebuild only when the live state signature changed
            int fn = Time.frameCount;
            if (fn != lastScanFrame)
            {
                lastScanFrame = fn;
                string s = BoardSignature(tier, sim);
                if (s != sig[tier] || mesh[tier] == null) { sig[tier] = s; Rebuild(tier); }
            }
            float a = appear[tier];
            float e = 1f - (1f - a) * (1f - a) * (1f - a);
            float sc = 0.94f + 0.06f * e;
            root[tier].localScale = new Vector3(sc, 0.55f + 0.45f * e, sc);
            root[tier].localPosition = new Vector3((float)CameraMath.BoardOriginX, -16f * (1f - e), -(float)CameraMath.BoardOriginY);
        }

        void Rebuild(int tier)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Reset();
            int n = BuildBoardMesh(mb, tier, sim);
            Mesh m = mb.ToMesh("RT_Board_" + CameraMath.TierNames[tier]);
            if (mesh[tier] != null && mesh[tier] != m)
            {
                try { if (Application.isPlaying) Destroy(mesh[tier]); else DestroyImmediate(mesh[tier]); } catch (Exception) { }
            }
            mesh[tier] = m;
            tris[tier] = n;
            if (mf[tier] != null) mf[tier].sharedMesh = m;
            rebuilds++;
        }

        // ================================================================ geometry helpers (board space: bx right, by north; heights are +y)
        static Color Hex(uint rgb) { return WorldModels.Hex(rgb); }
        static Color Mix(Color a, Color b, float t) { return WorldModels.Mix(a, b, t); }
        static Color Mul(Color a, float f) { return WorldModels.Mul(a, f); }

        /// <summary>Board-space point (bx right, by north, y up) in the board root's local frame (local z = -by).</summary>
        static Vector3 Q(double bx, double y, double by) { return new Vector3((float)bx, (float)y, (float)-by); }

        static void Box(MeshBuilder mb, double bx, double by, double sx, double sy, double y0, double h, Color side, Color top)
        {
            mb.Box((float)bx, (float)y0, (float)by, (float)sx, (float)sy, (float)h, side, top, side);
        }

        static void Cube(MeshBuilder mb, double bx, double by, double sx, double sy, double h, double y0, Color side, Color top)
        {
            mb.Box((float)bx, (float)y0, (float)by, (float)sx, (float)sy, (float)h, side, top, WorldModels.Mul(side, 0.6f));
        }

        /// <summary>Raised square rim frame around a plate.</summary>
        static void Frame(MeshBuilder mb, double bx, double by, double size, double thick, double y0, double h, Color col)
        {
            double o = size * 0.5 - thick * 0.5;
            Box(mb, bx, by + o, size, thick, y0, h, col, col);
            Box(mb, bx, by - o, size, thick, y0, h, col, col);
            Box(mb, bx - o, by, thick, size - thick * 2.0, y0, h, col, col);
            Box(mb, bx + o, by, thick, size - thick * 2.0, y0, h, col, col);
        }

        /// <summary>Six-sided lantern beacon: prism base + cone cap (hub / command / capital markers).</summary>
        static void Beacon(MeshBuilder mb, double bx, double by, double y0, double r, double h, Color side, Color cap)
        {
            mb.Cyl((float)bx, (float)y0, (float)by, (float)r, (float)(r * 0.72), (float)h, 6, side, cap);
            mb.Cone((float)bx, (float)(y0 + h), (float)by, (float)(r * 0.92), (float)(h * 1.7), 6, cap);
        }

        static void ArcPts(List<Vector2> pts, double cx, double cy, double r, double a0Deg, double a1Deg, int segs)
        {
            for (int i = 0; i <= segs; i++)
            {
                double t = i / (double)segs;
                double a = (a0Deg + (a1Deg - a0Deg) * t) * Math.PI / 180.0;
                pts.Add(new Vector2((float)(cx + Math.Cos(a) * r), (float)(cy + Math.Sin(a) * r)));
            }
        }

        /// <summary>Flat raised ribbon along a 2D polyline (board x/y), top face at y + thick with thin side walls.</summary>
        static void Ribbon(MeshBuilder mb, IList<Vector2> pts, double width, double y, double thick, Color col)
        {
            Color side = Mul(col, 0.6f);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1];
                float dx = b.x - a.x, dy = b.y - a.y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-4f) continue;
                float nx = -dy / len * (float)(width * 0.5), ny = dx / len * (float)(width * 0.5);
                Vector3 mid = Q((a.x + b.x) * 0.5, y, (a.y + b.y) * 0.5);
                Vector3 a0 = Q(a.x - nx, y + thick, a.y - ny), a1 = Q(a.x + nx, y + thick, a.y + ny);
                Vector3 b0 = Q(b.x - nx, y + thick, b.y - ny), b1 = Q(b.x + nx, y + thick, b.y + ny);
                mb.RawFace(a0, a1, b1, b0, mid, col);
                Vector3 sa0 = Q(a.x - nx, y, a.y - ny), sa1 = Q(a.x + nx, y, a.y + ny), sb0 = Q(b.x - nx, y, b.y - ny), sb1 = Q(b.x + nx, y, b.y + ny);
                mb.RawFace(sa0, sa1, a1, a0, mid, side);
                mb.RawFace(sb0, sb1, b1, b0, mid, side);
                mb.RawFace(sa0, sb0, b0, a0, mid, side);
                mb.RawFace(sa1, sb1, b1, a1, mid, side);
            }
        }

        static List<Vector2> Seg(double ax, double ay, double bx, double by, double t0, double t1)
        {
            List<Vector2> l = new List<Vector2>(2);
            l.Add(new Vector2((float)(ax + (bx - ax) * t0), (float)(ay + (by - ay) * t0)));
            l.Add(new Vector2((float)(ax + (bx - ax) * t1), (float)(ay + (by - ay) * t1)));
            return l;
        }

        // ---- state palette
        static Color PlateTop(string st)
        {
            switch (st)
            {
                case "Secured": return Hex(0x2A4634);
                case "Active": return Hex(0x243B47);
                case "Contested": return Hex(0x4E2C27);
                case "Expedition": case "Operation": return Hex(0x44391E);
                case "Unentered": return Hex(0x262B25);
                case "Locked": return Hex(0x1B1F1B);
                default: return Hex(0x242B25);
            }
        }

        static Color SubTop(string st)
        {
            switch (st)
            {
                case "Secured": return Hex(0x3C6C4C);
                case "Active": return Hex(0x345A6E);
                case "Contested": return Hex(0x74403A);
                case "Expedition": case "Operation": return Hex(0x6A5A2C);
                case "Unentered": return Hex(0x2E342D);
                case "Locked": return Hex(0x202420);
                default: return Hex(0x2A322B);
            }
        }

        static Color StateRim(string st)
        {
            switch (st)
            {
                case "Secured": return Hex(0x7CD98E);
                case "Active": return Hex(0x5FC6D6);
                case "Contested": return Hex(0xE5604A);
                case "Expedition": case "Operation": return Hex(0xF2B84B);
                case "Unentered": return Hex(0x9A8F70);
                default: return Hex(0x465044);
            }
        }

        static char StateCode(string st)
        {
            if (st == "Secured") return 'S';
            if (st == "Active") return 'A';
            if (st == "Contested") return 'C';
            if (st == "Expedition") return 'E';
            if (st == "Operation") return 'O';
            if (st == "Unentered") return 'U';
            return 'L';
        }

        static int AliveRaiders(ZoneState z)
        {
            int n = 0;
            if (z != null && z.Raiders != null) for (int i = 0; i < z.Raiders.Count; i++) if (z.Raiders[i] != null && z.Raiders[i].Hp > 0) n++;
            return n;
        }

        static bool AnyCache(ZoneState z)
        {
            if (z == null || z.Sites == null) return false;
            for (int i = 0; i < z.Sites.Count; i++)
            {
                SiteState s = z.Sites[i];
                if (s == null || s.Cache == null) continue;
                for (int k = 0; k < 8 && k < s.Cache.Length; k++) if (s.Cache[k] > 0.5) return true;
            }
            return false;
        }

        static bool BlockadeOn(RecoverySim sim, int countryId)
        {
            GlobeState g = sim != null ? sim.State.Globe : null;
            if (g == null) return false;
            if (g.Pending != null && g.Pending.Kind == "blockade" && g.Pending.Country == countryId) return true;
            if (g.Active != null) for (int i = 0; i < g.Active.Count; i++) { GlobalAttack a = g.Active[i]; if (a != null && a.Kind == "blockade" && a.Country == countryId) return true; }
            return false;
        }

        static bool AttackOnContinent(RecoverySim sim, int c)
        {
            GlobeState g = sim != null ? sim.State.Globe : null;
            if (g == null) return false;
            if (g.Pending != null && g.Pending.Continent == c) return true;
            if (g.Active != null) for (int i = 0; i < g.Active.Count; i++) { GlobalAttack a = g.Active[i]; if (a != null && a.Continent == c) return true; }
            return false;
        }

        // ================================================================ state signature (cheap change detection)
        /// <summary>Compact signature of the live state a board's colours/markers depend on; empty for invalid tiers.</summary>
        public static string BoardSignature(int tier, RecoverySim sim)
        {
            if (sim == null || sim.State == null) return "";
            CampaignState st = sim.State;
            StringBuilder sb = new StringBuilder(48);
            switch (tier)
            {
                case 1:
                    {
                        RegionState reg = st.Regions.Count > 0 ? st.Regions[0] : null;
                        int rid = reg != null ? reg.Id : 0;
                        for (int z = 0; z < 5; z++)
                        {
                            ZoneState zn = sim.GetZone(Ids.ZoneIdOfRegionSlot(rid, z));
                            sb.Append(zn != null ? StateCode(zn.State) : 'L');
                            if (zn != null) sb.Append(zn.Mode == "Direct" ? 'D' : 'd');
                            if (zn != null) { sb.Append(zn.Kind != null && zn.Kind.Length > 0 ? zn.Kind[0] : '?'); sb.Append((char)('0' + Math.Min(9, Math.Max(0, zn.PopInit / 1000)))); }
                        }
                        sb.Append(reg != null && reg.Combined ? 'C' : 'c');
                        sb.Append('|').Append(reg != null ? reg.HubZone : -1);
                        sb.Append('|').Append(reg != null ? (int)(reg.Interdiction / 5.0) : 0);
                        sb.Append('|').Append(reg != null ? (int)(reg.Intel / 10.0) : 0);
                        double now = sim.Now;
                        for (int e = 0; e < 8; e++) sb.Append(reg != null && reg.ReconUntil != null && e < reg.ReconUntil.Length && reg.ReconUntil[e] > now ? 'r' : '-');
                        for (int z = 0; z < 5; z++)
                        {
                            ZoneState zn = sim.GetZone(Ids.ZoneIdOfRegionSlot(rid, z));
                            sb.Append(AliveRaiders(zn) > 0 ? '!' : '.');
                            sb.Append(AnyCache(zn) ? '*' : '.');
                        }
                        return sb.ToString();
                    }
                case 2:
                    {
                        for (int r = 0; r < 3; r++)
                        {
                            int rid = r;
                            RegionState rs = sim.GetRegion(rid);
                            sb.Append(rs != null && rs.Combined ? 'C' : (rs != null && rs.Opened ? 'O' : 'x'));
                            sb.Append(rs != null ? rs.HubZone : -1);
                            for (int z = 0; z < 5; z++)
                            {
                                ZoneState zn = sim.GetZone(Ids.ZoneIdOfRegionSlot(rid, z));
                                sb.Append(zn != null ? StateCode(zn.State) : 'L');
                                sb.Append(zn != null && zn.Mode == "Direct" ? 'D' : 'd');
                            }
                            sb.Append(';');
                        }
                        CountryState co = st.Countries.Count > 0 ? st.Countries[0] : null;
                        sb.Append('|').Append(co != null ? (int)(co.CyberThreat / 10.0) : 0);
                        sb.Append(co != null && (co.Attack != null || co.Pending != null) ? '!' : '.');
                        sb.Append(co != null ? co.CapitalZone : -1);
                        sb.Append(co != null && co.Combined ? 'C' : 'c');
                        sb.Append(co != null && co.CapitalZone >= 0 && HasBuilt(sim.GetZone(co.CapitalZone), "natcap") ? 'N' : 'n');
                        return sb.ToString();
                    }
                case 3:
                    {
                        ContinentState cs0 = st.Continents.Count > 0 ? st.Continents[0] : null;
                        sb.Append(cs0 != null && cs0.Combined ? 'C' : 'o');
                        for (int cid = 0; cid < 3; cid++)
                        {
                            CountryState co = st.Countries.Count > cid ? st.Countries[cid] : null;
                            sb.Append(co != null && co.Combined ? 'C' : 'c');
                            sb.Append(co != null && co.Attack != null ? '!' : (co != null && co.CyberThreat >= 45.0 ? '?' : '.'));
                            sb.Append(BlockadeOn(sim, cid) ? 'B' : '-');
                            sb.Append(co != null ? co.CapitalZone : -1);
                            sb.Append(co != null && co.CapitalZone >= 0 && HasBuilt(sim.GetZone(co.CapitalZone), "natcap") ? 'N' : 'n');
                            for (int r = 0; r < 3; r++)
                            {
                                RegionState rs = sim.GetRegion(cid * 3 + r);
                                sb.Append(rs != null && rs.Combined ? 'C' : (rs != null && rs.Opened ? 'O' : 'x'));
                                sb.Append(rs != null && rs.HubZone >= 0 ? 'h' : '-');
                            }
                            sb.Append(';');
                        }
                        return sb.ToString();
                    }
                case 4:
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            ContinentState cs = st.Continents.Count > c ? st.Continents[c] : null;
                            sb.Append(cs != null && cs.Combined ? 'C' : 'c');
                            sb.Append(AttackOnContinent(sim, c) ? '!' : '.');
                            for (int k = 0; k < 3; k++)
                            {
                                CountryState co = st.Countries.Count > c * 3 + k ? st.Countries[c * 3 + k] : null;
                                bool anyComb = false;
                                if (co != null) for (int r = 0; r < 3; r++) { RegionState rr = sim.GetRegion(co.Id * 3 + r); if (rr != null && rr.Opened) anyComb = true; }
                                sb.Append(co != null && co.Combined ? 'C' : (co != null && co.DirectorateAligned ? 'E' : ((co != null && (anyComb || co.CapitalZone >= 0 || co.CyberThreat > 0.5 || co.Attack != null)) ? 'o' : 'x')));
                            }
                            sb.Append(';');
                        }
                        GlobeState g = st.Globe;
                        sb.Append('|').Append((int)(g.Escalation / 4.0));
                        sb.Append('|').Append((g.Pending != null ? 1 : 0) + (g.Active != null ? g.Active.Count : 0));
                        double rs = 0.0; if (g.Reserve != null) for (int k = 0; k < 8; k++) rs += g.Reserve[k];
                        sb.Append('|').Append((int)(rs / 25.0));
                        sb.Append(g.WmdPending ? 'W' : '-');
                        return sb.ToString();
                    }
                default:
                    return "";
            }
        }

        // ================================================================ board builder entry
        /// <summary>Builds the mesh of a strategic board into <paramref name="mb"/> (board root frame). Returns triangle count.</summary>
        public static int BuildBoardMesh(MeshBuilder mb, int tier, RecoverySim sim)
        {
            if (mb == null) return 0;
            mb.Reset();
            switch (tier)
            {
                case 1: BuildRegional(mb, sim); break;
                case 2: BuildNational(mb, sim); break;
                case 3: BuildContinental(mb, sim); break;
                case 4: BuildGlobal(mb, sim); break;
                default: return 0;
            }
            return mb.TriCount;
        }

        // ================================================================ shared helpers
        static bool HasBuilt(ZoneState z, string type)
        {
            if (z == null || z.Buildings == null) return false;
            for (int i = 0; i < z.Buildings.Count; i++)
            {
                BuildingState b = z.Buildings[i];
                if (b != null && b.Type == type && b.Built && !b.Destroyed && b.Hp > 0.0) return true;
            }
            return false;
        }

        static void FlagSmall(MeshBuilder mb, double bx, double y0, double by, double h, Color col)
        {
            mb.Cyl((float)bx, (float)y0, (float)by, 1.6f, 1.2f, (float)h, 5, Hex(0xD3CCB8), Hex(0xD3CCB8));
            mb.Box((float)(bx + h * 0.16), (float)(y0 + h - 8.0), (float)by, (float)(h * 0.42), 0.8f, (float)(h * 0.26), col, Mul(col, 1.1f));
        }

        // ================================================================ REGIONAL board (tier 1): multi-local control, five zone dioramas
        static void BuildRegional(MeshBuilder mb, RecoverySim sim)
        {
            CampaignState st = sim != null ? sim.State : null;
            RegionState reg = st != null && st.Regions.Count > 0 ? st.Regions[0] : null;
            int rid = reg != null ? reg.Id : 0;
            double now = sim != null ? sim.Now : 0.0;
            double inter = reg != null ? reg.Interdiction : 20.0;
            bool combined = reg != null && reg.Combined;
            int hubZone = reg != null ? reg.HubZone : -1;

            // octagonal backdrop disc (grounds the 480-unit board against the dark clear colour)
            mb.Cyl(0f, 0f, 0f, 252f, 238f, 1.4f, 8, Hex(0x121814), Hex(0x1C2721), false, (float)(Math.PI / 8.0));

            // links: 4 spokes (C <-> N/E/S/W, edges E0-E3) and 4 ring arcs (E4-E7) at radius 176
            Color baseLink = Mix(Hex(0x59654F), Hex(0x9A4034), (float)Math.Min(1.0, Math.Max(0.0, (inter - 15.0) / 75.0)));
            double[] nx = CameraMath.RegionNodeX, ny = CameraMath.RegionNodeY;
            for (int z = 1; z <= 4; z++)
            {
                bool recon = reg != null && reg.ReconUntil != null && z < reg.ReconUntil.Length && reg.ReconUntil[z] > now;
                Color lc = recon ? Mix(baseLink, Hex(0x2F8C9A), 0.6f) : baseLink;
                double ux = nx[z] / 180.0, uy = ny[z] / 180.0;
                Ribbon(mb, Seg(ux * 68.0, uy * 68.0, ux * 122.0, uy * 122.0, 0.0, 1.0), 14.0, 1.2, 2.4, lc);
                // dashed centre-line (supply / command flow) + outward chevron toward the outer zone plate
                for (int k = 0; k < 5; k++)
                {
                    double t0 = 0.62 + k * 0.085;
                    Ribbon(mb, Seg(ux * 180.0, uy * 180.0, ux * 180.0, uy * 180.0, t0, t0 + 0.04), 2.2, 4.0, 1.0, Hex(0xD9C79A));
                }
                double ax = ux * 118.0, ay = uy * 118.0;
                Vector3 tip = Q(ax + ux * 9.0, 5.2, ay + uy * 9.0);
                Vector3 l = Q(ax - ux * 3.0 - uy * 7.0, 5.2, ay - uy * 3.0 + ux * 7.0);
                Vector3 r = Q(ax - ux * 3.0 + uy * 7.0, 5.2, ay - uy * 3.0 - ux * 7.0);
                mb.RawTri(tip, l, r, Q(ax, 0.0, ay), Hex(0xF2B84B));
            }
            double[] ringFrom = { 90.0, 0.0, -90.0, 180.0 };
            double[] ringTo = { 0.0, -90.0, -180.0, 90.0 };
            for (int e = 0; e < 4; e++)
            {
                int edge = 4 + e;
                bool recon = reg != null && reg.ReconUntil != null && edge < reg.ReconUntil.Length && reg.ReconUntil[edge] > now;
                Color lc = recon ? Mix(baseLink, Hex(0x2F8C9A), 0.6f) : baseLink;
                List<Vector2> arc = new List<Vector2>(13);
                ArcPts(arc, 0.0, 0.0, 176.0, ringFrom[e], ringTo[e], 12);
                Ribbon(mb, arc, 10.0, 1.2, 2.2, lc);
                for (int k = 0; k < 3; k++)
                {
                    double a0 = ringFrom[e] + (ringTo[e] - ringFrom[e]) * (0.25 + k * 0.25);
                    double a1 = a0 + (ringTo[e] - ringFrom[e]) * 0.06;
                    List<Vector2> tick = new List<Vector2>(2);
                    tick.Add(new Vector2((float)(Math.Cos(a0 * Math.PI / 180.0) * 176.0), (float)(Math.Sin(a0 * Math.PI / 180.0) * 176.0)));
                    tick.Add(new Vector2((float)(Math.Cos(a1 * Math.PI / 180.0) * 176.0), (float)(Math.Sin(a1 * Math.PI / 180.0) * 176.0)));
                    Ribbon(mb, tick, 2.4, 3.8, 0.9, Hex(0xD9C79A));
                }
            }

            // R15 convoy tokens travelling on the links (mini trucks / auto-supply haulers)
            if (reg != null && reg.Convoys != null)
            {
                for (int ci = 0; ci < reg.Convoys.Count; ci++)
                {
                    ConvoyOrder c = reg.Convoys[ci];
                    if (c == null || c.Status != "EnRoute" || c.Path == null || c.Path.Length < 2) continue;
                    int li = Mathf.Clamp(c.LegIdx, 0, c.Path.Length - 2);
                    int fromSlot = Ids.ZoneZ(c.Path[li]), toSlot = Ids.ZoneZ(c.Path[li + 1]);
                    if (fromSlot < 0 || fromSlot > 4 || toSlot < 0 || toSlot > 4 || fromSlot == toSlot) continue;
                    double tt = c.LegSecs > 1e-6 ? 1.0 - Mathf.Clamp01((float)(c.LegLeft / c.LegSecs)) : 0.5;
                    double px, pyy, yaw;
                    if (fromSlot == 0 || toSlot == 0)
                    {
                        int outer = fromSlot == 0 ? toSlot : fromSlot;
                        double cnx = CameraMath.RegionNodeX[outer], cny = CameraMath.RegionNodeY[outer];
                        double len = Math.Sqrt(cnx * cnx + cny * cny); if (len < 1e-6) continue;
                        double f = fromSlot == 0 ? (0.40 + 0.26 * tt) : (0.66 - 0.26 * tt);
                        px = cnx / len * (len * f); pyy = cny / len * (len * f);
                        double dirx = (fromSlot == 0 ? 1.0 : -1.0) * cnx / len, diry = (fromSlot == 0 ? 1.0 : -1.0) * cny / len;
                        yaw = Math.Atan2(-dirx, diry);
                    }
                    else
                    {
                        double ax = CameraMath.RegionNodeX[fromSlot], ay = CameraMath.RegionNodeY[fromSlot];
                        double bxv = CameraMath.RegionNodeX[toSlot], byv = CameraMath.RegionNodeY[toSlot];
                        double lx = ax + (bxv - ax) * tt, ly = ay + (byv - ay) * tt;
                        double ll = Math.Sqrt(lx * lx + ly * ly); if (ll < 1e-6) continue;
                        px = lx / ll * 176.0; pyy = ly / ll * 176.0;
                        double dx = bxv - ax, dy = byv - ay; double dl = Math.Sqrt(dx * dx + dy * dy); if (dl < 1e-6) continue;
                        yaw = Math.Atan2(-dx / dl, dy / dl);
                    }
                    StrategicModels.ConvoyToken(mb, px, pyy, 8.2, yaw, 11.5, c.IsAutoSupply);
                }
            }

            // five zone plates on the W5 cross: zone slot z -> node z (C, N, E, S, W)
            const double py = 2.0, plateH = 9.0, top = py + plateH;
            Color soilDk = Hex(0x4E4030), soilMid = Hex(0x8A7A64);
            for (int z = 0; z < 5; z++)
            {
                int zid = Ids.ZoneIdOfRegionSlot(rid, z);
                ZoneState zn = sim != null ? sim.GetZone(zid) : null;
                string zs = zn != null ? zn.State : "Locked";
                double bx = nx[z], by = ny[z];
                Color pt = PlateTop(zs), ps = Mul(pt, 0.56f), rim = StateRim(zs);
                // cut-earth diorama skirt + plate slab
                Box(mb, bx, by, 129.0, 129.0, 0.4, 2.2, soilDk, soilMid);
                mb.Box((float)bx, (float)py, (float)by, 120f, 120f, (float)plateH, ps, pt, ps);
                Color inset = Mix(pt, Hex(0xEDE6D2), 0.07f);
                Box(mb, bx, by, 96.0, 96.0, top, 1.0, inset, inset);
                Frame(mb, bx, by, 120.0, 4.2, top, 1.8, rim);
                double groundY = top + 1.0;

                // miniature settlement diorama (city / town / rural farmstead / industrial plant) tinted by zone state
                StrategicModels.Settlement(mb, bx, by, groundY, 27.0, zn != null ? zn.Kind : "town", zs, zn != null ? zn.Biome : null, zn != null ? zn.PopInit : 1200, zid * 13 + 5);

                // mode bar on the south edge: cyan = Direct command, sand = Delegated (ZAM)
                if (zn != null && (zs == "Active" || zs == "Secured" || zs == "Contested"))
                {
                    Color mc = zn.Mode == "Direct" ? Hex(0x5FC6D6) : Hex(0xCBB98A);
                    Box(mb, bx, by - 45.0, 56.0, 5.0, top + 0.6, 1.3, mc, mc);
                }
                // regional hub miniature (detailed hub model, amber beacon) on the hub zone
                if (hubZone == z)
                {
                    StrategicModels.MiniBuilding(mb, bx - 25.0, by - 25.0, groundY, 0.55f, 6.0f, "hub", 2.55f, Hex(0xF2B84B), 0.45f);
                    Beacon(mb, bx - 39.0, by - 39.0, groundY, 4.6, 5.6, Hex(0xD99A34), Hex(0xF2B84B));
                }
                // regional command: gold ring + corner banners on the centre zone once combined
                if (combined && z == 0)
                {
                    StrategicModels.GroundRing(mb, bx, by, groundY + 0.35, 28.0, 32.5, Hex(0xE3B94E));
                    Beacon(mb, bx - 38.0, by + 38.0, groundY, 7.5, 9.0, Hex(0xE3B94E), Hex(0xFFE3A0));
                    Beacon(mb, bx + 38.0, by - 38.0, groundY, 6.5, 8.0, Hex(0x3FA7A0), Hex(0x63C4BC));
                    FlagSmall(mb, bx - 38.0, groundY, by - 38.0, 34.0, Hex(0xE3B94E));
                }
                // secured gem (green) at NE, raider pips (red) at SE, cache crate stack (amber) at NW
                if (zs == "Secured") Cube(mb, bx + 38.0, by + 38.0, 13.0, 13.0, 9.0, groundY, Hex(0x2F8C54), Hex(0x7CD98E));
                int raiders = AliveRaiders(zn);
                if (raiders > 0)
                {
                    int n = Math.Min(3, raiders);
                    for (int i = 0; i < n; i++) mb.Cone((float)(bx + 26.0 + i * 13.0), (float)(groundY + 0.4), (float)(by - 34.0), 5.6f, 12f, 4, Hex(0xE5604A), (float)(Math.PI / 4.0));
                }
                if (AnyCache(zn)) StrategicModels.CacheStack(mb, bx - 37.0, by + 37.0, groundY, 17.0f);
                // focus brackets on the centre zone slot (slot 0)
                if (z == 0)
                {
                    Color fc = Hex(0xF4EFE0);
                    double fy = top + 1.2;
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sy = -1; sy <= 1; sy += 2)
                        {
                            double px0 = bx + sx * 54.0, py0 = by + sy * 54.0;
                            Box(mb, px0 - sx * 6.0, py0, 13.0, 2.8, fy, 1.5, fc, fc);
                            Box(mb, px0, py0 - sy * 6.0, 2.8, 13.0, fy, 1.5, fc, fc);
                        }
                    }
                }
            }
            // command ring outside the centre plate when combined
            if (combined)
            {
                List<Vector2> ring = new List<Vector2>(25);
                ArcPts(ring, 0.0, 0.0, 90.0, 0.0, 360.0, 24);
                Ribbon(mb, ring, 5.0, top + 1.2, 1.4, Hex(0xE3B94E));
            }
        }

        // ================================================================ NATIONAL board (tier 2): three region dioramas + national city / region markers
        static void BuildNational(MeshBuilder mb, RecoverySim sim)
        {
            CampaignState st = sim != null ? sim.State : null;
            const int cid = 0;                            // focus country (home country)
            int rbase = cid * 3;
            CountryState co = st != null && st.Countries.Count > cid ? st.Countries[cid] : null;
            bool countryCombined = co != null && co.Combined;
            int capZone = co != null ? co.CapitalZone : -1;
            bool natAlive = capZone >= 0 && sim != null && HasBuilt(sim.GetZone(capZone), "natcap");

            // backdrop octagon under the ~980x890 board
            mb.Cyl(0f, 0f, 0f, 566f, 548f, 1.4f, 8, Hex(0x121814), Hex(0x1A231C), false, 0f);

            // freight link ribbons between the 3 region plates (clipped at 30%..70% of each centre-to-centre line)
            double[] nxR = CameraMath.NationalNodeX, nyR = CameraMath.NationalNodeY;
            Color linkC = Hex(0x59654F);
            int[,] pairs = { { 0, 1 }, { 1, 2 }, { 0, 2 } };
            for (int p = 0; p < 3; p++)
            {
                int a = pairs[p, 0], b = pairs[p, 1];
                Ribbon(mb, Seg(nxR[a], nyR[a], nxR[b], nyR[b], 0.285, 0.715), 18.0, 1.2, 2.6, linkC);
                for (int k = 0; k < 3; k++)
                {
                    double t0 = 0.36 + k * 0.1;
                    Ribbon(mb, Seg(nxR[a], nyR[a], nxR[b], nyR[b], t0, t0 + 0.05), 3.0, 4.1, 1.0, Hex(0xD9C79A));
                }
            }
            // access roads from the central National Command plaza to each region plate
            double plazaY = 90.0;
            for (int r = 0; r < 3; r++)
            {
                double dx = nxR[r], dy = nyR[r] - plazaY;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1.0) continue;
                Ribbon(mb, Seg(0.0, plazaY, nxR[r], nyR[r], 44.0 / len, 0.5), 16.0, 1.5, 2.2, Hex(0x4A5146));
            }

            // R15 freight tokens travelling on the freight link ribbons (country 0, InTransit National Freight orders)
            if (co != null && co.Freight != null)
            {
                for (int fi = 0; fi < co.Freight.Count; fi++)
                {
                    FreightOrder fo = co.Freight[fi];
                    if (fo == null || fo.Status != "InTransit" || fo.TransitTotal <= 1e-6) continue;
                    int ra = Ids.RegionOfZone(fo.FromZone) - rbase, rb = Ids.RegionOfZone(fo.ToZone) - rbase;
                    if (ra < 0 || ra > 2 || rb < 0 || rb > 2 || ra == rb) continue;
                    double dx = nxR[rb] - nxR[ra], dy = nyR[rb] - nyR[ra]; double dl = Math.Sqrt(dx * dx + dy * dy); if (dl < 1e-6) continue;
                    // keep the token on the visible ribbon span between the two plates (outside both 190-half plates)
                    double mm = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    double tEdge = Math.Min(0.45, 208.0 / mm);
                    double tt = tEdge + (1.0 - 2.0 * tEdge) * Math.Min(0.92, Math.Max(0.08, 1.0 - fo.TransitLeft / fo.TransitTotal));
                    double px = nxR[ra] + dx * tt, pyy = nyR[ra] + dy * tt;
                    StrategicModels.ConvoyToken(mb, px, pyy, 8.2, Math.Atan2(-dx / dl, dy / dl), 13.0, false);
                }
            }

            const double s = 380.0 / 480.0, py = 2.0, ph = 13.0, top = py + ph;
            Color soilDk = Hex(0x4E4030), soilMid = Hex(0x8A7A64);
            for (int r = 0; r < 3; r++)
            {
                int rid = rbase + r;
                RegionState rs = sim != null ? sim.GetRegion(rid) : null;
                double bx = nxR[r], by = nyR[r];
                bool comb = rs != null && rs.Combined, opened = rs != null && rs.Opened;
                Color pt = comb ? Hex(0x22382A) : (opened ? Hex(0x213039) : Hex(0x222723));
                Color ps = Mul(pt, 0.55f);
                Color rim = comb ? Hex(0xE3B94E) : (opened ? Hex(0x5FC6D6) : Hex(0x6E7868));
                Box(mb, bx, by, 392.0, 392.0, 0.4, 2.2, soilDk, soilMid);
                mb.Box((float)bx, (float)py, (float)by, 380f, 380f, (float)ph, ps, pt, ps);
                Color inset = Mix(pt, Hex(0xE6EFE6), 0.05f);
                Box(mb, bx, by, 352.0, 352.0, top, 0.8, inset, inset);
                Frame(mb, bx, by, 380.0, 6.0, top + 0.0, 2.4, rim);
                double subTop = top + 0.8 + 3.6 + 0.7;

                // major national city in this region: the metro zone with the largest pop (else largest pop)
                int majorSlot = -1; int bestPop = -1;
                for (int z = 0; z < 5; z++)
                {
                    ZoneState zz = sim != null ? sim.GetZone(Ids.ZoneIdOfRegionSlot(rid, z)) : null;
                    if (zz == null) continue;
                    int score = zz.PopInit + (zz.Kind == "metro" ? 100000 : 0);
                    if (score > bestPop) { bestPop = score; majorSlot = z; }
                }
                int secured = 0;
                for (int z = 0; z < 5; z++)
                {
                    int zid = Ids.ZoneIdOfRegionSlot(rid, z);
                    ZoneState zn = sim != null ? sim.GetZone(zid) : null;
                    string zs = zn != null ? zn.State : "Locked";
                    if (zs == "Secured") secured++;
                    double zx = bx + CameraMath.RegionNodeX[z] * s, zy = by + CameraMath.RegionNodeY[z] * s;
                    Color zt = SubTop(zs), zsd = Mul(zt, 0.6f);
                    mb.Box((float)zx, (float)(top + 0.8), (float)zy, 95f, 95f, 3.6f, zsd, zt, zsd);
                    Frame(mb, zx, zy, 95.0, 2.8, top + 4.4, 1.3, StateRim(zs));
                    // micro settlement diorama (city / town / rural / industrial) on the zone sub-plate
                    if (zn != null)
                        StrategicModels.Settlement(mb, zx, zy, subTop, 19.0, zn.Kind, zs, zn.Biome, zn.PopInit, zid * 11 + 3);
                    // direct-command bar on the sub-plate
                    if (zn != null && zn.Mode == "Direct" && (zs == "Active" || zs == "Contested"))
                        Box(mb, zx, zy - 40.0, 40.0, 3.8, top + 4.4, 1.1, Hex(0x5FC6D6), Hex(0x5FC6D6));
                    // regional hub miniature
                    if (rs != null && rs.HubZone == z)
                    {
                        StrategicModels.MiniBuilding(mb, zx - 32.0, zy - 32.0, subTop, 0.45f, 4.8f, "hub", 2.55f, Hex(0xF2B84B), 0.45f);
                        Beacon(mb, zx - 41.0, zy - 41.0, subTop, 3.0f, 4.0f, Hex(0xD99A34), Hex(0xF2B84B));
                    }
                    // national capital zone: gold crown pin + capital beacon
                    bool isCap = co != null && capZone >= 0 && Ids.RegionOfZone(capZone) == rid && Ids.ZoneZ(capZone) == z;
                    if (isCap)
                    {
                        StrategicModels.CrownPin(mb, zx + 32.0, zy + 32.0, subTop, 13.0, countryCombined, Hex(0xFFE3A0));
                        Beacon(mb, zx + 41.0, zy + 41.0, subTop, 3.2f, 4.4f, Hex(0xE3B94E), Hex(0xFFF0B8));
                    }
                    // major city pin (SE corner) for the region's largest city when it is not the capital slot
                    if (z == majorSlot && !isCap && zn != null && zn.State != "Locked")
                    {
                        StrategicModels.CrownPin(mb, zx + 32.0, zy - 32.0, subTop, 9.5, false, zn.Kind == "metro" ? Hex(0x2FA39A) : Hex(0xE3B94E));
                        mb.Cone((float)(zx + 32.0), (float)(subTop + 1.0), (float)(zy - 32.0), 3.4f, 6.0f, 4, Hex(0xF2B84B), 0.785398f);
                    }
                }
                // secured pips row (5) along the south edge
                for (int i = 0; i < 5; i++)
                {
                    Color pc = i < secured ? Hex(0x7CD98E) : Hex(0x3A443C);
                    Box(mb, bx - 56.0 + i * 28.0, by - 168.0, 20.0, 7.0, top + 0.8, 2.2, Mul(pc, 0.6f), pc);
                }
                // region citadel marker at the NW corner (gold combined / cyan opened / grey locked)
                StrategicModels.RegionMarker(mb, bx - 148.0, by + 148.0, top + 1.0, comb ? "combined" : (opened ? "opened" : "locked"), 24.0, comb);
                // gold command ring around a combined region plate
                if (comb) StrategicModels.GroundRing(mb, bx, by, top + 1.6, 170.0, 176.0, Hex(0xE3B94E));
            }

            // ---- national command plaza: dais + command post (natcap when combined & alive, hq while establishing)
            mb.Cyl(0f, 16.0f, (float)plazaY, 52f, 44f, 3.0f, 8, Hex(0x2A3530), Hex(0x3A4A42), false, (float)(Math.PI / 8.0));
            mb.Cyl(0f, 19.0f, (float)plazaY, 40f, 34f, 2.2f, 10, Hex(0x35443C), Hex(0x44584C), false, 0.0f);
            StrategicModels.GroundRing(mb, 0.0, plazaY, 21.4, 36.0, 41.0, countryCombined && natAlive ? Hex(0xE3B94E) : Hex(0x5FC6D6));
            if (countryCombined && natAlive)
            {
                StrategicModels.MiniBuilding(mb, 0.0, plazaY, 21.0, 0.0f, 20.0f, "natcap", 3.45f, Hex(0xF2B84B), 0.55f);
                StrategicModels.GroundRing(mb, 0.0, plazaY, 21.8, 47.0, 52.0, Hex(0x7CD98E));
                FlagSmall(mb, -30.0, 21.0, plazaY, 36.0, Hex(0x3FA7A0));
                FlagSmall(mb, 30.0, 21.0, plazaY, 36.0, Hex(0xE3B94E));
            }
            else
            {
                StrategicModels.MiniBuilding(mb, 0.0, plazaY, 20.0, 0.0f, 17.0f, "hq", 2.2f, Hex(0xF2B84B), 0.5f);
            }

            // cyber badge above the national board: crimson when attacked, amber >= 60, gold >= 30, cyan below
            double ct = co != null ? co.CyberThreat : 0.0;
            bool underAttack = co != null && (co.Attack != null || co.Pending != null);
            Color cyb = underAttack ? Hex(0xE5604A) : (ct >= 60.0 ? Hex(0xE5604A) : (ct >= 30.0 ? Hex(0xF2B84B) : Hex(0x5FC6D6)));
            Beacon(mb, 0.0, 548.0, 1.6, 15.0, 12.0, Mul(cyb, 0.55f), cyb);
        }

        // ================================================================ CONTINENTAL board (tier 3): three country dioramas + coalition table
        static void BuildContinental(MeshBuilder mb, RecoverySim sim)
        {
            CampaignState st = sim != null ? sim.State : null;
            const int cont = 0;                           // focus continent (home continent)
            mb.Cyl(0f, 0f, 0f, 910f, 885f, 1.4f, 8, Hex(0x121814), Hex(0x1A231C), false, 0f);

            // coalition link ribbons between the 3 country plates
            double[] nxK = CameraMath.ContinentNodeX, nyK = CameraMath.ContinentNodeY;
            Color linkC = Hex(0x59654F);
            int[,] pairs = { { 0, 1 }, { 1, 2 }, { 0, 2 } };
            for (int p = 0; p < 3; p++)
            {
                int a = pairs[p, 0], b = pairs[p, 1];
                Ribbon(mb, Seg(nxK[a], nyK[a], nxK[b], nyK[b], 0.27, 0.73), 24.0, 1.2, 3.0, linkC);
                for (int k = 0; k < 4; k++)
                {
                    double t0 = 0.34 + k * 0.09;
                    Ribbon(mb, Seg(nxK[a], nyK[a], nxK[b], nyK[b], t0, t0 + 0.045), 3.4, 4.2, 1.0, Hex(0xD9C79A));
                }
            }
            // coalition table at the continental centre (between the three country plates)
            ContinentState cst = st != null && st.Continents.Count > cont ? st.Continents[cont] : null;
            bool contCombined = cst != null && cst.Combined;
            bool anyOpenedC = false;
            for (int k = 0; k < 3; k++)
            {
                CountryState ck = st != null && st.Countries.Count > cont * 3 + k ? st.Countries[cont * 3 + k] : null;
                if (ck != null && (ck.Combined || ck.CapitalZone >= 0)) anyOpenedC = true;
                if (sim != null) for (int r = 0; r < 3; r++) { RegionState rr = sim.GetRegion((cont * 3 + k) * 3 + r); if (rr != null && rr.Opened) anyOpenedC = true; }
            }
            StrategicModels.CoalitionTable(mb, 0.0, 104.0, 16.0, contCombined, anyOpenedC);

            const double s = 0.52, py = 2.0, ph = 15.0, top = py + ph;
            Color soilDk = Hex(0x4E4030), soilMid = Hex(0x8A7A64);
            for (int k = 0; k < 3; k++)
            {
                int cid = cont * 3 + k;
                CountryState co = st != null && st.Countries.Count > cid ? st.Countries[cid] : null;
                double bx = nxK[k], by = nyK[k];
                bool comb = co != null && co.Combined;
                int regsComb = 0; bool anyOpen = false; bool anyHub = false;
                for (int r = 0; r < 3; r++)
                {
                    RegionState rs = sim != null ? sim.GetRegion(cid * 3 + r) : null;
                    if (rs != null) { if (rs.Combined) regsComb++; if (rs.Opened) anyOpen = true; if (rs.HubZone >= 0) anyHub = true; }
                }
                Color pt = comb ? Hex(0x22382A) : (anyOpen ? Hex(0x213039) : Hex(0x222723));
                Color ps = Mul(pt, 0.55f);
                Color rim = comb ? Hex(0xE3B94E) : (anyOpen ? Hex(0x5FC6D6) : Hex(0x6E7868));
                Box(mb, bx, by, 654.0, 594.0, 0.4, 2.2, soilDk, soilMid);
                mb.Box((float)bx, (float)py, (float)by, 640f, 580f, (float)ph, ps, pt, ps);
                Color inset = Mix(pt, Hex(0xE6EFE6), 0.05f);
                Box(mb, bx, by, 604.0, 544.0, top, 0.8, inset, inset);
                Frame(mb, bx, by, 640.0, 8.0, top, 2.8, rim);
                Frame(mb, bx, by, 580.0, 4.0, top, 1.2, Mul(rim, 0.7f));

                // country's national board in miniature: 3 region sub-plates (380 * 0.52 = 197.6) at the national node layout
                for (int r = 0; r < 3; r++)
                {
                    int rid = cid * 3 + r;
                    RegionState rs = sim != null ? sim.GetRegion(rid) : null;
                    bool rcomb = rs != null && rs.Combined, ropen = rs != null && rs.Opened;
                    double zx = bx + CameraMath.NationalNodeX[r] * s, zy = by + CameraMath.NationalNodeY[r] * s;
                    Color rt = rcomb ? Hex(0x3C6C4C) : (ropen ? Hex(0x345A6E) : Hex(0x2E342D));
                    Color rsd = Mul(rt, 0.58f);
                    double sw = 380.0 * s;
                    mb.Box((float)zx, (float)(top + 0.8), (float)zy, (float)sw, (float)sw, 3.8f, rsd, rt, rsd);
                    Frame(mb, zx, zy, sw, 3.4, top + 4.6, 1.5, rcomb ? Hex(0xE3B94E) : StateRim(ropen ? "Active" : "Locked"));
                    double subTop = top + 4.6 + 0.7;
                    // 5 zone pips along the sub-plate south edge (local-control breakdown under the region marker)
                    for (int z = 0; z < 5; z++)
                    {
                        ZoneState zn = sim != null ? sim.GetZone(Ids.ZoneIdOfRegionSlot(rid, z)) : null;
                        string zs = zn != null ? zn.State : "Locked";
                        Color pc = StateRim(zs);
                        double pxp = zx - 32.0 + z * 16.0;
                        Cube(mb, pxp, zy - 80.0, 10.0, 8.0, 4.0, top + 4.8, Mul(pc, 0.65f), pc);
                    }
                    // miniature settlement of the region's main (zone 0) city
                    ZoneState z0 = sim != null ? sim.GetZone(Ids.ZoneIdOfRegionSlot(rid, 0)) : null;
                    if (z0 != null)
                        StrategicModels.Settlement(mb, zx, zy + 4.0, subTop, 31.0, z0.Kind, z0.State, z0.Biome, z0.PopInit, rid * 17 + 9);
                    // regional hub miniature
                    if (rs != null && rs.HubZone >= 0)
                        StrategicModels.MiniBuilding(mb, zx - 68.0, zy - 64.0, subTop, 0.5f, 6.6f, "hub", 2.55f, Hex(0xF2B84B), 0.5f);
                    // region citadel totem at NW corner of the sub-plate
                    StrategicModels.RegionMarker(mb, zx - 70.0, zy + 70.0, subTop, rcomb ? "combined" : (ropen ? "opened" : "locked"), 17.5, rcomb);
                    // national capital crown pin if the country's capital zone sits in this region
                    if (co != null && co.CapitalZone >= 0 && Ids.RegionOfZone(co.CapitalZone) == rid)
                        StrategicModels.CrownPin(mb, zx + 68.0, zy + 68.0, subTop, 19.0, comb, Hex(0xFFE3A0));
                }

                // country command dais at the plate centre: natcap model when combined, hub while regions combine
                mb.Cyl((float)bx, (float)(top + 0.8), (float)by, 50f, 43f, 3.2f, 8, Hex(0x2A3530), Hex(0x3A4A42), false, (float)(Math.PI / 8.0));
                StrategicModels.GroundRing(mb, bx, by, top + 4.2, 37.0, 43.0, comb ? Hex(0xE3B94E) : Hex(0x5FC6D6));
                if (comb)
                {
                    StrategicModels.MiniBuilding(mb, bx, by, top + 4.0, 0.0f, 13.5f, "natcap", 3.45f, Hex(0xF2B84B), 0.55f);
                    StrategicModels.GroundRing(mb, bx, by, top + 4.4, 47.0, 53.0, Hex(0x4FCB74));
                }
                else if (regsComb > 0 || anyHub)
                {
                    StrategicModels.MiniBuilding(mb, bx, by, top + 4.0, 0.0f, 13.0f, "hub", 2.55f, Hex(0xF2B84B), 0.5f);
                }
                else
                {
                    StrategicModels.RegionMarker(mb, bx, by, top + 4.0, anyOpen ? "opened" : "locked", 23.0, false);
                }

                // cyber pip at the NW corner
                Color cyb = (co != null && co.Attack != null) ? Hex(0xE5604A) : (co != null && co.CyberThreat >= 45.0 ? Hex(0xF2B84B) : Hex(0x5FC6D6));
                Beacon(mb, bx - 292.0, by + 258.0, top + 0.8, 9.5, 10.0, Mul(cyb, 0.55f), cyb);
                // blockade anchor at the SE corner
                if (BlockadeOn(sim, cid)) StrategicModels.Anchor(mb, bx + 284.0, by - 240.0, top + 1.0, 18.0);
            }
        }

        // ================================================================ GLOBAL board (tier 4)
        const double GlobeBaseY = 22.0, GlobePolar = 118.0;

        static double SurfaceY(double r)
        {
            double k = r / CameraMath.GlobeRadius;
            if (k >= 1.0) return GlobeBaseY;
            if (k <= 0.0) return GlobeBaseY + GlobePolar;
            return GlobeBaseY + GlobePolar * Math.Sqrt(1.0 - k * k);
        }

        static void SurfaceArc(MeshBuilder mb, double ax, double ay, double width, double yOff, Color col)
        {
            double dist = Math.Sqrt(ax * ax + ay * ay);
            if (dist < 1e-6) return;
            double ux = ax / dist, uy = ay / dist;
            float nx = (float)(-uy * width * 0.5), ny = (float)(ux * width * 0.5);
            const int segs = 14;
            for (int i = 0; i < segs; i++)
            {
                double t0 = 0.22 + 0.78 * i / segs, t1 = 0.22 + 0.78 * (i + 1) / segs;
                double d0 = dist * t0, d1 = dist * t1;
                double x0 = ux * d0, y0 = uy * d0, x1 = ux * d1, y1 = uy * d1;
                double h0 = SurfaceY(d0) + yOff, h1 = SurfaceY(d1) + yOff;
                Vector3 a = Q(x0 - nx, h0, y0 - ny), b = Q(x0 + nx, h0, y0 + ny), c = Q(x1 + nx, h1, y1 + ny), d = Q(x1 - nx, h1, y1 - ny);
                Vector3 away = Q((x0 + x1) * 0.5, Math.Min(h0, h1) - 30.0, (y0 + y1) * 0.5);
                mb.RawFace(a, b, c, d, away, col);
            }
        }

        /// <summary>R15: crimson/amber attack arcs converging on the targeted continent medallion(s) with travelling pulse markers.</summary>
        static void AttackArcs(MeshBuilder mb, GlobalAttack a, bool pending)
        {
            if (a == null) return;
            int[] targets;
            if (a.Kind == "multi_theatre" && a.ExtraContinents != null && a.ExtraContinents.Length > 0) targets = a.ExtraContinents;
            else { int c = a.Continent; if (c < 0 || c > 2) c = Mathf.Abs(a.Id) % 3; targets = new int[] { c }; }
            Color col = pending ? Hex(0xF2B84B) : Hex(0xE5604A);
            Color col2 = pending ? Hex(0xE5604A) : Hex(0xFF8A70);
            for (int ti = 0; ti < targets.Length; ti++)
            {
                int c = targets[ti]; if (c < 0 || c > 2) continue;
                double tx = CameraMath.GlobeNodeX[c], ty = CameraMath.GlobeNodeY[c];
                double dist = Math.Sqrt(tx * tx + ty * ty); if (dist < 1e-6) continue;
                double ux = tx / dist, uy = ty / dist, px = -uy, py = ux;
                double lat = 20.0 + ti * 24.0;
                for (int side = -1; side <= 1; side += 2)
                {
                    double ox = px * lat * side, oy = py * lat * side;
                    double ax = ox + ux * (dist * 0.92), ay = oy + uy * (dist * 0.92);
                    SurfaceArc(mb, ax, ay, pending ? 7.0 : 11.0, 13.0, side < 0 ? col : col2);
                }
                double rr = dist * (pending ? 0.52 : 0.7);
                double byy = SurfaceY(rr) + 17.0;
                Beacon(mb, ux * rr, uy * rr, byy, pending ? 6.5 : 8.5, pending ? 8.0 : 11.0, Mul(col, 0.6f), col);
            }
        }

        static void BuildGlobal(MeshBuilder mb, RecoverySim sim)
        {
            CampaignState st = sim != null ? sim.State : null;
            GlobeState g = st != null ? st.Globe : null;
            const double R = CameraMath.GlobeRadius;
            const int segs = 24, bands = 8;

            // ---- low-poly ellipsoid disc: equatorial radius 850, polar 118, 8 latitude bands x 24 longitude segments
            for (int b = 0; b < bands; b++)
            {
                double lat0 = -Math.PI / 2.0 + Math.PI * b / bands, lat1 = -Math.PI / 2.0 + Math.PI * (b + 1) / bands;
                double cl0 = Math.Cos(lat0), sl0 = Math.Sin(lat0), cl1 = Math.Cos(lat1), sl1 = Math.Sin(lat1);
                double midLat = (lat0 + lat1) * 0.5;
                float tt = (float)(midLat / (Math.PI / 2.0));                    // -1 south .. +1 north
                Color col = Mix(Hex(0x1E3944), Hex(0x2F5A64), 0.55f - 0.35f * Mathf.Abs(tt));
                if (b == 0 || b == bands - 1) col = Hex(0x4E666A);              // pale polar caps
                else if ((b & 1) == 0) col = Mul(col, 0.90f);
                for (int i = 0; i < segs; i++)
                {
                    double a0 = Math.PI * 2.0 * i / segs, a1 = Math.PI * 2.0 * (i + 1) / segs;
                    Vector3 p00 = Q(Math.Cos(a0) * cl0 * R, GlobeBaseY + sl0 * GlobePolar, Math.Sin(a0) * cl0 * R);
                    Vector3 p10 = Q(Math.Cos(a1) * cl0 * R, GlobeBaseY + sl0 * GlobePolar, Math.Sin(a1) * cl0 * R);
                    Vector3 p11 = Q(Math.Cos(a1) * cl1 * R, GlobeBaseY + sl1 * GlobePolar, Math.Sin(a1) * cl1 * R);
                    Vector3 p01 = Q(Math.Cos(a0) * cl1 * R, GlobeBaseY + sl1 * GlobePolar, Math.Sin(a0) * cl1 * R);
                    Color cc = ((i + b) & 1) == 0 ? col : Mul(col, 0.95f);
                    mb.RawFace(p00, p10, p11, p01, Q(0.0, GlobeBaseY, 0.0), cc);
                }
            }

            // ---- escalation ring on the rim (amber -> crimson with escalation) + 3 cyan deterrence shield arcs outside it
            double esc = g != null ? g.Escalation : 8.0;
            Color escCol = Mix(Hex(0xF2B84B), Hex(0xE5604A), (float)Math.Min(1.0, Math.Max(0.0, (esc - 35.0) / 55.0)));
            List<Vector2> rim = new List<Vector2>(49);
            ArcPts(rim, 0.0, 0.0, R + 8.0, 0.0, 360.0, 48);
            Ribbon(mb, rim, 18.0, 4.0, 12.0, escCol);
            for (int i = 0; i < 3; i++)
            {
                List<Vector2> sa = new List<Vector2>(11);
                ArcPts(sa, 0.0, 0.0, R + 52.0, 20.0 + i * 120.0, 100.0 + i * 120.0, 10);
                Ribbon(mb, sa, 20.0, 2.0, 7.0, Hex(0x3E8C9A));
            }

            // ---- three continent medallions at the GDD 10.1 globe nodes
            double[] gx = CameraMath.GlobeNodeX, gy = CameraMath.GlobeNodeY;
            for (int c = 0; c < 3; c++)
            {
                double bx = gx[c], by = gy[c];
                ContinentState cs = st != null && st.Continents.Count > c ? st.Continents[c] : null;
                bool comb = cs != null && cs.Combined;
                int ccomb = 0;
                for (int k = 0; k < 3; k++) { CountryState co = st != null && st.Countries.Count > c * 3 + k ? st.Countries[c * 3 + k] : null; if (co != null && co.Combined) ccomb++; }
                bool opened = ccomb > 0 || c == 0;
                Color mt = comb ? Hex(0x2C5238) : (opened ? Hex(0x24404C) : Hex(0x232B28));
                Color rimC = comb ? Hex(0xE3B94E) : (ccomb > 0 ? Hex(0x5FC6D6) : Hex(0x6E7868));
                double my = 88.0;
                mb.Cyl((float)bx, (float)my, (float)by, 176f, 168f, 20f, 8, Mul(mt, 0.55f), mt, true, (float)(Math.PI / 8.0));
                for (int i = 0; i < 8; i++)
                {
                    double a = (i + 0.5) * Math.PI / 4.0;
                    mb.Cyl((float)(bx + Math.Cos(a) * 165.0), (float)(my + 20.0), (float)(by + Math.Sin(a) * 165.0), 15f, 15f, 4.0f, 4, rimC, rimC, false, 0.0f);
                }
                // continent relief (river, snow-capped mountains, forest clusters around the rim)
                StrategicModels.MedallionRelief(mb, bx, by, my + 20.2, 176.0, c * 31 + 7);
                // country markers: controlled (Recovery citadel, 40) / non-controlled (neutral outpost, 34) / enemy (Directorate fortress, 38)
                double[] px = { 0.0, 80.0, -80.0 }, pyy = { 88.0, -54.0, -54.0 };
                int[] msc = { 34, 40, 38 };
                for (int k = 0; k < 3; k++)
                {
                    int cid = c * 3 + k;
                    CountryState co = st != null && st.Countries.Count > cid ? st.Countries[cid] : null;
                    int status = co != null && co.Combined ? 1 : (co != null && co.DirectorateAligned ? 2 : 0);
                    StrategicModels.CountryMarker(mb, bx + px[k], by + pyy[k], my + 20.2, msc[status], status, c * 19 + k * 7 + 3);
                }
                if (comb) Beacon(mb, bx, by + 150.0, my + 20.2, 11.0, 12.0, Hex(0xE3B94E), Hex(0xFFE3A0));
                if (AttackOnContinent(sim, c)) Beacon(mb, bx + 122.0, by - 112.0, my + 20.2, 10.0, 10.0, Hex(0xB8443A), Hex(0xE5604A));
                // relay arc from the medallion to the Global Reserve vault at the centre
                SurfaceArc(mb, bx, by, 11.0, 6.0, Mix(Hex(0x6C7C66), Hex(0xE3B94E), comb ? 0.55f : 0.12f));
            }

            // ---- R15 global attack arcs: pending (amber/crimson) and active (crimson) attack arcs converge on target medallions
            if (g != null)
            {
                if (g.Pending != null) AttackArcs(mb, g.Pending, true);
                if (g.Active != null) for (int i = 0; i < g.Active.Count; i++) { GlobalAttack ga = g.Active[i]; if (ga != null && ga.Phase != "done") AttackArcs(mb, ga, false); }
            }

            // ---- Global Reserve vault at the globe centre (top of the ellipsoid)
            double vy = GlobeBaseY + GlobePolar;
            mb.Cyl(0f, (float)vy, 0f, 96f, 88f, 13f, 8, Hex(0x2E3A36), Hex(0x3E4E48), true, (float)(Math.PI / 8.0));
            mb.Cyl(0f, (float)(vy + 13.0), 0f, 66f, 56f, 15f, 8, Hex(0x3E4E48), Hex(0x54655E), false, (float)(Math.PI / 8.0));
            mb.Cone(0f, (float)(vy + 28.0), 0f, 36f, 34f, 6, Hex(0xE3B94E));
            for (int i = 0; i < 3; i++)
            {
                double a = i * Math.PI * 2.0 / 3.0 + 0.5;
                double bxr = Math.Cos(a) * 56.0, byr = Math.Sin(a) * 56.0;
                Cube(mb, bxr, byr, 22.0, 13.0, 9.0, vy + 13.4, Hex(0xC9953C), Hex(0xF2C860));
            }
            // reserve level pips ring on the vault base (8 keys)
            double resTot = 0.0;
            if (g != null && g.Reserve != null) for (int k = 0; k < 8; k++) resTot += g.Reserve[k];
            int lit = (int)Math.Min(8.0, resTot / 40.0);
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI * 2.0 / 8.0 + Math.PI / 8.0;
                Color pc = k < lit ? Hex(0xF2C860) : Hex(0x39423E);
                Cube(mb, Math.Cos(a) * 104.0, Math.Sin(a) * 104.0, 14.0, 14.0, 7.0, vy - 1.0, Mul(pc, 0.6f), pc);
            }

            // ---- attack markers on the rim while global attacks are pending / active; WMD pending marker at the vault
            int atk = (g != null && g.Pending != null ? 1 : 0) + (g != null && g.Active != null ? g.Active.Count : 0);
            for (int i = 0; i < atk && i < 6; i++)
            {
                double a = (30.0 + i * 60.0) * Math.PI / 180.0;
                Beacon(mb, Math.Cos(a) * (R + 10.0), Math.Sin(a) * (R + 10.0), 16.0, 14.0, 12.0, Hex(0xB8443A), Hex(0xE5604A));
            }
            if (g != null && g.WmdPending) Beacon(mb, 0.0, -120.0, vy + 12.0, 12.0, 12.0, Hex(0xB8443A), Hex(0xFF7A5C));
        }
    }
}

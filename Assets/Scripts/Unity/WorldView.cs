using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using RecoveryTide.Core;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// One entity the WorldView should draw (R8 Sim sync fills these from RecoverySim state / HUD selection;
    /// R7 showcase fills a deterministic demo set). Positions are tile-space, X east, Y south.
    /// </summary>
    public class EntityView
    {
        public string Id = "";        // unique key (e.g. "b_1", "u_3", "r_7", "s_2", "k_0")
        public int Kind;              // 0 building, 1 unit, 2 raider, 3 standard site (poi), 4 key site, 5 cache stack
        public string Model = "";     // building type | unit kind | raider kind | site kind | key kind
        public double X, Y;           // tile centre
        public float RotDeg;          // tile-space yaw (0 = model front faces south / +y)
        public int State;             // building: 0 built, 1 scaffold, 2 destroyed | site: 0 fresh, 1 recovered | key: 0 derelict, 1 recovered, 2 restored
        public float Progress = 1f;   // scaffold progress 0..1
        public float HpFrac = -1f;    // < 0 hides the HP bar
        public bool Selected;         // selection ring (+ always-on HP bar)
        public bool Carrying;         // raider loot bundle marker (amber)
        public bool Lod;              // far-LOD proxy model
        public bool Ghost;            // R8a2: build-mode placement overlay (2x2 footprint frame centred on X,Y; no model mesh)
        public bool GhostValid;       // R8a2: true = legal placement (green), false = blocked (red)
    }

    /// <summary>
    /// Local zone diorama (GDD 13 / TECH_SPEC 5.3): painted ground texture (WorldPainter, 12 px/tile ->
    /// 1152x1152 RGBA32) on a displaced 97x97 mesh with RecoveryTide/LitTexture; stratified plinth +
    /// pedestal; batched VertexLit detail mesh (trees, props, urban massing, gate markers); ground overlay
    /// mesh (road ribbons, fields, river/lake water surfaces); per-entity GameObjects for buildings,
    /// scaffolds, units, raiders, POI sites, key sites and caches via SyncEntities().
    /// World mapping: tile (x, y) -> world (x, height, -y); texture row 0 = north (tile y = 0).
    /// </summary>
    public class WorldView : MonoBehaviour
    {
        public const int Size = 96;
        public const int PxPerTile = 12;

        [Header("Diorama tuning")]
        public float elevationScale = 1.0f;
        public float waterElevation = 0.10f;
        public float plinthBottom = -1.45f;
        public float pedestalDepth = 0.24f;
        public float pedestalMargin = 0.55f;
        public bool softenGround = true;

        public WorldData World { get; private set; }
        public ZoneLayout Layout { get { return World != null ? World.Layout : null; } }
        public bool IsBuilt { get; private set; }
        public bool Night { get; private set; }
        public float WaterY { get; private set; }

        public int TreeCount { get; private set; }
        public int PropCount { get; private set; }
        public int MassingCount { get; private set; }
        public int SiteCount { get; private set; }
        public int KeySiteCount { get; private set; }
        public int GroundTris { get; private set; }
        public int DetailTris { get; private set; }
        public int OverlayTris { get; private set; }
        public int ShowcaseBuildings { get; private set; }
        public int ShowcaseUnits { get; private set; }
        public int ShowcaseRaiders { get; private set; }
        public int EntityCount { get { return slots.Count; } }

        public Transform GroundRoot { get { return groundRoot; } }
        public Transform DetailsRoot { get { return detailsRoot; } }
        public Transform OverlayRoot { get { return overlayRoot; } }
        public Transform EntityRoot { get { return entityRoot; } }

        // ---- runtime objects
        Transform groundRoot, detailsRoot, overlayRoot, entityRoot;
        Texture2D groundTex;
        Material groundMat, detailMat;
        Mesh groundMesh, detailsMesh, overlayMesh;
        float[] gridH;                 // 97x97 displaced heights (already scaled)
        int[] palette;                 // biome palette 0xRRGGBB [Land, Green, Road, Urban, Water]
        int biomeIndex;

        // ---- entity slots
        class EntitySlot
        {
            public GameObject root;
            public MeshFilter mainMf;
            public MeshRenderer mainMr;
            public MeshFilter ovMf;
            public MeshRenderer ovMr;
            public Mesh mainMesh, ovMesh;
            public string mainSig = "", ovSig = "";
            public int lastKind = -1;
        }
        readonly Dictionary<string, EntitySlot> slots = new Dictionary<string, EntitySlot>();

        // ---- R17 combat FX: transient tracers, muzzle flashes and impact sparks (runtime mesh rebuilt while shots are alive)
        public class TracerFx { public float X0, Y0, H0, X1, Y1, H1, Age, Life, Width; public Color Col; public int Kind; }
        readonly List<TracerFx> tracers = new List<TracerFx>();
        Mesh fxMesh; GameObject fxGo; MeshFilter fxMf; MeshRenderer fxMr;
        public bool fxPaused;
        public int ActiveTracers { get { return tracers.Count; } }
        public int TracersSpawned { get; private set; }

        // ================================================================ height field
        /// <summary>Bilinear displaced ground height at tile coordinates (clamped to the board).</summary>
        public float GroundHeight(double tx, double ty)
        {
            if (gridH == null) return 0f;
            if (tx < 0.0) tx = 0.0; else if (tx > Size) tx = Size;
            if (ty < 0.0) ty = 0.0; else if (ty > Size) ty = Size;
            int gx = (int)tx, gy = (int)ty;
            if (gx >= Size) gx = Size - 1;
            if (gy >= Size) gy = Size - 1;
            float fx = (float)(tx - gx), fy = (float)(ty - gy);
            int i = gy * (Size + 1) + gx;
            float h00 = gridH[i], h10 = gridH[i + 1], h01 = gridH[i + Size + 1], h11 = gridH[i + Size + 2];
            float a = h00 + (h10 - h00) * fx, b = h01 + (h11 - h01) * fx;
            return a + (b - a) * fy;
        }

        void ComputeHeights(WorldData w)
        {
            int N = Size;
            float[] th = new float[N * N], tmp = new float[N * N];
            float[] elev = w.Elevation;
            byte[] terrain = w.Terrain;
            for (int i = 0; i < N * N; i++)
            {
                bool water = terrain != null && terrain[i] == (byte)TerrainKind.Water;
                th[i] = water ? waterElevation : (elev != null ? elev[i] : 0.25f);
            }
            // three 3x3 smoothing passes with water tiles pinned to the water bed level -> banks slope into the river
            for (int pass = 0; pass < 3; pass++)
            {
                for (int y = 0; y < N; y++)
                {
                    for (int x = 0; x < N; x++)
                    {
                        float sum = 0f; int cnt = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int yy = y + dy; if (yy < 0) yy = 0; else if (yy >= N) yy = N - 1;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx; if (xx < 0) xx = 0; else if (xx >= N) xx = N - 1;
                                sum += th[yy * N + xx]; cnt++;
                            }
                        }
                        tmp[y * N + x] = sum / cnt;
                    }
                }
                for (int i = 0; i < N * N; i++)
                {
                    bool water = terrain != null && terrain[i] == (byte)TerrainKind.Water;
                    th[i] = water ? waterElevation : tmp[i];
                }
            }
            // 97x97 vertex grid: average of the surrounding tile heights
            gridH = new float[(N + 1) * (N + 1)];
            for (int gy = 0; gy <= N; gy++)
            {
                for (int gx = 0; gx <= N; gx++)
                {
                    float sum = 0f; int cnt = 0;
                    for (int dy = -1; dy <= 0; dy++)
                    {
                        int yy = gy + dy; if (yy < 0 || yy >= N) continue;
                        for (int dx = -1; dx <= 0; dx++)
                        {
                            int xx = gx + dx; if (xx < 0 || xx >= N) continue;
                            sum += th[yy * N + xx]; cnt++;
                        }
                    }
                    gridH[gy * (N + 1) + gx] = cnt > 0 ? sum / cnt : 0.25f;
                }
            }
            // one light blur pass on the grid, then scale
            float[] g2 = new float[gridH.Length];
            for (int gy = 0; gy <= N; gy++)
            {
                for (int gx = 0; gx <= N; gx++)
                {
                    float sum = 0f; int cnt = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int yy = gy + dy; if (yy < 0 || yy > N) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = gx + dx; if (xx < 0 || xx > N) continue;
                            sum += gridH[yy * (N + 1) + xx]; cnt++;
                        }
                    }
                    g2[gy * (N + 1) + gx] = (sum / cnt) * elevationScale;
                }
            }
            gridH = g2;
            WaterY = waterElevation * elevationScale + 0.16f;
        }

        // ================================================================ build entry
        /// <summary>Builds the whole local zone diorama from world data (ground, plinth, details, overlay, sites).</summary>
        public void Build(WorldData world, bool night)
        {
            ClearAll();
            World = world;
            Night = night;
            ZoneLayout L = world.Layout;
            palette = WorldPainter.PaletteFor(L != null ? L.Biome : "temperate");
            biomeIndex = L == null ? 1 : (L.Biome == "cold_temperate" ? 0 : (L.Biome == "arid" ? 2 : (L.Biome == "tropical" ? 3 : 1)));
            ComputeHeights(world);

            groundRoot = new GameObject("Ground").transform; groundRoot.SetParent(transform, false);
            detailsRoot = new GameObject("Details").transform; detailsRoot.SetParent(transform, false);
            overlayRoot = new GameObject("Overlay").transform; overlayRoot.SetParent(transform, false);
            entityRoot = new GameObject("Entities").transform; entityRoot.SetParent(transform, false);

            detailMat = WorldModels.CreateVertexMaterial();
            BuildGround(world);
            BuildDetails(world);
            BuildOverlay(world);
            IsBuilt = true;
        }

        void BuildGround(WorldData w)
        {
            int tw = Size * PxPerTile, th = Size * PxPerTile;
            byte[] rgba = WorldPainter.Paint(w, PxPerTile, Night, false);
            if (softenGround) Soften(rgba, tw, th);
            if (groundTex == null)
            {
                // no mip chain: LoadRawTextureData supplies mip 0 only (TECH_SPEC 5.3: Texture2D(1152,1152,RGBA32,false,false))
                groundTex = new Texture2D(tw, th, TextureFormat.RGBA32, false, false);
                groundTex.name = "RT_GroundTexture";
            }
            groundTex.wrapMode = TextureWrapMode.Clamp;
            groundTex.filterMode = FilterMode.Bilinear;
            groundTex.anisoLevel = 8;
            groundTex.LoadRawTextureData(rgba);
            groundTex.Apply(false, false);

            int nx = Size + 1, ny = Size + 1;
            Vector3[] verts = new Vector3[nx * ny];
            Vector3[] norms = new Vector3[nx * ny];
            Vector2[] uvs = new Vector2[nx * ny];
            for (int gy = 0; gy < ny; gy++)
            {
                for (int gx = 0; gx < nx; gx++)
                {
                    int vi = gy * nx + gx;
                    float h = gridH[vi];
                    int xm = gx > 0 ? gx - 1 : 0, xp = gx < Size ? gx + 1 : Size;
                    int ym = gy > 0 ? gy - 1 : 0, yp = gy < Size ? gy + 1 : Size;
                    float dhdx = (gridH[gy * nx + xp] - gridH[gy * nx + xm]) / Mathf.Max(1, xp - xm);
                    float dhdy = (gridH[yp * nx + gx] - gridH[ym * nx + gx]) / Mathf.Max(1, yp - ym);
                    Vector3 n = new Vector3(-dhdx, 1f, dhdy); n.Normalize();
                    verts[vi] = new Vector3(gx, h, -gy);
                    norms[vi] = n;
                    uvs[vi] = new Vector2(gx / (float)Size, gy / (float)Size);
                }
            }
            int[] tris = new int[Size * Size * 6];
            int ti = 0;
            for (int gy = 0; gy < Size; gy++)
            {
                for (int gx = 0; gx < Size; gx++)
                {
                    int i0 = gy * nx + gx, i1 = i0 + 1, i3 = i0 + nx, i2 = i0 + nx + 1;
                    tris[ti++] = i0; tris[ti++] = i1; tris[ti++] = i2;
                    tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i3;
                }
            }
            groundMesh = new Mesh();
            groundMesh.name = "RT_GroundMesh";
            groundMesh.indexFormat = IndexFormat.UInt32;
            groundMesh.vertices = verts;
            groundMesh.normals = norms;
            groundMesh.uv = uvs;
            groundMesh.triangles = tris;
            groundMesh.RecalculateBounds();
            GroundTris = tris.Length / 3;

            groundMat = WorldModels.CreateGroundMaterial(groundTex);
            if (groundMat == null) groundMat = WorldModels.CreateVertexMaterial();
            GameObject go = WorldModels.MakeMeshObject("GroundSurface", groundMesh, groundMat, groundRoot, false, true);
            go.transform.localPosition = Vector3.zero;
        }

        /// <summary>Separable 3-tap blur so the tile-level painter output reads softer under the road/water overlay.</summary>
        static void Soften(byte[] rgba, int W, int H)
        {
            byte[] tmp = new byte[rgba.Length];
            for (int y = 0; y < H; y++)
            {
                int row = y * W * 4;
                for (int x = 0; x < W; x++)
                {
                    int xm = x > 0 ? x - 1 : 0, xp = x < W - 1 ? x + 1 : W - 1;
                    int o = row + x * 4, om = row + xm * 4, op = row + xp * 4;
                    int r = rgba[om] + 2 * rgba[o] + rgba[op];
                    int g = rgba[om + 1] + 2 * rgba[o + 1] + rgba[op + 1];
                    int b = rgba[om + 2] + 2 * rgba[o + 2] + rgba[op + 2];
                    tmp[o] = (byte)(r >> 2); tmp[o + 1] = (byte)(g >> 2); tmp[o + 2] = (byte)(b >> 2); tmp[o + 3] = 255;
                }
            }
            for (int y = 0; y < H; y++)
            {
                int ym = y > 0 ? y - 1 : 0, yp = y < H - 1 ? y + 1 : H - 1;
                for (int x = 0; x < W; x++)
                {
                    int o = (y * W + x) * 4, om = (ym * W + x) * 4, op = (yp * W + x) * 4;
                    int r = tmp[om] + 2 * tmp[o] + tmp[op];
                    int g = tmp[om + 1] + 2 * tmp[o + 1] + tmp[op + 1];
                    int b = tmp[om + 2] + 2 * tmp[o + 2] + tmp[op + 2];
                    rgba[o] = (byte)(r >> 2); rgba[o + 1] = (byte)(g >> 2); rgba[o + 2] = (byte)(b >> 2); rgba[o + 3] = 255;
                }
            }
        }

        // ================================================================ static detail mesh (plinth, trees, props, massing, gates)
        void BuildDetails(WorldData w)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Reset();
            AddPlinth(mb);
            TreeCount = 0; PropCount = 0; MassingCount = 0;

            if (w.Trees != null)
            {
                for (int i = 0; i < w.Trees.Count; i++)
                {
                    TreeInst t = w.Trees[i];
                    if (t == null) continue;
                    if (t.X < 0.6 || t.Y < 0.6 || t.X > Size - 0.6 || t.Y > Size - 0.6) continue;
                    int tx = (int)t.X, ty = (int)t.Y;
                    if (tx < 0 || ty < 0 || tx >= Size || ty >= Size) continue;
                    if (w.Terrain != null && w.Terrain[ty * Size + tx] == (byte)TerrainKind.Water) continue;
                    float rnd = Hash01(i, w.ZoneSeed ^ 0x51F3);
                    WorldModels.AddTree(mb, t.Kind, (float)t.X, (float)t.Y, GroundHeight(t.X, t.Y), (float)t.Scale, rnd, biomeIndex);
                    TreeCount++;
                }
            }
            if (w.Props != null)
            {
                for (int i = 0; i < w.Props.Count; i++)
                {
                    PropInst p = w.Props[i];
                    if (p == null) continue;
                    if (p.X < 0.6 || p.Y < 0.6 || p.X > Size - 0.6 || p.Y > Size - 0.6) continue;
                    int tx = (int)p.X, ty = (int)p.Y;
                    if (w.Terrain != null && w.Terrain[ty * Size + tx] == (byte)TerrainKind.Water) continue;
                    float rnd = Hash01(i + 77, w.ZoneSeed ^ 0xA17E);
                    WorldModels.AddProp(mb, p.Kind, (float)p.X, (float)p.Y, GroundHeight(p.X, p.Y), (float)p.Rot, rnd, biomeIndex);
                    PropCount++;
                }
            }
            if (w.Massing != null)
            {
                for (int i = 0; i < w.Massing.Count; i++)
                {
                    MassingInst mi = w.Massing[i];
                    if (mi == null) continue;
                    // MassingInst X,Y = top-left tile + 0.5 (WorldGen.Decorate); 2x2 lot centre = (X+0.5, Y+0.5)
                    float cx = (float)mi.X + 0.5f, cy = (float)mi.Y + 0.5f;
                    if (cx < 0f || cy < 0f || cx > Size || cy > Size) continue;
                    float rnd = Hash01(i + 311, w.ZoneSeed ^ 0x77B3);
                    WorldModels.AddMassing(mb, cx, cy, GroundHeight(cx, cy), (float)mi.W, (float)mi.D, (float)mi.H, (float)mi.Rot, mi.Kind, rnd, biomeIndex);
                    MassingCount++;
                }
            }
            // gate markers (N, E, S, W)
            ZoneLayout L = w.Layout;
            if (L != null && L.GateX != null)
            {
                for (int g = 0; g < 4 && g < L.GateX.Length; g++)
                {
                    float gx = L.GateX[g] + 0.5f, gy = L.GateY[g] + 0.5f;
                    if (gx < 2f || gy < 2f || gx > Size - 2f || gy > Size - 2f) continue;
                    WorldModels.AddGate(mb, g, gx, gy, GroundHeight(gx, gy));
                }
            }
            // R15: 3D crop rows over the painted field parcels
            if (w.Fields != null)
            {
                for (int i = 0; i < w.Fields.Count; i++)
                {
                    FieldParcel fp = w.Fields[i];
                    if (fp == null) continue;
                    WorldModels.AddField(mb, fp.Crop, fp.X, fp.Y, GroundHeight(fp.X, fp.Y), fp.W, fp.H, fp.Rot, i * 31 + (w.ZoneSeed & 255));
                }
            }
            // R15: 3D bridge railings, posts and piers over the flat bridge deck ribbons
            AddBridgeDetails(mb, w);
            DetailTris = mb.TriCount;
            detailsMesh = mb.ToMesh("RT_DetailsMesh");
            WorldModels.MakeMeshObject("DetailsMesh", detailsMesh, detailMat, detailsRoot, true, true);
        }

        /// <summary>R15: adds outer-edge bridge railings (posts + top rail), bridge-end kerbs and mid-span piers along kind-4 bridge road curves.</summary>
        void AddBridgeDetails(MeshBuilder mb, WorldData w)
        {
            if (w.Roads == null) return;
            Color rail = WorldModels.Hex(0xB7BCC2), post = WorldModels.Hex(0x6E7680), conc = WorldModels.Hex(0x8E8B80), concDk = WorldModels.Hex(0x625F58), steel = WorldModels.Hex(0x8A8F86), warn = WorldModels.Hex(0xE5604A);
            for (int ri = 0; ri < w.Roads.Count; ri++)
            {
                RoadCurve rd = w.Roads[ri];
                if (rd == null || rd.Kind != 4 || rd.X.Count < 2) continue;
                List<PolySample> ps = Resample(rd.X, rd.Y, 0.65, false);
                if (ps.Count < 2) continue;
                PolySample mid = ps[ps.Count / 2];
                double mx = -mid.TY, my = mid.TX;
                bool sideA = !IsRoadAt(w, mid.X + mx * 1.02, mid.Y + my * 1.02);
                bool sideB = !IsRoadAt(w, mid.X - mx * 1.02, mid.Y - my * 1.02);
                for (int side = 0; side < 2; side++)
                {
                    bool outer = side == 0 ? sideA : sideB;
                    if (!outer) continue;
                    float sgn = side == 0 ? 1f : -1f;
                    float prevX = 0f, prevY = 0f, prevZ = 0f; bool hasPrev = false;
                    for (int i = 0; i < ps.Count; i++)
                    {
                        double nx = -ps[i].TY * sgn, ny = ps[i].TX * sgn;
                        double px = ps[i].X + nx * 0.455, py = ps[i].Y + ny * 0.455;
                        float gy = GroundHeight(px, py) + 0.085f;
                        if ((i & 1) == 0 || i == ps.Count - 1)
                        {
                            mb.Box((float)px, gy, (float)py, 0.08f, 0.08f, 0.27f, post, rail);
                            mb.Box((float)px, gy + 0.27f, (float)py, 0.1f, 0.1f, 0.04f, rail, rail);
                            if (hasPrev) mb.Limb(prevX, prevY, prevZ, (float)px, gy + 0.28f, (float)py, 0.028f, 0.028f, 4, rail);
                            prevX = (float)px; prevY = gy + 0.28f; prevZ = (float)py; hasPrev = true;
                        }
                    }
                    // end kerbs / abutment blocks (with a red reflector block at each end)
                    for (int e = 0; e < 2; e++)
                    {
                        PolySample q = e == 0 ? ps[0] : ps[ps.Count - 1];
                        double nx = -q.TY * sgn, ny = q.TX * sgn;
                        double px = q.X + nx * 0.46, py = q.Y + ny * 0.46;
                        float gy = GroundHeight(px, py);
                        mb.Box((float)px, gy + 0.04f, (float)py, 0.2f, 0.2f, 0.14f, conc, concDk);
                        mb.Box((float)px, gy + 0.18f, (float)py, 0.09f, 0.09f, 0.11f, warn, warn);
                    }
                }
                // mid-span piers on interior bridge columns
                if (!sideA && !sideB)
                {
                    PolySample a = ps[ps.Count / 3], b = ps[(ps.Count * 2) / 3];
                    for (int k = 0; k < 2; k++)
                    {
                        PolySample q = k == 0 ? a : b;
                        float gy = GroundHeight(q.X, q.Y);
                        mb.Cyl((float)q.X, gy - 0.04f, (float)q.Y, 0.15f, 0.13f, 0.2f, 6, conc, concDk);
                        mb.Box((float)q.X, gy + 0.06f, (float)q.Y, 0.42f, 0.12f, 0.05f, steel, steel);
                    }
                }
            }
        }

        /// <summary>Layered cut-earth skirt around the 96x96 board + darker tabletop pedestal and bottom plate.</summary>
        void AddPlinth(MeshBuilder mb)
        {
            int N = Size;
            double bottom = plinthBottom;
            Color soil = WorldModels.Hex(0x5E4E3A), sub = WorldModels.Hex(0x94806A), rock = WorldModels.Hex(0x585660), rockD = WorldModels.Hex(0x3C3C46);
            Vector3 axisMid = new Vector3(N * 0.5f, (float)((bottom + 0.4) * 0.5), -N * 0.5f);
            float colH(int gx, int gy) { return gridH[gy * (N + 1) + gx]; }
            for (int side = 0; side < 4; side++)
            {
                int len = N;
                for (int i = 0; i < len; i++)
                {
                    float x0, y0, x1, y1;   // tile coords
                    if (side == 0) { x0 = i; y0 = 0f; x1 = i + 1; y1 = 0f; }
                    else if (side == 1) { x0 = N; y0 = i; x1 = N; y1 = i + 1; }
                    else if (side == 2) { x0 = N - i; y0 = N; x1 = N - i - 1; y1 = N; }
                    else { x0 = 0f; y0 = N - i; x1 = 0f; y1 = N - i - 1; }
                    float h0 = side == 0 ? colH((int)Mathf.Min(x0, N), 0) : (side == 1 ? colH(N, (int)Mathf.Min(y0, N)) : (side == 2 ? colH((int)Mathf.Min(x0, N), N) : colH(0, (int)Mathf.Min(y0, N))));
                    float h1 = side == 0 ? colH((int)Mathf.Min(x1, N), 0) : (side == 1 ? colH(N, (int)Mathf.Min(y1, N)) : (side == 2 ? colH((int)Mathf.Min(x1, N), N) : colH(0, (int)Mathf.Min(y1, N))));
                    float topTh = 0.22f + 0.05f * Mathf.Sin(i * 0.55f + side * 1.7f);
                    float subY = (float)bottom + 0.85f + 0.10f * Mathf.Sin(i * 0.37f + side * 0.9f + 0.6f);
                    float s0 = Mathf.Min(h0 - 0.02f, Mathf.Max(subY + 0.18f, h0 - topTh));
                    float s1 = Mathf.Min(h1 - 0.02f, Mathf.Max(subY + 0.18f, h1 - topTh));
                    float r0 = Mathf.Min(subY, s0 - 0.02f), r1 = Mathf.Min(subY, s1 - 0.02f);
                    float b0 = (float)bottom + 0.42f, b1 = (float)bottom;
                    float shade = 0.93f + 0.09f * (0.5f + 0.5f * Mathf.Sin(i * 0.9f + side * 2.3f));
                    Vector3 p0 = new Vector3(x0, 0f, -y0), p1 = new Vector3(x1, 0f, -y1);
                    AddPlinthBand(mb, p0, p1, h0, h1, s0, s1, soil, shade, axisMid);
                    AddPlinthBand(mb, p0, p1, s0, s1, r0, r1, sub, shade, axisMid);
                    AddPlinthBand(mb, p0, p1, r0, r1, b0, b0, rock, shade, axisMid);
                    AddPlinthBand(mb, p0, p1, b0, b0, b1, b1, rockD, shade, axisMid);
                }
            }
            // tabletop pedestal: lip around the skirt, outer walls, bottom plate
            float m = pedestalMargin, yTop = (float)bottom - 0.01f, yBot = (float)bottom - pedestalDepth;
            Color pedTop = WorldModels.Hex(0x3B4642), pedSide = WorldModels.Hex(0x28302E), pedBot = WorldModels.Hex(0x1C2221);
            float xa = -m, xb = N + m, za = m, zb = -(N + m);
            Vector3 ctr = new Vector3(N * 0.5f, (yTop + yBot) * 0.5f, -N * 0.5f);
            // top lip (four strips between board edge and pedestal edge)
            mb.QuadN(new Vector3(0, yTop, 0), new Vector3(N, yTop, 0), new Vector3(xb, yTop, za), new Vector3(xa, yTop, za), Vector3.up, pedTop);
            mb.QuadN(new Vector3(0, yTop, -N), new Vector3(N, yTop, -N), new Vector3(xb, yTop, zb), new Vector3(xa, yTop, zb), Vector3.up, pedTop);
            mb.QuadN(new Vector3(0, yTop, 0), new Vector3(0, yTop, -N), new Vector3(xa, yTop, zb), new Vector3(xa, yTop, za), Vector3.up, pedTop);
            mb.QuadN(new Vector3(N, yTop, 0), new Vector3(N, yTop, -N), new Vector3(xb, yTop, zb), new Vector3(xb, yTop, za), Vector3.up, pedTop);
            // outer walls (slightly brighter on two faces so the base reads as a solid slab)
            Color sA = WorldModels.Mul(pedSide, 1.25f);
            mb.RawFace(new Vector3(xa, yTop, za), new Vector3(xb, yTop, za), new Vector3(xb, yBot, za), new Vector3(xa, yBot, za), ctr, sA);
            mb.RawFace(new Vector3(xa, yTop, zb), new Vector3(xb, yTop, zb), new Vector3(xb, yBot, zb), new Vector3(xa, yBot, zb), ctr, pedSide);
            mb.RawFace(new Vector3(xa, yTop, za), new Vector3(xa, yTop, zb), new Vector3(xa, yBot, zb), new Vector3(xa, yBot, za), ctr, sA);
            mb.RawFace(new Vector3(xb, yTop, za), new Vector3(xb, yTop, zb), new Vector3(xb, yBot, zb), new Vector3(xb, yBot, za), ctr, pedSide);
            mb.QuadN(new Vector3(xa, yBot, za), new Vector3(xb, yBot, za), new Vector3(xb, yBot, zb), new Vector3(xa, yBot, zb), Vector3.down, pedBot);
        }

        static void AddPlinthBand(MeshBuilder mb, Vector3 p0, Vector3 p1, float t0, float t1, float b0, float b1, Color col, float shade, Vector3 axisMid)
        {
            Vector3 a = new Vector3(p0.x, t0, p0.z), b = new Vector3(p1.x, t1, p1.z), c = new Vector3(p1.x, b1, p1.z), d = new Vector3(p0.x, b0, p0.z);
            mb.RawFace(a, b, c, d, axisMid, WorldModels.Mul(col, shade));
        }

        // ================================================================ overlay mesh (roads, fields, water)
        struct PolySample { public double X, Y, TX, TY, S; }

        static List<PolySample> Resample(List<double> xs, List<double> ys, double step, bool closed)
        {
            List<PolySample> res = new List<PolySample>();
            if (xs == null || ys == null || xs.Count < 2 || ys.Count < 2) return res;
            int n = Mathf.Min(xs.Count, ys.Count);
            int segs = closed ? n : n - 1;
            double[] cum = new double[segs + 1];
            for (int i = 0; i < segs; i++)
            {
                int j = (i + 1) % n;
                double dx = xs[j] - xs[i], dy = ys[j] - ys[i];
                cum[i + 1] = cum[i] + Math.Sqrt(dx * dx + dy * dy);
            }
            double total = cum[segs];
            if (total < 1e-6) return res;
            int count = Mathf.Max(2, (int)Math.Ceiling(total / Math.Max(0.05, step)) + 1);
            int seg = 0;
            for (int k = 0; k < count; k++)
            {
                double s = total * k / (count - 1);
                while (seg < segs - 1 && s > cum[seg + 1]) seg++;
                int j = (seg + 1) % n;
                double dx = xs[j] - xs[seg], dy = ys[j] - ys[seg];
                double len = cum[seg + 1] - cum[seg];
                if (len < 1e-9) continue;
                double t = (s - cum[seg]) / len;
                if (t < 0.0) t = 0.0; else if (t > 1.0) t = 1.0;
                PolySample ps;
                ps.X = xs[seg] + dx * t; ps.Y = ys[seg] + dy * t;
                ps.TX = dx / len; ps.TY = dy / len; ps.S = s;
                res.Add(ps);
            }
            return res;
        }

        // ---- tile-space polygon clipping to the board [0, Size]^2 (ribbons/river/lake/fields never protrude past the plinth)
        struct Pt2 { public double X, Y; }

        static double EdgeDist(Pt2 p, int edge)
        {
            switch (edge)
            {
                case 0: return p.X;            // inside: x >= 0
                case 1: return Size - p.X;     // inside: x <= Size
                case 2: return p.Y;            // inside: y >= 0
                default: return Size - p.Y;    // inside: y <= Size
            }
        }

        static int ClipHalfPlane(Pt2[] src, int n, Pt2[] dst, int edge)
        {
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                Pt2 a = src[i], b = src[(i + 1) % n];
                double da = EdgeDist(a, edge), db = EdgeDist(b, edge);
                bool ina = da >= -1e-9, inb = db >= -1e-9;
                if (ina) dst[m++] = a;
                if (ina != inb)
                {
                    double den = da - db;
                    double t = Math.Abs(den) > 1e-12 ? da / den : 0.0;
                    if (t < 0.0) t = 0.0; else if (t > 1.0) t = 1.0;
                    Pt2 p; p.X = a.X + (b.X - a.X) * t; p.Y = a.Y + (b.Y - a.Y) * t;
                    dst[m++] = p;
                }
            }
            return m;
        }

        /// <summary>Sutherland-Hodgman clip of a convex tile-space polygon (n &lt;= 8) to the board; result returned in bufA.</summary>
        static int ClipToBoard(Pt2[] src, int n, Pt2[] bufA, Pt2[] bufB)
        {
            int m = ClipHalfPlane(src, n, bufA, 0); if (m == 0) return 0;
            m = ClipHalfPlane(bufA, m, bufB, 1); if (m == 0) return 0;
            m = ClipHalfPlane(bufB, m, bufA, 2); if (m == 0) return 0;
            m = ClipHalfPlane(bufA, m, bufB, 3); if (m == 0) return 0;
            for (int i = 0; i < m; i++) bufA[i] = bufB[i];
            return m;
        }

        void EmitFlatPoly(MeshBuilder mb, Pt2[] p, int n, Color col, float lift, float fixedY)
        {
            if (n < 3) return;
            int i0 = mb.verts.Count;
            for (int k = 0; k < n; k++) mb.V(RbPos(p[k].X, p[k].Y, lift, fixedY), Vector3.up, col);
            for (int k = 1; k < n - 1; k++) mb.Tri(i0, i0 + k, i0 + k + 1);
        }

        static bool InBoard(double v) { return v >= 0.0 && v <= Size; }

        static bool IsRoadAt(WorldData w, double tx, double ty)
        {
            if (w == null || w.Terrain == null) return false;
            int ix = (int)Math.Floor(tx), iy = (int)Math.Floor(ty);
            if (ix < 0 || iy < 0 || ix >= Size || iy >= Size) return false;
            return w.Terrain[iy * Size + ix] == (byte)TerrainKind.Road;
        }

        /// <summary>Flat ribbon following the samples: lateral offset (tile units, + = right of travel), half width, colour, lift, fixed Y (&lt;0 = follow ground). Every segment is clipped to the board [0, Size]^2.</summary>
        void AddRibbon(MeshBuilder mb, List<PolySample> ps, double halfW, double lateral, Color col, float lift, float fixedY)
        {
            if (ps == null || ps.Count < 2) return;
            Pt2[] quad = new Pt2[4], a = new Pt2[16], b = new Pt2[16];
            double prevLx = 0.0, prevLy = 0.0, prevRx = 0.0, prevRy = 0.0;
            for (int i = 0; i < ps.Count; i++)
            {
                PolySample p = ps[i];
                double nx = -p.TY, ny = p.TX;
                double cx = p.X + nx * lateral, cy = p.Y + ny * lateral;
                double lx = cx - nx * halfW, ly = cy - ny * halfW, rx = cx + nx * halfW, ry = cy + ny * halfW;
                if (i > 0)
                {
                    int n = 0;
                    if (InBoard(prevLx) && InBoard(prevLy) && InBoard(prevRx) && InBoard(prevRy) && InBoard(lx) && InBoard(ly) && InBoard(rx) && InBoard(ry))
                    {
                        a[0].X = prevLx; a[0].Y = prevLy; a[1].X = prevRx; a[1].Y = prevRy;
                        a[2].X = rx; a[2].Y = ry; a[3].X = lx; a[3].Y = ly;
                        n = 4;
                    }
                    else
                    {
                        quad[0].X = prevLx; quad[0].Y = prevLy; quad[1].X = prevRx; quad[1].Y = prevRy;
                        quad[2].X = rx; quad[2].Y = ry; quad[3].X = lx; quad[3].Y = ly;
                        n = ClipToBoard(quad, 4, a, b);
                    }
                    EmitFlatPoly(mb, a, n, col, lift, fixedY);
                }
                prevLx = lx; prevLy = ly; prevRx = rx; prevRy = ry;
            }
        }

        Vector3 RbPos(double tx, double ty, float lift, float fixedY)
        {
            float y = fixedY >= 0f ? fixedY : GroundHeight(tx, ty) + lift;
            return new Vector3((float)tx, y, (float)-ty);
        }

        void AddDashes(MeshBuilder mb, List<PolySample> ps, double period, double dashLen, double halfW, double lateral, Color col, float lift)
        {
            if (ps == null || ps.Count < 2) return;
            Pt2[] quad = new Pt2[4], a = new Pt2[16], b = new Pt2[16];
            double next = 0.5;
            for (int i = 0; i < ps.Count; i++)
            {
                PolySample p = ps[i];
                if (p.S < next) continue;
                next += period;
                double nx = -p.TY, ny = p.TX;
                double cx = p.X + nx * lateral, cy = p.Y + ny * lateral;
                double ax = cx - p.TX * dashLen * 0.5, ay = cy - p.TY * dashLen * 0.5;
                double bx = cx + p.TX * dashLen * 0.5, by = cy + p.TY * dashLen * 0.5;
                quad[0].X = ax - nx * halfW; quad[0].Y = ay - ny * halfW;
                quad[1].X = ax + nx * halfW; quad[1].Y = ay + ny * halfW;
                quad[2].X = bx + nx * halfW; quad[2].Y = by + ny * halfW;
                quad[3].X = bx - nx * halfW; quad[3].Y = by - ny * halfW;
                int n = ClipToBoard(quad, 4, a, b);
                EmitFlatPoly(mb, a, n, col, lift, -1f);
            }
        }

        /// <summary>Flat lake-fan triangle in tile space, clipped to the board and emitted at a fixed height.</summary>
        void EmitWaterTri(MeshBuilder mb, double ax, double ay, double bx, double by, double cx, double cy, float fixedY, Color col)
        {
            Pt2[] tri = new Pt2[3], a = new Pt2[16], b = new Pt2[16];
            tri[0].X = ax; tri[0].Y = ay; tri[1].X = bx; tri[1].Y = by; tri[2].X = cx; tri[2].Y = cy;
            int n = ClipToBoard(tri, 3, a, b);
            EmitFlatPoly(mb, a, n, col, 0f, fixedY);
        }

        void BuildOverlay(WorldData w)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Reset();

            // ---- fields (crop parcels; drawn only if Decorate produced any)
            if (w.Fields != null && w.Fields.Count > 0)
            {
                Color[] crop = new Color[] { WorldModels.Hex(0xC9B45A), WorldModels.Hex(0x6E9A4A), WorldModels.Hex(0x7A6448), WorldModels.Hex(0x86A85A), WorldModels.Hex(0xA89A6E) };
                Pt2[] fq = new Pt2[4], fa = new Pt2[16], fb = new Pt2[16];
                float[] au = { -1f, 1f, 1f, -1f }, av = { -1f, -1f, 1f, 1f };
                foreach (FieldParcel f in w.Fields)
                {
                    if (f == null) continue;
                    // WorldPainter samples field parcels around (f.X, f.Y) as the centre, rotated by +f.Rot
                    double hw = f.W * 0.5, hh = f.H * 0.5;
                    double cs = Math.Cos(f.Rot), sn = Math.Sin(f.Rot);
                    for (int i = 0; i < 4; i++)
                    {
                        double lu = au[i] * hw, lv = av[i] * hh;
                        fq[i].X = f.X + lu * cs - lv * sn; fq[i].Y = f.Y + lu * sn + lv * cs;
                    }
                    int fn = ClipToBoard(fq, 4, fa, fb);
                    EmitFlatPoly(mb, fa, fn, crop[Mathf.Abs(f.Crop) % crop.Length], 0.055f, -1f);
                }
            }

            // ---- road ribbons (smooth curves over the painted road tiles, kerbs and dashed centre lines)
            if (w.Roads != null)
            {
                Color asphalt = WorldModels.Hex(0x3F454D), asphaltLt = WorldModels.Hex(0x4A5159), side = WorldModels.Hex(0x585B5E), lane = WorldModels.Hex(0x756A56), bridge = WorldModels.Hex(0x6B6F76);
                Color kerb = WorldModels.Hex(0x9C978A), lineW = WorldModels.Hex(0xD9D2B4), lineA = WorldModels.Hex(0xD8A544), rail = WorldModels.Hex(0x9FA3A8);
                Color bridgeDk = WorldModels.Hex(0x54585F);
                for (int ri = 0; ri < w.Roads.Count; ri++)
                {
                    RoadCurve rd = w.Roads[ri];
                    if (rd == null || rd.X.Count < 2) continue;
                    int kind = rd.Kind;
                    List<PolySample> ps = Resample(rd.X, rd.Y, 0.7, false);
                    if (kind == 4)
                    {
                        // Core emits ONE bridge curve per road column (x = column + 0.5, Width = 3.0). Drawing each at
                        // Width/2 made 3 overlapping 2.7-wide ribbons + 6 parapets, so instead each curve is a narrow
                        // 1.04-wide deck strip centred on its own column: the columns tile into one continuous deck.
                        double bhw = 0.52;
                        AddRibbon(mb, ps, bhw, 0.0, bridge, 0.085f, -1f);
                        // outer kerbs only where the deck edge faces open water (neighbouring column is not a road tile)
                        PolySample mid = ps[ps.Count / 2];
                        double mx = -mid.TY, my = mid.TX;
                        if (!IsRoadAt(w, mid.X + mx * 1.02, mid.Y + my * 1.02)) AddRibbon(mb, ps, 0.06, bhw - 0.06, rail, 0.105f, -1f);
                        if (!IsRoadAt(w, mid.X - mx * 1.02, mid.Y - my * 1.02)) AddRibbon(mb, ps, 0.06, -(bhw - 0.06), rail, 0.105f, -1f);
                        // thin worn seam down the middle of each column so the deck still reads as lanes
                        AddRibbon(mb, ps, 0.06, 0.0, bridgeDk, 0.096f, -1f);
                        continue;
                    }
                    double hw = Math.Max(0.38, rd.Width * 0.5 - 0.14);
                    Color main = kind == 0 ? asphalt : (kind == 1 ? asphaltLt : (kind == 2 ? side : lane));
                    AddRibbon(mb, ps, hw, 0.0, main, 0.05f, -1f);
                    AddRibbon(mb, ps, 0.08, hw, kerb, 0.062f, -1f);
                    AddRibbon(mb, ps, 0.08, -hw, kerb, 0.062f, -1f);
                    if (kind == 0)
                    {
                        AddDashes(mb, ps, 1.5, 0.62, 0.06, 0.0, lineA, 0.07f);
                        AddDashes(mb, ps, 1.5, 0.62, 0.05, hw * 0.52, lineW, 0.07f);
                        AddDashes(mb, ps, 1.5, 0.62, 0.05, -hw * 0.52, lineW, 0.07f);
                    }
                    else if (kind == 1)
                    {
                        AddDashes(mb, ps, 1.6, 0.6, 0.055, 0.0, lineW, 0.07f);
                    }
                    else if (kind == 2)
                    {
                        AddDashes(mb, ps, 2.4, 0.4, 0.04, 0.0, WorldModels.Hex(0xB6B2A4), 0.07f);
                    }
                }
            }

            // ---- water surfaces (river ribbons + lake fans) at the constant water plane
            if (w.Waters != null)
            {
                int wc = palette != null && palette.Length > 4 ? palette[4] : 0x3F6478;
                Color baseCol = WorldModels.Hex((uint)(wc & 0xFFFFFF));
                Color waterCol = WorldModels.Mix(baseCol, WorldModels.Hex(0x2C6A80), 0.25f);
                Color waterLt = WorldModels.Mix(waterCol, WorldModels.Hex(0xCFE8EA), 0.32f);
                Color waterDk = WorldModels.Mul(waterCol, 0.72f);
                foreach (WaterCurve wcv in w.Waters)
                {
                    if (wcv == null || wcv.X.Count < 2) continue;
                    if (wcv.Lake)
                    {
                        // centroid fan (each triangle clipped to the board)
                        double cx = 0, cy = 0; int n = Mathf.Min(wcv.X.Count, wcv.Y.Count);
                        for (int i = 0; i < n; i++) { cx += wcv.X[i]; cy += wcv.Y[i]; }
                        cx /= n; cy /= n;
                        double px = wcv.X[n - 1], py = wcv.Y[n - 1];
                        for (int i = 0; i < n; i++)
                        {
                            EmitWaterTri(mb, cx, cy, wcv.X[i], wcv.Y[i], px, py, WaterY, waterCol);
                            px = wcv.X[i]; py = wcv.Y[i];
                        }
                        // inner highlight ring
                        double rr = 0.86;
                        double hx = cx + (wcv.X[n - 1] - cx) * rr, hy = cy + (wcv.Y[n - 1] - cy) * rr;
                        for (int i = 0; i < n; i++)
                        {
                            double nx2 = cx + (wcv.X[i] - cx) * rr, ny2 = cy + (wcv.Y[i] - cy) * rr;
                            EmitWaterTri(mb, cx, cy, nx2, ny2, hx, hy, WaterY + 0.006f, waterLt);
                            hx = nx2; hy = ny2;
                        }
                    }
                    else
                    {
                        double hw = Math.Max(0.5, wcv.Width * 0.5 + 0.22);
                        List<PolySample> ps = Resample(wcv.X, wcv.Y, 1.0, false);
                        AddRibbon(mb, ps, hw, 0.0, waterCol, 0f, WaterY);
                        AddRibbon(mb, ps, 0.2, 0.0, waterLt, 0f, WaterY + 0.008f);
                        AddRibbon(mb, ps, 0.1, hw * 0.62, waterLt, 0f, WaterY + 0.006f);
                        AddRibbon(mb, ps, 0.1, -hw * 0.5, waterLt, 0f, WaterY + 0.006f);
                        AddRibbon(mb, ps, 0.09, hw - 0.05, waterDk, 0f, WaterY + 0.007f);
                        AddRibbon(mb, ps, 0.09, -(hw - 0.05), waterDk, 0f, WaterY + 0.007f);
                    }
                }
            }

            OverlayTris = mb.TriCount;
            overlayMesh = mb.ToMesh("RT_OverlayMesh");
            if (!mb.IsEmpty) WorldModels.MakeMeshObject("OverlayMesh", overlayMesh, detailMat, overlayRoot, false, true);
        }

        // ================================================================ night / tint
        /// <summary>Repaints the ground texture for day/night (ambient/sun/fog are handled by Boot.SetNight).</summary>
        public void SetNight(bool night)
        {
            if (World == null) return;
            Night = night;
            if (groundTex == null) return;
            int tw = Size * PxPerTile;
            byte[] rgba = WorldPainter.Paint(World, PxPerTile, night, false);
            if (softenGround) Soften(rgba, tw, tw);
            groundTex.LoadRawTextureData(rgba);
            groundTex.Apply(false, false);
        }

        // ================================================================ R17 combat FX (tracers / muzzle flashes / impacts)
        void EnsureFxObject()
        {
            if (fxGo != null || detailMat == null) return;
            fxGo = new GameObject("CombatFx");
            fxGo.transform.SetParent(transform, false);
            fxMf = fxGo.AddComponent<MeshFilter>();
            fxMr = fxGo.AddComponent<MeshRenderer>();
            fxMr.sharedMaterial = detailMat;
            fxMr.shadowCastingMode = ShadowCastingMode.Off;
            fxMr.receiveShadows = false;
            fxMr.lightProbeUsage = LightProbeUsage.Off;
            fxMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Spawns one visual tracer round (kind 0 = friendly bullet, 1 = tower shell, 2 = enemy fire).</summary>
        public void TracerShot(double x0, double y0, float h0, double x1, double y1, float h1, Color col, float width, float life, int kind)
        {
            if (detailMat == null) return;
            EnsureFxObject();
            if (tracers.Count >= 96) tracers.RemoveAt(0);
            TracerFx t = new TracerFx();
            t.X0 = (float)x0; t.Y0 = (float)y0; t.H0 = h0; t.X1 = (float)x1; t.Y1 = (float)y1; t.H1 = h1;
            t.Col = col; t.Width = width; t.Life = life; t.Kind = kind;
            t.Age = 0.028f + (tracers.Count % 3) * 0.011f;   // stagger so a frozen frame shows streak + impact variety
            tracers.Add(t);
            TracersSpawned++;
        }

        public bool TryGetTracerFocus(out float fx, out float fy)
        {
            fx = 0f; fy = 0f;
            if (tracers.Count == 0) return false;
            double sx = 0, sy = 0; int n = 0;
            for (int i = 0; i < tracers.Count && i < 8; i++) { sx += (tracers[i].X0 + tracers[i].X1) * 0.5; sy += (tracers[i].Y0 + tracers[i].Y1) * 0.5; n++; }
            fx = (float)(sx / n); fy = (float)(sy / n); return n > 0;
        }

        void Update()
        {
            if (tracers.Count == 0) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (!fxPaused)
            {
                for (int i = tracers.Count - 1; i >= 0; i--)
                {
                    tracers[i].Age += dt;
                    if (tracers[i].Age >= tracers[i].Life) tracers.RemoveAt(i);
                }
            }
            if (tracers.Count == 0) { if (fxMf != null) fxMf.sharedMesh = null; return; }
            if (fxMf == null) return;
            MeshBuilder mb = new MeshBuilder(); mb.Reset();
            for (int i = 0; i < tracers.Count; i++) BuildTracer(mb, tracers[i]);
            if (mb.verts.Count == 0) { fxMf.sharedMesh = null; return; }
            if (fxMesh == null)
            {
                fxMesh = new Mesh(); fxMesh.name = "RT_CombatFx"; fxMesh.MarkDynamic();
                fxMesh.indexFormat = IndexFormat.UInt32;
                fxMf.sharedMesh = fxMesh;
            }
            fxMesh.Clear();
            fxMesh.SetVertices(mb.verts); fxMesh.SetNormals(mb.norms); fxMesh.SetColors(mb.cols); fxMesh.SetTriangles(mb.tris, 0);
        }

        void BuildTracer(MeshBuilder mb, TracerFx t)
        {
            float g0 = GroundHeight(t.X0, t.Y0), g1 = GroundHeight(t.X1, t.Y1);
            float ax = t.X0, ay = g0 + t.H0, az = t.Y0;
            float bx = t.X1, by = g1 + t.H1, bz = t.Y1;
            float u = Mathf.Clamp01(t.Age / Mathf.Max(0.01f, t.Life));
            Color glow = t.Col;
            Color core = t.Kind == 2 ? WorldModels.Hex(0xFFD8C4) : WorldModels.Hex(0xFFF8DE);
            // 1) muzzle flash for the first third of the shot
            if (u < 0.36f)
            {
                float k = 1f - u / 0.36f;
                float r = (t.Width * 1.9f + 0.11f) * (0.65f + 0.55f * k);
                Color mc = Color.Lerp(glow, WorldModels.Hex(0xFFF2B0), 0.55f); mc.a = 1f;
                mb.Limb(ax - r, ay, az, ax + r, ay, az, r * 0.42f, r * 0.42f, 4, mc);
                mb.Limb(ax, ay - r * 0.35f, az, ax, ay + r * 0.9f, az, r * 0.36f, r * 0.16f, 4, mc);
                mb.Limb(ax, ay, az - r * 0.8f, ax, ay, az + r * 0.8f, r * 0.3f, r * 0.3f, 4, mc);
                mb.Cyl(ax, ay - 0.05f, az, r * 0.5f, r * 0.12f, r * 1.4f, 5, core, mc);
            }
            // 2) travelling tracer streak (bright outer glow + white-hot core + bullet head)
            float flight = 0.7f;
            float p = Mathf.Clamp01(u / flight);
            if (u <= flight + 0.12f)
            {
                float pe = 1f - (1f - p) * (1f - p);
                float tailP = Mathf.Clamp01(pe - (t.Kind == 1 ? 0.3f : 0.42f));
                float hx = Mathf.Lerp(ax, bx, pe), hz = Mathf.Lerp(az, bz, pe), hy = Mathf.Lerp(ay, by, pe) + Mathf.Sin(pe * Mathf.PI) * 0.07f;
                float tx = Mathf.Lerp(ax, bx, tailP), tz = Mathf.Lerp(az, bz, tailP), ty = Mathf.Lerp(ay, by, tailP) + Mathf.Sin(tailP * Mathf.PI) * 0.07f;
                mb.Limb(tx, ty, tz, hx, hy, hz, t.Width * 0.35f, t.Width, 4, glow);
                mb.Limb(tx, ty, tz, hx, hy, hz, t.Width * 0.2f, t.Width * 0.55f, 4, core);
                mb.Limb(hx, hy, hz, hx + (hx - tx) * 0.18f, hy + (hy - ty) * 0.18f, hz + (hz - tz) * 0.18f, t.Width * 1.2f, t.Width * 0.25f, 4, core);
            }
            // 3) impact sparks + flash when the round lands
            if (u > flight - 0.05f)
            {
                float k = Mathf.Clamp01((u - (flight - 0.05f)) / Mathf.Max(0.05f, 1f - flight + 0.05f));
                float r = (t.Width * 1.8f + 0.12f) * (0.55f + 0.75f * k);
                Color ic = Color.Lerp(WorldModels.Hex(0xFFE08A), WorldModels.Hex(0xFF8A3C), k); ic.a = 1f;
                mb.Limb(bx - r, by, bz, bx + r, by, bz, t.Width * 0.4f, t.Width * 0.1f, 4, ic);
                mb.Limb(bx, by, bz - r, bx, by, bz + r, t.Width * 0.4f, t.Width * 0.1f, 4, ic);
                mb.Limb(bx, by, bz, bx, by + r * 1.2f, bz, t.Width * 0.4f, t.Width * 0.1f, 4, ic);
                mb.Limb(bx - r * 0.6f, by + r * 0.25f, bz, bx + r * 0.6f, by - r * 0.25f, bz, t.Width * 0.25f, t.Width * 0.08f, 4, core);
                float fr = Mathf.Max(0.03f, t.Width * 1.6f * (1f - k * 0.55f));
                mb.Cyl(bx, by - 0.04f, bz, fr, fr * 1.7f, fr * 1.5f, 6, WorldModels.Hex(0xFFFFFF), ic);
            }
        }

        // ================================================================ entity sync (R8 hook)
        EntitySlot GetSlot(string id)
        {
            EntitySlot s;
            if (slots.TryGetValue(id, out s)) return s;
            s = new EntitySlot();
            s.root = new GameObject("E_" + id);
            s.root.transform.SetParent(entityRoot, false);
            GameObject mgo = new GameObject("m");
            mgo.transform.SetParent(s.root.transform, false);
            s.mainMf = mgo.AddComponent<MeshFilter>();
            s.mainMr = mgo.AddComponent<MeshRenderer>();
            s.mainMr.sharedMaterial = detailMat;
            s.mainMr.shadowCastingMode = ShadowCastingMode.On;
            s.mainMr.receiveShadows = true;
            s.mainMr.lightProbeUsage = LightProbeUsage.Off;
            s.mainMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObject ogo = new GameObject("o");
            ogo.transform.SetParent(s.root.transform, false);
            s.ovMf = ogo.AddComponent<MeshFilter>();
            s.ovMr = ogo.AddComponent<MeshRenderer>();
            s.ovMr.sharedMaterial = detailMat;
            s.ovMr.shadowCastingMode = ShadowCastingMode.Off;
            s.ovMr.receiveShadows = false;
            s.ovMr.lightProbeUsage = LightProbeUsage.Off;
            s.ovMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            slots[id] = s;
            return s;
        }

        /// <summary>R8 sync entry: creates/updates/removes entity GameObjects so the view matches <paramref name="list"/> exactly.</summary>
        public void SyncEntities(List<EntityView> list)
        {
            if (entityRoot == null || detailMat == null) return;
            HashSet<string> seen = new HashSet<string>();
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    EntityView v = list[i];
                    if (v == null || string.IsNullOrEmpty(v.Id)) continue;
                    seen.Add(v.Id);
                    UpdateSlot(GetSlot(v.Id), v);
                }
            }
            if (slots.Count > seen.Count)
            {
                List<string> dead = new List<string>();
                foreach (KeyValuePair<string, EntitySlot> kv in slots) if (!seen.Contains(kv.Key)) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++) DestroySlot(dead[i]);
            }
        }

        public void ClearEntities()
        {
            List<string> keys = new List<string>(slots.Keys);
            for (int i = 0; i < keys.Count; i++) DestroySlot(keys[i]);
        }

        void DestroySlot(string id)
        {
            EntitySlot s;
            if (!slots.TryGetValue(id, out s)) return;
            if (s.mainMesh != null) Destroy(s.mainMesh);
            if (s.ovMesh != null) Destroy(s.ovMesh);
            if (s.root != null) Destroy(s.root);
            slots.Remove(id);
        }

        static string ModelSignature(EntityView v)
        {
            return v.Kind + "|" + (v.Model ?? "") + "|" + v.State + "|" + Mathf.RoundToInt(Mathf.Clamp01(v.Progress) * 10f) + "|" + (v.Carrying ? "c" : "-") + "|" + (v.Lod ? "L" : "f");
        }

        static Mesh BuildEntityMesh(EntityView v)
        {
            switch (v.Kind)
            {
                case 0: return WorldModels.BuildBuildingMesh(v.Model, v.State, v.Progress);
                case 1: return WorldModels.BuildUnitMesh(v.Model, v.Lod);
                case 2: return WorldModels.BuildRaiderMesh(v.Model, v.Carrying, v.Lod);
                case 3: return WorldModels.BuildPoiMesh(v.Model, v.State);
                case 4: return WorldModels.BuildKeySiteMesh(v.Model, v.State);
                default: return WorldModels.BuildCacheMesh();
            }
        }

        static float OverlayTop(EntityView v)
        {
            switch (v.Kind)
            {
                case 0:
                    if (v.State == 1) return 1.2f + 0.55f * Mathf.Clamp01(v.Progress);
                    if (v.State == 2) return 0.85f;
                    switch (v.Model)
                    {
                        case "hub": return 2.45f; case "natcap": return 3.42f; case "tower": return 2.68f; case "comms": return 2.82f;
                        case "power": return 2.08f; case "water": return 1.35f; case "camp": return 1.55f; case "hq": return 2.28f;
                        default: return 1.85f;
                    }
                case 1: return v.Model == "hel" ? 1.25f : (v.Model == "drone" ? 1.0f : 0.72f);
                case 2: return v.Model == "column" ? 1.3f : (v.Model == "technical" ? 0.95f : 0.88f);
                case 3: return 1.72f;
                case 4:
                    if (v.Model == "comms_node") return 3.05f;
                    if (v.Model == "civic_node") return 2.8f;
                    if (v.Model == "water_node") return 2.35f;
                    if (v.Model == "power_node") return 2.1f;
                    return 2.3f;
                default: return 0.85f;
            }
        }

        /// <summary>
        /// R8a2 build-mode ghost: a 2x2-tile footprint frame (border + corner blocks + centre cross) drawn in the overlay
        /// mesh, green when the placement is legal and red when blocked. No model mesh, no shadows; conforms to the ground.
        /// </summary>
        void UpdateGhost(EntitySlot s, EntityView v, float gy)
        {
            string gsig = "GHOST|" + (v.GhostValid ? "1" : "0");
            if (s.ovSig == gsig) return;
            if (s.mainMesh != null) { Destroy(s.mainMesh); s.mainMesh = null; }
            s.mainMf.sharedMesh = null; s.mainSig = "";
            if (s.ovMesh != null) { Destroy(s.ovMesh); s.ovMesh = null; }
            MeshBuilder mb = new MeshBuilder(); mb.Reset();
            Color col = v.GhostValid ? WorldModels.Hex(0x7CD98E) : WorldModels.Hex(0xE5604A);
            Color colLt = WorldModels.Mix(col, WorldModels.Hex(0xFFFFFF), 0.45f);
            float cx = (float)v.X, cy = (float)v.Y;
            // tile-space offset (dx, dy) relative to the footprint centre -> local vertex (x, height above centre ground, z = -dy)
            Func<float, float, float, Vector3> P = (dx, dy, lf) =>
            {
                float h = GroundHeight(cx + dx, cy + dy) - gy + lf;
                return new Vector3(dx, h, -dy);
            };
            // axis-aligned filled tile-space rect [x0,x1] x [y0,y1], subdivided so it follows the displaced ground
            Action<float, float, float, float, float, Color> rect = (x0, y0, x1, y1, lf, c) =>
            {
                int nx = Mathf.Max(1, Mathf.CeilToInt(x1 - x0)), ny = Mathf.Max(1, Mathf.CeilToInt(y1 - y0));
                for (int iy = 0; iy < ny; iy++)
                {
                    float ay = y0 + (y1 - y0) * iy / ny, by = y0 + (y1 - y0) * (iy + 1) / ny;
                    for (int ix = 0; ix < nx; ix++)
                    {
                        float ax = x0 + (x1 - x0) * ix / nx, bx = x0 + (x1 - x0) * (ix + 1) / nx;
                        mb.QuadN(P(ax, ay, lf), P(bx, ay, lf), P(bx, by, lf), P(ax, by, lf), Vector3.up, c);
                    }
                }
            };
            float th = 0.15f, e = 1.0f;                 // border thickness, half footprint extent
            float lf = 0.15f, lf2 = 0.17f;              // second lift avoids coplanar overlap with the border strips
            rect(-e - th * 0.5f, -e - th * 0.5f, e + th * 0.5f, -e + th * 0.5f, lf, col);   // north edge
            rect(-e - th * 0.5f, e - th * 0.5f, e + th * 0.5f, e + th * 0.5f, lf, col);     // south edge
            rect(-e - th * 0.5f, -e + th * 0.5f, -e + th * 0.5f, e - th * 0.5f, lf, col);   // west edge
            rect(e - th * 0.5f, -e + th * 0.5f, e + th * 0.5f, e - th * 0.5f, lf, col);     // east edge
            // brighter corner blocks so the 2x2 footprint reads at tactical/overview zoom
            float cb = 0.46f;
            float[] sxs = { -e - th * 0.5f, e + th * 0.5f - cb };
            float[] sys = { -e - th * 0.5f, e + th * 0.5f - cb };
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                    rect(sxs[i], sys[j], sxs[i] + cb, sys[j] + cb, lf2, colLt);
            // centre cross (marks the footprint centre)
            rect(-0.36f, -0.06f, 0.36f, 0.06f, lf2, colLt);
            rect(-0.06f, -0.36f, 0.06f, 0.36f, lf2, colLt);
            s.ovMesh = mb.ToMesh("ghost");
            s.ovMf.sharedMesh = s.ovMesh;
            s.ovSig = gsig;
        }

        void UpdateSlot(EntitySlot s, EntityView v)
        {
            float gy = GroundHeight(v.X, v.Y);
            s.root.transform.position = new Vector3((float)v.X, gy, (float)-v.Y);
            s.root.transform.rotation = Quaternion.Euler(0f, v.RotDeg, 0f);
            s.lastKind = v.Kind;
            if (v.Ghost) { UpdateGhost(s, v, gy); return; }

            string msig = ModelSignature(v);
            if (msig != s.mainSig)
            {
                if (s.mainMesh != null) Destroy(s.mainMesh);
                s.mainMesh = BuildEntityMesh(v);
                s.mainMf.sharedMesh = s.mainMesh;
                s.mainSig = msig;
            }

            // overlay: selection ring + HP bar
            int hpBucket = v.HpFrac < 0f ? -1 : Mathf.Clamp(Mathf.RoundToInt(v.HpFrac * 40f), 0, 40);
            bool showBar = v.HpFrac >= 0f && (v.HpFrac < 0.995f || v.Selected);
            string osig = (v.Selected ? "S" : "-") + "|" + hpBucket + "|" + (showBar ? "b" : "-") + "|" + v.Kind + "|" + (v.Model ?? "") + "|" + (v.Carrying ? "c" : "-");
            if (osig != s.ovSig)
            {
                if (s.ovMesh != null) Destroy(s.ovMesh);
                s.ovMesh = null;
                MeshBuilder mb = new MeshBuilder(); mb.Reset();
                if (v.Selected)
                {
                    Color rc = v.Kind == 2 ? WorldModels.Hex(0xE5604A) : (v.Kind == 3 || v.Kind == 4 || v.Kind == 5 ? WorldModels.Hex(0xF2B84B) : WorldModels.Hex(0x5FC6D6));
                    if (v.Kind == 0 || v.Kind == 3 || v.Kind == 4 || v.Kind == 5)
                    {
                        float half = v.Kind == 0 ? 1.04f : 1.06f;
                        float t = 0.09f, y = 0.075f; Color up = rc;
                        mb.QuadN(mb.P(-half - t, y, half + t), mb.P(half + t, y, half + t), mb.P(half + t, y, half), mb.P(-half - t, y, half), Vector3.up, up);
                        mb.QuadN(mb.P(-half - t, y, -half), mb.P(half + t, y, -half), mb.P(half + t, y, -half - t), mb.P(-half - t, y, -half - t), Vector3.up, up);
                        mb.QuadN(mb.P(half, y, -half - t), mb.P(half + t, y, -half - t), mb.P(half + t, y, half + t), mb.P(half, y, half + t), Vector3.up, up);
                        mb.QuadN(mb.P(-half - t, y, -half - t), mb.P(-half, y, -half - t), mb.P(-half, y, half + t), mb.P(-half - t, y, half + t), Vector3.up, up);
                    }
                    else
                    {
                        float rad = v.Kind == 5 ? 0.45f : 0.44f, th = 0.055f, y = 0.07f; int seg = 20;
                        for (int i = 0; i < seg; i++)
                        {
                            float a0 = (float)(MeshBuilder.TAU * i / seg), a1 = (float)(MeshBuilder.TAU * (i + 1) / seg);
                            float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0), c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                            mb.QuadN(mb.P(c0 * (rad - th), y, s0 * (rad - th)), mb.P(c0 * (rad + th), y, s0 * (rad + th)), mb.P(c1 * (rad + th), y, s1 * (rad + th)), mb.P(c1 * (rad - th), y, s1 * (rad - th)), Vector3.up, rc);
                        }
                    }
                }
                // ---- R15 FX overlay: damage smoke, sapper charge + fuse ring, carried loot crate, selected tower range ring
                if ((v.Kind == 0 || v.Kind == 3 || v.Kind == 4) && v.HpFrac >= 0f && v.HpFrac < 0.5f)
                    WorldModels.AddSmokeFx(mb, 0.52f, v.Kind == 0 ? 1.15f : 0.95f, 0.42f, 1.15f);
                if (v.Kind == 2)
                {
                    if ((v.Model ?? "") == "sapper") WorldModels.AddChargeFx(mb, 0f, 0.08f, -0.27f, 1.0f);
                    if (v.Carrying) WorldModels.AddLootFx(mb, 0f, 0.4f, 0.26f, 1.0f);
                }
                if (v.Selected && v.Kind == 0 && (v.Model ?? "") == "tower")
                    WorldModels.AddRangeRingFx(mb, 8.0f, 0.07f, WorldModels.Hex(0xE5604A));
                if (showBar)
                {
                    float f = Mathf.Clamp01(v.HpFrac);
                    Color fc = v.Kind == 2 ? WorldModels.Hex(0xE5604A) : (f > 0.6f ? WorldModels.Hex(0x7CD98E) : (f > 0.3f ? WorldModels.Hex(0xF2B84B) : WorldModels.Hex(0xE5604A)));
                    float w = v.Kind == 1 || v.Kind == 2 ? 0.62f : 1.1f;
                    WorldModels.AddHpBar(mb, OverlayTop(v), f, w, fc);
                }
                if (!mb.IsEmpty)
                {
                    s.ovMesh = mb.ToMesh("ov_" + v.Id);
                    s.ovMf.sharedMesh = s.ovMesh;
                }
                else s.ovMf.sharedMesh = null;
                s.ovSig = osig;
            }
        }

        // ================================================================ R7 showcase world (replaced by Sim sync in R8)
        static float Hash01(int x, int seed)
        {
            uint h = unchecked((uint)seed) ^ 0x9E3779B9u;
            unchecked { h ^= (uint)(x * 374761393); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; }
            return (h & 0xFFFFFFu) / 16777216.0f;
        }

        /// <summary>
        /// Deterministic art showcase for the R7 slice: Camp + all 15 other buildings around the core,
        /// all 9 unit kinds, 4 raiders approaching from the north road, every standard site (some recovered),
        /// key sites in all 3 states, plus cache stacks. R8 replaces this with entity views built from RecoverySim.
        /// </summary>
        public void BuildShowcase()
        {
            if (!IsBuilt) return;
            List<EntityView> list = new List<EntityView>();
            ZoneLayout L = World.Layout;
            int cx = L.CoreX, cy = L.CoreY;
            int campTx = cx - 1, campTy = cy - 1;

            // blocked footprints: sites + key sites + camp
            bool[,] blocked = new bool[Size, Size];
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++) blocked[x, y] = World.Terrain[y * Size + x] == (byte)TerrainKind.Water;
            Action<int, int, bool> mark = (tx, ty, val) =>
            {
                for (int yy = ty; yy <= ty + 1; yy++) for (int xx = tx; xx <= tx + 1; xx++) if (xx >= 0 && yy >= 0 && xx < Size && yy < Size) blocked[xx, yy] = val;
            };
            foreach (SiteDef s in L.StandardSites) if (s != null) mark(s.Tx, s.Ty, true);
            foreach (SiteDef s in L.KeySites) if (s != null) mark(s.Tx, s.Ty, true);

            // ---- sites (standard POIs): every site shown; every 4th (index % 4 == 1) recovered/cleared
            SiteCount = 0; KeySiteCount = 0;
            for (int i = 0; i < L.StandardSites.Length; i++)
            {
                SiteDef s = L.StandardSites[i];
                if (s == null) continue;
                bool cleared = (i % 4) == 1;
                double sx = s.Tx + 1.0, sy = s.Ty + 1.0;
                EntityView ev = new EntityView();
                ev.Id = "s_" + i; ev.Kind = 3; ev.Model = s.Kind; ev.X = sx; ev.Y = sy; ev.State = cleared ? 1 : 0; ev.RotDeg = 0f; ev.HpFrac = -1f;
                list.Add(ev);
                SiteCount++;
                if (cleared)
                {
                    EntityView cache = new EntityView();
                    cache.Id = "c_" + i; cache.Kind = 5; cache.Model = "cache"; cache.X = sx + 0.62; cache.Y = sy + 0.72; cache.RotDeg = (i * 37) % 360; cache.HpFrac = -1f;
                    list.Add(cache);
                }
            }
            // ---- key sites: showcase all three states (civic restored, water recovered, others derelict)
            string[] keyKinds = new string[] { "water_node", "power_node", "civic_node", "comms_node" };
            int[] keyState = new int[] { 1, 0, 2, 0 };
            for (int i = 0; i < 4; i++)
            {
                SiteDef ks = L.KeySites != null && i < L.KeySites.Length ? L.KeySites[i] : null;
                if (ks == null) continue;
                EntityView ev = new EntityView();
                ev.Id = "k_" + i; ev.Kind = 4; ev.Model = ks.Kind; ev.X = ks.Tx + 1.0; ev.Y = ks.Ty + 1.0; ev.State = keyState[i]; ev.HpFrac = -1f;
                ev.Selected = (i == 2);
                list.Add(ev);
                KeySiteCount++;
                if (keyState[i] >= 1)
                {
                    EntityView cache = new EntityView();
                    cache.Id = "ck_" + i; cache.Kind = 5; cache.Model = "cache"; cache.X = ks.Tx + 1.72; cache.Y = ks.Ty + 1.74; cache.RotDeg = 20 + i * 40; cache.HpFrac = -1f;
                    list.Add(cache);
                }
            }

            // ---- camp + 15 other buildings (all 16 keys) placed around the core pad; fall back to nearby free tiles if a spot is blocked
            mark(campTx, campTy, true);
            EntityView camp = new EntityView();
            camp.Id = "b_camp"; camp.Kind = 0; camp.Model = "camp"; camp.X = campTx + 1.0; camp.Y = campTy + 1.0; camp.HpFrac = 1f;
            list.Add(camp);

            object[,] plan = new object[,]
            {
                // key, dTx, dTy relative to camp top-left (camp at 0,0)
                { "farm", -5, -2 }, { "water", -3, -2 }, { "hq", 0, -2 }, { "workshop", 2, -2 },
                { "recovery", -5, -4 }, { "clinic", -3, -4 }, { "comms", -1, -4 }, { "hub", 1, -4 },
                { "helipad", 6, -4 }, { "natcap", 6, -2 },
                { "power", -5, 3 }, { "garage", -3, 3 }, { "depot", 0, 3 },
                { "barracks", -5, 5 }, { "tower", -3, 5 }
            };
            int nb = 1; ShowcaseBuildings = 1;
            for (int i = 0; i < plan.GetLength(0); i++)
            {
                string key = (string)plan[i, 0];
                int prefTx = campTx + (int)plan[i, 1], prefTy = campTy + (int)plan[i, 2];
                int tx, ty;
                if (!FindFreeFootprint(blocked, prefTx, prefTy, 9, out tx, out ty)) continue;
                mark(tx, ty, true);
                EntityView b = new EntityView();
                b.Id = "b_" + key; b.Kind = 0; b.Model = key; b.X = tx + 1.0; b.Y = ty + 1.0; b.HpFrac = 1f;
                list.Add(b); nb++; ShowcaseBuildings++;
            }

            // ---- 9 unit kinds around the camp (on the road band around the core)
            object[][] units = new object[][]
            {
                new object[] { "eng", -2.0, 0.55, 0f, 1.0f, true },
                new object[] { "sec", -2.65, -0.5, 10f, 1.0f, false },
                new object[] { "med", 1.25, -0.45, -12f, 1.0f, false },
                new object[] { "trk", 1.55, 0.78, -90f, 0.45f, true },
                new object[] { "apc", 3.2, 0.62, 180f, 0.85f, false },
                new object[] { "ifv", 4.35, 0.82, 180f, 1.0f, false },
                new object[] { "rig", -1.8, 1.55, -90f, 1.0f, false },
                new object[] { "hel", 3.75, -3.5, -70f, 1.0f, false },     // open plaza between HQ-hub and the helipad
                new object[] { "drone", 4.0, -1.85, 30f, 1.0f, false }
            };
            int nu = 0;
            for (int i = 0; i < units.Length; i++)
            {
                string k = (string)units[i][0];
                double ux = cx + Convert.ToDouble(units[i][1]), uy = cy + Convert.ToDouble(units[i][2]);
                // keep units off building/site footprints: if blocked, snap to the nearest free tile centre
                int itx = (int)Math.Floor(ux), ity = (int)Math.Floor(uy);
                if (itx >= 0 && ity >= 0 && itx < Size && ity < Size && blocked[itx, ity])
                {
                    int fx, fy;
                    if (FindFreeFootprint(blocked, itx, ity, 6, out fx, out fy)) { ux = fx + 0.5; uy = fy + 0.5; }
                }
                if (ux < 0.5 || uy < 0.5 || ux > Size - 0.5 || uy > Size - 0.5) continue;
                EntityView ev = new EntityView();
                ev.Id = "u_" + k; ev.Kind = 1; ev.Model = k; ev.X = ux; ev.Y = uy; ev.RotDeg = (float)units[i][3]; ev.HpFrac = (float)units[i][4]; ev.Selected = (bool)units[i][5];
                list.Add(ev); nu++;
            }
            ShowcaseUnits = nu;

            // ---- 4 raider kinds approaching south down the north spine road (road x 47..49, clear of the massing lots)
            object[][] raiders = new object[][]
            {
                new object[] { "squad", 0.1, -6.5, 0f, false },
                new object[] { "technical", 0.9, -8.3, 0f, true },
                new object[] { "sapper", -0.05, -9.7, 0f, false },
                new object[] { "column", 0.55, -11.8, 0f, true }
            };
            int nr = 0;
            for (int i = 0; i < raiders.Length; i++)
            {
                string k = (string)raiders[i][0];
                double rx = cx + Convert.ToDouble(raiders[i][1]), ry = cy + Convert.ToDouble(raiders[i][2]);
                int itx = (int)Math.Floor(rx), ity = (int)Math.Floor(ry);
                if (itx >= 0 && ity >= 0 && itx < Size && ity < Size && World.Terrain[ity * Size + itx] == (byte)TerrainKind.Water)
                {
                    int fx, fy;
                    if (FindFreeFootprint(blocked, itx, ity, 6, out fx, out fy)) { rx = fx + 0.5; ry = fy + 0.5; }
                }
                if (rx < 1 || ry < 1 || rx > Size - 1 || ry > Size - 1) continue;
                EntityView ev = new EntityView();
                ev.Id = "r_" + k; ev.Kind = 2; ev.Model = k; ev.X = rx; ev.Y = ry; ev.RotDeg = (float)raiders[i][3]; ev.Carrying = (bool)raiders[i][4];
                ev.HpFrac = (i == 1) ? 0.6f : 1f;
                list.Add(ev); nr++;
            }
            ShowcaseRaiders = nr;

            SyncEntities(list);
        }

        /// <summary>Finds the nearest top-left tile to (prefTx, prefTy) whose 2x2 footprint is inside the map and not blocked.</summary>
        static bool FindFreeFootprint(bool[,] blocked, int prefTx, int prefTy, int maxRadius, out int tx, out int ty)
        {
            tx = prefTx; ty = prefTy;
            for (int r = 0; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        int x = prefTx + dx, y = prefTy + dy;
                        if (x < 1 || y < 1 || x > Size - 3 || y > Size - 3) continue;
                        if (blocked[x, y] || blocked[x + 1, y] || blocked[x, y + 1] || blocked[x + 1, y + 1]) continue;
                        tx = x; ty = y; return true;
                    }
                }
            }
            return false;
        }

        // ================================================================ cleanup
        void ClearAll()
        {
            ClearEntities();
            if (groundRoot != null) Destroy(groundRoot.gameObject);
            if (detailsRoot != null) Destroy(detailsRoot.gameObject);
            if (overlayRoot != null) Destroy(overlayRoot.gameObject);
            if (entityRoot != null) Destroy(entityRoot.gameObject);
            groundRoot = detailsRoot = overlayRoot = entityRoot = null;
            if (fxGo != null) Destroy(fxGo);
            fxGo = null; fxMf = null; fxMr = null;
            if (fxMesh != null) Destroy(fxMesh);
            fxMesh = null; tracers.Clear(); TracersSpawned = 0;
            if (groundMesh != null) Destroy(groundMesh);
            if (detailsMesh != null) Destroy(detailsMesh);
            if (overlayMesh != null) Destroy(overlayMesh);
            if (groundMat != null) Destroy(groundMat);
            if (detailMat != null) Destroy(detailMat);
            groundMesh = detailsMesh = overlayMesh = null; groundMat = detailMat = null;
            IsBuilt = false;
            TreeCount = PropCount = MassingCount = SiteCount = KeySiteCount = 0;
            GroundTris = DetailTris = OverlayTris = 0;
        }

        void OnDestroy()
        {
            if (groundTex != null) Destroy(groundTex);
            groundTex = null;
        }
    }
}

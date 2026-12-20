using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// Vertex-coloured procedural mesh builder (flat-shaded low-poly, RecoveryTide/VertexLit material).
    /// Model space matches the world convention: local (u, y, v) maps under Set(tileX, tileY, baseY, rot, scale)
    /// to world (tileX + (u cos - v sin) s, baseY + y s, -(tileY + (u sin + v cos) s)).
    /// With Reset() (identity) local +u = east, +v = south (world -z), y up.
    /// Cull Off in both Recovery Tide shaders, so normals decide shading and winding is irrelevant.
    /// </summary>
    public class MeshBuilder
    {
        public readonly List<Vector3> verts = new List<Vector3>(4096);
        public readonly List<Vector3> norms = new List<Vector3>(4096);
        public readonly List<Color> cols = new List<Color>(4096);
        public readonly List<int> tris = new List<int>(8192);

        // placement transform (tile-space rotation about Y + world translation, uniform scale)
        public float tileX, tileY, baseY, rotRad, scale = 1f;
        float cs = 1f, sn = 0f;

        public int VertCount { get { return verts.Count; } }
        public int TriCount { get { return tris.Count / 3; } }
        public bool IsEmpty { get { return tris.Count == 0; } }
        public const double TAU = Math.PI * 2.0;

        public void Set(float tx, float ty, float y, float rot, float s)
        {
            tileX = tx; tileY = ty; baseY = y; rotRad = rot; scale = s;
            cs = (float)Math.Cos(rot); sn = (float)Math.Sin(rot);
        }
        public void Reset() { Set(0f, 0f, 0f, 0f, 1f); }

        /// <summary>Local (u, y, v) -> world position.</summary>
        public Vector3 P(float u, float y, float v)
        {
            return new Vector3(tileX + (u * cs - v * sn) * scale, baseY + y * scale, -(tileY + (u * sn + v * cs) * scale));
        }

        /// <summary>Local direction -> normalized world direction.</summary>
        public Vector3 D(float du, float dy, float dv)
        {
            float x = du * cs - dv * sn, z = -(du * sn + dv * cs);
            float len = Mathf.Sqrt(x * x + dy * dy + z * z);
            if (len < 1e-8f) return Vector3.up;
            return new Vector3(x / len, dy / len, z / len);
        }

        public int V(Vector3 p, Vector3 n, Color c) { verts.Add(p); norms.Add(n); cols.Add(c); return verts.Count - 1; }
        public void Tri(int a, int b, int c) { tris.Add(a); tris.Add(b); tris.Add(c); }

        /// <summary>Quad with an explicit normal (world-space points).</summary>
        public void QuadN(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        /// <summary>World-space quad whose normal is oriented away from <paramref name="awayFrom"/>.</summary>
        public void RawFace(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 awayFrom, Color col)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            Vector3 fc = (a + b + c + d) * 0.25f;
            if (Vector3.Dot(n, fc - awayFrom) < 0f) n = -n;
            QuadN(a, b, c, d, n, col);
        }

        /// <summary>World-space triangle whose normal is oriented away from <paramref name="awayFrom"/>.</summary>
        public void RawTri(Vector3 a, Vector3 b, Vector3 c, Vector3 awayFrom, Color col)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            Vector3 fc = (a + b + c) / 3f;
            if (Vector3.Dot(n, fc - awayFrom) < 0f) n = -n;
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(col); cols.Add(col); cols.Add(col);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }

        /// <summary>Axis-aligned (to the current transform) box: footprint su x sv centred at (u, v), bottom at y0.</summary>
        public void Box(float u, float y0, float v, float su, float sv, float sh, Color col) { BoxR(u, y0, v, su, sv, sh, 0f, col, col, col); }
        public void Box(float u, float y0, float v, float su, float sv, float sh, Color side, Color top) { BoxR(u, y0, v, su, sv, sh, 0f, side, top, side); }
        public void Box(float u, float y0, float v, float su, float sv, float sh, Color side, Color top, Color bottom) { BoxR(u, y0, v, su, sv, sh, 0f, side, top, bottom); }

        /// <summary>Box rotated about its own vertical (local Y) axis by yawRad.</summary>
        public void BoxR(float u, float y0, float v, float su, float sv, float sh, float yawRad, Color side, Color top, Color bottom)
        {
            float hx = su * 0.5f, hz = sv * 0.5f;
            float c = (float)Math.Cos(yawRad), s = (float)Math.Sin(yawRad);
            Vector3[] p = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float a = ((i & 1) == 0) ? -hx : hx, b = ((i & 2) == 0) ? -hz : hz;
                float du = a * c - b * s, dv = a * s + b * c;
                float yy = y0 + (((i & 4) == 0) ? 0f : sh);
                p[i] = P(u + du, yy, v + dv);
            }
            Vector3 ctr = P(u, y0 + sh * 0.5f, v);
            RawFace(p[0], p[1], p[3], p[2], ctr, bottom);
            RawFace(p[4], p[5], p[7], p[6], ctr, top);
            RawFace(p[0], p[1], p[5], p[4], ctr, side);
            RawFace(p[1], p[3], p[7], p[5], ctr, side);
            RawFace(p[3], p[2], p[6], p[7], ctr, side);
            RawFace(p[2], p[0], p[4], p[6], ctr, side);
        }

        /// <summary>Vertical frustum/cone: base centre (u, y0, v), radius r0 at bottom, r1 at top, height h.</summary>
        public void Cyl(float u, float y0, float v, float r0, float r1, float h, int sides, Color col, Color capCol) { Cyl(u, y0, v, r0, r1, h, sides, col, capCol, false, 0f); }
        public void Cyl(float u, float y0, float v, float r0, float r1, float h, int sides, Color col, Color capCol, bool bottomCap, float yaw0)
        {
            Vector3 axisMid = P(u, y0 + h * 0.5f, v);
            float step = (float)(TAU / sides);
            for (int i = 0; i < sides; i++)
            {
                float a0 = yaw0 + step * i, a1 = yaw0 + step * (i + 1);
                float c0 = (float)Math.Cos(a0), s0 = (float)Math.Sin(a0), c1 = (float)Math.Cos(a1), s1 = (float)Math.Sin(a1);
                Vector3 b0 = P(u + c0 * r0, y0, v + s0 * r0), b1 = P(u + c1 * r0, y0, v + s1 * r0);
                if (r1 > 1e-4f)
                {
                    Vector3 t0 = P(u + c0 * r1, y0 + h, v + s0 * r1), t1 = P(u + c1 * r1, y0 + h, v + s1 * r1);
                    RawFace(b0, b1, t1, t0, axisMid, col);
                }
                else
                {
                    Vector3 apex = P(u, y0 + h, v);
                    RawTri(b0, b1, apex, axisMid, col);
                }
            }
            if (r1 > 1e-4f)
            {
                Vector3 tc = P(u, y0 + h, v);
                int ci = V(tc, Vector3.up, capCol);
                int prev = -1, first = -1;
                for (int i = 0; i < sides; i++)
                {
                    float a = yaw0 + step * i;
                    int vi = V(P(u + (float)Math.Cos(a) * r1, y0 + h, v + (float)Math.Sin(a) * r1), Vector3.up, capCol);
                    if (i == 0) first = vi;
                    if (prev >= 0) Tri(ci, prev, vi);
                    prev = vi;
                }
                Tri(ci, prev, first);
            }
            if (bottomCap && r0 > 1e-4f)
            {
                Vector3 bc = P(u, y0, v);
                int ci = V(bc, Vector3.down, col);
                int prev = -1, first = -1;
                for (int i = 0; i < sides; i++)
                {
                    float a = yaw0 + step * i;
                    int vi = V(P(u + (float)Math.Cos(a) * r0, y0, v + (float)Math.Sin(a) * r0), Vector3.down, col);
                    if (i == 0) first = vi;
                    if (prev >= 0) Tri(ci, vi, prev);
                    prev = vi;
                }
                Tri(ci, first, prev);
            }
        }

        public void Cone(float u, float y0, float v, float r, float h, int sides, Color col) { Cyl(u, y0, v, r, 0f, h, sides, col, col, true, 0f); }
        public void Cone(float u, float y0, float v, float r, float h, int sides, Color col, float yaw0) { Cyl(u, y0, v, r, 0f, h, sides, col, col, true, yaw0); }

        /// <summary>Low-poly foliage blob centred at (u, yc, v) with radius r.</summary>
        public void Blob(float u, float yc, float v, float r, Color col, Color topCol, int sides)
        {
            float h1 = r * 0.62f, h2 = r * 0.75f;
            Cyl(u, yc - h1, v, r * 0.52f, r, h1, sides, col, col);
            Cyl(u, yc, v, r, r * 0.5f, h2, sides, col, topCol);
        }

        /// <summary>Horizontal drum / wheel / disc between two local points (local coords).</summary>
        public void Drum(float u0, float y0, float v0, float u1, float y1, float v1, float r, int sides, Color side, Color cap)
        {
            Vector3 a = P(u0, y0, v0), b = P(u1, y1, v1);
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-5f) return;
            Vector3 ay = axis / len;
            Vector3 refv = Mathf.Abs(ay.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 ux = Vector3.Cross(ay, refv).normalized;
            Vector3 uz = Vector3.Cross(ay, ux).normalized;
            Vector3 mid = (a + b) * 0.5f;
            float step = (float)(TAU / sides);
            Vector3[] r0 = new Vector3[sides], r1 = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = step * i;
                Vector3 d = ux * (float)Math.Cos(ang) + uz * (float)Math.Sin(ang);
                r0[i] = a + d * r; r1[i] = b + d * r;
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                RawFace(r0[i], r0[j], r1[j], r1[i], mid, side);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                int c0 = V(a, -ay, cap), i0 = V(r0[i], -ay, cap), j0 = V(r0[j], -ay, cap); Tri(c0, i0, j0);
                int c1 = V(b, ay, cap), i1 = V(r1[i], ay, cap), j1 = V(r1[j], ay, cap); Tri(c1, i1, j1);
            }
        }

        /// <summary>Tapered limb / branch / lattice bar between two local points.</summary>
        public void Limb(float u0, float y0, float v0, float u1, float y1, float v1, float ra, float rb, int sides, Color col)
        {
            Vector3 a = P(u0, y0, v0), b = P(u1, y1, v1);
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-5f) return;
            Vector3 ay = axis / len;
            Vector3 refv = Mathf.Abs(ay.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 ux = Vector3.Cross(ay, refv).normalized;
            Vector3 uz = Vector3.Cross(ay, ux).normalized;
            Vector3 mid = (a + b) * 0.5f;
            float step = (float)(TAU / sides);
            Vector3[] r0 = new Vector3[sides], r1 = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = step * i;
                Vector3 d = ux * (float)Math.Cos(ang) + uz * (float)Math.Sin(ang);
                r0[i] = a + d * ra; r1[i] = b + d * rb;
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                RawFace(r0[i], r0[j], r1[j], r1[i], mid, col);
            }
        }

        /// <summary>Gable roof: eaves rectangle su x sv at y0, ridge height rh; ridge runs along u (north-south slopes) or along v.</summary>
        public void Gable(float u, float y0, float v, float su, float sv, float rh, Color roofCol, Color endCol, bool ridgeAlongU)
        {
            float hu = su * 0.5f, hv = sv * 0.5f;
            Vector3 ctr = P(u, y0 + rh * 0.25f, v);
            if (ridgeAlongU)
            {
                Vector3 a = P(u - hu, y0, v - hv), b = P(u + hu, y0, v - hv), c = P(u + hu, y0 + rh, v), d = P(u - hu, y0 + rh, v);
                RawFace(a, b, c, d, ctr, roofCol);
                Vector3 e = P(u + hu, y0, v + hv), f = P(u - hu, y0, v + hv), g = P(u - hu, y0 + rh, v), h = P(u + hu, y0 + rh, v);
                RawFace(e, f, g, h, ctr, roofCol);
                RawTri(P(u - hu, y0, v - hv), P(u - hu, y0, v + hv), P(u - hu, y0 + rh, v), ctr, endCol);
                RawTri(P(u + hu, y0, v - hv), P(u + hu, y0, v + hv), P(u + hu, y0 + rh, v), ctr, endCol);
                // small ridge cap
                Box(u, y0 + rh - 0.02f, v, su + 0.04f, 0.07f, 0.05f, endCol, endCol);
            }
            else
            {
                Vector3 a = P(u - hu, y0, v - hv), b = P(u - hu, y0, v + hv), c = P(u, y0 + rh, v + hv), d = P(u, y0 + rh, v - hv);
                RawFace(a, b, c, d, ctr, roofCol);
                Vector3 e = P(u + hu, y0, v + hv), f = P(u + hu, y0, v - hv), g = P(u, y0 + rh, v - hv), h = P(u, y0 + rh, v + hv);
                RawFace(e, f, g, h, ctr, roofCol);
                RawTri(P(u - hu, y0, v - hv), P(u + hu, y0, v - hv), P(u, y0 + rh, v - hv), ctr, endCol);
                RawTri(P(u - hu, y0, v + hv), P(u + hu, y0, v + hv), P(u, y0 + rh, v + hv), ctr, endCol);
                Box(u, y0 + rh - 0.02f, v, 0.07f, sv + 0.04f, 0.05f, endCol, endCol);
            }
        }

        /// <summary>Sloped rectangular panel (solar panel, sign, ramp) spanning u0..u1 at v0..v1 with heights yA at v0 and yB at v1.</summary>
        public void Slope(float u0, float u1, float v0, float v1, float yA, float yB, Color col, Color edge)
        {
            Vector3 a = P(u0, yB, v1), b = P(u1, yB, v1), c = P(u1, yA, v0), d = P(u0, yA, v0);
            Vector3 n = D(0f, 1f, (yB - yA) / Mathf.Max(0.01f, v1 - v0) * -1f);
            if (n.y < 0f) n = -n;
            QuadN(a, b, c, d, n, col);
            if (edge.a > 0.5f)
            {
                Vector3 off = D(0f, -0.035f, 0f) * 0.01f;
                QuadN(a + off, b + off, c + off, d + off, -n, edge);
            }
        }

        public Mesh ToMesh(string name)
        {
            Mesh m = new Mesh();
            m.name = name;
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0, true);
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>
    /// Recovery Tide procedural model library (R13 rebuild, GDD 13.2/13.3). All models are static vertex-coloured
    /// flat-shaded low-poly meshes (RecoveryTide/VertexLit). Partial across WorldModels.cs (core + primitives),
    /// WorldModelsBuildings.cs, WorldModelsUnits.cs, WorldModelsSites.cs and WorldModelsNature.cs.
    /// Local space: origin = footprint centre at ground, +u east, +v south, y up. Build* methods return a fresh local
    /// mesh; Add* draw through a MeshBuilder at its current Set(tileX, tileY, baseY, rot, scale) placement.
    /// </summary>
    public static partial class WorldModels
    {
        // ---------------------------------------------------------------- palette (GDD 13.3)
        public static Color Hex(uint rgb) { return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f); }
        public static Color Mul(Color c, float f) { return new Color(Mathf.Clamp01(c.r * f), Mathf.Clamp01(c.g * f), Mathf.Clamp01(c.b * f), 1f); }
        public static Color Mix(Color a, Color b, float t) { return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f); }

        public static readonly Color Sand = Hex(0xD9C79A), Khaki = Hex(0xC9BC93), Olive = Hex(0x6E7A4A), OliveDk = Hex(0x4F5A36), OliveLt = Hex(0x8C9A5B);
        public static readonly Color Teal = Hex(0x3FA7A0), TealDk = Hex(0x2A7570), TealLt = Hex(0x63C4BC), Orange = Hex(0xE08A3C), OrangeDk = Hex(0xB3672A);
        public static readonly Color White = Hex(0xEDE6D2), Bone = Hex(0xD3CCB8), Cyan = Hex(0x5FC6D6), CyanDk = Hex(0x3A96A8), Green = Hex(0x7CD98E), GreenDk = Hex(0x4F9A62);
        public static readonly Color Red = Hex(0xE5604A), RedDk = Hex(0xB8443A), Amber = Hex(0xF2B84B), AmberDk = Hex(0xC98F2E), Gold = Hex(0xE3B94E);
        public static readonly Color Steel = Hex(0x8A8F86), SteelDk = Hex(0x5F6560), Blue = Hex(0x6FA8E0), BlueDk = Hex(0x3E6EA6), Gunmetal = Hex(0x4B5057), GunLt = Hex(0x676D76);
        public static readonly Color Rust = Hex(0x8C4A32), Crimson = Hex(0xB33A32), CrimsonDk = Hex(0x7E2A26), Ochre = Hex(0xC9953C);
        public static readonly Color Concrete = Hex(0xA9A698), ConcreteDk = Hex(0x7C7A70), Rock = Hex(0x6E6C6A), Asphalt = Hex(0x3E444C), AsphaltLt = Hex(0x4D535B);
        public static readonly Color RoofSlate = Hex(0x4B5660), Terracotta = Hex(0xB0603F), RoofBrown = Hex(0x6E4E3C), Wood = Hex(0x8A6A48), WoodDk = Hex(0x6A5038);
        public static readonly Color Trunk = Hex(0x5E4A36), Glass = Hex(0xBFE0EA), Window = Hex(0xFFE6A0), WindowDim = Hex(0x42525C), Tyre = Hex(0x24272B);
        public static readonly Color PineA = Hex(0x35503A), PineB = Hex(0x40603F), PineC = Hex(0x4C7048), LeafA = Hex(0x4F7A44), LeafB = Hex(0x5E8E4C), LeafC = Hex(0x72A258);
        public static readonly Color PalmA = Hex(0x4E8A4A), PalmB = Hex(0x66A455), DeadA = Hex(0x7A6C5C), DeadB = Hex(0x5E5348);
        public static readonly Color WallWarm = Hex(0xBDB6A2), WallCool = Hex(0xA9B0AC), WallDark = Hex(0x8E938C);
        // R13 extra palette
        public static readonly Color Snow = Hex(0xE6ECEE), SnowDk = Hex(0xC5D0D6), BirchBark = Hex(0xD8D0BC), BirchDk = Hex(0x4A443A);
        public static readonly Color AutumA = Hex(0xC4763A), AutumB = Hex(0xE0A343), AutumC = Hex(0x9A4A2E), LeafD = Hex(0x3A5E3E), LeafE = Hex(0x8CB85E);
        public static readonly Color CactusA = Hex(0x5E8B5A), CactusB = Hex(0x3E6443), CactusBloom = Hex(0xE88AA0), DryGrass = Hex(0xB9A96A);
        public static readonly Color Copper = Hex(0xB87333), CopperDk = Hex(0x8A5226), NavyDk = Hex(0x2E4460), HazardY = Hex(0xF2C53D), HazardK = Hex(0x2A2C2E);
        public static readonly Color GlassBlue = Hex(0x9CC4DA), GlassDark = Hex(0x33474F), Aqua = Hex(0x6FD8C8), SlateDk = Hex(0x3A434C), Ice = Hex(0xCFE8EE);

        // ---------------------------------------------------------------- materials
        public static Shader VertexShader()
        {
            Shader sh = Resources.Load<Shader>("RTShaders/RTVertexLit");
            if (sh == null) sh = Shader.Find("RecoveryTide/VertexLit");
            return sh;
        }
        public static Shader LitTextureShader()
        {
            Shader sh = Resources.Load<Shader>("RTShaders/RTLitTexture");
            if (sh == null) sh = Shader.Find("RecoveryTide/LitTexture");
            return sh;
        }

        /// <summary>Shared VertexLit material instance (Resources/RTMaterials/VertexLit or a new material from the Resources shader).</summary>
        public static Material CreateVertexMaterial()
        {
            Material src = Resources.Load<Material>("RTMaterials/VertexLit");
            Material m = src != null ? new Material(src) : (VertexShader() != null ? new Material(VertexShader()) : null);
            if (m != null && m.HasProperty("_Tint")) m.SetColor("_Tint", Color.white);
            return m;
        }

        /// <summary>Ground material instance (Resources/RTMaterials/GroundLit or a new material from the Resources shader) with _MainTex = tex.</summary>
        public static Material CreateGroundMaterial(Texture2D tex)
        {
            Material src = Resources.Load<Material>("RTMaterials/GroundLit");
            Material m = src != null ? new Material(src) : (LitTextureShader() != null ? new Material(LitTextureShader()) : null);
            if (m != null)
            {
                if (m.HasProperty("_Tint")) m.SetColor("_Tint", Color.white);
                if (tex != null && m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            return m;
        }

        public static GameObject MakeMeshObject(string name, Mesh mesh, Material mat, Transform parent, bool castShadows, bool receiveShadows)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = receiveShadows;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        public static MeshBuilder NewLocal() { MeshBuilder m = new MeshBuilder(); m.Reset(); return m; }

        // ================================================================ SHARED PRIMITIVES (all model groups)
        static void Slab(MeshBuilder m, float y, float half, Color col)
        {
            m.Box(0f, 0f, 0f, half * 2f, half * 2f, y, col, Mul(col, 1.06f), Mul(col, 0.85f));
        }
        static void Slab2(MeshBuilder m, float y, float halfU, float halfV, Color col)
        {
            m.Box(0f, 0f, 0f, halfU * 2f, halfV * 2f, y, col, Mul(col, 1.06f), Mul(col, 0.85f));
        }

        /// <summary>Row of n windows on the +v (south) face: each w wide, h tall, first centre u0, step du.</summary>
        static void WinRow(MeshBuilder m, float u0, float du, int n, float y, float v, float w, float h, Color c)
        {
            for (int i = 0; i < n; i++) m.Box(u0 + du * i, y, v, w, 0.06f, h, c);
        }
        /// <summary>Windows on a +u (east) or -u (west) face: thin in u, spread along v.</summary>
        static void WinRowV(MeshBuilder m, float u, float v0, float dv, int n, float y, float w, float h, Color c)
        {
            for (int i = 0; i < n; i++) m.Box(u, y, v0 + dv * i, 0.06f, w, h, c, c);
        }
        /// <summary>Back wall windows (on the -v north face): thin in v.</summary>
        static void WinRowN(MeshBuilder m, float u0, float du, int n, float y, float v, float w, float h, Color c)
        {
            for (int i = 0; i < n; i++) m.Box(u0 + du * i, y, v, w, 0.06f, h, c);
        }
        /// <summary>Window grid on the +v face: cols x rows with frame sills.</summary>
        static void WinGrid(MeshBuilder m, float uC, float vFace, float span, int cols, int rows, float y0, float dy, float w, float h, Color c, Color sill)
        {
            float du = cols > 1 ? span / (cols - 1) : 0f;
            for (int r = 0; r < rows; r++)
            {
                float y = y0 + r * dy;
                for (int i = 0; i < cols; i++)
                {
                    float u = uC - span * 0.5f + du * i;
                    m.Box(u, y, vFace, w, 0.06f, h, c);
                    m.Box(u, y - 0.025f, vFace + 0.01f, w + 0.06f, 0.07f, 0.03f, sill, sill);
                }
            }
        }
        /// <summary>Window grid on a side face (+u): thin in u.</summary>
        static void WinGridV(MeshBuilder m, float uFace, float vC, float span, int cols, int rows, float y0, float dy, float w, float h, Color c, Color sill)
        {
            float dv = cols > 1 ? span / (cols - 1) : 0f;
            for (int r = 0; r < rows; r++)
            {
                float y = y0 + r * dy;
                for (int i = 0; i < cols; i++)
                {
                    float v = vC - span * 0.5f + dv * i;
                    m.Box(uFace, y, v, 0.06f, w, h, c, c);
                    m.Box(uFace, y - 0.025f, v, 0.07f, w + 0.06f, 0.03f, sill, sill);
                }
            }
        }

        static void Beacon(MeshBuilder m, float u, float y, float v, Color col, float h)
        {
            m.Box(u, y, v, 0.24f, 0.24f, 0.06f, SteelDk, SteelDk);
            m.Cyl(u, y + 0.06f, v, 0.075f, 0.06f, h, 6, col, Mul(col, 1.15f));
            m.Box(u, y + 0.06f + h, v, 0.13f, 0.13f, 0.05f, Mul(col, 1.12f), Mul(col, 1.2f));
        }

        static void Flag(MeshBuilder m, float u, float y, float v, float h, Color col)
        {
            m.Cyl(u, y, v, 0.035f, 0.025f, h, 5, Bone, Bone);
            m.Box(u + 0.02f + 0.15f, y + h - 0.27f, v, 0.3f, 0.035f, 0.2f, col, Mul(col, 1.12f));
            m.Box(u + 0.02f + 0.15f, y + h - 0.27f, v + 0.005f, 0.3f, 0.04f, 0.045f, Mul(col, 0.8f), Mul(col, 0.8f));
        }

        /// <summary>Four-leg lattice mast (radio / relay tower) from a square base half-size r0 to top r1 over height h.</summary>
        static void Lattice(MeshBuilder m, float u, float y0, float v, float r0, float r1, float h, int levels, Color col, Color brace)
        {
            float[] sx = { -1f, 1f, 1f, -1f }, sz = { -1f, -1f, 1f, 1f };
            for (int s = 0; s < 4; s++)
                m.Limb(u + sx[s] * r0, y0, v + sz[s] * r0, u + sx[s] * r1, y0 + h, v + sz[s] * r1, 0.035f, 0.026f, 4, col);
            float lh = h / levels;
            for (int l = 0; l <= levels; l++)
            {
                float t = l / (float)levels, y = y0 + l * lh, r = r0 + (r1 - r0) * t;
                m.Limb(u - r, y, v - r, u + r, y, v - r, 0.018f, 0.018f, 4, brace);
                m.Limb(u + r, y, v - r, u + r, y, v + r, 0.018f, 0.018f, 4, brace);
                m.Limb(u + r, y, v + r, u - r, y, v + r, 0.018f, 0.018f, 4, brace);
                m.Limb(u - r, y, v + r, u - r, y, v - r, 0.018f, 0.018f, 4, brace);
                if (l < levels)
                {
                    float r2 = r0 + (r1 - r0) * ((l + 1) / (float)levels), y2 = y + lh;
                    m.Limb(u - r, y, v - r, u + r2, y2, v - r2, 0.014f, 0.014f, 4, brace);
                    m.Limb(u + r, y, v + r, u - r2, y2, v + r2, 0.014f, 0.014f, 4, brace);
                }
            }
        }

        /// <summary>Parabolic comms dish aimed up/out (+v tilt), mounted on a short pole.</summary>
        static void Dish(MeshBuilder m, float u, float y, float v, float r, Color dishCol, Color backCol)
        {
            m.Cyl(u, y, v, 0.05f, 0.04f, r * 0.9f, 5, SteelDk, SteelDk);
            m.Drum(u, y + r * 0.9f, v - r * 0.15f, u, y + r * 1.22f, v + r * 0.42f, r, 10, dishCol, backCol);
            m.Limb(u, y + r * 1.2f, v + r * 0.4f, u, y + r * 1.38f, v + r * 0.7f, 0.02f, 0.012f, 4, SteelDk);
        }

        /// <summary>Hipped roof over a rectangular footprint su x sv, ridge height h (ridge shortened by hip).</summary>
        static void HipRoof(MeshBuilder m, float u, float y0, float v, float su, float sv, float h, Color roof, Color ridgeCol, bool ridgeAlongU, float hip = 0.5f)
        {
            float hu = su * 0.5f, hv = sv * 0.5f;
            Vector3 ctr = m.P(u, y0 + h * 0.25f, v);
            if (ridgeAlongU)
            {
                float rx = Mathf.Max(0.02f, hu - hv * hip);
                Vector3 r0 = m.P(u - rx, y0 + h, v), r1 = m.P(u + rx, y0 + h, v);
                Vector3 a = m.P(u - hu, y0, v - hv), b = m.P(u + hu, y0, v - hv), c = m.P(u + hu, y0, v + hv), d = m.P(u - hu, y0, v + hv);
                m.RawFace(a, b, r1, r0, ctr, roof);                    // north slope
                m.RawFace(d, c, r1, r0, ctr, Mul(roof, 1.08f));        // south slope
                m.RawTri(d, a, r0, ctr, ridgeCol); m.RawTri(b, c, r1, ctr, ridgeCol);
                m.Box(u, y0 + h - 0.03f, v, rx * 2f + 0.08f, 0.07f, 0.05f, ridgeCol, ridgeCol);
            }
            else
            {
                float rz = Mathf.Max(0.02f, hv - hu * hip);
                Vector3 r0 = m.P(u, y0 + h, v - rz), r1 = m.P(u, y0 + h, v + rz);
                Vector3 a = m.P(u - hu, y0, v - hv), b = m.P(u + hu, y0, v - hv), c = m.P(u + hu, y0, v + hv), d = m.P(u - hu, y0, v + hv);
                m.RawFace(a, d, r1, r0, ctr, roof);                    // west slope
                m.RawFace(c, b, r0, r1, ctr, Mul(roof, 1.08f));        // east slope
                m.RawTri(a, b, r0, ctr, ridgeCol); m.RawTri(d, c, r1, ctr, ridgeCol);
                m.Box(u, y0 + h - 0.03f, v, 0.07f, rz * 2f + 0.08f, 0.05f, ridgeCol, ridgeCol);
            }
        }

        /// <summary>Small leaning canopy / awning attached to a wall face (thin slab + two brackets).</summary>
        static void Awning(MeshBuilder m, float u, float y, float v, float su, float sv, Color col, Color under)
        {
            m.Box(u, y, v, su, sv, 0.055f, col, Mul(col, 1.1f), under);
            m.Box(u - su * 0.42f, y - 0.05f, v + sv * 0.35f, 0.05f, 0.05f, 0.2f, SteelDk, SteelDk);
            m.Box(u + su * 0.42f, y - 0.05f, v + sv * 0.35f, 0.05f, 0.05f, 0.2f, SteelDk, SteelDk);
        }

        /// <summary>Tilted solar panel array (su x sv) on a short frame, facing +v.</summary>
        static void Solar(MeshBuilder m, float u, float y, float v, float su, float sv, Color col, Color frame)
        {
            float hu = su * 0.5f, hv = sv * 0.5f, rise = sv * 0.32f;
            Vector3 a = m.P(u - hu, y + rise, v - hv), b = m.P(u + hu, y + rise, v - hv), c = m.P(u + hu, y, v + hv), d = m.P(u - hu, y, v + hv);
            Vector3 n = m.D(0f, sv, -rise); if (n.y < 0f) n = -n;
            m.QuadN(a, b, c, d, n, col);
            m.QuadN(a + m.D(0f, -0.03f, 0f) * 0.02f, b + m.D(0f, -0.03f, 0f) * 0.02f, c + m.D(0f, -0.03f, 0f) * 0.02f, d + m.D(0f, -0.03f, 0f) * 0.02f, -n, frame);
            m.Box(u - hu * 0.8f, y - rise, v - hv * 0.6f, 0.05f, 0.05f, rise + 0.03f, frame, frame);
            m.Box(u + hu * 0.8f, y - rise, v - hv * 0.6f, 0.05f, 0.05f, rise + 0.03f, frame, frame);
        }

        /// <summary>Vertical storage tank with two hoops, body colour and cap.</summary>
        static void Tank(MeshBuilder m, float u, float y, float v, float r, float h, Color body, Color band, Color cap, int sides, float bandFrac = 0.55f)
        {
            m.Cyl(u, y, v, r, r, h, sides, body, cap);
            m.Cyl(u, y + h * bandFrac - 0.05f, v, r + 0.015f, r + 0.015f, 0.09f, sides, band, band);
            m.Cyl(u, y + h - 0.08f, v, r + 0.012f, r + 0.012f, 0.07f, sides, Mul(band, 0.85f), Mul(band, 0.85f));
            m.Cyl(u, y + h, v, r * 0.3f, r * 0.24f, 0.09f, 6, band, cap);
        }

        /// <summary>Wooden/metal supply crate.</summary>
        static void Crate(MeshBuilder m, float u, float y, float v, float s, Color body, Color trim, float yaw = 0f)
        {
            if (Mathf.Abs(yaw) < 1e-4f)
            {
                m.Box(u, y, v, s, s, s * 0.86f, body, Mul(body, 1.1f), body);
                m.Box(u, y + s * 0.34f, v, s + 0.03f, s + 0.03f, s * 0.1f, trim, trim, trim);
                m.Box(u, y, v, s * 0.16f, s * 1.02f, s * 0.87f, trim, trim, trim);
            }
            else
                m.BoxR(u, y, v, s, s, s * 0.86f, yaw, body, Mul(body, 1.1f), body);
        }

        /// <summary>Row / ring of sandbags around a footprint corner or edge (each bag a small rounded box).</summary>
        static void Sandbags(MeshBuilder m, float u, float y, float v, float su, float sv, int count, bool alongU, Color bag, Color bagDk)
        {
            for (int i = 0; i < count; i++)
            {
                float t = count > 1 ? i / (float)(count - 1) - 0.5f : 0f;
                float bu = alongU ? u + t * su : u, bv = alongU ? v : v + t * sv;
                float layer = (i & 1) == 0 ? 0f : 1f;
                m.Box(bu, y + layer * 0.105f, bv, 0.24f, 0.2f, 0.12f, bag, Mul(bag, 1.08f), bagDk);
            }
        }

        /// <summary>Stack of pallets/crates at a world detail prop or yard.</summary>
        static void Pallet(MeshBuilder m, float u, float y, float v, float su, float sv, Color body, Color trim)
        {
            m.Box(u, y, v, su, sv, 0.06f, WoodDk, Wood);
            m.Box(u - su * 0.38f, y, v, 0.07f, sv, 0.07f, WoodDk, WoodDk);
            m.Box(u + su * 0.38f, y, v, 0.07f, sv, 0.07f, WoodDk, WoodDk);
            m.Box(u, y + 0.06f, v, su * 0.86f, sv * 0.86f, 0.18f, body, trim);
            m.Box(u, y + 0.2f, v, su * 0.9f, sv * 0.9f, 0.05f, trim, trim);
        }

        /// <summary>Upright fuel drum.</summary>
        static void DrumBarrel(MeshBuilder m, float u, float y, float v, Color col, Color band)
        {
            m.Cyl(u, y, v, 0.13f, 0.13f, 0.32f, 8, col, Mul(col, 1.08f));
            m.Cyl(u, y + 0.1f, v, 0.14f, 0.14f, 0.04f, 8, band, band);
            m.Cyl(u, y + 0.22f, v, 0.14f, 0.14f, 0.04f, 8, band, band);
        }

        /// <summary>Wheel mounted along the u axis (vehicle side wheels): (u,y,v) centre, radius r, thickness w.</summary>
        static void WheelU(MeshBuilder m, float u, float y, float v, float r, float w, Color tyre, Color hub)
        {
            m.Drum(u - w * 0.5f, y, v, u + w * 0.5f, y, v, r, 10, tyre, tyre);
            m.Drum(u - w * 0.56f, y, v, u + w * 0.56f, y, v, r * 0.45f, 8, hub, hub);
        }

        /// <summary>Simple ladder leaning on a wall at u (rungs along y).</summary>
        static void Ladder(MeshBuilder m, float u, float y0, float v, float w, float h, Color col)
        {
            m.Box(u - w * 0.5f, y0, v, 0.035f, 0.035f, h, col, col);
            m.Box(u + w * 0.5f, y0, v, 0.035f, 0.035f, h, col, col);
            int rungs = Mathf.Max(2, (int)(h / 0.16f));
            for (int i = 0; i < rungs; i++) m.Box(u, y0 + 0.1f + i * (h - 0.14f) / (rungs - 1), v, w, 0.03f, 0.03f, col, col);
        }

        /// <summary>Concrete entrance steps rising toward -v (top at y0+h).</summary>
        static void Steps(MeshBuilder m, float u, float y0, float vFront, float w, float depth, float h, int n, Color col)
        {
            for (int i = 0; i < n; i++)
            {
                float t = (i + 1) / (float)n;
                m.Box(u, y0 + h * (i / (float)n), vFront - depth * 0.5f + depth * 0.5f * (1f - t), w, depth * (1f - t) + 0.06f, h / n, col, Mul(col, 1.08f), Mul(col, 0.85f));
            }
        }

        /// <summary>Low planter box with shrub rows.</summary>
        static void Planter(MeshBuilder m, float u, float y, float v, float su, float sv, Color box, Color leaf)
        {
            m.Box(u, y, v, su, sv, 0.12f, box, Mul(box, 1.08f));
            m.Box(u, y + 0.12f, v, su * 0.82f, sv * 0.78f, 0.07f, DryGrass, DryGrass);
            m.Blob(u, y + 0.26f, v, Mathf.Min(su, sv) * 0.36f, leaf, Mul(leaf, 1.18f), 6);
        }
    }
}

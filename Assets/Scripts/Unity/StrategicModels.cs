using System;
using UnityEngine;
using RecoveryTide.Core;

namespace RecoveryTide.Unity
{
    /// <summary>
    /// R14 strategic-tier marker models used by StrategicView boards (board-space coordinates: bx right, by north/up-screen, y up).
    ///  - Regional zones: miniature settlement models per zone kind (metro city, town, rural farmstead, industrial plant) tinted by
    ///    zone state (Locked / Unentered / Expedition / Operation / Active / Secured / Contested) with state rings and lit windows.
    ///  - Regional + national markers: region citadel totems, capital crown pins, major-city pins, regional hub models, the national
    ///    command tower (natcap/hq via WorldModels) on the national plaza, continental country capitals and the coalition table.
    ///  - Global markers: per-country models for Recovery-controlled (teal/gold citadel), non-controlled (sand outpost) and
    ///    Directorate-aligned enemy countries (gunmetal/crimson fortress), plus continent relief (mountains, forest, river).
    /// Builders set MeshBuilder.Set(...) for a local frame and call mb.Reset() before returning.
    /// </summary>
    public static class StrategicModels
    {
        static Color Hex(uint rgb) { return WorldModels.Hex(rgb); }
        static Color Mul(Color c, float f) { return WorldModels.Mul(c, f); }
        static Color Mix(Color a, Color b, float t) { return WorldModels.Mix(a, b, t); }

        static int Hash(int a, int b)
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return (int)(h & 0x7fffffff);
        }

        struct Pal
        {
            public Color pad, road, wall, roof, roof2, win, accent, smoke, flat, tree;
            public bool lit, muted;
        }

        static Pal MakePal(string state, string biome)
        {
            Pal p = new Pal();
            p.lit = false; p.muted = false; p.tree = Hex(0x4F7A44);
            switch (state)
            {
                case "Locked":
                    p.pad = Hex(0x1F2521); p.road = Hex(0x1A201C); p.wall = Hex(0x3A443F); p.roof = Hex(0x2C3530); p.win = Hex(0x52625A); p.accent = Hex(0x5A665C); p.smoke = Hex(0x3A423E); p.flat = Hex(0x323B36); p.roof2 = Hex(0x2E3833); p.muted = true; break;
                case "Unentered":
                    p.pad = Hex(0x484436); p.road = Hex(0x6E6A5A); p.wall = Hex(0xC6B58E); p.roof = Hex(0x84765E); p.win = Hex(0x8E8666); p.accent = Hex(0xD9C79A); p.smoke = Hex(0x6E6858); p.flat = Hex(0xB3A480); p.roof2 = Hex(0x7A6E58); p.muted = true; break;
                case "Expedition": case "Operation":
                    p.pad = Hex(0x4C4838); p.road = Hex(0x7E7A68); p.wall = Hex(0xCFBC93); p.roof = Hex(0x8E7C5E); p.win = Hex(0xF2C56A); p.accent = Hex(0xF2B84B); p.smoke = Hex(0x7A7464); p.flat = Hex(0xBBA982); p.roof2 = Hex(0x7E6E56); p.lit = true; break;
                case "Secured":
                    p.pad = Hex(0x3A5843); p.road = Hex(0x8E928A); p.wall = Hex(0xD8D1BC); p.roof = Hex(0x4E5A64); p.win = Hex(0xFFE6A0); p.accent = Hex(0x7CD98E); p.smoke = Hex(0x8A9088); p.flat = Hex(0xC6BEAA); p.roof2 = Hex(0xA05A3C); p.lit = true; p.tree = Hex(0x5E8E52); break;
                case "Contested":
                    p.pad = Hex(0x4A342C); p.road = Hex(0x5A5852); p.wall = Hex(0x9A8F80); p.roof = Hex(0x4A403C); p.win = Hex(0x6E5C50); p.accent = Hex(0xE5604A); p.smoke = Hex(0x4E4A46); p.flat = Hex(0x867C6E); p.roof2 = Hex(0x5A443C); p.tree = Hex(0x5A6A4A); break;
                default: // Active
                    p.pad = Hex(0x45523F); p.road = Hex(0x7E8078); p.wall = Hex(0xC4BBA4); p.roof = Hex(0x56606A); p.win = Hex(0x9FB6A6); p.accent = Hex(0x5FC6D6); p.smoke = Hex(0x7A7E78); p.flat = Hex(0xB2AA96); p.roof2 = Hex(0x8E563C); p.tree = Hex(0x4F7A44); break;
            }
            if (!p.muted && biome != null)
            {
                if (biome == "arid") { p.wall = Mix(p.wall, Hex(0xC9AA7E), 0.4f); p.roof = Mix(p.roof, Hex(0x9C7E58), 0.35f); p.tree = Hex(0x8A8B55); }
                else if (biome == "tropical") { p.roof = Mix(p.roof, Hex(0x8A5438), 0.4f); p.wall = Mix(p.wall, Hex(0xCDB58A), 0.25f); p.tree = Hex(0x4E8A4A); }
                else if (biome == "cold_temperate") { p.roof = Mix(p.roof, Hex(0x46525E), 0.35f); p.tree = Hex(0x40604A); }
            }
            return p;
        }

        // ================================================================ low-level helpers (local frame)
        static void Ring(MeshBuilder mb, float cx, float cz, float r0, float r1, float y, Color col, int segs, float a0, float a1)
        {
            for (int i = 0; i < segs; i++)
            {
                float t0 = a0 + (a1 - a0) * i / segs, t1 = a0 + (a1 - a0) * (i + 1) / segs;
                float c0 = Mathf.Cos(t0), s0 = Mathf.Sin(t0), c1 = Mathf.Cos(t1), s1 = Mathf.Sin(t1);
                mb.QuadN(mb.P(cx + c0 * r0, y, cz + s0 * r0), mb.P(cx + c0 * r1, y, cz + s0 * r1), mb.P(cx + c1 * r1, y, cz + s1 * r1), mb.P(cx + c1 * r0, y, cz + s1 * r0), Vector3.up, col);
            }
        }

        /// <summary>Board-space state ring around a board point (placed at y, radii in board units).</summary>
        public static void GroundRing(MeshBuilder mb, double bx, double by, double y, double r0, double r1, Color col)
        {
            mb.Set((float)bx, (float)by, (float)y, 0f, 1f);
            Ring(mb, 0f, 0f, (float)r0, (float)r1, 0f, col, 28, 0f, 6.2832f);
            mb.Reset();
        }

        static void MiniTree(MeshBuilder mb, float u, float v, float h, Color leaf, Color leafTop)
        {
            mb.Cyl(u, 0.05f, v, h * 0.09f, h * 0.06f, h * 0.35f, 4, Hex(0x5E4A36), Hex(0x5E4A36));
            mb.Cone(u, 0.05f + h * 0.3f, v, h * 0.34f, h * 0.5f, 6, leaf);
            mb.Cone(u, 0.05f + h * 0.56f, v, h * 0.24f, h * 0.44f, 6, leafTop);
        }

        static void House(MeshBuilder mb, float u, float v, float w, float d, float h, float yaw, Pal p, bool lit, Color roofCol)
        {
            mb.BoxR(u, 0.05f, v, w, d, h, yaw, p.wall, Mul(p.wall, 1.05f), Mul(p.wall, 0.82f));
            float r = Mathf.Max(w, d) * 0.64f;
            mb.Cyl(u, 0.05f + h, v, r, 0.01f, h * 0.72f, 4, roofCol, Mul(roofCol, 1.14f), false, yaw + 0.785398f);
            if (lit) mb.BoxR(u, 0.05f + h * 0.35f, v + d * 0.5f + 0.05f, w * 0.3f, 0.08f, h * 0.3f, yaw, p.win, p.win, p.win);
            else mb.BoxR(u, 0.05f + h * 0.35f, v + d * 0.5f + 0.05f, w * 0.3f, 0.08f, h * 0.28f, yaw, Mul(p.wall, 0.68f), Mul(p.wall, 0.68f), Mul(p.wall, 0.68f));
        }

        static void WinBands(MeshBuilder mb, float u, float v, float w, float d, float h, float y0, Pal p, bool lit, float rowStep, float bandH, int mode)
        {
            int rows = Mathf.Max(1, Mathf.FloorToInt(h / rowStep));
            for (int r = 0; r < rows; r++)
            {
                float y = y0 + rowStep * 0.45f + r * (h - rowStep * 0.5f) / Mathf.Max(1, rows);
                bool on = lit ? (mode >= 2 ? ((r + (int)(u + v * 0.5f)) & 1) == 0 : (r & 1) == 0) : (mode >= 3 && (r & 1) == 1);
                Color c = on ? p.win : Mul(p.wall, 0.72f);
                mb.Box(u, y, v + d * 0.5f + 0.03f, w * 0.78f, 0.1f, Mathf.Min(bandH, h * 0.2f), c, c);
                mb.Box(u + w * 0.5f + 0.03f, y, v, 0.1f, d * 0.7f, Mathf.Min(bandH, h * 0.2f), c, c);
                mb.Box(u - w * 0.5f - 0.03f, y, v, 0.1f, d * 0.7f, Mathf.Min(bandH, h * 0.2f), c, c);
            }
        }

        static void Tower(MeshBuilder mb, float u, float v, float w, float d, float h, float y0, Pal p, int style, bool lit)
        {
            if (style == 0)
            {
                mb.Box(u, y0, v, w, d, h, p.wall, p.flat, Mul(p.wall, 0.8f));
                WinBands(mb, u, v, w, d, h, y0, p, lit, Mathf.Max(3.2f, h * 0.2f), 1.5f, 2);
                mb.Box(u, y0 + h, v, w * 0.5f, d * 0.5f, h * 0.1f, p.roof, p.roof);
                return;
            }
            if (style == 3)
            {
                float r = Mathf.Min(w, d) * 0.5f;
                mb.Cyl(u, y0, v, r, r * 0.82f, h * 0.86f, 8, p.wall, p.flat);
                mb.Cyl(u, y0 + h * 0.5f, v, r * 0.95f, r * 0.9f, h * 0.06f, 8, p.roof, p.roof);
                mb.Cyl(u, y0 + h * 0.86f, v, r * 0.82f, r * 0.62f, h * 0.1f, 8, p.roof, p.flat);
                mb.Cyl(u, y0 + h * 0.96f, v, r * 0.16f, r * 0.08f, h * 0.16f, 5, p.roof, p.accent);
                if (lit) mb.Cyl(u, y0 + h * 0.3f, v, r * 0.9f, r * 0.86f, h * 0.045f, 8, p.win, p.win);
                return;
            }
            if (style == 2)
            {
                // slab block with roof plant + lit central strip
                mb.Box(u, y0, v, w, d, h * 0.82f, p.wall, p.flat, Mul(p.wall, 0.8f));
                WinBands(mb, u, v, w, d, h * 0.82f, y0, p, lit, Mathf.Max(3.0f, h * 0.16f), 1.5f, 2);
                mb.Box(u, y0 + h * 0.82f, v, w * 0.72f, d * 0.72f, h * 0.1f, p.roof, Mul(p.roof, 1.1f));
                mb.Box(u, y0 + h * 0.92f, v, w * 0.3f, d * 0.3f, h * 0.08f, p.flat, p.flat);
                if (lit) mb.Box(u, y0 + h * 0.1f, v + d * 0.5f + 0.04f, w * 0.24f, 0.12f, h * 0.68f, p.win, p.win);
                return;
            }
            // style 1: setback hero tower with crown + spire
            float h1 = h * 0.56f, h2 = h * 0.26f, h3 = h * 0.18f;
            mb.Box(u, y0, v, w, d, h1, p.wall, p.flat, Mul(p.wall, 0.8f));
            WinBands(mb, u, v, w, d, h1, y0, p, lit, Mathf.Max(3.2f, h1 * 0.18f), 1.6f, 3);
            mb.Box(u, y0 + h1, v, w * 0.72f, d * 0.72f, h2, p.wall, p.flat, Mul(p.wall, 0.8f));
            mb.Box(u, y0 + h1, v, w * 0.78f, d * 0.78f, h2 * 0.14f, p.roof, p.roof);
            mb.Box(u, y0 + h1 + h2, v, w * 0.44f, d * 0.44f, h3, p.wall, p.roof, Mul(p.wall, 0.8f));
            mb.Box(u, y0 + h1 + h2 + h3, v, w * 0.5f, d * 0.5f, h3 * 0.14f, p.roof, Mul(p.roof, 1.12f));
            if (lit) mb.Box(u, y0 + h1 + h2 + 0.02f, v + d * 0.22f + 0.04f, w * 0.2f, 0.1f, h3 * 0.62f, p.win, p.win);
            mb.Cyl(u, y0 + h1 + h2 + h3 + h3 * 0.1f, v, Mathf.Min(w, d) * 0.07f, Mathf.Min(w, d) * 0.03f, h * 0.24f, 5, p.roof, p.accent);
            if (lit) mb.Cone(u, y0 + h + h * 0.08f, v, Mathf.Min(w, d) * 0.09f, h * 0.1f, 5, p.accent);
        }

        // ================================================================ SETTLEMENT MARKERS (zone kind + state)
        public static void Settlement(MeshBuilder mb, double bx, double by, double baseY, double size, string kind, string state, string biome, int popInit, int seed)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, 1f);
            Pal p = MakePal(state, biome);
            float r = (float)size;
            bool locked = state == "Locked";
            bool contested = state == "Contested";
            switch (kind)
            {
                case "metro": CitySettlement(mb, p, r, popInit, seed, state, locked, contested); break;
                case "rural": RuralSettlement(mb, p, r, seed, state, locked, contested); break;
                case "industrial": IndustrialSettlement(mb, p, r, seed, state, locked, contested); break;
                default: TownSettlement(mb, p, r, seed, state, locked, contested); break;
            }
            mb.Reset();
        }

        static void StateRing(MeshBuilder mb, Pal p, float r, string state)
        {
            if (state == "Locked")
            {
                for (int i = 0; i < 12; i++) if ((i & 1) == 0) Ring(mb, 0f, 0f, r * 1.02f, r * 1.07f, 0.1f, Hex(0x5A665C), 1, i * 0.5236f, i * 0.5236f + 0.3f);
                return;
            }
            if (state == "Secured") { Ring(mb, 0f, 0f, r * 1.03f, r * 1.1f, 0.14f, Hex(0x3FB866), 28, 0f, 6.2832f); return; }
            if (state == "Contested") { Ring(mb, 0f, 0f, r * 1.03f, r * 1.11f, 0.14f, Hex(0xE5604A), 28, 0f, 6.2832f); return; }
            if (state == "Expedition" || state == "Operation")
            {
                for (int i = 0; i < 12; i++) { float a = i * 0.5236f; Ring(mb, 0f, 0f, r * 1.02f, r * 1.1f, 0.13f, Hex(0xE09A1E), 3, a, a + 0.3f); }
                return;
            }
            if (state == "Active") { Ring(mb, 0f, 0f, r * 1.03f, r * 1.07f, 0.12f, Hex(0x2FB0C6), 20, 0f, 6.2832f); return; }
            // Unentered: faint dashed sand ring
            for (int i = 0; i < 16; i++) if ((i & 1) == 0) Ring(mb, 0f, 0f, r * 1.0f, r * 1.04f, 0.1f, Hex(0xB7A67C), 2, i * 0.3927f, i * 0.3927f + 0.2f);
        }

        static void CitySettlement(MeshBuilder mb, Pal p, float r, int pop, int seed, string state, bool locked, bool contested)
        {
            float tall = Mathf.Clamp((pop - 1200f) / 4200f, 0.35f, 1.0f);
            if (locked) tall *= 0.5f;
            // ground disc + ring road + inner block + crisscross avenues
            mb.Cyl(0f, 0f, 0f, r * 1.02f, r * 0.97f, 0.07f, 12, p.pad, Mul(p.pad, 1.08f));
            mb.Cyl(0f, 0.07f, 0f, r * 0.86f, r * 0.84f, 0.025f, 14, Mul(p.road, 0.82f), p.road);
            mb.Cyl(0f, 0.07f, 0f, r * 0.62f, r * 0.61f, 0.02f, 12, p.pad, Mul(p.pad, 1.06f));
            mb.Box(0f, 0.09f, 0f, r * 1.7f, r * 0.075f, 0.02f, p.road, p.road);
            mb.Box(0f, 0.09f, 0f, r * 0.075f, r * 1.7f, 0.02f, p.road, p.road);
            mb.Box(0.42f * r, 0.09f, 0f, r * 0.05f, r * 0.9f, 0.02f, Mul(p.road, 0.92f), Mul(p.road, 0.92f));
            mb.Box(-0.42f * r, 0.09f, 0f, r * 0.05f, r * 0.9f, 0.02f, Mul(p.road, 0.92f), Mul(p.road, 0.92f));
            StateRing(mb, p, r, state);
            // central hero tower
            float h0 = r * (0.86f + 0.62f * tall);
            Tower(mb, 0f, 0f, r * 0.36f, r * 0.36f, h0, 0.11f, p, 1, p.lit);
            // ring of high/mid rises
            int blocks = locked ? 4 : 7;
            int skip = contested ? Math.Max(0, seed % blocks) : -1;
            for (int i = 0; i < blocks; i++)
            {
                if (i == skip) continue;
                float a = i * (6.2832f / blocks) + (seed % 11) * 0.07f;
                float rr = r * ((i & 1) == 0 ? 0.54f : 0.64f);
                float u = Mathf.Cos(a) * rr, v = Mathf.Sin(a) * rr;
                int s = Hash(seed, i) % 3;
                float h = r * (0.48f + 0.5f * tall + 0.14f * s);
                float w = r * (0.27f + 0.05f * s);
                Tower(mb, u, v, w, w * (0.84f + 0.1f * (s & 1)), h, 0.11f, p, s == 0 ? 2 : (s == 1 ? 0 : 3), p.lit && ((i & 1) == 0 || state == "Secured"));
            }
            // low corner blocks
            for (int i = 0; i < 4; i++)
            {
                float a = 0.7854f + i * 1.5708f;
                float rr = r * 0.72f;
                Tower(mb, Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, r * 0.22f, r * 0.2f, r * (0.22f + 0.08f * (i & 1)), 0.1f, p, 0, p.lit && state == "Secured");
            }
            // contested: collapsed block + smoke columns
            if (contested)
            {
                float cu = r * 0.4f, cv = -r * 0.36f;
                mb.BoxR(cu, 0.1f, cv, r * 0.34f, r * 0.28f, r * 0.16f, 0.4f, p.roof, p.smoke, p.wall);
                mb.BoxR(cu + r * 0.1f, 0.2f, cv - r * 0.06f, r * 0.2f, r * 0.18f, r * 0.14f, 0.9f, p.wall, p.smoke, p.wall);
                mb.Cyl(cu, 0.3f, cv, r * 0.07f, r * 0.15f, r * 0.5f, 6, p.smoke, Hex(0x8E8880));
                mb.Cyl(cu, 0.3f + r * 0.4f, cv, r * 0.12f, r * 0.05f, r * 0.44f, 5, Mul(p.smoke, 1.1f), Hex(0x9A948C));
            }
            // active/contested raid warning beacon on the hero roof
            if (contested) mb.Cone(0f, 0.11f + h0 + r * 0.22f + r * 0.02f, 0f, r * 0.1f, r * 0.22f, 5, Hex(0xE5604A));
            else if (state == "Secured") mb.Cyl(0f, 0.11f + h0 + r * 0.28f, 0f, r * 0.045f, r * 0.03f, r * 0.3f, 5, Hex(0x7CD98E), Hex(0xB8F0C2));
        }

        static void TownSettlement(MeshBuilder mb, Pal p, float r, int seed, string state, bool locked, bool contested)
        {
            // plaza + crescent roads
            mb.Cyl(0f, 0f, 0f, r * 1.0f, r * 0.95f, 0.06f, 12, p.pad, Mul(p.pad, 1.08f));
            Ring(mb, 0f, 0f, r * 0.4f, r * 0.46f, 0.075f, p.road, 16, 0f, 6.2832f);
            mb.Box(0f, 0.07f, 0f, r * 1.7f, r * 0.08f, 0.02f, p.road, p.road);
            mb.Box(0f, 0.07f, 0f, r * 0.08f, r * 1.7f, 0.02f, p.road, p.road);
            StateRing(mb, p, r, state);
            // chapel / civic with spire near centre
            float ch = r * (0.34f + (locked ? -0.06f : 0f));
            mb.Box(0f, 0.07f, r * 0.08f, r * 0.34f, r * 0.46f, ch, p.wall, p.flat, Mul(p.wall, 0.82f));
            mb.Gable(0f, 0.07f + ch, r * 0.08f, r * 0.4f, r * 0.52f, r * 0.2f, p.roof2, Mul(p.roof2, 0.84f), false);
            mb.Box(0f, 0.07f, r * 0.34f, r * 0.2f, r * 0.2f, ch * 1.55f, p.wall, p.flat, Mul(p.wall, 0.82f));
            mb.Cyl(0f, 0.07f + ch * 1.55f, r * 0.34f, r * 0.19f, r * 0.02f, r * 0.42f, 4, p.roof, Mul(p.roof, 1.12f), false, 0.785398f);
            mb.Box(0f, 0.07f + ch * 0.5f, r * 0.43f, r * 0.07f, r * 0.04f, ch * 0.42f, p.lit ? p.win : Mul(p.wall, 0.66f), p.lit ? p.win : Mul(p.wall, 0.66f));
            mb.Box(0f, 0.07f + ch * 1.55f + r * 0.4f, r * 0.34f, r * 0.03f, r * 0.03f, r * 0.3f, Hex(0xD3CCB8), Hex(0xD3CCB8));
            mb.Box(r * 0.1f, 0.07f + ch * 1.55f + r * 0.5f, r * 0.34f, r * 0.2f, r * 0.03f, r * 0.13f, p.accent, Mul(p.accent, 1.1f));
            // houses around the ring
            int n = locked ? 5 : 9;
            int skip = contested ? (seed % n) : -1;
            for (int i = 0; i < n; i++)
            {
                if (i == skip) continue;
                float a = i * (6.2832f / n) + 0.35f + (seed % 5) * 0.04f;
                float rr = r * (i % 3 == 0 ? 0.66f : 0.76f);
                float u = Mathf.Cos(a) * rr, v = Mathf.Sin(a) * rr;
                float w = r * (0.2f + 0.06f * (Hash(seed, i) % 3));
                float d = w * (0.72f + 0.1f * (Hash(seed, i + 9) % 2));
                float h = r * (0.14f + 0.07f * (Hash(seed, i + 3) % 3));
                House(mb, u, v, w, d, h, -a + 1.5708f, p, p.lit && ((i + seed) & 1) == 0, (i & 1) == 0 ? p.roof : p.roof2);
            }
            // water tower + trees
            mb.Cyl(-r * 0.7f, 0.05f, r * 0.6f, r * 0.04f, r * 0.035f, r * 0.36f, 4, Hex(0x6E7A72), Hex(0x6E7A72));
            mb.Cyl(-r * 0.7f, 0.05f + r * 0.34f, r * 0.6f, r * 0.11f, r * 0.11f, r * 0.18f, 8, Hex(0x8A948E), Hex(0xB7BEB6));
            mb.Cone(-r * 0.7f, 0.05f + r * 0.52f, r * 0.6f, r * 0.13f, r * 0.09f, 8, p.roof);
            if (!locked)
            {
                MiniTree(mb, -r * 0.62f, -r * 0.52f, r * 0.42f, p.tree, Mul(p.tree, 1.18f));
                MiniTree(mb, r * 0.72f, -r * 0.3f, r * 0.34f, p.tree, Mul(p.tree, 1.18f));
                MiniTree(mb, r * 0.5f, r * 0.72f, r * 0.38f, p.tree, Mul(p.tree, 1.18f));
            }
            if (contested)
            {
                for (int i = 0; i < 4; i++) mb.BoxR(-r * 0.34f + i * r * 0.16f, 0.08f, -r * 0.42f + (i & 1) * r * 0.1f, r * 0.22f, r * 0.18f, r * 0.09f, i * 0.4f, p.wall, p.smoke, p.wall);
                mb.Cyl(-r * 0.1f, 0.12f, -r * 0.4f, r * 0.08f, r * 0.15f, r * 0.46f, 6, p.smoke, Hex(0x8E8880));
            }
        }

        static void RuralSettlement(MeshBuilder mb, Pal p, float r, int seed, string state, bool locked, bool contested)
        {
            Color soil = Mul(Hex(0x6E5A42), locked ? 0.6f : 1f), wheat = locked ? Hex(0x5A543E) : Hex(0xC9A24E), crop = locked ? Hex(0x44503C) : Hex(0x7A9A52);
            mb.Cyl(0f, 0f, 0f, r * 1.0f, r * 0.95f, 0.06f, 12, p.pad, Mul(p.pad, 1.06f));
            StateRing(mb, p, r, state);
            // field strips (west half)
            for (int i = 0; i < 4; i++)
            {
                float v = -r * 0.62f + i * r * 0.31f;
                mb.BoxR(-r * 0.36f, 0.07f, v, r * 0.62f, r * 0.22f, 0.04f, 0.06f * (i - 1), i % 2 == 0 ? wheat : crop, i % 2 == 0 ? wheat : crop, soil);
                for (int k = 0; k < 4; k++) mb.BoxR(-r * 0.58f + k * r * 0.145f, 0.07f, v, r * 0.035f, r * 0.2f, 0.045f, 0.06f * (i - 1), Mul(i % 2 == 0 ? wheat : crop, 0.8f), Mul(i % 2 == 0 ? wheat : crop, 0.8f), soil);
            }
            // barn + silo east
            float bx0 = r * 0.42f, bv0 = -r * 0.18f;
            mb.Box(bx0, 0.07f, bv0, r * 0.42f, r * 0.56f, r * 0.3f, locked ? p.wall : Hex(0x9A5A40), p.flat, Mul(p.wall, 0.82f));
            mb.Gable(bx0, 0.07f + r * 0.3f, bv0, r * 0.48f, r * 0.62f, r * 0.18f, p.roof, Mul(p.roof, 0.84f), false);
            mb.Box(bx0, 0.07f, bv0 + r * 0.29f, r * 0.16f, r * 0.04f, r * 0.2f, Hex(0x3A4448), Hex(0x3A4448));
            float su = r * 0.72f, sv = r * 0.26f;
            mb.Cyl(su, 0.05f, sv, r * 0.13f, r * 0.13f, r * 0.62f, 8, p.wall, p.flat);
            mb.Cyl(su, 0.05f + r * 0.3f, sv, r * 0.14f, r * 0.14f, r * 0.07f, 8, p.roof, p.roof);
            mb.Cone(su, 0.05f + r * 0.62f, sv, r * 0.16f, r * 0.2f, 8, p.roof);
            // farmhouse north + trees
            House(mb, r * 0.16f, r * 0.58f, r * 0.36f, r * 0.28f, r * 0.2f, 0.2f, p, p.lit, p.roof2);
            if (!locked)
            {
                MiniTree(mb, -r * 0.72f, r * 0.66f, r * 0.42f, p.tree, Mul(p.tree, 1.18f));
                MiniTree(mb, -r * 0.8f, r * 0.42f, r * 0.32f, p.tree, Mul(p.tree, 1.18f));
                MiniTree(mb, r * 0.76f, -r * 0.62f, r * 0.36f, p.tree, Mul(p.tree, 1.18f));
            }
            if (contested)
            {
                mb.BoxR(bx0 - r * 0.06f, 0.14f, bv0 + r * 0.1f, r * 0.2f, r * 0.18f, r * 0.12f, 0.5f, p.wall, p.smoke, p.wall);
                mb.Cyl(bx0, 0.24f, bv0, r * 0.1f, r * 0.17f, r * 0.5f, 6, p.smoke, Hex(0x8E8880));
            }
        }

        static void IndustrialSettlement(MeshBuilder mb, Pal p, float r, int seed, string state, bool locked, bool contested)
        {
            Color conc = locked ? Hex(0x2E3632) : Hex(0x8E928A), steel = locked ? Hex(0x3A4440) : Hex(0x8A8F86), warn = locked ? Hex(0x4E5450) : Hex(0xF2B84B);
            mb.Cyl(0f, 0f, 0f, r * 1.0f, r * 0.96f, 0.06f, 10, p.pad, Mul(p.pad, 1.05f));
            StateRing(mb, p, r, state);
            // sawtooth factory hall (north half)
            float fw = r * 0.98f, fd = r * 0.5f, fh = r * 0.34f, fv = r * 0.26f;
            mb.Box(-r * 0.06f, 0.07f, fv, fw, fd, fh, p.wall, p.flat, Mul(p.wall, 0.8f));
            for (int i = 0; i < 3; i++)
            {
                float u = -r * 0.06f - fw * 0.5f + (i + 0.5f) * fw / 3f;
                mb.Box(u, 0.07f + fh, fv, fw / 3f * 0.92f, fd * 0.96f, r * 0.02f, p.roof, p.roof);
                mb.Cone(u + fw / 9f, 0.07f + fh + r * 0.02f, fv, fd * 0.42f, r * 0.16f, 4, p.roof2, 0.785398f);
            }
            mb.Box(-r * 0.2f, 0.07f, fv + fd * 0.5f + 0.03f, r * 0.26f, 0.06f, fh * 0.72f, Hex(0x353F45), Hex(0x353F45));
            // twin chimneys with bands + smoke
            for (int i = 0; i < 2; i++)
            {
                float cu = r * (0.3f + i * 0.26f), cv = fv - r * 0.12f, ch = r * (0.95f + 0.18f * i);
                mb.Cyl(cu, 0.07f, cv, r * 0.075f, r * 0.055f, ch, 8, locked ? p.wall : Hex(0xB7B4A8), p.flat);
                mb.Cyl(cu, 0.07f + ch * 0.55f, cv, r * 0.08f, r * 0.08f, r * 0.07f, 8, warn, warn);
                if (!locked && state != "Unentered") mb.Cyl(cu, 0.07f + ch, cv, r * 0.07f, r * 0.14f, r * 0.34f, 6, p.smoke, Hex(0x9A948C));
            }
            // storage tanks + pipe + container stacks (south-west)
            for (int i = 0; i < 2; i++)
            {
                float tu = -r * 0.62f + i * r * 0.36f, tv = -r * 0.34f + i * r * 0.1f;
                mb.Cyl(tu, 0.07f, tv, r * 0.14f, r * 0.14f, r * 0.3f, 10, locked ? p.wall : Hex(0xC9C5B4), p.flat);
                mb.Cyl(tu, 0.07f + r * 0.16f, tv, r * 0.145f, r * 0.145f, r * 0.05f, 10, warn, warn);
            }
            mb.Limb(-r * 0.34f, 0.14f, -r * 0.34f, 0.06f, 0.14f, fv - fd * 0.5f, r * 0.035f, r * 0.035f, 5, steel);
            mb.BoxR(r * 0.36f, 0.07f, -r * 0.5f, r * 0.44f, r * 0.2f, r * 0.16f, 0.1f, locked ? p.wall : Hex(0x3E7A78), Mul(p.wall, 1.1f), steel);
            mb.BoxR(r * 0.38f, 0.23f, -r * 0.5f, r * 0.4f, r * 0.19f, r * 0.15f, -0.08f, locked ? p.wall : Hex(0xB3672A), Mul(p.wall, 1.1f), steel);
            mb.BoxR(r * 0.64f, 0.07f, -r * 0.24f, r * 0.25f, r * 0.2f, r * 0.14f, 0.5f, locked ? p.wall : Hex(0x8C5A3C), p.roof, steel);
            if (contested)
            {
                mb.BoxR(-r * 0.36f, 0.1f, -r * 0.56f, r * 0.3f, r * 0.22f, r * 0.1f, 0.4f, p.wall, p.smoke, p.wall);
                mb.Cyl(-r * 0.2f, 0.14f, -r * 0.54f, r * 0.08f, r * 0.16f, r * 0.5f, 6, p.smoke, Hex(0x8E8880));
            }
        }

        // ================================================================ REGION / CAPITAL / HUB MARKERS
        /// <summary>Region citadel totem: stepped plinth + command pillar + banner + beacon (colours by region status).</summary>
        public static void RegionMarker(MeshBuilder mb, double bx, double by, double baseY, string state, double size, bool combined)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, (float)size);
            Color main, accent, banner;
            if (combined) { main = Hex(0xE3B94E); accent = Hex(0xF2B84B); banner = Hex(0x3FA7A0); }
            else if (state == "opened") { main = Hex(0x5FC6D6); accent = Hex(0x3A96A8); banner = Hex(0x5FC6D6); }
            else if (state == "contested") { main = Hex(0xE5604A); accent = Hex(0xB8443A); banner = Hex(0xE5604A); }
            else { main = Hex(0x7A857C); accent = Hex(0x59654F); banner = Hex(0x7A857C); }
            // octagonal plinth (local r 0.62 = 0.62 * size)
            mb.Cyl(0f, 0f, 0f, 0.66f, 0.56f, 0.16f, 8, Mul(accent, 0.7f), Mul(main, 0.72f), false, 0.392699f);
            mb.Cyl(0f, 0.16f, 0f, 0.46f, 0.4f, 0.1f, 8, Mul(accent, 0.85f), main, false, 0.392699f);
            // pillar
            mb.Box(0f, 0.26f, 0f, 0.26f, 0.26f, 0.62f, Hex(0xCBC3AE), Hex(0xD9D2BE), Hex(0xA59C86));
            mb.Box(0f, 0.5f, 0f, 0.3f, 0.3f, 0.06f, main, main);
            mb.Box(0f, 0.88f, 0f, 0.38f, 0.38f, 0.1f, Mul(main, 0.85f), main);
            // flag + lantern
            mb.Cyl(0f, 0.98f, 0f, 0.03f, 0.02f, 0.5f, 5, Hex(0xD3CCB8), Hex(0xD3CCB8));
            mb.Box(0.2f, 1.22f, 0f, 0.36f, 0.04f, 0.2f, banner, Mul(banner, 1.12f));
            mb.Cyl(0f, 1.48f, 0f, 0.1f, 0.07f, 0.14f, 6, main, Mul(main, 1.15f));
            mb.Cone(0f, 1.62f, 0f, 0.12f, 0.22f, 6, Mul(main, 1.1f));
            mb.Reset();
        }

        /// <summary>Gold capital / major-city crown pin.</summary>
        public static void CrownPin(MeshBuilder mb, double bx, double by, double baseY, double size, bool combined, Color accent)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, (float)size);
            Color gold = combined ? Hex(0xFFE3A0) : Hex(0xE3B94E), goldDk = Hex(0xC9953C);
            mb.Cyl(0f, 0f, 0f, 0.62f, 0.5f, 0.14f, 8, goldDk, gold, false, 0.392699f);
            mb.Cyl(0f, 0.14f, 0f, 0.18f, 0.12f, 0.5f, 6, goldDk, gold);
            // crown ring with points
            mb.Cyl(0f, 0.64f, 0f, 0.3f, 0.26f, 0.14f, 8, gold, Mul(gold, 1.12f));
            for (int i = 0; i < 4; i++) { float a = i * 1.5708f; mb.Cone(Mathf.Cos(a) * 0.26f, 0.78f, Mathf.Sin(a) * 0.26f, 0.09f, 0.22f, 4, gold); }
            mb.Cone(0f, 0.78f, 0f, 0.12f, 0.3f, 5, accent);
            mb.Reset();
        }

        /// <summary>Blockade anchor marker (crimson/gunmetal).</summary>
        public static void Anchor(MeshBuilder mb, double bx, double by, double baseY, double size)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, (float)size);
            Color iron = Hex(0x3A3F47), ironLt = Hex(0x676D76), red = Hex(0xE5604A), redDk = Hex(0x7E2A26);
            mb.Cyl(0f, 0f, 0f, 0.72f, 0.62f, 0.12f, 8, redDk, iron, false, 0.392699f);
            mb.Cyl(0f, 0.12f, 0f, 0.18f, 0.15f, 0.58f, 8, ironLt, iron);
            mb.Box(0f, 0.62f, 0f, 0.56f, 0.1f, 0.1f, ironLt, iron);
            mb.Box(0f, 0.2f, 0f, 0.7f, 0.1f, 0.1f, iron, ironLt);
            for (int i = 0; i < 2; i++)
            {
                float sg = i == 0 ? -1f : 1f;
                mb.Limb(sg * 0.48f, 0.22f, 0f, sg * 0.34f, 0.02f, 0.14f, 0.09f, 0.05f, 5, ironLt);
                mb.Limb(sg * 0.34f, 0.02f, 0.14f, sg * 0.1f, 0.04f, 0.34f, 0.05f, 0.035f, 5, iron);
            }
            mb.Cyl(0f, 0.72f, 0f, 0.16f, 0.12f, 0.08f, 8, ironLt, ironLt);
            // chain + red warning beacon
            mb.Box(0f, 0.82f, 0f, 0.06f, 0.06f, 0.32f, iron, iron);
            mb.Cone(0f, 1.14f, 0f, 0.17f, 0.3f, 5, red);
            mb.Reset();
        }

        /// <summary>Miniature detailed cache stack (amber supply crates) at a board location.</summary>
        public static void CacheStack(MeshBuilder mb, double bx, double by, double baseY, float scale)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, scale);
            WorldModels.AddCache(mb);
            mb.Reset();
        }

        /// <summary>Places a detailed WorldModels building (hub / hq / natcap / depot / clinic ...) scaled on the board, with an optional beacon.</summary>
        public static void MiniBuilding(MeshBuilder mb, double bx, double by, double baseY, float yawRad, float scale, string key, double beaconY, Color beaconCol, double beaconH)
        {
            mb.Set((float)bx, (float)by, (float)baseY, yawRad, scale);
            WorldModels.AddBuilding(mb, key);
            if (beaconH > 0.0)
            {
                mb.Cyl(0f, (float)beaconY, 0f, 0.085f, 0.05f, (float)beaconH, 6, beaconCol, WorldModels.Mul(beaconCol, 1.15f));
                mb.Cone(0f, (float)(beaconY + beaconH), 0f, 0.17f, 0.3f, 6, WorldModels.Mul(beaconCol, 1.1f));
            }
            mb.Reset();
        }

        /// <summary>Round coalition table with three country seats and banner poles (continental centre marker).</summary>
        public static void CoalitionTable(MeshBuilder mb, double bx, double by, double baseY, bool combined, bool anyOpened)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, 1f);
            Color stone = combined ? Hex(0xCDBE98) : Hex(0x8A8F86), stoneDk = Mul(stone, 0.7f), top = combined ? Hex(0xE6D8B0) : Hex(0x9FA39A);
            Color rim = combined ? Hex(0xE3B94E) : (anyOpened ? Hex(0x5FC6D6) : Hex(0x6E7868));
            mb.Cyl(0f, 0f, 0f, 44f, 40f, 4f, 10, stoneDk, Mul(stoneDk, 1.08f));
            mb.Cyl(0f, 4f, 0f, 38f, 34f, 3f, 10, rim, top, false, 0.314f);
            mb.Cyl(0f, 7f, 0f, 26f, 24f, 2f, 12, stone, Mul(stone, 1.1f));
            // three seats (country places) with banner poles
            Color[] flags = { Hex(0x3FA7A0), Hex(0xE08A3C), Hex(0xE3B94E) };
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.0944f + 0.52f;
                float u = Mathf.Cos(a) * 33f, v = Mathf.Sin(a) * 33f;
                mb.Box(u, 7f, v, 9f, 9f, 6f, stoneDk, top);
                mb.Cyl(u, 13f, v, 1.1f, 0.8f, 15f, 5, Hex(0xD3CCB8), Hex(0xD3CCB8));
                mb.Box(u + 4.5f, 23f, v, 9f, 0.9f, 5f, flags[i], Mul(flags[i], 1.1f));
            }
            if (combined) { mb.Cyl(0f, 9f, 0f, 2.2f, 1.6f, 14f, 6, Hex(0xE3B94E), Hex(0xFFE3A0)); mb.Cone(0f, 23f, 0f, 3.6f, 7f, 6, Hex(0xF2B84B)); }
            mb.Reset();
        }

        // ================================================================ GLOBAL COUNTRY MARKERS
        /// <summary>Miniature convoy / freight truck token travelling along a strategic link (yaw points local +v along travel).</summary>
        public static void ConvoyToken(MeshBuilder mb, double bx, double by, double baseY, double yawRad, double size, bool autoSupply)
        {
            mb.Set((float)bx, (float)by, (float)baseY, (float)yawRad, (float)size);
            Color body = autoSupply ? Hex(0x9A8C6A) : Hex(0x2FA39A), bodyDk = Mul(body, 0.72f), bodyLt = Mul(body, 1.15f);
            Color cargo = autoSupply ? Hex(0xC9B45A) : Hex(0xF2B84B), cargoDk = Mul(cargo, 0.78f);
            Color glass = Hex(0xBFE0EA), tyre = Hex(0x24272B), steel = Hex(0x8A8F86);
            // chassis
            mb.Box(0f, 0.06f, 0f, 0.52f, 1.5f, 0.14f, steel, Mul(steel, 0.8f), Mul(steel, 0.6f));
            // cargo box (rear)
            mb.Box(0f, 0.2f, -0.32f, 0.6f, 0.72f, 0.42f, cargo, Mul(cargo, 1.12f), cargoDk);
            mb.Box(0f, 0.3f, -0.32f, 0.62f, 0.1f, 0.05f, cargoDk, cargoDk);
            // cab (front +v)
            mb.Box(0f, 0.2f, 0.42f, 0.56f, 0.48f, 0.34f, body, bodyLt, bodyDk);
            mb.Box(0f, 0.36f, 0.64f, 0.46f, 0.06f, 0.16f, glass, glass);
            mb.Box(0f, 0.14f, 0.68f, 0.58f, 0.07f, 0.08f, bodyDk, steel);
            mb.Box(-0.2f, 0.25f, 0.675f, 0.09f, 0.03f, 0.06f, Hex(0xFFE6A0), Hex(0xFFE6A0));
            mb.Box(0.2f, 0.25f, 0.675f, 0.09f, 0.03f, 0.06f, Hex(0xFFE6A0), Hex(0xFFE6A0));
            // beacon on the cargo roof + direction chevron on the bonnet
            mb.Cyl(0f, 0.64f, -0.32f, 0.05f, 0.04f, 0.06f, 5, Hex(0x7CD98E), Hex(0xB8F0C2));
            mb.Cone(0f, 0.72f, 0.42f, 0.12f, 0.2f, 4, bodyLt, 0.785398f);
            // wheels (4)
            mb.Drum(-0.33f, 0.16f, 0.42f, -0.25f, 0.16f, 0.42f, 0.17f, 8, tyre, steel);
            mb.Drum(0.25f, 0.16f, 0.42f, 0.33f, 0.16f, 0.42f, 0.17f, 8, tyre, steel);
            mb.Drum(-0.33f, 0.16f, -0.32f, -0.25f, 0.16f, -0.32f, 0.17f, 8, tyre, steel);
            mb.Drum(0.25f, 0.16f, -0.32f, 0.33f, 0.16f, -0.32f, 0.17f, 8, tyre, steel);
            mb.Reset();
        }

        /// <summary>Continent relief on a globe medallion (board space): river ribbon through the middle, snow-capped
        /// mountains and forest clusters around the rim, leaving the three country-marker plinths clear.</summary>
        public static void MedallionRelief(MeshBuilder mb, double bx, double by, double topY, double radius, int seed)
        {
            float y = (float)topY + 0.4f;
            // river ribbon (curved polyline between the marker rows)
            float[] rxA = { -0.86f, -0.56f, -0.24f, 0.08f, 0.42f, 0.72f, 0.88f };
            float[] ryB = { 0.21f, 0.05f, -0.07f, -0.03f, 0.07f, 0.1f, 0.0f };
            for (int i = 0; i + 1 < rxA.Length; i++)
            {
                Vector3 a = new Vector3((float)(bx + rxA[i] * radius), y, (float)-(by + ryB[i] * radius));
                Vector3 b = new Vector3((float)(bx + rxA[i + 1] * radius), y, (float)-(by + ryB[i + 1] * radius));
                Vector3 dir = b - a; float len = dir.magnitude; if (len < 1e-4f) continue;
                Vector3 side = new Vector3(-dir.z, 0f, dir.x) / len * (float)(radius * 0.032);
                mb.QuadN(a - side, a + side, b + side, b - side, Vector3.up, Hex(0x2F6F86));
                mb.QuadN(a - side * 0.4f, a + side * 0.4f, b + side * 0.4f, b - side * 0.4f, Vector3.up, Hex(0x4E96AA));
            }
            // snow-capped mountains around the rim
            float[,] mt = { { -0.72f, 0.18f, 0.2f }, { 0.72f, 0.18f, 0.19f }, { 0.0f, -0.8f, 0.17f }, { -0.5f, 0.74f, 0.14f }, { 0.5f, 0.74f, 0.13f } };
            for (int i = 0; i < mt.GetLength(0); i++)
            {
                float u = (float)(bx + mt[i, 0] * radius), v = (float)(by + mt[i, 1] * radius), h = (float)(mt[i, 2] * radius);
                float r = h * 0.82f;
                mb.Cone(u, y, v, r, h, 5, i % 2 == 0 ? Hex(0x6E6A62) : Hex(0x7E7A70));
                mb.Cone(u, y + h * 0.6f, v, r * 0.42f, h * 0.44f, 5, Hex(0xE2E8EA));
            }
            // forest clusters near the rim (mini conifers)
            float[,] ft = { { -0.9f, -0.12f, 2 }, { -0.86f, -0.3f, 1 }, { 0.9f, -0.14f, 2 }, { 0.86f, 0.04f, 1 }, { -0.3f, 0.92f, 1 }, { 0.3f, 0.92f, 1 }, { -0.64f, -0.64f, 2 }, { -0.56f, -0.72f, 1 }, { 0.64f, -0.64f, 2 }, { 0.56f, -0.72f, 1 }, { 0.0f, -0.94f, 1 }, { -0.38f, 0.34f, 1 }, { 0.42f, 0.36f, 1 } };
            for (int i = 0; i < ft.GetLength(0); i++)
            {
                float u = (float)(bx + ft[i, 0] * radius), v = (float)(by + ft[i, 1] * radius);
                float s = (float)ft[i, 2] * (float)(radius * 0.026);
                mb.Cyl(u, y, v, s * 0.2f, s * 0.16f, s * 0.5f, 4, Hex(0x5E4A36), Hex(0x5E4A36));
                mb.Cone(u, y + s * 0.4f, v, s * 0.9f, s * 1.9f, 5, Hex(0x3F6A4A));
            }
        }

        /// <summary>Country marker for the globe: status 1 = Recovery-controlled, 2 = Directorate-aligned enemy, 0 = non-controlled.</summary>
        public static void CountryMarker(MeshBuilder mb, double bx, double by, double baseY, double size, int status, int seed)
        {
            mb.Set((float)bx, (float)by, (float)baseY, 0f, (float)size);
            if (status == 1) ControlledCountry(mb, seed);
            else if (status == 2) EnemyCountry(mb, seed);
            else NeutralCountry(mb, seed);
            mb.Reset();
        }

        // local units: marker radius ~1.0 = size board units
        static void ControlledCountry(MeshBuilder mb, int seed)
        {
            Color wall = Hex(0xEDE3CB), wallDk = Hex(0xB5AB92), teal = Hex(0x2FA39A), tealDk = Hex(0x1E7A74), tealLt = Hex(0x63C4BC), gold = Hex(0xF2B84B), goldLt = Hex(0xFFE08A), green = Hex(0x4FCB74);
            // octagonal citadel dais + green/gold rings
            mb.Cyl(0f, 0f, 0f, 1.12f, 1.02f, 0.12f, 10, tealDk, Hex(0x2B8C86), false, 0.314f);
            Ring(mb, 0f, 0f, 1.05f, 1.17f, 0.13f, green, 24, 0f, 6.2832f);
            mb.Cyl(0f, 0.12f, 0f, 0.88f, 0.82f, 0.06f, 10, gold, goldLt, false, 0.314f);
            // outer ward: 4 corner pavilions
            for (int i = 0; i < 4; i++)
            {
                float a = 0.7854f + i * 1.5708f;
                float u = Mathf.Cos(a) * 0.72f, v = Mathf.Sin(a) * 0.72f;
                mb.Box(u, 0.18f, v, 0.3f, 0.3f, 0.26f, wall, wallDk, wallDk);
                mb.Cyl(u, 0.44f, v, 0.22f, 0.03f, 0.2f, 4, teal, tealLt, false, 0.785398f);
            }
            // tiered keep
            mb.Box(0f, 0.18f, 0f, 0.66f, 0.66f, 0.5f, wall, wall, wallDk);
            mb.Box(0f, 0.22f, 0f, 0.7f, 0.7f, 0.09f, teal, tealLt);
            mb.Box(0f, 0.5f, 0f, 0.6f, 0.6f, 0.08f, tealDk, tealLt);
            for (int i = 0; i < 2; i++) { float v = (i == 0 ? 1f : -1f) * 0.33f; mb.Box(0f, 0.3f, v, 0.22f, 0.03f, 0.16f, Hex(0xFFE6A0), Hex(0xFFE6A0)); }
            mb.Box(0f, 0.68f, 0f, 0.46f, 0.46f, 0.42f, wall, wall, wallDk);
            mb.Box(0f, 0.7f, 0f, 0.5f, 0.5f, 0.07f, gold, goldLt);
            mb.Box(0f, 0.9f, 0f, 0.4f, 0.4f, 0.06f, teal, tealLt);
            for (int i = 0; i < 2; i++) { float v = (i == 0 ? 1f : -1f) * 0.235f; mb.Box(0f, 0.8f, v, 0.16f, 0.03f, 0.14f, Hex(0xFFE6A0), Hex(0xFFE6A0)); }
            mb.Box(0f, 1.1f, 0f, 0.28f, 0.28f, 0.34f, wall, wall, wallDk);
            mb.Box(0f, 1.12f, 0f, 0.31f, 0.31f, 0.06f, gold, goldLt);
            // gold hip crown + spire + flag + beacon
            mb.Cyl(0f, 1.44f, 0f, 0.24f, 0.04f, 0.22f, 4, gold, goldLt, false, 0.785398f);
            mb.Cyl(0f, 1.64f, 0f, 0.035f, 0.02f, 0.34f, 5, goldLt, goldLt);
            mb.Box(0.14f, 1.82f, 0f, 0.26f, 0.035f, 0.15f, teal, tealLt);
            mb.Cyl(0f, 1.96f, 0f, 0.07f, 0.05f, 0.12f, 6, green, Hex(0xC8F5D2));
            mb.Cone(0f, 2.08f, 0f, 0.14f, 0.28f, 6, green);
        }

        static void EnemyCountry(MeshBuilder mb, int seed)
        {
            Color gm = Hex(0x3B4048), gmLt = Hex(0x5E646D), gmDk = Hex(0x24282E), rust = Hex(0x8C4A32), crim = Hex(0xB33A32), crimLt = Hex(0xE5604A), crimDk = Hex(0x7E2A26);
            // jagged hexagonal bastion + crimson warning ring
            mb.Cyl(0f, 0f, 0f, 1.14f, 1.04f, 0.13f, 6, crimDk, Hex(0x3A2328), false, 0.5236f);
            Ring(mb, 0f, 0f, 1.05f, 1.19f, 0.14f, crimLt, 24, 0f, 6.2832f);
            mb.BoxR(0f, 0.13f, 0f, 1.3f, 1.3f, 0.3f, 0.785398f, gm, gmLt, gmDk);
            // corner buttresses (spikes pointing out)
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.5708f + 0.785398f;
                float u = Mathf.Cos(a) * 0.76f, v = Mathf.Sin(a) * 0.76f;
                mb.BoxR(u, 0.2f, v, 0.34f, 0.34f, 0.26f, a, gmDk, gm, rust);
                mb.Cone(u, 0.46f, v, 0.14f, 0.34f, 4, gm);
            }
            // inner keep with crimson band
            mb.Box(0f, 0.43f, 0f, 0.62f, 0.62f, 0.46f, gm, gmLt, gmDk);
            mb.Box(0f, 0.6f, 0f, 0.66f, 0.66f, 0.09f, crim, crimLt);
            for (int i = 0; i < 2; i++) { float v = (i == 0 ? 1f : -1f) * 0.33f; mb.Box(0f, 0.48f, v, 0.26f, 0.03f, 0.12f, Hex(0xFF6A50), Hex(0xFF6A50)); }
            // twin reactor spires + central command spike
            for (int i = 0; i < 2; i++)
            {
                float sg = i == 0 ? -1f : 1f;
                float u = sg * 0.32f, v = -0.12f;
                mb.Cyl(u, 0.7f, v, 0.15f, 0.11f, 0.52f, 6, gmLt, gm);
                mb.Cyl(u, 1.1f, v, 0.13f, 0.13f, 0.09f, 6, crim, crimLt);
                mb.Cone(u, 1.24f, v, 0.14f, 0.44f, 6, crimLt);
                mb.BoxR(u + sg * 0.12f, 0.86f, v + 0.14f, 0.2f, 0.03f, 0.2f, 0.4f, crimDk, crim, crimDk);
            }
            mb.Box(0f, 0.89f, 0.1f, 0.42f, 0.42f, 0.3f, gm, gmDk, gmDk);
            mb.Cyl(0f, 1.19f, 0.1f, 0.16f, 0.02f, 0.5f, 6, gm, crimLt);
            mb.Cyl(0f, 1.44f, 0.1f, 0.07f, 0.05f, 0.12f, 6, crimLt, Hex(0xFF8A70));
            mb.Cone(0f, 1.56f, 0.1f, 0.15f, 0.3f, 6, crimLt);
            // crimson war banner pole
            mb.Cyl(-0.62f, 0.2f, 0.42f, 0.035f, 0.025f, 0.92f, 5, gm, gmLt);
            mb.Box(-0.46f, 0.98f, 0.42f, 0.34f, 0.035f, 0.26f, crim, crimLt);
            mb.Box(-0.5f, 1.0f, 0.43f, 0.2f, 0.03f, 0.1f, crimDk, crimDk);
        }

        static void NeutralCountry(MeshBuilder mb, int seed)
        {
            Color sand = Hex(0xD9C79A), sandDk = Hex(0xA89A76), sandLt = Hex(0xEADCB6), roof = Hex(0x8A6A4A), roofDk = Hex(0x6E543C), steel = Hex(0x7A8078), amber = Hex(0xD9B24C);
            mb.Cyl(0f, 0f, 0f, 1.0f, 0.94f, 0.11f, 10, sandDk, Hex(0x5E5A48), false, 0.314f);
            // dashed neutral ring
            for (int i = 0; i < 10; i++) { float a = i * 0.6283f; Ring(mb, 0f, 0f, 0.95f, 1.05f, 0.12f, amber, 3, a, a + 0.26f); }
            // small settlement: 4 houses around a low watchtower
            float[] hu = { -0.48f, 0.5f, -0.3f, 0.36f }, hv = { 0.35f, 0.3f, -0.48f, -0.44f };
            for (int i = 0; i < 4; i++)
            {
                float w = i % 2 == 0 ? 0.36f : 0.3f;
                mb.Box(hu[i], 0.14f, hv[i], w, w * 0.84f, 0.24f, sand, sandLt, sandDk);
                mb.Cyl(hu[i], 0.38f, hv[i], w * 0.68f, 0.02f, 0.2f, 4, i % 2 == 0 ? roof : roofDk, Mul(roof, 1.12f), false, 0.785398f);
                mb.Box(hu[i], 0.24f, hv[i] + w * 0.42f + 0.01f, w * 0.3f, 0.03f, 0.1f, Hex(0x6E5E48), Hex(0x6E5E48));
            }
            // watchtower (centre-rear) with sand pennant
            mb.Box(0.02f, 0.14f, 0.02f, 0.24f, 0.24f, 0.56f, steel, sandDk, steel);
            mb.Box(0.02f, 0.66f, 0.02f, 0.36f, 0.36f, 0.08f, sandDk, sand);
            mb.Cyl(0.02f, 0.74f, 0.02f, 0.22f, 0.02f, 0.18f, 4, roof, roofDk, false, 0.785398f);
            mb.Cyl(0.02f, 0.78f, 0.02f, 0.025f, 0.02f, 0.42f, 5, Hex(0xD3CCB8), Hex(0xD3CCB8));
            mb.Box(0.17f, 1.08f, 0.02f, 0.28f, 0.03f, 0.16f, amber, Mul(amber, 1.1f));
            // crates + low cypress
            mb.Box(0.42f, 0.14f, 0.06f, 0.16f, 0.14f, 0.13f, Hex(0xB3672A), amber);
            mb.Cyl(-0.64f, 0.12f, -0.1f, 0.1f, 0.03f, 0.42f, 5, Hex(0x4F6A4C), Hex(0x627E5A));
            mb.Cyl(-0.6f, 0.12f, 0.28f, 0.07f, 0.02f, 0.28f, 5, Hex(0x587450), Hex(0x6A8A5E));
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace RecoveryTide.Unity
{
    // ================================================================ R15 world detail + FX models (GDD 13.2 / 13.5)
    public static partial class WorldModels
    {
        /// <summary>3D crop field rows over a painted FieldParcel (local frame = parcel centre/rotation; W along u, H along v).</summary>
        public static void AddField(MeshBuilder mb, int crop, double cx, double cy, float baseY, double w, double h, double rot, int seed)
        {
            mb.Set((float)cx, (float)cy, baseY - 0.02f, (float)rot, 1f);
            int ci = Mathf.Abs(crop) % 5;
            Color rowCol, rowLt, rowDk, soil = Hex(0x6E5A42);
            switch (ci)
            {
                case 0: rowCol = Hex(0xC9B45A); rowLt = Hex(0xDDC970); rowDk = Hex(0xA8954A); break;     // wheat
                case 1: rowCol = Hex(0x6E9A4A); rowLt = Hex(0x86B45C); rowDk = Hex(0x557A3A); break;     // green crop
                case 2: rowCol = Hex(0x7A6448); rowLt = Hex(0x8E7656); rowDk = Hex(0x5E4C36); break;     // tilled soil
                case 3: rowCol = Hex(0x86A85A); rowLt = Hex(0x9EBC6C); rowDk = Hex(0x6A8A48); break;     // vegetables
                default: rowCol = Hex(0xA89A6E); rowLt = Hex(0xBAAE84); rowDk = Hex(0x8A7E58); break;    // fallow stubble
            }
            float fw = (float)w, fh = (float)h;
            int rows = Mathf.Clamp((int)(fh / 0.58f), 3, 12);
            float rowH = fh / rows;
            float rowW = fw * 0.9f;
            float rowT = ci == 1 ? 0.2f : (ci == 2 ? 0.05f : 0.13f);
            for (int i = 0; i < rows; i++)
            {
                float v = -fh * 0.5f + (i + 0.5f) * rowH;
                // furrow shadow strip + crop ridge
                mb.Box(0f, 0.03f, v, fw * 0.94f, rowH * 0.74f, 0.045f, rowDk, rowDk);
                mb.Box(0f, 0.045f, v, rowW, rowH * (ci == 2 ? 0.34f : 0.5f), rowT, rowCol, rowLt);
                if (ci == 1 && ((i + seed) & 1) == 0)
                {
                    // taller maize stalks along the row
                    int stalks = Mathf.Clamp((int)(fw / 0.9f), 2, 6);
                    for (int k = 0; k < stalks; k++)
                    {
                        float u = -rowW * 0.42f + k * (rowW * 0.84f / Mathf.Max(1, stalks - 1));
                        mb.Cone(u, 0.05f + rowT, v, 0.11f, 0.34f, 4, rowCol, 0.785398f);
                    }
                }
            }
            // boundary ridge (earthen headland) around the parcel
            mb.Box(0f, 0.02f, -fh * 0.5f + 0.06f, fw * 0.96f, 0.12f, 0.07f, soil, Hex(0x7E6A50));
            mb.Box(0f, 0.02f, fh * 0.5f - 0.06f, fw * 0.96f, 0.12f, 0.07f, soil, Hex(0x7E6A50));
            // deterministic extras: hay bales / scarecrow
            int hsel = (seed * 7 + ci * 3) & 7;
            if (hsel == 0 || hsel == 3)
            {
                float bu = fw * 0.3f, bv = fh * 0.28f;
                mb.Drum(bu - 0.14f, 0.24f, bv, bu + 0.14f, 0.24f, bv, 0.24f, 10, Hex(0xD9B45E), Hex(0xE7C878));
                mb.Box(bu - 0.36f, 0.05f, bv + 0.34f, 0.3f, 0.24f, 0.2f, Hex(0xC9A24E), Hex(0xD9B45E));
            }
            else if (hsel == 5)
            {
                float su = -fw * 0.26f, sv = fh * 0.26f;
                mb.Cyl(su, 0.06f, sv, 0.035f, 0.028f, 0.62f, 4, WoodDk, WoodDk);
                mb.Box(su, 0.46f, sv, 0.46f, 0.045f, 0.045f, WoodDk, WoodDk);
                mb.Box(su, 0.5f, sv, 0.16f, 0.12f, 0.16f, Khaki, Sand);
                mb.Cyl(su, 0.66f, sv, 0.15f, 0.02f, 0.12f, 4, Wood, WoodDk, false, 0.785398f);
            }
            mb.Reset();
        }

        // ---------------------------------------------------------------- FX overlay meshes (GDD 13.5)
        /// <summary>Smoke column puffs for damaged buildings / contested structures (overlay mesh, entity-local).</summary>
        public static void AddSmokeFx(MeshBuilder mb, float u, float y0, float v, float s)
        {
            Color a = Hex(0x45423E), b = Hex(0x6A6762), c = Hex(0x8E8B85), d = Hex(0xA8A59E);
            mb.Cyl(u, y0, v, 0.09f * s, 0.16f * s, 0.26f * s, 6, a, b);
            mb.Cyl(u + 0.05f * s, y0 + 0.22f * s, v - 0.02f * s, 0.15f * s, 0.22f * s, 0.32f * s, 6, b, c);
            mb.Cyl(u - 0.04f * s, y0 + 0.5f * s, v + 0.01f * s, 0.21f * s, 0.12f * s, 0.34f * s, 6, c, d);
            mb.Cyl(u + 0.02f * s, y0 + 0.8f * s, v, 0.1f * s, 0.03f * s, 0.22f * s, 5, d, Mul(d, 1.08f));
        }

        /// <summary>Raider sapper demolition charge: crimson bomb block + warning band + octagonal fuse ring.</summary>
        public static void AddChargeFx(MeshBuilder mb, float u, float y, float v, float s)
        {
            Color rc = Hex(0xE5604A), rd = Hex(0xB8443A), yl = Hex(0xF2B84B);
            mb.Box(u, y, v, 0.24f * s, 0.2f * s, 0.18f * s, rd, rc, rd);
            mb.Box(u, y + 0.05f * s, v, 0.26f * s, 0.22f * s, 0.045f * s, yl, yl, yl);
            mb.Cyl(u, y + 0.18f * s, v, 0.06f * s, 0.045f * s, 0.08f * s, 5, rc, yl);
            mb.Cone(u, y + 0.26f * s, v, 0.06f * s, 0.12f * s, 5, Hex(0xFF8A70));
            float rad = 0.38f * s, th = 0.07f * s, ry = y + 0.03f;
            int seg = 14;
            for (int i = 0; i < seg; i++)
            {
                if ((i & 1) == 1) continue;
                float a0 = i * (6.2832f / seg), a1 = (i + 1) * (6.2832f / seg);
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0), c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                mb.QuadN(mb.P(u + c0 * (rad - th), ry, v + s0 * (rad - th)), mb.P(u + c0 * (rad + th), ry, v + s0 * (rad + th)),
                         mb.P(u + c1 * (rad + th), ry, v + s1 * (rad + th)), mb.P(u + c1 * (rad - th), ry, v + s1 * (rad - th)), Vector3.up, rc);
            }
        }

        /// <summary>Loot bundle carried by a raider (amber crates + tarp corner).</summary>
        public static void AddLootFx(MeshBuilder mb, float u, float y, float v, float s)
        {
            Color amb = Hex(0xF2B84B), gold = Hex(0xE3B94E), dk = Hex(0x8A5A22), tl = Hex(0x3FA7A0);
            mb.Box(u, y, v, 0.3f * s, 0.24f * s, 0.2f * s, amb, gold, dk);
            mb.Box(u, y + 0.2f * s, v, 0.24f * s, 0.2f * s, 0.12f * s, Hex(0xE7A63E), amb);
            mb.Box(u, y + 0.06f * s, v, 0.31f * s, 0.06f * s, 0.055f * s, dk, dk);
            mb.Box(u + 0.06f * s, y + 0.3f * s, v, 0.12f * s, 0.12f * s, 0.05f * s, tl, Mul(tl, 1.15f));
        }

        /// <summary>Flat circular range / formula ring (overlay mesh, entity-local, y ~ 0.07).</summary>
        public static void AddRangeRingFx(MeshBuilder mb, float radius, float thickness, Color col, float y = 0.075f)
        {
            int seg = 40;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * (6.2832f / seg), a1 = (i + 1) * (6.2832f / seg);
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0), c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                bool dash = (radius > 2.5f) && ((i & 1) == 1);
                if (dash) continue;
                mb.QuadN(mb.P(c0 * (radius - thickness), y, s0 * (radius - thickness)), mb.P(c0 * (radius + thickness), y, s0 * (radius + thickness)),
                         mb.P(c1 * (radius + thickness), y, s1 * (radius + thickness)), mb.P(c1 * (radius - thickness), y, s1 * (radius - thickness)), Vector3.up, col);
            }
        }
    }
}

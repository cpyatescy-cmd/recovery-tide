using System;

namespace RecoveryTide.Core
{
    /// <summary>
    /// Software ground-texture painter (pure C#, deterministic, 12 px/tile -> 1152x1152 RGBA32 bytes,
    /// row 0 = north/top). R6a-2 complete painter (GDD 13.3):
    ///   - biome palettes (cold_temperate / temperate / arid / tropical) with soft multi-scale variation;
    ///   - road asphalt with kerbs, gutter lines and dashed centre lane markings;
    ///   - urban paving joints, water depth/shore foam/ripples, woodland clumps, field parcels (World.Fields);
    ///   - subtle painted pads/borders for standard and key sites, dashed core-pad outline;
    ///   - preview mode (strategic thumbnails): crisper contrast + site/key markers;
    ///   - optional zone-state tint: "Locked"/"Unentered" (desaturate 70 % ink-wash),
    ///     "Expedition"/"Operation" (cyan hatch), "Secured" (+6 % green), "Contested" (dust);
    ///   - night mode (cool dark blue shift).
    /// Deterministic: depends only on WorldData raster/fields/sites + explicit arguments (no RNG, no clock).
    /// </summary>
    public static class WorldPainter
    {
        public const int PixelsPerTile = 12;

        // flags per tile
        const int F_ROAD = 1, F_ROADH = 2, F_ROADV = 4, F_CENTRE_V = 8, F_CENTRE_H = 16;
        const int F_WATER = 32, F_WATER_DEEP = 64, F_WATER_SHALLOW = 128;
        const int F_SHORE_L = 256, F_SHORE_R = 512, F_SHORE_U = 1024, F_SHORE_D = 2048;

        /// <summary>Biome palette as 0xRRGGBB: [Land, Green, Road, Urban, Water] (GDD 13.3).</summary>
        public static int[] PaletteFor(string biome)
        {
            switch (biome)
            {
                case "cold_temperate": return new int[] { 0x5A5446, 0x6B7A55, 0x7D7A70, 0xA88E6E, 0x3F6478 };
                case "temperate": return new int[] { 0x6A5F48, 0x73824F, 0x86827A, 0xB59B78, 0x3F7386 };
                case "arid": return new int[] { 0xA5865A, 0x8A8B55, 0xA7997F, 0xC4A57A, 0x4E8A93 };
                case "tropical": return new int[] { 0x6E5A3E, 0x4E8348, 0x8B8774, 0xB89A72, 0x2F7F8A };
                default: return new int[] { 0x6A5F48, 0x73824F, 0x86827A, 0xB59B78, 0x3F7386 };
            }
        }

        /// <summary>Field crop overlay colours 0xRRGGBB (wheat, green rows, tilled soil, fallow).</summary>
        public static readonly int[] CROP_COLOURS = new int[] { 0xC9B16A, 0x7F9B55, 0x8A6A4A, 0xA99A6E };
        public const int COLOUR_AMBER = 0xF2B84B, COLOUR_CYAN = 0x5FC6D6, COLOUR_SAND = 0xD9C79A, COLOUR_TEXT = 0xEDE6D2;

        static int Clamp255(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }

        static uint Hash(int x, int y, int seed)
        {
            uint h = unchecked((uint)seed) ^ 0x9E3779B9u;
            unchecked
            {
                h ^= (uint)(x * 374761393);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= (uint)(y * 668265263);
                h ^= h >> 16;
                h *= 2246822519u;
                h ^= h >> 13;
            }
            return h;
        }

        static double ValueNoise(double x, double y, int seed)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            fx = fx * fx * (3.0 - 2.0 * fx);
            fy = fy * fy * (3.0 - 2.0 * fy);
            double a = (Hash(x0, y0, seed) & 0xFFFFFFu) / 16777216.0;
            double b = (Hash(x0 + 1, y0, seed) & 0xFFFFFFu) / 16777216.0;
            double c = (Hash(x0, y0 + 1, seed) & 0xFFFFFFu) / 16777216.0;
            double d = (Hash(x0 + 1, y0 + 1, seed) & 0xFFFFFFu) / 16777216.0;
            double ab = a + (b - a) * fx, cd = c + (d - c) * fx;
            return ab + (cd - ab) * fy;
        }

        static int TintMode(string stateTint)
        {
            if (string.IsNullOrEmpty(stateTint)) return 0;
            if (stateTint == "Locked" || stateTint == "Unentered") return 1;
            if (stateTint == "Expedition" || stateTint == "Operation") return 2;
            if (stateTint == "Secured") return 3;
            if (stateTint == "Contested") return 4;
            return 0;
        }

        /// <summary>Paints the world at pixelsPerTile into RGBA32 bytes (top row first). Deterministic.</summary>
        public static byte[] Paint(WorldData data, int pixelsPerTile, bool night, bool preview)
        {
            return Paint(data, pixelsPerTile, night, preview, null);
        }

        /// <summary>
        /// Paints the world with an optional zone-state tint ("Locked"|"Unentered"|"Expedition"|"Operation"|
        /// "Secured"|"Contested"; null/""/"Active" = neutral). GDD 13.3 zone-state ground overlay.
        /// </summary>
        public static byte[] Paint(WorldData data, int pixelsPerTile, bool night, bool preview, string stateTint)
        {
            if (pixelsPerTile < 1) pixelsPerTile = PixelsPerTile;
            int w = data.Width, h = data.Height, px = pixelsPerTile;
            int W = w * px, H = h * px;
            byte[] outBytes = new byte[W * H * 4];
            string biome = data.Layout != null ? data.Layout.Biome : "temperate";
            int[] pal = PaletteFor(biome);
            byte[] terrain = data.Terrain;
            int seed = data.ZoneSeed;
            int n = w * h;
            int mode = TintMode(stateTint);

            int palLand = pal[0], palGreen = pal[1], palRoad = pal[2], palUrban = pal[3], palWater = pal[4];
            int palUrbanR = (palUrban >> 16) & 0xFF, palUrbanG = (palUrban >> 8) & 0xFF, palUrbanB = palUrban & 0xFF;

            ushort[] flags = new ushort[n];
            int[] baseR = new int[n], baseG = new int[n], baseB = new int[n];
            byte[] siteType = new byte[n];        // 0 none, 1 standard site, 2 key site
            short[] siteOx = new short[n], siteOy = new short[n];
            byte[] coreMask = new byte[n];        // 0 none, 1 core interior, 2 core border tile
            sbyte[] crop = new sbyte[n];
            for (int i = 0; i < n; i++) crop[i] = -1;

            // ---------------- per-tile precompute: flags + base colours ----------------
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    int kind = terrain != null ? terrain[idx] : 0;
                    if (kind < 0 || kind > 4) kind = 0;
                    int col = kind == 0 ? palLand : (kind == 1 ? palGreen : (kind == 2 ? palRoad : (kind == 3 ? palUrban : palWater)));
                    int r0 = (col >> 16) & 0xFF, g0 = (col >> 8) & 0xFF, b0 = col & 0xFF;

                    double tn = ValueNoise(x / 6.0, y / 6.0, seed ^ 0x1F3D) * 0.65 + ValueNoise(x / 2.3, y / 2.3, seed ^ 0x77A1) * 0.35;
                    int broad = (int)((tn - 0.5) * 22.0);
                    int r = r0 + broad, g = g0 + broad, b = b0 + broad;

                    if (kind == (int)TerrainKind.Urban)
                    {
                        double bn = ValueNoise(x / 4.0, y / 4.0, seed ^ 0x51B3) - 0.5;
                        int bshift = (int)(bn * 24.0);
                        r += bshift; g += bshift; b += bshift;
                    }
                    else if (kind == (int)TerrainKind.Green)
                    {
                        double bn = ValueNoise(x / 3.0, y / 3.0, seed ^ 0x2C9F) - 0.5;
                        int bshift = (int)(bn * 26.0);
                        r += bshift; g += bshift + 2; b += bshift - 2;
                    }
                    else if (kind == (int)TerrainKind.Land)
                    {
                        if (biome == "arid")
                        {
                            int ripple = (int)(Math.Sin((x * 0.7 + y * 1.9)) * 6.0);
                            r += ripple; g += ripple; b += ripple - 2;
                        }
                    }

                    baseR[idx] = Clamp255(r); baseG[idx] = Clamp255(g); baseB[idx] = Clamp255(b);

                    // neighbour tests
                    int txm = x > 0 ? terrain[idx - 1] : -1;
                    int txp = x < w - 1 ? terrain[idx + 1] : -1;
                    int tym = y > 0 ? terrain[idx - w] : -1;
                    int typ = y < h - 1 ? terrain[idx + w] : -1;

                    ushort f = 0;
                    if (kind == (int)TerrainKind.Road)
                    {
                        bool l = txm == (int)TerrainKind.Road, rr = txp == (int)TerrainKind.Road;
                        bool u = tym == (int)TerrainKind.Road, d = typ == (int)TerrainKind.Road;
                        f |= F_ROAD;
                        if (l || rr) f |= F_ROADH;
                        if (u || d) f |= F_ROADV;
                        if (l && rr) f |= F_CENTRE_V;
                        if (u && d) f |= F_CENTRE_H;
                    }
                    else if (kind == (int)TerrainKind.Water)
                    {
                        bool l = txm == (int)TerrainKind.Water, rr = txp == (int)TerrainKind.Water;
                        bool u = tym == (int)TerrainKind.Water, d = typ == (int)TerrainKind.Water;
                        f |= F_WATER;
                        if (l && rr && u && d) f |= F_WATER_DEEP; else f |= F_WATER_SHALLOW;
                        if (!l) f |= F_SHORE_L;
                        if (!rr) f |= F_SHORE_R;
                        if (!u) f |= F_SHORE_U;
                        if (!d) f |= F_SHORE_D;
                    }
                    flags[idx] = f;
                }
            }

            // ---------------- core pad mask ----------------
            if (data.Layout != null)
            {
                ZoneLayout L = data.Layout;
                int px0 = L.CoreX - 6, px1 = L.CoreX + 6, py0 = L.CoreY - 5, py1 = L.CoreY + 5;
                for (int y = Math.Max(0, py0); y <= Math.Min(h - 1, py1); y++)
                {
                    for (int x = Math.Max(0, px0); x <= Math.Min(w - 1, px1); x++)
                    {
                        int idx = y * w + x;
                        if (terrain != null && terrain[idx] == (byte)TerrainKind.Water) continue;
                        bool border = (x == px0 || x == px1 || y == py0 || y == py1);
                        coreMask[idx] = (byte)(border ? 2 : 1);
                    }
                }

                // ---------------- site footprints (pads) ----------------
                if (L.StandardSites != null)
                {
                    for (int s = 0; s < L.StandardSites.Length; s++)
                    {
                        SiteDef sd = L.StandardSites[s];
                        if (sd == null) continue;
                        for (int yy = sd.Ty; yy <= sd.Ty + 1; yy++)
                            for (int xx = sd.Tx; xx <= sd.Tx + 1; xx++)
                            {
                                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                                int idx = yy * w + xx;
                                siteType[idx] = 1; siteOx[idx] = (short)sd.Tx; siteOy[idx] = (short)sd.Ty;
                            }
                    }
                }
                if (L.KeySites != null)
                {
                    for (int s = 0; s < L.KeySites.Length; s++)
                    {
                        SiteDef sd = L.KeySites[s];
                        if (sd == null) continue;
                        for (int yy = sd.Ty; yy <= sd.Ty + 1; yy++)
                            for (int xx = sd.Tx; xx <= sd.Tx + 1; xx++)
                            {
                                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                                int idx = yy * w + xx;
                                siteType[idx] = 2; siteOx[idx] = (short)sd.Tx; siteOy[idx] = (short)sd.Ty;
                            }
                    }
                }
            }

            // ---------------- field crop overlay (tile resolution) ----------------
            if (data.Fields != null && data.Fields.Count > 0)
            {
                for (int fi = 0; fi < data.Fields.Count; fi++)
                {
                    FieldParcel fp = data.Fields[fi];
                    double cs = Math.Cos(-fp.Rot), sn = Math.Sin(-fp.Rot);
                    int x0 = Math.Max(0, (int)Math.Floor(fp.X - fp.W - 1.0)), x1 = Math.Min(w - 1, (int)Math.Ceiling(fp.X + fp.W + 1.0));
                    int y0 = Math.Max(0, (int)Math.Floor(fp.Y - fp.H - 1.0)), y1 = Math.Min(h - 1, (int)Math.Ceiling(fp.Y + fp.H + 1.0));
                    for (int y = y0; y <= y1; y++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            int idx = y * w + x;
                            int kind = terrain != null ? terrain[idx] : 0;
                            if (kind != (int)TerrainKind.Land && kind != (int)TerrainKind.Green) continue;
                            if (siteType[idx] != 0 || coreMask[idx] != 0) continue;
                            double lx = (x + 0.5 - fp.X) * cs - (y + 0.5 - fp.Y) * sn;
                            double ly = (x + 0.5 - fp.X) * sn + (y + 0.5 - fp.Y) * cs;
                            if (Math.Abs(lx) <= fp.W * 0.5 && Math.Abs(ly) <= fp.H * 0.5)
                            {
                                int c = fp.Crop; if (c < 0 || c > 3) c = 0;
                                crop[idx] = (sbyte)c;
                            }
                        }
                    }
                }
            }

            // ---------------- palette sub-colours ----------------
            int kerbR = Clamp255((palUrbanR * 6 + 210 * 4) / 10), kerbG = Clamp255((palUrbanG * 6 + 205 * 4) / 10), kerbB = Clamp255((palUrbanB * 6 + 195 * 4) / 10);
            int cropR0 = (CROP_COLOURS[0] >> 16) & 0xFF, cropG0 = (CROP_COLOURS[0] >> 8) & 0xFF, cropB0 = CROP_COLOURS[0] & 0xFF;
            int cropR1 = (CROP_COLOURS[1] >> 16) & 0xFF, cropG1 = (CROP_COLOURS[1] >> 8) & 0xFF, cropB1 = CROP_COLOURS[1] & 0xFF;
            int cropR2 = (CROP_COLOURS[2] >> 16) & 0xFF, cropG2 = (CROP_COLOURS[2] >> 8) & 0xFF, cropB2 = CROP_COLOURS[2] & 0xFF;
            int cropR3 = (CROP_COLOURS[3] >> 16) & 0xFF, cropG3 = (CROP_COLOURS[3] >> 8) & 0xFF, cropB3 = CROP_COLOURS[3] & 0xFF;

            // ---------------- pixel pass ----------------
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    int kind = terrain != null ? terrain[idx] : 0;
                    ushort f = flags[idx];
                    int br = baseR[idx], bg = baseG[idx], bb = baseB[idx];
                    int site = siteType[idx];
                    byte cm = coreMask[idx];
                    int cr = crop[idx];
                    int sox = siteOx[idx], soy = siteOy[idx];
                    int siteCx = (sox + 1) * px, siteCy = (soy + 1) * px;

                    for (int sy = 0; sy < px; sy++)
                    {
                        int py = y * px + sy;
                        for (int sx = 0; sx < px; sx++)
                        {
                            int pxx = x * px + sx;
                            uint hsh = Hash(pxx, py, seed);
                            int grain = (int)(hsh & 15u) - 7;                 // -7..+8
                            if (preview) grain = grain >> 1;                  // calmer thumbnails
                            int r = br + grain, g = bg + grain, b = bb + grain;

                            // ---- terrain detail ----
                            if ((f & F_ROAD) != 0)
                            {
                                // subtle tyre tracks along the road axis
                                if ((f & F_CENTRE_V) != 0 && (f & F_CENTRE_H) == 0)
                                {
                                    if ((sx == 3 || sx == px - 4) && ((py + (seed & 3)) % 6) < 4) { r -= 7; g -= 7; b -= 7; }
                                }
                                else if ((f & F_CENTRE_H) != 0 && (f & F_CENTRE_V) == 0)
                                {
                                    if ((sy == 3 || sy == px - 4) && ((pxx + (seed & 3)) % 6) < 4) { r -= 7; g -= 7; b -= 7; }
                                }
                                // kerbs on edges facing non-road
                                bool kerb = false;
                                if ((sx <= 1) && IsNonRoad(terrain, x - 1, y, w, h)) kerb = true;
                                else if ((sx >= px - 2) && IsNonRoad(terrain, x + 1, y, w, h)) kerb = true;
                                else if ((sy <= 1) && IsNonRoad(terrain, x, y - 1, w, h)) kerb = true;
                                else if ((sy >= px - 2) && IsNonRoad(terrain, x, y + 1, w, h)) kerb = true;
                                if (kerb)
                                {
                                    bool gutter = (sx == 2 && IsNonRoad(terrain, x - 1, y, w, h)) || (sx == px - 3 && IsNonRoad(terrain, x + 1, y, w, h))
                                        || (sy == 2 && IsNonRoad(terrain, x, y - 1, w, h)) || (sy == px - 3 && IsNonRoad(terrain, x, y + 1, w, h));
                                    if (gutter) { r = r * 0.72 < 0 ? 0 : (int)(r * 0.72); g = (int)(g * 0.72); b = (int)(b * 0.72); }
                                    else { r = kerbR + grain / 2; g = kerbG + grain / 2; b = kerbB + grain / 2; }
                                }
                                else
                                {
                                    // dashed centre lane marking
                                    bool dash = false;
                                    if ((f & F_CENTRE_V) != 0 && (f & F_CENTRE_H) == 0)
                                        dash = (sx >= px / 2 - 1 && sx <= px / 2) && (py % 10) < 5;
                                    else if ((f & F_CENTRE_H) != 0 && (f & F_CENTRE_V) == 0)
                                        dash = (sy >= px / 2 - 1 && sy <= px / 2) && (pxx % 10) < 5;
                                    if (dash) { r = 222 + (grain >> 1); g = 210 + (grain >> 1); b = 158 + (grain >> 1); }
                                }
                            }
                            else if ((f & F_WATER) != 0)
                            {
                                int wave = (int)((hsh >> 8) & 7u) - 3;
                                r += wave; g += wave; b += wave + 2;
                                if ((f & F_WATER_DEEP) != 0) { r -= 15; g -= 14; b -= 10; }
                                if ((f & F_WATER_SHALLOW) != 0)
                                {
                                    r += 9; g += 12; b += 11;
                                    // gentle ripple streaks
                                    if (((py + (pxx >> 3) + (seed & 7)) % 6) == 0) { r += 11; g += 11; b += 9; }
                                }
                                // shore foam on edges facing non-water
                                bool foam = false;
                                if ((f & F_SHORE_L) != 0 && sx < 3) foam = true;
                                else if ((f & F_SHORE_R) != 0 && sx >= px - 3) foam = true;
                                else if ((f & F_SHORE_U) != 0 && sy < 3) foam = true;
                                else if ((f & F_SHORE_D) != 0 && sy >= px - 3) foam = true;
                                if (foam) { r = (r + 190) / 2; g = (g + 205) / 2; b = (b + 205) / 2; }
                            }
                            else if (kind == (int)TerrainKind.Urban)
                            {
                                // paving slab joints (suppressed in preview)
                                if (!preview && ((pxx % 6) == 0 || (py % 6) == 0)) { r -= 9; g -= 9; b -= 8; }
                                else if (!preview && ((pxx % 6) == 1 || (py % 6) == 1)) { r += 3; g += 3; b += 3; }
                            }
                            else if (kind == (int)TerrainKind.Green)
                            {
                                // tufts / speckles
                                int tuft = (int)((hsh >> 5) & 15u) - 7;
                                if (tuft > 3) { r -= 8; g -= 10; b -= 6; }
                                else if (tuft < -4) { r += 5; g += 8; b += 3; }
                            }
                            else
                            {
                                // land: pebbles / furrows
                                if ((hsh >> 12) % 23u == 0) { r += 10; g += 9; b += 7; }
                            }

                            // ---- field crops ----
                            if (cr >= 0)
                            {
                                int fr, fg, fb;
                                if (cr == 0) { fr = cropR0; fg = cropG0; fb = cropB0; }
                                else if (cr == 1) { fr = cropR1; fg = cropG1; fb = cropB1; }
                                else if (cr == 2) { fr = cropR2; fg = cropG2; fb = cropB2; }
                                else { fr = cropR3; fg = cropG3; fb = cropB3; }
                                r = (r * 28 + fr * 72) / 100;
                                g = (g * 28 + fg * 72) / 100;
                                b = (b * 28 + fb * 72) / 100;
                                if ((py % 3) == 0) { r -= 10; g -= 11; b -= 8; }
                                else { int fg2 = (int)((hsh >> 7) & 7u) - 3; r += fg2; g += fg2; b += fg2; }
                            }

                            // ---- site pads & borders ----
                            if (site != 0)
                            {
                                int siteR = (site == 2) ? COLOUR_AMBER : COLOUR_SAND;
                                int sr0 = (siteR >> 16) & 0xFF, sg0 = (siteR >> 8) & 0xFF, sb0 = siteR & 0xFF;
                                if (site == 1) { r = (r * 78 + sr0 * 22) / 100; g = (g * 78 + sg0 * 22) / 100; b = (b * 78 + sb0 * 22) / 100; }
                                else { r = (r * 82 + sr0 * 18) / 100; g = (g * 82 + sg0 * 18) / 100; b = (b * 82 + sb0 * 18) / 100; }
                                // footprint border (2 px on the outer sides)
                                bool onEdge = false; int along = 0;
                                if (x == sox && sx < 2) { onEdge = true; along = py; }
                                else if (x == sox + 1 && sx >= px - 2) { onEdge = true; along = py; }
                                else if (y == soy && sy < 2) { onEdge = true; along = pxx; }
                                else if (y == soy + 1 && sy >= px - 2) { onEdge = true; along = pxx; }
                                if (onEdge)
                                {
                                    bool draw = true;
                                    if (site == 1) draw = ((along % 8) < 5);          // dashed pale border for standard sites
                                    if (draw)
                                    {
                                        int mr = (site == 2) ? COLOUR_AMBER : COLOUR_TEXT;
                                        int mr0 = (mr >> 16) & 0xFF, mg0 = (mr >> 8) & 0xFF, mb0 = mr & 0xFF;
                                        r = (r + mr0) / 2; g = (g + mg0) / 2; b = (b + mb0) / 2;
                                    }
                                }
                                if (preview)
                                {
                                    // bold marker at footprint centre for strategic thumbnails
                                    int dx = pxx - siteCx, dy = py - siteCy;
                                    int rad = site == 2 ? 6 : 4;
                                    if (dx * dx + dy * dy <= rad * rad)
                                    {
                                        int mr = (site == 2) ? COLOUR_AMBER : COLOUR_TEXT;
                                        r = (mr >> 16) & 0xFF; g = (mr >> 8) & 0xFF; b = mr & 0xFF;
                                        if (dx * dx + dy * dy >= (rad - 1) * (rad - 1)) { r /= 2; g /= 2; b /= 2; }
                                    }
                                }
                            }

                            // ---- core pad dashed outline ----
                            if (cm == 2)
                            {
                                bool onEdge = false; int along = 0;
                                ZoneLayout PL = data.Layout;
                                if (PL != null)
                                {
                                    int px0 = PL.CoreX - 6, px1 = PL.CoreX + 6, py0 = PL.CoreY - 5, py1 = PL.CoreY + 5;
                                    if (x == px0 && sx < 2) { onEdge = true; along = py; }
                                    else if (x == px1 && sx >= px - 2) { onEdge = true; along = py; }
                                    else if (y == py0 && sy < 2) { onEdge = true; along = pxx; }
                                    else if (y == py1 && sy >= px - 2) { onEdge = true; along = pxx; }
                                }
                                if (onEdge && ((along % 9) < 5))
                                {
                                    r = (r * 55 + ((COLOUR_SAND >> 16) & 0xFF) * 45) / 100;
                                    g = (g * 55 + ((COLOUR_SAND >> 8) & 0xFF) * 45) / 100;
                                    b = (b * 55 + (COLOUR_SAND & 0xFF) * 45) / 100;
                                }
                            }

                            // ---- preview contrast ----
                            if (preview)
                            {
                                r = (r - 128) * 112 / 100 + 128;
                                g = (g - 128) * 112 / 100 + 128;
                                b = (b - 128) * 112 / 100 + 128;
                            }

                            // ---- zone-state tint (GDD 13.3) ----
                            if (mode == 1)
                            {
                                int lum = (30 * r + 59 * g + 11 * b) / 100;
                                r = r + (lum - r) * 70 / 100; g = g + (lum - g) * 70 / 100; b = b + (lum - b) * 70 / 100;
                                r = r * 84 / 100; g = g * 84 / 100; b = b * 86 / 100;
                            }
                            else if (mode == 2)
                            {
                                int cyR = (COLOUR_CYAN >> 16) & 0xFF, cyG = (COLOUR_CYAN >> 8) & 0xFF, cyB = COLOUR_CYAN & 0xFF;
                                bool hatch = (((pxx + py) % 10) < 2);
                                int amt = hatch ? 42 : 12;
                                r = r + (cyR - r) * amt / 100; g = g + (cyG - g) * amt / 100; b = b + (cyB - b) * amt / 100;
                            }
                            else if (mode == 3)
                            {
                                r = r * 96 / 100;
                                g = g * 106 / 100 + 2;
                                b = b * 97 / 100;
                            }
                            else if (mode == 4)
                            {
                                // Contested: dust + smoke (desaturate toward luminance, warm grey dust, darken)
                                int lum = (30 * r + 59 * g + 11 * b) / 100;
                                r = r + (lum - r) * 38 / 100; g = g + (lum - g) * 38 / 100; b = b + (lum - b) * 38 / 100;
                                r = r * 92 / 100 + 9; g = g * 90 / 100 + 6; b = b * 86 / 100 + 2;
                            }

                            // ---- night ----
                            if (night)
                            {
                                r = r * 62 / 100 + 4;
                                g = g * 68 / 100 + 6;
                                b = b * 86 / 100 + 14;
                            }

                            int o = (py * W + pxx) * 4;
                            outBytes[o] = (byte)Clamp255(r);
                            outBytes[o + 1] = (byte)Clamp255(g);
                            outBytes[o + 2] = (byte)Clamp255(b);
                            outBytes[o + 3] = 255;
                        }
                    }
                }
            }
            return outBytes;
        }

        static bool IsNonRoad(byte[] terrain, int x, int y, int w, int h)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return true;
            if (terrain == null) return true;
            return terrain[y * w + x] != (byte)TerrainKind.Road;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace RecoveryTide.Unity
{
    // ================================================================ TREES, PROPS, MASSING, GATES (batched world detail mesh; R13 rebuild + new kinds)
    public static partial class WorldModels
    {
        // ---------------------------------------------------------------- TREES (0 conifer, 1 broadleaf, 2 palm, 3 dead, 4 birch, 5 oak, 6 shrub/bush, 7 cypress/poplar, 8 cactus, 9 willow)
        public static void AddTree(MeshBuilder mb, int kind, float tileX, float tileY, float baseY, float scale, float rnd01) { AddTree(mb, kind, tileX, tileY, baseY, scale, rnd01, 1); }
        public static void AddTree(MeshBuilder mb, int kind, float tileX, float tileY, float baseY, float scale, float rnd01, int biome)
        {
            float rot = rnd01 * 6.2831853f;
            float s = scale * 1.25f;
            mb.Set(tileX, tileY, baseY - 0.04f, rot, s);
            bool cold = biome == 0, arid = biome == 2, trop = biome == 3;
            switch (kind)
            {
                case 0: // conifer: layered cones + visible trunk; cold biome gets snow-dusted tiers
                    mb.Cyl(0f, 0f, 0f, 0.085f, 0.055f, 0.5f, 5, Trunk, WoodDk);
                    Color cPine = cold ? Hex(0x2F4A44) : (arid ? Hex(0x5E6E4A) : PineA);
                    Color cPineB = cold ? Hex(0x3A5A52) : (arid ? Hex(0x6E7E56) : PineB);
                    Color cPineC = cold ? Hex(0x4A6E64) : (arid ? Hex(0x7E8E62) : PineC);
                    mb.Cone(0f, 0.24f, 0f, 0.46f, 0.5f, 7, cPine);
                    mb.Cone(0f, 0.56f, 0f, 0.36f, 0.48f, 7, cPineB);
                    mb.Cone(0f, 0.88f, 0f, 0.26f, 0.44f, 7, cPineC);
                    mb.Cone(0f, 1.16f, 0f, 0.16f, 0.36f, 6, cPineC);
                    if (cold)
                    {
                        mb.Cone(0f, 0.96f, 0f, 0.17f, 0.26f, 7, Snow);
                        mb.Cone(0f, 1.3f, 0f, 0.1f, 0.22f, 6, Snow);
                        mb.Cone(0f, 0.62f, 0f, 0.24f, 0.17f, 7, SnowDk);
                    }
                    break;
                case 2: // palm: curved segmented trunk + fronds + coconuts
                    mb.Limb(0f, 0f, 0f, 0.05f, 0.36f, 0.02f, 0.09f, 0.075f, 6, Hex(0x7A6348));
                    mb.Limb(0.05f, 0.36f, 0.02f, 0.16f, 0.72f, 0.06f, 0.075f, 0.06f, 6, Hex(0x8A7252));
                    mb.Limb(0.16f, 0.72f, 0.06f, 0.25f, 1.0f, 0.1f, 0.06f, 0.05f, 6, Hex(0x947C5A));
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 0.6981f + rnd01 * 1.5f;
                        float dx = (float)Math.Cos(a), dz = (float)Math.Sin(a);
                        float pu = 0.25f + dx * 0.4f, pv = 0.1f + dz * 0.4f, pu2 = 0.25f + dx * 0.74f, pv2 = 0.1f + dz * 0.74f;
                        Color fc = (i & 1) == 0 ? PalmA : PalmB;
                        mb.Limb(0.25f, 1.0f, 0.1f, pu, 1.12f, pv, 0.06f, 0.1f, 4, fc);
                        mb.Limb(pu, 1.12f, pv, pu2, 0.84f, pv2, 0.1f, 0.02f, 4, Mul(fc, 0.92f));
                    }
                    mb.Blob(0.25f, 0.96f, 0.1f, 0.09f, Hex(0x6E5A32), Hex(0x7E6A3A), 6);
                    break;
                case 3: // dead / gnarled: trunk + limbs + root flare
                    mb.Cyl(0f, 0f, 0f, 0.1f, 0.06f, 0.62f, 5, DeadA, DeadB);
                    mb.Cyl(0f, 0f, 0f, 0.15f, 0.09f, 0.14f, 6, DeadB, DeadB);
                    mb.Limb(0f, 0.5f, 0f, 0.3f, 0.88f, 0.06f, 0.05f, 0.028f, 4, DeadB);
                    mb.Limb(0.16f, 0.68f, 0.03f, 0.4f, 0.74f, 0.22f, 0.03f, 0.018f, 4, DeadA);
                    mb.Limb(0.02f, 0.42f, 0f, -0.28f, 0.76f, -0.08f, 0.045f, 0.025f, 4, DeadB);
                    mb.Limb(-0.14f, 0.6f, -0.04f, -0.34f, 0.66f, -0.22f, 0.026f, 0.016f, 4, DeadA);
                    mb.Limb(0f, 0.6f, 0f, 0.05f, 0.9f, -0.04f, 0.035f, 0.02f, 4, DeadA);
                    if (arid) { mb.Cone(-0.2f, 0f, 0.18f, 0.16f, 0.16f, 5, DryGrass); mb.Cone(0.22f, 0f, -0.14f, 0.12f, 0.12f, 5, DryGrass); }
                    break;
                case 4: // birch: white banded trunk + airy pale-green blobs
                    mb.Cyl(0f, 0f, 0f, 0.065f, 0.045f, 0.78f, 6, BirchBark, BirchBark);
                    for (int i = 0; i < 4; i++) mb.Box(0f, 0.12f + i * 0.16f, 0f, 0.1f, 0.1f, 0.025f, BirchDk, BirchDk);
                    mb.Limb(0f, 0.5f, 0f, 0.16f, 0.78f, 0.06f, 0.035f, 0.022f, 4, BirchDk);
                    mb.Limb(0f, 0.58f, 0f, -0.15f, 0.86f, -0.05f, 0.032f, 0.02f, 4, BirchDk);
                    Color b1 = cold ? Hex(0x8CB07A) : Hex(0x8FC069), b2 = cold ? Hex(0xA9C98E) : Hex(0xA9D27E);
                    mb.Blob(0f, 1.02f, 0f, 0.34f, b1, b2, 6);
                    mb.Blob(0.22f, 0.86f, 0.08f, 0.24f, b2, LeafE, 6);
                    mb.Blob(-0.2f, 0.88f, -0.08f, 0.22f, b1, b2, 6);
                    mb.Blob(0.02f, 1.24f, -0.02f, 0.2f, b2, LeafE, 6);
                    break;
                case 5: // oak / big broadleaf: thick trunk, wide layered canopy
                    mb.Cyl(0f, 0f, 0f, 0.14f, 0.1f, 0.62f, 6, Trunk, WoodDk);
                    mb.Limb(0f, 0.5f, 0f, 0.28f, 0.86f, 0.1f, 0.07f, 0.04f, 5, Trunk);
                    mb.Limb(0f, 0.46f, 0f, -0.24f, 0.84f, -0.12f, 0.06f, 0.035f, 5, Trunk);
                    Color o1 = arid ? Hex(0x6E7E4A) : (cold ? Hex(0x3F6248) : LeafD), o2 = arid ? Hex(0x7E8E58) : (cold ? Hex(0x4E7456) : LeafA), o3 = arid ? Hex(0x8E9A62) : (cold ? Hex(0x5E8662) : LeafB);
                    mb.Blob(0f, 1.1f, 0f, 0.56f, o1, o2, 7);
                    mb.Blob(0.36f, 0.9f, 0.14f, 0.36f, o2, o3, 6);
                    mb.Blob(-0.34f, 0.92f, -0.1f, 0.34f, o1, o2, 6);
                    mb.Blob(-0.08f, 0.86f, 0.34f, 0.3f, o2, o1, 6);
                    mb.Blob(0.12f, 0.84f, -0.32f, 0.3f, o3, o2, 6);
                    mb.Blob(-0.02f, 1.42f, -0.04f, 0.3f, o2, o3, 6);
                    break;
                case 6: // shrub / bush cluster (dry scrub in arid, snow-dusted in cold)
                    Color s1 = arid ? Hex(0x8A8B55) : (cold ? Hex(0x52705A) : LeafA), s2 = arid ? Hex(0x9E9E62) : (cold ? Hex(0x627F68) : LeafB), s3 = arid ? DryGrass : (cold ? Hex(0x7E9A84) : LeafC);
                    mb.Blob(0f, 0.2f, 0f, 0.26f, s1, s2, 6);
                    mb.Blob(0.2f, 0.16f, 0.1f, 0.19f, s2, s3, 5);
                    mb.Blob(-0.18f, 0.15f, -0.08f, 0.17f, s1, s2, 5);
                    mb.Limb(0f, 0.1f, 0f, 0.1f, 0.34f, 0.08f, 0.018f, 0.012f, 4, s1);
                    mb.Limb(0f, 0.1f, 0f, -0.1f, 0.3f, -0.06f, 0.016f, 0.01f, 4, s2);
                    if (arid) { mb.Cone(0.14f, 0f, -0.12f, 0.08f, 0.12f, 5, DryGrass); mb.Cone(-0.16f, 0f, 0.14f, 0.07f, 0.1f, 5, DryGrass); }
                    if (cold) mb.Blob(0f, 0.34f, 0f, 0.14f, Snow, Snow, 5);
                    break;
                case 7: // cypress / poplar: tall narrow column of foliage
                    mb.Cyl(0f, 0f, 0f, 0.06f, 0.05f, 0.3f, 5, Trunk, Trunk);
                    Color cy1 = cold ? Hex(0x35564A) : Hex(0x3E6140), cy2 = cold ? Hex(0x466A5C) : Hex(0x51774E);
                    mb.Cyl(0f, 0.2f, 0f, 0.22f, 0.24f, 0.5f, 6, cy1, cy2);
                    mb.Cyl(0f, 0.66f, 0f, 0.24f, 0.17f, 0.5f, 6, cy1, cy2);
                    mb.Cyl(0f, 1.12f, 0f, 0.17f, 0.04f, 0.5f, 6, cy2, Mul(cy2, 1.16f));
                    break;
                case 8: // cactus (saguaro) with arms + optional bloom
                    mb.Cyl(0f, 0f, 0f, 0.11f, 0.095f, 1.0f, 7, CactusA, CactusB);
                    mb.Cyl(0f, 0.98f, 0f, 0.095f, 0.06f, 0.14f, 7, CactusA, Mul(CactusA, 1.15f));
                    mb.Limb(0.1f, 0.42f, 0f, 0.27f, 0.42f, 0f, 0.055f, 0.05f, 6, CactusA);
                    mb.Cyl(0.27f, 0.42f, 0f, 0.055f, 0.05f, 0.38f, 6, CactusA, CactusB);
                    mb.Limb(-0.1f, 0.6f, 0f, -0.24f, 0.6f, 0f, 0.05f, 0.045f, 6, CactusB);
                    mb.Cyl(-0.24f, 0.6f, 0f, 0.05f, 0.045f, 0.28f, 6, CactusA, CactusB);
                    if (rnd01 > 0.55f) mb.Cyl(0f, 1.12f, 0f, 0.05f, 0.03f, 0.05f, 6, CactusBloom, CactusBloom);
                    break;
                default: // 1 broadleaf (default) + 9 willow (drooping, near water)
                    if (kind == 9)
                    {
                        Color w1 = Hex(0x5E8A54), w2 = Hex(0x7AA866);
                        mb.Cyl(0f, 0f, 0f, 0.11f, 0.08f, 0.56f, 6, Trunk, WoodDk);
                        mb.Blob(0f, 0.92f, 0f, 0.42f, w1, w2, 6);
                        for (int i = 0; i < 6; i++)
                        {
                            float a = i * 1.047f + 0.3f;
                            float dx = (float)Math.Cos(a), dz = (float)Math.Sin(a);
                            mb.Limb(dx * 0.24f, 0.86f, dz * 0.24f, dx * 0.44f, 0.46f, dz * 0.44f, 0.05f, 0.02f, 4, w2);
                            mb.Blob(dx * 0.42f, 0.52f, dz * 0.42f, 0.14f, w1, w2, 5);
                        }
                        break;
                    }
                    bool autumn = !arid && !cold && rnd01 > 0.8f;
                    Color la = autumn ? AutumA : (cold ? Hex(0x3F6448) : LeafA), lb = autumn ? AutumB : (cold ? Hex(0x4F7A56) : LeafB), lc = autumn ? AutumC : (cold ? Hex(0x628C66) : LeafC);
                    mb.Cyl(0f, 0f, 0f, 0.09f, 0.065f, 0.58f, 6, Trunk, Trunk);
                    mb.Limb(0f, 0.42f, 0f, 0.2f, 0.68f, 0.08f, 0.05f, 0.032f, 4, Trunk);
                    mb.Limb(0f, 0.46f, 0f, -0.16f, 0.62f, -0.08f, 0.04f, 0.028f, 4, Trunk);
                    mb.Blob(0f, 0.94f, 0f, 0.44f, la, lb, 6);
                    mb.Blob(0.24f, 0.78f, 0.12f, 0.31f, lb, lc, 6);
                    mb.Blob(-0.22f, 0.8f, -0.1f, 0.3f, la, lb, 6);
                    mb.Blob(-0.04f, 1.18f, -0.04f, 0.26f, lb, lc, 6);
                    break;
            }
        }

        // ---------------------------------------------------------------- PROPS (0 lamp, 1 barrier, 2 wreck car, 3 container, 4 rubble, 5 crate stack, 6 antenna mast,
        // 7 water tank, 8 generator, 9 flag pole, 10 power pole, 11 road sign, 12 fence, 13 tyres, 14 fuel drums, 15 pallet stack,
        // 16 bus shelter, 17 billboard, 18 dumpster, 19 hydrant, 20 barrier row, 21 sandbag wall, 22 parked car, 23 van, 24 bus/trailer,
        // 25 kiosk, 26 satellite dish, 27 hay bale, 28 well, 29 solar lamp, 30 concrete pipes, 31 transformer cabinet)
        public static void AddProp(MeshBuilder mb, int kind, float tileX, float tileY, float baseY, float rot, float rnd01) { AddProp(mb, kind, tileX, tileY, baseY, rot, rnd01, 1); }
        public static void AddProp(MeshBuilder mb, int kind, float tileX, float tileY, float baseY, float rot, float rnd01, int biome)
        {
            mb.Set(tileX, tileY, baseY - 0.03f, rot, 1f);
            Color rust = Hex(0x8C5A3C), dark = SteelDk, grn = Hex(0x4E7A5A), woodPole = Hex(0x6E5A42);
            switch (kind)
            {
                case 0: // lamp post
                    mb.Cyl(0f, 0f, 0f, 0.09f, 0.06f, 0.1f, 6, ConcreteDk, ConcreteDk);
                    mb.Cyl(0f, 0.08f, 0f, 0.05f, 0.035f, 0.66f, 6, dark, dark);
                    mb.Box(0.05f, 0.7f, 0f, 0.26f, 0.05f, 0.045f, dark, dark);
                    mb.Box(0.19f, 0.64f, 0f, 0.12f, 0.11f, 0.06f, dark, dark);
                    mb.Box(0.19f, 0.63f, 0f, 0.09f, 0.085f, 0.03f, Window, Window);
                    break;
                case 1: // jersey barrier with red band
                    mb.Box(0f, 0f, 0f, 0.62f, 0.2f, 0.16f, Concrete, Hex(0xD9D4C4));
                    mb.Box(0f, 0.16f, 0f, 0.5f, 0.14f, 0.06f, Concrete, Hex(0xD9D4C4));
                    mb.Box(0f, 0.2f, 0f, 0.5f, 0.13f, 0.035f, Red, Red);
                    break;
                case 2: // wreck car (burned shell, on rims, open bonnet)
                    {
                        Color wc = rnd01 > 0.5f ? rust : Hex(0x5A6470);
                        mb.Box(0f, 0.12f, 0f, 0.42f, 0.86f, 0.22f, wc, Mul(wc, 0.8f), Hex(0x3A332E));
                        mb.Box(0f, 0.34f, -0.06f, 0.36f, 0.44f, 0.18f, Mul(wc, 0.82f), Mul(wc, 0.9f));
                        mb.Box(0f, 0.38f, 0.18f, 0.32f, 0.05f, 0.12f, Hex(0x2A2F33), Hex(0x2A2F33));
                        mb.Box(0f, 0.42f, -0.26f, 0.34f, 0.05f, 0.1f, Hex(0x2A2F33), Hex(0x2A2F33));
                        mb.BoxR(0f, 0.26f, 0.44f, 0.38f, 0.3f, 0.04f, 0.28f, rust, Hex(0x4A3A30), Hex(0x2E2622));   // open bonnet
                        mb.Box(-0.2f, 0.06f, 0.28f, 0.05f, 0.2f, 0.08f, Tyre, Tyre); mb.Box(0.2f, 0.06f, 0.28f, 0.05f, 0.2f, 0.08f, Tyre, Tyre);
                        mb.Box(-0.2f, 0.06f, -0.26f, 0.05f, 0.2f, 0.08f, Tyre, Tyre); mb.Box(0.2f, 0.06f, -0.26f, 0.05f, 0.2f, 0.08f, Tyre, Tyre);
                        mb.Box(0.14f, 0.12f, -0.42f, 0.12f, 0.02f, 0.06f, rust, rust);
                    }
                    break;
                case 3: // shipping container
                    {
                        Color cc = rnd01 < 0.34f ? TealDk : (rnd01 < 0.67f ? rust : Hex(0xD07A34));
                        Container(mb, 0f, 0f, 0f, 0.86f, 0.4f, 0.38f, 0f, cc, Mul(cc, 1.18f));
                        mb.Box(0.44f, 0.03f, 0f, 0.03f, 0.34f, 0.3f, Mul(cc, 0.8f), Mul(cc, 0.8f));
                    }
                    break;
                case 4: // rubble pile
                    mb.Cyl(0f, 0f, 0f, 0.34f, 0.2f, 0.2f, 7, ConcreteDk, Concrete);
                    mb.BoxR(0.22f, 0f, 0.12f, 0.24f, 0.2f, 0.14f, 1.1f, Rock, Concrete, Rock);
                    mb.BoxR(-0.2f, 0f, -0.14f, 0.22f, 0.2f, 0.12f, 2.0f, Concrete, ConcreteDk, Concrete);
                    mb.BoxR(-0.26f, 0f, 0.16f, 0.16f, 0.14f, 0.1f, 0.6f, dustCol(), Rock, dustCol());
                    mb.Limb(-0.1f, 0.04f, 0.1f, 0.3f, 0.24f, -0.14f, 0.025f, 0.025f, 4, dark);
                    mb.Limb(0.1f, 0.06f, -0.1f, 0.22f, 0.34f, 0.1f, 0.02f, 0.015f, 4, dark);
                    break;
                case 5: // crate stack
                    Crate(mb, -0.14f, 0f, 0f, 0.3f, Wood, WoodDk, 0.05f);
                    Crate(mb, 0.17f, 0f, 0.04f, 0.26f, Amber, Gold, -0.1f);
                    Crate(mb, -0.02f, 0.26f, -0.02f, 0.24f, WoodDk, Wood, 0.3f);
                    break;
                case 6: // antenna mast (tripod + crossbars + whip + red light)
                    mb.Cyl(-0.14f, 0f, -0.08f, 0.025f, 0.022f, 0.42f, 4, dark, dark); mb.Limb(-0.14f, 0.4f, -0.08f, 0f, 0.7f, 0f, 0.022f, 0.022f, 4, dark);
                    mb.Limb(0.14f, 0f, -0.08f, 0f, 0.3f, 0f, 0.022f, 0.022f, 4, dark); mb.Limb(0.14f, 0.4f, -0.08f, 0f, 0.7f, 0f, 0.022f, 0.022f, 4, dark);
                    mb.Limb(0f, 0f, 0.16f, 0f, 0.5f, 0f, 0.022f, 0.022f, 4, dark); mb.Limb(0f, 0.5f, 0.16f, 0f, 0.7f, 0f, 0.022f, 0.022f, 4, dark);
                    mb.Cyl(0f, 0.68f, 0f, 0.045f, 0.03f, 0.56f, 5, dark, dark);
                    mb.Box(0f, 0.92f, 0f, 0.48f, 0.035f, 0.035f, dark, dark);
                    mb.Box(0f, 0.76f, 0f, 0.34f, 0.035f, 0.035f, dark, dark);
                    mb.Box(0f, 1.24f, 0f, 0.08f, 0.08f, 0.07f, Red, Red);
                    mb.Cyl(0.06f, 0.12f, 0.06f, 0.07f, 0.07f, 0.2f, 6, Steel, Steel);
                    mb.Box(0.06f, 0.2f, 0.06f, 0.1f, 0.1f, 0.03f, Window, Window);
                    break;
                case 7: // water tank on stand
                    mb.Box(-0.18f, 0f, -0.14f, 0.06f, 0.06f, 0.34f, dark, dark); mb.Box(0.18f, 0f, -0.14f, 0.06f, 0.06f, 0.34f, dark, dark);
                    mb.Box(-0.18f, 0f, 0.14f, 0.06f, 0.06f, 0.34f, dark, dark); mb.Box(0.18f, 0f, 0.14f, 0.06f, 0.06f, 0.34f, dark, dark);
                    mb.Limb(-0.18f, 0.06f, -0.14f, 0.18f, 0.28f, -0.14f, 0.02f, 0.02f, 4, dark);
                    Tank(mb, 0f, 0.32f, 0f, 0.33f, 0.42f, grn, CyanDk, Bone, 10, 0.5f);
                    mb.Cyl(0f, 0.74f, 0f, 0.35f, 0.06f, 0.1f, 10, Bone, Bone);
                    break;
                case 8: // generator
                    mb.Box(0f, 0f, 0f, 0.46f, 0.32f, 0.3f, Steel, SteelDk);
                    mb.Box(0f, 0.08f, 0.17f, 0.3f, 0.03f, 0.14f, Orange, Amber);
                    mb.Box(0f, 0.04f, 0.17f, 0.36f, 0.03f, 0.03f, dark, dark);
                    mb.Cyl(0.16f, 0.3f, -0.1f, 0.045f, 0.04f, 0.16f, 6, dark, dark);
                    mb.Box(-0.2f, 0f, 0f, 0.08f, 0.34f, 0.34f, dark, dark);
                    mb.Limb(0.22f, 0.05f, 0.18f, 0.36f, 0.02f, 0.26f, 0.02f, 0.02f, 4, dark);
                    break;
                case 9: // flag pole
                    mb.Cyl(0f, 0f, 0f, 0.035f, 0.028f, 1.15f, 5, Bone, Bone);
                    {
                        Color fc = rnd01 < 0.5f ? Teal : Amber;
                        mb.Box(0.2f, 0.88f, 0f, 0.4f, 0.035f, 0.24f, fc, Mul(fc, 1.12f));
                        mb.Box(0.2f, 0.88f, 0f, 0.14f, 0.04f, 0.24f, Mul(fc, 0.8f), Mul(fc, 0.8f));
                    }
                    break;
                case 10: // utility pole with cross-arm, insulators, transformer, sagging wires
                    mb.Cyl(0f, 0f, 0f, 0.075f, 0.05f, 1.55f, 6, woodPole, WoodDk);
                    mb.Box(0f, 1.34f, 0f, 0.62f, 0.06f, 0.06f, WoodDk, woodPole);
                    mb.Box(0f, 1.16f, 0f, 0.42f, 0.05f, 0.05f, WoodDk, woodPole);
                    for (int i = 0; i < 3; i++) mb.Cyl(-0.26f + i * 0.26f, 1.4f, 0f, 0.035f, 0.025f, 0.08f, 5, Bone, Bone);
                    mb.Cyl(0.11f, 0.98f, 0.06f, 0.08f, 0.08f, 0.24f, 8, Steel, SteelDk);
                    mb.Limb(-0.26f, 1.46f, 0f, -0.6f, 1.28f, 0.12f, 0.014f, 0.01f, 4, dark);
                    mb.Limb(0.26f, 1.46f, 0f, 0.6f, 1.3f, -0.1f, 0.014f, 0.01f, 4, dark);
                    mb.Limb(0f, 1.22f, 0f, -0.56f, 1.0f, 0.08f, 0.012f, 0.01f, 4, dark);
                    break;
                case 11: // road sign
                    mb.Cyl(0f, 0f, 0f, 0.03f, 0.025f, 0.7f, 5, dark, dark);
                    mb.Box(0f, 0.58f, 0.03f, 0.42f, 0.04f, 0.32f, White, White);
                    mb.Box(0f, 0.62f, 0.055f, 0.36f, 0.02f, 0.24f, rnd01 < 0.5f ? Amber : Red, rnd01 < 0.5f ? Amber : Red);
                    mb.Box(0.06f, 0.66f, 0.07f, 0.16f, 0.02f, 0.05f, Hex(0x26292D), Hex(0x26292D));
                    mb.Box(0f, 0.66f, 0.07f, 0.05f, 0.02f, 0.16f, Hex(0x26292D), Hex(0x26292D));
                    break;
                case 12: // fence section
                    for (int i = 0; i < 4; i++) mb.Box(-0.4f + i * 0.266f, 0f, 0f, 0.055f, 0.055f, 0.46f, woodPole, WoodDk);
                    mb.Box(0f, 0.32f, 0f, 0.86f, 0.035f, 0.045f, WoodDk, woodPole);
                    mb.Box(0f, 0.14f, 0f, 0.86f, 0.035f, 0.045f, WoodDk, woodPole);
                    for (int i = 0; i < 7; i++) mb.Box(-0.38f + i * 0.126f, 0.08f, 0.01f, 0.07f, 0.025f, 0.34f, rnd01 < 0.5f ? Wood : woodPole, WoodDk);
                    break;
                case 13: // tyre stack
                    for (int i = 0; i < 3; i++) mb.Drum(0f, 0.02f + i * 0.1f, 0f, 0f, 0.12f + i * 0.1f, 0f, 0.19f, 10, Tyre, Hex(0x3A3D42));
                    mb.Drum(0.26f, 0.18f, 0.04f, 0.26f, 0.02f, 0.22f, 0.19f, 10, Tyre, Hex(0x3A3D42));
                    mb.Cyl(-0.26f, 0f, 0.16f, 0.12f, 0.1f, 0.04f, 8, hexDust(), Tyre);
                    break;
                case 14: // fuel drums cluster
                    DrumBarrel(mb, -0.14f, 0.04f, 0f, rust, Hex(0x6E4430)); DrumBarrel(mb, 0.14f, 0.04f, 0.04f, Orange, Amber); DrumBarrel(mb, 0f, 0.04f, -0.2f, Steel, SteelDk);
                    mb.Box(-0.28f, 0f, 0f, 0.34f, 0.3f, 0.04f, WoodDk, Wood);
                    break;
                case 15: // pallet stack
                    Pallet(mb, 0f, 0f, 0f, 0.4f, 0.34f, Amber, Gold);
                    Pallet(mb, 0.04f, 0.28f, 0.02f, 0.34f, 0.28f, Khaki, Sand);
                    Crate(mb, 0.04f, 0.56f, 0.02f, 0.22f, Wood, WoodDk, 0.3f);
                    Crate(mb, -0.3f, 0f, 0.16f, 0.2f, Amber, Gold, 0.2f);
                    break;
                case 16: // bus shelter
                    for (int i = 0; i < 4; i++) mb.Box((i & 1) == 0 ? -0.42f : 0.42f, 0f, (i & 2) == 0 ? -0.18f : 0.16f, 0.05f, 0.05f, 0.72f, dark, Steel);
                    mb.Box(0f, 0.72f, 0f, 1.0f, 0.46f, 0.06f, Steel, SteelDk);
                    mb.Box(0f, 0.78f, 0.06f, 0.94f, 0.2f, 0.04f, TealDk, Teal);
                    mb.Box(0f, 0.16f, -0.18f, 0.9f, 0.04f, 0.5f, GlassBlue, GlassBlue);
                    mb.Box(0f, 0.14f, 0.02f, 0.76f, 0.16f, 0.04f, Wood, WoodDk);
                    mb.Box(-0.1f, 0f, 0.02f, 0.04f, 0.14f, 0.14f, dark, dark); mb.Box(0.26f, 0f, 0.02f, 0.04f, 0.14f, 0.14f, dark, dark);
                    mb.Box(0.36f, 0.18f, 0f, 0.06f, 0.24f, 0.46f, Orange, Amber);
                    break;
                case 17: // billboard
                    mb.Box(-0.3f, 0f, 0f, 0.07f, 0.07f, 0.86f, dark, dark); mb.Box(0.3f, 0f, 0f, 0.07f, 0.07f, 0.86f, dark, dark);
                    mb.Box(0f, 0.72f, 0f, 0.92f, 0.07f, 0.52f, White, Bone);
                    mb.Box(0f, 0.76f, 0.04f, 0.84f, 0.03f, 0.44f, rnd01 < 0.5f ? TealDk : Hex(0x3A4A66), rnd01 < 0.5f ? TealDk : Hex(0x3A4A66));
                    mb.Box(-0.12f, 0.86f, 0.06f, 0.4f, 0.02f, 0.16f, Amber, Amber);
                    mb.Box(0.16f, 0.84f, 0.06f, 0.3f, 0.02f, 0.08f, White, White);
                    mb.Box(-0.1f, 1.0f, 0.06f, 0.5f, 0.02f, 0.06f, Red, Red);
                    mb.Limb(-0.3f, 0.6f, 0f, 0.1f, 0.3f, 0.02f, 0.02f, 0.02f, 4, dark);
                    break;
                case 18: // dumpster
                    mb.Box(0f, 0.04f, 0f, 0.56f, 0.38f, 0.36f, grn, Mul(grn, 1.15f), Mul(grn, 0.8f));
                    mb.BoxR(0f, 0.4f, -0.02f, 0.58f, 0.4f, 0.05f, 0.08f, Mul(grn, 0.8f), Mul(grn, 0.9f), Mul(grn, 0.8f));
                    mb.Box(-0.29f, 0.2f, 0f, 0.05f, 0.26f, 0.14f, Mul(grn, 0.78f), Mul(grn, 0.78f)); mb.Box(0.29f, 0.2f, 0f, 0.05f, 0.26f, 0.14f, Mul(grn, 0.78f), Mul(grn, 0.78f));
                    mb.Box(0.1f, 0.02f, 0.24f, 0.26f, 0.22f, 0.2f, Hex(0x2E3236), Hex(0x2E3236));
                    mb.Cyl(-0.18f, 0f, 0.16f, 0.07f, 0.07f, 0.06f, 8, Tyre, Tyre); mb.Cyl(0.2f, 0f, 0.16f, 0.07f, 0.07f, 0.06f, 8, Tyre, Tyre);
                    break;
                case 19: // hydrant (red) or post box (blue) by rnd
                    if (rnd01 < 0.55f)
                    {
                        mb.Cyl(0f, 0f, 0f, 0.1f, 0.09f, 0.05f, 8, RedDk, RedDk);
                        mb.Cyl(0f, 0.05f, 0f, 0.075f, 0.07f, 0.3f, 8, Red, Red);
                        mb.Cyl(0f, 0.35f, 0f, 0.1f, 0.08f, 0.05f, 8, Red, Mul(Red, 1.15f));
                        mb.Cyl(0f, 0.4f, 0f, 0.04f, 0.025f, 0.05f, 6, RedDk, RedDk);
                        mb.Drum(-0.13f, 0.2f, 0f, 0.13f, 0.2f, 0f, 0.045f, 6, RedDk, RedDk);
                    }
                    else
                    {
                        mb.Box(0f, 0f, 0f, 0.3f, 0.3f, 0.08f, ConcreteDk, ConcreteDk);
                        mb.Box(0f, 0.08f, 0f, 0.34f, 0.32f, 0.42f, NavyDk, BlueDk);
                        mb.Box(0f, 0.5f, 0f, 0.38f, 0.36f, 0.05f, Blue, Blue);
                        mb.Box(0f, 0.3f, 0.165f, 0.2f, 0.02f, 0.05f, Hex(0x1A1E22), Hex(0x1A1E22));
                    }
                    break;
                case 20: // jersey barrier row (2 with hazard stripes)
                    for (int i = 0; i < 2; i++)
                    {
                        float u = i == 0 ? -0.24f : 0.22f;
                        mb.BoxR(u, 0f, 0f, 0.5f, 0.26f, 0.22f, i == 0 ? 0.1f : -0.12f, Concrete, White, ConcreteDk);
                        mb.BoxR(u, 0.22f, 0f, 0.42f, 0.14f, 0.05f, i == 0 ? 0.1f : -0.12f, HazardK, HazardY, HazardK);
                    }
                    break;
                case 21: // sandbag wall
                    Sandbags(mb, 0f, 0f, 0f, 0.6f, 0.2f, 4, true, Hex(0xB5A27A), Hex(0x8E7C58));
                    Sandbags(mb, 0f, 0.11f, 0f, 0.5f, 0.2f, 3, true, Hex(0xC2AF86), Hex(0x98865F));
                    break;
                case 22: // parked car (sedan; colour by rnd)
                    {
                        Color cc = rnd01 < 0.25f ? Teal : (rnd01 < 0.5f ? Hex(0x8A3A32) : (rnd01 < 0.75f ? White : Steel));
                        mb.Box(0f, 0.1f, 0f, 0.44f, 0.88f, 0.2f, cc, Mul(cc, 1.1f), Mul(cc, 0.8f));
                        mb.Box(0f, 0.3f, -0.05f, 0.38f, 0.46f, 0.16f, cc, GlassBlue);
                        mb.Box(0f, 0.32f, 0.19f, 0.32f, 0.03f, 0.12f, GlassBlue, GlassBlue);
                        mb.Box(0f, 0.32f, -0.29f, 0.32f, 0.03f, 0.12f, GlassBlue, GlassBlue);
                        mb.Box(0f, 0.1f, 0.44f, 0.4f, 0.04f, 0.07f, SteelDk, SteelDk); mb.Box(0f, 0.1f, -0.44f, 0.4f, 0.04f, 0.07f, SteelDk, SteelDk);
                        mb.Box(-0.14f, 0.16f, 0.445f, 0.08f, 0.02f, 0.05f, Window, Window); mb.Box(0.14f, 0.16f, 0.445f, 0.08f, 0.02f, 0.05f, Window, Window);
                        WheelU(mb, -0.225f, 0.1f, 0.26f, 0.1f, 0.06f, Tyre, SteelDk); WheelU(mb, 0.225f, 0.1f, 0.26f, 0.1f, 0.06f, Tyre, SteelDk);
                        WheelU(mb, -0.225f, 0.1f, -0.26f, 0.1f, 0.06f, Tyre, SteelDk); WheelU(mb, 0.225f, 0.1f, -0.26f, 0.1f, 0.06f, Tyre, SteelDk);
                    }
                    break;
                case 23: // delivery van
                    {
                        Color cc = rnd01 < 0.5f ? White : Orange;
                        mb.Box(0f, 0.12f, 0.2f, 0.42f, 0.3f, 0.28f, cc, cc, SteelDk);
                        mb.Box(0f, 0.32f, 0.34f, 0.36f, 0.03f, 0.12f, GlassBlue, GlassBlue);
                        mb.Box(0f, 0.12f, -0.18f, 0.44f, 0.5f, 0.5f, cc, Mul(cc, 1.08f), SteelDk);
                        mb.Box(0f, 0.26f, -0.18f, 0.46f, 0.42f, 0.08f, rnd01 < 0.5f ? Teal : AmberDk, rnd01 < 0.5f ? Teal : AmberDk);
                        mb.Box(0f, 0.12f, 0.37f, 0.42f, 0.05f, 0.07f, SteelDk, SteelDk);
                        WheelU(mb, -0.225f, 0.1f, 0.26f, 0.1f, 0.06f, Tyre, SteelDk); WheelU(mb, 0.225f, 0.1f, 0.26f, 0.1f, 0.06f, Tyre, SteelDk);
                        WheelU(mb, -0.225f, 0.1f, -0.28f, 0.1f, 0.06f, Tyre, SteelDk); WheelU(mb, 0.225f, 0.1f, -0.28f, 0.1f, 0.06f, Tyre, SteelDk);
                    }
                    break;
                case 24: // old bus / long trailer
                    {
                        Color cc = rnd01 < 0.5f ? Hex(0xC9B26A) : Hex(0x7E8A92);
                        mb.Box(0f, 0.12f, 0f, 0.48f, 1.1f, 0.52f, cc, Mul(cc, 1.08f), Hex(0x4A4E52));
                        mb.Box(0f, 0.36f, 0f, 0.5f, 1.02f, 0.16f, GlassDark, GlassDark);
                        for (int i = 0; i < 4; i++) mb.Box(-0.2f + i * 0.13f, 0.38f, 0.555f, 0.025f, 0.03f, 0.13f, cc, cc);
                        mb.Box(0f, 0.46f, 0.555f, 0.46f, 0.03f, 0.08f, GlassBlue, GlassBlue);
                        mb.Box(0f, 0.14f, 0.56f, 0.48f, 0.05f, 0.08f, SteelDk, SteelDk);
                        mb.Box(0f, 0.2f, 0.56f, 0.1f, 0.02f, 0.05f, Window, Window);
                        WheelU(mb, -0.245f, 0.1f, 0.34f, 0.1f, 0.06f, Tyre, SteelDk); WheelU(mb, 0.245f, 0.1f, 0.34f, 0.1f, 0.06f, Tyre, SteelDk);
                        WheelU(mb, -0.245f, 0.1f, -0.34f, 0.1f, 0.06f, Tyre, SteelDk); WheelU(mb, 0.245f, 0.1f, -0.34f, 0.1f, 0.06f, Tyre, SteelDk);
                    }
                    break;
                case 25: // kiosk / newsstand
                    mb.Box(0f, 0f, 0f, 0.62f, 0.5f, 0.56f, Hex(0x8A6A4A), WoodDk);
                    mb.Box(0f, 0.02f, 0f, 0.66f, 0.54f, 0.1f, TealDk, TealDk);
                    mb.Box(0f, 0.3f, 0.26f, 0.5f, 0.05f, 0.22f, Hex(0x2A2E32), Glass);
                    mb.Box(0f, 0.42f, 0.305f, 0.5f, 0.2f, 0.05f, Wood, Sand);
                    for (int i = 0; i < 4; i++) mb.Box(-0.18f + i * 0.12f, 0.34f + (i % 2) * 0.05f, 0.37f, 0.09f, 0.02f, 0.07f, i % 2 == 0 ? Red : White, i % 2 == 0 ? Red : White);
                    mb.Gable(0f, 0.56f, 0f, 0.76f, 0.72f, 0.18f, iif(rnd01 < 0.5f, Teal, Orange), WoodDk, true);
                    mb.Box(0.2f, 0.6f, 0.3f, 0.12f, 0.06f, 0.1f, Amber, Gold);
                    break;
                case 26: // satellite dish (tripod)
                    mb.Cyl(0f, 0f, 0f, 0.03f, 0.025f, 0.34f, 5, dark, dark);
                    mb.Limb(-0.2f, 0f, -0.1f, 0f, 0.26f, 0f, 0.02f, 0.02f, 4, dark); mb.Limb(0.2f, 0f, -0.1f, 0f, 0.26f, 0f, 0.02f, 0.02f, 4, dark);
                    mb.Limb(0f, 0f, 0.22f, 0f, 0.26f, 0f, 0.02f, 0.02f, 4, dark);
                    mb.Drum(0f, 0.3f, -0.08f, 0f, 0.56f, 0.14f, 0.3f, 10, White, Bone);
                    mb.Limb(0f, 0.52f, 0.1f, 0f, 0.66f, 0.3f, 0.018f, 0.012f, 4, dark);
                    mb.Box(0.22f, 0.06f, 0.12f, 0.16f, 0.12f, 0.14f, Steel, SteelDk);
                    break;
                case 27: // hay bale + square bales
                    mb.Drum(-0.12f, 0.24f, 0f, 0.24f, 0.24f, 0f, 0.24f, 12, Hex(0xD9B45E), Hex(0xE7C878));
                    mb.Box(0.26f, 0f, 0.1f, 0.3f, 0.24f, 0.22f, Hex(0xC9A24E), Hex(0xD9B45E));
                    mb.Box(0.2f, 0f, -0.16f, 0.28f, 0.22f, 0.2f, Hex(0xB89244), Hex(0xC9A24E));
                    mb.Box(-0.3f, 0f, 0.14f, 0.26f, 0.22f, 0.2f, Hex(0xD9B45E), Hex(0xE7C878));
                    break;
                case 28: // well (stone ring + posts + roof + bucket)
                    mb.Cyl(0f, 0f, 0f, 0.28f, 0.28f, 0.34f, 10, Rock, ConcreteDk);
                    mb.Cyl(0f, 0.34f, 0f, 0.23f, 0.23f, 0.03f, 10, Hex(0x2E3A40), Hex(0x2E3A40));
                    mb.Box(-0.24f, 0.34f, 0f, 0.05f, 0.05f, 0.44f, WoodDk, Wood); mb.Box(0.24f, 0.34f, 0f, 0.05f, 0.05f, 0.44f, WoodDk, Wood);
                    mb.Gable(0f, 0.78f, 0f, 0.68f, 0.5f, 0.18f, RoofBrown, WoodDk, true);
                    mb.Drum(-0.22f, 0.62f, 0f, 0.22f, 0.62f, 0f, 0.035f, 6, Wood, Wood);
                    mb.Limb(0.22f, 0.62f, 0f, 0.34f, 0.48f, 0.06f, 0.018f, 0.018f, 4, WoodDk);
                    mb.Cyl(0f, 0.32f, 0.1f, 0.07f, 0.09f, 0.14f, 8, Wood, WoodDk);
                    break;
                case 29: // solar lamp post
                    mb.Cyl(0f, 0f, 0f, 0.06f, 0.04f, 0.82f, 5, dark, dark);
                    Solar(mb, 0.1f, 0.86f, 0f, 0.44f, 0.3f, Hex(0x2E4A6E), Steel);
                    mb.Box(-0.1f, 0.62f, 0f, 0.2f, 0.06f, 0.045f, dark, dark);
                    mb.Box(-0.18f, 0.56f, 0f, 0.12f, 0.1f, 0.05f, Window, Window);
                    break;
                case 30: // concrete pipe stack
                    mb.Drum(-0.3f, 0.16f, 0f, 0.1f, 0.16f, 0f, 0.16f, 10, Concrete, ConcreteDk);
                    mb.Drum(0f, 0.16f, 0.02f, 0.4f, 0.16f, 0.02f, 0.16f, 10, Concrete, Hex(0x24282C));
                    mb.Drum(-0.16f, 0.42f, 0.02f, 0.24f, 0.42f, 0.02f, 0.15f, 10, ConcreteDk, Hex(0x24282C));
                    mb.Drum(0.3f, 0.13f, 0.34f, 0.42f, 0.27f, 0.16f, 0.14f, 10, Concrete, Hex(0x24282C));
                    break;
                default: // 31 transformer cabinet
                    mb.Box(0f, 0f, 0f, 0.5f, 0.34f, 0.6f, Steel, SteelDk);
                    mb.Box(0f, 0.56f, 0f, 0.54f, 0.38f, 0.06f, SteelDk, SteelDk);
                    mb.Box(0f, 0.04f, 0f, 0.46f, 0.3f, 0.08f, ConcreteDk, ConcreteDk);
                    mb.Box(0f, 0.3f, 0.17f, 0.34f, 0.03f, 0.14f, HazardY, HazardY);
                    mb.Box(0f, 0.34f, 0.19f, 0.16f, 0.02f, 0.05f, HazardK, HazardK);
                    for (int i = 0; i < 3; i++) mb.Box(-0.12f + i * 0.12f, 0.12f, 0.17f, 0.03f, 0.03f, 0.12f, SteelDk, SteelDk);
                    mb.Limb(0.2f, 0.62f, 0f, 0.26f, 0.7f, 0f, 0.045f, 0.035f, 6, dark);
                    mb.Limb(0.26f, 0.7f, 0f, 0.4f, 0.68f, 0.1f, 0.035f, 0.03f, 6, dark);
                    break;
            }
        }
        static Color dustCol() { return Hex(0x7A7264); }
        static Color hexDust() { return Hex(0x6E665A); }
        static Color iif(bool c, Color a, Color b) { return c ? a : b; }

        // ---------------------------------------------------------------- BACKGROUND URBAN MASSING
        // kinds: 0 house, 1 midrise, 2 shed, 3 civic, 4 apartment block, 5 warehouse, 6 chapel, 7 factory, 8 petrol station, 9 tower
        public static void AddMassing(MeshBuilder mb, float centreX, float centreY, float baseY, float w, float d, float h, float rotRad, int kind, float rnd01, int biomeIndex)
        {
            mb.Set(centreX, centreY, baseY - 0.05f, rotRad, 1f);
            Color brick, roof, trim;
            switch (biomeIndex)
            {
                case 0: brick = Hex(0x9C8670); roof = Hex(0x5C4A44); trim = Hex(0x6E7A72); break;      // cold temperate
                case 1: brick = Hex(0xB59B78); roof = Hex(0x8E4E36); trim = Hex(0x8A7A64); break;      // temperate
                case 2: brick = Hex(0xC4A57A); roof = Hex(0x9C7E58); trim = Hex(0xB08A5E); break;      // arid
                default: brick = Hex(0xB89A72); roof = Hex(0x8A5438); trim = Hex(0x7E8A6A); break;     // tropical
            }
            Color wall = Mul(brick, 0.9f + rnd01 * 0.22f);
            Color roofC = rnd01 > 0.55f ? Hex(0x4E5A64) : roof;
            float hw = w * 0.5f, hd = d * 0.5f;
            if (kind == 0)
            {
                // house: body + gable roof + chimney + porch + eaves trim
                mb.Box(0f, 0.05f, 0f, w, d, h, wall, wall);
                mb.Gable(0f, 0.05f + h, 0f, w + 0.14f, d + 0.2f, Mathf.Min(0.66f, h * 0.55f), roofC, Mul(wall, 0.86f), w >= d);
                mb.Box(0f, 0.14f, hd + 0.01f, 0.22f, 0.05f, 0.24f, Hex(0x39444A), Hex(0x39444A));
                mb.Box(w * 0.28f, 0.05f + h + Mathf.Min(0.66f, h * 0.55f) * 0.45f, -d * 0.1f, 0.16f, 0.16f, 0.4f, Hex(0x7A6658), Hex(0x6A5648));
                mb.Box(0f, 0.14f, hd + 0.02f, 0.18f, 0.06f, 0.14f, Window, Window);
                mb.Box(w * 0.5f * 0.55f, 0.05f, hd + 0.02f, 0.16f, 0.06f, 0.14f, Window, Window);
                mb.Box(0f, 0.05f, hd + 0.1f, 0.34f, 0.2f, 0.04f, Mul(wall, 0.8f), Mul(wall, 0.8f));
            }
            else if (kind == 1)
            {
                // midrise: flat roof + parapet, cornice, ring of windows on the two visible faces, roof plant
                mb.Box(0f, 0.05f, 0f, w, d, h, wall, wall);
                mb.Box(0f, 0.05f + h, 0f, w + 0.1f, d + 0.1f, 0.1f, Mul(wall, 0.8f), roofC);
                mb.Box(0f, 0.05f + h * 0.5f, 0f, w + 0.05f, d + 0.05f, 0.05f, trim, trim);
                int fl = Mathf.Max(2, (int)(h / 0.5f));
                for (int f = 0; f < fl; f++)
                {
                    float y = 0.24f + f * (h / fl);
                    bool lit = ((f + (int)(rnd01 * 9)) % 4) == 0;
                    mb.Box(0f, y, hd + 0.004f, w * 0.78f, 0.05f, 0.16f, lit ? Window : Hex(0x46545C), lit ? Window : Hex(0x46545C));
                    mb.Box(hw + 0.004f, y, 0f, 0.05f, d * 0.7f, 0.16f, lit ? Glass : Hex(0x46545C), lit ? Glass : Hex(0x46545C));
                }
                mb.Box(0f, 0.05f + h + 0.1f, 0f, 0.36f, 0.3f, 0.18f, Mul(roofC, 0.9f), Mul(roofC, 1.1f));
                mb.Box(w * 0.22f, 0.05f + h + 0.08f, d * 0.1f, 0.2f, 0.2f, 0.14f, Steel, SteelDk);
                mb.Cyl(-w * 0.24f, 0.05f + h + 0.1f, -d * 0.12f, 0.02f, 0.012f, 0.5f, 4, SteelDk, SteelDk);
            }
            else if (kind == 2)
            {
                // shed / yard building: low body, ribbed roller door, sloped roof + roof box
                mb.Box(0f, 0.05f, 0f, w, d, h, Mul(wall, 0.86f), roofC);
                mb.Box(0f, 0.05f, hd + 0.004f, w * 0.46f, 0.05f, h * 0.74f, Hex(0x353F45), Hex(0x353F45));
                mb.Box(0f, 0.05f + h, 0f, w * 0.92f, d * 0.9f, 0.06f, roofC, Mul(roofC, 1.15f));
                mb.Box(w * 0.26f, 0.05f, hd + 0.02f, 0.2f, 0.05f, 0.18f, Window, Window);
                mb.Cyl(w * 0.3f, 0.05f + h, d * 0.2f, 0.08f, 0.06f, 0.3f, 6, SteelDk, SteelDk);
                mb.Box(0f, 0.05f + h + 0.04f, -d * 0.06f, w * 0.36f, d * 0.3f, 0.1f, Mul(roofC, 0.95f), Mul(roofC, 1.2f));
            }
            else if (kind == 3)
            {
                // civic hall: body + pediment portico + steps + dome/flag
                mb.Box(0f, 0.05f, 0f, w, d, h * 0.78f, Mul(wall, 1.06f), Mul(wall, 1.06f));
                mb.Box(0f, 0.05f + h * 0.78f - 0.05f, 0f, w + 0.08f, d + 0.08f, 0.07f, trim, trim);
                mb.Box(0f, 0.05f + h * 0.78f, 0f, w * 0.7f, d * 0.72f, 0.06f, roofC, roofC);
                // portico on the +v face
                for (int i = 0; i < 4; i++) mb.Box(-w * 0.34f + i * w * 0.226f, 0.05f, hd + 0.18f, 0.055f, 0.055f, h * 0.5f, Mul(wall, 1.14f), Mul(wall, 1.14f));
                mb.Box(0f, 0.05f + h * 0.5f, hd + 0.18f, w * 0.86f, 0.34f, 0.06f, trim, trim);
                mb.Gable(0f, 0.11f + h * 0.5f, hd + 0.18f, w * 0.86f, 0.1f, h * 0.22f, roofC, Mul(wall, 0.86f), true);
                mb.Cyl(w * 0.22f, 0.05f + h * 0.84f, -d * 0.15f, 0.16f, 0.14f, 0.16f, 8, trim, trim);
                mb.Cyl(w * 0.22f, 0.05f + h * 0.84f + 0.16f, -d * 0.15f, 0.14f, 0.03f, 0.16f, 8, Gold, Gold);
                mb.Box(0f, 0.05f, hd + 0.04f, 0.26f, 0.05f, h * 0.34f, DoorDark(), DoorDark());
                mb.Box(0f, 0.05f + h * 0.36f, hd + 0.06f, w * 0.5f, 0.06f, 0.06f, trim, trim);
                mb.Box(0f, 0.06f, hd + 0.34f, w * 0.5f, 0.12f, h * 0.14f, Window, Window);
            }
            else if (kind == 4)
            {
                // apartment block: balcony bands + mansard roof + roof dormers
                mb.Box(0f, 0.05f, 0f, w, d, h, wall, wall);
                mb.Cyl(0f, 0.05f + h, 0f, Mathf.Max(hw, hd) * 1.22f, Mathf.Max(hw, hd) * 0.5f, 0.34f, 4, roofC, Mul(roofC, 1.12f), false, 0.785398f);
                int fl = Mathf.Max(2, (int)(h / 0.56f));
                for (int f = 0; f < fl; f++)
                {
                    float y = 0.2f + f * (h / fl);
                    mb.Box(0f, y, hd + 0.07f, w * 0.9f, 0.16f, 0.04f, Mul(wall, 0.82f), Mul(wall, 0.9f));
                    mb.Box(0f, y + 0.04f, hd + 0.14f, w * 0.9f, 0.03f, 0.13f, trim, trim);
                    for (int i = 0; i < 3; i++)
                    {
                        bool lit = ((f * 3 + i + (int)(rnd01 * 7)) % 5) == 0;
                        mb.Box(-w * 0.26f + i * w * 0.26f, y + 0.05f, hd + 0.03f, 0.16f, 0.05f, 0.16f, lit ? Window : GlassDark, lit ? Window : GlassDark);
                    }
                    mb.Box(hw + 0.02f, y + 0.06f, 0f, 0.05f, d * 0.72f, 0.15f, GlassDark, GlassDark);
                }
                mb.Box(0f, 0.05f + h + 0.14f, 0f, w * 0.34f, d * 0.34f, 0.14f, Mul(wall, 0.9f), roofC);
            }
            else if (kind == 5)
            {
                // warehouse: long low gable, loading doors, roof vents
                mb.Box(0f, 0.05f, 0f, w, d, h, Mul(wall, 0.9f), Mul(wall, 0.9f));
                mb.Gable(0f, 0.05f + h, 0f, w + 0.12f, d + 0.18f, Mathf.Min(0.4f, h * 0.5f), roofC, Mul(wall, 0.84f), w >= d);
                for (int i = 0; i < 2; i++) mb.Box(-w * 0.22f + i * w * 0.44f, 0.05f, hd + 0.01f, w * 0.26f, 0.05f, h * 0.74f, Hex(0x3A444C), Hex(0x3A444C));
                mb.Box(0f, 0.05f + h * 0.5f, hd + 0.03f, w * 0.9f, 0.04f, 0.05f, trim, trim);
                mb.Box(w * 0.22f, 0.05f + h + 0.16f, d * 0.1f, 0.2f, 0.2f, 0.14f, Steel, SteelDk);
                mb.Box(-w * 0.2f, 0.05f + h + 0.12f, -d * 0.1f, 0.18f, 0.18f, 0.12f, Steel, SteelDk);
            }
            else if (kind == 6)
            {
                // chapel: nave + gable roof + steeple with spire + rose window
                mb.Box(0f, 0.05f, -d * 0.08f, w * 0.82f, d * 0.8f, h * 0.62f, Mul(wall, 1.02f), Mul(wall, 1.02f));
                mb.Gable(0f, 0.05f + h * 0.62f, -d * 0.08f, w * 0.88f, d * 0.86f, h * 0.36f, roofC, Mul(wall, 0.86f), false);
                for (int i = 0; i < 3; i++) mb.Box(-w * 0.26f + i * w * 0.26f, h * 0.24f, d * 0.325f, 0.1f, 0.04f, h * 0.3f, GlassBlue, GlassBlue);
                // bell tower + spire at the +v corner
                mb.Box(w * 0.24f, 0.05f, d * 0.3f, 0.34f, 0.34f, h * 1.02f, Mul(wall, 1.06f), Mul(wall, 1.06f));
                mb.Box(w * 0.24f, h * 0.78f, d * 0.47f, 0.14f, 0.04f, 0.18f, GlassDark, GlassDark);
                mb.Cyl(w * 0.24f, 0.05f + h * 1.02f, d * 0.3f, 0.27f, 0.03f, 0.62f, 4, roofC, Mul(roofC, 1.1f), false, 0.785398f);
                mb.Box(w * 0.24f, 0.67f + h, d * 0.3f, 0.03f, 0.03f, 0.22f, Gold, Gold);
                mb.Box(w * 0.24f + 0.06f, 0.66f + h, d * 0.3f, 0.14f, 0.02f, 0.05f, Gold, Gold);
            }
            else if (kind == 7)
            {
                // factory: sawtooth roof + tall chimney + silos
                mb.Box(0f, 0.05f, 0f, w, d, h * 0.72f, Mul(wall, 0.9f), Mul(wall, 0.9f));
                int teeth = 3;
                for (int i = 0; i < teeth; i++)
                {
                    float u0 = -hw + i * (w / teeth);
                    mb.Slope(u0, u0 + w / teeth * 0.96f, -hd, hd, 0.05f + h * 0.72f + 0.32f, 0.05f + h * 0.72f, GlassBlue, trim);
                    mb.Box(u0 + w / teeth * 0.48f, h * 0.72f, 0f, w / teeth * 0.96f, d * 0.96f, 0.03f, trim, trim);
                }
                mb.Cyl(hw * 0.72f, 0.05f, -hd * 0.6f, 0.12f, 0.09f, h * 1.5f, 8, Mul(wall, 0.7f), Hex(0x4A4440));
                mb.Cyl(hw * 0.72f, 0.05f + h * 1.5f - 0.08f, -hd * 0.6f, 0.13f, 0.13f, 0.08f, 8, RedDk, RedDk);
                mb.Box(0f, 0.05f, hd + 0.01f, w * 0.4f, 0.05f, h * 0.42f, Hex(0x353F45), Hex(0x353F45));
            }
            else if (kind == 8)
            {
                // petrol station: kiosk + canopy on 4 posts + price sign + pump island
                mb.Box(-w * 0.2f, 0.05f, -d * 0.2f, w * 0.42f, d * 0.42f, h * 0.72f, Mul(wall, 1.04f), Mul(wall, 1.04f));
                mb.Box(-w * 0.2f, 0.05f + h * 0.72f, -d * 0.2f, w * 0.46f, d * 0.46f, 0.06f, trim, trim);
                mb.Box(-w * 0.2f, h * 0.34f, -d * 0.2f + d * 0.215f, w * 0.3f, 0.03f, 0.16f, GlassBlue, GlassBlue);
                for (int i = 0; i < 4; i++) mb.Box((i & 1) == 0 ? 0.04f : w * 0.5f, 0.05f, (i & 2) == 0 ? 0.02f : d * 0.44f, 0.045f, 0.045f, h * 0.7f, SteelDk, SteelDk);
                mb.Box(w * 0.28f, 0.05f + h * 0.7f, d * 0.22f, w * 0.72f, d * 0.62f, 0.07f, White, Bone);
                mb.Box(w * 0.28f, 0.05f + h * 0.7f - 0.05f, d * 0.22f, w * 0.74f, d * 0.64f, 0.06f, Red, Red);
                mb.Box(0.1f, 0.05f, 0.2f, 0.34f, 0.16f, 0.06f, ConcreteDk, Concrete);
                for (int i = 0; i < 2; i++) { mb.Box(0.0f + i * 0.2f, 0.11f, 0.2f, 0.1f, 0.1f, 0.24f, White, Red); mb.Box(0.0f + i * 0.2f, 0.24f, 0.26f, 0.07f, 0.02f, 0.05f, Window, Window); }
                mb.Box(w * 0.42f, 0.05f, -d * 0.48f, 0.06f, 0.06f, h * 0.9f, SteelDk, SteelDk);
                mb.Box(w * 0.42f, 0.05f + h * 0.9f, -d * 0.48f, 0.26f, 0.07f, 0.3f, Amber, Amber);
            }
            else
            {
                // tower: tall office with glass bands, setback crown, antenna + roof plant
                mb.Box(0f, 0.05f, 0f, w, d, h * 0.72f, wall, wall);
                int fl = Mathf.Max(3, (int)(h * 0.72f / 0.42f));
                for (int f = 0; f < fl; f++)
                {
                    float y = 0.2f + f * (h * 0.72f / fl);
                    Color band = ((f * 5 + (int)(rnd01 * 11)) % 6) == 0 ? Window : GlassBlue;
                    mb.Box(0f, y, hd + 0.01f, w * 0.84f, 0.04f, h * 0.72f / fl * 0.5f, band, band);
                    mb.Box(hw + 0.01f, y, 0f, 0.04f, d * 0.78f, h * 0.72f / fl * 0.5f, band, band);
                }
                mb.Box(0f, 0.05f + h * 0.72f, 0f, w * 0.74f, d * 0.74f, h * 0.2f, Mul(wall, 0.94f), Mul(wall, 0.9f));
                mb.Box(0f, 0.05f + h * 0.92f, 0f, w * 0.52f, d * 0.52f, h * 0.1f, Mul(wall, 0.88f), roofC);
                mb.Box(0f, 0.05f + h * 0.72f, 0f, w * 0.8f, d * 0.8f, 0.06f, trim, trim);
                mb.Cyl(0f, 0.12f + h, 0f, 0.03f, 0.015f, 0.6f, 4, SteelDk, SteelDk);
                mb.Box(0f, 0.05f + h + 0.03f, d * 0.14f, w * 0.3f, d * 0.24f, 0.12f, Steel, SteelDk);
                mb.Box(0f, 0.05f + h * 0.92f, hd * 0.4f, 0.18f, 0.18f, 0.12f, Steel, SteelDk);
            }
        }

        // ---------------------------------------------------------------- GATE MARKERS
        /// <summary>Gate marker: two striped posts + chevron on the ground at a gate tile (N/E/S/W inward direction = gateIndex 0..3).</summary>
        public static void AddGate(MeshBuilder mb, int gateIndex, float tileX, float tileY, float baseY)
        {
            float rot = gateIndex == 0 ? 180f : (gateIndex == 1 ? 90f : (gateIndex == 2 ? 0f : 270f));
            mb.Set(tileX, tileY, baseY, rot * 0.0174533f, 1f);
            Color post = Hex(0xE8E2D0), band = Hex(0xE5604A), amber = Hex(0xF2B84B);
            mb.Box(-0.95f, 0f, -0.6f, 0.16f, 0.16f, 0.08f, ConcreteDk, ConcreteDk);
            mb.Box(0.95f, 0f, -0.6f, 0.16f, 0.16f, 0.08f, ConcreteDk, ConcreteDk);
            mb.Box(-0.95f, 0.08f, -0.6f, 0.13f, 0.13f, 0.5f, post, post);
            mb.Box(-0.95f, 0.3f, -0.6f, 0.15f, 0.15f, 0.09f, band, band);
            mb.Box(0.95f, 0.08f, -0.6f, 0.13f, 0.13f, 0.5f, post, post);
            mb.Box(0.95f, 0.3f, -0.6f, 0.15f, 0.15f, 0.09f, band, band);
            mb.Box(0f, 0.46f, -0.6f, 2.04f, 0.11f, 0.1f, band, band);
            mb.Box(0f, 0.5f, -0.6f, 0.9f, 0.02f, 0.06f, amber, amber);
            mb.Box(-0.98f, 0.56f, -0.6f, 0.06f, 0.06f, 0.08f, Amber, Amber); mb.Box(0.98f, 0.56f, -0.6f, 0.06f, 0.06f, 0.08f, Amber, Amber);
            // ground chevron (flat triangles, oriented up)
            float y = 0.09f;
            Color c = amber;
            Vector3 below = mb.P(0f, -1f, 0.5f);
            Vector3 a = mb.P(-0.58f, y, 0.2f), b = mb.P(0f, y, 0.98f), d = mb.P(0.58f, y, 0.2f);
            Vector3 e = mb.P(-0.58f, y, -0.06f), f = mb.P(0f, y, 0.72f), g = mb.P(0.58f, y, -0.06f);
            mb.RawTri(a, b, d, below, c);
            mb.RawTri(e, f, g, below, c);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace RecoveryTide.Unity
{
    // ================================================================ POI SHELLS (14 standard sites) + KEY SITES (4 x 3 states) + CACHE
    public static partial class WorldModels
    {
        public static Mesh BuildPoiMesh(string kind, int state)
        {
            MeshBuilder m = NewLocal();
            AddPoi(m, kind, state);
            return m.ToMesh("poi_" + (kind ?? "warehouse") + (state > 0 ? "_cleared" : ""));
        }

        static void Debris(MeshBuilder m, float u, float y, float v, float s, Color a, Color b, float yaw)
        {
            m.BoxR(u, y, v, 0.26f * s, 0.2f * s, 0.14f * s, yaw, a, b, a);
            m.BoxR(u + 0.18f * s, y, v + 0.12f * s, 0.16f * s, 0.14f * s, 0.1f * s, yaw + 0.5f, b, a, b);
            m.BoxR(u - 0.14f * s, y, v - 0.14f * s, 0.12f * s, 0.12f * s, 0.08f * s, yaw + 1.1f, a, a, a);
        }

        static void RubblePile(MeshBuilder m, float u, float y, float v, float s, Color a, Color b)
        {
            m.Cyl(u, y, v, 0.3f * s, 0.16f * s, 0.16f * s, 7, a, b);
            m.BoxR(u + 0.2f * s, y, v + 0.1f * s, 0.2f * s, 0.18f * s, 0.12f * s, 0.4f, b, a, b);
            m.BoxR(u - 0.2f * s, y, v - 0.12f * s, 0.16f * s, 0.14f * s, 0.1f * s, 1.1f, a, b, a);
            m.Limb(u, y + 0.08f, v, u + 0.22f * s, y + 0.34f * s, v - 0.1f * s, 0.016f, 0.012f, 4, SteelDk);
        }

        static void ClearPad(MeshBuilder m)
        {
            m.Box(0f, 0.02f, 0f, 1.86f, 1.86f, 0.06f, Hex(0x9A978A), Hex(0xA8A598));
        }

        static void FenceRun(MeshBuilder m, float u0, float v0, float u1, float v1, float h, Color col)
        {
            int n = Mathf.Max(2, (int)(Mathf.Sqrt((u1 - u0) * (u1 - u0) + (v1 - v0) * (v1 - v0)) / 0.22f) + 1);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                float u = u0 + (u1 - u0) * t, v = v0 + (v1 - v0) * t;
                m.Box(u, 0.06f, v, 0.04f, 0.04f, h, col, col);
            }
            m.Limb(u0, 0.06f + h * 0.8f, v0, u1, 0.06f + h * 0.8f, v1, 0.02f, 0.02f, 4, col);
            m.Limb(u0, 0.06f + h * 0.4f, v0, u1, 0.06f + h * 0.4f, v1, 0.018f, 0.018f, 4, col);
        }

        public static void AddPoi(MeshBuilder m, string kind, int state)
        {
            bool cleared = state > 0;
            Color dust = Hex(0x7A7264);
            if (cleared) ClearPad(m);
            switch (kind)
            {
                case "fuel_depot": PoiFuel(m, cleared, dust); break;
                case "machine": PoiMachine(m, cleared, dust); break;
                case "hardware": PoiHardware(m, cleared, dust); break;
                case "vehicle_depot": PoiVehicleDepot(m, cleared, dust); break;
                case "data": PoiData(m, cleared, dust); break;
                case "hospital": PoiHospital(m, cleared, dust); break;
                case "grain": PoiGrain(m, cleared, dust); break;
                case "watertower": PoiWaterTower(m, cleared, dust); break;
                case "pharmacy": PoiPharmacy(m, cleared, dust); break;
                case "police": PoiPolice(m, cleared, dust); break;
                case "apartments": PoiApartments(m, cleared, dust); break;
                case "solar": PoiSolar(m, cleared, dust); break;
                case "relay": PoiRelay(m, cleared, dust); break;
                default: PoiWarehouse(m, cleared, dust); break;
            }
        }

        static void PoiFuel(MeshBuilder m, bool cleared, Color dust)
        {
            Color acc = Amber, accDk = AmberDk, body = Hex(0xCBC5B4);
            m.Box(0f, 0.04f, 0f, 1.66f, 1.6f, 0.05f, dust, Mul(dust, 1.18f));
            if (cleared) m.Box(0f, 0.09f, 0f, 1.5f, 1.44f, 0.03f, Concrete, Concrete);
            // horizontal fuel tanks on cradles (two, along u)
            for (int t = 0; t < 2; t++)
            {
                float v = t == 0 ? -0.42f : 0.02f;
                m.Drum(-0.42f, 0.36f, v, 0.46f, 0.36f, v, 0.2f, 12, t == 0 ? body : Hex(0xB8AE98), Mul(body, 1.08f));
                m.Drum(-0.24f, 0.36f, v, -0.14f, 0.36f, v, 0.21f, 12, acc, acc);
                m.Drum(0.22f, 0.36f, v, 0.24f, 0.36f, v, 0.21f, 12, accDk, accDk);
                m.Box(-0.24f, 0.12f, v, 0.1f, 0.4f, 0.16f, ConcreteDk, ConcreteDk); m.Box(0.24f, 0.12f, v, 0.1f, 0.4f, 0.16f, ConcreteDk, ConcreteDk);
                m.Cyl(-0.16f, 0.56f, v, 0.05f, 0.04f, 0.06f, 6, SteelDk, SteelDk);
            }
            // pipe manifold + pump island + canopy
            m.Limb(-0.5f, 0.14f, 0.3f, -0.5f, 0.14f, -0.6f, 0.04f, 0.04f, 5, accDk);
            m.Limb(-0.5f, 0.14f, 0.3f, 0.6f, 0.14f, 0.3f, 0.04f, 0.04f, 5, SteelDk);
            m.Box(0.18f, 0.09f, 0.46f, 1.1f, 0.34f, 0.08f, ConcreteDk, Concrete);
            for (int p = 0; p < 2; p++)
            {
                float u = -0.12f + p * 0.52f;
                m.Box(u, 0.17f, 0.46f, 0.2f, 0.16f, 0.34f, White, Bone);
                m.Box(u, 0.36f, 0.54f, 0.14f, 0.03f, 0.1f, Window, Window);
                m.Box(u, 0.25f, 0.545f, 0.14f, 0.03f, 0.06f, acc, acc);
                m.Limb(u + 0.11f, 0.3f, 0.46f, u + 0.17f, 0.2f, 0.46f, 0.02f, 0.02f, 4, SteelDk);
            }
            // canopy on 4 posts with amber fascia
            for (int i = 0; i < 4; i++) m.Box((i & 1) == 0 ? -0.4f : 0.66f, 0.17f, (i & 2) == 0 ? 0.28f : 0.68f, 0.05f, 0.05f, 0.7f, SteelDk, SteelDk);
            m.Box(0.13f, 0.87f, 0.48f, 1.3f, 0.56f, 0.08f, White, Bone);
            m.Box(0.13f, 0.83f, 0.76f, 1.32f, 0.04f, 0.12f, acc, acc);
            m.Box(0.13f, 0.95f, 0.48f, 0.5f, 0.3f, 0.05f, accDk, acc);
            // drums + crates + state
            if (cleared) { DrumBarrel(m, -0.66f, 0.09f, 0.6f, acc, accDk); DrumBarrel(m, -0.52f, 0.09f, 0.66f, Red, RedDk); Crate(m, 0.68f, 0.09f, -0.5f, 0.22f, Amber, Gold, 0.2f); }
            else { m.Cyl(0.3f, 0.1f, 0.5f, 0.3f, 0.26f, 0.02f, 8, Hex(0x2A2622), Hex(0x2A2622)); Debris(m, 0.62f, 0.09f, -0.56f, 1f, dust, ConcreteDk, 0.4f); m.BoxR(-0.66f, 0.48f, 0.6f, 0.26f, 0.26f, 0.34f, 0.5f, Hex(0x8A7A60), Hex(0x9A8A6E), Hex(0x8A7A60)); }
        }

        static void PoiMachine(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = Steel, wallDk = SteelDk, acc = Orange, accDk = OrangeDk;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // sawtooth shed (back half)
            m.Box(-0.05f, 0.1f, -0.22f, 1.3f, 0.84f, 0.56f, wall, wall);
            m.Box(-0.05f, 0.1f, -0.22f, 1.36f, 0.9f, 0.1f, wallDk, ConcreteDk);
            for (int i = 0; i < 2; i++)
            {
                float u = -0.4f + i * 0.66f;
                m.Slope(u - 0.3f, u + 0.3f, -0.56f, 0.14f, 0.84f, 0.7f, GlassBlue, acc);
                m.Box(u + 0.3f, 0.64f, -0.22f, 0.05f, 0.86f, 0.2f, acc, acc);
            }
            m.Box(-0.45f, 0.1f, 0.22f, 0.4f, 0.05f, 0.42f, DoorDark(), DoorDark());
            m.Box(0.3f, 0.1f, 0.22f, 0.5f, 0.05f, 0.34f, DoorDark(), DoorDark());
            for (int r = 0; r < 3; r++) m.Box(0.3f, 0.14f + r * 0.09f, 0.25f, 0.5f, 0.02f, 0.025f, Hex(0x4E5961), Hex(0x4E5961));
            // chimney + gantry beam
            m.Cyl(-0.6f, 0.1f, -0.5f, 0.09f, 0.07f, 1.3f, 8, wallDk, SteelDk);
            m.Cyl(-0.6f, 0.7f, -0.5f, 0.1f, 0.1f, 0.08f, 8, acc, acc);
            m.Box(-0.1f, 0.86f, 0.14f, 1.44f, 0.08f, 0.08f, acc, accDk);
            m.Box(-0.72f, 0.12f, 0.14f, 0.08f, 0.08f, 0.8f, wallDk, wallDk); m.Box(0.5f, 0.12f, 0.14f, 0.08f, 0.08f, 0.8f, wallDk, wallDk);
            m.Limb(0.1f, 0.82f, 0.14f, 0.1f, 0.5f, 0.14f, 0.016f, 0.016f, 4, SteelDk);
            m.Box(0.1f, 0.42f, 0.14f, 0.1f, 0.1f, 0.1f, acc, accDk);
            // yard: lathe block, gears, scrap, drums
            m.Box(0.14f, 0.1f, 0.46f, 0.6f, 0.3f, 0.26f, wall, Steel);
            m.Drum(-0.06f, 0.3f, 0.46f, 0.34f, 0.3f, 0.46f, 0.11f, 10, SteelDk, acc);
            m.Cyl(-0.5f, 0.1f, 0.5f, 0.16f, 0.16f, 0.06f, 10, SteelDk, Steel); m.Cyl(-0.24f, 0.1f, 0.64f, 0.11f, 0.11f, 0.05f, 10, acc, accDk);
            Crate(m, 0.66f, 0.1f, 0.54f, 0.22f, wallDk, Steel, 0.2f);
            DrumBarrel(m, -0.68f, 0.1f, 0.62f, acc, accDk);
            if (!cleared) { Debris(m, 0.56f, 0.1f, 0.2f, 1f, dust, wallDk, 0.6f); RubblePile(m, -0.5f, 0.1f, 0.24f, 0.9f, wallDk, dust); m.Limb(0.2f, 0.84f, 0.14f, 0.42f, 0.5f, 0.2f, 0.04f, 0.03f, 4, wallDk); }
        }

        static void PoiHardware(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = Hex(0xB99A74), wallDk = Hex(0x9A7E5E), acc = Green, accDk = GreenDk, roof = Hex(0x4E5A64);
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // shop block (back)
            m.Box(-0.06f, 0.1f, -0.26f, 1.4f, 0.84f, 0.72f, wall, wall);
            m.Box(-0.06f, 0.1f, -0.26f, 1.46f, 0.9f, 0.12f, wallDk, ConcreteDk);
            m.Box(-0.06f, 0.76f, -0.26f, 1.48f, 0.92f, 0.1f, acc, Mul(acc, 1.1f));
            m.Box(-0.06f, 0.86f, -0.26f, 1.36f, 0.8f, 0.06f, SteelDk, roof);
            // storefront glass + door + green/white striped awning
            WinGrid(m, -0.06f, 0.17f, 1.06f, 3, 1, 0.3f, 0f, 0.3f, 0.3f, GlassBlue, accDk);
            m.Box(-0.5f, 0.12f, 0.185f, 0.2f, 0.05f, 0.42f, DoorDark(), DoorDark());
            for (int i = 0; i < 8; i++) m.Box(-0.62f + i * 0.16f, 0.58f, 0.28f, 0.16f, 0.26f, 0.06f, i % 2 == 0 ? acc : White, i % 2 == 0 ? acc : White);
            m.Box(-0.06f, 0.64f, 0.42f, 1.3f, 0.04f, 0.1f, accDk, acc);
            // roof sign board
            m.Box(-0.06f, 0.94f, 0.0f, 0.9f, 0.08f, 0.3f, accDk, acc);
            m.Box(-0.06f, 1.0f, 0.05f, 0.6f, 0.02f, 0.08f, White, White);
            for (int i = 0; i < 2; i++) m.Box(-0.36f + i * 0.6f, 0.92f, 0.0f, 0.05f, 0.05f, 0.3f, SteelDk, SteelDk);
            // yard: timber stack, pipe bundle, ladders, crates
            for (int i = 0; i < 3; i++) m.Box(-0.52f, 0.1f + i * 0.07f, 0.48f, 0.8f, 0.16f, 0.06f, Wood, WoodDk);
            m.Box(-0.52f, 0.31f, 0.42f, 0.84f, 0.04f, 0.04f, WoodDk, WoodDk); m.Box(-0.52f, 0.31f, 0.54f, 0.84f, 0.04f, 0.04f, WoodDk, WoodDk);
            for (int i = 0; i < 3; i++) m.Drum(0.24f, 0.14f, 0.48f + i * 0.1f, 0.62f, 0.14f, 0.48f + i * 0.1f, 0.045f, 6, Steel, SteelDk);
            m.Box(0.58f, 0.1f, 0.42f, 0.05f, 0.05f, 1.0f, Wood, WoodDk);
            for (int i = 0; i < 5; i++) m.Box(0.58f, 0.2f + i * 0.17f, 0.42f, 0.16f, 0.03f, 0.03f, WoodDk, WoodDk);
            Crate(m, 0.5f, 0.1f, 0.16f, 0.22f, Amber, Gold, 0.2f); Crate(m, -0.66f, 0.1f, 0.6f, 0.2f, Khaki, Sand, 0.3f);
            if (!cleared) { m.Box(-0.06f, 0.9f, 0.42f, 0.3f, 0.06f, 0.3f, dust, dust); Debris(m, 0.16f, 0.1f, 0.62f, 1f, dust, wallDk, 0.5f); m.Limb(0.2f, 0.9f, 0.0f, 0.34f, 1.06f, 0.06f, 0.03f, 0.02f, 4, wallDk); }
        }

        static void PoiVehicleDepot(MeshBuilder m, bool cleared, Color dust)
        {
            Color roof = RoofSlate, wall = WallCool, acc = Orange, accDk = OrangeDk;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // open shed: 4 posts + flat roof + side wall
            m.Box(-0.02f, 0.1f, -0.3f, 1.44f, 0.78f, 0.06f, ConcreteDk, Concrete);
            for (int i = 0; i < 4; i++) m.Box((i & 1) == 0 ? -0.64f : 0.6f, 0.14f, (i & 2) == 0 ? -0.62f : 0.06f, 0.08f, 0.08f, 0.74f, SteelDk, Steel);
            m.Box(0.66f, 0.14f, -0.3f, 0.06f, 0.8f, 0.74f, wall, wall);
            m.Box(-0.02f, 0.88f, -0.3f, 1.5f, 0.92f, 0.08f, roof, Mul(roof, 1.1f));
            m.Box(-0.02f, 0.84f, 0.14f, 1.52f, 0.06f, 0.12f, acc, acc);
            // service bay details: workbench, tyres, drums, hoist
            m.Box(-0.34f, 0.16f, -0.42f, 0.5f, 0.26f, 0.28f, wall, Steel);
            m.Box(-0.34f, 0.44f, -0.42f, 0.54f, 0.3f, 0.05f, accDk, acc);
            for (int i = 0; i < 3; i++) m.Drum(0.26f, 0.16f + i * 0.1f, -0.36f, 0.26f, 0.26f + i * 0.1f, -0.36f, 0.17f, 10, Tyre, Hex(0x3A3D42));
            m.Box(-0.02f, 0.8f, -0.28f, 0.1f, 0.5f, 0.08f, acc, accDk);
            m.Limb(-0.02f, 0.78f, -0.2f, -0.02f, 0.46f, -0.2f, 0.018f, 0.018f, 4, SteelDk);
            m.Box(-0.02f, 0.4f, -0.2f, 0.14f, 0.1f, 0.08f, SteelDk, SteelDk);
            // yard: wrecked bus / van + barriers + oil drums
            if (cleared)
            {
                m.Box(0.16f, 0.12f, 0.52f, 0.7f, 0.34f, 0.3f, Khaki, Sand); m.Box(0.16f, 0.28f, 0.7f, 0.54f, 0.04f, 0.16f, GlassBlue, GlassBlue);
                m.Box(0.16f, 0.42f, 0.52f, 0.54f, 0.3f, 0.04f, White, White);
                WheelU(m, -0.2f, 0.1f, 0.52f, 0.08f, 0.05f, Tyre, SteelDk); WheelU(m, 0.52f, 0.1f, 0.52f, 0.08f, 0.05f, Tyre, SteelDk);
                m.Box(-0.5f, 0.1f, 0.52f, 0.3f, 0.14f, 0.14f, Concrete, White); m.Box(-0.5f, 0.24f, 0.52f, 0.3f, 0.14f, 0.04f, acc, acc);
            }
            else
            {
                m.BoxR(0.14f, 0.1f, 0.52f, 0.7f, 0.36f, 0.24f, 0.25f, Hex(0x7A6E5A), dust, Hex(0x7A6E5A));
                Debris(m, -0.38f, 0.1f, 0.58f, 1f, dust, ConcreteDk, 0.7f);
                m.BoxR(-0.4f, 0.1f, 0.54f, 0.3f, 0.14f, 0.14f, -0.5f, Concrete, White, Concrete);
            }
            DrumBarrel(m, 0.62f, 0.1f, 0.44f, acc, accDk); DrumBarrel(m, 0.5f, 0.1f, 0.64f, Steel, SteelDk);
        }

        static void PoiData(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = Hex(0x9AA0A6), wallDk = Hex(0x6E757C), acc = Blue, accDk = BlueDk;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // windowless data hall with blue band + roof chillers
            m.Box(-0.04f, 0.1f, -0.14f, 1.26f, 1.0f, 0.72f, wall, wall);
            m.Box(-0.04f, 0.1f, -0.14f, 1.32f, 1.06f, 0.12f, wallDk, ConcreteDk);
            m.Box(-0.04f, 0.62f, -0.14f, 1.32f, 1.06f, 0.1f, acc, Mul(acc, 1.12f));
            m.Box(-0.04f, 0.8f, -0.14f, 1.2f, 0.94f, 0.06f, SteelDk, Steel);
            // louvre vents on facade + secure door
            for (int i = 0; i < 4; i++) m.Box(-0.42f + i * 0.3f, 0.26f + i * 0.07f, 0.37f, 0.9f, 0.03f, 0.035f, wallDk, wallDk);
            m.Box(0.44f, 0.12f, 0.38f, 0.24f, 0.05f, 0.36f, accDk, acc);
            m.Box(0.44f, 0.34f, 0.41f, 0.1f, 0.02f, 0.06f, GlassBlue, GlassBlue);
            // roof: 3 chiller units with fan drums + cable trays
            for (int i = 0; i < 3; i++)
            {
                float u = -0.46f + i * 0.42f;
                m.Box(u, 0.86f, -0.28f, 0.34f, 0.44f, 0.2f, Steel, SteelDk);
                m.Cyl(u, 1.06f, -0.28f, 0.14f, 0.14f, 0.035f, 10, SteelDk, Hex(0x3A4046));
                m.Cyl(u, 1.08f, -0.28f, 0.06f, 0.05f, 0.03f, 6, Steel, SteelDk);
            }
            // side cable duct + generator enclosure + dish mast
            m.Box(-0.7f, 0.12f, 0.1f, 0.16f, 0.9f, 0.3f, Steel, SteelDk);
            m.Box(0.66f, 0.12f, -0.4f, 0.3f, 0.46f, 0.36f, accDk, acc);
            m.Limb(0.66f, 0.3f, -0.2f, 0.56f, 0.3f, 0.2f, 0.035f, 0.035f, 5, SteelDk);
            Lattice(m, 0.56f, 0.12f, 0.52f, 0.1f, 0.03f, 1.1f, 4, SteelDk, acc);
            Dish(m, 0.56f, 1.16f, 0.52f, 0.13f, White, Bone);
            Beacon(m, 0.56f, 1.34f, 0.52f, cleared ? acc : dust, 0.14f);
            if (!cleared) { Debris(m, -0.56f, 0.1f, 0.52f, 1f, dust, wallDk, 0.3f); m.BoxR(0.12f, 0.86f, 0.12f, 0.4f, 0.3f, 0.06f, 0.5f, dust, wallDk, dust); }
            else { m.Box(-0.56f, 0.1f, 0.52f, 0.3f, 0.26f, 0.16f, accDk, acc); m.Box(-0.56f, 0.26f, 0.52f, 0.24f, 0.2f, 0.03f, GlassBlue, GlassBlue); }
        }

        static void PoiHospital(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = White, wallDk = Bone, red = Red, redDk = RedDk, glass = Hex(0xC7E2EA);
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // 3-storey hospital block (north-west) + lower wing
            m.Box(-0.14f, 0.1f, -0.1f, 1.06f, 1.0f, 1.06f, wall, wall);
            m.Box(-0.14f, 0.1f, -0.1f, 1.12f, 1.06f, 0.12f, wallDk, Concrete);
            m.Box(-0.14f, 0.46f, -0.1f, 1.12f, 1.06f, 0.06f, red, red);
            m.Box(-0.14f, 0.84f, -0.1f, 1.12f, 1.06f, 0.08f, wallDk, red);
            m.Box(-0.14f, 1.16f, -0.1f, 1.0f, 0.94f, 0.06f, SteelDk, Steel);
            WinGrid(m, -0.14f, 0.41f, 0.86f, 4, 3, 0.26f, 0.36f, 0.15f, 0.18f, glass, wallDk);
            // facade red cross + emergency canopy + door
            m.Box(-0.14f, 0.86f, 0.44f, 0.1f, 0.05f, 0.24f, red, red); m.Box(-0.14f, 0.92f, 0.44f, 0.26f, 0.05f, 0.1f, red, red);
            m.Box(-0.14f, 0.1f, 0.44f, 0.3f, 0.06f, 0.36f, DoorDark(), DoorDark());
            m.Box(-0.14f, 0.46f, 0.6f, 0.74f, 0.42f, 0.06f, red, Mul(red, 1.1f), redDk);
            m.Box(-0.46f, 0.1f, 0.78f, 0.05f, 0.05f, 0.38f, SteelDk, SteelDk); m.Box(0.18f, 0.1f, 0.78f, 0.05f, 0.05f, 0.38f, SteelDk, SteelDk);
            m.Box(-0.14f, 0.3f, 0.62f, 0.12f, 0.03f, 0.12f, White, White);
            // lower wing (east) with cross sign
            m.Box(0.52f, 0.1f, 0.14f, 0.5f, 0.7f, 0.54f, wall, wall);
            m.Box(0.52f, 0.1f, 0.14f, 0.54f, 0.74f, 0.1f, red, red);
            m.Box(0.52f, 0.64f, 0.14f, 0.54f, 0.74f, 0.07f, wallDk, red);
            WinRow(m, 0.52f, 0f, 1, 0.3f, 0.5f, 0.26f, 0.2f, glass);
            m.Box(0.52f, 0.72f, 0.14f, 0.12f, 0.34f, 0.05f, red, red); m.Box(0.52f, 0.72f, 0.14f, 0.34f, 0.12f, 0.05f, red, red);
            if (!cleared)
            {
                RubblePile(m, 0.5f, 0.1f, 0.5f, 0.9f, wallDk, dust);
                m.BoxR(0.36f, 0.12f, 0.56f, 0.3f, 0.2f, 0.2f, 0.5f, dust, wallDk, dust);
                m.Limb(0.7f, 0.5f, 0.3f, 0.82f, 0.72f, 0.34f, 0.03f, 0.02f, 4, wallDk);
            }
            else { m.Box(0.5f, 0.1f, 0.5f, 0.3f, 0.26f, 0.04f, ConcreteDk, Concrete); Crate(m, 0.44f, 0.14f, 0.52f, 0.2f, White, Red, 0.2f); Beacon(m, 0.72f, 0.1f, 0.44f, Red, 0.42f); }
        }

        static void PoiGrain(MeshBuilder m, bool cleared, Color dust)
        {
            Color body = Hex(0xC9C3B0), band = Hex(0x9A9480), roof = Hex(0x6E6A5E), acc = Green;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // 3 silos
            for (int i = 0; i < 3; i++)
            {
                float u = -0.42f + i * 0.42f;
                m.Cyl(u, 0.1f, -0.22f, 0.21f, 0.21f, 1.0f, 12, body, band);
                m.Cyl(u, 0.38f, -0.22f, 0.225f, 0.225f, 0.08f, 12, band, band); m.Cyl(u, 0.86f, -0.22f, 0.225f, 0.225f, 0.08f, 12, band, band);
                m.Cyl(u, 1.1f, -0.22f, 0.22f, 0.03f, 0.24f, 12, roof, acc);
                m.Box(u, 0.22f, 0.0f, 0.05f, 0.05f, 0.9f, SteelDk, SteelDk);
            }
            // elevator tower + gantry + conveyor
            m.Box(0.62f, 0.1f, -0.44f, 0.34f, 0.34f, 1.5f, body, band);
            m.Box(0.62f, 1.6f, -0.44f, 0.4f, 0.4f, 0.08f, roof, acc);
            m.Box(0.62f, 1.24f, -0.26f, 0.24f, 0.04f, 0.1f, GlassBlue, GlassBlue);
            m.Slope(-0.6f, 0.46f, -0.2f, -0.4f, 1.48f, 1.18f, SteelDk, Steel);
            m.Box(0.62f, 1.0f, 0.06f, 0.02f, 0.02f, 0.02f, acc, acc);
            // intake shed + sacks pallets + truck ramp
            m.Box(-0.56f, 0.1f, 0.5f, 0.5f, 0.4f, 0.34f, body, band);
            m.Gable(-0.56f, 0.44f, 0.5f, 0.56f, 0.46f, 0.16f, roof, band, true);
            m.Box(-0.56f, 0.2f, 0.705f, 0.2f, 0.05f, 0.16f, Window, Window);
            m.Box(-0.12f, 0.1f, 0.36f, 0.44f, 0.26f, 0.05f, ConcreteDk, Concrete); m.Slope(-0.3f, 0.02f, 0.16f, 0.34f, 0.2f, 0.1f, Concrete, ConcreteDk);
            for (int i = 0; i < 3; i++) { m.BoxR(0.3f + (i % 2) * 0.16f, 0.1f + (i / 2) * 0.12f, 0.46f, 0.18f, 0.26f, 0.11f, i * 0.3f, Khaki, Sand, Khaki); }
            Pallet(m, 0.6f, 0.1f, 0.5f, 0.3f, 0.26f, Khaki, Sand);
            if (!cleared) { Debris(m, 0.2f, 0.1f, 0.6f, 1f, dust, band, 0.4f); m.Cyl(0.5f, 0.1f, 0.34f, 0.2f, 0.12f, 0.05f, 8, Hex(0xC2B48A), Hex(0xD2C49A)); m.BoxR(-0.16f, 0.5f, -0.2f, 0.5f, 0.16f, 0.05f, 0.4f, dust, roof, dust); }
            else Beacon(m, -0.68f, 0.1f, 0.68f, acc, 0.3f);
        }

        static void PoiWaterTower(MeshBuilder m, bool cleared, Color dust)
        {
            Color tank = Hex(0xB9C2C4), tankDk = Hex(0x8A969A), acc = Cyan, accDk = CyanDk, leg = SteelDk;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // elevated tank on 4 splayed legs + cross braces
            for (int i = 0; i < 4; i++)
            {
                float su = (i & 1) == 0 ? -0.46f : 0.46f, sv = (i & 2) == 0 ? -0.42f : 0.42f;
                m.Limb(su, 0.1f, sv, su * 0.7f, 0.92f, sv * 0.7f, 0.055f, 0.04f, 5, leg);
                m.Box(su, 0.09f, sv, 0.16f, 0.16f, 0.08f, ConcreteDk, Concrete);
            }
            m.Limb(-0.36f, 0.3f, 0.34f, 0.36f, 0.78f, 0.34f, 0.025f, 0.025f, 4, leg); m.Limb(0.36f, 0.3f, 0.34f, -0.36f, 0.78f, 0.34f, 0.025f, 0.025f, 4, leg);
            m.Limb(-0.36f, 0.3f, -0.34f, 0.36f, 0.78f, -0.34f, 0.025f, 0.025f, 4, leg); m.Limb(0.36f, 0.3f, -0.34f, -0.36f, 0.78f, -0.34f, 0.025f, 0.025f, 4, leg);
            m.Limb(-0.36f, 0.3f, -0.34f, -0.36f, 0.78f, 0.34f, 0.022f, 0.022f, 4, leg); m.Limb(0.36f, 0.3f, 0.34f, 0.36f, 0.78f, -0.34f, 0.022f, 0.022f, 4, leg);
            // tank bowl + bands + conical roof + finial
            m.Cyl(0f, 0.92f, 0f, 0.24f, 0.5f, 0.16f, 14, tankDk, tank);
            m.Cyl(0f, 1.08f, 0f, 0.5f, 0.5f, 0.5f, 14, tank, tank);
            m.Cyl(0f, 1.18f, 0f, 0.515f, 0.515f, 0.09f, 14, acc, acc); m.Cyl(0f, 1.42f, 0f, 0.515f, 0.515f, 0.08f, 14, accDk, accDk);
            m.Cyl(0f, 1.58f, 0f, 0.56f, 0.04f, 0.3f, 14, tankDk, acc);
            m.Cyl(0f, 1.88f, 0f, 0.035f, 0.02f, 0.2f, 5, leg, leg);
            // ladder + down pipe + pump shed + puddle
            Ladder(m, 0.28f, 0.1f, 0.42f, 0.16f, 1.45f, leg);
            m.Limb(0.4f, 0.94f, 0.2f, 0.4f, 0.12f, 0.2f, 0.05f, 0.05f, 6, accDk);
            m.Box(-0.62f, 0.1f, 0.54f, 0.4f, 0.3f, 0.3f, WallWarm, WallWarm);
            m.Box(-0.62f, 0.4f, 0.54f, 0.46f, 0.36f, 0.06f, accDk, acc);
            m.Box(-0.62f, 0.22f, 0.7f, 0.16f, 0.04f, 0.12f, Window, Window);
            if (!cleared) { m.Cyl(0.24f, 0.1f, 0.58f, 0.24f, 0.22f, 0.015f, 8, Hex(0x3A5A66), Hex(0x3A5A66)); Debris(m, -0.3f, 0.1f, 0.6f, 0.8f, dust, leg, 0.5f); m.Limb(0.28f, 0.9f, 0.42f, 0.5f, 0.72f, 0.52f, 0.03f, 0.02f, 4, leg); }
            else { DrumBarrel(m, -0.56f, 0.1f, 0.34f, acc, accDk); Beacon(m, 0.62f, 0.1f, 0.6f, acc, 0.32f); }
        }

        static void PoiPharmacy(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = White, wallDk = Bone, acc = Green, accDk = GreenDk, glass = Hex(0xC7E2EA), roof = RoofSlate;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // shop block
            m.Box(-0.04f, 0.1f, -0.16f, 1.34f, 0.96f, 0.72f, wall, wall);
            m.Box(-0.04f, 0.1f, -0.16f, 1.4f, 1.02f, 0.12f, acc, Mul(acc, 1.1f));
            m.Box(-0.04f, 0.76f, -0.16f, 1.4f, 1.02f, 0.09f, accDk, accDk);
            m.Box(-0.04f, 0.84f, -0.16f, 1.26f, 0.9f, 0.05f, SteelDk, roof);
            WinGrid(m, -0.04f, 0.33f, 1.0f, 3, 1, 0.3f, 0f, 0.26f, 0.3f, glass, accDk);
            m.Box(-0.5f, 0.12f, 0.34f, 0.2f, 0.05f, 0.4f, DoorDark(), DoorDark());
            for (int i = 0; i < 8; i++) m.Box(-0.62f + i * 0.16f, 0.6f, 0.44f, 0.16f, 0.24f, 0.06f, i % 2 == 0 ? acc : White, i % 2 == 0 ? acc : White);
            // big green cross sign on roof
            m.Box(-0.04f, 0.9f, 0.1f, 0.16f, 0.5f, 0.42f, accDk, accDk);
            m.Box(-0.04f, 0.9f, 0.1f, 0.7f, 0.4f, 0.42f, White, White);
            m.Box(-0.04f, 0.98f, 0.32f, 0.14f, 0.06f, 0.28f, acc, acc); m.Box(-0.04f, 1.08f, 0.32f, 0.32f, 0.06f, 0.12f, acc, acc);
            // yard: crates, ice chest, planter, cart
            Crate(m, 0.4f, 0.1f, 0.54f, 0.22f, White, acc, 0.2f); Crate(m, -0.5f, 0.1f, 0.58f, 0.22f, White, acc, -0.2f);
            m.Box(0.62f, 0.1f, 0.5f, 0.28f, 0.24f, 0.24f, White, Bone);
            m.Box(0.62f, 0.34f, 0.5f, 0.3f, 0.26f, 0.04f, acc, acc);
            Planter(m, 0.2f, 0.1f, 0.62f, 0.26f, 0.14f, ConcreteDk, Green);
            if (!cleared) { RubblePile(m, -0.4f, 0.1f, 0.54f, 0.85f, wallDk, dust); m.BoxR(0.2f, 0.9f, 0.2f, 0.5f, 0.3f, 0.06f, 0.4f, dust, wallDk, dust); }
            else Beacon(m, 0.66f, 0.1f, 0.8f, acc, 0.28f);
        }

        static void PoiPolice(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = Hex(0xB9BCC0), wallDk = Hex(0x8E9298), acc = NavyDk, light = Blue, glass = Hex(0xBFD8E4);
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // 2-storey station
            m.Box(-0.14f, 0.1f, -0.2f, 1.06f, 0.86f, 0.98f, wall, wall);
            m.Box(-0.14f, 0.1f, -0.2f, 1.12f, 0.92f, 0.14f, wallDk, ConcreteDk);
            m.Box(-0.14f, 0.58f, -0.2f, 1.12f, 0.92f, 0.09f, acc, acc);
            m.Box(-0.14f, 1.04f, -0.2f, 1.12f, 0.92f, 0.08f, wallDk, acc);
            WinGrid(m, -0.14f, 0.235f, 0.82f, 3, 2, 0.3f, 0.4f, 0.18f, 0.16f, glass, wallDk);
            for (int i = 0; i < 3; i++) { m.Box(-0.44f + i * 0.3f, 0.3f, 0.27f, 0.025f, 0.02f, 0.16f, SteelDk, SteelDk); m.Box(-0.44f + i * 0.3f, 0.7f, 0.27f, 0.025f, 0.02f, 0.16f, SteelDk, SteelDk); }
            m.Box(-0.14f, 0.1f, 0.24f, 0.3f, 0.06f, 0.34f, DoorDark(), DoorDark());
            m.Box(-0.14f, 0.46f, 0.44f, 0.6f, 0.36f, 0.055f, acc, Mul(acc, 1.25f), acc);
            m.Box(-0.14f, 0.55f, 0.56f, 0.3f, 0.04f, 0.1f, White, White);
            Steps(m, -0.14f, 0.1f, 0.62f, 0.6f, 0.2f, 0.08f, 2, ConcreteDk);
            // roof: blue light bar mast + antenna
            m.Box(-0.42f, 1.12f, -0.14f, 0.1f, 0.1f, 0.36f, SteelDk, SteelDk);
            m.Box(-0.42f, 1.48f, -0.14f, 0.3f, 0.14f, 0.1f, light, Mul(light, 1.2f));
            m.Cyl(0.14f, 1.12f, -0.3f, 0.02f, 0.012f, 0.6f, 4, SteelDk, SteelDk);
            // yard: barriers + patrol car (tidy when cleared, wreck otherwise)
            m.Box(-0.52f, 0.1f, 0.54f, 0.36f, 0.14f, 0.16f, Concrete, White); m.Box(-0.52f, 0.26f, 0.54f, 0.36f, 0.14f, 0.05f, light, light);
            if (cleared)
            {
                m.Box(0.42f, 0.12f, 0.46f, 0.34f, 0.6f, 0.2f, White, Bone); m.Box(0.42f, 0.32f, 0.4f, 0.3f, 0.34f, 0.14f, acc, acc);
                m.Box(0.42f, 0.3f, 0.62f, 0.26f, 0.04f, 0.1f, GlassBlue, GlassBlue);
                m.Box(0.42f, 0.46f, 0.36f, 0.18f, 0.07f, 0.05f, light, Mul(light, 1.2f));
                WheelU(m, 0.24f, 0.1f, 0.34f, 0.075f, 0.05f, Tyre, SteelDk); WheelU(m, 0.6f, 0.1f, 0.34f, 0.075f, 0.05f, Tyre, SteelDk);
                WheelU(m, 0.24f, 0.1f, 0.6f, 0.075f, 0.05f, Tyre, SteelDk); WheelU(m, 0.6f, 0.1f, 0.6f, 0.075f, 0.05f, Tyre, SteelDk);
            }
            else
            {
                m.BoxR(0.42f, 0.1f, 0.5f, 0.36f, 0.56f, 0.2f, 0.35f, Hex(0x8A8478), dust, Hex(0x8A8478));
                Debris(m, 0.2f, 0.1f, 0.66f, 0.8f, dust, wallDk, 0.5f);
            }
        }

        static void PoiApartments(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = Hex(0xB6A68A), wallDk = Hex(0x94866E), acc = Hex(0x8A5A44), glass = Hex(0xAECBD8), roof = RoofBrown;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // 3-storey apartment slab (west part) + lower stair annex
            m.Box(-0.26f, 0.1f, -0.04f, 1.0f, 1.04f, 1.36f, wall, wall);
            m.Box(-0.26f, 0.1f, -0.04f, 1.06f, 1.1f, 0.12f, wallDk, ConcreteDk);
            m.Box(-0.26f, 1.38f, -0.04f, 1.02f, 1.06f, 0.08f, roof, acc);
            // balconies (3 floors) + window grid
            for (int f = 0; f < 3; f++)
            {
                float y = 0.26f + f * 0.38f;
                m.Box(-0.26f, y, 0.5f, 0.84f, 0.16f, 0.05f, Concrete, ConcreteDk);
                m.Box(-0.26f, y + 0.05f, 0.58f, 0.84f, 0.035f, 0.14f, wallDk, wallDk);
                for (int i = 0; i < 4; i++) m.Box(-0.62f + i * 0.24f, y + 0.05f, 0.58f, 0.035f, 0.04f, 0.14f, SteelDk, SteelDk);
                WinRow(m, -0.58f, 0.34f, 3, y + 0.08f, 0.485f, 0.2f, 0.18f, glass);
            }
            WinRow(m, -0.58f, 0.34f, 3, 0.18f, 0.485f, 0.2f, 0.16f, DoorDark());
            // annex east (stair tower)
            m.Box(0.52f, 0.1f, 0.1f, 0.48f, 0.78f, 0.8f, wallDk, wallDk);
            m.Box(0.52f, 0.1f, 0.1f, 0.54f, 0.84f, 0.1f, wall, acc);
            m.Box(0.52f, 0.9f, 0.1f, 0.5f, 0.8f, 0.06f, roof, roof);
            WinRowV(m, 0.765f, 0.0f, 0.3f, 2, 0.28f, 0.1f, 0.18f, glass);
            m.Box(0.52f, 0.12f, 0.52f, 0.2f, 0.06f, 0.34f, DoorDark(), DoorDark());
            // steps + antenna + mailbox row
            Steps(m, 0.52f, 0.1f, 0.78f, 0.4f, 0.22f, 0.08f, 2, ConcreteDk);
            m.Cyl(-0.6f, 1.44f, -0.3f, 0.02f, 0.012f, 0.5f, 4, SteelDk, SteelDk);
            m.Box(-0.26f, 1.5f, 0.2f, 0.3f, 0.24f, 0.1f, Steel, SteelDk);
            if (!cleared)
            {
                // collapsed corner: jagged top on annex + rubble at the base
                m.BoxR(0.62f, 0.12f, 0.44f, 0.34f, 0.3f, 0.2f, 0.4f, dust, wallDk, dust);
                m.BoxR(0.74f, 0.3f, 0.3f, 0.26f, 0.22f, 0.18f, 0.9f, wallDk, dust, wallDk);
                RubblePile(m, 0.5f, 0.1f, 0.6f, 0.9f, wallDk, dust);
                m.Limb(0.7f, 0.9f, 0.3f, 0.86f, 0.74f, 0.42f, 0.03f, 0.02f, 4, SteelDk);
            }
            else
            {
                m.Box(0.52f, 0.1f, 0.56f, 0.46f, 0.26f, 0.04f, ConcreteDk, Concrete);
                Planter(m, 0.5f, 0.14f, 0.58f, 0.28f, 0.14f, ConcreteDk, Green);
                Beacon(m, -0.7f, 0.1f, 0.66f, Amber, 0.3f);
            }
        }

        static void PoiSolar(MeshBuilder m, bool cleared, Color dust)
        {
            Color panel = Hex(0x2E4A6E), panelLt = Hex(0x4E76A8), frame = SteelDk, acc = Amber;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            if (cleared) m.Box(0f, 0.09f, 0f, 1.5f, 1.4f, 0.03f, ConcreteDk, Concrete);
            // rows of tilted panels on racks
            for (int r = 0; r < 3; r++)
            {
                float v = -0.44f + r * 0.38f;
                for (int c = 0; c < 2; c++)
                {
                    float u = -0.34f + c * 0.66f;
                    bool broken = !cleared && ((r == 1 && c == 0) || (r == 2 && c == 1));
                    if (broken) continue;
                    Solar(m, u, 0.3f, v, 0.58f, 0.3f, (r + c) % 2 == 0 ? panel : panelLt, frame);
                    m.Box(u - 0.24f, 0.1f, v, 0.05f, 0.05f, 0.24f, frame, frame); m.Box(u + 0.24f, 0.1f, v, 0.05f, 0.05f, 0.24f, frame, frame);
                }
            }
            // inverter cabinet + transformer + cable runs
            m.Box(0.62f, 0.1f, -0.56f, 0.26f, 0.32f, 0.4f, Steel, acc);
            m.Box(0.62f, 0.3f, -0.4f, 0.16f, 0.03f, 0.1f, Window, Window);
            m.Limb(0.62f, 0.14f, -0.4f, 0.2f, 0.14f, -0.2f, 0.03f, 0.03f, 4, frame);
            if (!cleared)
            {
                m.BoxR(-0.34f, 0.1f, -0.06f, 0.5f, 0.3f, 0.06f, 0.3f, panel, panelLt, panel);
                m.BoxR(-0.28f, 0.1f, 0.36f, 0.42f, 0.26f, 0.05f, 0.8f, dust, panelLt, dust);
                Debris(m, -0.56f, 0.1f, 0.6f, 0.9f, dust, frame, 0.4f);
                m.Cyl(0.2f, 0.1f, 0.58f, 0.18f, 0.12f, 0.05f, 7, dust, dust);
            }
            else Beacon(m, -0.66f, 0.1f, 0.64f, acc, 0.3f);
        }

        static void PoiRelay(MeshBuilder m, bool cleared, Color dust)
        {
            Color acc = Blue, accDk = BlueDk, body = WallCool, bodyDk = Hex(0x8E938C);
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // equipment shelter
            m.Box(-0.4f, 0.1f, 0.38f, 0.76f, 0.52f, 0.46f, body, body);
            m.Box(-0.4f, 0.1f, 0.38f, 0.8f, 0.56f, 0.1f, accDk, acc);
            m.Box(-0.4f, 0.56f, 0.38f, 0.8f, 0.56f, 0.07f, acc, acc);
            m.Box(-0.4f, 0.64f, 0.38f, 0.72f, 0.48f, 0.05f, SteelDk, Steel);
            m.Box(-0.56f, 0.24f, 0.645f, 0.2f, 0.05f, 0.3f, DoorDark(), DoorDark());
            m.Box(-0.2f, 0.34f, 0.645f, 0.2f, 0.04f, 0.14f, Window, Window);
            m.Box(-0.4f, 0.7f, 0.3f, 0.26f, 0.24f, 0.14f, Steel, SteelDk);
            // lattice mast with dish + drum + whips
            Lattice(m, 0.3f, 0.1f, -0.22f, 0.26f, 0.08f, 1.62f, 5, accDk, SteelDk);
            m.Box(0.3f, 1.5f, -0.22f, 0.8f, 0.05f, 0.05f, Steel, Steel);
            Dish(m, 0.3f, 1.24f, -0.4f, 0.17f, White, Bone);
            m.Drum(0.02f, 1.36f, -0.2f, 0.58f, 1.36f, -0.2f, 0.13f, 10, White, Bone);
            m.Limb(0.3f, 1.6f, -0.22f, -0.5f, 0.1f, 0.1f, 0.012f, 0.012f, 4, SteelDk);
            m.Limb(0.3f, 1.6f, -0.22f, 0.74f, 0.1f, -0.6f, 0.012f, 0.012f, 4, SteelDk);
            m.Box(0.74f, 0.1f, -0.6f, 0.12f, 0.12f, 0.08f, ConcreteDk, Concrete);
            m.Cyl(0.3f, 1.72f, -0.22f, 0.022f, 0.012f, 0.3f, 4, SteelDk, SteelDk);
            Beacon(m, 0.3f, 1.98f, -0.22f, cleared ? Red : dust, 0.12f);
            // junction box + cables
            m.Box(0.36f, 0.1f, 0.46f, 0.24f, 0.24f, 0.34f, Steel, acc);
            m.Limb(0.1f, 0.14f, 0.4f, 0.02f, 0.14f, 0.42f, 0.03f, 0.03f, 4, SteelDk);
            if (!cleared) { Debris(m, -0.5f, 0.1f, -0.5f, 1f, dust, bodyDk, 0.5f); m.BoxR(0.56f, 0.1f, 0.52f, 0.24f, 0.22f, 0.16f, 0.3f, dust, bodyDk, dust); }
            else { DrumBarrel(m, -0.62f, 0.1f, -0.52f, acc, accDk); }
        }

        static void PoiWarehouse(MeshBuilder m, bool cleared, Color dust)
        {
            Color wall = WallCool, wallDk = Hex(0x8E938C), roof = RoofSlate, acc = Orange, accDk = OrangeDk;
            m.Box(0f, 0.04f, 0f, 1.7f, 1.64f, 0.06f, dust, Mul(dust, 1.16f));
            // long gable warehouse
            m.Box(-0.06f, 0.1f, -0.2f, 1.36f, 0.92f, 0.6f, wall, wall);
            m.Box(-0.06f, 0.1f, -0.2f, 1.42f, 0.98f, 0.12f, wallDk, ConcreteDk);
            m.Box(-0.06f, 0.58f, -0.2f, 1.42f, 0.98f, 0.09f, acc, accDk);
            m.Gable(-0.06f, 0.7f, -0.2f, 1.48f, 1.04f, 0.3f, roof, wallDk, true);
            // skylights + loading doors + canopy
            for (int i = 0; i < 2; i++) { float u = -0.36f + i * 0.6f; m.Slope(u - 0.2f, u + 0.2f, 0.18f, 0.56f, 0.62f, 0.8f, GlassBlue, accDk); }
            WinRow(m, -0.02f, 0.46f, 3, 0.3f, 0.265f, 0.34f, 0.4f, DoorDark());
            for (int r = 0; r < 3; r++) m.Box(-0.02f, 0.34f + r * 0.1f, 0.295f, 1.2f, 0.02f, 0.025f, Hex(0x4E5961), Hex(0x4E5961));
            m.Box(-0.06f, 0.52f, 0.38f, 1.24f, 0.3f, 0.06f, acc, Mul(acc, 1.1f), accDk);
            // roof vents + sign
            m.Box(0.42f, 0.86f, -0.34f, 0.24f, 0.24f, 0.14f, Steel, SteelDk);
            m.Box(-0.3f, 0.86f, -0.4f, 0.26f, 0.22f, 0.12f, Steel, SteelDk);
            m.Box(-0.06f, 1.0f, -0.2f, 0.3f, 0.06f, 0.1f, accDk, acc);
            // yard: container, pallets, crates, forklift
            Container(m, 0.36f, 0.1f, 0.52f, 0.56f, 0.28f, 0.28f, 0f, Teal, TealLt);
            Pallet(m, -0.42f, 0.1f, 0.54f, 0.34f, 0.28f, Khaki, Sand);
            Pallet(m, -0.62f, 0.1f, 0.56f, 0.26f, 0.24f, Amber, Gold);
            Crate(m, 0.38f, 0.38f, 0.52f, 0.2f, Wood, WoodDk, 0.3f);
            if (!cleared) { RubblePile(m, -0.5f, 0.1f, 0.56f, 0.8f, wallDk, dust); m.BoxR(0.14f, 0.86f, -0.1f, 0.4f, 0.3f, 0.06f, 0.5f, dust, roof, dust); m.Limb(-0.62f, 0.7f, 0.1f, -0.7f, 0.94f, 0.2f, 0.04f, 0.03f, 4, wallDk); }
            else Beacon(m, 0.72f, 0.1f, 0.62f, acc, 0.34f);
        }

        // ================================================================ KEY SITES (4 kinds x 3 states: 0 derelict, 1 recovered, 2 restored)
        public static Mesh BuildKeySiteMesh(string kind, int state)
        {
            MeshBuilder m = NewLocal();
            AddKeySite(m, kind, state);
            string st = state >= 2 ? "_restored" : (state == 1 ? "_recovered" : "_derelict");
            return m.ToMesh("key_" + (kind ?? "water_node") + st);
        }

        public static Color KeyFunctionColor(string kind)
        {
            switch (kind)
            {
                case "water_node": return Cyan;
                case "power_node": return Amber;
                case "civic_node": return Green;
                case "comms_node": return Blue;
                default: return Cyan;
            }
        }

        /// <summary>Restored key-node light column + base glow disc (function colour).</summary>
        static void LightColumn(MeshBuilder m, float u, float v, float h, Color col, bool tall)
        {
            m.Cyl(u, 0.09f, v, 0.46f, 0.4f, 0.05f, 12, col, Mul(col, 1.12f));
            if (tall)
            {
                m.Cyl(u, 0.14f, v, 0.085f, 0.05f, h, 8, Mul(col, 1.08f), Mul(col, 1.28f));
                m.Cyl(u, 0.14f + h, v, 0.05f, 0.012f, 0.16f, 6, col, col);
            }
            else m.Cyl(u, 0.14f, v, 0.26f, 0.2f, 0.06f, 10, Mul(col, 1.12f), col);
        }

        public static void AddKeySite(MeshBuilder m, string kind, int state)
        {
            Color fc = KeyFunctionColor(kind);
            bool derelict = state <= 0, restored = state >= 2;
            Color dust = Hex(0x7C7568);
            // shared cleared concrete pad for all key nodes
            m.Box(0f, 0.02f, 0f, 1.9f, 1.9f, 0.06f, Hex(0x8F8B7E), Hex(0x9E9A8C));
            if (derelict) m.Box(0f, 0.08f, 0f, 1.74f, 1.6f, 0.02f, dust, Mul(dust, 1.15f));
            switch (kind)
            {
                case "power_node": KeyPower(m, derelict, restored, fc, dust); break;
                case "civic_node": KeyCivic(m, derelict, restored, fc, dust); break;
                case "comms_node": KeyComms(m, derelict, restored, fc, dust); break;
                default: KeyWater(m, derelict, restored, fc, dust); break;
            }
        }

        static void KeyWater(MeshBuilder m, bool derelict, bool restored, Color fc, Color dust)
        {
            Color body = derelict ? Hex(0x9E9A8A) : Bone, band = derelict ? dust : Cyan, dark = derelict ? dust : CyanDk, steel = derelict ? Hex(0x6A675E) : SteelDk;
            // main clarifier tank with rim, water disc, scraper bridge, railings
            m.Cyl(-0.3f, 0.1f, 0.05f, 0.54f, 0.54f, 0.56f, 16, body, band);
            m.Cyl(-0.3f, 0.24f, 0.05f, 0.56f, 0.56f, 0.11f, 16, band, band);
            m.Cyl(-0.3f, 0.66f, 0.05f, 0.555f, 0.555f, 0.07f, 16, dark, dark);
            m.Cyl(-0.3f, 0.73f, 0.05f, 0.45f, 0.45f, 0.02f, 16, derelict ? dust : Hex(0x6FC8DA), derelict ? dust : Hex(0x8FD8E6));
            m.Cyl(-0.3f, 0.73f, 0.05f, 0.11f, 0.09f, 0.14f, 8, steel, steel);
            m.Box(-0.3f, 0.84f, 0.05f, 1.02f, 0.08f, 0.05f, derelict ? dust : Steel, derelict ? dust : Steel);
            m.Box(-0.3f, 0.88f, 0.05f, 1.02f, 0.035f, 0.03f, dark, dark);
            for (int i = 0; i < 10; i++) { float a = i * 0.6283f; m.Box(-0.3f + Mathf.Cos(a) * 0.5f, 0.73f, 0.05f + Mathf.Sin(a) * 0.5f, 0.035f, 0.035f, 0.14f, steel, steel); }
            m.Limb(-0.3f, 0.9f, -0.42f, -0.3f, 0.9f, 0.52f, 0.022f, 0.022f, 4, steel);
            // pump house + water tower leg frame with elevated tank
            m.Box(-0.66f, 0.1f, 0.5f, 0.46f, 0.42f, 0.42f, derelict ? dust : WallWarm, derelict ? dust : WallWarm);
            m.Box(-0.66f, 0.52f, 0.5f, 0.5f, 0.46f, 0.06f, dark, band);
            if (!derelict) m.Box(-0.66f, 0.24f, 0.715f, 0.18f, 0.04f, 0.14f, Window, Window);
            for (int i = 0; i < 4; i++) m.Limb((i & 1) == 0 ? 0.34f : 0.74f, 0.1f, (i & 2) == 0 ? -0.56f : -0.14f, (i & 1) == 0 ? 0.42f : 0.66f, 0.92f, (i & 2) == 0 ? -0.48f : -0.22f, 0.05f, 0.04f, 5, steel);
            m.Cyl(0.54f, 0.94f, -0.35f, 0.36f, 0.36f, 0.42f, 12, body, band);
            m.Cyl(0.54f, 1.14f, -0.35f, 0.37f, 0.37f, 0.08f, 12, band, band);
            m.Cyl(0.54f, 1.36f, -0.35f, 0.4f, 0.04f, 0.22f, 12, dark, dark);
            // pipes + valve wheels
            m.Limb(-0.3f, 0.34f, 0.5f, -0.3f, 0.34f, 0.62f, 0.06f, 0.06f, 6, dark);
            m.Limb(-0.3f, 0.34f, 0.62f, -0.5f, 0.34f, 0.66f, 0.06f, 0.06f, 6, steel);
            m.Limb(0.2f, 0.3f, -0.02f, 0.42f, 0.3f, -0.2f, 0.05f, 0.05f, 6, dark);
            m.Cyl(-0.5f, 0.38f, 0.42f, 0.055f, 0.055f, 0.06f, 8, Red, Red);
            m.Cyl(0.1f, 0.34f, 0.5f, 0.055f, 0.055f, 0.06f, 8, Red, Red);
            if (derelict)
            {
                RubblePile(m, 0.52f, 0.1f, 0.44f, 0.9f, dust, ConcreteDk);
                m.Limb(0.54f, 0.7f, -0.4f, 0.72f, 0.42f, -0.5f, 0.04f, 0.03f, 4, steel);
                m.BoxR(0.14f, 0.1f, 0.64f, 0.44f, 0.3f, 0.05f, 0.6f, dust, dust, dust);
                m.Cyl(0.62f, 0.94f, -0.35f, 0.3f, 0.2f, 0.03f, 8, dust, dust);
            }
            else if (!restored)
            {
                // recovered: tidy, new water disc + valve wheels + ladder
                Ladder(m, 0.54f, 0.1f, -0.02f, 0.16f, 0.86f, steel);
                Beacon(m, -0.7f, 0.1f, -0.68f, Cyan, 0.3f);
            }
            if (restored)
            {
                LightColumn(m, 0.54f, -0.35f, 1.5f, fc, true);
                m.Cyl(0.54f, 1.58f, -0.35f, 0.05f, 0.02f, 0.34f, 6, fc, Mul(fc, 1.2f));
                Beacon(m, -0.7f, 0.1f, -0.68f, fc, 0.42f);
                WinRow(m, -0.66f, 0f, 1, 0.28f, 0.725f, 0.22f, 0.14f, Window);
            }
        }

        static void KeyPower(MeshBuilder m, bool derelict, bool restored, Color fc, Color dust)
        {
            Color steel = derelict ? Hex(0x6A675E) : SteelDk, steelLt = derelict ? Hex(0x7E7A70) : Steel, acc = derelict ? dust : Amber, accDk = derelict ? dust : AmberDk, insul = derelict ? dust : Bone;
            // transformer yard: 3 transformers with cooling fins + bushings
            for (int i = 0; i < 3; i++)
            {
                float u = -0.58f + i * 0.36f;
                m.Box(u, 0.1f, 0.14f, 0.3f, 0.42f, 0.42f, steel, steelLt);
                for (int f = 0; f < 3; f++) m.Box(u - 0.12f + f * 0.12f, 0.16f, 0.36f, 0.04f, 0.04f, 0.3f, accDk, accDk);
                m.Cyl(u - 0.08f, 0.52f, 0.14f, 0.045f, 0.035f, 0.2f, 6, insul, insul);
                m.Cyl(u + 0.08f, 0.52f, 0.14f, 0.045f, 0.035f, 0.2f, 6, insul, insul);
                m.Cyl(u - 0.08f, 0.72f, 0.14f, 0.03f, 0.02f, 0.08f, 6, steel, steel);
                m.Box(u, 0.1f, 0.2f, 0.34f, 0.5f, 0.08f, ConcreteDk, ConcreteDk);
            }
            // busbar + gantry frame with insulators
            m.Limb(-0.66f, 0.86f, 0.14f, 0.66f, 0.86f, 0.14f, 0.03f, 0.03f, 4, steel);
            for (int i = 0; i < 4; i++) m.Box(-0.66f + i * 0.44f, 0.86f, 0.14f, 0.06f, 0.06f, 0.2f, insul, insul);
            for (int i = 0; i < 2; i++) m.Box(i == 0 ? -0.7f : 0.7f, 0.1f, -0.1f, 0.09f, 0.09f, 1.3f, steel, steelLt);
            m.Box(0f, 1.36f, -0.1f, 1.52f, 0.08f, 0.08f, steel, steel);
            m.Box(0f, 1.14f, -0.1f, 1.2f, 0.06f, 0.06f, steel, steel);
            m.Box(-0.5f, 1.08f, -0.1f, 0.05f, 0.05f, 0.28f, steel, steel); m.Box(0.5f, 1.08f, -0.1f, 0.05f, 0.05f, 0.28f, steel, steel);
            // control hut + switchgear cabinets + pylons (lattice) rear
            m.Box(0.54f, 0.1f, 0.52f, 0.5f, 0.4f, 0.46f, derelict ? dust : WallCool, derelict ? dust : WallCool);
            m.Box(0.54f, 0.56f, 0.52f, 0.54f, 0.44f, 0.06f, accDk, acc);
            m.Box(0.54f, 0.24f, 0.725f, 0.2f, 0.04f, 0.14f, derelict ? dust : Window, derelict ? dust : Window);
            m.Box(-0.64f, 0.1f, 0.58f, 0.26f, 0.26f, 0.36f, steel, acc);
            m.Box(-0.64f, 0.24f, 0.715f, 0.2f, 0.03f, 0.06f, HazardK, HazardK);
            Lattice(m, -0.36f, 0.1f, -0.56f, 0.16f, 0.05f, 1.32f, 4, steel, accDk);
            m.Box(-0.36f, 1.36f, -0.56f, 0.56f, 0.05f, 0.05f, steel, steel);
            m.Cyl(-0.46f, 1.42f, -0.56f, 0.04f, 0.03f, 0.1f, 6, insul, insul); m.Cyl(-0.26f, 1.42f, -0.56f, 0.04f, 0.03f, 0.1f, 6, insul, insul);
            if (derelict)
            {
                m.BoxR(-0.2f, 0.1f, 0.5f, 0.5f, 0.3f, 0.14f, 0.4f, dust, steel, dust);
                RubblePile(m, 0.18f, 0.1f, 0.5f, 0.85f, dust, ConcreteDk);
                m.Limb(-0.36f, 0.7f, -0.56f, -0.1f, 0.34f, -0.4f, 0.04f, 0.03f, 4, steel);
                m.Cyl(0.3f, 0.52f, 0.14f, 0.05f, 0.04f, 0.06f, 6, dust, dust);
            }
            else if (!restored)
            {
                m.Box(0.6f, 0.1f, -0.6f, 0.12f, 0.12f, 0.5f, steel, steel);
                m.Box(0.6f, 0.6f, -0.6f, 0.34f, 0.08f, 0.08f, acc, acc);
                Beacon(m, 0.6f, 0.68f, -0.6f, fc, 0.22f);
            }
            if (restored)
            {
                LightColumn(m, -0.36f, -0.56f, 1.5f, fc, true);
                m.Box(-0.36f, 1.62f, -0.56f, 0.36f, 0.08f, 0.08f, fc, Mul(fc, 1.15f));
                Beacon(m, 0.6f, 0.68f, -0.6f, fc, 0.36f);
            }
        }

        static void KeyCivic(MeshBuilder m, bool derelict, bool restored, Color fc, Color dust)
        {
            Color stone = derelict ? Hex(0x9E9A8C) : Hex(0xCBC3AE), stoneDk = derelict ? Hex(0x7C7A70) : Hex(0xA59C86), trim = derelict ? dust : GreenDk, roof = derelict ? dust : RoofSlate, gold = derelict ? dust : Gold;
            // steps + podium
            m.Box(0f, 0.1f, -0.1f, 1.38f, 1.06f, 0.14f, stoneDk, stone, stoneDk);
            Steps(m, 0f, 0.1f, 0.6f, 0.86f, 0.3f, 0.12f, 3, stoneDk);
            // colonnade portico (6 columns) + entablature + pediment
            for (int i = 0; i < 6; i++) m.Box(-0.5f + i * 0.2f, 0.24f, 0.38f, 0.07f, 0.07f, 0.6f, stone, stone);
            m.Box(0f, 0.84f, 0.36f, 1.16f, 0.16f, 0.08f, stoneDk, stone);
            m.Gable(0f, 0.92f, 0.36f, 1.2f, 0.2f, 0.22f, roof, stoneDk, true);
            m.Box(0f, 0.98f, 0.47f, 0.26f, 0.04f, 0.08f, trim, trim);
            // main hall block behind the portico
            m.Box(0f, 0.24f, -0.22f, 1.14f, 0.78f, 0.68f, stone, stone);
            m.Box(0f, 0.24f, -0.22f, 1.18f, 0.82f, 0.09f, stoneDk, trim);
            m.Box(0f, 0.9f, -0.22f, 1.18f, 0.82f, 0.08f, trim, stoneDk);
            WinGrid(m, 0f, 0.17f, 0.9f, 4, 1, 0.44f, 0f, 0.14f, 0.24f, derelict ? dust : GlassBlue, trim);
            m.Box(0f, 0.24f, 0.17f, 0.26f, 0.05f, 0.42f, DoorDark(), DoorDark());
            // clock tower at rear-centre: shaft + clock faces + dome + spire + flag
            m.Box(0f, 0.98f, -0.34f, 0.46f, 0.46f, 0.7f, stone, stone);
            m.Box(0f, 0.98f, -0.34f, 0.5f, 0.5f, 0.09f, stoneDk, trim);
            m.Box(0f, 1.34f, -0.34f, 0.5f, 0.5f, 0.08f, trim, stoneDk);
            m.Box(0f, 1.2f, -0.105f, 0.24f, 0.03f, 0.24f, derelict ? dust : White, derelict ? dust : White);
            m.Box(0.02f, 1.26f, -0.085f, 0.04f, 0.02f, 0.14f, SteelDk, SteelDk);
            m.Box(0.06f, 1.3f, -0.085f, 0.1f, 0.02f, 0.04f, SteelDk, SteelDk);
            m.Cyl(0f, 1.68f, -0.34f, 0.3f, 0.22f, 0.14f, 10, roof, gold);
            m.Cyl(0f, 1.82f, -0.34f, 0.22f, 0.05f, 0.22f, 10, gold, Mul(gold, 1.15f));
            m.Box(0.02f, 2.02f, -0.34f, 0.055f, 0.055f, 0.44f, steelOrDust(derelict, dust), steelOrDust(derelict, dust));
            m.Box(0.16f, 2.26f, -0.34f, 0.24f, 0.03f, 0.15f, derelict ? dust : Green, derelict ? dust : Green);
            // plaza: planters, flag poles
            Planter(m, -0.66f, 0.1f, 0.62f, 0.24f, 0.14f, stoneDk, derelict ? dust : Green);
            Planter(m, 0.66f, 0.1f, 0.62f, 0.24f, 0.14f, stoneDk, derelict ? dust : Green);
            if (derelict)
            {
                RubblePile(m, 0.52f, 0.1f, 0.64f, 0.8f, dust, stoneDk);
                m.BoxR(-0.5f, 0.1f, 0.64f, 0.42f, 0.26f, 0.18f, 0.5f, dust, stoneDk, dust);
                m.Limb(-0.3f, 0.86f, 0.38f, -0.44f, 0.6f, 0.46f, 0.035f, 0.025f, 4, stoneDk);
                m.Cyl(0f, 2.1f, -0.34f, 0.14f, 0.08f, 0.05f, 8, dust, dust);
            }
            else if (!restored)
            {
                Flag(m, -0.7f, 0.1f, -0.64f, 1.2f, Green);
                Beacon(m, 0.7f, 0.1f, 0.62f, fc, 0.3f);
            }
            if (restored)
            {
                LightColumn(m, 0f, -0.34f, 1.6f, fc, true);
                m.Cyl(0f, 2.42f, -0.34f, 0.06f, 0.03f, 0.2f, 6, fc, Mul(fc, 1.2f));
                Flag(m, -0.7f, 0.1f, -0.64f, 1.3f, Green);
                Beacon(m, 0.7f, 0.1f, 0.62f, fc, 0.36f);
                WinRow(m, 0f, 0f, 1, 0.94f, 0.36f, 0.7f, 0.05f, Mul(fc, 1.2f));
            }
        }
        static Color steelOrDust(bool derelict, Color dust) { return derelict ? dust : SteelDk; }

        static void KeyComms(MeshBuilder m, bool derelict, bool restored, Color fc, Color dust)
        {
            Color steel = derelict ? Hex(0x6A675E) : SteelDk, steelLt = derelict ? Hex(0x7E7A70) : Steel, acc = derelict ? dust : Blue, accDk = derelict ? dust : BlueDk, body = derelict ? dust : WallCool;
            // bunker + equipment hall
            m.Box(-0.38f, 0.1f, 0.4f, 0.8f, 0.56f, 0.5f, body, body);
            m.Box(-0.38f, 0.1f, 0.4f, 0.84f, 0.6f, 0.1f, accDk, acc);
            m.Box(-0.38f, 0.6f, 0.4f, 0.84f, 0.6f, 0.07f, acc, Mul(acc, 1.12f));
            m.Box(-0.38f, 0.67f, 0.4f, 0.76f, 0.52f, 0.05f, steel, steelLt);
            if (!derelict)
            {
                m.Box(-0.54f, 0.26f, 0.685f, 0.2f, 0.04f, 0.3f, DoorDark(), DoorDark());
                m.Box(-0.2f, 0.38f, 0.685f, 0.24f, 0.04f, 0.14f, Window, Window);
            }
            m.Box(-0.6f, 0.12f, -0.56f, 0.3f, 0.3f, 0.42f, steel, acc);
            m.Box(-0.6f, 0.28f, -0.405f, 0.22f, 0.03f, 0.08f, derelict ? dust : Window, derelict ? dust : Window);
            // big central lattice mast (4 levels + dishes + drums + whips)
            Lattice(m, 0.3f, 0.1f, -0.16f, 0.34f, 0.09f, 1.92f, 6, accDk, steel);
            m.Box(0.3f, 1.62f, -0.16f, 0.9f, 0.06f, 0.06f, steel, steel);
            m.Box(0.3f, 1.86f, -0.16f, 0.6f, 0.05f, 0.05f, steel, steel);
            Dish(m, 0.3f, 1.3f, -0.42f, 0.2f, derelict ? dust : White, derelict ? dust : Bone);
            m.Drum(0.04f, 1.5f, -0.16f, 0.56f, 1.5f, -0.16f, 0.16f, 10, derelict ? dust : White, derelict ? dust : Bone);
            Dish(m, 0.3f, 1.9f, -0.5f, 0.14f, derelict ? dust : White, derelict ? dust : Bone);
            for (int i = 0; i < 3; i++) m.Cyl(-0.06f + i * 0.36f, 1.92f, -0.16f, 0.02f, 0.012f, 0.44f, 4, steel, steel);
            // guy wires + anchors
            m.Limb(0.3f, 1.4f, -0.16f, -0.66f, 0.1f, -0.64f, 0.013f, 0.013f, 4, steel);
            m.Limb(0.3f, 1.4f, -0.16f, 0.8f, 0.1f, -0.6f, 0.013f, 0.013f, 4, steel);
            m.Limb(0.3f, 1.4f, -0.16f, 0.72f, 0.1f, 0.2f, 0.013f, 0.013f, 4, steel);
            m.Box(-0.66f, 0.1f, -0.64f, 0.12f, 0.12f, 0.09f, ConcreteDk, Concrete); m.Box(0.8f, 0.1f, -0.6f, 0.12f, 0.12f, 0.09f, ConcreteDk, Concrete);
            m.Limb(-0.6f, 0.12f, 0.3f, -0.1f, 0.12f, 0.3f, 0.035f, 0.035f, 5, steel);
            if (derelict)
            {
                RubblePile(m, 0.4f, 0.1f, 0.56f, 0.85f, dust, ConcreteDk);
                m.BoxR(-0.1f, 0.1f, 0.6f, 0.5f, 0.26f, 0.05f, 0.5f, dust, steel, dust);
                m.Limb(0.3f, 0.8f, -0.16f, 0.62f, 0.4f, -0.36f, 0.04f, 0.03f, 4, steel);
                m.Drum(0.38f, 0.5f, 0.04f, 0.44f, 0.86f, -0.04f, 0.15f, 8, dust, dust);
            }
            else if (!restored)
            {
                m.Cyl(0.3f, 2.02f, -0.16f, 0.03f, 0.018f, 0.34f, 5, steel, steel);
                Beacon(m, 0.3f, 2.34f, -0.16f, fc, 0.2f);
                m.Box(0.62f, 0.1f, 0.6f, 0.24f, 0.3f, 0.34f, steel, acc);
            }
            if (restored)
            {
                LightColumn(m, 0.3f, -0.16f, 1.7f, fc, true);
                m.Cyl(0.3f, 2.18f, -0.16f, 0.07f, 0.04f, 0.24f, 6, fc, Mul(fc, 1.2f));
                m.Box(0.62f, 0.1f, 0.6f, 0.24f, 0.3f, 0.34f, steel, fc);
                m.Box(-0.38f, 0.72f, 0.4f, 0.3f, 0.2f, 0.16f, steel, acc);
            }
        }

        // ================================================================ CACHE STACK + OVERLAY MESHES
        public static Mesh BuildCacheMesh()
        {
            MeshBuilder m = NewLocal();
            AddCache(m);
            return m.ToMesh("fx_cache");
        }

        public static void AddCache(MeshBuilder m)
        {
            // amber cache crates + tarp
            Crate(m, 0f, 0.02f, 0f, 0.46f, Amber, Gold, 0.1f);
            m.BoxR(0.06f, 0.24f, -0.02f, 0.34f, 0.3f, 0.16f, 0.4f, Hex(0xE7A63E), Amber, Hex(0xE7A63E));
            m.Box(0.06f, 0.3f, -0.02f, 0.36f, 0.07f, 0.05f, Hex(0x8A5A22), Hex(0x8A5A22));
            Crate(m, -0.26f, 0.02f, 0.18f, 0.22f, Hex(0xD99A3A), Amber, -0.2f);
            Crate(m, 0.24f, 0.02f, 0.16f, 0.19f, Gold, Hex(0xF7D27A), 0.3f);
            m.BoxR(-0.18f, 0.2f, -0.14f, 0.3f, 0.24f, 0.04f, 0.35f, TealDk, Teal, TealDk);   // tarp corner
        }

        /// <summary>Square footprint outline ring (y = 0.07) for building/site selection: half = half extent.</summary>
        public static Mesh BuildRingMesh(float half, float thickness, Color col)
        {
            MeshBuilder m = NewLocal();
            float y = 0.07f, t = thickness;
            m.Box(0f, y, half, half * 2f + t, t, 0.03f, col, col);
            m.Box(0f, y, -half, half * 2f + t, t, 0.03f, col, col);
            m.Box(half, y, 0f, t, half * 2f + t, 0.03f, col, col);
            m.Box(-half, y, 0f, t, half * 2f + t, 0.03f, col, col);
            return m.ToMesh("fx_select_ring");
        }

        /// <summary>Circular selection ring (y = 0.07) for units: radius ~0.42.</summary>
        public static Mesh BuildCircleRingMesh(float radius, float thickness, Color col)
        {
            MeshBuilder m = NewLocal();
            int seg = 20;
            float y = 0.065f;
            for (int i = 0; i < seg; i++)
            {
                float a0 = (float)(MeshBuilder.TAU * i / seg), a1 = (float)(MeshBuilder.TAU * (i + 1) / seg);
                float c0 = (float)Math.Cos(a0), s0 = (float)Math.Sin(a0), c1 = (float)Math.Cos(a1), s1 = (float)Math.Sin(a1);
                Vector3 a = m.P(c0 * (radius - thickness), y, s0 * (radius - thickness));
                Vector3 b = m.P(c0 * (radius + thickness), y, s0 * (radius + thickness));
                Vector3 c = m.P(c1 * (radius + thickness), y, s1 * (radius + thickness));
                Vector3 d = m.P(c1 * (radius - thickness), y, s1 * (radius - thickness));
                m.QuadN(a, b, c, d, Vector3.up, col);
            }
            return m.ToMesh("fx_select_ring_c");
        }

        /// <summary>World-space HP bar: dark back + coloured fill quad facing local +v at height yBottom (mounted on the entity root).</summary>
        public static void AddHpBar(MeshBuilder m, float yBottom, float frac, float width, Color fill)
        {
            float hw = width * 0.5f, h = 0.085f, y = yBottom + 0.02f;
            Color back = Hex(0x1A1E1C);
            Vector3 n = m.D(0f, 0.32f, -1f);
            if (n.y < 0f) n = -n;
            m.QuadN(m.P(-hw, y, 0.05f), m.P(hw, y, 0.05f), m.P(hw, y + h, 0.05f), m.P(-hw, y + h, 0.05f), n, back);
            if (frac > 0.001f)
            {
                float fw = hw * frac, y2 = y + 0.018f, h2 = h - 0.036f;
                m.QuadN(m.P(-hw + 0.016f, y2, 0.058f), m.P(-hw + fw * 2f, y2, 0.058f), m.P(-hw + fw * 2f, y2 + h2, 0.058f), m.P(-hw + 0.016f, y2 + h2, 0.058f), n, fill);
            }
        }
    }
}

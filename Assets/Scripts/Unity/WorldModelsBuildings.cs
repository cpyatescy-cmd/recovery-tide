using System;
using System.Collections.Generic;
using UnityEngine;

namespace RecoveryTide.Unity
{
    // ================================================================ BUILDINGS (R13 rebuild; 2x2 footprint, local origin = centre)
    public static partial class WorldModels
    {
        public static Mesh BuildBuildingMesh(string key, int state, float progress)
        {
            MeshBuilder m = NewLocal();
            if (state == 1) AddScaffold(m, progress);
            else if (state == 2) AddRubble(m, key != null ? key.GetHashCode() : 7);
            else AddBuilding(m, key);
            return m.ToMesh("bld_" + (key ?? "camp") + (state == 1 ? "_site" : (state == 2 ? "_rubble" : "")));
        }

        public static void AddBuilding(MeshBuilder m, string key)
        {
            switch (key)
            {
                case "camp": BCamp(m); break;
                case "hq": BHq(m); break;
                case "depot": BDepot(m); break;
                case "hub": BHub(m); break;
                case "power": BPower(m); break;
                case "water": BWater(m); break;
                case "farm": BFarm(m); break;
                case "workshop": BWorkshop(m); break;
                case "recovery": BRecovery(m); break;
                case "tower": BTower(m); break;
                case "garage": BGarage(m); break;
                case "helipad": BHelipad(m); break;
                case "barracks": BBarracks(m); break;
                case "clinic": BClinic(m); break;
                case "comms": BComms(m); break;
                case "natcap": BNatcap(m); break;
                default: BDepot(m); break;
            }
        }

        // ---- shared building sub-assemblies
        static Color DoorDark() { return Hex(0x39434A); }

        /// <summary>Pitched canvas tent: ridge along v (u-width w, v-depth d), walls half height, gable roof, entry flap toward +v.</summary>
        static void Tent(MeshBuilder m, float u, float v, float w, float d, float h, Color canvas, Color canvasDk)
        {
            float wall = h * 0.42f, hu = w * 0.5f, hv = d * 0.5f;
            m.Box(u, 0f, v, w, d, wall, canvasDk, canvasDk);
            m.Gable(u, wall, v, w, d, h - wall, canvas, canvasDk, false);
            m.Box(u, wall, v + hv + 0.005f, 0.2f, 0.05f, wall * 0.86f, DoorDark(), DoorDark());   // entry flap
            m.Box(u, 2f * wall + (h - wall) * 0.5f - 0.05f, v + hv - 0.02f, 0.16f, 0.06f, wall * 0.4f, DoorDark(), DoorDark());
            m.Limb(u, wall + h - wall, v - hv - 0.03f, u, wall + h - wall, v + hv + 0.03f, 0.022f, 0.022f, 4, WoodDk); // ridge pole
            m.Limb(u - hu, 0f, v, u - hu, wall + 0.02f, v, 0.02f, 0.02f, 4, WoodDk);
            m.Limb(u + hu, 0f, v, u + hu, wall + 0.02f, v, 0.02f, 0.02f, 4, WoodDk);
        }

        static void BCamp(MeshBuilder m)
        {
            Color canvas = Sand, canvasDk = Hex(0xBCAA80), bag = Hex(0xB5A27A), bagDk = Hex(0x8E7C58), door = Hex(0x4A4034);
            Slab(m, 0.07f, 0.9f, Hex(0x8F8468));
            m.Box(0f, 0.07f, 0f, 1.7f, 1.7f, 0.025f, Hex(0x9C9074), Hex(0xA69A7C));       // packed-earth pad
            // sandbag perimeter corners
            Sandbags(m, -0.66f, 0.1f, 0.84f, 0.5f, 0.2f, 3, true, bag, bagDk);
            Sandbags(m, 0.66f, 0.1f, -0.84f, 0.5f, 0.2f, 3, true, bag, bagDk);
            Sandbags(m, 0.84f, 0.1f, 0.5f, 0.46f, 0.2f, 3, false, bag, bagDk);
            Sandbags(m, -0.84f, 0.1f, -0.5f, 0.46f, 0.2f, 3, false, bag, bagDk);
            // tents
            Tent(m, -0.4f, -0.34f, 0.66f, 0.82f, 0.56f, canvas, canvasDk);
            Tent(m, 0.42f, -0.42f, 0.56f, 0.68f, 0.48f, canvasDk, Hex(0xA6956E));
            // command tent with ridge flag and teal stripe
            Tent(m, -0.04f, 0.4f, 0.86f, 0.66f, 0.64f, canvas, canvasDk);
            m.Box(-0.04f, 0.2f, 0.735f, 0.88f, 0.035f, 0.07f, Teal, TealLt);
            m.Box(0.22f, 0.72f, 0.4f, 0.06f, 0.06f, 0.62f, SteelDk, SteelDk);             // flag pole rising from ridge
            m.Box(0.39f, 1.22f, 0.4f, 0.3f, 0.035f, 0.18f, Teal, TealLt);
            // radio whip + field desk + crates
            m.Cyl(-0.38f, 0.4f, 0.56f, 0.03f, 0.018f, 0.92f, 5, SteelDk, SteelDk);
            m.Limb(-0.38f, 1.14f, 0.56f, -0.2f, 1.2f, 0.56f, 0.022f, 0.02f, 4, SteelDk);
            m.Box(0.56f, 0.1f, 0.6f, 0.34f, 0.24f, 0.2f, Wood, WoodDk);
            m.Box(0.56f, 0.3f, 0.6f, 0.36f, 0.26f, 0.03f, WoodDk, Wood);
            Crate(m, 0.76f, 0.1f, 0.3f, 0.24f, Amber, Gold); Crate(m, 0.76f, 0.1f, 0.02f, 0.2f, Wood, WoodDk, 0.3f);
            Crate(m, 0.74f, 0.3f, 0.3f, 0.2f, WoodDk, Wood, -0.2f);
            DrumBarrel(m, 0.68f, 0.1f, -0.78f, Teal, TealDk);
            // camp fire ring
            m.Cyl(-0.62f, 0.09f, 0.18f, 0.16f, 0.16f, 0.03f, 8, Hex(0x3A342C), Hex(0x3A342C));
            for (int i = 0; i < 6; i++) { float a = i * 1.047f; m.BoxR(-0.62f + Mathf.Cos(a) * 0.18f, 0.1f, 0.18f + Mathf.Sin(a) * 0.18f, 0.09f, 0.08f, 0.07f, a, Rock, ConcreteDk, Rock); }
            m.Cone(-0.62f, 0.12f, 0.18f, 0.07f, 0.16f, 5, Amber);
            Beacon(m, -0.82f, 0.1f, -0.82f, Teal, 0.4f);
        }

        static void BHq(MeshBuilder m)
        {
            Color wall = WallWarm, band = Teal, bandDk = TealDk, bandLt = TealLt, roof = Gold, roofDk = AmberDk;
            Slab(m, 0.1f, 0.92f, Concrete);
            // two-storey command post
            m.Box(-0.05f, 0.1f, -0.06f, 1.34f, 1.02f, 1.1f, wall, wall, wall);
            m.Box(-0.05f, 0.1f, -0.06f, 1.4f, 1.08f, 0.14f, bandDk, band, bandDk);          // plinth band
            m.Box(-0.05f, 0.64f, -0.06f, 1.42f, 1.1f, 0.1f, band, bandLt, band);            // storey band
            m.Box(-0.05f, 1.12f, -0.06f, 1.42f, 1.1f, 0.1f, bandDk, band, bandDk);          // cornice
            m.Box(-0.05f, 0.24f, 0.45f, 1.2f, 0.06f, 0.44f, Hex(0xA9A390), Hex(0xA9A390)); // recessed window band front
            m.Box(-0.05f, 0.72f, 0.45f, 1.2f, 0.06f, 0.36f, Hex(0xA9A390), Hex(0xA9A390));
            WinGrid(m, -0.05f, 0.47f, 1.0f, 4, 1, 0.3f, 0f, 0.2f, 0.18f, Window, bandDk);
            WinGrid(m, -0.05f, 0.47f, 1.0f, 4, 1, 0.8f, 0f, 0.2f, 0.16f, Glass, bandDk);
            // entrance: door, canopy on posts, steps
            m.Box(-0.05f, 0.1f, 0.47f, 0.24f, 0.06f, 0.34f, DoorDark(), DoorDark());
            m.Box(-0.05f, 0.08f, 0.66f, 0.56f, 0.36f, 0.06f, band, bandLt, bandDk);
            m.Box(-0.3f, 0.1f, 0.8f, 0.055f, 0.055f, 0.3f, SteelDk, SteelDk);
            m.Box(0.2f, 0.1f, 0.8f, 0.055f, 0.055f, 0.3f, SteelDk, SteelDk);
            Steps(m, -0.05f, 0.1f, 0.84f, 0.62f, 0.24f, 0.09f, 2, ConcreteDk);
            // gold hip roof with teal ridge + roof plant
            HipRoof(m, -0.05f, 1.22f, -0.06f, 1.5f, 1.16f, 0.34f, roof, bandDk, true, 0.42f);
            m.Box(0.36f, 1.32f, -0.3f, 0.24f, 0.2f, 0.16f, Steel, SteelDk);                  // AC unit
            m.Cyl(0.36f, 1.48f, -0.3f, 0.08f, 0.08f, 0.03f, 8, SteelDk, SteelDk);
            // side annex (west) with teal trim
            m.Box(-0.76f, 0.1f, 0.28f, 0.42f, 0.66f, 0.6f, WallCool, WallCool);
            m.Box(-0.76f, 0.62f, 0.28f, 0.46f, 0.7f, 0.07f, band, bandLt);
            m.Gable(-0.76f, 0.69f, 0.28f, 0.5f, 0.74f, 0.2f, roof, roofDk, false);
            WinRow(m, -0.76f, 0f, 1, 0.3f, 0.62f, 0.2f, 0.15f, Window);
            // comms mast at rear corner: lattice + dish + beacon
            Lattice(m, 0.56f, 1.22f, -0.48f, 0.12f, 0.045f, 0.52f, 3, SteelDk, Steel);
            Dish(m, 0.56f, 1.58f, -0.48f, 0.13f, White, Bone);
            m.Cyl(0.56f, 1.74f, -0.48f, 0.02f, 0.012f, 0.26f, 4, SteelDk, SteelDk);
            Beacon(m, 0.56f, 1.98f, -0.48f, Amber, 0.14f);
            // front flag, sandbags, generator
            Flag(m, -0.74f, 0.1f, 0.74f, 1.34f, Teal);
            Sandbags(m, 0.74f, 0.1f, 0.8f, 0.4f, 0.2f, 3, true, Hex(0xB5A27A), Hex(0x8E7C58));
            m.Box(0.62f, 0.1f, -0.78f, 0.34f, 0.26f, 0.26f, Steel, SteelDk);
            m.Box(0.62f, 0.18f, -0.64f, 0.24f, 0.04f, 0.12f, Orange, Amber);
            DrumBarrel(m, 0.84f, 0.1f, -0.62f, Orange, OrangeDk);
        }

        static void BDepot(MeshBuilder m)
        {
            Color acc = Orange, accDk = OrangeDk, accLt = Amber, wall = WallCool, wallDk = Hex(0x8E938C);
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // main warehouse hall
            m.Box(-0.16f, 0.08f, -0.16f, 1.26f, 0.94f, 0.74f, wall, wall);
            m.Box(-0.16f, 0.08f, -0.16f, 1.31f, 0.99f, 0.12f, wallDk, Concrete);
            m.Box(-0.16f, 0.62f, -0.16f, 1.32f, 1.0f, 0.12f, acc, accLt, accDk);           // orange fascia
            m.Box(-0.16f, 0.8f, -0.16f, 1.16f, 0.86f, 0.06f, SteelDk, Steel);               // flat roof
            // north-light skylights on roof
            for (int i = 0; i < 3; i++)
            {
                float u = -0.52f + i * 0.36f;
                m.Slope(u, u + 0.3f, -0.42f, -0.04f, 0.94f, 0.86f, GlassBlue, SteelDk);
                m.Box(u + 0.15f, 0.86f, -0.04f, 0.3f, 0.05f, 0.1f, SteelDk, SteelDk);
            }
            // loading dock: 3 roller doors + canopy + hazard lintel + bumpers
            m.Box(-0.16f, 0.08f, 0.31f, 1.08f, 0.05f, 0.44f, Hex(0x5A646C), DoorDark());
            for (int i = 0; i < 3; i++)
            {
                float u = -0.52f + i * 0.36f;
                m.Box(u, 0.08f, 0.345f, 0.3f, 0.05f, 0.4f, DoorDark(), DoorDark());
                for (int r = 0; r < 4; r++) m.Box(u, 0.12f + r * 0.09f, 0.372f, 0.3f, 0.018f, 0.025f, Hex(0x4E5961), Hex(0x4E5961));
                m.Box(u, 0.02f, 0.4f, 0.34f, 0.16f, 0.05f, Concrete, Concrete);
                m.Box(u - 0.16f, 0.05f, 0.42f, 0.05f, 0.06f, 0.14f, HazardY, HazardY);
                m.Box(u + 0.16f, 0.05f, 0.42f, 0.05f, 0.06f, 0.14f, HazardY, HazardY);
            }
            m.Box(-0.16f, 0.54f, 0.4f, 1.18f, 0.32f, 0.06f, accDk, acc);
            m.Box(-0.68f, 0.08f, 0.54f, 0.05f, 0.05f, 0.46f, SteelDk, SteelDk);
            m.Box(0.36f, 0.08f, 0.54f, 0.05f, 0.05f, 0.46f, SteelDk, SteelDk);
            m.Box(-0.16f, 0.56f, 0.565f, 1.16f, 0.02f, 0.05f, HazardK, HazardY);           // hazard stripe on canopy
            // front sign board
            m.Box(-0.16f, 0.64f, 0.325f, 0.62f, 0.04f, 0.16f, accDk, acc);
            m.Box(-0.16f, 0.7f, 0.35f, 0.4f, 0.02f, 0.045f, White, White);
            // side windows (east face)
            WinRowV(m, 0.475f, -0.42f, 0.22f, 3, 0.34f, 0.14f, 0.12f, GlassBlue);
            // yard: container stacks (corrugated), forklift, pallets
            Container(m, 0.62f, 0.08f, 0.5f, 0.52f, 0.3f, 0.3f, 0f, Teal, TealLt);
            Container(m, 0.62f, 0.38f, 0.5f, 0.5f, 0.28f, 0.28f, 0.06f, Amber, Gold);
            Container(m, 0.64f, 0.08f, 0.12f, 0.46f, 0.28f, 0.28f, 1.52f, Rust, Hex(0xB0603F));
            Forklift(m, -0.76f, 0.08f, 0.52f, 0.5f, Orange, SteelDk);
            Pallet(m, -0.4f, 0.08f, 0.66f, 0.34f, 0.28f, Khaki, Sand);
            Crate(m, -0.62f, 0.08f, 0.24f, 0.24f, Amber, Gold);
            Beacon(m, 0.42f, 0.86f, -0.36f, Amber, 0.26f);
            m.Box(-0.62f, 0.86f, -0.44f, 0.22f, 0.22f, 0.14f, Steel, SteelDk);              // roof vent
            m.Cyl(-0.62f, 1.0f, -0.44f, 0.1f, 0.08f, 0.04f, 8, SteelDk, SteelDk);
        }

        /// <summary>Corrugated shipping container (body + corner posts + recessed door bars).</summary>
        static void Container(MeshBuilder m, float u, float y, float v, float su, float sv, float sh, float yaw, Color body, Color trim)
        {
            m.BoxR(u, y, v, su, sv, sh, yaw, body, Mul(body, 1.12f), Mul(body, 0.8f));
            float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
            int ribs = Mathf.Max(3, (int)(su / 0.09f));
            for (int i = 0; i < ribs; i++)
            {
                float du = (i / (float)(ribs - 1) - 0.5f) * (su - 0.08f);
                float ox = du * c, oz = du * s;
                m.BoxR(u + ox, y + 0.03f, v + oz + sv * 0.5f * c, 0.035f, 0.02f, sh - 0.06f, yaw, Mul(body, 0.86f), Mul(body, 0.86f), Mul(body, 0.86f));
            }
            m.BoxR(u, y, v, su + 0.03f, sv + 0.03f, 0.045f, yaw, trim, trim, trim);
            m.BoxR(u, y + sh - 0.045f, v, su + 0.03f, sv + 0.03f, 0.045f, yaw, trim, trim, trim);
        }

        /// <summary>Tiny yard forklift (orange body, mast, forks).</summary>
        static void Forklift(MeshBuilder m, float u, float y, float v, float s, Color body, Color dark)
        {
            m.Box(u, y, v, 0.3f * s, 0.42f * s, 0.2f * s, body, Mul(body, 1.12f));
            m.Box(u, y + 0.2f * s, v - 0.05f * s, 0.24f * s, 0.2f * s, 0.2f * s, SteelDk, SteelDk);
            m.Box(u, y + 0.38f * s, v - 0.02f * s, 0.32f * s, 0.36f * s, 0.04f * s, dark, dark);
            m.Box(u - 0.13f * s, y + 0.2f * s, v - 0.02f * s, 0.035f, 0.035f, 0.22f * s, dark, dark);
            m.Box(u + 0.13f * s, y + 0.2f * s, v - 0.02f * s, 0.035f, 0.035f, 0.22f * s, dark, dark);
            m.Box(u, y + 0.05f * s, v + 0.26f * s, 0.3f * s, 0.05f * s, 0.62f * s, dark, Steel);
            m.Box(u - 0.09f * s, y + 0.03f * s, v + 0.42f * s, 0.05f * s, 0.28f * s, 0.04f * s, Steel, Steel);
            m.Box(u + 0.09f * s, y + 0.03f * s, v + 0.42f * s, 0.05f * s, 0.28f * s, 0.04f * s, Steel, Steel);
            m.Drum(u - 0.17f * s, y + 0.07f * s, v, u - 0.13f * s, y + 0.07f * s, v, 0.085f * s, 8, Tyre, SteelDk);
            m.Drum(u + 0.13f * s, y + 0.07f * s, v, u + 0.17f * s, y + 0.07f * s, v, 0.085f * s, 8, Tyre, SteelDk);
        }

        static void BHub(MeshBuilder m)
        {
            Color wall = WallWarm, band = Teal, bandDk = TealDk, bandLt = TealLt, gold = Gold, goldDk = AmberDk;
            Slab(m, 0.1f, 0.94f, Concrete);
            m.Box(0f, 0.1f, 0f, 1.74f, 1.46f, 0.08f, ConcreteDk, Concrete);
            Steps(m, 0f, 0.1f, 0.9f, 1.0f, 0.3f, 0.12f, 3, Concrete);
            // tier 1 main block
            m.Box(-0.1f, 0.18f, -0.06f, 1.42f, 1.08f, 0.66f, wall, wall);
            m.Box(-0.1f, 0.18f, -0.06f, 1.48f, 1.14f, 0.12f, bandDk, band, bandDk);
            m.Box(-0.1f, 0.6f, -0.06f, 1.48f, 1.14f, 0.1f, band, bandLt, band);
            for (int i = 0; i < 5; i++) m.Box(-0.62f + i * 0.26f, 0.3f, 0.5f, 0.085f, 0.08f, 0.3f, band, bandLt);   // pilasters
            WinGrid(m, -0.1f, 0.5f, 0.98f, 5, 1, 0.32f, 0f, 0.16f, 0.2f, Window, bandDk);
            m.Box(-0.1f, 0.26f, 0.505f, 0.3f, 0.06f, 0.3f, DoorDark(), DoorDark());
            Steps(m, -0.1f, 0.18f, 0.66f, 0.44f, 0.2f, 0.08f, 2, ConcreteDk);
            // tier 2
            m.Box(-0.12f, 0.84f, -0.08f, 0.92f, 0.74f, 0.44f, wall, wall);
            m.Box(-0.12f, 0.84f, -0.08f, 0.97f, 0.79f, 0.08f, bandDk, band);
            m.Box(-0.12f, 1.06f, -0.08f, 0.97f, 0.79f, 0.08f, band, bandLt);
            WinGrid(m, -0.12f, 0.3f, 0.62f, 3, 1, 1.02f, 0f, 0.14f, 0.16f, Window, bandDk);
            WinGridV(m, 0.335f, -0.08f, 0.4f, 2, 1, 1.02f, 0f, 0.12f, 0.16f, Window, bandDk);
            // tier 3 + gold hip roof + cupola spire
            m.Box(-0.12f, 1.28f, -0.08f, 0.56f, 0.46f, 0.3f, wall, wall);
            m.Box(-0.12f, 1.28f, -0.08f, 0.6f, 0.5f, 0.07f, band, bandLt);
            WinRow(m, -0.26f, 0.14f, 3, 1.34f, 0.16f, 0.09f, 0.14f, Window);
            HipRoof(m, -0.12f, 1.58f, -0.08f, 0.7f, 0.6f, 0.22f, gold, goldDk, true, 0.4f);
            m.Cyl(-0.12f, 1.8f, -0.08f, 0.15f, 0.08f, 0.16f, 8, gold, goldLt());
            m.Cyl(-0.12f, 1.96f, -0.08f, 0.03f, 0.015f, 0.34f, 5, goldDk, gold);
            // gold roof side annex (east)
            m.Box(0.66f, 0.18f, 0.42f, 0.44f, 0.52f, 0.5f, WallCool, WallCool);
            m.Box(0.66f, 0.18f, 0.42f, 0.48f, 0.56f, 0.1f, bandDk, band);
            m.Gable(0.66f, 0.68f, 0.42f, 0.52f, 0.62f, 0.2f, gold, goldDk, false);
            WinRow(m, 0.66f, 0f, 1, 0.36f, 0.69f, 0.2f, 0.16f, Window);
            m.Box(0.66f, 0.18f, 0.69f, 0.2f, 0.05f, 0.26f, DoorDark(), DoorDark());
            // satellite dish + mast + beacon on roof
            Dish(m, 0.5f, 0.9f, -0.34f, 0.22f, White, Bone);
            m.Cyl(0.55f, 0.9f, -0.34f, 0.04f, 0.04f, 0.3f, 5, SteelDk, SteelDk);
            Lattice(m, -0.56f, 0.9f, 0.3f, 0.1f, 0.035f, 0.7f, 3, SteelDk, Steel);
            m.Cyl(-0.56f, 1.6f, 0.3f, 0.02f, 0.012f, 0.3f, 4, SteelDk, SteelDk);
            Beacon(m, -0.56f, 1.9f, 0.3f, TealLt, 0.22f);
            // plaza: planters, flags, lamps
            Planter(m, -0.68f, 0.1f, 0.76f, 0.36f, 0.2f, ConcreteDk, Green);
            Planter(m, 0.7f, 0.1f, 0.8f, 0.32f, 0.18f, ConcreteDk, Green);
            Flag(m, -0.82f, 0.1f, 0.56f, 1.36f, Teal);
            Flag(m, 0.84f, 0.1f, 0.2f, 1.2f, Gold);
            LampPost(m, -0.34f, 0.1f, 0.84f, 0.7f);
            LampPost(m, 0.48f, 0.1f, 0.84f, 0.7f);
        }
        static Color goldLt() { return Hex(0xF2D27A); }

        static void BPower(MeshBuilder m)
        {
            Color acc = Amber, accDk = AmberDk, wall = WallDark, wallDk = SteelDk;
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // turbine hall
            m.Box(-0.3f, 0.08f, 0.08f, 0.96f, 0.9f, 0.6f, wall, wall);
            m.Box(-0.3f, 0.08f, 0.08f, 1.0f, 0.94f, 0.12f, accDk, acc, accDk);
            m.Box(-0.3f, 0.56f, 0.08f, 1.0f, 0.94f, 0.08f, accDk, acc, accDk);
            m.Box(-0.3f, 0.64f, 0.08f, 0.9f, 0.84f, 0.06f, wallDk, Steel);
            WinGrid(m, -0.3f, 0.535f, 0.64f, 4, 1, 0.3f, 0f, 0.14f, 0.16f, Window, accDk);
            m.Box(-0.3f, 0.2f, 0.54f, 0.22f, 0.05f, 0.3f, DoorDark(), DoorDark());        // door
            // louvre vents on hall (side)
            for (int i = 0; i < 4; i++) m.Box(0.185f, 0.34f + i * 0.05f, 0.08f, 0.04f, 0.4f, 0.025f, accDk, accDk);
            // twin cooling stacks with amber bands and dark caps
            m.Cyl(0.46f, 0.08f, -0.46f, 0.27f, 0.2f, 1.44f, 12, Concrete, ConcreteDk);
            for (int i = 0; i < 3; i++) m.Cyl(0.46f, 0.42f + i * 0.42f, -0.46f, 0.255f - i * 0.02f, 0.25f - i * 0.02f, 0.12f, 12, i == 1 ? accDk : acc, i == 1 ? accDk : acc);
            m.Cyl(0.46f, 1.5f, -0.46f, 0.2f, 0.22f, 0.09f, 12, SteelDk, SteelDk);
            m.Cyl(0.48f, 0.08f, 0.24f, 0.2f, 0.155f, 1.06f, 12, Concrete, ConcreteDk);
            m.Cyl(0.48f, 0.6f, 0.24f, 0.19f, 0.18f, 0.1f, 12, acc, acc);
            m.Cyl(0.48f, 1.1f, 0.24f, 0.155f, 0.17f, 0.07f, 12, SteelDk, SteelDk);
            // steam pipe from hall to stack
            m.Limb(-0.05f, 0.5f, -0.12f, 0.24f, 0.62f, -0.3f, 0.06f, 0.06f, 6, accDk);
            m.Limb(0.24f, 0.62f, -0.3f, 0.34f, 0.7f, -0.42f, 0.06f, 0.05f, 6, SteelDk);
            // transformer yard (front-left): 3 transformers with fins + bushings, fence posts
            for (int i = 0; i < 3; i++)
            {
                float u = -0.76f + i * 0.3f;
                m.Box(u, 0.08f, -0.52f, 0.24f, 0.3f, 0.34f, SteelDk, Steel);
                for (int f = 0; f < 3; f++) m.Box(u - 0.09f + f * 0.09f, 0.12f, -0.68f, 0.035f, 0.035f, 0.22f, accDk, accDk);
                m.Cyl(u - 0.06f, 0.42f, -0.52f, 0.035f, 0.028f, 0.14f, 6, Bone, Bone);
                m.Cyl(u + 0.06f, 0.42f, -0.52f, 0.035f, 0.028f, 0.14f, 6, Bone, Bone);
            }
            m.Limb(-0.76f, 0.58f, -0.52f, -0.16f, 0.58f, -0.52f, 0.025f, 0.025f, 4, SteelDk);
            for (int i = 0; i < 4; i++) m.Box(-0.86f + i * 0.2f, 0.08f, -0.74f, 0.045f, 0.045f, 0.36f, SteelDk, SteelDk);
            m.Box(-0.56f, 0.36f, -0.74f, 0.64f, 0.03f, 0.03f, SteelDk, SteelDk);
            // amber battery cabinet + lightning mast + beacon
            m.Box(0.06f, 0.08f, 0.66f, 0.32f, 0.3f, 0.34f, acc, Mul(acc, 1.14f));
            m.Box(0.06f, 0.2f, 0.815f, 0.24f, 0.03f, 0.06f, HazardK, HazardK);
            Lattice(m, -0.74f, 0.08f, 0.6f, 0.09f, 0.03f, 1.44f, 5, SteelDk, Steel);
            m.Cyl(-0.74f, 1.52f, 0.6f, 0.022f, 0.01f, 0.3f, 4, SteelDk, SteelDk);
            Beacon(m, -0.74f, 1.8f, 0.6f, Amber, 0.1f);
            Beacon(m, 0.72f, 0.08f, -0.76f, Amber, 0.34f);
            DrumBarrel(m, 0.8f, 0.08f, 0.66f, Orange, OrangeDk);
        }

        static void BWater(MeshBuilder m)
        {
            Color acc = Cyan, accDk = CyanDk, accLt = Ice;
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // main clarifier tank with rim, water disc, centre hub and scraper bridge
            m.Cyl(-0.36f, 0.08f, -0.12f, 0.5f, 0.5f, 0.6f, 16, Bone, accLt);
            m.Cyl(-0.36f, 0.22f, -0.12f, 0.52f, 0.52f, 0.12f, 16, acc, acc);
            m.Cyl(-0.36f, 0.66f, -0.12f, 0.515f, 0.515f, 0.08f, 16, accDk, Mul(accDk, 1.1f));
            m.Cyl(-0.36f, 0.74f, -0.12f, 0.41f, 0.41f, 0.02f, 16, acc, Mul(acc, 1.15f));   // water surface
            m.Cyl(-0.36f, 0.74f, -0.12f, 0.1f, 0.08f, 0.12f, 8, SteelDk, Steel);
            m.Box(-0.36f, 0.83f, -0.12f, 0.96f, 0.07f, 0.045f, Steel, Steel);               // bridge arm
            m.Box(-0.36f, 0.86f, -0.12f, 0.96f, 0.035f, 0.03f, accDk, accDk);
            for (int i = 0; i < 10; i++) { float a = i * 0.6283f; m.Box(-0.36f + Mathf.Cos(a) * 0.47f, 0.74f, -0.12f + Mathf.Sin(a) * 0.47f, 0.035f, 0.035f, 0.13f, SteelDk, SteelDk); }
            // second tank (conical roof) with ladder
            m.Cyl(0.44f, 0.08f, -0.36f, 0.33f, 0.33f, 0.62f, 14, Bone, Bone);
            m.Cyl(0.44f, 0.28f, -0.36f, 0.345f, 0.345f, 0.1f, 14, acc, acc);
            m.Cyl(0.44f, 0.62f, -0.36f, 0.345f, 0.345f, 0.08f, 14, accDk, accDk);
            m.Cyl(0.44f, 0.7f, -0.36f, 0.36f, 0.05f, 0.16f, 14, accDk, acc);
            Ladder(m, 0.44f, 0.08f, -0.02f, 0.16f, 0.66f, SteelDk);
            // small filter tower
            m.Cyl(0.5f, 0.08f, 0.3f, 0.2f, 0.2f, 0.78f, 12, Hex(0xC9CBBE), accLt);
            m.Cyl(0.5f, 0.4f, 0.3f, 0.21f, 0.21f, 0.08f, 12, acc, acc);
            m.Cyl(0.5f, 0.6f, 0.3f, 0.21f, 0.21f, 0.07f, 12, accDk, accDk);
            m.Cyl(0.5f, 0.86f, 0.3f, 0.15f, 0.09f, 0.08f, 10, accDk, acc);
            // pump house with cyan gable roof
            m.Box(-0.46f, 0.08f, 0.58f, 0.64f, 0.42f, 0.46f, WallWarm, WallWarm);
            m.Box(-0.46f, 0.08f, 0.58f, 0.68f, 0.46f, 0.1f, accDk, acc);
            m.Gable(-0.46f, 0.54f, 0.58f, 0.74f, 0.5f, 0.18f, acc, accDk, true);
            m.Box(-0.46f, 0.24f, 0.795f, 0.2f, 0.05f, 0.15f, Window);
            m.Box(-0.68f, 0.1f, 0.795f, 0.14f, 0.05f, 0.3f, DoorDark(), DoorDark());
            m.Cyl(-0.26f, 0.76f, 0.58f, 0.05f, 0.045f, 0.22f, 6, SteelDk, SteelDk);
            // pipe network with elbows + valves
            m.Limb(-0.36f, 0.36f, 0.38f, -0.36f, 0.36f, 0.6f, 0.065f, 0.065f, 6, accDk);
            m.Limb(-0.36f, 0.36f, 0.6f, -0.14f, 0.36f, 0.72f, 0.065f, 0.06f, 6, Steel);
            m.Limb(0.44f, 0.36f, -0.06f, 0.5f, 0.36f, 0.1f, 0.06f, 0.06f, 6, accDk);
            m.Limb(0.5f, 0.36f, 0.1f, 0.5f, 0.36f, 0.3f, 0.06f, 0.06f, 6, Steel);
            m.Cyl(-0.36f, 0.4f, 0.5f, 0.05f, 0.05f, 0.07f, 8, Red, Red);                    // valve wheel
            m.Cyl(0.5f, 0.4f, 0.14f, 0.05f, 0.05f, 0.07f, 8, Red, Red);
            m.Limb(-0.36f, 0.26f, -0.06f, 0.12f, 0.26f, 0.02f, 0.07f, 0.06f, 6, SteelDk);   // transfer pipe tank -> filter
            m.Limb(0.12f, 0.26f, 0.02f, 0.44f, 0.28f, 0.24f, 0.06f, 0.06f, 6, accDk);
            Beacon(m, 0.8f, 0.08f, 0.66f, Cyan, 0.36f);
            DrumBarrel(m, -0.8f, 0.08f, 0.66f, Cyan, CyanDk);
        }

        static void BFarm(MeshBuilder m)
        {
            Color acc = Green, accDk = GreenDk, glass = Hex(0xB9E0C0), frame = White, soil = Hex(0x7A6A50);
            Slab(m, 0.08f, 0.92f, Hex(0x7A6A50));
            // greenhouse A (west, long axis v)
            Greenhouse(m, -0.42f, 0.08f, -0.12f, 0.62f, 1.18f, 0.36f, 0.34f, glass, frame, accDk);
            // greenhouse B (east)
            Greenhouse(m, 0.4f, 0.08f, -0.42f, 0.5f, 0.78f, 0.32f, 0.28f, Hex(0xCBE8C6), frame, accDk);
            // hydroponic trough rows (east-front) with crops
            for (int r = 0; r < 3; r++)
            {
                float v = 0.08f + r * 0.19f;
                m.Box(0.42f, 0.1f, v, 0.56f, 0.1f, 0.12f, frame, Bone);
                m.Box(0.42f, 0.22f, v, 0.5f, 0.06f, 0.08f, accDk, acc);
                for (int k = 0; k < 5; k++) m.Blob(0.2f + k * 0.11f, 0.34f, v, 0.055f, acc, Mul(acc, 1.2f), 5);
            }
            m.Limb(0.16f, 0.16f, 0.02f, 0.16f, 0.16f, 0.46f, 0.025f, 0.025f, 5, CyanDk);    // irrigation pipe
            for (int r = 0; r < 3; r++) m.Limb(0.16f, 0.16f, 0.08f + r * 0.19f, 0.68f, 0.16f, 0.08f + r * 0.19f, 0.018f, 0.018f, 4, CyanDk);
            // water tank
            Tank(m, -0.78f, 0.08f, 0.6f, 0.14f, 0.52f, Cyan, CyanDk, Cyan, 10);
            // harvest crates + compost bin
            Crate(m, 0.76f, 0.08f, 0.56f, 0.24f, Amber, Gold); Crate(m, 0.76f, 0.08f, 0.3f, 0.2f, acc, accDk, 0.3f);
            m.Box(-0.3f, 0.08f, 0.76f, 0.42f, 0.2f, 0.26f, Wood, WoodDk);
            m.Box(-0.3f, 0.3f, 0.76f, 0.44f, 0.22f, 0.05f, WoodDk, Wood);
            m.Box(-0.3f, 0.34f, 0.76f, 0.34f, 0.16f, 0.05f, soil, soil);
            Beacon(m, 0.8f, 0.08f, 0.78f, Green, 0.3f);
        }

        /// <summary>Glass greenhouse: low frame walls + glass gable roof with white ribs and ridge vent.</summary>
        static void Greenhouse(MeshBuilder m, float u, float y, float v, float w, float d, float wallH, float roofH, Color glass, Color frame, Color trim)
        {
            float hu = w * 0.5f, hv = d * 0.5f;
            m.Box(u, y, v, w, d, wallH, Bone, Bone);
            m.Box(u, y, v, w + 0.04f, d + 0.04f, 0.08f, trim, trim);
            m.Gable(u, y + wallH, v, w, d, roofH, glass, Mul(glass, 0.86f), false);
            // roof ribs along the slope (thin frame bars over both slopes)
            int ribs = Mathf.Max(3, (int)(d / 0.26f));
            for (int i = 0; i <= ribs; i++)
            {
                float vv = v - hv + d * (i / (float)ribs);
                m.Limb(u - hu, y + wallH, vv, u, y + wallH + roofH, vv, 0.022f, 0.022f, 4, frame);
                m.Limb(u, y + wallH + roofH, vv, u + hu, y + wallH, vv, 0.022f, 0.022f, 4, frame);
            }
            m.Box(u - hu, y + wallH - 0.03f, v, 0.05f, d + 0.04f, 0.05f, frame, frame);
            m.Box(u + hu, y + wallH - 0.03f, v, 0.05f, d + 0.04f, 0.05f, frame, frame);
            m.Box(u, y + wallH + roofH - 0.02f, v, 0.07f, d + 0.06f, 0.05f, frame, frame);
            // corner posts + door
            for (int i = 0; i < 4; i++) m.Box(u + ((i & 1) == 0 ? -hu : hu), y, v + ((i & 2) == 0 ? -hv : hv), 0.06f, 0.06f, wallH, frame, frame);
            m.Box(u, y + 0.02f, v + hv + 0.005f, w * 0.32f, 0.05f, wallH * 0.8f, DoorDark(), DoorDark());
            m.Box(u + hu * 0.45f, y + 0.2f, v + hv + 0.02f, 0.03f, 0.03f, 0.18f, trim, trim);   // crop peek strip
        }

        static void BWorkshop(MeshBuilder m)
        {
            Color acc = Orange, accDk = OrangeDk, wall = Steel, wallDk = SteelDk;
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // main shed
            m.Box(0f, 0.08f, -0.1f, 1.46f, 1.16f, 0.56f, wall, wall);
            m.Box(0f, 0.08f, -0.1f, 1.52f, 1.22f, 0.12f, wallDk, ConcreteDk);
            m.Box(0f, 0.56f, -0.1f, 1.52f, 1.22f, 0.1f, acc, Mul(acc, 1.1f));
            // saw-tooth north-light bays
            for (int i = 0; i < 3; i++)
            {
                float u = -0.48f + i * 0.48f;
                m.Box(u, 0.62f, -0.1f, 0.44f, 1.1f, 0.2f, wallDk, wallDk);
                m.Slope(u - 0.22f, u + 0.22f, -0.52f, 0.32f, 0.86f, 0.76f, GlassBlue, accDk);
                m.Box(u + 0.22f, 0.62f, -0.1f, 0.04f, 1.14f, 0.26f, accDk, accDk);
            }
            // front: two roller doors + hazard lintel + sign
            for (int i = 0; i < 2; i++)
            {
                float u = -0.4f + i * 0.7f;
                m.Box(u, 0.08f, 0.49f, 0.46f, 0.05f, 0.42f, DoorDark(), DoorDark());
                for (int r = 0; r < 4; r++) m.Box(u, 0.12f + r * 0.1f, 0.52f, 0.46f, 0.02f, 0.025f, Hex(0x4E5961), Hex(0x4E5961));
                m.Box(u, 0.52f, 0.5f, 0.5f, 0.08f, 0.05f, HazardK, HazardY);
            }
            // side windows
            WinRowV(m, 0.755f, -0.42f, 0.3f, 3, 0.3f, 0.16f, 0.14f, Window);
            m.Box(0.75f, 0.3f, 0.38f, 0.04f, 0.24f, 0.3f, DoorDark(), DoorDark());
            // roof vents + chimney
            m.Box(-0.3f, 0.72f, 0.2f, 0.26f, 0.26f, 0.14f, Steel, SteelDk);
            m.Cyl(0.64f, 0.08f, -0.58f, 0.11f, 0.095f, 1.36f, 10, wallDk, SteelDk);
            m.Cyl(0.64f, 0.62f, -0.58f, 0.12f, 0.12f, 0.1f, 10, acc, acc);
            m.Cyl(0.64f, 1.28f, -0.58f, 0.115f, 0.115f, 0.08f, 10, acc, acc);
            m.Cyl(0.64f, 1.44f, -0.58f, 0.12f, 0.14f, 0.08f, 10, SteelDk, SteelDk);
            // gantry crane arm (orange) + hook + chain
            m.Box(-0.66f, 0.62f, 0.3f, 0.09f, 0.09f, 0.52f, accDk, acc);
            m.Limb(-0.66f, 1.12f, 0.3f, -0.08f, 1.24f, 0.3f, 0.06f, 0.045f, 5, acc);
            m.Limb(-0.08f, 1.24f, 0.3f, -0.08f, 0.86f, 0.3f, 0.018f, 0.018f, 4, SteelDk);
            m.Box(-0.08f, 0.78f, 0.3f, 0.1f, 0.1f, 0.1f, accDk, acc);
            // yard: machine block, steel beams, gas cylinders, crates
            m.Box(0.42f, 0.08f, 0.6f, 0.46f, 0.32f, 0.34f, acc, Mul(acc, 1.12f));
            for (int i = 0; i < 3; i++) m.Box(0.1f, 0.08f + i * 0.06f, 0.68f, 0.9f, 0.14f, 0.05f, i == 1 ? SteelDk : Steel, SteelDk);
            m.Cyl(-0.72f, 0.08f, 0.64f, 0.07f, 0.07f, 0.34f, 8, Teal, TealDk);
            m.Cyl(-0.56f, 0.08f, 0.7f, 0.07f, 0.07f, 0.34f, 8, Red, RedDk);
            m.Cyl(-0.64f, 0.42f, 0.67f, 0.02f, 0.02f, 0.1f, 4, SteelDk, SteelDk);
            Crate(m, 0.72f, 0.08f, 0.22f, 0.24f, Amber, Gold);
        }

        static void BRecovery(MeshBuilder m)
        {
            Color acc = Hex(0xD9955A), accDk = Hex(0xA96C36), wall = WallWarm;
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // main recovery hall with gable roof + skylights
            m.Box(-0.2f, 0.08f, -0.18f, 1.2f, 0.94f, 0.64f, wall, wall);
            m.Box(-0.2f, 0.08f, -0.18f, 1.26f, 1.0f, 0.12f, accDk, acc);
            m.Gable(-0.2f, 0.72f, -0.18f, 1.3f, 1.04f, 0.34f, acc, accDk, true);
            // vertical side siding ribs (front face)
            for (int i = 0; i < 6; i++) m.Box(-0.7f + i * 0.2f, 0.22f, 0.29f, 0.04f, 0.05f, 0.46f, accDk, accDk);
            m.Box(-0.44f, 0.08f, 0.3f, 0.44f, 0.06f, 0.36f, DoorDark(), DoorDark());
            m.Box(-0.44f, 0.3f, 0.33f, 0.44f, 0.02f, 0.03f, HazardY, HazardY);
            WinRow(m, 0.06f, 0.28f, 2, 0.3f, 0.31f, 0.2f, 0.14f, Window);
            m.Slope(-0.46f, -0.16f, -0.52f, -0.18f, 0.96f, 0.84f, GlassBlue, accDk);
            m.Slope(0.0f, 0.3f, -0.52f, -0.18f, 0.96f, 0.84f, GlassBlue, accDk);
            // sorting silo with conical cap + bands
            Tank(m, 0.5f, 0.08f, -0.46f, 0.26f, 0.92f, acc, accDk, acc, 12, 0.5f);
            m.Cyl(0.5f, 1.0f, -0.46f, 0.28f, 0.03f, 0.2f, 12, accDk, acc);
            Ladder(m, 0.5f, 0.08f, -0.18f, 0.14f, 0.94f, SteelDk);
            // conveyor from yard up to silo hopper
            m.Box(0.5f, 0.72f, 0.02f, 0.2f, 0.2f, 0.2f, accDk, acc);
            m.Slope(0.32f, 0.5f, 0.16f, 0.68f, 0.64f, 0.3f, Steel, accDk);
            m.Limb(0.3f, 0.16f, 0.66f, 0.3f, 0.46f, 0.66f, 0.03f, 0.03f, 4, SteelDk);
            m.Limb(0.52f, 0.16f, 0.66f, 0.52f, 0.46f, 0.66f, 0.03f, 0.03f, 4, SteelDk);
            // material piles (sand / gravel) + pallets/crates
            m.Cyl(-0.68f, 0.08f, 0.62f, 0.3f, 0.03f, 0.3f, 8, Hex(0xC9A45A), Hex(0xD9B46A));
            m.Cyl(-0.34f, 0.08f, 0.74f, 0.2f, 0.03f, 0.22f, 7, Concrete, ConcreteDk);
            Pallet(m, 0.02f, 0.08f, 0.72f, 0.34f, 0.28f, Sand, Bone);
            Crate(m, 0.32f, 0.08f, 0.72f, 0.24f, Amber, Gold);
            Crate(m, 0.32f, 0.3f, 0.72f, 0.2f, Wood, WoodDk, 0.2f);
            Beacon(m, -0.78f, 0.08f, -0.22f, acc, 0.42f);
        }

        static void BTower(MeshBuilder m)
        {
            Color steel = SteelDk, steelLt = Steel, wood = Hex(0x8A6E4A), woodDk = WoodDk, bag = Hex(0xB5A27A), bagDk = Hex(0x8E7C58);
            Slab(m, 0.08f, 0.9f, ConcreteDk);
            // sandbag ring around the base
            Sandbags(m, 0f, 0.1f, 0.8f, 1.3f, 0.2f, 6, true, bag, bagDk);
            Sandbags(m, 0f, 0.1f, -0.8f, 1.3f, 0.2f, 6, true, bag, bagDk);
            Sandbags(m, -0.8f, 0.1f, 0f, 1.5f, 0.2f, 6, false, bag, bagDk);
            Sandbags(m, 0.8f, 0.1f, 0f, 1.5f, 0.2f, 6, false, bag, bagDk);
            // timber legs + braces
            float lx = 0.44f, topY = 1.62f;
            for (int i = 0; i < 4; i++)
            {
                float su = (i & 1) == 0 ? -lx : lx, sv = (i & 2) == 0 ? -lx : lx;
                m.Box(su, 0.1f, sv, 0.12f, 0.12f, topY - 0.1f, wood, woodDk);
                m.Box(su, 0.1f, sv, 0.16f, 0.16f, 0.14f, woodDk, wood);      // footing collar
            }
            // horizontal ties at two heights + X braces
            for (int lvl = 0; lvl < 2; lvl++)
            {
                float y = 0.5f + lvl * 0.6f;
                m.Box(0f, y, lx, 1.0f, 0.07f, 0.07f, woodDk, wood); m.Box(0f, y, -lx, 1.0f, 0.07f, 0.07f, woodDk, wood);
                m.Box(lx, y, 0f, 0.07f, 1.0f, 0.07f, woodDk, wood); m.Box(-lx, y, 0f, 0.07f, 1.0f, 0.07f, woodDk, wood);
            }
            m.Limb(-lx, 0.14f, lx, lx, 0.96f, lx, 0.035f, 0.035f, 4, woodDk);
            m.Limb(lx, 0.14f, lx, -lx, 0.96f, lx, 0.035f, 0.035f, 4, woodDk);
            m.Limb(lx, 0.14f, -lx, lx, 0.96f, lx, 0.035f, 0.035f, 4, woodDk);
            // mid platform + ladder
            m.Box(0f, 1.02f, 0f, 1.02f, 1.02f, 0.07f, woodDk, wood);
            for (int i = 0; i < 4; i++)
            {
                m.Box(-0.46f + i * 0.306f, 1.09f, 0.46f, 0.04f, 0.04f, 0.22f, woodDk, woodDk);
                m.Box(-0.46f + i * 0.306f, 1.09f, -0.46f, 0.04f, 0.04f, 0.22f, woodDk, woodDk);
            }
            m.Box(0f, 1.3f, 0.46f, 0.96f, 0.05f, 0.05f, wood, wood); m.Box(0f, 1.3f, -0.46f, 0.96f, 0.05f, 0.05f, wood, wood);
            Ladder(m, 0f, 0.12f, 0.52f, 0.18f, 1.5f, SteelDk);
            // top deck + sandbag parapet + roof on 4 posts
            m.Box(0f, topY, 0f, 1.08f, 1.08f, 0.09f, woodDk, wood);
            Sandbags(m, 0f, topY + 0.09f, 0.48f, 1.0f, 0.16f, 5, true, bag, bagDk);
            Sandbags(m, 0f, topY + 0.09f, -0.48f, 1.0f, 0.16f, 5, true, bag, bagDk);
            Sandbags(m, 0.48f, topY + 0.09f, 0f, 0.86f, 0.16f, 4, false, bag, bagDk);
            Sandbags(m, -0.48f, topY + 0.09f, 0f, 0.86f, 0.16f, 4, false, bag, bagDk);
            for (int i = 0; i < 4; i++) { float su = (i & 1) == 0 ? -0.44f : 0.44f, sv = (i & 2) == 0 ? -0.44f : 0.44f; m.Box(su, topY + 0.09f, sv, 0.07f, 0.07f, 0.48f, steel, steel); }
            m.Box(0f, topY + 0.57f, 0f, 1.1f, 1.1f, 0.06f, steel, steelLt);
            m.Gable(0f, topY + 0.63f, 0f, 1.12f, 1.12f, 0.14f, Olive, OliveDk, true);
            // searchlight + MG barrel + ammo crates + beacon
            m.Cyl(0.36f, topY + 0.64f, 0.36f, 0.09f, 0.11f, 0.12f, 8, Amber, Mul(Amber, 1.15f));
            m.Cyl(0.36f, topY + 0.58f, 0.36f, 0.03f, 0.03f, 0.07f, 5, steel, steel);
            m.Limb(-0.1f, topY + 0.2f, 0.44f, -0.32f, topY + 0.24f, 0.68f, 0.03f, 0.022f, 5, steel);
            m.Box(0.3f, topY + 0.09f, -0.3f, 0.2f, 0.16f, 0.14f, Olive, OliveDk);
            Crate(m, -0.34f, 0.1f, 0.4f, 0.26f, Olive, OliveDk, 0.3f);
            Crate(m, 0.36f, 0.1f, 0.42f, 0.22f, Amber, Gold);
            Beacon(m, 0f, topY + 0.78f, -0.42f, Amber, 0.14f);
        }

        static void BGarage(MeshBuilder m)
        {
            Color wall = Hex(0x7E8672), wallDk = Hex(0x5A6152), olive = Olive, oliveDk = OliveDk, oliveLt = OliveLt;
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // hangar hall with shallow gable (ridge along v -> slopes east/west)
            m.Box(0f, 0.08f, -0.08f, 1.42f, 1.16f, 0.68f, wall, wall);
            m.Box(0f, 0.08f, -0.08f, 1.48f, 1.22f, 0.12f, wallDk, ConcreteDk);
            m.Box(0f, 0.62f, -0.08f, 1.48f, 1.22f, 0.1f, olive, oliveLt);
            m.Gable(0f, 0.76f, -0.08f, 1.52f, 1.26f, 0.26f, RoofSlate, wallDk, false);
            // roof ribs
            for (int i = 0; i < 5; i++) m.Limb(-0.7f + i * 0.35f, 0.79f, -0.68f, -0.7f + i * 0.35f, 1.02f - Mathf.Abs(i - 2) * 0.02f, -0.08f, 0.028f, 0.028f, 4, wallDk);
            // front: big bay opening (dark) + rolled door + hazard frame
            m.Box(0.02f, 0.08f, 0.51f, 0.96f, 0.05f, 0.54f, Hex(0x262B30), Hex(0x262B30));
            m.Box(0.02f, 0.5f, 0.53f, 0.96f, 0.03f, 0.12f, Steel, SteelDk);
            for (int r = 0; r < 3; r++) m.Box(0.02f, 0.52f + r * 0.035f, 0.548f, 0.96f, 0.02f, 0.02f, SteelDk, SteelDk);
            m.Box(-0.48f, 0.08f, 0.52f, 0.05f, 0.06f, 0.56f, HazardY, HazardY); m.Box(0.52f, 0.08f, 0.52f, 0.05f, 0.06f, 0.56f, HazardY, HazardY);
            m.Box(0.02f, 0.6f, 0.52f, 1.04f, 0.06f, 0.05f, HazardK, HazardY);
            // side office with window + door + vent fans
            WinRowV(m, 0.735f, -0.5f, 0.34f, 3, 0.3f, 0.18f, 0.16f, Window);
            m.Box(0.735f, 0.14f, 0.36f, 0.04f, 0.2f, 0.34f, DoorDark(), DoorDark());
            m.Cyl(0.74f, 0.42f, -0.52f, 0.1f, 0.1f, 0.05f, 8, SteelDk, SteelDk);
            // roof vents
            m.Box(-0.34f, 0.96f, -0.3f, 0.26f, 0.26f, 0.13f, Steel, SteelDk);
            m.Box(0.34f, 0.96f, 0.1f, 0.22f, 0.22f, 0.11f, Steel, SteelDk);
            // yard: tyres, fuel drums, tow derrick, crates
            for (int i = 0; i < 3; i++) m.Drum(-0.66f, 0.08f + i * 0.11f, 0.62f, -0.66f, 0.19f + i * 0.11f, 0.62f, 0.19f, 10, Tyre, Hex(0x3A3D42));
            DrumBarrel(m, -0.84f, 0.08f, 0.42f, Orange, OrangeDk); DrumBarrel(m, -0.84f, 0.08f, 0.26f, Red, RedDk);
            m.Box(0.74f, 0.08f, 0.68f, 0.08f, 0.08f, 0.72f, SteelDk, Steel);                    // derrick post
            m.Limb(0.74f, 0.6f, 0.68f, 0.52f, 0.84f, 0.78f, 0.035f, 0.03f, 4, Steel);
            m.Limb(0.52f, 0.84f, 0.78f, 0.52f, 0.56f, 0.78f, 0.015f, 0.015f, 4, SteelDk);
            m.Box(0.52f, 0.48f, 0.78f, 0.08f, 0.08f, 0.08f, SteelDk, SteelDk);
            Crate(m, 0.4f, 0.08f, 0.72f, 0.22f, Olive, OliveDk, 0.25f);
            Beacon(m, -0.76f, 0.08f, -0.8f, OliveLt, 0.4f);
        }

        static void BHelipad(MeshBuilder m)
        {
            // octagonal landing pad
            m.Cyl(0f, 0f, 0f, 1.04f, 0.98f, 0.09f, 8, ConcreteDk, Concrete, true, 0.392699f);
            // hazard-striped edge markers + yellow perimeter ring segments
            for (int i = 0; i < 8; i++)
            {
                float a = i * 0.785398f + 0.392699f;
                m.BoxR(Mathf.Cos(a) * 0.86f, 0.09f, Mathf.Sin(a) * 0.86f, 0.26f, 0.07f, 0.025f, -a + 1.5708f, HazardY, HazardY, HazardY);
            }
            // painted yellow H + centre ring
            m.Box(-0.24f, 0.09f, 0f, 0.14f, 0.62f, 0.02f, HazardY, HazardY);
            m.Box(0.24f, 0.09f, 0f, 0.14f, 0.62f, 0.02f, HazardY, HazardY);
            m.Box(0f, 0.09f, 0f, 0.36f, 0.14f, 0.02f, HazardY, HazardY);
            for (int i = 0; i < 12; i++) { float a = i * 0.5236f; m.BoxR(Mathf.Cos(a) * 0.56f, 0.09f, Mathf.Sin(a) * 0.56f, 0.16f, 0.05f, 0.02f, -a + 1.5708f, White, White, White); }
            // perimeter lights
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.0472f + 0.26f;
                float u = Mathf.Cos(a) * 0.94f, v = Mathf.Sin(a) * 0.94f;
                m.Cyl(u, 0.02f, v, 0.05f, 0.04f, 0.24f, 6, SteelDk, SteelDk);
                m.Cyl(u, 0.26f, v, 0.065f, 0.065f, 0.07f, 6, Amber, Mul(Amber, 1.18f));
            }
            // ready-room hut at rear-left
            m.Box(-0.34f, 0.1f, -0.64f, 0.54f, 0.4f, 0.42f, WallCool, WallCool);
            m.Gable(-0.34f, 0.52f, -0.64f, 0.6f, 0.46f, 0.18f, Orange, OrangeDk, true);
            m.Box(-0.34f, 0.28f, -0.435f, 0.2f, 0.05f, 0.14f, Window);
            m.Box(-0.2f, 0.1f, -0.435f, 0.12f, 0.05f, 0.26f, DoorDark(), DoorDark());
            // fuel bowser cart + drums
            m.Box(0.36f, 0.1f, -0.62f, 0.5f, 0.3f, 0.06f, SteelDk, SteelDk);
            m.Drum(0.16f, 0.32f, -0.62f, 0.56f, 0.32f, -0.62f, 0.15f, 10, Orange, Amber);
            m.Drum(0.36f, 0.2f, -0.47f, 0.36f, 0.2f, -0.44f, 0.1f, 8, Tyre, SteelDk);
            m.Limb(0.56f, 0.32f, -0.62f, 0.74f, 0.36f, -0.62f, 0.025f, 0.025f, 4, SteelDk);
            // wind sock
            m.Cyl(0.74f, 0.1f, 0.42f, 0.035f, 0.025f, 0.96f, 5, Bone, Bone);
            m.Cone(0.74f, 0.98f, 0.42f, 0.08f, 0.34f, 8, Orange);
            m.Box(0.72f, 0.86f, 0.42f, 0.2f, 0.02f, 0.12f, White, White);
            Beacon(m, 0f, 0.1f, -0.94f, Amber, 0.24f);
        }

        static void BBarracks(MeshBuilder m)
        {
            Color wall = Hex(0xB9B59A), wallDk = Hex(0x9A9578), olive = Olive, oliveDk = OliveDk, oliveLt = OliveLt, roof = Terracotta;
            Slab(m, 0.08f, 0.92f, Concrete);
            // two-storey barracks block
            m.Box(-0.1f, 0.08f, -0.12f, 1.3f, 0.92f, 0.98f, wall, wall);
            m.Box(-0.1f, 0.08f, -0.12f, 1.36f, 0.98f, 0.12f, wallDk, Concrete);
            m.Box(-0.1f, 0.56f, -0.12f, 1.36f, 0.98f, 0.08f, olive, oliveLt);
            m.Box(-0.1f, 1.06f, -0.12f, 1.38f, 1.0f, 0.08f, oliveDk, olive);
            WinGrid(m, -0.1f, 0.4f, 1.04f, 5, 1, 0.28f, 0f, 0.16f, 0.18f, Window, oliveDk);
            WinGrid(m, -0.1f, 0.4f, 1.04f, 5, 1, 0.76f, 0f, 0.16f, 0.16f, GlassBlue, oliveDk);
            m.Box(-0.1f, 0.08f, 0.4f, 0.24f, 0.06f, 0.36f, DoorDark(), DoorDark());
            m.Box(-0.1f, 0.46f, 0.58f, 0.5f, 0.34f, 0.055f, olive, oliveLt, oliveDk);
            m.Box(-0.3f, 0.08f, 0.72f, 0.055f, 0.055f, 0.4f, WoodDk, Wood); m.Box(0.1f, 0.08f, 0.72f, 0.055f, 0.055f, 0.4f, WoodDk, Wood);
            Steps(m, -0.1f, 0.08f, 0.78f, 0.54f, 0.24f, 0.08f, 2, ConcreteDk);
            // roof
            m.Gable(-0.1f, 1.14f, -0.12f, 1.44f, 1.06f, 0.36f, roof, Mul(roof, 0.82f), true);
            m.Box(-0.5f, 1.3f, -0.12f, 0.22f, 0.26f, 0.2f, wallDk, RoofSlate);                 // dormer chimney
            m.Cyl(0.3f, 1.38f, -0.3f, 0.06f, 0.055f, 0.22f, 6, SteelDk, SteelDk);
            // training yard: sandbag wall, pull-up bars, crates, flag
            Sandbags(m, 0.56f, 0.1f, 0.56f, 0.62f, 0.2f, 4, true, Hex(0xB5A27A), Hex(0x8E7C58));
            Sandbags(m, 0.56f, 0.2f, 0.56f, 0.5f, 0.2f, 3, true, Hex(0xBFAE88), Hex(0x95845F));
            m.Box(0.72f, 0.08f, 0.16f, 0.045f, 0.045f, 0.8f, SteelDk, SteelDk);
            m.Box(0.72f, 0.08f, 0.42f, 0.045f, 0.045f, 0.8f, SteelDk, SteelDk);
            m.Box(0.72f, 0.84f, 0.29f, 0.05f, 0.32f, 0.05f, Steel, Steel);
            Crate(m, -0.78f, 0.08f, 0.5f, 0.24f, Olive, OliveDk, 0.2f); Crate(m, -0.76f, 0.08f, 0.72f, 0.22f, Amber, Gold);
            DrumBarrel(m, -0.8f, 0.08f, 0.24f, Olive, OliveDk);
            Flag(m, -0.82f, 0.08f, -0.42f, 1.5f, OliveLt);
            Beacon(m, 0.66f, 1.1f, -0.42f, OliveLt, 0.3f);
        }

        static void BClinic(MeshBuilder m)
        {
            Color wall = White, wallDk = Bone, red = Red, redDk = RedDk, glass = Hex(0xC7E2EA);
            Slab(m, 0.08f, 0.92f, Concrete);
            // main clinic block
            m.Box(-0.14f, 0.08f, -0.12f, 1.26f, 0.92f, 0.72f, wall, wall);
            m.Box(-0.14f, 0.08f, -0.12f, 1.31f, 0.97f, 0.12f, red, Mul(red, 1.1f), redDk);
            m.Box(-0.14f, 0.74f, -0.12f, 1.31f, 0.97f, 0.08f, redDk, red);
            m.Box(-0.14f, 0.8f, -0.12f, 1.18f, 0.84f, 0.05f, SteelDk, Steel);
            // windows with sills + glass tint
            WinGrid(m, -0.14f, 0.34f, 0.96f, 4, 1, 0.32f, 0f, 0.2f, 0.2f, glass, wallDk);
            WinRow(m, -0.34f, 0f, 1, 0.32f, 0.345f, 0.04f, 0.2f, red);
            // entrance canopy with red cross sign on top
            m.Box(-0.14f, 0.08f, 0.36f, 0.26f, 0.06f, 0.36f, DoorDark(), DoorDark());
            m.Box(-0.14f, 0.46f, 0.56f, 0.64f, 0.38f, 0.055f, red, Mul(red, 1.12f), redDk);
            m.Box(-0.38f, 0.08f, 0.72f, 0.05f, 0.05f, 0.38f, SteelDk, SteelDk); m.Box(0.1f, 0.08f, 0.72f, 0.05f, 0.05f, 0.38f, SteelDk, SteelDk);
            m.Box(-0.14f, 0.515f, 0.66f, 0.26f, 0.07f, 0.1f, White, White);                     // sign plate
            m.Box(-0.14f, 0.53f, 0.695f, 0.05f, 0.03f, 0.07f, red, red); m.Box(-0.14f, 0.55f, 0.695f, 0.13f, 0.03f, 0.03f, red, red);
            Steps(m, -0.14f, 0.08f, 0.78f, 0.56f, 0.22f, 0.08f, 2, ConcreteDk);
            // big roof red cross (reads at isometric distance)
            m.Box(-0.14f, 0.86f, -0.2f, 0.16f, 0.62f, 0.05f, red, red);
            m.Box(-0.14f, 0.86f, -0.2f, 0.62f, 0.16f, 0.05f, red, red);
            m.Box(-0.14f, 0.88f, -0.2f, 0.1f, 0.46f, 0.03f, Mul(red, 1.12f), Mul(red, 1.12f));
            // ambulance bay on right: open carport with red awning + parked ambulance
            m.Box(0.64f, 0.08f, 0.42f, 0.5f, 0.56f, 0.06f, ConcreteDk, Concrete);
            for (int i = 0; i < 4; i++) m.Box((i & 1) == 0 ? 0.42f : 0.86f, 0.14f, (i & 2) == 0 ? 0.2f : 0.66f, 0.05f, 0.05f, 0.5f, SteelDk, SteelDk);
            m.Box(0.64f, 0.64f, 0.43f, 0.56f, 0.62f, 0.06f, red, Mul(red, 1.1f), redDk);
            Ambulance(m, 0.64f, 0.14f, 0.44f, -1.3f, 0.72f);
            // oxygen cylinders + medical crates
            m.Cyl(-0.8f, 0.08f, 0.5f, 0.06f, 0.06f, 0.28f, 8, White, Cyan); m.Cyl(-0.68f, 0.08f, 0.56f, 0.06f, 0.06f, 0.28f, 8, White, Cyan);
            Crate(m, -0.6f, 0.08f, 0.72f, 0.2f, White, Red); Crate(m, 0.26f, 0.08f, 0.78f, 0.2f, White, Red, 0.3f);
            Beacon(m, -0.76f, 0.08f, -0.7f, Red, 0.42f);
        }

        static void BComms(MeshBuilder m)
        {
            Color acc = Blue, accDk = BlueDk, wall = WallCool, wallDk = Hex(0x8E938C);
            Slab(m, 0.08f, 0.92f, ConcreteDk);
            // equipment building (south-west)
            m.Box(-0.28f, 0.08f, 0.32f, 0.92f, 0.66f, 0.58f, wall, wall);
            m.Box(-0.28f, 0.08f, 0.32f, 0.96f, 0.7f, 0.12f, accDk, acc, accDk);
            m.Box(-0.28f, 0.6f, 0.32f, 0.96f, 0.7f, 0.07f, accDk, acc, accDk);
            m.Box(-0.28f, 0.66f, 0.32f, 0.82f, 0.58f, 0.05f, SteelDk, Steel);
            WinGrid(m, -0.28f, 0.65f, 0.6f, 3, 1, 0.3f, 0f, 0.16f, 0.16f, GlassBlue, accDk);
            m.Box(-0.5f, 0.2f, 0.66f, 0.2f, 0.05f, 0.3f, DoorDark(), DoorDark());
            WinRowV(m, 0.185f, 0.16f, 0.22f, 2, 0.32f, 0.12f, 0.14f, Window);
            // roof equipment: AC, small dish, vents
            m.Box(0.1f, 0.71f, 0.4f, 0.22f, 0.2f, 0.14f, Steel, SteelDk);
            Dish(m, -0.5f, 0.74f, 0.2f, 0.16f, White, Bone);
            m.Cyl(-0.22f, 0.71f, 0.5f, 0.08f, 0.07f, 0.16f, 6, SteelDk, SteelDk);
            // tall lattice mast at north-east with cross-arms, dishes, whips, beacon
            Lattice(m, 0.34f, 0.08f, -0.22f, 0.34f, 0.09f, 2.2f, 6, SteelDk, acc);
            m.Box(0.34f, 2.0f, -0.22f, 1.0f, 0.06f, 0.06f, Steel, Steel);
            m.Box(0.34f, 2.16f, -0.22f, 0.66f, 0.05f, 0.05f, Steel, Steel);
            m.Drum(0.34f, 1.42f, -0.34f, 0.34f, 1.42f, 0.02f, 0.2f, 10, White, Bone);           // drum antenna
            m.Drum(0.06f, 1.76f, -0.22f, 0.62f, 1.76f, -0.22f, 0.16f, 10, White, Bone);
            for (int i = 0; i < 3; i++) m.Cyl(-0.1f + i * 0.44f, 2.22f, -0.22f, 0.018f, 0.01f, 0.42f, 4, SteelDk, SteelDk);
            Dish(m, 0.34f, 2.2f, -0.64f, 0.14f, White, Bone);
            // guy wires + ground anchors
            m.Limb(0.34f, 1.3f, -0.22f, -0.74f, 0.1f, -0.64f, 0.012f, 0.012f, 4, SteelDk);
            m.Limb(0.34f, 1.3f, -0.22f, 0.8f, 0.1f, -0.78f, 0.012f, 0.012f, 4, SteelDk);
            m.Box(0.8f, 0.08f, -0.78f, 0.1f, 0.1f, 0.08f, ConcreteDk, Concrete);
            // cabinets + cable conduits
            m.Box(-0.7f, 0.08f, -0.36f, 0.3f, 0.26f, 0.46f, Steel, acc);
            m.Box(-0.7f, 0.2f, -0.225f, 0.24f, 0.03f, 0.08f, accDk, accDk);
            m.Box(-0.36f, 0.08f, -0.34f, 0.26f, 0.24f, 0.36f, SteelDk, Steel);
            m.Limb(-0.7f, 0.12f, -0.22f, -0.28f, 0.12f, 0.06f, 0.04f, 0.04f, 5, SteelDk);
            Beacon(m, 0.34f, 2.32f, -0.22f, acc, 0.26f);
            Beacon(m, 0.8f, 0.08f, 0.7f, acc, 0.36f);
        }

        static void BNatcap(MeshBuilder m)
        {
            Color wall = WallWarm, stone = Hex(0xCBC3AE), stoneDk = Hex(0xA59C86), band = Teal, bandDk = TealDk, bandLt = TealLt, gold = Gold, goldDk = AmberDk, goldLt = Hex(0xF2D27A);
            // grand podium
            Slab(m, 0.1f, 0.95f, Concrete);
            m.Box(0f, 0.1f, 0f, 1.78f, 1.52f, 0.14f, stoneDk, stone);
            Steps(m, 0f, 0.1f, 0.96f, 1.1f, 0.34f, 0.16f, 3, stone);
            // flanking wings with tall windows + teal parapets
            for (int side = 0; side < 2; side++)
            {
                float wx = side == 0 ? -0.62f : 0.62f;
                m.Box(wx, 0.24f, -0.04f, 0.44f, 0.86f, 0.78f, wall, wall);
                m.Box(wx, 0.24f, -0.04f, 0.48f, 0.9f, 0.1f, bandDk, band);
                m.Box(wx, 0.96f, -0.04f, 0.48f, 0.9f, 0.08f, band, bandLt);
                WinGrid(m, wx, 0.4f, 0.24f, 2, 2, 0.44f, 0.3f, 0.12f, 0.2f, GlassBlue, bandDk);
                m.Box(wx, 0.24f, 0.4f, 0.16f, 0.05f, 0.26f, DoorDark(), DoorDark());
                m.Box(wx, 1.04f, -0.04f, 0.4f, 0.82f, 0.06f, stoneDk, stone);
                // small roof dishes on wings
                Dish(m, wx + (side == 0 ? -0.04f : 0.06f), 1.04f, -0.2f, 0.15f, White, Bone);
            }
            // portico columns + entablature + pediment
            for (int i = 0; i < 5; i++)
            {
                float cu = -0.2f + i * 0.1f;
                m.Box(cu, 0.24f, 0.66f, 0.045f, 0.045f, 0.46f, stone, stone);
            }
            m.Box(0f, 0.7f, 0.66f, 0.5f, 0.1f, 0.06f, stone, stoneDk);
            m.Gable(0f, 0.76f, 0.66f, 0.52f, 0.14f, 0.14f, gold, goldDk, true);
            // central tower: tier 1
            m.Box(0f, 0.24f, -0.16f, 0.56f, 0.62f, 1.6f, wall, wall);
            for (int i = 0; i < 4; i++) m.Box(0f, 0.3f + i * 0.4f, 0.155f, 0.6f, 0.05f, 0.07f, band, bandLt);
            for (int i = 0; i < 3; i++) m.Box(-0.2f, 0.4f, 0.16f, 0.075f, 0.06f, 1.4f, bandDk, band);   // pilasters
            m.Box(0.2f, 0.4f, 0.16f, 0.075f, 0.06f, 1.4f, bandDk, band);
            WinRow(m, -0.1f, 0.1f, 3, 0.52f, 0.165f, 0.05f, 0.9f, Window);
            WinRowV(m, 0.285f, -0.36f, 0.12f, 4, 0.56f, 0.08f, 0.9f, GlassBlue);
            WinRowV(m, -0.285f, -0.36f, 0.12f, 4, 0.56f, 0.08f, 0.9f, GlassBlue);
            // tier 2 with balcony
            m.Box(0f, 1.84f, -0.16f, 0.74f, 0.7f, 0.08f, bandDk, band);
            m.Box(0f, 1.9f, -0.16f, 0.46f, 0.52f, 0.5f, wall, wall);
            m.Box(0f, 1.9f, -0.16f, 0.5f, 0.56f, 0.08f, band, bandLt);
            WinGrid(m, 0f, 0.11f, 0.28f, 3, 1, 2.08f, 0f, 0.085f, 0.18f, Window, bandDk);
            m.Box(0f, 2.4f, -0.16f, 0.54f, 0.6f, 0.07f, bandDk, band);
            // tier 3 + gold dome + spire + finial + flag
            m.Box(0f, 2.47f, -0.16f, 0.34f, 0.4f, 0.32f, wall, wall);
            m.Box(0f, 2.47f, -0.16f, 0.38f, 0.44f, 0.07f, band, bandLt);
            WinGrid(m, 0f, 0.05f, 0.18f, 3, 1, 2.6f, 0f, 0.06f, 0.14f, Window, bandDk);
            m.Cyl(0f, 2.79f, -0.16f, 0.34f, 0.26f, 0.1f, 12, gold, goldLt);
            m.Cyl(0f, 2.89f, -0.16f, 0.26f, 0.1f, 0.2f, 12, gold, goldLt);
            m.Cyl(0f, 3.09f, -0.16f, 0.04f, 0.022f, 0.2f, 6, goldDk, gold);
            m.Box(0.1f, 3.18f, -0.16f, 0.2f, 0.03f, 0.12f, Teal, TealLt);
            m.Box(-0.16f, 3.12f, -0.16f, 0.07f, 0.07f, 0.07f, goldLt, goldLt);
            // plaza: flags, planters, lamps, crates, beacon
            Flag(m, -0.82f, 0.24f, 0.72f, 1.3f, Teal);
            Flag(m, 0.82f, 0.24f, 0.72f, 1.3f, Gold);
            Planter(m, -0.52f, 0.24f, 0.56f, 0.3f, 0.18f, stoneDk, Green);
            Planter(m, 0.52f, 0.24f, 0.56f, 0.3f, 0.18f, stoneDk, Green);
            LampPost(m, -0.36f, 0.24f, 0.22f, 0.66f);
            LampPost(m, 0.36f, 0.24f, 0.22f, 0.66f);
            Beacon(m, 0.84f, 0.24f, -0.7f, Amber, 0.36f);
        }

        static void LampPost(MeshBuilder m, float u, float y, float v, float h)
        {
            m.Cyl(u, y, v, 0.05f, 0.032f, h, 5, SteelDk, SteelDk);
            m.Box(u + 0.07f, y + h - 0.04f, v, 0.18f, 0.05f, 0.045f, SteelDk, SteelDk);
            m.Box(u + 0.14f, y + h - 0.09f, v, 0.09f, 0.09f, 0.05f, Window, Window);
        }

        /// <summary>Low-poly ambulance van (white body, red stripe, blue light bar), yawRot rotates the nose direction.</summary>
        static void Ambulance(MeshBuilder m, float u, float y, float v, float yaw, float s)
        {
            m.BoxR(u, y + 0.1f * s, v, 0.34f * s, 0.82f * s, 0.34f * s, yaw, White, White, Bone);
            m.BoxR(u, y + 0.44f * s, v - 0.08f * s, 0.3f * s, 0.5f * s, 0.08f * s, yaw, Red, Red, RedDk);
            m.BoxR(u, y + 0.2f * s, v + 0.17f * s, 0.3f * s, 0.24f * s, 0.2f * s, yaw, GlassBlue, GlassBlue, GlassBlue);
            m.BoxR(u, y + 0.46f * s, v - 0.08f * s, 0.1f * s, 0.06f * s, 0.06f * s, yaw, Blue, Blue, BlueDk);
            // wheels
            float c = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
            for (int i = 0; i < 4; i++)
            {
                float lu = ((i & 1) == 0 ? -0.17f : 0.17f) * s, lv = ((i & 2) == 0 ? 0.24f : -0.24f) * s;
                m.Drum(u + lu * c - lv * sn - 0.035f * s, y + 0.09f * s, v + lu * sn + lv * c, u + lu * c - lv * sn + 0.035f * s, y + 0.09f * s, v + lu * sn + lv * c, 0.09f * s, 8, Tyre, SteelDk);
            }
        }

        // ================================================================ CONSTRUCTION SCAFFOLD + RUBBLE (state 1 / 2)
        /// <summary>bld_site: low concrete base + timber/steel scaffold frame growing with progress (0..1).</summary>
        public static void AddScaffold(MeshBuilder m, float progress)
        {
            if (progress < 0f) progress = 0f; else if (progress > 1f) progress = 1f;
            Slab(m, 0.12f, 0.84f, Concrete);
            m.Box(0f, 0.12f, 0f, 1.46f, 1.46f, 0.06f, ConcreteDk, Concrete);
            Color frame = Hex(0xC9A05A), frameDk = Hex(0x9A7740), net = Hex(0xE08A3C), shell = Hex(0x9B9A90), shellLt = Hex(0xAFAEA2);
            float h = 0.4f + 1.05f * progress;
            // rising inner walls (grey block shell with window slots)
            if (progress > 0.06f)
            {
                float wh = 0.12f + 0.92f * progress;
                m.Box(0f, 0.18f, 0f, 1.04f, 1.04f, wh, shell, shellLt);
                if (progress > 0.3f)
                {
                    m.Box(0f, 0.3f, 0.525f, 0.3f, 0.03f, Mathf.Min(0.3f, wh * 0.4f), DoorDark(), DoorDark());
                    WinRow(m, -0.34f, 0.45f, 2, 0.36f, 0.525f, 0.16f, 0.14f, GlassDark);
                }
            }
            // corner posts + beams + planks
            float[] pu = { -0.68f, 0.68f, -0.68f, 0.68f }, pv = { -0.68f, -0.68f, 0.68f, 0.68f };
            for (int i = 0; i < 4; i++) m.Box(pu[i], 0.18f, pv[i], 0.09f, 0.09f, h, frame, frameDk);
            m.Box(0f, 0.18f + h - 0.05f, -0.68f, 1.45f, 0.08f, 0.08f, frameDk, frame);
            m.Box(0f, 0.18f + h - 0.05f, 0.68f, 1.45f, 0.08f, 0.08f, frameDk, frame);
            m.Box(-0.68f, 0.18f + h - 0.05f, 0f, 0.08f, 1.45f, 0.08f, frameDk, frame);
            m.Box(0.68f, 0.18f + h - 0.05f, 0f, 0.08f, 1.45f, 0.08f, frameDk, frame);
            // mid-level plank deck + braces
            float midY = 0.18f + h * 0.52f;
            m.Box(0f, midY, 0.68f, 1.4f, 0.2f, 0.05f, Wood, WoodDk);
            m.Box(-0.68f, midY, 0f, 0.2f, 1.4f, 0.05f, Wood, WoodDk);
            m.Box(0.68f, midY, 0f, 0.2f, 1.4f, 0.05f, Wood, WoodDk);
            m.Limb(-0.68f, 0.2f, 0.68f, 0.68f, 0.2f + h - 0.08f, 0.68f, 0.03f, 0.03f, 4, frameDk);
            m.Limb(0.68f, 0.2f, 0.68f, -0.68f, 0.2f + h - 0.08f, 0.68f, 0.03f, 0.03f, 4, frameDk);
            m.Limb(0.68f, 0.2f, -0.68f, 0.68f, 0.2f + h - 0.08f, 0.68f, 0.03f, 0.03f, 4, frameDk);
            // safety net strip on the street side
            m.Box(0f, 0.5f, 0.73f, 1.3f, 0.025f, Mathf.Min(0.55f, h * 0.4f), net, net);
            for (int i = 0; i < 6; i++) m.Box(-0.6f + i * 0.24f, 0.5f, 0.745f, 0.03f, 0.02f, Mathf.Min(0.55f, h * 0.4f), Mul(net, 0.8f), Mul(net, 0.8f));
            // hoist arm + hook (appears once walls rise)
            if (progress > 0.2f)
            {
                m.Box(-0.68f, 0.18f + h, -0.68f, 0.07f, 0.07f, 0.45f, frameDk, frame);
                m.Limb(-0.68f, 0.18f + h + 0.42f, -0.68f, -0.12f, 0.18f + h + 0.5f, -0.4f, 0.045f, 0.035f, 4, frame);
                m.Limb(-0.14f, 0.18f + h + 0.5f, -0.42f, -0.14f, 0.18f + h + 0.14f, -0.42f, 0.016f, 0.016f, 4, SteelDk);
                m.Box(-0.14f, 0.18f + h + 0.05f, -0.42f, 0.12f, 0.12f, 0.1f, Amber, Gold);
            }
            // material stacks + mixer
            Crate(m, 0.82f, 0.18f, 0.7f, 0.3f, Amber, Gold, 0.15f);
            Crate(m, 0.82f, 0.18f, 0.38f, 0.26f, Wood, WoodDk, -0.2f);
            Crate(m, 0.82f, 0.43f, 0.7f, 0.24f, WoodDk, Wood, 0.4f);
            m.Box(-0.42f, 0.18f, 0.82f, 0.22f, 0.34f, 0.3f, Steel, ConcreteDk);
            m.Drum(-0.42f, 0.34f, 0.74f, -0.42f, 0.34f, 0.98f, 0.16f, 8, Orange, Amber);
        }

        /// <summary>Destroyed building: broken wall stubs + rubble pile + bent rebar + roof sheets (deterministic seed).</summary>
        public static void AddRubble(MeshBuilder m, int seed)
        {
            Slab(m, 0.08f, 0.86f, ConcreteDk);
            uint s = unchecked((uint)seed * 2654435761u + 1013904223u);
            Color[] cols = new Color[] { Concrete, ConcreteDk, Rock, RoofSlate, WoodDk, Hex(0x6E5E52) };
            m.Box(0f, 0.08f, 0f, 1.6f, 1.6f, 0.03f, Hex(0x5A5750), Hex(0x66635B));      // scorched pad
            // broken wall stubs (L-shapes, jagged)
            m.Box(-0.52f, 0.08f, -0.6f, 0.72f, 0.14f, 0.62f, ConcreteDk, Concrete);
            m.Box(-0.84f, 0.08f, -0.34f, 0.14f, 0.56f, 0.44f, Concrete, ConcreteDk);
            m.Box(-0.2f, 0.08f, -0.6f, 0.18f, 0.14f, 0.34f, Rock, ConcreteDk);
            m.Box(0.58f, 0.08f, 0.36f, 0.44f, 0.14f, 0.5f, ConcreteDk, Concrete);
            m.Box(0.74f, 0.08f, 0.06f, 0.14f, 0.54f, 0.3f, Concrete, ConcreteDk);
            m.Box(0.3f, 0.08f, 0.36f, 0.22f, 0.14f, 0.26f, Rock, Rock);
            // slabs & roof sheets
            m.Box(-0.26f, 0.1f, 0.12f, 0.62f, 0.44f, 0.14f, ConcreteDk, Concrete);
            m.BoxR(0.18f, 0.2f, -0.16f, 0.58f, 0.36f, 0.05f, 0.4f, RoofSlate, Mul(RoofSlate, 1.15f), RoofSlate);
            m.BoxR(-0.56f, 0.24f, 0.42f, 0.4f, 0.26f, 0.04f, -0.5f, WoodDk, Wood, WoodDk);
            m.Box(0.42f, 0.08f, -0.56f, 0.36f, 0.3f, 0.36f, ConcreteDk, Rock);
            for (int i = 0; i < 12; i++)
            {
                s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                float u = -0.62f + ((s & 255) / 255f) * 1.24f;
                s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                float v = -0.62f + ((s & 255) / 255f) * 1.24f;
                s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                float sz = 0.14f + ((s & 127) / 127f) * 0.24f;
                float sh = 0.07f + ((s >> 8) & 63) / 63f * 0.17f;
                m.BoxR(u, 0.1f, v, sz, sz * 0.8f, sh, ((s >> 16) & 255) * 0.024f, cols[i % cols.Length], Mul(cols[i % cols.Length], 1.1f), cols[i % cols.Length]);
            }
            // bent rebar + broken pipe + smoke-dark beams
            m.Limb(-0.5f, 0.3f, -0.5f, -0.42f, 0.78f, -0.46f, 0.022f, 0.014f, 4, SteelDk);
            m.Limb(-0.42f, 0.78f, -0.46f, -0.3f, 0.85f, -0.5f, 0.014f, 0.012f, 4, SteelDk);
            m.Limb(-0.12f, 0.4f, 0.2f, 0.08f, 0.62f, 0.34f, 0.03f, 0.025f, 5, SteelDk);
            m.Limb(0.56f, 0.3f, 0.44f, 0.66f, 0.66f, 0.5f, 0.018f, 0.012f, 4, SteelDk);
            m.Cyl(0.1f, 0.08f, 0.34f, 0.07f, 0.055f, 0.24f, 6, SteelDk, SteelDk);
            m.Box(0.3f, 0.3f, -0.3f, 0.16f, 0.16f, 0.1f, Hex(0x2A2622), Hex(0x2A2622));   // scorched chunk
        }
    }
}

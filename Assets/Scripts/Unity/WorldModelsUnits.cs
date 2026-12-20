using System;
using System.Collections.Generic;
using UnityEngine;

namespace RecoveryTide.Unity
{
    // ================================================================ UNITS (Recovery Task Force; nose = +v) + RAIDERS (Vorland Directorate)
    public static partial class WorldModels
    {
        public static Mesh BuildUnitMesh(string kind, bool lod)
        {
            MeshBuilder m = NewLocal();
            AddUnit(m, kind, lod);
            return m.ToMesh("unit_" + (kind ?? "eng") + (lod ? "_lod" : ""));
        }

        public static void AddUnit(MeshBuilder m, string kind, bool lod)
        {
            if (lod) { UnitProxy(m, kind); return; }
            switch (kind)
            {
                case "eng": UEng(m); break;
                case "sec": USec(m); break;
                case "med": UMed(m); break;
                case "trk": UTruck(m); break;
                case "apc": UAPC(m); break;
                case "ifv": UIfv(m); break;
                case "rig": URig(m); break;
                case "drone": UDrone(m); break;
                case "hel": UHel(m); break;
                default: UEng(m); break;
            }
        }

        static void UnitProxy(MeshBuilder m, string kind)
        {
            Color c = Olive, accent = Teal; bool vehicle = false;
            switch (kind)
            {
                case "eng": c = Orange; accent = Khaki; break;
                case "sec": c = Olive; accent = Khaki; break;
                case "med": c = White; accent = Red; break;
                case "trk": c = Trunk; accent = Khaki; vehicle = true; break;
                case "apc": c = Olive; accent = OliveDk; vehicle = true; break;
                case "ifv": c = OliveDk; accent = Teal; vehicle = true; break;
                case "rig": c = Orange; accent = Hex(0xD9955A); vehicle = true; break;
                case "drone": c = TealLt; accent = White; break;
                case "hel": c = Olive; accent = Teal; vehicle = true; break;
            }
            if (kind == "drone" || kind == "hel")
            {
                m.Box(0f, 0.5f, 0f, 0.5f, 0.5f, 0.16f, c, accent);
                m.Box(0f, 0.5f, 0f, 0.16f, 0.95f, 0.06f, SteelDk, SteelDk);
                m.Cyl(0f, 0.4f, 0f, 0.34f, 0.3f, 0.06f, 8, Steel, Steel);
            }
            else if (vehicle)
            {
                m.Box(0f, 0.08f, 0f, 0.42f, 0.8f, 0.26f, c, Mul(c, 1.12f));
                m.Box(0f, 0.34f, 0.12f, 0.34f, 0.36f, 0.14f, accent, accent);
            }
            else
            {
                m.Cyl(0f, 0f, 0f, 0.34f, 0.34f, 0.05f, 10, accent, accent);
                m.Box(0f, 0.05f, 0f, 0.34f, 0.3f, 0.36f, c, accent);
            }
        }

        // ---- shared figure + weapons (much richer than the R7 block-figure: legs, boots, arms, vest, helmet, rifle)
        static void Soldier(MeshBuilder m, float u, float v, float y0, float s, Color legs, Color torso, Color vest, Color helmet, bool pack, Color packCol, bool rifle)
        {
            float hs = 0.5f * s;
            // boots + legs
            m.Box(u - 0.05f * s, y0, v, 0.07f * s, 0.11f * s, 0.05f * s, Trunk, Trunk);
            m.Box(u + 0.05f * s, y0, v, 0.07f * s, 0.11f * s, 0.05f * s, Trunk, Trunk);
            m.Box(u - 0.05f * s, y0 + 0.05f * s, v, 0.065f * s, 0.085f * s, 0.1f * s, legs, legs);
            m.Box(u + 0.05f * s, y0 + 0.05f * s, v, 0.065f * s, 0.085f * s, 0.1f * s, legs, legs);
            // torso + vest + belt
            m.Box(u, y0 + 0.14f * s, v, 0.18f * s, 0.115f * s, 0.16f * s, torso, torso);
            m.Box(u, y0 + 0.165f * s, v + 0.012f * s, 0.2f * s, 0.125f * s, 0.09f * s, vest, Mul(vest, 1.1f));
            m.Box(u, y0 + 0.15f * s, v + 0.015f * s, 0.19f * s, 0.125f * s, 0.025f * s, SteelDk, SteelDk);
            // arms
            m.Box(u - 0.115f * s, y0 + 0.15f * s, v + 0.02f * s, 0.045f * s, 0.075f * s, 0.135f * s, torso, torso);
            m.Box(u + 0.115f * s, y0 + 0.15f * s, v + 0.02f * s, 0.045f * s, 0.075f * s, 0.135f * s, torso, torso);
            // head + helmet with brim
            m.Box(u, y0 + 0.3f * s, v, 0.095f * s, 0.095f * s, 0.085f * s, hs > 0f ? Hex(0xC9A07E) : Hex(0xC9A07E), Hex(0xC9A07E));
            m.Box(u, y0 + 0.355f * s, v, 0.135f * s, 0.135f * s, 0.07f * s, helmet, Mul(helmet, 1.12f));
            m.Box(u, y0 + 0.35f * s, v + 0.062f * s, 0.15f * s, 0.045f * s, 0.02f * s, Mul(helmet, 0.85f), Mul(helmet, 0.85f));
            if (pack) m.Box(u, y0 + 0.15f * s, v - 0.095f * s, 0.135f * s, 0.07f * s, 0.15f * s, packCol, Mul(packCol, 1.15f));
            if (rifle)
            {
                m.Box(u + 0.07f * s, y0 + 0.2f * s, v + 0.1f * s, 0.03f * s, 0.28f * s, 0.035f * s, Hex(0x26292D), Hex(0x26292D));
                m.Box(u + 0.07f * s, y0 + 0.2f * s, v - 0.02f * s, 0.035f * s, 0.08f * s, 0.06f * s, WoodDk, WoodDk);
            }
        }

        static void MiniCrate(MeshBuilder m, float u, float y, float v, float s, Color body, Color trim, float yaw)
        {
            m.BoxR(u, y, v, s, s * 0.86f, s * 0.8f, yaw, body, Mul(body, 1.12f), Mul(body, 0.85f));
            m.BoxR(u, y + s * 0.32f, v, s + 0.02f, s * 0.86f + 0.02f, s * 0.09f, yaw, trim, trim, trim);
        }

        static void TrafficCone(MeshBuilder m, float u, float y, float v)
        {
            m.Box(u, y, v, 0.15f, 0.15f, 0.025f, Hex(0x35393E), Hex(0x35393E));
            m.Cone(u, y + 0.025f, v, 0.062f, 0.19f, 6, Orange);
            m.Cyl(u, y + 0.1f, v, 0.042f, 0.034f, 0.035f, 6, White, White);
        }

        static void UEng(MeshBuilder m)
        {
            Color legs = Hex(0x5A5F52), torso = Khaki, vest = Orange, helm = Orange, pack = Hex(0x9A6A3A);
            Soldier(m, -0.16f, 0.02f, 0f, 0.92f, legs, torso, vest, helm, true, pack, false);
            Soldier(m, 0.14f, -0.04f, 0f, 0.9f, legs, torso, vest, helm, true, pack, false);
            Soldier(m, -0.02f, 0.2f, 0f, 0.86f, legs, torso, vest, helm, false, pack, false);
            // engineer tools: shovel, toolbox, ammo crate, cone
            m.Box(-0.02f, 0.06f, -0.18f, 0.24f, 0.15f, 0.14f, Orange, Amber);
            m.Box(-0.02f, 0.2f, -0.18f, 0.2f, 0.04f, 0.03f, SteelDk, SteelDk);
            m.Limb(-0.19f, 0.06f, 0.16f, -0.26f, 0.4f, 0.4f, 0.022f, 0.022f, 4, WoodDk);
            m.BoxR(-0.265f, 0.36f, 0.42f, 0.11f, 0.1f, 0.015f, 0.5f, SteelDk, Steel, SteelDk);
            MiniCrate(m, 0.24f, 0f, 0.12f, 0.17f, Olive, OliveDk, 0.2f);
            TrafficCone(m, 0.28f, 0f, -0.14f);
        }

        static void USec(MeshBuilder m)
        {
            Color legs = Hex(0x4F5440), torso = Olive, vest = OliveLt, helm = Khaki, pack = Hex(0x6E6A4A);
            Soldier(m, -0.15f, 0.04f, 0f, 0.95f, legs, torso, vest, helm, true, pack, true);
            Soldier(m, 0.14f, 0.02f, 0f, 0.95f, legs, torso, vest, helm, true, pack, true);
            Soldier(m, 0f, -0.16f, 0f, 0.93f, legs, torso, vest, helm, false, pack, true);
            // squad leader with radio
            Soldier(m, 0.02f, 0.2f, 0f, 0.9f, legs, torso, vest, helm, true, pack, true);
            m.Cyl(0.1f, 0.36f, 0.05f, 0.012f, 0.008f, 0.28f, 4, SteelDk, SteelDk);
            // sandbag mini-nest + pennant
            Sandbags(m, -0.02f, 0f, -0.24f, 0.36f, 0.14f, 3, true, Hex(0xB5A27A), Hex(0x8E7C58));
            m.Cyl(-0.26f, 0f, 0.16f, 0.022f, 0.016f, 0.5f, 5, SteelDk, SteelDk);
            m.Box(-0.16f, 0.4f, 0.16f, 0.2f, 0.02f, 0.12f, Teal, TealLt);
            MiniCrate(m, 0.26f, 0f, -0.18f, 0.18f, Olive, OliveDk, 0.25f);
        }

        static void UMed(MeshBuilder m)
        {
            Color legs = Hex(0x6A6E62), torso = White, vest = Red, helm = White, pack = Hex(0xD0CCC0);
            Soldier(m, -0.16f, -0.04f, 0f, 0.9f, legs, torso, vest, helm, true, pack, false);
            Soldier(m, 0.16f, -0.04f, 0f, 0.9f, legs, torso, vest, helm, true, pack, false);
            // stretcher between the two medics (poles + white sheet + red cross)
            m.Limb(-0.22f, 0.16f, -0.2f, -0.22f, 0.16f, 0.26f, 0.022f, 0.022f, 4, SteelDk);
            m.Limb(0.22f, 0.16f, -0.2f, 0.22f, 0.16f, 0.26f, 0.022f, 0.022f, 4, SteelDk);
            m.Box(0f, 0.17f, 0.03f, 0.42f, 0.46f, 0.035f, White, White);
            m.Box(0f, 0.205f, 0.03f, 0.07f, 0.2f, 0.012f, Red, Red);
            m.Box(0f, 0.205f, 0.03f, 0.2f, 0.07f, 0.012f, Red, Red);
            // medic flag (white with red cross)
            m.Cyl(0.28f, 0f, -0.22f, 0.022f, 0.016f, 0.56f, 5, SteelDk, SteelDk);
            m.Box(0.36f, 0.4f, -0.22f, 0.18f, 0.02f, 0.14f, White, White);
            m.Box(0.36f, 0.43f, -0.208f, 0.035f, 0.015f, 0.08f, Red, Red);
            m.Box(0.36f, 0.455f, -0.208f, 0.08f, 0.015f, 0.035f, Red, Red);
            MiniCrate(m, -0.24f, 0f, 0.12f, 0.17f, White, Red, 0.2f);
        }

        static void UTruck(MeshBuilder m)
        {
            Color body = Olive, bodyDk = OliveDk, bodyLt = OliveLt, glass = GlassBlue;
            // chassis rails
            m.Box(0f, 0.1f, 0f, 0.34f, 0.86f, 0.08f, SteelDk, SteelDk);
            // cab (front +v) with sloped windscreen
            m.Box(0f, 0.16f, 0.26f, 0.4f, 0.32f, 0.28f, body, bodyLt, bodyDk);
            m.Box(0f, 0.4f, 0.2f, 0.38f, 0.2f, 0.05f, bodyDk, body);
            m.Box(0f, 0.28f, 0.425f, 0.32f, 0.03f, 0.14f, glass, glass);
            m.Box(-0.21f, 0.3f, 0.28f, 0.025f, 0.16f, 0.12f, glass, glass); m.Box(0.21f, 0.3f, 0.28f, 0.025f, 0.16f, 0.12f, glass, glass);
            m.Box(0f, 0.14f, 0.43f, 0.42f, 0.05f, 0.08f, bodyDk, Steel);                  // bumper
            m.Box(-0.13f, 0.22f, 0.45f, 0.07f, 0.02f, 0.05f, Window, Window); m.Box(0.13f, 0.22f, 0.45f, 0.07f, 0.02f, 0.05f, Window, Window);
            m.Box(-0.23f, 0.34f, 0.4f, 0.05f, 0.03f, 0.07f, SteelDk, SteelDk); m.Box(0.23f, 0.34f, 0.4f, 0.05f, 0.03f, 0.07f, SteelDk, SteelDk);
            // cargo bed with side boards + covered load
            m.Box(0f, 0.18f, -0.22f, 0.42f, 0.54f, 0.06f, bodyDk, body);
            m.Box(-0.2f, 0.24f, -0.22f, 0.035f, 0.54f, 0.16f, body, bodyLt); m.Box(0.2f, 0.24f, -0.22f, 0.035f, 0.54f, 0.16f, body, bodyLt);
            m.Box(0f, 0.24f, -0.49f, 0.42f, 0.035f, 0.16f, body, bodyLt);
            m.BoxR(-0.08f, 0.24f, -0.32f, 0.26f, 0.28f, 0.2f, 0.12f, Amber, Gold, AmberDk);
            m.Box(0.1f, 0.24f, -0.12f, 0.22f, 0.24f, 0.17f, Sand, Bone);
            m.BoxR(-0.04f, 0.44f, -0.26f, 0.3f, 0.3f, 0.05f, 0.08f, TealDk, Teal, TealDk);
            // wheels + mudguards + exhaust
            WheelU(m, -0.215f, 0.1f, 0.27f, 0.1f, 0.065f, Tyre, SteelDk); WheelU(m, 0.215f, 0.1f, 0.27f, 0.1f, 0.065f, Tyre, SteelDk);
            WheelU(m, -0.215f, 0.1f, -0.24f, 0.1f, 0.065f, Tyre, SteelDk); WheelU(m, 0.215f, 0.1f, -0.24f, 0.1f, 0.065f, Tyre, SteelDk);
            WheelU(m, -0.215f, 0.1f, -0.4f, 0.1f, 0.065f, Tyre, SteelDk); WheelU(m, 0.215f, 0.1f, -0.4f, 0.1f, 0.065f, Tyre, SteelDk);
            m.Box(-0.23f, 0.2f, 0.27f, 0.04f, 0.22f, 0.03f, bodyDk, bodyDk); m.Box(0.23f, 0.2f, 0.27f, 0.04f, 0.22f, 0.03f, bodyDk, bodyDk);
            m.Cyl(0.18f, 0.24f, 0.1f, 0.03f, 0.03f, 0.24f, 6, SteelDk, SteelDk);
        }

        static void UAPC(MeshBuilder m)
        {
            Color body = Olive, bodyDk = OliveDk, bodyLt = OliveLt;
            // hull with sloped glacis and roof
            m.Box(0f, 0.14f, -0.02f, 0.44f, 0.78f, 0.24f, body, bodyLt, bodyDk);
            m.Box(0f, 0.16f, 0.4f, 0.4f, 0.16f, 0.16f, bodyDk, bodyLt);                     // nose wedge
            m.Slope(-0.22f, 0.22f, 0.3f, 0.46f, 0.42f, 0.32f, bodyLt, bodyDk);
            m.Box(0f, 0.38f, -0.06f, 0.4f, 0.62f, 0.08f, body, bodyLt);
            m.Box(0f, 0.46f, -0.06f, 0.24f, 0.26f, 0.09f, bodyDk, body);                    // cupola
            m.Box(-0.1f, 0.42f, 0.05f, 0.1f, 0.08f, 0.02f, GlassDark, GlassDark);
            m.Limb(0.06f, 0.55f, 0.02f, 0.06f, 0.62f, 0.36f, 0.022f, 0.018f, 4, SteelDk);   // MG
            m.Cyl(0.18f, 0.4f, -0.32f, 0.012f, 0.008f, 0.42f, 4, SteelDk, SteelDk);         // antenna
            // side slat armour + hatches + lights
            for (int i = 0; i < 4; i++) { m.Box(-0.235f, 0.2f, -0.3f + i * 0.16f, 0.03f, 0.12f, 0.18f, bodyDk, bodyDk); m.Box(0.235f, 0.2f, -0.3f + i * 0.16f, 0.03f, 0.12f, 0.18f, bodyDk, bodyDk); }
            m.Box(-0.16f, 0.24f, 0.47f, 0.08f, 0.02f, 0.055f, Window, Window); m.Box(0.16f, 0.24f, 0.47f, 0.08f, 0.02f, 0.055f, Window, Window);
            m.Box(0f, 0.16f, -0.42f, 0.34f, 0.03f, 0.2f, bodyDk, bodyDk);                   // rear ramp
            m.Box(0f, 0.06f, 0.45f, 0.42f, 0.05f, 0.07f, bodyDk, SteelDk);
            // 8 wheels
            float[] vz = { 0.26f, 0.08f, -0.1f, -0.3f };
            for (int i = 0; i < 4; i++)
            {
                WheelU(m, -0.22f, 0.1f, vz[i], 0.105f, 0.07f, Tyre, SteelDk);
                WheelU(m, 0.22f, 0.1f, vz[i], 0.105f, 0.07f, Tyre, SteelDk);
            }
        }

        static void UIfv(MeshBuilder m)
        {
            Color body = OliveDk, bodyDk = Hex(0x3E472A), bodyLt = Olive, teal = Teal;
            // tracks with road wheels + side skirts
            for (int s = -1; s <= 1; s += 2)
            {
                float u = s * 0.21f;
                m.Box(u, 0.03f, -0.04f, 0.12f, 0.82f, 0.2f, Hex(0x2E3236), Hex(0x3A3F44));
                for (int i = 0; i < 5; i++) m.Drum(u - 0.065f, 0.11f, -0.32f + i * 0.14f, u + 0.065f, 0.11f, -0.32f + i * 0.14f, 0.075f, 8, Hex(0x444B52), SteelDk);
                m.Box(s * 0.235f, 0.16f, -0.04f, 0.025f, 0.74f, 0.1f, bodyLt, bodyLt);
            }
            // hull (sloped front), turret + autocannon
            m.Box(0f, 0.14f, -0.02f, 0.36f, 0.72f, 0.2f, body, bodyLt, bodyDk);
            m.Slope(-0.18f, 0.18f, 0.3f, 0.42f, 0.34f, 0.2f, bodyLt, bodyDk);
            m.Box(0f, 0.34f, -0.04f, 0.28f, 0.32f, 0.1f, bodyLt, body);
            m.Cyl(0f, 0.44f, -0.06f, 0.13f, 0.1f, 0.08f, 8, body, bodyLt);
            m.Limb(0f, 0.47f, 0.02f, 0f, 0.52f, 0.52f, 0.035f, 0.028f, 6, SteelDk);       // autocannon barrel
            m.Box(0f, 0.47f, 0.08f, 0.08f, 0.14f, 0.07f, bodyDk, bodyDk);
            m.Box(0.08f, 0.5f, -0.06f, 0.07f, 0.09f, 0.04f, GlassDark, GlassDark);          // sight
            m.Cyl(-0.12f, 0.4f, -0.34f, 0.01f, 0.006f, 0.44f, 4, SteelDk, SteelDk);
            // stowage + lights + teal ID stripe
            m.Box(0.2f, 0.34f, -0.2f, 0.09f, 0.24f, 0.08f, bodyDk, body);
            m.Box(-0.2f, 0.24f, -0.02f, 0.03f, 0.4f, 0.05f, teal, teal);
            m.Box(0.2f, 0.24f, -0.02f, 0.03f, 0.4f, 0.05f, teal, teal);
            m.Box(-0.12f, 0.24f, 0.4f, 0.06f, 0.02f, 0.04f, Window, Window); m.Box(0.12f, 0.24f, 0.4f, 0.06f, 0.02f, 0.04f, Window, Window);
        }

        static void URig(MeshBuilder m)
        {
            Color body = Orange, bodyDk = OrangeDk, bodyLt = Amber, dark = SteelDk;
            // heavy chassis + orange cab (front +v)
            m.Box(0f, 0.14f, 0f, 0.4f, 0.94f, 0.1f, dark, Steel);
            m.Box(0f, 0.24f, 0.3f, 0.42f, 0.3f, 0.3f, body, bodyLt, bodyDk);
            m.Box(0f, 0.42f, 0.46f, 0.36f, 0.03f, 0.14f, GlassBlue, GlassBlue);
            m.Box(-0.215f, 0.34f, 0.32f, 0.025f, 0.18f, 0.13f, GlassBlue, GlassBlue); m.Box(0.215f, 0.34f, 0.32f, 0.025f, 0.18f, 0.13f, GlassBlue, GlassBlue);
            m.Box(0f, 0.54f, 0.26f, 0.38f, 0.14f, 0.045f, Amber, HazardY);                  // light bar
            m.Box(0f, 0.22f, 0.47f, 0.44f, 0.06f, 0.1f, dark, Steel);                       // bumper + winch fairlead
            m.Cyl(0f, 0.28f, 0.48f, 0.055f, 0.055f, 0.06f, 8, Steel, SteelDk);
            // rear recovery bed, crane, hook, hazard stripes
            m.Box(0f, 0.24f, -0.26f, 0.42f, 0.46f, 0.09f, bodyDk, body);
            for (int i = 0; i < 4; i++) m.Box(-0.15f + i * 0.1f, 0.33f, -0.06f, 0.05f, 0.03f, 0.04f, i % 2 == 0 ? HazardY : HazardK, i % 2 == 0 ? HazardY : HazardK);
            m.Box(0.0f, 0.33f, -0.36f, 0.16f, 0.16f, 0.2f, dark, bodyDk);
            m.Limb(0f, 0.5f, -0.4f, 0f, 0.86f, -0.12f, 0.045f, 0.035f, 5, body);
            m.Limb(0f, 0.86f, -0.12f, 0f, 0.5f, 0.02f, 0.016f, 0.016f, 4, dark);
            m.Box(0f, 0.42f, 0.02f, 0.1f, 0.1f, 0.09f, Amber, Gold);
            // crates + spare wheel
            m.Box(-0.08f, 0.33f, -0.18f, 0.2f, 0.22f, 0.16f, Amber, Gold); m.Box(-0.08f, 0.49f, -0.18f, 0.22f, 0.24f, 0.035f, bodyDk, bodyDk);
            m.Drum(0.14f, 0.3f, -0.4f, 0.14f, 0.3f, -0.48f, 0.11f, 8, Tyre, SteelDk);
            // 6 heavy wheels
            WheelU(m, -0.215f, 0.12f, 0.3f, 0.12f, 0.075f, Tyre, SteelDk); WheelU(m, 0.215f, 0.12f, 0.3f, 0.12f, 0.075f, Tyre, SteelDk);
            WheelU(m, -0.215f, 0.12f, -0.14f, 0.12f, 0.075f, Tyre, SteelDk); WheelU(m, 0.215f, 0.12f, -0.14f, 0.12f, 0.075f, Tyre, SteelDk);
            WheelU(m, -0.215f, 0.12f, -0.36f, 0.12f, 0.075f, Tyre, SteelDk); WheelU(m, 0.215f, 0.12f, -0.36f, 0.12f, 0.075f, Tyre, SteelDk);
            m.Cyl(0.19f, 0.36f, 0.14f, 0.03f, 0.03f, 0.26f, 6, dark, dark);
        }

        static void UDrone(MeshBuilder m)
        {
            Color body = Teal, bodyDk = TealDk, lt = TealLt, w = White;
            float y = 0.58f;
            // centre body + camera ball + skids
            m.Box(0f, y, 0f, 0.2f, 0.26f, 0.09f, body, lt);
            m.Box(0f, y + 0.09f, 0.02f, 0.12f, 0.14f, 0.03f, bodyDk, body);
            m.Cyl(0f, y - 0.07f, 0.09f, 0.045f, 0.04f, 0.07f, 8, SteelDk, Glass);
            m.Cyl(0f, y - 0.08f, 0.09f, 0.024f, 0.02f, 0.03f, 6, GlassBlue, GlassBlue);
            m.Box(-0.13f, 0f, 0f, 0.025f, 0.025f, y, bodyDk, bodyDk); m.Box(0.13f, 0f, 0f, 0.025f, 0.025f, y, bodyDk, bodyDk);
            m.Box(-0.13f, 0.02f, 0f, 0.03f, 0.36f, 0.025f, bodyDk, bodyDk); m.Box(0.13f, 0.02f, 0f, 0.03f, 0.36f, 0.025f, bodyDk, bodyDk);
            // 4 arms + rotors in X
            for (int i = 0; i < 4; i++)
            {
                float su = (i & 1) == 0 ? -1f : 1f, sv = (i & 2) == 0 ? -1f : 1f;
                float au = su * 0.24f, av = sv * 0.24f;
                m.Limb(su * 0.08f, y + 0.05f, sv * 0.08f, au, y + 0.07f, av, 0.022f, 0.018f, 4, bodyDk);
                m.Cyl(au, y + 0.04f, av, 0.04f, 0.035f, 0.07f, 6, SteelDk, SteelDk);
                m.Cyl(au, y + 0.11f, av, 0.025f, 0.02f, 0.03f, 6, lt, lt);
                // rotor disc: 4 thin blades
                for (int b = 0; b < 2; b++)
                {
                    float ang = b * 1.5708f + (i * 0.45f);
                    m.BoxR(au, y + 0.135f, av, 0.32f, 0.035f, 0.012f, ang, Steel, SteelDk, SteelDk);
                    m.BoxR(au, y + 0.135f, av, 0.035f, 0.32f, 0.012f, ang, Steel, SteelDk, SteelDk);
                }
            }
            // antenna + nav lights
            m.Cyl(0f, y + 0.1f, -0.1f, 0.01f, 0.006f, 0.22f, 4, SteelDk, SteelDk);
            m.Box(0.07f, y + 0.02f, -0.12f, 0.03f, 0.03f, 0.03f, Red, Red);
            m.Box(-0.07f, y + 0.02f, -0.12f, 0.03f, 0.03f, 0.03f, Green, Green);
        }

        static void UHel(MeshBuilder m)
        {
            Color body = Olive, bodyDk = OliveDk, bodyLt = OliveLt, teal = Teal, glass = GlassBlue;
            // cabin / fuselage (nose +v)
            m.Box(0f, 0.22f, 0.02f, 0.36f, 0.62f, 0.28f, body, bodyLt, bodyDk);
            m.Box(0f, 0.26f, 0.36f, 0.3f, 0.16f, 0.2f, bodyDk, body);
            m.Slope(-0.15f, 0.15f, 0.34f, 0.46f, 0.46f, 0.28f, glass, bodyDk);
            m.Box(-0.185f, 0.3f, 0.1f, 0.025f, 0.26f, 0.14f, glass, glass); m.Box(0.185f, 0.3f, 0.1f, 0.025f, 0.26f, 0.14f, glass, glass);
            m.Box(0f, 0.34f, 0.06f, 0.38f, 0.3f, 0.045f, teal, teal);                 // teal ID band
            m.Box(0f, 0.5f, 0.02f, 0.26f, 0.34f, 0.06f, bodyDk, body);                 // engine cowl
            // tail boom + fin + tail rotor
            m.Limb(0f, 0.36f, -0.28f, 0f, 0.44f, -0.74f, 0.085f, 0.035f, 6, body);
            m.Box(0f, 0.42f, -0.76f, 0.04f, 0.2f, 0.24f, body, bodyLt);
            m.Box(0f, 0.5f, -0.76f, 0.16f, 0.1f, 0.035f, bodyDk, bodyDk);
            m.Drum(-0.02f, 0.58f, -0.7f, 0.02f, 0.58f, -0.7f, 0.13f, 8, teal, SteelDk);
            // main rotor mast + 4 blades + hub
            m.Cyl(0f, 0.56f, 0.02f, 0.035f, 0.03f, 0.12f, 6, SteelDk, SteelDk);
            m.Cyl(0f, 0.68f, 0.02f, 0.09f, 0.06f, 0.05f, 8, Steel, SteelDk);
            for (int b = 0; b < 4; b++)
            {
                float a = b * 0.785398f;
                m.BoxR(0f, 0.71f, 0.02f, 0.98f, 0.075f, 0.018f, a, Steel, Mul(Steel, 1.1f), Steel);
            }
            // skids
            m.Limb(-0.2f, 0.02f, 0.26f, -0.2f, 0.02f, -0.3f, 0.03f, 0.03f, 4, SteelDk);
            m.Limb(0.2f, 0.02f, 0.26f, 0.2f, 0.02f, -0.3f, 0.03f, 0.03f, 4, SteelDk);
            m.Limb(-0.2f, 0.02f, 0.26f, -0.2f, 0.08f, 0.3f, 0.025f, 0.025f, 4, SteelDk);
            m.Limb(0.2f, 0.02f, 0.26f, 0.2f, 0.08f, 0.3f, 0.025f, 0.025f, 4, SteelDk);
            m.Box(-0.14f, 0.2f, 0.08f, 0.03f, 0.03f, 0.22f, SteelDk, SteelDk); m.Box(0.14f, 0.2f, 0.08f, 0.03f, 0.03f, 0.22f, SteelDk, SteelDk);
            m.Box(-0.14f, 0.2f, -0.16f, 0.03f, 0.03f, 0.22f, SteelDk, SteelDk); m.Box(0.14f, 0.2f, -0.16f, 0.03f, 0.03f, 0.22f, SteelDk, SteelDk);
            // searchlight + nav lights
            m.Cyl(0f, 0.2f, 0.44f, 0.045f, 0.05f, 0.06f, 8, SteelDk, Window);
            m.Box(-0.1f, 0.3f, -0.5f, 0.03f, 0.03f, 0.03f, Red, Red);
        }

        // ================================================================ RAIDERS (Vorland Directorate; gunmetal + rust + crimson)
        public static Mesh BuildRaiderMesh(string kind, bool carrying, bool lod)
        {
            MeshBuilder m = NewLocal();
            AddRaider(m, kind, carrying, lod);
            return m.ToMesh("rd_" + (kind ?? "squad") + (carrying ? "_loot" : "") + (lod ? "_lod" : ""));
        }

        public static void AddRaider(MeshBuilder m, string kind, bool carrying) { AddRaider(m, kind, carrying, false); }
        public static void AddRaider(MeshBuilder m, string kind, bool carrying, bool lod)
        {
            if (lod)
            {
                m.Box(0f, 0.05f, 0f, 0.42f, 0.5f, 0.3f, Gunmetal, Rust);
                m.Box(0f, 0.35f, 0f, 0.2f, 0.2f, 0.1f, Crimson, Crimson);
                if (carrying) m.Box(0f, 0.45f, 0f, 0.2f, 0.2f, 0.16f, Amber, Gold);
                return;
            }
            switch (kind)
            {
                case "technical": RTechnical(m, carrying); break;
                case "sapper": RSapper(m, carrying); break;
                case "column": RColumn(m, carrying); break;
                default: RSquad(m, carrying); break;
            }
        }

        static void LootBundle(MeshBuilder m, float u, float y, float v, float s)
        {
            m.Box(u, y, v, 0.26f * s, 0.22f * s, 0.18f * s, Amber, Gold);
            m.Box(u, y + 0.18f * s, v, 0.2f * s, 0.18f * s, 0.12f * s, Hex(0xD99A3A), Amber);
            m.Box(u, y + 0.04f * s, v, 0.27f * s, 0.06f * s, 0.06f * s, Hex(0x8A5A22), Hex(0x8A5A22));
            m.Box(u + 0.08f * s, y + 0.24f * s, v, 0.08f * s, 0.08f * s, 0.07f * s, Teal, TealLt);
        }

        static void RaiderFigure(MeshBuilder m, float u, float v, float y0, float s, bool carrying)
        {
            Color legs = Hex(0x33363B), torso = Gunmetal, vest = Crimson, helm = Rust;
            Soldier(m, u, v, y0, s, legs, torso, vest, helm, true, GunLt, true);
            m.Box(u - 0.1f * s, y0 + 0.24f * s, v + 0.03f * s, 0.19f * s, 0.13f * s, 0.028f * s, Crimson, Mul(Crimson, 1.15f));   // armband
        }

        static void RSquad(MeshBuilder m, bool carrying)
        {
            Color rag = Hex(0x5A3A32);
            RaiderFigure(m, -0.14f, 0.02f, 0f, 0.93f, false);
            RaiderFigure(m, 0.13f, -0.05f, 0f, 0.9f, false);
            RaiderFigure(m, 0f, -0.2f, 0f, 0.86f, false);
            // ragged crimson pennant + stolen crate
            m.Cyl(-0.25f, 0f, 0.16f, 0.02f, 0.014f, 0.56f, 5, SteelDk, SteelDk);
            m.Box(-0.25f, 0.14f, 0.18f, 0.19f, 0.02f, 0.23f, CrimsonDk, CrimsonDk);
            m.Box(-0.15f, 0.34f, 0.18f, 0.2f, 0.02f, 0.1f, Crimson, Crimson);
            m.BoxR(0.26f, 0f, 0.1f, 0.2f, 0.18f, 0.16f, 0.3f, Rust, Ochre, Rust);
            if (carrying) LootBundle(m, 0.02f, 0.34f, -0.22f, 0.8f);
        }

        static void RTechnical(MeshBuilder m, bool carrying)
        {
            Color gm = Gunmetal, gmDk = Hex(0x35393F), gmC = GunLt, rust = Rust, ochre = Ochre, crim = Crimson;
            // chassis + pickup body (nose +v), rust patches
            m.Box(0f, 0.12f, 0f, 0.36f, 0.82f, 0.08f, gmDk, gmDk);
            m.Box(0f, 0.18f, 0.24f, 0.44f, 0.36f, 0.24f, gm, gmC, gmDk);
            m.Box(0f, 0.42f, 0.22f, 0.4f, 0.2f, 0.04f, rust, gmC);                         // rusty bonnet
            m.Box(0f, 0.3f, 0.425f, 0.36f, 0.03f, 0.13f, GlassDark, GlassDark);             // windscreen
            m.Box(-0.22f, 0.32f, 0.27f, 0.025f, 0.14f, 0.1f, GlassDark, GlassDark); m.Box(0.22f, 0.32f, 0.27f, 0.025f, 0.14f, 0.1f, GlassDark, GlassDark);
            m.Box(0f, 0.16f, 0.44f, 0.46f, 0.06f, 0.06f, gmDk, gm);
            m.Box(-0.14f, 0.24f, 0.46f, 0.09f, 0.02f, 0.18f, gmDk, gmDk); m.Box(0.14f, 0.24f, 0.46f, 0.09f, 0.02f, 0.18f, gmDk, gmDk);  // bull bar
            m.Box(0f, 0.34f, 0.26f, 0.06f, 0.4f, 0.05f, rust, rust);                        // roll bar
            // bed + mounted gun + gunner + pennant
            m.Box(0f, 0.2f, -0.24f, 0.42f, 0.5f, 0.12f, gm, gmDk);
            m.Box(-0.2f, 0.3f, -0.24f, 0.035f, 0.5f, 0.14f, rust, gmC); m.Box(0.2f, 0.3f, -0.24f, 0.035f, 0.5f, 0.14f, rust, gmC);
            m.Box(0f, 0.3f, -0.48f, 0.42f, 0.035f, 0.14f, gm, gmC);
            m.Cyl(0f, 0.32f, -0.2f, 0.035f, 0.03f, 0.34f, 6, gmDk, gmDk);                   // gun pedestal
            m.Box(0f, 0.66f, -0.2f, 0.1f, 0.18f, 0.08f, gmDk, gm);
            m.Limb(0f, 0.68f, -0.12f, 0f, 0.74f, 0.42f, 0.028f, 0.022f, 5, SteelDk);
            m.Box(0f, 0.6f, -0.3f, 0.12f, 0.12f, 0.12f, rust, rust);
            // gunner
            Soldier(m, 0f, -0.34f, 0.32f, 0.72f, Hex(0x33363B), gm, crim, rust, false, gmC, false);
            // red pennant
            m.Cyl(-0.21f, 0.3f, -0.44f, 0.02f, 0.014f, 0.62f, 5, SteelDk, SteelDk);
            m.Box(-0.1f, 0.72f, -0.44f, 0.22f, 0.02f, 0.14f, crim, Mul(crim, 1.1f));
            // wheels + rust patch + loot
            WheelU(m, -0.215f, 0.1f, 0.26f, 0.1f, 0.07f, Tyre, gmDk); WheelU(m, 0.215f, 0.1f, 0.26f, 0.1f, 0.07f, Tyre, gmDk);
            WheelU(m, -0.215f, 0.1f, -0.26f, 0.1f, 0.07f, Tyre, gmDk); WheelU(m, 0.215f, 0.1f, -0.26f, 0.1f, 0.07f, Tyre, gmDk);
            m.Box(0.17f, 0.26f, 0.16f, 0.02f, 0.16f, 0.08f, rust, rust);
            if (carrying) LootBundle(m, 0.04f, 0.32f, -0.2f, 0.85f);
        }

        static void RSapper(MeshBuilder m, bool carrying)
        {
            Color gm = Gunmetal, rust = Rust, ochre = Ochre, crim = CrimsonDk;
            RaiderFigure(m, -0.16f, 0f, 0f, 0.92f, false);
            RaiderFigure(m, 0.14f, -0.04f, 0f, 0.88f, false);
            // big demo charge with crimson blinking core + wires + toolbag
            m.BoxR(0f, 0f, 0.16f, 0.4f, 0.3f, 0.26f, 0.1f, Hex(0x4A3B2C), Ochre, Hex(0x3A2E22));
            m.BoxR(0f, 0.05f, 0.16f, 0.42f, 0.32f, 0.06f, 0.1f, SteelDk, SteelDk, SteelDk);
            m.BoxR(0f, 0.2f, 0.16f, 0.42f, 0.32f, 0.05f, 0.1f, SteelDk, SteelDk, SteelDk);
            m.Cyl(0f, 0.26f, 0.16f, 0.07f, 0.06f, 0.07f, 8, Crimson, Red);
            m.Cyl(0f, 0.33f, 0.16f, 0.03f, 0.03f, 0.05f, 6, Red, Red);
            m.Limb(-0.1f, 0.28f, 0.26f, -0.24f, 0.3f, 0.3f, 0.012f, 0.012f, 4, Red);
            m.Limb(0.1f, 0.28f, 0.06f, 0.24f, 0.34f, 0.02f, 0.012f, 0.012f, 4, ochre);
            m.Box(-0.26f, 0f, -0.1f, 0.22f, 0.16f, 0.16f, rust, gm, rust);
            if (carrying) LootBundle(m, 0.02f, 0.42f, -0.2f, 0.8f);
        }

        static void RColumn(MeshBuilder m, bool carrying)
        {
            Color gm = Gunmetal, gmDk = Hex(0x35393F), gmC = GunLt, rust = Rust, ochre = Ochre, crim = Crimson;
            // heavy chassis + armoured cab (nose +v)
            m.Box(0f, 0.14f, 0f, 0.5f, 1.0f, 0.1f, gmDk, gmDk);
            m.Box(0f, 0.24f, 0.3f, 0.5f, 0.4f, 0.34f, gm, gmC, gmDk);
            m.Box(0f, 0.5f, 0.3f, 0.54f, 0.44f, 0.08f, gmDk, gm);
            m.Box(0f, 0.36f, 0.505f, 0.4f, 0.03f, 0.16f, GlassDark, GlassDark);
            m.Box(-0.265f, 0.38f, 0.32f, 0.03f, 0.2f, 0.12f, GlassDark, GlassDark); m.Box(0.265f, 0.38f, 0.32f, 0.03f, 0.2f, 0.12f, GlassDark, GlassDark);
            // ram bar + wedge plough with hazard stripes
            m.Box(0f, 0.2f, 0.54f, 0.62f, 0.07f, 0.12f, gmDk, gm);
            m.Slope(-0.3f, 0.3f, 0.52f, 0.68f, 0.44f, 0.12f, rust, gmDk);
            for (int i = 0; i < 4; i++) m.Box(-0.24f + i * 0.16f, 0.2f, 0.56f, 0.08f, 0.03f, 0.12f, i % 2 == 0 ? ochre : gmDk, i % 2 == 0 ? ochre : gmDk);
            // cargo bed: crates, drums, twin stacks, red pennant
            m.Box(0f, 0.24f, -0.28f, 0.5f, 0.44f, 0.14f, gm, gmDk);
            m.Box(-0.26f, 0.24f, -0.28f, 0.04f, 0.44f, 0.2f, rust, gmC); m.Box(0.26f, 0.24f, -0.28f, 0.04f, 0.44f, 0.2f, rust, gmC);
            m.Box(-0.1f, 0.38f, -0.24f, 0.24f, 0.3f, 0.24f, rust, ochre, rust);
            m.Box(0.12f, 0.38f, -0.34f, 0.22f, 0.22f, 0.18f, gmC, gm);
            m.Box(-0.08f, 0.62f, -0.24f, 0.22f, 0.24f, 0.05f, gmDk, gmDk);
            m.Cyl(-0.22f, 0.6f, 0.22f, 0.045f, 0.04f, 0.44f, 6, Hex(0x2B2E33), SteelDk);   // twin stacks
            m.Cyl(0.22f, 0.6f, 0.22f, 0.045f, 0.04f, 0.44f, 6, Hex(0x2B2E33), SteelDk);
            m.Cyl(-0.2f, 0.56f, -0.44f, 0.022f, 0.014f, 0.56f, 5, SteelDk, SteelDk);
            m.Box(-0.08f, 0.98f, -0.44f, 0.24f, 0.02f, 0.15f, crim, Mul(crim, 1.1f));
            // spike bumpers + hatches + lights
            m.Box(0f, 0.56f, -0.1f, 0.3f, 0.28f, 0.07f, gmDk, gm);
            m.Box(-0.17f, 0.3f, 0.52f, 0.08f, 0.02f, 0.05f, Window, Window); m.Box(0.17f, 0.3f, 0.52f, 0.08f, 0.02f, 0.05f, Window, Window);
            // 6 big wheels
            WheelU(m, -0.25f, 0.13f, 0.3f, 0.13f, 0.085f, Tyre, gmDk); WheelU(m, 0.25f, 0.13f, 0.3f, 0.13f, 0.085f, Tyre, gmDk);
            WheelU(m, -0.25f, 0.13f, -0.1f, 0.13f, 0.085f, Tyre, gmDk); WheelU(m, 0.25f, 0.13f, -0.1f, 0.13f, 0.085f, Tyre, gmDk);
            WheelU(m, -0.25f, 0.13f, -0.36f, 0.13f, 0.085f, Tyre, gmDk); WheelU(m, 0.25f, 0.13f, -0.36f, 0.13f, 0.085f, Tyre, gmDk);
            if (carrying) LootBundle(m, 0.06f, 0.62f, -0.2f, 1.0f);
        }
    }
}

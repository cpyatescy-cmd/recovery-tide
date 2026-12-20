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

        // ---- shared figure + weapons: stylised low-poly person (feet at y0, full height ~0.71*s) with a clear
        // silhouette from the isometric camera: boots, two legs, hips/belt, tapered torso with plate carrier,
        // shoulders + arms + hands, neck, head with visor, helmet / hard hat, backpack and an optional held rifle.
        // kit bits: 1 rifle, 2 backpack, 4 hard hat (hi-vis), 8 visor/goggles, 16 red cross, 32 radio antenna, 64 long coat.
        static void Person(MeshBuilder m, float u, float v, float y0, float s, float stride,
            Color legs, Color torso, Color vest, Color helmet, Color packCol, int kit)
        {
            Color skin = Hex(0xC99B7A), boot = Hex(0x2A2A28), belt = Hex(0x33322E), dark = Hex(0x23262A), glove = Hex(0x2E2F30);
            bool rifle = (kit & 1) != 0, pack = (kit & 2) != 0, hardHat = (kit & 4) != 0, visor = (kit & 8) != 0,
                 cross = (kit & 16) != 0, radio = (kit & 32) != 0;
            float st = stride * 0.045f * s;
            // ---- boots (toes forward +v) + legs with a subtle stride + knee pads
            for (int side = -1; side <= 1; side += 2)
            {
                float lu = side * 0.052f * s, lv = side * st;
                m.Box(u + lu, y0, v + lv + 0.018f * s, 0.082f * s, 0.135f * s, 0.05f * s, boot, Mul(boot, 1.3f), boot);
                m.Box(u + lu, y0 + 0.045f * s, v + lv, 0.078f * s, 0.092f * s, 0.22f * s, (side < 0 ? legs : Mul(legs, 0.92f)), legs);
                if (rifle || cross) m.Box(u + lu, y0 + 0.15f * s, v + lv + 0.045f * s, 0.07f * s, 0.03f * s, 0.06f * s, Mul(legs, 0.72f), Mul(legs, 0.82f));
            }
            // ---- hips + belt with buckle
            m.Box(u, y0 + 0.25f * s, v, 0.20f * s, 0.115f * s, 0.075f * s, Mul(legs, 0.85f), Mul(legs, 0.95f));
            m.Box(u, y0 + 0.30f * s, v, 0.215f * s, 0.125f * s, 0.035f * s, belt, belt);
            m.Box(u, y0 + 0.303f * s, v + 0.064f * s, 0.045f * s, 0.02f * s, 0.03f * s, Steel, Steel);
            // ---- torso (lower + broader chest) + plate carrier / vest
            m.Box(u, y0 + 0.33f * s, v, 0.20f * s, 0.12f * s, 0.08f * s, torso, torso);
            m.Box(u, y0 + 0.41f * s, v, 0.235f * s, 0.135f * s, 0.11f * s, torso, Mul(torso, 1.08f));
            m.Box(u, y0 + 0.335f * s, v + 0.008f * s, 0.215f * s, 0.135f * s, 0.17f * s, vest, Mul(vest, 1.08f));
            if (cross)
            {
                // red cross on the back of the white coat + red armband
                m.Box(u, y0 + 0.39f * s, v - 0.068f * s, 0.03f * s, 0.012f * s, 0.085f * s, Red, Red);
                m.Box(u, y0 + 0.415f * s, v - 0.068f * s, 0.085f * s, 0.012f * s, 0.03f * s, Red, Red);
                m.Box(u - 0.13f * s, y0 + 0.40f * s, v + 0.02f * s, 0.05f * s, 0.10f * s, 0.035f * s, Red, Red);
            }
            else
            {
                // front pouches
                m.Box(u - 0.055f * s, y0 + 0.345f * s, v + 0.076f * s, 0.06f * s, 0.03f * s, 0.085f * s, Mul(vest, 0.8f), Mul(vest, 0.9f));
                m.Box(u + 0.055f * s, y0 + 0.345f * s, v + 0.076f * s, 0.06f * s, 0.03f * s, 0.085f * s, Mul(vest, 0.8f), Mul(vest, 0.9f));
            }
            if (hardHat)
            {
                // reflective hi-vis bands front and back
                m.Box(u, y0 + 0.40f * s, v - 0.071f * s, 0.20f * s, 0.012f * s, 0.035f * s, Hex(0xF4F0D8), Hex(0xF4F0D8));
                m.Box(u, y0 + 0.40f * s, v + 0.073f * s, 0.20f * s, 0.012f * s, 0.035f * s, Hex(0xF4F0D8), Hex(0xF4F0D8));
            }
            // ---- shoulders + arms
            for (int side = -1; side <= 1; side += 2)
            {
                float su = side * 0.135f * s;
                m.Box(u + su, y0 + 0.405f * s, v + 0.005f * s, 0.078f * s, 0.10f * s, 0.075f * s, Mul(torso, 1.05f), Mul(torso, 1.15f));
                if (rifle && side > 0)
                {
                    // right arm bent forward to the trigger grip
                    m.Limb(u + su, y0 + 0.43f * s, v + 0.01f * s, u + 0.12f * s, y0 + 0.37f * s, v + 0.10f * s, 0.038f * s, 0.034f * s, 5, torso);
                    m.Limb(u + 0.12f * s, y0 + 0.37f * s, v + 0.10f * s, u + 0.07f * s, y0 + 0.375f * s, v + 0.17f * s, 0.034f * s, 0.03f * s, 5, vest);
                    m.Box(u + 0.065f * s, y0 + 0.35f * s, v + 0.185f * s, 0.05f * s, 0.055f * s, 0.05f * s, glove, glove);
                }
                else if (rifle && side < 0)
                {
                    // left arm reaches forward to support the handguard
                    m.Limb(u + su, y0 + 0.43f * s, v + 0.01f * s, u - 0.03f * s, y0 + 0.38f * s, v + 0.14f * s, 0.038f * s, 0.034f * s, 5, torso);
                    m.Limb(u - 0.03f * s, y0 + 0.38f * s, v + 0.14f * s, u + 0.045f * s, y0 + 0.38f * s, v + 0.28f * s, 0.032f * s, 0.028f * s, 5, vest);
                    m.Box(u + 0.03f * s, y0 + 0.36f * s, v + 0.265f * s, 0.05f * s, 0.06f * s, 0.05f * s, glove, glove);
                }
                else
                {
                    // relaxed arm swinging slightly forward
                    m.Limb(u + su, y0 + 0.43f * s, v + 0.01f * s, u + side * 0.15f * s, y0 + 0.31f * s, v + 0.05f * s, 0.038f * s, 0.032f * s, 5, torso);
                    m.Box(u + side * 0.15f * s, y0 + 0.265f * s, v + 0.055f * s, 0.05f * s, 0.055f * s, 0.055f * s, skin, skin);
                }
            }
            // ---- neck + head + face
            m.Box(u, y0 + 0.515f * s, v + 0.004f * s, 0.07f * s, 0.07f * s, 0.03f * s, Mul(skin, 0.88f), Mul(skin, 0.88f));
            m.Box(u, y0 + 0.54f * s, v + 0.004f * s, 0.105f * s, 0.115f * s, 0.12f * s, skin, skin);
            if (visor)
                m.Box(u, y0 + 0.595f * s, v + 0.058f * s, 0.09f * s, 0.022f * s, 0.032f * s, dark, Hex(0x4A5E6A));
            else if (!hardHat)
                m.Box(u, y0 + 0.585f * s, v + 0.062f * s, 0.032f * s, 0.025f * s, 0.05f * s, Mul(skin, 0.86f), Mul(skin, 0.86f));
            // ---- helmet / hard hat
            if (hardHat)
            {
                m.Cyl(u, y0 + 0.635f * s, v + 0.004f * s, 0.084f * s, 0.062f * s, 0.055f * s, 8, helmet, Mul(helmet, 1.18f));
                m.Box(u, y0 + 0.635f * s, v + 0.088f * s, 0.135f * s, 0.075f * s, 0.022f * s, Mul(helmet, 0.92f), Mul(helmet, 1.08f));
                m.Box(u, y0 + 0.688f * s, v + 0.004f * s, 0.03f * s, 0.11f * s, 0.018f * s, Mul(helmet, 0.92f), Mul(helmet, 1.1f));
            }
            else
            {
                m.Box(u, y0 + 0.60f * s, v + 0.002f * s, 0.15f * s, 0.155f * s, 0.065f * s, Mul(helmet, 0.9f), Mul(helmet, 1.1f));
                m.Cyl(u, y0 + 0.665f * s, v + 0.002f * s, 0.07f * s, 0.048f * s, 0.045f * s, 8, helmet, Mul(helmet, 1.18f));
                m.Box(u, y0 + 0.605f * s, v + 0.083f * s, 0.14f * s, 0.035f * s, 0.02f * s, Mul(helmet, 0.8f), Mul(helmet, 0.9f));
                m.Box(u + 0.082f * s, y0 + 0.635f * s, v + 0.03f * s, 0.032f * s, 0.06f * s, 0.035f * s, Mul(helmet, 0.75f), Mul(helmet, 0.9f));
            }
            // ---- backpack + bedroll + radio antenna
            if (pack)
            {
                m.Box(u, y0 + 0.33f * s, v - 0.10f * s, 0.17f * s, 0.085f * s, 0.17f * s, packCol, Mul(packCol, 1.15f));
                m.Drum(u - 0.085f * s, y0 + 0.505f * s, v - 0.105f * s, u + 0.085f * s, y0 + 0.505f * s, v - 0.105f * s, 0.036f * s, 6, Mul(packCol, 0.85f), Mul(packCol, 1.05f));
                if (radio)
                {
                    m.Cyl(u - 0.075f * s, y0 + 0.50f * s, v - 0.105f * s, 0.012f * s, 0.007f * s, 0.36f * s, 4, SteelDk, SteelDk);
                    m.Box(u - 0.075f * s, y0 + 0.85f * s, v - 0.105f * s, 0.03f * s, 0.03f * s, 0.03f * s, Teal, TealLt);
                }
            }
            // ---- rifle held across the chest (muzzle forward +v)
            if (rifle)
            {
                Color gun = Hex(0x26292D), gunLt = Hex(0x3B4046), fur = WoodDk;
                m.BoxR(u + 0.05f * s, y0 + 0.355f * s, v + 0.255f * s, 0.042f * s, 0.30f * s, 0.05f * s, -0.12f, gun, gunLt, gun);
                m.BoxR(u + 0.10f * s, y0 + 0.345f * s, v - 0.01f * s, 0.05f * s, 0.20f * s, 0.07f * s, -0.12f, fur, Mul(fur, 1.15f), fur);
                m.Box(u + 0.03f * s, y0 + 0.30f * s, v + 0.09f * s, 0.035f * s, 0.055f * s, 0.09f * s, gun, gunLt);
                m.Limb(u + 0.04f * s, y0 + 0.385f * s, v + 0.395f * s, u + 0.03f * s, y0 + 0.39f * s, v + 0.50f * s, 0.018f * s, 0.014f * s, 5, gun);
                m.Box(u + 0.03f * s, y0 + 0.407f * s, v + 0.16f * s, 0.03f * s, 0.08f * s, 0.03f * s, gunLt, gunLt);
            }
        }

        // ---- legacy adapter used by vehicle crews (keeps the old parameter list, renders the new person figure)
        static void Soldier(MeshBuilder m, float u, float v, float y0, float s, Color legs, Color torso, Color vest, Color helmet, bool pack, Color packCol, bool rifle)
        {
            int kit = (rifle ? 1 : 0) | (pack ? 2 : 0) | 8;
            Person(m, u, v, y0, s * 1.05f, 0f, legs, torso, vest, helmet, packCol, kit);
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
            Color legs = Hex(0x565B50), torso = Hex(0xCDBB8A), vest = Hex(0xE8862F), hard = Hex(0xF0A030), pack = Hex(0x9A6A3A);
            // two field engineers (hi-vis vests, hard hats) + compact tool kit at the rear so the people stay readable
            Person(m, -0.13f, 0.07f, 0f, 0.84f, 0.6f, legs, torso, vest, hard, pack, 2 | 4);
            Person(m, 0.14f, 0.0f, 0f, 0.82f, -0.5f, legs, torso, vest, hard, pack, 2 | 4 | 32);
            // toolbox, shovel and a traffic cone
            m.Box(-0.02f, 0f, -0.24f, 0.24f, 0.15f, 0.13f, OrangeDk, Orange);
            m.Box(-0.02f, 0.13f, -0.24f, 0.26f, 0.04f, 0.025f, SteelDk, SteelDk);
            m.Box(-0.02f, 0.06f, -0.24f, 0.04f, 0.16f, 0.03f, Steel, Steel);
            m.Limb(0.30f, 0.02f, 0.10f, 0.36f, 0.48f, 0.26f, 0.022f, 0.022f, 4, Wood);
            m.BoxR(0.365f, 0.47f, 0.265f, 0.13f, 0.12f, 0.02f, 0.45f, SteelDk, Steel, SteelDk);
            TrafficCone(m, -0.30f, 0f, 0.10f);
        }

        static void USec(MeshBuilder m)
        {
            Color legs = Hex(0x4D5240), torso = Olive, vest = Hex(0x6F7A47), helm = Khaki, pack = Hex(0x6E6A4A);
            // 3-soldier fireteam in a loose wedge + radio operator, low sandbag nest and pennant at the rear
            Person(m, -0.17f, 0.10f, 0f, 0.86f, 0.7f, legs, torso, vest, helm, pack, 1 | 2 | 8);
            Person(m, 0.17f, 0.06f, 0f, 0.86f, -0.6f, legs, torso, vest, helm, pack, 1 | 2 | 8);
            Person(m, 0.0f, -0.12f, 0f, 0.86f, 0.2f, legs, torso, vest, helm, pack, 1 | 2 | 8 | 32);
            Sandbags(m, -0.12f, 0f, -0.30f, 0.34f, 0.12f, 3, true, Hex(0xB5A27A), Hex(0x8E7C58));
            m.Cyl(0.27f, 0f, -0.27f, 0.022f, 0.016f, 0.62f, 5, SteelDk, SteelDk);
            m.Box(0.36f, 0.50f, -0.27f, 0.19f, 0.02f, 0.11f, Teal, TealLt);
        }

        static void UMed(MeshBuilder m)
        {
            Color legs = Hex(0x6A6E62), torso = Hex(0xF1ECE0), vest = Hex(0xE9E3D2), helm = White, pack = Hex(0xE2DDD0);
            // two medics (white coats, red-cross packs) with a stretcher and medic flag on the ground behind
            Person(m, -0.13f, 0.09f, 0f, 0.84f, 0.4f, legs, torso, vest, helm, pack, 2 | 8 | 16);
            Person(m, 0.13f, 0.09f, 0f, 0.84f, -0.4f, legs, torso, vest, helm, pack, 2 | 8 | 16);
            m.Limb(-0.25f, 0.05f, -0.32f, -0.25f, 0.05f, -0.05f, 0.022f, 0.022f, 4, SteelDk);
            m.Limb(0.25f, 0.05f, -0.32f, 0.25f, 0.05f, -0.05f, 0.022f, 0.022f, 4, SteelDk);
            m.Box(0f, 0.055f, -0.185f, 0.45f, 0.27f, 0.035f, Hex(0xF4F0E6), White);
            m.Box(0f, 0.09f, -0.185f, 0.065f, 0.21f, 0.012f, Red, Red);
            m.Box(0f, 0.09f, -0.185f, 0.21f, 0.065f, 0.012f, Red, Red);
            m.Cyl(0.30f, 0f, -0.29f, 0.022f, 0.016f, 0.62f, 5, SteelDk, SteelDk);
            m.Box(0.39f, 0.46f, -0.29f, 0.19f, 0.02f, 0.14f, White, White);
            m.Box(0.39f, 0.49f, -0.278f, 0.038f, 0.015f, 0.08f, Red, Red);
            m.Box(0.39f, 0.515f, -0.278f, 0.08f, 0.015f, 0.038f, Red, Red);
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

        static void RaiderFigure(MeshBuilder m, float u, float v, float y0, float s, bool carrying, float stride)
        {
            Color legs = Hex(0x33363B), torso = Hex(0x4A4E55), vest = CrimsonDk, helm = Rust, pack = GunLt;
            Person(m, u, v, y0, s, stride, legs, torso, vest, helm, pack, 1 | 2 | 8);
            // crimson armband on the left shoulder
            m.Box(u - 0.13f * s, y0 + 0.435f * s, v + 0.045f * s, 0.085f * s, 0.06f * s, 0.045f * s, Crimson, Mul(Crimson, 1.15f));
        }

        static void RSquad(MeshBuilder m, bool carrying)
        {
            // three raiders in a loose wedge + ragged crimson pennant and stolen crate behind them
            RaiderFigure(m, -0.16f, 0.08f, 0f, 0.84f, false, 0.6f);
            RaiderFigure(m, 0.16f, 0.04f, 0f, 0.84f, false, -0.6f);
            RaiderFigure(m, 0f, -0.14f, 0f, 0.84f, false, 0.2f);
            m.Cyl(-0.27f, 0f, -0.28f, 0.02f, 0.014f, 0.66f, 5, SteelDk, SteelDk);
            m.Box(-0.27f, 0.46f, -0.26f, 0.2f, 0.02f, 0.22f, CrimsonDk, CrimsonDk);
            m.Box(-0.27f, 0.50f, -0.24f, 0.2f, 0.02f, 0.09f, Crimson, Crimson);
            m.BoxR(0.26f, 0f, -0.21f, 0.19f, 0.17f, 0.15f, 0.3f, Rust, Ochre, Rust);
            if (carrying) LootBundle(m, 0.02f, 0.40f, -0.30f, 0.78f);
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
            Color gm = Gunmetal, rust = Rust, ochre = Ochre;
            // two sappers + demo charge pack on the ground behind them (blinking crimson core, wires, toolbag)
            RaiderFigure(m, -0.15f, 0.07f, 0f, 0.84f, false, 0.5f);
            RaiderFigure(m, 0.15f, 0.03f, 0f, 0.82f, false, -0.5f);
            m.BoxR(0f, 0f, -0.27f, 0.36f, 0.26f, 0.22f, 0.08f, Hex(0x4A3B2C), Ochre, Hex(0x3A2E22));
            m.BoxR(0f, 0.04f, -0.27f, 0.38f, 0.28f, 0.055f, 0.08f, SteelDk, SteelDk, SteelDk);
            m.BoxR(0f, 0.16f, -0.27f, 0.38f, 0.28f, 0.045f, 0.08f, SteelDk, SteelDk, SteelDk);
            m.Cyl(0f, 0.22f, -0.27f, 0.06f, 0.05f, 0.065f, 8, Crimson, Red);
            m.Cyl(0f, 0.285f, -0.27f, 0.028f, 0.024f, 0.045f, 6, Red, Red);
            m.Limb(-0.1f, 0.24f, -0.19f, -0.26f, 0.28f, -0.06f, 0.012f, 0.012f, 4, Red);
            m.Limb(0.1f, 0.24f, -0.35f, 0.26f, 0.30f, -0.43f, 0.012f, 0.012f, 4, ochre);
            m.Box(-0.29f, 0f, 0.06f, 0.2f, 0.15f, 0.15f, rust, gm, rust);
            if (carrying) LootBundle(m, 0.02f, 0.42f, -0.30f, 0.78f);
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

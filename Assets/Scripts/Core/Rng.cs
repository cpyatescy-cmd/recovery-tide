using System;
using System.Globalization;
using System.Text;

namespace RecoveryTide.Core
{
    /// <summary>
    /// Deterministic 32-bit PRNG: xorshift32 (13, 17, 5). Shared by world generation and the
    /// simulation through named streams (see Salts / Seeds). Never use the runtime random class.
    /// State is restorable (save / load) and is never zero (zero is remapped to 0x9E3779B9).
    /// </summary>
    public class Rng
    {
        uint t;

        public Rng(int seed)
        {
            t = unchecked((uint)seed);
            if (t == 0u) t = 0x9E3779B9u;
        }

        public Rng(uint seed)
        {
            t = seed;
            if (t == 0u) t = 0x9E3779B9u;
        }

        /// <summary>32-bit state as unsigned (JSON 0..4294967295).</summary>
        public uint StateU
        {
            get { return t; }
            set { t = value; if (t == 0u) t = 0x9E3779B9u; }
        }

        /// <summary>32-bit state as signed int (compact save field).</summary>
        public int State
        {
            get { return unchecked((int)t); }
            set { t = unchecked((uint)value); if (t == 0u) t = 0x9E3779B9u; }
        }

        public uint NextUInt()
        {
            unchecked
            {
                t ^= t << 13;
                t ^= t >> 17;
                t ^= t << 5;
                return t;
            }
        }

        /// <summary>Uniform double in [0, 1).</summary>
        public double Next()
        {
            return NextUInt() / 4294967296.0;
        }

        /// <summary>Inclusive integer roll in [a, b]: a + floor(Next() * (b - a + 1)).</summary>
        public int NextInt(int a, int b)
        {
            if (b < a) { int tmp = a; a = b; b = tmp; }
            return a + (int)Math.Floor(Next() * (b - a + 1));
        }
    }

    /// <summary>FNV-1a hashing (32-bit for seed derivation, 64-bit for digests and layout hashes).</summary>
    public static class Fnv
    {
        public const uint Offset32 = 2166136261u;
        public const uint Prime32 = 16777619u;
        public const ulong Offset64 = 14695981039346656037ul;
        public const ulong Prime64 = 1099511628211ul;

        public static uint Fnv1a32(string text)
        {
            return Fnv1a32Bytes(Encoding.UTF8.GetBytes(text ?? ""));
        }

        public static uint Fnv1a32Bytes(byte[] data)
        {
            uint h = Offset32;
            unchecked
            {
                for (int i = 0; i < data.Length; i++)
                {
                    h ^= data[i];
                    h *= Prime32;
                }
            }
            return h;
        }

        public static ulong Fnv1a64(string text)
        {
            return Fnv1a64Bytes(Encoding.UTF8.GetBytes(text ?? ""));
        }

        public static ulong Fnv1a64Bytes(byte[] data)
        {
            ulong h = Offset64;
            unchecked
            {
                for (int i = 0; i < data.Length; i++)
                {
                    h ^= data[i];
                    h *= Prime64;
                }
            }
            return h;
        }

        public static string Hex64(ulong v)
        {
            return v.ToString("x16", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Stream salts: stream = base seed XOR salt (GDD section 2.2).</summary>
    public static class Salts
    {
        public const uint ZoneWorld = 0x574F524Cu;    // "WORL"
        public const uint ZoneRaid = 0x52414944u;     // "RAID"
        public const uint ZoneLoot = 0x4C4F4F54u;     // "LOOT"
        public const uint ZoneEvents = 0x45564E54u;   // "EVNT"
        public const uint RegionRng = 0x5245474Eu;    // "REGN"
        public const uint CountryCyber = 0x43594252u; // "CYBR"
        public const uint GlobeRogue = 0x524F4755u;   // "ROGU"
    }

    /// <summary>Deterministic seed formulas (GDD section 2.2): 32-bit FNV-1a of ASCII keys.</summary>
    public static class Seeds
    {
        public const int DefaultCampaignSeed = 20261218;

        public static int ZoneSeed(int campaignSeed, int c, int k, int r, int z)
        {
            string s = string.Format(CultureInfo.InvariantCulture, "RT:{0}:{1}:{2}:{3}:{4}", campaignSeed, c, k, r, z);
            return unchecked((int)Fnv.Fnv1a32(s));
        }

        public static int RegionSeed(int campaignSeed, int c, int k, int r)
        {
            string s = string.Format(CultureInfo.InvariantCulture, "RT:{0}:{1}:{2}:{3}", campaignSeed, c, k, r);
            return unchecked((int)Fnv.Fnv1a32(s));
        }

        public static int CountrySeed(int campaignSeed, int c, int k)
        {
            string s = string.Format(CultureInfo.InvariantCulture, "RT:{0}:{1}:{2}", campaignSeed, c, k);
            return unchecked((int)Fnv.Fnv1a32(s));
        }

        public static int Stream(int baseSeed, uint salt)
        {
            return unchecked((int)(unchecked((uint)baseSeed) ^ salt));
        }

        public static int ZoneStream(int zoneSeed, uint salt)
        {
            return Stream(zoneSeed, salt);
        }

        public static int GlobeStream(int campaignSeed)
        {
            return Stream(campaignSeed, Salts.GlobeRogue);
        }
    }
}

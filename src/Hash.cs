// 검증용 해시: xxHash64 (기본, 아주 빠름) · CRC32 (IEEE, 다른 도구와 비교할 때)
using System;

namespace MapNow
{
    interface IHasher { unsafe void Update(byte* p, int n); ulong Final(); }

    static class Hashes
    {
        public static IHasher New(string kind) => kind == "crc32" ? (IHasher)new Crc32() : new XxHash64();
        public static string Name(string kind) => kind == "crc32" ? "CRC32" : "xxHash64";
    }

    /// <summary>xxHash64 (Yann Collet, BSD 2-Clause 알고리즘) — 조각으로 넣어도 결과가 같은 스트리밍 판</summary>
    sealed unsafe class XxHash64 : IHasher
    {
        const ulong P1 = 11400714785074694791UL, P2 = 14029467366897019727UL, P3 = 1609587929392839161UL, P4 = 9650029242287828579UL, P5 = 2870177450012600261UL;
        ulong v1 = unchecked(P1 + P2), v2 = P2, v3 = 0, v4 = unchecked(0 - P1), total;
        readonly byte[] mem = new byte[32]; int memLen;

        static ulong Rotl(ulong x, int r) => (x << r) | (x >> (64 - r));
        static ulong Round(ulong acc, ulong input) { unchecked { acc += input * P2; acc = Rotl(acc, 31); acc *= P1; return acc; } }
        static ulong Merge(ulong acc, ulong val) { unchecked { val = Round(0, val); acc ^= val; acc = acc * P1 + P4; return acc; } }

        public void Update(byte* p, int n)
        {
            unchecked
            {
                total += (ulong)n;
                if (memLen + n < 32) { for (int i = 0; i < n; i++) mem[memLen + i] = p[i]; memLen += n; return; }
                if (memLen > 0)
                {
                    int fill = 32 - memLen;
                    for (int i = 0; i < fill; i++) mem[memLen + i] = p[i];
                    fixed (byte* m = mem)
                    {
                        v1 = Round(v1, *(ulong*)m); v2 = Round(v2, *(ulong*)(m + 8)); v3 = Round(v3, *(ulong*)(m + 16)); v4 = Round(v4, *(ulong*)(m + 24));
                    }
                    p += fill; n -= fill; memLen = 0;
                }
                ulong a = v1, b = v2, c = v3, d = v4;
                byte* end = p + n - 32;
                while (p <= end)
                {
                    a = Round(a, *(ulong*)p); b = Round(b, *(ulong*)(p + 8)); c = Round(c, *(ulong*)(p + 16)); d = Round(d, *(ulong*)(p + 24));
                    p += 32;
                }
                v1 = a; v2 = b; v3 = c; v4 = d;
                int rest = (int)(end + 32 - p);
                for (int i = 0; i < rest; i++) mem[i] = p[i];
                memLen = rest;
            }
        }

        public ulong Final()
        {
            unchecked
            {
                ulong h;
                if (total >= 32)
                {
                    h = Rotl(v1, 1) + Rotl(v2, 7) + Rotl(v3, 12) + Rotl(v4, 18);
                    h = Merge(h, v1); h = Merge(h, v2); h = Merge(h, v3); h = Merge(h, v4);
                }
                else h = v3 + P5;
                h += total;
                fixed (byte* m = mem)
                {
                    byte* p = m, e = m + memLen;
                    while (p + 8 <= e) { h ^= Round(0, *(ulong*)p); h = Rotl(h, 27) * P1 + P4; p += 8; }
                    if (p + 4 <= e) { h ^= *(uint*)p * P1; h = Rotl(h, 23) * P2 + P3; p += 4; }
                    while (p < e) { h ^= *p * P5; h = Rotl(h, 11) * P1; p++; }
                }
                h ^= h >> 33; h *= P2; h ^= h >> 29; h *= P3; h ^= h >> 32;
                return h;
            }
        }
    }

    /// <summary>CRC32 (IEEE 802.3, zip 과 같은 값) — slicing-by-8</summary>
    sealed unsafe class Crc32 : IHasher
    {
        static readonly uint[] T = Make();
        uint crc = 0xFFFFFFFF;
        static uint[] Make()
        {
            var t = new uint[8 * 256];
            for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[i] = c; }
            for (int i = 0; i < 256; i++) for (int s = 1; s < 8; s++) t[s * 256 + i] = (t[(s - 1) * 256 + i] >> 8) ^ t[t[(s - 1) * 256 + i] & 0xFF];
            return t;
        }
        public void Update(byte* p, int n)
        {
            uint c = crc;
            fixed (uint* t = T)
            {
                while (n >= 8)
                {
                    uint a = *(uint*)p ^ c, b = *(uint*)(p + 4);
                    c = t[7 * 256 + (a & 0xFF)] ^ t[6 * 256 + ((a >> 8) & 0xFF)] ^ t[5 * 256 + ((a >> 16) & 0xFF)] ^ t[4 * 256 + (a >> 24)]
                      ^ t[3 * 256 + (b & 0xFF)] ^ t[2 * 256 + ((b >> 8) & 0xFF)] ^ t[256 + ((b >> 16) & 0xFF)] ^ t[b >> 24];
                    p += 8; n -= 8;
                }
                while (n-- > 0) c = t[(c ^ *p++) & 0xFF] ^ (c >> 8);
            }
            crc = c;
        }
        public ulong Final() => ~crc;
    }
}

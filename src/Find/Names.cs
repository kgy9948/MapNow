// 이름 다루기: UTF-8 (짝 없는 대리 문자도 잃지 않음) · 접기(대소문자 · 악센트 · 전각 · 한글 풀어쓴 꼴) · 초성 · 자판 바꿔 치기 · 순서
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MapNow.Find
{
    public static unsafe class Names
    {
        /// <summary>이름 앞에 붙는 표시 바이트 (0x20 보다 작아 이름 글자와 겹치지 않음)</summary>
        public const byte F_Base = 1, F_Hangul = 2, F_Odd = 4, F_Wide = 8;

        // ── UTF-8 ──
        public static int Put(string s, byte* d)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                int c = s[i]; if (c < 0x80) { d[n++] = (byte)(c == 0 ? 1 : c); continue; }
                if (c < 0x800) { d[n++] = (byte)(0xC0 | c >> 6); d[n++] = (byte)(0x80 | c & 63); continue; }
                if (c >= 0xD800 && c < 0xDC00 && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { c = 0x10000 + ((c - 0xD800) << 10) + (s[++i] - 0xDC00); d[n++] = (byte)(0xF0 | c >> 18); d[n++] = (byte)(0x80 | c >> 12 & 63); d[n++] = (byte)(0x80 | c >> 6 & 63); d[n++] = (byte)(0x80 | c & 63); continue; }
                d[n++] = (byte)(0xE0 | c >> 12); d[n++] = (byte)(0x80 | c >> 6 & 63); d[n++] = (byte)(0x80 | c & 63);
            }
            return n;
        }
        public static byte[] Utf8(string s) { var b = new byte[s.Length * 3]; int n; fixed (byte* p = b) n = b.Length == 0 ? 0 : Put(s, p); Array.Resize(ref b, n); return b; }
        /// <summary>0 으로 끝나는 바이트를 글자로. d 는 넉넉해야 함 (바이트 수만큼)</summary>
        public static int Get(byte* p, char* d)
        {
            int n = 0;
            while (*p != 0)
            {
                int c = *p++; if (c < 0x80) { d[n++] = (char)c; continue; }
                if (c < 0xE0) { d[n++] = (char)((c & 31) << 6 | *p++ & 63); continue; }
                if (c < 0xF0) { c = (c & 15) << 12 | (p[0] & 63) << 6 | p[1] & 63; p += 2; d[n++] = (char)c; continue; }
                c = (c & 7) << 18 | (p[0] & 63) << 12 | (p[1] & 63) << 6 | p[2] & 63; p += 3; c -= 0x10000; d[n++] = (char)(0xD800 + (c >> 10)); d[n++] = (char)(0xDC00 + (c & 1023));
            }
            return n;
        }

        // ── 접기 ──
        public static readonly byte[] Lower = MakeLower(); static byte[] MakeLower() { var t = new byte[256]; for (int i = 0; i < 256; i++) t[i] = (byte)(i >= 'A' && i <= 'Z' ? i + 32 : i); return t; }
        static bool Plain(char c) => c < 0x80 || c >= 0xAC00 && c <= 0xD7A3 || c >= 0x4E00 && c <= 0x9FFF || c >= 0x3041 && c <= 0x3096 || c >= 0x30A1 && c <= 0x30FA || c >= 0x3131 && c <= 0x318E;
        /// <summary>찾을 때 같은 것으로 볼 글자를 하나로: 소문자 · 악센트 떼기 · 전각 → 반각 · 풀어쓴 한글 → 모아쓴 한글</summary>
        public static string Fold(string s, bool keepCase = false, bool keepMarks = false)
        {
            bool plain = true; foreach (char c in s) if (!Plain(c)) { plain = false; break; }
            if (!plain)
            {
                try
                {
                    if (keepMarks) s = s.Normalize(NormalizationForm.FormC);
                    else
                    {
                        var d = s.Normalize(NormalizationForm.FormD); var b = new StringBuilder(d.Length);
                        foreach (char c in d) if (c < 0x300 || c == 0x3099 || c == 0x309A || CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
                        s = b.ToString().Normalize(NormalizationForm.FormC);
                    }
                }
                catch (ArgumentException) { }   // 짝 없는 대리 문자
                var w = new StringBuilder(s.Length); foreach (char c in s) w.Append(c >= 0xFF01 && c <= 0xFF5E ? (char)(c - 0xFEE0) : c == 0x3000 ? ' ' : c); s = w.ToString();
            }
            return keepCase ? s : s.ToLowerInvariant();
        }
        public static byte FlagOf(string s)
        {
            byte f = F_Base; bool plain = true;
            foreach (char c in s) { if (c < 0x80) continue; f |= F_Wide; if (c >= 0xAC00 && c <= 0xD7A3 || c >= 0x3131 && c <= 0x314E || c >= 0x1100 && c <= 0x11FF) f |= F_Hangul; if (!Plain(c)) plain = false; }
            if (!plain) { var x = Fold(s); if (x != AsciiLower(s) || Fold(s, true, false) != s) f |= F_Odd; }
            return f;
        }
        static string AsciiLower(string s) { var b = new StringBuilder(s.Length); foreach (char c in s) b.Append(c >= 'A' && c <= 'Z' ? (char)(c + 32) : c); return b.ToString(); }

        // ── 초성: ㅅㅈ → 사진 ──
        const string Cho = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ";
        public static bool IsCho(char c) => Cho.IndexOf(c) >= 0;
        /// <summary>접으면 길이가 달라지는 이름: 접은 글자마다 본디 자리 (map[길이] = 이름의 끝)</summary>
        public static string FoldMap(string s, bool keepCase, bool keepMarks, out int[] map)
        {
            var b = new StringBuilder(); var m = new List<int>(); var e = System.Globalization.StringInfo.ParseCombiningCharacters(s); for (int i = 0; i < e.Length; i++) { int z = i + 1 < e.Length ? e[i + 1] : s.Length; var f = Fold(s.Substring(e[i], z - e[i]), keepCase, keepMarks); b.Append(f); for (int k = 0; k < f.Length; k++) m.Add(e[i]); }
            m.Add(s.Length); map = m.ToArray(); return b.ToString();
        }
        public static bool HasCho(string s) { foreach (char c in s) if (IsCho(c)) return true; return false; }
        static bool Same(char name, char q) { if (name == q) return true; if (name < 0xAC00 || name > 0xD7A3) return false; int i = Cho.IndexOf(q); return i >= 0 && (name - 0xAC00) / 588 == i; }
        /// <summary>초성이 섞인 말을 접은 이름에서 찾기 (없으면 -1)</summary>
        public static int FindCho(string name, string q, int from = 0) { for (int i = from; i + q.Length <= name.Length; i++) { int k = 0; while (k < q.Length && Same(name[i + k], q[k])) k++; if (k == q.Length) return i; } return -1; }

        // ── 자판을 바꾸지 않고 친 글: dkssud → 안녕, ㅗ디ㅣㅐ → hello ──
        const string EnKeys = "rRseEfaqQtTdwWczxvgkoiOjpuPhynbml", KoKeys = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎㅏㅐㅑㅒㅓㅔㅕㅖㅗㅛㅜㅠㅡㅣ";
        const string Jung = "ㅏㅐㅑㅒㅓㅔㅕㅖㅗㅘㅙㅚㅛㅜㅝㅞㅟㅠㅡㅢㅣ", Jong = "\0ㄱㄲㄳㄴㄵㄶㄷㄹㄺㄻㄼㄽㄾㄿㅀㅁㅂㅄㅅㅆㅇㅈㅊㅋㅌㅍㅎ";
        static readonly Dictionary<string, char> Pair = new Dictionary<string, char> { ["ㅗㅏ"] = 'ㅘ', ["ㅗㅐ"] = 'ㅙ', ["ㅗㅣ"] = 'ㅚ', ["ㅜㅓ"] = 'ㅝ', ["ㅜㅔ"] = 'ㅞ', ["ㅜㅣ"] = 'ㅟ', ["ㅡㅣ"] = 'ㅢ', ["ㄱㅅ"] = 'ㄳ', ["ㄴㅈ"] = 'ㄵ', ["ㄴㅎ"] = 'ㄶ', ["ㄹㄱ"] = 'ㄺ', ["ㄹㅁ"] = 'ㄻ', ["ㄹㅂ"] = 'ㄼ', ["ㄹㅅ"] = 'ㄽ', ["ㄹㅌ"] = 'ㄾ', ["ㄹㅍ"] = 'ㄿ', ["ㄹㅎ"] = 'ㅀ', ["ㅂㅅ"] = 'ㅄ' };
        /// <summary>영문 자판으로 친 한글. 글자가 하나라도 덜 만들어지거나 한 글자뿐이면 null (영어 낱말을 엉뚱한 한글로 바꾸지 않게)</summary>
        public static string ToHangul(string s)
        {
            var j = new StringBuilder(); bool any = false;
            foreach (char c in s) { char k = c; int i = EnKeys.IndexOf(k); if (i < 0) i = EnKeys.IndexOf(char.ToLowerInvariant(k)); if (i >= 0) { j.Append(KoKeys[i]); any = true; } else if (c >= 0x80) return null; else j.Append(c); }
            if (!any) return null; var r = Compose(j.ToString()); int syl = 0; foreach (char c in r) { if (c >= 0x3131 && c <= 0x3163) return null; if (c >= 0xAC00 && c <= 0xD7A3) syl++; }
            return syl >= 2 ? r : null;
        }
        static string Compose(string j)
        {
            var o = new StringBuilder(); int i = 0, n = j.Length;
            while (i < n)
            {
                int l = Cho.IndexOf(j[i]); if (l < 0 || i + 1 >= n || Jung.IndexOf(j[i + 1]) < 0) { o.Append(j[i++]); continue; }
                int v = Jung.IndexOf(j[i + 1]); i += 2; if (i < n && Pair.TryGetValue("" + Jung[v] + j[i], out var vv)) { v = Jung.IndexOf(vv); i++; }
                int t = 0; bool Vow(int k) => k < n && Jung.IndexOf(j[k]) >= 0;
                if (i < n && Jong.IndexOf(j[i]) > 0 && !Vow(i + 1)) { t = Jong.IndexOf(j[i]); i++; if (i < n && Pair.TryGetValue("" + Jong[t] + j[i], out var tt) && Jong.IndexOf(tt) > 0 && !Vow(i + 1)) { t = Jong.IndexOf(tt); i++; } }
                o.Append((char)(0xAC00 + (l * 21 + v) * 28 + t));
            }
            return o.ToString();
        }
        /// <summary>한글 자판으로 친 영어. 홀로 선 자모가 없으면 (제대로 된 한글이면) null</summary>
        public static string ToLatin(string s)
        {
            bool stray = false; var o = new StringBuilder(); string Un(char c) { foreach (var p in Pair) if (p.Value == c) return p.Key; return c.ToString(); }
            void K(string jamo) { foreach (char c in jamo) { int i = KoKeys.IndexOf(c); if (i >= 0) o.Append(EnKeys[i]); } }
            foreach (char c in s)
            {
                if (c >= 0x3131 && c <= 0x3163) { if (c >= 0x314F) stray = true; K(Un(c)); }
                else if (c >= 0xAC00 && c <= 0xD7A3) { int x = c - 0xAC00; K(Cho[x / 588].ToString()); K(Un(Jung[x % 588 / 28])); if (x % 28 > 0) K(Un(Jong[x % 28])); }
                else o.Append(c);
            }
            return stray && o.Length > 1 ? o.ToString().ToLowerInvariant() : null;
        }

        // ── 순서: 기호 < 숫자(크기로) < 글자(대소문자 같이) < 한글 … ──
        static readonly byte[] W = MakeW(); static byte[] MakeW() { var t = new byte[256]; int k = 1; for (int i = 1; i < 128; i++) if (!(i >= '0' && i <= '9' || i >= 'a' && i <= 'z' || i >= 'A' && i <= 'Z')) t[i] = (byte)k++; for (int i = 0; i < 10; i++) t['0' + i] = 72; for (int i = 0; i < 26; i++) t['a' + i] = t['A' + i] = (byte)(100 + i); for (int i = 128; i < 256; i++) t[i] = (byte)i; return t; }
        public static int Cmp(byte* a, byte* b)
        {
            if (a == b) return 0; byte* a0 = a, b0 = b;
            while (true)
            {
                int x = W[*a], y = W[*b]; if (x != y) return x < y ? -1 : 1; if (x == 0) break;
                if (x == 72)
                {
                    while (*a == '0') a++; while (*b == '0') b++; byte* p = a, q = b; while (W[*p] == 72) p++; while (W[*q] == 72) q++;
                    if (p - a != q - b) return p - a < q - b ? -1 : 1; while (a < p) { if (*a != *b) return *a < *b ? -1 : 1; a++; b++; } continue;
                }
                a++; b++;
            }
            a = a0; b = b0; while (*a == *b && *a != 0) { a++; b++; } return *a - *b;
        }
        /// <summary>Cmp 와 같은 순서의 앞 8바이트 열쇠 (같으면 Cmp 로)</summary>
        public static ulong Key(byte* a)
        {
            ulong k = 0; int n = 0; void Add(ref ulong kk, ref int nn, int v) { if (nn < 8) { kk = kk << 8 | (byte)v; nn++; } }
            while (n < 8 && *a != 0)
            {
                if (W[*a] != 72) { Add(ref k, ref n, W[*a++]); continue; }
                while (*a == '0') a++; byte* p = a; while (W[*p] == 72) p++; Add(ref k, ref n, 72 + (int)Math.Min(27, p - a)); if (p - a >= 27) break; while (a < p) Add(ref k, ref n, *a++);
            }
            return k << (8 - n) * 8;
        }
    }
}

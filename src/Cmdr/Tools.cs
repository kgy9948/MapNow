// 파일 도구의 알맹이 (화면 없음): 이름 여러 개 바꾸기 · 글 파일 · 체크섬 · 찾기 · 중복 · 폴더 비교 · 그림 · 소리 정보
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace MapNow
{
    // ═══════════ 이름 ═══════════
    public static class NameTool
    {
        /// <summary>한 번에 고치는 이름 바꾸기 (확장자는 따로). 결과는 새 전체 이름</summary>
        public static readonly (string id, string title, Func<string, string, string> f)[] Quick =
        {
            ("upper", "모두 대문자", (b, e) => J(b.ToUpper(), e.ToUpper())), ("lower", "모두 소문자", (b, e) => J(b.ToLower(), e.ToLower())),
            ("title", "낱말 첫 글자만 대문자", (b, e) => J(Title(b), e)), ("nameupper", "이름만 대문자", (b, e) => J(b.ToUpper(), e)), ("namelower", "이름만 소문자", (b, e) => J(b.ToLower(), e)),
            ("extupper", "확장자만 대문자", (b, e) => J(b, e.ToUpper())), ("extlower", "확장자만 소문자", (b, e) => J(b, e.ToLower())),
            ("us2sp", "_ 를 빈칸으로", (b, e) => J(b.Replace('_', ' '), e)), ("sp2us", "빈칸을 _ 로", (b, e) => J(b.Replace(' ', '_'), e)), ("dot2sp", ". 을 빈칸으로", (b, e) => J(b.Replace('.', ' '), e)), ("sp2dot", "빈칸을 . 으로", (b, e) => J(b.Replace(' ', '.'), e)),
            ("dash2sp", "- 를 빈칸으로", (b, e) => J(b.Replace('-', ' '), e)), ("sp2dash", "빈칸을 - 로", (b, e) => J(b.Replace(' ', '-'), e)), ("us2dot", "_ 를 . 으로", (b, e) => J(b.Replace('_', '.'), e)), ("dot2us", ". 을 _ 로", (b, e) => J(b.Replace('.', '_'), e)),
            ("tidy", "보기 좋게 정리", (b, e) => J(Title(Regex.Replace(b.Replace('_', ' ').Replace('.', ' '), @"\s+", " ").Trim().ToLower()), e.ToLower())),
        };
        static string J(string b, string e) => e.Length > 0 ? b + "." + e : b;
        static string Title(string s) => Regex.Replace(s, @"(^|[\s_\-\.\(\[])(\p{L})", m => m.Groups[1].Value + m.Groups[2].Value.ToUpper());
        public static (string b, string e) Split(string n, bool dir) { int i = dir ? -1 : n.LastIndexOf('.'); return i > 0 && i < n.Length - 1 ? (n.Substring(0, i), n.Substring(i + 1)) : (n, ""); }

        public sealed class Rule { public string Name = "[N]", Ext = "[E]", Find = "", With = ""; public bool Regex, CaseSens, All = true; public int Where; public int Case; public int Start = 1, Step = 1, Digits = 1; }
        /// <summary>
        /// 무늬: [N] 이름 · [N2-5] 이름의 2~5번째 글자 · [N-3] 끝 3글자 · [E] 확장자 · [C] 번호 · [P] 폴더 이름 · [Y][M][D][h][m][s] 수정 날짜 · [T] 지금 날짜 · [S] 크기(바이트)
        /// </summary>
        public static string Apply(Rule r, string name, bool dir, DateTime t, long size, string parent, int index)
        {
            var (b, e) = Split(name, dir);
            string Exp(string pat) => System.Text.RegularExpressions.Regex.Replace(pat, @"\[([A-Za-z])(-?\d+)?(?:-(\d+))?(?::(\d+))?\]", m =>
            {
                string k = m.Groups[1].Value, src = k == "N" ? b : k == "E" ? e : k == "P" ? parent : null;
                if (src != null)
                {
                    if (!m.Groups[2].Success) return src; int a = int.Parse(m.Groups[2].Value); if (a < 0) return src.Length <= -a ? src : src.Substring(src.Length + a);
                    int z = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : a; a = Math.Max(1, a); return a > src.Length ? "" : src.Substring(a - 1, Math.Max(0, Math.Min(src.Length, z) - a + 1));
                }
                switch (k)
                {
                    case "C": return (r.Start + (long)index * r.Step).ToString().PadLeft(m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : r.Digits, '0');
                    case "Y": return t.ToString("yyyy"); case "M": return t.ToString("MM"); case "D": return t.ToString("dd"); case "h": return t.ToString("HH"); case "m": return t.ToString("mm"); case "s": return t.ToString("ss");
                    case "T": return DateTime.Now.ToString("yyyy-MM-dd"); case "S": return size < 0 ? "" : size.ToString();
                }
                return m.Value;
            });
            string nb = Exp(r.Name), ne = dir ? "" : Exp(r.Ext);
            if (r.Find.Length > 0)
            {
                var opt = r.CaseSens ? RegexOptions.None : RegexOptions.IgnoreCase; var rx = new Regex(r.Regex ? r.Find : System.Text.RegularExpressions.Regex.Escape(r.Find), opt | RegexOptions.CultureInvariant); string w = r.Regex ? r.With : r.With.Replace("$", "$$");
                string R(string x) => r.All ? rx.Replace(x, w) : rx.Replace(x, w, 1);
                if (r.Where == 0) { var j = Split(R(J(nb, ne)), dir); nb = j.b; ne = j.e; } else if (r.Where == 1) nb = R(nb); else ne = R(ne);
            }
            switch (r.Case)
            {
                case 1: nb = nb.ToLower(); ne = ne.ToLower(); break; case 2: nb = nb.ToUpper(); ne = ne.ToUpper(); break; case 3: nb = nb.ToLower(); break; case 4: nb = nb.ToUpper(); break;
                case 5: ne = ne.ToLower(); break; case 6: ne = ne.ToUpper(); break; case 7: nb = Title(nb.ToLower()); break; case 8: nb = nb.Length > 0 ? char.ToUpper(nb[0]) + nb.Substring(1).ToLower() : nb; break;
            }
            return J(nb, ne);
        }
        public static readonly string[] Cases = { "그대로", "모두 소문자", "모두 대문자", "이름만 소문자", "이름만 대문자", "확장자만 소문자", "확장자만 대문자", "낱말 첫 글자 대문자", "첫 글자만 대문자" };
        public static string Bad(string n) => n.Length == 0 || n.Trim('.', ' ').Length == 0 ? "빈 이름" : n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "쓸 수 없는 글자" : n.EndsWith(".") || n.EndsWith(" ") ? "끝에 점 · 빈칸" : Regex.IsMatch(n, @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase) ? "Windows 예약 이름" : null;

        /// <summary>바꿀 목록 검사: 줄마다 문제 (없으면 null)</summary>
        public static string[] Check(IList<(string path, string name)> l)
        {
            var r = new string[l.Count]; var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var from = new HashSet<string>(l.Where(x => !string.Equals(Path.GetFileName(x.path), x.name, StringComparison.OrdinalIgnoreCase)).Select(x => x.path), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < l.Count; i++)
            {
                r[i] = Bad(l[i].name); if (r[i] != null) continue; string d = Path.Combine(Path.GetDirectoryName(l[i].path), l[i].name);
                if (seen.TryGetValue(d, out int j)) { r[i] = "같은 이름이 둘"; r[j] = r[j] ?? "같은 이름이 둘"; } else seen[d] = i;
                if (r[i] == null && !string.Equals(d, l[i].path, StringComparison.OrdinalIgnoreCase) && Native.Exists(d) && !from.Contains(d)) r[i] = "이미 있는 이름";
            }
            return r;
        }
        /// <summary>두 단계로 바꿈 (a→b, b→a 처럼 서로 맞바꿔도 됨). 되돌리기용 (지금 경로, 옛 이름) 목록을 돌려줌</summary>
        public static List<(string path, string old)> Run(IList<(string path, string name)> l, List<string> errors)
        {
            var todo = l.Where(x => Path.GetFileName(x.path) != x.name).OrderByDescending(x => x.path.Length).ToList(); var mid = new List<(string tmp, string src, string dst)>(); var undo = new List<(string, string)>();
            // 새 이름이 비어 있는 것은 바로 바꿈 (a→b, b→c 처럼 앞이 비워지면 이어서). 서로 맞물린 것만 잠깐 다른 이름을 거침: 도중에 꺼져도 이름 없는 파일이 남지 않게
            for (bool more = true; more;) { more = false; foreach (var x in todo.ToList()) { string to = Path.Combine(Path.GetDirectoryName(x.path), x.name); if (!string.Equals(to, x.path, StringComparison.OrdinalIgnoreCase) && Native.Exists(to)) continue; todo.Remove(x); if (Native.MoveFileExW(Native.L(x.path), Native.L(to), 0)) { undo.Add((to, Path.GetFileName(x.path))); more = true; } else errors.Add(Native.Err(null, x.path).Message); } }
            var from = new HashSet<string>(todo.Select(x => x.path), StringComparer.OrdinalIgnoreCase); foreach (var x in todo.ToList()) { string to = Path.Combine(Path.GetDirectoryName(x.path), x.name); if (from.Contains(to)) continue; errors.Add(I18n.F("이미 있음: {0}", to)); todo.Remove(x); }
            foreach (var (p, n) in todo)
            {
                string dir = Path.GetDirectoryName(p), tmp = Path.Combine(dir, "~mn" + Guid.NewGuid().ToString("N").Substring(0, 12));
                if (Native.MoveFileExW(Native.L(p), Native.L(tmp), 0)) mid.Add((tmp, p, Path.Combine(dir, n))); else errors.Add(Native.Err(null, p).Message);
            }
            foreach (var (tmp, src, dst) in mid)
                if (!Native.Exists(dst) && Native.MoveFileExW(Native.L(tmp), Native.L(dst), 0)) undo.Add((dst, Path.GetFileName(src)));
                else { errors.Add(I18n.F("이미 있음: {0}", dst)); Native.MoveFileExW(Native.L(tmp), Native.L(Native.Exists(src) ? Engine.Unique(src) : src), 0); }
            return undo;
        }
    }

    // ═══════════ 글 파일 ═══════════
    public static class TextTool
    {
        public sealed class Doc { public string Text; public Encoding Enc; public bool Bom; public string EncName; }
        public static Doc Load(string path, int max = int.MaxValue) { byte[] b; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b = new byte[(int)Math.Min(max, f.Length)]; int n = 0, r; while (n < b.Length && (r = f.Read(b, n, b.Length - n)) > 0) n += r; if (n < b.Length) Array.Resize(ref b, n); } return Decode(b, b.Length >= max); }
        public static Doc Decode(byte[] b, bool cut = false)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return new Doc { Enc = new UTF8Encoding(true), Bom = true, Text = Encoding.UTF8.GetString(b, 3, b.Length - 3), EncName = "UTF-8 BOM" };
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return new Doc { Enc = new UnicodeEncoding(false, true), Bom = true, Text = Encoding.Unicode.GetString(b, 2, b.Length - 2), EncName = "UTF-16 LE" };
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return new Doc { Enc = new UnicodeEncoding(true, true), Bom = true, Text = Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2), EncName = "UTF-16 BE" };
            int n = b.Length; if (cut) { int k = 0; while (k < 3 && n > 0 && (b[n - 1] & 0xC0) == 0x80) { n--; k++; } if (n > 0 && b[n - 1] >= 0xC0) n--; }
            try { return new Doc { Enc = new UTF8Encoding(false), Text = new UTF8Encoding(false, true).GetString(b, 0, n), EncName = "UTF-8" }; }
            catch (DecoderFallbackException) { var e = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage > 0 ? CultureInfo.CurrentCulture.TextInfo.ANSICodePage : 1252); return new Doc { Enc = e, Text = e.GetString(b), EncName = "ANSI " + e.CodePage }; }
        }
        public static bool Binary(byte[] b, int n) { int z = 0; if (n >= 2 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF)) return false; for (int i = 0; i < Math.Min(n, 8000); i++) if (b[i] == 0) z++; return z > 0; }
        /// <summary>원본과 같은 폴더의 임시 파일에 다 쓴 뒤 바꿈 (중간에 멈춰도 원본이 남음)</summary>
        public static void Save(string path, string text, Encoding enc, bool backup)
        {
            string tmp = path + ".mapnow~"; File.WriteAllText(tmp, text, enc); var at = File.GetAttributes(path); File.SetAttributes(path, FileAttributes.Normal);
            if (backup) File.Copy(path, path + ".bak", true);
            if (!Native.MoveFileExW(Native.L(tmp), Native.L(path), Native.MOVEFILE_REPLACE_EXISTING)) throw Native.Err(null, path); File.SetAttributes(path, at);
        }
        public static string Eol(string s, string eol) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", eol);
        public static string Tabs(string s, int n) => string.Join("\n", s.Split('\n').Select(l => { var b = new StringBuilder(); foreach (var c in l) if (c == '\t') b.Append(' ', n - b.Length % n); else b.Append(c); return b.ToString(); }));

        public sealed class SortOpt { public int By; public bool Reverse, IgnoreCase = true, Trim, Dedup, Blank; public int Head, Tail, From, Len; public char Sep = '\0'; public int Item = 1; }
        /// <summary>줄 정렬: By 0 글자 · 1 자연 순서 · 2 숫자 · 3 날짜</summary>
        public static string SortLines(string s, SortOpt o)
        {
            string eol = s.Contains("\r\n") ? "\r\n" : "\n"; bool end = s.EndsWith("\n"); var l = s.Replace("\r\n", "\n").Split('\n').ToList(); if (end) l.RemoveAt(l.Count - 1);
            var head = l.Take(o.Head).ToList(); var tail = l.Skip(Math.Max(o.Head, l.Count - o.Tail)).ToList(); IEnumerable<string> m = l.Skip(o.Head).Take(Math.Max(0, l.Count - o.Head - o.Tail)); if (o.Blank) m = m.Where(x => x.Trim().Length > 0);
            string K(string x) { if (o.Sep != '\0') { var p = x.Split(o.Sep); x = o.Item <= p.Length ? p[o.Item - 1] : ""; } if (o.From > 0) x = x.Length > o.From ? x.Substring(o.From) : ""; if (o.Len > 0 && x.Length > o.Len) x = x.Substring(0, o.Len); return o.Trim ? x.TrimStart() : x; }
            Comparison<string> c;
            if (o.By == 2) { double N(string x) => double.TryParse(Regex.Match(x, @"-?\d+([.,]\d+)?").Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : double.MaxValue; c = (a, b) => N(a).CompareTo(N(b)); }
            else if (o.By == 3) { DateTime D(string x) => DateTime.TryParse(x.Trim(), out var d) ? d : DateTime.MaxValue; c = (a, b) => D(a).CompareTo(D(b)); }
            else if (o.By == 1) c = (a, b) => NameOrder.I.Compare(a, b); else c = (a, b) => string.Compare(a, b, o.IgnoreCase ? StringComparison.CurrentCultureIgnoreCase : StringComparison.CurrentCulture);
            var r = m.Select((x, i) => (x, k: K(x), i)).ToList(); r.Sort((a, b) => { int v = c(a.k, b.k); if (o.Reverse) v = -v; return v != 0 ? v : a.i.CompareTo(b.i); }); m = r.Select(x => x.x); if (o.Dedup) m = m.Distinct(o.IgnoreCase ? StringComparer.CurrentCultureIgnoreCase : StringComparer.CurrentCulture);
            return string.Join(eol, head.Concat(m).Concat(tail)) + (end ? eol : "");
        }
        public static string Xml(string s, bool compact)
        {
            var d = new System.Xml.XmlDocument { XmlResolver = null, PreserveWhitespace = false }; d.LoadXml(s); var sb = new StringBuilder(); var st = new System.Xml.XmlWriterSettings { Indent = !compact, IndentChars = "  ", OmitXmlDeclaration = !(d.FirstChild is System.Xml.XmlDeclaration) };
            using (var sw = new Utf8Sw(sb)) using (var w = System.Xml.XmlWriter.Create(sw, st)) d.Save(w); return sb.ToString();
        }
        sealed class Utf8Sw : StringWriter { public Utf8Sw(StringBuilder b) : base(b) { } public override Encoding Encoding => Encoding.UTF8; }
        /// <summary>JSON 정리 — 값은 글자 그대로 두고 빈칸만 바꿈 (큰 수 · 순서가 달라지지 않음)</summary>
        public static string Json(string s, bool compact)
        {
            var b = new StringBuilder(); int lv = 0, i = 0; var st = new Stack<char>(); void NL() { if (!compact) { b.Append("\n"); b.Append(' ', lv * 2); } }
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '"') { int j = i + 1; while (j < s.Length && s[j] != '"') j += s[j] == '\\' ? 2 : 1; if (j >= s.Length) throw new FormatException(I18n.F("따옴표가 닫히지 않음 (위치 {0})", i)); b.Append(s, i, j - i + 1); i = j + 1; continue; }
                if (c == '{' || c == '[') { b.Append(c); st.Push(c); int j = i + 1; while (j < s.Length && char.IsWhiteSpace(s[j])) j++; if (j < s.Length && (s[j] == '}' || s[j] == ']')) { if ((c == '{') != (s[j] == '}')) throw new FormatException(I18n.F("괄호 짝이 맞지 않음 (위치 {0})", j)); b.Append(s[j]); st.Pop(); i = j + 1; continue; } lv++; NL(); i++; continue; }
                if (c == '}' || c == ']') { if (st.Count == 0 || (st.Pop() == '{') != (c == '}')) throw new FormatException(I18n.F("괄호 짝이 맞지 않음 (위치 {0})", i)); lv--; NL(); b.Append(c); i++; continue; }
                if (c == ',') { b.Append(c); NL(); i++; continue; } if (c == ':') { b.Append(compact ? ":" : ": "); i++; continue; }
                int k = i; while (k < s.Length && !char.IsWhiteSpace(s[k]) && ",:{}[]\"".IndexOf(s[k]) < 0) k++; var w = s.Substring(i, k - i); if (w != "true" && w != "false" && w != "null" && !double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) throw new FormatException(I18n.F("알 수 없는 값 '{0}' (위치 {1})", w, i)); b.Append(w); i = k;
            }
            if (st.Count > 0) throw new FormatException(I18n.T("괄호가 닫히지 않음")); return b.ToString();
        }
    }

    // ═══════════ 체크섬 ═══════════
    public static class Sum
    {
        public static readonly string[] Kinds = { "CRC32", "MD5", "SHA1", "SHA256", "SHA512", "xxHash64" };
        public static string ExtOf(string k) => k == "CRC32" ? ".sfv" : "." + k.ToLowerInvariant();
        public static unsafe string Of(string path, string kind, CancellationToken ct, Action<long> prog = null)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
            {
                var b = new byte[1 << 20]; int n;
                if (kind == "CRC32" || kind == "xxHash64") { IHasher h = Hashes.New(kind == "CRC32" ? "crc32" : "xxhash"); while ((n = f.Read(b, 0, b.Length)) > 0) { ct.ThrowIfCancellationRequested(); fixed (byte* p = b) h.Update(p, n); prog?.Invoke(n); } return h.Final().ToString(kind == "CRC32" ? "x8" : "x16"); }
                using (var h = kind == "MD5" ? MD5.Create() : kind == "SHA1" ? (HashAlgorithm)SHA1.Create() : kind == "SHA512" ? SHA512.Create() : SHA256.Create()) { while ((n = f.Read(b, 0, b.Length)) > 0) { ct.ThrowIfCancellationRequested(); h.TransformBlock(b, 0, n, b, 0); prog?.Invoke(n); } h.TransformFinalBlock(b, 0, 0); return string.Concat(h.Hash.Select(x => x.ToString("x2"))); }
            }
        }
        public static string KindByLength(string hex) => hex.Length == 8 ? "CRC32" : hex.Length == 32 ? "MD5" : hex.Length == 40 ? "SHA1" : hex.Length == 64 ? "SHA256" : hex.Length == 128 ? "SHA512" : hex.Length == 16 ? "xxHash64" : null;
        /// <summary>체크섬 파일 읽기: (이름, 값, 종류). "값 *이름" · "이름 값"(sfv) · "MD5 (이름) = 값" 모두</summary>
        public static List<(string name, string sum, string kind)> Parse(string file)
        {
            var r = new List<(string, string, string)>();
            foreach (var l0 in TextTool.Load(file).Text.Replace("\r", "").Split('\n'))
            {
                var l = l0.Trim(); if (l.Length == 0 || l[0] == ';' || l[0] == '#') continue; Match_ m;
                if ((m = Rx(l, @"^([0-9a-fA-F]{8,128})\s+\*?(.+)$")) != null && KindByLength(m.A) != null) r.Add((m.B, m.A.ToLowerInvariant(), KindByLength(m.A)));
                else if ((m = Rx(l, @"^\w[\w-]*\s*\((.+)\)\s*=\s*([0-9a-fA-F]+)$")) != null || (m = Rx(l, @"^(.+?)\s+([0-9a-fA-F]{8,128})$")) != null) { var k = KindByLength(m.B); if (k != null) r.Add((m.A, m.B.ToLowerInvariant(), k)); }
            }
            return r;
        }
        sealed class Match_ { public string A, B; }
        static Match_ Rx(string s, string p) { var m = Regex.Match(s, p); return m.Success ? new Match_ { A = m.Groups[1].Value, B = m.Groups[2].Value } : null; }
        public static string Line(string kind, string name, string sum) => kind == "CRC32" ? name + " " + sum.ToUpperInvariant() : sum + " *" + name;
        /// <summary>두 파일이 같은지 (다르면 처음 다른 자리, 같으면 -1)</summary>
        public static long FirstDiff(string a, string b, CancellationToken ct, Action<long> prog = null)
        {
            using (var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)) using (var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            {
                var p = new byte[1 << 18]; var q = new byte[1 << 18]; long pos = 0;
                int Fill(Stream s, byte[] d) { int n = 0, r; while (n < d.Length && (r = s.Read(d, n, d.Length - n)) > 0) n += r; return n; }
                while (true) { ct.ThrowIfCancellationRequested(); int n = Fill(x, p), m = Fill(y, q), k = Math.Min(n, m); for (int i = 0; i < k; i++) if (p[i] != q[i]) return pos + i; if (n != m) return pos + k; if (n == 0) return -1; pos += n; prog?.Invoke(n); }
            }
        }
    }

    // ═══════════ 찾기 ═══════════
    public sealed class FindSpec
    {
        public List<string> Roots = new List<string>(); public string Name = "", Exclude = "", Text = "", Hex = ""; public bool NameCase, TextCase, Word, TextRegex, Not, Archives, Dirs = true, Files = true, SkipBinary; public int Depth = -1, Max = 100000;
        /// <summary>온라인에만 있어 안을 보지 않은 파일 수</summary>
        public int Skipped; /// <summary>안을 볼 수 없던 압축 파일 수 (암호 · 깨짐)</summary>
        public int Shut; public long MinSize = -1, MaxSize = -1; public DateTime? From, To; public uint AttrOn, AttrOff;
    }
    public static class Finder
    {
        public static void Run(FindSpec s, Action<VItem> hit, Action<string, int> prog, CancellationToken ct)
        {
            var nm = Match.Compile(s.Name, true, !s.NameCase); var ex = s.Exclude.Trim().Length > 0 ? Match.Compile(s.Exclude, false) : null; var ctl = s.Text.Length > 0 || s.Hex.Length > 0 ? new Content(s) : null; int found = 0, seen = 0;
            using (var q = new BlockingCollection<VItem>(4096)) using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                void Hit(VItem v) { lock (q) { if (found >= s.Max) return; found++; hit(v); if (found >= s.Max) stop.Cancel(); } }
                var ws = ctl == null ? new Task[0] : Enumerable.Range(0, Math.Max(2, Math.Min(8, Environment.ProcessorCount))).Select(_ => Task.Factory.StartNew(() => { try { foreach (var v in q.GetConsumingEnumerable(stop.Token)) { bool ok = false; if (Cloud.Online(v.Attr)) { Interlocked.Increment(ref s.Skipped); continue; } try { ok = ctl.In(v.Path, stop.Token); } catch (OperationCanceledException) { throw; } catch { continue; } if (ok != s.Not) Hit(v); } } catch (OperationCanceledException) { } }, TaskCreationOptions.LongRunning)).ToArray();
                try
                {
                    foreach (var root in s.Roots.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        var st = new Stack<(string p, int d)>(); st.Push((root, 0));
                        while (st.Count > 0)
                        {
                            stop.Token.ThrowIfCancellationRequested(); var (p, d) = st.Pop(); if ((++seen & 31) == 0) prog?.Invoke(p, found); List<VItem> l;
                            try { l = Native.List(p).Select(x => Vfs.From(p, x)).ToList(); } catch (IOException) { continue; }
                            foreach (var v in l)
                            {
                                if (ex != null && ex(v.Name)) continue; if (v.Dir && !v.Link && (s.Depth < 0 || d < s.Depth)) st.Push((v.Path, d + 1));
                                if (Ok(v)) { if (ctl != null) { if (!v.Dir) q.Add(v, stop.Token); } else Hit(v); }
                                if (s.Archives && !v.Dir && !Cloud.Online(v.Attr) && ZipNow.Archive.OpenExts.Any(e => v.Name.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                                    try { foreach (var e in ZipNow_(v.Path, s)) { stop.Token.ThrowIfCancellationRequested(); var n = e.Path; var x = new VItem { Name = n.Substring(n.LastIndexOf('/') + 1), Path = "arc:" + v.Path + "|" + n, Dir = e.IsDir, Size = e.IsDir ? -1 : e.USize, Time = e.Time }; if (ctl == null && Ok(x)) Hit(x); } } catch (OperationCanceledException) { throw; } catch (Exception) { Interlocked.Increment(ref s.Shut); }
                            }
                        }
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                finally { q.CompleteAdding(); }
                try { Task.WaitAll(ws); } catch (AggregateException) { }
                ct.ThrowIfCancellationRequested(); prog?.Invoke(null, found);
            }
            List<ZipNow.ZEntry> ZipNow_(string p, FindSpec f) { var a = ZipNow.Archive.Open(p, null); if (a.Broken != null) Interlocked.Increment(ref f.Shut); return a.Entries; }
            bool Ok(VItem v)
            {
                if (v.Dir ? !s.Dirs : !s.Files) return false; if (!nm(v.Name)) return false; if (v.Dir && (s.MinSize >= 0 || s.MaxSize >= 0)) return false;
                if (s.MinSize >= 0 && v.Size < s.MinSize || s.MaxSize >= 0 && v.Size > s.MaxSize) return false; if (s.From != null && v.Time < s.From || s.To != null && v.Time > s.To) return false; return (v.Attr & s.AttrOn) == s.AttrOn && (v.Attr & s.AttrOff) == 0;
            }
        }

        /// <summary>파일 내용 찾기: 글자는 UTF-8 · UTF-16 · ANSI 로 한꺼번에, 16진은 그대로. 큰 파일도 조각으로 읽음</summary>
        sealed class Content
        {
            readonly List<byte[]> _pats = new List<byte[]>(); readonly Regex _rx; readonly bool _ci, _skipBin; readonly int _max;
            public Content(FindSpec s)
            {
                _skipBin = s.SkipBinary;
                if (s.Hex.Length > 0) { var h = new string(s.Hex.Where(Uri.IsHexDigit).ToArray()); if (h.Length < 2 || h.Length % 2 == 1) throw new FormatException(I18n.T("16진수 자리가 맞지 않습니다.")); _pats.Add(Enumerable.Range(0, h.Length / 2).Select(i => Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray()); }
                else if (s.TextRegex || s.Word) _rx = new Regex(s.TextRegex ? s.Text : @"(?<!\w)" + Regex.Escape(s.Text) + @"(?!\w)", (s.TextCase ? 0 : RegexOptions.IgnoreCase) | RegexOptions.Multiline | RegexOptions.CultureInvariant);
                else { _ci = !s.TextCase; string t = _ci ? s.Text.ToLowerInvariant() : s.Text; foreach (var e in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.Default }) { var b = e.GetBytes(t); if (!_pats.Any(p => p.SequenceEqual(b))) _pats.Add(b); } if (_ci && t.Any(c => c > 127 && char.ToUpperInvariant(c) != c)) { _rx = new Regex(Regex.Escape(s.Text), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); _pats.Clear(); } }
                _max = _pats.Count > 0 ? _pats.Max(p => p.Length) : 0;
            }
            public bool In(string path, CancellationToken ct)
            {
                if (_rx != null) { if (new FileInfo(path).Length > 256L << 20) return false; var b0 = File.ReadAllBytes(path); if (_skipBin && TextTool.Binary(b0, b0.Length)) return false; return _rx.IsMatch(TextTool.Decode(b0).Text); }
                var buf = new byte[(1 << 20) + _max]; int keep = 0; bool first = true;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested(); int r = f.Read(buf, keep, 1 << 20); if (r <= 0) return false; int n = keep + r; if (first && _skipBin && TextTool.Binary(buf, n)) return false; first = false;
                        if (_ci) for (int i = keep; i < n; i++) if (buf[i] >= 'A' && buf[i] <= 'Z') buf[i] += 32;
                        foreach (var p in _pats) if (IndexOf(buf, n, p) >= 0) return true;
                        keep = Math.Min(n, _max - 1); Buffer.BlockCopy(buf, n - keep, buf, 0, keep);
                    }
            }
            static int IndexOf(byte[] b, int n, byte[] p) { int e = n - p.Length; int i = 0; while (i <= e) { i = Array.IndexOf(b, p[0], i, e - i + 1); if (i < 0) return -1; int k = 1; while (k < p.Length && b[i + k] == p[k]) k++; if (k == p.Length) return i; i++; } return -1; }
        }

        /// <summary>같은 파일 묶음: 크기 → 앞부분 → 전체 해시 순으로 좁힘</summary>
        public static List<List<VItem>> Duplicates(IList<VItem> files, bool byName, bool byContent, Action<long, long> prog, CancellationToken ct)
        {
            IEnumerable<List<VItem>> g = files.Where(f => !f.Dir && f.Size > 0).GroupBy(f => (byContent ? f.Size : 0) + "|" + (byName ? f.Name.ToLowerInvariant() : "")).Where(x => x.Count() > 1).Select(x => x.ToList());
            g = g.Select(Once).Where(x => x.Count > 1); if (!byContent) return g.ToList(); g = g.Select(x => x.Where(f => !Cloud.Online(f.Attr)).ToList()).Where(x => x.Count > 1); long done = 0; var first = g.ToList(); long total = first.Sum(x => x.Sum(y => Math.Min(y.Size, 65536)));
            var second = new ConcurrentBag<List<VItem>>();
            Parallel.ForEach(first, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, l => { foreach (var k in l.GroupBy(f => { var h = Head(f.Path); Interlocked.Add(ref done, Math.Min(f.Size, 65536)); prog?.Invoke(done, total); return h; }).Where(x => x.Key != null && x.Count() > 1)) second.Add(k.ToList()); });
            var res = new ConcurrentBag<List<VItem>>(); done = 0; total = second.Sum(x => x.Sum(y => y.Size));
            Parallel.ForEach(second, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, l => { if (l[0].Size <= 65536) { res.Add(l); return; } foreach (var k in l.GroupBy(f => { try { return Sum.Of(f.Path, "SHA1", ct, n => prog?.Invoke(Interlocked.Add(ref done, n), total)); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }).Where(x => x.Key != null && x.Count() > 1)) res.Add(k.ToList()); });
            return res.OrderByDescending(l => l[0].Size * (l.Count - 1)).ToList();
        }
        /// <summary>한 파일이 두 번 나온 것(겹친 폴더 · 연결 너머 · 하드 링크)은 하나로: 저와 같다고 지우면 하나뿐인 것을 잃음</summary>
        static List<VItem> Once(List<VItem> l) { var had = new HashSet<string>(StringComparer.OrdinalIgnoreCase); return l.Where(v => had.Add(Vfs.KindOf(v.Path) == Place.Local ? Native.Id(v.Path) ?? v.Path : v.Path)).ToList(); }
        static string Head(string p) { try { using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var h = SHA1.Create()) { var b = new byte[65536]; int n = 0, r; while (n < b.Length && (r = f.Read(b, n, b.Length - n)) > 0) n += r; return Convert.ToBase64String(h.ComputeHash(b, 0, n)); } } catch { return null; } }
    }

    // ═══════════ 폴더 비교 · 맞추기 ═══════════
    public enum DiffKind { Same, LeftOnly, RightOnly, LeftNewer, RightNewer, Different }
    public sealed class DiffItem { public string Rel; public VItem L, R; public DiffKind Kind; /// <summary>1 = 오른쪽으로, -1 = 왼쪽으로, 0 = 그대로, 2 = 오른쪽 지우기, -2 = 왼쪽 지우기</summary>
        public int Act; public bool Dir => (L ?? R).Dir; }
    public static class FolderDiff
    {
        /// <summary>두 폴더를 하위까지 비교. content = 크기가 같으면 내용까지</summary>
        public static List<DiffItem> Compare(string l, string r, bool sub, bool content, string filter, Action<string> prog, CancellationToken ct)
        {
            var res = new List<DiffItem>(); var m = Match.Compile(filter); Walk(l, r, "");
            void Walk(string a, string b, string rel)
            {
                ct.ThrowIfCancellationRequested(); prog?.Invoke(rel);
                Dictionary<string, VItem> Get(string p) { var d = new Dictionary<string, VItem>(StringComparer.OrdinalIgnoreCase); if (p != null) foreach (var v in Vfs.List(p, ct)) if (v.Dir || m(v.Name)) d[v.Name] = v; return d; }
                var x = Get(a); var y = Get(b);
                foreach (var n in x.Keys.Union(y.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(k => k, NameOrder.I))
                {
                    x.TryGetValue(n, out var i); y.TryGetValue(n, out var j); string rp = rel.Length > 0 ? rel + "\\" + n : n;
                    if (i != null && j != null && i.Dir && j.Dir) { if (sub && !i.Link && !j.Link) Walk(i.Path, j.Path, rp); continue; }
                    // 한쪽에만 있는 폴더: 하위 폴더를 안 보거나 이름으로 거르는 중이면 통째로 다루지 않음 (비교하지 않은 것까지 지우거나 복사하게 되므로)
                    if ((i ?? j).Dir && (i == null || j == null)) { if (!sub) continue; if (filter?.Trim().Length > 0) { if (!(i ?? j).Link) Walk(i?.Path, j?.Path, rp); continue; } }
                    var d = new DiffItem { Rel = rp, L = i, R = j };
                    if (i == null) d.Kind = DiffKind.RightOnly; else if (j == null) d.Kind = DiffKind.LeftOnly;
                    else if (i.Dir != j.Dir) d.Kind = DiffKind.Different;
                    else { double dt = (i.Time - j.Time).TotalSeconds; bool same = i.Size == j.Size && (content && !Cloud.Online(i.Attr) && !Cloud.Online(j.Attr) ? Vfs.KindOf(i.Path) == Place.Local && Vfs.KindOf(j.Path) == Place.Local && Sum.FirstDiff(i.Path, j.Path, ct) < 0 : Math.Abs(dt) <= 2 || Math.Abs(Math.Abs(dt) - 3600) <= 2); d.Kind = same ? DiffKind.Same : Math.Abs(dt) <= 2 ? DiffKind.Different : dt > 0 ? DiffKind.LeftNewer : DiffKind.RightNewer; }
                    res.Add(d);
                }
            }
            return res;
        }
        /// <summary>mode 0 = 양쪽을 최신으로 · 1 = 오른쪽을 왼쪽과 똑같이 · 2 = 왼쪽을 오른쪽과 똑같이 · 3 = 왼쪽에서 오른쪽으로 더하기만</summary>
        public static void Plan(IEnumerable<DiffItem> l, int mode)
        {
            foreach (var d in l)
                switch (d.Kind)
                {
                    case DiffKind.Same: d.Act = 0; break;
                    case DiffKind.LeftOnly: d.Act = mode == 2 ? -2 : 1; break;
                    case DiffKind.RightOnly: d.Act = mode == 1 ? 2 : mode == 3 ? 0 : -1; break;
                    case DiffKind.LeftNewer: d.Act = mode == 2 ? -1 : 1; break;
                    case DiffKind.RightNewer: d.Act = mode == 1 ? 1 : mode == 3 ? 0 : -1; break;
                    default: d.Act = d.L.Dir != d.R.Dir ? 0 : mode == 2 ? -1 : mode == 0 ? 0 : 1; break;
                }
        }
    }

    // ═══════════ 줄 비교 (두 글 파일) ═══════════
    public static class LineDiff
    {
        /// <summary>(왼쪽 줄 번호 또는 -1, 오른쪽 줄 번호 또는 -1, 같은지) — Myers O(ND), 너무 다르면 남은 부분은 바뀐 것으로</summary>
        public static List<(int a, int b, bool same)> Run(string[] a, string[] b)
        {
            int s = 0, ea = a.Length, eb = b.Length; while (s < ea && s < eb && a[s] == b[s]) s++; while (ea > s && eb > s && a[ea - 1] == b[eb - 1]) { ea--; eb--; }
            var r = new List<(int, int, bool)>(); for (int i = 0; i < s; i++) r.Add((i, i, true));
            int n = ea - s, m = eb - s, max = Math.Min(n + m, 6000); var trace = new List<int[]>(); bool ok = n == 0 && m == 0; int off = max + 1; var v = new int[2 * max + 3];
            for (int d = 0; d <= max && !ok; d++)
            {
                trace.Add((int[])v.Clone());
                for (int k = -d; k <= d; k += 2) { int x = k == -d || (k != d && v[off + k - 1] < v[off + k + 1]) ? v[off + k + 1] : v[off + k - 1] + 1, y = x - k; while (x < n && y < m && a[s + x] == b[s + y]) { x++; y++; } v[off + k] = x; if (x >= n && y >= m) { ok = true; break; } }
                if ((long)trace.Count * v.Length > 60_000_000) break;
            }
            var mid = new List<(int, int, bool)>();
            if (ok && trace.Count > 0)
            {
                int x = n, y = m;
                for (int d = trace.Count - 1; d >= 0; d--) { var t = trace[d]; int k = x - y, pk = k == -d || (k != d && t[off + k - 1] < t[off + k + 1]) ? k + 1 : k - 1, px = t[off + pk], py = px - pk; while (x > px && y > py && x > 0 && y > 0) { x--; y--; mid.Add((s + x, s + y, true)); } if (d > 0) { if (x == px) mid.Add((-1, s + --y, false)); else mid.Add((s + --x, -1, false)); } }
                mid.Reverse();
            }
            else if (!ok) { for (int i = 0; i < n; i++) mid.Add((s + i, -1, false)); for (int i = 0; i < m; i++) mid.Add((-1, s + i, false)); }
            // 잇달은 '지움 + 더함' 은 같은 줄에 나란히
            for (int i = 0; i < mid.Count;) { if (mid[i].Item3) { r.Add(mid[i++]); continue; } var L = new List<int>(); var R = new List<int>(); while (i < mid.Count && !mid[i].Item3) { if (mid[i].Item1 >= 0) L.Add(mid[i].Item1); else R.Add(mid[i].Item2); i++; } for (int k = 0; k < Math.Max(L.Count, R.Count); k++) r.Add((k < L.Count ? L[k] : -1, k < R.Count ? R[k] : -1, false)); }
            for (int i = 0; ea + i < a.Length; i++) r.Add((ea + i, eb + i, true)); return r;
        }
    }

    // ═══════════ 그림 ═══════════
    public static class Pic
    {
        public static readonly string[] Out = { "jpg", "png", "bmp", "gif", "tif" };
        public static readonly string[] In = { "jpg", "jpeg", "png", "bmp", "gif", "tif", "tiff", "webp", "heic", "heif", "ico", "jxr", "wdp", "dng", "cr2", "cr3", "nef", "arw", "avif" };
        public static bool Is(VItem v) => Array.IndexOf(In, v.Ext) >= 0;
        static System.Windows.Media.Imaging.BitmapFrame Read(string p, out System.Windows.Media.Imaging.BitmapMetadata meta)
        {
            var ms = new MemoryStream(File.ReadAllBytes(p)); System.Windows.Media.Imaging.BitmapDecoder d;
            try { d = System.Windows.Media.Imaging.BitmapDecoder.Create(ms, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat | System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad); } catch (NotSupportedException) { throw new IOException(I18n.F("이 PC 에 그 그림 형식을 읽는 코덱이 없습니다: {0}", Path.GetExtension(p))); }
            meta = null; try { meta = d.Frames[0].Metadata as System.Windows.Media.Imaging.BitmapMetadata; } catch { } return d.Frames[0];
        }
        public static int Orient(string p) { try { Read(p, out var m); return m != null && m.ContainsQuery("/app1/ifd/{ushort=274}") ? Convert.ToInt32(m.GetQuery("/app1/ifd/{ushort=274}")) : 1; } catch { return 1; } }
        /// <summary>rotate 0 · 90 · 180 · 270, max = 긴 변 (0 = 그대로), pct = 비율(0 = 그대로). 촬영 정보는 JPG → JPG 일 때 남김</summary>
        public static void Convert_(string src, string dst, int rotate, bool flipH, bool flipV, int max, double pct, int quality, bool keepMeta)
        {
            var f = Read(src, out var meta); System.Windows.Media.Imaging.BitmapSource b = f; double k = pct > 0 ? pct / 100 : 1; if (max > 0) k = Math.Min(1.0, 1.0 * max / Math.Max(f.PixelWidth, f.PixelHeight));
            var tg = new System.Windows.Media.TransformGroup(); if (Math.Abs(k - 1) > 0.0001) tg.Children.Add(new System.Windows.Media.ScaleTransform(k, k)); if (flipH || flipV) tg.Children.Add(new System.Windows.Media.ScaleTransform(flipH ? -1 : 1, flipV ? -1 : 1)); if (rotate % 360 != 0) tg.Children.Add(new System.Windows.Media.RotateTransform(rotate));
            if (tg.Children.Count > 0) b = new System.Windows.Media.Imaging.TransformedBitmap(f, tg);
            string e = Path.GetExtension(dst).TrimStart('.').ToLowerInvariant(); System.Windows.Media.Imaging.BitmapEncoder enc;
            switch (e) { case "jpg": case "jpeg": enc = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = quality }; if (b.Format.Masks.Count == 4 || b.Format == System.Windows.Media.PixelFormats.Pbgra32) b = Flat(b); break; case "png": enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); break; case "bmp": enc = new System.Windows.Media.Imaging.BmpBitmapEncoder(); break; case "gif": enc = new System.Windows.Media.Imaging.GifBitmapEncoder(); break; case "tif": case "tiff": enc = new System.Windows.Media.Imaging.TiffBitmapEncoder(); break; default: throw new IOException(I18n.F("지원하지 않는 형식: {0}", e)); }
            System.Windows.Media.Imaging.BitmapMetadata m2 = null; bool jj = Regex.IsMatch(src, @"\.jpe?g$", RegexOptions.IgnoreCase) && e.StartsWith("jp"); if (keepMeta && jj && meta != null) try { m2 = meta.Clone(); if (rotate % 360 != 0 && m2.ContainsQuery("/app1/ifd/{ushort=274}")) m2.SetQuery("/app1/ifd/{ushort=274}", (ushort)1); } catch { m2 = null; }
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b, null, m2, null)); string tmp = dst + ".mapnow~"; using (var o = File.Create(tmp)) enc.Save(o); var t = File.GetLastWriteTimeUtc(src);
            if (!Native.MoveFileExW(Native.L(tmp), Native.L(dst), Native.MOVEFILE_REPLACE_EXISTING)) throw Native.Err(null, dst); File.SetLastWriteTimeUtc(dst, t);
        }
        static System.Windows.Media.Imaging.BitmapSource Flat(System.Windows.Media.Imaging.BitmapSource s)
        {
            var c = new System.Windows.Media.Imaging.FormatConvertedBitmap(s, System.Windows.Media.PixelFormats.Bgra32, null, 0); int w = c.PixelWidth, h = c.PixelHeight; var px = new byte[w * h * 4]; c.CopyPixels(px, w * 4, 0);
            for (int i = 0; i < px.Length; i += 4) { int a = px[i + 3]; for (int k = 0; k < 3; k++) px[i + k] = (byte)((px[i + k] * a + 255 * (255 - a)) / 255); px[i + 3] = 255; }
            return System.Windows.Media.Imaging.BitmapSource.Create(w, h, s.DpiX, s.DpiY, System.Windows.Media.PixelFormats.Bgr32, null, px, w * 4);
        }
        /// <summary>JPG 의 촬영 정보(EXIF · XMP · IPTC · 설명)를 화질 손실 없이 뺌. 뺀 바이트 수</summary>
        public static long Strip(string p, bool keepOrient)
        {
            var b = File.ReadAllBytes(p); if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) throw new IOException(I18n.T("JPG 파일이 아닙니다.")); int ori = keepOrient ? Orient(p) : 1;
            using (var o = new MemoryStream(b.Length))
            {
                o.Write(b, 0, 2); if (ori > 1) { var x = new byte[] { 0xFF, 0xE1, 0, 34, 0x45, 0x78, 0x69, 0x66, 0, 0, 0x4D, 0x4D, 0, 0x2A, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)ori, 0, 0, 0, 0, 0, 0 }; o.Write(x, 0, x.Length); }
                int i = 2; while (i + 4 <= b.Length && b[i] == 0xFF) { int mk = b[i + 1]; if (mk == 0xFF) { i++; continue; } if (mk == 0xDA) break; int len = (b[i + 2] << 8) | b[i + 3]; bool drop = mk == 0xE1 || mk == 0xED || mk == 0xFE; if (!drop) o.Write(b, i, Math.Min(len + 2, b.Length - i)); i += len + 2; }
                o.Write(b, i, b.Length - i); if (o.Length == b.Length && ori <= 1) return 0; var t = File.GetLastWriteTimeUtc(p); File.WriteAllBytes(p + ".mapnow~", o.ToArray()); if (!Native.MoveFileExW(Native.L(p + ".mapnow~"), Native.L(p), Native.MOVEFILE_REPLACE_EXISTING)) throw Native.Err(null, p); File.SetLastWriteTimeUtc(p, t); return b.Length - o.Length;
            }
        }
        /// <summary>EXIF 날짜 자리 (TIFF 구조를 따라가 찾음): 태그 번호 → 파일 안 위치</summary>
        static List<(int tag, int pos)> Dates(byte[] b)
        {
            var r = new List<(int, int)>(); int i = 2;
            while (i + 10 < b.Length && b[i] == 0xFF) { int mk = b[i + 1]; if (mk == 0xDA) break; int len = (b[i + 2] << 8) | b[i + 3]; if (mk == 0xE1 && b[i + 4] == 'E' && b[i + 5] == 'x' && b[i + 6] == 'i' && b[i + 7] == 'f') { Tiff(i + 10, i + 2 + len); break; } i += len + 2; } return r;
            void Tiff(int s, int e)
            {
                bool le = b[s] == 'I'; int U2(int p) => p + 2 > e ? 0 : le ? b[p] | b[p + 1] << 8 : b[p] << 8 | b[p + 1]; int U4(int p) => p + 4 > e ? 0 : le ? b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24 : b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3];
                void Ifd(int off, int depth) { if (off <= 0 || depth > 3 || s + off + 2 > e) return; int n = U2(s + off); for (int k = 0; k < n; k++) { int p = s + off + 2 + k * 12; if (p + 12 > e) return; int tag = U2(p); if (tag == 0x8769) Ifd(U4(p + 8), depth + 1); else if ((tag == 0x132 || tag == 0x9003 || tag == 0x9004) && U2(p + 2) == 2 && U4(p + 4) >= 20) { int q = s + U4(p + 8); if (q > 0 && q + 19 <= e) r.Add((tag, q)); } } }
                Ifd(U4(s + 4), 0);
            }
        }
        public static DateTime? Taken(string p) { try { var b = File.ReadAllBytes(p); foreach (var (_, q) in Dates(b).OrderByDescending(x => x.tag == 0x9003)) if (DateTime.TryParseExact(Encoding.ASCII.GetString(b, q, 19), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, 0, out var d)) return d; } catch { } return null; }
        /// <summary>찍은 날짜를 옮김 (shift) 또는 정함 (set) — 화질 손실 없음. 고친 자리 수</summary>
        public static int SetDates(string p, TimeSpan shift, DateTime? set)
        {
            var b = File.ReadAllBytes(p); int n = 0; foreach (var (_, q) in Dates(b)) { DateTime d; if (set != null) d = set.Value; else if (DateTime.TryParseExact(Encoding.ASCII.GetString(b, q, 19), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, 0, out d)) d += shift; else continue; Encoding.ASCII.GetBytes(d.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture)).CopyTo(b, q); n++; }
            if (n > 0) { var t = File.GetLastWriteTimeUtc(p); File.WriteAllBytes(p, b); File.SetLastWriteTimeUtc(p, t); } return n;
        }
    }

    // ═══════════ 소리 · 모든 파일의 상세 정보 ═══════════
    public static class Media
    {
        /// <summary>MP3 의 ID3v1 · ID3v2 · APE 태그를 뺌 (소리는 그대로). 뺀 바이트 수</summary>
        public static long StripTags(string p)
        {
            var b = File.ReadAllBytes(p); int s = 0, e = b.Length; while (s + 10 <= e && b[s] == 'I' && b[s + 1] == 'D' && b[s + 2] == '3') { int n = (b[s + 6] & 127) << 21 | (b[s + 7] & 127) << 14 | (b[s + 8] & 127) << 7 | b[s + 9] & 127; s += 10 + n + ((b[s + 5] & 0x10) != 0 ? 10 : 0); if (s > e) throw new IOException(I18n.T("태그가 깨져 있습니다.")); }
            if (e - s >= 128 && b[e - 128] == 'T' && b[e - 127] == 'A' && b[e - 126] == 'G') e -= 128;
            if (e - s >= 32 && Encoding.ASCII.GetString(b, e - 32, 8) == "APETAGEX") { int n = BitConverter.ToInt32(b, e - 20); bool hd = (BitConverter.ToUInt32(b, e - 12) & 0x80000000) != 0; int z = n + (hd ? 32 : 0); if (z > 0 && z <= e - s) e -= z; }
            long cut = b.Length - (e - s); if (cut == 0) return 0; var t = File.GetLastWriteTimeUtc(p); using (var o = File.Create(p + ".mapnow~")) o.Write(b, s, e - s); if (!Native.MoveFileExW(Native.L(p + ".mapnow~"), Native.L(p), Native.MOVEFILE_REPLACE_EXISTING)) throw Native.Err(null, p); File.SetLastWriteTimeUtc(p, t); return cut;
        }
        /// <summary>Windows 가 아는 모든 상세 정보 (길이 · 비트레이트 · 가수 · 촬영 정보 · 해상도 …)</summary>
        public static List<(string name, string value)> Details(string path) => Vfs.Sta(() =>
        {
            var r = new List<(string, string)>(); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic f = sh.NameSpace(Path.GetDirectoryName(path)); if (f == null) return r; dynamic it = f.ParseName(Path.GetFileName(path)); if (it == null) return r;
            for (int i = 0; i < 330; i++) { string h = f.GetDetailsOf(null, i); if (string.IsNullOrEmpty(h)) continue; string v = f.GetDetailsOf(it, i); if (!string.IsNullOrWhiteSpace(v)) r.Add((h, new string(v.Where(c => c != '\u200e' && c != '\u200f').ToArray()))); } return r;
        });
        public static string Csv(IEnumerable<string> cells) => string.Join(",", cells.Select(c => "\"" + (c ?? "").Replace("\"", "\"\"") + "\""));
    }
}

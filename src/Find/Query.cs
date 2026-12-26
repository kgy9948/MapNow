// 찾기 말 (Everything 과 같은 말) → 나무 → 항목 비트 묶음.
//   빈칸 = 그리고 · | = 또는 (빈칸보다 먼저 묶임) · ! = 아님 · < > 묶기 · "그대로" · * ? · 함수:값 · 꾸밈:말
//   이름에 관한 것은 겹치지 않는 이름 덩어리에서 한 번만 보고, 크기 · 날짜는 항목 배열을 훑는다. 싼 것부터 해서 남은 것만 다음으로.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MapNow.Find
{
    /// <summary>찾기 상자 옆 '찾는 방법' 단추들</summary>
    public sealed class QOpt { public bool Case, Word, Path, Marks, Regex, Keyboard = true, Cho = true; public QOpt Clone() => (QOpt)MemberwiseClone(); }

    public sealed class QueryError : Exception { public QueryError(string m) : base(m) { } }

    /// <summary>실행 횟수처럼 색인 밖에 있는 것</summary>
    public interface IRunInfo { IEnumerable<KeyValuePair<string, (int count, DateTime last)>> Runs { get; } }

    public unsafe sealed class Ctx
    {
        public Index X; public CancellationToken Ct; public IRunInfo Run; public List<ulong[]> Free = new List<ulong[]>();
        public ulong[] NewBits() => Bits.New(X.Count);
        Dictionary<string, object> _memo = new Dictionary<string, object>(); public T Memo<T>(string k, Func<T> f) { lock (_memo) { if (_memo.TryGetValue(k, out var o)) return (T)o; var v = f(); _memo[k] = v; return v; } }
    }

    // ═══════════ 나무 ═══════════
    public abstract unsafe class Node
    {
        public ulong[] Out; public virtual int Cost => 1; public virtual bool Late => false;   // Late = 파일을 열어 봐야 앎 (content:)
        /// <summary>mask 가운데 맞는 것만 Out 에</summary>
        public abstract void Eval(Ctx c, ulong[] mask);
        /// <summary>둘째 단계: 파일을 열어 하나씩</summary>
        public virtual bool Test(Ctx c, int e, Func<string> path) => Bits.Get(Out, e);
        public virtual IEnumerable<Node> Kids => new Node[0]; public bool AnyLate => Late || Kids.Any(k => k.AnyLate);
        protected static void Each(Ctx c, ulong[] mask, ulong[] o, Func<int, bool> f, int min = 60000) => Par.For(c.X.Count, min, (a, b) => { for (long w = a >> 6; w < b + 63 >> 6; w++) { ulong m = mask[w], r = 0; if ((w & 255) == 0) c.Ct.ThrowIfCancellationRequested(); while (m != 0) { int i = Bits.Low(m); m &= m - 1; if (f((int)(w << 6) + i)) r |= 1UL << i; } o[w] = r; } });
    }
    sealed class All : Node { public override int Cost => 0; public override void Eval(Ctx c, ulong[] m) { Out = m; } }
    sealed class None : Node { public override int Cost => 0; public override void Eval(Ctx c, ulong[] m) { Out = c.NewBits(); } }
    sealed class And : Node
    {
        public readonly List<Node> L; public And(IEnumerable<Node> l) { L = l.ToList(); } public override IEnumerable<Node> Kids => L; public override int Cost => L.Sum(x => x.Cost); public override bool Late => false;
        public override void Eval(Ctx c, ulong[] m) { foreach (var n in L.OrderBy(x => x.AnyLate ? 1000 : x.Cost)) { n.Eval(c, m); m = n.Out; } Out = m; }
        public override bool Test(Ctx c, int e, Func<string> p) => L.OrderBy(x => x.AnyLate).All(n => n.Test(c, e, p));
    }
    sealed class Or : Node
    {
        public readonly List<Node> L; public Or(IEnumerable<Node> l) { L = l.ToList(); } public override IEnumerable<Node> Kids => L; public override int Cost => L.Sum(x => x.Cost);
        public override void Eval(Ctx c, ulong[] m) { var o = c.NewBits(); foreach (var n in L) { n.Eval(c, m); for (int i = 0; i < o.Length; i++) o[i] |= n.Out[i]; } Out = o; }
        public override bool Test(Ctx c, int e, Func<string> p) => L.OrderBy(x => x.AnyLate).Any(n => n.Test(c, e, p));
    }
    sealed class Not : Node
    {
        public readonly Node N; public Not(Node n) { N = n; } public override IEnumerable<Node> Kids => new[] { N }; public override int Cost => N.Cost;
        public override void Eval(Ctx c, ulong[] m) { N.Eval(c, m); if (N.AnyLate) { Out = m; return; } var o = c.NewBits(); for (int i = 0; i < o.Length; i++) o[i] = m[i] & ~N.Out[i]; Out = o; }
        public override bool Test(Ctx c, int e, Func<string> p) => !N.Test(c, e, p);
    }
    unsafe sealed class Attrs : Node { readonly uint _on, _off; public Attrs(uint on, uint off) { _on = on; _off = off; } public override void Eval(Ctx c, ulong[] m) { Out = c.NewBits(); ushort* a = c.X._attr.P; uint on = _on, off = _off; Each(c, m, Out, e => (a[e] & on) == on && (a[e] & off) == 0, 200000); } }
    /// <summary>수 비교 하나로 되는 것 (크기 · 날짜 · 길이 · 깊이 …)</summary>
    sealed class Num : Node { readonly Func<Ctx, Func<int, long>> _get; readonly List<(long a, long b)> _r; readonly int _cost; public Num(Func<Ctx, Func<int, long>> get, List<(long, long)> r, int cost = 2) { _get = get; _r = r; _cost = cost; } public override int Cost => _cost; public override void Eval(Ctx c, ulong[] m) { Out = c.NewBits(); var g = _get(c); var r = _r.ToArray(); if (r.Length == 1) { long a = r[0].a, b = r[0].b; Each(c, m, Out, e => { long v = g(e); return v >= a && v <= b; }); } else Each(c, m, Out, e => { long v = g(e); foreach (var x in r) if (v >= x.a && v <= x.b) return true; return false; }); } }
    sealed class Pred : Node { readonly Func<Ctx, Func<int, bool>> _f; readonly int _cost; public Pred(Func<Ctx, Func<int, bool>> f, int cost = 3) { _f = f; _cost = cost; } public override int Cost => _cost; public override void Eval(Ctx c, ulong[] m) { Out = c.NewBits(); Each(c, m, Out, _f(c)); } }
    /// <summary>나머지 조건에 맞는 것들 안에서 함께 봐야 하는 것 (dupe:)</summary>
    sealed class Group : Node { readonly Func<Ctx, Func<int, ulong>> _key; readonly bool _uniq; public Group(Func<Ctx, Func<int, ulong>> key, bool uniq) { _key = key; _uniq = uniq; } public override int Cost => 500; public override void Eval(Ctx c, ulong[] m) { Out = c.NewBits(); var k = _key(c); var one = new HashSet<ulong>(); var two = new HashSet<ulong>(); for (int e = 0; e < c.X.Count; e++) if (Bits.Get(m, e)) { ulong h = k(e); if (h != 0 && !one.Add(h)) two.Add(h); } for (int e = 0; e < c.X.Count; e++) if (Bits.Get(m, e)) { ulong h = k(e); if (h != 0 && two.Contains(h) != _uniq) Bits.Set(Out, e); } } }
    /// <summary>파일 안의 글 — 색인에 없어 파일을 하나씩 엶 (느림)</summary>
    unsafe sealed class Content : Node { readonly Func<string, bool> _f; public Content(Func<string, bool> f) { _f = f; } public override bool Late => true; public override int Cost => 1000; public override void Eval(Ctx c, ulong[] m) { Out = c.NewBits(); ushort* a = c.X._attr.P; Each(c, m, Out, e => (a[e] & 0x10) == 0); } public override bool Test(Ctx c, int e, Func<string> p) => Bits.Get(Out, e) && _f(p()); }

    // ═══════════ 이름 · 경로에서 찾기 ═══════════
    public enum How { Has, Starts, Ends, Equal }
    unsafe sealed class NameTerm : Node
    {
        /// <summary>맞으면 되는 말들 (친 그대로 · 자판을 바꿔 친 것)</summary>
        public readonly List<string> Words = new List<string>(); public How How; public bool Case, Marks, Word, Cho; public Regex Rx; public string Glob;
        public override int Cost => Rx != null ? 40 : 4;
        public override void Eval(Ctx c, ulong[] m) { var hit = Names_(c); Out = c.NewBits(); uint* no = c.X._name.P; Each(c, m, Out, e => { uint n = no[e]; return (hit[n >> 6] >> (int)(n & 63) & 1) != 0; }, 100000); }

        /// <summary>겹치지 않는 이름마다 한 번 → 이름 자리 비트</summary>
        public ulong[] Names_(Ctx c)
        {
            var x = c.X; var hit = Bits.New(x.NameLen);
            if (Rx != null) { var lit = Glob; Scan(c, hit, (s, f) => Rx.IsMatch(s), true); return hit; }
            foreach (var w0 in Words)
            {
                var w = Names.Fold(w0, Case, Marks); if (w.Length == 0) { Scan(c, hit, (s, f) => true, false); continue; }
                if (Cho && Names.HasCho(w)) { Scan(c, hit, (s, f) => { var t = Names.Fold(s, Case, Marks); int i = Names.FindCho(t, w); while (i >= 0) { if (Fits(t, i, w.Length)) return true; i = Names.FindCho(t, w, i + 1); } return false; }, false, Names.F_Wide); continue; }
                Fast(c, hit, Names.Utf8(w)); OddOnes(c, hit, w);
            }
            return hit;
        }
        internal bool Fits(string t, int i, int n) => (How != How.Starts && How != How.Equal || i == 0) && (How != How.Ends && How != How.Equal || i + n == t.Length) && (!Word || (i == 0 || !char.IsLetterOrDigit(t[i - 1]) || !char.IsLetterOrDigit(t[i])) && (i + n == t.Length || !char.IsLetterOrDigit(t[i + n]) || !char.IsLetterOrDigit(t[i + n - 1])));
        bool Slow(string s, string w) { var t = Names.Fold(s, Case, Marks); for (int i = t.IndexOf(w, StringComparison.Ordinal); i >= 0; i = i + 1 < t.Length ? t.IndexOf(w, i + 1, StringComparison.Ordinal) : -1) if (Fits(t, i, w.Length)) return true; return false; }
        /// <summary>이름 하나만 볼 때 (경로 조각 · 화면의 강조)</summary>
        public bool One(string s) { if (Rx != null) return Rx.IsMatch(s); foreach (var w0 in Words) { var w = Names.Fold(w0, Case, Marks); if (w.Length == 0) return true; if (Cho && Names.HasCho(w)) { var t = Names.Fold(s, Case, Marks); for (int i = Names.FindCho(t, w); i >= 0; i = Names.FindCho(t, w, i + 1)) if (Fits(t, i, w.Length)) return true; } else if (Slow(s, w)) return true; } return false; }

        void OddOnes(Ctx c, ulong[] hit, string w)
        {
            var o = c.X.Odd; int n = o.Count; Par.For(n, 4000, (a, b) => { for (long i = a; i < b; i++) if (Slow(c.X.NameOf(o[(int)i]), w)) lock (hit) Bits.Set(hit, o[(int)i]); });
        }
        /// <summary>모든 이름을 글자로 풀어 하나씩 (정규식 · 초성)</summary>
        static void Scan(Ctx c, ulong[] hit, Func<string, byte, bool> f, bool text, byte need = 0)
        {
            var x = c.X; byte* nm = x._names.P; Par.For(x.NameLen, 1 << 18, (a, b) =>
            {
                char[] buf = new char[1024]; var got = new List<uint>(); byte* p = nm + a, e = nm + b; if (a == 0) p++; else { while (p[-1] != 0) p++; } int k = 0;
                while (p < e) { byte fl = *p; byte* q = p; while (*q != 0) q++; if ((fl & need) == need && fl != 0) { int n = (int)(q - p); if (n > buf.Length) buf = new char[n]; string s; fixed (char* d = buf) s = new string(d, 0, Names.Get(p + 1, d)); if (f(s, fl)) got.Add((uint)(p - nm)); } if ((++k & 1023) == 0) c.Ct.ThrowIfCancellationRequested(); p = q + 1; }
                lock (hit) foreach (var g in got) Bits.Set(hit, g);
            });
        }

        // ── 빠른 길: 드문 바이트를 8개씩 찾고, 나오면 둘레를 맞춰 봄 ──
        static readonly byte[] Freq = MakeFreq(); static byte[] MakeFreq() { var t = new byte[256]; for (int i = 0; i < 256; i++) t[i] = (byte)(i >= 0xE0 ? 250 : i >= 0x80 ? 90 : 60); string s = "eaitnsrolcdmu_pg0.1hf2b-3456789vwkyxjzq"; for (int i = 0; i < s.Length; i++) t[s[i]] = (byte)(240 - i * 5); t[' '] = 150; return t; }
        void Fast(Ctx c, ulong[] hit, byte[] w)
        {
            var x = c.X; byte* nm = x._names.P; int k = 0; for (int i = 1; i < w.Length; i++) if (Freq[w[i]] < Freq[w[k]]) k = i; bool ic = !Case, or = ic && w[k] >= 'a' && w[k] <= 'z'; ulong pat = w[k] * 0x0101010101010101UL, fold = or ? 0x2020202020202020UL : 0; const ulong L = 0x0101010101010101, H = 0x8080808080808080; var low = Names.Lower; bool st = How == How.Starts || How == How.Equal, en = How == How.Ends || How == How.Equal; long end = x.NameLen; int wl = w.Length;
            Par.For(end, 1 << 19, (a, b) =>
            {
                fixed (byte* wp = w) fixed (byte* lt = low)
                {
                    byte* p = nm + a, stop = nm + b, last = nm + end; int tick = 0;
                    while (p < stop)
                    {
                        ulong v = (*(ulong*)p | fold) ^ pat; v = (v - L) & ~v & H; if (v == 0) { p += 8; if ((++tick & 0xFFFF) == 0) c.Ct.ThrowIfCancellationRequested(); continue; }
                        p += Bits.Low(v) >> 3; if (p >= stop) break; byte* s = p - k; int i = 0; if (s > nm && s + wl <= last) { if (ic) while (i < wl && lt[s[i]] == wp[i]) i++; else while (i < wl && s[i] == wp[i]) i++; }
                        if (i == wl && (!st || s[-1] < 32 && s[-1] != 0) && (!en || s[wl] == 0) && (!Word || Edge(s, wl)))
                        {
                            byte* q = s; while (q[-1] != 0) q--; if ((*q & Names.F_Odd) == 0) { long bit = q - nm; fixed (ulong* hp = hit) Interlocked_Or(hp + (bit >> 6), 1UL << (int)(bit & 63)); }
                            q = s + wl; while (*q != 0) q++; p = q + 1; continue;   // 이 이름은 됐으니 다음 이름으로
                        }
                        p++;
                    }
                }
            });
        }
        static bool Edge(byte* s, int n) { bool W(byte b) => b >= '0' && b <= '9' || b >= 'a' && b <= 'z' || b >= 'A' && b <= 'Z' || b >= 0x80; return !(W(s[-1]) && W(s[0])) && !(W(s[n]) && W(s[n - 1])); }
        static void Interlocked_Or(ulong* p, ulong v) { long* q = (long*)p; long o; do { o = *q; if ((o & (long)v) != 0) return; } while (Interlocked.CompareExchange(ref *q, o | (long)v, o) != o); }
    }

    /// <summary>확장자 묶음 (ext:jpg;png)</summary>
    unsafe sealed class ExtTerm : Node
    {
        readonly HashSet<string> _x; public ExtTerm(IEnumerable<string> x) { _x = new HashSet<string>(x.Select(s => Names.Fold(s.Trim().TrimStart('.'))), StringComparer.Ordinal); }
        static ulong H(byte* p, byte* e) { ulong h = 14695981039346656037; for (; p < e; p++) h = (h ^ Names.Lower[*p]) * 1099511628211; return h; }
        public override void Eval(Ctx c, ulong[] m)
        {
            var x = c.X; var hs = new HashSet<ulong>(); bool empty = _x.Contains(""); foreach (var s in _x) { var b = Names.Utf8(s); fixed (byte* p = b) hs.Add(H(p, p + b.Length)); } byte* nm = x._names.P; uint* no = x._name.P; ushort* at = x._attr.P; Out = c.NewBits(); var hit = Bits.New(x.NameLen);
            Par.For(x.NameLen, 1 << 18, (a, b) => { var got = new List<uint>(); byte* p = nm + a, e = nm + b; if (a == 0) p++; else while (p[-1] != 0) p++; while (p < e) { byte* q = p, dot = null; while (*++q != 0) if (*q == '.') dot = q; if (*p != 0) { bool ok = dot == null || dot == p + 1 || q == dot + 1 ? empty : q - dot < 40 && hs.Contains(H(dot + 1, q)); if (ok) got.Add((uint)(p - nm)); } p = q + 1; } lock (hit) foreach (var g in got) Bits.Set(hit, g); });
            Each(c, m, Out, e => (at[e] & 0x10) == 0 && Bits.Get(hit, no[e]), 100000);
        }
    }

    /// <summary>경로에서 찾기: '\' 로 나눈 조각을 폴더 나무를 따라 맞춰 봄 (경로 글을 만들지 않음)</summary>
    unsafe sealed class PathTerm : Node
    {
        readonly string[] _seg; readonly bool _case, _marks, _cho; readonly Regex _rx; readonly bool _word; public override int Cost => _rx != null ? 90 : 8;
        public PathTerm(string s, QOpt o, Regex rx = null) { _seg = s.Split('\\'); _case = o.Case; _marks = o.Marks; _cho = o.Cho; _word = o.Word; _rx = rx; }
        NameTerm Term(string w, How h) { var t = new NameTerm { How = h, Case = _case, Marks = _marks, Cho = _cho, Word = _word && h == How.Has }; t.Words.Add(w); return t; }
        public override void Eval(Ctx c, ulong[] m)
        {
            var x = c.X; int* par = x._parent.P; uint* no = x._name.P; Out = c.NewBits();
            if (_rx != null) { Each(c, m, Out, e => _rx.IsMatch(x.FullPath(e)), 4000); return; }
            int k = _seg.Length; var hit = new ulong[k][]; hit[k - 1] = Term(_seg[k - 1], k == 1 ? How.Has : How.Starts).Names_(c); for (int i = 0; i < k - 1; i++) hit[i] = _seg[i].Length == 0 && i == 0 ? null : Term(_seg[i], i == 0 ? How.Ends : How.Equal).Names_(c);
            var memo = new byte[x.Count];   // 폴더마다: 0 모름 · 1 아님 · 2 이 폴더까지의 경로에 들어 있음
            bool Ends(int d, int i) { for (; ; ) { if (d < 0) return i < 0 || i == 0 && hit[0] == null; if (hit[i] != null && !Bits.Get(hit[i], no[d])) return false; if (i == 0) return true; i--; d = par[d]; } }
            bool Here(int e) => Bits.Get(hit[k - 1], no[e]) && (k == 1 || Ends(par[e], k - 2));
            bool Up(int d) { int top = d, g = 0; byte r = 1; while (d >= 0 && g++ < 4096) { if (memo[d] != 0) { r = memo[d]; break; } if (Here(d)) { r = 2; break; } d = par[d]; } int stop = d; for (int q = top, z = 0; q != stop && q >= 0 && z++ < 4096; q = par[q]) memo[q] = r; if (stop >= 0) memo[stop] = r; return r == 2; }
            Each(c, m, Out, e => par[e] >= 0 && Up(par[e]) || Here(e), 30000);
        }
    }
    /// <summary>폴더 안의 것 (바로 안 · 그 아래 모두)</summary>
    unsafe sealed class Under : Node
    {
        readonly List<string> _p; readonly bool _deep; public Under(IEnumerable<string> p, bool deep) { _p = p.ToList(); _deep = deep; } public override int Cost => 5;
        public override void Eval(Ctx c, ulong[] m) { var set = new HashSet<int>(c.X.Resolve(_p).Values); Out = c.NewBits(); int* par = c.X._parent.P; if (!_deep) { Each(c, m, Out, e => set.Contains(par[e])); return; } var memo = Below(c.X, set); Each(c, m, Out, e => par[e] >= 0 && memo(par[e])); }
        /// <summary>항목이 이 폴더들이거나 그 아래인지 (기억하며 거슬러 올라감)</summary>
        public static Func<int, bool> Below(Index x, HashSet<int> set)
        {
            int* par = x._parent.P; var memo = new byte[x.Count]; return d => { int top = d, g = 0; byte r = 1; while (d >= 0 && g++ < 4096) { if (memo[d] != 0) { r = memo[d]; break; } if (set.Contains(d)) { r = 2; break; } d = par[d]; } int stop = d; for (int q = top, z = 0; q != stop && q >= 0 && z++ < 4096; q = par[q]) memo[q] = r; if (stop >= 0) memo[stop] = r; return r == 2; };
        }
    }

    // ═══════════ 말 풀기 ═══════════
    public sealed class Query
    {
        public Node Root; public string Text; public string SortBy; public bool? SortDesc; public int Max = int.MaxValue; public List<string> Notes = new List<string>(); internal List<NameTerm> Shown = new List<NameTerm>();
        /// <summary>이름에 그대로 나오는 말들 (친 차례). At · Len = 친 글에서의 자리</summary>
        internal sealed class Spot { public int At, Len; public NameTerm T; public string Glob; } internal readonly List<Spot> Spots = new List<Spot>();
        /// <summary>친 글에서 글자를 맞출 말의 자리 (없으면 -1)</summary>
        public (int at, int len) Word => Spots.Count == 0 ? (-1, 0) : (Spots[0].At, Spots[0].Len);
        /// <summary>글자를 맞출 자리: 처음 친 말이 이름에 있는 곳. 이름에 아무 말도 없으면 (-1, 0)</summary>
        public (int at, int len) Line(string name)
        {
            foreach (var s in Spots)
            {
                if (s.Glob != null) { var p = Piece(s.Glob); if (p.len == 0) continue; var gt = new NameTerm { How = p.at == 0 ? How.Starts : p.at + p.len == s.Glob.Length ? How.Ends : How.Has }; gt.Words.Add(s.Glob.Substring(p.at, p.len)); var h = One_(gt, name); if (h.at >= 0) return h; continue; }
                if (s.T.Rx != null) { try { var m = s.T.Rx.Match(name); if (m.Success && m.Length > 0) return (m.Index, m.Length); } catch (RegexMatchTimeoutException) { } continue; }
                var r = One_(s.T, name); if (r.at >= 0) return r;
            }
            return (-1, 0);
        }
        static (int at, int len) One_(NameTerm t, string name)
        {
            var n = Names.Fold(name, t.Case, t.Marks); int[] map = null; if (n.Length != name.Length) n = Names.FoldMap(name, t.Case, t.Marks, out map);
            foreach (var w0 in t.Words) { var w = Names.Fold(w0, t.Case, t.Marks); if (w.Length == 0) continue; bool cho = t.Cho && Names.HasCho(w); for (int i = 0; i + w.Length <= n.Length; i++) { i = cho ? Names.FindCho(n, w, i) : n.IndexOf(w, i, StringComparison.Ordinal); if (i < 0) break; if (!t.Fits(n, i, w.Length)) continue; if (map == null) return (i, w.Length); int a = map[i], b = map[i + w.Length]; return (a, Math.Max(1, b - a)); } }
            return (-1, 0);
        }
        /// <summary>IMG_*.jpg 같은 말에서 * ? 가 아닌 첫 조각</summary>
        internal static (int at, int len) Piece(string g) { int a = 0; while (a < g.Length && (g[a] == '*' || g[a] == '?')) a++; int b = a; while (b < g.Length && g[b] != '*' && g[b] != '?') b++; return (a, b - a); }
        /// <summary>이름에서 강조할 자리들 (화면용)</summary>
        public List<(int at, int len)> Marks(string name)
        {
            var r = new List<(int, int)>(); foreach (var t in Shown)
            {
                if (t.Rx != null) { try { foreach (System.Text.RegularExpressions.Match m in t.Rx.Matches(name)) if (m.Length > 0 && m.Length < name.Length) r.Add((m.Index, m.Length)); } catch (RegexMatchTimeoutException) { } continue; }
                foreach (var w0 in t.Words) { var w = Names.Fold(w0, t.Case, t.Marks); var n = Names.Fold(name, t.Case, t.Marks); if (w.Length == 0 || n.Length != name.Length) continue; for (int i = 0; i + w.Length <= n.Length;) { i = t.Cho && Names.HasCho(w) ? Names.FindCho(n, w, i) : n.IndexOf(w, i, StringComparison.Ordinal); if (i < 0) break; r.Add((i, w.Length)); i += w.Length; } }
            }
            return r;
        }

        // 파일 종류 묶음
        public static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>
        {
            ["audio"] = "aac;ac3;aif;aifc;aiff;amr;ape;au;cda;dts;fla;flac;gym;it;m1a;m2a;m3u;m4a;m4b;m4p;mid;midi;mka;mod;mp2;mp3;mpa;ogg;oga;opus;ra;rmi;snd;spc;voc;wav;weba;wma;wv;xm", ["zip"] = "7z;ace;alz;arj;br;bz2;cab;egg;gz;gzip;jar;lz;lz4;lzh;lzma;r00;rar;sit;tar;tbz;tgz;txz;xz;z;zip;zipx;zst", ["doc"] = "c;chm;cpp;cs;csv;cxx;doc;docm;docx;dot;dotm;dotx;epub;gul;h;hpp;htm;html;hwp;hwpx;hwt;hxx;ini;java;js;json;key;log;lua;md;mht;mhtml;mobi;numbers;odp;ods;odt;pages;pdf;php;potm;potx;ppam;pps;ppsm;ppsx;ppt;pptm;pptx;py;rtf;sldm;sldx;srt;tex;thmx;ts;txt;vsd;vsdx;wpd;wps;wri;xlam;xls;xlsb;xlsm;xlsx;xltm;xltx;xml;yaml;yml",
            ["exe"] = "appx;appxbundle;apk;bat;cmd;com;exe;msi;msix;msixbundle;msp;ps1;scr;vbs", ["pic"] = "ani;arw;avif;bmp;cr2;cr3;cur;dng;gif;heic;heif;ico;jfif;jpe;jpeg;jpg;jxl;jxr;nef;orf;pcx;png;psd;raf;raw;rw2;svg;tga;tif;tiff;webp;wmf", ["video"] = "3g2;3gp;3gp2;3gpp;amv;asf;avi;bik;divx;f4v;flv;hdmov;ifo;ivf;m1v;m2p;m2t;m2ts;m2v;m4v;mk3d;mkv;mov;mp2v;mp4;mp4v;mpe;mpeg;mpg;mpv2;mts;ogm;ogv;qt;rm;rmvb;swf;ts;vob;webm;wm;wmv",
        };
        static readonly Dictionary<string, string> Alias = new Dictionary<string, string> { ["image"] = "pic", ["picture"] = "pic", ["소리"] = "audio", ["음악"] = "audio", ["압축"] = "zip", ["문서"] = "doc", ["프로그램"] = "exe", ["그림"] = "pic", ["사진"] = "pic", ["영상"] = "video", ["동영상"] = "video", ["확장자"] = "ext", ["크기"] = "size", ["날짜"] = "dm", ["수정"] = "dm", ["만든날"] = "dc", ["폴더"] = "folder", ["파일"] = "file", ["내용"] = "content",  ["속성"] = "attrib", ["중복"] = "dupe", ["빈폴더"] = "empty",
            ["folders"] = "folder", ["files"] = "file", ["datemodified"] = "dm", ["datecreated"] = "dc", ["daterun"] = "dr", ["attribute"] = "attrib", ["attributes"] = "attrib", ["attr"] = "attrib", ["filenamelength"] = "len", ["namelength"] = "len", ["namelen"] = "len", ["fullpathlength"] = "pathlen", ["fullpathlen"] = "pathlen", ["parents"] = "depth", ["parentcount"] = "depth", ["infolder"] = "parent", ["nosubfolders"] = "parent", ["location"] = "parent", ["namepartdupe"] = "stemdupe", ["dupestem"] = "stemdupe", ["wholeword"] = "ww", ["wholewords"] = "ww", ["wholefilename"] = "wfn", ["whole"] = "wfn", ["exact"] = "wfn", ["entire"] = "wfn", ["diac"] = "diacritics", ["startswith"] = "startwith", ["endswith"] = "endwith", ["prefix"] = "startwith", ["childfoldercount"] = "childfolders", ["childfilecount"] = "childfiles", ["utf8content"] = "content", ["ansicontent"] = "content", ["길이"] = "length", ["datetaken"] = "taken", ["찍은날"] = "taken", ["가수"] = "artist", ["앨범"] = "album", ["제목"] = "title", ["장르"] = "genre", ["태그"] = "tag", ["tags"] = "tag", ["keywords"] = "tag", ["authors"] = "author", ["wide"] = "width", ["high"] = "height", ["pagecount"] = "pages", ["cameramodel"] = "camera", ["totalbitrate"] = "bitrate", ["audiobitrate"] = "bitrate", ["dimension"] = "dimensions", ["별점"] = "rating", ["runs"] = "runcount", ["extension"] = "ext", ["ancestor"] = "under", ["in"] = "under", ["name"] = "nopath", ["basename"] = "nopath" };

        /// <summary>이름 붙인 거르개 (사용자가 만든 것 포함): 매크로 이름 → 찾기 말</summary>
        public static Func<string, string> Macro = n => null;

        readonly QOpt _opt; string _s; int _i; int _deep;
        Query(QOpt o) { _opt = o; }
        public static Query Parse(string text, QOpt opt, string filter = null)
        {
            var q = new Query(opt ?? new QOpt()) { Text = text ?? "" }; Node a = q.Whole(q.Text);
            if (!string.IsNullOrWhiteSpace(filter)) { var keep = q.Shown; q.Shown = new List<NameTerm>(); var f = new Query(new QOpt { Keyboard = false }) { _deep = 1 }; var b = f.Whole(filter); a = new And(new[] { b, a }); q.Shown = keep; } q.Root = a; return q;
        }
        Node Whole(string t)
        {
            _s = t; _i = 0; if (_opt.Regex) { var rs = _s.Trim(); if (rs.Length == 0) return new All(); var rn = Regex_(rs, _opt); int ra = _s.IndexOf(rs, StringComparison.Ordinal); _i = ra + rs.Length; Spot_(ra, 0, null, _opt); return rn; }
            var n = Ands(false); while (_i < _s.Length) { _i++; var m = Ands(false); n = new And(new[] { n, m }); } return n;
        }
        void Ws() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
        Node Ands(bool inner) { var l = new List<Node>(); while (true) { Ws(); if (_i >= _s.Length || _s[_i] == '>') break; var n = Ors(); if (n != null) l.Add(n); } return l.Count == 0 ? new All() : l.Count == 1 ? l[0] : new And(l); }
        Node Ors() { var l = new List<Node>(); bool bar = false; while (true) { Ws(); if (_i >= _s.Length || _s[_i] == '>') break; if (_s[_i] == '|') { _i++; bar = true; continue; } if (l.Count > 0 && !bar) break; bar = false; l.Add(Nots()); } return l.Count == 0 ? null : l.Count == 1 ? l[0] : new Or(l); }
        Node Nots()
        {
            Ws(); if (_i < _s.Length && _s[_i] == '!') { _i++; Ws(); if (_i >= _s.Length) return new All(); int k = Shown.Count, k2 = Spots.Count; var n = Nots(); Shown.RemoveRange(k, Shown.Count - k); Spots.RemoveRange(k2, Spots.Count - k2); return new Not(n); }
            if (_i < _s.Length && _s[_i] == '<') { _i++; if (++_deep > 60) throw new QueryError("묶음이 너무 깊습니다"); var n = Ands(true); _deep--; if (_i < _s.Length) _i++; return n; }
            return Term();
        }
        /// <summary>낱말 하나: 따옴표 안은 그대로, 함수의 값은 따옴표나 &lt; &gt; 로 묶을 수 있음</summary>
        Node Term()
        {
            var o = _opt.Clone(); Node extra = null; bool whole = false, starts = false, ends = false, wild = true;
            while (true)
            {
                int j = _i; while (j < _s.Length && (char.IsLetterOrDigit(_s[j]) || _s[j] == '-')) j++; if (j >= _s.Length || _s[j] != ':' || j == _i) break; string f = _s.Substring(_i, j - _i).ToLowerInvariant().Replace("-", ""); if (f.Length == 1 && f[0] >= 'a' && f[0] <= 'z') break;   // 드라이브
                if (Alias.TryGetValue(f, out var al)) f = al; bool more = j + 1 < _s.Length && !char.IsWhiteSpace(_s[j + 1]) && _s[j + 1] != '|' && _s[j + 1] != '>'; string v() { _i = j + 1; return Value(); } string nv() { _i = j + 1; return Text_(out _, true); }
                bool ok = true; switch (f)
                {
                    case "case": o.Case = true; break; case "nocase": o.Case = false; break; case "path": o.Path = true; break; case "nopath": o.Path = false; break; case "ww": o.Word = true; break; case "noww": case "nowholeword": o.Word = false; break; case "diacritics": o.Marks = true; break; case "nodiacritics": o.Marks = false; break; case "regex": o.Regex = true; break; case "noregex": o.Regex = false; break; case "wfn": whole = true; break; case "startwith": starts = true; break; case "endwith": ends = true; break; case "nowildcards": wild = false; break; case "wildcards": wild = true; break;
                    case "file": extra = Join(extra, new Attrs(0, 0x10)); break; case "folder": extra = Join(extra, new Attrs(0x10, 0)); break; default: ok = false; break;
                }
                if (ok) { _i = j + 1; if (!more) return extra ?? new All(); continue; }
                if (Kinds.TryGetValue(f, out var kx)) { extra = Join(extra, new ExtTerm(kx.Split(';'))); _i = j + 1; if (!more) return extra; continue; }
                var mac = _deep < 20 ? Macro(f) : null; if (mac != null) { _i = j + 1; var sub = new Query(new QOpt { Keyboard = false }) { _deep = _deep + 1 }; extra = Join(extra, sub.Whole(mac)); if (!more) return extra; continue; }
                var fn = Func(f, v, nv, o); if (fn != null) return Join(extra, fn); break;
            }
            string t; int p0 = _i, k0 = Shown.Count; if (o.Regex) { t = Raw(); var rn = Regex_(t, o); Spot_(p0, k0, null, o); return Join(extra, rn); }
            bool quoted; t = Text_(out quoted); if (t.Length == 0) return extra ?? new All(); var wn = Word_(t, o, wild && !quoted, whole, starts, ends); Spot_(p0, k0, wild && !quoted && t.IndexOfAny(new[] { '*', '?' }) >= 0 ? "*" : "", o); return Join(extra, wn);
        }
        /// <summary>방금 읽은 말의 자리를 적음. glob = null 정규식 · "*" 별표가 든 말 · "" 보통 말 (경로는 마지막 조각)</summary>
        void Spot_(int from, int had, string glob, QOpt o)
        {
            int a = from, b = _i; while (a < b && _s[a] == '"') a++; while (b > a && _s[b - 1] == '"') b--; if (b <= a) return; if (glob == null) { if (Shown.Count > had) Spots.Add(new Spot { At = a, Len = b - a, T = Shown[had] }); return; }
            int s = _s.LastIndexOfAny(new[] { '\\', '/' }, b - 1, b - a); if (s >= 0) { a = s + 1; if (b <= a) return; } var w = Entities(_s.Substring(a, b - a).Replace("\"", ""));
            if (glob.Length > 0) { var p = Piece(w); if (p.len > 0 && p.at + p.len <= b - a) Spots.Add(new Spot { At = a + p.at, Len = p.len, Glob = w }); return; }
            if (Shown.Count > had) { Spots.Add(new Spot { At = a, Len = b - a, T = Shown[had] }); return; } var t = new NameTerm { How = s >= 0 ? How.Starts : How.Has, Case = o.Case, Marks = o.Marks, Cho = o.Cho }; t.Words.Add(w); Spots.Add(new Spot { At = a, Len = b - a, T = t });
        }
        static Node Join(Node a, Node b) => a == null ? b : b == null ? a : new And(new[] { a, b });
        string Raw() { if (_i < _s.Length && _s[_i] == '"') return Value(); int j = _i; while (_i < _s.Length && !char.IsWhiteSpace(_s[_i])) _i++; return _s.Substring(j, _i - j); }
        string Value()
        {
            if (_i < _s.Length && _s[_i] == '<') { int d = 0, j = _i + 1; while (_i < _s.Length) { if (_s[_i] == '<') d++; if (_s[_i] == '>' && --d == 0) break; _i++; } var r = _s.Substring(j, Math.Max(0, _i - j)); if (_i < _s.Length) _i++; return r; }
            return Text_(out _, true);
        }
        string Text_(out bool quoted, bool cmp = false)
        {
            var b = new StringBuilder(); quoted = false; bool q = false; int from = _i;
            while (_i < _s.Length) { char c = _s[_i]; if (c == '"') { q = !q; if (q) quoted = true; _i++; continue; } if (!q && (char.IsWhiteSpace(c) || c == '|' || c == '<' && !(cmp && _i == from) || c == '>' && !(cmp && _i == from))) break; b.Append(c); _i++; }
            return Entities(b.ToString());
        }
        static string Entities(string s) { if (s.IndexOf('&') < 0 && s.IndexOf('#') < 0) return s; foreach (var (k, v) in new[] { ("&sp:", " "), ("&vert:", "|"), ("&excl:", "!"), ("&lt:", "<"), ("&gt:", ">"), ("&quot:", "\""), ("quot:", "\""), ("&amp:", "&"), ("&apos:", "'") }) if (k[0] == '&') s = s.Replace(k, v); return Regex.Replace(s, "&?#(x?)([0-9A-Fa-f]{1,6}):", m => { try { return char.ConvertFromUtf32(Convert.ToInt32(m.Groups[2].Value, m.Groups[1].Length > 0 ? 16 : 10)); } catch { return m.Value; } }); }

        Node Regex_(string p, QOpt o)
        {
            Regex r; try { r = new Regex(p, RegexOptions.CultureInvariant | (o.Case ? 0 : RegexOptions.IgnoreCase), TimeSpan.FromMilliseconds(400)); r.IsMatch("a"); } catch (ArgumentException ex) { throw new QueryError(ex.Message); }
            if (o.Path) return new PathTerm("", o, r); var t = new NameTerm { Rx = r }; Shown.Add(t); return t;
        }
        Node Word_(string t, QOpt o, bool wild, bool whole, bool starts, bool ends)
        {
            t = t.Replace('/', '\\'); bool drive = t.Length >= 2 && t[1] == ':' && char.IsLetter(t[0]) && (t.Length == 2 || t[2] == '\\'); bool hasPath = o.Path || t.IndexOf('\\') >= 0 || drive, star = wild && t.IndexOfAny(new[] { '*', '?' }) >= 0;
            if (hasPath && !star) { if (!whole) { var p = new PathTerm(t, o); return p; } return new PathTerm("", o, new Regex("^" + Regex.Escape(t) + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)); }
            if (star)
            {
                bool lead = t.StartsWith("*"), tail = t.EndsWith("*"); var core = t.Trim('*'); bool one = core.IndexOfAny(new[] { '*', '?' }) < 0;
                if (!hasPath && one && (lead || tail)) { if (core.Length == 0) return new All(); var x = new NameTerm { How = lead && tail ? How.Has : lead ? How.Ends : How.Starts, Case = o.Case, Marks = o.Marks, Cho = o.Cho }; x.Words.Add(core); if (!t.StartsWith("*.")) Shown.Add(x); return x; }
                if (hasPath && drive && t.IndexOf('\\', 2) < 0) hasPath = true; var rx = new Regex("^" + Regex.Escape(t).Replace(@"\*\*", "\u0001").Replace(@"\*", hasPath ? ".*" : ".*").Replace("\u0001", ".*").Replace(@"\?", hasPath ? @"[^\\]" : ".") + "$", RegexOptions.CultureInvariant | RegexOptions.Singleline | (o.Case ? 0 : RegexOptions.IgnoreCase), TimeSpan.FromMilliseconds(400));
                if (hasPath)
                {
                    // 앞의 확실한 폴더로 먼저 좁힘:  C:\사진\*.jpg
                    int cut = t.LastIndexOf('\\', t.IndexOfAny(new[] { '*', '?' })); if (!drive && !t.StartsWith("\\\\")) rx = new Regex("(^|\\\\)" + rx.ToString().Substring(1), rx.Options, rx.MatchTimeout); Node pre = cut > 0 ? new PathTerm(t.Substring(0, cut + 1), o) : null; var last = t.Substring(t.LastIndexOf('\\') + 1); if (last.IndexOfAny(new[] { '*', '?' }) >= 0 && last.Trim('*').Length > 0) pre = Join(pre, Word_(last, new QOpt { Case = o.Case, Marks = o.Marks, Cho = false, Keyboard = false }, true, false, false, false)); return Join(pre, new PathTerm("", o, rx));
                }
                return new NameTerm { Rx = rx, Glob = t };
            }
            var n = new NameTerm { How = whole || starts && ends ? How.Equal : starts ? How.Starts : ends ? How.Ends : How.Has, Case = o.Case, Marks = o.Marks, Word = o.Word, Cho = o.Cho }; n.Words.Add(t);
            if (o.Keyboard && !o.Case) { var k = Names.ToHangul(t) ?? Names.ToLatin(t); if (k != null && k != t) { n.Words.Add(k); Notes.Add(k); } } Shown.Add(n); return n;
        }

        // ── 함수 ──
        unsafe Node Func(string f, Func<string> v, Func<string> nv, QOpt o)
        {
            switch (f)
            {
                case "ext": return new ExtTerm(v().Split(';', ',')); case "size": return new Num(c => { var x = c.X; uint* s = x._size.P; var at = x._attr.P; return e => (at[e] & 0x10) != 0 ? -1 : s[e] != uint.MaxValue ? s[e] : x.Size(e); }, Sizes(nv()));
                case "dm": case "dc": { bool m = f == "dm"; return new Num(c => { uint* p = m ? c.X._mt.P : c.X._ct.P; return e => p[e] == 0 ? -1 : p[e]; }, Dates(nv())); }
                case "rc": return new Num(c => { uint* a = c.X._mt.P, b = c.X._ct.P; return e => Math.Max(a[e], b[e]); }, Dates(nv()));
                case "attrib": { var s = v(); uint on = 0, off = 0; bool neg = false; foreach (char ch in s.ToUpperInvariant()) { if (ch == '-' || ch == '!') { neg = true; continue; } int k = "RHS.DAVNTPLCOIE".IndexOf(ch); if (k < 0 || ch == '.') continue; uint b = ch == 'V' ? 0x8000u : 1u << (ch == 'N' ? 7 : ch == 'T' ? 8 : ch == 'P' ? 9 : ch == 'L' ? 10 : ch == 'C' ? 11 : ch == 'O' ? 12 : ch == 'I' ? 13 : ch == 'E' ? 14 : k); if (neg) off |= b; else on |= b; neg = false; } return new Attrs(on, off); }
                case "len": return new Num(c => { var x = c.X; return e => x.Name(e).Length; }, Nums(nv()), 20); case "pathlen": return new Num(c => { var x = c.X; return e => x.FullPath(e).Length; }, Nums(nv()), 60);
                case "depth": return new Num(c => { int* p = c.X._parent.P; return e => { int n = 0; for (int k = p[e]; k >= 0 && n < 4096; k = p[k]) n++; return n; }; }, Nums(nv()), 5); case "root": v(); return new Pred(c => { int* p = c.X._parent.P; return e => p[e] < 0; });
                case "parent": return new Under(v().Split(';').Select(Clean), false); case "under": return new Under(v().Split(';').Select(Clean), true);
                case "empty": { v(); return new And(new Node[] { new Attrs(0x10, 0), new Num(c => Kids_(c, 0), One(0), 6) }); }
                case "childcount": return new And(new Node[] { new Attrs(0x10, 0), new Num(c => Kids_(c, 0), Nums(nv()), 6) }); case "childfiles": return new And(new Node[] { new Attrs(0x10, 0), new Num(c => Kids_(c, 1), Nums(nv()), 6) }); case "childfolders": return new And(new Node[] { new Attrs(0x10, 0), new Num(c => Kids_(c, 2), Nums(nv()), 6) });
                case "child": { var t = Word_(v(), new QOpt { Case = o.Case, Marks = o.Marks, Cho = o.Cho, Keyboard = false }, true, false, false, false); return new Pred(c => { var m = c.NewBits(); t.Eval(c, Search.Base(c)); int* p = c.X._parent.P; for (int e = 0; e < c.X.Count; e++) if (Bits.Get(t.Out, e) && p[e] >= 0) Bits.Set(m, p[e]); return e => Bits.Get(m, e); }, 20); }
                case "foldersize": return new And(new Node[] { new Attrs(0x10, 0), new Num(c => { var s = Search.FolderSizes(c); return e => s[e]; }, Sizes(nv()), 30) });
                case "dupe": case "unique": { var a = v().ToLowerInvariant(); if (a.Length == 0) a = "name"; var ks = a.Split(';', ','); return new Group(c => { var l = ks.Select(k => Key_(c, k)).ToList(); return e => { ulong h = 14695981039346656037; foreach (var k in l) { ulong z = k(e); if (z == 0) return 0; h = (h ^ z) * 1099511628211; h ^= h >> 29; } return h | 1; }; }, f == "unique"); }
                case "sizedupe": v(); return new Group(c => Key_(c, "size"), false); case "dmdupe": v(); return new Group(c => Key_(c, "dm"), false); case "dcdupe": v(); return new Group(c => Key_(c, "dc"), false); case "attribdupe": v(); return new Group(c => Key_(c, "attrib"), false); case "stemdupe": v(); return new Group(c => Key_(c, "stem"), false);
                case "content": { var t = v(); if (t.Length == 0) return new All(); return new Content(FileText.Matcher(t, o)); }
                case "runcount": { var r = Nums(nv()); return new Num(c => { var m = Runs(c); return e => m.TryGetValue(e, out var x) ? x.count : 0; }, r, 8); } case "dr": { var r = Dates(nv()); return new Num(c => { var m = Runs(c); return e => m.TryGetValue(e, out var x) && x.last.Year > 1970 ? Index.Sec(x.last.ToFileTime()) : -1; }, r, 8); }
                case "filelist": { var l = new HashSet<string>(v().Split('|', ';').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase); return new Pred(c => { var full = new HashSet<int>(c.X.Resolve(l.Where(x => x.IndexOf('\\') > 0)).Values); var x2 = c.X; return e => full.Contains(e) || l.Contains(x2.Name(e)); }, 25); }
                case "type": { var t = Names.Fold(v()); return new Pred(c => { var x = c.X; var m = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(); return e => { bool d = x.IsDir(e); var n = d ? "<" : VItem.ExtOf(x.Name(e)); return m.GetOrAdd(n, k => Names.Fold(d ? "폴더 folder" : Icons.TypeName(new VItem { Name = "x." + k })).Contains(t)); }; }, 30); }
                case "width": case "height": case "bitrate": case "track": case "year": case "pages": case "framewidth": case "frameheight": { bool vid = f.StartsWith("frame"); var ds = f == "width" ? new[] { P_("width"), P_("frame") } : f == "height" ? new[] { P_("height"), P_("frameh") } : new[] { P_(f == "framewidth" ? "frame" : f == "frameheight" ? "frameh" : f) }; long mul = f == "bitrate" ? 1000 : 1; var r = Nums(nv()); return Meta_(ds, o2 => o2 is long n && In(r, n / mul)); }
                case "length": case "duration": { var r = Range(nv(), Dur); return Meta_(new[] { P_("dur") }, x => x is long n && In(r, n / 10_000_000)); } case "taken": { var r = Dates(nv()); return Meta_(new[] { P_("taken") }, x => x is DateTime d && In(r, Index.Sec(d.ToFileTime()))); }
                case "rating": { var r = Nums(nv()); return Meta_(new[] { P_("rating") }, x => In(r, x is long n ? n >= 99 ? 5 : n >= 75 ? 4 : n >= 50 ? 3 : n >= 25 ? 2 : n > 0 ? 1 : 0 : 0)); } case "orientation": { var w = v().ToLowerInvariant(); bool land = w.StartsWith("l") || w == "가로"; return Meta_(new[] { P_("dim") }, x => { var m = Regex.Match(x as string ?? "", @"(\d+)\D+(\d+)"); return m.Success && (land ? long.Parse(m.Groups[1].Value) > long.Parse(m.Groups[2].Value) : long.Parse(m.Groups[1].Value) < long.Parse(m.Groups[2].Value)); }); }
                case "dimensions": { var w = Regex.Match(v(), @"^(\d+)\s*[x×*]\s*(\d+)$"); if (!w.Success) throw new QueryError("크기가 아닙니다: dimensions"); return Meta_(new[] { P_("dim") }, x => { var m = Regex.Match(x as string ?? "", @"(\d+)\D+(\d+)"); return m.Success && m.Groups[1].Value == w.Groups[1].Value && m.Groups[2].Value == w.Groups[2].Value; }); }
                case "title": case "artist": case "album": case "genre": case "tag": case "author": case "comment": case "camera": { var w = Names.Fold(v(), o.Case, o.Marks); return Meta_(new[] { P_(f == "title" ? "mtitle" : f == "tag" ? "tags" : f) }, x => x is string s && (w.Length == 0 || (o.Cho && Names.HasCho(w) ? Names.FindCho(Names.Fold(s, o.Case, o.Marks), w) : Names.Fold(s, o.Case, o.Marks).IndexOf(w, StringComparison.Ordinal)) >= 0)); }
                case "count": { if (int.TryParse(v(), out int n) && n > 0) Max = n; return new All(); }
                case "sort": { var s = v().ToLowerInvariant(); bool d = s.EndsWith("-descending"), a = s.EndsWith("-ascending"); s = s.Replace("-descending", "").Replace("-ascending", ""); SortBy = s == "dm" || s.StartsWith("date-m") || s == "date" ? "time" : s == "dc" || s.StartsWith("date-c") ? "created" : s == "extension" || s == "type" ? "ext" : s; if (d || a) SortDesc = d; return new All(); }
            }
            return null;
        }
        // ── 파일의 속성 값 (그림 크기 · 가수 …): 색인에 없어 그 종류의 파일만 하나씩 물어봄 ──
        static Props.Def P_(string id) => Props.All.First(d => d.Id == id); static bool In(List<(long, long)> r, long n) { foreach (var (a, b) in r) if (n >= a && n <= b) return true; return false; }
        static Node Meta_(Props.Def[] d, Func<object, bool> ok) => new And(new Node[] { new ExtTerm(d.SelectMany(x => x.For)), new Content(p => { if (!Native.Stat(p, out var st) || (st.Attr & (0x400000 | 0x40000 | Native.A_OFFLINE)) != 0) return false; var m = Props.Read(p, d); foreach (var x in d) if (m.TryGetValue(x.Id, out var o) && ok(o)) return true; return false; }) });
        /// <summary>시간의 길이 (초로): 90 · 3:20 · 5min · 1hour</summary>
        static (long, long) Dur(string s) { s = s.Trim().ToLowerInvariant(); var m = Regex.Match(s, @"^(?:(\d+):)?(\d+):(\d+)$"); if (m.Success) { long n = (m.Groups[1].Success ? long.Parse(m.Groups[1].Value) * 3600 : 0) + long.Parse(m.Groups[2].Value) * 60 + long.Parse(m.Groups[3].Value); return (n, n); } m = Regex.Match(s, @"^(\d+)(s|sec|secs|seconds?|초|m|min|mins|minutes?|분|h|hour|hours|시간)?$"); if (!m.Success) throw new QueryError("길이가 아닙니다: " + s); long k = long.Parse(m.Groups[1].Value); var u = m.Groups[2].Value; k *= u.StartsWith("h") || u == "시간" ? 3600 : u.StartsWith("m") || u == "분" ? 60 : 1; return (k, k); }
        static string Clean(string p) { p = p.Trim().Trim('"').Replace('/', '\\'); return p.Length > 3 || p.EndsWith(":\\") ? p.TrimEnd('\\') : p; }
        static unsafe Func<int, long> Kids_(Ctx c, int kind) { var n = c.Memo("kids" + kind, () => { var a = new int[c.X.Count]; int* p = c.X._parent.P; ushort* at = c.X._attr.P; byte* vo = c.X._vol.P; for (int e = 0; e < a.Length; e++) if (vo[e] != Index.Dead && p[e] >= 0 && (kind == 0 || (at[e] & 0x10) != 0 == (kind == 2))) a[p[e]]++; return a; }); return e => n[e]; }
        static Dictionary<int, (int count, DateTime last)> Runs(Ctx c) => c.Memo("runs", () => { var d = c.Run?.Runs.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase); var r = new Dictionary<int, (int, DateTime)>(); if (d != null) foreach (var k in c.X.Resolve(d.Keys)) r[k.Value] = d[k.Key]; return r; });
        static unsafe Func<int, ulong> Key_(Ctx c, string k)
        {
            var x = c.X; ushort* at = x._attr.P; switch (k.Trim())
            {
                case "size": return e => (at[e] & 0x10) != 0 ? 0 : (ulong)x.Size(e) + 1; case "dm": return e => x.Written(e) + 1UL; case "dc": return e => x.Created(e) + 1UL; case "attrib": return e => at[e] + 1UL; case "ext": return e => H(VItem.ExtOf(x.Name(e)).ToLowerInvariant()); case "stem": return e => (at[e] & 0x10) != 0 ? 0 : H(System.IO.Path.GetFileNameWithoutExtension(x.Name(e).Replace(':', '_').Replace('"', '_').Replace('<', '_').Replace('>', '_').Replace('|', '_')).ToLowerInvariant());
                case "name": return e => H(Names.Fold(x.Name(e))); default: throw new QueryError("dupe: " + k);
            }
        }
        static ulong H(string s) { ulong h = 14695981039346656037; foreach (char c in s) h = (h ^ c) * 1099511628211; return h | 1; }

        // ── 값: 수 · 크기 · 날짜 ──
        static List<(long, long)> One(long n) => new List<(long, long)> { (n, n) };
        static List<(long, long)> Range(string s, Func<string, (long a, long b)> one, Func<string, (long, long)?> alone = null)
        {
            var r = new List<(long, long)>(); foreach (var p0 in s.Split(';'))
            {
                var p = p0.Trim(); if (p.Length == 0) continue; int d = p.IndexOf("..", StringComparison.Ordinal); if (d >= 0) { var a = p.Substring(0, d); var b = p.Substring(d + 2); r.Add((a.Length > 0 ? one(a).a : long.MinValue + 2, b.Length > 0 ? one(b).b : long.MaxValue)); continue; }
                if (p.StartsWith(">=")) r.Add((one(p.Substring(2)).a, long.MaxValue)); else if (p.StartsWith("<=")) r.Add((0, one(p.Substring(2)).b)); else if (p[0] == '>') r.Add((one(p.Substring(1)).b + 1, long.MaxValue)); else if (p[0] == '<') r.Add((0, one(p.Substring(1)).a - 1)); else if (p[0] == '=') { var x = one(p.Substring(1)); r.Add(x); } else r.Add(alone?.Invoke(p) ?? one(p));
            }
            if (r.Count == 0) r.Add((long.MinValue + 2, long.MaxValue)); return r;
        }
        public static List<(long, long)> Nums(string s) => Range(s, x => { if (!long.TryParse(x.Trim(), out long n)) throw new QueryError("수가 아닙니다: " + x); return (n, n); });
        public static List<(long, long)> Sizes(string s) => Range(s, x =>
        {
            x = x.Trim().ToLowerInvariant().Replace(",", ""); const long K = 1024, M = K * K; switch (x) { case "empty": return (0, 0); case "tiny": return (1, 10 * K); case "small": return (10 * K + 1, 100 * K); case "medium": return (100 * K + 1, M); case "large": return (M + 1, 16 * M); case "huge": return (16 * M + 1, 128 * M); case "gigantic": return (128 * M + 1, long.MaxValue - 1); case "unknown": return (-1, -1); }
            var m = Regex.Match(x, @"^([0-9]*\.?[0-9]+)\s*(b|k|kb|m|mb|g|gb|t|tb)?$"); if (!m.Success) throw new QueryError("크기가 아닙니다: " + x); double n = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); string u = m.Groups[2].Value; double k = u.Length == 0 || u == "b" ? 1 : Math.Pow(1024, " kmgt".IndexOf(u[0])); long a = (long)(n * k); if (k == 1) return (a, a);
            return (a, a);
        }, x =>
        {
            // "size:1mb" 처럼 단위만 적으면 그렇게 보이는 크기 모두 (1.0 MB 이상 2 MB 미만, 1.5mb 면 1.5 ~ 1.6)
            var m = Regex.Match(x.ToLowerInvariant(), @"^([0-9]*\.?[0-9]+)\s*([kmgt])b?$"); if (!m.Success) return null; double n = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), k = Math.Pow(1024, " kmgt".IndexOf(m.Groups[2].Value[0])); int dot = m.Groups[1].Value.IndexOf('.');
            return ((long)(n * k), (long)((n + (dot < 0 ? 1 : Math.Pow(10, -(m.Groups[1].Value.Length - dot - 1)))) * k) - 1);
        });
        static readonly string[] Mon = { "january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december" }, Day = { "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday" };
        public static DateTime? Now;   // 시험용
        public static List<(long, long)> Dates(string s) => Range(s, x => { var (a, b) = Span(x.Trim().ToLowerInvariant()); long A = Index.Sec(a.ToFileTime()), B = Index.Sec(b.AddSeconds(-1).ToFileTime()); return (A, B); });
        static (DateTime, DateTime) Span(string x)
        {
            var now = Now ?? DateTime.Now; var d = now.Date; DateTime Wk(DateTime t) { int f = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek; return t.AddDays(-(((int)t.DayOfWeek - f + 7) % 7)); }
            switch (x) { case "today": case "오늘": return (d, d.AddDays(1)); case "yesterday": case "어제": return (d.AddDays(-1), d); case "그제": return (d.AddDays(-2), d.AddDays(-1)); case "tomorrow": return (d.AddDays(1), d.AddDays(2)); case "unknown": return (new DateTime(1970, 1, 1), new DateTime(1970, 1, 1)); case "이번주": x = "thisweek"; break; case "지난주": x = "lastweek"; break; case "이번달": x = "thismonth"; break; case "지난달": x = "lastmonth"; break; case "올해": x = "thisyear"; break; case "작년": x = "lastyear"; break; }
            var m = Regex.Match(x, @"^(last|past|prev|previous|this|current|next|coming)?(\d*)(seconds?|secs?|minutes?|mins?|hours?|days?|weeks?|months?|years?|초|분|시간|일|주|달|년)$");
            if (m.Success)
            {
                string w = m.Groups[1].Value, u = m.Groups[3].Value; int n = m.Groups[2].Length > 0 ? int.Parse(m.Groups[2].Value.Length > 6 ? "999999" : m.Groups[2].Value) : 0; bool next = w == "next" || w == "coming"; char c = u.StartsWith("mo") || u == "달" ? 'M' : u[0] == '초' ? 's' : u[0] == '분' ? 'm' : u == "시간" ? 'h' : u[0] == '일' ? 'd' : u[0] == '주' ? 'w' : u[0] == '년' ? 'y' : u[0];
                DateTime Go(DateTime t, int k) => c == 'y' ? t.AddYears(k) : c == 'M' ? t.AddMonths(k) : c == 'w' ? t.AddDays(7L * k) : c == 'd' ? t.AddDays(k) : c == 'h' ? t.AddHours(k) : c == 'm' ? t.AddMinutes(k) : t.AddSeconds(k); if (n > 0) return next ? (now, Go(now, n)) : (Go(now, -n), now.AddSeconds(2));
                DateTime b = c == 'y' ? new DateTime(d.Year, 1, 1) : c == 'M' ? new DateTime(d.Year, d.Month, 1) : c == 'w' ? Wk(d) : c == 'd' ? d : c == 'h' ? d.AddHours(now.Hour) : c == 'm' ? d.AddHours(now.Hour).AddMinutes(now.Minute) : now; if (w == "this" || w == "current" || w == "") return (b, Go(b, 1)); return next ? (Go(b, 1), Go(b, 2)) : (Go(b, -1), b);
            }
            int i = Array.FindIndex(Mon, k => k == x || x.Length == 3 && k.StartsWith(x)); if (i >= 0) { var a = new DateTime(d.Year, i + 1, 1); if (a > d) a = a.AddYears(-1); return (a, a.AddMonths(1)); } i = Array.FindIndex(Day, k => k == x || x.Length == 3 && k.StartsWith(x)); if (i >= 0) { var a = d.AddDays(-(((int)d.DayOfWeek - i + 7) % 7)); return (a, a.AddDays(1)); }
            m = Regex.Match(x, @"^(\d{4})(?:[-/.](\d{1,2})(?:[-/.](\d{1,2})(?:[t ](\d{1,2})(?::(\d{1,2})(?::(\d{1,2}))?)?)?)?)?$"); if (!m.Success) m = Regex.Match(x, @"^(\d{4})(\d{2})(?:(\d{2})(?:t?(\d{2})(?:(\d{2})(\d{2})?)?)?)?$");
            if (m.Success) { int G(int k, int z) => m.Groups[k].Success && m.Groups[k].Length > 0 ? int.Parse(m.Groups[k].Value) : z; try { var a = new DateTime(G(1, 1970), G(2, 1), G(3, 1), G(4, 0), G(5, 0), G(6, 0)); int lv = 1; while (lv < 6 && m.Groups[lv + 1].Success && m.Groups[lv + 1].Length > 0) lv++; return (a, lv == 1 ? a.AddYears(1) : lv == 2 ? a.AddMonths(1) : lv == 3 ? a.AddDays(1) : lv == 4 ? a.AddHours(1) : lv == 5 ? a.AddMinutes(1) : a.AddSeconds(1)); } catch (ArgumentOutOfRangeException) { } }
            if (DateTime.TryParse(x, CultureInfo.CurrentCulture, DateTimeStyles.None, out var t2)) return t2.TimeOfDay == TimeSpan.Zero ? (t2, t2.AddDays(1)) : (t2, t2.AddMinutes(1)); throw new QueryError("날짜가 아닙니다: " + x);
        }
    }
}

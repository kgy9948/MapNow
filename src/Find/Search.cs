// 찾기 실행: 나무를 돌려 비트 묶음을 만들고, 고른 순서대로 번호 배열로. 파일을 열어 봐야 하는 조건(content:)은 잠금을 푼 뒤 하나씩
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MapNow.Find
{
    /// <summary>찾지 않을 것</summary>
    public sealed class Exclude
    {
        public List<string> Folders = new List<string>(); public string Files = "", Only = ""; public bool Hidden, System;
        public bool Any => Folders.Count > 0 || Files.Length > 0 || Only.Length > 0 || Hidden || System;
        public string Sig => string.Join("|", Folders) + "\n" + Files + "\n" + Only + "\n" + Hidden + System;
    }

    public sealed class Result { public int[] Ids = new int[0]; public int Epoch, Version; public double Ms; public bool Partial; public Query Q; public string Sort; public bool Desc; }

    public static unsafe class Search
    {
        public static Exclude Ex = new Exclude(); static readonly object _bl = new object(); static WeakReference _bx; static string _bs; static int _bv, _be; static ulong[] _bm;
        /// <summary>늘 빼는 것(지워진 줄 · 빠진 드라이브 · 제외 폴더)을 뺀 바탕. 색인이 그대로면 다시 만들지 않음</summary>
        internal static ulong[] Base(Ctx c)
        {
            var x = c.X; string sig = Ex.Sig + string.Join("", x.Vols.Select(v => v.Id + (v.Online ? "+" : "-"))); lock (_bl) if (_bx?.Target == x && _bv == x.Version && _be == x.Epoch && _bs == sig && _bm.Length == Bits.New(x.Count).Length) return _bm;
            var m = c.NewBits(); byte* vo = x._vol.P; var off = new bool[256]; off[Index.Dead] = true; foreach (var v in x.Vols) if (!v.Online) off[v.Id] = true;
            Par.For(x.Count, 200000, (a, b) => { for (long e = a; e < b; e++) if (!off[vo[e]]) Bits.Set(m, e); });
            if (Ex.Any)
            {
                ushort* at = x._attr.P; int* p = x._parent.P; uint hs = (Ex.Hidden ? 2u : 0) | (Ex.System ? 4u : 0); var set = new HashSet<int>(x.Resolve(Ex.Folders).Values);
                if (set.Count > 0 || hs != 0) { if (hs != 0) for (int e = 0; e < x.Count; e++) if ((at[e] & 0x10) != 0 && (at[e] & hs) != 0 && p[e] >= 0 && vo[e] != Index.Dead) set.Add(e); var below = Under.Below(x, set); Par.For(x.Count, 60000, (a, b) => { for (long e = a; e < b; e++) if (Bits.Get(m, e) && ((at[e] & hs) != 0 && p[e] >= 0 || below((int)e))) m[e >> 6] &= ~(1UL << (int)(e & 63)); }); }
                void Glob(string g, bool keep) { var n = new Or(g.Split(';').Select(s => s.Trim()).Where(s => s.Length > 0).Select(s => Query.Parse("nopath:wfn:\"\"" == s ? s : "file:" + (s.IndexOfAny(new[] { '*', '?' }) < 0 ? "wfn:" : "") + s, new QOpt { Cho = false, Keyboard = false }).Root)); if (n.L.Count == 0) return; n.Eval(c, m); for (int i = 0; i < m.Length; i++) m[i] = keep ? n.Out[i] | m[i] & Dir(i) : m[i] & ~n.Out[i]; }
                ulong Dir(int w) { ulong r = 0; for (int i = 0; i < 64 && (w << 6) + i < x.Count; i++) if ((at[(w << 6) + i] & 0x10) != 0) r |= 1UL << i; return r; }
                if (Ex.Files.Length > 0) Glob(Ex.Files, false); if (Ex.Only.Length > 0) Glob(Ex.Only, true);
            }
            lock (_bl) { _bx = new WeakReference(x); _bs = sig; _bv = x.Version; _be = x.Epoch; _bm = m; } return m;
        }
        public static void Forget() { lock (_bl) { _bx = null; _bm = null; } lock (_fl) { _fx = null; _fs = null; } }

        static readonly object _fl = new object(); static WeakReference _fx; static int _fv, _fe; static long[] _fs;
        /// <summary>폴더마다 안의 파일 크기를 모두 더한 값</summary>
        public static long[] FolderSizes(Ctx c)
        {
            var x = c.X; lock (_fl) if (_fx?.Target == x && _fv == x.Version && _fe == x.Epoch && _fs.Length >= x.Count) return _fs;
            var s = new long[x.Count]; int* p = x._parent.P; ushort* at = x._attr.P; byte* vo = x._vol.P; for (int e = 0; e < s.Length; e++) if (vo[e] != Index.Dead && (at[e] & 0x10) == 0) { long n = x.Size(e); if (n > 0) for (int k = p[e], g = 0; k >= 0 && g < 4096; k = p[k], g++) s[k] += n; }
            lock (_fl) { _fx = new WeakReference(x); _fv = x.Version; _fe = x.Epoch; _fs = s; } return s;
        }

        /// <summary>찾기. 순서: name · path · size · time · created · ext · attr · runs · none</summary>
        public static Result Run(Index x, Query q, string sort, bool desc, bool foldersFirst, CancellationToken ct, IRunInfo run = null, Action<Result> partial = null)
        {
            var sw = Stopwatch.StartNew(); var c = new Ctx { X = x, Ct = ct, Run = run }; if (q.SortBy != null) { sort = q.SortBy; desc = q.SortDesc ?? (sort == "size" || sort == "time" || sort == "created"); }
            var r = new Result { Q = q, Sort = sort, Desc = desc }; if (x.Dirty) { x.Lock.EnterWriteLock(); try { x.MergePending(); } finally { x.Lock.ExitWriteLock(); } }
            x.Lock.EnterReadLock();
            try { r.Epoch = x.Epoch; r.Version = x.Version; q.Root.Eval(c, Base(c)); r.Ids = Order(c, q.Root.Out, sort, desc, foldersFirst); } finally { x.Lock.ExitReadLock(); }
            if (q.Root.AnyLate) r = Later(c, q, r, partial, sw); if (q.Max < r.Ids.Length) Array.Resize(ref r.Ids, q.Max); r.Ms = sw.Elapsed.TotalMilliseconds; GC.KeepAlive(x); return r;
        }
        static Result Later(Ctx c, Query q, Result r, Action<Result> partial, Stopwatch sw)
        {
            var all = r.Ids; var ok = new byte[all.Length]; int done = 0; long next = 700; var task = Task.Run(() => Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Par.Threads), CancellationToken = c.Ct }, i =>
            {
                string p = null; string Path() { if (p != null) return p; c.X.Lock.EnterReadLock(); try { return p = c.X.Epoch == r.Epoch ? c.X.FullPath(all[i]) : ""; } finally { c.X.Lock.ExitReadLock(); } }
                ok[i] = (byte)(q.Root.Test(c, all[i], Path) ? 2 : 1); Interlocked.Increment(ref done);
            }));
            while (true) { try { if (task.Wait(100)) break; } catch (AggregateException ex) { throw ex.Flatten().InnerExceptions.FirstOrDefault(e => e is OperationCanceledException) ?? ex.GetBaseException(); } if (partial != null && sw.ElapsedMilliseconds > next) { next = sw.ElapsedMilliseconds + 700; partial(new Result { Ids = Pick(), Epoch = r.Epoch, Version = r.Version, Q = q, Sort = r.Sort, Desc = r.Desc, Partial = true, Ms = sw.Elapsed.TotalMilliseconds }); } }
            int[] Pick() { var l = new List<int>(); for (int i = 0; i < all.Length; i++) if (ok[i] == 2) l.Add(all[i]); return l.ToArray(); } r.Ids = Pick(); return r;
        }

        // ── 순서 ──
        static int[] Order(Ctx c, ulong[] m, string sort, bool desc, bool ff)
        {
            var x = c.X; long n = Bits.Count(m); var r = new int[n]; int k = 0; int* o = x._order.P; ushort* at = x._attr.P; for (int i = 0; i < x._orderN; i++) { int e = o[i]; if ((m[e >> 6] >> (e & 63) & 1) != 0 && k < r.Length) r[k++] = e; } if (k < r.Length) Array.Resize(ref r, k);
            if (sort == "name" || sort == null) { if (desc) Array.Reverse(r); return ff ? Split(x, r) : r; }
            uint[] key; switch (sort)
            {
                case "size": { long[] fs = null; if (r.Any(e => (at[e] & 0x10) != 0)) fs = FolderSizes(c); key = Keys(r, e => { long s = (at[e] & 0x10) != 0 ? fs[e] : x.Size(e); return s < 0x80000000L ? (uint)Math.Max(0, s) : (uint)Math.Min(uint.MaxValue, 0x80000000L + (s - 0x80000000L >> 12)); }); break; }
                case "time": { uint* p = x._mt.P; key = Keys(r, e => p[e]); break; } case "created": { uint* p = x._ct.P; key = Keys(r, e => p[e]); break; } case "attr": key = Keys(r, e => at[e]); break;
                case "path": { var d = DirRank(c); int* p = x._parent.P; key = Keys(r, e => p[e] < 0 ? 0 : (uint)d[p[e]]); break; }
                case "ext": { var ids = new Dictionary<string, uint>(); var es = new string[r.Length]; for (int i = 0; i < r.Length; i++) es[i] = (at[r[i]] & 0x10) != 0 ? "" : VItem.ExtOf(x.Name(r[i])); foreach (var s in es.Distinct().OrderBy(s => s, StringComparer.Ordinal)) ids[s] = (uint)ids.Count; key = es.Select(s => ids[s]).ToArray(); break; }
                case "runs": { var d = c.Run?.Runs.ToDictionary(z => z.Key, z => z.Value.count, StringComparer.OrdinalIgnoreCase) ?? new Dictionary<string, int>(); var by = x.Resolve(d.Keys).ToDictionary(z => z.Value, z => (uint)d[z.Key]); key = Keys(r, e => by.TryGetValue(e, out var v) ? v : 0); break; }
                default: return r;
            }
            if (desc) for (int i = 0; i < key.Length; i++) key[i] = ~key[i]; Radix(r, key); return ff && sort != "size" && sort != "time" && sort != "created" && sort != "runs" ? Split(x, r) : r;
        }
        static uint[] Keys(int[] r, Func<int, uint> f) { var k = new uint[r.Length]; Par.For(r.Length, 50000, (a, b) => { for (long i = a; i < b; i++) k[i] = f(r[i]); }); return k; }
        static int[] Split(Index x, int[] r) { var o = new int[r.Length]; int k = 0; ushort* at = x._attr.P; foreach (var e in r) if ((at[e] & 0x10) != 0) o[k++] = e; foreach (var e in r) if ((at[e] & 0x10) == 0) o[k++] = e; return o; }
        /// <summary>열쇠로 정렬 (같으면 앞의 순서 = 이름 순서 그대로)</summary>
        internal static void Radix(int[] v, uint[] k)
        {
            int n = v.Length; if (n < 2) return; var v2 = new int[n]; var k2 = new uint[n]; var a = v; var b = v2; var ka = k; var kb = k2; var cnt = new int[2048];
            foreach (int sh in new[] { 0, 11, 22 }) { Array.Clear(cnt, 0, 2048); for (int i = 0; i < n; i++) cnt[ka[i] >> sh & 2047]++; if (cnt[ka[0] >> sh & 2047] == n) continue; int s = 0; for (int i = 0; i < 2048; i++) { int t = cnt[i]; cnt[i] = s; s += t; } for (int i = 0; i < n; i++) { int p = cnt[ka[i] >> sh & 2047]++; b[p] = a[i]; kb[p] = ka[i]; } var x = a; a = b; b = x; var y = ka; ka = kb; kb = y; }
            if (a != v) Array.Copy(a, v, n);
        }
        /// <summary>폴더의 경로 순서 (나무를 이름 순서로 훑은 차례)</summary>
        static int[] DirRank(Ctx c) => c.Memo("dirrank", () =>
        {
            var x = c.X; int n = x.Count; var first = new int[n]; var next = new int[n]; for (int i = 0; i < n; i++) first[i] = next[i] = -1; int* o = x._order.P, p = x._parent.P; ushort* at = x._attr.P; var roots = new List<int>();
            for (int i = x._orderN - 1; i >= 0; i--) { int e = o[i]; if ((at[e] & 0x10) == 0) continue; int q = p[e]; if (q < 0) { roots.Add(e); continue; } next[e] = first[q]; first[q] = e; } roots.Reverse();
            var r = new int[n]; int k = 1; var st = new Stack<int>(); foreach (var z in roots) { st.Push(z); while (st.Count > 0) { int e = st.Pop(); while (e >= 0) { r[e] = k++; if (next[e] >= 0 && e != z) st.Push(next[e]); e = first[e]; } } } return r;
        });
    }
}

// 파일 이름 색인: 항목마다 정수 몇 개(이름 자리 · 부모 · 크기 · 날짜 · 속성)만 두고 이름은 한 덩어리 UTF-8 에 겹치지 않게 모은다.
//   · 항목 번호는 바뀌지 않는다 (지우면 '죽은 줄', 다시 켤 때나 많이 쌓이면 Compact 로 한꺼번에 정리하고 Epoch 를 올림)
//   · 읽기(찾기 · 화면)는 Lock 의 읽기 잠금, 바꾸기는 쓰기 잠금을 짧게
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MapNow.Find
{
    /// <summary>색인하는 드라이브(또는 폴더) 하나</summary>
    public sealed class Vol
    {
        public byte Id; public string Path;            // "C:" · "\\서버\공유" (끝의 \ 없이)
        public string Guid = "", Fs = "", Label = ""; public uint Serial;
        public int Root = -1; public bool Online = true, ById;   // ById = NTFS 파일 번호로 이어짐
        public ulong Journal; public long Usn; public DateTime Scanned;
        internal Col<int> ByRec; internal Dictionary<int, int> Links = new Dictionary<int, int>();   // 하드 링크: 항목 → 같은 파일의 다음 항목
        public string How = "";    // 화면에 보일 읽는 방법
        public override string ToString() => Path + " " + Fs;
    }

    public unsafe sealed partial class Index : IDisposable
    {
        public const byte Dead = 0xFF; const int MaxE = 100_000_000;
        public readonly ReaderWriterLockSlim Lock = new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);
        public int Count, DeadCount, Epoch, Version; public long NameLen;
        internal Col<byte> _names, _vol; internal Col<uint> _name, _size, _mt, _ct; internal Col<int> _parent, _order; internal Col<ushort> _attr; internal int _orderN;
        internal readonly Dictionary<int, long> Big = new Dictionary<int, long>();
        internal readonly List<int> _pend = new List<int>(); internal readonly List<uint> Odd = new List<uint>();
        public readonly List<Vol> Vols = new List<Vol>(); uint[] _tab; int _tabN;
        public int Alive => Count - DeadCount;

        public Index()
        {
            bool x64 = IntPtr.Size == 8; int e = x64 ? MaxE : 3_000_000; _names = new Col<byte>(x64 ? 4_000_000_000L : 150_000_000); _name = new Col<uint>(e); _parent = new Col<int>(e); _size = new Col<uint>(e); _mt = new Col<uint>(e); _ct = new Col<uint>(e); _attr = new Col<ushort>(e); _vol = new Col<byte>(e); _order = new Col<int>(e);
            _names.Ensure(1024); _names.P[0] = 0; NameLen = 1;
        }
        public void Dispose() { foreach (var c in new IDisposable[] { _names, _name, _parent, _size, _mt, _ct, _attr, _vol, _order }) c.Dispose(); foreach (var v in Vols) v.ByRec?.Dispose(); }
        public long Bytes => _names.Bytes + _name.Bytes + _parent.Bytes + _size.Bytes + _mt.Bytes + _ct.Bytes + _attr.Bytes + _vol.Bytes + _order.Bytes + Vols.Sum(v => v.ByRec?.Bytes ?? 0) + (_tab?.Length ?? 0) * 4L;

        // ── 이름 ──
        static uint Hash(byte* p, int n) { uint h = 2166136261; for (int i = 0; i < n; i++) h = (h ^ p[i]) * 16777619; return h ^ h >> 15; }
        uint Intern(string s)
        {
            if (s.Length > 32000) s = s.Substring(0, 32000); byte* b = stackalloc byte[s.Length <= 300 ? s.Length * 3 + 2 : 1]; byte[] big = s.Length > 300 ? new byte[s.Length * 3 + 2] : null;
            fixed (byte* bp = big) { byte* d = big != null ? bp : b; d[0] = Names.FlagOf(s); int n = 1 + Names.Put(s, d + 1); d[n] = 0; return Intern(d, n); }
        }
        uint Intern(byte* d, int n)
        {
            if (_tab == null) { _tab = new uint[1 << 12]; _tabN = 0; } if (_tabN * 10 > _tab.Length * 6) Grow();
            uint m = (uint)_tab.Length - 1, i = Hash(d, n) & m;
            for (; _tab[i] != 0; i = i + 1 & m) { byte* q = _names.P + _tab[i]; int k = 0; while (k <= n && q[k] == d[k]) k++; if (k > n) return _tab[i]; }
            uint off = (uint)NameLen; _names.Ensure(NameLen + n + 9); byte* t = _names.P + off; for (int k = 0; k <= n; k++) t[k] = d[k]; NameLen += n + 1; _tab[i] = off; _tabN++; if ((d[0] & Names.F_Odd) != 0) Odd.Add(off); return off;
        }
        void Grow() { var o = _tab; _tab = new uint[o.Length * 2]; uint m = (uint)_tab.Length - 1; foreach (var x in o) if (x != 0) { byte* q = _names.P + x; int n = 0; while (q[n] != 0) n++; uint i = Hash(q, n) & m; while (_tab[i] != 0) i = i + 1 & m; _tab[i] = x; } }
        /// <summary>처음 읽기가 끝난 뒤: 겹치는 이름 찾기표를 버려 메모리를 돌려줌 (그 뒤의 이름은 새 작은 표로)</summary>
        public void DropTable() { _tab = null; } public bool HasTable => _tab != null && _tab.Length > 1 << 14;

        // ── 항목 ──
        public static uint Sec(long ft) { long s = ft / 10_000_000 - 11644473600; return s <= 0 ? 0 : s >= uint.MaxValue ? uint.MaxValue : (uint)s; }
        public static DateTime Time(uint s) => s == 0 ? default(DateTime) : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s).ToLocalTime();
        int Add(Vol v, int parent, string name)
        {
            int e = Count; long n = e + 1; _name.Ensure(n); _parent.Ensure(n); _size.Ensure(n); _mt.Ensure(n); _ct.Ensure(n); _attr.Ensure(n); _vol.Ensure(n);
            _name.P[e] = name == null ? 0 : Intern(name); _parent.P[e] = parent; _vol.P[e] = name == null ? Dead : v.Id; Count = e + 1; if (name == null) DeadCount++; else _pend.Add(e); return e;
        }
        void SetName(int e, Vol v, string name) { if (_vol.P[e] == Dead) { _vol.P[e] = v.Id; DeadCount--; } _name.P[e] = Intern(name); _pend.Add(e); }
        void Put(int e, bool dir, uint attr, long size, uint mt, uint ct)
        {
            _attr.P[e] = (ushort)(attr & 0xFFEF | (dir ? 0x10u : 0)); _mt.P[e] = mt; _ct.P[e] = ct; if (dir || size < 0) size = 0;
            if (size >= uint.MaxValue) { Big[e] = size; _size.P[e] = uint.MaxValue; } else { if (_size.P[e] == uint.MaxValue) Big.Remove(e); _size.P[e] = (uint)size; }
        }
        public void Kill(int e) { if (_vol.P[e] == Dead) return; _vol.P[e] = Dead; DeadCount++; Version++; if (_size.P[e] == uint.MaxValue) { Big.Remove(e); _size.P[e] = 0; } }

        public Vol AddVol(string path)
        {
            byte id = 0; while (Vols.Any(x => x.Id == id)) id++; var v = new Vol { Id = id, Path = path }; Vols.Add(v); v.Root = Add(v, -1, path); _attr.P[v.Root] = 0x10; Version++; return v;
        }
        public void RemoveVol(Vol v) { for (int e = 0; e < Count; e++) if (_vol.P[e] == v.Id) Kill(e); v.ByRec?.Dispose(); v.ByRec = null; Vols.Remove(v); Version++; }
        public void Rename(Vol v, string path) { v.Path = path; _name.P[v.Root] = Intern(path); _pend.Add(v.Root); Version++; }
        public Vol VolOf(int e) { byte b = _vol.P[e]; foreach (var v in Vols) if (v.Id == b) return v; return null; }

        // ── NTFS 파일 번호로 ──
        public int EntryOfRec(Vol v, uint rec) => rec == 5 ? v.Root : EntryOf(v, rec);
        int EntryOf(Vol v, uint rec) => v.ByRec != null && rec < v.ByRec.Cap ? v.ByRec.P[rec] - 1 : -1;
        void Map(Vol v, uint rec, int e) { if (v.ByRec == null) v.ByRec = new Col<int>(IntPtr.Size == 8 ? 400_000_000L : 8_000_000); v.ByRec.Ensure(rec + 1L); v.ByRec.P[rec] = e + 1; }
        /// <summary>폴더의 항목. 아직 모르는 부모면 자리만 잡아 둠 (나중에 이름이 채워짐)</summary>
        int Folder(Vol v, uint rec) { if (rec == 5) { if (EntryOf(v, 5) < 0) Map(v, 5, v.Root); return v.Root; } int e = EntryOf(v, rec); if (e >= 0) return e; e = Add(v, v.Root, null); _attr.P[e] = 0x10; Map(v, rec, e); return e; }
        public static bool SkipRec(uint rec, uint parent) => rec < 24 && rec != 5 || parent == 11 || parent < 5;
        [ThreadStatic] static List<int> _old; internal readonly List<int> Fresh = new List<int>();   // Fresh = 방금 새로 자리 잡은 항목 (부모를 아는지 나중에 확인)
        /// <summary>파일 하나를 지금 모습으로 (없으면 만들고, 이름 · 자리 · 크기가 바뀌었으면 고치고, 없어졌으면 지움). 쓰기 잠금 안에서</summary>
        public void Upsert(Vol v, FileRec r, ulong[] seen = null, bool add = false)
        {
            if (r.Rec == 5) { if (EntryOf(v, 5) < 0) Map(v, 5, v.Root); return; } if (r.Rec < 24 && v.Fs == "NTFS") return;
            int first = EntryOf(v, r.Rec); var old = _old ?? (_old = new List<int>()); old.Clear(); for (int e = first; e >= 0; e = v.Links.TryGetValue(e, out var nx) ? nx : -1) old.Add(e);
            if (r.Gone || r.Names.Count == 0) { foreach (var e in old) { Kill(e); v.Links.Remove(e); } if (first >= 0) v.ByRec.P[r.Rec] = 0; return; }
            uint mt = Sec(r.Written), ct = Sec(r.Created); int prev = -1;
            for (int i = 0; i < r.Names.Count; i++)
            {
                var (pr, name) = r.Names[i]; if (SkipRec(r.Rec, pr)) continue; int par = Folder(v, pr), at = -1;
                for (int k = 0; k < old.Count; k++) if (_vol.P[old[k]] != Dead && _parent.P[old[k]] == par && Is(_name.P[old[k]], name)) { at = old[k]; old.RemoveAt(k); break; }
                if (at < 0)
                {
                    int k = old.FindIndex(x => _vol.P[x] == Dead && _name.P[x] == 0); if (k < 0 && !add && r.Names.Count == 1 && old.Count > 0) k = 0;   // 같은 자리를 다시 씀 (폴더는 자리를 지켜야 안의 것이 따라옴)
                    if (k >= 0) { at = old[k]; old.RemoveAt(k); _parent.P[at] = par; SetName(at, v, name); } else at = Add(v, par, name);
                    Version++; Fresh.Add(at);
                }
                Put(at, r.Dir, r.Attr, r.Size, mt, ct); if (seen != null) { if (at >> 6 < seen.Length) Bits.Set(seen, at); }
                if (prev < 0) Map(v, r.Rec, at); else v.Links[prev] = at; prev = at;
            }
            if (add) { foreach (var e in old) if (_vol.P[e] != Dead) { if (prev < 0) Map(v, r.Rec, e); else v.Links[prev] = e; prev = e; Put(e, r.Dir, r.Attr, r.Size, mt, ct); } } else foreach (var e in old) { Kill(e); v.Links.Remove(e); }
            if (prev >= 0) v.Links.Remove(prev); Version++;
        }
        /// <summary>방금 들어온 것 가운데 부모를 알 수 없는 것(권한이 없는 폴더 안)을 치움</summary>
        public void Settle() { bool more = true; while (more) { more = false; foreach (var e in Fresh) if (_vol.P[e] != Dead && _parent.P[e] >= 0 && _vol.P[_parent.P[e]] == Dead) { Kill(e); more = true; } } Fresh.Clear(); }
        bool Is(uint off, string s) { if (off == 0) return false; byte* p = _names.P + off + 1; int n = s.Length; for (int i = 0; i < n; i++) { char c = s[i]; if (c >= 0x80) return NameOf(off) == s; if (p[i] != c) return false; } return p[n] == 0; }
        /// <summary>다시 훑은 뒤: 이번에 보지 못한 것을 지움</summary>
        public int Sweep(Vol v, ulong[] seen, int upTo) { int n = 0; for (int e = 0; e < Count; e++) if (_vol.P[e] == v.Id && e != v.Root && e < upTo && !(e >> 6 < seen.Length && Bits.Get(seen, e))) { Kill(e); n++; } return n; }
        /// <summary>부모를 끝내 알 수 없었던 항목 치우기</summary>
        public void KillOrphans(Vol v)
        {
            bool more = true; while (more) { more = false; for (int e = 0; e < Count; e++) if (_vol.P[e] == v.Id && e != v.Root) { int p = _parent.P[e]; if (p < 0 || _vol.P[p] == Dead) { Kill(e); more = true; } } }
        }

        // ── 번호가 없는 드라이브 (FAT · 네트워크): 폴더 하나의 지금 목록과 맞추기 ──
        public sealed class Item { public string Name; public bool Dir; public uint Attr; public long Size, Created, Written; public uint Rec; }
        /// <summary>폴더 안 목록을 맞춤. 새로 생긴 하위 폴더(안을 훑어야 할 것)를 돌려줌</summary>
        public List<(int e, string name)> SyncDir(Vol v, int dir, List<Item> now, ILookup<int, int> kids = null)
        {
            var add = new List<(int, string)>(); var have = new Dictionary<string, int>(StringComparer.Ordinal);
            if (kids != null) { foreach (var e in kids[dir]) if (_vol.P[e] != Dead) have[NameOf(_name.P[e])] = e; } else for (int e = 0; e < Count; e++) if (_parent.P[e] == dir && _vol.P[e] != Dead) have[NameOf(_name.P[e])] = e;
            foreach (var i in now)
            {
                uint mt = Sec(i.Written), ct = Sec(i.Created);
                if (have.TryGetValue(i.Name, out int e) && ((_attr.P[e] & 0x10) != 0) == i.Dir) { have.Remove(i.Name); Put(e, i.Dir, i.Attr, i.Size, mt, ct); if (i.Rec != 0 && v.ById) Map(v, i.Rec, e); continue; }
                e = Add(v, dir, i.Name); Put(e, i.Dir, i.Attr, i.Size, mt, ct); if (i.Rec != 0 && v.ById) Map(v, i.Rec, e); if (i.Dir && (i.Attr & 0x400) == 0) add.Add((e, i.Name));
            }
            foreach (var e in have.Values) KillTree(e); Version++; return add;
        }
        public void KillTree(int top) { if ((_attr.P[top] & 0x10) != 0) { var s = new HashSet<int> { top }; bool more = true; while (more) { more = false; for (int e = 0; e < Count; e++) if (_vol.P[e] != Dead && !s.Contains(e) && s.Contains(_parent.P[e])) { s.Add(e); more = true; } } foreach (var e in s) Kill(e); } else Kill(top); }
#if LINUX
        static readonly StringComparer PathCmp = StringComparer.Ordinal;
        /// <summary>대소문자까지 같은 것이 있으면 그것이 먼저 (d 와 D 는 다른 폴더)</summary>
        bool Exact(string p, out int e) { e = At(p.Replace('\\', '/')); return e >= 0; }
        static string In(string p) => p.Replace('/', '\\');   // 색인 안에서는 어디서나 \ 로 나눔
#else
        static readonly StringComparer PathCmp = StringComparer.OrdinalIgnoreCase; static bool Exact(string p, out int e) { e = -1; return false; }
        static string In(string p) => p;
#endif
        /// <summary>경로 → 항목 (없으면 -1). 여러 개면 Resolve</summary>
        public int Find(string path) => Resolve(new[] { path }).Values.DefaultIfEmpty(-1).First();
        public Dictionary<string, int> Resolve(IEnumerable<string> paths)
        {
            var res = new Dictionary<string, int>(PathCmp); var todo = new List<(string full, string[] seg, int at, int e)>();
            foreach (var p0 in paths) { if (Exact(p0, out int hit)) { res[p0] = hit; continue; } var p = In(p0).TrimEnd('\\'); var v = Vols.Where(x => (p + "\\").StartsWith(x.Path + "\\", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Path.Length).FirstOrDefault(); if (v == null) continue; var rest = p.Length > v.Path.Length ? p.Substring(v.Path.Length + 1).Split('\\') : new string[0]; if (rest.Length == 0) res[p0] = v.Root; else todo.Add((p0, rest, 0, v.Root)); }
            while (todo.Count > 0)
            {
                var want = todo.GroupBy(t => t.e).ToDictionary(g => g.Key, g => g.ToList()); var next = new List<(string, string[], int, int)>();
                for (int e = 0; e < Count; e++) { if (_vol.P[e] == Dead || !want.TryGetValue(_parent.P[e], out var l)) continue; string n = null; foreach (var t in l) { if (n == null) n = NameOf(_name.P[e]); if (!string.Equals(n, t.seg[t.at], StringComparison.OrdinalIgnoreCase)) continue; if (t.at == t.seg.Length - 1) res[t.full] = e; else next.Add((t.full, t.seg, t.at + 1, e)); } }
                todo = next;
            }
            return res;
        }

        // ── 읽기 (읽기 잠금 안에서) ──
        internal string NameOf(uint off) { byte* p = _names.P + off; if (*p != 0) p++; int n = 0; while (p[n] != 0) n++; if (n <= 1000) { char* c = stackalloc char[n + 1]; return new string(c, 0, Names.Get(p, c)); } var b = new char[n]; fixed (char* c = b) return new string(c, 0, Names.Get(p, c)); }
        public string Name(int e) => NameOf(_name.P[e]);
        public bool IsDir(int e) => (_attr.P[e] & 0x10) != 0; public bool IsDead(int e) => e >= Count || _vol.P[e] == Dead; public uint Attr(int e) => _attr.P[e]; public int Parent(int e) => _parent.P[e];
        public long Size(int e) { uint s = _size.P[e]; return s != uint.MaxValue ? s : Big.TryGetValue(e, out var b) ? b : s; } public uint Written(int e) => _mt.P[e]; public uint Created(int e) => _ct.P[e];
        public string FullPath(int e)
        {
            var st = new List<string>(12); for (int k = e, g = 0; k >= 0 && g < 4096; k = _parent.P[k], g++) st.Add(Name(k)); if (st.Count == 1) return st[0].EndsWith(":") ? st[0] + "\\" : st[0]; var b = new StringBuilder(); for (int i = st.Count - 1; i >= 0; i--) { b.Append(st[i]); if (i > 0) b.Append('\\'); } return b.ToString();
        }
#if !LINUX
        /// <summary>파일을 열 때 쓰는 경로</summary>
        public string OnDisk(int e) => FullPath(e);
#endif
        public string Folder(int e) => _parent.P[e] < 0 ? "" : FullPath(_parent.P[e]);

        // ── 이름 순서 ──
        /// <summary>처음부터 다시 (이름 앞 8바이트 열쇠로 정렬하고 같은 것만 자세히)</summary>
        public void BuildOrder() { var ids = new List<int>(Alive); for (int e = 0; e < Count; e++) if (_vol.P[e] != Dead) ids.Add(e); var a = ids.ToArray(); SortNames(a); _order.Ensure(a.Length); for (int i = 0; i < a.Length; i++) _order.P[i] = a[i]; _orderN = a.Length; _pend.Clear(); }
        void SortNames(int[] a)
        {
            int n = a.Length; if (n < 2) return; var k = new ulong[n]; byte* nm = _names.P; uint* no = _name.P; Par.For(n, 20000, (x, y) => { for (long i = x; i < y; i++) k[i] = Names.Key(nm + no[a[i]] + 1); });
            Array.Sort(k, a); var runs = new List<(int, int)>(); for (int i = 0; i < n;) { int j = i + 1; while (j < n && k[j] == k[i]) j++; if (j - i > 1) runs.Add((i, j)); i = j; }
            var cmp = Comparer<int>.Create((x, y) => { int c = no[x] == no[y] ? 0 : Names.Cmp(nm + no[x] + 1, nm + no[y] + 1); return c != 0 ? c : x.CompareTo(y); });
            if (runs.Count > 0) System.Threading.Tasks.Parallel.ForEach(runs, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Par.Threads }, r => Array.Sort(a, r.Item1, r.Item2 - r.Item1, cmp));
        }
        /// <summary>새로 생긴 · 이름이 바뀐 것을 순서에 끼워 넣음 (쓰기 잠금 안에서)</summary>
        public void MergePending()
        {
            if (_pend.Count == 0) return; if (_orderN == 0 || _pend.Count > _orderN / 2) { BuildOrder(); return; }
            var p = _pend.Distinct().Where(e => _vol.P[e] != Dead).ToArray(); var ps = new HashSet<int>(_pend); _pend.Clear(); SortNames(p); _order.Ensure(_orderN + p.Length); int* o = _order.P; byte* nm = _names.P; uint* no = _name.P;
            int w = 0; for (int i = 0; i < _orderN; i++) { int e = o[i]; if (_vol.P[e] != Dead && !ps.Contains(e)) o[w++] = e; }
            int a = w - 1, b = p.Length - 1, t = w + p.Length - 1; _orderN = t + 1; while (b >= 0) { if (a >= 0 && Later(o[a], p[b])) o[t--] = o[a--]; else o[t--] = p[b--]; }
            bool Later(int x, int y) { int c = no[x] == no[y] ? 0 : Names.Cmp(nm + no[x] + 1, nm + no[y] + 1); return c != 0 ? c > 0 : x > y; }
        }
        public bool Dirty => _pend.Count > 0;

        // ── 정리 · 저장 ──
        /// <summary>죽은 줄과 안 쓰는 이름을 뺀 새 색인을 만들어 자리를 바꿈 (쓰기 잠금 안에서). 항목 번호가 모두 바뀜 → Epoch</summary>
        public void Compact()
        {
            MergePending(); var map = new int[Count]; int n = 0; for (int e = 0; e < Count; e++) map[e] = _vol.P[e] == Dead ? -1 : n++; if (n == Count) return;
            var x = new Index(); x._tab = new uint[1 << 16]; x._name.Ensure(n + 1); x._parent.Ensure(n + 1); x._size.Ensure(n + 1); x._mt.Ensure(n + 1); x._ct.Ensure(n + 1); x._attr.Ensure(n + 1); x._vol.Ensure(n + 1); x._order.Ensure(n + 1);
            for (int e = 0; e < Count; e++) { int t = map[e]; if (t < 0) continue; byte* q = _names.P + _name.P[e]; int l = 0; while (q[l] != 0) l++; x._name.P[t] = x.Intern(q, l); int p = _parent.P[e]; x._parent.P[t] = p < 0 ? -1 : map[p]; x._size.P[t] = _size.P[e]; x._mt.P[t] = _mt.P[e]; x._ct.P[t] = _ct.P[e]; x._attr.P[t] = _attr.P[e]; x._vol.P[t] = _vol.P[e]; }
            int w = 0; for (int i = 0; i < _orderN; i++) { int t = map[_order.P[i]]; if (t >= 0) x._order.P[w++] = t; }
            foreach (var b in Big.ToList()) { Big.Remove(b.Key); if (map[b.Key] >= 0) x.Big[map[b.Key]] = b.Value; } Big.Clear(); foreach (var b in x.Big) Big[b.Key] = b.Value;
            foreach (var v in Vols) { v.Root = map[v.Root]; if (v.ByRec != null) for (long r = 0; r < v.ByRec.Cap; r++) { int e = v.ByRec.P[r] - 1; if (e >= 0) v.ByRec.P[r] = map[e] + 1; } var nl = new Dictionary<int, int>(); foreach (var l in v.Links) if (map[l.Key] >= 0 && map[l.Value] >= 0) nl[map[l.Key]] = map[l.Value]; v.Links = nl; }
            Swap(ref _names, ref x._names); Swap(ref _name, ref x._name); Swap(ref _parent, ref x._parent); Swap(ref _size, ref x._size); Swap(ref _mt, ref x._mt); Swap(ref _ct, ref x._ct); Swap(ref _attr, ref x._attr); Swap(ref _vol, ref x._vol); Swap(ref _order, ref x._order);
            NameLen = x.NameLen; Count = n; DeadCount = 0; _orderN = w; Odd.Clear(); Odd.AddRange(x.Odd); _tab = null; Epoch++; Version++; x.Dispose();
        }
        static void Swap<T>(ref T a, ref T b) { var t = a; a = b; b = t; }

        const uint Magic = 0x31494853;   // SHI1
        public void Save(string file)
        {
            string tmp = file + ".tmp"; Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                var w = new BinaryWriter(fs, Encoding.UTF8); w.Write(Magic); w.Write(Count); w.Write(NameLen); w.Write(_orderN); w.Write(DeadCount); w.Write(Vols.Count);
                foreach (var v in Vols) { w.Write(v.Id); w.Write(v.Path); w.Write(v.Guid); w.Write(v.Fs); w.Write(v.Label); w.Write(v.Serial); w.Write(v.Root); w.Write(v.ById); w.Write(v.Journal); w.Write(v.Usn); w.Write(v.Scanned.ToBinary()); w.Write(v.How); w.Write(v.Links.Count); foreach (var l in v.Links) { w.Write(l.Key); w.Write(l.Value); } }
                w.Write(Big.Count); foreach (var b in Big) { w.Write(b.Key); w.Write(b.Value); } w.Write(Odd.Count); foreach (var o in Odd) w.Write(o); w.Flush();
                Pack.Write(fs, _names.P, NameLen); Pack.Write(fs, (byte*)_name.P, Count * 4L); Pack.Write(fs, (byte*)_parent.P, Count * 4L); Pack.Write(fs, (byte*)_size.P, Count * 4L); Pack.Write(fs, (byte*)_mt.P, Count * 4L); Pack.Write(fs, (byte*)_ct.P, Count * 4L); Pack.Write(fs, (byte*)_attr.P, Count * 2L); Pack.Write(fs, _vol.P, Count); Pack.Write(fs, (byte*)_order.P, _orderN * 4L);
                foreach (var v in Vols) { long n = v.ByRec?.Cap ?? 0; w.Write(n); w.Flush(); if (n > 0) Pack.Write(fs, (byte*)v.ByRec.P, n * 4); } w.Write(Magic); w.Flush();
            }
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
        /// <summary>저장한 색인 읽기. 깨졌거나 다른 판이면 null (처음부터 다시 읽게)</summary>
        public static Index Load(string file)
        {
            if (!File.Exists(file)) return null; Index x = null;
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16))
                {
                    var r = new BinaryReader(fs, Encoding.UTF8); if (r.ReadUInt32() != Magic) return null; x = new Index(); int n = r.ReadInt32(); long nl = r.ReadInt64(); int on = r.ReadInt32(); x.DeadCount = r.ReadInt32(); if (n < 0 || n > MaxE || nl < 1 || nl > 4_000_000_000L || on < 0 || on > n) throw new InvalidDataException();
                    for (int k = r.ReadInt32(); k > 0; k--) { var v = new Vol { Id = r.ReadByte(), Path = r.ReadString(), Guid = r.ReadString(), Fs = r.ReadString(), Label = r.ReadString(), Serial = r.ReadUInt32(), Root = r.ReadInt32(), ById = r.ReadBoolean(), Journal = r.ReadUInt64(), Usn = r.ReadInt64(), Scanned = DateTime.FromBinary(r.ReadInt64()), How = r.ReadString() }; for (int l = r.ReadInt32(); l > 0; l--) { int a = r.ReadInt32(); v.Links[a] = r.ReadInt32(); } if (v.Root < 0 || v.Root >= n) throw new InvalidDataException(); x.Vols.Add(v); }
                    for (int k = r.ReadInt32(); k > 0; k--) { int a = r.ReadInt32(); x.Big[a] = r.ReadInt64(); } for (int k = r.ReadInt32(); k > 0; k--) x.Odd.Add(r.ReadUInt32());
                    x._names.Ensure(nl + 9); x._name.Ensure(n + 1); x._parent.Ensure(n + 1); x._size.Ensure(n + 1); x._mt.Ensure(n + 1); x._ct.Ensure(n + 1); x._attr.Ensure(n + 1); x._vol.Ensure(n + 1); x._order.Ensure(on + 1);
                    Pack.Read(fs, x._names.P, nl); Pack.Read(fs, (byte*)x._name.P, n * 4L); Pack.Read(fs, (byte*)x._parent.P, n * 4L); Pack.Read(fs, (byte*)x._size.P, n * 4L); Pack.Read(fs, (byte*)x._mt.P, n * 4L); Pack.Read(fs, (byte*)x._ct.P, n * 4L); Pack.Read(fs, (byte*)x._attr.P, n * 2L); Pack.Read(fs, x._vol.P, n); Pack.Read(fs, (byte*)x._order.P, on * 4L);
                    foreach (var v in x.Vols) { long c = r.ReadInt64(); if (c < 0 || c > 400_000_000) throw new InvalidDataException(); if (c > 0) { v.ByRec = new Col<int>(IntPtr.Size == 8 ? 400_000_000L : 8_000_000); v.ByRec.Ensure(c); Pack.Read(fs, (byte*)v.ByRec.P, c * 4); } }
                    if (r.ReadUInt32() != Magic) throw new InvalidDataException(); x.Count = n; x.NameLen = nl; x._orderN = on;
                    // 깨진 값이 있어도 범위를 벗어나 읽지 않게
                    if (x._names.P[nl - 1] != 0) throw new InvalidDataException(); bool bad = false; Par.For(n, 100000, (a, b) => { for (long i = a; i < b; i++) if (x._name.P[i] >= nl || x._parent.P[i] >= n || x._parent.P[i] < -1) bad = true; }); for (int i = 0; i < on && !bad; i++) if ((uint)x._order.P[i] >= n) bad = true; foreach (var v in x.Vols) if (v.ByRec != null) for (long i = 0; i < v.ByRec.Cap && !bad; i++) if ((uint)v.ByRec.P[i] > n) bad = true; foreach (var o in x.Odd) if (o >= nl) bad = true; if (bad) throw new InvalidDataException();
                    return x;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is OutOfMemoryException) { x?.Dispose(); return null; }
        }
    }
}

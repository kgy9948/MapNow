// NTFS 의 파일 표(MFT)를 직접 읽음. 앱과 색인 서비스가 같은 파일을 씀.
//   · 디스크 내용은 믿지 않는다: 모든 자리 · 길이를 확인하고, 이상한 기록은 건너뜀 (안전한 배열만 쓰고 포인터는 쓰지 않음)
//   · 메모리와 시간에 한도가 있다: 넘으면 그 드라이브는 그만둠 (지어낸 디스크로 PC 를 멎게 할 수 없게)
//   · 파일 내용은 절대 내보내지 않는다: 이름 · 부모 · 크기 · 날짜 · 속성만
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MapNow.Find
{
    /// <summary>파일 하나의 지금 모습 (MFT · 저널 · 폴더 훑기가 모두 이것으로 알려 줌)</summary>
    public sealed class FileRec
    {
        public uint Rec; public ushort Seq; public bool Dir, Gone; public uint Attr; public long Size, Created, Written;   // 시간은 FILETIME
        public List<(uint parent, string name)> Names = new List<(uint, string)>(1);
        internal bool List; internal uint Base; internal ushort BaseSeq; internal bool HasSize; internal HashSet<(uint, string)> Set;
        /// <summary>메모리에서 차지하는 크기 (어림)</summary>
        internal long Cost { get { long n = 200; foreach (var (_, s) in Names) n += 64 + 2 * s.Length; return n; } }
    }

    /// <summary>한도를 넘음: 지어냈거나 망가진 디스크. 다시 물어도 같음</summary>
    public sealed class TooMuch : Exception { public TooMuch(string s) : base(s) { } }
    /// <summary>지금은 자리가 없음: 조금 뒤에 다시</summary>
    public sealed class BusyNow : IOException { public BusyNow() : base("busy") { } }
    /// <summary>읽는 동안 붙잡아 두는 기록의 메모리: 드라이브 하나에 256 MB, 모두 합쳐 512 MB</summary>
    public sealed class Budget : IDisposable
    {
        public static long One = 256L << 20, Total = 512L << 20; static long _all; long _mine; public static long InUse => Interlocked.Read(ref _all);
        public void Take(long n) { _mine += n; long all = Interlocked.Add(ref _all, n); if (_mine > One) throw new TooMuch("memory"); if (all > Total) throw new BusyNow(); }
        public void Dispose() { Interlocked.Add(ref _all, -_mine); _mine = 0; }
    }

    /// <summary>디스크(또는 시험용 이미지)의 어느 자리든 읽기. 자리 · 길이는 섹터의 배수로 부름</summary>
    public interface IDisk { int Read(long at, byte[] buf, int off, int count); }
    public sealed class StreamDisk : IDisk { readonly Stream _s; public StreamDisk(Stream s) { _s = s; } public int Read(long at, byte[] b, int o, int n) { lock (_s) { _s.Position = at; int k = 0; while (k < n) { int r = _s.Read(b, o + k, n - k); if (r <= 0) break; k += r; } return k; } } }

    public sealed class Ntfs
    {
        readonly IDisk _d; public readonly int Sector, Cluster, RecSize; readonly List<(long vcn, long lcn, long len)> _runs = new List<(long, long, long)>(); public readonly long Records; readonly long _mft, _clusters; public const int MaxRuns = 100_000, MaxNames = 1024;   /* NTFS 의 하드 링크는 파일마다 1024 개까지 */ /// <summary>읽지 못해 건너뛴 기록 수 (0 이 아니면 '없는 파일' 이라고 말할 수 없음)</summary>
        public long Skipped; int _fails; /// <summary>이름표가 몇 조각인지</summary>
        public int Pieces => _runs.Count;
        static ushort U2(byte[] b, int i) => (ushort)(b[i] | b[i + 1] << 8); static uint U4(byte[] b, int i) => (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24); static long I8(byte[] b, int i) => (long)((ulong)U4(b, i) | (ulong)U4(b, i + 4) << 32); static long U6(byte[] b, int i) => (long)((ulong)U4(b, i) | (ulong)U2(b, i + 4) << 32);

        public Ntfs(IDisk d, CancellationToken ct = default(CancellationToken))
        {
            _d = d; var b = new byte[4096]; if (d.Read(0, b, 0, 4096) < 512 || b[3] != 'N' || b[4] != 'T' || b[5] != 'F' || b[6] != 'S') throw new InvalidDataException("not NTFS");
            Sector = U2(b, 0x0B); if (Sector < 256 || Sector > 4096 || (Sector & Sector - 1) != 0) throw new InvalidDataException("sector"); int spc = b[0x0D]; if (spc > 0x80) spc = 1 << Math.Min(30, 256 - spc); if (spc == 0 || (long)spc * Sector > 4 << 20 || (spc & spc - 1) != 0) throw new InvalidDataException("cluster"); Cluster = spc * Sector;
            int r = (sbyte)b[0x40]; long rs = r < 0 ? r < -20 ? 0 : 1L << -r : (long)r * Cluster; if (rs < 512 || rs > 65536 || (rs & rs - 1) != 0) throw new InvalidDataException("record"); RecSize = (int)rs; _mft = I8(b, 0x30); long sectors = I8(b, 0x28); if (sectors <= 0 || sectors > (1L << 60) / Sector) throw new InvalidDataException("size"); _clusters = sectors / spc; if (_mft <= 0 || _mft >= _clusters) throw new InvalidDataException("mft");
            // $MFT 자신의 자리: 조각나 있으면 속성 목록을 따라 이어지는 기록까지
            var m = new byte[RecSize]; if (Disk(_mft * Cluster, m, RecSize) < RecSize || !Fix(m, 0)) throw new InvalidDataException("mft record"); long size = 0; byte[] list = null;
            foreach (var (type, at, len, nr, nameLen) in Attrs(m, 0)) { if (type == 0x80 && nameLen == 0 && nr) { if (I8(m, at + 0x10) == 0) size = I8(m, at + 0x30); Runs(m, at, len, _runs); } if (type == 0x20) list = nr ? Data(m, at, len) : Value(m, at, len); }
            if (_runs.Count == 0) throw new InvalidDataException("mft runs");
            if (list != null)
            {
                var refs = new List<(long vcn, uint rec)>(); for (int i = 0; i + 26 <= list.Length;) { int l = U2(list, i + 4); if (l < 26 || i + l > list.Length) break; if (U4(list, i) == 0x80 && list[i + 6] == 0) refs.Add((I8(list, i + 8), (uint)U6(list, i + 16))); i += l; }
                var once = new HashSet<uint> { 0 }; foreach (var (vcn, rec) in refs.OrderBy(x => x.vcn)) { if (!once.Add(rec)) continue; ct.ThrowIfCancellationRequested(); var e = Record(rec); if (e == null) continue; foreach (var (type, at, len, nr, nameLen) in Attrs(e, 0)) if (type == 0x80 && nameLen == 0 && nr) Runs(e, at, len, _runs); }
            }
            _runs.Sort((x, y) => x.vcn.CompareTo(y.vcn)); 
            // 조각이 서로 겹치면 같은 자리를 여러 번 읽게 만든 것
            long end = 0; foreach (var (v, l, n) in _runs) { if (v < end) throw new TooMuch("mft overlap"); end = v + n; } end = 0; foreach (var (v, l, n) in _runs.OrderBy(x => x.lcn)) { if (l < end) throw new TooMuch("mft overlap"); end = l + n; }
            var z = _runs[_runs.Count - 1]; long have = (z.vcn + z.len) * Cluster; Records = Math.Min(uint.MaxValue - 1, Math.Min(size > 0 ? size : have, have) / RecSize);
        }

        /// <summary>섹터에 맞춰 읽기 (볼륨을 직접 읽을 때는 자리 · 길이가 섹터의 배수여야 함)</summary>
        int Disk(long at, byte[] b, int n) { int al = Math.Max(Sector, 512), lead = (int)(at % al); if (lead == 0 && n % al == 0) return _d.Read(at, b, 0, n); int full = (lead + n + al - 1) / al * al; var t = new byte[full]; int k = _d.Read(at - lead, t, 0, full) - lead; k = Math.Max(0, Math.Min(n, k)); Buffer.BlockCopy(t, lead, b, 0, k); return k; }
        /// <summary>MFT 파일 안의 자리에서 읽기 (조각을 이어서)</summary>
        int Mft(long pos, byte[] b, int off, int n)
        {
            if (pos < 0) return 0; int done = 0; while (done < n)
            {
                long v = (pos + done) / Cluster; int lo = 0, hi = _runs.Count - 1, hit = -1; while (lo <= hi) { int mid = lo + hi >> 1; if (_runs[mid].vcn > v) hi = mid - 1; else { hit = mid; lo = mid + 1; } }
                if (hit < 0 || v >= _runs[hit].vcn + _runs[hit].len) return done; var r = _runs[hit]; long into = pos + done - r.vcn * Cluster, left = r.len * Cluster - into; int k = (int)Math.Min(n - done, left); if (r.lcn < 0) { Array.Clear(b, off + done, k); done += k; continue; }
                if (off + done == 0) { int g = Disk(r.lcn * Cluster + into, b, k); done += g; if (g < k) return done; } else { var t = new byte[k]; int g = Disk(r.lcn * Cluster + into, t, k); Buffer.BlockCopy(t, 0, b, off + done, g); done += g; if (g < k) return done; }
            }
            return done;
        }
        byte[] Record(uint rec) { var b = new byte[RecSize]; return Mft((long)rec * RecSize, b, 0, RecSize) == RecSize && Fix(b, 0) ? b : null; }

        /// <summary>Windows 가 건네준 기록은 확인 값을 이미 되돌려 놓은 것이라 맞지 않아도 됨</summary>
        [ThreadStatic] static bool Ready;
        /// <summary>섹터 끝의 확인 값을 되돌림. 맞지 않으면 (쓰다 만 기록) false</summary>
        bool Fix(byte[] b, int o)
        {
            if (o + RecSize > b.Length || b[o] != 'F' || b[o + 1] != 'I' || b[o + 2] != 'L' || b[o + 3] != 'E') return false; int u = U2(b, o + 4), n = U2(b, o + 6); if (n < 2 || u < 0x28 || u + n * 2 > RecSize) return false; int step = 512; if ((n - 1) * step > RecSize) return false;
            for (int i = 1; i < n; i++) { int at = o + i * step - 2; if (b[at] != b[o + u] || b[at + 1] != b[o + u + 1]) return Ready; }
            for (int i = 1; i < n; i++) { int at = o + i * step - 2; b[at] = b[o + u + i * 2]; b[at + 1] = b[o + u + i * 2 + 1]; } return true;
        }
        /// <summary>기록 안의 속성들: 종류 · 자리 · 길이 · 밖에 있는지 · 이름 길이</summary>
        IEnumerable<(uint type, int at, int len, bool nr, int nameLen)> Attrs(byte[] b, int o)
        {
            int used = (int)Math.Min(U4(b, o + 0x18), (uint)RecSize), at = U2(b, o + 0x14); while (at >= 0x28 && at + 8 <= used) { uint t = U4(b, o + at); if (t == 0xFFFFFFFF) yield break; uint l = U4(b, o + at + 4); if (l < 0x18 || l > used - at) yield break; bool nr = b[o + at + 8] != 0; if (!nr || l >= 0x40) yield return (t, o + at, (int)l, nr, b[o + at + 9]); at += (int)l; }
        }
        static byte[] Value(byte[] b, int at, int len) { uint n = U4(b, at + 0x10); int o = U2(b, at + 0x14); if (o < 0x18 || n > len - o || o > len) return null; var r = new byte[n]; Buffer.BlockCopy(b, at + o, r, 0, (int)n); return r; }
        /// <summary>조각 목록. 비어 있는(sparse) 조각 · 볼륨 밖을 가리키는 조각은 있을 수 없는 것이라 그만둠</summary>
        void Runs(byte[] b, int at, int len, List<(long, long, long)> to)
        {
            long vcn = I8(b, at + 0x10), lcn = 0; int i = U2(b, at + 0x20); if (vcn < 0 || vcn > _clusters) throw new TooMuch("vcn"); while (i < len)
            {
                int h = b[at + i++]; if (h == 0) return; int nl = h & 15, no = h >> 4; if (nl == 0 || nl > 8 || no > 8 || i + nl + no > len) throw new InvalidDataException("run"); long n = 0; for (int k = 0; k < nl; k++) n |= (long)b[at + i + k] << 8 * k; i += nl; long d = 0; for (int k = 0; k < no; k++) d |= (long)b[at + i + k] << 8 * k; if (no > 0 && no < 8 && (b[at + i + no - 1] & 0x80) != 0) d |= -1L << 8 * no; i += no;
                if (n <= 0 || n > _clusters - vcn) throw new TooMuch("run length"); if (no == 0) throw new TooMuch("sparse"); if (d > _clusters || d < -_clusters) throw new TooMuch("run place"); lcn += d; if (lcn < 0 || lcn > _clusters - n) throw new TooMuch("run place"); if (to.Count >= MaxRuns) throw new TooMuch("runs"); to.Add((vcn, lcn, n)); vcn += n;
            }
        }
        /// <summary>기록 밖에 있는 작은 속성(속성 목록) 읽기</summary>
        byte[] Data(byte[] b, int at, int len)
        {
            var r = new List<(long, long, long)>(); try { Runs(b, at, len, r); } catch (Exception ex) when (ex is InvalidDataException || ex is TooMuch) { return null; } long size = I8(b, at + 0x30); if (size <= 0 || size > 4 << 20) return null; var o = new byte[size]; foreach (var (v, l, n) in r) { long pos = v * Cluster; if (pos >= size || l < 0) continue; int k = (int)Math.Min(n * Cluster, size - pos); var t = new byte[k]; if (Disk(l * Cluster, t, k) < k) return null; Buffer.BlockCopy(t, 0, o, (int)pos, k); }
            return o;
        }

        /// <summary>기록 하나에서 알 수 있는 것 (쓰지 않는 기록이면 null)</summary>
        FileRec Parse(byte[] b, int o, uint rec) => Parse(b, o, rec, out _);
        FileRec Parse(byte[] b, int o, uint rec, out bool torn)
        {
            torn = false; if (!Fix(b, o)) { torn = b[o] == 'F' && b[o + 1] == 'I' && b[o + 2] == 'L' && b[o + 3] == 'E' || b[o] == 'B' && b[o + 1] == 'A' && b[o + 2] == 'A' && b[o + 3] == 'D'; return null; } int fl = U2(b, o + 0x16); if ((fl & 1) == 0) return null; var r = new FileRec { Rec = rec, Seq = U2(b, o + 0x10), Dir = (fl & 2) != 0, Base = (uint)U6(b, o + 0x20), BaseSeq = U2(b, o + 0x26) };
            foreach (var (type, at, len, nr, nameLen) in Attrs(b, o))
            {
                if (type == 0x20) { r.List = true; continue; }
                if (type == 0x10 && !nr) { int v = at + U2(b, at + 0x14); if (v + 0x24 > at + len) continue; r.Created = I8(b, v); r.Written = I8(b, v + 8); r.Attr = U4(b, v + 0x20); }
                else if (type == 0x30 && !nr) { int v = at + U2(b, at + 0x14); if (v + 0x42 > at + len) continue; int n = b[v + 0x40]; if (b[v + 0x41] == 2 || n == 0 || v + 0x42 + n * 2 > at + len) continue; var c = new char[n]; for (int i = 0; i < n; i++) c[i] = (char)U2(b, v + 0x42 + i * 2); long up = U6(b, v); if (up < Records + (1 << 20) && r.Names.Count < MaxNames) r.Names.Add(((uint)up, new string(c))); }   // 있을 수 없는 부모 번호는 버림
                else if (type == 0x80 && nameLen == 0) { if (!nr) { r.Size = U4(b, at + 0x10); r.HasSize = true; } else if (I8(b, at + 0x10) == 0) { r.Size = Math.Max(0, I8(b, at + 0x30)); r.HasSize = true; } }
            }
            return r;
        }
        static bool Join(FileRec a, FileRec x) { if (x.Base != a.Rec || x.BaseSeq != a.Seq) return false; if (x.Names.Count > 0) { if (a.Set == null) a.Set = new HashSet<(uint, string)>(a.Names); foreach (var n in x.Names) if (a.Names.Count < MaxNames && a.Set.Add(n)) a.Names.Add(n); } if (x.HasSize) { a.Size = x.Size; a.HasSize = true; } if (x.Written != 0 && a.Written == 0) { a.Created = x.Created; a.Written = x.Written; a.Attr = x.Attr; } return true; }

        /// <summary>모든 파일 (쓰이는 기록만). 이어지는 기록은 본 기록에 합쳐서</summary>
        public void All(Action<FileRec> got, CancellationToken ct, Action<long> prog = null, int threads = 4)
        {
            int per = Math.Max(1, (4 << 20) / RecSize); var buf = new byte[per * RecSize]; var o = new FileRec[per]; var held = new Dictionary<uint, FileRec>(); var ext = new List<FileRec>();
            using (var mem = new Budget()) {
            for (long at = 0; at < Records; at += per)
            {
                ct.ThrowIfCancellationRequested(); int n = (int)Math.Min(per, Records - at), g = Mft(at * RecSize, buf, 0, n * RecSize) / RecSize; if (g < n) { Again(at, buf, g, n, ct); g = n; } long a0 = at;
                int parts = Math.Max(1, Math.Min(threads, g / 200)); Parallel.For(0, parts, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, threads) }, p => { for (int i = g * p / parts; i < g * (p + 1L) / parts; i++) { bool torn = false; try { o[i] = Parse(buf, i * RecSize, (uint)(a0 + i), out torn); if (torn) { var z = new byte[RecSize]; if (Mft((a0 + i) * RecSize, z, 0, RecSize) == RecSize) o[i] = Parse(z, 0, (uint)(a0 + i), out torn); } } catch (IndexOutOfRangeException) { o[i] = null; torn = true; } if (torn) Interlocked.Increment(ref Skipped); } });
                for (int i = 0; i < g; i++) { var r = o[i]; if (r == null) continue; if (r.Base != 0) { if (r.Names.Count > 0 || r.HasSize || r.Written != 0) { mem.Take(r.Cost); ext.Add(r); } } else if (r.List) { mem.Take(r.Cost); held[r.Rec] = r; } else if (r.Names.Count > 0) got(r); }
                prog?.Invoke(at + g);
            }
            if (Skipped > Records / 2) throw new InvalidDataException("unreadable"); int k = 0;
            foreach (var x in ext) { if ((++k & 1023) == 0) ct.ThrowIfCancellationRequested(); if (held.TryGetValue(x.Base, out var b)) Join(b, x); } foreach (var h in held.Values) { if ((++k & 1023) == 0) ct.ThrowIfCancellationRequested(); if (h.Names.Count > 0) got(h); }
            }
        }
        /// <summary>한 번에 읽히지 않은 묶음을 잘게 나눠 다시. 그래도 안 되는 것은 비워 두고 셈 (너무 많으면 잘게 나누기를 그만둠)</summary>
        void Again(long at, byte[] buf, int from, int to, CancellationToken ct)
        {
            int step = Math.Max(1, 4096 / RecSize); for (int i = from; i < to; i += step) { ct.ThrowIfCancellationRequested(); int n = Math.Min(step, to - i); if (_fails > 256) { Array.Clear(buf, i * RecSize, (to - i) * RecSize); Skipped += to - i; return; } int g = Mft((at + i) * RecSize, buf, i * RecSize, n * RecSize) / RecSize; if (g < n) { _fails++; Array.Clear(buf, (i + g) * RecSize, (n - g) * RecSize); Skipped += n - g; } }
        }

        /// <summary>파일 하나 (저널이 바뀌었다고 알려 준 것). record = 지금 기록을 주는 함수 (없는 번호면 null, 읽지 못했으면 빈 배열). 쓰이지 않으면 Gone, 알 수 없으면 null</summary>
        public FileRec One(uint rec, Func<uint, byte[]> record) { Ready = true; try { return One_(rec, record); } finally { Ready = false; } }
        FileRec One_(uint rec, Func<uint, byte[]> record)
        {
            FileRec Get(uint n) { var b = record(n); if (b == null || b.Length < RecSize) return null; try { return Parse(b, 0, n); } catch (IndexOutOfRangeException) { return null; } }
            // 읽지 못한 것 · 깨진 것을 '지워졌다' 고 하지 않음
            FileRec No(uint n) { var b = record(n); return b != null && (b.Length < RecSize || !Fix(b, 0) || (U2(b, 0x16) & 1) != 0) ? null : new FileRec { Rec = n, Gone = true }; }
            var r = Get(rec); if (r == null) return No(rec); if (r.Base != 0) { rec = r.Base; r = Get(rec); if (r == null) return No(rec); if (r.Base != 0) return new FileRec { Rec = rec, Gone = true }; }
            if (r.List)
            {
                var b = record(rec); byte[] l = null; if (b != null && b.Length >= RecSize && Fix(b, 0)) foreach (var (type, at, len, nr, _) in Attrs(b, 0)) if (type == 0x20) l = nr ? Data(b, at, len) : Value(b, at, len);
                if (l != null) { var more = new HashSet<uint>(); for (int i = 0; i + 26 <= l.Length && more.Count < 4096;) { int n = U2(l, i + 4); if (n < 26 || i + n > l.Length) break; uint t = U4(l, i), x = (uint)U6(l, i + 16); if (x != rec && (t == 0x30 || t == 0x80 && l[i + 6] == 0 || t == 0x10)) more.Add(x); i += n; } foreach (var x in more) { var e = Get(x); if (e != null) Join(r, e); } }
            }
            if (r.Names.Count == 0) r.Gone = true; return r;
        }
        /// <summary>이미지에서 기록을 바로 (시험용)</summary>
        public byte[] RawRecord(uint rec) { var b = new byte[RecSize]; return rec < Records && Mft((long)rec * RecSize, b, 0, RecSize) == RecSize ? b : null; }
    }
}

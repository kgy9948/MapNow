// NTFS 의 파일 표(MFT)를 직접 읽음. 앱과 색인 서비스가 같은 파일을 씀.
//   · 디스크 내용은 믿지 않는다: 모든 자리 · 길이를 확인하고, 이상한 기록은 건너뜀 (안전한 배열만 쓰고 포인터는 쓰지 않음)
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
        internal bool List; internal uint Base; internal ushort BaseSeq; internal bool HasSize;
    }

    /// <summary>디스크(또는 시험용 이미지)의 어느 자리든 읽기. 자리 · 길이는 섹터의 배수로 부름</summary>
    public interface IDisk { int Read(long at, byte[] buf, int off, int count); }
    public sealed class StreamDisk : IDisk { readonly Stream _s; public StreamDisk(Stream s) { _s = s; } public int Read(long at, byte[] b, int o, int n) { lock (_s) { _s.Position = at; int k = 0; while (k < n) { int r = _s.Read(b, o + k, n - k); if (r <= 0) break; k += r; } return k; } } }

    public sealed class Ntfs
    {
        readonly IDisk _d; public readonly int Sector, Cluster, RecSize; readonly List<(long vcn, long lcn, long len)> _runs = new List<(long, long, long)>(); public readonly long Records; readonly long _mft; /// <summary>이름표가 몇 조각인지</summary>
        public int Pieces => _runs.Count;
        static ushort U2(byte[] b, int i) => (ushort)(b[i] | b[i + 1] << 8); static uint U4(byte[] b, int i) => (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24); static long I8(byte[] b, int i) => (long)((ulong)U4(b, i) | (ulong)U4(b, i + 4) << 32); static long U6(byte[] b, int i) => (long)((ulong)U4(b, i) | (ulong)U2(b, i + 4) << 32);

        public Ntfs(IDisk d)
        {
            _d = d; var b = new byte[4096]; if (d.Read(0, b, 0, 4096) < 512 || b[3] != 'N' || b[4] != 'T' || b[5] != 'F' || b[6] != 'S') throw new InvalidDataException("not NTFS");
            Sector = U2(b, 0x0B); if (Sector < 256 || Sector > 4096 || (Sector & Sector - 1) != 0) throw new InvalidDataException("sector"); int spc = b[0x0D]; if (spc > 0x80) spc = 1 << Math.Min(30, 256 - spc); if (spc == 0 || (long)spc * Sector > 4 << 20 || (spc & spc - 1) != 0) throw new InvalidDataException("cluster"); Cluster = spc * Sector;
            int r = (sbyte)b[0x40]; long rs = r < 0 ? r < -20 ? 0 : 1L << -r : (long)r * Cluster; if (rs < 512 || rs > 65536 || (rs & rs - 1) != 0) throw new InvalidDataException("record"); RecSize = (int)rs; _mft = I8(b, 0x30); if (_mft <= 0 || _mft > long.MaxValue / Cluster / 4) throw new InvalidDataException("mft");
            // $MFT 자신의 자리: 조각나 있으면 속성 목록을 따라 이어지는 기록까지
            var m = new byte[RecSize]; if (Disk(_mft * Cluster, m, RecSize) < RecSize || !Fix(m, 0)) throw new InvalidDataException("mft record"); long size = 0; byte[] list = null;
            foreach (var (type, at, len, nr, nameLen) in Attrs(m, 0)) { if (type == 0x80 && nameLen == 0 && nr) { if (I8(m, at + 0x10) == 0) size = I8(m, at + 0x30); Runs(m, at, len, _runs); } if (type == 0x20) list = nr ? Data(m, at, len) : Value(m, at, len); }
            if (_runs.Count == 0) throw new InvalidDataException("mft runs");
            if (list != null)
            {
                var refs = new List<(long vcn, uint rec)>(); for (int i = 0; i + 26 <= list.Length;) { int l = U2(list, i + 4); if (l < 26 || i + l > list.Length) break; if (U4(list, i) == 0x80 && list[i + 6] == 0) refs.Add((I8(list, i + 8), (uint)U6(list, i + 16))); i += l; }
                foreach (var (vcn, rec) in refs.OrderBy(x => x.vcn)) { if (rec == 0) continue; var e = Record(rec); if (e == null) continue; foreach (var (type, at, len, nr, nameLen) in Attrs(e, 0)) if (type == 0x80 && nameLen == 0 && nr) Runs(e, at, len, _runs); }
            }
            _runs.Sort((x, y) => x.vcn.CompareTo(y.vcn)); long have = _runs.Sum(x => x.len) * Cluster; Records = Math.Min(uint.MaxValue - 1, Math.Min(size > 0 ? size : have, have) / RecSize);
        }

        /// <summary>섹터에 맞춰 읽기 (볼륨을 직접 읽을 때는 자리 · 길이가 섹터의 배수여야 함)</summary>
        int Disk(long at, byte[] b, int n) { int al = Math.Max(Sector, 512), lead = (int)(at % al); if (lead == 0 && n % al == 0) return _d.Read(at, b, 0, n); int full = (lead + n + al - 1) / al * al; var t = new byte[full]; int k = _d.Read(at - lead, t, 0, full) - lead; k = Math.Max(0, Math.Min(n, k)); Buffer.BlockCopy(t, lead, b, 0, k); return k; }
        /// <summary>MFT 파일 안의 자리에서 읽기 (조각을 이어서)</summary>
        int Mft(long pos, byte[] b, int off, int n)
        {
            int done = 0; while (done < n)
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
            if (b[o] != 'F' || b[o + 1] != 'I' || b[o + 2] != 'L' || b[o + 3] != 'E') return false; int u = U2(b, o + 4), n = U2(b, o + 6); if (n < 2 || u < 0x28 || u + n * 2 > RecSize) return false; int step = 512; if ((n - 1) * step > RecSize) return false;
            for (int i = 1; i < n; i++) { int at = o + i * step - 2; if (b[at] != b[o + u] || b[at + 1] != b[o + u + 1]) return Ready; }
            for (int i = 1; i < n; i++) { int at = o + i * step - 2; b[at] = b[o + u + i * 2]; b[at + 1] = b[o + u + i * 2 + 1]; } return true;
        }
        /// <summary>기록 안의 속성들: 종류 · 자리 · 길이 · 밖에 있는지 · 이름 길이</summary>
        IEnumerable<(uint type, int at, int len, bool nr, int nameLen)> Attrs(byte[] b, int o)
        {
            int used = (int)Math.Min(U4(b, o + 0x18), (uint)RecSize), at = U2(b, o + 0x14); while (at >= 0x28 && at + 8 <= used) { uint t = U4(b, o + at); if (t == 0xFFFFFFFF) yield break; uint l = U4(b, o + at + 4); if (l < 0x18 || l > used - at) yield break; bool nr = b[o + at + 8] != 0; if (!nr || l >= 0x40) yield return (t, o + at, (int)l, nr, b[o + at + 9]); at += (int)l; }
        }
        static byte[] Value(byte[] b, int at, int len) { uint n = U4(b, at + 0x10); int o = U2(b, at + 0x14); if (o < 0x18 || n > len - o || o > len) return null; var r = new byte[n]; Buffer.BlockCopy(b, at + o, r, 0, (int)n); return r; }
        static void Runs(byte[] b, int at, int len, List<(long, long, long)> to)
        {
            long vcn = I8(b, at + 0x10), lcn = 0; int i = U2(b, at + 0x20); if (vcn < 0) return; while (i < len)
            {
                int h = b[at + i++]; if (h == 0) return; int nl = h & 15, no = h >> 4; if (nl == 0 || nl > 8 || no > 8 || i + nl + no > len) return; long n = 0; for (int k = 0; k < nl; k++) n |= (long)b[at + i + k] << 8 * k; i += nl; long d = 0; for (int k = 0; k < no; k++) d |= (long)b[at + i + k] << 8 * k; if (no > 0 && no < 8 && (b[at + i + no - 1] & 0x80) != 0) d |= -1L << 8 * no; i += no;
                if (n <= 0 || n > 1L << 40) return; if (no == 0) to.Add((vcn, -1, n)); else { lcn += d; if (lcn < 0 || lcn > 1L << 44) return; to.Add((vcn, lcn, n)); } vcn += n; if (vcn < 0) return;
            }
        }
        /// <summary>기록 밖에 있는 작은 속성(속성 목록) 읽기</summary>
        byte[] Data(byte[] b, int at, int len)
        {
            var r = new List<(long, long, long)>(); Runs(b, at, len, r); long size = I8(b, at + 0x30); if (size <= 0 || size > 4 << 20) return null; var o = new byte[size]; foreach (var (v, l, n) in r) { long pos = v * Cluster; if (pos >= size || l < 0) continue; int k = (int)Math.Min(n * Cluster, size - pos); var t = new byte[k]; if (Disk(l * Cluster, t, k) < k) return null; Buffer.BlockCopy(t, 0, o, (int)pos, k); }
            return o;
        }

        /// <summary>기록 하나에서 알 수 있는 것 (쓰지 않는 기록이면 null)</summary>
        FileRec Parse(byte[] b, int o, uint rec)
        {
            if (!Fix(b, o)) return null; int fl = U2(b, o + 0x16); if ((fl & 1) == 0) return null; var r = new FileRec { Rec = rec, Seq = U2(b, o + 0x10), Dir = (fl & 2) != 0, Base = (uint)U6(b, o + 0x20), BaseSeq = U2(b, o + 0x26) };
            foreach (var (type, at, len, nr, nameLen) in Attrs(b, o))
            {
                if (type == 0x20) { r.List = true; continue; }
                if (type == 0x10 && !nr) { int v = at + U2(b, at + 0x14); if (v + 0x24 > at + len) continue; r.Created = I8(b, v); r.Written = I8(b, v + 8); r.Attr = U4(b, v + 0x20); }
                else if (type == 0x30 && !nr) { int v = at + U2(b, at + 0x14); if (v + 0x42 > at + len) continue; int n = b[v + 0x40]; if (b[v + 0x41] == 2 || n == 0 || v + 0x42 + n * 2 > at + len) continue; var c = new char[n]; for (int i = 0; i < n; i++) c[i] = (char)U2(b, v + 0x42 + i * 2); r.Names.Add(((uint)U6(b, v), new string(c))); }
                else if (type == 0x80 && nameLen == 0) { if (!nr) { r.Size = U4(b, at + 0x10); r.HasSize = true; } else if (I8(b, at + 0x10) == 0) { r.Size = Math.Max(0, I8(b, at + 0x30)); r.HasSize = true; } }
            }
            return r;
        }
        static bool Join(FileRec a, FileRec x) { if (x.Base != a.Rec || x.BaseSeq != a.Seq) return false; foreach (var n in x.Names) if (!a.Names.Contains(n)) a.Names.Add(n); if (x.HasSize) { a.Size = x.Size; a.HasSize = true; } if (x.Written != 0 && a.Written == 0) { a.Created = x.Created; a.Written = x.Written; a.Attr = x.Attr; } return true; }

        /// <summary>모든 파일 (쓰이는 기록만). 이어지는 기록은 본 기록에 합쳐서</summary>
        public void All(Action<FileRec> got, CancellationToken ct, Action<long> prog = null, int threads = 4)
        {
            int per = Math.Max(1, (4 << 20) / RecSize); var buf = new byte[per * RecSize]; var o = new FileRec[per]; var held = new Dictionary<uint, FileRec>(); var ext = new List<FileRec>();
            for (long at = 0; at < Records; at += per)
            {
                ct.ThrowIfCancellationRequested(); int n = (int)Math.Min(per, Records - at), g = Mft(at * RecSize, buf, 0, n * RecSize) / RecSize; if (g == 0) continue; long a0 = at;
                int parts = Math.Max(1, Math.Min(threads, g / 200)); Parallel.For(0, parts, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, threads) }, p => { for (int i = g * p / parts; i < g * (p + 1L) / parts; i++) { try { o[i] = Parse(buf, i * RecSize, (uint)(a0 + i)); } catch (IndexOutOfRangeException) { o[i] = null; } } });
                for (int i = 0; i < g; i++) { var r = o[i]; if (r == null) continue; if (r.Base != 0) ext.Add(r); else if (r.List) held[r.Rec] = r; else if (r.Names.Count > 0) got(r); }
                prog?.Invoke(at + g);
            }
            foreach (var x in ext) if (held.TryGetValue(x.Base, out var b)) Join(b, x); foreach (var h in held.Values) if (h.Names.Count > 0) got(h);
        }

        /// <summary>파일 하나 (저널이 바뀌었다고 알려 준 것). record = 지금 기록을 주는 함수. 쓰이지 않으면 Gone</summary>
        public FileRec One(uint rec, Func<uint, byte[]> record) { Ready = true; try { return One_(rec, record); } finally { Ready = false; } }
        FileRec One_(uint rec, Func<uint, byte[]> record)
        {
            FileRec Get(uint n) { var b = record(n); if (b == null || b.Length < RecSize) return null; try { return Parse(b, 0, n); } catch (IndexOutOfRangeException) { return null; } }
            var r = Get(rec); if (r == null) return new FileRec { Rec = rec, Gone = true }; if (r.Base != 0) { rec = r.Base; r = Get(rec); if (r == null || r.Base != 0) return new FileRec { Rec = rec, Gone = true }; }
            if (r.List)
            {
                var b = record(rec); byte[] l = null; if (b != null && Fix(b, 0)) foreach (var (type, at, len, nr, _) in Attrs(b, 0)) if (type == 0x20) l = nr ? Data(b, at, len) : Value(b, at, len);
                if (l != null) { var more = new HashSet<uint>(); for (int i = 0; i + 26 <= l.Length && more.Count < 4096;) { int n = U2(l, i + 4); if (n < 26 || i + n > l.Length) break; uint t = U4(l, i), x = (uint)U6(l, i + 16); if (x != rec && (t == 0x30 || t == 0x80 && l[i + 6] == 0 || t == 0x10)) more.Add(x); i += n; } foreach (var x in more) { var e = Get(x); if (e != null) Join(r, e); } }
            }
            if (r.Names.Count == 0) r.Gone = true; return r;
        }
        /// <summary>이미지에서 기록을 바로 (시험용)</summary>
        public byte[] RawRecord(uint rec) { var b = new byte[RecSize]; return rec < Records && Mft((long)rec * RecSize, b, 0, RecSize) == RecSize ? b : null; }
    }
}

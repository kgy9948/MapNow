// 색인 서비스와 앱이 주고받는 말. 앱이 물을 수 있는 것은 세 가지뿐: 드라이브 목록 · 드라이브 하나의 이름표 전부 · 그 뒤로 바뀐 것.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MapNow.Find
{
    public sealed class DriveRow { public string Letter = "", Guid = "", Label = ""; public uint Serial; public ulong Journal; }

    public static class Proto
    {
        public const int Version = 1; public const string Pipe = "NAMU.LABS.SwiftHaul.Index", Service = "SwiftHaulIndex"; const uint Magic = 0x58494853;   // SHIX
        public const byte OpHello = 1, OpAll = 2, OpSince = 3;

        // ── 물음 (늘 32바이트) ──
        public static byte[] Ask(byte op, char drive = '\0', ulong journal = 0, long usn = 0) { var b = new byte[32]; BitConverter.GetBytes(Magic).CopyTo(b, 0); b[4] = Version; b[5] = op; b[6] = (byte)drive; BitConverter.GetBytes(journal).CopyTo(b, 8); BitConverter.GetBytes(usn).CopyTo(b, 16); return b; }
        public static bool Parse(byte[] b, out byte op, out char drive, out ulong journal, out long usn) { op = b[5]; drive = (char)b[6]; journal = BitConverter.ToUInt64(b, 8); usn = BitConverter.ToInt64(b, 16); return BitConverter.ToUInt32(b, 0) == Magic && b[4] == Version && op >= 1 && op <= 3 && (op == OpHello || drive >= 'A' && drive <= 'Z') && usn >= 0; }

        // ── 대답: [길이][내용] … 0 으로 끝. 길이가 -1 이면 뒤에 오류 글 ──
        public sealed class Out
        {
            readonly Stream _s; readonly MemoryStream _m = new MemoryStream(); public readonly BinaryWriter W; public Out(Stream s) { _s = s; W = new BinaryWriter(_m, Encoding.Unicode); }
            public void Flush(bool force = false) { W.Flush(); if (_m.Length == 0 || !force && _m.Length < 60000) return; _s.Write(BitConverter.GetBytes((int)_m.Length), 0, 4); _s.Write(_m.GetBuffer(), 0, (int)_m.Length); _m.SetLength(0); }
            public void End() { Flush(true); _s.Write(new byte[4], 0, 4); _s.Flush(); }
            public void Fail(string why) { var b = Encoding.UTF8.GetBytes(why.Length > 200 ? why.Substring(0, 200) : why); _s.Write(BitConverter.GetBytes(-1), 0, 4); _s.Write(BitConverter.GetBytes(b.Length), 0, 4); _s.Write(b, 0, b.Length); _s.Flush(); }
            public void Rec(FileRec r)
            {
                W.Write((byte)((r.Dir ? 1 : 0) | (r.Gone ? 2 : 0))); W.Write(r.Rec); if (!r.Gone) { W.Write((ushort)r.Attr); W.Write(r.Size); W.Write(r.Created); W.Write(r.Written); int n = Math.Min(r.Names.Count, 2000); W.Write((ushort)n); for (int i = 0; i < n; i++) { var (p, s) = r.Names[i]; W.Write(p); W.Write((ushort)s.Length); foreach (char c in s) W.Write((ushort)c); } } Flush();
            }
        }
        /// <summary>대답 읽기: 덩어리마다 부름</summary>
        public static void Read(Stream s, Action<BinaryReader, long> block, CancellationToken ct = default(CancellationToken))
        {
            var h = new byte[4]; while (true)
            {
                ct.ThrowIfCancellationRequested(); Full(s, h, 4); int n = BitConverter.ToInt32(h, 0); if (n == 0) return; if (n == -1) { Full(s, h, 4); n = BitConverter.ToInt32(h, 0); if (n < 0 || n > 4096) throw new InvalidDataException(); var e = new byte[n]; Full(s, e, n); var m = Encoding.UTF8.GetString(e); if (m == "journal") throw new JournalGone(); throw new IOException(m); }
                if (n < 0 || n > 64 << 20) throw new InvalidDataException(); var b = new byte[n]; Full(s, b, n); block(new BinaryReader(new MemoryStream(b), Encoding.Unicode), n);
            }
        }
        public static FileRec Rec(BinaryReader r) { int f = r.ReadByte(); var x = new FileRec { Dir = (f & 1) != 0, Gone = (f & 2) != 0, Rec = r.ReadUInt32() }; if (x.Gone) return x; x.Attr = r.ReadUInt16(); x.Size = r.ReadInt64(); x.Created = r.ReadInt64(); x.Written = r.ReadInt64(); int n = r.ReadUInt16(); for (int i = 0; i < n; i++) { uint p = r.ReadUInt32(); var c = new char[r.ReadUInt16()]; for (int k = 0; k < c.Length; k++) c[k] = (char)r.ReadUInt16(); x.Names.Add((p, new string(c))); } return x; }
        public static void Full(Stream s, byte[] b, int n) { int at = 0; while (at < n) { int k = s.Read(b, at, n - at); if (k <= 0) throw new EndOfStreamException(); at += k; } }
    }

    /// <summary>드라이브 하나를 관리자 권한으로 읽기 (서비스 안에서 · 앱이 관리자 권한일 때는 앱 안에서). 시험에서는 이미지와 적어 둔 저널로 바꿔 끼움</summary>
    public interface IRawVol : IDisposable { IDisk Disk { get; } bool Journal(out ulong id, out long first, out long next); List<UsnEv> Since(ref long usn, ulong id); byte[] Record(uint rec, int size); }
    public sealed class RawVol : IRawVol
    {
        readonly Usn _u; readonly Usn.RawDisk _d; public RawVol(char letter) { _u = new Usn(letter + ":", true); _d = new Usn.RawDisk(_u); } public IDisk Disk => _d;
        public bool Journal(out ulong id, out long first, out long next) { bool ok = _u.Query(); id = _u.Id; first = _u.First; next = _u.Next; return ok; }
        public List<UsnEv> Since(ref long usn, ulong id) => _u.Read(ref usn, id); public byte[] Record(uint rec, int size) => _u.Record(rec, size); public void Dispose() => _u.Dispose();
    }

    /// <summary>물음에 답하기 (연결 방법과 상관없음: 파이프 · 시험)</summary>
    public sealed class Answerer
    {
        readonly Func<char, IRawVol> _open; readonly Func<List<DriveRow>> _drives; public Answerer(Func<char, IRawVol> open, Func<List<DriveRow>> drives) { _open = open; _drives = drives; }
        public const long Back = 4 << 20;   // 방금 바뀐 것은 아직 디스크에 없을 수 있어 저널을 조금 앞에서부터

        public void Answer(byte[] ask, Stream to, CancellationToken ct)
        {
            var o = new Proto.Out(to); if (!Proto.Parse(ask, out var op, out var letter, out var id, out var usn)) { o.Fail("bad request"); return; }
            try
            {
                var ds = _drives(); if (op == Proto.OpHello) { o.W.Write(Proto.Version); o.W.Write(ds.Count); foreach (var d in ds) { o.W.Write(d.Letter); o.W.Write(d.Guid); o.W.Write(d.Label); o.W.Write(d.Serial); } o.End(); return; }
                if (!ds.Any(d => d.Letter == letter + ":")) { o.Fail("no such drive"); return; }
                using (var v = _open(letter)) if (op == Proto.OpAll) All(v, r => o.Rec(r), (j, u, n) => { o.W.Write(j); o.W.Write(u); o.W.Write(n); o.Flush(true); }, ct); else { var l = Since(v, id, ref usn, ct); o.W.Write(usn); o.Flush(true); foreach (var r in l) o.Rec(r); }
                o.End();
            }
            catch (JournalGone) { o.Fail("journal"); } catch (InvalidDataException) { o.Fail("unreadable"); } catch (System.ComponentModel.Win32Exception ex) { o.Fail("win32 " + ex.NativeErrorCode); }
        }
        public static void All(IRawVol v, Action<FileRec> rec, Action<ulong, long, long> head, CancellationToken ct) { v.Journal(out ulong id, out long first, out long next); var n = new Ntfs(v.Disk); head(id, Math.Max(first, next - Back), n.Records); n.All(rec, ct, null, Math.Min(4, Environment.ProcessorCount)); }
        public static List<FileRec> Since(IRawVol v, ulong id, ref long usn, CancellationToken ct)
        {
            if (!v.Journal(out ulong now, out long first, out _) || now != id || usn < first) throw new JournalGone(); var ev = v.Since(ref usn, id); var r = new List<FileRec>(); if (ev.Count == 0) return r; var n = new Ntfs(v.Disk); var seen = new HashSet<uint>();
            foreach (var e in ev) { ct.ThrowIfCancellationRequested(); if (e.Rec < 24 || !seen.Add(e.Rec)) continue; r.Add(n.One(e.Rec, x => v.Record(x, n.RecSize))); } return r;
        }
    }
}

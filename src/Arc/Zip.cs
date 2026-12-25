// ZIP 엔진: 여러 코어로 동시에 압축하는 쓰기 + 여러 스트림으로 동시에 푸는 읽기 (ZIP64 · UTF-8 · CP949 이름 · CRC 검사)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZipNow
{
    /// <summary>CRC-32 (slicing-by-8)</summary>
    public static class Crc32
    {
        static readonly uint[] T = Make();
        static uint[] Make()
        {
            var t = new uint[8 * 256];
            for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[i] = c; }
            for (int i = 0; i < 256; i++) for (int s = 1; s < 8; s++) t[s * 256 + i] = (t[(s - 1) * 256 + i] >> 8) ^ t[t[(s - 1) * 256 + i] & 0xFF];
            return t;
        }
        public static uint Update(uint crc, byte[] b, int off, int len)
        {
            uint c = ~crc;
            while (len >= 8)
            {
                uint a = c ^ (uint)(b[off] | b[off + 1] << 8 | b[off + 2] << 16 | b[off + 3] << 24);
                uint d = (uint)(b[off + 4] | b[off + 5] << 8 | b[off + 6] << 16 | b[off + 7] << 24);
                c = T[7 * 256 + (a & 0xFF)] ^ T[6 * 256 + ((a >> 8) & 0xFF)] ^ T[5 * 256 + ((a >> 16) & 0xFF)] ^ T[4 * 256 + (a >> 24)]
                  ^ T[3 * 256 + (d & 0xFF)] ^ T[2 * 256 + ((d >> 8) & 0xFF)] ^ T[256 + ((d >> 16) & 0xFF)] ^ T[d >> 24];
                off += 8; len -= 8;
            }
            while (len-- > 0) c = T[(c ^ b[off++]) & 0xFF] ^ (c >> 8);
            return ~c;
        }
    }

    public enum Level { Store, Fast, Normal }
    public enum Conflict { Overwrite, Skip, Rename }

    public sealed class ZEntry
    {
        public string Name;            // '/' 구분
        public bool IsDir, Encrypted;
        public int Method, Flags;
        public uint Crc;
        public long CSize, USize, Offset;
        public DateTime Time;
        public uint Attr;
        public int Host = -1;          // 만든 시스템 · 판 (고칠 때 유닉스 권한까지 그대로 옮기려고)
        public byte[] Ext, Note;       // 고칠 때 그대로 옮길 추가 정보 · 설명
        public string Path => Name.TrimEnd('/');
    }

    public sealed class OpResult
    {
        public long Files, Bytes, Skipped, Removed;
        public List<string> Errors = new List<string>(), Notes = new List<string>();   // Notes = 오류는 아니지만 알릴 것
        /// <summary>깨져 있던 항목 (자리로)</summary>
        public readonly HashSet<long> Bad = new HashSet<long>();
        public string Output;
        public TimeSpan Time;
        public bool? Verified;   // 압축 후 검사 결과 (null = 안 함)
    }

    /// <summary>진행 보고: (처리한 바이트, 전체 바이트, 지금 파일)</summary>
    public delegate void Prog(long done, long total, string current);

    public static class Zip
    {
        public static int ThreadOverride;
        public static int Threads { get { int n = ThreadOverride > 0 ? ThreadOverride : (int)NowKit.Kit.GetNum("threads", 0); return Math.Max(1, Math.Min(64, n > 0 ? n : Environment.ProcessorCount)); } }

        static readonly HashSet<string> Packed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".7z", ".rar", ".gz", ".tgz", ".xz", ".txz", ".bz2", ".zst", ".lz4", ".cab", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".heic", ".avif", ".jxl",
          ".mp3", ".aac", ".m4a", ".ogg", ".opus", ".flac", ".mp4", ".m4v", ".mkv", ".webm", ".mov", ".avi", ".wmv", ".docx", ".xlsx", ".pptx", ".hwpx", ".apk", ".jar", ".msi", ".pdf", ".woff2" };

        // ═══════════════ 쓰기 ═══════════════
        sealed class Item { public string Full, Name; public bool Dir; public long Size; public DateTime Time; public FileAttributes Attr; public ZEntry Was; }   // Was = 고치기에서 그대로 옮기는 항목
        sealed class Done { public Item It; public int Method; public uint Crc; public long CSize; public MemoryStream Mem; public string Temp; public long Offset; public bool Zip64Local; }

        /// <summary>입력(파일 · 폴더)을 압축할 항목 목록으로 (각 입력의 부모 폴더 기준 상대 경로)</summary>
        static List<Item> Collect(IEnumerable<string> inputs, List<string> errors, CancellationToken ct, Excl excl = null)
        {
            var list = new List<Item>(); var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in inputs)
            {
                int from = list.Count; if (!once.Add(System.IO.Path.GetFullPath(raw).TrimEnd('\\'))) continue;
                // 다른 폴더에서 고른 같은 이름: 하나만 넣고 말없이 버리지 않고 (2) 를 붙여 모두 넣음
                void Root() { if (list.Count == from) return; string root = list[from].Name.TrimEnd('/'), now = root; if (roots.Add(root)) return; string ext = list[from].Dir ? "" : System.IO.Path.GetExtension(root), stem = root.Substring(0, root.Length - ext.Length); for (int i = 2; !roots.Add(now = stem + " (" + i + ")" + ext); i++) { } for (int i = from; i < list.Count; i++) list[i].Name = now + list[i].Name.Substring(root.Length); }
                string p = System.IO.Path.GetFullPath(raw).TrimEnd('\\');
                string baseDir = System.IO.Path.GetDirectoryName(p) ?? p;
                if (File.Exists(p)) { var fi = new FileInfo(p); list.Add(new Item { Full = p, Name = fi.Name, Size = fi.Length, Time = fi.LastWriteTime, Attr = fi.Attributes }); Root(); continue; }
                if (!Directory.Exists(p)) { errors.Add(raw + ": 찾을 수 없음"); continue; }
                var stack = new Stack<DirectoryInfo>(); stack.Push(new DirectoryInfo(p));
                while (stack.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var d = stack.Pop();
                    string rel = Rel(baseDir, d.FullName);
                    list.Add(new Item { Full = d.FullName, Name = rel + "/", Dir = true, Time = d.LastWriteTime, Attr = d.Attributes });
                    FileSystemInfo[] kids;
                    try { kids = d.GetFileSystemInfos(); } catch (Exception ex) { errors.Add(d.FullName + ": " + ex.Message); continue; }
                    foreach (var k in kids)
                    {
                        if (excl != null && excl.Skip(Rel(baseDir, k.FullName))) continue;
                        if (k is DirectoryInfo sd) { if ((sd.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(sd); else list.Add(new Item { Full = sd.FullName, Name = Rel(baseDir, sd.FullName) + "/", Dir = true, Time = sd.LastWriteTime, Attr = sd.Attributes }); }
                        else if (k is FileInfo f) list.Add(new Item { Full = f.FullName, Name = Rel(baseDir, f.FullName), Size = f.Length, Time = f.LastWriteTime, Attr = f.Attributes });
                    }
                }
                Root();
            }
            return list;
        }
        static string Rel(string baseDir, string full) => full.Substring(baseDir.TrimEnd('\\').Length).TrimStart('\\').Replace('\\', '/');

        /// <summary>ZIP 만들기 (파일마다 다른 코어에서 동시에 압축)</summary>
        public static OpResult Create(string output, IList<string> inputs, Level level, Prog prog, CancellationToken ct, int threads = 0, Excl excl = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = new OpResult { Output = output };
            var items = Collect(inputs, res.Errors, ct, excl);
            bool sniff = Labs.On("sniff");   // 실험실: 내용을 보고 저장만
            long total = Math.Max(1, items.Sum(i => i.Size));
            long done = 0;
            threads = threads > 0 ? threads : Threads;
            output = System.IO.Path.GetFullPath(output); string part = Temp(output);   // 사용자의 .part 같은 파일을 건드리지 않게
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output)), ".zipnow-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var central = new List<Done>();
            var wlock = new object();
            long memBudget = Environment.Is64BitProcess ? 768L << 20 : 256L << 20;
            var budget = new Budget(memBudget);
            const long MemMax = 64L << 20;
            try
            {
                using (var outFs = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 22, FileOptions.SequentialScan))
                {
                    var w = new BinaryWriter(outFs);
                    // 폴더 먼저
                    foreach (var d in items.Where(i => i.Dir)) { var dn = new Done { It = d, Method = 0 }; WriteLocal(w, dn); central.Add(dn); }
                    var files = new ConcurrentQueue<Item>(items.Where(i => !i.Dir).OrderByDescending(i => i.Size)); // 큰 파일부터 → 끝에 한 코어만 일하는 시간 줄임
                    Exception fatal = null;
                    var workers = Enumerable.Range(0, Math.Max(1, Math.Min(threads, files.Count))).Select(_ => Task.Factory.StartNew(() =>
                    {
                        var buf = new byte[1 << 20];
                        while (fatal == null && files.TryDequeue(out var it))
                        {
                            ct.ThrowIfCancellationRequested();
                            var dn = new Done { It = it };
                            bool store = level == Level.Store || it.Size < 64 || Packed.Contains(System.IO.Path.GetExtension(it.Name));
                            if (!store && sniff && it.Size >= 256 << 10 && Labs.LooksPacked(it.Full)) store = true;
                            bool inMem = it.Size <= MemMax;
                            long reserve = inMem && !store ? it.Size : 0;
                            if (reserve > 0) budget.Acquire(reserve, ct);
                            try
                            {
                                if (!store)
                                {
                                    Stream dst = inMem ? (Stream)(dn.Mem = new MemoryStream((int)Math.Min(it.Size / 2 + 1024, int.MaxValue))) : File.Create(dn.Temp = NewTemp(tmpDir));
                                    uint crc = 0; long rd = 0;
                                    using (var src = new FileStream(it.Full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                                    using (var z = new DeflateStream(dst, level == Level.Fast ? CompressionLevel.Fastest : CompressionLevel.Optimal, true))
                                    {
                                        int n;
                                        while ((n = src.Read(buf, 0, buf.Length)) > 0) { ct.ThrowIfCancellationRequested(); crc = Crc32.Update(crc, buf, 0, n); z.Write(buf, 0, n); rd += n; Interlocked.Add(ref done, n); prog?.Invoke(Interlocked.Read(ref done), total, it.Name); }
                                    }
                                    it.Size = rd; // 압축하는 동안 크기가 바뀐 파일도 실제로 읽은 만큼으로
                                    dn.Crc = crc; dn.CSize = dst.Length; dn.Method = 8;
                                    if (!inMem) dst.Dispose();
                                    if (dn.CSize >= it.Size) { dn.Method = 0; dn.Mem?.Dispose(); dn.Mem = null; if (dn.Temp != null) { File.Delete(dn.Temp); dn.Temp = null; } Interlocked.Add(ref done, -it.Size); }
                                }
                                // 저장할 파일은 잠그기 전에 열어 봄 (다른 프로그램이 쓰는 중이면 건너뜀)
                                FileStream raw = dn.Method == 0 ? new FileStream(it.Full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan) : null;
                                lock (wlock)
                                {
                                    if (fatal != null) { raw?.Dispose(); break; }
                                    try
                                    {
                                        if (dn.Method == 0)
                                        {
                                            // 저장: 바로 출력으로 복사 (CRC 는 복사하면서 → 헤더를 나중에 고침)
                                            dn.CSize = it.Size;
                                            long hdr = outFs.Position;
                                            WriteLocal(w, dn); w.Flush();
                                            uint crc = 0; long copied = 0;
                                            using (raw)
                                            {
                                                int n;
                                                while (copied < it.Size && (n = raw.Read(buf, 0, (int)Math.Min(buf.Length, it.Size - copied))) > 0) { ct.ThrowIfCancellationRequested(); crc = Crc32.Update(crc, buf, 0, n); outFs.Write(buf, 0, n); copied += n; Interlocked.Add(ref done, n); prog?.Invoke(Interlocked.Read(ref done), total, it.Name); }
                                            }
                                            if (copied != it.Size) throw new IOException(it.Full + ": 압축하는 동안 파일이 줄어들었습니다");
                                            dn.Crc = crc;
                                            long end = outFs.Position; outFs.Position = hdr + 14; w.Write(crc); w.Flush(); outFs.Position = end;
                                        }
                                        else
                                        {
                                            WriteLocal(w, dn); w.Flush();
                                            if (dn.Mem != null) dn.Mem.WriteTo(outFs);
                                            else using (var t = new FileStream(dn.Temp, FileMode.Open, FileAccess.Read, FileShare.None, 1 << 20, FileOptions.SequentialScan)) t.CopyTo(outFs, 1 << 20);
                                        }
                                        central.Add(dn);
                                        res.Files++; res.Bytes += it.Size;
                                    }
                                    catch (Exception ex) when (!(ex is OperationCanceledException)) { fatal = ex; throw; }   // 출력 쓰기 실패 (디스크 가득 등) → 전체 중단
                                }
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex) when (fatal == null && (ex is IOException || ex is UnauthorizedAccessException))
                            {
                                lock (wlock) { res.Errors.Add(it.Full + ": " + ex.Message); res.Skipped++; }
                            }
                            finally { dn.Mem?.Dispose(); dn.Mem = null; if (reserve > 0) budget.Release(reserve); if (dn.Temp != null) try { File.Delete(dn.Temp); } catch { } }
                        }
                    }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
                    try { Task.WaitAll(workers); } catch (AggregateException ae) { throw fatal ?? ae.InnerExceptions.FirstOrDefault(e => e is OperationCanceledException) ?? ae.InnerException; }
                    if (fatal != null) throw fatal;
                    WriteCentral(w, central);
                    w.Flush(); outFs.Flush(true);
                }
                Same(central, List(part)); Swap(part, output);   // 다시 읽어 목록이 온전한지 본 뒤에, 있던 파일은 그 순간에만 바뀜
            }
            catch
            {
                try { File.Delete(part); } catch { }
                throw;
            }
            finally { try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { } }
            res.Time = sw.Elapsed;
            return res;
        }
        /// <summary>
        /// ZIP 고치기: remove 에 든 이름(폴더면 그 안 전부)을 빼고, inputs 를 압축해 folder 아래에 넣음 (같은 이름은 바꿔 넣음).
        /// 남는 항목은 압축을 풀지 않고 데이터를 그대로 옮김 → 큰 ZIP 도 빠름. 원본은 끝까지 성공해야 바뀜.
        /// </summary>
        public static OpResult Update(string path, IList<string> inputs, string folder, IList<string> remove, Level level, Prog prog, CancellationToken ct, int threads = 0)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = new OpResult { Output = path };
            path = System.IO.Path.GetFullPath(path); var stamp = new FileInfo(path); long len0 = stamp.Length; var time0 = stamp.LastWriteTimeUtc; var old = List(path, out byte[] about);
            if (old.Any(e => e.Encrypted)) throw new IOException(NowKit.I18n.T("암호가 걸린 ZIP 은 고칠 수 없습니다."));
            if (!CanNative(old)) throw new IOException(NowKit.I18n.T("이 ZIP 은 PackRat 이 고칠 수 없는 압축 방식을 씁니다."));
            folder = (folder ?? "").Replace('\\', '/').Trim('/');
            string pre = folder.Length > 0 ? folder + "/" : "";
            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            string tmpZip = null, part = Temp(path);
            try
            {
                List<ZEntry> added = new List<ZEntry>();
                if (inputs != null && inputs.Count > 0)
                {
                    tmpZip = System.IO.Path.Combine(dir, ".zipnow-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
                    var r = Create(tmpZip, inputs, level, prog, ct, threads);
                    res.Errors.AddRange(r.Errors); res.Skipped += r.Skipped; res.Files += r.Files; res.Bytes += r.Bytes;
                    try { File.SetAttributes(tmpZip, FileAttributes.Hidden); } catch { }
                    added = List(tmpZip);
                }
                var addNames = new HashSet<string>(added.Select(e => pre + e.Name), StringComparer.OrdinalIgnoreCase);
                bool Gone(ZEntry e)
                {
                    if (addNames.Contains(e.Name)) return !e.IsDir;   // 같은 이름 파일 → 새 것으로
                    if (remove == null) return false;
                    foreach (var x in remove)
                    {
                        var n = x.Replace('\\', '/').Trim('/');
                        if (n.Length == 0) continue;
                        if (string.Equals(e.Path, n, StringComparison.OrdinalIgnoreCase) || e.Name.StartsWith(n + "/", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    return false;
                }
                var keep = old.Where(e => !Gone(e)).ToList();
                long removed = old.Count - keep.Count - old.Count(e => !e.IsDir && addNames.Contains(e.Name));
                // 새 폴더의 부모 폴더 항목 (탐색기 등이 폴더를 보여 주게)
                var dirs = new List<ZEntry>();
                if (pre.Length > 0 && added.Count > 0)
                {
                    var parts = folder.Split('/'); string acc = "";
                    foreach (var p in parts) { acc += p + "/"; if (!keep.Any(e => e.IsDir && string.Equals(e.Name, acc, StringComparison.OrdinalIgnoreCase))) dirs.Add(new ZEntry { Name = acc, IsDir = true, Time = DateTime.Now, Attr = 0x10 }); }
                }
                var central = new List<Done>();
                long total = Math.Max(1, keep.Sum(e => e.CSize) + added.Sum(e => e.CSize)), done = 0;
                using (var outFs = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 22, FileOptions.SequentialScan))
                {
                    var w = new BinaryWriter(outFs);
                    var buf = new byte[1 << 20];
                    void Copy(string src, IEnumerable<ZEntry> list, string prefix)
                    {
                        using (var fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess))
                        {
                            var rd = new BinaryReader(fs);
                            foreach (var e in list)
                            {
                                ct.ThrowIfCancellationRequested();
                                var dn = new Done { It = new Item { Name = prefix + e.Name, Dir = e.IsDir, Size = e.IsDir ? 0 : e.USize, Time = e.Time, Attr = (FileAttributes)(e.Attr & 0x37), Was = e }, Method = e.IsDir ? 0 : e.Method, Crc = e.Crc, CSize = e.IsDir ? 0 : e.CSize };
                                WriteLocal(w, dn);
                                if (!e.IsDir && e.CSize > 0)
                                {
                                    fs.Position = e.Offset; if (rd.ReadUInt32() != 0x04034b50) throw new InvalidDataException(e.Name + ": " + NowKit.I18n.T("로컬 헤더가 손상되었습니다"));
                                    fs.Position = e.Offset + 26;
                                    int n = rd.ReadUInt16(), m = rd.ReadUInt16();
                                    fs.Position = e.Offset + 30 + n + m;
                                    long left = e.CSize;
                                    while (left > 0)
                                    {
                                        int k = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                                        if (k <= 0) throw new IOException(e.Name + ": " + NowKit.I18n.T("ZIP 이 잘려 있습니다"));
                                        outFs.Write(buf, 0, k); left -= k; done += k;
                                        prog?.Invoke(done, total, e.Name);
                                    }
                                }
                                central.Add(dn);
                            }
                        }
                    }
                    // 앞에 붙은 데이터 (자동 풀림 exe 의 앞부분 등) 도 그대로
                    long front = old.Count > 0 ? old.Min(x => x.Offset) : 0; if (old.Count == 0 && len0 > 22 + (about?.Length ?? 0) + 76) throw new InvalidDataException(NowKit.I18n.T(DirMsg));
                    if (front > 0) using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16)) while (front > 0) { ct.ThrowIfCancellationRequested(); int k = fs.Read(buf, 0, (int)Math.Min(buf.Length, front)); if (k <= 0) throw new IOException(NowKit.I18n.T("ZIP 이 잘려 있습니다")); outFs.Write(buf, 0, k); front -= k; }
                    Copy(path, keep, "");
                    foreach (var d in dirs) { var dn = new Done { It = new Item { Name = d.Name, Dir = true, Time = d.Time, Attr = FileAttributes.Directory } }; WriteLocal(w, dn); central.Add(dn); }
                    if (tmpZip != null) Copy(tmpZip, added, pre);
                    WriteCentral(w, central, about);
                    w.Flush(); outFs.Flush(true);
                }
                // 새로 만든 것을 처음부터 끝까지 다시 읽어 (이름 · 크기 · CRC) 맞을 때만 바꿈
                var fresh = List(part); Same(central, fresh); var chk = Extract(part, null, fresh, null, Conflict.Skip, null, ct, true, threads);
                if (chk.Bad.Count > 0 || chk.Errors.Count > 0)
                {
                    // 원본에서부터 깨져 있던 항목은 그대로 옮긴 것이라 괜찮음 (고치지 못하게 막지 않음)
                    var bad = new HashSet<int>(Enumerable.Range(0, fresh.Count).Where(k => chk.Bad.Contains(fresh[k].Offset))); var was = new HashSet<long>(bad.Where(k => k < keep.Count).Select(k => keep[k].Offset)); var first = was.Count > 0 ? Extract(path, null, old, e => was.Contains(e.Offset), Conflict.Skip, null, ct, true, threads) : null;
                    if (bad.Count == 0 || bad.Any(k => k >= keep.Count || !first.Bad.Contains(keep[k].Offset))) throw new IOException(NowKit.I18n.F("고친 압축 파일을 확인하지 못해 원본을 그대로 두었습니다: {0}", chk.Errors.FirstOrDefault())); foreach (var k in bad.Take(20)) res.Notes.Add(NowKit.I18n.F("원래부터 깨져 있던 항목: {0}", keep[k].Name));
                }
                stamp.Refresh(); if (!stamp.Exists || stamp.Length != len0 || stamp.LastWriteTimeUtc != time0) throw new IOException(NowKit.I18n.T("고치는 동안 압축 파일이 바뀌어 그만두었습니다."));
                Swap(part, path);
                res.Removed = removed;
            }
            catch
            {
                try { File.Delete(part); } catch { }
                throw;
            }
            finally { if (tmpZip != null) try { File.Delete(tmpZip); } catch { } }
            res.Time = sw.Elapsed;
            return res;
        }

        /// <summary>다시 읽은 목록이 쓴 그대로인지 (수 · 이름 · 크기 · CRC)</summary>
        static void Same(List<Done> made, List<ZEntry> read)
        {
            bool ok = made.Count == read.Count; for (int i = 0; ok && i < made.Count; i++) { var d = made[i]; var z = read[i]; long u = d.It.Dir ? 0 : d.It.Size, c = d.It.Dir ? 0 : d.Method == 0 ? d.It.Size : d.CSize; ok = z.Name == d.It.Name.Replace('\\', '/') && z.USize == u && z.CSize == c && z.Crc == d.Crc && z.Offset == d.Offset && z.Method == d.Method; }
            if (!ok) throw new IOException(NowKit.I18n.F("만든 압축 파일을 확인하지 못했습니다 (항목 {0}개 중 {1}개).", made.Count, read.Count));
        }
        /// <summary>옆의 새 임시 이름</summary>
        static string Temp(string path) { string n = System.IO.Path.GetFileName(path); if (n.Length > 200) n = n.Substring(0, 200); return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), n + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zipnow~"); }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)] static extern bool ReplaceFileW(string to, string from, string bak, uint flags, IntPtr a, IntPtr b);
        /// <summary>다 쓰고 확인한 것으로 바꿔 넣기: 있던 파일의 권한 · 표시를 이어받고, 실패하면 있던 것이 그대로 남음</summary>
        static void Swap(string from, string to)
        {
            if (File.Exists(to) && ReplaceFileW(MapNow.Native.L(to), MapNow.Native.L(from), null, 2, IntPtr.Zero, IntPtr.Zero)) return; if (!File.Exists(from)) return;
            if (!MapNow.Native.MoveFileExW(MapNow.Native.L(from), MapNow.Native.L(to), MapNow.Native.MOVEFILE_REPLACE_EXISTING)) throw MapNow.Native.Err(null, to);
        }

        static string NewTemp(string dir) { Directory.CreateDirectory(dir); try { File.SetAttributes(dir, FileAttributes.Hidden | FileAttributes.Directory); } catch { } return System.IO.Path.Combine(dir, Guid.NewGuid().ToString("N")); }

        sealed class Budget
        {
            long _left; readonly long _cap; readonly object _l = new object();
            public Budget(long cap) { _left = _cap = cap; }
            public void Acquire(long n, CancellationToken ct) { lock (_l) { while (_left < n && _left < _cap) { ct.ThrowIfCancellationRequested(); Monitor.Wait(_l, 200); } _left -= n; } }
            public void Release(long n) { lock (_l) { _left += n; Monitor.PulseAll(_l); } }
        }

        static (ushort time, ushort date) Dos(DateTime t)
        {
            if (t.Year < 1980) t = new DateTime(1980, 1, 1);
            if (t.Year > 2107) t = new DateTime(2107, 12, 31);
            return ((ushort)(t.Hour << 11 | t.Minute << 5 | t.Second / 2), (ushort)((t.Year - 1980) << 9 | t.Month << 5 | t.Day));
        }
        static int Unix(DateTime t) { var s = (long)(t.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; return (int)Math.Max(0, Math.Min(int.MaxValue, s)); }

        static void WriteLocal(BinaryWriter w, Done d)
        {
            var it = d.It;
            d.Offset = w.BaseStream.Position;
            var name = Encoding.UTF8.GetBytes(it.Name);
            long usize = it.Dir ? 0 : it.Size, csize = it.Dir ? 0 : d.Method == 0 ? it.Size : d.CSize;
            d.Zip64Local = usize >= 0xFFFFFFFF || csize >= 0xFFFFFFFF;
            var (tm, dt) = Dos(it.Time);
            w.Write(0x04034b50u); w.Write((ushort)(d.Zip64Local ? 45 : 20)); w.Write((ushort)0x0800); w.Write((ushort)d.Method);
            w.Write(tm); w.Write(dt); w.Write(d.Crc);
            w.Write(d.Zip64Local ? 0xFFFFFFFFu : (uint)csize); w.Write(d.Zip64Local ? 0xFFFFFFFFu : (uint)usize);
            w.Write((ushort)name.Length); w.Write((ushort)(9 + (d.Zip64Local ? 20 : 0)));
            w.Write(name);
            w.Write((ushort)0x5455); w.Write((ushort)5); w.Write((byte)1); w.Write(Unix(it.Time));
            if (d.Zip64Local) { w.Write((ushort)1); w.Write((ushort)16); w.Write(usize); w.Write(csize); }
        }

        static void WriteCentral(BinaryWriter w, List<Done> list, byte[] about = null)
        {
            long cdStart = w.BaseStream.Position;
            foreach (var d in list)
            {
                var it = d.It;
                var name = Encoding.UTF8.GetBytes(it.Name);
                long usize = it.Dir ? 0 : it.Size, csize = it.Dir ? 0 : d.Method == 0 ? it.Size : d.CSize;
                bool zu = usize >= 0xFFFFFFFF, zc = csize >= 0xFFFFFFFF, zo = d.Offset >= 0xFFFFFFFF;
                int z64 = (zu ? 8 : 0) + (zc ? 8 : 0) + (zo ? 8 : 0);
                var (tm, dt) = Dos(it.Time);
                // 고치기에서 옮기는 항목: 만든 시스템 · 권한 · 추가 정보 · 설명을 그대로
                int host = 0x0A00, made = 45; uint attr = (uint)it.Attr & 0x37u | (it.Dir ? 0x10u : 0u); byte[] ext = it.Was?.Ext, note = it.Was?.Note; if (it.Was != null && it.Was.Host >= 0) { host = it.Was.Host & 0xFF00; made = Math.Max(45, it.Was.Host & 0xFF); attr = it.Was.Attr; } if (ext != null && ext.Length + 45 > 0xFFFF) ext = null;
                w.Write(0x02014b50u); w.Write((ushort)(host | made)); w.Write((ushort)(z64 > 0 || d.Zip64Local ? 45 : 20)); w.Write((ushort)0x0800); w.Write((ushort)d.Method);
                w.Write(tm); w.Write(dt); w.Write(d.Crc);
                w.Write(zc ? 0xFFFFFFFFu : (uint)csize); w.Write(zu ? 0xFFFFFFFFu : (uint)usize);
                w.Write((ushort)name.Length); w.Write((ushort)(9 + (z64 > 0 ? 4 + z64 : 0) + (ext?.Length ?? 0))); w.Write((ushort)(note?.Length ?? 0));
                w.Write((ushort)0); w.Write((ushort)0); w.Write(attr);
                w.Write(zo ? 0xFFFFFFFFu : (uint)d.Offset);
                w.Write(name);
                w.Write((ushort)0x5455); w.Write((ushort)5); w.Write((byte)1); w.Write(Unix(it.Time));
                if (z64 > 0) { w.Write((ushort)1); w.Write((ushort)z64); if (zu) w.Write(usize); if (zc) w.Write(csize); if (zo) w.Write(d.Offset); }
                if (ext != null) w.Write(ext); if (note != null) w.Write(note);
            }
            long cdEnd = w.BaseStream.Position, cdSize = cdEnd - cdStart;
            bool z = list.Count >= 0xFFFF || cdStart >= 0xFFFFFFFF || cdSize >= 0xFFFFFFFF;
            if (z)
            {
                w.Write(0x06064b50u); w.Write(44L); w.Write((ushort)45); w.Write((ushort)45); w.Write(0u); w.Write(0u);
                w.Write((long)list.Count); w.Write((long)list.Count); w.Write(cdSize); w.Write(cdStart);
                w.Write(0x07064b50u); w.Write(0u); w.Write(cdEnd); w.Write(1u);
            }
            w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0);
            ushort cnt = (ushort)Math.Min(list.Count, 0xFFFF); w.Write(cnt); w.Write(cnt);
            w.Write(cdSize >= 0xFFFFFFFF ? 0xFFFFFFFFu : (uint)cdSize); w.Write(cdStart >= 0xFFFFFFFF ? 0xFFFFFFFFu : (uint)cdStart);
            w.Write((ushort)(about?.Length ?? 0)); if (about != null) w.Write(about);
        }

        // ═══════════════ 읽기 ═══════════════
        static Encoding _oem;
        static Encoding Oem { get { if (_oem == null) { try { _oem = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { _oem = Encoding.GetEncoding(437); } } return _oem; } }
        static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
        static string Name(byte[] b, bool utf8)
        {
            if (utf8) return Encoding.UTF8.GetString(b);
            if (b.All(x => x < 0x80)) return Encoding.ASCII.GetString(b);
            try { return StrictUtf8.GetString(b); } catch { }      // 플래그 없이 UTF-8 로 쓴 도구 (macOS 등)
            // 한국어 Windows 의 옛 압축 프로그램 → CP949
            try { return Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b); } catch { }
            return Oem.GetString(b);
        }

        /// <summary>ZIP 인지 (서명으로)</summary>
        public static bool IsZip(string path)
        {
            if (MapNow.Cloud.Online(path)) return false;   // 온라인에만 있는 파일은 알아보려고 열지 않음
            try { using (var f = File.OpenRead(path)) { var b = new byte[4]; return f.Read(b, 0, 4) == 4 && b[0] == 0x50 && b[1] == 0x4B && (b[2] == 3 || b[2] == 5 || b[2] == 7) ; } } catch { return false; }
        }

        const string DirMsg = "압축 파일의 목록이 손상되었습니다 (잘렸거나 일부가 깨짐). 아무것도 바꾸지 않았습니다";
        /// <summary>항목 목록 (중앙 디렉터리). 끝 레코드의 개수 · 크기와 하나라도 맞지 않으면 예외: 덜 읽은 목록을 온전한 것처럼 돌려주지 않음</summary>
        public static List<ZEntry> List(string path) => List(path, out _);
        /// <summary>about = 압축 파일 설명 (고칠 때 그대로 옮김)</summary>
        internal static List<ZEntry> List(string path, out byte[] about)
        {
            about = null; using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            {
                var r = new BinaryReader(fs); long len = fs.Length; int tail = (int)Math.Min(len, 65557); fs.Position = len - tail; var buf = r.ReadBytes(tail); int e = -1;
                for (int pass = 0; pass < 2 && e < 0; pass++)   // 설명 길이가 끝과 딱 맞는 것 먼저 (설명 안에 같은 글자가 있을 수 있음)
                    for (int i = tail - 22; i >= 0; i--) if (buf[i] == 0x50 && buf[i + 1] == 0x4B && buf[i + 2] == 5 && buf[i + 3] == 6 && (pass == 1 || i + 22 + BitConverter.ToUInt16(buf, i + 20) == tail)) { e = i; break; }
                if (e < 0) throw new InvalidDataException(NowKit.I18n.T("ZIP 파일이 아니거나 손상되었습니다 (끝 레코드 없음)"));
                long eocd = len - tail + e, end = eocd, count = BitConverter.ToUInt16(buf, e + 10), cdSize = BitConverter.ToUInt32(buf, e + 12), cdOff = BitConverter.ToUInt32(buf, e + 16); int disk = BitConverter.ToUInt16(buf, e + 4); bool wide = false;
                int about0 = Math.Min(BitConverter.ToUInt16(buf, e + 20), tail - e - 22); if (about0 > 0) { about = new byte[about0]; Array.Copy(buf, e + 22, about, 0, about0); }
                // ZIP64 (4 GB · 65,535개를 넘음): 끝 레코드 앞에 위치 레코드(20바이트)와 큰 끝 레코드가 더 있음 → 목록의 끝은 큰 끝 레코드의 자리
                if (eocd >= 76)
                {
                    fs.Position = eocd - 20; if (r.ReadUInt32() == 0x07064b50)
                    {
                        r.ReadUInt32(); long z = r.ReadInt64(); foreach (long at in new[] { z, eocd - 76 })   // 앞에 다른 데이터가 붙었으면 적힌 자리가 밀려 있음 → 바로 앞도 봄
                        {
                            if (at < 0 || at > eocd - 76) continue; fs.Position = at; if (r.ReadUInt32() != 0x06064b50) continue;
                            r.ReadInt64(); r.ReadInt32(); disk = (int)Math.Min(int.MaxValue, r.ReadUInt32()); r.ReadUInt32(); r.ReadInt64(); count = r.ReadInt64(); cdSize = r.ReadInt64(); cdOff = r.ReadInt64(); end = at; wide = true; break;
                        }
                    }
                }
                if (disk != 0 && disk != 0xFFFF) throw new NotSupportedException(NowKit.I18n.T("여러 조각으로 나뉜 ZIP 은 열 수 없습니다."));
                if (cdSize < 0 || cdSize > end || cdOff < 0 || count < 0 || cdSize > int.MaxValue - 64 || count > cdSize / 46) throw new InvalidDataException(NowKit.I18n.T(DirMsg));
                // 앞에 다른 데이터가 붙은 ZIP (자동 풀림 exe 등) 보정. 맞지 않으면 적힌 자리 그대로
                uint Sig(long p) { if (p < 0 || p + 4 > len) return 0; fs.Position = p; return r.ReadUInt32(); } long shift = end - cdSize - cdOff;
                if (count == 0) { if (cdSize != 0 || Sig(0) == 0x04034b50 || shift != 0 && Sig(shift) == 0x04034b50) throw new InvalidDataException(NowKit.I18n.T(DirMsg)); return new List<ZEntry>(); }   // 내용이 있는데 목록이 빈 것은 빈 압축 파일이 아님
                if (shift < 0 || Sig(end - cdSize) != 0x02014b50) { if (Sig(cdOff) != 0x02014b50) throw new InvalidDataException(NowKit.I18n.T(DirMsg)); shift = 0; }
                fs.Position = cdOff + shift; var cd = r.ReadBytes((int)cdSize); var list = new List<ZEntry>((int)Math.Min(count, 1 << 20)); int q = 0;
                try { while (q + 46 <= cd.Length && BitConverter.ToUInt32(cd, q) == 0x02014b50) { var z = Entry(cd, ref q, shift); if (z == null || z.Offset < 0 || z.Offset + 30 > cdOff + shift || z.USize < 0 || z.CSize < 0) { q = -1; break; } list.Add(z); } } catch (ArgumentException) { q = -1; }
                bool done = q == cd.Length || q > 0 && q + 6 <= cd.Length && BitConverter.ToUInt32(cd, q) == 0x05054b50 /*전자 서명*/; if (!done || cd.Length != cdSize || (wide ? list.Count != count : (list.Count & 0xFFFF) != count) || Sig(list[0].Offset) != 0x04034b50) throw new InvalidDataException(NowKit.I18n.T(DirMsg)); return list;
            }
        }
        /// <summary>목록의 항목 하나. 끝을 넘으면 null</summary>
        static ZEntry Entry(byte[] cd, ref int p, long shift)
        {
            var z = new ZEntry { Host = BitConverter.ToUInt16(cd, p + 4), Flags = BitConverter.ToUInt16(cd, p + 8), Method = BitConverter.ToUInt16(cd, p + 10), Crc = BitConverter.ToUInt32(cd, p + 16), CSize = BitConverter.ToUInt32(cd, p + 20), USize = BitConverter.ToUInt32(cd, p + 24), Attr = BitConverter.ToUInt32(cd, p + 38), Offset = BitConverter.ToUInt32(cd, p + 42) };
            int tm = BitConverter.ToUInt16(cd, p + 12), dt = BitConverter.ToUInt16(cd, p + 14), nl = BitConverter.ToUInt16(cd, p + 28), xl = BitConverter.ToUInt16(cd, p + 30), cl = BitConverter.ToUInt16(cd, p + 32), x = p + 46 + nl, xe = x + xl; if ((long)xe + cl > cd.Length) return null;
            var nb = new byte[nl]; Array.Copy(cd, p + 46, nb, 0, nl); string name = null; MemoryStream rest = null; while (x + 4 <= xe)
            {
                int id = BitConverter.ToUInt16(cd, x), sz = BitConverter.ToUInt16(cd, x + 2), q = x + 4, qe = q + sz; if (qe > xe) break;
                if (id == 1) { if (z.USize == 0xFFFFFFFF && q + 8 <= qe) { z.USize = BitConverter.ToInt64(cd, q); q += 8; } if (z.CSize == 0xFFFFFFFF && q + 8 <= qe) { z.CSize = BitConverter.ToInt64(cd, q); q += 8; } if (z.Offset == 0xFFFFFFFF && q + 8 <= qe) z.Offset = BitConverter.ToInt64(cd, q); }
                else if (id == 0x5455 && sz >= 5 && (cd[q] & 1) != 0) { try { z.Time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(BitConverter.ToInt32(cd, q + 1)).ToLocalTime(); } catch (ArgumentOutOfRangeException) { } }
                else if (id == 0x7075 && sz > 5) { if (BitConverter.ToUInt32(cd, q + 1) == Crc32.Update(0, nb, 0, nb.Length)) name = Encoding.UTF8.GetString(cd, q + 5, sz - 5); }
                else if (id != 0x5455) { rest = rest ?? new MemoryStream(); rest.Write(cd, x, 4 + sz); }
                x = qe;
            }
            if (rest != null) z.Ext = rest.ToArray(); if (cl > 0) { z.Note = new byte[cl]; Array.Copy(cd, xe, z.Note, 0, cl); }
            if (z.Time == default) try { z.Time = new DateTime(1980 + (dt >> 9), Math.Max(1, (dt >> 5) & 15), Math.Max(1, dt & 31), (tm >> 11) & 31, (tm >> 5) & 63, Math.Min(58, (tm & 31) * 2)); } catch (ArgumentOutOfRangeException) { z.Time = new DateTime(1980, 1, 1); }
            z.Name = (name ?? Name(nb, (z.Flags & 0x800) != 0)).Replace('\\', '/'); z.IsDir = z.Name.EndsWith("/") || ((z.Attr & 0x10) != 0 && z.USize == 0); z.Encrypted = (z.Flags & 1) != 0; z.Offset += shift; p = xe + cl; return z;
        }

        /// <summary>이 엔진이 직접 풀 수 있는지 (암호 · 특수 압축 방식이면 tar 로 넘김)</summary>
        public static bool CanNative(List<ZEntry> list) => list.All(e => e.IsDir || (!e.Encrypted && (e.Method == 0 || e.Method == 8)));

        /// <summary>안전한 대상 경로 (../ · 절대 경로 · 드라이브 문자 막기, Windows 에서 못 쓰는 글자 바꾸기)</summary>
        public static string SafeJoin(string dest, string name)
        {
            var parts = name.Replace('\\', '/').Split('/').Where(s => s.Length > 0 && s != "." && s != "..").Select(s =>
            {
                var c = s.ToCharArray();
                for (int i = 0; i < c.Length; i++) if (c[i] < 32 || "<>:\"|?*".IndexOf(c[i]) >= 0) c[i] = '_';
                var t = new string(c).TrimEnd(' ', '.');
                return t.Length == 0 ? "_" : t;
            }).ToArray();
            if (parts.Length == 0) return null;
            string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(dest, string.Join("\\", parts)));
            string root = System.IO.Path.GetFullPath(dest).TrimEnd('\\') + "\\";
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        public static string Unique(string path, HashSet<string> taken = null)
        {
            if (!File.Exists(path) && !Directory.Exists(path) && taken?.Contains(path) != true) return path;
            string dir = System.IO.Path.GetDirectoryName(path), name = System.IO.Path.GetFileNameWithoutExtension(path), ext = System.IO.Path.GetExtension(path);
            for (int i = 2; ; i++) { var p = System.IO.Path.Combine(dir, name + " (" + i + ")" + ext); if (!File.Exists(p) && !Directory.Exists(p) && taken?.Contains(p) != true) return p; }
        }

        /// <summary>풀기 (항목을 여러 스트림으로 나눠 동시에). only = 고른 항목만 (null = 전부). test = 쓰지 않고 CRC 만 검사</summary>
        public static OpResult Extract(string path, string dest, List<ZEntry> list, Func<ZEntry, bool> only, Conflict conflict, Prog prog, CancellationToken ct, bool test = false, int threads = 0)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = new OpResult { Output = dest };
            list = list ?? List(path);
            var sel = list.Where(e => only == null || only(e)).ToList();
            long total = Math.Max(1, sel.Where(e => !e.IsDir).Sum(e => e.USize)), done = 0;
            if (!test)
            {
                Directory.CreateDirectory(dest);
                foreach (var d in sel.Where(e => e.IsDir)) { var p = SafeJoin(dest, d.Name); if (p != null) try { Directory.CreateDirectory(p); } catch (Exception ex) { res.Errors.Add(d.Name + ": " + ex.Message); } }
            }
            var files = sel.Where(e => !e.IsDir).OrderByDescending(e => e.USize).ToList();
            var q = new ConcurrentQueue<ZEntry>(files);
            threads = threads > 0 ? threads : Threads;
            var mine = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var made = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            var workers = Enumerable.Range(0, Math.Max(1, Math.Min(threads, files.Count))).Select(_ => Task.Factory.StartNew(() =>
            {
                var buf = new byte[1 << 20];
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess))
                {
                    var r = new BinaryReader(fs);
                    while (q.TryDequeue(out var e))
                    {
                        ct.ThrowIfCancellationRequested();
                        string target = null, keep = null;   // keep = 덮어쓸 파일: 다 풀고 확인한 뒤에 바꿔치기
                        try
                        {
                            if (!test)
                            {
                                target = SafeJoin(dest, e.Name);
                                if (target == null) { lock (res) { res.Errors.Add(e.Name + ": 안전하지 않은 경로라 건너뜀"); res.Skipped++; } continue; }
                                // 압축 파일 안에 같은 이름(대소문자만 다른 것 포함)이 둘이면 둘 다 남김
                                bool twin; lock (mine) { twin = !mine.Add(target); if (twin) { string d0 = System.IO.Path.GetDirectoryName(target), n0 = System.IO.Path.GetFileNameWithoutExtension(target), x0 = System.IO.Path.GetExtension(target); for (int k = 2; ; k++) { target = System.IO.Path.Combine(d0, n0 + " (" + k + ")" + x0); if (!File.Exists(target) && !Directory.Exists(target) && mine.Add(target)) break; } } }
                                if (!twin && File.Exists(target))
                                {
                                    if (conflict == Conflict.Skip) { lock (res) res.Skipped++; Interlocked.Add(ref done, e.USize); continue; }
                                    if (conflict == Conflict.Rename) lock (mine) { do target = Unique(target, mine); while (!mine.Add(target)); }
                                    else { keep = target; target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target), "~" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".zipnow~"); }
                                }
                                string pd = System.IO.Path.GetDirectoryName(target);
                                if (made.TryAdd(pd, 0)) Directory.CreateDirectory(pd);
                            }
                            fs.Position = e.Offset;
                            if (r.ReadUInt32() != 0x04034b50) throw new InvalidDataException("로컬 헤더가 손상되었습니다");
                            fs.Position = e.Offset + 26;
                            int nl = r.ReadUInt16(), xl = r.ReadUInt16();
                            fs.Position = e.Offset + 30 + nl + xl;
                            uint crc = 0; long written = 0;
                            Stream outS = test ? Stream.Null : new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, e.USize >= (1 << 20) ? 1 << 20 : 1 << 14);
                            try
                            {
                                
                                var sub = new Bounded(fs, e.CSize);
                                Stream src = e.Method == 0 ? (Stream)sub : new DeflateStream(sub, CompressionMode.Decompress, true);
                                int n;
                                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    crc = Crc32.Update(crc, buf, 0, n); outS.Write(buf, 0, n); written += n;
                                    Interlocked.Add(ref done, n); prog?.Invoke(Interlocked.Read(ref done), total, e.Name);
                                }
                                if (src != sub) src.Dispose();
                                if (!test && written == e.USize) { outS.Flush(); long ft = e.Time.ToFileTime(); SetFileTime(((FileStream)outS).SafeFileHandle, IntPtr.Zero, IntPtr.Zero, ref ft); }
                            }
                            finally { outS.Dispose(); }
                            if (written != e.USize || crc != e.Crc)
                            {
                                lock (res) res.Bad.Add(e.Offset); lock (res) res.Errors.Add(e.Name + ": " + (written != e.USize ? "크기가 맞지 않음 (손상)" : "CRC 오류 (손상)"));
                                if (keep != null) { try { File.Delete(target); } catch { } lock (res) res.Errors.Add(e.Name + ": " + NowKit.I18n.T("있던 파일은 그대로 두었습니다")); }
                                continue;
                            }
                            if (keep != null) { try { File.SetAttributes(keep, FileAttributes.Normal); } catch { } if (!MapNow.Native.MoveFileExW(MapNow.Native.L(target), MapNow.Native.L(keep), MapNow.Native.MOVEFILE_REPLACE_EXISTING)) { var er = MapNow.Native.Err(null, keep); try { File.Delete(target); } catch { } throw er; } target = keep; keep = null; }
                            if (!test && (e.Attr & 1) != 0) try { File.SetAttributes(target, FileAttributes.ReadOnly); } catch { }
                            lock (res) { res.Files++; res.Bytes += e.USize; }
                        }
                        catch (OperationCanceledException) { if (target != null) try { File.Delete(target); } catch { } throw; }
                        catch (Exception ex) when (!(ex is OperationCanceledException)) { lock (res) res.Bad.Add(e.Offset); if (keep != null && target != null) try { File.Delete(target); } catch { } lock (res) res.Errors.Add(e.Name + ": " + ex.Message); }
                    }
                }
            }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            try { Task.WaitAll(workers); } catch (AggregateException ae) { throw ae.InnerExceptions.FirstOrDefault(x => x is OperationCanceledException) ?? ae.InnerException; }
            if (!test) foreach (var d in sel.Where(e => e.IsDir).OrderByDescending(e => e.Name.Length)) { var p = SafeJoin(dest, d.Name); if (p != null) try { Directory.SetLastWriteTime(p, d.Time); } catch { } }
            res.Time = sw.Elapsed;
            return res;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileTime(Microsoft.Win32.SafeHandles.SafeFileHandle h, IntPtr c, IntPtr a, ref long w);

        /// <summary>길이가 정해진 읽기 전용 구간</summary>
        sealed class Bounded : Stream
        {
            readonly Stream _s; long _left;
            public Bounded(Stream s, long len) { _s = s; _left = len; }
            public override int Read(byte[] b, int o, int c) { if (_left <= 0) return 0; int n = _s.Read(b, o, (int)Math.Min(c, _left)); _left -= n; return n; }
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
            public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }
    }
}

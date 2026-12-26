// MapNow 엔진: 복사 · 이동
//  · 같은 볼륨 이동 = 이름만 바꾸기 (MoveFileEx, 데이터를 옮기지 않음)
//  · 큰 파일 = 무버퍼(FILE_FLAG_NO_BUFFERING) 읽기 스레드 ↔ 쓰기 스레드 파이프라인 (큰 버퍼 여러 개, 해시는 쓰는 동안 함께)
//  · 작은 파일 = 여러 작업자가 동시에 (SSD 는 많이, HDD 는 1~2개)
//  · 훑기(목록 만들기)와 복사가 동시에 → 탐색기처럼 '계산 중' 을 기다리지 않음
//  · 같은 HDD 안에서는 읽기 · 쓰기를 큰 덩어리로 번갈아 (헤드 왕복 줄이기)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using NowKit;
// 리눅스판(linux/)은 이 파일에서 작업 · 파일 하나의 모양만 함께 씀. 복사 엔진은 linux/Engine.cs

namespace MapNow
{
    public enum OpKind { Copy, Move }
    /// <summary>같은 이름이 있을 때: 묻기 · 덮어쓰기 · 건너뛰기 · 새것만(원본이 더 새로우면 덮어씀) · 이름 바꾸기 · 바뀐 것만(크기 · 시간이 같으면 건너뜀)</summary>
    public enum Conflict { Ask, Overwrite, Skip, Newer, Rename, Changed }
    public enum JobState { Queued, Running, Paused, Done, Canceled, Failed }

    public sealed class JobSpec
    {
        public OpKind Op;
        public List<string> Sources = new List<string>();
        public string Dest;
        public bool Verify;
        public string HashKind = "xxhash";
        public bool Mirror, MirrorPurge;
        public Conflict Conflict = Conflict.Ask;
        public bool Acl, Times = true, Attrs = true, Streams = true;
        public int Threads;          // 0 = 자동
        public int BufMB;            // 0 = 자동 (덩어리 하나 크기)
        public bool? NoBuffer;       // null = 자동 (로컬 디스크끼리면 무버퍼)
        public int Retries = 2;
        /// <summary>실험실: 속도 제한 (MB/s, 0 = 없음) · 뒤에서 조용히 (백그라운드 모드)</summary>
        public int LimitMBps; public bool Quiet;
        /// <summary>다 끝나면 대상 USB · SD 카드를 안전하게 꺼내기</summary>
        public bool Eject;
        /// <summary>엔진 대신 할 일 (압축 · 서버 전송 · 지우기처럼 대기열만 같이 쓰는 작업)</summary>
        public Action<Job> Runner;
        public List<string> Exclude = new List<string>();
        /// <summary>미리 정한 할 일 (대상 경로마다). 있으면: 계획과 달라진 자리 · 계획에 없던 겹침은 묻지 않고 둘 다 남김</summary>
        public Dictionary<string, Clash> Plan;
        /// <summary>새로 만든 작업에 붙이는 이름 (화면용)</summary>
        public string Title;

        public JobSpec Clone() { var s = (JobSpec)MemberwiseClone(); s.Sources = new List<string>(Sources); s.Exclude = new List<string>(Exclude); return s; }
    }

    public sealed class FileItem
    {
        public string Src, Dst;
        public long Size, Created, Accessed, Written;
        public uint Attr;
        /// <summary>같은 볼륨 이동: 이름만 바꾸기</summary>
        public bool Rename;
        /// <summary>방금 만든 빈 대상 폴더 안 → 같은 이름 검사 생략 (CopyFile 이 있으면 실패하게 해서 확인)</summary>
        public bool Fresh;
        public string Error;
#if LINUX
        public NowKit.St St;
#endif
        public override string ToString() => Src;
    }

    public sealed class ConflictInfo
    {
        public FileItem Item; public string Dst; public long DstSize; public DateTime DstTime, SrcTime;
    }
    public enum ConflictChoice { Overwrite, Skip, Rename, Newer, Cancel }

    public sealed class Job
    {
        static int _seq;
        public readonly int Id = Interlocked.Increment(ref _seq);
        public readonly JobSpec Spec;
        public Job(JobSpec s) { Spec = s; }

        public volatile JobState State = JobState.Queued;
        /// <summary>대기열에서 잠시 멈춤 (사용자가 '대기' 로 둠)</summary>
        public volatile bool Held;
        public long TotalFiles, TotalBytes, DoneFiles, DoneBytes, CopiedBytes, Work, SkippedFiles, Renamed;
        public volatile bool ScanDone;
        public volatile string Current, Message, Plan;
        public readonly List<FileItem> Failed = new List<FileItem>();
        public readonly List<string> Notes = new List<string>(); public readonly Trace Trace = new Trace();
        public DateTime Started, Ended;
        readonly Stopwatch _run = new Stopwatch();
        public TimeSpan Elapsed => FakeElapsed ?? _run.Elapsed;
        /// <summary>DevShot 화면용</summary>
        public TimeSpan? FakeElapsed;
        public long WorkTotal => TotalBytes * (Spec.Verify ? 2 : 1);
        /// <summary>속도 기록 (0.5초마다 복사한 바이트) — 그래프용</summary>
        public readonly List<double> Speeds = new List<double>();
        public HashSet<string> Disks = new HashSet<string>();

        internal readonly CancellationTokenSource Cts = new CancellationTokenSource();
        internal long TBytes; internal readonly object TLock = new object(); internal readonly Stopwatch TClock = new Stopwatch();
        readonly ManualResetEventSlim _gate = new ManualResetEventSlim(true);
        public bool Paused => !_gate.IsSet;
        public void Pause() { if (State == JobState.Running) { _gate.Reset(); _run.Stop(); State = JobState.Paused; } }
        public void Resume() { if (State == JobState.Paused) { State = JobState.Running; _run.Start(); _gate.Set(); } }
        public void Cancel() { Cts.Cancel(); _gate.Set(); }
        public bool Canceled => Cts.IsCancellationRequested;
        internal void Wait() { if (!_gate.IsSet) _gate.Wait(Cts.Token); Cts.Token.ThrowIfCancellationRequested(); }
        internal void RunClock(bool on) { if (on) _run.Start(); else _run.Stop(); }

        /// <summary>같은 이름을 만나면 물을 곳 (UI). 없으면 건너뛰기</summary>
        public Func<Job, ConflictInfo, (ConflictChoice choice, bool all)> Ask;
        /// <summary>계속할지 물을 곳 (공간 부족 등). 없으면 false</summary>
        public Func<Job, string, bool> Confirm;
        public event Action<Job> Finished;
        internal void RaiseFinished() { try { Finished?.Invoke(this); } catch (Exception ex) { Kit.Log("Finished 처리 실패: " + ex.Message); } }

        public string Name => Spec.Title ?? ((Spec.Op == OpKind.Move ? I18n.T("이동") : I18n.T("복사")) + " · " + (Spec.Sources.Count == 1 ? Device.Leaf(Spec.Sources[0]) : I18n.F("{0}개", Spec.Sources.Count)) + " → " + Spec.Dest);
    }

    sealed class ExistsException : Exception { }
#if !LINUX

    /// <summary>프로세스 백그라운드 모드 (CPU · 디스크 · 메모리 우선순위 낮춤) — 겹쳐 불려도 한 번만 켜고 끔</summary>
    static class Quiet
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr h, uint cls);
        static int _n;
        sealed class Scope : IDisposable { bool _on = true; public void Dispose() { if (!_on) return; _on = false; if (Interlocked.Decrement(ref _n) == 0) SetPriorityClass(GetCurrentProcess(), 0x00200000); } }
        public static IDisposable Begin() { if (Interlocked.Increment(ref _n) == 1) SetPriorityClass(GetCurrentProcess(), 0x00100000); return new Scope(); }
    }

    public static unsafe class Engine
    {
        /// <summary>이 크기 이상은 큰 파일 파이프라인 (무버퍼)</summary>
        public const long BigFile = 8L << 20;

        public sealed class Tuning
        {
            public int Workers, BigSlots, Chunk, Chunks; public bool NoBuf, Alternate;
            public Native.VolInfo Src, Dst;
            static string K(Native.Kind k) => k == Native.Kind.Ssd ? "SSD" : k == Native.Kind.Hdd ? "HDD" : k == Native.Kind.Network ? I18n.T("네트워크") : k == Native.Kind.Removable ? I18n.T("이동식") : "?";
            public override string ToString() => I18n.F("{0} → {1}{2} · 작업자 {3} · 큰 파일 동시 {4} · 버퍼 {5}MB×{6}{7}", K(Src?.Kind ?? 0), K(Dst?.Kind ?? 0), Alternate ? " " + I18n.T("(같은 HDD)") : "", Workers, BigSlots, Chunk >> 20, Chunks, NoBuf ? " · " + I18n.T("무버퍼") : "");
        }

        /// <summary>디스크 종류로 동시성 · 버퍼 정하기</summary>
        public static Tuning Tune(JobSpec s)
        {
            var src = Native.Volume(s.Sources[0]);
            var dst = Native.Volume(s.Dest);
            var t = new Tuning { Src = src, Dst = dst };
            bool net = src.Kind == Native.Kind.Network || dst.Kind == Native.Kind.Network;
            bool sameDisk = src.Disks.Length > 0 && src.Disks.Intersect(dst.Disks).Any();
            bool srcHdd = src.Kind == Native.Kind.Hdd || src.Kind == Native.Kind.Removable, dstHdd = dst.Kind == Native.Kind.Hdd || dst.Kind == Native.Kind.Removable;
            int cores = Environment.ProcessorCount;
            if (net) { t.Workers = 8; t.BigSlots = 2; t.Chunk = 4 << 20; t.Chunks = 4; t.NoBuf = false; }
            else if (sameDisk && srcHdd) { t.Workers = 1; t.BigSlots = 1; t.Chunk = 64 << 20; t.Chunks = 2; t.NoBuf = true; t.Alternate = true; }
            else if (srcHdd) { t.Workers = 1; t.BigSlots = 1; t.Chunk = 16 << 20; t.Chunks = 4; t.NoBuf = true; }
            else if (dstHdd) { t.Workers = 2; t.BigSlots = 1; t.Chunk = 16 << 20; t.Chunks = 4; t.NoBuf = true; }
            else { t.Workers = Math.Max(4, Math.Min(16, cores * 2)); t.BigSlots = sameDisk ? 1 : 2; t.Chunk = 32 << 20; t.Chunks = 4; t.NoBuf = true; }   // NVMe: 큰 I/O 가 빠름 (8→32 MB 로 8 GB 8.3→7.4초)
            if (s.Threads > 0) t.Workers = s.Threads;
            if (s.BufMB > 0) t.Chunk = Math.Max(1, Math.Min(256, s.BufMB)) << 20;
            if (s.NoBuffer.HasValue) t.NoBuf = s.NoBuffer.Value && !net;
            return t;
        }

        // ═══════════ 실행 ═══════════
        public static void Run(Job job)
        {
            var s = job.Spec;
            job.Started = DateTime.Now;
            job.State = JobState.Running;
            job.RunClock(true);
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED);   // 작업 중 절전 막기
            var ct = job.Cts.Token;
            var sampler = new Thread(() => Sample(job)) { IsBackground = true, Name = "speed" };
            sampler.Start();
            IDisposable quiet = s.Quiet ? Quiet.Begin() : null;
            try
            {
                Execute(job);
                job.State = job.Canceled ? JobState.Canceled : job.Failed.Count > 0 ? JobState.Failed : JobState.Done;
            }
            catch (OperationCanceledException) { job.State = JobState.Canceled; }
            catch (Exception ex)
            {
                Kit.Log("작업 실패: " + ex);
                job.Message = ex.Message;
                job.State = job.Canceled ? JobState.Canceled : JobState.Failed;
            }
            finally
            {
                job.RunClock(false);
                quiet?.Dispose();
                job.Ended = DateTime.Now;
                job.Current = null;
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
                if (s.Eject && job.State == JobState.Done) try { job.Notes.Add(Device.Eject(s.Dest) ? I18n.T("USB · SD 카드를 안전하게 꺼냈습니다.") : I18n.T("꺼내지 못했습니다 — 다른 프로그램이 쓰고 있을 수 있습니다.")); } catch (Exception ex) { Kit.Log("꺼내기 실패: " + ex.Message); }
                Kit.Log($"작업 끝 #{job.Id} {job.State}: {job.Name} · 파일 {job.DoneFiles}/{job.TotalFiles} · {Kit.Size(job.CopiedBytes)} · {job.Elapsed.TotalSeconds:0.00}초 · 실패 {job.Failed.Count} · {job.Plan}");
                job.RaiseFinished();
            }
        }

        /// <summary>속도 제한: 정한 속도보다 앞서면 잠깐 쉼</summary>
        internal static void Throttle(Job job, long bytes)
        {
            int lim = job.Spec.LimitMBps;
            if (lim <= 0 || bytes <= 0) return;
            lock (job.TLock)
            {
                if (!job.TClock.IsRunning) job.TClock.Start();
                job.TBytes += bytes;
                double wait = job.TBytes / (lim * 1048576.0) - job.TClock.Elapsed.TotalSeconds;
                if (wait > 0.002) Thread.Sleep((int)Math.Min(2000, wait * 1000));
            }
        }

        static void Sample(Job job)
        {
            long last = 0; var sw = Stopwatch.StartNew(); double lastT = 0;
            while (job.State == JobState.Running || job.State == JobState.Paused)
            {
                Thread.Sleep(500);
                if (job.State == JobState.Paused) { lastT = sw.Elapsed.TotalSeconds; last = Interlocked.Read(ref job.CopiedBytes); continue; }
                double now = sw.Elapsed.TotalSeconds; long b = Interlocked.Read(ref job.CopiedBytes);
                lock (job.Speeds) { job.Speeds.Add((b - last) / Math.Max(0.05, now - lastT)); if (job.Speeds.Count > 2400) job.Speeds.RemoveRange(0, 1200); }
                last = b; lastT = now;
            }
        }

        sealed class Ctx
        {
            public Job Job; public JobSpec S; public Tuning T;
            public BlockingCollection<List<FileItem>> Q;
            /// <summary>한 작업자에게 한 번에 주는 같은 폴더 파일 수 (폴더 잠금 다툼 줄이기)</summary>
            public int Batch = 32;
            public SemaphoreSlim Big;
            public readonly object DiskLock = new object();
            public readonly List<(string src, string dst, Native.WIN32_FIND_DATA d)> Dirs = new List<(string, string, Native.WIN32_FIND_DATA)>();
            public readonly List<string> SrcDirs = new List<string>();
            public readonly Dictionary<string, HashSet<string>> Keep = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            public readonly object AskLock = new object();
            public Conflict? AllChoice;
            public Func<string, bool> Excluded = n => false;
            public bool Fat32;
            /// <summary>같은 이름의 원본이 여럿이면: 이 작업이 이미 쓴 자리 (서로 덮어쓰지 않게)</summary>
            public System.Collections.Concurrent.ConcurrentDictionary<string, byte> Taken;
            /// <summary>원본을 다 읽지 못함 → 미러의 지우기를 하지 않음</summary>
            public volatile bool Torn;
            /// <summary>비어 있는 새 이름 (이 작업이 맡아 둔 이름도 피함)</summary>
            public string Free(string path) { while (true) { var p = Unique(path, Taken); if (Taken == null || Taken.TryAdd(p, 0)) return p; } }
        }

        internal static void Execute(Job job)
        {
            var s = job.Spec;
            if (s.Runner != null) { s.Runner(job); job.ScanDone = true; return; }
            if (s.Sources.Count == 0) throw new InvalidOperationException(I18n.T("옮길 항목이 없습니다."));
            // 휴대폰 · 카메라처럼 드라이브 문자가 없는 기기 → Windows 셸 복사 엔진
            if (Device.Is(s.Dest) || s.Sources.Any(Device.Is)) { if (!Adb.TryRun(job)) Device.Run(job); return; }   // USB 디버깅이면 ADB 여러 줄, 아니면 MTP
            string dest = Path.GetFullPath(s.Dest.TrimEnd('\\') + (s.Dest.EndsWith(":") || s.Dest.EndsWith(":\\") ? "\\" : ""));
            s.Dest = dest;
            if (!Native.IsDir(dest))
            {
                if (Native.Exists(dest)) throw new IOException(I18n.F("대상이 폴더가 아닙니다: {0}", dest));
                Directory.CreateDirectory(dest);
            }
            var srcs = new List<string>();
            foreach (var raw in s.Sources)
            {
                string p = Path.GetFullPath(raw);
                if (p.Length > 3) p = p.TrimEnd('\\');
                if (!Native.Exists(p)) { job.Failed.Add(new FileItem { Src = p, Error = I18n.T("찾을 수 없음") }); continue; }
                string pd = p.TrimEnd('\\') + "\\";
                if (Native.IsDir(p) && (dest + "\\").StartsWith(pd, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", p));
                srcs.Add(p);
            }
            if (srcs.Count == 0) return;
            // 정션 · subst · 다른 이름으로 같은 폴더를 가리키는지: 진짜 경로로 봄
            {
                string real = Native.Real(dest).TrimEnd('\\'); var up = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); for (int i = srcs.Count - 1; i >= 0; i--)
                {
                    string p = srcs[i], par = Path.GetDirectoryName(p); if (par == null) continue; if (!up.TryGetValue(par, out var rp)) up[par] = rp = Native.Real(par).TrimEnd('\\');
                    if (string.Equals(rp, real, StringComparison.OrdinalIgnoreCase)) srcs[i] = Path.Combine(dest, Path.GetFileName(p));
                    else if (Native.IsDir(p) && (real + "\\").StartsWith(rp + "\\" + Path.GetFileName(p) + "\\", StringComparison.OrdinalIgnoreCase)) throw new IOException(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", p));
                }
                // 폴더와 그 안의 것을 함께 골랐으면 폴더만 옮기면 됨
                if (s.Op == OpKind.Move && srcs.Count > 1) { var all = new HashSet<string>(srcs, StringComparer.OrdinalIgnoreCase); srcs.RemoveAll(p => { for (var q = Path.GetDirectoryName(p); q != null; q = Path.GetDirectoryName(q)) if (all.Contains(q)) return true; return false; }); }
            }
            var ctx = new Ctx { Job = job, S = s }; if (srcs.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() < srcs.Count) ctx.Taken = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase); if (s.Mirror) job.Trace.Full = true;   // 지운 것까지 있어 하나로 되돌릴 수 없음
            if (s.Exclude.Count > 0)
            {
                var res = s.Exclude.Select(x => new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(x).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)).ToList();
                ctx.Excluded = n => res.Any(r => r.IsMatch(n));
            }

            // ── 같은 볼륨 이동: 통째로 이름 바꾸기 ──
            var walk = new List<(string src, bool rename)>();
            foreach (var p in srcs)
            {
                if (s.Op == OpKind.Move && Native.SameVolume(p, dest))
                {
                    string target = Path.Combine(dest, Path.GetFileName(p));
                    if (string.Equals(Path.GetDirectoryName(p)?.TrimEnd('\\'), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { job.Notes.Add(I18n.F("이미 그 폴더에 있음: {0}", p)); continue; }
                    if (!Native.Exists(target) && (s.Exclude.Count == 0 && ctx.Taken == null || !Native.IsDir(p)))
                    {
                        if (Native.MoveFileExW(Native.L(p), Native.L(target), 0))
                        {
                            Interlocked.Increment(ref job.TotalFiles); Interlocked.Increment(ref job.DoneFiles); Interlocked.Increment(ref job.Renamed); job.Trace.Move(p, target); ctx.Taken?.TryAdd(target, 0);
                            continue;
                        }
                        Kit.Log("이름 바꾸기 실패, 하나씩 옮김: " + p + " — " + Native.Err(null).Message);
                    }
                    walk.Add((p, true));   // 이미 있는 폴더에 합치기 → 파일마다 이름 바꾸기
                }
                else walk.Add((p, false));
            }
            if (walk.Count == 0) { job.ScanDone = true; job.Plan = I18n.T("같은 디스크 — 이름만 바꿈"); return; }

            var t = ctx.T = Tune(s);
            ctx.Fat32 = (t.Dst?.FS ?? "").StartsWith("FAT", StringComparison.OrdinalIgnoreCase);
            job.Plan = walk.All(w => w.rename) ? I18n.T("같은 디스크 — 이름만 바꿈") : t.ToString();
            ctx.Q = new BlockingCollection<List<FileItem>>(new ConcurrentQueue<List<FileItem>>(), 20_000);
            if (int.TryParse(Environment.GetEnvironmentVariable("MAPNOW_BATCH"), out int bt) && bt > 0) ctx.Batch = bt;
            ctx.Big = new SemaphoreSlim(t.BigSlots);

            // ── 훑기 (복사와 동시에) ──
            Exception scanErr = null;
            var swScan = Stopwatch.StartNew();
            var scanner = new Thread(() =>
            {
                try { foreach (var (p, rn) in walk) Scan(ctx, p, dest, rn); Kit.Log($"훑기 {swScan.Elapsed.TotalSeconds:0.00}초 · 파일 {job.TotalFiles} · 폴더 {ctx.Dirs.Count}"); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { scanErr = ex; }
                finally { job.ScanDone = true; ctx.Q.CompleteAdding(); }
                // 공간 확인 (다 훑은 뒤)
                try
                {
                    if (scanErr == null && !job.Canceled && !walk.All(w => w.rename))
                    {
                        long need = job.TotalBytes - job.DoneBytes, free = Native.FreeSpace(dest);
                        if (free >= 0 && need > free + (64L << 20))
                        {
                            string m = I18n.F("대상 디스크 공간이 모자랄 수 있습니다. 남은 복사 {0}, 남은 공간 {1}. 계속할까요?", Kit.Size(need), Kit.Size(free));
                            if (job.Confirm == null || !job.Confirm(job, m)) { job.Message = I18n.T("공간이 부족해 멈췄습니다."); job.Cancel(); }
                        }
                    }
                }
                catch (Exception ex) { Kit.Log("공간 확인 실패: " + ex.Message); }
            }) { IsBackground = true, Name = "scan" };
            scanner.Start();

            // ── 작업자 ──
            var workers = new List<Thread>();
            Exception fatal = null;
            for (int i = 0; i < t.Workers; i++)
            {
                var th = new Thread(() =>
                {
                    IntPtr buf = Native.Alloc(SmallBuf);
                    try
                    {
                        foreach (var batch in ctx.Q.GetConsumingEnumerable(job.Cts.Token)) foreach (var it in batch) Process(ctx, it, buf);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { fatal = ex; job.Cancel(); }
                    finally { Native.Free(buf); }
                }, 256 * 1024) { IsBackground = true, Name = "copy" + i };
                th.Start(); workers.Add(th);
            }
            foreach (var w in workers) w.Join();
            scanner.Join();
            if (fatal != null) throw fatal;
            if (scanErr != null) throw scanErr;
            job.Wait();
            Kit.Log($"복사 끝 {swScan.Elapsed.TotalSeconds:0.00}초");

            // ── 폴더 시간 · 속성 (깊은 것부터) ──
            job.Current = I18n.T("폴더 정리 중");
            for (int i = ctx.Dirs.Count - 1; i >= 0; i--)
            {
                var (sd, dd, d) = ctx.Dirs[i];
                try { FixDir(ctx, sd, dd, d); } catch (Exception ex) { Kit.Log("폴더 속성 실패 " + dd + ": " + ex.Message); }
            }
            Kit.Log($"폴더 정리 끝 {swScan.Elapsed.TotalSeconds:0.00}초");
            // ── 미러: 원본에 없는 것 지우기 ──
            if (s.Mirror && s.Op == OpKind.Copy && !job.Canceled) { if (ctx.Torn) lock (job.Notes) job.Notes.Add(I18n.T("원본을 다 읽지 못해, 대상에만 있는 것을 지우지 않았습니다.")); else Purge(ctx); }
            // ── 이동: 빈 원본 폴더 지우기 ──
            if (s.Op == OpKind.Move && !job.Canceled)
                for (int i = ctx.SrcDirs.Count - 1; i >= 0; i--)
                {
                    string d = ctx.SrcDirs[i];
                    Native.SetFileAttributesW(Native.L(d), Native.A_NORMAL);
                    if (!Native.RemoveDirectoryW(Native.L(d)) && job.Failed.Count == 0) Kit.Log("원본 폴더를 지우지 못함: " + d + " — " + Native.Err(null).Message);
                }
        }

        const int SmallBuf = 4 << 20;
        static readonly bool UseCopyFile = Environment.GetEnvironmentVariable("MAPNOW_COPYFILE") == "1";   // 시험용: 큰 파일도 CopyFile

        // ═══════════ 훑기 ═══════════
        static void Scan(Ctx c, string src, string destDir, bool rename)
        {
            var job = c.Job;
            string name = Path.GetFileName(src);
            if (string.IsNullOrEmpty(name)) name = (Native.Volume(src).Root ?? "drive").TrimEnd('\\', ':').Replace(":", "") + "_drive";
            string dst = Path.Combine(destDir, name);
            if (!Native.IsDir(src))
            {
                var d = FindOne(src);
                Add(c, d, src, dst, rename);
                return;
            }
            // 폴더 자체
            var root = FindOne(src); if (c.S.Op == OpKind.Move && Native.IsLink(root)) { lock (job.Failed) job.Failed.Add(new FileItem { Src = src, Dst = dst, Error = I18n.T("다른 폴더를 가리키는 연결(정션 · 심볼릭 링크)이라 옮기지 않았습니다 — 안의 것을 옮기려면 가리키는 폴더에서 해 주세요.") }); return; }
            if (!EnsureDir(c, src, dst, root, out bool rootFresh)) return;
            var stack = new Stack<(string s, string d, bool fresh)>();
            stack.Push((src, dst, rootFresh));
            while (stack.Count > 0)
            {
                job.Wait();
                var (sd, dd, fresh) = stack.Pop();
                if (c.S.Op == OpKind.Move) c.SrcDirs.Add(sd);
                HashSet<string> keep = null;
                if (c.S.Mirror) lock (c.Keep) if (!c.Keep.TryGetValue(dd, out keep)) c.Keep[dd] = keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<Native.WIN32_FIND_DATA> items;
                try { items = Native.List(sd).ToList(); }
                catch (Exception ex) { c.Torn = true; lock (job.Failed) job.Failed.Add(new FileItem { Src = sd, Dst = dd, Error = ex.Message }); continue; }
                var subs = new List<(string, string, bool)>();
                var pend = new List<FileItem>();
                foreach (var d in items)
                {
                    keep?.Add(d.Name);   // 뺀 항목도 미러 정리에서 지우지 않음
                    if (c.Excluded(d.Name)) continue;
                    string s2 = sd.TrimEnd('\\') + "\\" + d.Name, d2 = dd.TrimEnd('\\') + "\\" + d.Name;
                    if ((d.Attr & Native.A_DIR) != 0)
                    {
                        if (Native.IsLink(d)) { lock (job.Notes) job.Notes.Add(I18n.F("연결 폴더(정션 · 심볼릭 링크)는 따라가지 않고 건너뜀: {0}", s2)); continue; }
                        if (EnsureDir(c, s2, d2, d, out bool f2)) subs.Add((s2, d2, f2));
                    }
                    else Add(c, d, s2, d2, rename, fresh, pend);
                }
                Flush(c, pend);
                // 이름 순서대로 꺼내도록 거꾸로 넣음
                for (int i = subs.Count - 1; i >= 0; i--) stack.Push(subs[i]);
            }
        }

        static Native.WIN32_FIND_DATA FindOne(string path)
        {
            var h = Native.FindFirstFileExW(Native.L(path.TrimEnd('\\')), 1, out var d, 0, IntPtr.Zero, 0);
            if (h == Native.INVALID)
            {
                // 드라이브 뿌리 등
                if (!Native.Stat(path, out var a)) throw Native.Err(I18n.T("읽지 못함"), path);
                return new Native.WIN32_FIND_DATA { Attr = a.Attr, Created = a.Created, Accessed = a.Accessed, Written = a.Written, SizeHigh = a.SizeHigh, SizeLow = a.SizeLow, Name = Path.GetFileName(path) };
            }
            Native.FindClose(h);
            return d;
        }

        static bool EnsureDir(Ctx c, string src, string dst, Native.WIN32_FIND_DATA d) => EnsureDir(c, src, dst, d, out _);
        static bool EnsureDir(Ctx c, string src, string dst, Native.WIN32_FIND_DATA d, out bool fresh)
        {
            fresh = false;
            uint a = Native.GetFileAttributesW(Native.L(dst));
            if (a != Native.INVALID_ATTR && (a & Native.A_DIR) == 0)
            {
                lock (c.Job.Failed) c.Job.Failed.Add(new FileItem { Src = src, Dst = dst, Error = I18n.T("같은 이름의 파일이 있어 폴더를 만들 수 없음") });
                return false;
            }
            if (a == Native.INVALID_ATTR && Native.CreateDirectoryW(Native.L(dst), IntPtr.Zero)) { fresh = true; c.Job.Trace.Dir(src, dst); }
            else if (a == Native.INVALID_ATTR)
            {
                int e = Marshal.GetLastWin32Error();
                if (e != Native.ERROR_ALREADY_EXISTS)
                {
                    // 부모가 없으면 (드물게) 만들어서 다시
                    try { Directory.CreateDirectory(dst); }
                    catch (Exception ex) { lock (c.Job.Failed) c.Job.Failed.Add(new FileItem { Src = src, Dst = dst, Error = ex.Message }); return false; }
                }
            }
            else if (Native.IsLink(dst))
            {
                // 대상 안의 연결 너머는 다른 곳의 폴더: 미러는 덮어쓰지도 치우지도 않음. 그냥 복사는 들어가되 알림 (사용자가 고른 대상 폴더 자신은 연결이어도 됨)
                if (c.S.Mirror) { lock (c.Job.Failed) c.Job.Failed.Add(new FileItem { Src = src, Dst = dst, Error = I18n.T("대상의 이 폴더는 다른 폴더를 가리키는 연결(정션 · 심볼릭 링크)이라 건드리지 않았습니다. 똑같이 맞추려면 연결을 진짜 폴더로 바꾸거나, 가리키는 폴더를 대상으로 골라 주세요.") }); return false; }
                lock (c.Job.Notes) c.Job.Notes.Add(I18n.F("대상의 연결(정션 · 심볼릭 링크)을 지나 그 너머의 폴더에 넣음: {0}", dst));
            }
            lock (c.Dirs) c.Dirs.Add((src, dst, d));
            return true;
        }

        // 같은 폴더의 파일은 묶어서 한 작업자에게: 여러 작업자가 한 폴더에 동시에 만들면 NTFS 폴더 잠금을 서로 기다려 느려짐
        // (작업자 수를 늘릴수록 오히려 느려지던 원인). 큰 파일은 따로 — 파이프라인이 알아서 빠름.
        static void Add(Ctx c, Native.WIN32_FIND_DATA d, string src, string dst, bool rename, bool fresh = false, List<FileItem> pend = null)
        {
            var it = new FileItem { Src = src, Dst = dst, Size = ((long)d.SizeHigh << 32) | d.SizeLow, Attr = d.Attr, Created = d.Created, Accessed = d.Accessed, Written = d.Written, Rename = rename, Fresh = fresh && !rename };
            Interlocked.Increment(ref c.Job.TotalFiles);
            Interlocked.Add(ref c.Job.TotalBytes, it.Size);
            if (pend == null || it.Size >= BigFile) { c.Q.Add(new List<FileItem> { it }, c.Job.Cts.Token); return; }
            pend.Add(it);
            if (pend.Count >= c.Batch) Flush(c, pend);
        }
        static void Flush(Ctx c, List<FileItem> pend)
        {
            if (pend.Count == 0) return;
            c.Q.Add(new List<FileItem>(pend), c.Job.Cts.Token);
            pend.Clear();
        }

        // ═══════════ 파일 하나 ═══════════
        static readonly int[] Transient = { Native.ERROR_SHARING_VIOLATION, 33 /*LOCK*/, 53, 59, 64, 121, 1231, 1236, 1450, 1460 };

        static void Process(Ctx c, FileItem it, IntPtr buf)
        {
            var job = c.Job;
            job.Wait();
            job.Current = it.Src;
            string dst = it.Dst;
            long counted = 0; bool over = false;
            // 원본과 대상이 같은 파일 (같은 폴더에 복사) → 이름 바꾸기
            if (string.Equals(it.Src, dst, StringComparison.OrdinalIgnoreCase))
            {
                if (c.S.Op == OpKind.Move) { Skip(job, it); return; }
                dst = c.Free(dst);
            }
            else if (c.Taken != null && !c.Taken.TryAdd(dst, 0)) dst = c.Free(dst);   // 이 작업이 방금 쓴 자리: 어떤 규칙이든 둘 다 남김
            else if (!it.Fresh && Native.Stat(dst, out var da))
            {
                var ch = Resolve(c, it, dst, da);
                if (ch == ConflictChoice.Cancel) { job.Cancel(); job.Wait(); }
                if (ch == ConflictChoice.Skip) 
                {
                    // 이미 옮겨져 있음: 내용까지 같을 때만 원본을 지움. 먼저 보기에서 '그대로 둠' 을 고른 것은 원본도 그대로
                    Skip(job, it); if (c.S.Op != OpKind.Move || c.S.Plan != null || c.S.Conflict != Conflict.Changed || !SameFile(it, da) || Native.SameId(it.Src, dst)) return;
                    if (SameBytes(c, it, dst)) { DeleteSource(job, it); job.Trace.Twin(); } else lock (job.Notes) job.Notes.Add(I18n.F("크기와 시각은 같지만 내용까지 같은지 확인되지 않아 원본을 남겨 두었습니다: {0}", it.Src)); return;
                }
                if (ch == ConflictChoice.Rename) dst = c.Free(dst);
                else { if (Native.SameId(it.Src, dst)) { Skip(job, it); lock (job.Notes) job.Notes.Add(I18n.F("원본과 대상이 디스크의 같은 파일이라 그대로 둠: {0}", dst)); return; } over = true; }
            }
            if (c.Fat32 && it.Size > 0xFFFFFFFFL)
            {
                it.Error = I18n.T("FAT32 는 4 GB 넘는 파일을 담을 수 없습니다 — USB · SD 카드를 exFAT 또는 NTFS 로 포맷하세요.");
                lock (job.Failed) job.Failed.Add(it);
                Interlocked.Add(ref job.DoneBytes, it.Size); Interlocked.Add(ref job.Work, it.Size * (c.S.Verify ? 2 : 1));
                return;
            }
            bool mv = c.S.Op == OpKind.Move && !it.Rename; Native.WIN32_FILE_ATTRIBUTE_DATA was = default(Native.WIN32_FILE_ATTRIBUTE_DATA); for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (it.Rename)
                    {
                        Place(it.Src, dst, over);
                        Interlocked.Add(ref job.DoneBytes, it.Size); Interlocked.Add(ref job.Work, it.Size * (c.S.Verify ? 2 : 1));
                        Interlocked.Increment(ref job.DoneFiles); Interlocked.Increment(ref job.Renamed); job.Trace.Move(it.Src, dst, over);
                        return;
                    }
                    if (mv && !Native.Stat(it.Src, out was)) throw Native.Err(I18n.T("원본을 열지 못함"), it.Src);
                    if (it.Size >= BigFile && (it.Attr & (Native.A_ENCRYPTED | Native.A_REPARSE)) == 0 && !UseCopyFile)
                    {
                        c.Big.Wait(job.Cts.Token);
                        try { CopyBig(c, it, ref dst, over, ref counted, c.T.NoBuf); }
                        catch (IOException ex) when (c.T.NoBuf && Native.Code(ex) == Native.ERROR_INVALID_PARAMETER)
                        {
                            // 섹터 크기가 특이한 장치 → 버퍼 쓰는 방식으로 다시
                            Undo(job, ref counted);
                            CopyBig(c, it, ref dst, over, ref counted, false);
                        }
                        finally { c.Big.Release(); }
                    }
                    else if (over)
                    {
                        // 덮어쓰기: 옆에 다 쓴 뒤 바꿔치기 (중간에 실패해도 옛 파일이 남음)
                        string tmp = Temp(dst); try { CopySmall(c, it, tmp, buf, ref counted); KeepAcl(c, dst, tmp); Place(tmp, dst, true); tmp = null; } finally { if (tmp != null) { Native.SetFileAttributesW(Native.L(tmp), Native.A_NORMAL); Native.DeleteFileW(Native.L(tmp)); } }
                    }
                    else CopySmall(c, it, dst, buf, ref counted);
                    break;
                }
                catch (OperationCanceledException) { throw; }
                catch (ExistsException) { it.Fresh = false; Process(c, it, buf); return; }   // 그새 누가 만들었음 → 같은 이름 처리부터 다시
                catch (Exception ex)
                {
                    Undo(job, ref counted);
                    int code = Native.Code(ex);
                    if (attempt < c.S.Retries && Transient.Contains(code) && !job.Canceled)
                    {
                        Kit.Log($"다시 시도 {attempt + 1}: {it.Src} — {ex.Message}");
                        Thread.Sleep(800 * (attempt + 1));
                        job.Wait();
                        continue;
                    }
                    it.Error = ex.Message;
                    lock (job.Failed) job.Failed.Add(it);
                    Interlocked.Add(ref job.DoneBytes, it.Size); Interlocked.Add(ref job.Work, it.Size * (c.S.Verify ? 2 : 1));
                    return;
                }
            }
            Interlocked.Increment(ref job.DoneFiles); job.Trace.File(it.Src, dst, over);
            if (mv)
            {
                if (Native.Stat(it.Src, out var now) && now.Written == was.Written && now.SizeLow == was.SizeLow && now.SizeHigh == was.SizeHigh) DeleteSource(job, it);
                else lock (job.Failed) job.Failed.Add(new FileItem { Src = it.Src, Dst = dst, Error = I18n.T("복사하는 동안 원본이 바뀌어, 원본을 지우지 않고 남겨 두었습니다") });
            }
        }

        /// <summary>마지막 자리에 놓기. over 가 아니면 그 자리에 있는 것을 절대 덮어쓰지 않음</summary>
        static void Place(string from, string to, bool over)
        {
            if (Native.MoveFileExW(Native.L(from), Native.L(to), over ? Native.MOVEFILE_REPLACE_EXISTING : 0)) return; int e = Marshal.GetLastWin32Error();
            if (!over && (e == Native.ERROR_FILE_EXISTS || e == Native.ERROR_ALREADY_EXISTS)) throw new ExistsException();
            if (over && e == 5 && Native.Stat(to, out var a) && (a.Attr & (Native.A_READONLY | Native.A_HIDDEN | Native.A_SYSTEM)) != 0) { Native.SetFileAttributesW(Native.L(to), Native.A_NORMAL); if (Native.MoveFileExW(Native.L(from), Native.L(to), Native.MOVEFILE_REPLACE_EXISTING)) return; e = Marshal.GetLastWin32Error(); Native.SetFileAttributesW(Native.L(to), a.Attr); }   // 읽기 전용 · 숨김이어도 덮어쓰기
            throw Native.Err(I18n.T("이름 바꾸기 실패"), to, e);
        }
        /// <summary>쓰는 동안의 이름: 옆에, 긴 이름이어도 만들 수 있게 줄여서</summary>
        static string Temp(string dst) { int i = dst.LastIndexOf('\\'); string n = dst.Substring(i + 1); if (n.Length > 200) n = n.Substring(0, char.IsHighSurrogate(n[199]) ? 199 : 200); return dst.Substring(0, i + 1) + n + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".mapnow~"; }
        /// <summary>덮어쓸 때 그 파일에 따로 준 권한은 그대로</summary>
        static void KeepAcl(Ctx c, string old, string tmp)
        {
            if (c.S.Acl || c.Fat32) return; try { const System.Security.AccessControl.AccessControlSections A = System.Security.AccessControl.AccessControlSections.Access; var s = File.GetAccessControl(old, A); if (!s.AreAccessRulesProtected && s.GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier)).Count == 0) return; var n = new System.Security.AccessControl.FileSecurity(); n.SetSecurityDescriptorBinaryForm(s.GetSecurityDescriptorBinaryForm(), A); File.SetAccessControl(tmp, n); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException || ex is InvalidOperationException) { }
        }

        static void Skip(Job job, FileItem it)
        {
            Interlocked.Increment(ref job.SkippedFiles); Interlocked.Increment(ref job.DoneFiles);
            Interlocked.Add(ref job.DoneBytes, it.Size); Interlocked.Add(ref job.Work, it.Size * (job.Spec.Verify ? 2 : 1));
        }
        static void Undo(Job job, ref long counted)
        {
            if (counted == 0) return;
            Interlocked.Add(ref job.DoneBytes, -counted); Interlocked.Add(ref job.CopiedBytes, -counted); Interlocked.Add(ref job.Work, -counted);
            counted = 0;
        }

        static void DeleteSource(Job job, FileItem it)
        {
            string p = Native.L(it.Src);
            if ((it.Attr & (Native.A_READONLY | Native.A_HIDDEN | Native.A_SYSTEM)) != 0) Native.SetFileAttributesW(p, Native.A_NORMAL);
            if (!Native.DeleteFileW(p))
            {
                var ex = Native.Err(I18n.T("복사는 했지만 원본을 지우지 못함"), it.Src);
                lock (job.Failed) job.Failed.Add(new FileItem { Src = it.Src, Dst = it.Dst, Size = 0, Error = ex.Message });
            }
        }

        /// <summary>두 파일의 내용이 정말 같은지 (읽지 못함 · 쓰는 중 · 링크 · 온라인에만 있음 = 모름 = false)</summary>
        static bool SameBytes(Ctx c, FileItem it, string dst)
        {
            if (Cloud.Online(it.Attr) || Cloud.Online(dst) || Native.IsLink(it.Src) || Native.IsLink(dst)) return false; c.Job.Current = I18n.T("검증") + ": " + it.Src; try
            {
                SafeFileHandle Open(string p, uint share) { var h = Native.CreateFileW(Native.L(p), Native.GENERIC_READ, share, IntPtr.Zero, Native.OPEN_EXISTING, Native.FLAG_SEQUENTIAL, IntPtr.Zero); if (h.IsInvalid) throw Native.Err(null, p); return h; }
                using (var x = new FileStream(Open(it.Src, Native.SHARE_READ), FileAccess.Read, 1)) using (var y = new FileStream(Open(dst, Native.SHARE_READ), FileAccess.Read, 1))
                {
                    if (x.Length != y.Length || x.Length != it.Size) return false; int n = (int)Math.Max(4096, Math.Min(1 << 20, it.Size)); var a = new byte[n]; var b = new byte[n]; int Fill(FileStream s, byte[] t) { int k = 0, r; while (k < n && (r = s.Read(t, k, n - k)) > 0) k += r; return k; }
                    while (true) { c.Job.Wait(); int i = Fill(x, a), j = Fill(y, b); if (i != j) return false; for (int k = 0; k < i; k++) if (a[k] != b[k]) return false; if (i < n) break; }
                }
                return Native.Stat(it.Src, out var now) && now.Written == it.Written && (((long)now.SizeHigh << 32) | now.SizeLow) == it.Size;
            }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
        static bool SameFile(FileItem it, Native.WIN32_FILE_ATTRIBUTE_DATA d)
        {
            long ds = ((long)d.SizeHigh << 32) | d.SizeLow;
            return ds == it.Size && Math.Abs(d.Written - it.Written) <= 20_000_000;   // 2초 (FAT · exFAT 시간 단위)
        }

        static ConflictChoice Resolve(Ctx c, FileItem it, string dst, Native.WIN32_FILE_ATTRIBUTE_DATA d)
        {
            if (c.S.Plan != null)
            {
                long ds = ((long)d.SizeHigh << 32) | d.SizeLow; if (c.S.Plan.TryGetValue(dst, out var pl) && string.Equals(pl.Src, it.Src, StringComparison.OrdinalIgnoreCase) && pl.SrcSize == it.Size && pl.SrcTime == it.Written && pl.DstSize == ds && pl.DstTime == d.Written) return pl.Do;
                lock (c.Job.Notes) c.Job.Notes.Add(I18n.F("본 뒤에 생기거나 바뀌어 둘 다 남김: {0}", dst)); return ConflictChoice.Rename;
            }
            var mode = c.AllChoice ?? c.S.Conflict;
            switch (mode)
            {
                case Conflict.Overwrite: return ConflictChoice.Overwrite;
                case Conflict.Skip: return ConflictChoice.Skip;
                case Conflict.Rename: return ConflictChoice.Rename;
                case Conflict.Newer: return it.Written > d.Written + 20_000_000 ? ConflictChoice.Overwrite : ConflictChoice.Skip;
                case Conflict.Changed: return SameFile(it, d) ? ConflictChoice.Skip : ConflictChoice.Overwrite;
            }
            // 묻기: 한 번에 하나씩, '모두에 적용' 이면 이후는 묻지 않음
            lock (c.AskLock)
            {
                if (c.AllChoice != null) return Resolve(c, it, dst, d);
                if (c.Job.Ask == null) return ConflictChoice.Skip;
                c.Job.RunClock(false);
                var prev = c.Job.State;
                try
                {
                    var info = new ConflictInfo { Item = it, Dst = dst, DstSize = ((long)d.SizeHigh << 32) | d.SizeLow, DstTime = DateTime.FromFileTime(d.Written), SrcTime = DateTime.FromFileTime(it.Written) };
                    var (ch, all) = c.Job.Ask(c.Job, info);
                    if (all && ch != ConflictChoice.Cancel)
                        c.AllChoice = ch == ConflictChoice.Overwrite ? Conflict.Overwrite : ch == ConflictChoice.Skip ? Conflict.Skip : ch == ConflictChoice.Rename ? Conflict.Rename : Conflict.Newer;
                    if (ch == ConflictChoice.Newer) return it.Written > d.Written + 20_000_000 ? ConflictChoice.Overwrite : ConflictChoice.Skip;
                    return ch;
                }
                finally { if (prev == JobState.Running) c.Job.RunClock(true); }
            }
        }

        /// <summary>"이름 (2).확장자" 처럼 없는 이름</summary>
        public static string Unique(string path) => Unique(path, null);
        static string Unique(string path, ConcurrentDictionary<string, byte> taken)
        {
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!Native.Exists(p) && (taken == null || !taken.ContainsKey(p))) return p;
            }
        }

        // ── 열기 (다른 프로그램이 쓰는 중이면 쓰기 공유도 허용해서 한 번 더) ──
        static SafeFileHandle OpenRead(string path, uint flags)
        {
            var h = Native.CreateFileW(Native.L(path), Native.GENERIC_READ, Native.SHARE_READ | Native.SHARE_DELETE, IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            if (h.IsInvalid && Marshal.GetLastWin32Error() == Native.ERROR_SHARING_VIOLATION)
                h = Native.CreateFileW(Native.L(path), Native.GENERIC_READ, Native.SHARE_READ | Native.SHARE_WRITE | Native.SHARE_DELETE, IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            if (h.IsInvalid) throw Native.Err(I18n.T("원본을 열지 못함"), path);
            return h;
        }
        static SafeFileHandle OpenWrite(string path, uint flags)
        {
            var h = Native.CreateFileW(Native.L(path), Native.GENERIC_WRITE | Native.GENERIC_READ | Native.DELETE, Native.SHARE_READ | Native.SHARE_WRITE | Native.SHARE_DELETE, IntPtr.Zero, Native.CREATE_ALWAYS, flags | Native.A_NORMAL, IntPtr.Zero);   // 추가 데이터 흐름(ADS)을 같은 파일에 열 수 있게
            if (h.IsInvalid) throw Native.Err(I18n.T("대상을 만들지 못함"), path);
            return h;
        }

        static uint SettableAttr(uint a) { a &= 0x2027; return a == 0 ? Native.A_NORMAL : a; }

        static void Finish(Ctx c, FileItem it, SafeFileHandle hs, SafeFileHandle hd, string dst)
        {
            if (c.S.Streams) CopyStreams(c, it, hs, dst);
            if (c.S.Times || c.S.Attrs)
                Native.SetBasic(hd, c.S.Times ? it.Created : 0, c.S.Times ? it.Accessed : 0, c.S.Times ? it.Written : 0, c.S.Attrs ? SettableAttr(it.Attr) : 0);
        }

        static void CopyStreams(Ctx c, FileItem it, SafeFileHandle hs, string dst)
        {
            List<(string name, long size)> ss;
            try { ss = Native.Streams(hs); } catch { return; }
            foreach (var (name, _) in ss)
            {
                string n = name.EndsWith(":$DATA") ? name.Substring(0, name.Length - 6) : name;   // ":Zone.Identifier"
                try
                {
                    using (var a = Native.CreateFileW(Native.L(it.Src) + n, Native.GENERIC_READ, Native.SHARE_READ | Native.SHARE_WRITE | Native.SHARE_DELETE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                    using (var b = Native.CreateFileW(Native.L(dst) + n, Native.GENERIC_WRITE, Native.SHARE_READ | Native.SHARE_WRITE | Native.SHARE_DELETE, IntPtr.Zero, Native.CREATE_ALWAYS, 0, IntPtr.Zero))
                    {
                        if (a.IsInvalid || b.IsInvalid) throw Native.Err(null);
                        var tmp = new byte[64 * 1024];
                        fixed (byte* p = tmp)
                            while (Native.ReadFile(a, p, tmp.Length, out int r, IntPtr.Zero) && r > 0)
                                if (!Native.WriteFile(b, p, r, out _, IntPtr.Zero)) throw Native.Err(null);
                    }
                }
                catch (Exception ex) { lock (c.Job.Notes) c.Job.Notes.Add(I18n.F("추가 데이터 흐름 {0} 을(를) 옮기지 못함: {1}", n, it.Src)); Kit.Log("ADS 실패 " + it.Src + n + ": " + ex.Message); }
            }
        }

        static void CopyAcl(Ctx c, string src, string dst)
        {
            if (!c.S.Acl) return;
            try
            {
                var sec = File.GetAccessControl(src, System.Security.AccessControl.AccessControlSections.Access);
                File.SetAccessControl(dst, sec);
            }
            catch (Exception ex) { lock (c.Job.Notes) if (c.Job.Notes.Count < 500) c.Job.Notes.Add(I18n.F("권한(ACL)을 옮기지 못함: {0} — {1}", src, ex.Message)); }
        }

        // ── 작은 파일: Windows CopyFile (여러 작업자가 동시에)
        //    직접 읽고 쓰는 것보다 2~3배 빠름: CopyFile 은 '복사본' 이라고 파일 시스템 필터(Defender 등)에 알려 다시 검사하지 않게 한다.
        //    데이터 · 추가 데이터 흐름(ADS) · 속성 · 수정한 시간은 CopyFile 이, 만든 시간 · 접근 시간은 뒤에서 맞춤.
        [ThreadStatic] static FileItem _cbItem;
        [ThreadStatic] static JobSpec _cbSpec;
        [ThreadStatic] static Job _cbJob;
        [ThreadStatic] static long _cbDone;
        static readonly Native.CopyProgress CopyCb = (total, done, ss, sd, stream, reason, hs, hd, data) =>
        {
            var it = _cbItem; var s = _cbSpec;
            // 처음 (첫 흐름 시작): CopyFile 이 연 대상 핸들에 만든 · 접근 시간을 바로 적음 (다시 열지 않음 → 빠름)
            if (reason == 1 && stream == 1 && it != null && s.Times) Native.SetBasic(hd, it.Created, it.Accessed, 0, 0);
            long d = done - _cbDone; _cbDone = done;
            if (d > 0 && _cbJob != null) { Interlocked.Add(ref _cbJob.DoneBytes, d); Interlocked.Add(ref _cbJob.CopiedBytes, d); Interlocked.Add(ref _cbJob.Work, d); Throttle(_cbJob, d); }
            return _cbJob != null && _cbJob.Canceled ? 1u : 0u;
        };

        static void CopySmall(Ctx c, FileItem it, string dst, IntPtr buf, ref long counted)
        {
            var job = c.Job;
            uint fl = ((it.Attr & Native.A_REPARSE) != 0 ? Native.COPY_FILE_COPY_SYMLINK : 0) | 1u /*FAIL_IF_EXISTS: 덮어쓰기는 옆에 쓴 뒤 바꿔치기*/;
            _cbItem = it; _cbSpec = c.S; _cbJob = job; _cbDone = 0;
            try
            {
                if (!Native.CopyFileExCb(Native.L(it.Src), Native.L(dst), CopyCb, IntPtr.Zero, IntPtr.Zero, fl))
                {
                    int e = Marshal.GetLastWin32Error();
                    if (e == 1235 /*REQUEST_ABORTED*/) { counted += _cbDone; job.Wait(); }
                    if (e == Native.ERROR_FILE_EXISTS) throw new ExistsException();
                    _cbDone = 0;
                    if ((fl & Native.COPY_FILE_COPY_SYMLINK) == 0 || !Native.CopyFileExCb(Native.L(it.Src), Native.L(dst), CopyCb, IntPtr.Zero, IntPtr.Zero, fl & 1)) { counted += _cbDone; throw Native.Err(I18n.T("복사 실패"), it.Src, e); }
                }
                counted += _cbDone;
            }
            finally { _cbItem = null; _cbJob = null; }
            if (counted != it.Size) { long diff = it.Size - counted; Interlocked.Add(ref job.DoneBytes, diff); Interlocked.Add(ref job.CopiedBytes, diff); Interlocked.Add(ref job.Work, diff); counted = it.Size; }
            if (!c.S.Attrs) Native.SetFileAttributesW(Native.L(dst), Native.A_NORMAL);
            CopyAcl(c, it.Src, dst);
            if (c.S.Verify)
            {
                ulong want = HashFile(c, it.Src, buf, SmallBuf, false);
                VerifyFile(c, it, dst, want, buf, SmallBuf);
            }
        }

        static ulong HashFile(Ctx c, string path, IntPtr buf, int bufSize, bool noBuf)
        {
            var h = Hashes.New(c.S.HashKind);
            using (var f = OpenRead(path, (noBuf ? Native.FLAG_NO_BUFFERING : 0) | Native.FLAG_SEQUENTIAL))
                while (true)
                {
                    if (!Native.ReadFile(f, (byte*)buf, bufSize, out int r, IntPtr.Zero)) throw Native.Err(I18n.T("읽기 실패"), path);
                    if (r == 0) break;
                    h.Update((byte*)buf, r);
                    if (r < bufSize) break;
                }
            return h.Final();
        }

        // ── 큰 파일: 읽기 ↔ 쓰기 파이프라인 ──
        static void CopyBig(Ctx c, FileItem it, ref string dst_, bool over, ref long counted, bool noBuf)
        {
            var job = c.Job; var t = c.T;
            int chunk = t.Chunk, n = Math.Max(2, t.Chunks);
            string dst = dst_, tmp = Temp(dst);
            var bufs = new IntPtr[n];
            IHasher hasher = c.S.Verify ? Hashes.New(c.S.HashKind) : null;
            long total = 0, cnt = 0;
            bool ok = false;
            try
            {
                for (int i = 0; i < n; i++) bufs[i] = Native.Alloc(chunk);
                using (var hs = OpenRead(it.Src, (noBuf ? Native.FLAG_NO_BUFFERING : 0) | Native.FLAG_SEQUENTIAL))
                {
                    var hd = OpenWrite(tmp, noBuf ? Native.FLAG_NO_BUFFERING : 0);
                    try
                    {
                        Native.SetAlloc(hd, it.Size);
                        var free = new BlockingCollection<int>(n); for (int i = 0; i < n; i++) free.Add(i);
                        var full = new BlockingCollection<(int idx, int len)>(n);
                        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(job.Cts.Token))
                        {
                            Exception werr = null;
                            var writer = new Thread(() =>
                            {
                                try
                                {
                                    foreach (var (idx, len) in full.GetConsumingEnumerable(stop.Token))
                                    {
                                        IntPtr ip = bufs[idx]; int hl = len;
                                        byte* p = (byte*)ip;
                                        Task ht = hasher != null ? Task.Run(() => hasher.Update((byte*)ip, hl)) : null;
                                        int wlen = noBuf ? (len + 4095) & ~4095 : len;
                                        bool wok; int w;
                                        if (t.Alternate) lock (c.DiskLock) wok = Native.WriteFile(hd, p, wlen, out w, IntPtr.Zero);
                                        else wok = Native.WriteFile(hd, p, wlen, out w, IntPtr.Zero);
                                        if (!wok || w != wlen) throw Native.Err(I18n.T("쓰기 실패"), dst);
                                        ht?.Wait();
                                        Interlocked.Add(ref cnt, len);
                                        Interlocked.Add(ref job.DoneBytes, len); Interlocked.Add(ref job.CopiedBytes, len); Interlocked.Add(ref job.Work, len);
                                        free.Add(idx);
                                        Throttle(job, len);
                                    }
                                }
                                catch (OperationCanceledException) { }
                                catch (Exception ex) { werr = ex; try { stop.Cancel(); } catch { } }
                            }, 256 * 1024) { IsBackground = true, Name = "write" };
                            writer.Start();
                            try
                            {
                                while (true)
                                {
                                    job.Wait();
                                    int idx = free.Take(stop.Token);
                                    int r; bool rok;
                                    if (t.Alternate) lock (c.DiskLock) rok = Native.ReadFile(hs, (byte*)bufs[idx], chunk, out r, IntPtr.Zero);
                                    else rok = Native.ReadFile(hs, (byte*)bufs[idx], chunk, out r, IntPtr.Zero);
                                    if (!rok) throw Native.Err(I18n.T("읽기 실패"), it.Src);
                                    if (r == 0) break;
                                    total += r;
                                    full.Add((idx, r), stop.Token);
                                    if (r < chunk) break;
                                }
                                full.CompleteAdding();
                                writer.Join();
                            }
                            catch (OperationCanceledException) when (werr != null) { }
                            finally { full.CompleteAdding(); if (writer.IsAlive) { stop.Cancel(); writer.Join(); } }
                            if (werr != null) throw werr;
                            job.Wait();
                        }
                        if (!Native.SetEof(hd, total)) throw Native.Err(I18n.T("파일 크기 맞추기 실패"), dst);
                        Finish(c, it, hs, hd, tmp);
                        ok = true;
                    }
                    finally
                    {
                        if (!ok) Native.MarkDelete(hd);
                        hd.Dispose();
                    }
                }
                counted = cnt;
                if (total != it.Size) { long diff = it.Size - total; Interlocked.Add(ref job.DoneBytes, diff); Interlocked.Add(ref job.Work, diff); counted = it.Size; if (total < it.Size && Native.Stat(it.Src, out var ns) && (((long)ns.SizeHigh << 32) | ns.SizeLow) > total) throw new IOException(I18n.T("원본을 끝까지 읽지 못함") + " (" + it.Src + ")"); }   // 복사하는 동안 크기가 바뀜
                if (hasher != null) VerifyFile(c, it, tmp, hasher.Final(), bufs[0], chunk, true);
                if (over) KeepAcl(c, dst, tmp);
                try { Place(tmp, dst, over); }
                catch (ExistsException) { string was = dst; dst_ = dst = c.Free(dst); Place(tmp, dst, false); lock (job.Notes) job.Notes.Add(I18n.F("복사하는 동안 같은 이름이 생겨 다른 이름으로 저장: {0}", dst)); }   // 다시 복사하지 않고, 그새 생긴 것도 덮어쓰지 않음
                tmp = null;
                CopyAcl(c, it.Src, dst);
            }
            finally
            {
                foreach (var b in bufs) Native.Free(b);
                if (tmp != null && ok) Native.DeleteFileW(Native.L(tmp));   // 검증 실패 등
                counted = Math.Max(counted, cnt);
            }
        }

        /// <summary>쓴 파일을 무버퍼로 다시 읽어 (캐시가 아니라 디스크에서) 해시 비교</summary>
        static void VerifyFile(Ctx c, FileItem it, string path, ulong want, IntPtr buf, int bufSize, bool big = false)
        {
            var job = c.Job;
            job.Current = I18n.T("검증") + ": " + it.Src;
            var h = Hashes.New(c.S.HashKind);
            bool nb = c.T.NoBuf || big;
            SafeFileHandle f = Native.CreateFileW(Native.L(path), Native.GENERIC_READ, Native.SHARE_READ | Native.SHARE_DELETE, IntPtr.Zero, Native.OPEN_EXISTING, (nb ? Native.FLAG_NO_BUFFERING : 0) | Native.FLAG_SEQUENTIAL, IntPtr.Zero);
            if (f.IsInvalid) throw Native.Err(I18n.T("검증하려고 열지 못함"), path);
            using (f)
            {
                long read = 0;
                while (true)
                {
                    job.Wait();
                    if (!Native.ReadFile(f, (byte*)buf, bufSize, out int r, IntPtr.Zero)) throw Native.Err(I18n.T("검증 중 읽기 실패"), path);
                    if (r == 0) break;
                    h.Update((byte*)buf, r);
                    read += r; Interlocked.Add(ref job.Work, r);
                    if (r < bufSize) break;
                }
                if (read != it.Size) Interlocked.Add(ref job.Work, it.Size - read);
            }
            if (h.Final() != want)
            {
                Native.DeleteFileW(Native.L(path));
                throw new IOException(I18n.F("검증 실패 — 복사본 내용이 원본과 다릅니다 ({0})", Hashes.Name(c.S.HashKind)));
            }
        }

        static void FixDir(Ctx c, string src, string dst, Native.WIN32_FIND_DATA d)
        {
            if (!c.S.Times && !c.S.Attrs) return;
            using (var h = Native.CreateFileW(Native.L(dst), Native.FILE_WRITE_ATTRIBUTES, Native.SHARE_READ | Native.SHARE_WRITE | Native.SHARE_DELETE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FLAG_BACKUP, IntPtr.Zero))
            {
                if (h.IsInvalid) return;
                uint a = d.Attr & 0x2027; a |= Native.A_DIR;
                Native.SetBasic(h, c.S.Times ? d.Created : 0, c.S.Times ? d.Accessed : 0, c.S.Times ? d.Written : 0, c.S.Attrs ? a : 0);
            }
            CopyAcl(c, src, dst);
        }

        // ── 미러: 대상에만 있는 것 지우기 ──
        static void Purge(Ctx c)
        {
            var job = c.Job;
            job.Current = I18n.T("원본에 없는 항목 정리 중");
            var bin = new List<string>(); int kept = 0; foreach (var kv in c.Keep)
            {
                List<Native.WIN32_FIND_DATA> items; if (Native.IsLink(kv.Key)) continue;   // 그 사이 연결로 바뀐 폴더 너머도 치우지 않음
                try { items = Native.List(kv.Key).ToList(); } catch { continue; }
                foreach (var d in items)
                {
                    if (kv.Value.Contains(d.Name) || d.Name.EndsWith(".mapnow~")) continue; job.Wait();
                    string p = kv.Key.TrimEnd('\\') + "\\" + d.Name; if (!c.S.MirrorPurge) { if (Bin.Has(p)) bin.Add(p); else kept++; continue; }
                    try
                    {
                        if ((d.Attr & Native.A_DIR) != 0) DeleteTree(p);
                        else { Native.SetFileAttributesW(Native.L(p), Native.A_NORMAL); if (!Native.DeleteFileW(Native.L(p))) throw Native.Err(null, p); }
                        lock (job.Notes) job.Notes.Add(I18n.F("원본에 없어 지움: {0}", p));
                    }
                    catch (Exception ex) { lock (job.Failed) job.Failed.Add(new FileItem { Src = p, Dst = p, Error = I18n.T("미러 정리 실패") + ": " + ex.Message }); }
                }
            }
            if (bin.Count > 0) { Ops.Recycle(ClipX.Items(bin), job, false); lock (job.Notes) foreach (var p in bin) if (!Native.Exists(p)) job.Notes.Add(I18n.F("원본에 없어 지움: {0}", p)); }
            if (kept > 0) lock (job.Notes) job.Notes.Add(I18n.F("대상에만 있는 {0}개는 그대로 두었습니다 — 휴지통이 없는 곳(네트워크 · USB)입니다. 바로 지우려면 --purge 를 쓰세요.", kept));
        }

        public static void DeleteTree(string dir)
        {
            if (Native.IsLink(dir)) { if (!Native.RemoveDirectoryW(Native.L(dir))) throw Native.Err(null, dir); return; }   // 연결은 연결만: 가리키는 폴더 안은 건드리지 않음
            foreach (var d in Native.List(dir).ToList())
            {
                string p = dir.TrimEnd('\\') + "\\" + d.Name;
                if ((d.Attr & Native.A_DIR) != 0 && !Native.IsLink(d)) DeleteTree(p);
                else
                {
                    Native.SetFileAttributesW(Native.L(p), Native.A_NORMAL);
                    if ((d.Attr & Native.A_DIR) != 0) { if (!Native.RemoveDirectoryW(Native.L(p))) throw Native.Err(null, p); } else if (!Native.DeleteFileW(Native.L(p))) throw Native.Err(null, p);
                }
            }
            Native.SetFileAttributesW(Native.L(dir), Native.A_NORMAL);
            if (!Native.RemoveDirectoryW(Native.L(dir))) throw Native.Err(null, dir);
        }
    }
#endif
}

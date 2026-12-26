// 복사 · 이동 엔진 (리눅스). 작업의 모양(JobSpec · Job …)은 ../src/Engine.cs 와 같음.
//   · 늘 옆에 다 쓴 뒤 이름을 바꿔 넣음: 실패 · 취소 · 전원이 나가도 있던 파일은 그대로, 그새 생긴 파일도 덮지 않음
//   · 이동: 모두 복사하고 디스크까지 적은 뒤(syncfs), 그동안 바뀌지 않은 원본만 지움
//   · 링크는 링크로 (따라가지 않음), 서로 이어진 파일(하드 링크)은 이어진 채로, 비어 있는 자리(sparse)는 빈 채로, 될 때는 복제(reflink)로 순식간에
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace MapNow
{
    public static unsafe class Engine
    {
        public const long BigFile = 8L << 20; public const string Tail = ".mapnow~";

        public sealed class Tuning
        {
            public int Workers, BigSlots, Chunk; public bool Honest; public Mount Src, Dst;
            public static string K(DiskKind k) => I18n.T(k switch { DiskKind.Ssd => "SSD", DiskKind.Hdd => "HDD", DiskKind.Network => "네트워크", DiskKind.Removable => "이동식", _ => "디스크" });
            public override string ToString() => I18n.F("{0} → {1} · 작업자 {2} · 큰 파일 동시 {3} · 버퍼 {4} MB", K(Src.Kind), K(Dst.Kind), Workers, BigSlots, Chunk >> 20);
        }
        public static Tuning Tune(JobSpec s)
        {
            var all = Disks.All(); var a = Disks.Of(s.Sources[0], all); var b = Disks.Of(s.Dest, all); var t = new Tuning { Src = a, Dst = b, Workers = Math.Clamp(Environment.ProcessorCount, 2, 8), BigSlots = 2, Chunk = 2 << 20, Honest = b.Kind is DiskKind.Removable or DiskKind.Network }; bool slow(DiskKind k) => k is DiskKind.Hdd or DiskKind.Removable;
            if (a.Kind == DiskKind.Network || b.Kind == DiskKind.Network) { t.Workers = 6; t.Chunk = 4 << 20; } else if (slow(a.Kind)) { t.Workers = 1; t.BigSlots = 1; t.Chunk = a.Dev == b.Dev ? 32 << 20 : 8 << 20; } else if (slow(b.Kind)) { t.Workers = 2; t.BigSlots = 1; t.Chunk = 8 << 20; }
            if (s.Threads > 0) t.Workers = Math.Min(32, s.Threads); if (s.BufMB > 0) t.Chunk = Math.Clamp(s.BufMB, 1, 256) << 20; return t;
        }

        // ═══════════ 실행 ═══════════
        public static void Run(Job job)
        {
            var s = job.Spec; job.Started = DateTime.Now; job.State = JobState.Running; job.RunClock(true); var smp = new Thread(() => Sample(job)) { IsBackground = true, Name = "speed" }; smp.Start(); using var awake = Awake.Begin();
            try { Execute(job); job.State = job.Canceled ? JobState.Canceled : job.Failed.Count > 0 ? JobState.Failed : JobState.Done; }
            catch (OperationCanceledException) { job.State = JobState.Canceled; }
            catch (Exception ex) { Kit.Log("작업 실패: " + ex); job.Message = I18n.T(Nix.Say(ex)); job.State = job.Canceled ? JobState.Canceled : JobState.Failed; }
            finally
            {
                job.RunClock(false); job.Ended = DateTime.Now; job.Current = null; if (s.Eject && job.State == JobState.Done) try { Disks.Eject(Disks.Of(s.Dest)); job.Notes.Add(I18n.T("USB · SD 카드를 안전하게 꺼냈습니다.")); } catch (Exception ex) { job.Notes.Add(I18n.T("꺼내지 못했습니다") + ": " + I18n.T(Nix.Say(ex))); }
                Kit.Log($"작업 끝 #{job.Id} {job.State}: 파일 {job.DoneFiles}/{job.TotalFiles} · {Kit.Size(job.CopiedBytes)} · {job.Elapsed.TotalSeconds:0.00}초 · 실패 {job.Failed.Count} · {job.Plan}"); job.RaiseFinished();
            }
        }
        static void Throttle(Job job, long bytes)
        {
            int lim = job.Spec.LimitMBps; if (lim <= 0 || bytes <= 0) return; lock (job.TLock) { if (!job.TClock.IsRunning) job.TClock.Start(); job.TBytes += bytes; double w = job.TBytes / (lim * 1048576.0) - job.TClock.Elapsed.TotalSeconds; if (w > 0.002) Thread.Sleep((int)Math.Min(2000, w * 1000)); }
        }
        static void Sample(Job job)
        {
            long last = 0; var sw = Stopwatch.StartNew(); double lt = 0; while (job.State is JobState.Running or JobState.Paused)
            {
                Thread.Sleep(500); double now = sw.Elapsed.TotalSeconds; long b = Interlocked.Read(ref job.CopiedBytes); if (job.State != JobState.Paused) lock (job.Speeds) { job.Speeds.Add((b - last) / Math.Max(0.05, now - lt)); if (job.Speeds.Count > 2400) job.Speeds.RemoveRange(0, 1200); } last = b; lt = now;
            }
        }

        sealed class Ctx
        {
            public Job Job; public JobSpec S; public Tuning T; public BlockingCollection<List<FileItem>> Q; public SemaphoreSlim Big; public bool NoCase; public StringComparer Cmp;
            public readonly List<(string src, string dst, St st, bool made)> Dirs = new(); public readonly List<string> SrcDirs = new(); public Dictionary<string, HashSet<string>> Keep; public readonly object AskLock = new(); public Conflict? AllChoice; public Func<string, bool> Out = n => false;
            /// <summary>이 작업이 이미 쓴 자리 (서로 덮어쓰지 않게). 같은 이름의 원본이 여럿이거나, 대상이 대소문자를 가리지 않을 때</summary>
            public ConcurrentDictionary<string, byte> Taken; public volatile bool Torn;
            /// <summary>다 복사한 원본: 끝에 디스크까지 적은 뒤 지움</summary>
            public readonly ConcurrentQueue<FileItem> Gone = new();
            /// <summary>하드 링크로 이어진 파일들: 처음 것의 복사본 자리</summary>
            public readonly Dictionary<(long, ulong), string> Links = new(); public readonly List<(FileItem it, (long, ulong) id)> Twins = new(); public int NoAttr; /// <summary>목록을 읽지 못한 폴더 (대상 쪽 자리): 권한까지 옮기면 대상도 못 열게 됨</summary>
            public readonly HashSet<string> Unread = new();
            public string Free(string p) { while (true) { var q = Unique(p, Taken); if (Taken == null || Taken.TryAdd(q, 0)) return q; } }
            public void Fail(string src, string dst, string why) { lock (Job.Failed) Job.Failed.Add(new FileItem { Src = src, Dst = dst, Error = why }); } public void Note(string s) { lock (Job.Notes) if (Job.Notes.Count < 2000) Job.Notes.Add(s); }
        }

        /// <summary>대소문자를 가리지 않는 곳인지: 디스크 형식과, 있는 폴더 이름의 대소문자를 바꿔 물어봄</summary>
        static bool Loose(string dir, Mount m) { if (m.NoCase) return true; string n = Path.GetFileName(dir), up = Path.GetDirectoryName(dir), f = n.ToUpperInvariant() != n ? n.ToUpperInvariant() : n.ToLowerInvariant(); return up != null && f != n && Nix.Stat(dir) is { } a && Nix.Stat(Path.Combine(up, f)) is { } b && a.Ino == b.Ino && a.Dev == b.Dev; }
        static bool Same(St a, St b) => a.Ino == b.Ino && a.Dev == b.Dev;
        public static bool SameId(string a, string b) => Nix.Stat(a) is { } x && Nix.Stat(b) is { } y && Same(x, y);
        /// <summary>dir 이 top 이거나 그 안인지: 이름이 아니라 실제 폴더로 (링크 · 겹쳐 연결한 자리도)</summary>
        public static bool Inside(string dir, string top) { if (Nix.Stat(top) is not { IsDir: true } t) return false; for (string p = Disks.Real_(dir); p != null; p = Path.GetDirectoryName(p)) if (Nix.Stat(p, true) is { } s && Same(s, t)) return true; return false; }

        internal static void Execute(Job job)
        {
            var s = job.Spec; if (s.Runner != null) { s.Runner(job); job.ScanDone = true; return; } if (s.Sources.Count == 0) throw new InvalidOperationException(I18n.T("옮길 항목이 없습니다."));
            string dest = s.Dest = Nix.NoSlash(Path.GetFullPath(s.Dest)); if (Nix.Stat(dest, true) is { } ds) { if (!ds.IsDir) throw new IOException(I18n.F("대상이 폴더가 아닙니다: {0}", dest)); } else Directory.CreateDirectory(dest);
            var srcs = new List<string>(); foreach (var raw in s.Sources)
            {
                string p = Nix.NoSlash(Path.GetFullPath(raw)); if (Nix.Stat(p) is not { } st) { job.Failed.Add(new FileItem { Src = p, Error = I18n.T("찾을 수 없음") }); continue; }
                if (p == "/" || st.IsDir && Inside(dest, p)) throw new IOException(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", p));
                string up = Path.GetDirectoryName(p); if (Nix.Stat(up, true) is { } u && Nix.Stat(dest, true) is { } d2 && Same(u, d2)) p = Path.Combine(dest, Path.GetFileName(p));   // 링크로 같은 폴더를 가리킴
                if (!srcs.Contains(p)) srcs.Add(p);
            }
            if (srcs.Count == 0) return; if (s.Op == OpKind.Move) srcs = Tops(srcs);   // 폴더와 그 안의 것을 함께 골랐으면 폴더만
            var dm = Disks.Of(dest); var c = new Ctx { Job = job, S = s, NoCase = Loose(dest, dm) }; c.Cmp = c.NoCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal; if (c.NoCase || srcs.Select(Path.GetFileName).Distinct(c.Cmp).Count() < srcs.Count) c.Taken = new(c.Cmp); if (s.Mirror) { job.Trace.Full = true; c.Keep = new(c.Cmp); }
            if (s.Exclude.Count > 0) c.Out = Not(s.Exclude);

            // ── 같은 디스크 이동: 이름만 바꾸기 ──
            var walk = new List<(string src, bool rename)>(); foreach (var p in srcs)
            {
                if (s.Op != OpKind.Move || Nix.Stat(p) is not { } st || Nix.Stat(dest, true)?.Dev != st.Dev) { walk.Add((p, false)); continue; }
                string to = Path.Combine(dest, Path.GetFileName(p)); if (to == p) { c.Note(I18n.F("이미 그 폴더에 있음: {0}", p)); continue; }
                if (Nix.Stat(to) == null && (s.Exclude.Count == 0 && c.Taken == null || !st.IsDir))
                    try { if (Nix.RenameNew(p, to)) { job.TotalFiles++; job.DoneFiles++; job.Renamed++; job.Trace.Move(p, to); c.Taken?.TryAdd(to, 0); continue; } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (Sys.Code(ex) != 18) { c.Fail(p, to, I18n.T(Nix.Say(ex))); continue; } walk.Add((p, false)); continue; }
                walk.Add((p, true));
            }
            if (walk.Count == 0) { job.ScanDone = true; job.Plan = I18n.T("같은 디스크 — 이름만 바꿈"); return; }

            var t = c.T = Tune(s); t.Dst = dm; bool plain = walk.All(w => w.rename); job.Plan = plain ? I18n.T("같은 디스크 — 이름만 바꿈") : t.ToString(); c.Q = new BlockingCollection<List<FileItem>>(20_000); c.Big = new SemaphoreSlim(t.BigSlots); Exception scanErr = null, fatal = null;
            var scan = new Thread(() =>
            {
                try { foreach (var (p, rn) in walk) Scan(c, p, dest, rn); } catch (OperationCanceledException) { } catch (Exception ex) { scanErr = ex; c.Torn = true; } finally { job.ScanDone = true; c.Q.CompleteAdding(); }
                if (scanErr != null || job.Canceled || plain) return; long need = job.TotalBytes - Interlocked.Read(ref job.DoneBytes), free = Disks.Free(dest); if (free < 0 || need <= free + (16L << 20)) return;
                if (job.Confirm == null || !job.Confirm(job, I18n.F("대상 디스크 공간이 모자랄 수 있습니다. 남은 복사 {0}, 남은 공간 {1}. 계속할까요?", Kit.Size(need), Kit.Size(free)))) { job.Message = I18n.T("공간이 부족해 멈췄습니다."); job.Cancel(); }
            }) { IsBackground = true, Name = "scan" }; scan.Start();
            var ws = new List<Thread>(); for (int i = 0; i < t.Workers; i++)
            {
                var th = new Thread(() => { if (s.Quiet) Nix.LowerThread(); byte* buf = (byte*)NativeMemory.AlignedAlloc((nuint)t.Chunk, 4096); try { foreach (var l in c.Q.GetConsumingEnumerable(job.Cts.Token)) foreach (var it in l) Process(c, it, buf); } catch (OperationCanceledException) { } catch (Exception ex) { fatal = ex; job.Cancel(); } finally { NativeMemory.AlignedFree(buf); } }, 512 * 1024) { IsBackground = true, Name = "copy" + i }; th.Start(); ws.Add(th);
            }
            foreach (var w in ws) w.Join(); scan.Join(); if (!job.Canceled && fatal == null) Twins(c);

            // ── 원본 지우기: 다 적은 뒤에만. 멈췄어도 이미 다 옮긴 것은 마저 옮긴 것으로 ──
            bool wrote = job.CopiedBytes > 0 || !c.Gone.IsEmpty; if (wrote && (t.Honest || !c.Gone.IsEmpty)) { job.Current = I18n.T("디스크에 마저 쓰는 중"); try { Sys.SyncDisk(dest); } catch (Exception ex) { if (!c.Gone.IsEmpty) { c.Fail(dest, dest, I18n.T("디스크에 다 쓰지 못해 원본을 지우지 않았습니다") + ": " + I18n.T(Nix.Say(ex))); c.Gone.Clear(); } else c.Fail(dest, dest, I18n.T(Nix.Say(ex))); } }
            while (c.Gone.TryDequeue(out var g)) DeleteSource(c, g);
            if (fatal != null || scanErr != null || job.Canceled) { for (int i = c.Dirs.Count - 1; i >= 0; i--) FixDir(c, c.Dirs[i]); if (fatal != null) throw fatal; if (scanErr != null) throw scanErr; job.Wait(); }

            job.Current = I18n.T("폴더 정리 중"); if (s.Mirror && s.Op == OpKind.Copy) { if (c.Torn) c.Note(I18n.T("원본을 다 읽지 못해, 대상에만 있는 것을 지우지 않았습니다.")); else Purge(c); }
            for (int i = c.Dirs.Count - 1; i >= 0; i--) FixDir(c, c.Dirs[i]); if (c.NoAttr > 0) c.Note(I18n.F("파일 {0}개의 권한 · 태그 같은 것은 이 디스크에 담을 수 없어 빠졌습니다. 내용은 그대로입니다.", c.NoAttr));
            if (s.Op == OpKind.Move) for (int i = c.SrcDirs.Count - 1; i >= 0; i--) Sys.TryRmdir(c.SrcDirs[i]);   // 빈 폴더만 지워짐
        }
        internal static List<string> Tops(List<string> l) { if (l.Count < 2) return l; var all = new HashSet<string>(l); return l.Where(p => { for (var q = Path.GetDirectoryName(p); q != null; q = Path.GetDirectoryName(q)) if (all.Contains(q)) return false; return true; }).ToList(); }
        internal static Func<string, bool> Not(List<string> ex) { var r = ex.Select(x => new Regex("^" + Regex.Escape(x).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)).ToList(); return n => r.Any(x => x.IsMatch(n)); }

        // ═══════════ 훑기 ═══════════
        static void Scan(Ctx c, string src, string destDir, bool rename)
        {
            var job = c.Job; string dst = Path.Combine(destDir, Path.GetFileName(src)); if (Nix.Stat(src) is not { } st) { c.Fail(src, dst, I18n.T("찾을 수 없음")); return; } if (!st.IsDir) { Add(c, st, src, dst, rename, null); return; }
            if (src == dst) { dst = c.Free(dst); } else if (c.S.Conflict == Conflict.Rename && c.S.Plan == null && !c.S.Mirror && Nix.Stat(dst) is { IsDir: false }) dst = c.Free(dst);
            if (!EnsureDir(c, src, dst, st)) return; var stack = new Stack<(string s, string d)>(); stack.Push((src, dst));
            while (stack.Count > 0)
            {
                job.Wait(); var (sd, dd) = stack.Pop(); HashSet<string> keep = null; if (c.Keep != null && !c.Keep.TryGetValue(dd, out keep)) c.Keep[dd] = keep = new(c.Cmp);
                List<string> names; try { names = Sys.Names(sd); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { c.Torn = true; c.Fail(sd, dd, I18n.T(Nix.Say(ex))); lock (c.Unread) c.Unread.Add(dd); continue; } names.Sort(StringComparer.Ordinal); if (c.S.Op == OpKind.Move) c.SrcDirs.Add(sd);
                var subs = new List<(string, string)>(); var pend = new List<FileItem>(); foreach (var n in names)
                {
                    keep?.Add(n); if (c.Out(n)) continue; string a = sd + "/" + n, b = dd + "/" + n; if (Nix.Stat(a) is not { } x) { if (n.Contains('\uFFFD')) { c.Torn = true; c.Fail(a, b, I18n.T("이름이 UTF-8 이 아니라서 다룰 수 없습니다. 파일 관리자에서 이름을 바꾼 뒤 다시 해 주세요.")); } else c.Note(I18n.F("그 사이 없어짐: {0}", a)); continue; }
                    if (x.IsDir) { if (Inside1(c, x)) { c.Note(I18n.F("대상 폴더 자신이라 건너뜀: {0}", a)); continue; } if (EnsureDir(c, a, b, x)) subs.Add((a, b)); } else Add(c, x, a, b, rename, pend);
                }
                Flush(c, pend); for (int i = subs.Count - 1; i >= 0; i--) stack.Push(subs[i]);
            }
        }
        static bool Inside1(Ctx c, St x) => Nix.Stat(c.S.Dest, true) is { } d && Same(d, x);
        static bool EnsureDir(Ctx c, string src, string dst, St st)
        {
            try
            {
                bool made = Sys.Mkdir(dst, 0x1C0); if (!made && Nix.Stat(dst, true) is not { IsDir: true }) { c.Torn = true; c.Fail(src, dst, I18n.T("같은 이름의 파일이 있어 폴더를 만들 수 없음")); return false; }
                if (!made && c.S.Mirror && Nix.Stat(dst) is { IsLink: true }) { c.Torn = true; c.Fail(src, dst, I18n.T("대상의 같은 이름이 다른 폴더를 가리키는 링크라 건드리지 않았습니다")); return false; }   // 미러가 링크 너머의 것을 치우지 않게
                if (!made && c.Job.Trace.Any && c.NoCase && c.Dirs.Any(d => d.made && c.Cmp.Equals(d.dst, dst) && d.dst != dst)) c.Note(I18n.F("대소문자만 다른 폴더를 하나로 합침: {0}", dst));
                if (made) c.Job.Trace.Dir(src, dst); c.Dirs.Add((src, dst, st, made)); return true;
            }
            catch (IOException ex) { c.Torn = true; c.Fail(src, dst, ex.Message); return false; }
        }
        static void Add(Ctx c, St st, string src, string dst, bool rename, List<FileItem> pend)
        {
            var it = new FileItem { Src = src, Dst = dst, Size = st.IsReg ? st.Size : 0, Attr = st.Mode, Accessed = st.Ans, Written = st.Mns, Rename = rename, St = st }; Interlocked.Increment(ref c.Job.TotalFiles); Interlocked.Add(ref c.Job.TotalBytes, it.Size); if (pend == null || it.Size >= BigFile) { c.Q.Add(new List<FileItem> { it }, c.Job.Cts.Token); return; } pend.Add(it); if (pend.Count >= 32) Flush(c, pend);
        }
        static void Flush(Ctx c, List<FileItem> pend) { if (pend.Count == 0) return; c.Q.Add(new List<FileItem>(pend), c.Job.Cts.Token); pend.Clear(); }

        // ═══════════ 파일 하나 ═══════════
        static readonly HashSet<int> Transient = new() { 11, 100, 101, 102, 103, 104, 110, 112, 113, 116 };
        static void Process(Ctx c, FileItem it, byte* buf, bool twin = false)
        {
            var job = c.Job; job.Wait(); job.Current = it.Src; string dst = it.Dst; bool over = false; if (it.St.Mode is var md && (md & St.Fmt) is not (St.Reg or St.Lnk or 0x1000) && !it.Rename) { Skip(job, it); c.Note(I18n.F("장치 · 소켓은 복사하지 않고 그대로 둠: {0}", it.Src)); return; }
            if (it.Src == dst) { if (c.S.Op == OpKind.Move) { Skip(job, it); return; } dst = c.Free(dst); }
            else if (c.Taken != null && !c.Taken.TryAdd(dst, 0)) dst = c.Free(dst);   // 이 작업이 방금 쓴 자리: 어떤 규칙이든 둘 다 남김
            else if (Nix.Stat(dst) is { } d)
            {
                var ch = Resolve(c, it, dst, d); if (ch == ConflictChoice.Cancel) { job.Cancel(); job.Wait(); }
                if (ch == ConflictChoice.Skip) { Skip(job, it); if (c.S.Op == OpKind.Move && c.S.Plan == null && c.S.Conflict == Conflict.Changed && SameFile(it, d) && !Same(it.St, d) && SameBytes(c, it.Src, dst)) c.Gone.Enqueue(it); return; }   // 이미 옮겨져 있음: 내용까지 같을 때만 원본을 지움
                if (ch == ConflictChoice.Rename) dst = c.Free(dst); else if (Same(it.St, d)) { Skip(job, it); c.Note(I18n.F("원본과 대상이 디스크의 같은 파일이라 그대로 둠: {0}", dst)); return; } else if (d.IsDir) { Bad(c, it, dst, I18n.T("같은 이름의 폴더가 있어 파일을 놓을 수 없음")); return; } else over = true;
            }
            if (c.T.Dst.Fat && it.Size > 0xFFFFFFFFL) { Bad(c, it, dst, I18n.T("FAT32 는 4 GB 넘는 파일을 담을 수 없습니다 — USB · SD 카드를 exFAT 로 포맷하세요.")); return; }
            var id = (it.St.Dev, it.St.Ino); if (!twin && !over && !it.Rename && it.St.IsReg && it.St.Links > 1) lock (c.Links) { if (c.Links.ContainsKey(id)) { c.Twins.Add((it, id)); c.Taken?.TryRemove(dst, out _); return; } c.Links[id] = null; }
            long counted = 0; for (int attempt = 0; ; attempt++)
            {
                string tmp = null; try
                {
                    if (it.Rename)
                    {
                        try { Place(it.Src, dst, over); } catch (IOException ex) when (Sys.Code(ex) == 18) { it.Rename = false; continue; } Interlocked.Add(ref job.DoneBytes, it.Size); Interlocked.Add(ref job.Work, it.Size * (c.S.Verify ? 2 : 1)); Interlocked.Increment(ref job.DoneFiles); Interlocked.Increment(ref job.Renamed); job.Trace.Move(it.Src, dst, over); return;
                    }
                    string t0 = Temp(dst); if (it.St.IsLink) { Sys.Symlink(t0, Sys.LinkText(it.Src)); tmp = t0; if (c.S.Times) Sys.Times(tmp, it.Accessed, it.Written); if (Sys.Root || c.S.Acl) Sys.TryLchown(tmp, it.St.Uid, it.St.Gid); }
                    else if (!it.St.IsReg) { Sys.Fifo(t0, it.St.Mode & 0x1FF); tmp = t0; }
                    else { bool big = it.Size >= BigFile; if (big) c.Big.Wait(job.Cts.Token); try { Copy(c, it, t0, buf, ref counted, ref tmp); } finally { if (big) c.Big.Release(); } }
                    try { Place(tmp, dst, over); } catch (ExistsException) { if (counted < BigFile && it.St.IsReg && c.S.Conflict != Conflict.Rename) { Undo(job, ref counted); throw; } dst = c.Free(dst); Place(tmp, dst, false); c.Note(I18n.F("복사하는 동안 같은 이름이 생겨 다른 이름으로 저장: {0}", dst)); }
                    tmp = null; break;
                }
                catch (OperationCanceledException) { throw; }
                catch (ExistsException) { if (tmp != null) { Sys.TryUnlink(tmp); tmp = null; } c.Taken?.TryRemove(dst, out _); if (it.St.Links > 1) lock (c.Links) if (c.Links.TryGetValue(id, out var v) && v == null) c.Links.Remove(id); Process(c, it, buf, twin); return; }   // 그새 누가 만들었음 → 같은 이름 처리부터 다시
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Undo(job, ref counted); if (attempt < c.S.Retries && Transient.Contains(Sys.Code(ex)) && !job.Canceled) { Thread.Sleep(800 * (attempt + 1)); job.Wait(); continue; }
                    Bad(c, it, dst, I18n.T(Nix.Say(ex))); if (Sys.Code(ex) is 28 or 122 or 30) { job.Message = I18n.T(Nix.Say(ex)); if (it.Size == 0 || Disks.Free(c.S.Dest) < 1 << 20) job.Cancel(); } return;
                }
                finally { if (tmp != null) Sys.TryUnlink(tmp); }
            }
            Interlocked.Increment(ref job.DoneFiles); job.Trace.File(it.Src, dst, over); if (it.St.Links > 1) lock (c.Links) c.Links[id] = dst; it.Dst = dst; if (c.S.Op == OpKind.Move) c.Gone.Enqueue(it);
        }
        static void Bad(Ctx c, FileItem it, string dst, string why) { it.Error = why; it.Dst = dst; lock (c.Job.Failed) c.Job.Failed.Add(it); Interlocked.Add(ref c.Job.DoneBytes, it.Size); Interlocked.Add(ref c.Job.Work, it.Size * (c.S.Verify ? 2 : 1)); }

        /// <summary>하드 링크로 이어진 나머지: 복사본끼리도 잇고, 이을 수 없으면 따로 복사</summary>
        static void Twins(Ctx c)
        {
            if (c.Twins.Count == 0) return; byte* buf = (byte*)NativeMemory.AlignedAlloc((nuint)c.T.Chunk, 4096); try
            {
                foreach (var (it, id) in c.Twins)
                {
                    c.Job.Wait(); bool ok = false; if (c.Links.TryGetValue(id, out var first) && first != null && Nix.Stat(it.Dst) == null && (c.Taken == null || c.Taken.TryAdd(it.Dst, 0))) try { Sys.HardLink(first, it.Dst); ok = true; } catch (IOException) { c.Taken?.TryRemove(it.Dst, out _); }
                    if (!ok) { Process(c, it, buf, true); continue; } Interlocked.Increment(ref c.Job.DoneFiles); Interlocked.Add(ref c.Job.DoneBytes, it.Size); Interlocked.Add(ref c.Job.Work, it.Size * (c.S.Verify ? 2 : 1)); c.Job.Trace.File(it.Src, it.Dst, false); if (c.S.Op == OpKind.Move) c.Gone.Enqueue(it);
                }
            }
            finally { NativeMemory.AlignedFree(buf); }
        }

        /// <summary>마지막 자리에 놓기. over 가 아니면 그 자리에 있는 것을 절대 덮어쓰지 않음</summary>
        static void Place(string from, string to, bool over) { if (over) Nix.Rename(from, to); else if (!Nix.RenameNew(from, to)) throw new ExistsException(); }
        static string Cut(string n, int max) { while (Encoding.UTF8.GetByteCount(n) > max) n = n.Substring(0, n.Length - (n.Length > 1 && char.IsLowSurrogate(n[^1]) ? 2 : 1)); return n; }
        static string Temp(string dst) => Path.Combine(Path.GetDirectoryName(dst), Cut(Path.GetFileName(dst), 200) + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + Tail);
        static void Skip(Job job, FileItem it) { Interlocked.Increment(ref job.SkippedFiles); Interlocked.Increment(ref job.DoneFiles); Interlocked.Add(ref job.DoneBytes, it.Size); Interlocked.Add(ref job.Work, it.Size * (job.Spec.Verify ? 2 : 1)); }
        static void Undo(Job job, ref long n) { if (n == 0) return; Interlocked.Add(ref job.DoneBytes, -n); Interlocked.Add(ref job.CopiedBytes, -n); Interlocked.Add(ref job.Work, -n); n = 0; }
        static void DeleteSource(Ctx c, FileItem it)
        {
            if (Nix.Stat(it.Src) is not { } n) return; if (n.Ino != it.St.Ino || n.Dev != it.St.Dev || n.Size != it.St.Size || n.Mns != it.St.Mns) { c.Fail(it.Src, it.Dst, I18n.T("복사하는 동안 원본이 바뀌어, 원본을 지우지 않고 남겨 두었습니다")); return; }
            try { Sys.Unlink(it.Src); } catch (IOException ex) { c.Fail(it.Src, it.Dst, I18n.T("복사는 했지만 원본을 지우지 못함") + ": " + ex.Message); }
        }
        const long Sec2 = 2_000_000_000;
        static bool SameFile(FileItem it, St d) => (d.Mode & St.Fmt) == (it.St.Mode & St.Fmt) && d.Size == it.St.Size && Math.Abs(d.Mns - it.Written) <= Sec2;
        static bool SameBytes(Ctx c, string a, string b)
        {
            if (Nix.Stat(a) is { IsLink: true }) return Nix.Stat(b) is { IsLink: true } && Sys.LinkText(a) == Sys.LinkText(b); int x = -1, y = -1; const int N = 1 << 20; byte* p = (byte*)NativeMemory.Alloc(N * 2); try { x = Sys.OpenRead(a); y = Sys.OpenRead(b); while (true) { c.Job.Wait(); int n = Sys.Fill(x, p, N), m = Sys.Fill(y, p + N, N); if (n != m || !new ReadOnlySpan<byte>(p, n).SequenceEqual(new ReadOnlySpan<byte>(p + N, m))) return false; if (n < N) return true; } } catch (IOException) { return false; } finally { NativeMemory.Free(p); if (x >= 0) Sys.close(x); if (y >= 0) Sys.close(y); }
        }

        static ConflictChoice Resolve(Ctx c, FileItem it, string dst, St d)
        {
            if (c.S.Plan != null) { if (c.S.Plan.TryGetValue(dst, out var p) && p.Src == it.Src && p.SrcSize == it.St.Size && p.SrcTime == it.Written && p.DstSize == d.Size && p.DstTime == d.Mns) return p.Do; c.Note(I18n.F("본 뒤에 생기거나 바뀌어 둘 다 남김: {0}", dst)); return ConflictChoice.Rename; }
            switch (c.AllChoice ?? c.S.Conflict)
            {
                case Conflict.Overwrite: return ConflictChoice.Overwrite; case Conflict.Skip: return ConflictChoice.Skip; case Conflict.Rename: return ConflictChoice.Rename; case Conflict.Newer: return Newer(it, d); case Conflict.Changed: return SameFile(it, d) ? ConflictChoice.Skip : ConflictChoice.Overwrite;
            }
            lock (c.AskLock)
            {
                if (c.AllChoice != null) return Resolve(c, it, dst, d); if (c.Job.Ask == null) return ConflictChoice.Skip; c.Job.RunClock(false); try
                {
                    var (ch, all) = c.Job.Ask(c.Job, new ConflictInfo { Item = it, Dst = dst, DstSize = d.Size, DstTime = d.Time, SrcTime = it.St.Time }); if (all && ch != ConflictChoice.Cancel) c.AllChoice = ch switch { ConflictChoice.Overwrite => Conflict.Overwrite, ConflictChoice.Skip => Conflict.Skip, ConflictChoice.Rename => Conflict.Rename, _ => Conflict.Newer }; return ch == ConflictChoice.Newer ? Newer(it, d) : ch;
                }
                finally { if (c.Job.State == JobState.Running) c.Job.RunClock(true); }
            }
        }
        static ConflictChoice Newer(FileItem it, St d) => it.Written > d.Mns + Sec2 ? ConflictChoice.Overwrite : ConflictChoice.Skip;

        /// <summary>"이름 (2).확장자" 처럼 없는 이름</summary>
        public static string Unique(string path) => Unique(path, null);
        static string Unique(string path, ConcurrentDictionary<string, byte> taken)
        {
            string dir = Path.GetDirectoryName(path), n = Path.GetFileName(path); int dot = n.LastIndexOf('.'); if (dot <= 0 || Nix.Stat(path) is { IsDir: true }) dot = n.Length; string name = n.Substring(0, dot), ext = n.Substring(dot);
            for (int i = 2; ; i++) { string t = " (" + i + ")" + ext, p = Path.Combine(dir, Cut(name, Math.Max(1, 255 - Encoding.UTF8.GetByteCount(t))) + t); if (Nix.Stat(p) == null && (taken == null || !taken.ContainsKey(p))) return p; }
        }

        // ── 내용 ──
        static void Copy(Ctx c, FileItem it, string path, byte* buf, ref long counted, ref string made)
        {
            var job = c.Job; int N = c.T.Chunk; IHasher h = c.S.Verify ? Hashes.New(c.S.HashKind) : null; bool after = false; int a = Sys.OpenRead(it.Src), b = -1; try
            {
                b = Sys.Create(path); made = path; long total = 0; void Count(long n, ref long cnt) { cnt += n; Interlocked.Add(ref job.DoneBytes, n); Interlocked.Add(ref job.CopiedBytes, n); Interlocked.Add(ref job.Work, n); Throttle(job, n); }
                bool sparse = it.Size > 1 << 20 && it.St.Blocks * 512 < it.Size - (1 << 20);
                if (it.Size > 0 && Sys.Clone(b, a)) { total = it.Size; after = h != null; Count(it.Size, ref counted); }
                else if (sparse)
                {
                    after = h != null; long at = 0; while (true) { long data = Sys.lseek(a, at, 3); if (data < 0) break; long hole = Sys.lseek(a, data, 4); if (hole < 0) hole = it.Size; Count(data - at, ref counted); Sys.lseek(a, data, 0); Sys.lseek(b, data, 0); while (data < hole) { job.Wait(); int n = Sys.Read(a, buf, (int)Math.Min(N, hole - data)); if (n == 0) break; Sys.Write(b, buf, n); if (c.T.Honest) Sys.Push(b, data, n); data += n; Count(n, ref counted); } at = Math.Max(data, hole); if (at >= it.Size) break; }
                    total = it.Size; Sys.Truncate(b, total);
                }
                else
                {
                    if (it.Size >= BigFile) Sys.Reserve(b, it.Size); while (true) { job.Wait(); int n = Sys.Fill(a, buf, N); if (n > 0) { h?.Update(buf, n); Sys.Write(b, buf, n); if (c.T.Honest && it.Size >= BigFile) Sys.Push(b, total, n); total += n; Count(n, ref counted); } if (n < N) break; }
                    if (it.Size >= BigFile && total < it.Size) Sys.Truncate(b, total);
                }
                if (total < it.Size && Nix.Stat(it.Src) is { } now && now.Size > total) throw new IOException(I18n.T("원본을 끝까지 읽지 못함")); if (counted != it.Size) { long df = it.Size - counted; Interlocked.Add(ref job.DoneBytes, df); Interlocked.Add(ref job.CopiedBytes, df); Interlocked.Add(ref job.Work, df); counted = it.Size; }
                if (h != null) { ulong want = after ? Hash(c, a, buf, N) : h.Final(); Sys.Settle(b); job.Current = I18n.T("검증") + ": " + it.Src; if (Hash(c, b, buf, N) != want) throw new IOException(I18n.F("검증 실패 — 복사본 내용이 원본과 다릅니다 ({0})", Hashes.Name(c.S.HashKind))); Interlocked.Add(ref job.Work, it.Size); }
                bool mine = it.St.Uid == Sys.Uid; if (Sys.Root || c.S.Acl) { if (Sys.Chown(b, it.St.Uid, it.St.Gid)) mine = true; else if (!Sys.Chown(b, uint.MaxValue, it.St.Gid)) Interlocked.Increment(ref c.NoAttr); }
                bool full = Sys.Chmod(b, c.S.Attrs ? mine ? it.St.Mode : it.St.Mode & 0x1FF : 0x1B6 & ~Nix.Umask);
                if (c.S.Streams && !Sys.Xattrs(it.Src, path, c.S.Attrs)) full = false; if (!full) Interlocked.Increment(ref c.NoAttr);
            }
            finally { Sys.close(a); if (b >= 0 && Sys.close(b) != 0 && made != null) { int e = Marshal.GetLastPInvokeError(); if (e is 5 or 28 or 122) throw Sys.Err("쓰기 실패", e); } }
            if (c.S.Times) Sys.Times(path, it.Accessed, it.Written);
        }
        static ulong Hash(Ctx c, int f, byte* buf, int n) { Sys.lseek(f, 0, 0); var h = Hashes.New(c.S.HashKind); while (true) { c.Job.Wait(); int r = Sys.Fill(f, buf, n); if (r > 0) h.Update(buf, r); if (r < n) return h.Final(); } }

        static void FixDir(Ctx c, (string src, string dst, St st, bool made) d)
        {
            if (!d.made && !c.S.Mirror) return; if (c.Unread.Contains(d.dst)) { if (d.made) Sys.TryChmod(d.dst, 0x1FF & ~Nix.Umask); return; } bool mine = d.st.Uid == Sys.Uid; if (Sys.Root || c.S.Acl) mine |= Sys.TryLchown(d.dst, d.st.Uid, d.st.Gid); Sys.TryChmod(d.dst, c.S.Attrs ? mine ? d.st.Mode : d.st.Mode & 0x3FF : 0x1FF & ~Nix.Umask); if (c.S.Streams) Sys.Xattrs(d.src, d.dst, c.S.Attrs); if (c.S.Times) Sys.Times(d.dst, d.st.Ans, d.st.Mns);
        }

        // ── 미러: 대상에만 있는 것 지우기 ──
        static void Purge(Ctx c)
        {
            var job = c.Job; job.Current = I18n.T("원본에 없는 항목 정리 중"); var bin = new List<string>(); int kept = 0; foreach (var kv in c.Keep)
            {
                List<string> names; try { names = Sys.Names(kv.Key); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } foreach (var n in names)
                {
                    if (kv.Value.Contains(n) || n.EndsWith(Tail)) continue; job.Wait(); string p = kv.Key + "/" + n; if (!c.S.MirrorPurge) { if (Bin.Cannot(p) == null) bin.Add(p); else kept++; continue; }
                    try { DeleteTree(p); c.Note(I18n.F("원본에 없어 지움: {0}", p)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { c.Fail(p, p, I18n.T("미러 정리 실패") + ": " + I18n.T(Nix.Say(ex))); }
                }
            }
            var sent = new List<(string from, string to)>(); foreach (var e in Bin.Recycle(bin, sent)) c.Fail(e, e, I18n.T("미러 정리 실패")); foreach (var x in sent) c.Note(I18n.F("원본에 없어 휴지통으로: {0}", x.from)); if (kept > 0) c.Note(I18n.F("대상에만 있는 {0}개는 그대로 두었습니다 — 휴지통이 없는 곳입니다. 바로 지우려면 --purge 를 쓰세요.", kept));
        }

        /// <summary>완전히 지움. 링크는 링크만, 안에 다른 디스크가 연결되어 있으면 거기서 멈춤</summary>
        public static void DeleteTree(string path, CancellationToken ct = default, Action<string> step = null) { if (Nix.Stat(path) is not { } s) throw new FileNotFoundException(I18n.F("찾을 수 없음: {0}", path)); Del(path, s, s.IsDir && Nix.Stat(Path.GetDirectoryName(path) ?? "/", true)?.Dev != s.Dev ? -1 : s.Dev, ct, step); }
        static void Del(string p, St s, long dev, CancellationToken ct, Action<string> step)
        {
            ct.ThrowIfCancellationRequested(); if (!s.IsDir) { Sys.Unlink(p); step?.Invoke(p); return; } if (s.Dev != dev) throw new IOException(I18n.F("디스크가 연결된 폴더라 지우지 않았습니다: {0}", p));
            List<string> l; try { l = Sys.Names(p); } catch (UnauthorizedAccessException) when (s.Uid == Sys.Uid && Sys.TryChmod(p, s.Mode | 0x1C0)) { l = Sys.Names(p); } if (l.Count > 0 && (s.Mode & 0x80) == 0 && s.Uid == Sys.Uid) Sys.TryChmod(p, s.Mode | 0x1C0);
            foreach (var n in l) { string q = p + "/" + n; if (Nix.Stat(q) is { } x) Del(q, x, dev, ct, step); } Sys.Rmdir(p); step?.Invoke(p);
        }
    }

    /// <summary>작업하는 동안 잠들지 않게: systemd-inhibit 가 있으면. 앱이 죽으면 파이프가 닫혀 저절로 풀림</summary>
    static class Awake
    {
        static int _n; static System.Diagnostics.Process _p; static readonly object K = new();
        sealed class Scope : IDisposable { bool _on = true; public void Dispose() { lock (K) { if (!_on) return; _on = false; if (--_n == 0 && _p != null) { try { _p.StandardInput.Close(); } catch (Exception) { } _p.Dispose(); _p = null; } } } }
        public static IDisposable Begin()
        {
            lock (K) if (_n++ == 0 && Directory.Exists("/run/systemd/system") && Kit.Which("systemd-inhibit") is { } x) try { var i = Kit.Psi(x, new[] { "--what=sleep", "--who=SwiftHaul", "--why=Copying files", "--mode=block", "cat" }); i.RedirectStandardInput = true; i.RedirectStandardOutput = true; i.RedirectStandardError = true; i.UseShellExecute = false; _p = System.Diagnostics.Process.Start(i); } catch (Exception ex) { Kit.Log("잠들지 않게 하지 못함: " + ex.Message); }
            return new Scope();
        }
    }
}

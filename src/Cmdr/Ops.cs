// 파일 관리자의 일: 어디서 어디로든 복사 · 이동, 지우기, 새 폴더, 이름 바꾸기, 압축 · 풀기 — 오래 걸리는 것은 모두 MapNow 대기열로
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace MapNow
{
    /// <summary>'기록' 선반에 보일 한 줄</summary>
    public static class OpLog
    {
        public sealed class Line { public DateTime Time; public string Text; public bool Error; }
        static readonly List<Line> _l = new List<Line>();
        public static event Action Changed;
        public static void Add(string text, bool error = false) { lock (_l) { _l.Add(new Line { Time = DateTime.Now, Text = text, Error = error }); if (_l.Count > 2000) _l.RemoveRange(0, 500); } Changed?.Invoke(); }
        public static List<Line> All() { lock (_l) return _l.ToList(); }
        public static void Clear() { lock (_l) _l.Clear(); Changed?.Invoke(); }
    }

    public static class Ops
    {
        /// <summary>일이 끝나 다시 읽어야 할 위치들</summary>
        public static event Action<IEnumerable<string>> Touched;
        public static void Touch(params string[] locs) => Touched?.Invoke(locs.Where(x => x != null));

        /// <summary>대기열에 넣을 곳 (화면이 정함: 묻기 · 끝났을 때 알림 연결)</summary>
        public static Func<JobSpec, Job> Queue = s => Jobs.Add(s);

        static Job Start(JobSpec s, params string[] touch)
        {
            var j = Queue(s);
            j.Finished += x =>
            {
                OpLog.Add(x.Name + " — " + (x.State == JobState.Done ? MainForm.Summary(x) : x.State == JobState.Canceled ? I18n.T("취소했습니다") : I18n.T("실패 있음") + " " + (x.Message ?? x.Failed.FirstOrDefault()?.Error)), x.State == JobState.Failed);
                Touch(touch);
            };
            if (j.State == JobState.Done || j.State == JobState.Failed) Touch(touch);   // 벌써 끝났으면
            return j;
        }

        public static JobSpec Custom(string title, IEnumerable<string> src, string dest, Action<Job> run) =>
            new JobSpec { Title = title, Sources = src.ToList(), Dest = dest, Runner = run, Conflict = Prefs.Conflict };

        public static Job Run(string title, IEnumerable<string> src, string dest, Action<Job> run, params string[] touch) => Start(Custom(title, src, dest, run), touch);

        static string Names(IList<VItem> it) => it.Count == 1 ? it[0].Name : I18n.F("{0}개 항목", it.Count);

        // ═══════════ 복사 · 이동 ═══════════
        public static Job Transfer(IList<VItem> items, string from, string to, bool move, JobSpec baseSpec = null)
        {
            if (items.Count == 0) return null;
            var kinds = items.Select(i => Vfs.KindOf(i.Path)).Distinct().ToList();
            var dk = Vfs.KindOf(to);
            bool localOnly = kinds.All(k => k == Place.Local), hasDev = kinds.Contains(Place.Device);
            if (dk == Place.Bin) return Delete(items, from, false); if (kinds.Contains(Place.Bin)) return Unbin(items, to);
            if (dk != Place.Local && dk != Place.Home && dk != Place.Set || kinds.Any(k => k != Place.Local)) { var two = items.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1); if (two != null) throw new IOException(I18n.F("이름이 같은 것이 둘 이상이라 서로 덮어쓰게 됩니다: {0}\n따로따로 보내 주세요.", two.Key)); }
            if (dk == Place.Home || dk == Place.Recent || dk == Place.Lib) throw new IOException(I18n.T("여기에는 복사할 수 없습니다. 드라이브나 폴더를 여세요."));
            if (dk == Place.Set) { Sets.Add(to.Substring(4), items.Select(i => i.Path)); Touch(to); return null; }
            if (dk == Place.Registry || kinds.Contains(Place.Registry))
            {
                if (dk != Place.Registry || kinds.Any(k => k != Place.Registry)) throw new IOException(I18n.T("레지스트리는 레지스트리 안에서만 복사할 수 있습니다. 파일로 저장하려면 '레지스트리 내보내기' 를 쓰세요."));
                foreach (var i in items) { Reg.Copy(i, to, i.Dir ? i.Name : ((string, Microsoft.Win32.RegistryValueKind))i.Tag is var t ? t.Item1 : i.Name); if (move) Reg.Delete(i); }
                Touch(to, from); return null;
            }
            if ((dk == Place.Local && kinds.All(k => k == Place.Local || k == Place.Device)) || (dk == Place.Device && localOnly))
            {
                var s = Prefs.Spec(move ? OpKind.Move : OpKind.Copy, items.Select(i => i.Path), to);
                if (baseSpec != null) { s.Conflict = baseSpec.Conflict; s.Verify = baseSpec.Verify; s.Exclude = baseSpec.Exclude; }
                return Start(s, to, move ? from : null);
            }
            var c = Custom((move ? I18n.T("이동") : I18n.T("복사")) + " · " + Names(items) + " → " + to, items.Select(i => i.Path), to, null);
            if (baseSpec != null) c.Conflict = baseSpec.Conflict;
            if (move) c.Op = OpKind.Move;
            c.Runner = job =>
            {
                var ct = job.Cts.Token; var mine = move ? items.Where(i => Vfs.KindOf(i.Path) == Place.Local).ToList() : new List<VItem>(); var snap = mine.Count > 0 ? Snap.Of(mine.Select(i => i.Path)) : null;
                if (dk == Place.Local) ToLocal(items, to, job, ct);
                else
                {
                    // 서버 · 압축 파일로: PC 에 없는 것은 먼저 임시 폴더로 가져온 뒤
                    string temp = null; IList<VItem> src = items;
                    try
                    {
                        if (!localOnly)
                        {
                            temp = Path.Combine(Vfs.TempRoot, "stage-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(temp);
                            job.Plan = I18n.T("PC 를 거쳐 두 단계로");
                            ToLocal(items, temp, job, ct);
                            src = Vfs.List(temp, ct);
                            Interlocked.Exchange(ref job.DoneBytes, 0); Interlocked.Exchange(ref job.Work, 0); job.TotalBytes = 0; job.TotalFiles = 0; job.DoneFiles = 0;
                        }
                        if (dk == Place.Net) Upload(src, to, job, ct);
                        else if (dk == Place.Archive) IntoZip(src, to, job, ct);
                        else SubJob(job, new JobSpec { Sources = src.Select(x => x.Path).ToList(), Dest = to, Conflict = job.Spec.Conflict });
                    }
                    finally { if (temp != null) try { Directory.Delete(temp, true); } catch { } }
                }
                ct.ThrowIfCancellationRequested();
                if (move && job.Failed.Count == 0 && job.SkippedFiles == 0) { snap?.Remove(job); var far = items.Except(mine).ToList(); if (far.Count > 0) DeleteNow(far, job, false); }
                else if (move && job.SkippedFiles > 0) job.Notes.Add(I18n.T("건너뛴 항목이 있어 원본을 지우지 않았습니다."));
            };
            return Start(c, to, move ? from : null);
        }

        /// <summary>휴지통에서 꺼내기: to 가 없으면 원래 자리로</summary>
        public static Job Unbin(IList<VItem> items, string to)
        {
            var back = new List<string>(); var c = Custom(I18n.T("되살리기") + " · " + Names(items), items.Select(i => i.Name), "bin:", null); c.Runner = job => { job.TotalFiles = items.Count; job.ScanDone = true; foreach (var i in items) { job.Wait(); var e = (Bin.Entry)i.Tag; if (to != null) e = new Bin.Entry { Info = e.Info, Data = e.Data, Size = e.Size, Deleted = e.Deleted, Orig = Path.Combine(to, e.Name) }; var er = Bin.Restore(e, to != null || job.Spec.Conflict == Conflict.Rename); if (er != null) lock (job.Failed) job.Failed.Add(new FileItem { Src = i.Name, Error = er }); else job.DoneFiles++; } };
            return Start(c, items.Select(i => to ?? i.Extra).Concat(new[] { "bin:" }).Distinct().ToArray());
        }

        /// <summary>다른 작업 안에서 MapNow 엔진을 부름 (진행률은 바깥 작업으로)</summary>
        static void SubJob(Job outer, JobSpec s)
        {
            var j = new Job(s) { Ask = outer?.Ask, Confirm = outer?.Confirm, State = JobState.Running };
            using (outer?.Cts.Token.Register(j.Cancel))
            {
                var run = Task.Run(() => Engine.Execute(j));
                long last = 0; long skipped = outer?.SkippedFiles ?? 0;   // 앞에서 건너뛴 것을 잊으면 옮기기에서 건너뛴 원본까지 지움
                while (!run.Wait(200)) Copy();
                Copy();
                void Copy() { if (outer == null) return; outer.TotalBytes = j.TotalBytes; outer.TotalFiles = j.TotalFiles; outer.DoneFiles = j.DoneFiles; outer.DoneBytes = j.DoneBytes; outer.Work = j.Work; Interlocked.Add(ref outer.CopiedBytes, j.CopiedBytes - last); last = j.CopiedBytes; outer.Current = j.Current; outer.SkippedFiles = skipped + j.SkippedFiles; }
                if (outer != null) lock (outer.Notes) outer.Notes.AddRange(j.Notes); if (outer != null) lock (outer.Failed) outer.Failed.AddRange(j.Failed);
                else if (j.Failed.Count > 0) throw new IOException(j.Failed[0].Error);
            }
        }

        enum Act { Write, Skip, Rename }
        /// <summary>같은 이름 처리 (작업의 규칙, 묻기면 한 번에 하나씩)</summary>
        static Act Decide(Job job, string src, string dst, long ss, DateTime st, long ds, DateTime dt)
        {
            if (job == null) return Act.Write;
            lock (job.TLock)
            {
                var m = job.Spec.Conflict;
                if (m == Conflict.Ask)
                {
                    if (job.Ask == null) return Act.Skip;
                    var (ch, all) = job.Ask(job, new ConflictInfo { Item = new FileItem { Src = src, Size = ss, Written = st > DateTime.MinValue.AddYears(1700) ? st.ToFileTime() : 0 }, Dst = dst, DstSize = ds, SrcTime = st, DstTime = dt > DateTime.MinValue.AddYears(1700) ? dt : new DateTime(1980, 1, 1) });
                    if (ch == ConflictChoice.Cancel) { job.Cancel(); throw new OperationCanceledException(); }
                    m = ch == ConflictChoice.Overwrite ? Conflict.Overwrite : ch == ConflictChoice.Rename ? Conflict.Rename : ch == ConflictChoice.Newer ? Conflict.Newer : Conflict.Skip;
                    if (all) job.Spec.Conflict = m;
                }
                switch (m)
                {
                    case Conflict.Overwrite: return Act.Write;
                    case Conflict.Rename: return Act.Rename;
                    case Conflict.Newer: return st > dt.AddSeconds(2) ? Act.Write : Act.Skip;
                    case Conflict.Changed: return ss == ds && Math.Abs((st - dt).TotalSeconds) <= 2 ? Act.Skip : Act.Write;
                    default: return Act.Skip;
                }
            }
        }
        static void Skipped(Job j, long n) { if (j == null) return; Interlocked.Increment(ref j.SkippedFiles); Interlocked.Increment(ref j.DoneFiles); Interlocked.Add(ref j.DoneBytes, n); Interlocked.Add(ref j.Work, n); }
        static void Moved(Job j, long n) { if (j == null || n == 0) return; Interlocked.Add(ref j.DoneBytes, n); Interlocked.Add(ref j.CopiedBytes, n); Interlocked.Add(ref j.Work, n); Engine.Throttle(j, n); if (j.Paused) j.Wait(); }
        internal static void Fail(Job j, string src, Exception ex) { if (j == null) throw new IOException(ex.Message, ex); lock (j.Failed) j.Failed.Add(new FileItem { Src = src, Error = ex.Message }); }

        /// <summary>어디에 있든 PC 폴더로 (압축 파일 안 · 서버 · 기기 · 로컬)</summary>
        public static void ToLocal(IList<VItem> items, string dest, Job job, CancellationToken ct)
        {
            Directory.CreateDirectory(dest);
            foreach (var g in items.GroupBy(i => Vfs.KindOf(i.Path)))
                switch (g.Key)
                {
                    case Place.Local: case Place.Device: SubJob(job, new JobSpec { Sources = g.Select(x => x.Path).ToList(), Dest = dest, Conflict = job?.Spec.Conflict ?? Conflict.Overwrite }); break;
                    case Place.Archive: foreach (var a in g.GroupBy(x => Vfs.ArcFile(x.Path), StringComparer.OrdinalIgnoreCase)) FromArc(a.Key, a.ToList(), dest, job, ct); break;
                    case Place.Net: foreach (var a in g.GroupBy(x => Vfs.NetSite(x.Path), StringComparer.OrdinalIgnoreCase)) Download(a.Key, a.ToList(), dest, job, ct); break;
                    default: throw new IOException(I18n.T("이 항목은 파일로 가져올 수 없습니다."));
                }
        }

        static ZipNow.Prog ZProg(Job job)
        {
            long last = 0; object lk = new object();
            return (d, t, cur) => { if (job == null) return; job.Wait(); lock (lk) { job.TotalBytes = Math.Max(t, d); job.DoneBytes = job.Work = d; if (d > last) { Interlocked.Add(ref job.CopiedBytes, d - last); last = d; } } job.Current = cur; job.ScanDone = true; };
        }

        static void FromArc(string file, List<VItem> items, string dest, Job job, CancellationToken ct)
        {
            var arc = Vfs.OpenArc(file);
            if (arc.Encrypted && !Vfs.ArcPass.ContainsKey(file)) throw new IOException(I18n.T("암호가 걸린 압축 파일입니다. '압축 풀기' 로 암호를 넣어 주세요."));
            if (job != null) { job.Plan = I18n.T("압축 풀기 · 모든 코어"); job.TotalFiles = items.Count; }
            // 고른 항목만 임시 폴더에 풀고 (안쪽 폴더 구조 그대로) 고른 자리로 옮김
            string tmp = Path.Combine(dest, ".mapnow-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp); File.SetAttributes(tmp, FileAttributes.Hidden | FileAttributes.Directory);
            try
            {
                var names = items.Select(i => Vfs.ArcInner(i.Path)).ToList();
                var r = ZipNow.Archive.Extract(arc, tmp, names, ZipNow.Conflict.Overwrite, ZProg(job), ct);
                foreach (var e in r.Errors) Fail(job, file, new IOException(e));
                if (job != null) { job.TotalFiles = r.Files; }
                foreach (var i in items)
                {
                    string s = Path.Combine(tmp, Vfs.ArcInner(i.Path).Replace('/', '\\'));
                    if (Native.Exists(s)) Merge(s, Path.Combine(dest, i.Name), job, file + " › " + Vfs.ArcInner(i.Path)); else Fail(job, file + " › " + Vfs.ArcInner(i.Path), new IOException(I18n.T("압축 파일에서 꺼내지 못했습니다")));   // 없는 것을 옮긴 셈 치고 원본에서 지우지 않게
                }
            }
            finally { try { Engine.DeleteTree(tmp); } catch { } }
        }

        /// <summary>같은 디스크 안에서 옮겨 합치기 (이름 바꾸기만)</summary>
        static void Merge(string src, string dst, Job job, string label)
        {
            if (Native.IsDir(src))
            {
                if (!Native.Exists(dst)) { if (!Native.MoveFileExW(Native.L(src), Native.L(dst), 0)) throw Native.Err(null, dst); Count(dst); return; }
                foreach (var d in Native.List(src).ToList()) Merge(src + "\\" + d.Name, dst + "\\" + d.Name, job, label + "/" + d.Name);
                return;
            }
            bool over = false; if (Native.Stat(dst, out var dd))
            {
                Native.Stat(src, out var sd);
                long ss = ((long)sd.SizeHigh << 32) | sd.SizeLow, ds = ((long)dd.SizeHigh << 32) | dd.SizeLow;
                var a = Decide(job, label, dst, ss, Vfs.Ft(sd.Written), ds, Vfs.Ft(dd.Written));
                if (a == Act.Skip) { if (job != null) { Interlocked.Increment(ref job.SkippedFiles); Interlocked.Increment(ref job.DoneFiles); } return; }
                if (a == Act.Rename) dst = Engine.Unique(dst); else { over = true; Native.SetFileAttributesW(Native.L(dst), Native.A_NORMAL); }
            }
            if (!Native.MoveFileExW(Native.L(src), Native.L(dst), over ? Native.MOVEFILE_REPLACE_EXISTING : 0)) Fail(job, label, Native.Err(null, dst));
            else if (job != null) Interlocked.Increment(ref job.DoneFiles);
            void Count(string d) { if (job != null) try { Interlocked.Add(ref job.DoneFiles, Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Count()); } catch { } }
        }

        static void IntoZip(IList<VItem> src, string to, Job job, CancellationToken ct)
        {
            string zip = Vfs.ArcFile(to), inner = Vfs.ArcInner(to);
            if (!zip.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new IOException(I18n.T("ZIP 만 안에 바로 넣을 수 있습니다. 다른 형식은 '압축하기' 로 새로 만드세요."));
            job.Plan = "ZIP"; var names = new HashSet<string>(src.Select(x => x.Name), StringComparer.OrdinalIgnoreCase); string pre = inner.Length > 0 ? inner.TrimEnd('/') + "/" : "";
            // 압축 파일 안에 같은 이름이 있으면 묻고 (작업의 규칙이 '덮어쓰기' 면 그대로) 바꿈
            if (job.Spec.Conflict != Conflict.Overwrite && File.Exists(zip))
            {
                var had = new HashSet<string>(ZipNow.Zip.List(zip).Where(e => !e.IsDir).Select(e => e.Name.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase); int same = 0; void Look(string p, string n) { if (!Native.IsDir(p)) { if (had.Contains(n)) same++; return; } if (!Native.IsLink(p)) foreach (var d in Native.List(p).ToList()) Look(p.TrimEnd('\\') + "\\" + d.Name, n + "/" + d.Name); } if (had.Count > 0) foreach (var x in src) Look(x.Path, pre + x.Name);
                if (same > 0 && (job.Confirm == null || !job.Confirm(job, I18n.F("압축 파일 안에 같은 이름의 파일이 {0}개 있습니다. 새 것으로 바꿀까요?", same)))) { job.Cancel(); throw new OperationCanceledException(); }
            }
            var r = ZipNow.Zip.Update(zip, src.Select(x => x.Path).ToList(), inner, null, ZipNow.Level.Normal, ZProg(job), ct);
            job.TotalFiles = job.DoneFiles = r.Files;
            foreach (var e in r.Errors) Fail(job, zip, new IOException(e)); lock (job.Notes) job.Notes.AddRange(r.Notes);
        }

        // ── 서버 ──
        sealed class NFile { public string Remote, Local; public long Size; public DateTime Time; }

        static void Pool(Job job, string site, List<NFile> files, Action<ClientNow.IRemote, NFile> one, CancellationToken ct)
        {
            var st = ClientNow.Sites.Find(site); int n = Math.Max(1, Math.Min(files.Count, Math.Min(8, st?.Parallel ?? 4)));
            if (job != null) job.Plan = I18n.F("{0} · 연결 {1}개 동시", ClientNow.Site.ProtoLabel(st?.Proto ?? ""), n);
            int next = -1;
            var ts = Enumerable.Range(0, n).Select(k => Task.Factory.StartNew(() =>
            {
                ClientNow.IRemote c = null;
                try
                {
                    int i;
                    while ((i = Interlocked.Increment(ref next)) < files.Count)
                    {
                        ct.ThrowIfCancellationRequested(); job?.Wait();
                        var f = files[i]; if (job != null) job.Current = f.Remote;
                        for (int a = 0; ; a++)
                        {
                            long before = 0;
                            try { if (c == null || !c.Alive) { c?.Dispose(); c = Net.Extra(site); } one(c, f); if (job != null) Interlocked.Increment(ref job.DoneFiles); break; }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex) { _ = before; if (a < 2 && (c == null || !c.Alive)) { Thread.Sleep(700 * (a + 1)); continue; } Fail(job, f.Remote, new IOException(ClientNow.Remotes.Friendly(ex), ex)); break; }
                        }
                    }
                }
                finally { try { c?.Dispose(); } catch { } }
            }, TaskCreationOptions.LongRunning)).ToArray();
            try { Task.WaitAll(ts); } catch (AggregateException ae) { throw ae.Flatten().InnerExceptions.OfType<OperationCanceledException>().FirstOrDefault() as Exception ?? ae.GetBaseException(); }
        }

        static void Download(string site, List<VItem> items, string dest, Job job, CancellationToken ct)
        {
            var files = new List<NFile>();
            void Walk(string rp, string lp, bool dir, long size, DateTime t)
            {
                ct.ThrowIfCancellationRequested();
                if (!dir) { files.Add(new NFile { Remote = rp, Local = lp, Size = size, Time = t }); if (job != null) { job.TotalFiles++; job.TotalBytes += Math.Max(0, size); } return; }
                Directory.CreateDirectory(lp);
                foreach (var c in Net.With(site, r => r.List(rp))) Walk(ClientNow.RPath.Join(rp, c.Name), ZipNow.Zip.SafeJoin(lp, c.Name), c.IsDir, c.Size, c.MTime == DateTime.MinValue ? default(DateTime) : c.MTime.ToLocalTime());
            }
            foreach (var i in items) Walk(Vfs.NetPath(i.Path), Path.Combine(dest, i.Name), i.Dir, i.Size, i.Time);
            if (job != null) job.ScanDone = true;
            Pool(job, site, files, (c, f) =>
            {
                string local = f.Local;
                if (File.Exists(local))
                {
                    var fi = new FileInfo(local); var a = Decide(job, f.Remote, local, f.Size, f.Time, fi.Length, fi.LastWriteTime);
                    if (a == Act.Skip) { if (job != null) { Interlocked.Increment(ref job.SkippedFiles); Interlocked.Add(ref job.DoneBytes, f.Size); Interlocked.Add(ref job.Work, f.Size); } return; }
                    if (a == Act.Rename) local = Engine.Unique(local);
                }
                string part = local + ".mapnow~"; long got = 0;
                try
                {
                    using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 18)) c.Download(f.Remote, fs, 0, n => { got += n; Moved(job, n); }, ct);
                    if (f.Time > new DateTime(1980, 1, 1)) File.SetLastWriteTime(part, f.Time);
                    if (File.Exists(local)) File.SetAttributes(local, FileAttributes.Normal);
                    if (!Native.MoveFileExW(Native.L(part), Native.L(local), Native.MOVEFILE_REPLACE_EXISTING)) throw Native.Err(null, local);
                }
                catch { Moved(job, -got); if (job != null) Interlocked.Add(ref job.CopiedBytes, 0); try { File.Delete(part); } catch { } throw; }
            }, ct);
        }

        static void Upload(IList<VItem> src, string to, Job job, CancellationToken ct)
        {
            string site = Vfs.NetSite(to), root = Vfs.NetPath(to);
            var files = new List<NFile>(); var have = new Dictionary<string, ClientNow.RItem>();
            void Known(string dir) { foreach (var c in Net.With(site, r => r.List(dir))) have[ClientNow.RPath.Join(dir, c.Name)] = c; }
            Known(root);
            void Walk(string lp, string rp)
            {
                ct.ThrowIfCancellationRequested();
                if (Native.IsDir(lp))
                {
                    if (have.TryGetValue(rp, out var h) && h.IsDir) Known(rp); else Net.Do(site, r => r.Mkdir(rp));
                    foreach (var d in Native.List(lp).ToList()) if (Native.IsLink(d) && (d.Attr & Native.A_DIR) != 0) lock (job.Notes) job.Notes.Add(I18n.F("연결 폴더(정션 · 심볼릭 링크)는 따라가지 않고 건너뜀: {0}", lp + "\\" + d.Name)); else Walk(lp.TrimEnd('\\') + "\\" + d.Name, ClientNow.RPath.Join(rp, d.Name));
                    return;
                }
                var fi = new FileInfo(lp);
                files.Add(new NFile { Remote = rp, Local = lp, Size = fi.Length, Time = fi.LastWriteTime }); job.TotalFiles++; job.TotalBytes += fi.Length;
            }
            foreach (var i in src) Walk(i.Path, ClientNow.RPath.Join(root, i.Name));
            job.ScanDone = true;
            Pool(job, site, files, (c, f) =>
            {
                string rp = f.Remote;
                if (have.TryGetValue(rp, out var h))
                {
                    var a = Decide(job, f.Local, rp, f.Size, f.Time, h.Size, h.MTime == DateTime.MinValue ? default(DateTime) : h.MTime.ToLocalTime());
                    if (a == Act.Skip) { Interlocked.Increment(ref job.SkippedFiles); Interlocked.Add(ref job.DoneBytes, f.Size); Interlocked.Add(ref job.Work, f.Size); return; }
                    if (a == Act.Rename) { string dir = ClientNow.RPath.Parent(rp), n = ClientNow.RPath.Name(rp); for (int k = 2; have.ContainsKey(rp); k++) rp = ClientNow.RPath.Join(dir, Path.GetFileNameWithoutExtension(n) + " (" + k + ")" + Path.GetExtension(n)); }
                }
                long sent = 0;
                try { using (var fs = new FileStream(f.Local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 18)) c.Upload(fs, rp, 0, fs.Length, f.Time.ToUniversalTime(), n => { sent += n; Moved(job, n); }, ct); }
                catch { Moved(job, -sent); throw; }
            }, ct);
        }

        // ═══════════ 지우기 ═══════════
        public static Job Delete(IList<VItem> items, string from, bool permanent)
        {
            var c = Custom(I18n.T(permanent ? "완전히 지우기" : "지우기") + " · " + Names(items), items.Select(i => i.Path), from, null);
            c.Runner = job => { job.TotalFiles = items.Count; job.ScanDone = true; DeleteNow(items, job, !permanent); };
            return Start(c, from);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; public bool aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);

        /// <summary>한꺼번에 휴지통으로 (SwiftHaul 과 탐색기의 '되돌리기' 로 되살릴 수 있음). 긴 경로 · 네트워크처럼 휴지통에 못 들어가는 것은 지우지 않고 알림</summary>
        internal static void Recycle(IList<VItem> l, Job job, bool undo = true)
        {
            var when = DateTime.UtcNow; var gone = new List<string>(); var go = new List<VItem>(); foreach (var i in l)
            {
                job?.Wait(); var (on, max) = Bin.Rule(i.Path); if (!on) Fail(job, i.Path, new IOException(I18n.T("휴지통을 쓸 수 없는 곳이라 지우지 않았습니다 (네트워크 · USB, 또는 휴지통을 꺼 둔 드라이브). 바로 지우려면 '완전히 지우기' 를 쓰세요.")));
                else if (Bin.TooBig(i.Path, max)) Fail(job, i.Path, new IOException(I18n.T("이 드라이브의 휴지통보다 커서 지우지 않았습니다. 바로 지우려면 '완전히 지우기' 를 쓰세요."))); else go.Add(i);
            }
            int Send(List<VItem> part) { if (Bin.TestRoot != null) { foreach (var i in part) try { Bin.FakePut(i.Path); } catch (IOException) { return 32; } return 0; } if (App.Test.Length > 0) return 5;   /* 시험에서는 진짜 휴지통을 절대 쓰지 않음 */ return Vfs.Sta(() => { var op = new SHFILEOPSTRUCT { func = 3, from = string.Join("\0", part.Select(x => x.Path)) + "\0\0", flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 /*WANTNUKEWARNING*/ }; return SHFileOperationW(ref op); }); }
            for (int k = 0; k < go.Count; k += 200)
            {
                job?.Wait(); var part = go.Skip(k).Take(200).Where(i => Native.Exists(i.Path)).ToList(); if (part.Count == 0) continue; int rc = Send(part); var left = part.Where(i => Native.Exists(i.Path)).ToList(); var why = new Dictionary<string, int>();
                if (left.Count > 0 && part.Count > 1) foreach (var i in left.ToList()) { job?.Wait(); why[i.Path] = Send(new List<VItem> { i }); }   // 하나가 쓰는 중이어도 나머지는 지움
                foreach (var i in part) if (Native.Exists(i.Path)) { int c = why.TryGetValue(i.Path, out int w) ? w : rc; Fail(job, i.Path, new IOException(I18n.T("휴지통으로 보내지 못했습니다 (사용 중이거나 휴지통을 쓸 수 없는 곳)") + (c != 0 ? " 0x" + c.ToString("X") : ""))); } else { gone.Add(i.Path); if (job != null) job.DoneFiles++; }
            }
            if (undo && !UndoLog.Busy && gone.Count > 0) UndoLog.Deleted(gone, when);
        }
        /// <summary>옮긴 뒤 PC 의 원본 지우기: 보내기 전에 본 파일 가운데 그대로인 것만. 그 사이 넣거나 고친 것 · 연결 · 보내지 않은 것은 남기고 알림</summary>
        internal sealed class Snap
        {
            readonly List<(string p, long size, long time)> _f = new List<(string, long, long)>(); readonly List<string> _d = new List<string>(); public int Left;
            public static Snap Of(IEnumerable<string> roots)
            {
                var s = new Snap(); void Add(string p, uint attr, long n, long t, bool link) { if (link) { s.Left++; return; } if ((attr & Native.A_DIR) == 0) { s._f.Add((p, n, t)); return; } s._d.Add(p); foreach (var d in Native.List(p).ToList()) Add(p.TrimEnd('\\') + "\\" + d.Name, d.Attr, ((long)d.SizeHigh << 32) | d.SizeLow, d.Written, Native.IsLink(d)); }
                foreach (var r in roots) if (Native.Stat(r, out var a)) Add(r, a.Attr, ((long)a.SizeHigh << 32) | a.SizeLow, a.Written, Native.IsLink(r)); return s;
            }
            /// <summary>정말 보낸 것만 남김 (뺀 이름은 지우지 않게)</summary>
            public Snap Only(IEnumerable<string> sent) { var h = new HashSet<string>(sent, StringComparer.OrdinalIgnoreCase); Left += _f.RemoveAll(x => !h.Contains(x.p)); return this; }
            public void Remove(Job job)
            {
                int kept = Left; foreach (var (p, n, t) in _f) { job?.Wait(); if (!Native.Stat(p, out var a)) continue; if ((((long)a.SizeHigh << 32) | a.SizeLow) != n || a.Written != t) { kept++; continue; } if ((a.Attr & Native.A_READONLY) != 0) Native.SetFileAttributesW(Native.L(p), Native.A_NORMAL); if (!Native.DeleteFileW(Native.L(p))) Fail(job, p, Native.Err(I18n.T("복사는 했지만 원본을 지우지 못함"), p)); }
                for (int i = _d.Count - 1; i >= 0; i--) if (!Native.RemoveDirectoryW(Native.L(_d[i])) && Native.Exists(_d[i])) { Native.SetFileAttributesW(Native.L(_d[i]), Native.A_NORMAL); if (!Native.RemoveDirectoryW(Native.L(_d[i])) && Native.Exists(_d[i])) kept++; }
                if (kept > 0 && job != null) lock (job.Notes) job.Notes.Add(I18n.T("그 사이 새로 넣거나 고친 것 · 연결(정션)은 원본 폴더에 그대로 남겨 두었습니다."));
            }
        }
        static void DeleteNow(IList<VItem> items, Job job, bool recycle)
        {
            foreach (var g in items.GroupBy(i => Vfs.KindOf(i.Path)))
            {
                var l = g.ToList();
                switch (g.Key)
                {
                    case Place.Local:
                        if (recycle)
                        {
                            Recycle(l, job);
                        }
                        else { Parallel.ForEach(l, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                        {
                            try
                            {
                                job?.Wait(); if (job != null) job.Current = i.Path;
                                if (i.Dir && !i.Link) Engine.DeleteTree(i.Path);
                                else { Native.SetFileAttributesW(Native.L(i.Path), Native.A_NORMAL); if (!(i.Dir ? Native.RemoveDirectoryW(Native.L(i.Path)) : Native.DeleteFileW(Native.L(i.Path)))) throw Native.Err(null, i.Path); }
                                if (job != null) Interlocked.Increment(ref job.DoneFiles);
                            }
                            catch (OperationCanceledException) { }
                            catch (Exception ex) { Fail(job, i.Path, ex); }
                        }); if (l.Any(i => !Native.Exists(i.Path))) UndoLog.Block(I18n.T("완전히 지우기") + " · " + Names(l)); }
                        break;
                    case Place.Archive:
                        foreach (var a in l.GroupBy(x => Vfs.ArcFile(x.Path), StringComparer.OrdinalIgnoreCase))
                        {
                            if (!a.Key.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new IOException(I18n.T("ZIP 만 안의 항목을 바로 지울 수 있습니다."));
                            ZipNow.Zip.Update(a.Key, null, null, a.Select(x => Vfs.ArcInner(x.Path)).ToList(), ZipNow.Level.Normal, ZProg(job), job?.Cts.Token ?? default(CancellationToken));
                        }
                        break;
                    case Place.Net:
                        foreach (var i in l) try { NetDelete(Vfs.NetSite(i.Path), Vfs.NetPath(i.Path), i.Dir, job); if (job != null) job.DoneFiles++; } catch (OperationCanceledException) { throw; } catch (Exception ex) { Fail(job, i.Path, ex); }
                        break;
                    case Place.Bin: foreach (var i in l) try { job?.Wait(); Bin.Erase((Bin.Entry)i.Tag); if (job != null) job.DoneFiles++; } catch (OperationCanceledException) { throw; } catch (Exception ex) { Fail(job, i.Name, ex); } break;
                    case Place.Registry: foreach (var i in l) try { Reg.Delete(i); if (job != null) job.DoneFiles++; } catch (Exception ex) { Fail(job, i.Path, ex); } break;
                    case Place.Device:
                        foreach (var a in l.Where(x => x.Path.StartsWith("adb:")))
                        {
                            job?.Wait(); var m = Adb.Map(a.Path) ?? throw new IOException(I18n.T("ADB 를 쓸 수 없습니다."));
                            Adb.Sh(m.serial, "rm -rf " + Vfs.ShQ(m.path) + " 2>&1", out string o, 600000);
                            if (o.Trim().Length > 0) Fail(job, a.Path, new IOException(o.Trim())); else if (job != null) job.DoneFiles++;
                        }
                        var mtp = l.Where(x => !x.Path.StartsWith("adb:")).Select(x => x.Path).ToList();
                        if (mtp.Count > 0) { Vfs.Sta(() => { Device.DeleteItems(mtp); return 0; }); if (job != null) job.DoneFiles += mtp.Count; }
                        break;
                    default: throw new IOException(I18n.T("이 항목은 지울 수 없습니다."));
                }
            }
        }
        static void NetDelete(string site, string path, bool dir, Job job)
        {
            job?.Wait(); if (job != null) job.Current = path;
            if (dir) foreach (var c in Net.With(site, r => r.List(path))) NetDelete(site, ClientNow.RPath.Join(path, c.Name), c.IsDir, job);
            Net.Do(site, r => r.Delete(path, dir));
        }

        // ═══════════ 작은 일 (바로) ═══════════
        public static void Mkdir(string loc, string name)
        {
            switch (Vfs.KindOf(loc))
            {
                case Place.Local: { string first = Path.Combine(loc, name), up; while ((up = Path.GetDirectoryName(first)) != null && !Native.Exists(up)) first = up; Directory.CreateDirectory(Path.Combine(loc, name)); UndoLog.Made(first); break; }
                case Place.Net: Net.Do(Vfs.NetSite(loc), r => r.Mkdir(ClientNow.RPath.Join(Vfs.NetPath(loc), name))); break;
                case Place.Registry: using (var k = Reg.Open(loc, true, out _) ?? throw new UnauthorizedAccessException()) k.CreateSubKey(name).Dispose(); break;
                case Place.Device:
                    if (loc.StartsWith("adb:")) { var m = Adb.Map(loc).Value; Adb.Sh(m.serial, "mkdir -p " + Vfs.ShQ(m.path + "/" + name) + " 2>&1", out string o); if (o.Trim().Length > 0) throw new IOException(o.Trim()); }
                    else Vfs.Sta(() => { Device.MakeFolder(loc, name); return 0; });
                    break;
                case Place.Archive:
                {
                    string t = Path.Combine(Vfs.TempRoot, Guid.NewGuid().ToString("N").Substring(0, 8)); var d = Path.Combine(t, name); Directory.CreateDirectory(d);
                    try { ZipNow.Zip.Update(Vfs.ArcFile(loc), new[] { d }, Vfs.ArcInner(loc), null, ZipNow.Level.Normal, null, default(CancellationToken)); } finally { try { Directory.Delete(t, true); } catch { } }
                    break;
                }
                default: throw new IOException(I18n.T("여기에는 만들 수 없습니다."));
            }
            OpLog.Add(I18n.F("새 폴더: {0}", Vfs.Join(loc, name))); Touch(loc);
        }

        public static void Rename(VItem it, string name)
        {
            if (name == it.Name || string.IsNullOrWhiteSpace(name)) return;
            string par = Vfs.Parent(it.Path);
            switch (Vfs.KindOf(it.Path))
            {
                case Place.Local:
                    string dst = Path.Combine(par, name);
                    if (Native.Exists(dst) && !string.Equals(dst, it.Path, StringComparison.OrdinalIgnoreCase)) throw new IOException(I18n.F("이미 있음: {0}", name));
                    if (!Native.MoveFileExW(Native.L(it.Path), Native.L(dst), 0)) throw Native.Err(null, it.Path); UndoLog.Renamed(new[] { (it.Path, dst) });
                    break;
                case Place.Net: Net.Do(Vfs.NetSite(it.Path), r => r.Rename(Vfs.NetPath(it.Path), ClientNow.RPath.Join(ClientNow.RPath.Parent(Vfs.NetPath(it.Path)), name))); break;
                case Place.Registry: { string p = it.Dir ? par : it.Path.Substring(0, it.Path.Length - ((ValueTuple<string, Microsoft.Win32.RegistryValueKind>)it.Tag).Item1.Length - 1); Reg.Copy(it, p, name); Reg.Delete(it); break; }
                case Place.Device:
                    if (it.Path.StartsWith("adb:")) { var m = Adb.Map(it.Path).Value; string np = m.path.Substring(0, m.path.LastIndexOf('/') + 1) + name; Adb.Sh(m.serial, "[ -e " + Vfs.ShQ(np) + " ] && echo exists || mv " + Vfs.ShQ(m.path) + " " + Vfs.ShQ(np) + " 2>&1", out string o); if (o.Trim().Length > 0) throw new IOException(o.Trim() == "exists" ? I18n.F("이미 있음: {0}", name) : o.Trim()); }
                    else Vfs.Sta(() => { Device.RenameItem(it.Path, name); return 0; });
                    break;
                default: throw new IOException(I18n.T("여기서는 이름을 바꿀 수 없습니다."));
            }
            OpLog.Add(I18n.F("이름 바꾸기: {0} → {1}", it.Path, name)); Touch(par);
        }

        // ═══════════ 압축 ═══════════
        public static Job Pack(IList<VItem> items, string from, string output, int level, string password, string exclude)
        {
            var c = Custom(I18n.T("압축하기") + " · " + Names(items) + " → " + output, items.Select(i => i.Path), Path.GetDirectoryName(output), null);
            c.Runner = job =>
            {
                job.Plan = I18n.T("압축 · 모든 코어");
                var r = ZipNow.Archive.Create(output, items.Select(i => i.Path).ToList(), level, string.IsNullOrEmpty(password) ? null : password, ZProg(job), job.Cts.Token, ZipNow.Excl.Parse(exclude));
                job.TotalFiles = job.DoneFiles = r.Files; foreach (var e in r.Errors) Fail(job, output, new IOException(e));
            };
            return Start(c, Path.GetDirectoryName(output));
        }
        /// <summary>압축 풀기: mode = here(여기에) · folder(파일 이름 폴더) · smart(여럿이면 새 폴더)</summary>
        public static Job Unpack(IList<string> files, string dest, string mode, string password)
        {
            var c = Custom(I18n.T("압축 풀기") + " · " + (files.Count == 1 ? Path.GetFileName(files[0]) : I18n.F("{0}개", files.Count)) + " → " + dest, files, dest, null);
            c.Runner = job =>
            {
                job.Plan = I18n.T("압축 풀기 · 모든 코어"); long n = 0;
                foreach (var f in files)
                {
                    try
                    {
                        var a = ZipNow.Archive.Open(f, string.IsNullOrEmpty(password) ? null : password);
                        var d = ZipNow.Archive.Dest(a, mode, dest);
                        var cf = job.Spec.Conflict == Conflict.Overwrite ? ZipNow.Conflict.Overwrite : job.Spec.Conflict == Conflict.Rename ? ZipNow.Conflict.Rename : ZipNow.Conflict.Skip;
                        var r = ZipNow.Archive.Extract(a, d, null, cf, ZProg(job), job.Cts.Token);
                        n += r.Files; job.SkippedFiles += r.Skipped; foreach (var e in r.Errors) Fail(job, f, new IOException(e));
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { Fail(job, f, ex); }
                }
                job.TotalFiles = job.DoneFiles = n;
            };
            return Start(c, dest);
        }
        public static Job TestArchives(IList<string> files)
        {
            var c = Custom(I18n.T("압축 파일 검사") + " · " + (files.Count == 1 ? Path.GetFileName(files[0]) : I18n.F("{0}개", files.Count)), files, Path.GetDirectoryName(files[0]), null);
            c.Runner = job =>
            {
                long n = 0;
                foreach (var f in files) try { Vfs.ArcPass.TryGetValue(f, out var pw); var r = ZipNow.Archive.Extract(ZipNow.Archive.Open(f, pw), null, null, ZipNow.Conflict.Skip, ZProg(job), job.Cts.Token, true); n += r.Files; foreach (var e in r.Errors) Fail(job, f, new IOException(e)); if (r.Errors.Count == 0) job.Notes.Add(I18n.F("이상 없음: {0}", f)); } catch (OperationCanceledException) { throw; } catch (Exception ex) { Fail(job, f, ex); }
                job.TotalFiles = job.DoneFiles = n;
            };
            return Start(c);
        }

        /// <summary>폴더 크기 · 파일 수 (정션은 따라가지 않음)</summary>
        public static (long size, long files, long dirs) Measure(string dir, CancellationToken ct)
        {
            long s = 0, f = 0, d = 0; var st = new Stack<string>(); st.Push(dir);
            while (st.Count > 0)
            {
                ct.ThrowIfCancellationRequested(); var p = st.Pop();
                try { foreach (var x in Native.List(p)) if ((x.Attr & Native.A_DIR) != 0) { d++; if ((x.Attr & Native.A_REPARSE) == 0) st.Push(p.TrimEnd('\\') + "\\" + x.Name); } else { f++; s += ((long)x.SizeHigh << 32) | x.SizeLow; } } catch (IOException) { }
            }
            return (s, f, d);
        }
    }
}

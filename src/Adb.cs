// 안드로이드 휴대폰 · 휴대용 게임기: USB 디버깅(ADB)이 켜져 있으면 MTP 대신 ADB 로, 여러 줄을 동시에 주고받는다.
//  · 보내기: 파일을 N 줄(기본 8)로 나눠 줄마다 tar 흐름을 만들어 'adb shell tar -x' 로 동시에 — PC 는 줄마다 다른 코어가 읽고 묶음
//  · 가져오기: 줄마다 'adb exec-out tar -c 파일들…' 을 받아 PC 에서 동시에 풂
// 왜 여러 줄인가: 안드로이드는 SD 카드(·내장 저장공간)에 파일을 하나 만들 때마다 미디어 처리를 기다린다. 한 줄이면 파일마다 0.1~0.4초를
// 기다리지만, 여러 줄이면 그 기다림이 겹친다 (작은 파일 200개를 SD 카드로: 한 줄 75초 → 8줄 4.9초).
// 경로:  adb:/storage/XXXX-XXXX/폴더 · adb:<기기 번호>:/sdcard/Music  또는 MTP 표기(mtp:기기\SD 카드\…)를 저장소 이름으로 바꿔서
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace MapNow
{
    public static class Adb
    {
        public static bool Pref { get => Kit.GetBool("adb.use", true); set => Kit.Set("adb.use", value ? null : (object)false); }
        public static int StreamsOverride; public static bool ForceMtp;
        public static int Streams { get => StreamsOverride > 0 ? StreamsOverride : Math.Max(1, Math.Min(32, (int)Kit.GetNum("adb.streams", 8))); set => Kit.Set("adb.streams", value == 8 ? null : (object)value); }

        static string _exe;
        /// <summary>adb.exe 위치 (없으면 null)</summary>
        public static string Exe
        {
            get
            {
                if (_exe != null) return _exe.Length > 0 ? _exe : null;
                var c = new List<string>();
                foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) if (d.Trim().Length > 0) c.Add(Path.Combine(d.Trim().Trim('"'), "adb.exe"));
                string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                c.Add(Path.Combine(la, @"Android\Sdk\platform-tools\adb.exe"));
                c.Add(Path.Combine(up, @"platform-tools\adb.exe"));
                c.Add(Path.Combine(up, @"AppData\Local\Android\Sdk\platform-tools\adb.exe"));
                c.Add(@"C:\platform-tools\adb.exe");
                c.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"platform-tools\adb.exe"));
                try { _exe = c.FirstOrDefault(File.Exists) ?? ""; } catch { _exe = ""; }
                return _exe.Length > 0 ? _exe : null;
            }
        }

        public static int Run(string args, out string output, int timeoutMs = 30000) => Kit.Run(Exe, args, out output, timeoutMs);
        static string Q(string s) => "'" + s.Replace("'", "'\\''") + "'";   // 안드로이드 셸 작은따옴표
        static string Arg(string s) => "\"" + System.Text.RegularExpressions.Regex.Replace(s, @"(\\*)(""|$)", m => m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Length > 0 ? "\\\"" : "")) + "\"";   // Windows 명령줄 한 덩어리: \ 는 따옴표나 끝 앞에서만 두 배 (늘 두 배로 하면 ' 가 깨져 이름에 ' 가 든 파일을 다루지 못함)
        /// <summary>기기에서 셸 명령 (출력 · 종료 코드)</summary>
        public static int Sh(string serial, string cmd, out string output, int timeoutMs = 60000) => Run("-s " + serial + " shell " + Arg(cmd), out output, timeoutMs);

        public sealed class Dev { public string Serial, Model; public override string ToString() => Model + " (" + Serial + ")"; }
        /// <summary>시험용 지어낸 휴대폰: SWIFT_TEST_PHONE=느린 정도(ms)|이름</summary>
        static (int ms, string model)? Fake { get { var p = (Environment.GetEnvironmentVariable("SWIFT_TEST_PHONE") ?? "").Split('|'); return p.Length == 2 && int.TryParse(p[0], out int ms) ? (ms, p[1]) : ((int, string)?)null; } }
        public static List<Dev> Devices()
        {
            var r = new List<Dev>();
            if (App.Test.Length > 0) { var fake = Fake; if (fake != null) { System.Threading.Thread.Sleep(fake.Value.ms); r.Add(new Dev { Serial = "TEST", Model = fake.Value.model }); } return r; }   // 시험 사본은 진짜 휴대폰을 찾지 않음
            if (Exe == null) return r;
            try
            {
                Run("devices -l", out string o, 10000);
                foreach (var l in o.Split('\n').Skip(1))
                {
                    var p = l.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 2 || p[1] != "device") continue;
                    var m = p.FirstOrDefault(x => x.StartsWith("model:"));
                    r.Add(new Dev { Serial = p[0], Model = m != null ? m.Substring(6).Replace('_', ' ') : p[0] });
                }
            }
            catch (Exception ex) { Kit.Log("adb devices 실패: " + ex.Message); }
            return r;
        }

        /// <summary>기기의 저장소: (이름, 경로) — 내장 + SD 카드 (/storage/XXXX-XXXX)</summary>
        public static List<(string name, string path)> Storages(string serial)
        {
            var r = new List<(string, string)> { (I18n.T("내장 저장공간"), "/storage/emulated/0") };
            if (App.Test.Length > 0) return r; Sh(serial, "ls /storage", out string o, 10000);
            foreach (var n in o.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
                if (n.Length > 0 && n != "emulated" && n != "self" && !n.Contains(" ") && !n.StartsWith("ls:")) r.Add((I18n.T("SD 카드") + " " + n, "/storage/" + n));
            return r;
        }

        /// <summary>표기 → (기기 번호, 기기 안 경로). ADB 로 못 하면 null</summary>
        public static (string serial, string path)? Map(string p)
        {
            if (p == null || Exe == null) return null;
            if (p.StartsWith("adb:", StringComparison.OrdinalIgnoreCase))
            {
                string rest = p.Substring(4);
                string serial = null;
                if (!rest.StartsWith("/")) { int i = rest.IndexOf(":/"); if (i > 0) { serial = rest.Substring(0, i); rest = rest.Substring(i + 1); } }
                if (serial == null) { var ds = Devices(); if (ds.Count != 1) throw new IOException(ds.Count == 0 ? I18n.T("ADB 로 연결된 기기가 없습니다 (USB 디버깅을 켜고 이 PC 를 허용했는지 확인하세요).") : I18n.T("ADB 기기가 여러 대입니다 — adb:<기기 번호>:/경로 로 정해 주세요.")); serial = ds[0].Serial; }
                return (serial, rest.TrimEnd('/') == "" ? "/" : rest.TrimEnd('/'));
            }
            if (!p.StartsWith("mtp:", StringComparison.OrdinalIgnoreCase) || !Pref || ForceMtp) return null;
            // mtp:기기\저장소\폴더… → ADB 기기 하나 (또는 이름이 맞는 것) + 저장소 이름으로 경로
            var parts = p.Substring(4).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return null;
            var devs = Devices();
            if (devs.Count == 0) return null;
            Func<string, string> norm = s => new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            var dev = devs.Count == 1 ? devs[0] : devs.FirstOrDefault(d => norm(parts[0]).Contains(norm(d.Model)) || norm(d.Model).Contains(norm(parts[0])));
            if (dev == null) return null;
            string st = parts[1].ToLowerInvariant(), root;
            if (st.Contains("내부") || st.Contains("내장") || st.Contains("internal") || st.Contains("phone") || st.Contains("shared")) root = "/storage/emulated/0";
            else
            {
                var sd = Storages(dev.Serial).Skip(1).ToList();
                if (sd.Count != 1) return null;
                root = sd[0].path;
            }
            return (dev.Serial, root + string.Concat(parts.Skip(2).Select(x => "/" + x)));
        }

        /// <summary>폴더 안 항목 (이름, 폴더인지) — 고르기 창용</summary>
        public static List<(string name, bool dir)> Items(string serial, string path)
        {
            Sh(serial, "ls -p " + Q(path.TrimEnd('/') + "/"), out string o, 15000);
            return o.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Where(x => !x.StartsWith("ls:")).Select(x => (x.TrimEnd('/'), x.EndsWith("/")))
                .OrderBy(x => x.Item2 ? 0 : 1).ThenBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>폴더 안 하위 폴더 이름 (고르기 창용)</summary>
        public static List<string> Dirs(string serial, string path)
        {
            Sh(serial, "ls -p " + Q(path.TrimEnd('/') + "/"), out string o, 15000);
            return o.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x.EndsWith("/")).Select(x => x.TrimEnd('/')).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ═══════════ 실행 ═══════════
        /// <summary>원본이나 대상이 ADB 로 다룰 수 있는 기기면 처리하고 true</summary>
        public static bool TryRun(Job job)
        {
            var s = job.Spec;
            (string serial, string path)? dst = null;
            List<(string serial, string path)> srcs = null;
            try
            {
                if (Device.Is(s.Dest)) dst = Map(s.Dest);
                if (s.Sources.Any(Device.Is)) { srcs = s.Sources.Select(x => Map(x) ?? (default(string), null)).ToList(); if (srcs.Any(x => x.path == null)) srcs = null; }
            }
            catch (IOException) { if (s.Dest.StartsWith("adb:") || s.Sources.Any(x => x.StartsWith("adb:"))) throw; return false; }
            if (dst == null && srcs == null) return false;
            if (dst != null && srcs != null) throw new IOException(I18n.T("기기 → 기기 복사는 아직 지원하지 않습니다. PC 로 가져온 뒤 보내세요."));
            int n = Streams;
            if (dst != null) Push(job, dst.Value.serial, dst.Value.path, n);
            else Pull(job, srcs, n);
            return true;
        }

        sealed class Entry { public string Local, Rel; public long Size, MTime; public bool Dir; public FileItem Item; public long Sent; public bool Counted; }
        /// <summary>한 줄: 보내는 adb 프로세스 · 기기 쪽 끝 표시 · 감시가 본 상태</summary>
        sealed class Lane { public List<Entry> Items = new List<Entry>(); public string Marker; public volatile Process P; public volatile bool Dead, Finished; public string Why; public int Miss; }

        // ── 보내기 ──
        static void Push(Job job, string serial, string dest, int n)
        {
            var s = job.Spec;
            job.Plan = I18n.F("ADB · {0}줄 동시 · tar (USB 디버깅)", n);
            Sh(serial, "mkdir -p " + Q(dest), out _);
            // 훑기
            var snap = s.Op == OpKind.Move ? Ops.Snap.Of(s.Sources.Select(x => Path.GetFullPath(x).TrimEnd('\\'))) : null; var ents = new List<Entry>();
            foreach (var src in s.Sources)
            {
                string full = Path.GetFullPath(src).TrimEnd('\\');
                string top = Path.GetFileName(full);
                if (File.Exists(full)) { var fi = new FileInfo(full); ents.Add(new Entry { Local = full, Rel = top, Size = fi.Length, MTime = Unix(fi.LastWriteTimeUtc) }); continue; }
                if (!Directory.Exists(full)) { job.Failed.Add(new FileItem { Src = full, Error = I18n.T("찾을 수 없음") }); continue; }
                ents.Add(new Entry { Local = full, Rel = top, Dir = true, MTime = Unix(Directory.GetLastWriteTimeUtc(full)) });
                foreach (var d in Directory.EnumerateDirectories(full, "*", SearchOption.AllDirectories))
                    ents.Add(new Entry { Local = d, Rel = top + "/" + d.Substring(full.Length + 1).Replace('\\', '/'), Dir = true, MTime = Unix(Directory.GetLastWriteTimeUtc(d)) });
                foreach (var f in new DirectoryInfo(full).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (s.Exclude.Count > 0 && s.Exclude.Any(x => Wild(f.Name, x))) continue;
                    ents.Add(new Entry { Local = f.FullName, Rel = top + "/" + f.FullName.Substring(full.Length + 1).Replace('\\', '/'), Size = f.Length, MTime = Unix(f.LastWriteTimeUtc) });
                }
            }
            var files = ents.Where(e => !e.Dir).ToList(); snap?.Only(files.Select(e => e.Local));
            job.TotalFiles = files.Count; job.TotalBytes = files.Sum(e => e.Size);
            job.ScanDone = true;
            // 같은 이름: 기기에 이미 있는 파일 (덮어쓰기여도, 끊겼을 때 전의 것과 가려 보려고 알아 둠)
            var before = new Dictionary<string, (long size, long mtime)>(); if (files.Count > 0) foreach (var kv in Remote(serial, dest, ents.Where(e => !e.Rel.Contains("/")).Select(e => e.Rel))) before[kv.Key] = kv.Value;
            if (s.Conflict != Conflict.Overwrite && files.Count > 0)
            {
                var have = new Dictionary<string, (long size, long mtime)>(before);
                var keep = new List<Entry>();
                Conflict? all = null;
                foreach (var e in files)
                {
                    if (!have.TryGetValue(e.Rel, out var r)) { keep.Add(e); continue; }
                    var mode = all ?? s.Conflict;
                    bool same = r.size == e.Size && Math.Abs(r.mtime - e.MTime) <= 2;
                    if (mode == Conflict.Ask)
                    {
                        if (job.Ask == null) mode = Conflict.Skip;
                        else
                        {
                            var (ch, a) = job.Ask(job, new ConflictInfo { Item = new FileItem { Src = e.Local, Size = e.Size, Written = DateTime.FromFileTimeUtc(Ft(e.MTime)).ToFileTime() }, Dst = dest + "/" + e.Rel, DstSize = r.size, DstTime = Epoch.AddSeconds(r.mtime).ToLocalTime(), SrcTime = Epoch.AddSeconds(e.MTime).ToLocalTime() });
                            if (ch == ConflictChoice.Cancel) { job.Cancel(); throw new OperationCanceledException(); }
                            mode = ch == ConflictChoice.Overwrite ? Conflict.Overwrite : ch == ConflictChoice.Newer ? Conflict.Newer : ch == ConflictChoice.Rename ? Conflict.Rename : Conflict.Skip;
                            if (a) all = mode;
                        }
                    }
                    bool push = mode == Conflict.Overwrite || mode == Conflict.Rename || (mode == Conflict.Newer && e.MTime > r.mtime + 2) || (mode == Conflict.Changed && !same);
                    if (!push) { job.SkippedFiles++; job.DoneFiles++; job.DoneBytes += e.Size; job.Work += e.Size; continue; }
                    if (mode == Conflict.Rename)
                    {
                        string dir = e.Rel.Contains("/") ? e.Rel.Substring(0, e.Rel.LastIndexOf('/') + 1) : "", nm = e.Rel.Substring(dir.Length);
                        string b = Path.GetFileNameWithoutExtension(nm), x = Path.GetExtension(nm);
                        for (int i = 2; ; i++) { string c = dir + b + " (" + i + ")" + x; if (!have.ContainsKey(c)) { e.Rel = c; have[c] = (0, 0); break; } }
                    }
                    keep.Add(e);
                }
                files = keep;
            }
            var dirs = ents.Where(e => e.Dir).ToList();
            // 여러 번 (기기 쪽 줄이 죽으면 실제로 들어간 크기를 보고 빠지거나 잘린 것만 다시)
            var pending = files;
            for (int round = 0; ; round++)
            {
                var failed = PushRound(job, serial, dest, n, pending, round == 0 ? dirs : null);
                if (failed.Count == 0) break;
                // 기기에 실제로 들어간 것 확인
                var have = Remote(serial, dest, failed.Select(e => e.Rel.Split('/')[0]).Distinct());
                var again = failed.Where(e => !have.TryGetValue(e.Rel, out var r) || !Landed(e.Size, r, before.TryGetValue(e.Rel, out var b) ? b : ((long, long)?)null)).ToList();
                foreach (var e in failed.Except(again)) if (!e.Counted) { e.Counted = true; Interlocked.Increment(ref job.DoneFiles); }   // 사실은 다 들어감
                if (again.Count == 0) break;
                if (round >= 2)
                {
                    foreach (var e in again) job.Failed.Add(new FileItem { Src = e.Local, Dst = dest + "/" + e.Rel, Size = e.Size, Error = I18n.T("기기 쪽에서 쓰기가 끊겨 3번 시도했지만 다 넣지 못했습니다") + (failed.Count > 0 ? "" : "") });
                    break;
                }
                // 진행률에서 다시 보낼 만큼 빼기
                foreach (var e in again)
                {
                    if (e.Sent > 0) { Interlocked.Add(ref job.DoneBytes, -e.Sent); Interlocked.Add(ref job.CopiedBytes, -e.Sent); Interlocked.Add(ref job.Work, -e.Sent); e.Sent = 0; }
                    if (e.Counted) { e.Counted = false; Interlocked.Decrement(ref job.DoneFiles); }
                }
                lock (job.Notes) job.Notes.Add(I18n.F("기기 쪽 줄이 끊겨 {0}개를 다시 보냈습니다 ({1}번째)", again.Count, round + 2));
                Kit.Log($"ADB 다시 보내기 {round + 2}번째: {again.Count}개");
                // 부모 폴더 먼저 (다시 보낼 때는 폴더 항목이 없으므로)
                var parents = again.Select(e => e.Rel.Contains("/") ? e.Rel.Substring(0, e.Rel.LastIndexOf('/')) : null).Where(x => x != null).Distinct().ToList();
                for (int i = 0; i < parents.Count; i += 200) Sh(serial, "cd " + Q(dest) + " && mkdir -p " + string.Join(" ", parents.Skip(i).Take(200).Select(Q)), out _);
                pending = again;
            }
            // 폴더 시간은 다 끝난 뒤 (안에 파일을 만들면 바뀌므로) — 한 번에
            if (dirs.Count > 0 && s.Times)
            {
                var sb = new StringBuilder();
                foreach (var d in dirs.OrderByDescending(x => x.Rel.Length)) sb.Append("touch -m -d @" + d.MTime + " " + Q(dest + "/" + d.Rel) + " 2>/dev/null;");
                Sh(serial, sb.ToString(), out _, 120000);
            }
            if (s.Op == OpKind.Move && job.Failed.Count == 0) if (job.SkippedFiles > 0) lock (job.Notes) job.Notes.Add(I18n.T("건너뛴 항목이 있어 원본을 지우지 않았습니다.")); else snap?.Remove(job);
        }

        /// <summary>한 번 보내기: 줄로 나눠 동시에. 끊긴 줄의 항목(다시 확인할 것)을 돌려줌</summary>
        static List<Entry> PushRound(Job job, string serial, string dest, int n, List<Entry> files, List<Entry> dirs)
        {
            var lanes = Enumerable.Range(0, n).Select(_ => new Lane()).ToList();
            var load = new long[n];
            foreach (var e in files.OrderByDescending(x => x.Size)) { int k = Array.IndexOf(load, load.Min()); lanes[k].Items.Add(e); load[k] += e.Size + 4096; }
            if (dirs != null && dirs.Count > 0) lanes[0].Items.InsertRange(0, dirs);   // 빈 폴더도 만들어지게 첫 줄 맨 앞에
            string prefix = "/data/local/tmp/mapnow-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var used = lanes.Where(l => l.Items.Count > 0).ToList();
            for (int i = 0; i < used.Count; i++) used[i].Marker = prefix + "-" + i;
            var failed = new List<Entry>();
            using (var stop = new CancellationTokenSource())
            {
                // 감시: 기기 쪽 줄(sh · tar)이 살아 있는지 3초마다. 죽었는데 끝 표시가 없으면 그 줄의 adb 를 끊어 바로 실패로
                var dog = Task.Factory.StartNew(() => Watch(job, serial, prefix, used, stop.Token), TaskCreationOptions.LongRunning);
                var tasks = used.Select(l => Task.Factory.StartNew(() =>
                {
                    try { PushLane(job, serial, dest, l); }
                    catch (OperationCanceledException) when (job.Canceled) { }
                    catch (Exception ex)
                    {
                        Kit.Log("ADB 줄 실패 " + l.Marker + ": " + (l.Why ?? ex.Message));
                        lock (failed) failed.AddRange(l.Items.Where(e => !e.Dir));
                    }
                    finally { l.Finished = true; }
                }, TaskCreationOptions.LongRunning)).ToArray();
                Task.WaitAll(tasks);
                stop.Cancel();
                try { dog.Wait(5000); } catch { }
            }
            Sh(serial, "rm -f " + prefix + "-*", out _);
            if (job.Canceled) { Sh(serial, "pkill -f " + Q(prefix), out _); throw new OperationCanceledException(); }
            return failed;
        }

        static void Watch(Job job, string serial, string prefix, List<Lane> lanes, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                if (ct.WaitHandle.WaitOne(3000)) return;
                if (job.Paused) continue;
                try
                {
                    // 살아 있는 줄: 명령줄에 끝 표시 경로가 든 프로세스 · 끝난 줄: 끝 표시 파일
                    Sh(serial, "ps -A -o ARGS | grep -F " + Q(prefix) + " | grep -v grep; ls " + prefix + "-* 2>/dev/null", out string o, 20000);
                    foreach (var l in lanes)
                    {
                        if (l.Finished || l.Dead || l.P == null) continue;
                        bool alive = o.Contains(l.Marker + ".err") && o.Split('\n').Any(x => x.Contains("tar ") && x.Contains(l.Marker));
                        bool done = o.Split('\n').Any(x => x.Trim() == l.Marker);
                        if (alive || done) { l.Miss = 0; continue; }
                        if (++l.Miss < 2) continue;   // 막 시작했을 수 있으니 두 번 연속일 때만
                        l.Dead = true;
                        Sh(serial, "cat " + Q(l.Marker + ".err") + " 2>/dev/null | head -2", out string why, 10000);
                        l.Why = I18n.T("기기 쪽에서 줄이 끊겼습니다") + (why.Trim().Length > 0 ? " (" + why.Trim().Replace("\n", " / ") + ")" : "");
                        try { l.P?.Kill(); } catch { }
                    }
                }
                catch (Exception ex) { Kit.Log("ADB 감시 실패: " + ex.Message); }
            }
        }

        // exec-in: 표준 입력을 그대로 기기 명령에 (shell -T 는 toybox tar 가 'Illegal seek' 으로 멈춤).
        // exec-in 은 다 보내면 바로 끝나므로, 기기의 tar 가 끝나면 끝 표시 파일(종료 코드)을 남기게 해서 기다린다.
        static void PushLane(Job job, string serial, string dest, Lane L)
        {
            var lane = L.Items; string marker = L.Marker;
            string cmd = "tar -xf - -C " + Q(dest) + " 2>" + Q(marker + ".err") + "; echo $? > " + Q(marker);
            var psi = new ProcessStartInfo(Exe, "-s " + serial + " exec-in " + Arg(cmd)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                L.P = p;
                var outTask = p.StandardOutput.ReadToEndAsync(); var errTask = p.StandardError.ReadToEndAsync();
                var o = p.StandardInput.BaseStream;
                var buf = new byte[1 << 20];
                try
                {
                    foreach (var e in lane)
                    {
                        job.Wait();
                        job.Current = e.Local;
                        if (e.Dir) { Tar.Header(o, e.Rel + "/", 0, e.MTime, true); continue; }
                        long sent = 0;
                        using (var f = new FileStream(e.Local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                        {
                            long size = f.Length;   // 훑은 뒤 크기가 바뀌었을 수 있음
                            Tar.Header(o, e.Rel, size, e.MTime, false);
                            int r;
                            while (sent < size && (r = f.Read(buf, 0, (int)Math.Min(buf.Length, size - sent))) > 0)
                            {
                                if (L.Dead) throw new IOException(L.Why);
                                o.Write(buf, 0, r); sent += r; e.Sent += r;
                                Interlocked.Add(ref job.DoneBytes, r); Interlocked.Add(ref job.CopiedBytes, r); Interlocked.Add(ref job.Work, r);
                                Engine.Throttle(job, r);
                                if (job.Paused) job.Wait();
                                if (job.Canceled) throw new OperationCanceledException();
                            }
                            if (sent < size) { var z = new byte[size - sent]; o.Write(z, 0, z.Length); }   // 짧아졌으면 0 으로 채움 (tar 형식 유지)
                            Tar.Pad(o, size);
                        }
                        e.Counted = true;
                        Interlocked.Increment(ref job.DoneFiles);
                    }
                    Tar.End(o);
                    o.Flush();
                    // 연결은 열어 둔 채로 기기의 tar 가 끝 표시를 남길 때까지 기다림 (exec-in 을 먼저 닫으면 기기 쪽 tar 가 'I/O error' 로 죽음)
                    job.Current = I18n.T("기기에서 마무리하는 중 (SD 카드에 쓰는 중)…");
                    string rc = null;
                    for (int i = 0; rc == null; i++)
                    {
                        if (job.Canceled) throw new OperationCanceledException();
                        if (L.Dead) throw new IOException(L.Why);
                        if (p.HasExited) { Thread.Sleep(300); rc = ReadMarker(serial, marker) ?? throw new IOException(I18n.T("기기와 연결이 끊겼습니다 (USB 케이블 · USB 디버깅 확인)")); break; }
                        Thread.Sleep(i < 10 ? 150 : 400);
                        rc = ReadMarker(serial, marker);
                    }
                    try { o.Close(); } catch { }
                    p.WaitForExit(5000);
                    if (!rc.StartsWith("0")) throw new IOException(I18n.T("기기에서 풀기 실패") + ": " + (rc.Length > 2 ? rc.Substring(2) : "exit " + rc));
                }
                catch
                {
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    throw;
                }
                finally { Sh(serial, "rm -f " + Q(marker) + " " + Q(marker + ".err"), out _); }
            }
        }

        /// <summary>끝 표시: "종료코드 오류글" (아직이면 null)</summary>
        static string ReadMarker(string serial, string marker)
        {
            Sh(serial, "[ -f " + Q(marker) + " ] && echo \"$(cat " + Q(marker) + ") $(head -c 300 " + Q(marker + ".err") + " 2>/dev/null | head -1)\"", out string o, 20000);
            o = (o ?? "").Trim();
            return o.Length > 0 && char.IsDigit(o[0]) ? o : null;
        }

        /// <summary>기기 폴더 아래 파일들: 상대 경로 → (크기, 수정 시간 초)</summary>
        static Dictionary<string, (long size, long mtime)> Remote(string serial, string root, IEnumerable<string> tops)
        {
            var d = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
            var names = tops.ToList();
            if (names.Count == 0) return d;
            Sh(serial, "cd " + Q(root) + " 2>/dev/null && find " + string.Join(" ", names.Select(Q)) + " -type f -exec stat -c '%s %Y %n' {} + 2>/dev/null", out string o, 300000);
            foreach (var l in o.Split('\n'))
            {
                var t = l.TrimEnd('\r'); int a = t.IndexOf(' '), b = a > 0 ? t.IndexOf(' ', a + 1) : -1;
                if (b < 0 || !long.TryParse(t.Substring(0, a), out long sz) || !long.TryParse(t.Substring(a + 1, b - a - 1), out long mt)) continue;
                d[t.Substring(b + 1)] = (sz, mt);
            }
            return d;
        }

        /// <summary>끊긴 줄의 파일이 다 들어갔는지: 크기가 맞고, 보내기 전부터 있던 그대로가 아님</summary>
        internal static bool Landed(long size, (long size, long mtime) now, (long size, long mtime)? was) => now.size == size && was != now;
        // ── 가져오기 ──
        static void Pull(Job job, List<(string serial, string path)> srcs, int n)
        {
            var s = job.Spec;
            string serial = srcs[0].serial;
            if (srcs.Any(x => x.serial != serial)) throw new IOException(I18n.T("여러 기기에서 한꺼번에 가져올 수는 없습니다."));
            job.Plan = I18n.F("ADB · {0}줄 동시 · tar (USB 디버깅)", n);
            string dest = Path.GetFullPath(s.Dest);
            Directory.CreateDirectory(dest);
            // 원본 목록: 원본마다 (부모 폴더, 이름) — tar 는 부모에서 이름으로 묶음
            var list = new List<(string parent, string rel, long size, long mtime)>();
            var parents = new HashSet<string>();
            foreach (var (_, path) in srcs)
            {
                string parent = path.Contains("/") ? path.Substring(0, path.LastIndexOf('/')) : "/"; if (parent == "") parent = "/";
                string name = path.Substring(path.LastIndexOf('/') + 1);
                parents.Add(parent);
                foreach (var kv in Remote(serial, parent, new[] { name })) list.Add((parent, kv.Key, kv.Value.size, kv.Value.mtime));
            }
            if (parents.Count > 1) throw new IOException(I18n.T("기기에서 가져올 때는 같은 폴더 안의 항목만 한 번에 고를 수 있습니다."));
            string par = parents.First();
            job.TotalFiles = list.Count; job.TotalBytes = list.Sum(x => x.size); job.ScanDone = true;
            // 이미 있는 파일 처리 (PC 쪽)
            var take = new List<(string rel, long size)>(); var once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Conflict? all = null;
            foreach (var (_, rel, size, mtime) in list)
            {
                if (!once.Add(rel)) { job.Failed.Add(new FileItem { Src = par + "/" + rel, Size = size, Error = I18n.T("대소문자만 다른 같은 이름이 있어 가져오지 않음 — 기기에서 이름을 바꿔 주세요") }); job.DoneBytes += size; job.Work += size; continue; }   // PC 에서는 한 파일이 되어 하나를 잃음
                string local = Path.Combine(dest, rel.Replace('/', '\\'));
                if (File.Exists(local) && s.Conflict != Conflict.Overwrite)
                {
                    var mode = all ?? s.Conflict;
                    if (mode == Conflict.Ask && job.Ask != null)
                    {
                        var (ch, a) = job.Ask(job, new ConflictInfo { Item = new FileItem { Src = par + "/" + rel, Size = size }, Dst = local, DstSize = new FileInfo(local).Length, DstTime = File.GetLastWriteTime(local), SrcTime = Epoch.AddSeconds(mtime).ToLocalTime() });
                        if (ch == ConflictChoice.Cancel) { job.Cancel(); throw new OperationCanceledException(); }
                        mode = ch == ConflictChoice.Overwrite ? Conflict.Overwrite : ch == ConflictChoice.Newer ? Conflict.Newer : Conflict.Skip;   // 이름 바꾸기는 가져오기에선 건너뛰기
                        if (a) all = mode;
                    }
                    long lt = Unix(File.GetLastWriteTimeUtc(local)); bool go = mode == Conflict.Overwrite || mode == Conflict.Changed && (new FileInfo(local).Length != size || Math.Abs(lt - mtime) > 2) || mode == Conflict.Newer && mtime > lt + 2;
                    if (!go) { job.SkippedFiles++; job.DoneFiles++; job.DoneBytes += size; job.Work += size; continue; }
                }
                take.Add((rel, size));
            }
            var lanes = Enumerable.Range(0, n).Select(_ => new List<string>()).ToList();
            var load = new long[n];
            foreach (var t in take.OrderByDescending(x => x.size)) { int k = Array.IndexOf(load, load.Min()); lanes[k].Add(t.rel); load[k] += t.size + 4096; }
            var errs = new List<string>();
            var tasks = lanes.Where(l => l.Count > 0).Select(l => Task.Factory.StartNew(() =>
            {
                try
                {
                    // 명령줄 길이 한도 → 조각으로
                    var chunk = new List<string>(); int len = 0;
                    foreach (var rel in l)
                    {
                        if (len + rel.Length > 24000 && chunk.Count > 0) { PullChunk(job, serial, par, chunk, dest); chunk.Clear(); len = 0; }
                        chunk.Add(rel); len += rel.Length + 4;
                    }
                    if (chunk.Count > 0) PullChunk(job, serial, par, chunk, dest);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { lock (errs) errs.Add(ex.Message); }
            }, TaskCreationOptions.LongRunning)).ToArray();
            Task.WaitAll(tasks);
            if (job.Canceled) throw new OperationCanceledException();
            foreach (var e in errs) job.Failed.Add(new FileItem { Src = par, Error = e });
            if (s.Op != OpKind.Move || job.Failed.Count > 0) return; if (job.SkippedFiles > 0) { lock (job.Notes) job.Notes.Add(I18n.T("건너뛴 항목이 있어 원본을 지우지 않았습니다.")); return; }
            Clear(job, serial, par, list.Select(x => (x.rel, x.size, x.mtime)).ToList(), srcs.Select(x => x.path), dest);
        }
        /// <summary>옮긴 뒤 기기의 원본 지우기: 가져온 파일 가운데 PC 에 다 있고 기기에서 그대로인 것만, 폴더는 빈 것만. 목록에 없던 것(못 읽음 · 링크 · 그 사이 생김)은 남기고 알림</summary>
        static void Clear(Job job, string serial, string par, List<(string rel, long size, long mtime)> got, IEnumerable<string> tops, string dest)
        {
            var now = Remote(serial, par, tops.Select(p => p.Substring(p.LastIndexOf('/') + 1))); var go = got.Where(g => now.TryGetValue(g.rel, out var r) && r == (g.size, g.mtime) && new FileInfo(Path.Combine(dest, g.rel.Replace('/', '\\'))) is var f && f.Exists && f.Length == g.size).Select(g => g.rel).ToList();
            var sb = new StringBuilder(); void Send() { if (sb.Length > 0) Sh(serial, "cd " + Q(par) + " && rm -f --" + sb, out _, 300000); sb.Clear(); } foreach (var r in go) { job.Wait(); if (sb.Length + r.Length > 12000) Send(); sb.Append(' ').Append(Q(r)); } Send();
            bool left = false; foreach (var p in tops) { Sh(serial, "[ -d " + Q(p) + " ] && find " + Q(p) + " -depth -type d -exec rmdir {} \\; 2>/dev/null; [ -e " + Q(p) + " ] && echo LEFT", out string o, 300000); left |= o.Contains("LEFT"); }
            if (left) lock (job.Notes) job.Notes.Add(I18n.T("그 사이 새로 넣거나 고친 것 · 연결(정션)은 원본 폴더에 그대로 남겨 두었습니다."));
        }

        static void PullChunk(Job job, string serial, string parent, List<string> rels, string dest)
        {
            var psi = new ProcessStartInfo(Exe, "-s " + serial + " exec-out " + Arg("cd " + Q(parent) + " && tar -cf - " + string.Join(" ", rels.Select(Q)))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                var errTask = p.StandardError.ReadToEndAsync();
                try { Tar.Extract(p.StandardOutput.BaseStream, dest, job); }
                catch { try { if (!p.HasExited) p.Kill(); } catch { } throw; }
                p.WaitForExit();
                var err = errTask.Result.Trim();
                if (err.Length > 0) throw new IOException(I18n.T("기기에서 읽기 실패") + ": " + err.Split('\n')[0]);
            }
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static long Unix(DateTime utc) => (long)(utc - Epoch).TotalSeconds;
        static long Ft(long unix) => Epoch.AddSeconds(unix).ToFileTimeUtc();
        static bool Wild(string name, string pat) => System.Text.RegularExpressions.Regex.IsMatch(name, "^" + System.Text.RegularExpressions.Regex.Escape(pat).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    /// <summary>tar (ustar + GNU 긴 이름) 쓰기 · 읽기 — 압축 없이 (USB 가 병목이라 압축은 기기 CPU 만 씀)</summary>
    static class Tar
    {
        static void Oct(byte[] h, int off, int len, long v)
        {
            if (v < 0) v = 0;
            string s = Convert.ToString(v, 8);
            if (s.Length > len - 1)
            {
                // GNU base-256 (8 GB 넘는 크기)
                h[off] = 0x80;
                for (int i = len - 1; i > 0; i--) { h[off + i] = (byte)(v & 0xFF); v >>= 8; }
                return;
            }
            s = s.PadLeft(len - 1, '0');
            for (int i = 0; i < s.Length; i++) h[off + i] = (byte)s[i];
            h[off + len - 1] = 0;
        }
        static byte[] Block(string name, long size, long mtime, char type)
        {
            var h = new byte[512];
            var nb = Encoding.UTF8.GetBytes(name);
            Array.Copy(nb, h, Math.Min(100, nb.Length));
            Oct(h, 100, 8, type == '5' ? 0x1ED /*0755*/ : 0x1A4 /*0644*/);
            Oct(h, 108, 8, 0); Oct(h, 116, 8, 0);
            Oct(h, 124, 12, size); Oct(h, 136, 12, mtime);
            h[156] = (byte)type;
            var magic = Encoding.ASCII.GetBytes("ustar  \0");
            Array.Copy(magic, 0, h, 257, 8);
            for (int i = 148; i < 156; i++) h[i] = (byte)' ';
            long sum = 0; foreach (var b in h) sum += b;
            var cs = Convert.ToString(sum, 8).PadLeft(6, '0');
            for (int i = 0; i < 6; i++) h[148 + i] = (byte)cs[i];
            h[154] = 0; h[155] = (byte)' ';
            return h;
        }
        public static void Header(Stream o, string name, long size, long mtime, bool dir)
        {
            var nb = Encoding.UTF8.GetBytes(name);
            if (nb.Length > 99)
            {
                // GNU 긴 이름: ././@LongLink 항목에 이름을 먼저
                var l = Block("././@LongLink", nb.Length + 1, 0, 'L');
                o.Write(l, 0, 512);
                o.Write(nb, 0, nb.Length); o.WriteByte(0);
                Pad(o, nb.Length + 1);
            }
            var h = Block(name, dir ? 0 : size, mtime, dir ? '5' : '0');
            o.Write(h, 0, 512);
        }
        static readonly byte[] Zero = new byte[1024];
        public static void Pad(Stream o, long size) { int r = (int)(size % 512); if (r != 0) o.Write(Zero, 0, 512 - r); }
        public static void End(Stream o) { o.Write(Zero, 0, 1024); var rec = new byte[10240]; o.Write(rec, 0, rec.Length); }   // 끝 표시 + 남는 레코드 (읽는 쪽이 끝을 확실히 보게)

        static bool Full(Stream s, byte[] b, int n)
        {
            int got = 0;
            while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) return got == 0 ? false : throw new EndOfStreamException(); got += r; }
            return true;
        }
        static long ParseNum(byte[] h, int off, int len)
        {
            if ((h[off] & 0x80) != 0) { long v = 0; for (int i = 1; i < len; i++) v = (v << 8) | h[off + i]; return v; }
            long n = 0; bool dig = false;
            for (int i = off; i < off + len; i++)
            {
                byte c = h[i];
                if (c >= '0' && c <= '7') { n = n * 8 + (c - '0'); dig = true; }
                else if (c == ' ' && !dig) continue;
                else break;
            }
            return n;
        }

        /// <summary>tar 흐름을 dest 아래에 풂 (경로가 dest 밖으로 나가면 건너뜀)</summary>
        public static void Extract(Stream s, string dest, Job job)
        {
            var h = new byte[512]; var buf = new byte[1 << 20];
            string longName = null;
            string root = Path.GetFullPath(dest).TrimEnd('\\') + "\\";
            while (Full(s, h, 512))
            {
                if (h.All(b => b == 0)) break;
                char type = (char)h[156];
                long size = ParseNum(h, 124, 12), mtime = ParseNum(h, 136, 12);
                string name = longName ?? Encoding.UTF8.GetString(h, 0, Array.IndexOf(h, (byte)0) is int z && z >= 0 && z < 100 ? z : 100);
                // ustar prefix (155바이트)
                if (longName == null && h[345] != 0) { int pz = Array.IndexOf(h, (byte)0, 345); string pre = Encoding.UTF8.GetString(h, 345, (pz < 0 || pz > 500 ? 500 : pz) - 345); if (pre.Length > 0) name = pre + "/" + name; }
                longName = null;
                if (type == 'L' || type == 'x')
                {
                    var data = new byte[size]; Full(s, data, (int)size); Skip(s, (512 - size % 512) % 512);
                    string txt = Encoding.UTF8.GetString(data);
                    if (type == 'L') longName = txt.TrimEnd('\0');
                    else foreach (var line in txt.Split('\n')) { int sp = line.IndexOf(' '); if (sp > 0 && line.Substring(sp + 1).StartsWith("path=")) longName = line.Substring(sp + 6); }
                    continue;
                }
                string local = Path.GetFullPath(Path.Combine(dest, name.TrimEnd('/').Replace('/', '\\')));
                bool safe = local.StartsWith(root, StringComparison.OrdinalIgnoreCase);
                if (type == '5') { if (safe) Directory.CreateDirectory(local); continue; }
                if (type != '0' && type != '\0' && type != '7') { Skip(s, size + (512 - size % 512) % 512); continue; }
                job.Wait();
                job.Current = local;
                if (!safe) { Skip(s, size + (512 - size % 512) % 512); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(local));
                if (File.Exists(local)) File.SetAttributes(local, FileAttributes.Normal);
                string part = File.Exists(local) ? local + ".mapnow~" : local; bool whole = false; try
                {
                using (var f = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    if (size > 0) f.SetLength(size);
                    long left = size;
                    while (left > 0)
                    {
                        int r = s.Read(buf, 0, (int)Math.Min(buf.Length, left));
                        if (r <= 0) throw new EndOfStreamException();
                        f.Write(buf, 0, r); left -= r;
                        Interlocked.Add(ref job.DoneBytes, r); Interlocked.Add(ref job.CopiedBytes, r); Interlocked.Add(ref job.Work, r);
                        if (job.Canceled) throw new OperationCanceledException();
                    }
                }
                whole = true; if (part != local && !Native.MoveFileExW(Native.L(part), Native.L(local), Native.MOVEFILE_REPLACE_EXISTING)) { whole = false; throw Native.Err(null, local); }
                }
                finally { if (!whole) try { File.Delete(part); } catch { } }   // 반만 받은 것은 남기지 않고, 있던 파일은 그대로
                try { if (mtime > 0) File.SetLastWriteTimeUtc(local, new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(mtime)); } catch { }
                Skip(s, (512 - size % 512) % 512);
                Interlocked.Increment(ref job.DoneFiles);
            }
            while (s.Read(buf, 0, buf.Length) > 0) { }   // 끝 표시 뒤의 채움까지 읽음: 남기면 보내는 쪽이 끝나지 못함
        }
        static void Skip(Stream s, long n) { var b = new byte[Math.Min(n, 65536)]; while (n > 0) { int r = s.Read(b, 0, (int)Math.Min(b.Length, n)); if (r <= 0) break; n -= r; } }
    }
}

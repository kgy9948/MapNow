// 명령줄: swifthaul copy | move | find | trash | disks | start | shell. 뜻 · 옵션 · 종료 코드는 Windows 판과 같음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MapNow.Find;
using NowKit;
using Index = MapNow.Find.Index;

namespace MapNow
{
    static class Commands
    {
        public static int? Run(string cmd, List<string> a)
        {
            try
            {
                switch (cmd)
                {
                    case "copy": case "cp": case "c": return Copy(a, OpKind.Copy); case "move": case "mv": case "m": return Copy(a, OpKind.Move); case "find": case "search": case "f": return Search_(a); case "disk": case "disks": return Disk(a); case "trash": return Trash(a); case "start": return Start(a); case "shell": return Shell_(a); default: return null;
                }
            }
            catch (OperationCanceledException) { Cli.ProgressEnd(); Cli.Err("취소했습니다"); return 130; }
            catch (Exception ex) { Cli.ProgressEnd(); Cli.Err(I18n.T(Nix.Say(ex))); return 1; }
        }
        public static readonly string[] Help =
        {
            "copy <원본>... <대상 폴더> [옵션]", "복사 — 원본(파일 · 폴더)을 대상 폴더 안으로", "move <원본>... <대상 폴더> [옵션]", "이동 — 같은 디스크면 이름만 바꿔 바로 끝남", "  --verify [--hash xxhash|crc32]", "다 쓴 뒤 디스크에서 다시 읽어 원본 해시와 비교", "  --overwrite | --skip | --newer | --rename | --changed", "같은 이름이 있을 때 (기본: 물어보기, -y = 덮어쓰기, 입력이 없으면 건너뛰기)",
            "  --mirror [--purge]", "대상을 원본과 똑같이 (바뀐 것만 복사 + 원본에 없는 것은 휴지통으로, 휴지통이 없는 곳이면 그대로 둠. --purge 는 바로 지움)", "  -t <작업자 수>  --buf <MB>  -x <패턴>  --retries <횟수>", "성능 (기본: 디스크를 보고 자동) · 빼기(* ?) · 다시 시도", "  --owner  --no-times  --no-attrs  --no-xattrs", "주인 · 그룹까지 · 시간 · 권한 · 태그(확장 속성) 보존 끄기", "  --limit <MB/s>  --low  --eject", "속도 제한 · 뒤에서 조용히 · 끝나면 USB 꺼내기",
            "find <찾기 말> [옵션]", "이름으로 바로 찾기 (찾기 말은 Everything 과 같음)", "  -n <개수>  -o <건너뛸 개수>  -s <name|path|size|time|created|ext>  -desc", "개수 · 순서", "  -r  -i  -w  -p  -a  -path <폴더>  -parent <폴더>", "정규식 · 대소문자 구분 · 낱말 전체 · 경로까지 · 악센트 구분 · 그 폴더 안에서", "  -size  -dm  -count  -0", "크기 · 날짜도 보이기 · 개수만 · 이름 사이를 0 으로 (xargs -0)", "trash <파일>...", "휴지통으로 (휴지통이 없는 곳이면 지우지 않고 알림)", "disks", "연결된 디스크와 자동으로 고를 설정", "start search [찾기 말] | mv | command [폴더] | bar", "그 모드로 열기 (bar = 찾기 막대)", "shell on|off|status", "파일 관리자의 오른쪽 클릭 메뉴",
        };

        static int Copy(List<string> a, OpKind op)
        {
            var s = new JobSpec { Op = op }; s.Verify = Cli.Flag(a, "--verify"); if (Cli.Opt(a, "--hash") is { } hk) { s.HashKind = hk.ToLowerInvariant().StartsWith("crc") ? "crc32" : "xxhash"; s.Verify = true; } s.Mirror = Cli.Flag(a, "--mirror"); s.MirrorPurge = Cli.Flag(a, "--purge"); s.Acl = Cli.Flag(a, "--owner") | Cli.Flag(a, "--acl"); if (Cli.Flag(a, "--no-times")) s.Times = false; if (Cli.Flag(a, "--no-attrs")) s.Attrs = false; if (Cli.Flag(a, "--no-xattrs") | Cli.Flag(a, "--no-streams")) s.Streams = false;
            int N(string o, int min) { var v = Cli.Opt(a, o); if (v == null) return -1; if (!int.TryParse(v, out int n) || n < min) throw new ArgumentException(I18n.F("수가 아닙니다: {0}", o + " " + v)); return n; }
            s.Threads = Math.Max(0, N("-t", 1)); s.BufMB = Math.Max(0, N("--buf", 1)); if (N("--retries", 0) is >= 0 and var r) s.Retries = r; s.LimitMBps = Math.Max(0, N("--limit", 1)); s.Quiet = Cli.Flag(a, "--low"); s.Eject = Cli.Flag(a, "--eject"); for (string x; (x = Cli.Opt(a, "-x")) != null;) s.Exclude.Add(x);
            s.Conflict = Cli.Flag(a, "--overwrite") ? Conflict.Overwrite : Cli.Flag(a, "--skip") ? Conflict.Skip : Cli.Flag(a, "--newer") ? Conflict.Newer : Cli.Flag(a, "--rename") ? Conflict.Rename : Cli.Flag(a, "--changed") ? Conflict.Changed : Cli.Yes ? Conflict.Overwrite : Conflict.Ask; if (s.Mirror && s.Conflict == Conflict.Ask) s.Conflict = Conflict.Changed;
            if (s.Mirror && op == OpKind.Move) { Cli.Err("--mirror 는 copy 에서만 쓸 수 있습니다."); return 2; } if (a.FirstOrDefault(x => x.StartsWith("--")) is { } un && Nix.Stat(un) == null) { Cli.Err(I18n.F("모르는 옵션: {0}", un)); return 2; } if (a.Count < 2) { Cli.Err("원본과 대상 폴더를 주세요. 예: swifthaul copy ~/사진 /media/usb/백업"); return 2; }
            s.Dest = Path.GetFullPath(a[^1]); foreach (var p in a.Take(a.Count - 1)) s.Sources.Add(Path.GetFullPath(p)); var no = s.Sources.Where(p => Nix.Stat(p) == null).ToList(); if (no.Count > 0) { Cli.Err(I18n.F("찾을 수 없음: {0}", string.Join(", ", no))); return 2; }
            if (s.Mirror && s.MirrorPurge && !Cli.Yes && !Cli.Confirm(I18n.T("--purge: 대상에만 있는 파일을 휴지통을 거치지 않고 바로 지웁니다. 계속할까요?"))) return 1;
            var job = new Job(s); bool talk = !Console.IsInputRedirected && !Cli.Quiet; job.Ask = (j, ci) =>
            {
                if (!talk) return (ConflictChoice.Skip, false); Cli.ProgressEnd(); Console.Error.WriteLine(I18n.F("이미 있음: {0}", ci.Dst)); Console.Error.WriteLine(I18n.F("  원본 {0} · {1}   대상 {2} · {3}", Kit.Size(ci.Item.Size), ci.SrcTime.ToString("yyyy-MM-dd HH:mm:ss"), Kit.Size(ci.DstSize), ci.DstTime.ToString("yyyy-MM-dd HH:mm:ss"))); Console.Error.Write(I18n.T("  [o] 덮어쓰기  [s] 건너뛰기  [r] 이름 바꾸기  [n] 새것만  [c] 취소   (대문자 = 모두에 적용) > "));
                string l = (Console.ReadLine() ?? "s").Trim(); bool all = l.Length > 0 && char.IsUpper(l[0]); return l.ToLowerInvariant() switch { "o" => (ConflictChoice.Overwrite, all), "r" => (ConflictChoice.Rename, all), "n" => (ConflictChoice.Newer, all), "c" => (ConflictChoice.Cancel, false), _ => (ConflictChoice.Skip, all) };
            };
            job.Confirm = (j, m) => Cli.Yes || talk && Cli.Confirm(m); Console.CancelKeyPress += (o, e) => { e.Cancel = true; job.Cancel(); }; using var term = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; job.Cancel(); }); var th = new Thread(() => Engine.Run(job)) { IsBackground = true }; th.Start(); string verb = I18n.T(op == OpKind.Move ? "이동" : "복사");
            while (!th.Join(250)) { if (Cli.Quiet || Cli.Json) continue; double spd = Speed(job); Cli.Progress(I18n.F("{0} {1}%  {2}/{3}  {4}/s  {5}  {6}", verb, (job.WorkTotal > 0 ? job.Work * 100.0 / job.WorkTotal : 0).ToString("0.0"), Kit.Size(job.DoneBytes), Kit.Size(job.TotalBytes) + (job.ScanDone ? "" : "+"), Kit.Size(spd), job.ScanDone && spd > 0 && job.WorkTotal > job.Work ? Eta((job.WorkTotal - job.Work) / spd) : "", job.Current is { } cur ? Path.GetFileName(cur) : "")); }
            Cli.ProgressEnd(); double sec = Math.Max(0.001, job.Elapsed.TotalSeconds); if (Cli.Json) Cli.JsonOut(MiniJson.O("state", job.State.ToString().ToLowerInvariant(), "files", job.DoneFiles, "bytes", job.CopiedBytes, "total", job.TotalBytes, "skipped", job.SkippedFiles, "renamed", job.Renamed, "seconds", Math.Round(sec, 3), "mbps", Math.Round(job.CopiedBytes / 1048576.0 / sec, 1), "plan", job.Plan, "verified", s.Verify, "failed", job.Failed.Select(f => (object)MiniJson.O("path", f.Src, "error", f.Error)).ToList(), "notes", job.Notes.Cast<object>().ToList(), "message", job.Message));
            else
            {
                foreach (var f in job.Failed.Take(30)) Cli.Err("! " + f.Src + " — " + f.Error); if (job.Failed.Count > 30) Cli.Err(I18n.F("… 실패 {0}개 더", job.Failed.Count - 30)); foreach (var n in job.Notes.Take(10)) Cli.Out("· " + n); if (job.Message != null) Cli.Err(job.Message);
                Cli.Out(I18n.F("{0}: 파일 {1}개 · {2} · {3}초 ({4} MB/s){5}{6}{7}", verb, job.DoneFiles.ToString("N0"), Kit.Size(job.CopiedBytes), sec.ToString("0.00"), (job.CopiedBytes / 1048576.0 / sec).ToString("0"), job.SkippedFiles > 0 ? I18n.F(" · 건너뜀 {0}개", job.SkippedFiles) : "", job.Renamed > 0 ? I18n.F(" · 이름만 바꿈 {0}개", job.Renamed) : "", s.Verify && job.Failed.Count == 0 && job.State == JobState.Done ? " · " + I18n.T("검증 통과") : "")); Cli.Out("  " + job.Plan);
            }
            return job.State == JobState.Canceled ? 130 : job.Failed.Count > 0 || job.State == JobState.Failed ? 3 : 0;
        }
        public static double Speed(Job j) { lock (j.Speeds) { int n = Math.Min(6, j.Speeds.Count); double t = j.Elapsed.TotalSeconds, avg = t > 0.2 ? j.CopiedBytes / t : 0; if (n == 0) return avg; double s = 0; for (int i = j.Speeds.Count - n; i < j.Speeds.Count; i++) s += j.Speeds[i]; return avg > 0 ? s / n * 0.6 + avg * 0.4 : s / n; } }
        public static string Eta(double s) => double.IsNaN(s) || double.IsInfinity(s) || s < 0 ? "" : s < 60 ? I18n.F("{0}초 남음", (int)Math.Ceiling(s)) : s < 3600 ? I18n.F("{0}분 {1}초 남음", (int)(s / 60), (int)(s % 60)) : I18n.F("{0}시간 {1}분 남음", (int)(s / 3600), (int)(s % 3600 / 60));

        /// <summary>종료 코드: 0 찾음 · 1 없음 · 2 잘못된 말</summary>
        static int Search_(List<string> a)
        {
            var o = new QOpt { Keyboard = false }; var q = new List<string>(); int n = int.MaxValue, skip = 0; string sort = "name"; bool? desc = null; bool count = false, size = false, dm = false, zero = false, raw = false; string Quote(string p) => "\"" + Path.GetFullPath(p) + "\""; for (int i = 0; i < a.Count; i++)
            {
                string s = a[i]; string Next() { if (i + 1 >= a.Count) throw new ArgumentException(I18n.F("모르는 옵션: {0}", s)); return a[++i]; } if (raw || s.Length < 2 || s[0] != '-') { q.Add(s); continue; } switch (s.TrimStart('-').ToLowerInvariant())
                {
                    case "": raw = true; break; case "n": if (!int.TryParse(Next(), out n) || n < 0) { Cli.Err(I18n.F("모르는 옵션: {0}", s + " " + a[i])); return 2; } break; case "o": case "offset": if (!int.TryParse(Next(), out skip) || skip < 0) { Cli.Err(I18n.F("모르는 옵션: {0}", s + " " + a[i])); return 2; } break; case "s": case "sort": sort = Next().ToLowerInvariant() switch { "path" or "p" => "path", "size" => "size", "time" or "dm" or "date" => "time", "created" or "dc" => "created", "ext" or "type" => "ext", "runs" => "runs", _ => "name" }; break;
                    case "desc": desc = true; break; case "asc": desc = false; break; case "r": case "regex": o.Regex = true; break; case "i": case "case": o.Case = true; break; case "w": o.Word = true; break; case "p": o.Path = true; break; case "a": o.Marks = true; break; case "path": q.Insert(0, "under:" + Quote(Next())); break; case "parent": q.Insert(0, "parent:" + Quote(Next())); break; case "size": size = true; break; case "dm": dm = true; break; case "count": count = true; break; case "0": zero = true; break; default: Cli.Err(I18n.F("모르는 옵션: {0}", s)); return 2;
                }
            }
            if (q.Count == 0) { Cli.Err("찾을 말을 주세요. 예: swifthaul find \"사진 *.jpg\" -n 20"); return 2; } string text; if (o.Regex) { var rest = q.Where(z => z.StartsWith("under:") || z.StartsWith("parent:")).ToList(); text = string.Join(" ", rest) + " regex:\"" + string.Join(" ", q.Except(rest)) + "\""; o.Regex = false; } else text = string.Join(" ", q);
            var h = Hub.Once(k => { if (!Cli.Quiet && !Cli.Json) Cli.Progress(I18n.F("처음 읽는 중… {0}개", k.ToString("N0"))); }); Cli.ProgressEnd(); Result r; try { r = h.Find(text, o, null, sort, desc ?? sort is "size" or "time" or "created", default); } catch (QueryError ex) { Cli.Err(ex.Message); return 2; }
            if (count) { if (Cli.Json) Cli.JsonOut(MiniJson.O("count", r.Ids.Length)); else Console.WriteLine(r.Ids.Length); return r.Ids.Length > 0 ? 0 : 1; } var X = h.X; var l = r.Ids.Skip(skip).Take(n); if (Cli.Json) { Cli.JsonOut(l.Select(e => (object)MiniJson.O("path", X.OnDisk(e), "dir", X.IsDir(e), "size", X.Size(e), "modified", Index.Time(X.Written(e)).ToString("yyyy-MM-ddTHH:mm:ss"))).ToList()); return r.Ids.Length > 0 ? 0 : 1; }
            var b = new StringBuilder(); foreach (var e in l) { if (size) b.Append((X.IsDir(e) ? "" : X.Size(e).ToString()).PadLeft(14)).Append(' '); if (dm) b.Append(Index.Time(X.Written(e)).ToString("yyyy-MM-dd HH:mm")).Append(' '); b.Append(X.OnDisk(e)).Append(zero ? '\0' : '\n'); if (b.Length > 1 << 16) { Console.Out.Write(b); b.Clear(); } } Console.Out.Write(b); return r.Ids.Length > 0 ? 0 : 1;
        }

        static int Disk(List<string> a)
        {
            var l = a.Count == 0 ? Disks.Shown() : a.Select(p => Disks.Of(Path.GetFullPath(p))).ToList(); if (Cli.Json) { Cli.JsonOut(l.Select(m => (object)MiniJson.O("path", m.At, "kind", m.Kind.ToString().ToLowerInvariant(), "fs", m.Fs, "device", m.Source, "free", Disks.Free(m.At))).ToList()); return 0; }
            Cli.Table(new[] { "경로", "종류", "파일 시스템", "장치", "남은 공간" }, l.Select(m => (IList<string>)new[] { m.At, Engine.Tuning.K(m.Kind), m.Fs, m.Source, Disks.Free(m.At) is >= 0 and var f ? Kit.Size(f) : "" })); if (a.Count == 2) Cli.Out(I18n.T("자동 설정") + ": " + Engine.Tune(new JobSpec { Sources = { Path.GetFullPath(a[0]) }, Dest = Path.GetFullPath(a[1]) })); return 0;
        }
        static int Trash(List<string> a)
        {
            if (a.Count == 0) { Cli.Err("휴지통으로 보낼 파일을 주세요."); return 2; } var sent = new List<(string, string)>(); var e = Bin.Recycle(a.Select(Path.GetFullPath), sent); foreach (var x in e) Cli.Err("! " + x); if (Cli.Json) Cli.JsonOut(MiniJson.O("trashed", sent.Count, "failed", e.Cast<object>().ToList())); else Cli.Out(I18n.F("휴지통으로 {0}개", sent.Count)); return e.Count > 0 ? 3 : 0;
        }
        static int Start(List<string> a)
        {
            string id = a.FirstOrDefault()?.ToLowerInvariant() ?? "command"; string v = id switch { "search" or "swiftsearch" => "--search", "mv" or "swiftmv" => "--mv", "command" or "swiftcommand" => "--command", "bar" => "--bar", _ => null }; if (v == null) { Cli.Err("모드를 주세요: search · mv · command · bar"); return 2; } return Kit.Spawn(Kit.LaunchPath, a.Skip(1).Select(x => id == "command" ? Path.GetFullPath(x) : x).Prepend(v).ToArray()) ? 0 : 1;
        }
        static int Shell_(List<string> a)
        {
            string s = a.FirstOrDefault()?.ToLowerInvariant() ?? "status"; if (s is "on" or "off") Menu.On = s == "on"; else if (s != "status") { Cli.Err(I18n.F("알 수 없는 명령: {0}", s)); return 2; } Cli.Out(I18n.T("오른쪽 클릭 메뉴") + ": " + I18n.T(Menu.On ? "켜짐" : "꺼짐")); return s == "status" && !Menu.On ? 1 : 0;
        }
    }

    /// <summary>파일 관리자의 오른쪽 클릭 메뉴</summary>
    static class Menu
    {
        static List<FmItem> Items() => new() { new() { Id = "copy", Text = "SwiftHaul 로 복사…", Args = new[] { "--copy-to" } }, new() { Id = "move", Text = "SwiftHaul 로 이동…", Args = new[] { "--move-to" } }, new() { Id = "open", Text = "SwiftCommand 에서 열기", Args = new[] { "--command" }, Main = false } };
        public static bool On { get => Kit.GetBool("shell.menu", false); set { Kit.Set("shell.menu", value); FileMenu.Set(value, Items(), new string[0], new string[0]); } }
        public static void Refresh() { string now = Kit.LaunchPath + "|" + I18n.En + "|" + Kit.Version + "|" + string.Join(",", FileMenu.Found); if (!On || Kit.Get("shell.at") == now) return; try { FileMenu.Set(true, Items(), new string[0], new string[0]); Kit.Set("shell.at", now); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Kit.Log("파일 관리자 메뉴 갱신 실패: " + ex.Message); } }
    }
}

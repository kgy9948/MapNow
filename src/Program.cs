using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using MapNow.Find;

namespace MapNow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "SwiftHaul", OldNames = new[] { "MapNow" }, Repo = "kgy9948/SwiftHaul", Brand = Color.FromArgb(0x0A, 0x6F, 0xB8), BrandDark = Color.FromArgb(0x2A, 0x99, 0xEA),
                DescKo = "탐색기보다 빠른 파일 복사 · 이동", DescEn = "Fast file copy and move",
                UpdateKo = "복사 · 이동이 모두 끝난 뒤에 설치합니다. 작업이 남아 있으면 시작하지 않습니다.",
                UpdateEn = "This installs only after every copy and move has finished. It will not start while jobs remain.",
                NeedsAdmin = false, ExtraThemes = false, Cli = true, TrayArg = "--tray",
                Auto = new AutoStartSpec { Modes = new[] { "normal" }, Notes = new Dictionary<string, string> { ["normal"] = "로그인하면 창 없이 알림 영역에서 기다립니다. 찾기 단축키를 바로 쓸 수 있습니다." }, NoAdmin = "SwiftHaul 은 관리자 권한으로 저절로 켜지지 않습니다. 모든 폴더의 빠른 색인은 설정 › 찾기 색인 의 색인 서비스가 맡습니다." },
            };
            if (AutoStart.Handle(args, out int ac)) return ac;
            if (Updater.HandleApplyUpdate(args)) return 0;
            if (args.Length >= 2 && args[0] == "--shot-setup") { SetupWizard.Shot(args); return 0; }
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.Demo(); return new MainForm(null); }); return 0; }
            if (args.Length > 0 && args[0] == "--preview-host") return PreviewHost.Run(args);
            if (args.Length > 0 && args[0].StartsWith("--index-")) return ServiceSetup.Admin(args);
            if (args.Length > 0 && args[0] == "--win11-trust") return Win11Menu.TrustCli(true);
            if (args.Length > 0 && args[0] == "--win11-untrust") return Win11Menu.TrustCli(false);
            if (args.Length > 0 && args[0] == "--unregister")
            {
                Shell.RemoveAll(); Modes.RemoveLinks(); AutoStart.RemoveRun(); FolderHandler.Remove(); ServiceSetup.RemoveWithApp();
                try { Win11Menu.Apply(false, false); if (Kit.IsAdmin) Win11Menu.TrustCli(false); } catch { }
                return 0;
            }
            if (args.Length > 0 && (args[0] == "--copy-to" || args[0] == "--move-to" || args[0] == "--sendto" || args[0] == "--paste" || args[0] == "--drop")) return Verb(args[0], args.Skip(1).ToList());
            if (args.Length > 0 && args[0] == "--fm-admin") return Links.Admin(args);
            if (args.Length > 0 && args[0] == "open") return Verb("open", args.Skip(1).ToList());
            if (args.Length > 0 && !args[0].StartsWith("--")) return CliMain(args);
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?")) return CliMain(new[] { "help" });
            var auto = AutoStart.Begin(args); bool back = auto != null && !auto.Window || args.Contains("--tray"); var want = Modes.All.FirstOrDefault(m => args.Contains(m.Arg)); Dictionary<string, object> first = null;
            if (want != null) { int i = Array.IndexOf(args, want.Arg); first = MiniJson.O("op", "mode", "mode", want.Id, "text", string.Join(" ", args.Skip(i + 1).Where(x => !x.StartsWith("--")))); }
            if (args.Contains("--bar")) first = MiniJson.O("op", "bar");
            if (first == null && back && Shell.SendToRunning(MiniJson.O("op", "nop"))) return 0; if (first != null) { first["id"] = Guid.NewGuid().ToString("N"); if (Shell.SendToRunning(first)) return 0; }
            if (!Kit.SingleInstance()) return 0;
            SetupWizard.MarkExistingUser();
            Shell.Refresh();
            Shell.Sync();
            System.Threading.Tasks.Task.Run(() => { if (App.Test.Length == 0) { Win11Menu.Sync(); try { FolderHandler.Sync(Kit.ExePath); } catch (Exception ex) { Kit.Log("폴더 열기: " + ex.Message); } } });   // Windows 11 기본 메뉴: 업데이트로 판이 바뀌었으면 다시 등록 (UAC 없이)
            Kit.RunGui(() => new Host(first, back));
            return Kit.ExitCode;
        }

        static void Gui()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            I18n.Init(Kit.Get("lang", "auto"));
            Kit.ApplyTheme();
        }

        // ═══════════ 탐색기에서 ═══════════
        static int Verb(string verb, List<string> a)
        {
            Dictionary<string, object> req;
            try
            {
                if (verb == "--paste")
                {
                    string dest = a.FirstOrDefault();
                    if (string.IsNullOrEmpty(dest)) return 2;
                    var (files, move) = ClipFiles();
                    if (files.Count == 0) { Gui(); Dialogs.Info(null, I18n.T("클립보드에 복사하거나 잘라 낸 파일이 없습니다.\n탐색기에서 파일을 복사(Ctrl+C) · 잘라내기(Ctrl+X) 한 뒤 다시 해 보세요."), "SwiftHaul"); return 1; }
                    if (move) try { Clipboard.Clear(); } catch { }   // 잘라내기는 한 번만 붙여넣음 (탐색기와 같게)
                    req = MiniJson.O("op", move ? "move" : "copy", "src", files.Cast<object>().ToList(), "dest", dest);
                }
                else if (verb == "open" && a.Count > 0 && a[0].EndsWith("\"")) return Verb(verb, new[] { a[0].TrimEnd('"') + "\\" }.Concat(a.Skip(1)).ToList());   // "C:\" 처럼 역빗금으로 끝나는 따옴표
                else if (verb == "open") req = MiniJson.O("op", "open", "dest", a.Count == 0 ? "" : Vfs.KindOf(a[0]) == Place.Local ? Path.GetFullPath(a[0]) : a[0], "dest2", a.Count > 1 ? Vfs.KindOf(a[1]) == Place.Local ? Path.GetFullPath(a[1]) : a[1] : null);
                else if (verb == "--drop")
                {
                    // MapNowShell.dll 이 부름: --drop copy|move <대상 폴더> @목록파일
                    if (a.Count < 3) return 2;
                    string list = a[2].TrimStart('@');
                    var files = File.ReadAllLines(list, System.Text.Encoding.Unicode).Where(x => x.Trim().Length > 0).ToList();
                    try { File.Delete(list); } catch { }
                    req = MiniJson.O("op", a[0] == "move" ? "move" : "copy", "src", files.Cast<object>().ToList(), "dest", a[1], "from", "drop");
                }
                else
                {
                    var paths = Shell.Collect(verb, a);
                    if (paths == null || paths.Count == 0) return 0;   // 다른 MapNow 가 모아서 처리
                    req = MiniJson.O("op", verb == "--copy-to" ? "copy" : verb == "--move-to" ? "move" : "ask", "src", paths.Cast<object>().ToList());
                }
            }
            catch (Exception ex) { Kit.Log("메뉴 작업 실패: " + ex); Gui(); Dialogs.Error(null, ex.Message); return 1; }

            // 켜진 MapNow 가 있으면 그 대기열로
            req["id"] = Guid.NewGuid().ToString("N");
            for (int i = 0; i < 15; i++)
            {
                if (Shell.SendToRunning(req)) return 0;
                if (Kit.SingleInstance())
                {
                    SetupWizard.MarkExistingUser();
                    Shell.Refresh();
                    Kit.RunGui(() => new Host(req, false));
                    return 0;
                }
                Thread.Sleep(200);   // 다른 MapNow 가 막 켜지는 중
            }
            return 1;
        }

        /// <summary>클립보드의 파일 목록과 잘라내기 여부 (Preferred DropEffect = 2)</summary>
        static (List<string>, bool) ClipFiles()
        {
            var files = new List<string>(); bool move = false;
            for (int t = 0; t < 5; t++)
            {
                try
                {
                    var d = Clipboard.GetDataObject();
                    if (d != null && d.GetDataPresent(DataFormats.FileDrop))
                        files = ((string[])d.GetData(DataFormats.FileDrop)).ToList();
                    else if (d != null && d.GetData("Shell IDList Array") is MemoryStream ids)
                        files = Device.FromIdList(ids.ToArray());   // 휴대폰 안에서 복사한 항목 (드라이브 문자 없음)
                    if (files.Count > 0 && d.GetData("Preferred DropEffect") is MemoryStream ms && ms.Length >= 4) { var b = new byte[4]; ms.Read(b, 0, 4); move = (BitConverter.ToInt32(b, 0) & 2) != 0; }
                    break;
                }
                catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(100); }
            }
            return (files, move);
        }

        // ═══════════ CLI ═══════════
        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv);
            string cmd = a[0].ToLowerInvariant(); a.RemoveAt(0);
            try
            {
                switch (cmd)
                {
                    case "copy": case "cp": case "c": return CopyCmd(a, OpKind.Copy);
                    case "move": case "mv": case "m": return CopyCmd(a, OpKind.Move);
                    case "disk": case "disks": return DiskCmd(a);
                    case "devices": case "device": return DevicesCmd();
                    case "shell": return ShellCmd(a);
                    case "find": case "search": case "f": return FindCli.Run(a);
                    case "start": return StartCmd(a);
                    case "autostart": return AutoStart.Cli(a);
                    case "update": return Updater.Command(a);
                    case "version": Cli.Out("SwiftHaul " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (OperationCanceledException) { Cli.ProgressEnd(); Cli.Err(I18n.T("취소했습니다")); return 130; }
            catch (Exception ex) { Cli.ProgressEnd(); Cli.Err(ex.GetBaseException().Message); return 1; }
        }

        static void Help()
        {
            Cli.Out("SwiftHaul " + Kit.Version + " — " + I18n.T("탐색기보다 빠른 파일 복사 · 이동"));
            Cli.Out("");
            Cli.Out(I18n.T("사용법: swifthaul <명령> [옵션] [--json] [-q] [-y]"));
            Cli.Out("");
            foreach (var (u, d) in new[] {
                ("copy <원본>... <대상 폴더> [옵션]", "복사 — 원본(파일 · 폴더)을 대상 폴더 안으로"),
                ("move <원본>... <대상 폴더> [옵션]", "이동 — 같은 디스크면 이름만 바꿔 바로 끝남"),
                ("  --verify [--hash xxhash|crc32]", "다 쓴 뒤 디스크에서 다시 읽어 원본 해시와 비교"),
                ("  --overwrite | --skip | --newer | --rename | --changed", "같은 이름이 있을 때 (기본: 물어보기, -y = 덮어쓰기, 입력이 없으면 건너뛰기)"),
                ("  --mirror [--purge]", "대상을 원본과 똑같이 (바뀐 것만 복사 + 원본에 없는 것은 휴지통으로, 휴지통이 없는 곳이면 그대로 둠. --purge 는 바로 지움)"),
                ("  -t <작업자 수>  --buf <MB>  --buffered | --unbuffered", "성능 (기본: 디스크 종류(SSD · HDD · 네트워크)를 보고 자동)"),
                ("  -x <패턴>  --retries <횟수>  --acl  --no-times  --no-attrs  --no-streams", "빼기(* ?) · 다시 시도 · 권한(ACL) 복사 · 시간 · 속성 · 추가 데이터 흐름(ADS) 보존 끄기"),
                ("  --limit <MB/s>  --quiet", "속도 제한 · 뒤에서 조용히 (다른 프로그램이 버벅이지 않게 우선순위 낮춤)"),
                ("  --eject", "다 끝나면 대상 USB · SD 카드를 안전하게 꺼내기"),
                ("  --streams <줄 수>  --mtp", "휴대폰 ADB 동시 줄 수 (기본 8) · ADB 대신 MTP 로"),
                ("devices", "USB · SD 카드와 휴대폰 · 기기(MTP) 목록 — 휴대폰은 mtp:기기\\저장소\\폴더 로 씀"),
                ("disk <경로>...", "디스크 종류 · 물리 디스크 번호 · 자동으로 고를 설정 보기"),
                (FindCli.Help[0], FindCli.Help[1]), (FindCli.Help[2], FindCli.Help[3]), (FindCli.Help[4], FindCli.Help[5]), (FindCli.Help[6], FindCli.Help[7]), (FindCli.Help[8], FindCli.Help[9]), (FindCli.Help[10], FindCli.Help[11]), (FindCli.Help[12], FindCli.Help[13]),
                ("start search [찾기 말] | mv | command | bar", "그 모드로 열기 (bar = 찾기 막대)"),
                ("open <폴더> [반대쪽 폴더]", "파일 화면(두 창)을 그 폴더로 열기"),
                ("shell on|off|status", "탐색기 오른쪽 클릭 · 보내기 · 오른쪽 끌기 메뉴"),
                ("version", "버전") })
            { Cli.Out("  " + I18n.T(u)); Cli.Out("      " + I18n.T(d)); }
            Cli.Out("");
            Cli.Out(I18n.T("예: swifthaul copy D:\\사진 E:\\백업 --verify   ·   swifthaul move *.iso E:\\이미지 --skip"));
            Cli.Out(I18n.T("    swifthaul copy D:\\음악 \"mtp:Galaxy S24\\내부 저장공간\\Music\"   ·   swifthaul copy \"mtp:Galaxy S24\\내부 저장공간\\DCIM\" D:\\사진"));
        }

        /// <summary>창을 그 모드로 (켜져 있으면 그 창을)</summary>
        static int StartCmd(List<string> a)
        {
            string id = a.FirstOrDefault()?.ToLowerInvariant() ?? ""; var m = Modes.Of(id) ?? Modes.All.FirstOrDefault(x => string.Equals(x.Name, id, StringComparison.OrdinalIgnoreCase)); if (m == null && id != "bar") { Cli.Err(I18n.T("모드를 주세요: search · mv · command · bar")); return 2; }
            using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Kit.ExePath, id == "bar" ? "--bar" : m.Arg + (a.Count > 1 ? " " + Kit.JoinArgs(a.Skip(1)) : "")) { UseShellExecute = false })) { } return 0;
        }

        static int DiskCmd(List<string> a)
        {
            bool argsGiven = a.Count > 0;
            if (a.Count == 0) a = DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.RootDirectory.FullName).ToList();
            var rows = new List<IList<string>>();
            foreach (var p in a)
            {
                var v = Native.Volume(Path.GetFullPath(p));
                rows.Add(new[] { p, v.Kind.ToString(), string.Join(",", v.Disks), v.FS, Kit.Size(Native.FreeSpace(p)) });
            }
            if (Cli.Json) { Cli.JsonOut(rows.Select(r => (object)MiniJson.O("path", r[0], "kind", r[1], "disks", r[2], "fs", r[3], "free", r[4])).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("경로"), I18n.T("종류"), I18n.T("디스크"), I18n.T("파일 시스템"), I18n.T("남은 공간") }, rows);
            if (a.Count == 2 && argsGiven) Cli.Out(I18n.T("자동 설정") + ": " + Engine.Tune(new JobSpec { Sources = { Path.GetFullPath(a[0]) }, Dest = Path.GetFullPath(a[1]) }));
            return 0;
        }

        static int DevicesCmd()
        {
            var rem = Device.Removable(); var dev = Device.List();
            if (Cli.Json) { Cli.JsonOut(MiniJson.O("removable", rem.Select(d => (object)MiniJson.O("path", d.Name, "label", d.VolumeLabel, "fs", d.DriveFormat, "free", d.AvailableFreeSpace)).ToList(), "devices", dev.Cast<object>().ToList())); return 0; }
            Cli.Out(I18n.T("USB · SD 카드") + ":");
            if (rem.Count == 0) Cli.Out("  " + I18n.T("(없음)"));
            foreach (var d in rem) Cli.Out("  " + Device.DriveLabel(d));
            Cli.Out(I18n.T("휴대폰 · 기기 (MTP)") + ":");
            if (dev.Count == 0) Cli.Out("  " + I18n.T("(없음 — 휴대폰을 USB 로 연결하고 '파일 전송' 을 고르세요)"));
            foreach (var d in dev) Cli.Out("  " + d);
            Cli.Out(I18n.T("ADB (USB 디버깅)") + ":" + (Adb.Exe == null ? "  " + I18n.T("adb 없음") : ""));
            if (Adb.Exe != null)
            {
                var ads = Adb.Devices();
                if (ads.Count == 0) Cli.Out("  " + I18n.T("(없음)"));
                foreach (var d in ads) foreach (var (n, p) in Adb.Storages(d.Serial)) Cli.Out("  " + d.Model + " · " + n + "   adb:" + d.Serial + ":" + p);
            }
            return 0;
        }

        static int ShellCmd(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "status";
            if (sub == "status")
            {
                Cli.Out(I18n.T("오른쪽 클릭 메뉴") + ": " + I18n.T(Shell.MenuOn ? "켜짐" : "꺼짐"));
                Cli.Out(I18n.T("보내기") + ": " + I18n.T(Shell.SendToOn ? "켜짐" : "꺼짐"));
                Cli.Out(I18n.T("오른쪽 끌기 메뉴") + ": " + I18n.T(Shell.DllOn ? "켜짐" : "꺼짐"));
                Cli.Out(I18n.T("끌어서 놓기 대체") + ": " + I18n.T(Shell.DragDefaultOn ? "켜짐" : "꺼짐"));
                return Shell.MenuOn ? 0 : 1;
            }
            if (sub != "on" && sub != "off") { Cli.Err(I18n.F("알 수 없는 명령: {0}", a[0])); return 2; }
            bool on = sub == "on";
            Shell.PrefMenu = on; Shell.PrefSendTo = on; Shell.PrefDll = on;
            if (!on) Shell.PrefDragDefault = false;
            Cli.Out(I18n.T("탐색기 메뉴") + ": " + I18n.T(on ? "켜짐" : "꺼짐"));
            return 0;
        }

        static int CopyCmd(List<string> a, OpKind op)
        {
            var s = new JobSpec { Op = op };
            s.Verify = Cli.Flag(a, "--verify");
            string hk = Cli.Opt(a, "--hash"); if (hk != null) { s.HashKind = hk.ToLowerInvariant().StartsWith("crc") ? "crc32" : "xxhash"; s.Verify = true; }
            s.Mirror = Cli.Flag(a, "--mirror"); s.MirrorPurge = Cli.Flag(a, "--purge");
            s.Acl = Cli.Flag(a, "--acl");
            if (Cli.Flag(a, "--no-times")) s.Times = false;
            if (Cli.Flag(a, "--no-attrs")) s.Attrs = false;
            if (Cli.Flag(a, "--no-streams")) s.Streams = false;
            if (Cli.Flag(a, "--buffered")) s.NoBuffer = false;
            if (Cli.Flag(a, "--unbuffered")) s.NoBuffer = true;
            string th = Cli.Opt(a, "-t"), buf = Cli.Opt(a, "--buf"), rt = Cli.Opt(a, "--retries");
            if (th != null) s.Threads = Math.Max(1, int.Parse(th));
            if (buf != null) s.BufMB = Math.Max(1, int.Parse(buf));
            if (rt != null) s.Retries = Math.Max(0, int.Parse(rt));
            string lim = Cli.Opt(a, "--limit"); if (lim != null) s.LimitMBps = Math.Max(1, int.Parse(lim));
            s.Quiet = Cli.Flag(a, "--quiet");
            s.Eject = Cli.Flag(a, "--eject");
            string ns = Cli.Opt(a, "--streams"); if (ns != null) Adb.StreamsOverride = Math.Max(1, Math.Min(32, int.Parse(ns)));
            if (Cli.Flag(a, "--mtp")) Adb.ForceMtp = true;
            for (string x; (x = Cli.Opt(a, "-x")) != null;) s.Exclude.Add(x);
            s.Conflict = Cli.Flag(a, "--overwrite") ? Conflict.Overwrite : Cli.Flag(a, "--skip") ? Conflict.Skip : Cli.Flag(a, "--newer") ? Conflict.Newer : Cli.Flag(a, "--rename") ? Conflict.Rename : Cli.Flag(a, "--changed") ? Conflict.Changed : Cli.Yes ? Conflict.Overwrite : Conflict.Ask;
            if (s.Mirror && s.Conflict == Conflict.Ask) s.Conflict = Conflict.Changed;
            if (s.Mirror && op == OpKind.Move) { Cli.Err(I18n.T("--mirror 는 copy 에서만 쓸 수 있습니다.")); return 2; }
            if (a.Count < 2) { Cli.Err(I18n.T("원본과 대상 폴더를 주세요. 예: swifthaul copy D:\\사진 E:\\백업")); return 2; }
            s.Dest = Device.Is(a[a.Count - 1]) ? a[a.Count - 1] : Path.GetFullPath(a[a.Count - 1]);
            foreach (var p in a.Take(a.Count - 1))
            {
                if (Device.Is(p)) { s.Sources.Add(p); continue; }
                if (p.IndexOfAny(new[] { '*', '?' }) >= 0)
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(p)); string pat = Path.GetFileName(p);
                    var m = Directory.Exists(dir) ? Directory.GetFileSystemEntries(dir, pat) : new string[0];
                    if (m.Length == 0) { Cli.Err(I18n.F("찾을 수 없음: {0}", p)); return 2; }
                    s.Sources.AddRange(m);
                }
                else s.Sources.Add(Path.GetFullPath(p));
            }
            var missing = s.Sources.Where(p => !Device.Is(p) && !Native.Exists(p)).ToList();
            if (missing.Count > 0) { Cli.Err(I18n.F("찾을 수 없음: {0}", string.Join(", ", missing))); return 2; }
            if (s.Mirror && s.MirrorPurge && !Cli.Yes && !Cli.Confirm(I18n.T("--purge: 대상에만 있는 파일을 휴지통을 거치지 않고 바로 지웁니다. 계속할까요?"))) return 1;

            var job = new Job(s);
            bool interactive = !Console.IsInputRedirected && !Cli.Quiet;
            job.Ask = (j, ci) =>
            {
                if (!interactive) return (ConflictChoice.Skip, false);
                Cli.ProgressEnd();
                Console.Error.WriteLine(I18n.F("이미 있음: {0}", ci.Dst));
                Console.Error.WriteLine(I18n.F("  원본 {0} · {1}   대상 {2} · {3}", Kit.Size(ci.Item.Size), ci.SrcTime.ToString("yyyy-MM-dd HH:mm:ss"), Kit.Size(ci.DstSize), ci.DstTime.ToString("yyyy-MM-dd HH:mm:ss")));
                Console.Error.Write(I18n.T("  [o] 덮어쓰기  [s] 건너뛰기  [r] 이름 바꾸기  [n] 새것만  [c] 취소   (대문자 = 모두에 적용) > "));
                string l = Console.ReadLine() ?? "s"; l = l.Trim();
                bool all = l.Length > 0 && char.IsUpper(l[0]);
                switch (l.ToLowerInvariant()) { case "o": return (ConflictChoice.Overwrite, all); case "r": return (ConflictChoice.Rename, all); case "n": return (ConflictChoice.Newer, all); case "c": return (ConflictChoice.Cancel, false); default: return (ConflictChoice.Skip, all); }
            };
            job.Confirm = (j, m) => Cli.Yes || (interactive && Cli.Confirm(m));
            Console.CancelKeyPress += (o, e) => { e.Cancel = true; job.Cancel(); };
            var runner = new Thread(() => Engine.Run(job)) { IsBackground = true };
            runner.Start();
            while (!runner.Join(250))
            {
                if (Cli.Quiet || Cli.Json) continue;
                double pct = job.WorkTotal > 0 ? job.Work * 100.0 / job.WorkTotal : 0;
                double spd = Speed(job);
                string eta = job.ScanDone && spd > 0 && job.WorkTotal > job.Work ? Eta((job.WorkTotal - job.Work) / spd) : "";
                Cli.Progress(I18n.F("{0} {1}%  {2}/{3}  {4}/s  {5}  {6}", I18n.T(op == OpKind.Move ? "이동" : "복사"), pct.ToString("0.0"), Kit.Size(job.DoneBytes), Kit.Size(job.TotalBytes) + (job.ScanDone ? "" : "+"), Kit.Size(spd), eta, job.Current != null ? Path.GetFileName(job.Current) : ""));
            }
            Cli.ProgressEnd();
            double secs = Math.Max(0.001, job.Elapsed.TotalSeconds);
            if (Cli.Json)
            {
                Cli.JsonOut(MiniJson.O("state", job.State.ToString().ToLowerInvariant(), "files", job.DoneFiles, "bytes", job.CopiedBytes, "total", job.TotalBytes, "skipped", job.SkippedFiles, "renamed", job.Renamed,
                    "seconds", Math.Round(secs, 3), "mbps", Math.Round(job.CopiedBytes / 1048576.0 / secs, 1), "plan", job.Plan, "verified", s.Verify,
                    "failed", job.Failed.Select(f => (object)MiniJson.O("path", f.Src, "error", f.Error)).ToList(), "notes", job.Notes.Cast<object>().ToList(), "message", job.Message));
            }
            else
            {
                foreach (var f in job.Failed.Take(30)) Cli.Err("! " + f.Src + " — " + f.Error);
                if (job.Failed.Count > 30) Cli.Err(I18n.F("… 실패 {0}개 더", job.Failed.Count - 30));
                foreach (var n in job.Notes.Take(10)) Cli.Out("· " + n);
                if (job.Message != null) Cli.Err(job.Message);
                Cli.Out(I18n.F("{0}: 파일 {1}개 · {2} · {3}초 ({4} MB/s){5}{6}{7}", I18n.T(op == OpKind.Move ? "이동" : "복사"), job.DoneFiles.ToString("N0"), Kit.Size(job.CopiedBytes), secs.ToString("0.00"), (job.CopiedBytes / 1048576.0 / secs).ToString("0"),
                    job.SkippedFiles > 0 ? I18n.F(" · 건너뜀 {0}개", job.SkippedFiles) : "", job.Renamed > 0 ? I18n.F(" · 이름만 바꿈 {0}개", job.Renamed) : "", s.Verify && job.Failed.Count == 0 && job.State == JobState.Done ? " · " + I18n.T("검증 통과") : ""));
                if (!Cli.Quiet) Cli.Out("  " + job.Plan);
            }
            return job.State == JobState.Canceled ? 130 : job.Failed.Count > 0 || job.State == JobState.Failed ? 3 : 0;
        }

        /// <summary>최근 3초 평균 속도 (B/s)</summary>
        public static double Speed(Job j)
        {
            lock (j.Speeds)
            {
                int n = Math.Min(6, j.Speeds.Count);
                if (n == 0) return j.Elapsed.TotalSeconds > 0.2 ? j.CopiedBytes / j.Elapsed.TotalSeconds : 0;
                double s = 0; for (int i = j.Speeds.Count - n; i < j.Speeds.Count; i++) s += j.Speeds[i];
                // 짧은 흔들림보다 전체 평균을 섞어 남은 시간이 덜 출렁이게
                double avg = j.Elapsed.TotalSeconds > 0.5 ? j.CopiedBytes / j.Elapsed.TotalSeconds : 0;
                return avg > 0 ? (s / n) * 0.6 + avg * 0.4 : s / n;
            }
        }
        public static string Eta(double sec)
        {
            if (double.IsNaN(sec) || double.IsInfinity(sec) || sec < 0) return "";
            if (sec < 60) return I18n.F("{0}초 남음", (int)Math.Ceiling(sec));
            if (sec < 3600) return I18n.F("{0}분 {1}초 남음", (int)(sec / 60), (int)(sec % 60));
            return I18n.F("{0}시간 {1}분 남음", (int)(sec / 3600), (int)(sec % 3600 / 60));
        }
    }
}

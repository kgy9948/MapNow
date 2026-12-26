// 리눅스 엔진 시험. 앞의 열 가지는 Windows 1.8.1 에서 고친 '파일을 잃는 일' 이 리눅스에서도 일어나지 않는지
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using MapNow.Find;
using NowKit;

namespace MapNow
{
    static class LinuxTests
    {
        static int _ok, _bad; static string R; static readonly bool Root = Sys.Root;
        static void Eq<T>(string n, T a, T b) { if (EqualityComparer<T>.Default.Equals(a, b)) _ok++; else { _bad++; Console.WriteLine("  틀림 " + n + "\n    나온 것: " + a + "\n    바란 것: " + b); } }
        static int Main(string[] a)
        {
            R = Path.Combine(Path.GetTempPath(), "swift-" + Guid.NewGuid().ToString("N").Substring(0, 6)); Directory.CreateDirectory(R); foreach (var (k, v) in new[] { ("HOME", R + "/home"), ("XDG_DATA_HOME", R + "/home/data"), ("XDG_CONFIG_HOME", R + "/home/conf"), ("XDG_STATE_HOME", R + "/home/state"), ("XDG_CACHE_HOME", R + "/home/cache") }) { Environment.SetEnvironmentVariable(k, v); Directory.CreateDirectory(v); }
            Kit.Meta = new AppMeta { Name = "SwiftHaul", Repo = "x/x" }; I18n.Init("ko"); foreach (var m in typeof(LinuxTests).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Where(m => m.Name.StartsWith("T_") && (a.Length == 0 || a.Any(x => m.Name.Contains(x))))) { int b = _bad; var sw = Stopwatch.StartNew(); try { m.Invoke(null, null); } catch (Exception ex) { _bad++; Console.WriteLine("  예외 " + ex.GetBaseException()); } Console.WriteLine((_bad == b ? "됨   " : "실패 ") + m.Name + " " + sw.ElapsedMilliseconds + "ms"); }
            Console.WriteLine($"\n{_ok} ok, {_bad} failed"); try { Engine.DeleteTree(R); } catch (Exception ex) { Console.WriteLine(ex.Message); } return _bad > 0 ? 1 : 0;
        }
        static string D(string n) { string d = R + "/" + n; if (Nix.Stat(d) != null) Engine.DeleteTree(d); Directory.CreateDirectory(d); return d; }
        static void W(string p, string t) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, t); }
        static string T(string p) => File.Exists(p) ? File.ReadAllText(p) : "없음";
        static Job Go(JobSpec s) { var j = new Job(s); UndoLog.Watch(j); Engine.Run(j); return j; }
        static JobSpec S(OpKind op, string dest, Conflict c, params string[] src) => new() { Op = op, Dest = dest, Conflict = c, Sources = src.ToList(), Retries = 0 };
        static string Other => Environment.GetEnvironmentVariable("SWIFT_OTHER"); static string Fat => Environment.GetEnvironmentVariable("SWIFT_FAT"); static string Small => Environment.GetEnvironmentVariable("SWIFT_SMALL");
        static string Far(string n) { string d = (Other ?? R + "/far") + "/" + n; if (Nix.Stat(d) != null) Engine.DeleteTree(d); Directory.CreateDirectory(d); return d; }
        static void Until(Func<bool> f, int ms = 8000) { var sw = Stopwatch.StartNew(); while (!f() && sw.ElapsedMilliseconds < ms) Thread.Sleep(5); }
        static string Tree(string d) => string.Join("|", Directory.EnumerateFileSystemEntries(d, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).OrderBy(x => x, StringComparer.Ordinal).Select(x => x.Substring(d.Length) + (Nix.Stat(x) is { IsReg: true } ? "=" + File.ReadAllText(x) : "")));

        // ═══ 1 미러: 원본을 다 읽지 못하면 지우지 않음 · 링크 너머는 그대로 ═══
        static void T_01_Mirror()
        {
            string d = D("미러"), a = d + "/원본", b = d + "/백업"; W(a + "/안/하나.txt", "1"); W(a + "/밖.txt", "2"); JobSpec M(bool p) => new() { Sources = { a }, Dest = b, Mirror = true, MirrorPurge = p, Conflict = Conflict.Changed }; Go(M(false)); W(b + "/원본/안/옛것.txt", "귀한 것"); W(b + "/원본/남은 것.txt", "x");
            if (!Root) foreach (var p in new[] { false, true }) { Sys.Chmod(a + "/안", 0); var j = Go(M(p)); Sys.Chmod(a + "/안", 0x1ED); Eq("못 읽으면 지우지 않음", T(b + "/원본/안/옛것.txt") + T(b + "/원본/안/하나.txt") + T(b + "/원본/남은 것.txt"), "귀한 것1x"); Eq("까닭을 알림", j.Failed.Count == 1 && j.Notes.Count > 0, true); }
            string far = d + "/먼 곳"; W(far + "/사진.txt", "사진"); Sys.Symlink(b + "/원본/연결", far); Go(M(true)); Eq("링크 너머는 그대로", T(far + "/사진.txt"), "사진"); Eq("링크만 지움", Nix.Stat(b + "/원본/연결") == null && !File.Exists(b + "/원본/남은 것.txt"), true); Engine.DeleteTree(b + "/원본/안"); Sys.Symlink(b + "/원본/안", far); W(b + "/원본/z.txt", "z"); foreach (var p in new[] { true, false }) { var j = Go(M(p)); Eq("원본에는 폴더, 대상에는 링크", T(far + "/사진.txt") + File.Exists(far + "/하나.txt") + T(b + "/원본/z.txt") + j.Failed.Count, "사진Falsez1"); } Sys.Unlink(b + "/원본/안"); W(b + "/원본/또.txt", "또"); Go(M(false)); Eq("휴지통으로", Bin.List().Any(e => e.From == b + "/원본/또.txt" && T(e.At) == "또"), true);
        }
        // ═══ 2 같은 이름: 어떤 규칙이든 원본끼리 서로 덮지 않음 ═══
        static void T_02_SameNames()
        {
            string big = new('가', 3 << 20); foreach (var far in new[] { false, true }) foreach (var op in new[] { OpKind.Copy, OpKind.Move }) foreach (var c in new[] { Conflict.Overwrite, Conflict.Skip, Conflict.Rename, Conflict.Newer, Conflict.Changed }) foreach (var over in new[] { false, true })
                        {
                            string d = D("같은 이름"), to = far ? Far("모음") : d + "/모음"; Directory.CreateDirectory(to); for (int i = 0; i < 5; i++) { W(d + "/" + i + "/x.txt", "내용 " + i); W(d + "/" + i + "/폴더/y.txt", "안 " + i); W(d + "/" + i + "/큰.bin", i + (i < 2 ? big : "")); } if (over) W(to + "/x.txt", "있던 것"); var s = S(op, to, c); for (int i = 0; i < 5; i++) foreach (var n in new[] { "x.txt", "폴더", "큰.bin" }) s.Sources.Add(d + "/" + i + "/" + n); Go(s);
                            var o = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }; var all = new HashSet<string>(Directory.GetFiles(d, "*", o).Concat(Directory.GetFiles(to, "*", o)).Select(f => new string(File.ReadAllText(f).Take(5).ToArray()))); int lost = 0; for (int i = 0; i < 5; i++) { if (!all.Contains("내용 " + i)) lost++; if (!all.Contains("안 " + i)) lost++; if (!all.Any(x => x.StartsWith(i + (i < 2 ? "가" : "")))) lost++; } Eq(op + " " + c + " " + over + far + ": 잃은 것", lost, 0); Eq("임시 파일", Directory.GetFiles(to, "*" + Engine.Tail, o).Length, 0);
                        }
            string e = D("함께 고름"); W(e + "/가/a.txt", "a"); W(e + "/가/나/b.txt", "b"); Directory.CreateDirectory(e + "/to"); var j = Go(S(OpKind.Move, e + "/to", Conflict.Skip, e + "/가/a.txt", e + "/가", e + "/가/나/b.txt")); Eq("폴더와 그 안의 것을 함께", j.State + T(e + "/to/가/a.txt") + T(e + "/to/가/나/b.txt"), "Doneab");
        }
        // ═══ 3 링크를 지나 제자리로 · 폴더 링크를 옮김 · 자기 안으로 ═══
        static void T_03_Links()
        {
            string d = D("링크"), real = d + "/진짜", l = d + "/연결"; W(real + "/유일.txt", "하나뿐"); File.WriteAllBytes(real + "/큰.bin", new byte[9 << 20]); Sys.Symlink(l, real); foreach (var c in new[] { Conflict.Overwrite, Conflict.Changed, Conflict.Rename, Conflict.Skip }) { Go(S(OpKind.Move, l, c, real + "/유일.txt", real + "/큰.bin")); Eq("링크를 지나 제자리로 " + c, T(real + "/유일.txt") + Directory.GetFiles(real).Length + new FileInfo(real + "/큰.bin").Length, "하나뿐2" + (9 << 20)); }
            string a = d + "/가", b = d + "/나"; W(a + "/속/z.txt", "z"); Directory.CreateDirectory(b + "/가"); Sys.Symlink(b + "/가/속", a + "/속"); foreach (var op in new[] { OpKind.Copy, OpKind.Move }) { Go(S(op, b, Conflict.Overwrite, a)); Eq("안쪽 링크 " + op, T(a + "/속/z.txt"), "z"); }
            var x = Go(new JobSpec { Dest = l, Sources = { real } }); Eq("자기 안으로 (링크)", x.State + "" + Directory.GetDirectories(real).Length, "Failed0"); string far = Far("링크로"); Go(S(OpKind.Move, far, Conflict.Skip, l)); Eq("폴더 링크를 옮겨도 가리키는 폴더는 그대로", T(real + "/유일.txt") + Nix.Stat(far + "/연결")?.IsLink + Sys.LinkText(far + "/연결") + (Nix.Stat(l) == null), "하나뿐True" + real + "True"); Engine.DeleteTree(far + "/연결"); Eq("링크만 지워짐", T(real + "/유일.txt"), "하나뿐");
            string h = D("하드"); W(h + "/a", "같은 파일"); Directory.CreateDirectory(h + "/to"); Sys.HardLink(h + "/a", h + "/to/a"); foreach (var op in new[] { OpKind.Copy, OpKind.Move }) { Go(S(op, h + "/to", Conflict.Overwrite, h + "/a")); Eq("이어진 같은 파일 위로 " + op, T(h + "/to/a") + T(h + "/a"), "같은 파일같은 파일"); }
        }
        // ═══ 4 덮어쓰기가 중간에 실패 · 취소 → 있던 파일은 그대로 ═══
        static void T_04_Half()
        {
            string d = D("반쯤"), src = d + "/s.bin", dst = d + "/to/s.bin"; File.WriteAllBytes(src, new byte[60 << 20]); W(dst, "옛 내용"); var j = new Job(new JobSpec { Dest = d + "/to", Sources = { src }, Conflict = Conflict.Overwrite, LimitMBps = 20 }); var th = new Thread(() => Engine.Run(j)); th.Start(); Until(() => j.CopiedBytes > 0); j.Cancel(); th.Join(); Eq("취소해도 옛 파일", j.State + T(dst) + Directory.GetFiles(d + "/to").Length, "Canceled옛 내용1");
            if (!Root) { Sys.Chmod(src, 0); var k = Go(S(OpKind.Copy, d + "/to", Conflict.Overwrite, src)); Eq("못 읽어도 옛 파일", k.State + T(dst), "Failed옛 내용"); Sys.Chmod(src, 0x1A4); Sys.Chmod(dst, 0x124); } var v = new JobSpec { Dest = d + "/to", Sources = { src }, Conflict = Conflict.Overwrite, Verify = true }; Eq("읽기 전용도 덮어씀", Go(v).State + "" + new FileInfo(dst).Length, "Done" + (60 << 20));
            string ln = string.Concat(Enumerable.Repeat("긴", 80)) + "n.bin"; File.WriteAllBytes(d + "/" + ln, new byte[9 << 20]); foreach (var op in new[] { OpKind.Copy, OpKind.Move }) { string to = Far("긴" + op); Eq("긴 이름 " + op, Go(S(op, to, Conflict.Overwrite, d + "/" + ln)).State + "" + File.Exists(to + "/" + ln), "DoneTrue"); }
            if (Small != null) { string s0 = Small + "/f"; foreach (var f in Directory.GetFiles(Small)) File.Delete(f); W(s0, "옛 내용"); File.WriteAllBytes(d + "/f", new byte[40 << 20]); var q = new JobSpec { Dest = Small, Sources = { d + "/f" }, Conflict = Conflict.Overwrite }; var z = new Job(q) { Confirm = (_, _) => true }; Engine.Run(z); Eq("디스크가 차도 옛 파일", z.State + T(s0) + Directory.GetFiles(Small).Length, "Failed옛 내용1"); z = new Job(S(OpKind.Move, Small, Conflict.Overwrite, d + "/f")) { Confirm = (_, _) => true }; Engine.Run(z); Eq("옮기다 차도 원본은 그대로", File.Exists(d + "/f") + T(s0), "True옛 내용"); }
        }
        // ═══ 5 복사하는 동안 그 자리에 생긴 파일 ═══
        static void T_05_Meanwhile()
        {
            string g = D("그 사이"); File.WriteAllBytes(g + "/big.bin", new byte[40 << 20]); Directory.CreateDirectory(g + "/to"); var q = new Job(new JobSpec { Dest = g + "/to", Sources = { g + "/big.bin" }, Conflict = Conflict.Overwrite, LimitMBps = 25 }); var th = new Thread(() => Engine.Run(q)); th.Start(); Until(() => q.CopiedBytes > 0); File.WriteAllText(g + "/to/big.bin", "새로 생긴 것"); th.Join(); Eq("그 사이 생긴 것은 그대로", T(g + "/to/big.bin") + Directory.GetFiles(g + "/to").Length, "새로 생긴 것2");
        }
        // ═══ 6 이동하는 동안 원본이 바뀌거나 늘어남 ═══
        static void T_06_MoveAway()
        {
            string d = D("보내고"), far = Far("보내고"); File.WriteAllBytes(d + "/폴더/".Replace("/폴더/", "/big"), new byte[30 << 20]); W(d + "/폴더/고침.txt", "2"); W(d + "/폴더/보냄.txt", "1"); Directory.CreateDirectory(d + "/폴더/뒤"); File.Move(d + "/big", d + "/폴더/뒤/zz.bin"); var j = new Job(new JobSpec { Op = OpKind.Move, Dest = far, Sources = { d + "/폴더" }, Conflict = Conflict.Skip, LimitMBps = 25, Threads = 1 }); if (Nix.Stat(d)?.Dev == Nix.Stat(far)?.Dev) { Console.WriteLine("  (다른 디스크가 없어 건너뜀)"); return; }
            var th = new Thread(() => Engine.Run(j)); th.Start(); Until(() => File.Exists(far + "/폴더/고침.txt") && File.Exists(far + "/폴더/보냄.txt")); Thread.Sleep(20); File.WriteAllText(d + "/폴더/고침.txt", "고침"); W(d + "/폴더/새것.txt", "4"); th.Join(); Eq("보낸 그대로인 것만 지움", Tree(d), "/폴더|/폴더/고침.txt=고침|/폴더/새것.txt=4"); Eq("까닭", j.Failed.Count + "" + File.Exists(far + "/폴더/뒤/zz.bin"), "1True");
            // 이미 옮겨진 것처럼 보이지만 (크기 · 시간이 같음) 내용이 다름
            d = D("겉만 같음"); far = Far("겉만 같음"); W(d + "/a.txt", "하나"); W(far + "/a.txt", "둘째"); File.SetLastWriteTimeUtc(far + "/a.txt", File.GetLastWriteTimeUtc(d + "/a.txt")); Go(S(OpKind.Move, far, Conflict.Changed, d + "/a.txt")); Eq("내용이 다르면 원본을 지우지 않음", T(d + "/a.txt") + T(far + "/a.txt"), "하나둘째"); File.WriteAllText(far + "/a.txt", "하나"); File.SetLastWriteTimeUtc(far + "/a.txt", File.GetLastWriteTimeUtc(d + "/a.txt")); Go(S(OpKind.Move, far, Conflict.Changed, d + "/a.txt")); Eq("같으면 지움", T(d + "/a.txt") + T(far + "/a.txt"), "없음하나");
        }
        // ═══ 7 휴지통: 못 보내면 지우지 않음 · 하나가 안 돼도 나머지는 ═══
        static void T_07_Bin()
        {
            string d = D("휴지통"); foreach (var n in new[] { "a", "b%20 b", "c" }) W(d + "/" + n, n); W(d + "/폴더/z", "z"); Job Del(bool f, params string[] n) { var done = new ManualResetEventSlim(); var j = Ops.Delete(n.Select(x => d + "/" + x).ToList(), f, _ => done.Set()); done.Wait(10000); return j; } var j = Del(false, "a", "없는 것", "b%20 b", "폴더"); Eq("하나가 없어도 나머지는", j.Failed.Count + Tree(d), "1/c=c"); Eq("되살릴 자리", Bin.List().Count(e => e.From.StartsWith(d + "/")), 3);
            Eq("되돌리기", UndoLog.Undo(null).Count + Tree(d), "0/a=a|/b%20 b=b%20 b|/c=c|/폴더|/폴더/z=z"); UndoLog.Again(null); Eq("다시", Tree(d), "/c=c"); W(d + "/a", "새것"); Eq("자리가 차 있으면 덮지 않음", UndoLog.Undo(null).Count + T(d + "/a") + T(d + "/폴더/z"), "1새것z");
            if (!Root) { W(d + "/잠금/x", "x"); Sys.Chmod(d + "/잠금", 0x16D); Eq("권한이 없으면 그대로", Del(false, "잠금/x").Failed.Count + T(d + "/잠금/x"), "1x"); Sys.Chmod(d + "/잠금", 0x1ED); }
            if (Other != null) { string far = Far("휴지통"); W(far + "/q", "q"); var s = new List<(string from, string to)>(); Eq("다른 디스크의 휴지통", Bin.Recycle(new[] { far + "/q" }, s).Count + "" + (s.Count == 1 && Nix.Stat(s[0].to)?.Dev == Nix.Stat(far)?.Dev), "0True"); Eq("되살림", Bin.Restore(s[0].to, far + "/q") + T(far + "/q"), "Trueq"); }
            UndoLog.Clear(); W(d + "/c", "c"); Del(true, "c"); Eq("완전히 지운 뒤에는 앞의 일을 말없이 되돌리지 않음", UndoLog.Next.Dead, true); if (Other != null) { string at = d + "/연결 자리"; Directory.CreateDirectory(at); }
        }
        // ═══ 8 되돌리기: 고친 복사본 · 더 넣은 폴더는 그대로 · 반쯤 한 이동 ═══
        static void T_08_Undo()
        {
            string d = R + "/되돌리기"; void C() { D("되돌리기"); W(d + "/원본/a.txt", "a"); W(d + "/원본/안/b.txt", "b"); W(d + "/낱개.txt", "c"); Directory.CreateDirectory(d + "/to"); UndoLog.Clear(); Go(S(OpKind.Copy, d + "/to", Conflict.Skip, d + "/원본", d + "/낱개.txt")); }
            C(); Eq("그대로면 치움", UndoLog.Undo(null).Count + "" + Directory.GetFileSystemEntries(d + "/to").Length + T(d + "/원본/a.txt"), "00a"); UndoLog.Again(null); Eq("다시", T(d + "/to/원본/안/b.txt") + T(d + "/to/낱개.txt"), "bc"); C(); Thread.Sleep(200); File.WriteAllText(d + "/to/낱개.txt", "고침"); Eq("고친 것은 그대로", UndoLog.Undo(null).Count + T(d + "/to/낱개.txt") + Directory.Exists(d + "/to/원본"), "1고침False");
            C(); W(d + "/to/원본/안/남의 것.txt", "남"); Eq("더 넣은 폴더는 그대로", UndoLog.Undo(null).Count + T(d + "/to/원본/안/남의 것.txt") + File.Exists(d + "/to/낱개.txt"), "1남False"); C(); File.Delete(d + "/to/원본/a.txt"); Eq("일부를 지운 폴더도", UndoLog.Undo(null).Count + T(d + "/to/원본/안/b.txt"), "1b");
            UndoLog.Clear(); Ops.Mkdir(d, "새 폴더"); W(d + "/새 폴더/일.txt", "한 시간"); Eq("새 폴더에 넣은 것", UndoLog.Undo(null).Count + T(d + "/새 폴더/일.txt") + (UndoLog.Next != null), "1한 시간True"); C(); W(d + "/낱개.txt", "덮을 것"); Go(S(OpKind.Copy, d + "/to", Conflict.Overwrite, d + "/낱개.txt")); Eq("덮어쓰기만 한 일", UndoLog.Next.Dead, true); UndoLog.Undo(null); Eq("앞의 일은 그대로", Directory.Exists(d + "/to/원본"), true);
            // 같은 디스크 이동 · 합치기
            d = D("이동"); W(d + "/가/x", "x"); W(d + "/to/가/y", "y"); string was = Tree(d); UndoLog.Clear(); Go(S(OpKind.Move, d + "/to", Conflict.Skip, d + "/가")); Eq("합침", Tree(d), "/to|/to/가|/to/가/x=x|/to/가/y=y"); Eq("되돌림", UndoLog.Undo(null).Count + Tree(d), "0" + was);
            // 다른 디스크로 옮기다 그만둠
            d = D("멈춘 이동"); string far = Far("멈춘 이동"); for (int i = 0; i < 30; i++) { W(d + "/원본/" + i % 5 + "/" + i, i + ""); File.AppendAllText(d + "/원본/" + i % 5 + "/" + i, new string('.', 1 << 20)); } was = Tree(d); UndoLog.Clear(); var q = new Job(new JobSpec { Op = OpKind.Move, Dest = far, Sources = { d + "/원본" }, Conflict = Conflict.Skip, LimitMBps = 15 }); UndoLog.Watch(q); var th = new Thread(() => Engine.Run(q)); th.Start(); Until(() => q.DoneFiles > 6); q.Cancel(); th.Join(); int n = Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length + Directory.GetFiles(far, "*", SearchOption.AllDirectories).Length; Eq("멈춰도 잃지 않음", q.State + "" + n, "Canceled30"); var bad = UndoLog.Undo(null); Eq("멈춘 이동을 되돌림", bad.Count + string.Join(";", bad) + (Tree(d) == was) + Directory.GetFileSystemEntries(far).Length, "0True0");
        }
        // ═══ 9 여러 이름 바꾸기: 맞물린 이름 ═══
        static void T_09_Rename()
        {
            string d = D("이름들"); foreach (var n in "abcde") W(d + "/" + n, n + ""); W(d + "/자리", "z"); var er = new List<string>(); var u = Ops.RenameMany(new() { (d + "/a", "b"), (d + "/b", "c"), (d + "/c", "a"), (d + "/d", "새 d"), (d + "/e", "자리") }, er); Eq("맞물린 이름", T(d + "/b") + T(d + "/c") + T(d + "/a") + T(d + "/새 d") + T(d + "/e") + T(d + "/자리"), "abcdez"); Eq("못 바꾼 것", er.Count + "/" + u.Count, "1/4"); UndoLog.Undo(null); er.Clear(); Ops.RenameMany(new() { (d + "/b", "x"), (d + "/c", "b") }, er); Eq("이어서", er.Count + "" + Directory.GetFiles(d).Length + Directory.GetFiles(d, "*" + Engine.Tail).Length, "060"); er.Clear(); Ops.RenameMany(new() { (d + "/x", "q"), (d + "/b", "q") }, er); Eq("둘이 같은 이름으로", er.Count, 1);
            Eq("새 이름", string.Join(",", Ops.NewNames(new[] { "IMG_1.JPG", ".bashrc", "가.tar.gz" }, "img", "사진", false, 0, "{name}-{n}", 7, 3)), "사진_1-007.JPG,.bashrc-008,가.tar-009.gz"); Eq("쓸 수 없는 이름", Ops.Bad("a/b") != null && Ops.Bad("..") != null && Ops.Bad(new string('가', 90)) != null && Ops.Bad("a\\b:c") == null, true);
        }
        // ═══ 10 같은 디스크 이동의 '빼기' · 먼저 보기 뒤에 바뀐 것 ═══
        static void T_10_Exclude()
        {
            string e = D("빼고"); W(e + "/폴더/a.txt", "a"); W(e + "/폴더/b.tmp", "b"); Directory.CreateDirectory(e + "/to"); var s = S(OpKind.Move, e + "/to", Conflict.Skip, e + "/폴더"); s.Exclude.Add("*.tmp"); Go(s); Eq("뺀 파일은 남음", T(e + "/폴더/b.tmp") + T(e + "/to/폴더/a.txt") + File.Exists(e + "/to/폴더/b.tmp"), "baFalse");
            string d = D("먼저 보기"); foreach (var n in "abc") { W(d + "/s/" + n, "새 " + n); W(d + "/t/" + n, "옛 " + n); File.SetLastWriteTimeUtc(d + "/t/" + n, DateTime.UtcNow.AddHours(-1)); } var p = MovePlan.Make(S(OpKind.Copy, d + "/t", Conflict.Ask, d + "/s/a", d + "/s/b", d + "/s/c"), null, default); Eq("겹침", string.Join(",", p.Clashes.Select(c => c.Kind + "" + c.Do)), "NewerOverwrite,NewerOverwrite,NewerOverwrite"); p.Clashes[2].Do = ConflictChoice.Skip; File.WriteAllText(d + "/t/b", "그 사이 고침"); Go(p.Go()); Eq("본 뒤에 바뀐 것은 둘 다 남김", T(d + "/t/a") + T(d + "/t/b") + T(d + "/t/b (2)") + T(d + "/t/c"), "새 a그 사이 고침새 b옛 c");
        }

        // ═══ 리눅스에만 있는 것 ═══
        static void T_Keep()
        {
            string d = D("그대로"), far = Far("그대로"); W(d + "/s/run.sh", "#!"); Sys.Chmod(d + "/s/run.sh", 0x1E8); W(d + "/s/비밀", "x"); Sys.Chmod(d + "/s/비밀", 0x180); Sys.Symlink(d + "/s/상대", "run.sh"); Sys.Symlink(d + "/s/끊긴", "/없는/곳"); Sys.HardLink(d + "/s/비밀", d + "/s/쌍둥이"); Sys.Fifo(d + "/s/관", 0x1A4); Directory.CreateDirectory(d + "/s/닫힌"); W(d + "/s/닫힌/z", "z"); Sys.Chmod(d + "/s/닫힌", 0x16D); Sys.Times(d + "/s/run.sh", 1111111111123456789, 1234567890123456789); Kit.Run("setfattr", new[] { "-n", "user.태그", "-v", "빨강", d + "/s/run.sh" }, out _); using (var f = File.Create(d + "/s/빈자리")) { f.SetLength(200L << 20); f.Position = 100 << 20; f.WriteByte(7); } Sys.Times(d + "/s", 0, 1000000000000000000);
            var j = Go(new JobSpec { Dest = far, Sources = { d + "/s" }, Verify = true }); Eq("됨", j.State + string.Join(";", j.Failed.Select(f => f.Src + f.Error)), "Done"); St X(string n) => Nix.Stat(far + "/s/" + n).Value; Eq("권한", (X("run.sh").Mode & 0xFFF) + "," + (X("비밀").Mode & 0xFFF) + "," + (X("닫힌").Mode & 0xFFF), 0x1E8 + "," + 0x180 + "," + 0x16D); Eq("시간", X("run.sh").Mns + "," + Nix.Stat(far + "/s")?.Mns, "1234567890123456789,1000000000000000000"); Eq("링크", Sys.LinkText(far + "/s/상대") + Sys.LinkText(far + "/s/끊긴"), "run.sh/없는/곳"); Eq("이어진 파일", X("비밀").Ino == X("쌍둥이").Ino && X("비밀").Links == 2, true); Eq("관", X("관").Mode & St.Fmt, 0x1000u); Eq("빈자리", (X("빈자리").Size == 200L << 20) + "" + (X("빈자리").Blocks < 4096), "TrueTrue"); using (var f = File.OpenRead(far + "/s/빈자리")) { f.Position = 100 << 20; Eq("빈자리의 내용", f.ReadByte(), 7); }
            if (Kit.Which("getfattr") != null) { Kit.Run("getfattr", new[] { "-n", "user.태그", "--only-values", d + "/s/run.sh" }, out var o1); Kit.Run("getfattr", new[] { "-n", "user.태그", "--only-values", far + "/s/run.sh" }, out var o2); Eq("태그", o2, o1); } var m = Go(S(OpKind.Move, Far("그대로2"), Conflict.Skip, d + "/s")); Eq("이동 (읽기만 되는 폴더의 것은 남음)", Root ? m.State + "" + (Nix.Stat(d + "/s") == null) : m.Failed.Count + T(d + "/s/닫힌/z") + File.Exists(d + "/s/run.sh"), Root ? "DoneTrue" : "1zFalse"); Sys.TryChmod(d + "/s/닫힌", 0x1ED);
        }
        static void T_Fat()
        {
            if (Fat == null) { Console.WriteLine("  (FAT 디스크가 없어 건너뜀)"); return; } foreach (var x in Directory.GetFileSystemEntries(Fat)) Engine.DeleteTree(x); string d = D("대소문자"); W(d + "/A.txt", "큰"); W(d + "/a.txt", "작은"); W(d + "/F/x", "1"); W(d + "/f/X", "2"); var j = Go(S(OpKind.Move, Fat, Conflict.Overwrite, d + "/A.txt", d + "/a.txt", d + "/F", d + "/f")); var got = Directory.GetFiles(Fat, "*", SearchOption.AllDirectories).Select(File.ReadAllText).OrderBy(x => x, StringComparer.Ordinal); Eq("대소문자만 다른 것도 모두", j.State + string.Join(",", got), "Done1,2,작은,큰"); Eq("원본은 비었음", Directory.GetFileSystemEntries(d).Length, 0);
            W(d + "/a:b.txt", "콜론"); W(d + "/ok.txt", "ok"); Sys.Symlink(d + "/ln", "ok.txt"); j = Go(S(OpKind.Move, Fat, Conflict.Skip, d + "/a:b.txt", d + "/ok.txt", d + "/ln")); Eq("쓸 수 없는 이름 · 링크는 원본에 남음", j.Failed.Count + T(d + "/a:b.txt") + (Nix.Stat(d + "/ln") != null) + T(Fat + "/ok.txt"), "2콜론Trueok"); Eq("휴지통 (USB)", Bin.Cannot(Fat + "/ok.txt"), null);
        }
        static void T_Self() { string d = D("제자리"); W(d + "/a.txt", "a"); W(d + "/.bashrc", "b"); W(d + "/폴더.d/x", "x"); Go(S(OpKind.Copy, d, Conflict.Ask, d + "/a.txt", d + "/.bashrc", d + "/폴더.d")); Eq("같은 폴더에 복사", Tree(d), "/.bashrc=b|/.bashrc (2)=b|/a (2).txt=a|/a.txt=a|/폴더.d|/폴더.d (2)|/폴더.d (2)/x=x|/폴더.d/x=x"); }
        static void T_Kill()
        {
            if (Environment.GetEnvironmentVariable("SWIFT_EXE") is not { } exe) { Console.WriteLine("  (SWIFT_EXE 가 없어 건너뜀)"); return; } string d = D("죽임"); var rnd = new Random(5); int lost = 0; for (int k = 0; k < 12; k++) { string s = d + "/s" + k, far = Far("죽임" + k); for (int i = 0; i < 40; i++) W(s + "/" + i, i + new string('.', 400_000)); var p = Process.Start(exe, new[] { "move", s, far, "-q", "--skip" }); Thread.Sleep(rnd.Next(60, 500)); p.Kill(); p.WaitForExit(); for (int i = 0; i < 40; i++) if (!File.Exists(s + "/" + i) && !(File.Exists(far + "/s" + k + "/" + i) && new FileInfo(far + "/s" + k + "/" + i).Length >= 400_000)) lost++; foreach (var f in Directory.Exists(far + "/s" + k) ? Directory.GetFiles(far + "/s" + k) : new string[0]) if (!f.EndsWith(Engine.Tail) && new FileInfo(f).Length < 400_000) lost++; } Eq("죽여도 잃거나 잘린 것", lost, 0);
        }

        // ═══ 찾기 ═══
        static string[] Hits(Hub h, string q, QOpt o = null) => h.Find(q, o ?? new QOpt(), null, "name", false, default).Ids.Select(e => h.X.OnDisk(e)).ToArray();
        static void T_Search()
        {
            string d = D("찾기"); W(d + "/사진/여름 바다.jpg", "1"); W(d + "/사진/겨울.png", "22"); W(d + "/문서/보고서 final.docx", "333"); W(d + "/문서/a\\b.txt", "역슬래시"); W(d + "/.숨김/x.conf", "여기 안의 글"); W(d + "/문서/Report.TXT", "Hello 안녕"); Hub.Where = "home"; Hub.Extra = new() { d }; Environment.SetEnvironmentVariable("HOME", R + "/home"); var h = Hub.Once(); string N(string q) => string.Join(",", Hits(h, q).Where(p => p.StartsWith(d)).Select(p => p.Substring(d.Length + 1)));
            Eq("이름", N("여름"), "사진/여름 바다.jpg"); Eq("초성", N("ㅂㄷ"), "사진/여름 바다.jpg"); Eq("확장자", N("ext:jpg;png"), "사진/겨울.png,사진/여름 바다.jpg"); Eq("한영 잘못", N("rudnf"), "사진/겨울.png"); Eq("경로", N("문서/ report"), "문서/Report.TXT"); Eq("그 폴더 안", N("under:\"" + d + "/사진\" *.png"), "사진/겨울.png"); Eq("크기", N("size:3 ext:docx"), "문서/보고서 final.docx"); Eq("내용", N("content:안녕"), "문서/Report.TXT"); Eq("역슬래시가 든 이름", N("ext:txt content:역슬래시"), "문서/a\\b.txt"); Eq("숨김 안의 내용", N("content:\"안의 글\""), ".숨김/x.conf"); Eq("모두", h.Find("", new QOpt(), null, "name", false, default).Ids.Any(e => h.X.Parent(e) < 0), false);
            W(d + "/같은/d/소.md", "1"); W(d + "/같은/D/대.md", "2"); h = Hub.Once(); Eq("대소문자만 다른 폴더", N("under:\"" + d + "/같은/d\" *.md") + N("under:\"" + d + "/같은/D\" *.md") + N("under:\"" + d.ToUpperInvariant().Replace(R.ToUpperInvariant(), R) + "/같은\" 소"), "같은/d/소.md같은/D/대.md같은/d/소.md"); Engine.DeleteTree(d + "/같은");
            // 꺼져 있는 동안 바뀐 것
            File.Delete(d + "/사진/겨울.png"); W(d + "/새 폴더/속/새 파일.md", "x"); Directory.Move(d + "/문서", d + "/옮긴 문서"); h = Hub.Once(); Eq("지워진 것", N("겨울"), ""); Eq("새것", N("새 파일"), "새 폴더/속/새 파일.md"); Eq("옮긴 것", N("final"), "옮긴 문서/보고서 final.docx"); Hub.Extra = new(); 
        }
        static void T_Live()
        {
            string d = D("지켜보기"); W(d + "/a/처음.txt", "1"); Hub.Where = "home"; Hub.Extra = new() { d }; var h = Hub.Start(); Until(() => h.State == HubState.Ready && h.Watched > 0); Thread.Sleep(300); bool Has(string q, bool on = true) { Until(() => Hits(h, q).Any(p => p.StartsWith(d)) == on, 5000); return Hits(h, q).Any(p => p.StartsWith(d)) == on; }
            Eq("처음", Has("처음"), true); W(d + "/a/둘.txt", "22"); Eq("생김", Has("둘.txt"), true); W(d + "/b/c/깊은.txt", "x"); Eq("새 폴더 안", Has("깊은"), true); W(d + "/b/c/나중.txt", "x"); Eq("새 폴더를 이어서 지켜봄", Has("나중"), true); Directory.Move(d + "/b", d + "/a/옮김"); Eq("옮긴 폴더", Has("옮김/c/나중"), true); File.Delete(d + "/a/처음.txt"); Eq("지움", Has("처음", false), true); File.WriteAllText(d + "/a/둘.txt", "123456789"); Eq("크기", Has("size:9 둘"), true); W(d + "/a/옮김/c/끝.txt", "x"); Eq("옮긴 폴더를 이어서", Has("끝.txt"), true);
            for (int i = 0; i < 3000; i++) File.WriteAllText(d + "/a/많음" + i, ""); Until(() => Hits(h, "많음").Length == 3000, 10000); Eq("한꺼번에 많이", Hits(h, "많음").Length, 3000); Engine.DeleteTree(d + "/a"); Until(() => Hits(h, "많음").Length == 0, 10000); Eq("폴더째 지움", Hits(h, "많음").Length + Hits(h, "나중").Length, 0); W(d + "/a/다시.txt", ""); Eq("같은 이름으로 다시", Has("다시"), true); Hub.Close(); Hub.Extra = new();
        }
        static void T_Align() { var q = Query.Parse("바다", new QOpt()); Eq("맞춤 자리", q.Line("여름 바다.jpg"), (3, 2)); var c = Align.Place("여름 바다.jpg", 3, 2, 30, 100, s => s.Length * 10); Eq("선에 맞춤", c.Hit && c.Left <= 30 && c.Text.Contains("바다"), true); }
        static void T_Disks() { var l = Disks.All(); Eq("맨 위", l.Any(m => m.At == "/"), true); Eq("이 폴더의 디스크", Disks.Of(R).At.Length > 0 && R.StartsWith(Disks.Of(R).At), true); if (Fat != null) Eq("FAT", Disks.Of(Fat).Fs + Disks.Of(Fat).NoCase, "vfatTrue"); }
    }
}

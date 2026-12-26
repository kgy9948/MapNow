// 1.10.1: 파일을 잃을 수 있던 길 — 미러가 대상 안의 연결 너머를 치움 · '바뀐 것만' 이동이 내용을 안 보고 원본을 지움 · 그 친척들
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        static readonly DateTime When_ = new DateTime(2026, 5, 4, 3, 2, 0); static void F2_(string p, string t) { F_(p, t); File.SetLastWriteTime(p, When_); }
        static void T_KeepMirrorLink()
        {
            Bin.TestRoot = Path.Combine(R, "bin-k"); try
            {
                foreach (var purge in new[] { false, true })
                {
                    string d = Dir_("미러 연결" + purge), a = d + @"\원본", b = d + @"\백업", far = d + @"\먼 곳"; F_(a + @"\속\새.txt", "새"); F_(a + @"\속\깊이\n.txt", "n"); F_(a + @"\밖.txt", "밖"); F_(far + @"\가족.txt", "하나뿐"); F_(far + @"\깊이\옛.txt", "하나뿐2"); F_(far + @"\새.txt", "먼 곳의 것"); F_(b + @"\원본\남는 것.txt", "x"); Directory.CreateDirectory(b + @"\원본"); Eq("정션", Junction(b + @"\원본\속", far), true);
                    var j = Run_(new JobSpec { Sources = { a }, Dest = b, Mirror = true, MirrorPurge = purge, Conflict = Conflict.Changed }); Eq("연결 너머는 그대로 " + purge, Txt_(far + @"\가족.txt") + "," + Txt_(far + @"\깊이\옛.txt") + "," + Txt_(far + @"\새.txt") + "," + Directory.GetFileSystemEntries(far).Length, "하나뿐,하나뿐2,먼 곳의 것,3"); Eq("휴지통에도 없음 " + purge, Bin.List().Any(e => e.Name == "가족.txt" || e.Name == "옛.txt"), false); Eq("까닭을 알림 " + purge, j.Failed.Count + "," + j.Failed.Any(f => f.Dst.EndsWith(@"\속")), "1,True"); Eq("나머지는 똑같이 " + purge, Txt_(b + @"\원본\밖.txt") + Native.Exists(b + @"\원본\남는 것.txt") + Native.IsLink(b + @"\원본\속"), "밖FalseTrue");
                    // 대상 폴더(원본과 같은 이름)가 통째로 연결
                    string c = d + @"\백업2"; Directory.CreateDirectory(c); Junction(c + @"\원본", far); Run_(new JobSpec { Sources = { a }, Dest = c, Mirror = true, MirrorPurge = purge, Conflict = Conflict.Changed }); Eq("통째로 연결 " + purge, Txt_(far + @"\가족.txt") + Txt_(far + @"\깊이\옛.txt") + Directory.GetFileSystemEntries(far).Length, "하나뿐하나뿐23");
                    // 고른 대상 폴더 자신은 연결이어도 됨
                    string real = d + @"\진짜 백업", l = d + @"\백업 연결"; F_(real + @"\원본\치울 것.txt", "x"); Junction(l, real); j = Run_(new JobSpec { Sources = { a }, Dest = l, Mirror = true, MirrorPurge = purge, Conflict = Conflict.Changed }); Eq("고른 대상이 연결 " + purge, j.State + Txt_(real + @"\원본\밖.txt") + File.Exists(real + @"\원본\치울 것.txt"), "Done밖False");
                }
                // 미러가 아닌 복사는 연결로 들어가되 알림, 지우는 것은 없음
                string e = Dir_("연결로 복사"), fa = e + @"\먼 곳"; F_(e + @"\가\속\새.txt", "새"); F_(fa + @"\가족.txt", "하나뿐"); Directory.CreateDirectory(e + @"\to\가"); Junction(e + @"\to\가\속", fa); var q = Run_(new JobSpec { Sources = { e + @"\가" }, Dest = e + @"\to", Conflict = Conflict.Skip }); Eq("연결로 복사", q.State + Txt_(fa + @"\새.txt") + Txt_(fa + @"\가족.txt") + q.Notes.Any(n => n.Contains(@"to\가\속")), "Done새하나뿐True");
            }
            finally { Bin.TestRoot = null; }
        }
        static void T_KeepSameLook()
        {
            string other = Path.Combine(Path.GetTempPath(), "swifthaul-keep-" + Guid.NewGuid().ToString("N").Substring(0, 6)); Directory.CreateDirectory(other); try
            {
                string big = new string('a', 9 << 20); foreach (var to in new[] { Dir_("같아 보임") + @"\to", other + @"\to" })
                {
                    string d = Dir_("같아 보임 원본"); if (Directory.Exists(to)) Engine.DeleteTree(to); F2_(d + @"\폴더\다름.txt", "내 글 하나"); F2_(to + @"\폴더\다름.txt", "네 글 하나"); F2_(d + @"\폴더\같음.txt", "같은 글"); F2_(to + @"\폴더\같음.txt", "같은 글"); F2_(d + @"\폴더\큰.bin", big + "b"); F2_(to + @"\폴더\큰.bin", big + "c"); F2_(d + @"\폴더\잠김.txt", "잠긴 글"); F2_(to + @"\폴더\잠김.txt", "잠긴 글");
                    Job j; using (new FileStream(to + @"\폴더\잠김.txt", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) j = Run_(new JobSpec { Op = OpKind.Move, Sources = { d + @"\폴더" }, Dest = to, Conflict = Conflict.Changed }); string w = to.StartsWith(other) ? " (다른 디스크)" : "";
                    Eq("내용이 다르면 원본을 남김" + w, Txt_(d + @"\폴더\다름.txt") + "/" + Txt_(to + @"\폴더\다름.txt"), "내 글 하나/네 글 하나"); Eq("큰 파일의 끝만 달라도" + w, File.Exists(d + @"\폴더\큰.bin"), true); Eq("견줄 수 없으면 남김" + w, Txt_(d + @"\폴더\잠김.txt"), "잠긴 글"); Eq("내용까지 같으면 지움" + w, File.Exists(d + @"\폴더\같음.txt"), false); Eq("남긴 것을 알림" + w, j.Notes.Count(n => n.Contains("다름.txt") || n.Contains("큰.bin") || n.Contains("잠김.txt")), 3);
                }
                { string u = Dir_("같은 것과 되돌리기"); F2_(u + @"\가\t.txt", "같음"); F2_(u + @"\to\가\t.txt", "같음"); F2_(u + @"\가\새.txt", "새"); UndoLog.Clear(); Go_(new JobSpec { Op = OpKind.Move, Sources = { u + @"\가" }, Dest = u + @"\to", Conflict = Conflict.Changed }); var bad = UndoLog.Undo(null); Eq("되돌려도 하나는 남음", Txt_(u + @"\가\새.txt") + Txt_(u + @"\to\가\t.txt") + bad.Count, "새같음1"); UndoLog.Clear(); }
                // 먼저 보기에서 '그대로 둠': 규칙이 '바뀐 것만' 이어도 원본은 그대로
                string p = Dir_("먼저 보기 그대로"); F2_(p + @"\가\x.txt", "내 것 1"); F2_(p + @"\to\가\x.txt", "네 것 1"); F2_(p + @"\가\y.txt", "같음"); F2_(p + @"\to\가\y.txt", "같음"); var plan = MovePlan.Make(new JobSpec { Op = OpKind.Move, Sources = { p + @"\가" }, Dest = p + @"\to", Conflict = Conflict.Changed }, null, default(CancellationToken)); Eq("똑같아 보임", plan.Clashes.Count(c => c.Kind == ClashKind.Same), 2); Run_(plan.Ready()); Eq("그대로 둔 것은 원본에도", Txt_(p + @"\가\x.txt") + Txt_(p + @"\가\y.txt") + Txt_(p + @"\to\가\x.txt"), "내 것 1같음네 것 1");
            }
            finally { Engine.DeleteTree(other); }
        }
        /// <summary>압축 파일의 것과 PC 의 것을 함께 옮김: 압축 쪽에서 건너뛴 것이 있으면 압축 파일에서 지우지 않음</summary>
        static void T_KeepMixedMove()
        {
            string d = Dir_("섞어 옮기기"), z = d + @"\묶음.zip"; F_(d + @"\싸기\속.txt", "압축 안 하나뿐"); ZipNow.Zip.Create(z, new List<string> { d + @"\싸기\속.txt" }, ZipNow.Level.Normal, null, default(CancellationToken)); F_(d + @"\to\속.txt", "이미 있던 다른 것"); F_(d + @"\낱개.txt", "낱개"); var items = Vfs.List("arc:" + z + "|", default(CancellationToken)).Where(v => v.Name == "속.txt").Concat(new[] { It(d + @"\낱개.txt") }).ToList(); Eq("두 곳의 것", items.Count, 2);
            var j = Wait(Ops.Transfer(items, d, d + @"\to", true, new JobSpec { Conflict = Conflict.Skip })); Eq("건너뛴 것은 압축 파일에 남음", ZipNow.Zip.List(z).Count(e => e.Name.EndsWith("속.txt")) + Txt_(d + @"\to\속.txt") + j.SkippedFiles, "1이미 있던 다른 것1");
        }
        static void T_KeepDuplicates()
        {
            string d = Dir_("같은 파일 찾기2"); F_(d + @"\가\하나.txt", "단 하나"); F_(d + @"\나\둘.txt", "둘"); F_(d + @"\나\둘 사본.txt", "둘"); Junction(d + @"\연결", d + @"\가"); var hits = new List<VItem>(); var s = new FindSpec(); s.Roots.Add(d + @"\가"); s.Roots.Add(d + @"\연결"); s.Roots.Add(d); Finder.Run(s, v => { lock (hits) hits.Add(v); }, null, default(CancellationToken));
            foreach (var con in new[] { true, false }) { var g = Finder.Duplicates(hits, !con, con, null, default(CancellationToken)); Eq("한 파일이 저와 같다고 나오지 않음 " + con, g.Any(l => l.Any(v => v.Name == "하나.txt")), false); if (con) Eq("진짜 사본은 나옴", g.Count + "," + g[0].Count, "1,2"); }
        }

        // ── 휴대폰 (ADB): 이 시험 프로그램이 adb 노릇을 함. 명령은 시험 폴더 안에서 Git 의 sh 로 ──
        const string Sh_ = @"C:\Program Files\Git\usr\bin\sh.exe";
        internal static int FakeAdb(string[] a)
        {
            if (a.Length < 4 || a[1] != "FAKE") return 1; var cmd = a[3].Replace("/data/local/tmp", "/tmp"); var psi = new ProcessStartInfo(Sh_, "-c \"eval \\\"$FAKE_CMD\\\"\"") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true }; psi.EnvironmentVariables["FAKE_CMD"] = cmd; psi.EnvironmentVariables["PATH"] = @"C:\Program Files\Git\usr\bin;" + psi.EnvironmentVariables["PATH"]; psi.EnvironmentVariables["LC_ALL"] = "C.UTF-8"; using (var p = Process.Start(psi))
            {
                var o = new Thread(() => { using (var t = Console.OpenStandardOutput()) p.StandardOutput.BaseStream.CopyTo(t); }); var e = new Thread(() => { using (var t = Console.OpenStandardError()) p.StandardError.BaseStream.CopyTo(t); }); o.Start(); e.Start(); if (a[2] == "exec-in") using (var i = Console.OpenStandardInput()) i.CopyTo(p.StandardInput.BaseStream); p.StandardInput.Close(); p.WaitForExit(); o.Join(); e.Join(); return a[2] == "shell" ? p.ExitCode : 0; }
        }
        static string Dev_(string p) => "adb:FAKE:" + Posix_(p); static string Posix_(string p) => "/" + char.ToLowerInvariant(p[0]) + p.Substring(2).Replace('\\', '/');
        static void T_KeepPhone()
        {
            if (!File.Exists(Sh_)) { Console.WriteLine("  (Git 의 sh 가 없어 휴대폰 시험은 건너뜀)"); return; } var f = typeof(Adb).GetField("_exe", BindingFlags.Static | BindingFlags.NonPublic); var was = f.GetValue(null); f.SetValue(null, Assembly.GetExecutingAssembly().Location); try
            {
                // 가져오기 + 이동: 건너뛴 것이 있으면 기기의 것은 그대로
                foreach (var c in new[] { Conflict.Skip, Conflict.Changed })
                {
                    string d = Dir_("폰 가져오기" + c), ph = d + @"\폰\사진"; F2_(ph + @"\하나.txt", "폰에만 1"); F2_(ph + @"\안\둘.txt", "둘"); F2_(d + @"\pc\사진\하나.txt", "컴 것 12"); File.WriteAllText(d + @"\pc\사진\하나.txt", "컴 것 1"); File.WriteAllText(ph + @"\하나.txt", "폰 것 2"); File.SetLastWriteTime(d + @"\pc\사진\하나.txt", When_); File.SetLastWriteTime(ph + @"\하나.txt", When_);
                    var j = Run_(new JobSpec { Op = OpKind.Move, Sources = { Dev_(ph) }, Dest = d + @"\pc", Conflict = c }); Eq("가져온 것 " + c, j.State + Txt_(d + @"\pc\사진\안\둘.txt") + string.Join(";", j.Failed.Select(x => x.Error)), "Done둘"); Eq("건너뛴 것은 폰에 남음 " + c, Txt_(ph + @"\하나.txt"), "폰 것 2"); Eq("알림 " + c, j.Notes.Count > 0, true);
                }
                { string d = Dir_("폰 옮기기"), ph = d + @"\폰\사진"; F2_(ph + @"\하나.txt", "1"); F2_(ph + @"\it's 안\둘.txt", "둘"); Directory.CreateDirectory(ph + @"\빈 폴더"); var j = Run_(new JobSpec { Op = OpKind.Move, Sources = { Dev_(ph) }, Dest = d + @"\pc", Conflict = Conflict.Overwrite }); Eq("다 옮기면 폰에서 지움 " + string.Join(";", j.Failed.Select(x => x.Error)), j.State + Txt_(d + @"\pc\사진\하나.txt") + Txt_(d + @"\pc\사진\it's 안\둘.txt") + Directory.Exists(ph), "Done1둘False"); }
                { string d = Dir_("폰 새것만"), ph = d + @"\폰\사진"; F2_(ph + @"\옛.txt", "폰의 옛것"); F_(d + @"\pc\사진\옛.txt", "PC 의 새것"); Run_(new JobSpec { Sources = { Dev_(ph) }, Dest = d + @"\pc", Conflict = Conflict.Newer }); Eq("새것만: 더 새로운 PC 파일은 그대로", Txt_(d + @"\pc\사진\옛.txt"), "PC 의 새것"); }
                // 보내기 + 이동: 크기와 시각이 같고 내용이 다름
                { string d = Dir_("폰 보내기"), ph = d + @"\폰"; F2_(d + @"\사진\하나.txt", "컴 것 1"); F2_(ph + @"\사진\하나.txt", "폰 것 1"); F2_(d + @"\사진\둘.txt", "둘"); var j = Run_(new JobSpec { Op = OpKind.Move, Sources = { d + @"\사진" }, Dest = Dev_(ph), Conflict = Conflict.Changed }); Eq("보내기: 건너뛴 것이 있으면 PC 의 것은 그대로", j.State + Txt_(d + @"\사진\하나.txt") + Txt_(ph + @"\사진\둘.txt"), "Done컴 것 1둘"); }
            }
            finally { f.SetValue(null, was); }
            // 끊긴 줄의 파일이 '이미 들어갔는지': 보내기 전부터 있던 것을 들어간 것으로 치지 않음
            Eq("들어감", Adb.Landed(5, (5, 100), null), true); Eq("잘림", Adb.Landed(5, (3, 100), null), false); Eq("전부터 있던 같은 크기", Adb.Landed(5, (5, 100), (5, 100)), false); Eq("전의 것을 바꿈", Adb.Landed(5, (5, 200), (5, 100)), true);
        }
    }
}

// 되돌리기 · 다시 하기 · 휴지통 (진짜 휴지통은 건드리지 않음: 시험용 폴더)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        /// <summary>폴더 전체의 모습: 경로 = 내용</summary>
        static string Snap(string dir) => string.Join("|", Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories).Select(p => p.Substring(dir.Length + 1) + (Directory.Exists(p) ? "\\" : "=" + File.ReadAllText(p))).OrderBy(x => x, StringComparer.Ordinal));
        static Job Go_(JobSpec s) { UndoLog.Clear(); var j = Jobs.Add(s); for (int i = 0; i < 500 && (j.State == JobState.Queued || j.State == JobState.Running || UndoLog.Next == null && i < 40); i++) Thread.Sleep(15); return j; }
        static void Round(string name, string dir, Action act, params string[] roots)
        {
            string All() => string.Join("##", new[] { dir }.Concat(roots).Select(Snap)); var a = All(); act(); var b = All(); var bad = UndoLog.Undo(null); Eq(name + ": 되돌림", All(), a); Eq(name + ": 까닭 없음", string.Join(";", bad), ""); bad = UndoLog.Again(); Eq(name + ": 다시", All(), b); Eq(name + ": 다시 까닭 없음", string.Join(";", bad), ""); UndoLog.Undo(null); Eq(name + ": 또 되돌림", All(), a);
        }
        static void T_UndoJobs()
        {
            string d = Path.Combine(R, "되돌리기"); Bin.TestRoot = Path.Combine(R, "bin-1"); void Fresh() { if (Directory.Exists(d)) Directory.Delete(d, true); foreach (var f in new[] { "원본/a.txt", "원본/안/b.txt", "원본/안/c.txt", "대상/있던 것.txt" }) W("되돌리기/" + f, f); }
            string S(string p) => Path.Combine(d, p); Fresh(); Round("새 폴더로 복사", d, () => Go_(new JobSpec { Sources = { S("원본") }, Dest = S("대상"), Conflict = Conflict.Skip })); Round("파일 복사", d, () => Go_(new JobSpec { Sources = { S(@"원본\a.txt"), S(@"원본\안\b.txt") }, Dest = S("대상"), Conflict = Conflict.Skip }));
            W("되돌리기/대상/원본/안/남의 것.txt", "남"); Round("있던 폴더에 합치기", d, () => Go_(new JobSpec { Sources = { S("원본") }, Dest = S("대상"), Conflict = Conflict.Skip })); Round("같은 디스크로 이동", d, () => Go_(new JobSpec { Op = OpKind.Move, Sources = { S(@"원본\안"), S(@"원본\a.txt") }, Dest = S("대상"), Conflict = Conflict.Skip })); Round("합치며 이동", d, () => Go_(new JobSpec { Op = OpKind.Move, Sources = { S("원본") }, Dest = S("대상"), Conflict = Conflict.Skip }));
            Fresh(); W("되돌리기/대상/a.txt", "다른 a"); Round("이름을 바꿔 복사", d, () => Go_(new JobSpec { Sources = { S(@"원본\a.txt") }, Dest = S("대상"), Conflict = Conflict.Rename }));
            Fresh(); W("되돌리기/대상/a.txt", "다른 a"); Go_(new JobSpec { Sources = { S(@"원본\a.txt"), S(@"원본\안\b.txt") }, Dest = S("대상"), Conflict = Conflict.Overwrite }); Eq("덮어쓴 것은 미리 알림", UndoLog.Next.Warn != null, true); UndoLog.Undo(null); Eq("덮어쓴 것만 남음", File.ReadAllText(S(@"대상\a.txt")) + File.Exists(S(@"대상\b.txt")), "원본/a.txtFalse");
            // 다른 디스크
            string other = Path.Combine(Path.GetTempPath(), "swifthaul-undo-" + Guid.NewGuid().ToString("N").Substring(0, 6)); if (!Native.SameVolume(R, Path.GetTempPath())) try { Directory.CreateDirectory(other); Fresh(); Round("다른 디스크로 이동", d, () => Go_(new JobSpec { Op = OpKind.Move, Sources = { S("원본") }, Dest = other, Conflict = Conflict.Skip }), other); } finally { Directory.Delete(other, true); }
            // 그 사이 자리가 찼으면 덮어쓰지 않음
            Fresh(); Go_(new JobSpec { Op = OpKind.Move, Sources = { S(@"원본\a.txt") }, Dest = S("대상"), Conflict = Conflict.Skip }); W("되돌리기/원본/a.txt", "새로 생김"); var bad = UndoLog.Undo(null); Eq("찬 자리", bad.Count + File.ReadAllText(S(@"원본\a.txt")) + File.Exists(S(@"대상\a.txt")), "1새로 생김True"); var mj = Go_(new JobSpec { Sources = { S("원본") }, Dest = S("대상"), Mirror = true, Conflict = Conflict.Changed }); Eq("미러는 되돌리기에 없음", UndoLog.Next == null, true); Bin.TestRoot = null;
        }
        static void T_UndoSmall()
        {
            string d = Path.Combine(R, "작은 일"); Bin.TestRoot = Path.Combine(R, "bin-2"); foreach (var n in new[] { "a", "b", "c" }) W("작은 일/" + n + ".txt", n); W("작은 일/폴더/안.txt", "안"); string P(string n) => Path.Combine(d, n); UndoLog.Clear();
            Round("이름 바꾸기", d, () => Ops.Rename(It(P("a.txt")), "새 이름.txt")); Round("서로 맞바꾼 이름", d, () => { var u = NameTool.Run(new List<(string, string)> { (P("a.txt"), "b.txt"), (P("b.txt"), "a.txt") }, new List<string>()); UndoLog.Renamed(u.Select(x => (Path.Combine(d, x.old), x.path)).ToList()); }); Round("여러 단계 새 폴더", d, () => Ops.Mkdir(d, @"새것\안\더 안")); Round("지우기", d, () => { var j = Ops.Delete(new[] { It(P("b.txt")), It(P("폴더")) }, d, false); Wait(j); });
            Wait(Ops.Delete(new[] { It(P("c.txt")) }, d, false)); W("작은 일/c.txt", "다른 c"); Eq("되살릴 자리가 참", UndoLog.Undo(null).Count + File.ReadAllText(P("c.txt")), "1다른 c"); Eq("휴지통에 그대로", Bin.List().Count(e => e.Name == "c.txt"), 1); var it = Bin.Items().First(v => v.Name == "c.txt"); Eq("휴지통 칸", it.Extra + "/" + it.Size, d + "/1"); var bj = Ops.Unbin(new[] { it }, Path.Combine(d, "폴더")); Wait(bj); Eq("다른 곳으로 꺼내기", File.ReadAllText(P(@"폴더\c.txt")), "c"); Wait(Ops.Delete(new[] { It(P("a.txt")) }, d, false)); int n0 = Bin.List().Count; Wait(Ops.Delete(Bin.Items().Where(v => v.Name == "a.txt").ToList(), "bin:", true)); Eq("휴지통에서 완전히 지움", Bin.List().Count, n0 - 1);
            foreach (var junk in new[] { "", "xx", new string('z', 600) }) File.WriteAllText(Path.Combine(Bin.TestRoot, "$IJUNK" + junk.Length), junk); File.WriteAllText(Path.Combine(Bin.TestRoot, "$RJUNK600"), "x"); Eq("깨진 기록은 건너뜀", Bin.List().Count, n0 - 1); Eq("위치", Vfs.Parent("bin:C:\\x\\$R1") + Vfs.Parent("bin:") + Vfs.KindOf("bin:"), "bin:pc:Bin"); Bin.TestRoot = null; UndoLog.Clear();
        }
    }
}

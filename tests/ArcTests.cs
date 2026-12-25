// 압축 파일: 다 읽지 못한 것을 '비어 있음' · '이상 없음' 으로 여기지 않기 (4 GB · 7만 개짜리는 tests/zip64/check.py 가 다른 프로그램으로 확인)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using ZipNow;
namespace MapNow
{
    static partial class Tests
    {
        /// <summary>--zip count|test|add|remove 파일 [것] [안의 폴더]</summary>
        static int ZipTool(string[] a)
        {
            try
            {
                var no = default(CancellationToken); switch (a[1]) { case "count": Console.WriteLine(Zip.List(a[2]).Count); return 0; case "test": { var x = new Arc { Path = a[2], Kind = ArcKind.Zip, Native = true, Entries = Zip.List(a[2]) }; var r = Archive.Extract(x, null, null, ZipNow.Conflict.Skip, null, no, true); Console.WriteLine(r.Files + " " + string.Join(" | ", r.Errors.Take(3))); return r.Errors.Count > 0 ? 1 : 0; } case "add": { var r = Zip.Update(a[2], new[] { a[3] }, a[4], null, Level.Normal, null, no); Console.WriteLine(string.Join(" | ", r.Errors)); return r.Errors.Count > 0 ? 1 : 0; } case "remove": Zip.Update(a[2], null, null, new[] { a[3] }, Level.Normal, null, no); return 0; } return 2;
            }
            catch (Exception ex) { Console.WriteLine(ex.GetType().Name + ": " + ex.Message); return 3; }
        }
        static OpResult Un(string f, string to, ZipNow.Conflict c = ZipNow.Conflict.Overwrite, bool test = false, params string[] names) => Archive.Extract(Archive.Open(f, null), test ? null : to, names.Length > 0 ? names : null, c, null, default(CancellationToken), test);
        static string Er(Func<OpResult> f) { try { var r = f(); return r.Errors.Count > 0 ? "오류" : "ok" + r.Files; } catch (Exception ex) when (ex is IOException || ex is InvalidDataException) { return "오류"; } }
        static void T_ArcSilent()
        {
            string d = Dir_("압축"), z = d + @"\가.zip", to = d + @"\풀기"; F_(d + @"\1\같음.txt", "하나"); F_(d + @"\2\같음.txt", "둘"); F_(d + @"\3\폴더\a.txt", "a"); F_(d + @"\4\폴더\a.txt", "b"); Wait(Ops.Pack(new[] { d + @"\1\같음.txt", d + @"\2\같음.txt", d + @"\3\폴더", d + @"\4\폴더" }.Select(It).ToArray(), d, z, 5, null, null)); Eq("같은 이름을 모두 넣음", string.Join(",", Zip.List(z).Where(e => !e.IsDir).Select(e => e.Name).OrderBy(x => x, StringComparer.Ordinal)), "같음 (2).txt,같음.txt,폴더 (2)/a.txt,폴더/a.txt"); Eq("검사", Er(() => Un(z, null, test: true)), "ok4"); Eq("없는 것을 고르면 오류", Er(() => Un(z, to, ZipNow.Conflict.Skip, false, "없음.txt")), "오류"); F_(d + @"\옛.zip", "내 것"); File.WriteAllText(z + ".part", "사용자의 것"); Zip.Update(z, new[] { d + @"\1" }, "더", null, Level.Normal, null, default(CancellationToken)); Eq("사용자의 .part 는 그대로", Txt_(z + ".part"), "사용자의 것");
            // 압축 파일 안의 겹치는 이름
            using (var f = File.Create(d + @"\겹침.zip")) using (var a = new ZipArchive(f, ZipArchiveMode.Create)) foreach (var (n, t) in new[] { ("x.txt", "1"), ("X.txt", "2"), ("x.txt", "3") }) using (var w = new StreamWriter(a.CreateEntry(n).Open())) w.Write(t); Un(d + @"\겹침.zip", to); Eq("겹치는 이름은 모두 남김", string.Join(",", Directory.GetFiles(to).Select(File.ReadAllText).OrderBy(x => x)), "1,2,3");
            // gz: 잘림 · 여러 조각
            byte[] Gz(string t) { var m = new MemoryStream(); using (var g = new GZipStream(m, CompressionMode.Compress, true)) { var b = Encoding.UTF8.GetBytes(t); g.Write(b, 0, b.Length); } return m.ToArray(); } var one = Gz(string.Concat(Enumerable.Range(0, 3000).Select(i => i + " 줄\n"))); File.WriteAllBytes(d + @"\하나.log.gz", one); File.WriteAllBytes(d + @"\잘림.log.gz", one.Take(one.Length / 2).ToArray()); File.WriteAllBytes(d + @"\둘.log.gz", one.Concat(Gz("더 있음")).ToArray()); Eq("gz", Er(() => Un(d + @"\하나.log.gz", to)), "ok1"); F_(to + @"\잘림.log", "있던 것"); Eq("잘린 gz", Er(() => Un(d + @"\잘림.log.gz", to)) + Txt_(to + @"\잘림.log"), "오류있던 것"); Eq("이어 붙인 gz", Er(() => Un(d + @"\둘.log.gz", to, test: true)), "오류");
            // tar: 잘린 것 · 목록에서 못 알아본 줄
            if (ZipNow.Tar.Available) { string t = d + @"\나.tar"; Wait(Ops.Pack(new[] { It(d + @"\3\폴더"), It(d + @"\1\같음.txt") }, d, t, 5, null, null)); Eq("tar", Er(() => Un(t, to, test: true)), "ok2"); var b = File.ReadAllBytes(t); File.WriteAllBytes(d + @"\잘림.tar", b.Take(1600).ToArray()); Eq("잘린 tar", Er(() => Un(d + @"\잘림.tar", to, test: true)), "오류"); File.WriteAllBytes(d + @"\영.tar", new byte[20480]); Eq("0 만 든 tar", Er(() => Un(d + @"\영.tar", to, test: true)), "오류"); }
            // 꺼내지 못한 것을 옮긴 셈 치지 않음
            var ghost = new VItem { Name = "없음.txt", Path = "arc:" + z + "|없음.txt", Size = 1 }; long n0 = new FileInfo(z).Length; var mv = Ops.Transfer(new[] { ghost }, "arc:" + z + "|", to, true, new JobSpec { Conflict = Conflict.Overwrite }); Until(() => mv.State != JobState.Running && mv.State != JobState.Queued); Eq("없는 것을 꺼내 옮기기", mv.State + "" + (new FileInfo(z).Length == n0), "FailedTrue"); Eq("임시 파일 없음", Directory.GetFiles(d, "*zipnow~*", SearchOption.AllDirectories).Length, 0);
        }
    }
}

// 막대 · 셈 · 단축키 글 · 목록 파일 · 명령 줄 · Everything 설정 읽기
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MapNow.Find;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        static void T_BarCalc()
        {
            foreach (var (q, a) in new[] { ("1+2*3", "7"), ("(1+2)*3", "9"), ("2^10", "1024"), ("10/4", "2.5"), ("0.1+0.2", "0.3"), ("1,200*3", "3600"), ("15% * 200", "30"), ("200+10%", "220"), ("200-10%", "180"), ("sqrt(16)+1", "5"), ("-3+5", "2"), ("7%4", "3"), ("2(3+4)", "14"), ("12×3=", "36"), ("2-3-4", "-5"), ("2^3^2", "512"), ("-2^2", "-4") }) Eq("셈 " + q, Calc.Try(q), a);
            foreach (var q in new[] { "2024", "2024-12-25", "010-1234-5678", "v1.2", "report+plan", "1/0", "((((", "3 files", "IMG_20+1", "1+", "a*b", "-", "12.5", "1588-1234", "2024/12", "sqrt(", new string('(', 199) }) Eq("셈 아님 " + q.Substring(0, Math.Min(12, q.Length)), Calc.Try(q) ?? "없음", "없음");
        }
        static void T_BarBest()
        {
            var x = Small(); string B(string q) => string.Join(",", QuickBar.Best(x, q, default(CancellationToken)).Take(2).Select(v => v.Name)); Eq("막대: 이름이 앞에서 맞는 것 먼저", B("report"), "Report-final.pdf,report final v2.pdf"); Eq("막대: 초성", B("ㅅㅈ").Split(',')[0], "사진"); Eq("막대: 자판", B("dkssud").Split(',')[0].Normalize(), "안녕.md"); Eq("막대: 찾기 말도 됨", QuickBar.Best(x, "ext:mp4", default(CancellationToken)).Count, 1); Eq("막대: 없음", QuickBar.Best(x, "zzzz", default(CancellationToken)).Count, 0);
        }
        static void T_HotkeyText()
        {
            foreach (var (s, ok) in new[] { ("Win+Alt+F", true), ("Ctrl+Alt+Space", true), ("F9", true), ("F", false), ("Shift+F", false), ("Ctrl+", false), ("", false), ("Ctrl+Alt+7", true), ("Alt+`", true), ("Ctrl+Q+W", false) }) Eq("단축키 " + s, Hotkey.Parse(s, out _, out _), ok); Hotkey.Parse("Win+Alt+F", out var m, out var v); Eq("단축키 값", m + "/" + v, "9/70"); Eq("단축키 글", Hotkey.Text(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.D7, true), "Win+Ctrl+7"); foreach (var i in Hotkey.Ideas) Eq("추천 키 " + i, Hotkey.Parse(i, out _, out _), true);
        }
        static void T_ListFiles()
        {
            var x = Small(); string f = Path.Combine(R, "목록.efu"); var all = Search.Run(x, Query.Parse("", null), "path", false, false, default(CancellationToken)); int n = ListFile.Save(f, x, all.Ids); Eq("efu 저장 개수", n, x.Alive); var y = ListFile.Open(f); Eq("efu 왕복", string.Join(",", Q_(y, "").Split(',').OrderBy(s => s)), string.Join(",", Q_(x, "").Split(',').OrderBy(s => s))); int e = y.Find(@"C:\사진\2024 여행\영상 [1].mp4"); Eq("efu 크기 · 시각", y.Size(e) + "/" + Index.Time(y.Written(e)), (5L << 30) + "/" + Day0);
            File.WriteAllText(f, "Filename,Size,Date Modified,Date Created,Attributes\r\n\"C:\\Folder\\File, \"\"1\"\".txt\",1024,132537600000000000,,32\r\n\"C:\\Folder\\Sub\\\",,,2026-09-23T21:31:00,16\r\nrel\\b.txt,5,,,\r\n\\\\nas\\share\\c.txt,7,,,0x20\r\n"); y = ListFile.Open(f); Eq("Everything 이 만든 꼴", string.Join("|", Search.Run(y, Query.Parse("file:", null), "name", false, false, default(CancellationToken)).Ids.Select(y.FullPath).OrderBy(s => s)), string.Join("|", new[] { @"\\nas\share\c.txt", "C:\\Folder\\File, \"1\".txt", Path.Combine(R, @"rel\b.txt") }.OrderBy(s => s))); Eq("폴더 줄", y.IsDir(y.Find(@"C:\Folder\Sub")), true);
            string bad = "ok"; File.WriteAllText(f, "a,b\r\n1,2"); try { ListFile.Open(f); } catch (InvalidDataException) { bad = "오류"; } Eq("목록 파일 아님", bad, "오류"); foreach (var k in new[] { "csv", "tsv", "txt", "json" }) { ListFile.Save(Path.Combine(R, "목록." + k), x, all.Ids); } Eq("json 읽힘", MiniJson.Arr(MiniJson.Parse(File.ReadAllText(Path.Combine(R, "목록.json")))).Count, x.Alive); Eq("txt 줄", File.ReadAllLines(Path.Combine(R, "목록.txt")).Length, x.Alive);
        }
        static void T_FindCommandLine()
        {
            var x = Small(); string C(params string[] a) { var w = new StringWriter(); int c = FindCli.Exec(a.ToList(), x, w, default(CancellationToken)); return c + ":" + w.ToString().Trim().Replace("\r\n", "|").Normalize(); }
            Eq("cli", C("바다"), @"0:C:\사진\바다.jpg|C:\사진\2024 여행\바다.jpg"); Eq("cli -n -o", C("*.txt", "-n", "1", "-o", "1", "-name"), "0:hello world.txt"); Eq("cli 크기순", C("ext:jpg", "-sort", "size-descending", "-name", "-n", "2"), "0:산 정상.JPG|바다.jpg"); Eq("cli -count", C("ext:jpg", "-count"), "0:5"); Eq("cli 없음", C("zzz"), "1:"); Eq("cli 정규식", C("-r", "^img_\\d+", "-name"), "0:IMG_9.png|IMG_10.png"); Eq("cli /ad", C("/ad", "사진"), @"0:C:\사진"); Eq("cli -path", C("바다", "-path", @"C:\사진\2024 여행"), @"0:C:\사진\2024 여행\바다.jpg"); Eq("cli 모르는 옵션", C("x", "-zz").Split(':')[0], "2"); Eq("cli 틀린 값", C("size:abc").Split(':')[0], "2"); Eq("cli -size", C("wfn:readme.txt", "-size", "-name"), "0:6 ReadMe.TXT|             5 readme.txt"); Eq("cli csv", C("wfn:noext", "-csv").Contains(@"noext,C:\Docs,100,2026-03-10 12:00:00"), true); Eq("cli 빈칸 든 말", C("report final v2.pdf", "-name"), "0:report final v2.pdf");
        }
        static void T_EverythingSettings()
        {
            string d = Path.Combine(R, "Everything"); Directory.CreateDirectory(d); string ini = Path.Combine(d, "Everything.ini"); File.WriteAllText(ini, "; made up\r\n[Everything]\r\nexclude_list_enabled=1\r\nexclude_folders=\"C:\\\\Temp files\",\"D:\\\\Old\"\r\nexclude_files=*.tmp;*.lnk\r\nexclude_hidden_files_and_folders=1\r\nfolders=\"\\\\\\\\nas\\\\share\"\r\ntoggle_window_key=838\r\n"); File.WriteAllText(Path.Combine(d, "Filters.csv"), "Name,Case,Whole Word,Path,Diacritics,Regex,Search,Macro,Key\r\n\"EVERYTHING\",0,0,0,0,0,\"\",\"\",\r\n\"내 사진\",0,0,1,0,0,\"ext:jpg;png\",\"my\",\r\n"); File.WriteAllText(Path.Combine(d, "Bookmarks.csv"), "Name,Case,Whole Word,Path,Diacritics,Regex,Search,Filter,Sort,Sort Ascending\r\n\"큰 것\",1,0,0,0,0,\"size:>1gb\",\"\",\"Size\",0\r\n"); var stamp = File.GetLastWriteTimeUtc(ini);
            var g = EverythingImport.Read(ini); Eq("제외 폴더", string.Join("|", g.Folders), @"C:\Temp files|D:\Old"); Eq("제외 파일", g.Files + g.Hidden + g.System, "*.tmp;*.lnkTrueFalse"); Eq("더한 폴더", string.Join("|", g.Extra), @"\\nas\share"); Eq("단축키", g.Hot, "Ctrl+Alt+F"); Eq("거르개", g.Filters.Single().Name + "/" + g.Filters[0].Query + "/" + g.Filters[0].Macro, "내 사진/path:ext:jpg;png/my"); Eq("즐겨찾기", g.Marks.Single().Name + g.Marks[0].Sort + g.Marks[0].Desc + (g.Marks[0].Opt & 1), "큰 것sizeTrue1"); Eq("읽기만 함", File.GetLastWriteTimeUtc(ini), stamp);
            EverythingImport.Apply(g, new[] { true, true, true, false, false }); Eq("옮긴 제외", Search.Ex.Folders.Count + Search.Ex.Files, "2*.tmp;*.lnk"); EverythingImport.Apply(g, new[] { true, true, true, false, false }); Eq("두 번 해도 한 벌", Search.Ex.Folders.Count + "/" + RunLog.Own.Count + "/" + RunLog.Marks.Count, "2/1/1"); Eq("매크로로 씀", Q_(Small(), "my: 바다"), "바다.jpg,바다.jpg"); Search.Ex = new Exclude(); RunLog.Own.Clear(); RunLog.Marks.Clear();
        }
        static void T_ServiceProgram() { var b = typeof(ServiceSetup).Assembly.GetManifestResourceNames(); Eq("시험판에는 서비스 없음", b.Contains("SwiftIndex.exe"), false); Eq("시험에서는 권한을 묻지 않음", ServiceSetup.Elevate("install"), ServiceSetup.Declined); Eq("서비스 상태를 묻지 않음", ServiceSetup.Installed, false); }
    }
}

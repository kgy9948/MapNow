// 1.9.0: 온라인에만 있는 파일 · 폴더 여는 프로그램(메모리 레지스트리) · 정보 고치기 · 먼저 보기 · 짝 · 최근 파일 · 라이브러리
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MapNow.Find;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        static void T_NineCloud()
        {
            string d = Dir_("구름"), on = d + @"\온라인.txt", here = d + @"\여기.txt"; F_(on, "비밀 낱말"); F_(here, "비밀 낱말"); F_(d + @"\안\그림.png", "x"); File.SetAttributes(on, FileAttributes.Offline); File.SetAttributes(d + @"\안\그림.png", FileAttributes.Offline); Environment.SetEnvironmentVariable("SWIFT_TEST_CLOUD", d); typeof(Cloud).GetField("_roots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, null); try
            {
                Eq("온라인인지", Cloud.Online(on) + "" + Cloud.Online(here), "TrueFalse"); Eq("상태 글", Cloud.Text(It(on)) + "/" + Cloud.Text(It(here)), "온라인에만/이 PC 에 있음"); Eq("밖은 빈칸", Cloud.Text(It(R)), ""); var (n, z) = Cloud.Count(new[] { It(d) }); Eq("안까지 셈", n, 2);
                FileText.Away = 0; Eq("content: 는 열지 않음", (FileText.Read(on) ?? "안 엶") + FileText.Read(here) + FileText.Away, "안 엶비밀 낱말1"); Eq("정보 열도", Props.Can(It(d + @"\안\그림.png")), false); File.Copy(here, d + @"\둘째.txt"); File.WriteAllBytes(d + @"\이름없는것", new byte[] { 0x50, 0x4B, 3, 4 }); Eq("모르는 파일 알아보기", ZipNow.Zip.IsZip(d + @"\이름없는것"), true); File.SetAttributes(d + @"\이름없는것", FileAttributes.Offline); Eq("온라인이면 알아보려고 열지 않음", ZipNow.Zip.IsZip(d + @"\이름없는것"), false);
                var hits = new List<string>(); var s = new FindSpec { Text = "비밀" }; s.Roots.Add(d); Finder.Run(s, v => { lock (hits) hits.Add(v.Name); }, null, default(CancellationToken)); Eq("내용 찾기", string.Join(",", hits.OrderBy(x => x)) + s.Skipped, "둘째.txt,여기.txt3"); Eq("같은 파일 찾기", string.Join(",", Finder.Duplicates(new[] { It(on), It(here), It(d + @"\둘째.txt") }, false, true, null, default(CancellationToken)).SelectMany(x => x).Select(v => v.Name).OrderBy(x => x)), "둘째.txt,여기.txt"); Eq("그림도 저장된 것만", Icons.ShellImage(d + @"\안\그림.png", 64) == null, true);
                Wait(Cloud.Set(new[] { It(d + @"\안") }, true)); Eq("항상 두기 표시", Cloud.State(It(d + @"\안\그림.png")) + "" + Cloud.State(It(d + @"\안")), "33"); Wait(Cloud.Set(new[] { It(here) }, false)); Eq("비우기 표시만, 내용은 그대로", (Native.GetFileAttributesW(here) & Cloud.Unpinned) != 0 && File.ReadAllText(here) == "비밀 낱말", true); string e = "ok"; try { Cloud.Set(new[] { It(R) }, true); } catch (IOException) { e = "막음"; } Eq("OneDrive 밖", e, "막음");
            }
            finally { Environment.SetEnvironmentVariable("SWIFT_TEST_CLOUD", null); foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); }
        }
        sealed class MemReg : IReg
        {
            public readonly SortedDictionary<string, string> D = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase); public readonly SortedSet<string> K = new SortedSet<string>(StringComparer.OrdinalIgnoreCase); public int Fail = -1; void Tick() { if (Fail == 0) throw new IOException("멈춤"); if (Fail > 0) Fail--; }
            public string Get(string k, string n) => D.TryGetValue(k + "\0" + n, out var v) ? v : null; public void Set(string k, string n, string v) { Tick(); for (var q = k; !string.IsNullOrEmpty(q); q = Path.GetDirectoryName(q)) K.Add(q); D[k + "\0" + n] = v; } public void Del(string k, string n) { Tick(); D.Remove(k + "\0" + n); } public bool Has(string k) => K.Contains(k); public void Prune(string k) { Tick(); if (!D.Keys.Any(x => x.StartsWith(k + "\0", StringComparison.OrdinalIgnoreCase)) && !K.Any(x => x.StartsWith(k + "\\", StringComparison.OrdinalIgnoreCase))) K.Remove(k); } public override string ToString() => string.Join("|", D.Select(x => x.Key.Replace("\0", "@") + "=" + x.Value)) + "#" + string.Join("|", K);
        }
        static void T_NineFolderHandler()
        {
            const string C = @"Software\Classes\", exe = @"C:\앱\SwiftHaul.exe"; string e = "ok"; FolderHandler.Store = null; try { FolderHandler.SetFolders(true, exe); } catch (InvalidOperationException) { e = "막음"; } Eq("시험에서는 진짜 레지스트리를 열지 않음", e, "막음"); try
            {
                foreach (var prior in new[] { false, true })
                {
                    var r = new MemReg(); FolderHandler.Store = r; if (prior) { r.Set(C + @"Directory\shell", "", "other"); r.Set(C + @"Directory\shell\other\command", "", "x.exe"); r.Set(C + @"CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command", "", "y.exe"); } else r.Set(@"Software\Classes", "a", "b"); string was = r.ToString(), w = prior ? "앞의 값이 있을 때" : "아무것도 없을 때";
                    Eq(w + ": 꺼짐이 기본", FolderHandler.FoldersOn + "" + FolderHandler.WinEOn, "FalseFalse"); FolderHandler.SetFolders(true, exe); FolderHandler.SetWinE(true, exe); FolderHandler.SetFolders(true, exe); Eq(w + ": 켜짐", FolderHandler.FoldersOn + "" + FolderHandler.WinEOn, "TrueTrue"); Eq(w + ": 명령", r.Get(C + @"Drive\shell\swifthaul\command", ""), "\"" + exe + "\" open \"%1\""); FolderHandler.Sync(@"D:\새 자리\SwiftHaul.exe"); Eq(w + ": 옮긴 앱", r.Get(C + @"Directory\shell\swifthaul\command", ""), "\"D:\\새 자리\\SwiftHaul.exe\" open \"%1\""); FolderHandler.Remove(); Eq(w + ": 끄면 처음과 같음", r.ToString(), was);
                    // 켜다가 어디서 멈춰도 끄면 처음과 같고, 명령 없이 기본만 바뀐 때는 없음
                    for (int n = 0; n < 40; n++) { r.Fail = n; bool cut = false; try { FolderHandler.SetFolders(true, exe); FolderHandler.SetWinE(true, exe); } catch (IOException) { cut = true; } r.Fail = -1; foreach (var c in new[] { "Directory", "Drive" }) if (r.Get(C + c + @"\shell", "") == "swifthaul" && r.Get(C + c + @"\shell\swifthaul\command", "") == null) Eq("기본만 바뀜 " + n, 1, 0); FolderHandler.Remove(); if (r.ToString() != was) { Eq(w + ": 멈춘 뒤 " + n, r.ToString(), was); break; } if (!cut) break; } _ok++;
                    FolderHandler.SetFolders(true, exe); r.Set(C + @"Directory\shell", "", "third"); FolderHandler.Remove(); Eq(w + ": 그 사이 남이 바꾼 것은 그대로", r.Get(C + @"Directory\shell", ""), "third");
                }
            }
            finally { FolderHandler.Store = null; }
        }
        static void T_NineTags()
        {
            string d = Dir_("정보"), p = d + @"\사진.jpg"; using (var b = new Bitmap(120, 80)) { using (var g = Graphics.FromImage(b)) g.Clear(Color.SteelBlue); b.Save(p, System.Drawing.Imaging.ImageFormat.Jpeg); } var t0 = new DateTime(2024, 5, 6, 7, 8, 9); File.SetLastWriteTime(p, t0); long n0 = new FileInfo(p).Length; var raw = File.ReadAllBytes(p);
            var was = Tags.Set(p, new Dictionary<string, string> { ["tags"] = "여름; 바다", ["mtitle"] = "제주 앞바다", ["rating"] = "75" }); var g1 = Tags.Get(p); Eq("적은 값", g1["tags"].Replace(" ", "") + "/" + g1["mtitle"] + "/" + g1["rating"], "여름;바다/제주 앞바다/75"); Eq("날짜 그대로", File.GetLastWriteTime(p), t0); using (var b = new Bitmap(p)) Eq("그림 그대로", b.Width + "x" + b.Height + b.GetPixel(60, 40).B / 10, "120x8018"); Eq("같은 값이면 안 씀", Tags.Set(p, new Dictionary<string, string> { ["mtitle"] = "제주 앞바다" }) == null, true);
            Bin.TestRoot = Path.Combine(R, "bin-t"); UndoLog.Clear(); string txt = d + @"\글.txt"; F_(txt, "글"); var j = Tags.Apply(new[] { p, txt }, new Dictionary<string, string> { ["mtitle"] = "바꾼 제목" }, true, d); Wait(j); Eq("못 적는 파일은 그대로 알림", j.Failed.Count + Txt_(txt) + Directory.GetFiles(d).Length, "1글2"); Eq("되돌리기", UndoLog.Undo(null).Count + Tags.Get(p)["mtitle"], "0제주 앞바다"); Eq("다시", UndoLog.Again().Count + Tags.Get(p)["mtitle"], "0바꾼 제목"); Tags.Set(p, new Dictionary<string, string> { ["mtitle"] = "또 고침" }); Eq("그 뒤에 고쳤으면 그대로", UndoLog.Undo(null).Count + Tags.Get(p)["mtitle"], "1또 고침"); Bin.TestRoot = null; UndoLog.Clear();
            var before = File.ReadAllBytes(p); string er = "ok"; Tags.Before = q => File.AppendAllText(q, "x"); try { Tags.Set(p, new Dictionary<string, string> { ["mtitle"] = "늦음" }); } catch (IOException) { er = "그만둠"; } finally { Tags.Before = null; } Eq("고치는 사이 바뀐 파일", er + (new FileInfo(p).Length - before.Length) + Directory.GetFiles(d).Length, "그만둠12"); File.SetAttributes(p, FileAttributes.ReadOnly); er = "ok"; try { Tags.Set(p, new Dictionary<string, string> { ["mtitle"] = "z" }); } catch (IOException) { er = "그만둠"; } Eq("읽기 전용", er, "그만둠"); File.SetAttributes(p, FileAttributes.Normal);
        }
        static void T_NinePlan()
        {
            string d = Dir_("계획"), a = d + @"\원본", b = d + @"\대상"; Bin.TestRoot = Path.Combine(R, "bin-p"); void P(string n, string s, string t, int ds, int dt) { var when = new DateTime(2025, 1, 1); if (s != null) { F_(a + "\\" + n, s); File.SetLastWriteTime(a + "\\" + n, when.AddDays(ds)); } if (t != null) { F_(b + @"\원본\" + n, t); File.SetLastWriteTime(b + @"\원본\" + n, when.AddDays(dt)); } }
            void Reset() { if (Directory.Exists(d)) Engine.DeleteTree(d); P("같음.txt", "1", "1", 0, 0); P("새것.txt", "새", "옛것", 5, 0); P("옛것.txt", "옛", "새것", 0, 5); P(@"안\다름.txt", "가", "나나", 0, 0); P(@"안\혼자.txt", "혼자", null, 0, 0); P("뺌.tmp", "x", null, 0, 0); UndoLog.Clear(); }
            foreach (var op in new[] { OpKind.Copy, OpKind.Move })
            {
                Reset(); var spec = new JobSpec { Op = op, Sources = { a }, Dest = b, Exclude = { "*.tmp" } }; string s0 = Snap(d); var p = MovePlan.Make(spec, null, default(CancellationToken)); Eq("보기만 함 " + op, Snap(d), s0); Eq("개수", p.Files + "/" + p.Clashes.Count + "/" + string.Join(",", p.Clashes.OrderBy(c => c.Kind).Select(c => c.Kind)), "5/4/Same,Newer,Older,Different"); foreach (var c in p.Clashes) c.Do = c.Kind == ClashKind.Newer ? ConflictChoice.Rename : c.Do;
                // 본 뒤에 하나가 바뀌고 하나가 새로 생김
                var j = Go_(p.Ready()); Eq("계획대로 " + op, Txt_(b + @"\원본\새것.txt") + Txt_(b + @"\원본\새것 (2).txt") + Txt_(b + @"\원본\옛것.txt") + Txt_(b + @"\원본\안\다름.txt") + Txt_(b + @"\원본\안\다름 (2).txt") + Txt_(b + @"\원본\안\혼자.txt") + j.State, "옛것새새것나나가혼자Done"); var bad = UndoLog.Undo(null); Eq("한 번에 되돌림 " + op + string.Join(";", bad), Snap(d), s0);
                Reset(); p = MovePlan.Make(new JobSpec { Op = op, Sources = { a }, Dest = b }, null, default(CancellationToken)); foreach (var c in p.Clashes) c.Do = ConflictChoice.Overwrite; F_(b + @"\원본\새것.txt", "그 사이 바뀜"); F_(b + @"\원본\안\혼자.txt", "그 사이 생김"); j = Go_(p.Ready()); Eq("본 뒤에 바뀐 것은 둘 다 남김 " + op, Txt_(b + @"\원본\새것.txt") + Txt_(b + @"\원본\새것 (2).txt") + Txt_(b + @"\원본\안\혼자.txt") + Txt_(b + @"\원본\안\혼자 (2).txt") + Txt_(b + @"\원본\옛것.txt") + j.Notes.Count(n => n.Contains("둘 다 남김")), "그 사이 바뀜새그 사이 생김혼자옛2");
            }
            Reset(); Eq("할 수 없는 것", MovePlan.Make(new JobSpec { Sources = { a, d + @"\없음" }, Dest = a + @"\안" }, null, default(CancellationToken)).Stops.Count, 2); F_(b + @"\파일", "x"); F_(d + @"\파일\z.txt", "z"); Eq("파일 위에 폴더", MovePlan.Make(new JobSpec { Sources = { d + @"\파일" }, Dest = b }, null, default(CancellationToken)).Stops.Count, 1);
            // 자주 쓰는 짝
            Pair.All = new List<Pair> { new Pair { Name = "사진 \"옮기기\"", Src = a, Dest = b, Move = true, Exclude = "*.tmp" } }; var q = Pair.All.Single(); Eq("짝 저장", q.Name + q.Move + q.Inside, "사진 \"옮기기\"TrueTrue"); var sp = q.Spec(); Eq("안의 것만", string.Join(",", sp.Sources.Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal)), "같음.txt,뺌.tmp,새것.txt,안,옛것.txt"); string e = "ok"; try { new Pair { Src = a + "없음", Dest = b }.Spec(); } catch (IOException) { e = "없음"; } Eq("원본이 없음", e, "없음"); Pair.All = new List<Pair>(); Bin.TestRoot = null; UndoLog.Clear();
        }
        static void T_NineLists()
        {
            string d = Dir_("목록들"), rec = d + @"\최근", lib = d + @"\라이브러리"; Directory.CreateDirectory(rec); Directory.CreateDirectory(lib); F_(d + @"\문서\하나.txt", "1"); F_(d + @"\문서\둘.txt", "2"); F_(d + @"\더\셋.txt", "3"); void Lnk(string n, string to, int min) { Vfs.Sta(() => { ShellLink.Create(rec + @"\" + n + ".lnk", to); return 0; }); File.SetLastWriteTime(rec + @"\" + n + ".lnk", DateTime.Now.AddMinutes(-min)); } Lnk("a", d + @"\문서\하나.txt", 5); Lnk("b", d + @"\문서\둘.txt", 1); Lnk("c", d + @"\문서", 0); Lnk("d", d + @"\문서\하나.txt", 9); F_(d + @"\지움.txt", "x"); Lnk("e", d + @"\지움.txt", 2); File.Delete(d + @"\지움.txt"); F_(rec + @"\깨짐.lnk", "zz");
            Environment.SetEnvironmentVariable("SWIFT_TEST_RECENT", rec); Environment.SetEnvironmentVariable("SWIFT_TEST_LIBS", lib); try
            {
                Eq("최근 파일 (새것부터 · 폴더와 없어진 것 빼고)", string.Join(",", WinLists.Recent().Select(v => v.Name)), "둘.txt,하나.txt"); string X(params string[] f) => "<?xml version=\"1.0\"?><libraryDescription xmlns=\"http://schemas.microsoft.com/windows/2009/library\"><searchConnectorDescriptionList>" + string.Concat(f.Select(p => "<searchConnectorDescription><simpleLocation><url>" + p + "</url></simpleLocation></searchConnectorDescription>")) + "</searchConnectorDescriptionList></libraryDescription>"; File.WriteAllText(lib + @"\Documents.library-ms", X(d + @"\문서", d + @"\더", d + @"\없는 곳")); File.WriteAllText(lib + @"\깨짐.library-ms", "<x"); File.WriteAllText(lib + @"\나쁨.library-ms", "<!DOCTYPE a [<!ENTITY z SYSTEM \"file:///c:/windows/win.ini\">]>" + X("&z;"));
                Eq("라이브러리", string.Join(",", Vfs.List("lib:", default(CancellationToken)).Select(v => v.Name).OrderBy(x => x)), "깨짐,나쁨,문서"); Eq("합친 목록", string.Join(",", Vfs.List("lib:Documents", default(CancellationToken)).Select(v => v.Name).OrderBy(x => x)), "둘.txt,셋.txt,하나.txt"); Eq("깨진 것은 빈 목록", Vfs.List("lib:깨짐", default(CancellationToken)).Count + WinLists.Folders("나쁨").Count + WinLists.Folders(@"..\x").Count, 0); Eq("위치", Vfs.Parent("lib:Documents") + Vfs.Parent("lib:") + Vfs.Parent("recent:") + Vfs.KindOf("recent:") + Vfs.Title("lib:Documents"), "lib:pc:pc:Recent문서");
            }
            finally { Environment.SetEnvironmentVariable("SWIFT_TEST_RECENT", null); Environment.SetEnvironmentVariable("SWIFT_TEST_LIBS", null); }
        }
        static void T_NineGrid()
        {
            using (var f = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) }) using (var g = new FileGrid { Width = 500, Height = 400 })
            {
                var h = g.Handle; g.Cols = new List<(GCol, int)> { (GCol.All[0], 200), (GCol.All[2], 80) }; g.SetItems(Enumerable.Range(0, 30).Select(i => GI("파일 " + i.ToString("00"), i, DateTime.Now)), null, false); int r0 = g.RowH; void Click(int x, int y) { typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(g, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) }); }
                FileGrid.Checks = true; try { int head = r0; Click(14, head + r0 * 2 + r0 / 2); Click(14, head + r0 * 4 + r0 / 2); Eq("칸을 누르면 하나씩 더함", string.Join(",", g.Targets().Select(v => v.Name)), "파일 02,파일 04"); Click(14, head + r0 * 2 + r0 / 2); Eq("다시 누르면 뺌", g.Marked.Count, 1); Click(150, head + r0 * 5 + r0 / 2); Eq("이름을 누르면 그것만", g.Marked.Count + g.Current.Name, "0파일 05"); Click(14, 8); Eq("머리의 칸은 모두", g.Marked.Count, 30); Click(14, 8); Eq("한 번 더는 없음", g.Marked.Count, 0); } finally { FileGrid.Checks = false; }
                FileGrid.Roomy = true; try { Eq("넓은 줄", g.RowH > r0 * 1.4, true); g.Pan(-g.RowH * 3 - 5); g.Pan(-g.RowH + 5); g.GoIndex(g.CursorIndex); g.Pan(g.RowH * 100); _ok++; } finally { FileGrid.Roomy = false; }
            }
        }
    }
}

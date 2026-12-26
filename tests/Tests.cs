// 파일 관리자 알맹이 시험 (창 없음):  CmdrTests.exe <빈 시험 폴더>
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
        static int _ok, _bad; static string R;
        static void Eq(string n, object a, object b) { if (Equals(a?.ToString(), b?.ToString())) _ok++; else { _bad++; Console.WriteLine("FAIL " + n + "\n   got  " + a + "\n   want " + b); } }
        static void Try(string n, Action a) { try { a(); } catch (Exception ex) { _bad++; Console.WriteLine("FAIL " + n + " threw " + ex); } }
        static string W(string rel, string text = "x", Encoding e = null) { var p = Path.Combine(R, rel.Replace('/', '\\')); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text, e ?? new UTF8Encoding(false)); return p; }
        static VItem It(string p) { var n = Vfs.List(Vfs.Parent(p), default(CancellationToken)).First(x => string.Equals(x.Name, Vfs.Title(p), StringComparison.OrdinalIgnoreCase)); return n; }
        static Job Wait(Job j) { while (j.State == JobState.Queued || j.State == JobState.Running) Thread.Sleep(20); return j; }

        [STAThread] static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8; if (a.Length > 0 && a[0] == "-s") return FakeAdb(a); if (a.Length > 0 && a[0].StartsWith("--")) return FindTool(a); R = Path.GetFullPath(a[0]); if (Directory.Exists(R) && Directory.EnumerateFileSystemEntries(R).Any()) { Console.WriteLine("빈 폴더를 주세요"); return 2; } Directory.CreateDirectory(R);
            Kit.Meta = new AppMeta { Name = "MapNowTests", Repo = "x/x", DescKo = "", DescEn = "" }; File.WriteAllText(Path.Combine(Kit.ExeDir, "portable.txt"), ""); I18n.Init("ko"); Kit.Set("conflict", "overwrite");
            foreach (var m in typeof(Tests).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Where(m => m.Name.StartsWith("T_") && (a.Length < 2 || m.Name.StartsWith("T_" + a[1])))) Try(m.Name, () => { try { m.Invoke(null, null); } catch (System.Reflection.TargetInvocationException ex) { throw ex.InnerException; } });
            Console.WriteLine($"ok {_ok} · fail {_bad}"); return _bad == 0 ? 0 : 1;
        }

        static void T_Paths()
        {
            Eq("parent", Vfs.Parent(@"C:\a\b"), @"C:\a"); Eq("parent root", Vfs.Parent(@"C:\a"), @"C:\"); Eq("parent drive", Vfs.Parent(@"C:\"), "pc:"); Eq("parent unc", Vfs.Parent(@"\\s\x\y"), @"\\s\x"); Eq("arc parent", Vfs.Parent(@"arc:C:\t\z.zip|a/b"), @"arc:C:\t\z.zip|a"); Eq("arc out", Vfs.Parent(@"arc:C:\t\z.zip|"), @"C:\t"); Eq("net", Vfs.Parent("net:s|/a/b"), "net:s|/a"); Eq("reg", Vfs.Parent(@"reg:HKCU\Software"), "reg:HKCU"); Eq("adb", Vfs.Parent("adb:S:/storage/emulated/0/a"), "adb:S:/storage/emulated/0"); Eq("adb root", Vfs.Parent("adb:S:/storage/6F-1"), "pc:");
            Eq("norm rel", Vfs.Normalize("..", @"C:\Windows\System32"), @"C:\Windows"); Eq("norm env", Vfs.Normalize("%WINDIR%"), Environment.GetEnvironmentVariable("WINDIR")); Eq("norm reg", Vfs.Normalize(@"HKEY_CURRENT_USER\Software"), @"reg:HKEY_CURRENT_USER\Software"); Eq("join", Vfs.Join(@"arc:C:\z.zip|", "a"), @"arc:C:\z.zip|a"); Eq("crumbs", string.Join(">", Vfs.Crumbs(@"C:\a\b").Select(x => x.text)), "내 PC>C:>a>b");
        }
        /// <summary>실제 서버와 (환경 변수 MAPNOW_NET="sftp:2222;ftp:2121" 일 때만, 127.0.0.1 · 사용자 t · 비밀번호 t)</summary>
        static void T_Net()
        {
            var env = Environment.GetEnvironmentVariable("MAPNOW_NET"); if (string.IsNullOrEmpty(env)) return; ClientNow.Trust.Ask = (h, fp, c) => true;
            foreach (var e in env.Split(';'))
            {
                var p = e.Split(':'); string n = "시험 " + p[0], root = "net:" + n + "|/"; var site = new ClientNow.Site { Name = n, Proto = p[0], Host = "127.0.0.1", Port = int.Parse(p[1]), User = "t", SavePass = true }; site.Password = "t"; ClientNow.Sites.All.Add(site);
                string src = "net-" + p[0] + "/보낼 것"; for (int i = 0; i < 40; i++) W(src + "/안/f" + i + ".txt", "내용 " + i); var big = new byte[6 << 20]; new Random(3).NextBytes(big); File.WriteAllBytes(Path.Combine(R, src.Replace('/', '\\'), "큰.bin"), big); string dir = Path.Combine(R, "net-" + p[0]);
                List<VItem> Ls(string l) => Vfs.List(l, default(System.Threading.CancellationToken)); void Go(Job j) { for (int i = 0; i < 600 && (j.State == JobState.Running || j.State == JobState.Queued); i++) System.Threading.Thread.Sleep(50); Eq(p[0] + " job " + j.Name, j.State + "/" + j.Failed.Count + (j.Failed.Count > 0 ? j.Failed[0].Error : ""), "Done/0"); }
                Go(Ops.Transfer(Ls(dir).ToList(), dir, root, false)); Eq(p[0] + " list", string.Join(",", Ls(root + "보낼 것").Select(v => v.Name).OrderBy(x => x)), "안,큰.bin"); Eq(p[0] + " count", Ls(root + "보낼 것/안").Count, 40);
                Ops.Rename(Ls(root + "보낼 것").First(v => v.Name == "큰.bin"), "새 이름.bin"); Ops.Mkdir(root, "빈 폴더"); string back = Path.Combine(R, "back-" + p[0]); Directory.CreateDirectory(back); Go(Ops.Transfer(Ls(root).Where(v => v.Name == "보낼 것").ToList(), root, back, false));
                Eq(p[0] + " bytes", Sum.Of(Path.Combine(back, "보낼 것", "새 이름.bin"), "SHA256", default(System.Threading.CancellationToken)), Sum.Of(Path.Combine(dir, "보낼 것", "큰.bin"), "SHA256", default(System.Threading.CancellationToken))); Eq(p[0] + " text", File.ReadAllText(Path.Combine(back, "보낼 것", "안", "f7.txt")), "내용 7");
                Go(Ops.Delete(Ls(root), root, true)); Eq(p[0] + " deleted", Ls(root).Count, 0); Net.Close(n);
            }
        }
        static void T_Names()
        {
            var t = new DateTime(2024, 3, 5, 7, 8, 9); string A(string n, string e, string nm, int i = 0, Action<NameTool.Rule> f = null) { var r = new NameTool.Rule { Name = n, Ext = e }; f?.Invoke(r); return NameTool.Apply(r, nm, false, t, 10, "부모", i); }
            Eq("keep", A("[N]", "[E]", "a.b.txt"), "a.b.txt"); Eq("counter", A("x[C:3]", "[E]", "a.txt", 4, r => r.Start = 10), "x014.txt"); Eq("range", A("[N2-3]_[N-2]", "[E]", "abcdef.txt"), "bc_ef.txt"); Eq("date", A("[Y]-[M]-[D] [h][m][s] [P]", "[E]", "a.txt"), "2024-03-05 070809 부모.txt");
            Eq("find", A("[N]", "[E]", "a a.TXT", 0, r => { r.Find = "a"; r.With = "$1"; r.Case = 5; }), "$1 $1.txt"); Eq("regex", A("[N]", "[E]", "img12.jpg", 0, r => { r.Find = @"(\D+)(\d+)"; r.With = "$2-$1"; r.Regex = true; r.Where = 1; }), "12-img.jpg"); Eq("tidy", NameTool.Quick.First(q => q.id == "tidy").f("Aa_AA.aAA", "aAa"), "Aa Aa Aaa.aaa");
            Eq("bad", NameTool.Bad("con.txt") != null && NameTool.Bad("a?b") != null && NameTool.Bad("ok.txt") == null, true);
            var p = new[] { W("ren/a.txt", "A"), W("ren/b.txt", "B"), W("ren/c.txt", "C") }; var l = new List<(string, string)> { (p[0], "b.txt"), (p[1], "a.txt"), (p[2], "C.TXT") }; Eq("check swap", NameTool.Check(l).All(x => x == null), true); var er = new List<string>(); var un = NameTool.Run(l, er); Eq("swap", File.ReadAllText(p[0]) + File.ReadAllText(p[1]) + er.Count, "BA0"); Eq("case only", Directory.GetFiles(R + "/ren", "c.txt")[0].EndsWith("C.TXT"), true);
            NameTool.Run(un, er); Eq("undo", File.ReadAllText(p[0]) + File.ReadAllText(p[1]), "AB"); Eq("clash", NameTool.Check(new List<(string, string)> { (p[0], "b.txt") })[0], "이미 있는 이름");
        }
        static void T_Text()
        {
            Eq("eol", TextTool.Eol("a\r\nb\rc\n", "\n"), "a\nb\nc\n"); Eq("tabs", TextTool.Tabs("a\tb", 4), "a   b"); Eq("sort", TextTool.SortLines("h\nb\na\nB\n", new TextTool.SortOpt { Head = 1, Dedup = true }), "h\na\nb\n"); Eq("sort num", TextTool.SortLines("x 10\nx 9", new TextTool.SortOpt { By = 2 }), "x 9\nx 10"); Eq("sort item", TextTool.SortLines("1,b\n2,a", new TextTool.SortOpt { Sep = ',', Item = 2 }), "2,a\n1,b");
            Eq("json", TextTool.Json("{\"a\":[1,{}, \"x\\\"y\"],\"n\":123456789012345678901}", false), "{\n  \"a\": [\n    1,\n    {},\n    \"x\\\"y\"\n  ],\n  \"n\": 123456789012345678901\n}"); Eq("json c", TextTool.Json("{ \"a\" : [ ] }", true), "{\"a\":[]}"); try { TextTool.Json("[1", false); Eq("json bad", 1, 0); } catch (FormatException) { _ok++; }
            Eq("xml", TextTool.Xml("<a><b/></a>", false), "<a>\r\n  <b />\r\n</a>"); var p = W("t/k.txt", "가나다", Encoding.GetEncoding(949)); var d = TextTool.Load(p); Eq("cp949", d.Text, "가나다"); TextTool.Save(p, "라마", d.Enc, true); Eq("save", TextTool.Load(p).Text + File.Exists(p + ".bak"), "라마True");
        }
        static void T_Sum()
        {
            var p = W("s/123.txt", "123456789"); Eq("crc", Sum.Of(p, "CRC32", default(CancellationToken)), "cbf43926"); Eq("md5", Sum.Of(p, "MD5", default(CancellationToken)), "25f9e794323b453885f5181f1b624d0b"); Eq("sha256", Sum.Of(p, "SHA256", default(CancellationToken)).Substring(0, 16), "15e2b0d3c33891eb"); Eq("xx", Sum.Of(p, "xxHash64", default(CancellationToken)), "8cb841db40e6ae83");
            var f = W("s/x.sfv", "; c\n123.txt CBF43926\n25f9e794323b453885f5181f1b624d0b *a b.txt\nSHA1 (q.bin) = " + new string('a', 40)); Eq("parse", string.Join("|", Sum.Parse(f).Select(x => x.name + ":" + x.kind)), "123.txt:CRC32|a b.txt:MD5|q.bin:SHA1"); Eq("diff", Sum.FirstDiff(p, W("s/2", "1234x6789"), default(CancellationToken)), 4); Eq("same", Sum.FirstDiff(p, p, default(CancellationToken)), -1);
        }
        static void T_Find()
        {
            W("f/a.txt", "hello World"); W("f/s/b.md", "안녕 needle"); W("f/s/c.txt", "안녕", Encoding.GetEncoding(949)); W("f/s/d.txt", "HELLO", Encoding.Unicode); W("f/big.bin", new string('q', (1 << 20) - 3) + "SPANNED" + new string('q', 100));
            string F(Action<FindSpec> f) { var s = new FindSpec { Roots = { R + "\\f" } }; f(s); var l = new List<string>(); Finder.Run(s, v => l.Add(v.Name), null, default(CancellationToken)); return string.Join(",", l.OrderBy(x => x)); }
            Eq("name", F(s => { s.Name = "*.txt"; }), "a.txt,c.txt,d.txt"); Eq("contains", F(s => { s.Name = "b"; s.Dirs = false; }), "b.md,big.bin"); Eq("exclude", F(s => { s.Name = "*"; s.Exclude = "s;*.bin"; }), "a.txt"); Eq("text ci + utf16", F(s => s.Text = "hello"), "a.txt,d.txt"); Eq("text cs", F(s => { s.Text = "hello"; s.TextCase = true; }), "a.txt"); Eq("korean", F(s => s.Text = "안녕"), "b.md,c.txt"); Eq("span chunk", F(s => s.Text = "spanned"), "big.bin"); Eq("hex", F(s => s.Hex = "6e 65 65 64"), "b.md"); Eq("word", F(s => { s.Text = "World"; s.Word = true; }), "a.txt"); Eq("not", F(s => { s.Text = "hello"; s.Not = true; s.Name = "*.txt"; }), "c.txt"); Eq("depth", F(s => { s.Name = "*.*"; s.Depth = 0; }), "a.txt,big.bin,s"); Eq("size", F(s => s.MinSize = 1000), "big.bin");
            W("f/s/a2.txt", "hello World"); W("f/s/a3.txt", "hello Wurld"); var all = new List<VItem>(); Finder.Run(new FindSpec { Roots = { R + "\\f" }, Dirs = false }, all.Add, null, default(CancellationToken)); var dup = Finder.Duplicates(all, false, true, null, default(CancellationToken)); Eq("dup", dup.Count + ":" + string.Join(",", dup[0].Select(x => x.Name).OrderBy(x => x)), "1:a.txt,a2.txt");
        }
        static void T_Diff()
        {
            W("L/same.txt"); W("R/same.txt"); W("L/only.txt"); W("R/ro/z.txt"); var a = W("L/new.txt", "1"); var b = W("R/new.txt", "2"); File.SetLastWriteTime(b, DateTime.Now.AddDays(-1)); File.SetLastWriteTime(R + "/R/same.txt", File.GetLastWriteTime(R + "/L/same.txt"));
            var d = FolderDiff.Compare(R + "\\L", R + "\\R", true, false, "", null, default(CancellationToken)); Eq("diff", string.Join(",", d.Select(x => x.Rel + ":" + x.Kind)), "new.txt:LeftNewer,only.txt:LeftOnly,ro:RightOnly,same.txt:Same"); FolderDiff.Plan(d, 1); Eq("plan mirror", string.Join(",", d.Select(x => x.Act)), "1,1,2,0"); FolderDiff.Plan(d, 0); Eq("plan both", string.Join(",", d.Select(x => x.Act)), "1,1,-1,0");
            string L(string x, string y) => string.Join(" ", LineDiff.Run(x.Split(' '), y.Split(' ')).Select(r => (r.same ? "=" : "!") + (r.a < 0 ? "-" : x.Split(' ')[r.a]) + "/" + (r.b < 0 ? "-" : y.Split(' ')[r.b]))); Eq("lines", L("a b c d", "a x c d e"), "=a/a !b/x =c/c =d/d !-/e"); Eq("lines2", L("a b c a b b a", "c b a b a c").Count(c => c == '='), 4);
        }
        static void T_Ops()
        {
            W("o/src/a.txt", "AAA"); W("o/src/dir/b.txt", "BBB"); W("o/src/dir/deep/c.txt", "CCC"); Directory.CreateDirectory(R + "\\o\\out"); string src = R + "\\o\\src", outp = R + "\\o\\out"; var none = default(CancellationToken);
            Eq("pack", Wait(Ops.Pack(Vfs.List(src, none), src, R + "\\o\\t.zip", 5, null, "")).State, "Done"); Eq("pack 7z", Wait(Ops.Pack(Vfs.List(src, none), src, R + "\\o\\t.7z", 5, null, "")).State, "Done");
            foreach (var z in new[] { "t.zip", "t.7z" })
            {
                string arc = "arc:" + R + "\\o\\" + z + "|"; Eq(z + " list", string.Join(",", Vfs.List(arc, none).OrderBy(x => x.Name).Select(x => x.Name + (x.Dir ? "/" + x.Size : ""))), "a.txt,dir/6"); string to = outp + "\\" + z; Directory.CreateDirectory(to);
                var j = Wait(Ops.Transfer(Vfs.List(arc + "dir", none), arc + "dir", to, false)); Eq(z + " out", j.State + string.Join(",", Directory.GetFileSystemEntries(to).Select(Path.GetFileName).OrderBy(x => x)), "Doneb.txt,deep"); Eq(z + " text", File.ReadAllText(to + "\\deep\\c.txt"), "CCC");
            }
            string za = "arc:" + R + "\\o\\t.zip|"; Ops.Mkdir(za, "빈"); W("o/add/n.txt", "NEW"); Wait(Ops.Transfer(new[] { It(R + "\\o\\add\\n.txt") }, R + "\\o\\add", za + "dir", true)); Eq("into zip", string.Join(",", Vfs.List(za + "dir", none).Select(x => x.Name).OrderBy(x => x)), "b.txt,deep,n.txt"); Eq("move into zip", File.Exists(R + "\\o\\add\\n.txt"), false);
            Wait(Ops.Delete(Vfs.List(za, none).Where(x => x.Name == "a.txt").ToList(), za, true)); Eq("zip del", string.Join(",", Vfs.List(za, none).Select(x => x.Name).OrderBy(x => x)), "dir,빈");
            Wait(Ops.Transfer(Vfs.List(src, none), src, outp, false)); Eq("copy", File.ReadAllText(outp + "\\dir\\deep\\c.txt"), "CCC"); Wait(Ops.Unpack(new[] { R + "\\o\\t.7z" }, R + "\\o\\un", "folder", null)); Eq("unpack", File.Exists(R + "\\o\\un\\t\\a.txt"), true); Eq("test", Wait(Ops.TestArchives(new[] { R + "\\o\\t.7z" })).Failed.Count, 0);
            Ops.Rename(It(outp + "\\a.txt"), "z.txt"); Eq("rename", File.Exists(outp + "\\z.txt"), true); Eq("measure", Ops.Measure(src, none), "(9, 3, 2)"); Wait(Ops.Delete(new[] { It(outp + "\\dir") }, outp, true)); Eq("delete", Directory.Exists(outp + "\\dir"), false);
            var lk = Native.L(outp + "\\j"); Eq("junction", Links.Create(3, outp + "\\j", src), null); Wait(Ops.Delete(new[] { It(outp + "\\j") }, outp, true)); Eq("junction only", File.Exists(src + "\\a.txt") && !Directory.Exists(outp + "\\j"), true);
            Sets.Add("시험", new[] { src + "\\a.txt", R + "\\none" }); Eq("set", string.Join(",", Vfs.List("set:시험", none).Select(x => x.Name + x.Size)), "a.txt3,none-1"); Sets.Drop("시험");
        }
        static void T_Reg()
        {
            string k = @"reg:HKCU\Software\MapNowTest"; using (Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\MapNowTest\a")) { } try { using (var r = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\MapNowTest", true)) { r.SetValue("n", 5); r.SetValue("m", new[] { "x", "y" }); } var l = Vfs.List(k, default(CancellationToken)); Eq("reg list", string.Join(",", l.Select(x => x.Name + "=" + x.Extra).OrderBy(x => x)), "a=,m=x ⏎ y,n=0x00000005 (5)"); Ops.Transfer(l, k, k + "\\a", false); Eq("reg copy fail self", 0, 1); }
            catch (IOException) { _ok++; } finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\MapNowTest", false); }
            Eq("reg parse", Reg.Parse("0xffffffff", Microsoft.Win32.RegistryValueKind.DWord), -1); Eq("reg hex", ((byte[])Reg.Parse("01 ff", Microsoft.Win32.RegistryValueKind.Binary)).Length, 2);
        }
        static void T_Pic()
        {
            var p = Path.Combine(R, "pic.jpg"); using (var b = new System.Drawing.Bitmap(40, 20)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.Clear(System.Drawing.Color.Red); void P(int id, string v) { var pi = (System.Drawing.Imaging.PropertyItem)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(System.Drawing.Imaging.PropertyItem)); pi.Id = id; pi.Type = 2; pi.Value = Encoding.ASCII.GetBytes(v + "\0"); pi.Len = pi.Value.Length; b.SetPropertyItem(pi); } P(0x9003, "2024:01:02 03:04:05"); P(0x132, "2024:01:02 03:04:05"); b.Save(p, System.Drawing.Imaging.ImageFormat.Jpeg); }
            Eq("taken", Pic.Taken(p), new DateTime(2024, 1, 2, 3, 4, 5)); Eq("shift", Pic.SetDates(p, TimeSpan.FromHours(1), null), 2); Eq("shifted", Pic.Taken(p), new DateTime(2024, 1, 2, 4, 4, 5)); var q = Path.Combine(R, "pic2.jpg"); Pic.Convert_(p, q, 90, false, false, 0, 0, 90, true); using (var i = System.Drawing.Image.FromFile(q)) Eq("rot", i.Width + "x" + i.Height, "20x40"); Eq("rot keeps exif", Pic.Taken(q), new DateTime(2024, 1, 2, 4, 4, 5));
            var r = Path.Combine(R, "pic3.png"); Pic.Convert_(p, r, 0, false, false, 20, 0, 90, false); using (var i = System.Drawing.Image.FromFile(r)) Eq("resize", i.Width + "x" + i.Height, "20x10"); Eq("strip", Pic.Strip(p, true) > 0 && Pic.Taken(p) == null, true); using (var i = System.Drawing.Image.FromFile(p)) Eq("strip opens", i.Width, 40);
            var m = Path.Combine(R, "a.mp3"); var body = new byte[200]; body[0] = 0xFF; var tag = new byte[10 + 20]; "ID3".Select(c => (byte)c).ToArray().CopyTo(tag, 0); tag[9] = 20; var v1 = new byte[128]; "TAG".Select(c => (byte)c).ToArray().CopyTo(v1, 0); File.WriteAllBytes(m, tag.Concat(body).Concat(v1).ToArray()); Eq("mp3", Media.StripTags(m) + ":" + new FileInfo(m).Length, "158:200");
        }
        static void T_Glob() { Eq("m1", Match.Compile("*.jpg;!b*")("a.jpg") && !Match.Compile("*.jpg;!b*")("b.jpg"), true); Eq("m2", Match.Compile("사진")("내사진.png"), true); Eq("m3", Match.Compile("/^a\\d+$/")("a12"), true); Eq("m4", Match.Compile("a.txt", false)("ba.txt"), false); }
    }
}

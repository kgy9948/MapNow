// NTFS 이미지(tests/ntfs/make.sh 로 만든 지어낸 파일들)와 서비스 · 색인 돌보기 시험
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MapNow.Find;
using MapNow.Service;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        sealed class FakeVol : IRawVol
        {
            public readonly FileStream F; public List<UsnEv> Ev = new List<UsnEv>(); public ulong Id = 77; public long First = 0, Next = 1000; public Func<uint, byte[], byte[]> Patch; readonly StreamDisk _d; readonly Ntfs _n; public int Opened;
            public FakeVol(string img) { F = new FileStream(img, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16); _d = new StreamDisk(F); _n = new Ntfs(_d); }
            public IDisk Disk => _d; public bool Journal(out ulong id, out long first, out long next) { id = Id; first = First; next = Next; return true; } public List<UsnEv> Since(ref long usn, ulong id, CancellationToken ct) { long u = usn; var r = Ev.Where(e => e.Usn >= u).ToList(); usn = Next; return r; }
            public byte[] Record(uint rec, int size) { var b = _n.RawRecord(rec); return Patch != null ? Patch(rec, b) : b; } public void Dispose() { Opened++; }
        }
        static Dictionary<string, (bool d, long n, long t)> Tsv(string f) => File.ReadAllLines(f, new UTF8Encoding(false)).Select(l => l.Split(new[] { '\t' }, 4)).ToDictionary(p => p[3].Replace('/', '\\'), p => (p[0] == "d", long.Parse(p[1]), long.Parse(p[2])));
        static string Rel(Index x, int e) => x.FullPath(e).Substring(3);
        static int Compare(Index x, Vol v, string tsv, string what)
        {
            var want = Tsv(tsv); int bad = 0, seen = 0; void Say(string s) { if (bad++ < 8) Console.WriteLine("  " + what + ": " + s); }
            for (int e = 0; e < x.Count; e++) { if (x.IsDead(e) || e == v.Root) continue; var p = Rel(x, e); if (p.StartsWith("$Extend") || p.StartsWith("System Volume")) continue; if (!want.TryGetValue(p, out var w)) { Say("있으면 안 되는 이름 " + p); continue; } seen++; want.Remove(p); if (w.d != x.IsDir(e)) Say("종류 " + p); if (!w.d && w.n != x.Size(e)) Say("크기 " + p + " " + x.Size(e) + " / " + w.n); if (Math.Abs(w.t - x.Written(e)) > 1) Say("시각 " + p + " " + x.Written(e) + " / " + w.t); }
            foreach (var m in want.Keys.Take(5)) Say("없음 " + m); bad += want.Count; Console.WriteLine($"  {what}: 맞는 이름 {seen:N0}"); return bad;
        }
        static int Image(string[] a)
        {
            using (var v = new FakeVol(a[1])) { var x = new Index(); var vol = x.AddVol("T:"); vol.ById = true; vol.Fs = "NTFS"; var sw = Stopwatch.StartNew(); long recs = 0, parse = 0; Answerer.All(v, r => { x.Upsert(vol, r); recs++; }, (j, u, n) => parse = n, default(CancellationToken)); x.KillOrphans(vol); double t = sw.Elapsed.TotalMilliseconds; x.BuildOrder(); var nn = new Ntfs(v.Disk); int lists = 0; for (uint i = 0; i < nn.Records; i++) { var b = nn.RawRecord(i); if (b != null && b[0] == 'F' && BitConverter.ToInt32(b, 0x20) != 0 && (b[0x16] & 1) != 0) lists++; } Console.WriteLine($"{Path.GetFileName(a[1])}: MFT 조각 {nn.Pieces} · 이어지는 기록 {lists} · 기록 크기 {nn.RecSize} · 섹터 {nn.Sector} · 클러스터 {nn.Cluster} · 기록 {parse:N0} · 파일 {recs:N0} · {t:0} ms"); if (a.Length > 2) { int bad = Compare(x, vol, a[2], Path.GetFileName(a[1])); Console.WriteLine(bad == 0 ? "OK" : "FAIL " + bad); return bad; } } return 0;
        }

        static string Img(string n) { var d = Environment.GetEnvironmentVariable("SWIFT_NTFS"); if (string.IsNullOrEmpty(d)) return null; var f = Path.Combine(d, n); return File.Exists(f) ? f : null; }
        static void T_NtfsImages()
        {
            foreach (var n in new[] { "big", "small", "tiny" })
            {
                var img = Img(n + ".img"); if (img == null) { Console.WriteLine("  (이미지 없음: SWIFT_NTFS)"); return; } Eq("이미지 " + n, Image(new[] { "", img, Path.ChangeExtension(img, ".tsv") }), 0);
                using (var v = new FakeVol(img)) { var nt = new Ntfs(v.Disk); var all = new Dictionary<uint, FileRec>(); nt.All(r => all[r.Rec] = r, default(CancellationToken)); int bad = 0; foreach (var r in all.Values.Where((r, i) => i % 37 == 0 || r.Names.Count > 1 || r.Size > 1 << 20)) { var o = nt.One(r.Rec, u => v.Record(u, nt.RecSize)); if (o.Gone || o.Size != r.Size || o.Attr != r.Attr || o.Written != r.Written || !o.Names.OrderBy(z => z.name).SequenceEqual(r.Names.OrderBy(z => z.name))) bad++; } Eq("기록 하나씩 = 통째로 (" + n + ")", bad, 0); }
            }
        }
        sealed class BadDisk : IDisk { readonly IDisk _d; readonly Random _r; readonly int _rate; public BadDisk(IDisk d, int seed, int rate) { _d = d; _r = new Random(seed); _rate = rate; } public int Read(long at, byte[] b, int o, int n) { int k = _d.Read(at, b, o, n); for (int i = 0; i < Math.Max(1, k / _rate); i++) b[o + _r.Next(Math.Max(1, k))] = (byte)_r.Next(256); if (_r.Next(50) == 0) k = _r.Next(k + 1); return k; } }
        /// <summary>망가진 디스크: 어떤 바이트가 와도 멈추거나 튕기지 않음 (서비스는 높은 권한으로 돎)</summary>
        static void T_NtfsBroken()
        {
            var img = Img("tiny.img"); if (img == null) return; int read = 0; var sw = Stopwatch.StartNew(); for (int s = 0; s < 300 && sw.ElapsedMilliseconds < 25000; s++) using (var f = new FileStream(img, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { try { var n = new Ntfs(new BadDisk(new StreamDisk(f), s, s % 3 == 0 ? 300 : 5000)); var x = new Index(); var v = x.AddVol("T:"); v.Fs = "NTFS"; using (var ct = new CancellationTokenSource(8000)) { n.All(r => { if (r.Rec < 1 << 22 && r.Names.All(z => z.parent < 1 << 22)) x.Upsert(v, r); read++; }, ct.Token); for (uint i = 0; i < 200; i++) n.One(i, n.RawRecord); } x.KillOrphans(v); x.BuildOrder(); x.Dispose(); } catch (TooMuch) { } catch (InvalidDataException) { } catch (AggregateException ex) when (ex.GetBaseException() is InvalidDataException) { } } Eq("망가진 디스크", read > 0, true);
            var ev = new List<UsnEv>(); var r2 = new Random(3); for (int i = 0; i < 20000; i++) { var b = new byte[r2.Next(1, 400)]; r2.NextBytes(b); if (i % 2 == 0 && b.Length > 8) { b[0] = (byte)Math.Min(255, b.Length); b[1] = b[2] = b[3] = 0; b[4] = (byte)(2 + i / 2 % 2); b[5] = 0; } Usn.Parse(b, 0, b.Length, ev); } _ok++;
        }

        // ── 서비스: 진짜 파이프, 가짜 디스크 ──
        static void T_Service()
        {
            var img = Img("small.img"); if (img == null) return; string pipe = "swiftindex-test-" + Guid.NewGuid().ToString("N"); var fv = new FakeVol(img); var srv = new PipeServer(pipe, new Answerer(c => c == 'T' ? fv : throw new System.ComponentModel.Win32Exception(5), () => new List<DriveRow> { new DriveRow { Letter = "T:", Guid = "g", Serial = 9 }, new DriveRow { Letter = "Z:" } }), PipeServer.Who.Me); srv.Start(); SvcClient.TestPipe = pipe;
            try
            {
                Eq("서비스 인사", string.Join(",", SvcClient.Hello().Select(d => d.Letter)), "T:,Z:"); var x = new Index(); var v = x.AddVol("T:"); v.Fs = "NTFS"; v.ById = true; long total = 0; SvcClient.All('T', (j, u, n) => { v.Journal = j; v.Usn = u; total = n; }, l => { foreach (var r in l) x.Upsert(v, r); }, default(CancellationToken)); x.KillOrphans(v); x.BuildOrder(); Eq("서비스로 읽은 것", Compare(x, v, Path.ChangeExtension(img, ".tsv"), "서비스"), 0);
                string Err(Action a) { try { a(); return "ok"; } catch (JournalGone) { return "journal"; } catch (IOException ex) { return ex.Message; } } Eq("다른 드라이브", Err(() => SvcClient.All('C', (a, b, c) => { }, l => { }, default(CancellationToken))), "no such drive"); Eq("못 여는 드라이브", Err(() => SvcClient.All('Z', (a, b, c) => { }, l => { }, default(CancellationToken))), "win32 5"); long uu = 5; Eq("다른 저널", Err(() => SvcClient.Since('T', 78, ref uu, default(CancellationToken))), "journal"); fv.First = 100; Eq("오래된 자리", Err(() => SvcClient.Since('T', 77, ref uu, default(CancellationToken))), "journal"); fv.First = 0;
                byte[] Raw(byte[] q) { using (var c = SvcClient.Open()) { c.Write(q, 0, q.Length); var m = new MemoryStream(); var b = new byte[4096]; int k; try { while ((k = c.Read(b, 0, b.Length)) > 0 && m.Length < 1 << 16) m.Write(b, 0, k); } catch (IOException) { } return m.ToArray(); } } var bad = new byte[32]; new Random(1).NextBytes(bad); Eq("모르는 물음", Encoding.UTF8.GetString(Raw(bad)).Contains("bad request"), true); var ask = Proto.Ask(9, 'T'); Eq("없는 명령", Encoding.UTF8.GetString(Raw(ask)).Contains("bad request"), true);
                // 같은 이름의 파이프를 또 만들 수 없음 (먼저 자리 잡은 가짜 서비스 막기)
                var two = new PipeServer(pipe, new Answerer(null, null), PipeServer.Who.Me); two.Start(); Thread.Sleep(300); Eq("파이프 가로채기", two.Broken != null, true); two.Stop();
                var acl = PipeServer.Rights(PipeServer.Who.Admins).GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access); Eq("네트워크 막음", acl.Contains("(D;;") && acl.Contains(";;;NU)") && acl.Contains(";;;IU)") && !acl.Contains(";;;WD)"), true);

                // 색인 돌보기까지 이어서: 처음 읽기 → 바뀐 것 → 다시 켜서 따라잡기
                Hub.TestDrives = () => new List<DriveInfoRow> { new DriveInfoRow { Path = "T:", Fs = "NTFS", Guid = "g", Serial = 9 } }; var h = Hub.Start(); Until(() => h.Loaded && !h.Busy && h.X.Alive > 100); Eq("색인 (서비스)", Compare(h.X, h.X.Vols[0], Path.ChangeExtension(img, ".tsv"), "Hub"), 0); Eq("읽은 방법", h.Rows()[0].How, "service");
                var hx = h.X; uint rec = 0; unsafe { for (uint i = 0; i < hx.Vols[0].ByRec.Cap; i++) if (hx.Vols[0].ByRec.P[i] - 1 >= 0 && hx.Name(hx.Vols[0].ByRec.P[i] - 1) == "UPPER.TXT") rec = i; }
                fv.Patch = (r, b) => { if (r == rec) { var s = Encoding.Unicode.GetBytes("UPPER.TXT"); for (int i = 0; i < b.Length - s.Length; i++) { int k = 0; while (k < s.Length && b[i + k] == s[k]) k++; if (k == s.Length) { b[i] = (byte)'S'; } } } return b; }; fv.Ev.Add(new UsnEv { File = rec, Usn = 1100, Reason = 0x2000 }); fv.Next = 1200; h.Seen(true); Until(() => Q_(hx, "wfn:SPPER.TXT") == "SPPER.TXT"); Eq("바뀐 이름", Q_(hx, "wfn:SPPER.TXT|wfn:UPPER.TXT"), "SPPER.TXT");
                h.Stop(); fv.Ev.Clear(); fv.Patch = (r, b) => { if (r == rec) b[0x16] = 0; return b; }; fv.Ev.Add(new UsnEv { File = rec, Usn = 1300, Reason = 0x200 }); fv.Next = 1400; h = Hub.Start(); Until(() => h.Loaded && !h.Busy); Eq("다시 켠 뒤 지워진 것", Q_(h.X, "wfn:SPPER.TXT"), ""); Eq("다시 켤 때 통째로 읽지 않음", h.ScanMs, 0); Eq("나머지는 그대로", h.X.Alive > 3000, true);
                srv.Stop(); h.Stop();
            }
            finally { SvcClient.TestPipe = null; Hub.TestDrives = null; srv.Stop(); fv.F.Dispose(); try { File.Delete(Path.Combine(Hub.Folder(), "index.db")); } catch { } }
        }
        /// <summary>앱이 없어진 뒤 혼자 남지 않기 · 옮기거나 업데이트해도 살아남기</summary>
        static void T_ServiceLeft()
        {
            string home = Path.Combine(R, "서비스 집"), app = Path.Combine(R, "앱.exe"); Directory.CreateDirectory(home); File.WriteAllText(app, ""); File.WriteAllText(Path.Combine(home, "app.txt"), app); var now = DateTime.UtcNow; Eq("앱이 있음", Left.Alone(home, now.AddDays(400)), false); File.Delete(app); Eq("앱을 옮긴 직후", Left.Alone(home, now.AddDays(80)), false); Eq("앱이 없고 오래 조용함", Left.Alone(home, now.AddDays(91)), true); Left.Seen(home, now); File.SetLastWriteTimeUtc(Path.Combine(home, "last.txt"), now.AddDays(60)); Eq("옮긴 앱이 물었음", Left.Alone(home, now.AddDays(140)), false); Eq("그 뒤로 90일", Left.Alone(home, now.AddDays(151)), true); Eq("적어 둔 것이 없으면 그대로", Left.Alone(R, now.AddDays(999)), false);
        }
        static void Until(Func<bool> f, int ms = 20000) { var sw = Stopwatch.StartNew(); while (!f()) { if (sw.ElapsedMilliseconds > ms) { Eq("기다림", "시간 초과", "됨"); return; } Thread.Sleep(30); } }

        // ── 권한 없이: 폴더 훑기 · 지켜보기 · 저널 번호로 묻기 ──
        static void T_Walk()
        {
            string root = Path.Combine(R, "드라이브"); for (int i = 0; i < 300; i++) W("드라이브/폴더 " + i % 20 + "/안 " + i % 7 + "/파일 " + i + ".txt", new string('x', i)); File.SetAttributes(Path.Combine(root, "폴더 3"), FileAttributes.Hidden | FileAttributes.Directory);
            Hub.TestDrives = () => new List<DriveInfoRow> { new DriveInfoRow { Path = root } }; var h = Hub.Start(); try
            {
                h.Seen(true); Until(() => h.Loaded && !h.Busy); Eq("훑은 개수", h.X.Alive - 1, 300 + Directory.GetDirectories(root, "*", SearchOption.AllDirectories).Length); Eq("크기", h.X.Size(h.X.Find(Path.Combine(root, @"폴더 1\안 0\파일 21.txt"))), 21); Eq("숨김", h.X.Attr(h.X.Find(Path.Combine(root, "폴더 3"))) & 2, 2);
                File.WriteAllText(Path.Combine(root, "새 파일.txt"), "123"); Until(() => Q_(h.X, "\"새 파일\"") == "새 파일.txt"); File.Move(Path.Combine(root, "새 파일.txt"), Path.Combine(root, "바꾼 이름.txt")); Until(() => Q_(h.X, "\"바꾼 이름\"|\"새 파일\"") == "바꾼 이름.txt"); Directory.Move(Path.Combine(root, "폴더 1"), Path.Combine(root, "폴더 2", "옮긴 폴더")); Until(() => h.X.Find(Path.Combine(root, @"폴더 2\옮긴 폴더\안 0\파일 21.txt")) > 0 && h.X.Find(Path.Combine(root, "폴더 1")) < 0); Directory.Delete(Path.Combine(root, "폴더 4"), true); Until(() => h.X.Find(Path.Combine(root, "폴더 4")) < 0); Eq("지운 폴더 안", Q_(h.X, "path:\"폴더 4\""), "");
                h.Stop(); File.WriteAllText(Path.Combine(root, "꺼진 사이.txt"), "1"); Directory.Delete(Path.Combine(root, "폴더 5"), true); h = Hub.Start(); h.Seen(true); Until(() => h.Loaded && !h.Busy && Q_(h.X, "\"꺼진 사이\"") != ""); Eq("꺼진 사이 지운 것", h.X.Find(Path.Combine(root, "폴더 5")), -1);
            }
            finally { h.Stop(); Hub.TestDrives = null; try { File.Delete(Path.Combine(Hub.Folder(), "index.db")); } catch { } }
        }
        /// <summary>훑는 동안 (이미 지나간 폴더에) 생긴 파일도 찾아짐</summary>
        static void T_WalkMeanwhile()
        {
            string root = Path.Combine(R, "바쁜 드라이브"); for (int i = 0; i < 1500; i++) W("바쁜 드라이브/폴더 " + i % 100 + "/안 " + i + "/파일 " + i + ".txt", "x"); Hub.TestDrives = () => new List<DriveInfoRow> { new DriveInfoRow { Path = root } }; for (int turn = 0; turn < 4; turn++)
            {
                int made = 0; bool on = true; var th = new Thread(() => { while (on && made < 4000) { File.WriteAllText(Path.Combine(root, "폴더 " + made % 100, "그 사이 " + turn + "-" + made + ".txt"), "1"); made++; } }); var h = Hub.Start(); try { h.Seen(true); th.Start(); Until(() => h.Loaded && !h.Busy); on = false; th.Join(); h.Wake(); int n = -1; var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 15000 && n != made) { Thread.Sleep(100); n = MapNow.Find.Search.Run(h.X, Query.Parse("\"그 사이 " + turn + "-\"", null), "name", false, false, default(CancellationToken)).Ids.Length; } Eq("훑는 동안 생긴 것 " + turn, n, made); } finally { on = false; h.Stop(); try { File.Delete(Path.Combine(Hub.Folder(), "index.db")); } catch { } }
            }
            Hub.TestDrives = null;
        }
        static void T_WalkJournal()
        {
            string drv = R.Substring(0, 2); if (new DriveInfo(drv).DriveFormat != "NTFS") return; string dir = Path.Combine(R, "저널"); Directory.CreateDirectory(dir);
            using (var u = new Usn(drv, false))
            {
                Eq("저널 있음", u.Query(), true); long at = u.Next; File.WriteAllText(Path.Combine(dir, "가.txt"), "12345"); File.WriteAllText(Path.Combine(dir, "지울 것.txt"), "1"); File.Move(Path.Combine(dir, "가.txt"), Path.Combine(dir, "나.txt")); Vm_.CreateHardLinkW(Path.Combine(dir, "다.txt"), Path.Combine(dir, "나.txt"), IntPtr.Zero); File.Delete(Path.Combine(dir, "지울 것.txt")); Directory.CreateDirectory(Path.Combine(dir, "폴더"));
                var kids = Scan.Dir(dir, true); var recs = kids.ToDictionary(k => k.Name, k => k.Rec); var ev = u.Read(ref at, u.Id); var last = new Dictionary<uint, UsnEv>(); foreach (var e in ev) last[e.Rec] = e; Eq("저널에 나옴", recs.Values.All(last.ContainsKey), true); var f = Scan.ById(u.H, last[recs["나.txt"]]); Eq("번호로 이름 (하드 링크 둘)", string.Join(",", f.Names.Select(n => n.name).OrderBy(n => n)), "나.txt,다.txt"); Eq("번호로 크기", f.Size, 5); Eq("번호로 부모", f.Names.Select(n => n.parent).Distinct().Count(), 1); var g = Scan.ById(u.H, last[recs["폴더"]]); Eq("번호로 폴더", g.Dir + g.Names[0].name, "True폴더"); Eq("같은 번호", recs["나.txt"], recs["다.txt"]);
            }
        }
        static class Vm_ { [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] public static extern bool CreateHardLinkW(string a, string b, IntPtr c); }
        static void T_FindContent()
        {
            string root = Path.Combine(R, "내용"); W("내용/a.txt", "첫 줄\n찾을 말이 여기"); W("내용/b.txt", "찾을 말", Encoding.GetEncoding(949)); W("내용/c.txt", "찾을 말", Encoding.Unicode); W("내용/d.md", "다른 글"); using (var z = System.IO.Compression.ZipFile.Open(Path.Combine(root, "e.docx"), System.IO.Compression.ZipArchiveMode.Create)) using (var s = new StreamWriter(z.CreateEntry("word/document.xml").Open())) s.Write("<w:document><w:p><w:t>찾을</w:t><w:t> 말 &amp; 끝</w:t></w:p></w:document>"); File.WriteAllBytes(Path.Combine(root, "f.bin"), new byte[500]); bool ko = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage == 949;
            var x = new Index(); var v = x.AddVol(root); x.SyncDir(v, v.Root, Scan.Dir(root, false)); x.BuildOrder(); Eq("content", Q_(x, "content:\"찾을 말\""), ko ? "a.txt,b.txt,c.txt,e.docx" : "a.txt,c.txt,e.docx"); Eq("content 아님", Q_(x, "ext:md !content:찾을"), "d.md"); Eq("content 정규식", Q_(x, "regex:content:없음|^zz$"), ""); Eq("content 와 또는", Q_(x, "f.bin|content:다른"), "d.md,f.bin");
        }
    }
}

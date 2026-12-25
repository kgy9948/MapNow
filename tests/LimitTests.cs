// 색인 서비스의 한도: 지어낸 디스크 · 여러 손님 · 이름 차지하기 · 나만 읽는 폴더
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MapNow.Find;
using MapNow.Service;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        /// <summary>메모리 안의 지어낸 NTFS 디스크 (512 섹터 · 4 KB 클러스터 · 1 KB 기록, 이름표는 4번 클러스터부터)</summary>
        sealed class Made : IDisk
        {
            public readonly byte[] B; public long BadFrom = -1, BadTo = -1; public int Reads; public Made(int clusters, long said = 0) { B = new byte[clusters * 4096]; Encoding.ASCII.GetBytes("NTFS    ").CopyTo(B, 3); Put(B, 0x0B, 512, 2); B[0x0D] = 8; Put(B, 0x28, (said > 0 ? said : clusters) * 8, 8); Put(B, 0x30, 4, 8); B[0x40] = 0xF6; }
            public int Read(long at, byte[] b, int o, int n) { Interlocked.Increment(ref Reads); if (BadFrom >= 0 && at < BadTo && at + n > BadFrom) return 0; if (at >= B.Length) return 0; int k = (int)Math.Min(n, B.Length - at); Buffer.BlockCopy(B, (int)at, b, o, k); return k; }
            public static void Put(byte[] b, int at, long v, int n) { for (int i = 0; i < n; i++) b[at + i] = (byte)(v >> 8 * i); }
            public void Rec(int n, ushort flags, long parent, int seq, params byte[][] attrs) { var r = new byte[1024]; Encoding.ASCII.GetBytes("FILE").CopyTo(r, 0); Put(r, 4, 0x30, 2); Put(r, 6, 3, 2); Put(r, 0x10, seq, 2); Put(r, 0x14, 0x38, 2); Put(r, 0x16, flags, 2); Put(r, 0x20, parent == 0 ? 0 : parent | 1L << 48, 8); int at = 0x38; foreach (var a in attrs) { a.CopyTo(r, at); at += a.Length; } Put(r, at, 0xFFFFFFFF, 4); Put(r, 0x18, at + 8, 4); r[0x30] = 1; for (int i = 1; i < 3; i++) { r[0x30 + i * 2] = r[i * 512 - 2]; r[0x31 + i * 2] = r[i * 512 - 1]; r[i * 512 - 2] = 1; r[i * 512 - 1] = 0; } r.CopyTo(B, 4 * 4096 + n * 1024); }
            static byte[] Pad(List<byte> l) { while (l.Count % 8 != 0) l.Add(0); return l.ToArray(); }
            public static byte[] In(uint type, byte[] v) { var l = new List<byte>(new byte[0x18]); l.AddRange(v); var a = Pad(l); Put(a, 0, type, 4); Put(a, 4, a.Length, 4); Put(a, 0x10, v.Length, 4); Put(a, 0x14, 0x18, 2); return a; }
            public static byte[] Run(uint type, long vcn, long size, params (long len, long step, bool sparse)[] runs) { var l = new List<byte>(new byte[0x40]); foreach (var (n, d, sp) in runs) { l.Add((byte)(4 | (sp ? 0 : 4 << 4))); for (int i = 0; i < 4; i++) l.Add((byte)(n >> 8 * i)); if (!sp) for (int i = 0; i < 4; i++) l.Add((byte)(d >> 8 * i)); } l.Add(0); var a = Pad(l); Put(a, 0, type, 4); Put(a, 4, a.Length, 4); a[8] = 1; Put(a, 0x10, vcn, 8); Put(a, 0x20, 0x40, 2); Put(a, 0x30, size, 8); return a; }
            public static byte[] Name(long parent, string s) { var v = new byte[0x42 + s.Length * 2]; Put(v, 0, parent | 5L << 48, 8); v[0x40] = (byte)s.Length; v[0x41] = 1; Encoding.Unicode.GetBytes(s).CopyTo(v, 0x42); return In(0x30, v); }
            public static byte[] Std() { var v = new byte[0x48]; Put(v, 0, 132537600000000000, 8); Put(v, 8, 132537600000000000, 8); return In(0x10, v); }
        }
        static string Try_(Func<object> f) { try { return "" + f(); } catch (TooMuch) { return "한도"; } catch (InvalidDataException) { return "못 읽음"; } catch (OperationCanceledException) { return "시간"; } }
        static (string got, long ms, long mb) Eat(IDisk d, int limit = 3000) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); long m0 = GC.GetTotalMemory(true), top = m0; bool on = true; var th = new Thread(() => { while (on) { top = Math.Max(top, GC.GetTotalMemory(false)); Thread.Sleep(2); } }); th.Start(); var sw = Stopwatch.StartNew(); int n = 0; string g; using (var ct = new CancellationTokenSource(limit)) g = Try_(() => { new Ntfs(d, ct.Token).All(r => n++, ct.Token); return n + "개"; }); on = false; th.Join(); return (g, sw.ElapsedMilliseconds, top - m0 >> 20); }
        static void T_NtfsBrokenLimits()
        {
            const long KB = 1024; void Small(string what, IDisk d, string want, int ms = 1500, int mb = 60) { var (g, t, m) = Eat(d); Eq(what, g, want); if (t > ms || m > mb) Eq(what + " (시간 · 메모리)", t + " ms " + m + " MB", "≤ " + ms + " ms " + mb + " MB"); }
            var ok = new Made(64); ok.Rec(0, 1, 0, 1, Made.Std(), Made.Name(5, "$MFT"), Made.Run(0x80, 0, 48 * 4096, (48, 4, false))); for (int i = 1; i < 192; i++) ok.Rec(i, 1, 0, 1, Made.Std(), Made.Name(5, "파일 " + i)); Small("성한 디스크", ok, "192개");
            // 같은 자리를 100번
            var rep = new Made(4200); rep.Rec(0, 1, 0, 1, Made.Run(0x80, 0, 100L * 4096 * 4096, Enumerable.Range(0, 40).Select(i => (4096L, i == 0 ? 4L : 0L, false)).ToArray())); for (int i = 1; i < 16000; i++) rep.Rec(i, 1, 7, 1, Made.Std(), Made.Name(5, "딸린 기록")); Small("되풀이하는 조각", rep, "한도");
            foreach (var (n, runs) in new[] { ("볼륨 밖", new[] { (48L, 100000L, false) }), ("볼륨보다 긴 조각", new[] { (1L << 30, 4L, false) }), ("거꾸로 간 자리", new[] { (8L, 4L, false), (8L, -40L, false) }), ("빈 이름표", new[] { (1L << 30, 0L, true) }) }) { var x = new Made(64); x.Rec(0, 1, 0, 1, Made.Run(0x80, 0, 1L << 42, runs)); Small(n, x, "한도"); }
            var vcn = new Made(64); vcn.Rec(0, 1, 0, 1, Made.Run(0x80, (1L << 51) + 1, 1L << 40, (48, 4, false))); Small("넘치는 시작 자리", vcn, "한도"); vcn = new Made(64); vcn.Rec(0, 1, 0, 1, Made.Run(0x20, 0, 4 << 20, (1L, 60L, false)), Made.Run(0x80, 0, 48 * 4096, (48, 4, false))); Small("짧은 속성 목록", vcn, "0개");
            // 속성 목록이 기록 하나를 40,000번
            var li = new Made(500); int lat = 100 * 4096; for (int i = 0; i < 40000; i++) { Made.Put(li.B, lat + i * 32, 0x80, 4); Made.Put(li.B, lat + i * 32 + 4, 32, 2); Made.Put(li.B, lat + i * 32 + 8, 48, 8); Made.Put(li.B, lat + i * 32 + 16, 1 | 1L << 48, 8); } li.Rec(0, 1, 0, 1, Made.Name(5, "$MFT"), Made.Run(0x20, 0, 40000 * 32, (313, 100, false)), Made.Run(0x80, 0, 60 * 4096, (48, 4, false))); li.Rec(1, 1, 0, 1, Made.Run(0x80, 48, 0, Enumerable.Range(0, 12).Select(i => (1L, i == 0 ? 60L : 1L, false)).ToArray())); { var n = new Ntfs(li); Eq("한 기록은 한 번만", n.Pieces + "/" + n.Records, "13/240"); } Small("속성 목록 되풀이", li, "1개");
            // 이름 40,000개를 한 파일에: 곧은 시간, 1024개까지
            var many = new Made(2100); many.Rec(0, 1, 0, 1, Made.Run(0x80, 0, 2090L * 4096, (2090, 4, false))); many.Rec(30, 1, 0, 1, Made.Std(), Made.In(0x20, new byte[32]), Made.Name(5, "본")); for (int i = 0; i < 8000; i++) many.Rec(40 + i, 1, 30, 1, Enumerable.Range(0, 5).Select(k => Made.Name(5, "이름 " + i + "-" + k)).ToArray()); int most = 0; var sw = Stopwatch.StartNew(); new Ntfs(many).All(r => most = Math.Max(most, r.Names.Count), default(CancellationToken)); Eq("한 파일의 이름", most, Ntfs.MaxNames); Eq("이름 합치기 시간", sw.ElapsedMilliseconds < 1500, true);
            // 딸린 기록이 메모리 한도를 넘음
            long was = Budget.One; try { Budget.One = 1 << 20; Small("메모리 한도", many, "한도"); } finally { Budget.One = was; } Eq("한도를 돌려놓음", Budget.InUse, 0); var full = new Budget(); try { full.Take(Budget.One - 1); string busy = "ok"; long tot = Budget.Total; try { Budget.Total = Budget.One; new Ntfs(many).All(r => { }, default(CancellationToken)); } catch (BusyNow) { busy = "자리 없음"; } finally { Budget.Total = tot; } Eq("모두 합친 한도", busy, "자리 없음"); } finally { full.Dispose(); }
            // 읽히지 않는 자리: 지워졌다고 하지 않음
            ok.BadFrom = (4 + 20) * 4096; ok.BadTo = ok.BadFrom + 4096; { var n = new Ntfs(ok); int c = 0; n.All(r => c++, default(CancellationToken)); Eq("못 읽은 자리 셈", c + "+" + n.Skipped, "188+4"); var o = n.One(81, r => new byte[0]); Eq("못 읽은 기록은 모름", o == null, true); Eq("없는 번호는 지워짐", n.One(81, r => null).Gone, true); } ok.BadFrom = 5 * 4096; ok.BadTo = long.MaxValue; Small("뽑힌 디스크", ok, "못 읽음");
            using (var ct = new CancellationTokenSource()) { ct.Cancel(); Eq("그만두라면 그만둠", Try_(() => { new Ntfs(many).All(r => { }, ct.Token); return ""; }), "시간"); }
        }
        static void T_ServiceAdmins()
        {
            (string, uint)[] G(params (string, uint)[] g) => g; Eq("백업 운영자", Admins.In(G(("S-1-5-32-551", 7), ("S-1-5-32-545", 7))), false); Eq("나뉜 관리자", Admins.In(G(("S-1-5-32-545", 7), ("S-1-5-32-544", 0x10))), true); Eq("켜진 관리자", Admins.In(G(("S-1-5-32-544", 0xF))), true); Eq("꺼진 묶음", Admins.In(G(("S-1-5-32-544", 0))), false);
            using (var id = WindowsIdentity.GetCurrent()) { var g = Admins.Groups(id.Token); Eq("내 묶음을 읽음", g.Any(x => x.sid == "S-1-5-32-545" || x.sid == "S-1-5-11"), true); Eq("권한 올림", Admins.Elevated(id.Token), Kit.IsAdmin); }
        }
        static PipeServer Srv(string pipe, IRawVol v, Action<PipeServer> set = null) { var s = new PipeServer(pipe, new Answerer(c => v, () => new List<DriveRow> { new DriveRow { Letter = "T:", Guid = "g", Serial = 9 } }), PipeServer.Who.Me) { FirstMs = 1000, AskMs = 1500, WriteMs = 1200, RetryMs = 100, Tries = 1000 }; set?.Invoke(s); s.Start(); return s; }
        sealed class MadeVol : IRawVol { public IDisk D; public int Opened, Closed; public MadeVol(IDisk d) { D = d; } public IDisk Disk => D; public bool Journal(out ulong id, out long first, out long next) { id = 7; first = 0; next = 10; Interlocked.Increment(ref Opened); return true; } public List<UsnEv> Since(ref long usn, ulong id, CancellationToken ct) => new List<UsnEv>(); public byte[] Record(uint r, int n) => null; public void Dispose() { Interlocked.Increment(ref Closed); } }
        static Made Big(int files) { int cl = files / 4 + 40; var d = new Made(cl + 8); d.Rec(0, 1, 0, 1, Made.Run(0x80, 0, cl * 4096L, (cl, 4, false))); for (int i = 24; i < files; i++) d.Rec(i, 1, 0, 1, Made.Std(), Made.Name(5, "지어낸 파일 이름 " + i)); return d; }
        static NamedPipeClientStream Cl(string pipe) { var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous); c.Connect(3000); return c; }
        static void T_ServicePipes()
        {
            string pipe = "swiftindex-test-" + Guid.NewGuid().ToString("N"); var vol = new MadeVol(Big(12000)); var srv = Srv(pipe, vol); SvcClient.TestPipe = pipe; var open = new List<NamedPipeClientStream>(); try
            {
                Until(() => { try { return SvcClient.Hello().Count == 1; } catch (IOException) { return false; } });
                // 이었다 끊기를 되풀이하는 동안 다른 프로그램이 이름을 차지하려 함
                bool on = true; int took = 0, tries = 0; var thief = new Thread(() => { while (on) { tries++; try { using (new NamedPipeServerStream(pipe, PipeDirection.InOut, 1)) took++; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } } }); thief.Start(); Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i => { try { using (var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut)) { c.Connect(2000); if (i % 3 == 0) c.WriteByte(1); } } catch (Exception ex) when (ex is IOException || ex is TimeoutException) { } }); on = false; thief.Join(); Eq("이름을 빼앗기지 않음", took, 0); Eq("빼앗기를 해 봄", tries > 100, true); Until(() => { try { return SvcClient.Hello().Count == 1; } catch (IOException) { return false; } }, 5000);
                // 한 글자씩 보내는 손님 넷: 전체 시간 한도로 끊김
                var sw = Stopwatch.StartNew(); for (int i = 0; i < 4; i++) { var c = Cl(pipe); open.Add(c); c.WriteByte(1); } var drip = new Thread(() => { for (int k = 0; k < 40; k++) { foreach (var c in open.ToArray()) try { c.WriteByte(1); } catch (Exception) { } Thread.Sleep(200); } }) { IsBackground = true }; drip.Start(); Until(() => { try { return SvcClient.Hello().Count == 1; } catch (IOException) { return false; } }, 8000); Eq("조금씩 보내기로 막지 못함", sw.ElapsedMilliseconds < 5000, true); foreach (var c in open) c.Dispose(); open.Clear(); drip.Join();
                // 묻고 읽지 않는 손님: 사람마다 둘까지, 받아 가지 않으면 끊고 디스크도 놓음
                int o0 = vol.Closed; for (int i = 0; i < 2; i++) { var c = Cl(pipe); open.Add(c); c.Write(Proto.Ask(Proto.OpAll, 'T'), 0, 32); } Until(() => srv.Working == 2, 3000); using (var c = Cl(pipe)) { c.Write(Proto.Ask(Proto.OpHello), 0, 32); string e = "ok"; try { Proto.Read(c, (b, n) => { }); } catch (BusyNow) { e = "자리 없음"; } Eq("셋째는 자리 없음", e, "자리 없음"); } sw.Restart(); Until(() => srv.Working == 0, 6000); Eq("읽지 않는 손님은 끊음", vol.Closed - o0, 2); Eq("끊는 데 걸린 시간", sw.ElapsedMilliseconds < 4000, true); foreach (var c in open) c.Dispose(); open.Clear();
                int got = 0; long sk = SvcClient.All('T', (j, u, n) => { }, l => got += l.Count, default(CancellationToken)); Eq("그 뒤에도 다 읽힘", got + "/" + sk, 12000 - 24 + "/0"); var bad = (Made)vol.D; bad.BadFrom = 8 * 4096; bad.BadTo = bad.BadFrom + 4096; got = 0; sk = SvcClient.All('T', (j, u, n) => { }, l => got += l.Count, default(CancellationToken)); Eq("건너뛴 수를 알려 줌", got + "/" + sk, 12000 - 24 + "/4"); bad.BadFrom = 3000 * 1024; bad.BadTo = bad.BadFrom + 8192; got = 0; sk = SvcClient.All('T', (j, u, n) => { }, l => got += l.Count, default(CancellationToken)); Eq("읽지 못한 이름", got + sk, 12000 - 24); bad.BadFrom = -1;
            }
            finally { SvcClient.TestPipe = null; foreach (var c in open) c.Dispose(); srv.Stop(); }
            // 이름을 먼저 차지한 프로그램이 있음 → 기다렸다가 비면 씀, 끝내 안 되면 그만둠
            string p2 = pipe + "b"; var other = new NamedPipeServerStream(p2, PipeDirection.InOut, 1); bool died = false; var s2 = Srv(p2, vol); Until(() => s2.Broken != null, 3000); other.Dispose(); SvcClient.TestPipe = p2; try { Until(() => { try { return SvcClient.Hello().Count == 1; } catch (IOException) { return false; } }, 5000); Eq("이름이 비면 다시", s2.Broken == null, true); s2.Stop(); NamedPipeServerStream hold = null; Until(() => { try { hold = new NamedPipeServerStream(p2, PipeDirection.InOut, 1); return true; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; } }, 5000); using (hold) { var s3 = Srv(p2, vol, s => { s.Tries = 3; s.Died += e => died = true; }); Until(() => died, 4000); s3.Stop(); } } finally { SvcClient.TestPipe = null; s2.Stop(); }
        }
        /// <summary>한도를 넘긴 드라이브: 폴더를 훑고, 알려 주고, 되풀이해 묻지 않음. 글자만 같은 다른 디스크는 묻지 않음</summary>
        static void T_ServiceBadDrive()
        {
            var rep = new Made(64); rep.Rec(0, 1, 0, 1, Made.Run(0x80, 0, 1L << 40, (30, 4, false), (30, 0, false))); var vol = new MadeVol(rep); string pipe = "swiftindex-test-" + Guid.NewGuid().ToString("N"); var srv = Srv(pipe, vol); SvcClient.TestPipe = pipe; uint serial = 9; Hub.TestDrives = () => new List<DriveInfoRow> { new DriveInfoRow { Path = "T:", Fs = "NTFS", Guid = "g", Serial = serial } }; Hub h = null; try
            {
                h = Hub.Start(); h.Seen(true); Until(() => h.Loaded && !h.Busy); for (int i = 0; i < 6; i++) { h.Wake(); Thread.Sleep(200); } var r = h.Rows()[0]; Eq("폴더를 훑음", r.How + r.State, "scanReady"); Eq("까닭을 말함", r.Note.Length > 0, true); Eq("한 번만 물음", vol.Opened, 1); h.Rescan(); Until(() => vol.Opened == 2, 5000); Thread.Sleep(600); Eq("다시 읽기를 누르면 한 번 더", vol.Opened, 2); h.Stop();
                serial = 10; h = Hub.Start(); h.Seen(true); Until(() => h.Loaded && !h.Busy); Thread.Sleep(600); Eq("다른 디스크는 묻지 않음", vol.Opened + h.Rows()[0].How, "2scan");
            }
            finally { h?.Stop(); srv.Stop(); SvcClient.TestPipe = null; Hub.TestDrives = null; try { File.Delete(Path.Combine(Hub.Folder(), "index.db")); } catch { } }
        }
        static void T_ServicePrivate()
        {
            string d = Path.Combine(R, "모두 보는 곳"), ix = Path.Combine(d, "index"); Directory.CreateDirectory(ix); var all = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null); var s = Directory.GetAccessControl(d); s.AddAccessRule(new FileSystemAccessRule(all, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); Directory.SetAccessControl(d, s);
            string old = Path.Combine(ix, "index.db"), exp = Path.Combine(ix, "index.db.tmp"); File.WriteAllText(old, "1.7.0"); File.WriteAllText(exp, "x"); var fs = File.GetAccessControl(exp); fs.AddAccessRule(new FileSystemAccessRule(all, FileSystemRights.Read, AccessControlType.Allow)); File.SetAccessControl(exp, fs); Eq("전에는 남도 읽음", Private.Closed(ix) + "" + Private.Closed(old), "FalseFalse"); Eq("앱 옆에 둠", Hub.Choose(ix, Path.Combine(R, "내 것", "index")), ix); Eq("폴더 · 옛 파일 · 따로 준 권한", Private.Closed(ix) + "" + Private.Closed(old) + Private.Closed(exp), "TrueTrueTrue"); Eq("옛 파일은 그대로 읽힘", File.ReadAllText(old), "1.7.0");
            var x = new Index(); var v = x.AddVol("T:"); x.Save(old); x.Save(old); Eq("새로 써도 나만", Private.Closed(old), true); string mine = Path.Combine(R, "내 것", "index"); Eq("둘 수 없는 곳이면 내 폴더", Hub.Choose(Path.Combine(old, "index"), mine), mine); Eq("내 폴더도 나만", Private.Closed(mine), true);
            string exe = Path.Combine(d, "앱.exe"); File.WriteAllText(exe, ""); Eq("남이 바꿀 수 있는 앱", ServiceSetup.Shared(exe), true); string pr = Path.Combine(ix, "앱.exe"); File.WriteAllText(pr, ""); Eq("위 폴더를 남이 바꿀 수 있음", ServiceSetup.Shared(pr), true); Eq("Windows 의 앱", ServiceSetup.Shared(Path.Combine(Environment.SystemDirectory, "notepad.exe")), false);
        }
        /// <summary>파이프로 온 말로는 파일을 쓰지 못함, 명령이 스스로 저장함</summary>
        static void T_FindExport()
        {
            string f = Path.Combine(R, "쓰면 안 됨.txt"); var w = new StringWriter(); foreach (var o in new[] { "-export", "-export-csv", "/export" }) Eq("파이프의 " + o, FindCli.Exec(new List<string> { "바다", o, f }, Small(), w, default(CancellationToken)) + "" + File.Exists(f), "2False");
            string root = Path.Combine(R, "찾을 곳"), to = Path.Combine(R, "결과"); W("찾을 곳/바다 하나.txt", "1"); W("찾을 곳/바다 둘.txt", "2"); W("찾을 곳/산.txt", "3"); Hub.TestDrives = () => new List<DriveInfoRow> { new DriveInfoRow { Path = root } }; try { Eq("저장", FindCli.Run(new List<string> { "바다", "-export", to + ".csv" }), 0); Eq("csv 줄", File.ReadAllLines(to + ".csv").Length, 3); Eq("형식 덧붙임", FindCli.Run(new List<string> { "바다", "-export-efu", to }) + "" + File.ReadAllLines(to + ".efu").Length, "03"); File.WriteAllText(to + ".txt", "옛것"); Eq("없으면 1", FindCli.Run(new List<string> { "없는말", "-export", to + ".txt" }) + File.ReadAllText(to + ".txt"), "1"); File.WriteAllText(to + ".txt", "옛것"); Eq("틀린 말이면 옛 파일 그대로", FindCli.Run(new List<string> { "size:abc", "-export", to + ".txt" }) + File.ReadAllText(to + ".txt"), "2옛것"); Eq("남긴 것 없음", Directory.GetFiles(R, "*~").Length, 0); } finally { Hub.TestDrives = null; try { File.Delete(Path.Combine(Hub.Folder(), "index.db")); } catch { } }
        }
    }
}

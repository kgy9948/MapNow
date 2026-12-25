// 앱 쪽: 색인 서비스에 묻기. 진짜 서비스인지(서비스 관리자가 아는 그 프로세스인지) 먼저 확인
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace MapNow.Find
{
    public static class SvcClient
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr p, out int pid);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManagerW(string m, string d, int acc); [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenServiceW(IntPtr m, string n, int acc); [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h); [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatusEx(IntPtr s, int lvl, int[] b, int n, out int need);
        /// <summary>(시험용) 다른 파이프로. 이때는 프로세스 확인을 하지 않음</summary>
        public static string TestPipe;
        /// <summary>서비스 상태: 0 없음 · 1 멈춤 · 4 돌고 있음 …, 프로세스 번호</summary>
        public static (int state, int pid) Status()
        {
            if (TestPipe != null) return (4, -1); if (App.Test.Length > 0) return (0, 0); var m = OpenSCManagerW(null, null, 1); if (m == IntPtr.Zero) return (0, 0); try { var s = OpenServiceW(m, Proto.Service, 4); if (s == IntPtr.Zero) return (0, 0); try { var b = new int[9]; return QueryServiceStatusEx(s, 0, b, 36, out _) ? (b[1], b[7]) : (1, 0); } finally { CloseServiceHandle(s); } } finally { CloseServiceHandle(m); }
        }
        /// <summary>다른 프로그램이 서비스의 파이프 이름을 차지하고 있음 · 설치된 서비스가 옛 판이라 묻지 않음</summary>
        public static bool Taken, Old;
        public static NamedPipeClientStream Open()
        {
            var (st, pid) = Status(); if (st != 4) throw new IOException("service is not running"); var c = new NamedPipeClientStream(".", TestPipe ?? Proto.Pipe, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification); try { c.Connect(1500); } catch (TimeoutException ex) { c.Dispose(); throw new IOException(ex.Message, ex); }
            if (TestPipe == null && (!GetNamedPipeServerProcessId(c.SafePipeHandle.DangerousGetHandle(), out int p) || p != pid)) { c.Dispose(); Taken = true; throw new IOException("pipe does not belong to the service"); } Taken = false; return c;
        }
        /// <summary>자리가 없다고 하면 잠깐 뒤에 몇 번 더</summary>
        static T Again<T>(CancellationToken ct, Func<T> f) { for (int i = 0; ; i++) try { return f(); } catch (BusyNow) when (i < 5) { ct.WaitHandle.WaitOne(400 * (i + 1)); ct.ThrowIfCancellationRequested(); } }
        public static List<DriveRow> Hello() { try { var r = Again(CancellationToken.None, Hello_); Old = false; return r; } catch (IOException ex) when (ex.Message == "bad request" || ex.Message.StartsWith("service version")) { Old = true; throw; } }
        /// <summary>한 마디도 듣기 전에 끊겼으면 '자리 없음' 과 같게 봄</summary>
        static void Read(bool hello, Stream c, Action<BinaryReader, long> block, CancellationToken ct = default(CancellationToken)) { bool any = false; try { Proto.Read(c, (b, n) => { any = true; block(b, n); }, ct); } catch (EndOfStreamException) when (!any) { throw new BusyNow(); } }
        static List<DriveRow> Hello_() { using (var c = Open()) { var a = Proto.Ask(Proto.OpHello); c.Write(a, 0, 32); var r = new List<DriveRow>(); int ver = 0; Read(true, c, (b, n) => { ver = b.ReadInt32(); for (int k = b.ReadInt32(); k > 0; k--) r.Add(new DriveRow { Letter = b.ReadString(), Guid = b.ReadString(), Label = b.ReadString(), Serial = b.ReadUInt32() }); }); if (ver != Proto.Version) throw new IOException("service version " + ver); return r; } }
        /// <summary>돌려주는 값 = 서비스가 읽지 못해 건너뛴 기록 수</summary>
        public static long All(char drive, Action<ulong, long, long> head, Action<List<FileRec>> got, CancellationToken ct) => Again(ct, () => All_(drive, head, got, ct));
        static long All_(char drive, Action<ulong, long, long> head, Action<List<FileRec>> got, CancellationToken ct) { long skipped = 0; using (var c = Open()) { var a = Proto.Ask(Proto.OpAll, drive); c.Write(a, 0, 32); bool first = true; Read(false, c, (b, n) => { if (first) { first = false; head(b.ReadUInt64(), b.ReadInt64(), b.ReadInt64()); return; } var l = new List<FileRec>(); while (b.BaseStream.Position < n) { var f = Proto.Rec(b, ref skipped); if (f != null) l.Add(f); } got(l); }, ct); } return skipped; }
        public static List<FileRec> Since(char drive, ulong journal, ref long usn, CancellationToken ct) { long u0 = usn; var r = Again(ct, () => Since_(drive, journal, ref u0, ct)); usn = u0; return r; }
        static List<FileRec> Since_(char drive, ulong journal, ref long usn, CancellationToken ct) { long skipped = 0; using (var c = Open()) { var a = Proto.Ask(Proto.OpSince, drive, journal, usn); c.Write(a, 0, 32); bool first = true; long u = usn; var l = new List<FileRec>(); Read(false, c, (b, n) => { if (first) { first = false; u = b.ReadInt64(); return; } while (b.BaseStream.Position < n) { var f = Proto.Rec(b, ref skipped); if (f != null) l.Add(f); } }, ct); usn = u; return l; } }
    }
}

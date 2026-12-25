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
        public static NamedPipeClientStream Open()
        {
            var (st, pid) = Status(); if (st != 4) throw new IOException("service is not running"); var c = new NamedPipeClientStream(".", TestPipe ?? Proto.Pipe, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification); try { c.Connect(1500); } catch (TimeoutException ex) { c.Dispose(); throw new IOException(ex.Message, ex); }
            if (TestPipe == null && (!GetNamedPipeServerProcessId(c.SafePipeHandle.DangerousGetHandle(), out int p) || p != pid)) { c.Dispose(); throw new IOException("pipe does not belong to the service"); } return c;
        }
        public static List<DriveRow> Hello() { using (var c = Open()) { var a = Proto.Ask(Proto.OpHello); c.Write(a, 0, 32); var r = new List<DriveRow>(); int ver = 0; Proto.Read(c, (b, n) => { ver = b.ReadInt32(); for (int k = b.ReadInt32(); k > 0; k--) r.Add(new DriveRow { Letter = b.ReadString(), Guid = b.ReadString(), Label = b.ReadString(), Serial = b.ReadUInt32() }); }); if (ver != Proto.Version) throw new IOException("service version " + ver); return r; } }
        public static void All(char drive, Action<ulong, long, long> head, Action<List<FileRec>> got, CancellationToken ct) { using (var c = Open()) { var a = Proto.Ask(Proto.OpAll, drive); c.Write(a, 0, 32); bool first = true; Proto.Read(c, (b, n) => { if (first) { first = false; head(b.ReadUInt64(), b.ReadInt64(), b.ReadInt64()); return; } var l = new List<FileRec>(); while (b.BaseStream.Position < n) l.Add(Proto.Rec(b)); got(l); }, ct); } }
        public static List<FileRec> Since(char drive, ulong journal, ref long usn, CancellationToken ct) { using (var c = Open()) { var a = Proto.Ask(Proto.OpSince, drive, journal, usn); c.Write(a, 0, 32); bool first = true; long u = usn; var l = new List<FileRec>(); Proto.Read(c, (b, n) => { if (first) { first = false; u = b.ReadInt64(); return; } while (b.BaseStream.Position < n) l.Add(Proto.Rec(b)); }, ct); usn = u; return l; } }
    }
}

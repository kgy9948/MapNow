// 이름 붙은 파이프: 이 PC 에 로그인한 사용자만 이을 수 있고(네트워크는 막음), 이은 뒤에도 그 사람이 관리자 묶음에 드는지 확인한다.
// 왜 관리자만: 서비스는 모든 파일의 이름을 볼 수 있어, 그렇지 않으면 다른 Windows 사용자가 감춘 파일 이름이 보일 수 있다.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MapNow.Find;
using Microsoft.Win32.SafeHandles;

namespace MapNow.Service
{
    public static class Drives
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeInformationW(string r, StringBuilder n, int nl, out uint serial, out uint a, out uint b, StringBuilder fs, int fl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPointW(string mp, StringBuilder n, int l);
        /// <summary>글자가 있는 NTFS 드라이브 (고정 · 이동식)</summary>
        public static List<DriveRow> List()
        {
            var r = new List<DriveRow>(); foreach (var d in DriveInfo.GetDrives()) { if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue; var n = new StringBuilder(261); var fs = new StringBuilder(64); var g = new StringBuilder(261); try { if (!GetVolumeInformationW(d.Name, n, 261, out uint s, out _, out _, fs, 64) || fs.ToString() != "NTFS") continue; GetVolumeNameForVolumeMountPointW(d.Name, g, 261); r.Add(new DriveRow { Letter = d.Name.Substring(0, 2).ToUpperInvariant(), Guid = g.ToString(), Label = n.ToString(), Serial = s }); } catch { } }
            return r;
        }
    }

    /// <summary>앱이 제거 프로그램 없이 지워졌을 때(포터블 폴더를 버림) 혼자 남지 않게: 켠 앱이 없어졌고 90일 동안 아무도 묻지 않았으면 스스로 물러남.
    /// 앱을 옮기거나 업데이트한 것은 괜찮음 (물어 오는 동안에는 남아 있음)</summary>
    public static class Left
    {
        public const int Days = 90; static string App_(string home) => Path.Combine(home, "app.txt"); static string Last(string home) => Path.Combine(home, "last.txt");
        public static bool Alone(string home, DateTime now) { try { var app = File.ReadAllText(App_(home)).Trim(); var last = File.Exists(Last(home)) ? File.GetLastWriteTimeUtc(Last(home)) : File.GetLastWriteTimeUtc(App_(home)); return app.Length > 0 && !File.Exists(app) && (now - last).TotalDays > Days; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        /// <summary>누가 물었음 (하루에 한 번만 적음)</summary>
        public static void Seen(string home, DateTime now) { try { var f = Last(home); if (!File.Exists(f) || (now - File.GetLastWriteTimeUtc(f)).TotalHours > 24) File.WriteAllText(f, "1"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string m, string d, int a); [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr m, string n, int a); [DllImport("advapi32.dll")] static extern bool DeleteService(IntPtr s); [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool MoveFileExW(string a, IntPtr b, int f);
        public static void Go(string home) { var m = OpenSCManagerW(null, null, 1); if (m == IntPtr.Zero) return; var s = OpenServiceW(m, Proto.Service, 0x10000); if (s != IntPtr.Zero) { DeleteService(s); CloseServiceHandle(s); } CloseServiceHandle(m); foreach (var f in Directory.GetFiles(home)) MoveFileExW(f, IntPtr.Zero, 4); MoveFileExW(home, IntPtr.Zero, 4); }
    }

    public sealed class PipeServer
    {
        /// <summary>허락된 사람이 물었을 때</summary>
        public event Action Asked;
        /// <summary>파이프를 끝내 만들지 못해 그만둠 (다른 프로그램이 이름을 차지함)</summary>
        public event Action<Exception> Died;
        public enum Who { Admins, Me }   // Me = 시험용: 지금 사용자만
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafePipeHandle CreateNamedPipeW(string n, uint open, uint mode, int max, int ob, int ib, int to, ref SA sa);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeClientSessionId(SafePipeHandle p, out int id);
        [StructLayout(LayoutKind.Sequential)] struct SA { public int n; public IntPtr sd; public bool inh; }

        // ── 한도 ──
        /// <summary>첫 글자까지 · 물음 전체까지 · 대답 한 덩어리를 받아 갈 때까지 · 일 전체 (ms)</summary>
        public int FirstMs = 2000, AskMs = 5000, WriteMs = 30000, WorkMs = 600000, RetryMs = 5000, Tries = 12;
        /// <summary>아직 누구인지 모르는 연결: 모두 · Windows 세션마다. 일하는 중: 모두 · 사용자마다</summary>
        public const int Wait = 8, WaitEach = 4, Work = 4, WorkEach = 2;
        readonly object _l = new object(); readonly Dictionary<string, int> _n = new Dictionary<string, int>(); int _wait, _work; public int Working { get { lock (_l) return _work; } }
        bool Enter(ref int all, int max, string who, int each) { lock (_l) { _n.TryGetValue(who, out int k); if (all >= max || k >= each) return false; all++; _n[who] = k + 1; return true; } }
        void Leave(ref int all, string who) { lock (_l) { all--; int k = _n[who] - 1; if (k > 0) _n[who] = k; else _n.Remove(who); } }

        readonly string _name; readonly Answerer _a; readonly Who _who; readonly CancellationTokenSource _stop = new CancellationTokenSource(); Thread _t; public volatile Exception Broken;
        public PipeServer(string name, Answerer a, Who who) { _name = name; _a = a; _who = who; }
        public void Start() { _t = new Thread(Loop) { IsBackground = true, Name = "pipe" }; _t.Start(); }
        public void Stop() { _stop.Cancel(); if (_t != Thread.CurrentThread) _t?.Join(3000); }

        public static PipeSecurity Rights(Who who)
        {
            var s = new PipeSecurity(); var no = new SecurityIdentifier(WellKnownSidType.NetworkSid, null); s.AddAccessRule(new PipeAccessRule(no, PipeAccessRights.FullControl, AccessControlType.Deny)); s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AnonymousSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            using (var id = WindowsIdentity.GetCurrent()) s.AddAccessRule(new PipeAccessRule(id.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            if (who == Who.Admins) s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow)); return s;
        }
        /// <summary>first = 이 이름의 파이프가 하나도 없어야 함 (다른 프로그램이 먼저 만들어 두었으면 실패)</summary>
        NamedPipeServerStream Make(bool first)
        {
            var sd = Rights(_who).GetSecurityDescriptorBinaryForm(); var h = GCHandle.Alloc(sd, GCHandleType.Pinned); try { var sa = new SA { n = Marshal.SizeOf(typeof(SA)), sd = h.AddrOfPinnedObject() }; var p = CreateNamedPipeW(@"\\.\pipe\" + _name, 3u | 0x40000000u | (first ? 0x80000u : 0), 8 /*REJECT_REMOTE*/, 255, 1 << 16, 256, 0, ref sa); if (p.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error()); return new NamedPipeServerStream(PipeDirection.InOut, true, false, p); } finally { h.Free(); }
        }
        /// <summary>이름을 놓지 않음: 이어진 파이프를 넘겨주기 전에 늘 다음 것을 먼저 만들어 둠. 하나도 없게 됐을 때만 다시 '내가 처음' 으로</summary>
        void Loop()
        {
            NamedPipeServerStream cur = null; int tries = 0; try
            {
                while (!_stop.IsCancellationRequested)
                {
                    if (cur == null) try { cur = Make(true); Broken = null; tries = 0; } catch (Win32Exception ex) { Broken = ex; if (++tries >= Tries) { Died?.Invoke(ex); return; } if (_stop.Token.WaitHandle.WaitOne(RetryMs)) return; continue; }
                    bool ok = false; try { var ar = cur.BeginWaitForConnection(null, null); if (WaitHandle.WaitAny(new[] { ar.AsyncWaitHandle, _stop.Token.WaitHandle }) == 1) return; cur.EndWaitForConnection(ar); ok = true; } catch (IOException) { } catch (InvalidOperationException) { }
                    NamedPipeServerStream next = null; try { next = Make(false); } catch (Win32Exception) { }
                    if (next != null) { var q = cur; cur = next; if (ok) Hand(q); else q.Dispose(); continue; }
                    // 새로 만들 수 없음: 하나뿐인 것을 놓지 않고 이 손님만 돌려보냄
                    try { cur.Disconnect(); } catch (Exception ex) when (ex is IOException || ex is InvalidOperationException) { cur.Dispose(); cur = null; } if (_stop.Token.WaitHandle.WaitOne(100)) return;
                }
            }
            finally { cur?.Dispose(); }
        }
        void Hand(NamedPipeServerStream p)
        {
            string who = "s" + (GetNamedPipeClientSessionId(p.SafePipeHandle, out int s) ? s : -1); if (!Enter(ref _wait, Wait, who, WaitEach)) { p.Dispose(); return; } bool waiting = true; void Done() { if (waiting) { waiting = false; Leave(ref _wait, who); } }
            var th = new Thread(() => { try { One(p, Done); } catch (Exception) { } finally { try { p.Dispose(); } catch { } Done(); } }) { IsBackground = true, Name = "ask" }; try { th.Start(); } catch (OutOfMemoryException) { p.Dispose(); Done(); }
        }
        void One(NamedPipeServerStream p, Action known)
        {
            // 물음 32바이트에 한 번의 시간 한도. 몇 글자라도 받아야 누구인지 물을 수 있어서, 받자마자 사람부터 확인
            var sw = Stopwatch.StartNew(); var b = new byte[32]; int at = Get(p, b, 0, FirstMs); if (at <= 0) return; string sid = Allowed(p); if (sid == null) { Out(p, "admins only"); return; }
            while (at < 32) { int left = AskMs - (int)sw.ElapsedMilliseconds, k = left <= 0 ? 0 : Get(p, b, at, left); if (k <= 0) return; at += k; } if (sw.ElapsedMilliseconds > AskMs) return;
            if (!Enter(ref _work, Work, sid, WorkEach)) { Out(p, "busy"); return; } known(); try { Asked?.Invoke(); using (var ct = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token)) { ct.CancelAfter(WorkMs); _a.Answer(b, new Slow(p, WriteMs, _stop.Token), ct.Token); } Last(p, WriteMs); } finally { Leave(ref _work, sid); }
        }
        int Get(NamedPipeServerStream p, byte[] b, int at, int ms) { var t = p.ReadAsync(b, at, b.Length - at); try { return t.Wait(ms, _stop.Token) ? t.Result : 0; } catch (AggregateException) { return 0; } }
        void Out(NamedPipeServerStream p, string why) { new Proto.Out(new Slow(p, 2000, _stop.Token)).Fail(why); Last(p, 2000); }
        /// <summary>손님이 다 읽고 끊을 때까지, 그러나 정한 시간까지만</summary>
        void Last(NamedPipeServerStream p, int ms) => Get(p, new byte[1], 0, ms);

        /// <summary>정한 시간 안에 받아 가지 않으면 끊는 쓰기</summary>
        sealed class Slow : Stream
        {
            readonly Stream _p; readonly int _ms; readonly CancellationToken _ct; public Slow(Stream p, int ms, CancellationToken ct) { _p = p; _ms = ms; _ct = ct; }
            public override void Write(byte[] b, int o, int n) { bool ok; try { ok = _p.WriteAsync(b, o, n).Wait(_ms, _ct); } catch (AggregateException ex) { throw new IOException("closed", ex); } if (!ok) throw new IOException("slow"); }
            public override void Flush() { } public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); } public override int Read(byte[] b, int o, int n) => throw new NotSupportedException(); public override long Seek(long o, SeekOrigin w) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
        }
        /// <summary>물은 사람 (허락되지 않으면 null)</summary>
        string Allowed(NamedPipeServerStream p)
        {
            string sid = null; try { p.RunAsClient(() => { using (var id = WindowsIdentity.GetCurrent(TokenAccessLevels.Query)) if (!id.IsAnonymous && !id.IsGuest && id.User != null && (_who == Who.Me || Admins.Token(id.Token))) sid = id.User.Value; }); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is InvalidOperationException) { } return sid;
        }
    }
}

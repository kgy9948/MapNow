// 이름 붙은 파이프: 이 PC 에 로그인한 사용자만 이을 수 있고(네트워크는 막음), 이은 뒤에도 그 사람이 관리자 묶음에 드는지 확인한다.
// 왜 관리자만: 서비스는 모든 파일의 이름을 볼 수 있어, 그렇지 않으면 다른 Windows 사용자가 감춘 파일 이름이 보일 수 있다.
using System;
using System.Collections.Generic;
using System.ComponentModel;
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
        public enum Who { Admins, Me }   // Me = 시험용: 지금 사용자만
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafePipeHandle CreateNamedPipeW(string n, uint open, uint mode, int max, int ob, int ib, int to, ref SA sa);
        [StructLayout(LayoutKind.Sequential)] struct SA { public int n; public IntPtr sd; public bool inh; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr t, int cls, out int v, int len, out int got);
        readonly string _name; readonly Answerer _a; readonly Who _who; readonly CancellationTokenSource _stop = new CancellationTokenSource(); readonly SemaphoreSlim _slots = new SemaphoreSlim(4); Thread _t; bool _first = true; public Exception Broken;
        public PipeServer(string name, Answerer a, Who who) { _name = name; _a = a; _who = who; }
        public void Start() { _t = new Thread(Loop) { IsBackground = true, Name = "pipe" }; _t.Start(); }
        public void Stop() { _stop.Cancel(); try { using (var c = new NamedPipeClientStream(".", _name, PipeDirection.InOut)) c.Connect(200); } catch { } _t?.Join(2000); }

        public static PipeSecurity Rights(Who who)
        {
            var s = new PipeSecurity(); var no = new SecurityIdentifier(WellKnownSidType.NetworkSid, null); s.AddAccessRule(new PipeAccessRule(no, PipeAccessRights.FullControl, AccessControlType.Deny)); s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AnonymousSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            using (var id = WindowsIdentity.GetCurrent()) s.AddAccessRule(new PipeAccessRule(id.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            if (who == Who.Admins) s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow)); return s;
        }
        NamedPipeServerStream Make()
        {
            // 첫 파이프는 '내가 처음' 이어야 함: 다른 프로그램이 같은 이름을 먼저 만들어 두었으면 실패
            var sd = Rights(_who).GetSecurityDescriptorBinaryForm(); var h = GCHandle.Alloc(sd, GCHandleType.Pinned); try { var sa = new SA { n = Marshal.SizeOf(typeof(SA)), sd = h.AddrOfPinnedObject() }; var p = CreateNamedPipeW(@"\\.\pipe\" + _name, 3u | 0x40000000u | (_first ? 0x80000u : 0), 8 /*REJECT_REMOTE*/, 8, 1 << 16, 256, 0, ref sa); if (p.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error()); _first = false; return new NamedPipeServerStream(PipeDirection.InOut, true, false, p); } finally { h.Free(); }
        }
        void Loop()
        {
            while (!_stop.IsCancellationRequested)
            {
                NamedPipeServerStream p = null; try { _slots.Wait(_stop.Token); p = Make(); p.WaitForConnection(); var q = p; p = null; Task.Run(() => { try { One(q); } catch { } finally { try { q.Dispose(); } catch { } _slots.Release(); } }); }
                catch (OperationCanceledException) { return; } catch (Exception ex) { p?.Dispose(); _slots.Release(); if (_first) { Broken = ex; return; } if (_stop.Token.WaitHandle.WaitOne(1000)) return; }
            }
        }
        void One(NamedPipeServerStream p)
        {
            if (_stop.IsCancellationRequested) return; var b = new byte[32]; int at = 0; while (at < 32) { var t = p.ReadAsync(b, at, 32 - at); if (!t.Wait(5000) || t.Result <= 0) return; at += t.Result; }
            if (!Allowed(p)) { new Proto.Out(p).Fail("admins only"); return; } Asked?.Invoke();
            using (var ct = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token)) { ct.CancelAfter(TimeSpan.FromMinutes(10)); _a.Answer(b, p, ct.Token); try { p.WaitForPipeDrain(); } catch (IOException) { } }
        }
        bool Allowed(NamedPipeServerStream p)
        {
            bool ok = false; p.RunAsClient(() =>
            {
                using (var id = WindowsIdentity.GetCurrent(TokenAccessLevels.Query)) { if (_who == Who.Me) { ok = true; return; } if (id.IsAnonymous || id.IsGuest) return; if (GetTokenInformation(id.Token, 18, out int kind, 4, out _) && (kind == 2 || kind == 3)) { ok = true; return; } ok = new WindowsPrincipal(id).IsInRole(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)); }
            }); return ok;
        }
    }
}

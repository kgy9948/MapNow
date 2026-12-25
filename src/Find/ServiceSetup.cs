// 색인 서비스 켜기 · 끄기 (사용자가 눌렀을 때 관리자 확인 한 번). 서비스 프로그램은 앱 안에 들어 있는 것을 관리자만 바꿀 수 있는 폴더에 꺼내 쓴다
//   · 그 폴더의 권한 · 내용(SHA-256)을 확인한 뒤에만 서비스로 등록
//   · 스스로 업데이트하지 않음: 앱 안의 것과 다르면 설정에서 알려 주고, 다시 켤 때만 (관리자 확인 한 번) 바꿈
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using NowKit;

namespace MapNow.Find
{
    public static class ServiceSetup
    {
        public const int Ok = 0, NotAdmin = 5, NoFile = 21, BadFolder = 22, BadCopy = 23, ScmFail = 24, NoAnswer = 25, NameTaken = 26, StillThere = 27, NotMember = 28, Declined = 1223;
        /// <summary>(시험용) Program Files 대신 쓸 곳</summary>
        internal static string TestBase; public static string Home => Path.Combine(TestBase ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NAMU.LABS", "SwiftHaul Index"); public static string Exe => Path.Combine(Home, "SwiftIndex.exe");
        public static byte[] Bytes() { using (var s = typeof(ServiceSetup).Assembly.GetManifestResourceStream("SwiftIndex.exe")) { if (s == null) return null; var b = new byte[s.Length]; int k = 0, n; while (k < b.Length && (n = s.Read(b, k, b.Length - k)) > 0) k += n; return b; } }
        static string Sha(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
        public static bool Available => Environment.Is64BitOperatingSystem && Bytes() != null; public static bool Installed => SvcClient.Status().state != 0 && SvcClient.TestPipe == null; public static bool Running => SvcClient.Status().state == 4;
        /// <summary>설치된 서비스가 앱 안의 것과 같은지</summary>
        public static bool Current { get { try { return Sha(File.ReadAllBytes(Exe)) == Sha(Bytes()); } catch { return false; } } }

        // ── 보통 권한 쪽 ──
        /// <summary>나 · 관리자 · Windows 말고도 이 앱의 폴더를 바꿀 수 있는 사람이 있는지. 있으면 켜기 전에 알려 줌: 관리자 확인을 누르기 전에 앱을 바꿔치기할 수 있어서</summary>
        public static bool Shared(string exe = null)
        {
            const FileSystemRights Up = FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership, W = FileSystemRights.WriteData | FileSystemRights.AppendData | Up;
            try
            {
                exe = exe ?? Kit.ExePath; string me; using (var id = WindowsIdentity.GetCurrent()) me = id.User.Value; var ok = new[] { me, "S-1-5-18", Admins.Sid, "S-1-3-0", "S-1-3-4", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464" };
                bool Bad(FileSystemSecurity s, FileSystemRights r) { if (!ok.Contains(s.GetOwner(typeof(SecurityIdentifier))?.Value)) return true; foreach (FileSystemAccessRule a in s.GetAccessRules(true, true, typeof(SecurityIdentifier))) if (a.AccessControlType == AccessControlType.Allow && (a.PropagationFlags & PropagationFlags.InheritOnly) == 0 && (a.FileSystemRights & r) != 0 && !ok.Contains(a.IdentityReference.Value)) return true; return false; }
                if (Bad(File.GetAccessControl(exe), W)) return true; var d = Path.GetDirectoryName(exe); if (Bad(Directory.GetAccessControl(d), W)) return true; while ((d = Path.GetDirectoryName(d)) != null && Path.GetDirectoryName(d) != null) if (Bad(Directory.GetAccessControl(d), Up)) return true; return false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) { return true; }
        }
        public static int Elevate(string what)
        {
            if (App.Test.Length > 0) return Declined; if (what == "install" && !Admins.Me) return NotMember; try { using (var p = Process.Start(new ProcessStartInfo(Kit.ExePath, "--index-" + what) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory })) { p.WaitForExit(120000); return p.HasExited ? p.ExitCode : NoAnswer; } } catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return Declined; }
        }
        public static string Why(int c) => I18n.T(c == Declined ? "관리자 확인을 취소했습니다. 서비스 없이도 폴더를 훑어 색인합니다." : c == NotAdmin ? "관리자 권한이 필요합니다." : c == NoFile ? "이 판에는 서비스 프로그램이 들어 있지 않습니다." : c == BadFolder ? "서비스를 둘 폴더를 보통 프로그램이 바꿀 수 있어 멈췄습니다. 회사 정책이나 다른 프로그램이 권한을 바꿨을 수 있습니다." : c == BadCopy ? "꺼낸 파일이 앱 안의 것과 달라 멈췄습니다. 백신이 막았을 수 있습니다." : c == NotMember ? "이 Windows 계정은 관리자 묶음에 들어 있지 않습니다. 서비스는 관리자에게만 답하므로 켜도 쓸 수 없습니다. 서비스 없이도 폴더를 훑어 찾을 수 있습니다." : c == NameTaken ? "다른 프로그램이 서비스의 통로 이름을 쓰고 있어 되돌렸습니다. PC 를 다시 시작한 뒤 한 번 더 해 주세요. 또 그러면 모르는 프로그램이 돌고 있는지 확인해 주세요." : c == StillThere ? "서비스나 그 파일이 아직 남아 있습니다. PC 를 다시 시작한 뒤 한 번 더 지워 주세요." : c == NoAnswer ? "서비스가 대답하지 않아 되돌렸습니다. 폴더를 훑는 방법은 그대로 쓸 수 있습니다." : "Windows 에 서비스를 등록하지 못했습니다.") + (c > 30 && c != Declined ? " (" + c + ")" : "");

        // ── 관리자 쪽 ──
        public static int Admin(string[] a) { if (!Kit.IsAdmin) return NotAdmin; try { return a[0] == "--index-install" ? Install() : a[0] == "--index-remove" ? Remove() : 2; } catch (Win32Exception ex) { return 10000 + ex.NativeErrorCode; } catch (Exception) { return ScmFail; } }   // 관리자 권한에서는 앱의 자료 폴더에 아무것도 쓰지 않음 (까닭은 종료 코드로)
        /// <summary>관리자만 쓸 수 있는 폴더를 만들고 실행 파일을 꺼낸 뒤 다시 읽어 확인</summary>
        internal static int Unpack()
        {
            var b = Bytes(); if (b == null) return NoFile; var par = Path.GetDirectoryName(Home); foreach (var d in new[] { par, Home }) if (Directory.Exists(d) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) return BadFolder;
            // 권한 · 주인(관리자 묶음)부터 정하고, 그다음에 안을 비움
            try { Protected.MakeDir(par); Protected.MakeDir(Home); } catch (IOException) { return BadFolder; }
            foreach (var f in Directory.GetFiles(Home)) try { File.Delete(f); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { if (!f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return BadFolder; } foreach (var d in Directory.GetDirectories(Home)) Directory.Delete(d, (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0);
            Protected.Put(Exe, b); Protected.Put(Path.Combine(Home, "app.txt"), new System.Text.UTF8Encoding(false).GetBytes(Kit.ExePath)); if (!Protected.Check(Exe, false, out _) || !Protected.Check(Home, true, out _)) return BadFolder; return Sha(File.ReadAllBytes(Exe)) == Sha(b) ? Ok : BadCopy;
        }
        /// <summary>어디서든 실패하면 반쯤 된 서비스를 남기지 않음</summary>
        static int Install() { int c; try { c = Install_(); } catch { Remove(); throw; } if (c != Ok) Remove(); return c; }
        static int Install_()
        {
            Stop(false); int c = Unpack(); if (c != Ok) return c; var m = OpenSCManagerW(null, null, 0xF003F); if (m == IntPtr.Zero) return ScmFail; try
            {
                var s = OpenServiceW(m, Proto.Service, 0xF01FF); string bin = "\"" + Exe + "\""; if (s == IntPtr.Zero) { s = CreateServiceW(m, Proto.Service, "SwiftHaul Index", 0xF01FF, 0x10, 2, 0, bin, null, IntPtr.Zero, null, null, null); if (s == IntPtr.Zero) return ScmFail; } else if (!ChangeServiceConfigW(s, 0x10, 2, 0, bin, null, IntPtr.Zero, null, null, null, "SwiftHaul Index")) { CloseServiceHandle(s); return ScmFail; }
                try
                {
                    var ds = new Desc { t = I18n.En ? "Reads the list of file names on NTFS drives for SwiftHaul's search. It only reads and answers administrators of this PC." : "SwiftHaul 찾기를 위해 NTFS 드라이브의 파일 이름표를 읽습니다. 읽기만 하고, 이 PC 의 관리자에게만 답합니다." }; ChangeServiceConfig2W(s, 1, ref ds); var dl = new Delay { on = 1 }; ChangeServiceConfig2D(s, 3, ref dl);
                    // 꼭 필요한 권한만 남김. 그걸로 대답하지 않으면 권한을 늘리지 않고 그만둠
                    if (!Priv(s, "SeChangeNotifyPrivilege\0SeImpersonatePrivilege\0SeManageVolumePrivilege\0\0")) return ScmFail; if (!StartServiceW(s, 0, null) && Marshal.GetLastWin32Error() != 1056) return ScmFail;
                    for (int i = 0; i < 200; i++) { Thread.Sleep(150); try { int st = SvcClient.Status().state; if (st == 4 && SvcClient.Hello() != null) return Ok; if (st == 1 && i > 20) break; } catch (Exception) { } } return SvcClient.Taken ? NameTaken : NoAnswer;
                }
                finally { if (s != IntPtr.Zero) CloseServiceHandle(s); }
            }
            finally { CloseServiceHandle(m); }
        }
        static void Stop(bool delete) { var m = OpenSCManagerW(null, null, 1); if (m == IntPtr.Zero) return; try { var s = OpenServiceW(m, Proto.Service, 0x10024); if (s == IntPtr.Zero) return; try { var st = new int[7]; ControlService(s, 1, st); for (int i = 0; i < 50 && SvcClient.Status().state > 1; i++) Thread.Sleep(100); if (delete) DeleteService(s); } finally { CloseServiceHandle(s); } for (int i = 0; delete && i < 30 && SvcClient.Status().state != 0; i++) Thread.Sleep(100); } finally { CloseServiceHandle(m); } }
        static int Remove() { Stop(true); for (int i = 0; i < 20 && Directory.Exists(Home); i++) try { Directory.Delete(Home, true); } catch { Thread.Sleep(150); } if (File.Exists(Exe)) Native.MoveFileExW(Exe, null, Native.MOVEFILE_DELAY_UNTIL_REBOOT); return SvcClient.Status().state != 0 || Directory.Exists(Home) ? StillThere : Ok; }
        /// <summary>보통 권한으로 앱을 지우는 중: 앱 폴더의 파일을 붙잡지 않게 Windows 의 명령만으로 (고정된 글, 관리자 확인 한 번)</summary>
        static ProcessStartInfo Goodbye() { string sys = Environment.SystemDirectory; return new ProcessStartInfo(Path.Combine(sys, "cmd.exe"), "/d /c \"\"" + sys + "\\sc.exe\" stop " + Proto.Service + " & \"" + sys + "\\sc.exe\" delete " + Proto.Service + " & \"" + sys + "\\ping.exe\" -n 6 127.0.0.1 >nul & rmdir /s /q \"" + Home + "\"\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = sys }; }
        /// <summary>앱을 지울 때 함께 (제거 프로그램이 관리자면 바로, 아니면 관리자 확인 한 번)</summary>
        public static void RemoveWithApp() { try { if (App.Test.Length > 0 || !Installed) return; if (Kit.IsAdmin) Remove(); else using (var p = Process.Start(Goodbye())) p.WaitForExit(50000); } catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { } catch (Exception ex) { Kit.Log("색인 서비스 치우기: " + ex.Message); } }

        [StructLayout(LayoutKind.Sequential)] struct Desc { [MarshalAs(UnmanagedType.LPWStr)] public string t; } [StructLayout(LayoutKind.Sequential)] struct Delay { public int on; } static bool Priv(IntPtr s, string p) { var h = Marshal.StringToHGlobalUni(p); try { var x = new Ptr { p = h }; return ChangeServiceConfig2P(s, 6, ref x); } finally { Marshal.FreeHGlobal(h); } } [StructLayout(LayoutKind.Sequential)] struct Ptr { public IntPtr p; }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManagerW(string m, string d, int acc); [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenServiceW(IntPtr m, string n, int acc); [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateServiceW(IntPtr m, string n, string d, int acc, int type, int start, int err, string bin, string grp, IntPtr tag, string dep, string user, string pw); [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ChangeServiceConfigW(IntPtr s, int type, int start, int err, string bin, string grp, IntPtr tag, string dep, string user, string pw, string disp);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeServiceConfig2W", SetLastError = true)] static extern bool ChangeServiceConfig2W(IntPtr s, int l, ref Desc d); [DllImport("advapi32.dll", EntryPoint = "ChangeServiceConfig2W", SetLastError = true)] static extern bool ChangeServiceConfig2D(IntPtr s, int l, ref Delay d); [DllImport("advapi32.dll", EntryPoint = "ChangeServiceConfig2W", SetLastError = true)] static extern bool ChangeServiceConfig2P(IntPtr s, int l, ref Ptr d);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool StartServiceW(IntPtr s, int n, string[] a); [DllImport("advapi32.dll", SetLastError = true)] static extern bool ControlService(IntPtr s, int c, int[] st); [DllImport("advapi32.dll", SetLastError = true)] static extern bool DeleteService(IntPtr s);
    }
}

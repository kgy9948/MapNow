// 누가 묻는지: 관리자 묶음(S-1-5-32-544)에 정말 들어 있는지를 토큰의 묶음 목록에서 직접 봄.
//   · '나뉜 토큰' 인지로는 알 수 없음: Windows 는 백업 운영자처럼 관리자가 아닌 묶음의 토큰도 나눔
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace MapNow.Find
{
    public static class Admins
    {
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr t, int cls, IntPtr b, int len, out int got);
        [StructLayout(LayoutKind.Sequential)] struct SA { public IntPtr Sid; public uint Attr; }
        public const string Sid = "S-1-5-32-544"; const uint Enabled = 4, DenyOnly = 0x10;
        static T Info<T>(IntPtr t, int cls, Func<IntPtr, int, T> read) { GetTokenInformation(t, cls, IntPtr.Zero, 0, out int n); if (n <= 0 || n > 1 << 20) throw new Win32Exception(Marshal.GetLastWin32Error()); var b = Marshal.AllocHGlobal(n); try { if (!GetTokenInformation(t, cls, b, n, out n)) throw new Win32Exception(Marshal.GetLastWin32Error()); return read(b, n); } finally { Marshal.FreeHGlobal(b); } }
        public static List<(string sid, uint attr)> Groups(IntPtr token) => Info(token, 2, (b, n) => { var r = new List<(string, uint)>(); int c = Marshal.ReadInt32(b), z = Marshal.SizeOf(typeof(SA)); for (int i = 0; i < c && IntPtr.Size + (i + 1) * z <= n; i++) { var a = (SA)Marshal.PtrToStructure(b + IntPtr.Size + i * z, typeof(SA)); r.Add((new SecurityIdentifier(a.Sid).Value, a.Attr)); } return r; });
        /// <summary>관리자 묶음에 듦: 켜져 있거나(관리자 권한), 거부 전용으로만 들어 있거나(관리자 계정의 보통 권한)</summary>
        public static bool In(IEnumerable<(string sid, uint attr)> g) => g.Any(x => x.sid == Sid && (x.attr & (Enabled | DenyOnly)) != 0);
        public static bool Token(IntPtr t) { try { return In(Groups(t)); } catch (Win32Exception) { return false; } catch (ArgumentException) { return false; } }
        /// <summary>지금 이 사용자</summary>
        public static bool Me { get { using (var id = WindowsIdentity.GetCurrent()) return Token(id.Token); } }
        /// <summary>관리자 권한으로 도는 토큰인지</summary>
        public static bool Elevated(IntPtr t) { try { return Info(t, 20, (b, n) => Marshal.ReadInt32(b) != 0); } catch (Win32Exception) { return false; } }
    }
}

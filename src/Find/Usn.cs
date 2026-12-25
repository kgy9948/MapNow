// 바뀐 기록(USN 저널). 관리자 권한이면 볼륨을 열어서, 아니면 드라이브의 맨 위 폴더로 '이름이 지워진' 저널을 (Windows 가 보통 사용자에게 허락하는 방법)
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MapNow.Find
{
    public struct UsnEv { public ulong File, Parent; public long Usn; public uint Reason, Attr; public uint Rec => (uint)(File & 0xFFFFFFFFFFFF); public uint ParentRec => (uint)(Parent & 0xFFFFFFFFFFFF); public bool Deleted => (Reason & 0x200) != 0; }
    public sealed class JournalGone : Exception { }

    public sealed class Usn : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sa, uint d, uint f, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] i, int il, byte[] o, int ol, out int got, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(SafeFileHandle h, long d, out long np, int m);
        [DllImport("kernel32.dll", SetLastError = true)] static extern unsafe bool ReadFile(SafeFileHandle h, byte* b, int n, out int got, IntPtr ov);
        public readonly SafeFileHandle H; readonly bool _raw; readonly byte[] _b = new byte[65536]; public ulong Id; public long First, Next;
        /// <summary>drive = "C:". raw = 볼륨을 바로 엶 (관리자)</summary>
        public Usn(string drive, bool raw) { _raw = raw; H = raw ? CreateFileW(@"\\.\" + drive, 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero) : CreateFileW(@"\\?\" + drive + "\\", 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero); if (H.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error()); }
        /// <summary>저널이 있으면 번호와 자리를 읽음</summary>
        public bool Query() { var o = new byte[80]; if (!DeviceIoControl(H, 0x900F4, null, 0, o, 80, out int n, IntPtr.Zero) || n < 56) return false; Id = BitConverter.ToUInt64(o, 0); First = BitConverter.ToInt64(o, 8); Next = BitConverter.ToInt64(o, 16); return true; }
        /// <summary>usn 다음의 바뀐 것들. 저널이 지워졌거나 너무 오래됐으면 JournalGone</summary>
        public List<UsnEv> Read(ref long usn, ulong id, int max = 200000, System.Threading.CancellationToken ct = default(System.Threading.CancellationToken))
        {
            var r = new List<UsnEv>(); while (r.Count < max)
            {
                ct.ThrowIfCancellationRequested();
                var i = new byte[48]; BitConverter.GetBytes(usn).CopyTo(i, 0); BitConverter.GetBytes(0xFFFFFFFFu).CopyTo(i, 8); BitConverter.GetBytes(id).CopyTo(i, 32); i[40] = 2; i[42] = 3;
                if (!DeviceIoControl(H, _raw ? 0x900BBu : 0x903ABu, i, 48, _b, _b.Length, out int n, IntPtr.Zero)) { int e = Marshal.GetLastWin32Error(); if (e == 38) return r; if (e == 1179 || e == 1178 || e == 1181 || e == 87) throw new JournalGone(); throw new Win32Exception(e); }
                if (n < 8) return r; long next = BitConverter.ToInt64(_b, 0); Parse(_b, 8, n, r); if (next == usn || n == 8) { usn = next; return r; } usn = next;
            }
            return r;
        }
        public static void Parse(byte[] b, int at, int end, List<UsnEv> to)
        {
            while (at + 60 <= end)
            {
                int l = BitConverter.ToInt32(b, at), v = BitConverter.ToUInt16(b, at + 4); if (l < 60 || at + l > end) return;
                if (v == 2) to.Add(new UsnEv { File = BitConverter.ToUInt64(b, at + 8), Parent = BitConverter.ToUInt64(b, at + 16), Usn = BitConverter.ToInt64(b, at + 24), Reason = BitConverter.ToUInt32(b, at + 40), Attr = BitConverter.ToUInt32(b, at + 52) });
                else if (v == 3 && l >= 76) to.Add(new UsnEv { File = BitConverter.ToUInt64(b, at + 8), Parent = BitConverter.ToUInt64(b, at + 24), Usn = BitConverter.ToInt64(b, at + 40), Reason = BitConverter.ToUInt32(b, at + 56), Attr = BitConverter.ToUInt32(b, at + 68) });
                at += l;
            }
        }
        /// <summary>파일 기록 하나 그대로 (관리자). 없는 번호면 null, 읽지 못했으면 빈 배열</summary>
        public byte[] Record(uint rec, int size) { var o = new byte[size + 12]; if (!DeviceIoControl(H, 0x90068, BitConverter.GetBytes((long)rec), 8, o, o.Length, out int n, IntPtr.Zero)) { int e = Marshal.GetLastWin32Error(); return e == 87 || e == 38 || e == 2 ? null : new byte[0]; } if (n < 12) return new byte[0]; if (BitConverter.ToUInt32(o, 0) != rec) return null; var r = new byte[size]; Buffer.BlockCopy(o, 12, r, 0, Math.Min(size, n - 12)); return r; }
        public void Dispose() => H.Dispose();
        /// <summary>볼륨을 바로 읽기 (관리자)</summary>
        public unsafe sealed class RawDisk : IDisk { readonly Usn _u; public RawDisk(Usn u) { _u = u; } public int Read(long at, byte[] b, int off, int n) { lock (_u) { if (!SetFilePointerEx(_u.H, at, out _, 0)) return 0; int k = 0; fixed (byte* p = b) while (k < n) { if (!ReadFile(_u.H, p + off + k, n - k, out int g, IntPtr.Zero) || g == 0) break; k += g; } return k; } } }
    }
}

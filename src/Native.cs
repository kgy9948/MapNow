// Win32 직접 호출: 긴 경로(\\?\) · 무버퍼 입출력 · 파일 정보 · 디스크 종류(SSD/HDD) · 물리 디스크 번호
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MapNow
{
    public static unsafe class Native
    {
        public const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, DELETE = 0x00010000, FILE_WRITE_ATTRIBUTES = 0x100, FILE_READ_ATTRIBUTES = 0x80;
        public const uint WRITE_DAC = 0x40000, READ_CONTROL = 0x20000;
        public const uint SHARE_READ = 1, SHARE_WRITE = 2, SHARE_DELETE = 4;
        public const uint CREATE_NEW = 1, CREATE_ALWAYS = 2, OPEN_EXISTING = 3;
        public const uint FLAG_NO_BUFFERING = 0x20000000, FLAG_SEQUENTIAL = 0x08000000, FLAG_BACKUP = 0x02000000, FLAG_OPEN_REPARSE = 0x00200000, FLAG_WRITE_THROUGH = 0x80000000;
        public const int ERROR_FILE_NOT_FOUND = 2, ERROR_PATH_NOT_FOUND = 3, ERROR_ACCESS_DENIED = 5, ERROR_SHARING_VIOLATION = 32, ERROR_HANDLE_EOF = 38, ERROR_FILE_EXISTS = 80, ERROR_INVALID_PARAMETER = 87, ERROR_DISK_FULL = 112, ERROR_ALREADY_EXISTS = 183, ERROR_NOT_SAME_DEVICE = 17;

        /// <summary>\\?\ 를 붙인 경로 (260자 제한 없음)</summary>
        public static string L(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            if (p.StartsWith(@"\\")) return @"\\?\UNC\" + p.Substring(2);
            return @"\\?\" + p;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle h, byte* buf, int n, out int read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle h, byte* buf, int n, out int written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long np, int method);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle h, int cls, void* info, int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int cls, void* info, int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CreateDirectoryW(string p, IntPtr sa);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool RemoveDirectoryW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool DeleteFileW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool MoveFileExW(string a, string b, uint flags);
        public const uint MOVEFILE_REPLACE_EXISTING = 1, MOVEFILE_COPY_ALLOWED = 2, MOVEFILE_DELAY_UNTIL_REBOOT = 4;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint GetFileAttributesW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetFileAttributesW(string p, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetFileAttributesExW(string p, int level, out WIN32_FILE_ATTRIBUTE_DATA d);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CopyFileExW(string a, string b, IntPtr prog, IntPtr data, IntPtr cancel, uint flags);
        public const uint COPY_FILE_COPY_SYMLINK = 0x800;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CreateSymbolicLinkW(string link, string target, uint flags);

        public const uint INVALID_ATTR = 0xFFFFFFFF;
        public const uint A_READONLY = 1, A_HIDDEN = 2, A_SYSTEM = 4, A_DIR = 0x10, A_ARCHIVE = 0x20, A_NORMAL = 0x80, A_REPARSE = 0x400, A_COMPRESSED = 0x800, A_OFFLINE = 0x1000, A_ENCRYPTED = 0x4000, A_SPARSE = 0x200;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct WIN32_FILE_ATTRIBUTE_DATA { public uint Attr; public long Created, Accessed, Written; public uint SizeHigh, SizeLow; }

        public static bool Stat(string path, out WIN32_FILE_ATTRIBUTE_DATA d) => GetFileAttributesExW(L(path), 0, out d);
        public static bool Exists(string path) => GetFileAttributesW(L(path)) != INVALID_ATTR;
        public static bool IsDir(string path) { uint a = GetFileAttributesW(L(path)); return a != INVALID_ATTR && (a & A_DIR) != 0; }

        public static Exception Err(string what, string path = null, int code = -1)
        {
            if (code < 0) code = Marshal.GetLastWin32Error();
            string m = new Win32Exception(code).Message;
            return new IOException((what != null ? what + ": " : "") + m + (path != null ? " (" + path + ")" : ""), unchecked((int)0x80070000) | code) { Data = { ["code"] = code } };
        }
        public static int Code(Exception ex) => ex?.Data["code"] is int c ? c : ex is IOException io ? io.HResult & 0xFFFF : 0;

        // ── FILE_BASIC_INFO: 시간 · 속성 한 번에 ──
        [StructLayout(LayoutKind.Sequential)]
        public struct FILE_BASIC_INFO { public long Created, Accessed, Written, Changed; public uint Attr; uint _pad; }
        public static bool SetBasic(SafeFileHandle h, long created, long accessed, long written, uint attr)
        {
            var b = new FILE_BASIC_INFO { Created = created, Accessed = accessed, Written = written, Changed = 0, Attr = attr };
            return SetFileInformationByHandle(h, 0 /*FileBasicInfo*/, &b, sizeof(FILE_BASIC_INFO));
        }
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "SetFileInformationByHandle")]
        static extern bool SetFileInformationByHandleRaw(IntPtr h, int cls, void* info, int size);
        public static bool SetBasic(IntPtr h, long created, long accessed, long written, uint attr)
        {
            var b = new FILE_BASIC_INFO { Created = created, Accessed = accessed, Written = written, Changed = 0, Attr = attr };
            return SetFileInformationByHandleRaw(h, 0, &b, sizeof(FILE_BASIC_INFO));
        }
        public delegate uint CopyProgress(long total, long done, long streamSize, long streamDone, uint stream, uint reason, IntPtr hSrc, IntPtr hDst, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CopyFileExW")]
        public static extern bool CopyFileExCb(string a, string b, CopyProgress prog, IntPtr data, IntPtr cancel, uint flags);
        public static bool SetEof(SafeFileHandle h, long size) => SetFileInformationByHandle(h, 6 /*FileEndOfFileInfo*/, &size, 8);
        public static bool SetAlloc(SafeFileHandle h, long size) => SetFileInformationByHandle(h, 5 /*FileAllocationInfo*/, &size, 8);
        /// <summary>열린 핸들로 지우기 표시 (닫을 때 지워짐)</summary>
        public static bool MarkDelete(SafeFileHandle h) { byte b = 1; return SetFileInformationByHandle(h, 4 /*FileDispositionInfo*/, &b, 1); }

        /// <summary>기본 ::$DATA 말고 다른 데이터 흐름(ADS) 이름들 (예: ":Zone.Identifier:$DATA")</summary>
        public static List<(string name, long size)> Streams(SafeFileHandle h)
        {
            var res = new List<(string, long)>();
            int cap = 4096;
            for (int tries = 0; tries < 4; tries++)
            {
                var buf = Marshal.AllocHGlobal(cap);
                try
                {
                    if (!GetFileInformationByHandleEx(h, 7 /*FileStreamInfo*/, (void*)buf, cap))
                    {
                        int e = Marshal.GetLastWin32Error();
                        if (e == 234 /*MORE_DATA*/ || e == 122 /*INSUFFICIENT_BUFFER*/) { cap *= 4; continue; }
                        return res;   // 38 = 흐름 없음 (폴더) 등
                    }
                    byte* p = (byte*)buf;
                    while (true)
                    {
                        uint next = *(uint*)p; uint nameLen = *(uint*)(p + 4); long size = *(long*)(p + 8);
                        string name = new string((char*)(p + 24), 0, (int)nameLen / 2);
                        if (name != "::$DATA") res.Add((name, size));
                        if (next == 0) break;
                        p += next;
                    }
                    return res;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return res;
        }

        // ── 찾기 (FindFirstFileEx, 큰 묶음으로 읽기) ──
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        public struct WIN32_FIND_DATA
        {
            public uint Attr; public long Created, Accessed, Written; public uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileExW(string p, int level, out WIN32_FIND_DATA d, int op, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA d);
        [DllImport("kernel32.dll")] public static extern bool FindClose(IntPtr h);
        public static readonly IntPtr INVALID = new IntPtr(-1);

        /// <summary>폴더 안의 항목 (., .. 빼고)</summary>
        public static IEnumerable<WIN32_FIND_DATA> List(string dir)
        {
            var h = FindFirstFileExW(L(dir.TrimEnd('\\') + @"\*"), 1 /*Basic*/, out var d, 0, IntPtr.Zero, 2 /*LARGE_FETCH*/);
            if (h == INVALID)
            {
                int e = Marshal.GetLastWin32Error();
                if (e == ERROR_FILE_NOT_FOUND) yield break;
                throw Err("폴더를 읽지 못함", dir, e);
            }
            try
            {
                while (true)
                {
                    if (d.Name != "." && d.Name != "..") yield return d; if (FindNextFileW(h, out d)) continue;
                    int e = Marshal.GetLastWin32Error(); if (e != 18 /*NO_MORE_FILES*/) throw Err("폴더를 끝까지 읽지 못함", dir, e); break;   // 디스크가 뽑힘 등: 반만 읽은 목록을 다 읽은 것으로 여기지 않음
                }
            }
            finally { FindClose(h); }
        }

        /// <summary>다른 곳을 가리키는 것(정션 · 심볼릭 링크). OneDrive 처럼 표시만 붙은 진짜 폴더는 아님</summary>
        public static bool IsLink(in WIN32_FIND_DATA d) => (d.Attr & A_REPARSE) != 0 && (d.Reserved0 & 0x20000000) != 0;
        public static bool IsLink(string path) { uint a = GetFileAttributesW(L(path)); if (a == INVALID_ATTR || (a & A_REPARSE) == 0) return false; var h = FindFirstFileExW(L(path.TrimEnd('\\')), 1, out var d, 0, IntPtr.Zero, 0); if (h == INVALID) return true; FindClose(h); return IsLink(d); }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandleW(SafeFileHandle h, System.Text.StringBuilder b, int n, int f); [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out BHFI i); [StructLayout(LayoutKind.Sequential, Pack = 4)] struct BHFI { public uint Attr; public long C, A, W; public uint Serial, SH, SL, Links, IH, IL; }
        static SafeFileHandle Peek(string p) => CreateFileW(L(p), 0, SHARE_READ | SHARE_WRITE | SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, FLAG_BACKUP, IntPtr.Zero);
        /// <summary>정션 · 링크 · subst 를 풀어낸 진짜 경로 (알 수 없으면 그대로)</summary>
        public static string Real(string p) { using (var h = Peek(p)) { if (h.IsInvalid) return p; var b = new System.Text.StringBuilder(32768); int n = GetFinalPathNameByHandleW(h, b, b.Capacity, 0); if (n <= 0 || n >= b.Capacity) return p; var s = b.ToString(); return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s; } }
        /// <summary>두 경로가 디스크의 같은 파일인지 (정션을 지나거나 하드 링크)</summary>
        /// <summary>디스크에서의 파일 번호 (모르면 null)</summary>
        public static string Id(string p) { using (var h = Peek(p)) return !h.IsInvalid && GetFileInformationByHandle(h, out var i) && (i.IH | i.IL) != 0 ? i.Serial + ":" + i.IH + ":" + i.IL : null; }
        public static bool SameId(string a, string b) { using (var x = Peek(a)) using (var y = Peek(b)) return !x.IsInvalid && !y.IsInvalid && GetFileInformationByHandle(x, out var i) && GetFileInformationByHandle(y, out var j) && i.Serial == j.Serial && i.IH == j.IH && i.IL == j.IL && (i.IH | i.IL) != 0; }

        // ── 메모리 (무버퍼 입출력은 섹터 단위로 맞춘 주소가 필요 → VirtualAlloc 은 64KB 단위) ──
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint prot);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool VirtualFree(IntPtr a, UIntPtr size, uint type);
        public static IntPtr Alloc(int bytes) { var p = VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)bytes, 0x3000, 0x04); if (p == IntPtr.Zero) throw new OutOfMemoryException(); return p; }
        public static void Free(IntPtr p) { if (p != IntPtr.Zero) VirtualFree(p, UIntPtr.Zero, 0x8000); }

        // ── 볼륨 · 디스크 ──
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumePathNameW(string p, StringBuilder root, int len);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeNameForVolumeMountPointW(string mp, StringBuilder name, int len);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetDriveTypeW(string root);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceExW(string p, out long freeToCaller, out long total, out long free);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, void* inb, int inLen, void* outb, int outLen, out int ret, IntPtr ov);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeInformationW(string root, StringBuilder name, int nlen, out uint serial, out uint maxComp, out uint flags, StringBuilder fs, int fslen);

        public static string VolumeRoot(string path)
        {
            var sb = new StringBuilder(1024);
            try { if (GetVolumePathNameW(path, sb, sb.Capacity)) return sb.ToString(); } catch { }
            return Path.GetPathRoot(path);
        }
        public static long FreeSpace(string path) { try { return GetDiskFreeSpaceExW(VolumeRoot(path), out long f, out _, out _) ? f : -1; } catch { return -1; } }
        public static string FileSystem(string root)
        {
            var fs = new StringBuilder(64); var nm = new StringBuilder(260);
            try { return GetVolumeInformationW(root, nm, nm.Capacity, out _, out _, out _, fs, fs.Capacity) ? fs.ToString() : ""; } catch { return ""; }
        }

        public enum Kind { Unknown, Ssd, Hdd, Network, Removable }
        public sealed class VolInfo
        {
            public string Root, Id, FS; public Kind Kind; public int[] Disks = new int[0];
            public override string ToString() => Root + " " + Kind + " disk:" + string.Join(",", Disks) + " " + FS;
        }
        static readonly Dictionary<string, VolInfo> _vols = new Dictionary<string, VolInfo>(StringComparer.OrdinalIgnoreCase);

        [StructLayout(LayoutKind.Sequential)] struct STORAGE_PROPERTY_QUERY { public int PropertyId, QueryType; public int Extra; }
        [StructLayout(LayoutKind.Sequential)] struct DEVICE_SEEK_PENALTY_DESCRIPTOR { public uint Version, Size; public byte IncursSeekPenalty; }

        /// <summary>경로가 놓인 볼륨: 종류(SSD · HDD · 네트워크 · 이동식) · 물리 디스크 번호</summary>
        public static VolInfo Volume(string path)
        {
            string root = VolumeRoot(path) ?? path;
            lock (_vols) if (_vols.TryGetValue(root, out var c)) return c;
            var v = new VolInfo { Root = root, Id = root, FS = FileSystem(root) };
            try
            {
                if (root.StartsWith(@"\\") && !root.StartsWith(@"\\?\")) v.Kind = Kind.Network;
                else
                {
                    uint dt = GetDriveTypeW(root);
                    if (dt == 4) v.Kind = Kind.Network;
                    else
                    {
                        if (dt == 2) v.Kind = Kind.Removable;
                        var sb = new StringBuilder(260);
                        if (GetVolumeNameForVolumeMountPointW(root, sb, sb.Capacity)) v.Id = sb.ToString();
                        string dev = v.Id.StartsWith(@"\\?\Volume") ? @"\\.\" + v.Id.Substring(4).TrimEnd('\\') : @"\\.\" + root.TrimEnd('\\');
                        using (var h = CreateFileW(dev, 0, SHARE_READ | SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                        {
                            if (!h.IsInvalid)
                            {
                                // 물리 디스크 번호 (IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS)
                                var ob = stackalloc byte[8 + 24 * 8];
                                if (DeviceIoControl(h, 0x00560000, null, 0, ob, 8 + 24 * 8, out _, IntPtr.Zero))
                                {
                                    int n = *(int*)ob; var ds = new List<int>();
                                    for (int i = 0; i < n && i < 8; i++) ds.Add(*(int*)(ob + 8 + i * 24));
                                    v.Disks = ds.ToArray();
                                }
                                if (v.Kind != Kind.Removable)
                                {
                                    // 탐색 지연(seek penalty) 있음 = HDD (IOCTL_STORAGE_QUERY_PROPERTY · StorageDeviceSeekPenaltyProperty)
                                    var q = new STORAGE_PROPERTY_QUERY { PropertyId = 7, QueryType = 0 };
                                    var d = new DEVICE_SEEK_PENALTY_DESCRIPTOR();
                                    if (DeviceIoControl(h, 0x002D1400, &q, sizeof(STORAGE_PROPERTY_QUERY), &d, sizeof(DEVICE_SEEK_PENALTY_DESCRIPTOR), out int r, IntPtr.Zero) && r >= 9)
                                        v.Kind = d.IncursSeekPenalty != 0 ? Kind.Hdd : Kind.Ssd;
                                }
                            }
                        }
                        if (v.Kind == Kind.Unknown && v.Disks.Length > 0)
                        {
                            // 볼륨으로 물어서 안 되면 물리 디스크로
                            using (var h = CreateFileW(@"\\.\PhysicalDrive" + v.Disks[0], 0, SHARE_READ | SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                                if (!h.IsInvalid)
                                {
                                    var q = new STORAGE_PROPERTY_QUERY { PropertyId = 7, QueryType = 0 };
                                    var d = new DEVICE_SEEK_PENALTY_DESCRIPTOR();
                                    if (DeviceIoControl(h, 0x002D1400, &q, sizeof(STORAGE_PROPERTY_QUERY), &d, sizeof(DEVICE_SEEK_PENALTY_DESCRIPTOR), out int r, IntPtr.Zero) && r >= 9)
                                        v.Kind = d.IncursSeekPenalty != 0 ? Kind.Hdd : Kind.Ssd;
                                }
                        }
                    }
                }
            }
            catch { }
            lock (_vols) _vols[root] = v;
            return v;
        }

        public static bool SameVolume(string a, string b)
        {
            try { return string.Equals(Volume(a).Id, Volume(b).Id, StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        // ── 끄기 · 절전 ──
        [DllImport("powrprof.dll", SetLastError = true)] public static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);
        public const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 1;
    }
}

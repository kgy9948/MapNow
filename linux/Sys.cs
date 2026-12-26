// 복사 엔진이 쓰는 리눅스 호출: 열기 · 읽기 · 쓰기 · 복제(reflink) · 확장 속성 · 디스크까지 쓰기
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;

namespace MapNow
{
    static unsafe class Sys
    {
        const string C = "libc";
        [DllImport(C, SetLastError = true)] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string p, int fl, uint mode);
        [DllImport(C, SetLastError = true)] public static extern int close(int fd);
        [DllImport(C, SetLastError = true)] static extern nint read(int fd, byte* b, nint n);
        [DllImport(C, SetLastError = true)] static extern nint write(int fd, byte* b, nint n);
        [DllImport(C, SetLastError = true)] public static extern long lseek(int fd, long off, int wh);
        [DllImport(C, SetLastError = true)] static extern int ftruncate(int fd, long n);
        [DllImport(C, SetLastError = true)] static extern int fallocate(int fd, int mode, long off, long n);
        [DllImport(C, SetLastError = true)] static extern int posix_fadvise(int fd, long off, long n, int adv);
        [DllImport(C, SetLastError = true)] static extern int sync_file_range(int fd, long off, long n, uint fl);
        [DllImport(C, SetLastError = true)] static extern int fdatasync(int fd);
        [DllImport(C, SetLastError = true)] static extern int syncfs(int fd);
        [DllImport(C, SetLastError = true)] static extern int ioctl(int fd, nuint req, nint arg);
        [DllImport(C, SetLastError = true)] static extern int fchmod(int fd, uint mode);
        [DllImport(C, SetLastError = true)] static extern int chmod([MarshalAs(UnmanagedType.LPUTF8Str)] string p, uint mode);
        [DllImport(C, SetLastError = true)] static extern int fchown(int fd, uint u, uint g);
        [DllImport(C, SetLastError = true)] static extern int lchown([MarshalAs(UnmanagedType.LPUTF8Str)] string p, uint u, uint g);
        [DllImport(C, SetLastError = true)] static extern int utimensat(int dir, [MarshalAs(UnmanagedType.LPUTF8Str)] string p, long* ts, int fl);
        [DllImport(C, SetLastError = true)] static extern int mkdir([MarshalAs(UnmanagedType.LPUTF8Str)] string p, uint mode);
        [DllImport(C, SetLastError = true)] static extern int rmdir([MarshalAs(UnmanagedType.LPUTF8Str)] string p);
        [DllImport(C, SetLastError = true)] static extern int unlink([MarshalAs(UnmanagedType.LPUTF8Str)] string p);
        [DllImport(C, SetLastError = true)] static extern int symlink([MarshalAs(UnmanagedType.LPUTF8Str)] string to, [MarshalAs(UnmanagedType.LPUTF8Str)] string at);
        [DllImport(C, SetLastError = true)] static extern int link([MarshalAs(UnmanagedType.LPUTF8Str)] string from, [MarshalAs(UnmanagedType.LPUTF8Str)] string to);
        [DllImport(C, SetLastError = true)] static extern nint readlink([MarshalAs(UnmanagedType.LPUTF8Str)] string p, byte* b, nint n);
        [DllImport(C, SetLastError = true)] static extern int mkfifo([MarshalAs(UnmanagedType.LPUTF8Str)] string p, uint mode);
        [DllImport(C, SetLastError = true)] static extern nint llistxattr([MarshalAs(UnmanagedType.LPUTF8Str)] string p, byte* b, nint n);
        [DllImport(C, SetLastError = true)] static extern nint lgetxattr([MarshalAs(UnmanagedType.LPUTF8Str)] string p, byte* name, byte* b, nint n);
        [DllImport(C, SetLastError = true)] static extern int lsetxattr([MarshalAs(UnmanagedType.LPUTF8Str)] string p, byte* name, byte* b, nint n, int fl);
        [DllImport(C)] static extern uint geteuid();
        public static readonly uint Uid = Ask(); static uint Ask() { try { return geteuid(); } catch (Exception) { return 0; } }
        public static bool Root => Uid == 0;
        static int No => Marshal.GetLastPInvokeError();
        static readonly bool Arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64; static readonly int NoFollow = Arm ? 0x8000 : 0x20000, DirFl = Arm ? 0x4000 : 0x10000;

        /// <summary>오류: 무엇을 하다가 (까닭). HResult 에 errno 를 담음</summary>
        public static Exception Err(string what, int e = 0) { if (e == 0) e = No; return new IOException((what == null ? "" : I18n.T(what) + " (") + Why(e) + (what == null ? "" : ")"), e); }
        public static string Why(int e) => I18n.T(e switch { 1 or 13 => "권한이 없습니다", 2 => "찾을 수 없음", 16 or 26 => "다른 프로그램이 쓰고 있습니다", 17 => "같은 이름이 이미 있습니다", 20 => "폴더가 아닙니다", 39 => "폴더가 비어 있지 않습니다", _ => Nix.Say(new IOException(Marshal.GetPInvokeErrorMessage(e), e)) });
        public static int Code(Exception e) => e is IOException ? e.HResult & 0xFFFF : e is UnauthorizedAccessException ? 13 : 0;

        public static int OpenRead(string p) { int f = open(p, 0x80000 | NoFollow | 0x800, 0); if (f < 0) throw Err("원본을 열지 못함"); posix_fadvise(f, 0, 0, 2); return f; }
        /// <summary>새 파일만 만듦 (있으면 오류 17). 다 쓸 때까지 나만 읽을 수 있게</summary>
        public static int Create(string p) { int f = open(p, 0x80000 | 0x40 | 0x80 | 2, 0x180); if (f < 0) { int e = No; throw e == 22 && BadName(p) ? new IOException(I18n.T("이 디스크에는 이 이름을 쓸 수 없습니다 (\\ : * ? \" < > | 또는 끝의 점 · 빈칸)"), 22) : Err("대상을 만들지 못함", e); } return f; }
        static bool BadName(string p) { string n = Path.GetFileName(p); return n.IndexOfAny(new[] { '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0; }
        public static int Read(int f, byte* b, int n) { while (true) { nint r = read(f, b, n); if (r >= 0) return (int)r; if (No != 4) throw Err("읽기 실패"); } }
        /// <summary>n 이 찰 때까지 (끝이면 덜)</summary>
        public static int Fill(int f, byte* b, int n) { int k = 0; while (k < n) { int r = Read(f, b + k, n - k); if (r == 0) break; k += r; } return k; }
        public static void Write(int f, byte* b, int n) { while (n > 0) { nint r = write(f, b, n); if (r < 0) { if (No == 4) continue; throw Err("쓰기 실패"); } b += r; n -= (int)r; } }
        public static void Truncate(int f, long n) { if (ftruncate(f, n) != 0) throw Err("파일 크기 맞추기 실패"); }
        public static void Reserve(int f, long n) { if (fallocate(f, 0, 0, n) != 0 && No is 28 or 122) throw Err("쓰기 실패"); }
        public static bool Clone(int to, int from) { try { return ioctl(to, 0x40049409, from) == 0; } catch (EntryPointNotFoundException) { return false; } }
        /// <summary>여기까지 디스크에 실제로 적음 (USB: 진행률이 거짓이 되지 않게)</summary>
        public static void Push(int f, long off, long n) => sync_file_range(f, off, n, 7);
        /// <summary>디스크에 다 적고 캐시에서 내림 → 다음에 읽으면 디스크에서 읽음</summary>
        public static void Settle(int f) { if (fdatasync(f) != 0) throw Err("쓰기 실패"); posix_fadvise(f, 0, 0, 4); }
        public static void SyncDisk(string dir) { int f = open(dir, 0x80000 | DirFl, 0); if (f < 0) return; try { if (syncfs(f) != 0) throw Err("디스크에 다 쓰지 못했습니다"); } finally { close(f); } }

        public static bool Mkdir(string p, uint mode) { if (mkdir(p, mode) == 0) return true; int e = No; if (e == 17) return false; throw Err("폴더를 만들지 못함", e); }
        public static void Rmdir(string p) { if (rmdir(p) != 0) throw Err("폴더를 지우지 못함"); }
        public static bool TryRmdir(string p) => rmdir(p) == 0;
        public static void Unlink(string p) { if (unlink(p) != 0) throw Err("지우지 못함"); }
        public static bool TryUnlink(string p) => unlink(p) == 0;
        /// <summary>링크가 적힌 그대로 (상대 경로면 상대 경로로)</summary>
        public static string LinkText(string p) { byte* b = stackalloc byte[4097]; nint n = readlink(p, b, 4096); if (n < 0) throw Err("원본을 열지 못함"); return Encoding.UTF8.GetString(b, (int)n); }
        public static void Symlink(string at, string to) { if (symlink(to, at) != 0) { int e = No; throw e is 1 or 95 or 38 ? new IOException(I18n.T("이 디스크에는 링크를 만들 수 없습니다"), e) : Err("링크를 만들지 못함", e); } }
        public static void HardLink(string from, string to) { if (link(from, to) != 0) { int e = No; throw e == 18 ? new IOException(I18n.T("하드 링크는 같은 디스크 안에서만 만들 수 있습니다"), e) : e is 1 or 95 ? new IOException(I18n.T("이 디스크에는 링크를 만들 수 없습니다"), e) : Err("링크를 만들지 못함", e); } }
        public static void Fifo(string p, uint mode) { if (mkfifo(p, mode) != 0) throw Err("대상을 만들지 못함"); }
        public static bool Chmod(int f, uint mode) => fchmod(f, mode & 0xFFF) == 0; public static void Chmod(string p, uint mode) { if (chmod(p, mode & 0xFFF) != 0) throw Err("권한을 바꾸지 못함"); } public static bool TryChmod(string p, uint mode) => chmod(p, mode & 0xFFF) == 0;
        public static bool Chown(int f, uint u, uint g) => fchown(f, u, g) == 0; public static void Lchown(string p, uint u, uint g) { if (lchown(p, u, g) != 0) throw Err("주인을 바꾸지 못함"); } public static bool TryLchown(string p, uint u, uint g) => lchown(p, u, g) == 0;
        /// <summary>읽은 때 · 고친 때 (나노초까지, 링크면 링크 자신의)</summary>
        public static bool Times(string p, long a, long m) { long* t = stackalloc long[4] { Div(a), a - Div(a) * 1000000000, Div(m), m - Div(m) * 1000000000 }; return utimensat(-100, p, t, 0x100) == 0; } static long Div(long n) => n >= 0 ? n / 1000000000 : (n - 999999999) / 1000000000;

        /// <summary>확장 속성(태그 · 내려받은 곳 · ACL)을 옮김. 못 옮긴 것이 있으면 false. acl = 권한에 관한 것도</summary>
        public static bool Xattrs(string from, string to, bool acl)
        {
            nint n = llistxattr(from, null, 0); if (n <= 0) return true; var names = new byte[n + 64]; bool ok = true; fixed (byte* np = names)
            {
                n = llistxattr(from, np, names.Length); for (nint i = 0; i < n;) { byte* k = np + i; int l = 0; while (k[l] != 0) l++; i += l + 1; string s = Encoding.UTF8.GetString(k, l); if (!(s.StartsWith("user.") || acl && s.StartsWith("system.posix_acl_") || Root && s == "security.capability")) continue; nint z = lgetxattr(from, k, null, 0); if (z < 0) { ok = false; continue; } var v = new byte[z + 1]; fixed (byte* vp = v) { z = lgetxattr(from, k, vp, z); if (z < 0 || lsetxattr(to, k, vp, z, 0) != 0) ok = false; } }
            }
            return ok;
        }

        /// <summary>폴더 하나의 이름들. 다 읽지 못하면 예외 (읽다 만 목록을 '전부' 로 보지 않게)</summary>
        public static List<string> Names(string dir)
        {
            var l = new List<string>(); foreach (var n in new System.IO.Enumeration.FileSystemEnumerable<string>(dir, (ref System.IO.Enumeration.FileSystemEntry e) => e.FileName.ToString(), new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, ReturnSpecialDirectories = false })) l.Add(n); return l;
        }
    }
}

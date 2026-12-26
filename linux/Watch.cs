// 바뀐 폴더를 커널이 알려 줌 (inotify). 폴더마다 하나씩 걸어야 해서 수가 정해져 있음 → 넘으면 나머지는 폴더의 고친 때로 확인
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace MapNow.Find
{
    public sealed unsafe class Watch : IDisposable
    {
        [DllImport("libc", SetLastError = true)] static extern int inotify_init1(int fl); [DllImport("libc", SetLastError = true)] static extern int inotify_add_watch(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string p, uint mask); [DllImport("libc")] static extern int inotify_rm_watch(int fd, int wd);
        [DllImport("libc", SetLastError = true)] static extern nint read(int fd, byte* b, nint n); [DllImport("libc")] static extern int close(int fd); [StructLayout(LayoutKind.Sequential)] struct Pfd { public int fd; public short ev, re; } [DllImport("libc", SetLastError = true)] static extern int poll(Pfd* f, nuint n, int ms); [DllImport("libc")] static extern int pipe(int* f); [DllImport("libc")] static extern nint write(int fd, byte* b, nint n);
        [DllImport("libc", SetLastError = true)] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string p, int fl);
        const uint Attr = 4, Wrote = 8, From = 0x40, To = 0x80, Made = 0x100, Gone = 0x200, SelfGone = 0x400, Unmount = 0x2000, Over = 0x4000, Ignored = 0x8000, OnlyDir = 0x1000000, NoFollow = 0x2000000;
        readonly int _fd; readonly int[] _p = new int[2]; readonly Dictionary<int, int> _dir = new(), _wd = new(); readonly object _k = new(); volatile bool _stop; public bool Ok => _fd >= 0; public int Count { get { lock (_k) return _dir.Count; } } public int Max { get; } public bool Full { get; private set; }
        /// <summary>바뀐 것: 폴더 항목, 이름 (null 이면 폴더 전체). mounts = 연결된 디스크가 바뀜 · lost = 놓친 것이 있어 모두 다시</summary>
        public event Action<int, string> Hit; public event Action Mounts, Lost, Idle;
        public Watch()
        {
            try { _fd = inotify_init1(0x80800); } catch (EntryPointNotFoundException) { _fd = -1; } catch (DllNotFoundException) { _fd = -1; } if (_fd < 0) return; int m = 8192; try { m = int.Parse(File.ReadAllText("/proc/sys/fs/inotify/max_user_watches").Trim()); } catch (Exception) { } if (int.TryParse(Environment.GetEnvironmentVariable("SWIFT_MAX_WATCH"), out var t)) m = t * 2; Max = Math.Min(m / 2, 150_000);   // 절반은 다른 프로그램의 몫
            fixed (int* q = _p) if (pipe(q) != 0) _p[0] = -1; new Thread(Loop) { IsBackground = true, Name = "inotify" }.Start();
        }
        /// <summary>폴더 하나를 지켜봄. 자리가 없으면 false</summary>
        public bool Add(int e, string path)
        {
            if (_fd < 0) return false; lock (_k) { if (_wd.ContainsKey(e)) return true; if (_dir.Count >= Max) { Full = true; return false; } int w = inotify_add_watch(_fd, path, Attr | Wrote | From | To | Made | Gone | SelfGone | OnlyDir | NoFollow); if (w < 0) { if (Marshal.GetLastPInvokeError() == 28) Full = true; return false; } if (_dir.TryGetValue(w, out int old)) _wd.Remove(old); _dir[w] = e; _wd[e] = w; return true; }
        }
        public bool Has(int e) { lock (_k) return _wd.ContainsKey(e); }
        public void Drop(int e) { lock (_k) if (_wd.Remove(e, out int w) && _dir.TryGetValue(w, out int x) && x == e) { _dir.Remove(w); inotify_rm_watch(_fd, w); } }
        public void Clear() { lock (_k) { foreach (var w in _dir.Keys) inotify_rm_watch(_fd, w); _dir.Clear(); _wd.Clear(); Full = false; } }
        void Loop()
        {
            int mi = open("/proc/self/mountinfo", 0x80000); byte* b = (byte*)NativeMemory.Alloc(1 << 18); var f = stackalloc Pfd[3]; bool busy = false; while (!_stop)
            {
                f[0] = new Pfd { fd = _fd, ev = 1 }; f[1] = new Pfd { fd = mi, ev = 0xA }; f[2] = new Pfd { fd = _p[0], ev = 1 }; int r = poll(f, 3, busy ? 250 : -1); if (_stop) break; if (r < 0) { Thread.Sleep(200); continue; } if (r == 0) { busy = false; Idle?.Invoke(); continue; }
                if (mi >= 0 && (f[1].re & 0xA) != 0) { Mounts?.Invoke(); busy = true; } if ((f[0].re & 1) == 0) { if (f[1].re == 0) Thread.Sleep(50); continue; } nint n = read(_fd, b, 1 << 18); if (n <= 0) continue; busy = true;
                for (byte* p = b; p < b + n;)
                {
                    int w = *(int*)p; uint m = *(uint*)(p + 4), len = *(uint*)(p + 12); byte* nm = p + 16; int l = 0; while (l < len && nm[l] != 0) l++; string name = l == 0 ? null : Encoding.UTF8.GetString(nm, l); p += 16 + len; if ((m & Over) != 0) { Lost?.Invoke(); continue; }
                    int e; lock (_k) { if (!_dir.TryGetValue(w, out e)) continue; if ((m & Ignored) != 0) { _dir.Remove(w); _wd.Remove(e); continue; } } if ((m & (SelfGone | Unmount)) != 0) continue; if (name != null) Hit?.Invoke(e, name);
                }
            }
            NativeMemory.Free(b); if (mi >= 0) close(mi); close(_fd); close(_p[0]); close(_p[1]);
        }
        public void Dispose() { if (_fd < 0 || _stop) return; _stop = true; byte x = 1; write(_p[1], &x, 1); }
    }
}

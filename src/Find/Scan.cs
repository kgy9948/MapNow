// 권한 없이 읽기: 폴더를 훑고(파일 번호까지), 바뀐 것은 저널의 번호로 파일을 물어서. 다른 사용자가 감춘 파일은 Windows 가 막으므로 나오지 않음
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MapNow.Find
{
    public static unsafe class Scan
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int cls, byte* b, int n);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out BHFI i);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder b, int n, int fl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern SafeFileHandle OpenFileById(SafeFileHandle vol, FID* id, uint acc, uint share, IntPtr sa, uint fl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileNameW(string f, int fl, ref int n, StringBuilder b); [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFileNameW(IntPtr h, ref int n, StringBuilder b);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct BHFI { public uint Attr; public long C, A, W; public uint Serial, SH, SL, Links, IH, IL; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct FID { [FieldOffset(0)] public int Size; [FieldOffset(4)] public int Type; [FieldOffset(8)] public long Id; }

        /// <summary>폴더 하나의 목록. 열 수 없으면 null</summary>
        public static List<Index.Item> Dir(string path, bool ids)
        {
            var r = new List<Index.Item>(); if (!ids) { try { foreach (var d in Native.List(path)) r.Add(new Index.Item { Name = d.Name, Dir = (d.Attr & 0x10) != 0, Attr = d.Attr, Size = ((long)d.SizeHigh << 32) | d.SizeLow, Created = d.Created, Written = d.Written }); } catch (IOException) { return null; } return r; }
            using (var h = Native.CreateFileW(Native.L(path.EndsWith(":") ? path + "\\" : path), 1 /*LIST*/, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
            {
                if (h.IsInvalid) return null; var buf = new byte[1 << 16]; fixed (byte* b = buf)
                    for (int cls = 11; GetFileInformationByHandleEx(h, cls, b, buf.Length); cls = 10)
                        for (byte* p = b; ; p += *(uint*)p) { int n = *(int*)(p + 60) / 2; var s = new string((char*)(p + 104), 0, n); if (s != "." && s != "..") { uint a = *(uint*)(p + 56); if ((a & 0x400) != 0 && (*(uint*)(p + 64) & 0xFFFF0FFF) == 0x9000001A) a &= ~0x400u; /* 클라우드 폴더는 보통 폴더처럼 */ r.Add(new Index.Item { Name = s, Dir = (a & 0x10) != 0, Attr = a, Size = *(long*)(p + 40), Created = *(long*)(p + 8), Written = *(long*)(p + 24), Rec = (uint)(*(long*)(p + 96) & 0xFFFFFFFFFFFF) }); } if (*(uint*)p == 0) break; }
                int e = Marshal.GetLastWin32Error(); return r.Count > 0 || e == 18 || e == 2 ? r : null;
            }
        }
        /// <summary>드라이브 전체 (여러 스레드). got = 폴더 하나의 목록이 나올 때마다</summary>
        public static void Tree(string root, bool ids, int threads, Action<string, uint, List<Index.Item>> got, CancellationToken ct, Func<string, bool> skip = null)
        {
            var st = new Stack<(string p, uint rec)>(); st.Push((root, 5)); int busy = 0; Exception err = null; var ts = new Thread[Math.Max(1, threads)];
            for (int i = 0; i < ts.Length; i++) { ts[i] = new Thread(() => { try { while (true) { (string p, uint rec) d; lock (st) { while (st.Count == 0) { if (busy == 0 || err != null || ct.IsCancellationRequested) { Monitor.PulseAll(st); return; } Monitor.Wait(st, 200); } d = st.Pop(); busy++; } try { if (!ct.IsCancellationRequested) { var l = Dir(d.p, ids); if (l != null) { got(d.p, d.rec, l); lock (st) { foreach (var x in l) if (x.Dir && (x.Attr & 0x400) == 0) { var q = d.p + "\\" + x.Name; if (skip == null || !skip(q)) st.Push((q, x.Rec)); } Monitor.PulseAll(st); } } } } finally { lock (st) { busy--; Monitor.PulseAll(st); } } } } catch (Exception ex) { err = ex; lock (st) Monitor.PulseAll(st); } }) { IsBackground = true, Name = "scan", Priority = ThreadPriority.BelowNormal }; ts[i].Start(); }
            foreach (var t in ts) t.Join(); ct.ThrowIfCancellationRequested(); if (err != null) throw err;
        }

        /// <summary>파일 번호로 지금 모습. 열 수 없으면 null (없어졌거나 권한이 없음)</summary>
        public static FileRec ById(SafeFileHandle vol, UsnEv ev)
        {
            var f = new FID { Size = 24, Type = 0, Id = (long)ev.File }; using (var h = OpenFileById(vol, &f, 0x80, 7, IntPtr.Zero, 0x02200000))
            {
                if (h.IsInvalid || !GetFileInformationByHandle(h, out var i)) return null; var p = Final(h); if (p == null) return null; var r = new FileRec { Rec = ev.Rec, Dir = (i.Attr & 0x10) != 0, Attr = i.Attr, Size = ((long)i.SH << 32) | i.SL, Created = i.C, Written = i.W };
                if (i.Links > 1 && !r.Dir) foreach (var l in Links(p)) { uint pr = RecOf(System.IO.Path.GetDirectoryName(l)); if (pr != 0) r.Names.Add((pr, l.Substring(l.LastIndexOf('\\') + 1))); }
                if (r.Names.Count == 0) { uint pr = ev.ParentRec; r.Names.Add((pr, p.Substring(p.LastIndexOf('\\') + 1))); } return r;
            }
        }
        static string Final(SafeFileHandle h) { var b = new StringBuilder(1024); int n = GetFinalPathNameByHandleW(h, b, b.Capacity, 0); if (n > b.Capacity) { b = new StringBuilder(n + 1); n = GetFinalPathNameByHandleW(h, b, b.Capacity, 0); } return n <= 0 ? null : b.ToString().Replace(@"\\?\", "").TrimEnd('\\'); }
        static List<string> Links(string p) { var r = new List<string>(); int n = 4096; var b = new StringBuilder(n); var h = FindFirstFileNameW(Native.L(p), 0, ref n, b); if (h == Native.INVALID) return r; try { do { r.Add(p.Substring(0, 2) + b); n = 4096; b.Clear(); } while (r.Count < 1024 && FindNextFileNameW(h, ref n, b)); } finally { Native.FindClose(h); } return r; }
        static uint RecOf(string dir) { using (var h = Native.CreateFileW(Native.L(dir), 0x80, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) return !h.IsInvalid && GetFileInformationByHandle(h, out var i) ? i.IL : 0; }
    }
}

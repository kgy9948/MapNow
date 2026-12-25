// pdf · doc · xls · ppt 안의 글: Windows 검색이 쓰는 글 거르개(IFilter)에 부탁. 거르개는 다른 회사의 코드라 따로 된 스레드에서, 시간을 정해 두고 부름
//   · 거르개가 없는 형식(한글이 깔리지 않은 PC 의 hwp 등)은 그냥 '글 없음'
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using NowKit;

namespace MapNow.Find
{
    public static class FilterText
    {
        public static readonly string[] Exts = { "pdf", "doc", "dot", "xls", "xlt", "ppt", "pps", "hwp", "msg", "one", "vsd", "xps", "oxps" };
        [ComImport, Guid("89BCB740-6119-101A-BCB7-00DD010655AF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFilter { [PreserveSig] int Init(int flags, int n, IntPtr attrs, out int got); [PreserveSig] int GetChunk(out STAT s); [PreserveSig] int GetText(ref int n, IntPtr b); [PreserveSig] int GetValue(out IntPtr v); [PreserveSig] int BindRegion(IntPtr a, IntPtr b, IntPtr c); }
        [StructLayout(LayoutKind.Sequential)] struct STAT { public int id, brk, flags, locale; public Guid set; public IntPtr kind; public IntPtr prop; public int src, start, len; } [DllImport("query.dll", CharSet = CharSet.Unicode)] static extern int LoadIFilter(string p, IntPtr outer, [MarshalAs(UnmanagedType.IUnknown)] out object f);
        static readonly ConcurrentDictionary<string, int> _bad = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase); public static int Hung; internal static string Last = "";
        /// <summary>파일의 글. 거르개가 없거나 못 읽으면 null. 오래 걸리면(20초) 포기</summary>
        public static string Read(string path, int max = 32 << 20)
        {
            var ext = VItem.ExtOf(Path.GetFileName(path)); if (_bad.TryGetValue(ext, out int n) && n >= 3 || Hung > 3) return null; string r = null; int code = 0; bool done = false; var th = new Thread(() => { try { r = Pull(path, max, true, out code); if (string.IsNullOrWhiteSpace(r)) r = Pull(path, max, false, out code); } catch (Exception ex) { code = -1; Last = ex.GetType().Name + " " + ex.Message; } done = true; }) { IsBackground = true, Name = "filter" }; th.SetApartmentState(ApartmentState.STA); th.Start();
            if (!th.Join(20000)) { Interlocked.Increment(ref Hung); _bad.AddOrUpdate(ext, 1, (k, v) => v + 1); return null; } if (done && r == null && code == unchecked((int)0x80004005)) _bad.AddOrUpdate(ext, 1, (k, v) => v + 1); return r;
        }
        [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPersistStream { [PreserveSig] int GetClassID(out Guid c); [PreserveSig] int IsDirty(); [PreserveSig] int Load(IStream s); } [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IInitializeWithStream { [PreserveSig] int Initialize(IStream s, int mode); } [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHCreateStreamOnFileEx(string p, int mode, int attr, bool create, IntPtr t, out IStream s);
        /// <summary>요즘 거르개(pdf · hwp)는 파일 이름이 아니라 내용 줄기만 받음: 등록된 것을 찾아 읽기 전용 줄기를 건넴</summary>
        static IFilter ByStream(string path, ref IStream st)
        {
            string V(string k) { using (var r = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(k)) return r?.GetValue("") as string; } var ph = V(Path.GetExtension(path) + "\\PersistentHandler"); if (ph == null) { var prog = V(Path.GetExtension(path)); if (prog != null) ph = V(prog + "\\PersistentHandler"); } if (ph == null) return null; var id = V("CLSID\\" + ph + "\\PersistentAddinsRegistered\\{89BCB740-6119-101A-BCB7-00DD010655AF}"); if (id == null || !Guid.TryParse(id, out var g)) return null; var t = Type.GetTypeFromCLSID(g, false); if (t == null) return null;
            object o; try { o = Activator.CreateInstance(t); } catch (COMException) { return null; } var f = o as IFilter; if (f == null) { Marshal.FinalReleaseComObject(o); return null; } if (!(o is IInitializeWithStream) && !(o is IPersistStream) || SHCreateStreamOnFileEx(path, 0x40 /*읽기만, 다른 프로그램은 쓸 수 있게*/, 0, false, IntPtr.Zero, out st) != 0) { Marshal.FinalReleaseComObject(o); return null; } int hr = o is IInitializeWithStream iw ? iw.Initialize(st, 0) : ((IPersistStream)o).Load(st); if (hr >= 0) return f; Marshal.FinalReleaseComObject(o); Marshal.FinalReleaseComObject(st); st = null; return null;
        }
        static string Pull(string path, int max, bool stream, out int code)
        {
            IStream st = null; code = 0; var f = stream ? ByStream(path, ref st) : null; if (f == null) { if (stream) return null; code = LoadIFilter(path, IntPtr.Zero, out var o); if (code != 0 || o == null) return null; f = o as IFilter; if (f == null) { Marshal.FinalReleaseComObject(o); return null; } } var mem = Marshal.AllocHGlobal(8193 * 2);
            try
            {
                code = f.Init(1 | 2 | 4 | 8, 0, IntPtr.Zero, out _); Last = "init " + code.ToString("X"); if (code < 0) return null; var b = new StringBuilder(); var buf = new char[8192]; int fail = 0; while (b.Length < max) { int hr = f.GetChunk(out var s); Last += " c" + hr.ToString("X") + "/" + s.flags; if (hr == unchecked((int)0x80041700)) break; if (hr < 0) { if (++fail > 50) break; continue; } if ((s.flags & 1) == 0) continue; if (b.Length > 0 && s.brk != 0) b.Append(s.brk == 1 ? ' ' : '\n'); while (b.Length < max) { int n = buf.Length; hr = f.GetText(ref n, mem); if (hr < 0) break; n = Math.Min(n, buf.Length); if (n > 0) { Marshal.Copy(mem, buf, 0, n); while (n > 0 && buf[n - 1] == 0) n--; b.Append(buf, 0, n); } if (hr == 0x41709) break; } } return b.ToString();
            }
            finally { Marshal.FreeHGlobal(mem); Marshal.FinalReleaseComObject(f); if (st != null) Marshal.FinalReleaseComObject(st); }
        }
    }
}

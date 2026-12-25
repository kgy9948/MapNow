// Windows 미리보기 처리기(PDF · 오피스 · 한글 …)를 따로 된 프로세스에서 보여 줌: 처리기가 멈추거나 죽어도 앱은 그대로 (5초 대답이 없으면 그 프로세스만 끔)
//   앱 쪽 LivePreview ↔ (표준 입출력 한 줄씩) ↔ 돕는 쪽 PreviewHost (SwiftHaul.exe --preview-host <창 번호>)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public sealed class LivePreview : Panel
    {
        const string Iid = "{8895b1c6-b41f-4c1c-a562-0d564250836f}"; static readonly Dictionary<string, string> _known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); static readonly Dictionary<string, int> _bad = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>이 확장자를 맡은 처리기 (없으면 null)</summary>
        public static string Handler(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return null; if (App.Test.Length > 0) return ext == "swifttest" ? Guid.Empty.ToString("B") : null; lock (_known) if (_known.TryGetValue(ext, out var k)) return k; string r = null; try
            {
                string V(string p) { using (var x = Registry.ClassesRoot.OpenSubKey(p)) return x?.GetValue("") as string; } string tail = @"\shellex\" + Iid, prog = V("." + ext); r = V("." + ext + tail) ?? (prog != null ? V(prog + tail) : null) ?? V(@"SystemFileAssociations\." + ext + tail); using (var x = Registry.ClassesRoot.OpenSubKey("." + ext)) if (r == null && x?.GetValue("PerceivedType") is string pt) r = V(@"SystemFileAssociations\" + pt + tail); if (r != null && !Guid.TryParse(r, out _)) r = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
            lock (_known) return _known[ext] = r;
        }
        public static bool Broken(string ext) { lock (_bad) return _bad.TryGetValue(ext, out int n) && n >= 2; }
        /// <summary>인터넷에서 받은 파일 (Windows 도 이런 파일은 미리 보지 않음)</summary>
        public static bool FromWeb(string p) { try { using (var h = Native.CreateFileW(Native.L(p) + ":Zone.Identifier", Native.GENERIC_READ, 7, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero)) { if (h.IsInvalid) return false; using (var s = new StreamReader(new FileStream(h, FileAccess.Read), Encoding.Default)) { var t = s.ReadToEnd(); int i = t.IndexOf("ZoneId=", StringComparison.OrdinalIgnoreCase); return i >= 0 && i + 7 < t.Length && t[i + 7] >= '3' && t[i + 7] <= '4'; } } } catch (IOException) { return false; } }

        Process _p; readonly object _l = new object(); System.Threading.Timer _dog; long _heard; string _ext = "", _wait; readonly SynchronizationContext _ui; public int Pid { get { try { return _p?.Id ?? 0; } catch (InvalidOperationException) { return 0; } } } public static int Patience = 5000;
        /// <summary>보여 줌 · 못 함(까닭)</summary>
        public event Action Shown_; public event Action<string> Failed;
        public LivePreview() { _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext(); BackColor = T.Cur.Surface; Resize += (s, e) => Say("size", ""); Disposed += (s, e) => Stop(); }
        protected override void OnHandleDestroyed(EventArgs e) { Stop(); base.OnHandleDestroyed(e); }
        static string One(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));
        void Say(string op, string arg) { lock (_l) { if (_p == null) return; try { _p.StandardInput.WriteLine(op + " " + Math.Max(1, ClientSize.Width) + " " + Math.Max(1, ClientSize.Height) + " " + One(arg)); _p.StandardInput.Flush(); } catch (Exception ex) when (ex is IOException || ex is InvalidOperationException) { } } }
        public void Show_(string path)
        {
            _ext = VItem.ExtOf(Path.GetFileName(path)); _wait = path; var h = Handle; lock (_l) if (_p == null)
                {
                    var pi = new ProcessStartInfo(Kit.ExePath, "--preview-host " + h.ToInt64()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = Environment.SystemDirectory }; var p = Process.Start(pi); _p = p; _heard = Environment.TickCount; var rd = new Thread(() => { string s; try { while ((s = p.StandardOutput.ReadLine()) != null) Heard(p, s); } catch (IOException) { } catch (InvalidOperationException) { } Gone(p, I18n.T("미리보기가 꺼졌습니다. 이 파일을 맡은 프로그램의 문제입니다.")); }) { IsBackground = true, Name = "preview" }; rd.Start(); _dog = new System.Threading.Timer(_ => { long quiet = unchecked(Environment.TickCount - (int)Interlocked.Read(ref _heard)); if (quiet > Patience) Gone(p, I18n.T("미리보기가 대답하지 않아 껐습니다. 이 파일을 맡은 프로그램의 문제입니다.")); else Say("ping", ""); }, null, 1000, 1000);
                }
            Say("show", path + "\n" + Handler(_ext));
        }
        void Heard(Process p, string s) { Interlocked.Exchange(ref _heard, Environment.TickCount); if (s == "pong" || s == "ready") return; int i = s.IndexOf(' '); string op = i < 0 ? s : s.Substring(0, i), arg = ""; try { if (i > 0) arg = Encoding.UTF8.GetString(Convert.FromBase64String(s.Substring(i + 1))); } catch (FormatException) { } _ui.Post(_ => { if (IsDisposed || p != _p || arg.Split('\n')[0] != _wait) return; if (op == "shown") Shown_?.Invoke(); else if (op == "fail") Failed?.Invoke(arg.Substring(arg.IndexOf('\n') + 1)); }, null); }
        /// <summary>돕는 프로세스가 없어졌거나 멈춤: 그것만 끄고 알림</summary>
        void Gone(Process p, string why) { lock (_l) { if (_p != p) return; _p = null; _dog?.Dispose(); _dog = null; } try { if (!p.HasExited) p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { } p.Dispose(); lock (_bad) { _bad.TryGetValue(_ext, out int n); _bad[_ext] = n + 1; } _ui.Post(_ => { if (!IsDisposed) Failed?.Invoke(why); }, null); }
        /// <summary>안 보일 때: 파일을 놓고 프로세스도 끔</summary>
        public void Stop() { Process p; lock (_l) { p = _p; _p = null; _dog?.Dispose(); _dog = null; } if (p == null) return; try { p.StandardInput.Close(); } catch (Exception ex) when (ex is IOException || ex is InvalidOperationException) { } ThreadPool.QueueUserWorkItem(_ => { try { if (!p.WaitForExit(2000)) p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { } p.Dispose(); }); }
    }

    /// <summary>돕는 프로세스</summary>
    public sealed class PreviewHost : Control
    {
        [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPreviewHandler { [PreserveSig] int SetWindow(IntPtr h, ref RECT r); [PreserveSig] int SetRect(ref RECT r); [PreserveSig] int DoPreview(); [PreserveSig] int Unload(); [PreserveSig] int SetFocus(); [PreserveSig] int QueryFocus(out IntPtr h); [PreserveSig] int TranslateAccelerator(IntPtr m); }
        [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IInitStream { [PreserveSig] int Initialize(IStream s, int mode); } [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IInitFile { [PreserveSig] int Initialize([MarshalAs(UnmanagedType.LPWStr)] string p, int mode); } [ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IInitItem { [PreserveSig] int Initialize([MarshalAs(UnmanagedType.IUnknown)] object item, int mode); }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; } [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid c, IntPtr o, int ctx, ref Guid i, [MarshalAs(UnmanagedType.IUnknown)] out object r); [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHCreateStreamOnFileEx(string p, int mode, int attr, bool create, IntPtr t, out IStream s); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object o); [DllImport("kernel32.dll")] static extern int SetErrorMode(int m); [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        readonly IntPtr _parent; readonly TextWriter _out; IPreviewHandler _h; IStream _st; string _fake; PreviewHost(IntPtr parent, TextWriter o) { _parent = parent; _out = o; TabStop = false; }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.Style = 0x40000000 | 0x10000000 | 0x02000000; c.ExStyle = 0x08000000; c.Parent = _parent; return c; } }
        protected override void OnPaint(PaintEventArgs e) { if (_fake != null) TextRenderer.DrawText(e.Graphics, _fake, SystemFonts.MessageBoxFont, ClientRectangle, Color.Black, Color.White, TextFormatFlags.WordBreak); }
        void Tell(string op, string arg = null) { lock (_out) { _out.WriteLine(arg == null ? op : op + " " + Convert.ToBase64String(Encoding.UTF8.GetBytes(arg))); _out.Flush(); } }
        void Drop() { _fake = null; if (_h != null) { try { _h.Unload(); } catch (COMException) { } Marshal.FinalReleaseComObject(_h); _h = null; } if (_st != null) { Marshal.FinalReleaseComObject(_st); _st = null; } }
        void Do(string op, int w, int h, string arg)
        {
            if (op == "ping") { Tell("pong"); return; } if (op == "size") { SetBounds(0, 0, w, h); if (_h != null) { var r = new RECT { R = w, B = h }; _h.SetRect(ref r); } return; } if (op != "show") return; var a = arg.Split('\n'); string p = a[0]; try { Drop(); SetBounds(0, 0, w, h); Load(p, a.Length > 1 ? a[1] : "", w, h); Tell("shown", p); } catch (Exception ex) { try { Drop(); } catch (Exception) { } Tell("fail", p + "\n" + ex.Message); }
        }
        void Load(string p, string id, int w, int h)
        {
            if (App.Test.Length > 0) { var t = File.ReadAllText(p); if (t.StartsWith("hang")) Thread.Sleep(Timeout.Infinite); if (t.StartsWith("crash")) Environment.FailFast(null); if (t.StartsWith("fail")) throw new IOException("made-up failure"); _fake = t; Invalidate(); return; }   // 시험에서는 진짜 처리기를 부르지 않음
            if (!Guid.TryParse(id, out var c)) throw new IOException(I18n.T("이 파일을 미리 보는 프로그램이 없습니다.")); var iu = typeof(IPreviewHandler).GUID; if (CoCreateInstance(ref c, IntPtr.Zero, 4 /*따로 된 서버 먼저*/, ref iu, out var o) != 0) Marshal.ThrowExceptionForHR(CoCreateInstance(ref c, IntPtr.Zero, 1, ref iu, out o)); int hr = -1;
            if (o is IInitStream s && SHCreateStreamOnFileEx(p, 0x40 /*읽기만 · 남이 쓸 수 있게*/, 0, false, IntPtr.Zero, out _st) == 0) hr = s.Initialize(_st, 0); if (hr != 0 && o is IInitItem it) { var ii = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); if (SHCreateItemFromParsingName(p, IntPtr.Zero, ref ii, out var si) == 0) hr = it.Initialize(si, 0); } if (hr != 0 && o is IInitFile fi) hr = fi.Initialize(p, 0); if (hr != 0) { Marshal.FinalReleaseComObject(o); throw new IOException(I18n.T("이 파일을 미리 보지 못했습니다.") + " 0x" + hr.ToString("X")); }
            _h = (IPreviewHandler)o; var r = new RECT { R = w, B = h }; Marshal.ThrowExceptionForHR(_h.SetWindow(Handle, ref r)); Marshal.ThrowExceptionForHR(_h.SetRect(ref r)); Marshal.ThrowExceptionForHR(_h.DoPreview());
        }
        public static int Run(string[] a)
        {
            if (a.Length < 2 || !long.TryParse(a[1], out long w) || !IsWindow((IntPtr)w)) return 2; SetErrorMode(0x8003); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException); var utf = new UTF8Encoding(false); var i = new StreamReader(Console.OpenStandardInput(), utf); var o = new StreamWriter(Console.OpenStandardOutput(), utf); var c = new PreviewHost((IntPtr)w, o); var hd = c.Handle; c.Tell("ready");
            new Thread(() => { try { string s; while ((s = i.ReadLine()) != null) { var x = s.Split(' '); if (x.Length < 4) continue; string op = x[0], arg = Encoding.UTF8.GetString(Convert.FromBase64String(x[3])); int cw = int.Parse(x[1]), ch = int.Parse(x[2]); c.BeginInvoke(new Action(() => c.Do(op, cw, ch, arg))); } } catch (Exception) { } Environment.Exit(0); }) { IsBackground = true }.Start(); Application.Run(); return 0;
        }
    }
}

// "글자 맞춤" (모양 B) 의 그리기 도구: 띠 색 · 글 재기 · 화면 박자 · 띠 위에서 색이 뒤집히는 글 상자. 셈은 Align.cs
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow.Find
{
    /// <summary>찾기의 모양: A 지금까지의 것 · B 맞은 글자를 한 줄로 세움</summary>
    public static class Looks { public static bool B { get => Kit.Get("find.look", "A") == "B"; set => Kit.Set("find.look", value ? "B" : null); } public static event Action Changed; public static void Pick(bool b) { if (b == B) return; B = b; Changed?.Invoke(); } }

    static class Motion
    {
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Spi(int a, int b, out bool v, int f); [StructLayout(LayoutKind.Sequential)] struct Power { public byte Ac, Flag, Life, Saver; public int Left, Full; } [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power p);
        static readonly Stopwatch _sw = Stopwatch.StartNew(); static readonly double _slow = App.Test.Length > 0 && double.TryParse(Environment.GetEnvironmentVariable("SWIFT_TEST_SLOW"), out var k) ? k : 1; public static double Now => _sw.Elapsed.TotalSeconds / _slow;   // 시험에서는 느리게 돌려 한 장면씩 찍음
        /// <summary>움직여도 되는지: Windows 의 '애니메이션 효과' 끔 · 배터리 절약 · 원격 화면이면 바로 제자리에</summary>
        public static bool Ok { get { if (App.Test.Length > 0 && Environment.GetEnvironmentVariable("SWIFT_TEST_MOTION") is string s) return s == "1"; try { if (SystemInformation.TerminalServerSession || Spi(0x1042, 0, out bool on, 0) && !on) return false; return !GetSystemPowerStatus(out var p) || p.Saver != 1; } catch { return true; } } }
    }

    /// <summary>화면이 바뀌는 박자에 맞춰 tick 을 부름. 움직일 것이 없으면(false) 실도 사라짐</summary>
    sealed class Clock
    {
        [DllImport("dwmapi.dll")] static extern int DwmFlush(); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr a, string n, uint f, uint acc); [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int p, IntPtr f, IntPtr a, bool r); [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        readonly Control _c; readonly Func<bool> _tick; volatile int _gen; volatile bool _on; public static int Running, Frames; /// <summary>시험용: 화면마다의 시각과 걸린 시간</summary>
        public static readonly System.Collections.Generic.List<(double at, double took)> Log = App.Test.Length > 0 ? new System.Collections.Generic.List<(double, double)>() : null; public Clock(Control c, Func<bool> tick) { _c = c; _tick = tick; }
        public void Stop() { _on = false; _gen++; }
        public void Start()
        {
            if (_on || !_c.IsHandleCreated) return; _on = true; int g = ++_gen; var th = new Thread(() =>
            {
                Interlocked.Increment(ref Running); var t = CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x1F0003); var done = new AutoResetEvent(false); var sw = Stopwatch.StartNew(); double last = -100; try
                {
                    while (_gen == g && _on)
                    {
                        // 화면이 한 번 바뀌기를 기다림 (120Hz 가 넘는 화면은 한 번 거름). 알려 주지 않는 곳이면 고운 타이머로
                        double a = sw.Elapsed.TotalMilliseconds; int hr = DwmFlush(); double el = sw.Elapsed.TotalMilliseconds - a; if (hr != 0 || el < 1 && sw.Elapsed.TotalMilliseconds - last < 7.5) { double w = Math.Max(1, 15 - (sw.Elapsed.TotalMilliseconds - last)); long due = -(long)(w * 10000); if (t != IntPtr.Zero && SetWaitableTimer(t, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(t, 50); else Thread.Sleep((int)w); } if (sw.Elapsed.TotalMilliseconds - last < 7.5) continue; last = sw.Elapsed.TotalMilliseconds;
                        try { _c.BeginInvoke(new Action(() => { try { double t0 = Motion.Now; if (_gen == g && !_tick()) _on = false; Frames++; if (Log != null) lock (Log) Log.Add((t0, Motion.Now - t0)); } finally { done.Set(); } })); } catch (InvalidOperationException) { break; } done.WaitOne(1000);
                    }
                }
                finally { if (t != IntPtr.Zero) CloseHandle(t); Interlocked.Decrement(ref Running); if (_gen == g) _on = false; }
            }) { IsBackground = true, Name = "glide", Priority = ThreadPriority.AboveNormal }; th.Start();
        }
    }

    static class BandKit
    {
        public const TextFormatFlags F = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping; static readonly Size Wide = new Size(int.MaxValue, int.MaxValue);
        [ThreadStatic] static Graphics _g; static Graphics G => _g ?? (_g = Graphics.FromHwnd(IntPtr.Zero));   // Graphics 없이 재면 NoPadding 이 무시되어 넓게 나옴
        public static float W(string s, Font f) => s.Length == 0 ? 0 : TextRenderer.MeasureText(G, s, f, Wide, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        public static Func<string, float> Ruler(Font f) => s => W(s, f);
        static (int, int, int) N(Color c) => (c.R, c.G, c.B); static Color C((int r, int g, int b) c) => Color.FromArgb(c.r, c.g, c.b);
        public static (Color fill, Color ink) Colors(Theme t) { var (a, b) = Align.Colors(N(t.Surface), N(t.Text), N(t.Accent), N(t.AccentText)); return (C(a), C(b)); }
        /// <summary>글자를 가르지 않고 그림: x 는 글의 왼쪽 끝</summary>
        public static void Text(Graphics g, string s, Font f, int x, int y, int h, Color c, int w = 6000) => TextRenderer.DrawText(g, s, f, new Rectangle(x, y, w, h), c, F | TextFormatFlags.VerticalCenter);
        public static string Nfc(string s) { try { return s.IsNormalized() ? s : s.Normalize(); } catch (ArgumentException) { return s; } }
        public static void Image(Graphics g, Image im, Rectangle r, double a) { if (a >= 0.99) { g.DrawImage(im, r); return; } if (a <= 0.01) return; using (var at = new System.Drawing.Imaging.ImageAttributes()) { at.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = (float)a }); g.DrawImage(im, r, 0, 0, im.Width, im.Height, GraphicsUnit.Pixel, at); } }

        // 오른쪽에서 왼쪽으로 쓰는 이름: 글자가 실제로 보이는 자리를 Windows 의 글 배치에 물어봄
        [DllImport("usp10.dll", CharSet = CharSet.Unicode)] static extern int ScriptStringAnalyse(IntPtr dc, string s, int n, int glyphs, int charset, uint flags, int width, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e, out IntPtr ssa); [DllImport("usp10.dll")] static extern int ScriptStringCPtoX(IntPtr ssa, int cp, bool trail, out int x); [DllImport("usp10.dll")] static extern int ScriptStringFree(ref IntPtr ssa);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] sealed class LF { public int H, W, E, O, Weight; public byte I, U, S, Cs, Op, Cp, Q, P; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Face; } [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontIndirectW([In, MarshalAs(UnmanagedType.LPStruct)] LF f);
        /// <summary>TextRenderer 가 쓰는 것과 같은 크기의 글꼴 (높이를 올림)</summary>
        static IntPtr Hfont(Font f) { var l = new LF(); f.ToLogFont(l, G); l.H = -(int)Math.Ceiling(G.DpiY * f.SizeInPoints / 72.0); return CreateFontIndirectW(l); }
        public static Func<string, int, int, (float, float)> Span(Font f) => (s, at, len) =>
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), hf = Hfont(f), old = SelectObject(dc, hf); try { if (ScriptStringAnalyse(dc, s, s.Length, s.Length * 2 + 16, -1, 0x20 | 0x80 | 0x1000, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var ssa) != 0) return (0, 0); int l = int.MaxValue, r = 0; for (int i = at; i < at + len; i++) foreach (var tr in new[] { false, true }) if (ScriptStringCPtoX(ssa, i, tr, out int x) == 0) { l = Math.Min(l, x); r = Math.Max(r, x); } ScriptStringFree(ref ssa); return l > r ? (0, 0) : (l, r); } finally { SelectObject(dc, old); DeleteObject(hf); DeleteDC(dc); }
        };
    }

    /// <summary>글자색이 띠에서 뒤집히는 한 줄 글 상자. 글쓰기 · 한글 조합 · 커서는 Windows 의 글 상자 그대로이고 그리기만 직접</summary>
    sealed class BandBox : TextBox
    {
        [StructLayout(LayoutKind.Sequential)] struct PS { public IntPtr dc; public bool erase; public int l, t, r, b; public bool rest, inc; public long r1, r2, r3, r4; } [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PS p); [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PS p); [DllImport("gdi32.dll")] static extern int IntersectClipRect(IntPtr dc, int l, int t, int r, int b); [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, int m, IntPtr w, IntPtr l); [DllImport("user32.dll")] static extern bool GetCaretPos(out Point p);
        /// <summary>띠의 왼쪽 끝 · 너비 (이 상자의 자리로)</summary>
        public int BandX, BandW; public string Cue = ""; public event Action Moved; int _st = -1;
        public BandBox() { BorderStyle = BorderStyle.None; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SendMessageW(Handle, 0xD3, (IntPtr)3, IntPtr.Zero); }
        /// <summary>글이 시작하는 자리</summary>
        public int TextX => TextLength > 0 && IsHandleCreated ? (short)((long)SendMessageW(Handle, 0xD6, IntPtr.Zero, IntPtr.Zero) & 0xFFFF) : 0;
        public int CaretX { get { int i = SelectionStart + SelectionLength; return (int)BandKit.W(Text.Substring(0, Math.Min(i, TextLength)), Font); } }
        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x14: m.Result = (IntPtr)1; return;
                case 0x0F: { var dc = BeginPaint(Handle, out var ps); try { Draw(dc); } finally { EndPaint(Handle, ref ps); } return; }
                case 0x318: Draw(m.WParam); return;
                case 0x2133: base.WndProc(ref m); IntersectClipRect(m.WParam, 0, 0, 0, 0); return;   // 글 상자가 제 색으로 바로 그리는 것을 막음 (우리가 그림)
            }
            base.WndProc(ref m); if (m.Msg == 0x0C) SendMessageW(Handle, 0xB1, IntPtr.Zero, IntPtr.Zero);   /* 글을 통째로 바꾸면 커서가 옛 자리에 남음 */ switch (m.Msg) { case 0x07: case 0x08: case 0x0C: case 0xB1: case 0xC2: case 0xC7: case 0x100: case 0x101: case 0x102: case 0x10D: case 0x10E: case 0x10F: case 0x201: case 0x202: case 0x203: case 0x286: case 0x300: case 0x302: case 0x303: case 0x304: Again(true); break; case 0x200: if (((long)m.WParam & 1) != 0) Again(true); break; }
        }
        void Again(bool force) { if (!IsHandleCreated || IsDisposed) return; Invalidate(); int st = SelectionStart * 4096 + SelectionLength; if (st != _st) { _st = st; Moved?.Invoke(); } }
        void Draw(IntPtr dc)
        {
            int w = ClientSize.Width, h = ClientSize.Height; if (w <= 0 || h <= 0) return; using (var to = Graphics.FromHdc(dc))
            {
                // 상자는 긴 글도 밀리지 않게 아주 넓음 → 보이는 데만
                var v = Rectangle.Intersect(ClientRectangle, new Rectangle(-Left, 0, Parent?.ClientSize.Width ?? w, h)); if (v.Width <= 0) return; using (var bg = BufferedGraphicsManager.Current.Allocate(to, v))
                {
                    var g = bg.Graphics; var t = T.Cur; var (fill, ink) = BandKit.Colors(t); g.SetClip(v); using (var b = new SolidBrush(t.Surface)) g.FillRectangle(b, v); int x = TextX; var s = Text; var band = new Rectangle(BandX, 0, BandW, h); int a = SelectionStart, n = SelectionLength; var sel = Rectangle.Empty; if (n > 0 && a + n <= s.Length) { int p = (int)BandKit.W(s.Substring(0, a), Font); sel = new Rectangle(x + p, 0, (int)BandKit.W(s.Substring(0, a + n), Font) - p, h); }
                    if (s.Length == 0) BandKit.Text(g, Cue, Font, x + T.Dpi(8), 0, h, Kit.Mix(t.Surface, t.SubText, 0.85)); else { if (sel.Width > 0) using (var b = new SolidBrush(Kit.Mix(t.Surface, t.Accent, 0.38))) g.FillRectangle(b, sel); BandKit.Text(g, s, Font, x, 0, h, t.Text); }
                    g.SetClip(Rectangle.Intersect(v, band)); if (band.Width > 0 && Rectangle.Intersect(v, band).Width > 0) { using (var b = new SolidBrush(fill)) g.FillRectangle(b, band); if (sel.Width > 0) using (var b = new SolidBrush(Kit.Mix(fill, ink, 0.30))) g.FillRectangle(b, sel); BandKit.Text(g, s, Font, x, 0, h, ink); } bg.Render(to);
                }
            }
        }
    }

    /// <summary>글 상자가 놓이는 칸: 친 글의 맞출 말이 언제나 맞춤 선에 옴. 띠의 맨 위 토막도 여기</summary>
    sealed class BandField : Control
    {
        public readonly BandBox Box = new BandBox(); readonly Glide _x = new Glide(); public int Axis; Func<double, double> _band; (int at, int len) _word = (0, 0); bool _first = true; public Color Fore => T.Cur.Text;
        public BandField(Font f, Func<double, double> band) { _band = band; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); BackColor = T.Cur.Surface; Box.Font = f; Box.BackColor = T.Cur.Surface; Box.ForeColor = T.Cur.Text; Controls.Add(Box); Box.Moved += () => Aim(Motion.Ok); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Aim(false); Put(Motion.Now); }
        /// <summary>친 글에서 맞출 말 (없으면 글 전체)</summary>
        public void Word(int at, int len, bool move) { if (at < 0 || len <= 0) { at = 0; len = Box.TextLength; } _word = (at, len); Aim(move); }
        float Before => BandKit.W(Box.Text.Substring(0, Math.Min(_word.at, Box.TextLength)), Box.Font); public float WordW { get { var s = Box.Text; int e = Math.Min(s.Length, _word.at + _word.len); return e <= 0 ? 0 : BandKit.W(s.Substring(0, e), Box.Font) - Before; } }
        public event Action Wake; void Aim(bool move) { double to = Align.Field(Before, Box.CaretX, Axis - T.Dpi(4), Width - Axis - T.Dpi(6)); if (_first || !move) { _first = false; _x.Jump(to); Put(Motion.Now); } else if (to != _x.To) { _x.Go(to, Motion.Now); Wake?.Invoke(); } }
        public bool Moving(double now) => _x.Moving(now);
        /// <summary>지금 자리로 (시각마다)</summary>
        public void Put(double now)
        {
            int x = (int)Math.Round(Axis + _x.Value(now)), h = Box.PreferredHeight, w = (int)BandKit.W(Box.Text, Box.Font) + Math.Max(400, Width) + T.Dpi(600); var b = new Rectangle(x, (Height - h) / 2 - Lift, w, h); if (Box.Bounds != b) { if (Box.Width < w || Box.Width > w + T.Dpi(400) || Box.Top != b.Y || Box.Height != h) Box.Bounds = b; else Box.Left = x; }
            Box.BandX = Axis - x; Box.BandW = (int)Math.Round(_band(now)); Box.Invalidate(); Invalidate();
        }
        /// <summary>띠가 아래로 이어지게 칸이 아래로 길 때, 글을 위로 올릴 만큼 · 띠의 맨 위</summary>
        public int Lift, Top_;
        protected override void OnPaint(PaintEventArgs e) { var g = e.Graphics; g.Clear(T.Cur.Surface); var (fill, _) = BandKit.Colors(T.Cur); int w = (int)Math.Round(_band(Motion.Now)); if (w > 0) using (var b = new SolidBrush(fill)) g.FillRectangle(b, Axis, Top_, w, Height - Top_); }
    }
}

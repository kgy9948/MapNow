// 세 가지 모드: 이름 · 그림 · 한 줄 설명은 여기 한 곳에만 (이름을 바꾸려면 아래 세 줄만 고치면 됨)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    public sealed class Mode
    {
        public string Id, Name, Icon, Line, Arg; public string Aumid => "NAMU.LABS." + Kit.Meta.Name + "." + Id; public override string ToString() => Name;
    }

    public static class Modes
    {
        public static readonly Mode Search = new Mode { Id = "search", Name = "SwiftSearch", Icon = "\uE721", Arg = "--search", Line = "이름만 치면 모든 드라이브에서 바로 찾습니다." };
        public static readonly Mode MV = new Mode { Id = "mv", Name = "SwiftMV", Icon = "\uE8AB", Arg = "--mv", Line = "파일을 빠르고 확실하게 복사하고 옮깁니다." };
        public static readonly Mode Command = new Mode { Id = "command", Name = "SwiftCommand", Icon = "\uE89A", Arg = "--command", Line = "두 창으로 파일을 정리하고 다룹니다." };
        public static readonly Mode[] All = { Search, MV, Command };
        /// <summary>번역한 글의 {S} {M} {C} 를 모드 이름으로</summary>
        public static string Fill(string s) => I18n.T(s).Replace("{S}", Search.Name).Replace("{M}", MV.Name).Replace("{C}", Command.Name);
        public static Mode Of(string id) => All.FirstOrDefault(m => m.Id == id);

        /// <summary>지금 창의 모드</summary>
        public static Mode Now = Command;
        /// <summary>켤 때 들어갈 곳: search · mv · command · ask(물어보기) · last(마지막에 쓴 것). 정한 적이 없으면 예전 그대로 command</summary>
        public static string Start { get => Kit.Get("mode.start", "command"); set => Kit.Set("mode.start", value); }
        /// <summary>모드를 고르는 물음을 본 적이 있음</summary>
        public static bool Asked { get => Kit.GetBool("mode.asked", false); set => Kit.Set("mode.asked", value); }
        public static Mode Last { get => Of(Kit.Get("mode.last", "")) ?? Command; set { if (!DevShot.On) Kit.Set("mode.last", value.Id); } }
        /// <summary>켤 때 들어갈 모드 (물어봐야 하면 null)</summary>
        public static Mode AtStart() => Start == "ask" ? null : Start == "last" ? Last : Of(Start) ?? Command;

        // ── 작업 표시줄 · 바로 가기: 모드마다 따로 (바로 가기를 만들었을 때만. 그렇지 않으면 예전처럼 하나로 — 고정해 둔 아이콘이 둘로 나뉘지 않게) ──
        public static bool Shortcuts { get => Kit.GetBool("mode.links", false); set { Kit.Set("mode.links", value); SetLinks(value); } }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPropertyStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PKEY k); [PreserveSig] int GetValue(ref PKEY k, out PV v); [PreserveSig] int SetValue(ref PKEY k, ref PV v); [PreserveSig] int Commit(); }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PKEY { public Guid F; public int Id; } [StructLayout(LayoutKind.Sequential)] struct PV { public short vt; public short a, b, c; public IntPtr p, q; }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string p, IntPtr bc, int fl, ref Guid iid, out IPropertyStore s);
        static void Put(IPropertyStore s, int id, string v) { var k = new PKEY { F = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = id }; var x = new PV(); if (v != null) { x.vt = 31; x.p = Marshal.StringToCoTaskMemUni(v); } s.SetValue(ref k, ref x); if (v != null) Marshal.FreeCoTaskMem(x.p); }
        /// <summary>창에 모드의 신분증을 붙임 (작업 표시줄에서 모드마다 다른 단추 · 다시 고정하면 그 모드로 열림)</summary>
        public static void Identify(Form f, Mode m)
        {
            if (!Shortcuts || App.Test.Length > 0 && !DevShot.On || !f.IsHandleCreated) return; try { var g = typeof(IPropertyStore).GUID; if (SHGetPropertyStoreForWindow(f.Handle, ref g, out var s) != 0) return; Put(s, 2, "\"" + Kit.ExePath + "\" " + m.Arg); Put(s, 3, IconFile(m)); Put(s, 4, m.Name); Put(s, 5, m.Aumid); Marshal.ReleaseComObject(s); } catch (Exception ex) { Kit.Log("작업 표시줄 이름: " + ex.Message); }
        }
        /// <summary>모드의 아이콘 파일 (앱 안의 것을 설정 폴더에 꺼내 둠)</summary>
        public static string IconFile(Mode m) { var p = Path.Combine(Kit.DataDir, "icons", m.Id + ".ico"); try { using (var s = typeof(Modes).Assembly.GetManifestResourceStream("mode." + m.Id + ".ico")) { if (s == null) return Kit.ExePath; if (!File.Exists(p) || new FileInfo(p).Length != s.Length) { Directory.CreateDirectory(Path.GetDirectoryName(p)); using (var f = File.Create(p)) s.CopyTo(f); } } return p; } catch { return Kit.ExePath; } }
        public static Icon IconOf(Mode m) { try { using (var s = typeof(Modes).Assembly.GetManifestResourceStream("mode." + m.Id + ".ico")) return s == null ? null : new Icon(s); } catch { return null; } }

        static string LinkDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Kit.Meta.Name); static string LinkOf(Mode m, bool desk) => Path.Combine(desk ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) : LinkDir, m.Name + ".lnk");
        public static bool DeskLink(Mode m) => File.Exists(LinkOf(m, true));
        static void Link(Mode m, bool desk) { var p = LinkOf(m, desk); Directory.CreateDirectory(Path.GetDirectoryName(p)); ShellLink.Create(p, Kit.ExePath, m.Arg, I18n.T(m.Line), IconFile(m)); try { var g = typeof(IPropertyStore).GUID; if (SHGetPropertyStoreFromParsingName(p, IntPtr.Zero, 2, ref g, out var s) == 0) { Put(s, 5, m.Aumid); s.Commit(); Marshal.ReleaseComObject(s); } } catch { } }
        public static void SetLinks(bool on) { if (App.Test.Length > 0) return; foreach (var m in All) try { if (on) Link(m, false); else { File.Delete(LinkOf(m, false)); } } catch (Exception ex) { Kit.Log("바로 가기: " + ex.Message); } try { if (!on && Directory.Exists(LinkDir) && !Directory.EnumerateFileSystemEntries(LinkDir).Any()) Directory.Delete(LinkDir); } catch { } }
        public static void SetDesk(Mode m, bool on) { if (App.Test.Length > 0) return; try { if (on) Link(m, true); else File.Delete(LinkOf(m, true)); } catch (Exception ex) { Kit.Log("바로 가기: " + ex.Message); } }
        /// <summary>프로그램을 지울 때</summary>
        public static void RemoveLinks() { foreach (var m in All) foreach (var d in new[] { false, true }) try { var p = LinkOf(m, d); if (File.Exists(p) && string.Equals(ShellLink.Target(p), Kit.ExePath, StringComparison.OrdinalIgnoreCase)) File.Delete(p); } catch { } try { if (Directory.Exists(LinkDir) && !Directory.EnumerateFileSystemEntries(LinkDir).Any()) Directory.Delete(LinkDir); } catch { } }
    }

    /// <summary>제목 표시줄의 모드 바꾸기: 창을 닫지 않고 그 자리에서</summary>
    sealed class ModeBar : Control
    {
        int _hot = -1; readonly ToolTip _tt = new ToolTip { InitialDelay = 400 }; public event Action<Mode> Pick; public bool Small;
        public ModeBar() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = false; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.PageTabList; Disposed += (s, e) => _tt.Dispose(); }
        int W(int i) => T.Dpi(Small ? 40 : 34) + (Small ? 0 : TextRenderer.MeasureText(Modes.All[i].Name, T.Cur.Bold).Width + T.Dpi(6));
        public int Wanted(bool small) { bool o = Small; Small = small; int n = Enumerable.Range(0, 3).Sum(W); Small = o; return n; }
        Rectangle R(int i) { int x = 0; for (int k = 0; k < i; k++) x += W(k); return new Rectangle(x, T.Dpi(4), W(i) - T.Dpi(3), Height - T.Dpi(8)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(t.TitleBar); Theme.HQ(g); using (var f = new Font("Segoe MDL2 Assets", T.Pt(t.FontSize + 0.5f))) for (int i = 0; i < 3; i++)
                {
                    var m = Modes.All[i]; var r = R(i); bool on = m == Modes.Now; if (on || i == _hot) using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var b = new SolidBrush(on ? Kit.Mix(t.TitleBar, t.Accent, t.Dark ? 0.30 : 0.16) : Kit.Mix(t.TitleBar, t.Text, 0.07))) g.FillPath(b, p); var fg = on ? t.Text : t.SubText;
                    TextRenderer.DrawText(g, m.Icon, f, new Rectangle(r.X, r.Y, Small ? r.Width : T.Dpi(32), r.Height), on ? t.Accent : fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); if (!Small) TextRenderer.DrawText(g, m.Name, on ? t.Bold : t.Font, new Rectangle(r.X + T.Dpi(30), r.Y, r.Width - T.Dpi(30), r.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
        }
        /// <summary>단추가 없는 자리는 제목 표시줄 그대로 (끌어서 옮기기)</summary>
        protected override void WndProc(ref Message m) { if (m.Msg == 0x84) { long l = (long)m.LParam; if (Hit(PointToClient(new Point((short)(l & 0xFFFF), (short)(l >> 16 & 0xFFFF)))) < 0) { m.Result = (IntPtr)(-1); return; } } base.WndProc(ref m); }
        int Hit(Point p) { for (int i = 0; i < 3; i++) if (R(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h == _hot) return; _hot = h; Invalidate(); _tt.SetToolTip(this, h < 0 ? "" : Modes.All[h].Name + "  (Alt+" + (h + 1) + ")\n" + I18n.T(Modes.All[h].Line)); }
        protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); } protected override void OnMouseDown(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0 && e.Button == MouseButtons.Left) Pick?.Invoke(Modes.All[h]); }
        protected override AccessibleObject CreateAccessibilityInstance() => new Acc(this);
        sealed class Acc : ControlAccessibleObject { readonly ModeBar _b; public Acc(ModeBar b) : base(b) { _b = b; } public override string Name { get => I18n.T("모드"); set { } } public override string Value { get => Modes.Now.Name; set { } } public override int GetChildCount() => 3; public override AccessibleObject GetChild(int i) => new One(_b, i); }
        sealed class One : AccessibleObject { readonly ModeBar _b; readonly int _i; public One(ModeBar b, int i) { _b = b; _i = i; } public override string Name { get => Modes.All[_i].Name; set { } } public override AccessibleRole Role => AccessibleRole.PageTab; public override AccessibleStates State => Modes.Now == Modes.All[_i] ? AccessibleStates.Selected : AccessibleStates.Selectable; public override Rectangle Bounds => _b.RectangleToScreen(_b.R(_i)); public override void DoDefaultAction() => _b.Pick?.Invoke(Modes.All[_i]); public override string DefaultAction => I18n.T("바꾸기"); public override AccessibleObject Parent => _b.AccessibilityObject; }
    }

    /// <summary>모드를 고르는 큰 그림 단추 (처음 물음 · 설정 · '켤 때마다 묻기')</summary>
    sealed class ModeCard : PicCard { public readonly Mode M; public ModeCard(Mode m) : base(m.Name, m.Line, (g, r, t) => Picture(g, r, m, t)) { M = m; } }
    class PicCard : Control
    {
        readonly string _name, _line; readonly Action<Graphics, Rectangle, Theme> _draw; bool _hot; bool _on; public bool On { get => _on; set { if (_on == value) return; _on = value; Invalidate(); } }
        public PicCard(string name, string line, Action<Graphics, Rectangle, Theme> draw) { _name = name; _line = line; _draw = draw; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; Size = new Size(T.Dpi(222), T.Fh(214)); Margin = new Padding(0, 0, T.Dpi(10), T.Dpi(10)); AccessibleRole = AccessibleRole.RadioButton; AccessibleName = I18n.T(name) + " — " + I18n.T(line); }
        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); } protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); } protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); } protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || k == Keys.Space || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; } else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) { var l = Parent.Controls.OfType<PicCard>().ToList(); int i = l.IndexOf(this) + (e.KeyCode == Keys.Right ? 1 : -1); if (i >= 0 && i < l.Count) { l[i].Focus(); l[i].OnClick(EventArgs.Empty); } e.Handled = true; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(T.BackOf(Parent)); Theme.HQ(g); var r = new Rectangle(1, 1, Width - 3, Height - 3); using (var p = Theme.RoundRect(r, T.Dpi(10))) { using (var b = new SolidBrush(_on ? Kit.Mix(t.Surface, t.Accent, t.Dark ? 0.16 : 0.08) : _hot ? Kit.Mix(t.Surface, t.Text, 0.04) : t.Surface)) g.FillPath(b, p); using (var pen = new Pen(_on ? t.Accent : Focused ? t.Text : t.Border, _on ? T.Dpi(2) : 1)) g.DrawPath(pen, p); }
            _draw(g, new Rectangle(r.X + T.Dpi(12), r.Y + T.Dpi(12), r.Width - T.Dpi(24), T.Dpi(104)), t); int y = r.Y + T.Dpi(124); TextRenderer.DrawText(g, I18n.T(_name), t.Bold, new Rectangle(r.X + T.Dpi(12), y, r.Width - T.Dpi(24), T.Fh(22)), t.Text, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding); TextRenderer.DrawText(g, I18n.T(_line), t.Font, new Rectangle(r.X + T.Dpi(12), y + T.Fh(23), r.Width - T.Dpi(24), r.Bottom - y - T.Fh(25)), t.SubText, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        /// <summary>카드 안에 그림 단추를 늘어놓음 (좁으면 다음 줄로)</summary>
        public static Panel Flow(TCard c, params PicCard[] l)
        {
            var p = new Panel { BackColor = TCard.CardFill, Margin = Padding.Empty }; p.Controls.AddRange(l); void Lay() { int w = Math.Max(T.Dpi(240), c.Width - T.Dpi(48)), x = 0, y = 0; foreach (var k in l) { if (x > 0 && x + k.Width > w) { x = 0; y += k.Height + T.Dpi(10); } k.Location = new Point(x, y); x += k.Width + T.Dpi(10); } var z = new Size(Math.Min(w, l.Sum(k => k.Width + T.Dpi(10))), y + l[0].Height + T.Dpi(6)); if (p.Size != z) p.Size = z; }
            Lay(); c.SizeChanged += (s, e) => Lay(); return p;
        }
        /// <summary>찾기의 두 모양을 작게 움직여 보임: 글자를 하나씩 치면 A 는 그 자리에서, B 는 맞은 글자가 한 줄로. 보일 때와 마우스를 올릴 때 두 번 돌고 멈춤</summary>
        public static PicCard Look(bool b)
        {
            var f = new Find.Flow { Reach = T.Dpi(60) }; double at = -1; int step = -1; PicCard c = null; var words = I18n.T("사진|가족사진|여행 사진 3|새 사진첩|사진 모음").Split('|'); string say = words[0]; var font = new Font(T.Cur.Font.FontFamily, T.Pt(8f)); var w = Find.BandKit.Ruler(font); Find.Clock clock = null;
            void Set(int n, double now, bool move) { var typed = say.Substring(0, n); var l = new List<(string, object, Find.Cut)>(); for (int i = 1; i < words.Length; i++) { int p = n == 0 ? -1 : words[i].IndexOf(typed, StringComparison.CurrentCultureIgnoreCase); l.Add((words[i], null, Find.Align.Place(words[i], p, n, T.Dpi(70), T.Dpi(96), w))); } f.Set(l, now, move); f.SetBand(w(typed), T.Dpi(1), now, move); step = n; }
            void Draw(Graphics g, Rectangle r, Theme t)
            {
                double now = at < 0 ? 0 : Find.Motion.Now; if (step < 0) Set(say.Length, 0, false); var (fill, ink) = Find.BandKit.Colors(t); using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var br = new SolidBrush(Kit.Mix(t.Window, t.Accent, 0.18))) g.FillPath(br, p); var q = Rectangle.Inflate(r, -T.Dpi(12), -T.Dpi(9)); using (var p = Theme.RoundRect(q, T.Dpi(5))) using (var br = new SolidBrush(t.Surface)) g.FillPath(br, p);
                int rh = (q.Height - T.Dpi(4)) / 5, ax = b ? q.X + (int)(q.Width * 0.42) : q.X + T.Dpi(24); var typed = say.Substring(0, step); void Pass(Color fg, bool band) { Find.BandKit.Text(g, typed, font, ax, q.Y + T.Dpi(2), rh, fg); for (int i = 0; i < f.Live.Count; i++) { var l = f.Live[i]; int y = q.Y + T.Dpi(2) + (i + 1) * rh, x = b ? ax + (int)Math.Round(l.Left(now)) : ax; if (!b && l.C.Hit) { int hx = x + (int)l.C.Left; using (var br = new SolidBrush(Kit.Mix(t.Surface, t.Accent, t.Dark ? 0.42 : 0.26))) g.FillRectangle(br, hx, y + T.Dpi(1), (int)l.C.Band, rh - T.Dpi(2)); } Find.BandKit.Text(g, l.C.Text, font, x, y, rh, fg); if (!band) using (var br = new SolidBrush(Kit.Mix(t.Surface, t.Text, 0.25))) g.FillRectangle(br, x - T.Dpi(9), y + rh / 2 - T.Dpi(2), T.Dpi(5), T.Dpi(5)); } }
                var st = g.Save(); g.SetClip(q, System.Drawing.Drawing2D.CombineMode.Intersect); Pass(t.Text, false); if (b) { var bd = new Rectangle(ax, q.Y, Math.Max(T.Dpi(1), (int)Math.Round(f.Band.Value(now))), rh * 5 + T.Dpi(4)); g.SetClip(bd, System.Drawing.Drawing2D.CombineMode.Intersect); using (var br = new SolidBrush(fill)) g.FillRectangle(br, bd); Pass(ink, true); } g.Restore(st);
            }
            bool Tick() { if (c.IsDisposed || !c.Visible) { at = -1; Set(say.Length, 0, false); return false; } double now = Find.Motion.Now, u = now - at, turn = 1.1 + say.Length * 0.55 + 1.2; if (u >= turn * 2) { at = -1; Set(say.Length, 0, false); c.Invalidate(); return false; } u %= turn; int n = u < 0.5 ? 0 : Math.Min(say.Length, 1 + (int)((u - 0.5) / 0.55)); bool ch = n != step; if (ch) Set(n, now, true); if (ch || f.Moving(now)) c.Invalidate(); return true; }
            void Play() { if (at >= 0 || !Find.Motion.Ok || DevShot.On || !c.IsHandleCreated) return; at = Find.Motion.Now; if (clock == null) clock = new Find.Clock(c, Tick); clock.Start(); }
            c = new PicCard(b ? "B 글자 맞춤" : "A 기본", b ? "맞은 글자가 모든 줄에서 친 글 바로 아래 한 줄로 섭니다." : "이름을 왼쪽에 맞추고 맞은 글자를 칠합니다.", Draw); c.MouseEnter += (s, e) => Play(); c.GotFocus += (s, e) => Play(); c.HandleCreated += (s, e) => c.BeginInvoke(new Action(Play)); c.Disposed += (s, e) => { clock?.Stop(); font.Dispose(); }; return c;
        }
        /// <summary>단축키로 뜨는 두 모양</summary>
        public static void HotPicture(Graphics g, Rectangle r, bool bar, Theme t)
        {
            void Box(float x, float y, float w, float h, Color c, int rad = 2) { using (var p = Theme.RoundRect(new RectangleF(r.X + r.Width * x, r.Y + r.Height * y, Math.Max(2, r.Width * w), Math.Max(2, r.Height * h)), T.Dpi(rad))) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
            Color desk = Kit.Mix(t.Window, t.Accent, 0.18), sf = t.Surface, line = Kit.Mix(t.Window, t.Text, 0.18), ac = t.Accent; using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var b = new SolidBrush(desk)) g.FillPath(b, p); Box(0, .93f, 1, .07f, Kit.Mix(desk, t.Text, 0.14));
            if (bar) { Box(.20f, .20f, .60f, .15f, sf, 4); Box(.24f, .255f, .18f, .045f, ac); Box(.20f, .37f, .60f, .36f, sf, 4); for (int i = 0; i < 3; i++) { if (i == 0) Box(.215f, .39f, .57f, .10f, Kit.Mix(sf, ac, 0.3), 3); Box(.24f, .42f + i * .11f, .035f, .05f, i == 0 ? ac : line); Box(.30f, .42f + i * .11f, .28f - i * .05f, .045f, line); } }
            else { Box(.12f, .10f, .76f, .76f, sf, 4); Box(.12f, .10f, .76f, .09f, Kit.Mix(sf, t.Text, 0.08), 4); Box(.16f, .24f, .68f, .10f, Kit.Mix(sf, t.Text, 0.07), 3); Box(.18f, .27f, .16f, .04f, ac); for (int i = 0; i < 4; i++) { Box(.16f, .42f + i * .10f, .03f, .045f, i == 0 ? ac : line); Box(.21f, .42f + i * .10f, .22f - i % 2 * .05f, .04f, line); Box(.48f, .42f + i * .10f, .26f, .04f, Kit.Mix(sf, t.Text, 0.1)); } }
        }
        /// <summary>모드의 화면을 작게 그린 그림</summary>
        public static void Picture(Graphics g, Rectangle r, Mode m, Theme t)
        {
            using (var p = Theme.RoundRect(r, T.Dpi(6))) using (var b = new SolidBrush(t.Window)) g.FillPath(b, p); void Box(float x, float y, float w, float h, Color c, int rad = 2) { using (var p = Theme.RoundRect(new RectangleF(r.X + r.Width * x, r.Y + r.Height * y, Math.Max(2, r.Width * w), Math.Max(2, r.Height * h)), T.Dpi(rad))) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
            Color line = Kit.Mix(t.Window, t.Text, 0.16), soft = Kit.Mix(t.Window, t.Text, 0.08), ac = t.Accent, acs = Kit.Mix(t.Window, t.Accent, 0.35);
            if (m == Modes.Search) { Box(.06f, .10f, .88f, .17f, soft, 4); Box(.09f, .165f, .20f, .05f, ac); for (int i = 0; i < 5; i++) { float y = .38f + i * .115f; if (i == 0) Box(.06f, y - .03f, .88f, .105f, acs, 3); Box(.09f, y, .04f, .05f, i == 0 ? ac : line); Box(.16f, y, .24f - i % 3 * .04f, .05f, line); Box(.50f, y, .28f, .05f, soft); Box(.84f, y, .08f, .05f, soft); } }
            else if (m == Modes.MV) { Box(.08f, .16f, .26f, .30f, soft, 4); Box(.66f, .16f, .26f, .30f, soft, 4); Box(.13f, .24f, .16f, .05f, line); Box(.13f, .33f, .11f, .05f, line); Box(.71f, .24f, .16f, .05f, line); using (var pen = new Pen(ac, T.Dpi(3)) { EndCap = System.Drawing.Drawing2D.LineCap.ArrowAnchor }) g.DrawLine(pen, r.X + r.Width * .39f, r.Y + r.Height * .31f, r.X + r.Width * .61f, r.Y + r.Height * .31f); Box(.08f, .60f, .84f, .07f, soft, 3); Box(.08f, .60f, .54f, .07f, ac, 3); Box(.08f, .78f, .84f, .07f, soft, 3); Box(.08f, .78f, .22f, .07f, acs, 3); }
            else { Box(.05f, .10f, .15f, .80f, soft, 3); for (int s = 0; s < 2; s++) { float x = .24f + s * .37f; Box(x, .10f, .33f, .80f, soft, 3); Box(x + .02f, .14f, .16f, .05f, s == 0 ? ac : line); for (int i = 0; i < 5; i++) Box(x + .03f, .28f + i * .115f, .22f - (i + s) % 3 * .04f, .05f, i == 1 && s == 0 ? ac : line); } for (int i = 0; i < 4; i++) Box(.075f, .18f + i * .13f, .10f, .05f, line); }
        }
    }
}

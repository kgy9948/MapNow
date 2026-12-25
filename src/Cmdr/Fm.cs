// '파일' 화면: 왼쪽 장소 · 위쪽 명령 찾기와 고른 파일에 맞는 도구 · 두 창과 그 사이 '다리' · 아래 선반(미리보기 · 기록 · 작업 · 명령 줄)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    /// <summary>납작한 단추들을 직접 그리는 줄 (도구 · 다리 · 선반이 함께 씀)</summary>
    sealed class Chips : Control
    {
        public sealed class Chip { public string Id, Text, Icon, Tip; public bool On, Strong, Sep, Dim; internal Rectangle R; }
        public List<Chip> Items = new List<Chip>(); public bool Vertical; public event Action<string, Point> Pressed; int _hot = -1; readonly ToolTip _tt = new ToolTip { InitialDelay = 350 }; public Color Back; public int IconSize = 12;
        public Chips() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Back = T.Cur.Window; Cursor = Cursors.Hand; Disposed += (s, e) => _tt.Dispose(); }
        public void Set(IEnumerable<Chip> l) { Items = l.ToList(); _hot = -1; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(Back); Theme.HQ(g); int x = Vertical ? T.Dpi(5) : T.Dpi(4), y = Vertical ? T.Dpi(8) : 0; if (Vertical) { int tot = Items.Sum(c => c.Sep ? T.Dpi(12) : T.Fh(46)); y = Math.Max(T.Dpi(6), (Height - tot) / 2); } else if (Center) { int tot = Items.Sum(c => c.Sep ? T.Dpi(12) : W(c)); x = Math.Max(T.Dpi(6), (Width - tot) / 2); }
            using (var f = new Font("Segoe MDL2 Assets", T.Pt(IconSize)))
                for (int i = 0; i < Items.Count; i++)
                {
                    var c = Items[i]; if (c.Sep) { if (Vertical) { using (var p = new Pen(t.Border)) g.DrawLine(p, T.Dpi(14), y + T.Dpi(6), Width - T.Dpi(14), y + T.Dpi(6)); y += T.Dpi(12); } else { using (var p = new Pen(t.Border)) g.DrawLine(p, x + T.Dpi(6), T.Dpi(8), x + T.Dpi(6), Height - T.Dpi(8)); x += T.Dpi(12); } c.R = Rectangle.Empty; continue; }
                    c.R = Vertical ? new Rectangle(x, y, Width - T.Dpi(10), T.Fh(44)) : new Rectangle(x, T.Dpi(3), W(c) - T.Dpi(4), Height - T.Dpi(6)); if (!Vertical && c.R.Right > Width) { c.R = Rectangle.Empty; continue; }
                    bool hot = i == _hot; Color bg = c.Strong ? (hot ? t.AccentHover : t.Accent) : c.On ? Kit.Mix(Back, t.Accent, 0.22) : hot ? Kit.Mix(Back, t.Text, 0.08) : Back, fg = c.Strong ? t.AccentText : c.Dim ? t.SubText : t.Text; if (bg != Back) using (var p = Theme.RoundRect(c.R, T.Dpi(6))) using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                    const TextFormatFlags F = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                    if (Vertical) { TextRenderer.DrawText(g, c.Icon, f, new Rectangle(c.R.X, c.R.Y + T.Dpi(3), c.R.Width, T.Fh(22)), fg, F | TextFormatFlags.NoPadding); TextRenderer.DrawText(g, I18n.T(c.Text), t.Small, new Rectangle(c.R.X, c.R.Y + T.Fh(23), c.R.Width, T.Fh(18)), c.Strong ? fg : t.SubText, F | TextFormatFlags.NoPadding); y += T.Fh(46); }
                    else { int ix = c.R.X; if (c.Icon != null) { int iw = c.Text == null ? c.R.Width : T.Dpi(28); TextRenderer.DrawText(g, c.Icon, f, new Rectangle(ix, c.R.Y, iw, c.R.Height), fg, F | TextFormatFlags.NoPadding); ix += T.Dpi(22); } if (c.Text != null) TextRenderer.DrawText(g, I18n.T(c.Text), t.Font, new Rectangle(ix, c.R.Y, c.R.Right - ix, c.R.Height), fg, F); x += W(c); }
                }
        }
        public bool Center; int W(Chip c) => (c.Text == null ? T.Dpi(34) : TextRenderer.MeasureText(I18n.T(c.Text), T.Cur.Font).Width + T.Dpi(12) + (c.Icon != null ? T.Dpi(22) : 0)) + T.Dpi(4);
        int Hit(Point p) => Items.FindIndex(c => !c.Sep && c.R.Contains(p));
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h == _hot) return; _hot = h; Invalidate(); _tt.SetToolTip(this, h >= 0 ? I18n.T(Items[h].Tip ?? "") : ""); }
        protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0) Pressed?.Invoke(Items[h].Id, new Point(Items[h].R.X, Items[h].R.Bottom)); }
    }

    sealed class PathLabel : Control
    {
        public PathLabel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); } string _p = ""; /// <summary>경로 (Text 로 두면 영어 화면에서 폴더 이름까지 번역됨)</summary>
        public string Path_ { get => _p; set { if (_p == value) return; _p = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e) => TextRenderer.DrawText(e.Graphics, _p, T.Cur.Small, ClientRectangle, T.Cur.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix);
    }

    public sealed partial class Fm : Panel
    {
        public readonly MainForm Host; public readonly Pane[] Panes; public readonly Rail Rail; public FolderTree Tree; readonly Chips _bar, _bridge, _dockBar; readonly Panel _dock, _split, _dsplit; readonly TextBox _cmd; readonly PathLabel _prompt; readonly PreviewBox _prev; readonly TList _log, _jobs; public readonly Stack<(int side, FTab tab)> Closed = new Stack<(int, FTab)>();
        public static Fm Cur; public Pane Act => Panes?[FmState.Active]; public Pane Oth => Panes[1 - FmState.Active]; public bool ShowHidden { get => Kit.GetBool("fm.hidden", false); set => Kit.Set("fm.hidden", value); } public bool ShowSystem { get => Kit.GetBool("fm.system", false); set => Kit.Set("fm.system", value); }
        readonly System.Windows.Forms.Timer _pt = new System.Windows.Forms.Timer { Interval = 140 }, _jt = new System.Windows.Forms.Timer { Interval = 500 };

        public Fm(MainForm host)
        {
            Host = host; Cur = this; FmState.Load(); ClientNow.Sites.Load(); var t = T.Cur; BackColor = t.Window; Net.AskPassword = s => { string r = null; try { Host.Invoke(new Action(() => r = Dialogs.Input(Host, I18n.F("'{0}' 의 비밀번호", s), "", I18n.T("서버 연결"), true))); } catch { } return r; };
            ClientNow.Trust.Ask = (h, fp, ch) => { bool ok = false; try { Host.Invoke(new Action(() => ok = Dialogs.Confirm(Host, (ch ? I18n.T("⚠ 서버의 키가 전과 다릅니다! 서버를 새로 설치했거나, 누군가 중간에서 가로채는 것일 수 있습니다.") : I18n.T("처음 연결하는 서버입니다. 서버의 키가 맞는지 확인하세요.")) + "\n\n" + h + "\n" + fp, "믿고 연결", "취소", ch, I18n.T("서버 확인")))); } catch { } return ok; };
            if (FmState.Active == 1 && !FmState.Dual) FmState.Active = 0;
            Rail = new Rail(this); _bar = new Chips { Dock = DockStyle.Top, Height = T.Fh(40) }; _bridge = new Chips { Vertical = true, IconSize = 13 }; _split = new Panel { BackColor = t.Window }; _bar.Pressed += Press; _bridge.Pressed += Press;
            var mid = new Panel { Dock = DockStyle.Fill, BackColor = t.Window }; Panes = new[] { new Pane(this, 0), new Pane(this, 1) }; mid.Controls.Add(Panes[0]); mid.Controls.Add(Panes[1]); mid.Controls.Add(_bridge); _mid = mid; mid.Resize += (s, e) => Lay();
            _dock = new Panel { Dock = DockStyle.Bottom, BackColor = t.Surface }; _dsplit = new Panel { Dock = DockStyle.Top, Height = T.Dpi(5), BackColor = t.Border, Cursor = Cursors.HSplit }; var row = new Panel { Dock = DockStyle.Bottom, Height = T.Fh(34), BackColor = t.Surface2 };
            _dockBar = new Chips { Dock = DockStyle.Left, Width = T.Dpi(250), Back = t.Surface2, IconSize = 11 }; _dockBar.Pressed += (id, p) => SetDock(int.Parse(id)); _prompt = new PathLabel { Dock = DockStyle.Left, Width = T.Dpi(260), BackColor = t.Surface2 };
            var ch = new Panel { Dock = DockStyle.Fill, BackColor = t.Surface2, Padding = new Padding(T.Dpi(8), T.Dpi(7), T.Dpi(10), 0) }; _cmd = new TextBox { Dock = DockStyle.Top, BorderStyle = BorderStyle.None, BackColor = t.Surface2, ForeColor = t.Text, Font = new Font("Consolas", T.Pt(t.FontSize + 0.5f)) }; ch.Controls.Add(_cmd); row.Controls.Add(ch); row.Controls.Add(_prompt); row.Controls.Add(_dockBar); CmdLine(); _cmd.HandleCreated += (s, e) => SendMessageW(_cmd.Handle, 0x1501, (IntPtr)1, I18n.T("명령 줄 — cd 경로 · 프로그램 · find · >명령 이름"));
            _prev = new PreviewBox { Dock = DockStyle.Fill, Visible = false }; _log = new TList { Dock = DockStyle.Fill, Visible = false, Sortable = false }; _log.Col("시각", 90).Col("한 일", 900); _jobs = new TList { Dock = DockStyle.Fill, Visible = false, Sortable = false, BarColumn = 2 }; _jobs.Col("상태", 90).Col("작업 내용", 420).Col("진행", 160).Col("속도", 110).Col("남은 시간", 120); _jobs.RowActivated += r => Host.ShowPage("jobs");
            _dock.Controls.Add(_prev); _dock.Controls.Add(_log); _dock.Controls.Add(_jobs); _dock.Controls.Add(_dsplit); _dock.Controls.Add(row); Splitters(mid);
            Controls.Add(mid); Controls.Add(_bar); Controls.Add(_dock); Controls.Add(Rail); Side_(); SetDock(FmState.Dock, true); Lay(); Chrome_();
            _pt.Tick += (s, e) => { _pt.Stop(); Chrome_(); if (FmState.Dock == 1) _prev.Show_(Act.Grid.Current); }; _jt.Tick += (s, e) => { if (FmState.Dock == 3) JobRows(); if (Jobs.Active.Any() || _wasBusy) { Rail.Invalidate(); _wasBusy = Jobs.Active.Any(); } }; _jt.Start();
            Ops.Touched += OnTouched; OpLog.Changed += OnLog; UndoLog.Changed += OnUndo; Ops.Queue = s => MainForm.StartQuiet(s); HandleCreated += (s, e) => { Panes[0].Show_(false); Panes[1].Show_(false); Vfs.RefreshDevices(() => Post(Rail.Reload)); };
            Disposed += (s, e) => { Ops.Touched -= OnTouched; OpLog.Changed -= OnLog; UndoLog.Changed -= OnUndo; _pt.Dispose(); _jt.Dispose(); FmState.Save(); if (Cur == this) Cur = null; }; Task.Run(() => Vfs.CleanTemp());
        }
        /// <summary>왼쪽: 두 창이면 '장소', 한 창이면 폴더 나무</summary>
        void Side_() { if (FmState.One && Tree == null) { Tree = new FolderTree(this); Controls.Add(Tree); Tree.SendToBack(); } if (Tree != null) Tree.Visible = FmState.One && FmState.Places; Rail.Visible = !FmState.One && FmState.Places; }
        /// <summary>배치 바꾸기: 두 창 ↔ 한 창 + 나무</summary>
        public void SetOne(bool one) { FmState.One = one; if (one) FmState.Dual = false; else FmState.Dual = true; Side_(); Relayout(); Tree?.Follow(); }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr h, int m, IntPtr w, string l);
        readonly Panel _mid; bool _wasBusy;
        public void Post(Action a) { if (IsDisposed || !IsHandleCreated) return; try { BeginInvoke(a); } catch { } }
        void OnTouched(IEnumerable<string> locs) { var l = locs.ToList(); Post(() => { foreach (var p in Panes) if (l.Any(x => string.Equals(x.TrimEnd('\\', '/'), p.Loc.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) || p.Loc.StartsWith("set:"))) p.Reload(); if (l.Any(x => x.StartsWith("set:"))) Rail.Reload(); }); }
        void OnUndo() => Post(Chrome_);
        void OnLog() => Post(() => { if (FmState.Dock == 2) LogRows(); });

        void Lay()
        {
            var r = _mid.ClientRectangle; if (r.Width < 50 || r.Height < 50) return; bool d = FmState.Dual; Panes[1].Visible = _bridge.Visible = d; if (!d) { Panes[FmState.Active].Bounds = r; Panes[FmState.Active].Visible = true; Panes[1 - FmState.Active].Visible = false; return; } Panes[0].Visible = true;
            if (!FmState.Stacked) { int bw = T.Dpi(66), w = r.Width - bw, a = Math.Max(T.Dpi(60), Math.Min(w - T.Dpi(60), (int)(w * FmState.Split))); _bridge.Vertical = true; Panes[0].SetBounds(0, 0, a, r.Height); _bridge.SetBounds(a, 0, bw, r.Height); Panes[1].SetBounds(a + bw, 0, w - a, r.Height); }
            else { int bh = T.Fh(38), h = r.Height - bh, a = Math.Max(T.Dpi(60), Math.Min(h - T.Dpi(60), (int)(h * FmState.Split))); _bridge.Vertical = false; _bridge.Center = true; Panes[0].SetBounds(0, 0, r.Width, a); _bridge.SetBounds(0, a, r.Width, bh); Panes[1].SetBounds(0, a + bh, r.Width, h - a); }
        }
        void Splitters(Panel mid)
        {
            bool dn = false; _bridge.MouseDown += (s, e) => dn = e.Button == MouseButtons.Left && !_bridge.Items.Any(c => c.R.Contains(e.Location)); _bridge.MouseMove += (s, e) => { _bridge.Cursor = dn || !_bridge.Items.Any(c => c.R.Contains(e.Location)) ? (FmState.Stacked ? Cursors.HSplit : Cursors.VSplit) : Cursors.Hand; if (!dn) return; var p = mid.PointToClient(MousePosition); FmState.Split = Math.Max(0.1, Math.Min(0.9, FmState.Stacked ? 1.0 * p.Y / mid.Height : 1.0 * p.X / mid.Width)); Lay(); mid.Update(); }; _bridge.MouseUp += (s, e) => { if (dn) FmState.Save(); dn = false; }; _bridge.MouseDoubleClick += (s, e) => { if (!_bridge.Items.Any(c => c.R.Contains(e.Location))) { FmState.Split = 0.5; Lay(); } };
            bool dd = false; _dsplit.MouseDown += (s, e) => dd = true; _dsplit.MouseMove += (s, e) => { if (!dd) return; int h = Height - PointToClient(MousePosition).Y; FmState.DockH = (int)(Math.Max(T.Dpi(110), Math.Min(Height - T.Dpi(220), h)) * 96.0 / T.Dpi(96)); _dock.Height = T.Dpi(FmState.DockH); }; _dsplit.MouseUp += (s, e) => { dd = false; FmState.Save(); };
        }

        // ── 위 줄 · 다리: 지금 상황에 맞게 다시 ──
        public void Chrome_()
        {
            if (IsDisposed) return; Chips.Chip C(string id, string ic, string tx, bool strong = false, bool on = false) { var c = Cmds.Find(id); return new Chips.Chip { Id = id, Icon = ic, Text = tx, Strong = strong, On = on, Tip = c == null ? "" : I18n.T(c.Title) + (Cmds.KeyText(id) is string k && k.Length > 0 ? "  (" + k + ")" : "") }; } var sep = new Chips.Chip { Sep = true };
            var l = new List<Chips.Chip> { C("app.palette", "\uE721", "명령 찾기", false, true), C("app.menu", "\uE700", null), sep, C("nav.back", "\uE72B", null), C("nav.forward", "\uE72A", null), C("nav.up", "\uE74A", null), C("nav.refresh", "\uE72C", null), sep }; var tg = Act.Grid.Targets(); var k = Vfs.KindOf(Act.Loc);
            l.Add(C("find.open", "\uE773", "찾기")); if (tg.Count > 0 && k != Place.Home)
            {
                bool all(Func<VItem, bool> f) => tg.All(v => !v.Dir && f(v)); if (tg.Count > 1 && k == Place.Local) l.Add(C("name.multi", "\uE8AC", "이름 여러 개 바꾸기"));
                if (all(v => ZipNow.Archive.OpenExts.Contains("." + v.Ext))) { l.Add(C("arc.unpack", "\uE8B7", "압축 풀기")); l.Add(C("arc.test", "\uE73E", "검사")); } else if (k == Place.Local) l.Add(C("arc.pack", "\uE7B8", "압축하기"));
                if (all(Pic.Is)) { l.Add(C("pic.convert", "\uE91B", "그림 바꾸기")); l.Add(C("pic.date", "\uE787", "찍은 날짜")); } else if (all(v => TextExt.Contains(v.Ext))) { l.Add(C("file.edit", "\uE70F", "고치기")); l.Add(C("text.tools", "\uE8D2", "글 도구")); } else if (all(v => SumExt.Contains("." + v.Ext))) l.Add(C("sum.verify", "\uE73E", "체크섬 확인")); else if (all(v => AudioExt.Contains(v.Ext))) { l.Add(C("media.play", "\uE768", "듣기")); l.Add(C("media.info", "\uE946", "상세 정보")); } else if (all(v => VideoExt.Contains(v.Ext))) l.Add(C("media.info", "\uE946", "상세 정보"));
                if (tg.Count == 2 && all(v => true)) l.Add(C("cmp.files", "\uE8F1", "두 파일 비교"));
            }
            if (k == Place.Bin) { l.RemoveAll(c => c.Id == "arc.pack"); if (tg.Count > 0) l.Add(C("bin.restore", "\uE7A7", "되살리기")); l.Add(C("bin.empty", "\uE74D", "비우기")); } if (k == Place.Registry) l.Add(C("reg.new", "\uE710", "새 값")); if (k == Place.Set) l.Add(C("set.remove", "\uE738", "목록에서 빼기")); _bar.Set(l);
            if (FmState.One)
            {
                bool wr = Vfs.Writable(Act.Loc), any = tg.Count > 0 && k != Place.Home; Chips.Chip D(Chips.Chip c, bool on) { c.Dim = !on; return c; } l = new List<Chips.Chip> { C("nav.back", "\uE72B", null), C("nav.forward", "\uE72A", null), C("nav.up", "\uE74A", null), C("nav.refresh", "\uE72C", null), sep, D(C("file.newmenu", "\uE710", "새로 만들기"), wr), sep, D(C("clip.cut", "\uE8C6", null), any), D(C("clip.copy", "\uE8C8", null), any), D(C("clip.paste", "\uE77F", null), wr), D(C("file.rename", "\uE8AC", null), any), D(C("file.delete", "\uE74D", null), any), D(C("edit.undo", "\uE7A7", null), UndoLog.Next != null), sep, C("view.menu", "\uE8FD", "보기"), C("sort.menu", "\uE8CB", "정렬 · 묶기"), sep }.Concat(l.SkipWhile(c => c.Id != "find.open")).Concat(new[] { sep, C("app.palette", "\uE721", "명령 찾기"), C("app.menu", "\uE700", null) }).ToList(); _bar.Set(l);
            }
            bool right = FmState.Active == 0; string ar = FmState.Stacked ? (right ? "\uE74B" : "\uE74A") : right ? "\uE72A" : "\uE72B"; _bridge.Set(new[] { C("file.copy", ar, "복사", true), C("file.move", "\uE8DE", "이동"), sep, C("pane.swap", "\uE8AB", "맞바꾸기"), C("pane.same", "\uE8C8", "같은 곳"), sep, C("cmp.marks", "\uE8F1", "비교"), C("cmp.sync", "\uE895", "맞추기") });
            _dockBar.Set(new[] { ("1", "\uE8FF", "미리보기"), ("2", "\uE81C", "기록"), ("3", "\uE9D9", "작업") }.Select(x => new Chips.Chip { Id = x.Item1, Icon = x.Item2, Text = x.Item3, On = FmState.Dock.ToString() == x.Item1 }));
        }
        public static readonly HashSet<string> TextExt = new HashSet<string>("txt md log csv tsv json xml html htm css js ts cs cpp c h hpp py java kt rs go rb php sh bat cmd ps1 ini cfg conf yml yaml toml sql srt smi vtt reg inf csproj sln gradle properties".Split(' ')), AudioExt = new HashSet<string>("mp3 wav wma flac m4a aac ogg opus mid mka".Split(' ')), VideoExt = new HashSet<string>("mp4 mkv avi mov webm wmv m4v ts mpg mpeg flv 3gp".Split(' ')), SumExt = new HashSet<string> { ".sfv", ".md5", ".sha1", ".sha256", ".sha512", ".xxhash64" };
        void Press(string id, Point p) { if (id == "app.menu") { BigMenu(_bar, p); return; } Run(id); if (id != "app.palette" && !Act.Grid.Focused && FindForm()?.ContainsFocus == true) Act.Grid.Focus(); }
        public void ActiveChanged() { foreach (var p in Panes) p.Paint_(); if (!FmState.Dual) Lay(); LocChanged(); CursorChanged(); Rail.Invalidate(); FmState.Save(); }
        public void LocChanged() { if (_prompt == null || Panes?[1] == null) return; _prompt.Path_ = Act.Loc + " ›"; Rail?.Invalidate(); Tree?.Follow(); CursorChanged(); }
        public void CursorChanged() { _pt.Stop(); _pt.Start(); }
        public void Places_() { Side_(); Relayout(); }
        public void Relayout() { Lay(); Chrome_(); FmState.Save(); foreach (var p in Panes) p.Paint_(); }

        // ── 선반 ──
        void SetDock(int d, bool init = false)
        {
            if (!init && d == FmState.Dock) d = 0; FmState.Dock = d; _prev.Visible = d == 1; _log.Visible = d == 2; _jobs.Visible = d == 3; _dsplit.Visible = d != 0; _dock.Height = d == 0 ? T.Fh(34) : T.Dpi(FmState.DockH); if (d == 1 && !init) _prev.Show_(Act.Grid.Current); if (d == 2) LogRows(); if (d == 3) JobRows(); if (!init) { Chrome_(); FmState.Save(); }
        }
        public void ToggleDock(int d) => SetDock(d);
        void LogRows() { var l = OpLog.All(); l.Reverse(); _log.SetRows(l.Take(500).Select(x => new TRow(x, x.Time.ToString("HH:mm:ss"), x.Text) { Fore = x.Error ? (Color?)T.Cur.Danger : null })); }
        void JobRows()
        {
            var l = Jobs.All.AsEnumerable().Reverse().Take(60).Select(j => { double f = j.WorkTotal > 0 ? (double)j.Work / j.WorkTotal : j.State == JobState.Done ? 1 : 0, sp = j.State == JobState.Running ? Program.Speed(j) : 0; return new TRow(j, MainForm.StateText(j), j.Name, (f * 100).ToString("0") + "%", sp > 0 ? Kit.Size(sp) + "/s" : "", sp > 0 && j.ScanDone ? Program.Eta((j.WorkTotal - j.Work) / sp) : "") { Bar = f, Fore = j.Failed.Count > 0 ? T.Cur.Danger : (Color?)null }; }).ToList(); _jobs.SetRows(l);
        }

        // ── 명령 줄: MapNow 명령 별칭 · cd · 그 밖에는 이 폴더에서 실행 ──
        readonly List<string> _hist = (Kit.Get("fm.cmdhist", "") ?? "").Split('\n').Where(x => x.Length > 0).ToList(); int _hi;
        void CmdLine()
        {
            _cmd.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var x = _cmd.Text.Trim(); if (x.Length == 0) return; _cmd.Text = ""; _hist.Remove(x); _hist.Add(x); _hi = _hist.Count; Kit.Set("fm.cmdhist", string.Join("\n", _hist.Skip(Math.Max(0, _hist.Count - 60)))); Safe(() => Exec(x)); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; if (_cmd.TextLength > 0) _cmd.Text = ""; else Act.Grid.Focus(); }
                else if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && _hist.Count > 0) { e.SuppressKeyPress = true; _hi = Math.Max(0, Math.Min(_hist.Count, (_hi > _hist.Count ? _hist.Count : _hi) + (e.KeyCode == Keys.Up ? -1 : 1))); _cmd.Text = _hi < _hist.Count ? _hist[_hi] : ""; _cmd.SelectionStart = _cmd.TextLength; }
            }; _hi = _hist.Count;
        }
        public void FocusCmd(string add = null) { _cmd.Focus(); if (add != null) { int p = _cmd.SelectionStart; _cmd.Text = _cmd.Text.Insert(p, add); _cmd.SelectionStart = p + add.Length; } }
        public void Exec(string line)
        {
            var w = line.Split(new[] { ' ' }, 2); string head = w[0].ToLowerInvariant(), rest = w.Length > 1 ? w[1].Trim() : "";
            if (head == "cd" || head == "chdir") { Act.GoText(rest.Length > 0 ? (rest.StartsWith("/d ", StringComparison.OrdinalIgnoreCase) ? rest.Substring(3) : rest) : "pc:"); return; } if (head == "..") { Act.Up(); return; }
            if (line.StartsWith(">")) { var c = Cmds.Search(line.Substring(1).Trim()).FirstOrDefault(); if (c != null) Run(c.Id); return; } var u = UserCmds.All.FirstOrDefault(x => string.Equals(x.Alias, head, StringComparison.OrdinalIgnoreCase) && x.Alias.Length > 0); if (u != null) { UserCmds.Run(this, u, rest); return; } var known = Cmds.All.FirstOrDefault(c => c.Alias != null && c.Alias.Split(' ').Contains(head)); if (known != null && rest.Length == 0) { Run(known.Id); return; }
            var path = Vfs.Normalize(line, Act.Loc); if (Vfs.KindOf(path) != Place.Local || Directory.Exists(path)) { if (path != Act.Loc) { Act.Go(path); return; } }
            RunShell(line);
        }
        public void RunShell(string line)
        {
            string dir = Vfs.KindOf(Act.Loc) == Place.Local ? Act.Loc : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); OpLog.Add("› " + line); if (File.Exists(Path.Combine(dir, line.Trim('"')))) { Start(Path.Combine(dir, line.Trim('"')), "", dir); return; }
            // 콘솔 프로그램은 결과가 보이게 창을 열어 두고, 창 프로그램은 바로
            Start(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", "/d /k " + line, dir);
        }
        public static void Start(string file, string args, string dir, bool admin = false) { var p = new System.Diagnostics.ProcessStartInfo(file, args ?? "") { UseShellExecute = true, WorkingDirectory = dir ?? "" }; if (admin) p.Verb = "runas"; try { System.Diagnostics.Process.Start(p)?.Dispose(); } catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { } }

        // ── 도움 ──
        public void Safe(Action a, Action after = null) { try { a(); after?.Invoke(); } catch (OperationCanceledException) { } catch (Exception ex) { var e = ex is AggregateException x ? x.GetBaseException() : ex; Kit.Log("파일 화면: " + ex); OpLog.Add(e.Message, true); Dialogs.Error(Host, e.Message); } }
        public void Run(string id) { if (id != null && id.StartsWith("user:")) { var u = UserCmds.All.FirstOrDefault(x => x.Name == id.Substring(5)); if (u != null) Safe(() => UserCmds.Run(this, u, "")); return; } var c = Cmds.Find(id); if (c == null) return; Safe(() => { if (c.When != null && !c.When(this)) { OpLog.Add(I18n.F("지금은 쓸 수 없는 명령: {0}", I18n.T(c.Title))); System.Media.SystemSounds.Beep.Play(); return; } if (Cmds.Reads(id) && !Cloud.Ask(Host, Act.Grid.Targets())) return; c.Run(this); }); }
        public bool Key(Keys k)
        {
            Control f = Host.ActiveControl; while (f is ContainerControl cc && cc.ActiveControl != null) f = cc.ActiveControl; bool text = f is TextBoxBase; if (text && f.Parent is FileGrid) return false; if (text && f == _cmd && k == Keys.Tab) { Act.Grid.Focus(); return true; } if (text && (k & Keys.KeyCode) < Keys.F1 && (k & Keys.Modifiers) != (Keys.Control | Keys.Shift)) return false; if (text && (k & Keys.KeyCode) > Keys.F24) return false; if (!text && f != null && !(f is FileGrid) && !(f is Chips) && !(f is FolderTree) && (k & Keys.Modifiers) == 0 && (k & Keys.KeyCode) < Keys.F1) return false;
            if (FmState.One && k == Keys.Tab && !text) { if (Tree != null && Tree.Focused) Act.Grid.Focus(); else if (Tree?.Visible == true) Tree.Focus(); return true; }
            var id = FmState.One && k == Keys.F5 ? "nav.refresh" : FmState.One && (k == Keys.F6 || k == Keys.F4) ? "nav.goto" : Cmds.ByKey(k); if (id == null) return false; Run(id); return true;
        }
        public ContextMenuStrip NewMenu() { var m = new ContextMenuStrip { Renderer = new TMenuRenderer(), ShowImageMargin = true }; m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose)); return m; }
        /// <summary>도구 줄 단추 아래로 펼치는 메뉴</summary>
        Point Under_(string id) { var c = _bar.Items.FirstOrDefault(x => x.Id == id); return c != null && c.R.Width > 0 ? new Point(c.R.X, c.R.Bottom) : new Point(T.Dpi(20), _bar.Height); } public void Drop_(string at, params string[] ids) => ShowMenu(_bar, Under_(at), ids); public void NewDrop() { var m = NewMenu(); NewItems.Menu(this, m.Items); m.Show(_bar, Under_("file.newmenu")); }
        /// <summary>방금 만든 것의 이름을 바로 고칠 수 있게 (목록에 나타나면)</summary>
        public void RenameSoon(string name) { int n = 0; var t = new System.Windows.Forms.Timer { Interval = 120 }; t.Tick += (s, e) => { if (IsDisposed || ++n > 20) { t.Dispose(); return; } if (Act.Grid.Current?.Name != name && !Act.Grid.GoTo(name)) return; t.Dispose(); Act.Grid.Focus(); Act.Grid.BeginRename(); }; t.Start(); }
        public void ShowMenu(Control c, Point p, params string[] ids) { var m = NewMenu(); Fill(m.Items, ids); m.Show(c, p); }
        void Fill(ToolStripItemCollection items, IEnumerable<string> ids) { foreach (var id in ids) { if (id == "-") { if (items.Count > 0 && !(items[items.Count - 1] is ToolStripSeparator)) items.Add(new ToolStripSeparator()); continue; } var c = Cmds.Find(id); if (c == null) continue; var it = new ToolStripMenuItem(I18n.T(c.Title)) { ShortcutKeyDisplayString = Cmds.KeyText(id), Enabled = c.When == null || c.When(this) }; if (c.On != null) it.Checked = c.On(this); it.Click += (s, e) => Run(id); items.Add(it); } }
        void BigMenu(Control c, Point p) { var m = NewMenu(); foreach (var g in Cmds.All.GroupBy(x => x.Cat)) { var s = new ToolStripMenuItem(I18n.T(g.Key)); s.DropDown.Renderer = new TMenuRenderer(); var key = g.ToList(); s.DropDownItems.Add("…"); s.DropDownOpening += (a, b) => { s.DropDownItems.Clear(); Fill(s.DropDownItems, key.Select(x => x.Id)); }; m.Items.Add(s); } if (UserCmds.All.Count > 0) { var s = new ToolStripMenuItem(I18n.T("내 명령")); s.DropDown.Renderer = new TMenuRenderer(); foreach (var u in UserCmds.All) { var uu = u; s.DropDownItems.Add(new ToolStripMenuItem(u.Name, null, (a, b) => Safe(() => UserCmds.Run(this, uu, ""))) { ShortcutKeyDisplayString = u.Key }); } m.Items.Add(s); } m.Items.Add(new ToolStripSeparator()); foreach (var (k, tx) in new[] { ("jobs", "작업"), ("new", "새 작업"), ("settings", "설정") }) { var kk = k; m.Items.Add(I18n.T(tx), null, (a, b) => Host.ShowPage(kk)); } m.Show(c, p); }
        public void ColumnMenu(Pane p, Point at) { p.Take(); var m = NewMenu(); foreach (var c in GCol.All.Skip(1)) { var cc = c; m.Items.Add(new ToolStripMenuItem(I18n.T(c.Title), null, (s, e) => p.ToggleCol(cc.Id)) { Checked = p.Grid.Cols.Any(x => x.col == cc) }); } var mt = new ToolStripMenuItem(I18n.T("그림 · 소리 · 문서 정보")); mt.DropDown.Renderer = new TMenuRenderer(); foreach (var c in GCol.Meta) { var cc = c; mt.DropDownItems.Add(new ToolStripMenuItem(I18n.T(c.Title), null, (s, e) => p.ToggleCol(cc.Id)) { Checked = p.Grid.Cols.Any(x => x.col == cc) }); } m.Items.Add(mt); m.Items.Add(new ToolStripSeparator()); m.Items.Add(I18n.T("기본 열로"), null, (s, e) => p.ResetCols()); m.Show(p.Grid, at); }
        public void ItemMenu(Pane p, Point at)
        {
            p.Take(); var t = p.Grid.Targets(); if (t.Count == 0 && Vfs.KindOf(p.Loc) == Place.Bin) { ShowMenu(p.Grid, at, "edit.undo", "nav.refresh", "bin.empty"); return; } if (t.Count == 0) { ShowMenu(p.Grid, at, "edit.undo", "edit.redo", "-", "file.newmenu", "file.mkdir", "clip.paste", "-", "view.menu", "sort.menu", "-", "nav.refresh", "nav.term", "nav.fav", "-", "sel.all", "file.props"); return; } var k = Vfs.KindOf(p.Loc); var ids = new List<string> { "file.open", "file.openwith", "file.view", "file.edit", "nav.newtab", "nav.reveal", "-", "clip.cut", "clip.copy", "clip.paste", "clip.path", "-", "file.copy", "file.move", "file.dup", "-", "file.rename", "name.multi", "file.delete", "-", "arc.pack", "arc.unpack", "sum.make", "set.add", "file.attr", "file.tags", "-", "cloud.keep", "cloud.free", "nav.pin", "nav.unpin", "-", "file.shell", "file.props" }; if (k == Place.Registry) ids = new List<string> { "file.open", "reg.new", "reg.export", "clip.path", "-", "file.copy", "file.rename", "file.delete" }; if (k == Place.Home) ids = new List<string> { "file.open", "nav.newtab", "nav.fav", "file.props" }; if (k == Place.Bin) ids = new List<string> { "bin.restore", "bin.other", "-", "clip.cut", "file.erase", "-", "bin.empty" };
            if (k == Place.Home) ids.AddRange(new[] { "-", "drive.eject", "drive.label", "drive.format" }); if (k == Place.Local) ids.Insert(1, "drive.mount"); if (FmState.One) ids = ids.Select(i => i == "file.copy" ? "file.copyto" : i == "file.move" ? "file.moveto" : i).ToList(); var m = NewMenu(); Fill(m.Items, ids.Where(i => i == "-" || Cmds.Find(i)?.When == null || Cmds.Find(i).When(this))); if (k == Place.Local) { int at_ = m.Items.Cast<ToolStripItem>().TakeWhile(x => x.Text != I18n.T("연결 프로그램…")).Count(); if (t.Count == 1 && !t[0].Dir && at_ < m.Items.Count) { m.Items.RemoveAt(at_); m.Items.Insert(at_, OpenWith.Menu(this, t[0])); } m.Items.Add(OpenWith.SendTo(this, t)); } foreach (var u in UserCmds.All.Where(x => x.Menu)) { var uu = u; m.Items.Add(u.Name, null, (s, e) => Safe(() => UserCmds.Run(this, uu, ""))); } m.Show(p.Grid, at);
        }

        // ── 비교 표시 색 ──
        public Dictionary<string, Color>[] Marks = { null, null }; public Func<VItem, Color?> TintFor(Pane p) { int s = p.Side; return v => Marks[s] != null && Marks[s].TryGetValue(v.Path, out var c) ? c : (Color?)null; }

        // ── 열기 ──
        public void OpenItem(Pane p, VItem v)
        {
            p.Take(); if (v.Up) { p.Up(); return; } if (v.Tag is Bin.Entry be) { if (Dialogs.Confirm(Host, I18n.F("{0} 을(를) 원래 자리로 되살릴까요?\n\n{1}", v.Name, v.Extra), "되살리기")) Safe(() => Ops.Unbin(new[] { v }, null)); return; } if (v.Dir) { if (v.Path.StartsWith("net:") && v.Path.EndsWith("|")) { Go1(v.Path); return; } p.Go(v.Path); return; } Safe(() =>
            {
                var k = Vfs.KindOf(v.Path); if (k == Place.Registry) { RegEdit(v); return; }
                if (k == Place.Local) { if (v.Ext == "lnk") { var tg = ShellLink.Target(v.Path); if (tg != null && Directory.Exists(tg)) { p.Go(tg); return; } } if (Kit.GetBool("fm.arcenter", true) && ZipNow.Archive.OpenExts.Contains("." + v.Ext) && v.Ext != "iso") { p.Go("arc:" + v.Path + "|"); return; } Start(v.Path, "", Path.GetDirectoryName(v.Path)); return; }
                Fetched(v, f => Start(f, "", Path.GetDirectoryName(f)));
            });
            void Go1(string l) => p.Go(l.TrimEnd('|') + "|/");
        }
        /// <summary>PC 에 없는 파일은 뒤에서 임시로 가져온 뒤 이어서</summary>
        public void Fetched(VItem v, Action<string> then) { if (Vfs.KindOf(v.Path) == Place.Local) { then(v.Path); return; } string f = null; Exception er = null; Dialogs.Progress(Host, I18n.F("{0} 가져오는 중", v.Name), (pr, ct) => Task.Run(() => { pr(-1, v.Name); try { f = Vfs.Fetch(v, ct); } catch (Exception ex) { er = ex; } })); if (er != null && !(er is OperationCanceledException)) throw er; if (f != null) then(f); }
        /// <summary>끌어 놓기 · 붙여넣기 공통. 드라이브가 다르면 복사, 같으면 이동 — 이미 정해진 ef 를 따름</summary>
        public void Drop(Pane p, string[] paths, string to, DragDropEffects ef) { if (FileGrid.RightDrop) { FileGrid.RightDrop = false; var m = NewMenu(); void A(string tx, DragDropEffects x) => m.Items.Add(new ToolStripMenuItem(I18n.T(tx), null, (s, e) => Drop(p, paths, to, x, true)) { Font = x == ef ? T.Cur.Bold : T.Cur.Font }); A("여기에 복사", DragDropEffects.Copy); A("여기로 이동", DragDropEffects.Move); if (Vfs.KindOf(to) == Place.Local) A("여기에 바로 가기 만들기", DragDropEffects.Link); m.Items.Add(new ToolStripSeparator()); m.Items.Add(I18n.T("취소")); m.Show(MousePosition); return; } Drop(p, paths, to, ef, false); }
        void Drop(Pane p, string[] paths, string to, DragDropEffects ef, bool sure) { p.Take(); Safe(() => { var it = ClipX.Items(paths); if (it.Count == 0) return; string from = Vfs.Parent(paths[0]); if (ef == DragDropEffects.Link) { foreach (var i in it) { var er = Links.Create(0, Path.Combine(to, i.Name), i.Path); if (er != null) throw new IOException(er); } var ln = it.Select(i => Path.Combine(to, i.Name)).Select(p => Native.Exists(p) ? p : p + ".lnk").Where(Native.Exists).ToArray(); if (ln.Length > 0) UndoLog.Made(ln); Ops.Touch(to); return; } if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && ef == DragDropEffects.Move) return; if (it.Any(i => i.Dir && (to + "\\").StartsWith(i.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) throw new IOException(I18n.F("폴더를 그 안으로 복사 · 이동할 수 없습니다: {0}", it[0].Name)); if (!sure && Kit.GetBool("fm.dropask", true) && !Dialogs.Confirm(Host, I18n.F(ef == DragDropEffects.Move ? "{0}개를 여기로 이동할까요?\n\n{1}" : "{0}개를 여기로 복사할까요?\n\n{1}", it.Count, to), ef == DragDropEffects.Move ? "이동" : "복사")) return; Ops.Transfer(it, from, to, ef == DragDropEffects.Move); }); }
    }
}
